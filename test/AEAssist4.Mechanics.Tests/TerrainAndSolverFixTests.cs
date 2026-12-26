using System.Numerics;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>动态地面拓扑、DDA 边界、SIPP 视界、位移边与抢占指纹修复的回归测试。</summary>
public sealed class TerrainAndSolverFixTests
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

    [Fact]
    public void P0_3_DdaNeverOvershootsTargetCellNearEdge()
    {
        var grid = CreateAnchoredGrid(Vector2.Zero);
        FillRectWalkable(grid, 18, 18, 30, 30);

        // 在 (24,24) 的 +X 边与 (25,24) 间放墙/阻断格；起点到 (24,24) 极近 +X 边缘处结束，绝不能越界误判穿墙/撞障。
        grid.SetBarrierBetween(24, 24, 25, 24, blocked: true);
        var cell24Center = grid.GetCellCenter(24, 24);
        var cell24MaxXEdge = cell24Center.X + (DynamicFloorGrid.CellSizeYalms * 0.5f) - 1e-3f;
        var startXZ = new Vector2(cell24Center.X - DynamicFloorGrid.CellSizeYalms, cell24Center.Y - 0.60f);
        var endXZ = new Vector2(cell24MaxXEdge, cell24Center.Y);

        Assert.True(grid.IsSegmentClearOfWalls(startXZ, endXZ));
        Assert.True(grid.IsSegmentClearOfTerrain(startXZ, endXZ, isArenaUnbounded: false));

        // 同样检验 +Z 侧紧贴目标格边界且下一格为 Blocked 的情形。
        grid.SetBarrierBetween(24, 24, 25, 24, blocked: false);
        grid.SetCellState(24, 25, DynamicFloorCellState.Blocked);
        var cell24MaxZEdge = cell24Center.Y + (DynamicFloorGrid.CellSizeYalms * 0.5f) - 1e-3f;
        var startZ = new Vector2(cell24Center.X - 0.60f, cell24Center.Y - DynamicFloorGrid.CellSizeYalms);
        var endZ = new Vector2(cell24Center.X, cell24MaxZEdge);

        Assert.True(grid.IsSegmentClearOfTerrain(startZ, endZ, isArenaUnbounded: false));
    }

    [Fact]
    public void P0_4_TopologyVersionIncrementsOnCellAndWallMutation_AndHashIncludesUnboundedMode()
    {
        var grid = CreateAnchoredGrid(Vector2.Zero);
        FillRectWalkable(grid, 22, 22, 26, 26);
        grid.RecomputeConnectivity(grid.GetCellCenter(24, 24), isArenaUnbounded: true);

        var ver0 = grid.TopologyVersion;
        var hashUnbounded = grid.TopologyHash;

        // 仅修改高度不改变状态时，版本不得递增。
        grid.SetCellState(24, 24, DynamicFloorCellState.Walkable, floorY: 0.5f);
        Assert.Equal(ver0, grid.TopologyVersion);

        // 真实单元状态翻转必须立即递增 TopologyVersion（无需等待 RecomputeConnectivity）。
        grid.SetCellState(25, 24, DynamicFloorCellState.Blocked);
        var verAfterCell = grid.TopologyVersion;
        Assert.True(verAfterCell > ver0);

        // 空气墙掩码变化立即递增 TopologyVersion，重复写入相同值不递增。
        grid.SetBarrierBetween(23, 24, 24, 24, blocked: true);
        var verAfterWall = grid.TopologyVersion;
        Assert.True(verAfterWall > verAfterCell);
        grid.SetBarrierBetween(23, 24, 24, 24, blocked: true);
        Assert.Equal(verAfterWall, grid.TopologyVersion);

        // 恢复单元并仅切换 isArenaUnbounded，TopologyHash 与 TopologyVersion 必须变化。
        grid.SetBarrierBetween(23, 24, 24, 24, blocked: false);
        grid.SetCellState(25, 24, DynamicFloorCellState.Walkable);
        grid.RecomputeConnectivity(grid.GetCellCenter(24, 24), isArenaUnbounded: true);
        var hashA = grid.TopologyHash;
        var verA = grid.TopologyVersion;

        grid.RecomputeConnectivity(grid.GetCellCenter(24, 24), isArenaUnbounded: false);
        Assert.NotEqual(hashA, grid.TopologyHash);
        Assert.True(grid.TopologyVersion > verA);
        Assert.NotEqual(hashUnbounded, grid.TopologyHash);
    }

    [Fact]
    public void P0_5_OpenUnknownBfsIsDepthBounded_BlocksBlocked8Neighbors_AndGroundTargetBlinkRequiresConfirmedFloor()
    {
        var grid = CreateAnchoredGrid(Vector2.Zero);
        FillRectWalkable(grid, 22, 22, 26, 26);
        // 在东侧 (27, 22..26) 放一堵局部悬崖，测试 BFS 不会绕过北角包裹至崖后。
        for (var gz = 22; gz <= 26; gz++)
            grid.SetCellState(27, gz, DynamicFloorCellState.Blocked);

        var player = grid.GetCellCenter(24, 24);
        grid.RecomputeConnectivity(player, isArenaUnbounded: true);

        // 距可达边缘 2 格内且不 8-邻接 Blocked 的开放前沿允许通过。
        Assert.True(grid.ContainsPhysicalFloor(grid.GetCellCenter(20, 24), isArenaUnbounded: true));
        // 超过深度上限（4 格）的远端 Unknown 格必须拒绝。
        Assert.False(grid.ContainsPhysicalFloor(grid.GetCellCenter(10, 24), isArenaUnbounded: true));
        // 紧贴悬崖角 (26,21) 与崖后 (28,24) 的 Unknown 格不得被绕行标记为开放前沿。
        Assert.False(grid.ContainsPhysicalFloor(grid.GetCellCenter(26, 21), isArenaUnbounded: true));
        Assert.False(grid.ContainsPhysicalFloor(grid.GetCellCenter(28, 24), isArenaUnbounded: true));

        // 无界模式 + FloorGrid.HasData 时，GroundTarget Blink 不得落入未证实的 Unknown 格。
        var domain = new WalkableDomain(ArenaBounds.CreateUnbounded(), corridorPatch: null, floorGrid: grid);
        var openUnknown = grid.GetCellCenter(20, 24);
        Assert.True(domain.ContainsLandingFloor(openUnknown, nowSec: 0f));
        Assert.False(domain.ContainsConfirmedLandingFloor(openUnknown, nowSec: 0f));

        var hazard = HazardPrimitive.CreateCircle(player, radiusYalms: 4.5f, startSec: 1.0f, endSec: 2.5f, id: 901u);
        var pState = SolverPlayerState.Standing(player, 6.0f);
        var blinkOpts = MobilityOptionBuffer.Empty;
        blinkOpts.TryAdd(new MobilityEdgeOption
        {
            ActionId = 2262u,
            TargetMode = MobilityEdgeTargetMode.GroundTarget,
            KinematicsKind = MobilityEdgeKinematics.Blink,
            MaxRangeYalms = 20f,
            AnimationLockSec = 0.5f,
            UsageCostPenaltyYalms = 0.5f,
            UsageFlags = MobilityEdgeUsageFlags.Evade
        });

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var res = solver.Solve(ws, in domain, [hazard], HardConstraintBuffer.Empty, CombatValueField.None, in pState, nowSec: 0f, SolverConfig.Default, ReadOnlySpan<HazardPrimitive>.Empty, in blinkOpts);
        if (res.PlannedMobility.HasAction)
        {
            Assert.Equal(DynamicFloorCellState.Walkable, grid.GetCellState(res.PlannedMobility.LandingPosXZ));
        }
    }

    [Fact]
    public void P1B_9_LandingHazardHorizonAlignsWithFsm_NonSurvivalUsesL0Horizon_SurvivalUsesShortHorizon()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateRect(Vector2.Zero, 22f, 22f));
        var cfg = SolverConfig.Default; // L0HorizonSafeSec = 6.0, L0MinDwellSec = 1.5
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();

        // 1. 非生存 Evade：玩家在 (0,0)，宽矩形 (X<=8) t=3.0..4.5s（步行可逃），
        //    而在固定 10y 前冲落点 (+10,0) 处存在 t=4.8..6.0s 的未来危险（超出 1.5s，但在 6.0s 内）。
        var westWide = HazardPrimitive.CreateRect(new Vector2(-4f, 0f), 0f, 18f, 12f, 18f, startSec: 3.0f, endSec: 4.5f, id: 910u);
        var delayedOnLanding = HazardPrimitive.CreateCircle(new Vector2(10f, 0f), radiusYalms: 3.0f, startSec: 4.8f, endSec: 6.0f, id: 911u);
        var dash = MobilityOptionBuffer.Empty;
        dash.TryAdd(new MobilityEdgeOption
        {
            ActionId = 16010u,
            TargetMode = MobilityEdgeTargetMode.SelfForward,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            FixedDistanceYalms = 10f,
            AnimationLockSec = 0.5f,
            UsageCostPenaltyYalms = 1.0f,
            UsageFlags = MobilityEdgeUsageFlags.Evade
        });

        var player = SolverPlayerState.Standing(Vector2.Zero, 6.0f);
        var resNonSurvival = solver.Solve(ws, in domain, [westWide], HardConstraintBuffer.Empty, CombatValueField.None, in player, nowSec: 0f, in cfg, [delayedOnLanding], in dash);
        Assert.False(resNonSurvival.PlannedMobility.HasAction && Vector2.Distance(resNonSurvival.PlannedMobility.LandingPosXZ, new Vector2(10f, 0f)) < 1.5f);

        // 2. 生存必选非 AnchorReturn Evade：半径 12y 即死钢铁 t=0.9..2.0s 困死 (0,0)，
        //    而落点方向 (+15,0) 4.5s 后才出现远期威胁（超出 ~1.5s 短视界）：救命位移必须放行！
        solver.ResetHysteresis();
        var survivalDash = MobilityOptionBuffer.Empty;
        survivalDash.TryAdd(new MobilityEdgeOption
        {
            ActionId = 16010u,
            TargetMode = MobilityEdgeTargetMode.SelfForward,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            FixedDistanceYalms = 15f,
            AnimationLockSec = 0.5f,
            UsageCostPenaltyYalms = 1.0f,
            UsageFlags = MobilityEdgeUsageFlags.Evade
        });
        var lethalNow = HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 12.0f, startSec: 0.9f, endSec: 2.0f, id: 912u);
        var farWave = HazardPrimitive.CreateCircle(new Vector2(15f, 0f), radiusYalms: 3.0f, startSec: 4.5f, endSec: 5.5f, id: 913u);
        var resSurvival = solver.Solve(ws, in domain, [lethalNow], HardConstraintBuffer.Empty, CombatValueField.None, in player, nowSec: 0f, in cfg, [farWave], in survivalDash);
        Assert.True(resSurvival.PlannedMobility.HasAction);
        Assert.True(resSurvival.PlannedMobility.IsSurvivalMandatory);
        Assert.NotEqual(SolveTier.Unavoidable, resSurvival.Tier);
    }

    [Fact]
    public void P1B_11_SlideDashAllowsDelayedSnapshotEscapeMidDash()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateRect(Vector2.Zero, 18f, 18f));
        var cfg = SolverConfig.Default; // SnapshotCushionSec = 0.45s
        // 起点在 (0,0)；延迟威胁在 StartSec = 0.79s 判定（缓冲窗始于 0.34s），半径 11.5y（外缘 9.75y 含边距）。
        // SlideDash 从 0.00s..0.357s 向外冲刺 10y：t=0.34s 跨入缓冲窗时仍在圈内 (9.52y < 9.75y)，但落地 0.357s 已脱出 (10.0y >= 9.75y)。
        var delayedBig = HazardPrimitive.CreateCircle(new Vector2(-2f, 0f), radiusYalms: 11.5f, startSec: 0.79f, endSec: 2.0f, id: 920u);
        var player = SolverPlayerState.Standing(Vector2.Zero, 6.0f);
        var opts = MobilityOptionBuffer.Empty;
        opts.TryAdd(new MobilityEdgeOption
        {
            ActionId = 16010u,
            TargetMode = MobilityEdgeTargetMode.SelfForward,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            FixedDistanceYalms = 10f,
            AnimationLockSec = 0.4f,
            UsageCostPenaltyYalms = 1.0f,
            UsageFlags = MobilityEdgeUsageFlags.Evade
        });

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var res = solver.Solve(ws, in domain, [delayedBig], HardConstraintBuffer.Empty, CombatValueField.None, in player, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in opts);
        Assert.True(res.PlannedMobility.HasAction);
        Assert.Equal(16010u, res.PlannedMobility.ActionId);
        Assert.True(delayedBig.SignedDistance(res.PlannedMobility.LandingPosXZ) >= cfg.SafetyMarginYalms);
    }

    [Fact]
    public void P1B_16_UnclosedFloorGridDoesNotTrapSearchAabbOrCellIntersects()
    {
        var grid = CreateAnchoredGrid(Vector2.Zero);
        FillRectWalkable(grid, 22, 22, 26, 26);
        var player = grid.GetCellCenter(24, 24);
        grid.RecomputeConnectivity(player, isArenaUnbounded: true);
        Assert.False(grid.IsUnboundedPerimeterClosed);

        // 开放前沿 Unknown 格应当允许粗栅格 SIPP 扩展。
        var frontierCellCenter = grid.GetCellCenter(28, 24);
        Assert.True(grid.CellIntersectsReachableWalkable(frontierCellCenter, cellRadius: 0.8f, isArenaUnbounded: true));

        // 未闭合无界网格的 GetSearchAabb 不得将搜索框囚禁在 6.25y×6.25y 初始气泡内。
        var domain = new WalkableDomain(ArenaBounds.CreateUnbounded(), corridorPatch: null, floorGrid: grid);
        domain.GetSearchAabb(player, fallbackHalfExtent: 18f, out var min, out var max);
        Assert.True((max.X - min.X) >= 30f);
        Assert.True((max.Y - min.Y) >= 30f);
    }

    [Fact]
    public void P1B_16_L0StayRejectsOutsideLearnedDeathwallAndBlockedFloorCell()
    {
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;

        // 1. 无界剧本但玩家站在 LearnedDeathwall 之外：不得批准 L0Stay。
        var learned = ArenaBounds.CreateCircle(Vector2.Zero, radiusYalms: 10f);
        var domainLearned = new WalkableDomain(ArenaBounds.CreateUnbounded(), learnedDeathwall: learned);
        var outsidePlayer = SolverPlayerState.Standing(new Vector2(12f, 0f), 6.0f);
        var resLearned = solver.Solve(ws, in domainLearned, ReadOnlySpan<HazardPrimitive>.Empty, GoalSpec.None(), in outsidePlayer, nowSec: 0f, in cfg);
        Assert.NotEqual(SolveTier.L0Stay, resLearned.Tier);
        Assert.True(resLearned.NeedsMove);
        Assert.True(learned.ContainsPlayer(resLearned.TargetPoint));

        // 2. 玩家脚下是 DynamicFloorGrid.Blocked：不得批准 L0Stay。
        solver.ResetHysteresis();
        var grid = CreateAnchoredGrid(Vector2.Zero);
        FillRectWalkable(grid, 20, 20, 28, 28);
        grid.SetCellState(24, 24, DynamicFloorCellState.Blocked);
        var blockedPos = grid.GetCellCenter(24, 24);
        grid.RecomputeConnectivity(grid.GetCellCenter(22, 24), isArenaUnbounded: false);
        var domainBlocked = new WalkableDomain(ArenaBounds.CreateCircle(Vector2.Zero, 20f), floorGrid: grid);
        var blockedPlayer = SolverPlayerState.Standing(blockedPos, 6.0f);
        var resBlocked = solver.Solve(ws, in domainBlocked, ReadOnlySpan<HazardPrimitive>.Empty, GoalSpec.None(), in blockedPlayer, nowSec: 0f, in cfg);
        Assert.NotEqual(SolveTier.L0Stay, resBlocked.Tier);
        Assert.True(resBlocked.NeedsMove);
        Assert.NotEqual(DynamicFloorCellState.Blocked, grid.GetCellState(resBlocked.TargetPoint));
    }

    [Fact]
    public void P1B_16_SolverWithFloorGridAirWallAndJointHorizon_NeverTeleportsThroughWallOrAcceptsFutureUnsafeGoal()
    {
        var wallGrid = CreateAnchoredGrid(Vector2.Zero);
        FillRectWalkable(wallGrid, 20, 20, 28, 28);
        var westPt = wallGrid.GetCellCenter(24, 24);
        var eastPt = wallGrid.GetCellCenter(25, 24);
        // 用一圈三面墙加东面墙把 (24,24) 与 (25,24) 分隔，逼迫 L1/L2 绕行北侧而非穿墙。
        wallGrid.SetBarrierBetween(24, 24, 25, 24, blocked: true);
        wallGrid.RecomputeConnectivity(westPt, isArenaUnbounded: false);

        var wallDomain = new WalkableDomain(ArenaBounds.CreateRect(Vector2.Zero, 15f, 15f), floorGrid: wallGrid);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;
        var player = SolverPlayerState.Standing(westPt, 6.0f);
        var goalEast = GoalSpec.CreateSoakDisk(eastPt, effectiveRadiusYalms: 0.45f);

        var res = solver.Solve(ws, in wallDomain, ReadOnlySpan<HazardPrimitive>.Empty, in goalEast, in player, nowSec: 0f, in cfg);
        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(wallGrid.IsSegmentClearOfWalls(westPt, res.NextWaypoint),
            $"First waypoint {res.NextWaypoint} must not cross air wall from {westPt}.");
        Assert.True(res.PathLengthYalms > Vector2.Distance(westPt, eastPt) + 0.5f,
            $"Expected detour around air wall, got pathLen={res.PathLengthYalms:F2}y.");

        // 2. 联合视界验证（enforceJointHorizon=true 传入 GoalSpec 版 CoarseSippPlanner.Search）：
        //    当前位置无即刻危险，但目标点与起点在 t=4.0..5.0s（处于 6.0s 视界内）全图爆发且存在唯一外侧安全带时，
        //    求解器必须规避 4.0s 后的危险而非停留在危险目标锚点内。
        solver.ResetHysteresis();
        var rectDomain = WalkableDomain.FromArena(ArenaBounds.CreateRect(Vector2.Zero, 16f, 16f));
        var centerHazard = HazardPrimitive.CreateRect(Vector2.Zero, 0f, 16f, 8f, 16f, startSec: 4.0f, endSec: 5.0f, id: 940u);
        var centerGoal = GoalSpec.CreatePointAnchor(Vector2.Zero, deadbandYalms: 1.0f);
        var standCenter = SolverPlayerState.Standing(Vector2.Zero, 6.0f);

        var resHorizon = solver.Solve(ws, in rectDomain, [centerHazard], in centerGoal, in standCenter, nowSec: 0f, in cfg);
        Assert.NotEqual(SolveTier.L0Stay, resHorizon.Tier);
        Assert.True(resHorizon.NeedsMove);
        Assert.True(centerHazard.SignedDistanceAt(resHorizon.TargetPoint, 4.5f) >= cfg.SafetyMarginYalms - 0.01f);
    }

    [Fact]
    public void P1B_16_And_P2_SetAnchorSameCenterNoPreserveClears_AndOverlapShiftClearsDanglingWalls()
    {
        // 1. shiftX == 0 && shiftZ == 0 且 preserveOverlap: false 必须清空网格并递增 TopologyVersion。
        var grid = CreateAnchoredGrid(Vector2.Zero);
        grid.SetCellState(24, 24, DynamicFloorCellState.Blocked);
        var verBeforeClear = grid.TopologyVersion;
        grid.SetAnchorCenteredAt(Vector2.Zero, elevationY: 0f, preserveOverlap: false);
        Assert.False(grid.HasData);
        Assert.Equal(0, grid.BlockedCellCount);
        Assert.Equal(DynamicFloorCellState.Unknown, grid.GetCellState(24, 24));
        Assert.True(grid.TopologyVersion > verBeforeClear);

        // 2. 四向平移保留重叠区时，外缘及紧邻重置空白区的悬空单侧空气墙位必须清除。
        var shiftGrid = CreateAnchoredGrid(Vector2.Zero);
        shiftGrid.SetBarrierBetween(45, 24, 46, 24, blocked: true); // gx=45 PosX, gx=46 NegX
        shiftGrid.SetBarrierBetween(1, 24, 2, 24, blocked: true);   // gx=1 PosX, gx=2 NegX
        // 向 +X 平移 2 格（srcX = gx + 2）：原 gx=2 移至 gx=0（其 NegX 指向出界），原 gx=45 移至 gx=43。
        shiftGrid.SetAnchorCenteredAt(new Vector2(2f * DynamicFloorGrid.CellSizeYalms, 0f), elevationY: 0f, preserveOverlap: true);
        Assert.Equal(FloorWallMask.None, shiftGrid.WallMasks[(24 * DynamicFloorGrid.GridSide) + 0] & FloorWallMask.NegX);
        Assert.Equal(FloorWallMask.PosX, shiftGrid.WallMasks[(24 * DynamicFloorGrid.GridSide) + 43] & FloorWallMask.PosX);

        // 向 -X 平移 1 格（srcX = gx - 1）：原 (46,24)-(47,24) 的 gx=47 移出网格，原 gx=46 移至 gx=47 时其 PosX 悬空位必须清除！
        var borderGrid = CreateAnchoredGrid(Vector2.Zero);
        borderGrid.SetBarrierBetween(46, 24, 47, 24, blocked: true);
        borderGrid.SetAnchorCenteredAt(new Vector2(-DynamicFloorGrid.CellSizeYalms, 0f), elevationY: 0f, preserveOverlap: true);
        Assert.Equal(FloorWallMask.None, borderGrid.WallMasks[(24 * DynamicFloorGrid.GridSide) + 47] & FloorWallMask.PosX);
        Assert.Equal(FloorWallMask.None, borderGrid.WallMasks[(24 * DynamicFloorGrid.GridSide) + 0] & FloorWallMask.NegX);

        // 向 +Z 平移 1 格（srcZ = gz + 1）：原 (24,0)-(24,1) 的 gz=0 移出网格，原 gz=1 移至 gz=0 时其 NegZ 悬空位必须清除！
        var zBorderGrid = CreateAnchoredGrid(Vector2.Zero);
        zBorderGrid.SetBarrierBetween(24, 0, 24, 1, blocked: true);
        zBorderGrid.SetAnchorCenteredAt(new Vector2(0f, DynamicFloorGrid.CellSizeYalms), elevationY: 0f, preserveOverlap: true);
        Assert.Equal(FloorWallMask.None, zBorderGrid.WallMasks[(0 * DynamicFloorGrid.GridSide) + 24] & FloorWallMask.NegZ);
    }

    [Fact]
    public void P2_PreemptionEdgeHashIncludesMobilityOptions_AndIgnoresTargetAllyPositionJitter()
    {
        var slot = new TacticalInputSlot();
        var baseHash = slot.ComputePreemptionEdgeHash();

        var optA = new MobilityEdgeOption
        {
            ActionId = 155u,
            TargetEntityId = 2001UL,
            FixedTargetPosXZ = new Vector2(10f, 10f),
            TargetMode = MobilityEdgeTargetMode.TargetAlly,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            MaxRangeYalms = 25f,
            UsageFlags = MobilityEdgeUsageFlags.Evade | MobilityEdgeUsageFlags.AllySnap
        };
        var optB = new MobilityEdgeOption
        {
            ActionId = 7419u,
            FixedTargetPosXZ = new Vector2(5f, 5f),
            TargetMode = MobilityEdgeTargetMode.AnchorReturn,
            KinematicsKind = MobilityEdgeKinematics.Blink,
            MaxRangeYalms = 25f,
            UsageFlags = MobilityEdgeUsageFlags.AnchorReturn
        };

        var bufAB = MobilityOptionBuffer.Empty;
        bufAB.TryAdd(in optA);
        bufAB.TryAdd(in optB);
        slot.MobilityOptions = bufAB;
        var hashAB = slot.ComputePreemptionEdgeHash();
        Assert.NotEqual(baseHash, hashAB);

        // 顺序无关：先加 B 再加 A 必须产生相同哈希。
        var bufBA = MobilityOptionBuffer.Empty;
        bufBA.TryAdd(in optB);
        bufBA.TryAdd(in optA);
        slot.MobilityOptions = bufBA;
        Assert.Equal(hashAB, slot.ComputePreemptionEdgeHash());

        // 移动队友位置抖动不应改变边沿哈希。
        var optAMoved = optA with { FixedTargetPosXZ = new Vector2(18f, -4f) };
        var bufMoved = MobilityOptionBuffer.Empty;
        bufMoved.TryAdd(in optAMoved);
        bufMoved.TryAdd(in optB);
        slot.MobilityOptions = bufMoved;
        Assert.Equal(hashAB, slot.ComputePreemptionEdgeHash());

        // 非队友锚点位置变化必须改变边沿哈希。
        var optBMoved = optB with { FixedTargetPosXZ = new Vector2(12f, 5f) };
        var bufAnchorMoved = MobilityOptionBuffer.Empty;
        bufAnchorMoved.TryAdd(in optA);
        bufAnchorMoved.TryAdd(in optBMoved);
        slot.MobilityOptions = bufAnchorMoved;
        Assert.NotEqual(hashAB, slot.ComputePreemptionEdgeHash());
    }
}
