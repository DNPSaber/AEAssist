using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Dancer.DancerActions;
using static AEAssist4.Jobs.Dancer.DancerJobFacts;

namespace AEAssist.ACR.DancerAI;

/// <summary>舞者跨帧追踪器的只读值快照，供纯求值阶段零可变写入地读取。</summary>
internal readonly record struct DancerTrackerSnapshot(
    long CombatStartSampledAtMs,
    long? LastWeaponskillGcdMs,
    bool HasPendingStep,
    byte PendingStepBaseCompleted,
    uint PendingStepActionId,
    long PendingStepDispatchedAtMs,
    long LastStepGaugeChangedAtMs,
    ActionReadinessReservation? TechnicalStepWait,
    ActionReadinessReservation? SharedDanceWait,
    ActionReadinessReservation? FlourishWait,
    SelfBurstCadenceSnapshot BurstCadence)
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

        // 量谱推进之前的历史舞步已被当前 CompletedSteps 消化，不能当成下一步的在途记录；
        // 只保留量谱最近一次变化之后新派发的舞步，兼容未经过 CommitGcdDecision 的起手 plan 路径。
        return DancerTracker.HasRecentActiveStepInHistory(
            frame, stepActionId, DancerTracker.StepRollbackMs, LastStepGaugeChangedAtMs);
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

/// <summary>根据同一公共冷却周期内的正冷却采样，短暂保护归零过渡。</summary>
internal readonly record struct ActionReadinessReservation(uint ActionId, long Cycle, long WaitLimitMs)
{
    public bool CanHoldAtZero(ICombatFrame frame) =>
        Cycle == frame.ExecutionWindow.GcdCycle
        && frame.Header.SampledAtMs < WaitLimitMs;

    public bool Matches(ICombatFrame frame, uint actionId) =>
        ActionId == actionId && Cycle == frame.ExecutionWindow.GcdCycle;
}

/// <summary>舞者跨帧运行态追踪器：由 <see cref="Observe"/> 维护入战采样基准与本地派发舞步进度，向求值阶段提供不可变值快照。</summary>
internal sealed class DancerTracker
{
    private const long ReadyGraceMs = 100;
    private ActionReadinessReservation? _technicalStepWait;
    private ActionReadinessReservation? _sharedDanceWait;
    private ActionReadinessReservation? _flourishWait;

    internal const long StepRollbackMs = 1_000;

    private bool _inCombat;
    private long _combatStartSampledAtMs = long.MinValue;
    private long? _lastWeaponskillGcdMs;
    private (ulong Session, uint Territory, ulong Player, byte? Level, bool? Synced, byte? SyncedLevel) _gcdSource;
    private bool _hasPendingStep;
    private byte _pendingStepBaseCompleted;
    private uint _pendingStepActionId;
    private long _pendingStepDispatchedAtMs;
    private (bool IsDancing, byte CompletedSteps, uint NextStepActionId) _lastStepGauge;
    private bool _wasDancing;
    private bool _hasObservedStepGauge;
    private long _lastStepGaugeChangedAtMs = long.MinValue;
    private SelfBurstCadenceTracker _burstCadence;

    /// <summary>重置所有跨帧追踪状态。</summary>
    public void Reset()
    {
        _inCombat = false;
        _combatStartSampledAtMs = long.MinValue;
        _lastWeaponskillGcdMs = null;
        _burstCadence.Reset();
        ClearPendingStep();
        _lastStepGauge = default;
        _wasDancing = false;
        _hasObservedStepGauge = false;
        _lastStepGaugeChangedAtMs = long.MinValue;
        _technicalStepWait = null;
        _sharedDanceWait = null;
        _flourishWait = null;
    }

    // 起舞、舞步和收尾也会改写瀑泻所在的公共复唱组，只采信常规战技时长。
    internal static long? SampleWeaponskillGcd(ICombatFrame frame) =>
        frame.ExecutionWindow.GcdDurationMs is > FinishGcdMs and <= BaseGcdMs and { } duration ? duration : null;

    /// <summary>在每帧更新时观测战斗起止、爆发锚点、常规战技时长及本地派发舞步的量谱对账。</summary>
    public void Observe(ICombatFrame frame)
    {
        var inCombat = frame.Encounter.InCombat == true;
        if (inCombat && !_inCombat)
            _combatStartSampledAtMs = frame.Header.SampledAtMs;
        else if (!inCombat)
            _combatStartSampledAtMs = long.MinValue;
        _inCombat = inCombat;
        var source = (frame.Header.RuntimeSessionId, frame.Header.TerritoryId, frame.Player.ObjectId,
            frame.Player.Level, frame.Encounter.IsLevelSynced, frame.Encounter.SyncedLevel);
        if (!inCombat || _gcdSource != source)
            _lastWeaponskillGcdMs = null;
        if (inCombat && SampleWeaponskillGcd(frame) is { } duration)
        {
            _gcdSource = source;
            _lastWeaponskillGcdMs = duration;
        }

        _technicalStepWait = KeepCurrentWait(_technicalStepWait, frame, inCombat);
        _sharedDanceWait = KeepCurrentWait(_sharedDanceWait, frame, inCombat);
        _flourishWait = KeepCurrentWait(_flourishWait, frame, inCombat);

        if (frame.JobGauge?.Dancer is { } currentStepGauge)
        {
            var stepGauge = (currentStepGauge.IsDancing, currentStepGauge.CompletedSteps, currentStepGauge.NextStepActionId);
            if (currentStepGauge.IsDancing && _hasObservedStepGauge
                && (!_wasDancing || stepGauge != _lastStepGauge))
                _lastStepGaugeChangedAtMs = frame.Header.SampledAtMs;

            _wasDancing = currentStepGauge.IsDancing;
            _lastStepGauge = stepGauge;
            _hasObservedStepGauge = true;
        }

        var inOwnBurst = inCombat
            && (FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, TechnicalFinishStatus) > 0
                || FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, DevilmentStatus) > 0);
        _burstCadence.ObserveOwnBurst(frame, inOwnBurst);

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

    /// <summary>只在执行求值确实让位时记录正冷却快照。归零样本不会续期。</summary>
    public void CommitTechnicalStepWait(ICombatFrame frame, long? cooldownMs, long reserveWindowMs = 0) =>
        _technicalStepWait = CommitWait(_technicalStepWait, frame, TechnicalStepId, cooldownMs, reserveWindowMs);

    public void CommitSharedDanceWait(ICombatFrame frame, uint actionId = 0, long? cooldownMs = null, long reserveWindowMs = 0) =>
        _sharedDanceWait = CommitWait(_sharedDanceWait, frame, actionId, cooldownMs, reserveWindowMs);

    public void CommitFlourishWait(ICombatFrame frame, long? cooldownMs = null, long reserveWindowMs = 0) =>
        _flourishWait = CommitWait(_flourishWait, frame, FlourishId, cooldownMs, reserveWindowMs);

    private static ActionReadinessReservation? KeepCurrentWait(ActionReadinessReservation? existing,
        ICombatFrame frame, bool inCombat) =>
        inCombat && existing is { } wait && wait.CanHoldAtZero(frame) ? existing : null;

    private static ActionReadinessReservation? CommitWait(ActionReadinessReservation? existing,
        ICombatFrame frame, uint actionId, long? cooldownMs, long reserveWindowMs)
    {
        var now = frame.Header.SampledAtMs;
        if (cooldownMs is > 0)
        {
            var cycle = frame.ExecutionWindow.GcdCycle;
            var cooldownEndsAt = now + cooldownMs.Value;
            var waitLimit = Math.Min(cooldownEndsAt + ReadyGraceMs, now + reserveWindowMs);
            if (existing is { } current && current.Matches(frame, actionId))
                waitLimit = Math.Min(waitLimit, current.WaitLimitMs);
            return new(actionId, cycle, waitLimit);
        }
        if (cooldownMs == 0 && existing is { } previous && previous.Matches(frame, actionId)
            && previous.CanHoldAtZero(frame))
        {
            return previous with
            {
                WaitLimitMs = Math.Min(previous.WaitLimitMs, now + ReadyGraceMs)
            };
        }
        return null;
    }

    /// <summary>采集当前帧只读追踪器快照（纯函数，不修改任何内部状态）。</summary>
    public DancerTrackerSnapshot CaptureSnapshot() => new(
        _combatStartSampledAtMs,
        _lastWeaponskillGcdMs,
        _hasPendingStep,
        _pendingStepBaseCompleted,
        _pendingStepActionId,
        _pendingStepDispatchedAtMs,
        _lastStepGaugeChangedAtMs,
        _technicalStepWait,
        _sharedDanceWait,
        _flourishWait,
        _burstCadence.Snapshot);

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

    internal static bool HasRecentActiveStepInHistory(
        ICombatFrame frame, uint stepActionId, long windowMs, long gaugeChangedAtMs)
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
            // 确认历史与量谱可能在同一帧采样（同一毫秒）落地；等于水位说明该舞步已反映在量谱里。
            if (entry.OccurredAtMs < sinceMs || entry.OccurredAtMs <= gaugeChangedAtMs)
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
