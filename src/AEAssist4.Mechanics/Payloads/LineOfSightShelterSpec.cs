using System.Numerics;
using System.Runtime.CompilerServices;

namespace AEAssist4.Mechanics;

/// <summary>视线遮挡（Line of Sight）阴影模式。</summary>
public enum LineOfSightMode : byte
{
    /// <summary>径向圆锥阴影（自来源原点穿过遮挡体圆形投影至 <c>MaxRangeYalms</c>）。</summary>
    Radial = 0,
    /// <summary>平行矩形阴影（沿 <c>FacingRad</c> 方向在每个遮挡体后方投射矩形阴影）。</summary>
    Rect = 1
}

/// <summary>单个动态视线遮挡体快照（圆形岩石/冰柱/陨石）。</summary>
public readonly struct LineOfSightBlocker
{
    /// <summary>遮挡体中心 XZ 坐标。</summary>
    public Vector2 CenterXZ { get; init; }

    /// <summary>遮挡体碰撞半径（yalms）。</summary>
    public float RadiusYalms { get; init; }

    /// <summary>构造视线遮挡体。</summary>
    public LineOfSightBlocker(Vector2 centerXZ, float radiusYalms)
    {
        CenterXZ = centerXZ;
        RadiusYalms = MathF.Max(0f, radiusYalms);
    }
}

/// <summary>定长 16 个视线遮挡体的内联值类型缓冲（零堆分配）。</summary>
[InlineArray(16)]
public struct LineOfSightBlockerBuffer16
{
    private LineOfSightBlocker _element0;
}

/// <summary>单个线段视线遮挡墙快照（用于复杂掩体如 <c>CastLineOfSightAOEComplex</c>）。</summary>
public readonly struct LineOfSightSegmentBlocker
{
    /// <summary>线段起点 XZ。</summary>
    public Vector2 A { get; init; }
    /// <summary>线段终点 XZ。</summary>
    public Vector2 B { get; init; }
    /// <summary>墙体半厚度（yalms）。</summary>
    public float HalfThicknessYalms { get; init; }

    /// <summary>构造线段视线遮挡墙。</summary>
    public LineOfSightSegmentBlocker(Vector2 a, Vector2 b, float halfThicknessYalms = 0.25f)
    {
        A = a;
        B = b;
        HalfThicknessYalms = MathF.Max(0f, halfThicknessYalms);
    }
}

/// <summary>定长 8 条线段视线遮挡墙的内联值类型缓冲（零堆分配）。</summary>
[InlineArray(8)]
public struct LineOfSightSegmentBlockerBuffer8
{
    private LineOfSightSegmentBlocker _element0;
}

/// <summary>
/// 视线遮挡（LoS）掩体规约（零堆分配）：描述全范围危险及其后方可躲避的存活遮挡体阴影安全区。
/// </summary>
public readonly struct LineOfSightShelterSpec
{
    /// <summary>最大内联遮挡体数量。</summary>
    public const int MaxBlockers = 16;

    /// <summary>最大内联线段遮挡墙数量。</summary>
    public const int MaxSegmentBlockers = 8;

    /// <summary>稳定原语标识。</summary>
    public uint Id { get; init; }

    /// <summary>关联的技能 ActionId（非零时优先用于宿主元数据归因与自动感知抑制）。</summary>
    public uint ActionId { get; init; }

    /// <summary>阴影模式（径向或矩形）。</summary>
    public LineOfSightMode Mode { get; init; }

    /// <summary>危险来源原点 XZ 坐标（径向模式为施法原点，矩形模式为基准原点）。</summary>
    public Vector2 OriginXZ { get; init; }

    /// <summary>危险最大射程（yalms）。</summary>
    public float MaxRangeYalms { get; init; }

    /// <summary>矩形模式阴影朝向弧度（游戏约定 <c>(sin f, cos f)</c>）。</summary>
    public float FacingRad { get; init; }

    /// <summary>矩形模式危险半宽（&lt;= 0 表示覆盖全宽）。</summary>
    public float HalfWidthYalms { get; init; }

    /// <summary>危险生效起始时刻（秒）。</summary>
    public float StartSec { get; init; }

    /// <summary>危险生效结束时刻（秒）。</summary>
    public float EndSec { get; init; }

    /// <summary>遮挡体碰撞圈内部是否本身安全（false 时须站在遮挡体后方阴影内）。</summary>
    public bool SafeInsideHitbox { get; init; }

    /// <summary>遮挡体本身是否不可穿越（true 时碰撞圈内部判为不可站立/不安全）。</summary>
    public bool BlockersImpassable { get; init; }

    /// <summary>遮挡体有效视线阴影半径相对碰撞半径的缩放系数（0 或越界视为 1.0；&lt; 1 时保持碰撞半径与逃生候选距离不变，仅保守收窄阴影半角/半宽以防棱柱掩体擦边被秒）。</summary>
    public float BlockerShadowRadiusScale { get; init; }

    /// <summary>危险权重（默认 5.0）。</summary>
    public float DangerWeight { get; init; }

    /// <summary>归属/施法者实体 ID。</summary>
    public ulong OwnerEntityId { get; init; }

    /// <summary>受影响小队成员位掩码（默认全员）。</summary>
    public PartyBitMask TargetPartyMask { get; init; }

    /// <summary>存活遮挡体内联缓冲。</summary>
    public LineOfSightBlockerBuffer16 Blockers { get; init; }

    /// <summary>有效遮挡体数量（0..16）。</summary>
    public byte BlockerCount { get; init; }

    /// <summary>线段遮挡墙内联缓冲（最多 8 条）。</summary>
    public LineOfSightSegmentBlockerBuffer8 SegmentBlockers { get; init; }

    /// <summary>有效线段遮挡墙数量（0..8）。</summary>
    public byte SegmentBlockerCount { get; init; }

    /// <summary>无损转换为单槽位 <see cref="HazardPrimitive"/>（仅占用 <c>HazardMask</c> 的 1 个槽位）。</summary>
    public HazardPrimitive ToHazardPrimitive() =>
        HazardPrimitive.CreateLineOfSight(in this) with { ActionId = ActionId };
}
