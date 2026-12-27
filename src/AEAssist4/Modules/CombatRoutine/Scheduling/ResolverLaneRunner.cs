using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine;

// resolver lane 的扫描：Always → Gcd → Ogcd 队列（队列开放才参与）；声明序即优先级，首个 Execute 短路。
//
// 帧视图由调用方（CombatScheduler）持有并每帧刷新一次，这里只借它传给回调——每帧构造一次、
// 每次按值传一个八百多字节的帧是调度器早先特意消掉的成本，别在这里退回去。
internal sealed class ResolverLaneRunner(PlanCoordinator plan, SchedulerDiagnostics diagnostics)
{
    private readonly ResolverDirectory _resolvers = new();

    // 当前 resolver 目录归属哪个 rotation（供会话同步判断）。
    public IRotationCallbackHost? Owner => _resolvers.Owner;

    internal ResolverGcdRejectionGuard GcdRejections { get; } = new();

    public void Reset()
    {
        _resolvers.Reset();
        GcdRejections.Reset();
    }

    // 脱战优先运行 Pull 准备队列，授权后按原顺序追加常规队列。倒计时由常规队列产出显式标记的预拉意图。
    public (ActionIntent? Intent, bool StopFrame) Resolve(
        IRotationCallbackHost rotation,
        FrameView callbackFrame,
        long epoch,
        in ExecutionWindow window,
        bool outOfCombat = false,
        bool allowProactiveAttack = false,
        bool prePullOnly = false,
        CastSubmissionGate castGate = default)
    {
        if (outOfCombat && !window.CanSubmitGcd && !window.CanSubmitOgcd && !window.CanSubmitIdleOgcd)
            return (null, false);

        _resolvers.Ensure(rotation);
        Span<ResolverLane> lanes = stackalloc ResolverLane[4];
        var laneCount = 0;
        if (outOfCombat)
            lanes[laneCount++] = ResolverLane.Pull;
        if (!outOfCombat || allowProactiveAttack && CanEngage(callbackFrame))
        {
            lanes[laneCount++] = ResolverLane.Always;
            if (window.CanSubmitGcd) lanes[laneCount++] = ResolverLane.Gcd;
            // 按宿主策略已经没有插槽容量时不必再问 oGCD 规则（意图级的三插放宽只走 plan 路径）。
            if (window.CanSubmitOgcd) lanes[laneCount++] = ResolverLane.Ogcd;
        }
        for (var laneIndex = 0; laneIndex < laneCount; laneIndex++)
        {
            var proactive = outOfCombat && lanes[laneIndex] != ResolverLane.Pull;
            var laneRegistrations = _resolvers.ForLane(lanes[laneIndex]);
            var filterGcd = lanes[laneIndex] == ResolverLane.Gcd && !outOfCombat && !prePullOnly && GcdRejections.HasRefusals;
            for (var index = 0; index < laneRegistrations.Length; index++)
            {
                var registration = laneRegistrations[index];

                diagnostics.NoteRuleEvaluated();

                ResolverResult result;
                try
                {
                    if (proactive) callbackFrame.IsProactiveAttack = true;
                    if (filterGcd) callbackFrame.GcdRejections = GcdRejections;
                    result = rotation.Resolve(callbackFrame, registration.Key, epoch);
                }
                catch (Exception exception)
                {
                    // 异常隔离：失败视为 NoDecision，仅记录诊断，不影响后续候选。
                    diagnostics.RecordResolverError(registration.Key, exception.GetType().Name);
                    // 只写进 Record 那个没人读的环形缓冲的话，一个每帧抛异常的 ACR，
                    // 日志文件里一个字都没有，排查的人只能看到"什么都没发生"。
                    diagnostics.EmitResolverFault(registration.Key, exception, callbackFrame.Header.SampledAtMs);
                    result = ResolverResult.NoDecision;
                }
                finally
                {
                    if (filterGcd) callbackFrame.GcdRejections = null;
                    if (proactive) callbackFrame.IsProactiveAttack = false;
                }
                if (filterGcd && result.Outcome == ResolverOutcome.Execute && GcdRejections.ShouldSkip(callbackFrame, result.Intent))
                    continue;
                if (proactive && result.Outcome == ResolverOutcome.Execute
                    && !AllowsProactiveIntent(callbackFrame, result.Intent, rotation.ActionCatalog))
                    continue;
                if (outOfCombat && (result.Outcome == ResolverOutcome.PlanRequest
                    || result.Outcome == ResolverOutcome.Execute
                        && (result.Intent.Lane == ActionLane.Utility || !ExecutionWindowGates.Allows(result.Intent, window))))
                    continue;
                if (result.Outcome == ResolverOutcome.Execute &&
                    (CombatActionToggleGate.RejectionReason(callbackFrame, result.Intent, rotation.ActionCatalog,
                        preparationOnly: outOfCombat && !allowProactiveAttack) != ErrorCode.None
                     || castGate.Blocks(callbackFrame, result.Intent)))
                    continue;
                if (result.Outcome != ResolverOutcome.NoDecision)
                {
                    diagnostics.RecordResolver(registration.Key, result.Outcome);
                    // "决定了"的判据是**这条规则真的产出了什么**。PlanRequest 单独在后面算：
                    // 它被 Busy/UnknownPlan 拒掉时会继续往下扫，最终可能谁都没给意图——
                    // 而那正是 rules=decided/evaluated 这个比值要区分的情形。算早了就会显示
                    // rules=1/1 而实际上没人决策。
                    if (result.Outcome != ResolverOutcome.PlanRequest)
                        diagnostics.NoteRuleDecided();
                }

                if (result.Outcome == ResolverOutcome.StopForFrame)
                    return (null, true);
                if (result.Outcome == ResolverOutcome.StopLane)
                    break;
                if (result.Outcome == ResolverOutcome.PlanRequest)
                {
                    // 触发规则：条件成立即请求 plan 接管（Accepted → 本帧不再出动作，序列从下一帧接管；
                    // Busy/UnknownPlan → 结构化拒绝按 NoDecision 继续，让低优先规则照常兜底）。
                    var planResult = plan.Request(result.PlanRequest, callbackFrame.Header.SampledAtMs);
                    diagnostics.RecordPlanRequest(result.PlanRequest.PlanKey, planResult);
                    if (planResult == PlanRequestResult.Accepted)
                    {
                        diagnostics.NoteRuleDecided();
                        return (null, true);
                    }
                    continue;
                }
                if (result.Outcome == ResolverOutcome.Execute)
                {
                    // 倒计时里只放行作者显式声明的预拉动作（窗口由宿主封顶，见 `ExecutionWindow.PrePullOpenMs`）。
                    if (prePullOnly && !result.Intent.PrePull)
                        continue;
                    return (result.Intent, false);
                }
            }
        }

        return (null, false);
    }

    private static bool CanEngage(FrameView frame) =>
        frame.Encounter.IsPvp != true && frame.Player.IsDead != true
        && FrameQuery.TryCurrentEntity(frame, out var target)
        && target is { IsHostile: true, IsInvincible: false, HasIgnoreMarker: false }
        && TargetSelection.Admit(frame, target.ObjectId) == TargetAdmission.Admitted
        && (frame.Player.Role != JobRole.Tank || !TargetSelection.IsDungeonTrashPhase(frame.Encounter)
            || target.IsBoss == true || target.IsDummy == true);

    // 脱战不借自动选敌换目标，也不启动爆发或使用药品。保留自身连段、舞步和印等准备动作。
    private static bool AllowsProactiveIntent(FrameView frame, in ActionIntent intent, ActionCatalog? catalog)
    {
        if (catalog is null || intent.Kind is not (ActionKind.Gcd or ActionKind.Ogcd))
            return false;
        if (intent.Target.Kind != ActionTargetKind.Self && intent.Target.Kind != ActionTargetKind.CurrentTarget
            && !(intent.Target.Kind == ActionTargetKind.ObjectId && (intent.Target.Value == frame.CurrentTarget.ObjectId
                || intent.Target.Value == frame.Player.ObjectId)))
            return false;
        return catalog.TryGetEntry(intent.ActionKey, out var entry)
            && !CombatActionToggleGate.RequiresBurst(entry);
    }
}
