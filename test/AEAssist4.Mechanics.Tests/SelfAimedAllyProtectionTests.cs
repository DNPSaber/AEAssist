using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>共享层自导定向危险（SelfOwnedDynamic Rect/Cone）队友保护反投影扇形回归测试。</summary>
public sealed class SelfAimedAllyProtectionTests
{
    private const ulong SelfId = 1UL;
    private const ulong LiveAllyId = 2UL;
    private const ulong DeadAllyId = 3UL;
    private const ulong FarAllyId = 4UL;

    [Fact]
    public void SelfOwnedDynamicRectFromRemoteOrigin_ProjectsProtectionConeForLiveAlliesAndClearsSweepingBeam()
    {
        var origin = new Vector2(0f, -50f);
        var selfPos = new Vector2(7.9f, -36.6f);
        var liveAllyPos = new Vector2(1.0f, -44.0f);
        var deadAllyPos = new Vector2(-6.0f, -50.0f);
        var farAllyPos = new Vector2(0f, -100.0f);

        var tracker = new AllyKinematicsTracker();
        tracker.Update(
        [
            new AllySnapshot { EntityId = SelfId, Position = selfPos, Role = JobRole.RangedDps },
            new AllySnapshot { EntityId = LiveAllyId, Position = liveAllyPos, Role = JobRole.Healer },
            new AllySnapshot { EntityId = DeadAllyId, Position = deadAllyPos, Role = JobRole.Tank, StatusFlags = AllyStatusFlags.Dead },
            new AllySnapshot { EntityId = FarAllyId, Position = farAllyPos, Role = JobRole.MeleeDps }
        ], origin, nowSec: 10f);

        var resolver = new CooperativeHazardResolver();
        Span<HazardPrimitive> resolved = new HazardPrimitive[8];
        Span<CooperativeHazardVisual> visuals = stackalloc CooperativeHazardVisual[8];

        // 1. 超过前置窗（剩余 8s > 5s）时不提前铺设保护扇形。
        ReadOnlySpan<HazardPrimitive> early =
        [
            HazardPrimitive.CreateRect(origin, 0f, 40f, 3f, 0f, 18.0f, 18.35f, HazardCertainty.SelfOwnedDynamic, ownerEntityId: SelfId, id: 101u)
        ];
        var earlyOut = resolver.Resolve(early, tracker, SrdResolverOptions.Default, selfPos, 6f, nowSec: 10f, safetyMarginYalms: 0.25f, resolved, visuals, selfEntityId: SelfId);
        Assert.Equal(0, earlyOut.ResolvedHazardCount);

        // 2. 进入前置窗（剩余 3s <= 5s）后，仅为活着的射程内队友生成保护扇形（跳过自己、阵亡、超射程）。
        ReadOnlySpan<HazardPrimitive> imminent =
        [
            HazardPrimitive.CreateRect(origin, 0f, 40f, 3f, 0f, 13.0f, 13.35f, HazardCertainty.SelfOwnedDynamic, ownerEntityId: SelfId, id: 101u)
        ];
        var outImminent = resolver.Resolve(imminent, tracker, SrdResolverOptions.Default, selfPos, 6f, nowSec: 10f, safetyMarginYalms: 0.25f, resolved, visuals, selfEntityId: SelfId);
        Assert.Equal(1, outImminent.ResolvedHazardCount);
        Assert.Equal(HazardKind.Cone, resolved[0].Kind);
        Assert.Equal(HazardCertainty.DeterministicStatic, resolved[0].Certainty);
        Assert.Equal(LiveAllyId, resolved[0].OwnerEntityId);

        // 3. 经求解器规划移动后，玩家实际射出的半宽 3y 激光不得扫中存活队友。
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(origin, 20f));
        var plan = solver.Solve(ws, in domain, resolved[..outImminent.ResolvedHazardCount], GoalSpec.None(), SolverPlayerState.Standing(selfPos, 6f), nowSec: 10f, SolverConfig.Default);
        Assert.True(plan.NeedsMove);

        var delta = plan.TargetPoint - origin;
        var actualBeam = HazardPrimitive.CreateRect(origin, MathF.Atan2(delta.X, delta.Y), 40f, 3f, 0f, 13.0f, 13.35f);
        Assert.True(actualBeam.SignedDistance(liveAllyPos) > 0f);
    }

    [Fact]
    public void SelfOwnedDynamicConeFromRemoteOrigin_ProjectsMatchingHalfAngleConeForAllies()
    {
        var origin = Vector2.Zero;
        var selfPos = new Vector2(12f, 2f);
        var allyPos = new Vector2(6f, 0f);

        var tracker = new AllyKinematicsTracker();
        tracker.Update(
        [
            new AllySnapshot { EntityId = SelfId, Position = selfPos, Role = JobRole.RangedDps },
            new AllySnapshot { EntityId = LiveAllyId, Position = allyPos, Role = JobRole.Healer }
        ], origin, nowSec: 5f);

        var resolver = new CooperativeHazardResolver();
        Span<HazardPrimitive> resolved = new HazardPrimitive[8];
        Span<CooperativeHazardVisual> visuals = stackalloc CooperativeHazardVisual[8];

        const float halfAngle = MathF.PI / 6f;
        ReadOnlySpan<HazardPrimitive> raw =
        [
            HazardPrimitive.CreateCone(origin, MathF.PI * 0.5f, 30f, halfAngle, 7.0f, 7.35f, HazardCertainty.SelfOwnedDynamic, ownerEntityId: SelfId, id: 202u)
        ];
        var output = resolver.Resolve(raw, tracker, SrdResolverOptions.Default, selfPos, 6f, nowSec: 5f, safetyMarginYalms: 0.25f, resolved, visuals, selfEntityId: SelfId);
        Assert.Equal(1, output.ResolvedHazardCount);
        Assert.Equal(HazardKind.Cone, resolved[0].Kind);
        Assert.True(resolved[0].Param2 > halfAngle);

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(origin, 20f));
        var plan = solver.Solve(ws, in domain, resolved[..output.ResolvedHazardCount], GoalSpec.None(), SolverPlayerState.Standing(selfPos, 6f), nowSec: 5f, SolverConfig.Default);
        Assert.True(plan.NeedsMove);

        var delta = plan.TargetPoint - origin;
        var actualCone = HazardPrimitive.CreateCone(origin, MathF.Atan2(delta.X, delta.Y), 30f, halfAngle, 7.0f, 7.35f);
        Assert.True(actualCone.SignedDistance(allyPos) > 0f);
    }

    [Fact]
    public void SelfOwnedDynamicCircleAtSelfOrigin_RemainsFilteredEvenWithTrackedAllies()
    {
        var selfPos = new Vector2(5f, 5f);
        var tracker = new AllyKinematicsTracker();
        tracker.Update(
        [
            new AllySnapshot { EntityId = SelfId, Position = selfPos, Role = JobRole.RangedDps },
            new AllySnapshot { EntityId = LiveAllyId, Position = new Vector2(6f, 5f), Role = JobRole.Healer }
        ], Vector2.Zero, nowSec: 5f);

        var resolver = new CooperativeHazardResolver();
        Span<HazardPrimitive> resolved = new HazardPrimitive[4];
        Span<CooperativeHazardVisual> visuals = stackalloc CooperativeHazardVisual[4];
        ReadOnlySpan<HazardPrimitive> raw =
        [
            HazardPrimitive.CreateCircle(selfPos, 6f, 6.0f, 6.35f, HazardCertainty.SelfOwnedDynamic, ownerEntityId: SelfId, id: 303u)
        ];

        var output = resolver.Resolve(raw, tracker, SrdResolverOptions.Default, selfPos, 6f, nowSec: 5f, safetyMarginYalms: 0.25f, resolved, visuals, selfEntityId: SelfId);
        Assert.Equal(0, output.ResolvedHazardCount);
    }
}
