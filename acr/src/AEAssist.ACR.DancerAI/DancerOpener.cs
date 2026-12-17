using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Dancer.DancerActions;
using static AEAssist4.Jobs.Dancer.DancerJobFacts;

namespace AEAssist.ACR.DancerAI;

/// <summary>倒计时起手计划：自动闭式舞姿指定舞伴、预跳标准舞步并在归零前双色结束开怪。</summary>
internal static class DancerOpener
{
    internal const string AutoPull = "countdown-pull";
    private const string PartnerStep = "01.closed-position";
    private const string PotionStep = "02.potion";
    private const string StandardStepStart = "03.standard-step";
    private const string DanceStepOne = "04.step-1";
    private const string DanceStepTwo = "05.step-2";
    private const string PullFinish = "06.double-standard-finish";
    private const long PotionLeadMs = 15_500;
    private const long PullLeadMs = 500;

    public static PlanDefinition Build() => PlanDefinition.Create(
            "dancer-countdown", PlanKind.Opener, PlanActivationPolicy.Countdown)
        .WithSteps([
            new(PartnerStep, CountdownOffsetMs: 16_000),
            new(PotionStep, CountdownOffsetMs: PotionLeadMs),
            new(StandardStepStart, CountdownOffsetMs: 14_500),
            new(DanceStepOne, CountdownOffsetMs: 12_000),
            new(DanceStepTwo, CountdownOffsetMs: 10_500),
            new(PullFinish, CountdownOffsetMs: PullLeadMs)
        ]).WithCallback(Advance);

    private static PlanStepResult Advance(ICombatFrame frame, IPlanContext context)
    {
        if (!DancerPolicy.TryState(frame, out var level, out var gauge)
            || frame.Encounter.InCombat == true || FrameQuery.IsCurrentTargetInCombat(frame))
        {
            return PlanStepResult.Complete;
        }

        var remaining = frame.Encounter.CountdownRemainingMs ?? frame.ExecutionWindow.PrePullOpenMs ?? 0;

        if (context.StepKey == PartnerStep)
        {
            if (!SettingQuery.ReadBoolOrDefault(context, DancerSettings.AutoPartner, true)
                || level < ClosedPositionLevel
                || gauge.IsDancing
                || DancerPolicy.HasStatus(frame, ClosedPositionStatus)
                || !FrameQuery.ActionReadyForExplicitTarget(frame, ClosedPosition.Key)
                || DancerPolicy.BestPartner(frame) is not { } partner)
            {
                return PlanStepResult.Skip;
            }

            return PlanStepResult.Execute(IntentBuild.Ogcd(ClosedPosition.Key, target: ActionTarget.ForObjectId(partner)).Intent with { PrePull = true });
        }

        if (context.StepKey == StandardStepStart)
        {
            if (frame.AoeDisabled || gauge.IsDancing || level < StandardStepLevel
                || remaining < 4_500
                || FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, StandardFinishStatus) > 15_000
                || !DancerPolicy.CanStartStandardStep(frame))
            {
                return PlanStepResult.Skip;
            }

            return PlanStepResult.Execute(IntentBuild.Gcd(StandardStep.Key, ActionTarget.Self, prePull: true).Intent);
        }

        if (context.StepKey is DanceStepOne or DanceStepTwo)
        {
            if (!gauge.IsDancing || DancerPolicy.StepAction(gauge.NextStepActionId) is not { } step)
                return PlanStepResult.Skip;

            return DancerPolicy.Ready(frame, step)
                ? PlanStepResult.Execute(IntentBuild.Gcd(step.Key, ActionTarget.Self, prePull: true).Intent)
                : PlanStepResult.Wait;
        }

        if (context.StepKey == PotionStep)
        {
            if (!SettingQuery.ReadBoolOrDefault(context, DancerSettings.Potion, false)
                || frame.BurstDisabled
                || !TargetQuery.TryAttackTarget(frame, out var target, out _, AttackRange)
                || !BurstPotionGuard.CanUse(frame, Potion.Key, in target, long.MaxValue, long.MaxValue))
            {
                return PlanStepResult.Skip;
            }

            return remaining > PotionLeadMs
                ? PlanStepResult.Wait
                : PlanStepResult.Execute(IntentBuild.Potion(Potion.Key).Intent with { PrePull = true });
        }

        // 归零前完成标准舞步结束或直接起手
        if (!SettingQuery.ReadBoolOrDefault(context, AutoPull, true))
            return PlanStepResult.Skip;

        if (remaining > PullLeadMs)
            return PlanStepResult.Wait;

        if (gauge.IsDancing && gauge.CompletedSteps >= StandardStepsRequired)
        {
            if (!TargetQuery.TryAttackTarget(frame, out _, out _, FinishRadius))
                return PlanStepResult.Skip;

            return DancerPolicy.PickStandardFinish(frame) is { } finish
                ? PlanStepResult.Execute(IntentBuild.Gcd(finish.Key, ActionTarget.Self, prePull: true).Intent)
                : PlanStepResult.Wait;
        }

        if (!gauge.IsDancing && !frame.BurstDisabled && !frame.AoeDisabled
            && TargetQuery.TryAttackTarget(frame, out _, out _, FinishRadius)
            && DancerPolicy.CanStartTechnicalStep(frame))
        {
            return PlanStepResult.Execute(IntentBuild.Gcd(TechnicalStep.Key, ActionTarget.Self, prePull: true).Intent);
        }

        if (!TargetQuery.TryAttackTarget(frame, out _, out var native, AttackRange))
            return PlanStepResult.Skip;

        return DancerPolicy.Ready(frame, Cascade, native)
            ? PlanStepResult.Execute(IntentBuild.Gcd(Cascade.Key, prePull: true).Intent)
            : PlanStepResult.Skip;
    }
}
