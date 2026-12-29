using System.Numerics;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin;

namespace AEAssist4.Framework.Windows;

// 宿主设置页：宿主级用户偏好。不再是一扇独立窗口，而是主窗口里的一页（`MainWindow.ToggleSettings` 切过来）；
// 类名沿用旧称。
[Service]
internal sealed class ConfigWindow
{
    // 同队图标排版尺寸（乘 GlobalScale 适应缩放）。
    private const float IconSize = 24f;

    private readonly Configuration _configuration;
    private readonly IMemApiIcon _icons;
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly DebugRpcServer _debugRpc;
    private readonly DebugRpcState _debugRpcState;
    private readonly ILocalization _localization;
    private readonly WaymarkPeerDiscoveryService _waymarkPeers;
    private readonly CombatLogToolsLauncher _logTools;
    private readonly RuntimePathLayout? _pathLayout;
    private readonly StudioToolsService? _studioTools;
    private readonly Card _debugRpcCard;
    private readonly Card _probeCard;
    private readonly Card _waymarkPeersCard;
    private readonly Card _combatLogCard;
    private readonly Card _storageAndToolsCard;
    private readonly Action _openLogDirAction;
    private readonly Action _openInstallDirAction;
    private readonly Action _openBundledPacksDirAction;
    private readonly Action _openBundledAcrDirAction;
    private readonly Action _openPacksDirAction;
    private readonly Action _openAcrDirAction;
    private readonly Action _openToolsDirAction;
    private string? _combatLogActionStatus;
    private string _dataRootInput;
    private string _lastSyncedDataRootOverride;
    private string? _cachedBundledPacksPath;
    private bool _cachedBundledPacksExists;
    private string? _cachedBundledAcrPath;
    private bool _cachedBundledAcrExists;
    private string? _cachedInstallDirPath;
    private string? _cachedInstallDirLabel;
    private string? _cachedDataDirPath;
    private string? _cachedDataDirLabel;
    private string? _cachedStorageLang;
    private string? _dataRootStatus;
    private bool _dataRootStatusIsError;

    public ConfigWindow(
        Configuration configuration,
        IMemApiIcon icons,
        IDalamudPluginInterface pluginInterface,
        DebugRpcServer debugRpc,
        DebugRpcState debugRpcState,
        ILocalization localization,
        WaymarkPeerDiscoveryService waymarkPeers,
        CombatLogToolsLauncher? logTools = null,
        RuntimePathLayout? pathLayout = null,
        StudioToolsService? studioTools = null)
    {
        _configuration = configuration;
        _icons = icons;
        _pluginInterface = pluginInterface;
        _debugRpc = debugRpc;
        _debugRpcState = debugRpcState;
        _localization = localization;
        _waymarkPeers = waymarkPeers;
        _logTools = logTools ?? new CombatLogToolsLauncher();
        _pathLayout = pathLayout;
        _studioTools = studioTools;
        _lastSyncedDataRootOverride = configuration.DataRootOverride ?? string.Empty;
        _dataRootInput = _lastSyncedDataRootOverride;

        _debugRpcCard = new Card { Id = "##cfg-debug-rpc", ContentsAction = DrawDebugRpcSection };
        _probeCard = new Card { Id = "##cfg-probe", ContentsAction = DrawProbeSection };
        _waymarkPeersCard = new Card { Id = "##cfg-waymark-peers", ContentsAction = DrawWaymarkPeersSection };
        _combatLogCard = new Card { Id = "##cfg-combat-log", ContentsAction = DrawCombatLogSection };
        _storageAndToolsCard = new Card { Id = "##cfg-storage-tools", ContentsAction = DrawStorageAndToolsSection };

        _openLogDirAction = () => OpenDirectorySafe(ResolveLogDirectory());
        _openInstallDirAction = () => OpenDirectorySafe(_pathLayout?.RuntimeRoot ?? App.BaseDirectory);
        _openBundledPacksDirAction = () => OpenExistingDirectorySafe(_pathLayout?.BundledPacksDirectory);
        _openBundledAcrDirAction = () => OpenExistingDirectorySafe(_pathLayout?.BundledAcrRootDirectory);
        _openPacksDirAction = () => OpenDirectorySafe(_pathLayout?.PacksDirectory ?? string.Empty);
        _openAcrDirAction = () => OpenDirectorySafe(_pathLayout?.AcrRootDirectory ?? string.Empty);
        _openToolsDirAction = () => OpenDirectorySafe(_pathLayout?.ToolsDirectory ?? _pathLayout?.TimelineSkillsDirectory ?? string.Empty);
    }

    /// <summary>画在主窗口右侧内容区里；滚动、毛玻璃由外层容器负责。</summary>
    public void DrawContent(bool embeddedHeader = false)
    {
        if (!embeddedHeader)
            PageScaffold.DrawHeader(_localization.Translate("config.window_title")); // AEAssist4 设置
        // 一节一张卡片，和其余页面同一套排版。
        _debugRpcCard.Draw();
        _probeCard.Draw();
        _waymarkPeersCard.Draw();
        _storageAndToolsCard.Draw();
        _combatLogCard.Draw();
    }

    // 世界探针：把 ACR 每帧看到的世界写进日志，用来对照/修正离线模拟环境。
    //
    // 与调试接口分开一节：那个是"现在是多少"的取数端点，这个是"刚才那几秒发生了什么"的落盘记录。
    // 开关改完立刻落盘，**当帧生效**（探针每次调用都重读配置，不需要重启）。
    private void DrawProbeSection()
    {
        // 配置文件可能没有这一段（或被人手动改成 null）：渲染路径不许因此崩，补一份默认值。
        _configuration.Probe ??= new ProbeSettings();
        UiText.Label(App.Loc("config.probe_section")); // 世界探针
        UiText.Wrapped(App.Loc("config.probe_hint")); // 将每帧战斗状态（WORLD 行）写入日志，仅排障时开启（默认关闭）。

        var probeEnabled = _configuration.Probe.Enabled;
        if (ConfigCheckbox.Draw(SettingSearch.Label("config.probe_enabled"), ref probeEnabled)) // 记录世界探针日志
        {
            _configuration.Probe.Enabled = probeEnabled;
            _configuration.Save(_pluginInterface);
        }
    }

    // 标点侧信道查同款：默认关闭，开启后支持查询与自动应答、标点自动还原及进本开圈自动查询。
    private void DrawWaymarkPeersSection()
    {
        _configuration.WaymarkPeerDiscovery ??= new WaymarkPeerDiscoverySettings();
        var settings = _configuration.WaymarkPeerDiscovery;

        UiText.Label(_localization.Translate("config.waymark_peers_section")); // 查询同队AE用户
        UiText.Wrapped(_localization.Translate("config.waymark_peers_hint")); // 默认关闭。仅副本脱战时可用，关闭后既不发起也不应答他人查询；结果仅显示在本地聊天栏。

        var discoveryEnabled = settings.Enabled;
        if (ConfigCheckbox.Draw(SettingSearch.Label("config.waymark_peers_enabled"), ref discoveryEnabled)) // 启用查询与自动应答
        {
            settings.Enabled = discoveryEnabled;
            _configuration.Save(_pluginInterface);
        }

        using (UiLayout.Disabled(!settings.Enabled))
        {
            var autoQuery = settings.AutoQueryOnDutyStart;
            if (ConfigCheckbox.Draw(SettingSearch.Label("config.waymark_peers_auto_query_on_duty_start"), ref autoQuery)) // 进本限制圈解除时自动查询
            {
                settings.AutoQueryOnDutyStart = autoQuery;
                _configuration.Save(_pluginInterface);
            }
        }

        if (_waymarkPeers.LastResult is { } last)
        {
            if (last.Peers.Count == 0)
            {
                UiText.Wrapped(_localization.Translate("waymark_peers.result_summary", 0)); // 队伍中共有{0}名AE用户与你一同战斗
            }
            else
            {
                UiText.Wrapped(_localization.Translate("waymark_peers.result_summary_header", last.Peers.Count)); // 队伍中共有{0}名AE用户与你一同战斗：
                for (var i = 0; i < last.Peers.Count; i++)
                {
                    var peer = last.Peers[i];
                    if (TryGetJobIconHandle(peer.JobRowId) is { } handle && !string.IsNullOrWhiteSpace(peer.Name))
                    {
                        UiImage.Scaled(handle, IconSize);
                        UiLayout.SameLine();
                        UiText.Label(peer.Name);
                    }
                    else
                        UiText.Wrapped(peer.DisplayName);
                }
            }
        }
        else
        {
            UiText.Wrapped(_localization.Translate("config.waymark_peers_no_result")); // 当前副本尚未执行过标点查询
        }
    }

    // 数据目录与独立编辑器工具：展示安装目录与持久化用户数据目录，支持 DataRootOverride 与按需下载 AEAssist4-Tools.zip。
    private void DrawStorageAndToolsSection()
    {
        UiText.Label(App.Loc("config.storage_section")); // 数据目录与编辑器工具
        UiText.Wrapped(App.Loc("config.storage_hint")); // 插件采用双层目录：内置资源随安装包提供（只读），个人修改与外部资源保存在用户数据目录。

        var installDir = _pathLayout?.RuntimeRoot ?? App.BaseDirectory;
        var dataRootDir = _pathLayout?.EffectiveDataRootDirectory ?? string.Empty;
        var installHint = App.Loc("config.storage_open_install_hint"); // 本地修改在下次更新时会被覆盖；如需自定义请改到下方用户数据目录。
        if (!string.Equals(_cachedStorageLang, installHint, StringComparison.Ordinal))
        {
            _cachedStorageLang = installHint;
            _cachedInstallDirLabel = null;
            _cachedDataDirLabel = null;
        }
        if (_cachedInstallDirLabel is null || !string.Equals(_cachedInstallDirPath, installDir, StringComparison.Ordinal))
        {
            _cachedInstallDirPath = installDir;
            _cachedInstallDirLabel = App.Loc("config.storage_install_dir", installDir); // 安装目录：{0}
        }
        if (_cachedDataDirLabel is null || !string.Equals(_cachedDataDirPath, dataRootDir, StringComparison.Ordinal))
        {
            _cachedDataDirPath = dataRootDir;
            _cachedDataDirLabel = App.Loc("config.storage_data_dir", dataRootDir); // 用户数据目录：{0}
        }

        UiLayout.Spacer();
        UiText.Disabled(_cachedInstallDirLabel);
        UiText.Wrapped(App.Loc("config.storage_install_hint")); // 只读内置基线；本地修改在下次更新时会被覆盖，如需自定义请放到下方用户数据目录。
        if (ScaledButton.Draw(App.Loc("config.storage_open_install"))) // 打开安装目录
            _openInstallDirAction();
        UiTooltip.ForLast(installHint);
        if (HasCachedDirectory(_pathLayout?.BundledPacksDirectory, ref _cachedBundledPacksPath, ref _cachedBundledPacksExists))
        {
            UiLayout.SameLine();
            if (ScaledButton.Draw(App.Loc("config.storage_open_bundled_packs"))) // 内置内容包
                _openBundledPacksDirAction();
            UiTooltip.ForLast(installHint);
        }
        if (HasCachedDirectory(_pathLayout?.BundledAcrRootDirectory, ref _cachedBundledAcrPath, ref _cachedBundledAcrExists))
        {
            UiLayout.SameLine();
            if (ScaledButton.Draw(App.Loc("config.storage_open_bundled_acr"))) // 内置 ACR
                _openBundledAcrDirAction();
            UiTooltip.ForLast(installHint);
        }

        UiLayout.Spacer();
        UiText.Disabled(_cachedDataDirLabel);
        UiText.Wrapped(App.Loc("config.storage_data_hint")); // 可写持久化，更新时保留；无自定义内容时子目录为空属正常。
        if (ScaledButton.Draw(App.Loc("config.storage_open_log"))) // 日志
            _openLogDirAction();
        UiLayout.SameLine();
        if (ScaledButton.Draw(App.Loc("config.storage_open_packs"))) // 内容包
            _openPacksDirAction();
        UiLayout.SameLine();
        if (ScaledButton.Draw(App.Loc("config.storage_open_acr"))) // ACR
            _openAcrDirAction();
        UiLayout.SameLine();
        if (ScaledButton.Draw(App.Loc("config.storage_open_tools"))) // 编辑器工具
            _openToolsDirAction();

        var currentOverride = _configuration.DataRootOverride ?? string.Empty;
        if (!string.Equals(currentOverride, _lastSyncedDataRootOverride, StringComparison.Ordinal))
        {
            _lastSyncedDataRootOverride = currentOverride;
            _dataRootInput = currentOverride;
        }

        UiLayout.Spacer();
        var dataRootLabel = SettingSearch.Label("config.storage_override_label") + "##DataRootOverride"; // 自定义数据根目录
        using (UiLayout.WithLabeledItemWidth(320f, dataRootLabel))
            _ = UiInput.Text(dataRootLabel, ref _dataRootInput, 512);
        UiTooltip.ForLast(App.Loc("config.storage_override_hint")); // 留空使用默认 pluginConfigs/AEAssist4/；填入绝对路径后重载插件生效。

        if (ScaledButton.Draw(App.Loc("config.storage_save_btn"))) // 保存路径
        {
            var trimmed = _dataRootInput.Trim();
            if (trimmed.Length > 0 && RuntimePathLayout.TryNormalizeRootedDirectory(trimmed) is null)
            {
                _dataRootStatus = App.Loc("config.storage_override_invalid"); // 请输入有效的绝对路径，或留空以恢复默认。
                _dataRootStatusIsError = true;
            }
            else
            {
                _configuration.DataRootOverride = trimmed;
                _lastSyncedDataRootOverride = trimmed;
                _configuration.Save(_pluginInterface);
                _dataRootStatus = App.Loc("config.storage_override_saved"); // 已保存；重载插件后生效。
                _dataRootStatusIsError = false;
            }
        }

        UiLayout.SameLine();
        if (ScaledButton.Draw(App.Loc("config.storage_reset_btn"))) // 恢复默认
        {
            _dataRootInput = string.Empty;
            _lastSyncedDataRootOverride = string.Empty;
            _configuration.DataRootOverride = string.Empty;
            _configuration.Save(_pluginInterface);
            _dataRootStatus = App.Loc("config.storage_override_saved"); // 已保存；重载插件后生效。
            _dataRootStatusIsError = false;
        }

        if (!string.IsNullOrWhiteSpace(_dataRootStatus))
        {
            if (_dataRootStatusIsError)
                UiBanner.Error(_dataRootStatus);
            else
                UiBanner.Info(_dataRootStatus);
        }

        if (_studioTools is not null)
        {
            UiLayout.Divider();
            DrawStudioToolsStatus(_studioTools);
        }
    }

    private static void DrawStudioToolsStatus(StudioToolsService studioTools)
    {
        var snap = studioTools.Snapshot;
        UiText.Label(App.Loc("config.tools_section")); // 外部编辑器工具
        UiLayout.SameLine();
        switch (snap.State)
        {
            case StudioToolsState.DevManaged:
                StatusBadge.Info(App.Loc("config.tools_status_dev")); // 开发模式
                break;
            case StudioToolsState.Installed:
                StatusBadge.Success(App.Loc("config.tools_status_installed", snap.InstalledVersion ?? "-")); // 已安装 v{0}
                break;
            case StudioToolsState.UpdateAvailable:
                StatusBadge.Warning(App.Loc("config.tools_status_update", snap.InstalledVersion ?? "-", snap.TargetVersion)); // 可更新 {0} -> {1}
                break;
            case StudioToolsState.Downloading:
                StatusBadge.Info(App.Loc("config.tools_status_downloading", (int)(snap.Progress01 * 100f))); // 下载中 {0}%
                break;
            case StudioToolsState.Failed:
                StatusBadge.Error(App.Loc("config.tools_status_failed")); // 安装失败
                break;
            default:
                StatusBadge.Warning(App.Loc("config.tools_status_missing")); // 未安装
                break;
        }

        if (snap.State == StudioToolsState.Failed && !string.IsNullOrWhiteSpace(snap.Error))
            UiBanner.Error(snap.Error);

        if (snap.State is StudioToolsState.NotInstalled or StudioToolsState.UpdateAvailable or StudioToolsState.Failed)
        {
            var btnLabel = snap.State == StudioToolsState.UpdateAvailable
                ? App.Loc("config.tools_update_btn") // 更新编辑器工具
                : App.Loc("config.tools_install_btn"); // 下载编辑器工具
            if (ScaledButton.Draw(btnLabel))
                studioTools.StartInstallOrUpdate();
        }
    }

    private static bool HasExistingDirectory(string? directory)
        => !string.IsNullOrWhiteSpace(directory) && Directory.Exists(directory);

    private static bool HasCachedDirectory(string? directory, ref string? cachedPath, ref bool cachedExists)
    {
        if (!string.Equals(cachedPath, directory, StringComparison.Ordinal))
        {
            cachedPath = directory;
            cachedExists = HasExistingDirectory(directory);
        }
        return cachedExists;
    }

    private void OpenExistingDirectorySafe(string? directory)
    {
        if (!HasExistingDirectory(directory))
            return;
        OpenDirectorySafe(directory!);
    }

    private void OpenDirectorySafe(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory))
            return;
        var result = _logTools.OpenLogDirectory(directory);
        _combatLogActionStatus = result.Ok
            ? null
            : App.Loc("config.combat_log_action_failed", result.Error ?? string.Empty); // 日志操作失败：{0}
    }

    // 战斗日志：提供打开日志目录与一键打包最近 10 场战斗日志及 10 份常规日志的快捷入口，方便排障反馈。
    private void DrawCombatLogSection()
    {
        UiText.Label(App.Loc("config.combat_log_section")); // 战斗日志
        UiText.Wrapped(App.Loc("config.combat_log_hint")); // 按场次保存在 Log/combats，反馈问题时可一键打包最近 10 场战斗日志与 10 份常规日志。

        if (ScaledButton.Draw(App.Loc("config.combat_log_open_dir"))) // 打开日志目录
        {
            var result = _logTools.OpenLogDirectory(ResolveLogDirectory());
            _combatLogActionStatus = result.Ok
                ? null
                : App.Loc("config.combat_log_action_failed", result.Error ?? string.Empty); // 日志操作失败：{0}
        }

        UiLayout.SameLine();
        DrawPackCombatLogsButton();

        if (!string.IsNullOrWhiteSpace(_combatLogActionStatus))
            UiBanner.Error(_combatLogActionStatus);
    }

    private void DrawPackCombatLogsButton()
    {
        if (ScaledButton.Draw(App.Loc("config.combat_log_pack_recent"))) // 打包最近 10 份日志
        {
            var result = _logTools.LaunchPackRecentLogs(
                ResolveLogDirectory(),
                ResolveRuntimeRoot(),
                ResolveCoreDirectory());
            _combatLogActionStatus = result.Ok
                ? null
                : App.Loc("config.combat_log_action_failed", result.Error ?? string.Empty); // 日志操作失败：{0}
        }
    }

    private string ResolveLogDirectory()
        => !string.IsNullOrWhiteSpace(_pathLayout?.LogDirectory)
            ? _pathLayout.LogDirectory
            : App.LogDirectory;

    private string? ResolveRuntimeRoot()
        => !string.IsNullOrWhiteSpace(_pathLayout?.RuntimeRoot)
            ? _pathLayout.RuntimeRoot
            : string.IsNullOrWhiteSpace(App.BaseDirectory)
                ? null
                : App.BaseDirectory;

    private string? ResolveCoreDirectory()
        => !string.IsNullOrWhiteSpace(_pathLayout?.CoreDirectory)
            ? _pathLayout.CoreDirectory
            : string.IsNullOrWhiteSpace(App.CoreDirectory)
                ? null
                : App.CoreDirectory;

    // 调试接口：一个只读的取数端点，默认关着。
    //
    // 开关改完**当帧**启停，而不是等重启：让"这是调试用的"变成"这是要重启才生效的"，
    // 会让最常见的用法（出问题了才打开）变成最麻烦的那一种。
    private void DrawDebugRpcSection()
    {
        _configuration.DebugRpc ??= new DebugRpcSettings();
        UiText.Label(App.Loc("config.debug_rpc_section")); // 调试接口
        UiText.Wrapped(App.Loc("config.debug_rpc_hint")); // 在本地开启只读调试接口供排障用（默认关闭；端口与令牌见日志目录 debug-rpc.json）。

        var rpcEnabled = _configuration.DebugRpc.Enabled;
        if (ConfigCheckbox.Draw(SettingSearch.Label("config.debug_rpc_enabled"), ref rpcEnabled)) // 启用调试接口
        {
            _configuration.DebugRpc.Enabled = rpcEnabled;
            _configuration.Save(_pluginInterface);
            if (rpcEnabled)
                _debugRpc.Start();
            else
                _debugRpc.Stop();
        }

        // 三态：绑失败（有原因）→ 开着且绑上了（给地址）→ 其余（关着）。
        // 绑失败排在前面：那时 `Bound` 也是 false，但它不是"关着"，读的人需要看到原因。
        var status = _debugRpcState.Status;
        if (status.FailureReason is { } reason)
            UiText.Wrapped(App.Loc("config.debug_rpc_failed", reason)); // 未能监听端口：{0}
        else if (status.Bound)
            UiText.Wrapped(App.Loc("config.debug_rpc_running", status.Url ?? string.Empty)); // 监听中：{0}
        else
            UiText.Wrapped(App.Loc("config.debug_rpc_stopped")); // 已关闭
    }

    // 取职业图标句柄；取不到返回 null（退回文本职业前缀展示）。
    private ImTextureID? TryGetJobIconHandle(uint jobRowId)
    {
        if (jobRowId == 0 || jobRowId > byte.MaxValue)
            return null;

        var iconId = _icons.GetJobIconIdByJob((byte)jobRowId);
        if (iconId == 0
            || !_icons.GetIconTexture((int)iconId, out var wrap)
            || wrap is null
            || wrap.Width <= 0)
        {
            return null;
        }
        return wrap.Handle;
    }
}
