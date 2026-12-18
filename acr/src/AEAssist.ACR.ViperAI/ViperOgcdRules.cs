using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.ViperAI.ViperPolicy;
using static AEAssist4.Jobs.Viper.ViperActions;
using static AEAssist4.Jobs.Viper.ViperJobFacts;

namespace AEAssist.ACR.ViperAI;

/// <summary>蝰蛇剑士 oGCD 分层优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class ViperOgcdRules
{
    internal static readonly PriorityRule<ViperContext>[] TwinFollowupRules =
    [
        new("vpr.ogcd.thresh-twin", ThreshTwin),
        new("vpr.ogcd.bite-twin", BiteTwin),
    ];

    internal static readonly PriorityPhase<ViperContext>[] Phases =
    [
        PriorityPhase<ViperContext>.Rule("vpr.ogcd.serpent-followup", SerpentFollowup),
        PriorityPhase<ViperContext>.Rule("vpr.ogcd.uncoiled-twin", UncoiledTwin, CanEvaluateUncoiledTwin),
        PriorityPhase<ViperContext>.Table(CanEvaluateNonReawaken, TwinFollowupRules),
        PriorityPhase<ViperContext>.Rule(
            "vpr.ogcd.residual-override",
            ViperResidualOverride.EvaluateOgcd,
            static (in ViperContext ctx) => ViperResidualOverride.IsActive && IsResidualOgcdEnabled(in ctx)),
        PriorityPhase<ViperContext>.Rule("vpr.ogcd.serpents-ire", SerpentsIreBurst, CanEvaluateNonReawaken),
        PriorityPhase<ViperContext>.Rule("vpr.ogcd.potion", BurstPotion),
        PriorityPhase<ViperContext>.Rule("vpr.ogcd.bloodbath", BloodbathDefense, CanEvaluateNonReawaken),
    ];

    private static bool IsResidualOgcdEnabled(in ViperContext ctx) =>
        ctx.InCombat
        && ctx.HasGauge
        && ctx.HasCombatTargetOrAoe
        && !ctx.InReawakenWindow
        && ctx.Level >= MaxLevel
        && ctx.AoeHits < AoeThreshold
        && !ctx.Frame.BurstDisabled
        && !ctx.PackDying;

    private static ulong GetEffectiveSuppressedOgcdMask(in ViperContext ctx)
    {
        if (!ViperResidualOverride.HasSuppressRules || !IsResidualOgcdEnabled(in ctx))
            return 0UL;

        return ViperResidualOverride.GetSuppressedOgcdMask(in ctx);
    }

    /// <summary>按分层优先级阶段求值蝰蛇剑士 oGCD 决策，并输出命中的稳定规则标识。</summary>
    public static ResolverResult Evaluate(in ViperContext ctx, out string? matchedRuleId)
    {
        if (!ctx.InCombat || !ctx.HasGauge || !ctx.HasCombatTargetOrAoe)
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        return PriorityChain.EvaluatePhases<ViperContext>(Phases, in ctx, out matchedRuleId);
    }

    private static bool CanEvaluateUncoiledTwin(in ViperContext ctx) =>
        ctx.HasTarget && !(ctx.InReawakenWindow && (ctx.MeleeReach || ctx.Gauge.SerpentCombo != ViperSerpentCombo.None));

    private static bool CanEvaluateNonReawaken(in ViperContext ctx) =>
        !ctx.InReawakenWindow;

    // 1. 最高优先级：祖灵传承 1–4 与蛇尾术衍生（严禁被双牙/飞蛇或低价值填充插队覆写）。
    private static ResolverResult SerpentFollowup(in ViperContext ctx)
    {
        if (ctx.Gauge.SerpentCombo switch
        {
            ViperSerpentCombo.FirstLegacy => FirstLegacy,
            ViperSerpentCombo.SecondLegacy => SecondLegacy,
            ViperSerpentCombo.ThirdLegacy => ThirdLegacy,
            ViperSerpentCombo.FourthLegacy => FourthLegacy,
            ViperSerpentCombo.LastLash => LastLash,
            ViperSerpentCombo.DeathRattle => DeathRattle,
            _ => (ActionCatalogEntry?)null
        } is { } serpentOgcd)
        {
            if (serpentOgcd.TargetCompatibility == ActionTargetCompatibility.Self)
            {
                if (ctx.AoeHits > 0 && Ready(ctx.Frame, serpentOgcd))
                    return SelfOgcd(serpentOgcd);
            }
            else if (ReadyOnTarget(ctx.Frame, serpentOgcd, in ctx.Target, ctx.WithinFollowup, ctx.Native))
            {
                return IntentBuild.Ogcd(serpentOgcd.Key, target: ctx.Hostile);
            }
        }

        return ResolverResult.NoDecision;
    }

    // 2. 飞蛇双牙追击；祖灵期间脱离近战打飞蛇之尾时，可顺手织入不冲突的飞蛇双牙追击。
    private static ResolverResult UncoiledTwin(in ViperContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 3)) != 0)
            return ResolverResult.NoDecision;

        if (HasStatus(ctx.Frame, PoisedForTwinfangStatus)
            && ReadyOnTarget(ctx.Frame, UncoiledTwinfang, in ctx.Target, ctx.WithinRanged, ctx.Native))
            return IntentBuild.Ogcd(UncoiledTwinfang.Key, target: ctx.Hostile);
        if (HasStatus(ctx.Frame, PoisedForTwinbloodStatus)
            && ReadyOnTarget(ctx.Frame, UncoiledTwinblood, in ctx.Target, ctx.WithinRanged, ctx.Native))
            return IntentBuild.Ogcd(UncoiledTwinblood.Key, target: ctx.Hostile);
        if (!HasStatus(ctx.Frame, PoisedForTwinbloodStatus)
            && ReadyOnTarget(ctx.Frame, UncoiledTwinfang, in ctx.Target, ctx.WithinRanged, ctx.Native))
            return IntentBuild.Ogcd(UncoiledTwinfang.Key, target: ctx.Hostile);

        return ResolverResult.NoDecision;
    }

    // 3. 群体盘蝰双牙乱闪/连闪追击（祖灵窗内屏蔽）。
    private static ResolverResult ThreshTwin(in ViperContext ctx)
    {
        if (ctx.AoeHits <= 0 || (GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 5)) != 0)
            return ResolverResult.NoDecision;

        if (Ready(ctx.Frame, TwinfangThresh) && HasStatus(ctx.Frame, FellhuntersVenomStatus))
            return SelfOgcd(TwinfangThresh);
        if (Ready(ctx.Frame, TwinbloodThresh) && HasStatus(ctx.Frame, FellskinsVenomStatus))
            return SelfOgcd(TwinbloodThresh);

        // 游戏客户端会在盘蝰刚打出时同时点亮双牙乱闪/连闪，而威能状态受动作命中延迟略晚才上身，需按前置盘蝰决定首插顺序。
        if (PreferSwiftskinFollowup(ctx.Frame, in ctx.Gauge, SwiftskinsDen.Key, HuntersDen.Key,
                ViperDreadCombo.SwiftskinsDen, TwinbloodThresh.Key, TwinfangThresh.Key)
            && Ready(ctx.Frame, TwinbloodThresh))
            return SelfOgcd(TwinbloodThresh);
        if (Ready(ctx.Frame, TwinfangThresh))
            return SelfOgcd(TwinfangThresh);
        if (Ready(ctx.Frame, TwinbloodThresh))
            return SelfOgcd(TwinbloodThresh);

        return ResolverResult.NoDecision;
    }

    // 4. 单体盘蛇双牙追击（祖灵窗内屏蔽）。
    private static ResolverResult BiteTwin(in ViperContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 4)) != 0)
            return ResolverResult.NoDecision;

        if (HasStatus(ctx.Frame, HuntersVenomStatus) && ReadyOnTarget(ctx.Frame, TwinfangBite, in ctx.Target, ctx.WithinFollowup, ctx.Native))
            return IntentBuild.Ogcd(TwinfangBite.Key, target: ctx.Hostile);
        if (HasStatus(ctx.Frame, SwiftskinsVenomStatus) && ReadyOnTarget(ctx.Frame, TwinbloodBite, in ctx.Target, ctx.WithinFollowup, ctx.Native))
            return IntentBuild.Ogcd(TwinbloodBite.Key, target: ctx.Hostile);
        if (PreferSwiftskinFollowup(ctx.Frame, in ctx.Gauge, SwiftskinsCoil.Key, HuntersCoil.Key,
                ViperDreadCombo.SwiftskinsCoil, TwinbloodBite.Key, TwinfangBite.Key)
            && ReadyOnTarget(ctx.Frame, TwinbloodBite, in ctx.Target, ctx.WithinFollowup, ctx.Native))
            return IntentBuild.Ogcd(TwinbloodBite.Key, target: ctx.Hostile);
        if (ReadyOnTarget(ctx.Frame, TwinfangBite, in ctx.Target, ctx.WithinFollowup, ctx.Native))
            return IntentBuild.Ogcd(TwinfangBite.Key, target: ctx.Hostile);
        if (ReadyOnTarget(ctx.Frame, TwinbloodBite, in ctx.Target, ctx.WithinFollowup, ctx.Native))
            return IntentBuild.Ogcd(TwinbloodBite.Key, target: ctx.Hostile);

        return ResolverResult.NoDecision;
    }

    // 5. 蛇灵气（120s 爆发开关与时间轴对齐）。
    private static ResolverResult SerpentsIreBurst(in ViperContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 0)) != 0)
            return ResolverResult.NoDecision;

        if (!ctx.Frame.BurstDisabled
            && !ctx.PackDying
            && ctx.Level >= SerpentsIreLevel
            && !ctx.TimelineBurstHold
            && !ctx.DowntimeBurstHold
            && ctx.FightRemainingMs > FightEndDumpMs
            && Ready(ctx.Frame, SerpentsIre)
            && !HasStatus(ctx.Frame, ReadyToReawakenStatus)
            && !ctx.IsSerpentsIrePending
            && ctx.CanGainCoilSafely
            && (ctx.MeleeReach || (ctx.HasTarget && CanReach(ctx.Frame, WrithingSnap, in ctx.Target, ctx.WithinRanged)) || ctx.AoeHits > 0)
            && ctx.IreWindowReady)
        {
            return SelfOgcd(SerpentsIre);
        }

        return ResolverResult.NoDecision;
    }

    // 6. 灵巧爆发药（双数分钟祖灵入窗前启用；已知 >=490s 长时间轴高难优先对齐 2m 双祖灵与 8m 爆发）。
    private static ResolverResult BurstPotion(in ViperContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 1)) != 0)
            return ResolverResult.NoDecision;

        var inOpenerCycle = ctx.BurstClock.ObservedBurstCount <= 1
            && (ctx.BurstClock.SinceLastBurstStartMs is null || ctx.BurstClock.SinceLastBurstStartMs < 60_000)
            && ctx.NowMs < 60_000;
        var deferOpenerPotTo2m = inOpenerCycle
            && ctx.FightRemainingMs < long.MaxValue
            && ctx.FightRemainingMs >= 490_000;

        if (!deferOpenerPotTo2m
            && SettingQuery.ReadBoolOrDefault(ctx.CallbackContext, ViperSettings.Potion, false)
            && ctx.HasTarget
            && ctx.MeleeReach
            && (ctx.ReadyToReawakenMs > 0 || (ctx.ReawakenedMs > 0 && ctx.Gauge.AnguineTribute == ctx.MaxTribute))
            && ctx.BurstClock.IsWithinBurstWindow(postStartMs: 22_000)
            && (ctx.BurstClock.HasObservedBurst || ctx.Timeline.HasBurstWindows || ctx.Raid.ExpectedInMs is <= 8_500 || ctx.InOwnBurst)
            && BurstPotionGuard.CanUse(ctx.Frame, Potion.Key, in ctx.Target, ctx.FightRemainingMs, ctx.DowntimeInMs))
        {
            return IntentBuild.Potion(Potion.Key);
        }

        return ResolverResult.NoDecision;
    }

    // 7. 生命危机自保（受宿主自动减伤开关控制；祖灵连 1–4 窗口内暂缓以防挤占传承）。
    private static ResolverResult BloodbathDefense(in ViperContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 2)) != 0)
            return ResolverResult.NoDecision;

        if (ctx.Frame.AutoMitigationEnabled
            && FrameQuery.HpPercent(ctx.Frame.Player) is <= 55
            && ctx.Level >= BloodbathLevel
            && (ctx.MeleeReach || ctx.AoeHits > 0)
            && Ready(ctx.Frame, Bloodbath))
        {
            return SelfOgcd(Bloodbath);
        }

        return ResolverResult.NoDecision;
    }

    private static bool PreferSwiftskinFollowup(
        ICombatFrame frame,
        in ViperGauge gauge,
        ActionCatalogKey swiftskinTrigger,
        ActionCatalogKey hunterTrigger,
        ViperDreadCombo swiftskinDreadCombo,
        ActionCatalogKey twinbloodFollowup,
        ActionCatalogKey twinfangFollowup)
    {
        var sinceMs = frame.Header.SampledAtMs - 6_000;
        long swiftskinSeq = 0, hunterSeq = 0, bloodSeq = 0, fangSeq = 0;

        foreach (ref readonly var entry in frame.ExecutionHistory.Entries.Span)
        {
            if (entry.OccurredAtMs < sinceMs
                || entry.State is not (ExecutionHistoryState.Submitted or ExecutionHistoryState.Confirmed))
                continue;

            if (entry.ActionKey == swiftskinTrigger && entry.Sequence > swiftskinSeq)
                swiftskinSeq = entry.Sequence;
            else if (entry.ActionKey == hunterTrigger && entry.Sequence > hunterSeq)
                hunterSeq = entry.Sequence;
            else if (entry.ActionKey == twinbloodFollowup && entry.Sequence > bloodSeq)
                bloodSeq = entry.Sequence;
            else if (entry.ActionKey == twinfangFollowup && entry.Sequence > fangSeq)
                fangSeq = entry.Sequence;
        }

        if (swiftskinSeq > 0 || hunterSeq > 0)
            return swiftskinSeq > hunterSeq && swiftskinSeq > bloodSeq && swiftskinSeq > fangSeq;

        return gauge.DreadCombo == swiftskinDreadCombo;
    }
}
