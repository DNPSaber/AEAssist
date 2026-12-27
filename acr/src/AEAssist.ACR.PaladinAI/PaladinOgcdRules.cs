using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.PaladinAI.PaladinPolicy;
using static AEAssist4.Jobs.Paladin.PaladinActions;
using static AEAssist4.Jobs.Paladin.PaladinJobFacts;

namespace AEAssist.ACR.PaladinAI;

/// <summary>骑士 oGCD 分层纯优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class PaladinOgcdRules
{
    private const long FightOrFlightHoldWindowMs = 7_000;
    private const long FightOrFlightAreaOrRangedHoldMs = 2_000;
    private const long FightOrFlightRiotLateHoldMs = 6_500;
    private const long InterveneAnimationLockMs = 800;

    internal static readonly PriorityRule<PaladinOgcdContext>[] DefenseAndEnmityRules =
    [
        new("pld.ogcd.defense-personal", OgcdDefensePersonal),
        new("pld.ogcd.defense-ally", OgcdDefenseAlly),
        new("pld.ogcd.trash-mitigation", OgcdTrashMitigation),
        new("pld.ogcd.enmity", OgcdEnmity),
    ];

    internal static readonly PriorityRule<PaladinOgcdContext>[] BurstOgcdRules =
    [
        new("pld.ogcd.blade-of-honor", OgcdBladeOfHonor),
        new("pld.ogcd.fight-or-flight", OgcdFightOrFlight),
        new("pld.ogcd.potion", OgcdPotion),
        new("pld.ogcd.imperator", OgcdImperator),
    ];

    internal static readonly PriorityRule<PaladinOgcdContext>[] OffensiveOgcdRules =
    [
        new("pld.ogcd.expiacion", OgcdExpiacion),
        new("pld.ogcd.circle-of-scorn", OgcdCircleOfScorn),
        new("pld.ogcd.intervene", OgcdIntervene),
    ];

    internal static readonly PriorityPhase<PaladinOgcdContext>[] Phases =
    [
        PriorityPhase<PaladinOgcdContext>.Rule("pld.ogcd.channel-guard", ChannelGuardRule),
        PriorityPhase<PaladinOgcdContext>.Table(null, DefenseAndEnmityRules),
        PriorityPhase<PaladinOgcdContext>.Table(CanEvaluateBurstOgcd, BurstOgcdRules),
        PriorityPhase<PaladinOgcdContext>.Table(CanEvaluateOffensiveOgcd, OffensiveOgcdRules),
    ];

    /// <summary>按分层优先级阶段评估骑士 oGCD 动作，并返回命中规则 ID。</summary>
    public static ResolverResult Evaluate(in PaladinOgcdContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases(Phases, in ctx, out matchedRuleId);

    private static bool CanEvaluateBurstOgcd(in PaladinOgcdContext ctx) =>
        ctx.HasTargetOrUptime;

    private static bool CanEvaluateOffensiveOgcd(in PaladinOgcdContext ctx) =>
        ctx.HasUptime;

    // 武装戍卫通道引导锁：引导期间或刚提交尚未落地时挂起当前 lane，防止打断引导。
    private static ResolverResult ChannelGuardRule(in PaladinOgcdContext ctx) =>
        ChannelGuard.HoldIfChannelingOrStarting(ctx.Frame, ChannelGuard.PaladinPassageOfArmsStatus, PassageOfArms.Key)
        ?? ResolverResult.NoDecision;

    private static ResolverResult OgcdDefensePersonal(in PaladinOgcdContext ctx) =>
        PaladinDefense.Personal(ctx.Frame, ctx.Context, ctx.Policy.SuppressAutoInvuln(ctx.Frame, ctx.Timeline))
        ?? ResolverResult.NoDecision;

    private static ResolverResult OgcdDefenseAlly(in PaladinOgcdContext ctx) =>
        PaladinDefense.AllyEmergency(ctx.Frame, ctx.Level) ?? ResolverResult.NoDecision;

    private static ResolverResult OgcdTrashMitigation(in PaladinOgcdContext ctx) =>
        PaladinDefense.TrashMitigation(ctx.Frame, ctx.IsSettled) ?? ResolverResult.NoDecision;

    private static ResolverResult OgcdEnmity(in PaladinOgcdContext ctx) =>
        TankDungeonEnmity.Ogcd(ctx.Frame, ctx.Context, in EnmitySpec) is { Outcome: ResolverOutcome.Execute } enmity
            ? enmity
            : ResolverResult.NoDecision;

    private static ResolverResult OgcdBladeOfHonor(in PaladinOgcdContext ctx)
    {
        if (!HasStatus(ctx.Frame, BladeOfHonorReadyStatus))
            return ResolverResult.NoDecision;

        return ReadyOnTarget(ctx.Frame, BladeOfHonor, ctx.Target, ctx.Distance is <= SpellRange)
            ? IntentBuild.Ogcd(BladeOfHonor.Key, target: ctx.Hostile)
            : ResolverResult.NoDecision;
    }

    private static ResolverResult OgcdFightOrFlight(in PaladinOgcdContext ctx)
    {
        if (ctx.Frame.BurstDisabled || !ctx.HasUptime || ctx.DowntimeSoon || ctx.TimelineBurstHold || ctx.HoldBurstForDyingTrash || !Ready(ctx.Frame, FightOrFlight))
            return ResolverResult.NoDecision;

        // 起手放到王权剑/预备就绪后（约 5.7s），使战逃反应、绝对统治与后续爆发全覆盖 2m 团辅与爆发药窗口；低等级放宽至暴乱剑后。
        var combo = ActiveCombo(ctx.Frame);
        var elapsed = ctx.Policy.OpenerElapsedMs(ctx.Frame);
        var openerProcReady = ctx.Level >= DivineMagicMasteryLevel
            ? HasStatus(ctx.Frame, DivineMightStatus)
                || HasStatus(ctx.Frame, AtonementReadyStatus)
                || (combo == RiotBlade.CanonicalId && elapsed >= FightOrFlightRiotLateHoldMs)
            : combo == RiotBlade.CanonicalId;
        var burst = ctx.BurstClock;
        var openerSettled = openerProcReady
            || burst.OwnBurstCount >= 2
            || (burst.HasOpenedBurst && burst.SinceBurstStartMs is >= FightOrFlightHoldWindowMs)
            || elapsed is null or >= FightOrFlightHoldWindowMs
            || ((ctx.Hits >= 2 || !ctx.Melee) && elapsed >= FightOrFlightAreaOrRangedHoldMs)
            || ctx.Level < RiotBladeLevel
            || ctx.Hits >= 3
            || burst.RemainingMs > 0;

        return openerSettled ? SelfOgcd(FightOrFlight) : ResolverResult.NoDecision;
    }

    private static ResolverResult OgcdImperator(in PaladinOgcdContext ctx)
    {
        if (ctx.Frame.BurstDisabled || ctx.DowntimeSoon || ctx.TimelineBurstHold || ctx.HoldBurstForDyingTrash)
            return ResolverResult.NoDecision;

        var fofSoon = FrameQuery.ActionReadySoon(ctx.Frame, FightOrFlight.Key, 10_000);
        if (ctx.FightOrFlightRemainingMs <= 0 && (fofSoon || Ready(ctx.Frame, FightOrFlight)))
            return ResolverResult.NoDecision;

        return ReadyOnTarget(ctx.Frame, Requiescat, ctx.Target, ctx.Level >= ImperatorLevel ? ctx.Distance is <= SpellRange : ctx.WithinMeleeRange)
            ? IntentBuild.Ogcd(Requiescat.Key, target: ctx.Hostile)
            : ResolverResult.NoDecision;
    }

    private static ResolverResult OgcdPotion(in PaladinOgcdContext ctx)
    {
        if (!ctx.Melee || ctx.FightOrFlightRemainingMs <= 0
            || !IsPotionBurstWindow(in ctx)
            || !ctx.Frame.AutoPotionEnabled
            || !BurstPotionGuard.CanUse(ctx.Frame, Potion.Key, ctx.Target, ctx.FightRemainingMs, ctx.DowntimeInMs))
            return ResolverResult.NoDecision;

        return IntentBuild.Potion(Potion.Key);
    }

    private static bool IsPotionBurstWindow(in PaladinOgcdContext ctx)
    {
        var burst = ctx.BurstClock;
        if (burst.IsTimelineForbidden)
            return false;

        if (burst.Source == BurstSource.Timeline)
        {
            var preBurstLead = Math.Max(2_500L, 2L * ctx.GcdMs);
            return burst.IsWithinBurstWindow(22_000, preStartMs: preBurstLead);
        }

        if (burst.ActiveRaidBuffRemainingMs > 0)
            return true;

        if (RaidBuffQuery.HasPartyBuffer(ctx.Frame) || AssumesStandardRaidBuffs(ctx.Frame, ctx.Target))
        {
            return burst.InActiveBurst
                || (burst.ExpectedInMs is { } expectedIn && expectedIn <= BurstOptions.OpenerDelayMs);
        }

        return ctx.Policy.BurstCadence.IsCurrentBurstMajorFor60sJob
            && (burst.InActiveBurst || ctx.InOwnBurst || ctx.HasUptime);
    }

    private static ResolverResult OgcdExpiacion(in PaladinOgcdContext ctx)
    {
        if (!ctx.HasUptime || !ReadyOnTarget(ctx.Frame, SpiritsWithin, ctx.Target, ctx.WithinMeleeRange))
            return ResolverResult.NoDecision;

        if (!ShouldHoldForFightOrFlight(in ctx))
            return IntentBuild.Ogcd(SpiritsWithin.Key, target: ctx.Hostile);

        return ResolverResult.NoDecision;
    }

    // 厄运流转是自身 5 米圆形范围技能，必须按真实圆形命中范围判定，避免开启长臂猿后单体近战可达但超出 5 米空放。
    private static ResolverResult OgcdCircleOfScorn(in PaladinOgcdContext ctx)
    {
        if (!ctx.HasCircleTarget || !Ready(ctx.Frame, CircleOfScorn))
            return ResolverResult.NoDecision;

        if (!ShouldHoldForFightOrFlight(in ctx))
            return SelfOgcd(CircleOfScorn);

        return ResolverResult.NoDecision;
    }

    private static ResolverResult OgcdIntervene(in PaladinOgcdContext ctx)
    {
        if (!ctx.Melee || !ReadyOnTarget(ctx.Frame, Intervene, ctx.Target, ctx.WithinMeleeRange))
            return ResolverResult.NoDecision;

        if (ctx.Frame.WorldHints.IsDashSafe == false
            || ctx.Frame.WorldHints.ImminentSpecialMode == WorldSpecialMode.NoMovement)
            return ResolverResult.NoDecision;

        if (!DamageDashRangeGuard.Allows(ctx.Frame, ctx.Distance))
            return ResolverResult.NoDecision;

        if (ctx.Frame.Player.IsMoving == true
            && SettingQuery.ReadBoolOrDefault(ctx.Context, PaladinSettings.HoldInterveneWhileMoving, true))
            return ResolverResult.NoDecision;

        var gcdLeft = ctx.Frame.ExecutionWindow.GcdRemainingMs;
        var requiredWeaveMs = InterveneAnimationLockMs
            + Math.Max(0L, ctx.Frame.ExecutionWindow.EstimatedLatencyMs ?? 0)
            + Math.Max(0L, ctx.Frame.ExecutionWindow.SafetyMarginMs ?? 0);
        if (gcdLeft is > 0 && gcdLeft < requiredWeaveMs)
            return ResolverResult.NoDecision;

        var intervene = FrameQuery.Action(ctx.Frame, Intervene.Key);
        if (!ActionReadyQuery.CanSpendTankDashCharge(ctx.Context, intervene?.CurrentCharges))
            return ResolverResult.NoDecision;

        if (ctx.HoldBurstForDyingTrash)
        {
            return NearChargeCap(intervene, 2 * ctx.GcdMs)
                ? IntentBuild.Ogcd(Intervene.Key, target: ctx.Hostile)
                : ResolverResult.NoDecision;
        }

        var burst = ctx.BurstClock;
        var expectedSoon = !ctx.DumpBeforeFightEnd && (burst.ExpectedSoon(ctx.GcdMs) || ShouldHoldForFightOrFlight(in ctx));
        var deferInsideEarlyFofForRaid = ctx.FightOrFlightRemainingMs > 3 * ctx.GcdMs
            && burst.RemainingMs <= ProcMarginMs
            && burst.ExpectedInMs is > 0 and { } expectedIn
            && expectedIn <= 2 * ctx.GcdMs
            && !NearChargeCap(intervene, ctx.GcdMs);
        if ((ctx.FightOrFlightRemainingMs > 0 && !deferInsideEarlyFofForRaid)
            || burst.RemainingMs > ProcMarginMs
            || ctx.DumpBeforeFightEnd
            || (ctx.DowntimeSoon && NearChargeCap(intervene, 15_000))
            || (!expectedSoon && NearChargeCap(intervene, 2 * ctx.GcdMs)))
            return IntentBuild.Ogcd(Intervene.Key, target: ctx.Hostile);

        return ResolverResult.NoDecision;
    }

    private static bool ShouldHoldForFightOrFlight(in PaladinOgcdContext ctx) =>
        !ctx.DumpBeforeFightEnd
        && !ctx.Frame.BurstDisabled
        && !ctx.DowntimeSoon
        && !ctx.TimelineBurstHold
        && ctx.FightOrFlightRemainingMs <= 0
        && FrameQuery.ActionReadySoon(ctx.Frame, FightOrFlight.Key, ctx.FightRemainingMs > 30_000 ? 2 * ctx.GcdMs : ctx.GcdMs);
}
