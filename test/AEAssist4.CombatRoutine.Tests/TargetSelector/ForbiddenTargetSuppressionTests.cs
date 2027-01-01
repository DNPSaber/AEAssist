using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.TargetSelector;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.TargetSelector;

/// <summary>禁止目标（Forbidden）通过 Sink → HintsChannel → TargetSelectorService 的抑制行为测试。</summary>
public sealed class ForbiddenTargetSuppressionTests
{
    private const ulong PlayerId = 1;
    private const ulong BossId = 10;
    private const ulong AddAId = 11;
    private const ulong AddBId = 12;
    private const uint BossDataId = 100;
    private const uint AddDataId = 101;

    [Fact]
    public void EncounterMechanicSink_DeduplicatesForbiddenTargets_SetsForbidAll_AndPreservesPositivePriority()
    {
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(nowSec: 1f);

        sink.SubmitPriorityTarget(new PriorityTargetSpec
        {
            EntityId = AddAId,
            DataId = AddDataId,
            Kind = PriorityTargetKind.FocusAdd,
            Priority = 50,
            ReasonCode = "focus_add",
        });
        sink.SubmitPriorityTarget(new PriorityTargetSpec
        {
            EntityId = AddAId,
            DataId = AddDataId,
            Kind = PriorityTargetKind.Forbidden,
            Priority = 999,
            ReasonCode = "invincible",
        });
        sink.SubmitPriorityTarget(new PriorityTargetSpec
        {
            EntityId = AddAId,
            DataId = AddDataId,
            Kind = PriorityTargetKind.Forbidden,
            Priority = 999,
            ReasonCode = "invincible_dup",
        });

        Assert.Equal(1, sink.ForbiddenTargets.Length);
        Assert.False(sink.ForbidAllTargets);
        Assert.Equal(AddAId, sink.PriorityTarget?.EntityId);
        Assert.Equal(PriorityTargetKind.FocusAdd, sink.PriorityTarget?.Kind);

        sink.SubmitPriorityTarget(new PriorityTargetSpec
        {
            EntityId = 0UL,
            DataId = 0u,
            Kind = PriorityTargetKind.Forbidden,
            Priority = 100,
            ReasonCode = "forbid_all",
        });
        Assert.True(sink.ForbidAllTargets);
        Assert.Equal(PriorityTargetKind.FocusAdd, sink.PriorityTarget?.Kind);

        sink.BeginFrame(nowSec: 2f);
        Assert.Equal(0, sink.ForbiddenTargets.Length);
        Assert.False(sink.ForbidAllTargets);
        Assert.Null(sink.PriorityTarget);
    }

    [Fact]
    public void TargetSelector_SuppressesForbiddenByEntityId_OverridingAddsPriorityComponent()
    {
        var hints = new MechanicsWorldHintsChannel();
        var selectedIds = new List<ulong>();
        var clearedCount = 0;
        var targets = CreateRecordingTargetApi(selectedIds, () => clearedCount++);
        var selector = CreateSelector(targets, hints);

        var sink = new EncounterMechanicSink();
        sink.BeginFrame(1f);
        sink.SubmitPriorityTarget(new PriorityTargetSpec
        {
            EntityId = AddAId,
            DataId = AddDataId,
            Kind = PriorityTargetKind.FocusAdd,
            Priority = 1500,
            ReasonCode = "focus_add",
        });
        sink.SubmitPriorityTarget(new PriorityTargetSpec
        {
            EntityId = AddAId,
            DataId = AddDataId,
            Kind = PriorityTargetKind.Forbidden,
            Priority = 100,
            ReasonCode = "invincible_status",
        });

        hints.Publish(default, sampledAtMs: 1_000, sink.PriorityTarget, sink.ForbiddenTargets, sink.ForbidAllTargets);
        var frame = BuildFrame(nowMs: 2_000, currentTargetId: AddAId);

        Assert.True(selector.TrySelectTarget(in frame, out var chosen));
        Assert.NotEqual(AddAId, chosen);
        Assert.Contains(chosen, new[] { BossId, AddBId });
        Assert.Equal(0, clearedCount);
    }

    [Fact]
    public void TargetSelector_SuppressesForbiddenByDataId()
    {
        var hints = new MechanicsWorldHintsChannel();
        var selectedIds = new List<ulong>();
        var targets = CreateRecordingTargetApi(selectedIds, () => { });
        var selector = CreateSelector(targets, hints);

        var forbidden = new[]
        {
            new PriorityTargetSpec
            {
                EntityId = 0UL,
                DataId = AddDataId,
                Kind = PriorityTargetKind.Forbidden,
                Priority = 100,
                ReasonCode = "forbid_adds",
            },
        };
        hints.Publish(default, sampledAtMs: 1_000, priorityTarget: null, forbiddenTargets: forbidden, forbidAllTargets: false);

        var frame = BuildFrame(nowMs: 2_000, currentTargetId: AddBId);
        Assert.True(selector.TrySelectTarget(in frame, out var chosen));
        Assert.Equal(BossId, chosen);
    }

    [Fact]
    public void TargetSelector_ForbidAllTargets_ClearsCurrentAndDeactivateRestores()
    {
        var hints = new MechanicsWorldHintsChannel();
        var selectedIds = new List<ulong>();
        var clearedCount = 0;
        var targets = CreateRecordingTargetApi(selectedIds, () => clearedCount++);
        var selector = CreateSelector(targets, hints);

        // 先由选择器自动选中一个目标（记录 _automaticTarget），再开启 ForbidAllTargets 验证自动清除。
        var frame0 = BuildFrame(nowMs: 1_500, currentTargetId: 0UL);
        Assert.True(selector.TrySelectTarget(in frame0, out var initial));
        Assert.True(initial is BossId or AddAId or AddBId);
        selectedIds.Clear();

        hints.Publish(default, sampledAtMs: 1_800, priorityTarget: null, forbiddenTargets: default, forbidAllTargets: true);
        var frame1 = BuildFrame(nowMs: 2_000, currentTargetId: initial);
        Assert.True(selector.TrySelectTarget(in frame1, out _));
        Assert.Empty(selectedIds);
        Assert.Equal(1, clearedCount);

        hints.Deactivate();
        Assert.False(hints.ForbidAllTargets);
        Assert.Equal(0, hints.LatestForbiddenTargets.Length);

        var frame2 = BuildFrame(nowMs: 2_300, currentTargetId: 0UL);
        Assert.True(selector.TrySelectTarget(in frame2, out var chosen));
        Assert.True(chosen is BossId or AddAId or AddBId);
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
            },
        };
        var selector = new TargetSelectorService(config, targets, dutyRules: [], mechanicsHints: hints);
        selector.SetTimelineSchedule(new TimelineSchedule(60_000, [], [],
        [
            new TimelineTarget("boss", BossDataId, TimelineTargetRole.Focus, 0, null, []),
            new TimelineTarget("add", AddDataId, TimelineTargetRole.Focus, 0, null, []),
        ], []));
        return selector;
    }

    private static CombatFrame BuildFrame(long nowMs, ulong currentTargetId)
    {
        var harness = new HeadlessCombatHarness
        {
            NowMs = nowMs,
            Player = new PlayerSnapshot(
                PlayerId, JobId.Machinist, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
                IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
                IsDead: false, InCombat: true, CurrentTargetObjectId: currentTargetId)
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
            AddAId, AddDataId, CombatEntityCategory.Hostile, new Vector3(2, 0, 3), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 200_000, 200_000, 0, 0, null));
        harness.Entities.Add(new EntitySnapshot(
            AddBId, AddDataId, CombatEntityCategory.Hostile, new Vector3(3, 0, 3), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 200_000, 200_000, 0, 0, null));

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));
        return captured with
        {
            Header = captured.Header with { TerritoryId = 1238 },
            WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = true },
        };
    }

    private static IMemApiTarget CreateRecordingTargetApi(List<ulong> selectedIds, Action onClear) =>
        DispatchProxyStub.Create<IMemApiTarget>((method, args) => method.Name switch
        {
            nameof(IMemApiTarget.TrySetHostileTarget) or nameof(IMemApiTarget.TrySetMechanicTarget) =>
                RecordTarget(selectedIds, args?[0] is ulong id ? id : 0UL),
            nameof(IMemApiTarget.TryClearTarget) => InvokeClear(onClear),
            nameof(IMemApiTarget.CanAttackUnflaggedBattleNpc) => false,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

    private static bool RecordTarget(List<ulong> selectedIds, ulong objectId)
    {
        selectedIds.Add(objectId);
        return true;
    }

    private static bool InvokeClear(Action onClear)
    {
        onClear();
        return true;
    }
}
