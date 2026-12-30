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
public sealed partial class DynamicFloorGrid
{
    /// <summary>网格每边格数。</summary>
    public const int GridSide = 48;
    /// <summary>网格总格数（2304）。</summary>
    public const int CellCount = GridSide * GridSide;
    /// <summary>单格边长（yalms）。</summary>
    public const float CellSizeYalms = 1.25f;
    /// <summary>网格覆盖总边长（yalms，60y）。</summary>
    public const float GridExtentYalms = GridSide * CellSizeYalms;
    /// <summary>玩家与悬崖/阻断格 AABB 的默认精确净空距离（yalms）。</summary>
    public const float DefaultPlayerEdgeInsetYalms = 0.45f;
    /// <summary>触发整张网格失效重置的垂直高度变化阈值（yalms）。</summary>
    public const float FloorElevationResetThresholdYalms = 2.0f;

    private const ushort NoSafeCell = ushort.MaxValue;
    private const byte MaxOpenUnknownDepth = 4;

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
        if (shiftX == 0 && shiftZ == 0 && preserveOverlap)
            return;

        if (!preserveOverlap || Math.Abs(shiftX) >= GridSide || Math.Abs(shiftZ) >= GridSide)
        {
            var hadState = _hasData || _hasConnectivity || _hasCompletedInitialScan || _topologyHash != 0UL;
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
            if (hadState)
            {
                _topologyHash = 0UL;
                _topologyVersion++;
            }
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

        // 清除平移后指向越界或已重置空白区的单侧悬空空气墙位，保持边掩码互逆一致。
        if (shiftX > 0)
        {
            var borderX = GridSide - shiftX - 1;
            for (var gz = 0; gz < GridSide; gz++)
            {
                var row = gz * GridSide;
                _walls[row] &= ~FloorWallMask.NegX;
                if ((uint)borderX < GridSide)
                    _walls[row + borderX] &= ~FloorWallMask.PosX;
            }
        }
        else if (shiftX < 0)
        {
            var borderX = -shiftX;
            for (var gz = 0; gz < GridSide; gz++)
            {
                var row = gz * GridSide;
                _walls[row + (GridSide - 1)] &= ~FloorWallMask.PosX;
                if ((uint)borderX < GridSide)
                    _walls[row + borderX] &= ~FloorWallMask.NegX;
            }
        }
        if (shiftZ > 0)
        {
            var borderZ = GridSide - shiftZ - 1;
            var borderRow = borderZ * GridSide;
            for (var gx = 0; gx < GridSide; gx++)
            {
                _walls[gx] &= ~FloorWallMask.NegZ;
                if ((uint)borderZ < GridSide)
                    _walls[borderRow + gx] &= ~FloorWallMask.PosZ;
            }
        }
        else if (shiftZ < 0)
        {
            var borderZ = -shiftZ;
            var maxRow = (GridSide - 1) * GridSide;
            var borderRow = borderZ * GridSide;
            for (var gx = 0; gx < GridSide; gx++)
            {
                _walls[maxRow + gx] &= ~FloorWallMask.PosZ;
                if ((uint)borderZ < GridSide)
                    _walls[borderRow + gx] &= ~FloorWallMask.NegZ;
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
            // 保留上一轮无界前沿掩码与封闭标记直至 RecomputeConnectivity 重算，
            // 防止渐进扫描期间距 Blocked >= 2 格的悬崖背面 Unknown 格短暂恢复放行。
            _hasData = _walkableCellCount > 0 || _blockedCellCount > 0 || HasAnyWall();
            _topologyVersion++;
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
            // 保留上一轮无界前沿掩码与封闭标记直至 RecomputeConnectivity 重算，
            // 避免变更空气墙后悬崖背面 Unknown 格出现短暂放行窗口。
            _topologyVersion++;
        }
        return true;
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
        h = (h ^ (_connectivityUnbounded ? 1UL : 0UL)) * prime;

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
