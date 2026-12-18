using System.Numerics;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin;

namespace AEAssist4.Framework.Windows;

// 宿主设置页：宿主级用户偏好。不再是一扇独立窗口，而是主窗口里的一页（`MainWindow.ToggleSettings` 切过来）；
// 类名沿用旧称。
[Service]
internal sealed class ConfigWindow
{
    // 下拉与同队图标排版尺寸（乘 GlobalScale 适应缩放）。
    private const float IconSize = 24f;
    private const float ComboWidth = 320f;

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
    private readonly IOverlayStyleForceApplier _overlayStyleForceApplier;

    public ConfigWindow(
        Configuration configuration,
        IMemApiIcon icons,
        IMemApiTextures textures,
        IDalamudPluginInterface pluginInterface,
        DebugRpcServer debugRpc,
        DebugRpcState debugRpcState,
        ILocalization localization,
        WaymarkPeerDiscoveryService waymarkPeers,
        IOverlayStyleForceApplier overlayStyleForceApplier,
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
        _overlayStyleForceApplier = overlayStyleForceApplier;
    }

    /// <summary>画在主窗口右侧内容区里；滚动、毛玻璃由外层容器负责。</summary>
    public void DrawContent()
    {
        UiText.Label(_localization.Translate("config.window_title")); // AEAssist4 设置
        UiLayout.Placeholder(new Vector2(1f, 4f * Dalamud.Interface.Utility.ImGuiHelpers.GlobalScale));
        // 一节一张卡片，和其余页面同一套排版。
        Section("##cfg-language", _drawLanguage ??= DrawLanguageSection);
        Section("##cfg-appearance", _drawAppearance ??= DrawAppearanceSection);
        Section("##cfg-overlay-style", _drawOverlayStyle ??= DrawOverlayStyleSection);
        Section("##cfg-debug-rpc", _drawDebugRpc ??= DrawDebugRpcSection);
        Section("##cfg-probe", _drawProbe ??= DrawProbeSection);
        Section("##cfg-waymark-peers", _drawWaymarkPeers ??= DrawWaymarkPeersSection);
        Section("##cfg-combat-log", _drawCombatLog ??= DrawCombatLogSection);
    }

    private Action? _drawLanguage;
    private Action? _drawAppearance;
    private Action? _drawOverlayStyle;
    private Action? _drawDebugRpc;
    private Action? _drawProbe;
    private Action? _drawWaymarkPeers;
    private Action? _drawCombatLog;
    private Action? _drawPackCombatLogsButton;
    private string? _combatLogActionStatus;

    private static void Section(string id, Action content)
        => new Card { Id = id, ContentsAction = content }.Draw();
    // 界面语言：只改插件自己的文案，不动游戏语言。默认跟随游戏客户端（Dalamud `UiLanguage`）；
    // 显式选过之后写进配置，此后游戏语言变化不再覆盖它。
    private void DrawLanguageSection()
    {
        UiText.Label(App.Loc("config.language_section")); // 界面语言
        UiText.Wrapped(App.Loc("config.language_hint")); // 只影响插件界面文案，不改变游戏语言；默认跟随游戏客户端语言。

        var chosen = _configuration.UiLanguage;
        var changed = false;
        UiLayout.Width(ComboWidth, () =>
        {
            UiSelect.Combo(App.Loc("config.language_section"), LanguageLabel(chosen), () => // 界面语言
            {
                changed |= DrawLanguageOption(string.Empty, chosen); // 跟随系统
                changed |= DrawLanguageOption("zh-CN", chosen); // 中文（简体）
                changed |= DrawLanguageOption("en", chosen); // English
            });
        });

        if (!changed)
            return;

        // 语言是"看得见"的设置：改完立刻重载，等重启才生效会让人以为没生效。
        _configuration.Save(_pluginInterface);
        _localization.Reload();
    }

    // 界面效果：毛玻璃（窗口后面的游戏画面被模糊后透上来）与鼠标背景光。显卡吃紧或不喜欢时可以关掉，改完当帧生效。
    private void DrawAppearanceSection()
    {
        UiText.Label(App.Loc("config.appearance_section")); // 界面效果
        DrawDockIconSize();
        ConfigCheckbox.Draw(App.Loc("config.glass_effect"), _configuration.GlassEffect, enabled => // 毛玻璃背景与鼠标光
        {
            _configuration.GlassEffect = enabled;
            UiGlass.Enabled = enabled;
            _configuration.Save(_pluginInterface);
        });
        UiTooltip.ForLast(App.Loc("config.glass_effect_hint")); // 窗口和浮层后面的游戏画面会被模糊，鼠标停在窗口上时有一团淡光。关掉后恢复不透明底色。

        if (!_configuration.GlassEffect)
            return;

        // 两条滑杆拖动时当帧生效，松手才落盘（免得拖一下写几十次配置文件）。
        var window = _configuration.GlassOpacity;
        if (OpacitySlider(App.Loc("config.glass_opacity"), ref window)) // 窗口不透明度
        {
            _configuration.GlassOpacity = window;
            UiGlass.Opacity = window;
        }

        var panel = _configuration.GlassPanelOpacity;
        if (OpacitySlider(App.Loc("config.glass_panel_opacity"), ref panel)) // 浮层不透明度
        {
            _configuration.GlassPanelOpacity = panel;
            UiGlass.PanelOpacity = panel;
        }

        var card = _configuration.GlassCardOpacity;
        if (OpacitySlider(App.Loc("config.glass_card_opacity"), ref card)) // 卡片不透明度
        {
            _configuration.GlassCardOpacity = card;
            UiGlass.CardOpacity = card;
        }
        var blur = Math.Clamp(_configuration.GlassBlur, 0f, UiGlass.MaxBlur);
        if (UiInput.SliderFloat(App.Loc("config.glass_blur"), ref blur, 0f, UiGlass.MaxBlur, "%.1f")) // 模糊程度
        {
            _configuration.GlassBlur = blur;
            UiGlass.Blur = blur;
        }

        if (ImGui.IsItemDeactivatedAfterEdit())
            _configuration.Save(_pluginInterface);
        UiTooltip.ForLast(App.Loc("config.glass_blur_hint")); // 0 是不模糊（只是半透明），越大后面的画面越糊。

        if (ScaledButton.Draw($"{App.Loc("config.glass_reset")}##cfg-glass-reset")) // 恢复默认
        {
            _configuration.GlassOpacity = UiGlass.WindowSurfaceAlpha;
            _configuration.GlassPanelOpacity = UiGlass.PanelSurfaceAlpha;
            _configuration.GlassCardOpacity = UiGlass.CardSurfaceAlpha;
            _configuration.GlassBlur = UiGlass.DefaultBlur;
            UiGlass.Opacity = _configuration.GlassOpacity;
            UiGlass.PanelOpacity = _configuration.GlassPanelOpacity;
            UiGlass.CardOpacity = _configuration.GlassCardOpacity;
            UiGlass.Blur = _configuration.GlassBlur;
            _configuration.Save(_pluginInterface);
        }
    }

    private void DrawDockIconSize()
    {
        var label = App.Loc("config.dock_icon_size"); // 悬浮图标大小
        var reset = App.Loc("config.dock_icon_reset"); // 重置大小
        var style = ImGui.GetStyle();
        var scale = Dalamud.Interface.Utility.ImGuiHelpers.GlobalScale;
        var reserved = ImGui.CalcTextSize(label).X + ImGui.CalcTextSize(reset).X
            + style.ItemInnerSpacing.X + style.ItemSpacing.X + 2f * style.FramePadding.X;
        var width = (ImGui.GetContentRegionAvail().X - reserved) / scale;
        var size = _configuration.DockIconSize;
        using (UiLayout.WithItemWidth(Math.Clamp(width, 100f, ComboWidth)))
        {
            if (UiInput.SliderInt(label, ref size, Configuration.MinDockIconSize, Configuration.MaxDockIconSize))
                _configuration.DockIconSize = size;
            if (ImGui.IsItemDeactivatedAfterEdit())
                _configuration.Save(_pluginInterface);
            UiTooltip.ForLast(App.Loc("config.dock_icon_size_hint")); // 调整主窗口收起后的图标大小；按住 Ctrl 点击可输入数值。
        }

        if (width >= 100f)
            ImGui.SameLine();
        if (ScaledButton.Draw(reset))
        {
            _configuration.DockIconSize = Configuration.DefaultDockIconSize;
            _configuration.Save(_pluginInterface);
        }
    }

    // ACR 外观样式：外观页「恢复默认样式」与新建 ACR 从这里取值；刷新按钮会覆盖当前已加载的 ACR。
    // 已有 ACR 单独配置的外观属于它自己，改这里不会回头覆盖。滑杆松手才落盘。

    private void DrawOverlayStyleSection()
    {
        var defaults = _configuration.OverlayStyle ??= new OverlayStyleDefaults();
        defaults.Normalize(); // 钳回合法区间，坏值不进入绘制与比较。
        UiText.Label(App.Loc("config.overlay_style_section")); // ACR外观样式
        UiText.Wrapped(App.Loc("config.overlay_style_hint")); // 外观页「恢复默认样式」时使用设置值；各 ACR 已单独配置的外观不受影响。

        // 默认主色：RGB 取色器，与浮层外观页的主色是同一个字段。
        var accent = defaults.AccentColor;
        var color = new Vector3((float)accent[0], (float)accent[1], (float)accent[2]);
        if (UiInput.Color(App.Loc("combat.overlay_accent"), ref color)) // 主色
            defaults.AccentColor = [color.X, color.Y, color.Z];
        if (ImGui.IsItemDeactivatedAfterEdit())
            _configuration.Save(_pluginInterface);

        // 尺寸与背景：区间与浮层外观页共用 OverlayLayoutLimits，不会写歪。
        var iconSize = defaults.IconSize;
        if (UiInput.SliderFloat(App.Loc("combat.hub_icon_size"), ref iconSize,
                OverlayLayoutLimits.MinIconSize, OverlayLayoutLimits.MaxIconSize, "%.0f")) // 热键图标尺寸
            defaults.IconSize = iconSize;
        if (ImGui.IsItemDeactivatedAfterEdit())
            _configuration.Save(_pluginInterface);

        var pillHeight = defaults.PillHeight;
        if (UiInput.SliderFloat(App.Loc("combat.hub_pill_height"), ref pillHeight,
                OverlayLayoutLimits.MinPillHeight, OverlayLayoutLimits.MaxPillHeight, "%.0f")) // 开关胶囊高度
            defaults.PillHeight = pillHeight;
        if (ImGui.IsItemDeactivatedAfterEdit())
            _configuration.Save(_pluginInterface);

        var itemSpacing = defaults.ItemSpacing;
        if (UiInput.SliderFloat(App.Loc("combat.hub_item_spacing"), ref itemSpacing,
                OverlayLayoutLimits.MinItemSpacing, OverlayLayoutLimits.MaxItemSpacing, "%.0f")) // 浮层项间距
            defaults.ItemSpacing = itemSpacing;
        if (ImGui.IsItemDeactivatedAfterEdit())
            _configuration.Save(_pluginInterface);

        var paneAlpha = (float)defaults.PaneAlpha;
        if (UiInput.SliderFloat(App.Loc("combat.overlay_alpha"), ref paneAlpha,
                (float)OverlayLayoutLimits.MinAlpha, (float)OverlayLayoutLimits.MaxAlpha, "%.2f")) // 背景不透明度
            defaults.PaneAlpha = paneAlpha;
        if (ImGui.IsItemDeactivatedAfterEdit())
            _configuration.Save(_pluginInterface);

        // 三个行为开关的默认值；与浮层外观页同名，首次加载的新 ACR 直接套用。
        if (ConfigCheckbox.Draw(App.Loc("combat.hub_hide_title_when_locked"), defaults.HideTitleWhenLocked, enabled => // 锁定时隐藏标题栏
                defaults.HideTitleWhenLocked = enabled))
            _configuration.Save(_pluginInterface);
        if (ConfigCheckbox.Draw(App.Loc("combat.hub_pane_titles"), defaults.PaneTitles, enabled => // 显示浮层标题
                defaults.PaneTitles = enabled))
            _configuration.Save(_pluginInterface);
        ImGui.SameLine(); // 显示浮层标题与鼠标穿透同一行
        if (ConfigCheckbox.Draw(App.Loc("combat.overlay_clickthrough"), defaults.Clickthrough, enabled => // 鼠标穿透
                defaults.Clickthrough = enabled))
            _configuration.Save(_pluginInterface);
        UiTooltip.ForLast(App.Loc("combat.overlay_clickthrough_hint")); // 穿透开着时浮层按钮点不动…

        if (ScaledButton.Draw($"{App.Loc("config.overlay_style_reset")}##cfg-style-reset")) // 恢复内置默认
        {
            defaults.AccentColor = OverlayLayoutLimits.DefaultAccentColor();
            defaults.IconSize = OverlayLayoutLimits.DefaultIconSize;
            defaults.PillHeight = OverlayLayoutLimits.DefaultPillHeight;
            defaults.ItemSpacing = OverlayLayoutLimits.DefaultItemSpacing;
            defaults.PaneAlpha = OverlayLayoutLimits.DefaultPaneAlpha;
            defaults.HideTitleWhenLocked = OverlayLayoutLimits.DefaultHideTitleWhenLocked;
            defaults.PaneTitles = OverlayLayoutLimits.DefaultPaneTitles;
            defaults.Clickthrough = false;
            _configuration.Save(_pluginInterface);
        }

        // 显式覆盖：把上面这套默认值回填到当前已加载的每个 ACR，走会话自己的落盘路径。
        ImGui.SameLine(); // 与「恢复内置默认」同一行
        if (ScaledButton.Draw($"{App.Loc("config.overlay_style_force_all")}##cfg-style-force-all")) // 刷新全部 ACR 外观配置
            _overlayStyleForceApplier.ForceApplyAll(defaults);
    }

    // 一条不透明度滑杆（按百分比显示）：拖动时当帧生效，松手才落盘。返回这一帧值是否变了。
    private bool OpacitySlider(string label, ref float value)
    {
        var percent = Math.Clamp(value, UiGlass.MinOpacity, 1f) * 100f;
        var changed = UiInput.SliderFloat(label, ref percent, UiGlass.MinOpacity * 100f, 100f, "%.0f%%");
        if (changed)
            value = percent / 100f;
        if (ImGui.IsItemDeactivatedAfterEdit())
            _configuration.Save(_pluginInterface);
        UiTooltip.ForLast(App.Loc("config.glass_opacity_hint")); // 越低越透，后面的画面越明显；字看不清时往高调。
        return changed;
    }

    private bool DrawLanguageOption(string code, string chosen)
    {
        if (!UiSelect.Selectable(LanguageLabel(code), string.Equals(chosen, code, StringComparison.Ordinal)))
            return false;
        _configuration.UiLanguage = code;
        return true;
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
        UiText.Wrapped(App.Loc("config.probe_hint")); // 把战斗循环每帧实际看到的复唱、动画锁、射程、量谱与状态写进日志（每行以 WORLD 开头），用于对照离线模拟环境。默认开启。

        ConfigCheckbox.Draw(App.Loc("config.probe_enabled"), _configuration.Probe.Enabled, enabled => // 记录世界探针日志
        {
            _configuration.Probe.Enabled = enabled;
            _configuration.Save(_pluginInterface);
        });
    }

    // 标点侧信道查同款：默认关闭，开启后支持查询与自动应答、标点自动还原及进本开圈自动查询。
    private void DrawWaymarkPeersSection()
    {
        _configuration.WaymarkPeerDiscovery ??= new WaymarkPeerDiscoverySettings();
        var settings = _configuration.WaymarkPeerDiscovery;

        UiText.Label(_localization.Translate("config.waymark_peers_section")); // 标点侧信道查同款（实验性）
        UiText.Wrapped(_localization.Translate("config.waymark_peers_hint")); // 仅在脱战副本内使用公开场地标点千分位坐标查询队内同款插件用户

        ConfigCheckbox.Draw(_localization.Translate("config.waymark_peers_enabled"), settings.Enabled, enabled => // 启用查询与自动应答
        {
            settings.Enabled = enabled;
            _configuration.Save(_pluginInterface);
        });

        using (UiLayout.Disabled(!settings.Enabled))
        {
            ConfigCheckbox.Draw(_localization.Translate("config.waymark_peers_auto_query_on_duty_start"), settings.AutoQueryOnDutyStart, enabled => // 进本限制圈解除时自动查询
            {
                settings.AutoQueryOnDutyStart = enabled;
                _configuration.Save(_pluginInterface);
            });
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
                        UiLayout.Row(() => UiImage.Scaled(handle, IconSize), () => UiText.Label(peer.Name));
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
        UiText.Wrapped(App.Loc("config.combat_log_hint")); // 战斗日志按场次保存在 Log/combats 目录。反馈问题时可打开目录，或一键打包最近 10 场战斗日志。

        if (ScaledButton.Draw(App.Loc("config.combat_log_open_dir"))) // 打开日志目录
        {
            var result = _logTools.OpenLogDirectory(ResolveLogDirectory());
            _combatLogActionStatus = result.Ok
                ? null
                : App.Loc("config.combat_log_action_failed", result.Error ?? string.Empty); // 日志操作失败：{0}
        }

        UiLayout.SameLine(_drawPackCombatLogsButton ??= DrawPackCombatLogsButton);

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
        UiText.Wrapped(App.Loc("config.debug_rpc_hint")); // 在回环地址上开一个只读的取数端点，供排障使用。默认关闭；端口与令牌写在日志目录的 debug-rpc.json 里。

        ConfigCheckbox.Draw(App.Loc("config.debug_rpc_enabled"), _configuration.DebugRpc.Enabled, enabled => // 启用调试接口
        {
            _configuration.DebugRpc.Enabled = enabled;
            _configuration.Save(_pluginInterface);
            if (enabled)
                _debugRpc.Start();
            else
                _debugRpc.Stop();
        });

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

    // 语言名用各自语言显示：中文界面看到「中文（简体）」，英文界面看到「Chinese (Simplified)」。
    // 手工改配置写进来的未知语言码原样显示，不假装它等于「跟随系统」。
    private static string LanguageLabel(string code) => code switch
    {
        "" => App.Loc("config.language_follow_system"), // 跟随系统
        "zh-CN" => App.Loc("config.language_zh"), // 中文（简体）
        "en" => App.Loc("config.language_en"), // English
        _ => code
    };
}
