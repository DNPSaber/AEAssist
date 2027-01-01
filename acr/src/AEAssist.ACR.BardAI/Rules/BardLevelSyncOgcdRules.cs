using AEAssist.ACR.BardAI.Core;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Bard;

namespace AEAssist.ACR.BardAI.Rules;

/// <summary>
/// 1–99 级等级同步 oGCD 回退链：保留战歌循环、爆发头、九天/侧风/失血箭等核心能力技，
/// 按当前等级已解锁动作自动降级；100 级仍走 <see cref="BardOgcdRules"/>。
/// </summary>
internal static class BardLevelSyncOgcdRules
{
    private const long SongCutLeadMs = 2_500;
    private const long PreCutPitchPerfectLeadMs = 3_000;
    private const long BurstBuffRecencyMs = 1_500;
    private const long BurstHoldForRagingMs = 5_000;
    private const long SongEndGuardMs = 3_000;

    /// <summary>分层路由求值的静态 oGCD 优先级阶段表。</summary>
    public static readonly PriorityPhase<BardContext>[] Phases =
    [
        PriorityPhase<BardContext>.Rule(
            "level.ogcd.pre-pull-guard",
            PrePullGuard,
            guard: static (in BardContext ctx) => ctx.IsPrePull),
        PriorityPhase<BardContext>.Rule(
            "level.ogcd.auto-cleanse",
            BardDefensiveRules.SelectAutoWardensPaean,
            guard: static (in BardContext ctx) => ctx.AutoCleanseEnabled && ctx.Frame.Encounter.InCombat == true),
        PriorityPhase<BardContext>.Rule(
            "level.ogcd.burst-potion",
            BardOgcdRules.BurstPotion,
            guard: static (in BardContext ctx) =>
                ctx.Targets.HasPrimary || ctx.Control.HasRequestedPotion(ctx.SampledAtMs)),
        PriorityPhase<BardContext>.Rule("level.ogcd.song-cycle", SongCycle, guard: CanEvaluateSongCycle),
        PriorityPhase<BardContext>.Rule("level.ogcd.burst-head", BurstHead, guard: CanEvaluateBurstHead),
        PriorityPhase<BardContext>.Rule("level.ogcd.pitch-perfect", PitchPerfect, guard: HasPrimary),
        PriorityPhase<BardContext>.Rule("level.ogcd.empyreal-arrow", EmpyrealArrow, guard: HasPrimary),
        PriorityPhase<BardContext>.Rule("level.ogcd.sidewinder", Sidewinder, guard: HasPrimary),
        PriorityPhase<BardContext>.Rule("level.ogcd.bloodletter-or-rain-of-death", BloodletterOrRainOfDeath, guard: HasPrimary),
    ];

    /// <summary>按分层优先级阶段评估 1–99 级 oGCD 动作并返回命中规则 ID。</summary>
    public static ResolverResult Evaluate(in BardContext ctx, out string? matchedRuleId)
    {
        if (!ctx.Forecast && !ctx.CanSubmitOgcd)
        {
            if (ctx.CanSubmitIdleOgcd)
                return BardOgcdRules.EvaluateIdleExplicitCommands(in ctx, out matchedRuleId);

            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        return PriorityChain.EvaluatePhases<BardContext>(Phases, in ctx, out matchedRuleId);
    }

    private static bool HasPrimary(in BardContext ctx) => ctx.Targets.HasPrimary;

    private static bool CanEvaluateSongCycle(in BardContext ctx) =>
        ctx.Targets.HasPrimary
        || ctx.Frame.Encounter.InCombat == true
        || ctx.Control.HasRequestedSongCut(ctx.SampledAtMs);

    private static bool CanEvaluateBurstHead(in BardContext ctx) =>
        ctx.Targets.HasPrimary
        && !ctx.BurstBlocked
        && !ctx.SaveBurstOnDyingTrash;

    // 倒计时期间保留战歌/爆发/伤害能力技，尾窗由 GCD 侧负责预拉。
    private static ResolverResult PrePullGuard(in BardContext ctx) => ResolverResult.StopLane;

    private static bool Recent(in BardContext ctx, BardAction action) =>
        FrameQuery.RecentlyUsedAction(ctx.Frame, BardActions.Of(action).Key, BurstBuffRecencyMs);

    // 战歌循环：无歌时按 放浪神 → 贤者 → 军神 的可用顺序开唱；剩余不足 2.5s 时切下一首。
    // 放浪神收尾前先把诗心打出，避免切歌吞掉完美音调。
    private static ResolverResult SongCycle(in BardContext ctx)
    {
        if (ctx.Runtime.RecentlySubmittedSong(ctx.SampledAtMs))
            return ResolverResult.NoDecision;

        var explicitCut = BardOgcdRules.TryExplicitSongCut(in ctx);
        if (explicitCut.Outcome == ResolverOutcome.Execute)
            return explicitCut;

        if (!ctx.Targets.HasPrimary
            || ctx.Control.SongMode == BardSongMode.Hold
            || ctx.Timeline.IsGlobalDowntimeAt(ctx.TimelineNowMs, hasAttackableTarget: true)
            || ctx.FightRemainingMs <= SongEndGuardMs)
        {
            return ResolverResult.NoDecision;
        }

        var active = ctx.ActiveSong;
        if (active == BardSong.WanderersMinuet
            && ctx.Repertoire >= 1
            && ctx.SongRemainingMs <= PreCutPitchPerfectLeadMs)
        {
            var flush = PitchPerfect(in ctx);
            if (flush.Outcome == ResolverOutcome.Execute)
                return flush;
        }

        if (active == BardSong.None)
        {
            var first = TrySong(in ctx, BardSong.WanderersMinuet);
            if (first.Outcome == ResolverOutcome.Execute)
                return first;
            var second = TrySong(in ctx, BardSong.MagesBallad);
            if (second.Outcome == ResolverOutcome.Execute)
                return second;
            return TrySong(in ctx, BardSong.ArmysPaeon);
        }

        if (ctx.SongRemainingMs > SongCutLeadMs)
            return ResolverResult.NoDecision;

        var next = NextSongInCycle(active);
        var nextResult = TrySong(in ctx, next);
        if (nextResult.Outcome == ResolverOutcome.Execute)
            return nextResult;

        // 首选下一首未就绪且当前歌即将断档时，退回再下一首保持覆盖。
        if (ctx.SongRemainingMs <= 1_500)
        {
            var fallback = NextSongInCycle(next);
            if (fallback != active)
                return TrySong(in ctx, fallback);
        }

        return ResolverResult.NoDecision;
    }

    private static BardSong NextSongInCycle(BardSong current) => current switch
    {
        BardSong.WanderersMinuet => BardSong.MagesBallad,
        BardSong.MagesBallad => BardSong.ArmysPaeon,
        _ => BardSong.WanderersMinuet,
    };

    private static ResolverResult TrySong(in BardContext ctx, BardSong song)
    {
        var action = song switch
        {
            BardSong.WanderersMinuet => BardAction.WanderersMinuet,
            BardSong.MagesBallad => BardAction.MagesBallad,
            _ => BardAction.ArmysPaeon,
        };
        return ctx.IsReady(action)
            ? ctx.Ogcd(action, ActionTarget.Self)
            : ResolverResult.NoDecision;
    }

    // 爆发头：猛者 → 战斗之声 → 光明神的最终乐章（90 级起）→ 纷乱箭；低等级缺失的动作随 IsReady 自动跳过。
    private static ResolverResult BurstHead(in BardContext ctx)
    {
        if (ctx.IsReady(BardAction.RagingStrikes) && !Recent(in ctx, BardAction.RagingStrikes))
            return ctx.Ogcd(BardAction.RagingStrikes, ActionTarget.Self);

        var ragingRemainingMs = ctx.RagingRemainingMs;
        var ragingCooldownMs = ctx.CooldownRemainingMs(BardAction.RagingStrikes);

        if (ctx.IsReady(BardAction.BattleVoice)
            && !Recent(in ctx, BardAction.BattleVoice)
            && (ragingRemainingMs > 0
                || ragingCooldownMs > BurstHoldForRagingMs
                || ctx.IsBlocked(BardAction.RagingStrikes)))
        {
            return ctx.Ogcd(BardAction.BattleVoice, ActionTarget.Self);
        }

        if (ctx.CodaCount >= 1
            && ctx.IsReady(BardAction.RadiantFinale)
            && !Recent(in ctx, BardAction.RadiantFinale)
            && (ctx.BattleVoiceRemainingMs > 0
                || ctx.CooldownRemainingMs(BardAction.BattleVoice) > BurstHoldForRagingMs
                || ctx.IsBlocked(BardAction.BattleVoice)))
        {
            return ctx.Ogcd(BardAction.RadiantFinale, ActionTarget.Self);
        }

        if (ctx.IsReady(BardAction.Barrage)
            && !Recent(in ctx, BardAction.Barrage)
            && (ragingRemainingMs > 0
                || ragingCooldownMs > BurstHoldForRagingMs
                || ctx.IsBlocked(BardAction.RagingStrikes)))
        {
            return ctx.Ogcd(BardAction.Barrage, ActionTarget.Self);
        }

        return ResolverResult.NoDecision;
    }

    // 放浪神满 3 层诗心立即打；剩余不足切歌提前量时把已有诗心先泄出。
    private static ResolverResult PitchPerfect(in BardContext ctx)
    {
        if (ctx.ActiveSong != BardSong.WanderersMinuet || !ctx.IsReady(BardAction.PitchPerfect))
            return ResolverResult.NoDecision;

        if (ctx.Repertoire >= 3
            || (ctx.Repertoire >= 1 && ctx.SongRemainingMs <= PreCutPitchPerfectLeadMs))
        {
            return ctx.Ogcd(BardAction.PitchPerfect, ActionTarget.ForObjectId(ctx.Targets.Primary.ObjectId));
        }

        return ResolverResult.NoDecision;
    }

    private static ResolverResult EmpyrealArrow(in BardContext ctx)
    {
        if (ctx.ActiveSong == BardSong.None || !ctx.IsReady(BardAction.EmpyrealArrow))
            return ResolverResult.NoDecision;

        return ctx.Ogcd(BardAction.EmpyrealArrow, ActionTarget.ForObjectId(ctx.Targets.Primary.ObjectId));
    }

    private static ResolverResult Sidewinder(in BardContext ctx) =>
        ctx.IsReady(BardAction.Sidewinder)
            ? ctx.Ogcd(BardAction.Sidewinder, ActionTarget.ForObjectId(ctx.Targets.Primary.ObjectId))
            : ResolverResult.NoDecision;

    // 失血箭 / 死亡箭雨 / 碎心箭：多目标先用箭雨，92 级起单体形态解析为碎心箭。
    private static ResolverResult BloodletterOrRainOfDeath(in BardContext ctx)
    {
        var targetId = ctx.Targets.Primary.ObjectId;
        if (!ctx.Frame.AoeDisabled && ctx.Targets.AoeCircleCount >= 2 && ctx.IsReady(BardAction.RainOfDeath))
            return ctx.Ogcd(BardAction.RainOfDeath, ActionTarget.ForObjectId(targetId));

        if (ctx.IsReady(BardAction.HeartbreakShot))
            return ctx.Ogcd(BardAction.HeartbreakShot, ActionTarget.ForObjectId(targetId));

        if (ctx.IsReady(BardAction.Bloodletter))
            return ctx.Ogcd(BardAction.Bloodletter, ActionTarget.ForObjectId(targetId));

        return ResolverResult.NoDecision;
    }
}
