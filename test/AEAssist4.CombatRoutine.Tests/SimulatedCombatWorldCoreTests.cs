using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using Xunit;
using MemApiActionKind = AEAssist4.Framework.MemApi.NativeActionKind;

namespace AEAssist4.CombatRoutine.Tests;

// 只声明合成动作，验证提交、复唱、跳帧与停点。
public sealed class SimulatedCombatWorldCoreTests
{
    private const ulong TargetObjectId = 7;

    private static readonly SimulatedActionSpec[] Specs =
    [
        SimulatedActionSpec.Gcd(1) with { Potency = 100 },
        SimulatedActionSpec.Ogcd(2)
    ];

    // 可攻击的训练假人：敌对、可选中、存活、有血量。
    private static SimEntity Dummy() =>
        new(new EntitySnapshot(TargetObjectId, 1, CombatEntityCategory.Hostile, Vector3.Zero, 1, 0, null, null,
            null, null, true, true, false, true, 10_000, 10_000, null, null, null), "Training Dummy");

    private static SimulatedCombatWorld World()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Pugilist });
        world.DeclareRange(Specs);
        world.SetEntities([Dummy()]);
        world.SetCurrentTarget(TargetObjectId);
        return world;
    }

    [Fact]
    public void ProcScriptKeepsDeclaredOrdinalsWhenCallerReusesInputCollections()
    {
        var weapons = new HashSet<int> { 3 };
        var ordinals = new HashSet<int> { 2 };
        var actions = new Dictionary<uint, IReadOnlySet<int>> { [10] = ordinals };
        var channels = new Dictionary<SimulatedProcKind, SimulatedStatusProcChannel>
        {
            [SimulatedProcKind.HawksEye] = new(weapons, actions, SimulatedProcEvidence.CastOnlyInference)
        };
        var script = new SimulatedProcScript(statusProcs: channels);
        weapons.Clear();
        ordinals.Clear();
        actions.Clear();
        channels.Clear();

        Assert.True(script.TryEvaluateStatusProc(SimulatedProcKind.HawksEye, 10, 2, 1));
        Assert.True(script.TryEvaluateStatusProc(SimulatedProcKind.HawksEye, 11, 1, 3));
        Assert.False(script.TryEvaluateStatusProc(SimulatedProcKind.HawksEye, 10, 1, 1));
        Assert.Null(script.TryEvaluateStatusProc(SimulatedProcKind.None, 10, 2, 3));
    }

    // 提交：合成动作表进世界后，提交一门已声明的 GCD 就被收下并计数。
    [Fact]
    public void SubmittedActionsComeFromTheDeclaredSyntheticTable()
    {
        var world = World();
        Assert.Equal(2, world.DeclaredActionCount);
        Assert.True(world.IsDeclared(1, out var kind));
        Assert.Equal(SimulatedActionKind.Gcd, kind);

        var result = world.TryUseAction(1, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId));
        Assert.True(result.Succeeded);
        Assert.Equal(1, world.ActionRequests);
        Assert.Equal(1, world.UsedActionCount(1));
    }

    // 复唱：GCD 用完后按时间口径进入 2500ms 复唱，期间不可再提交，到点才恢复。
    [Fact]
    public void SyntheticGcdRecastFollowsTheWorldTiming()
    {
        var world = World();
        world.TryUseAction(1, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId));
        Assert.Equal(2_500f, world.GetGCDDurationMs());
        Assert.False(world.IsReady(1));

        world.Advance(2_499);
        Assert.False(world.IsReady(1));

        world.Advance(1);
        Assert.Equal(2_500, world.MonotonicTimeMs);
        Assert.True(world.IsReady(1));
    }

    // 跳帧：推进不是"每次走固定一步"，而是停在事件时刻上（动画锁结束 600ms、GCD 前 500ms 的排队窗口）。
    [Fact]
    public void AdvanceStopsOnEventInstantsNotOnFixedSteps()
    {
        var world = World();
        world.TryUseAction(1, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId));
        Assert.Equal(600, world.NextEventAtMs);

        Assert.True(world.AdvanceToNextEvent());
        Assert.Equal(600, world.MonotonicTimeMs);
        Assert.Equal(WorldEventKind.AnimationLockEnd, world.LastBatchEvents[0].Kind);
        Assert.Equal(2_000, world.NextEventAtMs);

        Assert.True(world.AdvanceToNextEvent());
        Assert.Equal(2_000, world.MonotonicTimeMs);
        Assert.Equal(WorldEventKind.InputQueueOpen, world.LastBatchEvents[0].Kind);
        Assert.Equal(2_500, world.NextEventAtMs);
    }

    // 停点：`AdvanceToNextStop` 在上界之前没有事件时停在上界，有事件时停在事件时刻。
    [Fact]
    public void AdvanceToNextStopStopsAtTheLimitOrTheNextEvent()
    {
        var world = World();
        world.TryUseAction(1, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId));

        Assert.True(world.AdvanceToNextStop(500));
        Assert.Equal(500, world.MonotonicTimeMs);
        Assert.Empty(world.LastBatchEvents.ToArray());

        Assert.True(world.AdvanceToNextStop(1_500));
        Assert.Equal(600, world.MonotonicTimeMs);
        Assert.Equal(WorldEventKind.AnimationLockEnd, world.LastBatchEvents[0].Kind);

        Assert.True(world.AdvanceToNextStop(2_500));
        Assert.Equal(2_000, world.MonotonicTimeMs);
        Assert.Equal(WorldEventKind.InputQueueOpen, world.LastBatchEvents[0].Kind);
    }

    // 主动断条：原生 `IMemApiAction.TryCancelCast` 中断进行中的读条、返还复唱并累加计数，`Reset` 清零。
    [Fact]
    public void TryCancelCastCancelsActiveCastRefundsRecastAndTracksCount()
    {
        var world = new SimulatedCombatWorld();
        world.Declare(new SimulatedActionSpec(
            ActionId: 42,
            CanonicalId: 0,
            Kind: SimulatedActionKind.Gcd,
            RecastMs: 2_500f,
            Charges: 1,
            RangeYalms: 25f,
            ResourceCost: 0,
            ReplacementInto: 0,
            CastMs: 2_500,
            AnimationLockMs: 100f,
            RecastGroup: SimulatedActionTiming.GcdRecastGroup));
        world.SetEntities([new SimEntity(
            new EntitySnapshot(TargetObjectId, 1, CombatEntityCategory.Hostile, Vector3.Zero, 1f, 0f, false, false, null, null, true, true, false, true, 1000, 1000, 0, 0, null),
            "Dummy")]);

        var playerId = world.Player.ObjectId;
        Assert.False(world.TryCancelCast(playerId));
        Assert.Equal(0, world.CancelledCastCount);

        var use = world.TryUseAction(42, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId));
        Assert.True(use.Succeeded);
        Assert.Equal(42u, world.CastingActionId);

        // 传入错误 playerId 不得打断。
        Assert.False(world.TryCancelCast(playerId + 1));
        Assert.Equal(42u, world.CastingActionId);
        Assert.Equal(0, world.CancelledCastCount);

        // 传入匹配 playerId 真实打断读条并返还 GCD 复唱。
        Assert.True(world.TryCancelCast(playerId));
        Assert.Equal(0u, world.CastingActionId);
        Assert.Equal(1, world.CancelledCastCount);
        Assert.True(world.IsReady(42));

        // 推进越过原读条结束时刻，不应误结算已完成动作。
        world.Advance(3_000);
        Assert.Equal(0, world.UsedActionCount(42));

        world.Reset();
        Assert.Equal(0, world.CancelledCastCount);
    }
}
