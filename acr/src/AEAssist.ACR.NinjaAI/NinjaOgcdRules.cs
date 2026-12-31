using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using static AEAssist4.Jobs.Ninja.NinjaActions;
using static AEAssist4.Jobs.Ninja.NinjaJobFacts;

namespace AEAssist.ACR.NinjaAI;

/// <summary>忍者 oGCD 分层纯优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class NinjaOgcdRules
{
    private static readonly PriorityRule<NinjaOgcdContext>[] PullRules =
    [
        new("nin.ogcd.hide", OgcdHide),
    ];

    private static readonly PriorityRule<NinjaOgcdContext>[] SurvivalRules =
    [
        new("nin.ogcd.personal-mitigation", OgcdPersonalMitigation),
    ];

    private static readonly PriorityRule<NinjaOgcdContext>[] BurstRules =
    [
        new("nin.ogcd.pre-dokumori-ninki", OgcdPreDokumoriNinki),
        new("nin.ogcd.tenri-jindo", OgcdTenriJindo),
        new("nin.ogcd.potion", OgcdPotion),
        new("nin.ogcd.mug", OgcdMug),
        new("nin.ogcd.bunshin-opener", OgcdBunshinBeforeKunai),
        new("nin.ogcd.true-north-early", OgcdEarlyTrueNorth),
        new("nin.ogcd.trick-attack", OgcdTrickAttack),
        new("nin.ogcd.kassatsu", OgcdKassatsu),
        new("nin.ogcd.assassinate-burst", OgcdAssassinateEarlyInKunai),
        new("nin.ogcd.ten-chi-jin", OgcdTenChiJin),
        new("nin.ogcd.burst-ninki", OgcdBurstPriorityNinki),
        new("nin.ogcd.bunshin", OgcdBunshin),
        new("nin.ogcd.assassinate", OgcdAssassinate),
    ];

    private static readonly PriorityRule<NinjaOgcdContext>[] UtilityAndNinkiRules =
    [
        new("nin.ogcd.true-north", OgcdTrueNorth),
        new("nin.ogcd.meisui", OgcdMeisui),
        new("nin.ogcd.ninki-spender", OgcdNinkiSpender),
    ];

    /// <summary>分层路由求值的静态 oGCD 优先级阶段表。</summary>
    public static readonly PriorityPhase<NinjaOgcdContext>[] Phases =
    [
        PriorityPhase<NinjaOgcdContext>.Table(
            guard: static (in NinjaOgcdContext ctx) => ctx.IsPull,
            PullRules),
        PriorityPhase<NinjaOgcdContext>.Table(
            guard: static (in NinjaOgcdContext ctx) => !ctx.IsPull && ctx.InCombat && !ctx.IsMudraOrTcjLocked,
            SurvivalRules),
        PriorityPhase<NinjaOgcdContext>.Rule(
            "nin.ogcd.residual-override",
            NinjaResidualOverride.EvaluateOgcd,
            guard: static (in NinjaOgcdContext ctx) => NinjaResidualOverride.IsActive && IsResidualOgcdEnabled(in ctx)),
        PriorityPhase<NinjaOgcdContext>.Table(
            guard: static (in NinjaOgcdContext ctx) => !ctx.IsPull && ctx.InCombat && !ctx.IsMudraOrTcjLocked,
            BurstRules),
        PriorityPhase<NinjaOgcdContext>.Table(
            guard: static (in NinjaOgcdContext ctx) => !ctx.IsPull && ctx.InCombat && !ctx.IsMudraOrTcjLocked,
            UtilityAndNinkiRules),
    ];

    private static bool IsResidualOgcdEnabled(in NinjaOgcdContext ctx) =>
        !ctx.IsPull
        && ctx.InCombat
        && !ctx.IsMudraOrTcjLocked
        && ctx.Level >= MaxLevel
        && ctx.SelfHits <= 1
        && ctx.TargetAoeHits <= 1
        && !ctx.Frame.BurstDisabled
        && !ctx.HoldLongTrashBurst
        && !ctx.HoldShortTrashBurst;

    // 天地人三连 + 天理人道从开启到收尾约 4.5–6 秒；百雷铳/攻其不备在此期间转好会占满窄爆发窗，
    // 因此百雷铳在「即将可用」或「还需水遁铺垫」的 6 秒内时优先留给百雷铳，开启窗内仍来得及落地的场景同样让位。
    private const long TcjWeaveTailMs = 6_000;
    private const long TcjKunaiReserveMarginMs = 1_000;
    private const long SuitonPrepDurationMs = 4_000;
    private const long KunaiLandingMs = 700;

    private static bool ShouldYieldTenChiJinToKunai(in NinjaOgcdContext ctx)
    {
        if (ctx.Level < TrickAttackLevel || ctx.Pack.IsDungeonTrash)
            return false;

        var kunaiCd = Math.Max(0L, ctx.KunaiCd);
        if (kunaiCd > TcjWeaveTailMs + TcjKunaiReserveMarginMs)
            return false;

        // 水遁铺设可与百雷铳冷却并行，二者都完成后才能落地。
        var needsShadowWalker = ctx.ShadowWalker <= 0 && !NinjaPolicy.HasStatus(ctx.Frame, HideStatus);
        var kunaiReadyIn = needsShadowWalker ? Math.Max(kunaiCd, SuitonPrepDurationMs) : kunaiCd;
        if (kunaiReadyIn > TcjWeaveTailMs + TcjKunaiReserveMarginMs)
            return false;

        // 百雷铳已就绪但尚未上水遁（如复活/停手后遇团辅），若有印可用则先水遁→百雷铳再开天地人，避免三连忍术与天理人道丢失 +10% 增伤。
        if (kunaiCd == 0
            && ctx.KunaiOrTrickRemainingMs == 0
            && needsShadowWalker
            && !ctx.DumpBeforeFightEnd
            && !ctx.DowntimeSoon
            && !ctx.IsDyingNonBossTarget
            && (FrameQuery.Action(ctx.Frame, Ten.Key)?.CurrentCharges ?? 0) >= 1)
        {
            return true;
        }

        // 时间轴允许窗内打不完 TCJ + 百雷铳、但百雷铳自己来得及落地时，让位给百雷铳；窗内两者都放得下则不拦。
        if (ctx.Timeline is { HasBurstWindows: true })
        {
            var windowRemaining = ctx.BurstClock.TimelineWindowRemainingMs;
            if (windowRemaining > 0)
            {
                if (windowRemaining < kunaiReadyIn + KunaiLandingMs)
                    return false;
                if (windowRemaining >= TcjWeaveTailMs + kunaiReadyIn + KunaiLandingMs)
                    return false;
            }
            else if (!ctx.InBurst)
            {
                return false;
            }
        }

        return true;
    }

    // 停手/复活后遇团辅或介毒刚落地、百雷铳即将可用但尚未铺设水遁时，暂缓生杀/梦幻三段，避免抢走水遁窗口或裸打 1300p 冰晶乱流。
    private static bool IsWaitingForPreSuitonKunai(in NinjaOgcdContext ctx) =>
        !ctx.DumpBeforeFightEnd
        && !ctx.DowntimeSoon
        && !ctx.Frame.BurstDisabled
        && !ctx.Pack.IsDungeonTrash
        && !ctx.HoldShortTrashBurst
        && !ctx.IsDyingNonBossTarget
        && ctx.Level >= TrickAttackLevel
        && ctx.KunaiOrTrickRemainingMs == 0
        && ctx.KunaiCd <= 4_000
        && ctx.ShadowWalker == 0
        && !NinjaPolicy.HasStatus(ctx.Frame, HideStatus)
        && (ctx.Timeline?.IsBurstAllowed(ctx.TimelineNowMs) ?? true)
        && (FrameQuery.Action(ctx.Frame, Ten.Key)?.CurrentCharges ?? 0) >= 1;

    private static bool ShouldYieldTenriToReadyKunai(in NinjaOgcdContext ctx) =>
        ctx.BurstAllowed
        && !ctx.HoldBurstForRaid
        && !ctx.HoldShortTrashBurst
        && !ctx.Pack.IsDungeonTrash
        && !ctx.IsDyingNonBossTarget
        && !ctx.IsMeisuiPending
        && ctx.Level >= TrickAttackLevel
        && ctx.KunaiOrTrickRemainingMs == 0
        && ctx.KunaiCd == 0
        && (ctx.ShadowWalker > 0 || NinjaPolicy.HasStatus(ctx.Frame, HideStatus))
        && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, TrickAttack.Key, NinjaPolicy.TransitionGraceMs)
        && NinjaPolicy.ReadyOnTarget(ctx.Frame, TrickAttack, ctx.Target, ctx.WithinMeleeRange);

    private static ulong GetEffectiveSuppressedOgcdMask(in NinjaOgcdContext ctx)
    {
        if (!NinjaResidualOverride.HasSuppressRules || !IsResidualOgcdEnabled(in ctx))
            return 0UL;

        return NinjaResidualOverride.GetSuppressedOgcdMask(in ctx);
    }

    /// <summary>按分层优先级阶段求值忍者 oGCD 动作并输出命中规则标识。</summary>
    public static ResolverResult Evaluate(in NinjaOgcdContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases<NinjaOgcdContext>(Phases, in ctx, out matchedRuleId);

    // 脱战非倒计时期间以隐遁刷满忍术充能。
    private static ResolverResult OgcdHide(in NinjaOgcdContext ctx)
    {
        if (ctx.Level < HideLevel
            || ctx.Level < TenLevel
            || ctx.InCombat
            || TargetSelection.PhaseOf(ctx.Frame) == TargetSelectionPhase.Countdown
            || ctx.Frame.ExecutionWindow.PrePullOpenMs is > 0
            || ctx.Frame.Player.IsDead == true
            || ctx.Frame.Encounter.IsBetweenAreas == true
            || ctx.Frame.Encounter.DutyState == DutyState.Complete
            || ctx.IsMudraOrTcjLocked
            || NinjaPolicy.HasStatus(ctx.Frame, HideStatus)
            || !SettingQuery.ReadBoolOrDefault(ctx.Context, NinjaSettings.AutoHide, true))
        {
            return ResolverResult.NoDecision;
        }

        var tenState = FrameQuery.Action(ctx.Frame, Ten.Key);
        if (tenState is { CurrentCharges: < 2 }
            && (ctx.Frame.ExecutionWindow.CanSubmitOgcd || ctx.Frame.ExecutionWindow.CanSubmitIdleOgcd)
            && NinjaPolicy.Ready(ctx.Frame, Hide))
        {
            return ResolverResult.Execute(IntentBuild.Ogcd(Hide.Key, target: ActionTarget.Self).Intent with { AllowIdleOgcd = true });
        }

        return ResolverResult.NoDecision;
    }

    // 个人应急自保（残影）。
    private static ResolverResult OgcdPersonalMitigation(in NinjaOgcdContext ctx) =>
        NinjaMitigation.Personal(ctx.Frame) ?? ResolverResult.NoDecision;

    // 0a. 爆发拥挤提前真北：仅当宿主全局真北规划器确认身位锁窗并下发 EarlyWeaveNow 时抢先穿插。
    private static ResolverResult OgcdEarlyTrueNorth(in NinjaOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 9)) != 0)
            return ResolverResult.NoDecision;

        if (ctx.Target is not { } target
            || !MeleePositionalQuery.IsEarlyWeaveTrueNorthRequested(ctx.Frame, in target, ctx.Frame.WorldHints.MeleePositional))
        {
            return ResolverResult.NoDecision;
        }

        return EvaluateTrueNorthCore(in ctx, in target);
    }

    // 0. 身位真北补偿：目标非全向、下一发真实 GCD 或 92 级前攻其不备需要背/侧身位，
    //    遵循宿主全局真北协同指令，无反馈时回退末段插槽几何判定。
    private static ResolverResult OgcdTrueNorth(in NinjaOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 9)) != 0)
            return ResolverResult.NoDecision;

        return ctx.Target is { } target ? EvaluateTrueNorthCore(in ctx, in target) : ResolverResult.NoDecision;
    }

    private static ResolverResult EvaluateTrueNorthCore(in NinjaOgcdContext ctx, in EntitySnapshot target)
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

        var plan = ctx.Policy.EvaluatePositionalPlan(ctx.Frame, ctx.Context, ctx.Timeline, ctx.Motion);
        if (MeleePositionalQuery.ShouldWeaveTrueNorth(
            ctx.Frame,
            in TrueNorth,
            in target,
            in plan,
            in feedback,
            downtimeInMs: ctx.DowntimeInMs))
        {
            return NinjaPolicy.SelfOgcd(TrueNorth);
        }

        return ResolverResult.NoDecision;
    }

    // 1. 预防夺取/介毒之术 +40 忍气溢出：开场后若分身就绪则让位分身（-50 忍气）避免打无团辅六道，否则在 +40 溢出前提前泄出。
    private static ResolverResult OgcdPreDokumoriNinki(in NinjaOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 8)) != 0)
            return ResolverResult.NoDecision;

        var postOpener = ctx.BurstClock.OwnBurstCount >= 1;
        if (postOpener
            && ctx.Level >= BunshinLevel
            && ctx.BunshinCd <= ctx.GcdMs
            && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Bunshin.Key, NinjaPolicy.TransitionGraceMs)
            && (ctx.MeleeReachable || ctx.HasNearbyHostile)
            && NinjaPolicy.Ready(ctx.Frame, Bunshin))
        {
            return ResolverResult.NoDecision;
        }

        var mini = ctx.BuildMiniState();
        if (NinjaMicroRollout.WillDokumoriOvercapNinki(in mini)
            && ctx.Level >= NinkiMasteryLevel
            && ctx.BurstAllowed
            && !ctx.HoldBurstForRaid
            && !ctx.HoldLongTrashBurst
            && TryPickNinkiSpender(in ctx, out var preDokumoriSpend))
        {
            return preDokumoriSpend;
        }

        return ResolverResult.NoDecision;
    }

    // 2. 天理人道（天地人后续 1100 威力高优先范围能力技；若百雷铳当前即可立即落地则先挂 +10% 增伤再打天理人道）。
    private static ResolverResult OgcdTenriJindo(in NinjaOgcdContext ctx)
    {
        if (ctx.HasTenriReady
            && !ShouldYieldTenriToReadyKunai(in ctx)
            && NinjaPolicy.ReadyOnTarget(ctx.Frame, TenriJindo, ctx.Target, ctx.Distance is <= RangedReach))
            return IntentBuild.Ogcd(TenriJindo.Key, target: ctx.Hostile);

        return ResolverResult.NoDecision;
    }

    // 3. 双数分钟爆发药（可选开关）：提前到介毒之术/百雷铳前织入首段能力技槽，避免长动画锁被挤到爆发末段。
    private static ResolverResult OgcdPotion(in NinjaOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 2)) != 0)
            return ResolverResult.NoDecision;

        var burst = ctx.BurstClock;
        var preStartMs = burst.HasOpenedBurst ? 4_500L : 8_500L;
        var twoMinuteAnchor = NinjaPolicy.HasOwn120Burst(ctx.Frame, ctx.Target)
            || ctx.DokumoriCd <= 10_000
            || burst.RemainingMs > 0
            || burst.ExpectedInMs is <= 8_500
            || (ctx.Level < MugLevel && ctx.KunaiCd <= 5_000);
        if (ctx.Frame.AutoPotionEnabled
            && ctx.BurstAllowed
            && !ctx.HoldLongTrashBurst
            && ctx.MeleeReachable
            && burst.IsWithinBurstWindow(postStartMs: 22_000, preStartMs: preStartMs)
            && (burst.HasOpenedBurst
                || ctx.Timeline?.HasBurstWindows == true
                || burst.ExpectedInMs is <= 8_500
                || ctx.InBurst
                || (burst.SinceBurstStartMs is null && burst.UntilNextBurstMs == 0))
            && twoMinuteAnchor
            && BurstPotionGuard.CanUse(ctx.Frame, Potion.Key, ctx.Target, ctx.FightRemainingMs, ctx.DowntimeInMs))
        {
            return IntentBuild.Potion(Potion.Key);
        }

        return ResolverResult.NoDecision;
    }

    // 4. 介毒之术 / 夺取（120s 团辅 5% 易伤 + 40 忍气 + 秘技预备）。
    private static ResolverResult OgcdMug(in NinjaOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 0)) != 0)
            return ResolverResult.NoDecision;

        if (ctx.BurstAllowed && !ctx.HoldBurstForRaid && !ctx.HoldLongTrashBurst
            && !(ctx.IsDyingNonBossTarget && !ctx.DumpBeforeFightEnd))
        {
            var mugReach = ctx.Level >= DokumoriLevel ? DokumoriRange : MeleeRange;
            if (NinjaPolicy.ReadyOnTarget(ctx.Frame, Mug, ctx.Target, ctx.Distance <= mugReach))
                return IntentBuild.Ogcd(Mug.Key, target: ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    // 5a. 起手先开分身之术（90s 冷却），确保分身追击与镰鼬进入爆发且不延迟后续 90s 冷却转好。
    private static ResolverResult OgcdBunshinBeforeKunai(in NinjaOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 5)) != 0)
            return ResolverResult.NoDecision;

        if (ctx.BurstAllowed
            && !ctx.HoldBurstForRaid
            && !ctx.HoldLongTrashBurst
            && !(ctx.IsDyingNonBossTarget && !ctx.DumpBeforeFightEnd)
            && ctx.Level >= BunshinLevel
            && ctx.EffectiveNinki >= NinkiCost
            && ctx.KunaiOrTrickRemainingMs == 0
            && ctx.KunaiCd <= 0
            && ctx.ShadowWalker > 2 * ctx.GcdMs
            && ctx.FightRemainingMs > 2 * ctx.GcdMs
            && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Bunshin.Key, NinjaPolicy.TransitionGraceMs)
            && (ctx.MeleeReachable || ctx.HasNearbyHostile)
            && NinjaPolicy.Ready(ctx.Frame, Bunshin))
        {
            return NinjaPolicy.SelfOgcd(Bunshin);
        }

        return ResolverResult.NoDecision;
    }

    // 5b. 百雷铳 / 攻其不备（60s 核心个人 +10% 增伤，需忍隐或隐遁）。
    private static ResolverResult OgcdTrickAttack(in NinjaOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 1)) != 0)
            return ResolverResult.NoDecision;

        if (ctx.BurstAllowed && !ctx.HoldBurstForRaid && !ctx.HoldShortTrashBurst
            && (!ctx.Pack.IsDungeonTrash || ctx.CanUseKunaiInTrash)
            && !(ctx.IsDyingNonBossTarget && !ctx.DumpBeforeFightEnd)
            && !ctx.IsMeisuiPending
            && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, TrickAttack.Key, NinjaPolicy.TransitionGraceMs)
            && (ctx.ShadowWalker > 0 || NinjaPolicy.HasStatus(ctx.Frame, HideStatus))
            && NinjaPolicy.ReadyOnTarget(ctx.Frame, TrickAttack, ctx.Target, ctx.WithinMeleeRange))
        {
            return IntentBuild.Ogcd(TrickAttack.Key, target: ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    // 6. 生杀予夺（60s 冷却）：与百雷铳对齐或在百雷铳窗口中开启。
    private static ResolverResult OgcdKassatsu(in NinjaOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 3)) != 0)
            return ResolverResult.NoDecision;

        var kassatsuGoal = NinjaGcdRules.ChooseKassatsuGoal(ctx.Frame, ctx.Level, ctx.TargetAoeHits);
        var kassatsuRange = kassatsuGoal is MudraGoal.Hyosho or MudraGoal.Fuma ? NinjutsuLongReach : RangedReach;
        if (ctx.BurstAllowed && !ctx.HoldBurstForRaid && !ctx.HoldShortTrashBurst
            && !(ctx.IsDyingNonBossTarget && !ctx.DumpBeforeFightEnd)
            && !IsWaitingForPreSuitonKunai(in ctx)
            && ctx.Level >= KassatsuLevel
            && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Kassatsu.Key, NinjaPolicy.TransitionGraceMs)
            && ctx.Target is { } kassatsuTarget
            && TargetQuery.CanReach(ctx.Frame, Ninjutsu.Key, kassatsuTarget.ObjectId, ctx.Distance <= kassatsuRange)
            && TargetQuery.IsReachableOrUnknown(ctx.Frame, kassatsuRange > RangedReach ? HellfrogMedium.Key : ThrowingDagger.Key, kassatsuTarget.ObjectId)
            && (ctx.InBurst || ctx.KunaiCd > 15_000 || ctx.DumpBeforeFightEnd)
            && NinjaPolicy.Ready(ctx.Frame, Kassatsu))
        {
            return NinjaPolicy.SelfOgcd(Kassatsu);
        }

        return ResolverResult.NoDecision;
    }

    // 7a. 百雷铳窗口初段（余量 >= 6s，且生杀刚交/已处于百雷铳窗）先穿插梦幻三段，对齐 60s CD 不被天地人拖尾。
    private static ResolverResult OgcdAssassinateEarlyInKunai(in NinjaOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 6)) != 0)
            return ResolverResult.NoDecision;

        if (ctx.Level >= AssassinateLevel
            && ctx.BurstAllowed
            && !ctx.HoldShortTrashBurst
            && !(ctx.IsDyingNonBossTarget && !ctx.DumpBeforeFightEnd)
            && ctx.KunaiOrTrickRemainingMs >= 6_000
            && !NinjaPolicy.HasStatus(ctx.Frame, KassatsuStatus)
            && !NinjaPolicy.IsKassatsuPending(ctx.Frame)
            && NinjaPolicy.ReadyOnTarget(ctx.Frame, Assassinate, ctx.Target, ctx.WithinMeleeRange))
        {
            return IntentBuild.Ogcd(Assassinate.Key, target: ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    // 7b. 天地人（120s 冷却）：在生杀予夺未激活时对齐爆发窗释放三连忍术；必须满足 3.2s 安全驻留（防移动/机制/冻结/早断打断）。
    private static ResolverResult OgcdTenChiJin(in NinjaOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 4)) != 0)
            return ResolverResult.NoDecision;

        var mini = ctx.BuildMiniState();
        if (ctx.BurstAllowed && !ctx.HoldBurstForRaid && !ctx.HoldLongTrashBurst
            && !(ctx.IsDyingNonBossTarget && !ctx.DumpBeforeFightEnd)
            && ctx.Level >= TenChiJinLevel
            && NinjaMicroRollout.CanFitTenChiJin(in mini)
            && ctx.CanSafelyTenChiJin
            && !NinjaPolicy.HasStatus(ctx.Frame, KassatsuStatus)
            && !NinjaPolicy.IsKassatsuPending(ctx.Frame)
            && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, TenChiJin.Key, NinjaPolicy.TransitionGraceMs)
            && (ctx.InBurst || ctx.KunaiCd > 15_000 || ctx.DumpBeforeFightEnd)
            && !ShouldYieldTenChiJinToKunai(in ctx)
            && ctx.Target is { } tcjTarget
            && TargetQuery.CanReach(ctx.Frame, ThrowingDagger.Key, tcjTarget.ObjectId, ctx.Distance is <= RangedReach)
            && NinjaPolicy.Ready(ctx.Frame, TenChiJin))
        {
            return NinjaPolicy.SelfOgcd(TenChiJin);
        }

        return ResolverResult.NoDecision;
    }

    // 8. 爆发期内优先打出秘技（是生灭法 / 虾蟆仙）与命水，以及为待交命水腾出忍气空间，防止被分身之术抢占或挤出团辅窗。
    private static ResolverResult OgcdBurstPriorityNinki(in NinjaOgcdContext ctx)
    {
        if (!ctx.InBurst)
            return ResolverResult.NoDecision;

        var suppressMask = GetEffectiveSuppressedOgcdMask(in ctx);
        var suppressMeisui = (suppressMask & (1UL << 7)) != 0;
        var suppressSpender = (suppressMask & (1UL << 8)) != 0;

        if (!suppressMeisui && CanUseMeisui(in ctx))
        {
            var mini = ctx.BuildMiniState();
            var nextGcdStillInBurst = (ctx.KunaiOrTrickRemainingMs == 0 || ctx.KunaiOrTrickRemainingMs > ctx.GcdMs + 500)
                && (ctx.BurstClock.RemainingMs == 0 || ctx.BurstClock.RemainingMs > ctx.GcdMs + 500);
            var preferMeisuiFirst = !ctx.HasHigi
                || ctx.Frame.ExecutionWindow.RemainingWeaveCapacity >= 2
                || (ctx.EffectiveNinki + mini.NextGcdNinkiGain <= NinkiCap - 50 && nextGcdStillInBurst);
            if (!preferMeisuiFirst
                && !suppressSpender
                && ctx.HasHigi
                && ctx.EffectiveNinki >= NinkiCost
                && TryPickNinkiSpender(in ctx, out var higiSpender))
            {
                return higiSpender;
            }

            return NinjaPolicy.SelfOgcd(Meisui);
        }

        if (!suppressSpender
            && (ctx.HasHigi || NeedRoomForMeisui(in ctx))
            && ctx.EffectiveNinki >= NinkiCost
            && TryPickNinkiSpender(in ctx, out var spender))
        {
            return spender;
        }

        return ResolverResult.NoDecision;
    }

    // 9. 分身之术（90s 冷却，消耗 50 忍气）。
    private static ResolverResult OgcdBunshin(in NinjaOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 5)) != 0)
            return ResolverResult.NoDecision;

        if (ctx.BurstAllowed && !ctx.HoldBurstForRaid && !ctx.HoldLongTrashBurst
            && !(ctx.IsDyingNonBossTarget && !ctx.DumpBeforeFightEnd)
            && ctx.Level >= BunshinLevel
            && ctx.EffectiveNinki >= NinkiCost
            && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Bunshin.Key, NinjaPolicy.TransitionGraceMs)
            && (ctx.MeleeReachable || ctx.HasNearbyHostile)
            && (ctx.InBurst || ctx.KunaiCd > 8_000 || ctx.EffectiveNinki >= 80 || ctx.DumpBeforeFightEnd)
            && NinjaPolicy.Ready(ctx.Frame, Bunshin))
        {
            return NinjaPolicy.SelfOgcd(Bunshin);
        }

        return ResolverResult.NoDecision;
    }

    // 10. 梦幻三段 / 断绝（60s 冷却）：优先落进百雷铳或团辅窗口。
    private static ResolverResult OgcdAssassinate(in NinjaOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 6)) != 0)
            return ResolverResult.NoDecision;

        if (ctx.Level >= AssassinateLevel
            && ctx.BurstAllowed
            && !ctx.HoldShortTrashBurst
            && !(ctx.IsDyingNonBossTarget && !ctx.DumpBeforeFightEnd)
            && !IsWaitingForPreSuitonKunai(in ctx)
            && (ctx.InBurst || ctx.KunaiCd > 15_000 || ctx.DumpBeforeFightEnd || ctx.DowntimeSoon)
            && NinjaPolicy.ReadyOnTarget(ctx.Frame, Assassinate, ctx.Target, ctx.WithinMeleeRange))
        {
            return IntentBuild.Ogcd(Assassinate.Key, target: ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    // 10. 命水（120s 冷却）：将富余忍隐转化为 +50 忍气与命水增益（不抢百雷铳所需的忍隐，且防忍气溢出）。
    private static ResolverResult OgcdMeisui(in NinjaOgcdContext ctx) =>
        (GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 7)) == 0 && CanUseMeisui(in ctx)
            ? NinjaPolicy.SelfOgcd(Meisui)
            : ResolverResult.NoDecision;

    private static bool WillUseTrickAttackOnTarget(in NinjaOgcdContext ctx) =>
        !ctx.Pack.IsDungeonTrash || ctx.CanUseKunaiInTrash;

    private static bool CanUseMeisui(in NinjaOgcdContext ctx) =>
        ctx.Level >= MeisuiLevel
        && !ctx.HoldLongTrashBurst
        && !ctx.IsTrickAttackPending
        && !ctx.IsMeisuiPending
        && ctx.ShadowWalker > 0
        && ctx.EffectiveNinki <= NinkiCap - 50
        && (!WillUseTrickAttackOnTarget(in ctx) || ctx.KunaiCd > 14_000 || ctx.DumpBeforeFightEnd)
        && NinjaPolicy.Ready(ctx.Frame, Meisui);

    private static bool NeedRoomForMeisui(in NinjaOgcdContext ctx) =>
        !ctx.HoldLongTrashBurst
        && ctx.Level >= MeisuiLevel
        && !ctx.IsTrickAttackPending
        && !ctx.IsMeisuiPending
        && ctx.ShadowWalker > 0
        && (!WillUseTrickAttackOnTarget(in ctx) || ctx.KunaiCd > 14_000)
        && ctx.EffectiveNinki > NinkiCap - 50
        && NinjaPolicy.Ready(ctx.Frame, Meisui);

    // 11. 忍气消费（是生灭法 / 通灵之术·虾蟆仙 / 六道轮回 / 通灵之术·大虾蟆）：
    //     距团辅（<= 18s）或百雷铳（<= 14s）临近时保留非溢出忍气，同时为待交命水腾出忍气空间。
    private static ResolverResult OgcdNinkiSpender(in NinjaOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 8)) != 0)
            return ResolverResult.NoDecision;

        if (ctx.EffectiveNinki < NinkiCost)
            return ResolverResult.NoDecision;

        var mini = ctx.BuildMiniState();
        var aboutToOvercapFinisher = ctx.EffectiveNinki >= NinkiCap - 20
            && ctx.Frame.Player.Combo is { RemainingMs: > 0, LastActionId: var lastComboId }
            && lastComboId == GustSlash.CanonicalId;
        var burstExpectedInMs = ctx.BurstClock.ExpectedInMs;
        var nearBurstNinkiCap = burstExpectedInMs is > 0 and <= 2_500 && !aboutToOvercapFinisher
            ? 90
            : 85;
        var overcapGuard = NinjaMicroRollout.WillNinkiOvercapNextGcd(in mini, nearBurstNinkiCap) || aboutToOvercapFinisher;
        var needRoomForMeisui = NeedRoomForMeisui(in ctx);
        var poolForUpcomingBurst = !ctx.Pack.IsDungeonTrash
            && (ctx.Frame.AoeDisabled || ctx.FrogHits < 2)
            && (burstExpectedInMs is > 0 and <= 18_000
                || (!ctx.Frame.BurstDisabled && ctx.BurstAllowed && ctx.KunaiCd <= 14_000));
        var spendNow = ctx.InBurst
            || ctx.HasMeisui
            || ctx.HasHigi
            || overcapGuard
            || needRoomForMeisui
            || ctx.DumpBeforeFightEnd
            || ctx.DowntimeSoon
            || (!ctx.ExpectedSoon && ctx.Level >= MeisuiLevel && !ctx.HoldLongTrashBurst && !ctx.IsTrickAttackPending && ctx.ShadowWalker > 0 && (!WillUseTrickAttackOnTarget(in ctx) || ctx.KunaiCd > 14_000) && NinjaPolicy.Ready(ctx.Frame, Meisui))
            || (!poolForUpcomingBurst && !ctx.ExpectedSoon && (ctx.Level < BunshinLevel || ctx.BunshinCd > 6_000) && ctx.KunaiCd > 10_000);
        if (spendNow && TryPickNinkiSpender(in ctx, out var spender))
            return spender;

        return ResolverResult.NoDecision;
    }

    private static bool TryPickNinkiSpender(in NinjaOgcdContext ctx, out ResolverResult result)
    {
        if (ctx.HasHigi && ctx.Level >= HigiLevel)
        {
            var areaThreshold = ctx.HasMeisui ? 3 : 2;
            if (!ctx.Frame.AoeDisabled && ctx.FrogHits >= areaThreshold
                && NinjaPolicy.ReadyOnTarget(ctx.Frame, DeathfrogMedium, ctx.Target, ctx.Distance is <= NinjutsuLongReach))
            {
                result = IntentBuild.Ogcd(DeathfrogMedium.Key, target: ctx.Hostile);
                return true;
            }

            if (NinjaPolicy.ReadyOnTarget(ctx.Frame, ZeshoMeppo, ctx.Target, ctx.WithinMeleeRange))
            {
                result = IntentBuild.Ogcd(ZeshoMeppo.Key, target: ctx.Hostile);
                return true;
            }

            var mini = ctx.BuildMiniState();
            var allowRangedSingleFrog = ctx.FrogHits >= 2
                || ctx.Level < BhavacakraLevel
                || NinjaMicroRollout.ShouldAllowSingleTargetRangedFrog(in mini);
            if (!ctx.Frame.AoeDisabled && ctx.FrogHits > 0
                && allowRangedSingleFrog
                && NinjaPolicy.ReadyOnTarget(ctx.Frame, DeathfrogMedium, ctx.Target, ctx.Distance is <= NinjutsuLongReach))
            {
                result = IntentBuild.Ogcd(DeathfrogMedium.Key, target: ctx.Hostile);
                return true;
            }
        }

        var bhavaThreshold = ctx.HasMeisui ? 3 : 2;
        if (!ctx.Frame.AoeDisabled && (ctx.FrogHits >= bhavaThreshold || ctx.Level < BhavacakraLevel)
            && ctx.FrogHits > 0
            && NinjaPolicy.ReadyOnTarget(ctx.Frame, HellfrogMedium, ctx.Target, ctx.Distance is <= NinjutsuLongReach))
        {
            result = IntentBuild.Ogcd(HellfrogMedium.Key, target: ctx.Hostile);
            return true;
        }

        if (NinjaPolicy.ReadyOnTarget(ctx.Frame, Bhavacakra, ctx.Target, ctx.WithinMeleeRange))
        {
            result = IntentBuild.Ogcd(Bhavacakra.Key, target: ctx.Hostile);
            return true;
        }

        var miniFallback = ctx.BuildMiniState();
        var allowFallbackFrog = ctx.FrogHits >= 2
            || ctx.Level < BhavacakraLevel
            || NinjaMicroRollout.ShouldAllowSingleTargetRangedFrog(in miniFallback);
        if (!ctx.Frame.AoeDisabled && ctx.FrogHits > 0
            && allowFallbackFrog
            && NinjaPolicy.ReadyOnTarget(ctx.Frame, HellfrogMedium, ctx.Target, ctx.Distance is <= NinjutsuLongReach))
        {
            result = IntentBuild.Ogcd(HellfrogMedium.Key, target: ctx.Hostile);
            return true;
        }

        result = ResolverResult.NoDecision;
        return false;
    }
}
