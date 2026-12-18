using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Machinist;
using static AEAssist.ACR.MachinistAI.MachinistPolicy;

namespace AEAssist.ACR.MachinistAI;

/// <summary>机工士 oGCD 分层优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class MachinistOgcdRules
{
    private const long DowntimeBarrelMinMs = 6_000;

    private static readonly PriorityPhaseGuard<MachinistContext> CanEvaluateCombat =
        static (in MachinistContext ctx) => ctx.CanEvaluateCombatOgcd;

    private static readonly PriorityPhaseGuard<MachinistContext> CanEvaluateQueen =
        static (in MachinistContext ctx) => ctx.CanEvaluateCombatOgcd && ctx.CanSummon && !ctx.SaveDyingTrash;

    private static readonly PriorityPhaseGuard<MachinistContext> CanEvaluateWildfireAndHypercharge =
        static (in MachinistContext ctx) => ctx.CanEvaluateCombatOgcd && ctx.CanStartHeat;

    private static readonly PriorityPhaseGuard<MachinistContext> CanEvaluateMaxChargePreBarrel =
        static (in MachinistContext ctx) =>
            ctx.CanEvaluateCombatOgcd
            && MachinistTuning.Active.OpenerDcCmPriorityMode >= 1.5
            && !ctx.IsOverheated
            && ctx.FirstReady
            && IsAtMaxCharges(ctx.FirstCharge)
            && ctx.Burst
            && !ctx.SaveDyingTrash
            && ctx.TimelineBurstAllowed
            && ctx.EffectiveRemainingMs >= DowntimeBarrelMinMs
            && !ctx.FreeHeat
            && !ctx.OgcdFullMetal
            && Ready(ctx.Frame, MachinistActions.Barrel);

    private static readonly PriorityPhaseGuard<MachinistContext> CanEvaluateMaxChargePreReassemble =
        static (in MachinistContext ctx) =>
            ctx.CanEvaluateCombatOgcd
            && MachinistTuning.Active.OpenerDcCmPriorityMode >= 0.5
            && !ctx.Coverage.IsPack
            && HasCappedChargeShot(in ctx);

    private static readonly PriorityPhaseGuard<MachinistContext> CanEvaluateReassemble =
        static (in MachinistContext ctx) => ctx.CanEvaluateCombatOgcd && ctx.CanReassemble;

    private static readonly PriorityPhaseGuard<MachinistContext> CanEvaluateChargeShots =
        static (in MachinistContext ctx) => ctx.CanEvaluateCombatOgcd && (ctx.RawFirstReady || ctx.RawSecondReady);

    /// <summary>野火跟进超荷与枪管加热规则表。</summary>
    public static readonly PriorityRule<MachinistContext>[] WildfireFollowupAndBarrelRules =
    [
        new("mch.ogcd.wildfire-hypercharge", WildfireHyperchargeRule),
        new("mch.ogcd.barrel-stabilizer", BarrelStabilizerRule),
    ];

    /// <summary>后式自走人偶与电能防溢出规则表。</summary>
    public static readonly PriorityRule<MachinistContext>[] QueenAndReassembleRules =
    [
        new("mch.ogcd.automaton-queen", AutomatonQueenRule),
        new("mch.ogcd.automaton-queen-overcap", AutomatonQueenOvercapRule),
    ];

    /// <summary>野火与单开超荷规则表。</summary>
    public static readonly PriorityRule<MachinistContext>[] WildfireAndHyperchargeRules =
    [
        new("mch.ogcd.wildfire", WildfireRule),
        new("mch.ogcd.hypercharge", HyperchargeRule),
    ];

    /// <summary>将死与双炎弹充能消耗规则表。</summary>
    public static readonly PriorityRule<MachinistContext>[] CheckmateDoubleCheckRules =
    [
        new("mch.ogcd.gauss-round", GaussRoundRule),
        new("mch.ogcd.ricochet", RicochetRule),
    ];

    /// <summary>自顶向下分阶段求值的 oGCD 优先级阶段表。</summary>
    internal static readonly PriorityPhase<MachinistContext>[] Phases =
    [
        PriorityPhase<MachinistContext>.Rule("mch.ogcd.channel-guard", ChannelGuardRule),
        PriorityPhase<MachinistContext>.Rule("mch.ogcd.wildfire-hypercharge", WildfireHyperchargeRule, CanEvaluateCombat),
        PriorityPhase<MachinistContext>.Rule("mch.ogcd.potion", BurstPotionRule, CanEvaluateCombat),
        PriorityPhase<MachinistContext>.Table(CanEvaluateQueen, QueenAndReassembleRules),
        PriorityPhase<MachinistContext>.Table(CanEvaluateWildfireAndHypercharge, WildfireAndHyperchargeRules),
        PriorityPhase<MachinistContext>.Rule("mch.ogcd.charge-cap-pre-barrel", CappedChargeShotPreBarrelRule, CanEvaluateMaxChargePreBarrel),
        PriorityPhase<MachinistContext>.Rule("mch.ogcd.barrel-stabilizer", BarrelStabilizerRule, CanEvaluateCombat),
        PriorityPhase<MachinistContext>.Rule("mch.ogcd.charge-cap-pre-reassemble", CappedChargeShotRule, CanEvaluateMaxChargePreReassemble),
        PriorityPhase<MachinistContext>.Rule("mch.ogcd.reassemble", ReassembleRule, CanEvaluateReassemble),
        PriorityPhase<MachinistContext>.Table(CanEvaluateChargeShots, CheckmateDoubleCheckRules),
    ];

    /// <summary>按优先级阶段评估机工士 oGCD 动作，并返回命中规则 ID。</summary>
    public static ResolverResult Evaluate(in MachinistContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases<MachinistContext>(Phases, in ctx, out matchedRuleId);

    private static ResolverResult ChannelGuardRule(in MachinistContext ctx) =>
        ChannelGuard.HoldIfChannelingOrStarting(ctx.Frame, ChannelGuard.MachinistFlamethrowerStatus, FlamethrowerKey)
        ?? ResolverResult.NoDecision;

    // 野火一经确认，下一格必须接超荷，不能让刚退场的人偶或其他能力技拆开这对插入；
    // 但爆发关闭时不得借残留野火抢在清层与工具之前，否则会从这条旁路开新一轮过热。
    private static ResolverResult WildfireHyperchargeRule(in MachinistContext ctx) =>
        ctx.Burst && !ctx.SaveDyingTrash && ctx.CanHeat && ctx.WildfireUp
            ? Self(MachinistActions.Hypercharge)
            : ResolverResult.NoDecision;

    private static ResolverResult BarrelStabilizerRule(in MachinistContext ctx) =>
        ctx.Burst && !ctx.SaveDyingTrash
        && ctx.TimelineBurstAllowed && ctx.EffectiveRemainingMs >= DowntimeBarrelMinMs
        && !ctx.FreeHeat && !ctx.OgcdFullMetal && Ready(ctx.Frame, MachinistActions.Barrel)
            ? Self(MachinistActions.Barrel)
            : ResolverResult.NoDecision;

    private static ResolverResult BurstPotionRule(in MachinistContext ctx) =>
        ShouldUseBurstPotion(in ctx)
            ? IntentBuild.Potion(MachinistActions.Potion.Key)
            : ResolverResult.NoDecision;

    private static bool ShouldUseBurstPotion(in MachinistContext ctx)
    {
        if (!ctx.Burst || ctx.SaveDyingTrash || !ctx.TimelineBurstAllowed
            || !SettingQuery.ReadBoolOrDefault(ctx.CallbackContext, MachinistSettings.Potion, false))
        {
            return false;
        }

        var support = ctx.SupportWindow;
        if (support.WaitingForDriftedBuff)
            return false;

        var inBurstWindow = ctx.WildfireReady
            || ctx.WildfireUp
            || ctx.OgcdFullMetal
            || support.InSupportWindow
            || (support.HasPartyCoordination && support.TimeToNextSupportMs is >= 0 and <= 5_000)
            || (!support.HasPartyCoordination
                && (ctx.BurstClock.ObservedBurstCount == 0
                    || ctx.BurstClock.IsWithinBurstWindow(22_000, preStartMs: 2_500)));
        if (!inBurstWindow)
            return false;

        var target = ctx.Attack.Target;
        return BurstPotionGuard.CanUse(ctx.Frame, MachinistActions.Potion.Key, in target, ctx.FightRemainingMs, ctx.NextDowntimeInMs);
    }

    private static ResolverResult AutomatonQueenRule(in MachinistContext ctx) =>
        ctx.QueenDispatch.SummonNow
            ? Self(MachinistActions.Robot)
            : ResolverResult.NoDecision;

    private static ResolverResult AutomatonQueenOvercapRule(in MachinistContext ctx) =>
        ctx.QueenDispatch.PreventBatteryOvercap
        && ctx.Gauge.Battery + BatteryGain(ctx.NextGcd) > MachinistJobFacts.GaugeMax
            ? Self(MachinistActions.Robot)
            : ResolverResult.NoDecision;

    // 野火可把一层钻头留作第六发，但不能把空气锚、飞锯和掘地预备压到过热之后。
    private static ResolverResult WildfireRule(in MachinistContext ctx) =>
        ctx.PairWithWildfire && !ctx.ComboDuringHeat
        && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, MachinistActions.Wildfire.Key, 1_500)
        && !FixedToolReadyBy(ctx.Frame, ctx.Attack.NativeTarget, ctx.Coverage.IsPack, ctx.HeatDeadlineMs)
            ? IntentBuild.Ogcd(MachinistActions.Wildfire.Key)
            : ResolverResult.NoDecision;

    private static ResolverResult HyperchargeRule(in MachinistContext ctx)
    {
        if (!ctx.StandaloneHeat || IsTool(ctx.NextGcd) || ctx.ComboDuringHeat || ctx.NeedsChargeDrain)
            return ResolverResult.NoDecision;

        var nextHeatGcd = PickOverheatGcd(in ctx, ctx.OgcdNextGcdMs);
        if (nextHeatGcd is not null && PickTool(in ctx, ctx.HeatDeadlineMs, reassembled: false) is not null)
            return ResolverResult.NoDecision;

        return Self(MachinistActions.Hypercharge);
    }

    private static ResolverResult ReassembleRule(in MachinistContext ctx)
    {
        if ((ctx.Coverage.IsPack && ctx.OgcdFullMetal) || !ReassembleTargetReady(in ctx, ctx.NextGcd))
            return ResolverResult.NoDecision;

        var nextGcd = ctx.NextGcd;
        var support = ctx.SupportWindow;
        if (IsTool(nextGcd) && !support.InSupportWindow && support.HasPartyCoordination)
        {
            var mini = MachinistMicroRollout.FromContext(in ctx, nextGcd, support);
            if (MachinistMicroRollout.ShouldDeferReassembleForSupport(in mini, nextGcdIsPreSupportTool: true))
                return ResolverResult.NoDecision;
        }

        return Self(MachinistActions.Reassemble);
    }

    private static ResolverResult CappedChargeShotPreBarrelRule(in MachinistContext ctx) =>
        IntentBuild.Ogcd(MachinistActions.Gauss.Key);

    private static ResolverResult CappedChargeShotRule(in MachinistContext ctx)
    {
        var firstCapped = ctx.FirstReady && IsAtMaxCharges(ctx.FirstCharge);
        var secondCapped = ctx.SecondReady && IsAtMaxCharges(ctx.SecondCharge);
        if (!firstCapped && !secondCapped)
            return ResolverResult.NoDecision;

        if (firstCapped && (!secondCapped || CompareCharge(ctx.FirstCharge!.Value, ctx.SecondCharge!.Value) >= 0))
            return IntentBuild.Ogcd(MachinistActions.Gauss.Key);

        return IntentBuild.Ogcd(MachinistActions.Ricochet.Key);
    }

    private static bool HasCappedChargeShot(in MachinistContext ctx) =>
        (ctx.FirstReady && IsAtMaxCharges(ctx.FirstCharge))
        || (ctx.SecondReady && IsAtMaxCharges(ctx.SecondCharge));

    private static bool IsAtMaxCharges(ActionStateSnapshot? state) =>
        state is { CurrentCharges: { } ch, MaximumCharges: { } max } && ch >= max;

    private static ResolverResult GaussRoundRule(in MachinistContext ctx)
    {
        if (!ctx.FirstReady)
            return ResolverResult.NoDecision;

        if (!ctx.SecondReady)
            return IntentBuild.Ogcd(MachinistActions.Gauss.Key);

        var first = ctx.FirstCharge!.Value;
        var second = ctx.SecondCharge!.Value;
        return CompareCharge(in first, in second) >= 0
            ? IntentBuild.Ogcd(MachinistActions.Gauss.Key)
            : ResolverResult.NoDecision;
    }

    private static ResolverResult RicochetRule(in MachinistContext ctx) =>
        ctx.SecondReady
            ? IntentBuild.Ogcd(MachinistActions.Ricochet.Key)
            : ResolverResult.NoDecision;
}
