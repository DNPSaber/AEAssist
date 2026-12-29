using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.Framework.Services;

/// <summary>
/// 独立外部编辑器工具包管理服务：
/// 负责定位 <c>Timeline Studio</c> 与 <c>AEAssist4.Studio</c> 入口，并在生产布局下按需从 GitHub Releases
/// 下载、校验与原子更新 <c>AEAssist4-Tools.zip</c> 至持久化目录 <c>{DataRoot}/Tools/</c>。
/// </summary>
[Service]
[SuppressMessage("AEAssist4", "AEAS0010",
    Justification = "Downloads and extracts studio tools zip off the framework thread; UI reads immutable snapshots.")]
[SuppressMessage("AEAssist4", "AEAS0011",
    Justification = "Synchronizes single in-flight tools download lifecycle across background and framework threads.")]
public sealed class StudioToolsService : IDisposable
{
    /// <summary>工具包清单文件名。</summary>
    public const string ManifestFileName = "tools-manifest.json";

    /// <summary>写入工具根目录的宿主路径指针文件名（供离线双击启动编辑器发现内置基线）。</summary>
    public const string RuntimePathsFileName = "runtime-paths.json";

    /// <summary>Release 工具包资产文件名。</summary>
    public const string ToolsArchiveFileName = "AEAssist4-Tools.zip";

    private const string DefaultRepoSlug = "AEAssistDev/AEAssist";
    private const long MaxArchiveBytes = 256L * 1024 * 1024;
    private const long MaxExtractedEntryBytes = 512L * 1024 * 1024;
    private const long MaxExtractedTotalBytes = 1024L * 1024 * 1024;
    private const int MaxArchiveEntries = 10_000;
    private static readonly JsonSerializerOptions ManifestJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };
    private static readonly JsonSerializerOptions PointerJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly RuntimePathLayout _layout;
    private readonly string _targetVersion;
    private readonly string _primaryDownloadUrl;
    private readonly string _fallbackDownloadUrl;
    private readonly HttpClient _http;
    private readonly CancellationTokenSource _shutdown = new();
    private readonly object _gate = new();
    private Task? _downloadTask;
    private StudioToolsSnapshot _snapshot = StudioToolsSnapshot.Empty;
    private bool _disposed;

    [ActivatorUtilitiesConstructor]
    public StudioToolsService(RuntimePathLayout layout, CoreVersionInfo versionInfo)
        : this(
            layout,
            (versionInfo ?? throw new ArgumentNullException(nameof(versionInfo))).VersionNumber,
            primaryDownloadUrl: null,
            fallbackDownloadUrl: null,
            handler: null)
    {
    }

    internal StudioToolsService(
        RuntimePathLayout layout,
        string targetVersion,
        string? primaryDownloadUrl,
        string? fallbackDownloadUrl,
        HttpMessageHandler? handler)
    {
        _layout = layout ?? throw new ArgumentNullException(nameof(layout));
        _targetVersion = NormalizeSemVer3(targetVersion) ?? string.Empty;

        var verTag = string.IsNullOrEmpty(_targetVersion) ? "latest" : $"v{_targetVersion}";
        _primaryDownloadUrl = !string.IsNullOrWhiteSpace(primaryDownloadUrl)
            ? primaryDownloadUrl
            : verTag == "latest"
                ? $"https://github.com/{DefaultRepoSlug}/releases/latest/download/{ToolsArchiveFileName}"
                : $"https://github.com/{DefaultRepoSlug}/releases/download/{verTag}/{ToolsArchiveFileName}";
        _fallbackDownloadUrl = !string.IsNullOrWhiteSpace(fallbackDownloadUrl)
            ? fallbackDownloadUrl
            : $"https://github.com/{DefaultRepoSlug}/releases/latest/download/{ToolsArchiveFileName}";

        _http = new HttpClient(handler ?? CreateDefaultHandler(), disposeHandler: true)
        {
            Timeout = TimeSpan.FromMinutes(5),
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("AEAssist4/1.0");
        RefreshStatus();
    }

    /// <summary>当前工具包安装与下载状态的不可变快照。</summary>
    public StudioToolsSnapshot Snapshot => Volatile.Read(ref _snapshot);

    /// <summary>重新探测本地磁盘上的工具包状态并发布最新快照。</summary>
    public StudioToolsSnapshot RefreshStatus()
    {
        if (string.IsNullOrWhiteSpace(_layout.ToolsDirectory))
        {
            var devSnap = new StudioToolsSnapshot(
                StudioToolsState.DevManaged,
                _layout.TimelineSkillsDirectory,
                _targetVersion,
                _targetVersion,
                1f,
                null);
            Volatile.Write(ref _snapshot, devSnap);
            return devSnap;
        }

        var toolsDir = _layout.ToolsDirectory;
        var manifestPath = Path.Combine(toolsDir, ManifestFileName);
        if (!File.Exists(manifestPath))
        {
            var missingSnap = new StudioToolsSnapshot(
                StudioToolsState.NotInstalled,
                toolsDir,
                _targetVersion,
                null,
                0f,
                null);
            Volatile.Write(ref _snapshot, missingSnap);
            return missingSnap;
        }

        try
        {
            var manifest = JsonSerializer.Deserialize<StudioToolsManifest>(File.ReadAllText(manifestPath), ManifestJsonOptions);
            if (manifest is null || !IsComplete(toolsDir, manifest))
            {
                var incompleteSnap = new StudioToolsSnapshot(
                    StudioToolsState.NotInstalled,
                    toolsDir,
                    _targetVersion,
                    manifest?.Version,
                    0f,
                    null);
                Volatile.Write(ref _snapshot, incompleteSnap);
                return incompleteSnap;
            }

            var installedVer = NormalizeSemVer3(manifest.Version) ?? manifest.Version.Trim();
            var isOutdated = !string.IsNullOrEmpty(_targetVersion)
                && !string.Equals(installedVer, _targetVersion, StringComparison.OrdinalIgnoreCase);

            var readySnap = new StudioToolsSnapshot(
                isOutdated ? StudioToolsState.UpdateAvailable : StudioToolsState.Installed,
                toolsDir,
                _targetVersion,
                installedVer,
                1f,
                null);
            Volatile.Write(ref _snapshot, readySnap);
            WriteRuntimePathsPointerIfToolsExist();
            PruneStaleArtifacts(toolsDir);
            return readySnap;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            var errSnap = new StudioToolsSnapshot(
                StudioToolsState.Failed,
                toolsDir,
                _targetVersion,
                null,
                0f,
                ex.Message);
            Volatile.Write(ref _snapshot, errSnap);
            return errSnap;
        }
    }

    /// <summary>当持久化工具目录存在时，写入当前插件版本的只读内置与用户数据 Packs 路径指针。</summary>
    internal void WriteRuntimePathsPointerIfToolsExist()
    {
        if (string.IsNullOrWhiteSpace(_layout.ToolsDirectory) || !Directory.Exists(_layout.ToolsDirectory))
            return;

        try
        {
            var pointer = new StudioRuntimePathsPointer
            {
                SchemaVersion = 3,
                InstallDir = _layout.RuntimeRoot,
                DataRootDir = _layout.EffectiveDataRootDirectory,
                StudioWorkspaceDir = _layout.StudioWorkspaceDirectory,
                PacksDir = _layout.PacksDirectory,
                BundledPacksDir = _layout.BundledPacksDirectory,
                BundledAcrDir = _layout.BundledAcrRootDirectory,
                AcrDir = _layout.AcrRootDirectory,
                LogDir = _layout.LogDirectory,
            };

            var targetPath = Path.Combine(_layout.ToolsDirectory, RuntimePathsFileName);
            var json = JsonSerializer.Serialize(pointer, PointerJsonOptions);
            var encoding = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            if (File.Exists(targetPath) && string.Equals(File.ReadAllText(targetPath, encoding), json, StringComparison.Ordinal))
                return;

            var tempPath = Path.Combine(_layout.ToolsDirectory, $".{RuntimePathsFileName}.{Guid.NewGuid():N}.tmp");
            try
            {
                File.WriteAllText(tempPath, json, encoding);
                File.Move(tempPath, targetPath, overwrite: true);
            }
            finally
            {
                TryDeleteFile(tempPath);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            CoreLogger.Warning($"Failed to write {RuntimePathsFileName}: {ex.Message}");
        }
    }

    /// <summary>解析 Timeline Studio CLI DLL 入口（优先读取 <c>{ToolsDir}</c> 清单，兼容旧随包位置与开发布局）。</summary>
    public string? ResolveTimelineStudioDllPath()
    {
        if (!string.IsNullOrWhiteSpace(_layout.ToolsDirectory))
        {
            var fromManifest = TryResolveManifestEntryPath(_layout.ToolsDirectory, static m => m.TimelineStudioEntry);
            if (fromManifest is not null)
                return fromManifest;

            var fromTools = Path.Combine(_layout.ToolsDirectory, "TimelineSkills", "cli", "AEAssist4.Timeline.Validator.dll");
            if (HasContent(fromTools))
                return fromTools;
        }

        if (!string.IsNullOrWhiteSpace(_layout.TimelineSkillsDirectory))
        {
            var fromSkills = Path.Combine(_layout.TimelineSkillsDirectory, "cli", "AEAssist4.Timeline.Validator.dll");
            if (HasContent(fromSkills))
                return fromSkills;
        }

        var fromLegacyInstall = Path.Combine(_layout.RuntimeRoot, "TimelineSkills", "cli", "AEAssist4.Timeline.Validator.dll");
        return HasContent(fromLegacyInstall) ? fromLegacyInstall : null;
    }

    /// <summary>解析 AEAssist4.Studio（流程/机制编辑器）DLL 入口（优先读取 <c>{ToolsDir}</c> 清单，兼容开发布局）。</summary>
    public string? ResolveDutyFlowStudioDllPath()
    {
        if (!string.IsNullOrWhiteSpace(_layout.ToolsDirectory))
        {
            var fromManifest = TryResolveManifestEntryPath(_layout.ToolsDirectory, static m => m.DutyFlowStudioEntry);
            if (fromManifest is not null)
                return fromManifest;

            var fromTools = Path.Combine(_layout.ToolsDirectory, "Studio", "AEAssist4.Studio.dll");
            if (HasContent(fromTools))
                return fromTools;
        }

        var fromRuntime = Path.Combine(_layout.RuntimeRoot, "Studio", "AEAssist4.Studio.dll");
        return HasContent(fromRuntime) ? fromRuntime : null;
    }

    /// <summary>发起后台下载并安装或更新 <c>AEAssist4-Tools.zip</c>；若已在下载或开发模式则直接返回 false。</summary>
    public bool StartInstallOrUpdate()
    {
        var toolsDir = _layout.ToolsDirectory;
        if (string.IsNullOrWhiteSpace(toolsDir))
            return false;

        lock (_gate)
        {
            if (_disposed || _downloadTask is { IsCompleted: false })
                return false;

            CancellationToken token;
            try
            {
                token = _shutdown.Token;
            }
            catch (ObjectDisposedException)
            {
                return false;
            }

            Volatile.Write(ref _snapshot, new StudioToolsSnapshot(
                StudioToolsState.Downloading,
                toolsDir,
                _targetVersion,
                _snapshot.InstalledVersion,
                0f,
                null));

            _downloadTask = Task.Run(() => InstallOrUpdateAsync(toolsDir, token));
            return true;
        }
    }

    /// <summary>等待当前进行中的下载任务结束（供单元测试确定性验证）。</summary>
    internal Task WaitForCurrentInstallAsync()
    {
        lock (_gate)
            return _downloadTask ?? Task.CompletedTask;
    }

    private async Task InstallOrUpdateAsync(string toolsDir, CancellationToken cancellationToken)
    {
        var parentDir = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(toolsDir)))
            ?? Path.GetFullPath(toolsDir);
        var token = Guid.NewGuid().ToString("N");
        var tempZip = Path.Combine(parentDir, $".ae4-tools-{token}.zip");
        var stageDir = Path.Combine(parentDir, $".ae4-tools-stage-{token}");
        var backupDir = Path.Combine(parentDir, $".ae4-tools-bak-{token}");

        try
        {
            Directory.CreateDirectory(parentDir);
            await DownloadArchiveWithFallbackAsync(toolsDir, tempZip, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            ExtractArchiveSafely(tempZip, stageDir, cancellationToken);
            var manifestPath = Path.Combine(stageDir, ManifestFileName);
            if (!File.Exists(manifestPath))
                throw new InvalidDataException($"Downloaded tools archive is missing {ManifestFileName}.");

            var manifest = JsonSerializer.Deserialize<StudioToolsManifest>(
                await File.ReadAllTextAsync(manifestPath, cancellationToken).ConfigureAwait(false),
                ManifestJsonOptions);
            if (manifest is null || !IsComplete(stageDir, manifest))
            {
                throw new InvalidDataException("Downloaded tools archive has no version or is missing a required editor assembly.");
            }
            cancellationToken.ThrowIfCancellationRequested();

            // 原子替换 Tools 目录（若旧文件被正在运行的编辑器锁定，则回滚并抛出清晰错误）。
            var hadOld = Directory.Exists(toolsDir);
            if (hadOld)
                Directory.Move(toolsDir, backupDir);

            try
            {
                Directory.Move(stageDir, toolsDir);
            }
            catch
            {
                if (hadOld && Directory.Exists(backupDir) && !Directory.Exists(toolsDir))
                {
                    try
                    {
                        Directory.Move(backupDir, toolsDir);
                    }
                    catch (Exception rollbackEx) when (rollbackEx is IOException or UnauthorizedAccessException)
                    {
                        CoreLogger.Warning($"Failed to restore studio tools backup '{backupDir}': {rollbackEx.Message}");
                    }
                }
                throw;
            }

            TryDeleteDirectory(backupDir);
            RefreshStatus();
            CoreLogger.Info($"Studio tools installed at {toolsDir} (version={manifest.Version}).");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            RefreshStatus();
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"Failed to install studio tools: {ex.Message}");
            var installedVersion = TryReadInstalledVersion(toolsDir);
            Volatile.Write(ref _snapshot, new StudioToolsSnapshot(
                StudioToolsState.Failed,
                toolsDir,
                _targetVersion,
                installedVersion,
                0f,
                ex.Message));
        }
        finally
        {
            TryDeleteFile(tempZip);
            TryDeleteDirectory(stageDir);
        }
    }

    private async Task DownloadArchiveWithFallbackAsync(string toolsDir, string destinationZip, CancellationToken cancellationToken)
    {
        using var primaryResp = await _http.GetAsync(_primaryDownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        HttpResponseMessage activeResp = primaryResp;
        HttpResponseMessage? fallbackResp = null;

        try
        {
            if (primaryResp.StatusCode == HttpStatusCode.NotFound
                && !string.Equals(_primaryDownloadUrl, _fallbackDownloadUrl, StringComparison.OrdinalIgnoreCase))
            {
                fallbackResp = await _http.GetAsync(_fallbackDownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
                activeResp = fallbackResp;
            }

            activeResp.EnsureSuccessStatusCode();
            var contentLength = activeResp.Content.Headers.ContentLength;
            if (contentLength is > MaxArchiveBytes)
                throw new InvalidDataException($"Tools archive exceeds maximum allowed size ({contentLength.Value} bytes).");

            var src = await activeResp.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using var _srcScope = src.ConfigureAwait(false);
            var dst = File.Create(destinationZip);
            await using var _dstScope = dst.ConfigureAwait(false);
            var buffer = new byte[64 * 1024];
            long totalRead = 0;
            var lastReportedPct = -1;

            while (true)
            {
                var read = await src.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                if (read <= 0)
                    break;

                totalRead += read;
                if (totalRead > MaxArchiveBytes)
                    throw new InvalidDataException("Tools archive exceeded maximum allowed download size.");

                await dst.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);

                if (contentLength is > 0)
                {
                    var pct = (int)Math.Clamp((totalRead * 100L) / contentLength.Value, 0L, 100L);
                    if (pct != lastReportedPct)
                    {
                        lastReportedPct = pct;
                        Volatile.Write(ref _snapshot, new StudioToolsSnapshot(
                            StudioToolsState.Downloading,
                            toolsDir,
                            _targetVersion,
                            _snapshot.InstalledVersion,
                            pct / 100f,
                            null));
                    }
                }
            }
        }
        finally
        {
            fallbackResp?.Dispose();
        }
    }

    internal static void ExtractArchiveSafely(string zipPath, string destinationDir)
        => ExtractArchiveSafely(zipPath, destinationDir, CancellationToken.None);

    internal static void ExtractArchiveSafely(string zipPath, string destinationDir, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(destinationDir);
        var rootWithSep = Path.TrimEndingDirectorySeparator(Path.GetFullPath(destinationDir)) + Path.DirectorySeparatorChar;

        using var archive = ZipFile.OpenRead(zipPath);
        if (archive.Entries.Count > MaxArchiveEntries)
            throw new InvalidDataException($"Tools archive contains too many entries ({archive.Entries.Count}).");

        var buffer = new byte[64 * 1024];
        long totalExtracted = 0;

        foreach (var entry in archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrEmpty(entry.Name))
                continue;

            if (entry.Length < 0)
                throw new InvalidDataException($"Archive entry has invalid negative length: {entry.FullName}");
            if (entry.Length > MaxExtractedEntryBytes)
                throw new InvalidDataException($"Archive entry exceeds maximum allowed size: {entry.FullName}");

            var targetPath = ResolveContainedPath(destinationDir, entry.FullName)
                ?? throw new InvalidDataException($"Archive entry escapes destination directory: {entry.FullName}");
            if (!targetPath.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Archive entry escapes destination directory: {entry.FullName}");

            var parent = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(parent))
                Directory.CreateDirectory(parent);

            var entryExtracted = 0L;
            try
            {
                using var src = entry.Open();
                using var dst = new FileStream(targetPath, FileMode.Create, FileAccess.Write, FileShare.None, buffer.Length);
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var read = src.Read(buffer, 0, buffer.Length);
                    if (read <= 0)
                        break;

                    entryExtracted += read;
                    if (entryExtracted > MaxExtractedEntryBytes)
                        throw new InvalidDataException($"Archive entry exceeded maximum allowed size: {entry.FullName}");

                    totalExtracted += read;
                    if (totalExtracted > MaxExtractedTotalBytes)
                        throw new InvalidDataException("Tools archive exceeded maximum allowed uncompressed size.");

                    dst.Write(buffer, 0, read);
                }
            }
            catch
            {
                TryDeleteFile(targetPath);
                throw;
            }
        }
    }

    private static bool HasContent(string? path) =>
        path is not null && new FileInfo(path) is { Exists: true, Length: > 0 };

    private static bool IsComplete(string directory, StudioToolsManifest manifest) =>
        !string.IsNullOrWhiteSpace(manifest.Version)
        && HasContent(ResolveContainedPath(directory, manifest.TimelineStudioEntry))
        && HasContent(ResolveContainedPath(directory, manifest.DutyFlowStudioEntry));

    private static string? TryReadInstalledVersion(string toolsDir)
    {
        try
        {
            var manifestPath = Path.Combine(toolsDir, ManifestFileName);
            if (!File.Exists(manifestPath))
                return null;

            var manifest = JsonSerializer.Deserialize<StudioToolsManifest>(File.ReadAllText(manifestPath), ManifestJsonOptions);
            if (manifest is null || !IsComplete(toolsDir, manifest))
                return null;

            return NormalizeSemVer3(manifest.Version) ?? manifest.Version.Trim();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>清理超过保留期的工具包暂存与备份残留；当前安装不完整时保留备份目录供恢复。</summary>
    [SuppressMessage("AEAssist4", "AEAS0008",
        Justification = "Stale installer artifact pruning evaluates file modification age on a non-frame path.")]
    internal static void PruneStaleArtifacts(string toolsDir, int maxAgeMinutes = 60) =>
        PruneStaleArtifactsBefore(toolsDir, DateTime.UtcNow.AddMinutes(-Math.Max(1, maxAgeMinutes)));

    internal static void PruneStaleArtifactsBefore(string toolsDir, DateTime cutoffUtc)
    {
        if (string.IsNullOrWhiteSpace(toolsDir))
            return;

        string parentDir;
        try
        {
            parentDir = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(toolsDir)))
                ?? Path.GetFullPath(toolsDir);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return;
        }

        if (!Directory.Exists(parentDir))
            return;

        var hasActiveInstall = TryReadInstalledVersion(toolsDir) is not null;
        try
        {
            foreach (var file in Directory.EnumerateFiles(parentDir, ".ae4-tools-*.zip", SearchOption.TopDirectoryOnly))
            {
                try
                {
                    if (File.GetLastWriteTimeUtc(file) <= cutoffUtc)
                        TryDeleteFile(file);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
            }

            foreach (var directory in Directory.EnumerateDirectories(parentDir, ".ae4-tools-*", SearchOption.TopDirectoryOnly))
            {
                var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(directory));
                try
                {
                    if (name.StartsWith(".ae4-tools-stage-", StringComparison.OrdinalIgnoreCase))
                    {
                        if (Directory.GetLastWriteTimeUtc(directory) <= cutoffUtc)
                            TryDeleteDirectory(directory);
                    }
                    else if (name.StartsWith(".ae4-tools-bak-", StringComparison.OrdinalIgnoreCase))
                    {
                        if (hasActiveInstall && Directory.GetLastWriteTimeUtc(directory) <= cutoffUtc)
                            TryDeleteDirectory(directory);
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static string? TryResolveManifestEntryPath(string toolsDir, Func<StudioToolsManifest, string?> selector)
    {
        try
        {
            var manifestPath = Path.Combine(toolsDir, ManifestFileName);
            if (!File.Exists(manifestPath))
                return null;

            var manifest = JsonSerializer.Deserialize<StudioToolsManifest>(File.ReadAllText(manifestPath), ManifestJsonOptions);
            var candidate = manifest is null ? null : ResolveContainedPath(toolsDir, selector(manifest));
            return HasContent(candidate) ? candidate : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    internal static string? ResolveContainedPath(string rootDir, string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(rootDir) || string.IsNullOrWhiteSpace(relativePath))
            return null;

        // 跨平台拒绝空字符、前导路径分隔符以及 Windows 盘符/ADS 冒号，防止 POSIX 下将 C:\... 当成普通子目录放行。
        if (relativePath.IndexOf('\0') >= 0
            || relativePath[0] is '/' or '\\'
            || relativePath.IndexOf(':') >= 0)
        {
            return null;
        }

        var normalized = relativePath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        if (Path.IsPathRooted(normalized))
            return null;

        try
        {
            var rootWithSep = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootDir)) + Path.DirectorySeparatorChar;
            var fullPath = Path.GetFullPath(Path.Combine(rootDir, normalized));
            return fullPath.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase) ? fullPath : null;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    internal static string? NormalizeSemVer3(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        var trimmed = raw.Trim().TrimStart('v', 'V');
        var plusIdx = trimmed.IndexOf('+');
        if (plusIdx >= 0)
            trimmed = trimmed[..plusIdx];
        var dashIdx = trimmed.IndexOf('-');
        if (dashIdx >= 0)
            trimmed = trimmed[..dashIdx];

        var parts = trimmed.Split('.');
        if (parts.Length < 3)
            return null;

        if (int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var major)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var minor)
            && int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var patch)
            && major >= 0 && minor >= 0 && patch >= 0)
        {
            return $"{major}.{minor}.{patch}";
        }

        return null;
    }

    private static HttpClientHandler CreateDefaultHandler() => new()
    {
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
        AllowAutoRedirect = true,
    };

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    public void Dispose()
    {
        Task? pending;
        lock (_gate)
        {
            if (_disposed)
                return;
            _disposed = true;
            pending = _downloadTask;
        }

        try { _shutdown.Cancel(); }
        catch (ObjectDisposedException) { }

        var stopped = true;
        try
        {
            if (pending is not null && !pending.Wait(TimeSpan.FromSeconds(2)))
            {
                stopped = false;
                CoreLogger.Warning("Studio tools worker did not stop within 2 s; deferring resource disposal until completion");
                _ = pending.ContinueWith(
                    completed =>
                    {
                        if (completed.IsFaulted)
                            CoreLogger.Warning($"Studio tools worker failed during deferred disposal: {completed.Exception?.GetBaseException().Message}");
                        DisposeResources();
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
            }
        }
        catch (Exception)
        {
        }

        if (stopped)
            DisposeResources();
    }

    private void DisposeResources()
    {
        try { _shutdown.Dispose(); }
        catch (ObjectDisposedException) { }
        try { _http.Dispose(); }
        catch (ObjectDisposedException) { }
    }
}
