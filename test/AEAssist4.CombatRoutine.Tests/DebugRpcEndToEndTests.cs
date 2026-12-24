using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Services;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 调试 RPC 端到端验收：真实 DI 容器、真实 section 与真实 socket，覆盖 `/where` → `/query` → 404 availableKeys → `POST /loglevel`。
[Collection("CoreLogger Dalamud sink")]
public sealed class DebugRpcEndToEndTests
{
    [Fact]
    public void TheRealContainerAnswersOverARealSocket()
    {
        // 自行安装 `CoreLogger` 级别开关（不依赖 App 初始化顺序），避免独占集合顺序变化导致 `/loglevel` 失效。
        using var logDir = new TemporaryDirectory();
        CoreLogger.Initialize(logDir.Path);
        try
        {
            using var host = new MockDalamudHost(new SimulatedCombatWorld());
            var services = new ServiceCollection();
            services.AddSingleton<IDalamudHost>(host);
            ServiceRegistrar.Register(services);
            using var provider = services.BuildServiceProvider();

            var configuration = provider.GetRequiredService<Configuration>();
            configuration.DebugRpc.Enabled = true;
            // 端口 0 = 拿一个临时端口。这条测试不该与真机上正开着的那个 27183 抢。
            configuration.DebugRpc.Port = 0;

            // 取值必须发生在被标记的那条线程上，而排空由测试驱动——所以本测试是同步方法，
            // 且 `Fetch` 在调用线程上排空（`async` 测试的续体可能被丢回池里，标记会静默失效）。
            var dispatcher = provider.GetRequiredService<FrameworkDispatcher>();
            dispatcher.MarkFrameworkThread();

            var state = provider.GetRequiredService<DebugRpcState>();
            using var server = provider.GetRequiredService<DebugRpcServer>();
            server.Start();
            try
            {
                Assert.True(state.Status.Bound, state.Status.FailureReason);

                using var client = new HttpClient(new SocketsHttpHandler { UseProxy = false });
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", state.Token);
                var url = state.Status.Url!;

                // 1. 发现。这条端点在实现上不读任何状态，所以它回答的是"你能问什么"。
                var where = Fetch(client, url + "/where", dispatcher, null, null);
                Assert.Equal(HttpStatusCode.OK, where.Status);
                var sections = Json(where.Body)["sections"]!.AsArray()
                    .Select(item => item!["name"]!.GetValue<string>())
                    .Order()
                    .ToArray();
                Assert.Equal(["actions", "config", "duty-flow", "frame", "identity", "mechanics", "runtime", "scheduler", "state", "stats", "targetSelection", "verdicts", "window"], sections);

                // 2. 问一个具体问题，拿一个具体答案。冷启动（没加载 rotation、没跑过帧）也得答得出来。
                var identity = Fetch(client, url + "/query?path=identity", dispatcher, null, null);
                Assert.Equal(HttpStatusCode.OK, identity.Status);
                var identityValue = Json(identity.Body)["value"]!.AsObject();
                Assert.True(identityValue.ContainsKey("diagnosticsEnabled"));

                // 3. 路径写错时，响应里带着最后成功那一层的键——排障的人靠它继续往下问，
                //    不必先知道 schema。这条是"无人值守"的关键，所以它在验收里。
                var miss = Fetch(client, url + "/query?path=identity.nope", dispatcher, null, null);
                Assert.Equal(HttpStatusCode.NotFound, miss.Status);
                Assert.NotEmpty(Json(miss.Body)["availableKeys"]!.AsArray());

                // 4. 唯一的写端点：把详细日志打开，好让下一次能拿到更多行。它必须真的落到配置上。
                var level = Fetch(client, url + "/loglevel", dispatcher, HttpMethod.Post, "debug");
                Assert.Equal(HttpStatusCode.OK, level.Status);
                Assert.Equal("Debug", Json(level.Body)["current"]!.GetValue<string>());
                Assert.True(configuration.CombatRoutine.VerboseLog);
            }
            finally
            {
                server.Stop();
            }
        }
        finally
        {
            CoreLogger.ResetMinimumLevel();
            CoreLogger.Shutdown();
        }
    }

    // 发一个请求，并在调用线程上驱动排空直到它完成——只有调用线程被标记成框架线程。
    private static (HttpStatusCode Status, string Body) Fetch(
        HttpClient client,
        string url,
        FrameworkDispatcher dispatcher,
        HttpMethod? method,
        string? body)
    {
        using var message = new HttpRequestMessage(method ?? HttpMethod.Get, url);
        if (body is not null)
            message.Content = new StringContent(body, Encoding.UTF8, "text/plain");

        var pending = client.SendAsync(message);
        var wait = new SpinWait();
        var stopwatch = Stopwatch.StartNew();
        while (!pending.IsCompleted && stopwatch.Elapsed < TimeSpan.FromSeconds(5))
        {
            dispatcher.OnFrameworkUpdate();
            wait.SpinOnce();
        }

        Assert.True(pending.IsCompleted, $"the request did not complete within {stopwatch.Elapsed}");
        using var response = pending.GetAwaiter().GetResult();
        return (response.StatusCode, response.Content.ReadAsStringAsync().GetAwaiter().GetResult());
    }

    private static JsonObject Json(string body) => JsonNode.Parse(body)!.AsObject();
}
