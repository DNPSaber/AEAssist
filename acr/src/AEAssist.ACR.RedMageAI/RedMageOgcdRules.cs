using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.RedMage.RedMageActions;
using static AEAssist4.Jobs.RedMage.RedMageJobFacts;

namespace AEAssist.ACR.RedMageAI;

/// <summary>赤魔法师 oGCD 纯优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class RedMageOgcdRules
{

    /// <summary>为赤复活准备即刻咏唱的稳定规则标识。</summary>
    internal const string RaiseSwiftcastRuleId = "rdm.ogcd.raise-swiftcast";

    /// <summary>自顶向下求值的静态 oGCD 优先级规则表。</summary>
    public static readonly PriorityRule<RedMageContext>[] Rules =
    [
        new("rdm.ogcd.opener-potion", OpenerBurstPotion),
        new("rdm.ogcd.embolden", EmboldenRule),
        new("rdm.ogcd.second-blade-weave", SecondBladeWeave),
        new(RaiseSwiftcastRuleId, RaiseSwiftcastRule),
        new("rdm.ogcd.manafication", ManaficationRule),
        new("rdm.ogcd.potion", BurstPotion),
        new("rdm.ogcd.sustained-short-cd", SustainedShortCd),
        new("rdm.ogcd.vice-of-thorns", ViceOfThornsRule),
        new("rdm.ogcd.prefulgence", PrefulgenceRule),
        new("rdm.ogcd.short-cd", ShortCd),
        new("rdm.ogcd.weave-shift", WeaveShift),
        new("rdm.ogcd.acceleration", AccelerationRule),
        new("rdm.ogcd.engagement", EngagementRule),
        new("rdm.ogcd.displacement", DisplacementRule),
        new("rdm.ogcd.corps-a-corps", CorpsACorpsRule),
        new("rdm.ogcd.swiftcast", SwiftcastRule),
    ];

    /// <summary>按优先级链评估赤魔法师 oGCD 动作，并输出命中的稳定规则标识。</summary>
    public static ResolverResult Evaluate(in RedMageContext ctx, out string? matchedRuleId) =>
        PriorityChain.Evaluate<RedMageContext>(Rules, in ctx, out matchedRuleId);

    // 0. 无倒计时起手（Potion 开启时）在首轮双插位先饮爆发药再接魔元化/鼓励，对齐 FFLogs GCD 2 药水并覆盖全部爆发技能。
    private static ResolverResult OpenerBurstPotion(in RedMageContext ctx)
    {
        if (!ctx.IsRepeatBurstWindow
            && !ctx.InCombo
            && ctx.Swordplay == 0
            && !ctx.HoldDungeonBurst
            && !ctx.TimelineBurstHold
            && !ctx.DowntimeBurstHold
            && ctx.EmboldenReady
            && (ctx.Level < ManaficationLevel || ctx.ReadySelf(Manafication))
            && ctx.Frame.AutoPotionEnabled
            && (ctx.BurstWindow.OwnBurstCount == 0 || ctx.BurstWindow.IsWithinBurstWindow(22_000, preStartMs: 2_500)))
        {
            var target = ctx.Target;
            if (BurstPotionGuard.CanUse(ctx.Frame, Potion.Key, in target, ctx.FightRemainingMs, ctx.NextDowntimeInMs))
                return IntentBuild.Potion(Potion.Key);
        }

        return ResolverResult.NoDecision;
    }

    // 1. 鼓励：避开队友同源鼓励与时间轴禁爆发/停手窗口，开窗即织入以覆盖整轮近战与能力技爆发。
    private static ResolverResult EmboldenRule(in RedMageContext ctx)
    {
        var waitForBlade = ctx.TrackerSnapshot.CountdownPull
            && ctx.Level >= ManaficationLevel
            && !ctx.TrackerSnapshot.FirstBlade
            && !ctx.Sustained
            && (ctx.BurstWindow.OwnBurstCount == 0 || ctx.BurstWindow.SinceBurstStartMs is <= 10_000);
        var bladeWindow = ctx.Frame.ExecutionWindow;
        var secondWeaveClose = Math.Max(600L, bladeWindow.WeaveLockBudgetMs ?? 600)
            + (bladeWindow.EstimatedLatencyMs ?? 0) + (bladeWindow.SafetyMarginMs ?? 0);
        var lateSecond = ctx.SecondBlade && ctx.EmboldenCdMs == 0
            && !ctx.ReadyOnTarget(Fleche) && !ctx.ReadyOnTarget(ContreSixte)
            && RedMagePolicy.ShortCooldownSoon(ctx.Frame, EnchantedRedoublementRecastMs)
            && bladeWindow.GcdRemainingMs is { } bladeLeft && bladeLeft <= EnchantedMeleeShortRecastMs / 2
            && bladeLeft >= secondWeaveClose;

        // 复数爆发窗仅在当下可短时完成双决断对齐（已在近战 1/2 段且可达有蓝，或非连击立即可进自然 50/50 魔剑且魔元化可配对）时短暂等第三剑；
        // 魔元不足、已入收尾段（核爆/神圣/焦热）、已持魔法剑术或够不到近战时，120s 鼓励转好即开。
        var canPairManafication = ctx.Level < ManaficationLevel
            || FrameQuery.Action(ctx.Frame, Manafication.Key) is { IsUnlocked: true, CooldownRemainingMs: <= 6_000 };
        var midMeleeBladeReachable = ctx.ManaStacks is 1 or 2
            && RedMagePolicy.TryPendingMeleeComboStep(in ctx, out var nextBlade, out var nextBladeRange, out var nextBladeCost)
            && ctx.WhiteMana >= nextBladeCost
            && ctx.BlackMana >= nextBladeCost
            && (!ctx.Frame.AoeDisabled || !nextBlade.IsOffensiveAoe)
            && ctx.CanReach(nextBlade, nextBladeRange);
        var readyToEnterNaturalMelee = !ctx.InCombo
            && Math.Min(ctx.WhiteMana, ctx.BlackMana) >= RedMagePolicy.MeleeEntryManaCost(ctx.Level)
            && ctx.ShouldEnterMelee
            && (ctx.CanReach(EnchantedRiposte, MeleeRange)
                || (ctx.AoeMelee && ctx.CanReach(EnchantedMoulinet, MoulinetRange)));
        var holdForDoubleResolution = ctx.IsRepeatBurstWindow
            && !ctx.ThirdBlade
            && !lateSecond
            && ctx.Swordplay == 0
            && !ctx.ManaficationRange
            && canPairManafication
            && (midMeleeBladeReachable || readyToEnterNaturalMelee);

        var waitForOpenerManafication = !ctx.IsRepeatBurstWindow
            && !ctx.InCombo
            && ctx.Swordplay == 0
            && ctx.Level >= ManaficationLevel
            && ctx.ReadySelf(Manafication)
            && !ctx.ManaficationPending
            && (FrameQuery.OwnedStatusRemaining(ctx.Frame, ctx.Frame.Player.ObjectId, BurstPotionGuard.MedicatedStatusId) > 0
                || FrameQuery.RecentlyUsedAction(ctx.Frame, Potion.Key, 2_000));

        if (!holdForDoubleResolution
            && !waitForBlade && !waitForOpenerManafication && ctx.EmboldenReady && !ctx.HoldDungeonBurst
            && !ctx.TimelineBurstHold && !ctx.DowntimeBurstHold && ctx.FightRemainingMs > 8_000)
        {
            return SelfAbility(Embolden, allowIdle: true);
        }

        return ResolverResult.NoDecision;
    }

    // 1.5. 第二剑单插保护：仅织入已就绪的短 CD 能力技，否则留到第三剑后双插鼓励 + 魔元化。
    private static ResolverResult SecondBladeWeave(in RedMageContext ctx)
    {
        if (!ctx.SecondBladeEmboldenHold)
            return ResolverResult.NoDecision;

        if (ctx.ReadyOnTarget(Fleche))
            return Strike(Fleche);
        if (ctx.ReadyOnTarget(ContreSixte))
            return Strike(ContreSixte);

        return ResolverResult.NoDecision;
    }

    // 1.6. 自动赤复活即刻准备：倒地队友已达复活延迟且不在魔三连保护期、手头无连续咏唱/即刻时织入即刻咏唱。
    internal static ResolverResult RaiseSwiftcastRule(in RedMageContext ctx)
    {
        if (ctx.SecondBladeEmboldenHold
            || ctx.HoldForPairedManafication
            || ctx.Level < SwiftcastLevel
            || ctx.Dualcast
            || ctx.Swift
            || ctx.Accel
            || ctx.DualcastPending
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Swiftcast.Key, 1_500)
            || !ctx.ReadySelf(Swiftcast)
            || !RedMagePolicy.TryFindRaiseTarget(in ctx, out _))
        {
            return ResolverResult.NoDecision;
        }

        return SelfAbility(Swiftcast, allowIdle: true);
    }

    // 2. 魔元化：单窗口常规开启或双决断第三剑后与鼓励对齐，禁爆发/停手/道中残血保留。
    private static ResolverResult ManaficationRule(in RedMageContext ctx)
    {
        if (ctx.SecondBladeEmboldenHold
            || !ctx.CanAttemptManafication
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Manafication.Key, 1_500))
            return ResolverResult.NoDecision;

        return ctx.ReadySelf(Manafication)
            ? SelfAbility(Manafication)
            : ResolverResult.NoDecision;
    }

    // 2.2. 爆发药（可选开关，双数分钟鼓励/魔元化爆发窗口开启，不抢占第二剑单插与第三剑魔元化）。
    private static ResolverResult BurstPotion(in RedMageContext ctx)
    {
        if (!ctx.SecondBladeEmboldenHold
            && !ctx.HoldForPairedManafication
            && !ctx.HoldDungeonBurst
            && !ctx.TimelineBurstHold
            && !ctx.DowntimeBurstHold
            && ctx.Frame.AutoPotionEnabled
            && (ctx.BurstWindow.OwnBurstCount == 0 || ctx.BurstWindow.IsWithinBurstWindow(22_000, preStartMs: 2_500))
            && (ctx.EmboldenLeftMs > 0
                || ctx.ManaficationRange
                || ctx.Swordplay > 0
                || ctx.RaidBuffLeftMs > 0
                || (ctx.InCombo && ctx.EmboldenCdMs > 0)
                || ctx.Level < EmboldenLevel))
        {
            var target = ctx.Target;
            if (BurstPotionGuard.CanUse(ctx.Frame, Potion.Key, in target, ctx.FightRemainingMs, ctx.NextDowntimeInMs))
                return IntentBuild.Potion(Potion.Key);
        }

        return ResolverResult.NoDecision;
    }

    // 2.5. 优先消化短 CD（飞刺/六分反击），但不抢第三剑双插或即将过期的触发。
    private static ResolverResult SustainedShortCd(in RedMageContext ctx)
    {
        if (ctx.SecondBladeEmboldenHold || ctx.HoldForPairedManafication)
            return ResolverResult.NoDecision;

        var openerMode = RedMageTuning.Active.OpenerShortCdMode;
        var allowEarlyFleche = ctx.Sustained || openerMode >= 0.5;
        var allowEarlyContre = ctx.Sustained || openerMode >= 1.5;

        var buffTail = (ctx.EmboldenLeftMs is > 0 and <= 2_500)
            || (ctx.RaidBuffLeftMs is > 0 and <= 2_500)
            || (ctx.MedicatedLeftMs is > 0 and <= 2_500);
        var yieldForBurstFinisherOgcd = buffTail
            && ((ctx.Level >= PrefulgenceLevel && RedMagePolicy.Remaining(ctx.Frame, PrefulgenceReadyStatus) > 0 && ctx.ReadyOnTarget(Prefulgence))
                || (ctx.Level >= ViceOfThornsLevel && RedMagePolicy.Remaining(ctx.Frame, ThornedFlourishStatus) > 0 && ctx.ReadyOnTarget(ViceOfThorns)));

        if (!yieldForBurstFinisherOgcd
            && !(ctx.IsRepeatBurstWindow && ctx.ThirdBlade && ctx.EmboldenLeftMs > 0 && ctx.Swordplay == 0)
            && RedMagePolicy.Remaining(ctx.Frame, ThornedFlourishStatus) is not (> 0 and <= 2_000)
            && RedMagePolicy.Remaining(ctx.Frame, PrefulgenceReadyStatus) is not (> 0 and <= 2_000))
        {
            if (allowEarlyFleche && ctx.Level >= FlecheLevel && ctx.ReadyOnTarget(Fleche))
                return Strike(Fleche);
            if (allowEarlyContre && ctx.Level >= ContreSixteLevel && ctx.ReadyOnTarget(ContreSixte))
                return Strike(ContreSixte);
        }

        return ResolverResult.NoDecision;
    }

    // 3a. 荆棘环绕（鼓励附带）：四人本残血收尾且余量充足时留给下一波怪群。
    private static ResolverResult ViceOfThornsRule(in RedMageContext ctx)
    {
        if (ctx.SecondBladeEmboldenHold || ctx.HoldForPairedManafication)
            return ResolverResult.NoDecision;

        var thornedLeft = RedMagePolicy.Remaining(ctx.Frame, ThornedFlourishStatus);
        return thornedLeft > 0
            && ctx.Level >= ViceOfThornsLevel
            && ctx.ReadyOnTarget(ViceOfThorns)
            && (!ctx.HoldDungeonBurst || thornedLeft <= 6_000)
            ? Strike(ViceOfThorns)
            : ResolverResult.NoDecision;
    }

    // 3b. 光芒四射（魔元化附带）：对齐爆发窗口或临期抢救，四人本濒死波次留给下一波。
    private static ResolverResult PrefulgenceRule(in RedMageContext ctx)
    {
        if (ctx.SecondBladeEmboldenHold || ctx.HoldForPairedManafication)
            return ResolverResult.NoDecision;

        var prefulgenceLeft = RedMagePolicy.Remaining(ctx.Frame, PrefulgenceReadyStatus);
        return prefulgenceLeft > 0
            && ctx.Level >= PrefulgenceLevel
            && ctx.ReadyOnTarget(Prefulgence)
            && (!ctx.DyingDungeonTrash || prefulgenceLeft <= 6_000)
            && (ctx.InBurst || ctx.DowntimeImminent || prefulgenceLeft <= 6_000 || ctx.EmboldenCdMs > 10_000 || ctx.FightRemainingMs <= 6_000)
            ? Strike(Prefulgence)
            : ResolverResult.NoDecision;
    }

    // 4. 飞刺与六分反击：高威力短冷却，卡 CD 释放。
    private static ResolverResult ShortCd(in RedMageContext ctx)
    {
        if (ctx.SecondBladeEmboldenHold || ctx.HoldForPairedManafication)
            return ResolverResult.NoDecision;

        if (ctx.Level >= FlecheLevel && ctx.ReadyOnTarget(Fleche))
            return Strike(Fleche);
        if (ctx.Level >= ContreSixteLevel && ctx.ReadyOnTarget(ContreSixte))
            return Strike(ContreSixte);

        return ResolverResult.NoDecision;
    }

    // 5a. 用促进或即刻调整插槽对齐即将转好的短 CD（避免延后空转）。
    private static ResolverResult WeaveShift(in RedMageContext ctx)
    {
        if (!CanEvaluateLateOgcd(in ctx))
            return ResolverResult.NoDecision;

        var reserveThirdBladeDoubleWeave = IsReserveThirdBladeDoubleWeave(in ctx);
        var canShift = ctx.Sustained && !ctx.InCombo && ctx.Swordplay == 0 && !ctx.Dualcast && !ctx.Accel
            && !ctx.DualcastPending
            && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Acceleration.Key, 1_500)
            && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Swiftcast.Key, 1_500)
            && !RedMagePolicy.HasStatus(ctx.Frame, GrandImpactReadyStatus) && !ctx.Swift && !ctx.DowntimeImminent
            && !reserveThirdBladeDoubleWeave
            && !ctx.Moving
            && !ctx.HoldDungeonBurst
            && NeedsInstantWindow(ctx.Frame, ctx.Level)
            && !IsNextGcdEnteringMelee(in ctx);

        if (canShift)
        {
            ref readonly var shiftTune = ref RedMageTuning.Active;
            var capWindowMs = (long)Math.Round(shiftTune.WeaveShiftAccelCapMs);
            var canAccelShift = ctx.ReadySelf(Acceleration)
                && (capWindowMs >= AccelerationRecastMs || WillCap(ctx.Frame, Acceleration, capWindowMs));
            var swiftMinCdMs = (long)Math.Round(shiftTune.WeaveShiftSwiftMinEmboldenCdMs);
            if (ctx.Level >= GrandImpactLevel && canAccelShift)
                return SelfAbility(Acceleration);
            if (ctx.Level >= SwiftcastLevel && ctx.ReadySelf(Swiftcast) && ctx.EmboldenCdMs > swiftMinCdMs)
                return SelfAbility(Swiftcast);
            if (ctx.Level >= AccelerationLevel && canAccelShift)
                return SelfAbility(Acceleration);
        }

        return ResolverResult.NoDecision;
    }

    // 5b. 促进：不覆盖已有促进/显贵冲击/连续咏唱，防满层溢出或服务爆发/移动。
    private static ResolverResult AccelerationRule(in RedMageContext ctx)
    {
        if (!CanEvaluateLateOgcd(in ctx))
            return ResolverResult.NoDecision;

        ref readonly var tune = ref RedMageTuning.Active;
        var accelHoldMs = (long)Math.Round(tune.AccelEmboldenHoldMs);
        var releaseMoveInstant = RedMageMicroRollout.ShouldReleaseMoveInstant(in ctx);
        var reserveThirdBladeDoubleWeave = IsReserveThirdBladeDoubleWeave(in ctx);
        if (reserveThirdBladeDoubleWeave
            || (!releaseMoveInstant && ctx.IsRepeatBurstWindow && ctx.EmboldenLeftMs == 0 && ctx.EmboldenCdMs <= accelHoldMs)
            || ctx.HoldDungeonBurst
            || ctx.Level < AccelerationLevel
            || ctx.Accel
            || ctx.Swift
            || ctx.DualcastPending
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Acceleration.Key, 1_500)
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Swiftcast.Key, 1_500)
            || RedMagePolicy.HasStatus(ctx.Frame, GrandImpactReadyStatus)
            || ctx.Dualcast
            || RedMagePolicy.TryFindRaiseTarget(in ctx, out _)
            || !ctx.ReadySelf(Acceleration))
        {
            return ResolverResult.NoDecision;
        }

        var hasReadyInstantForMovement = ctx.Moving && HasReadyInstantForMovement(in ctx);
        if (hasReadyInstantForMovement)
            return ResolverResult.NoDecision;

        var nextGcdEntersMelee = IsNextGcdEnteringMelee(in ctx);
        var needProc = !RedMagePolicy.HasStatus(ctx.Frame, VerfireReadyStatus)
            && !RedMagePolicy.HasStatus(ctx.Frame, VerstoneReadyStatus);
        var safeBeforeDowntime = ctx.NextDowntimeInMs <= 0 || ctx.NextDowntimeInMs > 16_000;
        var aoe2 = ctx.CircleHits >= 2 && !ctx.InCombo && ctx.Swordplay == 0 && !nextGcdEntersMelee;
        var capSoon = WillCap(ctx.Frame, Acceleration, (long)Math.Round(tune.AccelCapGuardMs));
        var spareCharge = FrameQuery.Action(ctx.Frame, Acceleration.Key) is { CurrentCharges: >= 2 };
        var preDowntime = ctx.NextDowntimeInMs is > 5_500 and <= 10_000 && !ctx.InCombo && !nextGcdEntersMelee;

        // 超距等待期间跑向目标不消耗促进：下一发是连击战技而非读条魔法，等待中交出只会浪费充能。
        if ((ctx.Moving && !ctx.HoldMeleeComboForRange)
            || (safeBeforeDowntime && (ctx.InBurst || aoe2
                || capSoon
                || (spareCharge && (needProc || ctx.AoeSpell))))
            || preDowntime)
        {
            return SelfAbility(Acceleration, allowIdle: ctx.Moving);
        }

        return ResolverResult.NoDecision;
    }

    // 6a. 交剑：爆发期/停手前倾泻，平时保留一层防溢出；原地释放不受移动禁用位移影响。
    private static ResolverResult EngagementRule(in RedMageContext ctx)
    {
        if (!CanEvaluateLateOgcd(in ctx))
            return ResolverResult.NoDecision;

        var canEngage = ctx.AutoEngage
            && ctx.Level >= EngagementLevel
            && ctx.ReadyOnTarget(Engagement)
            && RedMagePolicy.CanSpendCharge(ctx.Frame, Engagement, ctx.ReserveDisplace)
            && ctx.CanReach(Engagement, MeleeRange);

        var bufferMs = (long)Math.Round(RedMageTuning.Active.ChargeOvercapBufferMs);
        return canEngage && (ctx.InBurst || ctx.DowntimeImminent || WillCap(ctx.Frame, Engagement, bufferMs))
            ? Strike(Engagement)
            : ResolverResult.NoDecision;
    }

    // 6b. 移转：移动中默认锁住带强制位移的后跳；开启且安全时在爆发期或防溢出窗口释放。
    private static ResolverResult DisplacementRule(in RedMageContext ctx)
    {
        if (!CanEvaluateLateOgcd(in ctx))
            return ResolverResult.NoDecision;

        var blockMovementDisplacement = ctx.Moving && ctx.HoldDisplacementWhileMoving;
        var safeBackdash = ctx.Frame.WorldHints.IsBackdashSafe != false
            && ctx.Frame.WorldHints.ImminentSpecialMode != WorldSpecialMode.NoMovement;

        var bufferMs = (long)Math.Round(RedMageTuning.Active.ChargeOvercapBufferMs);
        return ctx.AutoDisplace
            && !blockMovementDisplacement
            && safeBackdash
            && ctx.ReadyOnTarget(Displacement)
            && RedMagePolicy.CanSpendCharge(ctx.Frame, Displacement, ctx.ReserveDisplace)
            && ctx.CanReach(Displacement, DisplacementRange)
            && (ctx.InBurst || ctx.DowntimeImminent || WillCap(ctx.Frame, Displacement, bufferMs))
            ? Strike(Displacement)
            : ResolverResult.NoDecision;
    }

    // 6c. 短兵相接：移动中默认锁住带强制位移的突进；开启且安全时在爆发期或防溢出窗口释放。
    private static ResolverResult CorpsACorpsRule(in RedMageContext ctx)
    {
        if (!CanEvaluateLateOgcd(in ctx))
            return ResolverResult.NoDecision;

        var blockMovementDisplacement = ctx.Moving && ctx.HoldDisplacementWhileMoving;
        var safeDash = ctx.Frame.WorldHints.IsDashSafe != false
            && ctx.Frame.WorldHints.ImminentSpecialMode != WorldSpecialMode.NoMovement;

        var canCorps = ctx.AutoCorps
            && !blockMovementDisplacement
            && safeDash
            && DamageDashRangeGuard.Allows(ctx.Frame,
                ctx.HasAttackTarget ? FrameQuery.HitboxDistanceYalms(ctx.Frame.Player, ctx.Target) : null)
            && ctx.Level >= CorpsACorpsLevel
            && ctx.ReadyOnTarget(CorpsACorps)
            && RedMagePolicy.CanSpendCharge(ctx.Frame, CorpsACorps, ctx.ReserveCorps)
            && ctx.CanReach(CorpsACorps, SpellRange);

        var bufferMs = (long)Math.Round(RedMageTuning.Active.ChargeOvercapBufferMs);
        return canCorps && (ctx.InBurst || ctx.DowntimeImminent || WillCap(ctx.Frame, CorpsACorps, bufferMs))
            ? Strike(CorpsACorps)
            : ResolverResult.NoDecision;
    }

    // 7. 即刻咏唱：移动救场或将 360p 激荡转化为 440p 赤暴雷/赤暴风（站定前瞻下一发确需读条才释放）。
    private static ResolverResult SwiftcastRule(in RedMageContext ctx)
    {
        if (!CanEvaluateLateOgcd(in ctx))
            return ResolverResult.NoDecision;

        ref readonly var tune = ref RedMageTuning.Active;
        var accelHoldMs = (long)Math.Round(tune.AccelEmboldenHoldMs);
        var releaseMoveInstant = RedMageMicroRollout.ShouldReleaseMoveInstant(in ctx);
        if ((!releaseMoveInstant && ctx.IsRepeatBurstWindow && (ctx.EmboldenLeftMs > 0 || ctx.EmboldenCdMs <= accelHoldMs))
            || ctx.DyingDungeonTrash
            || ctx.Level < SwiftcastLevel
            || ctx.Dualcast
            || ctx.Accel
            || ctx.DualcastPending
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Swiftcast.Key, 1_500)
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Acceleration.Key, 1_500)
            || RedMagePolicy.HasStatus(ctx.Frame, GrandImpactReadyStatus)
            || ctx.ManaStacks >= ManaStacksCap
            || ctx.Combo != 0
            || ctx.Swift
            || !ctx.ReadySelf(Swiftcast))
        {
            return ResolverResult.NoDecision;
        }

        if (ctx.Moving && HasReadyInstantForMovement(in ctx))
            return ResolverResult.NoDecision;

        var nextGcdNeedsCast = true;
        var nextGcdIsJolt = false;
        if (!ctx.Moving)
        {
            var nextGcd = ForecastNextGcd(in ctx, GcdEvalMode.ForecastUnconstrained);
            nextGcdNeedsCast = !IsForecastGcdInstant(ctx.Frame, in nextGcd);
            nextGcdIsJolt = nextGcd.Outcome == ResolverOutcome.Execute
                && (nextGcd.Intent.ActionKey == JoltIII.Key
                    || nextGcd.Intent.ActionKey == JoltII.Key
                    || nextGcd.Intent.ActionKey == Jolt.Key);
        }

        var minEmboldenCdMs = (long)Math.Round(tune.SwiftUpgradeJoltMinEmboldenCdMs);
        var safeUpgradeJolt = nextGcdIsJolt
            && !ctx.HoldDungeonBurst
            && !ctx.DowntimeImminent
            && !IsNextGcdEnteringMelee(in ctx)
            && Math.Max(ctx.WhiteMana, ctx.BlackMana) <= 92
            && (ctx.EmboldenCdMs > minEmboldenCdMs || ctx.Level < EmboldenLevel);

        var windowRemMs = RedMageMicroRollout.EffectiveActiveWindowMs(in ctx);
        var gcdRemMs = Math.Max(0L, ctx.Frame.ExecutionWindow.GcdRemainingMs ?? 0L);
        var effectiveRemMs = windowRemMs < int.MaxValue ? windowRemMs - gcdRemMs : long.MaxValue;
        var windowEndCastRescue = !ctx.Moving
            && nextGcdNeedsCast
            && effectiveRemMs > 150
            && effectiveRemMs <= JoltCastMs + 150;

        if (ctx.Moving
            || windowEndCastRescue
            || (nextGcdNeedsCast && (ctx.InBurst || safeUpgradeJolt || (!ctx.TrackerSnapshot.CountdownPull && !ctx.Sustained && ctx.Level < FlecheLevel && ctx.EmboldenCdMs > 40_000))))
        {
            return SelfAbility(Swiftcast, allowIdle: ctx.Moving || windowEndCastRescue);
        }

        return ResolverResult.NoDecision;
    }

    private static bool CanEvaluateLateOgcd(in RedMageContext ctx) =>
        !ctx.SecondBladeEmboldenHold && !ctx.HoldForPairedManafication && !ctx.HoldForImminentShortCd;

    private static bool IsReserveThirdBladeDoubleWeave(in RedMageContext ctx) =>
        ctx.IsRepeatBurstWindow && ctx.ThirdBlade && (ctx.EmboldenLeftMs > 0 || ctx.EmboldenCdMs == 0) && ctx.Swordplay == 0;

    private static ResolverResult ForecastNextGcd(in RedMageContext ctx, GcdEvalMode mode) =>
        ctx.Policy.ForecastGcd(
            ctx.Frame,
            mode,
            ctx.AimedAt,
            ctx.CircleHitsInput,
            ctx.ConeHitsInput,
            ctx.CallbackContext);

    private static bool HasReadyInstantForMovement(in RedMageContext ctx) =>
        ForecastNextGcd(in ctx, GcdEvalMode.ForecastLosslessInstant).Outcome == ResolverOutcome.Execute;

    private static bool IsNextGcdEnteringMelee(in RedMageContext ctx)
    {
        var nextGcd = ForecastNextGcd(in ctx, GcdEvalMode.ForecastUnconstrained);
        return nextGcd.Outcome == ResolverOutcome.Execute
            && (nextGcd.Intent.ActionKey == EnchantedRiposte.Key
                || nextGcd.Intent.ActionKey == RangedRiposte.Key
                || nextGcd.Intent.ActionKey == EnchantedMoulinet.Key);
    }

    private static bool NeedsInstantWindow(ICombatFrame frame, byte level)
    {
        var window = frame.ExecutionWindow;
        var left = window.GcdRemainingMs ?? 0;
        var lockMs = Math.Max(600L, window.WeaveLockBudgetMs ?? 600);
        var weaveClose = lockMs + (window.EstimatedLatencyMs ?? 0) + (window.SafetyMarginMs ?? 0);
        if (left < weaveClose || frame.Player.IsCasting == true)
            return false;

        var gcd = Math.Clamp(window.GcdDurationMs ?? 2500, 1500L, 2500L);
        var nextWeave = left + gcd + lockMs;

        var driftMs = (long)Math.Round(RedMageTuning.Active.WeaveShiftDriftMs);
        static bool WouldDrift(ICombatFrame f, long l, long wClose, long nWeave, long minDriftMs, ActionCatalogEntry action) =>
            FrameQuery.Action(f, action.Key) is { IsUnlocked: true, CooldownRemainingMs: > 0 and var cd }
            && cd > l - wClose && nWeave - cd > minDriftMs;

        return (level >= FlecheLevel && WouldDrift(frame, left, weaveClose, nextWeave, driftMs, Fleche))
            || (level >= ContreSixteLevel && WouldDrift(frame, left, weaveClose, nextWeave, driftMs, ContreSixte));
    }

    private static bool IsForecastGcdInstant(ICombatFrame frame, in ResolverResult nextGcd)
    {
        if (nextGcd.Outcome != ResolverOutcome.Execute)
            return true;

        var key = nextGcd.Intent.ActionKey;
        if (FrameQuery.Action(frame, key)?.CastTimeMs is { } castMs)
            return castMs <= 0;

        return key == GrandImpact.Key
            || key == EnchantedRiposte.Key || key == RangedRiposte.Key || key == Riposte.Key
            || key == EnchantedZwerchhau.Key || key == RangedZwerchhau.Key || key == Zwerchhau.Key
            || key == EnchantedRedoublement.Key || key == RangedRedoublement.Key || key == Redoublement.Key
            || key == EnchantedMoulinet.Key || key == EnchantedMoulinetDeux.Key || key == EnchantedMoulinetTrois.Key || key == Moulinet.Key
            || key == Verflare.Key || key == Verholy.Key || key == Scorch.Key || key == Resolution.Key
            || key == EnchantedReprise.Key || key == Reprise.Key;
    }

    private static bool WillCap(ICombatFrame frame, ActionCatalogEntry action, long withinMs) =>
        FrameQuery.Action(frame, action.Key) is
        {
            CurrentCharges: { } current,
            MaximumCharges: { } maximum,
            NextChargeRemainingMs: var nextMs
        }
        && (current >= maximum || (current == maximum - 1 && nextMs <= withinMs));

    private static ResolverResult SelfAbility(ActionCatalogEntry action, bool allowIdle = false) =>
        ResolverResult.Execute(IntentBuild.Ogcd(action.Key, target: ActionTarget.Self).Intent with { OgcdWeavePolicy = allowIdle ? OgcdWeavePolicy.AllowIdle : OgcdWeavePolicy.Standard });

    private static ResolverResult Strike(ActionCatalogEntry action) => IntentBuild.Ogcd(action.Key);
}
