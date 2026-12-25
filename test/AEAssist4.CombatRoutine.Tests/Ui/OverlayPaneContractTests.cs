using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Framework.Windows;
using AEAssist4.Framework.Services;

namespace AEAssist4.CombatRoutine.Tests;

// 浮层窗格契约测试：验证 `RotationUi.Panes` 经 `Freeze` 后逐字段保留，以及未声明窗格时合成默认 Controls(Toggle) / Hotkeys 窗格的策略。
public sealed class OverlayPaneContractTests
{
    // 不声明窗格时合成两个：开关窗只收 Toggle，热键窗收全部。
    [Fact]
    public void EmptyPanesSynthesizeTwoPanes()
    {
        var ui = new RotationUi(
            [
                new("use_songs", "use_songs", UiControlKind.Toggle, SettingValue.FromBool(true)),
                new("press", "press", UiControlKind.Button, Binding: new(BindingKind.Command, "fire")),
                new("level", "level", UiControlKind.Slider, SettingValue.FromFiniteDouble(1), Minimum: 0, Maximum: 2, Step: 1),
            ],
            [],
            [
                new("hotkey.fire", "hotkey.fire", new HotkeyChord(0x31), new Binding(BindingKind.Command, "fire")),
                new("hotkey.other", "hotkey.other", new HotkeyChord(0x32), new Binding(BindingKind.Command, "fire")),
            ]);

        // 前提：这条声明确实没有窗格（否则下面测的就不是合成路径了）。
        Assert.Empty(ui.Panes);

        var panes = RotationUiService.BuildOverlayPanes(ui);
        Assert.Equal(2, panes.Count);

        var controls = panes.Single(x => x.Kind == OverlayPaneKind.Controls);
        // 只收 Toggle：Button 与值类控件在浮层里表达不出"按一下有确定后果"。
        Assert.Equal(["use_songs", FrameworkCombatToggle.AutoMitigation.Key, FrameworkCombatToggle.Burst.Key, FrameworkCombatToggle.Aoe.Key, FrameworkCombatToggle.AutoInterrupt.Key, FrameworkCombatToggle.AutoPotion.Key], controls.ItemKeys);
        // 合成窗格仅默认隐藏作者开关，保留 5 项宿主通用框架开关默认可见。
        Assert.Equal(["use_songs"], controls.DefaultHiddenKeys);
        // 合成窗格也得有稳定的 key（布局存档按它存）。
        Assert.False(string.IsNullOrWhiteSpace(controls.Key));
        // 空串 TitleKey = "这一格不显示标题文字"：合成窗格没有作者的词条可查，宿主不替它编一个。
        Assert.Equal(string.Empty, controls.TitleKey);

        var hotkeys = panes.Single(x => x.Kind == OverlayPaneKind.Hotkeys);
        Assert.Equal(["hotkey.fire", "hotkey.other"], hotkeys.ItemKeys);
        Assert.False(string.IsNullOrWhiteSpace(hotkeys.Key));
        Assert.Equal(string.Empty, hotkeys.TitleKey);

        // 两个窗格的 key 必须不同：它们是布局存档里的两个条目（也是两个 ImGui 窗口的 ID）。
        Assert.NotEqual(controls.Key, hotkeys.Key);
    }

    // 声明了窗格就不合成，且经 `Freeze` 后每个字段都还在——这是本文件的核心一条。
    [Fact]
    public async Task ADeclaredPaneSurvivesFreeze()
    {
        using var directory = new TemporaryDirectory();
        var definition = Ui(
            [new OverlayPane(
                Key: "bard.overlay.controls",
                TitleKey: "bard.overlay.controls.title",
                Kind: OverlayPaneKind.Controls,
                ItemKeys: ["one", "two"],
                DefaultPerRow: 3)
            {
                DefaultHiddenKeys = ["two"],
            }]);

        var service = new RotationUiService();
        var session = service.CreateSession(Identity, PackageSessionKey.Create("overlay-panes"), directory.Path, definition, new HashSet<string>());
        try
        {
            var pane = Assert.Single(session.Definition.Panes);
            Assert.Equal("bard.overlay.controls", pane.Key);
            Assert.Equal("bard.overlay.controls.title", pane.TitleKey);
            Assert.Equal(OverlayPaneKind.Controls, pane.Kind);
            Assert.Equal(["one", "two"], pane.ItemKeys);
            Assert.Equal(["two"], pane.DefaultHiddenKeys);
            Assert.Equal(3, pane.DefaultPerRow);
            // 窗格不再有按钮/字号默认值：尺寸由内容决定（`AlwaysAutoResize`）。
            // `IconFile` 是热键上的具名 init：漏抄 `Freeze` 的症状是"自定义图标永远不出现"。
            Assert.Equal("Spells/Potion.png", Assert.Single(session.Definition.Hotkeys).IconFile);
        }
        finally
        {
            session.Close();
            await session.DisposeAsync();
        }
    }

    // 空串 TitleKey 表示不显示标题文字，不以 paneKey 替代（与作者显式写 paneKey 区分）。
    [Fact]
    public async Task AnEmptyTitleKeyIsKeptAsIs()
    {
        using var directory = new TemporaryDirectory();
        var definition = Ui([new OverlayPane("bard.overlay.controls", string.Empty, OverlayPaneKind.Controls, ["one"])]);

        var service = new RotationUiService();
        var session = service.CreateSession(Identity, PackageSessionKey.Create("overlay-title"), directory.Path, definition, new HashSet<string>());
        try
        {
            var pane = Assert.Single(session.Definition.Panes);
            Assert.Equal(string.Empty, pane.TitleKey);
            Assert.Equal("bard.overlay.controls", pane.Key);
        }
        finally
        {
            session.Close();
            await session.DisposeAsync();
        }
    }

    [Fact]
    public void AnUnknownItemKeyIsRejectedAtCreateSession()
    {
        using var directory = new TemporaryDirectory();
        var definition = Ui([new OverlayPane("bard.overlay.controls", "bard.overlay.controls.title", OverlayPaneKind.Controls, ["one", "no-such-control"])]);

        var service = new RotationUiService();
        var error = Assert.Throws<ArgumentException>(() => service.CreateSession(Identity, PackageSessionKey.Create("overlay-unknown"), directory.Path, definition, new HashSet<string>()));
        Assert.Contains("no-such-control", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void APaneKeyMustBeUnique()
    {
        using var directory = new TemporaryDirectory();
        var definition = Ui(
            [new OverlayPane("bard.overlay.controls", "bard.overlay.controls.title", OverlayPaneKind.Controls, ["one"]),
             new OverlayPane("bard.overlay.controls", "bard.overlay.controls.title.2", OverlayPaneKind.Controls, ["two"])]);

        var service = new RotationUiService();
        var error = Assert.Throws<ArgumentException>(() => service.CreateSession(Identity, PackageSessionKey.Create("overlay-duplicate"), directory.Path, definition, new HashSet<string>()));
        Assert.Contains("bard.overlay.controls", error.Message, StringComparison.Ordinal);
    }

    // 一格的 ItemKeys 里同一个键出现两次，浮层上就是两个一样的按钮（点哪个都一样），
    // 而声明面、布局存档、渲染三处都各自"正常"——没有任何别的网会红。
    [Fact]
    public void ItemKeysMustNotRepeatInsideAPane()
    {
        using var directory = new TemporaryDirectory();
        var definition = Ui([new OverlayPane("bard.overlay.controls", "bard.overlay.controls.title", OverlayPaneKind.Controls, ["one", "one"])]);

        var service = new RotationUiService();
        var error = Assert.Throws<ArgumentException>(() => service.CreateSession(Identity, PackageSessionKey.Create("overlay-repeat"), directory.Path, definition, new HashSet<string>()));
        Assert.Contains("one", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DefaultHiddenKeysMustBelongToItemKeysAndNotRepeat()
    {
        using var directory = new TemporaryDirectory();
        var service = new RotationUiService();

        var unknown = Ui([new OverlayPane("bard.overlay.controls", "bard.overlay.controls.title", OverlayPaneKind.Controls, ["one"])
        {
            DefaultHiddenKeys = ["missing"],
        }]);
        var unknownError = Assert.Throws<ArgumentException>(() => service.CreateSession(Identity, PackageSessionKey.Create("overlay-hidden-unknown"), directory.Path, unknown, new HashSet<string>()));
        Assert.Contains("missing", unknownError.Message, StringComparison.Ordinal);

        var duplicate = Ui([new OverlayPane("bard.overlay.controls", "bard.overlay.controls.title", OverlayPaneKind.Controls, ["one"])
        {
            DefaultHiddenKeys = ["one", "one"],
        }]);
        var duplicateError = Assert.Throws<ArgumentException>(() => service.CreateSession(Identity, PackageSessionKey.Create("overlay-hidden-dup"), directory.Path, duplicate, new HashSet<string>()));
        Assert.Contains("one", duplicateError.Message, StringComparison.Ordinal);
    }

    // 窗格的 Kind 声明的是"键从哪个列表取"，所以两个方向都不许串：
    // 开关窗引用一条热键、热键窗引用一个控件，都是"查得到键但取不到项"的静默空窗格。
    [Fact]
    public void AControlsPaneMayNotReferenceAHotkey()
    {
        using var directory = new TemporaryDirectory();
        var service = new RotationUiService();

        var controlsPaneWithHotkey = Ui([new OverlayPane("bard.overlay.controls", "bard.overlay.controls.title", OverlayPaneKind.Controls, ["hotkey.dots-off"])]);
        var error = Assert.Throws<ArgumentException>(() => service.CreateSession(Identity, PackageSessionKey.Create("overlay-kind-a"), directory.Path, controlsPaneWithHotkey, new HashSet<string>()));
        Assert.Contains("hotkey.dots-off", error.Message, StringComparison.Ordinal);

        var hotkeysPaneWithControl = Ui([new OverlayPane("bard.overlay.hotkeys", "bard.overlay.hotkeys.title", OverlayPaneKind.Hotkeys, ["one"])]);
        var mirror = Assert.Throws<ArgumentException>(() => service.CreateSession(Identity, PackageSessionKey.Create("overlay-kind-b"), directory.Path, hotkeysPaneWithControl, new HashSet<string>()));
        Assert.Contains("one", mirror.Message, StringComparison.Ordinal);
    }

    // 图标路径仅允许 `Resources/` 下相对路径，声明校验期直接拒绝越界或外部路径。
    [Theory]
    [InlineData("../secret.png")]
    [InlineData("C:\\secret.png")]
    [InlineData("/secret.png")]
    [InlineData("http://example.invalid/secret.png")]
    public void AnIconFileOutsideTheResourcesDirectoryIsRejected(string iconFile)
    {
        using var directory = new TemporaryDirectory();
        var definition = Ui([]) with
        {
            Hotkeys =
            [
                new("hotkey.dots-off", "hotkey.dots-off", new HotkeyChord(0x31), new Binding(BindingKind.Mutation, "one.off"))
                {
                    IconFile = iconFile,
                },
            ],
        };

        var service = new RotationUiService();
        var error = Assert.Throws<ArgumentException>(() => service.CreateSession(Identity, PackageSessionKey.Create("overlay-icon"), directory.Path, definition, new HashSet<string>()));
        Assert.Contains("Invalid UI binding.", error.Message, StringComparison.Ordinal);
    }

    private static RotationIdentity Identity => new(new("package"), new("rotation"));

    // 一份最小但完整的声明：两个 Toggle、一条绑 mutation 的热键、一条 mutation 声明。
    // 热键绑 Mutation 而不是 Command 是为了不必再喂命令集合——这组测试没有一条是关于命令的。
    // 窗格是具名 init（不进主构造器），所以这里也只能写在对象初始化器里，与作者侧真实的写法一致。
    private static RotationUi Ui(IReadOnlyList<OverlayPane> panes)
        => new(
            [
                new("one", "one", UiControlKind.Toggle, SettingValue.FromBool(true)),
                new("two", "two", UiControlKind.Toggle, SettingValue.FromBool(true)),
            ],
            [],
            [new("hotkey.dots-off", "hotkey.dots-off", new HotkeyChord(0x31), new Binding(BindingKind.Mutation, "one.off"))
            {
                // 复杂热键（没有单一技能 id）用宿主 `Resources/` 下的图片：漏抄 `Freeze` 就不会出现在浮层上。
                IconFile = "Spells/Potion.png",
            }],
            [new("one.off", "one", SettingValue.FromBool(false))])
        {
            Panes = panes,
        };

}
