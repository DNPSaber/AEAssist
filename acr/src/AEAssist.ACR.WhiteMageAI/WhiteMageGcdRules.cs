using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.WhiteMage.WhiteMageActions;
using static AEAssist4.Jobs.WhiteMage.WhiteMageJobFacts;

namespace AEAssist.ACR.WhiteMageAI;

/// <summary>白魔法师 GCD 顶层优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class WhiteMageGcdRules
{
    private const long PrePullLeadMs = 1_500;
    private const string PrePullRuleId = "whm.gcd.pre-pull";
    private const string PlenaryHealRuleId = "whm.gcd.plenary-heal";
    private const string IdleHealRuleId = "whm.gcd.idle-heal";
    private const string DamageFallbackRuleId = "whm.gcd.damage";
    private const string IdleDamageFallbackRuleId = "whm.gcd.idle-damage";

    private static readonly PriorityRule<WhiteMageContext>[] HealAndCleanseRules =
    [
        new("whm.gcd.heal-emergency", HealEmergency),
        new("whm.gcd.esuna", Cleanse),
        new("whm.gcd.heal", HealNormal),
    ];

    /// <summary>分层路由求值的静态 GCD 优先级阶段表。</summary>
    public static readonly PriorityPhase<WhiteMageContext>[] Phases =
    [
        PriorityPhase<WhiteMageContext>.Rule(PrePullRuleId, PrePull, guard: CanEvaluatePrePull),
        PriorityPhase<WhiteMageContext>.Table(guard: null, HealAndCleanseRules),
        PriorityPhase<WhiteMageContext>.SubChain(guard: null, DamageGcd, DamageFallbackRuleId),
        PriorityPhase<WhiteMageContext>.Rule(IdleHealRuleId, IdleHealOgcd, guard: CanSubmitIdleOgcd),
        PriorityPhase<WhiteMageContext>.SubChain(guard: CanSubmitIdleOgcd, IdleDamageOgcd, IdleDamageFallbackRuleId),
    ];

    public static ResolverResult Evaluate(in WhiteMageContext ctx, out string? matchedRuleId)
    {
        if (CanEvaluatePrePull(in ctx))
            return PriorityChain.EvaluatePhases<WhiteMageContext>(Phases, in ctx, out matchedRuleId);

        // 空闲时只为濒死急救提前交天赐，不为普通群体能力技推迟已就绪的 GCD。
        if (ctx.Heal && ctx.Frame.Encounter.InCombat == true && CanSubmitIdleOgcd(in ctx)
            && WhiteMageHealing.EmergencyBenediction(ctx.Frame, ctx.Allies) is { } rescue)
        {
            matchedRuleId = "whm.gcd.idle-benediction";
            return ResolverResult.Execute(rescue.Intent with { AllowIdleOgcd = true });
        }

        var canPrioritizeGroup = ctx.Heal && ctx.Allies.WalkingDead is null
            && ctx.Allies.LowestWithoutLivingDead is not { Hp: <= WhiteMageHealing.CriticalHp };
        if (canPrioritizeGroup
            && ctx.Healing.StackPlenary.GroupHeal(ctx.Frame, ctx.Allies) is { Outcome: not ResolverOutcome.NoDecision } groupHeal)
        {
            matchedRuleId = PlenaryHealRuleId;
            return groupHeal;
        }

        var weave = ctx.Frame.ExecutionWindow.CanSubmitOgcd
            ? ctx.Healing.Ogcd(ctx.Frame, ctx.Allies, ctx.Heal, ctx.DelayCaress, ctx.Timeline, ctx.TimelineNowMs)
            : null;
        // 仅在神名与群疗实际竞争时跨通道裁决，康复仍先于常规群疗。
        if (canPrioritizeGroup && ctx.Frame.Encounter.InCombat == true
            && weave is { } candidate && candidate.Intent.ActionKey == Tetra.Key
            && WhiteMageHealing.GroupGcd(ctx.Frame, ctx.Allies, ctx.Lilies) is { } group)
        {
            if (Cleanse(in ctx) is { Outcome: ResolverOutcome.Execute } cleanse)
            {
                matchedRuleId = "whm.gcd.esuna";
                return cleanse;
            }
            matchedRuleId = "whm.gcd.group-first";
            return group;
        }
        if (weave is not null)
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        return PriorityChain.EvaluatePhases<WhiteMageContext>(Phases, in ctx, out matchedRuleId);
    }

    private static bool CanEvaluatePrePull(in WhiteMageContext ctx) =>
        ctx.Frame.ExecutionWindow.PrePullOpenMs is > 0 && ctx.Frame.Encounter.InCombat != true;

    private static ResolverResult PrePull(in WhiteMageContext ctx)
    {
        if (ctx.Frame.ExecutionWindow.PrePullOpenMs is not (> 0 and var countdown))
            return ResolverResult.NoDecision;

        if (FrameQuery.IsCurrentTargetInCombat(ctx.Frame))
            return ResolverResult.NoDecision;

        if (!ctx.CountdownPull
            || countdown > PrePullLeadMs
            || ctx.Frame.Player.IsMoving == true
            || ctx.Frame.Player.IsCasting == true
            || FrameQuery.CannotHardcast(ctx.Frame))
        {
            return ResolverResult.StopLane;
        }

        if (!TargetQuery.TryAttackTarget(ctx.Frame, out var target, out var nativeTarget, AttackRange))
            return ResolverResult.StopLane;

        var fillerState = FrameQuery.Action(ctx.Frame, Filler.Key);
        if (fillerState is { CastTimeMs: 0 }
            || !ActionReadyQuery.TryReadyResolved(fillerState, Filler, ctx.Frame.AoeDisabled, out _)
            || !ActionReadyQuery.AcceptsNativeTarget(fillerState, nativeTarget))
        {
            return ResolverResult.StopLane;
        }

        return IntentBuild.Gcd(Filler.Key, ActionTarget.ForObjectId(target.ObjectId), prePull: true);
    }

    private static bool CanSubmitIdleOgcd(in WhiteMageContext ctx) =>
        ctx.Frame.ExecutionWindow is { CanSubmitIdleOgcd: true, CanSubmitOgcd: false };

    private static ResolverResult HealEmergency(in WhiteMageContext ctx) =>
        ctx.Heal
            ? WhiteMageHealing.Gcd(ctx.Frame, ctx.Allies, ctx.Lilies, emergencyOnly: true, ctx.Timeline, ctx.TimelineNowMs) ?? ResolverResult.NoDecision
            : ResolverResult.NoDecision;

    private static ResolverResult Cleanse(in WhiteMageContext ctx) =>
        ctx.Esuna
            ? WhiteMageCleanse.Select(ctx.Frame, ctx.Allies) ?? ResolverResult.NoDecision
            : ResolverResult.NoDecision;

    private static ResolverResult HealNormal(in WhiteMageContext ctx) =>
        ctx.Heal
            ? WhiteMageHealing.Gcd(ctx.Frame, ctx.Allies, ctx.Lilies, emergencyOnly: false, ctx.Timeline, ctx.TimelineNowMs) ?? ResolverResult.NoDecision
            : ResolverResult.NoDecision;

    private static ResolverResult DamageGcd(in WhiteMageContext ctx, out string? subRuleId) =>
        WhiteMageDamage.Gcd(
            ctx.Frame,
            ctx.Level,
            ctx.Lilies,
            ctx.Timeline,
            ctx.Tracker,
            ctx.AllowLilyForDamage,
            ctx.DungeonSaveBurst,
            ctx.Potion,
            out subRuleId,
            ctx.AimedAt);

    private static ResolverResult IdleHealOgcd(in WhiteMageContext ctx)
    {
        var raw = ctx.Healing.Ogcd(ctx.Frame, ctx.Allies, ctx.Heal, ctx.DelayCaress, ctx.Timeline, ctx.TimelineNowMs);
        if (raw is not { Outcome: ResolverOutcome.Execute } idleHeal)
            return ResolverResult.NoDecision;

        var idle = ResolverResult.Execute(idleHeal.Intent with { AllowIdleOgcd = true });
        return AcrResolverRouter.FilterIdleOgcd(in idle, IdleHealRuleId, out _);
    }

    private static ResolverResult IdleDamageOgcd(in WhiteMageContext ctx, out string? subRuleId)
    {
        var raw = WhiteMageDamage.Ogcd(
            ctx.Frame,
            ctx.Level,
            ctx.Timeline,
            ctx.Tracker,
            ctx.DungeonSaveBurst,
            ctx.Potion,
            out var ogcdRuleId);
        var idle = raw.Outcome == ResolverOutcome.Execute
            ? ResolverResult.Execute(raw.Intent with { AllowIdleOgcd = true })
            : raw;
        return AcrResolverRouter.FilterIdleOgcd(in idle, ogcdRuleId, out subRuleId);
    }
}
