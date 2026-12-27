using System.Text.Json;
using System.Text.Json.Nodes;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests.Content;
using AEAssist4.ContentPacks;
using AEAssist4.Framework;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// S2 时间轴测试夹具：把旧式临时 <c>Timelines/</c> 夹具提升为全 bundle 官方内容包
/// （<c>&lt;root&gt;/Packs/_official/{pack.json,timeline/...}</c>），供只读官方包的
/// <c>EncounterTimelineLoader</c>/<c>TimelineSessionCoordinator</c> 使用。
/// 通过扫描已落盘的 encounter/job 文件生成合法的 <c>encounterAxis</c>/<c>jobAxis</c>/<c>jobScript</c> 条目与哈希，
/// 不改变加载器语义；测试改写文件后需再次调用 <see cref="EnsureIndex"/> 刷新索引。
/// </summary>
internal static class TimelinePackTestFixture
{
    /// <summary>临时根下的 pack 目录（<c>&lt;root&gt;/Packs/_official</c>）。</summary>
    public static string PackRoot(string root) => Path.Combine(root, "Packs", "_official");

    /// <summary>临时根下的 bundle timeline 目录（<c>&lt;root&gt;/Packs/_official/timeline</c>）。</summary>
    public static string TimelineRoot(string root) => Path.Combine(PackRoot(root), "timeline");

    /// <summary>指向临时 pack 的运行时布局（PacksDirectory=临时根/Packs，无内置 Packs）。</summary>
    public static RuntimePathLayout CreateLayout(string root) =>
        new(
            RuntimeRoot: root,
            CoreDirectory: AppContext.BaseDirectory,
            ResourcesDirectory: root,
            AcrRootDirectory: root,
            TimelineSkillsDirectory: root,
            LogDirectory: Path.Combine(root, "Log"),
            PacksDirectory: Path.Combine(root, "Packs"),
            BundledAcrRootDirectory: null,
            ToolsDirectory: null,
            DataRootDirectory: root,
            BundledPacksDirectory: null);

    /// <summary>
    /// 扫描 pack 内的 <c>timeline</c> 正文并重写 <c>pack.json</c>。
    /// <paramref name="rootOrPack"/> 可为临时根（含 <c>Packs/_official</c>）或 pack 目录本身。
    /// </summary>
    public static void EnsureIndex(string rootOrPack)
    {
        var packDir = ResolvePackDirectory(rootOrPack);
        if (packDir is null)
            return;
        var timelineDir = Path.Combine(packDir, "timeline");
        if (!Directory.Exists(timelineDir))
            return;

        var entries = new List<JsonObject>();
        var jobs = new List<(string RelativePath, string FullPath, string AcrId, string EncounterId, string EncounterHash, List<string> Scripts)>();
        var jobScriptEntries = new List<JsonObject>();

        foreach (var encPath in Directory.EnumerateFiles(timelineDir, "*.encounter.json", SearchOption.AllDirectories)
                     .OrderBy(p => p, StringComparer.Ordinal))
        {
            JsonDocument doc;
            try { doc = JsonDocument.Parse(File.ReadAllText(encPath)); }
            catch (JsonException) { continue; }
            using (doc)
            {
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                    continue;
                var encounterId = GetString(root, "id") ?? Stem(encPath, ".encounter.json");
                if (string.IsNullOrWhiteSpace(encounterId))
                    continue;
                var relative = ToPackRelative(packDir, encPath);
                var territoryId = GetUInt(root, "territoryId") ?? ZoneTerritory(relative, "encounters/") ?? 1u;
                var cfcId = GetUInt(root, "contentId") ?? 1u;
                entries.Add(new JsonObject
                {
                    ["dutyKey"] = encounterId,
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

        foreach (var jobPath in Directory.EnumerateFiles(timelineDir, "*.job.json", SearchOption.AllDirectories)
                     .OrderBy(p => p, StringComparer.Ordinal))
        {
            JsonDocument doc;
            try { doc = JsonDocument.Parse(File.ReadAllText(jobPath)); }
            catch (JsonException) { continue; }
            using (doc)
            {
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                    continue;
                var jobDir = Path.GetDirectoryName(jobPath)!;
                var acrId = GetString(root, "acrId") ?? new DirectoryInfo(jobDir).Name;
                var encounterId = GetString(root, "encounterId") ?? Stem(jobPath, ".job.json");
                if (string.IsNullOrWhiteSpace(acrId) || string.IsNullOrWhiteSpace(encounterId))
                    continue;

                var jobRelative = ToPackRelative(packDir, jobPath);
                var axisScripts = new JsonArray();
                var existingScriptRels = new List<string>();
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
                        existingScriptRels.Add(normalized);
                    }
                }
                if (existingScriptRels.Count == 0)
                {
                    // 无可用脚本（或全部缺失）时落一个占位脚本，仅用于满足 pack 校验；job JSON 自身仍按原 scripts[] 加载。
                    var placeholder = Path.Combine(jobDir, "scripts", "fixture-placeholder.cs");
                    Directory.CreateDirectory(Path.GetDirectoryName(placeholder)!);
                    File.WriteAllText(placeholder, "// fixture placeholder\n");
                    existingScriptRels.Add("scripts/fixture-placeholder.cs");
                }

                foreach (var normalized in existingScriptRels)
                {
                    var scriptFull = Path.GetFullPath(Path.Combine(jobDir, normalized.Replace('/', Path.DirectorySeparatorChar)));
                    var scriptRelative = ToPackRelative(packDir, scriptFull);
                    axisScripts.Add(scriptRelative);
                    jobScriptEntries.Add(new JsonObject
                    {
                        ["dutyKey"] = encounterId,
                        ["role"] = ContentPackRoles.JobScript,
                        ["variant"] = $"{acrId}/{Path.GetFileNameWithoutExtension(normalized)}",
                        ["root"] = "bundle",
                        ["path"] = scriptRelative,
                        ["sha256"] = ContentPackPathPolicy.Sha256File(scriptFull),
                        ["encounterId"] = encounterId,
                        ["acrId"] = acrId,
                    });
                }

                var hash = GetString(root, "encounterHash");
                if (hash is null || hash.Length != 16 || !hash.All(Uri.IsHexDigit))
                    hash = "0000000000000000";
                hash = hash.ToLowerInvariant();
                var jobAxis = new JsonObject
                {
                    ["dutyKey"] = encounterId,
                    ["role"] = ContentPackRoles.JobAxis,
                    ["variant"] = acrId,
                    ["root"] = "bundle",
                    ["path"] = jobRelative,
                    ["sha256"] = ContentPackPathPolicy.Sha256File(jobPath),
                    ["encounterId"] = encounterId,
                    ["acrId"] = acrId,
                    ["encounterHash"] = hash,
                    ["scripts"] = axisScripts,
                };
                var territory = GetUInt(root, "territoryId") ?? ZoneTerritory(jobRelative, "jobs/");
                if (territory is { } t)
                    jobAxis["territoryId"] = t;
                entries.Add(jobAxis);
            }
        }

        entries.AddRange(jobScriptEntries);
        ContentPackTestFixtures.WritePackFile(packDir, ContentPackTestFixtures.PackDocument("_official", "official", null, entries));
    }

    private static string? ResolvePackDirectory(string rootOrPack)
    {
        if (Directory.Exists(Path.Combine(rootOrPack, "timeline")))
            return rootOrPack;
        var nested = Path.Combine(rootOrPack, "Packs", "_official");
        return Directory.Exists(nested) ? nested : null;
    }

    private static string ToPackRelative(string packDir, string fullPath) =>
        Path.GetRelativePath(packDir, fullPath).Replace('\\', '/');

    private static string Stem(string path, string suffix)
    {
        var name = Path.GetFileName(path);
        return name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) ? name[..^suffix.Length] : Path.GetFileNameWithoutExtension(name);
    }

    // 从 timeline/<encounters|jobs>/<zone>/... 推导区域号（数字目录优先，如 1228/1122）。
    private static uint? ZoneTerritory(string relativePath, string marker)
    {
        var index = relativePath.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (index < 0)
            return null;
        var rest = relativePath[(index + marker.Length)..];
        var slash = rest.IndexOf('/');
        if (slash <= 0)
            return null;
        return uint.TryParse(rest[..slash], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var zone)
            ? zone
            : null;
    }

    private static string? GetString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static uint? GetUInt(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetUInt32(out var parsed)
            ? parsed
            : null;
}
