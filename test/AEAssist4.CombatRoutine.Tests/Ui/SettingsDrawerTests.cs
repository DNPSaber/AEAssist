using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Effects;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 设置抽屉与快捷面板的纯逻辑：一项设置算不算"改过"、搜索命中哪些、默认值怎么念、抽屉与开关滑块的位置。
public sealed class SettingsDrawerTests
{
    private static readonly UiControl Burst = new("burst", "loc.burst", UiControlKind.Toggle, SettingValue.FromBool(true));

    private static readonly UiControl Opener = new(
        "opener",
        "loc.opener",
        UiControlKind.Select,
        SettingValue.FromOptionKey("standard"),
        [new UiOption("standard", "loc.opener.standard"), new UiOption("3g100", "loc.opener.3g100")]);

    private static SettingRead Found(SettingValue value) => new(SettingReadStatus.Found, value, value.Kind, value.Kind);

    [Fact]
    public void ASettingCountsAsModifiedOnlyWhenItsValueLeavesTheDeclaredDefault()
    {
        Assert.False(SettingRows.IsModified(Burst, Found(SettingValue.FromBool(true))));
        Assert.True(SettingRows.IsModified(Burst, Found(SettingValue.FromBool(false))));
        Assert.True(SettingRows.IsModified(Opener, Found(SettingValue.FromOptionKey("3g100"))));

        // 读不到值的项、没有值的按钮都不算改过，否则会多出一个恢复不了的"已改"。
        Assert.False(SettingRows.IsModified(Burst, new SettingRead(SettingReadStatus.UnknownKey, default, SettingValueKind.Bool, default)));
        var button = new UiControl("go", "loc.go", UiControlKind.Button);
        Assert.False(SettingRows.IsModified(button, Found(SettingValue.FromBool(true))));

        // 列表按内容比，不按引用比：同样的顺序算没改，换了顺序才算改。
        var order = new UiControl("order", "loc.order", UiControlKind.OrderedUniqueList, SettingValue.FromOrderedUniqueList(["a", "b"]));
        Assert.False(SettingRows.IsModified(order, Found(SettingValue.FromOrderedUniqueList(["a", "b"]))));
        Assert.True(SettingRows.IsModified(order, Found(SettingValue.FromOrderedUniqueList(["b", "a"]))));
    }

    [Fact]
    public void TheModifiedCounterCountsExactlyTheSettingsThatDifferFromDefault()
    {
        UiControl[] definitions = [Burst, Opener];
        var owner = default(SettingsOwner);
        var untouched = new SettingSnapshot(owner, 1, new Dictionary<string, SettingValue>
        {
            ["burst"] = SettingValue.FromBool(true),
            ["opener"] = SettingValue.FromOptionKey("standard"),
        });
        var oneChanged = new SettingSnapshot(owner, 2, new Dictionary<string, SettingValue>
        {
            ["burst"] = SettingValue.FromBool(false),
            ["opener"] = SettingValue.FromOptionKey("standard"),
        });

        Assert.Equal(0, SettingRows.CountModified(definitions, untouched));
        Assert.Equal(1, SettingRows.CountModified(definitions, oneChanged));
    }

    [Fact]
    public void SearchMatchesTitleDescriptionOrSectionIgnoringCaseAndPadding()
    {
        Assert.True(SettingRows.Matches(null, "Burst", null, null));
        Assert.True(SettingRows.Matches("   ", "Burst", null, null));
        Assert.True(SettingRows.Matches("bur", "Burst", null, null));
        Assert.True(SettingRows.Matches(" POTION ", "Burst", "Use a potion in the opener", null));
        Assert.True(SettingRows.Matches("timing", "Burst", null, "Timing"));
        Assert.False(SettingRows.Matches("mitigation", "Burst", "Use a potion in the opener", "Timing"));
    }

    [Fact]
    public void TheDefaultValueIsDescribedInWordsTheUserCanRead()
    {
        static string Localize(string key) => key == "loc.opener.standard" ? "Standard" : key;

        Assert.Equal("on", SettingRows.DescribeDefault(Burst, Localize, "on", "off"));
        Assert.Equal("Standard", SettingRows.DescribeDefault(Opener, Localize, "on", "off"));

        var seconds = new UiControl("hold", "loc.hold", UiControlKind.Slider, SettingValue.FromFiniteDouble(30), Minimum: 0, Maximum: 60, Step: 1);
        Assert.Equal("30", SettingRows.DescribeDefault(seconds, Localize, "on", "off"));
        var ratio = new UiControl("ratio", "loc.ratio", UiControlKind.Slider, SettingValue.FromFiniteDouble(0.5), Minimum: 0, Maximum: 1, Step: 0.1);
        Assert.Equal("0.5", SettingRows.DescribeDefault(ratio, Localize, "on", "off"));

        // 列表念不成一句话：只显示"已改"，不硬凑默认值。
        var order = new UiControl("order", "loc.order", UiControlKind.OrderedUniqueList, SettingValue.FromOrderedUniqueList(["a", "b"]));
        Assert.Null(SettingRows.DescribeDefault(order, Localize, "on", "off"));
    }

    [Fact]
    public void TheQuickPanelOpenerRowAppearsOnlyForADropdownNamedOpener()
    {
        var inSettings = new RotationUi([Burst], [Opener], []);
        Assert.Same(Opener, SettingRows.FindOpener(inSettings, out var isSetting));
        Assert.True(isSetting);

        var inControls = new RotationUi([Opener], [], []);
        Assert.Same(Opener, SettingRows.FindOpener(inControls, out isSetting));
        Assert.False(isSetting);

        // 同名但不是下拉项（比如一个开关）不算起手选择。
        var toggleNamedOpener = new UiControl("opener", "loc.opener", UiControlKind.Toggle, SettingValue.FromBool(true));
        Assert.Null(SettingRows.FindOpener(new RotationUi([Burst], [toggleNamedOpener], []), out _));
    }

    // 设置面板贴着状态胶囊展开：先看游戏窗口里胶囊上下哪边放得下，左右放不下就换成右对齐，始终留在窗口里。
    [Fact]
    public void TheSettingsPanelOpensNextToTheCapsuleOnWhicheverSideHasRoom()
    {
        var viewMin = new Vector2(0f, 0f);
        var viewMax = new Vector2(1920f, 1080f);

        // 胶囊在屏幕顶部：往下展开，左边缘与胶囊对齐，离胶囊 8，高度用满设计上限 620。
        SettingsDrawer.Place(new Vector2(700f, 20f), new Vector2(1220f, 68f), viewMin, viewMax, 420f, 620f, 320f, 8f, 12f,
            out var position, out var height, out var upward);
        Assert.False(upward);
        Assert.Equal(new Vector2(700f, 76f), position);
        Assert.Equal(620f, height);

        // 胶囊拖到屏幕底部：下面放不下最小高度、上面更宽敞，于是往上展开，底边贴着胶囊。
        SettingsDrawer.Place(new Vector2(700f, 1000f), new Vector2(1220f, 1048f), viewMin, viewMax, 420f, 620f, 320f, 8f, 12f,
            out position, out height, out upward);
        Assert.True(upward);
        Assert.Equal(620f, height);
        Assert.Equal(1000f - 8f - 620f, position.Y);

        // 胶囊在屏幕中间偏下、下方还剩 400：够最小高度，仍然往下，但高度只取放得下的那么多。
        SettingsDrawer.Place(new Vector2(700f, 620f), new Vector2(1220f, 660f), viewMin, viewMax, 420f, 620f, 320f, 8f, 12f,
            out position, out height, out upward);
        Assert.False(upward);
        Assert.Equal(668f, position.Y);
        Assert.Equal(1080f - 12f - 668f, height);

        // 胶囊贴着屏幕右边：左对齐会伸出屏幕，改成与胶囊右边缘对齐。
        SettingsDrawer.Place(new Vector2(1500f, 20f), new Vector2(1900f, 68f), viewMin, viewMax, 420f, 620f, 320f, 8f, 12f,
            out position, out _, out _);
        Assert.Equal(1480f, position.X);

        // 游戏窗口很矮（比如窗口化 600 高）：面板缩到窗口内，上下各留外边距，不会伸出去。
        SettingsDrawer.Place(new Vector2(100f, 280f), new Vector2(620f, 328f), viewMin, new Vector2(1280f, 600f), 420f, 620f, 320f, 8f, 12f,
            out position, out height, out _);
        Assert.True(position.Y >= 12f);
        Assert.True(position.Y + height <= 600f - 12f + 0.01f);
        Assert.True(height >= 240f);
    }

    // 展开时高度从 0 长到全高，中途略微冲过全高再落回（回弹），停下时正好是全高。
    // 热键、外观、日志几页比循环页宽；游戏窗口放不下那么宽时，面板只占放得下的宽度（两边各留边距），不伸出窗口。
    [Fact]
    public void WiderPagesGetAWiderPanelButNeverWiderThanTheGameWindowAllows()
    {
        Assert.True(SettingsDrawer.TabWidth(1) > SettingsDrawer.TabWidth(0));
        Assert.True(SettingsDrawer.TabWidth(2) > SettingsDrawer.TabWidth(0));

        Assert.Equal(700f, SettingsDrawer.FitWidth(700f, 1920f, 12f, 460f));
        Assert.Equal(616f, SettingsDrawer.FitWidth(700f, 640f, 12f, 460f));
        Assert.Equal(376f, SettingsDrawer.FitWidth(700f, 400f, 12f, 460f));
        Assert.Equal(460f, SettingsDrawer.FitWidth(300f, 1920f, 12f, 460f));
    }

    [Fact]
    public void TheSettingsPanelGrowsToFullHeightWithASmallOvershoot()
    {
        Assert.Equal(1f, SettingsDrawer.GrownHeight(600f, 0f));
        Assert.Equal(600f, SettingsDrawer.GrownHeight(600f, 1f));
        var peak = 0f;
        for (var step = 1; step < 20; step++)
            peak = MathF.Max(peak, SettingsDrawer.GrownHeight(600f, step / 20f));
        Assert.InRange(peak, 601f, 640f);
    }
    [Fact]
    public void TheSwitchKnobRestsAtTheDesignPositionsAndOvershootsSlightlyOnTheWay()
    {
        // 设计稿：34×20 的轨道，14 的滑块，关在左 3、开在左 17。
        Assert.Equal(3f, IslandSwitch.KnobLeft(isOn: false, float.MaxValue));
        Assert.Equal(17f, IslandSwitch.KnobLeft(isOn: true, float.MaxValue));
        Assert.Equal(17f, IslandSwitch.KnobLeft(isOn: true, IslandSwitch.SlideSeconds));

        // 刚翻转时还在出发的一侧。
        Assert.Equal(3f, IslandSwitch.KnobLeft(isOn: true, 0f), 3);
        Assert.Equal(17f, IslandSwitch.KnobLeft(isOn: false, 0f), 3);

        // 回弹：途中会略微冲过终点，但不会冲出轨道（滑块左边缘最多到 34 - 14 = 20）。
        var peak = 0f;
        for (var step = 0; step <= 100; step++)
            peak = MathF.Max(peak, IslandSwitch.KnobLeft(isOn: true, IslandSwitch.SlideSeconds * step / 100f));
        Assert.InRange(peak, 17.2f, 20f);

        Assert.Equal(0f, UiFx.EaseOutBack(0f), 4);
        Assert.Equal(1f, UiFx.EaseOutBack(1f), 4);
    }

    [Fact]
    public void TheQuickPanelStaysInsideTheViewportWhenTheCapsuleSitsNearTheRightEdge()
    {
        // 放得下：与胶囊左对齐。
        Assert.Equal(400f, StatusCapsule.QuickPanelX(400f, 560f, 0f, 1920f, 8f));
        // 胶囊靠右：面板往左挪到右边缘留 8。
        Assert.Equal(1352f, StatusCapsule.QuickPanelX(1700f, 560f, 0f, 1920f, 8f));
        // 视口比面板还窄：贴左边缘。
        Assert.Equal(8f, StatusCapsule.QuickPanelX(100f, 560f, 0f, 500f, 8f));
    }

    [Fact]
    public void CompactHidesOverlaysOnlySuppressesWhenCapsuleIsVisibleCompactAndLinked()
    {
        var baseLayout = CreateLayout();

        Assert.False(RotationOverlayRenderer.ShouldSuppressOverlays(baseLayout));
        Assert.False(RotationOverlayRenderer.ShouldSuppressOverlays(baseLayout with { CapsuleVisible = true, CapsuleCompact = true, CapsuleCompactHidesOverlays = false }));
        Assert.False(RotationOverlayRenderer.ShouldSuppressOverlays(baseLayout with { CapsuleVisible = true, CapsuleCompact = false, CapsuleCompactHidesOverlays = true }));
        Assert.False(RotationOverlayRenderer.ShouldSuppressOverlays(baseLayout with { CapsuleVisible = false, CapsuleCompact = true, CapsuleCompactHidesOverlays = true }));
        Assert.True(RotationOverlayRenderer.ShouldSuppressOverlays(baseLayout with { CapsuleVisible = true, CapsuleCompact = true, CapsuleCompactHidesOverlays = true }));
    }

    [Fact]
    public void VisibilityModesFilterEachOverlayIndependentlyAndLeaveStandalonePanelsAlone()
    {
        var layout = CreateLayout() with { CapsuleVisible = true };
        var modes = new OverlayVisibilitySettings
        {
            Controls = OverlayVisibilityMode.CombatOnly,
            Hotkeys = OverlayVisibilityMode.DutyOnly,
            Capsule = OverlayVisibilityMode.CombatOrDuty,
        };

        Assert.Equal((false, false, false, true), RotationOverlayRenderer.ResolveVisibility(layout, modes, false, false, false));
        Assert.Equal((true, false, true, true), RotationOverlayRenderer.ResolveVisibility(layout, modes, true, false, false));
        Assert.Equal((false, true, true, true), RotationOverlayRenderer.ResolveVisibility(layout, modes, false, true, false));
        Assert.Equal((true, true, true, true), RotationOverlayRenderer.ResolveVisibility(layout, modes, true, true, false));
        Assert.Equal((true, true, true, true), RotationOverlayRenderer.ResolveVisibility(layout, modes, false, false, true));
        Assert.True(layout.CapsuleVisible);
        // Quest dialogue/cutscene hides everything by default, even in combat/duty.
        Assert.Equal((false, false, false, false),
            RotationOverlayRenderer.ResolveVisibility(layout, modes, true, true, false, inQuestEvent: true));
        modes.HideDuringQuestEvent = false;
        Assert.Equal((true, true, true, true),
            RotationOverlayRenderer.ResolveVisibility(layout, modes, true, true, false, inQuestEvent: true));
    }

    [Fact]
    public void TemporaryVisibilityPreservesCompactModeAndManualCapsulePreference()
    {
        var layout = CreateLayout() with { CapsuleVisible = true, CapsuleCompact = true, CapsuleCompactHidesOverlays = true };
        var modes = new OverlayVisibilitySettings { Capsule = OverlayVisibilityMode.CombatOnly };

        Assert.Equal((false, false, false, false), RotationOverlayRenderer.ResolveVisibility(layout, modes, false, false, false));
        Assert.Equal((false, false, true, false), RotationOverlayRenderer.ResolveVisibility(layout, modes, false, false, true));
        Assert.Equal((true, true, false, true), RotationOverlayRenderer.ResolveVisibility(layout with { CapsuleVisible = false }, modes, true, true, true));
    }

    private static OverlayLayout CreateLayout() => new(
        OverlayLayoutLimits.SchemaVersion,
        new SettingsOwner(new RotationIdentity(new PackageId("pkg"), new RotationId("rot"))),
        1,
        [],
        OverlayLayoutLimits.DefaultAccentColor(),
        Clickthrough: false);
}
