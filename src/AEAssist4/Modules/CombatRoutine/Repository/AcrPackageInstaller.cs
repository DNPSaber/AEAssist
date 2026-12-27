using System.Diagnostics.CodeAnalysis;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace AEAssist4.CombatRoutine.Repository;

/// <summary>
/// 外部 ACR 安装器：负责 SHA-256 核验、压缩包/散文件安全暂存（拦截越界路径、非 ASCII 路径、超限体积与宿主核心 DLL 覆盖），
/// 以及目录原子替换与卸载清理。
/// </summary>
public static class AcrPackageInstaller
{
    public const string SourceMetadataFileName = ".acr-source.json";
    public const long MaxArchiveUncompressedBytes = 64L * 1024 * 1024;
    public const int MaxArchiveEntries = 256;

    private static readonly HashSet<string> ForbiddenAssemblyNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "AEAssist4.CombatRoutine.Contracts.dll",
        "AEAssist4.CombatReplay.Core.dll",
        "AEAssist4.DutyFlow.dll",
        "AEAssist4.Jobs.dll",
        "AEAssist4.Mechanics.dll",
        "AEAssist4.Scripting.dll",
        "AEAssist4.Analyzers.dll",
        "AEAssist4.dll",
        "AEAssist4.Loader.dll",
        "AEAssist4.ImGuiEx.dll",
    };

    private static readonly string[] ForbiddenAssemblyPrefixes =
    [
        "Dalamud.",
        "Lumina",
        "FFXIVClientStructs",
    ];

    private static readonly JsonSerializerOptions MetadataJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    /// <summary>校验字节数组的 SHA-256（期望值为空或格式非法时均返回 false）。</summary>
    public static bool VerifySha256(ReadOnlySpan<byte> bytes, string? expectedHex)
    {
        if (string.IsNullOrWhiteSpace(expectedHex))
            return false;

        if (!AcrRepositoryManifest.IsValidSha256Hex(expectedHex))
            return false;

        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(bytes, hash);
        var actualHex = Convert.ToHexString(hash);
        return string.Equals(actualHex, expectedHex, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>将 zip 压缩包安全解压到暂存目录，同时兼容包名顶层目录包裹与扁平根目录两种格式。</summary>
    public static bool TryStageFromZip(byte[] zipBytes, string folderName, string stagingDir, out string? error)
    {
        ArgumentNullException.ThrowIfNull(zipBytes);
        if (!AcrRepositoryManifest.IsValidFolderName(folderName))
        {
            error = $"Invalid folderName '{folderName}'.";
            return false;
        }

        RecreateEmptyDirectory(stagingDir);
        var stagingFull = Path.GetFullPath(stagingDir);
        var stagingWithSep = EnsureTrailingSeparator(stagingFull);

        try
        {
            using var stream = new MemoryStream(zipBytes, writable: false);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);

            var fileEntries = new List<(ZipArchiveEntry Entry, string NormalizedRawPath)>();
            foreach (var entry in archive.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name) && entry.FullName.EndsWith('/'))
                    continue;

                if (entry.FullName.StartsWith('/') || entry.FullName.StartsWith('\\'))
                {
                    TryDeleteDirectory(stagingFull);
                    error = $"Archive entry must not be rooted: '{entry.FullName}'.";
                    return false;
                }

                if (IsSymbolicLink(entry))
                {
                    TryDeleteDirectory(stagingFull);
                    error = $"Archive contains a symbolic link: '{entry.FullName}'.";
                    return false;
                }

                var normalizedRaw = entry.FullName.Replace('\\', '/');
                if (string.IsNullOrEmpty(normalizedRaw) || normalizedRaw.EndsWith('/'))
                    continue;

                fileEntries.Add((entry, normalizedRaw));
            }

            if (fileEntries.Count == 0)
            {
                TryDeleteDirectory(stagingFull);
                error = "Archive is empty.";
                return false;
            }

            if (fileEntries.Count > MaxArchiveEntries)
            {
                TryDeleteDirectory(stagingFull);
                error = $"Archive contains too many entries ({fileEntries.Count} > {MaxArchiveEntries}).";
                return false;
            }

            var folderPrefix = folderName + "/";
            var stripPrefix = fileEntries.All(item => item.NormalizedRawPath.StartsWith(folderPrefix, StringComparison.OrdinalIgnoreCase));

            long totalUncompressed = 0;
            foreach (var (entry, rawPath) in fileEntries)
            {
                var relPosix = stripPrefix ? rawPath[folderPrefix.Length..] : rawPath;
                if (!TryValidateRelativePath(relPosix, out var normalizedRel, out error))
                {
                    TryDeleteDirectory(stagingFull);
                    return false;
                }

                if (entry.Length < 0 || entry.Length > MaxArchiveUncompressedBytes - totalUncompressed)
                {
                    TryDeleteDirectory(stagingFull);
                    error = $"Archive uncompressed size exceeds limit ({MaxArchiveUncompressedBytes} bytes).";
                    return false;
                }

                var destPath = Path.GetFullPath(Path.Combine(stagingFull, normalizedRel.Replace('/', Path.DirectorySeparatorChar)));
                if (!destPath.StartsWith(stagingWithSep, StringComparison.OrdinalIgnoreCase))
                {
                    TryDeleteDirectory(stagingFull);
                    error = $"Archive entry escapes target directory: '{relPosix}'.";
                    return false;
                }

                var destParent = Path.GetDirectoryName(destPath);
                if (!string.IsNullOrEmpty(destParent))
                    Directory.CreateDirectory(destParent);

                using var entryStream = entry.Open();
                using var output = File.Create(destPath);
                var buffer = new byte[16 * 1024];
                int read;
                while ((read = entryStream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (read > MaxArchiveUncompressedBytes - totalUncompressed)
                    {
                        output.Close();
                        TryDeleteDirectory(stagingFull);
                        error = $"Archive uncompressed size exceeds limit ({MaxArchiveUncompressedBytes} bytes).";
                        return false;
                    }
                    totalUncompressed += read;
                    output.Write(buffer, 0, read);
                }
            }
        }
        catch (InvalidDataException ex)
        {
            TryDeleteDirectory(stagingFull);
            error = $"Invalid zip archive: {ex.Message}";
            return false;
        }

        if (!HasEntryAssembly(stagingFull, folderName))
        {
            TryDeleteDirectory(stagingFull);
            error = $"Archive does not contain a non-empty entry assembly '{folderName}.dll'.";
            return false;
        }

        error = null;
        return true;
    }

    /// <summary>将散文件列表校验并写入暂存目录。</summary>
    public static bool TryStageFromFiles(
        IReadOnlyList<(string RelativePath, byte[] Bytes)> files,
        string folderName,
        string stagingDir,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (!AcrRepositoryManifest.IsValidFolderName(folderName))
        {
            error = $"Invalid folderName '{folderName}'.";
            return false;
        }

        if (files.Count == 0)
        {
            error = "File list is empty.";
            return false;
        }

        if (files.Count > MaxArchiveEntries)
        {
            error = $"Too many files ({files.Count} > {MaxArchiveEntries}).";
            return false;
        }

        RecreateEmptyDirectory(stagingDir);
        var stagingFull = Path.GetFullPath(stagingDir);
        var stagingWithSep = EnsureTrailingSeparator(stagingFull);

        long totalBytes = 0;
        foreach (var (rawPath, bytes) in files)
        {
            if (!TryValidateRelativePath(rawPath, out var normalizedRel, out error))
            {
                TryDeleteDirectory(stagingFull);
                return false;
            }

            if (bytes.Length > MaxArchiveUncompressedBytes - totalBytes)
            {
                TryDeleteDirectory(stagingFull);
                error = $"Package total size exceeds limit ({MaxArchiveUncompressedBytes} bytes).";
                return false;
            }
            totalBytes += bytes.Length;

            var destPath = Path.GetFullPath(Path.Combine(stagingFull, normalizedRel.Replace('/', Path.DirectorySeparatorChar)));
            if (!destPath.StartsWith(stagingWithSep, StringComparison.OrdinalIgnoreCase))
            {
                TryDeleteDirectory(stagingFull);
                error = $"File path escapes target directory: '{rawPath}'.";
                return false;
            }

            var destParent = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(destParent))
                Directory.CreateDirectory(destParent);

            File.WriteAllBytes(destPath, bytes);
        }

        if (!HasEntryAssembly(stagingFull, folderName))
        {
            TryDeleteDirectory(stagingFull);
            error = $"Package files do not contain a non-empty entry assembly '{folderName}.dll'.";
            return false;
        }

        error = null;
        return true;
    }

    /// <summary>写入来源元数据并将暂存目录原子替换到 <c>ACR/&lt;folderName&gt;</c>。</summary>
    public static void CommitStagedFolder(
        string acrRootDir,
        string folderName,
        string stagingDir,
        AcrInstalledMetadata metadata)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(acrRootDir);
        if (!AcrRepositoryManifest.IsValidFolderName(folderName))
            throw new ArgumentException($"Invalid folderName '{folderName}'.", nameof(folderName));

        if (!HasEntryAssembly(stagingDir, folderName))
            throw new InvalidDataException($"Missing or empty entry assembly '{folderName}.dll'.");

        Directory.CreateDirectory(acrRootDir);
        var metaPath = Path.Combine(stagingDir, SourceMetadataFileName);
        File.WriteAllText(metaPath, JsonSerializer.Serialize(metadata, MetadataJsonOptions));

        var targetDir = Path.Combine(acrRootDir, folderName);
        var backupDir = Path.Combine(acrRootDir, $".{folderName}.bak.{Guid.NewGuid():N}");

        var backedUp = false;
        try
        {
            if (Directory.Exists(targetDir))
            {
                Directory.Move(targetDir, backupDir);
                backedUp = true;
            }

            Directory.Move(stagingDir, targetDir);

            if (backedUp && Directory.Exists(backupDir))
                TryDeleteDirectory(backupDir);
        }
        catch
        {
            if (backedUp && !Directory.Exists(targetDir) && Directory.Exists(backupDir))
            {
                try { Directory.Move(backupDir, targetDir); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            throw;
        }
    }

    /// <summary>删除本地已安装的指定 ACR 目录。</summary>
    public static void UninstallFolder(string acrRootDir, string folderName)
    {
        if (string.IsNullOrWhiteSpace(acrRootDir) || !AcrRepositoryManifest.IsValidFolderName(folderName))
            return;

        var targetDir = Path.Combine(acrRootDir, folderName);
        if (Directory.Exists(targetDir))
            Directory.Delete(targetDir, recursive: true);
    }

    private static bool HasEntryAssembly(string directory, string folderName) =>
        new FileInfo(Path.Combine(directory, folderName + ".dll")) is { Exists: true, Length: > 0 };

    /// <summary>清理超过保留期的 <c>.staging</c> 与 <c>.*.bak.*</c> 临时目录，不触碰正式 ACR 包目录。</summary>
    [SuppressMessage("AEAssist4", "AEAS0008",
        Justification = "Staging-folder age is evaluated on startup/background installer path, outside any combat frame.")]
    public static void PruneStaleFolders(string acrRootDir, int maxAgeMinutes = 60)
    {
        if (string.IsNullOrWhiteSpace(acrRootDir))
            return;

        var root = Path.GetFullPath(acrRootDir);
        if (!Directory.Exists(root))
            return;

        var cutoff = DateTime.UtcNow.AddMinutes(-Math.Max(1, maxAgeMinutes));
        foreach (var directory in Directory.EnumerateDirectories(root, ".*", SearchOption.TopDirectoryOnly))
        {
            var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(directory));
            try
            {
                if (Directory.GetLastWriteTimeUtc(directory) > cutoff)
                    continue;
                if (!string.Equals(name, ".staging", StringComparison.OrdinalIgnoreCase))
                {
                    var marker = name.LastIndexOf(".bak.", StringComparison.OrdinalIgnoreCase);
                    if (!name.StartsWith('.') || marker <= 1)
                        continue;

                    var folder = name[1..marker];
                    var suffix = name[(marker + 5)..];
                    if (!AcrRepositoryManifest.IsValidFolderName(folder)
                        || !(suffix.Length == 6 && suffix.All(char.IsAsciiHexDigit)
                            || suffix.Length == 32 && Guid.TryParseExact(suffix, "N", out _)))
                        continue;

                    if (!HasEntryAssembly(Path.Combine(root, folder), folder))
                    {
                        // 回滚失败时备份可能是唯一副本，只清理空目录。
                        Directory.Delete(directory, recursive: false);
                        continue;
                    }
                }
                TryDeleteDirectory(directory);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>扫描本地 <c>ACR/</c> 目录，读取 <c>.acr-source.json</c> 及已存在但无元数据的本地包。</summary>
    public static IReadOnlyDictionary<string, AcrInstalledPackageInfo> ScanInstalledMetadata(string acrRootDir)
    {
        var result = new Dictionary<string, AcrInstalledPackageInfo>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(acrRootDir) || !Directory.Exists(acrRootDir))
            return result;

        foreach (var dir in Directory.EnumerateDirectories(acrRootDir))
        {
            var folderName = Path.GetFileName(Path.TrimEndingDirectorySeparator(dir));
            if (string.IsNullOrEmpty(folderName) || folderName.StartsWith('.'))
                continue;

            var metaPath = Path.Combine(dir, SourceMetadataFileName);
            if (File.Exists(metaPath))
            {
                try
                {
                    var meta = JsonSerializer.Deserialize<AcrInstalledMetadata>(File.ReadAllText(metaPath), MetadataJsonOptions);
                    if (meta is not null)
                    {
                        result[folderName] = new AcrInstalledPackageInfo(
                            folderName,
                            meta.PackageId,
                            meta.Version,
                            meta.SourceUrl,
                            ManagedByRepository: true);
                        continue;
                    }
                }
                catch (Exception ex) when (ex is IOException or JsonException)
                {
                }
            }

            if (File.Exists(Path.Combine(dir, folderName + ".dll")))
            {
                result[folderName] = new AcrInstalledPackageInfo(
                    folderName,
                    PackageId: null,
                    Version: null,
                    SourceUrl: null,
                    ManagedByRepository: false);
            }
        }

        return result;
    }

    internal static bool IsForbiddenAssemblyName(string fileName)
    {
        if (ForbiddenAssemblyNames.Contains(fileName))
            return true;

        foreach (var prefix in ForbiddenAssemblyPrefixes)
        {
            if (fileName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static bool TryValidateRelativePath(string rawPath, out string normalizedRel, out string? error)
    {
        normalizedRel = string.Empty;
        if (string.IsNullOrWhiteSpace(rawPath))
        {
            error = "Empty relative path in package.";
            return false;
        }

        var slashed = rawPath.Replace('\\', '/');
        if (slashed.Length == 0 || slashed.StartsWith('/') || slashed.EndsWith('/'))
        {
            error = $"Invalid relative path '{rawPath}'.";
            return false;
        }

        if (Path.IsPathRooted(rawPath) || slashed.Contains(':'))
        {
            error = $"Rooted path is not allowed in package: '{rawPath}'.";
            return false;
        }

        foreach (var ch in slashed)
        {
            if (ch == '\0' || ch > 0x7F)
            {
                error = $"Non-ASCII or control character in package path: '{rawPath}'.";
                return false;
            }
        }

        var segments = slashed.Split('/');
        foreach (var seg in segments)
        {
            if (string.IsNullOrEmpty(seg) || seg is "." or "..")
            {
                error = $"Invalid path segment '{seg}' in '{rawPath}'.";
                return false;
            }
        }

        var fileName = segments[^1];
        if (string.Equals(fileName, SourceMetadataFileName, StringComparison.OrdinalIgnoreCase))
        {
            error = $"Reserved metadata file '{SourceMetadataFileName}' cannot be bundled.";
            return false;
        }

        if (IsForbiddenAssemblyName(fileName))
        {
            error = $"Forbidden host assembly '{fileName}' cannot be bundled in an external ACR package.";
            return false;
        }

        normalizedRel = string.Join('/', segments);
        error = null;
        return true;
    }

    private static bool IsSymbolicLink(ZipArchiveEntry entry)
    {
        const int UnixFileTypeMask = 0xF000;
        const int UnixSymbolicLink = 0xA000;
        var mode = (entry.ExternalAttributes >> 16) & UnixFileTypeMask;
        return mode == UnixSymbolicLink;
    }

    private static void RecreateEmptyDirectory(string dir)
    {
        if (Directory.Exists(dir))
            Directory.Delete(dir, recursive: true);
        Directory.CreateDirectory(dir);
    }

    private static string EnsureTrailingSeparator(string path) =>
        path.EndsWith(Path.DirectorySeparatorChar) ? path : path + Path.DirectorySeparatorChar;

    private static void TryDeleteDirectory(string dir)
    {
        try { Directory.Delete(dir, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
