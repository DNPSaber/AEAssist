using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using static AEAssist.ACR.ViperAI.ViperPolicy;
using static AEAssist4.Jobs.Viper.ViperActions;
using static AEAssist4.Jobs.Viper.ViperJobFacts;

namespace AEAssist.ACR.ViperAI;

/// <summary>蝰蛇剑士 GCD 分层优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class ViperGcdRules
{
    private const long BuffRefreshHorizonMs = 15_000;
    private const long PreBurstBuffRefreshHorizonMs = 24_000;
    private const long ReawakenBuffMinMs = 12_000;
    private const long ReawakenBurstBuffMinMs = 11_500;

    internal static readonly PriorityRule<ViperContext>[] ReawakenRules =
    [
        new("vpr.gcd.reawaken", ReawakenWindow),
    ];

    internal static readonly PriorityRule<ViperContext>[] VicewinderAndTwinfangRules =
    [
        new("vpr.gcd.vice-priority", VicePriorityBeforeUncoiled),
        new("vpr.gcd.uncoiled-fury", UncoiledFuryPriority),
        new("vpr.gcd.vice-combo", ViceCombo),
        new("vpr.gcd.uncoiled-fury-dump", UncoiledFuryDump),
    ];

    internal static readonly PriorityRule<ViperContext>[] DualWieldComboAndRangedRules =
    [
        new("vpr.gcd.base-combo", BaseCombo),
        new("vpr.gcd.writhing-snap", WrithingSnapFallback),
    ];

    internal static readonly PriorityPhase<ViperContext>[] Phases =
    [
        PriorityPhase<ViperContext>.Rule("vpr.gcd.countdown-pull", CountdownPullRule, CanEvaluateCountdownPull),
        PriorityPhase<ViperContext>.Rule("vpr.gcd.reawakened", Reawakened, CanEvaluateReawakened),
        PriorityPhase<ViperContext>.Rule("vpr.gcd.dread-combo", DreadCombo, CanEvaluateDreadCombo),
        PriorityPhase<ViperContext>.Rule("vpr.gcd.ranged-fallback", RangedFallback, CanEvaluateRangedFallback),
        PriorityPhase<ViperContext>.Rule(
            "vpr.gcd.residual-override",
            ViperResidualOverride.EvaluateGcd,
            static (in ViperContext ctx) => ViperResidualOverride.IsActive && IsResidualGcdEnabled(in ctx)),
        PriorityPhase<ViperContext>.Table(CanEvaluateReawakenWindow, ReawakenRules),
        PriorityPhase<ViperContext>.Table(CanEvaluateMeleeOrAoe, VicewinderAndTwinfangRules),
        PriorityPhase<ViperContext>.Table(CanEvaluateMeleeOrAoe, DualWieldComboAndRangedRules),
    ];

    private static bool IsResidualGcdEnabled(in ViperContext ctx) =>
        !ctx.Forecast
        && CanEvaluateMeleeOrAoe(in ctx)
        && ctx.Level >= MaxLevel
        && ctx.AoeHits < AoeThreshold
        && !ctx.Frame.BurstDisabled
        && !ctx.PackDying
        && !ctx.DumpBeforeFightEnd;

    /// <summary>按分层优先级阶段求值蝰蛇剑士 GCD 决策，并输出命中的稳定规则标识。</summary>
    public static ResolverResult Evaluate(in ViperContext ctx, out string? matchedRuleId)
    {
        var result = PriorityChain.EvaluatePhases<ViperContext>(Phases, in ctx, out matchedRuleId);
        if (ctx.EvalMode == GcdEvalMode.Execute
            && ctx.BypassedOutOfCombatForPull
            && result.Outcome == ResolverOutcome.Execute
            && !result.Intent.PrePull)
        {
            return ResolverResult.Execute(result.Intent with { PrePull = true });
        }

        return result;
    }

    private static bool CanEvaluateCountdownPull(in ViperContext ctx) =>
        ctx.EvalMode == GcdEvalMode.Execute && ctx.Frame.ExecutionWindow.PrePullOpenMs is > 0;

    private static bool CanEvaluateCombatGcd(in ViperContext ctx) =>
        ctx.HasGauge && ctx.HasCombatTargetOrAoe && !ctx.IsPrePullBlocked;

    private static bool CanEvaluateReawakened(in ViperContext ctx) =>
        CanEvaluateCombatGcd(in ctx) && ctx.InReawakenWindow;

    private static bool CanEvaluateDreadCombo(in ViperContext ctx) =>
        CanEvaluateCombatGcd(in ctx) && ctx.AllowStandardGcd && ctx.Gauge.DreadCombo != ViperDreadCombo.None;

    private static bool CanEvaluateRangedFallback(in ViperContext ctx) =>
        CanEvaluateCombatGcd(in ctx) && ctx.AllowStandardGcd && !ctx.AllowMeleeOrAoe && ctx.HasTarget;

    private static bool CanEvaluateMeleeOrAoe(in ViperContext ctx) =>
        CanEvaluateCombatGcd(in ctx) && ctx.AllowMeleeOrAoe;

    private static bool CanEvaluateReawakenWindow(in ViperContext ctx) =>
        CanEvaluateMeleeOrAoe(in ctx)
        && !ctx.Frame.BurstDisabled
        && !ctx.PackDying
        && !(ctx.IsDyingNonBossTarget && !ctx.DumpBeforeFightEnd)
        && ctx.MeleeReach
        && ctx.Level >= ReawakenLevel
        && (!ctx.DowntimeSoon || (ctx.ReadyToReawakenMs is > 0 and <= 12_000 && ctx.DowntimeInMs >= 1_900));

    // 0. 倒计时飞蛇之牙开怪（提前 500ms 且仅针对 Boss/训练假人）。
    private static ResolverResult CountdownPullRule(in ViperContext ctx)
    {
        var countdown = ctx.Frame.ExecutionWindow.PrePullOpenMs;
        if (countdown is not > 0 || countdown > CountdownLeadMs || ctx.Level < WrithingSnapLevel || !ctx.HasTarget)
            return ResolverResult.NoDecision;

        if (!ctx.WithinMelee
            && (ctx.Target.IsBoss == true || ctx.Target.IsDummy == true)
            && ReadyOnTarget(ctx.Frame, WrithingSnap, in ctx.Target, ctx.WithinRanged, ctx.Native))
        {
            return IntentBuild.Gcd(WrithingSnap.Key, ctx.Hostile, prePull: true);
        }

        return ResolverResult.NoDecision;
    }

    // 1. 祖灵降临期间：只推进灵牙一式~四式与祖灵大蛇牙，并让每发传承能力技先落地；
    //    不可达时只在分支内降级远程技能或等待，严禁穿透到强碎灵蝰/蛇灵咬破坏祖灵连段。
    private static ResolverResult Reawakened(in ViperContext ctx)
    {
        if (ctx.CanWeaveFollowup
            && ctx.ReawakenedMs > ctx.GcdMs + 250
            && HasPendingLegacyReady(ctx.Frame, ctx.Level, in ctx.Gauge, in ctx.Target, ctx.WithinFollowup, ctx.Native))
            return ResolverResult.NoDecision;

        var reawakenGcd = PickReawakenedGcd(ctx.Frame, ctx.Level, in ctx.Gauge, in ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast);
        if (reawakenGcd is { } gen)
            return WeaponSkill(gen, ctx.Hostile);

        return ctx.HasTarget
            ? PickRangedFallback(ctx.Frame, ctx.Level, in ctx.Target, ctx.WithinRanged, in ctx.Gauge, ctx.Native,
                allowUncoiled: !ctx.PackDying, allowWrithingSnap: ctx.AllowWrithingSnap, ctx.Forecast)
            : ResolverResult.NoDecision;
    }

    // 2. 双刃盘蛇/盘蝰连段中途：必须先打完剩余盘蛇/盘蝰，避免被普通连击或飞蛇打断逻辑。
    private static ResolverResult DreadCombo(in ViperContext ctx)
    {
        var followCoil = PickDreadFollowup(ctx.Frame, in ctx.Gauge, ctx.HuntersInstinctMs, ctx.SwiftscaledMs,
            in ctx.Target, ctx.WithinMelee, ctx.AoeHits, ctx.Native, ctx.Forecast);
        return followCoil is { } coil
            ? WeaponSkill(coil, ctx.Hostile)
            : ResolverResult.NoDecision;
    }

    // 3. 脱离近战或原生不可达时（非群体站桩且未处群体盘蝰中）降级为保留连段的远程战技。
    private static ResolverResult RangedFallback(in ViperContext ctx) =>
        PickRangedFallback(ctx.Frame, ctx.Level, in ctx.Target, ctx.WithinRanged, in ctx.Gauge, ctx.Native,
            allowUncoiled: !ctx.PackDying, allowWrithingSnap: ctx.AllowWrithingSnap, ctx.Forecast);

    // 4. 祖灵降临入窗：确保猛袭与疾速均已覆盖祖灵窗口，在预备临期、灵力将溢、团辅窗或奇数分钟稳态打出，
    //    并在强碎灵蛇即将在祖灵期间溢层时先放行双刃连段。
    private static ResolverResult ReawakenWindow(in ViperContext ctx)
    {
        if (!Ready(ctx.Frame, Reawaken, forecast: ctx.Forecast))
            return ResolverResult.NoDecision;

        var burst = ctx.BurstClock;
        var minReawakenBuffMs = (burst.RemainingMs > 0 ? ReawakenBurstBuffMinMs : ReawakenBuffMinMs) + ctx.GcdLeadMs;
        var buffsReadyForReawaken = (!ctx.NeedHuntersInstinct && ctx.HuntersInstinctMs >= minReawakenBuffMs || ctx.Level < HuntersStingLevel)
            && (!ctx.NeedSwiftscaled && ctx.SwiftscaledMs >= minReawakenBuffMs || ctx.Level < SwiftskinsStingLevel);
        var readyToReawakenExpiring = ctx.ReadyToReawakenMs is > 0 and <= 2 * NormalRecastMs
            && !ctx.NeedHuntersInstinct && !ctx.NeedSwiftscaled;
        var ireCd = FrameQuery.Action(ctx.Frame, SerpentsIre.Key)?.CooldownRemainingMs ?? long.MaxValue;
        var waitingForPartyOpenerOrPreBurstBuff = RaidBuffQuery.HasPartyBuffer(ctx.Frame)
            && ctx.ReadyToReawakenMs > 24_000
            && burst.IsWaitingForOpenerBurst(
                ctx.Timeline,
                ctx.NowMs,
                openerDelayMs: 5_000,
                hasOpenedOwnBurst: false);
        var potionPlannedForBurst = ctx.Frame.AutoPotionEnabled
            && (ctx.MedicatedMs > 0 || ireCd <= 25_000);
        var capDumpThreshold = (ctx.HasPartyOrTimelineBurst && (ireCd <= 12_000 || potionPlannedForBurst))
            ? SerpentOfferingCap
            : SerpentOfferingCap - 10;
        var reawakenUrgent = ctx.ReadyToReawakenMs is > 0 and <= 10_000
            || ctx.Gauge.SerpentOffering >= capDumpThreshold
            || (ctx.DowntimeSoon && ctx.ReadyToReawakenMs is > 0 and <= 12_000 && ctx.DowntimeInMs >= 1_900);
        var canDoubleReawaken = (ctx.ReadyToReawakenMs > 0 && ctx.Gauge.SerpentOffering >= ReawakenCost)
            || ctx.Gauge.SerpentOffering >= SerpentOfferingCap
            || (ctx.Gauge.SerpentOffering >= ReawakenCost && ireCd <= 4_000);
        var reawakenPreBurstLead = !waitingForPartyOpenerOrPreBurstBuff
            && canDoubleReawaken
            && burst.RemainingMs == 0
            && burst.ExpectedInMs is > 0 and <= 1_900;
        var reawakenBurstWindow = !waitingForPartyOpenerOrPreBurstBuff && (burst.RemainingMs > 0 || reawakenPreBurstLead);
        var reawakenFiller = !waitingForPartyOpenerOrPreBurstBuff
            && !ctx.TimelineBurstHold
            && burst.ExpectedInMs is null
            && (!ctx.HasPartyOrTimelineBurst
                || (ireCd > 60_000 && (ctx.ReadyToReawakenMs > 0 || ctx.Gauge.SerpentOffering >= 50))
                || (ireCd > 50_000 && (ctx.ReadyToReawakenMs > 0 || ctx.Gauge.SerpentOffering >= 70)));

        // 持有即将过期的二段身位连击（猛袭牙/疾速牙）且祖灵不紧急时，先打出 780p 终结技+蛇尾术，避免 30s 基础连击在 11.2s 祖灵内过期。
        if (!reawakenUrgent
            && !ctx.DumpBeforeFightEnd
            && !readyToReawakenExpiring
            && ctx.Frame.Player.Combo is { RemainingMs: > 0 and var comboRemMs } activeCombo
            && (activeCombo.LastActionId == HuntersSting.CanonicalId
                || activeCombo.LastActionId == SwiftskinsSting.CanonicalId
                || activeCombo.LastActionId == HuntersBite.CanonicalId
                || activeCombo.LastActionId == SwiftskinsBite.CanonicalId))
        {
            var reawakenDurMs = ctx.Level >= OuroborosLevel
                ? (ctx.BaseGcdMs * 53L) / 10L
                : (ctx.BaseGcdMs * 41L) / 10L;
            if (comboRemMs <= reawakenDurMs + 2_000 + ctx.GcdLeadMs)
                return ResolverResult.NoDecision;
        }

        // 终战仅剩 1 发 GCD（< BaseGcdMs）时，1020p 飞蛇之尾(+双追击)优于 750p 祖灵降临首拍，让位给飞蛇之尾收尾。
        if (ctx.FightRemainingMs < ctx.BaseGcdMs
            && ctx.Gauge.RattlingCoilStacks > 0
            && !HasPendingPoised(ctx.Frame, ctx.Level)
            && ReadyOnTarget(ctx.Frame, UncoiledFury, in ctx.Target, ctx.WithinRanged, ctx.Native, ctx.Forecast))
        {
            return ResolverResult.NoDecision;
        }

        if (!(ctx.DumpBeforeFightEnd
            || readyToReawakenExpiring
            || (buffsReadyForReawaken && (reawakenUrgent || reawakenBurstWindow || reawakenFiller))))
        {
            return ResolverResult.NoDecision;
        }

        var viceAvailable = (ctx.Aoe && ctx.Level >= VicepitLevel && Ready(ctx.Frame, Vicepit, forecast: ctx.Forecast))
            || (!ctx.Aoe && ctx.Level >= VicewinderLevel && ReadyOnTarget(ctx.Frame, Vicewinder, in ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast));
        if (viceAvailable)
        {
            var viceState = FrameQuery.Action(ctx.Frame, ctx.Aoe ? Vicepit.Key : Vicewinder.Key);
            var mini = ViperMicroRollout.FromContext(in ctx, viceState, ireCd, in burst, ctx.AoeHits, HasPendingPoised(ctx.Frame, ctx.Level));
            if (ViperMicroRollout.ShouldUseViceBeforeReawaken(in mini, viceAvailable: true, ctx.IsSerpentsIrePending, ctx.SaveTrashBurst))
                return ResolverResult.NoDecision;
        }

        return IntentBuild.Gcd(Reawaken.Key, ActionTarget.Self);
    }

    // 4.5. 飞蛇之尾与强碎灵蛇同就绪时的先后排布：非溢层且整段盘蛇可落入团辅/爆发药或即将溢层时先打强碎灵蛇。
    private static ResolverResult VicePriorityBeforeUncoiled(in ViperContext ctx)
    {
        var viceAvailable = (ctx.Aoe && ctx.Level >= VicepitLevel && Ready(ctx.Frame, Vicepit, forecast: ctx.Forecast))
            || (!ctx.Aoe && ctx.Level >= VicewinderLevel && ReadyOnTarget(ctx.Frame, Vicewinder, in ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast));
        if (!viceAvailable || ctx.IsSerpentsIrePending)
            return ResolverResult.NoDecision;

        var comboLast = ctx.Frame.Player.Combo is { RemainingMs: > 0 } c ? c.LastActionId : 0u;
        var comboNearFinish = comboLast == HuntersSting.CanonicalId || comboLast == SwiftskinsSting.CanonicalId
            || comboLast == HuntersBite.CanonicalId || comboLast == SwiftskinsBite.CanonicalId;
        var mini = ctx.BuildMiniState();
        var holdViceForDyingTarget = ctx.SaveTrashBurst || (ctx.IsDyingNonBossTarget && !ctx.DumpBeforeFightEnd);
        if (ViperMicroRollout.ShouldPreferViceOverUncoiled(in mini, viceAvailable: true, ctx.IsSerpentsIrePending, holdViceForDyingTarget, comboNearFinish))
            return WeaponSkill(ctx.Aoe ? Vicepit : Vicewinder, ctx.Hostile);

        return ResolverResult.NoDecision;
    }

    // 5. 飞蛇之魂满层或团辅/爆发药/无团辅高威倾泻飞蛇之尾；非溢层且无增伤时保留 1+ 飞蛇之魂应对拉远。
    private static ResolverResult UncoiledFuryPriority(in ViperContext ctx)
    {
        if (!ctx.HasTarget
            || ctx.PackDying
            || ctx.Gauge.RattlingCoilStacks == 0
            || HasPendingPoised(ctx.Frame, ctx.Level)
            || !ReadyOnTarget(ctx.Frame, UncoiledFury, in ctx.Target, ctx.WithinRanged, ctx.Native, ctx.Forecast))
        {
            return ResolverResult.NoDecision;
        }

        var coilAtCap = ctx.Gauge.RattlingCoilStacks >= ctx.CoilCap;
        var viceAvailable = (ctx.Aoe && ctx.Level >= VicepitLevel && Ready(ctx.Frame, Vicepit, forecast: ctx.Forecast))
            || (!ctx.Aoe && ctx.Level >= VicewinderLevel && ReadyOnTarget(ctx.Frame, Vicewinder, in ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast));
        var comboLast = ctx.Frame.Player.Combo is { RemainingMs: > 0 } c ? c.LastActionId : 0u;
        var comboNearFinish = comboLast == HuntersSting.CanonicalId || comboLast == SwiftskinsSting.CanonicalId
            || comboLast == HuntersBite.CanonicalId || comboLast == SwiftskinsBite.CanonicalId;
        var ireReadyWithoutOvercap = ctx.Level >= SerpentsIreLevel
            && Ready(ctx.Frame, SerpentsIre)
            && !HasStatus(ctx.Frame, ReadyToReawakenStatus)
            && !coilAtCap;
        var mini = ctx.BuildMiniState();
        var ireReadySoon = FrameQuery.ActionReadySoon(ctx.Frame, SerpentsIre.Key, 4 * mini.BaseGcdMs);

        if (ViperMicroRollout.ShouldSpendUncoiledFury(in mini, viceAvailable, ireReadySoon, comboNearFinish, ireReadyWithoutOvercap))
            return IntentBuild.Gcd(UncoiledFury.Key, ctx.Hostile);

        return ResolverResult.NoDecision;
    }

    // 6. 强碎灵蛇 / 强碎灵蝰：建立双 buff、防充能溢出或在团辅/爆发药/终战倾泻（禁用群攻时允许满资源继续单体双刃连段）。
    private static ResolverResult ViceCombo(in ViperContext ctx)
    {
        var viceAvailable = (ctx.Aoe && ctx.Level >= VicepitLevel && Ready(ctx.Frame, Vicepit, forecast: ctx.Forecast))
            || (!ctx.Aoe && ctx.Level >= VicewinderLevel && ReadyOnTarget(ctx.Frame, Vicewinder, in ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast));
        if (!viceAvailable || ctx.IsSerpentsIrePending)
            return ResolverResult.NoDecision;

        var comboLast = ctx.Frame.Player.Combo is { RemainingMs: > 0 } c ? c.LastActionId : 0u;
        var comboNearFinish = comboLast == HuntersSting.CanonicalId || comboLast == SwiftskinsSting.CanonicalId
            || comboLast == HuntersBite.CanonicalId || comboLast == SwiftskinsBite.CanonicalId;
        var mini = ctx.BuildMiniState();
        var holdViceForDyingTarget = ctx.SaveTrashBurst || (ctx.IsDyingNonBossTarget && !ctx.DumpBeforeFightEnd);

        if (ViperMicroRollout.ShouldUseViceCombo(in mini, holdViceForDyingTarget, comboNearFinish))
            return WeaponSkill(ctx.Aoe ? Vicepit : Vicewinder, ctx.Hostile);

        return ResolverResult.NoDecision;
    }

    // 7. 终战/停手前兜底清理剩余飞蛇之尾层数。
    private static ResolverResult UncoiledFuryDump(in ViperContext ctx)
    {
        if (!ctx.HasTarget
            || ctx.PackDying
            || ctx.Gauge.RattlingCoilStacks == 0
            || !(ctx.DumpBeforeFightEnd || ctx.DowntimeSoon)
            || HasPendingPoised(ctx.Frame, ctx.Level)
            || !ReadyOnTarget(ctx.Frame, UncoiledFury, in ctx.Target, ctx.WithinRanged, ctx.Native, ctx.Forecast))
        {
            return ResolverResult.NoDecision;
        }

        return IntentBuild.Gcd(UncoiledFury.Key, ctx.Hostile);
    }

    // 8. 基础 1-2-3 动态连击（自动按锐牙与双 buff 剩余时长选择最优分支）。
    private static ResolverResult BaseCombo(in ViperContext ctx)
    {
        var comboLast = ctx.Frame.Player.Combo is { RemainingMs: > 0 } c ? c.LastActionId : 0u;
        var refreshHorizonMs = ctx.BurstClock.ExpectedWithin(12_000) ? PreBurstBuffRefreshHorizonMs : BuffRefreshHorizonMs;
        var comboAction = PickBaseCombo(ctx.Frame, ctx.Level, ctx.Aoe, in ctx.Target, ctx.WithinMelee,
            comboLast, ctx.HuntersInstinctMs, ctx.SwiftscaledMs, refreshHorizonMs, ctx.Native, ctx.Forecast);
        return comboAction is { } nextCombo
            ? WeaponSkill(nextCombo, ctx.Hostile)
            : ResolverResult.NoDecision;
    }

    // 9. 远程飞蛇之牙兜底。
    private static ResolverResult WrithingSnapFallback(in ViperContext ctx)
    {
        if (!ctx.HasTarget || !ctx.AllowWrithingSnap)
            return ResolverResult.NoDecision;

        return ReadyOnTarget(ctx.Frame, WrithingSnap, in ctx.Target, ctx.WithinRanged, ctx.Native, ctx.Forecast)
            ? IntentBuild.Gcd(WrithingSnap.Key, ctx.Hostile)
            : ResolverResult.NoDecision;
    }

    private static ActionCatalogEntry? PickReawakenedGcd(
        ICombatFrame frame,
        byte level,
        in ViperGauge gauge,
        in EntitySnapshot target,
        bool withinMelee,
        ulong? native,
        bool forecast)
    {
        if (level >= OuroborosLevel && gauge.AnguineTribute == 1 && ReadyOnTarget(frame, Ouroboros, in target, withinMelee, native, forecast))
            return Ouroboros;

        var maxTribute = level >= OuroborosLevel ? AnguineTributeCap : BaseAnguineTributeCap;
        if (gauge.AnguineTribute == maxTribute && ReadyOnTarget(frame, FirstGeneration, in target, withinMelee, native, forecast))
            return FirstGeneration;
        if (gauge.AnguineTribute == maxTribute - 1 && ReadyOnTarget(frame, SecondGeneration, in target, withinMelee, native, forecast))
            return SecondGeneration;
        if (gauge.AnguineTribute == maxTribute - 2 && ReadyOnTarget(frame, ThirdGeneration, in target, withinMelee, native, forecast))
            return ThirdGeneration;
        if (gauge.AnguineTribute == maxTribute - 3 && ReadyOnTarget(frame, FourthGeneration, in target, withinMelee, native, forecast))
            return FourthGeneration;

        return null;
    }

    private static ActionCatalogEntry? PickDreadFollowup(
        ICombatFrame frame,
        in ViperGauge gauge,
        long huntersInstinctMs,
        long swiftscaledMs,
        in EntitySnapshot target,
        bool withinMelee,
        int aoeHits,
        ulong? native,
        bool forecast)
    {
        switch (gauge.DreadCombo)
        {
            case ViperDreadCombo.Dreadwinder:
                var preferSwiftskinCoil = swiftscaledMs <= huntersInstinctMs;
                // 双 buff 均健康（> 12s）时，若机制反馈推荐安全扇区，无损重排猛袭盘蛇(侧)↔疾速盘蛇(背)；
                // 当 Step[0] 双侧均安全但 StepSafeMask 显示 Step[1]（次盘蛇）在 t1 将被封锁时，主动翻转先打即将受限侧，免消耗真北。
                if (huntersInstinctMs > 12_000 && swiftscaledMs > 12_000)
                {
                    var defaultSide = preferSwiftskinCoil ? JobActionPositional.Rear : JobActionPositional.Flank;
                    var altSide = JobActionPositional.OppositePositionalSide(defaultSide);
                    var feedback = frame.WorldHints.MeleePositional;
                    if (MeleePositionalQuery.TryGetRecommendedSide(
                        in feedback,
                        target.ObjectId,
                        defaultSide,
                        altSide,
                        out var chosenSide))
                    {
                        preferSwiftskinCoil = chosenSide == JobActionPositional.Rear;
                    }
                    else if (feedback.IsAvailable
                        && (feedback.TargetObjectId == 0 || feedback.TargetObjectId == target.ObjectId)
                        && !feedback.IsWallOrGeometricallyOmni
                        && feedback.StepSafeMask != 0
                        && feedback.IsSideSafeAtNextPos(defaultSide)
                        && feedback.IsSideSafeAtNextPos(altSide)
                        && !feedback.IsStepSafe(1))
                    {
                        preferSwiftskinCoil = altSide == JobActionPositional.Rear;
                    }
                }

                if (preferSwiftskinCoil && ReadyOnTarget(frame, SwiftskinsCoil, in target, withinMelee, native, forecast))
                    return SwiftskinsCoil;
                return ReadyOnTarget(frame, HuntersCoil, in target, withinMelee, native, forecast) ? HuntersCoil
                    : ReadyOnTarget(frame, SwiftskinsCoil, in target, withinMelee, native, forecast) ? SwiftskinsCoil : null;

            case ViperDreadCombo.HuntersCoil:
                return ReadyOnTarget(frame, SwiftskinsCoil, in target, withinMelee, native, forecast) ? SwiftskinsCoil : null;

            case ViperDreadCombo.SwiftskinsCoil:
                return ReadyOnTarget(frame, HuntersCoil, in target, withinMelee, native, forecast) ? HuntersCoil : null;

            case ViperDreadCombo.PitOfDread:
                if (aoeHits <= 0)
                    return null;
                if (swiftscaledMs <= huntersInstinctMs && Ready(frame, SwiftskinsDen, forecast: forecast))
                    return SwiftskinsDen;
                return Ready(frame, HuntersDen, forecast: forecast) ? HuntersDen
                    : Ready(frame, SwiftskinsDen, forecast: forecast) ? SwiftskinsDen : null;

            case ViperDreadCombo.HuntersDen:
                return aoeHits > 0 && Ready(frame, SwiftskinsDen, forecast: forecast) ? SwiftskinsDen : null;

            case ViperDreadCombo.SwiftskinsDen:
                return aoeHits > 0 && Ready(frame, HuntersDen, forecast: forecast) ? HuntersDen : null;

            default:
                return null;
        }
    }

    private static ActionCatalogEntry? PickBaseCombo(
        ICombatFrame frame,
        byte level,
        bool aoe,
        in EntitySnapshot target,
        bool withinMelee,
        uint comboLast,
        long huntersInstinctMs,
        long swiftscaledMs,
        long refreshHorizonMs,
        ulong? native,
        bool forecast)
    {
        if (aoe && level >= SteelMawLevel)
        {
            if (comboLast == HuntersBite.CanonicalId || comboLast == SwiftskinsBite.CanonicalId)
            {
                if (level >= AoeFinisherLevel)
                {
                    if (HasStatus(frame, GrimskinsVenomStatus) && Ready(frame, BloodiedMaw, forecast: forecast))
                        return BloodiedMaw;
                    if (Ready(frame, JaggedMaw, forecast: forecast))
                        return JaggedMaw;
                    if (Ready(frame, BloodiedMaw, forecast: forecast))
                        return BloodiedMaw;
                }
            }

            if (comboLast == SteelMaw.CanonicalId || comboLast == ReavingMaw.CanonicalId)
            {
                if (level >= SwiftskinsBiteLevel
                    && (swiftscaledMs == 0
                        || (huntersInstinctMs > refreshHorizonMs && swiftscaledMs < refreshHorizonMs)
                        || (swiftscaledMs <= huntersInstinctMs && huntersInstinctMs >= refreshHorizonMs))
                    && Ready(frame, SwiftskinsBite, forecast: forecast))
                    return SwiftskinsBite;
                if (Ready(frame, HuntersBite, forecast: forecast))
                    return HuntersBite;
                if (Ready(frame, SwiftskinsBite, forecast: forecast))
                    return SwiftskinsBite;
            }

            if (level >= ReavingMawLevel && HasStatus(frame, HonedReaversStatus) && Ready(frame, ReavingMaw, forecast: forecast))
                return ReavingMaw;
            if (Ready(frame, SteelMaw, forecast: forecast))
                return SteelMaw;
        }

        if (comboLast == HuntersSting.CanonicalId)
        {
            if (level >= FinisherLevel)
            {
                if (HasStatus(frame, FlanksbaneVenomStatus) && ReadyOnTarget(frame, FlanksbaneFang, in target, withinMelee, native, forecast))
                    return FlanksbaneFang;
                if (ReadyOnTarget(frame, FlankstingStrike, in target, withinMelee, native, forecast))
                    return FlankstingStrike;
                if (ReadyOnTarget(frame, FlanksbaneFang, in target, withinMelee, native, forecast))
                    return FlanksbaneFang;
            }
        }
        else if (comboLast == SwiftskinsSting.CanonicalId)
        {
            if (level >= FinisherLevel)
            {
                if (HasStatus(frame, HindsbaneVenomStatus) && ReadyOnTarget(frame, HindsbaneFang, in target, withinMelee, native, forecast))
                    return HindsbaneFang;
                if (ReadyOnTarget(frame, HindstingStrike, in target, withinMelee, native, forecast))
                    return HindstingStrike;
                if (ReadyOnTarget(frame, HindsbaneFang, in target, withinMelee, native, forecast))
                    return HindsbaneFang;
            }
        }
        else if (comboLast == SteelFangs.CanonicalId || comboLast == ReavingFangs.CanonicalId)
        {
            var hasHindVenom = HasStatus(frame, HindstungVenomStatus) || HasStatus(frame, HindsbaneVenomStatus);
            var hasFlankVenom = HasStatus(frame, FlankstungVenomStatus) || HasStatus(frame, FlanksbaneVenomStatus);
            var preferSwiftskin = level >= SwiftskinsStingLevel
                && (swiftscaledMs == 0
                    || (huntersInstinctMs > refreshHorizonMs && swiftscaledMs < refreshHorizonMs)
                    || (huntersInstinctMs > refreshHorizonMs
                        && swiftscaledMs > refreshHorizonMs
                        && hasHindVenom)
                    || (swiftscaledMs < huntersInstinctMs && !hasFlankVenom));

            // 双 buff 均充足且无猛毒强化锁分支时，结合机制 8 步前瞻视界推荐重排猛袭牙(侧)↔疾速牙(背)。
            if (level >= SwiftskinsStingLevel
                && huntersInstinctMs > refreshHorizonMs
                && swiftscaledMs > refreshHorizonMs
                && !hasHindVenom
                && !hasFlankVenom)
            {
                var defaultSide = preferSwiftskin ? JobActionPositional.Rear : JobActionPositional.Flank;
                var feedback = frame.WorldHints.MeleePositional;
                if (MeleePositionalQuery.TryGetHorizonRecommendedSide(
                    in feedback,
                    target.ObjectId,
                    defaultSide,
                    JobActionPositional.OppositePositionalSide(defaultSide),
                    out var chosenSide))
                {
                    preferSwiftskin = chosenSide == JobActionPositional.Rear;
                }
            }

            if (preferSwiftskin && ReadyOnTarget(frame, SwiftskinsSting, in target, withinMelee, native, forecast))
                return SwiftskinsSting;
            if (ReadyOnTarget(frame, HuntersSting, in target, withinMelee, native, forecast))
                return HuntersSting;
            if (ReadyOnTarget(frame, SwiftskinsSting, in target, withinMelee, native, forecast))
                return SwiftskinsSting;
        }

        if (level >= ReavingFangsLevel && HasStatus(frame, HonedReaversStatus) && ReadyOnTarget(frame, ReavingFangs, in target, withinMelee, native, forecast))
            return ReavingFangs;
        return ReadyOnTarget(frame, SteelFangs, in target, withinMelee, native, forecast) ? SteelFangs : null;
    }

    private static bool HasPendingLegacyReady(
        ICombatFrame frame,
        byte level,
        in ViperGauge gauge,
        in EntitySnapshot target,
        bool withinFollowup,
        ulong? native)
    {
        if (level < LegacyLevel)
            return false;

        return gauge.SerpentCombo switch
        {
            ViperSerpentCombo.FirstLegacy => ReadyOnTarget(frame, FirstLegacy, in target, withinFollowup, native),
            ViperSerpentCombo.SecondLegacy => ReadyOnTarget(frame, SecondLegacy, in target, withinFollowup, native),
            ViperSerpentCombo.ThirdLegacy => ReadyOnTarget(frame, ThirdLegacy, in target, withinFollowup, native),
            ViperSerpentCombo.FourthLegacy => ReadyOnTarget(frame, FourthLegacy, in target, withinFollowup, native),
            _ => false
        };
    }

    private static ResolverResult PickRangedFallback(
        ICombatFrame frame,
        byte level,
        in EntitySnapshot target,
        bool withinRanged,
        in ViperGauge gauge,
        ulong? native,
        bool allowUncoiled,
        bool allowWrithingSnap,
        bool forecast = false)
    {
        var hostile = ActionTarget.ForObjectId(target.ObjectId);
        if (allowUncoiled
            && !HasPendingPoised(frame, level)
            && gauge.RattlingCoilStacks > 0
            && ReadyOnTarget(frame, UncoiledFury, in target, withinRanged, native, forecast))
        {
            return IntentBuild.Gcd(UncoiledFury.Key, hostile);
        }

        return allowWrithingSnap
            && ReadyOnTarget(frame, WrithingSnap, in target, withinRanged, native, forecast)
            ? IntentBuild.Gcd(WrithingSnap.Key, hostile)
            : ResolverResult.NoDecision;
    }
}
