using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

// 验证精确技能 ID 的提交约束与替换恢复。
public sealed class ExactActionSubmissionTests
{
    private const uint RequestedId = 41;
    private const uint ReplacementId = 42;
    private const ulong TargetId = 7;
    private const int RecastMs = 1_000;
    private const int QueueWaitMs = 100;

    [Fact]
    public void ZeroAdjustedIdIsObservedWithoutNativeSubmission()
    {
        var result = ActionUseResult.CheckExactActionId(NativeActionKind.ExactAction, RequestedId, 0);

        Assert.NotNull(result);
        Assert.False(result.Succeeded);
        Assert.Equal(ActionUseFailureKind.ActionIdChanged, result.FailureKind);
        Assert.Equal(0u, result.ObservedAdjustedActionId);
        Assert.Null(result.NativeSubmittedActionId);
    }

    [Fact]
    public void ExactActionWithMatchingIdReachesTheWorld()
    {
        var world = CreateWorld(replacementMinLevel: 101);
        var actions = new MockMemApiAction(world);

        var result = actions.TryUseAction(RequestedId, NativeActionKind.ExactAction, ResolvedActionTarget.ForObjectId(TargetId));

        Assert.True(result.Succeeded);
        Assert.Equal(1, world.ActionRequests);
        Assert.Equal(1, world.UsedActionCount(RequestedId));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChangedExactActionDoesNotSubmitAndRecoversWhenMappingChanges(bool useMock)
    {
        var world = CreateWorld(replacementMinLevel: 0);
        var actions = ActionApi(world, useMock);
        var target = ResolvedActionTarget.ForObjectId(TargetId);
        var sequenceBefore = actions.ReadActionSequence();

        var rejected = actions.TryUseAction(RequestedId, NativeActionKind.ExactAction, target);

        Assert.False(rejected.Succeeded);
        Assert.Equal(ActionUseFailureKind.ActionIdChanged, rejected.FailureKind);
        Assert.Equal(ReplacementId, rejected.ObservedAdjustedActionId);
        Assert.Null(rejected.NativeSubmittedActionId);
        Assert.Equal(0, world.ActionRequests);
        Assert.Equal(0, world.UsedActionCount(RequestedId));
        Assert.Equal(0, world.UsedActionCount(ReplacementId));
        Assert.False(world.HasQueuedAction);
        Assert.Equal(sequenceBefore.Sequence, actions.ReadActionSequence().Sequence);

        world.Declare(RequestedAction(replacementMinLevel: 101));

        var recovered = actions.TryUseAction(RequestedId, NativeActionKind.ExactAction, target);

        Assert.True(recovered.Succeeded);
        Assert.Equal(1, world.ActionRequests);
        Assert.Equal(1, world.UsedActionCount(RequestedId));
        Assert.Equal(0, world.UsedActionCount(ReplacementId));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExactActionReportsSourceLossBeforeCheckingReplacement(bool useMock)
    {
        var world = CreateWorld(replacementMinLevel: 0);
        var actions = ActionApi(world, useMock);
        world.SetSourceLoss(true);

        var result = actions.TryUseAction(RequestedId, NativeActionKind.ExactAction,
            ResolvedActionTarget.ForObjectId(TargetId));

        Assert.False(result.Succeeded);
        Assert.Equal(ActionUseFailureKind.ActionManagerUnavailable, result.FailureKind);
        Assert.Null(result.ObservedAdjustedActionId);
        Assert.Null(result.NativeSubmittedActionId);
        Assert.Equal(0, world.ActionRequests);
        Assert.False(world.HasQueuedAction);
        Assert.Null(actions.ReadActionQueue());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MatchingExactActionIsVisibleInTheQueueAndFires(bool useMock)
    {
        var world = CreateWorld(replacementMinLevel: 101);
        var actions = ActionApi(world, useMock);
        var target = ResolvedActionTarget.ForObjectId(TargetId);
        var sequenceBefore = actions.ReadActionSequence();
        world.PutOnRecast(RequestedId, RecastMs - QueueWaitMs);

        var queued = actions.TryUseAction(RequestedId, NativeActionKind.ExactAction, target);

        Assert.True(queued.Succeeded);
        Assert.Equal(new ActionQueueRead(RequestedId, TargetId, sequenceBefore.Sequence), actions.ReadActionQueue());
        Assert.Equal(0, world.ActionRequests);

        world.Advance(QueueWaitMs);

        Assert.False(world.HasQueuedAction);
        Assert.True(Assert.Single(world.QueuedFires).Succeeded);
        Assert.Equal(1, world.ActionRequests);
        Assert.Equal(1, world.UsedActionCount(RequestedId));
        Assert.Equal(0, world.UsedActionCount(ReplacementId));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChangedQueuedExactActionFailsAtTheOriginalFireTimeAndCanBeRetried(bool useMock)
    {
        var world = CreateWorld(replacementMinLevel: 101);
        var actions = ActionApi(world, useMock);
        var target = ResolvedActionTarget.ForObjectId(TargetId);
        var sequenceBefore = actions.ReadActionSequence();
        world.PutOnRecast(RequestedId, RecastMs - QueueWaitMs);
        Assert.True(actions.TryUseAction(RequestedId, NativeActionKind.ExactAction, target).Succeeded);
        Assert.Equal(QueueWaitMs, world.QueuedActionFireAtMs);

        world.Declare(RequestedAction(replacementMinLevel: 0));
        world.PutOnRecast(ReplacementId, RecastMs - 2 * QueueWaitMs);

        world.Advance(QueueWaitMs);

        Assert.False(actions.IsActionOffCooldown(ReplacementId));
        Assert.False(world.HasQueuedAction);
        Assert.Equal(new ActionQueueRead(0, 0, sequenceBefore.Sequence), actions.ReadActionQueue());
        var fire = Assert.Single(world.QueuedFires);
        Assert.Equal(RequestedId, fire.ActionId);
        Assert.Equal(QueueWaitMs, fire.FireAtMs);
        Assert.False(fire.Succeeded);
        var mismatch = ActionUseResult.CheckExactActionId(NativeActionKind.ExactAction, RequestedId, ReplacementId);
        Assert.Equal(mismatch!.FailureReason, fire.FailureReason);
        Assert.Equal(0, world.ActionRequests);
        Assert.Equal(0, world.UsedActionCount(RequestedId));
        Assert.Equal(0, world.UsedActionCount(ReplacementId));
        Assert.Equal(sequenceBefore.Sequence, actions.ReadActionSequence().Sequence);

        world.Advance(QueueWaitMs);
        Assert.Single(world.QueuedFires);
        Assert.Equal(0, world.ActionRequests);

        world.Declare(RequestedAction(replacementMinLevel: 101));
        Assert.True(actions.TryUseAction(RequestedId, NativeActionKind.ExactAction, target).Succeeded);
        Assert.Equal(1, world.ActionRequests);
        Assert.Equal(1, world.UsedActionCount(RequestedId));
        Assert.Equal(0, world.UsedActionCount(ReplacementId));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OrdinaryActionStillExecutesItsUpgrade(bool useMock)
    {
        var world = CreateWorld(replacementMinLevel: 0);
        var actions = ActionApi(world, useMock);

        var result = actions.TryUseAction(RequestedId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(TargetId));

        Assert.True(result.Succeeded);
        Assert.Equal(1, world.ActionRequests);
        Assert.Equal(1, world.UsedActionCount(ReplacementId));
    }

    private static IMemApiAction ActionApi(SimulatedCombatWorld world, bool useMock) =>
        useMock ? new MockMemApiAction(world) : world;

    private static SimulatedActionSpec RequestedAction(byte replacementMinLevel) =>
        SimulatedActionSpec.Gcd(RequestedId, recastMs: RecastMs, replacementInto: ReplacementId)
            with { ReplacementMinLevel = replacementMinLevel };

    private static SimulatedCombatWorld CreateWorld(byte replacementMinLevel)
    {
        var world = new SimulatedCombatWorld();
        world.Declare(RequestedAction(replacementMinLevel));
        world.Declare(SimulatedActionSpec.Gcd(ReplacementId, recastMs: RecastMs));
        world.SetEntities([new SimEntity(new EntitySnapshot(
            TargetId, 1, CombatEntityCategory.Hostile, Vector3.Zero, 1f, 0f, null, null,
            null, null, true, true, false, true, 10_000, 10_000, null, null, null), "Dummy")]);
        world.SetCurrentTarget(TargetId);
        return world;
    }
}
