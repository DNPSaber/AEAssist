using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine;

// 执行宿主每帧状态（调度窗口计算的输入）。
public readonly record struct ExecutionHostState(
    // 当前单调毫秒。
    long NowMs,
    // 玩家对象 id。
    ulong ActorId,
    // GCD 剩余毫秒。
    float GcdRemainingMs,
    // GCD 总时长毫秒。
    float GcdDurationMs,
    // 动画锁毫秒。
    float AnimationLockMs,
    // 是否咏唱中。
    bool IsCasting,
    // 策略插槽上限（只封顶，不参与物理可容计算）。
    int MaxWeaves = 2,
    // 网络延迟估算毫秒。
    float LatencyMs = 80,
    // 安全余量毫秒。
    float SafetyMarginMs = 100,
    // GCD 周期号（宿主周期跟踪器提供的真实周期）。
    long GcdCycle = 0,
    // 是否允许常规决策占第三插（宿主配置；plan 明确声明要第三插时不受此限）。
    bool AllowTripleWeave = false,
    // 每插动画锁预算毫秒（约 0.6s 可填充一个 oGCD）。
    float WeaveLockBudgetMs = 600,
    // GCD 自身后摇估计毫秒（后半窗口相位计算用）。
    float GcdAnimLockEstimateMs = 500)
{
    // 状态要求临时停手，覆盖整个执行窗口。
    public bool ActionsSuppressed { get; init; }
    // 机制正在走位或等待走位结束，只限制需要读条的动作。
    internal bool HoldCasts { get; init; }
    internal AttemptId? PendingCastEffect { get; init; }
    // 从当前副本帧预测的团伤命中时刻，使用帧单调毫秒。
    internal long? RaidwideAtMs { get; init; }
    // 死刑预测只提供时间，目标必须在当前帧另行确认。
    internal long? TankBusterAtMs { get; init; }
    // 允许新动作使用的最大读条时长；空表示没有时限。
    internal long? MaxCastTimeMs { get; init; }
    // 仅由未知地面采样触发的读条限制（供手动热栏在角色站稳时放行）。
    internal bool IsTerrainOnlyCastLimit { get; init; }
    // 同源纯驻留上限毫秒（来自内置机制求解器 WorldHints.MaxStationaryMs）；null 表示未知/仅有旧保守上限。
    internal long? MaxStationaryMs { get; init; }
    // 外部硬上限毫秒（停手状态/强制断条等），仅已知纯驻留预算路径使用；null 表示无外部硬上限。
    internal long? ExternalMaxCastTimeMs { get; init; }
    // 预计起手等待毫秒（仅计一次）；未知时为 0。
    internal long StartDelayMs { get; init; }
    // 机制要求立即打断当前读条并阻止本帧起手新读条（如热病或凝视机制临近）。
    internal bool ForceCancelCast { get; init; }
    // 特殊机制（如热病）要求临近或生效期间全面停手并关闭自动攻击。
    internal bool SuppressActions { get; init; }
    // 外部插件经 AEAssist4.TriggerNoCasting 触发的定时停手。
    internal bool ExternalNoCasting { get; init; }
    // 复活起身无敌避险停手：持有「重生」（418）且站位危险或即将迎来 AoE 时暂缓出手。
    internal bool RaiseInvulnHold { get; init; }
    // 从当前副本帧预测的击退命中时刻，使用帧单调毫秒。
    internal long? KnockbackAtMs { get; init; }
    // 宿主设置已启用，且热栏请求可以交给当前 ACR。
    internal bool ManualActionsEnabled { get; init; }
    // 时间轴本轮请求抑制自动打断。
    internal bool HoldInterrupt { get; init; }
    // 本帧爆发禁用仅来自时间轴自动爆发暂缓（用户全局爆发开关仍为开启），显式 Forced 命令不受阻断。
    internal bool BurstHeldByTimeline { get; init; }
    // 世界提示提供的可驱散队员槽位位掩码（bit i 对应 1-based 小队槽位 i+1）。
    internal ulong CleansePartyMask { get; init; }
    // 世界提示提供的死刑目标槽位位掩码。
    internal ulong TankBusterPlayersMask { get; init; }
    // 方向禁区临近时阻止面向目标的敌对技能提交（规避凝视判定）。
    internal bool SuppressTargetFacingActions { get; init; }
    // 外部/机制方向约束下一次生效的剩余毫秒；与 StartDelayMs 联合拦截会落入凝视窗的排队 GCD。
    internal long? ForbiddenDirectionsNextInMs { get; init; }
    // 面向目标阻断是否来自机制层以外的显式来源（如宿主 FaceAwayController/外部背对）；为 true 时机制快照安全也不解除。
    internal bool ExternalSuppressTargetFacingActions { get; init; }
    // 本帧有效方向约束快照（多眼/反向/薄冰/强制移动/显式锁向/格挡/全局禁向），供候选预检与正式提交门同源使用。
    internal FacingConstraintSnapshot? FacingGate { get; init; }
}

// 目标锁定/验证后的提交单元（错误码 + 实际动作 id + 已解析目标）。
public readonly record struct FrozenSubmission(
    // 锁定/验证错误码。
    ContractErrorCode ErrorCode,
    // 实际动作 id。
    uint ActualId,
    // 已解析目标（锁定失败时为 null）。
    ResolvedActionTarget? Target)
{
    // 框架读条动作在读条结束后才可能收到服务器效果。
    internal long ExpectedCastTimeMs { get; init; }
}

// 动作执行宿主：锁定目标、提交前 live 校验、真正发起一次游戏动作请求。
public interface IActionExecutionHost
{
    FrozenSubmission Freeze(ActionIntent intent, CombatFrame frame);
    // 提交前的实时复核：目标还在不在、动作此刻能不能用、射程与视线。
    // **窗口不归它判**——那件事的唯一回答者是 `ExecutionWindowGates.Allows`（`CombatScheduler.Submit` 调它）。
    // 这里若也判一次、用更窄的策略上限，计划的第三插会先被放行、再被拒。
    ContractErrorCode ValidateLive(ActionIntent intent, uint actualId, ResolvedActionTarget target);
    // 队列选择阶段对自定义热键的纯只读预检：默认回退 ValidateLive，宿主服务显式覆写为无副作用实现。
    internal ContractErrorCode ValidateCustomHotkeyCandidate(PendingPriorityRequest candidate)
        => candidate.Frozen.Target is { } target
            ? ValidateLive(candidate.Intent, candidate.Frozen.ActualId, target)
            : ContractErrorCode.InvalidTarget;
    bool Request(ActionIntent intent, uint actualId, ResolvedActionTarget target);
    // Called only for accepted, journaled movements outside the mechanics queue.
    internal bool TrackSubmittedMovement(
        in CombatFrame frame, in ActionAttempt attempt, in ResolvedActionTarget target, IMobilityScheduleSource source) => false;
    // 候选正式解析前的可选只读射程/视线预览；实现不得写拒绝记忆、射程反馈、计数或任何游戏状态。
    // 未覆写或无法证明时返回 Unknown，交唯一正式校验判定。
    CandidateRangePreview PreviewCandidateRange(uint actualId, ResolvedActionTarget target) => CandidateRangePreview.Unknown;
    // 整批候选均被环境预检跳过且无备选可提交时，宿主可在批次结束后一次性发布只读接敌需求。
    // 仅用于走位/射程反馈，不得伪造失败请求、创建 attempt 或写拒绝记忆；默认忽略。
    void PublishCandidateEngageNeed(ulong targetObjectId, CandidateEngageNeedKind kind, long atMs) { }
}

// 候选只读预览的射程/视线结果；未知不得当拒绝理由消耗低优先级资源。
public enum CandidateRangePreview : byte
{
    // 未知或未提供预览信息。
    Unknown = 0,
    // 当前证据表明可达且视线正常。
    InRange = 1,
    // 当前证据明确超出射程。
    OutOfRange = 2,
    // 当前证据明确被视线阻挡。
    LineOfSightBlocked = 3
}

// 整批候选环境预检耗尽后宿主可一次性发布的只读接敌需求类型。
public enum CandidateEngageNeedKind : byte
{
    // 无接敌需求。
    None = 0,
    // 当前目标明确超距，需要只读接敌/走位。
    OutOfRange = 1,
    // 当前目标明确被视线阻挡。
    LineOfSightBlocked = 2
}

// 只供调度器为需保持技能身份的常规战斗动作提交和记录拒绝。
public interface IExactActionExecutionHost
{
    bool RequestExactAction(ActionIntent intent, uint actualId, ResolvedActionTarget target);
    void ReportExactActionIdChanged(ActionIntent intent, uint expectedId, uint observedId, ResolvedActionTarget target);
}

// 手动动作以热栏确认的目标为准，目标和资源许可由游戏实时复核。
internal interface IManualActionExecutionHost
{
    ContractErrorCode ValidateManualAction(ActionIntent intent, uint actualId, ResolvedActionTarget target);

    /// <summary>实时校验手动动作；<paramref name="allowOverwriteQueuedGcd"/> 为 true 时允许覆盖 ACR 预排队的原生 GCD 队列。</summary>
    ContractErrorCode ValidateManualAction(ActionIntent intent, uint actualId, ResolvedActionTarget target, bool allowOverwriteQueuedGcd)
        => ValidateManualAction(intent, actualId, target);
}
