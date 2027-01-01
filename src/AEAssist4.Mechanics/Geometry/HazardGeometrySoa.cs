using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>视线遮挡（LoS）冷池元数据条目（纯值类型）。</summary>
public readonly struct LoSMeta
{
    /// <summary>遮挡阴影模式。</summary>
    public LineOfSightMode Mode { get; init; }
    /// <summary>有效遮挡体数量（0..16）。</summary>
    public byte BlockerCount { get; init; }
    /// <summary>遮挡体内部是否安全。</summary>
    public bool SafeInsideHitbox { get; init; }
    /// <summary>遮挡体内部是否不可穿越。</summary>
    public bool BlockersImpassable { get; init; }
    /// <summary>遮挡体有效阴影半径缩放系数（0 视为 1.0）。</summary>
    public float BlockerShadowRadiusScale { get; init; }
    public byte SegmentBlockerCount { get; init; }
    public LineOfSightSegmentBlockerBuffer8 SegmentBlockers { get; init; }
}

/// <summary>
/// 零堆分配危险原语平面 SOA 容器（实例字段，符合 AEAS0011）：
/// 将 36 B/槽的超热 SDF 核、次热元数据与极少数复杂几何冷池彻底分离，
/// 64 槽超热 SDF 扫描集仅 2,304 B（常驻 L1 Cache），相对旧 <see cref="HazardPrimitive"/> 数组缩减 94%。
/// </summary>
public sealed class HazardGeometrySoa
{
    /// <summary>表示当前槽位无关联冷池条目。</summary>
    public const ushort NoAux = ushort.MaxValue;
    /// <summary>危险原语是否处于移动或旋转态标志位。</summary>
    public const byte FlagMovingOrRotating = 1 << 0;
    /// <summary>在常规窗口 SDF 评估中是否跳过该原语（如击退逆像）。</summary>
    public const byte FlagSkipInWindowSdf = 1 << 1;
    /// <summary>是否反转安全区语义（形状内部安全、外部危险）。</summary>
    public const byte FlagInvertedSafeZone = 1 << 2;
    private const byte FlagSuppressSpatialPreemptionJitter = 1 << 3;
    private const byte FlagBlocksKnockbackTransit = 1 << 4;
    private const byte FlagContinuousAvoidance = 1 << 5;

    /// <summary>最大主危险槽容量。</summary>
    public readonly int Capacity;
    /// <summary>当前有效危险原语数量。</summary>
    public int Count;
    /// <summary>当前冷多边形池已用数量。</summary>
    public int PolygonPoolCount;
    /// <summary>当前冷视线遮挡池已用数量。</summary>
    public int LoSPoolCount;
    /// <summary>当前冷击退逆像场地池已用数量。</summary>
    public int PreImagePoolCount;

    // === 超热 SDF 核（36 B/槽；64 槽 = 2,304 B，零引用字段）===
    /// <summary>原点 XZ（8 B/槽）。</summary>
    public readonly Vector2[] Origin;
    /// <summary>主尺寸参数（4 B/槽）。</summary>
    public readonly float[] Param1;
    /// <summary>次尺寸参数（4 B/槽）。</summary>
    public readonly float[] Param2;
    /// <summary>第三尺寸参数（4 B/槽）。</summary>
    public readonly float[] Param3;
    /// <summary>朝向弧度（4 B/槽）。</summary>
    public readonly float[] FacingRad;
    /// <summary>生效起始时刻（4 B/槽）。</summary>
    public readonly float[] StartSec;
    /// <summary>生效结束时刻（4 B/槽）。</summary>
    public readonly float[] EndSec;
    /// <summary>形状类型（1 B/槽）。</summary>
    public readonly byte[] Kind;
    /// <summary>快路径标志位（1 B/槽）。</summary>
    public readonly byte[] Flags;
    /// <summary>冷池索引（2 B/槽，无关联为 <see cref="NoAux"/>）。</summary>
    public readonly ushort[] AuxIndex;

    // === 次热属性（~48 B/槽，零引用字段）===
    /// <summary>原语稳定标识。</summary>
    public readonly uint[] Id;
    /// <summary>辅助二维点（胶囊终点 / 击退场地中心）。</summary>
    public readonly Vector2[] SecondaryPoint;
    /// <summary>线速度向量。</summary>
    public readonly Vector2[] LinearVel;
    /// <summary>运动参考基准时刻（秒）。</summary>
    public readonly float[] MotionRefSec;
    /// <summary>角速度（rad/s）。</summary>
    public readonly float[] AngularVel;
    /// <summary>危险权重。</summary>
    public readonly float[] DangerWeight;
    /// <summary>归属实体 ID。</summary>
    public readonly ulong[] OwnerEntityId;
    /// <summary>遍历状态与岛屿条件。</summary>
    public readonly HazardStateCondition[] StateCond;
    /// <summary>确定性层级。</summary>
    public readonly byte[] Certainty;
    /// <summary>击退逆像子模式。</summary>
    public readonly byte[] KbMode;
    /// <summary>禁止瞬移穿越的屏障时间窗。</summary>
    public readonly BlinkBarrier[] BlinkBarrier;

    // === 冷辅助池（仅 Polygon / LoS / KnockbackPreImage 占用）===
    /// <summary>多边形顶点池。</summary>
    public readonly Vector2Buffer8[] PolygonPool;
    /// <summary>多边形有效顶点数。</summary>
    public readonly byte[] PolygonVertexCount;
    /// <summary>视线遮挡体缓冲池。</summary>
    public readonly LineOfSightBlockerBuffer16[] LoSPool;
    /// <summary>视线遮挡元数据池。</summary>
    public readonly LoSMeta[] LoSMetas;
    /// <summary>精确击退逆像场地池（全槽仅含少量 GC 引用）。</summary>
    public readonly ArenaBounds[] PreImageArenaPool;
    /// <summary>击退逆像扩展物理语义冷池（安全墙/停墙/最小距离/作用范围）。</summary>
    public readonly KnockbackPreImageExtras[] PreImageExtrasPool;

    /// <summary>构造指定容量的平面 SOA 危险容器。</summary>
    public HazardGeometrySoa(int capacity, int polygonPoolCapacity = 8, int loSPoolCapacity = 8, int preImagePoolCapacity = 4)
    {
        if (capacity <= 0)
            throw new ArgumentOutOfRangeException(nameof(capacity));

        Capacity = capacity;
        Origin = new Vector2[capacity];
        Param1 = new float[capacity];
        Param2 = new float[capacity];
        Param3 = new float[capacity];
        FacingRad = new float[capacity];
        StartSec = new float[capacity];
        EndSec = new float[capacity];
        Kind = new byte[capacity];
        Flags = new byte[capacity];
        AuxIndex = new ushort[capacity];

        Id = new uint[capacity];
        SecondaryPoint = new Vector2[capacity];
        LinearVel = new Vector2[capacity];
        MotionRefSec = new float[capacity];
        AngularVel = new float[capacity];
        DangerWeight = new float[capacity];
        OwnerEntityId = new ulong[capacity];
        StateCond = new HazardStateCondition[capacity];
        Certainty = new byte[capacity];
        KbMode = new byte[capacity];
        BlinkBarrier = new BlinkBarrier[capacity];

        PolygonPool = polygonPoolCapacity > 0 ? new Vector2Buffer8[polygonPoolCapacity] : [];
        PolygonVertexCount = polygonPoolCapacity > 0 ? new byte[polygonPoolCapacity] : [];
        LoSPool = loSPoolCapacity > 0 ? new LineOfSightBlockerBuffer16[loSPoolCapacity] : [];
        LoSMetas = loSPoolCapacity > 0 ? new LoSMeta[loSPoolCapacity] : [];
        PreImageArenaPool = preImagePoolCapacity > 0 ? new ArenaBounds[preImagePoolCapacity] : [];
        PreImageExtrasPool = preImagePoolCapacity > 0 ? new KnockbackPreImageExtras[preImagePoolCapacity] : [];
    }

    /// <summary>清空当前帧计数与冷池引用（O(冷池) 零堆分配）。</summary>
    public void Clear()
    {
        Count = 0;
        PolygonPoolCount = 0;
        LoSPoolCount = 0;
        if (PreImagePoolCount > 0)
        {
            Array.Clear(PreImageArenaPool, 0, PreImagePoolCount);
            Array.Clear(PreImageExtrasPool, 0, PreImagePoolCount);
            PreImagePoolCount = 0;
        }
    }

    /// <summary>从 <see cref="HazardPrimitive"/> 切片批量写入 SOA 容器（溢出部分静默截断，不抛异常）。</summary>
    public void CopyFrom(ReadOnlySpan<HazardPrimitive> hazards)
    {
        Clear();
        var n = Math.Min(hazards.Length, Capacity);
        for (var i = 0; i < n; i++)
            WriteSlot(i, in hazards[i]);
        Count = n;
    }

    /// <summary>将第 <paramref name="index"/> 槽重建为值类型 <see cref="HazardPrimitive"/>（供兼容路径按需使用）。</summary>
    public HazardPrimitive ReadPrimitive(int index)
    {
        var aux = AuxIndex[index];
        var kind = (HazardKind)Kind[index];
        var isMoving = (Flags[index] & FlagMovingOrRotating) != 0;
        var isInverted = (Flags[index] & FlagInvertedSafeZone) != 0;

        Vector2Buffer8 polyVerts = default;
        byte polyCount = 0;
        LoSMeta los = default;
        LineOfSightBlockerBuffer16 losBlockers = default;
        var preImageArena = default(ArenaBounds);
        var preImageExtras = default(KnockbackPreImageExtras);

        if (aux != NoAux)
        {
            if (kind == HazardKind.Polygon && aux < PolygonPoolCount)
            {
                polyVerts = PolygonPool[aux];
                polyCount = PolygonVertexCount[aux];
            }
            else if (kind == HazardKind.LineOfSight && aux < LoSPoolCount)
            {
                los = LoSMetas[aux];
                losBlockers = LoSPool[aux];
            }
            else if (kind == HazardKind.KnockbackPreImage && aux < PreImagePoolCount)
            {
                preImageArena = PreImageArenaPool[aux];
                preImageExtras = PreImageExtrasPool[aux];
            }
        }

        return new HazardPrimitive
        {
            Id = Id[index],
            Kind = kind,
            Certainty = (HazardCertainty)Certainty[index],
            Origin = Origin[index],
            SecondaryPoint = SecondaryPoint[index],
            FacingRadians = FacingRad[index],
            Param1 = Param1[index],
            Param2 = Param2[index],
            Param3 = Param3[index],
            PolygonVertices = polyVerts,
            VertexCount = polyCount,
            KnockbackMode = (KnockbackPreImageMode)KbMode[index],
            StartSec = StartSec[index],
            EndSec = EndSec[index],
            IsMovingOrRotating = isMoving,
            MotionRefSec = MotionRefSec[index],
            LinearVelocity = LinearVel[index],
            AngularVelocityRadPerSec = AngularVel[index],
            OwnerEntityId = OwnerEntityId[index],
            DangerWeight = DangerWeight[index],
            StateCondition = StateCond[index],
            PreImageArena = preImageArena,
            KnockbackExtras = preImageExtras,
            SuppressSpatialPreemptionJitter = (Flags[index] & FlagSuppressSpatialPreemptionJitter) != 0,
            LoSMode = los.Mode,
            LoSBlockers = losBlockers,
            LoSBlockerCount = los.BlockerCount,
            LoSSegmentBlockers = los.SegmentBlockers,
            LoSSegmentBlockerCount = los.SegmentBlockerCount,
            LoSSafeInsideHitbox = los.SafeInsideHitbox,
            LoSBlockersImpassable = los.BlockersImpassable,
            LoSBlockerShadowRadiusScale = los.BlockerShadowRadiusScale,
            IsInvertedSafeZone = isInverted,
            BlinkBarrier = BlinkBarrier[index],
            BlocksKnockbackTransit = (Flags[index] & FlagBlocksKnockbackTransit) != 0,
            IsContinuousAvoidance = (Flags[index] & FlagContinuousAvoidance) != 0
        };
    }

    private void WriteSlot(int index, in HazardPrimitive h)
    {
        Origin[index] = h.Origin;
        Param1[index] = h.Param1;
        Param2[index] = h.Param2;
        Param3[index] = h.Param3;
        FacingRad[index] = h.FacingRadians;
        StartSec[index] = h.StartSec;
        EndSec[index] = h.EndSec;
        Kind[index] = (byte)h.Kind;

        byte flags = 0;
        if (h.IsMovingOrRotating)
            flags |= FlagMovingOrRotating;
        if (h.Kind == HazardKind.KnockbackPreImage)
            flags |= FlagSkipInWindowSdf;
        if (h.IsInvertedSafeZone)
            flags |= FlagInvertedSafeZone;
        if (h.SuppressSpatialPreemptionJitter)
            flags |= FlagSuppressSpatialPreemptionJitter;
        if (h.BlocksKnockbackTransit)
            flags |= FlagBlocksKnockbackTransit;
        if (h.IsContinuousAvoidance)
            flags |= FlagContinuousAvoidance;
        Flags[index] = flags;

        Id[index] = h.Id;
        SecondaryPoint[index] = h.SecondaryPoint;
        LinearVel[index] = h.LinearVelocity;
        MotionRefSec[index] = h.MotionRefSec;
        AngularVel[index] = h.AngularVelocityRadPerSec;
        DangerWeight[index] = h.DangerWeight;
        OwnerEntityId[index] = h.OwnerEntityId;
        StateCond[index] = h.StateCondition;
        Certainty[index] = (byte)h.Certainty;
        KbMode[index] = (byte)h.KnockbackMode;
        BlinkBarrier[index] = h.BlinkBarrier;

        var aux = NoAux;
        if (h.Kind == HazardKind.Polygon && PolygonPoolCount < PolygonPool.Length)
        {
            aux = (ushort)PolygonPoolCount++;
            PolygonPool[aux] = h.PolygonVertices;
            PolygonVertexCount[aux] = h.VertexCount;
        }
        else if (h.Kind == HazardKind.LineOfSight && LoSPoolCount < LoSPool.Length)
        {
            aux = (ushort)LoSPoolCount++;
            LoSPool[aux] = h.LoSBlockers;
            LoSMetas[aux] = new LoSMeta
            {
                Mode = h.LoSMode,
                BlockerCount = h.LoSBlockerCount,
                SegmentBlockerCount = h.LoSSegmentBlockerCount,
                SegmentBlockers = h.LoSSegmentBlockers,
                SafeInsideHitbox = h.LoSSafeInsideHitbox,
                BlockersImpassable = h.LoSBlockersImpassable,
                BlockerShadowRadiusScale = h.LoSBlockerShadowRadiusScale
            };
        }
        else if (h.Kind == HazardKind.KnockbackPreImage && PreImagePoolCount < PreImageArenaPool.Length)
        {
            aux = (ushort)PreImagePoolCount++;
            PreImageArenaPool[aux] = h.PreImageArena;
            PreImageExtrasPool[aux] = h.KnockbackExtras;
        }
        AuxIndex[index] = aux;
    }
}
