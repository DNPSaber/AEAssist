using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Warrior;
using static AEAssist.ACR.WarriorAI.WarriorPolicy;
using static AEAssist4.Jobs.Warrior.WarriorActions;
using static AEAssist4.Jobs.Warrior.WarriorJobFacts;

namespace AEAssist.ACR.WarriorAI;

/// <summary>战士 oGCD 分层纯优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class WarriorOgcdRules
{
    private const long OnslaughtAnimationLockMs = 800;
    internal static readonly PriorityRule<WarriorOgcdContext>[] DefenseAndEnmityRules =
    [
        new("war.ogcd.defense-personal", OgcdDefensePersonal),
        new("war.ogcd.defense-ally", OgcdDefenseAlly),
        new("war.ogcd.trash-mitigation", OgcdTrashMitigation),
        new("war.ogcd.enmity", OgcdEnmity),
    ];

    internal static readonly PriorityRule<WarriorOgcdContext>[] OffensiveOgcdRules =
    [
        new("war.ogcd.primal-wrath", OgcdPrimalWrath),
        new("war.ogcd.inner-release", OgcdInnerRelease),
        new("war.ogcd.potion", OgcdPotion),
        new("war.ogcd.infuriate", OgcdInfuriate),
        new("war.ogcd.upheaval-orogeny", OgcdUpheavalOrogeny),
        new("war.ogcd.onslaught-cap", OgcdOnslaughtCap),
        new("war.ogcd.onslaught", OgcdOnslaught),
    ];

    internal static readonly PriorityPhase<WarriorOgcdContext>[] Phases =
    [
        PriorityPhase<WarriorOgcdContext>.Table(null, DefenseAndEnmityRules),
        PriorityPhase<WarriorOgcdContext>.Rule(
            "war.ogcd.residual-override",
            WarriorResidualOverride.EvaluateOgcd,
            guard: static (in WarriorOgcdContext ctx) =>
                CanEvaluateOffensiveOgcd(in ctx)
                && WarriorResidualOverride.IsActive
                && IsResidualOgcdEnabled(in ctx)),
        PriorityPhase<WarriorOgcdContext>.Table(CanEvaluateOffensiveOgcd, OffensiveOgcdRules),
    ];

    private static bool IsResidualOgcdEnabled(in WarriorOgcdContext ctx) =>
        ctx.Level >= RuinationLevel
        && ctx.Hits <= 2
        && !ctx.Frame.BurstDisabled
        && !ctx.HoldBurstForDyingTrash;

    private static ulong GetEffectiveSuppressedOgcdMask(in WarriorOgcdContext ctx)
    {
        if (!WarriorResidualOverride.HasSuppressRules || !IsResidualOgcdEnabled(in ctx))
            return 0UL;

        return WarriorResidualOverride.GetSuppressedOgcdMask(in ctx);
    }

    /// <summary>按分层优先级阶段评估战士 oGCD 动作，并返回命中规则 ID。</summary>
    public static ResolverResult Evaluate(in WarriorOgcdContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases(Phases, in ctx, out matchedRuleId);

    private static bool CanEvaluateOffensiveOgcd(in WarriorOgcdContext ctx) =>
        ctx.HasUptime || ctx.WithinRangedReach || ctx.HasSplashTarget;

    private static ResolverResult OgcdDefensePersonal(in WarriorOgcdContext ctx) =>
        WarriorDefense.Personal(ctx.Frame, ctx.Context, ctx.Policy.SuppressAutoInvuln(ctx.Frame, ctx.Timeline))
        ?? ResolverResult.NoDecision;

    private static ResolverResult OgcdDefenseAlly(in WarriorOgcdContext ctx) =>
        WarriorDefense.AllyEmergency(ctx.Frame, ctx.Level) ?? ResolverResult.NoDecision;

    private static ResolverResult OgcdTrashMitigation(in WarriorOgcdContext ctx) =>
        WarriorDefense.TrashMitigation(ctx.Frame, ctx.IsSettled) ?? ResolverResult.NoDecision;

    private static ResolverResult OgcdEnmity(in WarriorOgcdContext ctx) =>
        TankDungeonEnmity.Ogcd(ctx.Frame, ctx.Context, in EnmitySpec) is { Outcome: ResolverOutcome.Execute } enmity
            ? enmity
            : ResolverResult.NoDecision;

    // 原初怒号为自身 5 米圆形范围技，必须按真实圆形命中范围判定，避免开启长臂猿后在 5 米外空放。
    private static ResolverResult OgcdPrimalWrath(in WarriorOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 0)) != 0)
            return ResolverResult.NoDecision;

        if (ctx.HasCircleTarget && HasStatus(ctx.Frame, WrathReadyStatus) && Ready(ctx.Frame, Wrath)
            && (!ctx.ExpectedSoon || Remaining(ctx.Frame, WrathReadyStatus) <= ctx.GcdMs || Ready(ctx.Frame, Burst)
                || ctx.DowntimeSoon && Remaining(ctx.Frame, WrathReadyStatus) <= 18_000))
        {
            return SelfOgcd(Wrath);
        }

        return ResolverResult.NoDecision;
    }

    private static ResolverResult OgcdInnerRelease(in WarriorOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 1)) != 0)
            return ResolverResult.NoDecision;

        if (!ctx.Frame.BurstDisabled && !ctx.HoldBurstForDyingTrash
            && !ctx.DowntimeSoon
            && ctx.HasUptime && (!ctx.CanApplyTempest || ctx.HasTempest)
            && !ctx.Releasing && !HasStatus(ctx.Frame, BerserkStatus) && !HasStatus(ctx.Frame, WrathReadyStatus)
            && Ready(ctx.Frame, Burst) && !ctx.RoomBeforeRelease)
        {
            return SelfOgcd(Burst);
        }

        return ResolverResult.NoDecision;
    }

    private static ResolverResult OgcdPotion(in WarriorOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 2)) != 0)
            return ResolverResult.NoDecision;

        var preReleaseSetup = !ctx.Frame.BurstDisabled
            && !ctx.HoldBurstForDyingTrash
            && !ctx.DowntimeSoon
            && FrameQuery.ActionReadySoon(ctx.Frame, Burst.Key, ctx.GcdMs)
            && (ctx.HasTempest
                || (ctx.Frame.Player.Combo is { RemainingMs: > 0 } activeCombo && activeCombo.LastActionId == Maim.CanonicalId));
        if (ctx.Melee && (ctx.Releasing || preReleaseSetup)
            && IsPotionBurstWindow(in ctx)
            && ctx.Frame.AutoPotionEnabled
            && BurstPotionGuard.CanUse(ctx.Frame, Potion.Key, ctx.Target, ctx.FightRemainingMs, ctx.DowntimeInMs))
        {
            return IntentBuild.Potion(Potion.Key);
        }

        return ResolverResult.NoDecision;
    }

    private static ResolverResult OgcdOnslaughtCap(in WarriorOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 5)) != 0)
            return ResolverResult.NoDecision;

        if (ctx.Frame.WorldHints.IsDashSafe == false
            || ctx.Frame.WorldHints.ImminentSpecialMode == WorldSpecialMode.NoMovement
            || !HasOnslaughtWeaveRoom(ctx.Frame.ExecutionWindow))
            return ResolverResult.NoDecision;

        if (!DamageDashRangeGuard.Allows(ctx.Frame, ctx.Distance))
            return ResolverResult.NoDecision;

        var holdOnslaughtMoving = ctx.Frame.Player.IsMoving == true
            && SettingQuery.ReadBoolOrDefault(ctx.Context, WarriorSettings.HoldOnslaughtWhileMoving, true);
        if (holdOnslaughtMoving)
            return ResolverResult.NoDecision;

        var mini = WarriorMicroRollout.FromOgcdContext(in ctx);
        if (ActionReadyQuery.CanSpendTankDashCharge(ctx.Context, FrameQuery.Action(ctx.Frame, Onslaught.Key)?.CurrentCharges)
            && WarriorMicroRollout.ShouldWeaveOnslaughtCapGuardEarly(in mini, ctx.HoldBurstForDyingTrash)
            && ReadyOnTarget(ctx.Frame, Onslaught, ctx.Target, ctx.WithinCombatReach))
        {
            return IntentBuild.Ogcd(Onslaught.Key, target: ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    private static bool IsPotionBurstWindow(in WarriorOgcdContext ctx)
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

    private static ResolverResult OgcdInfuriate(in WarriorOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 3)) != 0)
            return ResolverResult.NoDecision;

        // 第一层战嚎可于飞斧之后开始回转，原初混沌留到战场风暴建立。
        var infuriate = FrameQuery.Action(ctx.Frame, Infuriate.Key);
        var mini = WarriorMicroRollout.FromOgcdContext(in ctx);
        var capSoon = WarriorMicroRollout.IsInfuriateNearCap(in mini)
            || NearChargeCap(infuriate, InfuriateCapHorizon(ctx.Level, ctx.GcdMs));
        var dumpBeforeEnd = WarriorMicroRollout.ShouldDumpBeforeFightEnd(in mini);
        if ((ctx.HasUptime || ctx.WithinRangedReach) && ctx.Beast is <= BeastCap - BeastCost
            && !HasStatus(ctx.Frame, NascentChaosStatus)
            && !PendingEffectQuery.IsTransitionPending(
                ctx.Frame,
                Infuriate.Key,
                1_500,
                ctx.Level >= ChaosLevel ? ChaosFollowUpIds : SpenderFollowUpIds)
            && Ready(ctx.Frame, Infuriate)
            && (capSoon
                || (ctx.DowntimeSoon && NearChargeCap(infuriate, 20_000))
                || (!ctx.HoldBurstForDyingTrash && ctx.HasUptime && ctx.HasTempest && (HasStatus(ctx.Frame, BerserkStatus)
                    || ctx.BurstClock.RemainingMs > ctx.GcdMs || dumpBeforeEnd))))
        {
            return SelfOgcd(Infuriate);
        }

        return ResolverResult.NoDecision;
    }

    private static ResolverResult OgcdUpheavalOrogeny(in WarriorOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 4)) != 0)
            return ResolverResult.NoDecision;

        var mini = WarriorMicroRollout.FromOgcdContext(in ctx);
        var dumpBeforeEnd = WarriorMicroRollout.ShouldDumpBeforeFightEnd(in mini);
        if (!ctx.HasUptime || (ctx.CanApplyTempest && !ctx.HasTempest) || (!dumpBeforeEnd && ctx.BurstClock.ExpectedInMs <= ctx.GcdMs))
            return ResolverResult.NoDecision;

        if (ctx.Hits * WarriorActionTable.OrogenyPotency > WarriorActionTable.UpheavalPotency(ctx.Level)
            && Ready(ctx.Frame, Orogeny))
            return SelfOgcd(Orogeny);

        if (ReadyOnTarget(ctx.Frame, Upheaval, ctx.Target, ctx.WithinMeleeRange))
            return IntentBuild.Ogcd(Upheaval.Key, target: ctx.Hostile);

        if (!ctx.Melee && ctx.Hits >= 2 && Ready(ctx.Frame, Orogeny))
            return SelfOgcd(Orogeny);

        return ResolverResult.NoDecision;
    }

    private static ResolverResult OgcdOnslaught(in WarriorOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 5)) != 0)
            return ResolverResult.NoDecision;

        // 团辅中或终战前倾泻猛攻，停手前防充能停转，平时给下一轮团辅蓄层。
        if (ctx.Frame.WorldHints.IsDashSafe == false
            || ctx.Frame.WorldHints.ImminentSpecialMode == WorldSpecialMode.NoMovement
            || !HasOnslaughtWeaveRoom(ctx.Frame.ExecutionWindow))
            return ResolverResult.NoDecision;

        if (!DamageDashRangeGuard.Allows(ctx.Frame, ctx.Distance))
            return ResolverResult.NoDecision;

        var holdOnslaughtMoving = ctx.Frame.Player.IsMoving == true
            && SettingQuery.ReadBoolOrDefault(ctx.Context, WarriorSettings.HoldOnslaughtWhileMoving, true);
        var onslaught = FrameQuery.Action(ctx.Frame, Onslaught.Key);
        if (!ActionReadyQuery.CanSpendTankDashCharge(ctx.Context, onslaught?.CurrentCharges))
            return ResolverResult.NoDecision;

        var mini = WarriorMicroRollout.FromOgcdContext(in ctx);
        var dumpBeforeEnd = WarriorMicroRollout.ShouldDumpBeforeFightEnd(in mini);
        if (ctx.WithinCombatReach && ctx.HasTempest && !holdOnslaughtMoving && ReadyOnTarget(ctx.Frame, Onslaught, ctx.Target, ctx.WithinCombatReach)
            && (ctx.HoldBurstForDyingTrash
                ? NearChargeCap(onslaught, 2 * ctx.GcdMs)
                : (ctx.BurstClock.RemainingMs > ProcMarginMs || dumpBeforeEnd
                    || ctx.DowntimeSoon && NearChargeCap(onslaught, 15_000)
                    || !ctx.ExpectedSoon && NearChargeCap(onslaught, 2 * ctx.GcdMs))))
        {
            return IntentBuild.Ogcd(Onslaught.Key, target: ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    private static bool HasOnslaughtWeaveRoom(in ExecutionWindow window)
    {
        if (window.GcdRemainingMs is not (> 0 and var gcdLeft))
            return true;

        var requiredMs = OnslaughtAnimationLockMs
            + Math.Max(0L, window.EstimatedLatencyMs ?? 0)
            + Math.Max(0L, window.SafetyMarginMs ?? 0);
        return gcdLeft >= requiredMs;
    }
}
