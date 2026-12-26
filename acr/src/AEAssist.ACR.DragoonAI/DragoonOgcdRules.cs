using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.DragoonAI.DragoonPolicy;
using static AEAssist4.Jobs.Dragoon.DragoonActions;
using static AEAssist4.Jobs.Dragoon.DragoonJobFacts;

namespace AEAssist.ACR.DragoonAI;

/// <summary>龙骑士 oGCD 分层优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class DragoonOgcdRules
{
    private const long UrgentProcMs = 4_500;
    // 上游原门槛；严格单插模式在此基础上叠加 1.5s 长动画锁与宿主延迟/安全余量。
    private const long StardiverMinGcdRemainingMs = 1_200;
    private const long StardiverStrictMinGcdRemainingMs = 1_700;
    // 高跳只为“会落在本 GCD 剩余时间 + 下一个 GCD 首插位内”的核心爆发顺延：下一个 GCD 先放核心爆发、
    // 再放高跳（两段动画锁都要在 GCD 尾段余量前收完），因此只给 600ms 的首插位提前量；
    // 团辅预测沿用原来的 2.5s 上限；没有 GCD 周期（剩余为 0）时退回 1.2s，整体顺延仍封顶 3s。
    private const long NextGcdFirstWeaveLeadMs = 600;
    private const long JumpBurstHoldMaxMs = 3_000;
    private const long JumpRaidBuffHoldMaxMs = 2_500;
    private const long JumpBurstHoldFallbackMs = 1_200;

    /// <summary>团辅开启与爆发药阶段 oGCD 优先级规则表。</summary>
    internal static readonly PriorityRule<DragoonOgcdContext>[] BurstBuffRules =
    [
        new("drg.ogcd.battle-litany", BattleLitanyBurst),
        new("drg.ogcd.lance-charge", LanceChargeBurst),
        new("drg.ogcd.potion", BurstPotion),
        new("drg.ogcd.geirskogul", GeirskogulBurst),
    ];

    /// <summary>龙剑增益、天龙眼与跳跃派生消耗阶段 oGCD 优先级规则表。</summary>
    internal static readonly PriorityRule<DragoonOgcdContext>[] WeaveSpendRules =
    [
        new("drg.ogcd.life-surge", LifeSurgeBuff),
        new("drg.ogcd.starcross", StarcrossBurst),
        new("drg.ogcd.wyrmwind-overcap", WyrmwindThrustOvercap),
        new("drg.ogcd.true-north-early", EarlyAutoTrueNorth),
        new("drg.ogcd.stardiver", StardiverBurst),
        new("drg.ogcd.jump", HighJump),
        new("drg.ogcd.nastrond", NastrondBurst),
        new("drg.ogcd.wyrmwind-thrust", WyrmwindThrustSpend),
        new("drg.ogcd.dragonfire-dive", DragonfireDiveBurst),
        new("drg.ogcd.rise-of-the-dragon", RiseOfTheDragonBurst),
        new("drg.ogcd.mirage-dive", MirageDiveProc),
        new("drg.ogcd.true-north", AutoTrueNorth),
    ];

    private static readonly PriorityPhase<DragoonOgcdContext>[] Phases =
    [
        PriorityPhase<DragoonOgcdContext>.Rule("drg.ogcd.urgent-procs", UrgentProcs, HasUrgentProc),
        PriorityPhase<DragoonOgcdContext>.Table(CanEvaluateBurstBuffs, BurstBuffRules),
        PriorityPhase<DragoonOgcdContext>.Table(null, WeaveSpendRules),
    ];

    /// <summary>按分层优先级阶段求值龙骑士 oGCD 动作并输出命中规则标识。</summary>
    public static ResolverResult Evaluate(in DragoonOgcdContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases(Phases, in ctx, out matchedRuleId);

    /// <summary>坠星冲只能占本 GCD 的干净首插位；严格单插模式下剩余 GCD 还需容纳 1.5s 长动画锁与宿主延迟/安全余量。</summary>
    private static bool IsStardiverCleanWeave(in DragoonOgcdContext ctx)
    {
        var window = ctx.Frame.ExecutionWindow;
        if (window.ConfirmedWeaveCount != 0 || window.SubmittedWeaveReservations != 0)
            return false;

        var remaining = window.GcdRemainingMs;
        if (remaining is null or 0)
            return true;

        if (!ctx.StrictStardiverSingleWeave)
            return remaining.Value >= StardiverMinGcdRemainingMs;

        var requiredMs = Math.Max(StardiverStrictMinGcdRemainingMs,
            StardiverExpectedLockMs
            + Math.Max(0, window.EstimatedLatencyMs ?? 0)
            + Math.Max(0, window.SafetyMarginMs ?? 0));
        return remaining.Value >= requiredMs;
    }

    private static bool HasUrgentProc(in DragoonOgcdContext ctx) =>
        ctx.StarcrossLeft is > 0 and <= UrgentProcMs
        || ctx.NastrondLeft is > 0 and <= UrgentProcMs
        || (ctx.CanGapCloseDive && ctx.Level >= StardiverLevel && ctx.LifeLeft is > 0 and <= UrgentProcMs
            && !PendingEffectQuery.WasActionRecentlyRejected(ctx.Frame, Stardiver.Key))
        || ctx.DragonsFlightLeft is > 0 and <= UrgentProcMs
        || ctx.DiveReadyLeft is > 0 and <= UrgentProcMs;

    private static bool CanEvaluateBurstBuffs(in DragoonOgcdContext ctx) =>
        !ctx.Frame.BurstDisabled && !ctx.OpenerWaitingPowerSurge && !ctx.DowntimeBurstHold;

    // 1. 临期预备与即将过期的苍天龙血坠星冲抢救（防止过期；拒发退避与脚下危险/远离读条护栏仍生效，避免饿死下游能力技或撞 AoE）。
    private static ResolverResult UrgentProcs(in DragoonOgcdContext ctx)
    {
        if (ctx.StarcrossLeft is > 0 and <= UrgentProcMs && ctx.LifeLeft > 0
            && ReadyOnTarget(ctx.Frame, Starcross, in ctx.Target, ctx.Distance, DiveRange, ctx.Native))
            return HostileOgcd(Starcross, in ctx.Target);
        if (ctx.NastrondLeft is > 0 and <= UrgentProcMs && ReadyOnTarget(ctx.Frame, Nastrond, in ctx.Target, ctx.Distance, DragonLineLength, ctx.Native))
            return HostileOgcd(Nastrond, in ctx.Target);
        if (ctx.CanGapCloseDive && ctx.Level >= StardiverLevel && ctx.LifeLeft > 0 && ctx.LifeLeft <= UrgentProcMs
            && !PendingEffectQuery.WasActionRecentlyRejected(ctx.Frame, Stardiver.Key)
            && ReadyOnTarget(ctx.Frame, Stardiver, in ctx.Target, ctx.Distance, DiveRange, ctx.Native))
            return HostileOgcd(Stardiver, in ctx.Target);
        if (ctx.DragonsFlightLeft is > 0 and <= UrgentProcMs && ReadyOnTarget(ctx.Frame, RiseOfTheDragon, in ctx.Target, ctx.Distance, DiveRange, ctx.Native))
            return HostileOgcd(RiseOfTheDragon, in ctx.Target);
        if (ctx.DiveReadyLeft is > 0 and <= UrgentProcMs && ReadyOnTarget(ctx.Frame, MirageDive, in ctx.Target, ctx.Distance, DiveRange, ctx.Native))
            return HostileOgcd(MirageDive, in ctx.Target);

        return ResolverResult.NoDecision;
    }

    // 4. 爆发药（可选开关，双数分钟战斗连祷窗开启；6m 起提前最多 2 GCD 预喝以免与连祷/猛枪/武神枪争槽）。
    private static ResolverResult BurstPotion(in DragoonOgcdContext ctx)
    {
        var postOpener = ctx.NowMs >= OpenerWindowMs || ctx.BurstClock.OwnBurstCount >= 1;
        var prePotLeadMs = postOpener ? 2L * GcdDuration(ctx.Frame) : 2_500L;
        if (ctx.Frame.AutoPotionEnabled
            && !ctx.HoldLongTrashBurst
            && !ctx.IsDyingSingleNonBossAdd
            && !ctx.WaitingForPowerSurge
            && !ctx.LitanyBurstHold
            && !ctx.DowntimeBurstHold
            && !ctx.StardiverSingleWeaveBusy
            && (ctx.BattleLitanyLeft > 0
                || (ctx.Level >= BattleLitanyLevel
                    && !ctx.OpenerEarlyForLitany
                    && ctx.BattleLitanyCd <= prePotLeadMs))
            && BurstPotionGuard.CanUse(ctx.Frame, Potion.Key, in ctx.Target, ctx.FightRemainingMs, ctx.DowntimeInMs))
            return IntentBuild.Potion(Potion.Key);

        return ResolverResult.NoDecision;
    }

    // 3. 猛枪 (60s)。
    private static ResolverResult LanceChargeBurst(in DragoonOgcdContext ctx)
    {
        if (ctx.Level >= LanceChargeLevel && !ctx.Frame.BurstDisabled && !ctx.HoldShortTrashBurst
            && !ctx.IsDyingSingleNonBossAdd
            && !ctx.WaitingForPowerSurge && !ctx.ShortBurstHold && !ctx.DowntimeBurstHold && !ctx.WaitForLitany
            && !ctx.StardiverWeaveBlocked
            && ctx.FightRemainingMs > 6_000
            && Ready(ctx.Frame, LanceCharge))
            return SelfOgcd(LanceCharge);

        return ResolverResult.NoDecision;
    }

    // 4. 战斗连祷 (120s)：停手/复活复工若队友团辅已在身则先交连祷惠及全队，否则先补龙枪再开。
    private static ResolverResult BattleLitanyBurst(in DragoonOgcdContext ctx)
    {
        if (ctx.Level >= BattleLitanyLevel && !ctx.Frame.BurstDisabled && !ctx.HoldLongTrashBurst
            && !ctx.IsDyingSingleNonBossAdd
            && !ctx.OpenerWaitingPowerSurge && (!ctx.WaitingForPowerSurge || ctx.RaidBuffLeft > 0)
            && !ctx.OpenerEarlyForLitany
            && !ctx.LitanyBurstHold && !ctx.DowntimeBurstHold && !ctx.HasPartyLitany
            && !ctx.StardiverWeaveBlocked
            && ctx.FightRemainingMs > 8_000
            && Ready(ctx.Frame, BattleLitany))
            return SelfOgcd(BattleLitany);

        return ResolverResult.NoDecision;
    }

    // 5. 武神枪 (60s -> 苍天龙血，对齐猛枪与即将就位的战斗连祷)。
    private static ResolverResult GeirskogulBurst(in DragoonOgcdContext ctx)
    {
        if (ctx.Level >= GeirskogulLevel && !ctx.Frame.BurstDisabled && !ctx.HoldShortTrashBurst
            && !ctx.IsDyingSingleNonBossAdd
            && !ctx.WaitingForPowerSurge && !ctx.WaitForLanceCharge && !ctx.WaitForLitany
            && !ctx.BattleLitanyImminent && !ctx.DowntimeBurstHold
            && !ctx.StardiverWeaveBlocked
            && ctx.FightRemainingMs > 6_000
            && ReadyOnTarget(ctx.Frame, Geirskogul, in ctx.Target, ctx.Distance, DragonLineLength, ctx.Native))
            return HostileOgcd(Geirskogul, in ctx.Target);

        return ResolverResult.NoDecision;
    }

    // 6. 龙剑按下一发战技的射程判断，直线群攻不要求贴身；88+ 双充能保留至爆发窗且防近上限溢出，四人本小怪与残血非首领小怪留层。
    private static ResolverResult LifeSurgeBuff(in DragoonOgcdContext ctx)
    {
        var lifeSurgeState = FrameQuery.Action(ctx.Frame, LifeSurge.Key);
        var nearCap = NearChargeCap(lifeSurgeState, 3 * GcdDuration(ctx.Frame));
        var lifeSurgeAllowedInTrash = !ctx.TrashSave
            || (!ctx.IsDyingPack
                && (ctx.Level < EnhancedLifeSurgeLevel
                    || (lifeSurgeState?.MaximumCharges ?? 1) < 2
                    || nearCap));
        var holdForDyingNonBoss = ctx.IsDyingSingleNonBossAdd && !nearCap;
        if (ctx.Level >= LifeSurgeLevel && ctx.LifeSurgeLeft == 0 && !ctx.WaitingForPowerSurge
            && !ctx.StardiverSingleWeaveBusy
            && !holdForDyingNonBoss
            && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, LifeSurge.Key, 1_500)
            && lifeSurgeAllowedInTrash
            && !ShouldHoldLifeSurgeForBurst(in ctx, lifeSurgeState)
            && (ctx.Aoe ? CanReach(ctx.Frame, DoomSpike, in ctx.Target, ctx.Distance, DoomSpikeLineLength)
                        : CanReach(ctx.Frame, TrueThrust, in ctx.Target, ctx.Distance, MeleeRange))
            && ShouldUseLifeSurge(ctx.Level, ctx.Aoe, ctx.ComboAction, ctx.InHighBuff, ctx.FightEnding)
            && Ready(ctx.Frame, LifeSurge))
            return SelfOgcd(LifeSurge);

        return ResolverResult.NoDecision;
    }

    // 7a. 天龙点睛防溢出（仅在下一发龙眼雷电/龙眼苍穹将产天龙眼时抢占坠星冲前泄出）。
    private static ResolverResult WyrmwindThrustOvercap(in DragoonOgcdContext ctx)
    {
        var nextGrantsFocus = ctx.ComboAction is DrakesbaneId or CoerthanTormentId
            || (ctx.ComboAction == 0 && Remaining(ctx.Frame, DraconianFireStatus) > 0);
        if (nextGrantsFocus
            && ctx.Level >= WyrmwindThrustLevel
            && ctx.Gauge.FirstmindsFocus >= WyrmwindFocusCost
            && !ctx.StardiverSingleWeaveBusy
            && ReadyOnTarget(ctx.Frame, WyrmwindThrust, in ctx.Target, ctx.Distance, DragonLineLength, ctx.Native))
            return HostileOgcd(WyrmwindThrust, in ctx.Target);

        return ResolverResult.NoDecision;
    }

    // 7b. 天龙点睛常规倾泻：2 层时按连击相位前瞻对齐即将到来的猛枪/武神枪/团辅爆发窗（零溢出）。
    private static ResolverResult WyrmwindThrustSpend(in DragoonOgcdContext ctx)
    {
        if (ctx.Level < WyrmwindThrustLevel
            || ctx.Gauge.FirstmindsFocus < WyrmwindFocusCost
            || ctx.StardiverSingleWeaveBusy)
            return ResolverResult.NoDecision;

        var nextGrantsFocus = ctx.ComboAction is DrakesbaneId or CoerthanTormentId
            || (ctx.ComboAction == 0 && Remaining(ctx.Frame, DraconianFireStatus) > 0);
        if ((ctx.HoldShortTrashBurst || ctx.WaitingForPowerSurge) && !nextGrantsFocus)
            return ResolverResult.NoDecision;

        var mini = DragoonMicroRollout.FromOgcdContext(in ctx, lifeSurgeState: null);
        var hasTimelineBurst = ctx.Timeline.HasBurstWindows;
        var timelineAllowed = !hasTimelineBurst || ctx.Timeline.IsBurstAllowed(ctx.NowMs);
        var timelineNextIn = hasTimelineBurst && !timelineAllowed ? ctx.Timeline.NextAllowedBurstInMs(ctx.NowMs) : 0L;
        var holdForBurst = DragoonMicroRollout.ShouldHoldWyrmwindForBurst(in mini, timelineNextIn, hasTimelineBurst, timelineAllowed);

        if ((nextGrantsFocus || (!ctx.WaitForCoreBuffs && !holdForBurst))
            && ReadyOnTarget(ctx.Frame, WyrmwindThrust, in ctx.Target, ctx.Distance, DragonLineLength, ctx.Native))
            return HostileOgcd(WyrmwindThrust, in ctx.Target);

        return ResolverResult.NoDecision;
    }

    // 8. 渡星冲。
    private static ResolverResult StarcrossBurst(in DragoonOgcdContext ctx)
    {
        if (ctx.Level >= StarcrossLevel && ctx.StarcrossLeft > 0
            && ctx.LifeLeft > 0
            && !ctx.StardiverSingleWeaveBusy
            && (!ctx.WaitForCoreBuffs || ctx.StarcrossLeft <= 6_000 || ctx.FightEnding || ctx.DowntimeImminent)
            && ReadyOnTarget(ctx.Frame, Starcross, in ctx.Target, ctx.Distance, DiveRange, ctx.Native))
            return HostileOgcd(Starcross, in ctx.Target);

        return ResolverResult.NoDecision;
    }

    // 9. 死者之岸。
    private static ResolverResult NastrondBurst(in DragoonOgcdContext ctx)
    {
        if (ctx.Level >= NastrondLevel && ctx.NastrondLeft > 0
            && !ctx.StardiverSingleWeaveBusy
            && (!ctx.WaitForCoreBuffs || ctx.NastrondLeft <= 6_000 || ctx.FightEnding || ctx.DowntimeImminent)
            && ReadyOnTarget(ctx.Frame, Nastrond, in ctx.Target, ctx.Distance, DragonLineLength, ctx.Native))
            return HostileOgcd(Nastrond, in ctx.Target);

        return ResolverResult.NoDecision;
    }

    // 10. 坠星冲（高动画锁单插；保留 <= 6s 龙血临期跳过 clean-weave，但始终尊重移动暂缓/脚下安全/远离读条与拒发退避）。
    private static ResolverResult StardiverBurst(in DragoonOgcdContext ctx)
    {
        var stardiverUrgent = ctx.LifeLeft <= 6_000
            || ctx.FightRemainingMs <= UrgentProcMs
            || (ctx.DowntimeInMs is > 0 and <= UrgentProcMs);
        if (ctx.CanGapCloseDive && ctx.Level >= StardiverLevel && ctx.LifeLeft > 0
            && (!ctx.HoldJumpMoving || ctx.FightEnding)
            && !PendingEffectQuery.WasActionRecentlyRejected(ctx.Frame, Stardiver.Key)
            && (stardiverUrgent || (!ctx.WaitForCoreBuffs && IsStardiverCleanWeave(in ctx)))
            && ReadyOnTarget(ctx.Frame, Stardiver, in ctx.Target, ctx.Distance, DiveRange, ctx.Native))
            return HostileOgcd(Stardiver, in ctx.Target);

        return ResolverResult.NoDecision;
    }

    // 11. 龙炎冲。
    private static ResolverResult DragonfireDiveBurst(in DragoonOgcdContext ctx)
    {
        var raidSoon = ctx.BurstClock.ExpectedInMs is > 0 and <= 15_000;
        // 龙炎冲是长冷却突进爆发：四人本非 Boss 小怪与残血非首领小怪一律保留。
        if (ctx.CanGapCloseDive && ctx.Level >= DragonfireDiveLevel && !ctx.Frame.BurstDisabled && !ctx.Pack.IsDungeonTrash
            && !ctx.HoldLongTrashBurst
            && !ctx.IsDyingSingleNonBossAdd
            && !PendingEffectQuery.WasActionRecentlyRejected(ctx.Frame, DragonfireDive.Key)
            && !ctx.WaitingForPowerSurge && !ctx.LitanyBurstHold && !ctx.DowntimeBurstHold
            && !ctx.WaitForCoreBuffs && !ctx.StardiverSingleWeaveBusy
            && (!ctx.HoldJumpMoving || ctx.FightEnding || ctx.DowntimeImminent)
            && (ctx.InHighBuff || ctx.FightEnding || (!raidSoon && ctx.BattleLitanyCd > 15_000 && ctx.LanceChargeCd > 15_000))
            && ReadyOnTarget(ctx.Frame, DragonfireDive, in ctx.Target, ctx.Distance, DiveRange, ctx.Native))
            return HostileOgcd(DragonfireDive, in ctx.Target);

        return ResolverResult.NoDecision;
    }

    // 12. 龙炎升。
    private static ResolverResult RiseOfTheDragonBurst(in DragoonOgcdContext ctx)
    {
        if (ctx.Level >= RiseOfTheDragonLevel && ctx.DragonsFlightLeft > 0
            && !ctx.StardiverSingleWeaveBusy
            && (ctx.DragonsFlightLeft <= 8_000 || ctx.FightEnding || ctx.DowntimeImminent || (!ctx.WaitingForPowerSurge && !ctx.WaitForCoreBuffs && ctx.InHighBuff))
            && ReadyOnTarget(ctx.Frame, RiseOfTheDragon, in ctx.Target, ctx.Distance, DiveRange, ctx.Native))
            return HostileOgcd(RiseOfTheDragon, in ctx.Target);

        return ResolverResult.NoDecision;
    }

    // 13. 高跳 / 跳跃（30s CD：转好即打；仅当核心爆发会在本 GCD 剩余时间 + 下一个 GCD 首插位内就绪时，
    //     才把高跳顺延到同一个 GCD 里跟在爆发后面，避免提前 2.5–3s 扣留把高跳推后整整一个 GCD、
    //     使 30s 周期与 60s 周期错位并整场少打若干发。停手前留足 800ms 动画落地即可倾泻，不再被 DowntimeImminent 误阻断。
    //     有未消耗的幻象冲预备时先让后面的 `drg.ogcd.mirage-dive` 结算，避免高跳覆盖这层预备。）
    private static ResolverResult HighJump(in DragoonOgcdContext ctx)
    {
        // 只在本 GCD 剩余时间 + 下一个 GCD 首插位内核心爆发就会转好时才顺延高跳：
        // 这样高跳会和猛枪/战斗连祷/武神枪落在同一个 GCD 里，不会被推迟整整一个 GCD。
        var gcdRemainingMs = ctx.Frame.ExecutionWindow.GcdRemainingMs ?? 0;
        var holdHorizonMs = gcdRemainingMs > 0
            ? Math.Min(JumpBurstHoldMaxMs, gcdRemainingMs + NextGcdFirstWeaveLeadMs)
            : JumpBurstHoldFallbackMs;
        var raidHoldHorizonMs = Math.Min(JumpRaidBuffHoldMaxMs, holdHorizonMs);
        var holdJumpForBurst = !ctx.Frame.BurstDisabled && !ctx.FightEnding && !ctx.DowntimeImminent
            && ((ctx.LanceChargeCd is > 0 and var lcCd && lcCd <= holdHorizonMs && ctx.LanceChargeLeft == 0 && !ctx.ShortBurstHold)
                || (ctx.BattleLitanyWaitUntilReadyMs is > 0 and var blMs && blMs <= holdHorizonMs && ctx.BattleLitanyLeft == 0 && !ctx.LitanyBurstHold && !ctx.HasPartyLitany && !ctx.HoldLongTrashBurst)
                || (ctx.Level >= GeirskogulLevel && !ctx.HoldShortTrashBurst && ctx.LifeLeft == 0 && ctx.GeirskogulCd is > 0 and var gCd && gCd <= holdHorizonMs)
                || (ctx.BurstClock.ExpectedInMs is > 0 and var expMs && expMs <= raidHoldHorizonMs && ctx.RaidBuffLeft == 0));
        if (ctx.Level >= JumpLevel && !ctx.WaitingForPowerSurge && !holdJumpForBurst && !ctx.StardiverSingleWeaveBusy
            && (!ctx.PositionUnsafe || ctx.FightEnding)
            && !PendingEffectQuery.WasActionRecentlyRejected(ctx.Frame, Jump.Key)
            && (ctx.Level < MirageDiveLevel || ctx.DiveReadyLeft == 0)
            && (!ctx.HoldJumpMoving || ctx.FightEnding || ctx.DowntimeImminent)
            && (ctx.DowntimeInMs == long.MaxValue || ctx.DowntimeInMs > 800)
            && ReadyOnTarget(ctx.Frame, Jump, in ctx.Target, ctx.Distance, DiveRange, ctx.Native))
            return HostileOgcd(Jump, in ctx.Target);

        return ResolverResult.NoDecision;
    }

    // 14. 幻象冲（向猛枪 / 武神枪爆发窗对齐）。
    private static ResolverResult MirageDiveProc(in DragoonOgcdContext ctx)
    {
        var burstWindowDelayMs = Math.Max(
            ctx.Level >= LanceChargeLevel && ctx.LanceChargeLeft == 0 && !ctx.ShortBurstHold ? ctx.LanceChargeCd : 0,
            ctx.Level >= GeirskogulLevel && ctx.LifeLeft == 0 && !ctx.HoldShortTrashBurst ? ctx.GeirskogulCd : 0);
        var holdMirageForBurst = !ctx.Frame.BurstDisabled && !ctx.FightEnding && !ctx.DowntimeImminent && ctx.DiveReadyLeft > 6_000
            && ((burstWindowDelayMs is > 0 and <= 9_000
                    && ctx.DiveReadyLeft > burstWindowDelayMs + 4_500
                    && ctx.FightRemainingMs > burstWindowDelayMs + 2_500
                    && ctx.DowntimeInMs > burstWindowDelayMs + 2_500)
                || (ctx.BattleLitanyWaitUntilReadyMs is > 0 and <= 3_500 && ctx.BattleLitanyLeft == 0 && !ctx.LitanyBurstHold && !ctx.HasPartyLitany && !ctx.HoldLongTrashBurst)
                || ctx.WaitForCoreBuffs);
        if (ctx.Level >= MirageDiveLevel && ctx.DiveReadyLeft > 0 && !holdMirageForBurst
            && (!ctx.WaitingForPowerSurge || ctx.DiveReadyLeft <= 6_000)
            && !ctx.StardiverSingleWeaveBusy
            && ReadyOnTarget(ctx.Frame, MirageDive, in ctx.Target, ctx.Distance, DiveRange, ctx.Native))
            return HostileOgcd(MirageDive, in ctx.Target);

        return ResolverResult.NoDecision;
    }

    // 7c. 爆发拥挤提前真北：仅当宿主全局真北规划器确认身位锁窗并下发 EarlyWeaveNow 时，抢在坠星冲与常规高密能力技前穿插真北。
    private static ResolverResult EarlyAutoTrueNorth(in DragoonOgcdContext ctx)
    {
        if (ctx.StardiverSingleWeaveBusy
            || !MeleePositionalQuery.IsEarlyWeaveTrueNorthRequested(ctx.Frame, in ctx.Target, ctx.Frame.WorldHints.MeleePositional))
        {
            return ResolverResult.NoDecision;
        }

        return EvaluateTrueNorthCore(in ctx);
    }

    // 15. 自动真北：目标非全向、下一发真实 GCD 需要背/侧身位（樱花怒放/山境酷刑/龙牙龙爪），
    //     遵循宿主全局真北协同指令与 8y 趋近放行，无反馈时回退末段插槽几何判定。
    private static ResolverResult AutoTrueNorth(in DragoonOgcdContext ctx) =>
        ctx.StardiverSingleWeaveBusy ? ResolverResult.NoDecision : EvaluateTrueNorthCore(in ctx);

    private static ResolverResult EvaluateTrueNorthCore(in DragoonOgcdContext ctx)
    {
        if (ctx.Level < TrueNorthLevel)
            return ResolverResult.NoDecision;

        var feedback = ctx.Frame.WorldHints.MeleePositional;
        if (!MeleePositionalQuery.CanWeaveSelfBuffTrueNorthInRange(
            ctx.WithinMelee,
            ctx.Distance,
            ctx.ApproachingMeleeSoon,
            in feedback,
            ctx.Target.ObjectId))
        {
            return ResolverResult.NoDecision;
        }

        var plan = ctx.Policy.EvaluatePositionalPlan(ctx.Frame, ctx.Context);
        if (MeleePositionalQuery.ShouldWeaveTrueNorth(
            ctx.Frame,
            in TrueNorth,
            in ctx.Target,
            in plan,
            in feedback,
            downtimeInMs: ctx.DowntimeInMs))
        {
            return SelfOgcd(TrueNorth);
        }

        return ResolverResult.NoDecision;
    }

    private static bool ShouldHoldLifeSurgeForBurst(in DragoonOgcdContext ctx, ActionStateSnapshot? lifeSurgeState)
    {
        if (ctx.Level < EnhancedLifeSurgeLevel)
            return false;

        var mini = DragoonMicroRollout.FromOgcdContext(in ctx, lifeSurgeState);
        var hasTimelineBurst = ctx.Timeline.HasBurstWindows;
        var timelineAllowed = !hasTimelineBurst || ctx.Timeline.IsBurstAllowed(ctx.NowMs);
        var timelineNextIn = hasTimelineBurst && !timelineAllowed ? ctx.Timeline.NextAllowedBurstInMs(ctx.NowMs) : 0L;
        return DragoonMicroRollout.ShouldHoldLifeSurgeForBurst(in mini, timelineNextIn, hasTimelineBurst, timelineAllowed);
    }

    private static bool ShouldUseLifeSurge(byte level, bool aoe, uint comboAction,
        bool inHighBuff, bool fightEnding)
    {
        if (aoe)
        {
            if (level >= CoerthanTormentLevel)
                return comboAction == SonicThrustId;
            return comboAction is DoomSpikeId or DraconianFuryId;
        }

        if (comboAction is VorpalThrustId or LanceBarrageId && level >= FullThrustLevel)
            return true;

        if (comboAction is FangAndClawId or WheelingThrustId && level >= DrakesbaneLevel)
            return true;

        if (level < FullThrustLevel && comboAction is TrueThrustId or RaidenThrustId)
            return true;

        // 满充能起手也等云蒸龙变，龙剑不作用于樱花的持续伤害。仅保留终战倾泻。
        if (!fightEnding)
            return false;

        return (comboAction is FullThrustId or HeavensThrustId && level >= FangAndClawLevel)
            || (comboAction is ChaosThrustId or ChaoticSpringId && level >= WheelingThrustLevel)
            || (inHighBuff && comboAction is DisembowelId or SpiralBlowId && level >= ChaosThrustLevel);
    }
}
