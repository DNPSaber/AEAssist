using System.Diagnostics.CodeAnalysis;

namespace AEAssist4.Mechanics;

/// <summary>
/// 专用单后台战术求解线程合规宿主（<see cref="MaxSolverConcurrency"/> = 1）。
/// <b>P0 修复</b>：
/// ① 构造时不自动起 OS 线程，支持惰性 <see cref="Start"/> / <see cref="EnsureStarted"/> / <see cref="Stop"/>；
/// ② <b>边沿触发 P0 抢占</b>：仅在世界拓扑/危险增删/纪元跳变/队友阵亡的边沿调用 <c>AdvanceGeneration()</c>，
/// 在途 P0 等待期间禁止每帧重复抢占取消（根除 60fps 活锁）；
/// ③ 单点登记 <c>AEAS0010</c> 豁免。
/// </summary>
[SuppressMessage(
    "AEAssist4",
    "AEAS0010",
    Justification = "Dedicated single background tactical solver thread with lazy start/stop, lock-free triple buffers, and zero Dalamud/MemApi/ImGui access; never joins on framework thread.")]
public sealed class AsyncTacticalComputeHost : ITacticalComputeExecutor
{
    /// <summary>严格单后台求解线程并发上限。</summary>
    public const int MaxSolverConcurrency = 1;

    private const string WorkerThreadName = "AE4.Mechanics.TacticalSolver";
    private const int LatencyRingCapacity = 32;

    private readonly ITacticalSolveKernel _kernel;
    private readonly IComputeClock _computeClock;
    private readonly IMechanicLogger _logger;
    private readonly AsyncTacticalHostOptions _options;
    private readonly TripleBufferChannel<TacticalInputSlot> _inputChannel;
    private readonly TripleBufferChannel<CommittedTrajectoryPlan> _outputChannel;
    private readonly SolveCancellationSource _cancellation = new();
    private readonly AutoResetEvent _wakeSignal = new(false);

    private readonly float[] _latencyRingMs = new float[LatencyRingCapacity];
    private int _latencyRingWriteIndex;
    private int _latencySampleCount;
    private float _ewmaMeanMs;
    private float _ewmaVarMs;

    // StopRequested 时仍由原线程持有求解器，只有它能确认退出并交还所有权。
    private const int Stopped = 0;
    private const int Running = 1;
    private const int StopRequested = 2;
    private const int Disposed = 3;
    private int _workerState;
    private long _epoch = 1;
    private long _submissionGeneration;
    private long _lastPreemptionEdgeHash;
    private long _lastCorePreemptionEdgeHash;
    private long _lastP0CancelGen;
    private int _p0InFlight;
    private float _estimatedSolveLatencyMs;
    private long _completedSolveCount;
    private long _preemptedSolveCount;
    private long _failedSolveCount;
    private long _lastSolveDurationUs;

    /// <summary>创建异步战术求解宿主（<b>惰性：不自动启动 OS 线程</b>，需显式调用 <see cref="Start"/> 或 <see cref="EnsureStarted"/>）。</summary>
    public AsyncTacticalComputeHost(
        ITacticalSolveKernel kernel,
        IComputeClock computeClock,
        AsyncTacticalHostOptions? options = null,
        IMechanicLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(kernel);
        ArgumentNullException.ThrowIfNull(computeClock);
        _kernel = kernel;
        _computeClock = computeClock;
        _logger = logger ?? NullMechanicLogger.Instance;
        _options = SanitizeOptions(options ?? AsyncTacticalHostOptions.Default);

        _inputChannel = new TripleBufferChannel<TacticalInputSlot>(static () => new TacticalInputSlot());
        _outputChannel = new TripleBufferChannel<CommittedTrajectoryPlan>(static () => new CommittedTrajectoryPlan());
        _ewmaMeanMs = _options.InitialEstimateMs;
        Volatile.Write(ref _estimatedSolveLatencyMs, ClampEstimate(_options.InitialEstimateMs));
    }

    /// <summary>后台工作线程是否处于运行态。</summary>
    public bool IsRunning => Volatile.Read(ref _workerState) == Running;
    /// <summary>是否已永久释放。</summary>
    public bool IsDisposed => Volatile.Read(ref _workerState) == Disposed;
    /// <inheritdoc />
    public ulong CurrentEpoch => (ulong)Volatile.Read(ref _epoch);
    /// <inheritdoc />
    public long LatestGeneration => Volatile.Read(ref _submissionGeneration);
    /// <inheritdoc />
    public float EstimatedSolveLatencyMs => Volatile.Read(ref _estimatedSolveLatencyMs);
    /// <inheritdoc />
    public float EstimatedSolveLatencySec => Volatile.Read(ref _estimatedSolveLatencyMs) * 0.001f;
    /// <inheritdoc />
    public long CompletedSolveCount => Volatile.Read(ref _completedSolveCount);
    /// <inheritdoc />
    public long PreemptedSolveCount => Volatile.Read(ref _preemptedSolveCount);
    /// <inheritdoc />
    public long FailedSolveCount => Volatile.Read(ref _failedSolveCount);
    /// <inheritdoc />
    public long LastSolveDurationMicroseconds => Volatile.Read(ref _lastSolveDurationUs);
    /// <summary>是否存在在途 P0 关键求解。</summary>
    public bool IsP0InFlight => Volatile.Read(ref _p0InFlight) != 0;

    /// <summary>惰性启动后台求解线程（幂等；已释放则忽略；快速重启复用原工作线程避免并发争用 SPSC 通道）。</summary>
    public void Start()
    {
        int state;
        do
        {
            state = Volatile.Read(ref _workerState);
            if (state is Running or Disposed)
                return;
        }
        while (Interlocked.CompareExchange(ref _workerState, Running, state) != state);

        if (state == Stopped)
        {
            try
            {
                new Thread(WorkerLoop) { IsBackground = true, Name = WorkerThreadName }.Start();
            }
            catch
            {
                Interlocked.CompareExchange(ref _workerState, Stopped, Running);
                throw;
            }
        }
    }

    /// <summary>确保后台求解线程已启动（<see cref="Start"/> 的语义别名）。</summary>
    public void EnsureStarted() => Start();

    /// <summary>非阻塞请求停止后台线程并取消在途求解（允许之后立即再次调用 <see cref="Start"/>）。</summary>
    public void Stop()
    {
        if (Interlocked.CompareExchange(ref _workerState, StopRequested, Running) != Running)
            return;

        _cancellation.AdvanceGeneration();
        Volatile.Write(ref _lastP0CancelGen, 0L);
        Volatile.Write(ref _p0InFlight, 0);
        SignalWorkerSafe();
    }

    /// <inheritdoc />
    public TacticalInputSlot BeginSubmit()
    {
        var slot = _inputChannel.AcquireWriteSlot();
        slot.ClearForReuse();
        return slot;
    }

    /// <inheritdoc />
    public long CommitSubmit(ComputeTriggerPriority priority, long sampledAtMs, float nowSec)
    {
        if (IsDisposed)
            return LatestGeneration;

        var slot = _inputChannel.AcquireWriteSlot();
        var gen = Interlocked.Increment(ref _submissionGeneration);
        var epoch = (ulong)Volatile.Read(ref _epoch);
        slot.Epoch = epoch;

        // 修复 P0 活锁：仅在核心边沿指纹变化时抢占在途 P0 求解；仅动态地面拓扑变化时不打断在途 P0。
        var fullEdgeHash = slot.HasPrecomputedEdgeHash
            ? unchecked((long)slot.PrecomputedEdgeHash)
            : unchecked((long)slot.ComputePreemptionEdgeHash(includeFloorGrid: true));
        var coreEdgeHash = slot.HasPrecomputedEdgeHash
            ? unchecked((long)slot.PrecomputedCoreEdgeHash)
            : unchecked((long)slot.ComputePreemptionEdgeHash(includeFloorGrid: false));
        var prevFullEdgeHash = Volatile.Read(ref _lastPreemptionEdgeHash);
        var prevCoreEdgeHash = Volatile.Read(ref _lastCorePreemptionEdgeHash);
        var isFullTopologyEdge = fullEdgeHash != prevFullEdgeHash;
        var isCoreTopologyEdge = coreEdgeHash != prevCoreEdgeHash;
        var p0InFlight = Volatile.Read(ref _p0InFlight) != 0;

        long cancelGen;
        if (priority == ComputeTriggerPriority.P0Critical && (isCoreTopologyEdge || !p0InFlight))
        {
            Volatile.Write(ref _lastPreemptionEdgeHash, fullEdgeHash);
            Volatile.Write(ref _lastCorePreemptionEdgeHash, coreEdgeHash);
            cancelGen = _cancellation.AdvanceGeneration();
            Volatile.Write(ref _lastP0CancelGen, cancelGen);
            Volatile.Write(ref _p0InFlight, 1);
        }
        else if (isFullTopologyEdge)
        {
            Volatile.Write(ref _lastPreemptionEdgeHash, fullEdgeHash);
            if (isCoreTopologyEdge)
                Volatile.Write(ref _lastCorePreemptionEdgeHash, coreEdgeHash);
            cancelGen = _cancellation.CurrentGeneration;
        }
        else
        {
            cancelGen = _cancellation.CurrentGeneration;
        }

        var estSec = EstimatedSolveLatencySec;
        slot.Generation = gen;
        slot.CancelGeneration = cancelGen;
        slot.InputSampledAtMs = sampledAtMs;
        slot.NowSec = nowSec;
        slot.TriggerPriority = priority;
        slot.EstimatedSolveLatencySec = estSec;

        if (!slot.HasExplicitSolveOrigin)
        {
            slot.SolveOriginTimeSec = nowSec + estSec;
            var raw = slot.IsCasting && !slot.SlidecastWindowActive
                ? slot.SelfPositionXZ
                : slot.SelfPositionXZ + (slot.SelfVelocityXZ * estSec);
            var clamped = slot.ArenaSummary.Arena.IsUnbounded
                ? raw
                : slot.ArenaSummary.Arena.ClampInside(raw, applyPlayerInset: true);
            if (!slot.ArenaSummary.LearnedDeathwall.IsUnbounded)
                clamped = slot.ArenaSummary.LearnedDeathwall.ClampInside(clamped, applyPlayerInset: true);
            slot.ExtrapolatedSelfXZ = clamped;
        }

        _inputChannel.PublishWriteSlot();
        SignalWorkerSafe();
        return gen;
    }

    /// <inheritdoc />
    public bool TryConsumeLatestPlan(out CommittedTrajectoryPlan plan)
    {
        if (!_outputChannel.TryConsumeLatest(out var candidate) ||
            !candidate.IsValid || candidate.WasPreempted || candidate.Epoch != CurrentEpoch)
        {
            plan = null!;
            return false;
        }
        plan = candidate;
        return true;
    }

    /// <inheritdoc />
    public bool TryGetActivePlan(out CommittedTrajectoryPlan plan)
    {
        if (!_outputChannel.TryGetCurrentReadSlot(out var current) ||
            !current.IsValid || current.WasPreempted || current.Epoch != CurrentEpoch)
        {
            plan = null!;
            return false;
        }
        plan = current;
        return true;
    }

    /// <inheritdoc />
    public void InvalidateEpoch()
    {
        Interlocked.Increment(ref _epoch);
        Volatile.Write(ref _lastPreemptionEdgeHash, 0L);
        Volatile.Write(ref _lastCorePreemptionEdgeHash, 0L);
        Volatile.Write(ref _lastP0CancelGen, 0L);
        Volatile.Write(ref _p0InFlight, 0);
        _cancellation.AdvanceGeneration();
    }

    /// <summary>非阻塞释放并通知后台线程退出（绝不在主线程 Join）。</summary>
    public void Dispose()
    {
        var state = Interlocked.Exchange(ref _workerState, Disposed);
        if (state == Disposed)
            return;
        Volatile.Write(ref _lastP0CancelGen, 0L);
        Volatile.Write(ref _p0InFlight, 0);
        _cancellation.MarkDisposed();
        if (state == Stopped)
            _wakeSignal.Dispose();
        else
            SignalWorkerSafe();
    }

    private void SignalWorkerSafe()
    {
        try { _wakeSignal.Set(); }
        catch (ObjectDisposedException) { }
    }

    private void WorkerLoop()
    {
        while (true)
        {
            try
            {
                while (IsRunning)
                {
                    if (!_inputChannel.TryConsumeLatest(out var input))
                    {
                        _wakeSignal.WaitOne(_options.WorkerWakePollMs);
                        continue;
                    }
                    ExecuteSingleSolve(input);
                }
            }
            catch (Exception ex)
            {
                Interlocked.CompareExchange(ref _workerState, StopRequested, Running);
                _logger.Log(MechanicLogLevel.Warning, $"[AsyncTacticalComputeHost] Worker loop aborted: {ex.GetType().Name}: {ex.Message}");
            }

            // 若 Start 已撤回停止请求，在原线程继续消费，避免双线程并发求解。
            var state = Interlocked.CompareExchange(ref _workerState, Stopped, StopRequested);
            if (state == Running)
                continue;
            if (state == Disposed)
                _wakeSignal.Dispose();
            return;
        }
    }

    private void ExecuteSingleSolve(TacticalInputSlot input)
    {
        var token = _cancellation.CreateToken(input.CancelGeneration);
        if (input.Epoch != CurrentEpoch || token.IsCancellationRequested || !IsRunning)
        {
            Interlocked.Increment(ref _preemptedSolveCount);
            return;
        }

        var output = _outputChannel.AcquireWriteSlot();
        output.Clear();
        output.Epoch = input.Epoch;
        output.Generation = input.Generation;
        output.InputSampledAtMs = input.InputSampledAtMs;
        output.SolvedAtSec = input.NowSec;
        output.CommitAtSec = input.SolveOriginTimeSec;

        var startUs = _computeClock.ElapsedMicroseconds;
        try
        {
            _kernel.Solve(input, output, ref token);
        }
        catch (Exception ex)
        {
            output.Clear();
            Interlocked.Increment(ref _failedSolveCount);
            _logger.Log(MechanicLogLevel.Warning, $"[AsyncTacticalComputeHost] Kernel exception on gen={input.Generation}: {ex.GetType().Name}: {ex.Message}");
            if (!token.IsCancellationRequested
                && Volatile.Read(ref _p0InFlight) != 0
                && input.CancelGeneration >= Volatile.Read(ref _lastP0CancelGen))
            {
                Volatile.Write(ref _p0InFlight, 0);
            }
            return;
        }

        var elapsedUs = Math.Max(0L, _computeClock.ElapsedMicroseconds - startUs);
        if (token.IsCancellationRequested || input.Epoch != CurrentEpoch || !IsRunning || IsDisposed)
        {
            output.WasPreempted = true;
            output.IsValid = false;
            Interlocked.Increment(ref _preemptedSolveCount);
            return;
        }

        // 若 P2Periodic 覆盖了尚未消费的 P0Critical 写槽，其 CancelGeneration >= _lastP0CancelGen；完成后同样必须解除在途锁存。
        if (Volatile.Read(ref _p0InFlight) != 0
            && input.CancelGeneration >= Volatile.Read(ref _lastP0CancelGen))
        {
            Volatile.Write(ref _p0InFlight, 0);
        }

        output.SolveDurationMicroseconds = elapsedUs;
        output.WasPreempted = false;
        if (output.CommitAtSec <= 0f) output.CommitAtSec = input.SolveOriginTimeSec;
        if (output.SegmentCount <= 0)
        {
            output.IsValid = false;
            Interlocked.Increment(ref _failedSolveCount);
            return;
        }
        output.IsValid = true;

        UpdateLatencyEstimate(elapsedUs * 0.001f);
        Volatile.Write(ref _lastSolveDurationUs, elapsedUs);
        _outputChannel.PublishWriteSlot();
        Interlocked.Increment(ref _completedSolveCount);
    }

    private void UpdateLatencyEstimate(float sampleMs)
    {
        if (!float.IsFinite(sampleMs) || sampleMs < 0f) return;
        _latencyRingMs[_latencyRingWriteIndex] = sampleMs;
        _latencyRingWriteIndex = (_latencyRingWriteIndex + 1) % LatencyRingCapacity;
        if (_latencySampleCount < LatencyRingCapacity) _latencySampleCount++;
        if (_latencySampleCount == 1) { _ewmaMeanMs = sampleMs; _ewmaVarMs = 0f; }
        else
        {
            var alpha = _options.EwmaAlpha;
            var diff = sampleMs - _ewmaMeanMs;
            _ewmaMeanMs += alpha * diff;
            _ewmaVarMs = ((1f - alpha) * _ewmaVarMs) + (alpha * diff * diff);
        }

        Span<float> sorted = stackalloc float[LatencyRingCapacity];
        for (var i = 0; i < _latencySampleCount; i++) sorted[i] = _latencyRingMs[i];
        for (var i = 1; i < _latencySampleCount; i++)
        {
            var key = sorted[i]; var j = i - 1;
            while (j >= 0 && sorted[j] > key) { sorted[j + 1] = sorted[j]; j--; }
            sorted[j + 1] = key;
        }
        var p95Ms = sorted[Math.Clamp((int)MathF.Ceiling(0.95f * _latencySampleCount) - 1, 0, _latencySampleCount - 1)];
        var upperMs = _ewmaMeanMs + (2f * MathF.Sqrt(MathF.Max(0f, _ewmaVarMs)));
        Volatile.Write(ref _estimatedSolveLatencyMs, ClampEstimate(MathF.Max(upperMs, p95Ms)));
    }

    private float ClampEstimate(float valueMs) => Math.Clamp(valueMs, _options.MinEstimateMs, _options.MaxEstimateMs);

    private static AsyncTacticalHostOptions SanitizeOptions(in AsyncTacticalHostOptions options)
    {
        var minMs = float.IsFinite(options.MinEstimateMs) && options.MinEstimateMs >= 0f ? options.MinEstimateMs : 8f;
        var maxMs = float.IsFinite(options.MaxEstimateMs) && options.MaxEstimateMs >= minMs ? options.MaxEstimateMs : MathF.Max(minMs, 25f);
        var initMs = float.IsFinite(options.InitialEstimateMs) && options.InitialEstimateMs >= 0f ? Math.Clamp(options.InitialEstimateMs, minMs, maxMs) : Math.Clamp(12f, minMs, maxMs);
        var alpha = float.IsFinite(options.EwmaAlpha) && options.EwmaAlpha is > 0f and <= 1f ? options.EwmaAlpha : 0.25f;
        var poll = options.WorkerWakePollMs is > 0 and <= 1000 ? options.WorkerWakePollMs : 50;
        return new AsyncTacticalHostOptions { InitialEstimateMs = initMs, MinEstimateMs = minMs, MaxEstimateMs = maxMs, EwmaAlpha = alpha, WorkerWakePollMs = poll };
    }
}
