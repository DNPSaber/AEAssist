using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>危险原语几何形状类型（包含真实多边形与击退逆像）。</summary>
public enum HazardKind : byte
{
    /// <summary>圆形危险区。</summary>
    Circle = 0,
    /// <summary>月环危险区。</summary>
    Donut = 1,
    /// <summary>定向扇形危险区。</summary>
    Cone = 2,
    /// <summary>定向环形扇区危险区。</summary>
    DonutSector = 3,
    /// <summary>定向矩形。</summary>
    Rect = 4,
    /// <summary>十字形危险区。</summary>
    Cross = 5,
    /// <summary>线段胶囊危险区。</summary>
    Capsule = 6,
    /// <summary>击退解析逆像危险区。</summary>
    KnockbackPreImage = 7,
    /// <summary>真实多边形危险区（最多 8 顶点，精确射线/距离 SDF，不降级为外接圆）。</summary>
    Polygon = 8,
    /// <summary>视线遮挡（LoS）掩体危险区（全范围危险减去存活遮挡体后方安全阴影，仅占 1 个原语槽位）。</summary>
    LineOfSight = 9,
    /// <summary>弧形胶囊危险区（圆心 + 半径 Param1 + 半角 Param2 + 管道半宽 Param3）。</summary>
    ArcCapsule = 10
}

/// <summary>击退解析逆像子模式编码。</summary>
public enum KnockbackPreImageMode : byte
{
    /// <summary>圆形场地内径向击退。</summary>
    RadialInCircle = 0,
    /// <summary>圆形场地内定向击退。</summary>
    DirectionalInCircle = 1,
    /// <summary>矩形场地内定向击退。</summary>
    DirectionalInRect = 2,
    /// <summary>矩形场地内径向击退。</summary>
    RadialInRect = 3,
    /// <summary>左右分裂定向击退（两半平面各推向 +90° / -90°）。</summary>
    SplitLeftRight = 4
}

/// <summary>危险原语来源分类。</summary>
public enum HazardSourceKind : byte
{
    /// <summary>由纯 C# ECS 副本蓝图提交。</summary>
    Declarative = 0,
    /// <summary>由自定义 C# 副本脚本提交。</summary>
    Script = 1,
    /// <summary>由实体读条自动传感生成。</summary>
    AutoCast = 2,
    /// <summary>由通用战斗事件自动传感生成。</summary>
    AutoEvent = 3
}

/// <summary>
/// 零分配值类型危险原语。复用 Contracts 1-Lipschitz SDF 内核并支持真实 <see cref="HazardKind.Polygon"/>。
/// </summary>
public readonly struct HazardPrimitive
{
    /// <summary>原语稳定标识。</summary>
    public uint Id { get; init; }

    /// <summary>关联技能 ActionId（0 表示未知或非技能来源）。</summary>
    public uint ActionId { get; init; }

    /// <summary>危险原语来源分类。</summary>
    public HazardSourceKind SourceKind { get; init; }

    /// <summary>该危险原语是否仅在击退实际生效时成立（Plan A 防击退或已免疫时自动抑制，确认窗超时自动回退恢复）。</summary>
    public bool KnockbackDependent { get; init; }

    /// <summary>几何形状类别。</summary>
    public HazardKind Kind { get; init; }

    /// <summary>危险归属确定性层级。</summary>
    public HazardCertainty Certainty { get; init; }

    /// <summary>形状原点（X, Z）。</summary>
    public Vector2 Origin { get; init; }

    /// <summary>辅助二维参数（胶囊终点 / 击退场地中心）。</summary>
    public Vector2 SecondaryPoint { get; init; }

    /// <summary>朝向弧度（游戏约定 <c>(sin f, cos f)</c>）。</summary>
    public float FacingRadians { get; init; }

    /// <summary>主尺寸：半径 / 外径 / 前向长度 / 击退距离。</summary>
    public float Param1 { get; init; }

    /// <summary>次尺寸：内径 / 半角弧度 / 半宽 / 场地有效半径或半宽。</summary>
    public float Param2 { get; init; }

    /// <summary>第三尺寸：矩形后向长度 / 场地有效半长。</summary>
    public float Param3 { get; init; }

    /// <summary>多边形顶点内联缓冲（仅 <see cref="HazardKind.Polygon"/> 有效）。</summary>
    public Vector2Buffer8 PolygonVertices { get; init; }

    /// <summary>多边形有效顶点数（0..8）。</summary>
    public byte VertexCount { get; init; }

    /// <summary>击退逆像子模式。</summary>
    public KnockbackPreImageMode KnockbackMode { get; init; }

    /// <summary>危险生效起始时刻（秒）。</summary>
    public float StartSec { get; init; }

    /// <summary>危险生效结束时刻（秒）。</summary>
    public float EndSec { get; init; }

    /// <summary>是否处于移动或旋转状态。</summary>
    public bool IsMovingOrRotating { get; init; }

    /// <summary>运动参考基准时刻（秒）。</summary>
    public float MotionRefSec { get; init; }

    /// <summary>线速度（yalms/s）。</summary>
    public Vector2 LinearVelocity { get; init; }

    /// <summary>角速度（rad/s）。</summary>
    public float AngularVelocityRadPerSec { get; init; }

    /// <summary>引导者或归属实体 ID。</summary>
    public ulong OwnerEntityId { get; init; }

    /// <summary>危险权重。</summary>
    public float DangerWeight { get; init; }

    /// <summary>危险原语的遍历状态免疫/易伤与岛屿作用域条件。</summary>
    public HazardStateCondition StateCondition { get; init; }

    /// <summary>
    /// 是否抑制 P0 抢占边沿哈希中的 0.5y 连续坐标/速度抖动（仅限移动队友携带型分散/点名圈，禁止用于敌方读条与定向 AoE）。
    /// </summary>
    public bool SuppressSpatialPreemptionJitter { get; init; }

    /// <summary>精确击退逆像场地（用于 Composite 多洞与 ConvexPolygon 场地，避免退化为圆形近似）。</summary>
    public ArenaBounds PreImageArena { get; init; }

    /// <summary>击退逆像扩展物理语义（安全墙线段、停墙标记、最小距离与作用范围）。</summary>
    public KnockbackPreImageExtras KnockbackExtras { get; init; }

    /// <summary>视线遮挡阴影模式（仅 <see cref="HazardKind.LineOfSight"/> 有效）。</summary>
    public LineOfSightMode LoSMode { get; init; }

    /// <summary>视线遮挡存活遮挡体缓冲（仅 <see cref="HazardKind.LineOfSight"/> 有效）。</summary>
    public LineOfSightBlockerBuffer16 LoSBlockers { get; init; }

    /// <summary>有效视线遮挡体数量（0..16）。</summary>
    public byte LoSBlockerCount { get; init; }

    /// <summary>视线遮挡体内部是否本身安全。</summary>
    public bool LoSSafeInsideHitbox { get; init; }

    /// <summary>视线遮挡体内部是否不可穿越。</summary>
    public bool LoSBlockersImpassable { get; init; }

    /// <summary>遮挡体有效视线阴影半径相对碰撞半径的缩放系数（仅 <see cref="HazardKind.LineOfSight"/> 有效，0 或越界视为 1.0）。</summary>
    public float LoSBlockerShadowRadiusScale { get; init; }

    /// <summary>视线遮挡线段墙缓冲（仅 <see cref="HazardKind.LineOfSight"/> 有效，最多 8 条）。</summary>
    public LineOfSightSegmentBlockerBuffer8 LoSSegmentBlockers { get; init; }

    /// <summary>有效视线遮挡线段墙数量（0..8）。</summary>
    public byte LoSSegmentBlockerCount { get; init; }

    /// <summary>是否反转安全区语义（true = 形状内部安全，形状外部危险）。</summary>
    public bool IsInvertedSafeZone { get; init; }

    /// <summary>禁止瞬移穿越此几何的时间窗。普通地面危险保持默认空窗。</summary>
    public BlinkBarrier BlinkBarrier { get; init; }

    /// <summary>是否阻断击退/吸引滑行路径穿越（持久地面毒池/即死地形为 true，读条预告 AoE 为 false）。</summary>
    public bool BlocksKnockbackTransit { get; init; }

    /// <summary>是否为无离散快照的常驻规避危险（如非读条常驻追踪顺劈）：按 StartSec=nowSec 的持续危险参与路径/护栏避障，但不作为离散快照死线触发 alreadyMissedSnapshot。</summary>
    public bool IsContinuousAvoidance { get; init; }

    /// <summary>宿主与多波求解共用的朝向判定。即使 ID 相同，也不能合并指向不同区域的预告。</summary>
    public bool HasSameForecastOrientation(in HazardPrimitive other)
    {
        if (Kind != other.Kind)
            return false;
        if (Kind == HazardKind.Capsule)
            return Vector2.DistanceSquared(SecondaryPoint, other.SecondaryPoint) <= 0.15f * 0.15f;
        if (Kind == HazardKind.LineOfSight && LoSMode != other.LoSMode)
            return false;
        if (Kind is not (HazardKind.Cone or HazardKind.DonutSector or HazardKind.Rect or HazardKind.Cross or HazardKind.ArcCapsule)
            && !(Kind == HazardKind.LineOfSight && LoSMode == LineOfSightMode.Rect))
            return true;

        // 旋转原语在同一参考时刻比较，避免同向反转的两束射线在交汇时被合并。
        if (AngularVelocityRadPerSec != other.AngularVelocityRadPerSec)
            return false;
        var otherFacing = other.FacingRadians + AngularVelocityRadPerSec * (MotionRefSec - other.MotionRefSec);
        const float tolerance = 0.001f;
        var delta = MathF.Abs(MechanicsMath.AngleDelta(FacingRadians, otherFacing));
        if (delta <= tolerance)
            return true;

        // 十字形每 90 度重合，前后等长的矩形每 180 度重合。
        if (Kind == HazardKind.Cross)
            return MathF.Abs(delta - MathF.PI * 0.5f) <= tolerance || MathF.Abs(delta - MathF.PI) <= tolerance;
        return Kind == HazardKind.Rect && Param1 == Param3 && other.Param1 == other.Param3
            && MathF.Abs(delta - MathF.PI) <= tolerance;
    }

    /// <summary>创建圆形危险原语。</summary>
    public static HazardPrimitive CreateCircle(
        Vector2 origin, float radiusYalms, float startSec, float endSec,
        HazardCertainty certainty = HazardCertainty.DeterministicStatic,
        ulong ownerEntityId = 0, uint id = 0, float dangerWeight = 1f,
        bool isMoving = false, Vector2 linearVelocity = default, float motionRefSec = 0f) =>
        new()
        {
            Id = id, Kind = HazardKind.Circle, Certainty = certainty, Origin = origin,
            Param1 = MathF.Max(0f, radiusYalms), StartSec = startSec, EndSec = endSec,
            IsMovingOrRotating = isMoving || linearVelocity.LengthSquared() > 1e-8f,
            MotionRefSec = motionRefSec, LinearVelocity = linearVelocity,
            OwnerEntityId = ownerEntityId, DangerWeight = dangerWeight
        };

    /// <summary>创建月环危险原语。</summary>
    public static HazardPrimitive CreateDonut(
        Vector2 origin, float innerRadiusYalms, float outerRadiusYalms, float startSec, float endSec,
        HazardCertainty certainty = HazardCertainty.DeterministicStatic,
        ulong ownerEntityId = 0, uint id = 0, float dangerWeight = 1f,
        bool isMoving = false, Vector2 linearVelocity = default, float motionRefSec = 0f) =>
        new()
        {
            Id = id, Kind = HazardKind.Donut, Certainty = certainty, Origin = origin,
            Param1 = MathF.Max(0f, outerRadiusYalms),
            Param2 = Math.Clamp(innerRadiusYalms, 0f, MathF.Max(0f, outerRadiusYalms)),
            StartSec = startSec, EndSec = endSec,
            IsMovingOrRotating = isMoving || linearVelocity.LengthSquared() > 1e-8f,
            MotionRefSec = motionRefSec, LinearVelocity = linearVelocity,
            OwnerEntityId = ownerEntityId, DangerWeight = dangerWeight
        };

    /// <summary>创建定向扇形危险原语。</summary>
    public static HazardPrimitive CreateCone(
        Vector2 origin, float facingRadians, float radiusYalms, float halfAngleRadians, float startSec, float endSec,
        HazardCertainty certainty = HazardCertainty.DeterministicStatic,
        ulong ownerEntityId = 0, uint id = 0, float dangerWeight = 1f,
        bool isMovingOrRotating = false, float angularVelocityRadPerSec = 0f, float motionRefSec = 0f) =>
        new()
        {
            Id = id, Kind = HazardKind.Cone, Certainty = certainty, Origin = origin, FacingRadians = facingRadians,
            Param1 = MathF.Max(0f, radiusYalms), Param2 = Math.Clamp(halfAngleRadians, 0f, MathF.PI),
            StartSec = startSec, EndSec = endSec,
            IsMovingOrRotating = isMovingOrRotating || MathF.Abs(angularVelocityRadPerSec) > 1e-6f,
            MotionRefSec = motionRefSec, AngularVelocityRadPerSec = angularVelocityRadPerSec,
            OwnerEntityId = ownerEntityId, DangerWeight = dangerWeight
        };

    /// <summary>创建定向环形扇区危险原语。</summary>
    public static HazardPrimitive CreateDonutSector(
        Vector2 origin, float facingRadians, float innerRadiusYalms, float outerRadiusYalms, float halfAngleRadians,
        float startSec, float endSec,
        HazardCertainty certainty = HazardCertainty.DeterministicStatic,
        ulong ownerEntityId = 0, uint id = 0, float dangerWeight = 1f,
        bool isMovingOrRotating = false, float angularVelocityRadPerSec = 0f, float motionRefSec = 0f) =>
        new()
        {
            Id = id, Kind = HazardKind.DonutSector, Certainty = certainty, Origin = origin, FacingRadians = facingRadians,
            Param1 = MathF.Max(0f, outerRadiusYalms),
            Param2 = Math.Clamp(innerRadiusYalms, 0f, MathF.Max(0f, outerRadiusYalms)),
            Param3 = Math.Clamp(halfAngleRadians, 0f, MathF.PI),
            StartSec = startSec, EndSec = endSec,
            IsMovingOrRotating = isMovingOrRotating || MathF.Abs(angularVelocityRadPerSec) > 1e-6f,
            MotionRefSec = motionRefSec, AngularVelocityRadPerSec = angularVelocityRadPerSec,
            OwnerEntityId = ownerEntityId, DangerWeight = dangerWeight
        };

    /// <summary>创建定向矩形危险原语。</summary>
    public static HazardPrimitive CreateRect(
        Vector2 origin, float facingRadians, float lengthYalms, float halfWidthYalms, float backLengthYalms,
        float startSec, float endSec,
        HazardCertainty certainty = HazardCertainty.DeterministicStatic,
        ulong ownerEntityId = 0, uint id = 0, float dangerWeight = 1f,
        bool isMovingOrRotating = false, Vector2 linearVelocity = default,
        float angularVelocityRadPerSec = 0f, float motionRefSec = 0f) =>
        new()
        {
            Id = id, Kind = HazardKind.Rect, Certainty = certainty, Origin = origin, FacingRadians = facingRadians,
            Param1 = MathF.Max(0f, lengthYalms), Param2 = MathF.Max(0f, halfWidthYalms), Param3 = MathF.Max(0f, backLengthYalms),
            StartSec = startSec, EndSec = endSec,
            IsMovingOrRotating = isMovingOrRotating || linearVelocity.LengthSquared() > 1e-8f || MathF.Abs(angularVelocityRadPerSec) > 1e-6f,
            MotionRefSec = motionRefSec, LinearVelocity = linearVelocity, AngularVelocityRadPerSec = angularVelocityRadPerSec,
            OwnerEntityId = ownerEntityId, DangerWeight = dangerWeight
        };

    /// <summary>创建十字形危险原语。</summary>
    public static HazardPrimitive CreateCross(
        Vector2 origin, float facingRadians, float armLengthYalms, float halfWidthYalms, float startSec, float endSec,
        HazardCertainty certainty = HazardCertainty.DeterministicStatic,
        ulong ownerEntityId = 0, uint id = 0, float dangerWeight = 1f,
        bool isMovingOrRotating = false, float angularVelocityRadPerSec = 0f, float motionRefSec = 0f,
        Vector2 linearVelocity = default) =>
        new()
        {
            Id = id, Kind = HazardKind.Cross, Certainty = certainty, Origin = origin, FacingRadians = facingRadians,
            Param1 = MathF.Max(0f, armLengthYalms), Param2 = MathF.Max(0f, halfWidthYalms),
            StartSec = startSec, EndSec = endSec,
            IsMovingOrRotating = isMovingOrRotating || linearVelocity.LengthSquared() > 1e-8f || MathF.Abs(angularVelocityRadPerSec) > 1e-6f,
            MotionRefSec = motionRefSec, LinearVelocity = linearVelocity, AngularVelocityRadPerSec = angularVelocityRadPerSec,
            OwnerEntityId = ownerEntityId, DangerWeight = dangerWeight
        };

    /// <summary>创建线段胶囊危险原语。</summary>
    public static HazardPrimitive CreateCapsule(
        Vector2 start, Vector2 end, float halfWidthYalms, float startSec, float endSec,
        HazardCertainty certainty = HazardCertainty.DeterministicStatic,
        ulong ownerEntityId = 0, uint id = 0, float dangerWeight = 1f,
        bool isMoving = false, Vector2 linearVelocity = default, float motionRefSec = 0f) =>
        new()
        {
            Id = id, Kind = HazardKind.Capsule, Certainty = certainty, Origin = start, SecondaryPoint = end,
            Param1 = MathF.Max(0f, halfWidthYalms), StartSec = startSec, EndSec = endSec,
            IsMovingOrRotating = isMoving || linearVelocity.LengthSquared() > 1e-8f,
            MotionRefSec = motionRefSec, LinearVelocity = linearVelocity,
            OwnerEntityId = ownerEntityId, DangerWeight = dangerWeight
        };

    /// <summary>创建真实多边形危险原语（保留顶点缓冲，精确判定）。</summary>
    public static HazardPrimitive CreatePolygon(
        ReadOnlySpan<Vector2> vertices, float startSec, float endSec,
        HazardCertainty certainty = HazardCertainty.DeterministicStatic,
        ulong ownerEntityId = 0, uint id = 0, float dangerWeight = 1f,
        bool isMovingOrRotating = false, Vector2 linearVelocity = default,
        float angularVelocityRadPerSec = 0f, float motionRefSec = 0f)
    {
        var buffer = default(Vector2Buffer8);
        var count = Math.Min(vertices.Length, 8);
        var centroid = Vector2.Zero;
        for (var i = 0; i < count; i++)
        {
            buffer[i] = vertices[i];
            centroid += vertices[i];
        }
        if (count > 0)
            centroid /= count;
        var boundingR = PolygonGeometry.ComputeBoundingRadius(centroid, vertices[..count]);

        return new HazardPrimitive
        {
            Id = id, Kind = HazardKind.Polygon, Certainty = certainty, Origin = centroid,
            Param1 = boundingR, PolygonVertices = buffer, VertexCount = (byte)count,
            StartSec = startSec, EndSec = endSec,
            IsMovingOrRotating = isMovingOrRotating || linearVelocity.LengthSquared() > 1e-8f || MathF.Abs(angularVelocityRadPerSec) > 1e-6f,
            MotionRefSec = motionRefSec, LinearVelocity = linearVelocity, AngularVelocityRadPerSec = angularVelocityRadPerSec,
            OwnerEntityId = ownerEntityId, DangerWeight = dangerWeight
        };
    }

    /// <summary>创建击退解析逆像危险原语。</summary>
    public static HazardPrimitive CreateKnockbackPreImage(
        KnockbackPreImageMode mode, Vector2 originOrPushDir, Vector2 arenaCenter,
        float pushDistanceYalms, float arenaEffectiveParam1, float arenaEffectiveParam2,
        float arenaRotationRadians, float startSec, float endSec, uint id = 0, float dangerWeight = 2f) =>
        new()
        {
            Id = id, Kind = HazardKind.KnockbackPreImage, Certainty = HazardCertainty.DeterministicStatic,
            KnockbackMode = mode, Origin = originOrPushDir, SecondaryPoint = arenaCenter,
            FacingRadians = arenaRotationRadians,
            Param1 = mode is KnockbackPreImageMode.RadialInCircle or KnockbackPreImageMode.RadialInRect
                ? pushDistanceYalms
                : MathF.Max(0f, pushDistanceYalms),
            Param2 = MathF.Max(0f, arenaEffectiveParam1),
            Param3 = MathF.Max(0f, arenaEffectiveParam2),
            StartSec = startSec, EndSec = endSec, DangerWeight = dangerWeight
        };

    /// <summary>创建弧形胶囊危险原语（Param1=弧心距中心半径，Param2=半角弧度，Param3=管道半宽）。</summary>
    public static HazardPrimitive CreateArcCapsule(
        Vector2 origin, float facingRadians, float arcRadiusYalms, float halfAngleRad, float halfWidthYalms,
        float startSec, float endSec,
        HazardCertainty certainty = HazardCertainty.DeterministicStatic,
        ulong ownerEntityId = 0, uint id = 0, float dangerWeight = 1f,
        bool isMovingOrRotating = false, float angularVelocityRadPerSec = 0f, float motionRefSec = 0f) =>
        new()
        {
            Id = id, Kind = HazardKind.ArcCapsule, Certainty = certainty, Origin = origin, FacingRadians = facingRadians,
            Param1 = MathF.Max(0f, arcRadiusYalms),
            Param2 = Math.Clamp(halfAngleRad, 0f, MathF.PI),
            Param3 = MathF.Max(0f, halfWidthYalms),
            StartSec = startSec, EndSec = endSec,
            IsMovingOrRotating = isMovingOrRotating || MathF.Abs(angularVelocityRadPerSec) > 1e-6f,
            MotionRefSec = motionRefSec, AngularVelocityRadPerSec = angularVelocityRadPerSec,
            OwnerEntityId = ownerEntityId, DangerWeight = dangerWeight
        };

    /// <summary>创建视线遮挡（LoS）掩体危险原语（单原语表达全范围危险与多遮挡体阴影安全区）。</summary>
    public static HazardPrimitive CreateLineOfSight(in LineOfSightShelterSpec spec) =>
        new()
        {
            Id = spec.Id,
            Kind = HazardKind.LineOfSight,
            Certainty = HazardCertainty.DeterministicStatic,
            Origin = spec.OriginXZ,
            FacingRadians = spec.FacingRad,
            Param1 = MathF.Max(0.5f, spec.MaxRangeYalms),
            Param2 = spec.HalfWidthYalms > 0f ? spec.HalfWidthYalms : 0f,
            StartSec = spec.StartSec,
            EndSec = spec.EndSec,
            OwnerEntityId = spec.OwnerEntityId,
            DangerWeight = spec.DangerWeight > 0f ? spec.DangerWeight : 5f,
            LoSMode = spec.Mode,
            LoSBlockers = spec.Blockers,
            LoSBlockerCount = Math.Min(spec.BlockerCount, (byte)LineOfSightShelterSpec.MaxBlockers),
            LoSSafeInsideHitbox = spec.SafeInsideHitbox,
            LoSBlockersImpassable = spec.BlockersImpassable,
            LoSBlockerShadowRadiusScale = spec.BlockerShadowRadiusScale is > 0f and <= 1f ? spec.BlockerShadowRadiusScale : 1f,
            LoSSegmentBlockers = spec.SegmentBlockers,
            LoSSegmentBlockerCount = Math.Min(spec.SegmentBlockerCount, (byte)LineOfSightShelterSpec.MaxSegmentBlockers)
        };

    /// <summary>返回升级为指定确定性层级后的副本。</summary>
    public HazardPrimitive WithCertainty(HazardCertainty certainty) => this with { Certainty = certainty };

    /// <summary>返回按 <paramref name="timeSec"/> 平移/旋转后的瞬时原语快照。</summary>
    public HazardPrimitive AtTime(float timeSec)
    {
        if (!IsMovingOrRotating)
            return this;

        var dt = timeSec - MotionRefSec;
        if (MathF.Abs(dt) < 1e-6f)
            return this;

        var offset = LinearVelocity * dt;
        var dAngle = AngularVelocityRadPerSec * dt;
        var newOrigin = Origin + offset;
        var newPoly = PolygonVertices;
        if (Kind == HazardKind.Polygon && VertexCount > 0)
        {
            var count = Math.Min((int)VertexCount, 8);
            if (MathF.Abs(dAngle) > 1e-6f)
            {
                // 游戏朝向约定 (sin f, cos f)：顺时针增加弧度对应 (x*cos + z*sin, -x*sin + z*cos)。
                var (sin, cos) = MathF.SinCos(dAngle);
                for (var i = 0; i < count; i++)
                {
                    var rel = newPoly[i] - Origin;
                    var rot = new Vector2((rel.X * cos) + (rel.Y * sin), (-rel.X * sin) + (rel.Y * cos));
                    newPoly[i] = newOrigin + rot;
                }
            }
            else if (offset.LengthSquared() > 0f)
            {
                for (var i = 0; i < count; i++)
                    newPoly[i] += offset;
            }
        }

        return this with
        {
            Origin = newOrigin,
            SecondaryPoint = Kind == HazardKind.Capsule ? SecondaryPoint + offset : SecondaryPoint,
            FacingRadians = FacingRadians + dAngle,
            PolygonVertices = newPoly,
            MotionRefSec = timeSec
        };
    }

    /// <summary>精确有符号距离（负 = 危险区内，正 = 安全区外）。</summary>
    public float SignedDistance(Vector2 p)
    {
        var p3 = new Vector3(p.X, 0f, p.Y);
        var o3 = new Vector3(Origin.X, 0f, Origin.Y);
        var raw = Kind switch
        {
            HazardKind.Circle => new AoeCircle(o3, Param1).Distance(p3),
            HazardKind.Donut => new AoeDonut(o3, Param2, Param1).Distance(p3),
            HazardKind.Cone => new AoeCone(o3, FacingRadians, Param1, Param2).Distance(p3),
            HazardKind.DonutSector => new AoeDonutSector(o3, FacingRadians, Param2, Param1, Param3).Distance(p3),
            HazardKind.Rect => new AoeRect(o3, FacingRadians, Param1, Param2, Param3).Distance(p3),
            HazardKind.Cross => new AoeCross(o3, FacingRadians, Param1, Param2).Distance(p3),
            HazardKind.Capsule => new AoeCapsule(o3, new Vector3(SecondaryPoint.X, 0f, SecondaryPoint.Y), Param1).Distance(p3),
            HazardKind.KnockbackPreImage => SignedDistanceKnockbackPreImage(p),
            HazardKind.Polygon => SignedDistancePolygon(p),
            HazardKind.LineOfSight => SignedDistanceLineOfSight(p),
            HazardKind.ArcCapsule => SignedDistanceArcCapsule(p),
            _ => float.PositiveInfinity
        };
        return IsInvertedSafeZone ? -raw : raw;
    }

    private float SignedDistanceArcCapsule(Vector2 p)
    {
        var rel = p - Origin;
        var dist = rel.Length();
        var arcRadius = Param1;
        var halfAngle = Param2;
        var halfWidth = Param3;
        if (dist < 1e-5f)
            return arcRadius - halfWidth;

        var angDiff = MathF.Abs(MechanicsMath.AngleDelta(FacingRadians, MechanicsMath.FacingFromDirection(rel)));
        if (angDiff <= halfAngle)
            return MathF.Abs(dist - arcRadius) - halfWidth;

        var capA = Origin + (DirectionFromFacing(FacingRadians + halfAngle) * arcRadius);
        var capB = Origin + (DirectionFromFacing(FacingRadians - halfAngle) * arcRadius);
        var capDist = MathF.Min(Vector2.Distance(p, capA), Vector2.Distance(p, capB));
        return capDist - halfWidth;
    }

    private float SignedDistancePolygon(Vector2 p)
    {
        var count = Math.Min(VertexCount, (byte)8);
        var buf = PolygonVertices;
        Span<Vector2> verts = stackalloc Vector2[count];
        for (var i = 0; i < count; i++) verts[i] = buf[i];
        return PolygonGeometry.SignedDistanceOutside(p, verts);
    }

    /// <summary>计算给定时刻的有符号距离。</summary>
    public float SignedDistanceAt(Vector2 p, float timeSec) =>
        IsMovingOrRotating ? AtTime(timeSec).SignedDistance(p) : SignedDistance(p);

    internal float GetEscapeRadius(float margin) =>
        IsInvertedSafeZone ? MathF.Max(0f, Param1 - margin) : Param1 + margin;

    /// <summary>将点沿最短解析路径推到危险原语外侧。</summary>
    public Vector2 ProjectOutside(Vector2 p, float margin)
    {
        if (SignedDistance(p) >= margin)
            return p;

        Span<Vector2> candidates = stackalloc Vector2[8];
        var count = EmitEscapeProjections(p, margin, candidates);
        if (count == 0)
            return p;

        var best = candidates[0];
        var bestDistSq = float.PositiveInfinity;
        for (var i = 0; i < count; i++)
        {
            var c = candidates[i];
            if (SignedDistance(c) < margin - 1e-3f)
                continue;
            var dSq = Vector2.DistanceSquared(p, c);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                best = c;
            }
        }
        return float.IsFinite(bestDistSq) ? best : candidates[0];
    }

    /// <summary>枚举从 <paramref name="p"/> 逃离该原语的解析候选投影点。</summary>
    public int EmitEscapeProjections(Vector2 p, float margin, Span<Vector2> dest)
    {
        var count = 0;
        var m = MathF.Max(0f, margin);
        switch (Kind)
        {
            case HazardKind.Circle:
            {
                var delta = p - Origin;
                var len = delta.Length();
                var dir = len > 1e-6f ? delta / len : new Vector2(1f, 0f);
                AddIfRoom(dest, ref count, Origin + (dir * GetEscapeRadius(m)));
                break;
            }
            case HazardKind.Donut:
            {
                var delta = p - Origin;
                var len = delta.Length();
                var dir = len > 1e-6f ? delta / len : new Vector2(1f, 0f);
                if (IsInvertedSafeZone)
                {
                    var minSafe = Param2 + m;
                    var maxSafe = Param1 - m;
                    if (maxSafe >= minSafe)
                    {
                        AddIfRoom(dest, ref count, Origin + (dir * Math.Clamp(len, minSafe, maxSafe)));
                        AddIfRoom(dest, ref count, Origin + (dir * minSafe));
                        AddIfRoom(dest, ref count, Origin + (dir * maxSafe));
                    }
                    else
                    {
                        AddIfRoom(dest, ref count, Origin + (dir * (0.5f * (Param1 + Param2))));
                    }
                    break;
                }
                if (Param2 > m + 0.05f)
                    AddIfRoom(dest, ref count, Origin + (dir * MathF.Max(0f, Param2 - m)));
                else if (Param2 > m)
                    AddIfRoom(dest, ref count, Origin);
                AddIfRoom(dest, ref count, Origin + (dir * (Param1 + m)));
                break;
            }
            case HazardKind.Cone:
            case HazardKind.DonutSector:
            {
                var halfAngle = Kind == HazardKind.Cone ? Param2 : Param3;
                var innerR = Kind == HazardKind.DonutSector ? Param2 : 0f;
                var outerR = Param1;
                ToLocal(Origin, FacingRadians, p, out var fwd, out var side);
                var (edgeSin, edgeCos) = MathF.SinCos(halfAngle);
                var sinSafe = MathF.Max(0.15f, edgeSin);
                if (IsInvertedSafeZone)
                {
                    var maxSafeR = MathF.Max(0f, outerR - m);
                    var minApexR = halfAngle < MathF.PI - 1e-3f ? m / sinSafe : 0f;
                    var minSafeR = MathF.Max(innerR + m, minApexR);
                    var clampedR = maxSafeR >= minSafeR
                        ? Math.Clamp((p - Origin).Length(), minSafeR, maxSafeR)
                        : MathF.Max(0f, 0.5f * (innerR + outerR));
                    var curAngle = MathF.Atan2(side, fwd);
                    var safeHalfAngle = halfAngle < MathF.PI - 1e-3f && clampedR > m
                        ? MathF.Max(0f, halfAngle - MathF.Asin(Math.Clamp(m / clampedR, 0f, 1f)))
                        : halfAngle;
                    var clampedAngle = Math.Clamp(curAngle, -safeHalfAngle, safeHalfAngle);
                    var (cSin, cCos) = MathF.SinCos(clampedAngle);
                    AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, clampedR * cCos, clampedR * cSin));
                    AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, clampedR, 0f));
                    break;
                }
                var isWideCone = halfAngle > MathF.PI * 0.5f && halfAngle < MathF.PI - 1e-3f;
                // 宽扇形（半角 > 90°，edgeCos < 0）在 t 过小时沿边法线外推会跨越对称轴落入另一侧扇形内，
                // 须将 t 下界钳位至两外推边界交点 t_min = m * (-cos α) / sin α；
                // 当 t_min > outerR（小半径极宽扇形或大余量）时跳过侧边投影，避免 Math.Clamp(min > max) 抛异常，改由外弧与背面安全楔逃逸。
                var minT = isWideCone ? MathF.Max(innerR, m * (-edgeCos) / sinSafe) : innerR;
                if (minT <= outerR)
                {
                    for (var sign = -1; sign <= 1; sign += 2)
                    {
                        var s = side * sign;
                        var t = Math.Clamp((s * edgeSin) + (fwd * edgeCos), minT, outerR);
                        AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, (t * edgeCos) - (edgeSin * m), ((t * edgeSin) + (edgeCos * m)) * sign));
                    }
                }
                var delta = p - Origin;
                var len = delta.Length();
                var radialDir = len > 1e-6f ? delta / len : DirectionFromFacing(FacingRadians);
                AddIfRoom(dest, ref count, Origin + (radialDir * (outerR + m)));
                if (innerR > m + 0.05f)
                    AddIfRoom(dest, ref count, Origin + (radialDir * MathF.Max(0f, innerR - m)));
                else if (Kind == HazardKind.Cone)
                {
                    var backDir = -DirectionFromFacing(FacingRadians);
                    // 宽扇形背面安全楔垂直距两边的距离为 d * sin(π - α) = d * sin(α)，须除以 sin(α) 且不超出外弧安全距离。
                    var backDist = isWideCone ? MathF.Min((m / sinSafe) + 0.15f, outerR + m + 0.15f) : (m + 0.1f);
                    AddIfRoom(dest, ref count, Origin + (backDir * backDist));
                    if (isWideCone && backDist + 0.5f < outerR)
                        AddIfRoom(dest, ref count, Origin + (backDir * MathF.Min(outerR, backDist + 1.5f)));
                }
                break;
            }
            case HazardKind.Rect:
            {
                ToLocal(Origin, FacingRadians, p, out var fwd, out var side);
                if (IsInvertedSafeZone)
                {
                    var minFwd = -Param3 + m;
                    var maxFwd = Param1 - m;
                    var clampedFwd = maxFwd >= minFwd ? Math.Clamp(fwd, minFwd, maxFwd) : 0.5f * (Param1 - Param3);
                    var safeHw = MathF.Max(0f, Param2 - m);
                    var clampedSide = Math.Clamp(side, -safeHw, safeHw);
                    AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, clampedFwd, clampedSide));
                    break;
                }
                var hw = Param2 + m;
                AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, fwd, hw));
                AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, fwd, -hw));
                AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, Param1 + m, side));
                AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, -(Param3 + m), side));
                break;
            }
            case HazardKind.Cross:
            {
                ToLocal(Origin, FacingRadians, p, out var fwd, out var side);
                if (IsInvertedSafeZone)
                {
                    var safeHw = MathF.Max(0f, Param2 - m);
                    var safeLen = MathF.Max(0f, Param1 - m);
                    AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, Math.Clamp(fwd, -safeLen, safeLen), Math.Clamp(side, -safeHw, safeHw)));
                    AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, Math.Clamp(fwd, -safeHw, safeHw), Math.Clamp(side, -safeLen, safeLen)));
                    AddIfRoom(dest, ref count, Origin);
                    break;
                }
                var hw = Param2 + m;
                var len = Param1 + m;
                AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, hw, hw));
                AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, hw, -hw));
                AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, -hw, hw));
                AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, -hw, -hw));
                if (MathF.Abs(fwd) > hw)
                {
                    AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, fwd, hw));
                    AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, fwd, -hw));
                    AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, fwd >= 0f ? len : -len, side));
                }
                else if (MathF.Abs(side) > hw)
                {
                    AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, hw, side));
                    AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, -hw, side));
                    AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, fwd, side >= 0f ? len : -len));
                }
                break;
            }
            case HazardKind.Capsule:
            {
                var radius = GetEscapeRadius(m);
                var ab = SecondaryPoint - Origin;
                var lenSq = ab.LengthSquared();
                var t = lenSq > 1e-6f ? Math.Clamp(Vector2.Dot(p - Origin, ab) / lenSq, 0f, 1f) : 0f;
                var closest = Origin + (ab * t);
                var delta = p - closest;
                var dLen = delta.Length();
                var abLen = MathF.Sqrt(lenSq);
                var normal = abLen > 1e-6f ? new Vector2(-ab.Y / abLen, ab.X / abLen) : new Vector2(1f, 0f);
                if (dLen > 1e-6f)
                {
                    AddIfRoom(dest, ref count, closest + ((delta / dLen) * radius));
                    // 同时发射两侧法向候选点，确保处于迎面移动队友胶囊正前方时可优先侧步让道而非被直推。
                    if (abLen > 0.1f)
                    {
                        AddIfRoom(dest, ref count, closest + (normal * radius));
                        AddIfRoom(dest, ref count, closest - (normal * radius));
                    }
                }
                else
                {
                    AddIfRoom(dest, ref count, closest + (normal * radius));
                    AddIfRoom(dest, ref count, closest - (normal * radius));
                }
                break;
            }
            case HazardKind.Polygon:
            {
                var vc = Math.Min(VertexCount, (byte)8);
                var buf = PolygonVertices;
                Span<Vector2> verts = stackalloc Vector2[vc];
                for (var i = 0; i < vc; i++) verts[i] = buf[i];
                if (IsInvertedSafeZone)
                {
                    AddIfRoom(dest, ref count, PolygonGeometry.ProjectInside(p, verts, m));
                    AddIfRoom(dest, ref count, Origin);
                    break;
                }
                AddIfRoom(dest, ref count, PolygonGeometry.ProjectOutside(p, verts, m));
                break;
            }
            case HazardKind.KnockbackPreImage:
                count += EmitKnockbackEscapeCandidates(p, m, dest[count..]);
                break;
            case HazardKind.LineOfSight:
                count += EmitLineOfSightEscapeCandidates(p, m, dest[count..]);
                break;
            case HazardKind.ArcCapsule:
            {
                var rel = p - Origin;
                var len = rel.Length();
                var dir = len > 1e-5f ? rel / len : DirectionFromFacing(FacingRadians);
                if (IsInvertedSafeZone)
                {
                    var angDiff = MechanicsMath.AngleDelta(FacingRadians, MechanicsMath.FacingFromDirection(dir));
                    var clampedAng = FacingRadians + Math.Clamp(angDiff, -Param2, Param2);
                    var clampedDir = DirectionFromFacing(clampedAng);
                    var safeBand = MathF.Max(0f, Param3 - m);
                    var clampedR = Math.Clamp(len, MathF.Max(0f, Param1 - safeBand), Param1 + safeBand);
                    AddIfRoom(dest, ref count, Origin + (clampedDir * clampedR));
                    AddIfRoom(dest, ref count, Origin + (clampedDir * Param1));
                    break;
                }
                if (Param1 - Param3 > m)
                    AddIfRoom(dest, ref count, Origin + (dir * MathF.Max(0f, Param1 - Param3 - m)));
                AddIfRoom(dest, ref count, Origin + (dir * (Param1 + Param3 + m)));
                AddIfRoom(dest, ref count, Origin + (DirectionFromFacing(FacingRadians + Param2 + 0.1f) * Param1));
                AddIfRoom(dest, ref count, Origin + (DirectionFromFacing(FacingRadians - Param2 - 0.1f) * Param1));
                break;
            }
        }
        return count;
    }

    /// <summary>向候选缓冲注入解析特征点。</summary>
    public int EmitAnalyticalFeaturePoints(Vector2 referencePos, float safetyMargin, Span<Vector2> dest)
    {
        var count = 0;
        switch (Kind)
        {
            case HazardKind.Donut when Param2 > safetyMargin:
            {
                var innerSafeR = MathF.Max(0f, Param2 - safetyMargin);
                AddIfRoom(dest, ref count, Origin);
                if (innerSafeR > 0.25f)
                {
                    var delta = referencePos - Origin;
                    var len = delta.Length();
                    var toPlayer = len > 1e-5f ? delta / len : new Vector2(1f, 0f);
                    var perp = new Vector2(-toPlayer.Y, toPlayer.X);
                    var probeR = innerSafeR * 0.9f;
                    AddIfRoom(dest, ref count, Origin + (toPlayer * probeR));
                    AddIfRoom(dest, ref count, Origin - (toPlayer * probeR));
                    AddIfRoom(dest, ref count, Origin + (perp * probeR));
                    AddIfRoom(dest, ref count, Origin - (perp * probeR));
                }
                break;
            }
            case HazardKind.Cone when Param2 > MathF.PI * 0.5f && Param2 < MathF.PI - 0.05f:
            {
                var sinSafe = MathF.Max(0.15f, MathF.Sin(Param2));
                var backDir = -DirectionFromFacing(FacingRadians);
                var apexSafeDist = MathF.Min((safetyMargin / sinSafe) + 0.25f, Param1 + safetyMargin + 0.15f);
                AddIfRoom(dest, ref count, Origin + (backDir * apexSafeDist));
                if (apexSafeDist + 0.5f < Param1)
                    AddIfRoom(dest, ref count, Origin + (backDir * MathF.Min(Param1, apexSafeDist + 2.0f)));
                break;
            }
            case HazardKind.DonutSector when Param2 > safetyMargin:
                AddIfRoom(dest, ref count, Origin);
                AddIfRoom(dest, ref count, Origin - (DirectionFromFacing(FacingRadians) * (safetyMargin + 0.5f)));
                break;
            case HazardKind.Cross:
            {
                var c = Param2 + safetyMargin;
                AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, c, c));
                AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, c, -c));
                AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, -c, c));
                AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, -c, -c));
                break;
            }
            case HazardKind.Polygon:
            {
                var vc = Math.Min(VertexCount, (byte)8);
                var buf = PolygonVertices;
                Span<Vector2> verts = stackalloc Vector2[vc];
                for (var i = 0; i < vc; i++) verts[i] = buf[i];
                AddIfRoom(dest, ref count, PolygonGeometry.ProjectOutside(referencePos, verts, safetyMargin));
                break;
            }
            case HazardKind.KnockbackPreImage:
                count += EmitKnockbackEscapeCandidates(referencePos, safetyMargin, dest[count..]);
                break;
            case HazardKind.LineOfSight:
                count += EmitLineOfSightEscapeCandidates(referencePos, safetyMargin, dest[count..]);
                break;
        }
        return count;
    }

    /// <summary>计算原语的保守轴对齐包围盒。</summary>
    public void ComputeAabb(out Vector2 min, out Vector2 max, float expandMargin = 0f)
    {
        ComputeInstantAabb(out min, out max, expandMargin);
        if (IsMovingOrRotating && EndSec > StartSec)
        {
            var startSnap = AtTime(StartSec);
            var endSnap = AtTime(EndSec);
            startSnap.ComputeInstantAabb(out var sMin, out var sMax, expandMargin);
            endSnap.ComputeInstantAabb(out var eMin, out var eMax, expandMargin);
            min = Vector2.Min(min, Vector2.Min(sMin, eMin));
            max = Vector2.Max(max, Vector2.Max(sMax, eMax));
            if (MathF.Abs(AngularVelocityRadPerSec) > 1e-4f)
            {
                var r = GetBoundingRadius() + expandMargin;
                min = Vector2.Min(min, Vector2.Min(startSnap.Origin, endSnap.Origin) - new Vector2(r, r));
                max = Vector2.Max(max, Vector2.Max(startSnap.Origin, endSnap.Origin) + new Vector2(r, r));
            }
        }
    }

    /// <summary>获取外接近似半径。</summary>
    public float GetBoundingRadius() =>
        Kind switch
        {
            HazardKind.Circle or HazardKind.Donut or HazardKind.Cone or HazardKind.DonutSector or HazardKind.Polygon => Param1,
            HazardKind.Rect => MathF.Sqrt((MathF.Max(Param1, Param3) * MathF.Max(Param1, Param3)) + (Param2 * Param2)),
            HazardKind.Cross => MathF.Sqrt((Param1 * Param1) + (Param2 * Param2)),
            HazardKind.Capsule => (Vector2.Distance(Origin, SecondaryPoint) * 0.5f) + Param1,
            HazardKind.KnockbackPreImage => Param2 + MathF.Abs(Param1),
            HazardKind.LineOfSight => Param1,
            HazardKind.ArcCapsule => Param1 + Param3,
            _ => 0f
        };

    /// <summary>获取几何中心。</summary>
    public Vector2 GetNominalCenter() =>
        Kind switch
        {
            HazardKind.Capsule => (Origin + SecondaryPoint) * 0.5f,
            HazardKind.Rect => Origin + (DirectionFromFacing(FacingRadians) * ((Param1 - Param3) * 0.5f)),
            HazardKind.KnockbackPreImage => SecondaryPoint,
            _ => Origin
        };

    /// <summary>游戏朝向弧度转二维单位前向向量。</summary>
    public static Vector2 DirectionFromFacing(float facingRadians) => MechanicsMath.DirectionFromFacing(facingRadians);

    private void ComputeInstantAabb(out Vector2 min, out Vector2 max, float expandMargin)
    {
        switch (Kind)
        {
            case HazardKind.Circle:
            case HazardKind.Donut:
            case HazardKind.Cone:
            case HazardKind.DonutSector:
            {
                var r = Param1 + expandMargin;
                min = Origin - new Vector2(r, r);
                max = Origin + new Vector2(r, r);
                break;
            }
            case HazardKind.Rect:
            {
                var c0 = FromLocal(Origin, FacingRadians, Param1, Param2);
                var c1 = FromLocal(Origin, FacingRadians, Param1, -Param2);
                var c2 = FromLocal(Origin, FacingRadians, -Param3, Param2);
                var c3 = FromLocal(Origin, FacingRadians, -Param3, -Param2);
                min = Vector2.Min(Vector2.Min(c0, c1), Vector2.Min(c2, c3)) - new Vector2(expandMargin, expandMargin);
                max = Vector2.Max(Vector2.Max(c0, c1), Vector2.Max(c2, c3)) + new Vector2(expandMargin, expandMargin);
                break;
            }
            case HazardKind.Cross:
            {
                var r = MathF.Sqrt((Param1 * Param1) + (Param2 * Param2)) + expandMargin;
                min = Origin - new Vector2(r, r);
                max = Origin + new Vector2(r, r);
                break;
            }
            case HazardKind.Capsule:
            {
                var r = Param1 + expandMargin;
                min = Vector2.Min(Origin, SecondaryPoint) - new Vector2(r, r);
                max = Vector2.Max(Origin, SecondaryPoint) + new Vector2(r, r);
                break;
            }
            case HazardKind.Polygon:
            {
                var vc = Math.Min(VertexCount, (byte)8);
                var buf = PolygonVertices;
                Span<Vector2> verts = stackalloc Vector2[vc];
                for (var i = 0; i < vc; i++) verts[i] = buf[i];
                PolygonGeometry.ComputeAabb(verts, out min, out max, expandMargin);
                break;
            }
            case HazardKind.KnockbackPreImage:
            {
                var r = MathF.Max(Param2, Param3) + MathF.Abs(Param1) + expandMargin + 2f;
                min = SecondaryPoint - new Vector2(r, r);
                max = SecondaryPoint + new Vector2(r, r);
                break;
            }
            case HazardKind.LineOfSight:
            {
                var r = Param1 + expandMargin;
                min = Origin - new Vector2(r, r);
                max = Origin + new Vector2(r, r);
                break;
            }
            case HazardKind.ArcCapsule:
            {
                var r = Param1 + Param3 + expandMargin;
                min = Origin - new Vector2(r, r);
                max = Origin + new Vector2(r, r);
                break;
            }
            default:
                min = Origin;
                max = Origin;
                break;
        }
    }

    private float SignedDistanceLineOfSight(Vector2 p)
    {
        var p3 = new Vector3(p.X, 0f, p.Y);
        var o3 = new Vector3(Origin.X, 0f, Origin.Y);
        var maxRange = Param1;
        var blockerCount = Math.Min(LoSBlockerCount, (byte)LineOfSightShelterSpec.MaxBlockers);
        var blockers = LoSBlockers;

        // 若遮挡体不可穿越且玩家站立于任意遮挡体碰撞圈内，直接判为不安全（负 SDF）。
        if (LoSBlockersImpassable)
        {
            var minBlockerGap = float.PositiveInfinity;
            for (var i = 0; i < blockerCount; i++)
            {
                var gap = Vector2.Distance(p, blockers[i].CenterXZ) - blockers[i].RadiusYalms;
                if (gap < minBlockerGap)
                    minBlockerGap = gap;
            }
            if (minBlockerGap < 0f)
                return minBlockerGap;
        }

        // 外范围安全距离：超出 maxRange（或矩形宽度外）即为正安全距离。
        float outsideSdf;
        Vector2 rectDir = default;
        if (LoSMode == LineOfSightMode.Rect)
        {
            rectDir = DirectionFromFacing(FacingRadians);
            var rel = p - Origin;
            var fwd = Vector2.Dot(rel, rectDir);
            var halfWidth = Param2 > 0f ? Param2 : maxRange;
            var rect = new AoeRect(o3, FacingRadians, maxRange, halfWidth, 0f);
            outsideSdf = rect.Distance(p3);
            if (fwd < 0f)
                outsideSdf = MathF.Max(outsideSdf, -fwd);
        }
        else
        {
            outsideSdf = Vector2.Distance(p, Origin) - maxRange;
        }

        // 若已超出危险射程则直接安全。
        if (outsideSdf > 0f)
            return outsideSdf;

        var shadowScale = LoSBlockerShadowRadiusScale is > 0f and <= 1f ? LoSBlockerShadowRadiusScale : 1f;
        var bestShadowSdf = float.NegativeInfinity;
        for (var i = 0; i < blockerCount; i++)
        {
            var b = blockers[i];
            if (b.RadiusYalms <= 0.01f)
                continue;

            var shadowRadius = b.RadiusYalms * shadowScale;
            float shadowSdf;
            if (LoSMode == LineOfSightMode.Rect)
            {
                var startOffset = LoSSafeInsideHitbox ? -b.RadiusYalms : 0.1f;
                var bOrigin = b.CenterXZ + (rectDir * startOffset);
                var shadowLen = MathF.Max(0.5f, maxRange + b.RadiusYalms);
                var shadowRect = new AoeRect(new Vector3(bOrigin.X, 0f, bOrigin.Y), FacingRadians, shadowLen, shadowRadius, 0f);
                shadowSdf = -shadowRect.Distance(p3);
            }
            else
            {
                var toB = b.CenterXZ - Origin;
                var distB = toB.Length();
                if (distB <= 0.15f)
                    continue;

                var effectiveRadius = MathF.Min(shadowRadius, distB * 0.45f);
                var angleToB = MechanicsMath.FacingFromDirection(toB);
                var halfAngle = MathF.Asin(Math.Clamp(effectiveRadius / distB, 0f, 0.95f));
                var innerR = LoSSafeInsideHitbox ? MathF.Max(0f, distB - b.RadiusYalms) : (distB + 0.1f);
                var outerR = MathF.Max(innerR + 0.1f, maxRange + 0.1f);
                var shadowSector = new AoeDonutSector(o3, angleToB, innerR, outerR, halfAngle);
                shadowSdf = -shadowSector.Distance(p3);
            }

            if (LoSBlockersImpassable)
            {
                var blockerClear = Vector2.Distance(p, b.CenterXZ) - b.RadiusYalms;
                shadowSdf = MathF.Min(shadowSdf, blockerClear);
            }

            if (shadowSdf > bestShadowSdf)
                bestShadowSdf = shadowSdf;
        }

        // 线段遮挡墙阴影评估（支持 CastLineOfSightAOEComplex 复杂墙体掩体）。
        var segCount = Math.Min(LoSSegmentBlockerCount, (byte)LineOfSightShelterSpec.MaxSegmentBlockers);
        var segs = LoSSegmentBlockers;
        for (var i = 0; i < segCount; i++)
        {
            var seg = segs[i];
            var ab = seg.B - seg.A;
            if (ab.LengthSquared() < 1e-6f)
                continue;

            var shadowSdf = EvaluateSegmentBlockerShadowSdf(p, seg.A, seg.B, seg.HalfThicknessYalms, maxRange, rectDir);
            if (shadowSdf > bestShadowSdf)
                bestShadowSdf = shadowSdf;
        }

        return MathF.Max(outsideSdf, bestShadowSdf);
    }

    private float EvaluateSegmentBlockerShadowSdf(
        Vector2 p,
        Vector2 segA,
        Vector2 segB,
        float halfThickness,
        float maxRange,
        Vector2 rectDir)
    {
        var ab = segB - segA;
        var abLenSq = ab.LengthSquared();
        var tSeg = Math.Clamp(Vector2.Dot(p - segA, ab) / abLenSq, 0f, 1f);
        var closest = segA + (ab * tSeg);
        var distToSeg = Vector2.Distance(p, closest);
        if (LoSBlockersImpassable && distToSeg < halfThickness)
            return distToSeg - halfThickness;

        if (LoSMode == LineOfSightMode.Rect)
        {
            var sideAxis = new Vector2(rectDir.Y, -rectDir.X);
            var aFwd = Vector2.Dot(segA - Origin, rectDir);
            var bFwd = Vector2.Dot(segB - Origin, rectDir);
            var aSide = Vector2.Dot(segA - Origin, sideAxis);
            var bSide = Vector2.Dot(segB - Origin, sideAxis);
            var pFwd = Vector2.Dot(p - Origin, rectDir);
            var pSide = Vector2.Dot(p - Origin, sideAxis);
            var minSide = MathF.Min(aSide, bSide);
            var maxSide = MathF.Max(aSide, bSide);
            var segSpan = maxSide - minSide;
            if (segSpan <= 1e-4f)
                return float.NegativeInfinity;
            var u = Math.Clamp((pSide - minSide) / segSpan, 0f, 1f);
            var wallFwd = aSide <= bSide
                ? aFwd + ((bFwd - aFwd) * u)
                : bFwd + ((aFwd - bFwd) * u);
            var sideMargin = MathF.Min(pSide - minSide, maxSide - pSide);
            var fwdMargin = pFwd - (wallFwd + halfThickness);
            var backMargin = (maxRange + 0.1f) - pFwd;
            return MathF.Min(sideMargin, MathF.Min(fwdMargin, backMargin));
        }

        // 径向模式：判定点是否位于 Origin->segA 与 Origin->segB 张成的扇区内，且位于线段外侧。
        var toA = segA - Origin;
        var toB = segB - Origin;
        var toP = p - Origin;
        var distP = toP.Length();
        if (toA.LengthSquared() < 1e-4f || toB.LengthSquared() < 1e-4f || distP < 1e-4f)
            return float.NegativeInfinity;

        var cAB = (toA.X * toB.Y) - (toA.Y * toB.X);
        var sign = cAB >= 0f ? 1f : -1f;
        var cAP = ((toA.X * toP.Y) - (toA.Y * toP.X)) * sign;
        var cPB = ((toP.X * toB.Y) - (toP.Y * toB.X)) * sign;
        if (cAP < 0f || cPB < 0f)
            return float.NegativeInfinity;

        // 判定点是否在线段的背向侧（相对于 Origin）。
        var mid = (segA + segB) * 0.5f;
        var n = new Vector2(-ab.Y, ab.X);
        if (Vector2.Dot(n, mid - Origin) < 0f)
            n = -n;
        var nLen = n.Length();
        if (nLen < 1e-6f)
            return float.NegativeInfinity;
        n /= nLen;

        var behindDist = Vector2.Dot(p - segA, n) - halfThickness;
        var sideDistA = cAP / toA.Length();
        var sideDistB = cPB / toB.Length();
        var rangeDist = (maxRange + 0.1f) - distP;
        return MathF.Min(MathF.Min(sideDistA, sideDistB), MathF.Min(behindDist, rangeDist));
    }

    private int EmitLineOfSightEscapeCandidates(Vector2 referencePos, float margin, Span<Vector2> dest)
    {
        if (dest.IsEmpty)
            return 0;

        var count = 0;
        var blockerCount = Math.Min(LoSBlockerCount, (byte)LineOfSightShelterSpec.MaxBlockers);
        var blockers = LoSBlockers;
        var maxRange = Param1;
        var rectDir = LoSMode == LineOfSightMode.Rect ? DirectionFromFacing(FacingRadians) : Vector2.Zero;

        // 按与玩家当前位置的距离由近到远排序前 8 个遮挡体，保证 L0 优先看到最近掩体阴影。
        Span<int> order = stackalloc int[LineOfSightShelterSpec.MaxBlockers];
        for (var i = 0; i < blockerCount; i++)
            order[i] = i;
        for (var i = 1; i < blockerCount; i++)
        {
            var key = order[i];
            var keyDist = Vector2.DistanceSquared(referencePos, blockers[key].CenterXZ);
            var j = i - 1;
            while (j >= 0 && Vector2.DistanceSquared(referencePos, blockers[order[j]].CenterXZ) > keyDist)
            {
                order[j + 1] = order[j];
                j--;
            }
            order[j + 1] = key;
        }

        var behindGap = LoSBlockersImpassable ? margin + 0.35f : (LoSSafeInsideHitbox ? 0f : margin + 0.25f);
        for (var k = 0; k < blockerCount && count < dest.Length; k++)
        {
            var b = blockers[order[k]];
            if (b.RadiusYalms <= 0.01f)
                continue;

            Vector2 dir;
            if (LoSMode == LineOfSightMode.Rect)
            {
                dir = rectDir;
            }
            else
            {
                var toB = b.CenterXZ - Origin;
                var dB = toB.Length();
                if (dB <= 0.15f)
                    continue;
                dir = toB / dB;
            }

            // 在遮挡体后方沿阴影中轴线发射多个深度候选，确保即使靠近场地边缘也能命中有效阴影。
            AddIfRoom(dest, ref count, b.CenterXZ + (dir * (b.RadiusYalms + behindGap + 0.4f)));
            if (count < dest.Length)
                AddIfRoom(dest, ref count, b.CenterXZ + (dir * (b.RadiusYalms + behindGap + 1.5f)));
            if (count < dest.Length && !LoSBlockersImpassable && LoSSafeInsideHitbox)
                AddIfRoom(dest, ref count, b.CenterXZ);
        }

        // 同时发射射程外逃离候选（适用于射程小于场地半径的情况）。
        if (count < dest.Length)
        {
            if (LoSMode == LineOfSightMode.Radial)
            {
                var delta = referencePos - Origin;
                var len = delta.Length();
                var dir = len > 1e-5f ? delta / len : new Vector2(0f, 1f);
                AddIfRoom(dest, ref count, Origin + (dir * (maxRange + margin)));
            }
            else
            {
                AddIfRoom(dest, ref count, Origin - (rectDir * (margin + 0.2f)));
            }
        }
        return count;
    }

    private ArenaBounds ResolvePreImageArena()
    {
        if (!PreImageArena.IsUnbounded)
            return PreImageArena;

        return KnockbackMode switch
        {
            KnockbackPreImageMode.DirectionalInRect or KnockbackPreImageMode.RadialInRect
                => ArenaBounds.CreateRect(SecondaryPoint, Param2, Param3, FacingRadians, playerEdgeInsetYalms: 0f),
            _ => ArenaBounds.CreateCircle(SecondaryPoint, Param2, playerEdgeInsetYalms: 0f)
        };
    }

    /// <summary>将 <see cref="HazardKind.KnockbackPreImage"/> 原语还原为完整 <see cref="KnockbackPreImage"/>（保留安全墙/停墙/作用范围）。</summary>
    internal KnockbackPreImage ToKnockbackPreImage()
    {
        var basePre = KnockbackMode switch
        {
            KnockbackPreImageMode.DirectionalInCircle or KnockbackPreImageMode.DirectionalInRect
                => KnockbackPreImage.CreateDirectional(Origin, Param1, StartSec),
            KnockbackPreImageMode.SplitLeftRight
                => KnockbackPreImage.CreateSplitLeftRight(Origin, FacingRadians, Param1, StartSec),
            _ => KnockbackPreImage.CreateRadial(Origin, Param1, StartSec)
        };
        if (!KnockbackExtras.HasAny)
            return basePre;
        return basePre with
        {
            SafeWalls = KnockbackExtras.SafeWalls,
            SafeWallCount = Math.Min(KnockbackExtras.SafeWallCount, (byte)8),
            StopAtWall = KnockbackExtras.StopAtWall,
            StopAfterWall = KnockbackExtras.StopAfterWall,
            MinDistanceYalms = MathF.Max(0f, KnockbackExtras.MinDistanceYalms),
            ScopeShape = KnockbackExtras.ScopeShape
        };
    }

    private float SignedDistanceKnockbackPreImage(Vector2 p)
    {
        var extras = KnockbackExtras;
        if (extras.HasAny)
        {
            var arena = ResolvePreImageArena();
            var preImage = ToKnockbackPreImage();
            if (extras.ScopeShape is { } scope)
            {
                var scopeSdf = scope.ToPrimitive().SignedDistance(p);
                if (scopeSdf > 0f)
                {
                    if (arena.IsUnbounded)
                        return float.PositiveInfinity;
                    var hypPreImage = preImage with { ScopeShape = null };
                    var hypLanding = KnockbackPreImage.ComputeEffectiveLandingPoint(
                        in hypPreImage, p, in arena, out var hypSafeWallClamped, out var hypWallClamped);
                    var hypSdf = arena.SignedDistanceInside(hypLanding, applyPlayerInset: true);
                    if ((hypSafeWallClamped || hypWallClamped) && hypSdf >= -0.05f)
                        hypSdf = MathF.Max(0f, arena.SignedDistanceInside(hypLanding, applyPlayerInset: false));
                    return hypSdf < 0f ? scopeSdf : float.PositiveInfinity;
                }
            }

            if (arena.IsUnbounded)
                return float.PositiveInfinity;

            var landing = KnockbackPreImage.ComputeEffectiveLandingPoint(
                in preImage, p, in arena, out var clampedBySafeWall, out var clampedByArenaWall);
            var landingSdf = arena.SignedDistanceInside(landing, applyPlayerInset: true);
            return (clampedBySafeWall || clampedByArenaWall) && landingSdf >= -0.05f
                ? MathF.Max(0f, arena.SignedDistanceInside(landing, applyPlayerInset: false))
                : landingSdf;
        }

        if (KnockbackMode == KnockbackPreImageMode.SplitLeftRight)
        {
            var arena = ResolvePreImageArena();
            var pushDir = KnockbackPreImage.ResolveSplitLeftRightDirection(Origin, FacingRadians, p);
            return arena.SignedDistanceInside(p + (pushDir * Param1), applyPlayerInset: true);
        }

        if (!PreImageArena.IsUnbounded)
        {
            var arena = ResolvePreImageArena();
            return KnockbackMode is KnockbackPreImageMode.DirectionalInCircle or KnockbackPreImageMode.DirectionalInRect
                ? arena.SignedDistanceInside(p + (Origin * Param1), applyPlayerInset: true)
                : EvaluateRadialKnockbackPreImageSdf(p, Origin, Param1, in arena, applyPlayerInset: true);
        }

        return KnockbackMode switch
        {
            KnockbackPreImageMode.DirectionalInCircle => Param2 - Vector2.Distance(p + (Origin * Param1), SecondaryPoint),
            KnockbackPreImageMode.DirectionalInRect => -new AoeRect(
                new Vector3(SecondaryPoint.X, 0f, SecondaryPoint.Y), FacingRadians, Param3, Param2, Param3)
                .Distance(new Vector3((p + (Origin * Param1)).X, 0f, (p + (Origin * Param1)).Y)),
            KnockbackPreImageMode.RadialInCircle => EvaluateRadialKnockbackPreImageSdf(
                p, Origin, Param1, ArenaBounds.CreateCircle(SecondaryPoint, Param2, playerEdgeInsetYalms: 0f)),
            KnockbackPreImageMode.RadialInRect => EvaluateRadialKnockbackPreImageSdf(
                p, Origin, Param1, ArenaBounds.CreateRect(SecondaryPoint, Param2, Param3, FacingRadians, playerEdgeInsetYalms: 0f)),
            _ => float.PositiveInfinity
        };
    }

    private int EmitKnockbackEscapeCandidates(Vector2 p, float margin, Span<Vector2> dest)
    {
        var count = 0;
        var extras = KnockbackExtras;
        if (extras.HasAny)
        {
            var arena = ResolvePreImageArena();
            if (extras.ScopeShape is { } scope)
            {
                var scopePrim = scope.ToPrimitive();
                if (scopePrim.SignedDistance(p) > 0f)
                {
                    AddIfRoom(dest, ref count, p);
                    return count;
                }
                count += scopePrim.EmitEscapeProjections(p, MathF.Max(margin, 0.25f), dest[count..]);
            }

            if (extras.SafeWallCount > 0 && !arena.IsUnbounded)
            {
                var walls = extras.SafeWalls;
                var wallCount = Math.Min(extras.SafeWallCount, (byte)8);
                for (var i = 0; i < wallCount && count < dest.Length; i++)
                {
                    var seg = walls[i];
                    var mid = (seg.A + seg.B) * 0.5f;
                    var pushDir = KnockbackMode == KnockbackPreImageMode.SplitLeftRight
                        ? KnockbackPreImage.ResolveSplitLeftRightDirection(Origin, FacingRadians, mid)
                        : (KnockbackMode is KnockbackPreImageMode.DirectionalInCircle or KnockbackPreImageMode.DirectionalInRect
                            ? Origin
                            : Vector2.Normalize(mid - Origin));
                    if (!float.IsFinite(pushDir.X) || !float.IsFinite(pushDir.Y) || pushDir.LengthSquared() < 1e-6f)
                        continue;

                    // 沿安全墙法线回退至墙前安全起跳带（取与当前位置最近的可达投影点）。
                    var ab = seg.B - seg.A;
                    var abLenSq = ab.LengthSquared();
                    var projT = abLenSq > 1e-6f ? Math.Clamp(Vector2.Dot(p - seg.A, ab) / abLenSq, 0.1f, 0.9f) : 0.5f;
                    var wallPt = seg.A + (ab * projT);
                    var insetDist = MathF.Max(margin + 1.0f, 1.5f);
                    var cand = arena.ClampInside(wallPt - (pushDir * insetDist), applyPlayerInset: true, extraMargin: margin);
                    if (SignedDistanceKnockbackPreImage(cand) >= 0f)
                        AddIfRoom(dest, ref count, cand);

                    var midCand = arena.ClampInside(mid - (pushDir * insetDist), applyPlayerInset: true, extraMargin: margin);
                    if (Vector2.DistanceSquared(midCand, cand) > 0.25f && SignedDistanceKnockbackPreImage(midCand) >= 0f)
                        AddIfRoom(dest, ref count, midCand);
                }
            }

            if (count > 0)
            {
                AddIfRoom(dest, ref count, ProjectIntoKnockbackSafePreImage(p, margin));
                return count;
            }
        }

        AddIfRoom(dest, ref count, ProjectIntoKnockbackSafePreImage(p, margin));
        return count;
    }

    private Vector2 ProjectIntoKnockbackSafePreImage(Vector2 p, float margin)
    {
        var arena = ResolvePreImageArena();
        switch (KnockbackMode)
        {
            case KnockbackPreImageMode.SplitLeftRight:
            {
                var pushDir = KnockbackPreImage.ResolveSplitLeftRightDirection(Origin, FacingRadians, p);
                var pushVec = pushDir * Param1;
                var safeLanding = arena.ClampInside(p + pushVec, applyPlayerInset: true, extraMargin: margin);
                return arena.ClampInside(safeLanding - pushVec, applyPlayerInset: true, extraMargin: 0f);
            }
            case KnockbackPreImageMode.DirectionalInCircle:
            case KnockbackPreImageMode.DirectionalInRect:
            {
                var pushVec = Origin * Param1;
                var safeLanding = arena.ClampInside(p + pushVec, applyPlayerInset: true, extraMargin: margin);
                return arena.ClampInside(safeLanding - pushVec, applyPlayerInset: true, extraMargin: 0f);
            }
            case KnockbackPreImageMode.RadialInCircle:
            case KnockbackPreImageMode.RadialInRect:
            {
                var delta = p - Origin;
                var len = delta.Length();
                if (Param1 < 0f)
                {
                    var pullDist = -Param1;
                    var landing = len <= pullDist || len < 1e-5f ? Origin : p - ((delta / len) * pullDist);
                    return arena.SignedDistanceInside(landing, applyPlayerInset: true, extraMargin: margin) >= 0f
                        ? arena.ClampInside(p, applyPlayerInset: true, extraMargin: margin)
                        : arena.ClampInside(SecondaryPoint, applyPlayerInset: true, extraMargin: margin);
                }
                var dir = len > 1e-5f ? delta / len : new Vector2(0f, 1f);
                if (IsDisjointMultiPartArena(in arena))
                    return ProjectDisjointMultiPartRadialKnockback(p, Origin, dir, Param1, in arena, margin, applyPlayerInset: true);
                var maxRayDist = ComputeRaycastMaxDistance(in arena, Origin, Param1);
                if (!arena.TryRaycastExit(Origin, dir, maxRayDist, out var exitDist, out _, applyPlayerInset: true, extraMargin: margin))
                    return Origin;
                var maxLaunchDist = MathF.Max(0f, exitDist - Param1);
                return len <= maxLaunchDist ? p : Origin + (dir * maxLaunchDist);
            }
            default:
                return p;
        }
    }

    internal static bool IsDisjointMultiPartArena(in ArenaBounds arena) =>
        arena.Kind == ArenaBoundsKind.Composite
        || (arena.Kind == ArenaBoundsKind.ComplexPolygon
            && arena.ComplexPolygon is { } cp
            && (cp.OuterPartCount > 1 || cp.HoleCount > 0));

    // 分离多外环或带挖空组合场地（如带间隙的岛屿/裂谷/荆棘格）上无停墙径向击退会越过间隙落向远端岛屿，
    // 不能用首次射线出口截断；直接搜索距离当前点最近的合法起跳-落点对（自适应半径 + 64 角度 + 局部精修，零堆分配）。
    internal static Vector2 ProjectDisjointMultiPartRadialKnockback(
        Vector2 p,
        Vector2 origin,
        Vector2 currentDir,
        float pushDist,
        in ArenaBounds arena,
        float margin,
        bool applyPlayerInset = false)
    {
        if (arena.SignedDistanceInside(p, applyPlayerInset, margin) >= 0f
            && arena.SignedDistanceInside(p + (currentDir * pushDist), applyPlayerInset, margin) >= 0f)
            return p;

        var originInArena = arena.SignedDistanceInside(origin, applyPlayerInset, 0f) >= 0f;
        var rayMax = ComputeRaycastMaxDistance(in arena, origin, pushDist);
        var fallbackMaxR = Math.Clamp(arena.ComputeMaxRadiusFrom(origin), 12f, 45f);

        var bestPos = origin;
        var bestDistSq = float.PositiveInfinity;
        var bestAng = 0f;
        var bestR = 0f;
        var bestStepR = 1f;
        var found = false;
        const int angleSteps = 64;
        const int radialSteps = 12;
        const float angleStep = (MathF.PI * 2f) / angleSteps;

        for (var ai = 0; ai < angleSteps; ai++)
        {
            var ang = ai * angleStep;
            var (sin, cos) = MathF.SinCos(ang);
            var dir = new Vector2(sin, cos);
            var maxR = fallbackMaxR;
            if (originInArena
                && arena.TryRaycastExit(origin, dir, rayMax, out var localExit, out _, applyPlayerInset, margin)
                && localExit > 0.5f)
            {
                maxR = localExit;
            }

            var minR = MathF.Min(1.5f, maxR * 0.15f);
            var spanR = MathF.Max(0f, maxR - minR);
            var stepR = spanR / (radialSteps - 1);

            for (var ri = 0; ri < radialSteps; ri++)
            {
                var t = ri / (float)(radialSteps - 1);
                var r = minR + (spanR * t);
                var launch = origin + (dir * r);
                if (arena.SignedDistanceInside(launch, applyPlayerInset, margin) < 0f)
                    continue;
                if (arena.SignedDistanceInside(launch + (dir * pushDist), applyPlayerInset, margin) < 0f)
                    continue;

                var dSq = Vector2.DistanceSquared(p, launch);
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestPos = launch;
                    bestAng = ang;
                    bestR = r;
                    bestStepR = stepR;
                    found = true;
                }
            }
        }

        if (found)
        {
            var refineAngStep = angleStep * 0.5f;
            var refineRStep = bestStepR * 0.5f;
            for (var di = -2; di <= 2; di++)
            {
                var ang = bestAng + (di * refineAngStep);
                var (sin, cos) = MathF.SinCos(ang);
                var dir = new Vector2(sin, cos);
                for (var dr = -2; dr <= 2; dr++)
                {
                    var r = bestR + (dr * refineRStep);
                    if (r < 0.5f)
                        continue;

                    var launch = origin + (dir * r);
                    if (arena.SignedDistanceInside(launch, applyPlayerInset, margin) < 0f)
                        continue;
                    if (arena.SignedDistanceInside(launch + (dir * pushDist), applyPlayerInset, margin) < 0f)
                        continue;

                    var dSq = Vector2.DistanceSquared(p, launch);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestPos = launch;
                    }
                }
            }
        }

        return found ? bestPos : origin;
    }

    internal static float ComputeRaycastMaxDistance(in ArenaBounds arena, Vector2 sourceOrigin, float pushDist)
    {
        var diag = 200f;
        if (arena.TryComputeAabb(out var min, out var max))
            diag = MathF.Max(diag, Vector2.Distance(min, max));
        var distToCenter = Vector2.Distance(sourceOrigin, arena.Center);
        var total = diag + (float.IsFinite(distToCenter) ? distToCenter : 0f) + MathF.Abs(float.IsFinite(pushDist) ? pushDist : 0f) + 10f;
        return float.IsFinite(total) ? total : 200f;
    }

    internal static float EvaluateRadialKnockbackPreImageSdf(
        Vector2 p,
        Vector2 sourceOrigin,
        float pushDist,
        in ArenaBounds effectiveArena,
        bool applyPlayerInset = false,
        float extraMargin = 0f)
    {
        if (!float.IsFinite(p.X) || !float.IsFinite(p.Y) || !float.IsFinite(sourceOrigin.X) || !float.IsFinite(sourceOrigin.Y) || !float.IsFinite(pushDist))
            return float.NegativeInfinity;

        var delta = p - sourceOrigin;
        var distFromOrigin = delta.Length();
        if (pushDist < 0f)
        {
            var pullDist = -pushDist;
            var landing = distFromOrigin <= pullDist || distFromOrigin < 1e-5f
                ? sourceOrigin
                : p - ((delta / distFromOrigin) * pullDist);
            return effectiveArena.SignedDistanceInside(landing, applyPlayerInset, extraMargin);
        }
        if (distFromOrigin < 1e-5f)
        {
            var worst = float.PositiveInfinity;
            Span<Vector2> dirs = [new(1f, 0f), new(-1f, 0f), new(0f, 1f), new(0f, -1f)];
            var isDisjoint = IsDisjointMultiPartArena(in effectiveArena);
            var maxRayDistZero = isDisjoint ? 0f : ComputeRaycastMaxDistance(in effectiveArena, sourceOrigin, pushDist);
            for (var i = 0; i < dirs.Length; i++)
            {
                if (isDisjoint)
                {
                    worst = MathF.Min(worst, effectiveArena.SignedDistanceInside(sourceOrigin + (dirs[i] * pushDist), applyPlayerInset, extraMargin));
                }
                else if (effectiveArena.TryRaycastExit(sourceOrigin, dirs[i], maxRayDistZero, out var exitD, out _, applyPlayerInset, extraMargin))
                {
                    worst = MathF.Min(worst, exitD - pushDist);
                }
            }
            return float.IsFinite(worst) ? worst : -pushDist;
        }

        var dir = delta / distFromOrigin;
        if (IsDisjointMultiPartArena(in effectiveArena))
            return effectiveArena.SignedDistanceInside(p + (dir * pushDist), applyPlayerInset, extraMargin);

        var maxRayDist = ComputeRaycastMaxDistance(in effectiveArena, sourceOrigin, pushDist);
        if (!effectiveArena.TryRaycastExit(sourceOrigin, dir, maxRayDist, out var exitDist, out _, applyPlayerInset, extraMargin))
            return effectiveArena.SignedDistanceInside(p + (dir * pushDist), applyPlayerInset, extraMargin);
        return (exitDist - pushDist) - distFromOrigin;
    }

    private static void ToLocal(Vector2 origin, float facing, Vector2 point, out float forward, out float side)
    {
        var dx = point.X - origin.X;
        var dz = point.Y - origin.Y;
        var (sin, cos) = MathF.SinCos(facing);
        forward = (dx * sin) + (dz * cos);
        side = (dx * cos) - (dz * sin);
    }

    private static Vector2 FromLocal(Vector2 origin, float facing, float forward, float side)
    {
        var (sin, cos) = MathF.SinCos(facing);
        return new Vector2(origin.X + (forward * sin) + (side * cos), origin.Y + (forward * cos) - (side * sin));
    }

    private static void AddIfRoom(Span<Vector2> dest, ref int count, Vector2 pt)
    {
        if (count < dest.Length && float.IsFinite(pt.X) && float.IsFinite(pt.Y))
            dest[count++] = pt;
    }
}
