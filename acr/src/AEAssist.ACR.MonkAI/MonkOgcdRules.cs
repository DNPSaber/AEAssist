using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using static AEAssist4.Jobs.Monk.MonkActions;
using static AEAssist4.Jobs.Monk.MonkJobFacts;

namespace AEAssist.ACR.MonkAI;

/// <summary>武僧 oGCD 分层纯优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class MonkOgcdRules
{
    private const int EarthsReplyHpPercent = 80;

    private static readonly PriorityRule<MonkOgcdContext>[] BurstAndChakraRules =
    [
        new("mnk.ogcd.brotherhood", OgcdBrotherhood),
        new("mnk.ogcd.riddle-of-fire", OgcdRiddleOfFire),
        new("mnk.ogcd.chakra-overcap", OgcdChakraOvercap),
        new("mnk.ogcd.true-north-early", OgcdEarlyTrueNorth),
        new("mnk.ogcd.potion", OgcdPotion),
        new("mnk.ogcd.perfect-balance", OgcdPerfectBalance),
        new("mnk.ogcd.true-north", OgcdTrueNorth),
        new("mnk.ogcd.chakra-spender", OgcdChakraSpender),
        new("mnk.ogcd.riddle-of-wind", OgcdRiddleOfWind),
    ];

    /// <summary>分层路由求值的静态 oGCD 优先级阶段表。</summary>
    public static readonly PriorityPhase<MonkOgcdContext>[] Phases =
    [
        PriorityPhase<MonkOgcdContext>.Rule(
            "mnk.ogcd.personal-defense",
            OgcdPersonalDefense),
        PriorityPhase<MonkOgcdContext>.Rule(
            "mnk.ogcd.true-north-approach",
            OgcdApproachTrueNorth,
            guard: static (in MonkOgcdContext ctx) => !ctx.HasUptime && !ctx.IsDowntimeQueueBlocked),
        PriorityPhase<MonkOgcdContext>.Rule(
            "mnk.ogcd.howling-fist-ranged",
            OgcdHowlingFistRanged,
            guard: static (in MonkOgcdContext ctx) => !ctx.HasUptime),
        PriorityPhase<MonkOgcdContext>.Table(
            guard: static (in MonkOgcdContext ctx) => MonkResidualRules.OgcdRules.Length > 0 && IsResidualOgcdEnabled(in ctx),
            MonkResidualRules.OgcdRules),
        PriorityPhase<MonkOgcdContext>.Rule(
            "mnk.ogcd.residual-override",
            MonkResidualOverride.EvaluateOgcd,
            guard: static (in MonkOgcdContext ctx) => MonkResidualOverride.IsActive && IsResidualOgcdEnabled(in ctx)),
        PriorityPhase<MonkOgcdContext>.Table(
            guard: static (in MonkOgcdContext ctx) =>
                ctx.HasUptime && !ctx.IsDowntimeQueueBlocked,
            BurstAndChakraRules),
    ];

    private static bool IsResidualOgcdEnabled(in MonkOgcdContext ctx) =>
        ctx.HasUptime
        && !ctx.IsDowntimeQueueBlocked
        && ctx.Level >= MaxLevel
        && (ctx.Frame.AoeDisabled || ctx.Hits <= 1)
        && !ctx.Frame.BurstDisabled
        && !ctx.HoldLongTrashBurst
        && !ctx.HoldShortTrashBurst;

    private static ulong GetEffectiveSuppressedOgcdMask(in MonkOgcdContext ctx)
    {
        if ((!MonkResidualRules.HasSuppressedOgcdRules && !MonkResidualOverride.HasSuppressRules)
            || !IsResidualOgcdEnabled(in ctx))
        {
            return 0UL;
        }

        return MonkResidualRules.GetSuppressedOgcdMask(in ctx)
            | MonkResidualOverride.GetSuppressedOgcdMask(in ctx);
    }

    /// <summary>按分层优先级阶段求值武僧 oGCD 动作并输出命中规则标识。</summary>
    public static ResolverResult Evaluate(in MonkOgcdContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases<MonkOgcdContext>(Phases, in ctx, out matchedRuleId);

    // 1. 金刚周天回血
    private static ResolverResult OgcdPersonalDefense(in MonkOgcdContext ctx)
    {
        if (!ctx.Frame.AutoMitigationEnabled || FrameQuery.HpPercent(ctx.Frame.Player) is not { } hp)
            return ResolverResult.NoDecision;

        if (ctx.Level >= RiddleOfEarthLevel
            && MonkPolicy.HasStatus(ctx.Frame, EarthsRuminationStatus)
            && MonkPolicy.Ready(ctx.Frame, EarthsReply))
        {
            var ruminationLeft = MonkPolicy.Remaining(ctx.Frame, EarthsRuminationStatus);
            var allyLow = MonkPolicy.HasAllyBelowHp(ctx.Frame, EarthsReplyHpPercent);
            if (hp <= EarthsReplyHpPercent || allyLow || (ruminationLeft <= 3_000 && MonkPolicy.HasAllyBelowHp(ctx.Frame, 95)))
                return MonkPolicy.SelfOgcd(EarthsReply);
        }

        return ResolverResult.NoDecision;
    }

    // 1b. 离开近战且无 5 码范围命中时：满足直线群攻收益、开启自动斗气且停滞达到防抖窗、高斗气防溢出或终战/停手倾泻时，以空闲能力技释放空鸣拳/万象斗气圈。
    private static ResolverResult OgcdHowlingFistRanged(in MonkOgcdContext ctx)
    {
        if (!ctx.Frame.AoeDisabled
            && ctx.Level >= HowlingFistLevel
            && ctx.Gauge.Chakra >= ChakraCost
            && !MonkPolicy.IsChakraSpenderOnDebounce(ctx.Frame)
            && !ctx.YieldChakraForBurst
            && CanUseOutOfMeleeHowlingFist(in ctx)
            && MonkPolicy.ReadyOnTarget(ctx.Frame, HowlingFist, ctx.Target, ctx.Distance is <= EnlightenmentLineLength))
        {
            var ogcd = IntentBuild.Ogcd(HowlingFist.Key, target: ctx.Hostile);
            return ogcd with { Intent = ogcd.Intent with { AllowIdleOgcd = true } };
        }

        return ResolverResult.NoDecision;
    }

    private static bool CanUseOutOfMeleeHowlingFist(in MonkOgcdContext ctx)
    {
        if (ctx.ChakraLineHits * ctx.AoePotency > ctx.SinglePotency)
            return true;

        if (ctx.ApproachingMeleeSoon && !ctx.FightEnding)
            return false;

        if (ctx.ChakraLineHits >= 2)
            return true;

        var rofUrgentRanged = ctx.RofActive && MonkPolicy.Remaining(ctx.Frame, RiddleOfFireStatus) <= 2_000;
        var bhUrgentRanged = ctx.BrotherhoodActive && MonkPolicy.Remaining(ctx.Frame, BrotherhoodStatus) <= 2_000;
        return ctx.RangedChakraStallMs >= MonkPolicy.RangedChakraStallDebounceMs
            || rofUrgentRanged
            || bhUrgentRanged
            || ctx.Gauge.Chakra >= MonkPolicy.ChakraHardOvercapThreshold
            || ctx.FightEnding
            || ctx.DowntimeSoon;
    }

    // 2a. 义结金兰（对齐开场团辅窗）
    private static ResolverResult OgcdBrotherhood(in MonkOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 0)) != 0)
            return ResolverResult.NoDecision;

        if (ctx.AllowBurstWindow
            && !ctx.HoldLongTrashBurst
            && ctx.Level >= BrotherhoodLevel
            && ctx.OpenerSettled
            && !ctx.WaitForExpectedSupport
            && !PartyBuffOverlapQuery.HasOtherPartyMemberBuff(ctx.Frame, BrotherhoodStatus)
            && ctx.FightRemainingMs > 5L * ctx.GcdMs
            && ctx.DowntimeInMs > 5L * ctx.GcdMs
            && MonkPolicy.Ready(ctx.Frame, Brotherhood))
        {
            return MonkPolicy.SelfOgcd(Brotherhood);
        }

        return ResolverResult.NoDecision;
    }

    // 2b. 红莲极意（对齐义结金兰，若金兰即将在 <= 4s 内就绪则略微等待重叠）
    private static ResolverResult OgcdRiddleOfFire(in MonkOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 1)) != 0)
            return ResolverResult.NoDecision;

        if (ctx.AllowBurstWindow
            && !ctx.HoldShortTrashBurst
            && ctx.Level >= RiddleOfFireLevel
            && ctx.OpenerSettled
            && !ctx.WaitForExpectedSupport
            && !ctx.WaitForBrotherhood
            && ctx.FightRemainingMs > 4L * ctx.GcdMs
            && ctx.DowntimeInMs > 4L * ctx.GcdMs
            && MonkPolicy.Ready(ctx.Frame, RiddleOfFire))
        {
            return MonkPolicy.SelfOgcd(RiddleOfFire);
        }

        return ResolverResult.NoDecision;
    }

    // 2c. 义结金兰期间高斗气硬防溢出（>= 8 斗气优先于爆发药/真北/震脚，杜绝 10 斗气溢出）
    private static ResolverResult OgcdChakraOvercap(in MonkOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 3)) != 0)
            return ResolverResult.NoDecision;

        var threshold = ctx.BrotherhoodActive ? (byte)8 : MonkPolicy.ChakraHardOvercapThreshold;
        if (ctx.Gauge.Chakra < threshold || MonkPolicy.IsChakraSpenderOnDebounce(ctx.Frame))
            return ResolverResult.NoDecision;

        return PickChakraSpender(in ctx);
    }

    // 3. 偶数分钟爆发药（红莲/金兰期间或团辅+爆发即将在 1.5 GCD 内落地时提前 1 拍饮用，覆盖梦幻斗舞/乾坤斗气弹）
    private static ResolverResult OgcdPotion(in MonkOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 2)) != 0)
            return ResolverResult.NoDecision;

        var preBurstLead = 3L * ctx.GcdMs / 2L;
        if (!ctx.Frame.AutoPotionEnabled
            || ctx.HoldLongTrashBurst
            || !ctx.HasUptime)
        {
            return ResolverResult.NoDecision;
        }

        var burst = ctx.BurstClock;
        if (!burst.IsWithinBurstWindow(postStartMs: 25_000, preStartMs: preBurstLead))
            return ResolverResult.NoDecision;

        var twoMinuteAnchorOk = ctx.Level < BrotherhoodLevel
            || ctx.BrotherhoodActive
            || ctx.BrotherhoodCd <= preBurstLead
            || ctx.BrotherhoodCd >= 95_000
            || burst.RemainingMs > 0
            || burst.ExpectedInMs <= preBurstLead;
        if (!twoMinuteAnchorOk)
            return ResolverResult.NoDecision;

        var burstActive = ctx.RofActive || ctx.BrotherhoodActive;
        var preBurstReady = !burstActive
            && ctx.AllowBurstWindow
            && ctx.Level >= RiddleOfFireLevel
            && (ctx.RofCd <= preBurstLead || ctx.BrotherhoodCd <= preBurstLead)
            && (burst.RemainingMs > 0 || burst.ExpectedInMs <= preBurstLead || burst.UntilNextBurstMs <= preBurstLead);
        if ((burstActive || preBurstReady)
            && BurstPotionGuard.CanUse(ctx.Frame, Potion.Key, ctx.Target, ctx.FightRemainingMs, ctx.DowntimeInMs))
        {
            return IntentBuild.Potion(Potion.Key);
        }

        return ResolverResult.NoDecision;
    }

    // 4. 满 5 斗气倾泻；若红莲极意/义结金兰/预期团辅极临近（<= 1s）且未临近 10 档溢出，让路高优爆发
    private static ResolverResult OgcdChakraSpender(in MonkOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 3)) != 0)
            return ResolverResult.NoDecision;

        if (ctx.Gauge.Chakra < ChakraCost
            || ctx.YieldChakraForBurst
            || MonkPolicy.IsChakraSpenderOnDebounce(ctx.Frame))
            return ResolverResult.NoDecision;

        return PickChakraSpender(in ctx);
    }

    private static ResolverResult PickChakraSpender(in MonkOgcdContext ctx)
    {
        var allowHowlingFist = ctx.ChakraLineHits * ctx.AoePotency > ctx.SinglePotency
            || (!ctx.MeleeReachable && CanUseOutOfMeleeHowlingFist(in ctx));
        if (ctx.Level >= HowlingFistLevel
            && !ctx.Frame.AoeDisabled
            && allowHowlingFist
            && MonkPolicy.ReadyOnTarget(ctx.Frame, HowlingFist, ctx.Target, ctx.Distance is <= EnlightenmentLineLength))
        {
            return IntentBuild.Ogcd(HowlingFist.Key, target: ctx.Hostile);
        }

        if (MonkPolicy.ReadyOnTarget(ctx.Frame, SteelPeak, ctx.Target, ctx.WithinMeleeRange))
            return IntentBuild.Ogcd(SteelPeak.Key, target: ctx.Hostile);

        return ResolverResult.NoDecision;
    }

    // 5. 疾风极意（卡 CD 释放；若红莲极意在 6s 内就绪且有余裕则对齐红莲）
    private static ResolverResult OgcdRiddleOfWind(in MonkOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 4)) != 0)
            return ResolverResult.NoDecision;

        if (!ctx.Frame.BurstDisabled
            && !ctx.HoldLongTrashBurst
            && ctx.HasUptime
            && ctx.OpenerSettled
            && !ctx.WaitRowForRof
            && ctx.FightRemainingMs > 3L * ctx.GcdMs
            && ctx.DowntimeInMs > 3L * ctx.GcdMs
            && MonkPolicy.Ready(ctx.Frame, RiddleOfWind))
        {
            return MonkPolicy.SelfOgcd(RiddleOfWind);
        }

        return ResolverResult.NoDecision;
    }

    // 6. 震脚（红莲极意期间开启并保证红莲能覆盖必杀技，或红莲前预开铺垫，或防 2/2 充能溢出，或终战倾泻）
    private static ResolverResult OgcdPerfectBalance(in MonkOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 5)) != 0)
            return ResolverResult.NoDecision;

        var gauge = ctx.Gauge;
        var pbState = FrameQuery.Action(ctx.Frame, PerfectBalance.Key);
        var beastChakraCount = MonkPolicy.CountBeastChakras(in gauge);
        var hasThreeBeast = beastChakraCount >= BeastChakraCount;
        var hasFormless = MonkPolicy.HasStatus(ctx.Frame, FormlessFistStatus);
        var rofRemainingMs = ctx.RofActive ? MonkPolicy.Remaining(ctx.Frame, RiddleOfFireStatus) : 0;
        var gcdRemainingMs = Math.Max(0L, ctx.Frame.ExecutionWindow.GcdRemainingMs ?? 0L);
        var pbStacks = MonkPolicy.ReadPerfectBalanceStacks(ctx.Frame);
        var pbCharges = pbState?.CurrentCharges ?? 0;
        var nearCap = MonkPolicy.NearChargeCap(pbState, 3 * ctx.GcdMs);
        var mini = MonkMicroRollout.FromOgcdContext(in ctx, pbState, rofRemainingMs, beastChakraCount, pbStacks);
        var rofCanCoverBlitz = ctx.Level < MasterfulBlitzLevel
            || MonkMicroRollout.CanCompleteBlitzInsideRof(in mini)
            || (nearCap && !MonkMicroRollout.CanHoldForNextRofWithoutOvercap(in mini));
        var urgentRofFinish = ctx.RofActive && rofCanCoverBlitz && rofRemainingMs <= 5 * ctx.GcdMs;
        if (!ctx.HasUptime
            || ctx.Level < PerfectBalanceLevel
            || pbStacks != 0
            || hasThreeBeast
            || gauge.BlitzRemainingMs > 0
            || MonkPolicy.IsPerfectBalanceRecentlyUsed(ctx.Frame)
            || (hasFormless && !urgentRofFinish)
            || !MonkPolicy.Ready(ctx.Frame, PerfectBalance))
        {
            return ResolverResult.NoDecision;
        }

        // 距不可选中停手不足 4 GCD 且战斗仍将延续时不开震脚，防止 3-GCD 震脚 + 必杀技在停手前断档（覆盖 m2s/AoE/低级同步）。
        if (ctx.DowntimeInMs is > 0 && ctx.DowntimeInMs <= 4L * ctx.GcdMs && ctx.FightRemainingMs > 6L * ctx.GcdMs)
            return ResolverResult.NoDecision;

        var pbOvercapSoon = MonkPolicy.NearChargeCap(pbState, ctx.GcdMs)
            && (ctx.Frame.BurstDisabled
                || ctx.Level < RiddleOfFireLevel
                || ctx.RofCd > 7L * ctx.GcdMs + ctx.GcdMs / 2L);
        var pbInBurst = !ctx.Frame.BurstDisabled
            && (ctx.Level < RiddleOfFireLevel || (ctx.RofActive && rofCanCoverBlitz));
        var openerAfterFirstGcd = ctx.RofCd > 0
            || ctx.Gauge.OpoOpoFury > 0
            || ctx.Gauge.RaptorFury > 0
            || ctx.Gauge.CoeurlFury > 0
            || ctx.BurstClock.HasOpenedBurst
            || ctx.Tracker.EngagementGcdCount >= 1
            || (ctx.Frame.ExecutionWindow.GcdRemainingMs ?? 0) > 0;
        var preBurstLeadMs = MonkMicroRollout.ComputeOptimalPbPreBurstLeadMs(in mini);
        var pbPreBurst = !ctx.Frame.BurstDisabled
            && ctx.Level >= RiddleOfFireLevel
            && !ctx.RofActive
            && !ctx.HoldShortTrashBurst
            && ctx.AllowPerfectBalancePreBurstWindow
            && ctx.FightRemainingMs > 6L * ctx.GcdMs
            && ctx.DowntimeInMs > 6L * ctx.GcdMs
            && openerAfterFirstGcd
            && (pbCharges >= 2 || nearCap
                ? ctx.RofCd <= preBurstLeadMs
                : ctx.RofCd == 0);
        var pbAllowedInTrash = !ctx.BossNearlyDead
            && !(ctx.IsDyingNonBossTarget && !nearCap && !ctx.FightEnding)
            && (!ctx.TrashSave
                || (!ctx.Pack.IsDyingPack()
                    && ((pbState?.MaximumCharges ?? 1) < 2 || nearCap)));
        if (pbAllowedInTrash && (pbInBurst || pbPreBurst || pbOvercapSoon || (ctx.FightEnding && ctx.FightRemainingMs >= 3 * ctx.GcdMs)))
            return MonkPolicy.SelfOgcd(PerfectBalance);

        return ResolverResult.NoDecision;
    }

    // 1a. 脱离近战但在 8 码趋近范围或规划器下发指令时允许提前穿插自身增益真北（不受 HasUptime 阶段门控阻断）。
    private static ResolverResult OgcdApproachTrueNorth(in MonkOgcdContext ctx) =>
        ctx.Target is { } target ? EvaluateTrueNorthCore(in ctx, in target) : ResolverResult.NoDecision;

    // 3a. 爆发拥挤提前真北：仅当宿主全局真北规划器确认身位锁窗并下发 EarlyWeaveNow 时抢先穿插。
    private static ResolverResult OgcdEarlyTrueNorth(in MonkOgcdContext ctx)
    {
        if (ctx.Target is not { } target
            || !MeleePositionalQuery.IsEarlyWeaveTrueNorthRequested(ctx.Frame, in target, ctx.Frame.WorldHints.MeleePositional))
        {
            return ResolverResult.NoDecision;
        }

        return EvaluateTrueNorthCore(in ctx, in target);
    }

    // 7. 可选自动真北（遵循宿主全局真北指令，无反馈时回退末段插槽几何判定）
    private static ResolverResult OgcdTrueNorth(in MonkOgcdContext ctx) =>
        ctx.Target is { } target ? EvaluateTrueNorthCore(in ctx, in target) : ResolverResult.NoDecision;

    private static ResolverResult EvaluateTrueNorthCore(in MonkOgcdContext ctx, in EntitySnapshot target)
    {
        if (ctx.Level < TrueNorthLevel)
            return ResolverResult.NoDecision;

        var feedback = ctx.Frame.WorldHints.MeleePositional;
        if (!MeleePositionalQuery.CanWeaveSelfBuffTrueNorthInRange(
            ctx.MeleeReachable,
            ctx.Distance,
            ctx.ApproachingMeleeSoon,
            in feedback,
            target.ObjectId))
        {
            return ResolverResult.NoDecision;
        }

        var plan = ctx.Policy.EvaluatePositionalPlan(ctx.Frame, ctx.Context);
        if (MeleePositionalQuery.ShouldWeaveTrueNorth(
            ctx.Frame,
            in TrueNorth,
            in target,
            in plan,
            in feedback,
            downtimeInMs: ctx.DowntimeInMs,
            debounceMs: MonkPolicy.TrueNorthDebounceMs))
        {
            return MonkPolicy.SelfOgcd(TrueNorth);
        }

        return ResolverResult.NoDecision;
    }
}
