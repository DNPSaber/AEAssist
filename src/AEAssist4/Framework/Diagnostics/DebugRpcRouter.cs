using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using AEAssist4.Framework.Di;

namespace AEAssist4.Framework.Diagnostics;

// 调试端点路由与鉴权：同步调用 projector，线程封送由 DebugRpcServer 负责。
[Service]
public sealed class DebugRpcRouter(DebugProjector projector, DebugRpcState state, IDebugLogLevelController logLevel)
{
    public DebugHttpResponse Handle(DebugHttpRequest request)
    {
        // 顺序是刻意的：先令牌，再 Host。
        if (!HasValidToken(request))
            return DebugHttpResponse.Json(401, "{\"error\":\"unauthorized\"}");

        // 回环地址校验：防御浏览器 DNS rebinding（攻击页面携带非回环 Host 访问 127.0.0.1）。
        if (!HasLoopbackHost(request))
            return DebugHttpResponse.Json(403, "{\"error\":\"forbidden-host\"}");

        return request.Path switch
        {
            "/where" => OnlyGet(request, Where),
            "/snapshot" => OnlyGet(request, Snapshot),
            "/query" => OnlyGet(request, Query),
            "/loglevel" => OnlyPost(request, SetLogLevel),
            _ => DebugHttpResponse.Json(404, "{\"error\":\"unknown-endpoint\"}")
        };
    }

    private DebugHttpResponse Where()
    {
        var sections = new JsonArray();
        foreach (var info in projector.Sections)
            sections.Add(new JsonObject { ["name"] = info.Name, ["description"] = info.Description });

        var status = state.Status;
        return DebugHttpResponse.Json(200, new JsonObject
        {
            ["rpc"] = new JsonObject
            {
                ["enabled"] = status.Enabled,
                ["bound"] = status.Bound,
                ["url"] = status.Url,
                ["failureReason"] = status.FailureReason
            },
            ["sections"] = sections
        }.ToJsonString());
    }

    private DebugHttpResponse Snapshot()
    {
        var projection = projector.Project();

        var failures = new JsonArray();
        foreach (var failure in projection.Failures)
            failures.Add(new JsonObject { ["section"] = failure.Section, ["reason"] = failure.Reason.ToString() });

        // 与 Failures 分开：这些不是失败，是整份字节预算用完了。
        var truncated = new JsonArray();
        foreach (var name in projection.TruncatedSections)
            truncated.Add(name);

        return DebugHttpResponse.Json(200, new JsonObject
        {
            ["sections"] = projection.Sections,
            ["failures"] = failures,
            ["truncatedSections"] = truncated
        }.ToJsonString());
    }

    private DebugHttpResponse Query(DebugHttpRequest request)
    {
        var path = QueryValue(request, "path") ?? string.Empty;
        var result = projector.Query(path);

        if (!result.Found)
        {
            var keys = new JsonArray();
            foreach (var key in result.AvailableKeys)
                keys.Add(key);

            // 报**最后成功那一层**的键，不是空列表：调用方靠它继续往下问，不必先知道 schema。
            return DebugHttpResponse.Json(404, new JsonObject
            {
                ["path"] = path,
                ["availableKeys"] = keys
            }.ToJsonString());
        }

        return DebugHttpResponse.Json(200, new JsonObject
        {
            ["path"] = path,
            // **必须 `DeepClone`**：`Query` 返回的节点已经挂在投影树上，直接塞进另一棵树会抛
            // "The node already has a parent"。这是一条容易在真实排障时才撞上的坑，写成注释留在这里。
            ["value"] = result.Node?.DeepClone()
        }.ToJsonString());
    }

    private DebugHttpResponse SetLogLevel(DebugHttpRequest request)
    {
        var previous = logLevel.Current;
        var applied = logLevel.Set(request.Body);
        if (applied is null)
        {
            return DebugHttpResponse.Json(400, new JsonObject
            {
                ["error"] = "unknown-level",
                ["previous"] = previous
            }.ToJsonString());
        }

        return DebugHttpResponse.Json(200, new JsonObject
        {
            ["previous"] = applied,
            ["current"] = logLevel.Current
        }.ToJsonString());
    }

    private bool HasValidToken(DebugHttpRequest request)
    {
        var expected = state.Token;
        // 空令牌 = 还没生成：**拒掉一切**，不要让"服务还没起好"变成"没有令牌也能进"。
        if (string.IsNullOrEmpty(expected))
            return false;

        var provided = ExtractToken(request);
        if (provided is null)
            return false;

        // 长度不同时 `FixedTimeEquals` 自己返回 false，不必先比长度——先比长度就多了一条能短路的判据。
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected),
            Encoding.UTF8.GetBytes(provided));
    }

    private static string? ExtractToken(DebugHttpRequest request)
    {
        if (request.Headers.TryGetValue("Authorization", out var header))
        {
            const string Prefix = "Bearer ";
            if (header.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
                return header[Prefix.Length..].Trim();
        }

        return QueryValue(request, "token");
    }

    private static bool HasLoopbackHost(DebugHttpRequest request)
    {
        // HTTP/1.1 要求 Host。缺失时**拒绝**而不是放行——放行等于把这条守卫变成可选的。
        if (!request.Headers.TryGetValue("Host", out var host) || string.IsNullOrWhiteSpace(host))
            return false;

        var name = host.Trim();
        var bracket = name.IndexOf(']');
        if (name.StartsWith('[') && bracket > 0)
            name = name[..(bracket + 1)];
        else
        {
            var colon = name.IndexOf(':');
            if (colon >= 0)
                name = name[..colon];
        }

        return name.ToLowerInvariant() is "127.0.0.1" or "localhost" or "[::1]";
    }

    private static string? QueryValue(DebugHttpRequest request, string name)
    {
        foreach (var pair in request.Query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = pair.IndexOf('=');
            if (equals <= 0)
                continue;
            if (pair[..equals] != name)
                continue;

            // 令牌与路径都可能被百分号编码过；`UnescapeDataString` 对坏转义不抛，原样留下。
            return Uri.UnescapeDataString(pair[(equals + 1)..]);
        }

        return null;
    }

    private static DebugHttpResponse OnlyGet(DebugHttpRequest request, Func<DebugHttpResponse> handler)
        => request.Method == "GET" ? handler() : MethodNotAllowed();

    // 要为请求本身（`?path=`）那个重载。两个重载而不是一个 `Func<DebugHttpRequest, ...>`：
    // 后者会让不需要请求的那两个处理器挂一个用不上的形参。
    private static DebugHttpResponse OnlyGet(DebugHttpRequest request, Func<DebugHttpRequest, DebugHttpResponse> handler)
        => request.Method == "GET" ? handler(request) : MethodNotAllowed();

    private static DebugHttpResponse OnlyPost(DebugHttpRequest request, Func<DebugHttpRequest, DebugHttpResponse> handler)
        => request.Method == "POST" ? handler(request) : MethodNotAllowed();

    // 路径存在但方法不对：405 而不是 404——两者长得一样的话，"端点写错"与"方法写错"就分不开了。
    private static DebugHttpResponse MethodNotAllowed()
        => DebugHttpResponse.Json(405, "{\"error\":\"method-not-allowed\"}");
}
