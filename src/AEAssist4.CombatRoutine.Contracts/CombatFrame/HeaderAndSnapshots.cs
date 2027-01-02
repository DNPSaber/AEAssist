using System.Numerics;

namespace AEAssist4.CombatRoutine.Contracts;
/// <summary>帧头的稳定身份与采样信息。</summary>
public readonly record struct CombatFrameHeader(
    // 采样时刻（宿主单调时钟毫秒）。
    long SampledAtMs,
    // 当前区域 TerritoryId（uint，0 表示未知）。
    uint TerritoryId,
    // 运行时会话号；宿主重启/换号后变化，用于作废跨会话记忆。
    ulong RuntimeSessionId,
    // 动作采样配置 generation；配置变更后递增。
    long SamplerGeneration = 0);

// ─────────────────────────── 玩家与实体 ───────────────────────────

/// <summary>敌对目标分类。</summary>
public enum CombatEntityCategory : byte
{
    /// <summary>敌对单位。</summary>
    Hostile,
    /// <summary>小队成员。</summary>
    PartyMember,
    /// <summary>友好单位（非小队）。</summary>
    Friendly
}

/// <summary>实体对象类别（对应客户端原生对象种类）。</summary>
public enum EntityObjectKind : byte
{
    /// <summary>未知或未指定。</summary>
    Unknown = 0,
    /// <summary>玩家角色。</summary>
    Player = 1,
    /// <summary>战斗 NPC。</summary>
    BattleNpc = 2,
    /// <summary>事件 NPC。</summary>
    EventNpc = 3,
    /// <summary>宝箱。</summary>
    Treasure = 4,
    /// <summary>以太之光。</summary>
    Aetheryte = 5,
    /// <summary>采集点。</summary>
    GatheringPoint = 6,
    /// <summary>场内事件物体（如绝巴哈拘束器等）。</summary>
    EventObj = 7,
    /// <summary>坐骑。</summary>
    MountType = 8,
    /// <summary>宠物。</summary>
    Companion = 9,
    /// <summary>雇员。</summary>
    Retainer = 10,
    /// <summary>区域物体。</summary>
    Area = 11,
    /// <summary>房屋物体。</summary>
    Housing = 12,
    /// <summary>过场物体。</summary>
    Cutscene = 13,
    /// <summary>幻卡桌。</summary>
    CardStand = 14,
    /// <summary>时尚配饰。</summary>
    Ornament = 15
}

/// <summary>
/// 本地玩家采样快照（可空字段表示来源未提供）；新增字段使用具名 <c>init</c> 属性而不修改主构造签名。
/// </summary>
public readonly record struct PlayerSnapshot(
    // 玩家 ObjectId。
    ulong ObjectId,
    // 职业（ClassJob RowId，见 <see cref="JobId"/>）；null 表示未知。
    JobId? JobId,
    // 等级。
    byte? Level,
    // 位置（yalms）。
    Vector3? PositionYalms,
    // 面向弧度（游戏约定：朝向 f 对应方向 (sin f, cos f)，可直接喂给 Geometry 的各形状判定）。
    float? FacingRadians,
    // 当前 HP。
    uint? CurrentHp,
    // 最大 HP。
    uint? MaxHp,
    // 当前 MP。
    uint? CurrentMp,
    // 最大 MP。
    uint? MaxMp,
    // 是否移动中（来源：AgentMap 的玩家移动标志）；读不到报 null。
    bool? IsMoving = null,
    // 是否在读条。
    bool? IsCasting = null,
    // 正在咏唱的动作 id。
    uint? CastActionId = null,
    // 读条剩余毫秒。
    long? CastRemainingMs = null,
    // 是否死亡。
    bool? IsDead = null,
    // 是否进入战斗状态。
    bool? InCombat = null,
    // 当前选中目标的 ObjectId。
    ulong? CurrentTargetObjectId = null)
{
    /// <summary>职业职能（按职业消歧后的 1 坦克 / 2 近战 / 3 远程物理 / 4 治疗 / 5 法系）；null 表示未知。</summary>
    public JobRole? Role { get; init; }
    /// <summary>碰撞箱半径（yalms）。</summary>
    public float? HitboxRadiusYalms { get; init; }
    /// <summary>玩家实时位移速度向量（yalms/s，由相邻帧坐标差计算）；null 表示来源未提供或本帧无法可靠估计。</summary>
    public Vector3? VelocityYalmsPerSecond { get; init; }
    /// <summary>当前连击状态；null 表示不可读，空快照表示无连击。</summary>
    public ComboSnapshot? Combo { get; init; }
    /// <summary>宿主解析的本地玩家队内位置标记（MT/ST/H1/H2/D1/D2/D3/D4，未指定时为 <see cref="PartyPosition.None"/>）。</summary>
    public PartyPosition PartyPosition { get; init; }
    /// <summary>护盾百分比（0–100，0 表示无护盾）；来源未提供时为 null。</summary>
    public uint? ShieldPercent { get; init; }
}

/// <summary>当前有效连击的前一段动作 id 与剩余毫秒；没有连击时两个值均为 0。</summary>
public readonly record struct ComboSnapshot(uint LastActionId, long RemainingMs);

/// <summary>当前目标（玩家的 Target）快照。</summary>
public readonly record struct CurrentTargetSnapshot(
    // 目标 ObjectId；null 表示当前无目标或目标不可读。
    ulong? ObjectId);

/// <summary>
/// 小队成员快照（不含玩家自己）。新增事实加在下面的体属性里（具名 <c>init</c>），不要动主构造器。
/// </summary>
public readonly record struct PartyMemberSnapshot(
    // 小队槽位，**从 1 数起（1..8）**；单人时以玩家自身作为 1 号成员兜底。见 ActionTarget.ForPartySlot。
    byte Slot,
    // 成员 ObjectId。
    ulong ObjectId,
    // 职业（ClassJob RowId，见 <see cref="JobId"/>）；null 表示未知。
    JobId? JobId,
    // 等级。
    byte? Level,
    // 当前 HP。
    uint? CurrentHp,
    // 最大 HP。
    uint? MaxHp,
    // 当前 MP。
    uint? CurrentMp,
    // 最大 MP。
    uint? MaxMp,
    // 是否死亡。
    bool? IsDead)
{
    /// <summary>职业职能（按职业消歧后的 1 坦克 / 2 近战 / 3 远程物理 / 4 治疗 / 5 法系）；null 表示未知。</summary>
    public JobRole? Role { get; init; }
    /// <summary>位置（yalms）。</summary>
    public Vector3? PositionYalms { get; init; }
    /// <summary>面向弧度（方向为 (sin f, 0, cos f)）。</summary>
    public float? FacingRadians { get; init; }
    /// <summary>碰撞箱半径（yalms）。</summary>
    public float? HitboxRadiusYalms { get; init; }
    /// <summary>是否在读条。</summary>
    public bool? IsCasting { get; init; }
    /// <summary>正在咏唱的动作 ID；未读条时为 null。</summary>
    public uint? CastActionId { get; init; }
    /// <summary>读条剩余毫秒；未读条时为 null。</summary>
    public long? CastRemainingMs { get; init; }
    /// <summary>是否可被选为目标。</summary>
    public bool? IsTargetable { get; init; }
    /// <summary>护盾百分比（0–100，0 表示无护盾）；来源未提供时为 null。</summary>
    public uint? ShieldPercent { get; init; }
    /// <summary>是否为经战斗伙伴栏（<c>IBuddyList</c>）融入小队的亲信战友/剧情辅助 NPC。</summary>
    public bool IsNpcBuddy { get; init; }
    /// <summary>宿主解析的该成员队内位置标记（MT/ST/H1/H2/D1/D2/D3/D4，未解析时为 <see cref="PartyPosition.None"/>）。</summary>
    public PartyPosition ResolvedPartyPosition { get; init; }
}

/// <summary>实体（敌对/友好/任意可交互单位）在采样时刻的快照。</summary>
public readonly record struct EntitySnapshot(
    // 实体 ObjectId。
    ulong ObjectId,
    // 实体 DataId（敌人种类/家具种类等）。
    uint DataId,
    // 敌对分类。
    CombatEntityCategory Category,
    // 位置（yalms）。
    Vector3? PositionYalms,
    // 碰撞箱半径（yalms）。
    float? HitboxRadiusYalms,
    // 面向弧度（游戏约定：朝向 f 对应方向 (sin f, cos f)，可直接喂给 Geometry 的各形状判定）。
    float? FacingRadians,
    // 是否移动中（来源仅提供玩家移动标志，实体恒为 null）。
    bool? IsMoving,
    // 是否在读条。
    bool? IsCasting,
    // 正在咏唱的动作 id。
    uint? CastActionId,
    // 读条本体剩余毫秒（不含 NPC 判定尾延迟，等于 TotalCastTime - CurrentCastTime；有效判定剩余见 EffectiveResolveRemainingMs）。
    long? CastRemainingMs,
    // 是否可被选为目标。
    bool? IsTargetable,
    // 是否敌对。
    bool? IsHostile,
    // 是否死亡。
    bool? IsDead,
    // 是否进入战斗状态；角色读取游戏的 StatusFlags.InCombat，非角色或来源不提供时为 null。
    bool? InCombat,
    // 当前 HP。
    uint? CurrentHp,
    // 最大 HP。
    uint? MaxHp,
    // 当前 MP。
    uint? CurrentMp,
    // 最大 MP。
    uint? MaxMp,
    // 该实体当前选中的目标 ObjectId。
    ulong? CurrentTargetObjectId,
    // 是否是训练假人（NameId 541）；null 表示读不到。
    bool? IsDummy = null)
{
    /// <summary>是否按 Boss 处理（按 NameId / BNpcBase.Rank / 血量量级判定）；null 表示不可读。</summary>
    public bool? IsBoss { get; init; }
    /// <summary>护盾百分比（0–100，0 表示无护盾）；非角色对象为 null。</summary>
    public uint? ShieldPercent { get; init; }
    /// <summary>是否为玩家角色；来源未提供时为 null。</summary>
    public bool? IsPlayerCharacter { get; init; }
    /// <summary>战斗 NPC 的 BNpcName 行 ID；非战斗 NPC 或未采样时为 null。</summary>
    public uint? BattleNpcNameId { get; init; }
    /// <summary>客户端团队成员标志（小队身份以小队快照为准）。</summary>
    public bool IsAllianceMember { get; init; }
    /// <summary>玩家角色的职能（按职业消歧后的 1 坦克 / 2 近战 / 3 远程物理 / 4 治疗 / 5 法系）；非玩家或未知时为 null。</summary>
    public JobRole? Role { get; init; }
    /// <summary>当前读条能否被打断；未读条或未采样时为 null。</summary>
    public bool? IsCastInterruptible { get; init; }
    /// <summary>当前读条指向的实体 ObjectId；无目标或未知时为 null。</summary>
    public ulong? CastTargetObjectId { get; init; }
    /// <summary>所属 FATE ID（0 表示非 FATE 实体，null 表示未采样）。</summary>
    public ushort? FateId { get; init; }
    /// <summary>是否匹配精英狩猎表；未采样时为 null。</summary>
    public bool? IsHuntMark { get; init; }
    /// <summary>姓名板是否带挖宝头标；未采样时为 null。</summary>
    public bool? IsTreasureHuntEnemy { get; init; }
    /// <summary>目标持有的攻击标记编号（1–8）；无标记或未采样时为 null。</summary>
    public byte? AttackMarkerNumber { get; init; }
    /// <summary>目标是否持有禁止 1 或禁止 2 标记；未采样时为 false。</summary>
    public bool HasIgnoreMarker { get; init; }
    /// <summary>是否为无身位全向单位（BNpcBase.IsOmnidirectional）；非战斗 NPC 或未采样时为 null。</summary>
    public bool? IsOmnidirectional { get; init; }
    /// <summary>当前读条的目标地面坐标（yalms，源自原生 <c>CastInfo.TargetLocation</c>）；未读条或不可用时为 null。</summary>
    public Vector3? CastLocation { get; init; }
    /// <summary>当前读条锁定的面向弧度（源自原生 <c>CastInfo.Rotation</c>）；未读条或不可用时为 null。</summary>
    public float? CastRotation { get; init; }
    /// <summary>实体对象类别；未采样时为 null。</summary>
    public EntityObjectKind? ObjectKind { get; init; }
    /// <summary>归属者实体 ObjectId（如召唤物/场地附属物体的拥有者）；无拥有者或未采样时为 null。</summary>
    public ulong? OwnerObjectId { get; init; }
    /// <summary>原生事件物体状态字节（<c>GameObject.EventState</c>）；未采样或不可读时为 null。</summary>
    public byte? EventState { get; init; }
    /// <summary>原生角色模型姿态状态（<c>Character.Timeline.ModelState</c>）；非角色、未采样或不可读时为 null。</summary>
    public byte? ModelState { get; init; }
    /// <summary>原生角色动画状态 1（<c>Character.Timeline.AnimationState[0]</c>）；非角色、未采样或不可读时为 null。</summary>
    public byte? AnimState1 { get; init; }
    /// <summary>原生角色动画状态 2（<c>Character.Timeline.AnimationState[1]</c>）；非角色、未采样或不可读时为 null。</summary>
    public byte? AnimState2 { get; init; }
    /// <summary>原生渲染可见性标志位（<c>GameObject.RenderFlags</c>）；未采样或不可读时为 null。</summary>
    public int? RenderFlags { get; init; }
    /// <summary>当前读条总时长毫秒（源自原生 <c>CastInfo.TotalCastTime</c>）；未读条或不可用时为 null。</summary>
    public long? CastTotalMs { get; init; }
    /// <summary>有效判定剩余毫秒（非本地 NPC 在本体读条剩余上含 +300ms 服务端尾延迟；与本体一致或来源未提供时为 null）。</summary>
    public long? EffectiveResolveRemainingMs { get; init; }
    /// <summary>返回有效判定剩余毫秒；未显式提供时回退至 <see cref="CastRemainingMs"/>。</summary>
    public long? ResolveRemainingMsOrCast => EffectiveResolveRemainingMs ?? CastRemainingMs;
    /// <summary>True when a known damage immunity is active. Utility actions still use normal targetability.</summary>
    public bool IsInvincible { get; init; }
}

/// <summary>单个状态（Buff/Debuff）快照。</summary>
public readonly record struct StatusSnapshot(
    // 状态挂载者的 ObjectId。
    ulong TargetObjectId,
    // 状态 StatusId。
    uint StatusId,
    // 施放来源的 ObjectId；null 表示未知。
    ulong? SourceObjectId,
    // 剩余持续毫秒。
    long? RemainingMs,
    // 层数。
    byte? Stacks)
{
    /// <summary>是否可被驱散（游戏 Status 表的 CanDispel）；不可读时为 null。</summary>
    public bool? CanDispel { get; init; }
    /// <summary>原生 16 位状态附加参数（<c>Status.Param</c>，用于定向招架、强制移动方向、Debuff 变体等）；未提供时为 null。</summary>
    public ushort? ExtraParam { get; init; }
    /// <summary>是否为无倒计时/常驻状态（宿主从原生剩余时间判定；区分真实常驻与剩余 0ms 的临期/过期定时状态）。</summary>
    public bool IsPermanent { get; init; }
}
