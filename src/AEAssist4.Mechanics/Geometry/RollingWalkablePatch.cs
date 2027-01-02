using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>滚动局部可行走位图的单格状态。</summary>
public enum WalkableCellState : byte
{
    /// <summary>尚未采样。</summary>
    Unknown = 0,
    /// <summary>已确认可行走。</summary>
    Walkable = 1,
    /// <summary>已确认障碍或掉崖。</summary>
    Blocked = 2
}

/// <summary>
/// 走廊滚动局部可行走位图（24y × 24y，1.5y 格 = 16 × 16），单线程零堆分配。
/// </summary>
public sealed class RollingWalkablePatch : IWalkableDomain
{
    /// <summary>每边格数。</summary>
    public const int GridSide = 16;
    /// <summary>总格数。</summary>
    public const int CellCount = GridSide * GridSide;
    /// <summary>单格分辨率（yalms）。</summary>
    public const float CellSizeYalms = 1.5f;
    /// <summary>总边长（yalms）。</summary>
    public const float PatchExtentYalms = GridSide * CellSizeYalms;
    /// <summary>路径折线默认预填胶囊半径（收紧至 0.75y 避免盲涂窄走廊墙体）。</summary>
    public const float DefaultNavexCapsuleRadiusYalms = 0.75f;
    /// <summary>触发跨楼层/阶梯位图失效的垂直高度变化阈值（yalms）。</summary>
    public const float FloorElevationResetThresholdYalms = 2.0f;
    /// <summary>受阻方向软障碍默认持续秒数。</summary>
    public const float DefaultSoftObstacleDurationSec = 3.0f;

    private const float OptimisticUnknownRadiusYalms = 8.0f;
    private const int FootprintCapacity = 32;
    private const int SoftObstacleCapacity = 8;
    private const int HullBufferCapacity = 64;

    private readonly WalkableCellState[] _cells = new WalkableCellState[CellCount];
    private readonly Vector2[] _footprints = new Vector2[FootprintCapacity];
    private readonly SoftBlockedDirection[] _softObstacles = new SoftBlockedDirection[SoftObstacleCapacity];
    private readonly Vector2[] _hullWork = new Vector2[HullBufferCapacity];
    // 构建上链时下链仍在缓冲中，收尾前还会写入重复的起点。
    private readonly Vector2[] _hullVertices = new Vector2[HullBufferCapacity * 2];

    private int _anchorCellX;
    private int _anchorCellZ;
    private float _anchorElevationY;
    private bool _hasAnchorElevation;
    private bool _hasAnchor;
    private ulong _sessionEpoch;
    private int _footprintCount;
    private int _footprintHead;
    private int _hullCount;
    private float _hullExpandRadius = 1.5f;
    private int _softObstacleHead;
    private bool _hasNavexSupport = true;

    /// <summary>内容变更递增版本号（供异步输入槽跳过重复全量拷贝）。</summary>
    public int Version { get; private set; }

    /// <summary>是否处于 Navex 接入模式。</summary>
    public bool HasNavexSupport
    {
        get => _hasNavexSupport;
        set
        {
            if (_hasNavexSupport == value)
                return;
            _hasNavexSupport = value;
            Version++;
        }
    }
    /// <summary>当前生效的会话纪元。</summary>
    public ulong SessionEpoch => _sessionEpoch;
    /// <summary>当前锚点记录的垂直高度 Y（未记录时为 0）。</summary>
    public float AnchorElevationY => _anchorElevationY;
    /// <summary>是否已记录锚点垂直高度。</summary>
    public bool HasAnchorElevation => _hasAnchorElevation;
    /// <summary>位图左下角世界坐标。</summary>
    public Vector2 OriginMin => new(_anchorCellX * CellSizeYalms, _anchorCellZ * CellSizeYalms);
    /// <summary>位图中心世界坐标。</summary>
    public Vector2 PatchCenter => OriginMin + new Vector2(PatchExtentYalms * 0.5f, PatchExtentYalms * 0.5f);
    /// <summary>是否已初始化锚点。</summary>
    public bool HasAnchor => _hasAnchor;
    /// <summary>只读访问 256 格状态。</summary>
    public ReadOnlySpan<WalkableCellState> Cells => _cells;
    /// <summary>降级模式下保守凸包顶点视图。</summary>
    public ReadOnlySpan<Vector2> FallbackHullVertices => _hullVertices.AsSpan(0, _hullCount);

    /// <summary>清空全部位图、足迹、凸包与软障碍状态。</summary>
    public void Reset()
    {
        Array.Clear(_cells);
        _hasAnchor = false;
        _anchorElevationY = 0f;
        _hasAnchorElevation = false;
        _footprintCount = 0;
        _footprintHead = 0;
        _hullCount = 0;
        Array.Clear(_softObstacles);
        _softObstacleHead = 0;
        Version++;
    }

    /// <summary>原地拷贝另一份局部可行走位图（零堆分配，供异步求解输入槽跨线程快照复用）。</summary>
    public void CopyFrom(RollingWalkablePatch source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (ReferenceEquals(this, source))
            return;

        Array.Copy(source._cells, _cells, CellCount);
        Array.Copy(source._footprints, _footprints, FootprintCapacity);
        Array.Copy(source._softObstacles, _softObstacles, SoftObstacleCapacity);
        Array.Copy(source._hullVertices, _hullVertices, _hullVertices.Length);
        _anchorCellX = source._anchorCellX;
        _anchorCellZ = source._anchorCellZ;
        _anchorElevationY = source._anchorElevationY;
        _hasAnchorElevation = source._hasAnchorElevation;
        _hasAnchor = source._hasAnchor;
        _sessionEpoch = source._sessionEpoch;
        _footprintCount = source._footprintCount;
        _footprintHead = source._footprintHead;
        _hullCount = source._hullCount;
        _hullExpandRadius = source._hullExpandRadius;
        _softObstacleHead = source._softObstacleHead;
        _hasNavexSupport = source._hasNavexSupport;
        Version++;
    }

    /// <summary>更新滚动锚点；纪元变化时整块清零。</summary>
    public bool UpdateAnchor(Vector2 playerPos, ulong sessionEpoch) =>
        UpdateAnchorCore(playerPos, sessionEpoch, hasElevationY: false, elevationY: 0f);

    /// <summary>使用 3D 玩家坐标更新滚动锚点；纪元变化或垂直高度突变（|ΔY| &gt; 2.0y）时失效旧楼层格。</summary>
    public bool UpdateAnchor(Vector3 playerPos3D, ulong sessionEpoch) =>
        UpdateAnchorCore(new Vector2(playerPos3D.X, playerPos3D.Z), sessionEpoch, hasElevationY: float.IsFinite(playerPos3D.Y), elevationY: playerPos3D.Y);

    /// <summary>使用 XZ 坐标与显式高度更新滚动锚点；纪元变化或垂直高度突变（|ΔY| &gt; 2.0y）时失效旧楼层格。</summary>
    public bool UpdateAnchor(Vector2 playerPos, ulong sessionEpoch, float elevationY) =>
        UpdateAnchorCore(playerPos, sessionEpoch, hasElevationY: float.IsFinite(elevationY), elevationY: elevationY);

    private bool UpdateAnchorCore(Vector2 playerPos, ulong sessionEpoch, bool hasElevationY, float elevationY)
    {
        if (!float.IsFinite(playerPos.X) || !float.IsFinite(playerPos.Y))
            return false;

        var epochInvalidated = _hasAnchor && sessionEpoch != _sessionEpoch;
        var elevationInvalidated = _hasAnchor
            && hasElevationY
            && _hasAnchorElevation
            && MathF.Abs(elevationY - _anchorElevationY) > FloorElevationResetThresholdYalms;
        var invalidated = epochInvalidated || elevationInvalidated;
        var changed = false;
        if (invalidated)
        {
            Reset();
            changed = true;
        }

        if (_sessionEpoch != sessionEpoch)
        {
            _sessionEpoch = sessionEpoch;
            changed = true;
        }
        if (hasElevationY && (!_hasAnchorElevation || _anchorElevationY != elevationY))
        {
            _anchorElevationY = elevationY;
            _hasAnchorElevation = true;
            changed = true;
        }

        var desiredX = (int)MathF.Floor(playerPos.X / CellSizeYalms) - (GridSide / 2);
        var desiredZ = (int)MathF.Floor(playerPos.Y / CellSizeYalms) - (GridSide / 2);
        if (!_hasAnchor)
        {
            _anchorCellX = desiredX;
            _anchorCellZ = desiredZ;
            _hasAnchor = true;
            Version++;
            return invalidated;
        }

        var shiftX = desiredX - _anchorCellX;
        var shiftZ = desiredZ - _anchorCellZ;
        if (shiftX == 0 && shiftZ == 0)
        {
            if (changed)
                Version++;
            return invalidated;
        }

        Span<WalkableCellState> scratch = stackalloc WalkableCellState[CellCount];
        scratch.Clear();
        for (var gz = 0; gz < GridSide; gz++)
        {
            var srcZ = gz + shiftZ;
            if ((uint)srcZ >= GridSide)
                continue;
            for (var gx = 0; gx < GridSide; gx++)
            {
                var srcX = gx + shiftX;
                if ((uint)srcX < GridSide)
                    scratch[(gz * GridSide) + gx] = _cells[(srcZ * GridSide) + srcX];
            }
        }
        scratch.CopyTo(_cells);
        _anchorCellX = desiredX;
        _anchorCellZ = desiredZ;
        Version++;
        return invalidated;
    }

    /// <summary>从路径折线按胶囊半径预填可行走格。</summary>
    public int PrefillFromNavexPolyline(ReadOnlySpan<Vector2> waypoints, float capsuleRadiusYalms = DefaultNavexCapsuleRadiusYalms)
    {
        if (!_hasAnchor || waypoints.Length == 0)
            return 0;
        if (waypoints.Length == 1)
        {
            var single = StampCapsule(waypoints[0], waypoints[0], capsuleRadiusYalms);
            if (single > 0)
                Version++;
            return single;
        }

        var marked = 0;
        for (var i = 0; i < waypoints.Length - 1; i++)
            marked += StampCapsule(waypoints[i], waypoints[i + 1], capsuleRadiusYalms);
        if (marked > 0)
            Version++;
        return marked;
    }

    /// <summary>收集距焦点最近的待探针未知格。</summary>
    public int CollectDirtyProbeCells(Vector2 focusPos, Span<Vector2> outCellCenters, int maxProbes = 8)
    {
        if (!_hasAnchor || maxProbes <= 0 || outCellCenters.Length == 0)
            return 0;

        var limit = Math.Min(CellCount, Math.Min(maxProbes, outCellCenters.Length));
        Span<float> bestDistSq = stackalloc float[limit];
        var count = 0;
        for (var gz = 0; gz < GridSide; gz++)
        {
            for (var gx = 0; gx < GridSide; gx++)
            {
                if (_cells[(gz * GridSide) + gx] != WalkableCellState.Unknown)
                    continue;
                var center = GetCellCenter(gx, gz);
                var dSq = Vector2.DistanceSquared(focusPos, center);
                if (count < limit)
                {
                    var insertAt = count++;
                    while (insertAt > 0 && dSq < bestDistSq[insertAt - 1])
                    {
                        bestDistSq[insertAt] = bestDistSq[insertAt - 1];
                        outCellCenters[insertAt] = outCellCenters[insertAt - 1];
                        insertAt--;
                    }
                    bestDistSq[insertAt] = dSq;
                    outCellCenters[insertAt] = center;
                }
                else if (dSq < bestDistSq[limit - 1])
                {
                    var insertAt = limit - 1;
                    while (insertAt > 0 && dSq < bestDistSq[insertAt - 1])
                    {
                        bestDistSq[insertAt] = bestDistSq[insertAt - 1];
                        outCellCenters[insertAt] = outCellCenters[insertAt - 1];
                        insertAt--;
                    }
                    bestDistSq[insertAt] = dSq;
                    outCellCenters[insertAt] = center;
                }
            }
        }
        return count;
    }

    /// <summary>写回单次探针结果。</summary>
    public bool ApplyProbeResult(Vector2 worldPos, bool isWalkable) =>
        SetCellState(worldPos, isWalkable ? WalkableCellState.Walkable : WalkableCellState.Blocked);

    /// <summary>标记指定世界坐标所在格不可行走。</summary>
    public bool MarkBlockedAt(Vector2 worldPos) => SetCellState(worldPos, WalkableCellState.Blocked);

    /// <summary>记录玩家历史足迹。</summary>
    public void RecordFootprint(Vector2 playerPos, float footprintRadiusYalms = 1.5f)
    {
        if (_footprintCount > 0)
        {
            var prev = _footprints[(_footprintHead - 1 + FootprintCapacity) % FootprintCapacity];
            var distSq = Vector2.DistanceSquared(prev, playerPos);
            if (distSq < 0.25f * 0.25f)
                return;
            if (distSq <= 16f * 16f && _hasAnchor)
                StampCapsule(prev, playerPos, footprintRadiusYalms);
        }
        else if (_hasAnchor)
            StampCapsule(playerPos, playerPos, footprintRadiusYalms);

        _footprints[_footprintHead] = playerPos;
        _footprintHead = (_footprintHead + 1) % FootprintCapacity;
        if (_footprintCount < FootprintCapacity)
            _footprintCount++;
        Version++;
    }

    /// <summary>降级模式下基于实体位置更新保守凸包。</summary>
    public int UpdateFallbackEntityHull(ReadOnlySpan<Vector2> entityPositions, float expandRadiusYalms = 1.5f)
    {
        _hullExpandRadius = MathF.Max(0f, expandRadiusYalms);
        var n = Math.Min(entityPositions.Length, HullBufferCapacity);
        if (n == 0)
        {
            _hullCount = 0;
            Version++;
            return 0;
        }

        for (var i = 0; i < n; i++)
            _hullWork[i] = entityPositions[i];
        for (var i = 1; i < n; i++)
        {
            var key = _hullWork[i];
            var j = i - 1;
            while (j >= 0 && CompareLex(_hullWork[j], key) > 0)
            {
                _hullWork[j + 1] = _hullWork[j];
                j--;
            }
            _hullWork[j + 1] = key;
        }

        var unique = 0;
        for (var i = 0; i < n; i++)
        {
            if (unique == 0 || Vector2.DistanceSquared(_hullWork[unique - 1], _hullWork[i]) > 1e-6f)
                _hullWork[unique++] = _hullWork[i];
        }

        if (unique <= 2)
        {
            for (var i = 0; i < unique; i++)
                _hullVertices[i] = _hullWork[i];
            _hullCount = unique;
            Version++;
            return _hullCount;
        }

        var k = 0;
        for (var i = 0; i < unique; i++)
        {
            while (k >= 2 && Cross(_hullVertices[k - 2], _hullVertices[k - 1], _hullWork[i]) <= 0f)
                k--;
            _hullVertices[k++] = _hullWork[i];
        }
        var lowerCount = k + 1;
        for (var i = unique - 2; i >= 0; i--)
        {
            while (k >= lowerCount && Cross(_hullVertices[k - 2], _hullVertices[k - 1], _hullWork[i]) <= 0f)
                k--;
            _hullVertices[k++] = _hullWork[i];
        }
        _hullCount = Math.Max(0, k - 1);
        Version++;
        return _hullCount;
    }

    /// <summary>记录受阻方向软障碍。</summary>
    public void RecordBlockedDirection(Vector2 originPos, Vector2 blockedDir, float nowSec, float durationSec = DefaultSoftObstacleDurationSec)
    {
        var len = blockedDir.Length();
        if (len < 1e-5f)
            return;
        _softObstacles[_softObstacleHead] = new SoftBlockedDirection(originPos, blockedDir / len, nowSec + MathF.Max(0.1f, durationSec));
        _softObstacleHead = (_softObstacleHead + 1) % SoftObstacleCapacity;
        Version++;
    }

    /// <summary>判断某次移动是否命中未过期的受阻方向软障碍。</summary>
    public bool IsBlockedBySoftObstacle(Vector2 from, Vector2 to, float nowSec)
    {
        var move = to - from;
        var moveLen = move.Length();
        if (moveLen < 0.05f)
            return false;
        var moveDir = move / moveLen;
        for (var i = 0; i < SoftObstacleCapacity; i++)
        {
            ref readonly var obs = ref _softObstacles[i];
            if (obs.ExpireSec > nowSec && Vector2.DistanceSquared(from, obs.Origin) <= 3.5f * 3.5f && Vector2.Dot(moveDir, obs.DirUnit) >= 0.7071f)
                return true;
        }
        return false;
    }

    /// <summary>查询世界坐标对应的格状态。</summary>
    public WalkableCellState GetCellState(Vector2 worldPos) =>
        TryWorldToCell(worldPos, out var gx, out var gz) ? _cells[(gz * GridSide) + gx] : WalkableCellState.Unknown;

    /// <inheritdoc />
    public bool ContainsWalkable(Vector2 point, float nowSec, float extraMargin = 0f)
    {
        if (!_hasAnchor)
            return HasNavexSupport || IsInsideFallbackDomain(point, extraMargin);

        if (!TryWorldToCell(point, out var gx, out var gz))
            return !HasNavexSupport && IsInsideFallbackDomain(point, extraMargin);

        var state = _cells[(gz * GridSide) + gx];
        if (state == WalkableCellState.Blocked)
            return false;

        if (extraMargin > 0f)
        {
            if (HasNavexSupport)
                return IsMarginConfirmedWalkable(point, extraMargin);
            return state == WalkableCellState.Walkable
                ? !HasBlockedWithinMargin(point, extraMargin)
                : IsInsideFallbackDomain(point, extraMargin);
        }

        if (state == WalkableCellState.Walkable)
            return true;

        if (HasNavexSupport)
            return Vector2.DistanceSquared(point, PatchCenter) <= OptimisticUnknownRadiusYalms * OptimisticUnknownRadiusYalms;

        return IsInsideFallbackDomain(point, extraMargin);
    }

    private bool IsMarginConfirmedWalkable(Vector2 point, float extraMargin)
    {
        var gx0 = (int)MathF.Floor((point.X - extraMargin) / CellSizeYalms) - _anchorCellX;
        var gx1 = (int)MathF.Floor((point.X + extraMargin) / CellSizeYalms) - _anchorCellX;
        var gz0 = (int)MathF.Floor((point.Y - extraMargin) / CellSizeYalms) - _anchorCellZ;
        var gz1 = (int)MathF.Floor((point.Y + extraMargin) / CellSizeYalms) - _anchorCellZ;
        if (gx0 < 0 || gx1 >= GridSide || gz0 < 0 || gz1 >= GridSide)
            return false;

        for (var gz = gz0; gz <= gz1; gz++)
        {
            for (var gx = gx0; gx <= gx1; gx++)
            {
                if (_cells[(gz * GridSide) + gx] != WalkableCellState.Walkable)
                    return false;
            }
        }
        return true;
    }

    private bool HasBlockedWithinMargin(Vector2 point, float extraMargin)
    {
        var gx0 = Math.Clamp((int)MathF.Floor((point.X - extraMargin) / CellSizeYalms) - _anchorCellX, 0, GridSide - 1);
        var gx1 = Math.Clamp((int)MathF.Floor((point.X + extraMargin) / CellSizeYalms) - _anchorCellX, 0, GridSide - 1);
        var gz0 = Math.Clamp((int)MathF.Floor((point.Y - extraMargin) / CellSizeYalms) - _anchorCellZ, 0, GridSide - 1);
        var gz1 = Math.Clamp((int)MathF.Floor((point.Y + extraMargin) / CellSizeYalms) - _anchorCellZ, 0, GridSide - 1);
        for (var gz = gz0; gz <= gz1; gz++)
        {
            for (var gx = gx0; gx <= gx1; gx++)
            {
                if (_cells[(gz * GridSide) + gx] == WalkableCellState.Blocked)
                    return true;
            }
        }
        return false;
    }

    /// <inheritdoc />
    public Vector2 ClampWalkable(Vector2 point, float nowSec, float extraMargin = 0f)
    {
        if (!_hasAnchor || ContainsWalkable(point, nowSec, extraMargin))
            return point;
        var best = point;
        var bestDistSq = float.PositiveInfinity;
        for (var gz = 0; gz < GridSide; gz++)
        {
            for (var gx = 0; gx < GridSide; gx++)
            {
                if (_cells[(gz * GridSide) + gx] != WalkableCellState.Walkable)
                    continue;
                var center = GetCellCenter(gx, gz);
                var dSq = Vector2.DistanceSquared(point, center);
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = center;
                }
            }
        }
        return float.IsFinite(bestDistSq) ? best : point;
    }

    /// <inheritdoc />
    public void GetSearchAabb(Vector2 fallbackCenter, float fallbackHalfExtent, out Vector2 min, out Vector2 max)
    {
        if (_hasAnchor)
        {
            min = OriginMin;
            max = OriginMin + new Vector2(PatchExtentYalms, PatchExtentYalms);
            return;
        }
        min = fallbackCenter - new Vector2(fallbackHalfExtent, fallbackHalfExtent);
        max = fallbackCenter + new Vector2(fallbackHalfExtent, fallbackHalfExtent);
    }

    /// <summary>世界坐标转格坐标。</summary>
    public bool TryWorldToCell(Vector2 worldPos, out int gx, out int gz)
    {
        if (!_hasAnchor)
        {
            gx = 0;
            gz = 0;
            return false;
        }
        gx = (int)MathF.Floor(worldPos.X / CellSizeYalms) - _anchorCellX;
        gz = (int)MathF.Floor(worldPos.Y / CellSizeYalms) - _anchorCellZ;
        return (uint)gx < GridSide && (uint)gz < GridSide;
    }

    /// <summary>计算格心世界坐标。</summary>
    public Vector2 GetCellCenter(int gx, int gz) =>
        new((_anchorCellX + gx + 0.5f) * CellSizeYalms, (_anchorCellZ + gz + 0.5f) * CellSizeYalms);

    private bool SetCellState(Vector2 worldPos, WalkableCellState state)
    {
        if (!TryWorldToCell(worldPos, out var gx, out var gz))
            return false;
        var idx = (gz * GridSide) + gx;
        if (_cells[idx] == state)
            return true;
        _cells[idx] = state;
        Version++;
        return true;
    }

    private int StampCapsule(Vector2 a, Vector2 b, float radius)
    {
        var marked = 0;
        if (TryWorldToCell(a, out var ax, out var az))
        {
            var aIdx = (az * GridSide) + ax;
            if (_cells[aIdx] == WalkableCellState.Unknown)
            {
                _cells[aIdx] = WalkableCellState.Walkable;
                marked++;
            }
        }
        if (TryWorldToCell(b, out var bx, out var bz))
        {
            var bIdx = (bz * GridSide) + bx;
            if (_cells[bIdx] == WalkableCellState.Unknown)
            {
                _cells[bIdx] = WalkableCellState.Walkable;
                marked++;
            }
        }

        var gx0 = Math.Clamp((int)MathF.Floor((MathF.Min(a.X, b.X) - radius) / CellSizeYalms) - _anchorCellX, 0, GridSide - 1);
        var gx1 = Math.Clamp((int)MathF.Floor((MathF.Max(a.X, b.X) + radius) / CellSizeYalms) - _anchorCellX, 0, GridSide - 1);
        var gz0 = Math.Clamp((int)MathF.Floor((MathF.Min(a.Y, b.Y) - radius) / CellSizeYalms) - _anchorCellZ, 0, GridSide - 1);
        var gz1 = Math.Clamp((int)MathF.Floor((MathF.Max(a.Y, b.Y) + radius) / CellSizeYalms) - _anchorCellZ, 0, GridSide - 1);
        var ab = b - a;
        var abLenSq = ab.LengthSquared();
        var radiusSq = (radius * radius) + 1e-4f;
        for (var gz = gz0; gz <= gz1; gz++)
        {
            for (var gx = gx0; gx <= gx1; gx++)
            {
                var idx = (gz * GridSide) + gx;
                if (_cells[idx] == WalkableCellState.Blocked)
                    continue;
                var c = GetCellCenter(gx, gz);
                var t = abLenSq > 1e-6f ? Math.Clamp(Vector2.Dot(c - a, ab) / abLenSq, 0f, 1f) : 0f;
                if (Vector2.DistanceSquared(c, a + (ab * t)) <= radiusSq)
                {
                    if (_cells[idx] != WalkableCellState.Walkable)
                        marked++;
                    _cells[idx] = WalkableCellState.Walkable;
                }
            }
        }
        return marked;
    }

    private bool IsInsideFallbackDomain(Vector2 point, float extraMargin)
    {
        var footR = MathF.Max(0.25f, 1.5f - extraMargin);
        var footRSq = footR * footR;
        if (_footprintCount == 1 && Vector2.DistanceSquared(point, _footprints[(_footprintHead - 1 + FootprintCapacity) % FootprintCapacity]) <= footRSq)
            return true;
        if (_footprintCount > 1)
        {
            var start = (_footprintHead - _footprintCount + FootprintCapacity) % FootprintCapacity;
            for (var i = 0; i < _footprintCount - 1; i++)
            {
                var a = _footprints[(start + i) % FootprintCapacity];
                var b = _footprints[(start + i + 1) % FootprintCapacity];
                var ab = b - a;
                var lenSq = ab.LengthSquared();
                if (lenSq > 16f * 16f)
                    continue;
                var t = lenSq > 1e-6f ? Math.Clamp(Vector2.Dot(point - a, ab) / lenSq, 0f, 1f) : 0f;
                if (Vector2.DistanceSquared(point, a + (ab * t)) <= footRSq)
                    return true;
            }
        }

        var effExpand = MathF.Max(0f, _hullExpandRadius - extraMargin);
        if (_hullCount == 1)
            return Vector2.DistanceSquared(point, _hullVertices[0]) <= effExpand * effExpand;
        if (_hullCount == 2)
        {
            var ab = _hullVertices[1] - _hullVertices[0];
            var lenSq = ab.LengthSquared();
            var t = lenSq > 1e-6f ? Math.Clamp(Vector2.Dot(point - _hullVertices[0], ab) / lenSq, 0f, 1f) : 0f;
            return Vector2.DistanceSquared(point, _hullVertices[0] + (ab * t)) <= effExpand * effExpand;
        }
        if (_hullCount >= 3)
        {
            var inside = true;
            var minDistSq = float.PositiveInfinity;
            for (var i = 0; i < _hullCount; i++)
            {
                var a = _hullVertices[i];
                var b = _hullVertices[(i + 1) % _hullCount];
                if (Cross(a, b, point) < 0f)
                    inside = false;
                var ab = b - a;
                var lenSq = ab.LengthSquared();
                var t = lenSq > 1e-6f ? Math.Clamp(Vector2.Dot(point - a, ab) / lenSq, 0f, 1f) : 0f;
                minDistSq = MathF.Min(minDistSq, Vector2.DistanceSquared(point, a + (ab * t)));
            }
            return inside || minDistSq <= effExpand * effExpand;
        }
        return false;
    }

    private static int CompareLex(Vector2 a, Vector2 b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y);
    private static float Cross(Vector2 o, Vector2 a, Vector2 b) => ((a.X - o.X) * (b.Y - o.Y)) - ((a.Y - o.Y) * (b.X - o.X));
    private readonly record struct SoftBlockedDirection(Vector2 Origin, Vector2 DirUnit, float ExpireSec);
}

/// <summary>组合可行走域值类型（场地边界 + 可选走廊滚动位图 + 可选动态地面拓扑网格 + 可选运行时学习即死边界）。</summary>
public readonly struct WalkableDomain : IWalkableDomain
{
    /// <summary>创建组合可行走域。</summary>
    public WalkableDomain(
        ArenaBounds arena,
        RollingWalkablePatch? corridorPatch = null,
        DynamicFloorGrid? floorGrid = null,
        ArenaBounds learnedDeathwall = default)
    {
        Arena = arena;
        CorridorPatch = corridorPatch;
        FloorGrid = floorGrid;
        LearnedDeathwall = learnedDeathwall;
    }

    /// <summary>Boss 场地边界。</summary>
    public ArenaBounds Arena { get; }
    /// <summary>可选走廊滚动位图。</summary>
    public RollingWalkablePatch? CorridorPatch { get; }
    /// <summary>可选动态地面物理拓扑网格。</summary>
    public DynamicFloorGrid? FloorGrid { get; }
    /// <summary>可选运行时在线学习的逻辑即死边界（默认 Unbounded）。</summary>
    public ArenaBounds LearnedDeathwall { get; }

    /// <summary>是否存在任意有效可行走边界约束（脚本场地边界、在线学习即死边界、走廊补丁或已有数据的动态地面网格）。</summary>
    public bool HasWalkableConstraint =>
        !Arena.IsUnbounded
        || !LearnedDeathwall.IsUnbounded
        || CorridorPatch is not null
        || FloorGrid is { HasData: true };

    /// <summary>是否存在有效外边界约束（有限脚本场地、已学致死边界或已闭合的动态地面外周）。</summary>
    public bool HasEffectiveBoundary =>
        !Arena.IsUnbounded
        || !LearnedDeathwall.IsUnbounded
        || FloorGrid is { HasData: true, IsUnboundedPerimeterClosed: true };

    /// <summary>是否存在带内部洞的组合场地或已有数据的动态地面网格等障碍域。</summary>
    public bool HasObstacleDomain =>
        Arena.Kind == ArenaBoundsKind.Composite
        || (Arena.Kind == ArenaBoundsKind.ComplexPolygon && Arena.ComplexPolygon is { HoleCount: > 0 })
        || FloorGrid is { HasData: true };

    /// <summary>从固定场地快速构造。</summary>
    public static WalkableDomain FromArena(ArenaBounds arena) => new(arena, null, null);
    /// <summary>从走廊滚动补丁快速构造。</summary>
    public static WalkableDomain FromCorridor(RollingWalkablePatch patch) => new(ArenaBounds.CreateUnbounded(), patch, null);

    /// <inheritdoc />
    public bool ContainsWalkable(Vector2 point, float nowSec, float extraMargin = 0f)
    {
        var effectiveUnbounded = Arena.IsUnbounded && LearnedDeathwall.IsUnbounded;
        return (Arena.IsUnbounded || Arena.ContainsPlayer(point, extraMargin)) &&
               (LearnedDeathwall.IsUnbounded || LearnedDeathwall.ContainsPlayer(point, extraMargin)) &&
               (CorridorPatch is null || CorridorPatch.ContainsWalkable(point, nowSec, extraMargin)) &&
               (FloorGrid is not { HasData: true } || FloorGrid.ContainsReachableWalkable(point, effectiveUnbounded, extraMargin));
    }

    /// <summary>校验瞬移落点物理地面可行性（交集为场地边界、学习即死边界、走廊补丁与动态地面物理层，忽略步行连通性）。</summary>
    public bool ContainsLandingFloor(Vector2 point, float nowSec, float extraMargin = 0f)
    {
        var effectiveUnbounded = Arena.IsUnbounded && LearnedDeathwall.IsUnbounded;
        return (Arena.IsUnbounded || Arena.ContainsPlayer(point, extraMargin)) &&
               (LearnedDeathwall.IsUnbounded || LearnedDeathwall.ContainsPlayer(point, extraMargin)) &&
               (CorridorPatch is null || CorridorPatch.ContainsWalkable(point, nowSec, extraMargin)) &&
               (FloorGrid is not { HasData: true } || FloorGrid.ContainsPhysicalFloor(point, effectiveUnbounded, extraMargin));
    }

    /// <summary>严格校验瞬移落点已证实物理地面可行性（无界模式下拒绝未采样 Unknown 格，供 GroundTarget Blink 防盲跳虚空）。</summary>
    public bool ContainsConfirmedLandingFloor(Vector2 point, float nowSec, float extraMargin = 0f)
    {
        var effectiveUnbounded = Arena.IsUnbounded && LearnedDeathwall.IsUnbounded;
        return (Arena.IsUnbounded || Arena.ContainsPlayer(point, extraMargin)) &&
               (LearnedDeathwall.IsUnbounded || LearnedDeathwall.ContainsPlayer(point, extraMargin)) &&
               (CorridorPatch is null || CorridorPatch.ContainsWalkable(point, nowSec, extraMargin)) &&
               (FloorGrid is not { HasData: true } || FloorGrid.ContainsConfirmedPhysicalFloor(point, effectiveUnbounded, extraMargin));
    }

    /// <summary>严格校验地面滑步/冲刺落点（同时满足已证实物理地面与步行连通，无界模式下绝不盲冲入 Unknown 虚空）。</summary>
    public bool ContainsConfirmedSlideLanding(Vector2 point, float nowSec, float extraMargin = 0f)
    {
        var effectiveUnbounded = Arena.IsUnbounded && LearnedDeathwall.IsUnbounded;
        return (Arena.IsUnbounded || Arena.ContainsPlayer(point, extraMargin)) &&
               (LearnedDeathwall.IsUnbounded || LearnedDeathwall.ContainsPlayer(point, extraMargin)) &&
               (CorridorPatch is null || CorridorPatch.ContainsWalkable(point, nowSec, extraMargin)) &&
               (FloorGrid is not { HasData: true }
                   || FloorGrid.ContainsConfirmedReachableWalkable(point, effectiveUnbounded, extraMargin));
    }

    /// <summary>
    /// 乐观判断粗格（中心 <paramref name="cellCenter"/>、半边长 <paramref name="halfSize"/>）是否可能包含可行走区域，
    /// 统一处理全部 Composite 空洞形状（轴对齐/旋转矩形、圆形、凸多边形、复杂多边形）、走廊补丁与动态地面网格。
    /// </summary>
    public bool EvaluateCellWalkability(Vector2 cellCenter, float halfSize, float nowSec)
    {
        var cellRadius = halfSize * 1.41421356f;
        if (!CellIntersectsWalkable(cellCenter, cellRadius, nowSec))
            return false;
        if (Arena.Kind == ArenaBoundsKind.Composite)
        {
            var half = new Vector2(MathF.Max(0f, halfSize));
            if (Arena.IsCellCompletelyBlockedByHole(cellCenter - half, cellCenter + half))
                return false;
        }
        return true;
    }

    /// <summary>
    /// 统一校验线段 <c>[startXZ, endXZ]</c> 在场地边界（含全部 Composite/ComplexPolygon 空洞形状）、
    /// 已学致死墙、走廊位图与动态地面拓扑上是否直线畅通（零堆分配，不检验危险区 SDF）。
    /// </summary>
    public bool IsSegmentWalkable(
        Vector2 startXZ,
        Vector2 endXZ,
        float startTimeSec,
        float endTimeSec,
        bool allowExitStartBlocked = false)
    {
        var dist = Vector2.Distance(startXZ, endXZ);
        if (!float.IsFinite(dist))
            return false;

        var startWalkable = ContainsWalkable(startXZ, startTimeSec);
        if (!startWalkable && !allowExitStartBlocked)
            return false;

        if (startWalkable && (Arena.CrossesHole(startXZ, endXZ) || LearnedDeathwall.CrossesHole(startXZ, endXZ)))
            return false;

        var floorGrid = FloorGrid is { HasData: true } activeFg ? activeFg : null;
        var isEffectiveUnbounded = Arena.IsUnbounded && LearnedDeathwall.IsUnbounded;
        if (floorGrid is not null && !floorGrid.IsSegmentClearOfTerrain(startXZ, endXZ, isEffectiveUnbounded, allowExitStartBlocked: !startWalkable && allowExitStartBlocked))
            return false;

        var steps = Math.Clamp((int)MathF.Ceiling(dist / 0.35f), 2, 128);
        var enteredWalkable = startWalkable;
        var checkedHolesAfterEntry = startWalkable;
        var hasBoundedArena = !Arena.IsUnbounded;
        var prevOutsideSigned = hasBoundedArena
            ? Arena.SignedDistanceInside(startXZ, applyPlayerInset: false)
            : 0f;
        var hasBoundedLearned = !LearnedDeathwall.IsUnbounded;
        var prevLearnedOutsideSigned = hasBoundedLearned
            ? LearnedDeathwall.SignedDistanceInside(startXZ, applyPlayerInset: false)
            : 0f;
        var leftBlockedFloor = floorGrid is null || floorGrid.GetCellState(startXZ) != DynamicFloorCellState.Blocked;

        for (var s = 0; s <= steps; s++)
        {
            var t = s / (float)steps;
            var p = s == 0 ? startXZ : (s == steps ? endXZ : Vector2.Lerp(startXZ, endXZ, t));
            var evalSec = s == 0 ? startTimeSec : (s == steps ? endTimeSec : startTimeSec + ((endTimeSec - startTimeSec) * t));
            if (enteredWalkable)
            {
                if (!ContainsWalkable(p, evalSec))
                    return false;
            }
            else if (ContainsWalkable(p, evalSec))
            {
                enteredWalkable = true;
                leftBlockedFloor = true;
                if (!checkedHolesAfterEntry)
                {
                    checkedHolesAfterEntry = true;
                    if (Arena.CrossesHole(p, endXZ) || LearnedDeathwall.CrossesHole(p, endXZ))
                        return false;
                }
            }
            else
            {
                if (s == steps)
                    return false;
                if (s > 0)
                {
                    if (hasBoundedArena)
                    {
                        var curOutsideSigned = Arena.SignedDistanceInside(p, applyPlayerInset: false);
                        if (curOutsideSigned < prevOutsideSigned - 0.05f)
                            return false;
                        prevOutsideSigned = curOutsideSigned;
                    }
                    if (hasBoundedLearned)
                    {
                        var curLearnedSigned = LearnedDeathwall.SignedDistanceInside(p, applyPlayerInset: false);
                        if (curLearnedSigned < prevLearnedOutsideSigned - 0.05f)
                            return false;
                        prevLearnedOutsideSigned = curLearnedSigned;
                    }
                    if (floorGrid is not null)
                    {
                        var cellState = floorGrid.GetCellState(p);
                        if (cellState == DynamicFloorCellState.Blocked)
                        {
                            if (leftBlockedFloor)
                                return false;
                        }
                        else
                        {
                            leftBlockedFloor = true;
                        }
                    }
                }
            }
        }

        return true;
    }

    /// <summary>乐观判断粗格是否与可行走域相交。</summary>
    public bool CellIntersectsWalkable(Vector2 cellCenter, float cellRadius, float nowSec)
    {
        if (!Arena.IsUnbounded)
        {
            var arena = Arena;
            if (!CellIntersectsBounds(in arena, cellCenter, cellRadius))
                return false;
        }
        if (!LearnedDeathwall.IsUnbounded)
        {
            var learned = LearnedDeathwall;
            if (!CellIntersectsBounds(in learned, cellCenter, cellRadius))
                return false;
        }
        if (CorridorPatch is not null)
        {
            var state = CorridorPatch.GetCellState(cellCenter);
            if (state == WalkableCellState.Blocked)
                return false;
            if (state == WalkableCellState.Unknown && !CorridorPatch.HasNavexSupport)
                return CorridorPatch.ContainsWalkable(cellCenter, nowSec);
        }
        var effectiveUnbounded = Arena.IsUnbounded && LearnedDeathwall.IsUnbounded;
        if (FloorGrid is { HasData: true } && !FloorGrid.CellIntersectsReachableWalkable(cellCenter, cellRadius, effectiveUnbounded))
            return false;
        return true;
    }

    private static bool CellIntersectsBounds(in ArenaBounds bounds, Vector2 cellCenter, float cellRadius)
    {
        if (bounds.Kind == ArenaBoundsKind.Circle)
        {
            var maxR = MathF.Max(0f, bounds.Param1 - bounds.PlayerEdgeInsetYalms) + cellRadius;
            return Vector2.DistanceSquared(cellCenter, bounds.Center) <= maxR * maxR;
        }
        return bounds.SignedDistanceInside(cellCenter, applyPlayerInset: true) >= -cellRadius;
    }

    /// <summary>判断某次移动是否命中走廊受阻方向软障碍。</summary>
    public bool IsBlockedBySoftObstacle(Vector2 from, Vector2 to, float nowSec) =>
        CorridorPatch is not null && CorridorPatch.IsBlockedBySoftObstacle(from, to, nowSec);

    /// <inheritdoc />
    public Vector2 ClampWalkable(Vector2 point, float nowSec, float extraMargin = 0f)
    {
        var p = !Arena.IsUnbounded ? Arena.ClampInside(point, applyPlayerInset: true, extraMargin: extraMargin) : point;
        if (!LearnedDeathwall.IsUnbounded)
            p = LearnedDeathwall.ClampInside(p, applyPlayerInset: true, extraMargin: extraMargin);
        if (CorridorPatch is not null && !CorridorPatch.ContainsWalkable(p, nowSec, extraMargin))
            p = CorridorPatch.ClampWalkable(p, nowSec, extraMargin);
        var effectiveUnbounded = Arena.IsUnbounded && LearnedDeathwall.IsUnbounded;
        if (FloorGrid is { HasData: true } && !FloorGrid.ContainsReachableWalkable(p, effectiveUnbounded, extraMargin))
        {
            var primary = Arena;
            var secondary = LearnedDeathwall;
            p = FloorGrid.ClampReachableWalkable(p, in primary, in secondary, extraMargin);
        }
        return p;
    }

    /// <inheritdoc />
    public void GetSearchAabb(Vector2 fallbackCenter, float fallbackHalfExtent, out Vector2 min, out Vector2 max)
    {
        if (!Arena.IsUnbounded && Arena.TryComputeAabb(out min, out max))
            return;
        if (!LearnedDeathwall.IsUnbounded && LearnedDeathwall.TryComputeAabb(out min, out max))
            return;
        if (FloorGrid is { HasData: true, IsUnboundedPerimeterClosed: true } && FloorGrid.TryGetReachableAabb(out min, out max))
            return;
        if (CorridorPatch is not null)
        {
            CorridorPatch.GetSearchAabb(fallbackCenter, fallbackHalfExtent, out min, out max);
            return;
        }
        min = fallbackCenter - new Vector2(fallbackHalfExtent, fallbackHalfExtent);
        max = fallbackCenter + new Vector2(fallbackHalfExtent, fallbackHalfExtent);
    }
}
