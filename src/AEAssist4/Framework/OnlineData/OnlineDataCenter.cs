using System.Collections.Immutable;
using System.Net.Http;
using System.Text;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Async;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using Dalamud.Plugin;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.Framework.OnlineData;

// 宿主的后台在线数据中心。集中声明资源，消费者只读取已验证的不可变快照。
[Service]
public sealed class OnlineDataCenter : IDisposable
{
    private const string AeAssistResourcesRoot = "https://raw.githubusercontent.com/AEAssistDev/Resources/main/";
    internal const string AoeActionsFile = "AoeActions.json";
    internal const string TankDeathSentenceFile = "TankDeathSentence.json";
    internal const string InvincibleStatusFile = "InvincibleStatus.json";
    internal const string NoCastingStatusFile = "NoCastingStatusV2.json";
    internal const string MultiHitSharedVfxFile = "MultiHitSharedVfx.json";
    internal const string SharedDamageVfxFile = "SharedDamageVfx.json";
    internal const string SpreadDamageVfxFile = "SpreadDamageVfx.json";
    internal const string TankBusterVfxFile = "TankBusterVfx.json";

    // BossModReborn AIHintsBuilder 的 32 个核心无敌状态离线兜底基线（仅在尚未下载/缓存 InvincibleStatus.json 时启用）。
    public static readonly ImmutableHashSet<uint> BaselineInvincibleStatuses = ImmutableHashSet.Create(
        151u, 198u, 325u, 328u, 385u, 394u,
        469u, 529u, 592u, 656u, 671u, 775u,
        776u, 895u, 969u, 981u, 1240u, 1302u,
        1303u, 1567u, 1570u, 1697u, 1829u, 1936u,
        2413u, 2654u, 3012u, 3039u, 3052u, 3054u,
        4410u, 4175u);
    private readonly OnlineJsonResource<ImmutableHashSet<uint>> _aoeActions;
    private readonly OnlineJsonResource<ImmutableHashSet<uint>> _tankDeathSentence;
    private readonly OnlineJsonResource<ImmutableHashSet<uint>> _invincibleStatus;
    private readonly OnlineJsonResource<NoCastingStatusTable> _noCastingStatus;
    private readonly OnlineJsonResource<ImmutableHashSet<string>> _multiHitSharedVfx;
    private readonly OnlineJsonResource<ImmutableHashSet<string>> _sharedDamageVfx;
    private readonly OnlineJsonResource<ImmutableHashSet<string>> _spreadDamageVfx;
    private readonly OnlineJsonResource<ImmutableHashSet<string>> _tankBusterVfx;

    public OnlineDataCenter(IDalamudPluginInterface pluginInterface)
        : this(pluginInterface, configuration: null, pathLayout: null)
    {
    }

    [ActivatorUtilitiesConstructor]
    public OnlineDataCenter(
        IDalamudPluginInterface pluginInterface,
        Configuration? configuration,
        RuntimePathLayout? pathLayout)
    {
        var dataRoot = ResolveOnlineDataDirectory(pluginInterface, configuration, pathLayout);
        _aoeActions = CreateIdList(dataRoot, AoeActionsFile);
        _tankDeathSentence = CreateIdList(dataRoot, TankDeathSentenceFile);
        _invincibleStatus = CreateIdList(dataRoot, InvincibleStatusFile);
        _noCastingStatus = CreateNoCastingStatusTable(dataRoot);
        _multiHitSharedVfx = CreateVfxList(dataRoot, MultiHitSharedVfxFile);
        _sharedDamageVfx = CreateVfxList(dataRoot, SharedDamageVfxFile);
        _spreadDamageVfx = CreateVfxList(dataRoot, SpreadDamageVfxFile);
        _tankBusterVfx = CreateVfxList(dataRoot, TankBusterVfxFile);
    }

    internal static string ResolveOnlineDataDirectory(
        IDalamudPluginInterface pluginInterface,
        Configuration? configuration,
        RuntimePathLayout? pathLayout)
    {
        var hasOverride = RuntimePathLayout.TryNormalizeRootedDirectory(configuration?.DataRootOverride) is not null;
        var root = hasOverride && pathLayout is not null
            ? pathLayout.EffectiveDataRootDirectory
            : pluginInterface.GetPluginConfigDirectory();
        return Path.Combine(root, "OnlineData");
    }
    private readonly HttpClient _client = new()
    {
        Timeout = TimeSpan.FromSeconds(10),
        MaxResponseContentBufferSize = 256 * 1024
    };
    private readonly ManagedBackgroundWorkHost _work = new(nameof(OnlineDataCenter));
    private int _started;
    private int _manualRefreshInFlight;
    private int _disposed;

    /// <summary>来自在线资源或其有效缓存的AoE动作 ID。尚无有效名单时为 null。</summary>
    public IReadOnlySet<uint>? AoeActions => _aoeActions.Current;

    /// <summary>来自在线资源或其有效缓存的坦克死刑动作 ID。尚无有效名单时为 null。</summary>
    public IReadOnlySet<uint>? TankDeathSentence => _tankDeathSentence.Current;

    /// <summary>来自在线资源或其有效缓存的无敌状态 ID；尚无有效在线名单时回退到内置 32 项离线基线。</summary>
    public IReadOnlySet<uint>? InvincibleStatus => _invincibleStatus.Current ?? BaselineInvincibleStatuses;

    /// <summary>来自在线资源或其有效缓存的停手状态规则表。尚无有效名单时为 null。</summary>
    public NoCastingStatusTable? NoCastingStatusRules => _noCastingStatus.Current;

    /// <summary>要求本地玩家停手的状态 ID。尚无有效在线名单或缓存时为 null。</summary>
    public IReadOnlySet<uint>? NoCastingStatus => _noCastingStatus.Current?.StatusIds;

    internal OnlineResourceSnapshot<ImmutableHashSet<uint>> AoeActionsSnapshot => _aoeActions.Snapshot;
    internal OnlineResourceSnapshot<ImmutableHashSet<uint>> TankDeathSentenceSnapshot => _tankDeathSentence.Snapshot;
    internal OnlineResourceSnapshot<ImmutableHashSet<uint>> InvincibleStatusSnapshot => _invincibleStatus.Snapshot;
    internal OnlineResourceSnapshot<NoCastingStatusTable> NoCastingStatusSnapshot => _noCastingStatus.Snapshot;
    internal OnlineResourceSnapshot<ImmutableHashSet<string>> MultiHitSharedVfxSnapshot => _multiHitSharedVfx.Snapshot;
    internal OnlineResourceSnapshot<ImmutableHashSet<string>> SharedDamageVfxSnapshot => _sharedDamageVfx.Snapshot;
    internal OnlineResourceSnapshot<ImmutableHashSet<string>> SpreadDamageVfxSnapshot => _spreadDamageVfx.Snapshot;
    internal OnlineResourceSnapshot<ImmutableHashSet<string>> TankBusterVfxSnapshot => _tankBusterVfx.Snapshot;

    internal bool HasDamageVfx => _multiHitSharedVfx.Current is not null || _sharedDamageVfx.Current is not null
        || _spreadDamageVfx.Current is not null || _tankBusterVfx.Current is not null;

    private VfxPrefixCache? _multiHitSharedVfxCache;
    private VfxPrefixCache? _sharedDamageVfxCache;
    private VfxPrefixCache? _spreadDamageVfxCache;
    private VfxPrefixCache? _tankBusterVfxCache;

    internal DamageMarkerKind ClassifyDamageVfx(string path)
    {
        var multi = SyncVfxCache(_multiHitSharedVfx.Current, ref _multiHitSharedVfxCache);
        var shared = SyncVfxCache(_sharedDamageVfx.Current, ref _sharedDamageVfxCache);
        var spread = SyncVfxCache(_spreadDamageVfx.Current, ref _spreadDamageVfxCache);
        var tankBuster = SyncVfxCache(_tankBusterVfx.Current, ref _tankBusterVfxCache);
        return ClassifyDamageVfx(path, multi?.Strings, shared?.Strings, spread?.Strings, tankBuster?.Strings);
    }

    internal bool MatchesAnyDamageVfx(ReadOnlySpan<byte> path) =>
        ClassifyDamageVfx(path) != DamageMarkerKind.None;

    internal DamageMarkerKind ClassifyDamageVfx(ReadOnlySpan<byte> path)
    {
        var multi = SyncVfxCache(_multiHitSharedVfx.Current, ref _multiHitSharedVfxCache);
        var shared = SyncVfxCache(_sharedDamageVfx.Current, ref _sharedDamageVfxCache);
        var spread = SyncVfxCache(_spreadDamageVfx.Current, ref _spreadDamageVfxCache);
        var tankBuster = SyncVfxCache(_tankBusterVfx.Current, ref _tankBusterVfxCache);
        return ClassifyDamageVfx(path, multi?.AsciiPrefixes, shared?.AsciiPrefixes, spread?.AsciiPrefixes, tankBuster?.AsciiPrefixes);
    }

    internal static DamageMarkerKind ClassifyDamageVfx(ReadOnlySpan<byte> path, byte[][]? multiHitShared,
        byte[][]? shared, byte[][]? spread, byte[][]? tankBuster)
    {
        // 连续分摊路径可能命中普通分摊前缀；分散名单也与普通分摊名单有重叠。
        if (MatchesPrefix(path, multiHitShared))
            return DamageMarkerKind.MultiHitStack;
        if (MatchesPrefix(path, tankBuster))
            return DamageMarkerKind.TankBuster;
        if (MatchesPrefix(path, spread))
            return DamageMarkerKind.Spread;
        return MatchesPrefix(path, shared) ? DamageMarkerKind.Stack : DamageMarkerKind.None;
    }

    internal static byte[][] CompileVfxPrefixes(ImmutableHashSet<string> paths)
    {
        var ascii = new byte[paths.Count][];
        var index = 0;
        foreach (var item in paths)
            ascii[index++] = Encoding.ASCII.GetBytes(item.ToLowerInvariant());
        return ascii;
    }

    internal static DamageMarkerKind ClassifyDamageVfx(string path, IReadOnlySet<string>? multiHitShared,
        IReadOnlySet<string>? shared, IReadOnlySet<string>? spread, IReadOnlySet<string>? tankBuster)
    {
        // 连续分摊路径可能命中普通分摊前缀；分散名单也与普通分摊名单有重叠。
        if (MatchesPrefix(path, multiHitShared))
            return DamageMarkerKind.MultiHitStack;
        if (MatchesPrefix(path, tankBuster))
            return DamageMarkerKind.TankBuster;
        if (MatchesPrefix(path, spread))
            return DamageMarkerKind.Spread;
        return MatchesPrefix(path, shared) ? DamageMarkerKind.Stack : DamageMarkerKind.None;
    }

    private static DamageMarkerKind ClassifyDamageVfx(string path, string[]? multiHitShared,
        string[]? shared, string[]? spread, string[]? tankBuster)
    {
        if (MatchesPrefix(path, multiHitShared))
            return DamageMarkerKind.MultiHitStack;
        if (MatchesPrefix(path, tankBuster))
            return DamageMarkerKind.TankBuster;
        if (MatchesPrefix(path, spread))
            return DamageMarkerKind.Spread;
        return MatchesPrefix(path, shared) ? DamageMarkerKind.Stack : DamageMarkerKind.None;
    }

    private static bool MatchesPrefix(string path, string[]? prefixes)
    {
        if (prefixes is null)
            return false;
        for (var i = 0; i < prefixes.Length; i++)
            if (path.StartsWith(prefixes[i], StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    private static bool MatchesPrefix(ReadOnlySpan<byte> path, byte[][]? prefixes)
    {
        if (prefixes is null)
            return false;
        for (var i = 0; i < prefixes.Length; i++)
            if (StartsWithAsciiIgnoreCase(path, prefixes[i]))
                return true;
        return false;
    }

    private static bool StartsWithAsciiIgnoreCase(ReadOnlySpan<byte> path, byte[] prefix)
    {
        if (path.Length < prefix.Length)
            return false;
        for (var i = 0; i < prefix.Length; i++)
        {
            var a = path[i];
            var b = prefix[i];
            if (a == b)
                continue;
            // prefix 已预处理为小写 ASCII；仅将 path 中的 'A'..'Z' 转成小写。
            if ((uint)(a - 'A') <= ('Z' - 'A') && (a | 0x20) == b)
                continue;
            return false;
        }
        return true;
    }

    private static VfxPrefixCache? SyncVfxCache(ImmutableHashSet<string>? current, ref VfxPrefixCache? cacheSlot)
    {
        var existing = Volatile.Read(ref cacheSlot);
        if (ReferenceEquals(existing?.Source, current))
            return existing;
        if (current is null)
        {
            Volatile.Write(ref cacheSlot, null);
            return null;
        }

        var strings = new string[current.Count];
        var ascii = new byte[current.Count][];
        var index = 0;
        foreach (var item in current)
        {
            strings[index] = item;
            ascii[index] = Encoding.ASCII.GetBytes(item.ToLowerInvariant());
            index++;
        }
        var next = new VfxPrefixCache(current, strings, ascii);
        Volatile.Write(ref cacheSlot, next);
        return next;
    }

    private sealed record VfxPrefixCache(ImmutableHashSet<string> Source, string[] Strings, byte[][] AsciiPrefixes);

    private static bool MatchesPrefix(string path, IReadOnlySet<string>? prefixes)
    {
        if (prefixes is null)
            return false;
        foreach (var prefix in prefixes)
            if (path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    internal async ContextFreeTask RestoreFromCacheAsync(CancellationToken cancellationToken)
    {
        await _aoeActions.RestoreAsync(cancellationToken);
        await _tankDeathSentence.RestoreAsync(cancellationToken);
        await _invincibleStatus.RestoreAsync(cancellationToken);
        await _noCastingStatus.RestoreAsync(cancellationToken);
        await _multiHitSharedVfx.RestoreAsync(cancellationToken);
        await _sharedDamageVfx.RestoreAsync(cancellationToken);
        await _spreadDamageVfx.RestoreAsync(cancellationToken);
        await _tankBusterVfx.RestoreAsync(cancellationToken);
    }

    internal void Start()
    {
        if (Volatile.Read(ref _disposed) != 0 || Interlocked.Exchange(ref _started, 1) != 0)
            return;
        _ = _work.RunAsync(cancellationToken => Task.WhenAll(
            _aoeActions.RunAsync(_client, cancellationToken).AsTask(),
            _tankDeathSentence.RunAsync(_client, cancellationToken).AsTask(),
            _invincibleStatus.RunAsync(_client, cancellationToken).AsTask(),
            _noCastingStatus.RunAsync(_client, cancellationToken).AsTask(),
            _multiHitSharedVfx.RunAsync(_client, cancellationToken).AsTask(),
            _sharedDamageVfx.RunAsync(_client, cancellationToken).AsTask(),
            _spreadDamageVfx.RunAsync(_client, cancellationToken).AsTask(),
            _tankBusterVfx.RunAsync(_client, cancellationToken).AsTask()));
    }

    internal void RefreshNow()
    {
        if (Volatile.Read(ref _disposed) != 0)
            return;

        if (Volatile.Read(ref _started) != 0)
        {
            _aoeActions.Wake();
            _tankDeathSentence.Wake();
            _invincibleStatus.Wake();
            _noCastingStatus.Wake();
            _multiHitSharedVfx.Wake();
            _sharedDamageVfx.Wake();
            _spreadDamageVfx.Wake();
            _tankBusterVfx.Wake();
            return;
        }

        if (Interlocked.CompareExchange(ref _manualRefreshInFlight, 1, 0) != 0)
            return;

        if (Volatile.Read(ref _disposed) != 0)
        {
            Volatile.Write(ref _manualRefreshInFlight, 0);
            return;
        }

        _ = _work.RunAsync(token => RefreshAllAsync(token).AsTask());
    }

    private async ContextFreeTask RefreshAllAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.WhenAll(
                RefreshSafeAsync(_aoeActions, cancellationToken).AsTask(),
                RefreshSafeAsync(_tankDeathSentence, cancellationToken).AsTask(),
                RefreshSafeAsync(_invincibleStatus, cancellationToken).AsTask(),
                RefreshSafeAsync(_noCastingStatus, cancellationToken).AsTask(),
                RefreshSafeAsync(_multiHitSharedVfx, cancellationToken).AsTask(),
                RefreshSafeAsync(_sharedDamageVfx, cancellationToken).AsTask(),
                RefreshSafeAsync(_spreadDamageVfx, cancellationToken).AsTask(),
                RefreshSafeAsync(_tankBusterVfx, cancellationToken).AsTask()).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            if (exception is not (OperationCanceledException or ObjectDisposedException))
                CoreLogger.Warning($"Manual online data refresh failed: {exception.Message}");
        }
        finally
        {
            Volatile.Write(ref _manualRefreshInFlight, 0);
        }
    }

    private async ContextFreeTask RefreshSafeAsync<T>(OnlineJsonResource<T> resource, CancellationToken cancellationToken) where T : class
    {
        try
        {
            await resource.RefreshAsync(_client, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (ObjectDisposedException)
        {
        }
        catch (Exception exception)
        {
            CoreLogger.Warning($"Manual online data refresh failed: {exception.Message}");
        }
    }

    private static OnlineJsonResource<ImmutableHashSet<uint>> CreateIdList(string onlineDataDirectory, string fileName) =>
        new(new Uri(AeAssistResourcesRoot + fileName), Path.Combine(onlineDataDirectory, fileName),
            static ids => ids.Count > 0 && !ids.Contains(0));

    private static OnlineJsonResource<NoCastingStatusTable> CreateNoCastingStatusTable(string onlineDataDirectory) =>
        new(new Uri(AeAssistResourcesRoot + NoCastingStatusFile),
            Path.Combine(onlineDataDirectory, NoCastingStatusFile),
            IsValidNoCastingStatusTable,
            cacheFormatVersion: 3);

    internal static bool IsValidNoCastingStatusTable(NoCastingStatusTable table)
        => table.Count + table.HoldMovementStatusIds.Count is > 0 and <= 4096;

    private static OnlineJsonResource<ImmutableHashSet<string>> CreateVfxList(string onlineDataDirectory, string fileName) =>
        new(new Uri(AeAssistResourcesRoot + fileName), Path.Combine(onlineDataDirectory, fileName),
            IsValidVfxList);

    internal static bool IsValidVfxList(ImmutableHashSet<string> paths) => paths.Count is > 0 and <= 1024
        && paths.All(static path => path is { Length: > 4 and < 256 }
            && path.StartsWith("vfx/", StringComparison.OrdinalIgnoreCase)
            && !path.EndsWith('/') && !path.Contains("..", StringComparison.Ordinal)
            && path.All(static ch => char.IsAsciiLetterOrDigit(ch) || ch is '/' or '_' or '-' or '.'));

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        _work.StopWithCleanup(DisposeCachesAndTransportAsync, TimeSpan.FromMilliseconds(500));
    }

    private async ContextFreeTask DisposeCachesAndTransportAsync()
    {
        try
        {
            var disposeCaches = Task.WhenAll(
                _aoeActions.DisposeAsync().AsTask(),
                _tankDeathSentence.DisposeAsync().AsTask(),
                _invincibleStatus.DisposeAsync().AsTask(),
                _noCastingStatus.DisposeAsync().AsTask(),
                _multiHitSharedVfx.DisposeAsync().AsTask(),
                _sharedDamageVfx.DisposeAsync().AsTask(),
                _spreadDamageVfx.DisposeAsync().AsTask(),
                _tankBusterVfx.DisposeAsync().AsTask());
            await disposeCaches.ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            CoreLogger.Warning($"Online data cache disposal failed: {exception.Message}");
        }
        finally
        {
            try { _client.Dispose(); }
            catch (ObjectDisposedException) { }
        }
    }
}
