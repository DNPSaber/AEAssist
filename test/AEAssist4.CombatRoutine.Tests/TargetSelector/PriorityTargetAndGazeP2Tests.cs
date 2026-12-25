using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.TargetSelector;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.TargetSelector;

/// <summary>
/// P2 目标选择与凝视保护回归测试：验证机制求解器优先目标分级抢占（&lt;100 / 100..999 / &gt;=1000）、
/// 凝视禁区（ForbiddenDirectionsActive）下软策略推迟切换，以及非黑魔职业默认策略保持不变。
/// </summary>
public sealed class PriorityTargetAndGazeP2Tests
{
    private const ulong PlayerId = 1;
    private const ulong BossId = 10;
    private const ulong AddId = 11;
    private const uint BossDataId = 100;
    private const uint AddDataId = 101;

    [Fact]
    public void PriorityTargetBelow100_BreaksLazyTurretWhenIdle_AndObeysWaitCastEndWhileCasting()
    {
        var hints = new MechanicsWorldHintsChannel();
        var selectedIds = new List<ulong>();
        var targets = CreateRecordingTargetApi(selectedIds);
        var selector = CreateSelector(targets, hints);

        hints.Publish(default, sampledAtMs: 1_000, new PriorityTargetSpec
        {
            EntityId = AddId,
            DataId = AddDataId,
            Kind = PriorityTargetKind.FocusAdd,
            Priority = 50,
            ReasonCode = "focus_add",
        });

        // WaitCastEnd while casting: priority < 1000 still defers until cast finishes.
        selector.SetTimelineTargetSwitchPolicy(TimelineTargetSwitchPolicy.WaitCastEnd, maxRangeYalms: 25f, phaseBound: true);
        var castingFrame = BuildFrame(
            nowMs: 2_000,
            job: JobId.BlackMage,
            currentTargetId: BossId,
            isCasting: true,
            forbiddenDirectionsActive: false);
        Assert.False(selector.TrySelectTarget(in castingFrame, out _));
        Assert.Empty(selectedIds);

        // LazyTurret while casting: priority < 1000 also defers until cast finishes.
        selector.SetTimelineTargetSwitchPolicy(TimelineTargetSwitchPolicy.LazyTurret, maxRangeYalms: 25f, phaseBound: true);
        var lazyCastingFrame = BuildFrame(
            nowMs: 2_100,
            job: JobId.BlackMage,
            currentTargetId: BossId,
            isCasting: true,
            forbiddenDirectionsActive: false);
        Assert.False(selector.TrySelectTarget(in lazyCastingFrame, out _));
        Assert.Empty(selectedIds);

        // LazyTurret after cast ends: active priority target (> 0) breaks LazyTurret immediately.
        var idleFrame = BuildFrame(
            nowMs: 2_200,
            job: JobId.BlackMage,
            currentTargetId: BossId,
            isCasting: false,
            forbiddenDirectionsActive: false);
        Assert.True(selector.TrySelectTarget(in idleFrame, out var selected));
        Assert.Equal(AddId, selected);
    }

    [Fact]
    public void AdvisoryPriorityTargetZeroOrBelow_StillObeysLazyTurret()
    {
        var hints = new MechanicsWorldHintsChannel();
        var selectedIds = new List<ulong>();
        var targets = CreateRecordingTargetApi(selectedIds);
        var selector = CreateSelector(targets, hints);

        hints.Publish(default, sampledAtMs: 1_000, new PriorityTargetSpec
        {
            EntityId = AddId,
            DataId = AddDataId,
            Kind = PriorityTargetKind.FocusAdd,
            Priority = 0,
            ReasonCode = "advisory_add",
        });

        selector.SetTimelineTargetSwitchPolicy(TimelineTargetSwitchPolicy.LazyTurret, maxRangeYalms: 25f, phaseBound: true);
        var idleFrame = BuildFrame(
            nowMs: 2_000,
            job: JobId.BlackMage,
            currentTargetId: BossId,
            isCasting: false,
            forbiddenDirectionsActive: false);
        Assert.False(selector.TrySelectTarget(in idleFrame, out _));
        Assert.Empty(selectedIds);
    }

    [Fact]
    public void PriorityTarget100To999_DefersWhileCastingAndSwitchesWhenCastEnds()
    {
        var hints = new MechanicsWorldHintsChannel();
        var selectedIds = new List<ulong>();
        var targets = CreateRecordingTargetApi(selectedIds);
        var selector = CreateSelector(targets, hints);
        selector.SetTimelineTargetSwitchPolicy(TimelineTargetSwitchPolicy.LazyTurret, maxRangeYalms: 25f, phaseBound: true);

        hints.Publish(default, sampledAtMs: 1_000, new PriorityTargetSpec
        {
            EntityId = AddId,
            DataId = AddDataId,
            Kind = PriorityTargetKind.FocusAdd,
            Priority = 500,
            ReasonCode = "mid_priority_add",
        });

        // Casting: defer even at priority 500.
        var castingFrame = BuildFrame(
            nowMs: 2_000,
            job: JobId.BlackMage,
            currentTargetId: BossId,
            isCasting: true,
            forbiddenDirectionsActive: false);
        Assert.False(selector.TrySelectTarget(in castingFrame, out _));
        Assert.Empty(selectedIds);

        // Cast finished: switches immediately even under LazyTurret.
        var castDoneFrame = BuildFrame(
            nowMs: 2_100,
            job: JobId.BlackMage,
            currentTargetId: BossId,
            isCasting: false,
            forbiddenDirectionsActive: false);
        Assert.True(selector.TrySelectTarget(in castDoneFrame, out var selected));
        Assert.Equal(AddId, selected);
    }

    [Fact]
    public void PriorityTarget1000AndAbove_SwitchesImmediatelyEvenMidCast()
    {
        var hints = new MechanicsWorldHintsChannel();
        var selectedIds = new List<ulong>();
        var targets = CreateRecordingTargetApi(selectedIds);
        var selector = CreateSelector(targets, hints);
        selector.SetTimelineTargetSwitchPolicy(TimelineTargetSwitchPolicy.WaitCastEnd, maxRangeYalms: 25f, phaseBound: true);

        hints.Publish(default, sampledAtMs: 1_000, new PriorityTargetSpec
        {
            EntityId = AddId,
            DataId = AddDataId,
            Kind = PriorityTargetKind.FocusAdd,
            Priority = 1_000,
            ReasonCode = "wipe_check_add",
        });

        var castingFrame = BuildFrame(
            nowMs: 2_000,
            job: JobId.BlackMage,
            currentTargetId: BossId,
            isCasting: true,
            forbiddenDirectionsActive: false);
        Assert.True(selector.TrySelectTarget(in castingFrame, out var selected));
        Assert.Equal(AddId, selected);
        Assert.Equal([AddId], selectedIds);
    }

    [Fact]
    public void ForbiddenDirectionsActive_DefersNonDeadTargetSwitchesUnderWaitCastEndAndLazyTurret()
    {
        var hints = new MechanicsWorldHintsChannel();
        var selectedIds = new List<ulong>();
        var targets = CreateRecordingTargetApi(selectedIds);
        var selector = CreateSelector(targets, hints);

        // Under WaitCastEnd with ForbiddenDirectionsActive and alive Boss, mid-priority switch must defer.
        selector.SetTimelineTargetSwitchPolicy(TimelineTargetSwitchPolicy.WaitCastEnd, maxRangeYalms: 25f, phaseBound: true);
        hints.Publish(default, sampledAtMs: 1_000, new PriorityTargetSpec
        {
            EntityId = AddId,
            DataId = AddDataId,
            Kind = PriorityTargetKind.FocusAdd,
            Priority = 400,
            ReasonCode = "gaze_deferred_add",
        });

        var gazeWaitFrame = BuildFrame(
            nowMs: 2_000,
            job: JobId.BlackMage,
            currentTargetId: BossId,
            isCasting: false,
            forbiddenDirectionsActive: true);
        Assert.False(selector.TrySelectTarget(in gazeWaitFrame, out _));
        Assert.Empty(selectedIds);

        // Under LazyTurret with ForbiddenDirectionsActive, also defers.
        selector.SetTimelineTargetSwitchPolicy(TimelineTargetSwitchPolicy.LazyTurret, maxRangeYalms: 25f, phaseBound: true);
        var gazeLazyFrame = BuildFrame(
            nowMs: 2_200,
            job: JobId.BlackMage,
            currentTargetId: BossId,
            isCasting: false,
            forbiddenDirectionsActive: true);
        Assert.False(selector.TrySelectTarget(in gazeLazyFrame, out _));
        Assert.Empty(selectedIds);

        // Gaze clears: switch proceeds immediately.
        var clearFrame = BuildFrame(
            nowMs: 2_400,
            job: JobId.BlackMage,
            currentTargetId: BossId,
            isCasting: false,
            forbiddenDirectionsActive: false);
        Assert.True(selector.TrySelectTarget(in clearFrame, out var selected));
        Assert.Equal(AddId, selected);
    }

    [Fact]
    public void DefaultSwitchPolicy_RemainsUnchangedForNonBlackMageJobs()
    {
        var hints = new MechanicsWorldHintsChannel();
        var selectedIds = new List<ulong>();
        var targets = CreateRecordingTargetApi(selectedIds);
        var selector = CreateSelector(targets, hints);
        // Leave policy at TimelineTargetSwitchPolicy.Default.
        selector.SetTimelineTargetSwitchPolicy(TimelineTargetSwitchPolicy.Default);

        hints.Publish(default, sampledAtMs: 1_000, new PriorityTargetSpec
        {
            EntityId = AddId,
            DataId = AddDataId,
            Kind = PriorityTargetKind.FocusAdd,
            Priority = 50,
            ReasonCode = "default_policy_add",
        });

        var frame = BuildFrame(
            nowMs: 2_000,
            job: JobId.Bard,
            currentTargetId: BossId,
            isCasting: true,
            forbiddenDirectionsActive: true);
        Assert.True(selector.TrySelectTarget(in frame, out var selected));
        Assert.Equal(AddId, selected);
    }

    private static TargetSelectorService CreateSelector(IMemApiTarget targets, MechanicsWorldHintsChannel hints)
    {
        var config = new Configuration
        {
            TargetSelector = new TargetSelectorSettings
            {
                Enabled = true,
                KeepCurrentTarget = false,
                ExcludeTrainingDummies = false,
                ExcludeIgnoreMarkedTargets = false,
                Priority = TargetSelectorPriority.Nearest,
            }
        };
        return new TargetSelectorService(config, targets, dutyRules: [], mechanicsHints: hints);
    }

    private static CombatFrame BuildFrame(
        long nowMs,
        JobId job,
        ulong currentTargetId,
        bool isCasting,
        bool forbiddenDirectionsActive)
    {
        var harness = new HeadlessCombatHarness
        {
            NowMs = nowMs,
            Player = new PlayerSnapshot(
                PlayerId,
                job,
                100,
                Vector3.Zero,
                0f,
                100_000,
                100_000,
                10_000,
                10_000,
                IsMoving: false,
                IsCasting: isCasting,
                CastActionId: isCasting ? 3577u : null,
                CastRemainingMs: isCasting ? 1_200L : null,
                IsDead: false,
                InCombat: true,
                CurrentTargetObjectId: currentTargetId)
            {
                HitboxRadiusYalms = 0.5f,
            },
            CurrentTarget = new CurrentTargetSnapshot(currentTargetId),
            Encounter = new EncounterSnapshot(true, nowMs, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100),
        };

        harness.Entities.Add(new EntitySnapshot(
            BossId, BossDataId, CombatEntityCategory.Hostile, new Vector3(0, 0, 10), 1f, 0f,
            false, false, null, null, true, true, false, true, 1_000_000, 1_000_000, 0, 0, null));
        harness.Entities.Add(new EntitySnapshot(
            AddId, AddDataId, CombatEntityCategory.Hostile, new Vector3(4, 0, 8), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 200_000, 200_000, 0, 0, null));

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));

        return captured with
        {
            Header = captured.Header with { TerritoryId = 1238 },
            WorldHints = new WorldHints
            {
                IsAvailable = true,
                ForbiddenDirectionsActive = forbiddenDirectionsActive,
                IsPositionSafe = true,
            },
        };
    }

    private static IMemApiTarget CreateRecordingTargetApi(List<ulong> selectedIds) =>
        DispatchProxyStub.Create<IMemApiTarget>((method, args) => method.Name switch
        {
            nameof(IMemApiTarget.TrySetHostileTarget) or nameof(IMemApiTarget.TrySetMechanicTarget) =>
                RecordTarget(selectedIds, args?[0] is ulong id ? id : 0UL),
            nameof(IMemApiTarget.TryClearTarget) => true,
            nameof(IMemApiTarget.CanAttackUnflaggedBattleNpc) => false,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

    private static bool RecordTarget(List<ulong> selectedIds, ulong objectId)
    {
        selectedIds.Add(objectId);
        return true;
    }
}
