using System.Net;
using System.Text;

namespace AEAssist4.CombatRoutine.Tests;

// 可编程的 `HttpMessageHandler` 测试替身：支持同步与异步回调，并提供常用响应构造方法。
public sealed class StubHttpMessageHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _responder;

    public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
    {
        ArgumentNullException.ThrowIfNull(responder);
        _responder = (request, _) => Task.FromResult(responder(request));
    }

    public StubHttpMessageHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> responder)
    {
        ArgumentNullException.ThrowIfNull(responder);
        _responder = (request, _) => responder(request);
    }

    public StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder)
    {
        ArgumentNullException.ThrowIfNull(responder);
        _responder = responder;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        => _responder(request, cancellationToken);

    public static HttpResponseMessage Text(HttpStatusCode code, string content, string mediaType = "application/json")
        => new(code) { Content = new StringContent(content, Encoding.UTF8, mediaType) };

    public static HttpResponseMessage Bytes(HttpStatusCode code, byte[] bytes)
        => new(code) { Content = new ByteArrayContent(bytes) };

    public static HttpResponseMessage Empty(HttpStatusCode code)
        => new(code);
}
