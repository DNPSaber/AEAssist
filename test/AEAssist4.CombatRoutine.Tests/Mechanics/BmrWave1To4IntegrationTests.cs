using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.OnlineData;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.TargetSelector;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>覆盖 BMR Wave 1–3 导入的机制组件、几何、目录、调度门控、感知传感器与野外/深宫/探索辅助回归测试。</summary>
[Collection(RuntimePerfCollection.Name)]
public sealed class BmrWave1To4IntegrationTests
{
    private const ulong LocalPlayerId = 0x1001UL;
    private const ulong AllyId = 0x1002UL;
    private const ulong BossId = 0x2001UL;

    private sealed class StubEncounterModule : EncounterModule
    {
        public StubEncounterModule(ArenaBoundsSpec bounds) : base(bounds) { }
    }

    private sealed class RecordingSink : IMechanicSink
    {
        public readonly List<HazardSpec> Hazards = [];
        public readonly List<KinematicsSpec> Kinematics = [];
        public readonly List<CombatHintSpec> Hints = [];
        public readonly List<ForbiddenFacingArc> ForbiddenFacing = [];
        public readonly List<RadarMarkerSpec> RadarMarkers = [];

        public void SubmitHazard(in HazardSpec hazard) => Hazards.Add(hazard);
        public void SetArenaBounds(in ArenaBoundsSpec bounds) { }
        public void SubmitGoal(in GoalHintSpec goal) { }
        public void SubmitSlotAssignment(in SlotAssignmentSpec assignment) { }
        public void SubmitCoupledBand(in CoupledBandSpec band) { }
        public void SubmitTemporalAnchor(in TemporalAnchorSpec anchor) { }
        public void SubmitCloneProjection(in CloneProjectionSpec clone) { }
        public void SubmitDebuffWave(in DebuffWaveSpec wave) { }
        public void SubmitTrailingWave(in TrailingWaveSpec wave) { }
        public void SubmitKinematicsOverride(in KinematicsSpec kinematics) => Kinematics.Add(kinematics);
        public void SubmitSprintWindow(in SprintWindowSpec sprintWindow) { }
        public void SubmitPriorityTarget(in PriorityTargetSpec priorityTarget) { }
        public void SubmitRadarMarker(in RadarMarkerSpec marker) => RadarMarkers.Add(marker);
        public void SubmitCombatHint(in CombatHintSpec hint) => Hints.Add(hint);
        public void SetBranchState(byte activeBranchMask, bool hasResolvedBranch, byte resolvedBranchId) { }
        public void RegisterOwnedActionId(uint actionId) { }
        public void RegisterOwnedHeadmarkerId(uint headmarkerId) { }
        public void RegisterOwnedTetherId(uint tetherId) { }
        public void SubmitForbiddenFacingArc(in ForbiddenFacingArc arc) => ForbiddenFacing.Add(arc);
    }

    private static EntitySnapshot MakeEntity(
        ulong objectId,
        uint dataId = 9001u,
        Vector3? position = null,
        float facing = 0f,
        bool isHostile = true,
        bool isDead = false,
        bool isTargetable = true,
        bool inCombat = true,
        bool isCasting = false,
        uint? castActionId = null,
        long? castRemainingMs = null,
        bool? isDummy = null) =>
        new(
            ObjectId: objectId,
            DataId: dataId,
            Category: isHostile ? CombatEntityCategory.Hostile : CombatEntityCategory.Friendly,
            PositionYalms: position,
            HitboxRadiusYalms: 1f,
            FacingRadians: facing,
            IsMoving: false,
            IsCasting: isCasting,
            CastActionId: castActionId,
            CastRemainingMs: castRemainingMs,
            IsTargetable: isTargetable,
            IsHostile: isHostile,
            IsDead: isDead,
            InCombat: inCombat,
            CurrentHp: 100u,
            MaxHp: 100u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: null)
        {
            IsDummy = isDummy
        };

    private static EncounterWorldView MakeWorld(
        float nowSec,
        EncounterActor player,
        ReadOnlySpan<EncounterActor> actors,
        ReadOnlySpan<EncounterActor> party,
        ArenaBoundsSpec bounds)
    {
        var playerSlot = -1;
        for (var i = 0; i < party.Length; i++)
        {
            if (party[i].EntityId == player.EntityId)
            {
                playerSlot = i;
                break;
            }
        }
        return new EncounterWorldView
        {
            NowSec = nowSec,
            DeltaSec = 0.016f,
            Player = player,
            PlayerSlot = playerSlot,
            Actors = actors.ToArray(),
            Party = party.ToArray(),
            Statuses = [],
            Arena = bounds,
            RunState = new EncounterRunState()
        };
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln"))
                && Directory.Exists(Path.Combine(dir.FullName, "data", "packs", "_official", "duties", "overworld")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate repository root containing data/packs/_official/duties/overworld.");
    }

    // 1. ThinIce + Misdirection (incl. Spinning 2973u) + CombatHintsComponent TargetPartyMask + DirectionalParry multi-side
    [Fact]
    public void ThinIceUsesExtraParamDistanceAndFacingLockAndClearsOnStatusLose()
    {
        var bounds = ArenaBoundsSpec.Circle(Vector2.Zero, 20f);
        var module = new StubEncounterModule(bounds);
        var comp = new ThinIceComponent(module, statusId: 911u, slideDistanceYalms: 10f, stopAtWall: true, createForbiddenZones: true);
        var player = new EncounterActor { EntityId = LocalPlayerId, IsPlayer = true, IsLocalPlayer = true, PositionYalms = new Vector3(0f, 0f, 5f) };
        var world = MakeWorld(1f, player, [player], [player], bounds);

        comp.OnStatusGain(in player, new ActorStatusEvent { StatusId = 911u, RemainingSec = 5f, ExtraParam = 145 }, nowSec: 1f);
        Assert.Equal(14.5f, comp.ActiveSlideDistanceYalms, precision: 3);

        var sink = new RecordingSink();
        comp.Emit(in world, sink);
        var emitted = Assert.Single(sink.Kinematics);
        Assert.Equal(KinematicsKind.ThinIce, emitted.Kind);
        Assert.Equal(14.5f, emitted.DistanceYalms, precision: 3);
        Assert.True(emitted.StopAtWall);
        Assert.Equal(1, emitted.ExtraParam);
        Assert.Equal(PartyBitMask.FromSlot(0), emitted.TargetPartyMask);
        Assert.True(float.IsFinite(emitted.DirectionRad));

        comp.OnStatusLose(in player, new ActorStatusEvent { StatusId = 911u }, nowSec: 3f);
        sink.Kinematics.Clear();
        comp.Emit(in world, sink);
        Assert.Empty(sink.Kinematics);
    }

    [Fact]
    public void MisdirectionTracksConfiguredStatusAndBuiltInSpinning2973()
    {
        var bounds = ArenaBoundsSpec.Circle(Vector2.Zero, 20f);
        var module = new StubEncounterModule(bounds);
        var comp = new MisdirectionComponent(module, statusId: 1422u, angularSpeedRadPerSec: 3.0f);
        var player = EncounterActor.FromPlayer(new PlayerSnapshot { ObjectId = LocalPlayerId });
        var world = MakeWorld(2f, player, [player], [player], bounds);

        comp.OnStatusGain(in player, new ActorStatusEvent { StatusId = MisdirectionComponent.SpinningStatusId, RemainingSec = 4f }, nowSec: 2f);
        Assert.True(comp.IsMisdirectionActive);
        Assert.Equal(2973u, comp.ActiveStatusId);

        var sink = new RecordingSink();
        comp.Emit(in world, sink);
        var k = Assert.Single(sink.Kinematics);
        Assert.Equal(KinematicsKind.Misdirection, k.Kind);
        Assert.Equal(2973, k.ExtraParam);
        Assert.Equal(3.0f, k.DirectionRad, precision: 4);

        comp.OnStatusLose(in player, new ActorStatusEvent { StatusId = 2973u }, nowSec: 4f);
        Assert.False(comp.IsMisdirectionActive);

        comp.OnStatusGain(in player, new ActorStatusEvent { StatusId = 1422u, RemainingSec = 3f }, nowSec: 5f);
        Assert.True(comp.IsMisdirectionActive);
        Assert.Equal(1422u, comp.ActiveStatusId);
    }

    [Fact]
    public void CombatHintsComponentSetsTargetPartyMaskForCleanseAndTankBusterOnly()
    {
        var bounds = ArenaBoundsSpec.Circle(Vector2.Zero, 20f);
        var module = new StubEncounterModule(bounds);
        var comp = new CombatHintsComponent(module,
        [
            new CombatHintRule { Kind = CombatHintKind.Cleanse, StatusId = 1001u, Severity = 4, HintCode = "cleanse" },
            new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 2001u, Severity = 5, HintCode = "tb" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 3001u, Severity = 4, HintCode = "rw" }
        ]);
        var p0 = new EncounterActor { EntityId = LocalPlayerId, IsPlayer = true, PartySlot = 0, Role = JobRole.Tank };
        var p1 = new EncounterActor { EntityId = AllyId, PartySlot = 1, Role = JobRole.Healer };
        var boss = new EncounterActor { EntityId = BossId, IsHostile = true };
        var world = MakeWorld(1f, p0, [p0, p1, boss], [p0, p1], bounds);

        comp.OnStatusGain(in p1, new ActorStatusEvent { StatusId = 1001u, SourceEntityId = BossId, RemainingSec = 5f }, nowSec: 1f);
        comp.OnCastStarted(in boss, new ActorCastInfo { ActionId = 2001u, TargetEntityId = LocalPlayerId, EndSec = 4f }, nowSec: 1f);
        comp.OnCastStarted(in boss, new ActorCastInfo { ActionId = 3001u, TargetEntityId = LocalPlayerId, EndSec = 5f }, nowSec: 1f);

        var sink = new RecordingSink();
        comp.Emit(in world, sink);
        Assert.Equal(3, sink.Hints.Count);
        Assert.Equal(PartyBitMask.FromSlot(1), sink.Hints.Single(h => h.Kind == CombatHintKind.Cleanse).TargetPartyMask);
        Assert.Equal(PartyBitMask.FromSlot(0), sink.Hints.Single(h => h.Kind == CombatHintKind.TankBuster).TargetPartyMask);
        Assert.Equal(PartyBitMask.Empty, sink.Hints.Single(h => h.Kind == CombatHintKind.Raidwide).TargetPartyMask);
    }

    [Fact]
    public void DirectionalParryEmitsMultiSideArcsAndSupportsFallback()
    {
        var bounds = ArenaBoundsSpec.Circle(Vector2.Zero, 20f);
        var module = new StubEncounterModule(bounds);
        var comp = new DirectionalParryComponent(module, statusId: 680u, directionOffsetRad: 0f, halfAngleRad: MathF.PI * 0.25f);
        var boss = new EncounterActor { EntityId = BossId, IsHostile = true, FacingRad = 0f };
        var world = MakeWorld(1f, new EncounterActor { EntityId = LocalPlayerId, IsPlayer = true }, [boss], [], bounds);

        // Front (1) + Left (4) + Right (8)
        comp.OnStatusGain(in boss, new ActorStatusEvent { StatusId = 680u, RemainingSec = 6f, ExtraParam = 0x0D }, nowSec: 1f);
        var sink = new RecordingSink();
        comp.Emit(in world, sink);
        Assert.Equal(3, sink.Hints.Count);
        Assert.All(sink.Hints, h => Assert.Equal(CombatHintKind.DirectionalParry, h.Kind));
        var dirs = sink.Hints.Select(h => h.DirectionRad).OrderBy(x => x).ToArray();
        Assert.Equal(-MathF.PI * 0.5f, dirs[0], precision: 3);
        Assert.Equal(0f, dirs[1], precision: 3);
        Assert.Equal(MathF.PI * 0.5f, dirs[2], precision: 3);

        // Zero ExtraParam falls back to single offset arc.
        comp.Reset();
        comp.OnStatusGain(in boss, new ActorStatusEvent { StatusId = 680u, RemainingSec = 6f, ExtraParam = 0 }, nowSec: 1f);
        sink.Hints.Clear();
        comp.Emit(in world, sink);
        var fallback = Assert.Single(sink.Hints);
        Assert.Equal(0f, fallback.DirectionRad, precision: 3);
    }

    // 2. KnockbackPreImage StopAtWall + SafeWallSegmentBuffer8 + ComplexPolygonArena
    [Fact]
    public void KnockbackPreImageStopAtWallAndSafeWallSegmentBuffer8ClampLanding()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 15f);
        var stopAtWallKb = KnockbackPreImage.CreateDirectional(new Vector2(1f, 0f), distanceYalms: 25f, impactSec: 3f) with
        {
            StopAtWall = true
        };
        var safety = KnockbackPreImage.EvaluateLandingSafety(
            in stopAtWallKb,
            new Vector2(5f, 0f),
            in arena,
            ReadOnlySpan<HazardPrimitive>.Empty,
            nowSec: 1.0,
            out var predicted,
            out _);
        Assert.Equal(KnockbackLandingSafety.Safe, safety);
        Assert.True(predicted.X <= 15f && predicted.X > 10f);

        SafeWallSegmentBuffer8 walls = default;
        walls[0] = new SafeWallSegment(new Vector2(8f, -5f), new Vector2(8f, 5f));
        var walledKb = KnockbackPreImage.CreateDirectional(new Vector2(1f, 0f), distanceYalms: 20f, impactSec: 3f) with
        {
            SafeWalls = walls,
            SafeWallCount = 1,
            StopAtWall = false
        };
        var wallSafety = KnockbackPreImage.EvaluateLandingSafety(
            in walledKb,
            new Vector2(0f, 0f),
            in arena,
            ReadOnlySpan<HazardPrimitive>.Empty,
            nowSec: 1.0,
            out var wallLanding,
            out _);
        Assert.Equal(KnockbackLandingSafety.Safe, wallSafety);
        Assert.True(wallLanding.X < 8f && wallLanding.X > 6f);
    }

    [Fact]
    public void ComplexPolygonArenaHandlesConcavePolygonWithHoleAndZeroAllocQueries()
    {
        // Concave L-shape outer contour (10 vertices > 8) with a central hole inside the main wing.
        Vector2[] outer =
        [
            new(-10f, -10f), new(10f, -10f), new(10f, 0f), new(12f, 0f), new(12f, 2f),
            new(0f, 2f), new(0f, 10f), new(-5f, 10f), new(-8f, 8f), new(-10f, 5f)
        ];
        Vector2[] hole =
        [
            new(-4f, -4f), new(-1f, -4f), new(-1f, -1f), new(-4f, -1f)
        ];
        var arena = ComplexPolygonArena.Create([outer], [hole]);

        Assert.Equal(1, arena.OuterPartCount);
        Assert.Equal(1, arena.HoleCount);
        Assert.True(arena.TotalVertexCount > 8);
        Assert.True(arena.Contains(new Vector2(-7f, -5f)));
        Assert.False(arena.Contains(new Vector2(-2.5f, -2.5f))); // inside hole
        Assert.False(arena.Contains(new Vector2(5f, 6f)));       // inside concave notch

        arena.ComputeAabb(out var min, out var max);
        Assert.Equal(new Vector2(-10f, -10f), min);
        Assert.Equal(new Vector2(12f, 10f), max);

        // Warm up, then verify zero managed allocation across repeated Contains/SignedDistance queries.
        _ = arena.SignedDistance(new Vector2(-7f, -5f), inset: 0.5f);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var insideCount = 0;
        for (var i = 0; i < 200; i++)
        {
            if (arena.Contains(new Vector2(-7f, -5f), inset: 0.5f))
                insideCount++;
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(200, insideCount);
        Assert.Equal(0L, allocated);
    }

    // 3. ActionApplicationDelayCatalog + ActionPositionLockCatalog + TransformationStatusCatalog + BaselineInvincibleStatuses
    [Fact]
    public void CatalogCountsAndExecutionWindowGatesMatchWave1Contracts()
    {
        Assert.Equal(622, ActionApplicationDelayCatalog.Count);
        Assert.True(ActionApplicationDelayCatalog.TryGetApplicationDelaySec(3577u, out var fire4Delay));
        Assert.Equal(1.16f, fire4Delay, precision: 3);
        Assert.False(ActionApplicationDelayCatalog.TryGetApplicationDelaySec(0u, out _));
        Assert.Equal(0, ActionApplicationDelayCatalog.GetApplicationDelayMs(999_999u));

        // Pyretic / application delay cutoff margin calculation.
        var margin = IncomingDamageMitigation.ComputeEffectiveApplicationMarginMs(
            3577u,
            baseMarginMs: 400L,
            id => ActionApplicationDelayCatalog.GetApplicationDelayMs(id));
        Assert.Equal(1560L, margin);
        Assert.Equal(1560L, IncomingDamageMitigation.ComputeEffectiveApplicationMarginMs(3577u, 400L, null));
        Assert.Equal(400L, IncomingDamageMitigation.ComputeEffectiveApplicationMarginMs(3577u, 400L, static _ => 0L));

        // ActionPositionLockCatalog (24 entries).
        Assert.Equal(24, ActionPositionLockCatalog.Count);
        Assert.True(ActionPositionLockCatalog.TryGetPositionLockSec(49077u, out var occultJumpLock));
        Assert.Equal(2.5f, occultJumpLock, precision: 3);
        Assert.Equal(330, ActionPositionLockCatalog.GetPositionLockMs(92u));
        Assert.True(CastSubmissionGate.IsActionLockedByDeadline(slackToDeadlineSec: 1.5f, positionLockSec: occultJumpLock));
        Assert.False(CastSubmissionGate.IsActionLockedByDeadline(slackToDeadlineSec: 3.0f, positionLockSec: occultJumpLock));
        Assert.False(CastSubmissionGate.IsActionLockedByDeadline(slackToDeadlineSec: 0.1f, positionLockSec: 0f));

        // TransformationStatusCatalog (16 IDs).
        Assert.Equal(16, TransformationStatusCatalog.StatusIds.Length);
        Assert.True(TransformationStatusCatalog.IsTransformationStatus(1534u));
        Assert.True(TransformationStatusCatalog.IsTransformationStatus(4235u));
        Assert.False(TransformationStatusCatalog.IsTransformationStatus(0u));
        Assert.False(TransformationStatusCatalog.IsTransformationStatus(9999u));

        ReadOnlySpan<uint> activeStatuses = [123u, 439u];
        Assert.True(CastSubmissionGate.IsActionBlockedByTransformationStatus(
            activeStatuses,
            TransformationStatusCatalog.IsTransformationStatus));
        Assert.False(CastSubmissionGate.IsActionBlockedByTransformationStatus(
            [123u, 456u],
            TransformationStatusCatalog.IsTransformationStatus));
        Assert.True(CastSubmissionGate.IsActionBlockedByTransformationStatus(
            activeStatuses,
            isBlockingTransformationStatus: null));
        Assert.False(CastSubmissionGate.IsActionBlockedByTransformationStatus(
            activeStatuses,
            static _ => false));

        // OnlineDataCenter.BaselineInvincibleStatuses (32 IDs).
        Assert.Equal(32, OnlineDataCenter.BaselineInvincibleStatuses.Count);
        Assert.Contains(325u, OnlineDataCenter.BaselineInvincibleStatuses);
        Assert.Contains(4175u, OnlineDataCenter.BaselineInvincibleStatuses);
    }

    // 4. AutoHazardSensor.TryEmitAutoGazeHazard + ActionGeometryInfo.IsAutoGaze semantics
    [Fact]
    public void AutoHazardSensorTryEmitAutoGazeHazardEmitsArcAndKinematicsAndRespectsGuards()
    {
        var caster = MakeEntity(
            BossId,
            position: new Vector3(10f, 0f, 0f),
            facing: 0f,
            isHostile: true,
            isCasting: true,
            castActionId: 12345u,
            castRemainingMs: 2500L,
            isDead: false);

        var ok = AutoHazardSensor.TryEmitAutoGazeHazard(
            in caster,
            actionId: 12345u,
            isAutoGaze: true,
            castRemainingSec: 2.5f,
            nowSec: 10f,
            playerXZ: Vector2.Zero,
            out var arc,
            out var spec);

        Assert.True(ok);
        Assert.Equal(MathF.PI * 0.5f, arc.CenterAngleRad, precision: 3);
        Assert.Equal(MathF.PI * 0.25f, arc.HalfAngleRad, precision: 3);
        Assert.Equal(KinematicsKind.Gaze, spec.Kind);
        Assert.Equal(12345u, spec.ActionId);
        Assert.Equal(BossId, spec.SourceEntityId);
        Assert.False(spec.ImmuneCanNegate);

        // Non-auto-gaze or excluded IDs / dead / non-casting fail closed.
        Assert.False(AutoHazardSensor.TryEmitAutoGazeHazard(in caster, 27503u, isAutoGaze: false, 2.5f, 10f, Vector2.Zero, out _, out _));
        Assert.False(AutoHazardSensor.TryEmitAutoGazeHazard(in caster, 33626u, isAutoGaze: false, 2.5f, 10f, Vector2.Zero, out _, out _));

        // Verify ActionGeometryInfo default/record shape for IsAutoGaze (VfxId == 25u, excluding 27503/33626).
        var geom = new ActionGeometryInfo(CastType: 1, EffectRange: 50, XAxisModifier: 0, VfxId: 25u, IsAutoGaze: true);
        Assert.Equal(25u, geom.VfxId);
        Assert.True(geom.IsAutoGaze);
    }

    [Fact]
    public void RaidBuffReadinessUsesActualRecastAndTechnicalStepStart()
    {
        var tracker = new PartyCooldownTracker();
        PartyMemberSnapshot[] party =
        [
            new(0, LocalPlayerId, JobId.Bard, 100, 100u, 100u, 10u, 10u, IsDead: false),
            new(1, AllyId, JobId.Dancer, 100, 100u, 100u, 10u, 10u, IsDead: false)
        ];
        tracker.ObserveEvent(new(CombatEventKind.ActionEffect, LocalPlayerId, 25785u, 1000L, 1, 1), LocalPlayerId, party, 1000L);
        Assert.Equal(110_000L, tracker.GetNextPartyRaidBuffInMs(1000L));
        tracker.ObserveEvent(new(CombatEventKind.ActionEffect, AllyId, 15998u, 2000L, 1, 2), LocalPlayerId, party, 2000L);
        tracker.ObserveEvent(new(CombatEventKind.ActionEffect, AllyId, 16196u, 7500L, 1, 3), LocalPlayerId, party, 7500L);
        Assert.Equal(114_500L, tracker.GetCooldownRemainingMs(AllyId, 16004u, 7500L));
        Assert.Equal(114_500L, tracker.GetCooldownRemainingMs(AllyId, 15998u, 7500L));
        Assert.Equal(2, tracker.TrackedCount);
    }

    // 5. PartyCooldownTracker
    [Fact]
    public void PartyCooldownTrackerTracksRaidBuffsInterruptsAndResetsOnWipeDirectorUpdate()
    {
        var tracker = new PartyCooldownTracker();
        var party = new PartyMemberSnapshot[]
        {
            new(0, LocalPlayerId, JobId.Bard, 100, 100u, 100u, 10u, 10u, IsDead: false),
            new(1, AllyId, JobId.Dancer, 100, 100u, 100u, 10u, 10u, IsDead: false)
        };

        uint[] canonicalActions =
        [
            3557u, 7396u, 7520u, 16552u, 7436u, 24405u, 25801u, 118u, 25785u, 34675u, 16004u, 2248u
        ];
        foreach (var id in canonicalActions)
            Assert.True(PartyCooldownTracker.TryNormalizeActionId(id, out _));

        Assert.True(PartyCooldownTracker.TryNormalizeActionId(16196u, out var techCanon));
        Assert.Equal(16004u, techCanon);
        Assert.True(PartyCooldownTracker.TryNormalizeActionId(36957u, out var dokumoriCanon));
        Assert.Equal(2248u, dokumoriCanon);

        // Non-party actor must be ignored.
        var strangerEvt = new CombatEvent(CombatEventKind.ActionEffect, 0x9999UL, 118u, 1000L, 1, 1);
        tracker.ObserveEvent(in strangerEvt, LocalPlayerId, party, nowMs: 1000L);
        Assert.Equal(0, tracker.TrackedCount);

        // Party raid buff (120s CD) and Technical Finish variant.
        var bv = new CombatEvent(CombatEventKind.ActionEffect, LocalPlayerId, 118u, 1000L, 1, 2);
        var tech = new CombatEvent(CombatEventKind.ActionEffect, AllyId, 16196u, 2000L, 1, 3);
        tracker.ObserveEvent(in bv, LocalPlayerId, party, nowMs: 1000L);
        tracker.ObserveEvent(in tech, LocalPlayerId, party, nowMs: 2000L);
        Assert.Equal(119_000L, tracker.GetCooldownRemainingMs(LocalPlayerId, 118u, 2000L));
        Assert.Equal(120_000L, tracker.GetSlotCooldownRemainingMs(1, 16004u, 2000L));
        Assert.Equal(119_000L, tracker.GetNextPartyRaidBuffInMs(2000L));

        // Interrupts (30s CD).
        var interject = new CombatEvent(CombatEventKind.ActionEffect, LocalPlayerId, PartyCooldownTracker.InterjectActionId, 3000L, 1, 4);
        var headGraze = new CombatEvent(CombatEventKind.ActionEffect, AllyId, PartyCooldownTracker.HeadGrazeActionId, 3000L, 1, 5);
        tracker.ObserveEvent(in interject, LocalPlayerId, party, nowMs: 3000L);
        tracker.ObserveEvent(in headGraze, LocalPlayerId, party, nowMs: 3000L);
        Assert.Equal(28_000L, tracker.GetCooldownRemainingMs(LocalPlayerId, 7538u, 5000L));
        Assert.Equal(28_000L, tracker.GetCooldownRemainingMs(AllyId, 7551u, 5000L));
        Assert.False(tracker.IsAnyPartyInterruptReady(5000L, knownInterruptMemberCount: 2));
        Assert.True(tracker.IsAnyPartyInterruptReady(34_000L, knownInterruptMemberCount: 2));

        // Non-wipe DirectorUpdate does not reset.
        Assert.False(tracker.ObserveDirectorUpdate(0x40000003u));
        Assert.True(tracker.TrackedCount > 0);

        // Wipe reset on 0x40000001 and 0x40000005.
        Assert.True(tracker.ObserveDirectorUpdate(0x40000001u));
        Assert.Equal(0, tracker.TrackedCount);

        tracker.ObserveEvent(in bv, LocalPlayerId, party, nowMs: 10_000L);
        Assert.Equal(1, tracker.TrackedCount);
        Assert.True(tracker.ObserveDirectorUpdate(0u, 0x40000005u));
        Assert.Equal(0, tracker.TrackedCount);
    }

    // 6. WalkAndFacingArbiterSystem + CombatPositioningController + CombatObjectiveBuilder + MovementActionCatalog
    [Fact]
    public void ObliqueGazeFacingAvoidsForbiddenArcWhileStayingNearPreferredFrontCone()
    {
        ForbiddenFacingArc[] arcs =
        [
            new() { CenterAngleRad = 0f, HalfAngleRad = MathF.PI * 0.25f, ActivateAtSec = 0f, ExpireAtSec = 5f }
        ];
        var solved = WalkAndFacingArbiterSystem.TrySolveObliqueGazeFacing(
            currentFacingRad: 0f,
            preferredFacingRad: 0f,
            preferredHalfWidthRad: MathF.PI * 0.5f,
            forbiddenArcs: arcs,
            nowSec: 1f,
            minTimeToAvoidSec: 0.5f,
            out var safeRad);

        Assert.True(solved);
        // Should pick an oblique angle outside ±45° gaze while staying inside ±90° front cone.
        Assert.True(MathF.Abs(MechanicsMath.WrapAngleRad(safeRad)) >= MathF.PI * 0.25f - 1e-3f);
        Assert.True(MathF.Abs(MechanicsMath.WrapAngleRad(safeRad)) <= MathF.PI * 0.5f + 1e-3f);

        // Entire front cone blocked -> falls back to safe arc behind player.
        ForbiddenFacingArc[] wideArcs =
        [
            new() { CenterAngleRad = 0f, HalfAngleRad = MathF.PI * 0.6f, ActivateAtSec = 0f, ExpireAtSec = 5f }
        ];
        Assert.True(WalkAndFacingArbiterSystem.TrySolveObliqueGazeFacing(
            0f, 0f, MathF.PI * 0.5f, wideArcs, nowSec: 1f, minTimeToAvoidSec: 0.5f, out var backRad));
        Assert.True(MathF.Abs(MechanicsMath.WrapAngleRad(backRad)) > MathF.PI * 0.6f);
    }

    [Fact]
    public void LineOfSightUnblockBfsRoutesAroundPillarAndRespectsWalkability()
    {
        var player = Vector3.Zero;
        var target = new Vector3(0f, 0f, 10f);
        Assert.True(CombatPositioningController.TryFindLineOfSightUnblockPosition(
            player,
            target,
            (from, _) => MathF.Abs(from.X) >= 2.0f,
            out var unblockPos,
            stepYalms: 1.5f,
            maxRadiusYalms: 6.0f,
            isWalkable: p => p.X >= 0f));

        Assert.True(unblockPos.X >= 2.0f);

        // Already clear returns playerPos immediately.
        Assert.True(CombatPositioningController.TryFindLineOfSightUnblockPosition(
            player, target, (_, _) => true, out var unchanged));
        Assert.Equal(player, unchanged);

        // Completely blocked fails closed.
        Assert.False(CombatPositioningController.TryFindLineOfSightUnblockPosition(
            player, target, (_, _) => false, out _, stepYalms: 1.5f, maxRadiusYalms: 3.0f));
    }

    [Fact]
    public void CombatObjectiveBuilderIdentifiesStrikingDummy541AndMovementCatalogCoversSpecialDashes()
    {
        var normalEnemy = MakeEntity(BossId, isDummy: false);
        var flaggedDummy = MakeEntity(BossId + 1, dataId: 541u, isDummy: true);
        Assert.False(CombatObjectiveBuilder.IsStrikingDummy(in normalEnemy));
        Assert.True(CombatObjectiveBuilder.IsStrikingDummy(in normalEnemy, nameId: 541u));
        Assert.True(CombatObjectiveBuilder.IsStrikingDummy(in flaggedDummy));

        Assert.True(MovementActionCatalog.TryGet(25753u, out var primalRend));
        Assert.Equal(JobId.Warrior, primalRend.Job);
        Assert.Equal(20f, primalRend.RangeYalms);

        Assert.True(MovementActionCatalog.TryGet(11389u, out var flyingFrenzy));
        Assert.Equal(JobId.BlueMage, flyingFrenzy.Job);

        Assert.True(MovementActionCatalog.TryGet(41595u, out _));
        Assert.True(MovementActionCatalog.TryGet(41600u, out _));
        Assert.False(MovementActionCatalog.TryGet(49077u, out _));
        Assert.True(MovementActionCatalog.TryGet(49078u, out var phantomGround));
        Assert.Equal(MovementActionKind.GroundTeleport, phantomGround.Kind);
        Assert.True(MovementActionCatalog.TryGet(22354u, out var lostSeraphStrike));
        Assert.Equal(20f, lostSeraphStrike.RangeYalms);
    }

    // 7. Real DutyDataCatalog overworld.json + EncounterHost 3-step fallback + DeepDungeon + ForayPrepTargetHelper
    [Fact]
    public void DutyDataCatalogLoadsRealOverworldRegistryWith194Entries()
    {
        var repoRoot = FindRepoRoot();
        var dutiesDir = Path.Combine(repoRoot, "data", "packs", "_official", "duties");
        var catalog = new DutyDataCatalog();
        var report = catalog.LoadFromDirectory(dutiesDir);

        Assert.True(report.IsSuccess, string.Join(Environment.NewLine, report.Errors));
        Assert.Equal(194, catalog.OverworldEntries.Count);

        Assert.Equal(66, catalog.OverworldEntries.Count(e => e.EntryKey.StartsWith("hunt_", StringComparison.Ordinal)));
        Assert.Equal(9, catalog.OverworldEntries.Count(e => e.EntryKey.StartsWith("fate_", StringComparison.Ordinal)));
        Assert.Equal(1, catalog.OverworldEntries.Count(e => e.EntryKey.StartsWith("goldsaucer_", StringComparison.Ordinal)));
        Assert.Equal(111, catalog.OverworldEntries.Count(e => e.EntryKey.StartsWith("quest_", StringComparison.Ordinal)));
        Assert.Equal(7, catalog.OverworldEntries.Count(e => e.EntryKey.StartsWith("removed_", StringComparison.Ordinal)));

        Assert.True(catalog.TryGetOverworldByDataId(10157u, out var archaeotania));
        Assert.Equal("fate_archaeotania", archaeotania.EntryKey);
        Assert.False(catalog.TryGetOverworldByDataId(0u, out _));
    }

    [Fact]
    public void EncounterHostTryResolveDutyBundleAppliesThreeStepCfcAndOverworldFallback()
    {
        using var host = new EncounterHost(new Configuration());
        var cfcBundle = new DutyDataBundle("cfc_duty", new DutyMetadataEntry { DutyKey = "cfc_duty", ContentFinderConditionId = 777u });
        var overworldBundle = new DutyDataBundle("ow_boss", new DutyMetadataEntry { DutyKey = "ow_boss" });

        host.LookupByCfcId = id => id == 777u ? cfcBundle : null;
        host.LookupOverworldByActorDataIds = ids =>
        {
            foreach (var id in ids)
            {
                if (id == 10157u)
                    return overworldBundle;
            }
            return null;
        };

        // Step 2: CFC fallback when TerritoryId not registered.
        Assert.True(host.TryResolveDutyBundle(territoryId: 99999u, cfcId: 777u, liveHostileDataIds: [10157u], out var fromCfc));
        Assert.Same(cfcBundle, fromCfc);

        // Step 3: Overworld hostile DataId fallback when neither TerritoryId nor CFC matches.
        Assert.True(host.TryResolveDutyBundle(territoryId: 99999u, cfcId: 0u, liveHostileDataIds: [111u, 10157u], out var fromOverworld));
        Assert.Same(overworldBundle, fromOverworld);

        // Miss returns false and null.
        Assert.False(host.TryResolveDutyBundle(territoryId: 99999u, cfcId: 123u, liveHostileDataIds: [222u], out var missed));
        Assert.Null(missed);
    }

    [Fact]
    public void DeepDungeonFloorMechanicProviderEmitsTrapsAndMobRulesAndResets()
    {
        var provider = new DeepDungeonFloorMechanicProvider();
        provider.LoadMobRules(
        [
            new DeepDungeonMobRule(ActionId: 5001u, RequiresInterrupt: true, IsGaze: true, IsDonut: true, InnerRadiusYalms: 4f, OuterRadiusYalms: 12f, IsKnockback: true, KnockbackDistanceYalms: 10f)
        ]);
        provider.UpsertTrap(new DeepDungeonTrapEntry(1u, new Vector2(2f, 2f), 2.0f, DeepDungeonTrapKind.Landmine, IsPalacePalPrediction: false));
        provider.UpsertTrap(new DeepDungeonTrapEntry(2u, new Vector2(6f, 2f), 0f, DeepDungeonTrapKind.Luring, IsPalacePalPrediction: true));

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(5000L, 0u, 1UL),
            Player = new PlayerSnapshot(LocalPlayerId, JobId.Machinist, 90, Vector3.Zero, 0f, 100u, 100u, 100u, 100u, InCombat: true),
            Entities = new[]
            {
                MakeEntity(BossId, position: new Vector3(0f, 0f, 8f), isCasting: true, castActionId: 5001u, castRemainingMs: 2000L)
            }
        };

        var sink = new RecordingSink();
        var count = provider.Emit(in frame, nowSec: 5f, sink);
        Assert.Equal(6, count); // 2 traps + interrupt + gaze + donut + knockback
        Assert.Contains(sink.Hints, h => h.Kind == CombatHintKind.Interrupt && h.ActionOrStatusId == 5001u);
        Assert.Single(sink.ForbiddenFacing);
        Assert.Contains(sink.Hazards, h => h.Shape == HazardShape.Donut);
        Assert.Contains(sink.Hazards, h => h.Shape == HazardShape.Circle && MathF.Abs(h.DangerWeight - 0.6f) < 1e-4f);
        Assert.Contains(sink.Kinematics, k => k.Kind == KinematicsKind.Knockback);

        provider.Reset();
        Assert.Equal(0, provider.MobRuleCount);
        Assert.Equal(0, provider.TrapCount);
    }

    [Fact]
    public void ForayPrepTargetHelperScoresAndSelectsNearestEngagedPrepMob()
    {
        var nameIds = new Dictionary<ulong, uint>
        {
            [1UL] = 100u, // non-prep
            [2UL] = 500u, // prep, far, unengaged
            [3UL] = 500u, // prep, engaged, closer
            [4UL] = 500u  // dead
        };
        ReadOnlySpan<EntitySnapshot> entities =
        [
            MakeEntity(1UL, dataId: 100u, position: new Vector3(1f, 0f, 0f), inCombat: true),
            MakeEntity(2UL, dataId: 500u, position: new Vector3(30f, 0f, 0f), inCombat: false),
            MakeEntity(3UL, dataId: 500u, position: new Vector3(10f, 0f, 0f), inCombat: true),
            MakeEntity(4UL, dataId: 500u, position: new Vector3(2f, 0f, 0f), isDead: true, inCombat: true)
        ];
        ReadOnlySpan<uint> prepIds = [500u, 501u];

        Assert.True(ForayPrepTargetHelper.TryPickBestPrepTarget(entities, Vector3.Zero, prepIds, id => nameIds[id], out var bestId));
        Assert.Equal(3UL, bestId);
        Assert.True(ForayPrepTargetHelper.ScorePrepTarget(in entities[0], 100u, Vector3.Zero, prepIds) < 0f);
    }

    // 8. B09–B10：自动传感 → 接收槽 → 构弧（同观测按实际时窗去重）→ 候选预检/正式提交共用的有效方向门控。
    [Fact]
    public void AutoGazeFlowsThroughSinkIntoArcUnionAndSharedFormalFacingGate()
    {
        const uint autoGazeActionId = 12345u;
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.MobilityPolicy = MobilityExecutionPolicy.Conservative;

        var clock = new FixedComputeClock();
        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var coordinator = new MechanicsCoordinator(
            config,
            host,
            new AutoHazardSensor(new AutoGazeGeometryData(autoGazeActionId)),
            dispatcher,
            new MechanicsWorldHintsChannel(),
            new MechanicsUnplannedHitTracker());

        var boss = MakeEntity(
            BossId,
            position: new Vector3(0f, 0f, 8f),
            facing: 0f,
            isHostile: true,
            isCasting: true,
            castActionId: autoGazeActionId,
            castRemainingMs: 2500L);
        var player = new PlayerSnapshot(
            LocalPlayerId, JobId.Warrior, 100, Vector3.Zero, 0f, 100_000u, 100_000u, 10_000u, 10_000u,
            IsMoving: false, IsCasting: false, IsDead: false, InCombat: true)
        {
            Role = JobRole.Tank
        };
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 100u, 1UL),
            Player = player,
            CurrentTarget = new CurrentTargetSnapshot(BossId),
            Encounter = new EncounterSnapshot
            {
                TerritoryId = 100u,
                DutyState = DutyState.InProgress,
                InCombat = true,
                CombatElapsedMs = 5_000L,
                IsHighEndDuty = true,
                IsPvp = false,
            },
            Entities = new[] { boss },
        };

        // 自动传感 → 接收槽：45° 自动弧（提前 0.35s 生效到判定+0.25s）与 72° 凝视构弧（判定到判定+0.25s）同时进入接收槽。
        coordinator.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

        var rawArcs = coordinator.LastForbiddenArcs;
        Assert.Equal(2, rawArcs.Length);
        var wideArc = rawArcs[0];
        var narrowArc = rawArcs[1];
        Assert.Equal(MathF.PI * 0.40f, wideArc.HalfAngleRad, precision: 3);
        Assert.Equal(12.5f, wideArc.ActivateAtSec, precision: 3);
        Assert.Equal(12.75f, wideArc.ExpireAtSec, precision: 3);
        Assert.Equal(MathF.PI * 0.25f, narrowArc.HalfAngleRad, precision: 3);
        Assert.Equal(12.15f, narrowArc.ActivateAtSec, precision: 3);
        Assert.Equal(12.75f, narrowArc.ExpireAtSec, precision: 3);

        // 同观测宽窄弧按实际生效窗去重：先 45°（11.85–12.20），再并集 72°（12.20–12.75）；每片只计一次该观测。
        var gate = coordinator.LastFacingGate;
        Assert.True(gate.IsAvailable);
        var effective = gate.EffectiveArcs.ToArray();
        Assert.Equal(2, effective.Length);
        Assert.All(effective, arc => Assert.Equal(1, arc.ObservationCount));
        Assert.All(effective, arc => Assert.Equal(FacingConstraintReasonMask.Gaze, arc.Reasons));
        Assert.Equal(MathF.PI * 0.25f, effective[0].HalfAngleRad, precision: 3);
        Assert.Equal(11.85f, effective[0].StartSec, precision: 3);
        Assert.Equal(12.20f, effective[0].EndSec, precision: 3);
        Assert.Equal(MathF.PI * 0.40f, effective[1].HalfAngleRad, precision: 3);
        Assert.Equal(12.20f, effective[1].StartSec, precision: 3);
        Assert.Equal(12.75f, effective[1].EndSec, precision: 3);

        // 目标位于中心 +60°（3y 处横移 0.6y 同量级），由 B08 正式提交门与 B09 候选预检共用的 FacingGateEvaluator 判定。
        var targetPos = new Vector3(4.33f, 0f, 2.5f);
        var targetEntity = MakeEntity(BossId + 10, position: targetPos, isHostile: true);
        CombatFrame FrameAt(long sampledAtMs) => frame with
        {
            Header = frame.Header with { SampledAtMs = sampledAtMs },
            Entities = new[] { boss, targetEntity },
            CurrentTarget = new CurrentTargetSnapshot(BossId + 10)
        };
        ExecutionHostState HostAt(CombatFrame f, FacingConstraintSnapshot? snapshot) =>
            new(f.Header.SampledAtMs, LocalPlayerId, 0f, 2_500f, 0f, IsCasting: false)
            {
                SuppressTargetFacingActions = true,
                FacingGate = snapshot
            };

        // 12.1s：仅 45° 窄弧生效，60° 目标已被证明在安全区（旧 blanket 抑制不放行，但同源有效弧证明安全后放行）。
        var atNarrow = FrameAt(12_100L);
        var narrowHost = HostAt(atNarrow, gate);
        Assert.False(FacingGateEvaluator.BlocksTargetFacing(in atNarrow, in narrowHost, ActionTarget.CurrentTarget, ResolvedActionTarget.ForObjectId(BossId + 10), 0L));

        // 12.4s：72° 宽弧生效，60° 落入禁弧 → 明确阻断并保留凝视原因。
        var atWide = FrameAt(12_400L);
        var wideHost = HostAt(atWide, gate);
        Assert.True(FacingGateEvaluator.BlocksTargetFacing(in atWide, in wideHost, ActionTarget.CurrentTarget, ResolvedActionTarget.ForObjectId(BossId + 10), 0L));
        var wideEval = gate.Evaluate(new FacingActionPreview
        {
            TurnKind = FacingActionTurnKind.TargetFacing,
            TargetBearingRad = MathF.PI / 3f,
            AngularHalfWidthRad = 0f,
            StartSec = 12.4f,
            EndSec = 12.4f,
            DirectionKnown = true
        });
        Assert.Equal(FacingGateVerdict.Forbidden, wideEval.Verdict);
        Assert.Equal(FacingConstraintReasonMask.Gaze, wideEval.BlockingReasons);

        // 12.8s：宽弧失效后不再继续使用 72°（不延展），60° 恢复安全；旧 blanket 抑制不再单独作为放行依据。
        var atExpired = FrameAt(12_800L);
        var expiredHost = HostAt(atExpired, gate);
        Assert.False(FacingGateEvaluator.BlocksTargetFacing(in atExpired, in expiredHost, ActionTarget.CurrentTarget, ResolvedActionTarget.ForObjectId(BossId + 10), 0L));

        // 失败回退：快照不可用时必须恢复旧禁向（旧 blanket 抑制仍阻断目标面向动作）。
        var unavailable = new FacingConstraintSnapshot();
        unavailable.Begin(10f, available: false);
        var fallbackHost = HostAt(atExpired, unavailable);
        Assert.True(FacingGateEvaluator.BlocksTargetFacing(in atExpired, in fallbackHost, ActionTarget.CurrentTarget, ResolvedActionTarget.ForObjectId(BossId + 10), 0L));
        var noSnapshotHost = HostAt(atExpired, null);
        Assert.True(FacingGateEvaluator.BlocksTargetFacing(in atExpired, in noSnapshotHost, ActionTarget.CurrentTarget, ResolvedActionTarget.ForObjectId(BossId + 10), 0L));
    }

    private sealed class FixedComputeClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    private sealed class AutoGazeGeometryData : IMemApiData
    {
        private readonly uint _autoGazeActionId;

        public AutoGazeGeometryData(uint autoGazeActionId) => _autoGazeActionId = autoGazeActionId;

        public string? GetActionName(uint id) => null;

        public bool TryGetActionText(uint id, out string name, out string description, out string macro)
        {
            name = string.Empty;
            description = string.Empty;
            macro = string.Empty;
            return false;
        }

        public string? GetItemName(uint id) => null;

        public IReadOnlyList<PotionItemInfo> GetPotionItems() => [];

        public bool TryGetActionGeometry(uint id, out ActionGeometryInfo info)
        {
            if (id == _autoGazeActionId)
            {
                info = new ActionGeometryInfo(CastType: 1, EffectRange: 50, XAxisModifier: 0, VfxId: 25u, IsAutoGaze: true);
                return true;
            }
            info = default;
            return false;
        }
    }
}
