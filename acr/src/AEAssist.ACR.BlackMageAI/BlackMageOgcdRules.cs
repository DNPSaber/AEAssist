using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.BlackMage.BlackMageActions;
using static AEAssist4.Jobs.BlackMage.BlackMageJobFacts;

namespace AEAssist.ACR.BlackMageAI;

/// <summary>黑魔法师 oGCD 纯优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class BlackMageOgcdRules
{
    private const long TargetLostTransposeDebounceMs = 1_500;

    /// <summary>自顶向下求值的静态 oGCD 优先级规则表。</summary>
    public static readonly PriorityRule<BlackMageContext>[] Rules =
    [
        new("blm.ogcd.transpose-target-lost", TransposeTargetLost),
        new("blm.ogcd.manafont", ManafontRule),
        new("blm.ogcd.transpose-endgame", TransposeEndgame),
        new("blm.ogcd.transpose-aoe", TransposeAoe),
        new("blm.ogcd.ley-lines", LeyLinesRule),
        new("blm.ogcd.amplifier", AmplifierRule),
        new("blm.ogcd.triplecast", TriplecastRule),
        new("blm.ogcd.potion", BurstPotion),
        new("blm.ogcd.swiftcast", SwiftcastRule),
        new("blm.ogcd.transpose-firestarter", TransposeFirestarter),
        new("blm.ogcd.transpose-low-level", TransposeLowLevel),
    ];

    /// <summary>按优先级链评估黑魔法师 oGCD 动作，并输出命中的稳定规则标识。</summary>
    public static ResolverResult Evaluate(in BlackMageContext ctx, out string? matchedRuleId)
    {
        if (ctx.PrecombatOgcdBlocked)
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        return PriorityChain.Evaluate(Rules, in ctx, out matchedRuleId);
    }

    // 0. 战斗中失目标防抖：失目标超过阈值时用星灵移位从星极火切回灵极冰。
    private static ResolverResult TransposeTargetLost(in BlackMageContext ctx)
    {
        if (ctx.HasTarget)
            return ResolverResult.NoDecision;

        var targetLostMs = ctx.TrackerSnapshot.TargetLostDurationMs;
        if (ctx.InCombat
            && targetLostMs >= TargetLostTransposeDebounceMs
            && ctx.Gauge.InAstralFire
            && ctx.Level >= UmbralSoulLevel
            && ctx.Gauge.AstralSoulStacks < AstralSoulCap
            && ctx.Ready(Transpose))
        {
            return SelfOgcd(Transpose, allowIdle: true);
        }

        return ResolverResult.NoDecision;
    }

    // 1. 魔泉：星极火耗尽魔力且不覆盖 6 层星极魂时立即补满 10000 MP + 3 灵极心 + 悖论 + 云砧；副本残血小怪保留。
    private static ResolverResult ManafontRule(in BlackMageContext ctx) =>
        ctx.HasTarget && ctx.InCombat && ctx.CanUseManafontNow
            ? SelfOgcd(Manafont, allowIdle: true)
            : ResolverResult.NoDecision;

    // 1.2. 终战/停手最后 5–6 GCD 微搜索要求星灵移位抢出瞬发悖论或火苗爆炎。
    private static ResolverResult TransposeEndgame(in BlackMageContext ctx)
    {
        if (!ctx.HasTarget
            || !ctx.InCombat
            || ctx.PrecombatEngaging
            || ctx.AoeOrCleave
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Transpose.Key, BlackMageTrackerSnapshot.TransposeEffectGraceMs)
            || !ctx.Ready(Transpose))
        {
            return ResolverResult.NoDecision;
        }

        var mini = ctx.MiniState;
        return BlackMageMicroRollout.ShouldWeaveEndgameTranspose(in mini)
            ? SelfOgcd(Transpose, allowIdle: true)
            : ResolverResult.NoDecision;
    }

    // 1.5. 群体/2 目标灵极冰 III 就绪时，用星灵移位切入星极火 I 直打核爆 + 耀星（优于火二/炎）。
    private static ResolverResult TransposeAoe(in BlackMageContext ctx) =>
        ctx.ShouldAoETranspose
        && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Transpose.Key, BlackMageTrackerSnapshot.TransposeEffectGraceMs)
            ? SelfOgcd(Transpose, allowIdle: true)
            : ResolverResult.NoDecision;

    // 2. 黑魔纹：开场或团辅窗口/不溢出 2 层充能时释放，停手/终战前与 4 人本 Boss 极残血保留；副本小怪站定且健康波次才开启。
    private static ResolverResult LeyLinesRule(in BlackMageContext ctx)
    {
        var minLeyLinesWindowMs = Math.Max(10_000L, ctx.GcdMs * 4L);
        if (!ctx.HasTarget
            || !ctx.InCombat
            || ctx.Frame.BurstDisabled
            || ctx.IsUntimedDungeonBossFinish
            || ctx.Level < LeyLinesLevel
            || ctx.LeyLinesActive
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, LeyLines.Key, 1_500)
            || ctx.Moving
            || FrameQuery.IsPositionUnsafe(ctx.Frame)
            || ctx.TimelineBurstHold
            || ctx.NextDowntimeInMs <= minLeyLinesWindowMs
            || ctx.FightRemainingMs <= minLeyLinesWindowMs
            || !ctx.Gauge.InAstralFire
            || !(ctx.HasFireCastAhead || ctx.Mp >= DespairMinMp || (ctx.Level >= FlareStarLevel && ctx.Gauge.AstralSoulStacks >= AstralSoulCap))
            || !ctx.Ready(LeyLines))
        {
            return ResolverResult.NoDecision;
        }

        // 开场首轮刚入火尚未打出炽炎时（AS=0）：让位给详述与三连咏唱双插，解放后续 3 发瞬发炽炎无损织入黑魔纹与爆发药。
        if (ctx.IsFreshBurstOpen
            && ctx.Gauge.AstralSoulStacks == 0
            && !ctx.TriplecastActive
            && !ctx.AoeOrCleave
            && !ctx.IsDungeonTrash
            && ShouldDeferOpeningLeyLines(in ctx))
        {
            return ResolverResult.NoDecision;
        }

        ref readonly var tune = ref BlackMageTuning.Active;
        var capGuardMs = (long)Math.Round(tune.LeyLinesCapGuardMs);
        bool llOpen;
        if (ctx.IsDungeonTrash && ctx.SaveBurst)
        {
            var llAction = FrameQuery.Action(ctx.Frame, LeyLines.Key);
            var chargeReady = (llAction?.MaximumCharges ?? 1) < 2
                || (llAction?.CurrentCharges ?? 0) >= 2
                || WillCap(ctx.Frame, LeyLines, capGuardMs);
            llOpen = ctx.TrackerSnapshot.IsSettled(ctx.Frame, 1_500)
                && ctx.CircleHits >= 3
                && ctx.PackAvgHpPercent >= 45
                && chargeReady;
        }
        else
        {
            var llAction = FrameQuery.Action(ctx.Frame, LeyLines.Key);
            var nextChargeMs = llAction?.NextChargeRemainingMs ?? 0;
            var nextBurstInMs = NextBurstStartInMs(in ctx);
            var freshFirePhase = BlackMageMicroRollout.EstimateUsefulFireGcdsRemaining(ctx.MiniState) >= (int)Math.Round(tune.LeyLinesMinUsefulFireGcds);
            var slackMs = (long)Math.Round(tune.LeyLinesSpareChargeSlackMs);
            var noUpcomingBurst = nextBurstInMs == long.MaxValue;
            var spareChargeForNextBurst = (llAction?.CurrentCharges ?? 0) >= 1
                && freshFirePhase
                && ctx.NextDowntimeInMs > Math.Max(15_000L, ctx.GcdMs * 6L)
                && ctx.FightRemainingMs > Math.Max(18_000L, ctx.GcdMs * 7L)
                && (noUpcomingBurst
                    || nextChargeMs <= nextBurstInMs + slackMs
                    || ctx.FightRemainingMs <= nextBurstInMs + 10_000);
            llOpen = ctx.InBurstOpenPhase || BlackMageMicroRollout.ResolveEffectiveRaidBurst(in ctx).RemainingMs > 0 || !RaidBuffQuery.HasPartyBuffer(ctx.Frame)
                || WillCap(ctx.Frame, LeyLines, capGuardMs) || ctx.FightRemainingMs <= (long)Math.Round(tune.LeyLinesEndFightDumpMs)
                || spareChargeForNextBurst;
        }

        return llOpen ? SelfOgcd(LeyLines) : ResolverResult.NoDecision;
    }

    // 2.5. 爆发药（可选开关，双数分钟团辅落地或临近开窗时在详述/三连之后织入）。
    private static ResolverResult BurstPotion(in BlackMageContext ctx)
    {
        var potionExpMs = (long)Math.Round(BlackMageTuning.Active.PotionExpectedInMaxMs);
        var effectiveRaid = BlackMageMicroRollout.ResolveEffectiveRaidBurst(in ctx);
        var inHighBuff = effectiveRaid.RemainingMs > 0;
        var buffAligned = RaidBuffQuery.HasPartyBuffer(ctx.Frame)
            ? (inHighBuff || (effectiveRaid.ExpectedInMs is { } expMs && expMs <= potionExpMs))
            : (ctx.LeyLinesActive
                || inHighBuff
                || FrameQuery.RecentlyUsedAction(ctx.Frame, Manafont.Key, 15_000)
                || (ctx.Level < LeyLinesLevel && ctx.Gauge.InAstralFire));
        if (ctx.HasTarget
            && ctx.InCombat
            && SettingQuery.ReadBoolOrDefault(ctx.ResolverContext, BlackMageSettings.Potion, false)
            && !ctx.IsUntimedDungeonBossFinish
            && !ctx.TimelineBurstHold
            && ctx.InPotionBurstWindow
            && buffAligned
            && BurstPotionGuard.CanUse(ctx.Frame, Potion.Key, ctx.FightRemainingMs, ctx.NextDowntimeInMs, BlackMageMicroRollout.IsBossOrHighEndTarget(in ctx)))
        {
            return IntentBuild.Potion(Potion.Key);
        }

        return ResolverResult.NoDecision;
    }

    // 3. 详述：非满层通晓且处于星极火/灵极冰时卡 CD 释放；濒死小怪波次避免溢层浪费。
    private static ResolverResult AmplifierRule(in BlackMageContext ctx)
    {
        if (!ctx.HasTarget
            || !ctx.InCombat
            || ctx.Level < AmplifierLevel
            || !(ctx.Gauge.InAstralFire || ctx.Gauge.InUmbralIce)
            || ctx.Gauge.PolyglotStacks >= ctx.MaxPolyglot
            || ctx.FightRemainingMs <= 6_000
            || (ctx.IsDungeonTrash && ctx.SaveBurst && ctx.PackDying && ctx.Gauge.PolyglotStacks >= ctx.MaxPolyglot - 1)
            || !ctx.Ready(Amplifier))
        {
            return ResolverResult.NoDecision;
        }

        return SelfOgcd(Amplifier);
    }

    // 4. 三连咏唱：移动/读条受限急需瞬发（且无现成瞬发、非小怪残血、非即刻更合适），或爆发/充能防溢出窗口（核验下发确需读条）。
    private static ResolverResult TriplecastRule(in BlackMageContext ctx)
    {
        if (!ctx.HasTarget)
            return ResolverResult.NoDecision;

        if (!IsTriplecastReady(in ctx))
            return ResolverResult.NoDecision;

        var swiftReady = IsSwiftcastReady(in ctx);
        var hasReadyInstantForMovement = HasReadyInstantForMovement(in ctx);

        if (ctx.Moving)
        {
            var preferSwiftOverTriple = !ctx.HasFireCastAhead && swiftReady;
            if (!hasReadyInstantForMovement && !ctx.TransposePending
                && !(ctx.IsDungeonTrash && ctx.SaveBurst && ctx.PackDying)
                && !preferSwiftOverTriple)
                return SelfOgcd(Triplecast, allowIdle: true);
            return ResolverResult.NoDecision;
        }

        EvaluateStationaryNextGcd(in ctx, hasReadyInstantForMovement, out var nextGcdNeedsCast, out var nextGcdBlockedByMaxCastTime);
        var windowRescueInstant = NeedsWindowEndInstant(in ctx, hasReadyInstantForMovement);
        var castBlockedInstantNeeded = (nextGcdBlockedByMaxCastTime && !hasReadyInstantForMovement || windowRescueInstant)
            && !ctx.TransposePending
            && !(ctx.IsDungeonTrash && ctx.SaveBurst && ctx.PackDying);

        if (ctx.InCombat && !(ctx.IsDungeonTrash && ctx.SaveBurst && ctx.PackDying) && !ctx.IsUntimedDungeonBossFinish)
        {
            var shouldBurstTriple = ctx.HasFireCastAhead
                && (nextGcdNeedsCast || nextGcdBlockedByMaxCastTime)
                && !ctx.OgcdDowntimeImminent
                && ctx.FightRemainingMs > Math.Max(5_500L, ctx.GcdMs * 5L / 2)
                && (BlackMageMicroRollout.ResolveEffectiveRaidBurst(in ctx).RemainingMs > 0 || ctx.LeyLinesActive || ctx.InBurstOpenPhase
                    || WillCap(ctx.Frame, Triplecast, Math.Max(7_500L, (long)(ctx.GcdMs * BlackMageTuning.Active.TripleCapGuardGcds)))
                    || (ctx.IsDungeonTrash && ctx.Aoe && ctx.HasHealthyPack));
            if (shouldBurstTriple)
                return SelfOgcd(Triplecast, allowIdle: nextGcdBlockedByMaxCastTime);
        }

        if (castBlockedInstantNeeded && !swiftReady)
            return SelfOgcd(Triplecast, allowIdle: true);

        return ResolverResult.NoDecision;
    }

    // 5. 即刻咏唱：移动/读条受限兜底（含无属性开怪）或星极火中卡 CD 加速确需读条法术；不与火苗星灵移位后的瞬发爆炎冲突。
    private static ResolverResult SwiftcastRule(in BlackMageContext ctx)
    {
        if (!ctx.HasTarget || !IsSwiftcastReady(in ctx))
            return ResolverResult.NoDecision;

        var hasReadyInstantForMovement = HasReadyInstantForMovement(in ctx);
        if (ctx.Moving)
        {
            if (!hasReadyInstantForMovement && !ctx.TransposePending && !(ctx.IsDungeonTrash && ctx.SaveBurst && ctx.PackDying))
                return SelfOgcd(Swiftcast, allowIdle: true);
            return ResolverResult.NoDecision;
        }

        EvaluateStationaryNextGcd(in ctx, hasReadyInstantForMovement, out var nextGcdNeedsCast, out var nextGcdBlockedByMaxCastTime);
        var windowRescueInstant = NeedsWindowEndInstant(in ctx, hasReadyInstantForMovement);
        var castBlockedInstantNeeded = (nextGcdBlockedByMaxCastTime && !hasReadyInstantForMovement || windowRescueInstant)
            && !ctx.TransposePending
            && !(ctx.IsDungeonTrash && ctx.SaveBurst && ctx.PackDying);

        if (castBlockedInstantNeeded)
            return SelfOgcd(Swiftcast, allowIdle: true);

        if (ctx.InCombat && !(ctx.IsDungeonTrash && ctx.SaveBurst && ctx.PackDying)
            && !(ctx.Gauge.InAstralFire && ctx.Gauge.AstralFireStacks < ElementStackCap && ctx.Firestarter)
            && ctx.HasFireCastAhead && nextGcdNeedsCast && !ctx.OgcdDowntimeImminent
            && ctx.FightRemainingMs > Math.Max(3_800L, ctx.GcdMs * 2L))
            return SelfOgcd(Swiftcast);

        return ResolverResult.NoDecision;
    }

    // 5.5. 灵极冰补齐资源并打完冰悖论后（含非标跳过冰四或未满冰层直接星灵移位分支），持有火苗时用星灵移位切入星极火 I 打火苗爆炎（1.4x 增伤）。
    private static ResolverResult TransposeFirestarter(in BlackMageContext ctx)
    {
        if (!ctx.HasTarget
            || !ctx.InCombat
            || ctx.Aoe
            || ctx.Level < FireIIILevel
            || ctx.Level < TransposeLevel
            || !ctx.Gauge.InUmbralIce
            || !(ctx.EffectiveIceMp >= 9_000 || ctx.IceMpPending)
            || !ctx.Firestarter
            || (ctx.Level >= ParadoxLevel && ctx.Gauge.IsParadoxActive)
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Transpose.Key, BlackMageTrackerSnapshot.TransposeEffectGraceMs)
            || !ctx.Ready(Transpose))
        {
            return ResolverResult.NoDecision;
        }

        var mini = ctx.MiniState;
        var fullIceReady = ctx.Gauge.UmbralIceStacks >= ElementStackCap
            && (ctx.Level < BlizzardIVLevel
                || ctx.Gauge.UmbralHearts >= UmbralHeartCap
                || ctx.IceHeartsPending
                || BlackMageMicroRollout.ShouldLeaveIceEarlyWithoutBlizzardIV(in mini));
        var incompleteIceReady = ctx.Gauge.UmbralIceStacks < ElementStackCap
            && BlackMageMicroRollout.ShouldTransposeIncompleteIceWithFirestarter(in mini);

        return fullIceReady || incompleteIceReady
            ? SelfOgcd(Transpose, allowIdle: true)
            : ResolverResult.NoDecision;
    }

    // 6. 低等级（Lv4–34 习得冰封/爆炎前）使用星灵移位切换火/冰并触发云砧。
    private static ResolverResult TransposeLowLevel(in BlackMageContext ctx)
    {
        if (!ctx.HasTarget
            || !ctx.InCombat
            || ctx.Level >= BlizzardIIILevel
            || ctx.Level < TransposeLevel
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Transpose.Key, BlackMageTrackerSnapshot.TransposeEffectGraceMs)
            || !ctx.Ready(Transpose))
        {
            return ResolverResult.NoDecision;
        }

        if (ctx.Gauge.InAstralFire && ctx.Mp < FireMpCost * 2)
            return SelfOgcd(Transpose);
        if (ctx.Gauge.InUmbralIce && ctx.EffectiveIceMp >= 9_000)
            return SelfOgcd(Transpose);

        return ResolverResult.NoDecision;
    }

    private static bool IsSwiftcastReady(in BlackMageContext ctx) =>
        ctx.Level >= SwiftcastLevel
        && !ctx.SwiftcastActive
        && !ctx.TriplecastActive
        && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Triplecast.Key, 1_500)
        && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Swiftcast.Key, 1_500)
        && ctx.Ready(Swiftcast);

    private static bool IsTriplecastReady(in BlackMageContext ctx) =>
        ctx.Level >= TriplecastLevel
        && !ctx.SwiftcastActive
        && !ctx.TriplecastActive
        && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Triplecast.Key, 1_500)
        && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Swiftcast.Key, 1_500)
        && ctx.Ready(Triplecast);

    private static bool HasReadyInstantForMovement(in BlackMageContext ctx) =>
        ctx.Policy.ForecastGcd(
            ctx.Frame,
            ctx.Target,
            ctx.CircleHits,
            GcdEvalMode.ForecastLosslessInstant,
            ctx.ResolverContext,
            ignoreWorldMaxCastTime: false,
            out _).Outcome == ResolverOutcome.Execute;

    private static void EvaluateStationaryNextGcd(
        in BlackMageContext ctx,
        bool hasReadyInstantForMovement,
        out bool nextGcdNeedsCast,
        out bool nextGcdBlockedByMaxCastTime)
    {
        nextGcdNeedsCast = false;
        nextGcdBlockedByMaxCastTime = false;
        if (ctx.InCombat)
        {
            var nextGcd = ctx.Policy.ForecastGcd(
                ctx.Frame,
                ctx.Target,
                ctx.CircleHits,
                GcdEvalMode.ForecastConstrained,
                ctx.ResolverContext,
                ignoreWorldMaxCastTime: false,
                out _);
            nextGcdNeedsCast = NextGcdNeedsCast(ctx.Frame, in nextGcd, ctx.Firestarter, ctx.Thunderhead);
        }

        if (ctx.WorldMaxCastTimeMs is { } maxCastLimit && !hasReadyInstantForMovement)
        {
            var unconstrainedNextGcd = ctx.Policy.ForecastGcd(
                ctx.Frame,
                ctx.Target,
                ctx.CircleHits,
                GcdEvalMode.ForecastUnconstrained,
                ctx.ResolverContext,
                ignoreWorldMaxCastTime: true,
                out _);
            nextGcdBlockedByMaxCastTime = NextGcdCastTimeMs(
                ctx.Frame, in unconstrainedNextGcd, ctx.Firestarter, ctx.Thunderhead) > maxCastLimit;
        }
    }

    private static long NextGcdCastTimeMs(
        ICombatFrame frame,
        in ResolverResult nextGcd,
        bool firestarter,
        bool thunderhead)
    {
        if (nextGcd.Outcome != ResolverOutcome.Execute)
            return 0;
        var key = nextGcd.Intent.ActionKey;
        if ((firestarter && key == FireIII.Key) || (thunderhead && IsThunderKey(key)))
            return 0;
        return FrameQuery.Action(frame, key)?.CastTimeMs ?? 0;
    }

    private static bool NextGcdNeedsCast(
        ICombatFrame frame,
        in ResolverResult nextGcd,
        bool firestarter,
        bool thunderhead) =>
        NextGcdCastTimeMs(frame, in nextGcd, firestarter, thunderhead) > 0;

    private static bool IsThunderKey(ActionCatalogKey key) =>
        key == Thunder.Key
        || key == ThunderII.Key
        || key == ThunderIII.Key
        || key == ThunderIV.Key
        || key == HighThunder.Key
        || key == HighThunderII.Key;

    private static bool WillCap(ICombatFrame frame, ActionCatalogEntry action, long withinMs) =>
        FrameQuery.Action(frame, action.Key) is { CurrentCharges: { } current, MaximumCharges: { } maximum, NextChargeRemainingMs: var nextMs }
        && (current >= maximum || current == maximum - 1 && nextMs <= withinMs);

    private static bool ShouldDeferOpeningLeyLines(in BlackMageContext ctx)
    {
        var ampPending = ctx.Level >= AmplifierLevel
            && ctx.Gauge.PolyglotStacks < ctx.MaxPolyglot
            && ctx.FightRemainingMs > 6_000
            && ctx.Ready(Amplifier);
        if (ampPending)
            return true;

        if (!IsTriplecastReady(in ctx)
            || ctx.IsUntimedDungeonBossFinish
            || ctx.OgcdDowntimeImminent
            || ctx.FightRemainingMs <= 6_000
            || !ctx.HasFireCastAhead)
        {
            return false;
        }

        var hasReadyInstant = HasReadyInstantForMovement(in ctx);
        EvaluateStationaryNextGcd(in ctx, hasReadyInstant, out var nextGcdNeedsCast, out var nextGcdBlockedByMaxCastTime);
        return nextGcdNeedsCast || nextGcdBlockedByMaxCastTime;
    }

    private static long NextBurstStartInMs(in BlackMageContext ctx)
    {
        if (ctx.Timeline.HasBurstWindows)
            return ctx.Timeline.NextAllowedBurstInMs(ctx.NowMs);
        if (ctx.Raid.ExpectedInMs is { } expectedIn)
            return expectedIn;
        if (ctx.BurstClock.HasObservedBurst)
            return ctx.BurstClock.UntilNextBurstStartMs;
        return long.MaxValue;
    }

    private static bool NeedsWindowEndInstant(in BlackMageContext ctx, bool hasReadyInstantForMovement)
    {
        if (!ctx.InCombat || ctx.InstantReady || !ctx.Gauge.InAstralFire || ctx.PrecombatEngaging)
            return false;

        var mini = ctx.MiniState;
        if (mini.WindowRemainingMs == long.MaxValue || mini.WindowRemainingMs <= 200)
            return false;

        if (BlackMageMicroRollout.IsEndgameSearchActive(in mini))
            return BlackMageMicroRollout.ShouldWeaveEndgameInstant(in mini);

        // 耀星 (900p) 严格高于瞬发绝望 (630p)：临停手读条无法落定时优先用即刻/三连抢出耀星。
        if (ctx.Level >= FlareStarLevel && ctx.Gauge.AstralSoulStacks >= AstralSoulCap)
            return !BlackMageMicroRollout.CanFitCastBeforeWindowEnd(mini.FlareStarCastMs, mini.WindowRemainingMs);

        if (!hasReadyInstantForMovement && ctx.Level >= FireIVLevel && (ctx.Mp ?? 0) >= ctx.NextFireIVCost)
            return !BlackMageMicroRollout.CanFitCastBeforeWindowEnd(mini.FireIVCastMs, mini.WindowRemainingMs);

        return false;
    }

    private static ResolverResult SelfOgcd(ActionCatalogEntry action, bool allowIdle = false) =>
        ResolverResult.Execute(IntentBuild.Ogcd(action.Key, target: ActionTarget.Self).Intent with { AllowIdleOgcd = allowIdle });
}
