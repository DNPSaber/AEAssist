using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Modules;

namespace AEAssist4.Mechanics;

/// <summary>Per-frame auxiliary context for converting <see cref="SolverResult"/> into <see cref="WorldHintsFrameOutput"/>.</summary>
public readonly struct MechanicsSolverHintsContext
{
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

    /// <summary>Creates a context with default lead windows.</summary>
    public static MechanicsSolverHintsContext Create(long sampledAtMs, bool isMovingToSafety = false) => new()
    {
        SampledAtMs = sampledAtMs,
        IsMovingToSafety = isMovingToSafety,
        KnockbackLeadMs = 3_000,
        RaidwideLeadMs = 5_000,
        TankBusterLeadMs = 5_000,
        HasActiveModule = true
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
        var holdCasts = context.IsMovingToSafety || forceCancelCast || immediateMoveRequired;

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

        var worldHints = new WorldHints
        {
            IsAvailable = true,
            MaxCastTimeMs = maxCastTimeMs,
            ImminentSpecialMode = context.ImminentSpecialMode,
            ForbiddenDirectionsActive = context.ForbiddenDirectionsActive,
            IsPositionSafe = isPositionSafe,
            IsDashSafe = noMoveMode ? false : context.IsDashSafe,
            IsFixedDashSafe = noMoveMode ? false : context.IsFixedDashSafe,
            IsBackdashSafe = noMoveMode ? false : context.IsBackdashSafe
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
