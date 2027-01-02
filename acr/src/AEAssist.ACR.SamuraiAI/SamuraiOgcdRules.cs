using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using static AEAssist.ACR.SamuraiAI.SamuraiPolicy;
using static AEAssist4.Jobs.Samurai.SamuraiActions;
using static AEAssist4.Jobs.Samurai.SamuraiJobFacts;

namespace AEAssist.ACR.SamuraiAI;

/// <summary>武士 oGCD 分层优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class SamuraiOgcdRules
{
    private const long ProcMarginMs = 250;
    private const byte KenkiOvercapThreshold = 90;
    private const long ThirdEyeMinLeadMs = 450;
    private const long ThirdEyeMaxLeadMs = 3_400;
    private const long ThirdEyeUrgentLeadMs = 1_800;
    private const long ThirdEyeKenkiPreDumpLeadMs = 4_200;
    private const long ThirdEyeDebounceMs = 1_500;

    internal static readonly PriorityRule<SamuraiContext>[] OffensiveOgcdRules =
    [
        new("sam.ogcd.ikishoten", IkishotenBurst),
        new("sam.ogcd.potion", BurstPotion),
        new("sam.ogcd.shoha-urgent", UrgentShohaMeditation),
        new("sam.ogcd.meikyo", MeikyoShisuiWindow),
        new("sam.ogcd.true-north-early", EarlyAutoTrueNorth),
        new("sam.ogcd.senei-guren", SeneiOrGuren),
        new("sam.ogcd.zanshin", ZanshinBurst),
        new("sam.ogcd.shoha", ShohaMeditation),
        new("sam.ogcd.true-north", AutoTrueNorth),
        new("sam.ogcd.hagakure", HagakureConvert),
        new("sam.ogcd.third-eye-kenki", OffensiveThirdEyeKenki),
        new("sam.ogcd.shinten-kyuten", ShintenOrKyuten),
        new("sam.ogcd.yaten-experiment", YatenExperiment),
        new("sam.ogcd.gyoten", GyotenGapClose),
    ];

    internal static readonly PriorityPhase<SamuraiContext>[] Phases =
    [
        PriorityPhase<SamuraiContext>.Rule("sam.ogcd.channel-guard", ChannelGuardRule),
        PriorityPhase<SamuraiContext>.Rule("sam.ogcd.personal-defense", PersonalDefense),
        PriorityPhase<SamuraiContext>.Rule("sam.ogcd.third-eye-urgent", UrgentOffensiveThirdEye),
        PriorityPhase<SamuraiContext>.Rule(
            "sam.ogcd.residual-override",
            SamuraiResidualOverride.EvaluateOgcd,
            guard: static (in SamuraiContext ctx) => SamuraiResidualOverride.IsActive && IsResidualOgcdEnabled(in ctx)),
        PriorityPhase<SamuraiContext>.Table(CanEvaluateOffensiveOgcd, OffensiveOgcdRules),
    ];

    private static bool IsResidualOgcdEnabled(in SamuraiContext ctx) =>
        ctx.InCombat
        && ctx.HasTargetOrUptime
        && ctx.Level >= MaxLevel
        && !ctx.UseAoeRotation
        && !ctx.Frame.BurstDisabled
        && !ctx.PackDying;

    private static ulong GetEffectiveSuppressedOgcdMask(in SamuraiContext ctx)
    {
        if (!SamuraiResidualOverride.HasSuppressRules || !IsResidualOgcdEnabled(in ctx))
            return 0UL;

        return SamuraiResidualOverride.GetSuppressedOgcdMask(in ctx);
    }

    /// <summary>按分层优先级阶段求值武士 oGCD 决策，并输出命中的稳定规则标识。</summary>
    public static ResolverResult Evaluate(in SamuraiContext ctx, out string? matchedRuleId)
    {
        if (!ctx.InCombat)
        {
            if (ctx.Frame.ExecutionWindow.PrePullOpenMs is > 0)
            {
                var prePull = PrePullMeikyoShisui(in ctx);
                matchedRuleId = prePull.Outcome == ResolverOutcome.Execute ? "sam.ogcd.prepull-meikyo" : null;
                return prePull;
            }

            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        return PriorityChain.EvaluatePhases<SamuraiContext>(Phases, in ctx, out matchedRuleId);
    }

    // 倒计时预开明镜止水（倒数 14s..1s 之间针对首领/训练假人预开一层明镜，确保起手直接月光/花车并提前起转 55s 充能）。
    private static ResolverResult PrePullMeikyoShisui(in SamuraiContext ctx)
    {
        var countdown = ctx.Frame.ExecutionWindow.PrePullOpenMs;
        if (countdown is not (> PrePullMeikyoMinLeadMs and <= PrePullMeikyoMaxLeadMs)
            || ctx.Level < MeikyoShisuiLevel
            || ctx.Frame.BurstDisabled
            || ctx.Policy.Experiments.ShouldHoldMeditateChannel(ctx.Frame)
            || ctx.HasMeikyo
            || ctx.IsMeikyoPending
            || ctx.HasTendo
            || ctx.Target is not { } preTarget
            || !TargetQuery.IsBossOrHighEndTarget(ctx.Frame, in preTarget)
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, MeikyoShisui.Key, MeikyoGraceMs)
            || !Ready(ctx.Frame, MeikyoShisui))
        {
            return ResolverResult.NoDecision;
        }

        return ResolverResult.Execute(
            IntentBuild.Ogcd(MeikyoShisui.Key, target: ActionTarget.Self).Intent with
            {
                PrePull = true,
                OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle,
            });
    }

    private static bool CanEvaluateOffensiveOgcd(in SamuraiContext ctx) =>
        ctx.HasTargetOrUptime;

    // 0a. 默想通道引导锁：引导中或刚起手尚未落地期间挂起当前 lane，防止打断默想。
    // 自动实验默想已请求退出时释放（手动默想始终保留原有 ChannelGuard 保护）。
    private static ResolverResult ChannelGuardRule(in SamuraiContext ctx) =>
        ctx.Policy.Experiments.ShouldHoldMeditateChannel(ctx.Frame) ? ResolverResult.StopLane : ResolverResult.NoDecision;

    // 0b. 个人生存自保（心眼与天眼通，无目标或脱离近战时仍可开启）。
    private static ResolverResult PersonalDefense(in SamuraiContext ctx)
    {
        if (!ctx.Frame.AutoMitigationEnabled || FrameQuery.HpPercent(ctx.Frame.Player) is not { } hp)
            return ResolverResult.NoDecision;

        if (hp <= 35 && ctx.Level >= ThirdEyeLevel
            && !HasStatus(ctx.Frame, ThirdEyeStatus) && !HasStatus(ctx.Frame, TengentsuStatus)
            && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, ThirdEye.Key, ThirdEyeDebounceMs)
            && Ready(ctx.Frame, ThirdEye))
        {
            return SelfOgcd(ThirdEye);
        }

        return ResolverResult.NoDecision;
    }

    // 0c. 临门或脱目标（如转场全屏 AoE）主动心眼/天眼通赚剑气：独立于自动减伤开关，保证必吃伤害前最后插槽不漏开。
    private static ResolverResult UrgentOffensiveThirdEye(in SamuraiContext ctx)
    {
        if (!CanUseOffensiveThirdEyeBase(in ctx)
            || !TryGetGuaranteedIncomingHitMs(in ctx, ThirdEyeMaxLeadMs, out var ttiMs))
        {
            return ResolverResult.NoDecision;
        }

        if (ctx.HasTargetOrUptime && ttiMs > ThirdEyeUrgentLeadMs)
            return ResolverResult.NoDecision;

        return ShouldPopThirdEyeForKenki(in ctx, ttiMs)
            ? SelfOgcd(ThirdEye)
            : ResolverResult.NoDecision;
    }

    // 8.5. 常规主动心眼/天眼通赚剑气（+10 剑气，15s CD，独立于自动减伤开关）：
    //      放在爆发核心能力技之后、震天之前；若剑气 >= 95 且距判定 > 1.8s，让震天先泄 25 剑气再开天眼避免溢出。
    private static ResolverResult OffensiveThirdEyeKenki(in SamuraiContext ctx)
    {
        if (!CanUseOffensiveThirdEyeBase(in ctx)
            || !TryGetGuaranteedIncomingHitMs(in ctx, ThirdEyeMaxLeadMs, out var ttiMs))
        {
            return ResolverResult.NoDecision;
        }

        if (ctx.EffectiveKenki >= KenkiCap - 5
            && ttiMs > ThirdEyeUrgentLeadMs
            && ReadyOnTarget(ctx.Frame, Shinten, ctx.Target, ctx.WithinMelee))
        {
            return ResolverResult.NoDecision;
        }

        return ShouldPopThirdEyeForKenki(in ctx, ttiMs)
            ? SelfOgcd(ThirdEye)
            : ResolverResult.NoDecision;
    }

    private static bool CanUseOffensiveThirdEyeBase(in SamuraiContext ctx) =>
        ctx.AutoThirdEyeForKenkiEnabled
        && ctx.Level >= ThirdEyeLevel
        && !HasStatus(ctx.Frame, ThirdEyeStatus)
        && !HasStatus(ctx.Frame, TengentsuStatus)
        && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, ThirdEye.Key, ThirdEyeDebounceMs)
        && Ready(ctx.Frame, ThirdEye);

    private static bool ShouldPopThirdEyeForKenki(in SamuraiContext ctx, long ttiMs)
    {
        if (ctx.EffectiveKenki <= KenkiCap - 10)
            return true;

        if (ctx.Level >= TengentsuLevel && (FrameQuery.HpPercent(ctx.Frame.Player) ?? 100) <= 90)
            return true;

        return ctx.EffectiveKenki <= KenkiCap - 5 && ttiMs <= ThirdEyeUrgentLeadMs;
    }

    /// <summary>
    /// 聚合三层必吃伤害信号（零堆分配），委托 <see cref="MeleeMitigationQuery.TryGetGuaranteedIncomingHitMs"/>。
    /// </summary>
    internal static bool TryGetGuaranteedIncomingHitMs(in SamuraiContext ctx, long maxLeadMs, out long timeToImpactMs) =>
        MeleeMitigationQuery.TryGetGuaranteedIncomingHitMs(
            ctx.Frame,
            ctx.Timeline,
            ctx.TimelineNowMs,
            ThirdEyeMinLeadMs,
            maxLeadMs,
            out timeToImpactMs);

    // 1. 意气冲天：剑气 <= 50 且非禁止爆发时优先开启，生成奥义斩浪与残心预备（残血小怪保留）。
    //    起手前 5 秒或低剑气（<= 35）时不因临近团辅而空转 120s 冷却；终战残血有残心时放宽至 > 1.5s。
    private static ResolverResult IkishotenBurst(in SamuraiContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 0)) != 0)
            return ResolverResult.NoDecision;

        var burst = ctx.BurstClock;
        var timelineForbidsIkishoten = burst.IsTimelineForbidden
            && burst.NextTimelineBurstInMs > 10_000;
        var openerApproachUptime = ctx.Target is { } openerTarget
            && TargetQuery.IsBossOrHighEndTarget(ctx.Frame, in openerTarget)
            && !ctx.TrashPack.IsDungeonTrash
            && !ctx.HasFugetsu
            && !ctx.HasFuka
            && ctx.SenCount == 0
            && ctx.TimelineNowMs < 5_000
            && (ctx.ApproachingMeleeSoon || ctx.Distance is <= 10f);
        var dyingNonHighEndBoss = ctx.DyingDungeonBoss
            || (ctx.FightRemainingMs == long.MaxValue
                && ctx.Frame.Encounter.IsHighEndDuty != true
                && ctx.SaveBurst
                && ctx.Target is { IsDummy: not true, IsPlayerCharacter: not true } ikiTarget
                && TargetQuery.IsBossOrHighEndTarget(ctx.Frame, in ikiTarget)
                && FrameQuery.HpPercent(ikiTarget) is <= 4);
        var minFightRemaining = ctx.Level >= ZanshinLevel || ctx.EffectiveKenki < ShintenCost ? 1_500L : 2L * ctx.GcdMs;
        if (!ctx.Frame.BurstDisabled && !ctx.PackDying && !dyingNonHighEndBoss && (ctx.HasUptime || openerApproachUptime) && ctx.EffectiveKenki <= KenkiCap - IkishotenKenkiGain
            && ctx.FightRemainingMs > minFightRemaining && ctx.GlobalDowntimeInMs > 5_000
            && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Ikishoten.Key, KenkiGuardMs)
            && Ready(ctx.Frame, Ikishoten)
            && !timelineForbidsIkishoten)
        {
            return SelfOgcd(Ikishoten);
        }

        return ResolverResult.NoDecision;
    }

    // 2. 刚力爆发药（可选开关，偶数分钟或自身爆发窗内，留足 800ms 织入窗防卡 GCD）。
    private static ResolverResult BurstPotion(in SamuraiContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 1)) != 0)
            return ResolverResult.NoDecision;

        var burst = ctx.BurstClock;
        if (ctx.Frame.AutoPotionEnabled
            && ctx.MeleeReach
            && ctx.HasFugetsu
            && (ctx.InOwnBurst || burst.RemainingMs > ProcMarginMs)
            && burst.IsWithinBurstWindow(postStartMs: 22_000)
            && BurstPotionGuard.CanUse(ctx.Frame, Potion.Key, ctx.Target, ctx.FightRemainingMs, ctx.GlobalDowntimeInMs))
        {
            return IntentBuild.Potion(Potion.Key);
        }

        return ResolverResult.NoDecision;
    }

    // 2.5 照破防溢出抢救：满 3 层剑压且下一发 GCD 即将打出居合术/奥义斩浪时，优先于闪影/残心/明镜倾泻。
    private static ResolverResult UrgentShohaMeditation(in SamuraiContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 2)) != 0)
            return ResolverResult.NoDecision;

        var nextGcdGrantsMeditation = HasStatus(ctx.Frame, OgiNamikiriReadyStatus)
            || ctx.SenCount >= 3
            || (ctx.SenCount == 2 && ctx.UseAoeIaijutsu)
            || (ctx.SenCount == 1 && ctx.NeedsHiganbana);

        if (ctx.Meditation >= MeditationCap
            && nextGcdGrantsMeditation
            && ReadyOnTarget(ctx.Frame, Shoha, ctx.Target, ctx.Distance is <= LineLength))
        {
            return IntentBuild.Ogcd(Shoha.Key, target: ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    // 3. 明镜止水：不在连击中段、无现成明镜/天道时，防满层溢出或对齐团辅开启；
    //    若双 buff 已在身且急需补 1 闪彼岸花，优先让 2 段雪风补齐 DoT 再交第二层明镜；
    //    终战 <= 6 GCD 内持 3 闪且无天道时允许开明镜升格天道雪月花；4 人本小怪双充能仅满 2 层或临近溢出交 1 留 1 给 Boss。
    private static ResolverResult MeikyoShisuiWindow(in SamuraiContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 3)) != 0)
            return ResolverResult.NoDecision;

        var lastCombo = ctx.Frame.Player.Combo is { RemainingMs: > 0 } activeCombo ? activeCombo.LastActionId : 0;
        var midBranchCombo = lastCombo == Jinpu.CanonicalId || lastCombo == Shifu.CanonicalId;
        var starterCombo = lastCombo == Hakaze.CanonicalId
            || lastCombo == GyofuId
            || lastCombo == Fuga.CanonicalId
            || lastCombo == Fuko.CanonicalId;
        var mini = ctx.BuildMiniState();
        var timeToCapMs = SamuraiMicroRollout.ComputeMeikyoTimeToCapMs(in mini);
        var nearMeikyoCap = timeToCapMs <= 3 * ctx.GcdMs
            || mini.MeikyoMaxCharges <= 1;
        var waitForHiganbana = !nearMeikyoCap
            && !ctx.SkipTrashHiganbana
            && ctx.Target is { } enemyTarget
            && ctx.SenCount <= 1
            && (ctx.CircleHits < 3 || ctx.Frame.AoeDisabled)
            && ctx.HasFugetsu
            && (ctx.Level < ShifuLevel || HasStatus(ctx.Frame, FukaStatus))
            && NeedsHiganbana(ctx.Frame, enemyTarget, ctx.Level, ctx.Timeline, ctx.TimelineNowMs,
                ctx.FightRemainingMs, ctx.GlobalDowntimeInMs, ctx.GcdMs, ctx.BurstClock.RemainingMs, !ctx.Frame.AoeDisabled && ctx.GokenHits >= 3);
        var endgameTendo = SamuraiMicroRollout.ShouldPopMeikyoForEndgameTendo(in mini, ctx.Level);
        var meikyoWindowReady = SamuraiMicroRollout.ShouldOpenMeikyoWindow(
            in mini,
            ctx.Level,
            ctx.SaveTrashBurst,
            ctx.ExpectedSoon,
            ctx.Timeline.HasBurstWindows);
        var senAllowed = ctx.SenCount < 3 || endgameTendo;
        // 避免明镜止水顶掉已起手的刃风/晓风/风光连击，仅在终战天道、真实团辅/时间轴爆发窗、起手/复活无双 buff 或充能即将溢层时放行。
        var inPartyOrTimelineBurst = ctx.BurstClock.ActiveRaidBuffRemainingMs > ProcMarginMs
            || ctx.BurstClock.IsTimelineAllowed;
        var comboBlocksMeikyo = midBranchCombo
            || (starterCombo
                && !inPartyOrTimelineBurst
                && timeToCapMs > ctx.GcdMs
                && !(!ctx.HasFugetsu && !ctx.HasFuka && ctx.SenCount == 0));
        // 中盘双增益健康且缺雪闪时（0 闪或已有花+月 2 闪），若非充能临溢、爆发末窗或终战天道，暂缓 1-2 GCD 先用常规刃风->雪风拿雪闪，
        // 避免明镜止水把宝贵层数浪费在 340 威力雪风上。
        var burstRem = ctx.BurstClock.RemainingMs;
        var burstEndingSoon = burstRem > 0 && burstRem <= 4L * ctx.GcdMs;
        var waitForSetsu = ctx.Level >= YukikazeLevel
            && (ctx.Sen & SamuraiSen.Setsu) == 0
            && !ctx.UseAoeRotation
            && ctx.HasFugetsu
            && ctx.HasFuka
            && !endgameTendo
            && !ctx.DumpBeforeFightEnd
            && !ctx.DowntimeSoon
            && timeToCapMs > 2L * ctx.GcdMs
            && !burstEndingSoon
            && (ctx.SenCount == 0 || ctx.SenCount == 2);
        var openerApproachUptime = ctx.Target is { } openerTarget
            && TargetQuery.IsBossOrHighEndTarget(ctx.Frame, in openerTarget)
            && !ctx.TrashPack.IsDungeonTrash
            && !ctx.HasFugetsu
            && !ctx.HasFuka
            && ctx.SenCount == 0
            && ctx.TimelineNowMs < 5_000
            && (ctx.ApproachingMeleeSoon || ctx.Distance is <= 10f);

        if (!ctx.Frame.BurstDisabled && !ctx.DyingDungeonBoss && (ctx.HasUptime || openerApproachUptime) && !ctx.HasMeikyo && !ctx.IsMeikyoPending && !ctx.HasTendo
            && (!comboBlocksMeikyo || endgameTendo)
            && !(ctx.IsDyingNonBossTarget && !nearMeikyoCap)
            && senAllowed && ctx.FightRemainingMs > (endgameTendo ? 1_300L : 2 * ctx.GcdMs) && ctx.GlobalDowntimeInMs > 4_000
            && !waitForHiganbana
            && !waitForSetsu
            && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, MeikyoShisui.Key, MeikyoGraceMs)
            && Ready(ctx.Frame, MeikyoShisui)
            && meikyoWindowReady)
        {
            return SelfOgcd(MeikyoShisui);
        }

        return ResolverResult.NoDecision;
    }

    // 4. 必杀剑·闪影 / 必杀剑·红莲（共享复唱，等待风月增伤，残血小怪保留；若残心临期且剑气不足兼顾则先打残心）。
    private static ResolverResult SeneiOrGuren(in SamuraiContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 4)) != 0)
            return ResolverResult.NoDecision;

        if (PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Senei.Key, KenkiGuardMs)
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Guren.Key, KenkiGuardMs))
        {
            return ResolverResult.NoDecision;
        }

        var zanshinRemaining = Remaining(ctx.Frame, ZanshinReadyStatus);
        var urgentZanshinBeforeSenei = ctx.HasZanshinReady
            && zanshinRemaining <= 6_000
            && ctx.EffectiveKenki is >= ZanshinCost and < ZanshinCost + SeneiGurenCost
            && ReadyOnTarget(ctx.Frame, Zanshin, ctx.Target, ctx.Distance is <= ConeRadius);
        var seneiReady = ReadyOnTarget(ctx.Frame, Senei, ctx.Target, ctx.WithinMelee);
        var gurenReady = ReadyOnTarget(ctx.Frame, Guren, ctx.Target, ctx.Distance is <= LineLength);

        var burst = ctx.BurstClock;
        var holdSeneiForBurst = burst.RemainingMs <= ProcMarginMs
            && !ctx.TrashPack.IsDungeonTrash
            && !ctx.DumpBeforeFightEnd
            && burst.ExpectedInMs is { } seneiExp
            && seneiExp < ctx.FightRemainingMs
            && (ctx.ExpectedSoon
                || (seneiExp <= 6_500
                    && (!burst.HasOpenedBurst
                        || ctx.FightRemainingMs == long.MaxValue
                        || (ctx.FightRemainingMs % 60_000) > seneiExp + 2_000)));

        if (!ctx.Frame.BurstDisabled && !ctx.PackDying && !ctx.DyingDungeonBoss && !urgentZanshinBeforeSenei && ctx.HasUptime
            && (ctx.HasFugetsu || ctx.DumpBeforeFightEnd) && ctx.EffectiveKenki >= SeneiGurenCost
            && !holdSeneiForBurst)
        {
            if (!ctx.Frame.AoeDisabled && gurenReady && ctx.Target is { } aim && GurenHitsAnotherEnemy(ctx.Frame, aim))
                return IntentBuild.Ogcd(Guren.Key, target: ctx.Hostile);
            if (seneiReady)
                return IntentBuild.Ogcd(Senei.Key, target: ctx.Hostile);
            if (ctx.Level < SeneiLevel && gurenReady)
                return IntentBuild.Ogcd(Guren.Key, target: ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    // 5. 残心（Lv96+，50 剑气，优先落在团辅或防过期）。
    private static ResolverResult ZanshinBurst(in SamuraiContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 5)) != 0)
            return ResolverResult.NoDecision;

        var zanshinRemaining = Remaining(ctx.Frame, ZanshinReadyStatus);
        var burst = ctx.BurstClock;
        var holdZanshinForBurst = burst.RemainingMs <= ProcMarginMs
            && !ctx.TrashPack.IsDungeonTrash
            && !ctx.DumpBeforeFightEnd
            && !ctx.DowntimeSoon
            && zanshinRemaining > 6_000
            && (ctx.ExpectedSoon
                || (burst.ExpectedWithin(14_000) && burst.CanCarry(zanshinRemaining, 2L * ctx.GcdMs)));
        if (ctx.HasZanshinReady && !ctx.DyingDungeonBoss && ctx.EffectiveKenki >= ZanshinCost
            && (ctx.HasFugetsu || ctx.DumpBeforeFightEnd || ctx.DowntimeSoon || zanshinRemaining <= 4_000)
            && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Zanshin.Key, KenkiGuardMs)
            && ReadyOnTarget(ctx.Frame, Zanshin, ctx.Target, ctx.Distance is <= ConeRadius)
            && !holdZanshinForBurst)
        {
            return IntentBuild.Ogcd(Zanshin.Key, target: ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    // 6. 照破（3 层剑压满即用，绝不在居合术/奥义斩浪前溢出）。
    private static ResolverResult ShohaMeditation(in SamuraiContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 6)) != 0)
            return ResolverResult.NoDecision;

        var burst = ctx.BurstClock;
        var holdShohaForBurst = burst.RemainingMs <= ProcMarginMs
            && !ctx.DumpBeforeFightEnd
            && !ctx.DowntimeSoon
            && ctx.SenCount < 2
            && !HasStatus(ctx.Frame, OgiNamikiriReadyStatus)
            && (ctx.ExpectedSoon || (burst.ExpectedInMs is { } shohaExp && shohaExp < ctx.FightRemainingMs && shohaExp <= 12_000));
        if (ctx.Meditation >= MeditationCap
            && (ctx.HasFugetsu || ctx.DumpBeforeFightEnd || ctx.DowntimeSoon || ctx.SenCount >= 2 || HasStatus(ctx.Frame, OgiNamikiriReadyStatus))
            && ReadyOnTarget(ctx.Frame, Shoha, ctx.Target, ctx.Distance is <= LineLength)
            && !holdShohaForBurst)
        {
            return IntentBuild.Ogcd(Shoha.Key, target: ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    // 4b. 爆发拥挤/末插槽/快 GCD 提前真北：收到 EarlyWeaveNow/WeaveNow、处于末段唯一能力技插槽，
    //     或在 2.14s 快 GCD 下存在竞争能力技会挤掉二插时，抢先于闪影/残心/照破穿插真北以防被饿死或触发宿主强卡 GCD。
    private static ResolverResult EarlyAutoTrueNorth(in SamuraiContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 7)) != 0)
            return ResolverResult.NoDecision;

        if (ctx.Target is not { } target
            || !ShouldPromoteTrueNorth(in ctx, in target, ctx.Frame.WorldHints.MeleePositional, out var lateWindowMs))
        {
            return ResolverResult.NoDecision;
        }

        return EvaluateAutoTrueNorthCore(in ctx, in target, lateWindowMs);
    }

    // 7. 自动真北：目标非全向、下一发真实 GCD 需要背/侧身位（月光/花车，含明镜在途双插，排除 AoE/雪风/居合/斩浪），
    //    遵循宿主全局真北指令（机制将到位或为后续锁窗留层时暂缓），无反馈时回退末段插槽几何判定。
    private static ResolverResult AutoTrueNorth(in SamuraiContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 7)) != 0)
            return ResolverResult.NoDecision;

        return ctx.Target is { } target ? EvaluateAutoTrueNorthCore(in ctx, in target, lateWeaveWindowMs: null) : ResolverResult.NoDecision;
    }

    private static bool ShouldPromoteTrueNorth(
        in SamuraiContext ctx,
        in EntitySnapshot target,
        in MeleePositionalFeedback feedback,
        out long? lateWeaveWindowMs)
    {
        lateWeaveWindowMs = null;
        if (!ctx.Frame.AutoTrueNorthEnabled
            || ctx.Level < TrueNorthLevel
            || (!ctx.MeleeReach && !(ctx.ApproachingMeleeSoon && ctx.Distance is <= 6f))
            || HasStatus(ctx.Frame, JobActionPositional.TrueNorthStatusId)
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, TrueNorth.Key, TrueNorthDebounceMs)
            || !Ready(ctx.Frame, TrueNorth))
        {
            return false;
        }

        var window = ctx.Frame.ExecutionWindow;
        var gcdRem = window.GcdRemainingMs ?? 0;
        var fastWindowMs = ComputeFastGcdSlot1WindowMs(in window);

        var feedbackApplies = feedback.IsAvailable
            && (feedback.TargetObjectId == 0 || feedback.TargetObjectId == target.ObjectId);
        if (feedbackApplies)
        {
            if (feedback.TrueNorthDirective == TrueNorthDirectiveMode.EarlyWeaveNow)
                return true;

            if (feedback.TrueNorthDirective is TrueNorthDirectiveMode.HoldMechanicsWillArrive
                or TrueNorthDirectiveMode.HoldReservedForUpcomingLock
                or TrueNorthDirectiveMode.SuppressDowntimeOrOmni)
            {
                return false;
            }

            if (feedback.TrueNorthDirective == TrueNorthDirectiveMode.WeaveNow)
            {
                // 仅在规划器已明确承诺本次交真北时放宽至全窗；否则仅当本帧确实有下层能力技将要打出时扩至首插窗，
                // 避免手操或无竞争能力技时把常规 WeaveNow 变成提前烧真北。
                if (feedback.TrueNorthActiveOrCommitted)
                {
                    lateWeaveWindowMs = long.MaxValue;
                    return true;
                }

                if (gcdRem > fastWindowMs)
                    return false;

                if (HasFiringCompetitorOgcd(in ctx))
                    lateWeaveWindowMs = fastWindowMs;
                return true;
            }
        }

        if (gcdRem > fastWindowMs)
            return false;

        if (window.RemainingWeaveCapacity <= 1)
        {
            if (HasFiringCompetitorOgcd(in ctx))
                lateWeaveWindowMs = fastWindowMs;
            return true;
        }

        if (window.GcdDurationMs is > 0 and <= 2_250 && HasFiringCompetitorOgcd(in ctx))
        {
            lateWeaveWindowMs = fastWindowMs;
            return true;
        }

        return false;
    }

    private static long ComputeFastGcdSlot1WindowMs(in ExecutionWindow window)
    {
        var weaveBudget = window.WeaveLockBudgetMs is > 0 and var wb ? wb : 650L;
        return MeleePositionalQuery.ComputeTrueNorthWeaveWindowMs(in window) + weaveBudget;
    }

    private static bool HasFiringCompetitorOgcd(in SamuraiContext ctx) =>
        SeneiOrGuren(in ctx).Outcome == ResolverOutcome.Execute
        || ZanshinBurst(in ctx).Outcome == ResolverOutcome.Execute
        || ShohaMeditation(in ctx).Outcome == ResolverOutcome.Execute
        || HagakureConvert(in ctx).Outcome == ResolverOutcome.Execute
        || OffensiveThirdEyeKenki(in ctx).Outcome == ResolverOutcome.Execute
        || ShintenOrKyuten(in ctx).Outcome == ResolverOutcome.Execute
        || GyotenGapClose(in ctx).Outcome == ResolverOutcome.Execute;

    private static ResolverResult EvaluateAutoTrueNorthCore(
        in SamuraiContext ctx,
        in EntitySnapshot target,
        long? lateWeaveWindowMs)
    {
        if (ctx.Level < TrueNorthLevel)
            return ResolverResult.NoDecision;

        // 远离躲机制或拉怪途中准备打燕飞时禁止提前烧真北：仅近战可达或在 6y 内明确回场贴近时放行。
        if (!ctx.MeleeReach && !(ctx.ApproachingMeleeSoon && ctx.Distance is <= 6f))
            return ResolverResult.NoDecision;

        var feedback = ctx.Frame.WorldHints.MeleePositional;
        var plan = ctx.Policy.EvaluatePositionalPlan(ctx.Frame, ctx.CallbackContext);
        if (MeleePositionalQuery.ShouldWeaveTrueNorth(
            ctx.Frame,
            in TrueNorth,
            in target,
            in plan,
            in feedback,
            downtimeInMs: ctx.GlobalDowntimeInMs,
            lateWeaveWindowMs: lateWeaveWindowMs,
            debounceMs: TrueNorthDebounceMs))
        {
            return SelfOgcd(TrueNorth);
        }

        return ResolverResult.NoDecision;
    }

    // 8. 叶隐：仅在停手/终战前无法完成居合术读条时把余闪折算为剑气。
    private static ResolverResult HagakureConvert(in SamuraiContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 8)) != 0)
            return ResolverResult.NoDecision;

        if (ctx.SenCount > 0 && !ctx.Policy.IsPostCastPending(ctx.Frame, ctx.Gauge)
            && SamuraiMicroRollout.ShouldUseHagakure(ctx.BuildMiniState(), ctx.Level)
            && Ready(ctx.Frame, Hagakure))
            return SelfOgcd(Hagakure);

        return ResolverResult.NoDecision;
    }

    // 9. 震天 / 九天：为残心与闪影留足剑气，并防 100 剑气及意气冲天溢出。
    private static ResolverResult ShintenOrKyuten(in SamuraiContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 9)) != 0)
            return ResolverResult.NoDecision;

        if (ctx.EffectiveKenki < ShintenCost)
            return ResolverResult.NoDecision;

        var mini = ctx.BuildMiniState();
        var reserve = ComputeKenkiReserve(in ctx);
        var mustDumpForCap = SamuraiMicroRollout.WillKenkiOvercap(in mini, ctx.Level, ctx.ExpectedSoon, KenkiOvercapThreshold);
        // 必吃伤害在即且即将开启心眼/天眼通赚 +10 剑气：剑气 >= 95 时提前用震天/九天泄气防溢出。
        if (!mustDumpForCap
            && ctx.EffectiveKenki >= KenkiCap - 5
            && ctx.EffectiveKenki >= ShintenCost + reserve
            && CanUseOffensiveThirdEyeBase(in ctx)
            && TryGetGuaranteedIncomingHitMs(in ctx, ThirdEyeKenkiPreDumpLeadMs, out _))
        {
            mustDumpForCap = true;
        }
        var burst = ctx.BurstClock;
        var soloCasualOwnBurst = ctx.InOwnBurst
            && !RaidBuffQuery.HasPartyBuffer(ctx.Frame)
            && ctx.Frame.Encounter.IsHighEndDuty != true;
        var soloHighEndPreOpenerHold = ctx.Frame.Encounter.IsHighEndDuty == true
            && !RaidBuffQuery.HasPartyBuffer(ctx.Frame)
            && !ctx.Timeline.HasBurstWindows
            && burst.ActiveRaidBuffRemainingMs == 0
            && ctx.TimelineNowMs < 5_000;
        var spendInMedicated = HasStatus(ctx.Frame, BurstPotionGuard.MedicatedStatusId)
            && !burst.ExpectedWithin(15_000);
        var spendInBurst = (!soloHighEndPreOpenerHold
                && (ctx.HasFugetsu || ctx.DumpBeforeFightEnd || ctx.DowntimeSoon)
                && (burst.RemainingMs > ProcMarginMs || spendInMedicated || soloCasualOwnBurst || ctx.DumpBeforeFightEnd || ctx.DowntimeSoon))
            && ctx.EffectiveKenki >= ShintenCost + reserve;

        if (!mustDumpForCap && !spendInBurst)
            return ResolverResult.NoDecision;

        // 末段唯一能力技插槽且机制仍在把角色带往目标身位：非防溢出震天让位，避免抢占临门真北兜底窗。
        if (!mustDumpForCap && ShouldYieldLastWeaveForPositionalArrival(in ctx))
            return ResolverResult.NoDecision;

        var useAoeKenki = !ctx.Frame.AoeDisabled && ctx.CircleHits >= 3;
        if (useAoeKenki && Ready(ctx.Frame, Kyuten))
            return SelfOgcd(Kyuten);
        if (ReadyOnTarget(ctx.Frame, Shinten, ctx.Target, ctx.WithinMelee))
            return IntentBuild.Ogcd(Shinten.Key, target: ctx.Hostile);
        if (!ctx.MeleeReach && !ctx.Frame.AoeDisabled && ctx.CircleHits > 0
            && ((ctx.CircleHits >= 2 && !ctx.ApproachingMeleeSoon) || ctx.DumpBeforeFightEnd)
            && Ready(ctx.Frame, Kyuten))
        {
            return SelfOgcd(Kyuten);
        }

        return ResolverResult.NoDecision;
    }

    // 9.5. B15b 实验：5y 内安全自动夜天（默认关闭；有效目标、显式后跳安全、10 剑气、双动作/两插槽、强化燕飞时序）。
    private static ResolverResult YatenExperiment(in SamuraiContext ctx)
    {
        ctx.Policy.Experiments.NoteYatenEdge(in ctx);
        if (!ctx.Policy.Experiments.ShouldUseYaten(in ctx))
            return ResolverResult.NoDecision;

        return IntentBuild.Ogcd(Yaten.Key, target: ctx.Hostile);
    }

    // 10. 必杀剑·晓天：移动中按 HoldGyotenWhileMoving 禁突进；静止时用于爆发尾窗倾泻、或非团辅/溢出/爆发期间远离追击（高难非爆发留剑气进团辅震天）。
    private static ResolverResult GyotenGapClose(in SamuraiContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 10)) != 0)
            return ResolverResult.NoDecision;

        var mini = ctx.BuildMiniState();
        var reserve = ComputeKenkiReserve(in ctx);
        var mustDumpForCap = SamuraiMicroRollout.WillKenkiOvercap(in mini, ctx.Level, ctx.ExpectedSoon, KenkiOvercapThreshold);
        // 必吃伤害在即且即将开启心眼/天眼通赚 +10 剑气：剑气 >= 95 时提前用震天/九天泄气防溢出。
        if (!mustDumpForCap
            && ctx.EffectiveKenki >= KenkiCap - 5
            && ctx.EffectiveKenki >= ShintenCost + reserve
            && CanUseOffensiveThirdEyeBase(in ctx)
            && TryGetGuaranteedIncomingHitMs(in ctx, ThirdEyeKenkiPreDumpLeadMs, out _))
        {
            mustDumpForCap = true;
        }

        var holdGyotenMoving = ctx.Frame.Player.IsMoving == true
            && SettingQuery.ReadBoolOrDefault(ctx.CallbackContext, SamuraiSettings.HoldGyotenWhileMoving, true);
        var gyotenWeaveSafe = ctx.DumpBeforeFightEnd
            || ctx.DowntimeSoon
            || ctx.Frame.ExecutionWindow.RemainingWeaveCapacity >= 2
            || ctx.Frame.ExecutionWindow.GcdRemainingMs is null or 0 or >= 850;
        var burst = ctx.BurstClock;
        var activePartyOrTimelineRem = burst.IsTimelineAllowed
            ? Math.Max(burst.ActiveRaidBuffRemainingMs, burst.TimelineWindowRemainingMs)
            : burst.ActiveRaidBuffRemainingMs;
        var activeRaidBuffTail = activePartyOrTimelineRem > ProcMarginMs
            && activePartyOrTimelineRem <= ctx.GcdMs;
        var medicatedTail = Remaining(ctx.Frame, BurstPotionGuard.MedicatedStatusId) is > ProcMarginMs and var medRem
            && medRem <= ctx.GcdMs;
        // 近战位内晓天与震天同为 10 威力/剑气，仅在终战或真实团辅/爆发药末窗且剑气不足震天时泄出，
        // 避免无增伤自爆发或停手前在近战位强行突进打乱身位或触发危险区拦截。
        var meleeBurstTailDump = ctx.DumpBeforeFightEnd
            || ((activeRaidBuffTail || medicatedTail)
                && ctx.EffectiveKenki - reserve < ShintenCost);
        var gyotenGapClose = !ctx.MeleeReach && !ctx.PackDying && ctx.HasFugetsu
            && (!ctx.UseAoeRotation || mustDumpForCap)
            && (ctx.CircleHits <= 1 || ctx.Distance is > CircleRadius || ctx.Frame.AoeDisabled)
            && SamuraiMicroRollout.ShouldAllowGyotenOutOfMelee(
                in mini,
                ctx.Timeline.HasBurstWindows,
                mustDumpForCap,
                meleeBurstTailDump,
                ctx.ApproachingMeleeSoon);
        // 目标读条中不主动从近战外突进（读不到 IsCasting 时按旧行为放行）；近战位内的真实团辅/终战尾窗倾泻不受影响。
        var targetCalm = ctx.Target is not { IsCasting: true };

        if (!holdGyotenMoving
            && ctx.AutoDamageDashEnabled
            && !ctx.Frame.IsProactiveAttack
            && ctx.Frame.WorldHints.IsDashSafe != false
            && ctx.Frame.WorldHints.ImminentSpecialMode != WorldSpecialMode.NoMovement
            && DamageDashRangeGuard.Allows(ctx.Frame, ctx.Distance)
            && !PendingEffectQuery.WasActionRecentlyRejected(ctx.Frame, Gyoten.Key, 500)
            && gyotenWeaveSafe
            && ctx.EffectiveKenki >= GyotenCost + reserve
            && (ctx.MeleeReach || targetCalm)
            && (meleeBurstTailDump || gyotenGapClose || (!ctx.MeleeReach && mustDumpForCap))
            && ReadyOnTarget(ctx.Frame, Gyoten, ctx.Target, ctx.Distance is <= GyotenRange))
        {
            return IntentBuild.Ogcd(Gyoten.Key, target: ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    private static bool ShouldYieldLastWeaveForPositionalArrival(in SamuraiContext ctx)
    {
        if (!ctx.Frame.AutoTrueNorthEnabled
            || ctx.Level < TrueNorthLevel
            || ctx.DumpBeforeFightEnd
            || ctx.DowntimeSoon
            || HasStatus(ctx.Frame, JobActionPositional.TrueNorthStatusId)
            || !Ready(ctx.Frame, TrueNorth))
        {
            return false;
        }

        var window = ctx.Frame.ExecutionWindow;
        if (window.RemainingWeaveCapacity > 1
            || window.GcdRemainingMs is not (> 0 and <= 1_050)
            || ctx.Target is not { } target)
        {
            return false;
        }

        var feedback = ctx.Frame.WorldHints.MeleePositional;
        if (!feedback.IsAvailable
            || (feedback.TargetObjectId != 0 && feedback.TargetObjectId != target.ObjectId)
            || feedback.TrueNorthDirective != TrueNorthDirectiveMode.HoldMechanicsWillArrive)
        {
            return false;
        }

        var desiredSide = JobActionPositional.IsPositionalSide(feedback.EffectiveDesiredSide)
            ? feedback.EffectiveDesiredSide
            : ctx.Policy.EvaluatePositionalPlan(ctx.Frame, ctx.CallbackContext).Primary.RequiredSide;
        return JobActionPositional.IsPositionalSide(desiredSide)
            && (feedback.TimeToReachRequiredMs > 0
                || MeleePositionalQuery.NeedsTrueNorth(ctx.Frame.Player, in target, desiredSide));
    }

    internal static int ComputeKenkiReserve(in SamuraiContext ctx)
    {
        var zanshinReserve = ctx.HasZanshinReady ? ZanshinCost : 0;
        var seneiSoon = !ctx.Frame.BurstDisabled && !ctx.PackDying && ctx.Level >= GurenLevel
            && (ctx.Level >= SeneiLevel || !ctx.Frame.AoeDisabled)
            && FrameQuery.Action(ctx.Frame, ctx.Level >= SeneiLevel ? Senei.Key : Guren.Key) is
                { IsUnlocked: true, CooldownRemainingMs: >= 0 and <= 5_000 };
        var seneiReserve = seneiSoon ? SeneiGurenCost : 0;
        return zanshinReserve + seneiReserve;
    }
}
