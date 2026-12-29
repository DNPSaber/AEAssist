using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Modules;

namespace AEAssist4.Mechanics;

/// <summary>
/// World hints provider backed by the built-in <see cref="MechanicsWorldHintsChannel"/>.
/// Exposes <see cref="PriorityTarget"/> consumed from the active declarative engine or script.
/// </summary>
[Service(typeof(IWorldHintsProvider))]
public sealed class CompositeWorldHintsProvider : IWorldHintsProvider
{
    private readonly MechanicsWorldHintsChannel _mechanicsChannel;

    /// <summary>DI constructor.</summary>
    public CompositeWorldHintsProvider(MechanicsWorldHintsChannel mechanicsChannel)
    {
        ArgumentNullException.ThrowIfNull(mechanicsChannel);
        _mechanicsChannel = mechanicsChannel;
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
        => frame.Encounter.IsPvp != true && _mechanicsChannel.IsMechanicsSolverActive;

    /// <inheritdoc />
    public WorldHintsFrameOutput Evaluate(in CombatFrame frame, in WorldHintsReadOptions options)
    {
        if (frame.Encounter.IsPvp == true || !_mechanicsChannel.IsMechanicsSolverActive)
            return default;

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

    /// <inheritdoc />
    public bool IsPositionSafe(in CombatFrame frame, Vector3 destination)
    {
        if (frame.Encounter.IsPvp == true || !_mechanicsChannel.IsMechanicsSolverActive)
            return true;

        return _mechanicsChannel.IsPositionSafe(in frame, destination);
    }

    /// <inheritdoc />
    public bool IsDashSafe(in CombatFrame frame, Vector3 from, Vector3 to)
        => IsDashSafe(in frame, from, to, isBlink: false);

    /// <summary>Evaluates whether a slide-dash or blink segment is safe under the active hints source.</summary>
    public bool IsDashSafe(in CombatFrame frame, Vector3 from, Vector3 to, bool isBlink)
        => IsDashSafe(in frame, from, to, isBlink, allowOccupiedCircleExit: false);

    internal bool IsDashSafe(in CombatFrame frame, Vector3 from, Vector3 to, bool isBlink, bool allowOccupiedCircleExit)
    {
        if (frame.Encounter.IsPvp == true || !_mechanicsChannel.IsMechanicsSolverActive)
            return true;

        return _mechanicsChannel.IsDashSafe(in frame, from, to, isBlink, allowOccupiedCircleExit);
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
    }
}
