using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Modules;

namespace AEAssist4.Mechanics;

/// <summary>
/// Single-threaded publishing slot for the built-in mechanics solver's frame hints.
/// Also stores the latest priority target recommendation and supports dual-source
/// (solver + guard hazard) dash/position safety probes.
/// </summary>
[Service]
public sealed class MechanicsWorldHintsChannel
{
    private Func<Vector3, bool>? _positionSafeProbe;
    private Func<Vector3, Vector3, bool>? _dashSafeProbe;
    private Func<Vector3, Vector3, bool>? _guardDashSafeProbe;
    private Func<Vector3, bool>? _guardPositionSafeProbe;

    /// <summary>Whether the built-in mechanics solver currently holds exclusive hints ownership.</summary>
    public bool IsMechanicsSolverActive { get; private set; }

    /// <summary>Monotonic timestamp (ms) of the latest published frame hints.</summary>
    public long LastPublishedAtMs { get; private set; } = long.MinValue;

    /// <summary>Latest published frame hints output (always exclusive when active).</summary>
    public WorldHintsFrameOutput LatestOutput { get; private set; }

    /// <summary>Latest priority target recommendation emitted by the active encounter engine/script.</summary>
    public PriorityTargetSpec? LatestPriorityTarget { get; private set; }

    /// <summary>Publishes single-frame hints and activates exclusive ownership.</summary>
    public void Publish(in WorldHintsFrameOutput output, long sampledAtMs, PriorityTargetSpec? priorityTarget = null)
    {
        IsMechanicsSolverActive = true;
        LastPublishedAtMs = sampledAtMs;
        LatestOutput = output with { IsExclusive = true };
        LatestPriorityTarget = priorityTarget;
    }

    /// <summary>Converts solver output and publishes it directly.</summary>
    public WorldHintsFrameOutput PublishFromSolver(
        in SolverResult result,
        in MechanicsSolverHintsContext context,
        PriorityTargetSpec? priorityTarget = null)
    {
        var output = MechanicsSolverHintsAdapter.Convert(in result, in context);
        Publish(in output, context.SampledAtMs, priorityTarget);
        return output;
    }

    /// <summary>Registers on-demand geometric safety probes for both primary solver hazards and guard hazards.</summary>
    public void SetGeometrySafetyProbes(
        Func<Vector3, bool>? positionSafeProbe,
        Func<Vector3, Vector3, bool>? dashSafeProbe,
        Func<Vector3, bool>? guardPositionSafeProbe = null,
        Func<Vector3, Vector3, bool>? guardDashSafeProbe = null)
    {
        _positionSafeProbe = positionSafeProbe;
        _dashSafeProbe = dashSafeProbe;
        _guardPositionSafeProbe = guardPositionSafeProbe;
        _guardDashSafeProbe = guardDashSafeProbe;
    }

    /// <summary>Evaluates whether a landing position is safe across both solver and guard hazards.</summary>
    public bool IsPositionSafe(in CombatFrame frame, Vector3 destination)
    {
        if (!IsMechanicsSolverActive || frame.Encounter.IsPvp == true)
            return true;

        if (_guardPositionSafeProbe is { } guardProbe && !guardProbe(destination))
            return false;

        if (_positionSafeProbe is { } probe)
            return probe(destination);

        return LatestOutput.WorldHints.IsPositionSafe ?? true;
    }

    /// <summary>Evaluates whether a dash segment is safe across both solver and guard hazards.</summary>
    public bool IsDashSafe(in CombatFrame frame, Vector3 from, Vector3 to)
    {
        if (!IsMechanicsSolverActive || frame.Encounter.IsPvp == true)
            return true;

        if (LatestOutput.WorldHints.ImminentSpecialMode == WorldSpecialMode.NoMovement)
            return false;

        // P0 fix: check guard hazards in addition to solver hazards so dashes never clip imminent guard AOEs.
        if (_guardDashSafeProbe is { } guardProbe && !guardProbe(from, to))
            return false;

        if (_dashSafeProbe is { } probe)
            return probe(from, to);

        return LatestOutput.WorldHints.IsDashSafe ?? true;
    }

    /// <summary>Deactivates the built-in channel and clears cached outputs so fallback providers resume seamlessly.</summary>
    public void Deactivate()
    {
        IsMechanicsSolverActive = false;
        LastPublishedAtMs = long.MinValue;
        LatestOutput = default;
        LatestPriorityTarget = null;
        _positionSafeProbe = null;
        _dashSafeProbe = null;
        _guardPositionSafeProbe = null;
        _guardDashSafeProbe = null;
    }
}
