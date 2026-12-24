using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Lifecycle;
using AEAssist4.Framework.Log;

namespace AEAssist4.Framework.Services;

// 延时任务管理器：基于无锁单线程最小堆（O(log n)），由框架更新同步驱动。
// 跨线程调用 Wait 或登记续体会触发 EnsureFrameworkThread 异常，避免破坏非线程安全的 PriorityQueue。
// 续体在到期帧内联同步执行，等待方应保持轻量以避免拖慢同帧后续阶段。
[Service]
public sealed class TimerManager : IDisposable, IFrameworkUpdate
{
    int IFrameworkUpdate.Priority => UpdatePriorities.Timer;
    private readonly PriorityQueue<TimerEntry, long> _heap = new();
    private readonly FrameworkDispatcher _dispatcher;
    private readonly IClock _clock;
    private long _nextDeadline = long.MaxValue;
    private bool _disposed;

    public TimerManager(IClock clock, FrameworkDispatcher dispatcher)
    {
        _clock = clock;
        _dispatcher = dispatcher;
    }

    // 释放时不再检查框架线程：App.Shutdown 先取消 IFramework.Update 订阅再释放容器，此时到期路径已停止。
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        while (_heap.TryDequeue(out var entry, out _))
        {
            try
            {
                entry.Cancel();
            }
            catch (Exception ex)
            {
                CoreLogger.Error($"TimerManager cancellation threw during dispose: {ex}");
            }
        }
    }

    public TimerDelay Wait(int milliseconds)
    {
        _dispatcher.EnsureFrameworkThread();
        if (_disposed)
            return new TimerDelay(TimerEntry.Cancelled, _dispatcher);
        if (milliseconds <= 0)
            return new TimerDelay(TimerEntry.Completed, _dispatcher);

        var entry = new TimerEntry(_clock.ElapsedMs + milliseconds);
        _heap.Enqueue(entry, entry.Deadline);
        if (entry.Deadline < _nextDeadline)
            _nextDeadline = entry.Deadline;
        return new TimerDelay(entry, _dispatcher);
    }

    public void OnFrameworkUpdate()
    {
        var now = _clock.ElapsedMs;
        if (now < _nextDeadline) return;

        while (_heap.TryPeek(out var entry, out var deadline) && deadline <= now)
        {
            _heap.Dequeue();
            // 续体在这里同步执行（就在框架线程、就在本帧）。异常兜住：等待方的续体出问题
            // 不能带走定时器堆的推进，否则后面积压的定时器会一起卡住。
            try
            {
                entry.Complete();
            }
            catch (Exception ex)
            {
                CoreLogger.Error($"TimerManager continuation threw: {ex}");
            }
        }

        _nextDeadline = _heap.TryPeek(out _, out var nextDeadline) ? nextDeadline : long.MaxValue;
    }
}
