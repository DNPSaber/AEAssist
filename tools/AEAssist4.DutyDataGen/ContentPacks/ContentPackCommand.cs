using System.Text;
using System.Text.Json;

namespace AEAssist4.DutyDataGen.ContentPacks;

/// <summary>
/// 内容包 CLI 命令：
/// <list type="bullet">
/// <item><c>index --pack &lt;dir&gt;</c>：从唯一包根（<c>duties/</c> 与 <c>timeline/</c>）全量生成确定性 <c>pack.json</c>（自检通过后原子写入）。</item>
/// <item><c>validate-pack --pack &lt;dir&gt;</c>：独立校验 <c>pack.json</c>（同源冲突/重复键/路径越界/设备名/符号链接/哈希失配），失败非零并指向条目。</item>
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
                []);
            var packArg = options.GetValueOrDefault("pack");
            if (string.IsNullOrWhiteSpace(packArg))
            {
                Console.Error.WriteLine("[index] Missing required option --pack <dir>.");
                return 1;
            }

            var packDir = Path.GetFullPath(packArg);
            var dutiesRoot = Path.Combine(packDir, "duties");
            var timelineRoot = Path.Combine(packDir, "timeline");
            if (!Directory.Exists(dutiesRoot) || !Directory.Exists(timelineRoot))
            {
                Console.Error.WriteLine($"[index] Pack roots missing: expected '{dutiesRoot}' and '{timelineRoot}' (full bundle layout under --pack).");
                return 1;
            }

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

            var sourceId = options.GetValueOrDefault("source-id") ?? packId;
            var version = options.GetValueOrDefault("version") ?? ReadTimelineRepoVersion(timelineRoot!) ?? "1.0.0";
            var priority = 0;
            if (options.TryGetValue("priority", out var priorityRaw) && !int.TryParse(priorityRaw, out priority))
            {
                Console.Error.WriteLine($"[index] Invalid --priority '{priorityRaw}' (expected integer).");
                return 1;
            }

            var buildOptions = new ContentPackIndexOptions(packDir, packId, origin, sourceId, version, priority);
            var document = ContentPackIndexBuilder.Build(buildOptions);
            var json = ContentPackIndexCodec.Serialize(document);

            // 写入前先对生成结果（含全部分片）做完整自检（路径/哈希/作用域/交叉引用）；任何错误不落盘覆盖已有索引。
            var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            var stagingDir = Path.Combine(Path.GetTempPath(), $"ae4-pack-index-{Guid.NewGuid():N}");
            Directory.CreateDirectory(stagingDir);
            try
            {
                File.WriteAllText(Path.Combine(stagingDir, "pack.json"), json, utf8NoBom);
                foreach (var shardFile in document.ShardFiles)
                {
                    var stagedShard = Path.Combine(stagingDir, shardFile.Descriptor.Path.Replace('/', Path.DirectorySeparatorChar));
                    var stagedShardDir = Path.GetDirectoryName(stagedShard);
                    if (!string.IsNullOrEmpty(stagedShardDir))
                        Directory.CreateDirectory(stagedShardDir);
                    File.WriteAllText(stagedShard, shardFile.Json, utf8NoBom);
                }

                var rootMap = new ContentPackRootMap(packDir);
                var validation = ContentPackPackValidator.Validate(stagingDir, rootMap, expectedSourceId: null);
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

            var generatedShardPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long totalShardBytes = 0;
            foreach (var shardFile in document.ShardFiles)
            {
                var targetShard = Path.Combine(packDir, shardFile.Descriptor.Path.Replace('/', Path.DirectorySeparatorChar));
                Program.WriteTextAtomic(targetShard, shardFile.Json);
                generatedShardPaths.Add(Path.GetFullPath(targetShard));
                totalShardBytes += new FileInfo(targetShard).Length;
            }

            CleanupStaleShards(Path.Combine(packDir, "shards"), generatedShardPaths);

            var packFile = Path.Combine(packDir, "pack.json");
            Program.WriteTextAtomic(packFile, json);
            var bytes = File.ReadAllBytes(packFile);
            var fileHash = ContentPackPathPolicy.Sha256File(packFile);

            var allEntries = document.Entries.Concat(document.ShardFiles.SelectMany(s => s.Document.Entries)).ToList();
            Console.WriteLine($"[index] Pack        : {packFile}");
            Console.WriteLine($"[index] PackId      : {document.PackId} (origin={document.Origin}, sourceId={document.SourceId}, version={document.Version}, priority={document.Priority})");
            Console.WriteLine($"[index] Roots       : bundle={packDir} (duties={dutiesRoot}, timeline={timelineRoot})");
            Console.WriteLine($"[index] RootEntries : {document.Entries.Count}");
            Console.WriteLine($"[index] Shards      : {document.ShardFiles.Count} ({totalShardBytes} bytes)");
            Console.WriteLine($"[index] Entries     : {allEntries.Count}");
            foreach (var group in allEntries.GroupBy(e => e.Role).OrderBy(g => g.Key, StringComparer.Ordinal))
                Console.WriteLine($"[index]   {group.Key,-16}: {group.Count()}");
            Console.WriteLine($"[index] Bytes       : {bytes.Length}");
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
            var timelineRoot = Path.Combine(packDir, "timeline");
            if (!Directory.Exists(dutiesRoot) || !Directory.Exists(timelineRoot))
            {
                Console.Error.WriteLine($"[validate-pack] Pack roots missing: expected '{dutiesRoot}' and '{timelineRoot}' (full bundle layout under --pack).");
                return 1;
            }

            var maxErrors = 50;
            if (options.TryGetValue("max-errors", out var raw) && (!int.TryParse(raw, out maxErrors) || maxErrors <= 0))
            {
                Console.Error.WriteLine($"[validate-pack] Invalid --max-errors '{raw}'.");
                return 2;
            }

            var showAll = options.ContainsKey("all");
            var validation = ContentPackPackValidator.Validate(packDir, new ContentPackRootMap(packDir));
            var counts = validation.Entries.GroupBy(e => e.Role).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key}={g.Count()}");
            Console.WriteLine($"[validate-pack] Pack        : {Path.Combine(packDir, "pack.json")}");
            Console.WriteLine($"[validate-pack] Schema      : {validation.Schema ?? "<missing>"} v{validation.SchemaVersion?.ToString() ?? "?"}");
            Console.WriteLine($"[validate-pack] PackId      : {validation.PackId ?? "<missing>"} (origin={validation.Origin ?? "?"}, sourceId={validation.SourceId ?? "?"}, version={validation.Version ?? "?"}, priority={validation.Priority?.ToString() ?? "?"})");
            Console.WriteLine($"[validate-pack] Roots       : bundle={packDir} (duties={dutiesRoot}, timeline={timelineRoot})");
            Console.WriteLine($"[validate-pack] Shards      : {validation.Shards.Count}");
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

    /// <summary>
    /// 读取包内 <c>timeline/timeline-repo.json</c> 的 <c>version</c> 字段作为版本元数据（非仓库安装清单）：
    /// 仅当 <c>index</c> 未显式传入 <c>--version</c> 时用于填充 <c>pack.json</c> 版本；文件缺失或字段不可解析时返回 null（回退 1.0.0）。
    /// </summary>
    private static string? ReadTimelineRepoVersion(string timelineRoot)
    {
        try
        {
            var manifest = Path.Combine(timelineRoot, "timeline-repo.json");
            if (!File.Exists(manifest))
                return null;
            using var document = JsonDocument.Parse(File.ReadAllText(manifest));
            if (document.RootElement.TryGetProperty("version", out var value) && value.ValueKind == JsonValueKind.String)
            {
                var version = value.GetString();
                return string.IsNullOrWhiteSpace(version) ? null : version;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // 版本缺省回退 1.0.0。
        }

        return null;
    }

    private static void CleanupStaleShards(string shardsRoot, HashSet<string> generatedShardPaths)
    {
        if (!Directory.Exists(shardsRoot))
            return;

        foreach (var file in Directory.EnumerateFiles(shardsRoot, "*.shard.json", SearchOption.AllDirectories).ToList())
        {
            if (!generatedShardPaths.Contains(Path.GetFullPath(file)))
                File.Delete(file);
        }

        foreach (var dir in Directory.EnumerateDirectories(shardsRoot, "*", SearchOption.AllDirectories)
                     .OrderByDescending(d => d.Length)
                     .ToList())
        {
            if (!Directory.EnumerateFileSystemEntries(dir).Any())
                Directory.Delete(dir);
        }

        if (!Directory.EnumerateFileSystemEntries(shardsRoot).Any())
            Directory.Delete(shardsRoot);
    }
}
