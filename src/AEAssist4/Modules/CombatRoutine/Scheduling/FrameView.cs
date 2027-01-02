using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.CombatRoutine;

// 包侧回调面的可复用视图：调度器持有的唯一 ICombatFrame 实现。
//
// 为什么要这个类：IRotationCallbackHost 的全部回调形参都是 ICombatFrame，而调度器手里握着的是
// 具体的 CombatFrame 结构体。把结构体往接口形参上一传就要按值装箱一整个帧（八百多字节），
// 而 resolver 每帧要问几十次——64 个 resolver 就是每帧 53 KB，直接违反"稳态 0 B/update"。
//
// 所以调度器每帧就地改写这同一个实例，回调共用它，装箱次数从"每个回调一次"变成 0。
//
// 复用实例对正确代码没有可观察差别：契约本来就规定作者只能在当前 callback 内读帧、不许保留引用。
// 越界留下的引用会读到新一帧的数据，而持有一个装箱帧则会读到旧数据——两种都是错的，
// 都不是可以依赖的行为，所以这里不为了迁就它而每帧多分配一次。
internal sealed class FrameView(
    IMemApiAction? actions = null,
    Action<ulong, long>? onLineOfSightBlocked = null,
    FrameRangeCheckCache? sharedRangeCache = null) : ICombatFrame
{
    private FrameRangeCheckCache _rangeCache = sharedRangeCache ?? new FrameRangeCheckCache();
    private IMemApiAction? _actions = actions;
    private Action<ulong, long>? _onLineOfSightBlocked = onLineOfSightBlocked;

    internal FrameView(
        IMemApiAction? actions,
        Action<ulong, long>? onLineOfSightBlocked,
        Dictionary<(uint ActionId, ulong TargetId), bool>? sharedRangeChecks)
        : this(actions, onLineOfSightBlocked, sharedRangeChecks is null ? null : new FrameRangeCheckCache(sharedRangeChecks))
    {
    }

    internal void SetActions(IMemApiAction? value, Action<ulong, long>? onLineOfSightBlocked = null, FrameRangeCheckCache? sharedRangeCache = null)
    {
        _actions ??= value;
        _onLineOfSightBlocked ??= onLineOfSightBlocked;
        if (sharedRangeCache is not null)
            _rangeCache = sharedRangeCache;
    }

    public CombatFrameHeader Header { get; private set; }
    public PlayerSnapshot Player { get; private set; }
    public CurrentTargetSnapshot CurrentTarget { get; private set; }
    public ReadOnlyMemory<PartyMemberSnapshot> Party { get; private set; }
    public ReadOnlyMemory<EntitySnapshot> Entities { get; private set; }
    public ReadOnlyMemory<StatusSnapshot> Statuses { get; private set; }
    public JobGaugePayload? JobGauge { get; private set; }
    public ReadOnlyMemory<ActionStateSnapshot> ActionStates { get; private set; }
    public EncounterSnapshot Encounter { get; private set; }
    public ExecutionWindow ExecutionWindow { get; private set; }
    public CombatEventBatch Events { get; private set; }
    public ExecutionHistory ExecutionHistory { get; private set; }
    public PriorityRequestHistory PriorityRequestHistory { get; private set; }
    public TargetMemorySnapshot TargetMemory { get; private set; }
    public ActionStateIndex ActionIndex { get; private set; }
    public StatusIndex StatusIndex { get; private set; }
    public EntityIndex EntityIndex { get; private set; }
    public EnemyListSnapshot EnemyList { get; private set; }
    public ReadOnlyMemory<BlockedTarget> BlockedTargets { get; private set; }
    public AoeTargetingDecision AoeTargeting { get; private set; }
    public bool AutoMitigationEnabled { get; private set; }
    public bool AutoPotionEnabled { get; private set; }
    public bool AutoTrueNorthEnabled { get; private set; }
    private bool _burstDisabled;
    public bool BurstDisabled => _burstDisabled || IsProactiveAttack;
    public bool IsProactiveAttack { get; internal set; }
    public bool AoeDisabled { get; private set; }
    public bool DungeonSaveBurstDisabled { get; private set; }
    public float? DamageDashMaxRangeYalms { get; private set; }
    public WorldHints WorldHints { get; private set; }
    public EncounterTimingProjection TimingProjection { get; private set; }
    public bool HoldCasts { get; private set; }
    public bool? HasAnyDispellableStatus { get; private set; }
    public FieldWaymarkSnapshot FieldWaymarks { get; private set; }
    public TargetSignSnapshot TargetSigns { get; private set; }
    public long? NextPartyRaidBuffInMs { get; private set; }
    public bool AnyPartyInterruptReady { get; private set; }

    internal ResolverGcdRejectionGuard? GcdRejections { get; set; }

    public bool IsGcdRetryDeferred(ActionCatalogKey action, ulong targetObjectId) =>
        GcdRejections?.IsDeferred(action, targetObjectId) == true;

    public bool? IsActionTargetReachable(ActionCatalogKey action, ulong targetObjectId)
    {
        if (_actions is null || targetObjectId is 0 or 0xE0000000
            || FrameQuery.Action(this, action) is not { Availability: Availability.Available, IsUnlocked: true,
                ResolvedId: > 0 and var actionId, TargetCompatibility: ActionTargetCompatibility.Hostile or ActionTargetCompatibility.Friendly or ActionTargetCompatibility.DeadPartyMember })
            return null;

        var key = (actionId, targetObjectId);
        if (_rangeCache.TryGetValue(key, out var reachable))
            return reachable;

        var rangeCheck = _actions.CheckActionRange(actionId, ResolvedActionTarget.ForObjectId(targetObjectId));
        // 仅记录 562 视线阻挡以联动选敌切离遮挡目标，不记录 566 超距以免靠近前自锁。
        if (rangeCheck == ActionRangeCheck.LineOfSightBlocked)
            _onLineOfSightBlocked?.Invoke(targetObjectId, Header.SampledAtMs);
        reachable = rangeCheck == ActionRangeCheck.Ok;
        _rangeCache.TryAdd(key, reachable);
        return reachable;
    }

    public void BeginFrame() => _rangeCache.Clear();

    /// <summary>清空帧头与本帧借用的切片与快照引用，保留共享 <see cref="_rangeCache"/> 以便同帧后续阶段复用。</summary>
    public void ClearFrameReferences()
    {
        Header = default;
        Player = default;
        CurrentTarget = default;
        Party = default;
        Entities = default;
        Statuses = default;
        JobGauge = null;
        ActionStates = default;
        Encounter = default;
        ExecutionWindow = default;
        Events = default;
        ExecutionHistory = default;
        PriorityRequestHistory = default;
        TargetMemory = default;
        ActionIndex = default;
        StatusIndex = default;
        EntityIndex = default;
        EnemyList = default;
        BlockedTargets = default;
        AoeTargeting = default;
        AutoMitigationEnabled = false;
        AutoPotionEnabled = false;
        AutoTrueNorthEnabled = false;
        _burstDisabled = false;
        IsProactiveAttack = false;
        AoeDisabled = false;
        DungeonSaveBurstDisabled = false;
        DamageDashMaxRangeYalms = null;
        WorldHints = default;
        TimingProjection = default;
        HoldCasts = false;
        HasAnyDispellableStatus = null;
        FieldWaymarks = default;
        TargetSigns = default;
        NextPartyRaidBuffInMs = null;
        AnyPartyInterruptReady = false;
    }

    /// <summary>把这个帧变成当前帧。逐字段抄一遍——加了新字段忘了抄会编译不过（属性没有 setter 之外的去处）。
    /// 借用集合（Party/Entities/Statuses/ActionStates/Events）指向宿主轮换缓冲，有效期与帧本身一样，只在当前 callback 内有效。</summary>
    public void Update(in CombatFrame frame, bool holdCasts = false)
    {
        _rangeCache.EnsureFrame(frame.Header);
        Header = frame.Header;
        Player = frame.Player;
        CurrentTarget = frame.CurrentTarget;
        Party = frame.Party;
        Entities = frame.Entities;
        Statuses = frame.Statuses;
        JobGauge = frame.JobGauge;
        ActionStates = frame.ActionStates;
        Encounter = frame.Encounter;
        ExecutionWindow = frame.ExecutionWindow;
        Events = frame.Events;
        ExecutionHistory = frame.ExecutionHistory;
        PriorityRequestHistory = frame.PriorityRequestHistory;
        TargetMemory = frame.TargetMemory;
        ActionIndex = frame.ActionIndex;
        StatusIndex = frame.StatusIndex;
        EntityIndex = frame.EntityIndex;
        EnemyList = frame.EnemyList;
        BlockedTargets = frame.BlockedTargets;
        AoeTargeting = frame.AoeTargeting;
        AutoMitigationEnabled = frame.AutoMitigationEnabled;
        AutoPotionEnabled = frame.AutoPotionEnabled;
        AutoTrueNorthEnabled = frame.AutoTrueNorthEnabled;
        _burstDisabled = frame.BurstDisabled;
        AoeDisabled = frame.AoeDisabled;
        DungeonSaveBurstDisabled = frame.DungeonSaveBurstDisabled;
        DamageDashMaxRangeYalms = frame.DamageDashMaxRangeYalms;
        WorldHints = frame.WorldHints;
        TimingProjection = frame.TimingProjection;
        HoldCasts = holdCasts || frame.HoldCasts;
        HasAnyDispellableStatus = frame.HasAnyDispellableStatus;
        FieldWaymarks = frame.FieldWaymarks;
        TargetSigns = frame.TargetSigns;
        NextPartyRaidBuffInMs = frame.NextPartyRaidBuffInMs;
        AnyPartyInterruptReady = frame.AnyPartyInterruptReady;
    }
}
