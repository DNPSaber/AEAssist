using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Machinist;
using Xunit;
using static AEAssist4.Jobs.Machinist.MachinistJobFacts;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>转场前枪管的两项预备与后续使用次数。</summary>
public sealed partial class MachinistCombatRunTests
{
    // 全金属最早在 2170 ms，解锁时离 6100 ms 的停手只剩 3330 ms，已不足以开免费超荷。
    [Theory]
    [InlineData(6_100, 35_000, 90_000, false)]
    [InlineData(6_100, 26_000, 90_000, true)]  // 回场还来得及消费免费超荷。
    [InlineData(6_100, 35_000, 138_000, true)] // 留到回场会少一次枪管和全金属。
    [InlineData(16_000, 35_000, 90_000, true)] // 停手前可以打完两项。
    [InlineData(6_100, 35_000, 210_000, true, 140_000)]  // 推迟会把下轮送进禁止爆发窗。
    [InlineData(6_100, 35_000, 210_000, false, 165_000)] // 推迟后两轮仍都能开。
    [InlineData(6_100, 28_500, 90_000, false, null, 31_000)] // 飞锯占下拍，免费超荷会先过期。
    [InlineData(6_100, 26_000, 90_000, true, null, 27_000)]  // 工具转好后仍有消费余量。
    [InlineData(6_100, 26_000, 90_000, false, null, 27_000, true)] // 飞锯后的掘地占用下一拍。
    [InlineData(6_100, 23_500, 90_000, true, null, 24_500, true)]
    [InlineData(6_100, 28_500, 90_000, false, null, 26_000, true)] // 停手内转好，回场首拍飞锯。
    [InlineData(6_100, 28_500, 90_000, true, null, 2_000, true)] // 停手前已有使用机会。
    [InlineData(6_100, 28_500, 90_000, true, null, 4_670, true)] // 刚好赶上最后一个战技位。
    [InlineData(6_100, 28_500, 90_000, false, null, 5_200, true)] // 虽然转好，但已没有战技位。
    [InlineData(6_100, 28_500, 90_000, true, null, 40_000)]  // 飞锯在过热结束后才转好。
    [InlineData(6_100, 28_500, 138_000, true, null, 31_000)] // 留到回场会少一轮。
    public void BarrelBeforeIntermissionPreservesBothRewardsAndFutureUses(
        int stopMs, int resumeMs, int remainingMs, bool useNow, int? allowedUntilMs = null, int? sawMs = null,
        bool excavator = false)
    {
        const long now = 100_000;
        var timeline = new TimelineSchedule(now + remainingMs,
            [new TimelineSegment(now + stopMs, now + resumeMs, TimelineWindowFlags.Untargetable)], [], [],
            allowedUntilMs is { } end ? [new TimelineBurstWindow(0, now + end, TimelineBurstMode.Allowed)] : []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is BarrelStabilizer or Hypercharge or HeatBlast or SplitShot
                    || (id == ChainSaw && sawMs.HasValue) || (id == Excavator && excavator),
                state => state.CanonicalId == ChainSaw && sawMs is { } cd
                    ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = cd }
                    : state);
            var frame = SingleTargetFrame(now, 2_170, states, 0);
            frame = frame with
            {
                ExecutionWindow = frame.ExecutionWindow with
                {
                    WeaveLockBudgetMs = 600, EstimatedLatencyMs = 40, SafetyMarginMs = 10,
                }
            };
            rotation.OnUpdate(frame, 1);
            Assert.Equal(useNow, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Barrel.Key);
        }, timeline);
    }

    // 回场后最早第 35.65 秒可插枪管，下一轮随之从第 120 秒移到第 155.65 秒。窗尾不含结束时刻。
    [Theory]
    [InlineData(140_000, true)]
    [InlineData(165_000, false)]
    [InlineData(155_650, true)]
    [InlineData(155_651, false)]
    [InlineData(35_650, true)]                // 回场后的第一轮就已出窗。
    [InlineData(140_000, true, 165_000)]      // 实时允许窗比静态预告更短。
    [InlineData(0, false, 140_000)]           // 动态禁止时不能为了保次数提前用。
    [InlineData(50_000, true, null, 140_000)] // 第二段允许窗只够原位复唱。
    [InlineData(50_000, false, null, 165_000)]
    [InlineData(140_000, true, null, null, false)] // 未知终战，仍可核对已知允许窗。
    [InlineData(165_000, false, null, null, false)]
    [InlineData(260_000, true, null, null, false)] // 下一轮仍能开，但第 240 秒那轮会丢。
    [InlineData(110_000, false, 165_000, null, true, 150_000)] // 两种安排的第二轮都赶得上解禁。
    [InlineData(110_000, true, 140_000, null, true, 125_000)] // 原位复唱在禁止段内，解禁后仍有一轮。
    [InlineData(110_000, false, 140_000, null, true, 140_000)] // 解禁恰逢关窗，两种安排都没有下一轮。
    [InlineData(50_000, true, 140_000, null, true, 110_000)] // 禁止窗切开同一个允许窗，解禁后只够原位复唱。
    [InlineData(50_000, false, 165_000, null, true, 110_000)]
    public void BarrelDelayRespectsLiveBurstWindow(
        int remainingMs, bool useNow, int? scheduledMs = null, int? secondWindowEndMs = null, bool knownEnd = true,
        int? forbiddenUntilMs = null)
    {
        const long now = 100_000;
        var windows = new List<TimelineBurstWindow>
        {
            new TimelineBurstWindow(0, now + (scheduledMs ?? remainingMs), TimelineBurstMode.Allowed)
        };
        if (secondWindowEndMs is { } endMs)
            windows.Add(new TimelineBurstWindow(now + 119_000, now + endMs, TimelineBurstMode.Allowed));
        if (forbiddenUntilMs is { } resume)
            windows.Add(new TimelineBurstWindow(now + remainingMs, now + resume, TimelineBurstMode.Forbidden));
        var schedule = new TimelineSchedule(knownEnd ? now + 210_000 : 0,
            [new TimelineSegment(now + 6_100, now + 35_000, TimelineWindowFlags.Untargetable)], [], [], windows);
        var state = remainingMs > 0
            ? new TimelineBurstState(true, TimelineBurstPolicy.Allowed, remainingMs, 0, now)
            : new TimelineBurstState(true, TimelineBurstPolicy.Forbidden, 0, long.MaxValue);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is BarrelStabilizer or Hypercharge or HeatBlast or SplitShot);
            var frame = SingleTargetFrame(now, 2_170, states, 0);
            frame = frame with
            {
                ExecutionWindow = frame.ExecutionWindow with
                {
                    WeaveLockBudgetMs = 600, EstimatedLatencyMs = 40, SafetyMarginMs = 10,
                }
            };
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, ogcdKey, 1);
            if (useNow)
                Assert.Equal(MachinistActions.Barrel.Key, result.Intent.ActionKey);
            else
                Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
        }, new MachinistLiveTimeline(schedule, state));
    }

    // 28.5s 回场首拍，29.1s 解锁，免费超荷还剩 900ms。
    [Theory]
    [InlineData(1_900, false)]
    [InlineData(10_900, true)]
    public void BarrelReturnHeatRespectsTheChainSawWindow(int sawMs, bool use)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Hypercharge or HeatBlast or SplitShot or ChainSaw,
                state => state.CanonicalId == ChainSaw
                    ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = sawMs }
                    : state);
            var frame = SingleTargetFrame(129_100, 1_900, states, 0);
            var player = frame.Player.ObjectId;
            frame = frame with { Statuses = new[] { new StatusSnapshot(player, Hypercharged, player, 900, 0) } };
            rotation.OnUpdate(frame, 1);
            Assert.Equal(use, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Hypercharge.Key);
        });
    }

    // 满钻先占一拍。回场时野火已好，锚后必须留够野火和配对超荷两插，不能按独立超荷估时。
    [Theory]
    [InlineData(28_100, 90_000, 0, true)]   // 首拍双插可在免费状态内完成。
    [InlineData(28_900, 90_000, 0, false)]  // 只剩一插能落在原免费状态内。
    [InlineData(28_900, 138_000, 0, false)] // 无须整轮留到回场，可改用本拍第二插。
    [InlineData(28_900, 138_000, 600, true)]
    [InlineData(35_000, 138_000, 0, true)]  // 停手前无论如何都留不到第二段，保住本轮。
    public void BarrelCanMoveOneWeaveToKeepTheReturningWildfirePair(
        int resumeMs, int remainingMs, int delayMs, bool useNow)
    {
        var timeline = new TimelineSchedule(100_000 + remainingMs,
            [new TimelineSegment(108_000, 100_000 + resumeMs, TimelineWindowFlags.Untargetable)], [], [], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is BarrelStabilizer or Hypercharge or HeatBlast or SplitShot or Drill or Wildfire,
                state => state.CanonicalId switch
                {
                    Drill => state with { CurrentCharges = 2, MaximumCharges = 2, NextChargeRemainingMs = 0 },
                    Wildfire => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 11_000 - delayMs },
                    _ => state,
                });
            var frame = SingleTargetFrame(100_000 + delayMs, 2_170 - delayMs, states, 0);
            frame = frame with
            {
                ExecutionWindow = frame.ExecutionWindow with
                {
                    WeaveLockBudgetMs = 600, EstimatedLatencyMs = 40, SafetyMarginMs = 10,
                    RemainingWeaveCapacity = delayMs == 0 ? 2 : 1,
                }
            };
            rotation.OnUpdate(frame, 1);
            Assert.Equal(useNow, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Barrel.Key);
        }, timeline);
    }

    // 两次停手之间只可打三秒。即使枪管状态尚未过期也没有足够空间开免费超荷。
    [Theory]
    [InlineData(210_000, false, false)]
    [InlineData(150_000, false, true)]
    [InlineData(210_000, true, true)] // 第 120 秒还能再开，推到第 173 秒便落在终战停手中。
    [InlineData(210_000, false, false, 110_000)]
    [InlineData(210_000, true, true, 125_000)]
    // 复唱前另有一段短停手。跳过其内部预测后，仍需检查推迟后的下一轮是否撞上终战停手。
    [InlineData(210_000, false, false, 233_000, true)]
    [InlineData(210_000, true, true, 233_000, true)]
    public void BarrelCountsTheActualOpeningAfterAShortReturn(
        int remainingMs, bool finalDowntime, bool useNow, int? forecastMs = null, bool extraStop = false)
    {
        var windows = new List<TimelineSegment>
        {
            new TimelineSegment(106_100, 125_000, TimelineWindowFlags.Untargetable),
            new TimelineSegment(128_000, 153_000, TimelineWindowFlags.Untargetable),
        };
        if (extraStop)
            windows.Add(new TimelineSegment(230_000, 235_000, TimelineWindowFlags.Untargetable));
        if (finalDowntime)
            windows.Add(new TimelineSegment(240_000, 310_000, TimelineWindowFlags.Untargetable));
        var timeline = new TimelineSchedule(100_000 + remainingMs, windows, [], [], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is BarrelStabilizer or Hypercharge or HeatBlast or SplitShot);
            var frame = SingleTargetFrame(100_000, 2_170, states, 0);
            rotation.OnUpdate(frame, 1);
            Assert.Equal(useNow, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Barrel.Key);
        }, new MachinistLiveTimeline(timeline, hpForecastMs: forecastMs));
    }

    [Fact]
    public void BarrelAndOverdriveIgnoreCurrentUntargetableWindowWhenLiveTargetExists()
    {
        const long now = 100_000;
        var untargetableNow = new TimelineSchedule(
            now + 120_000,
            [new TimelineSegment(now - 5_000, now + 10_000, TimelineWindowFlags.Untargetable)],
            [], [], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is BarrelStabilizer or Hypercharge or HeatBlast or SplitShot);
            var frame = SingleTargetFrame(now, 2_170, states, 0);
            rotation.OnUpdate(frame, 1);
            Assert.Equal(MachinistActions.Barrel.Key, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey);
        }, untargetableNow);

        var actionLockedNow = new TimelineSchedule(
            now + 120_000,
            [new TimelineSegment(now - 5_000, now + 10_000, TimelineWindowFlags.ActionLocked)],
            [], [], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is BarrelStabilizer or Hypercharge or HeatBlast or SplitShot);
            var frame = SingleTargetFrame(now, 2_170, states, 0);
            rotation.OnUpdate(frame, 1);
            Assert.NotEqual(MachinistActions.Barrel.Key, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey);
        }, actionLockedNow);
    }
}
