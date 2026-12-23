using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 宿主时间轴层下发的血量阈值退场停手预测（<see cref="ICombatTimeline.DowntimeForecast"/>）在 <see cref="AcrTimelineView"/> 中的读取与合并查询。
/// </summary>
public sealed class AcrTimelineRetireForecastTests
{
    private const uint BossDataId = 15708;

    private sealed class FakeTimeline : ICombatTimeline
    {
        public TimelineSchedule? Current { get; init; }
        public TimelinePhaseState PhaseState { get; init; }
        public TimelineBurstState BurstState => default;
        public TimelineDowntimeForecast DowntimeForecast { get; init; }
    }

    /// <summary>未覆写 <see cref="ICombatTimeline.DowntimeForecast"/> 的旧实现：应经默认接口成员得到无预测。</summary>
    private sealed class LegacyTimeline : ICombatTimeline
    {
        public TimelineSchedule? Current { get; init; }
        public TimelinePhaseState PhaseState { get; init; }
    }

    private static TimelinePhaseTrigger RetireTrigger(float hpPercent = 2f) =>
        TimelinePhaseTrigger.All(new[]
        {
            TimelinePhaseTrigger.HpBelow(hpPercent, entityDataId: BossDataId),
            TimelinePhaseTrigger.TargetableChanged(false, entityDataId: BossDataId),
        });

    private static TimelineSchedule BuildRetireSchedule(params TimelinePhaseScript[] p1Scripts)
    {
        var p1 = new TimelinePhase(
            "p1", null, null,
            p1Scripts,
            Array.Empty<TimelineEncounterEvent>(),
            new[] { new TimelinePhaseTransition("p1-end", RetireTrigger(), 3) },
            Array.Empty<TimelinePhaseSyncPoint>());
        var p1End = new TimelinePhase(
            "p1-end", null, null,
            new[] { new TimelinePhaseScript(0, 3_000, TimelineWindowFlags.Untargetable) },
            Array.Empty<TimelineEncounterEvent>(),
            Array.Empty<TimelinePhaseTransition>(),
            Array.Empty<TimelinePhaseSyncPoint>());

        return new TimelineSchedule(300_000, [], [], [], [], [], new TimelinePhaseGraph("p1", new[] { p1, p1End }));
    }

    private static TimelineDowntimeForecast Forecast(
        long downtimeAtMs, TimelineWindowFlags flags = TimelineWindowFlags.Untargetable) =>
        new()
        {
            IsValid = true,
            DowntimeAtMs = downtimeAtMs,
            WindowFlags = flags,
            Source = TimelineDowntimeForecastSource.HpThreshold,
            TargetPhaseId = "p1-end",
        };

    private static AcrTimelineView ViewWith(TimelineDowntimeForecast forecast, params TimelinePhaseScript[] p1Scripts)
    {
        var view = new AcrTimelineView();
        view.Refresh(new FakeTimeline
        {
            Current = BuildRetireSchedule(p1Scripts),
            PhaseState = new TimelinePhaseState("p1", 60_000, 0),
            DowntimeForecast = forecast,
        });
        return view;
    }

    [Fact]
    public void HostForecast_MergesIntoDowntimeQueries()
    {
        var view = ViewWith(Forecast(68_000));

        Assert.Equal(68_000, view.NextDowntimeStartMs(60_000));
        Assert.Equal(68_000, view.NextUntargetableStartMs(60_000));
        Assert.Equal(8_000, view.NextDowntimeInMs(60_000));
    }

    [Fact]
    public void HostForecast_DoesNotMaskEarlierExplicitWindow()
    {
        var view = ViewWith(
            Forecast(68_000),
            new TimelinePhaseScript(61_000, 3_000, TimelineWindowFlags.Untargetable));

        Assert.Equal(61_000, view.NextDowntimeStartMs(60_000));
        Assert.Equal(61_000, view.NextUntargetableStartMs(60_000));
        Assert.Equal(1_000, view.NextDowntimeInMs(60_000));
    }

    [Fact]
    public void HostForecast_OnlyAppliesToMatchingWindowMask()
    {
        var view = ViewWith(Forecast(68_000, TimelineWindowFlags.ActionLocked));

        Assert.Equal(68_000, view.NextDowntimeStartMs(60_000));
        Assert.Equal(8_000, view.NextDowntimeInMs(60_000));
        Assert.Null(view.NextUntargetableStartMs(60_000));
    }

    [Fact]
    public void HostForecast_OverdueResolvesToNextMillisecond()
    {
        var view = ViewWith(Forecast(50_000));

        Assert.Equal(60_001, view.NextDowntimeStartMs(60_000));
        Assert.Equal(1, view.NextDowntimeInMs(60_000));
        Assert.Null(view.NextDowntimeStartMs(60_000, 60_001));
    }

    [Theory]
    [InlineData(68_000, 95_000)]
    [InlineData(69_000, 95_000)]
    [InlineData(75_000, 95_000)]
    [InlineData(75_001, 75_001)]
    [InlineData(96_000, 95_000)]
    public void HostForecast_AfterReturnOnlyConsidersStrictlyLaterStops(long forecastMs, long expectedMs)
    {
        var view = ViewWith(Forecast(forecastMs),
            new TimelinePhaseScript(68_000, 7_000, TimelineWindowFlags.Untargetable),
            new TimelinePhaseScript(95_000, 5_000, TimelineWindowFlags.ActionLocked));

        Assert.Equal(68_000, view.NextDowntimeStartMs(60_000));
        Assert.Equal(expectedMs, view.NextDowntimeStartMs(60_000, 75_000));
        Assert.Null(view.NextDowntimeStartMs(60_000, 100_000));
    }

    [Fact]
    public void NoForecast_DefaultInterfaceMemberKeepsOriginalBehavior()
    {
        var schedule = BuildRetireSchedule();

        var legacy = new AcrTimelineView();
        legacy.Refresh(new LegacyTimeline { Current = schedule, PhaseState = new TimelinePhaseState("p1", 60_000, 0) });
        Assert.Null(legacy.NextDowntimeStartMs(60_000));
        Assert.Null(legacy.NextUntargetableStartMs(60_000));
        Assert.Equal(long.MaxValue, legacy.NextDowntimeInMs(60_000));

        var fake = new AcrTimelineView();
        fake.Refresh(new FakeTimeline { Current = schedule, PhaseState = new TimelinePhaseState("p1", 60_000, 0) });
        Assert.Null(fake.NextDowntimeStartMs(60_000));
        Assert.Equal(long.MaxValue, fake.NextDowntimeInMs(60_000));
    }

    [Fact]
    public void RefreshWithSourceWithoutForecast_AndReset_ClearForecast()
    {
        var schedule = BuildRetireSchedule();
        var view = ViewWith(Forecast(68_000));
        Assert.Equal(8_000, view.NextDowntimeInMs(60_000));

        view.Refresh(new FakeTimeline
        {
            Current = schedule,
            PhaseState = new TimelinePhaseState("p1", 60_000, 0),
        });
        Assert.Null(view.NextDowntimeStartMs(60_000));
        Assert.Equal(long.MaxValue, view.NextDowntimeInMs(60_000));

        view.Refresh(new FakeTimeline
        {
            Current = schedule,
            PhaseState = new TimelinePhaseState("p1", 60_000, 0),
            DowntimeForecast = Forecast(68_000),
        });
        view.Reset();
        Assert.Null(view.NextDowntimeStartMs(60_000));
        Assert.Equal(long.MaxValue, view.NextDowntimeInMs(60_000));
    }
}
