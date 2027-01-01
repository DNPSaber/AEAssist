using System.Text.Json.Serialization;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;

namespace AEAssist4.Framework.Windows;

// 单个窗格的布局存档（不存宽高，窗格由 ImGui AlwaysAutoResize 自适应内容）；读取时做范围 clamp。
public sealed record OverlayPaneLayout(
    // 窗格键（与契约 `OverlayPane.Key` 对齐；布局存档按它索引）。
    string PaneKey,
    // 是否显示。
    bool Visible,
    // 左上角 X（ImGui 屏幕坐标）。
    float X,
    // 左上角 Y。
    float Y,
    // 每行几个项。
    int PerRow,
    // 窗格背景不透明度（0.0..1.0；0 为全透明，只留图标/文字）。
    double Alpha,
    // 是否锁定（锁定后不可拖动；窗格本来就不能手动缩放）。
    bool Locked,
    // 项的显示顺序（只含仍被声明的键；用户顺序保留、新键追加到末尾）。
    IReadOnlyList<string> Order,
    // 用户藏起来的项键（与仍被声明的键求交后保存）。
    IReadOnlyList<string> Hidden);

// ACR 独立工具面板的布局存档（记录弹出状态、位置、显隐、透明度与锁定）。
public sealed record StandalonePanelLayout(
    // 面板稳定键（与契约 `IAcrStandalonePanel.PanelKey` 对齐）。
    string PanelKey,
    // 是否已弹出为独立浮动窗口。
    bool PoppedOut,
    // 独立浮动窗口是否可见。
    bool Visible,
    // 独立浮动窗口左上角 X（ImGui 屏幕坐标）。
    float X,
    // 独立浮动窗口左上角 Y。
    float Y,
    // 背景不透明度（0.0..1.0）。
    double Alpha,
    // 是否锁定不可拖动。
    bool Locked);

// 浮层布局文件的载荷（Schema 版本见 `OverlayLayoutLimits.SchemaVersion`）：per-ACR 的全局外观（主色、鼠标穿透、尺寸与标题栏策略、总览窗开关）
// + 每窗格布局 + 独立面板布局。
public sealed record OverlayLayout(
    // 载荷格式版本（由 `AtomicJsonStore` 的信封另有一份格式版本，这里是载荷自己的）。
    int SchemaVersion,
    // 所属 rotation。
    SettingsOwner Owner,
    // 载荷修订号（与写到磁盘上的信封修订号一致，单调递增）。
    long Revision,
    // 每窗格一份布局（顺序即声明序）。
    IReadOnlyList<OverlayPaneLayout> Panes,
    // 主色（RGB 各分量 0..1，长度 3）。
    double[] AccentColor,
    // 是否鼠标穿透（穿透开着时浮层上的按钮点不动）。
    bool Clickthrough)
{
    /// <summary>热键图标边长（逻辑像素，28..64，默认 44）。</summary>
    public float IconSize { get; init; } = OverlayLayoutLimits.DefaultIconSize;

    /// <summary>胶囊开关高度（逻辑像素，22..44，默认 26）。</summary>
    public float PillHeight { get; init; } = OverlayLayoutLimits.DefaultPillHeight;

    /// <summary>浮层项间距（逻辑像素，2..16，默认 10）。</summary>
    public float ItemSpacing { get; init; } = OverlayLayoutLimits.DefaultItemSpacing;

    /// <summary>锁定时是否隐藏浮层标题栏（默认 true）。</summary>
    public bool HideTitleWhenLocked { get; init; } = OverlayLayoutLimits.DefaultHideTitleWhenLocked;

    /// <summary>ACR 总览浮窗是否打开（默认 false）。</summary>
    public bool HubOpen { get; init; } = OverlayLayoutLimits.DefaultHubOpen;

    /// <summary>状态胶囊是否显示（默认 true）。</summary>
    public bool CapsuleVisible { get; init; } = OverlayLayoutLimits.DefaultCapsuleVisible;

    /// <summary>状态胶囊是否收成精简模式（默认 false）。</summary>
    public bool CapsuleCompact { get; init; }

    /// <summary>精简模式显示的内容，所有职业共用；只存在于内存与宿主共享配置，不写入 per-ACR 布局文件（旧版严格读取未知字段会失败）。</summary>
    [JsonIgnore]
    public CompactCapsuleItems CapsuleCompactItems { get; init; } = CompactCapsuleItems.Default;

    internal CompactCapsuleItems VisibleCapsuleItems => CapsuleCompact
        ? StatusCapsuleSettings.NormalizeCompactItems(CapsuleCompactItems)
        : CompactCapsuleItems.All;

    /// <summary>精简模式是否同步隐藏其他战斗浮层（热键、开关与独立弹出面板），只保留状态胶囊（默认 false）。</summary>
    public bool CapsuleCompactHidesOverlays { get; init; }

    /// <summary>状态胶囊下方是否显示实时决策提示胶囊（默认 true）。</summary>
    public bool CapsuleActivityVisible { get; init; } = OverlayLayoutLimits.DefaultCapsuleActivityVisible;

    /// <summary>状态胶囊与实时决策提示的缩放比例（0.7..1.5，默认 1.0）。</summary>
    public float CapsuleScale { get; init; } = OverlayLayoutLimits.DefaultCapsuleScale;

    /// <summary>状态胶囊与实时决策提示的背景不透明度（0.0..1.0，默认 0.78）。</summary>
    public float CapsuleBackgroundAlpha { get; init; } = OverlayLayoutLimits.DefaultCapsuleBackgroundAlpha;

    /// <summary>热键 / 开关两块浮层是否在左上角显示自己的标题（默认 true）。</summary>
    public bool PaneTitles { get; init; } = OverlayLayoutLimits.DefaultPaneTitles;

    /// <summary>状态胶囊左上角 X（ImGui 屏幕坐标）；null = 还没摆过，贴在屏幕顶部居中。</summary>
    public float? CapsuleX { get; init; }

    /// <summary>状态胶囊左上角 Y；null 的含义同 <see cref="CapsuleX"/>。</summary>
    public float? CapsuleY { get; init; }

    /// <summary>是否禁止普通拖动；全职业共用，只保存在宿主共享配置，不写入 per-ACR 布局文件。</summary>
    [JsonIgnore]
    public bool CapsulePositionLocked { get; init; }

    /// <summary>ACR 声明的独立工具面板布局列表。</summary>
    public IReadOnlyList<StandalonePanelLayout> StandalonePanels { get; init; } = [];
}

// 布局存档的数值区间与默认值。全部集中在这里：clamp 在 reconcile 一处做，
// 渲染器与设置页只读这里的常量——同一个区间写第二遍就必然写歪一次。
internal static class OverlayLayoutLimits
{
    // 载荷格式版本（v8）；读取更早的存档时在 reconcile 阶段自动升级。
    // v5 = 浮岛改版换外观默认值；v6 = 解锁变成"调整位置"模式（解锁期间面板里的开关和热键不响应点击），窗格默认锁定；
    // v7 = 默认浮层项间距由 4 调到 10；v8 = 职业特定开关默认隐藏（DefaultHiddenKeys），保留 5 项宿主通用开关默认可见。
    // 规矩：只要改了下面任何一个"默认值"，就必须把版本号加一，并在 OverlayLayoutReconcile 里把"还停在旧默认值上"的存档迁过来，
    // 同时在 OverlayLayoutReconcileTests 里加一条用旧存档做输入的用例。只改默认值不迁存档，老用户看到的仍是旧样子。
    internal const int SchemaVersion = 8;

    // 外观默认值是在这一版换的：更早的存档才需要迁外观。
    internal const int IslandRestyleVersion = 5;

    // 从这一版起"解锁"会让面板内容不响应点击：更早的存档里没锁的窗格一律先锁上，否则升级后开关突然点不动。
    internal const int EditModeVersion = 6;

    // 从这一版起默认浮层项间距改为 10：v5～v6 存档里还停在旧默认 4 的项要迁过来。
    internal const int ItemSpacingDefaultVersion = 7;

    // 从这一版起默认应用 OverlayPane.DefaultHiddenKeys，将职业特定开关默认收进隐藏列表（用户后续点亮眼睛后不再重新隐藏）。
    internal const int DefaultHiddenItemsVersion = 8;

    // v5（浮岛改版）之前的默认值：存档里还等于这些值的参数视为"用户没调过"，升级时迁到新默认值。
    internal const float LegacyIconSize = 40f;
    internal const float LegacyPillHeight = 28f;
    internal const float LegacyItemSpacing = 6f;
    internal const float LegacyItemSpacingV6 = 4f;
    internal const double LegacyPaneAlpha = 0.0;
    internal static bool IsLegacyAccent(double[]? accent)
        => accent is { Length: 3 } && accent[0].Equals(0.35) && accent[1].Equals(0.65) && accent[2].Equals(0.95);

    // 每行个数的区间。
    internal const int MinPerRow = 1;
    internal const int MaxPerRow = 12;

    // 背景不透明度的区间（0 表示只画内容、不画背景）。
    internal const double MinAlpha = 0.0;
    internal const double MaxAlpha = 1.0;

    // 热键图标边长区间与默认值（逻辑像素）。
    internal const float MinIconSize = 28f;
    internal const float MaxIconSize = 64f;
    internal const float DefaultIconSize = 44f;

    // 胶囊开关高度区间与默认值（逻辑像素）。
    internal const float MinPillHeight = 22f;
    internal const float MaxPillHeight = 44f;
    internal const float DefaultPillHeight = 26f;

    // 浮层项间距区间与默认值（逻辑像素）。
    internal const float MinItemSpacing = 2f;
    internal const float MaxItemSpacing = 16f;
    internal const float DefaultItemSpacing = 10f;

    // 热键格子在项间距之外再多留的距离（逻辑像素）：键位角标伸出格子，需要更宽的缝。
    internal const float HotkeyExtraSpacing = 4f;

    // 浮层标题相对内容左边缘的额外缩进（逻辑像素），避免贴着圆角显挤。
    internal const float PaneTitleInsetX = 4f;

    // 状态胶囊默认显示。
    internal const bool DefaultCapsuleVisible = true;

    // 实时决策提示胶囊默认显示（新字段：旧存档读出来就是默认值，无需升版本号）。
    internal const bool DefaultCapsuleActivityVisible = true;

    // 状态胶囊缩放比例与背景不透明度区间（新字段：旧存档读出来就是默认值，无需升版本号）。
    internal const float MinCapsuleScale = StatusCapsuleSettings.MinScale;
    internal const float MaxCapsuleScale = StatusCapsuleSettings.MaxScale;
    internal const float DefaultCapsuleScale = StatusCapsuleSettings.DefaultScale;
    internal const float MinCapsuleBackgroundAlpha = StatusCapsuleSettings.MinBackgroundAlpha;
    internal const float MaxCapsuleBackgroundAlpha = StatusCapsuleSettings.MaxBackgroundAlpha;
    internal const float DefaultCapsuleBackgroundAlpha = StatusCapsuleSettings.DefaultBackgroundAlpha;

    // 浮层标题默认显示（新字段：旧存档里没有它，读出来就是这个默认值，不需要迁移）。
    internal const bool DefaultPaneTitles = true;

    // 控制窗格与热键窗格默认每行个数。
    internal const int DefaultControlsPerRow = 4;
    internal const int DefaultHotkeysPerRow = 8;

    // 查找某类主窗格的键：优先标准槽位键（"controls"/"hotkeys"），否则取该类首个窗格。
    internal static string? FindPrimaryPaneKey(IReadOnlyList<OverlayPane> panes, OverlayPaneKind kind)
    {
        var preferredKey = kind == OverlayPaneKind.Hotkeys ? "hotkeys" : "controls";
        string? fallback = null;
        for (var i = 0; i < panes.Count; i++)
        {
            var pane = panes[i];
            if (pane.Kind != kind)
                continue;
            if (string.Equals(pane.Key, preferredKey, StringComparison.Ordinal))
                return pane.Key;
            fallback ??= pane.Key;
        }
        return fallback;
    }

    internal const bool DefaultHideTitleWhenLocked = true;
    internal const bool DefaultHubOpen = false;

    // 新窗格的第一个落点，以及窗格之间的间距（像素）。
    internal const float DefaultOriginX = 40;
    internal const float DefaultOriginY = 40;
    internal const float PaneGap = 16;

    // 下一个窗格的纵向步长估算。
    internal const float EstimatedTitleHeight = 28;
    internal const float EstimatedRowHeight = 56;
    internal const float EstimatedPanePadding = 16;

    // 新窗格（热键 / 开关两个弹出快捷栏）的默认不透明度：一层半透明暗底托住内容，压在任何游戏画面上都读得清。
    internal const double DefaultPaneAlpha = 0.72;

    // ACR 独立工具面板的默认透明度：面板承载完整内容，仍默认不透明。
    internal const double DefaultPanelAlpha = 1.0;

    // 没存过主色时的默认值。返回新数组而不是共享一个静态数组。
    internal static double[] DefaultAccentColor() => [0.545, 0.608, 1.0];
}

// 浮层窗格按「浮层项间距」推导出的实际间距与内边距（逻辑像素）；渲染器与设置页预览共用。
internal readonly record struct OverlayPaneMetrics(
    // 窗格内项与项之间的实际间距。
    float ItemSpacing,
    // 内容到垫底左右边缘的距离。
    float PaddingX,
    // 内容到垫底上下边缘的距离。
    float PaddingY,
    // 垫底下边缘额外留出的距离（键位角标会伸出格子）。
    float ExtraBottom)
{
    /// <summary>由浮层项间距推导窗格的项间距与内边距（逻辑像素）。</summary>
    /// <param name="kind">窗格类型；热键窗格需要为伸出格子的键位角标额外留位。</param>
    /// <param name="itemSpacing">用户设置的浮层项间距（逻辑像素）。</param>
    internal static OverlayPaneMetrics ForPane(OverlayPaneKind kind, float itemSpacing)
    {
        var spacing = float.IsFinite(itemSpacing)
            ? Math.Clamp(itemSpacing, OverlayLayoutLimits.MinItemSpacing, OverlayLayoutLimits.MaxItemSpacing)
            : OverlayLayoutLimits.DefaultItemSpacing;
        if (kind == OverlayPaneKind.Hotkeys)
        {
            return new(
                spacing + OverlayLayoutLimits.HotkeyExtraSpacing,
                spacing + HotkeyIconSkin.BadgeOverhangX,
                spacing,
                HotkeyIconSkin.BadgeOverhangY);
        }

        return new(spacing, spacing, spacing, 0f);
    }
}
