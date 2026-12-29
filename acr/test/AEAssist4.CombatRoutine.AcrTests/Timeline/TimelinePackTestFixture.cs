using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.ContentPacks;
using AEAssist4.Framework;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// ACR 测试侧的 Pack v2 内容包夹具：将临时测试时间轴文件组织在
/// <c>&lt;root&gt;/Packs/_official/duties/&lt;dutyKey&gt;/timeline/{encounter.json,jobs/&lt;acrId&gt;/&lt;stem&gt;.job.json,P*.cs}</c>，
/// 并扫描落盘文件生成合法的 Pack v2 三层 Merkle 索引（L0 <c>pack.json</c> → L1 <c>index/duties/&lt;dutyKey&gt;.index.json</c>
/// → L2 <c>index/timeline/&lt;dutyKey&gt;/&lt;acrId&gt;.shard.json</c>，阶段脚本折叠进 <c>jobAxis.files[]</c>）。
/// 测试改写文件后需再次调用 <see cref="EnsureIndex"/>。
/// </summary>
internal static partial class TimelinePackTestFixture
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions PackJsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>指向临时 pack 的运行时布局（只读内置包为临时根/Packs，用户可写包根为独立 UserPacks）。</summary>
    public static RuntimePathLayout CreateLayout(string root) =>
        new(
            RuntimeRoot: root,
            CoreDirectory: AppContext.BaseDirectory,
            ResourcesDirectory: root,
            AcrRootDirectory: Path.Combine(root, "ACR"),
            TimelineSkillsDirectory: Path.Combine(root, "TimelineSkills"),
            LogDirectory: Path.Combine(root, "Log"),
            PacksDirectory: Path.Combine(root, "UserPacks"),
            BundledAcrRootDirectory: null,
            ToolsDirectory: null,
            DataRootDirectory: root,
            BundledPacksDirectory: Path.Combine(root, "Packs"));

    /// <summary>临时根下的官方 pack 目录（<c>&lt;root&gt;/Packs/_official</c>）。</summary>
    public static string PackRoot(string root) => Path.Combine(root, "Packs", "_official");

    /// <summary>临时根下的官方 pack 副本根目录（<c>&lt;root&gt;/Packs/_official/duties</c>）。</summary>
    public static string DutiesRoot(string root) => Path.Combine(PackRoot(root), "duties");

    /// <summary>临时根下指定副本的时间轴目录（<c>&lt;root&gt;/Packs/_official/duties/&lt;dutyKey&gt;/timeline</c>）。</summary>
    public static string DutyTimelineRoot(string root, string dutyKey)
        => Path.Combine(DutiesRoot(root), dutyKey, "timeline");

    /// <summary>临时根下指定副本的副本轴文件路径（<c>duties/&lt;dutyKey&gt;/timeline/encounter.json</c>）。</summary>
    public static string DutyEncounterPath(string root, string dutyKey)
        => Path.Combine(DutyTimelineRoot(root, dutyKey), "encounter.json");

    /// <summary>临时根下指定副本与 ACR 的职业轴目录（<c>duties/&lt;dutyKey&gt;/timeline/jobs/&lt;acrId&gt;</c>）。</summary>
    public static string DutyJobDirectory(string root, string dutyKey, string acrId)
        => Path.Combine(DutyTimelineRoot(root, dutyKey), "jobs", acrId);

    /// <summary>临时根下指定副本与 ACR 的职业轴文件路径（默认 <c>&lt;dutyKey&gt;.job.json</c>）。</summary>
    public static string DutyJobPath(string root, string dutyKey, string acrId, string? fileNameStem = null)
        => Path.Combine(DutyJobDirectory(root, dutyKey, acrId), $"{fileNameStem ?? dutyKey}.job.json");

    /// <summary>扫描 pack 内的 <c>duties/*/timeline/</c> 正文并重写 Pack v2 三层索引；<paramref name="rootOrPack"/> 可为临时根或 pack 目录。</summary>
    public static void EnsureIndex(string rootOrPack)
    {
        var packDir = ResolvePackDirectory(rootOrPack);
        if (packDir is null)
            return;
        var dutiesDir = Path.Combine(packDir, "duties");
        if (!Directory.Exists(dutiesDir))
            return;

        // 清理旧索引目录，避免测试修改/删减文件后残留旧分片。
        var indexDir = Path.Combine(packDir, "index");
        if (Directory.Exists(indexDir))
            Directory.Delete(indexDir, recursive: true);

        var dutyIndexDescriptors = new JsonArray();

        foreach (var dutyDir in Directory.EnumerateDirectories(dutiesDir)
                     .OrderBy(static d => Path.GetFileName(d), StringComparer.Ordinal))
        {
            var dutyKey = Path.GetFileName(dutyDir);
            if (string.IsNullOrWhiteSpace(dutyKey) || dutyKey.StartsWith('.'))
                continue;

            var timelineDir = Path.Combine(dutyDir, "timeline");
            if (!Directory.Exists(timelineDir))
                continue;

            var l1Entries = new List<JsonObject>();
            var roles = new SortedSet<string>(StringComparer.Ordinal);
            string? encounterId = null;
            uint? encounterRawTerritory = null;
            uint? encounterCfcId = null;
            var encounterPhaseIds = new HashSet<string>(StringComparer.Ordinal);

            var encPath = Path.Combine(timelineDir, "encounter.json");
            if (File.Exists(encPath) && TryParseObject(encPath, out var encDoc))
            {
                using (encDoc)
                {
                    var root = encDoc.RootElement;
                    encounterId = GetString(root, "id") ?? dutyKey;
                    encounterRawTerritory = GetUInt(root, "territoryId");
                    var territoryId = encounterRawTerritory is > 0 ? encounterRawTerritory.Value : 1u;
                    var cfcId = GetUInt(root, "contentId") is > 0 and var parsedCfc ? parsedCfc : 1u;
                    encounterCfcId = cfcId;

                    var phaseIds = ReadPhaseIds(root);
                    foreach (var p in phaseIds)
                        encounterPhaseIds.Add(p);
                    var branchTargets = ReadBranchTargets(root);

                    var encEntry = new JsonObject
                    {
                        ["dutyKey"] = dutyKey,
                        ["role"] = ContentPackRoles.EncounterAxis,
                        ["variant"] = encounterId,
                        ["root"] = "bundle",
                        ["path"] = ToPackRelative(packDir, encPath),
                        ["sha256"] = ContentPackPathPolicy.Sha256File(encPath),
                        ["sourceId"] = "_official",
                        ["territoryId"] = territoryId,
                        ["cfcId"] = cfcId,
                        ["encounterId"] = encounterId,
                    };
                    if (phaseIds.Count > 0)
                        encEntry["phaseIds"] = ToJsonStringArray(phaseIds);
                    if (branchTargets.Count > 0)
                        encEntry["branchTargets"] = ToJsonStringArray(branchTargets);

                    l1Entries.Add(encEntry);
                    roles.Add(ContentPackRoles.EncounterAxis);
                }
            }

            var jobEntriesByAcr = new SortedDictionary<string, List<(JsonObject Entry, uint? TerritoryId, string EncounterId)>>(StringComparer.Ordinal);
            var jobsDir = Path.Combine(timelineDir, "jobs");
            if (Directory.Exists(jobsDir))
            {
                foreach (var jobPath in Directory.EnumerateFiles(jobsDir, "*.job.json", SearchOption.AllDirectories)
                             .OrderBy(static p => p, StringComparer.Ordinal))
                {
                    if (!TryParseObject(jobPath, out var jobDoc))
                        continue;

                    using (jobDoc)
                    {
                        var root = jobDoc.RootElement;
                        var jobDir = Path.GetDirectoryName(jobPath)!;
                        var acrId = GetString(root, "acrId") ?? new DirectoryInfo(jobDir).Name;
                        var jobEncounterId = GetString(root, "encounterId") ?? encounterId ?? dutyKey;
                        if (string.IsNullOrWhiteSpace(acrId) || string.IsNullOrWhiteSpace(jobEncounterId))
                            continue;

                        var jobRelative = ToPackRelative(packDir, jobPath);
                        var foldedFiles = new List<(string Path, string Sha256, List<string> PhaseIds)>();
                        var seenScriptPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                        if (root.TryGetProperty("scripts", out var scriptsEl) && scriptsEl.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var script in scriptsEl.EnumerateArray())
                            {
                                if (script.ValueKind != JsonValueKind.String || script.GetString() is not { } raw)
                                    continue;
                                if (!TimelineDocumentValidator.TryValidateRelativeScriptPath(raw, out var normalized, out _))
                                    continue;
                                var scriptFull = Path.GetFullPath(Path.Combine(jobDir, normalized.Replace('/', Path.DirectorySeparatorChar)));
                                if (!File.Exists(scriptFull))
                                    continue;
                                var bundleRelative = ToPackRelative(packDir, scriptFull);
                                if (!seenScriptPaths.Add(bundleRelative))
                                    continue;

                                var declaredPhases = ExtractDeclaredPhaseIds(File.ReadAllText(scriptFull), encounterPhaseIds);
                                foldedFiles.Add((bundleRelative, ContentPackPathPolicy.Sha256File(scriptFull), declaredPhases));
                            }
                        }

                        if (foldedFiles.Count == 0)
                        {
                            var placeholderFull = Path.Combine(jobDir, "fixture-placeholder.cs");
                            File.WriteAllText(placeholderFull, "// fixture placeholder\n", Utf8NoBom);
                            var placeholderRel = ToPackRelative(packDir, placeholderFull);
                            foldedFiles.Add((placeholderRel, ContentPackPathPolicy.Sha256File(placeholderFull), []));
                        }

                        foldedFiles.Sort(static (a, b) => string.CompareOrdinal(a.Path, b.Path));
                        var filesArray = new JsonArray();
                        foreach (var (filePath, fileSha, filePhases) in foldedFiles)
                        {
                            var fileObj = new JsonObject
                            {
                                ["path"] = filePath,
                                ["sha256"] = fileSha,
                            };
                            if (filePhases.Count > 0)
                                fileObj["phaseIds"] = ToJsonStringArray(filePhases);
                            filesArray.Add(fileObj);
                        }

                        var hash = GetString(root, "encounterHash");
                        if (hash is null || hash.Length != 16 || !hash.All(Uri.IsHexDigit))
                            hash = "0000000000000000";
                        hash = hash.ToLowerInvariant();

                        var jobTerritory = GetUInt(root, "territoryId");
                        var axisId = GetString(root, "id");
                        var jobAxis = new JsonObject
                        {
                            ["dutyKey"] = dutyKey,
                            ["role"] = ContentPackRoles.JobAxis,
                            ["variant"] = acrId,
                            ["root"] = "bundle",
                            ["path"] = jobRelative,
                            ["sha256"] = ContentPackPathPolicy.Sha256File(jobPath),
                            ["sourceId"] = "_official",
                        };
                        if (jobTerritory is > 0)
                            jobAxis["territoryId"] = jobTerritory.Value;
                        jobAxis["encounterId"] = jobEncounterId;
                        jobAxis["acrId"] = acrId;
                        if (!string.IsNullOrWhiteSpace(axisId))
                            jobAxis["axisId"] = axisId;
                        jobAxis["encounterHash"] = hash;
                        jobAxis["files"] = filesArray;

                        if (!jobEntriesByAcr.TryGetValue(acrId, out var list))
                        {
                            list = [];
                            jobEntriesByAcr[acrId] = list;
                        }
                        list.Add((jobAxis, jobTerritory, jobEncounterId));
                    }
                }
            }

            if (l1Entries.Count == 0 && jobEntriesByAcr.Count == 0)
                continue;

            // 1. 写 L2 职业轴分片：index/timeline/<dutyKey>/<acrId>.shard.json
            var jobShardsArray = new JsonArray();
            var allJobs = new List<(JsonObject Entry, uint? TerritoryId, string EncounterId)>();
            foreach (var (acrId, entriesForAcr) in jobEntriesByAcr)
            {
                var l2Relative = $"index/timeline/{dutyKey}/{acrId}.shard.json";
                var l2EntriesArray = new JsonArray();
                foreach (var item in entriesForAcr)
                {
                    l2EntriesArray.Add(item.Entry);
                    allJobs.Add(item);
                }

                var l2Doc = new JsonObject
                {
                    ["schema"] = ContentPackValidator.ExpectedJobShardSchema,
                    ["schemaVersion"] = ContentPackValidator.ExpectedJobShardSchemaVersion,
                    ["packId"] = "_official",
                    ["sourceId"] = "_official",
                    ["dutyKey"] = dutyKey,
                    ["acrId"] = acrId,
                    ["entries"] = l2EntriesArray,
                };
                var l2Full = WritePackJson(packDir, l2Relative, l2Doc);
                jobShardsArray.Add(new JsonObject
                {
                    ["acrId"] = acrId,
                    ["path"] = l2Relative,
                    ["sha256"] = ContentPackPathPolicy.Sha256File(l2Full),
                    ["entryCount"] = entriesForAcr.Count,
                });
                roles.Add(ContentPackRoles.JobAxis);
            }

            // 2. 推导 L0/L1 副本头元数据：若存在未绑定 territoryId 的通配职业轴，头省略 territoryId 以便任意场景匹配。
            uint? headerTerritory = null;
            if (allJobs.Count > 0)
            {
                if (allJobs.All(static j => j.TerritoryId is > 0))
                {
                    var distinctTerritories = allJobs.Select(static j => j.TerritoryId!.Value).Distinct().ToArray();
                    if (distinctTerritories.Length == 1)
                        headerTerritory = distinctTerritories[0];
                }
            }
            else if (encounterRawTerritory is > 0)
            {
                headerTerritory = encounterRawTerritory.Value;
            }

            var headerEncounterId = encounterId ?? allJobs.FirstOrDefault().EncounterId;

            // 3. 写 L1 高难副本索引：index/duties/<dutyKey>.index.json
            var l1Relative = $"index/duties/{dutyKey}.index.json";
            var l1EntriesArray = new JsonArray();
            foreach (var entry in l1Entries)
                l1EntriesArray.Add(entry);

            var l1Doc = new JsonObject
            {
                ["schema"] = ContentPackValidator.ExpectedDutyIndexSchema,
                ["schemaVersion"] = ContentPackValidator.ExpectedDutyIndexSchemaVersion,
                ["packId"] = "_official",
                ["sourceId"] = "_official",
                ["dutyKey"] = dutyKey,
            };
            if (headerTerritory is > 0)
                l1Doc["territoryId"] = headerTerritory.Value;
            if (encounterCfcId is > 0)
                l1Doc["cfcId"] = encounterCfcId.Value;
            if (!string.IsNullOrWhiteSpace(headerEncounterId))
                l1Doc["encounterId"] = headerEncounterId;
            l1Doc["entries"] = l1EntriesArray;
            l1Doc["jobShards"] = jobShardsArray;

            var l1Full = WritePackJson(packDir, l1Relative, l1Doc);

            var descriptor = new JsonObject
            {
                ["dutyKey"] = dutyKey,
            };
            if (headerTerritory is > 0)
                descriptor["territoryId"] = headerTerritory.Value;
            if (encounterCfcId is > 0)
                descriptor["cfcId"] = encounterCfcId.Value;
            if (!string.IsNullOrWhiteSpace(headerEncounterId))
                descriptor["encounterId"] = headerEncounterId;
            descriptor["path"] = l1Relative;
            descriptor["sha256"] = ContentPackPathPolicy.Sha256File(l1Full);
            descriptor["entryCount"] = l1Entries.Count;
            descriptor["jobShardCount"] = jobEntriesByAcr.Count;
            descriptor["roles"] = ToJsonStringArray(roles);
            dutyIndexDescriptors.Add(descriptor);
        }

        // 4. 写 L0 根清单：pack.json
        var packDoc = new JsonObject
        {
            ["schema"] = ContentPackValidator.ExpectedSchema,
            ["schemaVersion"] = ContentPackValidator.ExpectedSchemaVersion,
            ["packId"] = "_official",
            ["origin"] = "official",
            ["sourceId"] = "_official",
            ["version"] = "1.0.0",
            ["priority"] = 0,
            ["static"] = new JsonArray(),
            ["dutyIndexes"] = dutyIndexDescriptors,
            ["dutyBuckets"] = new JsonArray(),
        };
        WritePackJson(packDir, "pack.json", packDoc);
        ContentPackLocator.InvalidateCache();
    }

    private static string? ResolvePackDirectory(string rootOrPack)
    {
        if (Directory.Exists(Path.Combine(rootOrPack, "duties")))
            return rootOrPack;
        var nested = Path.Combine(rootOrPack, "Packs", "_official");
        return Directory.Exists(nested) ? nested : null;
    }

    private static string WritePackJson(string packDir, string relativePath, JsonObject document)
    {
        var fullPath = Path.Combine(packDir, relativePath.Replace('/', Path.DirectorySeparatorChar));
        var parent = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(parent))
            Directory.CreateDirectory(parent);
        var json = document.ToJsonString(PackJsonOptions).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
        File.WriteAllText(fullPath, json, Utf8NoBom);
        return fullPath;
    }

    private static bool TryParseObject(string filePath, out JsonDocument document)
    {
        try
        {
            var parsed = JsonDocument.Parse(File.ReadAllText(filePath));
            if (parsed.RootElement.ValueKind == JsonValueKind.Object)
            {
                document = parsed;
                return true;
            }
            parsed.Dispose();
        }
        catch (JsonException)
        {
        }

        document = null!;
        return false;
    }

    private static List<string> ReadPhaseIds(JsonElement encounterRoot)
    {
        var result = new List<string>();
        if (!TryGetPhaseGraphPhases(encounterRoot, out var phases))
            return result;

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var phase in phases.EnumerateArray())
        {
            if (phase.ValueKind == JsonValueKind.Object
                && GetString(phase, "id") is { Length: > 0 } id
                && seen.Add(id))
            {
                result.Add(id);
            }
        }
        return result;
    }

    private static List<string> ReadBranchTargets(JsonElement encounterRoot)
    {
        var result = new List<string>();
        if (!TryGetPhaseGraphPhases(encounterRoot, out var phases))
            return result;

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var phase in phases.EnumerateArray())
        {
            if (phase.ValueKind != JsonValueKind.Object
                || !phase.TryGetProperty("transitions", out var transitions)
                || transitions.ValueKind != JsonValueKind.Array)
                continue;

            foreach (var tr in transitions.EnumerateArray())
            {
                if (tr.ValueKind == JsonValueKind.Object
                    && GetString(tr, "targetPhaseId") is { Length: > 0 } target
                    && seen.Add(target))
                {
                    result.Add(target);
                }
            }
        }
        return result;
    }

    private static bool TryGetPhaseGraphPhases(JsonElement encounterRoot, out JsonElement phases)
    {
        phases = default;
        return encounterRoot.TryGetProperty("schedule", out var schedule)
            && schedule.ValueKind == JsonValueKind.Object
            && schedule.TryGetProperty("phaseGraph", out var graph)
            && graph.ValueKind == JsonValueKind.Object
            && graph.TryGetProperty("phases", out phases)
            && phases.ValueKind == JsonValueKind.Array;
    }

    private static List<string> ExtractDeclaredPhaseIds(string scriptSource, HashSet<string> validEncounterPhases)
    {
        var phases = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match call in PhasesCallRegex().Matches(scriptSource))
        {
            foreach (Match str in QuotedStringRegex().Matches(call.Groups[1].Value))
            {
                var id = str.Groups[1].Value;
                if (string.IsNullOrWhiteSpace(id) || id == "*")
                    continue;
                if (validEncounterPhases.Count > 0 && !validEncounterPhases.Contains(id))
                    continue;
                if (seen.Add(id))
                    phases.Add(id);
            }
        }
        return phases;
    }

    private static JsonArray ToJsonStringArray(IEnumerable<string> values)
    {
        var arr = new JsonArray();
        foreach (var v in values)
            arr.Add(v);
        return arr;
    }

    private static string ToPackRelative(string packDir, string fullPath) =>
        Path.GetRelativePath(packDir, fullPath).Replace('\\', '/');

    private static string? GetString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static uint? GetUInt(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetUInt32(out var parsed)
            ? parsed
            : null;

    [GeneratedRegex(@"\bPhases\s*\(([^)]*)\)", RegexOptions.CultureInvariant)]
    private static partial Regex PhasesCallRegex();

    [GeneratedRegex(@"""([^""\\]+)""", RegexOptions.CultureInvariant)]
    private static partial Regex QuotedStringRegex();
}
