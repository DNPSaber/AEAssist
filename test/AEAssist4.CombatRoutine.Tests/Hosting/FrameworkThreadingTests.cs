using System.Diagnostics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Framework.Async;
using AEAssist4.Framework.Services;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 框架线程模型门禁：通过计数上下文验证 `ContextFreeTask` 不捕获同步上下文，以及调度器/定时器的单线程与阻塞释放行为。
[Collection(RuntimePerfCollection.Name)]
public sealed class FrameworkThreadingTests
{
    [Fact]
    public async Task ContextFreeTaskDoesNotCaptureTheAmbientSynchronizationContext()
    {
        var ambient = new CountingSynchronizationContext();
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(ambient);
        try
        {
            // 这条用例测的正是"续体落回哪个上下文"，所以它自己必须在同一个上下文下等完。
            await RunCaptureChecks(ambient);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    private static async Task RunCaptureChecks(CountingSynchronizationContext ambient)
    {
        // 对照组：普通 Task 不写 ConfigureAwait(false) 时确实会被捕获。
        // 先证明探针有效，否则下面那条断言即使通过也说明不了什么。
        var beforePlain = ambient.PostCount;
        await PlainDelay();
        Assert.True(ambient.PostCount > beforePlain, "the counting context failed to observe a capture, so the next assertion proves nothing");

        // 被测：ContextFreeTask 的调用方怎么写都不捕获。
        var before = ambient.PostCount;
        await DelayThroughContextFreeTask();
        Assert.Equal(before, ambient.PostCount);
    }

    [Fact]
    public void DispatcherPostBeforeMarkingTheFrameworkThreadThrows()
    {
        var dispatcher = new FrameworkDispatcher();
        Assert.Throws<InvalidOperationException>(() => dispatcher.Post(() => { }));
    }

    [Fact]
    public async Task DispatcherPostNeverRunsInlineOnTheCallingThread()
    {
        var dispatcher = new FrameworkDispatcher();
        dispatcher.MarkFrameworkThread();

        var ranOn = 0;
        await Task.Run(() => dispatcher.Post(() => ranOn = Environment.CurrentManagedThreadId), TestContext.Current.CancellationToken);

        // 跨线程 Post 必须入队，不得在调用线程就地执行。
        Assert.Equal(0, ranOn);

        // async 方法的续体可能落到另一条池线程，必须在 await 后重新标定当前线程为框架线程。
        var frameworkThread = Environment.CurrentManagedThreadId;
        dispatcher.MarkFrameworkThread();

        dispatcher.OnFrameworkUpdate();
        Assert.Equal(frameworkThread, ranOn);
    }

    [Fact]
    public void DispatcherDrainSurvivesAFailingCallback()
    {
        var dispatcher = new FrameworkDispatcher();
        dispatcher.MarkFrameworkThread();

        var ran = new List<string>();
        dispatcher.Post(() => { ran.Add("first"); throw new InvalidOperationException("boom"); });
        dispatcher.Post(() => ran.Add("second"));

        dispatcher.OnFrameworkUpdate();

        // 一个回调抛异常不能带走同批其余工作，也不能冒泡出去把本帧后续 IFrameworkUpdate 全跳过。
        Assert.Equal(["first", "second"], ran);
    }

    [Fact]
    public void SwitchToFrameworkThreadCompletesInlineWhenAlreadyOnTheFrameworkThread()
    {
        var dispatcher = new FrameworkDispatcher();
        dispatcher.MarkFrameworkThread();

        Assert.True(dispatcher.SwitchToFrameworkThread().GetAwaiter().IsCompleted);
    }

    [Fact]
    public void SwitchToFrameworkThreadThrowsBeforeMarkingTheFrameworkThread()
    {
        var dispatcher = new FrameworkDispatcher();

        // 和 Post 同口径：漏标记要当场抛，别把它推成某个 await 点上的异步失败。
        Assert.Throws<InvalidOperationException>(() => dispatcher.SwitchToFrameworkThread());
    }

    [Fact]
    public async Task SwitchToFrameworkThreadWaitsForTheDrainInsteadOfCompletingOnItsOwn()
    {
        var dispatcher = new FrameworkDispatcher();
        dispatcher.MarkFrameworkThread();
        var ct = TestContext.Current.CancellationToken;
        var enqueued = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resumedOn = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);

        var poster = Task.Run(() =>
        {
            var awaiter = dispatcher.SwitchToFrameworkThread().GetAwaiter();
            awaiter.OnCompleted(() =>
            {
                try
                {
                    awaiter.GetResult();
                    resumedOn.TrySetResult(Environment.CurrentManagedThreadId);
                }
                catch (Exception ex)
                {
                    resumedOn.TrySetException(ex);
                }
            });
            enqueued.TrySetResult();
        }, ct);

        await poster.WaitAsync(TimeSpan.FromSeconds(5), ct);
        await enqueued.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);
        Assert.False(resumedOn.Task.IsCompleted, "continuation completed before framework drain");

        dispatcher.MarkFrameworkThread();
        var frameworkThread = Environment.CurrentManagedThreadId;
        dispatcher.OnFrameworkUpdate();
        var landedThread = await resumedOn.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);
        Assert.Equal(frameworkThread, landedThread);
    }

    [Fact]
    public async Task SwitchToFrameworkThreadMarshalsFromAnotherThread()
    {
        var dispatcher = new FrameworkDispatcher();
        dispatcher.MarkFrameworkThread();
        var frameworkThread = Environment.CurrentManagedThreadId;

        // 多轮循环提高异步线程交接覆盖率，确保每次均切回框架线程。
        for (var round = 0; round < 20; round++)
        {
            var awaited = Task.Run(() => SwitchThenReportThread(dispatcher));
            PumpUntil(dispatcher, () => awaited.IsCompleted);

            Assert.True(awaited.IsCompleted, $"round {round}: SwitchToFrameworkThread never completed while the framework thread was pumping");

            // `PumpUntil` 已保证完成，此处 `await` 同步取结果而不阻塞线程池。
            var landedOn = await awaited;
            Assert.True(landedOn == frameworkThread, $"round {round}: continuation resumed on thread {landedOn}, not the framework thread {frameworkThread}");
        }
    }

    // 单线程契约：`PriorityQueue` 非线程安全，非框架线程注册必须当场抛出。
    [Fact]
    public void TimerManagerWaitFromAnotherThreadThrows()
    {
        var timers = NewTimers();

        var exception = RunOnAnotherThread(() => timers.Wait(100));

        Assert.IsType<InvalidOperationException>(exception);
    }

    [Fact]
    public void TimerManagerRegistrationFromAnotherThreadThrows()
    {
        var timers = NewTimers();
        // Wait 本身在框架线程上，没问题；出问题的是"续体在哪个线程上登记"。
        var delay = timers.Wait(1_000);

        // 直接走 awaiter 而不是 await 状态机：要断言的就是登记这一步。
        var exception = RunOnAnotherThread(() => delay.GetAwaiter().UnsafeOnCompleted(() => { }));

        Assert.IsType<InvalidOperationException>(exception);
    }

    [Fact]
    public void TimerManagerDeadlineIsMeasuredFromRegistration()
    {
        var clock = new FakeClock();
        var timers = NewTimers(clock);
        var frameworkThread = Environment.CurrentManagedThreadId;
        var resumedOn = 0;

        // async 在首个真 await 前同步执行，因此登记落在已标记的框架线程上，且到期时同线程内联完成。
        _ = ResumeAfterDelay(timers, 150, () => resumedOn = Environment.CurrentManagedThreadId);

        // deadline 为登记时刻加 150（见 `TimerManager.Wait`），少 1ms 不得触发。
        clock.Advance(149);
        timers.OnFrameworkUpdate();
        Assert.Equal(0, resumedOn);

        clock.Advance(1);
        timers.OnFrameworkUpdate();

        // 到期那次排空返回时续体必须已经跑完——这是"就在到期的那一帧内"的字面意思。
        Assert.Equal(frameworkThread, resumedOn);
    }

    [Fact]
    public void TimerManagerCancelsPendingWaitsOnDispose()
    {
        var timers = NewTimers();
        string? outcome = null;

        _ = AwaitThenRecord(timers, value => outcome = value);
        Assert.Null(outcome);

        timers.Dispose();

        // 取消的续体在 Dispose 里同步跑完，所以这里既不用等也不用 sleep。
        Assert.Equal("cancelled", outcome);
    }

    [Fact]
    public void TimerManagerWaitAfterDisposeIsCancelled()
    {
        var timers = NewTimers();
        timers.Dispose();

        // 已释放时 Wait 给的是"已完成但已取消"的条目：IsCompleted 恒真，状态机直接调 GetResult。
        Assert.Throws<TaskCanceledException>(() => timers.Wait(10).GetAwaiter().GetResult());
    }

    [Fact]
    public void TimerManagerDisposeCancelsAllTimersEvenWhenFirstContinuationThrows()
    {
        var timers = NewTimers();
        var secondCancelled = false;

        _ = AwaitAndThrowOnCancel(timers);
        _ = AwaitThenRecord(timers, value => secondCancelled = value == "cancelled");

        var ex = Record.Exception(timers.Dispose);
        Assert.Null(ex);
        Assert.True(secondCancelled);
    }

    private static async Task AwaitAndThrowOnCancel(TimerManager timers)
    {
        try
        {
            await timers.Wait(1_000);
        }
        catch (TaskCanceledException)
        {
            throw new InvalidOperationException("timer continuation boom");
        }
    }

    // 测试用可控时钟：只服务 TimerManager 的截止时间比较。
    private sealed class FakeClock : IClock
    {
        private long _elapsedMs;
        public long ElapsedMs => Volatile.Read(ref _elapsedMs);

        // 与 VirtualClock 同口径：毫秒推导，1ms 粒度。
        public long ElapsedMicroseconds => Volatile.Read(ref _elapsedMs) * 1_000L;

        public void Advance(long milliseconds) => Interlocked.Add(ref _elapsedMs, milliseconds);
    }

    // 模拟 ACR 重载时在框架线程同步释放存在在途写入的会话：在永不排空上下文中阻塞等待不得死锁。
    [Fact]
    public async Task SessionDisposeWithAnInFlightWriteCompletesUnderANeverDrainingContext()
    {
        using var directory = new TemporaryDirectory();
        var service = new RotationUiService();
        var session = service.CreateSession(
            new(new("package"), new("rotation")), PackageSessionKey.Create("threading"), directory.Path,
            Definition(), new HashSet<string> { "command" });

        // 堆一批写入，确保释放那一刻写循环确实还在跑（这正是触发条件）。
        for (var index = 0; index < 200; index++)
            Assert.True(session.SetControl("enabled", SettingValue.FromBool(index % 2 == 0)));

        var blocked = Task.Run(() =>
        {
            var previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(new NeverDrainingSynchronizationContext());
            try
            {
                session.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previous);
            }
        }, TestContext.Current.CancellationToken);

        // `WaitAsync` 超时会抛 `TimeoutException` 而不是返回 false，所以判据写成 catch——
        // 语义与 `blocked.Wait(15s) == false` 一致：卡住就是失败。
        try
        {
            await blocked.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
        }
        catch (TimeoutException)
        {
            Assert.Fail("session dispose deadlocked: a continuation waited for a synchronization context that is never drained");
        }
    }

    // ---- 辅助 ----

    private static RotationUi Definition() =>
        new(
            [new("enabled", "demo.enabled", UiControlKind.Toggle, SettingValue.FromBool(true))],
            [new("mode", "demo.mode", UiControlKind.Select, SettingValue.FromOptionKey("a"), [new("a", "demo.a")])],
            [new("command", "demo.command", new(65, Control: true), new(BindingKind.Command, "command"), Priority: 5)]);

    private static async Task PlainDelay() => await Task.Delay(1).ConfigureAwait(false);

    private static async ContextFreeTask DelayThroughContextFreeTask() => await Task.Delay(1).ConfigureAwait(false);

    private static async Task<int> SwitchThenReportThread(FrameworkDispatcher dispatcher)
    {
        await Task.Yield();
        await dispatcher.SwitchToFrameworkThread();
        return Environment.CurrentManagedThreadId;
    }

    // 单线程定时器：注册与到期都必须在这条被标记成"框架线程"的线程上。测试直接在测试线程上
    // 标记，整条路径于是就是单线程的——那也正是它不需要锁的原因。
    private static TimerManager NewTimers(IClock? clock = null)
    {
        var dispatcher = new FrameworkDispatcher();
        dispatcher.MarkFrameworkThread();
        return new TimerManager(clock ?? new FakeClock(), dispatcher);
    }

    // 在独立新建线程执行以保证非框架线程（避免 `Task.Run` 优先回落当前池线程导致假阴性）。
    private static Exception? RunOnAnotherThread(Action action)
    {
        Exception? captured = null;
        var thread = new Thread(() =>
        {
            captured = Record.Exception(action);
        });

        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(5)), "辅助线程没有在 5 秒内结束");
        return captured;
    }

    // 在框架线程上登记一次定时等待，到期时回调。async 方法在第一个真 await 之前同步跑，
    // 所以调用它的那一刻登记就发生了。
    private static async Task ResumeAfterDelay(TimerManager timers, int milliseconds, Action onResumed)
    {
        await timers.Wait(milliseconds);
        onResumed();
    }

    private static async Task AwaitThenRecord(TimerManager timers, Action<string> record)
    {
        try
        {
            await timers.Wait(1_000);
            record("completed");
        }
        catch (TaskCanceledException)
        {
            record("cancelled");
        }
    }

    private static void PumpUntil(FrameworkDispatcher dispatcher, Func<bool> done) => PumpUntil(done, dispatcher.OnFrameworkUpdate);

    private static void PumpUntil(Func<bool> done, Action pump)
    {
        var wait = new SpinWait();
        var spin = Stopwatch.StartNew();
        while (!done() && spin.ElapsedMilliseconds < 5_000)
        {
            pump();
            wait.SpinOnce();
        }
    }

    // 一个永不排空的上下文：Post 只入队，谁都不排空它。任何捕获到这个上下文的续体都会永远等下去。
    private sealed class NeverDrainingSynchronizationContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) { }
    }

    // 记账用上下文：只做一件事——数 Post 被调用了几次，然后就地执行以免测试挂住。
    private sealed class CountingSynchronizationContext : SynchronizationContext
    {
        private int _posts;

        public int PostCount => Volatile.Read(ref _posts);

        public override void Post(SendOrPostCallback d, object? state)
        {
            Interlocked.Increment(ref _posts);
            d(state);
        }
    }
}
