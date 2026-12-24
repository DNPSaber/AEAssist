using System.Collections.Immutable;
using System.Net;
using System.Net.Http;
using System.Text;
using AEAssist4.CombatRoutine.Repository;
using AEAssist4.Config;
using AEAssist4.Framework.OnlineData;
using Dalamud.Plugin;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 验证异步取消、并发集合修改、单飞门控与框架线程派发等线程安全回归修复。
public sealed class ThreadingAndAsyncSafetyTests
{
    private static CancellationToken TestCancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TimelineRepositoryService_ConcurrentAddRemoveAndProbe_NeverThrowsCollectionModified()
    {
        using var temp = new TemporaryDirectory();
        var config = new Configuration();
        var manifest = Encoding.UTF8.GetBytes("""
            {"schema":"aeassist4-timeline-repo-v1","id":"repo-a","displayName":"Example","official":false,"version":"1.0.0","updatedAt":"2024-05-01"}
            """);

        using var service = new TimelineRepositoryService(
            config,
            NullPluginInterface(temp.Path),
            Path.Combine(temp.Path, "Timelines"),
            new StubHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(manifest),
            })));

        const int iterations = 120;
        using var startBarrier = new Barrier(2);

        var writerTask = Task.Run(() =>
        {
            startBarrier.SignalAndWait(TestCancellation);
            for (var i = 0; i < iterations; i++)
            {
                var url = $"https://github.com/example/timelines-{i % 8}";
                service.AddSource(url, $"Label-{i}", out _);
                if (i % 2 == 0)
                    service.RemoveSource(url);
            }
        }, TestCancellation);

        var readerTask = Task.Run(async () =>
        {
            startBarrier.SignalAndWait(TestCancellation);
            for (var i = 0; i < iterations; i++)
            {
                var url = $"https://github.com/example/timelines-{i % 8}";
                _ = await service.ProbeSourceAsync(url, TestCancellation);
                _ = service.Snapshot.Sources.Count;
                service.ProbeAllSources();
            }
        }, TestCancellation);

        await Task.WhenAll(writerTask, readerTask);
    }

    [Fact]
    public async Task OnlineJsonResource_WakeRacingWithRunAsync_NeverThrowsObjectDisposedException()
    {
        using var temp = new TemporaryDirectory();
        var cachePath = Path.Combine(temp.Path, "AoeActions.json");
        var firstRefreshStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var refreshCount = 0;
        using var cts = new CancellationTokenSource();

        using var client = new HttpClient(new StubHandler(_ =>
        {
            var count = Interlocked.Increment(ref refreshCount);
            if (count == 1)
                firstRefreshStarted.TrySetResult();
            else if (count >= 25)
                cts.Cancel();

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("[100,200]", Encoding.UTF8, "application/json"),
            });
        }));

        await using var resource = new OnlineJsonResource<ImmutableHashSet<uint>>(
            new Uri("https://example.invalid/AoeActions.json"),
            cachePath,
            static ids => ids.Count > 0);

        var runTask = resource.RunAsync(client, cts.Token).AsTask();
        await firstRefreshStarted.Task.WaitAsync(TestCancellation);

        var wakeTask = Task.Run(async () =>
        {
            while (!runTask.IsCompleted)
            {
                resource.Wake();
                await Task.Yield();
            }
        }, TestCancellation);

        await Task.WhenAll(runTask, wakeTask);
        // 取消与释放后再唤醒一次，确保不会抛出 ObjectDisposedException。
        resource.Wake();
    }

    [Fact]
    public async Task GitHubContributorsService_EnsureLoadedAndRefreshNow_UseSingleFlightAndDisposeSafely()
    {
        using var temp = new TemporaryDirectory();
        var requestStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseResponse = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var requestCount = 0;

        using var client = new HttpClient(new StubHandler(async (req, ct) =>
        {
            if (req.RequestUri == GitHubContributorsService.ContributorsGraphDataUri)
            {
                Interlocked.Increment(ref requestCount);
                requestStarted.TrySetResult();
                return await releaseResponse.Task.WaitAsync(ct);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }));

        var service = new GitHubContributorsService(temp.Path, client);
        service.OnlineFetchEnabled = true;

        service.EnsureLoaded();
        await requestStarted.Task.WaitAsync(TestCancellation);

        // 首个请求仍在途时多次触发 RefreshNow，不应并发发起第二次 HTTP 请求。
        service.RefreshNow();
        service.RefreshNow();
        Assert.Equal(1, Volatile.Read(ref requestCount));

        // 释放挂起响应并确保服务能够安全释放而不抛出异常。
        releaseResponse.TrySetResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("[]", Encoding.UTF8, "application/json"),
        });

        service.Dispose();
        Assert.Equal(1, Volatile.Read(ref requestCount));
    }

    private static IDalamudPluginInterface NullPluginInterface(string configDirectory)
        => DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) => method.Name switch
        {
            "GetPluginConfigDirectory" => configDirectory,
            "SavePluginConfig" => null,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
        : HttpMessageHandler
    {
        public StubHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> handler)
            : this((req, _) => handler(req))
        {
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => handler(request, cancellationToken);
    }
}
