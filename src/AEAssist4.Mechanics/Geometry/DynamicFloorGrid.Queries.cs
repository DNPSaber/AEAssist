using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>动态地面拓扑网格的物理地面/边缘净空查询、DDA 线段校验与最近可行走点夹紧。</summary>
public sealed partial class DynamicFloorGrid
{
    /// <summary>
    /// 校验指定位置是否存在安全物理地面并满足精确 AABB 边缘净空（默认 0.45y，严禁粗暴整格膨胀抹平窄桥）。
    /// </summary>
    public bool ContainsPhysicalFloor(Vector2 point, bool isArenaUnbounded, float extraMargin = 0f) =>
        ContainsPhysicalFloorCore(point, isArenaUnbounded, extraMargin, allowUnknownInUnbounded: true);

    /// <summary>
    /// 严格校验指定位置是否为已证实可行走的物理地面（无界模式下拒绝未采样 <see cref="DynamicFloorCellState.Unknown"/> 格，供地面滑步/冲刺防盲冲虚空）。
    /// </summary>
    public bool ContainsConfirmedPhysicalFloor(Vector2 point, bool isArenaUnbounded, float extraMargin = 0f) =>
        ContainsPhysicalFloorCore(point, isArenaUnbounded, extraMargin, allowUnknownInUnbounded: false);

    private bool ContainsPhysicalFloorCore(Vector2 point, bool isArenaUnbounded, float extraMargin, bool allowUnknownInUnbounded)
    {
        if (!_hasAnchor || !float.IsFinite(point.X) || !float.IsFinite(point.Y))
            return !isArenaUnbounded;

        if (!TryWorldToCell(point, out var gx, out var gz))
            return !isArenaUnbounded;

        var ownState = _cells[(gz * GridSide) + gx];
        if (ownState == DynamicFloorCellState.Blocked)
            return false;
        if (isArenaUnbounded && ownState == DynamicFloorCellState.Unknown)
        {
            if (!allowUnknownInUnbounded || !IsUnknownCellAllowedInUnbounded(gx, gz))
                return false;
        }

        // 无界模式下：开放前沿上的未探索 Unknown 格放行渐进探索；
        // 但一旦周边已闭合、或位于阻断悬崖背面/两正交阻断格夹角，则视作虚空障碍参与精确 AABB 边缘净空校验。
        var inset = MathF.Max(DefaultPlayerEdgeInsetYalms, extraMargin);
        var insetSq = inset * inset;
        var rad = Math.Clamp((int)MathF.Ceiling(inset / CellSizeYalms), 1, 4);
        var minNx = gx - rad;
        var maxNx = gx + rad;
        var minNz = gz - rad;
        var maxNz = gz + rad;

        for (var nz = minNz; nz <= maxNz; nz++)
        {
            var cellMinZ = (_anchorCellZ + nz) * CellSizeYalms;
            var cellMaxZ = cellMinZ + CellSizeYalms;
            var dz = point.Y < cellMinZ ? cellMinZ - point.Y : (point.Y > cellMaxZ ? point.Y - cellMaxZ : 0f);
            var dzSq = dz * dz;
            if (dzSq >= insetSq)
                continue;

            for (var nx = minNx; nx <= maxNx; nx++)
            {
                if (nx == gx && nz == gz)
                    continue;

                bool isObstacle;
                if ((uint)nx >= GridSide || (uint)nz >= GridSide)
                {
                    if (!isArenaUnbounded)
                        continue;
                    isObstacle = true;
                }
                else
                {
                    var nState = _cells[(nz * GridSide) + nx];
                    isObstacle = nState == DynamicFloorCellState.Blocked
                        || (isArenaUnbounded && nState == DynamicFloorCellState.Unknown && !IsUnknownCellAllowedInUnbounded(nx, nz));
                }

                if (!isObstacle)
                    continue;

                var cellMinX = (_anchorCellX + nx) * CellSizeYalms;
                var cellMaxX = cellMinX + CellSizeYalms;
                var dx = point.X < cellMinX ? cellMinX - point.X : (point.X > cellMaxX ? point.X - cellMaxX : 0f);
                if ((dx * dx) + dzSq < insetSq)
                    return false;
            }
        }

        return true;
    }

    /// <summary>校验指定位置同时满足物理地面净空与（若已计算）步行 BFS 连通可达。</summary>
    public bool ContainsReachableWalkable(Vector2 point, bool isArenaUnbounded, float extraMargin = 0f)
    {
        if (!ContainsPhysicalFloor(point, isArenaUnbounded, extraMargin))
            return false;

        if (_hasConnectivity && TryWorldToCell(point, out var gx, out var gz))
        {
            var idx = (gz * GridSide) + gx;
            if (isArenaUnbounded && _cells[idx] == DynamicFloorCellState.Unknown)
                return IsUnknownCellAllowedInUnbounded(gx, gz);
            return _reachability[idx] == FloorReachability.Reachable;
        }

        return true;
    }

    /// <summary>严格校验指定位置同时满足已证实物理地面净空与（若已计算）步行 BFS 连通可达（单次 3×3 扫描）。</summary>
    public bool ContainsConfirmedReachableWalkable(Vector2 point, bool isArenaUnbounded, float extraMargin = 0f)
    {
        if (!ContainsPhysicalFloorCore(point, isArenaUnbounded, extraMargin, allowUnknownInUnbounded: false))
            return false;

        if (_hasConnectivity && TryWorldToCell(point, out var gx, out var gz))
            return _reachability[(gz * GridSide) + gx] == FloorReachability.Reachable;

        return true;
    }

    /// <summary>使用网格 DDA 校验线段是否未穿过任何已记录的互逆空气墙边（<see cref="FloorWallMask"/>）。</summary>
    public bool IsSegmentClearOfWalls(Vector2 startXZ, Vector2 endXZ)
    {
        if (!_hasAnchor || !_hasData)
            return true;
        if (!TryWorldToCell(startXZ, out var x0, out var z0) || !TryWorldToCell(endXZ, out var x1, out var z1))
            return true;
        if (x0 == x1 && z0 == z1)
            return true;

        var dx = endXZ.X - startXZ.X;
        var dz = endXZ.Y - startXZ.Y;
        var stepX = dx > 0f ? 1 : (dx < 0f ? -1 : 0);
        var stepZ = dz > 0f ? 1 : (dz < 0f ? -1 : 0);
        var absDx = MathF.Abs(dx);
        var absDz = MathF.Abs(dz);
        var tDeltaX = stepX != 0 ? CellSizeYalms / absDx : float.PositiveInfinity;
        var tDeltaZ = stepZ != 0 ? CellSizeYalms / absDz : float.PositiveInfinity;

        var minXWorld = (_anchorCellX + x0) * CellSizeYalms;
        var minZWorld = (_anchorCellZ + z0) * CellSizeYalms;
        var nextBorderX = stepX > 0 ? minXWorld + CellSizeYalms : minXWorld;
        var nextBorderZ = stepZ > 0 ? minZWorld + CellSizeYalms : minZWorld;
        var tMaxX = stepX != 0 ? MathF.Abs(nextBorderX - startXZ.X) / absDx : float.PositiveInfinity;
        var tMaxZ = stepZ != 0 ? MathF.Abs(nextBorderZ - startXZ.Y) / absDz : float.PositiveInfinity;

        var cx = x0;
        var cz = z0;
        var maxSteps = GridSide * 3;
        for (var s = 0; s < maxSteps && (cx != x1 || cz != z1); s++)
        {
            var curIdx = (cz * GridSide) + cx;
            var curWalls = _walls[curIdx];
            var canStepX = cx != x1 && stepX != 0;
            var canStepZ = cz != z1 && stepZ != 0;
            if (canStepX && (!canStepZ || tMaxX < tMaxZ))
            {
                var wallBit = stepX > 0 ? FloorWallMask.PosX : FloorWallMask.NegX;
                var revBit = stepX > 0 ? FloorWallMask.NegX : FloorWallMask.PosX;
                var nx = cx + stepX;
                if ((curWalls & wallBit) != 0)
                    return false;
                if ((uint)nx < GridSide && (_walls[(cz * GridSide) + nx] & revBit) != 0)
                    return false;
                cx = nx;
                tMaxX += tDeltaX;
            }
            else if (canStepZ)
            {
                var wallBit = stepZ > 0 ? FloorWallMask.PosZ : FloorWallMask.NegZ;
                var revBit = stepZ > 0 ? FloorWallMask.NegZ : FloorWallMask.PosZ;
                var nz = cz + stepZ;
                if ((curWalls & wallBit) != 0)
                    return false;
                if ((uint)nz < GridSide && (_walls[(nz * GridSide) + cx] & revBit) != 0)
                    return false;
                cz = nz;
                tMaxZ += tDeltaZ;
            }
            else
            {
                break;
            }

            if ((uint)cx >= GridSide || (uint)cz >= GridSide)
                break;
        }

        return true;
    }

    /// <summary>
    /// 使用网格 DDA 校验线段是否未穿过互逆空气墙、已知阻断格（Blocked）、90° 对角悬崖角缝或无界封闭/阻断区外虚空。
    /// </summary>
    public bool IsSegmentClearOfTerrain(
        Vector2 startXZ,
        Vector2 endXZ,
        bool isArenaUnbounded,
        bool allowExitStartBlocked = false) =>
        IsSegmentClearOfTerrainCore(startXZ, endXZ, isArenaUnbounded, allowExitStartBlocked, confirmedExit: false);

    /// <summary>无界走廊脱困时只允许起点格受阻，出格和穿角均须经过已确认的可走地面。</summary>
    public bool CanExitToConfirmedFloor(Vector2 startXZ, Vector2 endXZ) =>
        _hasData && TryWorldToCell(startXZ, out var x, out var z) && TryWorldToCell(endXZ, out _, out _)
        && GetCellState(x, z) != DynamicFloorCellState.Unknown
        && IsSegmentClearOfTerrainCore(startXZ, endXZ, isArenaUnbounded: true,
            allowExitStartBlocked: true, confirmedExit: true);

    private bool IsSegmentClearOfTerrainCore(
        Vector2 startXZ, Vector2 endXZ, bool isArenaUnbounded, bool allowExitStartBlocked, bool confirmedExit)
    {
        if (!_hasAnchor || !_hasData)
            return true;
        if (!float.IsFinite(startXZ.X) || !float.IsFinite(startXZ.Y)
            || !float.IsFinite(endXZ.X) || !float.IsFinite(endXZ.Y))
        {
            return false;
        }

        var gridMinX = _anchorCellX * CellSizeYalms;
        var gridMinZ = _anchorCellZ * CellSizeYalms;
        var gridMaxX = gridMinX + GridExtentYalms;
        var gridMaxZ = gridMinZ + GridExtentYalms;

        if (isArenaUnbounded
            && (endXZ.X < gridMinX || endXZ.X >= gridMaxX || endXZ.Y < gridMinZ || endXZ.Y >= gridMaxZ))
        {
            return false;
        }

        var dx = endXZ.X - startXZ.X;
        var dz = endXZ.Y - startXZ.Y;
        var tMin = 0f;
        var tMax = 1f;
        if (!ClipSlab(startXZ.X, dx, gridMinX, gridMaxX, ref tMin, ref tMax)
            || !ClipSlab(startXZ.Y, dz, gridMinZ, gridMaxZ, ref tMin, ref tMax))
        {
            return !isArenaUnbounded;
        }

        const float maxEps = 1e-4f;
        var clippedStart = tMin > 0f
            ? new Vector2(
                Math.Clamp(startXZ.X + (dx * tMin), gridMinX, gridMaxX - maxEps),
                Math.Clamp(startXZ.Y + (dz * tMin), gridMinZ, gridMaxZ - maxEps))
            : new Vector2(
                Math.Clamp(startXZ.X, gridMinX, gridMaxX - maxEps),
                Math.Clamp(startXZ.Y, gridMinZ, gridMaxZ - maxEps));
        var clippedEnd = tMax < 1f
            ? new Vector2(
                Math.Clamp(startXZ.X + (dx * tMax), gridMinX, gridMaxX - maxEps),
                Math.Clamp(startXZ.Y + (dz * tMax), gridMinZ, gridMaxZ - maxEps))
            : new Vector2(
                Math.Clamp(endXZ.X, gridMinX, gridMaxX - maxEps),
                Math.Clamp(endXZ.Y, gridMinZ, gridMaxZ - maxEps));

        if (!TryWorldToCell(clippedStart, out var x0, out var z0)
            || !TryWorldToCell(clippedEnd, out var x1, out var z1))
        {
            return !isArenaUnbounded;
        }

        var startImpassable = IsTerrainCellImpassable(x0, z0, isArenaUnbounded);
        if (startImpassable && !allowExitStartBlocked)
            return false;
        // 严格模式从第一次跨边开始检查，普通脱困仍允许离开连续阻断区。
        var leftStartBlocked = confirmedExit || !allowExitStartBlocked || !startImpassable;

        if (x0 == x1 && z0 == z1)
            return !IsTerrainCellImpassable(x1, z1, isArenaUnbounded);

        var segDx = clippedEnd.X - clippedStart.X;
        var segDz = clippedEnd.Y - clippedStart.Y;
        var stepX = segDx > 0f ? 1 : (segDx < 0f ? -1 : 0);
        var stepZ = segDz > 0f ? 1 : (segDz < 0f ? -1 : 0);
        var absDx = MathF.Abs(segDx);
        var absDz = MathF.Abs(segDz);
        var tDeltaX = stepX != 0 ? CellSizeYalms / absDx : float.PositiveInfinity;
        var tDeltaZ = stepZ != 0 ? CellSizeYalms / absDz : float.PositiveInfinity;

        var minXWorld = (_anchorCellX + x0) * CellSizeYalms;
        var minZWorld = (_anchorCellZ + z0) * CellSizeYalms;
        var nextBorderX = stepX > 0 ? minXWorld + CellSizeYalms : minXWorld;
        var nextBorderZ = stepZ > 0 ? minZWorld + CellSizeYalms : minZWorld;
        var tMaxX = stepX != 0 ? MathF.Abs(nextBorderX - clippedStart.X) / absDx : float.PositiveInfinity;
        var tMaxZ = stepZ != 0 ? MathF.Abs(nextBorderZ - clippedStart.Y) / absDz : float.PositiveInfinity;

        var cx = x0;
        var cz = z0;
        var maxSteps = GridSide * 3;
        for (var s = 0; s < maxSteps && (cx != x1 || cz != z1); s++)
        {
            var curIdx = (cz * GridSide) + cx;
            var curWalls = _walls[curIdx];
            var canStepX = cx != x1 && stepX != 0;
            var canStepZ = cz != z1 && stepZ != 0;
            var tieCorner = canStepX && canStepZ
                && float.IsFinite(tMaxX) && float.IsFinite(tMaxZ)
                && MathF.Abs(tMaxX - tMaxZ) <= 1e-4f;

            if (tieCorner)
            {
                var nx = cx + stepX;
                var nz = cz + stepZ;
                var wallBitX = stepX > 0 ? FloorWallMask.PosX : FloorWallMask.NegX;
                var revBitX = stepX > 0 ? FloorWallMask.NegX : FloorWallMask.PosX;
                var wallBitZ = stepZ > 0 ? FloorWallMask.PosZ : FloorWallMask.NegZ;
                var revBitZ = stepZ > 0 ? FloorWallMask.NegZ : FloorWallMask.PosZ;

                if ((curWalls & wallBitX) != 0 || (curWalls & wallBitZ) != 0)
                    return false;
                if ((uint)nx >= GridSide || (uint)nz >= GridSide)
                    return !isArenaUnbounded;

                var xOrthIdx = (cz * GridSide) + nx;
                var zOrthIdx = (nz * GridSide) + cx;
                var diagIdx = (nz * GridSide) + nx;
                if ((_walls[xOrthIdx] & revBitX) != 0
                    || (_walls[zOrthIdx] & revBitZ) != 0
                    || (_walls[xOrthIdx] & wallBitZ) != 0
                    || (_walls[diagIdx] & revBitZ) != 0
                    || (_walls[zOrthIdx] & wallBitX) != 0
                    || (_walls[diagIdx] & revBitX) != 0)
                {
                    return false;
                }

                // 严格禁止从已踏入可行走面后穿过两正交阻断格或悬崖角挤缝。
                if (leftStartBlocked
                    && (IsTerrainCellImpassable(nx, cz, isArenaUnbounded, confirmedExit)
                        || IsTerrainCellImpassable(cx, nz, isArenaUnbounded, confirmedExit)))
                {
                    return false;
                }

                cx = nx;
                cz = nz;
                tMaxX += tDeltaX;
                tMaxZ += tDeltaZ;
            }
            else if (canStepX && (!canStepZ || tMaxX < tMaxZ))
            {
                var wallBit = stepX > 0 ? FloorWallMask.PosX : FloorWallMask.NegX;
                var revBit = stepX > 0 ? FloorWallMask.NegX : FloorWallMask.PosX;
                var nx = cx + stepX;
                if ((curWalls & wallBit) != 0)
                    return false;
                if ((uint)nx >= GridSide)
                    return !isArenaUnbounded;
                if ((_walls[(cz * GridSide) + nx] & revBit) != 0)
                    return false;
                cx = nx;
                tMaxX += tDeltaX;
            }
            else if (canStepZ)
            {
                var wallBit = stepZ > 0 ? FloorWallMask.PosZ : FloorWallMask.NegZ;
                var revBit = stepZ > 0 ? FloorWallMask.NegZ : FloorWallMask.PosZ;
                var nz = cz + stepZ;
                if ((curWalls & wallBit) != 0)
                    return false;
                if ((uint)nz >= GridSide)
                    return !isArenaUnbounded;
                if ((_walls[(nz * GridSide) + cx] & revBit) != 0)
                    return false;
                cz = nz;
                tMaxZ += tDeltaZ;
            }
            else
            {
                break;
            }

            if (IsTerrainCellImpassable(cx, cz, isArenaUnbounded, confirmedExit))
            {
                if (leftStartBlocked)
                    return false;
            }
            else
            {
                leftStartBlocked = true;
            }
        }

        return !IsTerrainCellImpassable(x1, z1, isArenaUnbounded);
    }

    private bool IsTerrainCellImpassable(int gx, int gz, bool isArenaUnbounded, bool requireKnown = false)
    {
        var idx = (gz * GridSide) + gx;
        var state = _cells[idx];
        if (state == DynamicFloorCellState.Blocked)
            return true;

        if (isArenaUnbounded)
        {
            if (state == DynamicFloorCellState.Unknown)
                return requireKnown || !IsUnknownCellAllowedInUnbounded(gx, gz);
            if (_hasConnectivity && _reachability[idx] != FloorReachability.Reachable)
                return true;
        }
        else if (_hasConnectivity && _reachability[idx] != FloorReachability.Reachable)
        {
            return true;
        }

        return false;
    }

    private static bool ClipSlab(float origin, float delta, float min, float max, ref float tMin, ref float tMax)
    {
        if (MathF.Abs(delta) <= 1e-7f)
            return origin >= min && origin <= max;

        var inv = 1f / delta;
        var t1 = (min - origin) * inv;
        var t2 = (max - origin) * inv;
        if (t1 > t2)
            (t1, t2) = (t2, t1);
        if (t1 > tMin) tMin = t1;
        if (t2 < tMax) tMax = t2;
        return tMin <= tMax;
    }

    /// <summary>乐观判断粗格圆域是否与可达可行走区域相交（供 SIPP 粗网格构建）。</summary>
    public bool CellIntersectsReachableWalkable(Vector2 cellCenter, float cellRadius, bool isArenaUnbounded)
    {
        if (!_hasAnchor)
            return !isArenaUnbounded;

        var r = MathF.Max(0f, cellRadius);
        var rSq = r * r;
        var rawGx0 = (int)MathF.Floor((cellCenter.X - r) / CellSizeYalms) - _anchorCellX;
        var rawGx1 = (int)MathF.Floor((cellCenter.X + r) / CellSizeYalms) - _anchorCellX;
        var rawGz0 = (int)MathF.Floor((cellCenter.Y - r) / CellSizeYalms) - _anchorCellZ;
        var rawGz1 = (int)MathF.Floor((cellCenter.Y + r) / CellSizeYalms) - _anchorCellZ;

        if (rawGx1 < 0 || rawGx0 >= GridSide || rawGz1 < 0 || rawGz0 >= GridSide)
            return !isArenaUnbounded;

        if (!isArenaUnbounded && (rawGx0 < 0 || rawGx1 >= GridSide || rawGz0 < 0 || rawGz1 >= GridSide))
            return true;

        var gx0 = Math.Max(0, rawGx0);
        var gx1 = Math.Min(GridSide - 1, rawGx1);
        var gz0 = Math.Max(0, rawGz0);
        var gz1 = Math.Min(GridSide - 1, rawGz1);

        for (var gz = gz0; gz <= gz1; gz++)
        {
            var row = gz * GridSide;
            var minZ = (_anchorCellZ + gz) * CellSizeYalms;
            var maxZ = minZ + CellSizeYalms;
            var dz = cellCenter.Y < minZ ? minZ - cellCenter.Y : (cellCenter.Y > maxZ ? cellCenter.Y - maxZ : 0f);
            var dzSq = dz * dz;
            if (dzSq > rSq)
                continue;

            for (var gx = gx0; gx <= gx1; gx++)
            {
                var idx = row + gx;
                bool candidate;
                if (_hasConnectivity)
                {
                    candidate = _reachability[idx] == FloorReachability.Reachable
                        || (isArenaUnbounded
                            && _cells[idx] == DynamicFloorCellState.Unknown
                            && IsUnknownCellAllowedInUnbounded(gx, gz));
                }
                else if (isArenaUnbounded)
                {
                    candidate = _cells[idx] == DynamicFloorCellState.Walkable
                        || (_cells[idx] == DynamicFloorCellState.Unknown
                            && !IsUnboundedUnknownCliffBlocked(gx, gz));
                }
                else
                {
                    candidate = _cells[idx] != DynamicFloorCellState.Blocked;
                }
                if (!candidate)
                    continue;

                var minX = (_anchorCellX + gx) * CellSizeYalms;
                var maxX = minX + CellSizeYalms;
                var dx = cellCenter.X < minX ? minX - cellCenter.X : (cellCenter.X > maxX ? cellCenter.X - maxX : 0f);
                if ((dx * dx) + dzSq <= rSq)
                    return true;
            }
        }

        return false;
    }

    /// <summary>寻找离目标点最近、同时满足可达可行走净空与场地边界约束的格心。</summary>
    public Vector2 ClampReachableWalkable(Vector2 point, in ArenaBounds arena, float extraMargin = 0f)
    {
        var noSecondary = ArenaBounds.CreateUnbounded();
        return ClampReachableWalkable(point, in arena, in noSecondary, extraMargin);
    }

    /// <summary>寻找离目标点最近、同时满足可达可行走净空与主/辅场地边界交集约束的格心。</summary>
    public Vector2 ClampReachableWalkable(
        Vector2 point,
        in ArenaBounds arena,
        in ArenaBounds secondaryBounds,
        float extraMargin = 0f)
    {
        var isUnbounded = arena.IsUnbounded && secondaryBounds.IsUnbounded;
        if (!_hasAnchor)
        {
            var fallback = !arena.IsUnbounded ? arena.ClampInside(point, applyPlayerInset: true, extraMargin: extraMargin) : point;
            if (!secondaryBounds.IsUnbounded)
                fallback = secondaryBounds.ClampInside(fallback, applyPlayerInset: true, extraMargin: extraMargin);
            return fallback;
        }

        if (ContainsReachableWalkable(point, isUnbounded, extraMargin)
            && (arena.IsUnbounded || arena.ContainsPlayer(point, extraMargin))
            && (secondaryBounds.IsUnbounded || secondaryBounds.ContainsPlayer(point, extraMargin)))
        {
            return point;
        }

        if (_hasConnectivity && _reachableCellCount == 0)
        {
            var fallback = !arena.IsUnbounded ? arena.ClampInside(point, applyPlayerInset: true, extraMargin: extraMargin) : point;
            if (!secondaryBounds.IsUnbounded)
                fallback = secondaryBounds.ClampInside(fallback, applyPlayerInset: true, extraMargin: extraMargin);
            return fallback;
        }

        if (!float.IsFinite(point.X) || !float.IsFinite(point.Y))
        {
            var fallback = !arena.IsUnbounded ? arena.ClampInside(point, applyPlayerInset: true, extraMargin: extraMargin) : point;
            if (!secondaryBounds.IsUnbounded)
                fallback = secondaryBounds.ClampInside(fallback, applyPlayerInset: true, extraMargin: extraMargin);
            return fallback;
        }

        var minX = _anchorCellX * CellSizeYalms;
        var minZ = _anchorCellZ * CellSizeYalms;
        var maxX = minX + GridExtentYalms;
        var maxZ = minZ + GridExtentYalms;
        var rawGx = (int)MathF.Floor((point.X - minX) / CellSizeYalms);
        var rawGz = (int)MathF.Floor((point.Y - minZ) / CellSizeYalms);
        var cgx = Math.Clamp(rawGx, 0, GridSide - 1);
        var cgz = Math.Clamp(rawGz, 0, GridSide - 1);

        var best = point;
        var bestDistSq = float.PositiveInfinity;
        if (_hasConnectivity && _hasNearestSafeLut && extraMargin <= 1e-4f && _nearestSafeLutUnbounded == isUnbounded)
        {
            var lutIdx = _nearestSafeCell[(cgz * GridSide) + cgx];
            if (lutIdx != NoSafeCell)
            {
                var lutCenter = GetCellCenter(lutIdx % GridSide, lutIdx / GridSide);
                if ((arena.IsUnbounded || arena.ContainsPlayer(lutCenter, extraMargin))
                    && (secondaryBounds.IsUnbounded || secondaryBounds.ContainsPlayer(lutCenter, extraMargin)))
                {
                    best = lutCenter;
                    bestDistSq = Vector2.DistanceSquared(point, lutCenter);
                }
            }
        }

        var baseDx = point.X < minX ? minX - point.X : (point.X > maxX ? point.X - maxX : 0f);
        var baseDz = point.Y < minZ ? minZ - point.Y : (point.Y > maxZ ? point.Y - maxZ : 0f);
        var maxRadius = Math.Max(
            Math.Max(cgx, GridSide - 1 - cgx),
            Math.Max(cgz, GridSide - 1 - cgz));

        for (var r = 0; r <= maxRadius; r++)
        {
            if (r > 0)
            {
                var rMin = MathF.Max(0f, (r - 1) * CellSizeYalms);
                var dxMin = baseDx + rMin;
                var dzMin = baseDz + rMin;
                var lbX = (dxMin * dxMin) + (baseDz * baseDz);
                var lbZ = (baseDx * baseDx) + (dzMin * dzMin);
                if (MathF.Min(lbX, lbZ) >= bestDistSq)
                    break;
            }

            if (r == 0)
            {
                TryUpdateClampCandidate(cgx, cgz, point, in arena, in secondaryBounds, isUnbounded, extraMargin, ref best, ref bestDistSq);
                continue;
            }

            var x0 = cgx - r;
            var x1 = cgx + r;
            var z0 = cgz - r;
            var z1 = cgz + r;
            var clampedX0 = Math.Max(0, x0);
            var clampedX1 = Math.Min(GridSide - 1, x1);

            if (z0 >= 0)
            {
                for (var gx = clampedX0; gx <= clampedX1; gx++)
                    TryUpdateClampCandidate(gx, z0, point, in arena, in secondaryBounds, isUnbounded, extraMargin, ref best, ref bestDistSq);
            }

            if (z1 < GridSide)
            {
                for (var gx = clampedX0; gx <= clampedX1; gx++)
                    TryUpdateClampCandidate(gx, z1, point, in arena, in secondaryBounds, isUnbounded, extraMargin, ref best, ref bestDistSq);
            }

            var innerZ0 = Math.Max(0, z0 + 1);
            var innerZ1 = Math.Min(GridSide - 1, z1 - 1);
            if (x0 >= 0)
            {
                for (var gz = innerZ0; gz <= innerZ1; gz++)
                    TryUpdateClampCandidate(x0, gz, point, in arena, in secondaryBounds, isUnbounded, extraMargin, ref best, ref bestDistSq);
            }

            if (x1 < GridSide)
            {
                for (var gz = innerZ0; gz <= innerZ1; gz++)
                    TryUpdateClampCandidate(x1, gz, point, in arena, in secondaryBounds, isUnbounded, extraMargin, ref best, ref bestDistSq);
            }
        }

        if (float.IsFinite(bestDistSq))
            return best;

        var finalFallback = !arena.IsUnbounded ? arena.ClampInside(point, applyPlayerInset: true, extraMargin: extraMargin) : point;
        if (!secondaryBounds.IsUnbounded)
            finalFallback = secondaryBounds.ClampInside(finalFallback, applyPlayerInset: true, extraMargin: extraMargin);
        return finalFallback;
    }

    private void TryUpdateClampCandidate(
        int gx,
        int gz,
        Vector2 point,
        in ArenaBounds arena,
        in ArenaBounds secondaryBounds,
        bool isUnbounded,
        float extraMargin,
        ref Vector2 best,
        ref float bestDistSq)
    {
        var idx = (gz * GridSide) + gx;
        if (_hasConnectivity)
        {
            if (_reachability[idx] != FloorReachability.Reachable)
                return;
        }
        else if (isUnbounded)
        {
            if (_cells[idx] != DynamicFloorCellState.Walkable)
                return;
        }
        else if (_cells[idx] == DynamicFloorCellState.Blocked)
        {
            return;
        }

        var center = GetCellCenter(gx, gz);
        var dSq = Vector2.DistanceSquared(point, center);
        if (dSq >= bestDistSq)
            return;
        if (!arena.IsUnbounded && !arena.ContainsPlayer(center, extraMargin))
            return;
        if (!secondaryBounds.IsUnbounded && !secondaryBounds.ContainsPlayer(center, extraMargin))
            return;
        if (!ContainsPhysicalFloor(center, isUnbounded, extraMargin))
            return;

        bestDistSq = dSq;
        best = center;
    }

    /// <summary>获取紧凑可达区域世界包围盒。</summary>
    public bool TryGetReachableAabb(out Vector2 min, out Vector2 max)
    {
        if (_hasReachableAabb && _reachableCellCount > 0)
        {
            min = _reachableMinXZ;
            max = _reachableMaxXZ;
            return true;
        }

        min = Vector2.Zero;
        max = Vector2.Zero;
        return false;
    }
}
