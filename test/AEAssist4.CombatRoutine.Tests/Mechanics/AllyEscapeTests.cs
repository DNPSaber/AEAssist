using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>Ally landings during area avoidance.</summary>
public sealed class AllyEscapeTests
{
    private const ulong PlayerId = 1UL;
    private const ulong AllyId = 2UL;
    private const float Now = 78.521f;
    private static readonly Vector2 Player = new(255.405f, 24.728f);
    private static readonly Vector2 Ally = new(273.671f, 12.314f);
    private static readonly Vector2 WalkTarget = new(273.185f, 31.5f);
    private static readonly Vector2 Center = new(270f, 12f);
    private static readonly HazardPrimitive[] Circles =
    [
        HazardPrimitive.CreateCircle(new(260f, 2f), 15f, 82.858f, 83.208f),
        HazardPrimitive.CreateCircle(new(260f, 22f), 15f, 82.858f, 83.208f),
        HazardPrimitive.CreateCircle(new(280f, 2f), 8f, 82.858f, 83.208f),
        HazardPrimitive.CreateCircle(new(280f, 22f), 8f, 82.858f, 83.208f)
    ];
    private static CombatObjectiveFrameOutput Objective => new()
    {
        IsTurretMode = true,
        MoveSpeedYalmsPerSec = 6f,
        HasValidTarget = true,
        EffectiveCombatValue = CombatValueField.CreateCaster(Center, 2.72f, false, 0f, 0f)
    };

    [Fact]
    public void SafeAllyCompletesEscapeAwayFromWalkTarget()
    {
        var hints = Evaluate();
        Assert.True(hints.IsTeleportLandingSafe);
        Assert.Equal(AllyId, hints.RecommendedTeleportAllyObjectId);
        Assert.Equal(Vector2.Distance(Player, WalkTarget) - 1.5f, hints.TeleportGainYalms, 3);
        Assert.Equal(hints.TeleportGainYalms, Evaluate(ally: WalkTarget).TeleportGainYalms);
    }

    [Fact]
    public void EqualGainPrefersClearanceAtTheActualLandingInEitherSlot()
    {
        var edge = new Vector2(272.65f, 12f);
        var only = Evaluate(ally: edge);
        Assert.True(only.IsTeleportLandingSafe);
        var safer = Evaluate(ally: edge, secondAlly: Ally);
        Assert.Equal(3UL, safer.RecommendedTeleportAllyObjectId);
        Assert.Equal(AllyId, Evaluate(ally: Ally, secondAlly: edge).RecommendedTeleportAllyObjectId);
        Assert.Equal(only.TeleportGainYalms, safer.TeleportGainYalms);
        Assert.Equal(3UL, Evaluate(ally: Ally, secondAlly: Ally,
            previous: Ally + new Vector2(0.2f, 0f)).RecommendedTeleportAllyObjectId);

        // Even when both allies clear SoftMarginYalms (0.75y), prefer the deeper safe clearance regardless of slot order.
        var moderate = new Vector2(275.5f, 12f); // > 0.75y clearance, closer to eastern circles
        var deep = new Vector2(276.5f, 12f);     // deeper clearance
        HazardPrimitive[] singleCircle = [HazardPrimitive.CreateCircle(new(260f, 22f), 15f, 82.858f, 83.208f)];
        Assert.Equal(3UL, Evaluate(hazards: singleCircle, ally: moderate, secondAlly: deep).RecommendedTeleportAllyObjectId);
        Assert.Equal(AllyId, Evaluate(hazards: singleCircle, ally: deep, secondAlly: moderate).RecommendedTeleportAllyObjectId);
    }

    [Fact]
    public void FreeEscapeProtectsActiveLeyLinesWhenWalkingStaysInside()
    {
        var playerInLeyLines = new Vector2(263.3f, 12f);
        var stayInLeyLines = new Vector2(268.6f, 12f);
        var outsideAlly = new Vector2(280f, 12f);
        var zone = SpatialValueZone.CreateCircle(1, new(266f, 12f), 2.85f, 50f,
            ZonePriorityLayer.SelfAnchor, ZoneFlags.IsPrimarySelfAnchor);
        var anchor = Objective with { EffectiveCombatValue = Objective.EffectiveCombatValue.WithValueZone(zone) };
        HazardPrimitive[] leftCircle = [HazardPrimitive.CreateCircle(new(255f, 12f), 11.5f, Now + 4f, Now + 5f)];

        // Control: without active Ley Lines, walking 5.3y yields 3.8y net gain (>= 3y) and selects the safe ally.
        var withoutLeyLines = Evaluate(Objective, hazards: leftCircle, player: playerInLeyLines, walkTarget: stayInLeyLines, ally: outsideAlly);
        Assert.True(withoutLeyLines.IsTeleportLandingSafe);
        Assert.Equal(AllyId, withoutLeyLines.RecommendedTeleportAllyObjectId);
        Assert.True(withoutLeyLines.TeleportGainYalms >= 3.0f);

        // With active Ley Lines that walking preserves, a non-preferred ally outside Ley Lines must not yank the player out.
        Reject(Evaluate(anchor, hazards: leftCircle, player: playerInLeyLines, walkTarget: stayInLeyLines, ally: outsideAlly));

        // Explicit script preference still overrides Ley Lines preservation.
        var preferred = anchor with
        {
            HasPreferredAm = true,
            PreferredAmHint = new PreferredAmAlliesHint(PartyPositionMask.H2, false, false, 100_000, 0)
        };
        Assert.Equal(AllyId, Evaluate(preferred, hazards: leftCircle, player: playerInLeyLines, walkTarget: stayInLeyLines, ally: outsideAlly).RecommendedTeleportAllyObjectId);
    }

    [Fact]
    public void FreeEscapeWorksInLateDelayedSnapshotActivePuddleAndStackHint()
    {
        // Active puddle underfoot (StartSec <= Now, remainingToThreat = 0) still allows escaping to a safe ally.
        HazardPrimitive[] activePuddle = [HazardPrimitive.CreateCircle(Player, 8f, Now - 1f, Now + 5f)];
        var puddleHints = Evaluate(hazards: activePuddle, earliestThreatSec: Now - 1f);
        Assert.True(puddleHints.IsTeleportLandingSafe);
        Assert.Equal(AllyId, puddleHints.RecommendedTeleportAllyObjectId);

        // Delayed-snapshot AoE inside cushion + transit window (~0.75s left) allows monotonic outward escape before StartSec,
        // while crossing straight through the circle center inside the snapshot cushion stays rejected.
        var lateOutwardHints = Evaluate(player: new(268f, 22f), nowSec: 82.10f, earliestThreatSec: 82.858f);
        Assert.True(lateOutwardHints.IsTeleportLandingSafe);
        Assert.Equal(AllyId, lateOutwardHints.RecommendedTeleportAllyObjectId);
        Reject(Evaluate(nowSec: 81.90f, earliestThreatSec: 82.858f));

        // Stack PersonalDamage (All8, "stack_soak") is not a local spread marker and must not block ally escape.
        var stackSink = new EncounterMechanicSink();
        stackSink.SubmitCombatHint(new CombatHintSpec
        {
            Kind = CombatHintKind.PersonalDamage,
            HintCode = "stack_soak",
            TargetEntityId = AllyId,
            TargetPartyMask = PartyBitMask.All8,
            TriggerAtSec = Now + 3f
        });
        var stackHints = Evaluate(sink: stackSink);
        Assert.True(stackHints.IsTeleportLandingSafe);
        Assert.Equal(AllyId, stackHints.RecommendedTeleportAllyObjectId);
    }

    [Fact]
    public void ActiveLeyLinesBreakTiesWithoutOverridingAnExplicitPreference()
    {
        var zone = SpatialValueZone.CreateCircle(1, WalkTarget, 2.85f, 50f,
            ZonePriorityLayer.SelfAnchor, ZoneFlags.IsPrimarySelfAnchor);
        var anchor = Objective with { EffectiveCombatValue = Objective.EffectiveCombatValue.WithValueZone(zone) };
        Assert.Equal(3UL, Evaluate(anchor, secondAlly: WalkTarget).RecommendedTeleportAllyObjectId);
        var preferred = anchor with
        {
            HasPreferredAm = true,
            PreferredAmHint = new PreferredAmAlliesHint(PartyPositionMask.H2, false, false, 100_000, 0)
        };
        Assert.Equal(AllyId, Evaluate(preferred, secondAlly: WalkTarget).RecommendedTeleportAllyObjectId);
    }

    [Fact]
    public void NearbyAllyAtWalkTargetKeepsTheMinimumNetGain()
    {
        var point = Player + new Vector2(5f, 0f);
        HazardPrimitive[] hazards = [HazardPrimitive.CreateCircle(Player, 3f, Now + 4f, Now + 5f)];
        var hints = Evaluate(ally: point, walkTarget: point, hazards: hazards);
        Assert.True(hints.IsTeleportLandingSafe);
        Assert.Equal(3.5f, hints.TeleportGainYalms);
        Reject(Evaluate(ally: point, walkTarget: Player + new Vector2(4.25f, 0f), hazards: hazards));
    }

    [Fact]
    public void BlockedAllyAtWalkTargetCannotDisplaceSafeAlternative()
    {
        var wall = HazardPrimitive.CreateCircle(Vector2.Lerp(Player, WalkTarget, 0.5f), 2f, Now, Now + 1f);
        HazardPrimitive[] hazards = [.. Circles, wall];
        Reject(Evaluate(ally: WalkTarget, hazards: hazards));
        var hints = Evaluate(ally: WalkTarget, hazards: hazards, secondAlly: Ally);
        Assert.True(hints.IsTeleportLandingSafe);
        Assert.Equal(3UL, hints.RecommendedTeleportAllyObjectId);
    }

    [Fact]
    public void IndependentLandingRequiresThreatAndNoOtherAssignment()
    {
        Reject(Evaluate(hazards: [HazardPrimitive.CreateCircle(new(280f, 22f), 8f, 82.858f, 83.208f)]));
        Reject(Evaluate(objective: Objective with
        {
            GoalIsMandatory = true,
            EffectiveGoal = GoalSpec.CreatePointAnchor(WalkTarget, 1f, 1f)
        }));
        Reject(Evaluate(objective: Objective with { HasActiveUnexemptLocalKnockback = true }));
        Reject(Evaluate(objective: Objective with { FacingPreLockActive = true }));
        Reject(Evaluate(gate: new GuardGateOutput { ManualOverrideActive = true }));
        Reject(Evaluate(objective: Objective with
        {
            EffectiveCombatValue = CombatValueField.CreateCaster(new(259f, 31f), 1f, false, 0f, 0f, maxRangeYalms: 15f)
        }));
    }

    [Fact]
    public void RejectsBlockedTransitAndUnsafeCurrentOrPredictedLanding()
    {
        var wall = HazardPrimitive.CreateCircle(Vector2.Lerp(Player, Ally, 0.5f), 2f, Now, Now + 1f);
        Reject(Evaluate(hazards: [.. Circles, wall]));
        Reject(Evaluate(future: [HazardPrimitive.CreateCircle(Ally, 3f, Now + 5f, Now + 5.5f)]));
        Reject(Evaluate(previous: Ally + new Vector2(1.4f, 0f)));
        Reject(Evaluate(ally: new(271f, 12f), previous: new(270f, 12f)));
        // The ally's center clears both circles, but the dash stops at the near edge of the hitbox.
        Reject(Evaluate(ally: new(271.8f, 12f)));
        Reject(Evaluate(ally: new(287f, 12f)));
    }

    [Fact]
    public void RejectsLocalSpreadAndMarkedAlly()
    {
        var sink = new EncounterMechanicSink();
        sink.SubmitCombatHint(new CombatHintSpec
        {
            Kind = CombatHintKind.PersonalDamage,
            HintCode = "spread_self",
            TargetEntityId = PlayerId,
            TriggerAtSec = Now + 3f
        });
        Reject(Evaluate(sink: sink));
        Reject(Evaluate(ally: WalkTarget, sink: sink));
        Reject(Evaluate(raw: [HazardPrimitive.CreateCircle(Ally, 5f, Now + 3f, Now + 3.5f, ownerEntityId: AllyId)]));
        var buster = new EncounterMechanicSink();
        buster.SubmitCombatHint(new CombatHintSpec
        {
            Kind = CombatHintKind.TankBuster,
            TargetEntityId = AllyId,
            TriggerAtSec = Now + 3f
        });
        Reject(Evaluate(ally: WalkTarget, sink: buster));

        // Local spread or local tankbuster overlapping with a mandatory stack must still reject dashing onto the stack ally.
        var stackGoal = GoalSpec.CreateStackDisk(Ally, 4f, targetEntityId: AllyId);
        var stackHint = new GoalHintSpec
        {
            Kind = GoalHintKind.StackOnAlly,
            TargetXZ = Ally,
            RadiusYalms = 4f,
            TargetEntityId = AllyId,
            IsMandatory = true
        };
        var stackObjective = Objective with
        {
            GoalIsMandatory = true,
            EffectiveGoal = stackGoal
        };
        // Control: mandatory stack without local spread/tankbuster recommends dashing to the stack ally.
        var plainStack = new EncounterMechanicSink();
        plainStack.SubmitGoal(in stackHint);
        var plainStackHints = Evaluate(objective: stackObjective, walkTarget: Ally, ally: Ally, sink: plainStack);
        Assert.True(plainStackHints.IsTeleportLandingSafe);
        Assert.Equal(AllyId, plainStackHints.RecommendedTeleportAllyObjectId);

        var spreadWithStack = new EncounterMechanicSink();
        spreadWithStack.SubmitGoal(in stackHint);
        spreadWithStack.SubmitCombatHint(new CombatHintSpec
        {
            Kind = CombatHintKind.PersonalDamage,
            HintCode = "spread_self",
            TargetEntityId = PlayerId,
            TriggerAtSec = Now + 3f
        });
        Reject(Evaluate(objective: stackObjective, walkTarget: Ally, ally: Ally, sink: spreadWithStack));

        var selfBusterWithStack = new EncounterMechanicSink();
        selfBusterWithStack.SubmitGoal(in stackHint);
        selfBusterWithStack.SubmitCombatHint(new CombatHintSpec
        {
            Kind = CombatHintKind.TankBuster,
            TargetEntityId = PlayerId,
            TriggerAtSec = Now + 3f
        });
        Reject(Evaluate(objective: stackObjective, walkTarget: Ally, ally: Ally, sink: selfBusterWithStack));
    }

    [Fact]
    public void OccupiedCircleExitRequiresOptInAndAnOutwardPathToSafety()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));
        var ice = HazardPrimitive.CreateCircle(Vector2.Zero, 4f, Now - 1f, Now + 2f);
        Assert.False(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, [ice], [], Vector2.UnitX, new(10f, 0f), Now, Now + 1.5f, 0.25f,
            allowStrictSurvivalProgress: true));

        bool CanExit(Vector2 from, Vector2 to) => WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, [ice], [], from, to, Now, Now + 1.5f, 0.25f,
            allowStrictSurvivalProgress: true, allowOccupiedCircleExit: true);

        Assert.True(CanExit(new(1f, 0f), new(10f, 0f)));
        Assert.False(CanExit(new(1f, 0f), new(-10f, 0f)));
        // Exiting strictly outward from the safety-margin halo is monotonic and safe; cutting a chord inward is rejected.
        Assert.True(CanExit(new(4.1f, 0f), new(10f, 0f)));
        Assert.False(CanExit(new(4.1f, 0f), new(0f, 4.1f)));
        Assert.False(CanExit(new(3f, 0f), new(3.5f, 0f)));
        Assert.False(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, [ice], [], Vector2.UnitX, new(3.5f, 0f), Now, Now + 1.5f, 0.25f,
            allowOccupiedCircleExit: true));
    }

    [Fact]
    public void OccupiedExitAllowsMonotonicEscapeFromActiveOrDelayedHazardsUnderfootAndRejectsUnsafeCrossings()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var ice = HazardPrimitive.CreateCircle(Vector2.Zero, 4f, Now - 1f, Now + 2f);
        var landing = new Vector2(10f, 0f);
        bool CanExit(ReadOnlySpan<HazardPrimitive> hazards, ReadOnlySpan<HazardPrimitive> future = default) =>
            WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
                in domain, hazards, future, Vector2.UnitX, landing, Now, Now + 1.5f, 0.25f,
                snapshotCushionSec: 0.45f, allowStrictSurvivalProgress: true, allowOccupiedCircleExit: true);

        Assert.True(CanExit([ice]));
        // Delayed-snapshot AoE exited monotonically before StartSec (exit at ~0.12s < 0.40s) is allowed;
        // snapping at StartSec = Now + 0.05s before the dash leaves the AoE is rejected.
        Assert.True(CanExit([ice with { StartSec = Now + 0.4f }]));
        Assert.False(CanExit([ice with { StartSec = Now + 0.05f }]));
        // Active rectangle underfoot exited monotonically is also allowed.
        var activeRect = HazardPrimitive.CreateRect(Vector2.Zero, 0f, 10f, 4f, 10f, Now - 1f, Now + 2f);
        Assert.True(CanExit([activeRect]));
        Assert.False(CanExit([], [ice]));
        // Moving hazard chasing into the escape path is rejected, while crossing an unoccupied hazard or future hazard is rejected.
        Assert.False(CanExit([ice with { IsMovingOrRotating = true, MotionRefSec = Now, LinearVelocity = new(40f, 0f) }]));
        var crossing = HazardPrimitive.CreateCircle(new(7f, 0f), 1f, Now, Now + 1f);
        Assert.False(CanExit([ice, crossing]));
        Assert.False(CanExit([ice], [crossing]));
        var push = KnockbackPreImage.CreateDirectional(Vector2.UnitX, 13f, Now + 0.5f).ToHazardPrimitive(in arena);
        Assert.False(CanExit([ice, push]));
    }

    [Fact]
    public void OccupiedExitRejectsDiagonalFireSliceCumulativeInwardDriftAndSubStepActivation()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 25f));

        // 1. Persistent fire rect x in [0, 12], z in [-2, 2] (center (6,0), rot=pi/2 along +X, fwd=6, back=6, halfW=2).
        var fireRect = HazardPrimitive.CreateRect(new(6f, 0f), MathF.PI * 0.5f, 6f, 2f, 6f, Now - 1f, Now + 5f);
        Assert.InRange(fireRect.SignedDistance(new(0.5f, 2.1f)), 0.05f, 0.15f);
        Assert.True(fireRect.SignedDistance(new(6f, 1.2f)) < 0f);
        // Starting 0.1y outside top edge (inside margin halo) and slicing ~12y diagonally through the fire must be rejected.
        Assert.False(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, [fireRect], [], new(0.5f, 2.1f), new(12.5f, 1.75f), Now, Now + 1.5f, 0.25f,
            allowStrictSurvivalProgress: true, allowOccupiedCircleExit: true));
        // Already inside fire, drifting ~0.47y deeper inward across multiple samples must be rejected.
        Assert.False(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, [fireRect], [], new(0.5f, 1.9f), new(13.0f, 1.43f), Now, Now + 1.5f, 0.25f,
            allowStrictSurvivalProgress: true, allowOccupiedCircleExit: true));
        // Already inside fire, sliding lengthwise parallel to the edge with zero outward progress must be rejected.
        Assert.False(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, [fireRect], [], new(0.5f, 1.9f), new(13.0f, 1.9f), Now, Now + 1.5f, 0.25f,
            allowStrictSurvivalProgress: true, allowOccupiedCircleExit: true));
        // Already inside fire, escaping directly outward to safety must be allowed.
        Assert.True(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, [fireRect], [], new(6f, 1.2f), new(6f, 5.0f), Now, Now + 1.5f, 0.25f,
            allowStrictSurvivalProgress: true, allowOccupiedCircleExit: true));

        var subStepIce = HazardPrimitive.CreateCircle(Vector2.Zero, 4f, Now + 0.109f, Now + 2f);
        Assert.False(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, [subStepIce], [], new(0.8f, 0f), new(10.8f, 0f), Now, Now + 1.5f, 0.25f,
            snapshotCushionSec: 0.45f, allowStrictSurvivalProgress: true, allowOccupiedCircleExit: true));
        // Samples 9 and 10 straddle the 4.25y boundary. At 115ms the dash has reached only 4.07y.
        Assert.False(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, [subStepIce with { StartSec = Now + 0.115f }], [], new(0.85f, 0f), new(10.85f, 0f), Now, Now + 1.5f, 0.25f,
            snapshotCushionSec: 0.45f, allowStrictSurvivalProgress: true, allowOccupiedCircleExit: true));
        Assert.True(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, [subStepIce with { StartSec = Now + 0.125f }], [], new(0.85f, 0f), new(10.85f, 0f), Now, Now + 1.5f, 0.25f,
            snapshotCushionSec: 0.45f, allowStrictSurvivalProgress: true, allowOccupiedCircleExit: true));
    }

    [Fact]
    public void UnifiedMobilityDurationModel_AgreesAcrossPlannerPreExecAndFinalChecks()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 25f));
        var objective = default(CombatObjectiveFrameOutput);
        // R=2.1y circle activating in 100ms, landing 2.4y away: 2.4 / 28 = 85.7ms < 100ms -> all three stages allow the rescue dash.
        var circle100ms = HazardPrimitive.CreateCircle(Vector2.Zero, 2.1f, Now + 0.100f, Now + 2f);
        var landing = new Vector2(2.4f, 0f);
        Assert.True(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, [circle100ms], [], Vector2.Zero, landing, Now, Now + 1.5f, 0.25f,
            snapshotCushionSec: 0.45f, allowStrictSurvivalProgress: true, allowOccupiedCircleExit: true));
        Assert.True(MobilityFsmSystem.IsMobilityExecutionSafeNow(
            in domain, in objective, [circle100ms], [], Vector2.Zero, landing,
            isBlink: false, isAnchorReturn: false, isSurvivalMandatory: true,
            nowSec: Now, safetyMargin: 0.25f, solverHorizonSec: 6.0f, snapshotCushionSec: 0.45f));

        var options = MobilityOptionBuffer.Empty;
        options.TryAdd(new MobilityEdgeOption
        {
            ActionId = 34646u,
            TargetEntityId = AllyId,
            TargetMode = MobilityEdgeTargetMode.TargetAlly,
            FixedTargetPosXZ = new Vector2(2.9f, 0f),
            TargetHitboxRadiusYalms = 0.5f,
            MaxRangeYalms = 20f,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            AnimationLockSec = 0.8f,
            UsageCostPenaltyYalms = 0.8f,
            IsSurvivalOnly = true,
            UsageFlags = MobilityEdgeUsageFlags.Evade | MobilityEdgeUsageFlags.AllySnap
        });
        var player = SolverPlayerState.Standing(Vector2.Zero, 6f);
        var solve100ms = new HybridAvoidanceSolver().Solve(
            new SolverWorkspace(), in domain, [circle100ms], HardConstraintBuffer.Empty,
            CombatValueField.None, in player, Now, SolverConfig.Default, [], in options);
        Assert.True(solve100ms.PlannedMobility.HasAction);
        Assert.Equal(landing, solve100ms.PlannedMobility.LandingPosXZ);

        // At 80ms activation (< 85.7ms transit), player is still at 2.24y (< 2.35y): all three stages reject.
        var circle80ms = circle100ms with { StartSec = Now + 0.080f };
        Assert.False(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, [circle80ms], [], Vector2.Zero, landing, Now, Now + 1.5f, 0.25f,
            snapshotCushionSec: 0.45f, allowStrictSurvivalProgress: true, allowOccupiedCircleExit: true));
        Assert.False(MobilityFsmSystem.IsMobilityExecutionSafeNow(
            in domain, in objective, [circle80ms], [], Vector2.Zero, landing,
            isBlink: false, isAnchorReturn: false, isSurvivalMandatory: true,
            nowSec: Now, safetyMargin: 0.25f, solverHorizonSec: 6.0f, snapshotCushionSec: 0.45f));
        var solve80ms = new HybridAvoidanceSolver().Solve(
            new SolverWorkspace(), in domain, [circle80ms], HardConstraintBuffer.Empty,
            CombatValueField.None, in player, Now, SolverConfig.Default, [], in options);
        Assert.False(solve80ms.PlannedMobility.HasAction);

        // Stationary circle sweep: pre-execution check and final teleport check must agree 100%.
        float[] radii = [1.5f, 2.1f, 4.0f, 6.0f];
        float[] starts = [0f, 0.8f, 1.5f];
        float[] distances = [1.8f, 2.4f, 4.5f, 8.0f, 12.0f, 17.5f];
        float[] leads = [0.04f, 0.08f, 0.10f, 0.12f, 0.18f, 0.30f, 0.45f];
        foreach (var r in radii)
        foreach (var sx in starts)
        foreach (var d in distances)
        foreach (var lead in leads)
        {
            var c = HazardPrimitive.CreateCircle(Vector2.Zero, r, Now + lead, Now + 2f);
            var from = new Vector2(sx, 0f);
            var to = new Vector2(sx + d, 0f);
            var preExec = MobilityFsmSystem.IsMobilityExecutionSafeNow(
                in domain, in objective, [c], [], from, to,
                isBlink: false, isAnchorReturn: false, isSurvivalMandatory: true,
                nowSec: Now, safetyMargin: 0.25f, solverHorizonSec: 1.5f, snapshotCushionSec: 0.45f);
            var finalCheck = WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
                in domain, [c], [], from, to, Now, Now + 1.5f, 0.25f,
                snapshotCushionSec: 0.45f, allowStrictSurvivalProgress: false, allowOccupiedCircleExit: true);
            Assert.Equal(finalCheck, preExec);
        }
    }

    [Theory]
    [InlineData(0.434f, true)]
    [InlineData(0.433f, false)]
    public void DelayedCircleUsesOriginalTransitDurationAtLargeTimestamps(float lead, bool safe)
    {
        const float now = 1510f;
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 25f));
        var start = new Vector2(0.1f, 0f);
        var landing = new Vector2(15.9f, 0f);
        var circle = HazardPrimitive.CreateCircle(Vector2.Zero, 12f, now + lead, now + 2f);

        Assert.Equal(safe, MobilityFsmSystem.IsMobilityExecutionSafeNow(
            in domain, default, [circle], [], start, landing, isBlink: false, isAnchorReturn: false, isSurvivalMandatory: true,
            nowSec: now, safetyMargin: 0.25f, snapshotCushionSec: 0.45f));
        Assert.Equal(safe, WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, [circle], [], start, landing, now, now + 1.5f, 0.25f, 0.45f, allowOccupiedCircleExit: true));
        Assert.False(MobilityFsmSystem.IsSlideDashSegmentSafe(
            in domain, [circle], start, landing, now, now + 0.6f, 0.25f, 0.45f, checkWalkable: true));
    }

    [Theory]
    [InlineData(2.5f, -5.3f, false)]
    [InlineData(-6f, 0f, true)]
    public void EscapingAnOccupiedCircleMustStayInsideTheInvertedArc(float x, float z, bool safe)
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 25f));
        var start = new Vector2(-4f, -4f);
        var landing = new Vector2(x, z);
        var circle = HazardPrimitive.CreateCircle(start, 1f, 9f, 15f);
        var arc = HazardPrimitive.CreateArcCapsule(Vector2.Zero, 0f, 6f, 2.8f, 2f, 9f, 15f) with { IsInvertedSafeZone = true };

        Assert.True(arc.SignedDistance(start) >= 0.25f);
        Assert.True(arc.SignedDistance(landing) >= 0.25f);
        Assert.Equal(safe, MobilityFsmSystem.IsMobilityExecutionSafeNow(
            in domain, default, [circle, arc], [], start, landing, isBlink: false, isAnchorReturn: false,
            isSurvivalMandatory: true, nowSec: 10f, safetyMargin: 0.25f));
        Assert.Equal(safe, WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, [circle, arc], [], start, landing, 10f, 11.5f, 0.25f, allowOccupiedCircleExit: true));
    }

    [Fact]
    public void ContinuousSegmentIntersection_RejectsRectangleCornerGrazingAcrossAllChecks()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 30f));
        var fireRect = HazardPrimitive.CreateRect(new(6f, 0f), MathF.PI * 0.5f, 6f, 2f, 6f, Now - 1f, Now + 5f);
        var start = new Vector2(11.77f, 2.02f);
        var landing = new Vector2(17.77f, -2.48f);
        var dir = Vector2.Normalize(landing - start);
        var allyCenter = landing + (dir * 0.5f);
        var objective = default(CombatObjectiveFrameOutput);

        Assert.True(fireRect.SignedDistance(start) > 0f);
        Assert.True(HazardSegmentGeometry.ComputeMinSignedDistance(in fireRect, start, landing) < -0.08f);

        // 1. Final teleport check.
        Assert.False(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, [fireRect], [], start, landing, Now, Now + 1.5f, 0.25f,
            allowStrictSurvivalProgress: true, allowOccupiedCircleExit: true));
        // 2. Candidate screening.
        Assert.False(WorldHintsAndEdgeLogSystem.TryGetSafeEscapeLanding(
            in domain, [fireRect], [fireRect], [], start, allyCenter, 0.5f, 20f,
            Now, Now + 1.5f, 0.25f, 0.45f, out _, allowOccupiedStart: true));
        // 3. Pre-execution check.
        Assert.False(MobilityFsmSystem.IsMobilityExecutionSafeNow(
            in domain, in objective, [fireRect], [], start, landing,
            isBlink: false, isAnchorReturn: false, isSurvivalMandatory: true,
            nowSec: Now, safetyMargin: 0.25f, solverHorizonSec: 6.0f, snapshotCushionSec: 0.45f));
        // 4. Solver / planner mobility edge validation.
        var cornerOptions = MobilityOptionBuffer.Empty;
        cornerOptions.TryAdd(new MobilityEdgeOption
        {
            ActionId = 34646u,
            TargetEntityId = AllyId,
            TargetMode = MobilityEdgeTargetMode.TargetAlly,
            FixedTargetPosXZ = allyCenter,
            TargetHitboxRadiusYalms = 0.5f,
            MaxRangeYalms = 20f,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            AnimationLockSec = 0.8f,
            UsageCostPenaltyYalms = 0.8f,
            IsSurvivalOnly = true,
            UsageFlags = MobilityEdgeUsageFlags.Evade | MobilityEdgeUsageFlags.AllySnap
        });
        var playerState = SolverPlayerState.Standing(start, 6f);
        var solveCorner = new HybridAvoidanceSolver().Solve(
            new SolverWorkspace(), in domain, [fireRect], HardConstraintBuffer.Empty,
            CombatValueField.None, in playerState, Now, SolverConfig.Default, [], in cornerOptions);
        Assert.False(solveCorner.PlannedMobility.HasAction);

        // Unoccupied corner grazing inside margin halo is also rejected; strictly-outward escape remains allowed.
        Assert.False(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, [fireRect], [], new(11.77f, 2.30f), new(17.77f, -2.20f), Now, Now + 1.5f, 0.25f,
            allowStrictSurvivalProgress: true, allowOccupiedCircleExit: true));
        Assert.True(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, [fireRect], [], start, new(11.77f, 5.0f), Now, Now + 1.5f, 0.25f,
            allowStrictSurvivalProgress: true, allowOccupiedCircleExit: true));
    }

    [Fact]
    public void ResolvedTankBusterAndSpreadGraceCaches_DoNotBlockPostResolutionStackTeleport()
    {
        var stackGoal = GoalSpec.CreateStackDisk(Ally, 4f, targetEntityId: AllyId);
        var stackHint = new GoalHintSpec
        {
            Kind = GoalHintKind.StackOnAlly,
            TargetXZ = Ally,
            RadiusYalms = 4f,
            TargetEntityId = AllyId,
            IsMandatory = true
        };
        var stackObjective = Objective with
        {
            GoalIsMandatory = true,
            EffectiveGoal = stackGoal
        };

        var resolveAt = Now + 1.0f;
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(Now);
        sink.SubmitGoal(in stackHint);
        sink.SubmitCombatHint(new CombatHintSpec
        {
            Kind = CombatHintKind.TankBuster,
            TargetEntityId = PlayerId,
            TriggerAtSec = resolveAt
        });
        Assert.True(sink.HasLiveTankBusterTarget(PlayerId, Now));
        Reject(Evaluate(objective: stackObjective, walkTarget: Ally, ally: Ally, sink: sink, nowSec: Now));

        // After resolution (+0.1s, +1.4s, +1.51s), sensor grace cache remains for 1.5s while live escape check allows stacking.
        foreach (var postOffset in new[] { 0.1f, 1.4f, 1.51f })
        {
            var t = resolveAt + postOffset;
            sink.BeginFrame(t);
            sink.SubmitGoal(in stackHint);
            Assert.Equal(postOffset <= 1.5f, sink.ActiveTankBusterTargetIds.Contains(PlayerId));
            Assert.False(sink.HasLiveTankBusterTarget(PlayerId, t));
            var hints = Evaluate(objective: stackObjective, walkTarget: Ally, ally: Ally, sink: sink, nowSec: t);
            Assert.True(hints.IsTeleportLandingSafe);
            Assert.Equal(AllyId, hints.RecommendedTeleportAllyObjectId);
        }

        // Resolved spread hazard similarly keeps its 1.5s hit-tracker grace cache without blocking post-resolution stacking.
        var spreadSink = new EncounterMechanicSink();
        spreadSink.BeginFrame(Now);
        spreadSink.SubmitGoal(in stackHint);
        spreadSink.SubmitHazard(HazardSpec.Circle(Player, 4f, Now, resolveAt, ownerEntityId: PlayerId, actionId: 99u));
        Assert.True(spreadSink.HasLiveSpreadOwner(PlayerId, Now));
        Reject(Evaluate(objective: stackObjective, walkTarget: Ally, ally: Ally, sink: spreadSink, nowSec: Now));

        spreadSink.BeginFrame(resolveAt + 0.1f);
        spreadSink.SubmitGoal(in stackHint);
        Assert.Contains(PlayerId, spreadSink.KnownSpreadOwnerIds.ToArray());
        Assert.False(spreadSink.HasLiveSpreadOwner(PlayerId, resolveAt + 0.1f));
        var afterSpread = Evaluate(objective: stackObjective, walkTarget: Ally, ally: Ally, sink: spreadSink, nowSec: resolveAt + 0.1f);
        Assert.True(afterSpread.IsTeleportLandingSafe);
        Assert.Equal(AllyId, afterSpread.RecommendedTeleportAllyObjectId);
    }

    private static void Reject(MechanicsSolverHintsContext hints)
    {
        Assert.False(hints.IsTeleportLandingSafe);
        Assert.Equal(0UL, hints.RecommendedTeleportAllyObjectId);
    }

    private static MechanicsSolverHintsContext Evaluate(
        CombatObjectiveFrameOutput? objective = null,
        GuardGateOutput gate = default,
        EncounterMechanicSink? sink = null,
        HazardPrimitive[]? hazards = null,
        HazardPrimitive[]? raw = null,
        HazardPrimitive[]? future = null,
        Vector2? ally = null,
        Vector2? secondAlly = null,
        Vector2? previous = null,
        Vector2? walkTarget = null,
        Vector2? player = null,
        float? nowSec = null,
        float? earliestThreatSec = null)
    {
        var effectiveNow = nowSec ?? Now;
        var effectivePlayer = player ?? Player;
        var effectiveNowMs = (long)MathF.Round(effectiveNow * 1000f);
        var config = new Configuration();
        using var host = new EncounterHost(config);
        var pipeline = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(new MockMemApiData()));
        var position = ally ?? Ally;
        if (previous is { } previousPos)
        {
            pipeline.AllyKinematics.Update([new() { EntityId = AllyId, Position = previousPos }], Center, effectiveNow - 0.2f);
            pipeline.AllyKinematics.Update([new() { EntityId = AllyId, Position = position }], Center, effectiveNow);
        }
        var member = new PartyMemberSnapshot(2, AllyId, JobId.Scholar, 100, 50_000u, 50_000u, 10_000u, 10_000u, false)
        {
            IsTargetable = true,
            ResolvedPartyPosition = PartyPosition.H2,
            HitboxRadiusYalms = 0.5f,
            PositionYalms = new Vector3(position.X, 0f, position.Y)
        };
        PartyMemberSnapshot[] party = secondAlly is { } second
            ? [member, member with { Slot = 3, ObjectId = 3UL, ResolvedPartyPosition = PartyPosition.H1, PositionYalms = new Vector3(second.X, 0f, second.Y) }]
            : [member];
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(effectiveNowMs, 1292u, PlayerId),
            Player = new PlayerSnapshot(PlayerId, JobId.BlackMage, 100, new(effectivePlayer.X, 0f, effectivePlayer.Y), 0f,
                50_000u, 50_000u, 10_000u, 10_000u, InCombat: true),
            Party = party
        };
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateRect(Center, 20f, 20f));
        var perception = new PerceptionFrameSnapshot { NowSec = effectiveNow, NowMs = effectiveNowMs, PlayerXZ = effectivePlayer, Domain = domain };
        var solve = new TacticalSolveFrameOutput
        {
            Domain = domain,
            Result = new SolverResult
            {
                Tier = SolveTier.L2AnalyticRefined,
                Regime = CasterMovementRegime.PlannedInstant,
                NeedsMove = true,
                PlanNeedsMove = true,
                MovePermittedNow = true,
                TargetPoint = walkTarget ?? WalkTarget,
                RequiredMoveDistanceYalms = Vector2.Distance(effectivePlayer, walkTarget ?? WalkTarget),
                EarliestThreatSec = earliestThreatSec ?? 82.858f
            }
        };
        return WorldHintsAndEdgeLogSystem.BuildHintsContext(
            in frame, pipeline, in perception, objective ?? Objective, in solve, sink ?? new EncounterMechanicSink(),
            hazards ?? Circles, raw ?? hazards ?? Circles, future, in gate, SolverConfig.CasterTurret,
            safetyMarginYalms: 0.25f, takeoverActive: true, isNonHazardApproachOrDrift: false,
            stationDisplacedDurationMs: 0, knockbackLeadMs: 3000L, raidwideLeadMs: 5000L, tankBusterLeadMs: 5000L);
    }
}
