using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>RuntimeDeathwallLearner 运行时在线即死圈自学习、误判防护、三层求交与零分配回归测试。</summary>
[Collection(AllocationMeasurementCollection.Name)]
public sealed class RuntimeDeathwallLearnerTests
{
    private static readonly Vector2 Center = new(100f, 100f);
    private const ulong SelfId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
    private const ulong Ally2Id = 0x1000_0003UL;
    private const ulong BossId = 0x4000_0001UL;

    [Fact]
    public void CircleUnbounded_LearnsAndTightensRadius_OnUnattributedOuterDeaths()
    {
        var learner = new RuntimeDeathwallLearner();
        var unbounded = ArenaBounds.CreateUnbounded();

        // 第 1 帧：双方存活，确立 Boss 中心 (100,100) 与初始存活状态。
        var f0 = BuildFrame(
            nowMs: 1000,
            selfPos: Center + new Vector2(10f, 0f),
            party:
            [
                Party(2, Ally1Id, Center + new Vector2(15f, 0f), isDead: false),
                Party(3, Ally2Id, Center + new Vector2(0f, 15f), isDead: false),
            ]);
        Assert.False(learner.Observe(in f0, in unbounded, null, [], Center + new Vector2(10f, 0f), 1.0f, true, true));
        Assert.False(learner.HasLearnedBounds);

        // 第 2 帧：Ally1 在 r=20y 无归因死亡 -> 学到 r=19.2y。
        var f1 = BuildFrame(
            nowMs: 2000,
            selfPos: Center + new Vector2(10f, 0f),
            party:
            [
                Party(2, Ally1Id, Center + new Vector2(20f, 0f), isDead: true),
                Party(3, Ally2Id, Center + new Vector2(0f, 15f), isDead: false),
            ]);
        Assert.True(learner.Observe(in f1, in unbounded, null, [], Center + new Vector2(10f, 0f), 2.0f, true, true));
        Assert.True(learner.HasLearnedBounds);
        Assert.Equal(ArenaBoundsKind.Circle, learner.LearnedBounds.Kind);
        Assert.Equal(100f, learner.LearnedBounds.Center.X, 2);
        Assert.Equal(100f, learner.LearnedBounds.Center.Y, 2);
        Assert.Equal(19.2f, learner.LearnedBounds.Param1, 2);
        Assert.Equal(1, learner.WallHitCount);

        // 第 3 帧：Ally2 在 r=18.5y 再次无归因死亡 -> 收紧至 r=17.7y。
        var f2 = BuildFrame(
            nowMs: 3000,
            selfPos: Center + new Vector2(10f, 0f),
            party:
            [
                Party(2, Ally1Id, Center + new Vector2(20f, 0f), isDead: true),
                Party(3, Ally2Id, Center + new Vector2(0f, 18.5f), isDead: true),
            ]);
        Assert.True(learner.Observe(in f2, in unbounded, null, [], Center + new Vector2(10f, 0f), 3.0f, true, true));
        Assert.Equal(17.7f, learner.LearnedBounds.Param1, 2);
        Assert.Equal(2, learner.WallHitCount);
    }

    [Fact]
    public void RejectsBossHazardHit_RecentEnemyAttack_AndCenterDeath()
    {
        var learner = new RuntimeDeathwallLearner();
        var unbounded = ArenaBounds.CreateUnbounded();

        // 预热安全正样本（确保外缘门控启用：最大安全半径 18y）。
        var warm = BuildFrame(
            nowMs: 1000,
            selfPos: Center + new Vector2(10f, 0f),
            party:
            [
                Party(2, Ally1Id, Center + new Vector2(18f, 0f), isDead: false),
                Party(3, Ally2Id, Center + new Vector2(0f, 18f), isDead: false),
                Party(4, 0x1000_0004UL, Center + new Vector2(4f, 0f), isDead: false),
            ]);
        for (var i = 0; i < 4; i++)
            learner.Observe(in warm, in unbounded, null, [], Center + new Vector2(10f, 0f), 1.0f + i * 0.2f, true, true);

        // 1. 处于活跃 Boss Hazard 内部死亡 -> 拒绝。
        var hazard = HazardPrimitive.CreateCircle(Center + new Vector2(20f, 0f), 4f, 1.5f, 3.0f);
        var hitHazardFrame = BuildFrame(
            nowMs: 2000,
            selfPos: Center + new Vector2(10f, 0f),
            party:
            [
                Party(2, Ally1Id, Center + new Vector2(20f, 0f), isDead: true),
                Party(3, Ally2Id, Center + new Vector2(0f, 18f), isDead: false),
                Party(4, 0x1000_0004UL, Center + new Vector2(4f, 0f), isDead: false),
            ]);
        Assert.False(learner.Observe(in hitHazardFrame, in unbounded, null, [hazard], Center + new Vector2(10f, 0f), 2.0f, true, true));

        // 2. 近期受敌方 ActionEffect 命中后死亡 -> 拒绝。
        var atkEv = new CombatEvent(CombatEventKind.ActionEffect, BossId, 9999u, 2200, 0, 1, Ally2Id);
        var atkFrame = BuildFrame(
            nowMs: 2200,
            selfPos: Center + new Vector2(10f, 0f),
            party:
            [
                Party(2, Ally1Id, Center + new Vector2(20f, 0f), isDead: true),
                Party(3, Ally2Id, Center + new Vector2(0f, 20f), isDead: false),
                Party(4, 0x1000_0004UL, Center + new Vector2(4f, 0f), isDead: false),
            ],
            events: [atkEv]);
        learner.Observe(in atkFrame, in unbounded, null, [], Center + new Vector2(10f, 0f), 2.2f, true, true);

        var deadAfterAtk = BuildFrame(
            nowMs: 2600,
            selfPos: Center + new Vector2(10f, 0f),
            party:
            [
                Party(2, Ally1Id, Center + new Vector2(20f, 0f), isDead: true),
                Party(3, Ally2Id, Center + new Vector2(0f, 20f), isDead: true),
                Party(4, 0x1000_0004UL, Center + new Vector2(4f, 0f), isDead: false),
            ]);
        Assert.False(learner.Observe(in deadAfterAtk, in unbounded, null, [], Center + new Vector2(10f, 0f), 2.6f, true, true));

        // 3. 场中 r=4y 无归因死亡 -> 拒绝。
        var centerDead = BuildFrame(
            nowMs: 3000,
            selfPos: Center + new Vector2(10f, 0f),
            party:
            [
                Party(2, Ally1Id, Center + new Vector2(20f, 0f), isDead: true),
                Party(3, Ally2Id, Center + new Vector2(0f, 20f), isDead: true),
                Party(4, 0x1000_0004UL, Center + new Vector2(4f, 0f), isDead: true),
            ]);
        Assert.False(learner.Observe(in centerDead, in unbounded, null, [], Center + new Vector2(10f, 0f), 3.0f, true, true));
        Assert.False(learner.HasLearnedBounds);
        Assert.Equal(0, learner.WallHitCount);
    }

    [Fact]
    public void BoundaryDotStatusApplied_TightensBoundsOnce_WithoutRepeatingWhileHeld()
    {
        var learner = new RuntimeDeathwallLearner();
        var unbounded = ArenaBounds.CreateUnbounded();

        var f0 = BuildFrame(
            nowMs: 1000,
            selfPos: Center,
            party: [Party(2, Ally1Id, Center + new Vector2(15f, 0f), isDead: false)]);
        learner.Observe(in f0, in unbounded, null, [], Center, 1.0f, true, true);

        // 第 1 次施加流血 (273) 在 r=20.0y -> 学到 19.2y。
        var bleed = new StatusSnapshot(Ally1Id, 273u, null, 10000L, 1);
        var f1 = BuildFrame(
            nowMs: 2000,
            selfPos: Center,
            party: [Party(2, Ally1Id, Center + new Vector2(20f, 0f), isDead: false)],
            statuses: [bleed]);
        Assert.True(learner.Observe(in f1, in unbounded, null, [], Center, 2.0f, true, true));
        Assert.Equal(19.2f, learner.LearnedBounds.Param1, 2);
        Assert.Equal(1, learner.WallHitCount);

        // 冷却期过后再持同一个 DoT 走到 r=18y（无新施加边沿）-> 不应重复触发收紧。
        var f2 = BuildFrame(
            nowMs: 5000,
            selfPos: Center,
            party: [Party(2, Ally1Id, Center + new Vector2(18f, 0f), isDead: false)],
            statuses: [bleed]);
        Assert.False(learner.Observe(in f2, in unbounded, null, [], Center, 5.0f, true, true));
        Assert.Equal(19.2f, learner.LearnedBounds.Param1, 2);
        Assert.Equal(1, learner.WallHitCount);
    }

    [Fact]
    public void RectArena_TightensTriggeredAxis_RespectingScriptRectAndRotation()
    {
        var learner = new RuntimeDeathwallLearner();
        var rot = MathF.PI * 0.25f;
        var scriptRect = ArenaBounds.CreateRect(Center, halfWidthYalms: 25f, halfLengthYalms: 25f, rotationRadians: rot);
        var uAxis = new Vector2(MathF.Cos(rot), MathF.Sin(rot));

        var f0 = BuildFrame(
            nowMs: 1000,
            selfPos: Center,
            party: [Party(2, Ally1Id, Center + uAxis * 15f, isDead: false)]);
        learner.Observe(in f0, in scriptRect, null, [], Center, 1.0f, true, true);

        // 宽侧 (u) 20.0y 触墙 -> 仅收紧宽侧至 19.2y，长侧维持脚本 25f，旋转角度保留。
        var f1 = BuildFrame(
            nowMs: 2000,
            selfPos: Center,
            party: [Party(2, Ally1Id, Center + uAxis * 20f, isDead: true)]);
        Assert.True(learner.Observe(in f1, in scriptRect, null, [], Center, 2.0f, true, true));
        Assert.Equal(ArenaBoundsKind.Rect, learner.LearnedBounds.Kind);
        Assert.Equal(rot, learner.LearnedBounds.RotationRadians, 3);
        Assert.Equal(19.2f, learner.LearnedBounds.Param1, 2);
        Assert.Equal(25.0f, learner.LearnedBounds.Param2, 2);
    }

    [Fact]
    public void WalkableDomain_IntersectsArena_LearnedDeathwall_AndDynamicFloorGrid()
    {
        var arena = ArenaBounds.CreateCircle(Center, 24f);
        var learned = ArenaBounds.CreateCircle(Center, 18f);
        var grid = new DynamicFloorGrid();
        grid.SetAnchorCenteredAt(Center, 0f);
        // 大片设为可走，但在东侧 (110, 100) 挖一个物理洞。
        for (var gz = 0; gz < DynamicFloorGrid.GridSide; gz++)
            for (var gx = 0; gx < DynamicFloorGrid.GridSide; gx++)
                grid.SetCellState(gx, gz, DynamicFloorCellState.Walkable, 0f);
        var holePos = Center + new Vector2(10f, 0f);
        var hx = (int)MathF.Floor((holePos.X - grid.AnchorOriginMinXZ.X) / DynamicFloorGrid.CellSizeYalms);
        var hz = (int)MathF.Floor((holePos.Y - grid.AnchorOriginMinXZ.Y) / DynamicFloorGrid.CellSizeYalms);
        grid.SetCellState(hx, hz, DynamicFloorCellState.Blocked, 0f);
        grid.RecomputeConnectivity(Center, isArenaUnbounded: false);

        var domain = new WalkableDomain(arena, corridorPatch: null, floorGrid: grid, learnedDeathwall: learned);

        // 1. 场内正常地面 -> 可走。
        Assert.True(domain.ContainsWalkable(Center + new Vector2(0f, 10f), 1.0f));
        // 2. 在脚本 24y 内但超出学习 18y 边界 -> 不可走，且 Clamp 回 17.5y 内（含 playerInset 0.5y）。
        var outsideLearned = Center + new Vector2(0f, 20f);
        Assert.False(domain.ContainsWalkable(outsideLearned, 1.0f));
        var clamped = domain.ClampWalkable(outsideLearned, 1.0f);
        Assert.InRange(Vector2.Distance(clamped, Center), 17.0f, 17.6f);
        // 3. 在学习 18y 内但物理洞上 -> 不可走。
        Assert.False(domain.ContainsWalkable(holePos, 1.0f));
        // 4. 粗格裁剪：远离学习边界 18y 的格子被剔除。
        Assert.False(domain.CellIntersectsWalkable(Center + new Vector2(0f, 22f), 1.0f, 1.0f));

        // 5. 无界脚本 + 学习边界时 GetSearchAabb 返回学习边界包围盒。
        var learnedOnly = new WalkableDomain(ArenaBounds.CreateUnbounded(), null, null, learned);
        learnedOnly.GetSearchAabb(Center, 40f, out var min, out var max);
        Assert.Equal(Center.X - 18f, min.X, 2);
        Assert.Equal(Center.X + 18f, max.X, 2);
    }

    [Fact]
    public void MapEffectAndHealthyAllyOutside_SelfHealsExpiredBounds_AndResetClearsAll()
    {
        var learner = new RuntimeDeathwallLearner();
        var unbounded = ArenaBounds.CreateUnbounded();

        var f0 = BuildFrame(1000, Center, [Party(2, Ally1Id, Center + new Vector2(15f, 0f), false)]);
        learner.Observe(in f0, in unbounded, null, [], Center, 1.0f, true, true);

        var f1 = BuildFrame(2000, Center, [Party(2, Ally1Id, Center + new Vector2(20f, 0f), true)]);
        Assert.True(learner.Observe(in f1, in unbounded, null, [], Center, 2.0f, true, true));
        Assert.True(learner.HasLearnedBounds);
        var verAfterLearn = learner.LearnedVersion;

        // 收到 MapEffect 后健康队友走出 19.2y 外（21.0y > 19.2 + 1.2）持续 0.55s -> 自愈撤销。
        var me = new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00080004u, 3000, 0, 2, AuxiliaryValue: 1u);
        var f2 = BuildFrame(3000, Center, [Party(2, Ally1Id, Center + new Vector2(21f, 0f), false)], events: [me]);
        Assert.False(learner.Observe(in f2, in unbounded, null, [], Center, 3.0f, true, true));
        Assert.True(learner.HasLearnedBounds);

        var f3 = BuildFrame(3550, Center, [Party(2, Ally1Id, Center + new Vector2(21f, 0f), false)]);
        Assert.True(learner.Observe(in f3, in unbounded, null, [], Center, 3.55f, true, true));
        Assert.False(learner.HasLearnedBounds);
        Assert.True(learner.LearnedBounds.IsUnbounded);
        Assert.True(learner.LearnedVersion > verAfterLearn);

        // Reset 清空一切状态。
        learner.Reset();
        Assert.Equal(0, learner.WallHitCount);
        Assert.Equal(0u, learner.LearnedVersion);
        Assert.False(learner.HasLearnedBounds);
    }

    [Fact]
    public void PreemptionEdgeHash_ChangesWhenLearnedDeathwallTightens()
    {
        var slot = new TacticalInputSlot();
        slot.Clear();
        var hash0 = slot.ComputePreemptionEdgeHash();

        slot.ArenaSummary = new TacticalArenaSummary
        {
            Arena = ArenaBounds.CreateUnbounded(),
            LearnedDeathwall = ArenaBounds.CreateCircle(Center, 19.2f),
        };
        var hash1 = slot.ComputePreemptionEdgeHash();

        slot.ArenaSummary = new TacticalArenaSummary
        {
            Arena = ArenaBounds.CreateUnbounded(),
            LearnedDeathwall = ArenaBounds.CreateCircle(Center, 17.5f),
        };
        var hash2 = slot.ComputePreemptionEdgeHash();

        Assert.NotEqual(hash0, hash1);
        Assert.NotEqual(hash1, hash2);
    }

    [Fact]
    public void Observe_ZeroHeapAllocations_OnHotPath()
    {
        var learner = new RuntimeDeathwallLearner();
        var unbounded = ArenaBounds.CreateUnbounded();
        var frame = BuildFrame(
            nowMs: 1000,
            selfPos: Center + new Vector2(5f, 0f),
            party:
            [
                Party(2, Ally1Id, Center + new Vector2(12f, 0f), false),
                Party(3, Ally2Id, Center + new Vector2(-12f, 0f), false),
            ]);

        // 预热。
        for (var i = 0; i < 10; i++)
            learner.Observe(in frame, in unbounded, null, [], Center + new Vector2(5f, 0f), 1.0f + i * 0.05f, true, true);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 200; i++)
            learner.Observe(in frame, in unbounded, null, [], Center + new Vector2(5f, 0f), 2.0f + i * 0.05f, true, true);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);
    }

    private static PartyMemberSnapshot Party(byte slot, ulong id, Vector2 pos, bool isDead) => new(
        Slot: slot,
        ObjectId: id,
        JobId: default,
        Level: 100,
        CurrentHp: isDead ? 0u : 100_000u,
        MaxHp: 100_000u,
        CurrentMp: 10_000u,
        MaxMp: 10_000u,
        IsDead: isDead)
    {
        PositionYalms = new Vector3(pos.X, 0f, pos.Y),
    };

    private static CombatFrame BuildFrame(
        long nowMs,
        Vector2 selfPos,
        PartyMemberSnapshot[] party,
        CombatEvent[]? events = null,
        StatusSnapshot[]? statuses = null)
    {
        var player = new PlayerSnapshot(
            ObjectId: SelfId,
            JobId: default,
            Level: 100,
            PositionYalms: new Vector3(selfPos.X, 0f, selfPos.Y),
            FacingRadians: 0f,
            CurrentHp: 100_000u,
            MaxHp: 100_000u,
            CurrentMp: 10_000u,
            MaxMp: 10_000u,
            IsDead: false,
            InCombat: true);

        var boss = new EntitySnapshot(
            ObjectId: BossId,
            DataId: 12345u,
            Category: CombatEntityCategory.Hostile,
            PositionYalms: new Vector3(Center.X, 0f, Center.Y),
            HitboxRadiusYalms: 4f,
            FacingRadians: 0f,
            IsMoving: null,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsTargetable: true,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: 10_000_000u,
            MaxHp: 10_000_000u,
            CurrentMp: 10_000u,
            MaxMp: 10_000u,
            CurrentTargetObjectId: SelfId)
        {
            IsBoss = true,
        };

        var eventList = events ?? [];
        var statusList = statuses ?? [];
        var batch = new CombatEventBatch(nowMs - 50, nowMs, new EventLoss(EventLossKind.Complete, null), eventList);
        var encounter = new EncounterSnapshot(
            InCombat: true,
            CombatElapsedMs: nowMs,
            CountdownRemainingMs: null,
            TerritoryId: 1238u,
            ContentId: null,
            DutyState: DutyState.InProgress,
            WeatherId: null,
            IsPvp: false,
            IsHighEndDuty: true,
            IsLevelSynced: null,
            SyncedLevel: null)
        {
            InBossBattle = true,
        };

        return new CombatFrame(
            Header: new CombatFrameHeader(nowMs, 1238u, 1UL),
            Player: player,
            CurrentTarget: new CurrentTargetSnapshot(BossId),
            Party: party,
            Entities: new[] { boss },
            Statuses: statusList,
            JobGauge: null,
            ActionStates: ReadOnlyMemory<ActionStateSnapshot>.Empty,
            Encounter: encounter,
            ExecutionWindow: default,
            Events: batch,
            ExecutionHistory: default,
            PriorityRequestHistory: default,
            TargetMemory: default);
    }
}
