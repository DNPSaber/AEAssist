using System.Diagnostics.CodeAnalysis;
using AEAssist4.Movement;

namespace AEAssist4.CombatRoutine;

/// <summary>本次框架 Update 内游戏动作请求的发起来源（只用于诊断与配额归属）。</summary>
public enum ActionRequestSource : byte
{
    /// <summary>P5 战斗执行提交（Plan/Resolver/Utility/暂停直发以外的常规路径）。</summary>
    Combat,
    /// <summary>P5 暂停或无 ACR 时的机关技/疾跑直发。</summary>
    CombatPausedDirect,
    /// <summary>P10 副本流程宏观疾跑。</summary>
    DutyFlowSprint,
    /// <summary>P10 副本流程消耗品端口。</summary>
    DutyFlowConsumable,
    /// <summary>其他宿主来源。</summary>
    Other
}

/// <summary>暂停/无 ACR 时同一 Update 内被授权的两项直发候选。</summary>
public enum PausedDirectKind : byte
{
    /// <summary>尚未选择。</summary>
    None,
    /// <summary>机关副本特殊技能。</summary>
    Mechanic,
    /// <summary>必要疾跑。</summary>
    Sprint
}

/// <summary>P5 本次 Update 成功发布后被 P11 读取的战斗运动发布槽（失败/跳帧时不可见）。</summary>
public readonly record struct CombatMovementPublication(
    bool IsValid,
    MicroMovementRequest MicroRequest,
    CombatPositioningRangeFeedback RangeFeedback,
    long SampledAtMs)
{
    /// <summary>无效发布槽。</summary>
    public static CombatMovementPublication Invalid => default;
}

/// <summary>P10 本次 Update 成功发布后被 P11 读取的副本流程与战斗锚点发布槽。</summary>
public readonly record struct DutyMovementPublication(
    bool IsValid,
    MacroMovementRequest MacroRequest,
    CombatPositioningDutyContext DutyContext)
{
    /// <summary>无效发布槽。</summary>
    public static DutyMovementPublication Invalid => default;
}

/// <summary>
/// 一次框架 Update 的作用域：单调序号、每次 Update 独立的动作请求配额、暂停直发选择、
/// 单次最终运动裁决标记，以及 P5/P10 向 P11 传递的发布槽。
/// 重入入口只返回现有作用域，不开启新配额；作用域关闭后残留发布槽对下一次 Update 不可见。
/// </summary>
public sealed class FrameworkUpdateScope : IDisposable
{
    // 框架线程单线程派发；测试类并行时按线程隔离，避免共享静态 Update 作用域互相污染。
    [SuppressMessage(
        "AEAssist4",
        "AEAS0011",
        Justification = "Per-framework-thread update scope; production dispatches on the single framework thread and parallel test classes need thread isolation.")]
    [ThreadStatic]
    private static FrameworkUpdateScope? _current;

    // 每线程复用一个作用域实例：每 Update 一次的 Enter/Release 不再分配堆对象（B14 性能专档 0 B/update）。
    // 仅当本线程没有活动作用域时才会被取出/放回；旧 lease 在 Release 后不得再读取其 Scope。
    [SuppressMessage(
        "AEAssist4",
        "AEAS0011",
        Justification = "Per-framework-thread cached update scope; production is single-threaded and parallel tests are isolated per thread.")]
    [ThreadStatic]
    private static FrameworkUpdateScope? _cached;

    private static long _nextSequence;

    private bool _closed;
    private bool _actionRequestAttempted;
    private ActionRequestSource _lastActionRequestSource;
    private PausedDirectKind _pausedDirectChoice;
    private bool _movementArbitrated;
    private CombatMovementPublication _combatMovement;
    private DutyMovementPublication _dutyMovement;

    private FrameworkUpdateScope(long sequence, bool isPipelineUpdate)
    {
        Reset(sequence, isPipelineUpdate);
    }

    // 复用前复位全部独占状态：序号/标志/暂停直发选择/运动裁决标记/P5、P10 发布槽；不触碰单调序号源。
    private void Reset(long sequence, bool isPipelineUpdate)
    {
        Sequence = sequence;
        IsPipelineUpdate = isPipelineUpdate;
        _closed = false;
        _actionRequestAttempted = false;
        ActionRequestAttempts = 0;
        _lastActionRequestSource = default;
        _pausedDirectChoice = PausedDirectKind.None;
        _movementArbitrated = false;
        _combatMovement = CombatMovementPublication.Invalid;
        _dutyMovement = DutyMovementPublication.Invalid;
    }

    private static FrameworkUpdateScope Rent(long sequence, bool isPipelineUpdate)
    {
        var scope = _cached ?? new FrameworkUpdateScope(sequence, isPipelineUpdate);
        _cached = null;
        scope.Reset(sequence, isPipelineUpdate);
        _current = scope;
        return scope;
    }

    /// <summary>当前线程正在执行的 Update 作用域；不在 Update 内时为 null。</summary>
    public static FrameworkUpdateScope? Current => _current;

    /// <summary>是否处于一次未被关闭的 Update 作用域内。</summary>
    public static bool IsActive => _current is { _closed: false };

    /// <summary>本次 Update 的单调序号（即使采样毫秒相同也递增）。</summary>
    public long Sequence { get; private set; }

    /// <summary>是否由框架派发入口（<c>App.RunUpdates</c>）或测试同一边界显式开启的完整管线 Update。</summary>
    public bool IsPipelineUpdate { get; private set; }

    /// <summary>本次 Update 是否已经尝试过游戏动作请求（无论成功、被拒还是抛错）。</summary>
    public bool ActionRequestAttempted => _actionRequestAttempted;

    /// <summary>本次 Update 第一次动作请求的来源。</summary>
    public ActionRequestSource LastActionRequestSource => _lastActionRequestSource;

    /// <summary>本次 Update 已尝试的动作请求次数（配额下恒为 0 或 1）。</summary>
    public int ActionRequestAttempts { get; private set; }

    /// <summary>本次 Update 暂停直发已选定的候选；未选择为 <see cref="PausedDirectKind.None"/>。</summary>
    public PausedDirectKind PausedDirectChoice => _pausedDirectChoice;

    /// <summary>本次 Update 是否已执行最终运动裁决。</summary>
    public bool MovementArbitrated => _movementArbitrated;

    /// <summary>上一次签发的 Update 序号（供测试确认单调递增）。</summary>
    public static long LastIssuedSequence => Interlocked.Read(ref _nextSequence);

    /// <summary>
    /// 进入一次 Update 作用域：已有活动作用域时返回非持有租约（重入不开启新配额、不替换发布槽）。
    /// </summary>
    public static UpdateScopeLease Enter()
    {
        if (_current is { _closed: false } active)
            return new UpdateScopeLease(active, owns: false);

        var created = Rent(Interlocked.Increment(ref _nextSequence), isPipelineUpdate: false);
        return new UpdateScopeLease(created, owns: true);
    }

    /// <summary>
    /// 由唯一框架派发入口尝试开启完整管线 Update；已有活动作用域时返回 false（重入直接返回）。
    /// </summary>
    public static bool TryEnterPipeline(out UpdateScopeLease lease)
    {
        if (_current is { _closed: false })
        {
            lease = default;
            return false;
        }

        var created = Rent(Interlocked.Increment(ref _nextSequence), isPipelineUpdate: true);
        lease = new UpdateScopeLease(created, owns: true);
        return true;
    }

    /// <summary>
    /// 在未处于 Update 时开启一个完整管线作用域（测试模拟同一框架边界）；已处于作用域时返回非持有租约。
    /// </summary>
    public static UpdateScopeLease EnterPipeline()
    {
        if (_current is { _closed: false } active)
            return new UpdateScopeLease(active, owns: false);

        var created = Rent(Interlocked.Increment(ref _nextSequence), isPipelineUpdate: true);
        return new UpdateScopeLease(created, owns: true);
    }

    /// <summary>本次 Update 是否允许尝试一次新的游戏动作请求；允许时立即占用配额，失败/异常都不返还。</summary>
    public bool TryReserveActionRequest(ActionRequestSource source)
    {
        if (_closed || _actionRequestAttempted)
            return false;

        _actionRequestAttempted = true;
        _lastActionRequestSource = source;
        ActionRequestAttempts++;
        return true;
    }

    /// <summary>在当前 Update 作用域内占用一次动作请求配额；无作用域时允许（独立调用自成一个 Update）。</summary>
    public static bool TryConsumeActionRequest(ActionRequestSource source)
        => _current is not { _closed: false } active || active.TryReserveActionRequest(source);

    /// <summary>本次 Update 是否仍可发起游戏动作请求（只读查询，不占配额）。</summary>
    public static bool CanRequestAction => _current is not { _closed: false } active || !active._actionRequestAttempted;

    /// <summary>
    /// 在两项暂停直发候选中做一次明确选择：硬截止更早者优先；硬截止相同优先机关技。
    /// 同一 Update 内首次选择后锁定，另一项无论结果如何都不得再发。
    /// </summary>
    public bool TrySelectPausedDirect(PausedDirectKind self, long selfDeadlineMs, PausedDirectKind other, long otherDeadlineMs)
    {
        if (_pausedDirectChoice == PausedDirectKind.None)
        {
            if (other == PausedDirectKind.None || self == other)
                _pausedDirectChoice = self;
            else if (selfDeadlineMs < otherDeadlineMs)
                _pausedDirectChoice = self;
            else if (otherDeadlineMs < selfDeadlineMs)
                _pausedDirectChoice = other;
            else
                _pausedDirectChoice = PausedDirectKind.Mechanic;
        }

        return _pausedDirectChoice == self;
    }

    /// <summary>在当前 Update 内进行一次暂停直发选择；无作用域时自成一个 Update。</summary>
    public static bool SelectPausedDirect(PausedDirectKind self, long selfDeadlineMs, PausedDirectKind other, long otherDeadlineMs)
    {
        var active = _current;
        if (active is null || active._closed)
        {
            // 无作用域（直接调用）时按单次 Update 即时裁决，不跨调用保留选择。
            if (other == PausedDirectKind.None || self == other)
                return true;
            if (selfDeadlineMs < otherDeadlineMs)
                return true;
            if (otherDeadlineMs < selfDeadlineMs)
                return false;
            return self == PausedDirectKind.Mechanic;
        }

        return active.TrySelectPausedDirect(self, selfDeadlineMs, other, otherDeadlineMs);
    }

    /// <summary>标记本次 Update 已执行最终运动裁决；重复调用返回 false。</summary>
    public bool TryBeginMovementArbitration()
    {
        if (_closed || _movementArbitrated)
            return false;

        _movementArbitrated = true;
        return true;
    }

    /// <summary>在当前 Update 内尝试取得唯一一次最终运动裁决权；无作用域时允许（独立调用自成一个 Update）。</summary>
    public static bool TryEnterMovementArbitration()
        => _current is not { _closed: false } active || active.TryBeginMovementArbitration();

    /// <summary>使本次 Update 的战斗运动发布槽失效（P5 开始写之前或失败时调用）。</summary>
    public void InvalidateCombatMovement() => _combatMovement = CombatMovementPublication.Invalid;

    /// <summary>使本次 Update 的副本流程/锚点发布槽失效（P10 开始写之前或失败时调用）。</summary>
    public void InvalidateDutyMovement() => _dutyMovement = DutyMovementPublication.Invalid;

    /// <summary>使本次 Update 的全部发布槽失效（框架派发隔离到服务异常时调用）。</summary>
    public void InvalidatePublications()
    {
        _combatMovement = CombatMovementPublication.Invalid;
        _dutyMovement = DutyMovementPublication.Invalid;
    }

    /// <summary>P5 成功写完本次战斗运动发布后标记发布槽有效。</summary>
    public void PublishCombatMovement(in MicroMovementRequest micro, in CombatPositioningRangeFeedback rangeFeedback, long sampledAtMs)
        => _combatMovement = new CombatMovementPublication(true, micro, rangeFeedback, sampledAtMs);

    /// <summary>P10 成功写完本次副本流程/锚点发布后标记发布槽有效。</summary>
    public void PublishDutyMovement(in MacroMovementRequest macro, in CombatPositioningDutyContext dutyContext)
        => _dutyMovement = new DutyMovementPublication(true, macro, dutyContext);

    /// <summary>读取本次 Update 的战斗运动发布槽；失败/跳帧/未执行时返回 false。</summary>
    public bool TryGetCombatMovement(out CombatMovementPublication publication)
    {
        publication = _combatMovement;
        return !_closed && publication.IsValid;
    }

    /// <summary>读取本次 Update 的副本流程发布槽；失败/未执行时返回 false。</summary>
    public bool TryGetDutyMovement(out DutyMovementPublication publication)
    {
        publication = _dutyMovement;
        return !_closed && publication.IsValid;
    }

    /// <summary>使当前作用域的全部发布槽失效（供框架派发异常隔离使用）。</summary>
    public static void InvalidateCurrentPublications() => _current?.InvalidatePublications();

    /// <summary>使当前作用域的战斗运动发布槽失效。</summary>
    public static void InvalidateCurrentCombatMovement() => _current?.InvalidateCombatMovement();

    /// <summary>使当前作用域的副本流程发布槽失效。</summary>
    public static void InvalidateCurrentDutyMovement() => _current?.InvalidateDutyMovement();

    /// <summary>关闭本作用域（仅持有者租约调用）。</summary>
    void IDisposable.Dispose() => Release(Sequence);

    internal bool IsClosedOrRotated(long expectedSequence) => _closed || Sequence != expectedSequence;

    internal void Release(long expectedSequence)
    {
        if (_closed || Sequence != expectedSequence)
            return;

        _closed = true;
        _combatMovement = CombatMovementPublication.Invalid;
        _dutyMovement = DutyMovementPublication.Invalid;
        if (ReferenceEquals(_current, this))
        {
            _current = null;
            _cached = this;
        }
    }
}

/// <summary>Update 作用域租约：栈绑定 <c>readonly ref struct</c> 防止装箱逃逸或跨 <c>await</c> 滞留；只有开启者释放时才关闭对应序号的作用域。</summary>
public readonly ref struct UpdateScopeLease : IDisposable
{
    private readonly FrameworkUpdateScope? _scope;
    private readonly long _sequence;
    private readonly bool _owns;

    internal UpdateScopeLease(FrameworkUpdateScope scope, bool owns)
    {
        _scope = scope;
        _sequence = scope.Sequence;
        _owns = owns;
    }

    /// <summary>租约对应作用域；默认值（重入被拒绝）或作用域已关闭/轮转时为 null。</summary>
    public FrameworkUpdateScope? Scope => _scope is { } scope && !scope.IsClosedOrRotated(_sequence) ? scope : null;

    /// <summary>作用域序号；默认租约为 0。</summary>
    public long Sequence => _sequence;

    /// <summary>当前租约是否持有作用域关闭权。</summary>
    public bool Owns => _owns;

    /// <summary>释放租约；非持有租约或已关闭/已轮转租约释放无副作用。</summary>
    public void Dispose()
    {
        if (_owns)
            _scope?.Release(_sequence);
    }
}
