using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Dancer.DancerActions;
using static AEAssist4.Jobs.Dancer.DancerJobFacts;

namespace AEAssist.ACR.DancerAI;

/// <summary>舞者跨帧追踪器的只读值快照，供纯求值阶段零可变写入地读取。</summary>
internal readonly record struct DancerTrackerSnapshot(
    long CombatStartSampledAtMs,
    bool HasPendingStep,
    byte PendingStepBaseCompleted,
    uint PendingStepActionId,
    long PendingStepDispatchedAtMs,
    BurstAnchorTracker BurstAnchor)
{
    /// <summary>判断指定舞步当前是否处于本地已派发但量谱尚未推进的 1000ms 回滚保护窗内（零堆分配）。</summary>
    public bool IsStepDispatchPending(ICombatFrame frame, in DancerGauge gauge, uint stepActionId)
    {
        if (!gauge.IsDancing || stepActionId == 0)
            return false;

        if (HasPendingStep
            && gauge.CompletedSteps == PendingStepBaseCompleted
            && PendingStepActionId == stepActionId
            && frame.Header.SampledAtMs - PendingStepDispatchedAtMs <= DancerTracker.StepRollbackMs
            && !DancerTracker.IsStepAttemptTerminallyFailed(frame, stepActionId, PendingStepDispatchedAtMs))
        {
            return true;
        }

        return DancerTracker.HasRecentActiveStepInHistory(frame, stepActionId, DancerTracker.StepRollbackMs);
    }

    /// <summary>计算当前生效的已完成舞步数（本地已派发未回包时前瞻 +1）。</summary>
    public byte EffectiveCompletedSteps(ICombatFrame frame, in DancerGauge gauge) =>
        gauge.IsDancing && gauge.NextStepActionId != 0 && IsStepDispatchPending(frame, in gauge, gauge.NextStepActionId)
            ? (byte)(gauge.CompletedSteps + 1)
            : gauge.CompletedSteps;

    /// <summary>计算当前时间轴推进毫秒数。</summary>
    public long TimelineNowMs(ICombatFrame frame)
    {
        if (frame.Encounter.InCombat != true)
            return 0;
        if (frame.Encounter.CombatElapsedMs is { } elapsed)
            return Math.Max(0, elapsed);
        return CombatStartSampledAtMs != long.MinValue
            ? Math.Max(0, frame.Header.SampledAtMs - CombatStartSampledAtMs)
            : 0;
    }
}

/// <summary>舞者跨帧运行态追踪器：由 <see cref="Observe"/> 维护入战采样基准与本地派发舞步进度，向求值阶段提供不可变值快照。</summary>
internal sealed class DancerTracker
{
    internal const long StepRollbackMs = 1_000;

    private bool _inCombat;
    private long _combatStartSampledAtMs = long.MinValue;
    private bool _hasPendingStep;
    private byte _pendingStepBaseCompleted;
    private uint _pendingStepActionId;
    private long _pendingStepDispatchedAtMs;
    private BurstAnchorTracker _burstAnchor;

    /// <summary>重置所有跨帧追踪状态。</summary>
    public void Reset()
    {
        _inCombat = false;
        _combatStartSampledAtMs = long.MinValue;
        _burstAnchor.Reset();
        ClearPendingStep();
    }

    /// <summary>在每帧更新时观测战斗起止、入战采样基准、爆发锚点及本地派发舞步的量谱对账。</summary>
    public void Observe(ICombatFrame frame)
    {
        var inCombat = frame.Encounter.InCombat == true;
        if (inCombat && !_inCombat)
            _combatStartSampledAtMs = frame.Header.SampledAtMs;
        else if (!inCombat)
            _combatStartSampledAtMs = long.MinValue;
        _inCombat = inCombat;

        var inOwnBurst = FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, TechnicalFinishStatus) > 0
            || FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, DevilmentStatus) > 0;
        var inAllyBurst = inCombat
            && RaidBuffQuery.ActiveRemainingMs(frame, frame.CurrentTarget.ObjectId, excludePlayerSource: true) > 0;
        _burstAnchor.Observe(frame, inOwnBurst || inAllyBurst);

        if (!_hasPendingStep)
            return;

        if (frame.JobGauge?.Dancer is not { IsDancing: true } gauge
            || gauge.CompletedSteps > _pendingStepBaseCompleted
            || frame.Header.SampledAtMs - _pendingStepDispatchedAtMs > StepRollbackMs
            || IsStepAttemptTerminallyFailed(frame, _pendingStepActionId, _pendingStepDispatchedAtMs))
        {
            ClearPendingStep();
        }
    }

    /// <summary>在执行模式提交舞步后记录本地派发进度，防止低帧或延迟下重复按同一舞步。</summary>
    public void CommitGcdDecision(ICombatFrame frame, in ResolverResult result)
    {
        if (result.Outcome != ResolverOutcome.Execute || result.Intent.Kind != ActionKind.Gcd)
            return;

        if (!TryGetStepId(result.Intent.ActionKey, out var stepActionId))
        {
            if (IsDanceStartOrFinishKey(result.Intent.ActionKey))
                ClearPendingStep();
            return;
        }

        if (frame.JobGauge?.Dancer is { IsDancing: true } gauge)
        {
            _hasPendingStep = true;
            _pendingStepBaseCompleted = gauge.CompletedSteps;
            _pendingStepActionId = stepActionId;
            _pendingStepDispatchedAtMs = frame.Header.SampledAtMs;
        }
    }

    /// <summary>采集当前帧只读追踪器快照（纯函数，不修改任何内部状态）。</summary>
    public DancerTrackerSnapshot CaptureSnapshot() => new(
        _combatStartSampledAtMs,
        _hasPendingStep,
        _pendingStepBaseCompleted,
        _pendingStepActionId,
        _pendingStepDispatchedAtMs,
        _burstAnchor);

    private void ClearPendingStep()
    {
        _hasPendingStep = false;
        _pendingStepBaseCompleted = 0;
        _pendingStepActionId = 0;
        _pendingStepDispatchedAtMs = 0;
    }

    internal static bool IsStepAttemptTerminallyFailed(ICombatFrame frame, uint stepActionId, long dispatchedAtMs)
    {
        var entries = frame.ExecutionHistory.Entries.Span;
        for (var i = entries.Length - 1; i >= 0; i--)
        {
            ref readonly var entry = ref entries[i];
            if (entry.OccurredAtMs < dispatchedAtMs - 50)
                continue;
            if (entry.ActualId != stepActionId && !KeyMatchesStepId(entry.ActionKey, stepActionId))
                continue;
            if (entry.State is ExecutionHistoryState.Rejected or ExecutionHistoryState.TimedOut or ExecutionHistoryState.Cancelled)
                return true;
            if (entry.State is ExecutionHistoryState.Submitted or ExecutionHistoryState.Confirmed)
                return false;
        }

        return false;
    }

    internal static bool HasRecentActiveStepInHistory(ICombatFrame frame, uint stepActionId, long windowMs)
    {
        var entries = frame.ExecutionHistory.Entries.Span;
        if (entries.IsEmpty)
            return false;

        var sinceMs = frame.Header.SampledAtMs - windowMs;
        Span<AttemptId> seenAttempts = stackalloc AttemptId[12];
        var seenCount = 0;

        for (var i = entries.Length - 1; i >= 0; i--)
        {
            ref readonly var entry = ref entries[i];
            if (entry.OccurredAtMs < sinceMs)
                continue;
            if (entry.AttemptId != default && ContainsAttempt(seenAttempts[..seenCount], entry.AttemptId))
                continue;
            if (entry.AttemptId != default && seenCount < seenAttempts.Length)
                seenAttempts[seenCount++] = entry.AttemptId;

            if (entry.State is not (ExecutionHistoryState.Submitted or ExecutionHistoryState.Confirmed))
                continue;

            if (IsDanceStartOrFinishKey(entry.ActionKey))
                return false;

            if (entry.ActualId == stepActionId || KeyMatchesStepId(entry.ActionKey, stepActionId))
                return true;
        }

        return false;
    }

    private static bool ContainsAttempt(ReadOnlySpan<AttemptId> seen, AttemptId id)
    {
        for (var i = 0; i < seen.Length; i++)
        {
            if (seen[i] == id)
                return true;
        }
        return false;
    }

    private static bool TryGetStepId(ActionCatalogKey key, out uint stepActionId)
    {
        if (key == Emboite.Key) { stepActionId = EmboiteId; return true; }
        if (key == Entrechat.Key) { stepActionId = EntrechatId; return true; }
        if (key == Jete.Key) { stepActionId = JeteId; return true; }
        if (key == Pirouette.Key) { stepActionId = PirouetteId; return true; }
        stepActionId = 0;
        return false;
    }

    private static bool KeyMatchesStepId(ActionCatalogKey key, uint stepActionId) => stepActionId switch
    {
        EmboiteId => key == Emboite.Key,
        EntrechatId => key == Entrechat.Key,
        JeteId => key == Jete.Key,
        PirouetteId => key == Pirouette.Key,
        _ => false
    };

    private static bool IsDanceStartOrFinishKey(ActionCatalogKey key) =>
        key == StandardStep.Key
        || key == TechnicalStep.Key
        || key == StandardFinish.Key
        || key == SingleStandardFinish.Key
        || key == DoubleStandardFinish.Key
        || key == TechnicalFinish.Key
        || key == SingleTechnicalFinish.Key
        || key == DoubleTechnicalFinish.Key
        || key == TripleTechnicalFinish.Key
        || key == QuadrupleTechnicalFinish.Key;
}
