using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using AEAssist4.CombatRoutine;
using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.OnlineData;
using AEAssist4.Framework.Services;
using AEAssist4.Framework.Windows;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4;

// Core 入口点：Plugin 路径由 Dalamud 服务构造，Simulator/测试路径预注册服务集合；
// 完成模块注册、窗口注册与生命周期绑定。
public class CoreEntry : IDisposable
{
    private readonly IWindowHost? _windowHost;
    private readonly MainWindow? _mainWindow;
    private readonly MainWindowDock? _mainWindowDock;
    private readonly IUiOverlayRenderer[]? _overlayRenderers;
    private readonly IUiBuilder? _uiBuilder;
    private readonly UiFontHandles? _uiFonts;
    private readonly HostWindowSwitchboard? _hostWindows;
    private readonly IWorldProbe? _worldProbe;
    private readonly OnlineDataCenter? _onlineData;
    private readonly EnemyAoeRecorder? _aoeRecorder;
    private bool _appInitialized;
    private bool _uiSubscribed;
    private bool _disposed;

    private CoreEntry(IServiceProvider provider, bool startOnlineData)
    {
        try
        {
            var pluginInterface = provider.GetRequiredService<IDalamudPluginInterface>();
            var layout = provider.GetRequiredService<RuntimePathLayout>();

            // 先初始化全局静态门面 App，确保模块 OnSelected() 可安全访问 App.Services / CoreLogger / FrameworkDispatcher。
            App.Initialize(
                provider,
                layout.RuntimeRoot,
                layout.LogDirectory,
                layout.CoreDirectory,
                layout.ResourcesDirectory,
                layout.TimelineSkillsDirectory,
                layout.PacksDirectory,
                layout.OfficialPackDirectory);
            _appInitialized = true;

            // 模块统一从容器收集（各 IModuleStartup / [Module] 已注册自身为 IModule）。
            var moduleManager = provider.GetRequiredService<ModuleManager>();
            foreach (var module in provider.GetServices<IModule>())
                moduleManager.Register(module);
            moduleManager.Initialize();

            // 探针未注册时显式告警，避免与"未输出 WORLD 行"混淆；摘要须在 App.Shutdown 关闭日志前 Flush。
            _worldProbe = provider.GetService<IWorldProbe>();
            // 生成器扫不到 `[Service]` 时不会报错，钩子为空、探针静静不注册——那会让"日志里没有 WORLD 行"
            // 和"这版根本没编进探针"长得一模一样。显式留一条 WRN，把这两种情况分开。
            if (_worldProbe is null)
                CoreLogger.Warning("World probe is not registered; no WORLD diagnostics will be written.");

            // 调试 RPC 默认关闭，引导期异常须兜底吞掉，避免端口绑定失败导致插件加载失败。
            try
            {
                var debugRpc = provider.GetRequiredService<DebugRpcServer>();
                if (provider.GetRequiredService<Configuration>().DebugRpc.Enabled)
                    debugRpc.Start();
            }
            catch (Exception exception)
            {
                CoreLogger.Warning($"Debug RPC could not be initialized: {exception.Message}");
            }

            // 窗口壳通过 IWindowHost 隔离（WindowSystem.Draw 在 Dalamud 进程外阻塞），此处统一注册主窗口、恢复图标与设置窗口。
            _windowHost = provider.GetRequiredService<IWindowHost>();
            _mainWindow = provider.GetRequiredService<MainWindow>();
            _mainWindowDock = provider.GetRequiredService<MainWindowDock>();
            _windowHost.Add(_mainWindow);
            // 主界面关闭后留下的 AE2Logo 小图标；点击它把主界面恢复回来。
            _windowHost.Add(_mainWindowDock);

            // 动态浮层不是静态 Window 子类（窗格数量由运行期数据决定）：各模块经 IUiOverlayRenderer 暴露，
            // CoreEntry 按容器集合统一订阅到 IUiBuilder.Draw，避免核心入口与框架窗口层耦合具体业务模块。
            _overlayRenderers = provider.GetServices<IUiOverlayRenderer>().ToArray();

            _uiBuilder = provider.GetRequiredService<IUiBuilder>();
            // 小字号字体：单独烘焙后原尺寸绘制，小字才不发虚。
            _uiFonts = UiFontHandles.TryCreate(_uiBuilder);
            // 只有真机才有字体图集；也只有真机才需要直接读系统鼠标键（点在游戏画面上的那一下 ImGui 收不到）。
            AEAssist4.ImGuiEx.Primitives.UiMouse.NativeClicksEnabled = _uiFonts is not null;
            // 毛玻璃同理：只有真机的渲染器认"模糊背后画面"这条绘制回调。
            AEAssist4.ImGuiEx.Effects.UiGlass.Supported = _uiFonts is not null;
            var glassConfig = provider.GetService<Configuration>();
            AEAssist4.ImGuiEx.Primitives.UiWindow.KeepInViewport = glassConfig?.KeepWindowsInScreen ?? true;
            AEAssist4.ImGuiEx.Effects.UiGlass.Enabled = glassConfig?.GlassEffect ?? true;
            AEAssist4.ImGuiEx.Effects.UiGlass.Opacity = glassConfig?.GlassOpacity ?? AEAssist4.ImGuiEx.Effects.UiGlass.WindowSurfaceAlpha;
            AEAssist4.ImGuiEx.Effects.UiGlass.PanelOpacity = glassConfig?.GlassPanelOpacity ?? AEAssist4.ImGuiEx.Effects.UiGlass.PanelSurfaceAlpha;
            AEAssist4.ImGuiEx.Effects.UiGlass.CardOpacity = glassConfig?.GlassCardOpacity ?? AEAssist4.ImGuiEx.Effects.UiGlass.CardSurfaceAlpha;
            AEAssist4.ImGuiEx.Effects.UiGlass.Blur = glassConfig?.GlassBlur ?? AEAssist4.ImGuiEx.Effects.UiGlass.DefaultBlur;
            // 先置位再逐项挂接：若中途任一订阅抛错，ReleaseCoreResources 仍能安全解绑已成功挂接的委托（C# 事件 -= 未挂接委托是无害空操作）。
            _uiSubscribed = true;
            _hostWindows = provider.GetService<HostWindowSwitchboard>();
            var hudEdit = provider.GetService<HudEditModeService>();
            _hostWindows?.Attach(OpenMainUi, OpenConfigUi, () => _mainWindow?.IsOpen ?? false,
                () => _mainWindow?.SettingsShowing ?? false);
            if (_hostWindows is not null && _mainWindow is not null)
                _hostWindows.AttachExtensions(_mainWindow.NavigateTo, () => hudEdit?.Toggle(), () => hudEdit?.IsActive ?? false);
            _uiBuilder.Draw += _windowHost.Draw;
            foreach (var overlayRenderer in _overlayRenderers)
                _uiBuilder.Draw += overlayRenderer.Draw;
            _uiBuilder.OpenConfigUi += OpenConfigUi;
            _uiBuilder.OpenMainUi += OpenMainUi;

            // 加载后不自动弹出主窗口：屏幕上已有状态胶囊与恢复图标两个入口，窗口由用户自己决定开不开。

            // 注册宿主斜杠命令（/ae、/ae hub、/ae start、/ae pause、/ae stop、/ae config、/ae target、/ae log）；容器销毁时自动注销。
            provider.GetRequiredService<HostCommandService>().Register();

            // 模拟器使用固定战斗输入；线上刷新只随实际插件实例启动。
            if (startOnlineData)
            {
                _onlineData = provider.GetRequiredService<OnlineDataCenter>();
                _onlineData.Start();
                provider.GetRequiredService<GitHubContributorsService>().OnlineFetchEnabled = true;
                _aoeRecorder = provider.GetRequiredService<EnemyAoeRecorder>();
                ObserveStartupTask("EnemyAoeRecorder.Start", _aoeRecorder.Start());
            }

            var versionInfo = provider.GetRequiredService<CoreVersionInfo>();
            var commitSegment = string.IsNullOrWhiteSpace(versionInfo.GitCommit) ? string.Empty : $", commit: {versionInfo.GitCommit}";
            CoreLogger.Info($"AEAssist4 initialized: {pluginInterface.Manifest.Name}, version: {versionInfo.DisplayText}{commitSegment}, baseDir: {layout.RuntimeRoot}, coreDir: {layout.CoreDirectory}, logDir: {layout.LogDirectory}, buildUtc: {DescribeBuildUtc(layout.RuntimeRoot, pluginInterface.AssemblyLocation?.FullName)}");
        }
        catch
        {
            CleanupOnInitializeFailure(provider);
            throw;
        }
    }

    // Dalamud 插件入口路径：由 Plugin 构造函数转发 22 项 Dalamud 服务，组装 IDalamudHost 并构建完整容器。
    public static IDisposable Initialize(
        IDalamudPluginInterface pluginInterface,
        ICommandManager commandManager,
        IFramework framework,
        IClientState clientState,
        IPlayerState playerState,
        IDataManager dataManager,
        ITextureProvider textureProvider,
        IPluginLog log,
        IObjectTable objectTable,
        IPartyList partyList,
        ITargetManager targetManager,
        ICondition condition,
        IJobGauges jobGauges,
        IChatGui chatGui,
        IToastGui toastGui,
        IBuddyList buddyList,
        IKeyState keyState,
        IGameInteropProvider gameInteropProvider,
        IDutyState dutyState,
        IDtrBar dtrBar,
        IGameConfig gameConfig,
        ISigScanner sigScanner)
    {
        var host = new DalamudServiceHost(pluginInterface, commandManager, framework,
            clientState, playerState, dataManager, textureProvider, log,
            objectTable, partyList, targetManager, condition, jobGauges,
            chatGui, toastGui, buddyList, keyState, gameInteropProvider, dutyState, dtrBar, gameConfig, sigScanner);
        var provider = ServiceRegistrar.Build(host);
        return new CoreEntry(provider, startOnlineData: true);
    }

    // Simulator 路径：宿主已预注册 IDalamudHost 到 collection。
    // Core 先注册全部默认服务，再执行 overrides 回调（Simulator 替换 Mock），最后 Build。
    public static IDisposable Initialize(IServiceCollection services, Action<IServiceCollection>? overrides = null)
    {
        ServiceRegistrar.Register(services);
        overrides?.Invoke(services);
        var provider = services.BuildServiceProvider();
        return new CoreEntry(provider, startOnlineData: false);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        try
        {
            ReleaseCoreResources(flushWorldProbe: true);
            CoreLogger.Info("AEAssist4 disposed");
        }
        finally
        {
            App.Shutdown();
        }
    }

    private void CleanupOnInitializeFailure(IServiceProvider provider)
    {
        _disposed = true;
        ReleaseCoreResources(flushWorldProbe: false);
        if (_appInitialized)
        {
            SafeCleanup("App.Shutdown", App.Shutdown);
        }
        else if (provider is IDisposable disposableProvider)
        {
            SafeCleanup("ServiceProvider.Dispose", disposableProvider.Dispose);
        }
    }

    private void ReleaseCoreResources(bool flushWorldProbe)
    {
        SafeCleanup("UiFonts.Dispose", () => _uiFonts?.Dispose());
        if (_uiSubscribed && _uiBuilder is not null)
        {
            _uiSubscribed = false;
            SafeCleanup("UiBuilder.Unsubscribe", () =>
            {
                if (_windowHost is not null)
                    _uiBuilder.Draw -= _windowHost.Draw;
                if (_overlayRenderers is not null)
                {
                    foreach (var overlayRenderer in _overlayRenderers)
                        _uiBuilder.Draw -= overlayRenderer.Draw;
                }
                _hostWindows?.Detach();
                AEAssist4.ImGuiEx.Primitives.UiMouse.NativeClicksEnabled = false;
                AEAssist4.ImGuiEx.Primitives.UiWindow.KeepInViewport = true;
                AEAssist4.ImGuiEx.Effects.UiGlass.Supported = false;
                AEAssist4.ImGuiEx.Effects.UiGlass.Enabled = true;
                AEAssist4.ImGuiEx.Effects.UiGlass.Opacity = AEAssist4.ImGuiEx.Effects.UiGlass.WindowSurfaceAlpha;
                AEAssist4.ImGuiEx.Effects.UiGlass.PanelOpacity = AEAssist4.ImGuiEx.Effects.UiGlass.PanelSurfaceAlpha;
                AEAssist4.ImGuiEx.Effects.UiGlass.CardOpacity = AEAssist4.ImGuiEx.Effects.UiGlass.CardSurfaceAlpha;
                AEAssist4.ImGuiEx.Effects.UiGlass.Blur = AEAssist4.ImGuiEx.Effects.UiGlass.DefaultBlur;
                _uiBuilder.OpenConfigUi -= OpenConfigUi;
                _uiBuilder.OpenMainUi -= OpenMainUi;
            });
        }

        if (_windowHost is not null)
            SafeCleanup("WindowHost.RemoveAll", _windowHost.RemoveAll);
        // 提前于 App.Shutdown 释放，以便退出超时/异常警告仍能写入尚未关闭的 CoreLogger；二者 Dispose 均幂等。
        if (_aoeRecorder is not null)
            SafeCleanup("EnemyAoeRecorder.Dispose", _aoeRecorder.Dispose);
        if (_onlineData is not null)
            SafeCleanup("OnlineDataCenter.Dispose", _onlineData.Dispose);

        // 探针摘要：一份会话的逐动作读数范围比逐行日志更容易对照模拟器。
        // 它自己吞异常——一个诊断旁路不许有能力挡住卸载路径。
        if (flushWorldProbe && _worldProbe is not null)
            SafeCleanup("WorldProbe.FlushSummary", _worldProbe.FlushSummary);
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "AEAssist4",
        "AEAS0010",
        Justification = "Attaches a fault-only observer to a startup ContextFreeTask without blocking the framework thread.")]
    private static void ObserveStartupTask(string step, AEAssist4.Framework.Async.ContextFreeTask task)
    {
        var rawTask = task.AsTask();
        if (rawTask.IsCompleted)
        {
            if (rawTask.IsFaulted)
                CoreLogger.Warning($"Core startup step '{step}' failed: {rawTask.Exception?.GetBaseException().Message}");
            return;
        }

        _ = rawTask.ContinueWith(
            completed => CoreLogger.Warning($"Core startup step '{step}' failed: {completed.Exception?.GetBaseException().Message}"),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private static void SafeCleanup(string step, Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            CoreLogger.Warning($"Core cleanup step '{step}' failed: {exception}");
        }
    }

    private void OpenConfigUi()
    {
        // 再点一次就关上：卫月插件安装器里的"设置"按钮、设置面板里的入口都走这里，都是开关而不是只开不关。
        // 宿主设置现在是主窗口里的一页。
        _mainWindow?.ToggleSettings();
    }

    private void OpenMainUi()
    {
        if (_mainWindow is not null)
            _mainWindow.IsOpen = !_mainWindow.IsOpen;
    }

    // 解析当前 Core 产物文件路径：委托 RuntimePathLayout 定位平铺 `AEAssist4.dll` 或旧式 `Core/AEAssist4.dll`。
    internal static string? ResolveAssemblyFilePath(string? baseDir, string? assemblyLocation)
        => RuntimePathLayout.ResolveCoreAssemblyFilePath(baseDir, assemblyLocation);

    // 构建时间戳：真机上"这次跑的是哪一版"最便宜的判据，复用 ResolveAssemblyFilePath 的路径解析策略。
    internal static string DescribeBuildUtc(string baseDir, string? loaderLocation)
    {
        try
        {
            var location = ResolveAssemblyFilePath(baseDir, loaderLocation);
            return string.IsNullOrEmpty(location)
                ? "-"
                : File.GetLastWriteTimeUtc(location).ToString("O");
        }
        catch (Exception)
        {
            return "-";
        }
    }
}
