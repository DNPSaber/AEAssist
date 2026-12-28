using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// P1 黑魔纹圆盘内避险、宽松锚点、法系重绑定惯性、队友以太步协作推荐与稳态零分配回归测试。
/// </summary>
[Collection(RuntimePerfCollection.Name)]
public sealed class SpatialLeyLinesAndCoopP1Tests
{
    private const uint TestCircleAoeActionId = 9001u;
    private static readonly WalkableDomain OpenArena =
        WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));

    [Fact]
    public void InLeyLinesAoEPrefersOppositeEdgeInsideLeyLinesDiskInsteadOfFleeingOutside()
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var config = SolverConfig.CasterTurret;
        var llCenter = Vector2.Zero;
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCircle(new Vector2(-3.0f, 0f), 3.6f, startSec: 2.5f, endSec: 4.0f)
        ];
        var llZones = SpatialValueZoneSet.Empty;
        var llZone = SpatialValueZone.CreateCircle(
            1u, llCenter, 2.85f, 50.0f, ZonePriorityLayer.SelfAnchor,
            ZoneFlags.IsPrimarySelfAnchor | ZoneFlags.SampleBoundaryRing | ZoneFlags.IntersectActiveHazards | ZoneFlags.SuppressExtraClearance | ZoneFlags.RelaxNonExactGoal,
            edgeSoftWeightScale: 0.15f, safeHorizonSec: 10f, boundarySampleCount: 12);
        llZones.TryAdd(in llZone);
        var player = new SolverPlayerState
        {
            Position = Vector2.Zero,
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = true,
            RemainingCastSec = 1.0f,
            SlidecastWindowActive = false,
            EffectiveGcdSec = 2.5f,
            ValueZones = llZones
        };

        var result = solver.Solve(workspace, in OpenArena, hazards, GoalSpec.None(), in player, nowSec: 0f, in config);

        Assert.True(result.PlanNeedsMove);
        Assert.True(result.StayedInStationAnchor);
        Assert.True(
            Vector2.Distance(result.TargetPoint, llCenter) <= 2.87f,
            $"Expected target inside Ley Lines disk (<= 2.87y), got {result.TargetPoint} (dist={Vector2.Distance(result.TargetPoint, llCenter):F3}).");
        Assert.True(result.TargetPoint.X > 0.6f);
    }

    [Fact]
    public void RelaxedPointAnchorHonors4yOutsideAnd6yInsideActiveLeyLines()
    {
        var anchor = Vector2.Zero;
        var goal = GoalSpec.CreatePointAnchor(anchor, deadbandYalms: 0.35f, requiresExactOccupancy: false);

        Assert.False(goal.RequiresExactOccupancy);

        Assert.True(goal.IsSatisfiedAt(new Vector2(3.9f, 0f), inActiveStationAnchor: false));
        Assert.True(goal.IsSatisfiedAt(new Vector2(4.0f, 0f), inActiveStationAnchor: false));
        Assert.False(goal.IsSatisfiedAt(new Vector2(4.1f, 0f), inActiveStationAnchor: false));

        Assert.True(goal.IsSatisfiedAt(new Vector2(5.5f, 0f), inActiveStationAnchor: true));
        Assert.True(goal.IsSatisfiedAt(new Vector2(6.0f, 0f), inActiveStationAnchor: true));
        Assert.False(goal.IsSatisfiedAt(new Vector2(6.1f, 0f), inActiveStationAnchor: true));

        // Exact occupancy anchor remains strict.
        var strictGoal = GoalSpec.CreatePointAnchor(anchor, deadbandYalms: 0.35f, requiresExactOccupancy: true);
        Assert.True(strictGoal.RequiresExactOccupancy);
        Assert.False(strictGoal.IsSatisfiedAt(new Vector2(1.0f, 0f), inActiveStationAnchor: true));
    }

    [Fact]
    public void CombinatorialSlotSolverKeepsCasterInLeyLinesAndFillsImmediatelyOnAllyDeath()
    {
        var solver = new CombinatorialSlotSolver();
        var slots = default(SlotCandidateBuffer8);
        slots[0] = new SlotCandidateSpec
        {
            SlotIndex = 0,
            AnchorXZ = new Vector2(0f, 0f),
            CoreRadiusYalms = 2f,
            AllowedPositions = PartyPositionMask.All,
            IsVitalSlot = true
        };
        slots[1] = new SlotCandidateSpec
        {
            SlotIndex = 1,
            AnchorXZ = new Vector2(12f, 0f),
            CoreRadiusYalms = 2f,
            AllowedPositions = PartyPositionMask.All,
            IsVitalSlot = true
        };
        var rule = new SlotAssignmentSpec
        {
            RuleId = 701u,
            StageIndex = 0,
            Mode = SlotAssignmentMode.PriorityQueue,
            SlotCount = 2,
            ResolveAtSec = 10.0f,
            Slots = slots,
            AllowedPartyMask = PartyBitMask.All8
        };
        var strategy = DutyStrategyRuntime.Default;

        // Initial assignment: BLM (self) stands at slot 0 with active Ley Lines; ally is mobile near slot 1.
        SlotMemberState[] initial =
        [
            new()
            {
                EntityId = 1UL,
                PartyPosition = PartyPosition.D4,
                Role = JobRole.MagicDps,
                PositionXZ = new Vector2(0f, 0f),
                IsAlive = true,
                IsSelf = true,
                IsCasting = true,
                HasActiveStationAnchor = true,
                ActiveStationCenterXZ = Vector2.Zero,
                ActiveStationRadiusYalms = 2.85f
            },
            new()
            {
                EntityId = 2UL,
                PartyPosition = PartyPosition.D3,
                Role = JobRole.RangedDps,
                PositionXZ = new Vector2(12f, 0f),
                IsAlive = true,
                IsSelf = false
            }
        ];

        var first = solver.Solve(in rule, strategy, initial, nowSec: 0f);
        Assert.Equal(0, first.SelfSlotIndex);
        Assert.Equal(SlotRebindReason.InitialAssignment, first.RebindReason);

        // Advance past startup protection while ally walks into BLM's slot briefly:
        // caster inertia + LL penalty + yield dwell keep BLM anchored in slot 0.
        SlotMemberState[] encroaching =
        [
            initial[0],
            initial[1] with { PositionXZ = new Vector2(0.5f, 0f), VelocityXZ = Vector2.Zero }
        ];
        SlotSolveResult dwellResult = default;
        for (var step = 1; step <= 8; step++)
        {
            dwellResult = solver.Solve(in rule, strategy, encroaching, nowSec: 0.25f * step);
        }
        Assert.Equal(0, dwellResult.SelfSlotIndex);
        Assert.False(dwellResult.DidRebindSelf);

        // When the ally holding slot 1 dies during startup protection (isolated stage 1) and
        // Hungarian assigns self to the vacant slot, BLM must still fill immediately with zero delay.
        var fillSlots = default(SlotCandidateBuffer8);
        fillSlots[0] = new SlotCandidateSpec
        {
            SlotIndex = 0,
            AnchorXZ = new Vector2(0f, 0f),
            CoreRadiusYalms = 2f,
            AllowedPositions = PartyPositionMask.All,
            IsVitalSlot = true
        };
        fillSlots[1] = new SlotCandidateSpec
        {
            SlotIndex = 1,
            AnchorXZ = new Vector2(10f, 0f),
            CoreRadiusYalms = 2f,
            AllowedPositions = PartyPositionMask.All,
            IsVitalSlot = true
        };
        var fillRule = new SlotAssignmentSpec
        {
            RuleId = 702u,
            StageIndex = 1,
            Mode = SlotAssignmentMode.PriorityQueue,
            SlotCount = 2,
            ResolveAtSec = 10.0f,
            Slots = fillSlots,
            AllowedPartyMask = PartyBitMask.All8
        };
        SlotMemberState[] fillInit =
        [
            initial[0] with { PositionXZ = new Vector2(0f, 0f), HasActiveStationAnchor = false },
            initial[1] with { PositionXZ = new Vector2(10f, 0f), PartyPosition = PartyPosition.D3 }
        ];
        var fillStart = solver.Solve(in fillRule, strategy, fillInit, nowSec: 0f);
        Assert.Equal(0, fillStart.SelfSlotIndex);

        // When ally at slot 1 dies during StartupProtection (elapsed = 0.2s < 1.2s) and self
        // moves close enough to overcome MagicDps inertia (10.0 > 0.0 + 6.0), BLM fills immediately.
        SlotMemberState[] allyDead =
        [
            fillInit[0] with { PositionXZ = new Vector2(10f, 0f) },
            fillInit[1] with { IsAlive = false, PositionXZ = Vector2.Zero }
        ];
        var deadFill = solver.Solve(in fillRule, strategy, allyDead, nowSec: 0.2f);
        Assert.Equal(RebindGatePhase.StartupProtection, deadFill.GatePhase);
        Assert.Equal(SlotRebindReason.AllyDiedImmediateFill, deadFill.RebindReason);
        Assert.True(deadFill.DidRebindSelf);
        Assert.Equal(1, deadFill.SelfSlotIndex);
    }

    [Fact]
    public void MechanicsCoordinatorRecommendsSafeTeleportAllyRespectsPreferredMaskAndRejectsHazardousAlly()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;

        var clock = new ZeroClock();
        var host = new EncounterHost(config, computeClock: clock);
        var hintsChannel = new MechanicsWorldHintsChannel();
        var guidance = new TimelineTurretGuidanceChannel();
        guidance.SetPreferredAmAllies(
            new PreferredAmAlliesHint(
                PartyPositionMask.H2,
                PreferClosestInMask: false,
                PhaseBound: false,
                ExpiresAtMs: 60_000L,
                EntryTransitionCount: 0),
            nowMs: 1_000L,
            runGeneration: 1L);

        var sensor = new AutoHazardSensor(data: new CircleAoeDataStub());
        using var coordinator = new MechanicsCoordinator(
            config,
            host,
            sensor,
            new MechanicsSolveDispatcher(config, clock),
            hintsChannel,
            new MechanicsUnplannedHitTracker(),
            guidance);

        // Large circle AoE at origin (radius 10y, resolves in 5.0s -> PlannedInstant escape >= 10y).
        EntitySnapshot bossCast = new(
            ObjectId: 100UL,
            DataId: 500u,
            Category: CombatEntityCategory.Hostile,
            PositionYalms: Vector3.Zero,
            HitboxRadiusYalms: 2.0f,
            FacingRadians: 0f,
            IsMoving: null,
            IsCasting: true,
            CastActionId: TestCircleAoeActionId,
            CastRemainingMs: 5_000L,
            IsTargetable: true,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: 100_000u,
            MaxHp: 100_000u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: 1UL);

        // Ally 20 (H1): safe at (11, 0), slightly closer than preferred ally 30.
        // Ally 30 (H2, preferred): safe at (11.5, 0) -> tie-break bonus (+1.0f) wins over H1.
        // Ally 40 (MT): standing inside the AoE at (2, 0) -> rejected despite close distance.
        PartyMemberSnapshot[] party =
        [
            new(1, 1UL, JobId.BlackMage, 100, 50_000, 50_000, 10_000, 10_000, false)
            {
                Role = JobRole.MagicDps,
                PositionYalms = Vector3.Zero,
                IsTargetable = true,
                ResolvedPartyPosition = PartyPosition.D4
            },
            new(2, 20UL, JobId.WhiteMage, 100, 50_000, 50_000, 10_000, 10_000, false)
            {
                Role = JobRole.Healer,
                PositionYalms = new Vector3(11.0f, 0f, 0f),
                IsTargetable = true,
                ResolvedPartyPosition = PartyPosition.H1
            },
            new(3, 30UL, JobId.Scholar, 100, 50_000, 50_000, 10_000, 10_000, false)
            {
                Role = JobRole.Healer,
                PositionYalms = new Vector3(11.5f, 0f, 0f),
                IsTargetable = true,
                ResolvedPartyPosition = PartyPosition.H2
            },
            new(4, 40UL, JobId.Paladin, 100, 80_000, 80_000, 10_000, 10_000, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(2.0f, 0f, 0f),
                IsTargetable = true,
                ResolvedPartyPosition = PartyPosition.MT
            }
        ];

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader { SampledAtMs = 1_100L },
            Encounter = new EncounterSnapshot { TerritoryId = 9999u },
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
                InCombat: true)
            {
                Role = JobRole.MagicDps
            },
            Party = party,
            Entities = new[] { bossCast }
        };

        coordinator.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

        var mobility = hintsChannel.LatestOutput.WorldHints.CasterMobility;
        Assert.True(mobility.IsAvailable);
        Assert.True(mobility.IsTeleportLandingSafe);
        Assert.Equal(30UL, mobility.RecommendedTeleportAllyObjectId);
        Assert.True(mobility.TeleportGainYalms >= 3.0f);

        // Now place preferred ally 30 inside the AoE while ally 20 remains safe:
        // safety gate must reject ally 30 despite the preferred mask and pick safe ally 20.
        party[2] = party[2] with { PositionYalms = new Vector3(1.0f, 0f, 0f) };
        var frameUnsafePreferred = frame with
        {
            Header = new CombatFrameHeader { SampledAtMs = 1_200L },
            Party = party
        };

        coordinator.OnCombatFrame(in frameUnsafePreferred, isCombatPaused: false, isCombatStopped: false);

        var mobilityAfter = hintsChannel.LatestOutput.WorldHints.CasterMobility;
        Assert.True(mobilityAfter.IsTeleportLandingSafe);
        Assert.Equal(20UL, mobilityAfter.RecommendedTeleportAllyObjectId);
        Assert.NotEqual(40UL, mobilityAfter.RecommendedTeleportAllyObjectId);

        // Verify adapter directly maps IsBetweenTheLinesPathSafe and LeyLinesDisplacedDurationMs.
        var syntheticResult = new SolverResult
        {
            Regime = CasterMovementRegime.PlannedInstant,
            Tier = SolveTier.L0Analytic,
            StayedInStationAnchor = false,
            TimeUntilMandatoryMoveSec = 2.0f,
            RequiredMoveDistanceYalms = 8.0f
        };
        var adapted = MechanicsSolverHintsAdapter.Convert(
            in syntheticResult,
            new MechanicsSolverHintsContext
            {
                SampledAtMs = 2_000L,
                HasActiveModule = true,
                IsTurretMode = true,
                HasActiveStationAnchor = true,
                ActiveStationCenterXZ = new Vector2(1f, 2f),
                IsStationAnchorCenterSafe = true,
                IsStationReturnPathSafe = true,
                StationDisplacedDurationMs = 3_450,
                RecommendedTeleportAllyObjectId = 20UL,
                IsTeleportLandingSafe = false
            });
        Assert.True(adapted.WorldHints.CasterMobility.IsStationReturnPathSafe);
        Assert.Equal(3_450, adapted.WorldHints.CasterMobility.StationDisplacedDurationMs);
        Assert.False(adapted.WorldHints.CasterMobility.IsTeleportLandingSafe);
    }

    [Fact]
    public void HybridAvoidanceSolverWithActiveLeyLinesAllocatesZeroBytesInSteadyState()
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var config = SolverConfig.CasterTurret;
        var perfZones = SpatialValueZoneSet.Empty;
        var perfZone = SpatialValueZone.CreateCircle(
            1u, Vector2.Zero, 2.85f, 50.0f, ZonePriorityLayer.SelfAnchor,
            ZoneFlags.IsPrimarySelfAnchor | ZoneFlags.SampleBoundaryRing | ZoneFlags.IntersectActiveHazards | ZoneFlags.SuppressExtraClearance,
            edgeSoftWeightScale: 0.15f, safeHorizonSec: 10f, boundarySampleCount: 12);
        perfZones.TryAdd(in perfZone);
        var player = new SolverPlayerState
        {
            Position = Vector2.Zero,
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = true,
            RemainingCastSec = 1.2f,
            SlidecastWindowActive = false,
            EffectiveGcdSec = 2.5f,
            ValueZones = perfZones
        };
        // Mix of circle, rect, and donut hazards to exercise the full 80-candidate stack buffer and boundary intersections.
        HazardPrimitive[] hazards =
        [
            HazardPrimitive.CreateCircle(new Vector2(-2.6f, 0f), 3.4f, startSec: 2.5f, endSec: 4.0f),
            HazardPrimitive.CreateRect(new Vector2(0f, -4.0f), 0f, lengthYalms: 3.0f, halfWidthYalms: 1.5f, backLengthYalms: 0f, startSec: 3.0f, endSec: 4.5f),
            HazardPrimitive.CreateDonut(new Vector2(0f, 5.0f), innerRadiusYalms: 2.5f, outerRadiusYalms: 4.5f, startSec: 3.5f, endSec: 5.0f)
        ];

        // Warm up JIT and internal buffers.
        _ = solver.Solve(workspace, in OpenArena, hazards, GoalSpec.None(), in player, nowSec: 0f, in config);
        _ = solver.Solve(workspace, in OpenArena, hazards, GoalSpec.None(), in player, nowSec: 0.05f, in config);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 64; i++)
        {
            _ = solver.Solve(workspace, in OpenArena, hazards, GoalSpec.None(), in player, nowSec: 0.01f * i, in config);
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);
    }

    private sealed class ZeroClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    private sealed class CircleAoeDataStub : IMemApiData
    {
        public string? GetActionName(uint actionId) => null;
        public string? GetItemName(uint itemId) => null;
        public IReadOnlyList<PotionItemInfo> GetPotionItems() => [];

        public bool TryGetActionText(uint actionId, out string name, out string description, out string macro)
        {
            name = string.Empty;
            description = string.Empty;
            macro = string.Empty;
            return false;
        }

        public bool TryGetActionGeometry(uint actionId, out ActionGeometryInfo info)
        {
            if (actionId == TestCircleAoeActionId)
            {
                // CastType 2 = circle AoE centered on caster.
                info = new ActionGeometryInfo(CastType: 2, EffectRange: 10, XAxisModifier: 0);
                return true;
            }
            info = default;
            return false;
        }
    }
}
