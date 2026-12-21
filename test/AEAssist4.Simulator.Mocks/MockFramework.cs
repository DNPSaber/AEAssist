using System.Collections.Concurrent;
using AEAssist4.Framework.Services;
using Dalamud.Plugin.Services;
using Dalamud.Utility;

namespace AEAssist4.Simulator.Mocks;

// `IFramework` 模拟实现：按 Dalamud 语义调度线程（已在框架线程则内联，否则入队于下次 `TriggerFrame` 执行）。
// `LastUpdate` / `UpdateDelta` 由模拟战斗世界的虚拟时钟供给（起点为 Unix epoch 常量，不与墙钟比较），保证进程内单一时基。
public class MockFramework(IClock clock) : IFramework
{
    private readonly ConcurrentQueue<Action> _posted = new();
    private readonly List<MockDebouncer> _debouncers = [];
    private readonly List<MockDebouncer> _debouncerScratch = [];
    private readonly object _debouncerSync = new();
    private readonly int _frameworkThreadId = Environment.CurrentManagedThreadId;
    private long _lastUpdateMs;
    private TimeSpan _updateDelta;

    public event IFramework.OnUpdateDelegate? Update;

    // 累计推进帧数，用于断言单步推演的求值次数（如 `CombatRunCheck.EvaluationsPerStep`）。
    public int FrameCount { get; private set; }

    public bool IsInFrameworkUpdateThread => Environment.CurrentManagedThreadId == _frameworkThreadId;
    public bool IsFrameworkUnloading => false;
    public DateTime LastUpdate => DateTime.UnixEpoch.AddMilliseconds(clock.ElapsedMs);
    // 虚拟时钟没有时区概念，本地与 UTC 是同一个读数。
    public DateTime LastUpdateUTC => LastUpdate;
    // 上一帧到这一帧之间模拟时间走了多少，不是墙钟走了多少。
    public TimeSpan UpdateDelta => _updateDelta;

    public void TriggerFrame()
    {
        FrameCount++;
        var elapsedMs = clock.ElapsedMs;
        _updateDelta = TimeSpan.FromMilliseconds(Math.Max(0, elapsedMs - _lastUpdateMs));
        _lastUpdateMs = elapsedMs;

        // 先清投递队列与到期防抖器、再发 Update：两者均在框架线程上、于本帧 Update 之前确定性执行。
        while (_posted.TryDequeue(out var action))
            action();
        FlushDueDebouncers(elapsedMs);
        Update?.Invoke(this);
    }

    public IDebouncer CreateDebouncer(TimeSpan delay, Action action)
    {
        var debouncer = new MockDebouncer(delay, action, clock, this);
        lock (_debouncerSync)
            _debouncers.Add(debouncer);
        return debouncer;
    }

    internal void UnregisterDebouncer(MockDebouncer debouncer)
    {
        lock (_debouncerSync)
            _debouncers.Remove(debouncer);
    }

    private void FlushDueDebouncers(long elapsedMs)
    {
        _debouncerScratch.Clear();
        lock (_debouncerSync)
        {
            if (_debouncers.Count == 0)
                return;
            _debouncerScratch.AddRange(_debouncers);
        }

        for (var i = 0; i < _debouncerScratch.Count; i++)
            _debouncerScratch[i].FlushIfDue(elapsedMs);
        _debouncerScratch.Clear();
    }

    public Task DelayTicks(long numTicks, CancellationToken cancellationToken) => Task.Delay(TimeSpan.FromMilliseconds(numTicks * 16), cancellationToken);

    public TaskFactory GetTaskFactory() => Task.Factory;

    public Task Run(Action action, CancellationToken cancellationToken) => Task.Run(action, cancellationToken);
    public Task<T> Run<T>(Func<T> action, CancellationToken cancellationToken) => Task.Run(action, cancellationToken);
    public Task Run(Func<Task> action, CancellationToken cancellationToken) => Task.Run(action, cancellationToken);
    public Task<T> Run<T>(Func<Task<T>> action, CancellationToken cancellationToken) => Task.Run(action, cancellationToken);

    // 已经在线程上就地跑（Dalamud 同样如此，避免无谓的排队）；否则排到下一帧。
    public Task RunOnFrameworkThread(Action action)
    {
        if (IsInFrameworkUpdateThread) { action(); return Task.CompletedTask; }

        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _posted.Enqueue(() =>
        {
            try { action(); completion.TrySetResult(); }
            catch (Exception ex) { completion.TrySetException(ex); }
        });
        return completion.Task;
    }

    public Task<T> RunOnFrameworkThread<T>(Func<T> func)
    {
        if (IsInFrameworkUpdateThread) return Task.FromResult(func());

        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _posted.Enqueue(() =>
        {
            try { completion.TrySetResult(func()); }
            catch (Exception ex) { completion.TrySetException(ex); }
        });
        return completion.Task;
    }

    public Task RunOnFrameworkThread(Func<Task> func)
    {
        if (IsInFrameworkUpdateThread) return func();

        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _posted.Enqueue(() => _ = Complete(func, completion));
        return completion.Task;
    }

    public Task<T> RunOnFrameworkThread<T>(Func<Task<T>> func)
    {
        if (IsInFrameworkUpdateThread) return func();

        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _posted.Enqueue(() => _ = Complete(func, completion));
        return completion.Task;
    }

    // 延迟后投递到框架线程。真实 Dalamud 按 tick 计数；模拟器只保证我们真正依赖的两点
    // ——延迟、以及在框架线程上执行——tick 精度在这里没有意义。
    public async Task RunOnTick(Action action, TimeSpan delay, int delayTicks, CancellationToken cancellationToken)
    {
        await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
        await RunOnFrameworkThread(action).ConfigureAwait(false);
    }

    public async Task RunOnTick(Func<Task> func, TimeSpan delay, int delayTicks, CancellationToken cancellationToken)
    {
        await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
        await RunOnFrameworkThread(func).ConfigureAwait(false);
    }

    public async Task<T> RunOnTick<T>(Func<T> func, TimeSpan delay, int delayTicks, CancellationToken cancellationToken)
    {
        await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
        return await RunOnFrameworkThread(func).ConfigureAwait(false);
    }

    public async Task<T> RunOnTick<T>(Func<Task<T>> func, TimeSpan delay, int delayTicks, CancellationToken cancellationToken)
    {
        await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
        return await RunOnFrameworkThread(func).ConfigureAwait(false);
    }

    private static async Task Complete(Func<Task> func, TaskCompletionSource completion)
    {
        try { await func().ConfigureAwait(false); completion.TrySetResult(); }
        catch (Exception ex) { completion.TrySetException(ex); }
    }

    private static async Task Complete<T>(Func<Task<T>> func, TaskCompletionSource<T> completion)
    {
        try { completion.TrySetResult(await func().ConfigureAwait(false)); }
        catch (Exception ex) { completion.TrySetException(ex); }
    }
}
