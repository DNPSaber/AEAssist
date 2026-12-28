using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>机制避险引擎与副本脚本系统性缺陷回归测试（覆盖 8 类同类问题）。</summary>
public sealed class MechanicsSystemicFixesTests
{
    private const ulong LocalPlayerId = 1001UL;
    private const ulong TeammateId = 1002UL;
    private const ulong BossId = 2001UL;

    [Fact]
    public void SharedStatusComponents_IgnoreTeammatesAndOnlyTrackLocalPlayer()
    {
        var bounds = ArenaBoundsSpec.Circle(Vector2.Zero, 20f);
        var module = new StubEncounterModule(bounds);
        var stayMove = new StayMoveComponent(module, pyreticStatusId: 100u, freezingStatusId: 200u);
        var thinIce = new ThinIceComponent(module, statusId: 911u, slideDistanceYalms: 10f, stopAtWall: true);
        var forcedMarch = new ForcedMarch(module, forwardStatusId: 1257u, backwardStatusId: 1258u, marchDistanceYalms: 12f);

        var localPlayer = EncounterActor.FromPlayer(new PlayerSnapshot
        {
            ObjectId = LocalPlayerId,
            PositionYalms = new Vector3(0f, 0f, 5f)
        });
        var teammate = EncounterActor.FromPartyMember(new PartyMemberSnapshot
        {
            ObjectId = TeammateId,
            PositionYalms = new Vector3(4f, 0f, 5f),
            IsNpcBuddy = false
        }, partySlot: 1);

        Assert.True(localPlayer.IsPlayer);
        Assert.True(localPlayer.IsLocalPlayer);
        Assert.True(teammate.IsPlayer);
        Assert.False(teammate.IsLocalPlayer);

        var world = new EncounterWorldView
        {
            NowSec = 1.5f,
            Player = localPlayer,
            PlayerSlot = 0,
            Party = [localPlayer, teammate],
            Actors = [localPlayer, teammate],
            Arena = bounds,
            RunState = module.RunState
        };

        // 1. Teammate gaining statuses must NOT arm any local-player component.
        stayMove.OnStatusGain(in teammate, new ActorStatusEvent { StatusId = 100u, RemainingSec = 5f }, nowSec: 1f);
        thinIce.OnStatusGain(in teammate, new ActorStatusEvent { StatusId = 911u, RemainingSec = 5f, ExtraParam = 150 }, nowSec: 1f);
        forcedMarch.OnStatusGain(in teammate, new ActorStatusEvent { StatusId = 1257u, RemainingSec = 5f }, nowSec: 1f);

        var sink = new RecordingSink();
        stayMove.Emit(in world, sink);
        thinIce.Emit(in world, sink);
        forcedMarch.Emit(in world, sink);
        Assert.Empty(sink.Kinematics);
        Assert.Equal(0, forcedMarch.PendingCount);

        // 2. Local player gaining statuses arms all three; teammate losing them must NOT cancel local player state.
        stayMove.OnStatusGain(in localPlayer, new ActorStatusEvent { StatusId = 200u, RemainingSec = 5f }, nowSec: 1f);
        thinIce.OnStatusGain(in localPlayer, new ActorStatusEvent { StatusId = 911u, RemainingSec = 5f, ExtraParam = 140 }, nowSec: 1f);
        forcedMarch.OnStatusGain(in localPlayer, new ActorStatusEvent { StatusId = 1258u, RemainingSec = 5f }, nowSec: 1f);

        stayMove.OnStatusLose(in teammate, new ActorStatusEvent { StatusId = 200u }, nowSec: 1.2f);
        thinIce.OnStatusLose(in teammate, new ActorStatusEvent { StatusId = 911u }, nowSec: 1.2f);
        forcedMarch.OnStatusLose(in teammate, new ActorStatusEvent { StatusId = 1258u }, nowSec: 1.2f);

        stayMove.Emit(in world, sink);
        thinIce.Emit(in world, sink);
        forcedMarch.Emit(in world, sink);
        Assert.Equal(3, sink.Kinematics.Count);
        Assert.Equal(14f, thinIce.ActiveSlideDistanceYalms, precision: 3);
        Assert.Equal(1, forcedMarch.PendingCount);

        // 3. Local player losing statuses clears all three.
        stayMove.OnStatusLose(in localPlayer, new ActorStatusEvent { StatusId = 200u }, nowSec: 2f);
        thinIce.OnStatusLose(in localPlayer, new ActorStatusEvent { StatusId = 911u }, nowSec: 2f);
        forcedMarch.OnStatusLose(in localPlayer, new ActorStatusEvent { StatusId = 1258u }, nowSec: 2f);

        sink.Kinematics.Clear();
        stayMove.Emit(in world, sink);
        thinIce.Emit(in world, sink);
        forcedMarch.Emit(in world, sink);
        Assert.Empty(sink.Kinematics);
        Assert.Equal(0, forcedMarch.PendingCount);
    }

    [Fact]
    public void EncounterWorldTracker_MarksOnlyLocalPlayerAsIsLocalPlayer()
    {
        var tracker = new EncounterWorldTracker();
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader { SampledAtMs = 1000L, TerritoryId = 100u },
            Player = new PlayerSnapshot(LocalPlayerId, JobId.BlackMage, 100, Vector3.Zero, 0f, 100u, 100u, 10_000u, 10_000u),
            Party = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.BlackMage, 100, 100u, 100u, 10_000u, 10_000u, false) { PositionYalms = Vector3.Zero },
                new(1, TeammateId, JobId.WhiteMage, 100, 100u, 100u, 10_000u, 10_000u, false) { PositionYalms = new Vector3(3f, 0f, 0f) }
            },
            Entities = new EntitySnapshot[]
            {
                MakeEntity(LocalPlayerId, CombatEntityCategory.PartyMember, Vector3.Zero, isPlayerChar: true),
                MakeEntity(TeammateId, CombatEntityCategory.PartyMember, new Vector3(3f, 0f, 0f), isPlayerChar: true)
            }
        };

        var world = tracker.ProcessFrame(in frame, activeModule: null);
        Assert.True(world.Player.IsLocalPlayer);
        Assert.True(world.TryFindActor(LocalPlayerId, out var selfActor));
        Assert.True(selfActor.IsLocalPlayer);
        Assert.True(world.TryFindActor(TeammateId, out var allyActor));
        Assert.True(allyActor.IsPlayer);
        Assert.False(allyActor.IsLocalPlayer);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MobilityFsmSystem_BlocksLaunchIntoImminentKnockbackPreImage(bool isBlink)
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 15f);
        var domain = WalkableDomain.FromArena(arena);
        var objective = new CombatObjectiveFrameOutput();
        const float nowSec = 10f;
        var kb = KnockbackPreImage.CreateRadial(Vector2.Zero, distanceYalms: 12f, impactSec: nowSec + 0.8f);
        HazardPrimitive[] activeHazards = [kb.ToHazardPrimitive(in arena, id: 0x4B42_0001u)];

        var safeLaunch = new Vector2(1.5f, 0f);
        var unsafeEdgeLanding = new Vector2(10f, 0f); // 10 + 12 = 22 > 15 -> knocked out of bounds
        var safeInnerLanding = new Vector2(2f, 0f);   // 2 + 12 = 14 < 14.5 -> survives inside arena

        Assert.False(MobilityFsmSystem.IsMobilityExecutionSafeNow(
            in domain, in objective, activeHazards, ReadOnlySpan<HazardPrimitive>.Empty,
            safeLaunch, unsafeEdgeLanding, isBlink, isAnchorReturn: isBlink, isSurvivalMandatory: false,
            nowSec, safetyMargin: 0.25f));

        Assert.True(MobilityFsmSystem.IsMobilityExecutionSafeNow(
            in domain, in objective, activeHazards, ReadOnlySpan<HazardPrimitive>.Empty,
            safeLaunch, safeInnerLanding, isBlink, isAnchorReturn: isBlink, isSurvivalMandatory: false,
            nowSec, safetyMargin: 0.25f));
    }

    [Fact]
    public void MultiSideDirectionalParry_SuppressesAttacksOnAllParriedSides()
    {
        var boss = MakeEntity(BossId, CombatEntityCategory.Hostile, Vector3.Zero, isHostile: true, facing: 0f);
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader { SampledAtMs = 1000L },
            Player = new PlayerSnapshot(LocalPlayerId, JobId.Samurai, 100, Vector3.Zero, 0f, 100u, 100u, 10_000u, 10_000u),
            CurrentTarget = new CurrentTargetSnapshot { ObjectId = BossId },
            Entities = new[] { boss }
        };

        // Boss facing +Z (0 rad): Front (0), Left (+PI/2 -> +X), Right (-PI/2 -> -X) are parried; only Back (PI -> -Z) is safe.
        CombatHintSpec[] parries =
        [
            new() { Kind = CombatHintKind.DirectionalParry, SourceEntityId = BossId, DirectionRad = 0f, ArcHalfAngleRad = MathF.PI * 0.25f },
            new() { Kind = CombatHintKind.DirectionalParry, SourceEntityId = BossId, DirectionRad = MathF.PI * 0.5f, ArcHalfAngleRad = MathF.PI * 0.25f },
            new() { Kind = CombatHintKind.DirectionalParry, SourceEntityId = BossId, DirectionRad = -MathF.PI * 0.5f, ArcHalfAngleRad = MathF.PI * 0.25f }
        ];

        Assert.True(CombatObjectiveBuilder.IsPlayerInAnyDirectionalParryArc(in frame, parries, directionalParryActive: true, new Vector2(0f, 3f)));   // Front
        Assert.True(CombatObjectiveBuilder.IsPlayerInAnyDirectionalParryArc(in frame, parries, directionalParryActive: true, new Vector2(3f, 0f)));   // Left (2nd hint)
        Assert.True(CombatObjectiveBuilder.IsPlayerInAnyDirectionalParryArc(in frame, parries, directionalParryActive: true, new Vector2(-3f, 0f)));  // Right (3rd hint)
        Assert.False(CombatObjectiveBuilder.IsPlayerInAnyDirectionalParryArc(in frame, parries, directionalParryActive: true, new Vector2(0f, -3f))); // Back (safe)
    }

    [Fact]
    public void HazardGeometrySoa_PreservesAndClearsBlinkBarrierOnRoundTrip()
    {
        var soa = new HazardGeometrySoa(capacity: 4);
        var barrier = new BlinkBarrier(12.5f, 20.0f);
        var fence = HazardPrimitive.CreateRect(Vector2.Zero, 0f, 10f, 1f, 10f, 10f, 20f, id: 77u) with
        {
            BlinkBarrier = barrier
        };

        soa.CopyFrom([fence]);
        var restored = soa.ReadPrimitive(0);
        Assert.Equal(barrier, restored.BlinkBarrier);
        Assert.True(restored.BlinkBarrier.IsDefined);

        // Overwriting the slot with a hazard without a barrier must clear the previous barrier.
        var plain = HazardPrimitive.CreateCircle(Vector2.Zero, 5f, 10f, 20f, id: 78u);
        soa.CopyFrom([plain]);
        var restoredPlain = soa.ReadPrimitive(0);
        Assert.False(restoredPlain.BlinkBarrier.IsDefined);
        Assert.Equal(default, restoredPlain.BlinkBarrier);
    }

    [Fact]
    public void InvertedSafeZone_ProjectsOutsidePointsInsideForNonCircleShapes()
    {
        const float margin = 0.5f;

        var invRect = HazardPrimitive.CreateRect(Vector2.Zero, 0f, 6f, 4f, 6f, 0f, 10f) with { IsInvertedSafeZone = true };
        var rectEscape = invRect.ProjectOutside(new Vector2(10f, 0f), margin);
        Assert.True(invRect.SignedDistance(rectEscape) >= margin - 0.02f, $"Expected inverted rect escape inside safe zone, got {rectEscape}, sdf={invRect.SignedDistance(rectEscape)}");

        var invDonut = HazardPrimitive.CreateDonut(Vector2.Zero, innerRadiusYalms: 4f, outerRadiusYalms: 10f, 0f, 10f) with { IsInvertedSafeZone = true };
        var donutFromCenter = invDonut.ProjectOutside(new Vector2(1f, 0f), margin);
        var donutFromOuter = invDonut.ProjectOutside(new Vector2(15f, 0f), margin);
        Assert.True(invDonut.SignedDistance(donutFromCenter) >= margin - 0.02f, $"Donut inner escape {donutFromCenter} sdf={invDonut.SignedDistance(donutFromCenter)}");
        Assert.True(invDonut.SignedDistance(donutFromOuter) >= margin - 0.02f, $"Donut outer escape {donutFromOuter} sdf={invDonut.SignedDistance(donutFromOuter)}");

        var invCone = HazardPrimitive.CreateCone(Vector2.Zero, facingRadians: 0f, radiusYalms: 12f, halfAngleRadians: MathF.PI * 0.25f, 0f, 10f) with { IsInvertedSafeZone = true };
        var coneEscape = invCone.ProjectOutside(new Vector2(0f, -5f), margin);
        Assert.True(invCone.SignedDistance(coneEscape) >= margin - 0.02f, $"Cone escape {coneEscape} sdf={invCone.SignedDistance(coneEscape)}");

        var invCross = HazardPrimitive.CreateCross(Vector2.Zero, 0f, armLengthYalms: 10f, halfWidthYalms: 3f, 0f, 10f) with { IsInvertedSafeZone = true };
        var crossEscape = invCross.ProjectOutside(new Vector2(7f, 7f), margin);
        Assert.True(invCross.SignedDistance(crossEscape) >= margin - 0.02f, $"Cross escape {crossEscape} sdf={invCross.SignedDistance(crossEscape)}");

        ReadOnlySpan<Vector2> square = [new(-5f, -5f), new(5f, -5f), new(5f, 5f), new(-5f, 5f)];
        var invPoly = HazardPrimitive.CreatePolygon(square, 0f, 10f) with { IsInvertedSafeZone = true };
        var polyEscape = invPoly.ProjectOutside(new Vector2(9f, 0f), margin);
        Assert.True(invPoly.SignedDistance(polyEscape) >= margin - 0.02f, $"Polygon escape {polyEscape} sdf={invPoly.SignedDistance(polyEscape)}");

        var invArc = HazardPrimitive.CreateArcCapsule(Vector2.Zero, 0f, arcRadiusYalms: 10f, halfAngleRad: 0.6f, halfWidthYalms: 3f, 0f, 10f) with { IsInvertedSafeZone = true };
        var arcEscape = invArc.ProjectOutside(new Vector2(0f, 16f), margin);
        Assert.True(invArc.SignedDistance(arcEscape) >= margin - 0.02f, $"ArcCapsule escape {arcEscape} sdf={invArc.SignedDistance(arcEscape)}");
    }

    [Fact]
    public void RectArenaCornerWallCircleEscape_FindsSafeEdgeExitOutsideCircle()
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var arena = ArenaBounds.CreateRect(Vector2.Zero, halfWidthYalms: 15f, halfLengthYalms: 15f);
        var domain = WalkableDomain.FromArena(arena);
        var combatValue = CombatValueField.CreateRanged(Vector2.Zero, maxRangeYalms: 25f);
        var config = SolverConfig.Default with
        {
            SafetyMarginYalms = 0.25f,
            ExtraSafetyClearanceYalms = 0f,
            SnapshotCushionSec = 0.45f
        };

        var circleCenter = new Vector2(10f, -10f);
        const float circleRadius = 8f;
        const float nowSec = 20f;
        var cornerPos = new Vector2(14.3f, -14.3f);
        HazardPrimitive[] hazards = [HazardPrimitive.CreateCircle(circleCenter, circleRadius, nowSec + 0.05f, nowSec + 0.13f)];

        var player = SolverPlayerState.Standing(cornerPos, moveSpeedYalmsPerSec: 6f);
        var result = solver.Solve(workspace, in domain, hazards, HardConstraintBuffer.Empty, in combatValue, in player, nowSec, in config);

        Assert.True(result.PlanNeedsMove);
        Assert.True(domain.ContainsWalkable(result.TargetPoint, nowSec), $"Target {result.TargetPoint} left Rect arena.");
        Assert.True(Vector2.Distance(result.TargetPoint, circleCenter) >= circleRadius,
            $"Rect corner escape target {result.TargetPoint} remained inside circle (dist={Vector2.Distance(result.TargetPoint, circleCenter):F2} < {circleRadius}).");
    }

    [Fact]
    public void AutoHazardSensor_SkipsSelfTargetCastType7FallbackAndDoesNotLiveTrackSelfOnUnrotatedDirectionalCasts()
    {
        var data = new StubGeometryData(
            (701u, new ActionGeometryInfo(CastType: 7, EffectRange: 6, XAxisModifier: 0, Range: 30, TargetArea: false)),
            (301u, new ActionGeometryInfo(CastType: 3, EffectRange: 15, XAxisModifier: 0, Range: 15, TargetArea: false)));
        var sensor = new AutoHazardSensor(data);

        var ally = new PartyMemberSnapshot(1, TeammateId, JobId.Sage, 100, 100u, 100u, 10_000u, 10_000u, false)
        {
            PositionYalms = new Vector3(12f, 0f, 0f),
            IsTargetable = true
        };

        // CastType 7 without CastLocation: self-targeted skipped, ally-targeted emits AllyOwnedDynamic.
        var selfCt7 = MakeCaster(2010UL, 701u, Vector3.Zero, targetId: LocalPlayerId, castLoc: null);
        var allyCt7 = MakeCaster(2011UL, 701u, Vector3.Zero, targetId: TeammateId, castLoc: null);
        var ct7Frame = new CombatFrame
        {
            Header = new CombatFrameHeader { SampledAtMs = 10_000L },
            Player = new PlayerSnapshot(LocalPlayerId, JobId.Samurai, 100, new Vector3(10f, 0f, 0f), 0f, 100u, 100u, 10_000u, 10_000u),
            Party = new[] { ally },
            Entities = new[] { selfCt7, allyCt7 }
        };

        Span<HazardPrimitive> dest = new HazardPrimitive[4];
        var ct7Count = sensor.SenseHazards(in ct7Frame, dest, nowSec: 10f);
        Assert.Equal(1, ct7Count);
        Assert.Equal(HazardKind.Circle, dest[0].Kind);
        Assert.Equal(new Vector2(12f, 0f), dest[0].Origin);
        Assert.Equal(HazardCertainty.AllyOwnedDynamic, dest[0].Certainty);
        Assert.Equal(TeammateId, dest[0].OwnerEntityId);

        // CastType 3 with CastRotation == null and Facing == 0 (North) targeting LocalPlayerId:
        // must keep caster.FacingRadians (0f) rather than re-aiming at player's moved position (10, 0).
        var selfCt3 = MakeCaster(2012UL, 301u, Vector3.Zero, targetId: LocalPlayerId, castLoc: null, facing: 0f, castRotation: null);
        var ct3Frame = new CombatFrame
        {
            Header = new CombatFrameHeader { SampledAtMs = 11_000L },
            Player = new PlayerSnapshot(LocalPlayerId, JobId.Samurai, 100, new Vector3(10f, 0f, 0f), 0f, 100u, 100u, 10_000u, 10_000u),
            Entities = new[] { selfCt3 }
        };

        var ct3Count = sensor.SenseHazards(in ct3Frame, dest, nowSec: 11f);
        Assert.Equal(1, ct3Count);
        Assert.Equal(HazardKind.Cone, dest[0].Kind);
        Assert.Equal(0f, dest[0].FacingRadians, precision: 4);
    }

    private static EntitySnapshot MakeEntity(
        ulong objectId,
        CombatEntityCategory category,
        Vector3 position,
        bool isHostile = false,
        bool isPlayerChar = false,
        float facing = 0f) =>
        new(
            ObjectId: objectId,
            DataId: 1000u,
            Category: category,
            PositionYalms: position,
            HitboxRadiusYalms: 1.0f,
            FacingRadians: facing,
            IsMoving: false,
            IsCasting: false,
            CastActionId: 0u,
            CastRemainingMs: 0L,
            IsTargetable: true,
            IsHostile: isHostile,
            IsDead: false,
            InCombat: true,
            CurrentHp: 100u,
            MaxHp: 100u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: 0UL)
        {
            IsPlayerCharacter = isPlayerChar
        };

    private static EntitySnapshot MakeCaster(
        ulong objectId,
        uint actionId,
        Vector3 position,
        ulong? targetId = null,
        Vector3? castLoc = null,
        float facing = 0f,
        float? castRotation = 0f) =>
        new(
            ObjectId: objectId,
            DataId: 1000u,
            Category: CombatEntityCategory.Hostile,
            PositionYalms: position,
            HitboxRadiusYalms: 0f,
            FacingRadians: facing,
            IsMoving: false,
            IsCasting: true,
            CastActionId: actionId,
            CastRemainingMs: 3000L,
            IsTargetable: true,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: 100u,
            MaxHp: 100u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: targetId)
        {
            ObjectKind = EntityObjectKind.BattleNpc,
            CastTargetObjectId = targetId,
            CastLocation = castLoc,
            CastRotation = castRotation,
            CastTotalMs = 3000L
        };

    private sealed class StubEncounterModule(ArenaBoundsSpec bounds) : EncounterModule(bounds);

    private sealed class RecordingSink : IMechanicSink
    {
        public List<KinematicsSpec> Kinematics { get; } = [];
        public void SetArenaBounds(in ArenaBoundsSpec bounds) { }
        public void SubmitHazard(in HazardSpec hazard) { }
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
        public void SubmitRadarMarker(in RadarMarkerSpec marker) { }
        public void SubmitCombatHint(in CombatHintSpec hint) { }
        public void SetBranchState(byte activeBranchMask, bool hasResolvedBranch, byte resolvedBranchId) { }
    }

    private sealed class StubGeometryData(params (uint ActionId, ActionGeometryInfo Info)[] entries) : IMemApiData
    {
        private readonly Dictionary<uint, ActionGeometryInfo> _map = entries.ToDictionary(e => e.ActionId, e => e.Info);
        public string? GetActionName(uint actionId) => null;
        public string? GetStatusName(uint statusId) => null;
        public string? GetItemName(uint itemId) => null;
        public IReadOnlyList<PotionItemInfo> GetPotionItems() => [];
        public bool TryGetActionText(uint actionId, out string name, out string description, out string macro)
        {
            name = string.Empty;
            description = string.Empty;
            macro = string.Empty;
            return false;
        }
        public bool TryGetActionGeometry(uint actionId, out ActionGeometryInfo info) => _map.TryGetValue(actionId, out info);
    }
}
