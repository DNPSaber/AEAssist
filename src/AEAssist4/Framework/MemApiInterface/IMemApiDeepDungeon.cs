namespace AEAssist4.Framework.MemApi;

/// <summary>深层迷宫魔土器/原初器槽位只读状态。</summary>
public readonly record struct DeepDungeonPomanderState(byte Count, byte Flags);

/// <summary>深层迷宫宝箱槽位只读状态。</summary>
public readonly record struct DeepDungeonChestState(byte ChestType, byte RoomIndex);

/// <summary>深层迷宫队员所在房间只读状态。</summary>
public readonly record struct DeepDungeonPartyRoomState(ulong EntityId, byte RoomIndex);

/// <summary>深层迷宫实时只读快照（定长数组视图，对齐 <c>InstanceContentDeepDungeon</c> 布局）。</summary>
public sealed class DeepDungeonSnapshot
{
    /// <summary>房间拓扑表长度（5x5）。</summary>
    public const int RoomCount = 25;
    /// <summary>队员槽位上限。</summary>
    public const int PartySlotCount = 4;
    /// <summary>魔土器/原初器槽位上限。</summary>
    public const int PomanderSlotCount = 16;
    /// <summary>宝箱槽位上限。</summary>
    public const int ChestSlotCount = 16;
    /// <summary>魔石/克隆体槽位上限。</summary>
    public const int MagiciteSlotCount = 3;

    /// <summary>深层迷宫类型 ID（0 表示不在深层迷宫内）。</summary>
    public byte DeepDungeonId { get; internal set; }
    /// <summary>当前楼层。</summary>
    public byte Floor { get; internal set; }
    /// <summary>地图瓦片集索引（0/1/2；未知为 0xFF）。</summary>
    public byte Tileset { get; internal set; } = 0xFF;
    /// <summary>武器强化等级。</summary>
    public byte WeaponLevel { get; internal set; }
    /// <summary>防具强化等级。</summary>
    public byte ArmorLevel { get; internal set; }
    /// <summary>同步装备等级。</summary>
    public byte SyncedGearLevel { get; internal set; }
    /// <summary>隐藏财宝累计数量。</summary>
    public byte HoardCount { get; internal set; }
    /// <summary>再生之石碑激活进度。</summary>
    public byte ReturnProgress { get; internal set; }
    /// <summary>转移之石碑激活进度。</summary>
    public byte PassageProgress { get; internal set; }
    /// <summary>当前楼层是否已完成推进条件。</summary>
    public bool PassageOpen { get; internal set; }

    /// <summary>25 格房间标记数组。</summary>
    public byte[] RoomFlags { get; } = new byte[RoomCount];
    /// <summary>4 名队员实体 ID 与房间索引。</summary>
    public DeepDungeonPartyRoomState[] PartyRooms { get; } = new DeepDungeonPartyRoomState[PartySlotCount];
    /// <summary>16 个魔土器/原初器槽位的数量与激活标志。</summary>
    public DeepDungeonPomanderState[] Pomanders { get; } = new DeepDungeonPomanderState[PomanderSlotCount];
    /// <summary>16 个宝箱槽位的类型与房间索引。</summary>
    public DeepDungeonChestState[] Chests { get; } = new DeepDungeonChestState[ChestSlotCount];
    /// <summary>3 个魔石/克隆体槽位数据。</summary>
    public byte[] Magicite { get; } = new byte[MagiciteSlotCount];
}

/// <summary>深层迷宫只读内存采集 MemApi 接口。</summary>
public interface IMemApiDeepDungeon
{
    /// <summary>尝试将当前 <c>InstanceContentDeepDungeon</c> 只读状态复制到 <paramref name="snapshot"/>；不在深层迷宫或原生结构不可读时返回 false。</summary>
    bool TryReadSnapshot(DeepDungeonSnapshot snapshot);
}
