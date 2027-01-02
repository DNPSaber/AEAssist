using AEAssist4.ContentPacks;
using System.Text;
using System.Text.Json;

namespace AEAssist4.DutyDataGen.ContentPacks;

/// <summary>
/// Pack v2 内容包 CLI 命令：
/// <list type="bullet">
/// <item><c>index --pack &lt;dir&gt; [--if-stale]</c>：从包物理根（<c>global/</c> 与 <c>duties/</c>）全量生成确定性三层 Merkle 索引（L0 <c>pack.json</c> + L1/L2 <c>index/**</c>），自检通过后原子写入；传入 <c>--if-stale</c> 且现有索引完全匹配时零写入退出。</item>
/// <item><c>validate-pack --pack &lt;dir&gt;</c>：独立校验 Pack v2 L0/L1/L2 哈希链、条目路径/哈希与交叉引用，失败非零并指向条目。</item>
/// </list>
/// </summary>
internal static class ContentPackCommand
{
    /// <summary>执行 <c>index</c>。</summary>
    public static int RunIndex(string[] args)
    {
        try
        {
            var options = Program.ParseStrictOptions(
                args,
                ["pack", "pack-id", "origin", "source-id", "version", "priority"],
                ["if-stale"]);
            var ifStale = options.ContainsKey("if-stale");
            var packArg = options.GetValueOrDefault("pack");
            if (string.IsNullOrWhiteSpace(packArg))
            {
                Console.Error.WriteLine("[index] Missing required option --pack <dir>.");
                return 1;
            }

            var packDir = Path.GetFullPath(packArg);
            var dutiesRoot = Path.Combine(packDir, "duties");
            var globalRoot = Path.Combine(packDir, "global");

            var packId = options.GetValueOrDefault("pack-id") ?? Path.GetFileName(Path.TrimEndingDirectorySeparator(packDir));
            if (!ContentPackPathPolicy.IsValidPackId(packId, out var packIdReason))
            {
                Console.Error.WriteLine($"[index] Invalid packId '{packId}': {packIdReason}.");
                return 1;
            }

            var origin = options.GetValueOrDefault("origin") ?? (string.Equals(packId, "_official", StringComparison.OrdinalIgnoreCase) ? "official" : "managed");
            if (origin is not ("official" or "managed" or "local"))
            {
                Console.Error.WriteLine($"[index] Invalid --origin '{origin}' (expected official/managed/local).");
                return 1;
            }

            if (string.Equals(packId, "_official", StringComparison.OrdinalIgnoreCase) && origin != "official")
            {
                Console.Error.WriteLine("[index] packId '_official' requires origin 'official'.");
                return 1;
            }

            if (origin == "official" && !string.Equals(packId, "_official", StringComparison.OrdinalIgnoreCase))
            {
                Console.Error.WriteLine("[index] origin 'official' is reserved for packId '_official'.");
                return 1;
            }

            if (!Directory.Exists(dutiesRoot) || (origin == "official" && !Directory.Exists(globalRoot)))
            {
                Console.Error.WriteLine($"[index] Pack roots missing: expected '{dutiesRoot}' and '{globalRoot}' (Pack v2 layout under --pack).");
                return 1;
            }

            var sourceId = options.GetValueOrDefault("source-id") ?? packId;
            var version = options.GetValueOrDefault("version") ?? ReadManifestDataVersion(packDir) ?? "1.0.0";
            var priority = 0;
            if (options.TryGetValue("priority", out var priorityRaw) && !int.TryParse(priorityRaw, out priority))
            {
                Console.Error.WriteLine($"[index] Invalid --priority '{priorityRaw}' (expected integer).");
                return 1;
            }

            var buildOptions = new ContentPackIndexOptions(packDir, packId, origin, sourceId, version, priority);
            var document = ContentPackIndexBuilder.Build(buildOptions);
            var json = ContentPackIndexCodec.Serialize(document);
            var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            var packFile = Path.Combine(packDir, "pack.json");

            if (ifStale && IsGeneratedIndexUpToDate(packDir, packFile, json, document, utf8NoBom))
            {
                var upToDateValidation = ContentPackValidator.ValidateForDistribution(packDir, new ContentPackRoots(packDir));
                if (!upToDateValidation.IsValid)
                {
                    Console.Error.WriteLine($"[index] Existing index failed validation with {upToDateValidation.Issues.Count} issue(s):");
                    foreach (var issue in upToDateValidation.Issues.Take(50))
                        Console.Error.WriteLine($"  ERR: {issue.Format()}");
                    return 1;
                }
                var entryCount = document.Static.Count + document.IndexFiles.Sum(f => f.Entries.Count);
                Console.WriteLine($"[index] up-to-date: {packFile} (schema={document.Schema} v{document.SchemaVersion}, entries={entryCount}, indexFiles={document.IndexFiles.Count})");
                return 0;
            }

            // 写入前先对生成结果（L0 + 全部 L1/L2）做完整自检；任何错误不落盘覆盖已有索引。
            var stagingDir = Path.Combine(Path.GetTempPath(), $"ae4-pack-index-{Guid.NewGuid():N}");
            Directory.CreateDirectory(stagingDir);
            try
            {
                File.WriteAllText(Path.Combine(stagingDir, "pack.json"), json, utf8NoBom);
                foreach (var indexFile in document.IndexFiles)
                {
                    var stagedPath = Path.Combine(stagingDir, indexFile.Path.Replace('/', Path.DirectorySeparatorChar));
                    var stagedDir = Path.GetDirectoryName(stagedPath);
                    if (!string.IsNullOrEmpty(stagedDir))
                        Directory.CreateDirectory(stagedDir);
                    File.WriteAllText(stagedPath, indexFile.Json, utf8NoBom);
                }

                var rootMap = new ContentPackRoots(packDir);
                var validation = ContentPackValidator.ValidateForDistribution(stagingDir, rootMap);
                if (!validation.IsValid)
                {
                    Console.Error.WriteLine($"[index] Generated index failed self-validation with {validation.Issues.Count} issue(s):");
                    foreach (var issue in validation.Issues.Take(50))
                        Console.Error.WriteLine($"  ERR: {issue.Format()}");
                    return 1;
                }
            }
            finally
            {
                try { Directory.Delete(stagingDir, recursive: true); } catch { /* Best-effort cleanup. */ }
            }

            var generatedIndexPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long dutyIndexBytes = 0;
            long bucketBytes = 0;
            long jobShardBytes = 0;
            foreach (var indexFile in document.IndexFiles)
            {
                var target = Path.Combine(packDir, indexFile.Path.Replace('/', Path.DirectorySeparatorChar));
                Program.WriteTextAtomic(target, indexFile.Json);
                generatedIndexPaths.Add(Path.GetFullPath(target));
                var len = new FileInfo(target).Length;
                switch (indexFile.Kind)
                {
                    case "duty": dutyIndexBytes += len; break;
                    case "bucket": bucketBytes += len; break;
                    case "jobShard": jobShardBytes += len; break;
                }
            }

            CleanupStaleIndexFiles(Path.Combine(packDir, "index"), generatedIndexPaths);

            var legacyShardsDir = Path.Combine(packDir, "shards");
            if (Directory.Exists(legacyShardsDir))
                Directory.Delete(legacyShardsDir, recursive: true);

            Program.WriteTextAtomic(packFile, json);
            var rootBytes = new FileInfo(packFile).Length;
            var fileHash = ContentPackPathPolicy.Sha256File(packFile);

            var allEntries = document.Static
                .Concat(document.IndexFiles.SelectMany(f => f.Entries))
                .ToList();
            var foldedJobScripts = allEntries
                .Where(e => e.Role == ContentPackRoles.JobAxis)
                .Sum(e => e.Files.Count);

            Console.WriteLine($"[index] Pack        : {packFile}");
            Console.WriteLine($"[index] Schema      : {document.Schema} v{document.SchemaVersion}");
            Console.WriteLine($"[index] PackId      : {document.PackId} (origin={document.Origin}, sourceId={document.SourceId}, version={document.Version}, priority={document.Priority})");
            Console.WriteLine($"[index] Root        : bundle={packDir}");
            Console.WriteLine($"[index] L0 Root     : {rootBytes} bytes (static={document.Static.Count}, dutyIndexes={document.DutyIndexes.Count}, dutyBuckets={document.DutyBuckets.Count})");
            Console.WriteLine($"[index] L1 Duties   : {document.DutyIndexes.Count} files ({dutyIndexBytes} bytes)");
            Console.WriteLine($"[index] L1 Buckets  : {document.DutyBuckets.Count} files ({bucketBytes} bytes)");
            Console.WriteLine($"[index] L2 JobShards: {document.IndexFiles.Count(f => f.Kind == "jobShard")} files ({jobShardBytes} bytes, foldedJobScripts={foldedJobScripts})");
            Console.WriteLine($"[index] Entries     : {allEntries.Count}");
            foreach (var group in allEntries.GroupBy(e => e.Role).OrderBy(g => g.Key, StringComparer.Ordinal))
                Console.WriteLine($"[index]   {group.Key,-16}: {group.Count()}");
            Console.WriteLine($"[index] SHA256      : {fileHash}");
            return 0;
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine($"[index] ERROR: {ex.Message}");
            return 2;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[index] ERROR: {ex.Message}");
            return 1;
        }
    }

    /// <summary>执行 <c>validate-pack</c>。</summary>
    public static int RunValidatePack(string[] args)
    {
        try
        {
            var options = Program.ParseStrictOptions(
                args,
                ["pack", "max-errors"],
                ["all"]);
            var packArg = options.GetValueOrDefault("pack");
            if (string.IsNullOrWhiteSpace(packArg))
            {
                Console.Error.WriteLine("[validate-pack] Missing required option --pack <dir>.");
                return 1;
            }

            var packDir = Path.GetFullPath(packArg);
            var dutiesRoot = Path.Combine(packDir, "duties");
            if (!Directory.Exists(dutiesRoot))
            {
                Console.Error.WriteLine($"[validate-pack] Pack duties/ directory missing under '{packDir}'.");
                return 1;
            }

            var maxErrors = 50;
            if (options.TryGetValue("max-errors", out var raw) && (!int.TryParse(raw, out maxErrors) || maxErrors <= 0))
            {
                Console.Error.WriteLine($"[validate-pack] Invalid --max-errors '{raw}'.");
                return 2;
            }

            var showAll = options.ContainsKey("all");
            var validation = ContentPackValidator.ValidateForDistribution(packDir, new ContentPackRoots(packDir));
            var counts = validation.Entries.GroupBy(e => e.Role).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key}={g.Count()}");
            var foldedScripts = validation.Entries.Where(e => e.Role == ContentPackRoles.JobAxis).Sum(e => e.Files.Count);
            Console.WriteLine($"[validate-pack] Pack        : {Path.Combine(packDir, "pack.json")}");
            Console.WriteLine($"[validate-pack] Schema      : {validation.Schema ?? "<missing>"} v{validation.SchemaVersion?.ToString() ?? "?"}");
            Console.WriteLine($"[validate-pack] PackId      : {validation.PackId ?? "<missing>"} (origin={validation.Origin ?? "?"}, sourceId={validation.SourceId ?? "?"}, version={validation.Version ?? "?"}, priority={validation.Priority?.ToString() ?? "?"})");
            Console.WriteLine($"[validate-pack] Root        : bundle={packDir}");
            Console.WriteLine($"[validate-pack] Tree        : dutyIndexes={validation.DutyIndexes.Count}, dutyBuckets={validation.DutyBuckets.Count}, jobShards={validation.JobShards.Count}, foldedJobScripts={foldedScripts}");
            Console.WriteLine($"[validate-pack] Entries     : {validation.Entries.Count} ({string.Join(", ", counts)})");
            Console.WriteLine($"[validate-pack] Errors      : {validation.Issues.Count}");
            var limit = showAll ? validation.Issues.Count : maxErrors;
            foreach (var issue in validation.Issues.Take(limit))
                Console.Error.WriteLine($"  ERR: {issue.Format()}");
            if (validation.Issues.Count > limit)
                Console.Error.WriteLine($"  ... and {validation.Issues.Count - limit} more issues (pass --all or --max-errors <n>).");
            return validation.IsValid ? 0 : 1;
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine($"[validate-pack] ERROR: {ex.Message}");
            return 2;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[validate-pack] ERROR: {ex.Message}");
            return 2;
        }
    }

    /// <summary>快速检查磁盘上的 <c>pack.json</c> 与 <c>index/**</c> 是否与当前内容生成的确定性索引字节完全一致且无遗留文件。</summary>
    private static bool IsGeneratedIndexUpToDate(
        string packDir,
        string packFile,
        string expectedPackJson,
        ContentPackIndexDocument document,
        UTF8Encoding utf8NoBom)
    {
        if (!File.Exists(packFile))
            return false;

        if (Directory.Exists(Path.Combine(packDir, "shards")))
            return false;

        var indexRoot = Path.Combine(packDir, "index");
        var expectedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var indexFile in document.IndexFiles)
        {
            var fullPath = Path.GetFullPath(Path.Combine(packDir, indexFile.Path.Replace('/', Path.DirectorySeparatorChar)));
            expectedPaths.Add(fullPath);
        }

        if (expectedPaths.Count == 0)
        {
            if (Directory.Exists(indexRoot) && Directory.EnumerateFiles(indexRoot, "*", SearchOption.AllDirectories).Any())
                return false;
        }
        else
        {
            if (!Directory.Exists(indexRoot))
                return false;

            var existingCount = 0;
            foreach (var existingFile in Directory.EnumerateFiles(indexRoot, "*", SearchOption.AllDirectories))
            {
                if (!expectedPaths.Contains(Path.GetFullPath(existingFile)))
                    return false;
                existingCount++;
            }

            if (existingCount != expectedPaths.Count)
                return false;
        }

        if (!FileBytesEqual(packFile, utf8NoBom.GetBytes(expectedPackJson)))
            return false;

        foreach (var indexFile in document.IndexFiles)
        {
            var fullPath = Path.Combine(packDir, indexFile.Path.Replace('/', Path.DirectorySeparatorChar));
            if (!FileBytesEqual(fullPath, utf8NoBom.GetBytes(indexFile.Json)))
                return false;
        }

        return true;
    }

    private static bool FileBytesEqual(string path, byte[] expected)
    {
        if (!File.Exists(path))
            return false;
        var info = new FileInfo(path);
        if (info.Length != expected.LongLength)
            return false;
        return File.ReadAllBytes(path).AsSpan().SequenceEqual(expected);
    }

    /// <summary>读取包内 <c>global/duties/manifest.json</c> 的 <c>dataVersion</c> 字段作为默认包版本（缺失回退 null → 1.0.0）。</summary>
    private static string? ReadManifestDataVersion(string packDir)
    {
        try
        {
            var manifest = Path.Combine(packDir, "global", "duties", "manifest.json");
            if (!File.Exists(manifest))
                return null;
            using var document = JsonDocument.Parse(File.ReadAllText(manifest));
            if (document.RootElement.TryGetProperty("dataVersion", out var value) && value.ValueKind == JsonValueKind.String)
            {
                var version = value.GetString();
                return string.IsNullOrWhiteSpace(version) ? null : version;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
        }

        return null;
    }

    private static void CleanupStaleIndexFiles(string indexRoot, HashSet<string> generatedPaths)
    {
        if (!Directory.Exists(indexRoot))
            return;

        foreach (var file in Directory.EnumerateFiles(indexRoot, "*.json", SearchOption.AllDirectories).ToList())
        {
            if (!generatedPaths.Contains(Path.GetFullPath(file)))
                File.Delete(file);
        }

        foreach (var dir in Directory.EnumerateDirectories(indexRoot, "*", SearchOption.AllDirectories)
                     .OrderByDescending(d => d.Length))
        {
            if (!Directory.EnumerateFileSystemEntries(dir).Any())
                Directory.Delete(dir, recursive: false);
        }

        if (!Directory.EnumerateFileSystemEntries(indexRoot).Any())
            Directory.Delete(indexRoot, recursive: false);
    }
}
