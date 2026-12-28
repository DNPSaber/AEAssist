using System.Numerics;
using System.Runtime.CompilerServices;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Services;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// V2.0 黑魔炮台 P1-B 契约与闭环测试：MovementPlanIntent / CasterMoveCommitment 尺寸与零分配、
/// 不可选中窗口重叠标记、门面白名单、EmergencyBreak 硬否决、脱靶回中与 FRU S2 脚本安全编译。
/// </summary>
[Collection(RuntimePerfCollection.Name)]
public sealed class IntentCommitmentP1BTests
{
    private const uint EntityDataIdLeyLines = 0x179u;
    private const uint StatusLeyLines = 737u;
    private const uint TestArenaTerritoryId = 1238u;

    [Fact]
    public void StructSizesAndHotPathAllocationAreExactAndZeroBytes()
    {
        Assert.Equal(24, Unsafe.SizeOf<MovementSegment>());
        Assert.Equal(112, Unsafe.SizeOf<MovementPlanIntent>());
        Assert.True(Unsafe.SizeOf<CasterMoveCommitment>() <= 24, $"Expected <= 24 B, got {Unsafe.SizeOf<CasterMoveCommitment>()} B");

        var channel = new CasterMoveCommitmentChannel();
        var commitment = new CasterMoveCommitment
        {
            PlannedNextCastMs = 2000,
            StopFlushMarginMs = 60,
            SelfAnchorRemainingMs = 15000,
            AvailableInstantGcds = 3,
            InstantGcdBreakdown = 0x12,
            Flags = CasterMoveCommitmentFlags.IsValid | CasterMoveCommitmentFlags.NeedStopBeforeNextCast
        };
        ReadOnlySpan<MovementSegment> segments =
        [
            new MovementSegment
            {
                StartEarliestMs = 0,
                DeadlineMs = 4000,
                DistanceYalms = 10f,
                MaxSingleStopMs = 1500,
                Probability = 1.0f,
                Flags = MovementSegmentFlags.None
            }
        ];

        // Warmup.
        _ = MovementPlanIntent.Create(3000, 5000, 15000, TargetabilityFlags.HasValidTarget, MovementIntentFlags.IsAvailable, segments);
        channel.Publish(in commitment, 1000L);
        Assert.True(channel.TryGetLatest(1100L, out _));

        var before = GC.GetAllocatedBytesForCurrentThread();
        var totalSegments = 0;
        var lastCastMs = 0;
        for (var i = 0; i < 1000; i++)
        {
            var plan = MovementPlanIntent.Create(3000, 5000, 15000, TargetabilityFlags.HasValidTarget, MovementIntentFlags.IsAvailable, segments);
            totalSegments += plan.SegmentCount;
            channel.Publish(in commitment, 1000L + i);
            if (channel.TryGetLatest(1050L + i, out var latest))
                lastCastMs = latest.PlannedNextCastMs;
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(1000, totalSegments);
        Assert.Equal(2000, lastCastMs);
        Assert.Equal(0L, allocated);
    }

    [Fact]
    public void OverlapsUntargetableFlagsSegmentsProperlyAndCompositeEnrichesFromFrameHints()
    {
        var overlapping = new SolverResult
        {
            NeedsMove = true,
            PlanNeedsMove = true,
            MovePermittedNow = true,
            Regime = CasterMovementRegime.PlannedInstant,
            RequiredMoveDistanceYalms = 12f,
            TimeUntilMandatoryMoveSec = 4.0f,
            Tier = SolveTier.L0Analytic
        };
        var ctxOverlap = MechanicsSolverHintsContext.Create(sampledAtMs: 10_000L, isMovingToSafety: true) with
        {
            IsTurretMode = true,
            NextUntargetableInMs = 2_000,
            NextUntargetableDurationMs = 5_000,
            TargetabilityFlags = TargetabilityFlags.HasValidTarget
        };
        var outOverlap = MechanicsSolverHintsAdapter.Convert(in overlapping, in ctxOverlap);
        Assert.True(outOverlap.WorldHints.MovementPlan.IsAvailable);
        Assert.True(outOverlap.WorldHints.MovementPlan.UntargetableSoon);
        Assert.Equal(1, outOverlap.WorldHints.MovementPlan.SegmentCount);
        Assert.True((outOverlap.WorldHints.MovementPlan.GetSegment(0).Flags & MovementSegmentFlags.OverlapsUntargetable) != 0);

        var ctxDisjoint = ctxOverlap with
        {
            NextUntargetableInMs = 8_000,
            NextUntargetableDurationMs = 4_000
        };
        var outDisjoint = MechanicsSolverHintsAdapter.Convert(in overlapping, in ctxDisjoint);
        Assert.True((outDisjoint.WorldHints.MovementPlan.GetSegment(0).Flags & MovementSegmentFlags.OverlapsUntargetable) == 0);

        // CompositeWorldHintsProvider enriches missing downtime window from frame.WorldHints.
        var mechChannel = new MechanicsWorldHintsChannel();
        var ctxNoDt = MechanicsSolverHintsContext.Create(sampledAtMs: 10_000L, isMovingToSafety: true) with { IsTurretMode = true };
        mechChannel.PublishFromSolver(in overlapping, in ctxNoDt);
        var composite = new CompositeWorldHintsProvider(mechChannel, fallbackProvider: null);
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader { SampledAtMs = 10_000L },
            Encounter = new EncounterSnapshot { IsPvp = false },
            WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 1_500L, NextDowntimeEndInMs = 6_500L }
        };
        var enriched = composite.Evaluate(in frame, default);
        Assert.Equal(1_500, enriched.WorldHints.MovementPlan.NextUntargetableInMs);
        Assert.Equal(5_000, enriched.WorldHints.MovementPlan.NextUntargetableDurationMs);
        Assert.True(enriched.WorldHints.MovementPlan.UntargetableSoon);
        Assert.True((enriched.WorldHints.MovementPlan.GetSegment(0).Flags & MovementSegmentFlags.OverlapsUntargetable) != 0);
    }

    [Fact]
    public void HostAbilitiesFacadeExposesLeafCommitmentChannelWithExpiryAndZeroAlloc()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IClock>(new FixedClock());
        services.AddSingleton<ICasterMoveCommitmentChannel, CasterMoveCommitmentChannel>();
        using var provider = services.BuildServiceProvider();

        using var facade = new CombatRoutineHostAbilitiesFacade(
            "TestBlackMage",
            commandManager: null!,
            chatGui: null!,
            toastGui: null!,
            pluginInterface: null!,
            provider);

        var resolved = facade.Services.Get<ICasterMoveCommitmentChannel>();
        Assert.NotNull(resolved);

        var commitment = new CasterMoveCommitment
        {
            PlannedNextCastMs = 2000,
            StopFlushMarginMs = 60,
            AvailableInstantGcds = 2,
            Flags = CasterMoveCommitmentFlags.IsValid
                | CasterMoveCommitmentFlags.NeedStopBeforeNextCast
                | CasterMoveCommitmentFlags.RequestSlidecastAdvance
        };

        resolved!.Publish(in commitment, sampledAtMs: 5_000L);
        Assert.True(resolved.TryGetLatest(5_400L, out var fresh));
        Assert.Equal(2000, fresh.PlannedNextCastMs);
        Assert.True(fresh.NeedStopBeforeNextCast);

        // Staleness expiry (> 500ms).
        Assert.False(resolved.TryGetLatest(5_501L, out _));

        // Clear drops active entry immediately.
        resolved.Publish(in commitment, sampledAtMs: 6_000L);
        resolved.Clear();
        Assert.False(resolved.TryGetLatest(6_050L, out _));

        // Zero-alloc steady-state via facade-resolved interface.
        resolved.Publish(in commitment, sampledAtMs: 7_000L);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 500; i++)
        {
            resolved.Publish(in commitment, 7_000L + i);
            Assert.True(resolved.TryGetLatest(7_100L + i, out _));
        }
        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void EmergencyBreakUnconditionallyVetoesCasterMoveCommitment()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;

        var clock = new ZeroComputeClock();
        var host = new EncounterHost(config, computeClock: clock);
        var hintsChannel = new MechanicsWorldHintsChannel();
        var commitmentChannel = new CasterMoveCommitmentChannel();
        var sensor = new AutoHazardSensor(data: new ImminentLargeAoeStub());
        using var coordinator = new MechanicsCoordinator(
            config,
            host,
            sensor,
            new MechanicsSolveDispatcher(config, clock),
            hintsChannel,
            new MechanicsUnplannedHitTracker(),
            turretGuidance: null,
            moveCommitment: commitmentChannel);

        commitmentChannel.Publish(new CasterMoveCommitment
        {
            PlannedNextCastMs = 2000,
            StopFlushMarginMs = 60,
            AvailableInstantGcds = 1,
            Flags = CasterMoveCommitmentFlags.IsValid
                | CasterMoveCommitmentFlags.NeedStopBeforeNextCast
                | CasterMoveCommitmentFlags.RequestSlidecastAdvance
        }, sampledAtMs: 1_000L);

        // Huge lethal AoE resolving in 200ms forces EmergencyBreak (slack < 0).
        var boss = new EntitySnapshot(
            ObjectId: 100UL,
            DataId: 500u,
            Category: CombatEntityCategory.Hostile,
            PositionYalms: Vector3.Zero,
            HitboxRadiusYalms: 2.0f,
            FacingRadians: 0f,
            IsMoving: null,
            IsCasting: true,
            CastActionId: 9001u,
            CastRemainingMs: 200L,
            IsTargetable: true,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: 100_000u,
            MaxHp: 100_000u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: 1UL);

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader { SampledAtMs = 1_000L },
            Encounter = new EncounterSnapshot { TerritoryId = 9999u, InCombat = true },
            Player = new PlayerSnapshot(
                ObjectId: 1UL,
                JobId: JobId.BlackMage,
                Level: 100,
                PositionYalms: Vector3.Zero,
                FacingRadians: 0f,
                CurrentHp: 50_000u,
                MaxHp: 50_000u,
                CurrentMp: 10_000u,
                MaxMp: 10_000u,
                IsCasting: true,
                CastActionId: 152u,
                CastRemainingMs: 1_800L,
                InCombat: true,
                CurrentTargetObjectId: 100UL)
            {
                Role = JobRole.MagicDps
            },
            CurrentTarget = new CurrentTargetSnapshot(100UL),
            Entities = new[] { boss }
        };

        coordinator.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

        var micro = coordinator.LatestMicroRequest;
        Assert.Equal(CasterMovementRegime.EmergencyBreak, hintsChannel.LatestOutput.WorldHints.CasterMobility.Regime);
        Assert.True(micro.IsActive);
        Assert.True(micro.AllowEmergencyBreak);
        Assert.False(micro.NeedStopBeforeNextCast);
        Assert.Equal(0, micro.PlannedNextCastMs);
    }

    [Fact]
    [Trait("suite", "slow")]
    public void DowntimeInteriorRecoveryMovesInwardOnlyWhenUntargetableAndOutsideLeyLines()
    {
        var edgePos = new Vector3(118.5f, 0f, 100.0f); // r=18.5y from (100,100) inside r=20 arena (SignedDistanceInside < 3.5f)
        var midOuterPos = new Vector3(114.5f, 0f, 100.0f); // r=14.5y from (100,100) inside r=20 arena (SignedDistanceInside >= 3.5f)
        PartyMemberSnapshot[] partyAtEdge =
        [
            new(1, 1UL, JobId.BlackMage, 100, 50_000, 50_000, 10_000, 10_000, false)
            {
                Role = JobRole.MagicDps,
                PositionYalms = edgePos,
                IsTargetable = true,
                ResolvedPartyPosition = PartyPosition.D4
            },
            new(2, 300UL, JobId.WhiteMage, 100, 50_000, 50_000, 10_000, 10_000, false)
            {
                Role = JobRole.Healer,
                PositionYalms = new Vector3(100f, 0f, 100f),
                IsTargetable = true,
                ResolvedPartyPosition = PartyPosition.H1
            }
        ];
        PartyMemberSnapshot[] partyAtMidOuter =
        [
            partyAtEdge[0] with { PositionYalms = midOuterPos },
            partyAtEdge[1]
        ];
        var bossTargetable = new EntitySnapshot(
            ObjectId: 100UL,
            DataId: 500u,
            Category: CombatEntityCategory.Hostile,
            PositionYalms: new Vector3(100f, 0f, 100f),
            HitboxRadiusYalms: 3.0f,
            FacingRadians: 0f,
            IsMoving: null,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsTargetable: true,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: 100_000u,
            MaxHp: 100_000u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: 1UL)
        {
            IsBoss = true
        };
        var bossUntargetable = bossTargetable with { IsTargetable = false };
        var leyLinesAtEdge = new EntitySnapshot(
            ObjectId: 200UL,
            DataId: EntityDataIdLeyLines,
            Category: CombatEntityCategory.Friendly,
            PositionYalms: edgePos,
            HitboxRadiusYalms: 0.5f,
            FacingRadians: 0f,
            IsMoving: null,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsTargetable: false,
            IsHostile: false,
            IsDead: false,
            InCombat: false,
            CurrentHp: 0u,
            MaxHp: 0u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: null)
        {
            OwnerObjectId = 1UL
        };

        // Case 1: !hasValidTarget, wall-stranded r=18.5y (SignedDistanceInside < 3.5f), no hazards, no LL -> steps inward without recommending AM (155).
        var hintsChannel = new MechanicsWorldHintsChannel();
        var cacheDir = Path.Combine(Path.GetTempPath(), "ae4-p1b-bounded-cache-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var coord = CreateBoundedFruCoordinator(hintsChannel, cacheDir))
            {
                var frame = BuildFrame(edgePos, new[] { bossTargetable }, targetId: 100UL, hasLeyLines: false, tsMs: 1_000L, party: partyAtEdge);
                coord.OnCombatFrame(in frame, false, false); // Engage boss arena gate.
                var downtimeFrame = BuildFrame(edgePos, new[] { bossUntargetable }, targetId: null, hasLeyLines: false, tsMs: 1_500L, party: partyAtEdge);
                coord.OnCombatFrame(in downtimeFrame, false, false);

                Assert.True(coord.LastTakeoverActive);
                Assert.True(coord.LatestMicroRequest.IsActive);
                Assert.Equal(0UL, hintsChannel.LatestOutput.WorldHints.CasterMobility.RecommendedTeleportAllyObjectId);
                var startDist = Vector2.Distance(new Vector2(edgePos.X, edgePos.Z), new Vector2(100f, 100f));
                var targetDist = Vector2.Distance(new Vector2(coord.LatestMicroRequest.TargetPoint3D.X, coord.LatestMicroRequest.TargetPoint3D.Z), new Vector2(100f, 100f));
                Assert.True(targetDist < startDist - 5.0f, $"Expected inward drift from {startDist:F2}y, got {targetDist:F2}y");
            }

            // Case 2: !hasValidTarget, r=14.5y (SignedDistanceInside >= 3.5f) -> stays put.
            using (var coord = CreateBoundedFruCoordinator(scriptCacheDirectory: cacheDir))
            {
                var frame = BuildFrame(midOuterPos, new[] { bossTargetable }, targetId: 100UL, hasLeyLines: false, tsMs: 1_000L, party: partyAtMidOuter);
                coord.OnCombatFrame(in frame, false, false);
                var downtimeFrame = BuildFrame(midOuterPos, new[] { bossUntargetable }, targetId: null, hasLeyLines: false, tsMs: 1_500L, party: partyAtMidOuter);
                coord.OnCombatFrame(in downtimeFrame, false, false);
                Assert.False(coord.LatestMicroRequest.IsActive);
            }

            // Case 3: hasValidTarget == true -> stays put.
            using (var coord = CreateBoundedFruCoordinator(scriptCacheDirectory: cacheDir))
            {
                var frame = BuildFrame(edgePos, new[] { bossTargetable }, targetId: 100UL, hasLeyLines: false, tsMs: 1_000L);
                coord.OnCombatFrame(in frame, false, false);
                Assert.False(coord.LatestMicroRequest.IsActive);
            }

            // Case 4: inside active Ley Lines during downtime -> stays put.
            using (var coord = CreateBoundedFruCoordinator(scriptCacheDirectory: cacheDir))
            {
                var frame = BuildFrame(edgePos, new[] { bossTargetable }, targetId: 100UL, hasLeyLines: false, tsMs: 1_000L);
                coord.OnCombatFrame(in frame, false, false);
                var llDowntime = BuildFrame(edgePos, new[] { bossUntargetable, leyLinesAtEdge }, targetId: null, hasLeyLines: true, tsMs: 1_500L);
                coord.OnCombatFrame(in llDowntime, false, false);
                Assert.False(coord.LatestMicroRequest.IsActive);
            }
        }
        finally
        {
            if (Directory.Exists(cacheDir))
                Directory.Delete(cacheDir, recursive: true);
        }
    }

    [Fact]
    [Trait("suite", "slow")]
    public void FruEncounterScriptCompilesUnderTrustPolicyAndEmitsStochasticPriors()
    {
        var repoRoot = FindRepoRoot();
        var scriptPath = Path.Combine(repoRoot, "data", "packs", "_official", "duties", "scripts", "fru", "FruEncounterScript.cs");
        var cacheDir = Path.Combine(Path.GetTempPath(), "ae4-p1b-fru-cache-" + Guid.NewGuid().ToString("N"));
        try
        {
            var compiler = new EncounterScriptCompiler();
            using var loaded = compiler.CompileFromFile(scriptPath, cacheDir);
            Assert.True(loaded.Succeeded, loaded.ErrorSummary);
            Assert.NotNull(loaded.Script);

            var script = loaded.Script!;
            var sink = new EncounterMechanicSink();
            var player = new EncounterActor
            {
                EntityId = 1UL,
                PositionYalms = new Vector3(100f, 0f, 100f),
                PartySlot = 0,
                PartyPosition = PartyPosition.D4,
                Role = JobRole.MagicDps
            };
            var boss = new EncounterActor
            {
                EntityId = 100UL,
                DataId = 500u,
                PositionYalms = new Vector3(100f, 0f, 100f),
                IsHostile = true
            };
            var actors = new[] { player, boss };

            // Trigger FRU P1 Utopian Sky cast (<3 clone lines -> 4 active stochastic branches).
            Assert.IsAssignableFrom<EncounterModule>(script).DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 0x9CD0u, StartSec = 10f, EndSec = 24.5f }, nowSec: 10f);
            var world = new EncounterWorldView
            {
                NowSec = 11f,
                Arena = ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f),
                Player = player,
                PlayerSlot = 0,
                Actors = actors
            };
            sink.BeginFrame(11f);
            script.Emit(in world, sink);

            Assert.Equal((byte)0b0000_1111, sink.ActiveBranchMask);
            Assert.True(sink.BranchRegions[0].IsValid);
            Assert.True(sink.BranchRegions[3].IsValid);

            var solver = new HybridAvoidanceSolver();
            var ws = new SolverWorkspace();
            var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f));
            var cfg = SolverConfig.CasterTurret;
            var defaultBudget = LatencyBudgetModel.Default;
            var res = solver.Solve(
                ws,
                in domain,
                ReadOnlySpan<HazardPrimitive>.Empty,
                GoalSpec.None(0.75f),
                SolverPlayerState.Standing(new Vector2(100f, 100f)),
                nowSec: 11f,
                in cfg,
                computeClock: new ZeroComputeClock(),
                branchRegions: sink.BranchRegions,
                activeBranchMask: sink.ActiveBranchMask,
                resolvedBranchId: sink.ResolvedBranchId,
                goalDeadlineSec: float.PositiveInfinity,
                latencyBudget: in defaultBudget,
                updateHysteresis: true,
                hasResolvedBranch: sink.HasResolvedBranch);
            Assert.True(res.HasStochasticPrior);
            Assert.True(res.StochasticMoveProb > 0f);
        }
        finally
        {
            if (Directory.Exists(cacheDir))
                Directory.Delete(cacheDir, recursive: true);
        }
    }

    private static MechanicsCoordinator CreateBoundedFruCoordinator(
        MechanicsWorldHintsChannel? hintsChannel = null,
        string? scriptCacheDirectory = null)
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.CustomDutiesDirectory = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties");

        var clock = new ZeroComputeClock();
        var host = new EncounterHost(config, computeClock: clock, scriptCacheDirectoryOverride: scriptCacheDirectory);
        host.PrewarmTerritoryForReplay(TestArenaTerritoryId, TimeSpan.FromSeconds(15));
        return new MechanicsCoordinator(
            config,
            host,
            new AutoHazardSensor(data: new ImminentLargeAoeStub()),
            new MechanicsSolveDispatcher(config, clock),
            hintsChannel ?? new MechanicsWorldHintsChannel(),
            new MechanicsUnplannedHitTracker());
    }

    private static CombatFrame BuildFrame(Vector3 playerPos, EntitySnapshot[] entities, ulong? targetId, bool hasLeyLines, long tsMs, PartyMemberSnapshot[]? party = null) => new()
    {
        Header = new CombatFrameHeader { SampledAtMs = tsMs },
        Encounter = new EncounterSnapshot { TerritoryId = TestArenaTerritoryId, InCombat = true },
        Player = new PlayerSnapshot(
            ObjectId: 1UL,
            JobId: JobId.BlackMage,
            Level: 100,
            PositionYalms: playerPos,
            FacingRadians: 0f,
            CurrentHp: 50_000u,
            MaxHp: 50_000u,
            CurrentMp: 10_000u,
            MaxMp: 10_000u,
            InCombat: true,
            CurrentTargetObjectId: targetId)
        {
            Role = JobRole.MagicDps
        },
        CurrentTarget = new CurrentTargetSnapshot(targetId),
        Party = party ?? [],
        Entities = entities,
        Statuses = hasLeyLines
            ? new[] { new StatusSnapshot(TargetObjectId: 1UL, StatusId: StatusLeyLines, SourceObjectId: 1UL, RemainingMs: 15_000L, Stacks: null) }
            : []
    };

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate AEAssist4.sln");
    }

    private sealed class FixedClock : IClock
    {
        public long ElapsedMs => 1_000L;
        public long ElapsedMicroseconds => 1_000_000L;
    }

    private sealed class ZeroComputeClock : AEAssist4.Mechanics.IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    private sealed class ImminentLargeAoeStub : AEAssist4.Framework.MemApi.IMemApiData
    {
        public string? GetActionName(uint actionId) => "TestAoe";
        public string? GetItemName(uint itemId) => null;
        public IReadOnlyList<AEAssist4.Framework.MemApi.PotionItemInfo> GetPotionItems() => [];

        public bool TryGetActionText(uint actionId, out string name, out string description, out string macro)
        {
            name = string.Empty;
            description = string.Empty;
            macro = string.Empty;
            return false;
        }

        public bool TryGetActionGeometry(uint actionId, out AEAssist4.Framework.MemApi.ActionGeometryInfo info)
        {
            if (actionId == 9001u)
            {
                // CastType 2 = circle AoE centered on caster (radius 18y, below 24y unbounded raidwide threshold).
                info = new AEAssist4.Framework.MemApi.ActionGeometryInfo(CastType: 2, EffectRange: 18, XAxisModifier: 0);
                return true;
            }

            info = default;
            return false;
        }
    }
}
