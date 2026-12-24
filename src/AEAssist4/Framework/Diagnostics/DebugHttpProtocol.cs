using System.Globalization;
using System.Text;

namespace AEAssist4.Framework.Diagnostics;

// 一个解析完成的请求。
//
// **只认 GET/POST、只认 `Content-Length`**：不接受 chunked、不管 TLS、不保持连接。这个端点只服务
// 回环上的一个调试客户端，HTTP 里那些"为了通用"的东西在这里只会变成没人测的攻击面。
public sealed record DebugHttpRequest(
    // 请求方法；已确认是 GET 或 POST。
    string Method,
    // 路径（不含 query）。
    string Path,
    // 原始 query 串（不含 '?'）；没有就是空串。
    string Query,
    // 头表，**键名大小写不敏感**。
    IReadOnlyDictionary<string, string> Headers,
    // 请求体：POST 按 `Content-Length` 读，GET 恒为空串。
    string Body);

// 一个待写出的响应。
public sealed record DebugHttpResponse(
    // HTTP 状态码。
    int Status,
    // Content-Type 头。
    string ContentType,
    // 响应体；`Content-Length` 按它的**字节**长度算，不按字符数。
    byte[] Body)
{
    public static DebugHttpResponse Json(int status, string json)
        => new(status, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json));

    public static DebugHttpResponse Text(int status, string text)
        => new(status, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(text));
}

// 一次读取的结果。**`Incomplete` 与 `Malformed` 分得开是这一层的核心**：前者是"还没收完，接着等"，
// 后者是"回 400"；混在一起就只能靠猜，而猜错的方向恰好是把一个还差几个字节的正常请求判死。
public enum DebugHttpReadOutcome : byte
{
    // 还没收完：`consumed == 0`，调用方把已收到的字节留着继续累积。
    Incomplete,
    // 畸形或超过上限：由调用方回 400。
    Malformed,
    // 解析完成，`consumed` 有效。
    Ok
}

// 最小 HTTP/1.1 服务端解析与序列化：纯函数、无状态且绝不外抛（异常状态统一落入结果枚举）。
public static class DebugHttpProtocol
{
    // 单行上限（请求行与每个头各算一行）。
    private const int MaxLineBytes = 8 * 1024;
    // 头块总长上限（含请求行，不含结尾空行）。
    internal const int MaxHeaderBytes = 16 * 1024;
    // 请求体上限。
    internal const int MaxBodyBytes = 64 * 1024;
    // 合法请求总字节上限（含 4 字节 "\r\n\r\n" 空行分隔符）。
    internal const int MaxRequestBytes = MaxHeaderBytes + 4 + MaxBodyBytes;

    public static DebugHttpReadOutcome ReadRequest(ReadOnlySpan<byte> bytes, out DebugHttpRequest request, out int consumed)
    {
        request = Empty;
        consumed = 0;
        if (bytes.Length == 0)
            return DebugHttpReadOutcome.Incomplete;

        var bodyStart = IndexOfHeaderEnd(bytes);
        if (bodyStart < 0)
        {
            // 还没见到空行：收到的东西已经超过头块上限就只能是畸形，不必再等。
            return bytes.Length > MaxHeaderBytes ? DebugHttpReadOutcome.Malformed : DebugHttpReadOutcome.Incomplete;
        }

        // bodyStart 是空行之后的偏移，头块本身是它前面那 4 个字节之前的部分。
        var headerLength = bodyStart - 4;
        if (headerLength > MaxHeaderBytes)
            return DebugHttpReadOutcome.Malformed;

        // 拒绝非 ASCII 头字节，避免 ASCII 解码把 >= 0x80 静默替换为 '?'。
        var headerSpan = bytes[..headerLength];
        for (var i = 0; i < headerSpan.Length; i++)
        {
            if (headerSpan[i] > 0x7F)
                return DebugHttpReadOutcome.Malformed;
        }

        var lines = Encoding.ASCII.GetString(headerSpan).Split("\r\n");
        if (lines.Length == 0 || lines[0].Length == 0 || lines[0].Length > MaxLineBytes)
            return DebugHttpReadOutcome.Malformed;

        var requestLine = lines[0].Split(' ');
        if (requestLine.Length != 3)
            return DebugHttpReadOutcome.Malformed;

        var method = requestLine[0];
        if (method is not ("GET" or "POST"))
            return DebugHttpReadOutcome.Malformed;

        var target = requestLine[1];
        if (target.Length == 0 || target[0] != '/')
            return DebugHttpReadOutcome.Malformed;

        var separator = target.IndexOf('?');
        var path = separator < 0 ? target : target[..separator];
        var query = separator < 0 ? string.Empty : target[(separator + 1)..];

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 1; index < lines.Length; index++)
        {
            var line = lines[index];
            if (line.Length > MaxLineBytes)
                return DebugHttpReadOutcome.Malformed;

            var colon = line.IndexOf(':');
            if (colon <= 0)
                return DebugHttpReadOutcome.Malformed;

            headers[line[..colon].Trim()] = line[(colon + 1)..].Trim();
        }

        var body = string.Empty;
        var length = 0;
        if (method == "POST")
        {
            // POST 没有 Content-Length 就是畸形：不接受"读到连接关闭为止"，那条路会让一个慢客户端
            // 把接受线程按在 socket 上。
            if (!headers.TryGetValue("Content-Length", out var declared)
                || !int.TryParse(declared, NumberStyles.None, CultureInfo.InvariantCulture, out length)
                || length < 0)
            {
                return DebugHttpReadOutcome.Malformed;
            }

            if (length > MaxBodyBytes)
                return DebugHttpReadOutcome.Malformed;

            if (bytes.Length - bodyStart < length)
                return DebugHttpReadOutcome.Incomplete;

            body = Encoding.UTF8.GetString(bytes.Slice(bodyStart, length));
        }

        request = new(method, path, query, headers, body);
        consumed = bodyStart + length;
        return DebugHttpReadOutcome.Ok;
    }

    public static byte[] WriteResponse(DebugHttpResponse response)
    {
        var head = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {response.Status} {Reason(response.Status)}\r\n"
            + $"Content-Type: {response.ContentType}\r\n"
            + $"Content-Length: {response.Body.Length}\r\n"
            // 一律关连接：没有 keep-alive，也就没有"半个请求还挂在连接上"那种状态。
            + "Connection: close\r\n"
            + "\r\n");

        var result = new byte[head.Length + response.Body.Length];
        head.CopyTo(result, 0);
        response.Body.CopyTo(result, head.Length);
        return result;
    }

    // 找 "\r\n\r\n" 的起点；返回值是**空行之后**的偏移（也就是 body 的起点），找不到返回 -1。
    private static int IndexOfHeaderEnd(ReadOnlySpan<byte> bytes)
    {
        for (var index = 0; index + 3 < bytes.Length; index++)
        {
            if (bytes[index] == (byte)'\r' && bytes[index + 1] == (byte)'\n'
                && bytes[index + 2] == (byte)'\r' && bytes[index + 3] == (byte)'\n')
            {
                return index + 4;
            }
        }

        return -1;
    }

    private static string Reason(int status) => status switch
    {
        200 => "OK",
        400 => "Bad Request",
        401 => "Unauthorized",
        403 => "Forbidden",
        404 => "Not Found",
        405 => "Method Not Allowed",
        429 => "Too Many Requests",
        500 => "Internal Server Error",
        503 => "Service Unavailable",
        _ => "Status"
    };

    private static readonly DebugHttpRequest Empty = new(
        string.Empty, string.Empty, string.Empty, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), string.Empty);
}
