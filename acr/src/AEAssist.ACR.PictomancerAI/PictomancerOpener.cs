using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Pictomancer.PictomancerActions;
using static AEAssist4.Jobs.Pictomancer.PictomancerJobFacts;

namespace AEAssist.ACR.PictomancerAI;

/// <summary>长倒计时补齐空画布，按实际咏唱时间预读彩虹点滴。</summary>
internal static class PictomancerOpener
{
    internal const string AutoPull = "countdown-pull";
    private const string PaintCreature = "paint-creature";
    private const string PaintWeapon = "paint-weapon";
    private const string PaintLandscape = "paint-landscape";
    private const string PullWithRainbow = "rainbow-pull";
    private const int PullLeadMs = 4100;
    private const int PaintLeadStepMs = PrecombatMotifRecastMs + 250;

    public static PlanDefinition Build() => PlanDefinition.Create(
            "pictomancer-countdown", PlanKind.Opener, PlanActivationPolicy.Countdown)
        .WithSteps([
            new(PaintCreature, CountdownOffsetMs: PullLeadMs + 3 * PaintLeadStepMs),
            new(PaintWeapon, CountdownOffsetMs: PullLeadMs + 2 * PaintLeadStepMs),
            new(PaintLandscape, CountdownOffsetMs: PullLeadMs + PaintLeadStepMs),
            new(PullWithRainbow, CountdownOffsetMs: PullLeadMs)
        ]).WithCallback(Advance);

    private static PlanStepResult Advance(ICombatFrame frame, IPlanContext context)
    {
        if (!PictomancerPolicy.TryState(frame, out var level, out var gauge)
            || frame.Encounter.InCombat == true || FrameQuery.IsCurrentTargetInCombat(frame))
            return PlanStepResult.Complete;

        var remaining = frame.Encounter.CountdownRemainingMs ?? frame.ExecutionWindow.PrePullOpenMs;
        if (context.StepKey == PullWithRainbow)
        {
            if (!PictomancerPolicy.ReadBoolSetting(context, AutoPull)
                || frame.Player.IsMoving == true || frame.Player.IsCasting == true
                || FrameQuery.CannotHardcast(frame)
                || !TargetQuery.TryAttackTarget(frame, out _, out var target, AttackRange)
                || !PictomancerPolicy.Ready(frame, Rainbow, target)
                || FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, RainbowReady) > 0
                || FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, Swift) > 0)
                return PlanStepResult.Skip;
            // 以帧上实际读条长度及可观测延迟校准触发点，命中延迟留给游戏结算。
            var castMs = FrameQuery.Action(frame, Rainbow.Key)?.CastTimeMs ?? 4000;
            var lead = Math.Min(PullLeadMs, castMs + (frame.ExecutionWindow.EstimatedLatencyMs ?? 0));
            if (remaining > lead)
                return PlanStepResult.Wait;
            return PlanStepResult.Execute(IntentBuild.Gcd(Rainbow.Key, prePull: true).Intent);
        }

        if (frame.Encounter.DutyState == DutyState.Complete
            || frame.Encounter.IsBetweenAreas == true
            || !PictomancerPolicy.ReadBoolSetting(context, PictomancerSettings.AutoPaint))
            return PlanStepResult.Skip;

        var motif = context.StepKey switch
        {
            PaintCreature => PictomancerPolicy.CreatureMotif(gauge, level),
            PaintWeapon when (gauge.CanvasFlags & PictomancerCanvasFlags.Weapon) == 0 => HammerMotif,
            PaintLandscape when !frame.BurstDisabled && (gauge.CanvasFlags & PictomancerCanvasFlags.Landscape) == 0
                => StarrySkyMotif,
            _ => (ActionCatalogEntry?)null
        };
        if (motif is not { } paint || remaining < PullLeadMs + PaintLeadStepMs - 200
            || !PictomancerPolicy.Ready(frame, paint))
            return PlanStepResult.Skip;
        return PlanStepResult.Execute(IntentBuild.Gcd(paint.Key, ActionTarget.Self, prePull: true).Intent);
    }
}
