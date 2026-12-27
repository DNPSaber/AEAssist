using AEAssist4.CombatRoutine.Contracts;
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
    // BMR 正在走位或等待走位结束，只限制需要读条的动作。
    internal bool HoldCasts { get; init; }
    internal AttemptId? PendingCastEffect { get; init; }
    // BMR 从当前副本帧预测的团伤命中时刻，使用帧单调毫秒。
    internal long? RaidwideAtMs { get; init; }
    // BMR 死刑预测只提供时间，目标必须在当前帧另行确认。
    internal long? TankBusterAtMs { get; init; }
    // BMR 允许新动作使用的最大读条时长；空表示没有时限。
    internal long? MaxCastTimeMs { get; init; }
    // BMR 要求立即打断当前读条并阻止本帧起手新读条（如热病或凝视机制临近）。
    internal bool ForceCancelCast { get; init; }
    // BMR 特殊机制（如热病）要求临近或生效期间全面停手并关闭自动攻击。
    internal bool SuppressActions { get; init; }
    // 外部插件（如 BMR）经 AEAssist4.TriggerNoCasting 触发的定时停手。
    internal bool ExternalNoCasting { get; init; }
    // BMR 从当前副本帧预测的击退命中时刻，使用帧单调毫秒。
    internal long? KnockbackAtMs { get; init; }
    // 宿主设置已启用，且热栏请求可以交给当前 ACR。
    internal bool ManualActionsEnabled { get; init; }
    // 时间轴本轮请求抑制自动打断。
    internal bool HoldInterrupt { get; init; }
    // 本帧爆发禁用仅来自时间轴自动爆发暂缓（用户全局爆发开关仍为开启），显式 Forced 命令不受阻断。
    internal bool BurstHeldByTimeline { get; init; }
    // BMR ShouldCleansePlayers 提供的队员槽位位掩码（bit i 对应 1-based 小队槽位 i+1）。
    internal ulong CleansePartyMask { get; init; }
    // BMR NextTankbusterDamagePlayers / PredictedDamagePlayers 提供的死刑目标槽位位掩码。
    internal ulong TankBusterPlayersMask { get; init; }
    // BMR ForbiddenDirectionsNextActivation 临近时阻止面向目标的敌对技能提交（规避凝视判定）。
    internal bool SuppressTargetFacingActions { get; init; }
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
}

// 只供调度器为需保持技能身份的自动 GCD 提交和记录拒绝。
internal interface IExactActionExecutionHost
{
    bool RequestExactAction(ActionIntent intent, uint actualId, ResolvedActionTarget target);
    void ReportExactActionIdChanged(ActionIntent intent, uint expectedId, uint observedId, ResolvedActionTarget target);
}

// 手动动作以热栏确认的目标为准，目标和资源许可由游戏实时复核。
internal interface IManualActionExecutionHost
{
    ContractErrorCode ValidateManualAction(ActionIntent intent, uint actualId, ResolvedActionTarget target);
}
