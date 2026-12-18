using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Reaper;
using static AEAssist4.Jobs.Reaper.ReaperActions;
using static AEAssist4.Jobs.Reaper.ReaperJobFacts;

namespace AEAssist.ACR.ReaperAI;

/// <summary>120 秒爆发窗口的夜游魂衣策略模式。</summary>
internal enum ReaperBurstMode : byte
{
    /// <summary>默认自动模式：常规与 0-6 药窗保障 50 魂衣双附体，2-8 药窗自动攒 100 魂衣升级三附体。</summary>
    Auto = 0,
    /// <summary>仅双附体模式：常驻保底 50 魂衣，富余魂衣在奇数分钟倾泻。</summary>
    DoubleOnly = 1,
    /// <summary>强制三附体模式：下次爆发窗口攒满 100 魂衣（适合时间轴/阶段覆盖）。</summary>
    ForceTriple = 2,
    /// <summary>暴食工整轴模式：不提前进附体，优先与 60 秒暴食循环对齐。</summary>
    StandardGluttony = 3,
}

/// <summary>爆发药节奏方案（仅在开启力量爆发药开关时生效）。</summary>
internal enum ReaperPotionCadence : byte
{
    /// <summary>0-6 药节奏：开场起手与 6 分钟双附体药窗喝药（不强制攒 100 魂衣三附体）。</summary>
    Pot06 = 0,
    /// <summary>2-8 药节奏：跳过开场 45 秒，在 2 分钟与 8 分钟药窗规划三附体吃满 30 秒爆发药。</summary>
    Pot28 = 1,
}

/// <summary>开场起手神秘环对齐拍数。</summary>
internal enum ReaperOpenerArcaneTiming : byte
{
    /// <summary>1G 起手（死亡之影后立即开神秘环，接灵魂切割 + 暴食，兼容全队常规团辅对齐）。</summary>
    Gcd1 = 0,
    /// <summary>2G 起手（死亡之影 → 灵魂切割后开神秘环 + 暴食）。</summary>
    Gcd2 = 1,
    /// <summary>3G 起手（死亡之影 → 切割 → 灵魂切割后开神秘环 + 暴食）。</summary>
    Gcd3 = 2,
}

/// <summary>无强化绞决/缢杀增益时的首段身位偏好。</summary>
internal enum ReaperFirstPositional : byte
{
    /// <summary>按当前玩家几何站位智能选背/侧，减少无谓走位与真北消耗。</summary>
    Auto = 0,
    /// <summary>优先侧面（绞决）。</summary>
    Flank = 1,
    /// <summary>优先背面（缢杀）。</summary>
    Rear = 2,
}

/// <summary>收获月施放策略。</summary>
internal enum ReaperHarvestMoonMode : byte
{
    /// <summary>智能模式：爆发期非双/三附体核心锁窗、双目标顺劈、脱离近战、停手或终战时施放，绝不挤占附体核心窗。</summary>
    Smart = 0,
    /// <summary>远离/双目标优先模式：单体近战期保留至脱离近战、停手或终战。</summary>
    RangedAndCleave = 1,
    /// <summary>仅远离/停手/终战模式：严格保留给远离近战、停手前或终战收尾。</summary>
    RangedOnly = 2,
}

/// <summary>单帧解析后的钐镰客策略配置与魂衣数学预算结果（栈上值类型，零堆分配）。</summary>
internal readonly record struct ReaperBudgetPlan(
    ReaperBurstMode BurstMode,
    ReaperPotionCadence PotionCadence,
    ReaperOpenerArcaneTiming OpenerTiming,
    ReaperFirstPositional FirstPositional,
    ReaperHarvestMoonMode HarvestMoonMode,
    bool PotionEnabled,
    bool AutoEnshroud,
    bool AutoTrueNorth,
    bool DungeonSaveBurst,
    int DeathsDesignRefreshMs,
    long TimeToNextBurstMs,
    bool NextBurstPlansPotion,
    byte TargetShroudForBurst,
    bool CanAffordFillerEnshroud,
    bool ShouldHoldGluttonyForBurst,
    bool PreBurstEnshroudReady,
    bool ShouldDrinkPotionNow,
    bool TripleBurstActive);

/// <summary>
/// 7.58 钐镰客零分配魂衣数学预算引擎：结合相对爆发时钟、停手扣减、未来灵魂切割/暴食/连击产魂估算
/// 与爆发药冷却，动态决策双/三附体进窗、奇数分钟填充附体、暴食让位与爆发药时机。
/// </summary>
internal static class ReaperBudget
{
    private const long EnshroudDurationMs = 8_500;
    private const long PreBurstLeadMs = 3_000;
    private const long PreBurstTripleLeadMs = 4_000;
    private const long TripleWindowMinRemainMs = 26_000;
    private const long DoubleWindowMinRemainMs = 18_000;
    private const long OpenerWindowEndMs = 45_000;
    private const long PotionReadyToleranceMs = 5_000;
    private const long MaxBoundedBurstHorizonMs = long.MaxValue - 60_000;
    private const int SafetyShroudMargin = 10;

    /// <summary>解析当前帧的策略配置并计算精确的魂衣预算与双/三附体进窗信号。</summary>
    public static ReaperBudgetPlan Evaluate(
        ICombatFrame frame,
        ICallbackContext? context,
        byte level,
        in ReaperGauge gauge,
        in BurstRelativeClock burstClock,
        long combatElapsedMs,
        long arcaneCircleCd,
        long arcaneCircleLeft,
        long gluttonyCd,
        long ddRemaining,
        long nextAllowedBurst,
        long fightRemainingMs,
        long downtimeInMs,
        bool inBurst,
        bool fightEnding,
        bool downtimeSoon,
        bool timelineBurstHold,
        bool downtimeBurstHold,
        bool enshrouded,
        bool hasBloodsown,
        bool hasImmortalSacrifice,
        bool hasIdealHost,
        bool hasPerfectio)
    {
        var burstMode = ParseBurstMode(SettingQuery.ReadOptionOrDefault(context, ReaperSettings.BurstMode, ReaperSettings.BurstModeAuto));
        var potionCadence = ParsePotionCadence(SettingQuery.ReadOptionOrDefault(context, ReaperSettings.PotionCadence, ReaperSettings.PotionCadence06));
        var openerTiming = ParseOpenerTiming(SettingQuery.ReadOptionOrDefault(context, ReaperSettings.OpenerArcaneGcd, ReaperSettings.OpenerGcd1));
        var firstPositional = ParseFirstPositional(SettingQuery.ReadOptionOrDefault(context, ReaperSettings.FirstPositional, ReaperSettings.FirstPosAuto));
        var harvestMoonMode = ParseHarvestMoonMode(SettingQuery.ReadOptionOrDefault(context, ReaperSettings.HarvestMoonMode, ReaperSettings.HarvestMoonSmart));
        var potionEnabled = SettingQuery.ReadBoolOrDefault(context, ReaperSettings.Potion, false);
        var autoEnshroud = SettingQuery.ReadBoolOrDefault(context, ReaperSettings.AutoEnshroud, true);
        var autoTrueNorth = SettingQuery.ReadBoolOrDefault(context, ReaperSettings.AutoTrueNorth, true);
        var dungeonSaveBurst = SettingQuery.ReadBoolOrDefault(context, ReaperSettings.DungeonSaveBurst, true);
        var ddRefreshMs = Math.Clamp(SettingQuery.ReadIntOrDefault(context, ReaperSettings.DeathsDesignRefreshMs, 4_500), 2_000, 8_000);

        // 计算距离下一次有效 120s 爆发的时间（优先尊重时间轴允许窗，结合相对爆发时钟防止停手漂移）
        var timeToNextBurst = arcaneCircleCd;
        if (timelineBurstHold && nextAllowedBurst < long.MaxValue)
            timeToNextBurst = Math.Max(timeToNextBurst, nextAllowedBurst);
        else if (!inBurst && burstClock.HasObservedBurst && burstClock.UntilNextBurstStartMs > 0 && burstClock.UntilNextBurstStartMs < long.MaxValue)
            timeToNextBurst = Math.Max(timeToNextBurst, Math.Min(burstClock.UntilNextBurstStartMs, ArcaneCircleRecastMs));
        var hasBoundedNextBurst = timeToNextBurst is >= 0 and < MaxBoundedBurstHorizonMs;

        // 检查爆发药实时冷却：开启爆发药且采用 2-8 药节奏时，药水在下波爆发前转好则自动升级为 100 魂衣三附体药窗
        var potionState = FrameQuery.Action(frame, Potion.Key);
        var potionReadyNow = FrameQuery.ActionReady(frame, Potion.Key);
        var potionCdMs = potionState?.CooldownRemainingMs ?? (potionReadyNow ? 0 : long.MaxValue);
        var inOpenerWindow = combatElapsedMs < OpenerWindowEndMs;

        var nextBurstPlansPotion = false;
        if (potionEnabled && !frame.BurstDisabled && level >= PlentifulHarvestLevel && potionCdMs < long.MaxValue && hasBoundedNextBurst)
        {
            var isPastInitialOpener = !inOpenerWindow || arcaneCircleCd > 10_000;
            nextBurstPlansPotion = isPastInitialOpener && potionCdMs <= timeToNextBurst + PotionReadyToleranceMs;
        }

        // 计算下一波爆发的目标魂衣（0 / 50 / 100）
        byte targetShroud = 0;
        var hasTimeForDouble = hasBoundedNextBurst && fightRemainingMs > timeToNextBurst + DoubleWindowMinRemainMs;
        var hasTimeForTriple = hasBoundedNextBurst && fightRemainingMs > timeToNextBurst + TripleWindowMinRemainMs;

        if (!frame.BurstDisabled && !fightEnding && !downtimeSoon && level >= EnshroudLevel && hasTimeForDouble)
        {
            var autoTripleReady = potionCadence == ReaperPotionCadence.Pot28
                && nextBurstPlansPotion
                && hasTimeForTriple
                && downtimeInMs > timeToNextBurst + 30_000;
            targetShroud = burstMode switch
            {
                ReaperBurstMode.StandardGluttony => 0,
                ReaperBurstMode.ForceTriple when level >= PlentifulHarvestLevel && hasTimeForTriple => 100,
                ReaperBurstMode.Auto when autoTripleReady => 100,
                _ => 50,
            };
        }

        // 活跃三附体窗口：仅在刚开启神秘环且处于药窗或强制三附体模式时成立，用于在完人后立即打入第三发附体
        var recentlyCastArcaneCircle = arcaneCircleLeft > 0 || arcaneCircleCd is >= 92_000 and <= 120_000;
        var potionActiveLikely = potionEnabled
            && (potionCdMs is > 235_000 and <= 270_000
                || (FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, BurstPotionGuard.MedicatedStatusId) ?? 0) > 0);
        var tripleBurstActive = !frame.BurstDisabled
            && level >= PlentifulHarvestLevel
            && recentlyCastArcaneCircle
            && (burstMode == ReaperBurstMode.ForceTriple
                || (burstMode == ReaperBurstMode.Auto && potionCadence == ReaperPotionCadence.Pot28 && potionActiveLikely));

        // 魂衣数学预算：判断非爆发期能否在不破坏下波双/三附体的前提下安全打出一次 50 魂衣填充附体
        var canAffordFiller = EvaluateCanAffordFillerEnshroud(
            frame,
            level,
            in gauge,
            gluttonyCd,
            timeToNextBurst,
            downtimeInMs,
            fightRemainingMs,
            targetShroud,
            burstMode,
            fightEnding);

        // 暴食让位判断：仅在即将预进双/三附体且当前魂衣已足够（不依赖暴食 +20 魂衣凑门槛）时暂缓暴食
        var needGluttonyForShroud = gauge.Shroud < targetShroud && gauge.Shroud + 20 >= targetShroud;
        var shouldHoldGluttonyForBurst = !frame.BurstDisabled
            && !inBurst
            && !fightEnding
            && !needGluttonyForShroud
            && burstMode != ReaperBurstMode.StandardGluttony
            && timeToNextBurst <= 4_500
            && gauge.Shroud >= ShroudCost
            && gauge.Soul < SoulCap;

        // 双/三附体提前进第一附体窗口（允许在时间轴允许窗开启前 3.5–4.0s 提前进入第一附体，使团契/大丰收/二附体/完人全落团辅窗）
        var burstWaitMs = timelineBurstHold && nextAllowedBurst < long.MaxValue
            ? Math.Max(arcaneCircleCd, nextAllowedBurst)
            : arcaneCircleCd;
        var preLeadMs = (targetShroud >= 100 || fightRemainingMs <= 35_000)
            ? PreBurstTripleLeadMs
            : PreBurstLeadMs;
        var minDdForPreEnshroud = targetShroud >= 100 ? 15_000 : 10_000;
        var preBurstEnshroudReady = burstMode != ReaperBurstMode.StandardGluttony
            && !frame.BurstDisabled
            && !downtimeBurstHold
            && downtimeInMs > 15_000
            && !enshrouded
            && !hasBloodsown
            && !hasImmortalSacrifice
            && !hasIdealHost
            && !hasPerfectio
            && gauge.Shroud >= ShroudCost
            && burstWaitMs is > 0 and <= PreBurstTripleLeadMs
            && burstWaitMs <= preLeadMs
            && ddRemaining >= minDdForPreEnshroud;

        var shouldDrinkPotionNow = EvaluateShouldDrinkPotion(
            frame,
            potionEnabled,
            potionCadence,
            potionReadyNow,
            combatElapsedMs,
            timeToNextBurst,
            arcaneCircleCd,
            arcaneCircleLeft,
            ddRemaining,
            inBurst,
            timelineBurstHold,
            downtimeBurstHold,
            enshrouded,
            gauge.Shroud,
            gauge.LemureShroud,
            hasIdealHost,
            hasImmortalSacrifice,
            targetShroud);

        return new ReaperBudgetPlan(
            burstMode,
            potionCadence,
            openerTiming,
            firstPositional,
            harvestMoonMode,
            potionEnabled,
            autoEnshroud,
            autoTrueNorth,
            dungeonSaveBurst,
            ddRefreshMs,
            timeToNextBurst,
            nextBurstPlansPotion,
            targetShroud,
            canAffordFiller,
            shouldHoldGluttonyForBurst,
            preBurstEnshroudReady,
            shouldDrinkPotionNow,
            tripleBurstActive);
    }

    private static bool EvaluateCanAffordFillerEnshroud(
        ICombatFrame frame,
        byte level,
        in ReaperGauge gauge,
        long gluttonyCd,
        long timeToNextBurst,
        long downtimeInMs,
        long fightRemainingMs,
        byte targetShroud,
        ReaperBurstMode burstMode,
        bool fightEnding)
    {
        if (gauge.Shroud < ShroudCost)
            return false;

        // 终战收尾：至少留足 1.6s 打出收割 + 祭牲（700 威力）或团契（1100 威力）再开魂衣
        if (fightEnding)
            return fightRemainingMs >= 1_600;

        // 停手前 < 8.5s 严禁新开常规填充附体（不足以打满 4 收割 + 团契；魂衣数值停手不衰减，留到复工进爆发收益更高）
        if (downtimeInMs is > 0 and < EnshroudDurationMs)
            return false;

        // 防溢出保底：
        // - 距离三附体窗 <= 22s 且正在蓄 100 魂衣时不提前倾泻，但更早阶段若即将因满魂衣卡死暴食/隐匿挥割则允许倾泻再重建；
        // - 距离 50 魂衣双附体窗 <= 28s 时，仅在满 100 或 >= 90 且持有 >= 50 灵魂可立即补回时倾泻。
        var holdingTriplePool = targetShroud >= 100 && timeToNextBurst <= 22_000;
        var nearDoubleBurst = targetShroud == 50 && timeToNextBurst <= 28_000;
        if (!holdingTriplePool)
        {
            if (targetShroud >= 100)
            {
                if (gauge.Shroud >= 90 && (gauge.Soul >= 80 || (level >= GluttonyLevel && !frame.AoeDisabled && gluttonyCd <= 5_000)))
                    return true;
            }
            else if (nearDoubleBurst)
            {
                if (gauge.Shroud >= 100 || (gauge.Shroud >= 90 && gauge.Soul >= SoulCost))
                    return true;
            }
            else if (gauge.Shroud >= 90 || (gauge.Shroud >= 80 && gauge.Soul >= 80))
            {
                return true;
            }
        }

        // 暴食工整轴：不抢双附体，只需避开神秘环前 10s 与即将就绪的暴食
        if (burstMode == ReaperBurstMode.StandardGluttony)
        {
            if (timeToNextBurst <= 10_000)
                return false;
            if (level >= GluttonyLevel && !frame.AoeDisabled && gluttonyCd <= EnshroudDurationMs)
                return false;
            return true;
        }

        // 目标 0 魂衣（禁用爆发、尚未解锁神秘环或战斗剩余不足以进入下波爆发）：避开即将就绪的暴食后直接打
        if (targetShroud == 0 || timeToNextBurst < 0 || timeToNextBurst >= MaxBoundedBurstHorizonMs)
            return !(level >= GluttonyLevel && !frame.AoeDisabled && gluttonyCd <= 6_000);

        // 目标 50/100 魂衣（双/三附体）：先保护即将转好的奇数分钟暴食不被 8.5s 附体拖歪
        if (level >= GluttonyLevel && !frame.AoeDisabled && gluttonyCd <= EnshroudDurationMs)
            return false;

        // 50 魂衣双附体目标下，距下波爆发超过 46s 且其间无已知停手时，常规连击 + 灵魂切割 + 下轮暴食足以重建 50 魂衣，直接打出奇数分钟填充附体；
        // 若其间存在已知停手（downtimeInMs <= timeToNextBurst），则继续走下方扣减停手后的精确数学预算。
        if (targetShroud == ShroudCost && timeToNextBurst > 46_000 && downtimeInMs > timeToNextBurst)
            return true;

        // 扣除提前进窗与本次填充附体自身耗时（8.5s）后的可产魂时长；
        // 注意：本次 8.5s 附体与停手期间灵魂切割（30s）与暴食（60s）冷却照常恢复，仅常规连击产魂扣除附体与停手时长。
        var soulRecoveryMs = timeToNextBurst - 3_500;
        var remainingWorkMs = soulRecoveryMs - EnshroudDurationMs;
        if (remainingWorkMs <= 8_000)
            return false;

        var soulState = FrameQuery.Action(frame, SoulSlice.Key);
        var currentSoulCharges = (int)(soulState?.CurrentCharges ?? 0);
        var maxSoulCharges = (int)(soulState?.MaximumCharges ?? (level >= SoulMasteryLevel ? 2 : 1));
        var isAtChargeCap = currentSoulCharges >= maxSoulCharges && maxSoulCharges > 0;
        var effectiveNextChargeMs = isAtChargeCap
            ? EnshroudDurationMs + SoulActionRecastMs
            : Math.Max(0L, soulState?.NextChargeRemainingMs ?? SoulActionRecastMs);
        var extraCharges = soulRecoveryMs > effectiveNextChargeMs
            ? (int)Math.Min(4L, 1L + (soulRecoveryMs - effectiveNextChargeMs) / SoulActionRecastMs)
            : 0;
        var futureSoulSlices = Math.Min(4, currentSoulCharges + extraCharges);

        var comboWorkMs = downtimeInMs is > 0 and < long.MaxValue && downtimeInMs < timeToNextBurst
            ? Math.Max(0L, remainingWorkMs - 8_000)
            : remainingWorkMs;
        var conservativeComboSoul = (int)Math.Min(100L, comboWorkMs / 4_000) * ComboSoulGain;
        var totalProjectedSoul = gauge.Soul + futureSoulSlices * SoulActionGain + conservativeComboSoul;
        var soulSpends = totalProjectedSoul / SoulCost;

        var futureGluttonies = 0;
        var gluttonyHorizon = targetShroud >= 100 ? timeToNextBurst - 8_000 : timeToNextBurst - 3_500;
        if (level >= GluttonyLevel && !frame.AoeDisabled && gluttonyCd >= 0 && gluttonyCd < gluttonyHorizon)
        {
            var rawGluttonies = 1L + (gluttonyHorizon - gluttonyCd) / GluttonyRecastMs;
            futureGluttonies = (int)Math.Min(rawGluttonies, soulSpends);
        }

        var projectedShroudGain = soulSpends * ShroudGain + futureGluttonies * ShroudGain;
        var projectedShroudAtBurst = (gauge.Shroud - ShroudCost) + projectedShroudGain;
        var margin = targetShroud >= 100 ? SafetyShroudMargin : 0;
        return projectedShroudAtBurst >= targetShroud + margin;
    }

    private static bool EvaluateShouldDrinkPotion(
        ICombatFrame frame,
        bool potionEnabled,
        ReaperPotionCadence potionCadence,
        bool potionReadyNow,
        long combatElapsedMs,
        long timeToNextBurst,
        long arcaneCircleCd,
        long arcaneCircleLeft,
        long ddRemaining,
        bool inBurst,
        bool timelineBurstHold,
        bool downtimeBurstHold,
        bool enshrouded,
        byte shroud,
        byte lemureShroud,
        bool hasIdealHost,
        bool hasImmortalSacrifice,
        byte targetShroud)
    {
        if (!potionEnabled || frame.BurstDisabled || !potionReadyNow || downtimeBurstHold)
            return false;

        // 2-8 药节奏：跳过开场 45 秒，保留给 2:00 / 8:00 三附体爆发窗
        if (potionCadence == ReaperPotionCadence.Pot28 && combatElapsedMs < OpenerWindowEndMs)
            return false;

        // 0-6 药节奏开场起手：死亡烙印就位且神秘环就绪/激活时喝药，覆盖完整起手爆发
        if (potionCadence == ReaperPotionCadence.Pot06
            && combatElapsedMs < 8_000
            && !timelineBurstHold
            && (ddRemaining > 0 || arcaneCircleLeft > 0)
            && (arcaneCircleCd <= 5_000 || arcaneCircleLeft > 12_000))
        {
            return true;
        }

        // 双/三附体药窗：优先在进入第一发夜游魂附体前的 2.5s 常规 GCD 织入爆发药（30s 药效覆盖全部三附体 + 完人，且不挤占附体内 4 个唯四单插窗）；
        // 若已进入附体且尚未喝药，仅在神秘环激活且非收割首拍后作为兜底补喝。
        if (!enshrouded
            && (shroud >= ShroudCost || hasIdealHost)
            && ddRemaining >= 10_000
            && timeToNextBurst is >= 0 and <= 5_500)
        {
            return true;
        }

        if (targetShroud >= 100 || (enshrouded && shroud >= ShroudCost))
        {
            if (enshrouded && lemureShroud <= 4 && arcaneCircleLeft > 14_000)
                return true;
            if (!enshrouded && (arcaneCircleLeft > 12_000 || (inBurst && (hasIdealHost || hasImmortalSacrifice))))
                return true;
            return false;
        }

        // 常规双附体爆发窗兜底（神秘环高余量或大丰收/免费附体启动）
        if (!enshrouded
            && (arcaneCircleLeft > 12_000
                || (inBurst && (hasIdealHost || hasImmortalSacrifice))))
        {
            return true;
        }

        return false;
    }

    internal static ReaperBurstMode ParseBurstMode(string option) => option switch
    {
        ReaperSettings.BurstModeDouble => ReaperBurstMode.DoubleOnly,
        ReaperSettings.BurstModeTriple => ReaperBurstMode.ForceTriple,
        ReaperSettings.BurstModeStandard => ReaperBurstMode.StandardGluttony,
        _ => ReaperBurstMode.Auto,
    };

    internal static ReaperPotionCadence ParsePotionCadence(string option) => option switch
    {
        ReaperSettings.PotionCadence28 => ReaperPotionCadence.Pot28,
        _ => ReaperPotionCadence.Pot06,
    };

    internal static ReaperOpenerArcaneTiming ParseOpenerTiming(string option) => option switch
    {
        ReaperSettings.OpenerGcd2 => ReaperOpenerArcaneTiming.Gcd2,
        ReaperSettings.OpenerGcd3 => ReaperOpenerArcaneTiming.Gcd3,
        _ => ReaperOpenerArcaneTiming.Gcd1,
    };

    internal static ReaperFirstPositional ParseFirstPositional(string option) => option switch
    {
        ReaperSettings.FirstPosFlank => ReaperFirstPositional.Flank,
        ReaperSettings.FirstPosRear => ReaperFirstPositional.Rear,
        _ => ReaperFirstPositional.Auto,
    };

    internal static ReaperHarvestMoonMode ParseHarvestMoonMode(string option) => option switch
    {
        ReaperSettings.HarvestMoonRangedAndCleave => ReaperHarvestMoonMode.RangedAndCleave,
        ReaperSettings.HarvestMoonRangedOnly => ReaperHarvestMoonMode.RangedOnly,
        _ => ReaperHarvestMoonMode.Smart,
    };
}
