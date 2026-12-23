using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.BlackMage.BlackMageActions;
using static AEAssist4.Jobs.BlackMage.BlackMageJobFacts;

namespace AEAssist.ACR.BlackMageAI;

/// <summary>倒计时开怪预读：按实际咏唱时间在开怪前预读爆炎（低等级回退火炎/冰结）。</summary>
internal static class BlackMageOpener
{
    private const string PrecastPull = "01.fire-iii";
    private const int PullLeadMs = 3600;

    public static PlanDefinition Build() => PlanDefinition.Create(
            "blackmage-countdown", PlanKind.Opener, PlanActivationPolicy.Countdown)
        .WithSteps([new(PrecastPull, CountdownOffsetMs: PullLeadMs)])
        .WithCallback(Advance);

    private static PlanStepResult Advance(ICombatFrame frame, IPlanContext context)
    {
        if (!BlackMagePolicy.TryState(frame, out var level, out _)
            || frame.Encounter.InCombat == true || FrameQuery.IsCurrentTargetInCombat(frame))
            return PlanStepResult.Complete;

        var mob = frame.WorldHints.CasterMobility;
        var cannotHardcast = mob.IsAvailable
            ? (frame.HoldCasts || mob.Regime is CasterMovementRegime.PlannedInstant or CasterMovementRegime.EmergencyBreak)
            : FrameQuery.CannotHardcast(frame);
        if (frame.Player.IsMoving == true || frame.Player.IsCasting == true
            || cannotHardcast
            || !TargetQuery.TryAttackTarget(frame, out _, out var target, AttackRange))
            return PlanStepResult.Skip;

        var pullSpell = level >= FireIIILevel ? FireIII : level >= FireLevel ? Fire : Blizzard;
        if (!BlackMagePolicy.Ready(frame, pullSpell, target))
            return PlanStepResult.Skip;

        var remaining = frame.Encounter.CountdownRemainingMs ?? frame.ExecutionWindow.PrePullOpenMs;
        var castMs = FrameQuery.Action(frame, pullSpell.Key)?.CastTimeMs ?? (level >= FireIIILevel ? 3500L : 2000L);
        var lead = Math.Min(PullLeadMs, castMs + (frame.ExecutionWindow.EstimatedLatencyMs ?? 0));
        if (remaining > lead)
            return PlanStepResult.Wait;

        return PlanStepResult.Execute(IntentBuild.Gcd(pullSpell.Key, prePull: true).Intent);
    }
}
