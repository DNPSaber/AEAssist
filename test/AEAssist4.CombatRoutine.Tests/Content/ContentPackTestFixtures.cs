using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AEAssist4.ContentPacks;

namespace AEAssist4.CombatRoutine.Tests.Content;

/// <summary>
/// Pack v2 内容包测试夹具：临时包目录、确定性 L0/L1/L2 Merkle 索引写入、条目构造与符号链接/联接创建。
/// 校验与解析均走宿主 <c>AEAssist4.ContentPacks</c> 真实公开入口。
/// </summary>
internal static class ContentPackTestFixtures
{
    private static readonly JsonSerializerOptions IndentedJson = new() { WriteIndented = true };
    private static long _packWriteTickCounter;

    /// <summary>临时目录包装：Dispose 时尽力删除整棵目录树。</summary>
    public sealed class TempDirectory : IDisposable
    {
        public TempDirectory(string prefix)
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"ae4-packv2-{prefix}-{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            try
            {
                TemporaryDirectory.DeleteWithRetry(Path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 临时夹具清理失败不应掩盖断言结果。
            }
        }
    }

    /// <summary>
    /// 创建测试用 Pack v2 包根（临时目录下 <c>{name}pack/</c>），预建 <c>global/</c>、<c>duties/</c> 与 <c>index/</c>。
    /// </summary>
    public static ContentPackRoots CreateRoots(TempDirectory temp, string name = "")
    {
        var packRoot = System.IO.Path.Combine(temp.Path, name + "pack");
        Directory.CreateDirectory(System.IO.Path.Combine(packRoot, "global"));
        Directory.CreateDirectory(System.IO.Path.Combine(packRoot, "duties"));
        Directory.CreateDirectory(System.IO.Path.Combine(packRoot, "index"));
        return new ContentPackRoots(packRoot);
    }

    /// <summary>写入 UTF-8 无 BOM 文本文件并返回其小写 SHA-256。</summary>
    public static string WriteFile(string root, string relativePath, string content)
    {
        var full = System.IO.Path.Combine(root, relativePath.Replace('/', System.IO.Path.DirectorySeparatorChar));
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return ContentPackPathPolicy.Sha256File(full);
    }

    /// <summary>在包根或已知子目录下定位文件（返回绝对路径）。</summary>
    public static string RootFile(ContentPackRoots roots, string rootAlias, string relativePath)
    {
        var root = rootAlias switch
        {
            "bundle" => roots.BundleRoot,
            "duties" => roots.DutiesRoot,
            "global" => roots.GlobalRoot,
            _ => throw new ArgumentOutOfRangeException(nameof(rootAlias), rootAlias, "unknown root alias"),
        };
        return System.IO.Path.Combine(root, relativePath.Replace('/', System.IO.Path.DirectorySeparatorChar));
    }

    /// <summary>构造一个 Pack v2 包条目 JsonObject（不做旧根路径改写，以便负向测试覆盖真实校验规则）。</summary>
    public static JsonObject Entry(
        string dutyKey,
        string role,
        string variant,
        string root,
        string path,
        string sha256,
        Action<JsonObject>? configure = null)
    {
        var entry = new JsonObject
        {
            ["dutyKey"] = dutyKey,
            ["role"] = role,
            ["variant"] = variant,
            ["root"] = root,
            ["path"] = path,
            ["sha256"] = sha256,
        };
        configure?.Invoke(entry);
        return entry;
    }

    /// <summary>构造 static 角色条目（<c>@global</c> + <c>tableId</c> 必填，路径须位于 <c>global/</c> 下）。</summary>
    public static JsonObject StaticEntry(
        string variant,
        string path,
        string sha256,
        string? tableId = null,
        string root = "bundle",
        Action<JsonObject>? configure = null) =>
        Entry("@global", ContentPackRoles.Static, variant, root, path, sha256, entry =>
        {
            entry["tableId"] = tableId ?? variant;
            configure?.Invoke(entry);
        });

    /// <summary>构造折叠进 <c>jobAxis.files[]</c> 的阶段脚本对象。</summary>
    public static JsonObject JobAxisFile(string path, string sha256, params string[] phaseIds)
    {
        var obj = new JsonObject
        {
            ["path"] = path,
            ["sha256"] = sha256,
        };
        if (phaseIds.Length > 0)
        {
            var arr = new JsonArray();
            foreach (var phaseId in phaseIds)
                arr.Add(phaseId);
            obj["phaseIds"] = arr;
        }
        return obj;
    }

    /// <summary>构造 Pack v2 L0 <c>pack.json</c> 文档对象。</summary>
    public static JsonObject PackDocument(
        string packId,
        string origin,
        string? sourceId,
        IEnumerable<JsonObject>? staticEntries = null,
        IEnumerable<JsonObject>? dutyIndexes = null,
        IEnumerable<JsonObject>? dutyBuckets = null,
        string version = "1.0.0",
        int priority = 0)
    {
        var staticArr = new JsonArray();
        if (staticEntries is not null)
        {
            foreach (var entry in staticEntries)
                staticArr.Add(entry);
        }

        var dutyArr = new JsonArray();
        if (dutyIndexes is not null)
        {
            foreach (var desc in dutyIndexes)
                dutyArr.Add(desc);
        }

        var bucketArr = new JsonArray();
        if (dutyBuckets is not null)
        {
            foreach (var desc in dutyBuckets)
                bucketArr.Add(desc);
        }

        return new JsonObject
        {
            ["schema"] = ContentPackValidator.ExpectedSchema,
            ["schemaVersion"] = ContentPackValidator.ExpectedSchemaVersion,
            ["packId"] = packId,
            ["origin"] = origin,
            ["sourceId"] = sourceId ?? packId,
            ["version"] = version,
            ["priority"] = priority,
            ["static"] = staticArr,
            ["dutyIndexes"] = dutyArr,
            ["dutyBuckets"] = bucketArr,
        };
    }

    /// <summary>写出 L2 职业轴分片 <c>index/timeline/&lt;dutyKey&gt;/&lt;acrId&gt;.shard.json</c> 并返回 L1 描述符。</summary>
    public static JsonObject WriteJobShard(
        string packDir,
        string packId,
        string sourceId,
        string dutyKey,
        string acrId,
        IEnumerable<JsonObject> entries,
        string? pathOverride = null)
    {
        var relPath = pathOverride ?? $"index/timeline/{dutyKey}/{acrId}.shard.json";
        var arr = new JsonArray();
        foreach (var entry in entries)
            arr.Add((JsonObject)entry.DeepClone());

        var doc = new JsonObject
        {
            ["schema"] = ContentPackValidator.ExpectedJobShardSchema,
            ["schemaVersion"] = ContentPackValidator.ExpectedJobShardSchemaVersion,
            ["packId"] = packId,
            ["sourceId"] = sourceId,
            ["dutyKey"] = dutyKey,
            ["acrId"] = acrId,
            ["entries"] = arr,
        };
        var sha = WriteCanonicalJson(packDir, relPath, doc);
        return new JsonObject
        {
            ["acrId"] = acrId,
            ["path"] = relPath,
            ["sha256"] = sha,
            ["entryCount"] = arr.Count,
        };
    }

    /// <summary>写出 L1 高难副本索引 <c>index/duties/&lt;dutyKey&gt;.index.json</c> 并返回 L0 描述符。</summary>
    public static JsonObject WriteDutyIndex(
        string packDir,
        string packId,
        string sourceId,
        string dutyKey,
        IEnumerable<JsonObject> entries,
        IEnumerable<JsonObject>? jobShards = null,
        uint? territoryId = null,
        uint? cfcId = null,
        string? encounterId = null,
        IEnumerable<string>? rolesOverride = null,
        string? pathOverride = null)
    {
        var relPath = pathOverride ?? $"index/duties/{dutyKey}.index.json";
        var entryArr = new JsonArray();
        var roleSet = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            entryArr.Add((JsonObject)entry.DeepClone());
            if (entry["role"] is JsonValue rv && rv.TryGetValue<string>(out var role) && !string.IsNullOrWhiteSpace(role))
                roleSet.Add(role);
        }

        var jobShardArr = new JsonArray();
        if (jobShards is not null)
        {
            foreach (var shard in jobShards)
            {
                jobShardArr.Add((JsonObject)shard.DeepClone());
                if (shard["entryCount"] is JsonValue cv && cv.TryGetValue<int>(out var cnt) && cnt > 0)
                    roleSet.Add(ContentPackRoles.JobAxis);
            }
        }

        var doc = new JsonObject
        {
            ["schema"] = ContentPackValidator.ExpectedDutyIndexSchema,
            ["schemaVersion"] = ContentPackValidator.ExpectedDutyIndexSchemaVersion,
            ["packId"] = packId,
            ["sourceId"] = sourceId,
            ["dutyKey"] = dutyKey,
        };
        if (territoryId is { } tid)
            doc["territoryId"] = tid;
        if (cfcId is { } cid)
            doc["cfcId"] = cid;
        if (!string.IsNullOrWhiteSpace(encounterId))
            doc["encounterId"] = encounterId;
        doc["entries"] = entryArr;
        doc["jobShards"] = jobShardArr;

        var sha = WriteCanonicalJson(packDir, relPath, doc);
        var roles = new JsonArray();
        foreach (var role in rolesOverride ?? roleSet)
            roles.Add(role);

        var desc = new JsonObject
        {
            ["dutyKey"] = dutyKey,
            ["path"] = relPath,
            ["sha256"] = sha,
            ["entryCount"] = entryArr.Count,
            ["jobShardCount"] = jobShardArr.Count,
            ["roles"] = roles,
        };
        if (territoryId is { } dtid)
            desc["territoryId"] = dtid;
        if (cfcId is { } dcid)
            desc["cfcId"] = dcid;
        if (!string.IsNullOrWhiteSpace(encounterId))
            desc["encounterId"] = encounterId;
        return desc;
    }

    /// <summary>写出 L1 资料片分桶索引 <c>index/duties/bucket-&lt;expansion&gt;.index.json</c> 并返回 L0 描述符。</summary>
    public static JsonObject WriteBucketIndex(
        string packDir,
        string packId,
        string sourceId,
        string expansion,
        IEnumerable<JsonObject> entries,
        string? bucketIdOverride = null,
        string? pathOverride = null)
    {
        var bucketId = bucketIdOverride ?? $"duties/bucket-{expansion}";
        var relPath = pathOverride ?? $"index/duties/bucket-{expansion}.index.json";
        var entryArr = new JsonArray();
        var dutyKeys = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var territoryIds = new SortedSet<uint>();
        var scriptKeys = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var roles = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var entry in entries)
        {
            entryArr.Add((JsonObject)entry.DeepClone());
            if (entry["dutyKey"] is JsonValue dv && dv.TryGetValue<string>(out var dk) && !string.IsNullOrWhiteSpace(dk))
                dutyKeys.Add(dk);
            if (entry["role"] is JsonValue rv && rv.TryGetValue<string>(out var role) && !string.IsNullOrWhiteSpace(role))
            {
                roles.Add(role);
                if (role == ContentPackRoles.FlowScript
                    && entry["scriptKey"] is JsonValue sv
                    && sv.TryGetValue<string>(out var sk)
                    && !string.IsNullOrWhiteSpace(sk))
                {
                    scriptKeys.Add(sk);
                }
            }
            if (entry["territoryId"] is JsonValue tv && tv.TryGetValue<uint>(out var tid) && tid != 0u)
                territoryIds.Add(tid);
        }

        var doc = new JsonObject
        {
            ["schema"] = ContentPackValidator.ExpectedBucketIndexSchema,
            ["schemaVersion"] = ContentPackValidator.ExpectedBucketIndexSchemaVersion,
            ["packId"] = packId,
            ["sourceId"] = sourceId,
            ["bucketId"] = bucketId,
            ["expansion"] = expansion,
            ["entries"] = entryArr,
        };
        var sha = WriteCanonicalJson(packDir, relPath, doc);

        var desc = new JsonObject
        {
            ["id"] = bucketId,
            ["expansion"] = expansion,
            ["path"] = relPath,
            ["sha256"] = sha,
            ["entryCount"] = entryArr.Count,
            ["dutyKeys"] = new JsonArray(dutyKeys.Select(k => (JsonNode)k).ToArray()),
            ["territoryIds"] = new JsonArray(territoryIds.Select(t => (JsonNode)t).ToArray()),
            ["roles"] = new JsonArray(roles.Select(r => (JsonNode)r).ToArray()),
        };
        if (scriptKeys.Count > 0)
            desc["scriptKeys"] = new JsonArray(scriptKeys.Select(k => (JsonNode)k).ToArray());
        return desc;
    }

    /// <summary>
    /// 按 Pack v2 规范把一组逻辑条目自动分配至 L0 <c>static[]</c>、L1 <c>index/duties/</c>（高难副本或分桶）与
    /// L2 <c>index/timeline/</c> 并写出完整 Merkle 校验的 <c>pack.json</c>。
    /// </summary>
    public static void WritePackV2(
        string packDir,
        string packId,
        string origin,
        string? sourceId,
        IEnumerable<JsonObject> entries,
        string version = "1.0.0",
        int priority = 0,
        string defaultBucketExpansion = "arr",
        bool forceDutyIndex = false)
    {
        Directory.CreateDirectory(packDir);
        var effectiveSourceId = string.IsNullOrWhiteSpace(sourceId) ? packId : sourceId;

        var indexDir = System.IO.Path.Combine(packDir, "index");
        if (Directory.Exists(indexDir))
            Directory.Delete(indexDir, recursive: true);

        var staticEntries = new List<JsonObject>();
        var nonStaticByDuty = new Dictionary<string, List<JsonObject>>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in entries)
        {
            var dutyKey = entry["dutyKey"]?.GetValue<string>() ?? string.Empty;
            var role = entry["role"]?.GetValue<string>() ?? string.Empty;
            if (string.Equals(role, ContentPackRoles.Static, StringComparison.Ordinal)
                || string.Equals(dutyKey, "@global", StringComparison.Ordinal))
            {
                staticEntries.Add((JsonObject)entry.DeepClone());
                continue;
            }

            if (!nonStaticByDuty.TryGetValue(dutyKey, out var list))
            {
                list = [];
                nonStaticByDuty[dutyKey] = list;
            }

            list.Add((JsonObject)entry.DeepClone());
        }

        var dutyIndexDescriptors = new List<JsonObject>();
        var bucketEntries = new List<JsonObject>();

        foreach (var dutyKey in nonStaticByDuty.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase))
        {
            var group = nonStaticByDuty[dutyKey];
            var hasTimelineRole = group.Any(e =>
            {
                var r = e["role"]?.GetValue<string>();
                return r is ContentPackRoles.EncounterAxis or ContentPackRoles.JobAxis or ContentPackRoles.Forecast;
            });
            var hasStrategyOrWaymarkOnly = !group.Any(e =>
            {
                var r = e["role"]?.GetValue<string>();
                return r is ContentPackRoles.Flow or ContentPackRoles.FlowScript or ContentPackRoles.EncounterScript;
            });

            if (forceDutyIndex || hasTimelineRole || hasStrategyOrWaymarkOnly)
            {
                var dutyEntries = new List<JsonObject>();
                var jobAxesByAcr = new Dictionary<string, List<JsonObject>>(StringComparer.OrdinalIgnoreCase);
                uint? territoryId = null;
                uint? cfcId = null;
                string? encounterId = null;
                var hasWildcardJobAxis = false;

                foreach (var item in group)
                {
                    var role = item["role"]?.GetValue<string>();
                    if (role == ContentPackRoles.EncounterAxis)
                    {
                        territoryId ??= ReadUInt(item, "territoryId");
                        cfcId ??= ReadUInt(item, "cfcId");
                        encounterId ??= ReadString(item, "encounterId");
                    }

                    if (role == ContentPackRoles.JobAxis)
                    {
                        var acrId = ReadString(item, "acrId") ?? ReadString(item, "variant") ?? "unknown";
                        if (!jobAxesByAcr.TryGetValue(acrId, out var jobList))
                        {
                            jobList = [];
                            jobAxesByAcr[acrId] = jobList;
                        }

                        jobList.Add(item);
                        var jobTid = ReadUInt(item, "territoryId");
                        if (jobTid is null)
                            hasWildcardJobAxis = true;
                        else
                            territoryId ??= jobTid;
                        encounterId ??= ReadString(item, "encounterId");
                    }
                    else
                    {
                        dutyEntries.Add(item);
                    }
                }

                if (hasWildcardJobAxis)
                    territoryId = null;

                var jobShards = new List<JsonObject>();
                foreach (var acrId in jobAxesByAcr.Keys.OrderBy(a => a, StringComparer.OrdinalIgnoreCase))
                {
                    jobShards.Add(WriteJobShard(packDir, packId, effectiveSourceId, dutyKey, acrId, jobAxesByAcr[acrId]));
                }

                dutyIndexDescriptors.Add(WriteDutyIndex(
                    packDir,
                    packId,
                    effectiveSourceId,
                    dutyKey,
                    dutyEntries,
                    jobShards,
                    territoryId,
                    cfcId,
                    encounterId));
            }
            else
            {
                bucketEntries.AddRange(group);
            }
        }

        var bucketDescriptors = new List<JsonObject>();
        if (bucketEntries.Count > 0)
        {
            bucketDescriptors.Add(WriteBucketIndex(packDir, packId, effectiveSourceId, defaultBucketExpansion, bucketEntries));
        }

        WritePackFile(packDir, PackDocument(packId, origin, effectiveSourceId, staticEntries, dutyIndexDescriptors, bucketDescriptors, version, priority));
    }

    /// <summary>在临时目录下创建子目录并写出完整 Pack v2 索引，返回包目录。</summary>
    public static string WritePack(
        TempDirectory temp,
        string packDirectoryName,
        string packId,
        string origin,
        string? sourceId,
        IEnumerable<JsonObject> entries,
        string version = "1.0.0",
        int priority = 0,
        string defaultBucketExpansion = "arr",
        bool forceDutyIndex = false)
    {
        var packDir = System.IO.Path.Combine(temp.Path, packDirectoryName);
        WritePackV2(packDir, packId, origin, sourceId, entries, version, priority, defaultBucketExpansion, forceDutyIndex);
        return packDir;
    }

    /// <summary>把 JsonObject 写成 pack.json（UTF-8 无 BOM + LF）并单调递增修改时间以精确失效单包缓存（不清空其它包的全局缓存）。</summary>
    public static void WritePackFile(string packDir, JsonObject document)
    {
        Directory.CreateDirectory(packDir);
        var packPath = System.IO.Path.Combine(packDir, "pack.json");
        var prevTicks = File.Exists(packPath) ? File.GetLastWriteTimeUtc(packPath).Ticks : 0L;
        var json = document.ToJsonString(IndentedJson).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
        File.WriteAllText(packPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        var nowTicks = File.GetLastWriteTimeUtc(packPath).Ticks;
        var bump = Interlocked.Increment(ref _packWriteTickCounter) * TimeSpan.TicksPerMillisecond;
        File.SetLastWriteTimeUtc(packPath, new DateTime(Math.Max(prevTicks, nowTicks) + bump, DateTimeKind.Utc));
    }

    /// <summary>创建目录符号链接；若本机权限不允许则回退到 NTFS junction（cmd mklink /J，无需管理员）。</summary>
    public static bool TryCreateDirectoryLink(string linkPath, string targetPath)
    {
        try
        {
            Directory.CreateSymbolicLink(linkPath, targetPath);
            return Directory.Exists(linkPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            // 继续尝试 junction。
        }

        try
        {
            var startInfo = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{linkPath}\" \"{targetPath}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using var process = Process.Start(startInfo);
            if (process is null)
                return false;
            process.WaitForExit(15_000);
            return Directory.Exists(linkPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private static string WriteCanonicalJson(string packDir, string relativePath, JsonObject document)
    {
        var json = document.ToJsonString(IndentedJson).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
        return WriteFile(packDir, relativePath, json);
    }

    private static string? ReadString(JsonObject obj, string property) =>
        obj[property] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private static uint? ReadUInt(JsonObject obj, string property) =>
        obj[property] is JsonValue v && v.TryGetValue<uint>(out var u) ? u : null;
}
