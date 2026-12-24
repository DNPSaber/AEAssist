using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Modules;

namespace AEAssist4.Mechanics;

/// <summary>Per-frame auxiliary context for converting <see cref="SolverResult"/> into <see cref="WorldHintsFrameOutput"/>.</summary>
public readonly struct MechanicsSolverHintsContext
{
    /// <summary>Initializes default hint context values.</summary>
    public MechanicsSolverHintsContext() { }

    /// <summary>Monotonic frame timestamp in milliseconds.</summary>
    public long SampledAtMs { get; init; }

    /// <summary>Whether movement control is currently guiding the player toward safety.</summary>
    public bool IsMovingToSafety { get; init; }

    /// <summary>Seconds until the next knockback impact (null if none imminent).</summary>
    public float? NextKnockbackInSec { get; init; }

    /// <summary>Knockback warning lead time in milliseconds.</summary>
    public long KnockbackLeadMs { get; init; }

    /// <summary>Seconds until the next raidwide impact (null if none imminent).</summary>
    public float? NextRaidwideInSec { get; init; }

    /// <summary>Raidwide warning lead time in milliseconds.</summary>
    public long RaidwideLeadMs { get; init; }

    /// <summary>Seconds until the next tank buster impact (null if none imminent).</summary>
    public float? NextTankBusterInSec { get; init; }

    /// <summary>Tank buster warning lead time in milliseconds.</summary>
    public long TankBusterLeadMs { get; init; }

    /// <summary>Bitmask of party slots requiring Esuna/cleanse.</summary>
    public byte ShouldCleanseMask { get; init; }

    /// <summary>Bitmask of party slots targeted by an imminent tank buster.</summary>
    public byte TankBusterPlayersMask { get; init; }

    /// <summary>Optional override for current position safety.</summary>
    public bool? CurrentPositionSafeOverride { get; init; }

    /// <summary>Optional dash safety result.</summary>
    public bool? IsDashSafe { get; init; }

    /// <summary>Optional fixed-distance dash safety result.</summary>
    public bool? IsFixedDashSafe { get; init; }

    /// <summary>Optional backdash safety result.</summary>
    public bool? IsBackdashSafe { get; init; }

    /// <summary>Whether to suppress all actions (pyretic/freezing).</summary>
    public bool SuppressActions { get; init; }

    /// <summary>Whether to suppress actions that force facing the target (gaze).</summary>
    public bool SuppressTargetFacingActions { get; init; }

    /// <summary>Imminent special mode (pyretic, no-movement, freezing).</summary>
    public WorldSpecialMode ImminentSpecialMode { get; init; }

    /// <summary>Whether forbidden facing directions (gaze) are active.</summary>
    public bool ForbiddenDirectionsActive { get; init; }

    /// <summary>Whether an encounter module or declarative engine is active.</summary>
    public bool HasActiveModule { get; init; }

    /// <summary>Whether turret cast-gated regime logic is active.</summary>
    public bool IsTurretMode { get; init; }

    /// <summary>Effective player move speed in yalms/s for duration estimation.</summary>
    public float EffectiveMoveSpeedYalmsPerSec { get; init; }

    /// <summary>Recommended Aetherial Manipulation ally ObjectId (0 if none).</summary>
    public ulong RecommendedTeleportAllyObjectId { get; init; }

    /// <summary>Net distance saved by teleporting relative to walking.</summary>
    public float TeleportGainYalms { get; init; }

    /// <summary>Whether the recommended teleport target landing is safe.</summary>
    public bool IsTeleportLandingSafe { get; init; }

    /// <summary>Whether an active player Ley Lines circle center is known.</summary>
    public bool HasActiveLeyLinesCenter { get; init; }

    /// <summary>Active player Ley Lines circle center (X, Z).</summary>
    public Vector2 ActiveLeyLinesCenterXZ { get; init; }

    /// <summary>Effective Ley Lines solve radius (default 2.85y).</summary>
    public float ActiveLeyLinesRadiusYalms { get; init; }

    /// <summary>Whether the Ley Lines center is currently safe.</summary>
    public bool IsLeyLinesCenterSafe { get; init; }

    /// <summary>Whether returning to the Ley Lines center via BetweenTheLines is safe.</summary>
    public bool IsBetweenTheLinesPathSafe { get; init; }

    /// <summary>Continuous milliseconds spent displaced outside the Ley Lines disk.</summary>
    public int LeyLinesDisplacedDurationMs { get; init; }

    /// <summary>Whether an external stochastic guidance prior (e.g. timeline channel) is supplied.</summary>
    public bool HasStochasticPrior { get; init; }

    /// <summary>External prior probability of mandatory movement in the upcoming window.</summary>
    public float StochasticMoveProb { get; init; }

    /// <summary>External prior P95 forced displacement distance (yalms).</summary>
    public float StochasticMoveDistanceP95Yalms { get; init; }

    /// <summary>External prior CVaR-20% instant GCD demand.</summary>
    public float StochasticMoveDemandCvarGcds { get; init; }

    /// <summary>External prior 20s Ley Lines dwell probability.</summary>
    public float StochasticLeyLinesDwellProb { get; init; }

    /// <summary>External prior mean instant GCD demand.</summary>
    public float ExpectedInstantDemandMeanGcds { get; init; }

    /// <summary>Milliseconds until the next untargetable/downtime window (-1 if unknown/none).</summary>
    public int NextUntargetableInMs { get; init; } = -1;

    /// <summary>Estimated duration of the next untargetable/downtime window in milliseconds.</summary>
    public int NextUntargetableDurationMs { get; init; }

    /// <summary>Forward horizon covered by <see cref="MovementPlanIntent"/> in milliseconds.</summary>
    public int MovementPlanHorizonMs { get; init; } = 15_000;

    /// <summary>Current and lookahead targetability flags for <see cref="MovementPlanIntent"/>.</summary>
    public TargetabilityFlags TargetabilityFlags { get; init; }

    /// <summary>Whether movement is driven solely by add range rather than a lethal mechanic.</summary>
    public bool IsMoveToAddOnly { get; init; }

    /// <summary>Creates a context with default lead windows.</summary>
    public static MechanicsSolverHintsContext Create(long sampledAtMs, bool isMovingToSafety = false) => new()
    {
        SampledAtMs = sampledAtMs,
        IsMovingToSafety = isMovingToSafety,
        KnockbackLeadMs = 3_000,
        RaidwideLeadMs = 5_000,
        TankBusterLeadMs = 5_000,
        HasActiveModule = true,
        NextUntargetableInMs = -1,
        MovementPlanHorizonMs = 15_000
    };
}

/// <summary>
/// Pure zero-allocation adapter converting <see cref="SolverResult"/> and combat hint metadata into
/// <see cref="WorldHintsFrameOutput"/> (including raidwide, tank buster, cleanse, and tank-buster masks).
/// </summary>
public static class MechanicsSolverHintsAdapter
{
    private const float MaxDerivedCastHorizonSec = 60f;
    private const float ImmediateMoveHoldThresholdSec = 0.05f;
    private const long DefaultAntiKnockbackFallbackWindowMs = 1_500;

    /// <summary>Converts solver output and context into an exclusive <see cref="WorldHintsFrameOutput"/>.</summary>
    public static WorldHintsFrameOutput Convert(in SolverResult result, in MechanicsSolverHintsContext context)
    {
        var knockbackLeadMs = context.KnockbackLeadMs > 0 ? context.KnockbackLeadMs : 3_000L;
        var raidwideLeadMs = context.RaidwideLeadMs > 0 ? context.RaidwideLeadMs : 5_000L;
        var tankBusterLeadMs = context.TankBusterLeadMs > 0 ? context.TankBusterLeadMs : 5_000L;

        long? maxCastTimeMs;
        if (result.MustInterruptCast)
        {
            maxCastTimeMs = 0L;
        }
        else if (float.IsFinite(result.TimeUntilMandatoryMoveSec) && result.TimeUntilMandatoryMoveSec <= MaxDerivedCastHorizonSec)
        {
            maxCastTimeMs = result.TimeUntilMandatoryMoveSec <= 0f
                ? 0L
                : (long)MathF.Floor(result.TimeUntilMandatoryMoveSec * 1000f);
        }
        else
        {
            maxCastTimeMs = null;
        }

        var forceCancelCast = result.MustInterruptCast;
        var immediateMoveRequired = result.NeedsMove
            && float.IsFinite(result.TimeUntilMandatoryMoveSec)
            && result.TimeUntilMandatoryMoveSec <= ImmediateMoveHoldThresholdSec;
        var holdCasts = context.IsTurretMode
            ? (result.Regime is CasterMovementRegime.PlannedInstant or CasterMovementRegime.EmergencyBreak || forceCancelCast)
            : (context.IsMovingToSafety || forceCancelCast || immediateMoveRequired);

        long? knockbackAtMs = ComputeImpactAtMs(context.SampledAtMs, context.NextKnockbackInSec, knockbackLeadMs, forceInclude: result.WantAntiKnockback);
        if (knockbackAtMs is null && result.WantAntiKnockback)
            knockbackAtMs = context.SampledAtMs + Math.Min(knockbackLeadMs, DefaultAntiKnockbackFallbackWindowMs);

        var raidwideAtMs = ComputeImpactAtMs(context.SampledAtMs, context.NextRaidwideInSec, raidwideLeadMs, forceInclude: false);
        var tankBusterAtMs = ComputeImpactAtMs(context.SampledAtMs, context.NextTankBusterInSec, tankBusterLeadMs, forceInclude: false);

        var isPositionSafe = context.CurrentPositionSafeOverride
            ?? (!result.NeedsMove && result.Tier != SolveTier.Unavoidable);
        var noMoveMode = context.ImminentSpecialMode == WorldSpecialMode.NoMovement;
        var suppressActions = context.SuppressActions
            || context.ImminentSpecialMode is WorldSpecialMode.Pyretic or WorldSpecialMode.Freezing;

        var speed = context.EffectiveMoveSpeedYalmsPerSec > 0.1f ? context.EffectiveMoveSpeedYalmsPerSec : 6.0f;
        var mandatoryMoveMs = float.IsFinite(result.TimeUntilMandatoryMoveSec) && result.TimeUntilMandatoryMoveSec >= 0f
            ? (int)Math.Min(int.MaxValue, MathF.Floor(result.TimeUntilMandatoryMoveSec * 1000f))
            : -1;
        var moveDurationMs = result.RequiredMoveDistanceYalms > 0f
            ? (int)Math.Min(int.MaxValue, MathF.Ceiling((result.RequiredMoveDistanceYalms / speed) * 1000f))
            : 0;
        var mobilityFlags = CasterMobilityFlags.IsAvailable;
        if (context.HasActiveLeyLinesCenter)
        {
            mobilityFlags |= CasterMobilityFlags.HasActiveLeyLinesCenter;
            if (result.StayedInLeyLines)
                mobilityFlags |= CasterMobilityFlags.CanStayInLeyLines;
            if (context.IsLeyLinesCenterSafe)
                mobilityFlags |= CasterMobilityFlags.IsLeyLinesCenterSafe;
            if (context.IsBetweenTheLinesPathSafe)
                mobilityFlags |= CasterMobilityFlags.IsBetweenTheLinesPathSafe;
        }
        if (context.RecommendedTeleportAllyObjectId != 0UL && context.IsTeleportLandingSafe)
            mobilityFlags |= CasterMobilityFlags.IsTeleportLandingSafe;

        var hasStochastic = result.HasStochasticPrior || context.HasStochasticPrior;
        var stochMoveProb = 0f;
        var stochDistP95 = 0f;
        var stochCvarGcds = 0f;
        var stochDwellProb = 0f;
        var stochMeanGcds = 0f;
        if (hasStochastic)
        {
            mobilityFlags |= CasterMobilityFlags.HasStochasticPrior;
            if (result.HasStochasticPrior && context.HasStochasticPrior)
            {
                // Merge live S2 branch prior with soft guidance conservatively (worst-case risk envelope).
                stochMoveProb = MathF.Max(result.StochasticMoveProb, context.StochasticMoveProb);
                stochDistP95 = MathF.Max(result.StochasticMoveDistanceP95Yalms, context.StochasticMoveDistanceP95Yalms);
                stochCvarGcds = MathF.Max(result.StochasticMoveDemandCvarGcds, context.StochasticMoveDemandCvarGcds);
                stochDwellProb = MathF.Min(result.StochasticLeyLinesDwellProb, context.StochasticLeyLinesDwellProb);
                stochMeanGcds = MathF.Max(result.ExpectedInstantDemandMeanGcds, context.ExpectedInstantDemandMeanGcds);
            }
            else if (result.HasStochasticPrior)
            {
                stochMoveProb = result.StochasticMoveProb;
                stochDistP95 = result.StochasticMoveDistanceP95Yalms;
                stochCvarGcds = result.StochasticMoveDemandCvarGcds;
                stochDwellProb = result.StochasticLeyLinesDwellProb;
                stochMeanGcds = result.ExpectedInstantDemandMeanGcds;
            }
            else
            {
                stochMoveProb = context.StochasticMoveProb;
                stochDistP95 = context.StochasticMoveDistanceP95Yalms;
                stochCvarGcds = context.StochasticMoveDemandCvarGcds;
                stochDwellProb = context.StochasticLeyLinesDwellProb;
                stochMeanGcds = context.ExpectedInstantDemandMeanGcds;
            }
        }

        if (context.IsMoveToAddOnly)
            mobilityFlags |= CasterMobilityFlags.IsMoveToAddOnly;

        var casterMobility = new CasterMobilityHints
        {
            RecommendedTeleportAllyObjectId = context.RecommendedTeleportAllyObjectId,
            ActiveLeyLinesCenterX = context.HasActiveLeyLinesCenter ? context.ActiveLeyLinesCenterXZ.X : 0f,
            ActiveLeyLinesCenterZ = context.HasActiveLeyLinesCenter ? context.ActiveLeyLinesCenterXZ.Y : 0f,
            ActiveLeyLinesRadiusYalms = context.HasActiveLeyLinesCenter
                ? (context.ActiveLeyLinesRadiusYalms > 0f ? context.ActiveLeyLinesRadiusYalms : 2.85f)
                : 0f,
            PreferredSlidecastDirX = result.PreferredSlidecastDir.X,
            PreferredSlidecastDirZ = result.PreferredSlidecastDir.Y,
            RequiredMoveDistanceYalms = result.RequiredMoveDistanceYalms,
            TeleportGainYalms = context.TeleportGainYalms,
            StochasticMoveProb = stochMoveProb,
            StochasticMoveDemandCvarGcds = stochCvarGcds,
            StochasticLeyLinesDwellProb = stochDwellProb,
            ExpectedInstantDemandMeanGcds = stochMeanGcds,
            StochasticMoveDistanceP95Yalms = stochDistP95,
            TimeUntilMandatoryMoveMs = mandatoryMoveMs,
            RequiredMoveDurationMs = moveDurationMs,
            UpcomingMoveDeadlineMs = mandatoryMoveMs,
            LeyLinesDisplacedDurationMs = context.HasActiveLeyLinesCenter ? Math.Max(0, context.LeyLinesDisplacedDurationMs) : 0,
            Regime = result.Regime,
            Flags = mobilityFlags,
            SlidecastStepsPlanned = result.SlidecastStepsPlanned
        };

        var movementPlan = BuildMovementPlan(
            in result,
            in context,
            mandatoryMoveMs,
            moveDurationMs,
            hasStochastic,
            stochMoveProb);

        var worldHints = new WorldHints
        {
            IsAvailable = true,
            MaxCastTimeMs = maxCastTimeMs,
            NextDowntimeInMs = context.NextUntargetableInMs >= 0 ? context.NextUntargetableInMs : null,
            NextDowntimeEndInMs = context.NextUntargetableInMs >= 0 && context.NextUntargetableDurationMs > 0
                ? (long)context.NextUntargetableInMs + context.NextUntargetableDurationMs
                : null,
            ImminentSpecialMode = context.ImminentSpecialMode,
            ForbiddenDirectionsActive = context.ForbiddenDirectionsActive,
            IsPositionSafe = isPositionSafe,
            IsDashSafe = noMoveMode ? false : context.IsDashSafe,
            IsFixedDashSafe = noMoveMode ? false : context.IsFixedDashSafe,
            IsBackdashSafe = noMoveMode ? false : context.IsBackdashSafe,
            CasterMobility = casterMobility,
            MovementPlan = movementPlan
        };

        return new WorldHintsFrameOutput(
            WorldHints: worldHints,
            HoldCasts: holdCasts,
            ForceCancelCast: forceCancelCast,
            SuppressActions: suppressActions,
            SuppressTargetFacingActions: context.SuppressTargetFacingActions,
            MaxCastTimeMs: maxCastTimeMs,
            RaidwideAtMs: raidwideAtMs,
            TankBusterAtMs: tankBusterAtMs,
            KnockbackAtMs: knockbackAtMs,
            ShouldCleanseMask: context.ShouldCleanseMask,
            TankBusterPlayersMask: context.TankBusterPlayersMask,
            HasActiveModule: context.HasActiveModule,
            IsExclusive: true);
    }

    private static MovementPlanIntent BuildMovementPlan(
        in SolverResult result,
        in MechanicsSolverHintsContext context,
        int mandatoryMoveMs,
        int moveDurationMs,
        bool hasStochastic,
        float stochMoveProb)
    {
        var horizonMs = context.MovementPlanHorizonMs > 0 ? context.MovementPlanHorizonMs : 15_000;
        var nextUntargInMs = context.NextUntargetableInMs >= 0 ? context.NextUntargetableInMs : -1;
        var nextUntargDurMs = Math.Max(0, context.NextUntargetableDurationMs);

        var targetFlags = context.TargetabilityFlags;
        if (nextUntargInMs >= 0 && nextUntargInMs <= horizonMs)
            targetFlags |= TargetabilityFlags.UntargetableSoon;

        var intentFlags = MovementIntentFlags.IsAvailable;
        if (hasStochastic)
            intentFlags |= MovementIntentFlags.HasStochasticBranches;

        Span<MovementSegment> segments = stackalloc MovementSegment[MovementPlanIntent.MaxSegments];
        var segCount = 0;

        if ((result.PlanNeedsMove || result.NeedsMove) && result.RequiredMoveDistanceYalms > 0f)
        {
            var startEarliestMs = 0;
            var deadlineMs = mandatoryMoveMs >= 0 ? Math.Max(mandatoryMoveMs, moveDurationMs) : moveDurationMs;
            var maxSingleStopMs = result.Regime == CasterMovementRegime.EmergencyBreak
                ? 0
                : (mandatoryMoveMs >= 0 ? Math.Max(0, mandatoryMoveMs) : horizonMs);
            var segFlags = MovementSegmentFlags.None;
            if (result.Regime == CasterMovementRegime.EmergencyBreak)
                segFlags |= MovementSegmentFlags.ContinuousRequired;
            if (context.IsMoveToAddOnly)
                segFlags |= MovementSegmentFlags.IsAddRangeOnly;
            if (hasStochastic && !result.NeedsMove)
                segFlags |= MovementSegmentFlags.IsStochastic;
            if (OverlapsUntargetableWindow(startEarliestMs, deadlineMs, nextUntargInMs, nextUntargDurMs))
                segFlags |= MovementSegmentFlags.OverlapsUntargetable;

            segments[segCount++] = new MovementSegment
            {
                StartEarliestMs = startEarliestMs,
                DeadlineMs = deadlineMs,
                DistanceYalms = result.RequiredMoveDistanceYalms,
                MaxSingleStopMs = maxSingleStopMs,
                Probability = hasStochastic && !result.NeedsMove ? Math.Clamp(stochMoveProb, 0f, 1f) : 1.0f,
                BranchMask = 0,
                Flags = segFlags,
            };
        }

        return MovementPlanIntent.Create(
            nextUntargInMs,
            nextUntargDurMs,
            horizonMs,
            targetFlags,
            intentFlags,
            segments[..segCount]);
    }

    internal static bool OverlapsUntargetableWindow(int segStartMs, int segDeadlineMs, int untargStartMs, int untargDurationMs)
    {
        if (untargStartMs < 0)
            return false;

        var segEndMs = Math.Max(segStartMs, segDeadlineMs);
        if (untargDurationMs <= 0)
            return segEndMs > untargStartMs;

        var untargEndMs = (long)untargStartMs + untargDurationMs;
        return segStartMs < untargEndMs && segEndMs > untargStartMs;
    }

    private static long? ComputeImpactAtMs(long sampledAtMs, float? remainingSec, long leadMs, bool forceInclude)
    {
        if (remainingSec is not { } sec || !float.IsFinite(sec) || sec < 0f)
            return null;

        var remainingMs = (long)MathF.Floor(sec * 1000f);
        if (!forceInclude && remainingMs > leadMs)
            return null;

        return sampledAtMs + remainingMs;
    }
}
