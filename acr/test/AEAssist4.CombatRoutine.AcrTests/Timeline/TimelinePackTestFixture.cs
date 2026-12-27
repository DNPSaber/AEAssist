using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.ContentPacks;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// ACR 测试侧的 bundle 包夹具（S2 全量迁移）：把临时 <c>Timelines/</c> 风格的 encounter/job 文件提升为
/// <c>&lt;root&gt;/Packs/_official/{pack.json,timeline/...}</c>，扫描落盘文件生成合法
/// <c>encounterAxis</c>/<c>jobAxis</c>/<c>jobScript</c> 条目与哈希。测试改写文件后需再次调用 <see cref="EnsureIndex"/>。
/// </summary>
internal static class TimelinePackTestFixture
{
    /// <summary>临时根下的 pack 目录（<c>&lt;root&gt;/Packs/_official</c>）。</summary>
    public static string PackRoot(string root) => Path.Combine(root, "Packs", "_official");

    /// <summary>临时根下的 bundle timeline 目录（<c>&lt;root&gt;/Packs/_official/timeline</c>）。</summary>
    public static string TimelineRoot(string root) => Path.Combine(PackRoot(root), "timeline");

    /// <summary>扫描 pack 内的 <c>timeline</c> 正文并重写 <c>pack.json</c>；<paramref name="rootOrPack"/> 可为临时根或 pack 目录。</summary>
    public static void EnsureIndex(string rootOrPack)
    {
        var packDir = ResolvePackDirectory(rootOrPack);
        if (packDir is null)
            return;
        var timelineDir = Path.Combine(packDir, "timeline");
        if (!Directory.Exists(timelineDir))
            return;

        var entries = new List<JsonObject>();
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
        Directory.CreateDirectory(packDir);
        var entryArray = new JsonArray();
        foreach (var entry in entries)
            entryArray.Add(entry);
        var document = new JsonObject
        {
            ["schema"] = "aeassist4-content-pack-v1",
            ["schemaVersion"] = 1,
            ["packId"] = "_official",
            ["origin"] = "official",
            ["sourceId"] = "_official",
            ["version"] = "1.0.0",
            ["priority"] = 0,
            ["entries"] = entryArray,
        };
        File.WriteAllText(
            Path.Combine(packDir, "pack.json"),
            document.ToJsonString(new JsonSerializerOptions { WriteIndented = true }),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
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
