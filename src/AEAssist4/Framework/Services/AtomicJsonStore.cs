using System.Text.Json;
using System.Text.Json.Serialization;
using AEAssist4.Framework.Async;
using AEAssist4.Framework.Log;

using System.Diagnostics.CodeAnalysis;
namespace AEAssist4.Framework.Services;

// 原子 JSON 加载的恢复路径：主文件 / 备份文件 / 默认值。
public enum AtomicJsonRecoveryKind : byte
{
    /// <summary>从主文件恢复。</summary>
    Main,
    /// <summary>主文件损坏时从备份文件恢复。</summary>
    Backup,
    /// <summary>两者皆不可用时回退到默认值。</summary>
    Defaults
}

// 原子 JSON 加载结果：载荷 + 修订号 + 恢复路径。
public readonly record struct AtomicJsonLoadResult<T>(
    T Payload,
    long Revision,
    AtomicJsonRecoveryKind Recovery);

// 原子 JSON 保存结果类别。
public enum AtomicJsonSaveKind : byte
{
    /// <summary>已接受入队（**不代表已落盘**：真正的 I/O 失败记进 `State.LastFailure`，不抛）。</summary>
    Accepted,
    /// <summary>存储已关闭，写入被拒绝。</summary>
    RejectedClosed,
    /// <summary>修订过旧（被更新的写循环覆盖），写入被拒绝。</summary>
    RejectedStale
}

// 原子 JSON 保存结果：类别 + 修订号。
public readonly record struct AtomicJsonSaveResult(
    AtomicJsonSaveKind Kind,
    long Revision);

// 原子 JSON 存储的持久化状态（供 UI 展示上次成功/失败修订）。
public readonly record struct AtomicJsonStoreState(
    long LastSavedRevision,
    long LastFailedRevision,
    // 上次失败原因；无失败为 null。
    string? LastFailure)
{
    /// <summary>是否发生过失败。</summary>
    public bool HasFailure => LastFailure is not null;
}

// 原子 JSON 持久化：主/备份文件 + 修订号 + 串行写循环。
[SuppressMessage("AEAssist4", "AEAS0011",
    Justification = "The gate pairs the envelope with the file inside the write loop; callers only enqueue.")]
public sealed class AtomicJsonStore<T> : IAsyncDisposable
{
    private static readonly object PathLocksGate = new();
    private static readonly Dictionary<string, PathLockEntry> PathLocks = new(
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

    private readonly string _main;
    private readonly string _backup;
    private readonly string _lockKey;
    private readonly int _currentFormatVersion;
    private readonly T _defaults;
    private readonly IReadOnlyDictionary<int, Func<T, T>> _migrations;
    private readonly JsonSerializerOptions _json;
    private readonly object _gate = new();
    private Candidate? _pending;
    private ManagedBackgroundWorkHost? _work;
    private Task _writer = Task.CompletedTask;
    private bool _running;
    private long _highestQueuedRevision;
    private AtomicJsonStoreState _state;
    private bool _disposed;

    public AtomicJsonStore(string path, int currentFormatVersion, T defaults, IReadOnlyDictionary<int, Func<T, T>>? migrations = null, JsonSerializerOptions? json = null)
    {
        if (currentFormatVersion < 1) throw new ArgumentOutOfRangeException(nameof(currentFormatVersion));
        _main = path;
        _backup = path + ".bak";
        _lockKey = NormalizeLockKey(path);
        _currentFormatVersion = currentFormatVersion;
        _defaults = defaults;
        _migrations = migrations ?? new Dictionary<int, Func<T, T>>();
        _json = json is null ? new JsonSerializerOptions(JsonSerializerDefaults.Web) : new JsonSerializerOptions(json);
        _json.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
    }

    // 返回 ContextFreeTask：ACR 重载路径会在框架线程同步等待此链，防止续体被捕获回框架线程导致死锁。
    public ContextFreeTask<AtomicJsonLoadResult<T>> LoadAsync(CancellationToken cancellationToken = default)
        => LoadCoreAsync(cancellationToken, forEdit: false);

    // 文件暂时不可读时，不能用默认值或旧备份覆盖原件。
    internal ContextFreeTask<AtomicJsonLoadResult<T>> LoadForEditAsync(CancellationToken cancellationToken)
        => LoadCoreAsync(cancellationToken, forEdit: true);

    private async ContextFreeTask<AtomicJsonLoadResult<T>> LoadCoreAsync(CancellationToken cancellationToken, bool forEdit)
    {
        var main = await TryLoadAsync(_main, AtomicJsonRecoveryKind.Main, forEdit, cancellationToken);
        if (main is { } validMain) return validMain;
        var backup = await TryLoadAsync(_backup, AtomicJsonRecoveryKind.Backup, forEdit, cancellationToken);
        return backup ?? new(_defaults, 0, AtomicJsonRecoveryKind.Defaults);
    }

    public AtomicJsonStoreState State
    {
        get { lock (_gate) return _state; }
    }

    public AtomicJsonSaveResult QueueSave(T payload, long revision, CancellationToken cancellationToken = default)
    {
        if (revision < 1) throw new ArgumentOutOfRangeException(nameof(revision));
        lock (_gate)
        {
            if (_disposed) return new(AtomicJsonSaveKind.RejectedClosed, revision);
            if (revision < _highestQueuedRevision) return new(AtomicJsonSaveKind.RejectedStale, revision);
            _pending = new(payload, revision, cancellationToken);
            _highestQueuedRevision = revision;
            // 写循环放到池线程：CommitAsync 的建目录与 WriteThrough 打开在框架线程约耗时 0.9ms，
            // QueueSave 全在帧内热路径调用；由锁与 _pending 保持单写者与修订顺序。
            if (!_running)
            {
                _running = true;
                // 取消只影响单份修订，不能取消共用的写循环。
                _work ??= new(nameof(AtomicJsonStore<T>));
                _writer = _work.RunAsync(_ => WriteLoopAsync().AsTask());
            }
            return new(AtomicJsonSaveKind.Accepted, revision);
        }
    }

    // 等整条排队写入序列写完，不把可能出错的 writer 任务交给调用方。
    internal async ContextFreeTask SaveAsync(T payload, long revision, CancellationToken cancellationToken = default)
    {
        QueueSave(payload, revision, cancellationToken);
        await DrainAsync();
    }

    public async ContextFreeTask<AtomicJsonStoreState> DrainAsync()
    {
        while (true)
        {
            Task writer;
            lock (_gate) writer = _writer;
            await writer.ConfigureAwait(false);
            lock (_gate)
            {
                if (ReferenceEquals(writer, _writer) && !_running)
                    return _state;
            }
        }
    }

    public ValueTask DisposeAsync() => new(DisposeCoreAsync().AsTask());

    private async ContextFreeTask DisposeCoreAsync()
    {
        lock (_gate) _disposed = true;
        await DrainAsync();
        if (_work is not null)
            await _work.StopAsync(null);
    }

    private async ContextFreeTask WriteLoopAsync()
    {
        try
        {
            while (true)
            {
                Candidate candidate;
                lock (_gate)
                {
                    if (_pending is not { } next)
                    {
                        _running = false;
                        return;
                    }
                    candidate = next;
                    _pending = null;
                }
                try
                {
                    await CommitAsync(candidate, candidate.CancellationToken);
                    lock (_gate)
                    {
                        var updatedSavedRevision = Math.Max(_state.LastSavedRevision, candidate.Revision);
                        var shouldClearFailure = candidate.Revision >= _state.LastSavedRevision
                            && candidate.Revision >= _state.LastFailedRevision;
                        if (updatedSavedRevision != _state.LastSavedRevision || (shouldClearFailure && _state.LastFailure is not null))
                        {
                            _state = _state with
                            {
                                LastSavedRevision = updatedSavedRevision,
                                LastFailure = shouldClearFailure ? null : _state.LastFailure
                            };
                        }
                    }
                }
                catch (OperationCanceledException) when (candidate.CancellationToken.IsCancellationRequested)
                {
                    if (CoreLogger.IsDebugEnabled)
                        CoreLogger.Debug($"JSON store write cancelled before commit: {_main} (rev={candidate.Revision})");
                }
                catch (Exception ex)
                {
                    // 写入失败被记录为状态，而不是未被观察的任务异常；后续排队的修订版本仍可恢复。
                    string? previousFailure;
                    string failure;
                    lock (_gate)
                    {
                        previousFailure = _state.LastFailure;
                        failure = ex.GetType().Name;
                        _state = _state with
                        {
                            LastFailedRevision = candidate.Revision,
                            LastFailure = failure
                        };
                    }

                    // 仅在（文件 + 异常类型）变化时记录 Error（避免重复落盘失败刷屏导致 async sink 丢行）；
                    // 日志必须在锁外打印，因为 Error 级走同步落盘，握锁打印会阻塞框架线程上的 QueueSave。
                    if (!string.Equals(FailureKey(previousFailure), FailureKey(failure), StringComparison.Ordinal))
                        CoreLogger.Error($"JSON store write failed: {_main} ({failure})");
                    else if (CoreLogger.IsDebugEnabled)
                        CoreLogger.Debug($"JSON store write failed again: {_main} ({failure})");
                }
            }
        }
        catch
        {
            lock (_gate) _running = false;
            throw;
        }
    }

    // 失败去重键（文件路径 + 异常类型），确保不同文件各自独立首报 Error。
    private string FailureKey(string? failure) => failure is null ? string.Empty : $"{_main}|{failure}";

    private async ContextFreeTask CommitAsync(Candidate candidate, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var directory = Path.GetDirectoryName(_main);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        var temporary = $"{_main}.{Guid.NewGuid():N}.tmp";
        var moved = false;
        try
        {
            var envelope = new Envelope(_currentFormatVersion, candidate.Revision, candidate.Payload);
            // 异步释放也要 ConfigureAwait(false)：DisposeAsync 的续体同样会被捕获，
            // 而这条链正是被框架线程同步等待的那条（CA2007 会把漏写的挡成编译错误）。
            var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous | FileOptions.WriteThrough);
            await using (stream.ConfigureAwait(false))
            {
                await JsonSerializer.SerializeAsync(stream, envelope, _json, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                // FlushAsync 只排空托管缓冲区，原子替换之前仍需把数据刷到磁盘。
                stream.Flush(flushToDisk: true);
            }
            cancellationToken.ThrowIfCancellationRequested();
            // 同一规范化主文件在进程内可能被多个存储实例（如重载前后的旧/新会话）同时落盘；
            // 仅对同步替换临界区加引用计数路径锁，避免并发 File.Replace/Move 竞态且无常驻内存泄漏。
            var pathLock = AcquirePathLock(_lockKey);
            try
            {
                lock (pathLock)
                {
                    if (File.Exists(_main))
                        File.Replace(temporary, _main, _backup, true);
                    else
                        File.Move(temporary, _main);
                    moved = true;
                }
            }
            finally
            {
                ReleasePathLock(_lockKey, pathLock);
            }
        }
        finally
        {
            if (!moved)
            {
                try
                {
                    if (File.Exists(temporary))
                        File.Delete(temporary);
                }
                catch
                {
                    // 清理临时文件失败不得掩盖原始写入异常。
                }
            }
        }
    }

    private static string NormalizeLockKey(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch
        {
            return path;
        }
    }

    private static PathLockEntry AcquirePathLock(string key)
    {
        lock (PathLocksGate)
        {
            if (!PathLocks.TryGetValue(key, out var entry))
            {
                entry = new PathLockEntry();
                PathLocks[key] = entry;
            }
            entry.RefCount++;
            return entry;
        }
    }

    private static void ReleasePathLock(string key, PathLockEntry entry)
    {
        lock (PathLocksGate)
        {
            if (--entry.RefCount == 0 && PathLocks.TryGetValue(key, out var current) && ReferenceEquals(current, entry))
                PathLocks.Remove(key);
        }
    }

    private sealed class PathLockEntry
    {
        public int RefCount;
    }

    private async ContextFreeTask<AtomicJsonLoadResult<T>?> TryLoadAsync(string path, AtomicJsonRecoveryKind recovery, bool forEdit, CancellationToken cancellationToken)
    {
        try
        {
            var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
            await using (stream.ConfigureAwait(false))
            {
                var envelope = await JsonSerializer.DeserializeAsync<Envelope>(stream, _json, cancellationToken).ConfigureAwait(false);
                if (envelope is null || envelope.Payload is null || envelope.FormatVersion < 1 ||
                    envelope.FormatVersion > _currentFormatVersion || envelope.Revision < 0) return null;
                var payload = Migrate(envelope.Payload, envelope.FormatVersion, _currentFormatVersion, _migrations);
                return new(payload, envelope.Revision, recovery);
            }
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException)
        {
            if (forEdit && (ex is IOException or UnauthorizedAccessException) && !Directory.Exists(path))
                throw;
            CoreLogger.Warning($"JSON store could not load {recovery} file '{path}'; falling back: {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    public static T Migrate(T payload, int sourceVersion, int targetVersion, IReadOnlyDictionary<int, Func<T, T>> migrations)
    {
        if (sourceVersion < 1 || sourceVersion > targetVersion) throw new InvalidDataException("Unsupported store format version.");
        var current = payload;
        for (var version = sourceVersion; version < targetVersion; version++)
            current = migrations.TryGetValue(version, out var migration) ? migration(current) : throw new InvalidDataException($"Missing migration from version {version}.");
        return current;
    }
    // 内部结构：落盘 JSON 的信封。
    private sealed record Envelope(
        int FormatVersion,
        [property: JsonRequired] long Revision,
        [property: JsonRequired] T Payload);

    // 内部结构：待写回候选。
    private sealed record Candidate(
        T Payload,
        long Revision,
        CancellationToken CancellationToken);
}
