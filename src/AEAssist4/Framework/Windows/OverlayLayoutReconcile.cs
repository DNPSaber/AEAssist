using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Log;

namespace AEAssist4.Framework.Windows;

// 布局 reconcile 纯函数（无 I/O、无 ImGui）：对齐磁盘存档与当前声明的窗格/独立面板：
// ① 旧存档自动升级至当前版本（保留已有窗格/主色/穿透/样式，补齐独立面板默认值）；
//    v5 是浮岛改版：还停在旧默认值上的外观参数迁到新默认值，用户调过的不动；v7 把默认项间距从 4 迁到 10；
// ② 保留用户已调整的顺序、显隐、位置、锁定、透明度、样式参数与独立面板弹出状态；
// ③ 移除不再声明的项与面板；④ 新增项追加至末尾，新窗格/面板使用互不重叠的默认坐标。
internal static class OverlayLayoutReconcile
{
    internal static OverlayLayout Apply(OverlayLayout? stored, IReadOnlyList<OverlayPane> declared, SettingsOwner owner)
        => Apply(stored, declared, owner, [], null);

    internal static OverlayLayout Apply(
        OverlayLayout? stored,
        IReadOnlyList<OverlayPane> declared,
        SettingsOwner owner,
        IReadOnlyList<StandalonePanelDescriptor> declaredPanels)
        => Apply(stored, declared, owner, declaredPanels, null);

    // defaults 只影响"没有存档可依"的新值：全新布局的全局样式、坏主色回退与新窗格的不透明度。
    // 已有存档里的样式是用户自己的选择，无论宿主默认怎么改都不动它。
    internal static OverlayLayout Apply(
        OverlayLayout? stored,
        IReadOnlyList<OverlayPane> declared,
        SettingsOwner owner,
        IReadOnlyList<StandalonePanelDescriptor> declaredPanels,
        OverlayStyleDefaults? defaults)
    {
        var source = UpgradeIfNeeded(stored);
        var legacyLook = stored is not null && stored.SchemaVersion < OverlayLayoutLimits.IslandRestyleVersion;
        var migrateDefaultHidden = stored is not null && stored.SchemaVersion < OverlayLayoutLimits.DefaultHiddenItemsVersion;

        var storedPanes = new Dictionary<string, OverlayPaneLayout>(StringComparer.Ordinal);
        if (source is not null)
            foreach (var pane in source.Panes ?? [])
                if (pane is not null && !string.IsNullOrWhiteSpace(pane.PaneKey))
                    storedPanes[pane.PaneKey] = pane;

        var panes = new List<OverlayPaneLayout>(declared.Count);
        foreach (var declaration in declared)
        {
            panes.Add(storedPanes.TryGetValue(declaration.Key, out var existing)
                ? ReconcilePane(existing, declaration, legacyLook, migrateDefaultHidden)
                : NewPane(declaration, panes, defaults));
        }

        var storedPanels = new Dictionary<string, StandalonePanelLayout>(StringComparer.Ordinal);
        if (source?.StandalonePanels is not null)
            foreach (var panel in source.StandalonePanels)
                if (panel is not null && !string.IsNullOrWhiteSpace(panel.PanelKey))
                    storedPanels[panel.PanelKey] = panel;

        var panels = new List<StandalonePanelLayout>(declaredPanels.Count);
        for (var i = 0; i < declaredPanels.Count; i++)
        {
            var decl = declaredPanels[i];
            panels.Add(storedPanels.TryGetValue(decl.PanelKey, out var existingPanel)
                ? ReconcilePanel(existingPanel)
                : NewPanel(decl, panels.Count));
        }

        var iconSize = source is null
            ? defaults?.IconSize ?? OverlayLayoutLimits.DefaultIconSize
            : Clamp("global", "iconSize", source.IconSize, OverlayLayoutLimits.MinIconSize, OverlayLayoutLimits.MaxIconSize);
        var pillHeight = source is null
            ? defaults?.PillHeight ?? OverlayLayoutLimits.DefaultPillHeight
            : Clamp("global", "pillHeight", source.PillHeight, OverlayLayoutLimits.MinPillHeight, OverlayLayoutLimits.MaxPillHeight);
        var itemSpacing = source is null
            ? defaults?.ItemSpacing ?? OverlayLayoutLimits.DefaultItemSpacing
            : Clamp("global", "itemSpacing", source.ItemSpacing, OverlayLayoutLimits.MinItemSpacing, OverlayLayoutLimits.MaxItemSpacing);

        // 胶囊位置两个分量要么都有、要么都没有；坏值（非有限数）当作没摆过。
        var capsulePlaced = source is { CapsuleX: { } capsuleX, CapsuleY: { } capsuleY }
            && float.IsFinite(capsuleX) && float.IsFinite(capsuleY);
        var capsuleScale = source is null
            ? OverlayLayoutLimits.DefaultCapsuleScale
            : StatusCapsuleSettings.NormalizeScale(source.CapsuleScale);
        var capsuleBackgroundAlpha = source is null
            ? OverlayLayoutLimits.DefaultCapsuleBackgroundAlpha
            : StatusCapsuleSettings.NormalizeBackgroundAlpha(source.CapsuleBackgroundAlpha);
        if (source is not null)
        {
            if (!capsuleScale.Equals(source.CapsuleScale)) LogClamp("global", "capsuleScale", source.CapsuleScale, capsuleScale);
            if (!capsuleBackgroundAlpha.Equals(source.CapsuleBackgroundAlpha)) LogClamp("global", "capsuleBackgroundAlpha", source.CapsuleBackgroundAlpha, capsuleBackgroundAlpha);
        }

        // 三个行为开关：没存档时取宿主默认；已有存档保留用户选择。
        return new OverlayLayout(
            OverlayLayoutLimits.SchemaVersion,
            owner,
            source?.Revision ?? 0,
            panes,
            Accent(source?.AccentColor, defaults),
            source?.Clickthrough ?? defaults?.Clickthrough ?? false)
        {
            IconSize = iconSize,
            PillHeight = pillHeight,
            ItemSpacing = itemSpacing,
            HideTitleWhenLocked = source?.HideTitleWhenLocked ?? defaults?.HideTitleWhenLocked ?? OverlayLayoutLimits.DefaultHideTitleWhenLocked,
            HubOpen = source?.HubOpen ?? OverlayLayoutLimits.DefaultHubOpen,
            CapsuleVisible = source?.CapsuleVisible ?? OverlayLayoutLimits.DefaultCapsuleVisible,
            CapsuleCompact = source?.CapsuleCompact ?? false,
            CapsuleCompactItems = StatusCapsuleSettings.NormalizeCompactItems(source?.CapsuleCompactItems ?? CompactCapsuleItems.Default),
            CapsuleCompactHidesOverlays = source?.CapsuleCompactHidesOverlays ?? false,
            CapsuleActivityVisible = source?.CapsuleActivityVisible ?? OverlayLayoutLimits.DefaultCapsuleActivityVisible,
            CapsuleScale = capsuleScale,
            CapsuleBackgroundAlpha = capsuleBackgroundAlpha,
            PaneTitles = source?.PaneTitles ?? defaults?.PaneTitles ?? OverlayLayoutLimits.DefaultPaneTitles,
            CapsuleX = capsulePlaced ? source!.CapsuleX : null,
            CapsuleY = capsulePlaced ? source!.CapsuleY : null,
            CapsulePositionLocked = source?.CapsulePositionLocked ?? false,
            StandalonePanels = panels,
        };
    }

    // 将更早版本的载荷升级为当前版本：保留用户状态；只迁"恰好等于旧默认值"的参数。
    // 外观默认值换过多次：v4 之前窗格底默认不透明（1.0）；v5 之前窗格底全透明（0.0）、图标 40、胶囊高 28、间距 6、主色天蓝；
    // v7 之前默认项间距 4，迁到新默认 10。
    internal static OverlayLayout? UpgradeIfNeeded(OverlayLayout? stored)
    {
        if (stored is null || stored.SchemaVersion >= OverlayLayoutLimits.SchemaVersion)
            return stored;

        var legacyLook = stored.SchemaVersion < OverlayLayoutLimits.IslandRestyleVersion;
        IReadOnlyList<OverlayPaneLayout> panes = stored.Panes?.OfType<OverlayPaneLayout>().ToArray() ?? [];
        if (stored.SchemaVersion < 4)
            panes = MigratePaneAlpha(panes, 1.0);
        if (legacyLook)
            panes = MigratePaneAlpha(panes, OverlayLayoutLimits.LegacyPaneAlpha);
        // v6 之前"没锁"只是能拖，开关照样点得动；v6 起没锁 = 调整位置模式、内容不响应点击。
        // 旧存档里没锁的窗格一律锁上，位置原样保留——要再调位置，在"快捷"里点"解锁位置"。
        if (stored.SchemaVersion < OverlayLayoutLimits.EditModeVersion)
            panes = LockPanes(panes);

        var upgraded = new OverlayLayout(
            OverlayLayoutLimits.SchemaVersion,
            stored.Owner,
            stored.Revision,
            panes,
            legacyLook && OverlayLayoutLimits.IsLegacyAccent(stored.AccentColor) ? OverlayLayoutLimits.DefaultAccentColor() : stored.AccentColor,
            stored.Clickthrough);

        if (stored.SchemaVersion < 3)
        {
            return upgraded with
            {
                IconSize = OverlayLayoutLimits.DefaultIconSize,
                PillHeight = OverlayLayoutLimits.DefaultPillHeight,
                ItemSpacing = OverlayLayoutLimits.DefaultItemSpacing,
                HideTitleWhenLocked = OverlayLayoutLimits.DefaultHideTitleWhenLocked,
                HubOpen = OverlayLayoutLimits.DefaultHubOpen,
                StandalonePanels = [],
            };
        }

        var itemSpacing = stored.ItemSpacing;
        if (legacyLook && itemSpacing.Equals(OverlayLayoutLimits.LegacyItemSpacing))
            itemSpacing = OverlayLayoutLimits.DefaultItemSpacing;
        else if (!legacyLook
                 && stored.SchemaVersion < OverlayLayoutLimits.ItemSpacingDefaultVersion
                 && itemSpacing.Equals(OverlayLayoutLimits.LegacyItemSpacingV6))
            itemSpacing = OverlayLayoutLimits.DefaultItemSpacing;

        return upgraded with
        {
            IconSize = legacyLook && stored.IconSize.Equals(OverlayLayoutLimits.LegacyIconSize) ? OverlayLayoutLimits.DefaultIconSize : stored.IconSize,
            PillHeight = legacyLook && stored.PillHeight.Equals(OverlayLayoutLimits.LegacyPillHeight) ? OverlayLayoutLimits.DefaultPillHeight : stored.PillHeight,
            ItemSpacing = itemSpacing,
            HideTitleWhenLocked = stored.HideTitleWhenLocked,
            HubOpen = stored.HubOpen,
            CapsuleVisible = stored.CapsuleVisible,
            CapsuleCompact = stored.CapsuleCompact,
            CapsuleCompactItems = StatusCapsuleSettings.NormalizeCompactItems(stored.CapsuleCompactItems),
            CapsuleCompactHidesOverlays = stored.CapsuleCompactHidesOverlays,
            CapsuleActivityVisible = stored.CapsuleActivityVisible,
            CapsuleScale = stored.CapsuleScale,
            CapsuleBackgroundAlpha = stored.CapsuleBackgroundAlpha,
            PaneTitles = stored.PaneTitles,
            CapsuleX = stored.CapsuleX,
            CapsuleY = stored.CapsuleY,
            CapsulePositionLocked = stored.CapsulePositionLocked,
            StandalonePanels = stored.StandalonePanels ?? [],
        };
    }

    // 把所有窗格锁上（位置不动）；本来就全锁着时原样返回。
    private static IReadOnlyList<OverlayPaneLayout> LockPanes(IReadOnlyList<OverlayPaneLayout> panes)
    {
        var changed = false;
        var rows = new OverlayPaneLayout[panes.Count];
        for (var index = 0; index < panes.Count; index++)
        {
            changed |= !panes[index].Locked;
            rows[index] = panes[index] with { Locked = true };
        }

        return changed ? rows : panes;
    }

    // 把底透明度恰为 legacyAlpha（某一版的旧默认值）的窗格迁到当前默认值；没有窗格需要迁时原样返回。
    private static IReadOnlyList<OverlayPaneLayout> MigratePaneAlpha(IReadOnlyList<OverlayPaneLayout> panes, double legacyAlpha)
    {
        var changed = false;
        var rows = new OverlayPaneLayout[panes.Count];
        for (var index = 0; index < panes.Count; index++)
        {
            var pane = panes[index];
            var alpha = pane.Alpha;
            if (alpha.Equals(legacyAlpha))
            {
                alpha = OverlayLayoutLimits.DefaultPaneAlpha;
                changed = true;
            }

            rows[index] = pane with { Alpha = alpha };
        }

        return changed ? rows : panes;
    }

    // 已有窗格：只动"键集合"、"越界数值"与首次/跨版本迁移的默认隐藏项，其余字段原样带过来。
    private static OverlayPaneLayout ReconcilePane(
        OverlayPaneLayout stored,
        OverlayPane declaration,
        bool legacyLook,
        bool migrateDefaultHidden)
    {
        // 浮岛改版前热键窗格按声明的每行个数排（通常 4 个、两排）；还停在声明值上的旧存档改成一条"坞"。
        var storedPerRow = legacyLook && declaration.Kind == OverlayPaneKind.Hotkeys && stored.PerRow == declaration.DefaultPerRow
            ? Math.Max(stored.PerRow, OverlayLayoutLimits.DefaultHotkeysPerRow)
            : stored.PerRow;
        var declaredKeys = declaration.ItemKeys;
        var declared = new HashSet<string>(declaredKeys, StringComparer.Ordinal);
        var previouslyKnown = new HashSet<string>(stored.Order ?? [], StringComparer.Ordinal);

        var order = new List<string>(declaredKeys.Count);
        var placed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var key in stored.Order ?? [])
            if (declared.Contains(key) && placed.Add(key))
                order.Add(key);

        foreach (var key in declaredKeys)
            if (placed.Add(key))
                order.Add(key);

        var hidden = new List<string>(stored.Hidden?.Count ?? 0);
        var hiddenSeen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var key in stored.Hidden ?? [])
            if (declared.Contains(key) && hiddenSeen.Add(key))
                hidden.Add(key);

        if (declaration.DefaultHiddenKeys.Count > 0)
        {
            var defaultHidden = new HashSet<string>(declaration.DefaultHiddenKeys, StringComparer.Ordinal);
            foreach (var key in declaredKeys)
            {
                if (defaultHidden.Contains(key)
                    && (migrateDefaultHidden || !previouslyKnown.Contains(key))
                    && hiddenSeen.Add(key))
                {
                    hidden.Add(key);
                }
            }
        }

        var x = float.IsFinite(stored.X) ? stored.X : OverlayLayoutLimits.DefaultOriginX;
        var y = float.IsFinite(stored.Y) ? stored.Y : OverlayLayoutLimits.DefaultOriginY;
        if (!x.Equals(stored.X)) LogClamp(stored.PaneKey, "x", stored.X, x);
        if (!y.Equals(stored.Y)) LogClamp(stored.PaneKey, "y", stored.Y, y);

        return new OverlayPaneLayout(
            stored.PaneKey,
            stored.Visible,
            x,
            y,
            Clamp(stored.PaneKey, "perRow", storedPerRow, OverlayLayoutLimits.MinPerRow, OverlayLayoutLimits.MaxPerRow),
            Clamp(stored.PaneKey, "alpha", stored.Alpha, OverlayLayoutLimits.MinAlpha, OverlayLayoutLimits.MaxAlpha),
            stored.Locked,
            order,
            hidden);
    }

    private static OverlayPaneLayout NewPane(OverlayPane declaration, List<OverlayPaneLayout> placed, OverlayStyleDefaults? defaults)
    {
        // 热键窗格是一条“坞”：声明的每行个数只作下限，8 个以内默认排成一排。已存过布局的窗格不受影响。
        var declaredPerRow = declaration.Kind == OverlayPaneKind.Hotkeys
            ? Math.Max(declaration.DefaultPerRow, OverlayLayoutLimits.DefaultHotkeysPerRow)
            : declaration.DefaultPerRow;
        var perRow = Clamp(declaration.Key, "perRow", declaredPerRow, OverlayLayoutLimits.MinPerRow, OverlayLayoutLimits.MaxPerRow);
        var position = placed.Count > 0
            ? OverlayGrid.BelowPane(placed[^1])
            : new Vector2(OverlayLayoutLimits.DefaultOriginX, OverlayLayoutLimits.DefaultOriginY);

        var initialHidden = ResolveInitialHidden(declaration);
        return new OverlayPaneLayout(
            declaration.Key,
            Visible: true,
            position.X,
            position.Y,
            perRow,
            defaults?.PaneAlpha ?? OverlayLayoutLimits.DefaultPaneAlpha,
            // 默认锁定：平时点开关、点热键不会误拖；要调位置在"快捷"里点"解锁位置"。
            Locked: true,
            declaration.ItemKeys,
            initialHidden);
    }

    private static IReadOnlyList<string> ResolveInitialHidden(OverlayPane declaration)
    {
        if (declaration.DefaultHiddenKeys.Count == 0 || declaration.ItemKeys.Count == 0)
            return Array.Empty<string>();

        var declared = new HashSet<string>(declaration.ItemKeys, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var hidden = new List<string>(declaration.DefaultHiddenKeys.Count);
        foreach (var key in declaration.DefaultHiddenKeys)
            if (declared.Contains(key) && seen.Add(key))
                hidden.Add(key);
        return hidden.Count == 0 ? Array.Empty<string>() : hidden;
    }

    private static StandalonePanelLayout ReconcilePanel(StandalonePanelLayout stored)
        => stored with
        {
            X = float.IsFinite(stored.X) ? stored.X : OverlayLayoutLimits.DefaultOriginX,
            Y = float.IsFinite(stored.Y) ? stored.Y : OverlayLayoutLimits.DefaultOriginY,
            Alpha = Clamp(stored.PanelKey, "panelAlpha", stored.Alpha, OverlayLayoutLimits.MinAlpha, OverlayLayoutLimits.MaxAlpha),
        };

    private static StandalonePanelLayout NewPanel(StandalonePanelDescriptor declaration, int index)
        => new(
            declaration.PanelKey,
            PoppedOut: declaration.DefaultPoppedOut,
            Visible: declaration.DefaultOpen,
            X: OverlayLayoutLimits.DefaultOriginX + 360f + index * 24f,
            Y: OverlayLayoutLimits.DefaultOriginY + index * 24f,
            Alpha: OverlayLayoutLimits.DefaultPanelAlpha,
            Locked: false);

    private static double[] Accent(double[]? stored, OverlayStyleDefaults? defaults)
    {
        var fallback = defaults is null
            ? OverlayLayoutLimits.DefaultAccentColor()
            : OverlayStyleDefaults.NormalizeAccent(defaults.AccentColor);
        if (stored is not { Length: 3 })
            return fallback;
        foreach (var component in stored)
            if (!double.IsFinite(component) || component < 0 || component > 1)
                return fallback;
        return [stored[0], stored[1], stored[2]];
    }

    private static int Clamp(string paneKey, string field, int value, int minimum, int maximum)
    {
        var clamped = Math.Clamp(value, minimum, maximum);
        if (clamped != value) LogClamp(paneKey, field, value, clamped);
        return clamped;
    }

    private static double Clamp(string paneKey, string field, double value, double minimum, double maximum)
    {
        var clamped = double.IsFinite(value) ? Math.Clamp(value, minimum, maximum) : minimum;
        if (!clamped.Equals(value)) LogClamp(paneKey, field, value, clamped);
        return clamped;
    }

    private static float Clamp(string paneKey, string field, float value, float minimum, float maximum)
    {
        var clamped = float.IsFinite(value) ? Math.Clamp(value, minimum, maximum) : minimum;
        if (!clamped.Equals(value)) LogClamp(paneKey, field, value, clamped);
        return clamped;
    }

    private static void LogClamp(string paneKey, string field, object stored, object clamped)
        => CoreLogger.Debug($"Overlay layout {paneKey}.{field} clamped: {stored} -> {clamped}");
}
