using System.Text.Json;
using System.Text.Json.Nodes;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests.Content;
using AEAssist4.ContentPacks;
using AEAssist4.Framework;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// Pack v2 时间轴测试夹具：在临时根下构建符合 Pack v2 物理布局的官方内容包
/// （<c>&lt;root&gt;/Packs/_official/{pack.json,index/**,duties/&lt;dutyKey&gt;/timeline/...}</c>），
/// 供只读官方包的 <c>EncounterTimelineLoader</c>/<c>TimelineSessionCoordinator</c> 使用。
/// <see cref="EnsureIndex"/> 扫描 <c>duties/&lt;dutyKey&gt;/timeline/</c> 下的副本轴、预报与职业轴，
/// 生成带 L0→L1→L2 Merkle 校验与折叠 <c>jobAxis.files[]</c> 的完整 Pack v2 索引；
/// 测试改写文件后需再次调用 <see cref="EnsureIndex"/> 刷新索引与定位器缓存。
/// </summary>
internal static class TimelinePackTestFixture
{
    /// <summary>临时根下的官方包目录（<c>&lt;root&gt;/Packs/_official</c>）。</summary>
    public static string PackRoot(string root) => Path.Combine(root, "Packs", "_official");

    /// <summary>临时根下的包内 duties 目录（<c>&lt;root&gt;/Packs/_official/duties</c>）。</summary>
    public static string DutiesRoot(string root) => Path.Combine(PackRoot(root), "duties");

    /// <summary>返回指定副本的时间轴目录（<c>&lt;root&gt;/Packs/_official/duties/&lt;dutyKey&gt;/timeline</c>）。</summary>
    public static string DutyTimelineDir(string root, string dutyKey) =>
        Path.Combine(DutiesRoot(root), dutyKey, "timeline");

    /// <summary>返回指定副本与职业的职业轴目录（<c>&lt;root&gt;/Packs/_official/duties/&lt;dutyKey&gt;/timeline/jobs/&lt;acrId&gt;</c>）。</summary>
    public static string JobDir(string root, string dutyKey, string acrId) =>
        Path.Combine(DutyTimelineDir(root, dutyKey), "jobs", acrId);

    /// <summary>返回指定副本的规范副本轴路径（<c>duties/&lt;dutyKey&gt;/timeline/encounter.json</c>）。</summary>
    public static string EncounterPath(string root, string dutyKey) =>
        Path.Combine(DutyTimelineDir(root, dutyKey), "encounter.json");

    /// <summary>指向临时 pack 的运行时布局（只读内置包为临时根/Packs，用户可写包根为独立 UserPacks）。</summary>
    public static RuntimePathLayout CreateLayout(string root) =>
        new(
            RuntimeRoot: root,
            CoreDirectory: AppContext.BaseDirectory,
            ResourcesDirectory: root,
            AcrRootDirectory: root,
            TimelineSkillsDirectory: root,
            LogDirectory: Path.Combine(root, "Log"),
            PacksDirectory: Path.Combine(root, "UserPacks"),
            BundledAcrRootDirectory: null,
            ToolsDirectory: null,
            DataRootDirectory: root,
            BundledPacksDirectory: Path.Combine(root, "Packs"));

    /// <summary>
    /// 扫描 pack 内 <c>duties/&lt;dutyKey&gt;/timeline/</c> 正文并重写 Pack v2 L0/L1/L2 索引。
    /// <paramref name="rootOrPack"/> 可为临时根（含 <c>Packs/_official</c>）或 pack 目录本身。
    /// 可选 <paramref name="defaultTerritoryId"/> 为未在 JSON 显式声明 <c>territoryId</c> 的条目补齐区域号。
    /// </summary>
    public static void EnsureIndex(string rootOrPack, uint? defaultTerritoryId = null)
    {
        var packDir = ResolvePackDirectory(rootOrPack);
        if (packDir is null)
            return;

        var dutiesDir = Path.Combine(packDir, "duties");
        if (!Directory.Exists(dutiesDir))
            return;

        var entries = new List<JsonObject>();
        var territoryByDuty = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);

        foreach (var dutyDir in Directory.EnumerateDirectories(dutiesDir, "*", SearchOption.TopDirectoryOnly)
                     .OrderBy(p => p, StringComparer.Ordinal))
        {
            var dutyKey = Path.GetFileName(dutyDir);
            var timelineDir = Path.Combine(dutyDir, "timeline");
            if (!Directory.Exists(timelineDir))
                continue;

            // 1) 副本轴（优先规范名 encounter.json，兼容 *.encounter.json）
            var encPath = Path.Combine(timelineDir, "encounter.json");
            if (!File.Exists(encPath))
            {
                encPath = Directory.EnumerateFiles(timelineDir, "*.encounter.json", SearchOption.TopDirectoryOnly)
                    .OrderBy(p => p, StringComparer.Ordinal)
                    .FirstOrDefault() ?? string.Empty;
            }

            if (!string.IsNullOrEmpty(encPath) && File.Exists(encPath))
            {
                JsonDocument? doc = null;
                try { doc = JsonDocument.Parse(File.ReadAllText(encPath)); }
                catch (JsonException) { }
                using (doc)
                {
                    if (doc is not null && doc.RootElement.ValueKind == JsonValueKind.Object)
                    {
                        var root = doc.RootElement;
                        var encounterId = GetString(root, "id") ?? dutyKey;
                        var relative = ToPackRelative(packDir, encPath);
                        var territoryId = GetUInt(root, "territoryId") ?? defaultTerritoryId ?? 1u;
                        var cfcId = GetUInt(root, "contentId") ?? 1u;
                        territoryByDuty[dutyKey] = territoryId;
                        entries.Add(new JsonObject
                        {
                            ["dutyKey"] = dutyKey,
                            ["role"] = ContentPackRoles.EncounterAxis,
                            ["variant"] = encounterId,
                            ["root"] = "bundle",
                            ["path"] = relative,
                            ["sha256"] = ContentPackPathPolicy.Sha256File(encPath),
                            ["encounterId"] = encounterId,
                            ["territoryId"] = territoryId,
                            ["cfcId"] = cfcId,
                        });
                    }
                }
            }

            // 2) 可选预报文件 forecast.json
            var forecastPath = Path.Combine(timelineDir, "forecast.json");
            if (File.Exists(forecastPath))
            {
                JsonDocument? doc = null;
                try { doc = JsonDocument.Parse(File.ReadAllText(forecastPath)); }
                catch (JsonException) { }
                using (doc)
                {
                    if (doc is not null && doc.RootElement.ValueKind == JsonValueKind.Object)
                    {
                        var root = doc.RootElement;
                        var encounterId = GetString(root, "encounterId") ?? dutyKey;
                        var hash = NormalizeEncounterHash(GetString(root, "encounterHash"));
                        entries.Add(new JsonObject
                        {
                            ["dutyKey"] = dutyKey,
                            ["role"] = ContentPackRoles.Forecast,
                            ["variant"] = encounterId,
                            ["root"] = "bundle",
                            ["path"] = ToPackRelative(packDir, forecastPath),
                            ["sha256"] = ContentPackPathPolicy.Sha256File(forecastPath),
                            ["encounterId"] = encounterId,
                            ["encounterHash"] = hash,
                        });
                    }
                }
            }

            // 3) 职业轴与折叠 files[]（duties/<dutyKey>/timeline/jobs/<acrId>/*.job.json）
            var jobsRoot = Path.Combine(timelineDir, "jobs");
            if (!Directory.Exists(jobsRoot))
                continue;

            foreach (var jobPath in Directory.EnumerateFiles(jobsRoot, "*.job.json", SearchOption.AllDirectories)
                         .OrderBy(p => p, StringComparer.Ordinal))
            {
                JsonDocument? doc = null;
                try { doc = JsonDocument.Parse(File.ReadAllText(jobPath)); }
                catch (JsonException) { }
                using (doc)
                {
                    if (doc is null || doc.RootElement.ValueKind != JsonValueKind.Object)
                        continue;

                    var root = doc.RootElement;
                    var jobDir = Path.GetDirectoryName(jobPath)!;
                    var acrId = GetString(root, "acrId") ?? new DirectoryInfo(jobDir).Name;
                    var encounterId = GetString(root, "encounterId") ?? dutyKey;
                    if (string.IsNullOrWhiteSpace(acrId) || string.IsNullOrWhiteSpace(encounterId))
                        continue;

                    var jobRelative = ToPackRelative(packDir, jobPath);
                    var foldedFiles = new JsonArray();
                    var addedScripts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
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
                            var scriptRelative = ToPackRelative(packDir, scriptFull);
                            if (addedScripts.Add(scriptRelative))
                            {
                                foldedFiles.Add(ContentPackTestFixtures.JobAxisFile(scriptRelative, ContentPackPathPolicy.Sha256File(scriptFull)));
                            }
                        }
                    }

                    if (foldedFiles.Count == 0)
                    {
                        // 无可用脚本（或全部缺失）时落一个占位脚本满足 Pack v2 校验；job JSON 自身仍按原 scripts[] 加载。
                        var placeholder = Path.Combine(jobDir, "fixture-placeholder.cs");
                        if (!File.Exists(placeholder))
                            File.WriteAllText(placeholder, "// fixture placeholder\n");
                        var placeholderRel = ToPackRelative(packDir, placeholder);
                        foldedFiles.Add(ContentPackTestFixtures.JobAxisFile(placeholderRel, ContentPackPathPolicy.Sha256File(placeholder)));
                    }

                    var jobAxis = new JsonObject
                    {
                        ["dutyKey"] = dutyKey,
                        ["role"] = ContentPackRoles.JobAxis,
                        ["variant"] = acrId,
                        ["root"] = "bundle",
                        ["path"] = jobRelative,
                        ["sha256"] = ContentPackPathPolicy.Sha256File(jobPath),
                        ["encounterId"] = encounterId,
                        ["acrId"] = acrId,
                        ["encounterHash"] = NormalizeEncounterHash(GetString(root, "encounterHash")),
                        ["files"] = foldedFiles,
                    };

                    var territory = GetUInt(root, "territoryId")
                        ?? defaultTerritoryId
                        ?? (territoryByDuty.TryGetValue(dutyKey, out var encTid) ? encTid : (uint?)null);
                    if (territory is { } t)
                        jobAxis["territoryId"] = t;

                    entries.Add(jobAxis);
                }
            }
        }

        ContentPackTestFixtures.WritePackV2(packDir, "_official", "official", "_official", entries, forceDutyIndex: true);
    }

    private static string? ResolvePackDirectory(string rootOrPack)
    {
        if (Directory.Exists(Path.Combine(rootOrPack, "duties")))
            return rootOrPack;
        var nested = Path.Combine(rootOrPack, "Packs", "_official");
        return Directory.Exists(nested) ? nested : null;
    }

    private static string ToPackRelative(string packDir, string fullPath) =>
        Path.GetRelativePath(packDir, fullPath).Replace('\\', '/');

    private static string NormalizeEncounterHash(string? hash)
    {
        if (hash is null || hash.Length != 16 || !hash.All(Uri.IsHexDigit))
            return "0000000000000000";
        return hash.ToLowerInvariant();
    }

    private static string? GetString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static uint? GetUInt(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetUInt32(out var parsed)
            ? parsed
            : null;
}
