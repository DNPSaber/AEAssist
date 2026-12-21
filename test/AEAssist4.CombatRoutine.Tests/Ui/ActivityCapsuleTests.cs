using System.Numerics;
using AEAssist4.CombatRoutine;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Ui;

// 实时决策提示胶囊与活动跟踪器的纯逻辑回归测试。
public sealed class ActivityCapsuleTests
{
    [Fact]
    public void FeedRecordsThrottlesAndExpiresDiscreteEvents()
    {
        var feed = new CombatActivityFeed();
        Assert.False(feed.ReadSnapshot(1_000).HasActive);

        feed.Record(CombatActivitySource.Host, CombatActivityTone.Warning, CombatActivityKind.HostBmrSuppressActions, null, 1_000, holdMs: 2_000, countdownUntilMs: 2_600);
        var first = feed.ReadSnapshot(1_100);
        Assert.True(first.HasActive);
        Assert.Equal(1, first.ActiveCount);
        Assert.Equal(CombatActivityKind.HostBmrSuppressActions, first.Primary.Kind);
        Assert.Equal(2_600, first.Primary.CountdownUntilMs);

        // 节流窗口内相同事件只续期不升序号，避免重复重播扫光。
        feed.Record(CombatActivitySource.Host, CombatActivityTone.Warning, CombatActivityKind.HostBmrSuppressActions, null, 1_400, holdMs: 2_000, countdownUntilMs: 2_900);
        var throttled = feed.ReadSnapshot(1_500);
        Assert.Equal(first.Primary.Sequence, throttled.Primary.Sequence);
        Assert.Equal(2_900, throttled.Primary.CountdownUntilMs);
        Assert.Equal(1, throttled.ActiveCount);

        // 不同事件叠加后 ActiveCount 递增且最新条目胜出。
        feed.Record(CombatActivitySource.Acr, CombatActivityTone.Accent, CombatActivityKind.AcrBurstStart, "Raging Strikes", 1_600, holdMs: 2_000);
        var stacked = feed.ReadSnapshot(1_700);
        Assert.Equal(2, stacked.ActiveCount);
        Assert.Equal(CombatActivityKind.AcrBurstStart, stacked.Primary.Kind);
        Assert.True(stacked.Primary.Sequence > first.Primary.Sequence);

        // 超过 TTL 后自动归零。
        Assert.False(feed.ReadSnapshot(4_000).HasActive);
    }

    [Fact]
    public void ContinuousSlotKeepsSameSequenceAndUrgentHoldReclaimsPrimaryAfterQuietWindow()
    {
        var feed = new CombatActivityFeed();
        feed.SetContinuous(0, true, CombatActivitySource.Host, CombatActivityTone.Warning, CombatActivityKind.HostNoCastingHold, "Pyretic", 1_000);
        var first = feed.ReadSnapshot(1_050);
        Assert.True(first.HasActive);
        Assert.True(first.Primary.Continuous);

        // 每帧续期不升序号。
        feed.SetContinuous(0, true, CombatActivitySource.Host, CombatActivityTone.Warning, CombatActivityKind.HostNoCastingHold, "Pyretic", 1_100);
        var renewed = feed.ReadSnapshot(1_150);
        Assert.Equal(first.Primary.Sequence, renewed.Primary.Sequence);

        // 新离散事件短期内可覆盖显示；静默超过 1.2s 后回到紧急持续停手。
        feed.Record(CombatActivitySource.Acr, CombatActivityTone.Accent, CombatActivityKind.AcrBurstStart, null, 1_200, holdMs: 3_000);
        Assert.Equal(CombatActivityKind.AcrBurstStart, feed.ReadSnapshot(1_500).Primary.Kind);

        feed.SetContinuous(0, true, CombatActivitySource.Host, CombatActivityTone.Warning, CombatActivityKind.HostNoCastingHold, "Pyretic", 2_500);
        Assert.Equal(CombatActivityKind.HostNoCastingHold, feed.ReadSnapshot(2_500).Primary.Kind);

        // 失活并超过宽限时间后隐藏。
        feed.SetContinuous(0, false, CombatActivitySource.Host, CombatActivityTone.Warning, CombatActivityKind.HostNoCastingHold, "Pyretic", 2_600);
        Assert.Equal(CombatActivityKind.AcrBurstStart, feed.ReadSnapshot(2_600).Primary.Kind);
        feed.Clear();
        Assert.False(feed.ReadSnapshot(2_600).HasActive);
    }

    [Fact]
    public void ComputePositionCentersBelowClampsAndFlipsAboveWhenBottomIsTight()
    {
        var viewportPos = Vector2.Zero;
        var viewportSize = new Vector2(1280f, 720f);

        // 默认居中放在状态胶囊正下方。
        var below = ActivityCapsule.ComputePosition(
            new Vector2(500f, 24f),
            new Vector2(780f, 72f),
            240f,
            34f,
            viewportPos,
            viewportSize,
            gap: 10f,
            margin: 8f,
            out var placedAbove);
        Assert.False(placedAbove);
        Assert.Equal(new Vector2(520f, 82f), below);

        // 左越界时钳制到 margin。
        var clampedLeft = ActivityCapsule.ComputePosition(
            new Vector2(-40f, 24f),
            new Vector2(100f, 72f),
            240f,
            34f,
            viewportPos,
            viewportSize,
            gap: 10f,
            margin: 8f,
            out _);
        Assert.Equal(8f, clampedLeft.X);

        // 贴底时翻转到状态胶囊上方。
        var flipped = ActivityCapsule.ComputePosition(
            new Vector2(500f, 650f),
            new Vector2(780f, 698f),
            240f,
            34f,
            viewportPos,
            viewportSize,
            gap: 10f,
            margin: 8f,
            out var above);
        Assert.True(above);
        Assert.Equal(606f, flipped.Y);
    }

    [Fact]
    public void CountdownAndExtraCountFormattersReturnExpectedStrings()
    {
        Assert.Null(ActivityCapsule.FormatCountdown(null, 1_000));
        Assert.Null(ActivityCapsule.FormatCountdown(1_000, 1_000));
        Assert.Null(ActivityCapsule.FormatCountdown(900, 1_000));
        Assert.Equal("0.1s", ActivityCapsule.FormatCountdown(1_010, 1_000));
        Assert.Equal("2.4s", ActivityCapsule.FormatCountdown(3_400, 1_000));
        Assert.Equal("30.0s", ActivityCapsule.FormatCountdown(99_000, 1_000));

        Assert.Null(ActivityCapsule.FormatExtraCount(0));
        Assert.Null(ActivityCapsule.FormatExtraCount(1));
        Assert.Equal("+1", ActivityCapsule.FormatExtraCount(2));
        Assert.Equal("+7", ActivityCapsule.FormatExtraCount(20));
    }
}
