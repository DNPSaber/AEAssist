using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>无界悬崖、90° 对角外角、紧急逃生跨崖与运行时矩形即死边界学习坐标复现回归测试（覆盖 T1324 Death #2/#3）。</summary>
public sealed class UnboundedCliffProtectionRegressionTests
{
    private static readonly Vector2 ArenaCenter = new(100f, 100f);
    private const ulong SelfId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
    private const ulong Ally2Id = 0x1000_0003UL;
    private const ulong Ally3Id = 0x1000_0004UL;
    private const ulong BossId = 0x4000_0001UL;

    /// <summary>
    /// 构造 [80, 120] x [80, 120] 方形台面（gx/gz in [8..39] Walkable）与可选 1 格宽正交 Blocked 边沿，
    /// 四角 (7,7)/(40,7)/(7,40)/(40,40) 及边沿外均保持 Unknown，严格还原实机 4-邻域 BFS 拓扑。
    /// </summary>
    private static DynamicFloorGrid CreateM11nSquareGrid(
        bool blockWest,
        bool blockEast,
        bool blockNorth,
        bool blockSouth)
    {
        var grid = new DynamicFloorGrid();
        grid.SetAnchorCenteredAt(ArenaCenter, elevationY: 0f);

        for (var gz = 8; gz <= 39; gz++)
        {
            for (var gx = 8; gx <= 39; gx++)
                grid.SetCellState(gx, gz, DynamicFloorCellState.Walkable, floorY: 0f);
        }

        for (var g = 8; g <= 39; g++)
        {
            if (blockWest)
                grid.SetCellState(7, g, DynamicFloorCellState.Blocked, floorY: 0f);
            if (blockEast)
                grid.SetCellState(40, g, DynamicFloorCellState.Blocked, floorY: 0f);
            if (blockNorth)
                grid.SetCellState(g, 7, DynamicFloorCellState.Blocked, floorY: 0f);
            if (blockSouth)
                grid.SetCellState(g, 40, DynamicFloorCellState.Blocked, floorY: 0f);
        }

        return grid;
    }

    [Fact]
    public void T1324Death2_UnboundedSquarePlatform_30yCircleNeverExitsPlatformOrSeCorner()
    {
        var playerPos = new Vector2(112.319f, 113.023f);
        var hazardCenter = new Vector2(99.992f, 99.992f);
        var hazard = HazardPrimitive.CreateCircle(hazardCenter, radiusYalms: 30.0f, startSec: 2.5f, endSec: 4.0f, id: 46053u);
        var imminentHazard = HazardPrimitive.CreateCircle(hazardCenter, radiusYalms: 30.0f, startSec: 0.25f, endSec: 2.0f, id: 46053u);
        var player = SolverPlayerState.Standing(playerPos, moveSpeedYalmsPerSec: 6.0f);
        var cfg = SolverConfig.Default;

        // 1. 完整四边 Blocked 闭合台面：任何超出 [80, 120] 的坐标（含 SE 外角 (120.625, 120.625) 与实机坠崖目标 (121.728, 122.971)）必须被拒绝并夹回台面。
        var fullGrid = CreateM11nSquareGrid(blockWest: true, blockEast: true, blockNorth: true, blockSouth: true);
        fullGrid.RecomputeConnectivity(playerPos, isArenaUnbounded: true);
        Assert.True(fullGrid.IsUnboundedPerimeterClosed);
        Assert.Equal(0, fullGrid.OpenFrontierCellCount);

        var fullDomain = new WalkableDomain(ArenaBounds.CreateUnbounded(), corridorPatch: null, floorGrid: fullGrid);
        var realFallTarget = new Vector2(121.728f, 122.971f);
        var seCornerVoid = new Vector2(120.625f, 120.625f);
        Assert.False(fullDomain.ContainsWalkable(realFallTarget, nowSec: 0f));
        Assert.False(fullDomain.ContainsWalkable(seCornerVoid, nowSec: 0f));

        var clampedFall = fullDomain.ClampWalkable(realFallTarget, nowSec: 0f);
        Assert.InRange(clampedFall.X, 80.4f, 119.6f);
        Assert.InRange(clampedFall.Y, 80.4f, 119.6f);

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        ReadOnlySpan<HazardPrimitive> hazards = [hazard];
        var resFull = solver.Solve(ws, in fullDomain, hazards, GoalSpec.None(), in player, nowSec: 0f, in cfg);
        Assert.InRange(resFull.TargetPoint.X, 80.4f, 119.6f);
        Assert.InRange(resFull.TargetPoint.Y, 80.4f, 119.6f);
        Assert.True(fullDomain.ContainsWalkable(resFull.TargetPoint, nowSec: 0f));
        Assert.True(fullGrid.IsSegmentClearOfTerrain(playerPos, resFull.TargetPoint, isArenaUnbounded: true));

        solver.ResetHysteresis();
        ReadOnlySpan<HazardPrimitive> imminentHazards = [imminentHazard];
        var resFullImminent = solver.Solve(ws, in fullDomain, imminentHazards, GoalSpec.None(), in player, nowSec: 0f, in cfg);
        Assert.InRange(resFullImminent.TargetPoint.X, 80.4f, 119.6f);
        Assert.InRange(resFullImminent.TargetPoint.Y, 80.4f, 119.6f);
        Assert.True(fullGrid.IsSegmentClearOfTerrain(playerPos, resFullImminent.TargetPoint, isArenaUnbounded: true));

        // 2. 半扫描阶段（仅东/南两缘扫出 Blocked，西/北仍为 Unknown）：仍严禁跨过东/南崖边或从 SE 对角夹缝出界。
        var partialGrid = CreateM11nSquareGrid(blockWest: false, blockEast: true, blockNorth: false, blockSouth: true);
        partialGrid.RecomputeConnectivity(playerPos, isArenaUnbounded: true);
        Assert.False(partialGrid.IsUnboundedPerimeterClosed);
        Assert.True(partialGrid.OpenFrontierCellCount > 0);

        var partialDomain = new WalkableDomain(ArenaBounds.CreateUnbounded(), corridorPatch: null, floorGrid: partialGrid);
        Assert.False(partialDomain.ContainsWalkable(seCornerVoid, nowSec: 0f));

        solver.ResetHysteresis();
        var resPartial = solver.Solve(ws, in partialDomain, hazards, GoalSpec.None(), in player, nowSec: 0f, in cfg);
        Assert.True(
            resPartial.TargetPoint.X <= 119.6f && resPartial.TargetPoint.Y <= 119.6f,
            $"Partial-scan target leaked past SE cliff: ({resPartial.TargetPoint.X:F3}, {resPartial.TargetPoint.Y:F3})");
        Assert.True(partialGrid.IsSegmentClearOfTerrain(playerPos, resPartial.TargetPoint, isArenaUnbounded: true));
    }

    [Fact]
    public void T1324Death3_ComputeEmergencyEscapePoint_NeverJumpsOverWestBlockedRim()
    {
        var playerPos = new Vector2(83.117f, 111.123f);
        // 紧贴玩家东侧的即将判定大圆：原始逃生投影直指西侧 x≈73.x（越过 [78.75, 80.0] 的 1 格 Blocked 边沿落入 Unknown 虚空）。
        var imminentWestPush = HazardPrimitive.CreateCircle(
            new Vector2(84.0f, 111.0f), radiusYalms: 10.0f, startSec: 0.20f, endSec: 2.0f, id: 46055u);
        ReadOnlySpan<HazardPrimitive> hazards = [imminentWestPush];
        var player = SolverPlayerState.Standing(playerPos, moveSpeedYalmsPerSec: 6.0f);
        var cfg = SolverConfig.Default;

        // 1. 完整闭合四边台面
        var fullGrid = CreateM11nSquareGrid(blockWest: true, blockEast: true, blockNorth: true, blockSouth: true);
        fullGrid.RecomputeConnectivity(playerPos, isArenaUnbounded: true);
        var fullDomain = new WalkableDomain(ArenaBounds.CreateUnbounded(), corridorPatch: null, floorGrid: fullGrid);

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var resFull = solver.Solve(ws, in fullDomain, hazards, GoalSpec.None(), in player, nowSec: 0f, in cfg);
        Assert.Equal(SolveTier.Unavoidable, resFull.Tier);
        Assert.True(
            resFull.TargetPoint.X >= 80.4f,
            $"Emergency escape jumped over West rim on full grid: ({resFull.TargetPoint.X:F3}, {resFull.TargetPoint.Y:F3})");
        Assert.True(fullDomain.ContainsWalkable(resFull.TargetPoint, nowSec: 0f));
        Assert.True(fullGrid.IsSegmentClearOfTerrain(playerPos, resFull.TargetPoint, isArenaUnbounded: true));

        // 2. 仅扫描出西缘 Blocked（东/北/南仍为 Unknown）：ComputeEmergencyEscapePoint 的线段畅通检验必须阻断跨崖投影。
        var westOnlyGrid = CreateM11nSquareGrid(blockWest: true, blockEast: false, blockNorth: false, blockSouth: false);
        westOnlyGrid.RecomputeConnectivity(playerPos, isArenaUnbounded: true);
        var westOnlyDomain = new WalkableDomain(ArenaBounds.CreateUnbounded(), corridorPatch: null, floorGrid: westOnlyGrid);

        solver.ResetHysteresis();
        var resWest = solver.Solve(ws, in westOnlyDomain, hazards, GoalSpec.None(), in player, nowSec: 0f, in cfg);
        Assert.Equal(SolveTier.Unavoidable, resWest.Tier);
        Assert.True(
            resWest.TargetPoint.X >= 80.4f,
            $"Emergency escape jumped over West rim on partial grid: ({resWest.TargetPoint.X:F3}, {resWest.TargetPoint.Y:F3})");
        Assert.True(westOnlyDomain.ContainsWalkable(resWest.TargetPoint, nowSec: 0f));
        Assert.True(westOnlyGrid.IsSegmentClearOfTerrain(playerPos, resWest.TargetPoint, isArenaUnbounded: true));

        // 连续帧迟滞复查：下一帧仍严禁越过西崖边沿。
        var resWestNext = solver.Solve(ws, in westOnlyDomain, hazards, GoalSpec.None(), in player, nowSec: 0.1f, in cfg);
        Assert.True(resWestNext.TargetPoint.X >= 80.4f);
        Assert.True(westOnlyGrid.IsSegmentClearOfTerrain(playerPos, resWestNext.TargetPoint, isArenaUnbounded: true));
    }

    [Fact]
    public void DynamicFloorGrid_DiagonalCornerPinch_BlockedByContainsAndSegmentDda()
    {
        var grid = CreateM11nSquareGrid(blockWest: false, blockEast: true, blockNorth: false, blockSouth: true);
        var insideCorner = new Vector2(119.375f, 119.375f);
        grid.RecomputeConnectivity(insideCorner, isArenaUnbounded: true);

        var seCornerVoid = new Vector2(120.625f, 120.625f);
        Assert.False(grid.ContainsPhysicalFloor(seCornerVoid, isArenaUnbounded: true));
        Assert.False(grid.ContainsReachableWalkable(seCornerVoid, isArenaUnbounded: true));

        // 严格 45° 对角射线与近对角射线穿过 SE 外角 (120, 120) 均须被 DDA 拒绝。
        Assert.False(grid.IsSegmentClearOfTerrain(insideCorner, new Vector2(121.875f, 121.875f), isArenaUnbounded: true));
        Assert.False(grid.IsSegmentClearOfTerrain(insideCorner, new Vector2(121.875f, 121.600f), isArenaUnbounded: true));
        Assert.False(grid.IsSegmentClearOfTerrain(insideCorner, new Vector2(121.600f, 121.875f), isArenaUnbounded: true));

        // 台面内角本身及到达台面内角的线段保持畅通。
        Assert.True(grid.ContainsPhysicalFloor(insideCorner, isArenaUnbounded: true));
        Assert.True(grid.ContainsReachableWalkable(insideCorner, isArenaUnbounded: true));
        Assert.True(grid.IsSegmentClearOfTerrain(new Vector2(112.319f, 113.023f), insideCorner, isArenaUnbounded: true));
    }

    [Fact]
    public void OpenUnboundedFloorWithoutBlockedCells_AllowsMovingAcrossUnknownFrontier()
    {
        var grid = new DynamicFloorGrid();
        grid.SetAnchorCenteredAt(ArenaCenter, elevationY: 0f);
        for (var gz = 22; gz <= 26; gz++)
        {
            for (var gx = 22; gx <= 26; gx++)
                grid.SetCellState(gx, gz, DynamicFloorCellState.Walkable, floorY: 0f);
        }

        var playerPos = grid.GetCellCenter(24, 24);
        grid.RecomputeConnectivity(playerPos, isArenaUnbounded: true);
        Assert.Equal(0, grid.BlockedCellCount);
        Assert.False(grid.IsUnboundedPerimeterClosed);
        Assert.True(grid.OpenFrontierCellCount > 0);

        var domain = new WalkableDomain(ArenaBounds.CreateUnbounded(), corridorPatch: null, floorGrid: grid);
        var hazard = HazardPrimitive.CreateCircle(playerPos, radiusYalms: 6.0f, startSec: 2.0f, endSec: 4.0f, id: 50001u);
        ReadOnlySpan<HazardPrimitive> hazards = [hazard];
        var player = SolverPlayerState.Standing(playerPos, moveSpeedYalmsPerSec: 6.0f);
        var cfg = SolverConfig.Default;

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, nowSec: 0f, in cfg);

        Assert.True(res.NeedsMove);
        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(
            Vector2.Distance(playerPos, res.TargetPoint) >= 6.0f,
            $"Open unbounded frontier should allow escaping >6y, got dist={Vector2.Distance(playerPos, res.TargetPoint):F3}");
        Assert.Equal(DynamicFloorCellState.Unknown, grid.GetCellState(res.TargetPoint));
    }

    [Fact]
    public void RuntimeDeathwallLearner_UnboundedSquareCornerAndFlatEdge_LearnsTightRectAndHandlesNullPos()
    {
        var unbounded = ArenaBounds.CreateUnbounded();

        // A. 已完成初扫的方形台面 + 本地玩家于 SE 外角 (120.95, 122.14) 坠崖并在死亡帧 PositionYalms=null / localPlayerXZ=Zero：
        // 必须回退使用 LastAlivePosXZ 并在矩形模式下同步收紧 X/Z 双轴（而非学出 29.7y 超大圆形）。
        var squareGrid = CreateM11nSquareGrid(blockWest: true, blockEast: true, blockNorth: true, blockSouth: true);
        squareGrid.HasCompletedInitialScan = true;
        squareGrid.RecomputeConnectivity(ArenaCenter, isArenaUnbounded: true);

        var learnerA = new RuntimeDeathwallLearner();
        var cornerPos = new Vector2(120.95f, 122.14f);
        var frameAlive = BuildFrame(
            nowMs: 1000,
            selfPos: cornerPos,
            selfDead: false,
            party: [Party(2, Ally1Id, new Vector2(100f, 100f), isDead: false)]);
        Assert.False(learnerA.Observe(in frameAlive, in unbounded, squareGrid, [], cornerPos, nowSec: 1.0f, inCombat: true, bossEngaged: true));

        var frameDeadNullPos = BuildFrame(
            nowMs: 2000,
            selfPos: null,
            selfDead: true,
            party: [Party(2, Ally1Id, new Vector2(100f, 100f), isDead: false)]);
        Assert.True(learnerA.Observe(in frameDeadNullPos, in unbounded, squareGrid, [], Vector2.Zero, nowSec: 2.0f, inCombat: true, bossEngaged: true));
        Assert.True(learnerA.HasLearnedBounds);
        Assert.Equal(ArenaBoundsKind.Rect, learnerA.LearnedBounds.Kind);
        Assert.InRange(learnerA.LearnedBounds.Param1, 19.5f, 20.5f);
        Assert.InRange(learnerA.LearnedBounds.Param2, 20.8f, 21.8f);

        // B. 无 DynamicFloorGrid 时，健康队友长期站于方形对角 (r≈27.15y) 而平直东边 (120.5, 100) 发生无归因死亡：
        // 必须自动由圆形升格为矩形边界，并且后续对角活人持续站立不触发误判自愈清空。
        var learnerB = new RuntimeDeathwallLearner();
        var warmFrame = BuildFrame(
            nowMs: 1000,
            selfPos: ArenaCenter,
            selfDead: false,
            party:
            [
                Party(2, Ally1Id, new Vector2(119.2f, 119.2f), isDead: false),
                Party(3, Ally2Id, new Vector2(80.8f, 80.8f), isDead: false),
                Party(4, Ally3Id, new Vector2(118.0f, 100.0f), isDead: false),
            ]);
        for (var i = 0; i < 4; i++)
            learnerB.Observe(in warmFrame, in unbounded, null, [], ArenaCenter, nowSec: 1.0f + (i * 0.2f), inCombat: true, bossEngaged: true);

        var flatEdgeDeath = BuildFrame(
            nowMs: 2000,
            selfPos: ArenaCenter,
            selfDead: false,
            party:
            [
                Party(2, Ally1Id, new Vector2(119.2f, 119.2f), isDead: false),
                Party(3, Ally2Id, new Vector2(80.8f, 80.8f), isDead: false),
                Party(4, Ally3Id, new Vector2(120.5f, 100.0f), isDead: true),
            ]);
        Assert.True(learnerB.Observe(in flatEdgeDeath, in unbounded, null, [], ArenaCenter, nowSec: 2.0f, inCombat: true, bossEngaged: true));
        Assert.True(learnerB.HasLearnedBounds);
        Assert.Equal(ArenaBoundsKind.Rect, learnerB.LearnedBounds.Kind);
        Assert.InRange(learnerB.LearnedBounds.Param1, 19.2f, 20.2f);

        // 持续 4 秒健康队友仍站于对角 (119.2, 119.2) / (80.8, 80.8)，不得误判清空已学习的矩形边界。
        for (var i = 0; i < 20; i++)
        {
            var t = 2.5f + (i * 0.25f);
            learnerB.Observe(in flatEdgeDeath, in unbounded, null, [], ArenaCenter, nowSec: t, inCombat: true, bossEngaged: true);
        }
        Assert.True(learnerB.HasLearnedBounds);
        Assert.Equal(ArenaBoundsKind.Rect, learnerB.LearnedBounds.Kind);
    }

    [Fact]
    public void WalkableDomain_ClampWalkable_RespectsIntersectionOfBoundedArenaAndTighterLearnedDeathwall()
    {
        var grid = CreateM11nSquareGrid(blockWest: true, blockEast: true, blockNorth: true, blockSouth: true);
        // 在 r=14.375y 处放置一块 Blocked 格，使 ClampWalkable 触发 FloorGrid 最近可行走格搜索。
        Assert.True(grid.TryWorldToCell(new Vector2(114.375f, 100f), out var bx, out var bz));
        grid.SetCellState(bx, bz, DynamicFloorCellState.Blocked, floorY: 0f);
        grid.RecomputeConnectivity(ArenaCenter, isArenaUnbounded: false);

        var wideArena = ArenaBounds.CreateCircle(ArenaCenter, radiusYalms: 25f);
        var tightLearned = ArenaBounds.CreateCircle(ArenaCenter, radiusYalms: 15f);
        var domain = new WalkableDomain(wideArena, corridorPatch: null, floorGrid: grid, learnedDeathwall: tightLearned);

        var clamped = domain.ClampWalkable(new Vector2(114.375f, 100f), nowSec: 0f);
        Assert.True(domain.ContainsWalkable(clamped, nowSec: 0f));
        Assert.True(tightLearned.ContainsPlayer(clamped));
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
        Vector2? selfPos,
        bool selfDead,
        PartyMemberSnapshot[] party)
    {
        var player = new PlayerSnapshot(
            ObjectId: SelfId,
            JobId: default,
            Level: 100,
            PositionYalms: selfPos is { } sp ? new Vector3(sp.X, 0f, sp.Y) : null,
            FacingRadians: 0f,
            CurrentHp: selfDead ? 0u : 100_000u,
            MaxHp: 100_000u,
            CurrentMp: 10_000u,
            MaxMp: 10_000u,
            IsDead: selfDead,
            InCombat: true);

        var boss = new EntitySnapshot(
            ObjectId: BossId,
            DataId: 12345u,
            Category: CombatEntityCategory.Hostile,
            PositionYalms: new Vector3(ArenaCenter.X, 0f, ArenaCenter.Y),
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

        var batch = new CombatEventBatch(nowMs - 50, nowMs, new EventLoss(EventLossKind.Complete, null), ReadOnlyMemory<CombatEvent>.Empty);
        var encounter = new EncounterSnapshot(
            InCombat: true,
            CombatElapsedMs: nowMs,
            CountdownRemainingMs: null,
            TerritoryId: 1324u,
            ContentId: 1072u,
            DutyState: DutyState.InProgress,
            WeatherId: null,
            IsPvp: false,
            IsHighEndDuty: false,
            IsLevelSynced: null,
            SyncedLevel: null)
        {
            InBossBattle = true,
        };

        return new CombatFrame(
            Header: new CombatFrameHeader(nowMs, 1324u, 1UL),
            Player: player,
            CurrentTarget: new CurrentTargetSnapshot(BossId),
            Party: party,
            Entities: new[] { boss },
            Statuses: ReadOnlyMemory<StatusSnapshot>.Empty,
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
