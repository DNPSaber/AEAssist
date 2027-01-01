using System.Buffers;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Services;

using System.Diagnostics.CodeAnalysis;
namespace AEAssist4.Framework.Diagnostics;

// 回环 HTTP 服务器：接收连接并将路由取值封送到框架线程执行。
// 与 FrameworkThreadHandoff 不同，请求方只等待结果或超时，无需亲和回原线程，因此可用 TaskCompletionSource。
// Start() 绝不外抛（避免绑定失败阻塞插件加载）；Stop() 幂等并让在途请求尽快结束或超时。
[Service]
[SuppressMessage("AEAssist4", "AEAS0010",
    Justification = "Loopback HTTP server accepts on the thread pool by design; values are marshalled back to the framework thread.")]
public sealed class DebugRpcServer(
    FrameworkDispatcher dispatcher,
    DebugRpcRouter router,
    DebugRpcState state,
    Configuration configuration,
    IDebugRpcPaths paths,
    IClock clock) : IDisposable
{
    // 并发上限。**第 5 个直接回 429，不入队**：排队会让调用方等到超时，而"太忙"应该是一个
    // 立刻可见的答案——它与"框架线程卡住"是两件事，两件事不该长得一样。
    private const int MaxConcurrentRequests = 4;

    // 外层连接读取并发上限：限制进入路由槽位前并发读取套接字的连接数，防止慢连接突发堆积缓冲。
    private const int MaxConcurrentConnections = 32;

    // 等框架线程排空的上限。取值本身很便宜（读一个快照），2 秒已经远大于"卡了一下"。
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromMilliseconds(2000);

    // 累积缓冲一次给够：直接复用协议层最大合法请求长度（头块 16 KB + "\r\n\r\n" 4 B + body 64 KB）。
    private const int ReceiveBufferBytes = 8 * 1024;
    private const int AccumulatedBufferBytes = DebugHttpProtocol.MaxRequestBytes;

    private readonly SemaphoreSlim _slots = new(MaxConcurrentRequests, MaxConcurrentRequests);
    private readonly SemaphoreSlim _connections = new(MaxConcurrentConnections, MaxConcurrentConnections);

    private TcpListener? _listener;
    private RefCountedShutdown? _shutdown;
    private Task? _acceptLoop;
    private int _generation;

    // 超时之后排队的闭包仍会执行，用这个挡住停止之后的投影。`volatile` 是因为它被请求线程的
    // 闭包读、被 UI/释放路径的线程写。
    private volatile bool _running;
    private volatile bool _disposed;

    // 在途请求数。测试与状态行都读它——"忙"是可观测的事实，不该只能靠猜。
    public int InFlight
    {
        get
        {
            if (_disposed)
                return 0;
            try { return MaxConcurrentRequests - _slots.CurrentCount; }
            catch (ObjectDisposedException ex)
            {
                if (!_disposed)
                    BoundaryDiagnostics.Record(ex);
                return 0;
            }
        }
    }

    public void Start()
    {
        if (_disposed || _running)
            return;

        _running = true;
        Interlocked.Increment(ref _generation);
        TcpListener? listener = null;
        RefCountedShutdown? shutdown = null;
        try
        {
            // 令牌每次启动生成一次，之后不再变。`GetHexString` 走加密随机源。
            state.Token = RandomNumberGenerator.GetHexString(32);

            listener = new TcpListener(IPAddress.Loopback, configuration.DebugRpc.Port);
            listener.Start();
            _listener = listener;

            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var url = $"http://127.0.0.1:{port}";
            state.Status = new(Enabled: true, Bound: true, Url: url, FailureReason: null);
            DebugRpcDiscoveryFile.Write(paths.LogDirectory, state.Status, state.Token, clock.ElapsedMs);

            shutdown = new RefCountedShutdown();
            _shutdown = shutdown;
            _acceptLoop = Task.Run(() => AcceptLoopAsync(listener, shutdown));
            CoreLogger.Info($"Debug RPC listening on {url}");
        }
        catch (Exception exception)
        {
            BoundaryDiagnostics.Record(exception);
            // 绑不上（端口被占、权限不足）或后续启动失败时，关闭已启动的 listener 并把原因如实记进状态，然后继续跑插件。
            _running = false;
            _listener = null;
            state.Token = string.Empty;
            try { listener?.Stop(); }
            catch (SocketException boundaryError) { BoundaryDiagnostics.Record(boundaryError); }
            var currentShutdown = Interlocked.Exchange(ref _shutdown, null) ?? shutdown;
            currentShutdown?.CancelAndRelease();
            state.Status = new(Enabled: true, Bound: false, Url: null, FailureReason: exception.Message);
            CoreLogger.Error($"Debug RPC could not bind port {configuration.DebugRpc.Port}: {exception.Message}");
        }
    }

    public void Stop()
    {
        if (!_running && _listener is null)
            return;

        _running = false;
        Interlocked.Increment(ref _generation);

        var shutdown = Interlocked.Exchange(ref _shutdown, null);
        var listener = Interlocked.Exchange(ref _listener, null);

        shutdown?.Cancel();

        try
        {
            listener?.Stop();
        }
        catch (SocketException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            // 已经关掉。
        }

        // 等接受循环收工：`Stop()` 返回之后监听线程必须已经结束，否则下一次 `Start()` 会与它抢端口。
        // 只等接受循环、**不等在途请求**——在途请求持有独立引用计数并在收尾后自动释放 CTS。
        try
        {
            _acceptLoop?.Wait(RequestTimeout);
        }
        catch (AggregateException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            // 接受循环的异常已经在它自己内部记过日志。
        }

        _acceptLoop = null;
        shutdown?.Release();

        state.Token = string.Empty;
        state.Status = new(Enabled: configuration.DebugRpc.Enabled, Bound: false, Url: null, FailureReason: null);
        DebugRpcDiscoveryFile.Delete(paths.LogDirectory);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        Stop();
        _slots.Dispose();
        _connections.Dispose();
    }

    private async Task AcceptLoopAsync(TcpListener listener, RefCountedShutdown shutdown)
    {
        var cancellationToken = shutdown.Token;
        while (!cancellationToken.IsCancellationRequested)
        {
            var connectionAcquired = false;
            try
            {
                await _connections.WaitAsync(cancellationToken).ConfigureAwait(false);
                connectionAcquired = true;
                var client = await listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
                if (!shutdown.TryAcquire())
                {
                    client.Dispose();
                    connectionAcquired = false;
                    ReleaseSlot(_connections, cancellationToken);
                    return;
                }

                connectionAcquired = false;
                // 每个连接一个任务，不 await：接受循环必须立刻回去接下一个；并发读取连接数由 _connections 封顶。
                _ = HandleConnectionAsync(client, shutdown);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException
                || (ex is SocketException && (!_running || cancellationToken.IsCancellationRequested)))
            {
                if (connectionAcquired)
                    ReleaseSlot(_connections, cancellationToken);

                // 取消或监听器被关掉：这是正常的收工路径，不是故障。
                return;
            }
            catch (Exception ex)
            {
                BoundaryDiagnostics.Record(ex);
                if (connectionAcquired)
                    ReleaseSlot(_connections, cancellationToken);

                if (_running && !cancellationToken.IsCancellationRequested)
                    CoreLogger.Warning($"DebugRpcServer accept loop stopped unexpectedly: {ex.Message}");
                return;
            }
        }
    }

    private void ReleaseSlot(SemaphoreSlim slots, CancellationToken cancellationToken)
    {
        try { slots.Release(); }
        catch (ObjectDisposedException ex)
        {
            // A connection can outlive the accept loop during shutdown.
            if (!_disposed && _running && !cancellationToken.IsCancellationRequested)
                BoundaryDiagnostics.Record(ex);
        }
    }

    private async Task HandleConnectionAsync(TcpClient client, RefCountedShutdown shutdown)
    {
        var cancellationToken = shutdown.Token;
        try
        {
            using (client)
            {
                var acquired = false;
                try
                {
                    // 先读完请求再判并发：避免接收缓冲留有未读数据时直接关连接触发 TCP RST 导致 429 丢失，
                    // 同时让槽位仅包裹路由与封送阶段。
                    var request = await ReadRequestAsync(client, cancellationToken).ConfigureAwait(false);
                    if (request is null)
                    {
                        await TryWriteAsync(client, DebugHttpResponse.Json(400, "{\"error\":\"bad-request\"}")).ConfigureAwait(false);
                        return;
                    }

                    if (_disposed || !_running)
                    {
                        await TryWriteAsync(client, DebugHttpResponse.Json(503, "{\"error\":\"stopped\"}")).ConfigureAwait(false);
                        return;
                    }

                    acquired = await _slots.WaitAsync(0, cancellationToken).ConfigureAwait(false);
                    if (!acquired)
                    {
                        await TryWriteAsync(client, DebugHttpResponse.Json(429, "{\"error\":\"busy\"}")).ConfigureAwait(false);
                        return;
                    }

                    var response = await RouteAsync(request, cancellationToken).ConfigureAwait(false);
                    // 在写出响应字节前释放槽位，防止慢客户端阻塞导致并发槽位耗尽。
                    if (acquired)
                    {
                        acquired = false;
                        ReleaseSlot(_slots, cancellationToken);
                    }

                    await TryWriteAsync(client, response).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    // 服务器正在停止：在途连接随关闭安全退出，不记故障日志。
                }
                catch (ObjectDisposedException) when (_disposed || !_running || cancellationToken.IsCancellationRequested)
                {
                    // 服务器已停止或释放：在途连接安全退出。
                }
                catch (Exception exception)
                {
                    // 一个连接出事不能带走接受循环或留下未观察异常。
                    CoreLogger.Warning($"Debug RPC connection failed: {exception.Message}");
                }
                finally
                {
                    if (acquired)
                        ReleaseSlot(_slots, cancellationToken);
                }
            }
        }
        finally
        {
            shutdown.Release();
            ReleaseSlot(_connections, cancellationToken);
        }
    }

    private static async Task<DebugHttpRequest?> ReadRequestAsync(TcpClient client, CancellationToken cancellationToken)
    {
        var stream = client.GetStream();
        var chunk = ArrayPool<byte>.Shared.Rent(ReceiveBufferBytes);
        var accumulated = ArrayPool<byte>.Shared.Rent(AccumulatedBufferBytes);
        try
        {
            var length = 0;

            // 一个连接一个超时，并与服务器关闭令牌联动：慢客户端不能占着连接，服务器关闭也能立刻中断读取。
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            linked.CancelAfter(RequestTimeout);

            while (true)
            {
                var read = await stream.ReadAsync(chunk.AsMemory(0, ReceiveBufferBytes), linked.Token).ConfigureAwait(false);
                if (read <= 0)
                    return null;

                if (length + read > AccumulatedBufferBytes)
                    return null;

                chunk.AsSpan(0, read).CopyTo(accumulated.AsSpan(length));
                length += read;

                var outcome = DebugHttpProtocol.ReadRequest(accumulated.AsSpan(0, length), out var request, out _);
                if (outcome == DebugHttpReadOutcome.Incomplete)
                    continue;

                // 畸形请求与"读不出东西"对调用方是同一件事：回 400，不区分。
                return outcome == DebugHttpReadOutcome.Malformed ? null : request;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk, clearArray: true);
            ArrayPool<byte>.Shared.Return(accumulated, clearArray: true);
        }
    }

    private async Task<DebugHttpResponse> RouteAsync(DebugHttpRequest request, CancellationToken cancellationToken)
    {
        var generation = Volatile.Read(ref _generation);
        // 已经在框架线程上（模拟器里某些路径就是这样）就地取，省一次投递与等待。
        if (dispatcher.IsFrameworkThread)
            return HandleOnFrameworkThread(request, generation);

        var completion = new TaskCompletionSource<DebugHttpResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        dispatcher.Post(() => completion.TrySetResult(HandleOnFrameworkThread(request, generation)));

        try
        {
            return await completion.Task.WaitAsync(RequestTimeout, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // 服务器停止时立刻给在途调用方明确答复，不让其白等超时。
            return DebugHttpResponse.Json(503, "{\"error\":\"stopped\"}");
        }
        catch (TimeoutException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            // 帧循环卡住时这是唯一能给的答案：明确说"我没等到"，而不是把调用方挂到天荒地老。
            // 排队的那个闭包之后仍会跑，`TrySetResult` 那时自然丢弃结果——不会有人收到它。
            return DebugHttpResponse.Json(503, "{\"error\":\"framework-thread-timeout\"}");
        }
    }

    private DebugHttpResponse HandleOnFrameworkThread(DebugHttpRequest request, int generation)
    {
        if (!_running || generation != Volatile.Read(ref _generation))
            return DebugHttpResponse.Json(503, "{\"error\":\"stopped\"}");

        try
        {
            return router.Handle(request);
        }
        catch (Exception exception)
        {
            // 路由内部已经对 provider 做了逐 section 隔离；能走到这里的是别的东西坏了。
            CoreLogger.Warning($"Debug RPC routing failed: {exception.Message}");
            return DebugHttpResponse.Json(500, "{\"error\":\"routing-failed\"}");
        }
    }

    private static async Task TryWriteAsync(TcpClient client, DebugHttpResponse response)
    {
        try
        {
            // 不联动关闭令牌，确保停机时产生的 503 stopped 响应能真实写回，仍以 RequestTimeout 防止慢客户端阻塞。
            using var writeTimeout = new CancellationTokenSource(RequestTimeout);
            var bytes = DebugHttpProtocol.WriteResponse(response);
            var stream = client.GetStream();
            await stream.WriteAsync(bytes, writeTimeout.Token).ConfigureAwait(false);
            await stream.FlushAsync(writeTimeout.Token).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            // 调用方可能已经走了（`Connection: close` 之后立刻断开）或写超时。写失败不是服务端故障。
            CoreLogger.Warning($"Debug RPC could not write a response: {exception.Message}");
        }
    }

    private sealed class RefCountedShutdown
    {
        private readonly CancellationTokenSource _cts = new();
        private int _refs = 1;

        public CancellationToken Token => _cts.Token;

        public bool TryAcquire()
        {
            while (true)
            {
                var current = Volatile.Read(ref _refs);
                if (current <= 0)
                    return false;
                if (Interlocked.CompareExchange(ref _refs, current + 1, current) == current)
                    return true;
            }
        }

        public void Cancel()
        {
            try { _cts.Cancel(); }
            catch (ObjectDisposedException boundaryError) { BoundaryDiagnostics.Record(boundaryError); }
        }

        public void Release()
        {
            if (Interlocked.Decrement(ref _refs) == 0)
            {
                try { _cts.Dispose(); }
                catch (ObjectDisposedException boundaryError) { BoundaryDiagnostics.Record(boundaryError); }
            }
        }

        public void CancelAndRelease()
        {
            Cancel();
            Release();
        }
    }
}
