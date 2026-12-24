using System.Numerics;
using AEAssist4.Config;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// ImGuiEx 里不碰 ImGui 状态的那一半：卡片标识、页签钳制、胶囊开关测量、状态栏映射、导航栏布局与指标格式化。
[Collection(RuntimePerfCollection.Name)]
public sealed class ImGuiExTests
{
    [Fact]
    public void ACardKeepsTheSameIdentityOnEveryFrame()
    {
        var first = Card.MakeId("rotation", "Rotation");
        var second = Card.MakeId("rotation", "Rotation");

        Assert.Equal(first, second);
        Assert.NotEqual(first, Card.MakeId("timeline", "Rotation"));
        Assert.NotEqual(Card.MakeId("a", "Shared"), Card.MakeId("b", "Shared"));

        const string prefixed = "###AECard/prefixed";
        Assert.Same(prefixed, Card.MakeId(prefixed, "Ignored"));
    }

    [Fact]
    public void ACardWithoutAnyIdentityIsRejectedInsteadOfDriftingAgain()
    {
        Assert.Equal(Card.MakeId(null, "Rotation"), Card.MakeId("", "Rotation"));

        var error = Assert.Throws<InvalidOperationException>(() => Card.MakeId(null, null));
        Assert.Contains("Card.Id", error.Message);
        Assert.Contains("Card.Label", error.Message);
    }

    [Fact]
    public void TheSegmentedTabSelectionIsAnIndexClampedToTheAvailableSegments()
    {
        Assert.Equal(0, SegmentedTabs.ActiveIndex("never-seen", 4));
        Assert.Equal(0, SegmentedTabs.ActiveIndex("never-seen", 0));
        Assert.Equal(0, SegmentedTabs.ActiveIndex("never-seen", -1));
    }

    [Fact]
    public void PillTogglePureMeasurementComputesCapsuleRoundingAndPadding()
    {
        Assert.Equal(14f, PillToggle.ComputeRounding(28f));
        Assert.Equal(0.5f, PillToggle.ComputeRounding(0f));

        // 宽度至少等于高度，且包含左右内边距。
        Assert.Equal(new Vector2(28f, 28f), PillToggle.ComputePillSize(0f, 28f, 10f));
        Assert.Equal(new Vector2(74f, 28f), PillToggle.ComputePillSize(new Vector2(50f, 14f), 28f, 12f));

        // 无 ImGui 上下文的纯逻辑 Measure 会剥离 ##id 后缀并估算宽高。
        var measured = PillToggle.Measure("Burst##pill-burst", 28f, 12f);
        var plain = PillToggle.Measure("Burst", 28f, 12f);
        Assert.Equal(plain, measured);
        Assert.Equal(28f, measured.Y);
        Assert.True(measured.X > 28f);
    }

    [Fact]
    public void SegmentedStateBarMapsFlagsAndWidthsDeterministically()
    {
        Assert.Equal(CombatControlState.Running, SegmentedStateBar.MapState(isEnabled: true, isPaused: false, isStopped: false));
        Assert.Equal(CombatControlState.Paused, SegmentedStateBar.MapState(isEnabled: true, isPaused: true, isStopped: false));
        Assert.Equal(CombatControlState.Stopped, SegmentedStateBar.MapState(isEnabled: false, isPaused: false, isStopped: false));
        Assert.Equal(CombatControlState.Stopped, SegmentedStateBar.MapState(isEnabled: true, isPaused: false, isStopped: true));

        Assert.Equal(UiColors.StateRunning, SegmentedStateBar.StateAccentColor(CombatControlState.Running));
        Assert.Equal(UiColors.StatePaused, SegmentedStateBar.StateAccentColor(CombatControlState.Paused));
        Assert.Equal(UiColors.StateStopped, SegmentedStateBar.StateAccentColor(CombatControlState.Stopped));

        Assert.Equal(60f, SegmentedStateBar.ComputeSegmentWidth(20f, 60f, 10f));
        Assert.Equal(84f, SegmentedStateBar.ComputeSegmentWidth(60f, 60f, 12f));
    }

    [Fact]
    public void NavRailLayoutClampsPaneWidthsAndSelectedIndex()
    {
        var (rail, content) = NavRailLayout.ComputePaneWidths(availableWidth: 680f, railWidth: 165f, minContentWidth: 220f, spacing: 8f);
        Assert.Equal(165f, rail);
        Assert.Equal(680f - 165f - 8f, content);

        // 窄窗口下压缩导航栏，确保内容区至少保留最小宽度。
        var (tightRail, tightContent) = NavRailLayout.ComputePaneWidths(availableWidth: 340f, railWidth: 200f, minContentWidth: 220f, spacing: 8f);
        Assert.Equal(112f, tightRail);
        Assert.Equal(220f, tightContent);

        Assert.Equal(0, NavRailLayout.ClampSelectedIndex(3, 0));
        Assert.Equal(0, NavRailLayout.ClampSelectedIndex(-2, 4));
        Assert.Equal(3, NavRailLayout.ClampSelectedIndex(10, 4));
    }

    [Fact]
    public void MetricGridClampsAndFormatsProgressFractions()
    {
        Assert.Equal(0f, MetricGrid.ClampFraction(-0.5f));
        Assert.Equal(0f, MetricGrid.ClampFraction(float.NaN));
        Assert.Equal(0f, MetricGrid.ClampFraction(float.PositiveInfinity));
        Assert.Equal(1f, MetricGrid.ClampFraction(1.4f));
        Assert.Equal(0.42f, MetricGrid.ClampFraction(0.42f));

        Assert.Equal("0%", MetricGrid.FormatPercent(-1f));
        Assert.Equal("75%", MetricGrid.FormatPercent(0.75f));
        Assert.Equal("100%", MetricGrid.FormatPercent(1.5f));
    }

    [Fact]
    public void CardHeightCacheTracksHeightsPromotesRecencyAndEvictsOldestAtCapacity()
    {
        CardHeightCache.Clear();
        try
        {
            Assert.False(CardHeightCache.TryGet("missing", out _));

            CardHeightCache.Remember("key-0", 100f);
            Assert.True(CardHeightCache.TryGet("key-0", out var firstHeight));
            Assert.Equal(100f, firstHeight);

            CardHeightCache.Remember("key-0", 142f);
            Assert.True(CardHeightCache.TryGet("key-0", out var updatedHeight));
            Assert.Equal(142f, updatedHeight);

            for (var i = 1; i < CardHeightCache.Capacity; i++)
                CardHeightCache.Remember($"key-{i}", 100f + i);

            Assert.Equal(CardHeightCache.Capacity, CardHeightCache.Count);

            // 重新访问最早插入的 key-0，使其晋升为最近使用，随后新增条目应先淘汰 key-1、key-2。
            CardHeightCache.Remember("key-0", 250f);
            CardHeightCache.Remember("overflow-a", 300f);
            CardHeightCache.Remember("overflow-b", 310f);

            Assert.Equal(CardHeightCache.Capacity, CardHeightCache.Count);
            Assert.False(CardHeightCache.TryGet("key-1", out _));
            Assert.False(CardHeightCache.TryGet("key-2", out _));
            Assert.True(CardHeightCache.TryGet("key-0", out var promotedHeight));
            Assert.Equal(250f, promotedHeight);
            Assert.True(CardHeightCache.TryGet("key-3", out var retainedHeight));
            Assert.Equal(103f, retainedHeight);
            Assert.True(CardHeightCache.TryGet("overflow-a", out var overflowA));
            Assert.Equal(300f, overflowA);
            Assert.True(CardHeightCache.TryGet("overflow-b", out var overflowB));
            Assert.Equal(310f, overflowB);
        }
        finally
        {
            CardHeightCache.Clear();
        }
    }

    [Fact]
    public void CardHeightCacheIsolatesEntriesByWindowId()
    {
        CardHeightCache.Clear();
        try
        {
            CardHeightCache.Remember(1u, "shared-card", 120f);
            CardHeightCache.Remember(2u, "shared-card", 240f);

            Assert.True(CardHeightCache.TryGet(1u, "shared-card", out var first));
            Assert.Equal(120f, first);
            Assert.True(CardHeightCache.TryGet(2u, "shared-card", out var second));
            Assert.Equal(240f, second);
            Assert.False(CardHeightCache.TryGet(3u, "shared-card", out _));
            Assert.False(CardHeightCache.TryGet("shared-card", out _));
            Assert.Equal(2, CardHeightCache.Count);
        }
        finally
        {
            CardHeightCache.Clear();
        }
    }

    [Fact]
    public void UiColorsExposesDarkThemePaletteAndDesignTokensWithoutImGuiContext()
    {
        Assert.False(UiColors.HasActiveContext());

        Assert.Equal(UiColors.TextPrimary, UiColors.TextDefault());
        Assert.Equal(UiColors.IslandGrip, UiColors.TextMuted());
        Assert.Equal(UiColors.TextPrimary, UiColors.KeyCapInk());
        Assert.Equal(UiColors.ProgressTrack, UiColors.SurfaceSubtle());
        Assert.Equal(UiColors.ProgressBorder, UiColors.BorderSubtle());
        Assert.Equal(UiColors.ProgressBorder, UiColors.KeyCapEdge());
        Assert.Equal(UiColors.MutedPillActive, UiColors.KeyCapFace());

        Assert.InRange(UiColors.RelativeLuminance(new Vector4(1f, 1f, 1f, 1f)), 0.99f, 1.01f);
        Assert.Equal(0f, UiColors.RelativeLuminance(new Vector4(0f, 0f, 0f, 1f)));
        Assert.Equal(UiColors.TextOnAccent, UiColors.ReadableTextOn(new Vector4(0.10f, 0.16f, 0.45f, 1f)));
        Assert.Equal(UiColors.TextDark, UiColors.ReadableTextOn(new Vector4(0.95f, 0.90f, 0.40f, 1f)));

        Assert.True(UiColors.SpaceXs < UiColors.SpaceSm);
        Assert.True(UiColors.SpaceSm < UiColors.SpaceMd);
        Assert.True(UiColors.SpaceMd < UiColors.SpaceLg);
        Assert.True(UiColors.RadiusSm < UiColors.RadiusMd);
        Assert.True(UiColors.RadiusMd < UiColors.RadiusPill);
    }

    [Fact]
    public void NewImGuiExPrimitivesPureHelpersComputeExpectedStateAndGeometry()
    {
        var chip = StatusBadge.ComputeChipSize(new Vector2(40f, 14f), 6f, 2f);
        Assert.Equal(new Vector2(52f, 18f), chip);

        Assert.Equal(UiColors.Info, UiBanner.AccentFor(UiBannerKind.Info));
        Assert.Equal(UiColors.Warning, UiBanner.AccentFor(UiBannerKind.Warning));
        Assert.Equal(UiColors.Error, UiBanner.AccentFor(UiBannerKind.Error));

        var (noClearInput, noClearBtn) = UiSearchInput.ComputeWidths(240f, hasQuery: false, frameHeight: 22f, spacing: 6f);
        Assert.Equal(240f, noClearInput);
        Assert.Equal(0f, noClearBtn);

        var (withClearInput, withClearBtn) = UiSearchInput.ComputeWidths(240f, hasQuery: true, frameHeight: 22f, spacing: 6f);
        Assert.Equal(22f, withClearBtn);
        Assert.Equal(240f - 22f - 6f, withClearInput);

        Assert.Equal(30f, UiEmptyState.ComputeCenterOffset(160f, 100f));
        Assert.Equal(0f, UiEmptyState.ComputeCenterOffset(80f, 120f));
    }

    [Fact]
    public void UiDangerButtonStateRequiresSecondClickWithinWindowAndExpiresOnTimeout()
    {
        var state = new UiDangerButtonState();
        Assert.False(state.IsArmed(1_000));

        // 首次点击进入待确认窗口，不触发危险动作
        Assert.False(state.OnClick(1_000, confirmWindowMs: 3_000));
        Assert.True(state.IsArmed(1_000));
        Assert.True(state.IsArmed(3_999));

        // 在确认窗口内二次点击 -> 确认成功并复位
        Assert.True(state.OnClick(2_500, confirmWindowMs: 3_000));
        Assert.False(state.IsArmed(2_500));

        // 超时后再次点击 -> 重新进入待确认窗口，不直接触发
        Assert.False(state.OnClick(5_000, confirmWindowMs: 1_000));
        Assert.False(state.IsArmed(6_000));
        Assert.False(state.OnClick(6_000, confirmWindowMs: 1_000));
        Assert.True(state.IsArmed(6_500));

        state.Reset();
        Assert.False(state.IsArmed(6_500));
    }

    [Fact]
    public void UiToastStateTracksExpirationByMonotonicTimestamp()
    {
        var toast = new UiToastState();
        Assert.False(toast.IsVisible(0));
        Assert.Equal(string.Empty, toast.Message);

        toast.Show("Copied!", nowMs: 1_000, durationMs: 2_000);
        Assert.Equal("Copied!", toast.Message);
        Assert.True(toast.IsVisible(1_000));
        Assert.True(toast.IsVisible(2_999));
        Assert.False(toast.IsVisible(3_000));

        toast.Clear();
        Assert.False(toast.IsVisible(1_500));

        Assert.True(UiToast.IsActive(expiresAtMs: 5_000, nowMs: 4_999));
        Assert.False(UiToast.IsActive(expiresAtMs: 5_000, nowMs: 5_000));

        // 隐藏态与过期态在无 ImGui 上下文时安全早退，不触发 ImGui.SameLine。
        var inactive = new UiToastState();
        Assert.False(UiToast.DrawSameLine(ref inactive, nowMs: 0));
        toast.Show("Copied!", nowMs: 1_000, durationMs: 500);
        Assert.False(UiToast.DrawSameLine(ref toast, nowMs: 1_500));
    }

    [Fact]
    public void CollapsibleCardPureHelpersValidateIdAndComputeHeaderGeometry()
    {
        Assert.Equal("##actions-cat-action", CollapsibleCard.ValidateId("##actions-cat-action"));
        Assert.Throws<InvalidOperationException>(() => CollapsibleCard.ValidateId(null));
        Assert.Throws<InvalidOperationException>(() => CollapsibleCard.ValidateId("   "));

        Assert.Equal(44f, CollapsibleCard.ComputeHeaderHeight(16f, 1f));
        Assert.Equal(48f, CollapsibleCard.ComputeHeaderHeight(28f, 1f));
        Assert.Equal(66f, CollapsibleCard.ComputeHeaderHeight(24f, 1.5f));

        Assert.Equal(0f, CollapsibleCard.ComputeChevronAngle(-0.5f));
        Assert.Equal(MathF.PI * 0.25f, CollapsibleCard.ComputeChevronAngle(0.5f), precision: 5);
        Assert.Equal(MathF.PI * 0.5f, CollapsibleCard.ComputeChevronAngle(1.5f), precision: 5);
    }

    [Fact]
    public void UiWindowClampToViewportKeepsWindowsInsideBoundsAndHandlesEdgeCases()
    {
        var viewportPos = new Vector2(0f, 0f);
        var viewportSize = new Vector2(1920f, 1080f);
        var windowSize = new Vector2(400f, 300f);

        // 视口内坐标保持不变。
        Assert.Equal(new Vector2(200f, 150f), UiWindow.ClampToViewport(new Vector2(200f, 150f), windowSize, viewportPos, viewportSize));

        // 越出四条边时贴边收回。
        Assert.Equal(new Vector2(0f, 0f), UiWindow.ClampToViewport(new Vector2(-50f, -20f), windowSize, viewportPos, viewportSize));
        Assert.Equal(new Vector2(1520f, 780f), UiWindow.ClampToViewport(new Vector2(2000f, 1200f), windowSize, viewportPos, viewportSize));

        // 非零视口原点（例如副屏坐标）。
        var secondOrigin = new Vector2(1920f, 0f);
        Assert.Equal(new Vector2(1920f, 0f), UiWindow.ClampToViewport(new Vector2(1500f, -10f), windowSize, secondOrigin, viewportSize));
        Assert.Equal(new Vector2(3440f, 780f), UiWindow.ClampToViewport(new Vector2(4000f, 1000f), windowSize, secondOrigin, viewportSize));

        // 窗口宽或高于视口时对齐视口左上角，确保标题栏仍可操作。
        Assert.Equal(new Vector2(1920f, 0f), UiWindow.ClampToViewport(new Vector2(2100f, -40f), new Vector2(2400f, 1400f), secondOrigin, viewportSize));

        // 无效视口尺寸或非有限坐标时原样返回。
        var raw = new Vector2(500f, 300f);
        Assert.Equal(raw, UiWindow.ClampToViewport(raw, windowSize, viewportPos, Vector2.Zero));
        Assert.Equal(raw, UiWindow.ClampToViewport(raw, windowSize, viewportPos, new Vector2(-100f, 1080f)));
        var nanPos = new Vector2(float.NaN, 10f);
        var clampedNan = UiWindow.ClampToViewport(nanPos, windowSize, viewportPos, viewportSize);
        Assert.True(float.IsNaN(clampedNan.X));
        Assert.Equal(10f, clampedNan.Y);
        var infPos = new Vector2(10f, float.PositiveInfinity);
        Assert.Equal(infPos, UiWindow.ClampToViewport(infPos, windowSize, viewportPos, viewportSize));
    }

    [Fact]
    public void UiInputDigitsHelpersValidateAsciiDigitsBoundsAndRunPlanNormalization()
    {
        Assert.Equal(1, UiInput.MaxDigits(0));
        Assert.Equal(1, UiInput.MaxDigits(9));
        Assert.Equal(2, UiInput.MaxDigits(10));
        Assert.Equal(2, UiInput.MaxDigits(99));
        Assert.Equal(3, UiInput.MaxDigits(100));
        Assert.Equal(4, UiInput.MaxDigits(1000));

        Assert.True(UiInput.IsAsciiDigit('0'));
        Assert.True(UiInput.IsAsciiDigit('9'));
        Assert.False(UiInput.IsAsciiDigit('-'));
        Assert.False(UiInput.IsAsciiDigit('+'));
        Assert.False(UiInput.IsAsciiDigit('.'));
        Assert.False(UiInput.IsAsciiDigit('a'));
        Assert.False(UiInput.IsAsciiDigit(' '));
        Assert.False(UiInput.IsAsciiDigit('\uFF10'));

        Assert.True(UiInput.TryParseBoundedDigits("0", 0, 99, out var v0));
        Assert.Equal(0, v0);
        Assert.True(UiInput.TryParseBoundedDigits("05", 0, 99, out var v5));
        Assert.Equal(5, v5);
        Assert.True(UiInput.TryParseBoundedDigits("99", 0, 99, out var v99));
        Assert.Equal(99, v99);
        Assert.True(UiInput.TryParseBoundedDigits("123", 0, 99, out var vClampHigh));
        Assert.Equal(99, vClampHigh);
        Assert.True(UiInput.TryParseBoundedDigits("999999999999", 0, 99, out var vOverflow));
        Assert.Equal(99, vOverflow);
        Assert.True(UiInput.TryParseBoundedDigits("3", 10, 99, out var vClampLow));
        Assert.Equal(10, vClampLow);

        Assert.False(UiInput.TryParseBoundedDigits("", 0, 99, out _));
        Assert.False(UiInput.TryParseBoundedDigits("-5", 0, 99, out _));
        Assert.False(UiInput.TryParseBoundedDigits("+5", 0, 99, out _));
        Assert.False(UiInput.TryParseBoundedDigits("1.5", 0, 99, out _));
        Assert.False(UiInput.TryParseBoundedDigits("12a", 0, 99, out _));
        Assert.False(UiInput.TryParseBoundedDigits(" 5", 0, 99, out _));

        Assert.Throws<ArgumentOutOfRangeException>(() => UiInput.TryParseBoundedDigits("1", -1, 99, out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => UiInput.TryParseBoundedDigits("1", 50, 10, out _));

        var plan = new DutyRunPlan { TargetRunCount = -5 };
        plan.Normalize();
        Assert.Equal(0, plan.TargetRunCount);

        plan.TargetRunCount = 150;
        plan.Normalize();
        Assert.Equal(DutyRunPlan.MaxTargetRunCount, plan.TargetRunCount);
    }

    [Fact]
    public void ToggleFxTrackerResetsOnFrameWrapAndRetainsOverSixtyFourToggles()
    {
        var tracker = new ToggleFxTracker();

        // 帧号回绕（如 ImGui 上下文重建导致 500 -> 0）不应视为连续帧翻转。
        Assert.Equal(ToggleFxTracker.NeverChanged, tracker.Observe(42u, isOn: false, nowSeconds: 5.0, frame: 500));
        Assert.Equal(ToggleFxTracker.NeverChanged, tracker.Observe(42u, isOn: true, nowSeconds: 0.0, frame: 0));
        Assert.Equal(0.5, tracker.Observe(42u, isOn: false, nowSeconds: 0.5, frame: 1));

        // 超过旧版 64 槽上限的同时可见开关（128 个）仍可稳定追踪翻转。
        const int count = 128;
        for (var i = 1; i <= count; i++)
            Assert.Equal(ToggleFxTracker.NeverChanged, tracker.Observe((uint)(1000 + i), isOn: false, nowSeconds: 1.0, frame: 10));

        for (var i = 1; i <= count; i++)
            Assert.Equal(2.0, tracker.Observe((uint)(1000 + i), isOn: true, nowSeconds: 2.0, frame: 11));
    }

    [Fact]
    public void UiAnimPureHelpersHandleNaNAndZeroElapsedWithoutPropagatingNaN()
    {
        Assert.Equal(1f, UiAnim.Step(0.2f, 1f, 0.016f, float.NaN));
        Assert.Equal(0.2f, UiAnim.Step(0.2f, float.NaN, 0.016f, 0.1f));
        Assert.Equal(1f, UiAnim.FollowStep(0.2f, 1f, 0.016f, float.NaN));
        Assert.Equal(0.2f, UiAnim.FollowStep(0.2f, float.NaN, 0.016f, 0.08f));
        Assert.Equal(1f, UiAnim.GlideStep(0.2f, 1f, 0.016f, float.NaN));
        Assert.Equal(0.2f, UiAnim.GlideStep(0.2f, float.NaN, 0.016f, 0.14f));

        Assert.Equal(0f, UiAnim.BounceAt(0f));
        Assert.Equal(0f, UiAnim.BounceAt(0.05f, float.NaN));
        Assert.Equal(0f, UiAnim.BounceAt(float.NaN, UiAnim.BounceSeconds));
        Assert.True(UiAnim.BounceAt(0.05f) < 0f);

        var value = 0.25f;
        var velocity = 0.5f;
        UiAnim.SpringStep(ref value, ref velocity, target: 1f, deltaSeconds: 0.016f, stiffness: float.NaN);
        Assert.True(float.IsFinite(value) && float.IsFinite(velocity));
        Assert.Equal(1f, value);
        Assert.Equal(0f, velocity);

        value = 0.25f;
        velocity = 0.5f;
        UiAnim.SpringStep(ref value, ref velocity, target: float.NaN, deltaSeconds: 0.016f);
        Assert.True(float.IsFinite(value) && float.IsFinite(velocity));
        Assert.Equal(0.25f, value);
        Assert.Equal(0f, velocity);
    }

    [Fact]
    public void UiColorsSetAccentClampsRgbAndReadableFillHandlesNaN()
    {
        var original = UiColors.Accent();
        try
        {
            UiColors.SetAccent(new Vector4(-1f, 3f, 0.5f, 0.2f));
            Assert.Equal(new Vector4(0f, 1f, 0.5f, 1f), UiColors.Accent());

            // 非有限分量会被忽略，保持上一个有效值。
            UiColors.SetAccent(new Vector4(float.NaN, 0.2f, 0.3f, 1f));
            Assert.Equal(new Vector4(0f, 1f, 0.5f, 1f), UiColors.Accent());

            var fill = UiColors.ReadableFill(new Vector4(float.NaN, 0.2f, 0.3f, 1f), out var text);
            Assert.True(float.IsFinite(fill.X) && float.IsFinite(fill.Y) && float.IsFinite(fill.Z) && float.IsFinite(fill.W));
            Assert.True(UiColors.ContrastRatio(text, fill) >= 4.5f);
        }
        finally
        {
            UiColors.SetAccent(original);
        }
    }

    [Fact]
    public void UiAutomationProbeDoubleEndFramePublishesEmptySnapshot()
    {
        UiAutomationProbe.Enabled = true;
        try
        {
            UiAutomationProbe.BeginFrame();
            UiAutomationProbe.RecordCustom(
                UiWidgetRole.Button,
                "Save##save-btn",
                new Vector2(10f, 10f),
                new Vector2(80f, 34f),
                imguiId: 123u);

            UiAutomationProbe.EndFrame();
            var first = Assert.Single(UiAutomationProbe.Nodes);
            Assert.Equal("Save", first.Label);

            // 第二次调用 EndFrame 时缓冲已清空，应幂等发布空快照而不重复保留旧节点。
            UiAutomationProbe.EndFrame();
            Assert.Empty(UiAutomationProbe.Nodes);
        }
        finally
        {
            UiAutomationProbe.Enabled = false;
            UiAutomationProbe.BeginFrame();
        }
    }
}
