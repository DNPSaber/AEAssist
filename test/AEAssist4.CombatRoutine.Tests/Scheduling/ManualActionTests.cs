using System.Numerics;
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
        Assert.Equal(ExecutionOrigin.HostManual, attempt.Origin);
        var historyEntry = Assert.Single(scheduler.TimelineHistory.Entries.ToArray());
        Assert.Equal(ExecutionOrigin.HostManual, historyEntry.Origin);
        Assert.True(historyEntry.IsManualOrHotkey);
        Assert.Equal(0L, scheduler.LastWindow.ObservedAnimationLockMs);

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

    // GCD 车道采用最新输入覆写（Latest-Wins），避免旧 GCD 按 FIFO 抢发；同时保留 oGCD 车道按键。
    [Fact]
    public void ManualGcdPressUsesLatestWinsReplacementWithoutClearingOgcd()
    {
        var scheduler = new CombatScheduler(diagnosticsEnabled: true, actions: null, serverActionEffectAvailable: false);
        var harness = new HeadlessCombatHarness();
        var host = new ManualHost();
        using var rotation = new PlanRotation([]);

        Execute(harness, scheduler, host, rotation, 100, 1_300);
        Assert.True(scheduler.TryQueueManualAction(Press(7480, isGcd: true, target: 7) with { PressedAtMs = 110 }));
        Assert.True(scheduler.TryQueueManualAction(Press(7499, isGcd: false, target: 1) with { PressedAtMs = 120 }));
        Assert.True(scheduler.TryQueueManualAction(Press(7481, isGcd: true, target: 7) with { PressedAtMs = 130 }));

        Execute(harness, scheduler, host, rotation, 200, 1_100);
        Execute(harness, scheduler, host, rotation, 900, 400);

        Assert.Equal(new[] { 7499u, 7481u }, host.Requests.Select(request => request.Id));
    }

    // 刚提交后的 300ms 残余连按直接丢弃，防止下一发 GCD 误重放；超过宽限期的有意重按正常执行。
    [Fact]
    public void ManualTrailingMashWithinWindowIsDroppedWhileIntentionalRepressLaterExecutes()
    {
        var scheduler = new CombatScheduler(diagnosticsEnabled: true, actions: null, serverActionEffectAvailable: false);
        var harness = new HeadlessCombatHarness();
        var host = new ManualHost();
        using var rotation = new PlanRotation([]);

        Execute(harness, scheduler, host, rotation, 100, 400);
        Assert.True(scheduler.TryQueueManualAction(Press(7480, isGcd: true, target: 7) with { PressedAtMs = 110 }));
        Execute(harness, scheduler, host, rotation, 150, 350);
        Assert.Equal(new[] { 7480u }, host.Requests.Select(request => request.Id));

        // 150ms 后残余连按（PressedAtMs = 300 <= 150 + 300）：下一周期不得再次打出。
        Assert.True(scheduler.TryQueueManualAction(Press(7480, isGcd: true, target: 7) with { PressedAtMs = 300 }));
        Execute(harness, scheduler, host, rotation, 2_200, 350, cycle: 2);
        Assert.Single(host.Requests);

        // 超过 300ms 宽限期的有意重按（PressedAtMs = 2_100 > 150 + 300）：下一周期正常打出。
        Assert.True(scheduler.TryQueueManualAction(Press(7480, isGcd: true, target: 7) with { PressedAtMs = 2_100 }));
        Execute(harness, scheduler, host, rotation, 4_300, 350, cycle: 3);
        Assert.Equal(new[] { 7480u, 7480u }, host.Requests.Select(request => request.Id));
    }

    // 排队期间技能变换后回退为不可用基础占位技能（如天道雪月花 36966 -> 居合术 7867）时，立即丢弃而非锁死 GCD 车道 3 秒。
    [Fact]
    public void TransformedManualActionThatRevertsToUnavailableBaseDropsImmediatelyWithoutFreezingGcdLane()
    {
        const uint baseIaijutsuId = 7867u;
        const uint tendoSetsugekkaId = 36966u;
        const uint acrFillerId = 7477u;

        var actions = new RevertedTransformActionStub { ResolvedId = baseIaijutsuId };
        var scheduler = new CombatScheduler(diagnosticsEnabled: true, actions: actions, serverActionEffectAvailable: false);
        var harness = new HeadlessCombatHarness();
        var host = new ManualHost { ManualError = ErrorCode.ActionUnavailable };
        var acrIntent = Intent(acrFillerId, ActionLane.Gcd);
        using var rotation = new ScriptedRotation([new("gcd", ResolverLane.Gcd)], [ResolverResult.Execute(acrIntent)]);

        Execute(harness, scheduler, host, rotation, 100, 1_200);
        Assert.True(scheduler.TryQueueManualAction(new ManualActionPress(
            baseIaijutsuId, tendoSetsugekkaId, IsGcd: true,
            ResolvedActionTarget.ForObjectId(7) with { FrozenDataId = 1 },
            PlayerId: 1, TerritoryId: 1, Job: JobId.Bard, PressedAtMs: 120)));

        // GCD 排队窗打开时 CheckActionChange(7867) 已回退为 7867 且校验返回 ActionUnavailable：
        // 必须当帧丢弃过时手动按键，绝不置 holdGcdLane 阻塞 ACR GCD。
        Execute(harness, scheduler, host, rotation, 900, 350);
        Assert.Equal(acrFillerId, Assert.Single(host.Requests).Id);
    }

    private sealed class RevertedTransformActionStub : AEAssist4.Framework.MemApi.IMemApiAction
    {
        public uint ResolvedId { get; set; }
        public float AnimationLock => 0f;
        public uint? SkillSpeed => null;
        public uint? SpellSpeed => null;
        public uint? CriticalHit => null;
        public uint? DirectHit => null;
        public uint? Determination => null;
        public bool IsUnlocked(uint spellId) => true;
        public bool IsReady(uint spellId) => false;
        public bool AreUseConditionsMet(uint spellId, bool targetSelf = false) => false;
        public bool IsLevelEnough(uint spellId) => true;
        public bool IsActionOffCooldown(uint spellId) => false;
        public bool IsResourceSufficient(uint spellId) => true;
        public float GetGCDDurationMs() => 2_500f;
        public float GetRemainingGCDMs() => 0f;
        public float GetCooldownMs(uint spellId) => 0f;
        public float GetNextChargeMs(uint spellId) => 0f;
        public TimeSpan GetRecastTime(uint spellId) => TimeSpan.FromMilliseconds(2_500);
        public uint CurrentCharges(uint spellId) => 0u;
        public int MaxCharges(uint spellId) => 1;
        public uint CheckActionChange(uint spellId) => ResolvedId;
        public AEAssist4.Framework.MemApi.ActionRangeCheck CheckActionRange(uint spellId, ResolvedActionTarget frozenTarget) => AEAssist4.Framework.MemApi.ActionRangeCheck.Ok;
        public float GetActionRange(uint spellId) => 20f;
        public ushort? RecastGroup(uint spellId) => 57;
        public bool? IsGcdAction(uint spellId) => true;
        public uint CurrentCastingActionId() => 0u;
        public long GetCastTimeMs(uint spellId) => 0L;
        public AEAssist4.Framework.MemApi.ItemStateRead ReadItemState(uint itemId) => default;
        public AEAssist4.Framework.MemApi.ActionSequenceRead ReadActionSequence() => default;
        public AEAssist4.Framework.MemApi.ActionUseResult TryUseAction(uint actionId, AEAssist4.Framework.MemApi.NativeActionKind actionKind, ResolvedActionTarget target) => AEAssist4.Framework.MemApi.ActionUseResult.Success;
    }

    [Theory]
    [InlineData(true, 23u, false, PlanState.Active, 1)]
    [InlineData(false, 23u, false, PlanState.Active, 1)]
    [InlineData(true, 24u, false, PlanState.Completed, 0)]
    [InlineData(false, 24u, false, PlanState.Active, 0)]
    [InlineData(true, 23u, true, PlanState.Active, 0)]
    [InlineData(false, 23u, true, PlanState.Active, 0)]
    public void ManualConfirmationAdvancesOnlyTheMatchingOpenerAction(
        bool gcd, uint manualId, bool rejected, PlanState expected, int stepIndex)
    {
        var scheduler = new CombatScheduler();
        var harness = new HeadlessCombatHarness();
        var host = new ManualHost();
        using var rotation = RegisterManualOpener(scheduler, harness, gcd);
        Execute(harness, scheduler, host, rotation, 100, 1_500);
        Assert.Equal(PlanState.Active, scheduler.PlanState);
        Assert.True(scheduler.TryQueueManualAction(Press(manualId, gcd, 1)));
        Execute(harness, scheduler, host, rotation, 200, gcd ? 100 : 1_400);
        Assert.Equal(manualId, Assert.Single(host.Requests).Id);
        Assert.Equal(0, scheduler.ActivePlanSnapshot!.Value.StepIndex);

        harness.Events.Add(new CombatEvent(CombatEventKind.ActionEffect, 1, manualId, 250, 1, 1, 1,
            rejected ? ErrorCode.RequestNotAccepted : ErrorCode.None));
        Execute(harness, scheduler, host, rotation, 300, 1_300, animationLock: 400);
        Assert.Equal(rejected ? ActionAttemptState.Rejected : ActionAttemptState.Confirmed, Assert.Single(scheduler.Attempts).State);
        Assert.Equal(expected, scheduler.PlanState);
        Assert.Equal(stepIndex, scheduler.ActivePlanSnapshot!.Value.StepIndex);
        Assert.Equal(!gcd && !rejected ? 1 : 0, scheduler.LastWindow.ConfirmedWeaveCount);
        Assert.Single(host.Requests);
    }

    [Theory]
    [InlineData(23u, 300, 600, 2_500, true)]
    [InlineData(23u, 300, 2_800, 2_500, true)]
    [InlineData(23u, 300, 2_801, 2_500, false)]
    [InlineData(24u, 300, 2_801, 2_500, false)]
    [InlineData(23u, 300, 1_801, 1_500, false)]
    [InlineData(23u, 3_100, 3_300, 2_500, true)]
    [InlineData(23u, 3_201, 5_701, 2_500, false)]
    public void ResumingOpenerOnlyConsumesARecentManualGcdConfirmedWithinItsAttempt(
        uint manualId, long confirmedAt, long resumedAt, int duration, bool alreadyDone)
    {
        var scheduler = new CombatScheduler();
        var harness = new HeadlessCombatHarness();
        var host = new ManualHost();
        using var rotation = RegisterManualOpener(scheduler, harness, gcd: true);
        Execute(harness, scheduler, host, rotation, 100, 1_500, duration: duration);
        Assert.True(scheduler.TryQueueManualAction(Press(manualId, true, 1)));
        Execute(harness, scheduler, host, rotation, 200, 100, duration: duration);
        Assert.Equal(manualId, Assert.Single(host.Requests).Id);

        // Settlement continues while paused, but the opener cannot act until it resumes.
        harness.Events.Add(new CombatEvent(CombatEventKind.ActionEffect, 1, manualId, confirmedAt, 1, 1, 1));
        Execute(harness, scheduler, host, rotation, confirmedAt, duration, cycle: 2, paused: true, duration: duration);
        Assert.Equal(ActionAttemptState.Confirmed, Assert.Single(scheduler.Attempts).State);
        Assert.Equal(0, scheduler.ActivePlanSnapshot!.Value.StepIndex);
        harness.Events.Clear();

        var remaining = Math.Max(0, duration - (resumedAt - confirmedAt));
        Execute(harness, scheduler, host, rotation, resumedAt, remaining, animationLock: 50, cycle: 2, duration: duration);
        Assert.Equal(PlanState.Active, scheduler.PlanState);
        Assert.Equal(alreadyDone ? 1 : 0, scheduler.ActivePlanSnapshot!.Value.StepIndex);

        Execute(harness, scheduler, host, rotation, resumedAt + 100, Math.Max(0, remaining - 100), cycle: 2, duration: duration);
        if (alreadyDone)
        {
            Assert.Single(host.Requests);
            Assert.Equal(1, scheduler.ActivePlanSnapshot!.Value.StepIndex);
        }
        else
        {
            Assert.Collection(host.Requests,
                request => Assert.Equal(manualId, request.Id),
                request => Assert.Equal(23u, request.Id));
            Assert.Equal(ActionAttemptState.Submitted, scheduler.Attempts[1].State);
        }
    }

    [Theory]
    [InlineData(250)]
    [InlineData(350)]
    public void ManualReceiptCannotAdvanceAnotherStepAfterTheRotationSkipsItsOwnStep(long effectAt)
    {
        var scheduler = new CombatScheduler();
        var harness = new HeadlessCombatHarness();
        var host = new ManualHost();
        using var rotation = RegisterManualOpener(scheduler, harness, gcd: true, skipFirst: true);
        Execute(harness, scheduler, host, rotation, 100, 1_500);
        Assert.True(scheduler.TryQueueManualAction(Press(23, true, 1)));
        Execute(harness, scheduler, host, rotation, 200, 100);
        Assert.Equal(23u, Assert.Single(host.Requests).Id);

        var effect = new CombatEvent(CombatEventKind.ActionEffect, 1, 23, effectAt, 1, 1, 1, ErrorCode.None);
        if (effectAt < 300)
            harness.Events.Add(effect);
        Execute(harness, scheduler, host, rotation, 300, 1_300, animationLock: 400);
        Assert.Equal(1, scheduler.ActivePlanSnapshot!.Value.StepIndex);
        if (effectAt > 300)
            harness.Events.Add(effect);
        Execute(harness, scheduler, host, rotation, 400, 1_200, animationLock: 300);

        Assert.Equal(ActionAttemptState.Confirmed, Assert.Single(scheduler.Attempts).State);
        Assert.Equal(PlanState.Active, scheduler.PlanState);
        Assert.Equal(1, scheduler.ActivePlanSnapshot!.Value.StepIndex);
        Assert.Single(host.Requests);
    }

    [Theory]
    [InlineData(ActionTargetKind.Location, true)]
    [InlineData(ActionTargetKind.Location, false)]
    [InlineData(ActionTargetKind.PartySlot, true)]
    [InlineData(ActionTargetKind.PartySlot, false)]
    [InlineData(ActionTargetKind.LastSelectedPartyMember, true)]
    [InlineData(ActionTargetKind.LastSelectedPartyMember, false)]
    public void ManualRecoveryRequiresTheSameResolvedTarget(ActionTargetKind kind, bool sameTarget)
    {
        var target = kind switch
        {
            ActionTargetKind.Location => ActionTarget.ForLocation(Vector3.UnitX),
            ActionTargetKind.PartySlot => ActionTarget.ForPartySlot(2),
            _ => ActionTarget.LastSelectedPartyMember
        };
        var frame = default(CombatFrame) with
        {
            Party = new[] { new PartyMemberSnapshot(2, 20, JobId.Paladin, 100, 100, 100, 100, 100, false) },
            Entities = new[] { new EntitySnapshot(20, 1, CombatEntityCategory.PartyMember, Vector3.UnitX,
                0.5f, 0f, false, false, null, null, true, false, false, true, 100, 100, 0, 0, null) },
            TargetMemory = new(null, new TargetMemoryEntry(20, CombatEntityCategory.PartyMember, 0, 0, 0), null)
        };
        var intent = Intent(23, ActionLane.Gcd) with { Target = target };
        var plan = new ActivePlan(PlanDefinition.Create("test", PlanKind.Opener, PlanActivationPolicy.CombatStart)
            .WithSteps([new("first"), new("follow")])
            .WithCallback((_, _) => PlanStepResult.Execute(intent)), new ActivationId(1));
        var location = kind == ActionTargetKind.Location;
        var manual = new ActionAttempt(new(1, 1), 1, intent.ActionKey, intent.Kind, 23, ActionLane.Gcd,
            location ? null : sameTarget ? 20UL : 21UL, 0, 1_000, ActionAttemptState.Confirmed)
        {
            TargetLocationYalms = location ? sameTarget ? Vector3.UnitX * 1.005f : Vector3.UnitY : null
        };
        plan.ManualSubmitted(manual.Id, manual.Lane);
        plan.ManualSettled(in manual, manual.State, 0);
        var result = PlanStepResult.Execute(intent);
        Assert.True(plan.RecoverManualStep(in frame, in result, new ActionCatalog([])));
        Assert.Equal(sameTarget ? PlanState.Active : PlanState.Completed, plan.State);
        if (sameTarget)
            Assert.Equal(1, plan.StepIndex);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false, 1_300)]
    [InlineData(false, false, 1_300)]
    public void ManualActionCanConsumeTheFirstAvailableFrameOfAnOpenerStep(bool gcd, bool changesAfterConfirmation, long confirmed = 300)
    {
        var scheduler = new CombatScheduler();
        var harness = new HeadlessCombatHarness();
        var host = new ManualHost();
        using var rotation = RegisterManualOpener(scheduler, harness, gcd);
        var lane = gcd ? ActionLane.Gcd : ActionLane.Ogcd;
        rotation.Decide = (frame, step) => (frame.Header.SampledAtMs, step.StepKey) switch
        {
            (200, "first") => PlanStepResult.Execute(Intent(23, lane)),
            (300, "first") when changesAfterConfirmation => PlanStepResult.Execute(Intent(24, lane)),
            _ => PlanStepResult.Wait
        };
        Execute(harness, scheduler, host, rotation, 100, 1_500);
        Assert.True(scheduler.TryQueueManualAction(Press(23, gcd, 1)));
        Execute(harness, scheduler, host, rotation, 200, gcd ? 100 : 1_400);
        Assert.Equal(23u, Assert.Single(host.Requests).Id);
        harness.Events.Add(new CombatEvent(CombatEventKind.ActionEffect, 1, 23, confirmed - 50, 1, 1, 1));
        Execute(harness, scheduler, host, rotation, confirmed, 1_300);
        Assert.Equal(PlanState.Active, scheduler.PlanState);
        Assert.Equal(1, scheduler.ActivePlanSnapshot!.Value.StepIndex);
        Assert.Single(host.Requests);
    }

    [Fact]
    public void ManualWeaveOnTheGcdConfirmationFrameBelongsToTheNextStep()
    {
        var scheduler = new CombatScheduler();
        var harness = new HeadlessCombatHarness();
        var host = new ManualHost();
        using var rotation = RegisterManualOpener(scheduler, harness, true);
        rotation.Decide = (frame, step) => (frame.Header.SampledAtMs, step.StepKey) switch
        {
            (200, "first") => PlanStepResult.Execute(Intent(23, ActionLane.Gcd)),
            (900, "follow") => PlanStepResult.Execute(Intent(24, ActionLane.Ogcd)),
            _ => PlanStepResult.Wait
        };
        Execute(harness, scheduler, host, rotation, 100, 1_500);
        Assert.True(scheduler.TryQueueManualAction(Press(23, true, 1)));
        Execute(harness, scheduler, host, rotation, 200, 100);
        harness.Events.Add(new CombatEvent(CombatEventKind.ActionEffect, 1, 23, 250, 1, 1, 1));
        Assert.True(scheduler.TryQueueManualAction(Press(24, false, 1) with { PressedAtMs = 850 }));
        Execute(harness, scheduler, host, rotation, 900, 1_500, cycle: 2);
        Assert.Equal(new uint[] { 23, 24 }, host.Requests.Select(r => r.Id));
        Assert.Equal(PlanState.Active, scheduler.PlanState);
        Assert.Equal(1, scheduler.ActivePlanSnapshot!.Value.StepIndex);
        harness.Events.Add(new CombatEvent(CombatEventKind.ActionEffect, 1, 24, 980, 1, 2, 1));
        Execute(harness, scheduler, host, rotation, 1_000, 1_400, cycle: 2);
        Assert.Equal(ActionAttemptState.Confirmed, scheduler.Attempts[^1].State);
        Assert.Equal(PlanState.Completed, scheduler.PlanState);
        Assert.Equal(2, host.Requests.Count);
    }

    [Fact]
    public void RepeatingTheQueuedOpenerGcdDoesNotCancelItsOriginalAttempt()
    {
        var scheduler = new CombatScheduler();
        var harness = new HeadlessCombatHarness();
        var host = new ManualHost();
        using var rotation = RegisterManualOpener(scheduler, harness, true);
        Execute(harness, scheduler, host, rotation, 300, 450);
        var original = Assert.Single(scheduler.Attempts);
        Assert.Equal(23u, original.ActualId);
        Assert.True(scheduler.TryQueueManualAction(Press(23, true, original.TargetObjectId!.Value) with { PressedAtMs = 500 }));
        Execute(harness, scheduler, host, rotation, 600, 150);
        Assert.Equal(original.Id, Assert.Single(scheduler.Attempts).Id);
        Assert.Equal(ActionAttemptState.Submitted, scheduler.Attempts[0].State);
        Assert.Single(host.Requests);

        harness.Events.Add(new CombatEvent(CombatEventKind.ActionEffect, 1, 23, 780, 1, 1, original.TargetObjectId));
        Execute(harness, scheduler, host, rotation, 800, 2_400, cycle: 2);
        Assert.Equal(ActionAttemptState.Confirmed, Assert.Single(scheduler.Attempts).State);
        Assert.Equal(PlanState.Active, scheduler.PlanState);
        Assert.Equal(1, scheduler.ActivePlanSnapshot!.Value.StepIndex);
        Assert.Single(host.Requests);
    }

    [Theory]
    [InlineData(24u, true, false, PlanState.Completed, 0)]
    [InlineData(24u, true, true, PlanState.Active, 0)]
    [InlineData(24u, false, false, PlanState.Active, 0)]
    public void ReplacingAnOpenerQueueWaitsForActualManualConfirmation(
        uint actionId, bool accepted, bool rejected, PlanState state, int step)
    {
        var scheduler = new CombatScheduler();
        var harness = new HeadlessCombatHarness();
        var host = new ManualHost();
        using var rotation = RegisterManualOpener(scheduler, harness, true);
        Execute(harness, scheduler, host, rotation, 300, 450);
        Assert.Equal(23u, Assert.Single(scheduler.Attempts).ActualId);
        Assert.True(scheduler.TryQueueManualAction(Press(actionId, true, 1) with { PressedAtMs = 500 }));
        host.Accept = accepted;
        Execute(harness, scheduler, host, rotation, 600, 150);
        Assert.Equal(new uint[] { 23, actionId }, host.Requests.Select(r => r.Id));
        Assert.Equal(ActionAttemptState.Cancelled, scheduler.Attempts[0].State);
        Assert.Equal(PlanState.Active, scheduler.PlanState);
        Assert.Equal(0, scheduler.ActivePlanSnapshot!.Value.StepIndex);
        if (accepted)
        {
            harness.Events.Add(new CombatEvent(CombatEventKind.ActionEffect, 1, actionId, 780, 1, 1, 1,
                rejected ? ErrorCode.RequestNotAccepted : ErrorCode.None));
            Execute(harness, scheduler, host, rotation, 800, 2_400, cycle: 2);
        }
        Assert.Equal(state, scheduler.PlanState);
        Assert.Equal(step, scheduler.ActivePlanSnapshot!.Value.StepIndex);
        Assert.Equal(PlanAbortReason.None, scheduler.PlanAbortReason);
    }

    private static ManualPlanRotation RegisterManualOpener(CombatScheduler scheduler, HeadlessCombatHarness harness,
        bool gcd, bool skipFirst = false)
    {
        var planAction = Intent(23, gcd ? ActionLane.Gcd : ActionLane.Ogcd);
        harness.ConfigureActions([
            new ActionSamplerEntry(planAction.ActionKey, 23, (byte)planAction.Kind, (byte)ActionTargetCompatibility.Self, false),
            new ActionSamplerEntry(Intent(24).ActionKey, 24, (byte)ActionKind.Ogcd, (byte)ActionTargetCompatibility.Self, false)
        ]);
        scheduler.RegisterPlans([PlanDefinition.Create("opener", PlanKind.Opener, PlanActivationPolicy.CombatStart)
            .WithoutResolverFallback()
            .WithSteps([new("first"), new("follow")])
            .WithCallback((_, _) => PlanStepResult.Execute(planAction))]);
        return new ManualPlanRotation(planAction, skipFirst);
    }

    private sealed class ManualPlanRotation : TestRotation
    {
        private readonly ActionIntent _intent;

        private readonly bool _skipFirst;

        public ManualPlanRotation(ActionIntent intent, bool skipFirst) : base(intent)
        {
            _intent = intent;
            _skipFirst = skipFirst;
        }

        public Func<ICombatFrame, PlanInvocation, PlanStepResult>? Decide { get; set; }

        public override PlanStepResult AdvancePlan(ICombatFrame frame, long epoch, PlanInvocation invocation)
        {
            if (Decide is not null)
                return Decide(frame, invocation);
            if (frame.Header.SampledAtMs < 250 || invocation.StepKey != "first")
                return PlanStepResult.Wait;
            return _skipFirst ? PlanStepResult.Skip : PlanStepResult.Execute(_intent);
        }
    }

    private static ManualActionPress Press(uint id, bool isGcd, ulong target)
        => new(id, id, isGcd, ResolvedActionTarget.ForObjectId(target) with { FrozenDataId = 1 },
            PlayerId: 1, TerritoryId: 1, Job: JobId.Bard, PressedAtMs: 100);

    private static void Execute(HeadlessCombatHarness harness, CombatScheduler scheduler, ManualHost host,
        IRotationCallbackHost rotation, long now, float gcd, float animationLock = 0, long cycle = 1, bool paused = false, float duration = 2_500)
    {
        harness.NowMs = now;
        Assert.True(harness.Publish(frame => scheduler.ExecuteFrame(frame,
            State(now, gcd, animationLock, duration: duration, cycle: cycle) with { ActorId = 1, ManualActionsEnabled = true },
            host, rotation, enabled: true, paused)));
    }

    // 记录正式提交收到的动作和目标，并模拟按键等待期间实时可用性发生变化。
    private sealed class ManualHost : IActionExecutionHost, IManualActionExecutionHost
    {
        private readonly Host _host = new();
        public List<(uint Id, ResolvedActionTarget Target)> Requests { get; } = [];
        public ErrorCode ManualError { get; set; }
        public bool Accept { get; set; } = true;
        public FrozenSubmission Freeze(ActionIntent intent, CombatFrame frame) => _host.Freeze(intent, frame);
        public ErrorCode ValidateLive(ActionIntent intent, uint actualId, ResolvedActionTarget target) => ErrorCode.None;
        public ErrorCode ValidateManualAction(ActionIntent intent, uint actualId, ResolvedActionTarget target) => ManualError;
        public bool Request(ActionIntent intent, uint actualId, ResolvedActionTarget target)
        {
            Requests.Add((actualId, target));
            return Accept;
        }
    }
}
