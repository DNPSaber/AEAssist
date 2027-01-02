using System.Numerics;
using System.Runtime.CompilerServices;

namespace AEAssist4.Mechanics;

/// <summary>定长 8 顶点的二维坐标内联缓冲（零堆分配）。</summary>
[InlineArray(8)]
public struct Vector2Buffer8
{
    private Vector2 _element0;
}

/// <summary>危险区域几何形状类型。</summary>
public enum HazardShape : byte
{
    /// <summary>圆形。</summary>
    Circle = 0,
    /// <summary>月环（内圈安全，环形区域危险）。</summary>
    Donut = 1,
    /// <summary>定向扇形。</summary>
    Cone = 2,
    /// <summary>定向环形扇区。</summary>
    DonutSector = 3,
    /// <summary>定向矩形（支持前向与后向长度）。</summary>
    Rect = 4,
    /// <summary>十字形。</summary>
    Cross = 5,
    /// <summary>线段胶囊。</summary>
    Capsule = 6,
    /// <summary>多边形（最多 8 个顶点，保留真实顶点几何而不降级为外接圆）。</summary>
    Polygon = 7,
    /// <summary>弧形胶囊（圆心 + 半径 + 中心朝向 + 半角 + 管道半宽）。</summary>
    ArcCapsule = 8
}

/// <summary>危险原语归属确定性层级。</summary>
public enum HazardCertainty : byte
{
    /// <summary>确定性静态或既定轨道危险。</summary>
    DeterministicStatic = 0,
    /// <summary>由本地玩家自身引导的动态危险。</summary>
    SelfOwnedDynamic = 1,
    /// <summary>由队友引导的动态危险。</summary>
    AllyOwnedDynamic = 2
}

/// <summary>
/// 统一危险原语规约（纯值类型，零堆分配，完整保留 Polygon 顶点与目标小队掩码）。
/// </summary>
public readonly struct HazardSpec
{
    /// <summary>稳定原语 ID（跨帧迟滞关联）。</summary>
    public uint Id { get; init; }

    /// <summary>Use a persistent actor ID or creation sequence, never the current collection index.</summary>
    public static uint InstanceId(uint familyId, ulong instanceKey)
    {
        // Mix both halves of the key, and keep synthetic IDs above the action ID range.
        unchecked
        {
            var value = instanceKey ^ (familyId * 0x9E3779B97F4A7C15UL);
            value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL;
            value = (value ^ (value >> 27)) * 0x94D049BB133111EBUL;
            return 0x80000000u | (uint)(value ^ (value >> 31));
        }
    }

    /// <summary>关联的技能 ActionId（0 表示未绑定，供回放归因与诊断使用）。</summary>
    public uint ActionId { get; init; }

    /// <summary>几何形状类别。</summary>
    public HazardShape Shape { get; init; }

    /// <summary>禁止瞬移穿越此几何的时间窗，默认不限制。与危险使用相同的时钟。</summary>
    public BlinkBarrier BlinkBarrier { get; init; }

    /// <summary>归属确定性层级。</summary>
    public HazardCertainty Certainty { get; init; }

    /// <summary>形状原点或圆心（X, Z）。</summary>
    public Vector2 OriginXZ { get; init; }

    /// <summary>辅助二维坐标（如胶囊终点）。</summary>
    public Vector2 SecondaryXZ { get; init; }

    /// <summary>朝向弧度（游戏约定 <c>(sin f, cos f)</c>）。</summary>
    public float FacingRad { get; init; }

    /// <summary>主尺寸：半径 / 外半径 / 前向长度。</summary>
    public float Param1 { get; init; }

    /// <summary>次尺寸：内半径 / 半角弧度 / 半宽。</summary>
    public float Param2 { get; init; }

    /// <summary>第三尺寸：矩形后向长度。</summary>
    public float Param3 { get; init; }

    /// <summary>多边形顶点缓冲（仅 <see cref="HazardShape.Polygon"/> 有效）。</summary>
    public Vector2Buffer8 PolygonVertices { get; init; }

    /// <summary>多边形有效顶点数量（0..8）。</summary>
    public byte VertexCount { get; init; }

    /// <summary>归属/引导实体 ObjectId。</summary>
    public ulong OwnerEntityId { get; init; }

    /// <summary>受影响小队成员位掩码（默认全员 <see cref="PartyBitMask.All8"/>）。</summary>
    public PartyBitMask TargetPartyMask { get; init; }

    /// <summary>生效起始时刻（秒）。</summary>
    public float StartSec { get; init; }

    /// <summary>生效结束时刻（秒）。</summary>
    public float EndSec { get; init; }

    /// <summary>危险权重（默认 1.0；即死机制可设更高）。</summary>
    public float DangerWeight { get; init; }

    /// <summary>是否处于移动或旋转状态。</summary>
    public bool IsMovingOrRotating { get; init; }

    /// <summary>运动参考基准时刻（秒）。</summary>
    public float MotionRefSec { get; init; }

    /// <summary>线速度（yalms/s）。</summary>
    public Vector2 LinearVelocity { get; init; }

    /// <summary>角速度（rad/s）。</summary>
    public float AngularVelocityRadPerSec { get; init; }

    /// <summary>是否为穿尾连波型危险（如地火/追踪圈）。</summary>
    public bool IsTrailingWave { get; init; }

    /// <summary>ActionEffect 已确认结算的时刻（秒，&lt;= 0 表示尚未收到确认）。</summary>
    public float ActionEffectConfirmedAtSec { get; init; }

    /// <summary>危险原语的遍历状态免疫/易伤与岛屿作用域条件。</summary>
    public HazardStateCondition StateCondition { get; init; }

    /// <summary>
    /// 是否抑制 P0 抢占边沿哈希中的 0.5y 连续坐标/速度抖动（仅限移动队友携带型分散/点名圈，禁止用于敌方读条与定向 AoE）。
    /// </summary>
    public bool SuppressSpatialPreemptionJitter { get; init; }

    /// <summary>是否反转安全区语义（true = 形状内部安全，形状外部危险）。</summary>
    public bool IsInvertedSafeZone { get; init; }

    /// <summary>是否仅在击退实际生效时成立（Plan A 防击退或已免疫时自动抑制，确认窗超时自动回退恢复）。</summary>
    public bool KnockbackDependent { get; init; }

    /// <summary>是否阻断击退/吸引滑行路径穿越（持久地面毒池/即死地形为 true，读条预告 AoE 为 false）。</summary>
    public bool BlocksKnockbackTransit { get; init; }

    /// <summary>
    /// 是否属于无离散快照的常驻规避几何（如非读条常驻追踪顺劈）：从 <see cref="StartSec"/> 起持续生效，
    /// 但不存在单次快照判定的 PONR 死线；已在其中的玩家应按普通规划路径立即单调撤出，而非判 Unavoidable 或触发 survival 疾跑。
    /// </summary>
    public bool IsContinuousAvoidance { get; init; }

    /// <summary>创建圆形危险规约。</summary>
    public static HazardSpec Circle(
        Vector2 originXZ,
        float radiusYalms,
        float startSec,
        float endSec,
        HazardCertainty certainty = HazardCertainty.DeterministicStatic,
        ulong ownerEntityId = 0UL,
        uint id = 0u,
        float dangerWeight = 1f,
        bool isTrailingWave = false,
        float actionEffectConfirmedAtSec = 0f,
        PartyBitMask? targetPartyMask = null,
        uint actionId = 0u) =>
        new()
        {
            Id = id,
            ActionId = actionId,
            Shape = HazardShape.Circle,
            Certainty = certainty,
            OriginXZ = originXZ,
            Param1 = MathF.Max(0f, radiusYalms),
            OwnerEntityId = ownerEntityId,
            TargetPartyMask = targetPartyMask ?? PartyBitMask.All8,
            StartSec = startSec,
            EndSec = endSec,
            DangerWeight = dangerWeight,
            IsTrailingWave = isTrailingWave,
            ActionEffectConfirmedAtSec = actionEffectConfirmedAtSec
        };

    /// <summary>创建月环危险规约。</summary>
    public static HazardSpec Donut(
        Vector2 originXZ,
        float innerRadiusYalms,
        float outerRadiusYalms,
        float startSec,
        float endSec,
        HazardCertainty certainty = HazardCertainty.DeterministicStatic,
        ulong ownerEntityId = 0UL,
        uint id = 0u,
        float dangerWeight = 1f,
        PartyBitMask? targetPartyMask = null,
        uint actionId = 0u) =>
        new()
        {
            Id = id,
            ActionId = actionId,
            Shape = HazardShape.Donut,
            Certainty = certainty,
            OriginXZ = originXZ,
            Param1 = MathF.Max(0f, outerRadiusYalms),
            Param2 = MathF.Max(0f, innerRadiusYalms),
            OwnerEntityId = ownerEntityId,
            TargetPartyMask = targetPartyMask ?? PartyBitMask.All8,
            StartSec = startSec,
            EndSec = endSec,
            DangerWeight = dangerWeight
        };

    /// <summary>创建定向扇形危险规约。</summary>
    public static HazardSpec Cone(
        Vector2 originXZ,
        float facingRad,
        float radiusYalms,
        float halfAngleRad,
        float startSec,
        float endSec,
        HazardCertainty certainty = HazardCertainty.DeterministicStatic,
        ulong ownerEntityId = 0UL,
        uint id = 0u,
        float dangerWeight = 1f,
        bool isRotating = false,
        float angularVelocityRadPerSec = 0f,
        float motionRefSec = 0f,
        PartyBitMask? targetPartyMask = null,
        uint actionId = 0u) =>
        new()
        {
            Id = id,
            ActionId = actionId,
            Shape = HazardShape.Cone,
            Certainty = certainty,
            OriginXZ = originXZ,
            FacingRad = facingRad,
            Param1 = MathF.Max(0f, radiusYalms),
            Param2 = Math.Clamp(halfAngleRad, 0f, MathF.PI),
            OwnerEntityId = ownerEntityId,
            TargetPartyMask = targetPartyMask ?? PartyBitMask.All8,
            StartSec = startSec,
            EndSec = endSec,
            DangerWeight = dangerWeight,
            IsMovingOrRotating = isRotating || MathF.Abs(angularVelocityRadPerSec) > 1e-5f,
            AngularVelocityRadPerSec = angularVelocityRadPerSec,
            MotionRefSec = motionRefSec
        };

    /// <summary>创建定向矩形危险规约。</summary>
    public static HazardSpec Rect(
        Vector2 originXZ,
        float facingRad,
        float lengthYalms,
        float halfWidthYalms,
        float startSec,
        float endSec,
        float backLengthYalms = 0f,
        HazardCertainty certainty = HazardCertainty.DeterministicStatic,
        ulong ownerEntityId = 0UL,
        uint id = 0u,
        float dangerWeight = 1f,
        bool isRotating = false,
        float angularVelocityRadPerSec = 0f,
        float motionRefSec = 0f,
        PartyBitMask? targetPartyMask = null,
        uint actionId = 0u) =>
        new()
        {
            Id = id,
            ActionId = actionId,
            Shape = HazardShape.Rect,
            Certainty = certainty,
            OriginXZ = originXZ,
            FacingRad = facingRad,
            Param1 = MathF.Max(0f, lengthYalms),
            Param2 = MathF.Max(0f, halfWidthYalms),
            Param3 = MathF.Max(0f, backLengthYalms),
            OwnerEntityId = ownerEntityId,
            TargetPartyMask = targetPartyMask ?? PartyBitMask.All8,
            StartSec = startSec,
            EndSec = endSec,
            DangerWeight = dangerWeight,
            IsMovingOrRotating = isRotating || MathF.Abs(angularVelocityRadPerSec) > 1e-5f,
            AngularVelocityRadPerSec = angularVelocityRadPerSec,
            MotionRefSec = motionRefSec
        };

    /// <summary>创建十字形危险规约。</summary>
    public static HazardSpec Cross(
        Vector2 originXZ,
        float facingRad,
        float lengthYalms,
        float halfWidthYalms,
        float startSec,
        float endSec,
        HazardCertainty certainty = HazardCertainty.DeterministicStatic,
        ulong ownerEntityId = 0UL,
        uint id = 0u,
        float dangerWeight = 1f,
        PartyBitMask? targetPartyMask = null,
        uint actionId = 0u) =>
        new()
        {
            Id = id,
            ActionId = actionId,
            Shape = HazardShape.Cross,
            Certainty = certainty,
            OriginXZ = originXZ,
            FacingRad = facingRad,
            Param1 = MathF.Max(0f, lengthYalms),
            Param2 = MathF.Max(0f, halfWidthYalms),
            OwnerEntityId = ownerEntityId,
            TargetPartyMask = targetPartyMask ?? PartyBitMask.All8,
            StartSec = startSec,
            EndSec = endSec,
            DangerWeight = dangerWeight
        };

    /// <summary>创建真实多边形危险规约（最多 8 顶点，零堆分配）。</summary>
    public static HazardSpec Polygon(
        ReadOnlySpan<Vector2> vertices,
        float startSec,
        float endSec,
        HazardCertainty certainty = HazardCertainty.DeterministicStatic,
        ulong ownerEntityId = 0UL,
        uint id = 0u,
        float dangerWeight = 1f,
        PartyBitMask? targetPartyMask = null,
        uint actionId = 0u)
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

        return new HazardSpec
        {
            Id = id,
            ActionId = actionId,
            Shape = HazardShape.Polygon,
            Certainty = certainty,
            OriginXZ = centroid,
            PolygonVertices = buffer,
            VertexCount = (byte)count,
            OwnerEntityId = ownerEntityId,
            TargetPartyMask = targetPartyMask ?? PartyBitMask.All8,
            StartSec = startSec,
            EndSec = endSec,
            DangerWeight = dangerWeight
        };
    }

    /// <summary>将本规约无损转换为求解器 <see cref="HazardPrimitive"/>（保留真实多边形顶点、定向几何与状态条件）。</summary>
    public HazardPrimitive ToPrimitive()
    {
        var prim = Shape switch
        {
            HazardShape.Circle => HazardPrimitive.CreateCircle(
                OriginXZ, Param1, StartSec, EndSec, Certainty, OwnerEntityId, Id, DangerWeight,
                IsMovingOrRotating, LinearVelocity, MotionRefSec),
            HazardShape.Donut => HazardPrimitive.CreateDonut(
                OriginXZ, Param2, Param1, StartSec, EndSec, Certainty, OwnerEntityId, Id, DangerWeight,
                IsMovingOrRotating, LinearVelocity, MotionRefSec),
            HazardShape.Cone => HazardPrimitive.CreateCone(
                OriginXZ, FacingRad, Param1, Param2, StartSec, EndSec, Certainty, OwnerEntityId, Id, DangerWeight,
                IsMovingOrRotating, AngularVelocityRadPerSec, MotionRefSec),
            HazardShape.DonutSector => HazardPrimitive.CreateDonutSector(
                OriginXZ, FacingRad, Param2, Param1, Param3, StartSec, EndSec, Certainty, OwnerEntityId, Id, DangerWeight,
                IsMovingOrRotating, AngularVelocityRadPerSec, MotionRefSec),
            HazardShape.Rect => HazardPrimitive.CreateRect(
                OriginXZ, FacingRad, Param1, Param2, Param3, StartSec, EndSec, Certainty, OwnerEntityId, Id, DangerWeight,
                IsMovingOrRotating, LinearVelocity, AngularVelocityRadPerSec, MotionRefSec),
            HazardShape.Cross => HazardPrimitive.CreateCross(
                OriginXZ, FacingRad, Param1, Param2, StartSec, EndSec, Certainty, OwnerEntityId, Id, DangerWeight,
                IsMovingOrRotating, AngularVelocityRadPerSec, MotionRefSec, LinearVelocity),
            HazardShape.Capsule => HazardPrimitive.CreateCapsule(
                OriginXZ, SecondaryXZ, Param1, StartSec, EndSec, Certainty, OwnerEntityId, Id, DangerWeight,
                IsMovingOrRotating, LinearVelocity, MotionRefSec),
            HazardShape.Polygon => ToPolygonPrimitive(),
            HazardShape.ArcCapsule => HazardPrimitive.CreateArcCapsule(
                OriginXZ, FacingRad, Param1, Param2, Param3, StartSec, EndSec, Certainty, OwnerEntityId, Id, DangerWeight,
                IsMovingOrRotating, AngularVelocityRadPerSec, MotionRefSec),
            _ => HazardPrimitive.CreateCircle(
                OriginXZ, Param1, StartSec, EndSec, Certainty, OwnerEntityId, Id, DangerWeight,
                IsMovingOrRotating, LinearVelocity, MotionRefSec)
        };
        if (ActionId != 0u)
            prim = prim with { ActionId = ActionId };
        if (KnockbackDependent)
            prim = prim with { KnockbackDependent = true };
        if (StateCondition.HasAnyCondition)
            prim = prim with { StateCondition = StateCondition };
        if (SuppressSpatialPreemptionJitter)
            prim = prim with { SuppressSpatialPreemptionJitter = true };
        if (IsInvertedSafeZone)
            prim = prim with { IsInvertedSafeZone = true };
        if (BlinkBarrier.IsDefined)
            prim = prim with { BlinkBarrier = BlinkBarrier };
        if (BlocksKnockbackTransit)
            prim = prim with { BlocksKnockbackTransit = true };
        if (IsContinuousAvoidance)
            prim = prim with { IsContinuousAvoidance = true };
        return prim;
    }

    private HazardPrimitive ToPolygonPrimitive()
    {
        var count = Math.Min(VertexCount, (byte)8);
        var buf = PolygonVertices;
        Span<Vector2> copy = stackalloc Vector2[count];
        for (var i = 0; i < count; i++) copy[i] = buf[i];
        return HazardPrimitive.CreatePolygon(
            copy, StartSec, EndSec, Certainty, OwnerEntityId, Id, DangerWeight,
            IsMovingOrRotating, LinearVelocity, AngularVelocityRadPerSec, MotionRefSec);
    }
}

/// <summary>场地边界几何形状类型。</summary>
public enum ArenaShape : byte
{
    /// <summary>无固定场地边界（例如迷宫走廊）。</summary>
    Unbounded = 0,
    /// <summary>圆形场地。</summary>
    Circle = 1,
    /// <summary>可旋转矩形场地。</summary>
    Rect = 2,
    /// <summary>凸多边形场地（最多 8 顶点）。</summary>
    ConvexPolygon = 3,
    /// <summary>自定义差集场地（外边界减去中心或指定挖空洞）。</summary>
    CustomDiff = 4,
    /// <summary>复杂多边形场地（支持多外轮廓、多孔洞、凹多边形与 &gt;8 顶点）。</summary>
    ComplexPolygon = 5
}

/// <summary>单个场地挖空洞描述（圆形或可旋转矩形，零堆分配）。</summary>
public readonly struct ArenaCutout
{
    /// <summary>挖空洞中心 XZ 坐标。</summary>
    public Vector2 CenterXZ { get; init; }
    /// <summary>圆形半径或矩形半宽（yalms）。</summary>
    public float Radius { get; init; }
    /// <summary>矩形半长（yalms，仅 <see cref="IsRect"/> 为 true 时有效）。</summary>
    public float HalfLength { get; init; }
    /// <summary>矩形旋转弧度。</summary>
    public float RotationRad { get; init; }
    /// <summary>是否为矩形挖空洞（false 为圆形）。</summary>
    public bool IsRect { get; init; }

    /// <summary>构造圆形挖空洞。</summary>
    public static ArenaCutout Circle(Vector2 centerXZ, float radiusYalms) =>
        new() { CenterXZ = centerXZ, Radius = MathF.Max(0f, radiusYalms), IsRect = false };

    /// <summary>构造矩形挖空洞。</summary>
    public static ArenaCutout Rect(Vector2 centerXZ, float halfWidthYalms, float halfLengthYalms, float rotationRad = 0f) =>
        new()
        {
            CenterXZ = centerXZ,
            Radius = MathF.Max(0f, halfWidthYalms),
            HalfLength = MathF.Max(0f, halfLengthYalms),
            RotationRad = rotationRad,
            IsRect = true
        };
}

/// <summary>定长 16 个场地挖空洞的内联缓冲（零堆分配，支持如 D121 十三块岩石等复杂地形）。</summary>
[InlineArray(16)]
public struct ArenaCutoutBuffer16
{
    private ArenaCutout _element0;
}

/// <summary>
/// 场地边界值规约（零堆分配，支持最多 16 个挖空洞）。
/// </summary>
public readonly struct ArenaBoundsSpec
{
    /// <summary>默认玩家边缘碰撞内缩量（0.5y）。</summary>
    public const float DefaultEdgeInsetYalms = 0.5f;

    /// <summary>最大内联挖空洞数量。</summary>
    public const int MaxCutouts = 16;

    /// <summary>边界形状类别。</summary>
    public ArenaShape Shape { get; init; }

    /// <summary>场地中心（X, Z）。</summary>
    public Vector2 CenterXZ { get; init; }

    /// <summary>圆形半径或矩形半宽。</summary>
    public float HalfWidthOrRadius { get; init; }

    /// <summary>矩形半长。</summary>
    public float HalfLength { get; init; }

    /// <summary>旋转朝向弧度。</summary>
    public float RotationRad { get; init; }

    /// <summary>玩家边缘内缩量（默认 0.5y）。</summary>
    public float PlayerEdgeInsetYalms { get; init; }

    /// <summary>凸多边形顶点缓冲（最多 8 个）。</summary>
    public Vector2Buffer8 Vertices { get; init; }

    /// <summary>凸多边形有效顶点数。</summary>
    public byte VertexCount { get; init; }

    /// <summary>差集挖空洞中心（仅 <see cref="ArenaShape.CustomDiff"/>）。</summary>
    public Vector2 CutoutCenterXZ { get; init; }

    /// <summary>差集挖空洞半径或半宽。</summary>
    public float CutoutRadiusOrHalfWidth { get; init; }

    /// <summary>差集挖空洞半长（0 表示圆形洞，&gt;0 表示矩形洞）。</summary>
    public float CutoutHalfLength { get; init; }

    /// <summary>多挖空洞内联缓冲（最多 16 个，优先于旧版单洞字段）。</summary>
    public ArenaCutoutBuffer16 Cutouts { get; init; }

    /// <summary>有效多挖空洞数量（0..16）。</summary>
    public byte CutoutCount { get; init; }

    /// <summary>预烘焙复杂多边形场地实例（仅 <see cref="ArenaShape.ComplexPolygon"/> 有效）。</summary>
    public ComplexPolygonArena? ComplexPolygon { get; init; }

    /// <summary>创建复杂多边形场地规约。</summary>
    public static ArenaBoundsSpec FromComplexPolygon(
        ComplexPolygonArena complexPolygon,
        float edgeInsetYalms = DefaultEdgeInsetYalms)
    {
        ArgumentNullException.ThrowIfNull(complexPolygon);
        return new ArenaBoundsSpec
        {
            Shape = ArenaShape.ComplexPolygon,
            CenterXZ = complexPolygon.Centroid,
            ComplexPolygon = complexPolygon,
            PlayerEdgeInsetYalms = MathF.Max(0f, edgeInsetYalms)
        };
    }

    /// <summary>创建无界场地。</summary>
    public static ArenaBoundsSpec Unbounded() => new() { Shape = ArenaShape.Unbounded };

    /// <summary>创建圆形场地。</summary>
    public static ArenaBoundsSpec Circle(Vector2 centerXZ, float radiusYalms, float edgeInsetYalms = DefaultEdgeInsetYalms) =>
        new()
        {
            Shape = ArenaShape.Circle,
            CenterXZ = centerXZ,
            HalfWidthOrRadius = MathF.Max(0f, radiusYalms),
            PlayerEdgeInsetYalms = MathF.Max(0f, edgeInsetYalms)
        };

    /// <summary>创建可旋转矩形场地。</summary>
    public static ArenaBoundsSpec Rect(
        Vector2 centerXZ,
        float halfWidthYalms,
        float halfLengthYalms,
        float rotationRad = 0f,
        float edgeInsetYalms = DefaultEdgeInsetYalms) =>
        new()
        {
            Shape = ArenaShape.Rect,
            CenterXZ = centerXZ,
            HalfWidthOrRadius = MathF.Max(0f, halfWidthYalms),
            HalfLength = MathF.Max(0f, halfLengthYalms),
            RotationRad = rotationRad,
            PlayerEdgeInsetYalms = MathF.Max(0f, edgeInsetYalms)
        };

    /// <summary>创建凸多边形场地。</summary>
    public static ArenaBoundsSpec ConvexPolygon(ReadOnlySpan<Vector2> vertices, float edgeInsetYalms = DefaultEdgeInsetYalms)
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

        return new ArenaBoundsSpec
        {
            Shape = ArenaShape.ConvexPolygon,
            CenterXZ = centroid,
            Vertices = buffer,
            VertexCount = (byte)count,
            PlayerEdgeInsetYalms = MathF.Max(0f, edgeInsetYalms)
        };
    }

    /// <summary>创建外圆/外框减去内部挖空洞的差集场地。</summary>
    public static ArenaBoundsSpec CustomDiff(
        Vector2 centerXZ,
        float outerRadiusOrHalfWidth,
        float outerHalfLength,
        Vector2 cutoutCenterXZ,
        float cutoutRadiusOrHalfWidth,
        float cutoutHalfLength = 0f,
        float edgeInsetYalms = DefaultEdgeInsetYalms) =>
        new()
        {
            Shape = ArenaShape.CustomDiff,
            CenterXZ = centerXZ,
            HalfWidthOrRadius = MathF.Max(0f, outerRadiusOrHalfWidth),
            HalfLength = MathF.Max(0f, outerHalfLength),
            CutoutCenterXZ = cutoutCenterXZ,
            CutoutRadiusOrHalfWidth = MathF.Max(0f, cutoutRadiusOrHalfWidth),
            CutoutHalfLength = MathF.Max(0f, cutoutHalfLength),
            PlayerEdgeInsetYalms = MathF.Max(0f, edgeInsetYalms)
        };

    /// <summary>创建外圆/外框减去最多 16 个挖空洞的多洞组合场地（零堆分配）。</summary>
    public static ArenaBoundsSpec CustomMultiDiff(
        Vector2 centerXZ,
        float outerRadiusOrHalfWidth,
        float outerHalfLength,
        ReadOnlySpan<ArenaCutout> cutouts,
        float rotationRad = 0f,
        float edgeInsetYalms = DefaultEdgeInsetYalms)
    {
        var buffer = default(ArenaCutoutBuffer16);
        var count = Math.Min(cutouts.Length, MaxCutouts);
        for (var i = 0; i < count; i++)
            buffer[i] = cutouts[i];

        return new ArenaBoundsSpec
        {
            Shape = ArenaShape.CustomDiff,
            CenterXZ = centerXZ,
            HalfWidthOrRadius = MathF.Max(0f, outerRadiusOrHalfWidth),
            HalfLength = MathF.Max(0f, outerHalfLength),
            RotationRad = rotationRad,
            Cutouts = buffer,
            CutoutCount = (byte)count,
            PlayerEdgeInsetYalms = MathF.Max(0f, edgeInsetYalms)
        };
    }

    /// <summary>基于当前外轮廓附加最多 16 个挖空洞，返回新的组合场地规约。</summary>
    public ArenaBoundsSpec WithCutouts(ReadOnlySpan<ArenaCutout> cutouts)
    {
        if (cutouts.IsEmpty)
            return Shape == ArenaShape.CustomDiff
                ? (HalfLength > 0f
                    ? Rect(CenterXZ, HalfWidthOrRadius, HalfLength, RotationRad, PlayerEdgeInsetYalms)
                    : Circle(CenterXZ, HalfWidthOrRadius, PlayerEdgeInsetYalms))
                : this;

        var buffer = default(ArenaCutoutBuffer16);
        var count = Math.Min(cutouts.Length, MaxCutouts);
        for (var i = 0; i < count; i++)
            buffer[i] = cutouts[i];

        return this with
        {
            Shape = ArenaShape.CustomDiff,
            Cutouts = buffer,
            CutoutCount = (byte)count,
            CutoutRadiusOrHalfWidth = 0f,
            CutoutHalfLength = 0f
        };
    }

    /// <summary>零堆分配比较两份场地边界规约在几何上是否完全等价（含顶点与多挖空洞缓冲）。</summary>
    public bool GeometricallyEquals(in ArenaBoundsSpec other)
    {
        if (Shape != other.Shape
            || CenterXZ != other.CenterXZ
            || HalfWidthOrRadius != other.HalfWidthOrRadius
            || HalfLength != other.HalfLength
            || RotationRad != other.RotationRad
            || PlayerEdgeInsetYalms != other.PlayerEdgeInsetYalms
            || VertexCount != other.VertexCount
            || CutoutCenterXZ != other.CutoutCenterXZ
            || CutoutRadiusOrHalfWidth != other.CutoutRadiusOrHalfWidth
            || CutoutHalfLength != other.CutoutHalfLength
            || CutoutCount != other.CutoutCount
            || !ReferenceEquals(ComplexPolygon, other.ComplexPolygon))
        {
            return false;
        }

        var vc = Math.Min(VertexCount, (byte)8);
        var vA = Vertices;
        var vB = other.Vertices;
        for (var i = 0; i < vc; i++)
        {
            if (vA[i] != vB[i])
                return false;
        }

        var cc = Math.Min(CutoutCount, (byte)MaxCutouts);
        var cA = Cutouts;
        var cB = other.Cutouts;
        for (var i = 0; i < cc; i++)
        {
            var a = cA[i];
            var b = cB[i];
            if (a.CenterXZ != b.CenterXZ
                || a.Radius != b.Radius
                || a.HalfLength != b.HalfLength
                || a.RotationRad != b.RotationRad
                || a.IsRect != b.IsRect)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>转换为几何求解器 <see cref="ArenaBounds"/>。</summary>
    public ArenaBounds ToArenaBounds()
    {
        switch (Shape)
        {
            case ArenaShape.Circle:
                return ArenaBounds.CreateCircle(CenterXZ, HalfWidthOrRadius, PlayerEdgeInsetYalms);
            case ArenaShape.Rect:
                return ArenaBounds.CreateRect(CenterXZ, HalfWidthOrRadius, HalfLength, RotationRad, PlayerEdgeInsetYalms);
            case ArenaShape.ConvexPolygon:
            {
                var count = Math.Min(VertexCount, (byte)8);
                var buf = Vertices;
                Span<Vector2> verts = stackalloc Vector2[count];
                for (var i = 0; i < count; i++) verts[i] = buf[i];
                return ArenaBounds.CreateConvexPolygon(verts, PlayerEdgeInsetYalms);
            }
            case ArenaShape.CustomDiff:
            {
                ArenaBounds outer;
                if (VertexCount >= 3)
                {
                    var vc = Math.Min(VertexCount, (byte)8);
                    var vbuf = Vertices;
                    Span<Vector2> verts = stackalloc Vector2[vc];
                    for (var i = 0; i < vc; i++) verts[i] = vbuf[i];
                    outer = ArenaBounds.CreateConvexPolygon(verts, PlayerEdgeInsetYalms);
                }
                else
                {
                    outer = HalfLength > 0f
                        ? ArenaBounds.CreateRect(CenterXZ, HalfWidthOrRadius, HalfLength, RotationRad, PlayerEdgeInsetYalms)
                        : ArenaBounds.CreateCircle(CenterXZ, HalfWidthOrRadius, PlayerEdgeInsetYalms);
                }

                if (CutoutCount > 0)
                {
                    var count = Math.Min(CutoutCount, (byte)MaxCutouts);
                    var holes = new ArenaBounds[count];
                    var cbuf = Cutouts;
                    for (var i = 0; i < count; i++)
                    {
                        var c = cbuf[i];
                        holes[i] = c.IsRect || c.HalfLength > 0f
                            ? ArenaBounds.CreateRect(c.CenterXZ, c.Radius, c.HalfLength, c.RotationRad, 0f)
                            : ArenaBounds.CreateCircle(c.CenterXZ, c.Radius, 0f);
                    }
                    return ArenaBounds.CreateComposite(outer, holes, PlayerEdgeInsetYalms);
                }

                if (CutoutRadiusOrHalfWidth <= 0f)
                    return outer;

                var hole = CutoutHalfLength > 0f
                    ? ArenaBounds.CreateRect(CutoutCenterXZ, CutoutRadiusOrHalfWidth, CutoutHalfLength, 0f, 0f)
                    : ArenaBounds.CreateCircle(CutoutCenterXZ, CutoutRadiusOrHalfWidth, 0f);
                ArenaBounds[] singleHole = [hole];
                return ArenaBounds.CreateComposite(outer, singleHole, PlayerEdgeInsetYalms);
            }
            case ArenaShape.ComplexPolygon when ComplexPolygon is not null:
                return ArenaBounds.CreateComplexPolygon(ComplexPolygon, PlayerEdgeInsetYalms);
            default:
                return ArenaBounds.CreateUnbounded();
        }
    }
}

/// <summary>走位目标提示类别。</summary>
public enum GoalHintKind : byte
{
    /// <summary>固定坐标锚点。</summary>
    PointAnchor = 0,
    /// <summary>踩塔/分摊圆盘。</summary>
    SoakDisk = 1,
    /// <summary>跟随队友分摊。</summary>
    StackOnAlly = 2,
    /// <summary>跟随亲信 NPC 参考点。</summary>
    FollowNpc = 3,
    /// <summary>远离某中心或禁区圆。</summary>
    StayOutside = 4,
    /// <summary>直线分摊走廊（自起点经被点名队友延伸的定向矩形分摊区）。</summary>
    LineStack = 5
}

/// <summary>机制层输出的走位目标规约（纯值类型）。</summary>
public readonly struct GoalHintSpec
{
    /// <summary>目标类别。</summary>
    public GoalHintKind Kind { get; init; }

    /// <summary>目标 XZ 坐标。</summary>
    public Vector2 TargetXZ { get; init; }

    /// <summary>直线分摊走廊起点 XZ 坐标（如首领位置；仅 <see cref="GoalHintKind.LineStack"/> 使用）。</summary>
    public Vector2 OriginXZ { get; init; }

    /// <summary>直线分摊沿射线最大长度（yalms；&lt;= 0 时按起点至目标距离自动推导）。</summary>
    public float LengthYalms { get; init; }

    /// <summary>直线分摊沿射线最小距离（yalms，避开站入首领中心；&lt;= 0 时默认 1.5y）。</summary>
    public float MinAlongYalms { get; init; }

    /// <summary>作用半径（踩塔半径 / 分摊半径 / 直线分摊半宽 / 远离最小距离）。</summary>
    public float RadiusYalms { get; init; }

    /// <summary>关联实体 ID（如分摊队友或亲信 NPC）。</summary>
    public ulong TargetEntityId { get; init; }

    /// <summary>Single unrestricted circular stack on another party member.</summary>
    public bool IsPartyStack { get; init; }

    /// <summary>受影响小队成员位掩码（默认全员 <see cref="PartyBitMask.All8"/>）。</summary>
    public PartyBitMask TargetPartyMask { get; init; }

    /// <summary>目标权重。</summary>
    public float Weight { get; init; }

    /// <summary>生效起始时刻（秒）。</summary>
    public float StartSec { get; init; }

    /// <summary>生效结束时刻（秒）。</summary>
    public float EndSec { get; init; }

    /// <summary>到达死区半径（yalms）。</summary>
    public float DeadbandYalms { get; init; }

    /// <summary>是否为必达硬目标。</summary>
    public bool IsMandatory { get; init; }

    /// <summary>是否要求精确站位占格（null 视为 true，保持既有行为兼容）。</summary>
    public bool? RequiresExactOccupancy { get; init; }

    private readonly byte _requiredIslandIdPlusOne;

    /// <summary>要求所在岛屿 ID + 1（0 = 不限岛屿，1..255 = 岛屿 0..254；零初始化安全）。</summary>
    public byte RequiredIslandIdPlusOne
    {
        get => _requiredIslandIdPlusOne;
        init => _requiredIslandIdPlusOne = value;
    }

    /// <summary>目标要求所在平台岛屿 ID（<see cref="HazardStateCondition.AnyIsland"/> 表示不限）。</summary>
    public byte RequiredIslandId
    {
        get => _requiredIslandIdPlusOne == 0 ? HazardStateCondition.AnyIsland : (byte)(_requiredIslandIdPlusOne - 1);
        init => _requiredIslandIdPlusOne = value == HazardStateCondition.AnyIsland ? (byte)0 : (byte)(value + 1);
    }

    /// <summary>目标要求具备的遍历状态位掩码。</summary>
    public TraversalStateMask RequiredStateMask { get; init; }

    /// <summary>目标禁止具备的遍历状态位掩码。</summary>
    public TraversalStateMask ForbiddenStateMask { get; init; }

    /// <summary>是否仅在击退实际生效时成立（Plan A 防击退或已免疫时自动抑制，确认窗超时自动回退恢复）。</summary>
    public bool KnockbackDependent { get; init; }
}
