namespace AEAssist4.Mechanics;

/// <summary>协作式代际取消源（零锁、基于 Volatile 与 Interlocked）。</summary>
public sealed class SolveCancellationSource
{
    private long _latestGen;
    private int _disposed;

    /// <summary>当前取消代际号。</summary>
    public long CurrentGeneration => Volatile.Read(ref _latestGen);
    /// <summary>是否已释放。</summary>
    public bool IsDisposed => Volatile.Read(ref _disposed) != 0;
    /// <summary>递增取消代际号。</summary>
    public long AdvanceGeneration() => Interlocked.Increment(ref _latestGen);
    /// <summary>标记已释放并取消在途任务。</summary>
    public void MarkDisposed() { Interlocked.Exchange(ref _disposed, 1); Interlocked.Increment(ref _latestGen); }
    /// <summary>创建只读取消令牌。</summary>
    public SolveCancellationToken CreateToken(long targetGeneration) => new(this, targetGeneration);
    internal bool IsCancelledFor(long targetGeneration) => Volatile.Read(ref _disposed) != 0 || Volatile.Read(ref _latestGen) != targetGeneration;
}

/// <summary>协作式取消令牌值类型。</summary>
public readonly struct SolveCancellationToken
{
    private readonly SolveCancellationSource? _source;
    private readonly long _targetGeneration;

    /// <summary>永不取消的空令牌。</summary>
    public static SolveCancellationToken None => default;
    internal SolveCancellationToken(SolveCancellationSource source, long targetGeneration) { _source = source; _targetGeneration = targetGeneration; }
    /// <summary>目标代际号。</summary>
    public long TargetGeneration => _targetGeneration;
    /// <summary>是否已请求取消。</summary>
    public bool IsCancellationRequested => _source is not null && _source.IsCancelledFor(_targetGeneration);
}

/// <summary>纯函数式后台战术求解内核接口。</summary>
public interface ITacticalSolveKernel
{
    /// <summary>基于只读输入快照原地求解时间参数化轨迹。</summary>
    void Solve(TacticalInputSlot input, CommittedTrajectoryPlan output, ref SolveCancellationToken cancel);
}

/// <summary>异步战术求解宿主配置参数。</summary>
public readonly struct AsyncTacticalHostOptions
{
    /// <summary>默认配置。</summary>
    public static AsyncTacticalHostOptions Default => new()
    {
        InitialEstimateMs = 12f, MinEstimateMs = 8f, MaxEstimateMs = 25f, EwmaAlpha = 0.25f, WorkerWakePollMs = 50
    };

    /// <summary>初始估算（毫秒）。</summary>
    public float InitialEstimateMs { get; init; }
    /// <summary>下界（毫秒）。</summary>
    public float MinEstimateMs { get; init; }
    /// <summary>上界（毫秒）。</summary>
    public float MaxEstimateMs { get; init; }
    /// <summary>EWMA 平滑系数。</summary>
    public float EwmaAlpha { get; init; }
    /// <summary>等待信号唤醒周期（毫秒）。</summary>
    public int WorkerWakePollMs { get; init; }
}

/// <summary>战术计算执行器统一接口（生产异步宿主与离线确定性延迟执行器共用）。</summary>
public interface ITacticalComputeExecutor : IDisposable
{
    /// <summary>当前有效纪元号。</summary>
    ulong CurrentEpoch { get; }
    /// <summary>最近一次提交代际号。</summary>
    long LatestGeneration { get; }
    /// <summary>前向预测耗时估算（毫秒）。</summary>
    float EstimatedSolveLatencyMs { get; }
    /// <summary>前向预测耗时估算（秒）。</summary>
    float EstimatedSolveLatencySec { get; }
    /// <summary>已完成求解数。</summary>
    long CompletedSolveCount { get; }
    /// <summary>被抢占中止数。</summary>
    long PreemptedSolveCount { get; }
    /// <summary>失败异常数。</summary>
    long FailedSolveCount { get; }
    /// <summary>最近一次求解耗时（微秒）。</summary>
    long LastSolveDurationMicroseconds { get; }

    /// <summary>获取写槽并清空。</summary>
    TacticalInputSlot BeginSubmit();
    /// <summary>提交快照（仅边沿变化触发 P0 抢占取消）。</summary>
    long CommitSubmit(ComputeTriggerPriority priority, long sampledAtMs, float nowSec);
    /// <summary>尝试消费最新已发布方案。</summary>
    bool TryConsumeLatestPlan(out CommittedTrajectoryPlan plan);
    /// <summary>获取当前已消费方案。</summary>
    bool TryGetActivePlan(out CommittedTrajectoryPlan plan);
    /// <summary>递增纪元号并取消所有在途旧解。</summary>
    void InvalidateEpoch();
}
