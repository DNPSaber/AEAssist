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
    NpcOracleGoal = 6,
    /// <summary>直线分摊定向走廊（起点 <c>TargetPosition</c>、方向 <c>TargetFacingRadians</c>、沿轴 <c>[MinRangeYalms, CorridorLengthYalms]</c>、半宽 <c>MaxRangeYalms</c>）。</summary>
    SoakCorridor = 7,
    /// <summary>远离目标点/禁区中心（要求距 <c>TargetPosition</c> 至少 <c>MinRangeYalms</c>）。</summary>
    StayOutside = 8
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
    /// <summary>移动分摊入区拉深半径或走廊内半宽（&gt; 0 时启用入区/驻留双阈值迟滞，防止停在边缘抖动）。</summary>
    public float EntryRadiusYalms { get; init; }
    /// <summary>直线分摊走廊沿射线最大有效长度（仅 <see cref="GoalKind.SoakCorridor"/> 使用）。</summary>
    public float CorridorLengthYalms { get; init; }
    /// <summary>动态分摊锚点实体 ID（0 表示静态目标；非 0 时供运动学速度前瞻使用）。</summary>
    public ulong TargetEntityId { get; init; }
    /// <summary>Explicit party stack eligible for an optional ally dash.</summary>
    public bool IsPartyStack { get; init; }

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

    /// <summary>
    /// 将游戏原始踩塔/圆盘承伤半径内收安全余量，避免角色停在名义边缘（如 r=4.0y 停在 d=3.998y）
    /// 因服务端位置同步容差漏踩；小半径（&lt;= 0.5y）保持原值不压缩到到达死区以下。
    /// </summary>
    public static float ComputeSafeSoakRadius(float rawRadiusYalms)
    {
        if (!float.IsFinite(rawRadiusYalms) || rawRadiusYalms <= 0.5f)
            return MathF.Max(0.35f, float.IsFinite(rawRadiusYalms) ? rawRadiusYalms : 0.5f);
        var innerMargin = Math.Clamp(rawRadiusYalms * 0.15f, 0.30f, 0.55f);
        return MathF.Max(0.35f, rawRadiusYalms - innerMargin);
    }

    /// <summary>创建分摊或踩塔圆盘规约。</summary>
    public static GoalSpec CreateSoakDisk(Vector2 center, float effectiveRadiusYalms, float soakWeight = 12.0f) => new()
    {
        Kind = GoalKind.SoakDisk, TargetPosition = center, MaxRangeYalms = MathF.Max(0.1f, effectiveRadiusYalms),
        DistanceWeight = 1.0f, UptimeWeight = soakWeight, EdgeSoftWeight = 1.5f,
        SoftMarginYalms = 0.6f, DeadbandYalms = MathF.Max(0.1f, effectiveRadiusYalms),
        RequiresExactOccupancy = true
    };

    /// <summary>
    /// 创建带入区/驻留双阈值迟滞的移动队友分摊圆盘：
    /// 原地已在 <paramref name="stayRadiusYalms"/> 内时保持不动，需要走入时拉深至 <paramref name="entryRadiusYalms"/> 以内避免贴边追跑。
    /// </summary>
    public static GoalSpec CreateStackDisk(
        Vector2 center,
        float stayRadiusYalms,
        float entryRadiusYalms = 0f,
        float soakWeight = 8.0f,
        ulong targetEntityId = 0UL)
    {
        var stayR = MathF.Max(1.0f, stayRadiusYalms);
        var defaultEntry = Math.Clamp(stayR * 0.40f, 0.35f, MathF.Max(0.35f, stayR - 0.50f));
        var entryR = entryRadiusYalms > 0f ? Math.Clamp(entryRadiusYalms, 0.25f, stayR) : defaultEntry;
        return new GoalSpec
        {
            Kind = GoalKind.SoakDisk,
            TargetPosition = center,
            MaxRangeYalms = stayR,
            DeadbandYalms = stayR,
            EntryRadiusYalms = entryR,
            TargetEntityId = targetEntityId,
            DistanceWeight = 1.0f,
            UptimeWeight = soakWeight,
            EdgeSoftWeight = 1.5f,
            SoftMarginYalms = 0.6f,
            RequiresExactOccupancy = true
        };
    }

    /// <summary>创建直线分摊定向走廊规约（沿轴任意安全段均满足，入区时垂直拉向中轴线）。</summary>
    public static GoalSpec CreateSoakCorridor(
        Vector2 originXZ,
        float facingRadians,
        float minAlongYalms,
        float maxAlongYalms,
        float halfWidthYalms,
        float entryHalfWidthYalms = 0f,
        float soakWeight = 8.0f,
        ulong targetEntityId = 0UL)
    {
        var halfW = MathF.Max(1.0f, halfWidthYalms);
        var minA = MathF.Max(0.5f, minAlongYalms);
        var maxA = MathF.Max(minA + 1.0f, maxAlongYalms);
        var defaultEntry = Math.Clamp(halfW * 0.40f, 0.35f, MathF.Max(0.35f, halfW - 0.50f));
        var entryW = entryHalfWidthYalms > 0f ? Math.Clamp(entryHalfWidthYalms, 0.25f, halfW) : defaultEntry;
        return new GoalSpec
        {
            Kind = GoalKind.SoakCorridor,
            TargetPosition = originXZ,
            TargetFacingRadians = facingRadians,
            MinRangeYalms = minA,
            CorridorLengthYalms = maxA,
            MaxRangeYalms = halfW,
            DeadbandYalms = halfW,
            EntryRadiusYalms = entryW,
            TargetEntityId = targetEntityId,
            DistanceWeight = 1.0f,
            UptimeWeight = soakWeight,
            EdgeSoftWeight = 1.5f,
            SoftMarginYalms = 0.6f,
            RequiresExactOccupancy = true
        };
    }

    /// <summary>按直线起点与被点名队友位置创建直线分摊走廊规约（起点与目标重合时自动退化为分摊圆盘）。</summary>
    public static GoalSpec CreateLineStackCorridor(
        Vector2 originXZ,
        Vector2 targetXZ,
        float halfWidthYalms,
        float lengthYalms = 0f,
        float minAlongYalms = 1.5f,
        float entryHalfWidthYalms = 0f,
        float soakWeight = 8.0f,
        ulong targetEntityId = 0UL)
    {
        var delta = targetXZ - originXZ;
        var dist = delta.Length();
        var halfW = MathF.Max(1.0f, halfWidthYalms);
        if (dist < 1e-3f)
            return CreateStackDisk(targetXZ, halfW, entryHalfWidthYalms, soakWeight, targetEntityId);

        var facing = MechanicsMath.FacingFromDirection(delta);
        var minA = minAlongYalms > 0f ? minAlongYalms : 1.5f;
        var maxA = lengthYalms > minA ? lengthYalms : MathF.Max(minA + 2.0f, dist + 4.0f);
        return CreateSoakCorridor(originXZ, facing, minA, maxA, halfW, entryHalfWidthYalms, soakWeight, targetEntityId);
    }

    /// <summary>创建亲信 NPC 软势场参考目标。</summary>
    public static GoalSpec CreateNpcOracleGoal(Vector2 npcReferencePos, float oracleWeight = 0.35f, float deadbandYalms = 2.0f) => new()
    {
        Kind = GoalKind.NpcOracleGoal, TargetPosition = npcReferencePos, MaxRangeYalms = MathF.Max(0.5f, deadbandYalms),
        DistanceWeight = 0.15f, UptimeWeight = MathF.Max(0f, oracleWeight), EdgeSoftWeight = 2.0f,
        SoftMarginYalms = 0.75f, DeadbandYalms = MathF.Max(0.5f, deadbandYalms)
    };

    /// <summary>创建远离目标点/禁区中心的排斥目标规约（要求距 <paramref name="center"/> 至少 <paramref name="minDistanceYalms"/>）。</summary>
    public static GoalSpec CreateStayOutside(
        Vector2 center,
        float minDistanceYalms,
        float weight = 8.0f,
        ulong targetEntityId = 0UL)
    {
        var minR = MathF.Max(0.5f, minDistanceYalms);
        return new GoalSpec
        {
            Kind = GoalKind.StayOutside,
            TargetPosition = center,
            MinRangeYalms = minR,
            MaxRangeYalms = float.PositiveInfinity,
            DeadbandYalms = 0.25f,
            TargetEntityId = targetEntityId,
            DistanceWeight = 1.0f,
            UptimeWeight = MathF.Max(0.1f, weight),
            EdgeSoftWeight = 1.5f,
            SoftMarginYalms = 0.6f,
            RequiresExactOccupancy = false
        };
    }

    /// <summary>判断候选位置是否已满足当前目标要求。</summary>
    public bool IsSatisfiedAt(Vector2 pos) => IsSatisfiedAt(pos, IsInActiveStationAnchor);

    /// <summary>判断候选位置是否已满足当前目标要求（支持驻留锚点宽松容差）。</summary>
    public bool IsSatisfiedAt(Vector2 pos, bool inActiveStationAnchor) => Kind switch
    {
        GoalKind.None => true,
        GoalKind.PointAnchor when !RequiresExactOccupancy =>
            Vector2.Distance(pos, TargetPosition) <= ((inActiveStationAnchor || IsInActiveStationAnchor) ? 6.0f : 4.0f),
        GoalKind.PointAnchor or GoalKind.SoakDisk => Vector2.Distance(pos, TargetPosition) <= MathF.Max(DeadbandYalms, MaxRangeYalms) + 0.02f,
        GoalKind.SoakCorridor => IsInsideCorridor(pos),
        GoalKind.StayOutside => Vector2.Distance(pos, TargetPosition) >= MathF.Max(0f, MinRangeYalms - 0.02f),
        GoalKind.NpcOracleGoal => UptimeWeight <= 0f || Vector2.Distance(pos, TargetPosition) <= DeadbandYalms,
        GoalKind.MeleeTargetRing or GoalKind.RangedCircle => Vector2.Distance(pos, TargetPosition) is var d && d <= MaxRangeYalms + 0.02f && d >= MathF.Max(0f, MinRangeYalms - 0.02f),
        GoalKind.PositionalSector => Vector2.Distance(pos, TargetPosition) is var d && d <= MaxRangeYalms + 0.02f && d >= MathF.Max(0f, MinRangeYalms - 0.02f) && ComputePositionalPenalty(pos) <= 0.01f,
        _ => true
    };

    /// <summary>计算连续目标代价函数。</summary>
    public float EvaluateCost(Vector2 candidate, Vector2 selfPos, float minHazardSdf, float extraPenalty = 0f)
    {
        var effDistWeight = Kind == GoalKind.None && DistanceWeight <= 0f ? 1.0f : DistanceWeight;
        var distCost = effDistWeight * Vector2.Distance(candidate, selfPos);
        var rangePenalty = UptimeWeight * ComputeRangePenalty(candidate);
        var posPenalty = PositionalWeight * ComputePositionalPenalty(candidate);
        var edgePenalty = 0f;
        if (EdgeSoftWeight > 0f && SoftMarginYalms > 0f && minHazardSdf < SoftMarginYalms)
        {
            var deficit = SoftMarginYalms - MathF.Max(0f, minHazardSdf);
            edgePenalty = EdgeSoftWeight * deficit * deficit;
        }
        return distCost + rangePenalty + posPenalty + edgePenalty + ComputeInnerPullPenalty(candidate) + extraPenalty;
    }

    /// <summary>计算移动分摊/直线走廊的入区拉深软代价（仅在已满足外边界但偏离内核心区时生效，用于抵消贴边停步）。</summary>
    public float ComputeInnerPullPenalty(Vector2 candidate)
    {
        if (EntryRadiusYalms <= 0f)
            return 0f;

        if (Kind == GoalKind.SoakDisk)
        {
            var d = Vector2.Distance(candidate, TargetPosition);
            if (d <= MaxRangeYalms + 0.02f && d > EntryRadiusYalms)
                return 2.5f * (d - EntryRadiusYalms);
            return 0f;
        }

        if (Kind == GoalKind.SoakCorridor)
        {
            ProjectOntoCorridor(candidate, out var along, out var lateral, out _, out _);
            if (along < MinRangeYalms - 0.02f || along > CorridorLengthYalms + 0.02f || MathF.Abs(lateral) > MaxRangeYalms + 0.02f)
                return 0f;

            var latExcess = MathF.Max(0f, MathF.Abs(lateral) - EntryRadiusYalms);
            var endBuffer = MathF.Min(0.75f, (CorridorLengthYalms - MinRangeYalms) * 0.25f);
            var endExcess = MathF.Max(0f, MathF.Max((MinRangeYalms + endBuffer) - along, along - (CorridorLengthYalms - endBuffer)));
            return (2.5f * latExcess) + (1.5f * endExcess);
        }

        return 0f;
    }

    /// <summary>将坐标投影到直线分摊走廊的局部（沿轴、横向）坐标系。</summary>
    internal void ProjectOntoCorridor(Vector2 pos, out float along, out float lateral, out Vector2 fwd, out Vector2 right)
    {
        fwd = HazardPrimitive.DirectionFromFacing(TargetFacingRadians);
        right = new Vector2(-fwd.Y, fwd.X);
        var rel = pos - TargetPosition;
        along = Vector2.Dot(rel, fwd);
        lateral = Vector2.Dot(rel, right);
    }

    private bool IsInsideCorridor(Vector2 pos)
    {
        ProjectOntoCorridor(pos, out var along, out var lateral, out _, out _);
        return along >= MinRangeYalms - 0.02f
            && along <= CorridorLengthYalms + 0.02f
            && MathF.Abs(lateral) <= MaxRangeYalms + 0.02f;
    }

    private float ComputeCorridorViolation(Vector2 pos)
    {
        ProjectOntoCorridor(pos, out var along, out var lateral, out _, out _);
        var dAlong = along < MinRangeYalms
            ? MinRangeYalms - along
            : (along > CorridorLengthYalms ? along - CorridorLengthYalms : 0f);
        var dLat = MathF.Max(0f, MathF.Abs(lateral) - MaxRangeYalms);
        var dOut = MathF.Sqrt((dAlong * dAlong) + (dLat * dLat));
        return dOut > 0f ? 10f + (dOut * 3f) : 0f;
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
            GoalKind.SoakCorridor => ComputeCorridorViolation(candidate),
            GoalKind.StayOutside => d < MinRangeYalms ? 10f + ((MinRangeYalms - d) * 3f) : 0f,
            GoalKind.MeleeTargetRing or GoalKind.PositionalSector => MathF.Max(0f, d - MaxRangeYalms) + (MathF.Max(0f, MinRangeYalms - d) * 0.5f),
            GoalKind.RangedCircle => MathF.Max(0f, d - MaxRangeYalms),
            _ => 0f
        };
    }

    /// <summary>计算近战身位偏离惩罚项（含 8° 安全内缩，避免停在 45°/135° 交界线上）。</summary>
    public float ComputePositionalPenalty(Vector2 candidate)
    {
        if (Kind != GoalKind.PositionalSector || DesiredPositional == PositionalSide.Any)
            return 0f;
        return CombatValueField.ComputeAngleErrorForSide(
            candidate, TargetPosition, TargetFacingRadians, DesiredPositional, CombatValueField.PositionalAngularInsetRad);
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
                if (EntryRadiusYalms > 0f)
                {
                    if (len > EntryRadiusYalms && count < dest.Length)
                        dest[count++] = TargetPosition + ((delta / len) * EntryRadiusYalms);
                    if (len > MaxRangeYalms * 0.75f && MaxRangeYalms > 0.1f && count < dest.Length)
                        dest[count++] = TargetPosition + ((delta / len) * (MaxRangeYalms * 0.75f));
                }
                else if (len > MaxRangeYalms && MaxRangeYalms > 0.1f && count < dest.Length)
                {
                    dest[count++] = TargetPosition + ((delta / len) * (MaxRangeYalms * 0.9f));
                }
                break;
            }
            case GoalKind.SoakCorridor:
            {
                ProjectOntoCorridor(selfPos, out var along, out var lateral, out var fwd, out var right);
                var endBuffer = MathF.Min(0.75f, (CorridorLengthYalms - MinRangeYalms) * 0.25f);
                var alongClamped = Math.Clamp(along, MinRangeYalms + endBuffer, CorridorLengthYalms - endBuffer);
                if (count < dest.Length)
                    dest[count++] = TargetPosition + (fwd * alongClamped);
                if (EntryRadiusYalms > 0f && MathF.Abs(lateral) > EntryRadiusYalms && count < dest.Length)
                {
                    var side = lateral >= 0f ? 1f : -1f;
                    dest[count++] = TargetPosition + (fwd * alongClamped) + (right * (side * EntryRadiusYalms));
                }
                var midAlong = Math.Clamp((MinRangeYalms + MathF.Min(CorridorLengthYalms, 14f)) * 0.5f, MinRangeYalms + endBuffer, CorridorLengthYalms - endBuffer);
                if (MathF.Abs(midAlong - alongClamped) > 0.5f && count < dest.Length)
                    dest[count++] = TargetPosition + (fwd * midAlong);
                break;
            }
            case GoalKind.StayOutside:
            {
                var rOut = MinRangeYalms + 0.5f;
                var delta = selfPos - TargetPosition;
                var len = delta.Length();
                if (len > 1e-4f && count < dest.Length)
                    dest[count++] = TargetPosition + ((delta / len) * rOut);
                for (var k = 0; k < 8 && count < dest.Length; k++)
                {
                    var ang = k * (MathF.PI * 0.25f);
                    var (sin, cos) = MathF.SinCos(ang);
                    dest[count++] = TargetPosition + new Vector2(sin * rOut, cos * rOut);
                }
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
                const float rearCorner = CombatValueField.PositionalCornerAngleRad + CombatValueField.PositionalAngularInsetRad + CombatValueField.PositionalCornerTargetExtraRad;
                const float flankCorner = CombatValueField.PositionalCornerAngleRad - CombatValueField.PositionalAngularInsetRad - CombatValueField.PositionalCornerTargetExtraRad;
                if (DesiredPositional == PositionalSide.Rear)
                {
                    if (count < dest.Length) dest[count++] = TargetPosition + (MechanicsMath.DirectionFromFacing(TargetFacingRadians + rearCorner) * idealR);
                    if (count < dest.Length) dest[count++] = TargetPosition + (MechanicsMath.DirectionFromFacing(TargetFacingRadians - rearCorner) * idealR);
                    if (count < dest.Length) dest[count++] = TargetPosition + (MechanicsMath.DirectionFromFacing(TargetFacingRadians + MathF.PI) * idealR);
                }
                else if (DesiredPositional == PositionalSide.Flank)
                {
                    if (count < dest.Length) dest[count++] = TargetPosition + (MechanicsMath.DirectionFromFacing(TargetFacingRadians + flankCorner) * idealR);
                    if (count < dest.Length) dest[count++] = TargetPosition + (MechanicsMath.DirectionFromFacing(TargetFacingRadians - flankCorner) * idealR);
                    if (count < dest.Length) dest[count++] = TargetPosition + (MechanicsMath.DirectionFromFacing(TargetFacingRadians + (MathF.PI * 0.5f)) * idealR);
                    if (count < dest.Length) dest[count++] = TargetPosition + (MechanicsMath.DirectionFromFacing(TargetFacingRadians - (MathF.PI * 0.5f)) * idealR);
                }
                else if (count < dest.Length)
                {
                    var delta = selfPos - TargetPosition;
                    var len = delta.Length();
                    dest[count++] = TargetPosition + ((len > 1e-5f ? delta / len : -HazardPrimitive.DirectionFromFacing(TargetFacingRadians)) * idealR);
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

        if (Kind == GoalKind.SoakCorridor)
        {
            ProjectOntoCorridor(p, out var along, out var lateral, out var fwd, out var right);
            var outGrad = Vector2.Zero;
            if (along < MinRangeYalms)
                outGrad -= fwd * (MinRangeYalms - along);
            else if (along > CorridorLengthYalms)
                outGrad += fwd * (along - CorridorLengthYalms);
            if (MathF.Abs(lateral) > MaxRangeYalms)
                outGrad += right * ((lateral >= 0f ? 1f : -1f) * (MathF.Abs(lateral) - MaxRangeYalms));

            var outLen = outGrad.Length();
            if (outLen > 1e-4f && UptimeWeight > 0f)
                grad += (outGrad / outLen) * (UptimeWeight * 3f);
            else if (EntryRadiusYalms > 0f && MathF.Abs(lateral) > EntryRadiusYalms)
                grad += right * ((lateral >= 0f ? 1f : -1f) * 2.5f);
        }
        else if (Kind == GoalKind.StayOutside && UptimeWeight > 0f)
        {
            var diffTarget = p - TargetPosition;
            var distTarget = diffTarget.Length();
            if (distTarget < MinRangeYalms)
            {
                var unit = distTarget > 1e-4f ? diffTarget / distTarget : Vector2.UnitX;
                grad -= unit * (UptimeWeight * 3f);
            }
        }
        else if (Kind != GoalKind.None && UptimeWeight > 0f)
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
                else if (Kind == GoalKind.SoakDisk && EntryRadiusYalms > 0f && distTarget > EntryRadiusYalms)
                    grad += unit * 2.5f;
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
