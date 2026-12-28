using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Modules;

namespace AEAssist4.Mechanics;

/// <summary>Marker interface for the external world hints source (BossModReborn).</summary>
public interface IExternalWorldHintsSource : IWorldHintsProvider
{
}

/// <summary>Adapts <see cref="BossModRebornIpc"/> as an <see cref="IExternalWorldHintsSource"/>.</summary>
[Service(typeof(IExternalWorldHintsSource))]
internal sealed class BossModRebornWorldHintsAdapter : IExternalWorldHintsSource
{
    private readonly BossModRebornIpc _ipc;
    private readonly Configuration _configuration;

    /// <summary>Initializes the BMR adapter.</summary>
    public BossModRebornWorldHintsAdapter(BossModRebornIpc ipc, Configuration configuration)
    {
        _ipc = ipc;
        _configuration = configuration;
    }

    /// <summary>Underlying shared BMR IPC singleton.</summary>
    internal BossModRebornIpc Ipc => _ipc;

    /// <inheritdoc />
    public int Priority => 0;

    /// <inheritdoc />
    public bool IsActiveFor(in CombatFrame frame)
        => _configuration.CombatRoutine.BossModIntegrationEnabled
            && frame.Encounter is { DutyState: DutyState.InProgress, IsPvp: false };

    /// <inheritdoc />
    public WorldHintsFrameOutput Evaluate(in CombatFrame frame, in WorldHintsReadOptions options)
    {
        if (!_configuration.CombatRoutine.BossModIntegrationEnabled)
        {
            _ipc.Reset();
            return default;
        }

        var hints = _ipc.Read(
            in frame,
            options.SkipDashSafetyActionIds,
            options.RaidwideLeadMs,
            options.TankBusterLeadMs,
            options.KnockbackLeadMs);

        return new WorldHintsFrameOutput(
            WorldHints: hints.WorldHints,
            HoldCasts: hints.HoldCasts,
            ForceCancelCast: hints.ForceCancelCast,
            SuppressActions: hints.SuppressActions,
            SuppressTargetFacingActions: hints.SuppressTargetFacingActions,
            MaxCastTimeMs: hints.MaxCastTimeMs,
            RaidwideAtMs: hints.RaidwideAtMs,
            TankBusterAtMs: hints.TankBusterAtMs,
            KnockbackAtMs: hints.KnockbackAtMs,
            ShouldCleanseMask: hints.ShouldCleanseMask,
            TankBusterPlayersMask: hints.TankBusterPlayersMask,
            ForbiddenDirectionsNextInMs: hints.ForbiddenDirectionsNextInMs,
            HasActiveModule: hints.HasActiveModule,
            IsExclusive: false);
    }

    /// <inheritdoc />
    public bool IsPositionSafe(in CombatFrame frame, Vector3 destination)
        => !_configuration.CombatRoutine.BossModIntegrationEnabled || _ipc.IsPositionSafe(in frame, destination);

    /// <inheritdoc />
    public bool IsDashSafe(in CombatFrame frame, Vector3 from, Vector3 to)
        => !_configuration.CombatRoutine.BossModIntegrationEnabled || _ipc.IsDashSafe(in frame, from, to);

    /// <inheritdoc />
    public void Reset() => _ipc.Reset();
}

/// <summary>
/// Composite world hints provider enforcing strict mutual exclusion between the built-in
/// <see cref="MechanicsWorldHintsChannel"/> and the fallback BossModReborn channel.
/// Exposes <see cref="PriorityTarget"/> consumed from the active declarative engine or script.
/// </summary>
[Service(typeof(IWorldHintsProvider))]
public sealed class CompositeWorldHintsProvider : IWorldHintsProvider
{
    private readonly MechanicsWorldHintsChannel _mechanicsChannel;
    private readonly IWorldHintsProvider? _fallbackProvider;
    private bool _fallbackWasEvaluated;

    /// <summary>DI constructor.</summary>
    public CompositeWorldHintsProvider(
        MechanicsWorldHintsChannel mechanicsChannel,
        IExternalWorldHintsSource? externalFallback = null)
        : this(mechanicsChannel, (IWorldHintsProvider?)externalFallback)
    {
    }

    /// <summary>Internal constructor for tests.</summary>
    internal CompositeWorldHintsProvider(
        MechanicsWorldHintsChannel mechanicsChannel,
        IWorldHintsProvider? fallbackProvider)
    {
        ArgumentNullException.ThrowIfNull(mechanicsChannel);
        _mechanicsChannel = mechanicsChannel;
        _fallbackProvider = fallbackProvider;
    }

    /// <summary>Whether the built-in mechanics solver currently holds exclusive ownership.</summary>
    public bool IsMechanicsSolverActive => _mechanicsChannel.IsMechanicsSolverActive;

    /// <summary>Latest priority target recommendation from the active mechanics engine/script.</summary>
    public PriorityTargetSpec? PriorityTarget => _mechanicsChannel.IsMechanicsSolverActive
        ? _mechanicsChannel.LatestPriorityTarget
        : null;

    /// <inheritdoc />
    public int Priority => 100;

    /// <inheritdoc />
    public bool IsActiveFor(in CombatFrame frame)
    {
        if (frame.Encounter.IsPvp == true)
            return false;

        if (_mechanicsChannel.IsMechanicsSolverActive)
            return true;

        return _fallbackProvider is not null && _fallbackProvider.IsActiveFor(in frame);
    }

    /// <inheritdoc />
    public WorldHintsFrameOutput Evaluate(in CombatFrame frame, in WorldHintsReadOptions options)
    {
        if (frame.Encounter.IsPvp == true)
        {
            ResetFallbackIfNeeded();
            return default;
        }

        if (_mechanicsChannel.IsMechanicsSolverActive)
        {
            ResetFallbackIfNeeded();
            var output = _mechanicsChannel.LatestOutput with { IsExclusive = true };
            var plan = output.WorldHints.MovementPlan;
            if (plan.IsAvailable
                && plan.NextUntargetableInMs < 0
                && frame.WorldHints.NextDowntimeInMs is { } dtIn
                && dtIn >= 0L)
            {
                var untargInMs = (int)Math.Min(int.MaxValue, dtIn);
                var untargDurMs = frame.WorldHints.NextDowntimeEndInMs is { } dtEnd && dtEnd > dtIn
                    ? (int)Math.Min(int.MaxValue, dtEnd - dtIn)
                    : 0;
                var segCount = Math.Min((int)plan.SegmentCount, MovementPlanIntent.MaxSegments);
                Span<MovementSegment> segs = stackalloc MovementSegment[MovementPlanIntent.MaxSegments];
                for (var i = 0; i < segCount; i++)
                {
                    var seg = plan.GetSegment(i);
                    if (MechanicsSolverHintsAdapter.OverlapsUntargetableWindow(seg.StartEarliestMs, seg.DeadlineMs, untargInMs, untargDurMs))
                        seg = seg with { Flags = seg.Flags | MovementSegmentFlags.OverlapsUntargetable };
                    segs[i] = seg;
                }

                var tFlags = plan.TargetabilityFlags;
                if (untargInMs <= plan.HorizonMs)
                    tFlags |= TargetabilityFlags.UntargetableSoon;
                var enrichedPlan = MovementPlanIntent.Create(
                    untargInMs,
                    untargDurMs,
                    plan.HorizonMs,
                    tFlags,
                    plan.IntentFlags,
                    segs[..segCount]);
                output = output with
                {
                    WorldHints = output.WorldHints with
                    {
                        NextDowntimeInMs = untargInMs,
                        NextDowntimeEndInMs = untargDurMs > 0 ? (long)untargInMs + untargDurMs : null,
                        MovementPlan = enrichedPlan,
                    }
                };
            }

            return output;
        }

        if (_fallbackProvider is null || !_fallbackProvider.IsActiveFor(in frame))
        {
            ResetFallbackIfNeeded();
            return default;
        }

        _fallbackWasEvaluated = true;
        return _fallbackProvider.Evaluate(in frame, in options);
    }

    /// <inheritdoc />
    public bool IsPositionSafe(in CombatFrame frame, Vector3 destination)
    {
        if (frame.Encounter.IsPvp == true)
            return true;

        if (_mechanicsChannel.IsMechanicsSolverActive)
            return _mechanicsChannel.IsPositionSafe(in frame, destination);

        return _fallbackProvider?.IsPositionSafe(in frame, destination) ?? true;
    }

    /// <inheritdoc />
    public bool IsDashSafe(in CombatFrame frame, Vector3 from, Vector3 to)
        => IsDashSafe(in frame, from, to, isBlink: false);

    /// <summary>Evaluates whether a slide-dash or blink segment is safe under the active hints source.</summary>
    public bool IsDashSafe(in CombatFrame frame, Vector3 from, Vector3 to, bool isBlink)
        => IsDashSafe(in frame, from, to, isBlink, allowOccupiedCircleExit: false);

    internal bool IsDashSafe(in CombatFrame frame, Vector3 from, Vector3 to, bool isBlink, bool allowOccupiedCircleExit)
    {
        if (frame.Encounter.IsPvp == true)
            return true;

        if (_mechanicsChannel.IsMechanicsSolverActive)
            return _mechanicsChannel.IsDashSafe(in frame, from, to, isBlink, allowOccupiedCircleExit);

        return _fallbackProvider?.IsDashSafe(in frame, from, to) ?? true;
    }

    /// <summary>Resolves target-dash landing coordinates with wall-boss outer-boundary clamping when mechanics solver is active.</summary>
    internal Vector3 ResolveTargetDashDestination(Vector3 playerPos, Vector3 targetPos, float targetHitboxRadius)
    {
        if (_mechanicsChannel.IsMechanicsSolverActive)
            return _mechanicsChannel.ResolveTargetDashDestination(playerPos, targetPos, targetHitboxRadius);

        return MovementActionCatalog.ComputeTargetDashDestination(playerPos, targetPos, targetHitboxRadius);
    }

    /// <inheritdoc />
    public void Reset()
    {
        _fallbackProvider?.Reset();
        _fallbackWasEvaluated = false;
    }

    private void ResetFallbackIfNeeded()
    {
        if (!_fallbackWasEvaluated)
            return;

        _fallbackProvider?.Reset();
        _fallbackWasEvaluated = false;
    }
}
