using AEAssist4.CombatRoutine.Ui;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Lifecycle;
using AEAssist4.Framework.MemApi;
using IMemApiClient = AEAssist4.Framework.MemApi.IMemApiClient;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.Log;
using AEAssist4.Jobs;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using System.Reflection;
using AEAssist4.Framework.Windows;
using AEAssist4.Framework.Services;

namespace AEAssist4.CombatRoutine;

// ACR 包生命周期管理者：发现/加载 ACR 包、管理每个包会话与回调注册表、按容量校验候选并驱动重载。
[Service]
public sealed class RotationManager : IDisposable
{
    public const int ActionStateCapacity = 256;
    public const int ResolverCapacity = 256;
    public const int PlanCapacity = 64;
    public const int PlanStepCapacity = 512;
    public const int CommandCapacity = 128;
    public const int FactCapacity = 32;
    private readonly ICombatRoutineService _combatRoutine;
    private readonly ICombatRoutineHost _combatRoutineHost;
    private readonly IMemApiClient _client;
    private readonly IMemApiDuty? _duty;
    private readonly IRotationUiService _uiService;
    private readonly Configuration _configuration;
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly ICommandManager _commandManager;
    // 命名事实表要能读到时间轴变量，所以这里握着解释器。
    private readonly TimelineInterpreter _timeline;
    private readonly IChatGui _chatGui;
    private readonly IToastGui _toastGui;
    private static readonly IReadOnlyDictionary<string, PackageSession> EmptySessions = new Dictionary<string, PackageSession>(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyDictionary<string, PackageSession> _sessions = EmptySessions;

    // 会话表的只读派生：面板每帧要读它，不能每帧 `SelectMany(...).ToArray()`。
    // 与 `_sessions` 同时发布——先写数组再写表，读者最多早一帧看到少几个 rotation。
    private LoadedRotation[] _rotations = [];

    // 诊断记录表采用不可变整体替换：Snapshot 与 AddRecord 跨线程读写，写端以 CAS 循环避免丢记录。
    private RotationLoadRecord[] _records = [];
    private readonly PackageInvocationRegistry _registry = new();
    private readonly ILocalization _localization;
    private readonly IServiceProvider _services;
    private readonly RuntimePathLayout? _pathLayout;
    private LoadedRotation? _currentRotation;
    private JobId? _observedJob;
    private AcrDutyContext? _observedDutyContext;
    private bool _disposed;

    public RotationManager(ICombatRoutineService combatRoutine, IMemApiClient client, IRotationUiService uiService, ILocalization localization, IDalamudPluginInterface pluginInterface, ICommandManager commandManager, IChatGui chatGui, IToastGui toastGui, Configuration configuration, IServiceProvider services, TimelineInterpreter timeline, RuntimePathLayout? pathLayout = null, IMemApiDuty? duty = null)
    {
        _combatRoutine = combatRoutine;
        _combatRoutineHost = (ICombatRoutineHost)combatRoutine;
        _client = client;
        _duty = duty;
        _uiService = uiService;
        _localization = localization;
        _pluginInterface = pluginInterface;
        _commandManager = commandManager;
        _chatGui = chatGui;
        _toastGui = toastGui;
        _configuration = configuration;
        _services = services;
        _timeline = timeline;
        _pathLayout = pathLayout;
        if (pathLayout is not null)
        {
            AcrRootDirectory = pathLayout.AcrRootDirectory;
            BundledAcrRootDirectory = NormalizeDistinctRoot(pathLayout.BundledAcrRootDirectory, AcrRootDirectory);
        }
        else
        {
            var resolved = RuntimePathLayout.Resolve(
                pluginInterface.AssemblyLocation?.Directory?.FullName,
                pluginInterface.GetPluginConfigDirectory());
            AcrRootDirectory = resolved.AcrRootDirectory;
            BundledAcrRootDirectory = NormalizeDistinctRoot(resolved.BundledAcrRootDirectory, AcrRootDirectory);
        }
    }

    public string AcrRootDirectory { get; private set; }

    /// <summary>只读内置 ACR 根目录（生产布局位于插件安装目录下的 <c>ACR/</c>；与 <see cref="AcrRootDirectory"/> 相同时为 null）。</summary>
    public string? BundledAcrRootDirectory { get; private set; }

    // 是否已执行过至少一次全量重载，供首帧自动加载跳过已由调用方显式完成的 ReloadAll。
    internal bool HasLoadedOnce { get; private set; }

    /// <summary>覆写 ACR 根目录（供无头验收工具与模拟器 <c>--acr=&lt;dir&gt;</c> 指定包目录，保证首帧自动重载扫同一目录）。</summary>
    public void SetAcrRootDirectory(string directory)
        => SetAcrRootDirectories(directory, null);

    /// <summary>同时覆写用户可写 ACR 根目录与可选内置只读 ACR 根目录。</summary>
    public void SetAcrRootDirectories(string userAcrDirectory, string? bundledAcrDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userAcrDirectory);
        AcrRootDirectory = Path.GetFullPath(userAcrDirectory);
        BundledAcrRootDirectory = NormalizeDistinctRoot(bundledAcrDirectory, AcrRootDirectory);
    }

    /// <summary>判断指定目录名在内置只读 ACR 目录中是否存在可加载的入口包。</summary>
    internal bool HasBundledPackage(string folderName)
        => !string.IsNullOrWhiteSpace(folderName)
            && !string.IsNullOrWhiteSpace(BundledAcrRootDirectory)
            && File.Exists(Path.Combine(BundledAcrRootDirectory, folderName, folderName + ".dll"));
    public WeakReference? LastFailedCandidateContext { get; private set; }
    internal JobId? CurrentJob => _client.CurrentJob;
    internal AcrDutyContext CurrentDutyContext => _observedDutyContext ?? ResolveDutyContext();

    // 界面与自动选择共用的“该职业当前场景记住的 ACR”：先看日常/高难首选，再看手选记忆。
    internal string? GetRememberedRotationKey(JobId job)
        => GetRememberedKeys(job, CurrentDutyContext).FirstOrDefault(static key => !string.IsNullOrWhiteSpace(key));

    internal static bool SupportsContent(RotationContentKind kind, AcrDutyContext context)
        => kind == RotationContentKind.Both
            || context == AcrDutyContext.Normal && kind == RotationContentKind.Normal
            || context == AcrDutyContext.HighEnd && kind == RotationContentKind.HighEnd;

    public RotationManagerSnapshot Snapshot
    {
        get
        {
            var rotations = Volatile.Read(ref _rotations);
            return new() { AcrRootDirectory = AcrRootDirectory, BundledAcrRootDirectory = BundledAcrRootDirectory, LoadedFolderCount = Volatile.Read(ref _sessions).Count, LoadedRotationCount = rotations.Length, CurrentRotation = _currentRotation, LoadedRotations = rotations, Records = Volatile.Read(ref _records) };
        }
    }

    // 会话表整体换新；派生数组在同一次调用里发布，避免读者自己重算。
    private void PublishSessions(IReadOnlyDictionary<string, PackageSession> sessions)
    {
        Volatile.Write(ref _rotations, [.. sessions.Values.SelectMany(session => session.Rotations)]);
        Volatile.Write(ref _sessions, sessions);
    }
    public void ProcessFrameRequests()
    {
        UpdateRotationForJob();
        ExitWhenFaulted();
    }

    // 设置读取出错（作者写错 key 或 reader）时停手。proxy 已经把该 rotation 标成故障，
    // 这里把它从当前选中上摘掉并提示作者。不覆盖持久化的选择 key，跟切职退出保持一致——
    // 重载之后同一个 rotation 就能恢复。
    private void ExitWhenFaulted()
    {
        var rotation = _currentRotation;
        if (rotation == null || !rotation.Rotation.Faulted)
            return;
        var detail = rotation.Rotation.FaultDetail ?? string.Empty;
        CoreLogger.Error($"Rotation {rotation.Key} failed to read a setting; exiting. {detail}");
        HostChatFormatter.PrintError(_chatGui, App.Loc("combat.acr_setting_fault", rotation.Key, detail)); // ACR {0} 读设置出错，已停用；修正后请重载。{1}
        SetCurrentRotation(null);
    }

    // 登出时退出循环；切图期间暂时取不到角色时只解绑 UI 和热键，保留循环会话。
    private void UpdateRotationForJob()
    {
        var job = _client.CurrentJob;
        var dutyContext = ResolveDutyContext();
        var jobChanged = job != _observedJob;
        var contextChanged = dutyContext != _observedDutyContext;
        _observedJob = job;
        _observedDutyContext = dutyContext;
        if (job is not { } current)
        {
            if (_currentRotation is not { } active)
                return;
            if (!_client.IsLoggedIn)
            {
                InvokeLifecycle(active, PackageCallbackKind.Exit, active.Rotation.OnExit);
                SetCurrentRotation(null);
            }
            else if (_uiService.Current is not null)
            {
                _uiService.SetCurrent(null);
            }
            return;
        }

        if (_currentRotation is { } rotation)
        {
            if (IsCompatible(rotation, current))
            {
                // 跨职业共享的循环仍能运行，但新职业自己的记忆优先；切到高难/日常或强制副本模式变化时也应用场景记忆。
                if (jobChanged || contextChanged)
                {
                    if (TrySwitchToRememberedPreference(rotation, current, dutyContext, jobChanged ? "job" : "duty-context"))
                        return;
                    // 当前 rotation 已不兼容新场景，且没有可用的同职业兼容候选：不能再继续运行，也不能退回不兼容候选。
                    if (!SupportsContent(rotation.ContentKind, dutyContext))
                    {
                        CoreLogger.Warning($"Rotation {rotation.Key} is incompatible with context {dutyContext}; exiting rotation.");
                        InvokeLifecycle(rotation, PackageCallbackKind.Exit, rotation.Rotation.OnExit);
                        SetCurrentRotation(null);
                        return;
                    }
                }
                if (jobChanged)
                    _uiService.SetCurrent(rotation.Ui);
                return;
            }
            CoreLogger.Warning($"Rotation {rotation.Key} no longer supports current job {current}; exiting rotation.");
            InvokeLifecycle(rotation, PackageCallbackKind.Exit, rotation.Rotation.OnExit);
            SetCurrentRotation(null);
        }
        else if (!jobChanged && !contextChanged)
        {
            return;
        }

        RestoreOrSelectFallbackRotation(current);
    }

    // 当前内容场景：手动副本模式覆盖优先，自动模式读取当前副本是否高难；没有副本数据时按日常处理。
    private AcrDutyContext ResolveDutyContext()
    {
        var mode = _configuration.CombatRoutine.EffectiveDutyMode;
        if (mode == CombatDutyMode.HighEnd)
            return AcrDutyContext.HighEnd;
        if (mode == CombatDutyMode.Casual)
            return AcrDutyContext.Normal;
        if (_duty is not null)
            return _duty.IsHighEndDuty() ? AcrDutyContext.HighEnd : AcrDutyContext.Normal;
        return _combatRoutine.Snapshot?.LastFrame.Encounter.IsHighEndDuty == true
            ? AcrDutyContext.HighEnd
            : AcrDutyContext.Normal;
    }

    internal bool HasExplicitBaseClassRotation(JobId job)
    {
        if (!JobBaseClassFacts.IsBaseClass(job))
            return false;

        foreach (var rotation in Volatile.Read(ref _rotations))
        {
            if (!rotation.Rotation.Faulted && rotation.SupportedJobs.Contains(job))
                return true;
        }

        return false;
    }

    internal bool IsCompatible(LoadedRotation rotation, JobId job)
    {
        if (rotation.SupportedJobs.Contains(job))
            return true;

        var mappedJob = JobBaseClassFacts.Resolve(job);
        return mappedJob != job && rotation.SupportedJobs.Contains(mappedJob) && !HasExplicitBaseClassRotation(job);
    }

    internal JobId GetPreferenceJob(JobId job)
        => HasExplicitBaseClassRotation(job) ? job : JobBaseClassFacts.Resolve(job);

    public void ReloadAll()
    {
        Directory.CreateDirectory(AcrRootDirectory);
        // 生产分层目录：先收集只读内置 ACR，再用可写用户目录同名覆盖（外部/用户包优先）；跳过 `.staging`、`.*.bak.*` 等隐藏目录。
        var folders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(BundledAcrRootDirectory) && Directory.Exists(BundledAcrRootDirectory))
        {
            foreach (var folder in Directory.EnumerateDirectories(BundledAcrRootDirectory))
            {
                var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
                if (!string.IsNullOrWhiteSpace(name) && !name.StartsWith('.'))
                    folders[name] = folder;
            }
        }

        foreach (var folder in Directory.EnumerateDirectories(AcrRootDirectory))
        {
            var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
            if (!string.IsNullOrWhiteSpace(name) && !name.StartsWith('.'))
                folders[name] = folder;
        }

        ReloadAll(folders.Values);
    }

    // 严格 break-before-make 全量重载：先原子清空并关闭旧会话，再按新代次加载目录里的入口包。
    public void ReloadAll(IEnumerable<string> scannedFolders)
    {
        HasLoadedOnce = true;
        var previousRotation = _currentRotation?.Identity;

        // 第一段：先断。一次性把字典摘空再逐个关——避免原地清字典影响并发读取的旧快照。
        // Snapshot 现在读取预计算的 _rotations 数组，这里同步置空。
        var previous = Interlocked.Exchange(ref _sessions, EmptySessions);
        Volatile.Write(ref _rotations, []);
        foreach (var session in previous.Values)
            CloseSession(session);

        // 第二段：后建。每个目录各自建可回收 ALC 加载入口包；加载失败的目录这轮就是缺席。
        var next = new Dictionary<string, PackageSession>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in scannedFolders.OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
        {
            var folderName = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
            if (_registry.HasActiveSessionForFolder(folderName))
            {
                CoreLogger.Warning($"RotationManager skipped reloading {folderName}: previous session is still closing.");
                AddRecord(folderName, folder, null, RotationLoadState.Failed, "previous session is still closing", default, PackageResultReason.Closing);
                continue;
            }

            if (TryCreateCandidate(folderName, folder) is { } candidate)
                next.Add(folderName, candidate);
        }

        PublishSessions(next);
        RestoreOrSelectFallbackRotation(_client.CurrentJob, previousRotation);
    }

    public void Reload(string folderName)
    {
        if (!RotationCandidateValidator.IsSafeSingleSegmentName(folderName))
        {
            if (!string.IsNullOrWhiteSpace(folderName))
                CoreLogger.Warning($"RotationManager rejected unsafe folder name for reload: '{folderName}'.");
            return;
        }
        // 关旧之前先把身份记下来：ReloadFolder 第一段就会把 _currentRotation 清空。
        var previous = _currentRotation?.Identity;
        var folderPath = ResolvePackageFolderPath(folderName);
        if (folderPath is null)
        {
            CoreLogger.Warning($"RotationManager rejected reload path outside ACR root: '{folderName}'.");
            return;
        }
        if (!ReloadFolder(folderPath))
        {
            // 单目录重载失败不跨目录选用备用项，下一帧也不重新尝试。
            if (_currentRotation == null)
                _observedJob = _client.CurrentJob;
            return;
        }

        var job = _client.CurrentJob;
        if (_currentRotation == null)
            RestoreOrSelectFallbackRotation(job, previous);
        else if (job is { } current && _currentRotation is { } active)
        {
            if (!IsCompatible(active, current))
            {
                InvokeLifecycle(active, PackageCallbackKind.Exit, active.Rotation.OnExit);
                SetCurrentRotation(null);
                RestoreOrSelectFallbackRotation(current);
            }
            else
            {
                TrySwitchToRememberedPreference(active, current, ResolveDutyContext(), "reload", folderName);
            }
        }
    }

    private string? ResolvePackageFolderPath(string folderName)
    {
        if (!RotationCandidateValidator.IsSafeSingleSegmentName(folderName))
            return null;

        var userPath = TryCombineContainedDirectory(AcrRootDirectory, folderName);
        if (userPath is null)
            return null;

        if (Directory.Exists(userPath))
            return userPath;

        if (!string.IsNullOrWhiteSpace(BundledAcrRootDirectory))
        {
            var bundledPath = TryCombineContainedDirectory(BundledAcrRootDirectory, folderName);
            if (bundledPath is not null && Directory.Exists(bundledPath))
                return bundledPath;
        }

        return userPath;
    }

    private static string? TryCombineContainedDirectory(string rootDir, string segment)
    {
        var rootFull = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootDir));
        var rootWithSep = rootFull + Path.DirectorySeparatorChar;
        var combined = Path.GetFullPath(Path.Combine(rootFull, segment));
        return combined.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase) ? combined : null;
    }

    private bool IsUnderBundledAcrRoot(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(BundledAcrRootDirectory))
            return false;

        var bundledWithSep = Path.TrimEndingDirectorySeparator(Path.GetFullPath(BundledAcrRootDirectory)) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(folderPath);
        return full.StartsWith(bundledWithSep, StringComparison.OrdinalIgnoreCase);
    }

    private static string? NormalizeDistinctRoot(string? candidate, string primary)
    {
        if (string.IsNullOrWhiteSpace(candidate))
            return null;

        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(candidate));
        var primaryFull = Path.TrimEndingDirectorySeparator(Path.GetFullPath(primary));
        return string.Equals(full, primaryFull, StringComparison.OrdinalIgnoreCase) ? null : full;
    }

    /// <summary>
    /// 卸载指定目录的 ACR（用于外部 ACR 删除/卸载前释放 ALC 文件句柄与会话）。
    /// 返回 true 表示该目录当前已无活跃会话或已成功卸载；若旧回调租约未排空则返回 false。
    /// </summary>
    public bool Unload(string folderName)
    {
        if (string.IsNullOrWhiteSpace(folderName))
            return true;

        if (!RotationCandidateValidator.IsSafeSingleSegmentName(folderName))
        {
            CoreLogger.Warning($"RotationManager rejected unsafe folder name for unload: '{folderName}'.");
            return false;
        }

        var folderLeases = _registry.GetActiveLeasesForFolder(folderName);
        if (folderLeases > 0)
        {
            CoreLogger.Warning($"RotationManager deferred unload of {folderName}: {folderLeases} callback lease(s) are still active.");
            return false;
        }

        if (_currentRotation is { } active &&
            string.Equals(active.FolderName, folderName, StringComparison.OrdinalIgnoreCase))
        {
            InvokeLifecycle(active, PackageCallbackKind.Exit, active.Rotation.OnExit);
            SetCurrentRotation(null);
        }

        var previousSnapshot = Volatile.Read(ref _sessions);
        if (previousSnapshot.TryGetValue(folderName, out var previous))
        {
            var withoutPrevious = new Dictionary<string, PackageSession>(previousSnapshot, StringComparer.OrdinalIgnoreCase);
            withoutPrevious.Remove(folderName);
            PublishSessions(withoutPrevious);
            CloseSession(previous);
        }

        if (_registry.HasActiveSessionForFolder(folderName))
        {
            CoreLogger.Warning($"RotationManager deferred unload of {folderName}: previous session has not finished closing.");
            return false;
        }

        return true;
    }

    // 单目录严格 break-before-make 重载：先彻底关闭旧会话与卸载 ALC，再加载新版，防止旧会话延迟反注册误删同名翻译与指令。
    private bool ReloadFolder(string folderPath)
    {
        var folderName = Path.GetFileName(Path.TrimEndingDirectorySeparator(folderPath));

        // 严格 break-before-make：若该目录旧会话仍有在途回调租约（Active > 0），
        // 关闭会被延后到外层回调返回后才跑 CompleteClose；如果现在就建新会话，
        // 旧会话延迟清理时会按目录名误注销新会话的翻译表与聊天指令。
        // 生产侧单线程下同栈等待会死锁，因此拒绝本次竞态覆盖并记诊断。
        var folderLeases = _registry.GetActiveLeasesForFolder(folderName);
        if (folderLeases > 0)
        {
            CoreLogger.Warning($"RotationManager rejected reload of {folderName}: {folderLeases} callback lease(s) are still active on the previous session.");
            AddRecord(folderName, folderPath, null, RotationLoadState.Failed, "previous session still has active callback leases", default, PackageResultReason.Closing);
            return false;
        }

        // 第一段：关旧。卸载旧入口会话。
        var previousSnapshot = Volatile.Read(ref _sessions);
        if (previousSnapshot.TryGetValue(folderName, out var previous))
        {
            var withoutPrevious = new Dictionary<string, PackageSession>(previousSnapshot, StringComparer.OrdinalIgnoreCase);
            withoutPrevious.Remove(folderName);
            PublishSessions(withoutPrevious);
            // Active == 0 时同步跑完 CompleteClose。
            CloseSession(previous);
        }

        // 双重保险：确认旧会话已同步完成 CompleteClose 并从注册表移除，再建新候选。
        if (_registry.HasActiveSessionForFolder(folderName))
        {
            CoreLogger.Warning($"RotationManager deferred reload of {folderName}: previous session has not finished closing.");
            AddRecord(folderName, folderPath, null, RotationLoadState.Failed, "previous session is still closing", default, PackageResultReason.Closing);
            return false;
        }

        // 第二段：建新。以新代次可回收 ALC 加载目录里的入口包；入口失败就到此为止。
        var candidate = TryCreateCandidate(folderName, folderPath);
        if (candidate == null)
            return false;

        var current = Volatile.Read(ref _sessions);
        PublishSessions(new Dictionary<string, PackageSession>(current, StringComparer.OrdinalIgnoreCase) { [folderName] = candidate });
        return true;
    }

    private PackageSession? TryCreateCandidate(string folderName, string folderPath)
    {
        var assemblyPath = Path.Combine(folderPath, folderName + ".dll");
        if (!File.Exists(assemblyPath))
        {
            AddRecord(folderName, folderPath, assemblyPath, RotationLoadState.Failed, "entry assembly is missing", default, PackageResultReason.PrepareFailed);
            return null;
        }
        var sessionKey = PackageSessionKey.Create(folderName);
        PackageAssemblyLoadContext? context = null;
        var sessionRegistered = false;
        // entry / hostAbilities 必须声明在 try 外面：注册进 registry 的那个清理闭包要在注册那一刻
        // 就捕获它们。若把 entry 放在 `is not IRoutinePackage entry` 的模式变量里，作用域
        // 困在 try 内，于是"Start 调过了但 Stop 没调"——失败清理会漏掉 Stop/Dispose/翻译注销。
        IRoutinePackage? entry = null;
        CombatRoutineHostAbilitiesFacade? hostAbilities = null;
        var rotations = new List<(Rotation Fluent, FrozenRotation Frozen)>();
        var uiSessions = new List<IRotationUiSession>();
        try
        {
            context = new(assemblyPath, sessionKey);
        // 提前在 try 外声明并注册 release 闭包，确保加载中途失败仍按同路径完成 Stop/Dispose/ALC.Unload。
        // 清理步骤各自隔离异常，context.Unload() 置于 finally 保证必定执行。
            _registry.RegisterSession(sessionKey, () =>
            {
                // 每一步各自接住异常：失败的**是什么**要能从日志里认出来（步骤名 + 目录名），
                // 而"继续下一步"和"最后一定 Unload"由结构保证，不靠每个 catch 自己记得。
                void Release(string step, Action action)
                {
                    try { action(); }
                    catch (Exception exception) { CoreLogger.Error($"ACR release step {step} failed for {folderName}; continuing so the ALC still unloads. {exception}"); }
                }

                try
                {
                    if (entry is ICombatRoutinePackageHost lifecycle)
                        Release("lifecycle Stop", lifecycle.Stop);
                    Release("host abilities dispose", () => hostAbilities?.Dispose());
                    Release("translation unregister", () => _localization.UnregisterTranslations(folderName));
                    foreach (var rotation in rotations)
                    {
                        Release("rotation dispose", () => rotation.Frozen.Dispose?.Invoke());
                        Release("rotation delegate clear", () => { rotation.Frozen.ClearDelegates(); rotation.Fluent.ClearDelegates(); });
                    }
                    foreach (var session in uiSessions)
                        Release("ui session dispose", () => DisposeUiSessionBounded(session, folderName));
                    rotations.Clear(); uiSessions.Clear();
                }
                finally
                {
                    context.Unload();
                }
            });
            sessionRegistered = true;

            var assembly = context.LoadManagedFile(assemblyPath);
            _localization.RegisterTranslations(folderName, assembly);
            var declaredPackageId = RotationCandidateValidator.ValidatePackageAttribute(assembly, out var declaredContractVersion);
            var entryTypes = assembly.GetTypes().Where(type => !type.IsAbstract && !type.IsInterface && typeof(IRoutinePackage).IsAssignableFrom(type)).ToArray();
            entry = entryTypes.Length == 1 ? Activator.CreateInstance(entryTypes[0]) as IRoutinePackage : null;
            if (entry is null)
                throw new RotationCandidateValidator.CandidateException(PackageResultReason.InvalidEntry);
            if (entry is ICombatRoutinePackageHost lifecycle)
            {
                hostAbilities = new(folderName, _commandManager, _chatGui, _toastGui, _pluginInterface, _services);
                lifecycle.Start(hostAbilities);
            }
            var definitions = entry.GetRotations();
            RotationCandidateValidator.ValidateDefinitions(definitions);
            var loaded = new List<LoadedRotation>(definitions.Count);
            var packageId = entry.PackageId;
            RotationCandidateValidator.ValidatePackageId(packageId, declaredPackageId);
            foreach (var definition in definitions)
            {
                var rotation = entry.CreateRotation(definition.RotationId);
                if (rotation == null)
                    throw new RotationCandidateValidator.CandidateException(PackageResultReason.InvalidDefinition);
                // Freeze 校验跨引用（hotkey→binding、timeline→mutation/variable）与每个声明的 handler 非空；
                // 任一失败抛 InvalidOperationException，这里统一映射为 InvalidDefinition 整目录回滚。
                FrozenRotation frozen;
                try { frozen = rotation.Freeze(); }
                catch (InvalidOperationException) { throw new RotationCandidateValidator.CandidateException(PackageResultReason.InvalidDefinition); }
                rotations.Add((rotation, frozen));
                // v1/v2 包声明 v3 协作能力（WithCandidates/WithOutlook）整目录拒绝：不降级启用，也不静默忽略声明。
                RotationCandidateValidator.ValidateCollaborationCapabilities(frozen, declaredContractVersion);
                var resolverRegistrations = frozen.Resolvers.ToArray();
                var plans = frozen.Plans.ToArray();
                var namedCommands = frozen.Commands.ToArray();
                RotationCandidateValidator.ValidateRegistrations(resolverRegistrations, plans, namedCommands);
                var identity = new RotationIdentity(packageId, definition.RotationId);
                var settingsDirectory = ResolveSettingsDirectory(identity);
                Directory.CreateDirectory(settingsDirectory);
                var standalonePanelDescriptors = new StandalonePanelDescriptor[frozen.StandalonePanels.Count];
                for (var panelIdx = 0; panelIdx < frozen.StandalonePanels.Count; panelIdx++)
                {
                    var panel = frozen.StandalonePanels[panelIdx];
                    standalonePanelDescriptors[panelIdx] = new StandalonePanelDescriptor(panel.PanelKey, panel.TitleKey, panel.DefaultOpen, panel.DefaultPoppedOut);
                }
                var uiSession = _uiService.CreateSession(identity, sessionKey, settingsDirectory, frozen.Ui ?? RotationUi.Empty, namedCommands.Select(x => x.Name).ToHashSet(StringComparer.Ordinal), frozen.ActionCatalog, standalonePanelDescriptors);
                uiSessions.Add(uiSession);
                RotationCandidateValidator.ValidateFacts(frozen.Facts);
                var callbacks = RegisterCallbacks(sessionKey, frozen);
                var factStore = new RotationFactStore(frozen.Facts, _timeline);
                // 不把 frozen.CustomUiTabs 实例传进 RotationMetadata：自定义页签通过 registry 租约回调派发，
                // 避免元数据长期持有旧包 ALC 中的 ICustomUiTab 实例引用阻塞卸载。
                var metadata = new RotationMetadata(identity, definition.Name, definition.Author, definition.SupportedJobs.ToArray(), definition.MinLevel, definition.MaxLevel, definition.Kind, resolverRegistrations, plans, namedCommands, frozen.ActionCatalog)
                {
                    ContentKind = definition.ContentKind,
                    ContractVersion = declaredContractVersion,
                };
                // 构造时就把设置值塞进去：OnEnter 可能早于第一帧 RunFrame，那时候读设置不能是空的。
                var actionsApi = _services.GetService(typeof(AEAssist4.Framework.MemApi.IMemApiAction)) as AEAssist4.Framework.MemApi.IMemApiAction;
                var proxy = new PackageRotationProxy(_registry, sessionKey, metadata, callbacks, factStore, actionsApi) { SettingsValues = uiSession.ContractSettings };
                var isBundled = IsUnderBundledAcrRoot(folderPath);
                loaded.Add(new LoadedRotation(folderName, assemblyPath, proxy, uiSession, identity, sessionKey, isBundled));
            }
            RotationCandidateValidator.ValidateDeclaredActions(loaded);
            // 成功路径和失败路径都要留痕：ACR 没加载起来是最常见的"什么都没发生"之一。
            CoreLogger.Info($"ACR package loaded: folder={folderName} rotations=[{string.Join(",", loaded.Select(rotation => rotation.Key))}] entries={loaded.Count} session={sessionKey}");
            // 记录同理：成功也是 outcome，规格要求留的就是 candidate 的 outcome；放在这里而不是
            // 各个调用方，全量重载（ReloadAll）才不会漏。
            AddRecord(folderName, folderPath, assemblyPath, RotationLoadState.Loaded, $"loaded {loaded.Count} definitions", sessionKey, PackageResultReason.None);
            return new PackageSession(sessionKey, assemblyPath, loaded, _registry);
        }
        catch (Exception ex)
        {
            var reason = ex is RotationCandidateValidator.CandidateException candidate ? candidate.Reason : PackageResultReason.PrepareFailed;
            var detail = ex is RotationCandidateValidator.CandidateException detailed ? detailed.Detail : reason.ToString();
            if (context != null)
                LastFailedCandidateContext = new WeakReference(context);
            // 统一清理：session 已注册就走完整的 Close 协议。afterDrain 传 null——失败候选从没进过
            // Enter，不该投 Exit——但 release 闭包里的 Stop / Dispose / UnregisterTranslations /
            // UI 释放 / ALC.Unload 一个都不会漏。
            if (sessionRegistered) _registry.Close(sessionKey); else context?.Unload();
            AddRecord(folderName, folderPath, assemblyPath, RotationLoadState.Failed, detail, sessionKey, reason);
            CoreLogger.Error($"RotationManager candidate failed {folderName}: {reason} ({detail}). {ex}");
            return null;
        }
    }


    private void CloseSession(PackageSession session)
    {
        var selected = session.Rotations.FirstOrDefault(rotation => ReferenceEquals(rotation, _currentRotation));
        if (selected != null)
            SetCurrentRotation(null);
        session.Close(() =>
        {
            // revoke/drain 后才能投递 Exit；release callback 最后释放 package roots 和 ALC。
            if (selected != null)
                InvokeLifecycle(selected, PackageCallbackKind.Exit, selected.Rotation.OnExit);
        });
    }

    private PackageCallbackMap RegisterCallbacks(PackageSessionKey sessionKey, FrozenRotation rotation)
    {
        // delegate-first：每个 resolver key / command name / plan key 各注册一个 cell；
        // 三个生命周期时机各一个 cell（作者没声明的时机就是 null），execution-event 仍是单 cell。
        // 所有 cell 的 owner 是本 session。
        var resolvers = new Dictionary<string, CallbackId>(StringComparer.Ordinal);
        foreach (var kv in rotation.ResolverHandlers)
            resolvers[kv.Key] = _registry.Register(sessionKey, PackageCallbackKind.Resolve, kv.Value);
        var commands = new Dictionary<string, CallbackId>(StringComparer.Ordinal);
        foreach (var kv in rotation.CommandHandlers)
            commands[kv.Key] = _registry.Register(sessionKey, PackageCallbackKind.NamedCommand, kv.Value);
        var plans = new Dictionary<string, CallbackId>(StringComparer.Ordinal);
        foreach (var plan in rotation.Plans)
        {
            if (plan.Callback is { } callback)
                plans[plan.Key] = _registry.Register(sessionKey, PackageCallbackKind.PlanStep, callback);
        }
        // 三个时机的 kind 必须与注册的这个 cell 一一对应：PackageInvocationRegistry 用 kind 复核
        // 接线，注册错了不会报错，只会让对应回调静默不派发（Enter/Exit 的 kind 还是关闭期的放行凭据）。
        CallbackId? enter = rotation.Enter is null ? null : _registry.Register(sessionKey, PackageCallbackKind.Enter, rotation.Enter);
        CallbackId? exit = rotation.Exit is null ? null : _registry.Register(sessionKey, PackageCallbackKind.Exit, rotation.Exit);
        CallbackId? update = rotation.Update is null ? null : _registry.Register(sessionKey, PackageCallbackKind.Update, rotation.Update);
        CallbackId? executionEvent = rotation.Events is null ? null : _registry.Register(sessionKey, PackageCallbackKind.ExecutionEvent, rotation.Events);
        CallbackId? targeting = rotation.AoeTargeting is null ? null : _registry.Register(sessionKey, PackageCallbackKind.AoeTargeting, rotation.AoeTargeting);
        CallbackId? mitigation = rotation.Mitigation is null ? null : _registry.Register(sessionKey, PackageCallbackKind.Mitigation, rotation.Mitigation);
        CallbackId? tankBusterMitigation = rotation.TankBusterMitigation is null ? null
            : _registry.Register(sessionKey, PackageCallbackKind.Mitigation, rotation.TankBusterMitigation);
        var customUiTabKeys = new string[rotation.CustomUiTabs.Count];
        Dictionary<string, CallbackId>? customUiTabs = rotation.CustomUiTabs.Count > 0
            ? new Dictionary<string, CallbackId>(rotation.CustomUiTabs.Count, StringComparer.Ordinal)
            : null;
        for (var index = 0; index < rotation.CustomUiTabs.Count; index++)
        {
            var tab = rotation.CustomUiTabs[index];
            customUiTabKeys[index] = tab.TabNameKey;
            Action<ICustomUiTabContext> draw = tab.Draw;
            customUiTabs![tab.TabNameKey] = _registry.Register(sessionKey, PackageCallbackKind.CustomUiTab, draw);
        }
        var standalonePanels = new StandalonePanelDescriptor[rotation.StandalonePanels.Count];
        Dictionary<string, CallbackId>? standalonePanelCallbacks = rotation.StandalonePanels.Count > 0
            ? new Dictionary<string, CallbackId>(rotation.StandalonePanels.Count, StringComparer.Ordinal)
            : null;
        for (var index = 0; index < rotation.StandalonePanels.Count; index++)
        {
            var panel = rotation.StandalonePanels[index];
            standalonePanels[index] = new StandalonePanelDescriptor(panel.PanelKey, panel.TitleKey, panel.DefaultOpen, panel.DefaultPoppedOut);
            Action<IAcrPanelContext> draw = panel.Draw;
            standalonePanelCallbacks![panel.PanelKey] = _registry.Register(sessionKey, PackageCallbackKind.StandalonePanel, draw);
        }
        // v3：候选 build/accepted 与纯前瞻各用独立 cell kind（独立 owner/kind 复核、异常隔离与关闭排空）。
        var candidateBuilds = new Dictionary<string, CallbackId>(StringComparer.Ordinal);
        var candidateAccepted = new Dictionary<string, CallbackId>(StringComparer.Ordinal);
        for (var index = 0; index < rotation.CandidateRegistrations.Count; index++)
        {
            var candidate = rotation.CandidateRegistrations[index];
            candidateBuilds[candidate.ResolverKey] = _registry.Register(sessionKey, PackageCallbackKind.CandidateBuild, candidate.Build);
            candidateAccepted[candidate.ResolverKey] = _registry.Register(sessionKey, PackageCallbackKind.CandidateAccepted, candidate.Accepted);
        }
        CallbackId? outlook = rotation.Outlook is null ? null : _registry.Register(sessionKey, PackageCallbackKind.Outlook, rotation.Outlook);
        return new PackageCallbackMap { Resolvers = resolvers, Commands = commands, Plans = plans, Enter = enter, Exit = exit, Update = update,
            ExecutionEvent = executionEvent, AoeTargeting = targeting, Mitigation = mitigation, TankBusterMitigation = tankBusterMitigation,
            IncludePartyTankBusterTargets = rotation.IncludePartyTankBusterTargets,
            ManagesAutoTrueNorth = rotation.ManagesAutoTrueNorth,
            CustomUiTabKeys = customUiTabKeys, CustomUiTabs = customUiTabs,
            StandalonePanels = standalonePanels, StandalonePanelCallbacks = standalonePanelCallbacks,
            CandidateBuilds = candidateBuilds, CandidateAccepted = candidateAccepted, Outlook = outlook };
    }

    public static uint[] CollectDeclaredActionIds(IEnumerable<RotationMetadata> rotations)
        => RotationCandidateValidator.CollectDeclaredActionIds(rotations);

    public bool SelectRotation(string folderName, string rotationName) => SelectRotation(rotation => string.Equals(rotation.FolderName, folderName, StringComparison.OrdinalIgnoreCase) && string.Equals(rotation.DisplayName, rotationName, StringComparison.OrdinalIgnoreCase));
    public bool SelectRotationByKey(string key) => SelectRotation(rotation => string.Equals(rotation.Key, key, StringComparison.OrdinalIgnoreCase));
    public bool SelectRotation(Func<LoadedRotation, bool> predicate) { var rotation = Volatile.Read(ref _rotations).FirstOrDefault(predicate); return rotation != null && SelectRotation(rotation, true); }

    private bool SelectRotation(LoadedRotation? rotation, bool persist)
    {
        if (rotation == null)
        {
            SetCurrentRotation(null);
            return false;
        }
        var job = _client.CurrentJob;
        if (job is not { } current)
            return false;
        // 选择校验：设置读取出错停用的 rotation 不允许再选中，必须重载才能恢复。
        if (rotation.Rotation.Faulted)
        {
            CoreLogger.Warning($"Rotation {rotation.Key} is faulted by a settings read error; selection rejected until reload.");
            return false;
        }
        // 选择校验：职业已知且不匹配时拒绝激活，保证"激活的 rotation 一定支持当前职业"这一宿主不变量。
        if (!IsCompatible(rotation, current))
        {
            CoreLogger.Warning($"Rotation {rotation.Key} does not support current job {current}; selection rejected.");
            return false;
        }
        // 用户也可以直接确认正在使用的备用循环，无须再次进入它。
        if (ReferenceEquals(rotation, _currentRotation))
        {
            if (persist)
                SaveSelectedRotation(current, rotation);
            return true;
        }

        var previous = _currentRotation;
        // OnEnter 异常已在 PackageInvocationRegistry 边界转为结果；失败时须走 OnExitForFailedSelection 穿透 faulted 短路尝试一次补偿 Exit。
        var entered = rotation.Rotation.OnEnter();
        if (!entered.Succeeded)
        {
            CoreLogger.Warning($"ACR rotation selection failed: key={rotation.Key} folder={rotation.FolderName}; the OnEnter lifecycle callback did not succeed and the rotation was not selected. {entered.FaultDetail}");
            InvokeLifecycle(rotation, PackageCallbackKind.Exit, rotation.Rotation.OnExitForFailedSelection);
            return false;
        }
        if (previous != null)
            InvokeLifecycle(previous, PackageCallbackKind.Exit, previous.Rotation.OnExit);
        SetCurrentRotation(rotation);
        if (persist)
            SaveSelectedRotation(current, rotation);
        CoreLogger.Info($"ACR rotation selected: key={rotation.Key} folder={rotation.FolderName} job={current} persisted={persist}");
        return true;
    }

    // 当前职业优先恢复手选项，其次使用重载前的活跃身份或可用备选。
    private void RestoreOrSelectFallbackRotation(JobId? job, RotationIdentity? previous = null)
    {
        if (_currentRotation != null)
            return;
        // 重载已对这个职业做过选择；下一帧只在职业变化时重新尝试。
        _observedJob = job;
        var context = ResolveDutyContext();
        _observedDutyContext = context;
        // 未登录或本地角色尚未出现时，只加载包，不恢复上次选择，也不回退到首个职业。
        if (job is not { } current)
            return;
        var candidates = Volatile.Read(ref _rotations)
            .Where(rotation => !rotation.Rotation.Faulted && IsCompatible(rotation, current))
            .OrderByDescending(rotation => rotation.SupportedJobs.Contains(current))
            .ToArray();
        var settings = _configuration.CombatRoutine;
        var rememberedKeys = GetRememberedKeys(current, context);
        var attempted = new List<LoadedRotation>();

        bool TrySelect(LoadedRotation? candidate)
        {
            if (candidate is null || attempted.Contains(candidate))
                return false;
            attempted.Add(candidate);
            return SelectRotation(candidate, false);
        }

        foreach (var key in rememberedKeys)
        {
            if (!string.IsNullOrWhiteSpace(key) && TrySelect(FindByKey(candidates, key, context)))
                return;
        }

        if (previous is { } identity)
        {
            if (TrySelect(candidates.FirstOrDefault(rotation =>
                    rotation.Identity == identity && SupportsContent(rotation.ContentKind, context))))
                return;
        }

        // 没有职业手选或场景首选时才使用旧全局键；旧键只恢复，不擅自迁移成职业记录。
        if (rememberedKeys.All(static key => string.IsNullOrWhiteSpace(key))
            && TrySelect(FindByKey(candidates, settings.SelectedRotationKey, context)))
            return;

        foreach (var candidate in candidates.Where(rotation => SupportsContent(rotation.ContentKind, context)))
        {
            if (TrySelect(candidate))
                return;
        }
    }

    // 当前职业在本场景的候选记忆按优先级排列：高难固定首选优先；日常按策略在「上次使用」与「日常首选」间取舍。
    private string?[] GetRememberedKeys(JobId job, AcrDutyContext context)
    {
        var settings = _configuration.CombatRoutine;
        var resolvedJob = GetPreferenceJob(job);
        var manualFirst = context == AcrDutyContext.Normal
            && settings.EffectiveNormalAcrSelectionMode == AcrSelectionMode.LastUsed;
        var preferred = settings.GetPreferredRotationKey(resolvedJob, context);
        var manual = settings.GetSelectedRotationKey(resolvedJob);
        if (resolvedJob == job)
            return manualFirst ? [manual, preferred] : [preferred, manual];

        // 先恢复特职记录，再按相同策略回退到基础职业记录。
        var basePreferred = settings.GetPreferredRotationKey(job, context);
        var baseManual = settings.GetSelectedRotationKey(job);
        return manualFirst
            ? [manual, preferred, baseManual, basePreferred]
            : [preferred, manual, basePreferred, baseManual];
    }

    private static LoadedRotation? FindByKey(LoadedRotation[] candidates, string? key, AcrDutyContext context)
        => string.IsNullOrWhiteSpace(key)
            ? null
            : candidates.FirstOrDefault(rotation => SupportsContent(rotation.ContentKind, context)
                && string.Equals(rotation.Key, key, StringComparison.OrdinalIgnoreCase));

    // 切到新职业/新内容场景、切换日常策略或单包重载时，按优先级检查该职业记住的 rotation；
    // 命中可用项才切换。没有记录且当前兼容时保留当前循环；不兼容时才回退到同职业兼容候选。
    private bool TrySwitchToRememberedPreference(LoadedRotation currentRotation, JobId job, AcrDutyContext context, string trigger, string? folderName = null)
    {
        var rotations = Volatile.Read(ref _rotations);
        foreach (var rememberedKey in GetRememberedKeys(job, context))
        {
            if (string.IsNullOrWhiteSpace(rememberedKey))
                continue;
            var remembered = rotations.FirstOrDefault(rotation =>
                IsCompatible(rotation, job)
                && !rotation.Rotation.Faulted
                && SupportsContent(rotation.ContentKind, context)
                && string.Equals(rotation.Key, rememberedKey, StringComparison.OrdinalIgnoreCase));
            if (remembered is null)
                continue;
            // 当前已是当前优先级的记忆项且兼容新场景，不再降级到下一优先级。
            if (SupportsContent(currentRotation.ContentKind, context)
                && string.Equals(currentRotation.Key, remembered.Key, StringComparison.OrdinalIgnoreCase))
                return false;
            // 单包重载只处理本包：最高优先级的可用记忆项不在本包时保持现状，
            // 不能跳过它去激活本包内优先级更低的记录。
            if (folderName is not null
                && !string.Equals(remembered.FolderName, folderName, StringComparison.OrdinalIgnoreCase))
                return false;
            if (SelectRotation(remembered, false))
            {
                CoreLogger.Info($"ACR preference applied: job={job} context={context} key={remembered.Key} trigger={trigger}");
                return true;
            }
        }

        if (folderName is not null || SupportsContent(currentRotation.ContentKind, context))
            return false;
        var fallback = Volatile.Read(ref _rotations).FirstOrDefault(rotation =>
            IsCompatible(rotation, job)
            && !rotation.Rotation.Faulted
            && SupportsContent(rotation.ContentKind, context));
        return fallback != null && SelectRotation(fallback, false);
    }

    // 界面保存首选偏向。当前职业/当前场景立即跟随新首选；清空首选则保留当前 rotation，等下次场景变化再回落。
    internal bool SetPreferredRotation(JobId job, AcrDutyContext context, string? key)
    {
        var settings = _configuration.CombatRoutine;
        if (string.IsNullOrWhiteSpace(key))
        {
            if (!settings.SetPreferredRotationKey(job, context, null))
                return false;
            _configuration.Save(_pluginInterface);
            return true;
        }

        var rotation = Volatile.Read(ref _rotations).FirstOrDefault(candidate =>
            IsCompatible(candidate, job)
            && !candidate.Rotation.Faulted
            && SupportsContent(candidate.ContentKind, context)
            && string.Equals(candidate.Key, key, StringComparison.OrdinalIgnoreCase));
        if (rotation is null || !settings.SetPreferredRotationKey(job, context, rotation.Key))
            return false;
        _configuration.Save(_pluginInterface);
        // 日常「上次使用」策略下，设置日常首选不会立刻覆盖当前循环，等下次切场景/切策略时再按优先级生效。
        var appliesImmediately = context == AcrDutyContext.HighEnd
            || settings.EffectiveNormalAcrSelectionMode == AcrSelectionMode.Preferred;
        if (appliesImmediately && _client.CurrentJob is { } currentJob
            && GetPreferenceJob(currentJob) == job && CurrentDutyContext == context)
        {
            if (_currentRotation is { } current)
            {
                if (!ReferenceEquals(current, rotation))
                    SelectRotation(rotation, false);
            }
            else
            {
                RestoreOrSelectFallbackRotation(currentJob);
            }
        }
        return true;
    }

    // 切换日常选择策略：保存后若当前处于普通场景，立即按新策略应用。
    internal bool SetNormalAcrSelectionMode(AcrSelectionMode mode)
    {
        var normalized = Enum.IsDefined(mode) ? mode : AcrSelectionMode.Preferred;
        var settings = _configuration.CombatRoutine;
        if (settings.NormalAcrSelectionMode == normalized)
            return false;
        settings.NormalAcrSelectionMode = normalized;
        _configuration.Save(_pluginInterface);
        if (_client.CurrentJob is { } job && CurrentDutyContext == AcrDutyContext.Normal)
        {
            if (_currentRotation is { } current)
                TrySwitchToRememberedPreference(current, job, AcrDutyContext.Normal, "selection-mode");
            else
                RestoreOrSelectFallbackRotation(job);
        }
        return true;
    }

    private void SetCurrentRotation(LoadedRotation? rotation)
    {
        _currentRotation = rotation;
        _combatRoutineHost.SetCurrentRotation(rotation);
        _uiService.SetCurrent(rotation?.Ui);
    }

    // 手选成功后落盘：按职业记手选记录，并按当前日常/高难场景更新首选偏向；旧全局键只做兼容读取，不再改写。
    private void SaveSelectedRotation(JobId job, LoadedRotation rotation)
    {
        var settings = _configuration.CombatRoutine;
        var key = rotation.Key;
        var storageJob = rotation.SupportedJobs.Contains(job) ? job : JobBaseClassFacts.Resolve(job);
        var changed = settings.SetSelectedRotationKey(storageJob, key);
        var context = ResolveDutyContext();
        // 日常「上次使用」策略下不改写日常首选，保证用户配置的日常首选与「上次使用」两份偏好彼此独立。
        var updatesContextPreference = context == AcrDutyContext.HighEnd
            || settings.EffectiveNormalAcrSelectionMode == AcrSelectionMode.Preferred;
        if (updatesContextPreference && SupportsContent(rotation.ContentKind, context))
            changed |= settings.SetPreferredRotationKey(storageJob, context, key);
        if (changed)
            _configuration.Save(_pluginInterface);
    }

    // 生命周期通知统一投递点：异常已在 registry 边界转为结果，失败记 Warning 不抛，保持关闭清理顺序。
    private static void InvokeLifecycle(LoadedRotation rotation, PackageCallbackKind kind, Func<LifecycleNoticeResult> callback)
    {
        var result = callback();
        if (result.Succeeded)
            return;
        CoreLogger.Warning($"Rotation lifecycle callback failed ({kind}): {rotation.Key}. {result.FaultDetail}");
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        var current = _currentRotation;
        if (current != null)
            InvokeLifecycle(current, PackageCallbackKind.Exit, current.Rotation.OnExit);
        SetCurrentRotation(null);
        var sessions = Interlocked.Exchange(ref _sessions, EmptySessions);
        Volatile.Write(ref _rotations, []);
        foreach (var session in sessions.Values)
            CloseSession(session);
    }
    // 卸载路径上最多等 2 秒排空 UI 会话落盘任务，超时记录告警并继续卸载 ALC，避免卡死游戏线程。
    [System.Diagnostics.CodeAnalysis.SuppressMessage("AEAssist4", "AEAS0010",
        Justification = "Package unload drains the UI persistence flush synchronously with a bounded 2 s timeout so ALC teardown remains deterministic.")]
    private static void DisposeUiSessionBounded(IRotationUiSession session, string folderName)
    {
        var task = session.DisposeAsync().AsTask();
        if (task.IsCompleted)
        {
            task.GetAwaiter().GetResult();
            return;
        }

        if (!task.Wait(TimeSpan.FromSeconds(2)))
        {
            CoreLogger.Warning($"UI session dispose timed out after 2 s for '{folderName}'; continuing ALC unload.");
            return;
        }

        task.GetAwaiter().GetResult();
    }

    // 追加一条诊断记录：构造一份新的、整体换上去（见 `_records` 的注释）。
    // 容量与"挤掉最旧的"语义：上限 200，满了丢最旧的；无锁 CAS 循环保证跨线程写不丢记录。
    private void AddRecord(string folder, string path, string? assembly, RotationLoadState state, string message, PackageSessionKey sessionKey, PackageResultReason reason)
    {
        var entry = new RotationLoadRecord(folder, path, assembly, state, message, sessionKey, reason);
        while (true)
        {
            var records = Volatile.Read(ref _records);
            var kept = records.Length < MaxRecords ? records.Length : MaxRecords - 1;
            var next = new RotationLoadRecord[kept + 1];
            Array.Copy(records, records.Length - kept, next, 0, kept);
            next[kept] = entry;
            if (ReferenceEquals(Interlocked.CompareExchange(ref _records, next, records), records))
                return;
        }
    }

    private const int MaxRecords = 200;
    private string ResolveSettingsDirectory(RotationIdentity identity)
    {
        var hasOverride = RuntimePathLayout.TryNormalizeRootedDirectory(_configuration.DataRootOverride) is not null;
        var settingsRoot = hasOverride && _pathLayout is not null
            ? _pathLayout.EffectiveDataRootDirectory
            : _pluginInterface.GetPluginConfigDirectory();
        var baseDir = Path.GetFullPath(Path.Combine(settingsRoot, "CombatRoutine", "Settings"));
        var baseWithSep = Path.TrimEndingDirectorySeparator(baseDir) + Path.DirectorySeparatorChar;
        var resolved = Path.GetFullPath(Path.Combine(baseDir, identity.PackageId.Value, identity.RotationId.Value));
        if (!resolved.StartsWith(baseWithSep, StringComparison.OrdinalIgnoreCase))
            throw new RotationCandidateValidator.CandidateException(PackageResultReason.InvalidDefinition, "Rotation settings path escapes the plugin settings directory.");
        return resolved;
    }
    // `RotationManager` 的 ACR 根统一委托给 `RuntimePathLayout`，装载与卸载走同一份口径。
    public static string ResolveAcrRootDirectory(IDalamudPluginInterface pluginInterface)
    {
        var directory = pluginInterface.AssemblyLocation.Directory?.FullName
            ?? Path.GetDirectoryName(typeof(RotationManager).Assembly.Location)
            ?? AppContext.BaseDirectory;
        return RuntimePathLayout.ResolveAcrRootDirectory(directory, pluginInterface.GetPluginConfigDirectory());
    }
    // 内部结构：一个已加载包会话（assembly 路径 + rotations）。
    private sealed class PackageSession(PackageSessionKey sessionKey, string assemblyPath, IReadOnlyList<LoadedRotation> rotations, PackageInvocationRegistry registry) { public PackageSessionKey SessionKey { get; } = sessionKey; public string AssemblyPath { get; } = assemblyPath; public IReadOnlyList<LoadedRotation> Rotations { get; } = rotations; public void Close(Action afterDrain) => registry.Close(SessionKey, afterDrain); }
}
