using AEAssist4.CombatRoutine.Contracts;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;

namespace AEAssist4.CombatRoutine;

// plan 的宿主侧编排：持有目录、激活态与本 GCD 周期的关闸状态，驱动纯值状态机 ActivePlan。
internal sealed class PlanCoordinator(SchedulerDiagnostics diagnostics)
{
    // 同一个 plan 中止后多久才允许重新请求。取值是一秒级的"人看得见的节拍"而不是帧级：
    // 触发条件往往跟着 GCD（2.5 秒）或歌（45 秒）变化，几百毫秒足够让它有变化的机会，
    // 又足以把帧率级的空转压成每秒一次。见 `Request` 的长注释。
    private const long ReRequestAfterAbortCooldownMs = 500;
    private readonly Dictionary<string, PlanDefinition> _plans = [];
    private readonly HashSet<(string PlanKey, uint Territory, ulong RuntimeSession)> _activatedOpeners = [];
    private bool _countdownObserved;
    private long _activationSequence;
    private ActivePlan? _activePlan;
    // 本 GCD 周期的关闸状态：由 plan 的 HoldGcdCycle 意图设置，记录周期号与发起它的那次激活。
    // 两者都对上才继续关闸，所以 plan 结束、被打断或换了一次激活都会自然放行，不需要逐处清理。
    private long? _closedGcdCycle;
    private ActivationId? _holdActivation;

    public ActivePlan? ActivePlan => _activePlan;
    public PlanState State => _activePlan?.State ?? PlanState.Idle;
    public PlanAbortReason AbortReason => _activePlan?.AbortReason ?? PlanAbortReason.None;
    public PlanActivationSnapshot? Snapshot => _activePlan?.Snapshot;
    public bool IsCountdownOpenerActive =>
        _activePlan is { State: PlanState.Active } active
        && _plans.TryGetValue(active.PlanKey, out var def)
        && def.Kind == PlanKind.Opener
        && def.ActivationPolicy == PlanActivationPolicy.Countdown;

    // 本 GCD 周期是否被 plan 关闸。窗口侧的条件（GCD 还没进排队窗口）由调用方另判——那是窗口语义。
    public bool IsCycleClosed(long gcdCycle) =>
        _closedGcdCycle == gcdCycle
        && _holdActivation is { } hold
        && _activePlan is { State: PlanState.Active } holdPlan
        && holdPlan.ActivationId == hold;

    // 步骤要求"提交前先关掉本 GCD 周期"时，记下周期号与发起它的这次激活。
    public void SetCycleHold(long gcdCycle, ActivationId activation)
    {
        _closedGcdCycle = gcdCycle;
        _holdActivation = activation;
    }

    // 只给测试与 Benchmark 用：生产路径的 plan 来自 Install（跟着 rotation 一起装载）。
    public void RegisterPlans(IEnumerable<PlanDefinition> plans)
    {
        var candidate = plans.ToArray();
        if (candidate.Select(x => x.Key).Distinct(StringComparer.Ordinal).Count() != candidate.Length)
            throw new ArgumentException("Duplicate plan key.", nameof(plans));
        _plans.Clear();
        foreach (var plan in candidate)
            _plans.Add(plan.Key, plan);
    }

    // 装载一个 publication 的 plan 目录（唯一性已由调用方校验）。
    public void Install(IEnumerable<PlanDefinition> plans)
    {
        _plans.Clear();
        foreach (var plan in plans)
            _plans.Add(plan.Key, plan);
    }

    // 清空 plan 侧全部状态（publication 卸载 / 重载 / scope 变更时调用）。
    public void Reset()
    {
        _plans.Clear();
        _activePlan = null;
        _activatedOpeners.Clear();
        _countdownObserved = false;
        _closedGcdCycle = null;
        _holdActivation = null;
    }

    // 清掉激活态，但保留 plan 目录与 opener 去重（Stop / Resume / Restart 路径）。
    public void ClearActivation() => _activePlan = null;

    // scope（分区/会话/职业）变更时忘掉 opener 去重记录，好让新 scope 能重新激活 opener。
    public void ClearOpenerDedup() => _activatedOpeners.Clear();

    public PlanRequestResult Request(PlanRequest request, long nowMs)
    {
        if (_activePlan is { State: PlanState.Active }) return PlanRequestResult.Busy;
        // 对刚中止的同一 plan 在冷却期内返回 Busy 限流，防止 ValidateLive 无回调失败导致高频重触发空转。
        if (_activePlan is { State: PlanState.Aborted } aborted
            && string.Equals(aborted.PlanKey, request.PlanKey, StringComparison.Ordinal)
            && nowMs - aborted.LastTransitionMs < ReRequestAfterAbortCooldownMs)
        {
            diagnostics.RecordPlanThrottled(request.PlanKey);
            return PlanRequestResult.Busy;
        }
        if (!_plans.TryGetValue(request.PlanKey, out var plan)) return PlanRequestResult.UnknownPlan;
        _activePlan = new ActivePlan(plan, new ActivationId(++_activationSequence));
        return PlanRequestResult.Accepted;
    }

    public void Cancel(PlanCancellationReason reason, long nowMs)
    {
        if (_activePlan?.State == PlanState.Active)
            _activePlan.Cancel(reason, nowMs);
    }

    public void Interrupt(long nowMs)
    {
        if (_activePlan?.State == PlanState.Active)
            _activePlan.Interrupt(nowMs);
    }

    // 倒计时/战斗开始触发的 opener 激活。
    // 返回值里 policy 为 null 表示帧条件不成立；ActivatedPlanKey 非 null 表示这次真的激活了；
    // alreadyActivated 区分"同 scope 已经激活过"（静默）与"压根没声明对应 opener"（主类会报一条 miss）。
    // 倒计时进入开怪窗口（<= 100ms）或倒计时刚结束仍在开怪窗口内且未声明 Countdown 起手时，回退尝试 CombatStart 起手（仍受去重保护）。
    public (string? ActivatedPlanKey, PlanActivationPolicy? Policy, bool AlreadyActivated) TryActivateOpener(in CombatFrame frame, bool pullWindowOpen = false)
    {
        if (_activePlan is { State: PlanState.Active } || frame.Header.RuntimeSessionId == 0 || frame.Header.TerritoryId == 0)
            return (null, null, false);
        // 倒计时或战斗开始事实缺失时不激活；开怪窗口内允许回退尝试 CombatStart 起手。
        var encounter = frame.Encounter;
        var policy = encounter.CountdownRemainingMs is >= 0 ? PlanActivationPolicy.Countdown
            : pullWindowOpen || (encounter.InCombat == true && encounter.CombatElapsedMs is >= 0) ? PlanActivationPolicy.CombatStart
            : (PlanActivationPolicy?)null;
        if (policy is null) return (null, null, false);

        var (activatedKey, alreadyActivated) = TryActivateOpenerForPolicy(policy.Value, frame.Header.TerritoryId, frame.Header.RuntimeSessionId);
        if (activatedKey is not null || alreadyActivated)
            return (activatedKey, policy, alreadyActivated);

        if (policy == PlanActivationPolicy.Countdown && pullWindowOpen)
        {
            var (fallbackKey, fallbackAlreadyActivated) = TryActivateOpenerForPolicy(PlanActivationPolicy.CombatStart, frame.Header.TerritoryId, frame.Header.RuntimeSessionId);
            if (fallbackKey is not null || fallbackAlreadyActivated)
                return (fallbackKey, PlanActivationPolicy.CombatStart, fallbackAlreadyActivated);
        }

        return (null, policy, false);
    }

    private (string? ActivatedPlanKey, bool AlreadyActivated) TryActivateOpenerForPolicy(
        PlanActivationPolicy policy,
        uint territoryId,
        ulong runtimeSessionId)
    {
        var anyDeclared = false;
        foreach (var plan in _plans.Values)
        {
            if (plan.Kind != PlanKind.Opener || plan.ActivationPolicy != policy) continue;
            anyDeclared = true;
            var scope = (plan.Key, territoryId, runtimeSessionId);
            if (_activatedOpeners.Add(scope))
            {
                _activePlan = new ActivePlan(plan, new ActivationId(++_activationSequence));
                return (plan.Key, false);
            }
        }
        return (null, anyDeclared);
    }

    // 倒计时观测与取消处理：必须在 CheckBoundaries 之前运行，取消时撤销该 opener 的去重记录。
    public void ObserveCountdown(in CombatFrame frame, long nowMs)
    {
        // 同一场景可以多次开倒计时。只在上一轮倒计时消失后释放该类起手的去重记录。
        var counting = frame.Encounter.CountdownRemainingMs is >= 0;
        if (_countdownObserved && !counting)
        {
            foreach (var definition in _plans.Values)
                if (definition.ActivationPolicy == PlanActivationPolicy.Countdown)
                    _activatedOpeners.Remove((definition.Key, frame.Header.TerritoryId, frame.Header.RuntimeSessionId));
        }
        _countdownObserved = counting;
        if (_activePlan is not { State: PlanState.Active } plan)
            return;
        plan.ObserveCountdown(frame);
        if (!plan.CountdownCancelled)
            return;
        plan.Cancel(PlanCancellationReason.CountdownCancelled, nowMs);
        _activatedOpeners.Remove((plan.PlanKey, frame.Header.TerritoryId, frame.Header.RuntimeSessionId));
        diagnostics.RecordPlanCountdownCancelled(plan.PlanKey);
    }

    // 步骤预算的"能动"判定：手空着（动画锁清零、没在读条）、本周期没被关闸。
    // 这一步最近给的意图落在 GCD 槽位时，还要 GCD 已经进排队窗口——不然一个紧跟在上个 GCD 后面的
    // GCD 步骤会把整份预算烧在等 GCD 转好上，永远轮不到自己那一拍。
    public bool CanStepAct(in ExecutionHostState state, in ExecutionWindow window)
    {
        if (state.IsCasting || state.AnimationLockMs > 0 || window.ClosedForCycle)
            return false;
        return _activePlan?.StepLane != ActionLane.Gcd || window.CanSubmitGcd;
    }

    private PlanStepResult? EvaluateStep(ActivePlan plan, IRotationCallbackHost rotation,
        FrameView callbackFrame, long epoch, long nowMs)
    {
        try
        {
            return rotation.AdvancePlan(callbackFrame, epoch, plan.Invocation);
        }
        catch (Exception exception)
        {
            diagnostics.RecordPlanCallbackError(exception.GetType().Name);
            diagnostics.EmitPlanCallbackFault(plan.PlanKey, exception, nowMs);
            plan.Abort(PlanAbortReason.CallbackFault, nowMs);
            return null;
        }
    }

    // Capture readiness before the manual action consumes the cooldown or proc.
    // Settle a previous receipt first so this submission belongs to the correct step.
    public void PrepareManualAction(in CombatFrame frame, IRotationCallbackHost? rotation, FrameView callbackFrame, long epoch)
    {
        if (_activePlan is not { IsAutomaticOpener: true } plan || rotation is null || !plan.IsEligible(frame))
            return;

        var expected = plan.HasExpectedAction
            ? PlanStepResult.Wait
            : EvaluateStep(plan, rotation, callbackFrame, epoch, frame.Header.SampledAtMs);
        if (expected is not { } result || !plan.RecoverManualStep(in frame, in result, rotation.ActionCatalog))
            return;

        if (plan.IsEligible(frame) && EvaluateStep(plan, rotation, callbackFrame, epoch, frame.Header.SampledAtMs) is { } next)
            plan.RecoverManualStep(in frame, in next, rotation.ActionCatalog);
    }

    public ActionIntent? Advance(in CombatFrame frame, IRotationCallbackHost? rotation, FrameView callbackFrame, long epoch)
    {
        if (_activePlan is not { } plan || rotation is null || !plan.IsEligible(frame))
            return null;
        if (EvaluateStep(plan, rotation, callbackFrame, epoch, frame.Header.SampledAtMs) is not { } result
            || plan.RecoverManualStep(in frame, in result, rotation.ActionCatalog))
            return null;

        return result.Outcome switch
        {
            PlanStepOutcome.Wait => _activePlan.Wait(frame.Header.SampledAtMs),
            PlanStepOutcome.Execute when CombatActionToggleGate.RejectionReason(frame, result.Intent, rotation.ActionCatalog) != ContractErrorCode.None =>
                Skip(frame.Header.SampledAtMs),
            PlanStepOutcome.Execute => _activePlan.Select(result.Intent, frame.Header.SampledAtMs),
            PlanStepOutcome.Complete => Complete(frame.Header.SampledAtMs),
            PlanStepOutcome.Skip => Skip(frame.Header.SampledAtMs),
            PlanStepOutcome.Abort => Abort(result.AbortReason, frame.Header.SampledAtMs),
            _ => null
        };
    }

    public ActionIntent? Complete(long nowMs) { _activePlan?.CompleteStep(nowMs); return null; }
    public ActionIntent? Skip(long nowMs) { _activePlan?.Skip(nowMs); return null; }
    public ActionIntent? Abort(PlanAbortReason reason, long nowMs) { _activePlan?.Abort(reason, nowMs); return null; }

    public static PlanAbortReason MapAbort(ContractErrorCode error) => error switch
    {
        ContractErrorCode.TargetMissing or ContractErrorCode.SourceUnavailable or ContractErrorCode.InvalidTarget => PlanAbortReason.TargetResolution,
        ContractErrorCode.RequestNotAccepted => PlanAbortReason.RequestRejected,
        _ => PlanAbortReason.LiveValidation
    };
}
