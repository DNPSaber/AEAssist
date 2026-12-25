using System.Numerics;
using System.Runtime.CompilerServices;

namespace AEAssist4.Mechanics;

/// <summary>延迟生成/分身投影的坐标采样模式。</summary>
public enum MechSnapshotMode : byte
{
    /// <summary>生成帧快照分身坐标与朝向（如绝伊甸镜像、绝欧米茄 P5 分身）。</summary>
    CaptureAtSpawn = 0,
    /// <summary>结算帧重读关联实体实时坐标与朝向（实体死亡/销毁则跳过）。</summary>
    TrackEntityAtResolve = 1
}

/// <summary>声明式场地修改操作类型。</summary>
public enum ArenaModifierOp : byte
{
    /// <summary>替换外轮廓边界（如矩形转圆形/中线分裂场地）。</summary>
    ReplaceOuter = 0,
    /// <summary>在当前场地外轮廓内追加一个挖空洞（超 16 洞自动降级为 Voidzone）。</summary>
    AddCutout = 1,
    /// <summary>按玩家高度阈值替换为岛屿边界（如极永暗监狱岛）。</summary>
    ReplaceWithIsland = 2
}

/// <summary>选敌指令类型。</summary>
public enum TargetDirectiveKind : byte
{
    /// <summary>优先转火目标。</summary>
    Focus = 0,
    /// <summary>独占锁定目标（高于常规与 Focus）。</summary>
    Exclusive = 1,
    /// <summary>禁止攻击目标。</summary>
    Forbidden = 2,
    /// <summary>禁止攻击全部敌对目标。</summary>
    ForbidAll = 3
}

/// <summary>选敌指令附加标志。</summary>
[Flags]
public enum TargetDirectiveFlags : byte
{
    /// <summary>无特殊标志。</summary>
    None = 0,
    /// <summary>逐实体放行通用 StatusDamageGate（替代整图禁用）。</summary>
    BypassStatusDamageGate = 1 << 0,
    /// <summary>允许将 1 HP 目标保留为有效锁定目标。</summary>
    AllowOneHpTarget = 1 << 1
}

/// <summary>状态事实语义极性（从根本上杜绝 BMR 转译器盲标热病）。</summary>
public enum StatusFactPolarity : byte
{
    /// <summary>无特殊控场极性。</summary>
    None = 0,
    /// <summary>热病（禁动且禁技能）。</summary>
    Pyretic = 1,
    /// <summary>加速度炸弹/禁动（判定时须静止）。</summary>
    NoMovement = 2,
    /// <summary>冻结/冰花（判定时须持续移动）。</summary>
    Freezing = 3,
    /// <summary>可驱散状态。</summary>
    Cleanse = 4,
    /// <summary>玩家配对选敌源状态（如极恩欧「强制死斗」）。</summary>
    DuelSource = 5,
    /// <summary>敌方配对选敌目标状态（如极恩欧「死斗」）。</summary>
    DuelTarget = 6
}

/// <summary>机制契约类别。</summary>
public enum ContractKind : byte
{
    /// <summary>分散。</summary>
    Spread = 0,
    /// <summary>分摊。</summary>
    Stack = 1,
    /// <summary>直线分摊。</summary>
    LineStack = 2,
    /// <summary>踩塔。</summary>
    Tower = 3,
    /// <summary>连线。</summary>
    Tether = 4
}

/// <summary>机制产出源标记（用于新旧双轨桥接防双发）。</summary>
public enum MechRuleSource : byte
{
    /// <summary>由声明式事实表规则产生。</summary>
    FactRule = 0,
    /// <summary>由无状态逃生舱转换器产生。</summary>
    Transformer = 1,
    /// <summary>由自动感知兜底系统产生。</summary>
    AutoSense = 2,
    /// <summary>由旧版 EncounterModule 桥接产生。</summary>
    LegacyBridge = 3
}

/// <summary>ECS 管线输入规范化事件类型。</summary>
public enum MechEventKind : byte
{
    /// <summary>实体生成。</summary>
    ActorCreated = 0,
    /// <summary>实体销毁。</summary>
    ActorDestroyed = 1,
    /// <summary>实体死亡。</summary>
    ActorDeath = 2,
    /// <summary>开始咏唱。</summary>
    CastStarted = 3,
    /// <summary>咏唱完成。</summary>
    CastFinished = 4,
    /// <summary>咏唱打断。</summary>
    CastInterrupted = 5,
    /// <summary>技能战果结算。</summary>
    EventCast = 6,
    /// <summary>获得状态。</summary>
    StatusGain = 7,
    /// <summary>失去状态。</summary>
    StatusLose = 8,
    /// <summary>建立连线。</summary>
    Tethered = 9,
    /// <summary>断开连线。</summary>
    Untethered = 10,
    /// <summary>头顶标点。</summary>
    EventIcon = 11,
    /// <summary>场地机关变化。</summary>
    MapEffect = 12,
    /// <summary>导演状态更新。</summary>
    DirectorUpdate = 13
}

/// <summary>紧凑零分配 ECS 输入事件载荷（纯值类型）。</summary>
public readonly struct MechEvent
{
    /// <summary>事件类型。</summary>
    public MechEventKind Kind { get; init; }
    /// <summary>事件观测时刻（相对秒）。</summary>
    public float TimeSec { get; init; }
    /// <summary>主实体 ObjectId（施法者/来源/目标）。</summary>
    public ulong SourceEntityId { get; init; }
    /// <summary>副实体 ObjectId（目标/连线另一端）。</summary>
    public ulong TargetEntityId { get; init; }
    /// <summary>主 ID（ActionId / StatusId / IconId / TetherId / DirectorUpdateId / MapEffectIndex）。</summary>
    public uint Id { get; init; }
    /// <summary>辅助参数（MapEffect.State / DirectorUpdate.Param1 / Extra）。</summary>
    public uint AuxParam { get; init; }
    /// <summary>额外参数 2（DirectorUpdate.Param2 / RemainingSec 毫秒等）。</summary>
    public uint AuxParam2 { get; init; }
    /// <summary>关联坐标 XZ。</summary>
    public Vector2 PosXZ { get; init; }
    /// <summary>是否显式提供了坐标（支持真实原点 <c>(0, 0)</c>）。</summary>
    public bool HasPos { get; init; }
    /// <summary>主实体（施法者）坐标 XZ。</summary>
    public Vector2 SourcePosXZ { get; init; }
    /// <summary>是否显式提供了主实体（施法者）坐标。</summary>
    public bool HasSourcePos { get; init; }
    /// <summary>朝向弧度。</summary>
    public float FacingRad { get; init; }
    /// <summary>预计结束时刻或状态持续截止时刻（相对秒）。</summary>
    public float EndSec { get; init; }
}

/// <summary>夹具与单帧输入使用的轻量实体种子数据。</summary>
public readonly struct ActorSeed
{
    /// <summary>实体 ObjectId。</summary>
    public ulong EntityId { get; init; }
    /// <summary>实体 DataId。</summary>
    public uint DataId { get; init; }
    /// <summary>世界坐标 XZ。</summary>
    public Vector2 PosXZ { get; init; }
    /// <summary>世界高度 Y。</summary>
    public float PosY { get; init; }
    /// <summary>朝向弧度。</summary>
    public float FacingRad { get; init; }
    /// <summary>当前生命值。</summary>
    public uint CurrentHp { get; init; }
    /// <summary>最大生命值。</summary>
    public uint MaxHp { get; init; }
    /// <summary>小队槽位（0..7；255 表示非队员）。</summary>
    public byte PartySlot { get; init; }
    /// <summary>是否死亡。</summary>
    public bool IsDead { get; init; }
    /// <summary>是否敌对。</summary>
    public bool IsHostile { get; init; }
    /// <summary>是否可选中。</summary>
    public bool IsTargetable { get; init; }
    /// <summary>是否正在咏唱。</summary>
    public bool IsCasting { get; init; }
    /// <summary>正在咏唱的技能 ID。</summary>
    public uint CastActionId { get; init; }
    /// <summary>咏唱剩余秒数。</summary>
    public float CastRemainingSec { get; init; }
}

/// <summary>单条折叠后的选敌指令输出条目。</summary>
public readonly struct TargetDirectiveEntry
{
    /// <summary>指令类型。</summary>
    public TargetDirectiveKind Kind { get; init; }
    /// <summary>附加标志。</summary>
    public TargetDirectiveFlags Flags { get; init; }
    /// <summary>目标实体 ID（0 表示按 <see cref="DataId"/> 匹配）。</summary>
    public ulong EntityId { get; init; }
    /// <summary>目标 DataId。</summary>
    public uint DataId { get; init; }
    /// <summary>优先级（越高越优先）。</summary>
    public short Priority { get; init; }
    /// <summary>语义原因标签 ID。</summary>
    public ushort ReasonTagId { get; init; }
}

/// <summary>定长 16 条选敌指令内联缓冲（零堆分配）。</summary>
[InlineArray(16)]
public struct TargetDirectiveBuffer16
{
    private TargetDirectiveEntry _element0;
}

/// <summary>S8 折叠后的不可变选敌指令快照（零堆分配）。</summary>
public struct TargetDirectiveSnapshot
{
    /// <summary>是否存在独占目标。</summary>
    public bool HasExclusive;
    /// <summary>当前独占目标实体 ID。</summary>
    public ulong ExclusiveEntityId;
    /// <summary>当前独占目标附加标志。</summary>
    public TargetDirectiveFlags ExclusiveFlags;
    /// <summary>是否禁止攻击全部目标。</summary>
    public bool ForbidAll;
    /// <summary>是否主动抑制独占锁空（配对怪死亡或 1 HP）。</summary>
    public bool SuppressedEmptyExclusive;
    /// <summary>有效指令条目数（0..16）。</summary>
    public int Count;
    /// <summary>折叠排序后的指令列表。</summary>
    public TargetDirectiveBuffer16 Entries;
}

/// <summary>32 格地砖三态运行时记录（仅 12 字节）。</summary>
public struct TileGridRuntimeComp
{
    /// <summary>引用事实表 <c>TileGrids</c> 数组下标。</summary>
    public ushort GridDefId;
    /// <summary>保留标志位。</summary>
    public ushort Flags;
    /// <summary>预告态掩码（绝不写入 ArenaModifier）。</summary>
    public uint WarnMask;
    /// <summary>破坏态掩码（仅此位集提交 AddCutout）。</summary>
    public uint BrokenMask;
}
