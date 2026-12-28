using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Machinist;
using static AEAssist.ACR.MachinistAI.MachinistPolicy;

namespace AEAssist.ACR.MachinistAI;

/// <summary>机工士 oGCD 分层优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class MachinistOgcdRules
{
    internal const string WildfireWaitRuleId = "mch.ogcd.wildfire-wait";
    private const long DowntimeBarrelMinMs = 6_000;

    private static readonly PriorityPhaseGuard<MachinistContext> CanEvaluateCombat =
        static (in MachinistContext ctx) => ctx.CanEvaluateCombatOgcd;

    private static readonly PriorityPhaseGuard<MachinistContext> CanEvaluateQueen =
        static (in MachinistContext ctx) => ctx.CanEvaluateCombatOgcd && ctx.CanSummon && !ctx.SaveDyingTrash;

    private static readonly PriorityPhaseGuard<MachinistContext> CanEvaluateWildfire =
        static (in MachinistContext ctx) => ctx.CanEvaluateCombatOgcd && ctx.CanSubmitWildfire;

    private static readonly PriorityPhaseGuard<MachinistContext> CanEvaluateMaxChargePreBarrel =
        static (in MachinistContext ctx) =>
            ctx.CanEvaluateCombatOgcd
            && MachinistTuning.Active.OpenerDcCmPriorityMode >= 1.5
            && !ctx.IsOverheated
            && ctx.FirstReady
            && IsAtMaxCharges(ctx.FirstCharge)
            && CanUseBarrel(in ctx);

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

    /// <summary>枪管加热与常规自走人偶规则表。</summary>
    public static readonly PriorityRule<MachinistContext>[] BarrelAndQueenRules =
    [
        new("mch.ogcd.barrel-stabilizer", BarrelStabilizerRule),
        new("mch.ogcd.automaton-queen", AutomatonQueenRule),
    ];

    /// <summary>按顺序尝试清层、等待第二插、施放野火，五步清层模拟只在第一条规则执行。</summary>
    private static readonly PriorityRule<MachinistContext>[] WildfireRules =
    [
        new("mch.ogcd.wildfire-prepare-charge", WildfirePrepareChargeRule),
        new(WildfireWaitRuleId, WildfireWaitRule),
        new("mch.ogcd.wildfire", WildfireRule),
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
        // 即使电量将溢出，也不能挤掉最后一次能完整结算的野火。
        PriorityPhase<MachinistContext>.Rule("mch.ogcd.wildfire-last-weave", LastWildfireRule, CanEvaluateCombat),
        PriorityPhase<MachinistContext>.Rule(WildfireWaitRuleId, static (in MachinistContext ctx) =>
            ctx.WaitForWildfireWeave ? ResolverResult.StopLane : ResolverResult.NoDecision, CanEvaluateCombat),
        PriorityPhase<MachinistContext>.Rule("mch.ogcd.queen-overdrive", QueenOverdriveRule, CanEvaluateCombat),
        // 即将溢电或只剩最后一次完整收尾机会时优先召唤，避免爆发药或枪管加热占掉最后一次插入。
        PriorityPhase<MachinistContext>.Rule("mch.ogcd.automaton-queen-priority", PriorityQueenRule, CanEvaluateQueen),
        PriorityPhase<MachinistContext>.Rule("mch.ogcd.potion", BurstPotionRule, CanEvaluateCombat),
        PriorityPhase<MachinistContext>.Rule("mch.ogcd.charge-cap-pre-barrel", CappedChargeShotPreBarrelRule, CanEvaluateMaxChargePreBarrel),
        PriorityPhase<MachinistContext>.Table(CanEvaluateCombat, BarrelAndQueenRules),
        PriorityPhase<MachinistContext>.Table(CanEvaluateWildfire, WildfireRules),
        PriorityPhase<MachinistContext>.Rule("mch.ogcd.hypercharge", HyperchargeRule, CanEvaluateCombat),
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

    // 每次野火仅开放一次优先配对超荷，不能让刚退场的人偶或其他能力技拆开这对插入；
    // 配对完成后或爆发关闭时，残留野火不再绕过工具、连击与清层检查。
    private static ResolverResult WildfireHyperchargeRule(in MachinistContext ctx) =>
        ctx.Burst && !ctx.SaveDyingTrash && ctx.CanHeat && ctx.WildfirePairReady
            ? Self(MachinistActions.Hypercharge)
            : ResolverResult.NoDecision;

    private static ResolverResult LastWildfireRule(in MachinistContext ctx) =>
        ctx.LastWildfireWeave ? WildfireRule(in ctx) : ResolverResult.NoDecision;

    private static ResolverResult QueenOverdriveRule(in MachinistContext ctx) =>
        MachinistOverdrive.ShouldUse(in ctx)
            ? IntentBuild.Ogcd(MachinistOverdrive.Key, target: ActionTarget.ForObjectId(ctx.Attack.Target.ObjectId))
            : ResolverResult.NoDecision;

    private static bool CanUseBarrel(in MachinistContext ctx) =>
        ctx.Burst && !ctx.SaveDyingTrash
        && ctx.TimelineBurstAllowed && ctx.UptimeRemainingMs >= DowntimeBarrelMinMs
        && !ctx.FreeHeat && !ctx.OgcdFullMetal && Ready(ctx.Frame, MachinistActions.Barrel)
        && !ctx.DeferOnTransientPack(DowntimeBarrelMinMs)
        && !MachinistBarrelPlanner.ShouldDelay(in ctx, DowntimeBarrelMinMs)
        && !ctx.SetupWouldBlockWildfire;

    private static ResolverResult BarrelStabilizerRule(in MachinistContext ctx) =>
        CanUseBarrel(in ctx)
            ? Self(MachinistActions.Barrel)
            : ResolverResult.NoDecision;

    private static ResolverResult BurstPotionRule(in MachinistContext ctx) =>
        ctx.WillUseBurstPotion
            ? IntentBuild.Potion(MachinistActions.Potion.Key)
            : ResolverResult.NoDecision;


    private static ResolverResult AutomatonQueenRule(in MachinistContext ctx) =>
        ctx.CanSummon && !ctx.SaveDyingTrash && ctx.QueenDispatch.SummonNow
            // 紧急召唤已有独立优先级。普通召唤不能拿走当前野火最后一个可用的晚插位。
            && (ctx.HasSecondWeave || !ctx.CanSubmitWildfire)
            ? Self(MachinistActions.Robot)
            : ResolverResult.NoDecision;

    private static ResolverResult PriorityQueenRule(in MachinistContext ctx) =>
        ctx.QueenDispatch.PrioritizeSummon
            ? Self(MachinistActions.Robot)
            : ResolverResult.NoDecision;

    private static ResolverResult WildfirePrepareChargeRule(in MachinistContext ctx) =>
        ctx.PrepareChargeShot is { } shot
            ? IntentBuild.Ogcd(shot.Key)
            : ResolverResult.NoDecision;

    private static ResolverResult WildfireWaitRule(in MachinistContext ctx) =>
        ShouldWaitForWildfirePair(in ctx, ctx.Tracker.SampleGapMs)
            ? ResolverResult.StopLane
            : ResolverResult.NoDecision;

    private static ResolverResult WildfireRule(in MachinistContext ctx) =>
        IntentBuild.Ogcd(MachinistActions.Wildfire.Key);

    private static ResolverResult HyperchargeRule(in MachinistContext ctx) =>
        ctx.CanStandaloneHeatNow && !ctx.NeedsChargeDrain
            ? Self(MachinistActions.Hypercharge)
            : ResolverResult.NoDecision;

    private static ResolverResult ReassembleRule(in MachinistContext ctx)
    {
        var nextGcd = ctx.NextGcd;
        if ((ctx.Coverage.IsPack && ctx.OgcdFullMetal) || !ReassembleTargetReady(in ctx, nextGcd)
            || !ctx.CanSpendReassemble || ctx.SetupWouldBlockWildfire)
            return ResolverResult.NoDecision;

        // 2+ 目标下若下一发是单体空气锚／钻头，且整备未满层也不会在飞锯／掘地前溢出，则留给顺劈工具技（+257p/+515p）。
        if (!ctx.Frame.AoeDisabled
            && (nextGcd == MachinistActions.Anchor || nextGcd == MachinistActions.Drill)
            && ctx.Attack.Level >= MachinistJobFacts.ChainSawLevel)
        {
            var target = ctx.Attack.Target;
            var hasMultiTargetCleave = ctx.Coverage.IsPack
                || ctx.Policy.CountCircleHits(ctx.Frame, in target, ctx.IsPreview) >= 2
                || CountChainSawLineHits(ctx.Frame, in target) >= 2;
            if (hasMultiTargetCleave)
            {
                var reassembleState = FrameQuery.Action(ctx.Frame, MachinistActions.Reassemble.Key);
                var notCapped = reassembleState is not { CurrentCharges: >= 2 };
                if (notCapped)
                {
                    var excavatorReady = HasSelfStatus(ctx.Frame, MachinistJobFacts.ExcavatorReady, ctx.OgcdNextGcdMs);
                    var chainSawCd = FrameQuery.Action(ctx.Frame, MachinistActions.ChainSaw.Key)?.CooldownRemainingMs ?? long.MaxValue;
                    var aoeToolWaitMs = excavatorReady ? ctx.NormalGcdMs : chainSawCd;
                    var nextReassembleMs = reassembleState is { MaximumCharges: >= 2 } r
                        ? (r.NextChargeRemainingMs ?? long.MaxValue)
                        : long.MaxValue;
                    if (aoeToolWaitMs <= 15_000
                        && aoeToolWaitMs + ctx.NormalGcdMs < nextReassembleMs
                        && aoeToolWaitMs + ctx.NormalGcdMs < ctx.UptimeRemainingMs)
                    {
                        return ResolverResult.NoDecision;
                    }
                }
            }
        }

        var support = ctx.SupportWindow;
        if (IsTool(nextGcd) && !support.InSupportWindow && support.HasPartyCoordination)
        {
            var mini = MachinistMicroRollout.FromContext(in ctx, nextGcd, support);
            // 满层整备能随飞锯进团辅时提前插入，避免拖到下一件工具才开始回转。
            var sawInSupport = nextGcd == MachinistActions.ChainSaw && mini.ReassembleCharges >= 2
                && ctx.OgcdNextGcdMs >= support.TimeToNextSupportMs;
            if (MachinistMicroRollout.ShouldDeferReassembleForSupport(in mini,
                    nextGcdIsPreSupportTool: !sawInSupport))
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
