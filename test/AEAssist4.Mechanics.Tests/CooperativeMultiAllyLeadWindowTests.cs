using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>CooperativeHazardResolver 多队友并发前置窗（MultiAllyImmediateLeadSec）回归测试。</summary>
public sealed class CooperativeMultiAllyLeadWindowTests
{
    private const ulong TankId = 201UL;
    private const ulong Ally1Id = 301UL;
    private const ulong Ally2Id = 302UL;
    private const ulong Ally3Id = 303UL;
    private const ulong Ally4Id = 304UL;

    private static AllyKinematicsTracker CreateTrackedParty(float nowSec)
    {
        var tracker = new AllyKinematicsTracker();
        AllySnapshot[] allies =
        [
            new() { EntityId = TankId, Position = new Vector2(0f, -3f), Role = JobRole.Tank },
            new() { EntityId = Ally1Id, Position = new Vector2(1f, 0f), Role = JobRole.Healer },
            new() { EntityId = Ally2Id, Position = new Vector2(-1f, 0f), Role = JobRole.MeleeDps },
            new() { EntityId = Ally3Id, Position = new Vector2(0f, 2f), Role = JobRole.RangedDps },
            new() { EntityId = Ally4Id, Position = new Vector2(6f, 0f), Role = JobRole.MagicDps }
        ];
        tracker.Update(allies, Vector2.Zero, nowSec - 0.2f);
        tracker.Update(allies, Vector2.Zero, nowSec);
        return tracker;
    }

    [Fact]
    public void DistantMultiAllyBaitsBeyondLeadWindowStayOnSrdTrustOwnerUntilEnteringWindow()
    {
        var resolver = new CooperativeHazardResolver();
        var kinematics = CreateTrackedParty(nowSec: 20.0f);
        var selfPos = Vector2.Zero;
        Span<HazardPrimitive> resolved = new HazardPrimitive[16];
        Span<CooperativeHazardVisual> visuals = stackalloc CooperativeHazardVisual[16];

        // 4 个队友同时持有 8~12s 后判定的远期诱饵（兼测延迟快照 StartSec 与直接 StartSec=nowSec 两种形式）。
        ReadOnlySpan<HazardPrimitive> distantBaits =
        [
            HazardPrimitive.CreateCircle(new Vector2(1f, 0f), 6f, startSec: 29.65f, endSec: 30.0f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally1Id, id: 101u),
            HazardPrimitive.CreateCircle(new Vector2(-1f, 0f), 6f, startSec: 29.65f, endSec: 30.0f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally2Id, id: 102u),
            HazardPrimitive.CreateCircle(new Vector2(0f, 2f), 6f, startSec: 20.0f, endSec: 30.0f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally3Id, id: 103u),
            HazardPrimitive.CreateCircle(new Vector2(6f, 0f), 6f, startSec: 31.65f, endSec: 32.0f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally4Id, id: 104u)
        ];

        var earlyOut = resolver.Resolve(distantBaits, kinematics, SrdResolverOptions.Default, selfPos, 6f, nowSec: 20.0f, 0.25f, resolved, visuals);
        Assert.Equal(0, earlyOut.ResolvedHazardCount);
        Assert.False(earlyOut.AnyFallbackEvade);
        Assert.Equal(4, earlyOut.VisualCount);
        for (var i = 0; i < earlyOut.VisualCount; i++)
            Assert.Equal(CooperativeHazardState.TrustOwner, visuals[i].State);

        // 时间推进至 t=25.0s：前 3 个诱饵进入 5.0s 前置窗（remainingSec=4.65s / 5.0s），第 4 个仍在 6.65s 外。
        var midOut = resolver.Resolve(distantBaits, kinematics, SrdResolverOptions.Default, selfPos, 6f, nowSec: 25.0f, 0.25f, resolved, visuals);
        Assert.Equal(3, midOut.ResolvedHazardCount);
        Assert.True(midOut.AnyFallbackEvade);
        Assert.Contains(resolved[..midOut.ResolvedHazardCount].ToArray(), h => h.Id == 101u && h.Certainty == HazardCertainty.DeterministicStatic);
        Assert.Contains(resolved[..midOut.ResolvedHazardCount].ToArray(), h => h.Id == 102u && h.Certainty == HazardCertainty.DeterministicStatic);
        Assert.Contains(resolved[..midOut.ResolvedHazardCount].ToArray(), h => h.Id == 103u && h.Certainty == HazardCertainty.DeterministicStatic);
        Assert.DoesNotContain(resolved[..midOut.ResolvedHazardCount].ToArray(), h => h.Id == 104u);
    }

    [Fact]
    public void MultiAllyLeadWindowBoundaryPromotesAtOrBelow5SecAndDefersJustAbove5Sec()
    {
        var resolver = new CooperativeHazardResolver();
        var kinematics = CreateTrackedParty(nowSec: 10.0f);
        Span<HazardPrimitive> resolved = new HazardPrimitive[8];
        Span<CooperativeHazardVisual> visuals = stackalloc CooperativeHazardVisual[8];

        ReadOnlySpan<HazardPrimitive> spreads =
        [
            HazardPrimitive.CreateCircle(new Vector2(1f, 0f), 5f, startSec: 15.05f, endSec: 15.40f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally1Id, id: 201u),
            HazardPrimitive.CreateCircle(new Vector2(9f, 0f), 5f, startSec: 15.05f, endSec: 15.40f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally2Id, id: 202u)
        ];

        // remainingSec = 5.05s > DefaultMultiAllyImmediateLeadSec (5.0s) -> 暂不升格。
        var justOutside = resolver.Resolve(spreads, kinematics, SrdResolverOptions.Default, Vector2.Zero, 6f, nowSec: 10.0f, 0.25f, resolved, visuals);
        Assert.Equal(0, justOutside.ResolvedHazardCount);
        Assert.False(justOutside.AnyFallbackEvade);

        // remainingSec = 5.00s <= DefaultMultiAllyImmediateLeadSec (5.0s) -> 立即升格。
        var atBoundary = resolver.Resolve(spreads, kinematics, SrdResolverOptions.Default, Vector2.Zero, 6f, nowSec: 10.05f, 0.25f, resolved, visuals);
        Assert.Equal(2, atBoundary.ResolvedHazardCount);
        Assert.True(atBoundary.AnyFallbackEvade);
        Assert.Equal(HazardCertainty.DeterministicStatic, resolved[0].Certainty);
        Assert.Equal(HazardCertainty.DeterministicStatic, resolved[1].Certainty);
    }

    [Fact]
    public void SingleNearBaitPlusDistantBaitDoesNotTriggerMultiAllySimultaneous()
    {
        var resolver = new CooperativeHazardResolver();
        var kinematics = CreateTrackedParty(nowSec: 10.0f);
        Span<HazardPrimitive> resolved = new HazardPrimitive[8];
        Span<CooperativeHazardVisual> visuals = stackalloc CooperativeHazardVisual[8];

        ReadOnlySpan<HazardPrimitive> mixed =
        [
            HazardPrimitive.CreateCircle(new Vector2(1f, 0f), 5f, startSec: 13.5f, endSec: 13.85f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally1Id, id: 301u),
            HazardPrimitive.CreateCircle(new Vector2(9f, 0f), 5f, startSec: 20.0f, endSec: 20.35f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally2Id, id: 302u)
        ];

        // 仅 Ally1 处于 5.0s 前置窗内（remainingSec=3.5s），Ally2 远在 10.0s 外 -> distinctOwnerCount=1，不触发 multiAllySimultaneous。
        var output = resolver.Resolve(mixed, kinematics, SrdResolverOptions.Default, Vector2.Zero, 6f, nowSec: 10.0f, 0.25f, resolved, visuals);
        Assert.Equal(0, output.ResolvedHazardCount);
        Assert.False(output.AnyFallbackEvade);
        Assert.Equal(CooperativeHazardState.TrustOwner, visuals[0].State);
        Assert.Equal(CooperativeHazardState.TrustOwner, visuals[1].State);
    }

    [Fact]
    public void TankCircleAndUnownedRemainImmediateWithoutDumpingDistantAllyBaitsOnFallback()
    {
        var resolver = new CooperativeHazardResolver();
        var kinematics = CreateTrackedParty(nowSec: 10.0f);
        Span<HazardPrimitive> resolved = new HazardPrimitive[8];
        Span<CooperativeHazardVisual> visuals = stackalloc CooperativeHazardVisual[8];

        ReadOnlySpan<HazardPrimitive> hazards =
        [
            // 坦克圆形死刑（8s 后）且覆盖玩家 -> 必须立即升格并触发 FallbackEvade。
            HazardPrimitive.CreateCircle(new Vector2(0f, -3f), 5f, startSec: 18.0f, endSec: 18.35f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: TankId, id: 401u),
            // 无归属动态危险（9s 后） -> 必须立即升格。
            HazardPrimitive.CreateCircle(new Vector2(12f, 0f), 4f, startSec: 19.0f, endSec: 19.35f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: 0UL, id: 402u),
            // 两个 10s 后的远期队友诱饵 -> 即使坦克死刑触发 anyFallback，也不得被连带倾倒进确定性障碍集。
            HazardPrimitive.CreateCircle(new Vector2(1f, 0f), 6f, startSec: 20.0f, endSec: 20.35f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally1Id, id: 403u),
            HazardPrimitive.CreateCircle(new Vector2(-1f, 0f), 6f, startSec: 20.0f, endSec: 20.35f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally2Id, id: 404u)
        ];

        var output = resolver.Resolve(hazards, kinematics, SrdResolverOptions.Default, Vector2.Zero, 6f, nowSec: 10.0f, 0.25f, resolved, visuals);
        Assert.True(output.AnyFallbackEvade);
        Assert.Equal(2, output.ResolvedHazardCount);
        var ids = resolved[..output.ResolvedHazardCount].ToArray().Select(h => h.Id).ToArray();
        Assert.Contains(401u, ids);
        Assert.Contains(402u, ids);
        Assert.DoesNotContain(403u, ids);
        Assert.DoesNotContain(404u, ids);
    }

    [Fact]
    public void ZeroMultiAllyLeadUsesDefaultAndCustomOrNegativeValuesAreRespected()
    {
        var resolver = new CooperativeHazardResolver();
        var kinematics = CreateTrackedParty(nowSec: 10.0f);
        Span<HazardPrimitive> resolved = new HazardPrimitive[8];
        Span<CooperativeHazardVisual> visuals = stackalloc CooperativeHazardVisual[8];

        // 模拟 MechanicsSettings.ToSrdOptions() 未显式赋值 MultiAllyImmediateLeadSec（结构默认值 0f）。
        var zeroLeadOptions = new SrdResolverOptions
        {
            Enabled = true,
            AlertLeadSec = 1.0f,
            SnapshotCushionSec = 0.45f,
            HysteresisSec = 0.4f,
            ReverseApproachExtraMarginSec = 0.3f,
            MinEffectiveEscapeSpeedYalmsPerSec = 1.5f
        };
        Assert.Equal(0f, zeroLeadOptions.MultiAllyImmediateLeadSec);

        ReadOnlySpan<HazardPrimitive> activeSpreads =
        [
            HazardPrimitive.CreateCircle(new Vector2(1f, 0f), 5f, startSec: 14.65f, endSec: 15.0f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally1Id, id: 501u),
            HazardPrimitive.CreateCircle(new Vector2(9f, 0f), 5f, startSec: 14.65f, endSec: 15.0f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally2Id, id: 502u)
        ];
        var activeOut = resolver.Resolve(activeSpreads, kinematics, zeroLeadOptions, Vector2.Zero, 6f, nowSec: 10.0f, 0.25f, resolved, visuals);
        Assert.Equal(2, activeOut.ResolvedHazardCount);

        resolver.Reset();
        ReadOnlySpan<HazardPrimitive> distantSpreads =
        [
            HazardPrimitive.CreateCircle(new Vector2(1f, 0f), 5f, startSec: 19.65f, endSec: 20.0f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally1Id, id: 503u),
            HazardPrimitive.CreateCircle(new Vector2(9f, 0f), 5f, startSec: 19.65f, endSec: 20.0f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally2Id, id: 504u)
        ];
        var distantOut = resolver.Resolve(distantSpreads, kinematics, zeroLeadOptions, Vector2.Zero, 6f, nowSec: 10.0f, 0.25f, resolved, visuals);
        Assert.Equal(0, distantOut.ResolvedHazardCount);

        // 自定义 3.0s 窗口：4.65s 暂不升格，推进至 2.65s 后升格。
        resolver.Reset();
        var customOptions = SrdResolverOptions.Default with { MultiAllyImmediateLeadSec = 3.0f };
        var customEarly = resolver.Resolve(activeSpreads, kinematics, customOptions, Vector2.Zero, 6f, nowSec: 10.0f, 0.25f, resolved, visuals);
        Assert.Equal(0, customEarly.ResolvedHazardCount);
        var customInside = resolver.Resolve(activeSpreads, kinematics, customOptions, Vector2.Zero, 6f, nowSec: 12.0f, 0.25f, resolved, visuals);
        Assert.Equal(2, customInside.ResolvedHazardCount);

        // 负数禁用多队友提前升格：4.65s 不升格，但当 Ally1 于 0.75s 进入 SRD FallbackEvade 时，同帧近端 Ally2 仍暴露，远期 Ally3 不倾倒。
        resolver.Reset();
        var disabledOptions = SrdResolverOptions.Default with { MultiAllyImmediateLeadSec = -1f };
        var disabledEarly = resolver.Resolve(activeSpreads, kinematics, disabledOptions, Vector2.Zero, 6f, nowSec: 10.0f, 0.25f, resolved, visuals);
        Assert.Equal(0, disabledEarly.ResolvedHazardCount);

        ReadOnlySpan<HazardPrimitive> fallbackWithDistant =
        [
            HazardPrimitive.CreateCircle(new Vector2(1f, 0f), 5f, startSec: 14.65f, endSec: 15.0f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally1Id, id: 505u),
            HazardPrimitive.CreateCircle(new Vector2(9f, 0f), 5f, startSec: 14.65f, endSec: 15.0f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally2Id, id: 506u),
            HazardPrimitive.CreateCircle(new Vector2(-9f, 0f), 5f, startSec: 23.65f, endSec: 24.0f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally3Id, id: 507u)
        ];
        var fallbackOut = resolver.Resolve(fallbackWithDistant, kinematics, disabledOptions, Vector2.Zero, 6f, nowSec: 13.9f, 0.25f, resolved, visuals);
        Assert.True(fallbackOut.AnyFallbackEvade);
        Assert.Equal(2, fallbackOut.ResolvedHazardCount);
        var fallbackIds = resolved[..fallbackOut.ResolvedHazardCount].ToArray().Select(h => h.Id).ToArray();
        Assert.Contains(505u, fallbackIds);
        Assert.Contains(506u, fallbackIds);
        Assert.DoesNotContain(507u, fallbackIds);
    }

    [Fact]
    public void DistantMultiAllyBaitsDoNotTriggerSyncRealtimeGuardImminentReflexFallback()
    {
        var resolver = new CooperativeHazardResolver();
        var kinematics = CreateTrackedParty(nowSec: 20.0f);
        var selfPos = Vector2.Zero;
        Span<HazardPrimitive> resolved = new HazardPrimitive[16];
        Span<CooperativeHazardVisual> visuals = stackalloc CooperativeHazardVisual[16];

        // 复现远期多队友铺场诱饵（StartSec=nowSec, EndSec=now+10s）场景：经协同解析过滤后不得触发 SyncRealtimeGuard 反射抖动。
        ReadOnlySpan<HazardPrimitive> distantBlanket =
        [
            HazardPrimitive.CreateCircle(new Vector2(1f, 0f), 6f, startSec: 20.0f, endSec: 30.0f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally1Id, id: 601u),
            HazardPrimitive.CreateCircle(new Vector2(-1f, 0f), 6f, startSec: 20.0f, endSec: 30.0f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally2Id, id: 602u),
            HazardPrimitive.CreateCircle(new Vector2(0f, 2f), 6f, startSec: 20.0f, endSec: 30.0f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally3Id, id: 603u)
        ];

        var coopOut = resolver.Resolve(distantBlanket, kinematics, SrdResolverOptions.Default, selfPos, 6f, nowSec: 20.0f, 0.25f, resolved, visuals);
        Assert.Equal(0, coopOut.ResolvedHazardCount);

        var guard = new SyncRealtimeGuard();
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 16f);
        var guardInput = new RealtimeGuardInput
        {
            NowSec = 20.0f,
            SampledAtMs = 20_000L,
            SelfPositionXZ = selfPos,
            SelfFacingRad = 0f,
            MoveSpeedYalmsPerSec = 6f,
            WalkableDomain = WalkableDomain.FromArena(arena),
            Goal = GoalSpec.None(),
            SolverConfig = SolverConfig.Default,
            LatencyBudget = LatencyBudgetModel.Default
        };
        var decision = guard.Evaluate(in guardInput, resolved[..coopOut.ResolvedHazardCount], ReadOnlySpan<ForbiddenFacingArc>.Empty);

        Assert.Equal(RealtimeGuardReason.IdleSafe, decision.Reason);
        Assert.False(decision.NeedsMove);
    }
}
