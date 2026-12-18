using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Summoner;
using static AEAssist.ACR.SummonerAI.SummonerPolicy;
using static AEAssist4.Jobs.Summoner.SummonerActions;
using static AEAssist4.Jobs.Summoner.SummonerJobFacts;

namespace AEAssist.ACR.SummonerAI;

/// <summary>召唤师 oGCD 纯优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class SummonerOgcdRules
{
    private static readonly PartyBurstOptions BurstWindowOptions = new(
        ExpectedBuffStartMs: 5_000,
        ReactiveBurstEndMs: 25_000,
        CarryHorizonMs: 5_000,
        TimelineSettledStartMs: 5_000,
        MinSettledWindowMs: 15_000,
        ExcludePlayerSource: true,
        AllowNullBossInHighEndDuty: true);

    private static readonly PartyBurstOptions OpenerSupportBurstOptions = BurstWindowOptions with
    {
        AllowNullBossInHighEndDuty = true,
    };

    private static readonly PartyBurstOptions AnchoredBurstWindowOptions = new(
        ExpectedBuffStartMs: 0,
        ReactiveBurstEndMs: 20_000,
        CarryHorizonMs: 5_000,
        TimelineSettledStartMs: 0,
        MinSettledWindowMs: 15_000,
        ExcludePlayerSource: true,
        AllowNullBossInHighEndDuty: true);

    /// <summary>战斗阶段 oGCD 优先级规则表。</summary>
    public static readonly PriorityRule<SummonerContext>[] Rules =
    [
        new("smn.ogcd.searing-light", SearingLightRule),
        new("smn.ogcd.potion", BurstPotion),
        new("smn.ogcd.demi-ogcd", DemiOgcd),
        new("smn.ogcd.searing-flash", SearingFlashRule),
        new("smn.ogcd.mountain-buster", MountainBusterRule),
        new("smn.ogcd.energy-drain", EnergyDrainOrSiphon),
        new("smn.ogcd.aetherflow-spend", AetherflowSpend),
        new("smn.ogcd.lux-solaris", LuxSolarisRule),
        new("smn.ogcd.swiftcast", SwiftcastRule),
    ];

    private static readonly PriorityPhase<SummonerContext>[] Phases =
    [
        PriorityPhase<SummonerContext>.Table(
            static (in SummonerContext ctx) => ctx.HasState && ctx.Frame.Encounter.InCombat == true && ctx.HasTarget,
            Rules),
    ];

    /// <summary>在给定单帧上下文中评估 oGCD 动作，并返回命中规则 ID。</summary>
    public static ResolverResult Evaluate(in SummonerContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases<SummonerContext>(Phases, in ctx, out matchedRuleId);

    // 1. 灼热之光（120 秒团辅）：遵守时间轴爆发窗、停手与双召唤避让；高难/有团辅队友时先开亚灵神并对齐 5s 团辅窗；副本残血小怪及极残血 Boss 保留。
    private static ResolverResult SearingLightRule(in SummonerContext ctx)
    {
        if (!ctx.SearingReady || ctx.SearingPending || ctx.HoldLongBurst || ctx.WaitForAllySearing
            || ctx.TimelineBurstHold || ctx.DowntimeBurstHold || ctx.FightRemainingMs <= 8_000)
            return ResolverResult.NoDecision;

        if (ctx.Gauge.SummonRemainingMs <= 0
            && !(ctx.Frame.ExecutionWindow.SecondHalfOpen || ctx.Frame.ExecutionWindow.CanSubmitIdleOgcd))
            return ResolverResult.NoDecision;

        var partyOrHighEnd = RaidBuffQuery.HasPartyBuffer(ctx.Frame) || ctx.Frame.Encounter.IsHighEndDuty == true;
        if (partyOrHighEnd && ctx.Level >= AetherchargeLevel && ctx.Gauge.SummonRemainingMs <= 0 && DemiCooldown(ctx.Frame) <= 3_500)
            return ResolverResult.NoDecision;

        if (partyOrHighEnd && !ctx.Pack.IsDungeonTrash && ctx.Gauge.SummonRemainingMs > 4_000
            && ShouldHoldSearingForOpenerOrSupport(in ctx))
            return ResolverResult.NoDecision;

        return ctx.Gauge.SummonRemainingMs > 0 || DemiCooldown(ctx.Frame) <= 2_500 || ctx.RawSearingCd == 0
            ? SelfOgcd(SearingLight, allowIdle: true)
            : ResolverResult.NoDecision;
    }

    // 1.5. 爆发药（可选开关，双数分钟灼热之光或烈日巴哈姆特窗口开启）。
    private static ResolverResult BurstPotion(in SummonerContext ctx)
    {
        if (ctx.SearingPending
            || !SettingQuery.ReadBoolOrDefault(ctx.CallbackContext, SummonerSettings.Potion, false)
            || ctx.HoldLongBurst
            || ctx.TimelineBurstHold
            || ctx.DowntimeBurstHold)
        {
            return ResolverResult.NoDecision;
        }

        var clock = ctx.BurstClock;
        ref readonly var options = ref (clock.IsAnchored && !ctx.Policy.Timeline.HasBurstWindows
            ? ref AnchoredBurstWindowOptions
            : ref BurstWindowOptions);
        var raidBuffLeft = ctx.Policy.GetRaidBuffRemainingMs(ctx.Frame, ctx.Target.ObjectId);
        var burst = PartyBurstWindow.Read(
            ctx.Frame,
            ctx.Target,
            ctx.Policy.Timeline,
            ctx.NowMs,
            inOwnBurst: Remaining(ctx.Frame, SearingLightStatus) > 0,
            in options,
            cachedRaidRemainingMs: raidBuffLeft,
            burstClock: clock);
        var inPotionWindow = clock.ObservedBurstCount == 0
            || clock.IsWithinBurstWindow(22_000, preStartMs: 2_500)
            || burst.RemainingMs > 0;
        if (!inPotionWindow)
            return ResolverResult.NoDecision;

        return (Remaining(ctx.Frame, SearingLightStatus) > 0
                || ctx.Gauge.SummonRemainingMs > 0
                || raidBuffLeft > 0
                || ctx.Level < SearingLightLevel)
            && BurstPotionGuard.CanUse(ctx.Frame, Potion.Key, ctx.Target, ctx.FightRemainingMs, ctx.NextDowntimeInMs)
            ? IntentBuild.Potion(Potion.Key)
            : ResolverResult.NoDecision;
    }

    // 2. 亚灵神迸发与核爆 / 苏生之炎。
    private static ResolverResult DemiOgcd(in SummonerContext ctx)
    {
        if (ctx.Gauge.SummonRemainingMs <= 0 || ctx.SearingPending)
            return ResolverResult.NoDecision;

        ref readonly var tune = ref SummonerTuning.Active;
        var searingHoldMaxMs = (long)Math.Round(tune.DemiWaitForSearingMaxMs);
        var partyHoldMaxMs = (long)Math.Round(tune.PartyBurstHoldMaxMs);
        var waitForSearing = !ctx.Pack.IsDungeonTrash
            && !ctx.Frame.BurstDisabled
            && !ctx.HoldLongBurst
            && !ctx.FightEnding
            && !ctx.DowntimeImminent
            && !ctx.TimelineBurstHold
            && !ctx.DowntimeBurstHold
            && !ctx.WaitForAllySearing
            && ctx.FightRemainingMs > 8_000
            && ctx.Level >= SearingLightLevel
            && Remaining(ctx.Frame, SearingLightStatus) == 0
            && ctx.SearingCd <= searingHoldMaxMs;
        var waitForDrift = ctx.Gauge.SummonRemainingMs > 4_000 && ShouldWaitForDriftedTeammateBuff(in ctx);
        var waitForBurst = waitForDrift
            || (ctx.Gauge.SummonRemainingMs > 5_000
                && (waitForSearing || ShouldHoldForPartySupport(in ctx, maxHoldMs: partyHoldMaxMs)));
        if (!waitForBurst)
        {
            if (Ready(ctx.Frame, EnkindleSolarBahamut, ctx.NativeTarget))
                return Strike(EnkindleSolarBahamut);
            if (Ready(ctx.Frame, EnkindleBahamut, ctx.NativeTarget))
                return Strike(EnkindleBahamut);
            if (Ready(ctx.Frame, EnkindlePhoenix, ctx.NativeTarget))
                return Strike(EnkindlePhoenix);
            if (Ready(ctx.Frame, Sunflare, ctx.NativeTarget))
                return Strike(Sunflare);
            if (Ready(ctx.Frame, Deathflare, ctx.NativeTarget))
                return Strike(Deathflare);
        }
        if (PickRekindleTarget(ctx.Frame, ctx.Gauge.SummonRemainingMs) is { } rekindleTarget)
            return IntentBuild.Ogcd(Rekindle.Key, target: rekindleTarget);

        return ResolverResult.NoDecision;
    }

    // 3. 灼热之闪（Lv96+）。
    private static ResolverResult SearingFlashRule(in SummonerContext ctx)
    {
        if (ctx.SearingPending || !Ready(ctx.Frame, SearingFlash, ctx.NativeTarget))
            return ResolverResult.NoDecision;

        var partyHoldMaxMs = (long)Math.Round(SummonerTuning.Active.PartyBurstHoldMaxMs);
        if (Remaining(ctx.Frame, SearingFlashReadyStatus) > 6_000
            && (ShouldWaitForDriftedTeammateBuff(in ctx) || ShouldHoldForPartySupport(in ctx, maxHoldMs: partyHoldMaxMs)))
            return ResolverResult.NoDecision;

        return Strike(SearingFlash);
    }

    // 4. 山崩（泰坦奥义，即发避免被下一发黄宝石覆盖）。
    private static ResolverResult MountainBusterRule(in SummonerContext ctx) =>
        !ctx.SearingPending && Ready(ctx.Frame, MountainBuster, ctx.NativeTarget) ? Strike(MountainBuster) : ResolverResult.NoDecision;

    // 5. 能量吸收 / 能量抽取（60 秒填充以太超流；副本残血小怪及极残血 Boss 保留；开场/2m 灼热之光临近时短等对齐）。
    private static ResolverResult EnergyDrainOrSiphon(in SummonerContext ctx)
    {
        if (ctx.Gauge.AetherflowStacks > 0 || ctx.HoldLongBurst || ctx.SearingPending)
            return ResolverResult.NoDecision;

        var partyHoldMaxMs = (long)Math.Round(SummonerTuning.Active.PartyBurstHoldMaxMs);
        if (!ctx.Pack.IsDungeonTrash && !ctx.Frame.BurstDisabled && !ctx.FightEnding && !ctx.DowntimeImminent
            && ctx.FightRemainingMs > 15_000
            && (ShouldWaitForDriftedTeammateBuff(in ctx)
                || ShouldHoldForPartySupport(in ctx, maxHoldMs: partyHoldMaxMs)
                || (ctx.Level >= SearingLightLevel && ctx.SearingCd > 0 && ctx.SearingCd <= partyHoldMaxMs && !ctx.WaitForAllySearing)))
            return ResolverResult.NoDecision;

        if (ctx.Hits5 >= 3 && Ready(ctx.Frame, EnergySiphon, ctx.NativeTarget))
            return Strike(EnergySiphon);
        if (Ready(ctx.Frame, EnergyDrain, ctx.NativeTarget))
            return Strike(EnergyDrain);

        return ResolverResult.NoDecision;
    }

    // 6. 以太超流消耗：坏死爆发 / 溃烂爆发 / 痛苦核爆（1m 留豆至 2m 灼热之光/团辅内打出，并防能量吸收溢出）。
    private static ResolverResult AetherflowSpend(in SummonerContext ctx)
    {
        if (ctx.Gauge.AetherflowStacks <= 0 || ctx.AetherflowSpendPending || ctx.SearingPending)
            return ResolverResult.NoDecision;

        ref readonly var tune = ref SummonerTuning.Active;
        var searingLeft = Remaining(ctx.Frame, SearingLightStatus);
        var raidBuffLeft = ctx.Policy.GetRaidBuffRemainingMs(ctx.Frame, ctx.Target.ObjectId);
        var poolMaxCdMs = (long)Math.Round(tune.AetherflowPoolMaxCdMs);
        var edCapGuardMs = (long)Math.Round(tune.AetherflowEdCapGuardMs);
        var demiWaitSearingMs = (long)Math.Round(tune.DemiWaitForSearingMaxMs);
        var edCd = FrameQuery.Action(ctx.Frame, EnergyDrain.Key)?.CooldownRemainingMs ?? 0;

        var waitForSearingInRaidBuff = raidBuffLeft > 0
            && searingLeft == 0
            && !ctx.Frame.BurstDisabled
            && !ctx.HoldLongBurst
            && !ctx.Pack.IsDungeonTrash
            && !ctx.FightEnding
            && !ctx.DowntimeImminent
            && !ctx.TimelineBurstHold
            && !ctx.DowntimeBurstHold
            && ctx.Level >= SearingLightLevel
            && !ctx.WaitForAllySearing
            && ctx.SearingCd > 0
            && ctx.SearingCd <= demiWaitSearingMs
            && raidBuffLeft > ctx.SearingCd + 2_500
            && edCd > edCapGuardMs
            && ctx.FightRemainingMs > ctx.SearingCd + 5_000;
        if (waitForSearingInRaidBuff)
            return ResolverResult.NoDecision;

        if (edCd > edCapGuardMs && ShouldWaitForDriftedTeammateBuff(in ctx))
            return ResolverResult.NoDecision;

        var inBuff = searingLeft > 0 || raidBuffLeft > 0;
        var canReachNextBurst = ctx.FightRemainingMs != long.MaxValue
            ? ctx.FightRemainingMs > ctx.SearingCd + 5_000
            : ctx.Hits5 < 3;
        var searingPending = !ctx.Frame.BurstDisabled
            && !ctx.HoldLongBurst
            && !ctx.Pack.IsDungeonTrash
            && !ctx.DowntimeBurstHold
            && ctx.Level >= SearingLightLevel
            && canReachNextBurst
            && ((ctx.SearingReady && !ctx.WaitForAllySearing && !ctx.TimelineBurstHold)
                || (ctx.SearingCd > 0 && ctx.SearingCd <= poolMaxCdMs && (edCd > edCapGuardMs || ctx.SearingCd <= 5_000)));
        var shouldPool = !ctx.Frame.BurstDisabled
            && !ctx.FightEnding
            && (!ctx.DowntimeImminent || edCd > 12_000)
            && !inBuff
            && searingPending;

        if (shouldPool)
            return ResolverResult.NoDecision;

        var usePainflare = ctx.Level >= PainflareLevel && ctx.Hits5 >= (ctx.Level >= NecrotizeLevel ? 3 : 2);
        if (usePainflare && Ready(ctx.Frame, Painflare, ctx.NativeTarget))
            return Strike(Painflare);
        if (TryReadyResolvedAny(ctx.Frame, Fester, ctx.NativeTarget, forecast: false, out _))
            return Strike(Fester);

        return ResolverResult.NoDecision;
    }

    private static bool ShouldWaitForDriftedTeammateBuff(in SummonerContext ctx)
    {
        var driftWaitMs = (long)Math.Round(SummonerTuning.Active.BuffDriftWaitMaxMs);
        if (driftWaitMs <= 0
            || !ctx.HasObservedTeammateRaidBuff
            || ctx.Pack.IsDungeonTrash
            || ctx.Frame.BurstDisabled
            || ctx.FightEnding
            || ctx.DowntimeImminent
            || ctx.TimelineBurstHold
            || ctx.DowntimeBurstHold
            || !RaidBuffQuery.HasPartyBuffer(ctx.Frame))
        {
            return false;
        }

        var raidBuffLeft = ctx.Policy.GetRaidBuffRemainingMs(ctx.Frame, ctx.Target.ObjectId);
        if (raidBuffLeft > 0)
            return false;

        var sinceLastTeammate = ctx.SinceLastTeammateRaidBuffMs;
        if (sinceLastTeammate < 110_000)
            return false;

        var searingLeft = Remaining(ctx.Frame, SearingLightStatus);
        if (searingLeft > 0)
            return SearingLightDurationMs - searingLeft < driftWaitMs;

        return ctx.SearingCd <= driftWaitMs;
    }

    private static bool ShouldHoldForPartySupport(
        in SummonerContext ctx,
        long maxHoldMs,
        bool allowNullBossWithoutTimeline = false)
    {
        if (ctx.Pack.IsDungeonTrash || ctx.Frame.BurstDisabled || ctx.FightEnding || ctx.DowntimeImminent
            || !RaidBuffQuery.HasPartyBuffer(ctx.Frame))
            return false;

        var clock = ctx.BurstClock;
        ref readonly var options = ref (clock.IsAnchored && !ctx.Policy.Timeline.HasBurstWindows
            ? ref AnchoredBurstWindowOptions
            : ref (allowNullBossWithoutTimeline && !ctx.Policy.Timeline.HasBurstWindows
                ? ref OpenerSupportBurstOptions
                : ref BurstWindowOptions));
        var raidBuffLeft = ctx.Policy.GetRaidBuffRemainingMs(ctx.Frame, ctx.Target.ObjectId);
        var burst = PartyBurstWindow.Read(
            ctx.Frame,
            ctx.Target,
            ctx.Policy.Timeline,
            ctx.NowMs,
            inOwnBurst: Remaining(ctx.Frame, SearingLightStatus) > 0,
            in options,
            cachedRaidRemainingMs: raidBuffLeft,
            burstClock: clock);
        return burst.RemainingMs == 0 && burst.ExpectedWithin(maxHoldMs);
    }

    private static bool ShouldHoldSearingForOpenerOrSupport(in SummonerContext ctx)
    {
        var clock = ctx.BurstClock;
        var inOpening = clock.ObservedBurstCount == 0
            || (clock.ObservedBurstCount == 1 && clock.SinceLastBurstStartMs is >= 0 and < 4_500);
        return inOpening
            && (RaidBuffQuery.HasPartyBuffer(ctx.Frame)
                ? ShouldHoldForPartySupport(in ctx, maxHoldMs: 4_500, allowNullBossWithoutTimeline: true)
                : ctx.Gauge.SummonRemainingMs > 10_500);
    }

    // 7. 日光普照（Lv100 烈日巴哈附赠群体治疗能力技，有治疗需求或临期时施放）。
    private static ResolverResult LuxSolarisRule(in SummonerContext ctx) =>
        ctx.Level >= LuxSolarisLevel && Ready(ctx.Frame, LuxSolaris)
        && (Remaining(ctx.Frame, LuxSolarisReadyStatus) is > 0 and <= 6_000 || AnyAllyInjured(ctx.Frame, LuxSolarisRadius))
            ? SelfOgcd(LuxSolaris)
            : ResolverResult.NoDecision;

    // 8. 即刻咏唱：非移动/条件安全时优先配合螺旋气流读条，移动时由多模态前瞻核验不抢占已有无损瞬发。
    private static ResolverResult SwiftcastRule(in SummonerContext ctx)
    {
        if (Remaining(ctx.Frame, SwiftcastStatus) > 0 || !Ready(ctx.Frame, Swiftcast))
            return ResolverResult.NoDecision;

        var losslessInstant = ctx.Policy.PickGcd(
            ctx.Frame,
            GcdEvalMode.ForecastLosslessInstant,
            out _,
            ctx.Target,
            ctx.Hits5,
            ctx.Hits8,
            ctx.CallbackContext);
        var unconstrained = ctx.Policy.PickGcd(
            ctx.Frame,
            GcdEvalMode.ForecastUnconstrained,
            out _,
            ctx.Target,
            ctx.Hits5,
            ctx.Hits8,
            ctx.CallbackContext);

        var swiftForGaruda = !ctx.Frame.HoldCasts
            && HasStatus(ctx.Frame, GarudasFavorStatus)
            && ctx.SlipstreamWindowValid
            && unconstrained.Outcome == ResolverOutcome.Execute
            && unconstrained.Intent.ActionKey == Slipstream.Key
            && (FrameQuery.Action(ctx.Frame, Slipstream.Key)?.CastTimeMs ?? SlipstreamCastMs) > 0;

        var movingWithoutInstant = ctx.Moving
            && losslessInstant.Outcome == ResolverOutcome.NoDecision
            && unconstrained.Outcome == ResolverOutcome.Execute
            && !(ctx.Pack.IsDungeonTrash && ctx.SaveBurst && ctx.Pack.IsDyingPack())
            && !ctx.HoldDyingBossBurst;

        return swiftForGaruda || movingWithoutInstant
            ? SelfOgcd(Swiftcast, allowIdle: movingWithoutInstant)
            : ResolverResult.NoDecision;
    }

    private static ActionTarget? PickRekindleTarget(ICombatFrame frame, long summonRemainingMs)
    {
        if (!Ready(frame, Rekindle))
            return null;

        PartyMemberSnapshot? lowest = null;
        var lowestPct = int.MaxValue;
        foreach (ref readonly var ally in frame.Party.Span)
        {
            if (ally.ObjectId == 0 || ally.IsDead == true)
                continue;
            if (ally.ObjectId != frame.Player.ObjectId
                && !TargetQuery.CanReach(frame, Rekindle.Key, ally.ObjectId,
                    ally.PositionYalms is null || FrameQuery.HitboxDistanceYalms(frame.Player, ally) is <= SupportRange))
                continue;
            var pct = FrameQuery.HpPercent(ally) ?? 100;
            if (pct < lowestPct)
            {
                lowestPct = pct;
                lowest = ally;
            }
        }

        if (lowest is { } allyTarget && lowestPct < 95)
        {
            return allyTarget.ObjectId == frame.Player.ObjectId
                ? ActionTarget.Self
                : ActionTarget.ForObjectId(allyTarget.ObjectId);
        }

        // 不死鸟即将结束时即使全员满血也及时消耗苏生之炎，避免浪费治疗/护盾效果。
        if (summonRemainingMs <= 6_000)
        {
            return lowest is { ObjectId: var id } && id != frame.Player.ObjectId
                ? ActionTarget.ForObjectId(id)
                : ActionTarget.Self;
        }

        return null;
    }

    private static bool AnyAllyInjured(ICombatFrame frame, float radius)
    {
        if (FrameQuery.HpPercent(frame.Player) is < 95)
            return true;
        foreach (ref readonly var ally in frame.Party.Span)
        {
            if (ally.ObjectId == 0 || ally.IsDead == true)
                continue;
            if (FrameQuery.HpPercent(ally) is < 95
                && (ally.PositionYalms is null || FrameQuery.HitboxDistanceYalms(frame.Player, ally) <= radius))
                return true;
        }
        return false;
    }
}
