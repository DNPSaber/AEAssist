using System.Numerics;
using AEAssist4.Jobs;

namespace AEAssist4.Mechanics;

/// <summary>全职业战斗射程与输出画像类别。</summary>
public enum CombatRangeProfile : byte
{
    /// <summary>未指定战斗输出画像。</summary>
    None = 0,
    /// <summary>近战职业（贴近目标 hitbox + 3y 攻击环，并考虑身位与真北耦合）。</summary>
    Melee = 1,
    /// <summary>远程物理职业（保持攻击射程内并最小化无效移动）。</summary>
    Ranged = 2,
    /// <summary>法系/治疗读条职业（保射程、保读条滑步窗与空间驻留锚点）。</summary>
    Caster = 3
}

/// <summary>连续战斗输出价值场的分项代价明细（纯值类型，零堆分配，数值越低表示输出价值越高）。</summary>
public readonly struct CombatValueBreakdown
{
    /// <summary>最小移动代价项。</summary>
    public float MovementCost { get; init; }
    /// <summary>近战/远程攻击环超距损失项。</summary>
    public float AttackRangeCost { get; init; }
    /// <summary>身位扇区损失项（已耦合真北可用权重）。</summary>
    public float PositionalCost { get; init; }
    /// <summary>读条打断或空间驻留锚点/增益阵离开损失项。</summary>
    public float CastAndAnchorCost { get; init; }
    /// <summary>面向/定向格挡规避惩罚项。</summary>
    public float DirectionalParryCost { get; init; }
    /// <summary>Stage +1/+2 未来前瞻 Cost-to-Go 代价项。</summary>
    public float Stage1CostToGoCost { get; init; }
    /// <summary>服从零 DPS 损失原则的有界软边缘余量惩罚项。</summary>
    public float SoftMarginCost { get; init; }
    /// <summary>声明式阶段编排软预站位引力代价项（严格有界且低于断攻击环/断读条/驻留锚点惩罚）。</summary>
    public float SoftPrePositionCost { get; init; }
    /// <summary>额外附加惩罚项。</summary>
    public float ExtraCost { get; init; }

    /// <summary>综合输出损失总代价（越低越优）。</summary>
    public float TotalCost =>
        MovementCost + AttackRangeCost + PositionalCost + CastAndAnchorCost
        + DirectionalParryCost + Stage1CostToGoCost + SoftMarginCost + SoftPrePositionCost + ExtraCost;
}

/// <summary>
/// 连续全职业战斗输出价值场（纯值类型、零堆分配）：
/// 统一量化候选点的最小移动代价、近战（hitbox + 3y）/远程攻击环、耦合真北权重的身位扇区、
/// 读条与多槽并存 <see cref="SpatialValueZoneSet"/>（驻留锚点、友方增益阵、软预站位引力）、
/// 面向/定向格挡规避、Stage +1 Cost-to-Go 以及严格服从零 DPS 损失原则的软边缘余量。
/// </summary>
public readonly struct CombatValueField
{
    /// <summary>标准近战延伸射程（yalms）。</summary>
    public const float DefaultMeleeReachYalms = 3.0f;
    /// <summary>标准远程最大射程（yalms）。</summary>
    public const float DefaultRangedMaxRangeYalms = 25.0f;
    /// <summary>默认近战出环瞬时断档惩罚（远大于软余量上限，严守零 DPS 损失原则）。</summary>
    public const float DefaultMeleeOutOfRangeCliff = 14.0f;
    /// <summary>默认远程出环瞬时断档惩罚。</summary>
    public const float DefaultRangedOutOfRangeCliff = 10.0f;
    /// <summary>默认读条被打断惩罚（远大于软余量上限）。</summary>
    public const float DefaultCastInterruptPenalty = 22.0f;
    /// <summary>默认软边缘余量上限（严格小于断近战/断读条惩罚，绝不为额外安全余量牺牲 DPS）。</summary>
    public const float DefaultMaxSoftMarginPenalty = 1.5f;
    /// <summary>默认软预站位最大代价上限（严格低于远程超距 10、近战超距 14 与断读条 22）。</summary>
    public const float DefaultMaxSoftPrePositionCost = 9.0f;
    /// <summary>默认近战主身位基础权重（足以驱动超大目标圈走位，同时严格受制于近战攻击环与硬约束）。</summary>
    public const float DefaultMeleePositionalWeight = 6.0f;
    /// <summary>背/侧身位交界角（弧度，精确 ±135°）。</summary>
    public const float PositionalCornerAngleRad = JobActionPositional.PositionalCornerAngleRad;
    /// <summary>身位角点安全内缩余量（弧度，约 8° → 背面 ±143° / 侧面 ±127°）。</summary>
    public const float PositionalAngularInsetRad = JobActionPositional.PositionalAngularInsetRad;
    /// <summary>危险区避险期间的身位保持迟滞内缩角（弧度，约 3°）：已在合法身位内时禁止因 8° 内缩边缘引发微抖与无谓绕障。</summary>
    public const float PositionalStayInsetRad = 0.0523599f;
    /// <summary>平静帧主动跨缝到位后的角空间停步满意内缩角（弧度，约 4.5°）：介于 3° 触发线与 8° 瞄准线之间，到达即稳停。</summary>
    public const float PositionalSatisfiedHoldInsetRad = 0.0785398f;
    /// <summary>身位候选角点在安全内缩之上的额外目标冗余（弧度，约 1.7° → 背面 ±144.7° / 侧面 ±125.3°，吸收到达死区）。</summary>
    public const float PositionalCornerTargetExtraRad = 0.03f;
    /// <summary>左右 ±135° 拐角切换迟滞角（弧度，约 ±10°），防止背↔侧切换时在 180°/0° 轴线上左右横跳。</summary>
    public const float PositionalCornerHysteresisRad = 0.17453292f;

    /// <summary>未启用的空价值场（保持零初始化向后兼容）。</summary>
    public static CombatValueField None => default;

    /// <summary>是否启用连续战斗输出价值场。</summary>
    public bool IsActive { get; init; }
    /// <summary>职业战斗射程画像。</summary>
    public CombatRangeProfile RangeProfile { get; init; }

    /// <summary>是否存在有效战斗攻击目标。</summary>
    public bool HasCombatTarget { get; init; }
    /// <summary>攻击目标中心坐标 XZ。</summary>
    public Vector2 TargetPositionXZ { get; init; }
    /// <summary>攻击目标朝向弧度（游戏约定 <c>(sin f, cos f)</c>）。</summary>
    public float TargetFacingRad { get; init; }
    /// <summary>攻击目标目标圈半径（yalms）。</summary>
    public float TargetHitboxRadiusYalms { get; init; }
    /// <summary>近战额外延伸距离（yalms；&lt;= 0 时取默认 3.0y）。</summary>
    public float MeleeReachYalms { get; init; }
    /// <summary>远程/法系最大攻击距离（yalms；&lt;= 0 时取默认 25.0y）。</summary>
    public float RangedMaxRangeYalms { get; init; }
    /// <summary>期望最小攻击半径（yalms；避免完全重合目标圆心导致身位抖动）。</summary>
    public float MinPreferredRangeYalms { get; init; }

    /// <summary>最小移动距离代价权重。</summary>
    public float MoveDistanceWeight { get; init; }
    /// <summary>超距线性斜率权重。</summary>
    public float OutOfRangeSlopeWeight { get; init; }
    /// <summary>跌出攻击范围的阶跃断档惩罚（保障零 DPS 损失原则）。</summary>
    public float OutOfRangeCliffPenalty { get; init; }

    /// <summary>近战期望身位方向。</summary>
    public PositionalSide DesiredPositional { get; init; }
    /// <summary>目标是否为全方向无身位目标环。</summary>
    public bool TargetIsOmnidirectional { get; init; }
    /// <summary>基础身位权重。</summary>
    public float BasePositionalWeight { get; init; }
    /// <summary>主身位代价上限（&gt; 0 时直接封顶，如活跃危险期压至 1.2y 仅作安全落点弱平局偏置）。</summary>
    public float MaxPositionalCostCap { get; init; }
    /// <summary>真北可用权重 [0..1]（仅 &gt;= 0.99 兼容旧调用方表示真北已激活；持仓层数不再禁用身位走位）。</summary>
    public float TrueNorthAvailableWeight { get; init; }
    /// <summary>是否由活跃真北状态或全局真北规划器已承诺开启真北显式抑制身位走位。</summary>
    public bool TrueNorthSuppressed { get; init; }
    /// <summary>下一手（Slot[1]）前瞻身位方向（仅当 <see cref="DesiredPositional"/> 为 <see cref="PositionalSide.Any"/> 时用于柔和预站位）。</summary>
    public PositionalSide SecondaryPositional { get; init; }
    /// <summary>下一手（Slot[1]）柔和预站位权重（0 表示不启用；自动让位于读条与硬约束）。</summary>
    public float SecondaryPositionalWeight { get; init; }
    /// <summary>
    /// 偏好的 ±135° 身位拐角侧（-1 = 目标左翼 LeftFlank `+127°/+143°` 侧，+1 = 目标右翼 RightFlank `-127°/-143°` 侧，0 = 自动）。
    /// </summary>
    public int PreferredCornerSign { get; init; }

    /// <summary>玩家当前是否正在硬读条。</summary>
    public bool IsCasting { get; init; }
    /// <summary>当前读条剩余时间（秒）。</summary>
    public float RemainingCastSec { get; init; }
    /// <summary>不打断读条可滑步覆盖的距离上限（yalms）。</summary>
    public float SlidecastReachYalms { get; init; }
    /// <summary>被迫打断当前读条的惩罚权重。</summary>
    public float CastInterruptPenalty { get; init; }

    /// <summary>多槽并存空间价值区集合（驻留锚点、友方增益阵、软预站位引力）。</summary>
    public SpatialValueZoneSet ValueZones { get; init; }

    /// <summary>是否存在需要规避的目标定向格挡/反击扇区。</summary>
    public bool HasDirectionalParry { get; init; }
    /// <summary>定向格挡来源坐标 XZ（通常为 Boss 位置）。</summary>
    public Vector2 DirectionalParrySourceXZ { get; init; }
    /// <summary>定向格挡扇区中心世界角弧度。</summary>
    public float DirectionalParryCenterAngleRad { get; init; }
    /// <summary>定向格挡扇区半角弧度。</summary>
    public float DirectionalParryHalfAngleRad { get; init; }
    /// <summary>落入定向格挡扇区的惩罚权重。</summary>
    public float DirectionalParryPenalty { get; init; }

    /// <summary>Stage +1/+2 Cost-to-Go 前瞻代价权重。</summary>
    public float Stage1CostToGoWeight { get; init; }

    /// <summary>软边缘安全余量阈值（yalms）。</summary>
    public float SoftMarginYalms { get; init; }
    /// <summary>软边缘余量惩罚权重。</summary>
    public float SoftMarginWeight { get; init; }
    /// <summary>软边缘余量惩罚上限（确保永不压倒攻击环或读条保持）。</summary>
    public float MaxSoftMarginPenalty { get; init; }

    /// <summary>是否为近战输出画像。</summary>
    public bool IsMelee => RangeProfile == CombatRangeProfile.Melee;

    /// <summary>计算有效最大攻击半径（近战 = hitbox + 3y；远程/法系 = hitbox + 25y 或指定射程）。</summary>
    public float EffectiveMaxAttackRangeYalms
    {
        get
        {
            var hitbox = MathF.Max(0f, TargetHitboxRadiusYalms);
            if (RangeProfile == CombatRangeProfile.Melee)
                return hitbox + (MeleeReachYalms > 0f ? MeleeReachYalms : DefaultMeleeReachYalms);
            var ranged = RangedMaxRangeYalms > 0f ? RangedMaxRangeYalms : DefaultRangedMaxRangeYalms;
            return hitbox + ranged;
        }
    }

    /// <summary>将单字节身位常量（0=无, 1=背, 2=侧）转换为 <see cref="PositionalSide"/>。</summary>
    public static PositionalSide PositionalSideFromByte(byte side) => side switch
    {
        JobActionPositional.Rear => PositionalSide.Rear,
        JobActionPositional.Flank => PositionalSide.Flank,
        _ => PositionalSide.Any
    };

    /// <summary>构造近战战斗输出价值场（自动配置 <c>hitbox + 3y</c> 攻击环、±135° 拐角贴缝身位与 Slot[1] 柔和预站位）。</summary>
    public static CombatValueField CreateMelee(
        Vector2 targetPosXZ,
        float targetHitboxRadiusYalms,
        float targetFacingRad = 0f,
        PositionalSide desiredPositional = PositionalSide.Any,
        float trueNorthAvailableWeight = 0f,
        float meleeReachYalms = DefaultMeleeReachYalms,
        bool targetIsOmnidirectional = false,
        float softMarginYalms = 0.75f,
        SpatialValueZoneSet valueZones = default,
        bool trueNorthSuppressed = false,
        PositionalSide secondaryPositional = PositionalSide.Any,
        float secondaryPositionalWeight = 0f,
        int preferredCornerSign = 0) => new()
    {
        IsActive = true,
        RangeProfile = CombatRangeProfile.Melee,
        HasCombatTarget = true,
        TargetPositionXZ = targetPosXZ,
        TargetFacingRad = targetFacingRad,
        TargetHitboxRadiusYalms = MathF.Max(0f, targetHitboxRadiusYalms),
        MeleeReachYalms = meleeReachYalms > 0f ? meleeReachYalms : DefaultMeleeReachYalms,
        MinPreferredRangeYalms = (desiredPositional == PositionalSide.Any && secondaryPositional == PositionalSide.Any) || targetIsOmnidirectional ? 0f : 0.35f,
        MoveDistanceWeight = 1.0f,
        OutOfRangeSlopeWeight = 4.5f,
        OutOfRangeCliffPenalty = DefaultMeleeOutOfRangeCliff,
        DesiredPositional = desiredPositional,
        TargetIsOmnidirectional = targetIsOmnidirectional,
        BasePositionalWeight = DefaultMeleePositionalWeight,
        TrueNorthAvailableWeight = Math.Clamp(trueNorthAvailableWeight, 0f, 1f),
        TrueNorthSuppressed = trueNorthSuppressed,
        SecondaryPositional = secondaryPositional,
        SecondaryPositionalWeight = MathF.Max(0f, secondaryPositionalWeight),
        PreferredCornerSign = preferredCornerSign < 0 ? -1 : (preferredCornerSign > 0 ? 1 : 0),
        ValueZones = valueZones,
        Stage1CostToGoWeight = 0.85f,
        SoftMarginYalms = MathF.Max(0f, softMarginYalms),
        SoftMarginWeight = 1.2f,
        MaxSoftMarginPenalty = DefaultMaxSoftMarginPenalty
    };

    /// <summary>构造远程物理战斗输出价值场。</summary>
    public static CombatValueField CreateRanged(
        Vector2 targetPosXZ,
        float targetHitboxRadiusYalms = 0f,
        float maxRangeYalms = DefaultRangedMaxRangeYalms,
        float softMarginYalms = 0.75f,
        SpatialValueZoneSet valueZones = default) => new()
    {
        IsActive = true,
        RangeProfile = CombatRangeProfile.Ranged,
        HasCombatTarget = true,
        TargetPositionXZ = targetPosXZ,
        TargetHitboxRadiusYalms = MathF.Max(0f, targetHitboxRadiusYalms),
        RangedMaxRangeYalms = maxRangeYalms > 0f ? maxRangeYalms : DefaultRangedMaxRangeYalms,
        MoveDistanceWeight = 1.0f,
        OutOfRangeSlopeWeight = 3.0f,
        OutOfRangeCliffPenalty = DefaultRangedOutOfRangeCliff,
        ValueZones = valueZones,
        Stage1CostToGoWeight = 0.85f,
        SoftMarginYalms = MathF.Max(0f, softMarginYalms),
        SoftMarginWeight = 1.2f,
        MaxSoftMarginPenalty = DefaultMaxSoftMarginPenalty
    };

    /// <summary>构造法系/治疗读条职业战斗输出价值场（含滑步距离预算与多槽空间价值区集合）。</summary>
    public static CombatValueField CreateCaster(
        Vector2 targetPosXZ,
        float targetHitboxRadiusYalms,
        bool isCasting,
        float remainingCastSec,
        float slidecastReachYalms,
        SpatialValueZoneSet valueZones = default,
        float maxRangeYalms = DefaultRangedMaxRangeYalms,
        float softMarginYalms = 0.75f) => new()
    {
        IsActive = true,
        RangeProfile = CombatRangeProfile.Caster,
        HasCombatTarget = true,
        TargetPositionXZ = targetPosXZ,
        TargetHitboxRadiusYalms = MathF.Max(0f, targetHitboxRadiusYalms),
        RangedMaxRangeYalms = maxRangeYalms > 0f ? maxRangeYalms : DefaultRangedMaxRangeYalms,
        MoveDistanceWeight = isCasting ? 1.35f : 1.0f,
        OutOfRangeSlopeWeight = 3.0f,
        OutOfRangeCliffPenalty = DefaultRangedOutOfRangeCliff,
        IsCasting = isCasting,
        RemainingCastSec = MathF.Max(0f, remainingCastSec),
        SlidecastReachYalms = MathF.Max(0f, slidecastReachYalms),
        CastInterruptPenalty = DefaultCastInterruptPenalty,
        ValueZones = valueZones,
        Stage1CostToGoWeight = 0.85f,
        SoftMarginYalms = MathF.Max(0f, softMarginYalms),
        SoftMarginWeight = 1.0f,
        MaxSoftMarginPenalty = DefaultMaxSoftMarginPenalty
    };

    /// <summary>附加目标定向格挡/反击扇区避让配置。</summary>
    public CombatValueField WithDirectionalParry(
        Vector2 sourceXZ,
        float centerAngleRad,
        float halfAngleRad,
        float penalty = 25.0f) => this with
    {
        HasDirectionalParry = halfAngleRad > 1e-4f,
        DirectionalParrySourceXZ = sourceXZ,
        DirectionalParryCenterAngleRad = centerAngleRad,
        DirectionalParryHalfAngleRad = Math.Clamp(halfAngleRad, 0f, MathF.PI),
        DirectionalParryPenalty = MathF.Max(0f, penalty)
    };

    /// <summary>向多槽空间价值区集合追加一条通用空间价值区。</summary>
    public CombatValueField WithValueZone(in SpatialValueZone zone)
    {
        var copy = ValueZones;
        copy.TryAdd(in zone);
        return this with { ValueZones = copy };
    }

    /// <summary>附加阶段编排软预站位引力场（以低优先级软区并入 <see cref="ValueZones"/>，代价严格有界）。</summary>
    public CombatValueField WithSoftDriftZone(
        uint zoneTagId,
        Vector2 centerXZ,
        float radiusYalms,
        float slopeWeight,
        float maxCost = DefaultMaxSoftPrePositionCost)
    {
        if (slopeWeight <= 1e-4f || radiusYalms < 0f)
            return this;

        var clampedCap = Math.Clamp(maxCost, 0.5f, DefaultRangedOutOfRangeCliff - 0.5f);
        var zone = SpatialValueZone.CreateCircle(
            zoneTagId,
            centerXZ,
            MathF.Max(0.25f, radiusYalms),
            leaveCliffPenalty: 0f,
            ZonePriorityLayer.SoftDrift,
            ZoneFlags.AllowPrePosSoftDrift,
            slopeWeight: slopeWeight,
            maxPenaltyCap: clampedCap);
        return WithValueZone(in zone);
    }

    /// <summary>
    /// 计算有效主身位权重：仅当真北状态已激活或规划器已承诺交出真北（<see cref="TrueNorthSuppressed"/> 或 <see cref="TrueNorthAvailableWeight"/> &gt;= 0.99）时置零，
    /// 不再因持有真北充能层数而压低走身位权重。
    /// </summary>
    public float ComputeEffectivePositionalWeight()
    {
        if (!IsActive || !HasCombatTarget || RangeProfile != CombatRangeProfile.Melee
            || TargetIsOmnidirectional || DesiredPositional == PositionalSide.Any || BasePositionalWeight <= 0f)
        {
            return 0f;
        }

        if (TrueNorthSuppressed)
            return 0f;

        var tn = Math.Clamp(TrueNorthAvailableWeight, 0f, 1f);
        if (tn >= 0.99f)
            return 0f;

        return BasePositionalWeight * (1.0f - (0.15f * tn));
    }

    /// <summary>计算 Slot[1] 下一手身位柔和预站位的有效权重（读条或真北抑制时自动置零）。</summary>
    public float ComputeEffectiveSecondaryPositionalWeight()
    {
        if (!IsActive || !HasCombatTarget || RangeProfile != CombatRangeProfile.Melee
            || TargetIsOmnidirectional || DesiredPositional != PositionalSide.Any
            || SecondaryPositional == PositionalSide.Any || SecondaryPositionalWeight <= 0f
            || TrueNorthSuppressed || TrueNorthAvailableWeight >= 0.99f
            || IsCasting)
        {
            return 0f;
        }

        return Math.Clamp(SecondaryPositionalWeight, 0f, 3.0f);
    }

    /// <summary>判断候选点是否处于当前攻击环内。</summary>
    public bool IsWithinAttackRange(Vector2 candidate)
    {
        if (!IsActive || !HasCombatTarget)
            return true;
        return Vector2.Distance(candidate, TargetPositionXZ) <= EffectiveMaxAttackRangeYalms + 0.02f;
    }

    /// <summary>判断候选点相对于起点是否离开了任意活跃自身驻留锚点。</summary>
    public bool DidLeavePrimarySelfAnchor(Vector2 startPos, Vector2 candidate, float nowSec = 0f) =>
        IsActive && ValueZones.DidLeaveAnyPrimarySelfAnchor(startPos, candidate, nowSec);

    /// <summary>判断候选点是否处于期望主身位扇区的安全内缩区内（无身位要求或全向目标返回 true）。</summary>
    public bool IsWithinPositionalSector(Vector2 candidate) =>
        ComputePositionalAngleError(candidate) <= 0.01f;

    /// <summary>判断候选点是否处于期望主身位扇区的角空间满意停步带内（4.5° 迟滞内缩）。</summary>
    public bool IsWithinSatisfiedPositionalSector(Vector2 candidate)
    {
        if (!IsActive || !HasCombatTarget || RangeProfile != CombatRangeProfile.Melee
            || TargetIsOmnidirectional || DesiredPositional == PositionalSide.Any)
        {
            return true;
        }

        return ComputeAngleErrorForSide(candidate, TargetPositionXZ, TargetFacingRad, DesiredPositional, PositionalSatisfiedHoldInsetRad) <= 0.01f;
    }

    /// <summary>判断候选点是否处于期望主身位扇区的合法保持带内（3° 迟滞内缩，防止危险区避险期间贴 8° 边界反复微抖）。</summary>
    public bool IsWithinLegalPositionalSector(Vector2 candidate)
    {
        if (!IsActive || !HasCombatTarget || RangeProfile != CombatRangeProfile.Melee
            || TargetIsOmnidirectional || DesiredPositional == PositionalSide.Any)
        {
            return true;
        }

        return ComputeAngleErrorForSide(candidate, TargetPositionXZ, TargetFacingRad, DesiredPositional, PositionalStayInsetRad) <= 0.01f;
    }

    /// <summary>判断候选点是否处于 Slot[1] 预站位身位扇区的安全内缩区内。</summary>
    public bool IsWithinSecondaryPositionalSector(Vector2 candidate) =>
        ComputeSecondaryPositionalAngleError(candidate) <= 0.01f;

    /// <summary>判断候选点是否处于 Slot[1] 预站位身位扇区的合法保持带内（3° 迟滞内缩）。</summary>
    public bool IsWithinLegalSecondaryPositionalSector(Vector2 candidate)
    {
        if (!IsActive || !HasCombatTarget || RangeProfile != CombatRangeProfile.Melee
            || TargetIsOmnidirectional || DesiredPositional != PositionalSide.Any
            || SecondaryPositional == PositionalSide.Any)
        {
            return true;
        }

        return ComputeAngleErrorForSide(candidate, TargetPositionXZ, TargetFacingRad, SecondaryPositional, PositionalStayInsetRad) <= 0.01f;
    }

    /// <summary>判断候选点是否误入目标定向格挡/反击扇区。</summary>
    public bool IsInsideDirectionalParry(Vector2 candidate)
    {
        if (!IsActive || !HasDirectionalParry || DirectionalParryHalfAngleRad <= 1e-4f)
            return false;
        var delta = candidate - DirectionalParrySourceXZ;
        if (delta.LengthSquared() <= 1e-6f)
            return true;
        var angle = MechanicsMath.FacingFromDirection(delta);
        return MathF.Abs(MechanicsMath.AngleDelta(DirectionalParryCenterAngleRad, angle)) < DirectionalParryHalfAngleRad;
    }

    /// <summary>评估候选点的连续战斗输出总代价（数值越低输出价值越高，零堆分配）。</summary>
    public float EvaluateCost(
        Vector2 candidate,
        Vector2 selfPos,
        float minHazardSdf,
        float stage1CostToGo = 0f,
        float extraPenalty = 0f,
        float pathLengthOverrideYalms = -1f,
        float nowSec = 0f) =>
        EvaluateBreakdown(candidate, selfPos, minHazardSdf, stage1CostToGo, extraPenalty, pathLengthOverrideYalms, nowSec).TotalCost;

    /// <summary>评估候选点的全部分项输出代价明细（零堆分配）。</summary>
    public CombatValueBreakdown EvaluateBreakdown(
        Vector2 candidate,
        Vector2 selfPos,
        float minHazardSdf,
        float stage1CostToGo = 0f,
        float extraPenalty = 0f,
        float pathLengthOverrideYalms = -1f,
        float nowSec = 0f)
    {
        if (!IsActive)
            return new CombatValueBreakdown { ExtraCost = extraPenalty };

        var moveDist = pathLengthOverrideYalms >= 0f ? pathLengthOverrideYalms : Vector2.Distance(candidate, selfPos);
        var moveWeight = MoveDistanceWeight > 0f ? MoveDistanceWeight : 1.0f;

        // 0. 软预站位引力区（单调归一化有界代价 + 朝向锚点的有效推进位移折减移动惩罚）
        var softPrePosCost = 0f;
        var effectiveMoveDist = moveDist;
        if (ValueZones.TryGetSoftDriftZone(out var softZone) && softZone.IsActiveAt(nowSec) && softZone.SlopeWeight > 1e-4f)
        {
            var cap = softZone.MaxPenaltyCap > 0f
                ? MathF.Min(softZone.MaxPenaltyCap, DefaultMaxSoftPrePositionCost)
                : DefaultMaxSoftPrePositionCost;
            var weightGain = softZone.SlopeWeight / (softZone.SlopeWeight + 0.5f);
            var effCap = cap * weightGain;
            var selfDist = Vector2.Distance(selfPos, softZone.CenterXZ);
            var candDist = Vector2.Distance(candidate, softZone.CenterXZ);
            var selfExcess = MathF.Max(0f, selfDist - softZone.Param1);
            var candExcess = MathF.Max(0f, candDist - softZone.Param1);
            if (candExcess > 0.02f)
            {
                var ratio = selfExcess > 0.02f ? Math.Clamp(candExcess / selfExcess, 0f, 1f) : 1f;
                softPrePosCost = effCap * ratio;
            }
            if (selfExcess > 0.02f)
            {
                var towardGain = MathF.Max(0f, selfDist - candDist);
                var productiveDist = MathF.Min(moveDist, towardGain);
                effectiveMoveDist = moveDist - (0.90f * productiveDist);
            }
        }

        var moveCost = moveWeight * effectiveMoveDist;

        // 1. 攻击环（近战 hitbox + 3y / 远程最大射程）
        var rangeCost = 0f;
        if (HasCombatTarget)
        {
            var distTarget = Vector2.Distance(candidate, TargetPositionXZ);
            var maxRange = EffectiveMaxAttackRangeYalms;
            if (distTarget > maxRange + 0.02f)
            {
                var excess = distTarget - maxRange;
                var cliff = OutOfRangeCliffPenalty > 0f
                    ? OutOfRangeCliffPenalty
                    : (IsMelee ? DefaultMeleeOutOfRangeCliff : DefaultRangedOutOfRangeCliff);
                var slope = OutOfRangeSlopeWeight > 0f ? OutOfRangeSlopeWeight : (IsMelee ? 4.5f : 3.0f);
                rangeCost = cliff + (slope * excess);
            }
            else if (MinPreferredRangeYalms > 0f && distTarget < MinPreferredRangeYalms)
            {
                rangeCost = (MinPreferredRangeYalms - distTarget) * 0.6f;
            }
        }

        // 2. 身位扇区（含 ±8° 安全内缩、Slot[1] 柔和预站位与 ±10° 左右拐角迟滞；严格受制于近战攻击环与动态风险上限）
        var posCost = 0f;
        var rangeCliffCap = MathF.Max(0f, (OutOfRangeCliffPenalty > 0f ? OutOfRangeCliffPenalty : DefaultMeleeOutOfRangeCliff) - 1.5f);
        var effPosWeight = ComputeEffectivePositionalWeight();
        var maxPosCost = MaxPositionalCostCap > 0f
            ? MathF.Min(rangeCliffCap, MaxPositionalCostCap)
            : MathF.Min(rangeCliffCap, MathF.Max(3.5f, effPosWeight * 2.25f));
        var effSecPosWeight = ComputeEffectiveSecondaryPositionalWeight();
        if (effPosWeight > 0f)
        {
            var angleErr = ComputePositionalAngleError(candidate);
            if (angleErr > 0.01f)
                posCost = MathF.Min(maxPosCost, effPosWeight * (1.1f + (1.25f * angleErr)));
        }
        else if (effSecPosWeight > 0f)
        {
            var secErr = ComputeSecondaryPositionalAngleError(candidate);
            if (secErr > 0.01f)
                posCost = MathF.Min(MaxPositionalCostCap > 0f ? maxPosCost : 4.5f, effSecPosWeight * (0.85f + secErr));
        }

        if (PreferredCornerSign != 0 && (effPosWeight > 0f || effSecPosWeight > 0f))
        {
            var deltaCand = candidate - TargetPositionXZ;
            if (deltaCand.LengthSquared() > 0.25f)
            {
                var relCand = MechanicsMath.AngleDelta(TargetFacingRad, MechanicsMath.FacingFromDirection(deltaCand));
                if (MathF.Abs(relCand) > 0.035f && MathF.Abs(relCand) < MathF.PI - 0.035f)
                {
                    var candCornerSign = relCand > 0f ? -1 : 1;
                    if (candCornerSign != PreferredCornerSign)
                    {
                        var effR = MathF.Min(EffectiveMaxAttackRangeYalms, MathF.Max(2.5f, deltaCand.Length()));
                        var cornerPen = Math.Clamp(effR * PositionalCornerHysteresisRad, 0.65f, 1.65f);
                        if (MaxPositionalCostCap > 0f && MaxPositionalCostCap <= 1.5f)
                            cornerPen = MathF.Min(cornerPen, MaxPositionalCostCap * 0.25f);
                        posCost += cornerPen;
                    }
                }
            }
        }

        // 3. 读条滑步保持 + 多槽空间价值区（自身驻留锚点与友方增益阵并存累加）
        var castAnchorCost = 0f;
        if (IsCasting && moveDist > 0.05f)
        {
            var castPenalty = CastInterruptPenalty > 0f ? CastInterruptPenalty : DefaultCastInterruptPenalty;
            if (SlidecastReachYalms <= 0.05f || moveDist > SlidecastReachYalms + 0.02f)
                castAnchorCost += castPenalty + (MathF.Max(0f, moveDist - SlidecastReachYalms) * 2.5f);
            else
                castAnchorCost += moveDist * 0.35f;
        }
        castAnchorCost += ValueZones.ComputeAnchorPenalty(candidate, nowSec);

        // 4. 面向/定向格挡规避
        var parryCost = 0f;
        if (HasDirectionalParry && DirectionalParryHalfAngleRad > 1e-4f)
        {
            var delta = candidate - DirectionalParrySourceXZ;
            var len = delta.Length();
            if (len <= 1e-4f)
            {
                parryCost = DirectionalParryPenalty > 0f ? DirectionalParryPenalty : 25.0f;
            }
            else
            {
                var angle = MechanicsMath.FacingFromDirection(delta);
                var diff = MathF.Abs(MechanicsMath.AngleDelta(DirectionalParryCenterAngleRad, angle));
                if (diff < DirectionalParryHalfAngleRad)
                {
                    var depth = DirectionalParryHalfAngleRad - diff;
                    var parryBase = DirectionalParryPenalty > 0f ? DirectionalParryPenalty : 25.0f;
                    parryCost = parryBase + (depth * 4.0f);
                }
            }
        }

        // 5. Stage +1/+2 Cost-to-Go 前瞻代价
        var ctgWeight = Stage1CostToGoWeight > 0f ? Stage1CostToGoWeight : 0.85f;
        var ctgCost = stage1CostToGo > 0f && float.IsFinite(stage1CostToGo) ? ctgWeight * stage1CostToGo : 0f;

        // 6. 软边缘余量（按所在价值区的最小缩放因子衰减，严格服从零 DPS 损失原则）
        var softCost = 0f;
        if (SoftMarginWeight > 0f && SoftMarginYalms > 0f && minHazardSdf < SoftMarginYalms)
        {
            var deficit = SoftMarginYalms - MathF.Max(0f, minHazardSdf);
            var maxSoft = MaxSoftMarginPenalty > 0f ? MaxSoftMarginPenalty : DefaultMaxSoftMarginPenalty;
            var rawSoft = SoftMarginWeight * deficit * deficit * ValueZones.ComputeMinEdgeSoftWeightScale(candidate, nowSec);
            softCost = MathF.Min(maxSoft, rawSoft);
        }

        return new CombatValueBreakdown
        {
            MovementCost = moveCost,
            AttackRangeCost = rangeCost,
            PositionalCost = posCost,
            CastAndAnchorCost = castAnchorCost,
            DirectionalParryCost = parryCost,
            Stage1CostToGoCost = ctgCost,
            SoftMarginCost = softCost,
            SoftPrePositionCost = softPrePosCost,
            ExtraCost = extraPenalty
        };
    }

    /// <summary>计算候选点相对于期望主身位扇区（含 8° 安全内缩）的角偏离量（弧度，安全区内返回 0）。</summary>
    public float ComputePositionalAngleError(Vector2 candidate)
    {
        if (!IsActive || !HasCombatTarget || RangeProfile != CombatRangeProfile.Melee
            || TargetIsOmnidirectional || DesiredPositional == PositionalSide.Any)
        {
            return 0f;
        }

        return ComputeAngleErrorForSide(candidate, TargetPositionXZ, TargetFacingRad, DesiredPositional, PositionalAngularInsetRad);
    }

    /// <summary>计算候选点相对于 Slot[1] 预站位身位扇区（含 8° 安全内缩）的角偏离量（弧度，安全区内返回 0）。</summary>
    public float ComputeSecondaryPositionalAngleError(Vector2 candidate)
    {
        if (!IsActive || !HasCombatTarget || RangeProfile != CombatRangeProfile.Melee
            || TargetIsOmnidirectional || SecondaryPositional == PositionalSide.Any)
        {
            return 0f;
        }

        return ComputeAngleErrorForSide(candidate, TargetPositionXZ, TargetFacingRad, SecondaryPositional, PositionalAngularInsetRad);
    }

    internal static float ComputeAngleErrorForSide(
        Vector2 candidate,
        Vector2 targetPosXZ,
        float targetFacingRad,
        PositionalSide side,
        float angularInsetRad)
    {
        if (side == PositionalSide.Any)
            return 0f;

        var delta = candidate - targetPosXZ;
        var len = delta.Length();
        if (len < 1e-4f)
            return 0.5f;

        var cosAngle = Math.Clamp(Vector2.Dot(HazardPrimitive.DirectionFromFacing(targetFacingRad), delta / len), -1f, 1f);
        var angle = MathF.Acos(cosAngle);
        const float frontBoundary = MathF.PI * 0.25f;
        var safeFront = frontBoundary + angularInsetRad;
        var safeFlankRear = PositionalCornerAngleRad - angularInsetRad;
        var safeRear = PositionalCornerAngleRad + angularInsetRad;
        return side switch
        {
            PositionalSide.Rear => MathF.Max(0f, safeRear - angle),
            PositionalSide.Flank => angle < safeFront
                ? safeFront - angle
                : (angle > safeFlankRear ? angle - safeFlankRear : 0f),
            _ => 0f
        };
    }

    /// <summary>向候选缓冲发射输出价值场的关键候选点（近战攻击环、±135° 身位安全拐角与备选内弧、定向格挡安全侧与空间价值区锚点）。</summary>
    public int EmitValueCandidates(Vector2 selfPos, Span<Vector2> dest, float arrivalDeadbandYalms = 0f)
    {
        if (!IsActive || dest.IsEmpty)
            return 0;

        var count = 0;
        if (HasCombatTarget)
        {
            var maxR = EffectiveMaxAttackRangeYalms;
            var tightR = MathF.Max(MinPreferredRangeYalms, maxR - 0.10f);
            var delta = selfPos - TargetPositionXZ;
            var len = delta.Length();
            var dirToSelf = len > 1e-5f ? delta / len : -HazardPrimitive.DirectionFromFacing(TargetFacingRad);
            var meleeOutOfRange = IsMelee && len > maxR + 0.02f;
            var targetRingR = tightR;
            if (meleeOutOfRange)
            {
                // 玩家处于近战攻击环外时，将近战环候选向内收进到达死区余量，防止 MovementArbiter 提前停在 3.05y 外缘。
                var deadband = float.IsFinite(arrivalDeadbandYalms) ? MathF.Max(0f, arrivalDeadbandYalms) : 0f;
                var tuck = MathF.Max(0.40f, deadband + 0.15f);
                var minSafeTuckR = MathF.Max(MinPreferredRangeYalms, TargetHitboxRadiusYalms + 0.50f);
                targetRingR = MathF.Min(tightR, MathF.Max(minSafeTuckR, maxR - tuck));
            }
            var clampedR = Math.Clamp(len, MinPreferredRangeYalms, targetRingR);

            AddUnique(dest, ref count, TargetPositionXZ + (dirToSelf * clampedR));

            if (IsMelee)
            {
                var ringR = meleeOutOfRange
                    ? targetRingR
                    : MathF.Max(MinPreferredRangeYalms, maxR - 0.15f);
                var activePosSide = DesiredPositional != PositionalSide.Any ? DesiredPositional : SecondaryPositional;

                if (!TargetIsOmnidirectional && activePosSide != PositionalSide.Any)
                {
                    // 首选与 Boss 固定相对半径的规范拐角（消除沿弦移动时的径向内缩漂移），
                    // 同时补充内环（窄缝/余波步入）、玩家当前舒适近战半径与外环作为切向最短微步与受阻备用档位。
                    var minCornerR = MathF.Max(MinPreferredRangeYalms, MathF.Min(ringR, 1.0f));
                    var canonicalR = meleeOutOfRange
                        ? targetRingR
                        : Math.Clamp(TargetHitboxRadiusYalms + 0.85f, minCornerR, ringR);
                    var innerCornerR = Math.Clamp(TargetHitboxRadiusYalms * 0.85f, minCornerR, MathF.Max(minCornerR, canonicalR - 0.55f));
                    var hasInnerRing = !meleeOutOfRange && MathF.Abs(canonicalR - innerCornerR) > 0.55f;
                    var preservedR = meleeOutOfRange
                        ? targetRingR
                        : Math.Clamp(len, MathF.Max(minCornerR, TargetHitboxRadiusYalms + 0.50f), MathF.Max(minCornerR, ringR - 0.05f));
                    var primaryCornerR = canonicalR;
                    var hasPreservedRing = !meleeOutOfRange
                        && MathF.Abs(preservedR - primaryCornerR) > 0.35f
                        && (!hasInnerRing || MathF.Abs(preservedR - innerCornerR) > 0.35f);
                    var hasOuterRing = !meleeOutOfRange
                        && MathF.Abs(ringR - primaryCornerR) > 0.45f
                        && (!hasPreservedRing || MathF.Abs(ringR - preservedR) > 0.35f);
                    const float rearCorner = PositionalCornerAngleRad + PositionalAngularInsetRad + PositionalCornerTargetExtraRad;
                    const float flankCorner = PositionalCornerAngleRad - PositionalAngularInsetRad - PositionalCornerTargetExtraRad;

                    if (activePosSide == PositionalSide.Rear)
                    {
                        EmitPositionalCornerPair(dest, ref count, primaryCornerR, rearCorner);
                        if (hasOuterRing)
                            EmitPositionalCornerPair(dest, ref count, ringR, rearCorner);
                        if (hasInnerRing)
                            EmitPositionalCornerPair(dest, ref count, innerCornerR, rearCorner);
                        if (hasPreservedRing)
                            EmitPositionalCornerPair(dest, ref count, preservedR, rearCorner);
                        // 拐角被危险或场地墙遮挡时的背面内弧备选（±162° 与 180°）
                        EmitPositionalCornerPair(dest, ref count, primaryCornerR, MathF.PI * 0.90f);
                        AddUnique(dest, ref count, TargetPositionXZ + (MechanicsMath.DirectionFromFacing(TargetFacingRad + MathF.PI) * primaryCornerR));
                        if (hasOuterRing)
                            AddUnique(dest, ref count, TargetPositionXZ + (MechanicsMath.DirectionFromFacing(TargetFacingRad + MathF.PI) * ringR));
                    }
                    else if (activePosSide == PositionalSide.Flank)
                    {
                        EmitPositionalCornerPair(dest, ref count, primaryCornerR, flankCorner);
                        if (hasOuterRing)
                            EmitPositionalCornerPair(dest, ref count, ringR, flankCorner);
                        if (hasInnerRing)
                            EmitPositionalCornerPair(dest, ref count, innerCornerR, flankCorner);
                        if (hasPreservedRing)
                            EmitPositionalCornerPair(dest, ref count, preservedR, flankCorner);
                        // 拐角被危险或场地墙遮挡时的侧面内弧备选（±90° 与 ±60°）
                        EmitPositionalCornerPair(dest, ref count, primaryCornerR, MathF.PI * 0.50f);
                        EmitPositionalCornerPair(dest, ref count, primaryCornerR, MathF.PI / 3.0f);
                        if (hasOuterRing)
                            EmitPositionalCornerPair(dest, ref count, ringR, MathF.PI * 0.50f);
                    }
                }

                for (var k = 0; k < 8 && count < dest.Length; k++)
                {
                    var ang = TargetFacingRad + (k * (MathF.PI * 0.25f));
                    AddUnique(dest, ref count, TargetPositionXZ + (MechanicsMath.DirectionFromFacing(ang) * ringR));
                }
            }
        }

        if (HasDirectionalParry && DirectionalParryHalfAngleRad > 1e-4f)
        {
            var refR = HasCombatTarget && IsMelee
                ? MathF.Max(MinPreferredRangeYalms, EffectiveMaxAttackRangeYalms - 0.15f)
                : MathF.Max(2.0f, Vector2.Distance(selfPos, DirectionalParrySourceXZ));
            var pad = DirectionalParryHalfAngleRad + 0.10f;
            AddUnique(dest, ref count, DirectionalParrySourceXZ + (MechanicsMath.DirectionFromFacing(DirectionalParryCenterAngleRad + pad) * refR));
            AddUnique(dest, ref count, DirectionalParrySourceXZ + (MechanicsMath.DirectionFromFacing(DirectionalParryCenterAngleRad - pad) * refR));
            AddUnique(dest, ref count, DirectionalParrySourceXZ + (MechanicsMath.DirectionFromFacing(DirectionalParryCenterAngleRad + MathF.PI) * refR));
        }

        for (var i = 0; i < ValueZones.Count; i++)
        {
            var z = ValueZones[i];
            if (!z.IsValid)
                continue;
            if ((z.Flags & ZoneFlags.AllowPrePosSoftDrift) != 0)
            {
                AddUnique(dest, ref count, z.CenterXZ);
                var toSoft = z.CenterXZ - selfPos;
                var distToSoft = toSoft.Length();
                if (IsCasting && SlidecastReachYalms > 0.1f && distToSoft > 1e-4f)
                {
                    var step = MathF.Min(distToSoft, SlidecastReachYalms - 0.05f);
                    if (step > 0.05f)
                        AddUnique(dest, ref count, selfPos + ((toSoft / distToSoft) * step));
                }

                if (HasCombatTarget)
                {
                    var fromTarget = z.CenterXZ - TargetPositionXZ;
                    var distTargetToSoft = fromTarget.Length();
                    var tuckedR = MathF.Max(0.5f, EffectiveMaxAttackRangeYalms - 0.15f);
                    var dirFromTarget = distTargetToSoft > 1e-4f
                        ? fromTarget / distTargetToSoft
                        : -HazardPrimitive.DirectionFromFacing(TargetFacingRad);
                    AddUnique(dest, ref count, TargetPositionXZ + (dirFromTarget * MathF.Min(distTargetToSoft, tuckedR)));

                    if (IsMelee && DesiredPositional != PositionalSide.Any && !TargetIsOmnidirectional)
                    {
                        const float safeFront = (MathF.PI * 0.25f) + PositionalAngularInsetRad;
                        const float safeFlankRear = PositionalCornerAngleRad - PositionalAngularInsetRad;
                        const float safeRear = PositionalCornerAngleRad + PositionalAngularInsetRad;
                        var softAngle = MechanicsMath.FacingFromDirection(dirFromTarget);
                        var rel = MechanicsMath.AngleDelta(TargetFacingRad, softAngle);
                        var clampedRel = DesiredPositional switch
                        {
                            PositionalSide.Rear => rel >= 0f ? MathF.Max(safeRear, rel) : MathF.Min(-safeRear, rel),
                            PositionalSide.Flank => rel >= 0f ? Math.Clamp(rel, safeFront, safeFlankRear) : -Math.Clamp(-rel, safeFront, safeFlankRear),
                            _ => rel
                        };
                        AddUnique(dest, ref count, TargetPositionXZ + (MechanicsMath.DirectionFromFacing(TargetFacingRad + clampedRel) * tuckedR));
                    }
                }
            }
            else if (z.Layer is ZonePriorityLayer.SelfAnchor or ZonePriorityLayer.PartyBuff)
            {
                var toSelf = selfPos - z.CenterXZ;
                var d = toSelf.Length();
                if (d > z.Param1 && d > 1e-5f)
                    AddUnique(dest, ref count, z.CenterXZ + ((toSelf / d) * MathF.Max(0.1f, z.Param1 - 0.08f)));
                AddUnique(dest, ref count, z.CenterXZ);
            }
        }

        return count;
    }

    /// <summary>计算输出价值场对位置 <paramref name="p"/> 的解析次梯度（引导 L2 精修靠拢近战环、身位与空间价值区）。</summary>
    public Vector2 ComputeGradient(Vector2 p, Vector2 selfPos, float nowSec = 0f)
    {
        if (!IsActive)
            return Vector2.Zero;

        var grad = Vector2.Zero;
        var diffSelf = p - selfPos;
        var distSelf = diffSelf.Length();
        var moveWeight = MoveDistanceWeight > 0f ? MoveDistanceWeight : 1.0f;
        if (distSelf > 1e-4f)
            grad += (diffSelf / distSelf) * moveWeight;

        if (HasCombatTarget)
        {
            var diffTarget = p - TargetPositionXZ;
            var distTarget = diffTarget.Length();
            var maxR = EffectiveMaxAttackRangeYalms;
            if (distTarget > 1e-4f)
            {
                var unit = diffTarget / distTarget;
                if (distTarget > maxR)
                    grad += unit * (OutOfRangeSlopeWeight > 0f ? OutOfRangeSlopeWeight : 4.5f);
                else if (MinPreferredRangeYalms > 0f && distTarget < MinPreferredRangeYalms)
                    grad -= unit * 0.6f;
            }

            var effPosW = ComputeEffectivePositionalWeight();
            if (effPosW > 0f && ComputePositionalAngleError(p) > 0.01f)
            {
                const float eps = 0.02f;
                var gx = (ComputePositionalAngleError(p + new Vector2(eps, 0f)) - ComputePositionalAngleError(p - new Vector2(eps, 0f))) / (2f * eps);
                var gz = (ComputePositionalAngleError(p + new Vector2(0f, eps)) - ComputePositionalAngleError(p - new Vector2(0f, eps))) / (2f * eps);
                grad += new Vector2(gx, gz) * effPosW;
            }
            else
            {
                var effSecW = ComputeEffectiveSecondaryPositionalWeight();
                if (effSecW > 0f && ComputeSecondaryPositionalAngleError(p) > 0.01f)
                {
                    const float eps = 0.02f;
                    var gx = (ComputeSecondaryPositionalAngleError(p + new Vector2(eps, 0f)) - ComputeSecondaryPositionalAngleError(p - new Vector2(eps, 0f))) / (2f * eps);
                    var gz = (ComputeSecondaryPositionalAngleError(p + new Vector2(0f, eps)) - ComputeSecondaryPositionalAngleError(p - new Vector2(0f, eps))) / (2f * eps);
                    grad += new Vector2(gx, gz) * effSecW;
                }
            }
        }

        grad += ValueZones.ComputeTotalPullGradient(p, nowSec);

        if (HasDirectionalParry && IsInsideDirectionalParry(p))
        {
            var delta = p - DirectionalParrySourceXZ;
            var dist = MathF.Max(1.0f, delta.Length());
            var angle = delta.LengthSquared() > 1e-6f ? MechanicsMath.FacingFromDirection(delta) : DirectionalParryCenterAngleRad;
            var signed = MechanicsMath.AngleDelta(DirectionalParryCenterAngleRad, angle);
            var sign = signed >= 0f ? 1f : -1f;
            var targetEdge = DirectionalParrySourceXZ + (MechanicsMath.DirectionFromFacing(DirectionalParryCenterAngleRad + (sign * (DirectionalParryHalfAngleRad + 0.10f))) * dist);
            var away = p - targetEdge;
            if (away.LengthSquared() > 1e-6f)
                grad += Vector2.Normalize(away) * 6.0f;
        }

        return grad;
    }

    private void EmitPositionalCornerPair(Span<Vector2> dest, ref int count, float radius, float absOffsetRad)
    {
        // PreferredCornerSign < 0 优先目标左翼（+delta）；> 0 优先目标右翼（-delta）。
        var firstDelta = PreferredCornerSign > 0 ? -absOffsetRad : absOffsetRad;
        AddUnique(dest, ref count, TargetPositionXZ + (MechanicsMath.DirectionFromFacing(TargetFacingRad + firstDelta) * radius));
        AddUnique(dest, ref count, TargetPositionXZ + (MechanicsMath.DirectionFromFacing(TargetFacingRad - firstDelta) * radius));
    }

    private static void AddUnique(Span<Vector2> dest, ref int count, Vector2 pt)
    {
        if (count >= dest.Length || !float.IsFinite(pt.X) || !float.IsFinite(pt.Y))
            return;
        for (var i = 0; i < count; i++)
        {
            if (Vector2.DistanceSquared(dest[i], pt) <= 0.01f)
                return;
        }
        dest[count++] = pt;
    }
}
