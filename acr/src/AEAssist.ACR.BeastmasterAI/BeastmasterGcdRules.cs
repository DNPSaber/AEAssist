using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.BeastmasterAI.BeastmasterPolicy;
using static AEAssist4.Jobs.Beastmaster.BeastmasterActions;
using static AEAssist4.Jobs.Beastmaster.BeastmasterJobFacts;

namespace AEAssist.ACR.BeastmasterAI;

/// <summary>驯兽师 GCD 分层模态纯优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class BeastmasterGcdRules
{
    private static readonly PriorityRule<BeastmasterGcdContext>[] TacticalGcdRules =
    [
        new("bst.gcd.capture", CaptureRule),
        new("bst.gcd.instinctual-axe", InstinctualAxeRule),
        new("bst.gcd.auto-beast-tech", AutoBeastTechRule),
    ];

    private static readonly PriorityRule<BeastmasterGcdContext>[] ComboGcdRules =
    [
        new("bst.gcd.shield-splitter", ShieldSplitterRule),
        new("bst.gcd.bite", BiteRule),
        new("bst.gcd.smash", SmashRule),
        new("bst.gcd.ranged-beast-tech", RangedBeastTechRule),
    ];

    private static readonly PriorityPhase<BeastmasterGcdContext>[] AttackPhases =
    [
        PriorityPhase<BeastmasterGcdContext>.Table(
            static (in BeastmasterGcdContext ctx) => !ctx.Frame.IsProactiveAttack,
            TacticalGcdRules),
        PriorityPhase<BeastmasterGcdContext>.Table(null, ComboGcdRules),
    ];

    private static readonly PriorityPhase<BeastmasterGcdContext>[] ActivePhases =
    [
        PriorityPhase<BeastmasterGcdContext>.Rule(
            "bst.gcd.defensive-beast-tech",
            DefensiveBeastTechRule,
            static (in BeastmasterGcdContext ctx) => ctx.Frame.AutoMitigationEnabled && ctx.Level >= BeastTechLevel),
        PriorityPhase<BeastmasterGcdContext>.SubChain(
            static (in BeastmasterGcdContext ctx) => ctx.CanAttack,
            static (in BeastmasterGcdContext ctx, out string? ruleId) =>
                PriorityChain.EvaluatePhases(AttackPhases, in ctx, out ruleId)),
    ];

    private static readonly PriorityPhase<BeastmasterGcdContext>[] Phases =
    [
        PriorityPhase<BeastmasterGcdContext>.SubChain(
            static (in BeastmasterGcdContext ctx) => ctx.IsActiveLevel,
            static (in BeastmasterGcdContext ctx, out string? ruleId) =>
                PriorityChain.EvaluatePhases(ActivePhases, in ctx, out ruleId)),
    ];

    /// <summary>按分层模态优先级链评估驯兽师 GCD 动作，并返回命中规则 ID。</summary>
    public static ResolverResult Evaluate(in BeastmasterGcdContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases(Phases, in ctx, out matchedRuleId);

    private static ResolverResult DefensiveBeastTechRule(in BeastmasterGcdContext ctx) =>
        ctx.Defense.ShouldUseBeastTech(ctx.Frame) && Ready(ctx.Frame, BeastTech)
            ? IntentBuild.Gcd(BeastTech.Key, ActionTarget.Self)
            : ResolverResult.NoDecision;

    private static ResolverResult CaptureRule(in BeastmasterGcdContext ctx)
    {
        if (!SettingQuery.ReadBoolOrDefault(ctx.ResolverContext, BeastmasterSettings.AutoCapture, false))
            return ResolverResult.NoDecision;

        return ctx.Target is { IsBoss: not true, IsDummy: not true } target
            && FrameQuery.HpPercent(target) is <= 30
            && !StatusQuery.HasActiveStatus(ctx.Frame, target.ObjectId, CapturableDebuffStatus)
            && ReadyOnTarget(
                ctx.Frame,
                Capture,
                target,
                FrameQuery.HitboxDistanceYalms(ctx.Frame.Player, target) is { } capDist && capDist <= ctx.EffectiveCaptureRange)
                ? IntentBuild.Gcd(Capture.Key, ActionTarget.ForObjectId(target.ObjectId))
                : ResolverResult.NoDecision;
    }

    private static ResolverResult InstinctualAxeRule(in BeastmasterGcdContext ctx)
    {
        if (ctx.Gauge is not { TpGauge: >= TpCost } gauge || ctx.Target is not { } target)
            return ResolverResult.NoDecision;

        if (ctx.IsSignatureMovePending)
            return ResolverResult.StopLane;

        if (IsDyingDungeonPack(ctx.Frame, ctx.ResolverContext, target, ctx.Defense))
            return ResolverResult.NoDecision;

        var withinMeleeRange = FrameQuery.HitboxDistanceYalms(ctx.Frame.Player, target) is { } dist
            && dist <= ctx.EffectiveMeleeRange;
        return PickInstinctualAxe(ctx.Frame, ctx.Level, gauge.CurrentAffinity, target, withinMeleeRange) is { } axe
            ? IntentBuild.Gcd(axe.Key, ActionTarget.ForObjectId(target.ObjectId))
            : ResolverResult.NoDecision;
    }

    private static ResolverResult AutoBeastTechRule(in BeastmasterGcdContext ctx)
    {
        if (ctx.ComboLastActionId != 0
            || !SettingQuery.ReadBoolOrDefault(ctx.ResolverContext, BeastmasterSettings.AutoBeastTech, false)
            || !ctx.Defense.CanUseAutoBeastTech(ctx.Frame)
            || !Ready(ctx.Frame, BeastTech))
        {
            return ResolverResult.NoDecision;
        }

        return ctx.Target is { } target
            && FrameQuery.HitboxDistanceYalms(ctx.Frame.Player, target) is { } dist
            && dist <= ctx.EffectiveMeleeRange
                ? IntentBuild.Gcd(BeastTech.Key, ActionTarget.Self)
                : ResolverResult.NoDecision;
    }

    private static ResolverResult ShieldSplitterRule(in BeastmasterGcdContext ctx) =>
        ctx.ComboLastActionId == Bite.CanonicalId
        && ctx.Target is { } target
        && ReadyOnTarget(
            ctx.Frame,
            ShieldSplitter,
            target,
            FrameQuery.HitboxDistanceYalms(ctx.Frame.Player, target) is { } dist && dist <= ctx.EffectiveMeleeRange)
            ? IntentBuild.Gcd(ShieldSplitter.Key, ActionTarget.ForObjectId(target.ObjectId))
            : ResolverResult.NoDecision;

    private static ResolverResult BiteRule(in BeastmasterGcdContext ctx) =>
        ctx.ComboLastActionId == Smash.CanonicalId
        && ctx.Target is { } target
        && ReadyOnTarget(
            ctx.Frame,
            Bite,
            target,
            FrameQuery.HitboxDistanceYalms(ctx.Frame.Player, target) is { } dist && dist <= ctx.EffectiveMeleeRange)
            ? IntentBuild.Gcd(Bite.Key, ActionTarget.ForObjectId(target.ObjectId))
            : ResolverResult.NoDecision;

    private static ResolverResult SmashRule(in BeastmasterGcdContext ctx) =>
        !ctx.IsBorrowPending
        && ctx.Target is { } target
        && ReadyOnTarget(
            ctx.Frame,
            Smash,
            target,
            FrameQuery.HitboxDistanceYalms(ctx.Frame.Player, target) is { } dist && dist <= ctx.EffectiveMeleeRange)
            ? IntentBuild.Gcd(Smash.Key, ActionTarget.ForObjectId(target.ObjectId))
            : ResolverResult.NoDecision;

    // 超出近战范围时用已借用的魔兽技维持 GCD 运转（不影响近战或大体型目标）。
    private static ResolverResult RangedBeastTechRule(in BeastmasterGcdContext ctx)
    {
        if (ctx.Frame.IsProactiveAttack
            || ctx.Target is not { } target
            || FrameQuery.HitboxDistanceYalms(ctx.Frame.Player, target) is not { } dist
            || dist <= ctx.EffectiveMeleeRange
            || CanReach(ctx.Frame, Smash, target, false)
            || !BeastmasterDefense.HasAnyBorrowedInstinct(ctx.Frame)
            || !Ready(ctx.Frame, BeastTech))
        {
            return ResolverResult.NoDecision;
        }

        return IntentBuild.Gcd(BeastTech.Key, ActionTarget.Self);
    }
}
