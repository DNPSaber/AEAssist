using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using AEAssist4.Config;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework.Services;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 调试服务器线程封送、超时、并发上限与生命周期测试。
// 全同步写法避免 `async` 续体切回线程池导致 `MarkFrameworkThread()` 标记失效。
[Collection(RuntimePerfCollection.Name)]
public sealed class DebugRpcThreadAffinityTests
{
    [Fact]
    public void ProjectionRunsOnTheFrameworkThread()
    {
        var probe = new ProbeProvider("probe");
        using var fixture = new ServerFixture([probe]);
        fixture.MarkFrameworkThread();
        fixture.Start();

        var (status, _) = fixture.Get("/snapshot");

        Assert.Equal(HttpStatusCode.OK, status);
        // 取值发生在框架线程上这条由机制保证：请求来自连接处理线程，闭包由排空线程执行。
        // 注意必须打 `/snapshot` 而不是 `/where`——后者只列 section 名单，根本不调 `Project`。
        Assert.True(probe.SawFrameworkThread);
    }

    [Fact]
    public void AStalledFrameLoopMakesTheRequestTimeOutInsteadOfHanging()
    {
        using var fixture = new ServerFixture([new ProbeProvider("probe")]);
        fixture.MarkFrameworkThread();
        fixture.Start();

        // 故意不排空：帧循环卡住就是这副样子。调用方必须在超时期限附近拿到明确答复。
        var stopwatch = Stopwatch.StartNew();
        var (status, body) = fixture.Get("/where", drain: false);
        stopwatch.Stop();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        Assert.Contains("framework-thread-timeout", body, StringComparison.Ordinal);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), $"took {stopwatch.Elapsed}");
    }

    [Fact]
    public void TwoConcurrentRequestsEachGetTheirOwnAnswer()
    {
        // 两个请求各自看到不同的值：路由器与服务器都不持有请求间共享的可变状态。
        using var fixture = new ServerFixture([new EchoProvider("first", "one"), new EchoProvider("second", "two")]);
        fixture.MarkFrameworkThread();
        fixture.Start();

        var first = fixture.BeginGet("/query?path=first.value");
        var second = fixture.BeginGet("/query?path=second.value");
        fixture.DrainUntil(() => first.IsCompleted && second.IsCompleted);

        Assert.Contains("\"one\"", fixture.Body(first), StringComparison.Ordinal);
        Assert.Contains("\"two\"", fixture.Body(second), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheFifthConcurrentRequestIsRejectedWith429()
    {
        using var fixture = new ServerFixture([new ProbeProvider("probe")]);
        fixture.MarkFrameworkThread();
        fixture.Start();

        var clients = new List<HttpClient>();
        var pending = new List<Task<HttpResponseMessage>>();
        // 各自使用独立 HttpClient：服务端响应附带 `Connection: close`，共享连接池在并发下偶发读到正在关闭的连接。
        for (var index = 0; index < 4; index++)
        {
            var client = fixture.NewClient();
            clients.Add(client);
            pending.Add(client.GetAsync(fixture.Url + "/where", TestContext.Current.CancellationToken));
        }

        try
        {
            var wait = new SpinWait();
            var deadline = Stopwatch.StartNew();
            while (fixture.InFlight < 4 && deadline.Elapsed < TimeSpan.FromSeconds(5))
                wait.SpinOnce();
            Assert.Equal(4, fixture.InFlight);

            // 第五发立刻被拒，而不是排队等到超时——"太忙"与"框架线程卡住"必须是两个不同的答案。
            using var fifthClient = fixture.NewClient();
            using var fifth = await fifthClient.GetAsync(fixture.Url + "/where", TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.TooManyRequests, fifth.StatusCode);

            // 收工：排空让前四发拿到答复，否则它们会在 2 秒后各自超时（那也算通过，但测试会慢 2 秒）。
            fixture.DrainUntil(() => pending.All(task => task.IsCompleted));
            foreach (var task in pending)
            {
                using var response = await task;
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }
        }
        finally
        {
            foreach (var client in clients)
                client.Dispose();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StopWhileARequestIsInFlightNeverLeavesTheCallerHanging(bool dispose)
    {
        using var fixture = new ServerFixture([new ProbeProvider("probe")]);
        fixture.MarkFrameworkThread();
        fixture.Start();

        using var client = fixture.NewClient();
        var pending = client.GetAsync(fixture.Url + "/where", TestContext.Current.CancellationToken);
        var wait = new SpinWait();
        var deadline = Stopwatch.StartNew();
        while (fixture.InFlight < 1 && deadline.Elapsed < TimeSpan.FromSeconds(5))
            wait.SpinOnce();
        Assert.Equal(1, fixture.InFlight);
        var failures = ShutdownErrors();

        // 在途请求还在等框架线程时就停：请求方必须拿到答复或明确失败。
        if (dispose)
            fixture.DisposeServer();
        else
            fixture.StopServer();

        using var response = await pending;
        Assert.True(
            response.StatusCode is HttpStatusCode.OK or HttpStatusCode.ServiceUnavailable,
            $"expected an answer or a clear failure, got {(int)response.StatusCode}");
        Assert.False(fixture.Status.Bound);
        Assert.Equal(failures, ShutdownErrors());

        static long ShutdownErrors() => BoundaryDiagnostics.Snapshot()["sites"]!.AsArray()
            .Where(row => row!["source"]!.GetValue<string>() == nameof(DebugRpcServer)
                && row["exception"]!.GetValue<string>() == nameof(ObjectDisposedException))
            .Sum(row => row!["count"]!.GetValue<long>());
    }

    [Fact]
    public void ABusyPortDisablesTheServerWithoutThrowing()
    {
        using var blocker = new TcpListener(IPAddress.Loopback, 0);
        blocker.Server.ExclusiveAddressUse = true;
        blocker.Start();
        var port = ((IPEndPoint)blocker.LocalEndpoint).Port;

        using var fixture = new ServerFixture([new ProbeProvider("probe")], port: port);
        // 不抛是这条的全部要点：`Start()` 会被 `CoreEntry.Initialize` 调到，
        // 异常穿出去在 Loader 路径上就是插件加载失败。
        fixture.Start();

        Assert.False(fixture.Status.Bound);
        Assert.False(string.IsNullOrWhiteSpace(fixture.Status.FailureReason));
    }

    [Fact]
    public void AnUnwritableDiscoveryDirectoryStillServesRequests()
    {
        // 在一个文件的路径上当目录用：`Directory.CreateDirectory` 必抛，且不依赖文件系统权限。
        var blocker = Path.Combine(Path.GetTempPath(), $"aeassist4-debug-rpc-blocker-{Guid.NewGuid():N}");
        File.WriteAllText(blocker, "x");
        try
        {
            using var fixture = new ServerFixture([new ProbeProvider("probe")], logDirectory: blocker);
            fixture.MarkFrameworkThread();
            fixture.Start();

            Assert.True(fixture.Status.Bound);
            Assert.False(File.Exists(fixture.DiscoveryFilePath));

            // 发现文件写不进去只意味着它不存在，端点照常回答。
            Assert.Equal(HttpStatusCode.OK, fixture.Get("/where").Status);
        }
        finally
        {
            File.Delete(blocker);
        }
    }

    [Fact]
    public void AfterStopThePortIsNoLongerListeningAndTheDiscoveryFileIsGone()
    {
        using var fixture = new ServerFixture([new ProbeProvider("probe")]);
        fixture.MarkFrameworkThread();
        fixture.Start();
        Assert.True(File.Exists(fixture.DiscoveryFilePath));

        var url = fixture.Url;
        fixture.StopServer();

        Assert.False(File.Exists(fixture.DiscoveryFilePath));
        using var client = fixture.NewClient();
        // 连接被拒——不是 404：端口上已经没有东西在听。
        Assert.ThrowsAny<Exception>(() => client.GetAsync(url + "/where", TestContext.Current.CancellationToken).GetAwaiter().GetResult());
    }

    // 记下 `Project` 到底跑在哪条线程上。
    private sealed class ProbeProvider(string name) : IDebugStateProvider
    {
        // 由夹具把真正的 dispatcher 塞进来（provider 自己造不出那个被标记的实例）。
        public Func<bool> DispatcherIsFrameworkThread { get; set; } = () => false;

        public bool SawFrameworkThread { get; private set; }

        public IReadOnlyList<DebugSectionInfo> Sections { get; } = [new(name, $"{name} probe")];

        public bool Project(string section, JsonObject target, DebugProjectionLimits limits)
        {
            SawFrameworkThread = DispatcherIsFrameworkThread();
            target["probe"] = name;
            return true;
        }
    }

    private sealed class EchoProvider(string name, string value) : IDebugStateProvider
    {
        public IReadOnlyList<DebugSectionInfo> Sections { get; } = [new(name, $"{name} echo")];

        public bool Project(string section, JsonObject target, DebugProjectionLimits limits)
        {
            target["value"] = value;
            return true;
        }
    }

    private sealed class FakePaths(string logDirectory) : IDebugRpcPaths
    {
        public string LogDirectory { get; } = logDirectory;
    }

    private sealed class InertLogLevel : IDebugLogLevelController
    {
        public string Current => "Information";

        public string? Set(string level) => "Information";
    }

    private sealed class ServerFixture : IDisposable
    {
        private readonly FrameworkDispatcher _dispatcher = new();
        private readonly DebugRpcState _state = new();
        private readonly Configuration _configuration = new();
        private readonly DebugRpcServer _server;
        private readonly string _logDirectory;

        public ServerFixture(IDebugStateProvider[] providers, int port = 0, string? logDirectory = null)
        {
            _logDirectory = logDirectory ?? Path.Combine(Path.GetTempPath(), $"aeassist4-debug-rpc-{Guid.NewGuid():N}");
            _configuration.DebugRpc.Port = port;
            _server = new DebugRpcServer(
                _dispatcher,
                new DebugRpcRouter(new DebugProjector(providers), _state, new InertLogLevel()),
                _state,
                _configuration,
                new FakePaths(_logDirectory),
                new Clock());

            foreach (var provider in providers)
                if (provider is ProbeProvider probe)
                    probe.DispatcherIsFrameworkThread = () => _dispatcher.IsFrameworkThread;
        }

        public string Url => _state.Status.Url ?? throw new InvalidOperationException("the server is not bound");

        public DebugRpcStatus Status => _state.Status;

        public int InFlight => _server.InFlight;

        public string DiscoveryFilePath => Path.Combine(_logDirectory, "debug-rpc.json");

        public bool Bound => _state.Status.Bound;

        public void MarkFrameworkThread() => _dispatcher.MarkFrameworkThread();

        public void Drain() => _dispatcher.OnFrameworkUpdate();

        public void Start() => _server.Start();

        public void StopServer() => _server.Stop();

        public void DisposeServer() => _server.Dispose();

        // 默认带上当前令牌：`Start()` 每次都会生成一个新的，测试不该各自记住它。
        // 令牌缺失/写错的路径由 `DebugRpcAuthTests` 单独钉住。
        public HttpClient NewClient()
        {
            var client = new HttpClient(new SocketsHttpHandler { UseProxy = false });
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _state.Token);
            return client;
        }

        public (HttpStatusCode Status, string Body) Get(string path, bool drain = true) => Send(path, drain);

        public Task<HttpResponseMessage> BeginGet(string path)
        {
            var client = NewClient();
            var pending = client.GetAsync(Url + path);
            _ = pending.ContinueWith(_ => client.Dispose(), TaskScheduler.Default);
            return pending;
        }

        public string Body(Task<HttpResponseMessage> pending)
        {
            using var response = pending.GetAwaiter().GetResult();
            return response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
        }

        // 在调用线程驱动排空（仅它已标记为框架线程）；20 秒超时容忍门禁多进程并行抢占，死锁仍必然失败。
        public void DrainUntil(Func<bool> done)
        {
            var wait = new SpinWait();
            var stopwatch = Stopwatch.StartNew();
            while (!done() && stopwatch.Elapsed < TimeSpan.FromSeconds(20))
            {
                Drain();
                wait.SpinOnce();
            }

            Assert.True(done(), $"the request did not complete within {stopwatch.Elapsed}");
        }

        public void Dispose()
        {
            _server.Dispose();
            if (Directory.Exists(_logDirectory))
                Directory.Delete(_logDirectory, recursive: true);
        }

        private (HttpStatusCode Status, string Body) Send(string path, bool drain)
        {
            using var client = NewClient();
            var pending = client.GetAsync(Url + path);
            if (drain)
                DrainUntil(() => pending.IsCompleted);
            else
            {
                var wait = new SpinWait();
                var stopwatch = Stopwatch.StartNew();
                while (!pending.IsCompleted && stopwatch.Elapsed < TimeSpan.FromSeconds(10))
                    wait.SpinOnce();
                Assert.True(pending.IsCompleted, "the undrained request did not time out within 10s");
            }

            using var response = pending.GetAwaiter().GetResult();
            var body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            return (response.StatusCode, body);
        }
    }
}
