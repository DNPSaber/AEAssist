using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.GunbreakerAI.GunbreakerPolicy;
using static AEAssist4.Jobs.Gunbreaker.GunbreakerActions;
using static AEAssist4.Jobs.Gunbreaker.GunbreakerJobFacts;

namespace AEAssist.ACR.GunbreakerAI;

/// <summary>绝枪战士 GCD 分层优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class GunbreakerGcdRules
{
    private const long LightningShotLeadMs = 500;

    internal static readonly PriorityRule<GunbreakerGcdContext>[] GnashingAndReignRules =
    [
        new("gnb.gcd.ammo-combo-continue", GcdAmmoComboContinue),
        new("gnb.gcd.expiring-procs", GcdExpiringProcs),
        new("gnb.gcd.dump-window", GcdDumpWindow),
        new("gnb.gcd.no-mercy-window", GcdNoMercyWindow),
        new("gnb.gcd.gnashing-cap-prevent", GcdGnashingCapPrevent),
        new("gnb.gcd.reign-filler", GcdReignFiller),
        new("gnb.gcd.sonic-break-filler", GcdSonicBreakFiller),
    ];

    internal static readonly PriorityRule<GunbreakerGcdContext>[] CartridgeSpenderRules =
    [
        new("gnb.gcd.cartridge-spender", GcdCartridgeSpender),
    ];

    internal static readonly PriorityRule<GunbreakerGcdContext>[] ComboAndLightningShotRules =
    [
        new("gnb.gcd.combo", GcdCombo),
        new("gnb.gcd.ranged-fallback", GcdRangedFallback),
    ];

    internal static readonly PriorityPhase<GunbreakerGcdContext>[] Phases =
    [
        PriorityPhase<GunbreakerGcdContext>.Rule("gnb.gcd.countdown-pull", GcdCountdownPull, CanEvaluateCountdownPull),
        PriorityPhase<GunbreakerGcdContext>.Table(CanEvaluateGnashingOrReign, GnashingAndReignRules),
        PriorityPhase<GunbreakerGcdContext>.Table(CanEvaluateCartridgeSpender, CartridgeSpenderRules),
        PriorityPhase<GunbreakerGcdContext>.Table(null, ComboAndLightningShotRules),
    ];

    /// <summary>按分层优先级阶段评估绝枪战士 GCD 动作，并返回命中规则 ID。</summary>
    public static ResolverResult Evaluate(in GunbreakerGcdContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases<GunbreakerGcdContext>(Phases, in ctx, out matchedRuleId);

    private static bool CanEvaluateCountdownPull(in GunbreakerGcdContext ctx) =>
        ctx.Frame.ExecutionWindow.PrePullOpenMs is > 0;

    private static bool CanEvaluateGnashingOrReign(in GunbreakerGcdContext ctx) =>
        ctx.Ammo > 0 || ctx.AmmoStep > 0 || ctx.ReadyToBreakMs > 0 || ctx.ReadyToReignMs > 0;

    private static bool CanEvaluateCartridgeSpender(in GunbreakerGcdContext ctx) =>
        ctx.Ammo >= 1;

    private static ResolverResult GcdCountdownPull(in GunbreakerGcdContext ctx)
    {
        if (ctx.Frame.ExecutionWindow.PrePullOpenMs is not (> 0 and { } countdown))
            return ResolverResult.NoDecision;

        return countdown <= LightningShotLeadMs
            && TargetQuery.IsBossOrHighEndTarget(ctx.Frame, ctx.Target)
            && ReadyOnTarget(ctx.Frame, LightningShot, ctx.Target, ctx.WithinRangedReach)
            ? IntentBuild.Gcd(LightningShot.Key, ctx.Hostile, prePull: true)
            : ResolverResult.StopLane;
    }

    // 1. 优先接续已进入的烈牙连击与狮心三连，避免被其他战技打断。
    private static ResolverResult GcdAmmoComboContinue(in GunbreakerGcdContext ctx)
    {
        if (ctx.AmmoStep == 2 && ReadyOnTarget(ctx.Frame, WickedTalon, ctx.Target, ctx.WithinMeleeRange))
            return IntentBuild.Gcd(WickedTalon.Key, ctx.Hostile);
        if (ctx.AmmoStep == 1 && ReadyOnTarget(ctx.Frame, SavageClaw, ctx.Target, ctx.WithinMeleeRange))
            return IntentBuild.Gcd(SavageClaw.Key, ctx.Hostile);
        if (ctx.AmmoStep == 4 && ReadyOnTarget(ctx.Frame, LionHeart, ctx.Target, ctx.WithinMeleeRange))
            return IntentBuild.Gcd(LionHeart.Key, ctx.Hostile);
        if (ctx.AmmoStep == 3 && ReadyOnTarget(ctx.Frame, NobleBlood, ctx.Target, ctx.WithinMeleeRange))
            return IntentBuild.Gcd(NobleBlood.Key, ctx.Hostile);

        return ResolverResult.NoDecision;
    }

    // 2. 抢救临期预备状态（音速破预备 / 心有灵狮），避免过期浪费。
    private static ResolverResult GcdExpiringProcs(in GunbreakerGcdContext ctx)
    {
        if (ctx.SonicBreakReady && ctx.ReadyToBreakMs <= ctx.GcdMs + ProcMarginMs && ctx.TargetUptimeMs >= 6_000)
            return IntentBuild.Gcd(SonicBreak.Key, ctx.Hostile);

        if (ctx.ReadyToReignMs is > 0 && ctx.ReadyToReignMs <= 4 * ctx.GcdMs + ProcMarginMs
            && ctx.AmmoStep == 0
            && ReadyOnTarget(ctx.Frame, ReignOfBeasts, ctx.Target, ctx.WithinMeleeRange))
            return IntentBuild.Gcd(ReignOfBeasts.Key, ctx.Hostile);

        return ResolverResult.NoDecision;
    }

    // 4. 终战（<= 6 GCD 且无后续爆发）或停手前倾泻全部高威资源。
    private static ResolverResult GcdDumpWindow(in GunbreakerGcdContext ctx)
    {
        var mini = GunbreakerMicroRollout.FromGcdContext(in ctx);
        var dumpBeforeEnd = GunbreakerMicroRollout.ShouldDumpBeforeFightEnd(in mini);
        if (!dumpBeforeEnd && !ctx.DowntimeSoon)
            return ResolverResult.NoDecision;

        var uptimeMs = ctx.TargetUptimeMs;
        if (ctx.DoubleDownReady)
            return IntentBuild.Gcd(DoubleDown.Key, ActionTarget.Self);
        if (ctx.ReignReady)
            return IntentBuild.Gcd(ReignOfBeasts.Key, ctx.Hostile);
        if (ctx.Hits >= 2 && ctx.Ammo >= 1 && ctx.Spender is { } cleaveSpender)
            return WeaponSkill(cleaveSpender, ctx.Hostile);
        if (ctx.GnashingReady)
            return IntentBuild.Gcd(GnashingFang.Key, ctx.Hostile);
        if (ctx.SonicBreakReady && uptimeMs >= 9_000)
            return IntentBuild.Gcd(SonicBreak.Key, ctx.Hostile);
        if (ctx.Ammo >= 1 && ctx.Spender is { } dumpSpender)
            return WeaponSkill(dumpSpender, ctx.Hostile);
        if (ctx.SonicBreakReady && uptimeMs >= 6_000)
            return IntentBuild.Gcd(SonicBreak.Key, ctx.Hostile);

        return ResolverResult.NoDecision;
    }

    // 5. 无情爆发窗口内优先级：
    //    单体：倍攻(1000) -> 烈牙三连(尽早起转2层30s充能且穿目稳落无情) -> 音速破(940, >=15s) -> 狮心三连(900/GCD, 无尾续剑) -> 音速破(>=9s) -> 爆发击；
    //    2 目标：倍攻(1850) -> 狮心三连(1260/GCD) -> 音速破(940, >=15s) -> 命运之环+印(840) -> 烈牙三连(760/GCD)；
    //    3+ 目标：倍攻(2700+) -> 狮心三连(1620+/GCD) -> 命运之环+印(1260+) -> 音速破(>=12s)。
    private static ResolverResult GcdNoMercyWindow(in GunbreakerGcdContext ctx)
    {
        if (!ctx.InNoMercy)
            return ResolverResult.NoDecision;

        var uptimeMs = ctx.TargetUptimeMs;
        if (ctx.DoubleDownReady)
            return IntentBuild.Gcd(DoubleDown.Key, ActionTarget.Self);

        if (ctx.Hits >= 2)
        {
            if (ctx.ReignReady)
                return IntentBuild.Gcd(ReignOfBeasts.Key, ctx.Hostile);
            if (ctx.Hits == 2 && ctx.SonicBreakReady && uptimeMs >= 15_000)
                return IntentBuild.Gcd(SonicBreak.Key, ctx.Hostile);
            if (ctx.GnashingReady)
                return IntentBuild.Gcd(GnashingFang.Key, ctx.Hostile);
            if (!ctx.BloodfestPending && ctx.Ammo >= 1 && ctx.Spender is { } cleaveBurstSpender)
                return WeaponSkill(cleaveBurstSpender, ctx.Hostile);
            if (ctx.SonicBreakReady && uptimeMs >= (ctx.Hits == 2 ? 9_000 : 12_000))
                return IntentBuild.Gcd(SonicBreak.Key, ctx.Hostile);
            return ResolverResult.NoDecision;
        }

        // 单体无情窗：2m 团辅窗内优先倍攻(1000)->音速破(940,>=15s)->狮心三连(900/GCD)确保全套最高威力吃满 15s 团辅；
        // 非团辅奇数分无情且烈牙已满 2 层时，先打烈牙起转 30s 充能并以无续剑的狮心收尾防止穿目掉出无情。
        var leadGnashingOddCap = ctx.GnashingReady
            && !ctx.BurstClock.InActiveBurst
            && ctx.BurstClock.RemainingMs <= ProcMarginMs
            && !ctx.ExpectedSoon
            && NearChargeCap(FrameQuery.Action(ctx.Frame, GnashingFang.Key), ctx.GcdMs);
        if (leadGnashingOddCap)
            return IntentBuild.Gcd(GnashingFang.Key, ctx.Hostile);

        if (ctx.SonicBreakReady && uptimeMs >= 15_000)
            return IntentBuild.Gcd(SonicBreak.Key, ctx.Hostile);
        if (ctx.ReignReady)
            return IntentBuild.Gcd(ReignOfBeasts.Key, ctx.Hostile);
        if (ctx.SonicBreakReady && uptimeMs >= 12_000)
            return IntentBuild.Gcd(SonicBreak.Key, ctx.Hostile);
        if (ctx.GnashingReady)
            return IntentBuild.Gcd(GnashingFang.Key, ctx.Hostile);
        if (ctx.SonicBreakReady && uptimeMs >= 9_000)
            return IntentBuild.Gcd(SonicBreak.Key, ctx.Hostile);

        // 血壤会临时翻倍晶壤上限，剩余晶壤可以全部打进无情；血壤尚未落地前先留给优先度更高的狮心连。
        if (!ctx.BloodfestPending && ctx.Ammo >= 1 && ctx.Spender is { } burstSpender)
            return WeaponSkill(burstSpender, ctx.Hostile);

        if (ctx.SonicBreakReady && uptimeMs >= 6_000)
            return IntentBuild.Gcd(SonicBreak.Key, ctx.Hostile);

        return ResolverResult.NoDecision;
    }

    // 6. 无情外：防止烈牙 2 层充能溢出（非即将进无情或即将满层时打出一轮烈牙）。
    private static ResolverResult GcdGnashingCapPrevent(in GunbreakerGcdContext ctx) =>
        !ctx.BurstTransitionPending && ctx.GnashingReady && !ctx.NoMercySoon && !ctx.ExpectedSoon
        && NearChargeCap(FrameQuery.Action(ctx.Frame, GnashingFang.Key), 2 * ctx.GcdMs)
            ? IntentBuild.Gcd(GnashingFang.Key, ctx.Hostile)
            : ResolverResult.NoDecision;

    // 无情外且距离下一轮无情过远时，若心有灵狮无法活到下次无情则提前兑现。
    private static ResolverResult GcdReignFiller(in GunbreakerGcdContext ctx) =>
        !ctx.BurstTransitionPending && ctx.ReignReady && ctx.ReadyToReignMs <= ctx.NoMercyCdMs + 4 * ctx.GcdMs
            ? IntentBuild.Gcd(ReignOfBeasts.Key, ctx.Hostile)
            : ResolverResult.NoDecision;

    // 无情外若音速破预备将在无情前结束且没在等马上到来的团辅，直接兑现。
    private static ResolverResult GcdSonicBreakFiller(in GunbreakerGcdContext ctx) =>
        !ctx.BurstTransitionPending && ctx.SonicBreakReady && !ctx.NoMercySoon && !ctx.ExpectedSoon
        && ctx.ReadyToBreakMs <= 12_000 && ctx.TargetUptimeMs >= 9_000
            ? IntentBuild.Gcd(SonicBreak.Key, ctx.Hostile)
            : ResolverResult.NoDecision;

    // 7. 晶壤防溢出：连击产弹或血壤到期前留出足够的消耗时间。
    private static ResolverResult GcdCartridgeSpender(in GunbreakerGcdContext ctx)
    {
        if (ctx.BurstTransitionPending || ctx.Ammo < 1 || ctx.Spender is not { } spender)
            return ResolverResult.NoDecision;

        var holdForDoubleDown = ctx.Level >= DoubleDownLevel
            && !ctx.Frame.BurstDisabled && ctx.NoMercyCdMs <= 3 * ctx.GcdMs && ctx.Ammo <= 2;
        var expiringAmmo = ctx.Ammo > ctx.BaseCap && ctx.BloodfestLeftMs <= (ctx.Ammo - ctx.BaseCap) * ctx.GcdMs + ProcMarginMs;
        var inExternalBuff = ctx.BurstClock.RemainingMs > ProcMarginMs && !ctx.NoMercySoon;

        if (ctx.ComboWouldOvercap
            || expiringAmmo
            || (inExternalBuff && !holdForDoubleDown))
            return WeaponSkill(spender, ctx.Hostile);

        return ResolverResult.NoDecision;
    }

    // 8. 基础连击（1-2-3 / AoE 1-2）：狮心三连（AmmoStep >= 3）期间禁打基础战技，避免短暂离圈时 5 米恶魔切/恶魔杀断连。
    private static ResolverResult GcdCombo(in GunbreakerGcdContext ctx) =>
        !ctx.BurstTransitionPending && ctx.AmmoStep < 3 && ctx.Combo is { } comboAction ? WeaponSkill(comboAction, ctx.Hostile) : ResolverResult.NoDecision;

    // 超出近战范围则使用闪雷弹（受近战接敌追踪防抖门控）。
    private static ResolverResult GcdRangedFallback(in GunbreakerGcdContext ctx) =>
        !ctx.BurstTransitionPending
        && ctx.AllowLightningShot
        && ReadyOnTarget(ctx.Frame, LightningShot, ctx.Target, ctx.WithinRangedReach)
            ? IntentBuild.Gcd(LightningShot.Key, ctx.Hostile)
            : ResolverResult.NoDecision;
}
