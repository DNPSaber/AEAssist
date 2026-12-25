using System.Numerics;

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
    /// <summary>法系/治疗读条职业（保射程、保读条滑步窗与黑魔纹/庇护所锚点）。</summary>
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
    /// <summary>读条打断或增益锚点（黑魔纹/庇护所）离开损失项。</summary>
    public float CastAndAnchorCost { get; init; }
    /// <summary>面向/定向格挡规避惩罚项。</summary>
    public float DirectionalParryCost { get; init; }
    /// <summary>Stage +1/+2 未来前瞻 Cost-to-Go 代价项。</summary>
    public float Stage1CostToGoCost { get; init; }
    /// <summary>服从零 DPS 损失原则的有界软边缘余量惩罚项。</summary>
    public float SoftMarginCost { get; init; }
    /// <summary>额外附加惩罚项。</summary>
    public float ExtraCost { get; init; }

    /// <summary>综合输出损失总代价（越低越优）。</summary>
    public float TotalCost =>
        MovementCost + AttackRangeCost + PositionalCost + CastAndAnchorCost
        + DirectionalParryCost + Stage1CostToGoCost + SoftMarginCost + ExtraCost;
}

/// <summary>
/// 连续全职业战斗输出价值场（纯值类型、零堆分配）：
/// 统一量化候选点的最小移动代价、近战（hitbox + 3y）/远程攻击环、耦合真北权重的身位扇区、
/// 读条与黑魔纹/庇护所锚点保持、面向/定向格挡规避、Stage +1 Cost-to-Go 以及严格服从零 DPS 损失原则的软边缘余量。
/// </summary>
public readonly struct CombatValueField
{
    /// <summary>标准近战延伸射程（雅尔姆）。</summary>
    public const float DefaultMeleeReachYalms = 3.0f;
    /// <summary>标准远程最大射程（雅尔姆）。</summary>
    public const float DefaultRangedMaxRangeYalms = 25.0f;
    /// <summary>黑魔纹有效保纹半径（雅尔姆）。</summary>
    public const float DefaultLeyLinesRadiusYalms = 2.85f;
    /// <summary>默认近战出环瞬时断档惩罚（远大于软余量上限，严守零 DPS 损失原则）。</summary>
    public const float DefaultMeleeOutOfRangeCliff = 14.0f;
    /// <summary>默认远程出环瞬时断档惩罚。</summary>
    public const float DefaultRangedOutOfRangeCliff = 10.0f;
    /// <summary>默认读条被打断惩罚（远大于软余量上限）。</summary>
    public const float DefaultCastInterruptPenalty = 22.0f;
    /// <summary>默认软边缘余量上限（严格小于断近战/断读条惩罚，绝不为额外安全余量牺牲 DPS）。</summary>
    public const float DefaultMaxSoftMarginPenalty = 1.5f;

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
    /// <summary>攻击目标目标圈半径（雅尔姆）。</summary>
    public float TargetHitboxRadiusYalms { get; init; }
    /// <summary>近战额外延伸距离（雅尔姆；&lt;= 0 时取默认 3.0y）。</summary>
    public float MeleeReachYalms { get; init; }
    /// <summary>远程/法系最大攻击距离（雅尔姆；&lt;= 0 时取默认 25.0y）。</summary>
    public float RangedMaxRangeYalms { get; init; }
    /// <summary>期望最小攻击半径（雅尔姆；避免完全重合目标圆心导致身位抖动）。</summary>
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
    /// <summary>真北可用权重 [0..1]（0 = 无真北充能，强化走身位权重；1 = 真北充能充裕/已激活，大幅降低硬走身位权重）。</summary>
    public float TrueNorthAvailableWeight { get; init; }

    /// <summary>玩家当前是否正在硬读条。</summary>
    public bool IsCasting { get; init; }
    /// <summary>当前读条剩余时间（秒）。</summary>
    public float RemainingCastSec { get; init; }
    /// <summary>不打断读条可滑步覆盖的距离上限（雅尔姆）。</summary>
    public float SlidecastReachYalms { get; init; }
    /// <summary>被迫打断当前读条的惩罚权重。</summary>
    public float CastInterruptPenalty { get; init; }

    /// <summary>是否存在需要尽量留驻的增益地面锚点（如黑魔纹、庇护所、野战治疗阵）。</summary>
    public bool HasBeneficialAnchor { get; init; }
    /// <summary>增益地面锚点中心坐标 XZ。</summary>
    public Vector2 BeneficialAnchorCenterXZ { get; init; }
    /// <summary>增益地面锚点有效半径（雅尔姆）。</summary>
    public float BeneficialAnchorRadiusYalms { get; init; }
    /// <summary>离开增益地面锚点的惩罚权重。</summary>
    public float BeneficialAnchorWeight { get; init; }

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

    /// <summary>软边缘安全余量阈值（雅尔姆）。</summary>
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

    /// <summary>构造近战战斗输出价值场（自动配置 <c>hitbox + 3y</c> 攻击环与真北耦合身位权重）。</summary>
    public static CombatValueField CreateMelee(
        Vector2 targetPosXZ,
        float targetHitboxRadiusYalms,
        float targetFacingRad = 0f,
        PositionalSide desiredPositional = PositionalSide.Any,
        float trueNorthAvailableWeight = 0f,
        float meleeReachYalms = DefaultMeleeReachYalms,
        bool targetIsOmnidirectional = false,
        float softMarginYalms = 0.75f) => new()
    {
        IsActive = true,
        RangeProfile = CombatRangeProfile.Melee,
        HasCombatTarget = true,
        TargetPositionXZ = targetPosXZ,
        TargetFacingRad = targetFacingRad,
        TargetHitboxRadiusYalms = MathF.Max(0f, targetHitboxRadiusYalms),
        MeleeReachYalms = meleeReachYalms > 0f ? meleeReachYalms : DefaultMeleeReachYalms,
        MinPreferredRangeYalms = desiredPositional == PositionalSide.Any || targetIsOmnidirectional ? 0f : 0.35f,
        MoveDistanceWeight = 1.0f,
        OutOfRangeSlopeWeight = 4.5f,
        OutOfRangeCliffPenalty = DefaultMeleeOutOfRangeCliff,
        DesiredPositional = desiredPositional,
        TargetIsOmnidirectional = targetIsOmnidirectional,
        BasePositionalWeight = 2.5f,
        TrueNorthAvailableWeight = Math.Clamp(trueNorthAvailableWeight, 0f, 1f),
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
        float softMarginYalms = 0.75f) => new()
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
        Stage1CostToGoWeight = 0.85f,
        SoftMarginYalms = MathF.Max(0f, softMarginYalms),
        SoftMarginWeight = 1.2f,
        MaxSoftMarginPenalty = DefaultMaxSoftMarginPenalty
    };

    /// <summary>构造法系/治疗读条职业战斗输出价值场（含滑步距离预算与可选黑魔纹/庇护所锚点）。</summary>
    public static CombatValueField CreateCaster(
        Vector2 targetPosXZ,
        float targetHitboxRadiusYalms,
        bool isCasting,
        float remainingCastSec,
        float slidecastReachYalms,
        bool hasBeneficialAnchor = false,
        Vector2 beneficialAnchorCenterXZ = default,
        float beneficialAnchorRadiusYalms = DefaultLeyLinesRadiusYalms,
        float beneficialAnchorWeight = 50.0f,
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
        HasBeneficialAnchor = hasBeneficialAnchor,
        BeneficialAnchorCenterXZ = beneficialAnchorCenterXZ,
        BeneficialAnchorRadiusYalms = MathF.Max(0.25f, beneficialAnchorRadiusYalms),
        BeneficialAnchorWeight = MathF.Max(0f, beneficialAnchorWeight),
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

    /// <summary>附加增益地面锚点配置（如黑魔纹/庇护所/野战治疗阵）。</summary>
    public CombatValueField WithBeneficialAnchor(
        Vector2 centerXZ,
        float radiusYalms,
        float weight = 8.0f) => this with
    {
        HasBeneficialAnchor = radiusYalms > 0.1f,
        BeneficialAnchorCenterXZ = centerXZ,
        BeneficialAnchorRadiusYalms = MathF.Max(0.1f, radiusYalms),
        BeneficialAnchorWeight = MathF.Max(0f, weight)
    };

    /// <summary>计算耦合真北可用状态后的有效身位权重（无真北时增强，有真北充能时显著降低）。</summary>
    public float ComputeEffectivePositionalWeight()
    {
        if (!IsActive || !HasCombatTarget || RangeProfile != CombatRangeProfile.Melee
            || TargetIsOmnidirectional || DesiredPositional == PositionalSide.Any || BasePositionalWeight <= 0f)
        {
            return 0f;
        }

        var tn = Math.Clamp(TrueNorthAvailableWeight, 0f, 1f);
        // tn = 0（无真北）-> 1.35 * base；tn = 0.5 -> 0.75 * base；tn = 1（真北可用/生效）-> 0.15 * base
        return BasePositionalWeight * (1.35f - (1.20f * tn));
    }

    /// <summary>判断候选点是否处于当前攻击环内。</summary>
    public bool IsWithinAttackRange(Vector2 candidate)
    {
        if (!IsActive || !HasCombatTarget)
            return true;
        return Vector2.Distance(candidate, TargetPositionXZ) <= EffectiveMaxAttackRangeYalms + 0.02f;
    }

    /// <summary>判断候选点是否处于增益地面锚点内。</summary>
    public bool IsWithinBeneficialAnchor(Vector2 candidate)
    {
        if (!IsActive || !HasBeneficialAnchor)
            return true;
        return Vector2.Distance(candidate, BeneficialAnchorCenterXZ) <= BeneficialAnchorRadiusYalms + 0.02f;
    }

    /// <summary>判断候选点是否处于期望身位扇区内（无身位要求或全向目标返回 true）。</summary>
    public bool IsWithinPositionalSector(Vector2 candidate) =>
        ComputePositionalAngleError(candidate) <= 0.01f;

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
        float pathLengthOverrideYalms = -1f) =>
        EvaluateBreakdown(candidate, selfPos, minHazardSdf, stage1CostToGo, extraPenalty, pathLengthOverrideYalms).TotalCost;

    /// <summary>评估候选点的全部分项输出代价明细（零堆分配）。</summary>
    public CombatValueBreakdown EvaluateBreakdown(
        Vector2 candidate,
        Vector2 selfPos,
        float minHazardSdf,
        float stage1CostToGo = 0f,
        float extraPenalty = 0f,
        float pathLengthOverrideYalms = -1f)
    {
        if (!IsActive)
            return new CombatValueBreakdown { ExtraCost = extraPenalty };

        var moveDist = pathLengthOverrideYalms >= 0f ? pathLengthOverrideYalms : Vector2.Distance(candidate, selfPos);
        var moveWeight = MoveDistanceWeight > 0f ? MoveDistanceWeight : 1.0f;
        var moveCost = moveWeight * moveDist;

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

        // 2. 身位扇区（耦合真北可用权重）
        var posCost = 0f;
        var effPosWeight = ComputeEffectivePositionalWeight();
        if (effPosWeight > 0f)
        {
            var angleErr = ComputePositionalAngleError(candidate);
            if (angleErr > 0.01f)
                posCost = effPosWeight * (1.2f + angleErr);
        }

        // 3. 读条滑步保持 + 增益地面锚点（黑魔纹/庇护所）
        var castAnchorCost = 0f;
        if (IsCasting && moveDist > 0.05f)
        {
            var castPenalty = CastInterruptPenalty > 0f ? CastInterruptPenalty : DefaultCastInterruptPenalty;
            if (SlidecastReachYalms <= 0.05f || moveDist > SlidecastReachYalms + 0.02f)
                castAnchorCost += castPenalty + (MathF.Max(0f, moveDist - SlidecastReachYalms) * 2.5f);
            else
                castAnchorCost += moveDist * 0.35f;
        }

        var insideAnchor = false;
        if (HasBeneficialAnchor && BeneficialAnchorRadiusYalms > 0.1f)
        {
            var anchorDist = Vector2.Distance(candidate, BeneficialAnchorCenterXZ);
            if (anchorDist <= BeneficialAnchorRadiusYalms + 0.02f)
            {
                insideAnchor = true;
            }
            else
            {
                var anchorExcess = anchorDist - BeneficialAnchorRadiusYalms;
                var anchorW = BeneficialAnchorWeight > 0f ? BeneficialAnchorWeight : 8.0f;
                castAnchorCost += anchorW + (anchorExcess * 2.0f);
            }
        }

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

        // 6. 软边缘余量（严格服从零 DPS 损失原则：上限有界，永不将近战推离攻击环或打断读条/破黑魔纹）
        var softCost = 0f;
        if (SoftMarginWeight > 0f && SoftMarginYalms > 0f && minHazardSdf < SoftMarginYalms)
        {
            var deficit = SoftMarginYalms - MathF.Max(0f, minHazardSdf);
            var maxSoft = MaxSoftMarginPenalty > 0f ? MaxSoftMarginPenalty : DefaultMaxSoftMarginPenalty;
            var rawSoft = SoftMarginWeight * deficit * deficit;
            if (insideAnchor)
                rawSoft *= 0.15f;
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
            ExtraCost = extraPenalty
        };
    }

    /// <summary>计算候选点相对于期望身位扇区的角偏离量（弧度，扇区内返回 0）。</summary>
    public float ComputePositionalAngleError(Vector2 candidate)
    {
        if (!IsActive || !HasCombatTarget || RangeProfile != CombatRangeProfile.Melee
            || TargetIsOmnidirectional || DesiredPositional == PositionalSide.Any)
        {
            return 0f;
        }

        var delta = candidate - TargetPositionXZ;
        var len = delta.Length();
        if (len < 1e-4f)
            return 0.5f;

        var cosAngle = Math.Clamp(Vector2.Dot(HazardPrimitive.DirectionFromFacing(TargetFacingRad), delta / len), -1f, 1f);
        var angle = MathF.Acos(cosAngle);
        const float q = MathF.PI * 0.25f;
        const float tq = MathF.PI * 0.75f;
        return DesiredPositional switch
        {
            PositionalSide.Rear => MathF.Max(0f, tq - angle),
            PositionalSide.Flank => angle < q ? q - angle : (angle > tq ? angle - tq : 0f),
            _ => 0f
        };
    }

    /// <summary>向候选缓冲发射输出价值场的关键候选点（近战攻击环、身位中心、定向格挡安全侧与锚点内近点）。</summary>
    public int EmitValueCandidates(Vector2 selfPos, Span<Vector2> dest)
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
            var clampedR = Math.Clamp(len, MinPreferredRangeYalms, tightR);

            // 1. 距自身最近的攻击环内点
            AddUnique(dest, ref count, TargetPositionXZ + (dirToSelf * clampedR));

            if (IsMelee)
            {
                var fwd = HazardPrimitive.DirectionFromFacing(TargetFacingRad);
                var right = new Vector2(fwd.Y, -fwd.X);
                var ringR = MathF.Max(MinPreferredRangeYalms, maxR - 0.15f);

                if (!TargetIsOmnidirectional && DesiredPositional == PositionalSide.Rear)
                {
                    AddUnique(dest, ref count, TargetPositionXZ - (fwd * ringR));
                }
                else if (!TargetIsOmnidirectional && DesiredPositional == PositionalSide.Flank)
                {
                    AddUnique(dest, ref count, TargetPositionXZ + (right * ringR));
                    AddUnique(dest, ref count, TargetPositionXZ - (right * ringR));
                }

                // 8 方位近战攻击环采样，确保任何半场/扇形切割下都能命中安全近战边缘点。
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

        if (HasBeneficialAnchor && BeneficialAnchorRadiusYalms > 0.1f)
        {
            var toSelf = selfPos - BeneficialAnchorCenterXZ;
            var d = toSelf.Length();
            if (d > BeneficialAnchorRadiusYalms && d > 1e-5f)
                AddUnique(dest, ref count, BeneficialAnchorCenterXZ + ((toSelf / d) * MathF.Max(0.1f, BeneficialAnchorRadiusYalms - 0.08f)));
            AddUnique(dest, ref count, BeneficialAnchorCenterXZ);
        }

        return count;
    }

    /// <summary>计算输出价值场对位置 <paramref name="p"/> 的解析次梯度（引导 L2 精修靠拢近战环与身位）。</summary>
    public Vector2 ComputeGradient(Vector2 p, Vector2 selfPos)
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
        }

        if (HasBeneficialAnchor && BeneficialAnchorRadiusYalms > 0.1f)
        {
            var diffAnchor = p - BeneficialAnchorCenterXZ;
            var distAnchor = diffAnchor.Length();
            if (distAnchor > BeneficialAnchorRadiusYalms && distAnchor > 1e-4f)
                grad += (diffAnchor / distAnchor) * MathF.Min(10.0f, MathF.Max(2.0f, BeneficialAnchorWeight * 0.25f));
        }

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
