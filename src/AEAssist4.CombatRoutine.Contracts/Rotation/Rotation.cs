using System.Numerics;

namespace AEAssist4.CombatRoutine.Contracts;
/// <summary>循环定义的流式构建器；链式声明 resolver、command、plan 等能力后由宿主冻结。</summary>
public sealed class Rotation
{
    private readonly List<ResolverRegistration> _resolvers = [];
    private readonly Dictionary<string, ResolverCallback> _resolverHandlers = new(StringComparer.Ordinal);
    private readonly HashSet<(ResolverLane Lane, ResolverCallback Handler)> _resolverDuplicates = new();
    private readonly List<Command> _commands = [];
    private readonly Dictionary<string, NamedCommandCallback> _commandHandlers = new(StringComparer.Ordinal);
    private readonly HashSet<NamedCommandCallback> _commandDuplicates = new();
    private IReadOnlyList<PlanDefinition>? _plans;
    private RotationUi? _ui;
    private LifecycleNoticeCallback? _onEnter;
    private LifecycleNoticeCallback? _onExit;
    private LifecycleUpdateCallback? _onUpdate;
    private ExecutionEventCallback? _events;
    private AoeTargetingCallback? _aoeTargeting;
    private MitigationCallback? _mitigation;
    private MitigationCallback? _tankBusterMitigation;
    private bool _includePartyTankBusterTargets;
    private bool _managesAutoTrueNorth;
    private Action? _dispose;
    private ActionCatalog? _catalog;
    private IReadOnlyList<ICustomUiTab>? _customUiTabs;
    private IReadOnlyList<IAcrStandalonePanel>? _standalonePanels;
    private IReadOnlyList<RotationFactDeclaration>? _facts;
    private readonly List<CandidateDeclaration> _candidateDeclarations = [];
    private OutlookCallback? _outlook;
    private bool _outlookDeclared;
    private bool _frozen;

    private Rotation() { }

    /// <summary>创建空 rotation；至少要再链一个 <see cref="Resolver(ResolverLane, ResolverCallback)"/> 才合法。</summary>
    public static Rotation Create() => new();

    /// <summary>逐声明注册一个 resolver 及其 handler。同一 lane 内按声明顺序调用，无 numeric priority。同一 lane 内重复 handler 抛异常。诊断名从 handler.Method.Name 自动派生。</summary>
    public Rotation Resolver(ResolverLane lane, ResolverCallback handler)
    {
        EnsureMutable();
        if (!Enum.IsDefined(lane)) throw new ArgumentOutOfRangeException(nameof(lane), lane, "Invalid resolver lane.");
        ArgumentNullException.ThrowIfNull(handler);
        if (!_resolverDuplicates.Add((lane, handler))) throw new ArgumentException($"Duplicate resolver handler in lane {lane}.", nameof(handler));
        var ordinal = _resolvers.Count(r => r.Lane == lane);
        var name = DeriveDiagnosticName(handler.Method?.Name, $"#{ordinal}");
        var key = $"{lane}:{name}";
        if (!_resolverHandlers.TryAdd(key, handler)) throw new ArgumentException($"Duplicate resolver diagnostic name: {key}", nameof(handler));
        _resolvers.Add(new(key, lane));
        return this;
    }
    /// <summary>逐声明注册一个 resolver 及其 handler，并显式指定诊断名（如优先级规则表逐条注册）。诊断键为 "Lane:Name"；name 不得为空白或包含 ':'，同一 rotation 内 "Lane:Name" 唯一。同一 lane 内重复 handler 抛异常。</summary>
    public Rotation Resolver(ResolverLane lane, string name, ResolverCallback handler)
    {
        EnsureMutable();
        if (!Enum.IsDefined(lane)) throw new ArgumentOutOfRangeException(nameof(lane), lane, "Invalid resolver lane.");
        ArgumentNullException.ThrowIfNull(handler);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (name.Contains(':')) throw new ArgumentException($"Resolver name '{name}' must not contain ':'.", nameof(name));
        if (!_resolverDuplicates.Add((lane, handler))) throw new ArgumentException($"Duplicate resolver handler in lane {lane}.", nameof(handler));
        var key = $"{lane}:{name}";
        if (!_resolverHandlers.TryAdd(key, handler)) throw new ArgumentException($"Duplicate resolver diagnostic name: {key}", nameof(handler));
        _resolvers.Add(new(key, lane));
        return this;
    }

    /// <summary>
    /// v3：为同键已声明的普通 Gcd/Ogcd resolver 附加候选能力（键形如 "Gcd:Name"/"Ogcd:Name"）。
    /// 每键最多一次；悬空键、错误 lane、空回调、重复声明在 <see cref="Freeze"/> 时整批拒绝（抛 <see cref="InvalidOperationException"/>）。
    /// 未附加候选的旧键仍走原 handler；附加后是否走候选路径由宿主按声明版本与调度阶段决定。
    /// </summary>
    public Rotation WithCandidates(ResolverLane lane, string name, CandidateBuildCallback build, CandidateAcceptedCallback accepted)
    {
        EnsureMutable();
        _candidateDeclarations.Add(new(lane, name, build, accepted));
        return this;
    }

    /// <summary>
    /// v3：声明纯前瞻回调（每次有效决策至多调用一次，输出只读未来计划/偏好，不产生动作）。
    /// 仅允许配置一次；空回调在 <see cref="Freeze"/> 时拒绝。
    /// </summary>
    public Rotation WithOutlook(OutlookCallback callback)
    {
        EnsureMutable();
        if (_outlookDeclared) throw new InvalidOperationException("Outlook is already configured.");
        _outlookDeclared = true;
        _outlook = callback;
        return this;
    }

    /// <summary>逐声明注册一个 named command 及其 handler。重复 handler 抛异常。诊断名从 handler.Method.Name 自动派生。</summary>
    public Rotation Command(NamedCommandCallback handler) => Command(handler, null);

    /// <summary>逐声明注册一个 named command 及其 handler 与可选规格。重复 handler 抛异常。诊断名从 handler.Method.Name 自动派生。</summary>
    public Rotation Command(NamedCommandCallback handler, CommandSpec? spec)
    {
        EnsureMutable();
        ArgumentNullException.ThrowIfNull(handler);
        if (!_commandDuplicates.Add(handler)) throw new ArgumentException("Duplicate command handler.", nameof(handler));
        var name = DeriveDiagnosticName(handler.Method?.Name, $"command#{_commands.Count}");
        if (!_commandHandlers.TryAdd(name, handler)) throw new ArgumentException($"Duplicate command diagnostic name: {name}", nameof(handler));
        _commands.Add(new(name) { Spec = spec });
        return this;
    }

    /// <summary>逐声明注册一个显式命名的 named command 及其 handler（允许同一 handler 绑定到多个不同命令名）。</summary>
    public Rotation Command(string name, NamedCommandCallback handler) => Command(name, handler, null);

    /// <summary>逐声明注册一个显式命名的 named command 及其 handler 与可选规格（允许同一 handler 绑定到多个不同命令名）。</summary>
    public Rotation Command(string name, NamedCommandCallback handler, CommandSpec? spec)
    {
        EnsureMutable();
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(handler);
        if (!_commandHandlers.TryAdd(name, handler)) throw new ArgumentException($"Duplicate command diagnostic name: {name}", nameof(handler));
        _commands.Add(new(name) { Spec = spec });
        return this;
    }
    /// <summary>设置循环的 UI 定义。</summary>
    public Rotation Ui(RotationUi ui) { SetOnce(ref _ui, ui, nameof(Ui)); return this; }
    /// <summary>声明 plan 集合；每个 plan 必须已通过 <see cref="PlanDefinition.WithCallback"/> 绑定自己的回调。
    /// plan 由 ACR 自己的代码按 plan key 请求（resolver 的 <c>RequestPlan</c> / command handler 的 <c>Request</c>），
    /// 没有"外部名字 → plan"的绑定集合。</summary>
    public Rotation Plans(IReadOnlyList<PlanDefinition> plans) { SetOnce(ref _plans, plans, nameof(Plans)); return this; }
    /// <summary>设置动作目录。</summary>
    public Rotation ActionCatalog(ActionCatalog catalog) { SetOnce(ref _catalog, catalog, nameof(ActionCatalog)); return this; }
    /// <summary>声明本 rotation 每帧向宿主发布的命名事实。事实名必须非空白且互不相同；时间轴条件按名字读它们。</summary>
    public Rotation Facts(params RotationFactDeclaration[] declarations)
    {
        EnsureMutable();
        ArgumentNullException.ThrowIfNull(declarations);
        if (declarations.Length == 0) throw new ArgumentException("At least one fact declaration is required.", nameof(declarations));
        if (InvalidKeys(declarations.Select(d => d.Name)))
            throw new ArgumentException("Duplicate or blank fact name.", nameof(declarations));
        if (declarations.Any(d => !Enum.IsDefined(d.Kind)))
            throw new ArgumentException("Invalid fact kind.", nameof(declarations));
        _facts = Array.AsReadOnly(declarations.ToArray());
        return this;
    }
    /// <summary>设置"进入"通知回调：rotation 被选中时调用一次。</summary>
    public Rotation OnEnter(LifecycleNoticeCallback callback) { SetOnce(ref _onEnter, callback, nameof(OnEnter)); return this; }
    /// <summary>设置"退出"通知回调：停手、切职、被替换或会话关闭前调用一次。</summary>
    public Rotation OnExit(LifecycleNoticeCallback callback) { SetOnce(ref _onExit, callback, nameof(OnExit)); return this; }
    /// <summary>设置每帧回调：只在启用、未暂停、未停止且本帧已发布时调用。</summary>
    public Rotation OnUpdate(LifecycleUpdateCallback callback) { SetOnce(ref _onUpdate, callback, nameof(OnUpdate)); return this; }
    /// <summary>设置执行事件回调。</summary>
    public Rotation Events(ExecutionEventCallback callback) { SetOnce(ref _events, callback, nameof(Events)); return this; }
    /// <summary>声明只读AoE目标评估；宿主在副本战斗中按需调用，不支持时沿用通用优先级。</summary>
    public Rotation AoeTargeting(AoeTargetingCallback callback) { SetOnce(ref _aoeTargeting, callback, nameof(AoeTargeting)); return this; }
    /// <summary>声明自动AoE减伤回调；回调只选择动作，提交由宿主负责。</summary>
    public Rotation Mitigation(MitigationCallback callback) { SetOnce(ref _mitigation, callback, nameof(Mitigation)); return this; }
    /// <summary>声明自动死刑减伤回调，只接收明确指向自身的坦克死刑。</summary>
    public Rotation TankBusterMitigation(MitigationCallback callback) { SetOnce(ref _tankBusterMitigation, callback, nameof(TankBusterMitigation)); return this; }
    /// <summary>声明自动死刑减伤回调。允许把明确指向其他小队成员的死刑也交给此回调。</summary>
    public Rotation TankBusterMitigation(MitigationCallback callback, bool includePartyTargets)
    {
        TankBusterMitigation(callback);
        _includePartyTankBusterTargets = includePartyTargets;
        return this;
    }
    /// <summary>声明本循环在自身能力技规则中精细管理自动真北，宿主不再执行 post-ACR 真北兜底（仍须遵守 <see cref="ICombatFrame.AutoTrueNorthEnabled"/> 总开关）。</summary>
    public Rotation ManagesAutoTrueNorth() { EnsureMutable(); _managesAutoTrueNorth = true; return this; }
    /// <summary>设置释放回调。</summary>
    public Rotation OnDispose(Action callback) { SetOnce(ref _dispose, callback, nameof(OnDispose)); return this; }
    /// <summary>声明自定义 ImGui tab 集合。每个 tab 必须有非空唯一的 TabNameKey。宿主在 Standard 页面之后渲染。</summary>
    public Rotation CustomUi(params ICustomUiTab[] tabs)
    {
        EnsureMutable();
        ArgumentNullException.ThrowIfNull(tabs);
        if (tabs.Length == 0) throw new ArgumentException("At least one custom UI tab is required.", nameof(tabs));
        if (tabs.Any(t => t is null || string.IsNullOrWhiteSpace(t.TabNameKey)))
            throw new ArgumentException("Custom UI tab TabNameKey is required.", nameof(tabs));
        var keys = tabs.Select(t => t.TabNameKey).ToArray();
        if (keys.Distinct(StringComparer.Ordinal).Count() != keys.Length)
            throw new ArgumentException("Duplicate custom UI tab TabNameKey.", nameof(tabs));
        _customUiTabs = Array.AsReadOnly(tabs.ToArray());
        return this;
    }

    /// <summary>声明 ACR 独立工具面板集合。每个面板必须有非空唯一的 PanelKey 与非空 TitleKey。</summary>
    public Rotation StandalonePanels(params IAcrStandalonePanel[] panels)
    {
        EnsureMutable();
        ArgumentNullException.ThrowIfNull(panels);
        if (panels.Length == 0) throw new ArgumentException("At least one standalone panel is required.", nameof(panels));
        if (panels.Any(p => p is null || string.IsNullOrWhiteSpace(p.PanelKey) || string.IsNullOrWhiteSpace(p.TitleKey)))
            throw new ArgumentException("Standalone panel PanelKey and TitleKey are required.", nameof(panels));
        var keys = panels.Select(p => p.PanelKey).ToArray();
        if (keys.Distinct(StringComparer.Ordinal).Count() != keys.Length)
            throw new ArgumentException("Duplicate standalone panel PanelKey.", nameof(panels));
        _standalonePanels = Array.AsReadOnly(panels.ToArray());
        return this;
    }

    public FrozenRotation Freeze()
    {
        EnsureMutable();
        var resolvers = Array.AsReadOnly(_resolvers.ToArray());
        var plans = Array.AsReadOnly((_plans ?? []).ToArray());
        var commands = _commands.ToArray();
        // 既有校验：非空 key、唯一 key、每个 plan 有 step 且 callback 非空。
        // resolver/command handler 缺失在注册期由 TryAdd 保证不可能，此处不再重复校验。
        if (resolvers.Count == 0 || InvalidKeys(resolvers.Select(x => x.Key)) || InvalidKeys(plans.Select(x => x.Key))
            || InvalidKeys(commands.Select(x => x.Name))
            || plans.Any(x => x.Steps.Count == 0 || InvalidKeys(x.Steps.Select(step => step.Key)) || x.Callback is null))
            throw new InvalidOperationException("Invalid rotation declaration.");
        ValidateCommandSpecs(commands);
        ValidateUiExtensions(_ui);
        // 跨引用校验：hotkey/button 引用的目标必须命中已声明集合。
        ValidateCrossReferences(_ui, commands);
        var customTabs = Array.AsReadOnly((_customUiTabs ?? []).ToArray());
        var standalonePanels = Array.AsReadOnly((_standalonePanels ?? []).ToArray());
        if (standalonePanels.Any(p => p is null || string.IsNullOrWhiteSpace(p.PanelKey) || string.IsNullOrWhiteSpace(p.TitleKey))
            || InvalidKeys(standalonePanels.Select(p => p.PanelKey)))
            throw new InvalidOperationException("Invalid standalone panel declaration.");
        var facts = Array.AsReadOnly((_facts ?? []).ToArray());
        var candidateRegistrations = BuildCandidateRegistrations();
        if (_outlookDeclared && _outlook is null)
            throw new InvalidOperationException("Outlook callback is required.");
        _frozen = true;
        return new(resolvers, new Dictionary<string, ResolverCallback>(_resolverHandlers, StringComparer.Ordinal), _ui, plans, Array.AsReadOnly(commands), new Dictionary<string, NamedCommandCallback>(_commandHandlers, StringComparer.Ordinal), _onEnter, _onExit, _onUpdate, _events, _dispose, _catalog ?? Contracts.ActionCatalog.Empty, customTabs, facts)
        {
            AoeTargeting = _aoeTargeting,
            Mitigation = _mitigation,
            TankBusterMitigation = _tankBusterMitigation,
            IncludePartyTankBusterTargets = _includePartyTankBusterTargets,
            ManagesAutoTrueNorth = _managesAutoTrueNorth,
            StandalonePanels = standalonePanels,
            CandidateRegistrations = candidateRegistrations,
            Outlook = _outlook
        };
    }

    private IReadOnlyList<CandidateRegistration> BuildCandidateRegistrations()
    {
        if (_candidateDeclarations.Count == 0)
            return [];

        var registrations = new CandidateRegistration[_candidateDeclarations.Count];
        var keys = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < _candidateDeclarations.Count; index++)
        {
            var declaration = _candidateDeclarations[index];
            // 仅允许普通 Gcd/Ogcd 键；错误 lane、空白/含冒号名、空回调都使整批候选发布无效。
            if (declaration.Lane is not (ResolverLane.Gcd or ResolverLane.Ogcd)
                || string.IsNullOrWhiteSpace(declaration.Name)
                || declaration.Name.Contains(':')
                || declaration.Build is null
                || declaration.Accepted is null)
            {
                throw new InvalidOperationException("Invalid candidate declaration: candidates require a Gcd/Ogcd resolver name and non-null build/accepted callbacks.");
            }

            var key = $"{declaration.Lane}:{declaration.Name}";
            // 悬空声明（同键 resolver 不存在）整批拒绝。
            if (!_resolverHandlers.ContainsKey(key))
                throw new InvalidOperationException($"Candidate declaration references undeclared resolver key '{key}'.");
            if (!keys.Add(key))
                throw new InvalidOperationException($"Duplicate candidate declaration for resolver key '{key}'.");
            registrations[index] = new(key, declaration.Lane, declaration.Build, declaration.Accepted);
        }

        return Array.AsReadOnly(registrations);
    }

    private static void ValidateCommandSpecs(ReadOnlySpan<Command> commands)
    {
        for (var i = 0; i < commands.Length; i++)
        {
            if (commands[i].Spec is not { } spec)
                continue;
            if (string.IsNullOrWhiteSpace(spec.Summary))
                throw new InvalidOperationException($"Command '{commands[i].Name}' spec Summary is required.");
            if (spec.Parameters is not { } parameters)
                continue;
            if (InvalidKeys(parameters.Select(static p => p.Name)))
                throw new InvalidOperationException($"Command '{commands[i].Name}' spec has blank or duplicate parameter name.");
            for (var pIdx = 0; pIdx < parameters.Count; pIdx++)
            {
                var p = parameters[pIdx];
                if (!Enum.IsDefined(p.Kind))
                    throw new InvalidOperationException($"Command '{commands[i].Name}' parameter '{p.Name}' has invalid TimelineValueKind.");
                if (p.DefaultValue is { } def && def.Kind != p.Kind)
                    throw new InvalidOperationException($"Command '{commands[i].Name}' parameter '{p.Name}' default value kind mismatch.");
                if (p.AllowedValues is { } allowed)
                {
                    if (allowed.Any(string.IsNullOrWhiteSpace))
                        throw new InvalidOperationException($"Command '{commands[i].Name}' parameter '{p.Name}' has blank allowed value.");
                    if (allowed.Count > 0 && p.DefaultValue is { Kind: TimelineValueKind.Utf8String, Utf8String: { } defStr }
                        && !allowed.Contains(defStr, StringComparer.Ordinal))
                        throw new InvalidOperationException($"Command '{commands[i].Name}' parameter '{p.Name}' default value is not in AllowedValues.");
                }
            }
        }
    }

    private static void ValidateUiExtensions(RotationUi? ui)
    {
        if (ui is null)
            return;

        foreach (var control in ui.Controls.Concat(ui.Settings))
        {
            if (control.ShortLabelKey is not null && string.IsNullOrWhiteSpace(control.ShortLabelKey))
                throw new InvalidOperationException($"Control '{control.Key}' ShortLabelKey cannot be blank.");
        }

        foreach (var entry in ui.Changelog)
        {
            if (string.IsNullOrWhiteSpace(entry.Version)
                || string.IsNullOrWhiteSpace(entry.Date)
                || string.IsNullOrWhiteSpace(entry.TitleKey)
                || entry.ItemKeys.Any(string.IsNullOrWhiteSpace))
                throw new InvalidOperationException("Invalid RotationUi changelog entry.");
        }
    }

    private static void ValidateCrossReferences(RotationUi? ui, IReadOnlyList<Command> commands)
    {
        // 收集所有"可被引用"的已声明目标名集合。没有 plan 这一类：外部名字写不进 plan key。
        var commandNames = commands.Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        var mutationKeys = (ui?.Mutations ?? []).Select(m => m.Key).ToHashSet(StringComparer.Ordinal);
        var templateSourceKeys = (ui?.PriorityRequests ?? []).Select(t => t.SourceKey).ToHashSet(StringComparer.Ordinal);
        // 预设也是绑定能指向的名字：热键按预设键引用它，派发时逐个应用它引用的 mutation。
        var presetKeys = (ui?.Presets ?? []).Select(p => p.Key).ToHashSet(StringComparer.Ordinal);

        // hotkey.Binding.Name 按 BindingKind 必须命中对应集合。四档都写出来：新枚举值落进 `_ => false`
        // 会让"声明了却加载不了"，而这个异常在 ACR 侧看起来像包写错了。
        if (ui is not null)
        {
            foreach (var hotkey in ui.Hotkeys)
            {
                var name = hotkey.Binding.Name;
                var valid = hotkey.Binding.Kind switch
                {
                    BindingKind.Command => commandNames.Contains(name)
                        || FrameworkHostCommands.IsCommand(name),
                    BindingKind.Mutation => mutationKeys.Contains(name)
                        || FrameworkBurst.IsMutation(name)
                        || FrameworkInterrupt.IsMutation(name)
                        || FrameworkAoe.IsMutation(name),
                    BindingKind.Preset => presetKeys.Contains(name),
                    BindingKind.PriorityRequest => templateSourceKeys.Contains(name),
                    _ => false,
                };
                if (!valid) throw new InvalidOperationException($"Hotkey '{hotkey.Key}' references undeclared {hotkey.Binding.Kind} binding '{name}'.");
                // 非战斗热键不得绑动作类目标：战斗外提交动作是绝不能开的门，而 binding 种类是 freeze 期就能查的静态事实。
                if (!hotkey.CombatOnly && hotkey.Binding.Kind == BindingKind.PriorityRequest)
                    throw new InvalidOperationException($"Hotkey '{hotkey.Key}' is not combat-only but binds a priority request; out-of-combat hotkeys may only bind commands or mutations.");
            }
        }
    }

    internal AcrCapabilityManifest ExportCapabilityManifest(RotationInfo info, IReadOnlyList<string>? jobGaugeFields)
    {
        ArgumentNullException.ThrowIfNull(info);
        return AcrCapabilityManifest.Build(
            info.RotationId.Value,
            (_catalog ?? Contracts.ActionCatalog.Empty).Entries,
            _ui,
            _commands,
            _facts ?? [],
            jobGaugeFields);
    }

    internal AcrTimelineApiDocument ExportTimelineApiDocument(
        PackageId packageId,
        RotationInfo info,
        IReadOnlyList<string>? jobGaugeFields,
        int contractVersion)
    {
        ArgumentNullException.ThrowIfNull(info);
        return AcrTimelineApiDocument.Build(
            packageId,
            info,
            (_catalog ?? Contracts.ActionCatalog.Empty).Entries,
            _ui,
            _commands,
            _facts ?? [],
            jobGaugeFields,
            contractVersion);
    }

    public void ClearDelegates()
    {
        _resolverHandlers.Clear();
        _commandHandlers.Clear();
        _resolverDuplicates.Clear();
        _commandDuplicates.Clear();
        if (_plans is not null)
        {
            foreach (var plan in _plans)
                plan?.ClearCallback();
            _plans = null;
        }
        _onEnter = null;
        _onExit = null;
        _onUpdate = null;
        _events = null;
        _aoeTargeting = null;
        _mitigation = null;
        _tankBusterMitigation = null;
        _dispose = null;
        _customUiTabs = null;
        _standalonePanels = null;
        _candidateDeclarations.Clear();
        _outlook = null;
        _outlookDeclared = false;
    }
    private static bool InvalidKeys(IEnumerable<string> keys) { var values = keys.ToArray(); return values.Any(string.IsNullOrWhiteSpace) || values.Distinct(StringComparer.Ordinal).Count() != values.Length; }
    /// <summary>从 handler 方法名派生诊断名；编译器生成名回退为 fallback（如 "Gcd#3"）。</summary>
    private static string DeriveDiagnosticName(string? methodName, string fallback) =>
        !string.IsNullOrEmpty(methodName) && !IsCompilerGenerated(methodName) ? methodName : fallback;
    private static bool IsCompilerGenerated(string name) =>
        name.StartsWith('<') || name.Contains(">b__", StringComparison.Ordinal) || name.Contains(">g__", StringComparison.Ordinal);
    private void SetOnce<T>(ref T? field, T value, string capability) where T : class { EnsureMutable(); if (field is not null) throw new InvalidOperationException($"{capability} is already configured."); field = value ?? throw new ArgumentNullException(capability); }
    private void EnsureMutable() { if (_frozen) throw new InvalidOperationException("Rotation is frozen."); }

    // 构建期候选声明；在 Freeze 时统一校验并生成冻结注册。
    private readonly record struct CandidateDeclaration(
        // 目标 lane。
        ResolverLane Lane,
        // 诊断名。
        string? Name,
        // 候选构建回调。
        CandidateBuildCallback? Build,
        // 候选受理回调。
        CandidateAcceptedCallback? Accepted);
}

/// <summary>冻结后的循环定义快照，宿主按此派发与清理。</summary>
public sealed class FrozenRotation(IReadOnlyList<ResolverRegistration> resolvers, Dictionary<string, ResolverCallback> resolverHandlers, RotationUi? ui, IReadOnlyList<PlanDefinition> plans, IReadOnlyList<Command> commands, Dictionary<string, NamedCommandCallback> commandHandlers, LifecycleNoticeCallback? onEnter, LifecycleNoticeCallback? onExit, LifecycleUpdateCallback? onUpdate, ExecutionEventCallback? events, Action? dispose, ActionCatalog catalog, IReadOnlyList<ICustomUiTab> customUiTabs, IReadOnlyList<RotationFactDeclaration> facts)
{
    public IReadOnlyList<ResolverRegistration> Resolvers { get; } = resolvers;
    /// <summary>resolver key → handler 映射；宿主按 key 查表派发。</summary>
    public Dictionary<string, ResolverCallback> ResolverHandlers { get; } = resolverHandlers;
    public RotationUi? Ui { get; } = ui;
    public IReadOnlyList<PlanDefinition> Plans { get; } = plans;
    public IReadOnlyList<Command> Commands { get; } = commands;
    /// <summary>command name → handler 映射；宿主按 name 查表派发。</summary>
    public Dictionary<string, NamedCommandCallback> CommandHandlers { get; } = commandHandlers;
    /// <summary>"进入"通知回调；未声明时为 null。</summary>
    public LifecycleNoticeCallback? Enter { get; private set; } = onEnter;
    /// <summary>"退出"通知回调；未声明时为 null。</summary>
    public LifecycleNoticeCallback? Exit { get; private set; } = onExit;
    /// <summary>每帧回调；未声明时为 null。</summary>
    public LifecycleUpdateCallback? Update { get; private set; } = onUpdate;
    public ExecutionEventCallback? Events { get; private set; } = events;
    public AoeTargetingCallback? AoeTargeting { get; internal set; }
    public MitigationCallback? Mitigation { get; internal set; }
    public MitigationCallback? TankBusterMitigation { get; internal set; }
    /// <summary>是否同时处理指向其他小队成员的死刑。</summary>
    public bool IncludePartyTankBusterTargets { get; init; }
    /// <summary>是否在自身能力技规则中精细管理自动真北（为真时宿主跳过 post-ACR 真北兜底）。</summary>
    public bool ManagesAutoTrueNorth { get; init; }
    public Action? Dispose { get; private set; } = dispose;
    public ActionCatalog ActionCatalog { get; } = catalog;
    /// <summary>自定义 ImGui tab 集合；可能为空。</summary>
    public IReadOnlyList<ICustomUiTab> CustomUiTabs { get; private set; } = customUiTabs;
    /// <summary>独立工具面板集合；可能为空。</summary>
    public IReadOnlyList<IAcrStandalonePanel> StandalonePanels { get; internal set; } = [];
    /// <summary>声明的命名事实；可能为空。</summary>
    public IReadOnlyList<RotationFactDeclaration> Facts { get; } = facts;
    /// <summary>v3 候选注册（按声明顺序；仅含附加到已声明普通 Gcd/Ogcd 键的合法注册）。</summary>
    public IReadOnlyList<CandidateRegistration> CandidateRegistrations { get; internal set; } = [];
    /// <summary>v3 纯前瞻回调；未声明时为 null。</summary>
    public OutlookCallback? Outlook { get; internal set; }
    public void ClearDelegates()
    {
        // 清空全部委托根，确保 collectible ALC 可回收。resolver/command handler 表、plan callback 与 custom UI tab 一并清。
        ResolverHandlers.Clear(); CommandHandlers.Clear();
        foreach (var plan in Plans) plan.ClearCallback();
        Enter = null; Exit = null; Update = null; Events = null; AoeTargeting = null; Mitigation = null; TankBusterMitigation = null; Dispose = null;
        CustomUiTabs = [];
        StandalonePanels = [];
        CandidateRegistrations = [];
        Outlook = null;
    }}
