using System.Numerics;
using CsCheck;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// DynamicFloorGrid 动态地面拓扑网格属性测试：
/// 覆盖单元/空气墙/锚点平移/拷贝序列下的互逆墙位对称性、TopologyVersion 单调性与 TopologyHash 变更敏感性、
/// 4-邻域无对角穿缝 BFS 连通不变量以及线段 DDA 射线检测对稠密步进预言机的可靠性。
/// </summary>
public sealed class DynamicFloorGridPropertyTests
{
    private const string DefaultSeed = "000000000021";
    private const int Side = DynamicFloorGrid.GridSide;
    private const float CellSize = DynamicFloorGrid.CellSizeYalms;

    private static string ResolveSeed(string fallback) =>
        Environment.GetEnvironmentVariable("AE4_CSCHECK_SEED") is { Length: > 0 } env ? env : fallback;

    private enum GridOpKind : byte
    {
        SetCell = 0,
        SetBarrier = 1,
        ShiftPreserveOverlap = 2,
        RecomputeBfs = 3,
        CopyRoundTrip = 4
    }

    private readonly record struct GridOp(
        GridOpKind Kind,
        int Gx,
        int Gz,
        int DirOrShiftX,
        int ShiftZ,
        DynamicFloorCellState State,
        float FloorY,
        bool Flag);

    [Fact]
    public void RandomMutationsShiftsAndCopies_MaintainWallSymmetryVersionMonotonicityHashSensitivityAndOverlapModel()
    {
        var coordGen = Gen.OneOf(Gen.Int[18, 29], Gen.Int[0, Side - 1]);
        var stateGen = Gen.OneOf(
            DynamicFloorCellState.Unknown,
            DynamicFloorCellState.Walkable,
            DynamicFloorCellState.Blocked);
        var opKindGen = Gen.OneOf(
            GridOpKind.SetCell,
            GridOpKind.SetCell,
            GridOpKind.SetBarrier,
            GridOpKind.SetBarrier,
            GridOpKind.ShiftPreserveOverlap,
            GridOpKind.RecomputeBfs,
            GridOpKind.CopyRoundTrip);

        var opGen = Gen.Select(
            opKindGen,
            coordGen,
            coordGen,
            Gen.Int[-50, 50],
            Gen.Int[-50, 50],
            stateGen,
            Gen.Float[-12f, 12f],
            Gen.Bool,
            (kind, gx, gz, dOrSx, sz, st, fy, flag) => new GridOp(kind, gx, gz, dOrSx, sz, st, fy, flag));

        var scenarioGen = Gen.Select(
            Gen.Int[-40, 40],
            Gen.Int[-40, 40],
            Gen.Float[-5f, 5f],
            opGen.Array[15, 35]);

        scenarioGen.Sample((initCellX, initCellZ, elevationY, ops) =>
        {
            var grid = new DynamicFloorGrid();
            var scratchCopy = new DynamicFloorGrid();

            var initCenter = new Vector2((initCellX + (Side / 2) + 0.5f) * CellSize, (initCellZ + (Side / 2) + 0.5f) * CellSize);
            grid.SetAnchorCenteredAt(initCenter, elevationY, preserveOverlap: false);
            Assert.True(grid.HasAnchor);

            var refModel = new ReferenceGridModel(initCellX, initCellZ);
            var prevVersion = grid.TopologyVersion;

            for (var i = 0; i < ops.Length; i++)
            {
                var op = ops[i];
                switch (op.Kind)
                {
                    case GridOpKind.SetCell:
                    {
                        var beforeState = grid.GetCellState(op.Gx, op.Gz);
                        var beforeVer = grid.TopologyVersion;
                        Assert.True(grid.SetCellState(op.Gx, op.Gz, op.State, op.FloorY));
                        refModel.SetCell(op.Gx, op.Gz, op.State, op.FloorY);

                        if (beforeState != op.State)
                            Assert.True(grid.TopologyVersion > beforeVer);
                        else
                            Assert.Equal(beforeVer, grid.TopologyVersion);
                        break;
                    }
                    case GridOpKind.SetBarrier:
                    {
                        var dir = Math.Abs(op.DirOrShiftX) % 6;
                        var (nx, nz) = dir switch
                        {
                            0 => (op.Gx + 1, op.Gz),
                            1 => (op.Gx - 1, op.Gz),
                            2 => (op.Gx, op.Gz + 1),
                            3 => (op.Gx, op.Gz - 1),
                            4 => (op.Gx + 1, op.Gz + 1), // 对角线非法邻接，应返回 false 且不破坏状态
                            _ => (op.Gx, op.Gz)          // 自身非法邻接，应返回 false
                        };

                        var beforeWalls = grid.WallMasks.ToArray();
                        var beforeVer = grid.TopologyVersion;
                        var ok = grid.SetBarrierBetween(op.Gx, op.Gz, nx, nz, op.Flag);
                        var expectedOk = dir < 4 && (uint)nx < Side && (uint)nz < Side;
                        Assert.Equal(expectedOk, ok);

                        if (expectedOk)
                        {
                            var changed = refModel.SetBarrier(op.Gx, op.Gz, nx, nz, op.Flag);
                            if (changed)
                                Assert.True(grid.TopologyVersion > beforeVer);
                            else
                                Assert.Equal(beforeVer, grid.TopologyVersion);
                        }
                        else
                        {
                            Assert.Equal(beforeVer, grid.TopologyVersion);
                            Assert.True(grid.WallMasks.SequenceEqual(beforeWalls));
                        }

                        break;
                    }
                    case GridOpKind.ShiftPreserveOverlap:
                    {
                        // 限制平移步长在 [-50, 50]，同时覆盖部分重叠与 >=48 完全滑出清空
                        var sx = Math.Clamp(op.DirOrShiftX, -50, 50);
                        var sz = Math.Clamp(op.ShiftZ, -50, 50);
                        var targetAnchorX = refModel.AnchorX + sx;
                        var targetAnchorZ = refModel.AnchorZ + sz;
                        var newCenter = new Vector2(
                            (targetAnchorX + (Side / 2) + 0.5f) * CellSize,
                            (targetAnchorZ + (Side / 2) + 0.5f) * CellSize);

                        var beforeVer = grid.TopologyVersion;
                        var hadState = grid.HasData || grid.HasConnectivity || grid.TopologyHash != 0UL;
                        grid.SetAnchorCenteredAt(newCenter, elevationY, preserveOverlap: true);
                        refModel.Shift(sx, sz);

                        if (sx != 0 || sz != 0)
                        {
                            if (Math.Abs(sx) < Side && Math.Abs(sz) < Side)
                                Assert.True(grid.TopologyVersion > beforeVer);
                            else if (hadState)
                                Assert.True(grid.TopologyVersion > beforeVer);
                        }
                        else
                        {
                            Assert.Equal(beforeVer, grid.TopologyVersion);
                        }

                        break;
                    }
                    case GridOpKind.RecomputeBfs:
                    {
                        var playerPos = grid.GetCellCenter(op.Gx, op.Gz);
                        grid.RecomputeConnectivity(playerPos, op.Flag);
                        Assert.True(grid.HasConnectivity);

                        // 幂等重算不改变哈希与版本号
                        var hash1 = grid.TopologyHash;
                        var ver1 = grid.TopologyVersion;
                        grid.RecomputeConnectivity(playerPos, op.Flag);
                        Assert.Equal(hash1, grid.TopologyHash);
                        Assert.Equal(ver1, grid.TopologyVersion);

                        // 翻转无界标记重算必须改变 TopologyHash 并递增 TopologyVersion
                        grid.RecomputeConnectivity(playerPos, !op.Flag);
                        Assert.NotEqual(hash1, grid.TopologyHash);
                        Assert.True(grid.TopologyVersion > ver1);
                        break;
                    }
                    case GridOpKind.CopyRoundTrip:
                    {
                        scratchCopy.CopyFrom(grid);
                        Assert.Equal(grid.TopologyHash, scratchCopy.TopologyHash);
                        Assert.Equal(grid.TopologyVersion, scratchCopy.TopologyVersion);
                        Assert.Equal(grid.WalkableCellCount, scratchCopy.WalkableCellCount);
                        Assert.Equal(grid.BlockedCellCount, scratchCopy.BlockedCellCount);
                        Assert.True(grid.RawCells.SequenceEqual(scratchCopy.RawCells));
                        Assert.True(grid.WallMasks.SequenceEqual(scratchCopy.WallMasks));
                        Assert.True(grid.ReachabilityMap.SequenceEqual(scratchCopy.ReachabilityMap));
                        break;
                    }
                }

                Assert.True(grid.TopologyVersion >= prevVersion);
                prevVersion = grid.TopologyVersion;

                AssertWallSymmetryAndBorderHygiene(grid);
                refModel.AssertMatches(grid);
            }
        }, seed: ResolveSeed(DefaultSeed), iter: 90, time: -1, threads: 1);
    }

    [Fact]
    public void RecomputeConnectivity_MatchesIndependentFourNeighborBfsWithoutDiagonalLeak()
    {
        var patchStateGen = Gen.OneOf(
            DynamicFloorCellState.Unknown,
            DynamicFloorCellState.Walkable,
            DynamicFloorCellState.Walkable,
            DynamicFloorCellState.Blocked);

        var wallEdgeGen = Gen.Select(Gen.Int[16, 31], Gen.Int[16, 31], Gen.Bool);

        var scenarioGen = Gen.Select(
            patchStateGen.Array[16 * 16, 16 * 16],
            wallEdgeGen.Array[0, 50],
            Gen.Int[16, 31],
            Gen.Int[16, 31],
            Gen.Bool);

        scenarioGen.Sample((patchCells, walls, px, pz, isUnbounded) =>
        {
            var grid = new DynamicFloorGrid();
            grid.SetAnchorCenteredAt(Vector2.Zero, 0f, preserveOverlap: false);

            // 填充 16x16 核心迷宫区，并保证玩家脚下格在当前模式下可通行以锚定确定性 BFS 起点
            for (var dz = 0; dz < 16; dz++)
            {
                for (var dx = 0; dx < 16; dx++)
                {
                    var gx = 16 + dx;
                    var gz = 16 + dz;
                    grid.SetCellState(gx, gz, patchCells[(dz * 16) + dx]);
                }
            }

            grid.SetCellState(px, pz, DynamicFloorCellState.Walkable);

            for (var i = 0; i < walls.Length; i++)
            {
                var (wx, wz, vertical) = walls[i];
                var nx = vertical ? wx : Math.Min(Side - 1, wx + 1);
                var nz = vertical ? Math.Min(Side - 1, wz + 1) : wz;
                if (nx != wx || nz != wz)
                    grid.SetBarrierBetween(wx, wz, nx, nz, blocked: true);
            }

            var playerWorld = grid.GetCellCenter(px, pz);
            grid.RecomputeConnectivity(playerWorld, isUnbounded);

            var expectedReachable = ComputeReferenceBfs(grid, px, pz, isUnbounded);
            var actualReach = grid.ReachabilityMap;
            var rawCells = grid.RawCells;

            var expReachCount = 0;
            var expIslandCount = 0;
            var expWalkableCount = 0;
            var expBlockedCount = 0;

            for (var idx = 0; idx < DynamicFloorGrid.CellCount; idx++)
            {
                var cell = rawCells[idx];
                if (cell == DynamicFloorCellState.Walkable) expWalkableCount++;
                else if (cell == DynamicFloorCellState.Blocked) expBlockedCount++;

                if (expectedReachable[idx])
                {
                    expReachCount++;
                    Assert.Equal(FloorReachability.Reachable, actualReach[idx]);
                }
                else if (cell == DynamicFloorCellState.Walkable)
                {
                    expIslandCount++;
                    Assert.Equal(FloorReachability.DisconnectedIsland, actualReach[idx]);
                }
                else
                {
                    Assert.Equal(FloorReachability.Unreachable, actualReach[idx]);
                }
            }

            Assert.Equal(expWalkableCount, grid.WalkableCellCount);
            Assert.Equal(expBlockedCount, grid.BlockedCellCount);
            Assert.Equal(expReachCount, grid.ReachableCellCount);
            Assert.Equal(expIslandCount, grid.DisconnectedWalkableCellCount);

            // 验证哈希敏感性：将玩家脚下格改为 Blocked 或翻转一堵非冗余墙必须改变 TopologyHash
            var beforeHash = grid.TopologyHash;
            grid.SetCellState(px, pz, DynamicFloorCellState.Blocked);
            grid.RecomputeConnectivity(playerWorld, isUnbounded);
            Assert.NotEqual(beforeHash, grid.TopologyHash);
        }, seed: ResolveSeed("000000000022"), iter: 90, time: -1, threads: 1);
    }

    [Fact]
    public void SegmentRaycast_SoundAgainstDensePointSteppingOracleAndRejectsDiagonalCliffCorners()
    {
        var cellGen = Gen.OneOf(
            DynamicFloorCellState.Walkable,
            DynamicFloorCellState.Walkable,
            DynamicFloorCellState.Walkable,
            DynamicFloorCellState.Blocked,
            DynamicFloorCellState.Unknown);
        var wallGen = Gen.Select(Gen.Int[18, 29], Gen.Int[18, 29], Gen.Bool);
        // 使用偏离格线顶点的格内偏移 [0.15, 0.85]，使连续线段穿过唯一的 4-邻域单元链
        var endpointGen = Gen.Select(Gen.Int[18, 29], Gen.Int[18, 29], Gen.Float[0.15f, 0.85f], Gen.Float[0.15f, 0.85f]);

        var scenarioGen = Gen.Select(
            cellGen.Array[12 * 12, 12 * 12],
            wallGen.Array[0, 30],
            endpointGen,
            endpointGen,
            Gen.Bool);

        scenarioGen.Sample((cells, walls, p0Spec, p1Spec, isUnbounded) =>
        {
            var grid = new DynamicFloorGrid();
            grid.SetAnchorCenteredAt(Vector2.Zero, 0f, preserveOverlap: false);

            for (var dz = 0; dz < 12; dz++)
            {
                for (var dx = 0; dx < 12; dx++)
                    grid.SetCellState(18 + dx, 18 + dz, cells[(dz * 12) + dx]);
            }

            var sx = p0Spec.Item1;
            var sz = p0Spec.Item2;
            grid.SetCellState(sx, sz, DynamicFloorCellState.Walkable);

            for (var i = 0; i < walls.Length; i++)
            {
                var (wx, wz, vert) = walls[i];
                var nx = vert ? wx : wx + 1;
                var nz = vert ? wz + 1 : wz;
                if ((uint)nx < Side && (uint)nz < Side)
                    grid.SetBarrierBetween(wx, wz, nx, nz, blocked: true);
            }

            var origin = grid.AnchorOriginMinXZ;
            var startXZ = origin + new Vector2((sx + p0Spec.Item3) * CellSize, (sz + p0Spec.Item4) * CellSize);
            var endXZ = origin + new Vector2((p1Spec.Item1 + p1Spec.Item3) * CellSize, (p1Spec.Item2 + p1Spec.Item4) * CellSize);

            grid.RecomputeConnectivity(startXZ, isUnbounded);

            var clearWalls = grid.IsSegmentClearOfWalls(startXZ, endXZ);
            var clearTerrain = grid.IsSegmentClearOfTerrain(startXZ, endXZ, isArenaUnbounded: isUnbounded);

            // 稠密步进预言机：每步 <= 0.015y（每格 >= 83 个采样点）
            var dist = Vector2.Distance(startXZ, endXZ);
            var steps = Math.Max(16, (int)MathF.Ceiling(dist / 0.015f));
            var denseCrossedWall = false;
            var denseHitBlockedOrUnreachable = false;

            grid.TryWorldToCell(startXZ, out var prevGx, out var prevGz);
            for (var k = 0; k <= steps; k++)
            {
                var t = (float)k / steps;
                var pt = Vector2.Lerp(startXZ, endXZ, t);
                if (IsNearGridLine(pt, origin, 2e-4f))
                    continue;
                if (!grid.TryWorldToCell(pt, out var gx, out var gz))
                    continue;

                var idx = (gz * Side) + gx;
                var cellState = grid.RawCells[idx];
                var reach = grid.ReachabilityMap[idx];
                if (cellState == DynamicFloorCellState.Blocked
                    || (!isUnbounded && reach != FloorReachability.Reachable)
                    || (isUnbounded && cellState == DynamicFloorCellState.Walkable && reach != FloorReachability.Reachable))
                {
                    denseHitBlockedOrUnreachable = true;
                }

                var stepDx = gx - prevGx;
                var stepDz = gz - prevGz;
                if (Math.Abs(stepDx) + Math.Abs(stepDz) == 1)
                {
                    if (HasBarrierBetween(grid, prevGx, prevGz, gx, gz))
                        denseCrossedWall = true;
                }

                prevGx = gx;
                prevGz = gz;
            }

            if (clearWalls)
                Assert.False(denseCrossedWall, "IsSegmentClearOfWalls returned true across a blocked wall edge.");

            if (clearTerrain)
            {
                Assert.False(denseCrossedWall, "IsSegmentClearOfTerrain returned true across a blocked wall edge.");
                Assert.False(denseHitBlockedOrUnreachable, "IsSegmentClearOfTerrain returned true across a blocked or disconnected cell.");
            }
        }, seed: ResolveSeed("000000000023"), iter: 90, time: -1, threads: 1);

        // 专项检验精确穿过格线交点的 45° 对角射线：任一正交侧邻格为 Blocked 时严禁穿角放行
        Gen.Select(Gen.Int[10, 35], Gen.Int[10, 35], Gen.Bool, Gen.Bool).Sample((cx, cz, blockXSide, isUnbounded) =>
        {
            var grid = new DynamicFloorGrid();
            grid.SetAnchorCenteredAt(Vector2.Zero, 0f, preserveOverlap: false);
            for (var z = cx - 2 >= 0 ? cz - 2 : 0; z <= Math.Min(Side - 1, cz + 3); z++)
            {
                for (var x = Math.Max(0, cx - 2); x <= Math.Min(Side - 1, cx + 3); x++)
                    grid.SetCellState(x, z, DynamicFloorCellState.Walkable);
            }

            if (blockXSide)
                grid.SetCellState(cx + 1, cz, DynamicFloorCellState.Blocked);
            else
                grid.SetCellState(cx, cz + 1, DynamicFloorCellState.Blocked);

            var pStart = grid.GetCellCenter(cx, cz);
            var pEnd = grid.GetCellCenter(cx + 1, cz + 1);
            grid.RecomputeConnectivity(pStart, isUnbounded);

            Assert.False(grid.IsSegmentClearOfTerrain(pStart, pEnd, isUnbounded));
        }, seed: ResolveSeed("000000000024"), iter: 80, time: -1, threads: 1);
    }

    private static void AssertWallSymmetryAndBorderHygiene(DynamicFloorGrid grid)
    {
        var walls = grid.WallMasks;
        for (var gz = 0; gz < Side; gz++)
        {
            var row = gz * Side;
            for (var gx = 0; gx < Side; gx++)
            {
                var w = walls[row + gx];
                if (gx == 0)
                    Assert.Equal(FloorWallMask.None, w & FloorWallMask.NegX);
                if (gx == Side - 1)
                    Assert.Equal(FloorWallMask.None, w & FloorWallMask.PosX);
                if (gz == 0)
                    Assert.Equal(FloorWallMask.None, w & FloorWallMask.NegZ);
                if (gz == Side - 1)
                    Assert.Equal(FloorWallMask.None, w & FloorWallMask.PosZ);

                if (gx + 1 < Side)
                {
                    var right = walls[row + gx + 1];
                    Assert.Equal((w & FloorWallMask.PosX) != 0, (right & FloorWallMask.NegX) != 0);
                }

                if (gz + 1 < Side)
                {
                    var down = walls[((gz + 1) * Side) + gx];
                    Assert.Equal((w & FloorWallMask.PosZ) != 0, (down & FloorWallMask.NegZ) != 0);
                }
            }
        }
    }

    private static bool IsCellTraversableInRef(ReadOnlySpan<DynamicFloorCellState> cells, int idx, bool isUnbounded) =>
        isUnbounded
            ? cells[idx] == DynamicFloorCellState.Walkable
            : cells[idx] != DynamicFloorCellState.Blocked;

    private static bool[] ComputeReferenceBfs(DynamicFloorGrid grid, int seedGx, int seedGz, bool isUnbounded)
    {
        var reachable = new bool[DynamicFloorGrid.CellCount];
        var cells = grid.RawCells;
        var walls = grid.WallMasks;

        var seedIdx = (seedGz * Side) + seedGx;
        if (!IsCellTraversableInRef(cells, seedIdx, isUnbounded))
            return reachable;

        var queue = new Queue<int>();
        reachable[seedIdx] = true;
        queue.Enqueue(seedIdx);

        while (queue.Count > 0)
        {
            var cur = queue.Dequeue();
            var gx = cur % Side;
            var gz = cur / Side;
            var w = walls[cur];

            if (gx + 1 < Side && (w & FloorWallMask.PosX) == 0 && (walls[cur + 1] & FloorWallMask.NegX) == 0
                && !reachable[cur + 1] && IsCellTraversableInRef(cells, cur + 1, isUnbounded))
            {
                reachable[cur + 1] = true;
                queue.Enqueue(cur + 1);
            }

            if (gx - 1 >= 0 && (w & FloorWallMask.NegX) == 0 && (walls[cur - 1] & FloorWallMask.PosX) == 0
                && !reachable[cur - 1] && IsCellTraversableInRef(cells, cur - 1, isUnbounded))
            {
                reachable[cur - 1] = true;
                queue.Enqueue(cur - 1);
            }

            if (gz + 1 < Side && (w & FloorWallMask.PosZ) == 0 && (walls[cur + Side] & FloorWallMask.NegZ) == 0
                && !reachable[cur + Side] && IsCellTraversableInRef(cells, cur + Side, isUnbounded))
            {
                reachable[cur + Side] = true;
                queue.Enqueue(cur + Side);
            }

            if (gz - 1 >= 0 && (w & FloorWallMask.NegZ) == 0 && (walls[cur - Side] & FloorWallMask.PosZ) == 0
                && !reachable[cur - Side] && IsCellTraversableInRef(cells, cur - Side, isUnbounded))
            {
                reachable[cur - Side] = true;
                queue.Enqueue(cur - Side);
            }
        }

        return reachable;
    }

    private static bool HasBarrierBetween(DynamicFloorGrid grid, int gx1, int gz1, int gx2, int gz2)
    {
        var walls = grid.WallMasks;
        var w1 = walls[(gz1 * Side) + gx1];
        var w2 = walls[(gz2 * Side) + gx2];
        var dx = gx2 - gx1;
        var dz = gz2 - gz1;
        return (dx, dz) switch
        {
            (1, 0) => (w1 & FloorWallMask.PosX) != 0 || (w2 & FloorWallMask.NegX) != 0,
            (-1, 0) => (w1 & FloorWallMask.NegX) != 0 || (w2 & FloorWallMask.PosX) != 0,
            (0, 1) => (w1 & FloorWallMask.PosZ) != 0 || (w2 & FloorWallMask.NegZ) != 0,
            (0, -1) => (w1 & FloorWallMask.NegZ) != 0 || (w2 & FloorWallMask.PosZ) != 0,
            _ => false
        };
    }

    private static bool IsNearGridLine(Vector2 pt, Vector2 origin, float eps)
    {
        var rx = (pt.X - origin.X) / CellSize;
        var rz = (pt.Y - origin.Y) / CellSize;
        var fx = rx - MathF.Floor(rx);
        var fz = rz - MathF.Floor(rz);
        var cellEps = eps / CellSize;
        return fx < cellEps || fx > 1f - cellEps || fz < cellEps || fz > 1f - cellEps;
    }

    private sealed class ReferenceGridModel
    {
        private DynamicFloorCellState[] _cells = new DynamicFloorCellState[DynamicFloorGrid.CellCount];
        private FloorWallMask[] _walls = new FloorWallMask[DynamicFloorGrid.CellCount];
        private float[] _floorY = new float[DynamicFloorGrid.CellCount];

        public ReferenceGridModel(int anchorX, int anchorZ)
        {
            AnchorX = anchorX;
            AnchorZ = anchorZ;
        }

        public int AnchorX { get; private set; }
        public int AnchorZ { get; private set; }

        public void SetCell(int gx, int gz, DynamicFloorCellState state, float floorY)
        {
            var idx = (gz * Side) + gx;
            _cells[idx] = state;
            _floorY[idx] = float.IsFinite(floorY) ? floorY : 0f;
        }

        public bool SetBarrier(int gx1, int gz1, int gx2, int gz2, bool blocked)
        {
            var (m1, m2) = (gx2 - gx1, gz2 - gz1) switch
            {
                (1, 0) => (FloorWallMask.PosX, FloorWallMask.NegX),
                (-1, 0) => (FloorWallMask.NegX, FloorWallMask.PosX),
                (0, 1) => (FloorWallMask.PosZ, FloorWallMask.NegZ),
                (0, -1) => (FloorWallMask.NegZ, FloorWallMask.PosZ),
                _ => (FloorWallMask.None, FloorWallMask.None)
            };

            var i1 = (gz1 * Side) + gx1;
            var i2 = (gz2 * Side) + gx2;
            var p1 = _walls[i1];
            var p2 = _walls[i2];
            if (blocked)
            {
                _walls[i1] |= m1;
                _walls[i2] |= m2;
            }
            else
            {
                _walls[i1] &= ~m1;
                _walls[i2] &= ~m2;
            }

            return _walls[i1] != p1 || _walls[i2] != p2;
        }

        public void Shift(int shiftX, int shiftZ)
        {
            if (shiftX == 0 && shiftZ == 0)
                return;

            AnchorX += shiftX;
            AnchorZ += shiftZ;
            var nextCells = new DynamicFloorCellState[DynamicFloorGrid.CellCount];
            var nextWalls = new FloorWallMask[DynamicFloorGrid.CellCount];
            var nextY = new float[DynamicFloorGrid.CellCount];

            if (Math.Abs(shiftX) < Side && Math.Abs(shiftZ) < Side)
            {
                for (var gz = 0; gz < Side; gz++)
                {
                    var srcZ = gz + shiftZ;
                    if ((uint)srcZ >= Side)
                        continue;
                    for (var gx = 0; gx < Side; gx++)
                    {
                        var srcX = gx + shiftX;
                        if ((uint)srcX >= Side)
                            continue;
                        var dstIdx = (gz * Side) + gx;
                        var srcIdx = (srcZ * Side) + srcX;
                        nextCells[dstIdx] = _cells[srcIdx];
                        nextY[dstIdx] = _floorY[srcIdx];

                        // 只保留两端均仍在新网格内的内部互逆墙位
                        var w = _walls[srcIdx];
                        if (gx == 0 || srcX == 0) w &= ~FloorWallMask.NegX;
                        if (gx == Side - 1 || srcX == Side - 1) w &= ~FloorWallMask.PosX;
                        if (gz == 0 || srcZ == 0) w &= ~FloorWallMask.NegZ;
                        if (gz == Side - 1 || srcZ == Side - 1) w &= ~FloorWallMask.PosZ;
                        nextWalls[dstIdx] = w;
                    }
                }
            }

            _cells = nextCells;
            _walls = nextWalls;
            _floorY = nextY;
        }

        public void AssertMatches(DynamicFloorGrid actual)
        {
            Assert.Equal(new Vector2(AnchorX * CellSize, AnchorZ * CellSize), actual.AnchorOriginMinXZ);
            Assert.True(actual.RawCells.SequenceEqual(_cells));
            Assert.True(actual.WallMasks.SequenceEqual(_walls));
            Assert.True(actual.FloorElevations.SequenceEqual(_floorY));
        }
    }
}
