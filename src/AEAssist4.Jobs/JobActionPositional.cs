using System.Numerics;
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

    /// <summary>背/侧身位交界角（弧度，精确 ±135° = 3π/4）。</summary>
    public const float PositionalCornerAngleRad = 3f * MathF.PI / 4f;
    /// <summary>身位角点贴缝内缩安全余量（弧度，约 8° → 背面目标 ±143° / 侧面目标 ±127°）。</summary>
    public const float PositionalAngularInsetRad = 0.14f;

    /// <summary>近战共通技能“真北”的动作 ID。</summary>
    public const uint TrueNorthActionId = 7546;
    /// <summary>近战共通状态“真北”的状态 ID。</summary>
    public const uint TrueNorthStatusId = 1250;
    /// <summary>目标临时全向免除身位状态（“免除方向要求”）的状态 ID。</summary>
    public const uint OmnidirectionalStatusId = 3808;
    /// <summary>近战共通技能“真北”的习得等级。</summary>
    public const byte TrueNorthLevel = 50;
    /// <summary>真北单层充能冷却时长（毫秒，45 秒）。</summary>
    public const int TrueNorthRechargeMs = 45_000;
    /// <summary>真北增益持续时长（毫秒，10 秒）。</summary>
    public const int TrueNorthDurationMs = 10_000;
    /// <summary>真北最大充能层数。</summary>
    public const byte TrueNorthMaxCharges = 2;
    /// <summary>自动真北默认末段插槽窗口兜底值（毫秒）：仅在宿主未提供动画锁预算时回退使用。</summary>
    public const long DefaultTrueNorthWeaveWindowMs = 950;
    /// <summary>自动真北在宿主最晚可行插槽之上预留的缓冲余量（毫秒）。</summary>
    public const long DefaultTrueNorthWeaveMarginMs = 100;
    /// <summary>自动真北默认防抖窗口（毫秒）：防止高延迟下服务端状态未落地前连交第二层充能。</summary>
    public const long DefaultTrueNorthDebounceMs = 1_500;
    /// <summary>距离停手低于该阈值（毫秒）时不开启自动真北，避免浪费充能。</summary>
    public const long DefaultTrueNorthMinDowntimeMs = 1_500;
    /// <summary>玩家常规奔跑移速（雅尔姆/秒），用于无状态身位外推。</summary>
    public const float DefaultMovementSpeedYalmsPerSecond = 6.0f;
    /// <summary>距离目标圆心低于该阈值（雅尔姆）时跳过跑位外推，避免穿心翻转误触发。</summary>
    public const float MinExtrapolationCenterDistanceYalms = 1.0f;
    /// <summary>使用速度向量外推时的最小水平速度阈值（雅尔姆/秒）。</summary>
    public const float MinVelocityExtrapolationSpeedYalmsPerSecond = 0.5f;
    /// <summary>紧急真北救场窗下限（毫秒）：允许最多微卡约 0.2s GCD 以保住 ≥50 威力身位。</summary>
    public const long EmergencyTrueNorthMinGcdRemainingMs = 550;

    /// <summary>判断是否允许在 GCD 末段紧急救场窗（≤0.2s 微卡）补发真北：仅对单次漏身位惩罚 ≥50 威力的近战生效（排除龙骑 40 威力）。</summary>
    public static bool AllowsEmergencyTrueNorthClip(JobId? jobId) =>
        jobId is JobId.Monk or JobId.Ninja or JobId.Samurai or JobId.Reaper or JobId.Viper;

    /// <summary>判断单字节身位常量是否为有效的背/侧身位要求。</summary>
    public static bool IsPositionalSide(byte side) => side is Rear or Flank;

    /// <summary>判断目标是否为真全向单位（<c>BNpcBase.IsOmnidirectional</c> 或正持有状态 3808“免除方向要求”）。</summary>
    public static bool IsTargetOmnidirectional<TFrame>(in TFrame frame, in EntitySnapshot target) where TFrame : ICombatFrame =>
        target.IsOmnidirectional == true
        || (target.ObjectId != 0UL
            && FrameQuery.Status(in frame, target.ObjectId, OmnidirectionalStatusId) is { RemainingMs: null or > 0 });

    /// <summary>返回给定背/侧身位的对立身位（背↔侧）；其余输入返回 <see cref="None"/>。</summary>
    public static byte OppositePositionalSide(byte side) => side switch
    {
        Rear => Flank,
        Flank => Rear,
        _ => None,
    };

    /// <summary>将单字节身位常量（1=背, 2=侧, 3=正）映射为对应的 <see cref="PositionalSectorMask"/> 位掩码。</summary>
    public static PositionalSectorMask SectorToMask(byte side) =>
        PositionalSectorMaskExtensions.FromSide(side);

    /// <summary>判断扇区安全掩码是否满足给定单字节身位要求（侧面仅需左翼或右翼任一安全即成立）。</summary>
    public static bool ContainsSide(PositionalSectorMask mask, byte side) =>
        mask.ContainsSide(side);

    /// <summary>
    /// 计算玩家相对目标面向所在的细粒度身位扇区掩码（区分左翼 <see cref="PositionalSectorMask.LeftFlank"/> 与右翼 <see cref="PositionalSectorMask.RightFlank"/>）；
    /// 坐标或面向不可用、与圆心重合或含非有限值时返回 <see cref="PositionalSectorMask.None"/>。
    /// </summary>
    public static PositionalSectorMask EvaluatePlayerSectorMask(in PlayerSnapshot player, in EntitySnapshot target) =>
        player.PositionYalms is { } playerPos ? EvaluateSectorMaskAt(playerPos, in target) : PositionalSectorMask.None;

    /// <summary>
    /// 计算指定世界坐标相对目标面向所在的细粒度身位扇区掩码（区分左右侧翼）；
    /// 遵循游戏朝向约定 <c>(sin f, 0, cos f)</c>：正转角 (+45°..+135°) 为目标左翼，负转角 (-135°..-45°) 为目标右翼。
    /// </summary>
    public static PositionalSectorMask EvaluateSectorMaskAt(Vector3 playerPos, in EntitySnapshot target)
    {
        if (target.PositionYalms is not { } targetPos
            || target.FacingRadians is not { } targetFacing
            || !Geometry.TryBearing(targetPos, playerPos, out var bearingFromTarget)
            || !Geometry.TryShortestTurn(targetFacing, bearingFromTarget, out var delta))
        {
            return PositionalSectorMask.None;
        }

        var absDelta = MathF.Abs(delta);
        if (absDelta >= PositionalCornerAngleRad)
            return PositionalSectorMask.Rear;
        if (absDelta <= QuarterPi)
            return PositionalSectorMask.Front;
        return delta > 0f ? PositionalSectorMask.LeftFlank : PositionalSectorMask.RightFlank;
    }

    /// <summary>
    /// 计算玩家相对目标面向所在的 FF14 身位扇区：
    /// 正面 <c>[0°, 45°]</c> → <see cref="Front"/>，
    /// 背面 <c>[135°, 180°]</c> → <see cref="Rear"/>，
    /// 侧面 <c>(45°, 135°)</c> → <see cref="Flank"/>；
    /// 坐标或面向不可用、与圆心重合或含非有限值时返回 <see cref="None"/>。
    /// </summary>
    public static byte EvaluatePlayerSector(in PlayerSnapshot player, in EntitySnapshot target) =>
        player.PositionYalms is { } playerPos ? EvaluateSectorAt(playerPos, in target) : None;

    private static byte EvaluateSectorAt(Vector3 playerPos, in EntitySnapshot target)
    {
        if (target.PositionYalms is not { } targetPos
            || target.FacingRadians is not { } targetFacing
            || !Geometry.TryBearing(targetPos, playerPos, out var bearingFromTarget)
            || !Geometry.TryShortestTurn(targetFacing, bearingFromTarget, out var delta))
        {
            return None;
        }

        var absDelta = MathF.Abs(delta);
        if (absDelta >= PositionalCornerAngleRad)
            return Rear;
        if (absDelta <= QuarterPi)
            return Front;
        return Flank;
    }

    /// <summary>
    /// 判断玩家当前几何站位是否未满足下一发战技所需身位；
    /// 对全向目标、无身位技能或几何不可用场景保守返回 <c>false</c>。
    /// </summary>
    public static bool NeedsTrueNorth(in PlayerSnapshot player, in EntitySnapshot target, byte requiredPositional) =>
        NeedsTrueNorth(in player, in target, requiredPositional, default, 0L);

    /// <summary>
    /// 判断当前帧是否需要开启真北：除当前已站错身位外，补充迫近危险区预判与优先基于真实位移速度向量、缺失时回退面向的无状态跑位外推；
    /// 对全向目标、无身位技能或几何不可用场景保守返回 <c>false</c>。
    /// </summary>
    public static bool NeedsTrueNorth(
        in PlayerSnapshot player,
        in EntitySnapshot target,
        byte requiredPositional,
        in WorldHints worldHints,
        long gcdRemainingMs)
    {
        if (requiredPositional is not (Rear or Flank)
            || target.IsOmnidirectional == true
            || player.PositionYalms is not { } playerPos)
        {
            return false;
        }

        var currentSector = EvaluateSectorAt(playerPos, in target);
        if (currentSector == None)
            return false;

        if (currentSector != requiredPositional)
            return true;

        var clampedGcdMs = Math.Max(0L, gcdRemainingMs);
        if (worldHints.IsAvailable
            && worldHints.IsPositionSafe == false
            && worldHints.MaxCastTimeMs is { } maxCastMs
            && maxCastMs <= clampedGcdMs)
        {
            return true;
        }

        if (player.IsMoving == true
            && clampedGcdMs > 0
            && target.PositionYalms is { } targetPos)
        {
            var dx = playerPos.X - targetPos.X;
            var dz = playerPos.Z - targetPos.Z;
            if (dx * dx + dz * dz >= MinExtrapolationCenterDistanceYalms * MinExtrapolationCenterDistanceYalms)
            {
                var dtSec = clampedGcdMs / 1000f;
                Vector3? predictedPos = null;
                if (player.VelocityYalmsPerSecond is { } vel && float.IsFinite(vel.X) && float.IsFinite(vel.Z))
                {
                    if (vel.X * vel.X + vel.Z * vel.Z >= MinVelocityExtrapolationSpeedYalmsPerSecond * MinVelocityExtrapolationSpeedYalmsPerSecond)
                        predictedPos = new Vector3(playerPos.X + vel.X * dtSec, playerPos.Y, playerPos.Z + vel.Z * dtSec);
                }
                else if (player.FacingRadians is { } playerFacing && float.IsFinite(playerFacing))
                {
                    var travelYalms = DefaultMovementSpeedYalmsPerSecond * dtSec;
                    predictedPos = new Vector3(
                        playerPos.X + MathF.Sin(playerFacing) * travelYalms,
                        playerPos.Y,
                        playerPos.Z + MathF.Cos(playerFacing) * travelYalms);
                }

                if (predictedPos is { } nextPos)
                {
                    var predictedSector = EvaluateSectorAt(nextPos, in target);
                    if (predictedSector != None && predictedSector != requiredPositional)
                        return true;
                }
            }
        }

        return false;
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
