using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.BeastmasterAI.BeastmasterPolicy;
using static AEAssist4.Jobs.Beastmaster.BeastmasterActions;
using static AEAssist4.Jobs.Beastmaster.BeastmasterJobFacts;

namespace AEAssist.ACR.BeastmasterAI;

/// <summary>驯兽师 oGCD 分层模态纯优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class BeastmasterOgcdRules
{
    private const long ProcMarginMs = 250;

    private static readonly PriorityRule<BeastmasterOgcdContext>[] BurstAndResourceRules =
    [
        new("bst.ogcd.signature-move", SignatureMoveRule),
        new("bst.ogcd.potion", PotionRule),
        new("bst.ogcd.cheering", CheeringRule),
        new("bst.ogcd.encouragement", EncouragementRule),
    ];

    private static readonly PriorityRule<BeastmasterOgcdContext>[] KinshipOffensiveRules =
    [
        new("bst.ogcd.borrow", BorrowRule),
        new("bst.ogcd.release", ReleaseRule),
    ];

    private static readonly PriorityRule<BeastmasterOgcdContext>[] HostileFinisherRules =
    [
        new("bst.ogcd.shield-bash", ShieldBashRule),
        new("bst.ogcd.final-sting", FinalStingRule),
    ];

    private static readonly PriorityPhase<BeastmasterOgcdContext>[] CombatPhases =
    [
        // 自保借用不因四人本残血留爆发开关而跳过，仅受自动减伤开关门控。
        PriorityPhase<BeastmasterOgcdContext>.Rule(
            "bst.ogcd.personal-defense",
            PersonalDefenseRule,
            static (in BeastmasterOgcdContext ctx) => ctx.Frame.AutoMitigationEnabled),
        PriorityPhase<BeastmasterOgcdContext>.Table(
            static (in BeastmasterOgcdContext ctx) => !ctx.PackDying,
            BurstAndResourceRules),
        // 防御向同调借用在残血小怪波次仍可执行，维持在释放与进攻向借用之前。
        PriorityPhase<BeastmasterOgcdContext>.Rule(
            "bst.ogcd.defensive-borrow",
            DefensiveBorrowRule,
            static (in BeastmasterOgcdContext ctx) => ctx.Frame.AutoMitigationEnabled && ctx.CanSpendKinship),
        PriorityPhase<BeastmasterOgcdContext>.Table(
            static (in BeastmasterOgcdContext ctx) => ctx.CanSpendKinship && !ctx.PackDying,
            KinshipOffensiveRules),
        PriorityPhase<BeastmasterOgcdContext>.Table(
            static (in BeastmasterOgcdContext ctx) => !ctx.PackDying && ctx.CanTargetHostileOgcd,
            HostileFinisherRules),
    ];

    private static readonly PriorityPhase<BeastmasterOgcdContext>[] Phases =
    [
        PriorityPhase<BeastmasterOgcdContext>.SubChain(
            static (in BeastmasterOgcdContext ctx) => ctx.IsActiveLevel && ctx.Frame.Encounter.InCombat == true,
            static (in BeastmasterOgcdContext ctx, out string? ruleId) =>
                PriorityChain.EvaluatePhases(CombatPhases, in ctx, out ruleId)),
    ];

    /// <summary>按分层模态优先级链评估驯兽师 oGCD 动作，并返回命中规则 ID。</summary>
    public static ResolverResult Evaluate(in BeastmasterOgcdContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases(Phases, in ctx, out matchedRuleId);

    private static ResolverResult PersonalDefenseRule(in BeastmasterOgcdContext ctx) =>
        BeastmasterDefense.Personal(ctx.Frame) is { } defense
            ? defense
            : ResolverResult.NoDecision;

    private static ResolverResult SignatureMoveRule(in BeastmasterOgcdContext ctx) =>
        ctx.HasFamiliar
        && ctx.Gauge is { PetTpGauge: >= PetTpCost }
        && ctx.CanTargetHostileOgcd
        && ctx.Target is { } target
        && ReadyOnTarget(
            ctx.Frame,
            SignatureMove,
            target,
            FrameQuery.HitboxDistanceYalms(ctx.Frame.Player, target) is { } sigDist && sigDist <= SignatureMoveRange - ctx.RangeMargin)
            ? IntentBuild.Ogcd(SignatureMove.Key, target: ActionTarget.ForObjectId(target.ObjectId))
            : ResolverResult.NoDecision;

    private static ResolverResult PotionRule(in BeastmasterOgcdContext ctx)
    {
        if (!ctx.Frame.AutoPotionEnabled
            || ctx.Target is not { } target)
        {
            return ResolverResult.NoDecision;
        }

        var withinMelee = FrameQuery.HitboxDistanceYalms(ctx.Frame.Player, target) is <= MeleeRange;
        if (!CanReach(ctx.Frame, Smash, target, withinMelee))
            return ResolverResult.NoDecision;

        var raid = ctx.Raid;
        return (raid.RemainingMs > ProcMarginMs || (!raid.IsTimelineForbidden && !raid.HasOpenedBurst) || raid.IsWithinBurstWindow(22_000, preStartMs: 2_500))
            && BurstPotionGuard.CanUse(ctx.Frame, Potion.Key, in target, ctx.FightRemainingMs, ctx.DowntimeInMs)
            ? IntentBuild.Potion(Potion.Key)
            : ResolverResult.NoDecision;
    }

    private static ResolverResult CheeringRule(in BeastmasterOgcdContext ctx)
    {
        if (!ctx.HasFamiliar || !Ready(ctx.Frame, Cheering))
            return ResolverResult.NoDecision;

        var natural = ctx.Gauge?.NaturalInstinct ?? 0;
        var petTp = ctx.Gauge?.PetTpGauge ?? 0;
        var gain = CheeringBasePetTp + natural * CheeringPerStackPetTp;
        var shouldCheer = petTp < PetTpCost && (ctx.DumpBeforeFightEnd
            ? petTp + gain >= PetTpCost
            : natural > 0 && petTp + gain <= PetTpCap);
        return shouldCheer ? SelfOgcd(Cheering) : ResolverResult.NoDecision;
    }

    private static ResolverResult EncouragementRule(in BeastmasterOgcdContext ctx)
    {
        if (!Ready(ctx.Frame, Encouragement))
            return ResolverResult.NoDecision;

        var mastered = ctx.Gauge?.MasteredInstinct ?? 0;
        var tp = ctx.Gauge?.TpGauge ?? 0;
        // 50 级攒三层回满，或用已有层数正好补到强化斧。终战前优先凑够一次出手。
        var gain = EncouragementBaseTp + mastered * EncouragementPerStackTp;
        var shouldEncourage = tp < TpCost && (ctx.DumpBeforeFightEnd
            ? tp + gain >= TpCost
            : mastered > 0 && (ctx.Level < MaxLevel || tp + gain >= TpCap));
        return shouldEncourage ? SelfOgcd(Encouragement) : ResolverResult.NoDecision;
    }

    private static ResolverResult DefensiveBorrowRule(in BeastmasterOgcdContext ctx) =>
        BeastmasterDefense.NeedsDefensiveBorrow(ctx.Frame)
        && BeastmasterDefense.IsDefensiveHornConfigured(ctx.Frame)
        && Ready(ctx.Frame, Borrow)
            ? SelfOgcd(Borrow, allowIdle: true)
            : ResolverResult.NoDecision;

    private static ResolverResult ReleaseRule(in BeastmasterOgcdContext ctx) =>
        !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Borrow.Key, 1_500)
        && Ready(ctx.Frame, Release)
            ? SelfOgcd(Release)
            : ResolverResult.NoDecision;

    private static ResolverResult BorrowRule(in BeastmasterOgcdContext ctx) =>
        !BeastmasterDefense.HasAnyBorrowedInstinct(ctx.Frame)
        && Ready(ctx.Frame, Borrow)
            ? SelfOgcd(Borrow, allowIdle: true)
            : ResolverResult.NoDecision;

    private static ResolverResult ShieldBashRule(in BeastmasterOgcdContext ctx)
    {
        if (ctx.Frame.WorldHints.IsDashSafe == false
            || ctx.Frame.WorldHints.ImminentSpecialMode == WorldSpecialMode.NoMovement)
            return ResolverResult.NoDecision;

        if (ctx.Target is not { } target)
            return ResolverResult.NoDecision;

        var dist = FrameQuery.HitboxDistanceYalms(ctx.Frame.Player, target);
        if (!DamageDashRangeGuard.Allows(ctx.Frame, dist)
            || !ReadyOnTarget(ctx.Frame, ShieldBash, target, dist is { } bashDist && bashDist <= ShieldBashRange - ctx.RangeMargin))
            return ResolverResult.NoDecision;

        if (dist is > MeleeRange || ctx.DumpBeforeFightEnd || NearbyTargets(ctx.Frame, target) >= 2)
            return IntentBuild.Ogcd(ShieldBash.Key, target: ActionTarget.ForObjectId(target.ObjectId));

        var raid = ctx.Raid;
        return raid.RemainingMs > ProcMarginMs || !raid.ExpectedSoon(ctx.GcdMs)
            ? IntentBuild.Ogcd(ShieldBash.Key, target: ActionTarget.ForObjectId(target.ObjectId))
            : ResolverResult.NoDecision;
    }

    private static ResolverResult FinalStingRule(in BeastmasterOgcdContext ctx) =>
        ctx.HasFamiliar
        && SettingQuery.ReadBoolOrDefault(ctx.ResolverContext, BeastmasterSettings.UseFinalSting, false)
        && ctx.FightRemainingMs <= 2 * ctx.GcdMs
        && ctx.Target is { } target
        && ReadyOnTarget(
            ctx.Frame,
            FinalSting,
            target,
            FrameQuery.HitboxDistanceYalms(ctx.Frame.Player, target) is { } stingDist && stingDist <= FinalStingRange - ctx.RangeMargin)
            ? IntentBuild.Ogcd(FinalSting.Key, target: ActionTarget.ForObjectId(target.ObjectId))
            : ResolverResult.NoDecision;
}
