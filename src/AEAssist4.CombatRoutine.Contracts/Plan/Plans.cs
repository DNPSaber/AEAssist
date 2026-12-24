using System.Numerics;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>Plan 定义：作者声明 plan 的结构（键/类型/激活策略/步骤）并绑定步骤回调。</summary>
public sealed class PlanDefinition
{
    private IReadOnlyList<PlanStepDeclaration>? _steps;
    private PlanStepCallback? _callback;

    private PlanDefinition(string key, PlanKind kind, PlanActivationPolicy activationPolicy, long? deadlineMs)
    {
        Key = key;
        Kind = kind;
        ActivationPolicy = activationPolicy;
        DeadlineMs = deadlineMs;
    }

    /// <summary>稳定 plan key。</summary>
    public string Key { get; }

    /// <summary>Plan 类型。</summary>
    public PlanKind Kind { get; }

    /// <summary>激活策略。</summary>
    public PlanActivationPolicy ActivationPolicy { get; }

    /// <summary>整个 plan 的截止时间（毫秒），null 表示不限制。</summary>
    public long? DeadlineMs { get; }

    /// <summary>激活期间是否允许常规 resolver 填补步骤之间的空档。默认允许。</summary>
    public bool AllowResolverFallback { get; private set; } = true;

    /// <summary>由计划独占常规循环的出招机会，避免等待下一步时提前消耗预留技能。</summary>
    public PlanDefinition WithoutResolverFallback()
    {
        AllowResolverFallback = false;
        return this;
    }

    /// <summary>不可变 step 序列；在 freeze 时由宿主深拷贝。</summary>
    public IReadOnlyList<PlanStepDeclaration> Steps => _steps ?? [];

    /// <summary>本 plan 的 step 回调；freeze 时必须非空。</summary>
    public PlanStepCallback? Callback => _callback;

    /// <summary>创建 plan 定义（不含 step 与 callback，由链式 <see cref="WithSteps"/> 与 <see cref="WithCallback"/> 补全）。
    /// 步骤预算不在这里声明：它由宿主按动作种类给，作者不需要（也不能）调。</summary>
    public static PlanDefinition Create(string key, PlanKind kind, PlanActivationPolicy activationPolicy, long? deadlineMs = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (deadlineMs is < 0)
            throw new ArgumentOutOfRangeException(nameof(deadlineMs), deadlineMs, "Deadline must be non-negative.");
        return new(key, kind, activationPolicy, deadlineMs);
    }

    /// <summary>设置 step 序列；返回自身以支持链式调用。</summary>
    public PlanDefinition WithSteps(IEnumerable<PlanStepDeclaration> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        _steps = Array.AsReadOnly(steps.ToArray());
        return this;
    }

    /// <summary>绑定本 plan 的 step 回调；返回自身以支持链式调用。</summary>
    public PlanDefinition WithCallback(PlanStepCallback callback)
    {
        _callback = callback ?? throw new ArgumentNullException(nameof(callback));
        return this;
    }

    /// <summary>卸载时由宿主清空回调委托，确保 collectible ALC 可回收。</summary>
    internal void ClearCallback() => _callback = null;
}

// ─────────────────────────── 通用请求与执行事件 ───────────────────────────

/// <summary>通用（非战斗）动作种类：药水与物品走普通 catalog 条目
/// （药水把 CanonicalId 声明为 0，由宿主按用户配置解析物品 id）。</summary>
public enum UtilityKind : byte
{
    /// <summary>冲刺。</summary>
    Sprint
}

/// <summary>通用动作请求。</summary>
public readonly record struct UtilityRequest(
    // 动作种类。
    UtilityKind Kind,
    // 动作白名单键（作者设置中声明）。
    string AllowlistKey,
    // 请求来源标识。
    string Source);

/// <summary>执行事件种类（宿主在尝试/流程状态发生变化时通知作者）。</summary>
public enum ExecutionEventKind : byte
{
    /// <summary>动作尝试状态变化（提交→确认/拒绝/超时/取消）。</summary>
    AttemptTransition,
    /// <summary>plan 结束。</summary>
    PlanTerminal,
    /// <summary>命名请求结束。</summary>
    NamedRequestTerminal
}

/// <summary>执行事件值。</summary>
public readonly record struct ExecutionEvent(
    // 事件种类。
    ExecutionEventKind Kind,
    // 关联的尝试 id；非 AttemptTransition 为 null。
    AttemptId? AttemptId,
    // 变化后的尝试状态。
    ActionAttemptState? AttemptState,
    // 事件主体的键（plan 键 / 请求源键等）。
    string Key,
    // 错误码。
    ErrorCode ErrorCode);
