using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Jobs;

namespace AEAssist4.Mechanics;

/// <summary>
/// <see cref="CombatObjectiveBuilder"/> 的时间轴法系软引导、阶段编排（SoftDrift / HardCommit / BranchMinimax）与战斗贴近内收辅助分部。
/// </summary>
public sealed partial class CombatObjectiveBuilder
{
    private void EvaluateTurretGuidanceHints(
        EncounterMechanicSink sink,
        bool hasSlotGoal,
        bool isInsideActiveStationAnchor,
        bool isTurretMode,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        Vector2 playerXZ,
        float nowSec,
        long nowMs,
        float safetyMarginYalms,
        ref GoalSpec goal,
        ref HardConstraintBuffer hardConstraints,
        out TimelineTurretHoldMode holdPolicyMode,
        out bool hasPreferredAm,
        out PreferredAmAlliesHint preferredAmHint)
    {
        holdPolicyMode = TimelineTurretHoldMode.Default;
        hasPreferredAm = false;
        preferredAmHint = default;

        if (_turretGuidance is null)
            return;

        if (_turretGuidance.TryGetHoldPolicy(nowMs, out var holdPolicy))
            holdPolicyMode = holdPolicy.Mode;

        if (!sink.HasGoal
            && !hasSlotGoal
            && !isInsideActiveStationAnchor
            && holdPolicyMode != TimelineTurretHoldMode.PreferStay
            && _turretGuidance.TryGetPrePosition(nowMs, out var prePos)
            && prePos.Active)
        {
            var anchorXZ = new Vector2(prePos.AnchorYalms.X, prePos.AnchorYalms.Z);
            var anchorDist = Vector2.Distance(playerXZ, anchorXZ);
            var withinDetour = prePos.MaxDetourYalms <= 0f || anchorDist <= prePos.MaxDetourYalms;
            if (withinDetour
                && domain.ContainsWalkable(anchorXZ, nowSec)
                && !IsPointInsideAnyHazard(activeHazards, anchorXZ, nowSec, safetyMarginYalms))
            {
                var weight = holdPolicyMode == TimelineTurretHoldMode.ImmediateMove ? 4.0f : 1.5f;
                goal = GoalSpec.CreatePointAnchor(anchorXZ, MathF.Max(0.35f, prePos.ToleranceYalms), anchorWeight: weight);
                hardConstraints.TryAddGoal(in goal, HardConstraintPriority.Low, id: 3u);
            }
        }

        if (isTurretMode)
            hasPreferredAm = _turretGuidance.TryGetPreferredAmAllies(nowMs, out preferredAmHint);
    }

    private PhaseChoreographyEvaluation EvaluatePhaseChoreographyStage(
        in CombatFrame frame,
        in PerceptionFrameSnapshot perception,
        EncounterMechanicSink sink,
        bool hasSlotGoal,
        bool isStillnessActiveOrImminent,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        MechanicsSettings settings,
        float moveSpeed,
        ref GoalSpec goal,
        ref bool goalIsMandatory,
        ref float goalDeadlineSec,
        ref HardConstraintBuffer hardConstraints,
        ref CombatValueField effectiveCombatValue,
        out bool hasChoreographyBranchRegions,
        out BranchSafeRegionBuffer8 choreographyBranchRegions,
        out byte choreographyBranchMask)
    {
        PhaseChoreographyEvaluation choreography = default;
        hasChoreographyBranchRegions = false;
        choreographyBranchRegions = default;
        choreographyBranchMask = 0;

        if (!settings.EnableTimelineChoreography || !_encounterHost.ActiveStrategyRuntime.HasChoreographyCues)
            return choreography;

        var hasChoreoTarget = TryGetPrimaryTargetPose(
            in frame,
            out var choreoTargetXZ,
            out var choreoTargetFacingRad,
            out var choreoTargetHitboxRadius);
        var phaseState = _timelineSnapshot?.PhaseState ?? default;
        var choreoInput = new PhaseChoreographyInput
        {
            NowSec = perception.NowSec,
            CombatElapsedMs = frame.Encounter.CombatElapsedMs ?? -1L,
            TimelinePhaseId = phaseState.PhaseId,
            TimelinePhaseElapsedMs = string.IsNullOrEmpty(phaseState.PhaseId) ? -1L : phaseState.PhaseElapsedMs,
            EncounterStageId = perception.CurrentStageId,
            LocalPartyPosition = perception.LocalPartyPosition,
            PlayerXZ = perception.PlayerXZ,
            MoveSpeedYalmsPerSec = moveSpeed,
            SnapshotCushionSec = settings.Coop.SnapshotCushionSec,
            SafetyMarginYalms = settings.Coop.SafetyMarginYalms,
            ArenaCenterXZ = domain.Arena.IsUnbounded ? Vector2.Zero : domain.Arena.Center,
            HasTarget = hasChoreoTarget,
            TargetXZ = choreoTargetXZ,
            TargetFacingRad = choreoTargetFacingRad,
            TargetHitboxRadiusYalms = choreoTargetHitboxRadius,
            HasDynamicSlotOrGoal = sink.HasGoal || hasSlotGoal,
            ActiveDynamicBranchMask = sink.ActiveBranchMask,
            IsStillnessActiveOrImminent = isStillnessActiveOrImminent
        };

        Span<uint> activeActionIds = stackalloc uint[64];
        var activeActionCount = 0;
        var hazardMeta = sink.HazardMeta;
        for (var i = 0; i < hazardMeta.Length && activeActionCount < activeActionIds.Length; i++)
        {
            var actionId = hazardMeta[i].ActionId;
            if (actionId != 0u)
                activeActionIds[activeActionCount++] = actionId;
        }
        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length && activeActionCount < activeActionIds.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.Category == CombatEntityCategory.Hostile
                && entity.IsCasting == true
                && entity.CastActionId is { } castActionId
                && castActionId != 0u)
            {
                activeActionIds[activeActionCount++] = castActionId;
            }
        }

        choreography = PhaseChoreographyPlanner.Evaluate(
            _encounterHost.ActiveStrategyRuntime,
            in choreoInput,
            in domain,
            activeHazards,
            activeActionIds[..activeActionCount],
            sink.FutureHazards);

        if (choreography.Stage == ChoreographyStage.HardCommit)
        {
            var hardGoal = choreography.HardGoal;
            hardConstraints.TryAddGoal(in hardGoal, HardConstraintPriority.Normal, id: 4u);
            if (!sink.HasGoal && !hasSlotGoal)
                goal = hardGoal;
            if (hardGoal.DeadlineSec > 0f && float.IsFinite(hardGoal.DeadlineSec))
                goalDeadlineSec = float.IsFinite(goalDeadlineSec) ? MathF.Min(goalDeadlineSec, hardGoal.DeadlineSec) : hardGoal.DeadlineSec;
            if (choreography.TimeToResolveSec <= 2.2f)
                goalIsMandatory = true;
        }
        else if (choreography.Stage == ChoreographyStage.BranchMinimax && sink.ActiveBranchMask == 0 && choreography.BranchMask != 0)
        {
            hasChoreographyBranchRegions = true;
            choreographyBranchRegions = choreography.BranchRegions;
            choreographyBranchMask = choreography.BranchMask;
        }
        else if (choreography.Stage == ChoreographyStage.SoftDrift && effectiveCombatValue.IsActive)
        {
            effectiveCombatValue = effectiveCombatValue.WithSoftDriftZone(
                JobZoneTags.ChoreographySoftDrift,
                choreography.ResolvedAnchorXZ,
                choreography.ToleranceYalms,
                choreography.EffectiveSoftWeight);
        }

        return choreography;
    }

    private static void ComputeTuckedApproachGoal(
        in GoalSpec defaultCombatGoal,
        in CombatValueField effectiveCombatValue,
        float arrivalDeadbandYalms,
        out GoalSpec approachGoal,
        out CombatValueField approachCombatValue)
    {
        // 略微内收到达死区余量，避免 MovementArbiter 提前停步在攻击环外缘导致贴近不足或边界抖动。
        var deadband = Math.Clamp(arrivalDeadbandYalms, 0.25f, 0.40f);
        if (effectiveCombatValue.IsMelee)
        {
            var tuck = MathF.Max(0.45f, deadband + 0.20f);
            var minSafeMaxR = MathF.Max(defaultCombatGoal.MinRangeYalms + 0.10f, effectiveCombatValue.TargetHitboxRadiusYalms + 0.50f);
            var tuckedMaxR = MathF.Max(minSafeMaxR, defaultCombatGoal.MaxRangeYalms - tuck);
            var tuckedReach = MathF.Max(0.50f, effectiveCombatValue.MeleeReachYalms - tuck);
            approachGoal = defaultCombatGoal with { MaxRangeYalms = tuckedMaxR };
            approachCombatValue = effectiveCombatValue with { MeleeReachYalms = tuckedReach };
        }
        else
        {
            var tuck = MathF.Max(1.0f, deadband + 0.50f);
            var minSafeMaxR = MathF.Max(5.0f, effectiveCombatValue.TargetHitboxRadiusYalms + 5.0f);
            var tuckedMaxR = MathF.Max(minSafeMaxR, defaultCombatGoal.MaxRangeYalms - tuck);
            var tuckedReach = MathF.Max(5.0f, effectiveCombatValue.RangedMaxRangeYalms - tuck);
            approachGoal = defaultCombatGoal with { MaxRangeYalms = tuckedMaxR };
            approachCombatValue = effectiveCombatValue with { RangedMaxRangeYalms = tuckedReach };
        }
    }

    private static bool ShouldTriggerSoftDriftCheck(
        in PhaseChoreographyEvaluation choreography,
        in CombatValueField effectiveCombatValue,
        bool hasSoftSinkAnchor,
        Vector2 playerXZ) =>
        (choreography.Stage == ChoreographyStage.SoftDrift
            && (effectiveCombatValue.IsActive && effectiveCombatValue.ValueZones.TryGetSoftDriftZone(out var softDriftZone)
                ? !softDriftZone.Contains(playerXZ)
                : Vector2.Distance(playerXZ, choreography.ResolvedAnchorXZ) > choreography.ToleranceYalms + 0.02f))
        || (hasSoftSinkAnchor
            && effectiveCombatValue.IsActive
            && effectiveCombatValue.ValueZones.TryGetSoftDriftZone(out var sinkSoftZone)
            && !sinkSoftZone.Contains(playerXZ));
}
