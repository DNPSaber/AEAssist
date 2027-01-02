using System.Numerics;

namespace AEAssist4.CombatRoutine.Contracts;

// ─────────────────────────── Resolver / 动作槽位 ───────────────────────────

/// <summary>Resolver 的执行队列，开怪和常规战斗分别调度。</summary>
public enum ResolverLane : byte
{
    /// <summary>每帧无条件参与解析。</summary>
    Always,
    /// <summary>GCD 队列（战斗 GCD 动作决策）。</summary>
    Gcd,
    /// <summary>能力技队列（插槽决策）。</summary>
    Ogcd,
    /// <summary>没有倒计时且战斗尚未开始时，可以准备姿态或开怪。包侧判断何时允许开怪。</summary>
    Pull
}

/// <summary>Resolver 的决策结果。</summary>
public enum ResolverOutcome : byte
{
    /// <summary>无决策，继续同队列后续 resolver。</summary>
    NoDecision,
    /// <summary>提交一个 ActionIntent 动作。</summary>
    Execute,
    /// <summary>停止当前队列（不再询问后续 resolver）。</summary>
    StopLane,
    /// <summary>停止当前队列并跳过本帧剩余队列。</summary>
    StopForFrame,
    /// <summary>请求激活一个 plan（宿主经既有 RequestPlan 语义处理；序列从下一帧接管，优先于全部规则）。</summary>
    PlanRequest
}

/// <summary>动作提交到的槽位。</summary>
public enum ActionLane : byte
{
    /// <summary>GCD 槽位。</summary>
    Gcd,
    /// <summary>能力技插槽。</summary>
    Ogcd,
    /// <summary>通用/实用技能（不受窗口约束）。</summary>
    Utility
}

/// <summary>动作的种类（用于宿主判定与展示）。</summary>
public enum ActionKind : byte
{
    /// <summary>GCD 技能。</summary>
    Gcd,
    /// <summary>能力技。</summary>
    Ogcd,
    /// <summary>物品。</summary>
    Item,
    /// <summary>药水。</summary>
    Potion,
    /// <summary>虚拟/框架动作（如走路、停手）。</summary>
    Virtual
}

/// <summary>动作的目标兼容类别（校验 Resolver 提交的目标是否合法）。</summary>
public enum ActionTargetCompatibility : byte
{
    /// <summary>只能对自身施放。</summary>
    Self,
    /// <summary>只能对敌对目标施放。</summary>
    Hostile,
    /// <summary>只能对友好目标施放。</summary>
    Friendly,
    /// <summary>只能对地面施放。</summary>
    Ground,
    /// <summary>任意目标形式。</summary>
    Any,
    /// <summary>只能对可选中的倒地小队成员施放。</summary>
    DeadPartyMember
}

/// <summary>动作目录键：作者在 ActionCatalog 中声明的稳定字符串键。</summary>
public readonly record struct ActionCatalogKey(
    // 键值（如 "caustic-bite"）。
    string Value);

/// <summary>
/// 动作目录条目：声明键到规范 ID 与目标兼容性的映射。
/// <see cref="ActionKind.Potion"/> 的 <see cref="CanonicalId"/> 可为 0（由宿主按玩家职业与配置解析），其余种类须非零。
/// </summary>
public readonly record struct ActionCatalogEntry(
    // 声明键。
    ActionCatalogKey Key,
    // 动作种类。
    ActionKind Kind,
    // 规范动作 id。Potion 允许 0，表示"由宿主按用户配置解析"（见类型注释）。
    uint CanonicalId,
    // 目标兼容类别。
    ActionTargetCompatibility TargetCompatibility,
    // 是否需要动作变换解析（如技能替换）。
    bool RequiresReplacementResolution)
{
    /// <summary>常规敌方 GCD 需要读取实时动作 ID，且只有与规范 ID 一致时才可执行。与替换解析互斥。</summary>
    public bool RequiresExactActionId { get; init; }

    /// <summary>开启爆发的动作。关闭框架爆发开关时，宿主会跳过该动作；爆发药自动受控。</summary>
    public bool StartsBurst { get; init; }
    /// <summary>纯多目标替换/顺劈技能。关闭框架群攻开关（AoeDisabled / aoe.off）时，宿主会跳过该动作。</summary>
    public bool IsOffensiveAoe { get; init; }
    /// <summary>单体循环必打但附带范围/溅射伤害的技能（如终结技、核心爆发与带伤害的群疗）。不受 AoeDisabled 拦截，但脱战准备阶段仍受防误开怪保护。</summary>
    public bool DealsAreaDamage { get; init; }
    /// <summary>基础动作不是纯 AoE、仅指定替换形态为纯多目标 AoE 时，填替换后的动作 ID。</summary>
    public uint AoeReplacementId { get; init; }
    /// <summary>基础动作无范围伤害、仅指定替换形态附带范围/溅射伤害（且属单体必打）时，填替换后的动作 ID。</summary>
    public uint AreaDamageReplacementId { get; init; }

    /// <summary>静态判定动作是否会造成范围/溅射伤害（纯 AoE 或单体带溅射）。</summary>
    public bool HasAreaDamage => IsOffensiveAoe || DealsAreaDamage;

    /// <summary>按当前的动作形态判定是否属于受 AoeDisabled 约束的纯多目标 AoE。</summary>
    public bool HasOffensiveAoe(uint? resolvedId = null) =>
        IsOffensiveAoe || AoeReplacementId != 0 && AoeReplacementId == resolvedId;

    /// <summary>按当前的动作形态判定是否会造成任何范围/溅射伤害（用于脱战防误开怪及替换形态校验）。</summary>
    public bool HasAreaDamageAt(uint? resolvedId = null) =>
        HasAreaDamage
        || AoeReplacementId != 0 && AoeReplacementId == resolvedId
        || AreaDamageReplacementId != 0 && AreaDamageReplacementId == resolvedId;
}

/// <summary>不可变动作目录。</summary>
public sealed record ActionCatalog
{
    private readonly ActionCatalogEntry[] _entries;
    private readonly Dictionary<ActionCatalogKey, int>? _indexByKey;

    /// <summary>空目录。</summary>
    public static ActionCatalog Empty { get; } = new([]);

    /// <summary>用条目集合构造目录（内部复制为只读数组，并为非空目录构建键索引）。</summary>
    public ActionCatalog(IEnumerable<ActionCatalogEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        _entries = entries.ToArray();
        Entries = Array.AsReadOnly(_entries);
        if (_entries.Length > 0)
        {
            var indexByKey = new Dictionary<ActionCatalogKey, int>(_entries.Length);
            for (var index = 0; index < _entries.Length; index++)
                indexByKey.TryAdd(_entries[index].Key, index);
            _indexByKey = indexByKey;
        }
    }

    /// <summary>目录条目列表。</summary>
    public IReadOnlyList<ActionCatalogEntry> Entries { get; }

    /// <summary>按动作键 O(1) 查找条目；重复声明同一键时返回首次出现的条目。</summary>
    public bool TryGetEntry(ActionCatalogKey key, out ActionCatalogEntry entry)
    {
        if (_indexByKey is not null && _indexByKey.TryGetValue(key, out var index))
        {
            entry = _entries[index];
            return true;
        }

        entry = default;
        return false;
    }

    /// <summary>按条目序列逐项比较动作目录是否相等。</summary>
    public bool Equals(ActionCatalog? other)
    {
        if (ReferenceEquals(this, other))
            return true;
        if (other is null || _entries.Length != other._entries.Length)
            return false;

        for (var i = 0; i < _entries.Length; i++)
        {
            if (_entries[i] != other._entries[i])
                return false;
        }
        return true;
    }

    /// <summary>计算动作目录条目序列的值哈希。</summary>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(_entries.Length);
        for (var i = 0; i < _entries.Length; i++)
            hash.Add(_entries[i]);
        return hash.ToHashCode();
    }
}

/// <summary>动作目标形式（关闭型：值语义，不含宿主引用）。</summary>
public enum ActionTargetKind : byte
{
    /// <summary>玩家自己。</summary>
    Self,
    /// <summary>当前目标（回调时解析并锁定）。</summary>
    CurrentTarget,
    /// <summary>最后选中的敌对目标。</summary>
    LastSelectedHostile,
    /// <summary>最后选中的小队成员。</summary>
    LastSelectedPartyMember,
    /// <summary>最后选中的友好目标。</summary>
    LastSelectedFriendly,
    /// <summary>指定小队槽位（1 起数，1..8；见 <see cref="ActionTarget.ForPartySlot"/>）。</summary>
    PartySlot,
    /// <summary>指定 ObjectId。</summary>
    ObjectId,
    /// <summary>指定地面坐标。</summary>
    Location
}

/// <summary>关闭型动作目标；宿主接受后锁定为实际 ObjectId/位置。</summary>
public readonly record struct ActionTarget(
    // 目标形式。
    ActionTargetKind Kind,
    // PartySlot 槽位（1..8）或 ObjectId 的值；其他形式为 0。
    ulong Value = 0,
    // Location 形式的坐标；其他形式为 default。
    Vector3 Location = default)
{
    /// <summary>自身目标。</summary>
    public static ActionTarget Self => new(ActionTargetKind.Self);
    /// <summary>当前目标。</summary>
    public static ActionTarget CurrentTarget => new(ActionTargetKind.CurrentTarget);
    /// <summary>最后选中的敌对目标。</summary>
    public static ActionTarget LastSelectedHostile => new(ActionTargetKind.LastSelectedHostile);
    /// <summary>最后选中的小队成员。</summary>
    public static ActionTarget LastSelectedPartyMember => new(ActionTargetKind.LastSelectedPartyMember);
    /// <summary>最后选中的友好目标。</summary>
    public static ActionTarget LastSelectedFriendly => new(ActionTargetKind.LastSelectedFriendly);
    /// <summary>按 ObjectId 指定目标；id 为 0 抛异常。</summary>
    public static ActionTarget ForObjectId(ulong value) => value != 0 ? new(ActionTargetKind.ObjectId, value) : throw new ArgumentOutOfRangeException(nameof(value));
    /// <summary>
    /// 按小队槽位指定目标。槽位**从 1 数起（1..8）**，与帧内 <see cref="PartyMemberSnapshot.Slot"/> 一致；
    /// 传 0 不会命中任何成员（解析报 <see cref="ErrorCode.TargetMissing"/>）。
    /// </summary>
    public static ActionTarget ForPartySlot(byte value) => new(ActionTargetKind.PartySlot, value);
    /// <summary>按地面坐标指定目标；坐标非有限抛异常。</summary>
    public static ActionTarget ForLocation(Vector3 value) => Geometry.IsFinite(value) ? new(ActionTargetKind.Location, 0, value) : throw new ArgumentOutOfRangeException(nameof(value));
}

/// <summary>插槽时机：这一插放在本 GCD 的前半段还是后半段。</summary>
public enum WeaveTiming : byte
{
    /// <summary>有位置就放（默认）。</summary>
    Asap,
    /// <summary>等本 GCD 后半段再放（爆发类 buff 用）；进入后半段后同周期后续插槽均按 Asap 处理。</summary>
    SecondHalf
}

/// <summary>动作确认策略：提交成功后如何认定动作已发生。</summary>
public enum ConfirmPolicy : byte
{
    /// <summary>等待服务器回包确认（默认；缺少证据按超时/拒绝处理）。</summary>
    AwaitServer = 0,
    /// <summary>不等服务器：提交成功当帧即算确认（极特殊 oGCD；由作者显式声明）。</summary>
    FireAndForget = 1,
    /// <summary>客户端接受请求即确认（无需等待服务器 ActionEffect；如宠物指令等）。</summary>
    LocalDispatch = 2
}

/// <summary>能力技在常规织入槽之外的提交策略。</summary>
public enum OgcdWeavePolicy : byte
{
    /// <summary>仅在常规织入窗口内提交。</summary>
    Standard = 0,
    /// <summary>允许姿态、挑衅、减伤等能力技在 GCD 空闲或 forced 抢插时提交。</summary>
    AllowIdle = 1,
    /// <summary>同时允许 GCD 空闲、forced 抢插与无织入槽的 GCD 尾段排队窗口提前提交（如星灵移位）。</summary>
    AllowGcdTail = 2
}

/// <summary>提交动作的意图值。</summary>
public readonly record struct ActionIntent(
    // 动作声明键。
    ActionCatalogKey ActionKey,
    // 动作种类。
    ActionKind Kind,
    // 提交槽位。
    ActionLane Lane,
    // 目标。
    ActionTarget Target,
    // 插槽时机（默认有位置就放）。
    WeaveTiming Weave = WeaveTiming.Asap,
    // 绝对截止毫秒；null 表示无硬截止。
    long? DeadlineMs = null,
    // 提交前是否先把本 GCD 周期剩余窗口关掉（本周期不再出任何动作，等 GCD 转好再放；plan 的 GCD 步骤用）。
    bool HoldGcdCycle = false,
    // 意图来源标识（诊断用）。
    string Source = "",
    // 确认策略（默认等待服务器回包）。
    ConfirmPolicy ConfirmPolicy = ConfirmPolicy.AwaitServer,
    // 允许在开怪倒计时最后 [0, CombatScheduler.PrePullLeadMs) 窗口内提交（默认 false，防止提前开怪）。
    bool PrePull = false)
{
    /// <summary>迷宫小怪仇恨动作（含自身中心 AoE）。坦克自动拉怪独立于主动攻击开关；显式敌对目标按迷宫小怪规则准入。</summary>
    public bool DungeonTrash { get; init; }
    /// <summary>Allow a hostile target for an effect independent of damage, such as party healing.</summary>
    public bool AllowInvincibleTarget { get; init; }
    /// <summary>能力技在常规织入槽之外的提交策略（<see cref="OgcdWeavePolicy.AllowGcdTail"/> 隐含允许空闲提交）。</summary>
    public OgcdWeavePolicy OgcdWeavePolicy { get; init; }
    /// <summary>意图的触发来源分类；默认 <see cref="ExecutionOrigin.Routine"/>。</summary>
    public ExecutionOrigin Origin { get; init; }
}

/// <summary>Resolver 返回的决策值。</summary>
public readonly record struct ResolverResult(
    // 决策结果。
    ResolverOutcome Outcome,
    // Execute 时提交的意图。
    ActionIntent Intent,
    // PlanRequest 时提交的 plan 激活请求；其他结果为 default。
    PlanRequest PlanRequest = default)
{
    /// <summary>无决策，继续。</summary>
    public static ResolverResult NoDecision => new(ResolverOutcome.NoDecision, default);
    /// <summary>停止当前队列。</summary>
    public static ResolverResult StopLane => new(ResolverOutcome.StopLane, default);
    /// <summary>停止当前队列并跳过本帧。</summary>
    public static ResolverResult StopForFrame => new(ResolverOutcome.StopForFrame, default);
    /// <summary>提交一个动作意图。</summary>
    public static ResolverResult Execute(ActionIntent intent) => new(ResolverOutcome.Execute, intent);
    /// <summary>请求激活一个 plan；宿主按既有 RequestPlan 语义处理（Busy/UnknownPlan 结构化拒绝，激活后序列从下一帧接管）。</summary>
    public static ResolverResult RequestPlan(PlanRequest request) => new(ResolverOutcome.PlanRequest, default, request);
}

/// <summary>Resolver 声明；同一 lane 内按声明顺序调用。</summary>
public readonly record struct ResolverRegistration(
    // 诊断键（格式 "Lane:Name"）。
    string Key,
    // 所在队列。
    ResolverLane Lane);

/// <summary>执行窗口：GCD/插槽可用性的只读快照（事实 + 宿主派生）。</summary>
public readonly record struct ExecutionWindow(
    // ── 事实（宿主采样与策略常数）──
    // GCD 周期序号（宿主按 GCD 结束时刻的跳变检测递增，校准真实 GCD 边界）。
    long GcdCycle,
    // GCD 总时长毫秒。
    long? GcdDurationMs,
    // GCD 剩余毫秒。
    long? GcdRemainingMs,
    // GCD 排队窗口开启剩余毫秒。
    long? GcdQueueOpenMs,
    // 动画锁剩余毫秒。
    long? AnimationLockRemainingMs,
    // 估算延迟毫秒。
    long? EstimatedLatencyMs,
    // 安全余量毫秒（宿主策略）。
    long? SafetyMarginMs,
    // 每插动画锁预算毫秒（宿主策略：约 0.6s 可填充一个 oGCD）。
    long? WeaveLockBudgetMs,
    // ── 派生（宿主单点计算）──
    // 本 GCD 周期时间上放得下的插槽数（纯物理，与宿主策略上限无关）。
    int WeavesThatFit,
    // 本 GCD 周期的插槽上限（min(物理可容, 宿主策略上限)）。
    int AllowedWeaves,
    // 本 GCD 周期已确认插槽数（不跨周期累积）。
    int ConfirmedWeaveCount,
    // 本 GCD 周期已提交的插槽保留数（只算 oGCD 插槽，不含 GCD）。
    int SubmittedWeaveReservations,
    // 本 GCD 周期已提交的动作数（含 GCD 占位；作者做帧级去重用）。
    int SubmittedReservations,
    // 按宿主策略还剩几个插槽可插（min(物理, 策略上限) − 已确认 − 已提交）。
    int RemainingWeaveCapacity,
    // 本帧能否提交 GCD。
    bool CanSubmitGcd,
    // 本帧 oGCD 队列是否开放：动画锁已清零、没在读条、本帧还没出过 oGCD。只看队列事实，不看容量。
    bool OgcdQueueOpen,
    // 按宿主策略本帧能否插入一个能力技（队列开放且还有插槽容量）。
    bool CanSubmitOgcd,
    // 本 GCD 后半段是否已开（进入后本周期剩余插槽都按 Asap 处理）。
    bool SecondHalfOpen,
    // 本 GCD 周期是否已关闸：本周期不再提交任何动作，等下个周期。
    bool ClosedForCycle,
    // 预拉窗口剩余毫秒（倒计时进入 PrePullLeadMs 之内时非空），供显式声明 PrePull 的意图使用。
    long? PrePullOpenMs = null)
{
    /// <summary>GCD 空闲、无在途动作、没有服务器回包栅栏且没有倒计时限制时，可提交显式声明的能力技。</summary>
    public bool CanSubmitIdleOgcd => OgcdQueueOpen && !ClosedForCycle && !ServerAckPending && GcdRemainingMs == 0
        && SubmittedReservations == 0 && PrePullOpenMs is not > 0;
    /// <summary>当前是否处于开怪准备窗口。</summary>
    public bool PullWindowOpen { get; init; }
    /// <summary>是否有尚未收到服务器 ActionEffect 确认的在途动作栅栏阻塞新提交。</summary>
    public bool ServerAckPending { get; init; }
    /// <summary>客户端原生观测到的原始动画锁剩余毫秒（不含宿主预估叠加的待决动画锁）；未提供时为 null。</summary>
    public long? ObservedAnimationLockMs { get; init; }
}

// ─────────────────────────── 动作执行与结果 ───────────────────────────

/// <summary>动作尝试的状态机状态。</summary>
public enum ActionAttemptState : byte
{
    /// <summary>已提交等待确认。</summary>
    Submitted,
    /// <summary>已确认发生。</summary>
    Confirmed,
    /// <summary>被拒绝。</summary>
    Rejected,
    /// <summary>超时。</summary>
    TimedOut,
    /// <summary>被取消。</summary>
    Cancelled
}

/// <summary>提交尝试的唯一 id（宿主时钟 epoch + 递增序号）。</summary>
public readonly record struct AttemptId(
    // 宿主时钟 epoch。
    long Epoch,
    // epoch 内递增序号。
    long Sequence);

/// <summary>一次动作尝试的完整状态值。</summary>
public readonly record struct ActionAttempt(
    // 尝试 id。
    AttemptId Id,
    // 执行者 ObjectId。
    ulong ActorId,
    // 动作声明键。
    ActionCatalogKey ActionKey,
    // 动作种类。
    ActionKind ActionKind,
    // 实际动作 id。
    uint ActualId,
    // 提交槽位。
    ActionLane Lane,
    // 目标 ObjectId。
    ulong? TargetObjectId,
    // 提交时的事件序号。
    long SubmittedAfterEventSequence,
    // 截止毫秒。
    long DeadlineMs,
    // 当前状态。
    ActionAttemptState State,
    // 提交时所在的 GCD 周期（宿主周期跟踪器提供；weave 确认计数按周期统计）。
    long GcdCycle = 0,
    // 提交来源标识（诊断/日志定位用，来自 intent.Source）。
    string Source = "")
{
    /// <summary>提交时锁定的目标位置（地面/指定位置的动作用；ObjectId 目标为 null）。</summary>
    public Vector3? TargetLocationYalms { get; init; }

    /// <summary>提交时刻毫秒（帧时间轴），用于判定 GCD 预留在途时长。</summary>
    public long SubmittedAtMs { get; init; }

    /// <summary>该次尝试的确认策略。</summary>
    public ConfirmPolicy ConfirmPolicy { get; init; } = ConfirmPolicy.AwaitServer;

    /// <summary>是否已收到客户端分发确认（RequestAccepted）。</summary>
    public bool IsLocallyDispatched { get; init; }

    /// <summary>收到客户端分发确认的战斗毫秒时刻。</summary>
    public long LocallyDispatchedAtMs { get; init; }

    /// <summary>提交时冻结的预计咏唱时长（毫秒；0 表示瞬发动作）。</summary>
    public long ExpectedCastTimeMs { get; init; }

    /// <summary>该次尝试的触发来源分类；默认 <see cref="ExecutionOrigin.Routine"/>。</summary>
    public ExecutionOrigin Origin { get; init; }
}

/// <summary>动作执行错误码。</summary>
public enum ErrorCode : byte
{
    /// <summary>无错误。</summary>
    None,
    /// <summary>目标缺失。</summary>
    TargetMissing,
    /// <summary>目标不可用。</summary>
    TargetUnavailable,
    /// <summary>来源不可用。</summary>
    SourceUnavailable,
    /// <summary>目标非法。</summary>
    InvalidTarget,
    /// <summary>几何参数非法。</summary>
    GeometryInvalid,
    /// <summary>超出射程。</summary>
    OutOfRange,
    /// <summary>视线被阻挡。</summary>
    LineOfSightBlocked,
    /// <summary>动作不可用。</summary>
    ActionUnavailable,
    /// <summary>道具不可用（背包里没有，或者道具正在复唱）。</summary>
    ItemUnavailable,
    /// <summary>窗口不可用。</summary>
    WindowUnavailable,
    /// <summary>截止过期。</summary>
    DeadlineExpired,
    /// <summary>会话过期。</summary>
    StaleSession,
    /// <summary>能力被拒绝。</summary>
    CapabilityDenied,
    /// <summary>未配置。</summary>
    NotConfigured,
    /// <summary>未发布。</summary>
    NotPublished,
    /// <summary>未知错误。</summary>
    Unknown,
    /// <summary>回调故障（宿主兜底）。</summary>
    CallbackFault,
    /// <summary>请求未被接受。</summary>
    RequestNotAccepted,
    /// <summary>框架当前禁止爆发。</summary>
    BurstDisabled,
    /// <summary>框架当前禁止AoE。</summary>
    AoeDisabled,
    /// <summary>目标受宿主行尸走肉保护，自动直接单奶/治疗触发型动作被拦截。</summary>
    LivingDeadProtected
}

/// <summary>动作执行提交结果。</summary>
public readonly record struct ActionExecutionResult(
    // 是否成功提交。
    bool Succeeded,
    // 错误码；成功为 None。
    ErrorCode ErrorCode,
    // 提交后签发的尝试 id；失败为 null。
    AttemptId? AttemptId)
{
    /// <summary>构造错误结果。</summary>
    public static ActionExecutionResult Error(ErrorCode code) => new(false, code, null);
    /// <summary>构造成功结果。</summary>
    public static ActionExecutionResult Submitted(AttemptId id) => new(true, ErrorCode.None, id);
}
