using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>
/// 共享确定性虚拟延迟战术求解执行器（供 Mechanics 测试与 CombatReplay 共用，消灭整文件复制）。
/// </summary>
public sealed class DeterministicDelayedTacticalExecutor : ITacticalComputeExecutor
{
    /// <summary>默认虚拟求解交付延迟（毫秒）。</summary>
    public const long DefaultSimulatedComputeLatencyMs = 20L;
    private const int DeliveryQueueCapacity = 32;

    private sealed class PendingDeliverySlot
    {
        public readonly CommittedTrajectoryPlan Plan = new();
        public long DeliverAtMs;
        public long Generation;
        public long CancelGeneration;
        public ulong Epoch;
        public long SimulatedLatencyMs;
        public bool Occupied;
    }

    private readonly ITacticalSolveKernel _kernel;
    private readonly Func<long> _virtualNowMsProvider;
    private readonly IMechanicLogger _logger;
    private readonly SolveCancellationSource _cancellation = new();
    private readonly TacticalInputSlot _writeSlot = new();
    private readonly CommittedTrajectoryPlan _activePlan = new();
    private readonly PendingDeliverySlot[] _queue = new PendingDeliverySlot[DeliveryQueueCapacity];
    private readonly Queue<long> _scriptedLatencyQueue = new();

    private IReadOnlyList<long>? _scriptedCycle;
    private int _scriptedCycleIndex;
    private ulong _epoch = 1;
    private long _latestGeneration;
    private long _lastPreemptionEdgeHash;
    private bool _p0InFlight;
    private long _lastP0CancelGen;
    private long _completedSolveCount;
    private long _preemptedSolveCount;
    private long _failedSolveCount;
    private long _lastSolveDurationUs;
    private float _estimatedSolveLatencyMs;
    private bool _hasActivePlan;
    private bool _hasUnreadActivePlan;
    private bool _disposed;

    /// <summary>构造确定性虚拟延迟执行器。</summary>
    public DeterministicDelayedTacticalExecutor(
        Func<long> virtualNowMsProvider,
        ITacticalSolveKernel? kernel = null,
        long defaultLatencyMs = DefaultSimulatedComputeLatencyMs,
        IReadOnlyList<long>? scriptedLatencySequenceMs = null,
        IMechanicLogger? logger = null,
        bool useEdgeTriggeredPreemption = false)
    {
        ArgumentNullException.ThrowIfNull(virtualNowMsProvider);
        if (defaultLatencyMs < 0) throw new ArgumentOutOfRangeException(nameof(defaultLatencyMs));
        _virtualNowMsProvider = virtualNowMsProvider;
        _kernel = kernel ?? new TacticalPipelineKernel();
        _logger = logger ?? NullMechanicLogger.Instance;
        UseEdgeTriggeredPreemption = useEdgeTriggeredPreemption;
        DefaultLatencyMs = defaultLatencyMs;
        _estimatedSolveLatencyMs = Math.Clamp(defaultLatencyMs, 8f, 25f);
        _scriptedCycle = scriptedLatencySequenceMs;
        for (var i = 0; i < DeliveryQueueCapacity; i++) _queue[i] = new PendingDeliverySlot();
    }

    /// <summary>是否启用与生产 <see cref="AsyncTacticalComputeHost"/> 一致的边沿触发 P0 抢占。</summary>
    public bool UseEdgeTriggeredPreemption { get; set; }

    /// <summary>默认虚拟延迟（毫秒）。</summary>
    public long DefaultLatencyMs { get; set; }
    /// <inheritdoc />
    public ulong CurrentEpoch => _epoch;
    /// <inheritdoc />
    public long LatestGeneration => _latestGeneration;
    /// <inheritdoc />
    public float EstimatedSolveLatencyMs => _estimatedSolveLatencyMs;
    /// <inheritdoc />
    public float EstimatedSolveLatencySec => _estimatedSolveLatencyMs * 0.001f;
    /// <inheritdoc />
    public long CompletedSolveCount => _completedSolveCount;
    /// <inheritdoc />
    public long PreemptedSolveCount => _preemptedSolveCount;
    /// <inheritdoc />
    public long FailedSolveCount => _failedSolveCount;
    /// <inheritdoc />
    public long LastSolveDurationMicroseconds => _lastSolveDurationUs;

    /// <summary>追加单次脚本化虚拟延迟。</summary>
    public void EnqueueScriptedLatencyMs(long latencyMs)
    {
        if (latencyMs < 0) throw new ArgumentOutOfRangeException(nameof(latencyMs));
        _scriptedLatencyQueue.Enqueue(latencyMs);
    }

    /// <summary>设置循环延迟序列。</summary>
    public void SetScriptedLatencySequence(IReadOnlyList<long>? seq) { _scriptedCycle = seq; _scriptedCycleIndex = 0; }

    /// <summary>重置全部状态。</summary>
    public void Reset()
    {
        _epoch = 1; _latestGeneration = 0; _completedSolveCount = 0; _preemptedSolveCount = 0;
        _failedSolveCount = 0; _lastSolveDurationUs = 0;
        _lastPreemptionEdgeHash = 0; _p0InFlight = false; _lastP0CancelGen = 0;
        if (!_disposed) _cancellation.AdvanceGeneration();
        _estimatedSolveLatencyMs = Math.Clamp(DefaultLatencyMs, 8f, 25f);
        _hasActivePlan = false; _hasUnreadActivePlan = false; _activePlan.Clear();
        _scriptedLatencyQueue.Clear(); _scriptedCycleIndex = 0;
        for (var i = 0; i < DeliveryQueueCapacity; i++) { _queue[i].Occupied = false; _queue[i].Plan.Clear(); }
    }

    /// <inheritdoc />
    public TacticalInputSlot BeginSubmit() { _writeSlot.ClearForReuse(); return _writeSlot; }

    /// <inheritdoc />
    public long CommitSubmit(ComputeTriggerPriority priority, long sampledAtMs, float nowSec)
    {
        if (_disposed) return _latestGeneration;
        var gen = ++_latestGeneration;
        long cancelGen;
        if (UseEdgeTriggeredPreemption)
        {
            var edgeHash = unchecked((long)_writeSlot.ComputePreemptionEdgeHash());
            var isEdge = edgeHash != _lastPreemptionEdgeHash;
            if (priority == ComputeTriggerPriority.P0Critical && (isEdge || !_p0InFlight))
            {
                _lastPreemptionEdgeHash = edgeHash;
                cancelGen = PreemptPending();
                _lastP0CancelGen = cancelGen;
                _p0InFlight = true;
            }
            else
            {
                if (isEdge) _lastPreemptionEdgeHash = edgeHash;
                cancelGen = _cancellation.CurrentGeneration;
            }
        }
        else
        {
            cancelGen = priority == ComputeTriggerPriority.P0Critical ? PreemptPending() : _cancellation.CurrentGeneration;
        }
        var estSec = EstimatedSolveLatencySec;
        var simMs = NextLatencyMs();

        _writeSlot.Epoch = _epoch; _writeSlot.Generation = gen; _writeSlot.CancelGeneration = cancelGen;
        _writeSlot.InputSampledAtMs = sampledAtMs; _writeSlot.NowSec = nowSec;
        _writeSlot.TriggerPriority = priority; _writeSlot.EstimatedSolveLatencySec = estSec;
        if (!_writeSlot.HasExplicitSolveOrigin)
        {
            _writeSlot.SolveOriginTimeSec = nowSec + estSec;
            var raw = _writeSlot.IsCasting && !_writeSlot.SlidecastWindowActive ? _writeSlot.SelfPositionXZ : _writeSlot.SelfPositionXZ + (_writeSlot.SelfVelocityXZ * estSec);
            var clamped = _writeSlot.ArenaSummary.Arena.IsUnbounded ? raw : _writeSlot.ArenaSummary.Arena.ClampInside(raw, true);
            if (!_writeSlot.ArenaSummary.LearnedDeathwall.IsUnbounded)
                clamped = _writeSlot.ArenaSummary.LearnedDeathwall.ClampInside(clamped, applyPlayerInset: true);
            _writeSlot.ExtrapolatedSelfXZ = clamped;
        }

        var slot = AcquireSlot();
        slot.Plan.Clear(); slot.Plan.Epoch = _epoch; slot.Plan.Generation = gen;
        slot.Plan.InputSampledAtMs = sampledAtMs; slot.Plan.SolvedAtSec = nowSec; slot.Plan.CommitAtSec = _writeSlot.SolveOriginTimeSec;

        var token = _cancellation.CreateToken(cancelGen);
        try { _kernel.Solve(_writeSlot, slot.Plan, ref token); }
        catch (Exception ex)
        {
            _logger.Log(MechanicLogLevel.Warning, $"[DeterministicDelayedTacticalExecutor] Kernel exception on gen={gen}: {ex.GetType().Name}: {ex.Message}");
            if (priority == ComputeTriggerPriority.P0Critical && cancelGen >= _lastP0CancelGen) _p0InFlight = false;
            slot.Plan.Clear(); slot.Occupied = false; _failedSolveCount++; return gen;
        }

        if (priority == ComputeTriggerPriority.P0Critical && cancelGen >= _lastP0CancelGen) _p0InFlight = false;

        if (token.IsCancellationRequested || slot.Plan.WasPreempted || !slot.Plan.IsValid)
        {
            slot.Plan.Clear(); slot.Occupied = false; _preemptedSolveCount++; return gen;
        }

        slot.Plan.SolveDurationMicroseconds = simMs * 1000L;
        slot.Epoch = _epoch; slot.Generation = gen; slot.CancelGeneration = cancelGen;
        slot.SimulatedLatencyMs = simMs; slot.DeliverAtMs = sampledAtMs + simMs; slot.Occupied = true;
        return gen;
    }

    /// <summary>推进虚拟时钟交付队列。</summary>
    public bool FlushDueDeliveries(long virtualNowMs)
    {
        var bestIdx = -1; var bestGen = -1L;
        for (var i = 0; i < DeliveryQueueCapacity; i++)
        {
            var e = _queue[i];
            if (!e.Occupied || e.DeliverAtMs > virtualNowMs) continue;
            if (e.Epoch != _epoch || !e.Plan.IsValid || e.Plan.WasPreempted || e.CancelGeneration != _cancellation.CurrentGeneration)
            {
                e.Occupied = false; e.Plan.Clear(); _preemptedSolveCount++; continue;
            }
            if (e.Generation > bestGen)
            {
                if (bestIdx >= 0) { _queue[bestIdx].Occupied = false; _queue[bestIdx].Plan.Clear(); }
                bestGen = e.Generation; bestIdx = i;
            }
            else { e.Occupied = false; e.Plan.Clear(); }
        }
        if (bestIdx < 0) return false;
        var win = _queue[bestIdx];
        _activePlan.CopyFrom(win.Plan);
        _hasActivePlan = true; _hasUnreadActivePlan = true; _completedSolveCount++;
        _lastSolveDurationUs = win.SimulatedLatencyMs * 1000L;
        _estimatedSolveLatencyMs = Math.Clamp((_estimatedSolveLatencyMs * 0.75f) + (Math.Clamp((float)win.SimulatedLatencyMs, 8f, 25f) * 0.25f), 8f, 25f);
        win.Occupied = false; win.Plan.Clear();
        return true;
    }

    /// <inheritdoc />
    public bool TryConsumeLatestPlan(out CommittedTrajectoryPlan plan)
    {
        FlushDueDeliveries(_virtualNowMsProvider());
        if (!_hasUnreadActivePlan || !_hasActivePlan || !_activePlan.IsValid || _activePlan.Epoch != _epoch) { plan = null!; return false; }
        _hasUnreadActivePlan = false; plan = _activePlan; return true;
    }

    /// <inheritdoc />
    public bool TryGetActivePlan(out CommittedTrajectoryPlan plan)
    {
        FlushDueDeliveries(_virtualNowMsProvider());
        if (!_hasActivePlan || !_activePlan.IsValid || _activePlan.Epoch != _epoch) { plan = null!; return false; }
        plan = _activePlan; return true;
    }

    /// <inheritdoc />
    public void InvalidateEpoch()
    {
        _epoch++; _lastPreemptionEdgeHash = 0; _p0InFlight = false; _lastP0CancelGen = 0; _cancellation.AdvanceGeneration();
        _hasActivePlan = false; _hasUnreadActivePlan = false; _activePlan.Clear();
        for (var i = 0; i < DeliveryQueueCapacity; i++)
        {
            if (_queue[i].Occupied) { _queue[i].Occupied = false; _queue[i].Plan.Clear(); _preemptedSolveCount++; }
        }
    }

    /// <inheritdoc />
    public void Dispose() { if (!_disposed) { _disposed = true; _cancellation.MarkDisposed(); InvalidateEpoch(); } }

    private long PreemptPending()
    {
        var next = _cancellation.AdvanceGeneration();
        for (var i = 0; i < DeliveryQueueCapacity; i++)
            if (_queue[i].Occupied) { _queue[i].Occupied = false; _queue[i].Plan.Clear(); _preemptedSolveCount++; }
        return next;
    }

    private PendingDeliverySlot AcquireSlot()
    {
        for (var i = 0; i < DeliveryQueueCapacity; i++) if (!_queue[i].Occupied) return _queue[i];
        var oldest = 0;
        for (var i = 1; i < DeliveryQueueCapacity; i++) if (_queue[i].Generation < _queue[oldest].Generation) oldest = i;
        _queue[oldest].Occupied = false; _queue[oldest].Plan.Clear(); _preemptedSolveCount++;
        return _queue[oldest];
    }

    private long NextLatencyMs()
    {
        if (_scriptedLatencyQueue.Count > 0) return _scriptedLatencyQueue.Dequeue();
        if (_scriptedCycle is { Count: > 0 } c) return Math.Max(0L, c[_scriptedCycleIndex++ % c.Count]);
        return Math.Max(0L, DefaultLatencyMs);
    }
}
