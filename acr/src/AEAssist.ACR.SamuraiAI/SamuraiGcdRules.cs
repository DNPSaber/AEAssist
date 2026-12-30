using System.Numerics;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using static AEAssist.ACR.SamuraiAI.SamuraiPolicy;
using static AEAssist4.Jobs.Samurai.SamuraiActions;
using static AEAssist4.Jobs.Samurai.SamuraiJobFacts;

namespace AEAssist.ACR.SamuraiAI;

/// <summary>武士 GCD 分层优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class SamuraiGcdRules
{
    private const long ProcMarginMs = 250;

    internal static readonly PriorityRule<SamuraiContext>[] IaijutsuAndKaeshiRules =
    [
        new("sam.gcd.kaeshi", Kaeshi),
        new("sam.gcd.ogi-namikiri", OgiNamikiriBurst),
        new("sam.gcd.midare-setsugekka", MidareSetsugekkaFinisher),
        new("sam.gcd.tenka-goken", TenkaGokenFinisher),
        new("sam.gcd.higanbana", HiganbanaDot),
    ];

    internal static readonly PriorityRule<SamuraiContext>[] MeikyoRules =
    [
        new("sam.gcd.meikyo", MeikyoCombo),
    ];

    internal static readonly PriorityRule<SamuraiContext>[] SenComboAndRangedRules =
    [
        new("sam.gcd.combo", NormalCombo),
        new("sam.gcd.enpi", EnpiFallback),
    ];

    internal static readonly PriorityPhase<SamuraiContext>[] Phases =
    [
        PriorityPhase<SamuraiContext>.Rule("sam.gcd.channel-guard", ChannelGuardRule, CanEvaluateChannelGuard),
        PriorityPhase<SamuraiContext>.Rule("sam.gcd.countdown-pull", CountdownPullRule, CanEvaluateCountdownPull),
        PriorityPhase<SamuraiContext>.Rule(
            "sam.gcd.residual-override",
            SamuraiResidualOverride.EvaluateGcd,
            guard: static (in SamuraiContext ctx) => SamuraiResidualOverride.IsActive && IsResidualGcdEnabled(in ctx)),
        PriorityPhase<SamuraiContext>.Table(CanEvaluateCombatGcd, IaijutsuAndKaeshiRules),
        PriorityPhase<SamuraiContext>.Table(CanEvaluateMeikyo, MeikyoRules),
        PriorityPhase<SamuraiContext>.Table(CanEvaluateSenCombo, SenComboAndRangedRules),
    ];

    private static bool IsResidualGcdEnabled(in SamuraiContext ctx) =>
        !ctx.Forecast
        && CanEvaluateCombatGcd(in ctx)
        && ctx.Level >= MaxLevel
        && !ctx.UseAoeRotation
        && !ctx.UseAoeIaijutsu
        && !ctx.Frame.BurstDisabled
        && ctx.Target is { } resTarget
        && (resTarget.IsDummy == true || !ctx.TrashPack.IsDungeonTrash);

    /// <summary>按分层优先级阶段求值武士 GCD 决策，并输出命中的稳定规则标识。</summary>
    public static ResolverResult Evaluate(in SamuraiContext ctx, out string? matchedRuleId)
    {
        // B15b 回返预留实验：按连续预留片段记录触发次数（实验关闭/预测模态不计）。
        ctx.Policy.Experiments.NoteKaeshiReserveEdge(in ctx);
        var result = PriorityChain.EvaluatePhases<SamuraiContext>(Phases, in ctx, out matchedRuleId);
        if (ctx.EvalMode == GcdEvalMode.Execute
            && ctx.BypassedOutOfCombatForPull
            && result.Outcome == ResolverOutcome.Execute
            && !result.Intent.PrePull)
        {
            return ResolverResult.Execute(result.Intent with { PrePull = true });
        }

        return result;
    }

    private static bool CanEvaluateChannelGuard(in SamuraiContext ctx) =>
        ctx.EvalMode == GcdEvalMode.Execute;

    private static bool CanEvaluateCountdownPull(in SamuraiContext ctx) =>
        ctx.EvalMode == GcdEvalMode.Execute && ctx.Frame.ExecutionWindow.PrePullOpenMs is > 0;

    private static bool CanEvaluateCombatGcd(in SamuraiContext ctx) =>
        ctx.HasCombatTargetOrAoe && !ctx.IsPrePullBlocked && !ctx.IsPostCastPending;

    private static bool CanEvaluateMeikyo(in SamuraiContext ctx) =>
        CanEvaluateCombatGcd(in ctx) && ctx.HasMeikyo;

    private static bool CanEvaluateSenCombo(in SamuraiContext ctx) =>
        CanEvaluateCombatGcd(in ctx) && !ctx.HasMeikyo && !ctx.IsMeikyoPending;

    // 0a. 默想通道引导锁：引导中或刚起手尚未落地期间挂起当前 lane，防止打断默想。
    // 自动实验默想已请求退出时释放（手动默想始终保留原有 ChannelGuard 保护）。
    private static ResolverResult ChannelGuardRule(in SamuraiContext ctx) =>
        ctx.Policy.Experiments.ShouldHoldMeditateChannel(ctx.Frame) ? ResolverResult.StopLane : ResolverResult.NoDecision;

    // 0b. 倒计时开怪：近战位内绝不打燕飞（<=300ms 有明镜打月光/花车、无明镜打刃风/晓风）；明镜在身/在途或移动接近期间同样禁打燕飞。
    private static ResolverResult CountdownPullRule(in SamuraiContext ctx)
    {
        var countdown = ctx.Frame.ExecutionWindow.PrePullOpenMs;
        if (countdown is not > 0 || ctx.Target is not { } preTarget
            || !TargetQuery.IsBossOrHighEndTarget(ctx.Frame, in preTarget))
        {
            return ResolverResult.NoDecision;
        }

        if (ctx.WithinMelee)
        {
            if (countdown > MeleePullLeadMs || ctx.IsMeikyoPending)
                return ResolverResult.NoDecision;

            if (ctx.HasMeikyo)
            {
                if (ctx.Level >= GekkoLevel && ReadyOnTarget(ctx.Frame, Gekko, preTarget, withinRange: true))
                    return IntentBuild.Gcd(Gekko.Key, ctx.Hostile, prePull: true);
                if (ctx.Level >= KashaLevel && ReadyOnTarget(ctx.Frame, Kasha, preTarget, withinRange: true))
                    return IntentBuild.Gcd(Kasha.Key, ctx.Hostile, prePull: true);
            }

            if (ReadyOnTarget(ctx.Frame, Hakaze, preTarget, withinRange: true))
                return IntentBuild.Gcd(Hakaze.Key, ctx.Hostile, prePull: true);

            return ResolverResult.NoDecision;
        }

        if (ctx.HasMeikyo || ctx.IsMeikyoPending || ctx.Frame.Player.IsMoving == true || countdown > EnpiPullLeadMs)
            return ResolverResult.NoDecision;

        if (ReadyOnTarget(ctx.Frame, preTarget, ctx.Distance is <= EnpiRange, Enpi))
            return IntentBuild.Gcd(Enpi.Key, ctx.Hostile, prePull: true);

        return ResolverResult.NoDecision;
    }

    // 1. 立即兑现已触发的燕回返（含回返斩浪、天道回返与常规回返）。
    private static ResolverResult Kaeshi(in SamuraiContext ctx)
    {
        // B15b 实验：仅在可证明保留到移动期合法时抑制回返；否则按原顺序立即使用。
        if (ctx.Policy.Experiments.ShouldReserveKaeshi(in ctx))
            return ResolverResult.NoDecision;

        var kaeshiNamikiriReady = ctx.Kaeshi == SamuraiKaeshi.Namikiri;
        var kaeshiSetsugekkaReady = ctx.HasKaeshiSetsugekkaReady;
        var kaeshiGokenReady = ctx.HasKaeshiGokenReady;

        if (kaeshiNamikiriReady && ReadyOnTarget(ctx.Frame, KaeshiNamikiri, ctx.Target, ctx.Distance is <= ConeRadius, ctx.Forecast))
            return IntentBuild.Gcd(KaeshiNamikiri.Key, ctx.Hostile);

        if (kaeshiGokenReady && !ctx.Frame.AoeDisabled && ctx.GokenHits >= 3)
        {
            if (Ready(ctx.Frame, TendoKaeshiGoken, ctx.Forecast))
                return SelfGcd(TendoKaeshiGoken);
            if (Ready(ctx.Frame, KaeshiGoken, ctx.Forecast))
                return SelfGcd(KaeshiGoken);
        }

        if (kaeshiSetsugekkaReady && ReadyOnTarget(ctx.Frame, TendoKaeshiSetsugekka, ctx.Target, ctx.Distance is <= IaijutsuRange, ctx.Forecast))
            return IntentBuild.Gcd(TendoKaeshiSetsugekka.Key, ctx.Hostile);
        if (kaeshiSetsugekkaReady && ReadyOnTarget(ctx.Frame, KaeshiSetsugekka, ctx.Target, ctx.Distance is <= IaijutsuRange, ctx.Forecast))
            return IntentBuild.Gcd(KaeshiSetsugekka.Key, ctx.Hostile);

        if (kaeshiGokenReady && !ctx.Frame.AoeDisabled && ctx.GokenHits > 0)
        {
            if (Ready(ctx.Frame, TendoKaeshiGoken, ctx.Forecast))
                return SelfGcd(TendoKaeshiGoken);
            if (Ready(ctx.Frame, KaeshiGoken, ctx.Forecast))
                return SelfGcd(KaeshiGoken);
        }

        return ResolverResult.NoDecision;
    }

    // 2. 奥义斩浪：优先落在风月+风花与团辅窗内，临期/停手/终战前抢救，8y 内脱战远离亦可替代低威燕飞（移动或剩余可读条窗不足时暂缓）。
    private static ResolverResult OgiNamikiriBurst(in SamuraiContext ctx)
    {
        if (ctx.Policy.Experiments.ShouldReserveKaeshi(in ctx))
            return ResolverResult.NoDecision;

        if (ctx.CannotCastOgi)
            return ResolverResult.NoDecision;

        var ogiRemaining = Remaining(ctx.Frame, OgiNamikiriReadyStatus);
        var ogiReady = ogiRemaining > 0
            && ReadyOnTarget(ctx.Frame, OgiNamikiri, ctx.Target, ctx.Distance is <= ConeRadius, ctx.Forecast);
        if (!ogiReady)
            return ResolverResult.NoDecision;

        var mini = ctx.BuildMiniState();
        var burst = ctx.BurstClock;
        var preferTendoOverOgi = ctx.HasTendo
            && ctx.SenCount == 3
            && ogiRemaining > 3L * ctx.GcdMs
            && (SamuraiMicroRollout.ShouldPreferTendoOverOgiAtFightEnd(in mini)
                || (burst.RemainingMs > 1_100 && burst.RemainingMs <= 3L * ctx.GcdMs)
                || (burst.RemainingMs > ProcMarginMs && mini.MeikyoCharges >= 1));
        if (preferTendoOverOgi
            && ReadyOnTarget(ctx.Frame, TendoSetsugekka, ctx.Target, ctx.Distance is <= IaijutsuRange, ctx.Forecast))
        {
            return ResolverResult.NoDecision;
        }

        var holdOgiForBurst = burst.RemainingMs <= ProcMarginMs
            && !ctx.TrashPack.IsDungeonTrash
            && (ctx.ExpectedSoon
                || (burst.ExpectedWithin(14_000) && burst.CanCarry(ogiRemaining, 2L * ctx.GcdMs)));
        if (ogiRemaining <= ctx.GcdMs + 1_500 || ctx.DumpBeforeFightEnd || ctx.DowntimeSoon
            || SamuraiMicroRollout.ShouldUseOgiDuringDisengage(in mini)
            || (ctx.HasFugetsu && ctx.HasFuka && (!holdOgiForBurst || ogiRemaining <= 10_000)))
        {
            return IntentBuild.Gcd(OgiNamikiri.Key, ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    // 3. 3 闪雪月花（优先天道雪月花，移动或可读条窗不足时暂缓；断风月后优先补齐风月再打满额爆发；距团辅开窗仅差 1 GCD 且可打 0 闪连击垫步时让位）。
    private static ResolverResult MidareSetsugekkaFinisher(in SamuraiContext ctx)
    {
        if (ctx.Policy.Experiments.ShouldReserveKaeshi(in ctx))
            return ResolverResult.NoDecision;

        if (ctx.CannotCastIaijutsu || ctx.SenCount != 3)
            return ResolverResult.NoDecision;

        var lastCombo = ctx.Frame.Player.Combo is { RemainingMs: > 0 } active ? active.LastActionId : 0;

        // 转场/复活后保留 3 闪但丢失风月（+13% 增伤）：有明镜直接月光补风月，无明镜且不在士风 2 段时先用刃风→阵风补风月，避免裸打天道+回返。
        if (!ctx.HasFugetsu
            && !ctx.DumpBeforeFightEnd
            && !ctx.DowntimeSoon
            && ctx.MeleeReach
            && (ctx.HasMeikyo
                || (ctx.Level >= JinpuLevel
                    && (lastCombo == 0 || lastCombo == Hakaze.CanonicalId || lastCombo == GyofuId || lastCombo == Jinpu.CanonicalId))))
        {
            return ResolverResult.NoDecision;
        }

        var burst = ctx.BurstClock;
        if (!ctx.HasMeikyo && !ctx.UseAoeRotation && !ctx.DumpBeforeFightEnd && !ctx.DowntimeSoon
            && burst.RemainingMs == 0
            && burst.ExpectedInMs is > 1_300 and var expectedIn
            && expectedIn <= ctx.GcdMs + 1_300
            && ctx.MeleeReach)
        {
            if (lastCombo == 0 || lastCombo == Hakaze.CanonicalId || lastCombo == GyofuId)
                return ResolverResult.NoDecision;
        }

        if (ctx.HasTendo && ReadyOnTarget(ctx.Frame, TendoSetsugekka, ctx.Target, ctx.Distance is <= IaijutsuRange, ctx.Forecast))
            return IntentBuild.Gcd(TendoSetsugekka.Key, ctx.Hostile);
        if (ReadyOnTarget(ctx.Frame, MidareSetsugekka, ctx.Target, ctx.Distance is <= IaijutsuRange, ctx.Forecast))
            return IntentBuild.Gcd(MidareSetsugekka.Key, ctx.Hostile);

        return ResolverResult.NoDecision;
    }

    // 4. 2 闪天下五剑（3+ 目标、40-49 级无雪风两闪上限，或终战来不及凑 3 闪时以五剑收尾；移动或可读条窗不足时暂缓）。
    private static ResolverResult TenkaGokenFinisher(in SamuraiContext ctx)
    {
        if (ctx.Policy.Experiments.ShouldReserveKaeshi(in ctx))
            return ResolverResult.NoDecision;

        if (ctx.CannotCastIaijutsu || ctx.SenCount != 2)
            return ResolverResult.NoDecision;

        if (!ctx.UseAoeIaijutsu)
        {
            var mini = ctx.BuildMiniState();
            if (!SamuraiMicroRollout.ShouldUseEndgameTenkaGoken(in mini, ctx.Level, ctx.Frame.AoeDisabled, ctx.GokenHits))
                return ResolverResult.NoDecision;
        }

        if (ctx.HasTendo && Ready(ctx.Frame, TendoGoken, ctx.Forecast))
            return SelfGcd(TendoGoken);
        if (Ready(ctx.Frame, TenkaGoken, ctx.Forecast))
            return SelfGcd(TenkaGoken);

        return ResolverResult.NoDecision;
    }

    // 5. 1 闪彼岸花 DoT：确保风月快照、尊重时间轴黑名单/离场/停手；目标尚无彼岸花、或明镜期间 DoT 将在下发 GCD 前断档/末层明镜续花时立即落花（居合不耗明镜层数）；
    //    非 Boss/训练假人的普通小怪跳过，仅厚血小怪放行（见 SamuraiContext.SkipTrashHiganbana）。
    private static ResolverResult HiganbanaDot(in SamuraiContext ctx)
    {
        var dotRemainingMs = ctx.Target is { } target
            ? (FrameQuery.OwnedStatusRemaining(ctx.Frame, target.ObjectId, HiganbanaStatus) ?? 0)
            : 0;
        var hasHiganbanaDot = dotRemainingMs > 0;
        var meikyoStacks = ctx.HasMeikyo
            ? Math.Max(1, StatusQuery.OwnedStacks(ctx.Frame, ctx.Frame.Player.ObjectId, MeikyoShisuiStatus))
            : 0;
        var burstClock = ctx.BurstClock;
        var activeBurstRem = burstClock.IsTimelineAllowed
            ? Math.Max(burstClock.ActiveRaidBuffRemainingMs, burstClock.TimelineWindowRemainingMs)
            : burstClock.ActiveRaidBuffRemainingMs;
        var urgentMeikyoRefresh = ctx.HasMeikyo
            && (dotRemainingMs <= ctx.GcdMs
                || (meikyoStacks == 1 && dotRemainingMs <= HiganbanaRefreshMs))
            && (activeBurstRem == 0 || activeBurstRem > 4L * ctx.GcdMs);
        if (!ctx.CannotCastIaijutsu
            && ctx.SenCount == 1
            && (!hasHiganbanaDot || (!ctx.HasMeikyo && !ctx.IsMeikyoPending) || urgentMeikyoRefresh)
            && ctx.HasFugetsu
            && ctx.HasFuka
            && ctx.NeedsHiganbana
            && ReadyOnTarget(ctx.Frame, Higanbana, ctx.Target, ctx.Distance is <= IaijutsuRange, ctx.Forecast))
        {
            return IntentBuild.Gcd(Higanbana.Key, ctx.Hostile);
        }

        // 双 Boss / 高难多目标（<= 2 目标范围内不切五剑）：主目标已挂彼岸花且非明镜止水连击时，给 6 码内副首领补 1200 威力彼岸花。
        if (!ctx.CannotCastIaijutsu
            && ctx.SenCount == 1
            && !ctx.HasMeikyo
            && !ctx.IsMeikyoPending
            && ctx.HasFugetsu
            && ctx.HasFuka
            && ctx.Level >= HiganbanaLevel
            && !ctx.PackDying
            && ctx.GokenHits < 3
            && TryFindOffTargetForHiganbana(in ctx, out var offTarget))
        {
            return IntentBuild.Gcd(Higanbana.Key, ActionTarget.ForObjectId(offTarget.ObjectId));
        }

        return ResolverResult.NoDecision;
    }

    private static bool TryFindOffTargetForHiganbana(in SamuraiContext ctx, out EntitySnapshot offTarget)
    {
        var primaryId = ctx.Target?.ObjectId ?? 0UL;
        var raidRem = ctx.BurstClock.RemainingMs;
        foreach (ref readonly var entity in ctx.Frame.Entities.Span)
        {
            if (entity.ObjectId == primaryId
                || entity.IsHostile != true
                || entity.IsInvincible
                || entity.IsDead == true
                || entity.IsTargetable == false
                || !TargetQuery.IsBossOrHighEndTarget(ctx.Frame, in entity))
            {
                continue;
            }

            var dist = FrameQuery.HitboxDistanceYalms(ctx.Frame.Player, entity);
            if (dist is not <= IaijutsuRange)
                continue;

            if (NeedsHiganbana(
                    ctx.Frame,
                    entity,
                    ctx.Level,
                    ctx.Timeline,
                    ctx.TimelineNowMs,
                    ctx.FightRemainingMs,
                    ctx.GlobalDowntimeInMs,
                    ctx.GcdMs,
                    raidRem,
                    useAoeIaijutsu: false)
                && ReadyOnTarget(ctx.Frame, Higanbana, entity, withinRange: true, ctx.Forecast))
            {
                offTarget = entity;
                return true;
            }
        }

        offTarget = default;
        return false;
    }

    // 6. 明镜止水期间直接按缺闪优先级打出高威结尾战技，同时补齐风月/风花；3 闪移动暂缓居合且明镜/双增益健康时不盲烧明镜覆盖三闪；
    //    近战不可达时降级 2+ 目标群体收尾或非接近远程燕飞（燕飞不消耗明镜层数）。
    private static ResolverResult MeikyoCombo(in SamuraiContext ctx)
    {
        if (ctx.SenCount == 3
            && ctx.CannotCastIaijutsu
            && ctx.HasFugetsu
            && ctx.HasFuka
            && !ctx.DumpBeforeFightEnd
            && !ctx.DowntimeSoon
            && ctx.Distance is <= IaijutsuRange
            && Remaining(ctx.Frame, MeikyoShisuiStatus) > ctx.GcdMs + 1_000)
        {
            return ResolverResult.NoDecision;
        }

        var meikyoSkill = PickMeikyoWeaponskill(ctx.Frame, ctx.Level, ctx.Target, ctx.WithinMelee,
            ctx.Sen, ctx.UseAoeRotation, ctx.CircleHits, ctx.ApproachingMeleeSoon, ctx.DumpBeforeFightEnd, ctx.Forecast);
        if (meikyoSkill is { } selectedMeikyo)
            return WeaponSkill(selectedMeikyo, ctx.Hostile);

        if (!ctx.MeleeReach
            && ctx.AllowUnenhancedEnpi
            && ReadyOnTarget(ctx.Frame, Enpi, ctx.Target, ctx.Distance is <= EnpiRange, ctx.Forecast))
        {
            return IntentBuild.Gcd(Enpi.Key, ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    // 7. 常规连击：维持风月/风花与三闪循环；离开近战、非明镜且非即将回圈时优先 270 威力强化燕飞。
    private static ResolverResult NormalCombo(in SamuraiContext ctx)
    {
        if (!ctx.MeleeReach
            && !ctx.HasMeikyo
            && !ctx.ApproachingMeleeSoon
            && HasStatus(ctx.Frame, EnhancedEnpiStatus)
            && (ctx.Frame.AoeDisabled || ctx.CircleHits < 3)
            && ReadyOnTarget(ctx.Frame, Enpi, ctx.Target, ctx.Distance is <= EnpiRange, ctx.Forecast))
        {
            return IntentBuild.Gcd(Enpi.Key, ctx.Hostile);
        }

        var meikyoReadyOrSoon = false;
        if (!ctx.Frame.BurstDisabled
            && !ctx.HasTendo
            && !ctx.PackDying
            && !ctx.DyingDungeonBoss
            && ctx.Level >= MeikyoShisuiLevel
            && FrameQuery.Action(ctx.Frame, MeikyoShisui.Key) is { IsUnlocked: true } meikyoState)
        {
            var charges = meikyoState.CurrentCharges ?? 0;
            var maxCharges = meikyoState.MaximumCharges ?? (byte)(ctx.Level >= EnhancedMeikyoShisuiLevel ? 2 : 1);
            meikyoReadyOrSoon = (charges >= 1 && (ctx.Level < EnhancedMeikyoShisuiLevel || maxCharges >= 2))
                || (charges == 0 && meikyoState.NextChargeRemainingMs is > 0 and var nextMs && nextMs <= 2L * ctx.GcdMs);
        }

        var comboSkill = PickNormalCombo(ctx.Frame, ctx.Target, ctx.Level, ctx.Distance, ctx.WithinMelee,
            ctx.Sen, ctx.SenCount, ctx.NeedsHiganbanaPrep, ctx.UseAoeRotation, ctx.CircleHits, ctx.ApproachingMeleeSoon,
            ctx.CannotCastIaijutsu, ctx.DumpBeforeFightEnd, ctx.DowntimeSoon, ctx.GcdMs, meikyoReadyOrSoon, ctx.Forecast);
        return comboSkill is { } selectedCombo
            ? WeaponSkill(selectedCombo, ctx.Hostile)
            : ResolverResult.NoDecision;
    }

    // 8. 离开近战范围或原生不可达时使用燕飞过渡。
    private static ResolverResult EnpiFallback(in SamuraiContext ctx)
    {
        if (!ctx.MeleeReach
            && ((HasStatus(ctx.Frame, EnhancedEnpiStatus) && !ctx.HasMeikyo && !ctx.ApproachingMeleeSoon)
                || ctx.AllowUnenhancedEnpi)
            && ReadyOnTarget(ctx.Frame, Enpi, ctx.Target, ctx.Distance is <= EnpiRange, ctx.Forecast))
            return IntentBuild.Gcd(Enpi.Key, ctx.Hostile);

        return ResolverResult.NoDecision;
    }

    private static ActionCatalogEntry? PickMeikyoWeaponskill(
        ICombatFrame frame,
        byte level,
        EntitySnapshot? target,
        bool withinMelee,
        SamuraiSen sen,
        bool useAoe,
        int circleHits,
        bool approachingMeleeSoon,
        bool dumpBeforeFightEnd,
        bool forecast)
    {
        if (useAoe && level >= MangetsuLevel)
            return PickAoeFinisher(frame, level, sen, forecast);

        var fugetsuLeft = Remaining(frame, FugetsuStatus);
        var fukaLeft = Remaining(frame, FukaStatus);

        // 转场/复活后即使已持有月/花闪，若丢失风月或风花仍优先以月光/花车补齐双 buff，避免无风月裸打天道雪月花与残心。
        if (!dumpBeforeFightEnd)
        {
            if (level >= GekkoLevel
                && !HasStatus(frame, FugetsuStatus)
                && ReadyOnTarget(frame, Gekko, target, withinMelee, forecast))
            {
                return Gekko;
            }

            if (level >= KashaLevel
                && !HasStatus(frame, FukaStatus)
                && BitOperations.PopCount((uint)sen) < 3
                && ReadyOnTarget(frame, Kasha, target, withinMelee, forecast))
            {
                return Kasha;
            }
        }

        // 双 buff 均充足且同时缺少月闪与花闪时，结合机制安全推荐与当前站位重排月光↔花车（零威力损失、免真北）。
        if (target is { } meikyoEnemy
            && level >= KashaLevel
            && (sen & SamuraiSen.Getsu) == 0
            && (sen & SamuraiSen.Ka) == 0
            && fugetsuLeft > 12_000
            && fukaLeft > 12_000)
        {
            var defaultSide = fugetsuLeft <= fukaLeft ? JobActionPositional.Rear : JobActionPositional.Flank;
            if (MeleePositionalQuery.TryGetRecommendedSide(
                frame,
                in meikyoEnemy,
                defaultSide,
                JobActionPositional.OppositePositionalSide(defaultSide),
                out var chosenSide))
            {
                if (chosenSide == JobActionPositional.Flank && ReadyOnTarget(frame, Kasha, target, withinMelee, forecast))
                    return Kasha;
                if (chosenSide == JobActionPositional.Rear && ReadyOnTarget(frame, Gekko, target, withinMelee, forecast))
                    return Gekko;
            }
        }

        if (level >= GekkoLevel && (sen & SamuraiSen.Getsu) == 0
            && (!HasStatus(frame, FugetsuStatus) || fugetsuLeft <= fukaLeft || level < KashaLevel)
            && ReadyOnTarget(frame, Gekko, target, withinMelee, forecast))
        {
            return Gekko;
        }

        if (level >= KashaLevel && (sen & SamuraiSen.Ka) == 0
            && ReadyOnTarget(frame, Kasha, target, withinMelee, forecast))
        {
            return Kasha;
        }

        if (level >= GekkoLevel && (sen & SamuraiSen.Getsu) == 0
            && ReadyOnTarget(frame, Gekko, target, withinMelee, forecast))
        {
            return Gekko;
        }

        if (level >= YukikazeLevel && (sen & SamuraiSen.Setsu) == 0
            && ReadyOnTarget(frame, Yukikaze, target, withinMelee, forecast))
        {
            return Yukikaze;
        }

        if (level >= GekkoLevel && ReadyOnTarget(frame, Gekko, target, withinMelee, forecast))
            return Gekko;
        if (level >= KashaLevel && ReadyOnTarget(frame, Kasha, target, withinMelee, forecast))
            return Kasha;
        if (level >= YukikazeLevel && ReadyOnTarget(frame, Yukikaze, target, withinMelee, forecast))
            return Yukikaze;

        if (!frame.AoeDisabled && circleHits >= 2 && !approachingMeleeSoon && level >= MangetsuLevel)
            return PickAoeFinisher(frame, level, sen, forecast);

        return null;
    }

    private static ActionCatalogEntry? PickAoeFinisher(ICombatFrame frame, byte level, SamuraiSen sen, bool forecast)
    {
        if (level < MangetsuLevel)
            return null;

        var fugetsuMs = Remaining(frame, FugetsuStatus);
        var fukaMs = Remaining(frame, FukaStatus);
        if ((!HasStatus(frame, FugetsuStatus)
                || fugetsuMs <= 10_000 && fugetsuMs <= fukaMs
                || (sen & SamuraiSen.Getsu) == 0 && (fugetsuMs <= fukaMs || level < OkaLevel))
            && Ready(frame, Mangetsu, forecast))
        {
            return Mangetsu;
        }

        if (level >= OkaLevel
            && (!HasStatus(frame, FukaStatus) || (sen & SamuraiSen.Ka) == 0 || fukaMs < fugetsuMs)
            && Ready(frame, Oka, forecast))
        {
            return Oka;
        }

        return Ready(frame, Mangetsu, forecast) ? Mangetsu : null;
    }

    private static ActionCatalogEntry? PickNormalCombo(
        ICombatFrame frame,
        EntitySnapshot? target,
        byte level,
        float? distance,
        bool withinMelee,
        SamuraiSen sen,
        int senCount,
        bool needsHiganbana,
        bool useAoe,
        int circleHits,
        bool approachingMeleeSoon,
        bool cannotCastIaijutsu,
        bool dumpBeforeFightEnd,
        bool downtimeSoon,
        long gcdMs,
        bool meikyoReadyOrSoon,
        bool forecast)
    {
        var hasCombo = frame.Player.Combo is { RemainingMs: > 0 };
        var comboRemainingMs = hasCombo ? frame.Player.Combo!.Value.RemainingMs : 0L;
        var lastCombo = hasCombo ? frame.Player.Combo!.Value.LastActionId : 0u;
        var holdThreeSenOvercap = senCount == 3
            && cannotCastIaijutsu
            && !dumpBeforeFightEnd
            && !downtimeSoon
            && distance is <= IaijutsuRange
            && (level < JinpuLevel || Remaining(frame, FugetsuStatus) > gcdMs + 1_500)
            && (level < ShifuLevel || Remaining(frame, FukaStatus) > gcdMs + 1_500);

        // AoE 续段（风雅 / 风光 -> 满月 / 樱花）：单首领或超距单目标时不续群攻，避免把小怪残留连段打在单首领上。
        var allowAoeComboContinue = circleHits >= 2
            || (circleHits > 0 && withinMelee && target is { } enemy && !TargetQuery.IsBossOrHighEndTarget(frame, in enemy));
        if ((lastCombo == Fuga.CanonicalId || lastCombo == Fuko.CanonicalId)
            && !frame.AoeDisabled
            && allowAoeComboContinue
            && PickAoeFinisher(frame, level, sen, forecast) is { } aoeFinisher)
        {
            return aoeFinisher;
        }

        // 单体 3 段收尾（阵风 -> 月光，士风 -> 花车）：3 闪移动暂缓居合且连段/双增益未临期时暂不覆盖三闪。
        if (lastCombo == Jinpu.CanonicalId && level >= GekkoLevel && ReadyOnTarget(frame, Gekko, target, withinMelee, forecast))
            return holdThreeSenOvercap && comboRemainingMs > gcdMs + 1_500 ? null : Gekko;
        if (lastCombo == Shifu.CanonicalId && level >= KashaLevel && ReadyOnTarget(frame, Kasha, target, withinMelee, forecast))
            return holdThreeSenOvercap && comboRemainingMs > gcdMs + 1_500 ? null : Kasha;

        // 单体 2 段分歧（刃风/晓风 -> 阵风 / 士风 / 雪风）
        if (lastCombo == Hakaze.CanonicalId || lastCombo == GyofuId)
        {
            var fugetsuMs = Remaining(frame, FugetsuStatus);
            var fukaMs = Remaining(frame, FukaStatus);

            if (level >= JinpuLevel && !HasStatus(frame, FugetsuStatus) && ReadyOnTarget(frame, Jinpu, target, withinMelee, forecast))
                return Jinpu;
            if (level >= ShifuLevel && !HasStatus(frame, FukaStatus) && ReadyOnTarget(frame, Shifu, target, withinMelee, forecast))
                return Shifu;

            // 3 闪移动垫步：仅选不产闪的阵风/士风续增益，不打雪风覆盖三闪。
            if (holdThreeSenOvercap)
            {
                if (level >= ShifuLevel && fukaMs < fugetsuMs && ReadyOnTarget(frame, Shifu, target, withinMelee, forecast))
                    return Shifu;
                if (level >= JinpuLevel && ReadyOnTarget(frame, Jinpu, target, withinMelee, forecast))
                    return Jinpu;
                if (level >= ShifuLevel && ReadyOnTarget(frame, Shifu, target, withinMelee, forecast))
                    return Shifu;
                return null;
            }

            // 双 buff 充足且需快速打 1 闪彼岸花、或明镜即将可用/冷却将好且缺雪闪时优先雪风（2 GCD 拿雪闪，避免明镜浪费层数打雪风）。
            if ((sen & SamuraiSen.Setsu) == 0
                && fugetsuMs > 12_000 && fukaMs > 12_000
                && ((senCount == 0 && needsHiganbana) || meikyoReadyOrSoon)
                && level >= YukikazeLevel && ReadyOnTarget(frame, Yukikaze, target, withinMelee, forecast))
            {
                return Yukikaze;
            }

            // 双 buff 均健康且月/花双闪皆缺时，结合机制 8 步前瞻视界推荐与当前站位选择阵风(背)或士风(侧)分支。
            if (target is { } branchEnemy
                && level >= ShifuLevel
                && (sen & SamuraiSen.Getsu) == 0
                && (sen & SamuraiSen.Ka) == 0
                && fugetsuMs > 12_000
                && fukaMs > 12_000)
            {
                var defaultSide = fugetsuMs <= fukaMs + 4_000 ? JobActionPositional.Rear : JobActionPositional.Flank;
                if (MeleePositionalQuery.TryGetHorizonRecommendedSide(
                    frame,
                    in branchEnemy,
                    defaultSide,
                    JobActionPositional.OppositePositionalSide(defaultSide),
                    out var chosenSide))
                {
                    if (chosenSide == JobActionPositional.Flank && ReadyOnTarget(frame, Shifu, target, withinMelee, forecast))
                        return Shifu;
                    if (chosenSide == JobActionPositional.Rear && ReadyOnTarget(frame, Jinpu, target, withinMelee, forecast))
                        return Jinpu;
                }
            }

            if (level >= JinpuLevel && (sen & SamuraiSen.Getsu) == 0
                && (fugetsuMs <= fukaMs + 4_000 || (sen & SamuraiSen.Ka) != 0 || level < ShifuLevel)
                && ReadyOnTarget(frame, Jinpu, target, withinMelee, forecast))
            {
                return Jinpu;
            }

            if (level >= ShifuLevel && (sen & SamuraiSen.Ka) == 0 && ReadyOnTarget(frame, Shifu, target, withinMelee, forecast))
                return Shifu;

            if (level >= JinpuLevel && (sen & SamuraiSen.Getsu) == 0 && ReadyOnTarget(frame, Jinpu, target, withinMelee, forecast))
                return Jinpu;

            if (level >= YukikazeLevel && (sen & SamuraiSen.Setsu) == 0 && ReadyOnTarget(frame, Yukikaze, target, withinMelee, forecast))
                return Yukikaze;

            if (level >= ShifuLevel && fukaMs < fugetsuMs && ReadyOnTarget(frame, Shifu, target, withinMelee, forecast))
                return Shifu;

            if (level >= JinpuLevel && ReadyOnTarget(frame, Jinpu, target, withinMelee, forecast))
                return Jinpu;
        }

        // 起手（3+ 目标用风光/风雅，否则刃风/晓风）
        if (useAoe && level >= FugaLevel)
        {
            if (level >= FukoLevel && Ready(frame, Fuko, forecast))
                return Fuko;
            if (level < FukoLevel && ReadyOnTarget(frame, Fuga, target, distance is <= ConeRadius, forecast))
                return Fuga;
        }

        if (ReadyOnTarget(frame, Hakaze, target, withinMelee, forecast))
            return Hakaze;

        return !frame.AoeDisabled && circleHits >= 2 && !approachingMeleeSoon && level >= FukoLevel && Ready(frame, Fuko, forecast)
            ? Fuko
            : null;
    }
}
