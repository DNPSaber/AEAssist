using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>
/// 预分配零 GC 机制世界容器（最大 512 逻辑实体，平面热字段 SOA，约 86 KB，常驻 L2 Cache）。
/// </summary>
public sealed partial class MechWorld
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
