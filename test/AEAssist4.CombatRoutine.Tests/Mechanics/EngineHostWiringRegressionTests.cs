using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests.Framework;
using AEAssist4.Config;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 宿主机制管线与战斗日志遥测共性缺陷回归测试（Phase 1 审计确认项）：
/// P0-1 EncounterPerceptionPipeline 脚本边界自愈降级同步刷新 PerceptionFrameSnapshot.Arena 为 Unbounded；
/// P0-2 WalkAndFacingArbiterSystem 覆盖 objective.HardConstraints 的紧公差强制 PointAnchor；
/// P0-5 AutoHazardSensor 对活跃分摊宿主上的 CastType 7 圆形分摊与 CastType 4/12 直线分摊执行抑制；
/// P0-6 CombatObjectiveBuilder 合并多眼渐进收紧、ThinIce/ForcedMarch 遵循 LearnedDeathwall/DynamicFloorGrid 与中段障碍采样；
/// Telemetry CombatRoutineService.LogExtendedNativeEvent 记录 TargetVfx(EventVfx) 到 combat-log-v1。
/// </summary>
[Collection(CombatLogCollection.Name)]
public sealed class EngineHostWiringRegressionTests : IDisposable
{
    private const ulong LocalPlayerId = 268637223UL;
    private const ulong AllyCarrierId = 268607326UL;
    private const ulong BossId = 1073782643UL;

    private readonly string _tempDir;

    public EngineHostWiringRegressionTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "ae4-engine-host-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        CombatLog.ClearCurrent();
    }

    public void Dispose()
    {
        CombatLog.ClearCurrent();
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static PlayerSnapshot MakePlayer(Vector3 pos) =>
        new(LocalPlayerId, JobId.Gunbreaker, 100, pos, 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true)
        {
            Role = JobRole.Tank,
            PartyPosition = PartyPosition.ST
        };

    private static PartyMemberSnapshot MakePartyMember(byte slot, ulong id, Vector3 pos, JobId job, JobRole role) =>
        new(slot, id, job, 100, 80_000u, 80_000u, 10_000u, 10_000u, false)
        {
            PositionYalms = pos,
            IsTargetable = true,
            Role = role
        };

    private static EntitySnapshot MakeHostileEntity(
        ulong entityId,
        uint dataId,
        Vector3 pos,
        float facingRad = 0f,
        uint castActionId = 0u,
        ulong castTargetId = 0UL,
        long castRemMs = 0L) =>
        new(entityId, dataId, CombatEntityCategory.Hostile, pos, 2.0f, facingRad,
            true, castActionId != 0u,
            castActionId != 0u ? castActionId : null,
            castActionId != 0u ? castRemMs : null,
            false, false, true, false,
            100_000u, 100_000u, 0u, 0u,
            castTargetId != 0UL ? castTargetId : null)
        {
            ObjectKind = EntityObjectKind.BattleNpc,
            CastTargetObjectId = castTargetId != 0UL ? castTargetId : null,
            CastTotalMs = castActionId != 0u ? Math.Max(500L, castRemMs + 2000L) : null
        };

    private static IMemApiData CreateGeometryData(params (uint ActionId, ActionGeometryInfo Info)[] entries)
    {
        var map = new Dictionary<uint, ActionGeometryInfo>();
        foreach (var (id, info) in entries)
            map[id] = info;

        return DispatchProxyStub.Create<IMemApiData>((method, args) =>
        {
            if (method.Name == nameof(IMemApiData.TryGetActionGeometry) && args is { Length: 2 } && args[0] is uint aid)
            {
                if (map.TryGetValue(aid, out var info))
                {
                    args[1] = info;
                    return true;
                }
                args[1] = default(ActionGeometryInfo);
                return false;
            }
            return DispatchProxyStub.Default(method.ReturnType);
        });
    }

    [Fact]
    public void WalkAndFacingArbiterSystem_TightMandatoryPointAnchorInHardConstraints_SetsTightArrivalTolerance()
    {
        var anchor = new Vector2(100f, 100f);
        var playerPos = new Vector2(100.20f, 100f);
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateRect(anchor, 20f, 20f));
        var hardConstraints = HardConstraintBuffer.Empty;
        var anchorGoal = GoalSpec.CreatePointAnchor(anchor, deadbandYalms: 0.10f, requiresExactOccupancy: true) with { DeadlineSec = 15f };
        hardConstraints.TryAdd(HardConstraintEntry.FromGoal(in anchorGoal, HardConstraintPriority.Critical));

        var state = SolverPlayerState.Standing(playerPos, moveSpeedYalmsPerSec: 6.0f);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var result = solver.Solve(
            ws,
            in domain,
            ReadOnlySpan<HazardPrimitive>.Empty,
            in hardConstraints,
            CombatValueField.None,
            in state,
            nowSec: 10f,
            SolverConfig.Default);

        Assert.True(result.PlanNeedsMove);

        var perception = new PerceptionFrameSnapshot
        {
            NowSec = 10f,
            PlayerPos3D = new Vector3(playerPos.X, 0f, playerPos.Y),
            PlayerXZ = playerPos,
            IsFrameExecutable = true
        };
        // 仅通过 HardConstraints 下发紧公差 PointAnchor，旧 SolverGoal 为 None。
        var objective = new CombatObjectiveFrameOutput
        {
            SolverGoal = GoalSpec.None(),
            GoalIsMandatory = false,
            HardConstraints = hardConstraints,
            PlayerState = state
        };
        var solveOut = new TacticalSolveFrameOutput { Result = result };
        var latencyBudget = default(LatencyBudgetModel);
        var gate = default(GuardGateOutput);
        var actuationOut = default(MechanicsActuationOutput);

        var req = WalkAndFacingArbiterSystem.BuildMicroRequest(
            in perception,
            in objective,
            in solveOut,
            in domain,
            ReadOnlySpan<HazardPrimitive>.Empty,
            ReadOnlySpan<ForbiddenFacingArc>.Empty,
            in latencyBudget,
            in gate,
            in actuationOut,
            controlMove: true,
            takeoverActive: true,
            hasActiveHazardOrBranch: false,
            hasActiveBranchMask: false,
            mobilityRequestedPreFacing: false,
            holdPositionForPreFacing: false,
            effectiveLockedFacingRad: null,
            safetyMarginYalms: 0.35f);

        Assert.True(req.IsActive);
        Assert.NotNull(req.ArrivalToleranceYalms);
        Assert.True(
            req.ArrivalToleranceYalms!.Value <= 0.15f,
            $"HardConstraints tight PointAnchor must propagate ArrivalToleranceYalms <= 0.15f, got {req.ArrivalToleranceYalms.Value}.");
    }

    [Fact]
    public void AutoHazardSensor_SuppressesCastType7CircleStackAndCastType4LineStackTargetingActiveCarriers()
    {
        const uint aidCircleStackCt7 = 41001u;
        const uint aidLineStackCt4 = 41002u;
        const uint aidLineStackCt12 = 41003u;
        const uint iconCircleStack = 161u;
        const uint iconLineStack = 525u;

        var data = CreateGeometryData(
            (aidCircleStackCt7, new ActionGeometryInfo(CastType: 7, EffectRange: 6, XAxisModifier: 0, Range: 30, TargetArea: false, OmenId: 0)),
            (aidLineStackCt4, new ActionGeometryInfo(CastType: 4, EffectRange: 40, XAxisModifier: 8, Range: 30, TargetArea: false, OmenId: 0)),
            (aidLineStackCt12, new ActionGeometryInfo(CastType: 12, EffectRange: 40, XAxisModifier: 8, Range: 30, TargetArea: false, OmenId: 0)));
        var sensor = new AutoHazardSensor(data);

        var carrier = MakePartyMember(1, AllyCarrierId, new Vector3(105f, 0f, 100f), JobId.WhiteMage, JobRole.Healer);
        var player = MakePlayer(new Vector3(100f, 0f, 100f));

        // 先通过通用分摊头标（161 圆形分摊 / 525 直线分摊）激活分摊宿主追踪。
        var evs = new CombatEvent[]
        {
            new(CombatEventKind.Headmarker, BossId, iconCircleStack, 10_000L, SourceOrdinal: 0, SourceSequence: 1, TargetObjectId: AllyCarrierId),
            new(CombatEventKind.Headmarker, BossId, iconLineStack, 10_000L, SourceOrdinal: 1, SourceSequence: 2, TargetObjectId: AllyCarrierId)
        };
        var markFrame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 1231u, 1UL),
            Player = player,
            Party = new[] { carrier },
            Events = new CombatEventBatch(9_900L, 10_000L, new EventLoss(EventLossKind.Complete, null), evs)
        };
        Span<HazardPrimitive> dest = new HazardPrimitive[8];
        _ = sensor.SenseHazards(in markFrame, dest, nowSec: 10.0f);

        // 随后敌方对活跃分摊宿主施放 CastType 7 圆形分摊与 CastType 4/12 直线分摊，均应被抑制。
        var casters = new[]
        {
            MakeHostileEntity(BossId, 9001u, new Vector3(100f, 0f, 90f), castActionId: aidCircleStackCt7, castTargetId: AllyCarrierId, castRemMs: 3000L),
            MakeHostileEntity(BossId + 1UL, 9002u, new Vector3(100f, 0f, 90f), castActionId: aidLineStackCt4, castTargetId: AllyCarrierId, castRemMs: 3000L),
            MakeHostileEntity(BossId + 2UL, 9003u, new Vector3(100f, 0f, 90f), castActionId: aidLineStackCt12, castTargetId: AllyCarrierId, castRemMs: 3000L)
        };
        var castFrame = new CombatFrame
        {
            Header = new CombatFrameHeader(11_000L, 1231u, 1UL),
            Player = player,
            Party = new[] { carrier },
            Entities = casters
        };
        var count = sensor.SenseHazards(in castFrame, dest, nowSec: 11.0f);
        Assert.Equal(0, count);
    }

    [Fact]
    public void CombatObjectiveBuilder_TightenCombinedGazeArcs_MatchesSyncRealtimeGuardOnThreeEyeFullCircle()
    {
        // 3 个均匀分布的宽弧（120° 间隔、半角 0.40π）跨 Gazes + ForbiddenFacingArcs 覆满整圆 360°。
        Span<ForbiddenFacingArc> combined =
        [
            new ForbiddenFacingArc { CenterAngleRad = 0f, HalfAngleRad = MathF.PI * 0.40f, ActivateAtSec = 10f, ExpireAtSec = 10.25f },
            new ForbiddenFacingArc { CenterAngleRad = MathF.PI * 2f / 3f, HalfAngleRad = MathF.PI * 0.40f, ActivateAtSec = 10f, ExpireAtSec = 10.25f },
            new ForbiddenFacingArc { CenterAngleRad = -MathF.PI * 2f / 3f, HalfAngleRad = MathF.PI * 0.40f, ActivateAtSec = 10f, ExpireAtSec = 10.25f }
        ];

        CombatObjectiveBuilder.TightenCombinedGazeArcs(combined);

        // 收紧后每条弧半角应 <= 0.30π，从而在 3 眼间留出安全角隙，与 SyncRealtimeGuard 保持一致。
        for (var i = 0; i < combined.Length; i++)
            Assert.True(combined[i].HalfAngleRad <= MathF.PI * 0.30f + 1e-4f);
    }

    [Fact]
    public void CombatObjectiveBuilder_ThinIceAndForcedMarch_HonorLearnedDeathwallAndTransitVoidzonesOnUnboundedArena()
    {
        var learned = ArenaBounds.CreateRect(new Vector2(100f, 100f), 10f, 10f);
        var unboundedWithDeathwall = new WalkableDomain(
            ArenaBounds.CreateUnbounded(),
            corridorPatch: null,
            floorGrid: null,
            learnedDeathwall: learned);

        // 1. ThinIce 在 Arena=Unbounded 但存在 LearnedDeathwall 时，朝东滑出 [90,110] 必须判为不安全，且 stopAtWall 会夹紧至东壁内侧。
        CombatObjectiveBuilder.EvaluateThinIceSlide(
            playerXZ: new Vector2(106f, 100f),
            facingRad: MathF.PI * 0.5f,
            slideDistanceYalms: 10f,
            in unboundedWithDeathwall,
            ReadOnlySpan<HazardPrimitive>.Empty,
            evalSec: 10f,
            safetyMarginYalms: 0.25f,
            out _,
            out var unboundedCliffSafe,
            stopAtWall: false);
        Assert.False(unboundedCliffSafe);

        CombatObjectiveBuilder.EvaluateThinIceSlide(
            playerXZ: new Vector2(106f, 100f),
            facingRad: MathF.PI * 0.5f,
            slideDistanceYalms: 10f,
            in unboundedWithDeathwall,
            ReadOnlySpan<HazardPrimitive>.Empty,
            evalSec: 10f,
            safetyMarginYalms: 0.25f,
            out var clampedLanding,
            out var clampedSafe,
            stopAtWall: true);
        Assert.True(clampedSafe);
        Assert.True(learned.ContainsPlayer(clampedLanding));

        // 2. ThinIce 滑行中段穿过持久毒池时即使落点安全也必须判为不安全。
        var boundedDomain = WalkableDomain.FromArena(ArenaBounds.CreateRect(new Vector2(100f, 100f), 20f, 20f));
        var midVoidzone = HazardPrimitive.CreateCircle(
            origin: new Vector2(105f, 100f),
            radiusYalms: 2f,
            startSec: 5f,
            endSec: 20f) with { BlocksKnockbackTransit = true };
        CombatObjectiveBuilder.EvaluateThinIceSlide(
            playerXZ: new Vector2(100f, 100f),
            facingRad: MathF.PI * 0.5f,
            slideDistanceYalms: 10f,
            in boundedDomain,
            [midVoidzone],
            evalSec: 10f,
            safetyMarginYalms: 0.25f,
            out _,
            out var throughVoidzoneSafe,
            stopAtWall: false);
        Assert.False(throughVoidzoneSafe);

        // 3. TryResolvePreLockForcedMarchFacing 在 Arena=Unbounded 但存在 LearnedDeathwall 时自动求解安全朝向。
        var fmSpec = new KinematicsSpec
        {
            Kind = KinematicsKind.ForcedMarch,
            DirectionRad = MathF.PI * 0.5f,
            DistanceYalms = 8f,
            EndSec = 10.5f,
            SolveOptimalFacing = true
        };
        var budget = default(LatencyBudgetModel);
        var locked = CombatObjectiveBuilder.TryResolvePreLockForcedMarchFacing(
            [fmSpec],
            localPlayerSlot: 0,
            playerXZ: new Vector2(108f, 100f),
            currentFacingRad: MathF.PI * 0.5f,
            in unboundedWithDeathwall,
            ReadOnlySpan<HazardPrimitive>.Empty,
            nowSec: 10.2f,
            safetyMarginYalms: 0.5f,
            in budget,
            out var solvedFacing);
        Assert.True(locked);
        var fmLanding = new Vector2(108f, 100f) + (MechanicsMath.DirectionFromFacing(solvedFacing) * 8f);
        Assert.True(learned.ContainsPlayer(fmLanding), $"ForcedMarch landing {fmLanding} must stay inside LearnedDeathwall.");
    }

    [Fact]
    public void CombatRoutineService_LogExtendedNativeEvent_WritesTargetVfxAsEventVfxToCombatLogV1()
    {
        var clock = new StubClock(50_000L);
        using var session = new CombatLogSession(_tempDir, "1.0.0-test", clock);
        CombatLog.SetCurrent(session);
        var startInfo = new CombatLogStartInfo(
            TerritoryId: 1231,
            ContentId: 991,
            DutyName: "M4N",
            JobId: "Gunbreaker",
            JobCode: "gnb",
            RotationKey: "gnb-ai",
            RotationName: "GnbAI",
            RuntimeSessionId: 1,
            Trigger: CombatStartTrigger.InCombat,
            EncounterTimeline: null,
            JobTimeline: null,
            VerboseLog: true,
            CoreVersion: "1.0.0-test",
            StartedAtMonoMs: 50_000L);
        session.BeginFight(in startInfo);
        var logPath = session.ActiveFilePath!;
        Assert.NotNull(logPath);

        var bossEntity = MakeHostileEntity(BossId, 16995u, new Vector3(114.977f, 0f, 99.992f), facingRad: 3.142f);
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(50_100L, 1231u, 1UL),
            Player = MakePlayer(new Vector3(115f, 0f, 102f)),
            Entities = new[] { bossEntity }
        };
        var vfxEvent = new ExtendedCombatEvent(
            ExtendedCombatEventKind.TargetVfx,
            ActorObjectId: BossId,
            ActionId: 0x091Au,
            ObservedAtMs: 50_100L,
            TargetObjectId: LocalPlayerId,
            Param1: 0x091Au,
            Param2: 2u);

        CombatRoutineService.LogExtendedNativeEvent(in frame, in vfxEvent);
        session.EndFight(CombatEndReason.CombatEnded);

        var lines = File.ReadAllLines(logPath);
        JsonElement? matched = null;
        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;
            using var doc = JsonDocument.Parse(line);
            if (doc.RootElement.TryGetProperty("ev", out var evProp)
                && evProp.GetString() == "enc.event"
                && doc.RootElement.TryGetProperty("d", out var dProp)
                && dProp.TryGetProperty("kind", out var kindProp)
                && kindProp.GetString() == "EventVfx")
            {
                matched = doc.RootElement.Clone();
                break;
            }
        }

        Assert.NotNull(matched);
        var d = matched!.Value.GetProperty("d");
        Assert.Equal("EventVfx", d.GetProperty("kind").GetString());
        Assert.Equal(BossId, d.GetProperty("actorId").GetUInt64());
        Assert.Equal((long)0x091Au, d.GetProperty("actionId").GetInt64());
        Assert.Equal(LocalPlayerId, d.GetProperty("targetId").GetUInt64());
        Assert.Equal(2L, d.GetProperty("aux").GetInt64());
        Assert.Equal(16995L, d.GetProperty("actorDataId").GetInt64());
    }

    [Fact]
    public void EncounterPerceptionPipeline_ScriptBoundsFallback_SyncsSnapshotArenaToUnbounded()
    {
        const uint territoryId = 98761u;
        var dutyDir = Path.Combine(_tempDir, "fallback_pack");
        var scriptDir = Path.Combine(dutyDir, "duties", "fallback_test", "scripts");
        var manifestDir = Path.Combine(dutyDir, "global", "duties");
        Directory.CreateDirectory(scriptDir);
        Directory.CreateDirectory(manifestDir);

        var manifest = new DutyManifest
        {
            Entries =
            [
                new DutyManifestEntry
                {
                    DutyKey = "fallback_test",
                    TerritoryId = territoryId,
                    HasCustomScript = true,
                    ScriptDirectory = "duties/fallback_test/scripts"
                }
            ]
        };
        File.WriteAllText(Path.Combine(manifestDir, "manifest.json"), JsonSerializer.Serialize(manifest));
        File.WriteAllText(Path.Combine(scriptDir, "FallbackTestEncounterScript.cs"),
            $$"""
            using System.Numerics;
            using AEAssist4.Mechanics;
            namespace AEAssist4.Duties.FallbackTest;
            public sealed class FallbackTestEncounterScript : EncounterModule, IEncounterScript
            {
                public string DutyKey => "fallback_test";
                public uint TerritoryId => {{territoryId}}u;
                public FallbackTestEncounterScript() : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 8f, 8f)) { }
                protected override EncounterStateMachine BuildStateMachine()
                {
                    var b = new EncounterStateMachineBuilder();
                    b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
                    return b.Build();
                }
                public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
            }
            """);

        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.CustomDutiesDirectory = dutyDir;

        var clock = new StepComputeClock();
        using var host = new EncounterHost(config, computeClock: clock);
        Assert.True(host.PrewarmTerritoryForReplay(territoryId, TimeSpan.FromSeconds(30)));

        var grid = new DynamicFloorGrid();
        var sampler = new DynamicFloorSampler(new FlatSolidCollision(), grid, clock);
        var validator = new ArenaPhysicsValidator();
        var pipeline = new EncounterPerceptionPipeline(
            config,
            host,
            new AutoHazardSensor(new MockMemApiData()),
            dynamicFloorSampler: sampler,
            arenaPhysicsValidator: validator);

        // 玩家持续站在脚本矩形 [92,108] 之外但物理地面为实心的 (115, 100) 超过 1.5s，触发 IsScriptBoundsFallbackActive。
        var boss = MakeHostileEntity(BossId, 9001u, new Vector3(100f, 0f, 100f));
        PerceptionFrameSnapshot last = default;
        for (var i = 0; i < 80; i++)
        {
            clock.ElapsedMs = 1_000L + (i * 100L);
            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(clock.ElapsedMs, territoryId, 1UL),
                Player = MakePlayer(new Vector3(115f, 0f, 100f)),
                Entities = new[] { boss },
                Encounter = new EncounterSnapshot
                {
                    TerritoryId = territoryId,
                    InCombat = true,
                    InBossBattle = true,
                    CombatElapsedMs = clock.ElapsedMs
                }
            };
            last = pipeline.EnsurePerceivedForFrame(in frame);
        }

        Assert.True(grid.HasCompletedInitialScan);
        Assert.True(validator.IsScriptBoundsFallbackActive);
        Assert.True(last.Domain.Arena.IsUnbounded);
        Assert.True(last.Arena.IsUnbounded, "PerceptionFrameSnapshot.Arena must sync to Unbounded when script bounds fallback is active.");
        Assert.True(pipeline.LastArenaBounds.IsUnbounded);

        // 回到脚本场地内 (100, 100) 后自动恢复脚本场地边界。
        clock.ElapsedMs += 100L;
        var recoverFrame = new CombatFrame
        {
            Header = new CombatFrameHeader(clock.ElapsedMs, territoryId, 1UL),
            Player = MakePlayer(new Vector3(100f, 0f, 100f)),
            Entities = new[] { boss },
            Encounter = new EncounterSnapshot
            {
                TerritoryId = territoryId,
                InCombat = true,
                InBossBattle = true,
                CombatElapsedMs = clock.ElapsedMs
            }
        };
        var recovered = pipeline.EnsurePerceivedForFrame(in recoverFrame);
        Assert.False(validator.IsScriptBoundsFallbackActive);
        Assert.False(recovered.Arena.IsUnbounded);
    }

    private sealed class StubClock(long elapsedMs) : IClock
    {
        public long ElapsedMs => elapsedMs;
        public long ElapsedMicroseconds => elapsedMs * 1000L;
        public DateTime UtcNow => new(2026, 12, 30, 18, 0, 0, DateTimeKind.Utc);
    }

    private sealed class StepComputeClock : AEAssist4.Mechanics.IComputeClock
    {
        public long ElapsedMs { get; set; }
        public long ElapsedMicroseconds => ElapsedMs * 1000L;
    }

    private sealed class FlatSolidCollision : IMemApiCollision
    {
        public bool IsAvailable => true;

        public bool TryRaycast(Vector3 origin, Vector3 direction, float maxDistance, out CollisionRaycastHit hit)
        {
            hit = new CollisionRaycastHit(new Vector3(origin.X, 0f, origin.Z), Vector3.UnitY, MathF.Abs(origin.Y), 0UL);
            return true;
        }

        public bool TryProbeFloor(
            Vector2 worldXZ,
            float referenceY,
            out CollisionRaycastHit hit,
            float probeUpYalms = 1.5f,
            float maxDropYalms = 4.0f,
            float minNormalY = 0.7f)
        {
            hit = new CollisionRaycastHit(new Vector3(worldXZ.X, 0f, worldXZ.Y), Vector3.UnitY, probeUpYalms, 0UL);
            return true;
        }

        public bool TryProbeHorizontalBarrier(
            Vector2 fromXZ,
            Vector2 toXZ,
            float referenceY,
            out CollisionRaycastHit hit,
            float waistHeightYalms = 0.9f)
        {
            hit = default;
            return false;
        }
    }
}
