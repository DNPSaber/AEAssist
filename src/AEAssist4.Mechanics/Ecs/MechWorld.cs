using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>
/// 平面热字段 SOA 生命周期表（零装箱、零字典，约 17.5 KB，完全驻留 L1d Cache）。
/// </summary>
public sealed class LifetimeTable
{
    /// <summary>稠密数组对应实体槽位。</summary>
    public readonly ushort[] DenseToSlot;
    /// <summary>实体槽位对应稠密下标（-1 表示未挂载）。</summary>
    public readonly int[] SlotToDense;
    /// <summary>生命周期作用域。</summary>
    public readonly LifecycleScope[] Scope;
    /// <summary>标志位（bit0=已标记销毁, bit1=由 EventCast 清除）。</summary>
    public readonly byte[] Flags;
    /// <summary>阶段代次。</summary>
    public readonly ushort[] PhaseGen;
    /// <summary>绝对过期秒数（Timed 生效）。</summary>
    public readonly float[] ExpireAtSec;
    /// <summary>绑定技能 ID。</summary>
    public readonly uint[] BoundActionId;
    /// <summary>绑定状态 ID（供 OnStatusLose 精准回收）。</summary>
    public readonly uint[] BoundStatusId;
    /// <summary>单调咏唱实例序号（防止连续两段同 ActionId 咏唱误删）。</summary>
    public readonly uint[] CastInstanceSeq;
    /// <summary>绑定实体 ID。</summary>
    public readonly ulong[] BoundEntityId;

    private int _count;

    /// <summary>构造预分配生命周期表。</summary>
    public LifetimeTable(int maxEntities)
    {
        DenseToSlot = new ushort[maxEntities];
        SlotToDense = new int[maxEntities];
        Array.Fill(SlotToDense, -1);
        Scope = new LifecycleScope[maxEntities];
        Flags = new byte[maxEntities];
        PhaseGen = new ushort[maxEntities];
        ExpireAtSec = new float[maxEntities];
        BoundActionId = new uint[maxEntities];
        BoundStatusId = new uint[maxEntities];
        CastInstanceSeq = new uint[maxEntities];
        BoundEntityId = new ulong[maxEntities];
    }

    /// <summary>当前有效条目数。</summary>
    public int Count => _count;

    /// <summary>添加或获取指定槽位的稠密下标。</summary>
    public int AddOrGet(ushort slotIndex)
    {
        var idx = SlotToDense[slotIndex];
        if (idx >= 0)
            return idx;
        idx = _count++;
        DenseToSlot[idx] = slotIndex;
        SlotToDense[slotIndex] = idx;
        return idx;
    }

    /// <summary>按交换删除移除槽位记录。</summary>
    public void Remove(ushort slotIndex)
    {
        var idx = SlotToDense[slotIndex];
        if (idx < 0)
            return;
        var last = --_count;
        if (idx != last)
        {
            var movedSlot = DenseToSlot[last];
            DenseToSlot[idx] = movedSlot;
            SlotToDense[movedSlot] = idx;
            Scope[idx] = Scope[last];
            Flags[idx] = Flags[last];
            PhaseGen[idx] = PhaseGen[last];
            ExpireAtSec[idx] = ExpireAtSec[last];
            BoundActionId[idx] = BoundActionId[last];
            BoundStatusId[idx] = BoundStatusId[last];
            CastInstanceSeq[idx] = CastInstanceSeq[last];
            BoundEntityId[idx] = BoundEntityId[last];
        }
        Scope[last] = default;
        Flags[last] = 0;
        PhaseGen[last] = 0;
        ExpireAtSec[last] = 0f;
        BoundActionId[last] = 0u;
        BoundStatusId[last] = 0u;
        CastInstanceSeq[last] = 0u;
        BoundEntityId[last] = 0UL;
        SlotToDense[slotIndex] = -1;
    }

    /// <summary>清空全表。</summary>
    public void Clear()
    {
        for (var i = 0; i < _count; i++)
            SlotToDense[DenseToSlot[i]] = -1;
        Array.Clear(Scope, 0, _count);
        Array.Clear(Flags, 0, _count);
        Array.Clear(PhaseGen, 0, _count);
        Array.Clear(ExpireAtSec, 0, _count);
        Array.Clear(BoundActionId, 0, _count);
        Array.Clear(BoundStatusId, 0, _count);
        Array.Clear(CastInstanceSeq, 0, _count);
        Array.Clear(BoundEntityId, 0, _count);
        _count = 0;
    }
}

/// <summary>
/// 平面热字段 SOA 危险实例表（多边形顶点放旁路池，无大结构体拷贝）。
/// </summary>
public sealed class HazardSoaTable
{
    /// <summary>无辅助池槽哨兵。</summary>
    public const ushort NoAux = ushort.MaxValue;

    /// <summary>稠密下标到实体槽位映射。</summary>
    public readonly ushort[] DenseToSlot;
    /// <summary>实体槽位到稠密下标映射。</summary>
    public readonly int[] SlotToDense;
    /// <summary>危险形状。</summary>
    public readonly HazardShape[] Shape;
    /// <summary>归属确定性。</summary>
    public readonly HazardCertainty[] Certainty;
    /// <summary>产出源类别。</summary>
    public readonly MechRuleSource[] Source;
    /// <summary>标志位（bit0=未来波次, bit1=超16洞降级Voidzone）。</summary>
    public readonly byte[] Flags;
    /// <summary>关联技能 ID。</summary>
    public readonly uint[] ActionId;
    /// <summary>稳定诊断 ID。</summary>
    public readonly uint[] HazardId;
    /// <summary>原点 XZ。</summary>
    public readonly Vector2[] OriginXZ;
    /// <summary>辅助点 XZ（胶囊终点等）。</summary>
    public readonly Vector2[] SecondaryXZ;
    /// <summary>朝向弧度。</summary>
    public readonly float[] FacingRad;
    /// <summary>主尺寸（半径/外半径/前向长度）。</summary>
    public readonly float[] Param1;
    /// <summary>次尺寸（内半径/半角/半宽）。</summary>
    public readonly float[] Param2;
    /// <summary>第三尺寸（矩形后向长度）。</summary>
    public readonly float[] Param3;
    /// <summary>起始生效秒数。</summary>
    public readonly float[] StartSec;
    /// <summary>结束生效秒数。</summary>
    public readonly float[] EndSec;
    /// <summary>危险权重。</summary>
    public readonly float[] DangerWeight;
    /// <summary>归属实体 ID。</summary>
    public readonly ulong[] OwnerEntityId;
    /// <summary>多边形旁路池索引。</summary>
    public readonly ushort[] PolyPoolIndex;
    /// <summary>多边形顶点旁路池（16 槽）。</summary>
    public readonly Vector2Buffer8[] PolyVertexPool;
    /// <summary>多边形有效顶点数。</summary>
    public readonly byte[] PolyVertexCounts;

    private int _count;
    private int _polyPoolTop;

    /// <summary>构造危险表。</summary>
    public HazardSoaTable(int maxEntities, int capacity, int polyPoolCapacity = 16)
    {
        DenseToSlot = new ushort[capacity];
        SlotToDense = new int[maxEntities];
        Array.Fill(SlotToDense, -1);
        Shape = new HazardShape[capacity];
        Certainty = new HazardCertainty[capacity];
        Source = new MechRuleSource[capacity];
        Flags = new byte[capacity];
        ActionId = new uint[capacity];
        HazardId = new uint[capacity];
        OriginXZ = new Vector2[capacity];
        SecondaryXZ = new Vector2[capacity];
        FacingRad = new float[capacity];
        Param1 = new float[capacity];
        Param2 = new float[capacity];
        Param3 = new float[capacity];
        StartSec = new float[capacity];
        EndSec = new float[capacity];
        DangerWeight = new float[capacity];
        OwnerEntityId = new ulong[capacity];
        PolyPoolIndex = new ushort[capacity];
        Array.Fill(PolyPoolIndex, NoAux);
        PolyVertexPool = new Vector2Buffer8[polyPoolCapacity];
        PolyVertexCounts = new byte[polyPoolCapacity];
    }

    /// <summary>容量上限。</summary>
    public int Capacity => DenseToSlot.Length;
    /// <summary>当前活跃危险数。</summary>
    public int Count => _count;

    /// <summary>分配一个多边形旁路池槽位（满则回绕覆写并记录溢出）。</summary>
    public ushort AllocPolySlot(in Vector2Buffer8 verts, byte count, MechWorld world)
    {
        if (_polyPoolTop >= PolyVertexPool.Length)
        {
            world.RecordOverflow(MechStoreKind.PolyVertexPool);
            return NoAux;
        }
        var idx = _polyPoolTop++;
        PolyVertexPool[idx] = verts;
        PolyVertexCounts[idx] = count;
        return (ushort)idx;
    }

    /// <summary>尝试添加或更新槽位；满池时按最早非即死条目确定性淘汰。</summary>
    public int TryAddOrReplace(ushort slotIndex, float candidateWeight, MechWorld world, out ushort evictedSlot)
    {
        evictedSlot = ushort.MaxValue;
        var existing = SlotToDense[slotIndex];
        if (existing >= 0)
            return existing;

        if (_count < Capacity)
        {
            var idx = _count++;
            DenseToSlot[idx] = slotIndex;
            SlotToDense[slotIndex] = idx;
            PolyPoolIndex[idx] = NoAux;
            return idx;
        }

        // 确定性溢出降级：淘汰 EndSec 最早且非即死（DangerWeight < 3f）的旧条目。
        world.RecordOverflow(MechStoreKind.Hazard);
        var victim = -1;
        var earliestEnd = float.PositiveInfinity;
        for (var i = 0; i < _count; i++)
        {
            if (DangerWeight[i] >= 3.0f)
                continue;
            if (EndSec[i] < earliestEnd)
            {
                earliestEnd = EndSec[i];
                victim = i;
            }
        }

        if (victim < 0 && candidateWeight >= 3.0f)
        {
            for (var i = 0; i < _count; i++)
            {
                if (EndSec[i] < earliestEnd)
                {
                    earliestEnd = EndSec[i];
                    victim = i;
                }
            }
        }

        if (victim < 0)
            return -1;

        evictedSlot = DenseToSlot[victim];
        SlotToDense[evictedSlot] = -1;
        DenseToSlot[victim] = slotIndex;
        SlotToDense[slotIndex] = victim;
        PolyPoolIndex[victim] = NoAux;
        return victim;
    }

    /// <summary>交换删除指定实体槽位。</summary>
    public void Remove(ushort slotIndex)
    {
        var idx = SlotToDense[slotIndex];
        if (idx < 0)
            return;
        var last = --_count;
        if (idx != last)
        {
            var moved = DenseToSlot[last];
            DenseToSlot[idx] = moved;
            SlotToDense[moved] = idx;
            Shape[idx] = Shape[last];
            Certainty[idx] = Certainty[last];
            Source[idx] = Source[last];
            Flags[idx] = Flags[last];
            ActionId[idx] = ActionId[last];
            HazardId[idx] = HazardId[last];
            OriginXZ[idx] = OriginXZ[last];
            SecondaryXZ[idx] = SecondaryXZ[last];
            FacingRad[idx] = FacingRad[last];
            Param1[idx] = Param1[last];
            Param2[idx] = Param2[last];
            Param3[idx] = Param3[last];
            StartSec[idx] = StartSec[last];
            EndSec[idx] = EndSec[last];
            DangerWeight[idx] = DangerWeight[last];
            OwnerEntityId[idx] = OwnerEntityId[last];
            PolyPoolIndex[idx] = PolyPoolIndex[last];
        }
        PolyPoolIndex[last] = NoAux;
        SlotToDense[slotIndex] = -1;
    }

    /// <summary>清空全表与旁路多边形池。</summary>
    public void Clear()
    {
        for (var i = 0; i < _count; i++)
            SlotToDense[DenseToSlot[i]] = -1;
        Array.Fill(PolyPoolIndex, NoAux, 0, _count);
        Array.Clear(PolyVertexCounts, 0, _polyPoolTop);
        _count = 0;
        _polyPoolTop = 0;
    }
}

/// <summary>
/// 紧凑平面 SOA 场地修改器表：完整 500B <see cref="ArenaBoundsSpec"/> 存旁路池，消除内联膨胀。
/// </summary>
public sealed class ArenaModifierSoaTable
{
    /// <summary>无边界池索引哨兵。</summary>
    public const byte NoBoundsPool = byte.MaxValue;

    /// <summary>稠密到槽位映射。</summary>
    public readonly ushort[] DenseToSlot;
    /// <summary>槽位到稠密映射。</summary>
    public readonly int[] SlotToDense;
    /// <summary>幂等覆盖键。</summary>
    public readonly ushort[] ModifierId;
    /// <summary>折叠优先级（越大越优先）。</summary>
    public readonly short[] Priority;
    /// <summary>修改操作类型。</summary>
    public readonly ArenaModifierOp[] Op;
    /// <summary>旁路边界池下标。</summary>
    public readonly byte[] BoundsPoolIndex;
    /// <summary>内联挖空洞几何（24B）。</summary>
    public readonly ArenaCutout[] Cutout;
    /// <summary>降级 Voidzone 时保留的诊断 ActionId。</summary>
    public readonly uint[] FallbackActionId;
    /// <summary>高度门控阈值（NaN 表示无高度限制）。</summary>
    public readonly float[] RequiredPlayerYBelow;
    /// <summary>旁路完整场地边界池（16 槽 × ~500B = 8 KB）。</summary>
    public readonly ArenaBoundsSpec[] BoundsPool;

    private int _count;
    private int _boundsPoolCount;

    /// <summary>构造场地修改器表。</summary>
    public ArenaModifierSoaTable(int maxEntities, int capacity, int boundsPoolCapacity = 16)
    {
        DenseToSlot = new ushort[capacity];
        SlotToDense = new int[maxEntities];
        Array.Fill(SlotToDense, -1);
        ModifierId = new ushort[capacity];
        Priority = new short[capacity];
        Op = new ArenaModifierOp[capacity];
        BoundsPoolIndex = new byte[capacity];
        Array.Fill(BoundsPoolIndex, NoBoundsPool);
        Cutout = new ArenaCutout[capacity];
        FallbackActionId = new uint[capacity];
        RequiredPlayerYBelow = new float[capacity];
        BoundsPool = new ArenaBoundsSpec[boundsPoolCapacity];
    }

    /// <summary>容量上限。</summary>
    public int Capacity => DenseToSlot.Length;
    /// <summary>当前修改器数。</summary>
    public int Count => _count;

    /// <summary>向旁路池存放或复用相同索引的完整场地边界。</summary>
    public byte StoreBounds(in ArenaBoundsSpec bounds, byte existingIdx, MechWorld world)
    {
        if (existingIdx < _boundsPoolCount)
        {
            BoundsPool[existingIdx] = bounds;
            return existingIdx;
        }
        if (_boundsPoolCount >= BoundsPool.Length)
        {
            world.RecordOverflow(MechStoreKind.ArenaBoundsPool);
            return NoBoundsPool;
        }
        var idx = _boundsPoolCount++;
        BoundsPool[idx] = bounds;
        return (byte)idx;
    }

    /// <summary>按 ModifierId 查找已有实体槽位下标。</summary>
    public int FindByModifierId(ushort modifierId)
    {
        for (var i = 0; i < _count; i++)
        {
            if (ModifierId[i] == modifierId)
                return i;
        }
        return -1;
    }

    /// <summary>添加或获取槽位稠密下标。</summary>
    public int TryAddOrGet(ushort slotIndex, MechWorld world)
    {
        var idx = SlotToDense[slotIndex];
        if (idx >= 0)
            return idx;
        if (_count >= Capacity)
        {
            world.RecordOverflow(MechStoreKind.ArenaModifier);
            return -1;
        }
        idx = _count++;
        DenseToSlot[idx] = slotIndex;
        SlotToDense[slotIndex] = idx;
        BoundsPoolIndex[idx] = NoBoundsPool;
        RequiredPlayerYBelow[idx] = float.NaN;
        return idx;
    }

    /// <summary>交换删除指定实体槽位。</summary>
    public void Remove(ushort slotIndex)
    {
        var idx = SlotToDense[slotIndex];
        if (idx < 0)
            return;
        var last = --_count;
        if (idx != last)
        {
            var moved = DenseToSlot[last];
            DenseToSlot[idx] = moved;
            SlotToDense[moved] = idx;
            ModifierId[idx] = ModifierId[last];
            Priority[idx] = Priority[last];
            Op[idx] = Op[last];
            BoundsPoolIndex[idx] = BoundsPoolIndex[last];
            Cutout[idx] = Cutout[last];
            FallbackActionId[idx] = FallbackActionId[last];
            RequiredPlayerYBelow[idx] = RequiredPlayerYBelow[last];
        }
        BoundsPoolIndex[last] = NoBoundsPool;
        SlotToDense[slotIndex] = -1;
    }

    /// <summary>清空全表。</summary>
    public void Clear()
    {
        for (var i = 0; i < _count; i++)
            SlotToDense[DenseToSlot[i]] = -1;
        Array.Fill(BoundsPoolIndex, NoBoundsPool, 0, _count);
        _count = 0;
        _boundsPoolCount = 0;
    }
}

/// <summary>平面 SOA 跨阶段预兆记忆令牌表（满池拒新保旧）。</summary>
public sealed class TellTokenSoaTable
{
    /// <summary>稠密到槽位。</summary>
    public readonly ushort[] DenseToSlot;
    /// <summary>槽位到稠密。</summary>
    public readonly int[] SlotToDense;
    /// <summary>语义标签 ID。</summary>
    public readonly ushort[] TagId;
    /// <summary>小队槽位（0..7 或 255 全局）。</summary>
    public readonly byte[] PartySlot;
    /// <summary>顺序/极性字节。</summary>
    public readonly byte[] ValueByte;
    /// <summary>整型计数或偏移。</summary>
    public readonly int[] ValueInt;
    /// <summary>关联实体 ID。</summary>
    public readonly ulong[] RefEntityId;
    /// <summary>记录坐标 XZ。</summary>
    public readonly Vector2[] PosXZ;
    /// <summary>记录朝向弧度。</summary>
    public readonly float[] FacingRad;
    /// <summary>记录时刻。</summary>
    public readonly float[] RecordedAtSec;

    private int _count;

    /// <summary>构造记忆令牌表。</summary>
    public TellTokenSoaTable(int maxEntities, int capacity)
    {
        DenseToSlot = new ushort[capacity];
        SlotToDense = new int[maxEntities];
        Array.Fill(SlotToDense, -1);
        TagId = new ushort[capacity];
        PartySlot = new byte[capacity];
        ValueByte = new byte[capacity];
        ValueInt = new int[capacity];
        RefEntityId = new ulong[capacity];
        PosXZ = new Vector2[capacity];
        FacingRad = new float[capacity];
        RecordedAtSec = new float[capacity];
    }

    /// <summary>当前令牌数。</summary>
    public int Count => _count;

    /// <summary>尝试添加或获取槽位（满池拒绝新写，保护既有跨阶段记忆）。</summary>
    public int TryAddOrGet(ushort slotIndex, MechWorld world)
    {
        var idx = SlotToDense[slotIndex];
        if (idx >= 0)
            return idx;
        if (_count >= DenseToSlot.Length)
        {
            world.RecordOverflow(MechStoreKind.TellToken);
            return -1;
        }
        idx = _count++;
        DenseToSlot[idx] = slotIndex;
        SlotToDense[slotIndex] = idx;
        return idx;
    }

    /// <summary>按语义标签与小队槽位查找令牌下标。</summary>
    public int Find(ushort tagId, byte partySlot = 255)
    {
        for (var i = 0; i < _count; i++)
        {
            if (TagId[i] == tagId && PartySlot[i] == partySlot)
                return i;
        }
        return -1;
    }

    /// <summary>交换删除。</summary>
    public void Remove(ushort slotIndex)
    {
        var idx = SlotToDense[slotIndex];
        if (idx < 0)
            return;
        var last = --_count;
        if (idx != last)
        {
            var moved = DenseToSlot[last];
            DenseToSlot[idx] = moved;
            SlotToDense[moved] = idx;
            TagId[idx] = TagId[last];
            PartySlot[idx] = PartySlot[last];
            ValueByte[idx] = ValueByte[last];
            ValueInt[idx] = ValueInt[last];
            RefEntityId[idx] = RefEntityId[last];
            PosXZ[idx] = PosXZ[last];
            FacingRad[idx] = FacingRad[last];
            RecordedAtSec[idx] = RecordedAtSec[last];
        }
        SlotToDense[slotIndex] = -1;
    }

    /// <summary>清空全表。</summary>
    public void Clear()
    {
        for (var i = 0; i < _count; i++)
            SlotToDense[DenseToSlot[i]] = -1;
        _count = 0;
    }
}

/// <summary>平面 SOA 选敌指令表（满池确定性淘汰最低优先级）。</summary>
public sealed class TargetDirectiveSoaTable
{
    /// <summary>稠密到槽位。</summary>
    public readonly ushort[] DenseToSlot;
    /// <summary>槽位到稠密。</summary>
    public readonly int[] SlotToDense;
    /// <summary>指令类别。</summary>
    public readonly TargetDirectiveKind[] Kind;
    /// <summary>附加标志。</summary>
    public readonly TargetDirectiveFlags[] Flags;
    /// <summary>目标实体 ID。</summary>
    public readonly ulong[] EntityId;
    /// <summary>目标 DataId。</summary>
    public readonly uint[] DataId;
    /// <summary>优先级（越大越优先）。</summary>
    public readonly short[] Priority;
    /// <summary>语义原因标签。</summary>
    public readonly ushort[] ReasonTagId;

    private int _count;

    /// <summary>构造选敌指令表。</summary>
    public TargetDirectiveSoaTable(int maxEntities, int capacity)
    {
        DenseToSlot = new ushort[capacity];
        SlotToDense = new int[maxEntities];
        Array.Fill(SlotToDense, -1);
        Kind = new TargetDirectiveKind[capacity];
        Flags = new TargetDirectiveFlags[capacity];
        EntityId = new ulong[capacity];
        DataId = new uint[capacity];
        Priority = new short[capacity];
        ReasonTagId = new ushort[capacity];
    }

    /// <summary>当前指令数。</summary>
    public int Count => _count;

    /// <summary>添加或淘汰最低优先级后写入。</summary>
    public int TryAddOrReplace(ushort slotIndex, short candidatePriority, MechWorld world, out ushort evictedSlot)
    {
        evictedSlot = ushort.MaxValue;
        var idx = SlotToDense[slotIndex];
        if (idx >= 0)
            return idx;
        if (_count < DenseToSlot.Length)
        {
            idx = _count++;
            DenseToSlot[idx] = slotIndex;
            SlotToDense[slotIndex] = idx;
            return idx;
        }

        world.RecordOverflow(MechStoreKind.TargetDirective);
        var minIdx = 0;
        var minPri = Priority[0];
        for (var i = 1; i < _count; i++)
        {
            if (Priority[i] < minPri)
            {
                minPri = Priority[i];
                minIdx = i;
            }
        }
        if (candidatePriority <= minPri)
            return -1;

        evictedSlot = DenseToSlot[minIdx];
        SlotToDense[evictedSlot] = -1;
        DenseToSlot[minIdx] = slotIndex;
        SlotToDense[slotIndex] = minIdx;
        return minIdx;
    }

    /// <summary>交换删除。</summary>
    public void Remove(ushort slotIndex)
    {
        var idx = SlotToDense[slotIndex];
        if (idx < 0)
            return;
        var last = --_count;
        if (idx != last)
        {
            var moved = DenseToSlot[last];
            DenseToSlot[idx] = moved;
            SlotToDense[moved] = idx;
            Kind[idx] = Kind[last];
            Flags[idx] = Flags[last];
            EntityId[idx] = EntityId[last];
            DataId[idx] = DataId[last];
            Priority[idx] = Priority[last];
            ReasonTagId[idx] = ReasonTagId[last];
        }
        SlotToDense[slotIndex] = -1;
    }

    /// <summary>清空全表。</summary>
    public void Clear()
    {
        for (var i = 0; i < _count; i++)
            SlotToDense[DenseToSlot[i]] = -1;
        _count = 0;
    }
}

/// <summary>平面 SOA 契约表（分摊/分散/踩塔/连线）。</summary>
public sealed class ContractSoaTable
{
    /// <summary>稠密到槽位。</summary>
    public readonly ushort[] DenseToSlot;
    /// <summary>槽位到稠密。</summary>
    public readonly int[] SlotToDense;
    /// <summary>契约类型。</summary>
    public readonly ContractKind[] Kind;
    /// <summary>来源实体 ID。</summary>
    public readonly ulong[] SourceEntityId;
    /// <summary>中心 XZ。</summary>
    public readonly Vector2[] PosXZ;
    /// <summary>半径。</summary>
    public readonly float[] RadiusYalms;
    /// <summary>最小人数。</summary>
    public readonly byte[] MinSoakers;
    /// <summary>最大人数。</summary>
    public readonly byte[] MaxSoakers;
    /// <summary>结算时刻。</summary>
    public readonly float[] ResolveAtSec;
    /// <summary>目标/禁止小队掩码。</summary>
    public readonly PartyBitMask[] TargetMask;

    private int _count;

    /// <summary>构造契约表。</summary>
    public ContractSoaTable(int maxEntities, int capacity)
    {
        DenseToSlot = new ushort[capacity];
        SlotToDense = new int[maxEntities];
        Array.Fill(SlotToDense, -1);
        Kind = new ContractKind[capacity];
        SourceEntityId = new ulong[capacity];
        PosXZ = new Vector2[capacity];
        RadiusYalms = new float[capacity];
        MinSoakers = new byte[capacity];
        MaxSoakers = new byte[capacity];
        ResolveAtSec = new float[capacity];
        TargetMask = new PartyBitMask[capacity];
    }

    /// <summary>当前契约数。</summary>
    public int Count => _count;

    /// <summary>尝试添加或获取。</summary>
    public int TryAddOrGet(ushort slotIndex, MechWorld world)
    {
        var idx = SlotToDense[slotIndex];
        if (idx >= 0)
            return idx;
        if (_count >= DenseToSlot.Length)
        {
            world.RecordOverflow(MechStoreKind.Contract);
            return -1;
        }
        idx = _count++;
        DenseToSlot[idx] = slotIndex;
        SlotToDense[slotIndex] = idx;
        return idx;
    }

    /// <summary>交换删除。</summary>
    public void Remove(ushort slotIndex)
    {
        var idx = SlotToDense[slotIndex];
        if (idx < 0)
            return;
        var last = --_count;
        if (idx != last)
        {
            var moved = DenseToSlot[last];
            DenseToSlot[idx] = moved;
            SlotToDense[moved] = idx;
            Kind[idx] = Kind[last];
            SourceEntityId[idx] = SourceEntityId[last];
            PosXZ[idx] = PosXZ[last];
            RadiusYalms[idx] = RadiusYalms[last];
            MinSoakers[idx] = MinSoakers[last];
            MaxSoakers[idx] = MaxSoakers[last];
            ResolveAtSec[idx] = ResolveAtSec[last];
            TargetMask[idx] = TargetMask[last];
        }
        SlotToDense[slotIndex] = -1;
    }

    /// <summary>清空全表。</summary>
    public void Clear()
    {
        for (var i = 0; i < _count; i++)
            SlotToDense[DenseToSlot[i]] = -1;
        _count = 0;
    }
}

/// <summary>平面 SOA 运动学与控场表（击退/凝视/强移/热病/冻结）。</summary>
public sealed class KinematicsSoaTable
{
    /// <summary>稠密到槽位。</summary>
    public readonly ushort[] DenseToSlot;
    /// <summary>槽位到稠密。</summary>
    public readonly int[] SlotToDense;
    /// <summary>运动学类型。</summary>
    public readonly KinematicsKind[] Kind;
    /// <summary>标志位（bit0=径向, bit1=可免疫, bit2=左右分裂）。</summary>
    public readonly byte[] Flags;
    /// <summary>原点 XZ。</summary>
    public readonly Vector2[] OriginXZ;
    /// <summary>方向弧度。</summary>
    public readonly float[] DirectionRad;
    /// <summary>距离（负值吸引）。</summary>
    public readonly float[] DistanceYalms;
    /// <summary>起始时刻。</summary>
    public readonly float[] StartSec;
    /// <summary>结束时刻。</summary>
    public readonly float[] EndSec;
    /// <summary>目标掩码。</summary>
    public readonly PartyBitMask[] TargetMask;

    private int _count;

    /// <summary>构造运动学表。</summary>
    public KinematicsSoaTable(int maxEntities, int capacity)
    {
        DenseToSlot = new ushort[capacity];
        SlotToDense = new int[maxEntities];
        Array.Fill(SlotToDense, -1);
        Kind = new KinematicsKind[capacity];
        Flags = new byte[capacity];
        OriginXZ = new Vector2[capacity];
        DirectionRad = new float[capacity];
        DistanceYalms = new float[capacity];
        StartSec = new float[capacity];
        EndSec = new float[capacity];
        TargetMask = new PartyBitMask[capacity];
    }

    /// <summary>当前条目数。</summary>
    public int Count => _count;

    /// <summary>尝试添加或获取。</summary>
    public int TryAddOrGet(ushort slotIndex, MechWorld world)
    {
        var idx = SlotToDense[slotIndex];
        if (idx >= 0)
            return idx;
        if (_count >= DenseToSlot.Length)
        {
            world.RecordOverflow(MechStoreKind.Kinematics);
            return -1;
        }
        idx = _count++;
        DenseToSlot[idx] = slotIndex;
        SlotToDense[slotIndex] = idx;
        return idx;
    }

    /// <summary>交换删除。</summary>
    public void Remove(ushort slotIndex)
    {
        var idx = SlotToDense[slotIndex];
        if (idx < 0)
            return;
        var last = --_count;
        if (idx != last)
        {
            var moved = DenseToSlot[last];
            DenseToSlot[idx] = moved;
            SlotToDense[moved] = idx;
            Kind[idx] = Kind[last];
            Flags[idx] = Flags[last];
            OriginXZ[idx] = OriginXZ[last];
            DirectionRad[idx] = DirectionRad[last];
            DistanceYalms[idx] = DistanceYalms[last];
            StartSec[idx] = StartSec[last];
            EndSec[idx] = EndSec[last];
            TargetMask[idx] = TargetMask[last];
        }
        SlotToDense[slotIndex] = -1;
    }

    /// <summary>清空全表。</summary>
    public void Clear()
    {
        for (var i = 0; i < _count; i++)
            SlotToDense[DenseToSlot[i]] = -1;
        _count = 0;
    }
}

/// <summary>平面 SOA 延迟生成与分身多波投影表。</summary>
public sealed class DelayedSpawnSoaTable
{
    /// <summary>稠密到槽位。</summary>
    public readonly ushort[] DenseToSlot;
    /// <summary>槽位到稠密。</summary>
    public readonly int[] SlotToDense;
    /// <summary>采样模式。</summary>
    public readonly MechSnapshotMode[] SnapshotMode;
    /// <summary>生成危险形状。</summary>
    public readonly HazardShape[] Shape;
    /// <summary>来源 ActionId。</summary>
    public readonly uint[] ActionId;
    /// <summary>序列 ID（防同帧重入）。</summary>
    public readonly uint[] WaveSequenceId;
    /// <summary>引用实体 ID。</summary>
    public readonly ulong[] RefEntityId;
    /// <summary>快照坐标 XZ。</summary>
    public readonly Vector2[] SnapshotOriginXZ;
    /// <summary>快照步进方向。</summary>
    public readonly Vector2[] StepDeltaXZ;
    /// <summary>快照朝向弧度。</summary>
    public readonly float[] SnapshotFacingRad;
    /// <summary>尺寸 1/2/3。</summary>
    public readonly float[] Param1;
    /// <summary>尺寸 2。</summary>
    public readonly float[] Param2;
    /// <summary>尺寸 3。</summary>
    public readonly float[] Param3;
    /// <summary>下一次触发秒数。</summary>
    public readonly float[] NextFireSec;
    /// <summary>每波间隔秒数。</summary>
    public readonly float[] IntervalSec;
    /// <summary>单波停留秒数。</summary>
    public readonly float[] HazardDurationSec;
    /// <summary>危险权重。</summary>
    public readonly float[] DangerWeight;
    /// <summary>剩余波次。</summary>
    public readonly byte[] RemainingWaves;

    private int _count;

    /// <summary>构造延迟生成表。</summary>
    public DelayedSpawnSoaTable(int maxEntities, int capacity)
    {
        DenseToSlot = new ushort[capacity];
        SlotToDense = new int[maxEntities];
        Array.Fill(SlotToDense, -1);
        SnapshotMode = new MechSnapshotMode[capacity];
        Shape = new HazardShape[capacity];
        ActionId = new uint[capacity];
        WaveSequenceId = new uint[capacity];
        RefEntityId = new ulong[capacity];
        SnapshotOriginXZ = new Vector2[capacity];
        StepDeltaXZ = new Vector2[capacity];
        SnapshotFacingRad = new float[capacity];
        Param1 = new float[capacity];
        Param2 = new float[capacity];
        Param3 = new float[capacity];
        NextFireSec = new float[capacity];
        IntervalSec = new float[capacity];
        HazardDurationSec = new float[capacity];
        DangerWeight = new float[capacity];
        RemainingWaves = new byte[capacity];
    }

    /// <summary>当前条目数。</summary>
    public int Count => _count;

    /// <summary>尝试添加或获取。</summary>
    public int TryAddOrGet(ushort slotIndex, MechWorld world)
    {
        var idx = SlotToDense[slotIndex];
        if (idx >= 0)
            return idx;
        if (_count >= DenseToSlot.Length)
        {
            world.RecordOverflow(MechStoreKind.DelayedSpawn);
            return -1;
        }
        idx = _count++;
        DenseToSlot[idx] = slotIndex;
        SlotToDense[slotIndex] = idx;
        return idx;
    }

    /// <summary>交换删除。</summary>
    public void Remove(ushort slotIndex)
    {
        var idx = SlotToDense[slotIndex];
        if (idx < 0)
            return;
        var last = --_count;
        if (idx != last)
        {
            var moved = DenseToSlot[last];
            DenseToSlot[idx] = moved;
            SlotToDense[moved] = idx;
            SnapshotMode[idx] = SnapshotMode[last];
            Shape[idx] = Shape[last];
            ActionId[idx] = ActionId[last];
            WaveSequenceId[idx] = WaveSequenceId[last];
            RefEntityId[idx] = RefEntityId[last];
            SnapshotOriginXZ[idx] = SnapshotOriginXZ[last];
            StepDeltaXZ[idx] = StepDeltaXZ[last];
            SnapshotFacingRad[idx] = SnapshotFacingRad[last];
            Param1[idx] = Param1[last];
            Param2[idx] = Param2[last];
            Param3[idx] = Param3[last];
            NextFireSec[idx] = NextFireSec[last];
            IntervalSec[idx] = IntervalSec[last];
            HazardDurationSec[idx] = HazardDurationSec[last];
            DangerWeight[idx] = DangerWeight[last];
            RemainingWaves[idx] = RemainingWaves[last];
        }
        SlotToDense[slotIndex] = -1;
    }

    /// <summary>清空全表。</summary>
    public void Clear()
    {
        for (var i = 0; i < _count; i++)
            SlotToDense[DenseToSlot[i]] = -1;
        _count = 0;
    }
}

/// <summary>平面 SOA 运行时空间价值区表（与求解器 ValueZones 对齐）。</summary>
public sealed class ValueZoneSoaTable
{
    /// <summary>稠密到槽位。</summary>
    public readonly ushort[] DenseToSlot;
    /// <summary>槽位到稠密。</summary>
    public readonly int[] SlotToDense;
    /// <summary>区域语义标签 ID。</summary>
    public readonly uint[] TagId;
    /// <summary>中心 XZ。</summary>
    public readonly Vector2[] CenterXZ;
    /// <summary>半径。</summary>
    public readonly float[] RadiusYalms;
    /// <summary>权重。</summary>
    public readonly float[] Weight;
    /// <summary>失效时刻。</summary>
    public readonly float[] EndSec;
    /// <summary>目标掩码。</summary>
    public readonly PartyBitMask[] TargetMask;

    private int _count;

    /// <summary>构造价值区表。</summary>
    public ValueZoneSoaTable(int maxEntities, int capacity)
    {
        DenseToSlot = new ushort[capacity];
        SlotToDense = new int[maxEntities];
        Array.Fill(SlotToDense, -1);
        TagId = new uint[capacity];
        CenterXZ = new Vector2[capacity];
        RadiusYalms = new float[capacity];
        Weight = new float[capacity];
        EndSec = new float[capacity];
        TargetMask = new PartyBitMask[capacity];
    }

    /// <summary>当前活跃区数。</summary>
    public int Count => _count;

    /// <summary>添加或淘汰最早结束条目。</summary>
    public int TryAddOrReplace(ushort slotIndex, MechWorld world, out ushort evictedSlot)
    {
        evictedSlot = ushort.MaxValue;
        var idx = SlotToDense[slotIndex];
        if (idx >= 0)
            return idx;
        if (_count < DenseToSlot.Length)
        {
            idx = _count++;
            DenseToSlot[idx] = slotIndex;
            SlotToDense[slotIndex] = idx;
            return idx;
        }

        world.RecordOverflow(MechStoreKind.ValueZone);
        var victim = 0;
        var earliest = EndSec[0];
        for (var i = 1; i < _count; i++)
        {
            if (EndSec[i] < earliest)
            {
                earliest = EndSec[i];
                victim = i;
            }
        }
        evictedSlot = DenseToSlot[victim];
        SlotToDense[evictedSlot] = -1;
        DenseToSlot[victim] = slotIndex;
        SlotToDense[slotIndex] = victim;
        return victim;
    }

    /// <summary>交换删除。</summary>
    public void Remove(ushort slotIndex)
    {
        var idx = SlotToDense[slotIndex];
        if (idx < 0)
            return;
        var last = --_count;
        if (idx != last)
        {
            var moved = DenseToSlot[last];
            DenseToSlot[idx] = moved;
            SlotToDense[moved] = idx;
            TagId[idx] = TagId[last];
            CenterXZ[idx] = CenterXZ[last];
            RadiusYalms[idx] = RadiusYalms[last];
            Weight[idx] = Weight[last];
            EndSec[idx] = EndSec[last];
            TargetMask[idx] = TargetMask[last];
        }
        SlotToDense[slotIndex] = -1;
    }

    /// <summary>清空全表。</summary>
    public void Clear()
    {
        for (var i = 0; i < _count; i++)
            SlotToDense[DenseToSlot[i]] = -1;
        _count = 0;
    }
}

/// <summary>平面 SOA 运行时场内实体表（最多 256 个实时角色/机关）。</summary>
public sealed class ActorSoaTable
{
    /// <summary>实体 ObjectId。</summary>
    public readonly ulong[] EntityId;
    /// <summary>实体 DataId。</summary>
    public readonly uint[] DataId;
    /// <summary>世界 XZ 坐标。</summary>
    public readonly Vector2[] PosXZ;
    /// <summary>世界高度 Y。</summary>
    public readonly float[] PosY;
    /// <summary>朝向弧度。</summary>
    public readonly float[] FacingRad;
    /// <summary>当前生命值。</summary>
    public readonly uint[] CurrentHp;
    /// <summary>最大生命值。</summary>
    public readonly uint[] MaxHp;
    /// <summary>小队槽位（0..7；255 表示非队员）。</summary>
    public readonly byte[] PartySlot;
    /// <summary>标志位（bit0=死亡, bit1=敌对, bit2=可选中, bit3=咏唱中）。</summary>
    public readonly byte[] Flags;
    /// <summary>正在咏唱的技能 ID。</summary>
    public readonly uint[] CastActionId;
    /// <summary>咏唱剩余秒数。</summary>
    public readonly float[] CastRemainingSec;

    private int _count;

    /// <summary>构造场内实体表。</summary>
    public ActorSoaTable(int capacity)
    {
        EntityId = new ulong[capacity];
        DataId = new uint[capacity];
        PosXZ = new Vector2[capacity];
        PosY = new float[capacity];
        FacingRad = new float[capacity];
        CurrentHp = new uint[capacity];
        MaxHp = new uint[capacity];
        PartySlot = new byte[capacity];
        Flags = new byte[capacity];
        CastActionId = new uint[capacity];
        CastRemainingSec = new float[capacity];
    }

    /// <summary>当前实体数。</summary>
    public int Count => _count;

    /// <summary>清空。</summary>
    public void Clear() => _count = 0;

    /// <summary>写入或更新实体。</summary>
    public int Upsert(in ActorSeed seed, MechWorld world)
    {
        for (var i = 0; i < _count; i++)
        {
            if (EntityId[i] == seed.EntityId)
            {
                WriteAt(i, in seed);
                return i;
            }
        }
        if (_count >= EntityId.Length)
        {
            world.RecordOverflow(MechStoreKind.Actor);
            return -1;
        }
        var idx = _count++;
        WriteAt(idx, in seed);
        return idx;
    }

    /// <summary>按 ObjectId 查询下标。</summary>
    public int FindIndex(ulong entityId)
    {
        if (entityId == 0UL)
            return -1;
        for (var i = 0; i < _count; i++)
        {
            if (EntityId[i] == entityId)
                return i;
        }
        return -1;
    }

    /// <summary>移除指定 ObjectId 实体。</summary>
    public void Remove(ulong entityId)
    {
        var idx = FindIndex(entityId);
        if (idx < 0)
            return;
        var last = --_count;
        if (idx != last)
        {
            EntityId[idx] = EntityId[last];
            DataId[idx] = DataId[last];
            PosXZ[idx] = PosXZ[last];
            PosY[idx] = PosY[last];
            FacingRad[idx] = FacingRad[last];
            CurrentHp[idx] = CurrentHp[last];
            MaxHp[idx] = MaxHp[last];
            PartySlot[idx] = PartySlot[last];
            Flags[idx] = Flags[last];
            CastActionId[idx] = CastActionId[last];
            CastRemainingSec[idx] = CastRemainingSec[last];
        }
    }

    /// <summary>判定某下标实体是否存活且可被攻击。</summary>
    public bool IsAlive(int idx) => (Flags[idx] & 1) == 0 && CurrentHp[idx] > 0;

    /// <summary>判定某下标实体是否正在咏唱。</summary>
    public bool IsCasting(int idx) => (Flags[idx] & 8) != 0;

    private void WriteAt(int idx, in ActorSeed seed)
    {
        EntityId[idx] = seed.EntityId;
        DataId[idx] = seed.DataId;
        PosXZ[idx] = seed.PosXZ;
        PosY[idx] = seed.PosY;
        FacingRad[idx] = seed.FacingRad;
        CurrentHp[idx] = seed.CurrentHp;
        MaxHp[idx] = seed.MaxHp;
        PartySlot[idx] = seed.PartySlot;
        byte f = 0;
        if (seed.IsDead) f |= 1;
        if (seed.IsHostile) f |= 2;
        if (seed.IsTargetable) f |= 4;
        if (seed.IsCasting) f |= 8;
        Flags[idx] = f;
        CastActionId[idx] = seed.CastActionId;
        CastRemainingSec[idx] = seed.CastRemainingSec;
    }
}

/// <summary>
/// 预分配零 GC 机制世界容器（最大 512 逻辑实体，平面热字段 SOA，约 86 KB，常驻 L2 Cache）。
/// </summary>
public sealed class MechWorld
{
    /// <summary>最大并发逻辑实体数。</summary>
    public const int MaxEntities = 512;
    /// <summary>最大并发场内实体数。</summary>
    public const int MaxActors = 256;
    /// <summary>最大并发危险数。</summary>
    public const int MaxHazards = 128;
    /// <summary>最大并发场地修改器数。</summary>
    public const int MaxArenaModifiers = 48;
    /// <summary>最大旁路完整场地边界数。</summary>
    public const int MaxArenaBoundsPool = 16;
    /// <summary>最大并发记忆令牌数。</summary>
    public const int MaxTellTokens = 64;
    /// <summary>最大并发选敌指令数。</summary>
    public const int MaxTargetDirectives = 32;
    /// <summary>最大并发契约数。</summary>
    public const int MaxContracts = 32;
    /// <summary>最大并发运动学效果数。</summary>
    public const int MaxKinematics = 24;
    /// <summary>最大并发价值区数。</summary>
    public const int MaxValueZones = 32;
    /// <summary>最大并发延迟生成项数。</summary>
    public const int MaxDelayedSpawns = 32;
    /// <summary>最大并发 32 格地砖网格数。</summary>
    public const int MaxTileGrids = 4;
    /// <summary>最大去重认领 ID 表容量。</summary>
    public const int MaxOwnedIds = 256;
    /// <summary>活跃状态追踪定长容量。</summary>
    public const int MaxActiveStatuses = 256;

    // 代际 SlotMap
    private readonly ushort[] _slotGen = new ushort[MaxEntities];
    private readonly ulong[] _slotMasks = new ulong[MaxEntities];
    private readonly ushort[] _freeStack = new ushort[MaxEntities];
    private int _freeTop;
    private int _aliveCount;

    // 待销毁队列（避免遍历中修改稠密数组）
    private readonly EntityHandle[] _pendingDestroy = new EntityHandle[MaxEntities];
    private int _pendingDestroyCount;

    // 活跃状态追踪表（供 StatusPairTargetRule 与状态绑定回收使用）
    private readonly ulong[] _statusEntityId = new ulong[MaxActiveStatuses];
    private readonly uint[] _statusId = new uint[MaxActiveStatuses];
    private readonly float[] _statusStartSec = new float[MaxActiveStatuses];
    private readonly float[] _statusEndSec = new float[MaxActiveStatuses];
    private int _statusCount;

    // 咏唱实例序号环形追踪（防同 ActionId 连续两段读条互相误清）
    private readonly ulong[] _castSeqEntity = new ulong[64];
    private readonly uint[] _castSeqAction = new uint[64];
    private readonly uint[] _castSeqValue = new uint[64];
    private int _castSeqCursor;
    private uint _nextCastSeq = 1u;

    // 认领 ID 并集表（Legacy ∪ FactTable，防自动感知双发）
    private readonly uint[] _ownedActionIds = new uint[MaxOwnedIds];
    private int _ownedActionIdCount;
    private readonly uint[] _ownedIconIds = new uint[MaxOwnedIds];
    private int _ownedIconIdCount;

    /// <summary>生命周期 SOA 表。</summary>
    public readonly LifetimeTable Lifetimes = new(MaxEntities);
    /// <summary>危险实例 SOA 表。</summary>
    public readonly HazardSoaTable Hazards = new(MaxEntities, MaxHazards);
    /// <summary>场地修改器 SOA 表。</summary>
    public readonly ArenaModifierSoaTable ArenaModifiers = new(MaxEntities, MaxArenaModifiers, MaxArenaBoundsPool);
    /// <summary>预兆记忆令牌 SOA 表。</summary>
    public readonly TellTokenSoaTable TellTokens = new(MaxEntities, MaxTellTokens);
    /// <summary>选敌指令 SOA 表。</summary>
    public readonly TargetDirectiveSoaTable TargetDirectives = new(MaxEntities, MaxTargetDirectives);
    /// <summary>契约 SOA 表。</summary>
    public readonly ContractSoaTable Contracts = new(MaxEntities, MaxContracts);
    /// <summary>运动学控场 SOA 表。</summary>
    public readonly KinematicsSoaTable Kinematics = new(MaxEntities, MaxKinematics);
    /// <summary>空间价值区 SOA 表。</summary>
    public readonly ValueZoneSoaTable ValueZones = new(MaxEntities, MaxValueZones);
    /// <summary>延迟生成/分身投影 SOA 表。</summary>
    public readonly DelayedSpawnSoaTable DelayedSpawns = new(MaxEntities, MaxDelayedSpawns);
    /// <summary>场内实时实体 SOA 表。</summary>
    public readonly ActorSoaTable Actors = new(MaxActors);
    /// <summary>32 格地砖三态运行时槽位。</summary>
    public readonly TileGridRuntimeComp[] TileGrids = new TileGridRuntimeComp[MaxTileGrids];
    /// <summary>各表确定性溢出计数。</summary>
    public readonly int[] OverflowCounts = new int[(int)MechStoreKind.Count];

    /// <summary>当前相对战斗秒数。</summary>
    public float NowSec { get; set; }
    /// <summary>当前阶段代次。</summary>
    public ushort PhaseGeneration { get; private set; } = 1;
    /// <summary>本地玩家位置。</summary>
    public Vector3 PlayerPos { get; set; }
    /// <summary>本地玩家 ObjectId。</summary>
    public ulong PlayerEntityId { get; set; }
    /// <summary>本地玩家小队槽位（0..7；255 未知）。</summary>
    public byte PlayerSlot { get; set; } = 255;
    /// <summary>当前活跃地砖网格数量。</summary>
    public int TileGridCount { get; set; }
    /// <summary>当前帧经 S7 折叠后的唯一权威场地边界。</summary>
    public ArenaBoundsSpec EffectiveArenaBounds { get; internal set; } = ArenaBoundsSpec.Unbounded();
    /// <summary>超 16 洞降级为 Voidzone 的地砖位掩码（供 ArenaPhysicsValidator 豁免误报）。</summary>
    public uint DegradedVoidzoneMask { get; internal set; }
    /// <summary>当前帧经 S8 折叠后的选敌指令快照。</summary>
    public TargetDirectiveSnapshot EffectiveTargets;
    /// <summary>当前玩家活跃的停手/静止/冻结控场窗。</summary>
    public StillnessWindowSpec ActiveStillnessWindow { get; internal set; }
    /// <summary>当前玩家活跃的特殊控场模式。</summary>
    public WorldSpecialMode ActiveSpecialMode { get; internal set; }
    /// <summary>当前玩家活跃特殊控场模式的起始时刻（相对秒）。</summary>
    public float ActiveSpecialStartSec { get; internal set; }
    /// <summary>当前玩家活跃特殊控场模式的结束时刻（相对秒，正无穷表示常驻）。</summary>
    public float ActiveSpecialEndSec { get; internal set; }

    /// <summary>上次独占目标实体 ID（防抖用）。</summary>
    public ulong LastExclusiveTargetId { get; internal set; }
    /// <summary>上次独占目标切换时刻（秒）。</summary>
    public float LastExclusiveSwitchSec { get; internal set; } = -100f;

    /// <summary>当前存活逻辑实体数。</summary>
    public int AliveEntityCount => _aliveCount;
    /// <summary>当前追踪的活跃状态条目数。</summary>
    public int ActiveStatusCount => _statusCount;
    /// <summary>已认领的 ActionId 只读切片。</summary>
    public ReadOnlySpan<uint> OwnedActionIds => _ownedActionIds.AsSpan(0, _ownedActionIdCount);
    /// <summary>已认领的 IconId 只读切片。</summary>
    public ReadOnlySpan<uint> OwnedIconIds => _ownedIconIds.AsSpan(0, _ownedIconIdCount);

    /// <summary>构造预分配机制世界。</summary>
    public MechWorld()
    {
        for (var i = MaxEntities - 1; i >= 0; i--)
            _freeStack[_freeTop++] = (ushort)i;
    }

    /// <summary>记录一次指定表的确定性溢出。</summary>
    public void RecordOverflow(MechStoreKind kind)
    {
        var idx = (int)kind;
        if ((uint)idx < (uint)OverflowCounts.Length)
            OverflowCounts[idx]++;
    }

    /// <summary>检测句柄是否仍然存活。</summary>
    public bool IsAlive(EntityHandle handle) =>
        handle.Index < MaxEntities && handle.Generation != 0 && _slotGen[handle.Index] == handle.Generation;

    /// <summary>标记实体挂载了某组件位。</summary>
    public void SetMaskBit(ushort slotIndex, MechCompMask bit) => _slotMasks[slotIndex] |= (ulong)bit;

    /// <summary>分配一个新的逻辑实体并初始化生命周期表（满池返回 <see cref="EntityHandle.Null"/>，绝不抛异常）。</summary>
    public EntityHandle Spawn(
        LifecycleScope scope,
        float expireAtSec = float.PositiveInfinity,
        ulong boundEntityId = 0UL,
        uint boundActionId = 0u,
        uint boundStatusId = 0u,
        uint castInstanceSeq = 0u,
        byte lifetimeFlags = 0)
    {
        if (_freeTop <= 0)
        {
            RecordOverflow(MechStoreKind.Entity);
            return EntityHandle.Null;
        }

        var slot = _freeStack[--_freeTop];
        var nextGen = (ushort)(_slotGen[slot] + 1);
        if (nextGen == 0)
            nextGen = 1;
        _slotGen[slot] = nextGen;
        _slotMasks[slot] = (ulong)MechCompMask.Lifetime;
        _aliveCount++;

        var lIdx = Lifetimes.AddOrGet(slot);
        Lifetimes.Scope[lIdx] = scope;
        Lifetimes.Flags[lIdx] = lifetimeFlags;
        Lifetimes.PhaseGen[lIdx] = PhaseGeneration;
        Lifetimes.ExpireAtSec[lIdx] = expireAtSec;
        Lifetimes.BoundEntityId[lIdx] = boundEntityId;
        Lifetimes.BoundActionId[lIdx] = boundActionId;
        Lifetimes.BoundStatusId[lIdx] = boundStatusId;
        Lifetimes.CastInstanceSeq[lIdx] = castInstanceSeq;

        return new EntityHandle(slot, nextGen);
    }

    /// <summary>将存活实体加入本轮销毁队列（延迟到统一 Flush 阶段释放）。</summary>
    public void MarkDestroy(EntityHandle handle)
    {
        if (!IsAlive(handle))
            return;
        var lIdx = Lifetimes.SlotToDense[handle.Index];
        if (lIdx >= 0)
        {
            if ((Lifetimes.Flags[lIdx] & 1) != 0)
                return;
            Lifetimes.Flags[lIdx] |= 1;
        }
        if (_pendingDestroyCount < _pendingDestroy.Length)
            _pendingDestroy[_pendingDestroyCount++] = handle;
    }

    /// <summary>按槽位索引标记销毁（供系统内部遍历调用）。</summary>
    public void MarkDestroyBySlot(ushort slotIndex)
    {
        if (slotIndex >= MaxEntities)
            return;
        var gen = _slotGen[slotIndex];
        if (gen == 0)
            return;
        MarkDestroy(new EntityHandle(slotIndex, gen));
    }

    /// <summary>统一释放所有待销毁实体及其全部组件槽位。</summary>
    public void FlushDestroyQueue()
    {
        for (var i = 0; i < _pendingDestroyCount; i++)
        {
            var handle = _pendingDestroy[i];
            if (!IsAlive(handle))
                continue;
            DestroyImmediate(handle.Index);
        }
        _pendingDestroyCount = 0;
    }

    /// <summary>切阶段：递增阶段代次（供 S2 自动回收 PhaseScoped 实体）。</summary>
    public void AdvancePhase()
    {
        PhaseGeneration++;
        if (PhaseGeneration == 0)
            PhaseGeneration = 1;
    }

    /// <summary>整场战斗重置：清空全部 SOA 表、状态追踪、认领表与溢出计数。</summary>
    public void ResetRun()
    {
        Lifetimes.Clear();
        Hazards.Clear();
        ArenaModifiers.Clear();
        TellTokens.Clear();
        TargetDirectives.Clear();
        Contracts.Clear();
        Kinematics.Clear();
        ValueZones.Clear();
        DelayedSpawns.Clear();
        Actors.Clear();
        Array.Clear(TileGrids, 0, TileGrids.Length);
        Array.Clear(OverflowCounts, 0, OverflowCounts.Length);
        Array.Clear(_slotMasks, 0, _slotMasks.Length);
        Array.Clear(_slotGen, 0, _slotGen.Length);
        _freeTop = 0;
        for (var i = MaxEntities - 1; i >= 0; i--)
            _freeStack[_freeTop++] = (ushort)i;
        _aliveCount = 0;
        _pendingDestroyCount = 0;
        _statusCount = 0;
        _castSeqCursor = 0;
        _nextCastSeq = 1u;
        _ownedActionIdCount = 0;
        _ownedIconIdCount = 0;
        TileGridCount = 0;
        PhaseGeneration = 1;
        EffectiveArenaBounds = ArenaBoundsSpec.Unbounded();
        DegradedVoidzoneMask = 0u;
        EffectiveTargets = default;
        ActiveStillnessWindow = default;
        ActiveSpecialMode = WorldSpecialMode.None;
        ActiveSpecialStartSec = 0f;
        ActiveSpecialEndSec = 0f;
        LastExclusiveTargetId = 0UL;
        LastExclusiveSwitchSec = -100f;
    }

    /// <summary>清空并重新准备本帧认领 ID 并集。</summary>
    public void ClearOwnedIds()
    {
        _ownedActionIdCount = 0;
        _ownedIconIdCount = 0;
    }

    /// <summary>注册已认领 ActionId（去重）。</summary>
    public void RegisterOwnedActionId(uint actionId)
    {
        if (actionId == 0u)
            return;
        for (var i = 0; i < _ownedActionIdCount; i++)
        {
            if (_ownedActionIds[i] == actionId)
                return;
        }
        if (_ownedActionIdCount < _ownedActionIds.Length)
            _ownedActionIds[_ownedActionIdCount++] = actionId;
    }

    /// <summary>注册已认领 IconId（去重）。</summary>
    public void RegisterOwnedIconId(uint iconId)
    {
        if (iconId == 0u)
            return;
        for (var i = 0; i < _ownedIconIdCount; i++)
        {
            if (_ownedIconIds[i] == iconId)
                return;
        }
        if (_ownedIconIdCount < _ownedIconIds.Length)
            _ownedIconIds[_ownedIconIdCount++] = iconId;
    }

    /// <summary>查询某 ActionId 是否已被声明式或桥接层认领。</summary>
    public bool IsActionOwned(uint actionId)
    {
        if (actionId == 0u)
            return false;
        for (var i = 0; i < _ownedActionIdCount; i++)
        {
            if (_ownedActionIds[i] == actionId)
                return true;
        }
        return false;
    }

    /// <summary>为新开始咏唱分配单调递增实例序号。</summary>
    public uint AllocateCastSeq(ulong casterEntityId, uint actionId)
    {
        var seq = _nextCastSeq++;
        if (_nextCastSeq == 0u)
            _nextCastSeq = 1u;
        var idx = _castSeqCursor++ % _castSeqEntity.Length;
        _castSeqEntity[idx] = casterEntityId;
        _castSeqAction[idx] = actionId;
        _castSeqValue[idx] = seq;
        return seq;
    }

    /// <summary>查询某施法者与技能最近一次分配的咏唱实例序号。</summary>
    public uint GetLatestCastSeq(ulong casterEntityId, uint actionId)
    {
        for (var i = 0; i < _castSeqEntity.Length; i++)
        {
            var idx = (_castSeqCursor - 1 - i + _castSeqEntity.Length * 4) % _castSeqEntity.Length;
            if (_castSeqEntity[idx] == casterEntityId && _castSeqAction[idx] == actionId)
                return _castSeqValue[idx];
        }
        return 0u;
    }

    /// <summary>记录或刷新实体获得状态（默认常驻不过期）。</summary>
    public void AddActiveStatus(ulong entityId, uint statusId, float startSec = 0f, float endSec = float.PositiveInfinity)
    {
        if (entityId == 0UL || statusId == 0u)
            return;
        for (var i = 0; i < _statusCount; i++)
        {
            if (_statusEntityId[i] == entityId && _statusId[i] == statusId)
            {
                _statusStartSec[i] = startSec;
                _statusEndSec[i] = endSec;
                return;
            }
        }
        if (_statusCount < MaxActiveStatuses)
        {
            _statusEntityId[_statusCount] = entityId;
            _statusId[_statusCount] = statusId;
            _statusStartSec[_statusCount] = startSec;
            _statusEndSec[_statusCount] = endSec;
            _statusCount++;
        }
    }

    /// <summary>移除实体指定状态。</summary>
    public void RemoveActiveStatus(ulong entityId, uint statusId)
    {
        for (var i = _statusCount - 1; i >= 0; i--)
        {
            if (_statusEntityId[i] == entityId && _statusId[i] == statusId)
            {
                var last = --_statusCount;
                _statusEntityId[i] = _statusEntityId[last];
                _statusId[i] = _statusId[last];
                _statusStartSec[i] = _statusStartSec[last];
                _statusEndSec[i] = _statusEndSec[last];
                return;
            }
        }
    }

    /// <summary>移除某实体名下全部追踪状态（死亡/销毁时调用）。</summary>
    public void RemoveAllStatusesForEntity(ulong entityId)
    {
        for (var i = _statusCount - 1; i >= 0; i--)
        {
            if (_statusEntityId[i] != entityId)
                continue;
            var last = --_statusCount;
            _statusEntityId[i] = _statusEntityId[last];
            _statusId[i] = _statusId[last];
            _statusStartSec[i] = _statusStartSec[last];
            _statusEndSec[i] = _statusEndSec[last];
        }
    }

    /// <summary>按当前时间自动过期有限持续时间的状态（保留 0.1s 宽限窗，常驻状态正无穷不过期）。</summary>
    public void ExpireStatuses(float nowSec)
    {
        for (var i = _statusCount - 1; i >= 0; i--)
        {
            if (float.IsFinite(_statusEndSec[i]) && nowSec > _statusEndSec[i] + 0.1f)
            {
                var last = --_statusCount;
                _statusEntityId[i] = _statusEntityId[last];
                _statusId[i] = _statusId[last];
                _statusStartSec[i] = _statusStartSec[last];
                _statusEndSec[i] = _statusEndSec[last];
            }
        }
    }

    /// <summary>查询某实体是否持有指定状态。</summary>
    public bool HasStatus(ulong entityId, uint statusId)
    {
        if (entityId == 0UL || statusId == 0u)
            return false;
        for (var i = 0; i < _statusCount; i++)
        {
            if (_statusEntityId[i] == entityId && _statusId[i] == statusId)
                return true;
        }
        return false;
    }

    /// <summary>读取第 <paramref name="index"/> 条活跃状态记录。</summary>
    public void GetActiveStatusAt(int index, out ulong entityId, out uint statusId)
    {
        entityId = _statusEntityId[index];
        statusId = _statusId[index];
    }

    /// <summary>读取第 <paramref name="index"/> 条活跃状态记录（含起止时间戳）。</summary>
    public void GetActiveStatusAt(int index, out ulong entityId, out uint statusId, out float startSec, out float endSec)
    {
        entityId = _statusEntityId[index];
        statusId = _statusId[index];
        startSec = _statusStartSec[index];
        endSec = _statusEndSec[index];
    }

    /// <summary>根据 Hazard 表淘汰后的旧槽位同步销毁槽位元数据。</summary>
    public void EvictSlotMetadata(ushort evictedSlot)
    {
        if (evictedSlot == ushort.MaxValue || evictedSlot >= MaxEntities)
            return;
        DestroyImmediate(evictedSlot);
    }

    private void DestroyImmediate(ushort slot)
    {
        var mask = _slotMasks[slot];
        if ((mask & (ulong)MechCompMask.Lifetime) != 0) Lifetimes.Remove(slot);
        if ((mask & (ulong)MechCompMask.Hazard) != 0) Hazards.Remove(slot);
        if ((mask & (ulong)MechCompMask.ArenaModifier) != 0) ArenaModifiers.Remove(slot);
        if ((mask & (ulong)MechCompMask.TellToken) != 0) TellTokens.Remove(slot);
        if ((mask & (ulong)MechCompMask.TargetDirective) != 0) TargetDirectives.Remove(slot);
        if ((mask & (ulong)MechCompMask.Contract) != 0) Contracts.Remove(slot);
        if ((mask & (ulong)MechCompMask.Kinematics) != 0) Kinematics.Remove(slot);
        if ((mask & (ulong)MechCompMask.ValueZone) != 0) ValueZones.Remove(slot);
        if ((mask & (ulong)MechCompMask.DelayedSpawn) != 0) DelayedSpawns.Remove(slot);

        _slotMasks[slot] = 0UL;
        _slotGen[slot]++;
        if (_slotGen[slot] == 0)
            _slotGen[slot] = 1;
        _freeStack[_freeTop++] = slot;
        if (_aliveCount > 0)
            _aliveCount--;
    }
}
