using AEAssist4.ACR.Common;
using AEAssist4.Jobs.Machinist;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist.ACR.MachinistAI;

/// <summary>倒计时预备整备与可选爆发药、归零后提交首发，再交回同一套工具技与超荷循环。</summary>
internal sealed class MachinistOpener(MachinistPolicy policy)
{
    private const string ReassembleStep = "prepull-reassemble";
    private const string PotionStep = "prepull-potion";
    // 攻略约提前五秒整备；为五秒状态留出半秒，避免归零边界先过期再命中。
    private const long ReassembleLeadMs = MachinistJobFacts.ReassembleDurationMs - 500;
    private const long PotionLeadMs = 1_500;
    private readonly MachinistNoSplashFrame _noSplash = new();

    public PlanDefinition Build() => PlanDefinition.Create("machinist-countdown", PlanKind.Opener, PlanActivationPolicy.Countdown)
        .WithSteps([
            new(ReassembleStep, FailurePolicy: PlanFailurePolicy.Skip, CountdownOffsetMs: ReassembleLeadMs),
            new(PotionStep, CountdownOffsetMs: PotionLeadMs),
            new("pull", CountdownOffsetMs: 0)
        ])
        .WithCallback(Advance);

    private PlanStepResult Advance(ICombatFrame frame, IPlanContext context)
    {
        using var filtered = _noSplash.Bind(frame, context);
        frame = filtered ?? frame;
        // 队友已经开怪时立即交回常规循环，不等残留倒计时，也不追补预拉动作。
        if (frame.Encounter.InCombat == true || FrameQuery.IsCurrentTargetInCombat(frame))
            return PlanStepResult.Complete;
        if (policy.IsCountdownCancelled)
            return PlanStepResult.Skip;

        if (context.StepKey == ReassembleStep)
        {
            if (frame.BurstDisabled || !policy.CanPreparePullState(frame)
                || FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, MachinistJobFacts.Reassembled) > 0)
                return PlanStepResult.Skip;
            if (FrameQuery.Action(frame, MachinistActions.Reassemble.Key) is not
                { Availability: Availability.Available, IsUnlocked: true,
                    ResolvedId: MachinistJobFacts.Reassemble } reassemble)
                return PlanStepResult.Skip;

            var remainingMs = frame.Encounter.CountdownRemainingMs;
            // 动作快照可能报告当前剩余锁（空闲时为零），至少预留宿主的一次织入预算。
            var lockMs = Math.Max(frame.ExecutionWindow.WeaveLockBudgetMs ?? 600,
                reassemble.AnimationLockMs ?? 0);
            var minimumLeadMs = lockMs + (frame.ExecutionWindow.EstimatedLatencyMs ?? 0)
                + (frame.ExecutionWindow.SafetyMarginMs ?? 0);
            // 短倒计时宁可不补整备，也不让动画锁推迟首发战技。
            if (remainingMs is null || remainingMs <= minimumLeadMs)
                return PlanStepResult.Skip;
            if (reassemble.CooldownRemainingMs is { } cooldownMs && cooldownMs >= remainingMs - minimumLeadMs)
                return PlanStepResult.Skip;
            // 暂时被动画锁等原因挡住时等待就绪；步骤已设为 FailurePolicy.Skip，避免拖挂首发步骤。
            if (reassemble.IsUsable != true)
                return PlanStepResult.Wait;
            // 整备是自身增益，副本倒计时期间即使尚未选中首领或暂未进射程也照常预拉。
            if (frame.Encounter.DutyState != DutyState.InProgress
                && !TargetQuery.TryAttackTarget(frame, out _, out _, MachinistJobFacts.WeaponRangeYalms))
                return PlanStepResult.Skip;
            return PlanStepResult.Execute(new(MachinistActions.Reassemble.Key, ActionKind.Ogcd, ActionLane.Ogcd,
                ActionTarget.Self, PrePull: true));
        }

        if (context.StepKey == PotionStep)
        {
            if (frame.BurstDisabled
                || !frame.AutoPotionEnabled
                || !policy.CanPreparePull(frame)
                || !TargetQuery.TryAttackTarget(frame, out var target, out _, MachinistJobFacts.WeaponRangeYalms)
                || !BurstPotionGuard.CanUse(frame, MachinistActions.Potion.Key, in target, long.MaxValue, long.MaxValue))
            {
                return PlanStepResult.Skip;
            }

            var remainingMs = frame.Encounter.CountdownRemainingMs;
            var lockMs = Math.Max(BurstPotionGuard.AnimationLockMs, frame.ExecutionWindow.WeaveLockBudgetMs ?? 600);
            var minimumLeadMs = lockMs + (frame.ExecutionWindow.EstimatedLatencyMs ?? 0)
                + (frame.ExecutionWindow.SafetyMarginMs ?? 0);
            if (remainingMs is null || remainingMs <= minimumLeadMs)
                return PlanStepResult.Skip;

            return PlanStepResult.Execute(IntentBuild.Potion(MachinistActions.Potion.Key).Intent with { PrePull = true });
        }

        var decision = policy.PreviewGcd(frame);
        if (decision.Outcome != ResolverOutcome.Execute)
            return PlanStepResult.Wait;
        policy.BeginCountdownPull(frame);
        return PlanStepResult.Execute(decision.Intent with { PrePull = true });
    }
}
