using System.Numerics;
using AEAssist4.Framework.Log;

namespace AEAssist4.Mechanics;

/// <summary>
/// 脚本声明场地边界与实时物理地面交叉验证器（单线程、热路径零堆分配）：
/// 在首领战且首轮物理扫描完成后持续比对三类不一致，超持续阈值且过 15s 冷却后写入 <c>trust.arena_mismatch</c> 告警。
/// </summary>
public sealed class ArenaPhysicsValidator
{
    /// <summary>脚本判界外但物理地面实心的事件类型名。</summary>
    public const string KindScriptOutsideFloorSolid = "script_outside_but_floor_solid";

    /// <summary>脚本判可行走但物理地面缺失的事件类型名。</summary>
    public const string KindScriptWalkableFloorMissing = "script_walkable_but_floor_missing";

    /// <summary>脚本判挖洞但物理地面实心的事件类型名。</summary>
    public const string KindScriptCutoutFloorSolid = "script_cutout_but_floor_solid";

    /// <summary>脚本判界外但物理地面实心的持续触发阈值（秒）。</summary>
    public const float OutsideFloorSolidThresholdSec = 1.5f;

    /// <summary>脚本判可行走但物理地面缺失的持续触发阈值（秒）。</summary>
    public const float WalkableFloorMissingThresholdSec = 1.5f;

    /// <summary>脚本判挖洞但物理地面实心的持续触发阈值（秒）。</summary>
    public const float CutoutFloorSolidThresholdSec = 2.0f;

    /// <summary>同类不匹配告警最小冷却间隔（秒）。</summary>
    public const float CooldownSec = 15.0f;

    /// <summary>地砖超 16 洞降级 Voidzone 危险 ID 起始值（对齐 <c>TileGridMapEffectComponent.VoidzoneIdBase</c>）。</summary>
    public const uint TileGridVoidzoneIdBase = 0x7100_0000u;

    /// <summary>地砖超 16 洞降级 Voidzone 危险 ID 结束值（开区间，覆盖 32 格）。</summary>
    public const uint TileGridVoidzoneIdEnd = 0x7100_0020u;

    private const float OutsideMarginYalms = 0.5f;
    private const float InsideBlockedMarginYalms = 1.5f;
    private const float PlayerOnMissingFloorMarginYalms = 1.0f;
    private const float CutoutSolidMarginYalms = 0.5f;
    private const float VoidzoneCoverMarginYalms = 0.1f;

    private MismatchTracker _outsideSolid;
    private MismatchTracker _walkableMissing;
    private MismatchTracker _cutoutSolid;
    private bool _outsideSolidSustained;
    private bool _cutoutSolidSustained;
    private bool _hasCachedInsideBlocked;
    private uint _cachedTopologyVersion;
    private ulong _cachedTopologyHash;
    private ulong _cachedArenaHash;
    private ulong _cachedVoidzoneHash;
    private (int Count, bool HasConnectedTriple) _cachedInsideBlockedCells;

    /// <summary>累计上报的场地不一致告警次数。</summary>
    public int MismatchCount { get; private set; }

    /// <summary>最近一次上报的不一致类型名称（无告警时为空串）。</summary>
    public string LastMismatchKind { get; private set; } = string.Empty;

    /// <summary>脚本判界外但玩家脚下物理地面实心是否已持续超阈值（独立于日志冷却）。</summary>
    public bool IsOutsideFloorSolidSustained => _outsideSolidSustained;

    /// <summary>脚本判挖洞但玩家脚下物理地面实心是否已持续超阈值（独立于日志冷却）。</summary>
    public bool IsCutoutFloorSolidSustained => _cutoutSolidSustained;

    /// <summary>是否应临时放宽脚本外边界限制并回退至物理地面拓扑网格。</summary>
    public bool IsScriptBoundsFallbackActive => _outsideSolidSustained || _cutoutSolidSustained;

    /// <summary>内部诊断：场地内阻断格计数实际重算次数（用于验证缓存命中）。</summary>
    internal int InsideBlockedRecomputeCount { get; private set; }

    /// <summary>清空三类不一致计时器、冷却状态、缓存与累计诊断读数。</summary>
    public void Reset()
    {
        _outsideSolid = default;
        _walkableMissing = default;
        _cutoutSolid = default;
        _outsideSolidSustained = false;
        _cutoutSolidSustained = false;
        _hasCachedInsideBlocked = false;
        _cachedTopologyVersion = 0u;
        _cachedTopologyHash = 0UL;
        _cachedArenaHash = 0UL;
        _cachedVoidzoneHash = 0UL;
        _cachedInsideBlockedCells = default;
        InsideBlockedRecomputeCount = 0;
        MismatchCount = 0;
        LastMismatchKind = string.Empty;
    }

    /// <summary>单帧观测脚本场地边界与实时物理地面一致性，并在满足持续时间与冷却时输出结构化告警。</summary>
    public void Observe(
        in ArenaBounds arena,
        DynamicFloorGrid floorGrid,
        Vector2 playerXZ,
        float nowSec,
        bool inCombat,
        bool bossEngaged,
        string? dutyKey,
        string? stageId) =>
        Observe(in arena, floorGrid, playerXZ, nowSec, inCombat, bossEngaged, dutyKey, stageId, ReadOnlySpan<HazardPrimitive>.Empty);

    /// <summary>单帧观测脚本场地边界与实时物理地面一致性，并豁免已由地砖超 16 洞降级 Voidzone 覆盖的缺洞误报及场边 DoT 实心电圈回退。</summary>
    public void Observe(
        in ArenaBounds arena,
        DynamicFloorGrid floorGrid,
        Vector2 playerXZ,
        float nowSec,
        bool inCombat,
        bool bossEngaged,
        string? dutyKey,
        string? stageId,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        bool suppressOutsideFallback = false)
    {
        if (!inCombat || !bossEngaged || arena.IsUnbounded || floorGrid is not { HasData: true, HasCompletedInitialScan: true })
        {
            ClearTimersOnly();
            return;
        }

        if (!float.IsFinite(playerXZ.X) || !float.IsFinite(playerXZ.Y) || !float.IsFinite(nowSec))
            return;

        var cellState = floorGrid.GetCellState(playerXZ);
        var signedInside = arena.SignedDistanceInside(playerXZ, applyPlayerInset: false);
        var arenaKind = arena.Kind;

        // 1. 脚本判界外，但玩家脚下物理地面为实心 Walkable；若玩家正承受场边 DoT 或已学即死墙，则实心外环正是逻辑致死区，禁止触发无界回退。
        var isOutsideButSolid = !suppressOutsideFallback
            && signedInside < -OutsideMarginYalms
            && cellState == DynamicFloorCellState.Walkable;
        EvaluateTracker(
            ref _outsideSolid,
            isOutsideButSolid,
            nowSec,
            OutsideFloorSolidThresholdSec,
            KindScriptOutsideFloorSolid,
            dutyKey,
            stageId,
            playerXZ,
            signedInside,
            insideBlockedCells: 0,
            arenaKind);

        // 2. 脚本判可行走，但脚下或场地内部大面积物理地面缺失（Blocked，按拓扑与场地缓存，豁免降级 Voidzone 覆盖区）。
        var (insideBlockedCells, hasConnectedTriple) = GetOrCountInsideBlockedCells(in arena, floorGrid, nowSec, activeHazards);
        var playerInDegradedVoidzone = IsCoveredByDegradedVoidzone(playerXZ, nowSec, activeHazards);
        var isWalkableButMissing =
            hasConnectedTriple
            || (signedInside > PlayerOnMissingFloorMarginYalms
                && cellState == DynamicFloorCellState.Blocked
                && !playerInDegradedVoidzone);
        EvaluateTracker(
            ref _walkableMissing,
            isWalkableButMissing,
            nowSec,
            WalkableFloorMissingThresholdSec,
            KindScriptWalkableFloorMissing,
            dutyKey,
            stageId,
            playerXZ,
            signedInside,
            insideBlockedCells,
            arenaKind);

        // 3. 脚本 Composite 场地声明挖洞，但玩家正站在洞内实心物理地面上。
        var isCutoutButSolid = false;
        if (arena.Kind == ArenaBoundsKind.Composite && cellState == DynamicFloorCellState.Walkable)
        {
            var holes = arena.Holes;
            for (var i = 1; i < holes.Length; i++)
            {
                if (holes[i].SignedDistanceInside(playerXZ, applyPlayerInset: false) > CutoutSolidMarginYalms)
                {
                    isCutoutButSolid = true;
                    break;
                }
            }
        }
        EvaluateTracker(
            ref _cutoutSolid,
            isCutoutButSolid,
            nowSec,
            CutoutFloorSolidThresholdSec,
            KindScriptCutoutFloorSolid,
            dutyKey,
            stageId,
            playerXZ,
            signedInside,
            insideBlockedCells,
            arenaKind);

        _outsideSolidSustained = _outsideSolid.IsActive && (nowSec - _outsideSolid.StartSec) >= OutsideFloorSolidThresholdSec;
        _cutoutSolidSustained = _cutoutSolid.IsActive && (nowSec - _cutoutSolid.StartSec) >= CutoutFloorSolidThresholdSec;
    }

    private void EvaluateTracker(
        ref MismatchTracker tracker,
        bool active,
        float nowSec,
        float thresholdSec,
        string kind,
        string? dutyKey,
        string? stageId,
        Vector2 playerXZ,
        float signedInside,
        int insideBlockedCells,
        ArenaBoundsKind arenaKind)
    {
        if (!active)
        {
            tracker.IsActive = false;
            tracker.StartSec = 0f;
            return;
        }

        if (!tracker.IsActive)
        {
            tracker.IsActive = true;
            tracker.StartSec = nowSec;
            return;
        }

        var durationSec = nowSec - tracker.StartSec;
        if (durationSec < thresholdSec)
            return;

        if (tracker.HasLogged && (nowSec - tracker.LastLogSec) < CooldownSec)
            return;

        tracker.HasLogged = true;
        tracker.LastLogSec = nowSec;
        MismatchCount++;
        LastMismatchKind = kind;

        CombatLog.TrustArenaMismatch(
            kind,
            dutyKey,
            stageId,
            durationSec,
            playerXZ.X,
            playerXZ.Y,
            signedInside,
            insideBlockedCells,
            FormatArenaKind(arenaKind),
            src: nameof(ArenaPhysicsValidator));
    }

    private static string FormatArenaKind(ArenaBoundsKind kind) => kind switch
    {
        ArenaBoundsKind.Unbounded => nameof(ArenaBoundsKind.Unbounded),
        ArenaBoundsKind.Circle => nameof(ArenaBoundsKind.Circle),
        ArenaBoundsKind.Rect => nameof(ArenaBoundsKind.Rect),
        ArenaBoundsKind.ConvexPolygon => nameof(ArenaBoundsKind.ConvexPolygon),
        ArenaBoundsKind.Composite => nameof(ArenaBoundsKind.Composite),
        _ => kind.ToString(),
    };

    private (int Count, bool HasConnectedTriple) GetOrCountInsideBlockedCells(
        in ArenaBounds arena,
        DynamicFloorGrid floorGrid,
        float nowSec,
        ReadOnlySpan<HazardPrimitive> activeHazards)
    {
        var arenaHash = ComputeArenaHash(in arena);
        var voidzoneHash = ComputeDegradedVoidzoneHash(nowSec, activeHazards);
        if (_hasCachedInsideBlocked
            && _cachedTopologyVersion == floorGrid.TopologyVersion
            && _cachedTopologyHash == floorGrid.TopologyHash
            && _cachedArenaHash == arenaHash
            && _cachedVoidzoneHash == voidzoneHash)
        {
            return _cachedInsideBlockedCells;
        }

        InsideBlockedRecomputeCount++;
        _cachedInsideBlockedCells = CountInsideBlockedCells(in arena, floorGrid, nowSec, activeHazards);
        _hasCachedInsideBlocked = true;
        _cachedTopologyVersion = floorGrid.TopologyVersion;
        _cachedTopologyHash = floorGrid.TopologyHash;
        _cachedArenaHash = arenaHash;
        _cachedVoidzoneHash = voidzoneHash;
        return _cachedInsideBlockedCells;
    }

    private static (int Count, bool HasConnectedTriple) CountInsideBlockedCells(
        in ArenaBounds arena,
        DynamicFloorGrid floorGrid,
        float nowSec,
        ReadOnlySpan<HazardPrimitive> activeHazards)
    {
        if (floorGrid.BlockedCellCount == 0)
            return default;

        var raw = floorGrid.RawCells;
        Span<bool> insideBlocked = stackalloc bool[DynamicFloorGrid.CellCount];
        insideBlocked.Clear();
        var count = 0;
        for (var gz = 0; gz < DynamicFloorGrid.GridSide; gz++)
        {
            var row = gz * DynamicFloorGrid.GridSide;
            for (var gx = 0; gx < DynamicFloorGrid.GridSide; gx++)
            {
                if (raw[row + gx] != DynamicFloorCellState.Blocked)
                    continue;

                var center = floorGrid.GetCellCenter(gx, gz);
                if (arena.SignedDistanceInside(center, applyPlayerInset: false) <= InsideBlockedMarginYalms)
                    continue;
                if (IsCoveredByDegradedVoidzone(center, nowSec, activeHazards))
                    continue;
                insideBlocked[row + gx] = true;
                count++;
            }
        }
        return (count, count >= 3 && HasConnectedTriple(insideBlocked));
    }

    private static bool HasConnectedTriple(ReadOnlySpan<bool> blocked)
    {
        // 至少三个格子共边连通时，必有一个格子与其中两个共边。
        const int side = DynamicFloorGrid.GridSide;
        for (var i = 0; i < blocked.Length; i++)
        {
            if (!blocked[i])
                continue;
            var x = i % side;
            var neighbors = (x > 0 && blocked[i - 1] ? 1 : 0)
                + (x + 1 < side && blocked[i + 1] ? 1 : 0)
                + (i >= side && blocked[i - side] ? 1 : 0)
                + (i + side < blocked.Length && blocked[i + side] ? 1 : 0);
            if (neighbors >= 2)
                return true;
        }
        return false;
    }

    private static bool IsCoveredByDegradedVoidzone(Vector2 pointXZ, float nowSec, ReadOnlySpan<HazardPrimitive> activeHazards)
    {
        for (var i = 0; i < activeHazards.Length; i++)
        {
            ref readonly var h = ref activeHazards[i];
            if (h.Id < TileGridVoidzoneIdBase || h.Id >= TileGridVoidzoneIdEnd)
                continue;
            if (nowSec < h.StartSec || nowSec > h.EndSec)
                continue;
            if (h.SignedDistanceAt(pointXZ, nowSec) <= VoidzoneCoverMarginYalms)
                return true;
        }
        return false;
    }

    private static ulong ComputeDegradedVoidzoneHash(float nowSec, ReadOnlySpan<HazardPrimitive> activeHazards)
    {
        if (activeHazards.IsEmpty)
            return 0UL;

        const ulong basis = 14695981039346656037UL;
        const ulong prime = 1099511628211UL;
        var h = basis;
        var matched = 0;
        for (var i = 0; i < activeHazards.Length; i++)
        {
            ref readonly var hz = ref activeHazards[i];
            if (hz.Id < TileGridVoidzoneIdBase || hz.Id >= TileGridVoidzoneIdEnd)
                continue;
            if (nowSec < hz.StartSec || nowSec > hz.EndSec)
                continue;
            matched++;
            // 不纳入 StartSec/EndSec，避免地砖 Voidzone 每帧刷新 [nowSec, nowSec+1s] 时击穿缓存。
            h = (h ^ hz.Id) * prime;
            h = (h ^ unchecked((uint)BitConverter.SingleToInt32Bits(hz.Origin.X))) * prime;
            h = (h ^ unchecked((uint)BitConverter.SingleToInt32Bits(hz.Origin.Y))) * prime;
            h = (h ^ unchecked((uint)BitConverter.SingleToInt32Bits(hz.FacingRadians))) * prime;
            h = (h ^ unchecked((uint)BitConverter.SingleToInt32Bits(hz.Param1))) * prime;
            h = (h ^ unchecked((uint)BitConverter.SingleToInt32Bits(hz.Param2))) * prime;
            h = (h ^ unchecked((uint)BitConverter.SingleToInt32Bits(hz.Param3))) * prime;
        }
        return matched == 0 ? 0UL : (h == 0UL ? 1UL : h);
    }

    private static ulong ComputeArenaHash(in ArenaBounds arena)
    {
        const ulong basis = 14695981039346656037UL;
        var h = MixArenaNode(basis, in arena, depth: 0);
        return h == 0UL ? 1UL : h;
    }

    private static ulong MixArenaNode(ulong h, in ArenaBounds arena, int depth)
    {
        const ulong prime = 1099511628211UL;
        h = (h ^ (ulong)arena.Kind) * prime;
        h = (h ^ unchecked((uint)BitConverter.SingleToInt32Bits(arena.Center.X))) * prime;
        h = (h ^ unchecked((uint)BitConverter.SingleToInt32Bits(arena.Center.Y))) * prime;
        h = (h ^ unchecked((uint)BitConverter.SingleToInt32Bits(arena.Param1))) * prime;
        h = (h ^ unchecked((uint)BitConverter.SingleToInt32Bits(arena.Param2))) * prime;
        h = (h ^ unchecked((uint)BitConverter.SingleToInt32Bits(arena.RotationRadians))) * prime;
        h = (h ^ unchecked((uint)BitConverter.SingleToInt32Bits(arena.PlayerEdgeInsetYalms))) * prime;

        var verts = arena.Vertices;
        h = (h ^ (ulong)(uint)verts.Length) * prime;
        for (var i = 0; i < verts.Length; i++)
        {
            h = (h ^ unchecked((uint)BitConverter.SingleToInt32Bits(verts[i].X))) * prime;
            h = (h ^ unchecked((uint)BitConverter.SingleToInt32Bits(verts[i].Y))) * prime;
        }

        if (depth < 2)
        {
            var holes = arena.Holes;
            h = (h ^ (ulong)(uint)holes.Length) * prime;
            for (var i = 0; i < holes.Length; i++)
            {
                var hole = holes[i];
                h = MixArenaNode(h, in hole, depth + 1);
            }
        }
        return h;
    }

    private void ClearTimersOnly()
    {
        _outsideSolid.IsActive = false;
        _outsideSolid.StartSec = 0f;
        _walkableMissing.IsActive = false;
        _walkableMissing.StartSec = 0f;
        _cutoutSolid.IsActive = false;
        _cutoutSolid.StartSec = 0f;
        _outsideSolidSustained = false;
        _cutoutSolidSustained = false;
    }

    private struct MismatchTracker
    {
        public bool IsActive;
        public float StartSec;
        public bool HasLogged;
        public float LastLogSec;
    }
}
