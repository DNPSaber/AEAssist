using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using AEAssist4.Scripting;

namespace AEAssist4.DutyFlow.Repository;

/// <summary>
/// 第三方亲信/副本流程配置包安装器：负责 SHA-256 核验、zip/散文件安全暂存（防 Zip-Slip、拦截符号链接/越界路径/非 ASCII/二进制扩展名与超限体积）、
/// 暂存期 <see cref="DutyFlowValidator"/> 流程校验与 <see cref="ScriptSafetyPolicy.CreateDutyFlowPolicy"/> Roslyn 脚本安全编译校验，
/// 以及原子替换与回滚、卸载和过期临时目录清理。
/// </summary>
public static class DutyFlowPackageInstaller
{
    /// <summary>落盘在已安装包根目录的来源与流程/脚本索引元数据文件名。</summary>
    public const string SourceMetadataFileName = ".trust-source.json";

    /// <summary>单个包允许的最大文件条目数。</summary>
    public const int MaxArchiveEntries = 512;

    /// <summary>单个包允许的最大解压总字节数（32 MiB）。</summary>
    public const long MaxArchiveUncompressedBytes = 32L * 1024 * 1024;

    /// <summary>单个流程脚本允许的最大字节数（1 MiB）。</summary>
    public const long MaxScriptFileBytes = 1024L * 1024L;

    private const string ImplicitScriptUsings = "global using System;\nglobal using System.Numerics;\nglobal using AEAssist4.DutyFlow;\n";

    private static readonly FrozenDictionary<string, Assembly> SharedScriptAssemblies = CreateSharedScriptAssemblies();

    private static readonly JsonSerializerOptions MetadataJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    /// <summary>计算字节数组的 64 位小写十六进制 SHA-256。</summary>
    public static string ComputeSha256Hex(ReadOnlySpan<byte> bytes)
    {
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(bytes, hash);
        return Convert.ToHexStringLower(hash);
    }

    /// <summary>校验字节数组的 SHA-256（期望值为空或格式非法时返回 false）。</summary>
    public static bool VerifySha256(ReadOnlySpan<byte> bytes, string? expectedHex)
    {
        if (!DutyFlowRepositoryManifest.IsValidSha256Hex(expectedHex))
            return false;

        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(bytes, hash);
        var actualHex = Convert.ToHexString(hash);
        return string.Equals(actualHex, expectedHex, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>判断相对路径是否具有受允许的安全文本扩展名（仅允许 .json/.cs/.md/.txt，拒绝所有二进制/脚本可执行扩展名）。</summary>
    public static bool IsAllowedExtension(string relativePath)
    {
        var ext = Path.GetExtension(relativePath);
        return ext.Equals(".json", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".cs", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".md", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".txt", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>判断散文件是否强制要求提供 SHA-256（所有 <c>.cs</c> 脚本文件必须提供 SHA-256）。</summary>
    public static bool RequiresSha256ForLooseFile(string relativePath) =>
        Path.GetExtension(relativePath).Equals(".cs", StringComparison.OrdinalIgnoreCase);

    /// <summary>将 zip 压缩包安全解压到暂存目录，同时兼容包 ID 单层外包目录与扁平根目录两种格式。</summary>
    public static bool TryStageFromZip(byte[] zipBytes, string packageId, string stagingDir, out string? error)
    {
        ArgumentNullException.ThrowIfNull(zipBytes);
        if (!DutyFlowRepositoryManifest.IsValidPackageId(packageId))
        {
            error = $"Invalid packageId '{packageId}'.";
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

            var folderPrefix = packageId + "/";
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

        error = null;
        return true;
    }

    /// <summary>将散文件列表校验并写入暂存目录。</summary>
    public static bool TryStageFromFiles(
        IReadOnlyList<(string RelativePath, byte[] Bytes)> files,
        string packageId,
        string stagingDir,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (!DutyFlowRepositoryManifest.IsValidPackageId(packageId))
        {
            error = $"Invalid packageId '{packageId}'.";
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

        error = null;
        return true;
    }

    /// <summary>
    /// 在暂存目录中执行完整内容校验：
    /// 1) 至少包含 1 份合法流程文件（<c>flow.json</c> 或 <c>*.flow.json</c>），逐份通过 <see cref="DutyFlowValidator"/> 且包内无重复副本身份键；
    /// 2) 对所有 <c>.cs</c> 流程脚本执行字节上限、Roslyn <see cref="ScriptSafetyPolicy.CreateDutyFlowPolicy"/> 安全扫描与 <see cref="IDutyFlowScript"/> 实例化校验。
    /// </summary>
    public static bool TryValidateStagedPackage(
        string stagingDir,
        string? coreAssemblyDirectory,
        out IReadOnlyList<DutyFlowInstalledFlowEntry> flows,
        out IReadOnlyList<DutyFlowInstalledScriptEntry> scripts,
        out string? error,
        CancellationToken cancellationToken = default)
    {
        flows = [];
        scripts = [];

        if (string.IsNullOrWhiteSpace(stagingDir) || !Directory.Exists(stagingDir))
        {
            error = "Staging directory does not exist.";
            return false;
        }

        var stagingFull = Path.GetFullPath(stagingDir);
        var allFiles = Directory.EnumerateFiles(stagingFull, "*", SearchOption.AllDirectories)
            .OrderBy(static p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var flowFiles = new List<string>();
        var scriptFiles = new List<string>();

        foreach (var file in allFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var relPosix = Path.GetRelativePath(stagingFull, file).Replace('\\', '/');
            if (string.Equals(relPosix, SourceMetadataFileName, StringComparison.OrdinalIgnoreCase))
                continue;

            if (!IsAllowedExtension(relPosix))
            {
                error = $"Disallowed file extension in package: '{relPosix}'.";
                return false;
            }

            if (DutyFlowCatalog.IsFlowFilePath(file))
                flowFiles.Add(file);
            else if (file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                scriptFiles.Add(file);
        }

        if (flowFiles.Count == 0)
        {
            error = "Package does not contain any flow.json or *.flow.json files.";
            return false;
        }

        var seenTerritories = new HashSet<uint>();
        var seenDutyKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenConditions = new HashSet<uint>();
        var validatedFlows = new List<DutyFlowInstalledFlowEntry>(flowFiles.Count);

        foreach (var flowFile in flowFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var relPosix = Path.GetRelativePath(stagingFull, flowFile).Replace('\\', '/');
            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(flowFile);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                error = $"Failed to read flow '{relPosix}': {ex.Message}";
                return false;
            }

            if (!DutyFlowCatalog.TryParseAndValidate(relPosix, bytes, DutyFlowValidationOptions.Default, out var doc, out var loadError)
                || doc is null)
            {
                error = $"Flow validation failed for '{relPosix}': {loadError?.Message ?? "invalid flow document"}";
                return false;
            }

            if (!seenTerritories.Add(doc.TerritoryId))
            {
                error = $"Duplicate TerritoryId {doc.TerritoryId} within package ('{relPosix}').";
                return false;
            }

            if (!seenDutyKeys.Add(doc.DutyKey))
            {
                error = $"Duplicate DutyKey '{doc.DutyKey}' within package ('{relPosix}').";
                return false;
            }

            if (doc.ContentFinderConditionId != 0u && !seenConditions.Add(doc.ContentFinderConditionId))
            {
                error = $"Duplicate ContentFinderConditionId {doc.ContentFinderConditionId} within package ('{relPosix}').";
                return false;
            }

            validatedFlows.Add(new DutyFlowInstalledFlowEntry(
                doc.TerritoryId,
                doc.DutyKey,
                doc.ContentFinderConditionId,
                relPosix,
                string.IsNullOrWhiteSpace(doc.DisplayName) ? doc.DutyKey : doc.DisplayName));
        }

        var validatedScripts = new List<DutyFlowInstalledScriptEntry>(scriptFiles.Count);
        if (scriptFiles.Count > 0)
        {
            var seenScriptKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var compiler = new RoslynScriptCompiler();
            var tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4-trust-validate-{Guid.NewGuid():N}");
            try
            {
                Directory.CreateDirectory(tempCacheDir);
                foreach (var scriptFile in scriptFiles)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var relPosix = Path.GetRelativePath(stagingFull, scriptFile).Replace('\\', '/');
                    var info = new FileInfo(scriptFile);
                    if (info.Length > MaxScriptFileBytes)
                    {
                        error = $"Script '{relPosix}' exceeds size limit ({MaxScriptFileBytes} bytes).";
                        return false;
                    }

                    string sourceText;
                    try
                    {
                        sourceText = File.ReadAllText(scriptFile);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        error = $"Failed to read script '{relPosix}': {ex.Message}";
                        return false;
                    }

                    ScriptSource[] sources = [new ScriptSource(Path.GetFileName(scriptFile), scriptFile, sourceText)];
                    var options = new RoslynScriptCompileOptions
                    {
                        CacheVersionSalt = "dutyflow-script-validate-v1",
                        AssemblyNamePrefix = "DfValidate_",
                        LoadContextPrefix = "DfValidate",
                        CoreAssemblyDirectory = coreAssemblyDirectory,
                        SafetyPolicy = ScriptSafetyPolicy.CreateDutyFlowPolicy(),
                        AllowUnsafe = false,
                        BypassCache = true,
                        ImplicitGlobalUsingsSource = ImplicitScriptUsings,
                        ExtraSharedAssemblies = SharedScriptAssemblies,
                    };

                    var result = compiler.CompileOrLoadFromCache(sources, tempCacheDir, options, cancellationToken);
                    try
                    {
                        if (!result.Success || result.Assembly is null)
                        {
                            error = $"Script safety/compile validation failed for '{relPosix}': {result.ErrorSummary ?? "compilation failed"}";
                            return false;
                        }

                        var scriptType = FindScriptType(result.Assembly);
                        if (scriptType is null)
                        {
                            error = $"Script '{relPosix}' does not export a concrete IDutyFlowScript implementation.";
                            return false;
                        }

                        IDutyFlowScript? instance;
                        try
                        {
                            instance = Activator.CreateInstance(scriptType) as IDutyFlowScript;
                        }
                        catch (Exception ex)
                        {
                            error = $"Script '{relPosix}' failed to instantiate {scriptType.Name}: {ex.Message}";
                            return false;
                        }

                        if (instance is null || !IsValidScriptKey(instance.ScriptKey))
                        {
                            error = $"Script '{relPosix}' has invalid ScriptKey '{instance?.ScriptKey}'.";
                            return false;
                        }

                        if (!seenScriptKeys.Add(instance.ScriptKey))
                        {
                            error = $"Duplicate ScriptKey '{instance.ScriptKey}' within package ('{relPosix}').";
                            return false;
                        }

                        var inferredDutyKey = InferDutyKeyFromScriptPath(relPosix);
                        validatedScripts.Add(new DutyFlowInstalledScriptEntry(instance.ScriptKey, inferredDutyKey, relPosix));
                    }
                    finally
                    {
                        result.LoadContext?.Unload();
                    }
                }
            }
            finally
            {
                TryDeleteDirectory(tempCacheDir);
            }
        }

        flows = validatedFlows;
        scripts = validatedScripts;
        error = null;
        return true;
    }

    /// <summary>写入来源与索引元数据并将暂存目录原子替换到 <c>DutyFlowRepos/&lt;packageId&gt;</c>。</summary>
    public static void CommitStagedPackage(
        string reposRootDir,
        string packageId,
        string stagingDir,
        DutyFlowInstalledMetadata metadata)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reposRootDir);
        if (!DutyFlowRepositoryManifest.IsValidPackageId(packageId))
            throw new ArgumentException($"Invalid packageId '{packageId}'.", nameof(packageId));

        Directory.CreateDirectory(reposRootDir);
        var metaPath = Path.Combine(stagingDir, SourceMetadataFileName);
        File.WriteAllText(metaPath, JsonSerializer.Serialize(metadata, MetadataJsonOptions));

        var targetDir = Path.Combine(reposRootDir, packageId);
        var backupDir = Path.Combine(reposRootDir, $".{packageId}.bak.{Guid.NewGuid():N}");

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

    /// <summary>卸载并删除本地 <c>DutyFlowRepos/&lt;packageId&gt;</c> 目录。</summary>
    public static void UninstallPackage(string reposRootDir, string packageId)
    {
        if (string.IsNullOrWhiteSpace(reposRootDir) || !DutyFlowRepositoryManifest.IsValidPackageId(packageId))
            return;

        var targetDir = Path.Combine(reposRootDir, packageId);
        if (Directory.Exists(targetDir))
            Directory.Delete(targetDir, recursive: true);
    }

    /// <summary>清理超过保留期的 <c>.staging</c> 与 <c>.*.bak.*</c> 临时目录，不触碰正式配置包目录。</summary>
    [SuppressMessage("AEAssist4", "AEAS0008",
        Justification = "Staging-folder age is evaluated on startup/background installer path, outside any combat frame.")]
    public static void PruneStaleFolders(string reposRootDir, int maxAgeMinutes = 60)
    {
        if (string.IsNullOrWhiteSpace(reposRootDir))
            return;

        var root = Path.GetFullPath(reposRootDir);
        if (!Directory.Exists(root))
            return;

        var cutoff = DateTime.UtcNow.AddMinutes(-Math.Max(1, maxAgeMinutes));
        foreach (var directory in Directory.EnumerateDirectories(root, ".*", SearchOption.TopDirectoryOnly))
        {
            var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(directory));
            if (!string.Equals(name, ".staging", StringComparison.OrdinalIgnoreCase)
                && !name.Contains(".bak.", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                if (Directory.GetLastWriteTimeUtc(directory) > cutoff)
                    continue;
                TryDeleteDirectory(directory);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>扫描本地 <c>DutyFlowRepos/</c> 目录，读取 <c>.trust-source.json</c> 及手动放入的配置包目录。</summary>
    public static IReadOnlyDictionary<string, DutyFlowInstalledPackageInfo> ScanInstalledPackages(
        string reposRootDir,
        IReadOnlySet<string>? disabledPackageIds = null)
    {
        var result = new Dictionary<string, DutyFlowInstalledPackageInfo>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(reposRootDir) || !Directory.Exists(reposRootDir))
            return result;

        foreach (var dir in Directory.EnumerateDirectories(reposRootDir))
        {
            var packageId = Path.GetFileName(Path.TrimEndingDirectorySeparator(dir));
            if (!DutyFlowRepositoryManifest.IsValidPackageId(packageId))
                continue;

            var enabled = disabledPackageIds is null || !disabledPackageIds.Contains(packageId);
            var fullDir = Path.GetFullPath(dir);
            var metaPath = Path.Combine(fullDir, SourceMetadataFileName);

            if (File.Exists(metaPath))
            {
                try
                {
                    var meta = JsonSerializer.Deserialize<DutyFlowInstalledMetadata>(File.ReadAllText(metaPath), MetadataJsonOptions);
                    if (meta is not null)
                    {
                        var safeFlows = FilterSafeFlowEntries(fullDir, meta.Flows);
                        var safeScripts = FilterSafeScriptEntries(fullDir, meta.Scripts);
                        var scriptKeys = meta.ScriptKeys is { Count: > 0 }
                            ? meta.ScriptKeys
                            : safeScripts.Select(static s => s.ScriptKey).ToArray();
                        var containsScripts = meta.ContainsScripts || safeScripts.Count > 0 || scriptKeys.Count > 0;

                        result[packageId] = new DutyFlowInstalledPackageInfo(
                            packageId,
                            string.IsNullOrWhiteSpace(meta.DisplayName) ? packageId : meta.DisplayName,
                            meta.Version,
                            meta.SourceUrl,
                            meta.Sha256,
                            enabled,
                            ManagedByRepository: true,
                            containsScripts,
                            meta.InstalledAtUtc,
                            fullDir,
                            safeFlows,
                            safeScripts,
                            scriptKeys);
                        continue;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
                {
                }
            }

            // 兼容手动复制到 DutyFlowRepos/<packageId>/ 的无元数据配置包。
            var manualFlows = ScanManualFlowEntries(fullDir);
            if (manualFlows.Count > 0)
            {
                var hasManualScripts = Directory.EnumerateFiles(fullDir, "*.cs", SearchOption.AllDirectories).Any();
                result[packageId] = new DutyFlowInstalledPackageInfo(
                    packageId,
                    packageId,
                    Version: null,
                    SourceUrl: null,
                    Sha256: null,
                    enabled,
                    ManagedByRepository: false,
                    ContainsScripts: hasManualScripts,
                    InstalledAtUtc: null,
                    fullDir,
                    manualFlows,
                    Scripts: [],
                    ScriptKeys: []);
            }
        }

        return result;
    }

    /// <summary>将包内安全相对路径解析为受边界约束的绝对文件路径；越界或非法返回 false。</summary>
    public static bool TryResolvePackageRelativeFile(string packageDirectory, string relativePath, out string fullPath)
    {
        fullPath = string.Empty;
        if (string.IsNullOrWhiteSpace(packageDirectory) || string.IsNullOrWhiteSpace(relativePath))
            return false;

        if (!TryValidateRelativePath(relativePath, out var normalizedRel, out _))
            return false;

        var rootFull = Path.GetFullPath(packageDirectory);
        var rootWithSep = EnsureTrailingSeparator(rootFull);
        var candidate = Path.GetFullPath(Path.Combine(rootFull, normalizedRel.Replace('/', Path.DirectorySeparatorChar)));
        if (!candidate.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
            return false;

        fullPath = candidate;
        return true;
    }

    internal static bool TryValidateRelativePath(string rawPath, out string normalizedRel, out string? error)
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
            error = $"Rooted or drive/ADS path is not allowed in package: '{rawPath}'.";
            return false;
        }

        foreach (var ch in slashed)
        {
            if (ch < 0x20 || ch > 0x7F)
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

        if (!IsAllowedExtension(fileName))
        {
            error = $"Disallowed file extension in package: '{rawPath}'. Only .json, .cs, .md, and .txt files are allowed.";
            return false;
        }

        normalizedRel = string.Join('/', segments);
        error = null;
        return true;
    }

    private static IReadOnlyList<DutyFlowInstalledFlowEntry> FilterSafeFlowEntries(
        string packageDir,
        IReadOnlyList<DutyFlowInstalledFlowEntry>? raw)
    {
        if (raw is null || raw.Count == 0)
            return [];

        var list = new List<DutyFlowInstalledFlowEntry>(raw.Count);
        for (var i = 0; i < raw.Count; i++)
        {
            var entry = raw[i];
            if (entry is null)
                continue;
            if (TryResolvePackageRelativeFile(packageDir, entry.RelativePath, out var full) && File.Exists(full))
                list.Add(entry);
        }

        return list;
    }

    private static IReadOnlyList<DutyFlowInstalledScriptEntry> FilterSafeScriptEntries(
        string packageDir,
        IReadOnlyList<DutyFlowInstalledScriptEntry>? raw)
    {
        if (raw is null || raw.Count == 0)
            return [];

        var list = new List<DutyFlowInstalledScriptEntry>(raw.Count);
        for (var i = 0; i < raw.Count; i++)
        {
            var entry = raw[i];
            if (entry is null || !IsValidScriptKey(entry.ScriptKey))
                continue;
            if (TryResolvePackageRelativeFile(packageDir, entry.RelativePath, out var full) && File.Exists(full))
                list.Add(entry);
        }

        return list;
    }

    private static IReadOnlyList<DutyFlowInstalledFlowEntry> ScanManualFlowEntries(string packageDir)
    {
        var list = new List<DutyFlowInstalledFlowEntry>();
        try
        {
            foreach (var file in Directory.EnumerateFiles(packageDir, "*.json", SearchOption.AllDirectories)
                         .OrderBy(static p => p, StringComparer.OrdinalIgnoreCase))
            {
                if (!DutyFlowCatalog.IsFlowFilePath(file))
                    continue;

                var relPosix = Path.GetRelativePath(packageDir, file).Replace('\\', '/');
                if (!TryValidateRelativePath(relPosix, out var normalizedRel, out _))
                    continue;

                var bytes = File.ReadAllBytes(file);
                if (DutyFlowCatalog.TryParseAndValidate(normalizedRel, bytes, DutyFlowValidationOptions.Default, out var doc, out _)
                    && doc is not null)
                {
                    list.Add(new DutyFlowInstalledFlowEntry(
                        doc.TerritoryId,
                        doc.DutyKey,
                        doc.ContentFinderConditionId,
                        normalizedRel,
                        string.IsNullOrWhiteSpace(doc.DisplayName) ? doc.DutyKey : doc.DisplayName));
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        return list;
    }

    private static string? InferDutyKeyFromScriptPath(string relPosix)
    {
        var segments = relPosix.Split('/');
        if (segments.Length == 3
            && string.Equals(segments[0], "duties", StringComparison.OrdinalIgnoreCase)
            && string.Equals(segments[2], "flow-script.cs", StringComparison.OrdinalIgnoreCase))
        {
            return segments[1];
        }

        if (segments.Length == 2
            && string.Equals(segments[1], "flow-script.cs", StringComparison.OrdinalIgnoreCase))
        {
            return segments[0];
        }

        return null;
    }

    private static bool IsValidScriptKey(string? scriptKey)
    {
        if (string.IsNullOrWhiteSpace(scriptKey))
            return false;

        for (var i = 0; i < scriptKey.Length; i++)
        {
            var c = scriptKey[i];
            if (!((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c is '_' or '-'))
                return false;
        }

        return true;
    }

    private static FrozenDictionary<string, Assembly> CreateSharedScriptAssemblies()
    {
        var dutyFlowAssembly = typeof(IDutyFlowScript).Assembly;
        var simpleName = dutyFlowAssembly.GetName().Name ?? "AEAssist4.DutyFlow";
        return new Dictionary<string, Assembly>(1, StringComparer.OrdinalIgnoreCase)
        {
            [simpleName] = dutyFlowAssembly,
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    private static Type? FindScriptType(Assembly assembly)
    {
        foreach (var type in assembly.GetExportedTypes())
        {
            if (!type.IsAbstract && !type.IsInterface && typeof(IDutyFlowScript).IsAssignableFrom(type))
                return type;
        }

        return null;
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
        try
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
