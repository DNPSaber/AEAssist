using AEAssist4.CombatRoutine.Contracts;
using Xunit;
using ManualActionPress = AEAssist4.Framework.MemApi.ManualActionPress;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;
using static AEAssist4.CombatRoutine.Tests.SchedulerScaffold;

namespace AEAssist4.CombatRoutine.Tests;

// 经正式帧管线验证热栏按键与 ACR 共用窗口、提交和作用域。
public sealed class ManualActionTests
{
    [Fact]
    public void GcdPressWaitsForTheQueueWindowAndUsesThePressedTarget()
    {
        var scheduler = new CombatScheduler();
        var harness = new HeadlessCombatHarness();
        var host = new ManualHost();
        using var rotation = new PlanRotation([]);
        Run(100, 1_500);
        Assert.True(scheduler.TryQueueManualAction(Press(23, isGcd: true, target: 7)));

        harness.CurrentTarget = new(8);
        Run(200, 700);
        Run(400, 450, animationLock: 100);
        Assert.Empty(host.Requests);
        Run(500, 350);
        Run(550, 300);

        var request = Assert.Single(host.Requests);
        Assert.Equal(23u, request.Id);
        Assert.Equal(7ul, request.Target.ObjectId);
        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(ActionLane.Gcd, attempt.Lane);
        Assert.Equal("manual-hotbar", attempt.Source);

        void Run(long now, float gcd, float animationLock = 0)
            => Execute(harness, scheduler, host, rotation, now, gcd, animationLock);
    }

    [Fact]
    public void WaitingGcdDoesNotBlockAnOgcdAndRepeatedPressesMerge()
    {
        var scheduler = new CombatScheduler(diagnosticsEnabled: true, actions: null, serverActionEffectAvailable: false);
        var harness = new HeadlessCombatHarness();
        var host = new ManualHost();
        using var rotation = new PlanRotation([]);
        Run(100, 1_300);
        Assert.True(scheduler.TryQueueManualAction(Press(23, isGcd: true, target: 7)));
        Assert.True(scheduler.TryQueueManualAction(Press(24, isGcd: false, target: 7)));
        Assert.True(scheduler.TryQueueManualAction(Press(24, isGcd: false, target: 8)));

        Run(200, 1_100);
        Run(900, 400);

        Assert.Equal(new[] { 24u, 23u }, host.Requests.Select(request => request.Id));
        Assert.Equal(8ul, host.Requests[0].Target.ObjectId);
        Assert.Equal(7ul, host.Requests[1].Target.ObjectId);

        void Run(long now, float gcd) => Execute(harness, scheduler, host, rotation, now, gcd);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OgcdPressKeepsItsPlaceWhenTheWindowIsTooLateOrTheActionIsUnavailable(bool unavailable)
    {
        var scheduler = new CombatScheduler(diagnosticsEnabled: true, actions: null, serverActionEffectAvailable: false);
        var harness = new HeadlessCombatHarness();
        var host = new ManualHost();
        using var idle = new PlanRotation([]);
        using var rotation = new TestRotation(Intent(25));
        Execute(harness, scheduler, host, idle, 100, 400);
        Assert.True(scheduler.TryQueueManualAction(Press(24, isGcd: false, target: 7)));

        host.ManualError = unavailable ? ErrorCode.ActionUnavailable : ErrorCode.None;
        Execute(harness, scheduler, host, rotation, 200, unavailable ? 1_000 : 300);
        if (unavailable)
            Assert.Equal(25u, Assert.Single(host.Requests).Id);
        else
            Assert.Empty(host.Requests);

        host.ManualError = ErrorCode.None;
        Execute(harness, scheduler, host, rotation, 700, 2_000, cycle: 2);
        Assert.Equal(24u, host.Requests[^1].Id);
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("paused")]
    [InlineData("session")]
    [InlineData("combat-ended")]
    [InlineData("target-lost")]
    public void StalePressNeverSubmitsInALaterWindow(string reason)
    {
        var scheduler = new CombatScheduler();
        var harness = new HeadlessCombatHarness();
        var host = new ManualHost();
        using var rotation = new PlanRotation([]);
        Execute(harness, scheduler, host, rotation, 100, 1_200);
        Assert.True(scheduler.TryQueueManualAction(Press(23, isGcd: true, target: 7)));

        if (reason == "session")
            harness.RuntimeSessionId++;
        if (reason == "target-lost")
            host.ManualError = ErrorCode.TargetUnavailable;
        if (reason == "combat-ended")
            harness.Encounter = harness.Encounter with { InCombat = false };
        var now = reason == "expired" ? 3_100 : 200;
        Execute(harness, scheduler, host, rotation, now, 0, paused: reason == "paused");

        host.ManualError = ErrorCode.None;
        harness.Encounter = harness.Encounter with { InCombat = true };
        Execute(harness, scheduler, host, rotation, now + 1, 0);
        Assert.Empty(host.Requests);
    }

    private static ManualActionPress Press(uint id, bool isGcd, ulong target)
        => new(id, id, isGcd, ResolvedActionTarget.ForObjectId(target) with { FrozenDataId = 1 },
            PlayerId: 1, TerritoryId: 1, Job: JobId.Bard, PressedAtMs: 100);

    private static void Execute(HeadlessCombatHarness harness, CombatScheduler scheduler, ManualHost host,
        IRotationCallbackHost rotation, long now, float gcd, float animationLock = 0, long cycle = 1, bool paused = false)
    {
        harness.NowMs = now;
        Assert.True(harness.Publish(frame => scheduler.ExecuteFrame(frame,
            State(now, gcd, animationLock, cycle: cycle) with { ActorId = 1, ManualActionsEnabled = true },
            host, rotation, enabled: true, paused)));
    }

    // 记录正式提交收到的动作和目标，并模拟按键等待期间实时可用性发生变化。
    private sealed class ManualHost : IActionExecutionHost, IManualActionExecutionHost
    {
        private readonly Host _host = new();
        public List<(uint Id, ResolvedActionTarget Target)> Requests { get; } = [];
        public ErrorCode ManualError { get; set; }
        public FrozenSubmission Freeze(ActionIntent intent, CombatFrame frame) => _host.Freeze(intent, frame);
        public ErrorCode ValidateLive(ActionIntent intent, uint actualId, ResolvedActionTarget target) => ErrorCode.None;
        public ErrorCode ValidateManualAction(ActionIntent intent, uint actualId, ResolvedActionTarget target) => ManualError;
        public bool Request(ActionIntent intent, uint actualId, ResolvedActionTarget target)
        {
            Requests.Add((actualId, target));
            return true;
        }
    }
}
