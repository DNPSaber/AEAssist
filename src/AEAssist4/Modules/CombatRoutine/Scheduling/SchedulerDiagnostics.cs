using System.Collections;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Log;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;

namespace AEAssist4.CombatRoutine;

// 调度器诊断模块：管理诊断环形缓冲、日志限流门控与各观测发射点；主类状态均由显式参数传入。
internal sealed class SchedulerDiagnostics(bool enabled)
{
    private const int DiagnosticCapacity = 128;
    // Debug 日志镜像节拍：每诊断键 250ms 最多一条；环形缓冲本身不限流。
    private const int DiagnosticMirrorPeriodMs = 250;

    // 结构化诊断槽位：仅在读取 Diagnostics 或触发 Debug 镜像时延迟格式化，消除热路径字符串分配。
    private DiagnosticSlot[]? _slots;
    private int _head;
    private int _count;
    private DiagnosticListView? _view;
    // 由 NoteFrame 每帧更新，供 Record 的 Debug 镜像门控使用，避免跨调用链传递时间戳形参。
    private long _nowMs;
    // `ACR diag:` Debug 镜像的按 (诊断键) 限流。环形缓冲**不**受限——面板要的是最近 128 条事实，
    // 而那 128 条正是会被 `ACR plan:` 的刷屏冲掉的那一份。
    private LogKeyPeriodicGate _diagMirrorGate;
    private LogChangeGate _castBlockGate;

    // 「最近一次裁决」寄存器：所有写入必须先于日志限流门控，避免被折叠隐藏。见 DebugVerdicts。
    private readonly DebugVerdictRegisters _verdicts = new(enabled);
    // 门控不进 readonly：EmitFault 要把它们按 ref 传给共用的发射器。
    private LogChangeGate _failGate;
    private LogPeriodicGate _noDecisionGate;
    private LogKeyChangeGate _requestRejectGate;
    private LogOnceSet _openerMissGate;
    private LogOnceSet _resolverFaultGate;
    private LogPeriodicGate _resolverFaultRepeat;
    private LogOnceSet _lifecycleFaultGate;
    private LogPeriodicGate _lifecycleFaultRepeat;
    private LogOnceSet _planCallbackFaultGate;
    private LogPeriodicGate _planCallbackFaultRepeat;
    private LogOnceSet _executionEventFaultGate;
    private LogPeriodicGate _executionEventFaultRepeat;
    private LogPeriodicGate _planWindowBlockGate;
    private LogPeriodicGate _planWaitGate;
    // 无决策区间：从上次真的提交了动作算起。"这个状态持续了多久"比"现在是什么状态"有用得多。
    private long? _noDecisionSinceMs;
    // 本帧 resolver 链走过几条规则、其中几条给出了决策。用来区分"规则跑了但都说 no"
    // 和"规则根本没跑"——这两者在只有窗口读数时长得一模一样。
    private int _rulesEvaluated;
    private int _rulesDecided;
    // plan 变更探测缓存：仅跟踪标量与 ProgressSequence（不含 TransitionSequence 中的常态 Waited/ExecuteSelected），避免读取 Snapshot 分配。
    private PlanState _observedPlanState = PlanState.Idle;
    private PlanAbortReason _observedPlanAbort = PlanAbortReason.None;
    private PlanCancellationReason _observedPlanCancel = PlanCancellationReason.None;
    private long _observedPlanActivation;
    private long _observedPlanProgress;
    // 当仅由宿主断条防抖窗驱动 HoldCasts（而非机制走位）时置位，防止把 CastSettleHold 误归类为机制移动。
    private bool _castSettleHoldOnly;

    public bool Enabled => enabled;

    public IReadOnlyList<string> Diagnostics => _view ??= new DiagnosticListView(this);

    // 全部「最近一次裁决」寄存器的一次性快照。**按需构造**，不是每帧——调试取数只在有人问的时候读它。
    public DebugVerdictSnapshot Verdicts => _verdicts.Capture();
    public FaultVerdict? LastFault => _verdicts.LastFault;
    public SubmitFailureVerdict? LastSubmitFailure => _verdicts.LastSubmitFailure;

    // 每帧一次（由调度器在刷新 `LastFrame` 那一行旁边调）：序号与时刻，用来分辨"状态如此"与"帧循环根本没跑"。
    // `_nowMs` 是同一个帧时间戳，供 `Record` 的 Debug 镜像门控用（见字段声明处）。
    public void NoteFrame(long sampledAtMs)
    {
        _nowMs = sampledAtMs;
        _verdicts.NoteFrame(sampledAtMs);
    }

    // 提交成功。
    public void NoteSubmitOk(in ActionIntent intent, uint actualId, in ExecutionHostState state, long atMs)
        => _verdicts.NoteSubmitOk(intent, actualId, state, atMs);

    public void SetCastSettleHoldOnly(bool active) => _castSettleHoldOnly = active;

    public void NoteCastBlock(ActionCatalogKey key, uint? actualId, long castTimeMs, long? maxCastTimeMs, bool movement, long atMs, bool forceCancelCast = false)
    {
        if (enabled)
            _verdicts.NoteCastBlock(key, actualId, castTimeMs, maxCastTimeMs, movement, atMs, forceCancelCast, _castSettleHoldOnly && !forceCancelCast);

        if (CombatLog.IsActive)
        {
            var blockKey = HashCode.Combine(key.Value, movement, forceCancelCast);
            if (_castBlockGate.ShouldLog(blockKey, atMs, 2_000, out var suppressed))
            {
                CombatLog.Debug(
                    CombatLogCategory.Sched,
                    "sched.cast.block",
                    nameof(SchedulerDiagnostics),
                    null,
                    CombatLog.Field("action", key.Value),
                    actualId.HasValue ? CombatLog.Field("actionId", actualId.Value) : CombatLog.FieldNull("actionId"),
                    CombatLog.Field("castTimeMs", castTimeMs),
                    maxCastTimeMs.HasValue ? CombatLog.Field("maxCastTimeMs", maxCastTimeMs.Value) : CombatLog.FieldNull("maxCastTimeMs"),
                    CombatLog.Field("movement", movement),
                    CombatLog.Field("forceCancelCast", forceCancelCast),
                    CombatLog.Field("suppressed", suppressed));
            }
        }
    }

    public void NoteCastCancel(CastCancelReason reason, uint actionId, ulong targetObjectId, long atMs)
    {
        if (!enabled)
            return;
        _verdicts.NoteCastCancel(reason, actionId, targetObjectId, atMs);
        RecordEntry(new DiagnosticEntry(DiagnosticKind.CastCancelled, (int)reason, actionId, (long)targetObjectId, string.Empty, string.Empty));
        CoreLogger.Info($"ACR cast cancelled: reason={reason} action={actionId} target={targetObjectId}");
        if (CombatLog.IsActive)
        {
            CombatLog.Info(
                CombatLogCategory.Sched,
                "sched.cast.cancel",
                nameof(SchedulerDiagnostics),
                null,
                CombatLog.Field("reason", CastCancelReasonName(reason)),
                CombatLog.Field("actionId", actionId),
                CombatLog.Field("targetId", targetObjectId));
        }
    }

    public void NoteMitigation(ActionCatalogKey key, uint actualId, IncomingMitigation incoming, bool isPreparation, long atMs)
        => _verdicts.NoteMitigation(key, actualId, incoming, isPreparation, atMs);

    // plan 卡住的两种形态（寄存器版；日志那两条各有 3 秒门控，写在门控之内会让读数最长陈旧 3 秒）。
    public void NotePlanWait(string planKey, string stepKey, long atMs) => _verdicts.NotePlanWait(planKey, stepKey, atMs);

    public void NotePlanWindowBlock(string planKey, string stepKey, string actionKey, long atMs)
        => _verdicts.NotePlanWindowBlock(planKey, stepKey, actionKey, atMs);

    // 每帧起点复位本帧的规则计数。
    public void NoteFrameStart()
    {
        _rulesEvaluated = 0;
        _rulesDecided = 0;
    }

    public void NoteRuleEvaluated()
    {
        if (enabled) _rulesEvaluated++;
    }

    public void NoteRuleDecided()
    {
        if (enabled) _rulesDecided++;
    }

    // 有人做出了决策：no-decision 的"已经持续多久"从这里重新起算。
    public void NoteCommitSuccess() => _noDecisionSinceMs = null;

    // 整包没有声明对应 policy 的 opener 时要不要报一条（同一个 policy 只报一次）。
    public bool ShouldLogOpenerMiss(int policy) => enabled && _openerMissGate.ShouldLog(policy);

    // plan 卡住的两条诊断（各 3 秒最多一条）：区分被提交门挡住与步骤等待。
    public bool ShouldLogPlanWindowBlock(long nowMs) => enabled && _planWindowBlockGate.ShouldLog(nowMs, 3_000);
    public bool ShouldLogPlanWait(long nowMs) => enabled && _planWaitGate.ShouldLog(nowMs, 3_000);

    // 优先级请求被拒的日志。包在这里的入口很多（热键、时间轴、命名命令、resolver），返回点有七八处，
    // 所以包一层比逐处插桩可靠。热键/时间轴级联过来的 forced 请求被静默丢掉，
    // 正是"我按了但没出技能"的常见原因；这条日志就是为了让它在日志里可见。
    public void LogRequestRejected(string sourceKey, string actionKey, PriorityRequestSubmitOutcome outcome, PriorityRequestReason reason, long nowMs)
    {
        if (!enabled || outcome == PriorityRequestSubmitOutcome.Accepted)
            return;
        // 寄存器在门控之前：`_requestRejectGate` 按 (来源) 2 秒压一次，被压掉的那些同样是"发生过"。
        _verdicts.NoteRequestRejected(sourceKey, actionKey, outcome, reason, nowMs);
        if (!_requestRejectGate.ShouldLog(sourceKey, nowMs, 2_000, out var suppressed))
            return;
        CoreLogger.Info($"ACR request rejected: source={sourceKey} action={actionKey} outcome={outcome} reason={reason} suppressed={suppressed}");
        if (CombatLog.IsActive)
        {
            CombatLog.Info(
                CombatLogCategory.Req,
                "req.reject",
                nameof(SchedulerDiagnostics),
                null,
                CombatLog.Field("source", sourceKey),
                CombatLog.Field("action", actionKey),
                CombatLog.Field("outcome", RequestOutcomeName(outcome)),
                CombatLog.Field("reason", RequestReasonName(reason)),
                CombatLog.Field("suppressed", suppressed));
        }
    }

    public void Record(string value)
        => RecordEntry(new DiagnosticEntry(DiagnosticKind.RawText, 0, 0, 0, value, string.Empty));

    public void RecordResolver(string key, ResolverOutcome outcome)
        => RecordEntry(new DiagnosticEntry(DiagnosticKind.Resolver, (int)outcome, 0, 0, key, string.Empty));

    public void RecordResolverError(string key, string exceptionType)
        => RecordEntry(new DiagnosticEntry(DiagnosticKind.ResolverError, 0, 0, 0, key, exceptionType));

    // v3 纯前瞻边沿诊断：每次有效决策至多一条调用结果；旧 v1/v2/无 WithOutlook 不写。
    public void RecordOutlook(string detail)
        => RecordEntry(new DiagnosticEntry(DiagnosticKind.Outlook, 0, 0, 0, detail, string.Empty));

    // 以下三个结构化 Outlook 记录点在热路径上（预告发布/撤销、缺预告原因），不提前拼接字符串：
    // 文本仍由 Format() 按原格式延迟生成，避免每帧堆分配。
    public void RecordOutlookPreview(in OutlookCastPreview preview)
        => RecordEntry(new DiagnosticEntry(
            DiagnosticKind.Outlook,
            1,
            preview.CastTimeMs,
            preview.StartOffsetMs,
            preview.ActionKey.Value,
            string.Empty,
            preview.HorizonMs,
            (long)preview.TargetObjectId));

    public void RecordOutlookRevoked(string reason)
        => RecordEntry(new DiagnosticEntry(DiagnosticKind.Outlook, 2, 0, 0, reason, string.Empty));

    public void RecordOutlookNoPreview(string reason)
        => RecordEntry(new DiagnosticEntry(DiagnosticKind.Outlook, 3, 0, 0, reason, string.Empty));

    // v3 候选路径边沿诊断：获选、环境预检跳过、整批拒绝、受理通知与只读接敌需求。
    public void RecordCandidateSelected(string key, int localId)
        => RecordCandidate(0, key, localId, "Selected");

    public void RecordCandidateSkipped(string key, int localId, CandidateSkipReason reason)
        => RecordCandidate(1, key, localId, CandidateSkipReasonName(reason));

    public void RecordCandidateBatchRejected(string key, string reason)
        => RecordCandidate(2, key, 0, reason);

    // 整批拒绝的热路径枚举重载：用静态名表，不在调用点 ToString() 分配。
    public void RecordCandidateBatchRejected(string key, CandidateWriteError error)
        => RecordCandidate(2, key, 0, CandidateWriteErrorName(error));

    public void RecordCandidateAccepted(string key, int localId, AttemptId attemptId)
        => RecordEntry(new DiagnosticEntry(DiagnosticKind.Candidate, 3, localId, attemptId.Epoch, key, string.Empty, attemptId.Sequence));

    public void RecordCandidateAcceptNotificationFailed(string key, int localId, string detail)
        => RecordCandidate(4, key, localId, detail);

    public void RecordCandidateEngageNeed(CandidateEngageNeedKind kind, ulong targetObjectId)
        => RecordEntry(new DiagnosticEntry(DiagnosticKind.Candidate, 5, (long)kind, (long)targetObjectId, string.Empty, string.Empty));

    public void RecordCandidateEngageNeedFailed(string detail)
        => RecordCandidate(6, string.Empty, 0, detail);

    private void RecordCandidate(int code, string key, int localId, string detail)
        => RecordEntry(new DiagnosticEntry(DiagnosticKind.Candidate, code, localId, 0, key, detail));

    public void RecordPlanRequest(string planKey, PlanRequestResult result)
        => RecordEntry(new DiagnosticEntry(DiagnosticKind.PlanRequest, (int)result, 0, 0, planKey, string.Empty));

    public void RecordPlanThrottled(string planKey)
        => RecordEntry(new DiagnosticEntry(DiagnosticKind.PlanThrottled, 0, 0, 0, planKey, string.Empty));

    public void RecordPlanCountdownCancelled(string planKey)
        => RecordEntry(new DiagnosticEntry(DiagnosticKind.PlanCountdownCancelled, 0, 0, 0, planKey, string.Empty));

    public void RecordPlanCallbackError(string exceptionType)
        => RecordEntry(new DiagnosticEntry(DiagnosticKind.PlanCallbackError, 0, 0, 0, exceptionType, string.Empty));

    public void RecordSubmitted(long epoch, long sequence)
        => RecordEntry(new DiagnosticEntry(DiagnosticKind.Submitted, 0, epoch, sequence, string.Empty, string.Empty));

    public void RecordAttemptState(ActionAttemptState state, long sequence)
        => RecordEntry(new DiagnosticEntry(DiagnosticKind.AttemptState, (int)state, sequence, 0, string.Empty, string.Empty));

    public void RecordLifecycleError(string exceptionType)
        => RecordEntry(new DiagnosticEntry(DiagnosticKind.LifecycleError, 0, 0, 0, exceptionType, string.Empty));

    public void RecordExecutionEventError(string exceptionType)
        => RecordEntry(new DiagnosticEntry(DiagnosticKind.ExecutionEventError, 0, 0, 0, exceptionType, string.Empty));

    public void RecordSubmitError(ContractErrorCode code, string actionKey, string source)
        => RecordEntry(new DiagnosticEntry(DiagnosticKind.SubmitError, (int)code, 0, 0, actionKey, source));

    public void RecordExternalAction(uint actionId)
        => RecordEntry(new DiagnosticEntry(DiagnosticKind.ExternalAction, 0, actionId, 0, string.Empty, string.Empty));

    private void RecordEntry(in DiagnosticEntry entry)
    {
        if (!enabled)
            return;

        _slots ??= new DiagnosticSlot[DiagnosticCapacity];
        var writeIndex = (_head + _count) % DiagnosticCapacity;
        if (_count == DiagnosticCapacity)
            _head = (_head + 1) % DiagnosticCapacity;
        else
            _count++;

        _slots[writeIndex] = new DiagnosticSlot
        {
            Entry = entry,
            Text = entry.Kind == DiagnosticKind.RawText ? entry.Key1 : null,
        };

        // Debug 镜像先判级别再插值，并以结构化字段哈希作为无分配门控键；环形缓冲保留最近 128 条。
        var emitCore = CoreLogger.IsDebugEnabled;
        var emitCombat = CombatLog.IsActive;
        if ((emitCore || emitCombat) && _diagMirrorGate.ShouldLog(entry.ComputeHash(), _nowMs, DiagnosticMirrorPeriodMs))
        {
            var text = GetSlotText(writeIndex);
            if (emitCore)
                CoreLogger.Debug($"ACR diag: {text}");
            if (emitCombat)
                CombatLog.Debug(CombatLogCategory.Sched, "sched.diag", nameof(SchedulerDiagnostics), text);
        }
    }

    private string GetTextAt(int index)
    {
        if ((uint)index >= (uint)_count)
            throw new ArgumentOutOfRangeException(nameof(index));
        return GetSlotText((_head + index) % DiagnosticCapacity);
    }

    private string GetSlotText(int physicalIndex)
    {
        var slots = _slots!;
        return slots[physicalIndex].Text ??= slots[physicalIndex].Entry.Format();
    }

    // 提交失败统一出口：窗口/截止/会话过期属正常等待（Info），其余为 Warning。
    public void EmitSubmitFailure(ContractErrorCode code, ActionIntent intent, in CombatFrame lastFrame, in ExecutionWindow window)
    {
        // 寄存器先于门控写入，确保重复失败仍可被诊断查询观测。
        _verdicts.NoteSubmitFailure(code, intent, window, lastFrame.Header.SampledAtMs);
        // 门控吃 (动作, 错误码) 的合成哈希：同一个动作反复栽在同一个码上才是"没有新信息"，
        // 换了动作或换了错误码就该立刻再报一条。合成哈希不分配。
        var key = (intent.ActionKey.Value.GetHashCode() * 397) ^ (int)code;
        if (!_failGate.ShouldLog(key, lastFrame.Header.SampledAtMs, 2_000, out var suppressed))
            return;

        var message = $"ACR submit failed: code={code} action={intent.ActionKey.Value} lane={intent.Lane} source={intent.Source} "
            + $"window[gcd:{window.CanSubmitGcd} ogcd:{window.CanSubmitOgcd} closed:{window.ClosedForCycle} remain:{window.GcdRemainingMs}] "
            + $"suppressed={suppressed}";
        if (code is ContractErrorCode.WindowUnavailable or ContractErrorCode.DeadlineExpired or ContractErrorCode.StaleSession)
            CoreLogger.Info(message);
        else
            CoreLogger.Warning(message);

        if (CombatLog.IsActive)
        {
            var isNormalWait = code is ContractErrorCode.WindowUnavailable or ContractErrorCode.DeadlineExpired or ContractErrorCode.StaleSession;
            CombatLog.Write(
                isNormalWait ? CombatLogLevel.Info : CombatLogLevel.Warning,
                CombatLogCategory.Sched,
                "sched.submit.fail",
                nameof(SchedulerDiagnostics),
                null,
                CombatLog.Field("code", ErrorCodeName(code)),
                CombatLog.Field("action", intent.ActionKey.Value),
                CombatLog.Field("lane", intent.Lane == ActionLane.Gcd ? "Gcd" : "Ogcd"),
                CombatLog.Field("source", intent.Source),
                CombatLog.Field("canGcd", window.CanSubmitGcd),
                CombatLog.Field("canOgcd", window.CanSubmitOgcd),
                CombatLog.Field("closed", window.ClosedForCycle),
                window.GcdRemainingMs.HasValue
                    ? CombatLog.Field("gcdRemainMs", window.GcdRemainingMs.Value)
                    : CombatLog.FieldNull("gcdRemainMs"),
                CombatLog.Field("suppressed", suppressed));
        }
    }

    // plan 状态变化探测器：按标量与 ProgressSequence 差分（不读 Snapshot.History，避免每帧分配）。
    public void EmitPlanTransition(ActivePlan? plan, long nowMs)
    {
        var state = plan?.State ?? PlanState.Idle;
        var abort = plan?.AbortReason ?? PlanAbortReason.None;
        var cancel = plan?.CancellationReason ?? PlanCancellationReason.None;
        var activation = plan?.ActivationId.Value ?? 0;
        var progress = plan?.ProgressSequence ?? 0;
        if (state == _observedPlanState && abort == _observedPlanAbort
            && cancel == _observedPlanCancel && activation == _observedPlanActivation
            && progress == _observedPlanProgress)
            return;

        _observedPlanState = state;
        _observedPlanAbort = abort;
        _observedPlanCancel = cancel;
        _observedPlanActivation = activation;
        _observedPlanProgress = progress;
        // 寄存器写在"确实变了"之后：没变就不算一次裁决，写它等于把它退化成每帧一条。
        _verdicts.NotePlanTransition(plan, nowMs);
        // 回到"没有 plan"本身不算事件——结束的那一条（Completed / Aborted / …）上一帧已经报过了。
        if (plan is null)
            return;

        // 保留非空 LastProgressKind 直接调用 ToString()（LastProgressKind 非可空，且变化检查后已收窄 plan 非空）。
        var last = plan.LastProgressKind;
        var message = $"ACR plan: key={plan.PlanKey} activation={activation} state={state} abort={abort} cancel={cancel} step={plan.StepKey}#{plan.StepIndex} retry={plan.RetryCount} progress={progress} last={last}";
        CoreLogger.Info(message);
        Record(message);
        if (CombatLog.IsActive)
        {
            CombatLog.Info(
                CombatLogCategory.Plan,
                "plan.transition",
                nameof(SchedulerDiagnostics),
                null,
                CombatLog.Field("planKey", plan.PlanKey),
                CombatLog.Field("activation", activation),
                CombatLog.Field("state", state.ToString()),
                CombatLog.Field("abort", abort.ToString()),
                CombatLog.Field("cancel", cancel.ToString()),
                CombatLog.Field("stepKey", plan.StepKey),
                CombatLog.Field("stepIndex", plan.StepIndex),
                CombatLog.Field("retryCount", plan.RetryCount),
                CombatLog.Field("progress", progress),
                CombatLog.Field("last", last.ToString()));
        }
    }

    // "为什么没出技能"的主线索：只在"本来能动、但没人给出意图"时报，且按固定节奏。
    // 战斗外、等 GCD 这类正常静止不该刷屏，但也不能完全静默——卡住时它就是唯一的线索。
    //
    // `stopFrame` 区分两种"没有意图"：规则自己叫停本帧（`StopForFrame` / plan 请求被接受）是**决策**，
    // 不是没人决策。这两者要分得开——一个 ACR 的停止条件永远不清零时，作者的 bug 只在这里看得见，
    // 所以不排除它，而是如实标出来。
    public void EmitNoDecision(in CombatFrame frame, in ExecutionHostState state, bool stopFrame, in ExecutionWindow window, ActivePlan? plan, PackageSessionKey session)
    {
        if (frame.Encounter.InCombat == false && !FrameQuery.IsCurrentTargetInCombat(frame))
            return;
        // 窗口本来就关着说明时机未到（在等 GCD、动画锁没清零、本周期已经出过动作），那是正常节奏。
        if (!window.CanSubmitGcd && !window.CanSubmitOgcd)
            return;
        // 区间起算点必须在门控**之前**落，否则它会被钉在"第一次真的打日志"的时刻，
        // 而那句话报的是"已经僵了多久"——门控的 3 秒窗口会让它每次少数 3 秒。
        _noDecisionSinceMs ??= state.NowMs;
        // 寄存器同样在门控之前：那道 3 秒定时器是为日志的节奏设的，不是为"现在还在不在僵"设的。
        _verdicts.NoteNoDecision(state.NowMs - _noDecisionSinceMs.Value, stopFrame, _rulesDecided, _rulesEvaluated, state.NowMs);
        if (!_noDecisionGate.ShouldLog(state.NowMs, 3_000))
            return;

        var planText = plan is null ? "Idle" : $"{plan.PlanKey}/{plan.State}/{plan.StepKey}";
        CoreLogger.Info($"ACR no-decision: forMs={state.NowMs - _noDecisionSinceMs} stopped={stopFrame} inCombat={frame.Encounter.InCombat} countdown={frame.Encounter.CountdownRemainingMs} "
            + $"gcd={state.GcdRemainingMs:F0}/{state.GcdDurationMs:F0} lock={state.AnimationLockMs:F0} casting={state.IsCasting} cycle={state.GcdCycle} "
            + $"weave={window.RemainingWeaveCapacity}/{window.AllowedWeaves} used={window.ConfirmedWeaveCount}+{window.SubmittedWeaveReservations} secondHalf={window.SecondHalfOpen} closed={window.ClosedForCycle} "
            + $"plan={planText} rules={_rulesDecided}/{_rulesEvaluated} session={session}");

        if (CombatLog.IsActive)
        {
            CombatLog.Info(
                CombatLogCategory.Sched,
                "sched.no_decision",
                nameof(SchedulerDiagnostics),
                null,
                CombatLog.Field("forMs", state.NowMs - _noDecisionSinceMs.Value),
                CombatLog.Field("stopped", stopFrame),
                frame.Encounter.InCombat.HasValue ? CombatLog.Field("inCombat", frame.Encounter.InCombat.Value) : CombatLog.FieldNull("inCombat"),
                frame.Encounter.CountdownRemainingMs.HasValue ? CombatLog.Field("countdownMs", frame.Encounter.CountdownRemainingMs.Value) : CombatLog.FieldNull("countdownMs"),
                CombatLog.Field("gcdRemainMs", (long)state.GcdRemainingMs),
                CombatLog.Field("gcdDurMs", (long)state.GcdDurationMs),
                CombatLog.Field("lockMs", (long)state.AnimationLockMs),
                CombatLog.Field("casting", state.IsCasting),
                CombatLog.Field("cycle", state.GcdCycle),
                CombatLog.Field("weaveRemain", window.RemainingWeaveCapacity),
                CombatLog.Field("allowedWeaves", window.AllowedWeaves),
                CombatLog.Field("closed", window.ClosedForCycle),
                CombatLog.Field("plan", planText),
                CombatLog.Field("rulesDecided", _rulesDecided),
                CombatLog.Field("rulesEvaluated", _rulesEvaluated));
        }
    }

    public void EmitResolverFault(string detail, Exception exception, long nowMs)
        => EmitFault(ref _resolverFaultGate, ref _resolverFaultRepeat, "resolver", detail, exception, nowMs);

    public void EmitLifecycleFault(string detail, Exception exception, long nowMs)
        => EmitFault(ref _lifecycleFaultGate, ref _lifecycleFaultRepeat, "lifecycle", detail, exception, nowMs);

    public void EmitPlanCallbackFault(string detail, Exception exception, long nowMs)
        => EmitFault(ref _planCallbackFaultGate, ref _planCallbackFaultRepeat, "plan callback", detail, exception, nowMs);

    public void EmitExecutionEventFault(string detail, Exception exception, long nowMs)
        => EmitFault(ref _executionEventFaultGate, ref _executionEventFaultRepeat, "execution event", detail, exception, nowMs);

    // 异常隔离点的统一日志：首次打完整异常（堆栈是定位作者代码的唯一线索），之后只在固定节奏上
    // 确认"还在抛"，不再重复堆栈。
    //
    // 寄存器在**每次**都写（不进门控）：堆栈折叠成计数是给日志的，而"最近一次故障是什么"不该被折叠掉。
    private void EmitFault(ref LogOnceSet seen, ref LogPeriodicGate repeat, string kind, string detail, Exception exception, long nowMs)
    {
        var type = exception.GetType().Name;
        _verdicts.NoteFault(kind, detail, type, nowMs);
        if (seen.ShouldLog(type.GetHashCode()))
        {
            CoreLogger.Warning($"ACR {kind} fault in '{detail}': {exception}");
            if (CombatLog.IsActive)
            {
                CombatLog.Warning(
                    CombatLogCategory.Sched,
                    "sched.fault",
                    nameof(SchedulerDiagnostics),
                    exception.Message,
                    CombatLog.Field("kind", kind),
                    CombatLog.Field("detail", detail),
                    CombatLog.Field("exception", type),
                    CombatLog.Field("first", true));
            }
            return;
        }

        if (repeat.ShouldLog(nowMs, 3_000))
        {
            CoreLogger.Warning($"ACR {kind} fault in '{detail}': still throwing {type}.");
            if (CombatLog.IsActive)
            {
                CombatLog.Warning(
                    CombatLogCategory.Sched,
                    "sched.fault",
                    nameof(SchedulerDiagnostics),
                    exception.Message,
                    CombatLog.Field("kind", kind),
                    CombatLog.Field("detail", detail),
                    CombatLog.Field("exception", type),
                    CombatLog.Field("first", false));
            }
        }
    }

    // 会话边界重置带键/带状态的门控；不重置纯时间型的 LogPeriodicGate，也不清 plan 观测值（ActivationId 单调不重用）。
    public void ResetGates()
    {
        _failGate.Reset();
        _castBlockGate.Reset();
        _requestRejectGate.Reset();
        _openerMissGate.Reset();
        _resolverFaultGate.Reset();
        _resolverFaultRepeat.Reset();
        _lifecycleFaultGate.Reset();
        _lifecycleFaultRepeat.Reset();
        _planCallbackFaultGate.Reset();
        _planCallbackFaultRepeat.Reset();
        _executionEventFaultGate.Reset();
        _executionEventFaultRepeat.Reset();
        _noDecisionSinceMs = null;
    }

    private static string CastCancelReasonName(CastCancelReason reason) => reason switch
    {
        CastCancelReason.Movement => "Movement",
        CastCancelReason.MechanicForceCancelCast => "MechanicForceCancelCast",
        CastCancelReason.TargetDead => "TargetDead",
        CastCancelReason.DuplicateRaise => "DuplicateRaise",
        CastCancelReason.HealingEmergency => "HealingEmergency",
        CastCancelReason.ManualOrOther => "ManualOrOther",
        _ => "Unknown",
    };

    // 候选预检跳过原因静态名表（与枚举 ToString() 文本一致，避免热路径每候选分配一个字符串）。
    private static string CandidateSkipReasonName(CandidateSkipReason reason) => reason switch
    {
        CandidateSkipReason.CastDoesNotFit => "CastDoesNotFit",
        CandidateSkipReason.TargetOutOfRange => "TargetOutOfRange",
        CandidateSkipReason.LineOfSightBlocked => "LineOfSightBlocked",
        CandidateSkipReason.ForbiddenFacingArc => "ForbiddenFacingArc",
        CandidateSkipReason.UnsafeMovementPath => "UnsafeMovementPath",
        _ => "None",
    };

    // 候选整批拒绝原因静态名表（与 CandidateWriteError.ToString() 文本一致）。
    private static string CandidateWriteErrorName(CandidateWriteError error) => error switch
    {
        CandidateWriteError.CapacityExceeded => "CapacityExceeded",
        CandidateWriteError.DuplicateLocalId => "DuplicateLocalId",
        CandidateWriteError.LaneMismatch => "LaneMismatch",
        CandidateWriteError.InvalidActionKey => "InvalidActionKey",
        CandidateWriteError.InvalidPlan => "InvalidPlan",
        _ => "None",
    };

    private static string RequestOutcomeName(PriorityRequestSubmitOutcome outcome) => outcome switch
    {
        PriorityRequestSubmitOutcome.Accepted => "Accepted",
        PriorityRequestSubmitOutcome.Rejected => "Rejected",
        PriorityRequestSubmitOutcome.Unavailable => "Unavailable",
        _ => "Unknown",
    };

    private static string RequestReasonName(PriorityRequestReason reason) => reason.ToString();

    private static string ErrorCodeName(ContractErrorCode code) => code.ToString();

    private enum DiagnosticKind : byte
    {
        RawText,
        Resolver,
        ResolverError,
        PlanRequest,
        PlanThrottled,
        PlanCountdownCancelled,
        PlanCallbackError,
        Submitted,
        AttemptState,
        LifecycleError,
        ExecutionEventError,
        SubmitError,
        ExternalAction,
        CastCancelled,
        Candidate,
        Outlook,
    }

    private readonly struct DiagnosticEntry(
        DiagnosticKind kind,
        int code,
        long value1,
        long value2,
        string key1,
        string key2,
        long value3 = 0,
        long value4 = 0)
    {
        public readonly DiagnosticKind Kind = kind;
        public readonly int Code = code;
        public readonly long Value1 = value1;
        public readonly long Value2 = value2;
        public readonly string Key1 = key1;
        public readonly string Key2 = key2;
        public readonly long Value3 = value3;
        public readonly long Value4 = value4;

        public int ComputeHash() => HashCode.Combine((int)Kind, Code, Value1, Value2, Key1, Key2, Value3, Value4);

        public string Format() => Kind switch
        {
            DiagnosticKind.RawText => Key1,
            DiagnosticKind.Resolver => $"Resolver:{Key1}:{(ResolverOutcome)Code}",
            DiagnosticKind.ResolverError => $"ResolverError:{Key1}:{Key2}",
            DiagnosticKind.PlanRequest => $"Plan:{Key1}:{(PlanRequestResult)Code}",
            DiagnosticKind.PlanThrottled => $"PlanThrottled:{Key1}",
            DiagnosticKind.PlanCountdownCancelled => $"PlanCountdownCancelled:{Key1}",
            DiagnosticKind.PlanCallbackError => $"PlanCallbackError:{Key1}",
            DiagnosticKind.Submitted => $"Submitted:{Value1}:{Value2}",
            DiagnosticKind.AttemptState => $"{(ActionAttemptState)Code}:{Value1}",
            DiagnosticKind.LifecycleError => $"LifecycleError:Update:{Key1}",
            DiagnosticKind.ExecutionEventError => $"ExecutionEventError:{Key1}",
            DiagnosticKind.SubmitError => $"Error:{(ContractErrorCode)Code}:{Key1}:{Key2}",
            DiagnosticKind.ExternalAction => $"External:{(uint)Value1}",
            DiagnosticKind.CastCancelled => $"CastCancelled:{(CastCancelReason)Code}:{Value1}:{(ulong)Value2}",
            DiagnosticKind.Candidate => Code switch
            {
                0 => $"Candidate:Selected:{Key1}:{Value1}",
                1 => $"Candidate:Skipped:{Key1}:{Value1}:{Key2}",
                2 => $"Candidate:BatchRejected:{Key1}:{Key2}",
                3 => $"Candidate:Accepted:{Key1}:{Value1}:{Value2}:{Value3}",
                4 => $"Candidate:AcceptNotificationFailed:{Key1}:{Value1}:{Key2}",
                5 => $"Candidate:EngageNeed:{(CandidateEngageNeedKind)Value1}:{(ulong)Value2}",
                6 => $"Candidate:EngageNeedFailed:{Key2}",
                _ => $"Candidate:Unknown:{Key1}:{Value1}:{Key2}",
            },
            DiagnosticKind.Outlook => Code switch
            {
                1 => $"Outlook:Preview:{Key1}:{Value1}:{Value2}:{Value3}:target={(ulong)Value4}",
                2 => $"Outlook:Revoked:{Key1}",
                3 => $"Outlook:NoPreview:{Key1}",
                _ => $"Outlook:{Key1}",
            },
            _ => string.Empty,
        };
    }

    private struct DiagnosticSlot
    {
        public DiagnosticEntry Entry;
        public string? Text;
    }

    private sealed class DiagnosticListView(SchedulerDiagnostics owner) : IReadOnlyList<string>
    {
        public int Count => owner._count;

        public string this[int index] => owner.GetTextAt(index);

        public IEnumerator<string> GetEnumerator()
        {
            for (var index = 0; index < owner._count; index++)
                yield return owner.GetTextAt(index);
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
