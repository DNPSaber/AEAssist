using System.Numerics;
using AEAssist4.CombatRoutine;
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
    private Func<Vector3, Vector3, bool>? _blinkDashSafeProbe;
    private Func<Vector3, Vector3, bool>? _guardDashSafeProbe;
    private Func<Vector3, Vector3, bool, bool>? _solverSlideDashProbe;
    private Func<Vector3, bool>? _guardPositionSafeProbe;
    private Func<Vector3, Vector3, float, Vector3>? _targetDashDestinationResolver;
    private readonly PriorityTargetSpec[] _forbiddenTargets = new PriorityTargetSpec[EncounterMechanicSink.MaxForbiddenTargets];
    private int _forbiddenTargetCount;

    /// <summary>Whether the built-in mechanics solver currently holds exclusive hints ownership.</summary>
    public bool IsMechanicsSolverActive { get; private set; }

    /// <summary>Monotonic timestamp (ms) of the latest published frame hints.</summary>
    public long LastPublishedAtMs { get; private set; } = long.MinValue;

    /// <summary>Latest published frame hints output (always exclusive when active).</summary>
    public WorldHintsFrameOutput LatestOutput { get; private set; }

    /// <summary>Latest priority target recommendation emitted by the active encounter engine/script.</summary>
    public PriorityTargetSpec? LatestPriorityTarget { get; private set; }

    /// <summary>本帧是否禁止攻击所有敌对目标。</summary>
    public bool ForbidAllTargets { get; private set; }

    /// <summary>本帧最新发布的禁止攻击目标列表（零堆分配）。</summary>
    public ReadOnlySpan<PriorityTargetSpec> LatestForbiddenTargets => _forbiddenTargets.AsSpan(0, _forbiddenTargetCount);

    /// <summary>最新发布的定向格挡剩余毫秒；未激活或无提示时为 null。</summary>
    public long? NextDirectionalParryInMs => IsMechanicsSolverActive ? LatestOutput.WorldHints.NextDirectionalParryInMs : null;

    /// <summary>最新发布的坦克换仇提示剩余毫秒；未激活或无提示时为 null。</summary>
    public long? NextTankSwapInMs => IsMechanicsSolverActive ? LatestOutput.WorldHints.NextTankSwapInMs : null;

    /// <summary>最新发布的打断提示剩余毫秒；未激活或无提示时为 null。</summary>
    public long? NextInterruptInMs => IsMechanicsSolverActive ? LatestOutput.WorldHints.NextInterruptInMs : null;

    /// <summary>最新发布的敌方驱散提示剩余毫秒；未激活或无提示时为 null。</summary>
    public long? NextDispelInMs => IsMechanicsSolverActive ? LatestOutput.WorldHints.NextDispelInMs : null;

    /// <summary>最新发布的抬血检定提示剩余毫秒；未激活或无提示时为 null。</summary>
    public long? NextHealCheckInMs => IsMechanicsSolverActive ? LatestOutput.WorldHints.NextHealCheckInMs : null;

    /// <summary>最新发布的通用减伤窗口提示剩余毫秒；未激活或无提示时为 null。</summary>
    public long? NextMitigationInMs => IsMechanicsSolverActive ? LatestOutput.WorldHints.NextMitigationInMs : null;

    /// <summary>最新发布的抬血检定点名小队槽位位掩码；未激活时为 0。</summary>
    public ulong HealCheckPlayersMask => IsMechanicsSolverActive ? LatestOutput.WorldHints.HealCheckPlayersMask : 0UL;

    /// <summary>最新发布的防击退协同规划模式；未激活时为 <see cref="AntiKnockbackPlanMode.None"/>。</summary>
    public AntiKnockbackPlanMode AntiKnockbackPlan => IsMechanicsSolverActive ? LatestOutput.WorldHints.AntiKnockbackPlan : AntiKnockbackPlanMode.None;

    /// <summary>Publishes single-frame hints and activates exclusive ownership.</summary>
    public void Publish(
        in WorldHintsFrameOutput output,
        long sampledAtMs,
        PriorityTargetSpec? priorityTarget = null,
        ReadOnlySpan<PriorityTargetSpec> forbiddenTargets = default,
        bool forbidAllTargets = false)
    {
        IsMechanicsSolverActive = true;
        LastPublishedAtMs = sampledAtMs;
        LatestOutput = output with { IsExclusive = true };
        LatestPriorityTarget = priorityTarget;
        ForbidAllTargets = forbidAllTargets;
        var count = Math.Min(forbiddenTargets.Length, _forbiddenTargets.Length);
        if (count > 0)
            forbiddenTargets[..count].CopyTo(_forbiddenTargets);
        _forbiddenTargetCount = count;
    }

    /// <summary>Converts solver output and publishes it directly.</summary>
    public WorldHintsFrameOutput PublishFromSolver(
        in SolverResult result,
        in MechanicsSolverHintsContext context,
        PriorityTargetSpec? priorityTarget = null,
        ReadOnlySpan<PriorityTargetSpec> forbiddenTargets = default,
        bool forbidAllTargets = false)
        => PublishFromSolver(in result, in context, ReadOnlySpan<TrajectorySegment>.Empty, priorityTarget, forbiddenTargets, forbidAllTargets);

    /// <summary>将求解器结果与多段轨迹一并转换并发布（零堆分配）。</summary>
    public WorldHintsFrameOutput PublishFromSolver(
        in SolverResult result,
        in MechanicsSolverHintsContext context,
        ReadOnlySpan<TrajectorySegment> trajectorySegments,
        PriorityTargetSpec? priorityTarget = null,
        ReadOnlySpan<PriorityTargetSpec> forbiddenTargets = default,
        bool forbidAllTargets = false)
    {
        var output = MechanicsSolverHintsAdapter.Convert(in result, in context, trajectorySegments);
        Publish(in output, context.SampledAtMs, priorityTarget, forbiddenTargets, forbidAllTargets);
        return output;
    }

    /// <summary>Registers on-demand geometric safety probes for both primary solver hazards and guard hazards.</summary>
    public void SetGeometrySafetyProbes(
        Func<Vector3, bool>? positionSafeProbe,
        Func<Vector3, Vector3, bool>? dashSafeProbe,
        Func<Vector3, bool>? guardPositionSafeProbe = null,
        Func<Vector3, Vector3, bool>? guardDashSafeProbe = null,
        Func<Vector3, Vector3, bool>? blinkDashSafeProbe = null,
        Func<Vector3, Vector3, float, Vector3>? targetDashDestinationResolver = null)
    {
        _positionSafeProbe = positionSafeProbe;
        _dashSafeProbe = dashSafeProbe;
        _guardPositionSafeProbe = guardPositionSafeProbe;
        _guardDashSafeProbe = guardDashSafeProbe;
        _blinkDashSafeProbe = blinkDashSafeProbe;
        _targetDashDestinationResolver = targetDashDestinationResolver;
        _solverSlideDashProbe = null;
    }

    internal void SetSolverGeometrySafetyProbes(
        Func<Vector3, bool> positionSafeProbe,
        Func<Vector3, Vector3, bool, bool> slideDashProbe,
        Func<Vector3, bool> guardPositionSafeProbe,
        Func<Vector3, Vector3, bool> blinkDashSafeProbe,
        Func<Vector3, Vector3, float, Vector3> targetDashDestinationResolver)
    {
        SetGeometrySafetyProbes(positionSafeProbe, null, guardPositionSafeProbe, null, blinkDashSafeProbe, targetDashDestinationResolver);
        _solverSlideDashProbe = slideDashProbe;
    }

    /// <summary>Resolves target-dash landing coordinates with wall-boss outer-boundary clamping when available.</summary>
    public Vector3 ResolveTargetDashDestination(Vector3 playerPos, Vector3 targetPos, float targetHitboxRadius)
    {
        if (IsMechanicsSolverActive && _targetDashDestinationResolver is { } resolver)
            return resolver(playerPos, targetPos, targetHitboxRadius);

        return MovementActionCatalog.ComputeTargetDashDestination(playerPos, targetPos, targetHitboxRadius);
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
        => IsDashSafe(in frame, from, to, isBlink: false);

    /// <summary>Evaluates whether a slide-dash or blink segment is safe across both solver and guard hazards.</summary>
    public bool IsDashSafe(in CombatFrame frame, Vector3 from, Vector3 to, bool isBlink)
        => IsDashSafe(in frame, from, to, isBlink, allowOccupiedCircleExit: false);

    internal bool IsDashSafe(in CombatFrame frame, Vector3 from, Vector3 to, bool isBlink, bool allowOccupiedCircleExit)
    {
        if (!IsMechanicsSolverActive || frame.Encounter.IsPvp == true)
            return true;

        if (LatestOutput.WorldHints.ImminentSpecialMode == WorldSpecialMode.NoMovement)
            return false;

        if (isBlink)
        {
            if (_guardPositionSafeProbe is { } guardPosProbe && !guardPosProbe(to))
                return false;

            if (_blinkDashSafeProbe is { } blinkProbe)
                return blinkProbe(from, to);

            if (_positionSafeProbe is { } posProbe)
                return posProbe(to);

            return LatestOutput.WorldHints.IsDashSafe ?? true;
        }

        if (_solverSlideDashProbe is { } slideDashProbe)
            return slideDashProbe(from, to, allowOccupiedCircleExit);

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
        ForbidAllTargets = false;
        _forbiddenTargetCount = 0;
        _positionSafeProbe = null;
        _dashSafeProbe = null;
        _blinkDashSafeProbe = null;
        _solverSlideDashProbe = null;
        _guardPositionSafeProbe = null;
        _guardDashSafeProbe = null;
        _targetDashDestinationResolver = null;
    }
}
