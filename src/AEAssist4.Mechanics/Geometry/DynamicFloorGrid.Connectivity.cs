using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>动态地面拓扑网格的 4-邻域 BFS 连通性、开放前沿扩展与种子搜索逻辑。</summary>
public sealed partial class DynamicFloorGrid
{
    /// <summary>
    /// 从玩家位置执行严格 4-邻域 BFS（禁止对角穿洞，校验互逆空气墙掩码），
    /// 更新可达性、孤岛统计、紧凑可达 AABB 与确定性 FNV-1a <see cref="TopologyHash"/>。
    /// </summary>
    public void RecomputeConnectivity(Vector2 playerXZ, bool isArenaUnbounded)
    {
        if (!_hasAnchor)
            return;

        Array.Clear(_reachability);
        Array.Clear(_openUnknownReachable);
        var hasWalls = RecountCellsAndDataFlag();
        _reachableCellCount = 0;
        _disconnectedWalkableCellCount = 0;
        _openFrontierCellCount = 0;
        _isUnboundedPerimeterClosed = false;
        _connectivityUnbounded = isArenaUnbounded;
        _hasReachableAabb = false;
        _reachableMinXZ = Vector2.Zero;
        _reachableMaxXZ = Vector2.Zero;

        if (TryFindSeedCell(playerXZ, isArenaUnbounded, out var seedGx, out var seedGz))
        {
            var head = 0;
            var tail = 0;
            var seedIdx = (seedGz * GridSide) + seedGx;
            _reachability[seedIdx] = FloorReachability.Reachable;
            _bfsQueue[tail++] = (ushort)seedIdx;

            while (head < tail)
            {
                var idx = _bfsQueue[head++];
                var gx = idx % GridSide;
                var gz = idx / GridSide;
                var wall = _walls[idx];

                // +X
                if (gx + 1 < GridSide && (wall & FloorWallMask.PosX) == 0)
                {
                    var nIdx = idx + 1;
                    if (_reachability[nIdx] == FloorReachability.Unreachable
                        && (_walls[nIdx] & FloorWallMask.NegX) == 0
                        && IsCellTraversable(nIdx, isArenaUnbounded))
                    {
                        _reachability[nIdx] = FloorReachability.Reachable;
                        _bfsQueue[tail++] = (ushort)nIdx;
                    }
                }

                // -X
                if (gx - 1 >= 0 && (wall & FloorWallMask.NegX) == 0)
                {
                    var nIdx = idx - 1;
                    if (_reachability[nIdx] == FloorReachability.Unreachable
                        && (_walls[nIdx] & FloorWallMask.PosX) == 0
                        && IsCellTraversable(nIdx, isArenaUnbounded))
                    {
                        _reachability[nIdx] = FloorReachability.Reachable;
                        _bfsQueue[tail++] = (ushort)nIdx;
                    }
                }

                // +Z
                if (gz + 1 < GridSide && (wall & FloorWallMask.PosZ) == 0)
                {
                    var nIdx = idx + GridSide;
                    if (_reachability[nIdx] == FloorReachability.Unreachable
                        && (_walls[nIdx] & FloorWallMask.NegZ) == 0
                        && IsCellTraversable(nIdx, isArenaUnbounded))
                    {
                        _reachability[nIdx] = FloorReachability.Reachable;
                        _bfsQueue[tail++] = (ushort)nIdx;
                    }
                }

                // -Z
                if (gz - 1 >= 0 && (wall & FloorWallMask.NegZ) == 0)
                {
                    var nIdx = idx - GridSide;
                    if (_reachability[nIdx] == FloorReachability.Unreachable
                        && (_walls[nIdx] & FloorWallMask.PosZ) == 0
                        && IsCellTraversable(nIdx, isArenaUnbounded))
                    {
                        _reachability[nIdx] = FloorReachability.Reachable;
                        _bfsQueue[tail++] = (ushort)nIdx;
                    }
                }
            }
        }

        var minX = float.PositiveInfinity;
        var minZ = float.PositiveInfinity;
        var maxX = float.NegativeInfinity;
        var maxZ = float.NegativeInfinity;
        for (var gz = 0; gz < GridSide; gz++)
        {
            var row = gz * GridSide;
            var cellMinZ = (_anchorCellZ + gz) * CellSizeYalms;
            var cellMaxZ = cellMinZ + CellSizeYalms;
            for (var gx = 0; gx < GridSide; gx++)
            {
                var idx = row + gx;
                if (_reachability[idx] == FloorReachability.Reachable)
                {
                    _reachableCellCount++;
                    var cellMinX = (_anchorCellX + gx) * CellSizeYalms;
                    var cellMaxX = cellMinX + CellSizeYalms;
                    if (cellMinX < minX) minX = cellMinX;
                    if (cellMaxX > maxX) maxX = cellMaxX;
                    if (cellMinZ < minZ) minZ = cellMinZ;
                    if (cellMaxZ > maxZ) maxZ = cellMaxZ;
                }
                else if (_cells[idx] == DynamicFloorCellState.Walkable)
                {
                    _reachability[idx] = FloorReachability.DisconnectedIsland;
                    _disconnectedWalkableCellCount++;
                }
            }
        }

        if (_reachableCellCount > 0)
        {
            _reachableMinXZ = new Vector2(minX, minZ);
            _reachableMaxXZ = new Vector2(maxX, maxZ);
            _hasReachableAabb = true;
        }

        _hasConnectivity = true;
        _hasData = _walkableCellCount > 0 || _blockedCellCount > 0 || hasWalls;

        if (isArenaUnbounded && _reachableCellCount > 0)
        {
            var openFrontier = 0;
            var uHead = 0;
            var uTail = 0;
            for (var gz = 0; gz < GridSide; gz++)
            {
                var row = gz * GridSide;
                for (var gx = 0; gx < GridSide; gx++)
                {
                    var idx = row + gx;
                    if (_reachability[idx] != FloorReachability.Reachable)
                        continue;

                    var wall = _walls[idx];
                    TryEnqueueOpenUnknown(gx + 1, gz, (wall & FloorWallMask.PosX) != 0, FloorWallMask.NegX, ref openFrontier, ref uTail);
                    TryEnqueueOpenUnknown(gx - 1, gz, (wall & FloorWallMask.NegX) != 0, FloorWallMask.PosX, ref openFrontier, ref uTail);
                    TryEnqueueOpenUnknown(gx, gz + 1, (wall & FloorWallMask.PosZ) != 0, FloorWallMask.NegZ, ref openFrontier, ref uTail);
                    TryEnqueueOpenUnknown(gx, gz - 1, (wall & FloorWallMask.NegZ) != 0, FloorWallMask.PosZ, ref openFrontier, ref uTail);
                }
            }

            _openFrontierCellCount = openFrontier;
            _isUnboundedPerimeterClosed = openFrontier == 0 && (_blockedCellCount > 0 || hasWalls);

            while (uHead < uTail)
            {
                var idx = _bfsQueue[uHead++];
                var curDepth = _openUnknownReachable[idx];
                if (curDepth >= MaxOpenUnknownDepth)
                    continue;

                var nextDepth = (byte)(curDepth + 1);
                var gx = idx % GridSide;
                var gz = idx / GridSide;
                var wall = _walls[idx];
                TryExpandOpenUnknown(gx + 1, gz, (wall & FloorWallMask.PosX) != 0, FloorWallMask.NegX, nextDepth, ref uTail);
                TryExpandOpenUnknown(gx - 1, gz, (wall & FloorWallMask.NegX) != 0, FloorWallMask.PosX, nextDepth, ref uTail);
                TryExpandOpenUnknown(gx, gz + 1, (wall & FloorWallMask.PosZ) != 0, FloorWallMask.NegZ, nextDepth, ref uTail);
                TryExpandOpenUnknown(gx, gz - 1, (wall & FloorWallMask.NegZ) != 0, FloorWallMask.PosZ, nextDepth, ref uTail);
            }
        }

        BuildNearestSafeCellLut(isArenaUnbounded);

        var newHash = ComputeTopologyHash();
        if (newHash != _topologyHash)
        {
            _topologyHash = newHash;
            _topologyVersion++;
        }
    }

    private void BuildNearestSafeCellLut(bool isArenaUnbounded)
    {
        Array.Fill(_nearestSafeCell, NoSafeCell);
        var head = 0;
        var tail = 0;
        if (_reachableCellCount > 0)
        {
            for (var gz = 0; gz < GridSide; gz++)
            {
                var row = gz * GridSide;
                for (var gx = 0; gx < GridSide; gx++)
                {
                    var idx = row + gx;
                    if (_reachability[idx] == FloorReachability.Reachable
                        && ContainsPhysicalFloor(GetCellCenter(gx, gz), isArenaUnbounded, 0f))
                    {
                        _nearestSafeCell[idx] = (ushort)idx;
                        _bfsQueue[tail++] = (ushort)idx;
                    }
                }
            }

            while (head < tail)
            {
                var idx = _bfsQueue[head++];
                var src = _nearestSafeCell[idx];
                var gx = idx % GridSide;
                var gz = idx / GridSide;

                if (gx + 1 < GridSide)
                {
                    var nIdx = idx + 1;
                    if (_nearestSafeCell[nIdx] == NoSafeCell)
                    {
                        _nearestSafeCell[nIdx] = src;
                        _bfsQueue[tail++] = (ushort)nIdx;
                    }
                }

                if (gx - 1 >= 0)
                {
                    var nIdx = idx - 1;
                    if (_nearestSafeCell[nIdx] == NoSafeCell)
                    {
                        _nearestSafeCell[nIdx] = src;
                        _bfsQueue[tail++] = (ushort)nIdx;
                    }
                }

                if (gz + 1 < GridSide)
                {
                    var nIdx = idx + GridSide;
                    if (_nearestSafeCell[nIdx] == NoSafeCell)
                    {
                        _nearestSafeCell[nIdx] = src;
                        _bfsQueue[tail++] = (ushort)nIdx;
                    }
                }

                if (gz - 1 >= 0)
                {
                    var nIdx = idx - GridSide;
                    if (_nearestSafeCell[nIdx] == NoSafeCell)
                    {
                        _nearestSafeCell[nIdx] = src;
                        _bfsQueue[tail++] = (ushort)nIdx;
                    }
                }
            }
        }

        _hasNearestSafeLut = tail > 0;
        _nearestSafeLutUnbounded = isArenaUnbounded;
    }

    private void TryEnqueueOpenUnknown(
        int nx,
        int nz,
        bool blockedBySrcWall,
        FloorWallMask revWallBit,
        ref int openFrontier,
        ref int tail)
    {
        if (blockedBySrcWall || (uint)nx >= GridSide || (uint)nz >= GridSide)
            return;

        var nIdx = (nz * GridSide) + nx;
        if (_cells[nIdx] != DynamicFloorCellState.Unknown || (_walls[nIdx] & revWallBit) != 0)
            return;

        openFrontier++;
        if (_openUnknownReachable[nIdx] != 0
            || IsUnboundedUnknownCliffBlocked(nx, nz)
            || IsAdjacentToBlocked8(nx, nz))
            return;

        _openUnknownReachable[nIdx] = 1;
        _bfsQueue[tail++] = (ushort)nIdx;
    }

    private void TryExpandOpenUnknown(
        int nx,
        int nz,
        bool blockedBySrcWall,
        FloorWallMask revWallBit,
        byte depth,
        ref int tail)
    {
        if (blockedBySrcWall || (uint)nx >= GridSide || (uint)nz >= GridSide)
            return;

        var nIdx = (nz * GridSide) + nx;
        if (_openUnknownReachable[nIdx] != 0
            || _cells[nIdx] != DynamicFloorCellState.Unknown
            || (_walls[nIdx] & revWallBit) != 0
            || IsUnboundedUnknownCliffBlocked(nx, nz)
            || IsAdjacentToBlocked8(nx, nz))
        {
            return;
        }

        _openUnknownReachable[nIdx] = depth;
        _bfsQueue[tail++] = (ushort)nIdx;
    }

    private bool IsAdjacentToBlocked8(int gx, int gz)
    {
        if (_blockedCellCount == 0)
            return false;

        var minX = Math.Max(0, gx - 1);
        var maxX = Math.Min(GridSide - 1, gx + 1);
        var minZ = Math.Max(0, gz - 1);
        var maxZ = Math.Min(GridSide - 1, gz + 1);
        for (var nz = minZ; nz <= maxZ; nz++)
        {
            var row = nz * GridSide;
            for (var nx = minX; nx <= maxX; nx++)
            {
                if (nx == gx && nz == gz)
                    continue;
                if (_cells[row + nx] == DynamicFloorCellState.Blocked)
                    return true;
            }
        }
        return false;
    }

    private bool IsUnknownCellAllowedInUnbounded(int gx, int gz)
    {
        var idx = (gz * GridSide) + gx;
        if (_connectivityUnbounded)
        {
            if (_isUnboundedPerimeterClosed || _openUnknownReachable[idx] == 0)
                return false;
        }

        return !IsUnboundedUnknownCliffBlocked(gx, gz);
    }

    private bool IsUnboundedUnknownCliffBlocked(int gx, int gz)
    {
        if (_blockedCellCount == 0)
            return false;

        var bPosX = false;
        var bNegX = false;
        var bPosZ = false;
        var bNegZ = false;
        var hasWalkableNeighbor = false;

        if (gx + 1 < GridSide)
        {
            var s = _cells[(gz * GridSide) + (gx + 1)];
            if (s == DynamicFloorCellState.Blocked) bPosX = true;
            else if (s == DynamicFloorCellState.Walkable) hasWalkableNeighbor = true;
        }
        if (gx - 1 >= 0)
        {
            var s = _cells[(gz * GridSide) + (gx - 1)];
            if (s == DynamicFloorCellState.Blocked) bNegX = true;
            else if (s == DynamicFloorCellState.Walkable) hasWalkableNeighbor = true;
        }
        if (gz + 1 < GridSide)
        {
            var s = _cells[((gz + 1) * GridSide) + gx];
            if (s == DynamicFloorCellState.Blocked) bPosZ = true;
            else if (s == DynamicFloorCellState.Walkable) hasWalkableNeighbor = true;
        }
        if (gz - 1 >= 0)
        {
            var s = _cells[((gz - 1) * GridSide) + gx];
            if (s == DynamicFloorCellState.Blocked) bNegZ = true;
            else if (s == DynamicFloorCellState.Walkable) hasWalkableNeighbor = true;
        }

        // 1. 90° 对角悬崖外角夹缝（如方形台面四角，X/Z 两正交方向各邻接一格 Blocked）：严禁视作可走。
        if ((bPosX || bNegX) && (bPosZ || bNegZ))
            return true;

        // 2. 位于 Blocked 悬崖边沿背面且无任何相邻 Walkable 格的 Unknown 虚空：拒绝当作开放前沿。
        if ((bPosX || bNegX || bPosZ || bNegZ) && !hasWalkableNeighbor)
            return true;

        return false;
    }

    private bool IsCellTraversable(int idx, bool isArenaUnbounded) =>
        isArenaUnbounded
            ? _cells[idx] == DynamicFloorCellState.Walkable
            : _cells[idx] != DynamicFloorCellState.Blocked;

    private bool TryFindSeedCell(Vector2 playerXZ, bool isArenaUnbounded, out int seedGx, out int seedGz)
    {
        seedGx = 0;
        seedGz = 0;
        if (!float.IsFinite(playerXZ.X) || !float.IsFinite(playerXZ.Y))
            return false;

        var px = (int)MathF.Floor(playerXZ.X / CellSizeYalms) - _anchorCellX;
        var pz = (int)MathF.Floor(playerXZ.Y / CellSizeYalms) - _anchorCellZ;
        if ((uint)px < GridSide && (uint)pz < GridSide && IsCellTraversable((pz * GridSide) + px, isArenaUnbounded))
        {
            seedGx = px;
            seedGz = pz;
            return true;
        }

        if (px < -1 || px > GridSide || pz < -1 || pz > GridSide)
        {
            if (isArenaUnbounded)
                return false;

            // 有界场地被击退至 60y 网格外时（如 T1200 转场角落），夹回最近边界格或搜索最近可行走格作为连通性种子。
            var clampedX = Math.Clamp(px, 0, GridSide - 1);
            var clampedZ = Math.Clamp(pz, 0, GridSide - 1);
            if (IsCellTraversable((clampedZ * GridSide) + clampedX, isArenaUnbounded))
            {
                seedGx = clampedX;
                seedGz = clampedZ;
                return true;
            }
            px = clampedX;
            pz = clampedZ;
        }

        var bestDistSq = float.PositiveInfinity;
        var found = false;
        var z0 = Math.Max(0, pz - 1);
        var z1 = Math.Min(GridSide - 1, pz + 1);
        var x0 = Math.Max(0, px - 1);
        var x1 = Math.Min(GridSide - 1, px + 1);
        for (var gz = z0; gz <= z1; gz++)
        {
            var row = gz * GridSide;
            for (var gx = x0; gx <= x1; gx++)
            {
                if (!IsCellTraversable(row + gx, isArenaUnbounded))
                    continue;
                var dSq = Vector2.DistanceSquared(playerXZ, GetCellCenter(gx, gz));
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    seedGx = gx;
                    seedGz = gz;
                    found = true;
                }
            }
        }
        if (found || isArenaUnbounded)
            return found;

        // 网格外缘全 Blocked 时，全表回退查找距玩家最近的可通行格作为种子（仅在玩家出界且邻域无种子时触发，零堆分配）。
        for (var gz = 0; gz < GridSide; gz++)
        {
            var row = gz * GridSide;
            for (var gx = 0; gx < GridSide; gx++)
            {
                if (!IsCellTraversable(row + gx, isArenaUnbounded))
                    continue;
                var dSq = Vector2.DistanceSquared(playerXZ, GetCellCenter(gx, gz));
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    seedGx = gx;
                    seedGz = gz;
                    found = true;
                }
            }
        }
        return found;
    }
}
