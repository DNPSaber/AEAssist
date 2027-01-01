using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using Xunit;
using AEAssist4.Framework.Windows;
using AEAssist4.Framework.Services;

namespace AEAssist4.CombatRoutine.Tests;

// 布局存档 reconcile 测试：保留用户顺序、显隐、位置、锁定、透明度与每行个数，
// 静默移除已删除键、追加新键到末尾，并为新声明窗格按默认位置纵向排布（宽高由内容自适应）。
public sealed class OverlayLayoutReconcileTests
{
    // 新加的键不能插在中间：用户的顺序是他自己排的，宿主只往后追加。
    [Fact]
    public void AnAddedItemIsAppendedInDeclarationOrder()
    {
        var stored = Layout(Pane("p1", order: ["b", "a"]));
        var declared = new[] { Pane("p1", items: ["a", "b", "c"]) };

        var reconciled = OverlayLayoutReconcile.Apply(stored, declared, Owner);

        // 用户把 b 挪到 a 前面过，所以这里断的是"追加"而不是"等于声明序"。
        Assert.Equal(["b", "a", "c"], Assert.Single(reconciled.Panes).Order);
    }

    // 删掉的项要静默消失，而且不许把剩下的顺序挤动。
    [Fact]
    public void ARemovedItemDisappearsWithoutMovingTheRest()
    {
        var stored = Layout(Pane("p1", order: ["c", "a", "b"], hidden: ["b"]));
        var declared = new[] { Pane("p1", items: ["a", "c"]) };

        var pane = Assert.Single(OverlayLayoutReconcile.Apply(stored, declared, Owner).Panes);

        Assert.Equal(["c", "a"], pane.Order);
        // `b` 已经不在声明里了，它在 hidden 里留着只会让"哪天 b 回来"这个假设变成幽灵状态。
        Assert.Empty(pane.Hidden);
    }

    // 用户的顺序与 hidden 列表是用户改过的东西，一律不动。
    [Fact]
    public void TheUsersOrderAndHiddenListSurvive()
    {
        var stored = Layout(Pane("p1", order: ["c", "b", "a"], hidden: ["b"]));
        var declared = new[] { Pane("p1", items: ["a", "b", "c"]) };

        var pane = Assert.Single(OverlayLayoutReconcile.Apply(stored, declared, Owner).Panes);

        Assert.Equal(["c", "b", "a"], pane.Order);
        Assert.Equal(["b"], pane.Hidden);
    }

    // 新窗格按声明默认值初始化，并纵向排在已有窗格下方避免在原点重叠。
    [Fact]
    public void ANewPaneGetsDefaultsAndAPositionThatDoesNotOverlap()
    {
        var stored = Layout(Pane("p1", order: ["a"], x: 300, y: 120));
        var declared = new[]
        {
            Pane("p1", items: ["a"], perRow: 4),
            Pane("p2", items: ["x", "y"], perRow: 2),
        };

        var reconciled = OverlayLayoutReconcile.Apply(stored, declared, Owner);
        Assert.Equal(2, reconciled.Panes.Count);
        var first = reconciled.Panes[0];
        var second = reconciled.Panes[1];

        Assert.Equal("p2", second.PaneKey);
        // 用户对 p1 做过的改动一个都没被抹掉。
        Assert.Equal(300f, first.X);
        Assert.Equal(120f, first.Y);
        // 新窗格的每行个数来自它自己的声明，不是第一个窗格的。
        Assert.Equal(2, second.PerRow);
        // 首次出现全可见、默认锁定（平时点开关不会误拖，要调位置先解锁）。
        Assert.True(second.Visible);
        Assert.True(second.Locked);
        Assert.Equal(OverlayLayoutLimits.DefaultPaneAlpha, second.Alpha, 3);
        Assert.Equal(["x", "y"], second.Order);
        Assert.Empty(second.Hidden);

        Assert.Equal(OverlayGrid.BelowPane(first), new Vector2(second.X, second.Y));
    }

    // 作者删掉一个窗格（或改了 paneKey）之后，存档里那一份要跟着消失，否则它永远占着一份布局。
    [Fact]
    public void ARemovedPaneIsDropped()
    {
        var stored = Layout(Pane("p1", order: ["a"]), Pane("gone", order: ["x"]));
        var declared = new[] { Pane("p1", items: ["a"]) };

        Assert.Equal(["p1"], OverlayLayoutReconcile.Apply(stored, declared, Owner).Panes.Select(pane => pane.PaneKey));
    }

    // 越界数值在读取时 clamp 至 `OverlayLayoutLimits` 区间，避免单个损坏字段重置整份布局。
    [Fact]
    public void OutOfRangeNumbersAreClampedNotRejected()
    {
        var stored = Layout(Pane(
            "p1",
            order: ["a"],
            perRow: 0,
            alpha: 0.99));
        var declared = new[] { Pane("p1", items: ["a"]) };

        var pane = Assert.Single(OverlayLayoutReconcile.Apply(stored, declared, Owner).Panes);

        Assert.Equal(1, pane.PerRow);              // < 1 → 1
        Assert.Equal(0.99, pane.Alpha, 3);         // 已在 0.0..1.0 里：不动
    }

    // 首次加载（磁盘上什么都没有）：每个声明的窗格都要有一份默认布局，不是空列表。
    [Fact]
    public void NullStoredLayoutYieldsDefaults()
    {
        var declared = new[] { Pane("p1", items: ["a", "b"]) };

        var layout = OverlayLayoutReconcile.Apply(null, declared, Owner);

        Assert.Equal(OverlayLayoutLimits.SchemaVersion, layout.SchemaVersion);
        Assert.Equal(Owner, layout.Owner);
        Assert.Equal(0, layout.Revision);
        Assert.False(layout.Clickthrough);
        // 主色是布局文件的顶层字段（per-ACR），没存过就得有一个能看的默认值。
        Assert.Equal(3, layout.AccentColor.Length);

        var pane = Assert.Single(layout.Panes);
        Assert.Equal("p1", pane.PaneKey);
        Assert.True(pane.Visible);
        Assert.True(pane.Locked);
        Assert.Equal(OverlayLayoutLimits.DefaultPaneAlpha, pane.Alpha, 3);
        Assert.Equal(["a", "b"], pane.Order);
        Assert.Empty(pane.Hidden);
        // 第一个窗格落在默认原点；其余窗格按 `OverlayGrid.BelowPane` 往下排。
        Assert.Equal(OverlayLayoutLimits.DefaultOriginX, pane.X);
        Assert.Equal(OverlayLayoutLimits.DefaultOriginY, pane.Y);
    }

    // 空窗格不能被移除：用户把所有项隐藏后仍需通过该窗格所在节重新打开。
    [Fact]
    public void APaneWithNoVisibleItemsIsStillKept()
    {
        var stored = Layout(Pane("p1", order: ["a"], hidden: ["a"]));
        var declared = new[] { Pane("p1", items: ["a"]) };

        var pane = Assert.Single(OverlayLayoutReconcile.Apply(stored, declared, Owner).Panes);

        Assert.Equal("p1", pane.PaneKey);
        Assert.Equal(["a"], pane.Order);
        Assert.Equal(["a"], pane.Hidden);
    }

    [Fact]
    public void V2LayoutAutomaticallyUpgradesToTheCurrentVersionWithDefaults()
    {
        var v2 = new OverlayLayout(
            SchemaVersion: 2,
            Owner,
            Revision: 12,
            [Pane("p1", order: ["b", "a"], x: 240, y: 180, perRow: 3, alpha: 0.75, locked: true)],
            [0.9, 0.2, 0.3],
            Clickthrough: true);

        var declared = new[] { Pane("p1", items: ["a", "b"]) };
        var upgraded = OverlayLayoutReconcile.Apply(v2, declared, Owner);

        Assert.Equal(OverlayLayoutLimits.SchemaVersion, upgraded.SchemaVersion);
        Assert.Equal(12, upgraded.Revision);
        Assert.True(upgraded.Clickthrough);
        Assert.Equal([0.9, 0.2, 0.3], upgraded.AccentColor);
        Assert.Equal(OverlayLayoutLimits.DefaultIconSize, upgraded.IconSize);
        Assert.Equal(OverlayLayoutLimits.DefaultPillHeight, upgraded.PillHeight);
        Assert.Equal(OverlayLayoutLimits.DefaultItemSpacing, upgraded.ItemSpacing);
        Assert.True(upgraded.HideTitleWhenLocked);
        Assert.False(upgraded.HubOpen);
        Assert.Empty(upgraded.StandalonePanels);

        var pane = Assert.Single(upgraded.Panes);
        Assert.Equal(240f, pane.X);
        Assert.Equal(180f, pane.Y);
        Assert.Equal(3, pane.PerRow);
        Assert.Equal(0.75, pane.Alpha, 3);
        Assert.True(pane.Locked);
        Assert.Equal(["b", "a"], pane.Order);
    }

    // v3 的“默认不透明”窗格升级到 v4 后改为透明背景；用户显式调过的 alpha 原样保留。
    [Fact]
    public void V3OpaquePanesMigrateToTheDefaultBackingAndUserAlphaIsKept()
    {
        var v3 = new OverlayLayout(
            SchemaVersion: 3,
            Owner,
            Revision: 7,
            [Pane("p1", order: ["a"], alpha: 1.0), Pane("p2", order: ["b"], alpha: 0.6)],
            [0.2, 0.4, 0.6],
            Clickthrough: false);

        var reconciled = OverlayLayoutReconcile.Apply(
            v3,
            [Pane("p1", items: ["a"]), Pane("p2", items: ["b"])],
            Owner);

        Assert.Equal(OverlayLayoutLimits.DefaultPaneAlpha, reconciled.Panes[0].Alpha, 3);
        Assert.Equal(0.6, reconciled.Panes[1].Alpha, 3);
    }

    // 浮岛改版换了一批默认值。改版前存下的布局里，没调过的外观参数（还等于旧默认值）要跟着换成新默认值，
    // 否则老用户升级后看到的还是旧样子：没有半透明暗底、图标偏小、热键排成两排。输入照着真实的旧存档写。
    [Fact]
    public void ALayoutSavedBeforeTheIslandRestyleMovesItsUntouchedLookToTheNewDefaults()
    {
        var keys = new[] { "h1", "h2", "h3", "h4", "h5", "h6", "h7", "h8" };
        var saved = new OverlayLayout(
            SchemaVersion: 4,
            Owner,
            Revision: 122,
            [
                Pane("controls", order: ["a", "b"], x: 881, y: 437, perRow: 4, alpha: 0, locked: true),
                Pane("hotkeys", order: keys, x: 880, y: 288, perRow: 4, alpha: 0, locked: true),
            ],
            [0.9, 0.62, 0.16],
            Clickthrough: false)
        {
            IconSize = 40f,
            PillHeight = 28f,
            ItemSpacing = 6f,
            CapsuleX = 888f,
            CapsuleY = 223f,
        };
        var declared = new[]
        {
            Pane("controls", items: ["a", "b"]),
            new OverlayPane("hotkeys", "hotkeys.title", OverlayPaneKind.Hotkeys, keys, 4),
        };

        var migrated = OverlayLayoutReconcile.Apply(saved, declared, Owner);

        Assert.Equal(OverlayLayoutLimits.SchemaVersion, migrated.SchemaVersion);
        Assert.Equal(OverlayLayoutLimits.DefaultPaneAlpha, migrated.Panes[0].Alpha, 3);
        Assert.Equal(OverlayLayoutLimits.DefaultPaneAlpha, migrated.Panes[1].Alpha, 3);
        Assert.Equal(4, migrated.Panes[0].PerRow);
        Assert.Equal(OverlayLayoutLimits.DefaultHotkeysPerRow, migrated.Panes[1].PerRow);
        Assert.Equal(OverlayLayoutLimits.DefaultIconSize, migrated.IconSize);
        Assert.Equal(OverlayLayoutLimits.DefaultPillHeight, migrated.PillHeight);
        Assert.Equal(OverlayLayoutLimits.DefaultItemSpacing, migrated.ItemSpacing);

        // 用户自己的东西不动：选过的主色、摆好的位置、锁定状态、胶囊位置、修订号。
        Assert.Equal([0.9, 0.62, 0.16], migrated.AccentColor);
        Assert.Equal(881f, migrated.Panes[0].X);
        Assert.Equal(288f, migrated.Panes[1].Y);
        Assert.True(migrated.Panes[0].Locked);
        Assert.Equal(888f, migrated.CapsuleX);
        Assert.Equal(122, migrated.Revision);
    }

    // 改版前用户自己调过的值（不等于旧默认值）原样保留；只有没换过的旧默认主色跟着换成新默认主色。
    [Fact]
    public void LookSettingsTheUserChangedBeforeTheIslandRestyleAreKept()
    {
        var saved = new OverlayLayout(
            SchemaVersion: 4,
            Owner,
            Revision: 3,
            [Pane("hotkeys", order: ["a", "b"], perRow: 2, alpha: 0.4)],
            [0.35, 0.65, 0.95],
            Clickthrough: false)
        {
            IconSize = 52f,
            PillHeight = 30f,
            ItemSpacing = 8f,
        };
        var declared = new[] { new OverlayPane("hotkeys", "hotkeys.title", OverlayPaneKind.Hotkeys, ["a", "b"], 4) };

        var migrated = OverlayLayoutReconcile.Apply(saved, declared, Owner);

        var pane = Assert.Single(migrated.Panes);
        Assert.Equal(0.4, pane.Alpha, 3);
        Assert.Equal(2, pane.PerRow);
        Assert.Equal(52f, migrated.IconSize);
        Assert.Equal(30f, migrated.PillHeight);
        Assert.Equal(8f, migrated.ItemSpacing);
        Assert.Equal(OverlayLayoutLimits.DefaultAccentColor(), migrated.AccentColor);
    }

    // "解锁"从 v6 起变成调整位置模式（解锁期间开关和热键不响应点击）。更早的存档里没锁的面板当时照样点得动，
    // 升级后必须先锁上，否则老用户一更新开关就点不动了；位置原样保留。外观迁移只对 v5 之前的存档做，v5 的存档不再重迁。
    [Fact]
    public void ALayoutSavedBeforeEditModeHasItsPanesLockedSoTheirButtonsKeepWorking()
    {
        var saved = new OverlayLayout(
            SchemaVersion: 5,
            Owner,
            Revision: 9,
            [
                Pane("controls", order: ["a", "b"], x: 300, y: 200, perRow: 4, alpha: 0, locked: false),
                Pane("hotkeys", order: ["h1", "h2"], x: 300, y: 320, perRow: 4, alpha: 0.5, locked: true),
            ],
            [0.35, 0.65, 0.95],
            Clickthrough: false)
        {
            IconSize = 40f,
            PillHeight = 28f,
            ItemSpacing = 6f,
        };
        var declared = new[]
        {
            Pane("controls", items: ["a", "b"]),
            new OverlayPane("hotkeys", "hotkeys.title", OverlayPaneKind.Hotkeys, ["h1", "h2"], 4),
        };

        var migrated = OverlayLayoutReconcile.Apply(saved, declared, Owner);

        Assert.Equal(OverlayLayoutLimits.SchemaVersion, migrated.SchemaVersion);
        Assert.All(migrated.Panes, pane => Assert.True(pane.Locked));
        Assert.Equal(300f, migrated.Panes[0].X);
        Assert.Equal(200f, migrated.Panes[0].Y);
        // v5 存档里的外观是用户在改版之后自己定的：全透明底、小图标、旧主色、每行 4 个都不再被迁走。
        Assert.Equal(0d, migrated.Panes[0].Alpha, 3);
        Assert.Equal(4, migrated.Panes[1].PerRow);
        Assert.Equal(40f, migrated.IconSize);
        Assert.Equal(28f, migrated.PillHeight);
        Assert.Equal(6f, migrated.ItemSpacing);
        Assert.Equal([0.35, 0.65, 0.95], migrated.AccentColor);

        // 之后用户自己解锁去调位置：再读回来仍然是解锁的，不会每次都被锁回去。
        var unlocked = OverlayLayoutEdit.SetAllLocked(migrated, false);
        Assert.All(OverlayLayoutReconcile.Apply(unlocked, declared, Owner).Panes, pane => Assert.False(pane.Locked));
    }

    // 迁移只做一次：改版之后存下的布局里，用户特意调回去的值（全透明底、小图标）不会再被改掉。
    [Fact]
    public void ALayoutSavedAfterTheIslandRestyleIsNeverMigratedAgain()
    {
        var saved = Layout(Pane("hotkeys", order: ["a", "b"], perRow: 4, alpha: 0)) with
        {
            IconSize = 40f,
            PillHeight = 28f,
            ItemSpacing = 6f,
        };
        var declared = new[] { new OverlayPane("hotkeys", "hotkeys.title", OverlayPaneKind.Hotkeys, ["a", "b"], 4) };

        var reconciled = OverlayLayoutReconcile.Apply(saved, declared, Owner);

        var pane = Assert.Single(reconciled.Panes);
        Assert.Equal(0d, pane.Alpha, 3);
        Assert.Equal(4, pane.PerRow);
        Assert.Equal(40f, reconciled.IconSize);
        Assert.Equal(28f, reconciled.PillHeight);
        Assert.Equal(6f, reconciled.ItemSpacing);
    }

    // v7 把默认项间距从 4 改为 10：v5/v6 存档里还停在 4 的迁到 10，用户调过的值保留；
    // v7 起用户手动调回 4 不再被二次迁移。
    [Fact]
    public void ALayoutBeforeTheSpacingDefaultChangeMigratesUntouchedSpacing()
    {
        var declared = new[] { Pane("p1", items: ["a"]) };
        var untouched = Layout(Pane("p1", order: ["a"])) with
        {
            SchemaVersion = 6,
            ItemSpacing = OverlayLayoutLimits.LegacyItemSpacingV6,
        };
        var v5Untouched = Layout(Pane("p1", order: ["a"])) with
        {
            SchemaVersion = 5,
            ItemSpacing = OverlayLayoutLimits.LegacyItemSpacingV6,
        };
        var adjusted = Layout(Pane("p1", order: ["a"])) with
        {
            SchemaVersion = 6,
            ItemSpacing = 7f,
        };
        var manualAfterV7 = Layout(Pane("p1", order: ["a"])) with
        {
            SchemaVersion = 7,
            ItemSpacing = OverlayLayoutLimits.LegacyItemSpacingV6,
        };

        Assert.Equal(10f, OverlayLayoutReconcile.Apply(untouched, declared, Owner).ItemSpacing);
        Assert.Equal(10f, OverlayLayoutReconcile.Apply(v5Untouched, declared, Owner).ItemSpacing);
        Assert.Equal(7f, OverlayLayoutReconcile.Apply(adjusted, declared, Owner).ItemSpacing);
        Assert.Equal(4f, OverlayLayoutReconcile.Apply(manualAfterV7, declared, Owner).ItemSpacing);
    }

    [Fact]
    public void V4OutOfRangeDimensionsAreClamped()
    {
        var stored = Layout(Pane("p1", order: ["a"])) with
        {
            IconSize = 999f,
            PillHeight = 5f,
            ItemSpacing = float.NaN,
        };

        var reconciled = OverlayLayoutReconcile.Apply(stored, [Pane("p1", items: ["a"])], Owner);

        Assert.Equal(OverlayLayoutLimits.MaxIconSize, reconciled.IconSize);
        Assert.Equal(OverlayLayoutLimits.MinPillHeight, reconciled.PillHeight);
        Assert.Equal(OverlayLayoutLimits.MinItemSpacing, reconciled.ItemSpacing);
    }

    [Fact]
    public void StandalonePanelsReconcilePreservesUserChangesAddsNewAndDropsRemoved()
    {
        var stored = Layout(Pane("p1", order: ["a"])) with
        {
            StandalonePanels =
            [
                new("panel.keep", PoppedOut: true, Visible: false, X: 510, Y: 220, Alpha: 0.8, Locked: true),
                new("panel.removed", PoppedOut: true, Visible: true, X: 100, Y: 100, Alpha: 1.0, Locked: false),
            ],
        };
        var declaredPanels = new StandalonePanelDescriptor[]
        {
            new("panel.keep", "title.keep", DefaultOpen: true, DefaultPoppedOut: false),
            new("panel.added", "title.added", DefaultOpen: true, DefaultPoppedOut: true),
        };

        var reconciled = OverlayLayoutReconcile.Apply(stored, [Pane("p1", items: ["a"])], Owner, declaredPanels);

        Assert.Equal(2, reconciled.StandalonePanels.Count);
        var kept = reconciled.StandalonePanels[0];
        Assert.Equal("panel.keep", kept.PanelKey);
        Assert.True(kept.PoppedOut);
        Assert.False(kept.Visible);
        Assert.Equal(510f, kept.X);
        Assert.Equal(220f, kept.Y);
        Assert.Equal(0.8, kept.Alpha, 3);
        Assert.True(kept.Locked);

        var added = reconciled.StandalonePanels[1];
        Assert.Equal("panel.added", added.PanelKey);
        Assert.True(added.PoppedOut);
        Assert.True(added.Visible);
        Assert.Equal(OverlayLayoutLimits.DefaultPanelAlpha, added.Alpha, 3);
    }

    [Fact]
    public void OverlayLayoutEditHandlesV4StyleHubAndStandalonePanels()
    {
        var initial = OverlayLayoutReconcile.Apply(null, [Pane("p1", items: ["a"])], Owner,
            [new StandalonePanelDescriptor("debug", "title.debug", DefaultOpen: true, DefaultPoppedOut: false)]);

        // 无变化返回原实例，避免冗余落盘。
        Assert.Same(initial, OverlayLayoutEdit.SetIconSize(initial, initial.IconSize));
        Assert.Same(initial, OverlayLayoutEdit.SetPillHeight(initial, initial.PillHeight));
        Assert.Same(initial, OverlayLayoutEdit.SetItemSpacing(initial, initial.ItemSpacing));
        Assert.Same(initial, OverlayLayoutEdit.SetHideTitleWhenLocked(initial, initial.HideTitleWhenLocked));
        Assert.Same(initial, OverlayLayoutEdit.SetHubOpen(initial, initial.HubOpen));
        Assert.Same(initial, OverlayLayoutEdit.UpdateStandalonePanel(initial, "missing", p => p with { Locked = true }));

        var edited = OverlayLayoutEdit.SetIconSize(initial, 100f);
        Assert.Equal(OverlayLayoutLimits.MaxIconSize, edited.IconSize);
        edited = OverlayLayoutEdit.SetPillHeight(edited, 10f);
        Assert.Equal(OverlayLayoutLimits.MinPillHeight, edited.PillHeight);
        edited = OverlayLayoutEdit.SetItemSpacing(edited, 50f);
        Assert.Equal(OverlayLayoutLimits.MaxItemSpacing, edited.ItemSpacing);
        edited = OverlayLayoutEdit.SetHideTitleWhenLocked(edited, false);
        Assert.False(edited.HideTitleWhenLocked);
        edited = OverlayLayoutEdit.SetHubOpen(edited, true);
        Assert.True(edited.HubOpen);
        edited = OverlayLayoutEdit.SetAccentColor(edited, 2.0, -1.0, 0.5);
        Assert.Equal([1.0, 0.0, 0.5], edited.AccentColor);
        edited = OverlayLayoutEdit.SetAllAlpha(edited, 0.5);
        Assert.Equal(0.5, edited.Panes[0].Alpha, 3);

        var popped = OverlayLayoutEdit.ToggleStandalonePanelPopout(edited, "debug");
        Assert.True(popped.StandalonePanels[0].PoppedOut);
        Assert.True(popped.StandalonePanels[0].Visible);

        var reset = OverlayLayoutEdit.ResetStyle(popped);
        Assert.Equal(OverlayLayoutLimits.DefaultIconSize, reset.IconSize);
        Assert.Equal(OverlayLayoutLimits.DefaultPillHeight, reset.PillHeight);
        Assert.Equal(OverlayLayoutLimits.DefaultItemSpacing, reset.ItemSpacing);
        Assert.True(reset.HideTitleWhenLocked);
        Assert.False(reset.Clickthrough);
        Assert.Equal(OverlayLayoutLimits.DefaultPaneAlpha, reset.Panes[0].Alpha, 3);
        Assert.Equal(OverlayLayoutLimits.DefaultAccentColor(), reset.AccentColor);
        // ResetStyle 不应改变 HubOpen 或 StandalonePanels 弹出态。
        Assert.True(reset.HubOpen);
        Assert.True(reset.StandalonePanels[0].PoppedOut);
    }

    // 热键面板是一条"坞"：新窗格 8 个以内默认排成一排，声明得更宽的照声明；开关面板照声明不变。
    [Fact]
    public void ANewHotkeyPaneDefaultsToOneRowWhileControlsKeepTheDeclaredWidth()
    {
        var declared = new[]
        {
            new OverlayPane("hotkeys", "hotkeys.title", OverlayPaneKind.Hotkeys, ["a", "b"], 4),
            new OverlayPane("wide", "wide.title", OverlayPaneKind.Hotkeys, ["a", "b"], 10),
            Pane("controls", items: ["x", "y"], perRow: 4),
        };

        var panes = OverlayLayoutReconcile.Apply(null, declared, Owner).Panes;

        Assert.Equal(OverlayLayoutLimits.DefaultHotkeysPerRow, panes[0].PerRow);
        Assert.Equal(10, panes[1].PerRow);
        Assert.Equal(4, panes[2].PerRow);
    }

    // 用户存过的每行个数不被新的默认值改掉。
    [Fact]
    public void AStoredHotkeyPaneKeepsItsRowWidth()
    {
        var stored = Layout(Pane("hotkeys", order: ["a", "b"], perRow: 4));
        var declared = new[] { new OverlayPane("hotkeys", "hotkeys.title", OverlayPaneKind.Hotkeys, ["a", "b"], 4) };

        Assert.Equal(4, Assert.Single(OverlayLayoutReconcile.Apply(stored, declared, Owner).Panes).PerRow);
    }

    // 状态胶囊的显隐与位置跟着存档走；只有一个分量或坏值时当作没摆过。
    [Fact]
    public void TheCapsulePlacementSurvivesReconcileAndBrokenValuesFallBackToUnplaced()
    {
        var declared = new[] { Pane("p1", items: ["a"]) };
        var placed = Layout(Pane("p1", order: ["a"])) with { CapsuleVisible = false, CapsuleX = 300f, CapsuleY = 60f };
        var broken = Layout(Pane("p1", order: ["a"])) with { CapsuleX = float.NaN, CapsuleY = 60f };
        var half = Layout(Pane("p1", order: ["a"])) with { CapsuleX = 300f };

        var kept = OverlayLayoutReconcile.Apply(placed, declared, Owner);
        Assert.False(kept.CapsuleVisible);
        Assert.Equal(300f, kept.CapsuleX);
        Assert.Equal(60f, kept.CapsuleY);

        Assert.Null(OverlayLayoutReconcile.Apply(broken, declared, Owner).CapsuleX);
        Assert.Null(OverlayLayoutReconcile.Apply(half, declared, Owner).CapsuleX);

        var fresh = OverlayLayoutReconcile.Apply(null, declared, Owner);
        Assert.True(fresh.CapsuleVisible);
        Assert.Null(fresh.CapsuleX);
    }

    // 快捷面板的"解锁调整位置 / 锁定位置"一次作用于全部窗格。
    [Fact]
    public void LockingAllPanesTouchesEveryPaneAndReportsWhetherAnyIsStillUnlocked()
    {
        var layout = Layout(Pane("p1", order: ["a"], locked: true), Pane("p2", order: ["b"], locked: false));
        Assert.True(OverlayLayoutEdit.AnyPaneUnlocked(layout));

        var locked = OverlayLayoutEdit.SetAllLocked(layout, true);
        Assert.All(locked.Panes, pane => Assert.True(pane.Locked));
        Assert.False(OverlayLayoutEdit.AnyPaneUnlocked(locked));
        Assert.Same(locked, OverlayLayoutEdit.SetAllLocked(locked, true));

        Assert.All(OverlayLayoutEdit.SetAllLocked(locked, false).Panes, pane => Assert.False(pane.Locked));
    }

    // 精简模式与"显示浮层标题"是后加的字段：旧存档里没有时取默认值（不精简、显示标题），存过之后经过 reconcile 与升级都原样保留。
    [Fact]
    public void TheCompactCapsuleAndPaneTitleChoicesSurviveReconcileAndUpgrade()
    {
        OverlayPane[] declared = [Pane("p1", items: ["a"])];
        var fresh = OverlayLayoutReconcile.Apply(null, declared, Owner);
        Assert.False(fresh.CapsuleCompact);
        Assert.False(fresh.CapsuleCompactHidesOverlays);
        Assert.True(fresh.CapsuleActivityVisible);
        Assert.True(fresh.PaneTitles);

        var chosen = OverlayLayoutEdit.SetPaneTitles(
            OverlayLayoutEdit.SetCapsuleActivityVisible(
                OverlayLayoutEdit.SetCapsuleCompactHidesOverlays(
                    OverlayLayoutEdit.SetCapsuleCompact(Layout(Pane("p1", order: ["a"])), true),
                    true),
                false),
            false);
        Assert.Same(chosen, OverlayLayoutEdit.SetCapsuleCompactHidesOverlays(chosen, true));
        Assert.Same(chosen, OverlayLayoutEdit.SetCapsuleActivityVisible(chosen, false));
        var kept = OverlayLayoutReconcile.Apply(chosen, declared, Owner);
        Assert.True(kept.CapsuleCompact);
        Assert.True(kept.CapsuleCompactHidesOverlays);
        Assert.False(kept.CapsuleActivityVisible);
        Assert.False(kept.PaneTitles);

        var upgraded = OverlayLayoutReconcile.UpgradeIfNeeded(chosen with { SchemaVersion = OverlayLayoutLimits.SchemaVersion - 1 });
        Assert.NotNull(upgraded);
        Assert.True(upgraded.CapsuleCompact);
        Assert.True(upgraded.CapsuleCompactHidesOverlays);
        Assert.False(upgraded.CapsuleActivityVisible);
        Assert.False(upgraded.PaneTitles);
    }

    [Fact]
    public void LegacyCompactCapsuleKeepsTheOriginalControlsAndDistinguishesExplicitNone()
    {
        const CompactCapsuleItems legacy = CompactCapsuleItems.StatusText | CompactCapsuleItems.Toggle
            | CompactCapsuleItems.Stop | CompactCapsuleItems.ProactiveAttack;
        var old = JsonSerializer.Deserialize<StatusCapsuleSettings>("""{"Compact":true}""");
        Assert.NotNull(old);
        Assert.Equal(legacy, old.Normalize().CompactItems);
        var minimal = old with { CompactItems = CompactCapsuleItems.None };
        Assert.Same(minimal, minimal.Normalize());
        Assert.Equal(legacy, (old with { CompactItems = (CompactCapsuleItems)(-1) }).Normalize().CompactItems);
    }

    [Fact]
    public void CapsulePositionLockSurvivesSharedConfigAndLayoutReconciliation()
    {
        var legacy = JsonSerializer.Deserialize<StatusCapsuleSettings>("""{"Compact":true}""");
        Assert.NotNull(legacy);
        Assert.False(legacy.PositionLocked);
        var shared = legacy with { PositionLocked = true };
        var roundTrip = JsonSerializer.Deserialize<StatusCapsuleSettings>(JsonSerializer.Serialize(shared));
        Assert.True(roundTrip?.PositionLocked);

        OverlayPane[] declared = [Pane("p1", items: ["a"])];
        var fresh = OverlayLayoutReconcile.Apply(null, declared, Owner);
        Assert.False(fresh.CapsulePositionLocked);
        var edited = OverlayLayoutEdit.SetCapsulePositionLocked(fresh, true);
        var kept = OverlayLayoutReconcile.Apply(edited, declared, Owner);
        Assert.True(kept.CapsulePositionLocked);
        var upgraded = OverlayLayoutReconcile.UpgradeIfNeeded(kept with { SchemaVersion = OverlayLayoutLimits.SchemaVersion - 1 });
        Assert.True(upgraded?.CapsulePositionLocked);
        Assert.DoesNotContain("capsulePositionLocked", JsonSerializer.Serialize(kept), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(CompactCapsuleItems.None)]
    [InlineData(CompactCapsuleItems.Toggle)]
    [InlineData(CompactCapsuleItems.AcrName | CompactCapsuleItems.Quick | CompactCapsuleItems.Settings)]
    public void CompactChoicesSurviveLayoutReconciliationAndOnlyApplyWhileFolded(CompactCapsuleItems items)
    {
        OverlayPane[] declared = [Pane("p1", items: ["a"])];
        var fresh = OverlayLayoutReconcile.Apply(null, declared, Owner);
        Assert.Equal(CompactCapsuleItems.Default, fresh.CapsuleCompactItems);
        var edited = OverlayLayoutEdit.SetCapsuleCompactItems(fresh, items);
        Assert.Same(edited, OverlayLayoutEdit.SetCapsuleCompactItems(edited, items));
        Assert.Equal(CompactCapsuleItems.All, edited.VisibleCapsuleItems);
        var compact = OverlayLayoutEdit.SetCapsuleCompact(edited, true);
        var kept = OverlayLayoutReconcile.Apply(compact, declared, Owner);
        Assert.Equal(items, kept.VisibleCapsuleItems);
        var upgraded = OverlayLayoutReconcile.UpgradeIfNeeded(kept with { SchemaVersion = OverlayLayoutLimits.SchemaVersion - 1 });
        Assert.NotNull(upgraded);
        Assert.Equal(items, upgraded.VisibleCapsuleItems);
        var expanded = OverlayLayoutEdit.SetCapsuleCompact(upgraded, false);
        Assert.Equal(CompactCapsuleItems.All, expanded.VisibleCapsuleItems);
        Assert.Equal(items, OverlayLayoutEdit.SetCapsuleCompact(expanded, true).VisibleCapsuleItems);
    }

    // 状态胶囊缩放与背景不透明度：默认值、合法值保留、越界/NaN/0 归一化与无变化返回同一实例不变量。
    [Fact]
    public void CapsuleScaleAndBackgroundAlphaSurviveReconcileAndNormalizeInvalidValues()
    {
        OverlayPane[] declared = [Pane("p1", items: ["a"])];
        var fresh = OverlayLayoutReconcile.Apply(null, declared, Owner);
        Assert.Equal(StatusCapsuleSettings.DefaultScale, fresh.CapsuleScale);
        Assert.Equal(StatusCapsuleSettings.DefaultBackgroundAlpha, fresh.CapsuleBackgroundAlpha);

        var edited = OverlayLayoutEdit.SetCapsuleBackgroundAlpha(
            OverlayLayoutEdit.SetCapsuleScale(fresh, 1.3f),
            0.35f);
        Assert.Same(edited, OverlayLayoutEdit.SetCapsuleScale(edited, 1.3f));
        Assert.Same(edited, OverlayLayoutEdit.SetCapsuleBackgroundAlpha(edited, 0.35f));
        var kept = OverlayLayoutReconcile.Apply(edited, declared, Owner);
        Assert.Equal(1.3f, kept.CapsuleScale);
        Assert.Equal(0.35f, kept.CapsuleBackgroundAlpha);

        // 0% 背景不透明度是合法的全透明背景；缩放 <= 0 或非有限数回退默认 1.0。
        var transparent = OverlayLayoutReconcile.Apply(
            fresh with { CapsuleScale = 0f, CapsuleBackgroundAlpha = 0f },
            declared,
            Owner);
        Assert.Equal(StatusCapsuleSettings.DefaultScale, transparent.CapsuleScale);
        Assert.Equal(0f, transparent.CapsuleBackgroundAlpha);

        var clamped = OverlayLayoutReconcile.Apply(
            fresh with { CapsuleScale = 9f, CapsuleBackgroundAlpha = 2f },
            declared,
            Owner);
        Assert.Equal(StatusCapsuleSettings.MaxScale, clamped.CapsuleScale);
        Assert.Equal(StatusCapsuleSettings.MaxBackgroundAlpha, clamped.CapsuleBackgroundAlpha);

        var nonFinite = OverlayLayoutReconcile.Apply(
            fresh with { CapsuleScale = float.NaN, CapsuleBackgroundAlpha = float.PositiveInfinity },
            declared,
            Owner);
        Assert.Equal(StatusCapsuleSettings.DefaultScale, nonFinite.CapsuleScale);
        Assert.Equal(StatusCapsuleSettings.DefaultBackgroundAlpha, nonFinite.CapsuleBackgroundAlpha);

        var upgraded = OverlayLayoutReconcile.UpgradeIfNeeded(edited with { SchemaVersion = OverlayLayoutLimits.SchemaVersion - 1 });
        Assert.NotNull(upgraded);
        Assert.Equal(1.3f, upgraded.CapsuleScale);
        Assert.Equal(0.35f, upgraded.CapsuleBackgroundAlpha);
    }

    // 宿主默认样式：全新 ACR 的布局取宿主设置里的大小/主色/不透明度，已有存档的用户选择不受影响。
    [Fact]
    public void AFreshLayoutTakesHostDefaultsWhileStoredChoicesAreLeftAlone()
    {
        var defaults = new OverlayStyleDefaults
        {
            AccentColor = [0.1, 0.2, 0.3],
            IconSize = 52f,
            PillHeight = 36f,
            ItemSpacing = 9f,
            PaneAlpha = 0.55,
            HideTitleWhenLocked = false,
            PaneTitles = false,
            Clickthrough = true,
        }.Normalize();
        OverlayPane[] declared = [Pane("p1", items: ["a"])];

        var fresh = OverlayLayoutReconcile.Apply(null, declared, Owner, [], defaults);
        Assert.Equal([0.1, 0.2, 0.3], fresh.AccentColor);
        Assert.Equal(52f, fresh.IconSize);
        Assert.Equal(36f, fresh.PillHeight);
        Assert.Equal(9f, fresh.ItemSpacing);
        Assert.Equal(0.55, Assert.Single(fresh.Panes).Alpha, 3);
        Assert.False(fresh.HideTitleWhenLocked);
        Assert.False(fresh.PaneTitles);
        Assert.True(fresh.Clickthrough);

        // 已经存过的 ACR：用户的主色、尺寸与行为开关是自己的，宿主默认改了也不跟着变。
        var stored = Layout(Pane("p1", order: ["a"])) with
        {
            IconSize = 30f, AccentColor = [0.9, 0.8, 0.7],
            HideTitleWhenLocked = true, PaneTitles = true, Clickthrough = false,
        };
        var kept = OverlayLayoutReconcile.Apply(stored, declared, Owner, [], defaults);
        Assert.Equal([0.9, 0.8, 0.7], kept.AccentColor);
        Assert.Equal(30f, kept.IconSize);
        Assert.True(kept.HideTitleWhenLocked);
        Assert.True(kept.PaneTitles);
        Assert.False(kept.Clickthrough);
    }

    // 「恢复默认样式」按宿主设置里的值回填，但仍不碰位置、显隐、总览窗与独立面板弹出态。
    [Fact]
    public void ResetStyleRefillsFromHostDefaultsWithoutTouchingLayoutState()
    {
        var defaults = new OverlayStyleDefaults
        {
            AccentColor = [0.4, 0.5, 0.6],
            IconSize = 60f,
            PillHeight = 40f,
            ItemSpacing = 12f,
            PaneAlpha = 0.4,
            HideTitleWhenLocked = false,
            PaneTitles = false,
            Clickthrough = true,
        }.Normalize();
        var popped = OverlayLayoutEdit.ToggleStandalonePanelPopout(
            Layout(Pane("p1", order: ["a"])) with { HubOpen = true, CapsuleX = 120f }, "debug");

        var reset = OverlayLayoutEdit.ResetStyle(popped, defaults);
        Assert.Equal([0.4, 0.5, 0.6], reset.AccentColor);
        Assert.Equal(60f, reset.IconSize);
        Assert.Equal(40f, reset.PillHeight);
        Assert.Equal(12f, reset.ItemSpacing);
        Assert.Equal(0.4, reset.Panes[0].Alpha, 3);
        Assert.False(reset.HideTitleWhenLocked);
        Assert.False(reset.PaneTitles);
        Assert.True(reset.Clickthrough);
        Assert.True(reset.HubOpen);
        Assert.Equal(120f, reset.CapsuleX);
        Assert.True(reset.StandalonePanels[0].PoppedOut);
    }

    // 配置里的坏值（非有限数、越界）在读入时收敛，绘制与比较永远拿到合法区间；三个行为开关原样保留。
    [Fact]
    public void HostDefaultsNormalizeBadValuesAndKeepBehaviorFlags()
    {
        var defaults = new OverlayStyleDefaults
        {
            AccentColor = [2d, -1d, 0.5],
            IconSize = float.NaN,
            PillHeight = 999f,
            ItemSpacing = -3f,
            PaneAlpha = 4d,
            HideTitleWhenLocked = false,
            PaneTitles = false,
            Clickthrough = true,
        }.Normalize();

        Assert.Equal(OverlayLayoutLimits.DefaultAccentColor(), defaults.AccentColor);
        Assert.Equal(OverlayLayoutLimits.DefaultIconSize, defaults.IconSize);
        Assert.Equal(OverlayLayoutLimits.MaxPillHeight, defaults.PillHeight);
        Assert.Equal(OverlayLayoutLimits.MinItemSpacing, defaults.ItemSpacing);
        Assert.Equal(OverlayLayoutLimits.MaxAlpha, defaults.PaneAlpha);
        Assert.False(defaults.HideTitleWhenLocked);
        Assert.False(defaults.PaneTitles);
        Assert.True(defaults.Clickthrough);
    }

    // 没配过宿主默认时（null）走内置常量，老调用方与测试不用改签名。
    [Fact]
    public void NoHostDefaultsFallsBackToBuiltInConstants()
    {
        OverlayPane[] declared = [Pane("p1", items: ["a"])];
        var fresh = OverlayLayoutReconcile.Apply(null, declared, Owner, [], null);
        Assert.Equal(OverlayLayoutLimits.DefaultAccentColor(), fresh.AccentColor);
        Assert.Equal(OverlayLayoutLimits.DefaultIconSize, fresh.IconSize);
        Assert.Equal(OverlayLayoutLimits.DefaultPaneAlpha, Assert.Single(fresh.Panes).Alpha, 3);

        var reset = OverlayLayoutEdit.ResetStyle(fresh);
        Assert.Equal(OverlayLayoutLimits.DefaultAccentColor(), reset.AccentColor);
    }

    // 浮层内边距与项间距相等；热键窗格额外让出键位角标伸出的量。
    [Fact]
    public void PaneMetricsDerivePaddingFromItemSpacing()
    {
        var controls = OverlayPaneMetrics.ForPane(OverlayPaneKind.Controls, 4f);
        Assert.Equal(4f, controls.ItemSpacing);
        Assert.Equal(4f, controls.PaddingX, 3);
        Assert.Equal(4f, controls.PaddingY, 3);
        Assert.Equal(0f, controls.ExtraBottom);

        var hotkeys = OverlayPaneMetrics.ForPane(OverlayPaneKind.Hotkeys, 8f);
        Assert.Equal(8f + OverlayLayoutLimits.HotkeyExtraSpacing, hotkeys.ItemSpacing);
        Assert.Equal(8f + HotkeyIconSkin.BadgeOverhangX, hotkeys.PaddingX, 3);
        Assert.Equal(8f, hotkeys.PaddingY, 3);
        Assert.Equal(HotkeyIconSkin.BadgeOverhangY, hotkeys.ExtraBottom);
    }

    // 越界项间距先钳回合法区间，再推导内边距。
    [Fact]
    public void PaneMetricsClampItemSpacing()
    {
        var tiny = OverlayPaneMetrics.ForPane(OverlayPaneKind.Controls, -100f);
        Assert.Equal(OverlayLayoutLimits.MinItemSpacing, tiny.ItemSpacing);
        Assert.Equal(OverlayLayoutLimits.MinItemSpacing, tiny.PaddingX, 3);

        var huge = OverlayPaneMetrics.ForPane(OverlayPaneKind.Hotkeys, 100f);
        Assert.Equal(OverlayLayoutLimits.MaxItemSpacing + OverlayLayoutLimits.HotkeyExtraSpacing, huge.ItemSpacing);
        Assert.Equal(OverlayLayoutLimits.MaxItemSpacing + HotkeyIconSkin.BadgeOverhangX, huge.PaddingX, 3);

        // 非有限值兜底到当前默认间距（NaN 会让 Math.Clamp 直接透传）。
        var nan = OverlayPaneMetrics.ForPane(OverlayPaneKind.Controls, float.NaN);
        Assert.Equal(OverlayLayoutLimits.DefaultItemSpacing, nan.ItemSpacing);
        Assert.Equal(OverlayLayoutLimits.DefaultItemSpacing, nan.PaddingX, 3);

        var infinite = OverlayPaneMetrics.ForPane(OverlayPaneKind.Hotkeys, float.PositiveInfinity);
        Assert.Equal(OverlayLayoutLimits.DefaultItemSpacing + OverlayLayoutLimits.HotkeyExtraSpacing, infinite.ItemSpacing);
        Assert.Equal(OverlayLayoutLimits.DefaultItemSpacing + HotkeyIconSkin.BadgeOverhangX, infinite.PaddingX, 3);
    }

    [Fact]
    public void NullStoredLayoutAppliesDefaultHiddenKeys()
    {
        var declared = new[]
        {
            new OverlayPane("p1", "p1.title", OverlayPaneKind.Controls, ["job-a", "host.burst", "job-b"])
            {
                DefaultHiddenKeys = ["job-a", "job-b"],
            },
        };

        var pane = Assert.Single(OverlayLayoutReconcile.Apply(null, declared, Owner).Panes);

        Assert.Equal(["job-a", "host.burst", "job-b"], pane.Order);
        Assert.Equal(["job-a", "job-b"], pane.Hidden);
    }

    // v7 升级至 v8 时：声明在 DefaultHiddenKeys 中的项自动收进隐藏列表，用户原有的 Order/Hidden/位置与外观原样保留。
    [Fact]
    public void V7LayoutMigratesDefaultHiddenKeysIntoHidden()
    {
        var v7 = new OverlayLayout(
            SchemaVersion: 7,
            Owner,
            Revision: 9,
            [Pane("p1", order: ["job-a", "host.burst", "host.potion"], hidden: ["host.potion"], x: 180, y: 90, alpha: 0.5, locked: true)],
            [0.3, 0.4, 0.5],
            Clickthrough: false);
        var declared = new[]
        {
            new OverlayPane("p1", "p1.title", OverlayPaneKind.Controls, ["job-a", "host.burst", "host.potion"])
            {
                DefaultHiddenKeys = ["job-a"],
            },
        };

        var migrated = OverlayLayoutReconcile.Apply(v7, declared, Owner);
        var pane = Assert.Single(migrated.Panes);

        Assert.Equal(OverlayLayoutLimits.SchemaVersion, migrated.SchemaVersion);
        Assert.Equal(180f, pane.X);
        Assert.Equal(90f, pane.Y);
        Assert.Equal(0.5, pane.Alpha, 3);
        Assert.Equal(["job-a", "host.burst", "host.potion"], pane.Order);
        Assert.Equal(["host.potion", "job-a"], pane.Hidden);
    }

    // v8 存档中用户手动点亮过的项（仍在 Order 且不在 Hidden）不会被重新隐藏；新增的默认隐藏项仍自动隐藏。
    [Fact]
    public void V8UnhiddenDefaultHiddenItemStaysVisibleWhileNewOneStartsHidden()
    {
        var v8 = Layout(Pane("p1", order: ["job-a", "host.burst"], hidden: []));
        var declared = new[]
        {
            new OverlayPane("p1", "p1.title", OverlayPaneKind.Controls, ["job-a", "host.burst", "job-new"])
            {
                DefaultHiddenKeys = ["job-a", "job-new"],
            },
        };

        var pane = Assert.Single(OverlayLayoutReconcile.Apply(v8, declared, Owner).Panes);

        Assert.Equal(["job-a", "host.burst", "job-new"], pane.Order);
        Assert.Equal(["job-new"], pane.Hidden);
    }

    private static readonly SettingsOwner Owner = new(new RotationIdentity(new PackageId("package"), new RotationId("rotation")));

    private static OverlayPane Pane(string key, string[] items, int perRow = 4)
        => new(key, key + ".title", OverlayPaneKind.Controls, items, perRow);

    private static OverlayPaneLayout Pane(
        string key,
        string[] order,
        string[]? hidden = null,
        float x = 40,
        float y = 40,
        int perRow = 4,
        double alpha = 1.0,
        bool visible = true,
        bool locked = false)
        => new(key, visible, x, y, perRow, alpha, locked, order, hidden ?? []);

    private static OverlayLayout Layout(params OverlayPaneLayout[] panes)
        => new(OverlayLayoutLimits.SchemaVersion, Owner, 7, panes, [0.2, 0.4, 0.6], false);
}
