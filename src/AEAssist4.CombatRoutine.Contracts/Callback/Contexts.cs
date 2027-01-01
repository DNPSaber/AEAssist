using System.Collections.ObjectModel;
using System.Numerics;

namespace AEAssist4.CombatRoutine.Contracts;
/// <summary>
/// 宿主提供的命名值读写面：ACR 用 <c>Rotation.Facts</c> 声明的事实，与时间轴自己的变量，
/// 合成一张按名字查的表。作者不实现它，只通过回调上下文使用。
/// </summary>
public interface INamedValueSink
{
    /// <summary>写入一条命名事实。名字没声明过或种类不符时由实现抛设置读取异常（与读设置同一种错误口径）。</summary>
    void SetFact(string name, SettingValue value);
    /// <summary>按名字读当前值；没有这个名字时返回 false。</summary>
    bool TryGet(string name, out SettingValue value);
}

/// <summary>回调期只读上下文基面；仅在当前 callback 内有效。</summary>
public interface ICallbackContext
{
    /// <summary>当前执行 epoch。</summary>
    long ExecutionEpoch { get; }
    /// <summary>当前回调调用身份。</summary>
    InvocationIdentity Invocation { get; }
    /// <summary>按 key 取本帧的设置值；该 key 未声明时返回 false（作者请使用 ReadBool/ReadInt 等扩展方法）。</summary>
    bool TryGetSetting(string key, out SettingValue value);

    /// <summary>
    /// 写入一条在 <c>Rotation.Facts</c> 声明过的命名事实（未声明或类型不符时抛异常）；写入值在下一帧对时间轴可见。
    /// </summary>
    void SetFact(string name, SettingValue value) { }
    /// <summary>若当前上下文已挂载命名值面则写入命名事实并返回 <c>true</c>；未挂载（如最小单测上下文）时静默返回 <c>false</c>。</summary>
    bool TrySetFact(string name, SettingValue value) => false;
    /// <summary>读当前的命名值：本 rotation 声明的事实，或时间轴变量。没有时返回 false。</summary>
    bool TryGetValue(string name, out SettingValue value) { value = default; return false; }

    /// <summary>向宿主位移租约通道发布或刷新当前 ACR 的位移租约（未挂载时为空操作）。</summary>
    void PublishMobilityLease(in MobilityLease lease) { }
    /// <summary>清除当前 ACR 发布的位移租约（未挂载时为空操作）。</summary>
    void ClearMobilityLease() { }
}

/// <summary>仅在 resolver 当前调用内有效的上下文。</summary>
public interface IResolverContext : ICallbackContext
{
}
/// <summary>仅在 plan 当前调用内有效的上下文。</summary>
public interface IPlanContext : ICallbackContext
{
    /// <summary>本次 plan 激活的唯一 ID。</summary>
    ActivationId ActivationId { get; }
    /// <summary>当前步骤键。</summary>
    string StepKey { get; }
    /// <summary>上一调用结果。</summary>
    PlanPreviousOutcome PreviousOutcome { get; }
    /// <summary>当前重试次数。</summary>
    int RetryCount { get; }
}
/// <summary>仅在 named command 当前调用内有效的上下文。</summary>
public interface INamedCommandContext : ICallbackContext
{
    /// <summary>调用方传入的命名参数字典（无参数时为空字典）。</summary>
    IReadOnlyDictionary<string, TimelineValue> Arguments { get; }
    /// <summary>按参数名读取调用方传入的 <see cref="TimelineValue"/>。</summary>
    bool TryGetArgument(string name, out TimelineValue value);
}
/// <summary>仅在 lifecycle 当前调用内有效的上下文。</summary>
public interface ILifecycleContext : ICallbackContext
{
}
/// <summary>仅在 execution-event 当前调用内有效的上下文。</summary>
public interface IExecutionEventContext : ICallbackContext
{
}

/// <summary>仅在 resolver 当前调用内有效的上下文。</summary>
public sealed class ResolverContext : CallbackContext, IResolverContext
{
    public ResolverContext(long epoch, InvocationIdentity invocation, IReadOnlyDictionary<string, SettingValue>? values = null, INamedValueSink? named = null)
        : base(epoch, invocation, values, named) { }

    internal ResolverContext() { }
}
/// <summary>仅在 plan 当前调用内有效的上下文。</summary>
public sealed class PlanContext : CallbackContext, IPlanContext
{
    public PlanContext(long epoch, InvocationIdentity invocation, ActivationId activationId, string stepKey, PlanPreviousOutcome previousOutcome, int retryCount, IReadOnlyDictionary<string, SettingValue>? values = null, INamedValueSink? named = null)
        : base(epoch, invocation, values, named)
    {
        ActivationId = activationId;
        StepKey = stepKey;
        PreviousOutcome = previousOutcome;
        RetryCount = retryCount;
    }

    internal PlanContext() => StepKey = string.Empty;

    public ActivationId ActivationId { get; private set; }
    public string StepKey { get; private set; }
    public PlanPreviousOutcome PreviousOutcome { get; private set; }
    public int RetryCount { get; private set; }

    internal bool TryRentPlan(
        long epoch,
        InvocationIdentity invocation,
        ActivationId activationId,
        string stepKey,
        PlanPreviousOutcome previousOutcome,
        int retryCount,
        IReadOnlyDictionary<string, SettingValue>? values,
        INamedValueSink? named,
        IMobilityLeaseSink? mobilityLeaseSink = null)
    {
        if (!TryRentBase(epoch, invocation, values, named, mobilityLeaseSink))
            return false;
        ActivationId = activationId;
        StepKey = stepKey;
        PreviousOutcome = previousOutcome;
        RetryCount = retryCount;
        return true;
    }

    internal override void Release()
    {
        ActivationId = default;
        StepKey = string.Empty;
        PreviousOutcome = default;
        RetryCount = 0;
        base.Release();
    }
}
/// <summary>仅在 named command 当前调用内有效的上下文。</summary>
public sealed class NamedCommandContext : CallbackContext, INamedCommandContext
{
    private static readonly IReadOnlyDictionary<string, TimelineValue> EmptyArguments =
        ReadOnlyDictionary<string, TimelineValue>.Empty;

    public NamedCommandContext(
        long epoch,
        InvocationIdentity invocation,
        IReadOnlyDictionary<string, SettingValue>? values = null,
        INamedValueSink? named = null,
        IReadOnlyDictionary<string, TimelineValue>? arguments = null)
        : base(epoch, invocation, values, named)
    {
        Arguments = arguments ?? EmptyArguments;
    }

    internal NamedCommandContext() => Arguments = EmptyArguments;

    /// <inheritdoc />
    public IReadOnlyDictionary<string, TimelineValue> Arguments { get; private set; }

    /// <inheritdoc />
    public bool TryGetArgument(string name, out TimelineValue value)
    {
        if (!string.IsNullOrEmpty(name) && Arguments.TryGetValue(name, out value))
            return true;
        value = default;
        return false;
    }

    internal bool TryRentCommand(
        long epoch,
        InvocationIdentity invocation,
        IReadOnlyDictionary<string, SettingValue>? values,
        INamedValueSink? named,
        IReadOnlyDictionary<string, TimelineValue>? arguments,
        IMobilityLeaseSink? mobilityLeaseSink = null)
    {
        if (!TryRentBase(epoch, invocation, values, named, mobilityLeaseSink))
            return false;
        Arguments = arguments ?? EmptyArguments;
        return true;
    }

    internal override void Release()
    {
        Arguments = EmptyArguments;
        base.Release();
    }
}
/// <summary>仅在 lifecycle 当前调用内有效的上下文。</summary>
public sealed class LifecycleContext : CallbackContext, ILifecycleContext
{
    public LifecycleContext(long epoch, InvocationIdentity invocation, IReadOnlyDictionary<string, SettingValue>? values = null, INamedValueSink? named = null)
        : base(epoch, invocation, values, named) { }

    internal LifecycleContext() { }
}
/// <summary>仅在 execution-event 当前调用内有效的上下文。</summary>
public sealed class ExecutionEventContext : CallbackContext, IExecutionEventContext
{
    public ExecutionEventContext(long epoch, InvocationIdentity invocation, IReadOnlyDictionary<string, SettingValue>? values = null, INamedValueSink? named = null)
        : base(epoch, invocation, values, named) { }

    internal ExecutionEventContext() { }
}
/// <summary>调用期上下文；仅在当前 callback 内有效，由受信任约定保证（宿主在一次 callback 后不再使用）。</summary>
public abstract class CallbackContext : ICallbackContext
{
    private IReadOnlyDictionary<string, SettingValue>? _values;
    private INamedValueSink? _named;
    private IMobilityLeaseSink? _mobilityLeaseSink;
    private bool _inUse;

    internal CallbackContext() { }
    internal CallbackContext(long epoch, InvocationIdentity invocation, IReadOnlyDictionary<string, SettingValue>? values, INamedValueSink? named = null, IMobilityLeaseSink? mobilityLeaseSink = null) { ExecutionEpoch = epoch; Invocation = invocation; _values = values; _named = named; _mobilityLeaseSink = mobilityLeaseSink; }
    public long ExecutionEpoch { get; private set; }
    public InvocationIdentity Invocation { get; private set; }

    internal bool TryRentBase(long epoch, InvocationIdentity invocation, IReadOnlyDictionary<string, SettingValue>? values, INamedValueSink? named, IMobilityLeaseSink? mobilityLeaseSink = null)
    {
        if (_inUse)
            return false;
        _inUse = true;
        ExecutionEpoch = epoch;
        Invocation = invocation;
        _values = values;
        _named = named;
        _mobilityLeaseSink = mobilityLeaseSink;
        return true;
    }

    internal virtual void Release()
    {
        ExecutionEpoch = 0;
        Invocation = default;
        _values = null;
        _named = null;
        _mobilityLeaseSink = null;
        _inUse = false;
    }

    /// <summary>向宿主位移租约通道发布或刷新当前 ACR 的位移租约（未挂载时为空操作）。</summary>
    public void PublishMobilityLease(in MobilityLease lease) => _mobilityLeaseSink?.PublishMobilityLease(in lease);

    /// <summary>清除当前 ACR 发布的位移租约（未挂载时为空操作）。</summary>
    public void ClearMobilityLease() => _mobilityLeaseSink?.ClearMobilityLease();

    internal void SetMobilityLeaseSink(IMobilityLeaseSink? mobilityLeaseSink) => _mobilityLeaseSink = mobilityLeaseSink;

    public bool TryGetSetting(string key, out SettingValue value)
    {
        if (_values is not null && _values.TryGetValue(key, out value))
            return true;
        value = default;
        return false;
    }
    public void SetFact(string name, SettingValue value)
    {
        // 未绑定命名值面（测试/最小上下文）时显式抛异常。
        if (_named is null)
            throw new InvalidOperationException("This callback context has no named-value sink.");
        _named.SetFact(name, value);
    }
    /// <summary>若当前上下文已挂载命名值面则写入命名事实并返回 <c>true</c>；未挂载时静默返回 <c>false</c>。</summary>
    public bool TrySetFact(string name, SettingValue value)
    {
        if (_named is null)
            return false;
        _named.SetFact(name, value);
        return true;
    }
    public bool TryGetValue(string name, out SettingValue value)
    {
        if (_named is not null)
            return _named.TryGet(name, out value);
        value = default;
        return false;
    }
}

/// <summary>Resolver 的固定回调签名。</summary>
public delegate ResolverResult ResolverCallback(ICombatFrame frame, IResolverContext context);
/// <summary>Plan step 的固定回调签名。</summary>
public delegate PlanStepResult PlanStepCallback(ICombatFrame frame, IPlanContext context);
/// <summary>Named command 的固定回调签名。</summary>
public delegate NamedCommandResult NamedCommandCallback(ICombatFrame frame, INamedCommandContext context);
/// <summary>生命周期通知的固定回调签名（进入/退出）：这两个时机没有帧，
/// 通知期的 <see cref="ICallbackContext.ExecutionEpoch"/> 固定为 0（帧内 epoch 只对 Update 有意义）。</summary>
public delegate void LifecycleNoticeCallback(ILifecycleContext context);
/// <summary>每帧更新回调的固定签名：只在已发布帧上调用，采样不连贯的帧宿主整体跳过、回调不执行。</summary>
public delegate void LifecycleUpdateCallback(ICombatFrame frame, ILifecycleContext context);
/// <summary>执行事件的固定回调签名。</summary>
public delegate void ExecutionEventCallback(ExecutionEvent executionEvent, ICombatFrame frame, IExecutionEventContext context);

/// <summary>
/// ACR 自定义 tab 的绘制上下文；提供按文本 ID 解析本地化文案的能力，以及受控的宿主全局战斗开关与副本模式双向同步门面，
/// 不暴露宿主服务、战斗帧或动作提交入口。
/// </summary>
public interface ICustomUiTabContext
{
    /// <summary>按文本 id 取当前语言的显示文案。词条不存在时原样返回 id（与宿主 i18n 的回退一致），不抛异常。</summary>
    string Resolve(string textId);
    /// <summary>带参数的文案：占位符写在词条值里（如 "歌曲：{0}"），按传入顺序代入。其余语义与单参重载一致。</summary>
    string Resolve(string textId, params object?[] args);
    /// <summary>宿主全局战斗开关与副本模式的受控双向同步门面；宿主未接入或最小测试上下文返回不可用实现。</summary>
    IHostCombatControls HostControls => UnavailableHostCombatControls.Instance;
    /// <summary>当前绘制内可用的宿主热键绑定与录制能力；旧上下文默认不可用。</summary>
    IHostHotkeyBindings HotkeyBindings => UnavailableHostHotkeyBindings.Instance;
    /// <summary>当前绘制内可用的宿主机制配置与状态；旧上下文默认不可用。</summary>
    IHostMechanicsControls MechanicsControls => UnavailableHostMechanicsControls.Instance;
}

/// <summary>ACR 自定义 ImGui tab。宿主在 rotation UI 窗口中渲染 Standard 页面之后，为每个声明的 tab 渲染独立页。Draw 中直接调用 ImGuiNET。</summary>
public interface ICustomUiTab
{
    /// <summary>tab 标题的 i18n key（完整命名空间，如 "acr.demo.bard.tab.debug"）。宿主通过 App.Loc(key) 获取本地化显示名。</summary>
    string TabNameKey { get; }
    /// <summary>在 ImGui 渲染阶段调用，ACR 在此直接调用 ImGuiNET.ImGui.* 绘制内容。只在 session 活跃且窗口可见时调用。
    /// context 只在本次调用内有效，不要跨帧保留。</summary>
    void Draw(ICustomUiTabContext context);
}

/// <summary>ACR 独立面板绘制上下文；继承 <see cref="ICustomUiTabContext"/> 的只读文案解析能力，并指示当前是否处于弹出窗口形态。</summary>
public interface IAcrPanelContext : ICustomUiTabContext
{
    /// <summary>当前面板是否已弹出为独立窗口。</summary>
    bool IsPoppedOut { get; }
}

/// <summary>ACR 声明的独立工具面板，可在内嵌页签与独立弹出窗口之间切换。</summary>
public interface IAcrStandalonePanel
{
    /// <summary>面板稳定键（同一 rotation 内唯一、非空白）。</summary>
    string PanelKey { get; }
    /// <summary>面板标题的 i18n key（非空白）。</summary>
    string TitleKey { get; }
    /// <summary>默认是否打开。</summary>
    bool DefaultOpen { get; }
    /// <summary>默认是否以独立浮窗弹出。</summary>
    bool DefaultPoppedOut { get; }
    /// <summary>在 ImGui 渲染阶段绘制面板内容；context 仅在当次调用内有效。</summary>
    void Draw(IAcrPanelContext context);
}
