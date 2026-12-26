using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.ViperAI.ViperPolicy;
using static AEAssist4.Jobs.Viper.ViperActions;
using static AEAssist4.Jobs.Viper.ViperJobFacts;

namespace AEAssist.ACR.ViperAI;

/// <summary>蝰蛇剑士 oGCD 分层优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class ViperOgcdRules
{
    // 已知长轴高难跳过 0m 起手药、改为对齐 2m/8m 爆发的剩余时长门槛（按爆发窗口起点冻结，不在窗口内翻转）。
    private const long OpenerPotionDeferRemainingMs = 505_000;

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
        PriorityPhase<ViperContext>.Rule("vpr.ogcd.true-north-early", OgcdEarlyTrueNorth, CanEvaluateEarlyTrueNorth),
        PriorityPhase<ViperContext>.Rule(
            "vpr.ogcd.residual-override",
            ViperResidualOverride.EvaluateOgcd,
            static (in ViperContext ctx) => ViperResidualOverride.IsActive && IsResidualOgcdEnabled(in ctx)),
        PriorityPhase<ViperContext>.Rule("vpr.ogcd.serpents-ire", SerpentsIreBurst, CanEvaluateSerpentsIre),
        PriorityPhase<ViperContext>.Rule("vpr.ogcd.true-north", OgcdTrueNorth, CanEvaluateNonReawaken),
        PriorityPhase<ViperContext>.Rule("vpr.ogcd.potion", BurstPotion),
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

    // 强碎灵蛇空插槽与祖灵大蛇牙（无传承追击）可安全承接宿主全局真北规划器下发的 EarlyWeaveNow，绝不挤占强制追击。
    private static bool CanEvaluateEarlyTrueNorth(in ViperContext ctx) =>
        ctx.HasTarget
        && (!ctx.InReawakenWindow
            || (ctx.Gauge.AnguineTribute == 1 && ctx.Gauge.SerpentCombo == ViperSerpentCombo.None));

    // 祖灵降临首拍后（AnguineTribute == MaxTribute 且无传承追击）存在完整 1.87s 单插槽，允许顺手织入蛇灵气避免 11.2s 冷却漂移。
    private static bool CanEvaluateSerpentsIre(in ViperContext ctx) =>
        !ctx.InReawakenWindow
        || (ctx.Gauge.AnguineTribute == ctx.MaxTribute && ctx.Gauge.SerpentCombo == ViperSerpentCombo.None);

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

    // 4b. 爆发/双盘蛇拥挤提前真北：仅当宿主全局真北规划器确认身位锁窗并下发 EarlyWeaveNow 时抢先穿插（严格位于强制追击之后）。
    private static ResolverResult OgcdEarlyTrueNorth(in ViperContext ctx)
    {
        if (!ctx.HasTarget
            || !MeleePositionalQuery.IsEarlyWeaveTrueNorthRequested(ctx.Frame, in ctx.Target, ctx.Frame.WorldHints.MeleePositional))
        {
            return ResolverResult.NoDecision;
        }

        return EvaluateTrueNorthCore(in ctx);
    }

    // 5. 蛇灵气（120s 爆发开关与时间轴对齐）。
    private static ResolverResult SerpentsIreBurst(in ViperContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 0)) != 0)
            return ResolverResult.NoDecision;

        if (!ctx.Frame.BurstDisabled
            && !ctx.PackDying
            && !(ctx.IsDyingNonBossTarget && ctx.AoeHits <= 1 && !ctx.DumpBeforeFightEnd)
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

    // 5b. 自动真北（遵循宿主全局真北协同指令与 8 码趋近预开窗，无反馈时回退末段插槽几何判定）。
    private static ResolverResult OgcdTrueNorth(in ViperContext ctx) =>
        EvaluateTrueNorthCore(in ctx);

    private static ResolverResult EvaluateTrueNorthCore(in ViperContext ctx)
    {
        if (!ctx.HasTarget || ctx.Level < TrueNorthLevel)
            return ResolverResult.NoDecision;

        var target = ctx.Target;
        var feedback = ctx.Frame.WorldHints.MeleePositional;
        if (!MeleePositionalQuery.CanWeaveSelfBuffTrueNorthInRange(
            ctx.MeleeReach,
            ctx.Distance,
            ctx.ApproachingMeleeSoon,
            in feedback,
            target.ObjectId))
        {
            return ResolverResult.NoDecision;
        }

        var plan = ctx.Policy.EvaluatePositionalPlan(ctx.Frame, ctx.CallbackContext);
        if (MeleePositionalQuery.ShouldWeaveTrueNorth(
            ctx.Frame,
            in TrueNorth,
            in target,
            in plan,
            in feedback,
            downtimeInMs: ctx.DowntimeInMs))
        {
            return SelfOgcd(TrueNorth);
        }

        return ResolverResult.NoDecision;
    }

    // 6. 灵巧爆发药（双数分钟祖灵入窗前启用；已知 >=505s 长时间轴高难优先对齐 2m 双祖灵与 8m 爆发）。
    private static ResolverResult BurstPotion(in ViperContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 1)) != 0)
            return ResolverResult.NoDecision;

        var burst = ctx.BurstClock;
        var inOpenerCycle = burst.OwnBurstCount <= 1
            && (burst.SinceBurstStartMs is null || burst.SinceBurstStartMs < 60_000)
            && ctx.NowMs < 60_000;
        // 用爆发窗起点的剩余时长判定（当前剩余 + 已入窗时长），整个开场窗内保持同一结论，
        // 避免窗口中途跌破门槛后补出一瓶与爆发错位的晚起手药。
        var burstElapsedMs = Math.Max(0L, burst.SinceBurstStartMs ?? 0L);
        var deferOpenerPotTo2m = inOpenerCycle
            && ctx.FightRemainingMs < long.MaxValue
            && ctx.FightRemainingMs >= OpenerPotionDeferRemainingMs - burstElapsedMs;

        if (!deferOpenerPotTo2m
            && ctx.Frame.AutoPotionEnabled
            && ctx.HasTarget
            && ctx.MeleeReach
            && (ctx.ReadyToReawakenMs > 0 || (ctx.ReawakenedMs > 0 && ctx.Gauge.AnguineTribute == ctx.MaxTribute))
            && burst.IsWithinBurstWindow(postStartMs: 22_000, preStartMs: 4_500)
            && (burst.HasOpenedBurst || ctx.Timeline.HasBurstWindows || burst.ExpectedInMs is <= 8_500 || ctx.InOwnBurst)
            && BurstPotionGuard.CanUse(ctx.Frame, Potion.Key, in ctx.Target, ctx.FightRemainingMs, ctx.DowntimeInMs))
        {
            return IntentBuild.Potion(Potion.Key);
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
