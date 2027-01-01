using System.Diagnostics.CodeAnalysis;
using System.Linq;
using AEAssist4.CombatRoutine;
using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Framework.Lifecycle;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Services;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4;

// 全局静态门面：持有 IServiceProvider，提供 Resolve/GetServices/Loc，并作为唯一的 IFramework.Update 入口。
[SuppressMessage(
    "AEAssist4",
    "AEAS0011",
    Justification = "Global plugin facade scoped to the collectible Core ALC; initialized and shut down on the framework thread.")]
public static class App
{
    private static IFrameworkUpdate[]? _updates;
    private static IServiceProvider? _services;
    private static ILocalization? _localization;

    public static IServiceProvider Services =>
        _services ?? throw new InvalidOperationException("App not initialized. Call App.Initialize() first.");

    public static T? GetService<T>() => _services == null ? default : _services.GetService<T>();

    public static IEnumerable<T> GetServices<T>() =>
        _services == null ? Enumerable.Empty<T>() : _services.GetServices<T>();

    // 热路径糖方法：缓存 ILocalization 引用，避免每帧 resolve。
    public static string Loc(string key, params object?[] args) =>
        (_localization ??= Resolve<ILocalization>()).Translate(key, args);

    // 日志目录（`{baseDir}/Log`）。发现文件与调试端点的 `runtime` section 都读它。
    // 暴露出来的理由与 `IDebugRpcPaths` 那处一样：**DI 解析不了 `string`**，需要它的服务只能从这里拿，
    // 别各自拼一遍路径——两处算同一条路径迟早会有一处先变。
    public static string LogDirectory { get; private set; } = string.Empty;

    // 构建根目录与 LogDirectory 同源，供调试接口区分 Output/Debug 与 Output/Release 实例。
    public static string BaseDirectory { get; private set; } = string.Empty;

    // Core 程序集所在目录（如 `.../Core`、旧布局 `.../AEAssist4` 或模拟器目录）。
    public static string CoreDirectory { get; private set; } = string.Empty;

    // 只读静态资源目录（如 `.../Resources` 或 `.../Core/Resources`）。
    public static string ResourcesDirectory { get; private set; } = string.Empty;

    // 时间轴工具与技能包目录（如 `.../TimelineSkills`）。
    public static string TimelineSkillsDirectory { get; private set; } = string.Empty;

    // 用户可写 Packs 根目录（如 `.../Packs`）；官方包在其 `_official/` 下。
    public static string PacksDirectory { get; private set; } = string.Empty;

    // 当前生效的官方内容包目录（内置或开发布局 `Packs/_official`）。
    public static string OfficialPackDirectory { get; private set; } = string.Empty;

    public static T Resolve<T>() where T : notnull =>
        _services == null
            ? throw new InvalidOperationException("App not initialized. Call App.Initialize() first.")
            : _services.GetRequiredService<T>();

    internal static void Initialize(
        IServiceProvider services,
        string baseDirectory,
        string? logDirectory = null,
        string? coreDirectory = null,
        string? resourcesDirectory = null,
        string? timelineSkillsDirectory = null,
        string? packsDirectory = null,
        string? officialPackDirectory = null)
    {
        _services = services;

        BaseDirectory = baseDirectory;
        CoreDirectory = string.IsNullOrWhiteSpace(coreDirectory) ? baseDirectory : coreDirectory;
        ResourcesDirectory = string.IsNullOrWhiteSpace(resourcesDirectory)
            ? Path.Combine(baseDirectory, "Resources")
            : resourcesDirectory;
        TimelineSkillsDirectory = string.IsNullOrWhiteSpace(timelineSkillsDirectory)
            ? Path.Combine(baseDirectory, "TimelineSkills")
            : timelineSkillsDirectory;
        PacksDirectory = string.IsNullOrWhiteSpace(packsDirectory)
            ? Path.Combine(baseDirectory, "Packs")
            : packsDirectory;
        OfficialPackDirectory = string.IsNullOrWhiteSpace(officialPackDirectory)
            ? Path.Combine(PacksDirectory, "_official")
            : officialPackDirectory;

        // 开发布局把日志集中到 `Output/<配置>/Log/<角色>/`（宿主与模拟器各一份，避免两个进程写同一份文件）；
        // 真机布局仍落在插件目录下的 `Log`。具体路径由启动链算好传进来，`App` 不猜自己跑在哪。
        var runtimeOptions = services.GetService<CoreRuntimeOptions>();
        var enableFileLogging = runtimeOptions?.EnableFileLogging ?? true;
        var enableCombatLog = runtimeOptions?.EnableCombatLog ?? true;

        var logDir = logDirectory ?? Path.Combine(baseDirectory, "Log");
        LogDirectory = logDir;
        var versionInfo = services.GetService<CoreVersionInfo>() ?? CoreVersionInfo.Create();
        var pluginInterface = services.GetService<IDalamudPluginInterface>();
        var logHeader = versionInfo.FormatLogHeader(
            CoreEntry.DescribeBuildUtc(baseDirectory, pluginInterface?.AssemblyLocation?.FullName));
        CoreLogger.Initialize(logDir, enableFileLogging, logHeader);
        CoreLogger.SetDalamudLog(services.GetRequiredService<IPluginLog>());
        if (enableCombatLog)
        {
            var combatLogSession = services.GetService<CombatLogSession>();
            if (combatLogSession is not null)
                combatLogSession.SetDefaultCoreVersion(services.GetService<CoreVersionInfo>()?.DisplayText);
            CombatLog.SetCurrent(combatLogSession);
        }
        else
        {
            CombatLog.ClearCurrent();
        }
        // 详细日志是持久化设置：上次开着，这次启动就得接着开——不然用户会遇到
        // "我明明勾了，重启之后日志里的 Debug 细节又没了"。
        if (services.GetRequiredService<Configuration>().CombatRoutine.VerboseLog)
            CoreLogger.SetMinimumLevel(LogLevel.Debug);
        CoreLogger.Info($"CoreLogger initialized at {logDir}");

        // 框架线程调度器：显式标记“当前线程就是框架线程”，Post / SwitchToFrameworkThread 才有目标。
        // 刻意不安装任何 SynchronizationContext——不再有 ambient 上下文可被 await 捕获，
        // 也就不会出现“续体等着被排空、排空线程却正阻塞在同步等待上”的死锁。
        services.GetRequiredService<FrameworkDispatcher>().MarkFrameworkThread();
        CoreLogger.Info("FrameworkDispatcher framework thread marked");

        // 收集所有 IFrameworkUpdate，按 Priority 排序（启动时读一次，缓存），每帧按序调用。
        _updates = CollectUpdates(
            services.GetServices<IFrameworkUpdate>(),
            services.GetServices<IFrameworkUpdateSuppression>());

        // 唯一的 IFramework.Update 入口。
        services.GetRequiredService<IFramework>().Update += OnFrameworkUpdate;
    }

    // Priority：越小越先执行。
    private static int GetUpdatePriority(IFrameworkUpdate update) => update.Priority;

    // 收集并按 Priority 排序每帧服务（剔除环境声明抑制的服务）。
    // 在实例化后过滤而非扫描 ServiceDescriptor：工厂描述符不记录实现类型，预解析试探又会触发构造函数副作用。
    // 独立成纯方法便于无头测试验证过滤与排序，避免污染 App 全局静态状态。
    public static IFrameworkUpdate[] CollectUpdates(
        IEnumerable<IFrameworkUpdate> updates,
        IEnumerable<IFrameworkUpdateSuppression> suppressions)
    {
        var suppressed = suppressions.Select(suppression => suppression.ServiceType).ToHashSet();

        return updates
            .Where(update => !suppressed.Contains(update.GetType()))
            .OrderBy(GetUpdatePriority)
            .ToArray();
    }

    // 逐项派发并隔离单个服务异常，避免冒泡出 OnFrameworkUpdate 导致同帧后续每帧服务被跳过。
    // 异常处理交给 onFailure 回调，便于单测直接断言故障服务。
    internal static void RunUpdates(IFrameworkUpdate[] updates, Action<IFrameworkUpdate, Exception> onFailure)
    {
        // 唯一框架派发入口：每次派发开启一个 Update 作用域并分配单调序号；即使采样毫秒相同也各自独立。
        // 重入派发直接返回，不开启新作用域、不重置配额（防止回调内再次触发框架更新时同帧发第二次请求）。
        if (!FrameworkUpdateScope.TryEnterPipeline(out var lease))
            return;
        try
        {
            foreach (var update in updates)
            {
                try
                {
                    update.OnFrameworkUpdate();
                }
                catch (Exception exception)
                {
                    // 各发布者（CombatRoutineService/DutyFlowService）已在自身 try/catch 内作废各自槽位；
                    // 此处不再无差别清槽，避免 UI/浮层等无关服务异常抹掉本帧有效的战斗运动或副本流程发布。
                    onFailure(update, exception);
                }
            }
        }
        finally
        {
            // 作用域 finally 封闭：无论正常返回还是异常，残留发布槽都不会带到下一次 Update。
            lease.Dispose();
        }
    }

    internal static void Shutdown()
    {
        var services = _services;
        _updates = null;
        _localization = null;

        // 调度器无需卸载：它没有装载任何线程状态，标记的线程 id 随进程内的 Shutdown 一起失效。
        try
        {
            if (services is not null)
            {
                try
                {
                    if (services.GetService<IFramework>() is { } framework)
                        framework.Update -= OnFrameworkUpdate;
                }
                catch (Exception exception)
                {
                    CoreLogger.Warning($"Failed to detach IFramework.Update during shutdown: {exception.Message}");
                }

                // 释放容器：单例（TimerManager / WebServer / RotationManager 等）按注册逆序 Dispose（均为幂等）。
                // 放在 CoreLogger.Shutdown() 之前，确保释放期间产生的日志仍可正常落盘。
                try
                {
                    if (services is IDisposable disposableProvider)
                        disposableProvider.Dispose();
                }
                catch (Exception exception)
                {
                    CoreLogger.Warning($"Failed to dispose service provider during shutdown: {exception.Message}");
                }
            }
        }
        finally
        {
            _services = null;
            BaseDirectory = string.Empty;
            CoreDirectory = string.Empty;
            ResourcesDirectory = string.Empty;
            TimelineSkillsDirectory = string.Empty;
            PacksDirectory = string.Empty;
            OfficialPackDirectory = string.Empty;
            LogDirectory = string.Empty;
            CombatLog.ClearCurrent();
            CoreLogger.Shutdown();
        }
    }

    private static void OnFrameworkUpdate(IFramework framework)
    {
        if (_updates == null) return;
        RunUpdates(_updates, static (update, exception) =>
            CoreLogger.Error($"Framework update {update.GetType().Name} threw: {exception}"));
    }
}
