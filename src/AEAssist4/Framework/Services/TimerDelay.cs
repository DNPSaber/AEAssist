using System.Runtime.CompilerServices;

namespace AEAssist4.Framework.Services;

// 定时等待的 awaitable：将续体直接登记到单线程定时器条目，由 TimerManager.OnFrameworkUpdate 在框架线程同步调用。
public readonly struct TimerDelay
{
    private readonly TimerEntry? _entry;
    private readonly FrameworkDispatcher? _dispatcher;

    internal TimerDelay(TimerEntry? entry, FrameworkDispatcher? dispatcher)
    {
        _entry = entry;
        _dispatcher = dispatcher;
    }

    public TimerDelayAwaiter GetAwaiter() => new(_entry, _dispatcher);
}

// awaiter：已到期/已取消就同步完成；否则把续体登记进条目。
public readonly struct TimerDelayAwaiter : ICriticalNotifyCompletion
{
    private readonly TimerEntry? _entry;
    private readonly FrameworkDispatcher? _dispatcher;

    internal TimerDelayAwaiter(TimerEntry? entry, FrameworkDispatcher? dispatcher)
    {
        _entry = entry;
        _dispatcher = dispatcher;
    }

    public bool IsCompleted => _entry is null || _entry.IsCompleted;

    // 取消（TimerManager 被释放）要按 await 的常规语义抛出，等待方才能发现这次等待没成功。
    public void GetResult() => _entry?.ThrowIfCancelled();

    public void OnCompleted(Action continuation) => Register(continuation);

    public void UnsafeOnCompleted(Action continuation) => Register(continuation);

    private void Register(Action continuation)
    {
        // _entry 与 _dispatcher 总是成对构造；default(TimerDelay) 两个都是 null，而那时的
        // IsCompleted 恒真，状态机根本不会走到登记这一步。留着这道检查是为了手工调
        // OnCompleted 的调用方，不是 await 路径。
        if (_entry is null)
            throw new InvalidOperationException("TimerDelay must come from TimerManager.Wait.");

        // 强校验框架线程，防止跨线程登记导致 _continuation 竞争或静默挂起。
        _dispatcher!.EnsureFrameworkThread();
        _entry.SetContinuation(continuation);
    }
}

// 定时器堆里的单个条目，同时承载"等待方登记的续体"。
//
// 无锁：登记与完成都只发生在框架线程上（登记由 `TimerDelayAwaiter.Register` 的检查把关，
// 完成走 `TimerManager.OnFrameworkUpdate` 与 `Dispose`）。
internal sealed class TimerEntry
{
    // 两个共用实例：`Wait(≤0)` 立即完成，`Wait` 撞上已释放立即取消。它们不持有续体
    // （IsCompleted 恒真，状态机不会走到登记那一步）。
    internal static readonly TimerEntry Completed = new(long.MinValue, finished: true, cancelled: false);
    internal static readonly TimerEntry Cancelled = new(long.MinValue, finished: true, cancelled: true);

    private Action? _continuation;
    private bool _finished;
    private bool _cancelled;

    private TimerEntry(long deadline, bool finished, bool cancelled)
    {
        Deadline = deadline;
        _finished = finished;
        _cancelled = cancelled;
    }

    internal TimerEntry(long deadline) : this(deadline, finished: false, cancelled: false) { }

    internal long Deadline { get; }

    internal bool IsCompleted => _finished;

    internal void ThrowIfCancelled()
    {
        if (_cancelled)
            throw new TaskCanceledException("The wait was cancelled because TimerManager was disposed.");
    }

    // 等待方登记续体：框架线程，且此刻必定还没完成（`IsCompleted` 刚在同一线程上求值过 false，
    // 中间插不进到期路径）。所以这里既不需要锁，也不需要"已到期就地续下去"那个分支。
    internal void SetContinuation(Action continuation)
    {
        if (_continuation is not null)
            throw new InvalidOperationException("TimerDelay can only be awaited once.");
        _continuation = continuation;
    }

    // 到期：框架线程的到期路径调用，续体就在这里、就在本帧内同步跑完。
    internal void Complete() => Finish(cancelled: false);

    // 取消：TimerManager 释放时调用，等待方拿到 TaskCanceledException。
    internal void Cancel() => Finish(cancelled: true);

    private void Finish(bool cancelled)
    {
        if (_finished) return;
        _finished = true;
        _cancelled = cancelled;
        var continuation = _continuation;
        _continuation = null;
        continuation?.Invoke();
    }
}
