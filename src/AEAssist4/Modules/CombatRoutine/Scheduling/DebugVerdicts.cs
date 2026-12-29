using AEAssist4.CombatRoutine.Contracts;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;

namespace AEAssist4.CombatRoutine;

// 「最近一次裁决」的值类型族与寄存器本体。
// 零分配：每帧仅就地更新值类型与既有 key，按需投影为快照；时间戳统一由调用方传入帧时间。

// 一次成功的提交。
public readonly record struct SubmitVerdict(
    // 声明的动作 key。
    string ActionKey,
    // 实际提交给游戏的动作 id。
    uint ActualId,
    // 走的是哪条 lane（Gcd / Ogcd）：同一个动作在两条 lane 上的拒因不同。
    ActionLane Lane,
    // 意图来源。
    string Source,
    // 提交时的 GCD 周期号。
    long GcdCycle,
    // 提交时的 GCD 剩余毫秒。
    float GcdRemainingMs,
    // 发生时刻（帧时间轴）。
    long AtMs);

// 读条被打断或主动取消的归因类别。
public enum CastCancelReason : byte
{
    /// <summary>玩家移动导致读条被打断。</summary>
    Movement,
    /// <summary>非复活读条期间目标已死亡。</summary>
    TargetDead,
    /// <summary>复活读条期间目标已存活或已有待确认复活状态（148/1140）。</summary>
    DuplicateRaise,
    /// <summary>宿主自动硬读条复活期间队伍出现急救需求而主动断条。</summary>
    HealingEmergency,
    /// <summary>外部机制强断或停手抑制取消读条。</summary>
    MechanicForceCancelCast,
    /// <summary>手动取消或其他未知原因取消读条。</summary>
    ManualOrOther
}

// 最近一次读条被打断或取消的诊断记录。
public readonly record struct CastCancelVerdict(
    CastCancelReason Reason,
    uint ActionId,
    ulong TargetObjectId,
    long AtMs);

// 新读条被机制走位信号、强断读条提示、最长读条时限或断条防抖窗暂缓。
internal readonly record struct CastBlockVerdict(ActionCatalogKey ActionKey, uint? ActualId, long CastTimeMs,
    long? MaxCastTimeMs, bool Movement, long AtMs, bool ForceCancelCast = false, bool CastSettleHold = false);

// 最近一次提交的减伤及其触发依据，保留命中时刻与已确认的受击目标。
internal readonly record struct MitigationVerdict(ActionCatalogKey ActionKey, uint ActualId,
    IncomingMitigation Incoming, bool IsPreparation, long AtMs);

// 一次被拒的提交（覆盖 `Submit` 里六个静默失败分支）。
public readonly record struct SubmitFailureVerdict(
    // 拒因码：同一个 ActionKey 在不同失败分支上会拿到不同的码。
    ContractErrorCode Code,
    // 声明的动作 key。
    string ActionKey,
    // 走的是哪条 lane（Gcd / Ogcd）。
    ActionLane Lane,
    // 意图来源。
    string Source,
    // 当时的窗口读数：GCD lane 能不能提交。
    bool CanSubmitGcd,
    // 当时的窗口读数：oGCD lane 能不能提交。
    bool CanSubmitOgcd,
    // 当时的窗口读数：本 GCD 周期是否被关闸。
    bool ClosedForCycle,
    // 当时的窗口读数：GCD 剩余毫秒（窗口侧可为 null，表示那一刻读不到）。
    long? GcdRemainingMs,
    // 发生时刻（帧时间轴）。
    long AtMs);

// 一次 plan 状态变化。
public readonly record struct PlanTransitionVerdict(
    // plan key。
    string PlanKey,
    // 这次激活的序号（单调、不重用）。
    long ActivationId,
    // 变化后的状态。
    PlanState State,
    // 中止原因（未中止为 None）。
    PlanAbortReason Abort,
    // 取消原因（未取消为 None）。
    PlanCancellationReason Cancel,
    // 当时所在步骤的 key。
    string StepKey,
    // 当时所在步骤的下标。
    int StepIndex,
    // 该步骤已重试次数。
    int RetryCount,
    // 进展序号（只在非 Waited 的状态变化上 +1）。
    long Progress,
    // 发生时刻（帧时间轴）。
    long AtMs);

// plan 停住不动的两种形态：步骤回调一直给 Wait，或给出了意图但提交门没放行。
public readonly record struct PlanBlockVerdict(
    // plan key。
    string PlanKey,
    // 卡住的那一步；与 ActionKey 成对读——有 ActionKey 就是卡在提交门，没有就是步骤一直给 Wait。
    string StepKey,
    // 那一步想要的动作；窗口被挡时才有值。
    string ActionKey,
    // 发生时刻（帧时间轴）。
    long AtMs);

// 一次"本来能动、但没人给出意图"。
public readonly record struct NoDecisionVerdict(
    // 这个状态已经持续了多久。
    long ForMs,
    // 是规则自己叫停了本帧，还是压根没人给意图。后者才是"卡住"，前者是决策。
    bool Stopped,
    // 本帧给出决策的规则条数。
    int RulesDecided,
    // 本帧走过的规则条数。
    int RulesEvaluated,
    // 发生时刻（帧时间轴）。
    long AtMs);

// 一次被拒的优先级请求。
public readonly record struct RequestRejectedVerdict(
    // 请求来源 key。
    string SourceKey,
    // 请求的动作 key。
    string ActionKey,
    // 提交结果档位。
    PriorityRequestSubmitOutcome Outcome,
    // 拒绝原因。
    PriorityRequestReason Reason,
    // 发生时刻（帧时间轴）。
    long AtMs);

// 一次被接住的边界异常。**不存堆栈**——堆栈是日志的活（它前面还有一次完整输出的机会）。
public readonly record struct FaultVerdict(
    // 故障种类（resolver / lifecycle / plan callback / execution event）。
    string Kind,
    // 故障发生处的描述。
    string Detail,
    // 异常类型名。
    string ExceptionType,
    // 发生时刻（帧时间轴）。
    long AtMs);

// 全部裁决寄存器的一次性快照（null 表示未发生过）；公开快照类型，内部寄存器不对外暴露。
public sealed record DebugVerdictSnapshot(
    // 全局写入序号：任何寄存器被写就 +1。调用方靠它回答"我上次看过之后它变过没有"。
    long Sequence,
    // 最近一次写入的时刻。
    long AtMs,
    // 诊断门控是否开着。关着时下面全是空的，而这个布尔让"空"能自解释。
    bool DiagnosticsEnabled,
    // 已执行的帧数（单调）。配合 LastFrameAtMs，调用方两次轮询一比就知道帧循环有没有卡住。
    long FrameSequence,
    // 最近一帧的时间戳。
    long LastFrameAtMs,
    // 最近一次提交成功。
    SubmitVerdict? LastSubmitOk,
    // 最近一次提交被拒。
    SubmitFailureVerdict? LastSubmitFailure,
    // 最近一次 plan 状态变化。
    PlanTransitionVerdict? LastPlanTransition,
    // 最近一次 plan 等步骤回调。
    PlanBlockVerdict? LastPlanWait,
    // 最近一次 plan 被提交门挡住。
    PlanBlockVerdict? LastPlanWindowBlock,
    // 最近一次"没人给意图"。
    NoDecisionVerdict? LastNoDecision,
    // 最近一次优先级请求被拒。
    RequestRejectedVerdict? LastRequestRejected,
    // 最近一次边界异常。
    FaultVerdict? LastFault,
    // 提交成功次数。
    long SubmitOkCount,
    // 提交被拒次数。
    long SubmitFailureCount,
    // plan 中止次数。
    long PlanAbortCount)
{
    internal CastBlockVerdict? LastCastBlock { get; init; }
    internal MitigationVerdict? LastMitigation { get; init; }
    /// <summary>最近一次读条被打断或取消的归因。</summary>
    public CastCancelVerdict? LastCastCancel { get; init; }
}

// 裁决寄存器持有者：帧路径就地覆写字段，Capture 时分配快照；DiagnosticsEnabled 关闭时仅记帧心跳。
internal sealed class DebugVerdictRegisters(bool diagnosticsEnabled)
{
    private long _sequence;
    private CastBlockVerdict? _castBlock;
    private CastCancelVerdict? _castCancel;
    private MitigationVerdict? _mitigation;
    private long _atMs;
    private long _frameSequence;
    private long _lastFrameAtMs;
    private SubmitVerdict? _submitOk;
    private SubmitFailureVerdict? _submitFailure;
    private PlanTransitionVerdict? _planTransition;
    private PlanBlockVerdict? _planWait;
    private PlanBlockVerdict? _planWindowBlock;
    private NoDecisionVerdict? _noDecision;
    private RequestRejectedVerdict? _requestRejected;
    private FaultVerdict? _fault;
    private long _submitOkCount;
    private long _submitFailureCount;
    private long _planAbortCount;

    public FaultVerdict? LastFault => _fault;
    public SubmitFailureVerdict? LastSubmitFailure => _submitFailure;

    // 每帧一次：序号与时刻。**不进 `Sequence`**——帧本身不是"裁决"，让帧把它顶掉会让
    // "我上次看过之后有没有裁决"这个问题永远答"有"。
    public void NoteFrame(long sampledAtMs)
    {
        _frameSequence++;
        _lastFrameAtMs = sampledAtMs;
    }

    public void NoteSubmitOk(in ActionIntent intent, uint actualId, in ExecutionHostState state, long atMs)
    {
        _submitOk = new(intent.ActionKey.Value, actualId, intent.Lane, intent.Source, state.GcdCycle, state.GcdRemainingMs, atMs);
        _submitOkCount++;
        Advance(atMs);
    }

    public void NoteSubmitFailure(ContractErrorCode code, in ActionIntent intent, in ExecutionWindow window, long atMs)
    {
        _submitFailure = new(code, intent.ActionKey.Value, intent.Lane, intent.Source,
            window.CanSubmitGcd, window.CanSubmitOgcd, window.ClosedForCycle, window.GcdRemainingMs, atMs);
        _submitFailureCount++;
        Advance(atMs);
    }

    public void NoteCastBlock(ActionCatalogKey key, uint? actualId, long castTimeMs, long? maxCastTimeMs, bool movement, long atMs, bool forceCancelCast = false, bool castSettleHold = false)
    {
        _castBlock = new(key, actualId, castTimeMs, maxCastTimeMs, movement, atMs, forceCancelCast, castSettleHold);
        Advance(atMs);
    }

    public void NoteCastCancel(CastCancelReason reason, uint actionId, ulong targetObjectId, long atMs)
    {
        _castCancel = new(reason, actionId, targetObjectId, atMs);
        Advance(atMs);
    }

    public void NoteMitigation(ActionCatalogKey key, uint actualId, IncomingMitigation incoming, bool isPreparation, long atMs)
    {
        _mitigation = new(key, actualId, incoming, isPreparation, atMs);
        Advance(atMs);
    }

    public void NotePlanTransition(ActivePlan? plan, long atMs)
    {
        if (plan is null)
            return;

        _planTransition = new(plan.PlanKey, plan.ActivationId.Value, plan.State, plan.AbortReason, plan.CancellationReason,
            plan.StepKey, plan.StepIndex, plan.RetryCount, plan.ProgressSequence, atMs);
        if (plan.AbortReason != PlanAbortReason.None)
            _planAbortCount++;
        Advance(atMs);
    }

    public void NotePlanWait(string planKey, string stepKey, long atMs)
    {
        _planWait = new(planKey, stepKey, string.Empty, atMs);
        Advance(atMs);
    }

    public void NotePlanWindowBlock(string planKey, string stepKey, string actionKey, long atMs)
    {
        _planWindowBlock = new(planKey, stepKey, actionKey, atMs);
        Advance(atMs);
    }

    public void NoteNoDecision(long forMs, bool stopped, int rulesDecided, int rulesEvaluated, long atMs)
    {
        _noDecision = new(forMs, stopped, rulesDecided, rulesEvaluated, atMs);
        Advance(atMs);
    }

    public void NoteRequestRejected(string sourceKey, string actionKey, PriorityRequestSubmitOutcome outcome, PriorityRequestReason reason, long atMs)
    {
        _requestRejected = new(sourceKey, actionKey, outcome, reason, atMs);
        Advance(atMs);
    }

    public void NoteFault(string kind, string detail, string exceptionType, long atMs)
    {
        _fault = new(kind, detail, exceptionType, atMs);
        Advance(atMs);
    }

    public DebugVerdictSnapshot Capture() => new(
        _sequence, _atMs, diagnosticsEnabled, _frameSequence, _lastFrameAtMs,
        _submitOk, _submitFailure, _planTransition, _planWait, _planWindowBlock, _noDecision, _requestRejected, _fault,
        _submitOkCount, _submitFailureCount, _planAbortCount)
    {
        LastCastBlock = _castBlock,
        LastCastCancel = _castCancel,
        LastMitigation = _mitigation
    };

    private void Advance(long atMs)
    {
        _sequence++;
        _atMs = atMs;
    }
}
