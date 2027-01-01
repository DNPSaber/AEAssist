using System.Numerics;
using AEAssist4.Config;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 浮岛风格开关的纯逻辑：文字对比度、翻转追踪、粒子落点与胶囊尺寸（都不碰 ImGui 状态）。
public sealed class IslandFxTests
{
    private static readonly Vector4 Periwinkle = new(0.545f, 0.608f, 1f, 1f);

    [Fact]
    public void TextOnASolidToggleAlwaysMeetsTheReadableContrastThreshold()
    {
        Assert.InRange(UiColors.ContrastRatio(new Vector4(1f, 1f, 1f, 1f), new Vector4(0f, 0f, 0f, 1f)), 20.9f, 21.1f);
        Assert.Equal(
            UiColors.ContrastRatio(Periwinkle, UiColors.TextDark),
            UiColors.ContrastRatio(UiColors.TextDark, Periwinkle),
            3);

        // 浅色强调色上用深色字，深色强调色上用白字。
        Assert.Equal(UiColors.TextDark, UiColors.ReadableTextOn(Periwinkle));
        Assert.Equal(UiColors.TextOnAccent, UiColors.ReadableTextOn(new Vector4(0.10f, 0.16f, 0.45f, 1f)));

        Vector4[] accents =
        [
            Periwinkle,
            new(0.35f, 0.65f, 0.95f, 1f),
            new(0.18f, 0.72f, 0.45f, 1f),
            new(0.90f, 0.62f, 0.16f, 1f),
            new(0.85f, 0.28f, 0.30f, 1f),
        ];
        // 五个预设色作开关底色时文字都达到 4.5:1；两头都不够的中间色（绯红）只把底色微调一点，不改色相。
        foreach (var accent in accents)
        {
            var fill = UiColors.ReadableFill(accent, out var text);
            Assert.True(UiColors.ContrastRatio(text, fill) >= 4.5f, accent.ToString());
            Assert.True(Vector4.Distance(fill, accent) < 0.12f, accent.ToString());
        }

        Assert.Equal(Periwinkle, UiColors.ReadableFill(Periwinkle, out _));

        // 关闭态的弱化字在暗底上同样读得清。
        Assert.True(UiColors.ContrastRatio(UiColors.IslandChipOffText, UiColors.IslandChipOff) >= 4.5f);
    }

    [Fact]
    public void AToggleOnlyCountsAsFlippedWhenItWasVisibleOnThePreviousFrame()
    {
        var tracker = new ToggleFxTracker(capacity: 4);

        // 第一次看到不算翻转；值不变也不算。
        Assert.Equal(ToggleFxTracker.NeverChanged, tracker.Observe(7, isOn: false, nowSeconds: 1.0, frame: 10));
        Assert.Equal(ToggleFxTracker.NeverChanged, tracker.Observe(7, isOn: false, nowSeconds: 1.1, frame: 11));

        // 连续两帧之间变了值：记下翻转时刻，之后一直返回这个时刻。
        Assert.Equal(1.2, tracker.Observe(7, isOn: true, nowSeconds: 1.2, frame: 12));
        Assert.Equal(1.2, tracker.Observe(7, isOn: true, nowSeconds: 1.3, frame: 13));

        // 藏起来一段时间后再露面，值变了也不补放动效。
        Assert.Equal(ToggleFxTracker.NeverChanged, tracker.Observe(7, isOn: false, nowSeconds: 9.0, frame: 400));

        // 不同控件互不影响。
        Assert.Equal(ToggleFxTracker.NeverChanged, tracker.Observe(8, isOn: true, nowSeconds: 9.0, frame: 400));
        Assert.Equal(9.1, tracker.Observe(8, isOn: false, nowSeconds: 9.1, frame: 401));
        Assert.Equal(ToggleFxTracker.NeverChanged, tracker.Observe(7, isOn: false, nowSeconds: 9.1, frame: 401));
    }

    [Fact]
    public void AFullTrackerForgetsTheToggleThatHasNotBeenDrawnForTheLongest()
    {
        var tracker = new ToggleFxTracker(capacity: 2);
        tracker.Observe(1, isOn: false, nowSeconds: 0.0, frame: 1);
        tracker.Observe(2, isOn: false, nowSeconds: 0.0, frame: 1);
        tracker.Observe(2, isOn: false, nowSeconds: 0.1, frame: 2);

        // 3 号挤掉最久没画的 1 号；2 号的状态还在，下一帧翻转照常认定。
        tracker.Observe(3, isOn: false, nowSeconds: 0.1, frame: 2);
        Assert.Equal(0.2, tracker.Observe(2, isOn: true, nowSeconds: 0.2, frame: 3));
        Assert.Equal(0.2, tracker.Observe(3, isOn: true, nowSeconds: 0.2, frame: 3));
    }

    [Theory]
    [InlineData(40f, 13f)]
    [InlineData(13f, 13f)]
    [InlineData(22f, 11f)]
    public void EveryPointOnTheCapsuleOutlineLiesExactlyOnTheCapsuleEdge(float halfWidth, float halfHeight)
    {
        var straight = halfWidth - halfHeight;
        for (var step = 0; step < 64; step++)
        {
            StadiumShape.PointAt(step / 64f, halfWidth, halfHeight, out var offset, out var normal);

            // 到胶囊中轴线段的距离恒等于半高，说明点落在轮廓上而不是里面或外面。
            var nearest = new Vector2(Math.Clamp(offset.X, -straight, straight), 0f);
            Assert.InRange(Vector2.Distance(offset, nearest), halfHeight - 0.01f, halfHeight + 0.01f);
            Assert.InRange(normal.Length(), 0.999f, 1.001f);

            // 法线朝外：沿法线走一步离中轴更远。
            var outside = offset + normal;
            var nearestOutside = new Vector2(Math.Clamp(outside.X, -straight, straight), 0f);
            Assert.True(Vector2.Distance(outside, nearestOutside) > halfHeight + 0.9f);
        }
    }

    [Fact]
    public void ParticlesLeaveFromTheToggleEdgeAndFadeOutWithinTheirTravelDistance()
    {
        const float halfWidth = 36f;
        const float halfHeight = 13f;
        const float travel = 13f;
        var straight = halfWidth - halfHeight;

        for (var index = 0; index < UiFx.ParticleCount; index++)
        {
            UiFx.ParticleAt(seed: 0xC0FFEEu, index, t: 0f, halfWidth, halfHeight, travel, out var start, out var startAlpha, out var startRadius);
            UiFx.ParticleAt(seed: 0xC0FFEEu, index, t: 1f, halfWidth, halfHeight, travel, out var end, out var endAlpha, out var endRadius);

            // 出发点在胶囊轮廓上、完全不透明；结束时已经透明，且飞出的距离不超过上限。
            var nearestStart = new Vector2(Math.Clamp(start.X, -straight, straight), 0f);
            Assert.InRange(Vector2.Distance(start, nearestStart), halfHeight - 0.01f, halfHeight + 0.01f);
            Assert.Equal(1f, startAlpha);
            Assert.Equal(1f, startRadius);
            Assert.Equal(0f, endAlpha);
            Assert.True(endRadius < startRadius);
            Assert.InRange(Vector2.Distance(start, end), travel * 0.5f, travel + 0.01f);

            // 同一个种子每次算出来都一样：粒子不存状态，窗口挪到哪都落在同一个相对位置。
            UiFx.ParticleAt(seed: 0xC0FFEEu, index, t: 1f, halfWidth, halfHeight, travel, out var again, out _, out _);
            Assert.Equal(end, again);
        }

        Assert.Equal(0f, UiFx.EaseOut(0f));
        Assert.Equal(1f, UiFx.EaseOut(1f));
        Assert.True(UiFx.EaseOut(0.5f) > 0.5f);
    }

    [Fact]
    public void AChipIsWideEnoughForItsMarkLabelAndPaddingAndNeverNarrowerThanItsHeight()
    {
        Assert.Equal(new Vector2(9f + 6f + 5f + 30f + 9f, 26f), ChipToggle.ComputeSize(30f, 26f, 9f, 6f, 5f));
        Assert.Equal(new Vector2(26f, 26f), ChipToggle.ComputeSize(0f, 26f, 2f, 6f, 5f));
        Assert.Equal(new Vector2(11f, 1f), ChipToggle.ComputeSize(-5f, 0f, -1f, 6f, 5f));
    }

    [Theory]
    [InlineData(165f, 37f, 19f)]
    [InlineData(40f, 13f, 13f)]
    [InlineData(30f, 20f, 0f)]
    public void TheDashedOutlineWalksTheWholeRoundedRectangleAtAnEvenPace(float halfWidth, float halfHeight, float radius)
    {
        var perimeter = RoundedRectShape.Perimeter(halfWidth, halfHeight, radius);
        Assert.Equal(4f * (halfWidth - radius) + 4f * (halfHeight - radius) + 2f * MathF.PI * radius, perimeter, 3);

        const int steps = 400;
        var stride = perimeter / steps;
        var previous = RoundedRectShape.PointAt(0f, halfWidth, halfHeight, radius);
        Assert.Equal(new Vector2(-(halfWidth - radius), -halfHeight), previous);

        for (var step = 1; step <= steps; step++)
        {
            var point = RoundedRectShape.PointAt(step * stride, halfWidth, halfHeight, radius);

            // 每个点都在矩形范围内，且相邻两点的间距不超过走过的弧长：虚线沿轮廓匀速前进，不跳、不出界。
            Assert.InRange(point.X, -halfWidth - 0.01f, halfWidth + 0.01f);
            Assert.InRange(point.Y, -halfHeight - 0.01f, halfHeight + 0.01f);
            Assert.InRange(Vector2.Distance(previous, point), stride * 0.6f, stride + 0.01f);
            previous = point;
        }

        // 走完一整圈回到起点；超出周长与负距离都回绕。
        Assert.InRange(Vector2.Distance(previous, RoundedRectShape.PointAt(0f, halfWidth, halfHeight, radius)), 0f, 0.05f);
        Assert.InRange(
            Vector2.Distance(
                RoundedRectShape.PointAt(perimeter * 2.25f, halfWidth, halfHeight, radius),
                RoundedRectShape.PointAt(perimeter * 0.25f, halfWidth, halfHeight, radius)),
            0f,
            0.05f);
        Assert.InRange(
            Vector2.Distance(
                RoundedRectShape.PointAt(-perimeter * 0.25f, halfWidth, halfHeight, radius),
                RoundedRectShape.PointAt(perimeter * 0.75f, halfWidth, halfHeight, radius)),
            0f,
            0.05f);
    }

    [Fact]
    public void ThePanelBackingHugsItsContent()
    {
        IslandPanel.ComputeBacking(new Vector2(106f, 206f), new Vector2(406f, 262f), 6f, 6f, 0f, out var min, out var max);
        Assert.Equal(new Vector2(100f, 200f), min);
        Assert.Equal(new Vector2(412f, 268f), max);
    }

    [Fact]
    public void TheHotkeyDockBackingLeavesRoomBelowForTheKeyBadges()
    {
        // 热键面板：左右 10、上下 8，下边再多留 4 给伸出格子的键位角标。
        IslandPanel.ComputeBacking(new Vector2(110f, 208f), new Vector2(510f, 252f), 10f, 8f, 4f, out var min, out var max);
        Assert.Equal(new Vector2(100f, 200f), min);
        Assert.Equal(new Vector2(520f, 264f), max);
    }

    [Theory]
    [InlineData("紧急停火", "紧急", "停火")]
    [InlineData("强切下首歌", "强切下", "首歌")]
    [InlineData("Burst Mode", "Burst", "Mode")]
    [InlineData("爆发", "爆发", "")]
    [InlineData("", "", "")]
    public void ShortLabelsSplitIntoTwoBalancedLines(string label, string first, string second)
    {
        UiFont.SplitTwoLines(label, out var actualFirst, out var actualSecond);
        Assert.Equal(first, actualFirst);
        Assert.Equal(second, actualSecond);
    }

    [Fact]
    public void TextShrinksToFitButNeverBelowTheFloor()
    {
        Assert.Equal(13f, UiFont.FitSize(13f, 30f, 38f, 10f));
        Assert.Equal(13f * 38f / 52f, UiFont.FitSize(13f, 52f, 38f, 9f), 3);
        Assert.Equal(10.4f, UiFont.FitSize(13f, 80f, 38f, 10.4f));
    }

    [Fact]
    public void TheStatusRingGrowsWhileFadingAndRestartsEachPeriod()
    {
        UiFx.RingAt(0d, out var startProgress, out var startAlpha);
        UiFx.RingAt(UiFx.RingPeriodSeconds * 0.5d, out var midProgress, out var midAlpha);
        UiFx.RingAt(UiFx.RingPeriodSeconds * 0.999d, out var endProgress, out var endAlpha);
        UiFx.RingAt(UiFx.RingPeriodSeconds * 3.5d, out var laterProgress, out _);

        Assert.Equal(0f, startProgress);
        Assert.Equal(0.6f, startAlpha, 3);
        Assert.InRange(midProgress, 0.5f, 1f);
        Assert.True(midAlpha < startAlpha);
        Assert.InRange(endProgress, 0.99f, 1f);
        Assert.InRange(endAlpha, 0f, 0.01f);
        Assert.Equal(midProgress, laterProgress, 3);
    }

    // 环绕光匀速绕胶囊一整圈：相同的时间走相同的距离，一个周期后回到起点。
    [Fact]
    public void TheOrbitLightTravelsTheWholeOutlineAtAConstantSpeed()
    {
        const float perimeter = 1000f;
        const float period = 2.6f;

        Assert.Equal(0f, UiFx.OrbitHead(0d, period, perimeter), 2);
        Assert.Equal(250f, UiFx.OrbitHead(period * 0.25d, period, perimeter), 1);
        Assert.Equal(500f, UiFx.OrbitHead(period * 0.5d, period, perimeter), 1);
        Assert.Equal(750f, UiFx.OrbitHead(period * 0.75d, period, perimeter), 1);
        Assert.Equal(500f, UiFx.OrbitHead(period * 1.5d, period, perimeter), 1);
        Assert.Equal(0f, UiFx.OrbitHead(1d, 0f, perimeter));
    }

    // 拖尾从头到尾越来越淡，最后一段完全透明：光看起来有方向，不是一条等亮的线。
    [Fact]
    public void TheOrbitTailFadesFromTheHeadToNothing()
    {
        Assert.Equal(1f, UiFx.OrbitAlpha(0, UiFx.OrbitSegments));
        Assert.Equal(0f, UiFx.OrbitAlpha(UiFx.OrbitSegments, UiFx.OrbitSegments));
        for (var i = 1; i <= UiFx.OrbitSegments; i++)
            Assert.True(UiFx.OrbitAlpha(i, UiFx.OrbitSegments) < UiFx.OrbitAlpha(i - 1, UiFx.OrbitSegments));
    }

    // 运行、暂停、停止各有一种环绕光，而且不只靠颜色区分：越不活跃越慢、越暗；暂停是两段对称的光。
    [Fact]
    public void EveryCombatStateHasItsOwnOrbitLight()
    {
        var running = StatusCapsule.OrbitFor(CombatControlState.Running);
        var paused = StatusCapsule.OrbitFor(CombatControlState.Paused);
        var stopped = StatusCapsule.OrbitFor(CombatControlState.Stopped);

        Assert.True(running.PeriodSeconds < paused.PeriodSeconds);
        Assert.True(paused.PeriodSeconds < stopped.PeriodSeconds);
        Assert.True(running.Intensity > paused.Intensity);
        Assert.True(paused.Intensity > stopped.Intensity);
        Assert.Equal(1, running.Comets);
        Assert.Equal(2, paused.Comets);
        Assert.Equal(1, stopped.Comets);
        Assert.True(running.TailFraction > stopped.TailFraction);
    }

    // 运行与暂停的外圈跑马灯同步当前 ACR 主题色（切换主题色即刻更新），停止状态保持中性灰不变。
    [Fact]
    public void CapsuleOrbitColorFollowsAcrAccentExceptWhenStopped()
    {
        var accentA = new Vector4(0.25f, 0.72f, 0.58f, 1f);
        var accentB = new Vector4(0.95f, 0.45f, 0.30f, 1f);

        Assert.Equal(accentA, StatusCapsule.OrbitColorFor(CombatControlState.Running, accentA));
        Assert.Equal(accentA, StatusCapsule.OrbitColorFor(CombatControlState.Paused, accentA));
        Assert.Equal(accentB, StatusCapsule.OrbitColorFor(CombatControlState.Running, accentB));
        Assert.Equal(accentB, StatusCapsule.OrbitColorFor(CombatControlState.Paused, accentB));

        Assert.Equal(UiColors.IslandStopped, StatusCapsule.OrbitColorFor(CombatControlState.Stopped, accentA));
        Assert.Equal(UiColors.IslandStopped, StatusCapsule.OrbitColorFor(CombatControlState.Stopped, accentB));
    }

    // 线性过渡：每帧走固定的一步，不越过目标；时长为 0 时直接到位。
    [Fact]
    public void ATransitionMovesAtAConstantPaceAndNeverOvershoots()
    {
        Assert.Equal(0.5f, UiAnim.Step(0f, 1f, 0.07f, 0.14f), 3);
        Assert.Equal(1f, UiAnim.Step(0.9f, 1f, 0.07f, 0.14f));
        Assert.Equal(0.5f, UiAnim.Step(1f, 0f, 0.07f, 0.14f), 3);
        Assert.Equal(0f, UiAnim.Step(0.1f, 0f, 0.07f, 0.14f));
        Assert.Equal(1f, UiAnim.Step(0f, 1f, 0.016f, 0f));
        Assert.Equal(0.25f, UiAnim.Step(0.25f, 1f, -1f, 0.14f));
    }

    // 浮出面板展开时从上方滑到位：刚开始偏上整段位移，完全展开后正好落在目标位置，中途会略微冲过头再弹回来。
    [Fact]
    public void AFlyoutSlidesIntoPlaceWithASmallOvershootAsItOpens()
    {
        Assert.Equal(-10f, IslandFlyout.SlideOffset(0f, 10f), 3);
        Assert.Equal(0f, IslandFlyout.SlideOffset(1f, 10f), 3);
        var furthest = float.MinValue;
        for (var step = 1; step < 20; step++)
            furthest = MathF.Max(furthest, IslandFlyout.SlideOffset(step / 20f, 10f));
        Assert.InRange(furthest, 0.2f, 2.5f);
    }

    // 浮出面板贴着锚点展开：下方放得下就往下；放不下而上方更宽敞才往上；无论如何留在视口里。
    [Fact]
    public void AFlyoutOpensBelowItsAnchorUnlessOnlyTheSpaceAboveFits()
    {
        Assert.Equal(76f, IslandFlyout.PlaceY(20f, 68f, 300f, 0f, 1080f, 8f, 8f, out var upward));
        Assert.False(upward);

        Assert.Equal(1000f - 8f - 300f, IslandFlyout.PlaceY(1000f, 1048f, 300f, 0f, 1080f, 8f, 8f, out upward));
        Assert.True(upward);

        // 上下都放不下（视口比面板还矮）：留在视口顶部，不会跑到屏幕外。
        var y = IslandFlyout.PlaceY(100f, 148f, 500f, 0f, 400f, 8f, 8f, out _);
        Assert.True(y >= 8f);
    }

    // 浮出面板点到别处就收起：点面板里、点打开它的那个按钮不收；面板里的下拉展开着时点下拉也不收。
    [Fact]
    public void AFlyoutClosesWhenTheClickLandsAnywhereElse()
    {
        Assert.False(IslandFlyout.ShouldDismiss(insidePanel: true, insideAnchor: false, popupOpen: false, overAnyWindow: true));
        Assert.False(IslandFlyout.ShouldDismiss(insidePanel: false, insideAnchor: true, popupOpen: false, overAnyWindow: true));
        Assert.False(IslandFlyout.ShouldDismiss(insidePanel: false, insideAnchor: false, popupOpen: true, overAnyWindow: true));
        // 点别的窗口、点游戏画面空白处都收起。
        Assert.True(IslandFlyout.ShouldDismiss(insidePanel: false, insideAnchor: false, popupOpen: false, overAnyWindow: true));
        Assert.True(IslandFlyout.ShouldDismiss(insidePanel: false, insideAnchor: false, popupOpen: false, overAnyWindow: false));
        Assert.True(IslandFlyout.ShouldDismiss(insidePanel: false, insideAnchor: false, popupOpen: true, overAnyWindow: false));
    }

    // 弹性曲线：回弹缓动从 0 到 1、中途冲过 1；点击回弹只在点击后的一小段时间里有值，先缩后胀，最后回到 0。
    [Fact]
    public void ElasticCurvesStartAndEndAtRestAndOvershootInBetween()
    {
        Assert.Equal(0f, UiAnim.EaseOutBack(0f), 3);
        Assert.Equal(1f, UiAnim.EaseOutBack(1f), 3);
        var peak = 0f;
        for (var step = 1; step < 20; step++)
            peak = MathF.Max(peak, UiAnim.EaseOutBack(step / 20f));
        Assert.InRange(peak, 1.02f, 1.2f);

        Assert.Equal(0f, UiAnim.BounceAt(-0.1f, UiAnim.BounceSeconds));
        Assert.Equal(0f, UiAnim.BounceAt(UiAnim.BounceSeconds, UiAnim.BounceSeconds), 3);
        Assert.Equal(0f, UiAnim.BounceAt(1f, UiAnim.BounceSeconds));
        Assert.True(UiAnim.BounceAt(UiAnim.BounceSeconds * 0.12f, UiAnim.BounceSeconds) < -0.2f);
        Assert.True(UiAnim.BounceAt(UiAnim.BounceSeconds * 0.5f, UiAnim.BounceSeconds) > 0.02f);
    }

    // 平滑跟随：每过一个半衰期，离目标的距离减半；时间不走就不动。
    [Fact]
    public void FollowHalvesTheRemainingDistanceEveryHalfLife()
    {
        Assert.Equal(0.5f, UiAnim.FollowStep(0f, 1f, 0.08f, 0.08f), 3);
        Assert.Equal(0.75f, UiAnim.FollowStep(0f, 1f, 0.16f, 0.08f), 3);
        Assert.Equal(0.3f, UiAnim.FollowStep(0.3f, 1f, 0f, 0.08f), 3);
        Assert.Equal(1f, UiAnim.FollowStep(0.3f, 1f, 0.016f, 0f), 3);
    }

    [Fact]
    public void SmallTextKeepsRequestedSizeBetweenBakedFonts()
    {
        Assert.Equal(0, UiFont.PickFont(17f, 17f, 13f, 11f, out var size));
        Assert.Equal(17f, size);
        Assert.Equal(0, UiFont.PickFont(14.4f, 17f, 13f, 11f, out size));
        Assert.Equal(14.4f, size);
        Assert.Equal(0, UiFont.PickFont(27f, 32f, 19.5f, 16.5f, out size));
        Assert.Equal(27f, size);
        Assert.Equal(1, UiFont.PickFont(18f, 32f, 19.5f, 16.5f, out size));
        Assert.Equal(18f, size);
        Assert.Equal(1, UiFont.PickFont(13f, 17f, 13f, 11f, out size));
        Assert.Equal(13f, size);
        Assert.Equal(2, UiFont.PickFont(11f, 17f, 13f, 11f, out size));
        Assert.Equal(11f, size);
        // 没有烘焙小字号字体（模拟器）时退回缩小正文字体。
        Assert.Equal(0, UiFont.PickFont(13f, 17f, 0f, 0f, out size));
        Assert.Equal(13f, size);
    }

    // 缩放选字：放大优先用标题字，介于小字与正文之间降采样正文，命中烘焙字号用原尺寸。
    [Fact]
    public void ScaledTextPicksTheSharpestBakedFontAcrossZoomRanges()
    {
        Assert.Equal(3, UiFont.PickScaledFont(22f, 17f, 13f, 11f, 22f, out var size));
        Assert.Equal(22f, size);
        Assert.Equal(3, UiFont.PickScaledFont(25.5f, 17f, 13f, 11f, 22f, out size));
        Assert.Equal(25.5f, size);
        Assert.Equal(0, UiFont.PickScaledFont(22f, 17f, 13f, 11f, 0f, out size));
        Assert.Equal(22f, size);

        Assert.Equal(0, UiFont.PickScaledFont(17f, 17f, 13f, 11f, 22f, out size));
        Assert.Equal(17f, size);
        Assert.Equal(0, UiFont.PickScaledFont(15f, 17f, 13f, 11f, 22f, out size));
        Assert.Equal(15f, size);
        Assert.Equal(1, UiFont.PickScaledFont(13f, 17f, 13f, 11f, 22f, out size));
        Assert.Equal(13f, size);
        Assert.Equal(2, UiFont.PickScaledFont(11f, 17f, 13f, 11f, 22f, out size));
        Assert.Equal(11f, size);
    }

    [Fact]
    public void StatusCapsuleSettingsNormalizeScaleAndBackgroundAlpha()
    {
        var defaults = new StatusCapsuleSettings();
        Assert.Same(defaults, defaults.Normalize());
        Assert.Equal(StatusCapsuleSettings.DefaultScale, defaults.Scale);
        Assert.Equal(StatusCapsuleSettings.DefaultBackgroundAlpha, defaults.BackgroundAlpha);

        var transparent = new StatusCapsuleSettings { Scale = 0f, BackgroundAlpha = 0f }.Normalize();
        Assert.Equal(StatusCapsuleSettings.DefaultScale, transparent.Scale);
        Assert.Equal(0f, transparent.BackgroundAlpha);

        var outOfRange = new StatusCapsuleSettings { Scale = 3f, BackgroundAlpha = -0.2f }.Normalize();
        Assert.Equal(StatusCapsuleSettings.MaxScale, outOfRange.Scale);
        Assert.Equal(StatusCapsuleSettings.MinBackgroundAlpha, outOfRange.BackgroundAlpha);

        var nonFinite = new StatusCapsuleSettings { Scale = float.NaN, BackgroundAlpha = float.NegativeInfinity }.Normalize();
        Assert.Equal(StatusCapsuleSettings.DefaultScale, nonFinite.Scale);
        Assert.Equal(StatusCapsuleSettings.DefaultBackgroundAlpha, nonFinite.BackgroundAlpha);
    }

    // 对勾一笔画出：先画短的那一笔，画完再画长的那一笔。
    [Fact]
    public void TheCheckMarkIsDrawnInOneStrokeShortLegFirst()
    {
        ConfigCheckbox.CheckStrokes(0f, out var first, out var second);
        Assert.Equal(0f, first);
        Assert.Equal(0f, second);
        ConfigCheckbox.CheckStrokes(0.2f, out first, out second);
        Assert.Equal(0.5f, first, 3);
        Assert.Equal(0f, second);
        ConfigCheckbox.CheckStrokes(0.7f, out first, out second);
        Assert.Equal(1f, first);
        Assert.Equal(0.5f, second, 3);
        ConfigCheckbox.CheckStrokes(1f, out first, out second);
        Assert.Equal(1f, first);
        Assert.Equal(1f, second);
    }

    // 滑杆：填充长度按数值在区间里的位置算；没指定格式时范围大的显示整数、范围小的显示两位小数（不再一律三位小数）。
    [Fact]
    public void SlidersFillToTheValueAndShowOnlyAsManyDecimalsAsTheRangeNeeds()
    {
        Assert.Equal(0f, UiInput.Fraction(28f, 28f, 72f));
        Assert.Equal(1f, UiInput.Fraction(72f, 28f, 72f));
        Assert.Equal(0.5f, UiInput.Fraction(50f, 28f, 72f), 3);
        Assert.Equal(1f, UiInput.Fraction(900f, 28f, 72f));
        Assert.Equal(0f, UiInput.Fraction(float.NaN, 0f, 1f));
        Assert.Equal(0f, UiInput.Fraction(5f, 3f, 3f));

        Assert.Equal("%.0f", UiInput.DefaultFloatFormat(0f, 500f));
        Assert.Equal("%.2f", UiInput.DefaultFloatFormat(0f, 1f));
    }

    // 说明文字折行：一行放得下算 1 行，放不下最多算到上限（设置面板里是 2 行），再长也不撑高这一行。
    [Fact]
    public void WrappedDescriptionsTakeAtMostTheAllowedNumberOfLines()
    {
        Assert.Equal(1, UiFont.LineCount(13f, 13f, 2));
        Assert.Equal(2, UiFont.LineCount(26f, 13f, 2));
        Assert.Equal(2, UiFont.LineCount(65f, 13f, 2));
        Assert.Equal(1, UiFont.LineCount(0f, 13f, 2));
    }

    // 提示快消失时淡出：还剩 250 毫秒以上完全不透明，之后匀速变淡。
    [Fact]
    public void AToastFadesOutOverItsLastQuarterSecond()
    {
        Assert.Equal(1f, UiToast.FadeOut(2000));
        Assert.Equal(1f, UiToast.FadeOut(250));
        Assert.Equal(0.5f, UiToast.FadeOut(125), 3);
        Assert.InRange(UiToast.FadeOut(0), 0f, 0.05f);
    }
    [Fact]
    public void IslandButtonsFollowTheDesignPaddingAndCheckButtonsKeepTheirWidth()
    {
        var text = new Vector2(40f, 16f);
        Assert.Equal(new Vector2(40f + 24f, 16f + 10f), IslandButton.ComputeSize(text, IslandButtonKind.Chip, chevron: false, 1f));
        Assert.Equal(new Vector2(40f + 24f + 13f, 16f + 10f), IslandButton.ComputeSize(text, IslandButtonKind.Chip, chevron: true, 1f));
        Assert.Equal(new Vector2(40f + 28f, 16f + 14f), IslandButton.ComputeSize(text, IslandButtonKind.Primary, chevron: false, 1f));
        // 对勾按钮开和关是同一个尺寸：对勾的位置一直留着。
        Assert.Equal(new Vector2(40f + 20f + 15f, 16f + 10f), IslandButton.ComputeSize(text, IslandButtonKind.Check, chevron: false, 1f));
        Assert.Equal(new Vector2(40f + 2f * (20f + 15f), 16f + 20f), IslandButton.ComputeSize(text, IslandButtonKind.Check, chevron: false, 2f));
    }

    [Fact]
    public void ASavedCapsulePositionIsPulledBackOntoTheScreen()
    {
        var viewportPos = new Vector2(0f, 0f);
        var viewportSize = new Vector2(1920f, 1080f);
        Assert.Equal(new Vector2(700f, 30f), StatusCapsule.ClampToViewport(new Vector2(700f, 30f), viewportPos, viewportSize, 48f));
        // 换成更小的分辨率后，存档位置在屏幕外：拉回到还能看见、能抓住的位置。
        Assert.Equal(new Vector2(1872f, 1032f), StatusCapsule.ClampToViewport(new Vector2(3000f, 2000f), viewportPos, viewportSize, 48f));
        Assert.Equal(new Vector2(0f, 0f), StatusCapsule.ClampToViewport(new Vector2(-500f, -20f), viewportPos, viewportSize, 48f));
    }

    [Fact]
    public void CapsuleEditsOnlyChangeTheLayoutWhenSomethingActuallyChanges()
    {
        var layout = new OverlayLayout(OverlayLayoutLimits.SchemaVersion, default, 0, [], OverlayLayoutLimits.DefaultAccentColor(), false);
        Assert.True(layout.CapsuleVisible);
        Assert.Null(layout.CapsuleX);

        var moved = OverlayLayoutEdit.SetCapsulePosition(layout, 320f, 48f);
        Assert.Equal(320f, moved.CapsuleX);
        Assert.Equal(48f, moved.CapsuleY);
        Assert.Same(moved, OverlayLayoutEdit.SetCapsulePosition(moved, 320f, 48f));

        // 坏值回到"没摆过"，胶囊重新贴屏幕顶部居中。
        var reset = OverlayLayoutEdit.SetCapsulePosition(moved, float.NaN, 0f);
        Assert.Null(reset.CapsuleX);
        Assert.Null(reset.CapsuleY);

        var hidden = OverlayLayoutEdit.SetCapsuleVisible(moved, false);
        Assert.False(hidden.CapsuleVisible);
        Assert.Same(hidden, OverlayLayoutEdit.SetCapsuleVisible(hidden, false));
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public void CapsulePositionLockOnlyBlocksNormalDragging(bool locked, bool hudEditing, bool expected)
    {
        Assert.Equal(expected, StatusCapsule.CanDragCapsule(locked, hudEditing));

        var layout = new OverlayLayout(OverlayLayoutLimits.SchemaVersion, default, 0, [], OverlayLayoutLimits.DefaultAccentColor(), false);
        var moved = OverlayLayoutEdit.SetCapsulePosition(layout, 320f, 48f);
        var edited = OverlayLayoutEdit.SetCapsulePositionLocked(moved, locked);
        Assert.Equal(locked, edited.CapsulePositionLocked);
        Assert.Same(edited, OverlayLayoutEdit.SetCapsulePositionLocked(edited, locked));

        // 重置位置是显式操作，不受拖动锁影响，也不会隐式解除锁定。
        var reset = OverlayLayoutEdit.SetCapsulePosition(edited, float.NaN, float.NaN);
        Assert.Null(reset.CapsuleX);
        Assert.Null(reset.CapsuleY);
        Assert.Equal(locked, reset.CapsulePositionLocked);
    }

    // 过渡先快后慢：前一半时间走掉大半路程，约定的时长内正好落到目标上，不会永远差一点。
    [Fact]
    public void TransitionsStartFastSlowDownAndLandExactlyOnTheTarget()
    {
        var half = UiAnim.GlideStep(0f, 1f, 0.07f, 0.14f);
        Assert.InRange(half, 0.9f, 0.99f);

        var value = 0f;
        for (var frame = 0; frame < 9; frame++)
            value = UiAnim.GlideStep(value, 1f, 1f / 60f, 0.14f);
        Assert.Equal(1f, value);
        Assert.Equal(1f, UiAnim.GlideStep(0f, 1f, 0.016f, 0f));
    }

    // 弹簧：起步有加速（第一帧走得比第二帧少），会略微冲过目标再回来，半秒内停稳；帧率很低也不会飞出去。
    [Fact]
    public void SpringMotionAcceleratesOvershootsSlightlyAndSettlesOnTheTarget()
    {
        float value = 0f, velocity = 0f;
        UiAnim.SpringStep(ref value, ref velocity, 100f, 1f / 60f);
        var first = value;
        UiAnim.SpringStep(ref value, ref velocity, 100f, 1f / 60f);
        Assert.True(value - first > first, $"second frame moved {value - first}, first moved {first}");

        var peak = value;
        for (var frame = 0; frame < 58; frame++)
        {
            UiAnim.SpringStep(ref value, ref velocity, 100f, 1f / 60f);
            peak = MathF.Max(peak, value);
        }

        Assert.InRange(peak, 101f, 112f);
        Assert.InRange(value, 99.5f, 100.5f);

        float slow = 0f, slowVelocity = 0f;
        for (var frame = 0; frame < 10; frame++)
            UiAnim.SpringStep(ref slow, ref slowVelocity, 100f, 0.2f);
        Assert.InRange(slow, 99f, 101f);
    }

    // 页签先收紧留白，再整枚换行。换行后的总高度需包含可点击的末行。
    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    public void TabsKeepEveryLabelWithinTheAvailableWidth(float scale)
    {
        float[] labels = [100f * scale, 110f * scale, 120f * scale];
        var lefts = new float[3];
        var tops = new float[3];
        var widths = labels.ToArray();
        var full = SegmentedTabs.Arrange(widths, lefts, tops, 500f * scale, 32f * scale, scale);
        Assert.Equal(new Vector2(414f, 32f) * scale, full);

        labels.CopyTo(widths, 0);
        var compact = SegmentedTabs.Arrange(widths, lefts, tops, 390f * scale, 32f * scale, scale);
        Assert.Equal(new Vector2(390f, 32f) * scale, compact);
        Assert.Equal(136f * scale, widths[2]);

        labels.CopyTo(widths, 0);
        var wrapped = SegmentedTabs.Arrange(widths, lefts, tops, 300f * scale, 32f * scale, scale);
        Assert.Equal(new Vector2(264f, 70f) * scale, wrapped);
        Assert.Equal(0f, lefts[2]);
        Assert.Equal(38f * scale, tops[2]);
        for (var i = 0; i < labels.Length; i++)
            Assert.InRange(widths[i], labels[i], 300f * scale - lefts[i]);
    }

    // 页签高亮块：停在某个页签上时正好盖住它；在两个页签之间时左右端各自插值；回弹越过首尾时整体往外多走一点。
    [Fact]
    public void TheTabHighlightCoversTheSelectedTabAndInterpolatesBetweenTabs()
    {
        ReadOnlySpan<float> lefts = [0f, 66f, 180f];
        ReadOnlySpan<float> widths = [60f, 108f, 50f];

        SegmentedTabs.HighlightSpan(lefts, widths, 1f, 28f, out var left, out var right);
        Assert.Equal(66f, left);
        Assert.Equal(174f, right);

        SegmentedTabs.HighlightSpan(lefts, widths, 0.5f, 28f, out left, out right);
        Assert.Equal(33f, left);
        Assert.Equal(117f, right);

        SegmentedTabs.HighlightSpan(lefts, widths, 2.25f, 28f, out left, out right);
        Assert.Equal(187f, left);
        Assert.Equal(237f, right);
    }

    // 点游戏画面收起面板靠的是"刚按下"这一帧：一直按着不算，隔了几帧没采样后的第一次也不算（免得把很久以前的按键当成刚点的）。
    [Fact]
    public void AMousePressCountsOnceOnTheFrameItGoesDown()
    {
        Assert.True(UiMouse.IsPressEdge(down: true, wasDown: false, framesSinceLastPoll: 1));
        Assert.False(UiMouse.IsPressEdge(down: true, wasDown: true, framesSinceLastPoll: 1));
        Assert.False(UiMouse.IsPressEdge(down: false, wasDown: true, framesSinceLastPoll: 1));
        Assert.False(UiMouse.IsPressEdge(down: true, wasDown: false, framesSinceLastPoll: 40));
    }

    [Fact]
    public void TheKeyBadgeUsesTheCompactChordWithoutPlusSigns()
    {
        Assert.Equal("CA1", HotkeyFormatter.FormatCompact(new Contracts.HotkeyChord(0x31, Control: true, Alt: true)));
        Assert.Equal("F5", HotkeyFormatter.FormatCompact(new Contracts.HotkeyChord(0x74)));
    }

    // 鼠标背景光要裁在窗口的圆角矩形里：从矩形内一点朝各方向射出，直边上走到边为止，朝着角走时停在圆角的弧上（比走到尖角近）。
    [Fact]
    public void TheCursorGlowStopsAtTheRoundedEdgeOfThePanel()
    {
        var min = new Vector2(0f, 0f);
        var max = new Vector2(200f, 100f);
        var center = new Vector2(100f, 50f);

        Assert.Equal(100f, UiGlass.RayExit(center, new Vector2(1f, 0f), min, max, 20f), 3);
        Assert.Equal(50f, UiGlass.RayExit(center, new Vector2(0f, -1f), min, max, 20f), 3);

        // 朝右下角：尖角在 111.8 之外，半径 20 的圆角把它截短；落点正好在圆角的圆上。
        var toCorner = Vector2.Normalize(new Vector2(100f, 50f));
        var sharp = UiGlass.RayExit(center, toCorner, min, max, 0f);
        var rounded = UiGlass.RayExit(center, toCorner, min, max, 20f);
        Assert.Equal(111.803f, sharp, 2);
        Assert.True(rounded < sharp);
        Assert.Equal(20f, Vector2.Distance(center + toCorner * rounded, new Vector2(180f, 80f)), 2);
    }

    // 光由里到外一圈圈叠出来：越靠里圈越密（光心亮），最外一圈正好是整团光的半径。
    [Fact]
    public void TheCursorLightIsBrightestAtTheCursorAndGoneAFewRadiiOut()
    {
        Assert.Equal(1f, UiGlass.Falloff(0f, 150f), 4);
        Assert.True(UiGlass.Falloff(75f, 150f) > UiGlass.Falloff(150f, 150f));
        Assert.True(UiGlass.Falloff(330f, 150f) < 0.01f);
        Assert.Equal(0f, UiGlass.Falloff(10f, 0f));
    }

    // 窗口、浮层、卡片三类底色各用用户给它调的不透明度，互不影响；调得再低也不会低于可调下限。
    [Fact]
    public void WindowOverlayAndCardOpacityAreAdjustedSeparately()
    {
        Assert.Equal(0.9f, UiGlass.UserAlpha(UiGlass.WindowSurfaceAlpha, 0.9f, 0.5f, 0.4f), 4);
        Assert.Equal(0.5f, UiGlass.UserAlpha(UiGlass.PanelSurfaceAlpha, 0.9f, 0.5f, 0.4f), 4);
        Assert.Equal(0.4f, UiGlass.UserAlpha(UiGlass.CardSurfaceAlpha, 0.9f, 0.5f, 0.4f), 4);
        Assert.Equal(UiGlass.MinOpacity, UiGlass.UserAlpha(UiGlass.CardSurfaceAlpha, 0.9f, 0.5f, 0f), 4);
    }

    // 模糊调低时，盖在模糊上的那层压暗也跟着变轻；调到默认值及以上时保持足够暗，字才读得清。
    [Fact]
    public void TheDarkVeilOverTheBlurLightensAsBlurIsTurnedDown()
    {
        Assert.True(UiGlass.VeilAlpha(0.1f) < UiGlass.VeilAlpha(1f));
        Assert.Equal(UiGlass.VeilAlpha(UiGlass.DefaultBlur), UiGlass.VeilAlpha(UiGlass.MaxBlur), 4);
    }
    // 没开毛玻璃（模拟器、用户关掉）时底色保持原来的不透明度。
    [Fact]
    public void SurfacesStayOpaqueWhenTheGlassEffectIsOff()
    {
        Assert.False(UiGlass.Active);
        Assert.Equal(1f, UiGlass.SurfaceAlpha(1f, UiGlass.WindowSurfaceAlpha));
    }

    // 滚轮一格滚五行字，但矮的滚动区一格不超过可视高度的三分之二；目标位置夹在可滚范围里。
    [Fact]
    public void AWheelNotchScrollsFiveLinesButNeverPastTheEnds()
    {
        Assert.Equal(85f, UiScroll.WheelStep(17f, 600f));
        Assert.Equal(40f, UiScroll.WheelStep(17f, 60f));

        Assert.Equal(185f, UiScroll.NextTarget(100f, -1f, 85f, 400f));
        Assert.Equal(400f, UiScroll.NextTarget(380f, -1f, 85f, 400f));
        Assert.Equal(0f, UiScroll.NextTarget(30f, 1f, 85f, 400f));
    }

    // 上下边缘的渐隐：已经滚到头的那一边不渐隐，离头越远越浓，超过渐隐带高度后保持最浓。
    [Fact]
    public void AnEdgeOnlyFadesWhileThereIsMoreContentBeyondIt()
    {
        Assert.Equal(0f, UiScroll.EdgeAmount(0f, 28f));
        Assert.Equal(0.5f, UiScroll.EdgeAmount(14f, 28f));
        Assert.Equal(1f, UiScroll.EdgeAmount(300f, 28f));
    }

    // 稳态早退与预计算轮廓点：保证性能优化不改变数值结果。
    [Fact]
    public void SteadyStateAnimationsAndContourSamplingStayExact()
    {
        Assert.Equal(1f, UiAnim.Step(1f, 1f, 0.016f, 0.14f));
        Assert.Equal(0.5f, UiAnim.GlideStep(0.5f, 0.5f, 0.016f, 0.2f));
        Assert.Equal(0.75f, UiAnim.FollowStep(0.75f, 0.75f, 0.016f, 0.08f));
        var value = 2f;
        var velocity = 0f;
        UiAnim.SpringStep(ref value, ref velocity, 2f, 0.016f);
        Assert.Equal(2f, value);
        Assert.Equal(0f, velocity);

        var contour = new RoundedRectShape.Contour(40f, 16f, 8f);
        Assert.Equal(RoundedRectShape.Perimeter(40f, 16f, 8f), contour.Perimeter, 4);
        for (var i = 0; i < 16; i++)
        {
            var d = contour.Perimeter * i / 16f;
            var expected = RoundedRectShape.PointAt(d, 40f, 16f, 8f);
            var actual = contour.PointAt(d);
            Assert.Equal(expected.X, actual.X, 4);
            Assert.Equal(expected.Y, actual.Y, 4);
        }

        var firstFill = UiColors.ReadableFill(new Vector4(0.85f, 0.28f, 0.30f, 1f), out var firstText);
        var cachedFill = UiColors.ReadableFill(new Vector4(0.85f, 0.28f, 0.30f, 1f), out var cachedText);
        Assert.Equal(firstFill, cachedFill);
        Assert.Equal(firstText, cachedText);
    }
}
