using AEAssist4.Framework.Windows;
using Dalamud.Configuration;
using Dalamud.Plugin;

namespace AEAssist4.Config;

// 插件根配置：版本与授权 key，经 IPluginConfiguration 持久化。放顶层 Config/ 便于人查看/修改。
// 类型名与命名空间段故意不同名：同名会触发 CS0118（类型与命名空间解析冲突）。
[Serializable]
public class Configuration : IPluginConfiguration
{
    // 当前配置版本。反序列化得到的旧文件（缺字段或写着旧版本号）会在启动时按 `Migrate` 一次性改写。
    public const int CurrentVersion = 2;

    public int Version { get; set; } = CurrentVersion;

    /// <summary>四坦共享的支援减热键栏设置。</summary>
    public TankSupportBarSettings TankSupportBar { get; set; } = new();

    // 更新日志的已读版本上限，独立于配置结构版本。回退或调试构建不降低它。
    public string? LastSeenReleaseVersion { get; set; }

    // 首次浮层开关精简与自定义引导是否已完成（全局仅一次，独立于插件版本与配置结构版本，升级永不重置）。
    public bool OverlayControlsOnboardingCompleted { get; set; }

    // 界面语言覆盖：空串 = 跟随游戏客户端语言（Dalamud `PluginInterface.UiLanguage`）；
    // 非空为显式选择（`zh-CN` / `en`）。只影响插件自己的文案，与游戏语言无关。
    public string UiLanguage { get; set; } = string.Empty;

    /// <summary>
    /// 可选的自定义用户数据根目录（绝对路径）；留空时生产环境默认使用 <c>pluginConfigs/AEAssist4/</c>，修改后重载插件生效。
    /// </summary>
    public string DataRootOverride { get; set; } = string.Empty;

    internal const int DefaultDockIconSize = 48;
    internal const int MinDockIconSize = 24;
    internal const int MaxDockIconSize = 96;
    private int _dockIconSize = DefaultDockIconSize;

    // 主窗口收起后的悬浮图标边长（逻辑像素）。配置反序列化和手动输入共用同一范围。
    public int DockIconSize
    {
        get => _dockIconSize;
        set => _dockIconSize = Math.Clamp(value, MinDockIconSize, MaxDockIconSize);
    }

    // 限制插件 UI 窗口始终保持在游戏屏幕内（默认开启）；关闭后可将窗口移出屏幕或拖至副屏。
    public bool KeepWindowsInScreen { get; set; } = true;

    // 主窗口关闭后是否显示悬浮图标（默认开启）；关闭后可通过状态胶囊右键或 /ae 重新打开主窗口。
    public bool ShowDockIcon { get; set; } = true;

    // 毛玻璃背景与鼠标背景光（默认开）；关掉后窗口恢复不透明底色。
    public bool GlassEffect { get; set; } = true;

    /// <summary>毛玻璃开启时窗口底色的不透明度（0.3–1）。</summary>
    public float GlassOpacity { get; set; } = AEAssist4.ImGuiEx.Effects.UiGlass.WindowSurfaceAlpha;

    /// <summary>毛玻璃开启时浮层小面板（胶囊、快捷面板、设置面板）底色的不透明度（0.3–1）。</summary>
    public float GlassPanelOpacity { get; set; } = AEAssist4.ImGuiEx.Effects.UiGlass.PanelSurfaceAlpha;

    /// <summary>毛玻璃开启时卡片底色的不透明度（0.3–1）。</summary>
    public float GlassCardOpacity { get; set; } = AEAssist4.ImGuiEx.Effects.UiGlass.CardSurfaceAlpha;

    /// <summary>毛玻璃的模糊强度（0 = 不模糊）。</summary>
    public float GlassBlur { get; set; } = AEAssist4.ImGuiEx.Effects.UiGlass.DefaultBlur;

    /// <summary>所有 ACR 浮层共用的全局外观设置，实时生效并由宿主统一持久化。</summary>
    public OverlayStyleDefaults OverlayStyle { get; set; } = new();

    public OverlayVisibilitySettings OverlayVisibility { get; set; } = new();

    // null 表示尚未从首个激活的 ACR 迁移，不能在配置初始化时填入默认位置。
    public SharedOverlaySettings? SharedOverlay { get; set; }

    // null 表示尚未从首个激活的 ACR 迁移，不能在配置初始化时填入默认位置。
    public StatusCapsuleSettings? StatusCapsule { get; set; }

    // PVP 地图中禁用 AE：隐藏所有游戏内浮层并停止战斗循环，只保留主窗口与恢复图标（默认开启）。
    public bool DisableInPvp { get; set; } = true;

    public CombatRoutineSettings CombatRoutine { get; set; } = new();

    public TargetSelectorSettings TargetSelector { get; set; } = new();

    public DutyActionSettings DutyActions { get; set; } = new();

    // 在线数据中心的本地AoE采集开关。
    public bool RecordEnemyAoes { get; set; }

    // 开发者只读原始 IPC 收包采集开关（默认关闭；仅只读观测，不含任何发包钩子或载荷修改）。
    public bool EnableReadOnlyPacketCapture { get; set; }

    // 调试 RPC（回环 HTTP 取数端点）。**插件级**而不是 ACR 级的设置：它服务的是宿主自身
    // 的可观测性，与具体 ACR 无关。默认关着，见 DebugRpcSettings 的类头。
    public DebugRpcSettings DebugRpc { get; set; } = new();

    // 真机世界探针：把 ACR 每帧实际看到的世界写进日志，用来对照/修正离线模拟环境。
    // 与 DebugRpc 同级、同在插件级：它记录的是宿主看到的世界，不属于任何一个 ACR。
    public ProbeSettings Probe { get; set; } = new();

    // 标点侧信道队友发现设置（纯游戏内零外服，默认关闭查询与自动应答）。
    public WaymarkPeerDiscoverySettings WaymarkPeerDiscovery { get; set; } = new();

    // 机制避险求解与 2D 战术雷达设置（默认关闭，开启时惰性初始化）。
    public MechanicsSettings Mechanics { get; set; } = new();

    // 纯 JSON 副本自动流程与刷本循环设置（默认关闭，开启时惰性初始化）。
    public DutyFlowSettings DutyFlow { get; set; } = new();

    // 当前是否处于「禁用 PVP」生效范围：选项开启且处于 PVP 区域。
    public bool ShouldDisableInPvp(bool isInPvpArea) => DisableInPvp && isInPvpArea;

    // 规范化反序列化后的嵌套配置，防止 JSON 中显式写入 null 导致运行期空引用。
    public Configuration Normalize()
    {
        TankSupportBar ??= new();
        TankSupportBar.Normalize();

        GlassOpacity = ClampGlassOpacity(GlassOpacity, AEAssist4.ImGuiEx.Effects.UiGlass.WindowSurfaceAlpha);
        GlassPanelOpacity = ClampGlassOpacity(GlassPanelOpacity, AEAssist4.ImGuiEx.Effects.UiGlass.PanelSurfaceAlpha);
        GlassCardOpacity = ClampGlassOpacity(GlassCardOpacity, AEAssist4.ImGuiEx.Effects.UiGlass.CardSurfaceAlpha);
        GlassBlur = float.IsFinite(GlassBlur)
            ? Math.Clamp(GlassBlur, 0f, AEAssist4.ImGuiEx.Effects.UiGlass.MaxBlur)
            : AEAssist4.ImGuiEx.Effects.UiGlass.DefaultBlur;

        UiLanguage ??= string.Empty;
        DataRootOverride = DataRootOverride?.Trim() ?? string.Empty;
        StatusCapsule = StatusCapsule?.Normalize();
        SharedOverlay = SharedOverlay?.Normalize();
        OverlayStyle ??= new();
        OverlayStyle.Normalize();
        OverlayVisibility ??= new();
        OverlayVisibility.Normalize();
        CombatRoutine ??= new();
        CombatRoutine.SelectedRotationKey ??= string.Empty;
        CombatRoutine.SelectedRotationKeysByJob ??= new();
        CombatRoutine.PreferredNormalRotations ??= new();
        CombatRoutine.PreferredHighEndRotations ??= new();
        CombatRoutine.LastReloadFolder ??= string.Empty;
        CombatRoutine.PotionChoices ??= new();
        CombatRoutine.JobPartyPositions ??= new();
        CombatRoutine.TimelineOptions ??= new();
        foreach (var (key, options) in CombatRoutine.TimelineOptions.ToArray())
        {
            if (options is null)
                CombatRoutine.TimelineOptions.Remove(key);
        }
        TargetSelector ??= new();
        DutyActions ??= new();
        DutyActions.DisabledOccultCrescentActions ??= [];
        DutyActions.EnabledOptInOccultCrescentActions ??= [];
        DutyActions.DisabledVariantActions ??= [];
        DutyActions.OccultCrescentConditions ??= [];
        foreach (var (actionId, conditions) in DutyActions.OccultCrescentConditions.ToArray())
        {
            if (conditions is null)
                DutyActions.OccultCrescentConditions.Remove(actionId);
        }
        DebugRpc ??= new();
        Probe ??= new();
        WaymarkPeerDiscovery ??= new();
        Mechanics ??= new MechanicsSettings();
        Mechanics.Normalize();
        DutyFlow ??= new DutyFlowSettings();
        DutyFlow.Normalize();
        return this;
    }

    private static float ClampGlassOpacity(float value, float fallback)
        => float.IsFinite(value)
            ? Math.Clamp(value, AEAssist4.ImGuiEx.Effects.UiGlass.MinOpacity, 1f)
            : fallback;

    // 一次性配置迁移。只在新版本第一次启动时跑：跑完把 Version 推到 CurrentVersion 并落盘，
    // 否则用户之后主动关闭的东西会被每次启动重新打开。
    // 返回 true 表示本次改写了配置，调用方负责 Save。
    public bool Migrate()
    {
        if (Version >= CurrentVersion)
            return false;

        if (Version < 1)
        {
            // v1：调度默认运行（原默认 false），世界探针默认关闭（原默认开启，逐帧读数会把日志写满）。
            CombatRoutine.IsEnabled = true;
            Probe.Enabled = false;
        }

        if (Version < 2)
        {
            // v2：浮层默认项间距由 4 调到 10；只迁仍停在旧默认值的宿主样式，用户改过的不动。
            if (OverlayStyle.ItemSpacing.Equals(OverlayLayoutLimits.LegacyItemSpacingV6))
                OverlayStyle.ItemSpacing = OverlayLayoutLimits.DefaultItemSpacing;
        }

        Version = CurrentVersion;
        return true;
    }

    public void Save(IDalamudPluginInterface pluginInterface)
    {
        ArgumentNullException.ThrowIfNull(pluginInterface);
        try
        {
            pluginInterface.SavePluginConfig(this);
        }
        catch (Exception ex)
        {
            Framework.Log.CoreLogger.Warning($"Failed to save plugin configuration: {ex.Message}");
        }
    }
}
