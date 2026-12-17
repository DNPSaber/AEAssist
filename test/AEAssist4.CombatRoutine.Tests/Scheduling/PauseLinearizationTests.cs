using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.OnlineData;
using Xunit;
using static AEAssist4.CombatRoutine.Tests.SchedulerScaffold;

namespace AEAssist4.CombatRoutine.Tests;

// 暂停是线性化的——只关"这一帧的新提交"，不撤销已经在途/已确认的账。
// 世界的 application（伤害/状态/复唱）在 `TryUseAction` 那一刻就落地了，暂停不碰世界；
// 这里钉调度器这一侧：暂停帧里 `host.Request` 一次都不许发生。
public class PauseLinearizationTests
{
    [Fact]
    public void APausedFrameSubmitsNothing()
    {
        var scheduler = new CombatScheduler();
        var host = new Host();
        var rotation = new TestRotation(Intent(10));

        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), host, rotation, true, false), nowMs: 100);
        Assert.Equal(1, host.Requests);

        WithFrame(frame => scheduler.ExecuteFrame(frame, State(200), host, rotation, true, true), nowMs: 200);
        Assert.Equal(1, host.Requests); // 暂停帧没有第二次请求

        // 那一发仍在途：暂停只关"新提交"，不取消/超时已有 attempt。
        var entries = scheduler.LastFrame.ExecutionHistory.Entries.ToArray();
        Assert.Contains(entries, entry => entry.State == ExecutionHistoryState.Submitted);
    }

    [Fact]
    public void ResumingSubmitsAgain()
    {
        var scheduler = new CombatScheduler();
        var host = new Host();
        var rotation = new TestRotation(Intent(10));

        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), host, rotation, true, true), nowMs: 100);
        Assert.Equal(0, host.Requests);

        WithFrame(frame => scheduler.ExecuteFrame(frame, State(200), host, rotation, true, false), nowMs: 200);
        Assert.Equal(1, host.Requests);
    }

    [Fact]
    public void StopCastingStatusMustBeOnTheLocalPlayerAndStillPresent()
    {
        var rules = NoCastingStatusTable.Create(
        [
            new(639, NoCastingStopMode.FullDuration),
            new(960, NoCastingStopMode.FullDuration)
        ]);
        WithFrame(frame =>
        {
            var player = frame.Player.ObjectId;
            StatusSnapshot[] statuses = [new(player + 1, 639, null, 500, null), new(player, 639, null, 0, null), new(player, 960, null, null, null)];

            Assert.Equal(default, CombatRoutineService.EvaluateNoCastingStatus(frame with { Statuses = statuses }, null));
            Assert.Equal(639u, CombatRoutineService.EvaluateNoCastingStatus(frame with { Statuses = statuses }, rules).SuppressingStatusId);
            Assert.Equal(960u, CombatRoutineService.EvaluateNoCastingStatus(frame with { Statuses = statuses.AsMemory(2) }, rules).SuppressingStatusId);
            Assert.Equal(default, CombatRoutineService.EvaluateNoCastingStatus(frame with { Statuses = statuses.AsMemory(0, 1) }, rules));
        });
    }

    [Theory]
    [InlineData(5_000L, null, null, 3_500L)]
    [InlineData(1_501L, null, null, 1L)]
    [InlineData(1_500L, null, 3793u, null)]
    [InlineData(0L, null, 3793u, null)]
    [InlineData(null, null, 3793u, null)]
    [InlineData(3_000L, 2_000, null, 1_000L)]
    [InlineData(2_000L, 2_000, 3793u, null)]
    public void OnExpireStatusSuppressesOnlyWithinLeadWindowAndTightensMaxCastTime(
        long? remainingMs, int? customLeadMs, uint? expectedSuppressId, long? expectedMaxCastTimeMs)
    {
        var rules = NoCastingStatusTable.Create([new(3793, NoCastingStopMode.OnExpire, customLeadMs)]);
        WithFrame(frame =>
        {
            StatusSnapshot[] statuses = [new(frame.Player.ObjectId, 3793, null, remainingMs, null)];
            var evaluation = CombatRoutineService.EvaluateNoCastingStatus(frame with { Statuses = statuses }, rules);
            Assert.Equal(expectedSuppressId, evaluation.SuppressingStatusId);
            Assert.Equal(expectedMaxCastTimeMs, evaluation.MaxCastTimeMs);
        });
    }

    [Fact]
    public void MixedNoCastingRulesPrioritizeImmediateStopAndMinimumMaxCastTime()
    {
        var rules = NoCastingStatusTable.Create(
        [
            new(639, NoCastingStopMode.FullDuration),
            new(3793, NoCastingStopMode.OnExpire),
            new(1132, NoCastingStopMode.OnExpire, 2_000)
        ]);

        WithFrame(frame =>
        {
            var player = frame.Player.ObjectId;

            // 两个倒计时结束类状态同时存在：取更紧的可读条上限。
            StatusSnapshot[] twoCountdowns =
            [
                new(player, 3793, null, 5_000, null), // 允许 3500ms
                new(player, 1132, null, 4_200, null)  // 允许 2200ms
            ];
            var evalTwo = CombatRoutineService.EvaluateNoCastingStatus(frame with { Statuses = twoCountdowns }, rules);
            Assert.Null(evalTwo.SuppressingStatusId);
            Assert.Equal(2_200L, evalTwo.MaxCastTimeMs);

            // 前一个在倒计时外，后一个已进窗口 -> 立即停手。
            StatusSnapshot[] secondInWindow =
            [
                new(player, 3793, null, 5_000, null),
                new(player, 1132, null, 1_900, null)
            ];
            var evalSecond = CombatRoutineService.EvaluateNoCastingStatus(frame with { Statuses = secondInWindow }, rules);
            Assert.Equal(1132u, evalSecond.SuppressingStatusId);
            Assert.Null(evalSecond.MaxCastTimeMs);

            // OnExpire 在倒计时外 + FullDuration 同时存在 -> FullDuration 立即停手。
            StatusSnapshot[] mixedFull =
            [
                new(player, 3793, null, 5_000, null),
                new(player, 639, null, 5_000, null)
            ];
            var evalMixed = CombatRoutineService.EvaluateNoCastingStatus(frame with { Statuses = mixedFull }, rules);
            Assert.Equal(639u, evalMixed.SuppressingStatusId);
            Assert.Null(evalMixed.MaxCastTimeMs);
        });
    }

    [Theory]
    [InlineData(ActionLane.Gcd)]
    [InlineData(ActionLane.Ogcd)]
    public void StatusSuppressionClosesBothLanesAndPreservesManualPause(ActionLane lane)
    {
        var scheduler = new CombatScheduler();
        var host = new Host();
        var gcd = lane == ActionLane.Gcd ? 0 : 1_000;
        scheduler.RequestUtility(Intent(10, lane));

        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd) with { ActionsSuppressed = true }, host, null, true, false), nowMs: 100);
        Assert.False(scheduler.LastWindow.CanSubmitGcd);
        Assert.False(scheduler.LastWindow.CanSubmitOgcd);
        Assert.Equal(0, host.Requests);

        WithFrame(frame => scheduler.ExecuteFrame(frame, State(200, gcd), host, null, true, true), nowMs: 200);
        Assert.Equal(0, host.Requests);

        WithFrame(frame => scheduler.ExecuteFrame(frame, State(300, gcd), host, null, true, false), nowMs: 300);
        Assert.Equal(1, host.Requests);
    }
}
