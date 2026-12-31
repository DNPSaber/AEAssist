using AEAssist4.CombatRoutine.Contracts;

using System.Collections.ObjectModel;

namespace AEAssist4.CombatRoutine;

// 激活中的 plan 状态机：步骤推进、attempt 绑定观察、重试/跳过/中止策略与状态变化历史。
// 纯值状态机——不持有调度器引用，所有输入由编排层（CombatScheduler）传入。
internal sealed class ActivePlan
{
    private const int HistoryCapacity = 64;
    // 步骤预算：宿主按动作种类给，作者不声明。药水多出来的半秒是它自己的复唱起转需要的余量。
    private const long ActionStepBudgetMs = 1_000;
    private const long PotionStepBudgetMs = 1_500;
    // 倒计时消失时，最后读数高于 1000ms 判为取消而非归零。
    private const long CountdownCancelledAboveMs = 1_000;
    private readonly PlanDefinition _definition;
    private OpenerAndManualRecoveryPolicy _recovery;
    private readonly List<PlanTransition> _history = [];
    // 历史的只读视图：`AsReadOnly()` 每次调用都会新建包装对象，而 `Snapshot` 每帧都被面板读一次。
    // 包装对象共享同一个 List，历史变化自动可见，所以只建一次。
    private readonly ReadOnlyCollection<PlanTransition> _historyView;
    private AttemptId? _bound;
    private int _stepIndex;
    private int _retryCount;
    private long? _deadlineMs;
    // 倒计时观测：上一帧读到的剩余毫秒（null = 这一刻没有倒计时事实）与"是被取消"的判定。
    // 判据只有一条：消失前最后读到多少——归零前一定接近 0，取消则停在任意值（`CountdownCancelledAboveMs`）。
    private long? _lastCountdownMs;
    private bool _countdownCancelled;
    // 是否已经初始化过。不能拿 _deadlineMs 判：没声明截止时间的 plan 永远留着 null，
    // 那样 Initialize 会每帧重跑一次——步骤预算被反复清零，Activated 也会每帧记一条。
    private bool _initialized;
    // 本步预算的使用情况：_stepElapsedMs 只在"这一步能动"的帧里累加（见 CheckBoundaries），
    // _stepTickMs 是上一帧的时间戳（算帧间隔），_stepBudgetArmed 记预算是否已经起算过。
    private long _stepBudgetMs = ActionStepBudgetMs;
    private long _stepElapsedMs;
    private long _stepTickMs;
    private bool _stepBudgetArmed;
    // 本步最近一次给出的意图的种类与槽位：种类决定预算，槽位决定"能动"要不要等 GCD。
    private ActionKind? _lastIntentKind;
    private ActionLane? _lastIntentLane;
    private long? _countdownBindingMs;
    // 本步是否已经用掉"提交前先关本 GCD 周期"的那次机会：关闸只做一次，否则每帧都关会永远等不到下个周期。
    private bool _heldCycleThisStep;
    // 待调度器取走的关闸请求：Select 置位，宿主 ConsumeCycleHoldRequest 取一次即清。
    private bool _holdRequested;
    private long _transitionSequence;
    private long _progressSequence;
    private PlanPreviousOutcome _previousOutcome;
    private PlanCancellationReason _cancellationReason;
    public ActivePlan(PlanDefinition definition, ActivationId activationId) { _definition = definition; ActivationId = activationId; _historyView = _history.AsReadOnly(); }
    public ActivationId ActivationId { get; }
    public PlanState State { get; private set; } = PlanState.Active;
    public PlanAbortReason AbortReason { get; private set; }
    private PlanStepDeclaration Step => _definition.Steps[_stepIndex];
    public PlanInvocation Invocation => new(_definition.Key, Step.Key, ActivationId, _previousOutcome, _retryCount);
    // 本步最近一次意图的槽位：宿主用它判断"能动"要不要额外等 GCD 进排队窗口（见 CombatScheduler.CanStepAct）。
    public ActionLane? StepLane => _lastIntentLane;
    public PlanActivationSnapshot Snapshot => new(State, ActivationId, _definition.Key, State == PlanState.Active ? Step.Key : string.Empty, _stepIndex, _retryCount, _previousOutcome, _bound, _countdownBindingMs, _deadlineMs, ProjectedStepDeadlineMs, AbortReason, _cancellationReason, _historyView);
    // 逐帧日志要的标量读数：不走 Snapshot 只是为了少一次结构体拷贝，历史视图本身已经缓存。
    /// <summary>plan 声明键。</summary>
    public string PlanKey => _definition.Key;
    public bool AllowResolverFallback => _definition.AllowResolverFallback;
    /// <summary>当前步骤键；plan 已结束时为空串（那时步骤下标已经越界，不能读 Step）。</summary>
    public string StepKey => State == PlanState.Active ? Step.Key : string.Empty;
    /// <summary>当前步骤下标。</summary>
    public int StepIndex => _stepIndex;
    /// <summary>当前步骤的重试次数。</summary>
    public int RetryCount => _retryCount;
    /// <summary>取消原因（非取消结束为默认值）。</summary>
    public PlanCancellationReason CancellationReason => _cancellationReason;
    /// <summary>历史条目序号：每加一条历史就 +1，全程单调。`Wait` 也 +1，所以它不能当"有没有进展"用。</summary>
    public long TransitionSequence => _transitionSequence;
    /// <summary>进展序号：仅在真实进展状态变化上递增（排除常态的 Waited 与 ExecuteSelected），供诊断观测。</summary>
    public long ProgressSequence => _progressSequence;
    /// <summary>推动 <see cref="ProgressSequence"/> 递增的状态变化种类，仅用于日志。</summary>
    public PlanTransitionKind LastProgressKind { get; private set; }
    /// <summary>最近一次状态变化的帧时间戳（直接读取字段，避免经 Snapshot.History 分配），供重触发节流使用。</summary>
    public long LastTransitionMs { get; private set; }
    // 预算还没起算就不报（null）；起算后按"剩余预算 + 上一帧时刻"推算，让诊断看到的是当前节奏下的用尽时刻。
    private long? ProjectedStepDeadlineMs => State != PlanState.Active || !_stepBudgetArmed ? null : _stepTickMs + (_stepBudgetMs - _stepElapsedMs);
    public void Initialize(CombatFrame frame, long nowMs)
    {
        if (_initialized || State != PlanState.Active) return;
        _initialized = true;
        _deadlineMs = _definition.DeadlineMs is { } duration ? nowMs + duration : null;
        ResetStepBudget(nowMs);
        if (_definition.ActivationPolicy == PlanActivationPolicy.Countdown || Step.CountdownOffsetMs is not null)
        {
            _countdownBindingMs = Step.CountdownOffsetMs is not null ? frame.Encounter.CountdownRemainingMs : null;
            if (frame.Encounter.CountdownRemainingMs is { } initialCountdown)
                _lastCountdownMs = initialCountdown;
        }
        Add(PlanTransitionKind.Activated, nowMs);
    }
    // 仅在 RunLifecycle 期间核对整条 plan 的全局截止时间；步骤预算消耗延后到确认未被上层决策抢占后计算。
    public void CheckDeadline(long nowMs)
    {
        if (State != PlanState.Active) return;
        if (_deadlineMs is { } deadline && nowMs >= deadline)
            Abort(PlanAbortReason.DeadlineExpired, nowMs);
    }

    // 仅在物理可执行、IsEligible 为真且未被上层非 Plan 决策抢占时消耗步骤预算，避免把倒计时、GCD 等待或上层插队计入步骤超时。
    public void CheckStepTimeout(in CombatFrame frame, long nowMs, bool canAct, bool preempted)
    {
        if (State != PlanState.Active) return;
        if (preempted || _recovery.Settling(nowMs))
        {
            _stepTickMs = nowMs;
            return;
        }
        canAct = canAct && IsEligible(frame);
        var delta = nowMs - _stepTickMs;
        _stepTickMs = nowMs;
        if (!canAct || delta <= 0)
            return;
        _stepBudgetArmed = true;
        _stepElapsedMs += delta;
        if (_stepElapsedMs >= _stepBudgetMs)
            Fail(PlanAbortReason.StepTimedOut, nowMs, _lastIntentKind);
    }

    // 兼容合并入口：先判全局截止时间，再判本步超时预算。
    public void CheckBoundaries(CombatFrame frame, long nowMs, bool canAct)
    {
        CheckDeadline(nowMs);
        CheckStepTimeout(in frame, nowMs, canAct, preempted: false);
    }
    public bool IsAutomaticOpener => _definition.Kind == PlanKind.Opener
        && _definition.ActivationPolicy is PlanActivationPolicy.CombatStart or PlanActivationPolicy.Countdown;

    public bool HasExpectedAction => _recovery.HasExpectedAction;

    public void ReleaseQueuedOpenerGcd(long nowMs)
    {
        if (IsAutomaticOpener && _bound.HasValue && _lastIntentLane == ActionLane.Gcd)
            Interrupt(nowMs);
    }

    public void ManualSubmitted(AttemptId attempt, ActionLane lane)
    {
        if (IsAutomaticOpener && State == PlanState.Active)
            _recovery.Submitted(attempt, lane);
    }

    public void ManualSettled(in ActionAttempt attempt, ActionAttemptState state, long nowMs)
    {
        if (IsAutomaticOpener && State == PlanState.Active)
            _recovery.Observe(in attempt, state, nowMs);
    }

    public bool RecoverManualStep(in CombatFrame frame, in PlanStepResult result, ActionCatalog catalog) =>
        IsAutomaticOpener && _recovery.Recover(this, in frame, in result, catalog);

    public void HandBackToRotation(long nowMs)
    {
        if (State != PlanState.Active || _bound is not null)
            return;
        Interrupt(nowMs);
        State = PlanState.Completed;
        Add(PlanTransitionKind.Completed, nowMs);
    }

    public bool IsEligible(CombatFrame frame)
    {
        if (State != PlanState.Active || _bound != null) return false;
        if (Step.CountdownOffsetMs is { } offset)
        {
            // 倒计时事实消失有两种原因：**打完了**（归零）与**被取消**。只有前者算"到点"；
            // 取消必须等 `PlanCoordinator` 把这个 plan 取消掉（见 `ObserveCountdown`）。
            // 这里只读状态、不改状态：`IsEligible` 会被日志判定与编排层各调一次，副作用会重复。
            if (_countdownCancelled) return false;
            // 消失且没被判成取消 = 归零，满足 `<= offset`。
            var countdown = _lastCountdownMs ?? 0;
            if (countdown > offset) return false;
        }
        return true;
    }

    // 倒计时观测：区分自然归零与中途取消，防止取消后将 null 当作 0 而误触发 opener。
    public void ObserveCountdown(in CombatFrame frame)
    {
        if (State != PlanState.Active
            || (_definition.ActivationPolicy != PlanActivationPolicy.Countdown && Step.CountdownOffsetMs is null))
            return;
        // A live pull supersedes only unsubmitted countdown steps. Keep an ongoing burst intact.
        if (IsAutomaticOpener && _bound is null && Step.CountdownOffsetMs.HasValue && OpenerAndManualRecoveryPolicy.PullAlreadyStarted(in frame))
        {
            HandBackToRotation(frame.Header.SampledAtMs);
            return;
        }
        if (frame.Encounter.CountdownRemainingMs is >= 0 and var remaining)
        {
            _lastCountdownMs = remaining;
            if (Step.CountdownOffsetMs is not null && _countdownBindingMs is null)
                _countdownBindingMs = remaining;
            return;
        }
        if (frame.Encounter.InCombat == true || (IsAutomaticOpener && OpenerAndManualRecoveryPolicy.PullAlreadyStarted(in frame)))
        {
            _lastCountdownMs = 0;
            return;
        }
        if (_lastCountdownMs is { } last && last > CountdownCancelledAboveMs)
            _countdownCancelled = true;
        else if (_lastCountdownMs.HasValue)
            _lastCountdownMs = 0;
    }

    /// <summary>倒计时在这条 plan 的等待期间被取消（由 <see cref="ObserveCountdown"/> 观测到）。</summary>
    public bool CountdownCancelled => _countdownCancelled;
    public ActionIntent? Wait(long nowMs) { _previousOutcome = PlanPreviousOutcome.Waited; Add(PlanTransitionKind.Waited, nowMs); return null; }
    // 步骤给出意图后，若它要求"提交前先关掉本 GCD 周期"，本步就交回 null 让宿主去关闸，等下个周期再谈。
    // 只做一次：关闸生效期间调度器本来也不会提交任何东西，重复关就没意义了。
    public ActionIntent? Select(ActionIntent intent, long nowMs)
    {
        Add(PlanTransitionKind.ExecuteSelected, nowMs);
        // 意图的种类和槽位在这里第一次暴露出来：种类决定本步预算（药水 1.5 秒、动作 1 秒），
        // 槽位告诉宿主"能动"要不要等 GCD。
        _lastIntentKind = intent.Kind;
        _lastIntentLane = intent.Lane;
        _stepBudgetMs = intent.Kind is ActionKind.Item or ActionKind.Potion ? PotionStepBudgetMs : ActionStepBudgetMs;
        if (!intent.HoldGcdCycle || _heldCycleThisStep)
            return intent;
        _heldCycleThisStep = true;
        _holdRequested = true;
        _previousOutcome = PlanPreviousOutcome.Waited;
        Add(PlanTransitionKind.Waited, nowMs);
        return null;
    }
    // 取走关闸请求：取一次就清，保证只关当前这一个 GCD 周期。
    public bool ConsumeCycleHoldRequest() { if (!_holdRequested) return false; _holdRequested = false; return true; }
    public void Bind(AttemptId id, long nowMs) { _bound = id; Add(PlanTransitionKind.AttemptBound, nowMs, id); }
    public void Observe(IReadOnlyList<ActionAttempt> attempts, long nowMs)
    {
        if (_bound is not { } id)
            return;

        for (var index = 0; index < attempts.Count; index++)
        {
            var attempt = attempts[index];
            if (attempt.Id != id)
                continue;

            if (attempt.State == ActionAttemptState.Confirmed)
            {
                _bound = null;
                _previousOutcome = PlanPreviousOutcome.Confirmed;
                Add(PlanTransitionKind.Confirmed, nowMs, id);
                AdvanceStep(nowMs);
            }
            else if (attempt.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut or ActionAttemptState.Cancelled)
            { _bound = null; Fail(attempt.State switch { ActionAttemptState.Rejected => PlanAbortReason.AttemptRejected, ActionAttemptState.TimedOut => PlanAbortReason.AttemptTimedOut, _ => PlanAbortReason.AttemptCancelled }, nowMs, attempt.ActionKind); }

            return;
        }
    }
    public void Fail(PlanAbortReason reason, long nowMs, ActionKind? kind)
    {
        if (State != PlanState.Active) return;
        // 道具/药水失败统一跳过，不受 FailurePolicy/MaxRetries 控制。
        if (kind is ActionKind.Item or ActionKind.Potion) { Skip(nowMs); return; }
        if (Step.FailurePolicy == PlanFailurePolicy.Retry && _retryCount < Step.MaxRetries) { _retryCount++; _previousOutcome = PlanPreviousOutcome.Retrying; ResetStepBudget(nowMs); Add(PlanTransitionKind.Retry, nowMs); return; }
        if (Step.FailurePolicy == PlanFailurePolicy.Skip) { Skip(nowMs); return; }
        Abort(reason, nowMs);
    }
    public void Skip(long nowMs) { _previousOutcome = PlanPreviousOutcome.Skipped; Add(PlanTransitionKind.Skipped, nowMs); AdvanceStep(nowMs); }
    public void CompleteStep(long nowMs) => AdvanceStep(nowMs);
    private void AdvanceStep(long nowMs) { _recovery.StepChanged(); if (++_stepIndex >= _definition.Steps.Count) { State = PlanState.Completed; Add(PlanTransitionKind.Completed, nowMs); return; } _retryCount = 0; _bound = null; ResetStepBudget(nowMs); _countdownBindingMs = Step.CountdownOffsetMs is not null ? _lastCountdownMs : null; _heldCycleThisStep = false; }
    // 重开一次步骤预算：刚换步/重试时还没给出意图，所以先按动作预算算，给出意图后再按种类修正。
    private void ResetStepBudget(long nowMs) { _stepBudgetMs = ActionStepBudgetMs; _stepElapsedMs = 0; _stepBudgetArmed = false; _stepTickMs = nowMs; _lastIntentKind = null; _lastIntentLane = null; }
    public void Abort(PlanAbortReason reason, long nowMs) { if (State != PlanState.Active) return; AbortReason = reason; State = PlanState.Aborted; Add(PlanTransitionKind.Aborted, nowMs); }
    public void Cancel(PlanCancellationReason reason, long nowMs) { if (State != PlanState.Active) return; _cancellationReason = reason; _bound = null; State = PlanState.Cancelled; Add(PlanTransitionKind.Cancelled, nowMs); }
    // 打断本步：清除 _bound 释放步骤，重置预算并保留 _lastIntentKind/_lastIntentLane 以维持 GCD 窗口豁免。
    public void Interrupt(long nowMs)
    {
        if (State != PlanState.Active) return;
        _bound = null;
        _previousOutcome = PlanPreviousOutcome.Interrupted;
        var intentKind = _lastIntentKind;
        var intentLane = _lastIntentLane;
        ResetStepBudget(nowMs);
        // 预算按当前帧重算，但本步"最近给出的意图"那对读数要装回去（见上方注释）。
        _lastIntentKind = intentKind;
        _lastIntentLane = intentLane;
        _heldCycleThisStep = false;
        Add(PlanTransitionKind.Interrupted, nowMs);
    }
    // 恢复：plan 截止要整体后移，步骤预算的帧间隔从恢复这一刻重新起算（暂停期间不能算进预算）。
    public void Resume(long nowMs, long delta) { if (_deadlineMs != null) _deadlineMs += delta; _stepTickMs = nowMs; }
    // 状态变化入历史。`LastTransitionMs` 每条都更新（宿主的重触发节流要的是"最后一次变化"），
    // 但 `ProgressSequence` 只认**真有进展**的那些——`Waited` 与 `ExecuteSelected` 是一帧一次的常态，
    // 见 `ProgressSequence` 的注释。`_history` 与 `TransitionSequence` 不受影响：那是历史条目的编号。
    private void Add(PlanTransitionKind kind, long nowMs, AttemptId? attemptId = null)
    {
        if (_history.Count == HistoryCapacity)
            _history.RemoveAt(0);
        _history.Add(new(++_transitionSequence, nowMs, ActivationId, _definition.Key, State == PlanState.Active ? Step.Key : string.Empty, kind, _retryCount, attemptId, AbortReason, _cancellationReason));
        if (kind is not PlanTransitionKind.Waited and not PlanTransitionKind.ExecuteSelected)
        {
            _progressSequence++;
            LastProgressKind = kind;
        }
        LastTransitionMs = nowMs;
    }
}
