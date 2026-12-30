using System.Numerics;

namespace AEAssist4.DutyDataGen.Lumina;

/// <summary>垂直射线命中的单个三角面结果。</summary>
internal readonly record struct SurfaceHit(
    float Y,
    float NormalY,
    uint MaterialFlags,
    bool IsWater,
    bool IsDynamicSgb,
    int SourceId,
    int TriangleIndex);

/// <summary>贴地审计异常分类。</summary>
internal enum GroundingAnomalyKind
{
    Ok = 0,
    Airborne = 1,
    Buried = 2,
    OffFloor = 3,
    WallClipped = 4,
    LowClearance = 5,
    SegmentDiscontinuity = 6,
    ArenaOutOfBounds = 7,
    InsidePushOutBox = 8,
    BossArenaInsetUngrounded = 9,
    RespawnAnchorUngrounded = 10,
    RecoveryReachabilityBroken = 11,
    TransitionApproachCliff = 12,
    TransitionDropMissingDirectWalk = 13,
    DirectWalkWallBlocked = 14,
}

/// <summary>相邻路点/转场段的三维静态碰撞剖面结果。</summary>
internal sealed record SegmentProfileResult(
    bool HasVoidGap,
    int MaxGapStreak,
    float MaxStepDropY,
    float MaxStepRiseY,
    float TotalDropY,
    float? DistanceToFirstDropEdgeYalms,
    bool HasStaticWallBlock,
    string? WallBlockSource,
    string Reason);

/// <summary>候选修复置信度层级。</summary>
internal enum FixConfidenceTier
{
    None = 0,
    HighConfidenceVertical = 1,
    HighConfidenceSmallHorizontal = 2,
    NeedsManualReview = 3,
}

/// <summary>周围障碍物/净空检测摘要。</summary>
internal readonly record struct ClearanceInfo(
    float MinWallDistYalms,
    float MinCeilingClearanceYalms,
    int NearbySteepWallCount,
    int NearbyOverhangCount,
    bool InsideStaticPushOutBox,
    string? HitBoxName,
    string? NearestWallSource);

/// <summary>单个坐标点的贴地检测结果。</summary>
internal sealed record PointGroundingResult(
    GroundingAnomalyKind PrimaryAnomaly,
    List<GroundingAnomalyKind> AllAnomalies,
    Vector3 Original,
    float? FloorY,
    float? DeltaY,
    float? FloorNormalY,
    uint? FloorMaterialFlags,
    bool FloorIsWater,
    bool FloorIsDynamicSgb,
    string? FloorSource,
    int TotalVerticalHits,
    int WalkableFloorCandidates,
    ClearanceInfo Clearance,
    Vector3? CandidateFix,
    FixConfidenceTier ConfidenceTier,
    string Reason);

/// <summary>
/// 基于二维均匀 XZ 网格的静态碰撞空间索引与路点贴地/净空审计器，零 Lumina 依赖。
/// </summary>
internal sealed class SpatialCollisionWorld
{
    public const float DefaultCellSize = 4.0f;
    public const float WalkableNormalMinY = 0.65f; // ~49.5 deg max slope
    public const float CeilingNormalMaxY = -0.50f;
    public const float VerticalToleranceYalms = 0.50f;
    public const float MinHeadroomYalms = 1.65f;
    public const float WallClipRadiusYalms = 0.70f; // Matches Recast/Navex agent radius wall erosion margin
    public const float LowClearanceRadiusYalms = 0.90f;
    public const float MaxSmallHorizontalFixRadius = 3.0f;
    public const float VerticalSearchWindowYalms = 14.0f;
    private const int MaxCellsPerTriangle = 256;

    private readonly float _cellSize;
    private readonly float _invCellSize;
    private readonly List<CollisionTriangle> _triangles;
    private readonly List<string> _sources;
    private readonly List<CollisionBoxVolume> _pushOutBoxes;
    private readonly Dictionary<(int Cx, int Cz), List<int>> _grid = new();
    private readonly List<int> _largeTriangles = [];

    public SpatialCollisionWorld(
        List<CollisionTriangle> triangles,
        List<string> sources,
        List<CollisionBoxVolume>? pushOutBoxes = null,
        float cellSize = DefaultCellSize)
    {
        _triangles = triangles;
        _sources = sources;
        _pushOutBoxes = pushOutBoxes ?? [];
        _cellSize = cellSize > 0.5f ? cellSize : DefaultCellSize;
        _invCellSize = 1f / _cellSize;
        BuildIndex();
    }

    public int TriangleCount => _triangles.Count;
    public int PushOutBoxCount => _pushOutBoxes.Count;
    public int LargeTriangleCount => _largeTriangles.Count;
    public IReadOnlyList<string> Sources => _sources;
    public IReadOnlyList<CollisionBoxVolume> PushOutBoxes => _pushOutBoxes;

    public string GetSourceName(int sourceId) =>
        sourceId >= 0 && sourceId < _sources.Count ? _sources[sourceId] : "unknown";

    private void BuildIndex()
    {
        for (var i = 0; i < _triangles.Count; i++)
        {
            var t = _triangles[i];
            var minX = MathF.Min(t.A.X, MathF.Min(t.B.X, t.C.X));
            var maxX = MathF.Max(t.A.X, MathF.Max(t.B.X, t.C.X));
            var minZ = MathF.Min(t.A.Z, MathF.Min(t.B.Z, t.C.Z));
            var maxZ = MathF.Max(t.A.Z, MathF.Max(t.B.Z, t.C.Z));

            var cx0 = ToCell(minX);
            var cx1 = ToCell(maxX);
            var cz0 = ToCell(minZ);
            var cz1 = ToCell(maxZ);

            var spanX = (long)cx1 - cx0 + 1;
            var spanZ = (long)cz1 - cz0 + 1;
            if (spanX * spanZ > MaxCellsPerTriangle)
            {
                _largeTriangles.Add(i);
                continue;
            }

            for (var cx = cx0; cx <= cx1; cx++)
            {
                for (var cz = cz0; cz <= cz1; cz++)
                {
                    var key = (cx, cz);
                    if (!_grid.TryGetValue(key, out var list))
                    {
                        list = new List<int>(8);
                        _grid[key] = list;
                    }
                    list.Add(i);
                }
            }
        }
    }

    private int ToCell(float coord) => (int)MathF.Floor(coord * _invCellSize);

    /// <summary>在 (x, z) 投射垂直射线，返回按 Y 升序排列的所有三角面交点。</summary>
    public List<SurfaceHit> QueryVerticalHits(float x, float z, float minY = -10000f, float maxY = 10000f)
    {
        var hits = new List<SurfaceHit>(8);
        if (_grid.TryGetValue((ToCell(x), ToCell(z)), out var bucket))
        {
            for (var i = 0; i < bucket.Count; i++)
                TryIntersectVertical(bucket[i], x, z, minY, maxY, hits);
        }

        for (var i = 0; i < _largeTriangles.Count; i++)
            TryIntersectVertical(_largeTriangles[i], x, z, minY, maxY, hits);

        hits.Sort(static (a, b) => a.Y.CompareTo(b.Y));
        return hits;
    }

    private void TryIntersectVertical(int triIdx, float x, float z, float minY, float maxY, List<SurfaceHit> hits)
    {
        var t = _triangles[triIdx];
        var minTx = MathF.Min(t.A.X, MathF.Min(t.B.X, t.C.X)) - 1e-4f;
        var maxTx = MathF.Max(t.A.X, MathF.Max(t.B.X, t.C.X)) + 1e-4f;
        if (x < minTx || x > maxTx) return;
        var minTz = MathF.Min(t.A.Z, MathF.Min(t.B.Z, t.C.Z)) - 1e-4f;
        var maxTz = MathF.Max(t.A.Z, MathF.Max(t.B.Z, t.C.Z)) + 1e-4f;
        if (z < minTz || z > maxTz) return;

        // Ignore perfectly vertical triangles in vertical raycast.
        if (MathF.Abs(t.Normal.Y) < 1e-4f)
            return;

        if (!TryBarycentricXZ(t.A, t.B, t.C, x, z, out var w0, out var w1, out var w2))
            return;

        var y = w0 * t.A.Y + w1 * t.B.Y + w2 * t.C.Y;
        if (!float.IsFinite(y) || y < minY || y > maxY)
            return;

        hits.Add(new SurfaceHit(y, t.Normal.Y, t.MaterialFlags, t.IsWater, t.IsDynamicSgb, t.SourceId, triIdx));
    }

    /// <summary>在玩家胶囊体高度带检测周围陡墙、低净空顶棚与 PushPlayerOut 碰撞盒。</summary>
    public ClearanceInfo CheckClearance(Vector3 feetPos, float probeRadius = LowClearanceRadiusYalms, bool ignoreDynamicSgbWalls = true)
    {
        var minWallDist = float.PositiveInfinity;
        var minCeilingClear = float.PositiveInfinity;
        var steepCount = 0;
        var overhangCount = 0;
        string? nearestWallSource = null;

        var capsuleLowY = feetPos.Y + 0.45f;
        var capsuleHighY = feetPos.Y + 1.55f;
        var overhangLowY = feetPos.Y + 0.15f;
        var overhangHighY = feetPos.Y + MinHeadroomYalms;
        var radiusSq = probeRadius * probeRadius;

        var cx0 = ToCell(feetPos.X - probeRadius);
        var cx1 = ToCell(feetPos.X + probeRadius);
        var cz0 = ToCell(feetPos.Z - probeRadius);
        var cz1 = ToCell(feetPos.Z + probeRadius);

        var seen = new HashSet<int>();
        for (var cx = cx0; cx <= cx1; cx++)
        {
            for (var cz = cz0; cz <= cz1; cz++)
            {
                if (!_grid.TryGetValue((cx, cz), out var bucket))
                    continue;
                for (var i = 0; i < bucket.Count; i++)
                {
                    var idx = bucket[i];
                    if (seen.Add(idx))
                        EvaluateClearanceTriangle(idx, feetPos, capsuleLowY, capsuleHighY, overhangLowY, overhangHighY, radiusSq, ignoreDynamicSgbWalls, ref minWallDist, ref minCeilingClear, ref steepCount, ref overhangCount, ref nearestWallSource);
                }
            }
        }

        for (var i = 0; i < _largeTriangles.Count; i++)
        {
            var idx = _largeTriangles[i];
            if (seen.Add(idx))
                EvaluateClearanceTriangle(idx, feetPos, capsuleLowY, capsuleHighY, overhangLowY, overhangHighY, radiusSq, ignoreDynamicSgbWalls, ref minWallDist, ref minCeilingClear, ref steepCount, ref overhangCount, ref nearestWallSource);
        }

        var insideBox = false;
        string? hitBoxName = null;
        var probeBody = new Vector3(feetPos.X, feetPos.Y + 0.8f, feetPos.Z);
        for (var i = 0; i < _pushOutBoxes.Count; i++)
        {
            var box = _pushOutBoxes[i];
            if (!box.PushPlayerOut || !box.Enabled || box.IsControllableSgb)
                continue;
            if (PcbCollisionParser.ContainsPoint(box, probeBody, insetMargin: 0.05f))
            {
                insideBox = true;
                hitBoxName = $"{box.Source}:{box.LayerName}:{box.Name}#{box.InstanceId}";
                break;
            }
        }

        return new ClearanceInfo(
            MinWallDistYalms: float.IsPositiveInfinity(minWallDist) ? -1f : minWallDist,
            MinCeilingClearanceYalms: float.IsPositiveInfinity(minCeilingClear) ? -1f : minCeilingClear,
            NearbySteepWallCount: steepCount,
            NearbyOverhangCount: overhangCount,
            InsideStaticPushOutBox: insideBox,
            HitBoxName: hitBoxName,
            NearestWallSource: nearestWallSource);
    }

    private void EvaluateClearanceTriangle(
        int triIdx,
        Vector3 feetPos,
        float capsuleLowY,
        float capsuleHighY,
        float overhangLowY,
        float overhangHighY,
        float radiusSq,
        bool ignoreDynamicSgbWalls,
        ref float minWallDist,
        ref float minCeilingClear,
        ref int steepCount,
        ref int overhangCount,
        ref string? nearestWallSource)
    {
        var t = _triangles[triIdx];
        if (t.IsWater)
            return;
        if (ignoreDynamicSgbWalls && t.IsDynamicSgb)
            return;

        var triMinY = MathF.Min(t.A.Y, MathF.Min(t.B.Y, t.C.Y));
        var triMaxY = MathF.Max(t.A.Y, MathF.Max(t.B.Y, t.C.Y));

        // Check low ceiling directly overhead.
        if (t.Normal.Y <= CeilingNormalMaxY && triMaxY >= overhangLowY && triMinY <= overhangHighY)
        {
            if (TryBarycentricXZ(t.A, t.B, t.C, feetPos.X, feetPos.Z, out var w0, out var w1, out var w2))
            {
                var y = w0 * t.A.Y + w1 * t.B.Y + w2 * t.C.Y;
                var clear = y - feetPos.Y;
                if (clear > 0.15f && clear < minCeilingClear)
                {
                    minCeilingClear = clear;
                    if (clear < MinHeadroomYalms)
                        overhangCount++;
                }
            }
        }

        // Check steep wall / obstacle triangle intersecting player body height band.
        if (MathF.Abs(t.Normal.Y) >= WalkableNormalMinY)
            return;
        if (triMaxY < capsuleLowY || triMinY > capsuleHighY)
            return;

        var sampleCount = 3;
        var dSqBest = float.PositiveInfinity;
        for (var s = 0; s < sampleCount; s++)
        {
            var sy = s == 0 ? capsuleLowY : s == 1 ? (capsuleLowY + capsuleHighY) * 0.5f : capsuleHighY;
            var p = ClosestPointOnTriangle(new Vector3(feetPos.X, sy, feetPos.Z), t.A, t.B, t.C);
            var dx = p.X - feetPos.X;
            var dz = p.Z - feetPos.Z;
            var dy = MathF.Abs(p.Y - sy);
            if (dy > 0.55f)
                continue;
            var dSq = dx * dx + dz * dz;
            if (dSq < dSqBest)
                dSqBest = dSq;
        }

        if (dSqBest <= radiusSq)
        {
            steepCount++;
            var d = MathF.Sqrt(dSqBest);
            if (d < minWallDist)
            {
                minWallDist = d;
                nearestWallSource = GetSourceName(t.SourceId);
            }
        }
    }

    /// <summary>评估指定路点在世界碰撞中的贴地状态、异常类型与安全修正候选。</summary>
    public PointGroundingResult AuditPoint(
        Vector3 point,
        float? neighborY = null,
        bool isElevatedInteractable = false,
        bool allowSmallHorizontalFix = true,
        bool isBossArenaPosition = false,
        Func<Vector3, bool>? arenaContains = null,
        float? nextNeighborY = null)
    {
        var allHits = QueryVerticalHits(point.X, point.Z);
        var walkable = FilterWalkableWithHeadroom(allHits, out var rawWalkableCount, out var rejectedByHeadroomCount);

        var selected = SelectBestFloor(walkable, point.Y, neighborY);
        var anomalies = new List<GroundingAnomalyKind>(4);

        if (selected is null)
        {
            var clearanceAtOrig = CheckClearance(point, LowClearanceRadiusYalms);
            if (clearanceAtOrig.InsideStaticPushOutBox)
                anomalies.Add(GroundingAnomalyKind.InsidePushOutBox);
            anomalies.Add(GroundingAnomalyKind.OffFloor);

            Vector3? fix = null;
            var tier = FixConfidenceTier.NeedsManualReview;
            string reason;

            if (allowSmallHorizontalFix && TryFindSafeHorizontalFix(point, neighborY, arenaContains, out var safePos, out var offsetDist))
            {
                fix = safePos;
                tier = FixConfidenceTier.HighConfidenceSmallHorizontal;
                reason = BuildOffFloorDetail(allHits, walkable, rawWalkableCount, rejectedByHeadroomCount, point.Y)
                    + $" Safe floor found {offsetDist:F2}y away.";
            }
            else
            {
                reason = BuildOffFloorDetail(allHits, walkable, rawWalkableCount, rejectedByHeadroomCount, point.Y);
            }

            return new PointGroundingResult(
                PrimaryAnomaly: anomalies[0],
                AllAnomalies: anomalies,
                Original: point,
                FloorY: null,
                DeltaY: null,
                FloorNormalY: null,
                FloorMaterialFlags: null,
                FloorIsWater: false,
                FloorIsDynamicSgb: false,
                FloorSource: null,
                TotalVerticalHits: allHits.Count,
                WalkableFloorCandidates: walkable.Count,
                Clearance: clearanceAtOrig,
                CandidateFix: fix,
                ConfidenceTier: tier,
                Reason: reason);
        }

        var floor = selected.Value;
        var deltaY = point.Y - floor.Y;
        var clearance = CheckClearance(new Vector3(point.X, floor.Y, point.Z), LowClearanceRadiusYalms);

        var verticalTol = isElevatedInteractable ? 1.50f : VerticalToleranceYalms;
        if (deltaY > verticalTol)
            anomalies.Add(GroundingAnomalyKind.Airborne);
        else if (deltaY < -verticalTol)
            anomalies.Add(GroundingAnomalyKind.Buried);

        if (clearance.InsideStaticPushOutBox)
            anomalies.Add(GroundingAnomalyKind.InsidePushOutBox);

        if (clearance.MinWallDistYalms >= 0f && clearance.MinWallDistYalms < WallClipRadiusYalms)
            anomalies.Add(GroundingAnomalyKind.WallClipped);
        else if (clearance.MinCeilingClearanceYalms > 0f && clearance.MinCeilingClearanceYalms < MinHeadroomYalms)
            anomalies.Add(GroundingAnomalyKind.LowClearance);

        if (isBossArenaPosition && arenaContains is not null)
        {
            var groundedPos = new Vector3(point.X, floor.Y, point.Z);
            if (!arenaContains(groundedPos))
                anomalies.Add(GroundingAnomalyKind.ArenaOutOfBounds);
        }

        if (anomalies.Count == 0)
        {
            return new PointGroundingResult(
                PrimaryAnomaly: GroundingAnomalyKind.Ok,
                AllAnomalies: anomalies,
                Original: point,
                FloorY: floor.Y,
                DeltaY: deltaY,
                FloorNormalY: floor.NormalY,
                FloorMaterialFlags: floor.MaterialFlags,
                FloorIsWater: floor.IsWater,
                FloorIsDynamicSgb: floor.IsDynamicSgb,
                FloorSource: GetSourceName(floor.SourceId),
                TotalVerticalHits: allHits.Count,
                WalkableFloorCandidates: walkable.Count,
                Clearance: clearance,
                CandidateFix: null,
                ConfidenceTier: FixConfidenceTier.None,
                Reason: "Grounded with valid clearance.");
        }

        Vector3? candidateFix = null;
        var confidence = FixConfidenceTier.NeedsManualReview;
        string fixReason;

        var needsHorizontal = anomalies.Contains(GroundingAnomalyKind.WallClipped)
            || anomalies.Contains(GroundingAnomalyKind.InsidePushOutBox)
            || anomalies.Contains(GroundingAnomalyKind.LowClearance);

        if (!needsHorizontal && !anomalies.Contains(GroundingAnomalyKind.ArenaOutOfBounds))
        {
            var vFix = new Vector3(point.X, MathF.Round(floor.Y, 3), point.Z);
            var safeForArena = arenaContains is null || arenaContains(vFix);
            if (safeForArena && !floor.IsDynamicSgb && !floor.IsWater)
            {
                var absDy = MathF.Abs(deltaY);
                var conflictsWithNeighbor = absDy > 3.0f
                    && neighborY.HasValue
                    && MathF.Abs(point.Y - neighborY.Value) <= 1.5f
                    && MathF.Abs(floor.Y - neighborY.Value) > 3.0f;
                var liesOnRampBracket = absDy > 3.0f
                    && neighborY.HasValue
                    && nextNeighborY.HasValue
                    && MathF.Abs(nextNeighborY.Value - neighborY.Value) > 3.0f
                    && point.Y > MathF.Min(neighborY.Value, nextNeighborY.Value) + 0.5f
                    && point.Y < MathF.Max(neighborY.Value, nextNeighborY.Value) - 0.5f;
                var suspiciousMaterialLargeSnap = absDy > 3.0f
                    && ((floor.MaterialFlags & 0xFF00u) == 0x3800u || (floor.MaterialFlags & 0xFF000000u) != 0u);

                candidateFix = vFix;
                if (absDy > VerticalSearchWindowYalms)
                {
                    confidence = FixConfidenceTier.NeedsManualReview;
                    fixReason = $"Vertical snap deltaY={deltaY:+0.000;-0.000;0.000}y exceeds search window; review before applying.";
                }
                else if (conflictsWithNeighbor)
                {
                    confidence = FixConfidenceTier.NeedsManualReview;
                    fixReason = $"Vertical snap deltaY={deltaY:+0.000;-0.000;0.000}y to {GetSourceName(floor.SourceId)} (mat=0x{floor.MaterialFlags:X4}) conflicts with neighbor Y={neighborY!.Value:F2}; review before applying.";
                }
                else if (liesOnRampBracket)
                {
                    confidence = FixConfidenceTier.NeedsManualReview;
                    fixReason = $"Vertical snap deltaY={deltaY:+0.000;-0.000;0.000}y on mid-ramp/bridge waypoint bracketed by Y={neighborY!.Value:F2}..{nextNeighborY!.Value:F2}; review before applying.";
                }
                else if (suspiciousMaterialLargeSnap)
                {
                    confidence = FixConfidenceTier.NeedsManualReview;
                    fixReason = $"Large vertical snap deltaY={deltaY:+0.000;-0.000;0.000}y onto special material 0x{floor.MaterialFlags:X4} at {GetSourceName(floor.SourceId)}; review before applying.";
                }
                else
                {
                    confidence = FixConfidenceTier.HighConfidenceVertical;
                    fixReason = $"Vertical snap deltaY={deltaY:+0.000;-0.000;0.000}y to {GetSourceName(floor.SourceId)} (mat=0x{floor.MaterialFlags:X4}, ny={floor.NormalY:F2}).";
                }
            }
            else
            {
                candidateFix = vFix;
                confidence = FixConfidenceTier.NeedsManualReview;
                fixReason = floor.IsWater
                    ? $"Floor hit is a water surface (0x{floor.MaterialFlags:X4}) at {GetSourceName(floor.SourceId)}; review before applying."
                    : floor.IsDynamicSgb
                        ? $"Floor hit is inside dynamic SGB {GetSourceName(floor.SourceId)}; review before applying."
                        : "Vertical fix violates BossArena arenaBounds containment.";
            }
        }
        else if (allowSmallHorizontalFix && !floor.IsDynamicSgb && !floor.IsWater && TryFindSafeHorizontalFix(point, neighborY ?? floor.Y, arenaContains, out var hFix, out var hDist))
        {
            candidateFix = hFix;
            confidence = FixConfidenceTier.HighConfidenceSmallHorizontal;
            fixReason = $"Clearance issue (wall={clearance.MinWallDistYalms:F2}y, ceil={clearance.MinCeilingClearanceYalms:F2}y); safe floor found {hDist:F2}y away.";
        }
        else
        {
            fixReason = floor.IsDynamicSgb
                ? $"Clearance/bounds issue on dynamic SGB {GetSourceName(floor.SourceId)} (wall={clearance.MinWallDistYalms:F2}y, box={clearance.HitBoxName ?? "none"}); manual review required."
                : floor.IsWater
                    ? $"Clearance/bounds issue on water surface 0x{floor.MaterialFlags:X4} (wall={clearance.MinWallDistYalms:F2}y); manual review required."
                    : $"Clearance/bounds issue (wall={clearance.MinWallDistYalms:F2}y, ceil={clearance.MinCeilingClearanceYalms:F2}y, box={clearance.HitBoxName ?? "none"}); manual review required.";
        }

        return new PointGroundingResult(
            PrimaryAnomaly: anomalies[0],
            AllAnomalies: anomalies,
            Original: point,
            FloorY: floor.Y,
            DeltaY: deltaY,
            FloorNormalY: floor.NormalY,
            FloorMaterialFlags: floor.MaterialFlags,
            FloorIsWater: floor.IsWater,
            FloorIsDynamicSgb: floor.IsDynamicSgb,
            FloorSource: GetSourceName(floor.SourceId),
            TotalVerticalHits: allHits.Count,
            WalkableFloorCandidates: walkable.Count,
            Clearance: clearance,
            CandidateFix: candidateFix,
            ConfidenceTier: confidence,
            Reason: fixReason);
    }

    /// <summary>检测给定两点间沿线的空洞、断崖阶跃、到首个落差边缘的平地缓冲距离与直走静态墙阻挡。</summary>
    public SegmentProfileResult AnalyzeSegmentProfile(Vector3 from, Vector3 to, float maxCheckDistYalms = 60.0f)
    {
        var dx = to.X - from.X;
        var dz = to.Z - from.Z;
        var horizDist = MathF.Sqrt(dx * dx + dz * dz);
        var totalDropY = from.Y - to.Y;
        if (horizDist < 0.5f || horizDist > maxCheckDistYalms)
        {
            return new SegmentProfileResult(
                HasVoidGap: false,
                MaxGapStreak: 0,
                MaxStepDropY: 0f,
                MaxStepRiseY: 0f,
                TotalDropY: totalDropY,
                DistanceToFirstDropEdgeYalms: null,
                HasStaticWallBlock: false,
                WallBlockSource: null,
                Reason: string.Empty);
        }

        var steps = Math.Clamp((int)MathF.Ceiling(horizDist / 1.5f), 2, 48);
        var prevY = from.Y;
        var gapStreak = 0;
        var maxGapStreak = 0;
        var maxStepDrop = 0f;
        var maxStepRise = 0f;
        float? firstDropEdgeDist = null;
        var wallStreak = 0;
        var hasWallBlock = false;
        string? wallSource = null;
        var reasonParts = new List<string>(3);

        for (var i = 1; i <= steps; i++)
        {
            var t = (float)i / steps;
            var distSoFar = horizDist * t;
            var sx = from.X + dx * t;
            var sz = from.Z + dz * t;
            var expectedY = from.Y + (to.Y - from.Y) * t;
            var hits = QueryVerticalHits(sx, sz);
            var walkable = FilterWalkableWithHeadroom(hits, out _, out _);
            var best = SelectBestFloor(walkable, expectedY, prevY);
            if (best is null)
            {
                gapStreak++;
                if (gapStreak > maxGapStreak)
                    maxGapStreak = gapStreak;
                if (!firstDropEdgeDist.HasValue)
                    firstDropEdgeDist = MathF.Max(0f, distSoFar - (horizDist / steps));
                continue;
            }

            var sampleY = best.Value.Y;
            var drop = prevY - sampleY;
            var rise = sampleY - prevY;
            if (drop > maxStepDrop)
                maxStepDrop = drop;
            if (rise > maxStepRise)
                maxStepRise = rise;

            if (!firstDropEdgeDist.HasValue && drop > 3.5f)
                firstDropEdgeDist = MathF.Max(0f, distSoFar - (horizDist / steps));

            // 仅在有地面支撑的中段采样点探测静态阻挡/PushPlayerOut，排除两端点自身贴墙。
            if (i < steps)
            {
                var clr = CheckClearance(new Vector3(sx, sampleY, sz), probeRadius: 0.45f, ignoreDynamicSgbWalls: true);
                if (clr.InsideStaticPushOutBox)
                {
                    hasWallBlock = true;
                    wallSource = clr.HitBoxName ?? "pushOutBox";
                }
                else if (clr.MinWallDistYalms >= 0f && clr.MinWallDistYalms < 0.35f && MathF.Abs(drop) < 1.5f && MathF.Abs(rise) < 1.5f)
                {
                    wallStreak++;
                    if (wallStreak >= 2 && !hasWallBlock)
                    {
                        hasWallBlock = true;
                        wallSource = clr.NearestWallSource ?? "steepWall";
                    }
                }
                else
                {
                    wallStreak = 0;
                }
            }

            gapStreak = 0;
            prevY = sampleY;
        }

        var hasVoidGap = maxGapStreak >= 2;
        if (hasVoidGap)
            reasonParts.Add($"voidGap(streak={maxGapStreak})");
        if (maxStepDrop > 3.5f)
            reasonParts.Add($"maxDrop={maxStepDrop:F1}y");
        if (firstDropEdgeDist.HasValue)
            reasonParts.Add($"firstEdge={firstDropEdgeDist.Value:F1}y");
        if (hasWallBlock)
            reasonParts.Add($"wallBlock={wallSource ?? "static"}");

        return new SegmentProfileResult(
            HasVoidGap: hasVoidGap,
            MaxGapStreak: maxGapStreak,
            MaxStepDropY: maxStepDrop,
            MaxStepRiseY: maxStepRise,
            TotalDropY: totalDropY,
            DistanceToFirstDropEdgeYalms: firstDropEdgeDist,
            HasStaticWallBlock: hasWallBlock,
            WallBlockSource: wallSource,
            Reason: string.Join(", ", reasonParts));
    }

    /// <summary>检测相邻路点连线上是否存在不可行走的悬崖/空洞/陡墙中断。</summary>
    public bool CheckSegmentDiscontinuity(Vector3 from, Vector3 to, out string reason)
    {
        var dx = to.X - from.X;
        var dz = to.Z - from.Z;
        var horizDist = MathF.Sqrt(dx * dx + dz * dz);
        if (horizDist < 2.0f || horizDist > 26.0f)
        {
            reason = string.Empty;
            return false;
        }

        var steps = Math.Clamp((int)MathF.Ceiling(horizDist / 2.0f), 2, 24);
        var prevY = from.Y;
        var maxGapStreak = 0;

        for (var i = 1; i < steps; i++)
        {
            var t = (float)i / steps;
            var sx = from.X + dx * t;
            var sz = from.Z + dz * t;
            var expectedY = from.Y + (to.Y - from.Y) * t;
            var hits = QueryVerticalHits(sx, sz);
            var walkable = FilterWalkableWithHeadroom(hits, out _, out _);
            var best = SelectBestFloor(walkable, expectedY, prevY);
            if (best is null)
            {
                maxGapStreak++;
                if (maxGapStreak >= 3)
                {
                    reason = $"Unwalkable gap along segment at ({sx:F1}, {expectedY:F1}, {sz:F1}), t={t:F2}, streak={maxGapStreak}.";
                    return true;
                }
                continue;
            }

            var stepDelta = MathF.Abs(best.Value.Y - prevY);
            var stepHoriz = horizDist / steps;
            if (stepDelta > MathF.Max(6.0f, stepHoriz * 3.0f))
            {
                reason = $"Cliff/drop delta {stepDelta:F1}y over {stepHoriz:F1}y horiz near ({sx:F1}, {best.Value.Y:F1}, {sz:F1}).";
                return true;
            }

            maxGapStreak = 0;
            prevY = best.Value.Y;
        }

        reason = string.Empty;
        return false;
    }

    /// <summary>
    /// 检测给定锚点水平半径 <paramref name="searchRadiusYalms"/> 与高度差 <paramref name="maxVerticalDeltaYalms"/> 内
    /// 是否存在无阻挡、净空合法的可行走支撑面（用于验证交互型捷径水晶或复活入口周围的玩家可达站立面）。
    /// </summary>
    public bool HasWalkableFloorWithinRadius(
        Vector3 origin,
        float searchRadiusYalms,
        float maxVerticalDeltaYalms,
        out Vector3 nearestFloorPos,
        out float horizDist)
    {
        nearestFloorPos = origin;
        horizDist = float.PositiveInfinity;

        var centerHits = QueryVerticalHits(origin.X, origin.Z);
        var centerWalkable = FilterWalkableWithHeadroom(centerHits, out _, out _);
        var centerFloor = SelectBestFloor(centerWalkable, origin.Y, origin.Y);
        if (centerFloor is not null && MathF.Abs(centerFloor.Value.Y - origin.Y) <= maxVerticalDeltaYalms)
        {
            var centerCand = new Vector3(origin.X, centerFloor.Value.Y, origin.Z);
            var centerClr = CheckClearance(centerCand, LowClearanceRadiusYalms);
            if (!centerClr.InsideStaticPushOutBox
                && (centerClr.MinCeilingClearanceYalms <= 0f || centerClr.MinCeilingClearanceYalms >= MinHeadroomYalms))
            {
                nearestFloorPos = new Vector3(MathF.Round(centerCand.X, 3), MathF.Round(centerCand.Y, 3), MathF.Round(centerCand.Z, 3));
                horizDist = 0f;
                return true;
            }
        }

        if (searchRadiusYalms <= 0f)
            return false;

        const int ringSteps = 6;
        const int angleSteps = 16;
        for (var rStep = 1; rStep <= ringSteps; rStep++)
        {
            var r = (searchRadiusYalms * rStep) / ringSteps;
            for (var a = 0; a < angleSteps; a++)
            {
                var angle = a * (MathF.Tau / angleSteps);
                var cx = origin.X + MathF.Cos(angle) * r;
                var cz = origin.Z + MathF.Sin(angle) * r;

                var hits = QueryVerticalHits(cx, cz);
                var walkable = FilterWalkableWithHeadroom(hits, out _, out _);
                var floor = SelectBestFloor(walkable, origin.Y, origin.Y);
                if (floor is null || MathF.Abs(floor.Value.Y - origin.Y) > maxVerticalDeltaYalms)
                    continue;

                var cand = new Vector3(cx, floor.Value.Y, cz);
                var clr = CheckClearance(cand, LowClearanceRadiusYalms);
                if (clr.InsideStaticPushOutBox)
                    continue;
                if (clr.MinWallDistYalms >= 0f && clr.MinWallDistYalms < WallClipRadiusYalms)
                    continue;
                if (clr.MinCeilingClearanceYalms > 0f && clr.MinCeilingClearanceYalms < MinHeadroomYalms)
                    continue;

                nearestFloorPos = new Vector3(MathF.Round(cx, 3), MathF.Round(floor.Value.Y, 3), MathF.Round(cz, 3));
                horizDist = r;
                return true;
            }
        }

        return false;
    }

    internal List<SurfaceHit> FilterWalkableWithHeadroom(List<SurfaceHit> hits, out int rawWalkableCount, out int rejectedByHeadroomCount)
    {
        var result = new List<SurfaceHit>(hits.Count);
        rawWalkableCount = 0;
        rejectedByHeadroomCount = 0;

        for (var i = 0; i < hits.Count; i++)
        {
            var h = hits[i];
            if (h.NormalY < WalkableNormalMinY)
                continue;
            rawWalkableCount++;

            // Reject floors crushed under a low static non-water ceiling (ignore toggleable dynamic SGBs).
            var blocked = false;
            for (var j = i + 1; j < hits.Count; j++)
            {
                var above = hits[j];
                var clear = above.Y - h.Y;
                if (clear > MinHeadroomYalms)
                    break;
                if (clear > 0.25f && !above.IsWater && !above.IsDynamicSgb && above.NormalY <= CeilingNormalMaxY)
                {
                    blocked = true;
                    break;
                }
            }

            if (blocked)
                rejectedByHeadroomCount++;
            else
                result.Add(h);
        }

        return result;
    }

    private string BuildOffFloorDetail(
        List<SurfaceHit> allHits,
        List<SurfaceHit> walkable,
        int rawWalkableCount,
        int rejectedByHeadroomCount,
        float origY)
    {
        if (allHits.Count == 0)
            return "No collision triangles at (x,z).";

        if (rawWalkableCount == 0)
            return $"Found {allHits.Count} hits but none walkable (normal.Y >= {WalkableNormalMinY:F2}).";

        if (walkable.Count == 0)
        {
            var nearestRaw = allHits.Where(static h => h.NormalY >= WalkableNormalMinY).OrderBy(h => MathF.Abs(h.Y - origY)).First();
            return $"Found {rawWalkableCount} walkable floor(s), all rejected by low ceiling headroom ({rejectedByHeadroomCount}); nearest Y={nearestRaw.Y:F3} (dY={origY - nearestRaw.Y:+0.000;-0.000;0.000}y, {GetSourceName(nearestRaw.SourceId)}).";
        }

        var nearest = walkable.OrderBy(h => MathF.Abs(h.Y - origY)).First();
        return $"Found {walkable.Count} headroom-valid floor(s) outside ±{VerticalSearchWindowYalms:F0}y window ({rejectedByHeadroomCount} headroom-rejected); nearest Y={nearest.Y:F3} (dY={origY - nearest.Y:+0.000;-0.000;0.000}y, {GetSourceName(nearest.SourceId)}).";
    }

    internal static SurfaceHit? SelectBestFloor(List<SurfaceHit> walkable, float origY, float? neighborY)
    {
        if (walkable.Count == 0)
            return null;

        SurfaceHit? best = null;
        var bestScore = float.PositiveInfinity;

        for (var i = 0; i < walkable.Count; i++)
        {
            var cand = walkable[i];
            var dyOrig = MathF.Abs(cand.Y - origY);
            if (dyOrig > VerticalSearchWindowYalms)
                continue;

            var score = dyOrig;

            // Gentle continuity tie-breaker when multiple floors are stacked near the original height.
            if (neighborY.HasValue && walkable.Count > 1)
                score += MathF.Min(MathF.Abs(cand.Y - neighborY.Value), 20f) * 0.12f;

            // Slight preference against dynamic SGBs when an equally close static floor exists.
            if (cand.IsDynamicSgb)
                score += 0.05f;

            if (score < bestScore)
            {
                bestScore = score;
                best = cand;
            }
        }

        return best;
    }

    private bool TryFindSafeHorizontalFix(
        Vector3 orig,
        float? refY,
        Func<Vector3, bool>? arenaContains,
        out Vector3 safePos,
        out float bestDist)
    {
        safePos = orig;
        bestDist = float.PositiveInfinity;
        var targetY = refY ?? orig.Y;
        var found = false;

        float[] radii = [0.5f, 1.0f, 1.5f, 2.0f, 2.5f, 3.0f];
        const int angleSteps = 16;

        foreach (var r in radii)
        {
            for (var a = 0; a < angleSteps; a++)
            {
                var angle = a * (MathF.Tau / angleSteps);
                var cx = orig.X + MathF.Cos(angle) * r;
                var cz = orig.Z + MathF.Sin(angle) * r;

                var hits = QueryVerticalHits(cx, cz);
                var walkable = FilterWalkableWithHeadroom(hits, out _, out _);
                var floor = SelectBestFloor(walkable, targetY, refY);
                if (floor is null)
                    continue;
                if (MathF.Abs(floor.Value.Y - orig.Y) > 2.5f)
                    continue;

                var cand = new Vector3(MathF.Round(cx, 3), MathF.Round(floor.Value.Y, 3), MathF.Round(cz, 3));
                if (arenaContains is not null && !arenaContains(cand))
                    continue;
                if (HasSteepWallBetween(new Vector3(orig.X, floor.Value.Y, orig.Z), cand))
                    continue;

                var clr = CheckClearance(cand, LowClearanceRadiusYalms);
                if (clr.InsideStaticPushOutBox)
                    continue;
                if (clr.MinWallDistYalms >= 0f && clr.MinWallDistYalms < 0.80f)
                    continue;
                if (clr.MinCeilingClearanceYalms > 0f && clr.MinCeilingClearanceYalms < MinHeadroomYalms)
                    continue;

                safePos = cand;
                bestDist = r;
                found = true;
                break;
            }

            if (found)
                break;
        }

        return found;
    }

    private bool HasSteepWallBetween(Vector3 fromFeet, Vector3 toFeet)
    {
        var p0 = new Vector3(fromFeet.X, fromFeet.Y + 0.9f, fromFeet.Z);
        var p1 = new Vector3(toFeet.X, toFeet.Y + 0.9f, toFeet.Z);
        var dir = p1 - p0;
        var len = dir.Length();
        if (len < 1e-4f)
            return false;

        var minX = MathF.Min(p0.X, p1.X);
        var maxX = MathF.Max(p0.X, p1.X);
        var minZ = MathF.Min(p0.Z, p1.Z);
        var maxZ = MathF.Max(p0.Z, p1.Z);
        var cx0 = ToCell(minX);
        var cx1 = ToCell(maxX);
        var cz0 = ToCell(minZ);
        var cz1 = ToCell(maxZ);

        var seen = new HashSet<int>();
        for (var cx = cx0; cx <= cx1; cx++)
        {
            for (var cz = cz0; cz <= cz1; cz++)
            {
                if (!_grid.TryGetValue((cx, cz), out var bucket))
                    continue;
                for (var i = 0; i < bucket.Count; i++)
                {
                    var idx = bucket[i];
                    if (seen.Add(idx) && SegmentHitsSteepWall(idx, p0, dir))
                        return true;
                }
            }
        }

        for (var i = 0; i < _largeTriangles.Count; i++)
        {
            var idx = _largeTriangles[i];
            if (seen.Add(idx) && SegmentHitsSteepWall(idx, p0, dir))
                return true;
        }

        return false;
    }

    private bool SegmentHitsSteepWall(int triIdx, Vector3 origin, Vector3 dir)
    {
        var t = _triangles[triIdx];
        if (t.IsWater || t.IsDynamicSgb || MathF.Abs(t.Normal.Y) >= WalkableNormalMinY)
            return false;

        // Moller-Trumbore ray/segment intersection for t in [0, 1].
        var e1 = t.B - t.A;
        var e2 = t.C - t.A;
        var h = Vector3.Cross(dir, e2);
        var det = Vector3.Dot(e1, h);
        if (MathF.Abs(det) < 1e-6f)
            return false;

        var inv = 1f / det;
        var s = origin - t.A;
        var u = inv * Vector3.Dot(s, h);
        if (u is < 0f or > 1f)
            return false;

        var q = Vector3.Cross(s, e1);
        var v = inv * Vector3.Dot(dir, q);
        if (v < 0f || u + v > 1f)
            return false;

        var dist = inv * Vector3.Dot(e2, q);
        return dist is >= 0f and <= 1f;
    }

    private static bool TryBarycentricXZ(Vector3 a, Vector3 b, Vector3 c, float px, float pz, out float w0, out float w1, out float w2)
    {
        var v0x = b.X - a.X;
        var v0z = b.Z - a.Z;
        var v1x = c.X - a.X;
        var v1z = c.Z - a.Z;
        var v2x = px - a.X;
        var v2z = pz - a.Z;

        var denom = v0x * v1z - v1x * v0z;
        if (MathF.Abs(denom) < 1e-8f)
        {
            w0 = w1 = w2 = 0f;
            return false;
        }

        var inv = 1f / denom;
        w1 = (v2x * v1z - v1x * v2z) * inv;
        w2 = (v0x * v2z - v2x * v0z) * inv;
        w0 = 1f - w1 - w2;

        const float eps = -1e-4f;
        return w0 >= eps && w1 >= eps && w2 >= eps;
    }

    private static Vector3 ClosestPointOnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        var ab = b - a;
        var ac = c - a;
        var ap = p - a;
        var d1 = Vector3.Dot(ab, ap);
        var d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0f && d2 <= 0f) return a;

        var bp = p - b;
        var d3 = Vector3.Dot(ab, bp);
        var d4 = Vector3.Dot(ac, bp);
        if (d3 >= 0f && d4 <= d3) return b;

        var vc = d1 * d4 - d3 * d2;
        if (vc <= 0f && d1 >= 0f && d3 <= 0f)
        {
            var v = d1 / (d1 - d3);
            return a + v * ab;
        }

        var cp = p - c;
        var d5 = Vector3.Dot(ab, cp);
        var d6 = Vector3.Dot(ac, cp);
        if (d6 >= 0f && d5 <= d6) return c;

        var vb = d5 * d2 - d1 * d6;
        if (vb <= 0f && d2 >= 0f && d6 <= 0f)
        {
            var w = d2 / (d2 - d6);
            return a + w * ac;
        }

        var va = d3 * d6 - d5 * d4;
        if (va <= 0f && (d4 - d3) >= 0f && (d5 - d6) >= 0f)
        {
            var w = (d4 - d3) / ((d4 - d3) + (d5 - d6));
            return b + w * (c - b);
        }

        var denom = 1f / (va + vb + vc);
        var v2 = vb * denom;
        var w2 = vc * denom;
        return a + ab * v2 + ac * w2;
    }
}
