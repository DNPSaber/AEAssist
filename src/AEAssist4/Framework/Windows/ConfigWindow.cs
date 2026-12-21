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
    private readonly IMemApiTextures _textures;
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly DebugRpcServer _debugRpc;
    private readonly DebugRpcState _debugRpcState;
    private readonly ILocalization _localization;
    private readonly WaymarkPeerDiscoveryService _waymarkPeers;
    private readonly CombatLogToolsLauncher _logTools;
    private readonly RuntimePathLayout? _pathLayout;
    private readonly Card _debugRpcCard;
    private readonly Card _probeCard;
    private readonly Card _waymarkPeersCard;
    private readonly Card _combatLogCard;
    private string? _combatLogActionStatus;

    public ConfigWindow(
        Configuration configuration,
        IMemApiIcon icons,
        IMemApiTextures textures,
        IDalamudPluginInterface pluginInterface,
        DebugRpcServer debugRpc,
        DebugRpcState debugRpcState,
        ILocalization localization,
        WaymarkPeerDiscoveryService waymarkPeers,
        CombatLogToolsLauncher? logTools = null,
        RuntimePathLayout? pathLayout = null)
    {
        _configuration = configuration;
        _icons = icons;
        _textures = textures;
        _pluginInterface = pluginInterface;
        _debugRpc = debugRpc;
        _debugRpcState = debugRpcState;
        _localization = localization;
        _waymarkPeers = waymarkPeers;
        _logTools = logTools ?? new CombatLogToolsLauncher();
        _pathLayout = pathLayout;

        _debugRpcCard = new Card { Id = "##cfg-debug-rpc", ContentsAction = DrawDebugRpcSection };
        _probeCard = new Card { Id = "##cfg-probe", ContentsAction = DrawProbeSection };
        _waymarkPeersCard = new Card { Id = "##cfg-waymark-peers", ContentsAction = DrawWaymarkPeersSection };
        _combatLogCard = new Card { Id = "##cfg-combat-log", ContentsAction = DrawCombatLogSection };
    }

    /// <summary>画在主窗口右侧内容区里；滚动、毛玻璃由外层容器负责。</summary>
    public void DrawContent()
    {
        UiText.Label(_localization.Translate("config.window_title")); // AEAssist4 设置
        UiLayout.Placeholder(new Vector2(1f, 4f * Dalamud.Interface.Utility.ImGuiHelpers.GlobalScale));
        // 一节一张卡片，和其余页面同一套排版。
        _debugRpcCard.Draw();
        _probeCard.Draw();
        _waymarkPeersCard.Draw();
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
        if (ConfigCheckbox.Draw(App.Loc("config.probe_enabled"), ref probeEnabled)) // 记录世界探针日志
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
        if (ConfigCheckbox.Draw(_localization.Translate("config.waymark_peers_enabled"), ref discoveryEnabled)) // 启用查询与自动应答
        {
            settings.Enabled = discoveryEnabled;
            _configuration.Save(_pluginInterface);
        }

        using (UiLayout.Disabled(!settings.Enabled))
        {
            var autoQuery = settings.AutoQueryOnDutyStart;
            if (ConfigCheckbox.Draw(_localization.Translate("config.waymark_peers_auto_query_on_duty_start"), ref autoQuery)) // 进本限制圈解除时自动查询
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

    // 战斗日志：提供打开日志目录与一键打包最近 10 场战斗日志的快捷入口，方便排障反馈。
    private void DrawCombatLogSection()
    {
        UiText.Label(App.Loc("config.combat_log_section")); // 战斗日志
        UiText.Wrapped(App.Loc("config.combat_log_hint")); // 按场次保存在 Log/combats，反馈问题时可一键打包最近 10 场。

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
        if (ScaledButton.Draw(App.Loc("config.combat_log_pack_recent"))) // 打包最近 10 场战斗日志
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
        UiText.Label(App.Loc("config.debug_rpc_section")); // 调试接口
        UiText.Wrapped(App.Loc("config.debug_rpc_hint")); // 在本地开启只读调试接口供排障用（默认关闭；端口与令牌见日志目录 debug-rpc.json）。

        var rpcEnabled = _configuration.DebugRpc.Enabled;
        if (ConfigCheckbox.Draw(App.Loc("config.debug_rpc_enabled"), ref rpcEnabled)) // 启用调试接口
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
        if (iconId == 0 || _textures.GetIcon(iconId) is not { } icon)
            return null;
        return new ImTextureID(icon.ImGuiHandle);
    }
}
