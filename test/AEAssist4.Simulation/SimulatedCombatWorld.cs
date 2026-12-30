using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;


namespace AEAssist4.Simulation;

// 模拟战斗世界：模拟环境下唯一持有可变状态的中心。
// 兼具时基（仅随 `Advance` 推进）、帧数据源（`ICombatFrameSnapshotSource`）与动作机制实现（`IMemApiAction`）。
//
// 核心约束：
//   1. 不读墙钟，时间仅由 `Advance` 推进；
//   2. 回填零分配，各分区使用预分配定长数组与 `Span`；
//   3. 复唱与充能算法与真实 `MemApiAction` 同口径；
//   4. 静态配置与动作规格（`SimulatedActionSpec`，源自 `IJobWorld.Actions`）仅作只读数据入表，不随战斗变更。
public sealed partial class SimulatedCombatWorld : ICombatFrameSnapshotSource, IMemApiAction
{
    // 容量与 `CombatFramePublisher` 默认缓冲上限对齐，回填无需再做容量协商。
    public const int EntityCapacity = 256;
    public const int PartyCapacity = 8;
    public const int StatusCapacity = 512;
    // 技能表容量（留足余量）。
    private const int SpecCapacity = 128;
    private const int ReplacementCapacity = 128;
    private const int RecastCapacity = 64;
    private const int ItemRecastCapacity = 16;
    private const int FactCapacity = 32;
    private const int GaugeRuleCapacity = 32;
    private const int DamageModifierCapacity = 16;

    // 栈上 proc 位图内联容量，超限时回退堆分配。
    private const int ProcBitmapInline = 8;
    /// <summary>
    /// 状态从 use 到生效落地的固定延迟（模拟服务器结算延迟，固定取值以保证逐帧可复现）。
    /// 不纳入技能规格与 <c>MechanicsProfileHash</c>，公开供离线模型与测试对齐。
    /// </summary>
    public const long StatusLandDelayMs = 300;
    // 事件来源的序号在帧里的固定位次；1=玩家动作序号，2=世界战斗事件（NPC 读条/效果/状态变化）。
    private const ushort ActionSequenceEventOrdinal = 1;
    private const ushort WorldCombatEventOrdinal = 2;
    private const int PendingFrameEventCapacity = 256;
    private const int MaxNpcCasts = 32;
    // 内置共通冲刺动作规格：不计入显式 Declare 表，但任何职业/无声明场景均可原生使用（60s CD；战内 10s / 战外 20s 状态 50）。
    private const ushort BuiltInSprintRecastGroup = 65_000;
    private const long BuiltInSprintRecastMs = 60_000;
    private const long BuiltInSprintInCombatDurationMs = 10_000;
    private const long BuiltInSprintOutOfCombatDurationMs = 20_000;
    private static readonly SimulatedActionSpec BuiltInSprintInCombatSpec =
        SimulatedActionSpec.Ogcd(SharedCombatFacts.SprintActionId, recastMs: BuiltInSprintRecastMs, rangeYalms: 0) with
        {
            Level = 1,
            RecastGroup = BuiltInSprintRecastGroup,
            AppliedStatuses = [new SimulatedAppliedStatus(SharedCombatFacts.SprintStatusId, BuiltInSprintInCombatDurationMs, Side: SimulatedStatusSide.Self)]
        };
    private static readonly SimulatedActionSpec BuiltInSprintOutOfCombatSpec =
        SimulatedActionSpec.Ogcd(SharedCombatFacts.SprintActionId, recastMs: BuiltInSprintRecastMs, rangeYalms: 0) with
        {
            Level = 1,
            RecastGroup = BuiltInSprintRecastGroup,
            AppliedStatuses = [new SimulatedAppliedStatus(SharedCombatFacts.SprintStatusId, BuiltInSprintOutOfCombatDurationMs, Side: SimulatedStatusSide.Self)]
        };

    private readonly VirtualClock _clock = new();
    private readonly SimEntity[] _entities = new SimEntity[EntityCapacity];
    // 与 _entities 同下标：非时间轴敌对实体自身的基础可选中位，窗口只在其上叠加，不改写基础位。
    private readonly bool[] _nonTimelineBaseTargetable = new bool[EntityCapacity];
    private readonly PartyMemberSnapshot[] _party = new PartyMemberSnapshot[PartyCapacity];
    private readonly StatusSnapshot[] _statuses = new StatusSnapshot[StatusCapacity];
    // 与 `_statuses` 同下标、同生命周期：DoT 快照倍率与跳伤害计时。契约快照里没有伤害字段，所以不放进 `StatusSnapshot`。
    private readonly StatusRuntime[] _statusRuntimes = new StatusRuntime[StatusCapacity];
    private readonly SimulatedDamageModifier[] _damageModifiers = new SimulatedDamageModifier[DamageModifierCapacity];
    private readonly SimulatedRateModifier[] _rateModifiers = new SimulatedRateModifier[DamageModifierCapacity];
    private readonly SimulatedPotencyScaling[] _potencyScalings = new SimulatedPotencyScaling[DamageModifierCapacity];
    private readonly SimulatedLinearPotencyScaling[] _linearPotencyScalings = new SimulatedLinearPotencyScaling[DamageModifierCapacity];
    private readonly SimulatedHitScaling[] _hitScalings = new SimulatedHitScaling[DamageModifierCapacity];
    private readonly SimulatedActionSpec[] _specs = new SimulatedActionSpec[SpecCapacity];
    private readonly uint[] _specIds = new uint[SpecCapacity];     // 与 _specSlots 同序，按 id 升序
    private readonly int[] _specSlots = new int[SpecCapacity];     // _specIds[i] 落在 _specs 的哪个下标
    // 动作使用计数，与 `_specs` 存储下标对齐（随战斗状态由世界持有）。
    private readonly int[] _usedActionCounts = new int[SpecCapacity];
    private readonly Replacement[] _replacements = new Replacement[ReplacementCapacity];
    private readonly RecastState[] _recasts = new RecastState[RecastCapacity];
    private readonly ItemRecastState[] _itemRecasts = new ItemRecastState[ItemRecastCapacity];
    private readonly OmnidirectionalFact[] _omnidirectional = new OmnidirectionalFact[FactCapacity];
    private readonly ActionUsableFact[] _actionUsable = new ActionUsableFact[FactCapacity];
    private readonly SimulatedGaugeRule[] _gaugeRules = new SimulatedGaugeRule[GaugeRuleCapacity];
    // 初始待落地状态容量：轻量起步避开 LOH，写满按需翻倍扩容至 EventCapacity。
    private const int InitialLandingCapacity = 256;
    // 待落地状态缓冲：`WorldEvent.SourceOrdinal` 指向本数组下标且单调递增，陈旧事件通过 `Pending = false` 忽略。
    private StatusLanding[] _landings = new StatusLanding[InitialLandingCapacity];
    private int _landingCount;
    private int _landingFreeHead = -1;
    private ActionEffectLanding[] _effectLandings = new ActionEffectLanding[InitialLandingCapacity];
    private int _effectLandingCount;
    private int _effectLandingFreeHead = -1;

    /// <summary>
    /// 玩家动作从结算到战果落地（MP/量谱/连击/ActionEffect 事件）的模拟延迟毫秒数；默认 0 保持即时结算。
    /// </summary>
    public long EffectLandDelayMs { get; set; } = 0;

    /// <summary>
    /// 是否记录诊断日志（<see cref="DamageLog"/>、<see cref="UseLog"/>、<see cref="QueuedFires"/>）。
    /// 默认开启以兼容全部既有测试与归因工具；离线高频 Rollout 可关闭以消除热路径列表追加。
    /// </summary>
    public bool RecordDiagnostics { get; set; } = true;

    /// <summary>
    /// 模拟运算模式（默认 <see cref="SimulationMode.Full"/> 保持既有全部回归口径不变；
    /// 设为 <see cref="SimulationMode.MechanicsOnly"/> 时跳过暴击/直击与伤害公式，仅保留机制状态机与零方差加权威力）。
    /// </summary>
    public SimulationMode Mode { get; set; } = SimulationMode.Full;

    /// <summary>累计因滑步窗口外移动被打断的读条次数。</summary>
    public int MoveInterruptedCastCount { get; private set; }

    /// <summary>累计因滑步窗口外非紧急移动被打断的读条次数。</summary>
    public int UnforcedMoveInterruptedCastCount { get; private set; }

    /// <summary>指示下一次滑步窗口外移动打断是否属于紧急避险强断（不计入 <see cref="UnforcedMoveInterruptedCastCount"/>）。</summary>
    public bool NextMoveInterruptIsEmergency { get; set; }

    /// <summary>累计因目标超出射程导致的动作提交失败次数。</summary>
    public int OutOfRangeFailureCount { get; private set; }

    private int _entityCount;
    private int _partyCount;
    private int _statusCount;
    private int _specCount;
    private int _builtInSprintUseCount;
    private int _replacementCount;
    private int _recastCount;
    private int _itemRecastCount;
    private int _omnidirectionalCount;
    private int _actionUsableCount;
    private int _gaugeRuleCount;
    private int _damageModifierCount;
    private int _rateModifierCount;
    private int _potencyScalingCount;
    private int _linearPotencyScalingCount;
    private int _hitScalingCount;
    // 面板属性与由它折算出的基准命中率。命中率增益（战歌/战斗之声）在判定那一刻叠上去，不改这一份。
    private SimulatedCombatStats _combatStats = SimulatedCombatStats.Level100Base;
    private SimulatedHitRates _hitRates = SimulatedCombatStats.Level100Base.ToHitRates();
    private double _determinationMultiplier = 1.0;
    private double _guaranteedDirectHitDeterminationBonus;
    // DoT/HoT 的速度强度（只有 DoT 乘它；直伤的速度收益在 GCD 条数上）。
    private double _dotSpeedMultiplier = 1.0;
    // 确定性节拍的累加器：每次伤害事件加一份发动率，满 1 就触发并减 1。长期频率精确等于发动率。
    private double _criticalAccumulator;
    private double _directHitAccumulator;
    private int _damageHitIndex;
    // 目标身上的 DoT 全局节拍：每 3 秒一次，从这一场开始算，不跟着每条 DoT 的施加时刻走。
    // `_dotTickPhaseMs` 是距上一次全局跳的毫秒数；`Advance` 跨过边界时统一结算所有还在身上的 DoT。
    private long _dotTickPhaseMs;
    // 职业中立的 DoT 节拍回落常量（须保留 const，供反射校验测试读取）。
    private const long DotTickIntervalMs = SimulatedActionTiming.DefaultDotTickMs;
    // 自然回蓝每 3 秒跳量：战斗中 +200 MP，脱战 +600 MP。
    private const uint CombatPassiveMpPerTick = 200u;
    private const uint OutOfCombatPassiveMpPerTick = 600u;
    private bool _passiveMpRegenEnabled = true;

    private uint _territoryId = 1;
    private ulong _runtimeSessionId = 1;
    private bool _sourceLost;
    private SimulatedPlayer _player = SimulatedPlayer.Default;
    private CurrentTargetSnapshot _currentTarget = new(DefaultTargetObjectId);
    // 量谱状态不在这里：它在当前职业的 `JobGaugeModel` 实例里（见 `SimulatedCombatWorld.Gauge.cs`）。
    // 这一条是"职业专属知识不落在世界"的一半——世界只持有"当前是哪个模型"这个引用。
    private EncounterSnapshot _encounter = DefaultEncounter;
    private UserTargetObservation _observation;
    private bool _hasObservation;

    // 动作机制的状态：复唱组（定长表）、动画锁、咏唱、道具复唱、动作序号。
    private float _animationLockMs;
    private float? _defaultAnimationLockOverrideMs;
    private uint _castingActionId;
    private long _castRemainingMs;
    private uint _comboActionId;
    private long _comboExpiresAtMs;
    private bool _lastActionMatchedCombo;
    private long _gcdDurationMs = DefaultGcdDurationMs;
    // 声明的 GCD 有效复唱（`SetGcdDurationMs`）；null = 用各 GCD spec 的常规复唱。
    // 默认值等于 spec 的 GCD 复唱，既有场景读数不变；fidelity 重放用它喂日志那场的 GCD。
    private long? _gcdDurationOverrideMs;
    // 满级技能速度覆盖；null = 沿用 2500ms 基准。只在 Declare 时作用于仍用基准的 GCD。
    private uint? _skillSpeed;
    // 满级咏唱速度覆盖；null = 无修正。
    private uint? _spellSpeed;
    // 当前正在咏唱的动作上下文，用于读条完成延迟结算、移动打断与对象层读条目标/总时长展示。
    private ActiveCastState _activeCast;
    private int _castGeneration;
    private ushort _nextExclusiveRecastGroup = SimulatedActionTiming.GcdRecastGroup + 1;
    private uint _potionItemId;
    private ushort _actionSequence;
    private uint _lastAdvanceActionId;
    private bool _sequenceInitialized;
    private ushort _observedSequence;
    private CombatEvent[] _pendingActions = new CombatEvent[16];
    private int _pendingActionCount;
    private int _copiedPendingActionCount;
    private CombatEvent[] _pendingFrameEvents = new CombatEvent[PendingFrameEventCapacity];
    private int _pendingFrameEventCount;
    private int _copiedFrameEventCount;
    private IMemApiCombatEventCapture? _eventCapture;
    private bool _eventCaptureStarted;
    private CombatEvent[]? _captureScratch;
    private int _copiedCaptureCount;
    private FieldWaymarkSnapshot _fieldWaymarks;
    private bool _frameEventOverflowed;
    private ulong _worldCombatEventSequence;
    private readonly NpcCastRuntime[] _npcCasts = new NpcCastRuntime[MaxNpcCasts];
    private int _npcCastCount;
    private int _npcCastGeneration;
    // 模拟移动积分器回调（由 MockMemApiMovement 注册，在 AdvanceCore 中按 dt * speed 积分位移）。
    private Action<long>? _movementIntegrator;
    private Action? _movementResetHook;
    // 这一场的运气脚本（鹰眼 / 诗心）。null = 没声明 → 世界按内置确定性节拍跑。
    // 它是声明输入，不属于量谱状态：`Setup.cs` 的 `DeclareProcScript` 是唯一写入口，`Reset` 清掉。
    private SimulatedProcScript? _procScript;
    // 成功提交的武器技能（GCD）数：脚本里"第 k 次武器技能之后"的序号来源。
    // 与 `_usedActionCounts`（每个动作各自的提交次数）是两条账，别合并。
    private int _weaponUseCount;

    // 默认当前目标。场景里的主目标就是这个 id；`IsBoss` 之类的判定由场景在实体上各自声明，
    // 世界不替宿主做 boss 判定。
    private const ulong DefaultTargetObjectId = 7;

    // GCD 基准时长。真机上它由技能速度与动作共同决定，模拟环境里没有那份数据，所以给一个通用值；
    // 场景要改就 `SetGcdDurationMs`。它只在 GCD 复唱组还没有过条目时生效。
    private const long DefaultGcdDurationMs = (long)SimulatedActionTiming.GcdRecastMs;

    /// <summary>默认遭遇：副本 Boss 战、无倒计时。`SyncedLevel` 与 `IsLevelSynced = false` 一致取 null。</summary>
    public static EncounterSnapshot DefaultEncounter { get; } = new(true, 10_000, null, 1, 1, DutyState.InProgress, 1, false, true, false, null)
    {
        InBossBattle = true,
        InMission = true,
        InDeepDungeon = false,
        IsBetweenAreas = false
    };

    private struct NpcCastRuntime
    {
        public ulong ActorObjectId;
        public uint ActionId;
        public ulong? TargetObjectId;
        public long RemainingMs;
        public int Generation;
        public bool EmitActionEffect;
    }
}

// 世界里的一个实体：帧里那份快照 + 一个显示名。
// 名字多出来是因为 `EntitySnapshot` 没有名字字段，而"按 Dalamud 的形状问世界"（对象表、目标表）
// 要能答名字。名字由场景 setup 声明，不在替身里另存一份。
public readonly record struct SimEntity(EntitySnapshot Snapshot, string Name)
{
    // 场景可声明中立对象类型，例如不带敌对标志的战斗 NPC（由对象层映射为 Dalamud ObjectKind）。
    public SimObjectKind? ObjectKind { get; init; }
    // 可交互物体的原生 EventId（宝箱/机关/传送点等）。
    public uint EventId { get; init; }
    // 显式指定是否可交互；为 null 时默认跟随 Snapshot.IsTargetable。
    public bool? IsInteractable { get; init; }
}

// 世界中的本地玩家：帧 `PlayerSnapshot` 与 `IMemApiClient.PlayerInfo` 的统一源（与 `MemApiCombatFrameSnapshotSource` / `MemApiClient` 共用 `EntityId` 口径）。
public readonly record struct SimulatedPlayer(
    // 帧里的 ObjectId，也是动作事件的 actor id 与客户端报的实体 id。
    ulong ObjectId,
    // 角色名。
    string Name,
    // 职业。
    JobId Job,
    // 等级。
    byte Level,
    // 位置（yalms）。
    Vector3 PositionYalms,
    // 面向弧度。
    float FacingRadians,
    // 当前 HP / 最大 HP。
    uint CurrentHp,
    uint MaxHp,
    // 当前 MP / 最大 MP。
    uint CurrentMp,
    uint MaxMp,
    // 是否死亡。
    bool IsDead)
{
    /// <summary>默认玩家：诗人 90 级。`MockPlayerState`/帧的玩家分区/`MemApiClient` 报的都是这一份。</summary>
    public static SimulatedPlayer Default { get; } = new(1, "SimPlayer", JobId.Bard, 90, Vector3.Zero, 0f, 100, 100, 10_000, 10_000, false);

    private readonly float? _hitboxRadiusYalms;

    /// <summary>场景提供的玩家职能。</summary>
    public JobRole? Role { get; init; }

    /// <summary>场景提供的移动标志，与坐标分别设定。</summary>
    public bool IsMoving { get; init; }

    /// <summary>玩家碰撞箱半径（yalms），默认 0.5f 与客户端本地玩家一致。</summary>
    public float HitboxRadiusYalms
    {
        get => _hitboxRadiusYalms ?? 0.5f;
        init => _hitboxRadiusYalms = value;
    }

    /// <summary>转成帧里那份玩家快照。读条、当前目标和战斗状态由世界补齐。</summary>
    public PlayerSnapshot ToSnapshot() => new(
        ObjectId,
        Job,
        Level,
        PositionYalms,
        FacingRadians,
        CurrentHp,
        MaxHp,
        CurrentMp,
        MaxMp,
        IsMoving: IsMoving,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsDead: IsDead,
        InCombat: null,
        CurrentTargetObjectId: null)
    {
        Role = Role,
        HitboxRadiusYalms = HitboxRadiusYalms
    };
}
