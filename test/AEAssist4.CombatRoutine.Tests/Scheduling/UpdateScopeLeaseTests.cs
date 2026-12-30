using System.Numerics;
using AEAssist4.Movement;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// <see cref="UpdateScopeLease"/> 栈绑定 <c>readonly ref struct</c> 硬化、重入隔离、释放幂等与跨 Update 状态复位测试。
/// </summary>
public sealed class UpdateScopeLeaseTests
{
    [Fact]
    public void UpdateScopeLease_IsByRefLikeValueType_AndDefaultLeaseDisposeIsNoOp()
    {
        Assert.True(typeof(UpdateScopeLease).IsValueType);
        Assert.True(typeof(UpdateScopeLease).IsByRefLike);

        UpdateScopeLease defaultLease = default;
        Assert.False(defaultLease.Owns);
        Assert.Null(defaultLease.Scope);
        Assert.Equal(0L, defaultLease.Sequence);
        defaultLease.Dispose();
        Assert.False(FrameworkUpdateScope.IsActive);

        using var active = FrameworkUpdateScope.EnterPipeline();
        var outerScope = active.Scope!;
        defaultLease.Dispose();
        Assert.True(FrameworkUpdateScope.IsActive);
        Assert.Same(outerScope, FrameworkUpdateScope.Current);
    }

    [Fact]
    public void ReentrantLeases_DoNotOwnScope_AndDisposingThemPreservesQuotaArbitrationAndPublications()
    {
        using var outer = FrameworkUpdateScope.EnterPipeline();
        Assert.True(outer.Owns);
        var scope = outer.Scope!;
        var outerSeq = outer.Sequence;
        Assert.True(scope.IsPipelineUpdate);

        // 占用配额、锁定暂停直发选择、标记运动裁决并写入 P5/P10 两个发布槽。
        Assert.True(FrameworkUpdateScope.TryConsumeActionRequest(ActionRequestSource.Combat));
        Assert.True(FrameworkUpdateScope.SelectPausedDirect(PausedDirectKind.Mechanic, 1_500L, PausedDirectKind.Sprint, 2_000L));
        Assert.True(FrameworkUpdateScope.TryEnterMovementArbitration());

        var micro = new MicroMovementRequest(IsActive: true, HasActiveHazard: true, TargetPoint3D: new Vector3(1f, 0f, 2f));
        var range = default(CombatPositioningRangeFeedback);
        scope.PublishCombatMovement(in micro, in range, sampledAtMs: 420L);

        var macro = new MacroMovementRequest(IsActive: true, Destination3D: new Vector3(3f, 0f, 4f));
        var dutyContext = default(CombatPositioningDutyContext);
        scope.PublishDutyMovement(in macro, in dutyContext);

        // 1) TryEnterPipeline 重入直接拒绝，返回默认非持有租约。
        Assert.False(FrameworkUpdateScope.TryEnterPipeline(out var rejectedPipeline));
        Assert.False(rejectedPipeline.Owns);
        Assert.Null(rejectedPipeline.Scope);
        Assert.Equal(0L, rejectedPipeline.Sequence);
        rejectedPipeline.Dispose();

        // 2) Enter() 与 EnterPipeline() 重入返回同一作用域的非持有租约，释放后不关闭外层作用域也不抹除任何本帧状态。
        using (var nestedDirect = FrameworkUpdateScope.Enter())
        {
            Assert.False(nestedDirect.Owns);
            Assert.Same(scope, nestedDirect.Scope);
            Assert.Equal(outerSeq, nestedDirect.Sequence);
            Assert.False(FrameworkUpdateScope.TryConsumeActionRequest(ActionRequestSource.DutyFlowSprint));
        }

        using (var nestedPipeline = FrameworkUpdateScope.EnterPipeline())
        {
            Assert.False(nestedPipeline.Owns);
            Assert.Same(scope, nestedPipeline.Scope);
            Assert.Equal(outerSeq, nestedPipeline.Sequence);
        }

        Assert.True(FrameworkUpdateScope.IsActive);
        Assert.Same(scope, FrameworkUpdateScope.Current);
        Assert.Equal(1, scope.ActionRequestAttempts);
        Assert.Equal(ActionRequestSource.Combat, scope.LastActionRequestSource);
        Assert.Equal(PausedDirectKind.Mechanic, scope.PausedDirectChoice);
        Assert.True(scope.MovementArbitrated);
        Assert.True(scope.TryGetCombatMovement(out var combatPub) && combatPub.SampledAtMs == 420L && combatPub.MicroRequest.IsActive);
        Assert.True(scope.TryGetDutyMovement(out var dutyPub) && dutyPub.MacroRequest.IsActive);
    }

    [Fact]
    public void OwningDispose_ClosesScopeInvalidatesPublications_AndStaleDoubleDisposeNeverClosesNextUpdate()
    {
        var firstLease = FrameworkUpdateScope.EnterPipeline();
        var pooledInstance = firstLease.Scope!;
        var firstSeq = firstLease.Sequence;

        Assert.True(pooledInstance.TryReserveActionRequest(ActionRequestSource.DutyFlowConsumable));
        Assert.True(pooledInstance.TryBeginMovementArbitration());
        var micro = new MicroMovementRequest(IsActive: true, HasActiveHazard: false, TargetPoint3D: new Vector3(5f, 0f, 6f));
        var range = default(CombatPositioningRangeFeedback);
        pooledInstance.PublishCombatMovement(in micro, in range, sampledAtMs: 100L);
        var macro = new MacroMovementRequest(IsActive: true, Destination3D: new Vector3(7f, 0f, 8f));
        var dutyContext = default(CombatPositioningDutyContext);
        pooledInstance.PublishDutyMovement(in macro, in dutyContext);

        // 关闭首帧作用域：活动状态解除、已缓存引用上的发布槽立即不可见、旧租约 Scope 变为 null。
        firstLease.Dispose();
        Assert.False(FrameworkUpdateScope.IsActive);
        Assert.Null(FrameworkUpdateScope.Current);
        Assert.Null(firstLease.Scope);
        Assert.Equal(firstSeq, firstLease.Sequence);
        Assert.False(pooledInstance.TryGetCombatMovement(out _));
        Assert.False(pooledInstance.TryGetDutyMovement(out _));

        // 开启下一帧作用域（同线程复用同一缓存实例）：旧租约再次 Dispose 绝不能误关新帧作用域。
        Assert.True(FrameworkUpdateScope.TryEnterPipeline(out var secondLease));
        try
        {
            Assert.Same(pooledInstance, secondLease.Scope);
            Assert.True(secondLease.Sequence > firstSeq);
            Assert.Equal(0, secondLease.Scope!.ActionRequestAttempts);
            Assert.False(secondLease.Scope.MovementArbitrated);
            Assert.Equal(PausedDirectKind.None, secondLease.Scope.PausedDirectChoice);
            Assert.False(secondLease.Scope.TryGetCombatMovement(out _));
            Assert.False(secondLease.Scope.TryGetDutyMovement(out _));

            // 模拟旧租约重复 Dispose：因序号已轮转，新作用域保持活跃且新配额正常可用。
            firstLease.Dispose();
            Assert.True(FrameworkUpdateScope.IsActive);
            Assert.Same(pooledInstance, FrameworkUpdateScope.Current);
            Assert.Same(pooledInstance, secondLease.Scope);
            Assert.Null(firstLease.Scope);
            Assert.True(FrameworkUpdateScope.TryConsumeActionRequest(ActionRequestSource.Combat));
            Assert.Equal(1, secondLease.Scope.ActionRequestAttempts);
        }
        finally
        {
            secondLease.Dispose();
        }

        Assert.False(FrameworkUpdateScope.IsActive);
    }
}
