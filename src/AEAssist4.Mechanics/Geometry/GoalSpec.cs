using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>求解目标规约类型。</summary>
public enum GoalKind : byte
{
    /// <summary>无额外目标偏好。</summary>
    None = 0,
    /// <summary>固定坐标锚点。</summary>
    PointAnchor = 1,
    /// <summary>近战目标环。</summary>
    MeleeTargetRing = 2,
    /// <summary>远程射程圆。</summary>
    RangedCircle = 3,
    /// <summary>近战身位扇区。</summary>
    PositionalSector = 4,
    /// <summary>分摊/踩塔圆盘。</summary>
    SoakDisk = 5,
    /// <summary>亲信 NPC 软势场参考目标。</summary>
    NpcOracleGoal = 6
}

/// <summary>近战期望身位方向。</summary>
public enum PositionalSide : byte
{
    /// <summary>无身位要求。</summary>
    Any = 0,
    /// <summary>背面。</summary>
    Rear = 1,
    /// <summary>侧面。</summary>
    Flank = 2
}

/// <summary>零闭包值类型目标规约及连续代价函数求值器。</summary>
public readonly struct GoalSpec
{
    /// <summary>目标规约类型。</summary>
    public GoalKind Kind { get; init; }
    /// <summary>目标核心位置。</summary>
    public Vector2 TargetPosition { get; init; }
    /// <summary>目标朝向弧度。</summary>
    public float TargetFacingRadians { get; init; }
    /// <summary>期望最小距离。</summary>
    public float MinRangeYalms { get; init; }
    /// <summary>期望最大距离。</summary>
    public float MaxRangeYalms { get; init; }
    /// <summary>近战期望身位。</summary>
    public PositionalSide DesiredPositional { get; init; }
    /// <summary>位移代价权重。</summary>
    public float DistanceWeight { get; init; }
    /// <summary>射程/Uptime 惩罚权重。</summary>
    public float UptimeWeight { get; init; }
    /// <summary>身位惩罚权重。</summary>
    public float PositionalWeight { get; init; }
    /// <summary>贴边软安全裕度惩罚权重。</summary>
    public float EdgeSoftWeight { get; init; }
    /// <summary>贴边软裕度阈值。</summary>
    public float SoftMarginYalms { get; init; }
    /// <summary>目标到达死区半径。</summary>
    public float DeadbandYalms { get; init; }
    /// <summary>是否要求精确站位占格（为 false 时允许大范围宽松锚点）。</summary>
    public bool RequiresExactOccupancy { get; init; }
    /// <summary>目标求值时玩家是否处于活跃驻留锚点圆盘内。</summary>
    public bool IsInActiveStationAnchor { get; init; }
    /// <summary>目标绝对截止时刻（秒；0 或非有限值表示无截止死线）。</summary>
    public float DeadlineSec { get; init; }

    private readonly byte _requiredIslandIdPlusOne;

    /// <summary>要求所在平台岛屿 ID + 1（0 表示不限岛屿，1..255 对应岛屿 0..254；保证零初始化安全）。</summary>
    public byte RequiredIslandIdPlusOne
    {
        get => _requiredIslandIdPlusOne;
        init => _requiredIslandIdPlusOne = value;
    }

    /// <summary>要求所在平台岛屿 ID（<see cref="HazardStateCondition.AnyIsland"/> 表示不限岛屿）。</summary>
    public byte RequiredIslandId
    {
        get => _requiredIslandIdPlusOne == 0 ? HazardStateCondition.AnyIsland : (byte)(_requiredIslandIdPlusOne - 1);
        init => _requiredIslandIdPlusOne = value == HazardStateCondition.AnyIsland ? (byte)0 : (byte)(value + 1);
    }

    /// <summary>目标要求具备的遍历状态位掩码（必须全部具备）。</summary>
    public TraversalStateMask RequiredStateMask { get; init; }

    /// <summary>目标禁止具备的遍历状态位掩码（任意一位激活即违背）。</summary>
    public TraversalStateMask ForbiddenStateMask { get; init; }

    /// <summary>是否包含跨岛或遍历状态约束。</summary>
    public bool HasIslandOrStateRequirement =>
        _requiredIslandIdPlusOne != 0
        || RequiredStateMask != TraversalStateMask.None
        || ForbiddenStateMask != TraversalStateMask.None;

    /// <summary>判断给定平台岛屿与遍历状态是否满足本目标的非平面约束。</summary>
    public bool IsStateAndIslandSatisfied(byte currentIslandId, TraversalStateMask activeStateMask)
    {
        if (_requiredIslandIdPlusOne != 0 && currentIslandId != (byte)(_requiredIslandIdPlusOne - 1))
            return false;
        if (RequiredStateMask != TraversalStateMask.None && (activeStateMask & RequiredStateMask) != RequiredStateMask)
            return false;
        if (ForbiddenStateMask != TraversalStateMask.None && (activeStateMask & ForbiddenStateMask) != TraversalStateMask.None)
            return false;
        return true;
    }

    /// <summary>默认无目标规约。</summary>
    public static GoalSpec None(float softMarginYalms = 0.75f) => new()
    {
        Kind = GoalKind.None, DistanceWeight = 1.0f, EdgeSoftWeight = 2.0f,
        SoftMarginYalms = softMarginYalms, DeadbandYalms = 0.25f, RequiresExactOccupancy = false
    };

    /// <summary>创建固定点位锚点规约。</summary>
    public static GoalSpec CreatePointAnchor(
        Vector2 anchor,
        float deadbandYalms = 0.35f,
        float anchorWeight = 2.5f,
        float distanceWeight = 1.0f,
        bool requiresExactOccupancy = true) => new()
    {
        Kind = GoalKind.PointAnchor, TargetPosition = anchor, MaxRangeYalms = MathF.Max(0.1f, deadbandYalms),
        DistanceWeight = distanceWeight, UptimeWeight = anchorWeight, EdgeSoftWeight = 2.0f,
        SoftMarginYalms = 0.75f, DeadbandYalms = MathF.Max(0.1f, deadbandYalms),
        RequiresExactOccupancy = requiresExactOccupancy
    };

    /// <summary>创建近战目标攻击环规约。</summary>
    public static GoalSpec CreateMeleeTargetRing(Vector2 targetPos, float minRangeYalms, float maxRangeYalms, float uptimeWeight = 3.0f) => new()
    {
        Kind = GoalKind.MeleeTargetRing, TargetPosition = targetPos,
        MinRangeYalms = MathF.Max(0f, minRangeYalms), MaxRangeYalms = MathF.Max(minRangeYalms, maxRangeYalms),
        DistanceWeight = 1.0f, UptimeWeight = uptimeWeight, EdgeSoftWeight = 1.5f,
        SoftMarginYalms = 0.75f, DeadbandYalms = 0.25f
    };

    /// <summary>创建远程射程圆规约。</summary>
    public static GoalSpec CreateRangedCircle(Vector2 targetPos, float maxRangeYalms = 25f, float uptimeWeight = 2.0f) => new()
    {
        Kind = GoalKind.RangedCircle, TargetPosition = targetPos, MaxRangeYalms = MathF.Max(0f, maxRangeYalms),
        DistanceWeight = 1.0f, UptimeWeight = uptimeWeight, EdgeSoftWeight = 2.0f,
        SoftMarginYalms = 0.75f, DeadbandYalms = 0.25f
    };

    /// <summary>创建近战身位扇区规约。</summary>
    public static GoalSpec CreatePositionalSector(Vector2 targetPos, float targetFacingRadians, float minRangeYalms, float maxRangeYalms, PositionalSide desiredPositional, float uptimeWeight = 3.0f, float positionalWeight = 1.2f) => new()
    {
        Kind = GoalKind.PositionalSector, TargetPosition = targetPos, TargetFacingRadians = targetFacingRadians,
        MinRangeYalms = MathF.Max(0f, minRangeYalms), MaxRangeYalms = MathF.Max(minRangeYalms, maxRangeYalms),
        DesiredPositional = desiredPositional, DistanceWeight = 1.0f, UptimeWeight = uptimeWeight,
        PositionalWeight = positionalWeight, EdgeSoftWeight = 1.5f, SoftMarginYalms = 0.75f, DeadbandYalms = 0.25f
    };

    /// <summary>创建分摊或踩塔圆盘规约。</summary>
    public static GoalSpec CreateSoakDisk(Vector2 center, float effectiveRadiusYalms, float soakWeight = 12.0f) => new()
    {
        Kind = GoalKind.SoakDisk, TargetPosition = center, MaxRangeYalms = MathF.Max(0.1f, effectiveRadiusYalms),
        DistanceWeight = 1.0f, UptimeWeight = soakWeight, EdgeSoftWeight = 1.5f,
        SoftMarginYalms = 0.6f, DeadbandYalms = MathF.Max(0.1f, effectiveRadiusYalms),
        RequiresExactOccupancy = true
    };

    /// <summary>创建亲信 NPC 软势场参考目标。</summary>
    public static GoalSpec CreateNpcOracleGoal(Vector2 npcReferencePos, float oracleWeight = 0.35f, float deadbandYalms = 2.0f) => new()
    {
        Kind = GoalKind.NpcOracleGoal, TargetPosition = npcReferencePos, MaxRangeYalms = MathF.Max(0.5f, deadbandYalms),
        DistanceWeight = 0.15f, UptimeWeight = MathF.Max(0f, oracleWeight), EdgeSoftWeight = 2.0f,
        SoftMarginYalms = 0.75f, DeadbandYalms = MathF.Max(0.5f, deadbandYalms)
    };

    /// <summary>判断候选位置是否已满足当前目标要求。</summary>
    public bool IsSatisfiedAt(Vector2 pos) => IsSatisfiedAt(pos, IsInActiveStationAnchor);

    /// <summary>判断候选位置是否已满足当前目标要求（支持驻留锚点宽松容差）。</summary>
    public bool IsSatisfiedAt(Vector2 pos, bool inActiveStationAnchor) => Kind switch
    {
        GoalKind.None => true,
        GoalKind.PointAnchor when !RequiresExactOccupancy =>
            Vector2.Distance(pos, TargetPosition) <= ((inActiveStationAnchor || IsInActiveStationAnchor) ? 6.0f : 4.0f),
        GoalKind.PointAnchor or GoalKind.SoakDisk => Vector2.Distance(pos, TargetPosition) <= MathF.Max(DeadbandYalms, MaxRangeYalms) + 0.02f,
        GoalKind.NpcOracleGoal => UptimeWeight <= 0f || Vector2.Distance(pos, TargetPosition) <= DeadbandYalms,
        GoalKind.MeleeTargetRing or GoalKind.RangedCircle => Vector2.Distance(pos, TargetPosition) is var d && d <= MaxRangeYalms + 0.02f && d >= MathF.Max(0f, MinRangeYalms - 0.02f),
        GoalKind.PositionalSector => Vector2.Distance(pos, TargetPosition) is var d && d <= MaxRangeYalms + 0.02f && d >= MathF.Max(0f, MinRangeYalms - 0.02f) && ComputePositionalPenalty(pos) <= 0.01f,
        _ => true
    };

    /// <summary>计算连续目标代价函数。</summary>
    public float EvaluateCost(Vector2 candidate, Vector2 selfPos, float minHazardSdf, float extraPenalty = 0f)
    {
        var distCost = DistanceWeight * Vector2.Distance(candidate, selfPos);
        var rangePenalty = UptimeWeight * ComputeRangePenalty(candidate);
        var posPenalty = PositionalWeight * ComputePositionalPenalty(candidate);
        var edgePenalty = 0f;
        if (EdgeSoftWeight > 0f && SoftMarginYalms > 0f && minHazardSdf < SoftMarginYalms)
        {
            var deficit = SoftMarginYalms - MathF.Max(0f, minHazardSdf);
            edgePenalty = EdgeSoftWeight * deficit * deficit;
        }
        return distCost + rangePenalty + posPenalty + edgePenalty + extraPenalty;
    }

    /// <summary>计算距离/锚点惩罚项。</summary>
    public float ComputeRangePenalty(Vector2 candidate)
    {
        if (Kind == GoalKind.None)
            return 0f;
        var d = Vector2.Distance(candidate, TargetPosition);
        return Kind switch
        {
            GoalKind.PointAnchor when !RequiresExactOccupancy => MathF.Max(0f, d - MathF.Max(DeadbandYalms, IsInActiveStationAnchor ? 6.0f : 4.0f)),
            GoalKind.PointAnchor or GoalKind.NpcOracleGoal => MathF.Max(0f, d - DeadbandYalms),
            GoalKind.SoakDisk => d > MaxRangeYalms ? 10f + ((d - MaxRangeYalms) * 3f) : 0f,
            GoalKind.MeleeTargetRing or GoalKind.PositionalSector => MathF.Max(0f, d - MaxRangeYalms) + (MathF.Max(0f, MinRangeYalms - d) * 0.5f),
            GoalKind.RangedCircle => MathF.Max(0f, d - MaxRangeYalms),
            _ => 0f
        };
    }

    /// <summary>计算近战身位偏离惩罚项。</summary>
    public float ComputePositionalPenalty(Vector2 candidate)
    {
        if (Kind != GoalKind.PositionalSector || DesiredPositional == PositionalSide.Any)
            return 0f;
        var delta = candidate - TargetPosition;
        var len = delta.Length();
        if (len < 1e-4f)
            return 0.5f;
        var cosAngle = Math.Clamp(Vector2.Dot(HazardPrimitive.DirectionFromFacing(TargetFacingRadians), delta / len), -1f, 1f);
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

    /// <summary>向候选缓冲发射目标理想点。</summary>
    public int EmitGoalCandidates(Vector2 selfPos, Span<Vector2> dest)
    {
        var count = 0;
        switch (Kind)
        {
            case GoalKind.PointAnchor:
            case GoalKind.NpcOracleGoal:
                if (count < dest.Length) dest[count++] = TargetPosition;
                break;
            case GoalKind.SoakDisk:
            {
                if (count < dest.Length) dest[count++] = TargetPosition;
                var delta = selfPos - TargetPosition;
                var len = delta.Length();
                if (len > MaxRangeYalms && MaxRangeYalms > 0.1f && count < dest.Length)
                    dest[count++] = TargetPosition + ((delta / len) * (MaxRangeYalms * 0.9f));
                break;
            }
            case GoalKind.MeleeTargetRing:
            case GoalKind.RangedCircle:
            {
                var delta = selfPos - TargetPosition;
                var len = delta.Length();
                var idealR = Math.Clamp(len, MinRangeYalms, MaxRangeYalms);
                var dir = len > 1e-5f ? delta / len : new Vector2(0f, -1f);
                if (count < dest.Length) dest[count++] = TargetPosition + (dir * idealR);
                break;
            }
            case GoalKind.PositionalSector:
            {
                var idealR = MathF.Max(MinRangeYalms, MaxRangeYalms - 0.3f);
                var fwd = HazardPrimitive.DirectionFromFacing(TargetFacingRadians);
                var right = new Vector2(fwd.Y, -fwd.X);
                if (DesiredPositional == PositionalSide.Rear && count < dest.Length)
                    dest[count++] = TargetPosition - (fwd * idealR);
                else if (DesiredPositional == PositionalSide.Flank)
                {
                    if (count < dest.Length) dest[count++] = TargetPosition + (right * idealR);
                    if (count < dest.Length) dest[count++] = TargetPosition - (right * idealR);
                }
                else if (count < dest.Length)
                {
                    var delta = selfPos - TargetPosition;
                    var len = delta.Length();
                    dest[count++] = TargetPosition + ((len > 1e-5f ? delta / len : -fwd) * idealR);
                }
                break;
            }
        }
        return count;
    }

    /// <summary>计算目标代价对位置 <paramref name="p"/> 的解析次梯度。</summary>
    public Vector2 ComputeGradient(Vector2 p, Vector2 selfPos)
    {
        var grad = Vector2.Zero;
        var diffSelf = p - selfPos;
        var distSelf = diffSelf.Length();
        if (distSelf > 1e-4f && DistanceWeight > 0f)
            grad += (diffSelf / distSelf) * DistanceWeight;

        if (Kind != GoalKind.None && UptimeWeight > 0f)
        {
            var diffTarget = p - TargetPosition;
            var distTarget = diffTarget.Length();
            if (distTarget > 1e-4f)
            {
                var unit = diffTarget / distTarget;
                var anchorDeadband = Kind == GoalKind.PointAnchor && !RequiresExactOccupancy
                    ? MathF.Max(DeadbandYalms, IsInActiveStationAnchor ? 6.0f : 4.0f)
                    : DeadbandYalms;
                if (Kind is GoalKind.PointAnchor or GoalKind.NpcOracleGoal && distTarget > anchorDeadband)
                    grad += unit * UptimeWeight;
                else if (Kind == GoalKind.SoakDisk && distTarget > MaxRangeYalms)
                    grad += unit * (UptimeWeight * 3f);
                else if (distTarget > MaxRangeYalms)
                    grad += unit * UptimeWeight;
                else if (Kind is GoalKind.MeleeTargetRing or GoalKind.PositionalSector && distTarget < MinRangeYalms)
                    grad -= unit * (UptimeWeight * 0.5f);
            }
        }

        if (Kind == GoalKind.PositionalSector && PositionalWeight > 0f && DesiredPositional != PositionalSide.Any)
        {
            const float eps = 0.02f;
            var gx = (ComputePositionalPenalty(p + new Vector2(eps, 0f)) - ComputePositionalPenalty(p - new Vector2(eps, 0f))) / (2f * eps);
            var gz = (ComputePositionalPenalty(p + new Vector2(0f, eps)) - ComputePositionalPenalty(p - new Vector2(0f, eps))) / (2f * eps);
            grad += new Vector2(gx, gz) * PositionalWeight;
        }
        return grad;
    }
}
