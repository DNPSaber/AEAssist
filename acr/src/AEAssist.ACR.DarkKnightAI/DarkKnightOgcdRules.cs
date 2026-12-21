using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.DarkKnight;
using static AEAssist.ACR.DarkKnightAI.DarkKnightPolicy;
using static AEAssist4.Jobs.DarkKnight.DarkKnightActions;
using static AEAssist4.Jobs.DarkKnight.DarkKnightJobFacts;

namespace AEAssist.ACR.DarkKnightAI;

/// <summary>暗黑骑士 oGCD 分层优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class DarkKnightOgcdRules
{
    private const uint MpPoolReserve = 3_000;

    internal static readonly PriorityRule<DarkKnightOgcdContext>[] DefenseAndEnmityRules =
    [
        new("drk.ogcd.defense-personal", OgcdDefensePersonal),
        new("drk.ogcd.defense-ally", OgcdDefenseAlly),
        new("drk.ogcd.trash-mitigation", OgcdTrashMitigation),
        new("drk.ogcd.enmity", OgcdEnmity),
    ];

    internal static readonly PriorityRule<DarkKnightOgcdContext>[] BurstWindowRules =
    [
        new("drk.ogcd.potion", OgcdPotion),
        new("drk.ogcd.living-shadow", OgcdLivingShadow),
        new("drk.ogcd.blood-weapon", OgcdBloodWeapon),
    ];

    internal static readonly PriorityRule<DarkKnightOgcdContext>[] OffensiveOgcdRules =
    [
        new("drk.ogcd.salt-and-darkness-urgent", OgcdSaltAndDarknessUrgent),
        new("drk.ogcd.shadowbringer-cap", OgcdShadowbringerCap),
        new("drk.ogcd.salted-earth", OgcdSaltedEarth),
        new("drk.ogcd.carve-abyssal", OgcdCarveAbyssal),
        new("drk.ogcd.shadowbringer", OgcdShadowbringer),
        new("drk.ogcd.salt-and-darkness", OgcdSaltAndDarkness),
    ];

    internal static readonly PriorityPhase<DarkKnightOgcdContext>[] Phases =
    [
        PriorityPhase<DarkKnightOgcdContext>.Table(null, DefenseAndEnmityRules),
        PriorityPhase<DarkKnightOgcdContext>.Rule("drk.ogcd.darkside-urgent", OgcdDarksideUrgent, CanEvaluateUrgentDarkside),
        PriorityPhase<DarkKnightOgcdContext>.Rule(
            "drk.ogcd.residual-override",
            DarkKnightResidualOverride.EvaluateOgcd,
            guard: static (in DarkKnightOgcdContext ctx) => DarkKnightResidualOverride.IsActive && IsResidualOgcdEnabled(in ctx)),
        PriorityPhase<DarkKnightOgcdContext>.Table(CanEvaluateBurstOgcd, BurstWindowRules),
        PriorityPhase<DarkKnightOgcdContext>.Rule("drk.ogcd.darkside-mp-cap", OgcdDarksideMpCap, CanEvaluateDarksideMpCap),
        PriorityPhase<DarkKnightOgcdContext>.Table(CanEvaluateOffensiveOgcd, OffensiveOgcdRules),
        PriorityPhase<DarkKnightOgcdContext>.Rule("drk.ogcd.darkside-burst", OgcdDarksideBurst, CanEvaluateDarksideBurst),
    ];

    private static bool IsResidualOgcdEnabled(in DarkKnightOgcdContext ctx) =>
        ctx.HasUptime
        && !ctx.NeedInitialDarkside
        && ctx.Level >= MaxLevel
        && !ctx.Frame.BurstDisabled
        && !ctx.HoldBurstForDyingTrash
        && ctx.Target is { } resTarget
        && (resTarget.IsDummy == true || !ctx.IsDungeonTrash);

    private static ulong GetEffectiveSuppressedOgcdMask(in DarkKnightOgcdContext ctx)
    {
        if (!DarkKnightResidualOverride.HasSuppressRules || !IsResidualOgcdEnabled(in ctx))
            return 0UL;

        return DarkKnightResidualOverride.GetSuppressedOgcdMask(in ctx);
    }

    /// <summary>按分层优先级阶段评估暗黑骑士 oGCD 动作，并返回命中规则 ID。</summary>
    public static ResolverResult Evaluate(in DarkKnightOgcdContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases<DarkKnightOgcdContext>(Phases, in ctx, out matchedRuleId);

    private static bool CanEvaluateUrgentDarkside(in DarkKnightOgcdContext ctx) =>
        !ctx.DarksidePending && (ctx.DarksideMs <= DarksideRefreshThresholdMs || (ctx.DowntimeSoon && ctx.DarksideMs <= 35_000));

    private static bool CanEvaluateBurstOgcd(in DarkKnightOgcdContext ctx) =>
        !ctx.Frame.BurstDisabled && ctx.HasUptime && !ctx.NeedInitialDarkside;

    private static bool CanEvaluateDarksideMpCap(in DarkKnightOgcdContext ctx) =>
        !ctx.DarksidePending && (ctx.HasDarkArts || ctx.Mp >= 7_800);

    private static bool CanEvaluateOffensiveOgcd(in DarkKnightOgcdContext ctx) =>
        (ctx.HasUptime || ctx.WithinRangedReach) && !ctx.NeedInitialDarkside;

    private static bool CanEvaluateDarksideBurst(in DarkKnightOgcdContext ctx) =>
        !ctx.DarksidePending && (ctx.HasDarkArts || ctx.Mp >= DarkArtsMpCost);

    private static ResolverResult OgcdDefensePersonal(in DarkKnightOgcdContext ctx) =>
        DarkKnightDefense.Personal(ctx.Frame, ctx.Context, ctx.Policy.SuppressAutoInvuln(ctx.Frame, ctx.Timeline))
        ?? ResolverResult.NoDecision;

    private static ResolverResult OgcdDefenseAlly(in DarkKnightOgcdContext ctx) =>
        DarkKnightDefense.AllyEmergency(ctx.Frame, ctx.Level, ctx.Context) ?? ResolverResult.NoDecision;

    private static ResolverResult OgcdTrashMitigation(in DarkKnightOgcdContext ctx) =>
        DarkKnightDefense.TrashMitigation(ctx.Frame, ctx.IsSettled) ?? ResolverResult.NoDecision;

    private static ResolverResult OgcdEnmity(in DarkKnightOgcdContext ctx) =>
        TankDungeonEnmity.Ogcd(ctx.Frame, ctx.Context, in EnmitySpec) is { Outcome: ResolverOutcome.Execute } enmity
            ? enmity
            : ResolverResult.NoDecision;

    private static ResolverResult OgcdDarksideUrgent(in DarkKnightOgcdContext ctx) =>
        !ctx.DarksidePending && ctx.UrgentDarkside && ctx.DarksideAction is { } dsAction
            ? DarksideIntent(dsAction, ctx.Hostile)
            : ResolverResult.NoDecision;

    private static ResolverResult OgcdLivingShadow(in DarkKnightOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 0)) != 0)
            return ResolverResult.NoDecision;

        var holdForTimeline = ctx.BurstClock.IsTimelineForbidden
            && ctx.BurstClock.NextTimelineBurstInMs < ctx.FightRemainingMs;
        if (!ctx.Frame.BurstDisabled && ctx.HasUptime && !ctx.NeedInitialDarkside
            && !ctx.HoldBurstForDyingTrash && !holdForTimeline
            && ctx.DowntimeInMs > 3 * ctx.GcdMs
            && Ready(ctx.Frame, LivingShadow)
            && (!ctx.ExpectedSoon || ctx.BurstClock.RemainingMs > 0 || ctx.DumpBeforeFightEnd))
        {
            return SelfOgcd(LivingShadow);
        }

        return ResolverResult.NoDecision;
    }

    private static ResolverResult OgcdPotion(in DarkKnightOgcdContext ctx) =>
        (GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 1)) == 0 && IsPotionReady(in ctx)
            ? IntentBuild.Potion(Potion.Key)
            : ResolverResult.NoDecision;

    internal static bool IsPotionReady(in DarkKnightOgcdContext ctx) =>
        ctx.HasUptime
        && !ctx.NeedInitialDarkside
        && (ctx.InOwnBurst
            || ctx.BurstClock.RemainingMs > 0
            || ctx.ExpectedSoon
            || (!ctx.HoldBurstForDyingTrash && !ctx.Frame.BurstDisabled
                && (Ready(ctx.Frame, LivingShadow) || Ready(ctx.Frame, BloodWeapon))))
        && IsPotionBurstWindow(in ctx)
        && SettingQuery.ReadBoolOrDefault(ctx.Context, DarkKnightSettings.Potion, false)
        && BurstPotionGuard.CanUse(ctx.Frame, Potion.Key, ctx.Target, ctx.FightRemainingMs, ctx.DowntimeInMs);

    private static bool IsPotionBurstWindow(in DarkKnightOgcdContext ctx)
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

        var lsState = FrameQuery.Action(ctx.Frame, LivingShadow.Key);
        if (ctx.Level >= LivingShadowLevel && lsState is { IsUnlocked: true } ls && (ls.IsUsable == true || ls.CooldownRemainingMs is > 0))
        {
            return burst.InActiveBurst
                || IsLivingShadowActive(ctx.Frame)
                || Ready(ctx.Frame, LivingShadow);
        }

        return ctx.Policy.BurstCadence.IsCurrentBurstMajorFor60sJob
            && (burst.InActiveBurst || ctx.InOwnBurst || ctx.HasUptime);
    }

    private static ResolverResult OgcdBloodWeapon(in DarkKnightOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 2)) != 0)
            return ResolverResult.NoDecision;

        var mustWaitForBloodRoom = !ctx.DumpBeforeFightEnd
            && ctx.Blood > BloodCap - 2 * BloodWeaponBloodGain
            && NeedsBloodRoomBeforeDelirium(ctx.Frame, ctx.Level, ctx.Blood, ctx.GcdMs);
        if (!ctx.Frame.BurstDisabled && ctx.HasUptime && !ctx.NeedInitialDarkside
            && !ctx.HoldBurstForDyingTrash && !ctx.TimelineBurstHold
            && ctx.DowntimeInMs > 3 * ctx.GcdMs
            && Ready(ctx.Frame, BloodWeapon)
            && !mustWaitForBloodRoom
            && DarkKnightMicroRollout.ShouldOpenDeliriumWindow(ctx.BuildMiniState()))
        {
            return SelfOgcd(BloodWeapon);
        }

        return ResolverResult.NoDecision;
    }

    private static ResolverResult OgcdDarksideMpCap(in DarkKnightOgcdContext ctx) =>
        (GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 8)) == 0
        && !ctx.DarksidePending
        && ctx.DarksideAction is { } dsAction
        && (ctx.HasDarkArts || ctx.NearMpCap)
            ? DarksideIntent(dsAction, ctx.Hostile)
            : ResolverResult.NoDecision;

    private static ResolverResult OgcdShadowbringerCap(in DarkKnightOgcdContext ctx) =>
        (GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 7)) == 0
        && ShouldUseShadowbringer(in ctx, out var state)
        && state is { CurrentCharges: { } charges, MaximumCharges: > 1 and { } max }
        && charges >= max
            ? IntentBuild.Ogcd(Shadowbringer.Key, target: ctx.Hostile)
            : ResolverResult.NoDecision;

    private static ResolverResult OgcdShadowbringer(in DarkKnightOgcdContext ctx) =>
        (GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 6)) == 0
        && ShouldUseShadowbringer(in ctx, out _)
            ? IntentBuild.Ogcd(Shadowbringer.Key, target: ctx.Hostile)
            : ResolverResult.NoDecision;

    private static bool ShouldUseShadowbringer(in DarkKnightOgcdContext ctx, out ActionStateSnapshot? state)
    {
        if (ctx.Frame.BurstDisabled || !ctx.HasUptime || ctx.NeedInitialDarkside
            || ctx.DarksideMs <= 0 || !ReadyOnTarget(ctx.Frame, Shadowbringer, ctx.Target, ctx.WithinLineLength))
        {
            state = null;
            return false;
        }

        state = FrameQuery.Action(ctx.Frame, Shadowbringer.Key);
        return ctx.HoldBurstForDyingTrash
            ? NearChargeCap(state, 2 * ctx.GcdMs)
            : (ctx.BurstClock.RemainingMs > ProcMarginMs || ctx.DumpBeforeFightEnd
                || ctx.SoloCasualBurst
                || ctx.DowntimeSoon && NearChargeCap(state, 15_000)
                || !ctx.ExpectedSoon && NearChargeCap(state, 2 * ctx.GcdMs));
    }

    private static ResolverResult OgcdSaltAndDarknessUrgent(in DarkKnightOgcdContext ctx) =>
        (GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 4)) == 0
        && CanCastSaltAndDarkness(in ctx)
        && (ctx.DumpBeforeFightEnd || ctx.DowntimeSoon || Remaining(ctx.Frame, SaltedEarthStatus) <= 4_000)
            ? SelfOgcd(SaltAndDarkness)
            : ResolverResult.NoDecision;

    private static ResolverResult OgcdSaltAndDarkness(in DarkKnightOgcdContext ctx) =>
        (GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 4)) == 0
        && CanCastSaltAndDarkness(in ctx)
        && (ctx.BurstClock.RemainingMs > ProcMarginMs || ctx.DumpBeforeFightEnd
            || Remaining(ctx.Frame, SaltedEarthStatus) <= 4_000 || !ctx.ExpectedSoon)
            ? SelfOgcd(SaltAndDarkness)
            : ResolverResult.NoDecision;

    private static bool CanCastSaltAndDarkness(in DarkKnightOgcdContext ctx) =>
        !ctx.Frame.BurstDisabled
        && ctx.HasUptime
        && !ctx.NeedInitialDarkside
        && HasStatus(ctx.Frame, SaltedEarthStatus)
        && Ready(ctx.Frame, SaltAndDarkness);

    private static ResolverResult OgcdSaltedEarth(in DarkKnightOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 3)) != 0)
            return ResolverResult.NoDecision;

        if (!ctx.Frame.BurstDisabled && ctx.HasUptime && !ctx.NeedInitialDarkside
            && !ctx.HoldBurstForDyingTrash && !ctx.TimelineBurstHold
            && ctx.DowntimeInMs > 3 * ctx.GcdMs
            && ctx.FightRemainingMs > 3_000
            && (!ctx.IsDungeonTrash || ctx.IsSettled)
            && Ready(ctx.Frame, SaltedEarth) && ctx.HasSplashTarget
            && (ctx.DumpBeforeFightEnd || ctx.BurstClock.RemainingMs > 0 || !ctx.ExpectedSoon))
        {
            return SelfOgcd(SaltedEarth);
        }

        return ResolverResult.NoDecision;
    }

    private static ResolverResult OgcdCarveAbyssal(in DarkKnightOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 5)) != 0)
            return ResolverResult.NoDecision;

        if ((!ctx.HasUptime && !ctx.WithinRangedReach) || ctx.NeedInitialDarkside || ctx.HoldBurstForDyingTrash
            || ctx.TimelineBurstHold
            || (!ctx.DumpBeforeFightEnd && ctx.BurstClock.RemainingMs <= 0 && ctx.ExpectedSoon))
        {
            return ResolverResult.NoDecision;
        }

        var drainHits = ctx.Target is { } enemy ? TargetQuery.CountHostileInCircle(ctx.Frame.Entities.Span, enemy.PositionYalms, CircleRadius) : ctx.Hits;
        if ((ctx.Level < CarveAndSpitLevel || drainHits * DarkKnightActionTable.AbyssalDrainPotency > DarkKnightActionTable.CarvePotency)
            && ReadyOnTarget(ctx.Frame, AbyssalDrain, ctx.Target, ctx.WithinRangedReach))
            return IntentBuild.Ogcd(AbyssalDrain.Key, target: ctx.Hostile);

        if (ReadyOnTarget(ctx.Frame, CarveAndSpit, ctx.Target, ctx.WithinMeleeRange))
            return IntentBuild.Ogcd(CarveAndSpit.Key, target: ctx.Hostile);

        if (DarkKnightMicroRollout.ShouldUseAbyssalDrainOutOfMelee(ctx.BuildMiniState())
            && ReadyOnTarget(ctx.Frame, AbyssalDrain, ctx.Target, ctx.WithinRangedReach))
            return IntentBuild.Ogcd(AbyssalDrain.Key, target: ctx.Hostile);

        return ResolverResult.NoDecision;
    }

    private static ResolverResult OgcdDarksideBurst(in DarkKnightOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 9)) != 0)
            return ResolverResult.NoDecision;

        if (ctx.DarksidePending
            || ctx.DarksideAction is not { } burstDsAction
            || ctx.HoldBurstForDyingTrash
            || (ctx.BurstClock.RemainingMs <= ProcMarginMs && !ctx.DumpBeforeFightEnd && !ctx.SoloCasualBurst))
        {
            return ResolverResult.NoDecision;
        }

        if (burstDsAction == FloodOfDarkness && DarkKnightMicroRollout.ShouldHoldFloodForEdge(ctx.BuildMiniState()))
            return ResolverResult.NoDecision;

        var burstMpFloor = ShouldReserveMpForBlackestNight(ctx.Frame, ctx.Level, ctx.Timeline, ctx.TimelineNowMs, ctx.DumpBeforeFightEnd)
            ? DarkArtsMpCost + MpPoolReserve
            : DarkArtsMpCost;
        return ctx.HasDarkArts || ctx.Mp >= burstMpFloor
            ? DarksideIntent(burstDsAction, ctx.Hostile)
            : ResolverResult.NoDecision;
    }

    private static bool ShouldReserveMpForBlackestNight(
        ICombatFrame frame,
        byte level,
        AcrTimelineView? timeline,
        long timelineNowMs,
        bool dumpBeforeFightEnd)
    {
        if (!frame.AutoMitigationEnabled
            || level < TheBlackestNightLevel
            || dumpBeforeFightEnd
            || HasStatus(frame, TheBlackestNightStatus)
            || FrameQuery.RecentlyUsedAction(frame, TheBlackestNight.Key, 1_500))
        {
            return false;
        }

        var impactInMs = long.MaxValue;
        if (TankMitigationQuery.TryFindIncomingBossTankBuster(frame, TankMitigationQuery.DefaultBossBusterLeadMs, out var boss, out var selfBusterMs)
            && (timeline is null
                || !timeline.TryMatchCastEvent(boss.CastActionId ?? 0, out var matched)
                || matched?.Kind == TimelineEncounterEventKind.TankBuster))
        {
            impactInMs = selfBusterMs;
        }

        if (HealerThreatQuery.TryFindIncomingTankBuster(
                frame,
                timeline,
                timelineNowMs,
                TankMitigationQuery.DefaultBossBusterLeadMs,
                SupportRange,
                out _,
                out var partyOrTimelineBusterMs,
                out _)
            && partyOrTimelineBusterMs < impactInMs)
        {
            impactInMs = partyOrTimelineBusterMs;
        }

        if (impactInMs == long.MaxValue)
            return false;

        return FrameQuery.ActionReadyForExplicitTarget(frame, TheBlackestNight.Key)
            || FrameQuery.ActionReadySoon(frame, TheBlackestNight.Key, Math.Max(0L, impactInMs - 650));
    }

    private static ResolverResult DarksideIntent(in ActionCatalogEntry action, ActionTarget hostile) =>
        IntentBuild.Ogcd(action.Key, target: hostile);
}
