using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;

namespace AEAssist4.CombatRoutine;

// delegate-first 回调的宿主侧适配器：在边界将异常隔离为托底值，不向调度器抛异常。
// 生命周期通知返回 LifecycleNoticeResult 以传递 Enter/Exit 异常；SettingAccessException 会置位 Faulted 短路后续回调
// （仅 selection 失败后的补偿 Exit 经 OnExitForFailedSelection 穿透一次）。
public sealed class PackageRotationProxy : IRotationCallbackHost
{
    private readonly PackageInvocationRegistry _registry;
    private readonly PackageSessionKey _sessionKey;
    private readonly PackageCallbackMap _callbacks;
    private readonly IReadOnlyList<ResolverRegistration> _resolverRegistrations;
    private readonly RotationFactStore _facts;
    private readonly FrameView _targetingFrame;
    private FrameRangeCheckCache _sharedRangeChecks;
    private IMobilityLeaseSink? _mobilityLeaseSink;
    private readonly ResolverContext _resolverContext = new();
    private readonly ResolverContext _mitigationContext = new();
    private readonly ResolverContext _aoeTargetingContext = new();
    private readonly NamedCommandContext _commandContext = new();
    private readonly PlanContext _planContext = new();
    private readonly LifecycleContext _updateContext = new();
    private readonly LifecycleContext _noticeContext = new();
    private readonly ExecutionEventContext _eventContext = new();
    private readonly Dictionary<string, InvocationIdentity> _resolverInvocations;
    private readonly Dictionary<string, InvocationIdentity> _commandInvocations;
    private readonly Dictionary<(string PlanKey, string StepKey), InvocationIdentity> _planStepInvocations;
    private readonly InvocationIdentity _mitigationInvocation;
    private readonly InvocationIdentity _tankBusterInvocation;
    private readonly InvocationIdentity _aoeTargetingInvocation;
    private readonly InvocationIdentity _updateInvocation;
    private readonly InvocationIdentity _eventInvocation;
    private readonly InvocationIdentity _enterInvocation;
    private readonly InvocationIdentity _exitInvocation;
    private readonly bool _supportsAnyBaseClass;
    private bool _faulted;
    private string? _faultDetail;

    public PackageRotationProxy(
        PackageInvocationRegistry registry,
        PackageSessionKey sessionKey,
        RotationMetadata metadata,
        PackageCallbackMap callbacks,
        RotationFactStore facts,
        IMemApiAction? actions = null,
        Action<ulong, long>? onLineOfSightBlocked = null,
        IMobilityLeaseSink? mobilityLeaseSink = null)
    {
        _registry = registry;
        _sessionKey = sessionKey;
        Metadata = metadata;
        _callbacks = callbacks;
        _resolverRegistrations = metadata.ResolverRegistrations;
        _facts = facts;
        _mobilityLeaseSink = mobilityLeaseSink;
        _sharedRangeChecks = new();
        _targetingFrame = new(actions, onLineOfSightBlocked, _sharedRangeChecks);

        _resolverInvocations = new(_resolverRegistrations.Count, StringComparer.Ordinal);
        for (var i = 0; i < _resolverRegistrations.Count; i++)
        {
            var key = _resolverRegistrations[i].Key;
            _resolverInvocations[key] = new(metadata.Identity, InvocationKind.Resolver, key);
        }

        _commandInvocations = new(metadata.Commands.Count, StringComparer.Ordinal);
        for (var i = 0; i < metadata.Commands.Count; i++)
        {
            var name = metadata.Commands[i].Name;
            _commandInvocations[name] = new(metadata.Identity, InvocationKind.NamedCommand, name);
        }

        var totalPlanSteps = 0;
        for (var i = 0; i < metadata.Plans.Count; i++)
            totalPlanSteps += metadata.Plans[i].Steps.Count;
        _planStepInvocations = new(totalPlanSteps);
        for (var p = 0; p < metadata.Plans.Count; p++)
        {
            var plan = metadata.Plans[p];
            for (var s = 0; s < plan.Steps.Count; s++)
            {
                var stepKey = plan.Steps[s].Key;
                _planStepInvocations[(plan.Key, stepKey)] = new(metadata.Identity, InvocationKind.PlanStep, $"{plan.Key}:{stepKey}");
            }
        }

        _mitigationInvocation = new(metadata.Identity, InvocationKind.Resolver, "mitigation");
        _tankBusterInvocation = new(metadata.Identity, InvocationKind.Resolver, "tank-buster-mitigation");
        _aoeTargetingInvocation = new(metadata.Identity, InvocationKind.Resolver, "aoe-targeting");
        _updateInvocation = new(metadata.Identity, InvocationKind.Update, "update");
        _eventInvocation = new(metadata.Identity, InvocationKind.ExecutionEvent, "execution-event");
        _enterInvocation = new(metadata.Identity, InvocationKind.Lifecycle, "Enter");
        _exitInvocation = new(metadata.Identity, InvocationKind.Lifecycle, "Exit");

        for (var i = 0; i < metadata.SupportedJobs.Count; i++)
        {
            if (JobBaseClassFacts.IsBaseClass(metadata.SupportedJobs[i]))
            {
                _supportsAnyBaseClass = true;
                break;
            }
        }
    }

    internal void AttachActions(IMemApiAction? actions, Action<ulong, long>? onLineOfSightBlocked = null, FrameRangeCheckCache? sharedRangeChecks = null)
    {
        if (sharedRangeChecks is not null)
            _sharedRangeChecks = sharedRangeChecks;
        _targetingFrame.SetActions(actions, onLineOfSightBlocked, _sharedRangeChecks);
    }

    internal void AttachMobilityLeaseSink(IMobilityLeaseSink? mobilityLeaseSink)
        => _mobilityLeaseSink = mobilityLeaseSink;

    public bool HasDeclaredSetting(string key)
        => !string.IsNullOrEmpty(key) && SettingsValues is { } settings && settings.ContainsKey(key);

    public byte? TryReadDesiredPositional()
    {
        if (Faulted || !_facts.TryGetFact("melee.desired_positional", out var value) || value.Kind != TimelineValueKind.Int64)
            return null;
        return value.Int64 is >= 0 and <= 3 ? (byte)value.Int64 : null;
    }

    public RotationMetadata Metadata { get; }
    public string Name => Metadata.Name;
    public string Author => Metadata.Author;
    public IReadOnlyList<JobId> SupportedJobs => Metadata.SupportedJobs;
    public int MinLevel => Metadata.MinLevel;
    public int MaxLevel => Metadata.MaxLevel;
    public string Kind => Metadata.Kind;
    public RotationContentKind ContentKind => Metadata.ContentKind;
    public IReadOnlyList<ResolverRegistration> ResolverRegistrations => _resolverRegistrations;
    public IReadOnlyList<PlanDefinition> Plans => Metadata.Plans;
    public IReadOnlyList<Command> NamedCommands => Metadata.Commands;
    public PackageSessionKey SessionKey => _sessionKey;
    public ActionCatalog ActionCatalog => Metadata.ActionCatalog;
    public IReadOnlyList<ICustomUiTab> CustomUiTabs => Metadata.CustomUiTabs;
    public IReadOnlyList<string> CustomUiTabKeys => _callbacks.CustomUiTabKeys;
    public IReadOnlyList<StandalonePanelDescriptor> StandalonePanels => _callbacks.StandalonePanels;
    public IReadOnlyList<RotationFactDeclaration> FactDeclarations => _facts.Declarations;
    public ITimelineFactSource? FactSource => _facts;
    public IReadOnlyDictionary<string, SettingValue>? SettingsValues { get; set; }
    public bool Faulted => Volatile.Read(ref _faulted);
    public string? FaultDetail => _faultDetail;

    public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch)
    {
        // delegate-first：按 resolverKey 查表找到该声明的 handler cell；未命中或回调失败一律 NoDecision。
        if (Faulted || !CanExecuteJob(frame.Player.JobId) || !_callbacks.Resolvers.TryGetValue(resolverKey, out var id))
            return ResolverResult.NoDecision;
        var invocation = _resolverInvocations.TryGetValue(resolverKey, out var cached)
            ? cached
            : Invocation(InvocationKind.Resolver, resolverKey);
        var rented = _resolverContext.TryRentBase(epoch, invocation, SettingsValues, _facts, _mobilityLeaseSink);
        ResolverContext context;
        if (rented)
        {
            context = _resolverContext;
        }
        else
        {
            context = new ResolverContext(epoch, invocation, SettingsValues, _facts);
            context.SetMobilityLeaseSink(_mobilityLeaseSink);
        }
        try
        {
            var state = (Frame: frame, Context: context);
            var result = _registry.Invoke(id, _sessionKey, PackageCallbackKind.Resolve, in state,
                static (callback, s) => ((ResolverCallback)callback)(s.Frame, s.Context));
            Observe(result);
            return result.Succeeded ? result.Value : ResolverResult.NoDecision;
        }
        finally
        {
            if (rented)
                _resolverContext.Release();
        }
    }

    public bool SupportsMitigation => !Faulted && _callbacks.Mitigation is not null;
    public bool SupportsTankBusterMitigation => !Faulted && _callbacks.TankBusterMitigation is not null;
    public bool IncludePartyTankBusterTargets => _callbacks.IncludePartyTankBusterTargets;
    public bool ManagesAutoTrueNorth => _callbacks.ManagesAutoTrueNorth;

    public MitigationAction? ResolveMitigation(ICombatFrame frame, MitigationRequest request, long epoch)
        => ResolveMitigation(frame, request, epoch, _callbacks.Mitigation, _mitigationInvocation);

    public MitigationAction? ResolveTankBusterMitigation(ICombatFrame frame, MitigationRequest request, long epoch)
        => ResolveMitigation(frame, request, epoch, _callbacks.TankBusterMitigation, _tankBusterInvocation);

    private MitigationAction? ResolveMitigation(ICombatFrame frame, MitigationRequest request, long epoch, CallbackId? callbackId, InvocationIdentity invocation)
    {
        if (Faulted || !CanExecuteJob(frame.Player.JobId) || callbackId is not { } id)
            return null;
        var rented = _mitigationContext.TryRentBase(epoch, invocation, SettingsValues, _facts, _mobilityLeaseSink);
        ResolverContext context;
        if (rented)
        {
            context = _mitigationContext;
        }
        else
        {
            context = new ResolverContext(epoch, invocation, SettingsValues, _facts);
            context.SetMobilityLeaseSink(_mobilityLeaseSink);
        }
        try
        {
            var state = (Frame: frame, Context: context, Request: request);
            var result = _registry.Invoke(id, _sessionKey, PackageCallbackKind.Mitigation, in state,
                static (callback, s) => ((MitigationCallback)callback)(s.Frame, s.Context, s.Request));
            Observe(result);
            return result.Succeeded ? result.Value : null;
        }
        finally
        {
            if (rented)
                _mitigationContext.Release();
        }
    }

    public AoeTargetingDecision SelectAoeTarget(in CombatFrame frame, AoeTargetingContext targets, long epoch)
    {
        if (Faulted || !CanExecuteJob(frame.Player.JobId) || _callbacks.AoeTargeting is not { } id)
            return default;
        _targetingFrame.Update(frame);
        var rented = _aoeTargetingContext.TryRentBase(epoch, _aoeTargetingInvocation, SettingsValues, _facts);
        var context = rented ? _aoeTargetingContext : new ResolverContext(epoch, _aoeTargetingInvocation, SettingsValues, _facts);
        try
        {
            var state = (Frame: (ICombatFrame)_targetingFrame, Context: context, Targets: targets);
            var result = _registry.Invoke(id, _sessionKey, PackageCallbackKind.AoeTargeting, in state,
                static (callback, s) => ((AoeTargetingCallback)callback)(s.Frame, s.Context, s.Targets));
            Observe(result);
            return result.Succeeded ? result.Value : default;
        }
        finally
        {
            if (rented)
                _aoeTargetingContext.Release();
            _targetingFrame.ClearFrameReferences();
        }
    }

    public NamedCommandResult InvokeNamedCommand(ICombatFrame frame, string commandName, long epoch)
        => InvokeNamedCommand(frame, commandName, epoch, null);

    public NamedCommandResult InvokeNamedCommand(ICombatFrame frame, string commandName, long epoch, IReadOnlyDictionary<string, TimelineValue>? arguments)
    {
        // 未命中表示无此 command；回调失败保守 Rejected。
        if (Faulted || !CanExecuteJob(frame.Player.JobId) || !_callbacks.Commands.TryGetValue(commandName, out var id))
            return NamedCommandResult.Rejected;
        var invocation = _commandInvocations.TryGetValue(commandName, out var cached)
            ? cached
            : Invocation(InvocationKind.NamedCommand, commandName);
        var rented = _commandContext.TryRentCommand(epoch, invocation, SettingsValues, _facts, arguments, _mobilityLeaseSink);
        NamedCommandContext context;
        if (rented)
        {
            context = _commandContext;
        }
        else
        {
            context = new NamedCommandContext(epoch, invocation, SettingsValues, _facts, arguments);
            context.SetMobilityLeaseSink(_mobilityLeaseSink);
        }
        try
        {
            var state = (Frame: frame, Context: context);
            var result = _registry.Invoke(id, _sessionKey, PackageCallbackKind.NamedCommand, in state,
                static (callback, s) => ((NamedCommandCallback)callback)(s.Frame, s.Context));
            Observe(result);
            return result.Succeeded ? result.Value : NamedCommandResult.Rejected;
        }
        finally
        {
            if (rented)
                _commandContext.Release();
        }
    }

    public PlanStepResult AdvancePlan(ICombatFrame frame, long epoch, PlanInvocation invocation)
    {
        // 未命中或回调失败视为 callback 故障 Abort。
        if (Faulted || !_callbacks.Plans.TryGetValue(invocation.PlanKey, out var id))
            return PlanStepResult.Abort(PlanAbortReason.CallbackFault);
        if (!CanExecuteJob(frame.Player.JobId))
            return PlanStepResult.Wait;
        var identity = _planStepInvocations.TryGetValue((invocation.PlanKey, invocation.StepKey), out var cached)
            ? cached
            : Invocation(InvocationKind.PlanStep, $"{invocation.PlanKey}:{invocation.StepKey}");
        var rented = _planContext.TryRentPlan(epoch, identity, invocation.ActivationId, invocation.StepKey, invocation.PreviousOutcome, invocation.RetryCount, SettingsValues, _facts, _mobilityLeaseSink);
        PlanContext context;
        if (rented)
        {
            context = _planContext;
        }
        else
        {
            context = new PlanContext(epoch, identity, invocation.ActivationId, invocation.StepKey, invocation.PreviousOutcome, invocation.RetryCount, SettingsValues, _facts);
            context.SetMobilityLeaseSink(_mobilityLeaseSink);
        }
        try
        {
            var state = (Frame: frame, Context: context);
            var result = _registry.Invoke(id, _sessionKey, PackageCallbackKind.PlanStep, in state,
                static (callback, s) => ((PlanStepCallback)callback)(s.Frame, s.Context));
            Observe(result);
            return result.Succeeded ? result.Value : PlanStepResult.Abort(PlanAbortReason.CallbackFault);
        }
        finally
        {
            if (rented)
                _planContext.Release();
        }
    }

    // Invocation key 须保持固定字面量（"Enter"/"Exit"/"update"），与诊断身份对齐。
    public LifecycleNoticeResult OnEnter() => InvokeNotice(_callbacks.Enter, PackageCallbackKind.Enter, _enterInvocation);
    public LifecycleNoticeResult OnExit() => InvokeNotice(_callbacks.Exit, PackageCallbackKind.Exit, _exitInvocation);
    // 补偿 Exit（selection 失败之后那次）穿透 faulted 短路，理由写在 `InvokeNotice` 与
    // `IRotationCallbackHost.OnExitForFailedSelection` 上；它是这条短路唯一的例外。
    public LifecycleNoticeResult OnExitForFailedSelection() => InvokeNotice(_callbacks.Exit, PackageCallbackKind.Exit, _exitInvocation, attemptEvenWhenFaulted: true);

    public void OnUpdate(ICombatFrame frame, long epoch)
    {
        if (Faulted || !CanExecuteJob(frame.Player.JobId) || _callbacks.Update is not { } updateId) return;
        var rented = _updateContext.TryRentBase(epoch, _updateInvocation, SettingsValues, _facts, _mobilityLeaseSink);
        LifecycleContext context;
        if (rented)
        {
            context = _updateContext;
        }
        else
        {
            context = new LifecycleContext(epoch, _updateInvocation, SettingsValues, _facts);
            context.SetMobilityLeaseSink(_mobilityLeaseSink);
        }
        try
        {
            var state = (Frame: frame, Context: context);
            var result = _registry.Invoke(updateId, _sessionKey, PackageCallbackKind.Update, in state, static (callback, s) =>
            {
                ((LifecycleUpdateCallback)callback)(s.Frame, s.Context);
                return 0;
            });
            Observe(result);
        }
        finally
        {
            if (rented)
                _updateContext.Release();
        }
        // 失败已被 registry 边界吞掉；Update 每帧继续尝试，不因异常停用。
    }

    public void OnExecutionEvent(ExecutionEvent executionEvent, ICombatFrame frame)
    {
        if (Faulted || !CanExecuteJob(frame.Player.JobId) || _callbacks.ExecutionEvent is not { } eventId) return;
        var epoch = executionEvent.AttemptId?.Epoch ?? 0;
        var rented = _eventContext.TryRentBase(epoch, _eventInvocation, SettingsValues, _facts);
        var context = rented ? _eventContext : new ExecutionEventContext(epoch, _eventInvocation, SettingsValues, _facts);
        try
        {
            var state = (Event: executionEvent, Frame: frame, Context: context);
            var result = _registry.Invoke(eventId, _sessionKey, PackageCallbackKind.ExecutionEvent, in state, static (callback, s) =>
            {
                ((ExecutionEventCallback)callback)(s.Event, s.Frame, s.Context);
                return 0;
            });
            Observe(result);
        }
        finally
        {
            if (rented)
                _eventContext.Release();
        }
    }

    public void DrawCustomUiTab(string tabNameKey, ICustomUiTabContext context)
    {
        if (Faulted || _callbacks.CustomUiTabs is null || !_callbacks.CustomUiTabs.TryGetValue(tabNameKey, out var id))
            return;
        var result = _registry.Invoke(id, _sessionKey, PackageCallbackKind.CustomUiTab, in context, static (callback, ctx) =>
        {
            ((Action<ICustomUiTabContext>)callback)(ctx);
            return 0;
        });
        Observe(result);
    }

    public void DrawStandalonePanel(string panelKey, IAcrPanelContext context)
    {
        if (Faulted || _callbacks.StandalonePanelCallbacks is null || !_callbacks.StandalonePanelCallbacks.TryGetValue(panelKey, out var id))
            return;
        var result = _registry.Invoke(id, _sessionKey, PackageCallbackKind.StandalonePanel, in context, static (callback, ctx) =>
        {
            ((Action<IAcrPanelContext>)callback)(ctx);
            return 0;
        });
        Observe(result);
    }

    public void Dispose() { }

    // 基础职业只执行显式声明该基础职业的 rotation；映射选中的特职 ACR 仅用于界面与偏好记忆。
    private bool CanExecuteJob(JobId? job)
    {
        if (job is not { } current || !JobBaseClassFacts.IsBaseClass(current))
            return true;
        if (!_supportsAnyBaseClass)
            return false;

        var supported = Metadata.SupportedJobs;
        for (var i = 0; i < supported.Count; i++)
        {
            if (supported[i] == current)
                return true;
        }

        return false;
    }

    // 设置读取出错的处理：把 rotation 标成故障并记一条 Error。只置位一次，避免每帧刷屏。
    private void Observe<T>(InvocationResult<T> result)
    {
        if (result.Reason != PackageResultReason.SettingFault || Interlocked.Exchange(ref _faulted, true))
            return;
        _mobilityLeaseSink?.ClearMobilityLease();
    // 异常原文直接从 InvocationResult.Fault 读取，不依赖诊断缓冲。
        _faultDetail = result.Fault is { } fault ? fault.Message : "SettingFault";
        CoreLogger.Error($"ACR {Metadata.Identity} failed to read a setting; the rotation is disabled until reload. {_faultDetail}");
    }

    // 通知期无帧内 epoch，ExecutionEpoch 固定为 0。
    private LifecycleNoticeResult InvokeNotice(CallbackId? id, PackageCallbackKind kind, InvocationIdentity invocation, bool attemptEvenWhenFaulted = false)
    {
        // 未声明回调或已 Faulted 短路时按成功返回（补偿 Exit 经 attemptEvenWhenFaulted 穿透一次，不清 _faulted）。
        if (id is not { } callbackId || (Faulted && !attemptEvenWhenFaulted))
            return LifecycleNoticeResult.Success;
        var rented = _noticeContext.TryRentBase(0, invocation, SettingsValues, _facts);
        var context = rented ? _noticeContext : new LifecycleContext(0, invocation, SettingsValues, _facts);
        try
        {
            var result = _registry.Invoke(callbackId, _sessionKey, kind, in context, static (callback, ctx) =>
            {
                ((LifecycleNoticeCallback)callback)(ctx);
                return 0;
            });
            Observe(result);
            return result.Succeeded ? LifecycleNoticeResult.Success : LifecycleNoticeResult.Faulted(DescribeFault(result));
        }
        finally
        {
            if (rented)
                _noticeContext.Release();
        }
    }

    // 失败详情："异常类型: 原文"。拿不到异常时（如 lease 被拒——那种情况根本没跑作者代码）退回原因枚举名。
    private static string DescribeFault<T>(InvocationResult<T> result) =>
        result.Fault is { } fault ? $"{fault.GetType().Name}: {fault.Message}" : result.Reason.ToString();

    private InvocationIdentity Invocation(InvocationKind kind, string key) => new(Metadata.Identity, kind, key);
}

/// <summary>
/// delegate-first 回调映射：每个 resolver key / command name / plan key 各有自己的 registry cell；
/// 三个生命周期时机各占一个 cell（作者没声明那个时机就是 null），execution-event 仍是单 cell。
/// 由 RotationManager.RegisterCallbacks 构造，PackageRotationProxy 消费。
/// </summary>
public sealed class PackageCallbackMap
{
    public CallbackId? AoeTargeting { get; init; }
    public CallbackId? Mitigation { get; init; }
    public CallbackId? TankBusterMitigation { get; init; }
    public bool IncludePartyTankBusterTargets { get; init; }
    public bool ManagesAutoTrueNorth { get; init; }
    public required Dictionary<string, CallbackId> Resolvers { get; init; }
    public required Dictionary<string, CallbackId> Commands { get; init; }
    public required Dictionary<string, CallbackId> Plans { get; init; }
    /// <summary>"进入"通知 cell；作者没声明 OnEnter 时为 null。</summary>
    public CallbackId? Enter { get; init; }
    /// <summary>"退出"通知 cell；作者没声明 OnExit 时为 null。它是关闭阶段唯一被放行的 cell。</summary>
    public CallbackId? Exit { get; init; }
    /// <summary>每帧更新 cell；作者没声明 OnUpdate 时为 null。</summary>
    public CallbackId? Update { get; init; }
    public CallbackId? ExecutionEvent { get; init; }
    /// <summary>自定义 UI 页签名称键（声明顺序；纯字符串，不持有包对象引用）。</summary>
    public IReadOnlyList<string> CustomUiTabKeys { get; init; } = [];
    /// <summary>自定义 UI 页签绘制 cell 映射。</summary>
    public Dictionary<string, CallbackId>? CustomUiTabs { get; init; }
    /// <summary>独立工具面板元数据（声明顺序；纯值与字符串，不持有包对象引用）。</summary>
    public IReadOnlyList<StandalonePanelDescriptor> StandalonePanels { get; init; } = [];
    /// <summary>独立工具面板绘制 cell 映射。</summary>
    public Dictionary<string, CallbackId>? StandalonePanelCallbacks { get; init; }
}
