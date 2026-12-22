using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Summoner.SummonerActions;
using static AEAssist4.Jobs.Summoner.SummonerJobFacts;

namespace AEAssist.ACR.SummonerAI;

/// <summary>长倒计时补齐宝石兽同行，并在倒计时结束前按实际咏唱时间预读毁灭系起手。</summary>
internal static class SummonerOpener
{
    internal const string AutoPull = "countdown-pull";
    private const string EnsureCarbuncle = "summon-carbuncle";
    private const string PullWithRuin = "ruin-pull";
    private const int CarbuncleLeadMs = 4500;
    private const int PullLeadMs = 1750;

    public static PlanDefinition Build() => PlanDefinition.Create(
            "summoner-countdown", PlanKind.Opener, PlanActivationPolicy.Countdown)
        .WithSteps([
            new(EnsureCarbuncle, CountdownOffsetMs: CarbuncleLeadMs),
            new(PullWithRuin, CountdownOffsetMs: PullLeadMs)
        ]).WithCallback(Advance);

    private static PlanStepResult Advance(ICombatFrame frame, IPlanContext context)
    {
        if (!SummonerPolicy.TryState(frame, out _, out var gauge)
            || frame.Encounter.InCombat == true || FrameQuery.IsCurrentTargetInCombat(frame))
            return PlanStepResult.Complete;

        var remaining = frame.Encounter.CountdownRemainingMs ?? frame.ExecutionWindow.PrePullOpenMs;
        if (context.StepKey == EnsureCarbuncle)
        {
            if (gauge.HasCarbuncle || gauge.SummonRemainingMs > 0
                || frame.Player.IsMoving == true || frame.Player.IsCasting == true
                || FrameQuery.CannotHardcast(frame)
                || !SummonerPolicy.Ready(frame, SummonCarbuncle))
                return PlanStepResult.Skip;
            return PlanStepResult.Execute(IntentBuild.Gcd(SummonCarbuncle.Key, ActionTarget.Self, prePull: true).Intent);
        }

        if (!SettingQuery.ReadBoolOrDefault(context, AutoPull, true)
            || frame.Player.IsMoving == true || frame.Player.IsCasting == true
            || FrameQuery.CannotHardcast(frame)
            || !TargetQuery.TryAttackTarget(frame, out _, out var target, AttackRange)
            || !ActionReadyQuery.TryReadyResolved(FrameQuery.Action(frame, Ruin.Key), Ruin, frame.AoeDisabled, out _)
            || !ActionReadyQuery.AcceptsNativeTarget(FrameQuery.Action(frame, Ruin.Key), target))
            return PlanStepResult.Skip;

        var castMs = FrameQuery.Action(frame, Ruin.Key)?.CastTimeMs ?? NormalCastMs;
        var lead = Math.Min(PullLeadMs, castMs + (frame.ExecutionWindow.EstimatedLatencyMs ?? 0));
        if (remaining > lead)
            return PlanStepResult.Wait;
        return PlanStepResult.Execute(IntentBuild.Gcd(Ruin.Key, prePull: true).Intent);
    }
}
