using AEAssist4.Framework.Diagnostics;
using System.IO.Compression;
using System.Text.Json;

namespace AEAssist4.ContentPacks;

/// <summary>内容包归档安全解压结果。</summary>
public sealed record ContentPackExtractResult(
    bool Succeeded,
    string? PackRootDirectory,
    string? Error);

/// <summary>
/// 内容包 ZIP 安全解压器：
/// 强制校验条目数上限、单文件与总解压字节上限、逐条目根内相对路径策略、
/// Unix 符号链接属性、大小写不敏感重名冲突与唯一 <c>pack.json</c> 根目录。
/// </summary>
public static class ContentPackArchiveExtractor
{
    /// <summary>归档最大条目数。</summary>
    public const int MaxEntries = 8_192;

    /// <summary>单个文件解压最大字节数（16 MB）。</summary>
    public const long MaxEntryBytes = 16L * 1024 * 1024;

    /// <summary>归档总解压最大字节数（256 MB）。</summary>
    public const long MaxTotalBytes = 256L * 1024 * 1024;

    private const int UnixFileTypeMask = 0xF000;
    private const int UnixSymlinkType = 0xA000;
    private const int CopyBufferSize = 64 * 1024;

    /// <summary>将受检 ZIP 解压至 <paramref name="destinationDir"/>，并返回唯一包含 <c>pack.json</c> 的包根目录。</summary>
    public static ContentPackExtractResult ExtractToDirectory(
        string zipPath,
        string destinationDir,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(zipPath) || !File.Exists(zipPath))
            return Fail("archive file not found");

        if (OfficialPackTrustAnchor.IsReparsePoint(zipPath))
            return Fail("archive file cannot be a symlink or reparse point");

        return Extract(() => ZipFile.OpenRead(zipPath), destinationDir, null, cancellationToken);
    }

    internal sealed record ArchiveRules(string PackageId, int EntryLimit, long TotalLimit,
        Func<string, string?> ValidateFile);

    internal static ContentPackExtractResult Extract(Func<ZipArchive> open, string destinationDir,
        ArchiveRules? rules, CancellationToken cancellationToken)
    {
        var entryLimit = rules?.EntryLimit ?? MaxEntries;
        var totalLimit = rules?.TotalLimit ?? MaxTotalBytes;
        var fileLimit = rules?.TotalLimit ?? MaxEntryBytes;
        if (string.IsNullOrWhiteSpace(destinationDir))
            return Fail("destination directory is required");

        string destFull;
        try
        {
            destFull = Path.TrimEndingDirectorySeparator(Path.GetFullPath(destinationDir));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return Fail($"invalid destination directory: {ex.Message}");
        }

        var extracting = false;
        try
        {
            using var archive = open();
            if (Directory.Exists(destFull) && (OfficialPackTrustAnchor.IsReparsePoint(destFull)
                || Directory.EnumerateFileSystemEntries(destFull).Any()))
                return Fail("destination must be an empty directory");
            if (archive.Entries.Count == 0)
                return Fail("archive is empty");

            if (archive.Entries.Count > entryLimit)
                return Fail($"archive contains too many entries ({archive.Entries.Count} > {entryLimit})");

            var seenFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var topLevelDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var hasRootFile = false;
            var hasRootPackJson = false;
            var wrapperPackJsonDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var validatedEntries = new List<(ZipArchiveEntry Entry, string RelativePath, bool IsDirectory)>(archive.Entries.Count);
            long declaredTotal = 0;

            foreach (var entry in archive.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var unixMode = (entry.ExternalAttributes >> 16) & UnixFileTypeMask;
                if (unixMode == UnixSymlinkType || (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0)
                    return Fail($"archive entry '{entry.FullName}' is a symbolic link");

                var rawName = rules is null ? entry.FullName : entry.FullName.Replace('\\', '/');
                if (string.IsNullOrEmpty(rawName))
                    return Fail("archive contains an entry with an empty path");

                var isDirectory = rawName.EndsWith('/');
                var pathToValidate = isDirectory ? rawName[..^1] : rawName;
                if (isDirectory && pathToValidate.Length == 0)
                    continue;

                if (!ContentPackPathPolicy.TryValidateRelativePath(pathToValidate, out var pathCode, out var pathMessage))
                    return Fail($"archive entry '{rawName}' rejected ({pathCode}): {pathMessage}");

                if (isDirectory)
                {
                    if (seenFiles.Contains(pathToValidate))
                        return Fail($"archive contains conflicting file and directory entry: '{pathToValidate}'");
                    seenDirs.Add(pathToValidate);
                    var firstSlash = pathToValidate.IndexOf('/');
                    topLevelDirs.Add(firstSlash >= 0 ? pathToValidate[..firstSlash] : pathToValidate);
                    validatedEntries.Add((entry, pathToValidate, true));
                    continue;
                }

                if (entry.Length < 0)
                    return Fail($"archive entry '{rawName}' has negative uncompressed length");

                if (entry.Length > fileLimit)
                    return Fail($"archive entry '{rawName}' exceeds max file size ({entry.Length} > {fileLimit})");

                if (declaredTotal > totalLimit - entry.Length)
                    return Fail($"archive total uncompressed size exceeds limit ({totalLimit} bytes)");
                declaredTotal += entry.Length;

                if (!seenFiles.Add(pathToValidate))
                    return Fail($"archive contains duplicate entry (case-insensitive): '{pathToValidate}'");
                if (seenDirs.Contains(pathToValidate))
                    return Fail($"archive contains conflicting file and directory entry: '{pathToValidate}'");

                var slashIdx = pathToValidate.IndexOf('/');
                if (slashIdx < 0)
                {
                    hasRootFile = true;
                    if (string.Equals(pathToValidate, "pack.json", StringComparison.OrdinalIgnoreCase))
                        hasRootPackJson = true;
                }
                else
                {
                    var topDir = pathToValidate[..slashIdx];
                    topLevelDirs.Add(topDir);
                    var rest = pathToValidate[(slashIdx + 1)..];
                    if (string.Equals(rest, "pack.json", StringComparison.OrdinalIgnoreCase))
                        wrapperPackJsonDirs.Add(topDir);
                }

                validatedEntries.Add((entry, pathToValidate, false));
            }

            string? wrapperFolder = null;
            if (rules is not null)
            {
                if (seenFiles.Count == 0)
                    return Fail("archive is empty");
                var prefix = rules.PackageId + "/";
                if (seenFiles.All(path => path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                    wrapperFolder = prefix;
                foreach (var file in seenFiles)
                {
                    var relative = wrapperFolder is null ? file : file[wrapperFolder.Length..];
                    if (rules.ValidateFile(relative) is { } failure)
                        return Fail(failure);
                }
            }
            else if (hasRootPackJson)
            {
                if (wrapperPackJsonDirs.Count > 0)
                    return Fail("archive contains ambiguous pack.json manifests at both root and subfolder");
            }
            else if (!hasRootFile && topLevelDirs.Count == 1 && wrapperPackJsonDirs.Count == 1)
            {
                wrapperFolder = wrapperPackJsonDirs.First();
            }
            else
            {
                return Fail("archive must contain pack.json at root or inside a single top-level directory");
            }

            Directory.CreateDirectory(destFull);
            extracting = true;
            var rootWithSep = destFull + Path.DirectorySeparatorChar;
            var buffer = new byte[CopyBufferSize];
            long totalExtracted = 0;

            foreach (var (entry, rawPath, isDirectory) in validatedEntries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (isDirectory && rules is not null)
                    continue;
                var relativePath = rules is not null && wrapperFolder is not null ? rawPath[wrapperFolder.Length..] : rawPath;

                var targetPath = Path.GetFullPath(Path.Combine(destFull, relativePath.Replace('/', Path.DirectorySeparatorChar)));
                if (!targetPath.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
                    return FailAndClean(destFull, $"archive entry escapes extraction root: '{relativePath}'");

                if (isDirectory)
                {
                    Directory.CreateDirectory(targetPath);
                    continue;
                }

                var parent = Path.GetDirectoryName(targetPath);
                if (!string.IsNullOrEmpty(parent))
                    Directory.CreateDirectory(parent);

                long entryExtracted = 0;
                using var src = entry.Open();
                using var dst = new FileStream(targetPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, CopyBufferSize);
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var read = src.Read(buffer, 0, buffer.Length);
                    if (read <= 0)
                        break;

                    entryExtracted += read;
                    if (entryExtracted > fileLimit)
                    {
                        dst.Dispose();
                        return FailAndClean(destFull, $"archive entry '{relativePath}' exceeded max uncompressed size ({fileLimit} bytes)");
                    }

                    totalExtracted += read;
                    if (totalExtracted > totalLimit)
                    {
                        dst.Dispose();
                        return FailAndClean(destFull, $"archive exceeded max total uncompressed size ({totalLimit} bytes)");
                    }

                    dst.Write(buffer, 0, read);
                }
            }

            if (rules is not null)
                return new ContentPackExtractResult(true, destFull, null);

            var packRoot = wrapperFolder is null
                ? destFull
                : Path.Combine(destFull, wrapperFolder);

            var manifestPath = Path.Combine(packRoot, "pack.json");
            if (!File.Exists(manifestPath))
                return FailAndClean(destFull, "pack.json not found after extraction");

            if (!ValidatePackV2ManifestHeader(manifestPath, out var manifestError))
                return FailAndClean(destFull, manifestError!);

            return new ContentPackExtractResult(true, packRoot, null);
        }
        catch (OperationCanceledException)
        {
            if (extracting)
                TryDeleteDirectory(destFull);
            throw;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            if (extracting)
                TryDeleteDirectory(destFull);
            return Fail($"failed to extract archive: {ex.Message}");
        }
    }

    private static bool ValidatePackV2ManifestHeader(string manifestPath, out string? error)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(manifestPath));
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                error = "pack.json root must be a JSON object";
                return false;
            }

            var schema = root.TryGetProperty("schema", out var schemaEl) && schemaEl.ValueKind == JsonValueKind.String
                ? schemaEl.GetString()
                : null;
            var schemaVersion = root.TryGetProperty("schemaVersion", out var svEl)
                && svEl.ValueKind == JsonValueKind.Number
                && svEl.TryGetInt32(out var parsedSv)
                ? parsedSv
                : 0;
            if (!string.Equals(schema, ContentPackValidator.ExpectedSchema, StringComparison.Ordinal)
                || schemaVersion != ContentPackValidator.ExpectedSchemaVersion)
            {
                error = $"unsupported pack.json schema '{schema}' v{schemaVersion} (expected {ContentPackValidator.ExpectedSchema} v{ContentPackValidator.ExpectedSchemaVersion})";
                return false;
            }

            error = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            error = $"pack.json invalid: {ex.Message}";
            return false;
        }
    }

    private static ContentPackExtractResult Fail(string error) => new(false, null, error);

    private static ContentPackExtractResult FailAndClean(string destFull, string error)
    {
        TryDeleteDirectory(destFull);
        return Fail(error);
    }

    internal static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            BoundaryDiagnostics.Record(ex);
        }
    }
}
