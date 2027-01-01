using System.Text.Json.Nodes;
using AEAssist4.Framework.Async;
using AEAssist4.Framework.Diagnostics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Framework;

// Lifecycle guarantees for services that own IO resources.
public sealed class ManagedBackgroundWorkHostTests
{
    [Fact]
    public async Task LinkedRequestsRespectCallerTimeoutAndServiceCancellationIndependently()
    {
        using var host = new ManagedBackgroundWorkHost("Requests");
        using var caller = new CancellationTokenSource();
        using var request = host.Link(caller.Token);
        using var sibling = host.Link(CancellationToken.None);
        using var timed = host.Link(CancellationToken.None, TimeSpan.Zero);
        var timeout = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = timed.Token.Register(() => timeout.TrySetResult());
        await timeout.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.False(request.IsCancellationRequested);
        caller.Cancel();
        Assert.True(request.IsCancellationRequested);
        Assert.False(sibling.IsCancellationRequested);
        host.Stop();
        Assert.True(sibling.IsCancellationRequested);
    }

    [Fact]
    public async Task StopCancelsActiveWorkAndRejectsSubsequentDispatch()
    {
        using var host = new ManagedBackgroundWorkHost("ShutdownTest");
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = host.RunAsync(async token =>
        {
            started.TrySetResult();
            await Task.Delay(Timeout.Infinite, token);
        });
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        var released = false;
        host.Stop(() => released = worker.IsCompleted);
        Assert.True(released);
        Assert.True(worker.IsCanceled);
        Assert.True(host.Token.IsCancellationRequested);
        Assert.True(host.Run(_ => throw new InvalidOperationException()).IsCanceled);
    }

    [Fact]
    public async Task DrainTimeoutDefersReleaseUntilWorkFinishesEvenAfterRepeatedStop()
    {
        using var host = new ManagedBackgroundWorkHost("DeferredReleaseTest");
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = host.RunAsync(_ => finish.Task);
        host.Stop(() => released.SetResult(), TimeSpan.Zero);
        host.Stop(() => released.SetResult());
        Assert.False(released.Task.IsCompleted);
        finish.SetResult();
        await released.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.True(worker.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task AsyncCleanupWaitsForCancellationCallbacksAndDrainsWithoutBlockingTheCaller()
    {
        using var host = new ManagedBackgroundWorkHost("DelayedCancellation");
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = host.Token.Register(() => pending.Task.GetAwaiter().GetResult());
        var stopping = host.StopAsync(() =>
        {
            released.SetResult();
            return default;
        }).AsTask();
        try
        {
            Assert.False(stopping.IsCompleted);
            Assert.False(released.Task.IsCompleted);
            Assert.True(host.Token.IsCancellationRequested);
            using var duringShutdown = host.Link(CancellationToken.None, TimeSpan.FromMinutes(1));
            Assert.True(duringShutdown.IsCancellationRequested);
        }
        finally
        {
            pending.TrySetResult();
        }
        await stopping.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.True(released.Task.IsCompletedSuccessfully);
        using var afterShutdown = host.Link(TestContext.Current.CancellationToken);
        Assert.True(afterShutdown.IsCancellationRequested);
    }

    [Fact]
    public async Task StopCanTimeOutEvenWhenOnlySynchronousCleanupRemains()
    {
        using var host = new ManagedBackgroundWorkHost("IdleStop");
        using var continueCleanup = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var token = TestContext.Current.CancellationToken;
        var count = 0;
        var stop = Task.Run(() => host.Stop(() =>
        {
            Interlocked.Increment(ref count);
            entered.TrySetResult();
            continueCleanup.Wait(token);
            released.TrySetResult();
        }, TimeSpan.Zero), token);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
            await stop.WaitAsync(TimeSpan.FromSeconds(2), token);
            Assert.False(released.Task.IsCompleted);
        }
        finally
        {
            continueCleanup.Set();
            await stop.WaitAsync(TimeSpan.FromSeconds(5), token);
            await released.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
        }

        host.Stop(() => Interlocked.Increment(ref count));
        Assert.Equal(1, count);
    }

    [Fact]
    public void OfflineWaitAcceptsInfiniteTimeoutAndRejectsOtherNegativeValues()
    {
        Assert.True(ManagedBackgroundWorkHost.WaitForOffline(Task.CompletedTask, Timeout.InfiniteTimeSpan));
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Assert.False(ManagedBackgroundWorkHost.WaitForOffline(pending.Task, TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ManagedBackgroundWorkHost.WaitForOffline(Task.CompletedTask, TimeSpan.FromMilliseconds(-2)));
    }

    [Fact]
    public async Task FailuresAreCountedPerDispatchSiteWithinAService()
    {
        using var host = new ManagedBackgroundWorkHost("DispatchSites");
        for (var i = 0; i < 2; i++)
            await Assert.ThrowsAsync<IOException>(() => host.Run(_ => throw new IOException()));
        await Assert.ThrowsAsync<IOException>(() => host.RunAsync(_ => Task.FromException(new IOException())));

        var counts = BoundaryDiagnostics.Snapshot()["sites"]!.AsArray()
            .Where(row => row!["source"]!.GetValue<string>() == "DispatchSites")
            .Select(row => row!["count"]!.GetValue<long>()).Order().ToArray();
        Assert.Equal(new long[] { 1, 2 }, counts);
    }

    [Fact]
    public async Task WorkerFailureReachesCallerAndDebugProjectionWithoutSensitivePayload()
    {
        using var host = new ManagedBackgroundWorkHost("FaultedWorkerTest");
        var error = new IOException("private-payload");
        await Assert.ThrowsAsync<IOException>(() => host.Run(_ => throw error));
        host.Dispose();
        var target = new JsonObject();
        var provider = new FrameworkDebugStateProvider(new DebugRpcState());
        Assert.True(provider.Project("runtime", target, DebugProjectionLimits.Default));
        var rows = target["boundaryFailures"]!["sites"]!.AsArray();
        Assert.Contains(rows, row => row!["source"]!.GetValue<string>() == "FaultedWorkerTest"
            && row["exception"]!.GetValue<string>() == nameof(IOException));
        Assert.DoesNotContain("private-payload", rows.ToJsonString());
    }
}
