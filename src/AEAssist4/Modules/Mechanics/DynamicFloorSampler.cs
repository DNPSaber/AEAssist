using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.Mechanics;

/// <summary>单帧动态地面采样诊断统计（纯值类型，零堆分配）。</summary>
public readonly record struct DynamicFloorFrameStats(
    int RaysIssued,
    int CellsUpdated,
    bool DiffEmitted,
    int DisappearedCells,
    int RestoredCells);

/// <summary>
/// 零分配脏地板探测合并器：在物理射线入队前去重并合并相邻脏格，避免重复探测同一单元格或碎片化抖动。
/// </summary>
public sealed class FloorDirtyCoalescer
{
    private readonly byte[] _dirtyMask = new byte[DynamicFloorGrid.CellCount];
    private readonly ushort[] _dirtyIndices = new ushort[DynamicFloorGrid.CellCount];
    private int _dirtyCount;

    /// <summary>当前待刷新的唯一脏格数量。</summary>
    public int PendingCount => _dirtyCount;

    /// <summary>累计去重丢弃的重复脏格提交次数。</summary>
    public int CoalescedDuplicateCount { get; private set; }

    /// <summary>最近一次刷新时合并出的 4-邻接连通簇数量。</summary>
    public int LastClusterCount { get; private set; }

    /// <summary>清空待刷新脏格与统计计数器。</summary>
    public void Reset()
    {
        for (var i = 0; i < _dirtyCount; i++)
            _dirtyMask[_dirtyIndices[i]] = 0;
        _dirtyCount = 0;
        CoalescedDuplicateCount = 0;
        LastClusterCount = 0;
    }

    /// <summary>登记一个待探测脏格（重复提交自动合并计数，零堆分配）。</summary>
    public bool MarkDirtyCell(int gx, int gz)
    {
        if ((uint)gx >= DynamicFloorGrid.GridSide || (uint)gz >= DynamicFloorGrid.GridSide)
            return false;

        var idx = (gz * DynamicFloorGrid.GridSide) + gx;
        if (_dirtyMask[idx] != 0)
        {
            CoalescedDuplicateCount++;
            return false;
        }

        _dirtyMask[idx] = 1;
        _dirtyIndices[_dirtyCount++] = (ushort)idx;
        return true;
    }

    /// <summary>批量登记矩形区域内的脏格（重复自动去重）。</summary>
    public int MarkDirtyRect(int minX, int minZ, int maxX, int maxZ)
    {
        var x0 = Math.Max(0, minX);
        var z0 = Math.Max(0, minZ);
        var x1 = Math.Min(DynamicFloorGrid.GridSide - 1, maxX);
        var z1 = Math.Min(DynamicFloorGrid.GridSide - 1, maxZ);
        var added = 0;
        for (var gz = z0; gz <= z1; gz++)
        {
            for (var gx = x0; gx <= x1; gx++)
            {
                if (MarkDirtyCell(gx, gz))
                    added++;
            }
        }
        return added;
    }

    /// <summary>将合并后的唯一脏格按簇统计并刷新输出至目标缓冲（返回写入数量，零堆分配）。</summary>
    public int FlushTo(Span<ushort> destination)
    {
        var clusterCount = 0;
        var toFlush = Math.Min(_dirtyCount, destination.Length);
        for (var i = 0; i < toFlush; i++)
        {
            var idx = _dirtyIndices[i];
            var gx = idx % DynamicFloorGrid.GridSide;
            var gz = idx / DynamicFloorGrid.GridSide;
            var hasPriorNeighbor =
                (gx > 0 && _dirtyMask[idx - 1] == 2)
                || (gz > 0 && _dirtyMask[idx - DynamicFloorGrid.GridSide] == 2)
                || (gx + 1 < DynamicFloorGrid.GridSide && _dirtyMask[idx + 1] == 2)
                || (gz + 1 < DynamicFloorGrid.GridSide && _dirtyMask[idx + DynamicFloorGrid.GridSide] == 2);
            if (!hasPriorNeighbor)
                clusterCount++;

            _dirtyMask[idx] = 2;
            destination[i] = idx;
        }

        for (var i = 0; i < toFlush; i++)
            _dirtyMask[_dirtyIndices[i]] = 0;
        var remaining = _dirtyCount - toFlush;
        if (remaining > 0)
            Array.Copy(_dirtyIndices, toFlush, _dirtyIndices, 0, remaining);
        _dirtyCount = remaining;
        LastClusterCount = clusterCount;
        return toFlush;
    }
}

/// <summary>
/// 动态地面物理拓扑采样器（单线程、热路径零堆分配）：
/// 驱动 <see cref="IMemApiCollision"/> 按每帧射线与耗时预算填充 <see cref="DynamicFloorGrid"/>，
/// 支持有限场地全量/事件重采样、无界场地 BFS 洪水填充防跳崖、<c>MapEffect</c> 延迟二次校验与 <c>trust.terrain.diff</c> 日志输出。
/// </summary>
public sealed class DynamicFloorSampler
{
    /// <summary>每帧默认最大物理射线探测预算。</summary>
    public const int DefaultMaxRaysPerFrame = 180;

    /// <summary>每帧默认最大 CPU 耗时预算（微秒）。</summary>
    public const long MaxFrameBudgetUs = 350L;

    /// <summary>收到 <c>MapEffect</c> 后延迟二次校验波次的间隔（秒，兼容动画延迟开关碰撞体）。</summary>
    public const float DelayedMapEffectVerifySec = 0.25f;

    /// <summary>触发整张网格失效重置的玩家垂直高度变化阈值（yalms）。</summary>
    public const float ElevationResetDeltaYalms = 2.0f;

    /// <summary>无界场地触发滚动重锚定的水平偏移阈值（yalms）。</summary>
    public const float UnboundedReanchorDistYalms = 12.0f;

    private const float ArenaReanchorDeltaYalms = 1.0f;
    private const float ElevationProbeIntervalSec = 0.15f;
    private const float FloorProbeUpYalms = 1.5f;
    private const float MidWaveConnectivityIntervalSec = 0.20f;
    private const float MapEffectResampleCooldownSec = 0.75f;
    private const int MapEffectRingCapacity = 16;
    private const int UnboundedResampleBorderCells = 2;
    private const uint DirectorUpdateArenaChange = 0x8000000Du;
    private const uint DirectorUpdateBarrierOpen = 0x40000001u;
    private const uint DirectorUpdateBarrierClose = 0x40000006u;
    private const byte BarrierPosXQueuedBit = 1 << 0;
    private const byte BarrierPosZQueuedBit = 1 << 1;
    private const byte BarrierPosXCheckedBit = 1 << 2;
    private const byte BarrierPosZCheckedBit = 1 << 3;

    private readonly IMemApiCollision? _collision;
    private readonly DynamicFloorGrid _grid;
    private readonly IComputeClock? _computeClock;

    private readonly ushort[] _probeQueue = new ushort[DynamicFloorGrid.CellCount];
    private readonly byte[] _probeQueued = new byte[DynamicFloorGrid.CellCount];
    private readonly FloorDirtyCoalescer _dirtyCoalescer = new();
    private readonly ushort[] _dirtyFlushScratch = new ushort[DynamicFloorGrid.CellCount];
    private readonly byte[] _resampleDilationScratch = new byte[DynamicFloorGrid.CellCount];
    private readonly ushort[] _barrierQueue = new ushort[DynamicFloorGrid.CellCount * 2];
    private readonly ushort[] _barrierQueueScratch = new ushort[DynamicFloorGrid.CellCount * 2];
    private readonly byte[] _barrierEdgeState = new byte[DynamicFloorGrid.CellCount];
    private readonly DynamicFloorCellState[] _diffBeforeCells = new DynamicFloorCellState[DynamicFloorGrid.CellCount];
    private readonly TerrainMapEffectEntry[] _recentMapEffects = new TerrainMapEffectEntry[MapEffectRingCapacity];

    private int _probeQueueHead;
    private int _probeQueueCount;
    private int _barrierQueueHead;
    private int _barrierQueueCount;
    private int _recentMapEffectCount;
    private int _recentMapEffectWriteIdx;

    private bool _hasReferenceY;
    private float _referenceY;
    private float _lastElevationProbeSec = float.NegativeInfinity;
    private bool _anchoredToBoundedArena;
    private Vector2 _lastBoundedCenterXZ;
    private ulong _lastBoundedArenaFingerprint;

    private bool _delayedVerifyPending;
    private float _delayedVerifyScheduledAtSec;
    private float _delayedVerifyAtSec;
    private bool _waveInProgress;
    private bool _pendingResampleAfterWave;
    private bool _emitDiffOnWaveComplete;
    private bool _diffSnapshotArmed;
    private bool _hasStateFlipSinceConnectivity;
    private float _lastConnectivitySec = float.NegativeInfinity;
    private float _lastMapEffectResampleSec = float.NegativeInfinity;
    private bool _hadUnboundedFrontierShift;
    private bool _unboundedSeedPending;
    private bool _unboundedSeedTried3x3;
    private Vector2 _unboundedSeedCenterXZ;

    private DynamicFloorFrameStats _lastFrameStats;

    /// <summary>构造动态地面物理拓扑采样器。</summary>
    public DynamicFloorSampler(IMemApiCollision? collision, DynamicFloorGrid grid, IComputeClock? computeClock = null)
    {
        _collision = collision;
        _grid = grid ?? throw new ArgumentNullException(nameof(grid));
        _computeClock = computeClock;
    }

    /// <summary>采样器维护的动态地面物理拓扑网格。</summary>
    public DynamicFloorGrid Grid => _grid;

    /// <summary>底层物理碰撞射线接口当前是否可用。</summary>
    public bool IsCollisionAvailable => _collision is { IsAvailable: true };

    /// <summary>最近一帧的采样统计读数。</summary>
    public DynamicFloorFrameStats LastFrameStats => _lastFrameStats;

    /// <summary>关联的零分配脏格合并器（用于合并重复/相邻地板重采样请求）。</summary>
    public FloorDirtyCoalescer DirtyCoalescer => _dirtyCoalescer;

    /// <summary>清空采样队列、缓存事件、差异基线与底层网格状态。</summary>
    public void Reset()
    {
        ClearProbeQueue();
        _dirtyCoalescer.Reset();
        ClearBarrierQueueAndState();
        Array.Clear(_diffBeforeCells);
        Array.Clear(_recentMapEffects);
        _recentMapEffectCount = 0;
        _recentMapEffectWriteIdx = 0;
        _hasReferenceY = false;
        _referenceY = 0f;
        _lastElevationProbeSec = float.NegativeInfinity;
        _anchoredToBoundedArena = false;
        _lastBoundedCenterXZ = Vector2.Zero;
        _lastBoundedArenaFingerprint = 0UL;
        _delayedVerifyPending = false;
        _delayedVerifyScheduledAtSec = 0f;
        _delayedVerifyAtSec = 0f;
        _waveInProgress = false;
        _pendingResampleAfterWave = false;
        _emitDiffOnWaveComplete = false;
        _diffSnapshotArmed = false;
        _hasStateFlipSinceConnectivity = false;
        _lastConnectivitySec = float.NegativeInfinity;
        _lastMapEffectResampleSec = float.NegativeInfinity;
        _hadUnboundedFrontierShift = false;
        _unboundedSeedPending = false;
        _unboundedSeedTried3x3 = false;
        _unboundedSeedCenterXZ = Vector2.Zero;
        _lastFrameStats = default;
        _grid.Reset();
    }

    /// <summary>单帧推进锚点管理、事件触发、预算制物理射线探测、连通性重算与差分日志上报。</summary>
    public void UpdateFrame(
        in CombatFrame frame,
        in ArenaBounds arena,
        Vector3 playerPos3D,
        float nowSec,
        string? dutyKey,
        string? stageId,
        bool didResetRun,
        bool stageChanged)
    {
        _lastFrameStats = default;

        if (_collision is not { IsAvailable: true })
        {
            if (_grid.HasData || _grid.HasAnchor || _probeQueueCount > 0 || _delayedVerifyPending)
                Reset();
            return;
        }

        if (!float.IsFinite(playerPos3D.X) || !float.IsFinite(playerPos3D.Y) || !float.IsFinite(playerPos3D.Z))
            return;

        // 从帧首（早期退出之后）即起算微秒预算，将高度探针、锚点平移与队列装配开销一并计入 MaxFrameBudgetUs。
        var startUs = _computeClock?.ElapsedMicroseconds ?? 0L;

        if (didResetRun)
            Reset();

        var playerXZ = new Vector2(playerPos3D.X, playerPos3D.Z);
        var elevationDelta = playerPos3D.Y - _referenceY;
        var crossedElevationThreshold = _hasReferenceY && MathF.Abs(elevationDelta) > ElevationResetDeltaYalms;
        var hasPlayerCell = _grid.TryWorldToCell(playerXZ, out _, out _);
        var underfootCell = hasPlayerCell ? _grid.GetCellState(playerXZ) : DynamicFloorCellState.Unknown;
        var isBoundedRampBlocked = !arena.IsUnbounded
            && (underfootCell != DynamicFloorCellState.Walkable
                || (_grid.HasData && _grid.WalkableCellCount == 0));
        var isUnboundedRampBlocked = arena.IsUnbounded && !_anchoredToBoundedArena
            && underfootCell != DynamicFloorCellState.Walkable
            && MathF.Abs(elevationDelta) >= 0.5f;
        // Above the old probe ceiling, even a walkable cell on unbounded ramps or a blocked/empty bounded arena can belong to a stale lower reference plane.
        var verifyRampUnderfoot = _hasReferenceY && !crossedElevationThreshold
            && (elevationDelta > FloorProbeUpYalms || isUnboundedRampBlocked)
            && ((arena.IsUnbounded && !_anchoredToBoundedArena) || isBoundedRampBlocked)
            && frame.Player.IsDead == false && frame.Encounter.IsBetweenAreas != true
            && hasPlayerCell;
        var rampRaysIssued = 0;

        // 垂直高度突变超阈值时先节流探测脚下地面：滞空（击退/跳板/跳跃）期间不以空中 Y 重置网格，仅真实落地到新高度平面后重置。
        if (crossedElevationThreshold || verifyRampUnderfoot)
        {
            if (nowSec - _lastElevationProbeSec >= ElevationProbeIntervalSec || nowSec < _lastElevationProbeSec)
            {
                _lastElevationProbeSec = nowSec;
                rampRaysIssued = verifyRampUnderfoot ? 1 : 0;
                if (_collision.TryProbeFloor(playerXZ, playerPos3D.Y, out var groundedHit,
                        probeUpYalms: verifyRampUnderfoot ? 0.05f : FloorProbeUpYalms,
                        maxDropYalms: verifyRampUnderfoot ? 0.2f : ElevationResetDeltaYalms))
                {
                    var rampGroundConfirmed = elevationDelta > FloorProbeUpYalms
                        ? groundedHit.Point.Y - _referenceY > FloorProbeUpYalms
                        : MathF.Abs(groundedHit.Point.Y - _referenceY) >= 0.5f;
                    var shouldReanchor = verifyRampUnderfoot
                        ? (rampGroundConfirmed && MathF.Abs(playerPos3D.Y - groundedHit.Point.Y) <= 0.2f)
                        : MathF.Abs(groundedHit.Point.Y - _referenceY) > ElevationResetDeltaYalms;
                    if (shouldReanchor)
                    {
                        Reset();
                        _hasReferenceY = true;
                        _referenceY = groundedHit.Point.Y;
                    }
                }
            }
        }
        else
        {
            _lastElevationProbeSec = float.NegativeInfinity;
        }

        if (!_hasReferenceY)
        {
            _hasReferenceY = true;
            _referenceY = playerPos3D.Y;
        }

        var startedNewWave = false;
        var forceConnectivityRecompute = false;

        // 锚定策略：常规有限场地固定锚定场地中心；同中心形状/半径/挖洞变更即时触发重扫；超大型有限场地按玩家位置在场内滚动锚定并保留重叠区；无界场地以玩家为中心滚动。
        if (!arena.IsUnbounded)
        {
            var desiredBoundedCenter = ComputeBoundedAnchorCenter(in arena, playerXZ, out var isOversizedBounded);
            var arenaFingerprint = ComputeBoundedArenaFingerprint(in arena);
            var centerChanged = !_anchoredToBoundedArena
                || !_grid.HasAnchor
                || Vector2.Distance(arena.Center, _lastBoundedCenterXZ) > ArenaReanchorDeltaYalms;
            if (centerChanged)
            {
                // 进入或切换有限首领场地时先探测玩家脚下真实着地高度并同步 _referenceY，
                // 避免跨台阶进场（如 +1.7y 落在 (1.5y, 2.0y] 死区）沿用旧走廊高度把整张首领场地全扫成 Blocked。
                if (frame.Player.IsDead == false && frame.Encounter.IsBetweenAreas != true)
                {
                    rampRaysIssued++;
                    if (_collision.TryProbeFloor(playerXZ, playerPos3D.Y, out var entryHit, probeUpYalms: 0.05f, maxDropYalms: 0.5f))
                    {
                        _hasReferenceY = true;
                        _referenceY = entryHit.Point.Y;
                    }
                }

                _grid.SetAnchorCenteredAt(desiredBoundedCenter, _referenceY, preserveOverlap: false);
                ClearProbeQueue();
                ClearBarrierQueueAndState();
                _diffSnapshotArmed = false;
                _emitDiffOnWaveComplete = false;
                _delayedVerifyPending = false;
                _delayedVerifyScheduledAtSec = 0f;
                _pendingResampleAfterWave = false;
                _lastMapEffectResampleSec = float.NegativeInfinity;
                _unboundedSeedPending = false;
                _unboundedSeedTried3x3 = false;
                _recentMapEffectCount = 0;
                _recentMapEffectWriteIdx = 0;
                _anchoredToBoundedArena = true;
                _lastBoundedCenterXZ = arena.Center;
                _lastBoundedArenaFingerprint = arenaFingerprint;
                EnqueueBoundedArenaScan(in arena, playerXZ);
                startedNewWave = _probeQueueCount > 0;
            }
            else if (arenaFingerprint != _lastBoundedArenaFingerprint)
            {
                _lastBoundedArenaFingerprint = arenaFingerprint;
                if (Vector2.Distance(desiredBoundedCenter, _grid.CenterXZ) > ArenaReanchorDeltaYalms)
                {
                    var prevOrigin = _grid.AnchorOriginMinXZ;
                    _grid.SetAnchorCenteredAt(desiredBoundedCenter, _referenceY, preserveOverlap: true);
                    var nextOrigin = _grid.AnchorOriginMinXZ;
                    var shiftX = (int)MathF.Round((nextOrigin.X - prevOrigin.X) / DynamicFloorGrid.CellSizeYalms);
                    var shiftZ = (int)MathF.Round((nextOrigin.Y - prevOrigin.Y) / DynamicFloorGrid.CellSizeYalms);
                    ShiftBarrierEdgeState(shiftX, shiftZ);
                }
                ClearProbeQueue();
                ClearCellsOutsideBoundedArena(in arena);
                ResetBarrierCheckedFlags();
                _diffSnapshotArmed = false;
                _emitDiffOnWaveComplete = false;
                EnqueueBoundedArenaScan(in arena, playerXZ);
                forceConnectivityRecompute = true;
                startedNewWave = _probeQueueCount > 0 || _barrierQueueCount > 0;
            }
            else if (isOversizedBounded && Vector2.Distance(desiredBoundedCenter, _grid.CenterXZ) > UnboundedReanchorDistYalms)
            {
                var prevOrigin = _grid.AnchorOriginMinXZ;
                _grid.SetAnchorCenteredAt(desiredBoundedCenter, _referenceY, preserveOverlap: true);
                var nextOrigin = _grid.AnchorOriginMinXZ;
                var shiftX = (int)MathF.Round((nextOrigin.X - prevOrigin.X) / DynamicFloorGrid.CellSizeYalms);
                var shiftZ = (int)MathF.Round((nextOrigin.Y - prevOrigin.Y) / DynamicFloorGrid.CellSizeYalms);
                ShiftBarrierEdgeState(shiftX, shiftZ);
                ClearProbeQueue();
                _diffSnapshotArmed = false;
                _emitDiffOnWaveComplete = false;
                EnqueueBoundedUnknownScan(in arena, playerXZ);
                forceConnectivityRecompute = true;
                startedNewWave = _probeQueueCount > 0 || _barrierQueueCount > 0;
            }
        }
        else
        {
            if (_anchoredToBoundedArena || !_grid.HasAnchor)
            {
                _grid.SetAnchorCenteredAt(playerXZ, _referenceY, preserveOverlap: false);
                ClearProbeQueue();
                ClearBarrierQueueAndState();
                _diffSnapshotArmed = false;
                _emitDiffOnWaveComplete = false;
                _delayedVerifyPending = false;
                _delayedVerifyScheduledAtSec = 0f;
                _pendingResampleAfterWave = false;
                _lastMapEffectResampleSec = float.NegativeInfinity;
                _recentMapEffectCount = 0;
                _recentMapEffectWriteIdx = 0;
                _anchoredToBoundedArena = false;
                _lastBoundedCenterXZ = Vector2.Zero;
                _lastBoundedArenaFingerprint = 0UL;
                EnqueueUnboundedSeed(playerXZ);
                startedNewWave = _probeQueueCount > 0;
            }
            else if (Vector2.Distance(playerXZ, _grid.CenterXZ) > UnboundedReanchorDistYalms)
            {
                var prevOrigin = _grid.AnchorOriginMinXZ;
                _grid.SetAnchorCenteredAt(playerXZ, _referenceY, preserveOverlap: true);
                var nextOrigin = _grid.AnchorOriginMinXZ;
                var shiftX = (int)MathF.Round((nextOrigin.X - prevOrigin.X) / DynamicFloorGrid.CellSizeYalms);
                var shiftZ = (int)MathF.Round((nextOrigin.Y - prevOrigin.Y) / DynamicFloorGrid.CellSizeYalms);
                ShiftBarrierEdgeState(shiftX, shiftZ);
                ClearProbeQueue();
                // 锚点平移后旧基线索引已错位，放弃本次差分比对，并强制重算平移后的连通性。
                _diffSnapshotArmed = false;
                _emitDiffOnWaveComplete = false;
                EnqueueUnboundedFrontierCells(playerXZ);
                _hadUnboundedFrontierShift = true;
                forceConnectivityRecompute = true;
                startedNewWave = _probeQueueCount > 0 || _barrierQueueCount > 0;
            }
            else if (_probeQueueCount == 0
                && frame.Player.IsDead == false && frame.Encounter.IsBetweenAreas != true
                && _grid.TryWorldToCell(playerXZ, out var selfGx, out var selfGz)
                && _grid.GetCellState(selfGx, selfGz) == DynamicFloorCellState.Unknown)
            {
                // 玩家落脚格仍为未采样 Unknown 且当前无探测队列时立即补种，避免站定后脚下格永久停留在 Unknown。
                EnqueueUnboundedSeed(playerXZ);
                startedNewWave = _probeQueueCount > 0;
            }
        }

        // 检测本帧 MapEffect / LegacyMapEffect 地形变化事件（波次进行中仅合并排期；装饰性高频 MapEffect 经冷却合并）。
        var hasMapEffect = CollectMapEffects(frame.Events.Events.Span, out var hasTerrainDirectorUpdate);
        if (hasMapEffect)
        {
            ArmDiffSnapshotIfNeeded();
            _emitDiffOnWaveComplete = true;
            _delayedVerifyPending = true;
            _delayedVerifyScheduledAtSec = nowSec;
            _delayedVerifyAtSec = nowSec + DelayedMapEffectVerifySec;
            var canImmediateResample = hasTerrainDirectorUpdate
                || nowSec - _lastMapEffectResampleSec >= MapEffectResampleCooldownSec
                || nowSec < _lastMapEffectResampleSec;
            if (!_waveInProgress && canImmediateResample)
            {
                _lastMapEffectResampleSec = nowSec;
                ResetBarrierCheckedFlags();
                EnqueueResampleWave(in arena, playerXZ);
                startedNewWave = startedNewWave || _probeQueueCount > 0;
            }
            else if (_waveInProgress && canImmediateResample)
            {
                _pendingResampleAfterWave = true;
            }
            else
            {
                // 冷却期（含波次进行中处于冷却的事件与非波次冷却事件）：非波次不得置 _pendingResampleAfterWave 被同帧消费绕过冷却，
                // 波次中冷却事件也不连锁 _pendingResampleAfterWave 造成背靠背重扫；统一由延迟二次校验在冷却后合并执行。
                _delayedVerifyAtSec = MathF.Max(
                    nowSec + DelayedMapEffectVerifySec,
                    _lastMapEffectResampleSec + MapEffectResampleCooldownSec);
            }
        }
        else if (stageChanged)
        {
            if (!_waveInProgress)
            {
                _lastMapEffectResampleSec = nowSec;
                ResetBarrierCheckedFlags();
                EnqueueResampleWave(in arena, playerXZ);
                _pendingResampleAfterWave = false;
                startedNewWave = startedNewWave || _probeQueueCount > 0;
            }
            else
            {
                _pendingResampleAfterWave = true;
            }
        }

        // 预约二次校验波次防时钟回退（回放/测试复位导致 nowSec 倒流时重排相对延迟）。
        if (_delayedVerifyPending && float.IsFinite(nowSec) && nowSec < _delayedVerifyScheduledAtSec)
        {
            _delayedVerifyScheduledAtSec = nowSec;
            _delayedVerifyAtSec = nowSec + DelayedMapEffectVerifySec;
        }

        // 预约二次校验波次到期（兼容动画延迟开关碰撞体；波次进行中延后至波次结束执行）。
        if (_delayedVerifyPending && nowSec >= _delayedVerifyAtSec)
        {
            _delayedVerifyPending = false;
            ArmDiffSnapshotIfNeeded();
            _emitDiffOnWaveComplete = true;
            if (_waveInProgress)
            {
                _pendingResampleAfterWave = true;
            }
            else
            {
                _lastMapEffectResampleSec = nowSec;
                ResetBarrierCheckedFlags();
                EnqueueResampleWave(in arena, playerXZ);
                startedNewWave = startedNewWave || _probeQueueCount > 0;
            }
        }

        if (!_waveInProgress && _pendingResampleAfterWave && !startedNewWave)
        {
            _pendingResampleAfterWave = false;
            _lastMapEffectResampleSec = nowSec;
            ArmDiffSnapshotIfNeeded();
            _emitDiffOnWaveComplete = true;
            ResetBarrierCheckedFlags();
            EnqueueResampleWave(in arena, playerXZ);
            startedNewWave = _probeQueueCount > 0;
        }

        if (startedNewWave)
            _waveInProgress = true;

        // 无待探测格与空气墙边时仅记录本帧可能发生的坡面复核（平移帧仍重算连通性）。
        if (_probeQueueCount == 0 && _barrierQueueCount == 0)
        {
            _lastFrameStats = new DynamicFloorFrameStats(rampRaysIssued, 0, false, 0, 0);
            if (forceConnectivityRecompute)
            {
                _grid.RecomputeConnectivity(playerXZ, arena.IsUnbounded);
                _hasStateFlipSinceConnectivity = false;
                _lastConnectivitySec = nowSec;
            }
            return;
        }

        var raysIssued = rampRaysIssued;
        var cellsUpdated = 0;
        var barriersUpdated = 0;
        var hadDataBeforeProbes = _grid.HasData;
        var isUnbounded = arena.IsUnbounded;

        while (_probeQueueCount > 0 && raysIssued < DefaultMaxRaysPerFrame)
        {
            if (_computeClock is not null && raysIssued > 0 && (_computeClock.ElapsedMicroseconds - startUs) >= MaxFrameBudgetUs)
                break;

            var idx = DequeueCell();
            var gx = idx % DynamicFloorGrid.GridSide;
            var gz = idx / DynamicFloorGrid.GridSide;
            var cellCenter = _grid.GetCellCenter(gx, gz);
            var prevState = _grid.GetCellState(gx, gz);

            raysIssued++;
            var hasFloor = _collision.TryProbeFloor(cellCenter, _referenceY, out var hit, probeUpYalms: FloorProbeUpYalms);
            var nextState = hasFloor ? DynamicFloorCellState.Walkable : DynamicFloorCellState.Blocked;
            var nextY = hasFloor ? hit.Point.Y : 0f;

            if (prevState != nextState || (hasFloor && MathF.Abs(_grid.GetFloorY(gx, gz) - nextY) > 0.05f))
            {
                if (prevState != nextState
                    && (prevState != DynamicFloorCellState.Unknown || nextState == DynamicFloorCellState.Blocked))
                {
                    _hasStateFlipSinceConnectivity = true;
                }

                _grid.SetCellState(gx, gz, nextState, nextY);
                cellsUpdated++;
            }

            if (hasFloor)
            {
                _unboundedSeedPending = false;
                if (isUnbounded)
                    EnqueueUnknownNeighbors8(gx, gz);

                EnqueueBarrierNeighbors(gx, gz);
            }
            else if (_probeQueueCount == 0 && isUnbounded && _unboundedSeedPending && !_unboundedSeedTried3x3 && _grid.WalkableCellCount == 0)
            {
                // 初始十字 5 格全未命中时扩大 3×3 种子重试，避免因站在缝隙/边缘把整图锁死。
                _unboundedSeedTried3x3 = true;
                EnqueueUnboundedSeed3x3(_unboundedSeedCenterXZ);
            }
        }

        // 若地板探测已全部完成且本帧尚有预算，继续探测待检空气墙边（涵盖台阶与平地）。
        while (_probeQueueCount == 0 && _barrierQueueCount > 0 && raysIssued < DefaultMaxRaysPerFrame)
        {
            if (_computeClock is not null && raysIssued > 0 && (_computeClock.ElapsedMicroseconds - startUs) >= MaxFrameBudgetUs)
                break;

            var packed = DequeueBarrierEdge();
            var idx = packed >> 1;
            var isPosZ = (packed & 1) != 0;
            var gx = idx % DynamicFloorGrid.GridSide;
            var gz = idx / DynamicFloorGrid.GridSide;
            var nx = isPosZ ? gx : gx + 1;
            var nz = isPosZ ? gz + 1 : gz;
            if ((uint)nx >= DynamicFloorGrid.GridSide || (uint)nz >= DynamicFloorGrid.GridSide)
                continue;

            var checkBit = isPosZ ? BarrierPosZCheckedBit : BarrierPosXCheckedBit;
            _barrierEdgeState[idx] |= checkBit;

            if (_grid.GetCellState(gx, gz) != DynamicFloorCellState.Walkable
                || _grid.GetCellState(nx, nz) != DynamicFloorCellState.Walkable)
            {
                continue;
            }

            var cellY = _grid.GetFloorY(gx, gz);
            var neighborY = _grid.GetFloorY(nx, nz);
            // 始终以相邻两格中较高地面为基准加腰高发射水平射线，避开台阶踢脚板/斜坡立面误判为墙。
            var refY = MathF.Max(cellY, neighborY);
            var wallMask = isPosZ ? FloorWallMask.PosZ : FloorWallMask.PosX;
            var wasBlocked = (_grid.WallMasks[idx] & wallMask) != 0;

            raysIssued++;
            var blocked = _collision.TryProbeHorizontalBarrier(
                _grid.GetCellCenter(gx, gz),
                _grid.GetCellCenter(nx, nz),
                refY,
                out _);
            _grid.SetBarrierBetween(gx, gz, nx, nz, blocked);
            if (blocked != wasBlocked)
            {
                barriersUpdated++;
                if (_grid.HasCompletedInitialScan)
                    _hasStateFlipSinceConnectivity = true;
            }
        }

        // 若本帧末尾地板队列已空但初始无界 5 格全未命中，扩大 3×3 种子重试（不提前结束波次）。
        if (_probeQueueCount == 0 && isUnbounded && _unboundedSeedPending && !_unboundedSeedTried3x3 && _grid.WalkableCellCount == 0)
        {
            _unboundedSeedTried3x3 = true;
            EnqueueUnboundedSeed3x3(_unboundedSeedCenterXZ);
        }

        var waveFinished = _probeQueueCount == 0 && _barrierQueueCount == 0;
        var shouldRecomputeConnectivity = forceConnectivityRecompute
            || (waveFinished && (_waveInProgress || cellsUpdated > 0 || barriersUpdated > 0))
            || (!hadDataBeforeProbes && (cellsUpdated > 0 || barriersUpdated > 0))
            || (_hasStateFlipSinceConnectivity
                && (nowSec - _lastConnectivitySec >= MidWaveConnectivityIntervalSec || nowSec < _lastConnectivitySec));
        if (shouldRecomputeConnectivity)
        {
            _grid.RecomputeConnectivity(playerXZ, isUnbounded);
            _hasStateFlipSinceConnectivity = false;
            _lastConnectivitySec = nowSec;
        }

        var diffEmitted = false;
        var disappearedCells = 0;
        var restoredCells = 0;

        if (waveFinished && _waveInProgress)
        {
            _waveInProgress = false;
            _hadUnboundedFrontierShift = false;
            _grid.HasCompletedInitialScan = true;

            if (_emitDiffOnWaveComplete)
            {
                _emitDiffOnWaveComplete = false;
                if (_diffSnapshotArmed)
                {
                    diffEmitted = ComputeAndEmitDiff(
                        dutyKey,
                        stageId,
                        out disappearedCells,
                        out restoredCells);
                }

                // 若仍有预约二次校验或待执行重采样波次，刷新当前基线并保留事件上下文，避免重复上报或丢失 diff。
                if (_delayedVerifyPending || _pendingResampleAfterWave)
                {
                    SnapshotBeforeCells();
                }
                else
                {
                    _diffSnapshotArmed = false;
                    _recentMapEffectCount = 0;
                    _recentMapEffectWriteIdx = 0;
                }
            }
        }
        else if (_hadUnboundedFrontierShift && (cellsUpdated > 0 || barriersUpdated > 0))
        {
            // 平移过程中保持及时更新连通性。
            _grid.HasCompletedInitialScan = true;
        }

        _lastFrameStats = new DynamicFloorFrameStats(
            RaysIssued: raysIssued,
            CellsUpdated: cellsUpdated,
            DiffEmitted: diffEmitted,
            DisappearedCells: disappearedCells,
            RestoredCells: restoredCells);
    }

    private void EnqueueBarrierNeighbors(int gx, int gz)
    {
        if (gx + 1 < DynamicFloorGrid.GridSide && _grid.GetCellState(gx + 1, gz) == DynamicFloorCellState.Walkable)
            EnqueueBarrierEdge(gx, gz, isPosZ: false);
        if (gx - 1 >= 0 && _grid.GetCellState(gx - 1, gz) == DynamicFloorCellState.Walkable)
            EnqueueBarrierEdge(gx - 1, gz, isPosZ: false);
        if (gz + 1 < DynamicFloorGrid.GridSide && _grid.GetCellState(gx, gz + 1) == DynamicFloorCellState.Walkable)
            EnqueueBarrierEdge(gx, gz, isPosZ: true);
        if (gz - 1 >= 0 && _grid.GetCellState(gx, gz - 1) == DynamicFloorCellState.Walkable)
            EnqueueBarrierEdge(gx, gz - 1, isPosZ: true);
    }

    private void EnqueueBarrierEdge(int gx, int gz, bool isPosZ)
    {
        if ((uint)gx >= DynamicFloorGrid.GridSide || (uint)gz >= DynamicFloorGrid.GridSide)
            return;

        var idx = (gz * DynamicFloorGrid.GridSide) + gx;
        var queuedBit = isPosZ ? BarrierPosZQueuedBit : BarrierPosXQueuedBit;
        var checkedBit = isPosZ ? BarrierPosZCheckedBit : BarrierPosXCheckedBit;
        var state = _barrierEdgeState[idx];
        if ((state & (queuedBit | checkedBit)) != 0 || _barrierQueueCount >= _barrierQueue.Length)
            return;

        _barrierEdgeState[idx] = (byte)(state | queuedBit);
        var tail = (_barrierQueueHead + _barrierQueueCount) % _barrierQueue.Length;
        _barrierQueue[tail] = (ushort)((idx << 1) | (isPosZ ? 1 : 0));
        _barrierQueueCount++;
    }

    private ushort DequeueBarrierEdge()
    {
        var packed = _barrierQueue[_barrierQueueHead];
        _barrierQueueHead = (_barrierQueueHead + 1) % _barrierQueue.Length;
        _barrierQueueCount--;
        var idx = packed >> 1;
        var isPosZ = (packed & 1) != 0;
        var queuedBit = isPosZ ? BarrierPosZQueuedBit : BarrierPosXQueuedBit;
        _barrierEdgeState[idx] = (byte)(_barrierEdgeState[idx] & ~queuedBit);
        return packed;
    }

    private void ResetBarrierCheckedFlags()
    {
        const byte keepMask = BarrierPosXQueuedBit | BarrierPosZQueuedBit;
        for (var i = 0; i < _barrierEdgeState.Length; i++)
            _barrierEdgeState[i] = (byte)(_barrierEdgeState[i] & keepMask);
    }

    private void ClearBarrierQueueAndState()
    {
        _barrierQueueHead = 0;
        _barrierQueueCount = 0;
        Array.Clear(_barrierEdgeState);
    }

    private void ShiftBarrierEdgeState(int shiftX, int shiftZ)
    {
        if (shiftX == 0 && shiftZ == 0)
            return;

        if (Math.Abs(shiftX) >= DynamicFloorGrid.GridSide || Math.Abs(shiftZ) >= DynamicFloorGrid.GridSide)
        {
            ClearBarrierQueueAndState();
            return;
        }

        var prevQueueCount = _barrierQueueCount;
        for (var i = 0; i < prevQueueCount; i++)
            _barrierQueueScratch[i] = _barrierQueue[(_barrierQueueHead + i) % _barrierQueue.Length];

        _barrierQueueHead = 0;
        _barrierQueueCount = 0;
        const byte checkedMask = BarrierPosXCheckedBit | BarrierPosZCheckedBit;
        var startZ = shiftZ >= 0 ? 0 : DynamicFloorGrid.GridSide - 1;
        var endZ = shiftZ >= 0 ? DynamicFloorGrid.GridSide : -1;
        var stepZ = shiftZ >= 0 ? 1 : -1;
        var startX = shiftX >= 0 ? 0 : DynamicFloorGrid.GridSide - 1;
        var endX = shiftX >= 0 ? DynamicFloorGrid.GridSide : -1;
        var stepX = shiftX >= 0 ? 1 : -1;

        for (var gz = startZ; gz != endZ; gz += stepZ)
        {
            var srcZ = gz + shiftZ;
            var dstRow = gz * DynamicFloorGrid.GridSide;
            var srcRow = srcZ * DynamicFloorGrid.GridSide;
            for (var gx = startX; gx != endX; gx += stepX)
            {
                var srcX = gx + shiftX;
                var dstIdx = dstRow + gx;
                if ((uint)srcZ < DynamicFloorGrid.GridSide && (uint)srcX < DynamicFloorGrid.GridSide)
                    _barrierEdgeState[dstIdx] = (byte)(_barrierEdgeState[srcRow + srcX] & checkedMask);
                else
                    _barrierEdgeState[dstIdx] = 0;
            }
        }

        // 平移并保留仍在网格范围内的待探测空气墙边，避免滚动重锚定丢失队列进度。
        for (var i = 0; i < prevQueueCount; i++)
        {
            var packed = _barrierQueueScratch[i];
            var oldIdx = packed >> 1;
            var isPosZ = (packed & 1) != 0;
            var newGx = (oldIdx % DynamicFloorGrid.GridSide) - shiftX;
            var newGz = (oldIdx / DynamicFloorGrid.GridSide) - shiftZ;
            if ((uint)newGx >= DynamicFloorGrid.GridSide || (uint)newGz >= DynamicFloorGrid.GridSide)
                continue;
            var neighborX = isPosZ ? newGx : newGx + 1;
            var neighborZ = isPosZ ? newGz + 1 : newGz;
            if ((uint)neighborX >= DynamicFloorGrid.GridSide || (uint)neighborZ >= DynamicFloorGrid.GridSide)
                continue;

            var newIdx = (newGz * DynamicFloorGrid.GridSide) + newGx;
            var queuedBit = isPosZ ? BarrierPosZQueuedBit : BarrierPosXQueuedBit;
            if ((_barrierEdgeState[newIdx] & queuedBit) != 0 || _barrierQueueCount >= _barrierQueue.Length)
                continue;
            _barrierEdgeState[newIdx] |= queuedBit;
            _barrierQueue[_barrierQueueCount++] = (ushort)((newIdx << 1) | (isPosZ ? 1 : 0));
        }
    }

    private void ClearCellsOutsideBoundedArena(in ArenaBounds arena)
    {
        if (!arena.TryComputeAabb(out var min, out var max))
            return;

        var pad = DynamicFloorGrid.CellSizeYalms;
        var raw = _grid.RawCells;
        for (var gz = 0; gz < DynamicFloorGrid.GridSide; gz++)
        {
            var row = gz * DynamicFloorGrid.GridSide;
            for (var gx = 0; gx < DynamicFloorGrid.GridSide; gx++)
            {
                if (raw[row + gx] == DynamicFloorCellState.Unknown)
                    continue;
                var center = _grid.GetCellCenter(gx, gz);
                if (center.X < min.X - pad || center.X > max.X + pad
                    || center.Y < min.Y - pad || center.Y > max.Y + pad)
                {
                    _grid.SetCellState(gx, gz, DynamicFloorCellState.Unknown, 0f);
                    _barrierEdgeState[row + gx] = 0;
                }
            }
        }
    }

    private static bool IsTerrainRelevantDirectorUpdate(uint actionId) =>
        actionId is DirectorUpdateArenaChange or DirectorUpdateBarrierOpen or DirectorUpdateBarrierClose;

    /// <summary>将合并后的脏地板格刷入待探测队列（零堆分配）。</summary>
    public int FlushDirtyCoalescer()
    {
        var count = _dirtyCoalescer.FlushTo(_dirtyFlushScratch);
        for (var i = 0; i < count; i++)
        {
            var idx = _dirtyFlushScratch[i];
            EnqueueCell(idx % DynamicFloorGrid.GridSide, idx / DynamicFloorGrid.GridSide);
        }
        return count;
    }

    private static ulong ComputeBoundedArenaFingerprint(in ArenaBounds arena) =>
        ArenaTopologyResolver.ComputeArenaFingerprint(in arena);

    private bool CollectMapEffects(ReadOnlySpan<CombatEvent> events, out bool hasTerrainDirectorUpdate)
    {
        var any = false;
        hasTerrainDirectorUpdate = false;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            TerrainMapEffectEntry entry;
            if (ev.Kind == CombatEventKind.MapEffect)
            {
                var s1 = (ushort)(ev.ActionId & 0xFFFFu);
                var s2 = (ushort)((ev.ActionId >> 16) & 0xFFFFu);
                entry = new TerrainMapEffectEntry(ev.AuxiliaryValue, ev.ActionId, s1, s2);
            }
            else if (ev.Kind == CombatEventKind.LegacyMapEffect)
            {
                // 对齐 MemApiCombatEventCapture.TryDecodeLegacyMapEffect: actionId = sequence | (param << 8)。
                var sequence = (ushort)(ev.ActionId & 0xFFu);
                var param = (ushort)((ev.ActionId >> 8) & 0xFFu);
                entry = new TerrainMapEffectEntry(sequence, ev.AuxiliaryValue, sequence, param);
            }
            else if (ev.Kind == CombatEventKind.DirectorUpdate && IsTerrainRelevantDirectorUpdate(ev.ActionId))
            {
                // 仅监听通用地形/环境/屏障切换命令（如 0x8000000D），过滤 0x8000000C 量谱心跳与 0x80000027 音效等高频非地形指令。
                var low = (ushort)(ev.AuxiliaryValue & 0xFFFFu);
                var high = (ushort)((ev.AuxiliaryValue >> 16) & 0xFFFFu);
                entry = new TerrainMapEffectEntry(ev.ActionId, ev.AuxiliaryValue, low, high);
                hasTerrainDirectorUpdate = true;
            }
            else if (ev.Kind is CombatEventKind.EventObjectAnimation or CombatEventKind.EventObjectState)
            {
                // 地板塌落/修复常通过 EventObj 的 EAnim/EState 切换碰撞体而不发 MapEffect（如祖尔宛外圈平台塌洞）；
                // 触发物理重扫与延迟二次校验，但沿用 MapEffect 冷却与波次合并防高频装饰动画刷爆预算。
                var low = (ushort)(ev.ActionId & 0xFFFFu);
                var high = (ushort)((ev.ActionId >> 16) & 0xFFFFu);
                entry = new TerrainMapEffectEntry(low, ev.ActionId, high, low);
            }
            else
            {
                continue;
            }

            any = true;
            _recentMapEffects[_recentMapEffectWriteIdx] = entry;
            _recentMapEffectWriteIdx = (_recentMapEffectWriteIdx + 1) % MapEffectRingCapacity;
            if (_recentMapEffectCount < MapEffectRingCapacity)
                _recentMapEffectCount++;
        }
        return any;
    }

    private void ArmDiffSnapshotIfNeeded()
    {
        if (_diffSnapshotArmed)
            return;

        SnapshotBeforeCells();
    }

    private void SnapshotBeforeCells()
    {
        _grid.RawCells.CopyTo(_diffBeforeCells);
        _diffSnapshotArmed = true;
    }

    private bool ComputeAndEmitDiff(
        string? dutyKey,
        string? stageId,
        out int disappearedCells,
        out int restoredCells)
    {
        disappearedCells = 0;
        restoredCells = 0;
        var hasDisAabb = false;
        var disMinX = float.PositiveInfinity;
        var disMinZ = float.PositiveInfinity;
        var disMaxX = float.NegativeInfinity;
        var disMaxZ = float.NegativeInfinity;

        var hasResAabb = false;
        var resMinX = float.PositiveInfinity;
        var resMinZ = float.PositiveInfinity;
        var resMaxX = float.NegativeInfinity;
        var resMaxZ = float.NegativeInfinity;

        var origin = _grid.AnchorOriginMinXZ;
        var current = _grid.RawCells;
        for (var gz = 0; gz < DynamicFloorGrid.GridSide; gz++)
        {
            var row = gz * DynamicFloorGrid.GridSide;
            var cellMinZ = origin.Y + (gz * DynamicFloorGrid.CellSizeYalms);
            var cellMaxZ = cellMinZ + DynamicFloorGrid.CellSizeYalms;
            for (var gx = 0; gx < DynamicFloorGrid.GridSide; gx++)
            {
                var idx = row + gx;
                var before = _diffBeforeCells[idx];
                var after = current[idx];
                if (before == DynamicFloorCellState.Walkable && after == DynamicFloorCellState.Blocked)
                {
                    disappearedCells++;
                    hasDisAabb = true;
                    var cellMinX = origin.X + (gx * DynamicFloorGrid.CellSizeYalms);
                    var cellMaxX = cellMinX + DynamicFloorGrid.CellSizeYalms;
                    if (cellMinX < disMinX) disMinX = cellMinX;
                    if (cellMaxX > disMaxX) disMaxX = cellMaxX;
                    if (cellMinZ < disMinZ) disMinZ = cellMinZ;
                    if (cellMaxZ > disMaxZ) disMaxZ = cellMaxZ;
                }
                else if (before == DynamicFloorCellState.Blocked && after == DynamicFloorCellState.Walkable)
                {
                    restoredCells++;
                    hasResAabb = true;
                    var cellMinX = origin.X + (gx * DynamicFloorGrid.CellSizeYalms);
                    var cellMaxX = cellMinX + DynamicFloorGrid.CellSizeYalms;
                    if (cellMinX < resMinX) resMinX = cellMinX;
                    if (cellMaxX > resMaxX) resMaxX = cellMaxX;
                    if (cellMinZ < resMinZ) resMinZ = cellMinZ;
                    if (cellMaxZ > resMaxZ) resMaxZ = cellMaxZ;
                }
            }
        }

        if (disappearedCells == 0 && restoredCells == 0)
            return false;

        Span<TerrainMapEffectEntry> effects = stackalloc TerrainMapEffectEntry[MapEffectRingCapacity];
        var effectCount = _recentMapEffectCount;
        if (effectCount > 0)
        {
            var startIdx = (_recentMapEffectWriteIdx - effectCount + MapEffectRingCapacity) % MapEffectRingCapacity;
            for (var i = 0; i < effectCount; i++)
                effects[i] = _recentMapEffects[(startIdx + i) % MapEffectRingCapacity];
        }

        CombatLog.TrustTerrainDiff(
            dutyKey,
            stageId,
            effects[..effectCount],
            disappearedCells,
            hasDisAabb,
            hasDisAabb ? disMinX : 0f,
            hasDisAabb ? disMinZ : 0f,
            hasDisAabb ? disMaxX : 0f,
            hasDisAabb ? disMaxZ : 0f,
            restoredCells,
            hasResAabb,
            hasResAabb ? resMinX : 0f,
            hasResAabb ? resMinZ : 0f,
            hasResAabb ? resMaxX : 0f,
            hasResAabb ? resMaxZ : 0f,
            _grid.ReachableCellCount,
            _grid.DisconnectedWalkableCellCount,
            src: nameof(DynamicFloorSampler));
        return true;
    }

    private void EnqueueResampleWave(in ArenaBounds arena, Vector2 playerXZ)
    {
        if (!arena.IsUnbounded)
        {
            EnqueueBoundedArenaScan(in arena, playerXZ);
            return;
        }

        // 无界场地：两遍可分离 1D 膨胀（X 轴写入临时缓冲，再按 Z 轴入队）以重采样全部已知格及其外扩 2 格边界。
        var raw = _grid.RawCells;
        Array.Clear(_resampleDilationScratch);
        var enqueuedAny = false;
        for (var gz = 0; gz < DynamicFloorGrid.GridSide; gz++)
        {
            var row = gz * DynamicFloorGrid.GridSide;
            for (var gx = 0; gx < DynamicFloorGrid.GridSide; gx++)
            {
                if (raw[row + gx] == DynamicFloorCellState.Unknown)
                    continue;

                enqueuedAny = true;
                var x0 = Math.Max(0, gx - UnboundedResampleBorderCells);
                var x1 = Math.Min(DynamicFloorGrid.GridSide - 1, gx + UnboundedResampleBorderCells);
                for (var nx = x0; nx <= x1; nx++)
                    _resampleDilationScratch[row + nx] = 1;
            }
        }

        if (!enqueuedAny)
        {
            EnqueueUnboundedSeed(playerXZ);
            return;
        }

        for (var gz = 0; gz < DynamicFloorGrid.GridSide; gz++)
        {
            var row = gz * DynamicFloorGrid.GridSide;
            var z0 = Math.Max(0, gz - UnboundedResampleBorderCells);
            var z1 = Math.Min(DynamicFloorGrid.GridSide - 1, gz + UnboundedResampleBorderCells);
            for (var gx = 0; gx < DynamicFloorGrid.GridSide; gx++)
            {
                if (_resampleDilationScratch[row + gx] == 0)
                    continue;

                for (var nz = z0; nz <= z1; nz++)
                    EnqueueCell(gx, nz);
            }
        }
    }

    private static Vector2 ComputeBoundedAnchorCenter(in ArenaBounds arena, Vector2 playerXZ, out bool isOversized)
    {
        isOversized = false;
        var center = arena.Center;
        if (!arena.TryComputeAabb(out var min, out var max))
            return center;

        const float pad = DynamicFloorGrid.CellSizeYalms;
        var fitSpan = DynamicFloorGrid.GridExtentYalms - (pad * 2f);
        var halfInset = (DynamicFloorGrid.GridExtentYalms * 0.5f) - pad;
        if ((max.X - min.X) > fitSpan)
        {
            isOversized = true;
            center.X = Math.Clamp(playerXZ.X, min.X + halfInset, max.X - halfInset);
        }
        if ((max.Y - min.Y) > fitSpan)
        {
            isOversized = true;
            center.Y = Math.Clamp(playerXZ.Y, min.Y + halfInset, max.Y - halfInset);
        }
        return center;
    }

    private void EnqueueBoundedArenaScan(in ArenaBounds arena, Vector2 playerXZ) =>
        EnqueueBoundedArenaScanCore(in arena, playerXZ, unknownOnly: false);

    private void EnqueueBoundedUnknownScan(in ArenaBounds arena, Vector2 playerXZ) =>
        EnqueueBoundedArenaScanCore(in arena, playerXZ, unknownOnly: true);

    private void EnqueueBoundedArenaScanCore(in ArenaBounds arena, Vector2 playerXZ, bool unknownOnly)
    {
        if (_grid.TryWorldToCell(playerXZ, out var pgx, out var pgz)
            && (!unknownOnly || _grid.GetCellState(pgx, pgz) == DynamicFloorCellState.Unknown))
        {
            EnqueueCell(pgx, pgz);
        }

        if (!arena.TryComputeAabb(out var min, out var max))
        {
            for (var gz = 0; gz < DynamicFloorGrid.GridSide; gz++)
            {
                for (var gx = 0; gx < DynamicFloorGrid.GridSide; gx++)
                {
                    if (!unknownOnly || _grid.GetCellState(gx, gz) == DynamicFloorCellState.Unknown)
                        EnqueueCell(gx, gz);
                }
            }
            return;
        }

        var pad = DynamicFloorGrid.CellSizeYalms;
        var origin = _grid.AnchorOriginMinXZ;
        var x0 = Math.Clamp((int)MathF.Floor((min.X - pad - origin.X) / DynamicFloorGrid.CellSizeYalms), 0, DynamicFloorGrid.GridSide - 1);
        var x1 = Math.Clamp((int)MathF.Floor((max.X + pad - origin.X) / DynamicFloorGrid.CellSizeYalms), 0, DynamicFloorGrid.GridSide - 1);
        var z0 = Math.Clamp((int)MathF.Floor((min.Y - pad - origin.Y) / DynamicFloorGrid.CellSizeYalms), 0, DynamicFloorGrid.GridSide - 1);
        var z1 = Math.Clamp((int)MathF.Floor((max.Y + pad - origin.Y) / DynamicFloorGrid.CellSizeYalms), 0, DynamicFloorGrid.GridSide - 1);

        for (var gz = z0; gz <= z1; gz++)
        {
            for (var gx = x0; gx <= x1; gx++)
            {
                if (!unknownOnly || _grid.GetCellState(gx, gz) == DynamicFloorCellState.Unknown)
                    EnqueueCell(gx, gz);
            }
        }
    }

    private void EnqueueUnboundedSeed(Vector2 playerXZ)
    {
        if (!_grid.TryWorldToCell(playerXZ, out var gx, out var gz))
            return;

        _unboundedSeedPending = true;
        _unboundedSeedTried3x3 = false;
        _unboundedSeedCenterXZ = playerXZ;
        EnqueueCell(gx, gz);
        EnqueueUnknownNeighbors4(gx, gz);
    }

    private void EnqueueUnboundedSeed3x3(Vector2 playerXZ)
    {
        if (!_grid.TryWorldToCell(playerXZ, out var gx, out var gz))
            return;

        for (var dz = -1; dz <= 1; dz++)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                var nx = gx + dx;
                var nz = gz + dz;
                if ((uint)nx < DynamicFloorGrid.GridSide && (uint)nz < DynamicFloorGrid.GridSide
                    && _grid.GetCellState(nx, nz) == DynamicFloorCellState.Unknown)
                {
                    EnqueueCell(nx, nz);
                }
            }
        }
    }

    private void EnqueueUnboundedFrontierCells(Vector2 playerXZ)
    {
        if (_grid.TryWorldToCell(playerXZ, out var pgx, out var pgz))
        {
            EnqueueCell(pgx, pgz);
            EnqueueUnknownNeighbors4(pgx, pgz);
        }

        var raw = _grid.RawCells;
        for (var gz = 0; gz < DynamicFloorGrid.GridSide; gz++)
        {
            var row = gz * DynamicFloorGrid.GridSide;
            for (var gx = 0; gx < DynamicFloorGrid.GridSide; gx++)
            {
                if (raw[row + gx] == DynamicFloorCellState.Walkable)
                    EnqueueUnknownNeighbors8(gx, gz);
            }
        }
    }

    private void EnqueueUnknownNeighbors4(int gx, int gz)
    {
        if (gx + 1 < DynamicFloorGrid.GridSide && _grid.GetCellState(gx + 1, gz) == DynamicFloorCellState.Unknown)
            EnqueueCell(gx + 1, gz);
        if (gx - 1 >= 0 && _grid.GetCellState(gx - 1, gz) == DynamicFloorCellState.Unknown)
            EnqueueCell(gx - 1, gz);
        if (gz + 1 < DynamicFloorGrid.GridSide && _grid.GetCellState(gx, gz + 1) == DynamicFloorCellState.Unknown)
            EnqueueCell(gx, gz + 1);
        if (gz - 1 >= 0 && _grid.GetCellState(gx, gz - 1) == DynamicFloorCellState.Unknown)
            EnqueueCell(gx, gz - 1);
    }

    private void EnqueueUnknownNeighbors8(int gx, int gz)
    {
        for (var dz = -1; dz <= 1; dz++)
        {
            var nz = gz + dz;
            if ((uint)nz >= DynamicFloorGrid.GridSide)
                continue;
            for (var dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dz == 0)
                    continue;
                var nx = gx + dx;
                if ((uint)nx < DynamicFloorGrid.GridSide
                    && _grid.GetCellState(nx, nz) == DynamicFloorCellState.Unknown)
                {
                    EnqueueCell(nx, nz);
                }
            }
        }
    }

    private void EnqueueCell(int gx, int gz)
    {
        if ((uint)gx >= DynamicFloorGrid.GridSide || (uint)gz >= DynamicFloorGrid.GridSide)
            return;

        var idx = (gz * DynamicFloorGrid.GridSide) + gx;
        if (_probeQueued[idx] != 0 || _probeQueueCount >= _probeQueue.Length)
            return;

        _probeQueued[idx] = 1;
        var tail = (_probeQueueHead + _probeQueueCount) % _probeQueue.Length;
        _probeQueue[tail] = (ushort)idx;
        _probeQueueCount++;
    }

    private ushort DequeueCell()
    {
        var idx = _probeQueue[_probeQueueHead];
        _probeQueueHead = (_probeQueueHead + 1) % _probeQueue.Length;
        _probeQueueCount--;
        _probeQueued[idx] = 0;
        return idx;
    }

    private void ClearProbeQueue()
    {
        _probeQueueHead = 0;
        _probeQueueCount = 0;
        Array.Clear(_probeQueued);
    }
}
