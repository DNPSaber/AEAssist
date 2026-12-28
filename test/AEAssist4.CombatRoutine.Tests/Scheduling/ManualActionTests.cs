using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using Xunit;
using ManualActionPress = AEAssist4.Framework.MemApi.ManualActionPress;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;
using static AEAssist4.CombatRoutine.Tests.SchedulerScaffold;

namespace AEAssist4.CombatRoutine.Tests;

// 经正式帧管线验证热栏按键与 ACR 共用窗口、提交和作用域。
public sealed class ManualActionTests
{
    [Theory]
    [InlineData(94u, true)]
    [InlineData(16010u, true)]
    [InlineData(24401u, true)]
    [InlineData(24402u, true)]
    [InlineData(34684u, true)]
    [InlineData(37008u, true)]
    [InlineData(24u, false)]
    [InlineData(96u, false)]
    [InlineData(25777u, false)]
    public void OnlyWhitelistedMovementActionsCanClipGcd(uint actionId, bool expected)
        => Assert.Equal(expected, ManualActionQueue.IsClipGcdMovementAction(actionId));

    [Fact]
    public void MovementActionCatalogTracksWhiteMageAetherialShift()
    {
        Assert.True(MovementActionCatalog.TryGet(37008, out var spec));
        Assert.Equal(JobId.WhiteMage, spec.Job);
        Assert.Equal(MovementActionKind.FixedDash, spec.Kind);
        Assert.Equal(15f, spec.RangeYalms);
        Assert.False(spec.Backwards);
        Assert.True(spec.AllowManualClipGcd);
        Assert.True(MovementActionCatalog.TryGetDefaultFixedDash(JobId.WhiteMage, out var range, out var backwards));
        Assert.Equal(15f, range);
        Assert.False(backwards);
        Assert.Contains(MovementActionCatalog.ForJob(JobId.WhiteMage).ToArray(),
            x => x.ActionId == 37008 && x.AllowManualClipGcd);
        Assert.True(MovementActionCatalog.TryGet(24403, out var hellsGate));
        Assert.False(hellsGate.AllowManualClipGcd);
    }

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
    [InlineData(141u, 1_990)]
    [InlineData(142u, 1_990)]
    [InlineData(25793u, 2_985)]
    public void ManualCastWaitsForHardRestrictionsButIgnoresAnIsolatedFloorPrediction(uint id, int castMs)
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = JobId.BlackMage, Role = JobRole.MagicDps, Level = 23 });
        world.DeclareRange([SimulatedActionSpec.Gcd(id, castMs: castMs, rangeYalms: 25)]);
        var scheduler = new CombatScheduler(diagnosticsEnabled: true, actions: world);
        var harness = new HeadlessCombatHarness();
        var host = new ManualHost();
        var automatic = Intent(id, ActionLane.Gcd);
        ActionStateSnapshot[] spells = [ItemState(automatic.ActionKey, 0) with { CastTimeMs = castMs, ResolvedId = id }];
        using var rotation = new ScriptedRotation([new("spell", ResolverLane.Gcd)], [ResolverResult.Execute(automatic)]);

        Run(100);
        Assert.Empty(host.Requests);
        var press = Press(id, true, 7) with { Job = JobId.BlackMage };
        Assert.True(scheduler.TryQueueManualAction(press));
        Run(150, suppressed: true);
        Run(180);
        Assert.Empty(host.Requests);

        Assert.True(scheduler.TryQueueManualAction(press with { PressedAtMs = 180 }));
        Run(200, terrainOnly: false);
        Run(300, moving: true);
        Run(400, moving: null);
        Run(500, hold: true);
        Run(600, forceCancel: true);
        Run(700, maxCastMs: 500);
        Run(800, gcd: 900);
        host.ManualError = ErrorCode.OutOfRange;
        Run(900);
        Assert.Empty(host.Requests);

        host.ManualError = ErrorCode.None;
        Run(1_000);
        Assert.Equal(id, Assert.Single(host.Requests).Id);
        Assert.Equal("manual-hotbar", Assert.Single(scheduler.Attempts).Source);

        void Run(long now, bool terrainOnly = true, bool? moving = false, bool hold = false,
            bool forceCancel = false, bool suppressed = false, float gcd = 0, long maxCastMs = 0)
        {
            harness.NowMs = now;
            Assert.True(harness.Publish(frame => scheduler.ExecuteFrame(
                frame with { Player = frame.Player with { JobId = JobId.BlackMage, IsMoving = moving }, ActionStates = spells },
                State(now, gcd) with
                {
                    ActorId = 1, ManualActionsEnabled = true, MaxCastTimeMs = maxCastMs,
                    IsTerrainOnlyCastLimit = terrainOnly, HoldCasts = hold,
                    ForceCancelCast = forceCancel, ActionsSuppressed = suppressed
                },
                host, rotation, enabled: true, paused: false)));
        }
    }

    [Fact]
    public void ManualFloorOverridePreservesPositionLocksAndRespectsExternalCapAndMovement()
    {
        var frame = new CombatFrame { Player = new PlayerSnapshot { IsMoving = false } };
        var terrainState = State(100) with { IsTerrainOnlyCastLimit = true };

        var legacyGate = new CastSubmissionGate(false, 0L, slackToDeadlineSec: 0f);
        var legacyManual = legacyGate.ForManualHotbar(frame, terrainState);
        Assert.True(legacyManual.Blocks(ActionKind.Ogcd, 0, new("jump"), 92u));
        Assert.False(legacyManual.Blocks(ActionKind.Gcd, 1_990, new("blizzard"), 142u));

        // B08 未知地面同时置 MaxStationaryMs = 0L：站稳手动热栏应放行，但外部硬上限与实测移动仍须拦截。
        var stationaryGate = new CastSubmissionGate(false, 0L, maxStationaryMs: 0L);
        var stationaryManual = stationaryGate.ForManualHotbar(frame, terrainState);
        Assert.False(stationaryManual.Blocks(ActionKind.Gcd, 1_990, new("blizzard"), 142u));

        var externalCapGate = new CastSubmissionGate(false, 0L, maxStationaryMs: 0L, externalHardCapMs: 500L);
        var externalCapManual = externalCapGate.ForManualHotbar(frame, terrainState);
        Assert.True(externalCapManual.Blocks(ActionKind.Gcd, 1_990, new("blizzard"), 142u));

        var movingGate = new CastSubmissionGate(false, 0L, maxStationaryMs: 0L, measuredMoving: true);
        var movingManual = movingGate.ForManualHotbar(frame, terrainState);
        Assert.True(movingManual.Blocks(ActionKind.Gcd, 1_990, new("blizzard"), 142u));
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

    // GCD 只剩 300ms，常规窗口已经放不下能力技。
    [Theory]
    [InlineData(94u)]
    [InlineData(16010u)]
    [InlineData(24401u)]
    [InlineData(24402u)]
    [InlineData(34684u)]
    [InlineData(37008u)]
    public void MovementClipGcdReleasesWhitelistedDashWithoutWeaveWindow(uint id)
    {
        var settings = new CombatRoutineSettings { IsEnabled = true, QueueManualActions = true, ClipGcdOnManualMovement = true };
        var scheduler = new CombatScheduler(settings, null);
        var harness = new HeadlessCombatHarness();
        var host = new ManualHost();
        using var rotation = new PlanRotation([]);

        Execute(harness, scheduler, host, rotation, 100, 300);
        scheduler.TryQueueManualAction(Press(id, isGcd: false, target: 7));
        Execute(harness, scheduler, host, rotation, 120, 300);

        Assert.Equal(id, Assert.Single(host.Requests).Id);
    }

    // 关闭开关或不在白名单中的按键仍会留在队列，等待下一次插入窗口。
    [Theory]
    [InlineData(16010u, false)]
    [InlineData(24u, true)]
    public void MovementClipGcdRespectsSwitchAndWhitelist(uint id, bool enabled)
    {
        var settings = new CombatRoutineSettings { IsEnabled = true, QueueManualActions = true, ClipGcdOnManualMovement = enabled };
        var scheduler = new CombatScheduler(settings, null);
        var harness = new HeadlessCombatHarness();
        var host = new ManualHost();
        using var rotation = new PlanRotation([]);

        Execute(harness, scheduler, host, rotation, 100, 300);
        scheduler.TryQueueManualAction(Press(id, isGcd: false, target: 7));
        Execute(harness, scheduler, host, rotation, 120, 300);
        Assert.Empty(host.Requests);

        Execute(harness, scheduler, host, rotation, 200, 2400, cycle: 2);
        Assert.Equal(id, Assert.Single(host.Requests).Id);
    }

    // 保持帧间隔短，避免计划步骤因墙钟预算耗尽而提前结束。
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MovementClipGcdReleasesDashWhilePlanClosesCycle(bool enabled)
    {
        var settings = new CombatRoutineSettings { IsEnabled = true, QueueManualActions = true, ClipGcdOnManualMovement = enabled };
        var scheduler = new CombatScheduler(settings, null);
        var harness = new HeadlessCombatHarness();
        var host = new ManualHost();
        using var rotation = new ScriptedPlanRotation([PlanStepResult.Execute(Intent(10) with { HoldGcdCycle = true })]);
        RegisterPlan(scheduler, "opener", "start");
        Assert.Equal(PlanRequestResult.Accepted, scheduler.RequestPlan(new("opener", "test")));

        Execute(harness, scheduler, host, rotation, 200, 2000);
        Assert.True(scheduler.LastWindow.ClosedForCycle);
        Assert.Empty(host.Requests);

        scheduler.TryQueueManualAction(Press(16010, false, 7));
        Execute(harness, scheduler, host, rotation, 220, 1900);
        if (!enabled)
        {
            Assert.Empty(host.Requests);
            Execute(harness, scheduler, host, rotation, 240, 2400, cycle: 2);
        }

        Assert.Equal(16010u, Assert.Single(host.Requests).Id);
    }

    // 不发送 ActionEffect，让上一条请求保持在等待服务器确认的状态。
    [Fact]
    public void MovementClipGcdBypassesServerAckBarrier()
    {
        var settings = new CombatRoutineSettings { IsEnabled = true, QueueManualActions = true, ClipGcdOnManualMovement = true };
        var scheduler = new CombatScheduler(settings, null);
        var harness = new HeadlessCombatHarness();
        var host = new ManualHost();
        using var rotation = new TestRotation(Intent(25));

        Execute(harness, scheduler, host, rotation, 100, 2000);
        Assert.Equal(25u, Assert.Single(host.Requests).Id);

        scheduler.TryQueueManualAction(Press(16010, false, 7));
        Execute(harness, scheduler, host, rotation, 120, 1900);
        Assert.True(scheduler.LastWindow.ServerAckPending);
        Assert.Equal(2, host.Requests.Count);
        Assert.Equal(16010u, host.Requests[^1].Id);
    }

    // 卡 GCD 只放宽排程门：预拉、动画锁、停手、读条与 GCD lane 仍按原规则拦截。
    [Fact]
    public void MovementClipGcdKeepsExecutionGuards()
    {
        var scheduler = new CombatScheduler();
        var state = State(100, gcd: 300);
        var window = scheduler.CalculateWindow(state);
        var intent = new ActionIntent(new("host.manual.16010"), ActionKind.Ogcd, ActionLane.Ogcd,
            ActionTarget.ForObjectId(7), Weave: WeaveTiming.Asap, Source: ManualActionQueue.Source);
        Assert.True(ManualActionQueue.Allows(intent, window, state, clipGcd: true));

        Assert.False(ManualActionQueue.Allows(intent, scheduler.CalculateWindow(state, prePullOpenMs: 1_000), state, clipGcd: true));
        Assert.False(ManualActionQueue.Allows(intent, window, state with { AnimationLockMs = 100 }, clipGcd: true));
        Assert.False(ManualActionQueue.Allows(intent, window, state with { IsCasting = true }, clipGcd: true));
        Assert.False(ManualActionQueue.Allows(intent, window, state with { ActionsSuppressed = true }, clipGcd: true));

        var closed = window with { ClosedForCycle = true, OgcdQueueOpen = false };
        Assert.True(ManualActionQueue.Allows(intent, closed, state, clipGcd: true));
        Assert.False(ManualActionQueue.Allows(intent, closed, state with { IsCasting = true }, clipGcd: true));
        Assert.False(ManualActionQueue.Allows(intent, closed, state with { ActionsSuppressed = true }, clipGcd: true));
        Assert.False(ManualActionQueue.Allows(intent, closed with { AnimationLockRemainingMs = 100 }, state, clipGcd: true));
        Assert.False(ManualActionQueue.Allows(intent, window with { OgcdQueueOpen = false }, state, clipGcd: true));

        var gcdIntent = intent with { Kind = ActionKind.Gcd, Lane = ActionLane.Gcd };
        Assert.False(ManualActionQueue.Allows(gcdIntent, window with { CanSubmitGcd = false }, state, clipGcd: true));
    }

    // 卡 GCD 不绕过实时安全校验；验证拒绝会丢弃按键，而不是继续排队重试。
    [Fact]
    public void MovementClipGcdStillHonorsValidationDenial()
    {
        var settings = new CombatRoutineSettings { IsEnabled = true, QueueManualActions = true, ClipGcdOnManualMovement = true };
        var scheduler = new CombatScheduler(settings, null);
        var harness = new HeadlessCombatHarness();
        var host = new ManualHost { ManualError = ErrorCode.CapabilityDenied };
        using var rotation = new PlanRotation([]);

        Execute(harness, scheduler, host, rotation, 100, 300);
        Assert.True(scheduler.TryQueueManualAction(Press(16010, isGcd: false, target: 7)));
        Execute(harness, scheduler, host, rotation, 120, 300);
        Assert.Empty(host.Requests);

        host.ManualError = ErrorCode.None;
        Execute(harness, scheduler, host, rotation, 200, 2400, cycle: 2);
        Assert.Empty(host.Requests);
    }

    // 在途的同一技能不会被卡 GCD 连发。
    [Fact]
    public void MovementClipGcdDoesNotResubmitPendingDash()
    {
        var settings = new CombatRoutineSettings { IsEnabled = true, QueueManualActions = true, ClipGcdOnManualMovement = true };
        var scheduler = new CombatScheduler(settings, null);
        var harness = new HeadlessCombatHarness();
        var host = new ManualHost();
        using var rotation = new PlanRotation([]);

        Execute(harness, scheduler, host, rotation, 100, 300);
        Assert.True(scheduler.TryQueueManualAction(Press(16010, isGcd: false, target: 7)));
        Execute(harness, scheduler, host, rotation, 120, 300);
        Assert.Single(host.Requests);

        Assert.True(scheduler.TryQueueManualAction(Press(16010, isGcd: false, target: 7)));
        Execute(harness, scheduler, host, rotation, 140, 300);
        Assert.Single(host.Requests);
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
