using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework.Log;

namespace AEAssist4.Framework.Async;

// Each service owns one host. Register work before shutdown can take its drain snapshot.
[SuppressMessage("AEAssist4", "AEAS0010", Justification = "Owns thread-pool scheduling, cancellation and bounded unload for background IO.")]
[SuppressMessage("AEAssist4", "AEAS0011", Justification = "Serializes task admission and shutdown across worker and framework threads.")]
internal sealed class ManagedBackgroundWorkHost(string owner) : IDisposable
{
    private readonly CancellationTokenSource _shutdown = new();
    private readonly object _gate = new();
    private readonly HashSet<Task> _pending = [];
    private bool _stopped;

    internal CancellationToken Token
    {
        get
        {
            lock (_gate)
                return _stopped ? new CancellationToken(true) : _shutdown.Token;
        }
    }

    internal CancellationTokenSource Link(CancellationToken caller, TimeSpan? timeout = null)
    {
        CancellationTokenSource source;
        lock (_gate)
            source = CancellationTokenSource.CreateLinkedTokenSource(
                _stopped ? new CancellationToken(canceled: true) : _shutdown.Token, caller);
        if (timeout.HasValue)
            source.CancelAfter(timeout.Value);
        return source;
    }

    internal Task Run(Action<CancellationToken> work,
        [CallerMemberName] string member = "", [CallerLineNumber] int line = 0) =>
        RunAsync(token =>
        {
            work(token);
            return Task.CompletedTask;
        }, member, line);

    internal Task RunAsync(Func<CancellationToken, Task> work,
        [CallerMemberName] string member = "", [CallerLineNumber] int line = 0) =>
        RunAsync(async token =>
        {
            await work(token).ConfigureAwait(false);
            return true;
        }, member, line);

    internal Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> work,
        [CallerMemberName] string member = "", [CallerLineNumber] int line = 0)
    {
        lock (_gate)
        {
            if (_stopped)
                return Task.FromCanceled<T>(new CancellationToken(true));
            var token = _shutdown.Token;
            var task = Task.Run(async () =>
            {
                try { return await work(token).ConfigureAwait(false); }
                catch (Exception ex)
                {
                    BoundaryDiagnostics.Record(ex, owner, member, line);
                    throw;
                }
            });
            _pending.Add(task);
            _ = task.ContinueWith(static (completed, state) =>
            {
                _ = completed.Exception;
                var host = (ManagedBackgroundWorkHost)state!;
                lock (host._gate)
                    host._pending.Remove(completed);
            }, this, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            return task;
        }
    }

    internal static ContextFreeTask RetryDelay(int milliseconds, CancellationToken token) =>
        Task.Delay(milliseconds, token);

    // Replay and test harnesses may wait for a specific generation outside the frame loop.
    internal static bool WaitForOffline(Task? task, TimeSpan timeout)
    {
        if (timeout != Timeout.InfiniteTimeSpan)
            ArgumentOutOfRangeException.ThrowIfLessThan(timeout, TimeSpan.Zero);
        return task is null || task.Wait(timeout);
    }

    public void Dispose() => Stop();

    internal void Stop(Action? release = null, TimeSpan? timeout = null) =>
        StopWithCleanup(release is null ? null : () =>
        {
            release();
            return default;
        }, timeout);

    internal void StopWithCleanup(Func<ContextFreeTask>? release, TimeSpan? timeout = null)
    {
        var drained = StopAsync(release).AsTask();
        if (!drained.Wait(timeout ?? TimeSpan.FromSeconds(2)))
            CoreLogger.Warning($"{owner} is still stopping. Deferring resource disposal.");
    }

    internal async ContextFreeTask StopAsync(Func<ContextFreeTask>? release)
    {
        Task[] tasks;
        lock (_gate)
        {
            if (_stopped)
                return;
            _stopped = true;
            tasks = [.. _pending];
        }

        // Cancellation callbacks may block or still be using resources after a worker exits.
        var cancelled = _shutdown.CancelAsync();
        try
        {
            // An idle host must not run blocking cleanup inline before the timeout starts.
            await Task.WhenAll([.. tasks, cancelled]).ConfigureAwait(
                release is null ? ConfigureAwaitOptions.None : ConfigureAwaitOptions.ForceYielding);
        }
        catch (Exception)
        {
            // Worker exceptions were sampled before their task completed.
            if (cancelled.Exception is { } error)
                BoundaryDiagnostics.Record(error.GetBaseException(), owner, "Cancel");
        }

        _shutdown.Dispose();
        if (release is null)
            return;
        try { await release(); }
        catch (Exception ex) { BoundaryDiagnostics.Record(ex, owner, "Release"); }
    }
}
