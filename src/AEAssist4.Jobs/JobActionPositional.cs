using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Dragoon;
using AEAssist4.Jobs.Monk;
using AEAssist4.Jobs.Ninja;
using AEAssist4.Jobs.Reaper;
using AEAssist4.Jobs.Samurai;
using AEAssist4.Jobs.Viper;

namespace AEAssist4.Jobs;

/// <summary>六近战职业技能的纯静态身位事实映射（0=无, 1=背, 2=侧, 3=正）。</summary>
public static class JobActionPositional
{
    /// <summary>无身位要求。</summary>
    public const byte None = 0;
    /// <summary>背面身位。</summary>
    public const byte Rear = 1;
    /// <summary>侧面身位。</summary>
    public const byte Flank = 2;
    /// <summary>正面身位。</summary>
    public const byte Front = 3;

    private const float QuarterPi = MathF.PI * 0.25f;
    private const float ThreeQuarterPi = MathF.PI * 0.75f;

    /// <summary>近战共通技能“真北”的动作 ID。</summary>
    public const uint TrueNorthActionId = 7546;
    /// <summary>近战共通状态“真北”的状态 ID。</summary>
    public const uint TrueNorthStatusId = 1250;
    /// <summary>近战共通技能“真北”的习得等级。</summary>
    public const byte TrueNorthLevel = 50;
    /// <summary>自动真北默认末段插槽窗口兜底值（毫秒）：仅在宿主未提供动画锁预算时回退使用。</summary>
    public const long DefaultTrueNorthWeaveWindowMs = 950;
    /// <summary>自动真北在宿主最晚可行插槽之上预留的缓冲余量（毫秒）。</summary>
    public const long DefaultTrueNorthWeaveMarginMs = 100;
    /// <summary>自动真北默认防抖窗口（毫秒）：防止高延迟下服务端状态未落地前连交第二层充能。</summary>
    public const long DefaultTrueNorthDebounceMs = 1_500;
    /// <summary>距离停手低于该阈值（毫秒）时不开启自动真北，避免浪费充能。</summary>
    public const long DefaultTrueNorthMinDowntimeMs = 1_500;

    /// <summary>
    /// 计算玩家相对目标面向所在的 FF14 身位扇区：
    /// 正面 <c>[0°, 45°]</c> → <see cref="Front"/>，
    /// 背面 <c>[135°, 180°]</c> → <see cref="Rear"/>，
    /// 侧面 <c>(45°, 135°)</c> → <see cref="Flank"/>；
    /// 坐标或面向不可用、与圆心重合或含非有限值时返回 <see cref="None"/>。
    /// </summary>
    public static byte EvaluatePlayerSector(in PlayerSnapshot player, in EntitySnapshot target)
    {
        if (player.PositionYalms is not { } playerPos
            || target.PositionYalms is not { } targetPos
            || target.FacingRadians is not { } targetFacing
            || !Geometry.TryBearing(targetPos, playerPos, out var bearingFromTarget)
            || !Geometry.TryShortestTurn(targetFacing, bearingFromTarget, out var delta))
        {
            return None;
        }

        var absDelta = MathF.Abs(delta);
        if (absDelta >= ThreeQuarterPi)
            return Rear;
        if (absDelta <= QuarterPi)
            return Front;
        return Flank;
    }

    /// <summary>
    /// 判断玩家当前几何站位是否未满足下一发战技所需身位；
    /// 对全向目标、无身位技能或几何不可用场景保守返回 <c>false</c>。
    /// </summary>
    public static bool NeedsTrueNorth(in PlayerSnapshot player, in EntitySnapshot target, byte requiredPositional)
    {
        if (requiredPositional is not (Rear or Flank)
            || target.IsOmnidirectional == true)
        {
            return false;
        }

        var currentSector = EvaluatePlayerSector(in player, in target);
        return currentSector != None && currentSector != requiredPositional;
    }

    /// <summary>
    /// 按当前帧动画锁预算、估计延迟与安全余量动态计算自动真北的最晚触发窗口（毫秒），零堆分配。
    /// 宿主未提供有效预算时回退到 <see cref="DefaultTrueNorthWeaveWindowMs"/>。
    /// </summary>
    public static long ComputeTrueNorthWeaveWindowMs(
        in ExecutionWindow window,
        long weaveMarginMs = DefaultTrueNorthWeaveMarginMs)
    {
        if (window.WeaveLockBudgetMs is not > 0)
            return DefaultTrueNorthWeaveWindowMs;

        return window.WeaveLockBudgetMs.Value
            + Math.Max(0L, window.EstimatedLatencyMs.GetValueOrDefault())
            + Math.Max(0L, window.SafetyMarginMs.GetValueOrDefault())
            + Math.Max(0L, weaveMarginMs);
    }

    /// <summary>将近战技能 ID 映射为身位要求常量（未命中或 0 返回 <see cref="None"/>）。</summary>
    public static byte Of(uint actionId)
    {
        if (actionId == 0)
            return None;

        if (actionId == MonkJobFacts.DemolishId
            || actionId == DragoonJobFacts.ChaosThrustId
            || actionId == DragoonJobFacts.ChaoticSpringId
            || actionId == DragoonJobFacts.WheelingThrustId
            || actionId == NinjaActions.AeolianEdge.CanonicalId
            || actionId == NinjaActions.TrickAttack.CanonicalId
            || actionId == SamuraiActions.Gekko.CanonicalId
            || actionId == ReaperJobFacts.GallowsId
            || actionId == ReaperJobFacts.ExecutionersGallowsId
            || actionId == ViperActions.HindstingStrike.CanonicalId
            || actionId == ViperActions.HindsbaneFang.CanonicalId
            || actionId == ViperActions.SwiftskinsCoil.CanonicalId)
        {
            return Rear;
        }

        if (actionId == MonkJobFacts.SnapPunchId
            || actionId == MonkJobFacts.PouncingCoeurlId
            || actionId == DragoonJobFacts.FangAndClawId
            || actionId == NinjaActions.ArmorCrush.CanonicalId
            || actionId == SamuraiActions.Kasha.CanonicalId
            || actionId == ReaperJobFacts.GibbetId
            || actionId == ReaperJobFacts.ExecutionersGibbetId
            || actionId == ViperActions.FlankstingStrike.CanonicalId
            || actionId == ViperActions.FlanksbaneFang.CanonicalId
            || actionId == ViperActions.HuntersCoil.CanonicalId)
        {
            return Flank;
        }

        return None;
    }

    /// <summary>
    /// 返回近战身位技能未命中身位时的威力损失（7.x 基准口径）；无身位要求的技能返回 0。
    /// 各职业技能表以命中身位后的威力为基准，模拟世界启用身位结算时从此值扣减。
    /// </summary>
    public static float MissedPotencyPenalty(uint actionId)
    {
        if (actionId == 0)
            return 0f;

        if (actionId == MonkJobFacts.DemolishId
            || actionId == MonkJobFacts.SnapPunchId
            || actionId == MonkJobFacts.PouncingCoeurlId
            || actionId == NinjaActions.AeolianEdge.CanonicalId
            || actionId == NinjaActions.ArmorCrush.CanonicalId
            || actionId == ReaperJobFacts.GibbetId
            || actionId == ReaperJobFacts.GallowsId
            || actionId == ReaperJobFacts.ExecutionersGibbetId
            || actionId == ReaperJobFacts.ExecutionersGallowsId
            || actionId == ViperActions.FlankstingStrike.CanonicalId
            || actionId == ViperActions.FlanksbaneFang.CanonicalId
            || actionId == ViperActions.HindstingStrike.CanonicalId
            || actionId == ViperActions.HindsbaneFang.CanonicalId)
        {
            return 60f;
        }

        if (actionId == SamuraiActions.Gekko.CanonicalId
            || actionId == SamuraiActions.Kasha.CanonicalId
            || actionId == ViperActions.HuntersCoil.CanonicalId
            || actionId == ViperActions.SwiftskinsCoil.CanonicalId)
        {
            return 50f;
        }

        if (actionId == DragoonJobFacts.ChaosThrustId
            || actionId == DragoonJobFacts.ChaoticSpringId
            || actionId == DragoonJobFacts.WheelingThrustId
            || actionId == DragoonJobFacts.FangAndClawId)
        {
            return 40f;
        }

        if (actionId == NinjaActions.TrickAttack.CanonicalId)
            return 100f;

        return 0f;
    }
}
