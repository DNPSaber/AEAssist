using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading.Channels;
using AEAssist4.Framework.Async;
using AEAssist4.Framework.Services;

namespace AEAssist4.Framework.Log;

// 战斗日志后台异步 JSONL 写入器：有界 Channel（16384，满则丢弃写入并计数）+ 单消费者流式无 BOM UTF-8 落盘。
[SuppressMessage("AEAssist4", "AEAS0010", Justification = "Background file IO seam for structured combat log JSONL writer.")]
public sealed class CombatLogWriter : IDisposable
{
    private const int ChannelCapacity = 16384;
    private const int MaxBatchSize = 256;
    private const int FlushIntervalMs = 250;

    private enum WriteItemKind : byte
    {
        Start,
        Event,
        End,
        Flush,
    }

    private sealed record CombatLogWriteItem(
        WriteItemKind Kind,
        int Seq,
        long T,
        long M,
        long F,
        CombatLogLevel Level,
        CombatLogCategory Category,
        string Ev,
        string? Phase,
        long Pt,
        string? Src,
        string? Msg,
        IReadOnlyList<CombatLogField>? Fields,
        TaskCompletionSource? FlushTcs);

    private static readonly JsonWriterOptions JsonOptions = new()
    {
        Indented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly FileStream _stream;
    private readonly IClock? _clock;
    private readonly Action? _startupMaintenance;
    private readonly Channel<CombatLogWriteItem> _channel;
    private readonly CancellationTokenSource _abortCts;
    private readonly ArrayBufferWriter<byte> _buffer = new(4096);
    private readonly Utf8JsonWriter _writer;
    private readonly Task _consumerTask;

    private CombatLogWriteItem? _fallbackEndItem;
    private long _droppedCount;
    private long _reportedDropped;
    private int _lastSeq;
    private volatile bool _closed;
    private int _disposed;

    public CombatLogWriter(string filePath, IClock? clock = null)
        : this(filePath, clock, startupMaintenance: null)
    {
    }

    internal CombatLogWriter(string filePath, IClock? clock, Action? startupMaintenance)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        _clock = clock;
        _startupMaintenance = startupMaintenance;
        // 开放 FileShare.ReadWrite | FileShare.Delete，允许打包脚本与实时分析器在战斗进行中读取日志。
        _stream = new FileStream(
            filePath,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.ReadWrite | FileShare.Delete,
            bufferSize: 64 * 1024,
            useAsync: false);

        try
        {
            _abortCts = new CancellationTokenSource();
            _channel = Channel.CreateBounded<CombatLogWriteItem>(new BoundedChannelOptions(ChannelCapacity)
            {
                SingleReader = true,
                SingleWriter = false,
                // 满时 TryWrite 必须返回 false；只有显式刷盘请求通过 WriteAsync 等候空位。
                FullMode = BoundedChannelFullMode.Wait,
            });

            _writer = new Utf8JsonWriter(_buffer, JsonOptions);
            _consumerTask = Task.Run(ConsumeLoopAsync);
        }
        catch
        {
            _writer?.Dispose();
            _abortCts?.Dispose();
            _stream.Dispose();
            throw;
        }
    }

    public long DroppedCount => Interlocked.Read(ref _droppedCount);

    public bool WriteStartRecord(
        int seq,
        long t,
        long m,
        long f,
        string? phase,
        long pt,
        string? src,
        string? msg,
        IReadOnlyList<CombatLogField>? fields)
    {
        return EnqueueItem(new CombatLogWriteItem(
            WriteItemKind.Start,
            seq,
            t,
            m,
            f,
            CombatLogLevel.Info,
            CombatLogCategory.Combat,
            "combat.start",
            phase,
            pt,
            src,
            msg,
            fields,
            FlushTcs: null));
    }

    public bool WriteEventRecord(
        int seq,
        long t,
        long m,
        long f,
        CombatLogLevel level,
        CombatLogCategory category,
        string ev,
        string? phase,
        long pt,
        string? src,
        string? msg,
        IReadOnlyList<CombatLogField>? fields)
    {
        return EnqueueItem(new CombatLogWriteItem(
            WriteItemKind.Event,
            seq,
            t,
            m,
            f,
            level,
            category,
            ev,
            phase,
            pt,
            src,
            msg,
            fields,
            FlushTcs: null));
    }

    public void WriteEndRecord(
        int seq,
        long t,
        long m,
        long f,
        string? phase,
        long pt,
        string? src,
        string? msg,
        IReadOnlyList<CombatLogField>? fields)
    {
        if (_closed || Volatile.Read(ref _disposed) != 0)
            return;

        var item = new CombatLogWriteItem(
            WriteItemKind.End,
            seq,
            t,
            m,
            f,
            CombatLogLevel.Info,
            CombatLogCategory.Combat,
            "combat.end",
            phase,
            pt,
            src,
            msg,
            fields,
            FlushTcs: null);

        if (!_channel.Writer.TryWrite(item))
        {
            // Channel 满时保底留存 combat.end，确保消费者排空后写出收尾头。
            Interlocked.Exchange(ref _fallbackEndItem, item);
        }
    }

    public ContextFreeTask WaitForFlushAsync(CancellationToken cancellationToken = default)
    {
        if (_closed || Volatile.Read(ref _disposed) != 0)
            return _consumerTask;

        return WaitForFlushCoreAsync(cancellationToken);
    }

    private async ContextFreeTask WaitForFlushCoreAsync(CancellationToken cancellationToken)
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var flushItem = new CombatLogWriteItem(
            WriteItemKind.Flush,
            0,
            0,
            0,
            0,
            CombatLogLevel.Info,
            CombatLogCategory.Combat,
            string.Empty,
            null,
            0,
            null,
            null,
            null,
            tcs);

        try
        {
            await _channel.Writer.WriteAsync(flushItem, cancellationToken).ConfigureAwait(false);
        }
        catch (ChannelClosedException)
        {
            await _consumerTask.ConfigureAwait(false);
            return;
        }

        await tcs.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    public bool CloseAndFlush(TimeSpan timeout)
    {
        if (_closed && _consumerTask.IsCompleted)
            return true;

        _closed = true;
        _channel.Writer.TryComplete();

        var completed = false;
        try
        {
            completed = _consumerTask.Wait(timeout);
        }
        catch (AggregateException)
        {
            completed = true;
        }

        if (!completed)
        {
            try
            {
                _abortCts.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        return completed;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        // _abortCts 由 ConsumeLoopAsync 的 finally 块负责释放，避免超时未退出时并发触发 ObjectDisposedException。
        CloseAndFlush(TimeSpan.FromSeconds(2));
    }

    private bool EnqueueItem(CombatLogWriteItem item)
    {
        if (_closed || Volatile.Read(ref _disposed) != 0)
            return false;

        if (_channel.Writer.TryWrite(item))
            return true;

        Interlocked.Increment(ref _droppedCount);
        return false;
    }

    private async Task ConsumeLoopAsync()
    {
        TaskCompletionSource? activeFlush = null;
        try
        {
            if (_startupMaintenance is not null)
            {
                try
                {
                    _startupMaintenance();
                }
                catch (Exception ex)
                {
                    CoreLogger.Warning($"CombatLogWriter startup maintenance failed: {ex.Message}");
                }
            }

            var lastFlushMs = _clock?.ElapsedMs ?? 0;
            while (await _channel.Reader.WaitToReadAsync(_abortCts.Token).ConfigureAwait(false))
            {
                var batchCount = 0;
                while (batchCount < MaxBatchSize && _channel.Reader.TryRead(out var item))
                {
                    if (item.Kind == WriteItemKind.Flush)
                    {
                        activeFlush = item.FlushTcs;
                        _stream.Flush();
                        lastFlushMs = _clock?.ElapsedMs ?? lastFlushMs;
                        activeFlush?.TrySetResult();
                        activeFlush = null;
                        batchCount = 0;
                        continue;
                    }

                    WriteItemLine(item);
                    batchCount++;

                    if (_clock is not null)
                    {
                        var nowMs = _clock.ElapsedMs;
                        if (nowMs - lastFlushMs >= FlushIntervalMs)
                        {
                            _stream.Flush();
                            lastFlushMs = nowMs;
                            batchCount = 0;
                        }
                    }
                }

                if (batchCount > 0)
                {
                    _stream.Flush();
                    lastFlushMs = _clock?.ElapsedMs ?? lastFlushMs;
                }
            }

            var fallbackEnd = Interlocked.Exchange(ref _fallbackEndItem, null);
            if (fallbackEnd is not null)
                WriteItemLine(fallbackEnd);

            _stream.Flush();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"CombatLogWriter background loop stopped unexpectedly: {ex.Message}");
        }
        finally
        {
            // 消费者异常退出时先关闭入口，释放等待空位、正在刷盘和队列中的等待者。
            _closed = true;
            _channel.Writer.TryComplete();
            activeFlush?.TrySetCanceled();
            while (_channel.Reader.TryRead(out var leftover))
                leftover.FlushTcs?.TrySetCanceled();

            try
            {
                _stream.Flush();
            }
            catch (Exception)
            {
            }

            _stream.Dispose();
            _writer.Dispose();
            _abortCts.Dispose();
        }
    }

    private void FlushPendingDroppedIfAny(CombatLogWriteItem item)
    {
        // 队列积压时旧事件尚未写完，只在实际序号缺口或收尾处补记，避免抢在 combat.start 前写入。
        var dropped = DroppedCount - _reportedDropped;
        if (item.Kind != WriteItemKind.End)
            dropped = Math.Min(dropped, item.Seq - _lastSeq - 1L);
        if (dropped <= 0)
            return;

        _reportedDropped += dropped;
        _lastSeq = Math.Max(_lastSeq + 1, item.Seq - 1);
        var fields = new[] { CombatLogField.Int("dropped", dropped) };
        WriteEnvelope(
            _lastSeq,
            item.T,
            item.M,
            item.F,
            CombatLogLevel.Warning,
            CombatLogCategory.Combat,
            "log.dropped",
            item.Phase,
            item.Pt,
            nameof(CombatLogWriter),
            msg: null,
            fields);
    }

    private void WriteItemLine(CombatLogWriteItem item)
    {
        var pendingDrops = DroppedCount - _reportedDropped;
        if (item.Kind == WriteItemKind.End)
        {
            if (pendingDrops > 0)
                FlushPendingDroppedIfAny(item);
            _lastSeq = Math.Max(_lastSeq + 1, item.Seq);
        }
        else if (pendingDrops > 0 && item.Seq > _lastSeq + 1)
        {
            FlushPendingDroppedIfAny(item);
            _lastSeq = Math.Max(_lastSeq + 1, item.Seq);
        }
        else
        {
            // 无实际丢写时按消费者单调递增，避免多线程并发入队乱序造成虚假序号跳变。
            _lastSeq++;
        }

        WriteEnvelope(
            _lastSeq,
            item.T,
            item.M,
            item.F,
            item.Level,
            item.Category,
            item.Ev,
            item.Phase,
            item.Pt,
            item.Src,
            item.Msg,
            item.Fields);
    }

    private void WriteEnvelope(
        int seq,
        long t,
        long m,
        long f,
        CombatLogLevel level,
        CombatLogCategory category,
        string ev,
        string? phase,
        long pt,
        string? src,
        string? msg,
        IReadOnlyList<CombatLogField>? fields)
    {
        _buffer.Clear();
        _writer.Reset(_buffer);
        _writer.WriteStartObject();
        _writer.WriteNumber("seq", seq);
        _writer.WriteNumber("t", t);
        _writer.WriteNumber("m", m);
        if (f != 0)
            _writer.WriteNumber("f", f);

        _writer.WriteString("lvl", level.ToJsonValue());
        _writer.WriteString("cat", category.ToJsonValue());
        _writer.WriteString("ev", ev);

        if (!string.IsNullOrEmpty(phase))
        {
            _writer.WriteString("phase", phase);
            _writer.WriteNumber("pt", pt);
        }

        if (!string.IsNullOrEmpty(src))
            _writer.WriteString("src", LogSanitizer.Sanitize(src));

        if (!string.IsNullOrEmpty(msg))
            _writer.WriteString("msg", LogSanitizer.Sanitize(msg));

        if (fields is { Count: > 0 })
        {
            _writer.WritePropertyName("d");
            WriteFieldsObject(_writer, fields);
        }

        _writer.WriteEndObject();
        _writer.Flush();

        var newlineSpan = _buffer.GetSpan(1);
        newlineSpan[0] = (byte)'\n';
        _buffer.Advance(1);

        _stream.Write(_buffer.WrittenSpan);
    }

    private static void WriteFieldsObject(Utf8JsonWriter writer, IReadOnlyList<CombatLogField> fields)
    {
        writer.WriteStartObject();
        for (var i = 0; i < fields.Count; i++)
        {
            var field = fields[i];
            if (string.IsNullOrEmpty(field.Key))
                continue;

            writer.WritePropertyName(field.Key);
            WriteFieldValue(writer, in field);
        }

        writer.WriteEndObject();
    }

    private static void WriteFieldValue(Utf8JsonWriter writer, in CombatLogField field)
    {
        switch (field.Kind)
        {
            case CombatLogFieldKind.String:
                if (field.StringValue is null)
                    writer.WriteNullValue();
                else
                    writer.WriteStringValue(LogSanitizer.Sanitize(field.StringValue));
                break;

            case CombatLogFieldKind.Int64:
                writer.WriteNumberValue(field.Int64Value);
                break;

            case CombatLogFieldKind.UInt64:
                writer.WriteNumberValue(field.UInt64Value);
                break;

            case CombatLogFieldKind.Double:
                if (double.IsFinite(field.DoubleValue))
                    writer.WriteNumberValue(field.DoubleValue);
                else
                    writer.WriteNullValue();
                break;

            case CombatLogFieldKind.Bool:
                writer.WriteBooleanValue(field.BoolValue);
                break;

            case CombatLogFieldKind.Object:
                if (field.Children is null)
                    writer.WriteNullValue();
                else
                    WriteFieldsObject(writer, field.Children);
                break;

            case CombatLogFieldKind.Array:
                if (field.Children is null)
                {
                    writer.WriteNullValue();
                }
                else
                {
                    writer.WriteStartArray();
                    for (var i = 0; i < field.Children.Count; i++)
                    {
                        var child = field.Children[i];
                        WriteFieldValue(writer, in child);
                    }

                    writer.WriteEndArray();
                }

                break;

            default:
                writer.WriteNullValue();
                break;
        }
    }
}
