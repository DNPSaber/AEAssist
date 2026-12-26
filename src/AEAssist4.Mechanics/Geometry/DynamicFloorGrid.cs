using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>动态地面可行走网格的单格物理状态。</summary>
public enum DynamicFloorCellState : byte
{
    /// <summary>尚未扫描采样。</summary>
    Unknown = 0,
    /// <summary>已证实存在可行走物理地面。</summary>
    Walkable = 1,
    /// <summary>已证实为空洞、悬崖或不可通行障碍。</summary>
    Blocked = 2
}

/// <summary>基于玩家位置 4-邻域 BFS 的地面拓扑可达性分类。</summary>
public enum FloorReachability : byte
{
    /// <summary>不可通行或未到达。</summary>
    Unreachable = 0,
    /// <summary>存在物理地面但与玩家所在区域断开（孤岛）。</summary>
    DisconnectedIsland = 1,
    /// <summary>可通过纯步行（不穿过障碍与空气墙）从玩家当前位置到达。</summary>
    Reachable = 2
}

/// <summary>网格单元四向边空气墙/栅栏阻断位掩码。</summary>
[Flags]
public enum FloorWallMask : byte
{
    /// <summary>无阻断。</summary>
    None = 0,
    /// <summary>+X 方向边阻断。</summary>
    PosX = 1 << 0,
    /// <summary>-X 方向边阻断。</summary>
    NegX = 1 << 1,
    /// <summary>+Z 方向边阻断。</summary>
    PosZ = 1 << 2,
    /// <summary>-Z 方向边阻断。</summary>
    NegZ = 1 << 3
}

/// <summary>
/// 60y × 60y（48 × 48 × 1.25y）动态地面物理拓扑网格：
/// 支持锚点平移复用、互逆空气墙边掩码、4-邻域 BFS 连通性、精确 AABB 边缘净空与确定性拓扑指纹（单线程零堆分配）。
/// </summary>
public sealed class DynamicFloorGrid
{
    /// <summary>网格每边格数。</summary>
    public const int GridSide = 48;
    /// <summary>网格总格数（2304）。</summary>
    public const int CellCount = GridSide * GridSide;
    /// <summary>单格边长（雅尔姆）。</summary>
    public const float CellSizeYalms = 1.25f;
    /// <summary>网格覆盖总边长（雅尔姆，60y）。</summary>
    public const float GridExtentYalms = GridSide * CellSizeYalms;
    /// <summary>玩家与悬崖/阻断格 AABB 的默认精确净空距离（雅尔姆）。</summary>
    public const float DefaultPlayerEdgeInsetYalms = 0.45f;
    /// <summary>触发整张网格失效重置的垂直高度变化阈值（雅尔姆）。</summary>
    public const float FloorElevationResetThresholdYalms = 2.0f;

    private const ushort NoSafeCell = ushort.MaxValue;

    private readonly DynamicFloorCellState[] _cells = new DynamicFloorCellState[CellCount];
    private readonly FloorReachability[] _reachability = new FloorReachability[CellCount];
    private readonly FloorWallMask[] _walls = new FloorWallMask[CellCount];
    private readonly float[] _floorY = new float[CellCount];
    private readonly ushort[] _bfsQueue = new ushort[CellCount];
    private readonly ushort[] _nearestSafeCell = new ushort[CellCount];
    private readonly byte[] _openUnknownReachable = new byte[CellCount];

    private int _anchorCellX;
    private int _anchorCellZ;
    private float _anchorElevationY;
    private bool _hasAnchor;
    private bool _hasData;
    private bool _hasConnectivity;
    private bool _connectivityUnbounded;
    private bool _hasNearestSafeLut;
    private bool _nearestSafeLutUnbounded;
    private bool _hasCompletedInitialScan;
    private int _walkableCellCount;
    private int _blockedCellCount;
    private int _reachableCellCount;
    private int _disconnectedWalkableCellCount;
    private int _openFrontierCellCount;
    private bool _isUnboundedPerimeterClosed;
    private Vector2 _reachableMinXZ;
    private Vector2 _reachableMaxXZ;
    private bool _hasReachableAabb;
    private ulong _topologyHash;
    private uint _topologyVersion;

    /// <summary>是否已包含有效扫描数据（供求解域门控接入）。</summary>
    public bool HasData => _hasData;
    /// <summary>是否已设置世界锚点。</summary>
    public bool HasAnchor => _hasAnchor;
    /// <summary>当前连通性图是否已基于最新格/墙状态重算完成。</summary>
    public bool HasConnectivity => _hasConnectivity;
    /// <summary>是否已完成首轮完整扫描（供采样器与验证器标记状态）。</summary>
    public bool HasCompletedInitialScan
    {
        get => _hasCompletedInitialScan;
        set => _hasCompletedInitialScan = value;
    }

    /// <summary>网格最小角（-X, -Z）世界坐标。</summary>
    public Vector2 AnchorOriginMinXZ => new(_anchorCellX * CellSizeYalms, _anchorCellZ * CellSizeYalms);
    /// <summary>网格中心世界坐标。</summary>
    public Vector2 CenterXZ => AnchorOriginMinXZ + new Vector2(GridExtentYalms * 0.5f, GridExtentYalms * 0.5f);
    /// <summary>当前锚点基准高度 Y。</summary>
    public float AnchorElevationY => _anchorElevationY;
    /// <summary>已证实可行走格数量。</summary>
    public int WalkableCellCount => _walkableCellCount;
    /// <summary>已证实阻断格数量。</summary>
    public int BlockedCellCount => _blockedCellCount;
    /// <summary>当前与玩家步行连通的可通行格数量。</summary>
    public int ReachableCellCount => _reachableCellCount;
    /// <summary>已证实可行走但与玩家断开的孤岛格数量。</summary>
    public int DisconnectedWalkableCellCount => _disconnectedWalkableCellCount;
    /// <summary>无界模式下与当前可达区域四向邻接的开放未探索格边数。</summary>
    public int OpenFrontierCellCount => _openFrontierCellCount;
    /// <summary>无界模式下当前可达区域的四向边界是否已完全由阻断格或空气墙封闭（无任何邻接未探索格）。</summary>
    public bool IsUnboundedPerimeterClosed => _isUnboundedPerimeterClosed;
    /// <summary>覆盖锚点格、单元状态、连通性与空气墙的确定性 FNV-1a 64 位拓扑指纹。</summary>
    public ulong TopologyHash => _topologyHash;
    /// <summary>每次 <see cref="TopologyHash"/> 变更时递增的拓扑版本号。</summary>
    public uint TopologyVersion => _topologyVersion;
    /// <summary>只读访问全部 2304 格物理状态。</summary>
    public ReadOnlySpan<DynamicFloorCellState> RawCells => _cells;
    /// <summary>只读访问全部 2304 格地面高度 Y。</summary>
    public ReadOnlySpan<float> FloorElevations => _floorY;
    /// <summary>只读访问全部 2304 格连通性结果。</summary>
    public ReadOnlySpan<FloorReachability> ReachabilityMap => _reachability;
    /// <summary>只读访问全部 2304 格四向空气墙位掩码。</summary>
    public ReadOnlySpan<FloorWallMask> WallMasks => _walls;

    /// <summary>清空全部网格状态、连通性与拓扑版本。</summary>
    public void Reset()
    {
        Array.Clear(_cells);
        Array.Clear(_reachability);
        Array.Clear(_walls);
        Array.Clear(_floorY);
        Array.Clear(_openUnknownReachable);
        _anchorCellX = 0;
        _anchorCellZ = 0;
        _anchorElevationY = 0f;
        _hasAnchor = false;
        _hasData = false;
        _hasConnectivity = false;
        _connectivityUnbounded = false;
        _hasNearestSafeLut = false;
        _nearestSafeLutUnbounded = false;
        _hasCompletedInitialScan = false;
        _walkableCellCount = 0;
        _blockedCellCount = 0;
        _reachableCellCount = 0;
        _disconnectedWalkableCellCount = 0;
        _openFrontierCellCount = 0;
        _isUnboundedPerimeterClosed = false;
        _reachableMinXZ = Vector2.Zero;
        _reachableMaxXZ = Vector2.Zero;
        _hasReachableAabb = false;
        _topologyHash = 0UL;
        _topologyVersion = 0u;
    }

    /// <summary>原地零堆分配拷贝另一份动态地面网格快照。</summary>
    public void CopyFrom(DynamicFloorGrid source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (ReferenceEquals(this, source))
            return;

        Array.Copy(source._cells, _cells, CellCount);
        Array.Copy(source._reachability, _reachability, CellCount);
        Array.Copy(source._walls, _walls, CellCount);
        Array.Copy(source._floorY, _floorY, CellCount);
        Array.Copy(source._nearestSafeCell, _nearestSafeCell, CellCount);
        Array.Copy(source._openUnknownReachable, _openUnknownReachable, CellCount);
        _anchorCellX = source._anchorCellX;
        _anchorCellZ = source._anchorCellZ;
        _anchorElevationY = source._anchorElevationY;
        _hasAnchor = source._hasAnchor;
        _hasData = source._hasData;
        _hasConnectivity = source._hasConnectivity;
        _connectivityUnbounded = source._connectivityUnbounded;
        _hasNearestSafeLut = source._hasNearestSafeLut;
        _nearestSafeLutUnbounded = source._nearestSafeLutUnbounded;
        _hasCompletedInitialScan = source._hasCompletedInitialScan;
        _walkableCellCount = source._walkableCellCount;
        _blockedCellCount = source._blockedCellCount;
        _reachableCellCount = source._reachableCellCount;
        _disconnectedWalkableCellCount = source._disconnectedWalkableCellCount;
        _openFrontierCellCount = source._openFrontierCellCount;
        _isUnboundedPerimeterClosed = source._isUnboundedPerimeterClosed;
        _reachableMinXZ = source._reachableMinXZ;
        _reachableMaxXZ = source._reachableMaxXZ;
        _hasReachableAabb = source._hasReachableAabb;
        _topologyHash = source._topologyHash;
        _topologyVersion = source._topologyVersion;
    }

    /// <summary>
    /// 将网格锚点居中对齐至指定 XZ 坐标与高度 Y；
    /// 当高度突变超过 2.0y 时自动重置整张网格；<paramref name="preserveOverlap"/> 为 true 时原地平移保留重叠区域。
    /// </summary>
    public void SetAnchorCenteredAt(Vector2 centerXZ, float elevationY, bool preserveOverlap = false)
    {
        if (!float.IsFinite(centerXZ.X) || !float.IsFinite(centerXZ.Y))
            return;

        var hasFiniteY = float.IsFinite(elevationY);
        var heightChanged = _hasAnchor && hasFiniteY
            && MathF.Abs(elevationY - _anchorElevationY) > FloorElevationResetThresholdYalms;
        if (heightChanged)
            Reset();

        var desiredX = (int)MathF.Floor(centerXZ.X / CellSizeYalms) - (GridSide / 2);
        var desiredZ = (int)MathF.Floor(centerXZ.Y / CellSizeYalms) - (GridSide / 2);
        if (!_hasAnchor)
        {
            _anchorCellX = desiredX;
            _anchorCellZ = desiredZ;
            _anchorElevationY = hasFiniteY ? elevationY : 0f;
            _hasAnchor = true;
            return;
        }

        if (hasFiniteY)
            _anchorElevationY = elevationY;

        var shiftX = desiredX - _anchorCellX;
        var shiftZ = desiredZ - _anchorCellZ;
        if (shiftX == 0 && shiftZ == 0)
            return;

        if (!preserveOverlap || Math.Abs(shiftX) >= GridSide || Math.Abs(shiftZ) >= GridSide)
        {
            Array.Clear(_cells);
            Array.Clear(_reachability);
            Array.Clear(_walls);
            Array.Clear(_floorY);
            Array.Clear(_openUnknownReachable);
            _walkableCellCount = 0;
            _blockedCellCount = 0;
            _reachableCellCount = 0;
            _disconnectedWalkableCellCount = 0;
            _openFrontierCellCount = 0;
            _isUnboundedPerimeterClosed = false;
            _hasData = false;
            _hasConnectivity = false;
            _connectivityUnbounded = false;
            _hasNearestSafeLut = false;
            _hasReachableAabb = false;
            _hasCompletedInitialScan = false;
            _anchorCellX = desiredX;
            _anchorCellZ = desiredZ;
            return;
        }

        // 按移动方向原地平移，避免大块栈/堆临时缓冲区。
        var startZ = shiftZ >= 0 ? 0 : GridSide - 1;
        var endZ = shiftZ >= 0 ? GridSide : -1;
        var stepZ = shiftZ >= 0 ? 1 : -1;
        var startX = shiftX >= 0 ? 0 : GridSide - 1;
        var endX = shiftX >= 0 ? GridSide : -1;
        var stepX = shiftX >= 0 ? 1 : -1;

        for (var gz = startZ; gz != endZ; gz += stepZ)
        {
            var srcZ = gz + shiftZ;
            var dstRow = gz * GridSide;
            var srcRow = srcZ * GridSide;
            for (var gx = startX; gx != endX; gx += stepX)
            {
                var srcX = gx + shiftX;
                var dstIdx = dstRow + gx;
                if ((uint)srcZ < GridSide && (uint)srcX < GridSide)
                {
                    var srcIdx = srcRow + srcX;
                    _cells[dstIdx] = _cells[srcIdx];
                    _walls[dstIdx] = _walls[srcIdx];
                    _floorY[dstIdx] = _floorY[srcIdx];
                }
                else
                {
                    _cells[dstIdx] = DynamicFloorCellState.Unknown;
                    _walls[dstIdx] = FloorWallMask.None;
                    _floorY[dstIdx] = 0f;
                }
            }
        }

        Array.Clear(_reachability);
        Array.Clear(_openUnknownReachable);
        _anchorCellX = desiredX;
        _anchorCellZ = desiredZ;
        _hasConnectivity = false;
        _connectivityUnbounded = false;
        _hasNearestSafeLut = false;
        _reachableCellCount = 0;
        _disconnectedWalkableCellCount = 0;
        _openFrontierCellCount = 0;
        _isUnboundedPerimeterClosed = false;
        _hasReachableAabb = false;
        RecountCellsAndDataFlag();
        // 平移后旧拓扑指纹立即失配，防止调用方跳过 RecomputeConnectivity 时沿用陈旧哈希。
        _topologyHash = unchecked((_topologyHash ^ 0x9E3779B97F4A7C15UL ^ ((ulong)(uint)desiredX << 32) ^ (uint)desiredZ) * 1099511628211UL);
        _topologyVersion++;
    }

    /// <summary>世界 XZ 坐标转换为网格单元索引。</summary>
    public bool TryWorldToCell(Vector2 worldXZ, out int gx, out int gz)
    {
        if (!_hasAnchor || !float.IsFinite(worldXZ.X) || !float.IsFinite(worldXZ.Y))
        {
            gx = 0;
            gz = 0;
            return false;
        }

        gx = (int)MathF.Floor(worldXZ.X / CellSizeYalms) - _anchorCellX;
        gz = (int)MathF.Floor(worldXZ.Y / CellSizeYalms) - _anchorCellZ;
        return (uint)gx < GridSide && (uint)gz < GridSide;
    }

    /// <summary>获取指定网格单元中心的世界 XZ 坐标。</summary>
    public Vector2 GetCellCenter(int gx, int gz) =>
        new((_anchorCellX + gx + 0.5f) * CellSizeYalms, (_anchorCellZ + gz + 0.5f) * CellSizeYalms);

    /// <summary>按格坐标读取物理状态（越界返回 <see cref="DynamicFloorCellState.Unknown"/>）。</summary>
    public DynamicFloorCellState GetCellState(int gx, int gz) =>
        (uint)gx < GridSide && (uint)gz < GridSide
            ? _cells[(gz * GridSide) + gx]
            : DynamicFloorCellState.Unknown;

    /// <summary>按世界坐标读取物理状态（越界返回 <see cref="DynamicFloorCellState.Unknown"/>）。</summary>
    public DynamicFloorCellState GetCellState(Vector2 worldXZ) =>
        TryWorldToCell(worldXZ, out var gx, out var gz)
            ? _cells[(gz * GridSide) + gx]
            : DynamicFloorCellState.Unknown;

    /// <summary>按格坐标读取地面高度 Y（越界返回 0）。</summary>
    public float GetFloorY(int gx, int gz) =>
        (uint)gx < GridSide && (uint)gz < GridSide
            ? _floorY[(gz * GridSide) + gx]
            : 0f;

    /// <summary>按世界坐标读取连通性结果（越界返回 <see cref="FloorReachability.Unreachable"/>）。</summary>
    public FloorReachability GetReachability(Vector2 worldXZ) =>
        TryWorldToCell(worldXZ, out var gx, out var gz)
            ? _reachability[(gz * GridSide) + gx]
            : FloorReachability.Unreachable;

    /// <summary>按格坐标写入物理状态与地面高度。</summary>
    public bool SetCellState(int gx, int gz, DynamicFloorCellState state, float floorY = 0f)
    {
        if (!_hasAnchor || (uint)gx >= GridSide || (uint)gz >= GridSide)
            return false;

        var idx = (gz * GridSide) + gx;
        var prev = _cells[idx];
        if (prev != state)
        {
            if (prev == DynamicFloorCellState.Walkable) _walkableCellCount--;
            else if (prev == DynamicFloorCellState.Blocked) _blockedCellCount--;

            if (state == DynamicFloorCellState.Walkable) _walkableCellCount++;
            else if (state == DynamicFloorCellState.Blocked) _blockedCellCount++;

            _cells[idx] = state;
            _hasConnectivity = false;
            _connectivityUnbounded = false;
            _openFrontierCellCount = 0;
            _isUnboundedPerimeterClosed = false;
            _hasData = _walkableCellCount > 0 || _blockedCellCount > 0 || HasAnyWall();
        }

        _floorY[idx] = float.IsFinite(floorY) ? floorY : 0f;
        return true;
    }

    /// <summary>按世界坐标写入物理状态与地面高度。</summary>
    public bool SetCellState(Vector2 worldXZ, DynamicFloorCellState state, float floorY = 0f) =>
        TryWorldToCell(worldXZ, out var gx, out var gz) && SetCellState(gx, gz, state, floorY);

    /// <summary>在两个 4-邻接格之间同步设置或清除互逆空气墙阻断位。</summary>
    public bool SetBarrierBetween(int gx1, int gz1, int gx2, int gz2, bool blocked)
    {
        if (!_hasAnchor
            || (uint)gx1 >= GridSide || (uint)gz1 >= GridSide
            || (uint)gx2 >= GridSide || (uint)gz2 >= GridSide)
        {
            return false;
        }

        var dx = gx2 - gx1;
        var dz = gz2 - gz1;
        FloorWallMask mask1;
        FloorWallMask mask2;
        if (dx == 1 && dz == 0)
        {
            mask1 = FloorWallMask.PosX;
            mask2 = FloorWallMask.NegX;
        }
        else if (dx == -1 && dz == 0)
        {
            mask1 = FloorWallMask.NegX;
            mask2 = FloorWallMask.PosX;
        }
        else if (dx == 0 && dz == 1)
        {
            mask1 = FloorWallMask.PosZ;
            mask2 = FloorWallMask.NegZ;
        }
        else if (dx == 0 && dz == -1)
        {
            mask1 = FloorWallMask.NegZ;
            mask2 = FloorWallMask.PosZ;
        }
        else
        {
            return false;
        }

        var idx1 = (gz1 * GridSide) + gx1;
        var idx2 = (gz2 * GridSide) + gx2;
        var prev1 = _walls[idx1];
        var prev2 = _walls[idx2];
        if (blocked)
        {
            _walls[idx1] = prev1 | mask1;
            _walls[idx2] = prev2 | mask2;
            _hasData = true;
        }
        else
        {
            _walls[idx1] = prev1 & ~mask1;
            _walls[idx2] = prev2 & ~mask2;
            _hasData = _walkableCellCount > 0 || _blockedCellCount > 0 || HasAnyWall();
        }

        if (_walls[idx1] != prev1 || _walls[idx2] != prev2)
        {
            _hasConnectivity = false;
            _connectivityUnbounded = false;
            _openFrontierCellCount = 0;
            _isUnboundedPerimeterClosed = false;
        }
        return true;
    }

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
                var gx = idx % GridSide;
                var gz = idx / GridSide;
                var wall = _walls[idx];
                TryExpandOpenUnknown(gx + 1, gz, (wall & FloorWallMask.PosX) != 0, FloorWallMask.NegX, ref uTail);
                TryExpandOpenUnknown(gx - 1, gz, (wall & FloorWallMask.NegX) != 0, FloorWallMask.PosX, ref uTail);
                TryExpandOpenUnknown(gx, gz + 1, (wall & FloorWallMask.PosZ) != 0, FloorWallMask.NegZ, ref uTail);
                TryExpandOpenUnknown(gx, gz - 1, (wall & FloorWallMask.NegZ) != 0, FloorWallMask.PosZ, ref uTail);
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
        if (_openUnknownReachable[nIdx] != 0 || IsUnboundedUnknownCliffBlocked(nx, nz))
            return;

        _openUnknownReachable[nIdx] = 1;
        _bfsQueue[tail++] = (ushort)nIdx;
    }

    private void TryExpandOpenUnknown(
        int nx,
        int nz,
        bool blockedBySrcWall,
        FloorWallMask revWallBit,
        ref int tail)
    {
        if (blockedBySrcWall || (uint)nx >= GridSide || (uint)nz >= GridSide)
            return;

        var nIdx = (nz * GridSide) + nx;
        if (_openUnknownReachable[nIdx] != 0
            || _cells[nIdx] != DynamicFloorCellState.Unknown
            || (_walls[nIdx] & revWallBit) != 0
            || IsUnboundedUnknownCliffBlocked(nx, nz))
        {
            return;
        }

        _openUnknownReachable[nIdx] = 1;
        _bfsQueue[tail++] = (ushort)nIdx;
    }

    private bool IsUnknownCellAllowedInUnbounded(int gx, int gz)
    {
        var idx = (gz * GridSide) + gx;
        if (_hasConnectivity && _connectivityUnbounded)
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
            if (tMaxX < tMaxZ)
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
            else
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
        bool allowExitStartBlocked = false)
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
        var leftStartBlocked = !allowExitStartBlocked || !startImpassable;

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
            var tieCorner = stepX != 0 && stepZ != 0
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
                    && (IsTerrainCellImpassable(nx, cz, isArenaUnbounded)
                        || IsTerrainCellImpassable(cx, nz, isArenaUnbounded)))
                {
                    return false;
                }

                cx = nx;
                cz = nz;
                tMaxX += tDeltaX;
                tMaxZ += tDeltaZ;
            }
            else if (tMaxX < tMaxZ)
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
            else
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

            if (IsTerrainCellImpassable(cx, cz, isArenaUnbounded))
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

    private bool IsTerrainCellImpassable(int gx, int gz, bool isArenaUnbounded)
    {
        var idx = (gz * GridSide) + gx;
        var state = _cells[idx];
        if (state == DynamicFloorCellState.Blocked)
            return true;

        if (isArenaUnbounded)
        {
            if (state == DynamicFloorCellState.Unknown)
                return !IsUnknownCellAllowedInUnbounded(gx, gz);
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
                var candidate = _hasConnectivity
                    ? _reachability[idx] == FloorReachability.Reachable
                    : isArenaUnbounded
                        ? _cells[idx] == DynamicFloorCellState.Walkable
                        : _cells[idx] != DynamicFloorCellState.Blocked;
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

    /// <summary>零堆分配导出所有已证实阻断格的中心坐标。</summary>
    public int CopyBlockedCellCenters(Span<Vector2> dest)
    {
        if (!_hasAnchor || _blockedCellCount == 0 || dest.IsEmpty)
            return 0;

        var count = 0;
        for (var gz = 0; gz < GridSide && count < dest.Length; gz++)
        {
            var row = gz * GridSide;
            for (var gx = 0; gx < GridSide && count < dest.Length; gx++)
            {
                if (_cells[row + gx] == DynamicFloorCellState.Blocked)
                    dest[count++] = GetCellCenter(gx, gz);
            }
        }
        return count;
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

    private bool HasAnyWall()
    {
        for (var i = 0; i < CellCount; i++)
        {
            if (_walls[i] != FloorWallMask.None)
                return true;
        }
        return false;
    }

    private bool RecountCellsAndDataFlag()
    {
        var walkable = 0;
        var blocked = 0;
        var hasWalls = false;
        for (var i = 0; i < CellCount; i++)
        {
            var c = _cells[i];
            if (c == DynamicFloorCellState.Walkable) walkable++;
            else if (c == DynamicFloorCellState.Blocked) blocked++;
            if (_walls[i] != FloorWallMask.None) hasWalls = true;
        }
        _walkableCellCount = walkable;
        _blockedCellCount = blocked;
        _hasData = walkable > 0 || blocked > 0 || hasWalls;
        return hasWalls;
    }

    private ulong ComputeTopologyHash()
    {
        const ulong basis = 14695981039346656037UL;
        const ulong prime = 1099511628211UL;
        var h = basis;
        h = (h ^ unchecked((uint)_anchorCellX)) * prime;
        h = (h ^ unchecked((uint)_anchorCellZ)) * prime;

        for (var i = 0; i < CellCount; i++)
        {
            var packed = (ulong)_cells[i]
                | ((ulong)_reachability[i] << 8)
                | ((ulong)_walls[i] << 16);
            h = (h ^ packed) * prime;
        }

        return h == 0UL ? 1UL : h;
    }
}
