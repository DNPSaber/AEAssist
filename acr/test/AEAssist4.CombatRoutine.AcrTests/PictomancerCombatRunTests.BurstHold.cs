using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>关闭爆发与时间轴暂缓期间，重锤作画与临近允许窗的风景准备不应被一起停掉。</summary>
public sealed partial class PictomancerCombatRunTests
{
    [Fact]
    public void BurstDisabledKeepsPaintingAndUsingHammer()
    {
        var attempts = Run(100, enemyCount: 1, duration: 70_000, burstEnabled: false);
        Assert.True(attempts.Count(a => a.ActualId == 34668) >= 2, "hammer motif should keep being painted while burst is disabled");
        Assert.Contains(attempts, a => a.ActualId == 34678);
        Assert.DoesNotContain(attempts, a => a.ActualId == 34675);
    }

    [Fact]
    public void TimelineBurstHoldStillPreparesLandscapeBeforeUpcomingAllowedWindow()
    {
        var schedule = new TimelineSchedule(80_000, [], [], [],
        [
            new TimelineBurstWindow(30_000, 50_000, TimelineBurstMode.Allowed),
        ]);
        var attempts = Run(100, enemyCount: 1, duration: 55_000, countdownMs: 15_000,
            timeline: schedule, burstEnabled: false);
        // 倒计时 15 秒结束后进入战斗，允许窗在战斗 30 秒（即总时长 45 秒）开启。
        Assert.Contains(attempts, a => a.ActualId == 34669 && a.SubmittedAtMs is > 15_000 and < 45_000);
        Assert.DoesNotContain(attempts, a => a.ActualId == 34675);
    }
}
