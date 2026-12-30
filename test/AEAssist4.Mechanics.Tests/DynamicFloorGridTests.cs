using System.Numerics;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>DynamicFloorGrid 零分配物理拓扑网格、WalkableDomain 集成、瞬移越涧与 TileGrid 以外核心行为单元测试。</summary>
public sealed class DynamicFloorGridTests
{
    private static DynamicFloorGrid CreateAnchoredGrid(Vector2 centerXZ, float elevationY = 0f)
    {
        var grid = new DynamicFloorGrid();
        grid.SetAnchorCenteredAt(centerXZ, elevationY);
        return grid;
    }

    private static void FillRectWalkable(DynamicFloorGrid grid, int x0, int z0, int x1, int z1, float floorY = 0f)
    {
        for (var gz = z0; gz <= z1; gz++)
        {
            for (var gx = x0; gx <= x1; gx++)
                grid.SetCellState(gx, gz, DynamicFloorCellState.Walkable, floorY);
        }
    }

    private static void FillRectBlocked(DynamicFloorGrid grid, int x0, int z0, int x1, int z1, float floorY = 0f)
    {
        for (var gz = z0; gz <= z1; gz++)
        {
            for (var gx = x0; gx <= x1; gx++)
                grid.SetCellState(gx, gz, DynamicFloorCellState.Blocked, floorY);
        }
    }

    [Fact]
    public void ConfirmedExitOnlyExemptsStartAndChecksEveryCrossedEdge()
    {
        var grid = CreateAnchoredGrid(Vector2.Zero);
        var start = grid.GetCellCenter(24, 24);
        var end = grid.GetCellCenter(26, 24);
        grid.SetCellState(24, 24, DynamicFloorCellState.Blocked, 0f);
        grid.SetCellState(26, 24, DynamicFloorCellState.Walkable, 0f);
        Assert.False(grid.CanExitToConfirmedFloor(start, end)); // 中间格未知
        grid.SetCellState(25, 24, DynamicFloorCellState.Blocked, 0f);
        Assert.True(grid.IsSegmentClearOfTerrain(start, end, isArenaUnbounded: true, allowExitStartBlocked: true));
        Assert.False(grid.CanExitToConfirmedFloor(start, end));
        grid.SetCellState(25, 24, DynamicFloorCellState.Walkable, 0f);
        Assert.True(grid.CanExitToConfirmedFloor(start, end));
        Assert.True(grid.SetBarrierBetween(25, 24, 26, 24, blocked: true));
        Assert.False(grid.CanExitToConfirmedFloor(start, end));
    }

    [Fact]
    public void ConfirmedExitCannotCutCornerOnFirstStep()
    {
        var grid = CreateAnchoredGrid(Vector2.Zero);
        var start = grid.GetCellCenter(24, 24);
        var end = grid.GetCellCenter(25, 25);
        FillRectWalkable(grid, 24, 24, 25, 25);
        grid.SetCellState(24, 24, DynamicFloorCellState.Blocked, 0f);
        Assert.True(grid.CanExitToConfirmedFloor(start, end));
        grid.SetCellState(25, 24, DynamicFloorCellState.Blocked, 0f);
        Assert.False(grid.CanExitToConfirmedFloor(start, end));
    }

    [Fact]
    public void NarrowBridgeTwoCellsWide_PreservesWalkableMidlineAndEnforcesExactCliffInset()
    {
        var grid = CreateAnchoredGrid(Vector2.Zero);
        // 整个 60y×60y 默认 Unknown，在中间造一座 2 格宽 (2.5y) 南北向窄桥：gx = 24, 25，两侧紧邻 Blocked。
        FillRectBlocked(grid, 20, 18, 29, 30);
        FillRectWalkable(grid, 24, 18, 25, 30);

        var bridgeMid = (grid.GetCellCenter(24, 24) + grid.GetCellCenter(25, 24)) * 0.5f;
        grid.RecomputeConnectivity(bridgeMid, isArenaUnbounded: false);

        // 桥中线距两侧 Blocked AABB 均恰好 1.25y (> 0.45y)，必须完整可走。
        Assert.True(grid.ContainsPhysicalFloor(bridgeMid, isArenaUnbounded: false));
        Assert.True(grid.ContainsReachableWalkable(bridgeMid, isArenaUnbounded: false));

        // 距左侧 Blocked AABB 右边 (gx=24 左边) 仅 0.40y (< 0.45y) 必须拒绝；0.50y (> 0.45y) 必须放行。
        var bridgeLeftEdgeX = grid.AnchorOriginMinXZ.X + (24 * DynamicFloorGrid.CellSizeYalms);
        Assert.False(grid.ContainsPhysicalFloor(new Vector2(bridgeLeftEdgeX + 0.40f, bridgeMid.Y), isArenaUnbounded: false));
        Assert.True(grid.ContainsPhysicalFloor(new Vector2(bridgeLeftEdgeX + 0.50f, bridgeMid.Y), isArenaUnbounded: false));

        // 距右侧 Blocked AABB 左边 (gx=26 左边) 仅 0.35y (< 0.45y) 必须拒绝；0.50y (> 0.45y) 必须放行。
        var bridgeRightEdgeX = grid.AnchorOriginMinXZ.X + (26 * DynamicFloorGrid.CellSizeYalms);
        Assert.False(grid.ContainsPhysicalFloor(new Vector2(bridgeRightEdgeX - 0.35f, bridgeMid.Y), isArenaUnbounded: false));
        Assert.True(grid.ContainsPhysicalFloor(new Vector2(bridgeRightEdgeX - 0.50f, bridgeMid.Y), isArenaUnbounded: false));
    }

    [Fact]
    public void FourNeighborBfs_PreventsDiagonalCornerCuttingAndRespectsReciprocalBarriers()
    {
        var grid = CreateAnchoredGrid(Vector2.Zero);
        // 棋盘格对角布置：(24,24) 与 (25,25) 可走，(25,24) 与 (24,25) 阻断 -> 严禁对角穿洞。
        FillRectBlocked(grid, 22, 22, 27, 27);
        grid.SetCellState(24, 24, DynamicFloorCellState.Walkable);
        grid.SetCellState(25, 25, DynamicFloorCellState.Walkable);

        var startXZ = grid.GetCellCenter(24, 24);
        var diagXZ = grid.GetCellCenter(25, 25);
        grid.RecomputeConnectivity(startXZ, isArenaUnbounded: false);

        Assert.Equal(FloorReachability.Reachable, grid.GetReachability(startXZ));
        Assert.Equal(FloorReachability.DisconnectedIsland, grid.GetReachability(diagXZ));
        Assert.Equal(1, grid.ReachableCellCount);
        Assert.Equal(1, grid.DisconnectedWalkableCellCount);

        // 在两相邻可走格间加互逆空气墙 -> 隔离；移除后恢复连通。
        grid.SetCellState(25, 24, DynamicFloorCellState.Walkable);
        Assert.True(grid.SetBarrierBetween(24, 24, 25, 24, blocked: true));
        Assert.NotEqual(FloorWallMask.None, grid.WallMasks[(24 * DynamicFloorGrid.GridSide) + 24] & FloorWallMask.PosX);
        Assert.NotEqual(FloorWallMask.None, grid.WallMasks[(24 * DynamicFloorGrid.GridSide) + 25] & FloorWallMask.NegX);

        grid.RecomputeConnectivity(startXZ, isArenaUnbounded: false);
        Assert.Equal(FloorReachability.DisconnectedIsland, grid.GetReachability(diagXZ));

        Assert.True(grid.SetBarrierBetween(24, 24, 25, 24, blocked: false));
        grid.RecomputeConnectivity(startXZ, isArenaUnbounded: false);
        Assert.Equal(FloorReachability.Reachable, grid.GetReachability(diagXZ));
        Assert.Equal(0, grid.DisconnectedWalkableCellCount);
    }

    [Fact]
    public void DisconnectedIsland_IsolationAndRebridgeUpdatesTopologyHashAndVersion()
    {
        var grid = CreateAnchoredGrid(Vector2.Zero);
        FillRectWalkable(grid, 20, 22, 22, 26); // 左岛
        FillRectWalkable(grid, 26, 22, 28, 26); // 右岛
        FillRectBlocked(grid, 23, 22, 25, 26);  // 断崖

        var leftPlayer = grid.GetCellCenter(21, 24);
        var rightIsland = grid.GetCellCenter(27, 24);

        grid.RecomputeConnectivity(leftPlayer, isArenaUnbounded: true);
        var hash1 = grid.TopologyHash;
        var ver1 = grid.TopologyVersion;
        Assert.NotEqual(0UL, hash1);
        Assert.True(ver1 >= 1u);
        Assert.Equal(FloorReachability.Reachable, grid.GetReachability(leftPlayer));
        Assert.Equal(FloorReachability.DisconnectedIsland, grid.GetReachability(rightIsland));

        // 重复重算且未变更拓扑，仅修改 floorY，hash 与 version 必须稳定不变。
        grid.SetCellState(21, 24, DynamicFloorCellState.Walkable, floorY: 0.75f);
        grid.RecomputeConnectivity(leftPlayer, isArenaUnbounded: true);
        Assert.Equal(hash1, grid.TopologyHash);
        Assert.Equal(ver1, grid.TopologyVersion);

        // 重建桥梁后右岛恢复 Reachable，hash 改变且 version 递增。
        FillRectWalkable(grid, 23, 24, 25, 24);
        grid.RecomputeConnectivity(leftPlayer, isArenaUnbounded: true);
        Assert.Equal(FloorReachability.Reachable, grid.GetReachability(rightIsland));
        Assert.NotEqual(hash1, grid.TopologyHash);
        Assert.True(grid.TopologyVersion > ver1);
    }

    [Fact]
    public void UnboundedArena_BlocksUnknownFloorAndUsesCompactReachableAabb()
    {
        var grid = CreateAnchoredGrid(Vector2.Zero);
        FillRectWalkable(grid, 22, 22, 26, 26);
        var player = grid.GetCellCenter(24, 24);
        grid.RecomputeConnectivity(player, isArenaUnbounded: true);

        var domain = new WalkableDomain(ArenaBounds.CreateUnbounded(), corridorPatch: null, floorGrid: grid);
        Assert.True(domain.ContainsWalkable(player, nowSec: 0f));

        // 无界渐进扫描期间仅放行可达区域边缘有界深度（<= 4 格）的开放前沿 Unknown 格，远端 Unknown 格拒绝。
        var nearFrontierPt = grid.GetCellCenter(28, 24);
        Assert.True(domain.ContainsWalkable(nearFrontierPt, nowSec: 0f));
        Assert.True(grid.ContainsPhysicalFloor(nearFrontierPt, isArenaUnbounded: true));
        var farUnknownPt = grid.GetCellCenter(10, 10);
        Assert.False(domain.ContainsWalkable(farUnknownPt, nowSec: 0f));
        Assert.False(grid.ContainsPhysicalFloor(farUnknownPt, isArenaUnbounded: true));

        // 已证实的 Blocked 格仍必须拒绝，且施加 0.45y 精确边缘净空。
        grid.SetCellState(21, 24, DynamicFloorCellState.Blocked);
        grid.RecomputeConnectivity(player, isArenaUnbounded: true);
        var blockedPt = grid.GetCellCenter(21, 24);
        Assert.False(domain.ContainsWalkable(blockedPt, nowSec: 0f));

        // 未闭合无界网格的 GetSearchAabb 不将 L1 SIPP 困死在初始 6.25y×6.25y 气泡内，返回 fallback AABB。
        domain.GetSearchAabb(Vector2.Zero, fallbackHalfExtent: 30f, out var openMin, out var openMax);
        Assert.Equal(60.0f, openMax.X - openMin.X, precision: 3);
        Assert.Equal(60.0f, openMax.Y - openMin.Y, precision: 3);

        // 四边完全 Blocked 闭合后，GetSearchAabb 返回紧凑可达 AABB（5×5 格 = 6.25y×6.25y）。
        FillRectBlocked(grid, 21, 22, 21, 26);
        FillRectBlocked(grid, 27, 22, 27, 26);
        FillRectBlocked(grid, 22, 21, 26, 21);
        FillRectBlocked(grid, 22, 27, 26, 27);
        grid.RecomputeConnectivity(player, isArenaUnbounded: true);
        Assert.True(grid.IsUnboundedPerimeterClosed);
        domain.GetSearchAabb(Vector2.Zero, fallbackHalfExtent: 30f, out var min, out var max);
        Assert.Equal(6.25f, max.X - min.X, precision: 3);
        Assert.Equal(6.25f, max.Y - min.Y, precision: 3);

        // 距左侧已证实 Blocked 邻格仅 0.25y (< 0.45y) 必须拒绝。
        var minEdgeX = min.X;
        Assert.False(domain.ContainsWalkable(new Vector2(minEdgeX + 0.25f, player.Y), nowSec: 0f));
    }

    [Fact]
    public void SetAnchorCenteredAt_ElevationJumpResetsAndPreserveOverlapShiftsCellsWallsAndHeight()
    {
        var grid = CreateAnchoredGrid(Vector2.Zero, elevationY: 0f);
        var worldPos = grid.GetCellCenter(24, 24);
        grid.SetCellState(worldPos, DynamicFloorCellState.Blocked, floorY: 0.5f);
        Assert.True(grid.TryWorldToCell(worldPos, out var gx1, out var gz1));
        Assert.True(grid.SetBarrierBetween(gx1, gz1, gx1 + 1, gz1, blocked: true));

        // 水平平移 2.5y 并保留重叠区：原世界位置状态、墙与高度必须完整保留。
        grid.SetAnchorCenteredAt(new Vector2(2.5f, 0f), elevationY: 0.4f, preserveOverlap: true);
        Assert.Equal(DynamicFloorCellState.Blocked, grid.GetCellState(worldPos));
        Assert.True(grid.TryWorldToCell(worldPos, out var gx2, out var gz2));
        Assert.Equal(0.5f, grid.GetFloorY(gx2, gz2), precision: 3);
        Assert.NotEqual(FloorWallMask.None, grid.WallMasks[(gz2 * DynamicFloorGrid.GridSide) + gx2] & FloorWallMask.PosX);

        // 垂直高度变化 > 2.0y 必须整张重置。
        grid.SetAnchorCenteredAt(new Vector2(2.5f, 0f), elevationY: 5.0f, preserveOverlap: true);
        Assert.False(grid.HasData);
        Assert.Equal(0, grid.BlockedCellCount);
        Assert.Equal(DynamicFloorCellState.Unknown, grid.GetCellState(worldPos));
    }

    [Fact]
    public void CopyFromAndTacticalInputSlot_IsolateStateAndHashFloorTopology()
    {
        var src = CreateAnchoredGrid(Vector2.Zero);
        FillRectWalkable(src, 22, 22, 26, 26);
        src.SetCellState(24, 24, DynamicFloorCellState.Blocked);
        src.HasCompletedInitialScan = true;
        src.RecomputeConnectivity(src.GetCellCenter(22, 22), isArenaUnbounded: false);

        var copy = new DynamicFloorGrid();
        copy.CopyFrom(src);
        Assert.Equal(src.TopologyHash, copy.TopologyHash);
        Assert.Equal(src.TopologyVersion, copy.TopologyVersion);
        Assert.Equal(src.BlockedCellCount, copy.BlockedCellCount);
        Assert.True(copy.HasCompletedInitialScan);

        Span<Vector2> blockedCenters = stackalloc Vector2[8];
        var exported = copy.CopyBlockedCellCenters(blockedCenters);
        Assert.Equal(1, exported);
        Assert.Equal(copy.GetCellCenter(24, 24), blockedCenters[0]);

        // 修改源对象不得污染副本。
        src.SetCellState(24, 24, DynamicFloorCellState.Walkable);
        src.RecomputeConnectivity(src.GetCellCenter(22, 22), isArenaUnbounded: false);
        Assert.Equal(DynamicFloorCellState.Blocked, copy.GetCellState(24, 24));
        Assert.NotEqual(src.TopologyHash, copy.TopologyHash);

        // TacticalInputSlot 抢占指纹随 HasFloorGrid 与 TopologyHash 变化，Clear() 清空网格。
        var slot = new TacticalInputSlot();
        var hashWithoutGrid = slot.ComputePreemptionEdgeHash();
        slot.FloorGrid.CopyFrom(copy);
        slot.ArenaSummary = new TacticalArenaSummary { Arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f), HasFloorGrid = true };
        var hashWithCopy = slot.ComputePreemptionEdgeHash();
        Assert.NotEqual(hashWithoutGrid, hashWithCopy);

        slot.FloorGrid.CopyFrom(src);
        var hashWithSrc = slot.ComputePreemptionEdgeHash();
        Assert.NotEqual(hashWithCopy, hashWithSrc);

        slot.Clear();
        Assert.False(slot.FloorGrid.HasData);
        Assert.False(slot.ArenaSummary.HasFloorGrid);
    }

    [Fact]
    public void HybridAvoidanceSolver_RoutesAroundDynamicFloorGridHole()
    {
        var grid = CreateAnchoredGrid(Vector2.Zero);
        // 在 X = 0 附近竖向挖一条阻断带，仅留北侧通道；同时在玩家脚下放即将结算的大圈逼迫其向东逃生。
        FillRectWalkable(grid, 14, 14, 34, 34);
        FillRectBlocked(grid, 23, 14, 25, 25);

        var startPos = grid.GetCellCenter(20, 22);
        grid.RecomputeConnectivity(startPos, isArenaUnbounded: false);

        var arena = ArenaBounds.CreateRect(Vector2.Zero, 15f, 15f);
        var domain = new WalkableDomain(arena, corridorPatch: null, floorGrid: grid);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var player = SolverPlayerState.Standing(startPos, moveSpeedYalmsPerSec: 6.0f);
        var hazard = HazardPrimitive.CreateCircle(startPos, radiusYalms: 3.0f, startSec: 2.0f, endSec: 4.0f, id: 1001u);
        ReadOnlySpan<HazardPrimitive> hazards = [hazard];

        var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, nowSec: 0f, SolverConfig.Default);
        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(domain.ContainsWalkable(res.TargetPoint, nowSec: 0f));
        Assert.False(grid.GetCellState(res.TargetPoint) == DynamicFloorCellState.Blocked);
    }

    [Fact]
    public void MobilityEdgePlanner_BlinkCrossesChasmToPhysicalIsland_WhileSlideDashIsRejected()
    {
        var grid = CreateAnchoredGrid(Vector2.Zero);
        // 西侧岛 (gx ∈ [16, 20], gz ∈ [20, 28]) 与东侧岛 (gx ∈ [26, 30], gz ∈ [20, 28]) 之间隔 5 格 (6.25y) 断崖。
        FillRectWalkable(grid, 16, 20, 20, 28);
        FillRectWalkable(grid, 26, 20, 30, 28);
        FillRectBlocked(grid, 21, 20, 25, 28);

        var startPos = grid.GetCellCenter(19, 24);
        var eastIslandCenter = grid.GetCellCenter(28, 24);
        grid.RecomputeConnectivity(startPos, isArenaUnbounded: true);

        Assert.Equal(FloorReachability.DisconnectedIsland, grid.GetReachability(eastIslandCenter));
        var domain = new WalkableDomain(ArenaBounds.CreateUnbounded(), corridorPatch: null, floorGrid: grid);
        Assert.False(domain.ContainsWalkable(eastIslandCenter, nowSec: 0f));
        Assert.True(domain.ContainsLandingFloor(eastIslandCenter, nowSec: 0f));

        // 覆盖整个西岛的即死 AoE，逼迫必须越涧逃至东岛。
        var westLethal = HazardPrimitive.CreateRect(
            grid.GetCellCenter(18, 24), 0f, 8f, 5f, 8f,
            startSec: 1.0f, endSec: 2.5f, id: 2001u);
        ReadOnlySpan<HazardPrimitive> hazards = [westLethal];
        var player = SolverPlayerState.Standing(startPos, moveSpeedYalmsPerSec: 6.0f);
        var cfg = SolverConfig.Default;
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();

        // SlideDash（地面冲刺）必须拒绝穿越断崖或落到未连通岛。
        var slideOpts = MobilityOptionBuffer.Empty;
        slideOpts.TryAdd(new MobilityEdgeOption
        {
            ActionId = 3001u,
            TargetMode = MobilityEdgeTargetMode.GroundTarget,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            MaxRangeYalms = 20f,
            AnimationLockSec = 0.5f,
            UsageCostPenaltyYalms = 1.0f,
            UsageFlags = MobilityEdgeUsageFlags.Evade
        });
        var resSlide = solver.Solve(ws, in domain, hazards, HardConstraintBuffer.Empty, CombatValueField.None, in player, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in slideOpts);
        Assert.False(resSlide.PlannedMobility.HasAction);

        // Blink（瞬移）允许越涧并落到东岛物理地面。
        solver.ResetHysteresis();
        var blinkOpts = MobilityOptionBuffer.Empty;
        blinkOpts.TryAdd(new MobilityEdgeOption
        {
            ActionId = 3002u,
            TargetMode = MobilityEdgeTargetMode.AnchorReturn,
            FixedTargetPosXZ = eastIslandCenter,
            KinematicsKind = MobilityEdgeKinematics.Blink,
            MaxRangeYalms = 20f,
            AnimationLockSec = 0.5f,
            UsageCostPenaltyYalms = 1.0f,
            UsageFlags = MobilityEdgeUsageFlags.Evade | MobilityEdgeUsageFlags.AnchorReturn
        });
        var resBlink = solver.Solve(ws, in domain, hazards, HardConstraintBuffer.Empty, CombatValueField.None, in player, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in blinkOpts);
        Assert.True(resBlink.PlannedMobility.HasAction);
        Assert.Equal(3002u, resBlink.PlannedMobility.ActionId);
        Assert.True(Vector2.Distance(resBlink.PlannedMobility.LandingPosXZ, eastIslandCenter) < 0.1f);
        Assert.NotEqual(SolveTier.Unavoidable, resBlink.Tier);
    }

    [Fact]
    public void IsSegmentClearOfWalls_BlocksCrossingAirWallEvenWhenDetourReachable()
    {
        var grid = CreateAnchoredGrid(Vector2.Zero);
        FillRectWalkable(grid, 20, 20, 28, 28);
        // 在 (24,24) 与 (25,24) 间放置空气墙，但可经北侧 (24,25)-(25,25) 绕行连通。
        Assert.True(grid.SetBarrierBetween(24, 24, 25, 24, blocked: true));
        var westPt = grid.GetCellCenter(24, 24);
        var eastPt = grid.GetCellCenter(25, 24);
        var northPt = grid.GetCellCenter(24, 25);
        grid.RecomputeConnectivity(westPt, isArenaUnbounded: false);

        Assert.Equal(FloorReachability.Reachable, grid.GetReachability(eastPt));
        Assert.False(grid.IsSegmentClearOfWalls(westPt, eastPt));
        Assert.True(grid.IsSegmentClearOfWalls(westPt, northPt));

        var domain = new WalkableDomain(ArenaBounds.CreateRect(Vector2.Zero, 15f, 15f), null, grid);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        // 迫使玩家躲避脚下危险（半径 3.5y）：地面冲刺 AnchorReturn 至 eastPt 必须因穿过空气墙被拒绝。
        var hazard = HazardPrimitive.CreateCircle(westPt, radiusYalms: 3.5f, startSec: 1.0f, endSec: 2.5f, id: 4001u);
        ReadOnlySpan<HazardPrimitive> hazards = [hazard];
        var player = SolverPlayerState.Standing(westPt, moveSpeedYalmsPerSec: 6.0f);
        var cfg = SolverConfig.Default;
        var slideOpts = MobilityOptionBuffer.Empty;
        slideOpts.TryAdd(new MobilityEdgeOption
        {
            ActionId = 4002u,
            TargetMode = MobilityEdgeTargetMode.AnchorReturn,
            FixedTargetPosXZ = eastPt,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            MaxRangeYalms = 5f,
            AnimationLockSec = 0.2f,
            UsageCostPenaltyYalms = 0.1f,
            UsageFlags = MobilityEdgeUsageFlags.Evade | MobilityEdgeUsageFlags.AnchorReturn
        });
        var res = solver.Solve(ws, in domain, hazards, HardConstraintBuffer.Empty, CombatValueField.None, in player, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in slideOpts);
        Assert.False(res.PlannedMobility.HasAction);
    }

    [Fact]
    public void SetAnchorCenteredAt_PreserveOverlap_InvalidatesTopologyHashAndVersion()
    {
        var grid = CreateAnchoredGrid(Vector2.Zero);
        FillRectWalkable(grid, 22, 22, 26, 26);
        grid.RecomputeConnectivity(grid.GetCellCenter(24, 24), isArenaUnbounded: true);
        var prevHash = grid.TopologyHash;
        var prevVer = grid.TopologyVersion;

        grid.SetAnchorCenteredAt(new Vector2(2.5f, 0f), elevationY: 0f, preserveOverlap: true);
        Assert.NotEqual(prevHash, grid.TopologyHash);
        Assert.True(grid.TopologyVersion > prevVer);
    }

    [Fact]
    public void RecomputeConnectivity_PlayerOutsideBoundedGrid_SeedsNearestWalkableCell()
    {
        var grid = CreateAnchoredGrid(new Vector2(100f, 100f));
        for (var gz = 0; gz < DynamicFloorGrid.GridSide; gz++)
        {
            for (var gx = 0; gx < DynamicFloorGrid.GridSide; gx++)
                grid.SetCellState(gx, gz, DynamicFloorCellState.Blocked, floorY: 0f);
        }
        FillRectWalkable(grid, 10, 10, 38, 38);
        // 复现 T1200 转场角落 NPC 坐标 (95.048, 136.889)，位于 [70,130]x[70,130] 网格之外。
        var farOutsidePlayer = new Vector2(95.048f, 136.889f);

        // 无界模式下远离网格仍不强行跨空连接。
        grid.RecomputeConnectivity(farOutsidePlayer, isArenaUnbounded: true);
        Assert.Equal(0, grid.ReachableCellCount);

        // 有界模式下夹回并回退搜索最近可行走格，确保场内地板保持 Reachable。
        grid.RecomputeConnectivity(farOutsidePlayer, isArenaUnbounded: false);
        Assert.Equal(29 * 29, grid.ReachableCellCount);
        Assert.True(grid.ContainsReachableWalkable(new Vector2(100f, 100f), isArenaUnbounded: false));
    }
}
