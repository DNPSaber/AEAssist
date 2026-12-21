using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using Xunit;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;
using MemApiNativeActionKind = AEAssist4.Framework.MemApi.NativeActionKind;
using MemApiResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// <see cref="SimulatedCombatWorld.EffectLandDelayMs"/> 延迟战果结算与玩家 <see cref="CombatEventKind.ActionEffect"/> 发射回归测试。
/// </summary>
public sealed class SimulatedEffectLandDelayTests
{
    [Fact]
    public void ZeroEffectLandDelaySettlesImmediatelyAndEmitsPlayerActionEffect()
    {
        var world = new SimulatedCombatWorld();
        Assert.Equal(0L, world.EffectLandDelayMs);

        const uint starterId = 1001u;
        const uint statusId = 3101u;
        world.DeclareRange([
            SimulatedActionSpec.Gcd(starterId, castMs: 0, recastMs: 2_500, rangeYalms: 25) with
            {
                ResourceCost = 400,
                ComboDurationMs = 30_000,
                AppliedStatuses = [new SimulatedAppliedStatus(statusId, 10_000, Side: SimulatedStatusSide.Self)]
            }
        ]);
        world.SetPlayer(world.Player with { CurrentMp = 10_000, MaxMp = 10_000 });
        Assert.True(world.TryReadCurrentTarget(out var currentTarget));
        Assert.NotNull(currentTarget.ObjectId);
        var targetId = currentTarget.ObjectId!.Value;
        SeedDefaultTarget(world, targetId);

        var result = world.TryUseAction(starterId, MemApiNativeActionKind.Action, MemApiResolvedActionTarget.ForObjectId(targetId));
        Assert.True(result.Succeeded, result.FailureReason);

        // 0 延迟：MP、连击立刻结算，且下一帧 CopyEvents 立即可见玩家 ActionEffect。
        Assert.Equal(9_600u, world.Player.CurrentMp);
        Assert.Equal(starterId, world.ReadCombo()?.LastActionId);

        var events = new CombatEvent[16];
        var count = world.CopyEvents(0, 100, events, out _);
        Assert.Contains(events.AsSpan(0, count).ToArray(),
            e => e.Kind == CombatEventKind.ActionEffect && e.ActorObjectId == world.Player.ObjectId && e.ActionId == starterId);
        world.OnPublished();

        // 状态仍按 StatusLandDelayMs = 300ms 落地。
        world.Advance(SimulatedCombatWorld.StatusLandDelayMs - 1);
        var statuses = new StatusSnapshot[8];
        Assert.True(world.TryCopyStatuses(statuses, out var statusCountBefore));
        Assert.Equal(0, statusCountBefore);

        world.Advance(1);
        Assert.True(world.TryCopyStatuses(statuses, out var statusCountAfter));
        Assert.Equal(1, statusCountAfter);
        Assert.Equal(statusId, statuses[0].StatusId);
    }

    [Fact]
    public void NonZeroEffectLandDelayDefersMpComboStatusAndPlayerActionEffectUntilLandTime()
    {
        var world = new SimulatedCombatWorld
        {
            EffectLandDelayMs = 650
        };
        const uint starterId = 1001u;
        const uint statusId = 3102u;
        world.DeclareRange([
            SimulatedActionSpec.Gcd(starterId, castMs: 0, recastMs: 2_500, rangeYalms: 25) with
            {
                ResourceCost = 400,
                ComboDurationMs = 30_000,
                AppliedStatuses = [new SimulatedAppliedStatus(statusId, 10_000, Side: SimulatedStatusSide.Self)]
            }
        ]);
        world.SetPlayer(world.Player with { CurrentMp = 10_000, MaxMp = 10_000 });
        Assert.True(world.TryReadCurrentTarget(out var currentTarget));
        Assert.NotNull(currentTarget.ObjectId);
        var targetId = currentTarget.ObjectId!.Value;
        SeedDefaultTarget(world, targetId);

        var result = world.TryUseAction(starterId, MemApiNativeActionKind.Action, MemApiResolvedActionTarget.ForObjectId(targetId));
        Assert.True(result.Succeeded, result.FailureReason);

        var events = new CombatEvent[16];
        var statuses = new StatusSnapshot[8];

        // 刚刚提交时：RequestAccepted 在序号批里，但 MP/连击/ActionEffect 尚未落地。
        Assert.Equal(10_000u, world.Player.CurrentMp);
        Assert.Equal(0u, world.ReadCombo()?.LastActionId);
        var countAtSubmit = world.CopyEvents(0, 0, events, out _);
        Assert.DoesNotContain(events.AsSpan(0, countAtSubmit).ToArray(),
            e => e.Kind == CombatEventKind.ActionEffect && e.ActorObjectId == world.Player.ObjectId);
        world.OnPublished();

        // 推进到 StatusLandDelayMs (300ms < 650ms)：状态应延后至 Max(300, 650) = 650ms，此处仍未落地。
        world.Advance(300);
        Assert.Equal(10_000u, world.Player.CurrentMp);
        Assert.Equal(0u, world.ReadCombo()?.LastActionId);
        Assert.True(world.TryCopyStatuses(statuses, out var countAt300));
        Assert.Equal(0, countAt300);

        // 推进到 649ms：仍差 1ms，所有战果与 ActionEffect 都不得提前到达。
        world.Advance(349);
        Assert.Equal(10_000u, world.Player.CurrentMp);
        Assert.Equal(0u, world.ReadCombo()?.LastActionId);
        Assert.True(world.TryCopyStatuses(statuses, out var countAt649));
        Assert.Equal(0, countAt649);
        var eventsAt649 = world.CopyEvents(0, 649, events, out _);
        Assert.DoesNotContain(events.AsSpan(0, eventsAt649).ToArray(),
            e => e.Kind == CombatEventKind.ActionEffect && e.ActorObjectId == world.Player.ObjectId);
        world.OnPublished();

        // 推进到 650ms：MP、连击、状态与玩家 ActionEffect 一并落地！
        world.Advance(1);
        Assert.Equal(9_600u, world.Player.CurrentMp);
        Assert.Equal(starterId, world.ReadCombo()?.LastActionId);
        Assert.True(world.TryCopyStatuses(statuses, out var countAt650));
        Assert.Equal(1, countAt650);
        Assert.Equal(statusId, statuses[0].StatusId);
        var eventsAt650 = world.CopyEvents(649, 650, events, out _);
        Assert.Contains(events.AsSpan(0, eventsAt650).ToArray(),
            e => e.Kind == CombatEventKind.ActionEffect && e.ActorObjectId == world.Player.ObjectId && e.ActionId == starterId);
        world.OnPublished();
    }

    [Fact]
    public void SchedulerAndSimulatedWorldCompleteThreeStageConfirmationWithEffectLandDelay()
    {
        var world = new SimulatedCombatWorld
        {
            EffectLandDelayMs = 650
        };
        const uint gcdId = 2002u;
        const uint ogcdId = 2001u;
        world.DeclareRange([
            SimulatedActionSpec.Gcd(gcdId, castMs: 0, recastMs: 2_500, rangeYalms: 25),
            SimulatedActionSpec.Ogcd(ogcdId, recastMs: 30_000, rangeYalms: 25)
        ]);
        world.SetEncounter(world.Encounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress, IsDutyStarted = true });

        var publisher = new CombatFramePublisher(world, new TargetMemory(), eventCapacity: 32);
        var scheduler = new CombatScheduler();
        Assert.True(world.TryReadCurrentTarget(out var currentTarget));
        Assert.NotNull(currentTarget.ObjectId);
        var targetId = currentTarget.ObjectId!.Value;
        SeedDefaultTarget(world, targetId);
        var host = new SimExecutionHost(world, targetId, ogcdId, gcdId);
        var catalog = new ActionCatalog([
            new ActionCatalogEntry(new ActionCatalogKey("sim.gcd"), ActionKind.Gcd, gcdId, ActionTargetCompatibility.Hostile, false),
            new ActionCatalogEntry(new ActionCatalogKey("sim.ogcd"), ActionKind.Ogcd, ogcdId, ActionTargetCompatibility.Hostile, false)
        ]);
        using var rotation = new SequenceRotation(
            catalog,
            [
                new ActionIntent(new ActionCatalogKey("sim.gcd"), ActionKind.Gcd, ActionLane.Gcd, AEAssist4.CombatRoutine.Contracts.ActionTarget.CurrentTarget),
                new ActionIntent(new ActionCatalogKey("sim.ogcd"), ActionKind.Ogcd, ActionLane.Ogcd, AEAssist4.CombatRoutine.Contracts.ActionTarget.CurrentTarget)
            ]);
        scheduler.InstallPublication(rotation);

        // t=0: 提交 sim.gcd（AwaitServer）。
        Step(0);
        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(gcdId, attempt.ActualId);
        Assert.Equal(ActionAttemptState.Submitted, attempt.State);

        // t=16: RequestAccepted 到达 → IsLocallyDispatched=true，受服务器确认栅栏保护，即使 GCD 正在转也不得抢先插 sim.ogcd。
        Step(16);
        Assert.Equal(ActionAttemptState.Submitted, scheduler.Attempts[0].State);
        Assert.True(scheduler.Attempts[0].IsLocallyDispatched);
        Assert.Single(scheduler.Attempts);
        Assert.False(scheduler.LastWindow.CanSubmitOgcd);

        // t=650..666: ActionEffect 落地后，sim.gcd 进入 Confirmed 并立即开放 oGCD 通道提交 sim.ogcd。
        Step(650 - 16);
        Step(16);
        Assert.Equal(ActionAttemptState.Confirmed, scheduler.Attempts[0].State);
        Assert.Equal(2, scheduler.Attempts.Count);
        Assert.Equal(ogcdId, scheduler.Attempts[1].ActualId);

        void Step(long advanceMs)
        {
            if (advanceMs > 0)
                world.Advance(advanceMs);
            Assert.True(publisher.TryPublish(frame =>
            {
                var state = new ExecutionHostState(
                    frame.Header.SampledAtMs,
                    world.Player.ObjectId,
                    world.GetRemainingGCDMs(),
                    world.GetGCDDurationMs(),
                    world.AnimationLock,
                    false);
                scheduler.ExecuteFrame(in frame, state, host, rotation, enabled: true, paused: false);
            }));
        }
    }

    private sealed class SimExecutionHost(SimulatedCombatWorld world, ulong targetId, uint ogcdId, uint followupId) : IActionExecutionHost
    {
        public FrozenSubmission Freeze(ActionIntent intent, CombatFrame frame)
        {
            var id = intent.ActionKey.Value == "sim.ogcd" ? ogcdId : followupId;
            return new(ContractErrorCode.None, id, MemApiResolvedActionTarget.ForObjectId(targetId));
        }

        public ContractErrorCode ValidateLive(ActionIntent intent, uint actualId, MemApiResolvedActionTarget target)
            => ContractErrorCode.None;

        public bool Request(ActionIntent intent, uint actualId, MemApiResolvedActionTarget target)
            => world.TryUseAction(actualId, MemApiNativeActionKind.Action, target).Succeeded;
    }

    private sealed class SequenceRotation(ActionCatalog catalog, ActionIntent[] sequence) : IRotationCallbackHost
    {
        private int _index;
        public string Name => "seq";
        public string Author => "test";
        public ActionCatalog ActionCatalog => catalog;
        public IReadOnlyList<ResolverRegistration> ResolverRegistrations => [new("ogcd", ResolverLane.Ogcd), new("gcd", ResolverLane.Gcd)];
        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch)
        {
            if (_index >= sequence.Length)
                return ResolverResult.NoDecision;
            var next = sequence[_index];
            var lane = next.Lane == ActionLane.Gcd ? "gcd" : "ogcd";
            if (!string.Equals(resolverKey, lane, StringComparison.Ordinal))
                return ResolverResult.NoDecision;
            _index++;
            return ResolverResult.Execute(next);
        }
        public void Dispose() { }
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(650L)]
    public void StatusConsumingActionWithLacksStatusGaugeCostPreservesGaugeWhenStatusPresentAtCast(long effectLandDelayMs)
    {
        var world = new SimulatedCombatWorld
        {
            EffectLandDelayMs = effectLandDelayMs
        };
        var machinist = JobCatalog.For(JobId.Machinist)!;
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Machinist, Level = 100 });
        world.DeclareRange([.. machinist.World.Actions]);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
        {
            Machinist = new MachinistGauge(50, 0, false, false, 0, 0, 0)
        });
        world.SetStatuses([
            new StatusSnapshot(
                world.Player.ObjectId,
                AEAssist4.Jobs.Machinist.MachinistJobFacts.Hypercharged,
                world.Player.ObjectId,
                30_000,
                1)
        ]);

        var result = world.TryUseAction(
            AEAssist4.Jobs.Machinist.MachinistJobFacts.Hypercharge,
            MemApiNativeActionKind.Action,
            MemApiResolvedActionTarget.ForObjectId(world.Player.ObjectId));
        Assert.True(result.Succeeded, result.FailureReason);

        if (effectLandDelayMs > 0)
            world.Advance(effectLandDelayMs);

        Assert.True(world.TryReadGauge(out var gauge));
        Assert.NotNull(gauge.Machinist);
        var mch = gauge.Machinist!.Value;
        Assert.Equal((byte)50, mch.Heat);
        Assert.True(mch.IsOverheated);
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(650L)]
    public void StackConsumingActionWithLacksStatusGaugeCostPreservesGaugeOnFinalStack(long effectLandDelayMs)
    {
        var world = new SimulatedCombatWorld
        {
            EffectLandDelayMs = effectLandDelayMs
        };
        var warrior = JobCatalog.For(JobId.Warrior)!;
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Warrior, Level = 100 });
        world.DeclareRange([.. warrior.World.Actions]);
        Assert.True(world.TryReadCurrentTarget(out var currentTarget));
        Assert.NotNull(currentTarget.ObjectId);
        var targetId = currentTarget.ObjectId!.Value;
        SeedDefaultTarget(world, targetId);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Warrior, 1, null)
        {
            Warrior = new WarriorGauge(50)
        });
        // 仅剩最后 1 层原初的解放：消耗层数后不得误扣 50 兽魂。
        world.SetStatuses([
            new StatusSnapshot(
                world.Player.ObjectId,
                AEAssist4.Jobs.Warrior.WarriorJobFacts.ReleaseStatus,
                world.Player.ObjectId,
                15_000,
                1)
        ]);

        var result = world.TryUseAction(
            AEAssist4.Jobs.Warrior.WarriorActions.FellCleaveId,
            MemApiNativeActionKind.Action,
            MemApiResolvedActionTarget.ForObjectId(targetId));
        Assert.True(result.Succeeded, result.FailureReason);

        if (effectLandDelayMs > 0)
            world.Advance(effectLandDelayMs);

        Assert.True(world.TryReadGauge(out var gauge));
        Assert.NotNull(gauge.Warrior);
        var war = gauge.Warrior!.Value;
        Assert.Equal((byte)50, war.Beast);
    }

    [Fact]
    public void ResetClearsPhaseStateAndPhaseWindowsMergeOverlappingIntervals()
    {
        var graph = new TimelinePhaseGraph(
            "p1",
            [
                new TimelinePhase(
                    "p1",
                    "Phase 1",
                    null,
                    [
                        new TimelinePhaseScript(0, 5_000, TimelineWindowFlags.Untargetable),
                        new TimelinePhaseScript(2_000, 5_000, TimelineWindowFlags.ActionLocked),
                    ],
                    [],
                    [new TimelinePhaseTransition("p2", TimelinePhaseTrigger.Time(7_000))],
                    []),
                new TimelinePhase("p2", "Phase 2", null, [], [], [], []),
            ]);
        var schedule = new FightSchedule(new TimelineSchedule(10_000, [], [], [], [], [], graph));

        var world = new SimulatedCombatWorld();
        world.SetSchedule(schedule);
        Assert.Equal("p1", world.CurrentPhaseId);

        // 重叠全局窗口 [0, 5000) Untargetable 与 [2000, 7000) ActionLocked 并集应为 7000ms（而非 10000ms）。
        world.Advance(7_000);
        Assert.Equal(7_000L, world.ForcedIdleMs);
        Assert.Equal(5_000L, world.UntargetableMs);
        Assert.Equal(0L, world.ActiveMs);
        Assert.Equal("p2", world.CurrentPhaseId);
        Assert.Equal(1, world.PhaseTransitionCount);

        // Reset 须清理阶段图状态与阶段窗口，后续推进不再残留旧窗口统计。
        world.Reset();
        Assert.Null(world.CurrentPhaseId);
        Assert.Equal(0, world.PhaseTransitionCount);
        world.Advance(2_000);
        Assert.Equal(0L, world.ForcedIdleMs);
        Assert.Equal(0L, world.UntargetableMs);
    }

    private static void SeedDefaultTarget(SimulatedCombatWorld world, ulong targetId)
    {
        var enemy = CombatRoutineServiceFixture.Enemy(targetId, 100) with { InCombat = true, PositionYalms = new(1, 0, 0) };
        if (world.TryReadLiveEntity(world.Player.ObjectId, out var player))
            world.SetEntities([new(player, "Player"), new(enemy, "Boss")]);
        else
            world.SetEntities([new(enemy, "Boss")]);
    }
}
