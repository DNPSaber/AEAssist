using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// <see cref="PostCastKnockbackHoldTracker"/>、<see cref="KnockbackArbitrator"/> 规划窗口与
/// <see cref="DisplacementAttributionTracker"/> 过期边界回归测试。
/// </summary>
[Collection(AllocationMeasurementCollection.Name)]
public sealed class PostCastKnockbackHoldTests
{
    private const uint TestTerritoryId = 1138u;
    private const ulong BossEntityId = 0x4000_1234UL;
    private const uint KnockbackActionId = 32701u;

    private static ArenaBounds CreateArena() => ArenaBounds.CreateCircle(Vector2.Zero, 20f);

    private static KinematicsSpec CreateDirectionalKnockback(
        float startSec,
        float endSec,
        bool immuneCanNegate = true,
        float distanceYalms = 15f) => new()
        {
            Kind = KinematicsKind.Knockback,
            ActionId = KnockbackActionId,
            SourceEntityId = BossEntityId,
            OriginXZ = Vector2.Zero,
            DirectionRad = 0f, // +Z
            DistanceYalms = distanceYalms,
            StartSec = startSec,
            EndSec = endSec,
            IsRadial = false,
            ImmuneCanNegate = immuneCanNegate
        };

    [Fact]
    public void PromotesOnCastFinished_AndEmitsPreImageHazard()
    {
        var tracker = new PostCastKnockbackHoldTracker();
        var arena = CreateArena();
        var kb = CreateDirectionalKnockback(startSec: 1.0f, endSec: 5.0f);
        var hazards = new HazardPrimitive[PostCastKnockbackHoldTracker.MaxKnockbacks];
        Span<uint> actionIds = stackalloc uint[PostCastKnockbackHoldTracker.MaxKnockbacks];

        // 第 1 帧：活跃未豁免击退被记录，不发射保活危险。
        tracker.ClearCurrentLive();
        tracker.RecordCurrentLive(in kb, wasExempt: false);
        var count1 = tracker.UpdateAndEmitHazards(
            in arena, new Vector2(0f, 2f), nowSec: 4.8f, TestTerritoryId,
            inCombat: true, isDead: false, hasAntiKnockbackImmunity: false,
            events: ReadOnlySpan<CombatEvent>.Empty,
            hazards, actionIds, out var active1);
        Assert.Equal(0, count1);
        Assert.False(active1);

        // 第 2 帧：读条结束且出现 CastFinished 事件，晋升为保活逆像危险。
        Span<CombatEvent> finishEvents =
        [
            new CombatEvent(CombatEventKind.CastFinished, BossEntityId, KnockbackActionId, 5_000L, 0, 1UL)
        ];
        var count2 = tracker.UpdateAndEmitHazards(
            in arena, new Vector2(0f, 2f), nowSec: 5.0f, TestTerritoryId,
            inCombat: true, isDead: false, hasAntiKnockbackImmunity: false,
            events: finishEvents,
            hazards, actionIds, out var active2);

        Assert.Equal(1, count2);
        Assert.True(active2);
        Assert.Equal(HazardKind.KnockbackPreImage, hazards[0].Kind);
        Assert.Equal(KnockbackActionId, actionIds[0]);
        Assert.Equal(5.0f, hazards[0].StartSec, 3);
        Assert.Equal(5.85f, hazards[0].EndSec, 3);

        // 超过 MaxHoldSec (0.85s) 后自动失效。
        var count3 = tracker.UpdateAndEmitHazards(
            in arena, new Vector2(0f, 2f), nowSec: 5.86f, TestTerritoryId,
            inCombat: true, isDead: false, hasAntiKnockbackImmunity: false,
            events: ReadOnlySpan<CombatEvent>.Empty,
            hazards, actionIds, out var active3);
        Assert.Equal(0, count3);
        Assert.False(active3);
    }

    [Fact]
    public void ClearsEarlyOnObservedKnockbackVelocity()
    {
        var tracker = new PostCastKnockbackHoldTracker();
        var arena = CreateArena();
        var kb = CreateDirectionalKnockback(startSec: 1.0f, endSec: 5.0f);
        var hazards = new HazardPrimitive[PostCastKnockbackHoldTracker.MaxKnockbacks];
        Span<uint> actionIds = stackalloc uint[PostCastKnockbackHoldTracker.MaxKnockbacks];

        tracker.RecordCurrentLive(in kb, wasExempt: false);
        _ = tracker.UpdateAndEmitHazards(
            in arena, new Vector2(0f, 0f), nowSec: 4.9f, TestTerritoryId,
            inCombat: true, isDead: false, hasAntiKnockbackImmunity: false,
            ReadOnlySpan<CombatEvent>.Empty, hazards, actionIds, out _);

        Span<CombatEvent> finishEvents =
        [
            new CombatEvent(CombatEventKind.CastFinished, BossEntityId, KnockbackActionId, 5_000L, 0, 1UL)
        ];
        Assert.Equal(1, tracker.UpdateAndEmitHazards(
            in arena, new Vector2(0f, 0f), nowSec: 5.0f, TestTerritoryId,
            inCombat: true, isDead: false, hasAntiKnockbackImmunity: false,
            finishEvents, hazards, actionIds, out var activeBeforeMove));
        Assert.True(activeBeforeMove);

        // 0.1s 内沿预期 +Z 方向被高速击退 2.0y（20 y/s > 11.5 y/s），立即早停清除。
        var countAfterPush = tracker.UpdateAndEmitHazards(
            in arena, new Vector2(0f, 2.0f), nowSec: 5.10f, TestTerritoryId,
            inCombat: true, isDead: false, hasAntiKnockbackImmunity: false,
            ReadOnlySpan<CombatEvent>.Empty, hazards, actionIds, out var activeAfterPush);
        Assert.Equal(0, countAfterPush);
        Assert.False(activeAfterPush);
    }

    [Fact]
    public void ClearsOnCastCancelled()
    {
        var tracker = new PostCastKnockbackHoldTracker();
        var arena = CreateArena();
        var kb = CreateDirectionalKnockback(startSec: 1.0f, endSec: 5.0f);
        var hazards = new HazardPrimitive[PostCastKnockbackHoldTracker.MaxKnockbacks];
        Span<uint> actionIds = stackalloc uint[PostCastKnockbackHoldTracker.MaxKnockbacks];

        tracker.RecordCurrentLive(in kb, wasExempt: false);
        _ = tracker.UpdateAndEmitHazards(
            in arena, Vector2.Zero, nowSec: 4.9f, TestTerritoryId,
            inCombat: true, isDead: false, hasAntiKnockbackImmunity: false,
            ReadOnlySpan<CombatEvent>.Empty, hazards, actionIds, out _);

        Span<CombatEvent> finishEvents =
        [
            new CombatEvent(CombatEventKind.CastFinished, BossEntityId, KnockbackActionId, 5_000L, 0, 1UL)
        ];
        Assert.Equal(1, tracker.UpdateAndEmitHazards(
            in arena, Vector2.Zero, nowSec: 5.0f, TestTerritoryId,
            inCombat: true, isDead: false, hasAntiKnockbackImmunity: false,
            finishEvents, hazards, actionIds, out _));

        Span<CombatEvent> cancelEvents =
        [
            new CombatEvent(CombatEventKind.CastCancelled, BossEntityId, KnockbackActionId, 5_100L, 0, 2UL)
        ];
        var count = tracker.UpdateAndEmitHazards(
            in arena, Vector2.Zero, nowSec: 5.1f, TestTerritoryId,
            inCombat: true, isDead: false, hasAntiKnockbackImmunity: false,
            cancelEvents, hazards, actionIds, out var active);
        Assert.Equal(0, count);
        Assert.False(active);
    }

    [Fact]
    public void ClearsOnAntiKnockbackImmunity()
    {
        var tracker = new PostCastKnockbackHoldTracker();
        var arena = CreateArena();
        var kb = CreateDirectionalKnockback(startSec: 1.0f, endSec: 5.0f, immuneCanNegate: true);
        var hazards = new HazardPrimitive[PostCastKnockbackHoldTracker.MaxKnockbacks];
        Span<uint> actionIds = stackalloc uint[PostCastKnockbackHoldTracker.MaxKnockbacks];

        tracker.RecordCurrentLive(in kb, wasExempt: false);
        _ = tracker.UpdateAndEmitHazards(
            in arena, Vector2.Zero, nowSec: 4.9f, TestTerritoryId,
            inCombat: true, isDead: false, hasAntiKnockbackImmunity: false,
            ReadOnlySpan<CombatEvent>.Empty, hazards, actionIds, out _);

        Span<CombatEvent> finishEvents =
        [
            new CombatEvent(CombatEventKind.CastFinished, BossEntityId, KnockbackActionId, 5_000L, 0, 1UL)
        ];
        Assert.Equal(1, tracker.UpdateAndEmitHazards(
            in arena, Vector2.Zero, nowSec: 5.0f, TestTerritoryId,
            inCombat: true, isDead: false, hasAntiKnockbackImmunity: false,
            finishEvents, hazards, actionIds, out _));

        var count = tracker.UpdateAndEmitHazards(
            in arena, Vector2.Zero, nowSec: 5.1f, TestTerritoryId,
            inCombat: true, isDead: false, hasAntiKnockbackImmunity: true,
            ReadOnlySpan<CombatEvent>.Empty, hazards, actionIds, out var active);
        Assert.Equal(0, count);
        Assert.False(active);
    }

    [Fact]
    public void ResetsOnTerritoryChangeAndOutOfCombat()
    {
        var tracker = new PostCastKnockbackHoldTracker();
        var arena = CreateArena();
        var kb = CreateDirectionalKnockback(startSec: 1.0f, endSec: 5.0f);
        var hazards = new HazardPrimitive[PostCastKnockbackHoldTracker.MaxKnockbacks];
        Span<uint> actionIds = stackalloc uint[PostCastKnockbackHoldTracker.MaxKnockbacks];
        Span<CombatEvent> finishEvents =
        [
            new CombatEvent(CombatEventKind.CastFinished, BossEntityId, KnockbackActionId, 5_000L, 0, 1UL)
        ];

        // 切区重置
        tracker.RecordCurrentLive(in kb, wasExempt: false);
        _ = tracker.UpdateAndEmitHazards(
            in arena, Vector2.Zero, nowSec: 4.9f, TestTerritoryId,
            inCombat: true, isDead: false, hasAntiKnockbackImmunity: false,
            ReadOnlySpan<CombatEvent>.Empty, hazards, actionIds, out _);
        Assert.Equal(1, tracker.UpdateAndEmitHazards(
            in arena, Vector2.Zero, nowSec: 5.0f, TestTerritoryId,
            inCombat: true, isDead: false, hasAntiKnockbackImmunity: false,
            finishEvents, hazards, actionIds, out _));
        Assert.Equal(0, tracker.UpdateAndEmitHazards(
            in arena, Vector2.Zero, nowSec: 5.1f, TestTerritoryId + 1u,
            inCombat: true, isDead: false, hasAntiKnockbackImmunity: false,
            ReadOnlySpan<CombatEvent>.Empty, hazards, actionIds, out var activeAfterZone));
        Assert.False(activeAfterZone);

        // 脱战重置
        tracker.RecordCurrentLive(in kb, wasExempt: false);
        _ = tracker.UpdateAndEmitHazards(
            in arena, Vector2.Zero, nowSec: 4.9f, TestTerritoryId,
            inCombat: true, isDead: false, hasAntiKnockbackImmunity: false,
            ReadOnlySpan<CombatEvent>.Empty, hazards, actionIds, out _);
        Assert.Equal(1, tracker.UpdateAndEmitHazards(
            in arena, Vector2.Zero, nowSec: 5.0f, TestTerritoryId,
            inCombat: true, isDead: false, hasAntiKnockbackImmunity: false,
            finishEvents, hazards, actionIds, out _));
        Assert.Equal(0, tracker.UpdateAndEmitHazards(
            in arena, Vector2.Zero, nowSec: 5.1f, TestTerritoryId,
            inCombat: false, isDead: false, hasAntiKnockbackImmunity: false,
            ReadOnlySpan<CombatEvent>.Empty, hazards, actionIds, out var activeAfterCombat));
        Assert.False(activeAfterCombat);
    }

    [Fact]
    public void UpdateAndEmitHazards_ZeroHeapAllocation()
    {
        var tracker = new PostCastKnockbackHoldTracker();
        var arena = CreateArena();
        var kb = CreateDirectionalKnockback(startSec: 1.0f, endSec: 5.0f);
        var hazards = new HazardPrimitive[PostCastKnockbackHoldTracker.MaxKnockbacks];
        Span<uint> actionIds = stackalloc uint[PostCastKnockbackHoldTracker.MaxKnockbacks];
        Span<CombatEvent> finishEvents =
        [
            new CombatEvent(CombatEventKind.CastFinished, BossEntityId, KnockbackActionId, 5_000L, 0, 1UL)
        ];

        // 预热
        tracker.RecordCurrentLive(in kb, wasExempt: false);
        _ = tracker.UpdateAndEmitHazards(
            in arena, Vector2.Zero, nowSec: 4.9f, TestTerritoryId,
            inCombat: true, isDead: false, hasAntiKnockbackImmunity: false,
            ReadOnlySpan<CombatEvent>.Empty, hazards, actionIds, out _);
        _ = tracker.UpdateAndEmitHazards(
            in arena, Vector2.Zero, nowSec: 5.0f, TestTerritoryId,
            inCombat: true, isDead: false, hasAntiKnockbackImmunity: false,
            finishEvents, hazards, actionIds, out _);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var totalEmitted = 0;
        for (var i = 0; i < 500; i++)
        {
            totalEmitted += tracker.UpdateAndEmitHazards(
                in arena, Vector2.Zero, nowSec: 5.2f, TestTerritoryId,
                inCombat: true, isDead: false, hasAntiKnockbackImmunity: false,
                ReadOnlySpan<CombatEvent>.Empty, hazards, actionIds, out _);
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(500, totalEmitted);
        Assert.Equal(0L, allocated);
    }

    [Fact]
    public void KnockbackArbitrator_EmitsAntiKnockbackWindow_ForPlanA_AndDefaultForOthers()
    {
        var arena = CreateArena();
        var kb = new KnockbackPreImage
        {
            Kind = KnockbackKind.Directional,
            OriginOrPushDirection = new Vector2(0f, 1f),
            DistanceYalms = 12f,
            ImpactSec = 4.6f,
            EndSec = 4.6f,
            CanBePreventedByAntiKnockback = true
        };

        // Plan A：发射激活窗口 (min=400, max=5200, target=3700)
        var planAInput = new KnockbackArbitrationInput
        {
            Knockback = kb,
            PlayerPositionXZ = new Vector2(0f, 2f),
            PlayerMoveSpeedYps = 6.0f,
            EffectiveGcdSec = 2.5f,
            NowSec = 0f,
            IsAntiKnockbackSkillReady = true,
            IsAntiKnockbackScheduled = true,
            LatencyBufferSec = 0.30f,
            FallbackThresholdSec = 1.2f
        };
        var planA = KnockbackArbitrator.Evaluate(in planAInput, in arena, ReadOnlySpan<HazardPrimitive>.Empty);
        Assert.Equal(KnockbackArbitrationMode.PlanA_UseAntiKnockback, planA.Mode);
        Assert.True(planA.AntiKnockbackWindow.IsActive);
        Assert.Equal(400L, planA.AntiKnockbackWindow.MinLeadMs);
        Assert.Equal(5_200L, planA.AntiKnockbackWindow.MaxLeadMs);
        Assert.Equal(3_700L, planA.AntiKnockbackWindow.TargetLeadMs);
        Assert.True(planA.AntiKnockbackWindow.Contains(4_600L));
        Assert.False(planA.AntiKnockbackWindow.Contains(400L));
        Assert.False(planA.AntiKnockbackWindow.Contains(5_201L));

        // 较高延迟预算收紧 MaxLeadMs：6.0 - 1.0 - 0.5 = 4.5s
        var highLatInput = planAInput with { LatencyBufferSec = 1.0f };
        var highLatPlan = KnockbackArbitrator.Evaluate(in highLatInput, in arena, ReadOnlySpan<HazardPrimitive>.Empty);
        Assert.Equal(4_500L, highLatPlan.AntiKnockbackWindow.MaxLeadMs);

        // AlreadyImmuneStay：窗口保持默认未激活
        var immuneInput = planAInput with { HasObservedImmunityBuff = true, ObservedImmunityRemainingSec = 6.0f };
        var immunePlan = KnockbackArbitrator.Evaluate(in immuneInput, in arena, ReadOnlySpan<HazardPrimitive>.Empty);
        Assert.Equal(KnockbackArbitrationMode.AlreadyImmuneStay, immunePlan.Mode);
        Assert.False(immunePlan.AntiKnockbackWindow.IsActive);
        Assert.Equal(default, immunePlan.AntiKnockbackWindow);

        // Plan B 不可免疫：窗口保持默认未激活
        var unpreventableInput = planAInput with { Knockback = kb with { CanBePreventedByAntiKnockback = false } };
        var unpreventablePlan = KnockbackArbitrator.Evaluate(in unpreventableInput, in arena, ReadOnlySpan<HazardPrimitive>.Empty);
        Assert.Equal(KnockbackArbitrationMode.PlanB_PrePositionMandatory, unpreventablePlan.Mode);
        Assert.False(unpreventablePlan.AntiKnockbackWindow.IsActive);
        Assert.Equal(default, unpreventablePlan.AntiKnockbackWindow);
    }

    [Fact]
    public void DisplacementAttributionTracker_ExactExpiryBoundary_ExpiresReceiptAndPosition()
    {
        const long expiryMs = 2_000L;
        var attempt = new AttemptId(1L, 10L);

        // ObserveReceipt 在 nowMs == ExpiryMs 时必须立即过期。
        var receiptTracker = new DisplacementAttributionTracker();
        receiptTracker.Begin(new DisplacementExpectation
        {
            Attempt = attempt,
            Session = 1,
            Generation = 1,
            ActualId = 7001u,
            OriginXZ = Vector2.Zero,
            ExpectedLandingXZ = new Vector2(10f, 0f),
            ExpectedRadiusYalms = 1.5f,
            ExpiryMs = expiryMs,
            IsFireAndForget = false,
            IsBlink = true
        });
        Assert.Equal(DisplacementAttributionOutcome.Expired, receiptTracker.ObserveReceipt(attempt, expiryMs));
        Assert.False(receiptTracker.HasExpectation);

        // ObservePosition 在 nowMs == ExpiryMs 时必须立即返回 Expired。
        var posTracker = new DisplacementAttributionTracker();
        posTracker.Begin(new DisplacementExpectation
        {
            Attempt = attempt,
            Session = 1,
            Generation = 1,
            ActualId = 7001u,
            OriginXZ = Vector2.Zero,
            ExpectedLandingXZ = new Vector2(10f, 0f),
            ExpectedRadiusYalms = 1.5f,
            ExpiryMs = expiryMs,
            IsFireAndForget = false,
            IsBlink = true
        });
        Assert.Equal(DisplacementAttributionOutcome.ReceiptBeforeLanding, posTracker.ObserveReceipt(attempt, expiryMs - 1L));
        Assert.Equal(
            DisplacementAttributionOutcome.Expired,
            posTracker.ObservePosition(new Vector2(10f, 0f), expiryMs, pointWalkable: true, landingSafe: true, sampleIsLanding: true));
        Assert.False(posTracker.HasExpectation);
    }
}
