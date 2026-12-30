using System.Numerics;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;

namespace AEAssist4.Movement;

/// <summary>Single-frame rolling corridor patch sampling statistics.</summary>
public readonly record struct RollingPatchSampleStats(
    bool EpochInvalidated,
    bool NavexActive,
    int PrefilledCells,
    int ProbesIssued,
    int ValidationQueriesIssued);

/// <summary>
/// Corridor rolling walkable-patch sampler backed by <see cref="RollingWalkablePatch"/> and <see cref="IMemApiNavigation"/>.
/// Prefills from active Navex polylines at zero extra IPC, throttles dirty probes to at most 8 per frame,
/// and degrades cleanly to footprints and entity hulls when Navex is unavailable.
/// </summary>
public sealed class RollingPatchSampler
{
    /// <summary>Minimum probes per frame.</summary>
    public const int MinProbesPerFrame = 1;

    /// <summary>Hard upper cap on probes per frame.</summary>
    public const int MaxAllowedProbesPerFrame = 8;

    /// <summary>Default probes per frame.</summary>
    public const int DefaultMaxProbesPerFrame = 6;

    /// <summary>玩家高度层变化超过该阈值时刷新局部滚动位图，防止多层副本跨层缓存污染。</summary>
    public const float ElevationInvalidationDeltaYalms = 2.0f;

    /// <summary>斜坡/阶梯地面网格探测使用的垂直半盒高度（yalms）。</summary>
    public const float SlopeProbeHalfExtentYalms = 3.5f;

    private readonly IMemApiNavigation _navigation;
    private readonly RollingWalkablePatch _patch;
    private int _maxProbesPerFrame;
    private int _lastValidationQueries;
    private float _baselineY;
    private bool _hasBaselineY;
    private RollingPatchSampleStats _lastFrameStats;

    /// <summary>Constructs the rolling patch sampler.</summary>
    public RollingPatchSampler(
        IMemApiNavigation navigation,
        RollingWalkablePatch patch,
        int maxProbesPerFrame = DefaultMaxProbesPerFrame)
    {
        _navigation = navigation ?? throw new ArgumentNullException(nameof(navigation));
        _patch = patch ?? throw new ArgumentNullException(nameof(patch));
        _maxProbesPerFrame = Math.Clamp(maxProbesPerFrame, MinProbesPerFrame, MaxAllowedProbesPerFrame);
    }

    /// <summary>Underlying rolling walkable patch.</summary>
    public RollingWalkablePatch Patch => _patch;

    /// <summary>Max dirty probes per frame (clamped 1..8).</summary>
    public int MaxProbesPerFrame
    {
        get => _maxProbesPerFrame;
        set => _maxProbesPerFrame = Math.Clamp(value, MinProbesPerFrame, MaxAllowedProbesPerFrame);
    }

    /// <summary>Last frame sampling statistics.</summary>
    public RollingPatchSampleStats LastFrameStats => _lastFrameStats;

    /// <summary>Total spatial IPC queries issued on the last frame.</summary>
    public int LastFrameIpcCount => _lastFrameStats.ProbesIssued + _lastFrameStats.ValidationQueriesIssued;

    /// <summary>Updates the local walkable patch for the current frame.</summary>
    public RollingPatchSampleStats UpdateFrame(
        Vector3 playerPos3D,
        float nowSec,
        ReadOnlySpan<Vector2> activeWaypointsXZ = default,
        ReadOnlySpan<Vector2> fallbackEntitiesXZ = default,
        Vector2? blockedDirectionHint = null)
    {
        if (!float.IsFinite(playerPos3D.X) || !float.IsFinite(playerPos3D.Y) || !float.IsFinite(playerPos3D.Z))
        {
            _lastFrameStats = new RollingPatchSampleStats(false, false, 0, 0, _lastValidationQueries);
            _lastValidationQueries = 0;
            return _lastFrameStats;
        }

        var playerXZ = new Vector2(playerPos3D.X, playerPos3D.Z);
        var navexReady = _navigation.IsAvailable && _navigation.IsGroundReady;
        _patch.HasNavexSupport = navexReady;

        var epoch = navexReady ? (ulong)Math.Max(0L, _navigation.SessionEpoch) : 0UL;
        var elevationInvalidated = false;
        if (float.IsFinite(playerPos3D.Y))
        {
            if (_hasBaselineY && MathF.Abs(playerPos3D.Y - _baselineY) > ElevationInvalidationDeltaYalms)
            {
                _patch.Reset();
                _baselineY = playerPos3D.Y;
                elevationInvalidated = true;
            }
            else if (!_hasBaselineY)
            {
                _baselineY = playerPos3D.Y;
                _hasBaselineY = true;
            }
        }

        var epochInvalidated = _patch.UpdateAnchor(playerXZ, epoch) || elevationInvalidated;

        var prefilled = 0;
        var probesIssued = 0;

        if (navexReady)
        {
            if (!activeWaypointsXZ.IsEmpty)
            {
                prefilled = _patch.PrefillFromNavexPolyline(
                    activeWaypointsXZ,
                    RollingWalkablePatch.DefaultNavexCapsuleRadiusYalms);
            }

            Span<Vector2> dirtyCells = stackalloc Vector2[MaxAllowedProbesPerFrame];
            var dirtyCount = _patch.CollectDirtyProbeCells(playerXZ, dirtyCells, _maxProbesPerFrame);
            for (var i = 0; i < dirtyCount; i++)
            {
                var cellCenter = dirtyCells[i];
                var probePoint = new Vector3(cellCenter.X, playerPos3D.Y, cellCenter.Y);
                var walkable = _navigation.QueryGroundContains(probePoint, SlopeProbeHalfExtentYalms);
                _patch.ApplyProbeResult(cellCenter, walkable);
                probesIssued++;
            }
        }
        else
        {
            _patch.RecordFootprint(playerXZ);
            if (!fallbackEntitiesXZ.IsEmpty)
                _patch.UpdateFallbackEntityHull(fallbackEntitiesXZ);
        }

        if (blockedDirectionHint is { } blockedDir && blockedDir.LengthSquared() > 1e-6f)
        {
            _patch.RecordBlockedDirection(
                playerXZ,
                blockedDir,
                nowSec,
                RollingWalkablePatch.DefaultSoftObstacleDurationSec);
        }

        _lastFrameStats = new RollingPatchSampleStats(
            epochInvalidated,
            navexReady,
            prefilled,
            probesIssued,
            _lastValidationQueries);
        _lastValidationQueries = 0;
        return _lastFrameStats;
    }

    /// <summary>On-demand validation of an L0 landing point (zero IPC for confirmed interior walkable or blocked cells).</summary>
    public bool ValidateL0LandingPoint(Vector3 playerPos3D, Vector2 candidateXZ, float nowSec = 0f)
    {
        if (!float.IsFinite(playerPos3D.X) || !float.IsFinite(playerPos3D.Y) || !float.IsFinite(playerPos3D.Z)
            || !float.IsFinite(candidateXZ.X) || !float.IsFinite(candidateXZ.Y))
        {
            return false;
        }

        var state = _patch.GetCellState(candidateXZ);
        if (state == WalkableCellState.Blocked)
            return false;

        if (state == WalkableCellState.Walkable && IsInteriorWalkableCell(candidateXZ))
            return true;

        if (!_navigation.IsAvailable || !_navigation.IsGroundReady)
            return _patch.ContainsWalkable(candidateXZ, nowSec);

        var candidate3D = new Vector3(candidateXZ.X, playerPos3D.Y, candidateXZ.Y);
        _lastValidationQueries++;
        if (!_navigation.QueryGroundContains(candidate3D, SlopeProbeHalfExtentYalms))
        {
            _patch.MarkBlockedAt(candidateXZ);
            return false;
        }

        _lastValidationQueries++;
        if (!_navigation.QueryGroundHasLineOfSight(playerPos3D, candidate3D))
            return false;

        _patch.ApplyProbeResult(candidateXZ, isWalkable: true);
        return true;
    }

    /// <summary>Records a blocked movement direction as a short-lived soft obstacle.</summary>
    public void RecordBlockedDirection(Vector2 originXZ, Vector2 blockedDir, float nowSec) =>
        _patch.RecordBlockedDirection(originXZ, blockedDir, nowSec, RollingWalkablePatch.DefaultSoftObstacleDurationSec);

    private bool IsInteriorWalkableCell(Vector2 worldPos)
    {
        if (!_patch.TryWorldToCell(worldPos, out var gx, out var gz))
            return false;

        if (gx <= 0 || gx >= RollingWalkablePatch.GridSide - 1 || gz <= 0 || gz >= RollingWalkablePatch.GridSide - 1)
            return false;

        var cells = _patch.Cells;
        const int side = RollingWalkablePatch.GridSide;
        return cells[((gz - 1) * side) + gx] == WalkableCellState.Walkable
            && cells[((gz + 1) * side) + gx] == WalkableCellState.Walkable
            && cells[(gz * side) + (gx - 1)] == WalkableCellState.Walkable
            && cells[(gz * side) + (gx + 1)] == WalkableCellState.Walkable;
    }
}
