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
    private readonly Dictionary<string, ResolverLane> _candidateLanes;
    private readonly Dictionary<string, InvocationIdentity> _candidateInvocations;
    private readonly InvocationIdentity _outlookInvocation;
    private readonly CandidateBuildState _candidateState = new();
    private readonly HashSet<string> _candidateInvalidLogged = new(StringComparer.Ordinal);
    private IEncounterForecastSource? _forecastSource;
    private readonly bool _outlookEnabled;
    private bool _outlookInvalidLogged;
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
        _outlookInvocation = new(metadata.Identity, InvocationKind.Outlook, "outlook");

        // 仅声明契约版本 3、且候选 build/accepted 两个回调都注册的普通 Gcd/Ogcd 键启用候选路径。
        // v1/v2 即使手工注入回调映射也不会被调用（宿主加载期已另行整目录拒绝此类声明）。
        _candidateLanes = new Dictionary<string, ResolverLane>(StringComparer.Ordinal);
        _candidateInvocations = new Dictionary<string, InvocationIdentity>(StringComparer.Ordinal);
        if (metadata.ContractVersion >= 3)
        {
            for (var index = 0; index < _resolverRegistrations.Count; index++)
            {
                var registration = _resolverRegistrations[index];
                if (registration.Lane is not (ResolverLane.Gcd or ResolverLane.Ogcd))
                    continue;
                if (!callbacks.CandidateBuilds.ContainsKey(registration.Key)
                    || !callbacks.CandidateAccepted.ContainsKey(registration.Key))
                    continue;
                _candidateLanes[registration.Key] = registration.Lane;
                _candidateInvocations[registration.Key] = new(metadata.Identity, InvocationKind.CandidateBuild, registration.Key);
            }
        }

        _outlookEnabled = metadata.ContractVersion >= 3 && callbacks.Outlook is not null;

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

    /// <summary>挂载只读预报/约束投影来源；未挂载或会话故障时保持 B04 默认未启用语义。</summary>
    internal void AttachForecastSource(IEncounterForecastSource? forecastSource)
        => _forecastSource = forecastSource;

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
    public int ContractVersion => Metadata.ContractVersion;
    public bool SupportsCandidates(string resolverKey) => !Faulted && _candidateLanes.ContainsKey(resolverKey);
    public bool SupportsOutlook => !Faulted && _outlookEnabled;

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

    // v3：候选构建会话代理。只调用附加的构建回调并返回按值拷贝的候选批次；
    // 回调期间不切目标、不提交动作、不写资源/租约/命名事实。写入器复用宿主预分配槽，
    // 返回前清空槽内可能含字符串/计划的引用，且批次非法时整批拒绝。
    public CandidateBuildResult BuildCandidates(ICombatFrame frame, string resolverKey, long epoch)
    {
        if (!_candidateLanes.TryGetValue(resolverKey, out var lane)
            || !_callbacks.CandidateBuilds.TryGetValue(resolverKey, out var buildId)
            || !_callbacks.CandidateAccepted.ContainsKey(resolverKey))
            return CandidateBuildResult.Unsupported;
        if (Faulted || !CanExecuteJob(frame.Player.JobId))
            return new(CandidateBuildOutcome.Rejected, default);

        var state = _candidateState;
        state.Frame = frame;
        state.View = CreateDecisionView(_candidateInvocations[resolverKey], epoch, frame);
        state.Catalog = Metadata.ActionCatalog;
        state.Lane = lane;
        state.Count = 0;
        state.Error = CandidateWriteError.None;
        state.ClearSlots();

        InvocationResult<int> invoked;
        try
        {
            invoked = _registry.Invoke(buildId, _sessionKey, PackageCallbackKind.CandidateBuild, state,
                static (callback, s) =>
                {
                    var writer = new CandidateWriter(s.Slots, s.Catalog, s.Lane);
                    ((CandidateBuildCallback)callback)(s.Frame!, in s.View, ref writer);
                    s.Count = writer.Count;
                    s.Error = writer.Error;
                    return 0;
                });
        }
        finally
        {
            // 异常路径也要断开帧/视图引用，避免宿主代理长期保留旧设置字典或旧帧对象。
            state.Frame = null;
            state.View = default;
            state.Catalog = ActionCatalog.Empty;
        }

        Observe(invoked);
        if (!invoked.Succeeded)
        {
            state.ClearSlots();
            return new(invoked.Reason == PackageResultReason.CallbackRejected ? CandidateBuildOutcome.Rejected : CandidateBuildOutcome.Faulted, default);
        }

        var error = state.Error;
        var count = state.Count;
        var batch = CandidateBatch.Empty;
        if (error == CandidateWriteError.None && count > 0)
        {
            batch = new CandidateBatch
            {
                Count = count,
                First = state.Slots[0],
                Second = count > 1 ? state.Slots[1] : default,
                Third = count > 2 ? state.Slots[2] : default
            };
        }

        // 无论是否拒绝，都在返回前清空预分配槽内全部引用。
        state.ClearSlots();
        state.Count = 0;
        state.Error = CandidateWriteError.None;
        if (error != CandidateWriteError.None)
        {
            RecordCandidateInvalid(resolverKey, error);
            return new(CandidateBuildOutcome.Invalid, default);
        }

        return count > 0
            ? new(CandidateBuildOutcome.Candidates, batch)
            : new(CandidateBuildOutcome.NoCandidates, default);
    }

    // v3：受理通知。仅在调度器确认游戏受理请求且已记账后调用一次；异常在边界隔离并返回 false。
    public bool NotifyCandidateAccepted(string resolverKey, in AcceptedCandidate accepted)
    {
        if (!_candidateLanes.ContainsKey(resolverKey)
            || !_callbacks.CandidateAccepted.TryGetValue(resolverKey, out var acceptedId))
            return false;
        if (Faulted)
            return false;
        var result = _registry.Invoke(acceptedId, _sessionKey, PackageCallbackKind.CandidateAccepted, in accepted,
            static (callback, candidate) =>
            {
                ((CandidateAcceptedCallback)callback)(in candidate);
                return 0;
            });
        Observe(result);
        return result.Succeeded;
    }

    // v3：纯前瞻会话代理。每次有效决策至多调用一次，返回按值拷贝的纯计划；不产生动作、不写状态。
    public OutlookInvocationResult InvokeOutlook(ICombatFrame frame, long epoch)
    {
        if (!_outlookEnabled || _callbacks.Outlook is not { } outlookId)
            return OutlookInvocationResult.Unsupported;
        if (Faulted || !CanExecuteJob(frame.Player.JobId))
            return new(OutlookInvocationOutcome.Rejected, default);

        var state = (Frame: frame, View: CreateDecisionView(_outlookInvocation, epoch, frame));
        var result = _registry.Invoke(outlookId, _sessionKey, PackageCallbackKind.Outlook, in state,
            static (callback, s) => ((OutlookCallback)callback)(s.Frame, in s.View));
        Observe(result);
        if (!result.Succeeded)
        {
            return new(result.Reason == PackageResultReason.CallbackRejected ? OutlookInvocationOutcome.Rejected : OutlookInvocationOutcome.Faulted, default);
        }

        var plan = result.Value;
        if (plan.IsEmpty)
            return new(OutlookInvocationOutcome.NoPlan, default);
        // 首版纯前瞻有效视界最长 500ms；越界或步骤数超限整份丢弃，不截断伪造可用计划。
        if (plan.HorizonMs is <= 0 or > OutlookPlan.MaxHorizonMs || plan.Gcd.Count > PlannedGcdPlan.MaxSteps)
        {
            RecordOutlookInvalid(plan);
            return new(OutlookInvocationOutcome.Invalid, default);
        }

        return new(OutlookInvocationOutcome.Plan, plan);
    }

    private DecisionView CreateDecisionView(InvocationIdentity invocation, long epoch, ICombatFrame frame)
    {
        // B07：由宿主会话投影填充只读预报/约束；未挂载来源或会话故障时保持 B04 默认未启用/未知语义。
        var forecast = default(EncounterForecastView);
        var constraints = default(ActionConstraintView);
        if (!Faulted && _forecastSource is { } source)
            source.ResolveDecisionForecast(frame, epoch, out forecast, out constraints);
        return new DecisionView
        {
            Forecast = forecast,
            Constraints = constraints,
            InvocationKey = invocation,
            ExecutionEpoch = epoch,
            SettingsRead = new DecisionSettingsRead(SettingsValues)
        };
    }

    private void RecordCandidateInvalid(string resolverKey, CandidateWriteError error)
    {
        _registry.RecordDiagnostic($"CandidateBatchRejected:{resolverKey}:{error}");
        if (_candidateInvalidLogged.Add($"{resolverKey}:{error}"))
            CoreLogger.Warning($"ACR {Metadata.Identity} candidate build for '{resolverKey}' was rejected as a whole: {error}.");
    }

    private void RecordOutlookInvalid(OutlookPlan plan)
    {
        _registry.RecordDiagnostic($"OutlookPlanRejected:Horizon={plan.HorizonMs}:Steps={plan.Gcd.Count}");
        if (_outlookInvalidLogged)
            return;
        _outlookInvalidLogged = true;
        CoreLogger.Warning($"ACR {Metadata.Identity} outlook plan was rejected: horizon {plan.HorizonMs}ms is outside (0, {OutlookPlan.MaxHorizonMs}] or step count {plan.Gcd.Count} exceeds {PlannedGcdPlan.MaxSteps}.");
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

    // 候选构建会话状态：代理持有的可复用缓冲区与调用上下文，不把 ref struct 放入泛型状态。
    private sealed class CandidateBuildState
    {
        public Candidate[] Slots { get; } = new Candidate[CandidateWriter.MaxCandidates];
        public ICombatFrame? Frame;
        public DecisionView View;
        public ActionCatalog Catalog = ActionCatalog.Empty;
        public ResolverLane Lane;
        public int Count;
        public CandidateWriteError Error;

        public void ClearSlots()
        {
            for (var index = 0; index < Slots.Length; index++)
                Slots[index] = default;
        }
    }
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
    /// <summary>v3 候选构建 cell 映射（resolver 键 → cell）；未注册为空。</summary>
    public Dictionary<string, CallbackId> CandidateBuilds { get; init; } = [];
    /// <summary>v3 候选受理 cell 映射（resolver 键 → cell）；未注册为空。</summary>
    public Dictionary<string, CallbackId> CandidateAccepted { get; init; } = [];
    /// <summary>v3 纯前瞻 cell；未声明为 null。</summary>
    public CallbackId? Outlook { get; init; }
}
