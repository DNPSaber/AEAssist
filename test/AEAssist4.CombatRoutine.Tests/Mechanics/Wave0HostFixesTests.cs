using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Mechanics;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Plugin;
using Xunit;
using static AEAssist4.CombatRoutine.Tests.SchedulerScaffold;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>Wave 0 宿主侧机制与施法保护回归测试（ForcedMarch 避险重解、Gaze ForwardOffset/3眼收紧/StatusGaze、读条结束自动转向断条保护、Moogle 策略归一化）。</summary>
public sealed class Wave0HostFixesTests
{
    private const ulong PlayerId = 0x3001UL;
    private const ulong BossId = 0x4001UL;

    // ───────────────────────── P0-1 Host ForcedMarch Hazard Avoidance ─────────────────────────

    [Theory]
    [InlineData(0f)]
    [InlineData(MathF.PI)]
    [InlineData(MathF.PI * 0.5f)]
    [InlineData(-MathF.PI * 0.5f)]
    public void CombatObjectiveBuilder_TryResolvePreLockForcedMarchFacing_AvoidsActiveAoEHazard(float offsetRad)
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var playerXZ = Vector2.Zero;
        // Player initially faces so that marching with offsetRad heads directly into (0, 10) hazard.
        var initialFacing = MechanicsMath.NormalizeSignedAngle(0f - offsetRad);

        ReadOnlySpan<KinematicsSpec> marches =
        [
            new KinematicsSpec
            {
                Kind = KinematicsKind.ForcedMarch,
                OriginXZ = playerXZ,
                DirectionRad = initialFacing,
                MarchDirectionOffsetRad = offsetRad,
                SolveOptimalFacing = true,
                DistanceYalms = 10f,
                StartSec = 10f,
                EndSec = 14.1f,
                TargetPartyMask = PartyBitMask.FromSlot(0)
            }
        ];
        ReadOnlySpan<HazardPrimitive> activeHazards =
        [
            HazardSpec.Circle(new Vector2(0f, 10f), radiusYalms: 8f, startSec: 13f, endSec: 18f, dangerWeight: 5f).ToPrimitive()
        ];

        var locked = CombatObjectiveBuilder.TryResolvePreLockForcedMarchFacing(
            marches,
            localPlayerSlot: 0,
            playerXZ,
            initialFacing,
            in domain,
            activeHazards,
            nowSec: 14.0f,
            safetyMarginYalms: 0.5f,
            LatencyBudgetModel.Default,
            out var lockedFacingRad);

        Assert.True(locked);
        var actualLanding = playerXZ + (MechanicsMath.DirectionFromFacing(lockedFacingRad + offsetRad) * 10f);
        Assert.True(arena.ContainsPlayer(actualLanding), $"Landing {actualLanding} outside arena.");
        Assert.True(
            activeHazards[0].SignedDistanceAt(actualLanding, 14.1f) >= 0.5f,
            $"Expected locked facing {lockedFacingRad:F2} (offset {offsetRad:F2}) to avoid AoE at (0,10) r=8; landed at {actualLanding}.");
    }

    // ───────────────────────── P0-2 Host Gaze ForwardOffset / 3-Eye / StatusGaze ─────────────────────────

    [Fact]
    public void BuildGazeForbiddenArcs_HonorsForwardOffsetRad_AndPreservesAutoGazeRadialFallback()
    {
        // Eye at North (0, -10) -> angleToOrigin = π.
        // ForwardOffsetRad = +π/2 (Left side must not face North eye):
        //   facing + π/2 = π => forbidden player facing center = +π/2 (East).
        ReadOnlySpan<KinematicsSpec> normalOffset =
        [
            new KinematicsSpec
            {
                Kind = KinematicsKind.Gaze,
                OriginXZ = new Vector2(0f, -10f),
                DirectionRad = MathF.PI * 0.5f,
                StartSec = 10f,
                EndSec = 14f,
                ExtraParam = 0
            }
        ];
        Span<ForbiddenFacingArc> arcs = stackalloc ForbiddenFacingArc[4];
        var count = CombatObjectiveBuilder.BuildGazeForbiddenArcs(normalOffset, Vector2.Zero, arcs);
        Assert.Equal(1, count);
        Assert.Equal(0f, MathF.Abs(MechanicsMath.WrapAngleRad(arcs[0].CenterAngleRad - (MathF.PI * 0.5f))), precision: 3);

        // Inverted open-weakness: Left side MUST face North eye -> safe facing = +π/2, forbidden center = -π/2.
        ReadOnlySpan<KinematicsSpec> invertedOffset =
        [
            new KinematicsSpec
            {
                Kind = KinematicsKind.Gaze,
                OriginXZ = new Vector2(0f, -10f),
                DirectionRad = MathF.PI * 0.5f,
                StartSec = 10f,
                EndSec = 14f,
                ExtraParam = 1
            }
        ];
        count = CombatObjectiveBuilder.BuildGazeForbiddenArcs(invertedOffset, Vector2.Zero, arcs);
        Assert.Equal(1, count);
        Assert.Equal(0f, MathF.Abs(MechanicsMath.WrapAngleRad(arcs[0].CenterAngleRad - (-MathF.PI * 0.5f))), precision: 3);

        // AutoHazardSensor emits IsRadial = true with DirectionRad = arc.CenterAngleRad as zero-distance fallback;
        // BuildGazeForbiddenArcs MUST NOT subtract DirectionRad when IsRadial == true.
        var caster = new EntitySnapshot(
            ObjectId: BossId, DataId: 1001u, Category: CombatEntityCategory.Hostile,
            PositionYalms: new Vector3(10f, 0f, 0f), HitboxRadiusYalms: 1f, FacingRadians: 0f,
            IsMoving: false, IsCasting: true, CastActionId: 12345u, CastRemainingMs: 2500L,
            IsTargetable: true, IsHostile: true, IsDead: false, InCombat: true,
            CurrentHp: 100u, MaxHp: 100u, CurrentMp: 0u, MaxMp: 0u, CurrentTargetObjectId: null);
        Assert.True(AutoHazardSensor.TryEmitAutoGazeHazard(
            in caster, 12345u, isAutoGaze: true, castRemainingSec: 2.5f, nowSec: 10f,
            playerXZ: Vector2.Zero, out var autoArc, out var autoSpec));
        ReadOnlySpan<KinematicsSpec> autoGazes = [autoSpec];
        count = CombatObjectiveBuilder.BuildGazeForbiddenArcs(autoGazes, Vector2.Zero, arcs);
        Assert.Equal(1, count);
        Assert.Equal(0f, MathF.Abs(MechanicsMath.WrapAngleRad(arcs[0].CenterAngleRad - autoArc.CenterAngleRad)), precision: 3);
    }

    [Fact]
    public void BuildGazeForbiddenArcs_ThreeEyes120DegreesApart_ProgressiveTighteningAvoidsFalseNoSafeArc()
    {
        // 3 eyes at 0°, +120°, -120° around player at origin.
        const float r = 12f;
        ReadOnlySpan<KinematicsSpec> threeGazes =
        [
            new KinematicsSpec { Kind = KinematicsKind.Gaze, SourceEntityId = 1UL, ActionId = 1u, OriginXZ = MechanicsMath.DirectionFromFacing(0f) * r, StartSec = 10f, EndSec = 14f },
            new KinematicsSpec { Kind = KinematicsKind.Gaze, SourceEntityId = 2UL, ActionId = 1u, OriginXZ = MechanicsMath.DirectionFromFacing(MechanicsMath.TwoPi / 3f) * r, StartSec = 10f, EndSec = 14f },
            new KinematicsSpec { Kind = KinematicsKind.Gaze, SourceEntityId = 3UL, ActionId = 1u, OriginXZ = MechanicsMath.DirectionFromFacing(-MechanicsMath.TwoPi / 3f) * r, StartSec = 10f, EndSec = 14f }
        ];
        Span<ForbiddenFacingArc> arcs = stackalloc ForbiddenFacingArc[4];
        var count = CombatObjectiveBuilder.BuildGazeForbiddenArcs(threeGazes, Vector2.Zero, arcs);
        Assert.Equal(3, count);
        // Must tighten from 0.40π to 0.30π so the 120° gaps remain open.
        Assert.Equal(MathF.PI * 0.30f, arcs[0].HalfAngleRad, precision: 3);

        // FacingConstraintSnapshot must NOT report false NoSafeArc: facing 180° (π) is directly between ±120° eyes and safe!
        var snapshot = new FacingConstraintSnapshot();
        snapshot.Begin(14.0f, available: true);
        for (var i = 0; i < count; i++)
        {
            Assert.True(snapshot.TryAddArc(new FacingArcObservation
            {
                CenterAngleRad = arcs[i].CenterAngleRad,
                HalfAngleRad = arcs[i].HalfAngleRad,
                ActivateAtSec = arcs[i].ActivateAtSec,
                ExpireAtSec = arcs[i].ExpireAtSec,
                Reason = FacingConstraintReason.Gaze,
                ObservationKey = (ulong)(100 + i)
            }));
        }
        snapshot.Seal(LatencyBudgetModel.Default);

        var verdictBetweenEyes = snapshot.Evaluate(new FacingActionPreview
        {
            TurnKind = FacingActionTurnKind.TargetFacing,
            TargetBearingRad = MathF.PI,
            AngularHalfWidthRad = 0f,
            StartSec = 14.0f,
            EndSec = 14.0f,
            DirectionKnown = true
        });
        Assert.Equal(FacingGateVerdict.Safe, verdictBetweenEyes.Verdict);
    }

    [Fact]
    public void StatusGazeComponent_InSink_OnlySuppressesNearExpiryWindowNotFullDebuffDuration()
    {
        var module = new TestModule();
        var comp = new StatusGazeComponent(module, statusId: 9001u, sourceMode: StatusGazeSourceMode.HostileActor);
        var player = new EncounterActor { EntityId = PlayerId, PositionYalms = Vector3.Zero, IsPlayer = true, IsLocalPlayer = true, PartySlot = 0 };
        var boss = new EncounterActor { EntityId = BossId, PositionYalms = new Vector3(0f, 0f, 10f), IsHostile = true };

        comp.OnStatusGain(in boss, new ActorStatusEvent { StatusId = 9001u, RemainingSec = 5.0f }, nowSec: 10.0f);

        // At t=11.0s (4.0s before expiry at 15.0s): sink MUST NOT freeze target-facing actions!
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(nowSec: 11.0f);
        var earlyWorld = new EncounterWorldView
        {
            NowSec = 11.0f, Player = player, PlayerSlot = 0, PrimaryBoss = boss, HasPrimaryBoss = true,
            Actors = [player, boss], Arena = module.CurrentBounds, RunState = module.RunState
        };
        comp.Update(in earlyWorld);
        comp.Emit(in earlyWorld, sink);
        Assert.Single(sink.Gazes.ToArray());
        Assert.False(sink.SuppressTargetFacingActions);

        Span<ForbiddenFacingArc> arcs = stackalloc ForbiddenFacingArc[2];
        var count = CombatObjectiveBuilder.BuildGazeForbiddenArcs(sink.Gazes, Vector2.Zero, arcs);
        Assert.Equal(1, count);
        Assert.Equal(15.0f, arcs[0].ActivateAtSec, precision: 3);
        Assert.Equal(15.25f, arcs[0].ExpireAtSec, precision: 3);

        // At t=14.80s (0.20s before expiry, inside 0.30s pre-lock): sink suppresses target-facing actions!
        sink.BeginFrame(nowSec: 14.80f);
        var nearWorld = earlyWorld with { NowSec = 14.80f };
        comp.Update(in nearWorld);
        comp.Emit(in nearWorld, sink);
        Assert.True(sink.SuppressTargetFacingActions);
    }

    // ───────────────────────── P1-1 Host Cast-Completion Auto-Face Guard ─────────────────────────

    [Fact]
    public void FacingGateEvaluator_ShouldCancelActiveCastForFacingGate_CancelsOnlyDangerousTargetFacingCompletions()
    {
        // Gaze toward North (+Z, bearing = 0) active at [11.0s, 11.25s] (pre-lock start = 10.70s).
        var gate = new FacingConstraintSnapshot();
        gate.Begin(10.0f, available: true);
        Assert.True(gate.TryAddArc(new FacingArcObservation
        {
            CenterAngleRad = 0f,
            HalfAngleRad = MathF.PI * 0.40f,
            ActivateAtSec = 11.0f,
            ExpireAtSec = 11.25f,
            Reason = FacingConstraintReason.Gaze,
            ObservationKey = 7001UL
        }));
        gate.Seal(LatencyBudgetModel.Default);

        var northBossFrame = MakeFrame(Vector3.Zero, new Vector3(0f, 0f, 8f), nowMs: 10_000L, castRemainingMs: 1_000L);
        var southBossFrame = MakeFrame(Vector3.Zero, new Vector3(0f, 0f, -8f), nowMs: 10_000L, castRemainingMs: 1_000L);

        // 1. Cast finishes at 11.0s directly inside forbidden North gaze -> MUST cancel!
        Assert.True(FacingGateEvaluator.ShouldCancelActiveCastForFacingGate(in northBossFrame, gate, BossId, 1_000L));

        // 2. Cast targets South boss (away from North eye) -> safe, MUST NOT cancel!
        Assert.False(FacingGateEvaluator.ShouldCancelActiveCastForFacingGate(in southBossFrame, gate, BossId, 1_000L));

        // 3. Cast finishes at 10.3s (before 10.35s pre-lock window) -> safe, MUST NOT cancel!
        Assert.False(FacingGateEvaluator.ShouldCancelActiveCastForFacingGate(in northBossFrame, gate, BossId, 300L));

        // 3b. Cast finishes at 10.4s (inside 650ms pre-lock window [10.35s, 11.25s]) -> MUST cancel!
        Assert.True(FacingGateEvaluator.ShouldCancelActiveCastForFacingGate(in northBossFrame, gate, BossId, 400L));

        // 4. Cast finishes at 12.0s (well after 11.25s expiry, window [11.7s, 12.0s]) -> safe, MUST NOT cancel!
        Assert.False(FacingGateEvaluator.ShouldCancelActiveCastForFacingGate(in northBossFrame, gate, BossId, 2_000L));

        // 5. Self-targeted or non-target cast -> MUST NOT cancel!
        Assert.False(FacingGateEvaluator.ShouldCancelActiveCastForFacingGate(in northBossFrame, gate, PlayerId, 1_000L));
        Assert.False(FacingGateEvaluator.ShouldCancelActiveCastForFacingGate(in northBossFrame, gate, 0UL, 1_000L));

        // 6. Unavailable or null gate -> MUST NOT cancel!
        Assert.False(FacingGateEvaluator.ShouldCancelActiveCastForFacingGate(in northBossFrame, null, BossId, 1_000L));
    }

    [Fact]
    public void CombatRoutineService_CancelsInProgressTargetCastWhenCompletionEntersFacingGateForbiddenArc()
    {
        var world = new SimulatedCombatWorld();
        var playerId = world.ReadPlayer()!.Value.ObjectId;
        Assert.True(world.TryReadCurrentTarget(out var targetSnap));
        var bossId = targetSnap.ObjectId!.Value;
        var source = new CastOverrideFrameSource(world, playerId, Vector3.Zero, bossId, new Vector3(0f, 0f, 8f));
        const uint fireIvId = 3577u;
        const uint medicaId = 124u;
        var activeCast = new BattleCastRead(fireIvId, 1, bossId, false);
        var cancelCalls = 0;

        var actions = DispatchProxyStub.Create<IMemApiAction>((method, _) => method.Name switch
        {
            nameof(IMemApiAction.ReadCurrentCast) => activeCast,
            nameof(IMemApiAction.CurrentCastingActionId) => activeCast.ActionId,
            nameof(IMemApiAction.TryCancelCast) => RecordCancel(),
            nameof(IMemApiAction.GetRemainingGCDMs) => 1_000f,
            nameof(IMemApiAction.GetGCDDurationMs) => 2_500f,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });

        var gate = new FacingConstraintSnapshot();
        var hintsProvider = new FacingGateHintsProvider(gate);
        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        var auras = CombatRoutineServiceStubs.Aura();
        var plugins = DispatchProxyStub.Create<IDalamudPluginInterface>((_, _) => null);

        using var service = CombatRoutineTestHost.Create(
            actions,
            auras,
            CombatRoutineServiceStubs.Client(),
            source,
            config,
            plugins,
            new EncounterTimelineLoader(),
            null,
            new WorldProbe(config, actions, auras),
            worldHintsProvider: hintsProvider);
        service.IsEnabled = true;

        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        // Advance clock and simulate an in-progress cast with 1000ms remaining.
        world.Advance(10_000);
        source.CastRemainingMs = 1_000L;

        // Gaze on North (+Z, bearing = 0) resolving at now + 0.90s -> cast completion at now + 1.00s falls inside [now + 0.60s, now + 1.15s].
        var nowSec = (float)(world.MonotonicTimeMs * 0.001d);
        gate.Begin(nowSec, available: true);
        gate.TryAddArc(new FacingArcObservation
        {
            CenterAngleRad = 0f,
            HalfAngleRad = MathF.PI * 0.40f,
            ActivateAtSec = nowSec + 0.90f,
            ExpireAtSec = nowSec + 1.15f,
            Reason = FacingConstraintReason.Gaze,
            ObservationKey = 8001UL
        });
        gate.Seal(LatencyBudgetModel.Default);

        // First verify self-targeted cast (Medica targeting player) is NOT cancelled!
        activeCast = new BattleCastRead(medicaId, 1, playerId, false);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(0, cancelCalls);

        // Now switch to target-facing Fire IV on North boss -> MUST cancel via TryCancelCast!
        world.Advance(50);
        source.CastRemainingMs = 950L;
        activeCast = new BattleCastRead(fireIvId, 1, bossId, false);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(1, cancelCalls);

        bool RecordCancel()
        {
            cancelCalls++;
            return true;
        }
    }

    // ───────────────────────── P0-3 AutoHazardSensor Headmarker Ownership Order ─────────────────────────

    [Fact]
    public void AutoHazardSensor_OwnedPartyStackHeadmarker_DoesNotEmitAutoStackGoal_WhileUnownedDoes()
    {
        const uint ownedStackIcon = 161u;
        const ulong allyId = 0x5002UL;
        var sensor = new AutoHazardSensor(new MockMemApiData());
        var hazards = new HazardPrimitive[16];
        var meta = new HazardMetadata[16];

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 100u, 1UL),
            Player = new PlayerSnapshot(
                ObjectId: PlayerId, JobId: JobId.BlackMage, Level: 100,
                PositionYalms: Vector3.Zero, FacingRadians: 0f,
                CurrentHp: 100u, MaxHp: 100u, CurrentMp: 10_000u, MaxMp: 10_000u,
                IsDead: false, InCombat: true),
            Party = new[]
            {
                new PartyMemberSnapshot { Slot = 0, ObjectId = PlayerId, JobId = JobId.BlackMage, Role = JobRole.MagicDps, PositionYalms = Vector3.Zero, CurrentHp = 100u, MaxHp = 100u, IsDead = false },
                new PartyMemberSnapshot { Slot = 1, ObjectId = allyId, JobId = JobId.WhiteMage, Role = JobRole.Healer, PositionYalms = new Vector3(8f, 0f, 0f), CurrentHp = 100u, MaxHp = 100u, IsDead = false }
            },
            Events = new CombatEventBatch(
                9_980L,
                10_000L,
                new EventLoss(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.Headmarker, BossId, ownedStackIcon, 10_000L, 1, 1UL, TargetObjectId: allyId) })
        };

        // 1. When script owns headmarker 161u, AutoHazardSensor MUST skip it before UpsertUniversalStackCarrier.
        ReadOnlySpan<uint> ownedHeadmarkers = [ownedStackIcon];
        sensor.SenseHazards(
            in frame, hazards, meta, nowSec: 10.0f,
            engineOwnedHeadmarkerIds: ownedHeadmarkers);
        Assert.False(sensor.TryBuildAutoStackGoal(in frame, nowSec: 10.0f, out _));

        // 2. When headmarker 161u is NOT owned by any script, AutoHazardSensor still emits UniversalStackCarrier AutoStackGoal.
        sensor.ResetTransientEvents(preserveSequenceCursors: false);
        sensor.SenseHazards(
            in frame, hazards, meta, nowSec: 10.0f,
            engineOwnedHeadmarkerIds: ReadOnlySpan<uint>.Empty);
        Assert.True(sensor.TryBuildAutoStackGoal(in frame, nowSec: 10.0f, out var autoGoal));
        Assert.Equal(allyId, autoGoal.TargetEntityId);
    }

    // ───────────────────────── P1-2 Host Strategy Profile Normalization ─────────────────────────

    [Theory]
    [InlineData("Moogle", MechanicsSettings.StrategyProfileMoogle)]
    [InlineData("moogle", MechanicsSettings.StrategyProfileMoogle)]
    [InlineData("cn_moogle", MechanicsSettings.StrategyProfileMoogle)]
    [InlineData("CN_MOOGLE", MechanicsSettings.StrategyProfileMoogle)]
    [InlineData("cn-moogle", MechanicsSettings.StrategyProfileMoogle)]
    public void MechanicsSettings_NormalizeStrategyProfileId_AliasesCnMoogleToMoogle(string input, string expected)
    {
        Assert.Equal(expected, MechanicsSettings.NormalizeStrategyProfileId(input));
    }

    private static CombatFrame MakeFrame(Vector3 playerPos, Vector3 targetPos, long nowMs, long castRemainingMs) => new()
    {
        Header = new CombatFrameHeader(nowMs, 100u, 1UL),
        Player = new PlayerSnapshot(
            ObjectId: PlayerId,
            JobId: JobId.BlackMage,
            Level: 100,
            PositionYalms: playerPos,
            FacingRadians: 0f,
            CurrentHp: 100u,
            MaxHp: 100u,
            CurrentMp: 10_000u,
            MaxMp: 10_000u,
            IsDead: false,
            InCombat: true,
            IsCasting: true,
            CastRemainingMs: castRemainingMs),
        CurrentTarget = new CurrentTargetSnapshot(BossId),
        Entities = new[]
        {
            new EntitySnapshot(BossId, 1001u, CombatEntityCategory.Hostile, targetPos, 1f, 0f, false, false, null, null, true, true, false, true, 100u, 100u, 0u, 0u, null)
        }
    };

    private sealed class TestModule : EncounterModule
    {
        public TestModule() : base(ArenaBoundsSpec.Circle(Vector2.Zero, 20f)) { }
    }

    private sealed class FacingGateHintsProvider(FacingConstraintSnapshot gate) : IWorldHintsProvider
    {
        public bool IsActiveFor(in CombatFrame frame) => true;
        public void Reset() { }

        public WorldHintsFrameOutput Evaluate(in CombatFrame frame, in WorldHintsReadOptions options) =>
            new(
                WorldHints: new WorldHints { IsAvailable = true, ForbiddenDirectionsActive = true },
                HoldCasts: false,
                ForceCancelCast: false,
                SuppressActions: false,
                SuppressTargetFacingActions: false,
                MaxCastTimeMs: null,
                RaidwideAtMs: null,
                TankBusterAtMs: null,
                KnockbackAtMs: null,
                ShouldCleanseMask: 0,
                TankBusterPlayersMask: 0,
                HasActiveModule: true,
                IsExclusive: true,
                FacingGate: gate);
    }

    private sealed class CastOverrideFrameSource(
        SimulatedCombatWorld inner,
        ulong playerId,
        Vector3 playerPos,
        ulong bossId,
        Vector3 bossPos) : ICombatFrameSnapshotSource
    {
        public long? CastRemainingMs { get; set; }

        public long MonotonicTimeMs => inner.MonotonicTimeMs;
        public CombatFrameHeader ReadHeader(long sampledAtMs) => inner.ReadHeader(sampledAtMs);
        public PlayerSnapshot? ReadPlayer() => inner.ReadPlayer() is { } p
            ? p with { ObjectId = playerId, PositionYalms = playerPos, IsCasting = CastRemainingMs > 0L, CastRemainingMs = CastRemainingMs }
            : null;
        public bool TryReadCurrentTarget(out CurrentTargetSnapshot target) => inner.TryReadCurrentTarget(out target);
        public bool TryCopyEntities(Span<EntitySnapshot> destination, out int count)
        {
            if (!inner.TryCopyEntities(destination, out count))
                return false;
            var foundBoss = false;
            for (var i = 0; i < count; i++)
            {
                if (destination[i].ObjectId == bossId)
                {
                    destination[i] = destination[i] with { PositionYalms = bossPos };
                    foundBoss = true;
                }
            }
            if (!foundBoss && count < destination.Length)
            {
                destination[count++] = new EntitySnapshot(
                    bossId, 1001u, CombatEntityCategory.Hostile, bossPos, 1f, 0f,
                    false, false, null, null, true, true, false, true, 100u, 100u, 0u, 0u, null);
            }
            return true;
        }
        public bool TryCopyParty(Span<PartyMemberSnapshot> destination, out int count) => inner.TryCopyParty(destination, out count);
        public bool TryCopyStatuses(Span<StatusSnapshot> destination, out int count) => inner.TryCopyStatuses(destination, out count);
        public bool TryReadGauge(out JobGaugePayload gauge) => inner.TryReadGauge(out gauge);
        public bool TryReadEncounter(out EncounterSnapshot encounter) => inner.TryReadEncounter(out encounter);
        public bool TryCopyActionStates(ReadOnlySpan<ActionSamplerEntry> entries, Span<ActionStateSnapshot> destination, out int count)
            => inner.TryCopyActionStates(entries, destination, out count);
        public bool SupportsEnemyList => inner.SupportsEnemyList;
        public bool TryCopyEnemyList(Span<EnemyListEntry> destination, out int count) => inner.TryCopyEnemyList(destination, out count);
        public void OnPublished() => inner.OnPublished();
        public bool TryReadLiveEntity(ulong objectId, out EntitySnapshot entity)
        {
            if (inner.TryReadLiveEntity(objectId, out entity))
            {
                if (objectId == bossId)
                    entity = entity with { PositionYalms = bossPos };
                return true;
            }
            return false;
        }
        public int CopyEvents(long windowStartMs, long windowEndMs, Span<CombatEvent> destination, out EventLoss loss)
            => inner.CopyEvents(windowStartMs, windowEndMs, destination, out loss);
    }

    private static CombatRoutineHotkeys CreateHotkeys(RecordingDispatcher dispatcher) =>
        new(new RotationUiService(), dispatcher, new RecordingInput
        {
            State = new(IsFocused: true, IsTyping: false, IsPaused: false, InCombat: true,
                PressedKeys: new HashSet<int>(), Control: false, Shift: false, Alt: false)
        }, new HotkeyCapture());
}
