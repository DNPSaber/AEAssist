using AEAssist.ACR.BardAI.Core;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Bard;

namespace AEAssist.ACR.BardAI.Rules;

/// <summary>诗人 oGCD 分层纯优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
public static class BardOgcdRules
{
    private const long PrePullPotionLeadWindowMs = 1_500;
    private const long PotionWindowTailMs = 10_000;
    private const long BurstWindowMinTailMs = 8_000;
    private const long SidewinderHoldForBurstMs = 10_000;
    private const long HeartbreakPoolBeforeBurstMs = 36_000;
    private const long HeartbreakNearCapMs = 3_000;
    private const long PreCutFlushLeadMs = 3_000;
    private const long StandardSongMs = BardJobFacts.SongDurationMs - BardRuntimeState.StandardSongCutLeadMs;
    private const long OpeningPhaseDurationMs = 15_000;
    private const long TwoStackPpTickRiskMs = 1_200;
    private const long HeartbreakHoldPreBurstGcdMs = 1_500;

    private static readonly PriorityRule<BardContext>[] SongCycleRules =
    [
        new("ogcd.pre-cut-pitch-perfect", PreCutPitchPerfectFlush),
        new("ogcd.song-cycle", SongCycle),
    ];

    private static readonly PriorityRule<BardContext>[] OffensiveOgcdRules =
    [
        new("ogcd.pitch-perfect", PitchPerfect),
        new("ogcd.empyreal-arrow", EmpyrealArrow),
        new("ogcd.sidewinder", Sidewinder),
        new("ogcd.heartbreak-or-rain-of-death", HeartbreakOrRainOfDeath),
    ];

    /// <summary>分层路由求值的静态 oGCD 优先级阶段表。</summary>
    public static readonly PriorityPhase<BardContext>[] Phases =
    [
        PriorityPhase<BardContext>.Rule(
            "ogcd.pre-pull-guard",
            PrePullGuard,
            guard: static (in BardContext ctx) => ctx.IsPrePull),
        PriorityPhase<BardContext>.Rule(
            "ogcd.auto-cleanse",
            BardDefensiveRules.SelectAutoWardensPaean,
            guard: static (in BardContext ctx) => ctx.AutoCleanseEnabled && ctx.Frame.Encounter.InCombat == true),
        PriorityPhase<BardContext>.Rule(
            "ogcd.burst-potion",
            BurstPotion,
            guard: static (in BardContext ctx) => ctx.Targets.HasPrimary || ctx.Control.HasRequestedPotion(ctx.SampledAtMs)),
        PriorityPhase<BardContext>.Table(CanEvaluateSongCycle, SongCycleRules),
        PriorityPhase<BardContext>.Rule("ogcd.burst-head", BurstHeadAlignment, CanEvaluateBurstHead),
        PriorityPhase<BardContext>.Table(
            guard: static (in BardContext ctx) => ctx.Targets.HasPrimary,
            OffensiveOgcdRules),
    ];

    /// <summary>在给定帧上下文中按分层优先级链评估 oGCD 动作，并返回命中规则 ID。</summary>
    public static ResolverResult Evaluate(in BardContext ctx, out string? matchedRuleId)
    {
        if (!ctx.Forecast && !ctx.CanSubmitOgcd)
        {
            if (ctx.CanSubmitIdleOgcd)
                return EvaluateIdleExplicitCommands(in ctx, out matchedRuleId);

            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        return PriorityChain.EvaluatePhases<BardContext>(Phases, in ctx, out matchedRuleId);
    }

    internal static ResolverResult EvaluateIdleExplicitCommands(in BardContext ctx, out string? matchedRuleId)
    {
        if (ctx.Control.HasRequestedPotion(ctx.SampledAtMs))
        {
            var potionResult = TryExplicitPotion(in ctx, prePull: false);
            if (potionResult.Outcome == ResolverOutcome.Execute)
            {
                matchedRuleId = "ogcd.burst-potion";
                return potionResult;
            }
        }

        if (ctx.Control.HasRequestedSongCut(ctx.SampledAtMs) && !ctx.Runtime.RecentlySubmittedSong(ctx.SampledAtMs))
        {
            var songResult = TryExplicitSongCut(in ctx);
            if (songResult.Outcome == ResolverOutcome.Execute)
            {
                matchedRuleId = "ogcd.song-cycle";
                return songResult;
            }
        }

        matchedRuleId = null;
        return ResolverResult.NoDecision;
    }

    private static bool CanEvaluateSongCycle(in BardContext ctx) =>
        ctx.Targets.HasPrimary
        || ctx.Frame.Encounter.InCombat == true
        || ctx.Control.HasRequestedSongCut(ctx.SampledAtMs);

    private static bool CanEvaluateBurstHead(in BardContext ctx) =>
        ctx.Targets.HasPrimary
        && !ctx.BurstBlocked
        && ctx.TimelineBurstAllowed
        && !ctx.SaveBurstOnDyingTrash
        && !ctx.Runtime.IsBurstLockedForRecovery(ctx.SampledAtMs);

    // 1. 倒计时预拉守卫：仅允许显式或尾窗（<=1500ms）自动预喝爆发药（PrePull=true），其余战歌/爆发/伤害能力技一律拦截。
    private static ResolverResult PrePullGuard(in BardContext ctx)
    {
        if (ctx.Control.HasRequestedPotion(ctx.SampledAtMs))
        {
            var manualPrePull = TryExplicitPotion(in ctx, prePull: true);
            if (manualPrePull.Outcome == ResolverOutcome.Execute)
                return manualPrePull;
        }

        if (ctx.PrePullOpenMs is > 0 and <= PrePullPotionLeadWindowMs
            && ctx.AutoPotionEnabled
            && !ctx.BurstBlocked
            && ctx.Targets.HasPrimary
            && !ctx.Runtime.IsPotionOnHold(ctx.SampledAtMs)
            && !ctx.HasPotionBuff
            && !FrameQuery.RecentlyUsedAction(ctx.Frame, BardActions.PotionKey, BurstPotionGuard.HoldMs)
            && ctx.FightRemainingMs > BurstPotionGuard.DefaultMinRemainingMs
            && ctx.NextDowntimeInMs > BurstPotionGuard.DefaultMinRemainingMs
            && IsPotionItemReady(ctx.Frame))
        {
            var primary = ctx.Targets.Primary;
            if (TargetQuery.IsBossOrHighEndTarget(ctx.Frame, in primary))
                return BuildPotionResult(prePull: true, allowIdleOgcd: false);
        }

        return ResolverResult.StopLane;
    }

    // 2. 爆发药：响应手动/时间轴爆发药触发（无主目标停手期也生效），或在开启自动爆发药时对齐双团辅（或单开猛者）并通过 BurstPotionGuard 校验。
    internal static ResolverResult BurstPotion(in BardContext ctx)
    {
        if (ctx.Runtime.IsPotionOnHold(ctx.SampledAtMs))
            return ResolverResult.NoDecision;

        if (!IsPotionItemReady(ctx.Frame))
            return ResolverResult.NoDecision;

        if (ctx.Control.HasRequestedPotion(ctx.SampledAtMs))
            return TryExplicitPotion(in ctx, prePull: false);

        if (!ctx.Targets.HasPrimary
            || !ctx.AutoPotionEnabled
            || ctx.BurstBlocked
            || !ctx.TimelineBurstAllowed
            || ctx.SaveBurstOnDyingTrash
            || ctx.Runtime.IsBurstLockedForRecovery(ctx.SampledAtMs))
        {
            return ResolverResult.NoDecision;
        }

        var bvBlocked = ctx.IsBlocked(BardAction.BattleVoice);
        var ragingMs = ctx.RagingRemainingMs;
        if (ctx.IsCompress1GActive
            && ragingMs == 0
            && !ctx.IsBlocked(BardAction.RagingStrikes)
            && ctx.IsReady(BardAction.RagingStrikes))
        {
            return ResolverResult.NoDecision;
        }

        var alignedWithRaidBuffs = ctx.BattleVoiceRemainingMs >= PotionWindowTailMs
            && ctx.RadiantFinaleRemainingMs >= PotionWindowTailMs;
        var alignedWithRagingOpener = ragingMs >= 16_000
            && !bvBlocked
            && ctx.CooldownRemainingMs(BardAction.BattleVoice) <= 3_000;
        var fallbackAligned = (bvBlocked || ctx.IsBlocked(BardAction.RadiantFinale))
            && ragingMs >= PotionWindowTailMs;
        var finalFightPotion = ctx.FightRemainingMs <= 32_000
            && ctx.TimeToNextBurstMs > ctx.FightRemainingMs;

        if (!alignedWithRaidBuffs && !alignedWithRagingOpener && !fallbackAligned && !finalFightPotion)
            return ResolverResult.NoDecision;

        var target = ctx.Targets.Primary;
        return BurstPotionGuard.CanUse(ctx.Frame, BardActions.PotionKey, in target, ctx.FightRemainingMs, ctx.NextDowntimeInMs)
            ? IntentBuild.Potion(BardActions.PotionKey)
            : ResolverResult.NoDecision;
    }

    private static bool IsPotionItemReady(ICombatFrame frame) =>
        FrameQuery.Action(frame, BardActions.PotionKey) is
        {
            Availability: Availability.Available,
            IsUnlocked: true,
            IsUsable: true,
            ResolvedId: not (null or 0u)
        };

    private static ResolverResult TryExplicitPotion(in BardContext ctx, bool prePull)
    {
        if (ctx.Runtime.IsPotionOnHold(ctx.SampledAtMs)
            || ctx.HasPotionBuff
            || !IsPotionItemReady(ctx.Frame)
            || FrameQuery.RecentlyUsedAction(ctx.Frame, BardActions.PotionKey, BurstPotionGuard.HoldMs))
        {
            return ResolverResult.NoDecision;
        }

        if (!prePull && !BurstPotionGuard.HasWeaveRoom(ctx.Frame.ExecutionWindow))
            return ResolverResult.NoDecision;

        return BuildPotionResult(prePull, allowIdleOgcd: !prePull);
    }

    private static ResolverResult BuildPotionResult(bool prePull, bool allowIdleOgcd)
    {
        var baseResult = IntentBuild.Potion(BardActions.PotionKey);
        return ResolverResult.Execute(baseResult.Intent with { PrePull = prePull, OgcdWeavePolicy = allowIdleOgcd ? OgcdWeavePolicy.AllowIdle : OgcdWeavePolicy.Standard });
    }

    // 3. 切歌前完美音调泄栈：放浪神即将切走、收到强切命令或 Boss 即将离场时至少 1 层诗心先打 PP 再切歌。
    private static ResolverResult PreCutPitchPerfectFlush(in BardContext ctx)
    {
        if (!ctx.Targets.HasPrimary
            || ctx.ActiveSong != BardSong.WanderersMinuet
            || ctx.Repertoire < 1
            || !ctx.IsReady(BardAction.PitchPerfect))
        {
            return ResolverResult.NoDecision;
        }

        var manualCutPending = ctx.Control.TryResolveRequestedSongCut(
            ctx.SampledAtMs, ctx.ActiveSong, ctx.Runtime.LastNonEmptySong, out _);
        var imminentExpiry = ctx.SongRemainingMs <= PreCutFlushLeadMs;
        var imminentCut = ctx.Control.SongMode == BardSongMode.Auto
            && !ctx.Timeline.IsGlobalDowntimeAt(ctx.TimelineNowMs, hasAttackableTarget: true)
            && IsCycleCutDue(in ctx, extraLeadMs: 800);
        var imminentDowntime = ctx.NextDowntimeInMs <= 2_500;
        var fightEnding = ctx.FightRemainingMs <= 2_500;

        return manualCutPending || imminentExpiry || imminentCut || imminentDowntime || fightEnding
            ? ctx.Ogcd(BardAction.PitchPerfect, ActionTarget.ForObjectId(ctx.Targets.Primary.ObjectId))
            : ResolverResult.NoDecision;
    }

    // 4. 战歌循环 WM -> MB -> AP（默认 43/43/34，可按阶段覆写）：显式切歌命令停手期也生效；自动开唱/切歌在无目标、停手或 hold 模式下暂停。
    private static ResolverResult SongCycle(in BardContext ctx)
    {
        if (ctx.Runtime.RecentlySubmittedSong(ctx.SampledAtMs))
            return ResolverResult.NoDecision;

        var explicitCut = TryExplicitSongCut(in ctx);
        if (explicitCut.Outcome == ResolverOutcome.Execute)
            return explicitCut;

        if (!ctx.Targets.HasPrimary
            || ctx.Control.SongMode == BardSongMode.Hold
            || ctx.Timeline.IsGlobalDowntimeAt(ctx.TimelineNowMs, hasAttackableTarget: true)
            || ctx.FightRemainingMs <= 3_000)
        {
            return ResolverResult.NoDecision;
        }

        if (ctx.ActiveSong == BardSong.None)
        {
            var firstSong = NextSongInCycle(ctx.Runtime.LastNonEmptySong);
            var secondSong = NextSongInCycle(firstSong);
            var thirdSong = NextSongInCycle(secondSong);

            var first = ToSongAction(firstSong);
            var second = ToSongAction(secondSong);
            var third = ToSongAction(thirdSong);

            if (ctx.IsReady(first))
                return ctx.Ogcd(first, ActionTarget.Self);
            if (ctx.IsReady(second))
                return ctx.Ogcd(second, ActionTarget.Self);
            if (ctx.IsReady(third))
                return ctx.Ogcd(third, ActionTarget.Self);
            return ResolverResult.NoDecision;
        }

        var earlyBurstCut = ctx.ActiveSong == BardSong.ArmysPaeon
            && ctx.IsReady(BardAction.WanderersMinuet)
            && ctx.FightRemainingMs > 12_000
            && (ctx.RagingRemainingMs > 0 || ctx.TimeToNextBurstMs <= 3_000);

        if (!earlyBurstCut && !IsCycleCutDue(in ctx))
            return ResolverResult.NoDecision;

        // 军神起唱偏晚时，要等到接下来两首战歌能覆盖它的剩余冷却。
        const long nextPaeonMs = 2 * StandardSongMs;
        if (ctx.ActiveSong == BardSong.ArmysPaeon
            && !ctx.Control.HasCustomSongDurations
            && ctx.SongRemainingMs > BardRuntimeState.ArmysSongCutLeadMs
            && ctx.FightRemainingMs > nextPaeonMs)
        {
            var waitMs = Math.Min(ctx.CooldownRemainingMs(BardAction.ArmysPaeon, 0) - nextPaeonMs,
                ctx.SongRemainingMs - BardRuntimeState.ArmysSongCutLeadMs);
            if (waitMs > 0 && !(earlyBurstCut && NeedsMinuetForCurrentWindow(in ctx, waitMs)))
                return ResolverResult.NoDecision;
        }

        var nextSong = NextSongInCycle(ctx.ActiveSong);
        var nextAction = ToSongAction(nextSong);
        if (ctx.IsReady(nextAction))
            return ctx.Ogcd(nextAction, ActionTarget.Self);

        // 若首选下一首因 CD/禁令未就绪且当前歌即将彻底断档，退回其余可用战歌以保持零断档。
        if (ctx.SongRemainingMs <= 1_500)
        {
            var fallbackSong = NextSongInCycle(nextSong);
            var fallbackAction = ToSongAction(fallbackSong);
            if (fallbackSong != ctx.ActiveSong && ctx.IsReady(fallbackAction))
                return ctx.Ogcd(fallbackAction, ActionTarget.Self);
        }

        return ResolverResult.NoDecision;
    }

    private static bool IsCycleCutDue(in BardContext ctx, long extraLeadMs = 0)
    {
        if (!ctx.Runtime.IsSongCutDue(ctx.ActiveSong, ctx.SongRemainingMs, ctx.SampledAtMs, ctx.Control, extraLeadMs))
            return false;

        // 小幅偏移沿用原周期锚点，切入贤者前仍需覆盖军神的实际剩余冷却。
        return ctx.ActiveSong != BardSong.WanderersMinuet
            || ctx.Control.HasCustomSongDurations
            || ctx.FightRemainingMs <= StandardSongMs
            || ctx.SongRemainingMs <= BardRuntimeState.StandardSongCutLeadMs + extraLeadMs
            || ctx.CooldownRemainingMs(BardAction.ArmysPaeon, 0) <= StandardSongMs + extraLeadMs;
    }

    private static bool NeedsMinuetForCurrentWindow(in BardContext ctx, long waitMs)
    {
        if (ctx.Control.BurstMode != BardBurstMode.StrictWm
            || ctx.RagingRemainingMs > 0 || ctx.BattleVoiceRemainingMs > 0
            || !ctx.Timeline.HasBurstWindows
            || ctx.Timeline.CurrentAllowedBurstEndMs(ctx.TimelineNowMs) is not { } endMs)
            return false;

        // 放浪神占用一个插槽，安全余量只在本轮最后一插预留一次。
        var window = ctx.Frame.ExecutionWindow;
        var lockMs = Math.Max(1L, window.WeaveLockBudgetMs ?? 600) + Math.Max(0L, window.EstimatedLatencyMs ?? 0);
        var tailMs = lockMs + Math.Max(0L, window.SafetyMarginMs ?? 0);
        var gcdMs = window.GcdRemainingMs ?? ctx.GcdDurationMs;
        var earliestMs = Math.Max(lockMs, ctx.TimeToNextBurstMs);
        if (window.RemainingWeaveCapacity < 2 || (gcdMs > 0 && earliestMs > gcdMs - tailMs))
            earliestMs = Math.Max(earliestMs, gcdMs + lockMs);

        var latestMs = endMs - ctx.TimelineNowMs - BurstWindowMinTailMs;
        return earliestMs <= latestMs && latestMs < waitMs + ctx.GcdDurationMs;
    }

    internal static ResolverResult TryExplicitSongCut(in BardContext ctx)
    {
        if (!ctx.Control.TryResolveRequestedSongCut(
                ctx.SampledAtMs, ctx.ActiveSong, ctx.Runtime.LastNonEmptySong, out var requestedSong))
        {
            return ResolverResult.NoDecision;
        }

        var requestedAction = ToSongAction(requestedSong);
        if (!ctx.IsReadyIgnoringHold(requestedAction))
            return ResolverResult.NoDecision;

        var baseResult = ctx.Ogcd(requestedAction, ActionTarget.Self);
        return ResolverResult.Execute(baseResult.Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });
    }

    // 5. 爆发窗头四件对齐：常规顺序 猛者 -> 战声 -> 光明神 -> 纷乱；1G 压缩模式先发 战声 + 光明神 再紧接 猛者 + 纷乱；strict_wm 模式等待放浪神。
    private static ResolverResult BurstHeadAlignment(in BardContext ctx)
    {
        var ragingMs = ctx.RagingRemainingMs;
        var bvMs = ctx.BattleVoiceRemainingMs;

        if (ctx.Timeline.CurrentAllowedBurstEndMs(ctx.TimelineNowMs) is { } winEnd
            && winEnd - ctx.TimelineNowMs < BurstWindowMinTailMs
            && ragingMs == 0
            && bvMs == 0)
        {
            return ResolverResult.NoDecision;
        }

        if (ctx.Control.BurstMode == BardBurstMode.StrictWm
            && ragingMs == 0
            && bvMs == 0
            && ctx.ActiveSong != BardSong.WanderersMinuet)
        {
            return ResolverResult.NoDecision;
        }

        var inOpeningPhase = ctx.TimelineNowMs < OpeningPhaseDurationMs;
        var openerDelayReady = ctx.Timeline.HasBurstWindows && !inOpeningPhase;
        if (!openerDelayReady)
        {
            var burst = ctx.BurstClock;
            openerDelayReady = ctx.Runtime.IsOpenerDelayReady(ctx.Frame, ctx.OpenerRagingDelayMs, in burst);
        }

        var songSatisfied = ctx.ActiveSong != BardSong.None || !AnySongReady(in ctx);
        var ragingBlocked = ctx.IsBlocked(BardAction.RagingStrikes);
        var bvBlocked = ctx.IsBlocked(BardAction.BattleVoice);
        var codaCount = ctx.CodaCount;

        if (ctx.IsCompress1GActive)
        {
            if (openerDelayReady
                && songSatisfied
                && ctx.IsReady(BardAction.BattleVoice)
                && !FrameQuery.RecentlyUsedAction(ctx.Frame, BardActions.Of(BardAction.BattleVoice).Key, 1_500))
            {
                return ctx.Ogcd(BardAction.BattleVoice, ActionTarget.Self);
            }

            if (openerDelayReady
                && songSatisfied
                && codaCount >= 1
                && ctx.IsReady(BardAction.RadiantFinale)
                && !FrameQuery.RecentlyUsedAction(ctx.Frame, BardActions.Of(BardAction.RadiantFinale).Key, 1_500)
                && (bvMs > 0 || bvBlocked || ctx.CooldownRemainingMs(BardAction.BattleVoice) > 5_000))
            {
                return ctx.Ogcd(BardAction.RadiantFinale, ActionTarget.Self);
            }

            if (openerDelayReady
                && songSatisfied
                && ctx.IsReady(BardAction.RagingStrikes)
                && !FrameQuery.RecentlyUsedAction(ctx.Frame, BardActions.Of(BardAction.RagingStrikes).Key, 1_500))
            {
                return ctx.Ogcd(BardAction.RagingStrikes, ActionTarget.Self);
            }
        }
        else
        {
            if (openerDelayReady
                && ctx.IsReady(BardAction.RagingStrikes)
                && !FrameQuery.RecentlyUsedAction(ctx.Frame, BardActions.Of(BardAction.RagingStrikes).Key, 1_500)
                && songSatisfied)
            {
                return ctx.Ogcd(BardAction.RagingStrikes, ActionTarget.Self);
            }

            var ragingJustPressed = FrameQuery.RecentlyUsedAction(ctx.Frame, BardActions.Of(BardAction.RagingStrikes).Key, 1_500);
            if (ctx.IsReady(BardAction.BattleVoice)
                && !FrameQuery.RecentlyUsedAction(ctx.Frame, BardActions.Of(BardAction.BattleVoice).Key, 1_500)
                && ((ragingMs > 0 && !ragingJustPressed) || ragingBlocked))
            {
                return ctx.Ogcd(BardAction.BattleVoice, ActionTarget.Self);
            }

            if (codaCount >= 1
                && ctx.IsReady(BardAction.RadiantFinale)
                && !FrameQuery.RecentlyUsedAction(ctx.Frame, BardActions.Of(BardAction.RadiantFinale).Key, 1_500)
                && (bvMs > 0 || bvBlocked)
                && (ragingMs > 0 || ragingBlocked))
            {
                return ctx.Ogcd(BardAction.RadiantFinale, ActionTarget.Self);
            }
        }

        var bvSettled = bvMs > 0
            || bvBlocked
            || ctx.CooldownRemainingMs(BardAction.BattleVoice) > 5_000;
        var rfBlocked = ctx.IsBlocked(BardAction.RadiantFinale);
        var rfSettled = ctx.RadiantFinaleRemainingMs > 0
            || codaCount == 0
            || rfBlocked
            || ctx.CooldownRemainingMs(BardAction.RadiantFinale) > 5_000;

        if (!ctx.HasBarrage
            && !ctx.IsBarragePending
            && ctx.ResonantArrowRemainingMs == 0
            && !(ctx.InFullBurst && ctx.HasPotionBuff && ctx.RagingRemainingMs >= 14_500 && IsHeartbreakAtMaxCharges(in ctx))
            && ctx.NextDowntimeInMs > 5_000
            && ctx.FightRemainingMs > 4_000
            && ctx.IsReady(BardAction.Barrage)
            && !FrameQuery.RecentlyUsedAction(ctx.Frame, BardActions.Of(BardAction.Barrage).Key, 1_500)
            && ((ragingMs > 0 && bvSettled && rfSettled)
                || (ragingBlocked && bvBlocked)))
        {
            return ctx.Ogcd(BardAction.Barrage, ActionTarget.Self);
        }

        return ResolverResult.NoDecision;
    }

    // 6. 放浪神完美音调：满 3 层诗心立即打；2 层且九天连箭就绪/临近且存在单插或即将跳诗心溢出风险时先泄 2 层。
    private static ResolverResult PitchPerfect(in BardContext ctx)
    {
        if (ctx.ActiveSong != BardSong.WanderersMinuet
            || !ctx.IsReady(BardAction.PitchPerfect))
        {
            return ResolverResult.NoDecision;
        }

        if (ctx.Repertoire >= 3)
            return ctx.Ogcd(BardAction.PitchPerfect, ActionTarget.ForObjectId(ctx.Targets.Primary.ObjectId));

        if (ctx.Repertoire == 2
            && (!ctx.BurstHeadPending || ctx.FightRemainingMs <= 5_000)
            && ctx.IsReady(BardAction.EmpyrealArrow)
            && ctx.Frame.ExecutionWindow.RemainingWeaveCapacity <= 1
            && ctx.SongRemainingMs > 0
            && ctx.SongRemainingMs % 3_000 <= TwoStackPpTickRiskMs)
        {
            return ctx.Ogcd(BardAction.PitchPerfect, ActionTarget.ForObjectId(ctx.Targets.Primary.ObjectId));
        }

        return ResolverResult.NoDecision;
    }

    // 7. 战歌激活期间九天连箭卡 CD 即用：起手留进满爆发窗，爆发头未落齐前短暂避让，贤者期让路满层碎心箭。
    private static ResolverResult EmpyrealArrow(in BardContext ctx)
    {
        if (ctx.ActiveSong == BardSong.None || !ctx.IsReady(BardAction.EmpyrealArrow))
            return ResolverResult.NoDecision;

        if (ctx.FightRemainingMs > 5_000 && ctx.BurstHeadPending)
            return ResolverResult.NoDecision;

        if ((ctx.ActiveSong == BardSong.MagesBallad || ctx.InFullBurst) && IsHeartbreakAtMaxCharges(in ctx))
            return ResolverResult.NoDecision;

        return ctx.Ogcd(BardAction.EmpyrealArrow, ActionTarget.ForObjectId(ctx.Targets.Primary.ObjectId));
    }

    // 8. 侧风诱导箭卡 CD 使用（爆发头未落齐或临近爆发窗口时对齐爆发）。
    private static ResolverResult Sidewinder(in BardContext ctx)
    {
        if (!ctx.IsReady(BardAction.Sidewinder))
            return ResolverResult.NoDecision;

        var holdForMaxHeartbreak = IsHeartbreakAtMaxCharges(in ctx);
        var holdForImminentBurst = !ctx.BurstBlocked
            && ctx.FightRemainingMs > 8_000
            && (ctx.BurstHeadPending || (ctx.RagingRemainingMs == 0 && ctx.TimeToNextBurstMs is > 0 and <= SidewinderHoldForBurstMs));

        return holdForMaxHeartbreak || holdForImminentBurst
            ? ResolverResult.NoDecision
            : ctx.Ogcd(BardAction.Sidewinder, ActionTarget.ForObjectId(ctx.Targets.Primary.ObjectId));
    }

    // 9. 碎心箭 / 死亡箭雨（>=2 目标用箭雨）：贤者期自由倾泻保 7.5s 刷新，军神期攒层进满爆发窗，满层防溢出。
    private static ResolverResult HeartbreakOrRainOfDeath(in BardContext ctx)
    {
        var action = !ctx.Frame.AoeDisabled
            && ctx.Targets.AoeCircleCount >= 2
            && ctx.IsReady(BardAction.RainOfDeath)
                ? BardAction.RainOfDeath
                : BardAction.HeartbreakShot;

        if (!ctx.IsReady(action))
            return ResolverResult.NoDecision;

        ref readonly var entry = ref BardActions.EntryOf(action);
        var state = FrameQuery.Action(ctx.Frame, entry.Key);
        var charges = state?.CurrentCharges ?? 1;
        var maxCharges = state?.MaximumCharges ?? 3;
        var nextChargeMs = state?.NextChargeRemainingMs ?? long.MaxValue;

        var burstImminent = !ctx.BurstBlocked
            && ctx.RagingRemainingMs == 0
            && ctx.TimeToNextBurstMs is > 0 and <= HeartbreakHoldPreBurstGcdMs;
        var preventOvercap = !burstImminent
            && (charges >= maxCharges
                || (charges >= maxCharges - 1
                    && nextChargeMs <= HeartbreakNearCapMs
                    && ctx.TimeToNextBurstMs > Math.Max(5_000, nextChargeMs + 2_500)));
        if (preventOvercap)
            return ctx.Ogcd(action, ActionTarget.ForObjectId(ctx.Targets.Primary.ObjectId));

        if (ctx.FightRemainingMs <= 12_000 || ctx.NextDowntimeInMs <= 3_000)
            return ctx.Ogcd(action, ActionTarget.ForObjectId(ctx.Targets.Primary.ObjectId));

        if (ctx.BurstHeadPending)
            return ResolverResult.NoDecision;

        if (ctx.Control.PoolHeartbreakOverride is { } poolOverride)
        {
            return poolOverride
                ? ResolverResult.NoDecision
                : ctx.Ogcd(action, ActionTarget.ForObjectId(ctx.Targets.Primary.ObjectId));
        }

        var inBurst = ctx.InFullBurst || ctx.HasRaidBuffActive;
        var inMagesBallad = ctx.ActiveSong == BardSong.MagesBallad && ctx.SongRemainingMs > 3_000;
        var burstFarOrDisabled = ctx.TimeToNextBurstMs > HeartbreakPoolBeforeBurstMs;

        return inBurst || inMagesBallad || burstFarOrDisabled
            ? ctx.Ogcd(action, ActionTarget.ForObjectId(ctx.Targets.Primary.ObjectId))
            : ResolverResult.NoDecision;
    }

    private static bool IsHeartbreakAtMaxCharges(in BardContext ctx)
    {
        var action = !ctx.Frame.AoeDisabled && ctx.Targets.AoeCircleCount >= 2
            ? BardAction.RainOfDeath
            : BardAction.HeartbreakShot;
        if (!ctx.IsReady(action))
            return false;

        var state = FrameQuery.Action(ctx.Frame, BardActions.EntryOf(action).Key);
        return state is { CurrentCharges: { } c, MaximumCharges: { } m } && c >= m;
    }

    private static BardSong NextSongInCycle(BardSong current) => current switch
    {
        BardSong.WanderersMinuet => BardSong.MagesBallad,
        BardSong.MagesBallad => BardSong.ArmysPaeon,
        _ => BardSong.WanderersMinuet,
    };

    private static BardAction ToSongAction(BardSong song) => song switch
    {
        BardSong.WanderersMinuet => BardAction.WanderersMinuet,
        BardSong.MagesBallad => BardAction.MagesBallad,
        _ => BardAction.ArmysPaeon,
    };

    private static bool AnySongReady(in BardContext ctx) =>
        ctx.IsReady(BardAction.WanderersMinuet)
        || ctx.IsReady(BardAction.MagesBallad)
        || ctx.IsReady(BardAction.ArmysPaeon);
}
