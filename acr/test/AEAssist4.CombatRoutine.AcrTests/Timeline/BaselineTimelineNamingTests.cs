using System.Text.Json;
using AEAssist4.CombatRoutine.Tests;
using Xunit;

namespace AEAssist4.CombatRoutine.AcrTests.Timeline;

/// <summary>校验官方基线时间轴仓库（<c>_baseline</c>）的文件名、ID、双语标题、补丁版本与脚本目录布局一致性。</summary>
public sealed class BaselineTimelineNamingTests
{
    private sealed record EncounterMeta(string Id, string Tier, uint TerritoryId, string TitleZh, string TitleEn);
    private sealed record JobDictEntry(string ZhCn, string En);

    [Fact]
    public void OfficialBaselineEncountersAndJobsUseUnifiedNamingAndLayout()
    {
        var acrRoot = RepositoryRoots.Find();
        var baselineRoot = Path.Combine(acrRoot, "config", "timelines", "_baseline");
        var encountersRoot = Path.Combine(baselineRoot, "encounters");
        var jobsRoot = Path.Combine(baselineRoot, "jobs");
        var profilesDir = Path.Combine(acrRoot, "config", "job-profiles");
        var gameDictPath = Path.Combine(baselineRoot, "i18n", "game-dict.json");

        var profileJobNames = LoadProfileJobNames(profilesDir);
        var gameDictJobs = LoadGameDictJobs(gameDictPath);

        // 1. 校验全部官方副本轴（filename / id / title / titleI18n / patch / territoryId / contentId）。
        var encounterFiles = Directory.EnumerateFiles(encountersRoot, "*.encounter.json", SearchOption.AllDirectories)
            .OrderBy(static p => p, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        Assert.Equal(13, encounterFiles.Length);

        var encounters = new Dictionary<string, EncounterMeta>(StringComparer.Ordinal);
        foreach (var file in encounterFiles)
        {
            var rel = Path.GetRelativePath(baselineRoot, file).Replace('\\', '/');
            var parts = rel.Split('/');
            Assert.Equal(3, parts.Length);
            Assert.Equal("encounters", parts[0]);
            var tier = parts[1];

            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            var root = doc.RootElement;
            var id = GetRequiredString(root, "id", rel);
            Assert.Equal($"{id}.encounter.json", parts[2]);

            var title = GetRequiredString(root, "title", rel);
            var titleI18n = root.GetProperty("titleI18n");
            var titleZh = GetRequiredString(titleI18n, "zh-CN", rel);
            var titleEn = GetRequiredString(titleI18n, "en", rel);
            Assert.Equal(titleZh, title);

            var patch = GetRequiredString(root, "patch", rel);
            Assert.False(string.IsNullOrWhiteSpace(patch), $"{rel}: patch is empty.");

            var territoryId = root.GetProperty("territoryId").GetUInt32();
            var contentId = root.GetProperty("contentId").GetUInt32();
            Assert.True(territoryId > 0, $"{rel}: territoryId must be > 0.");
            Assert.True(contentId > 0, $"{rel}: contentId must be > 0.");

            encounters[id] = new EncounterMeta(id, tier, territoryId, titleZh, titleEn);
        }

        // 2. 校验全部官方职业轴（路径层级 / id / 双语 title / territoryId / scripts/<slug>/ 子目录布局）。
        var jobFiles = Directory.EnumerateFiles(jobsRoot, "*.job.json", SearchOption.AllDirectories)
            .OrderBy(static p => p, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        Assert.Equal(273, jobFiles.Length);

        foreach (var file in jobFiles)
        {
            var rel = Path.GetRelativePath(baselineRoot, file).Replace('\\', '/');
            var parts = rel.Split('/');
            Assert.Equal(4, parts.Length);
            Assert.Equal("jobs", parts[0]);
            var tier = parts[1];
            var folderAcrId = parts[2];

            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            var root = doc.RootElement;
            var acrId = GetRequiredString(root, "acrId", rel);
            var encounterId = GetRequiredString(root, "encounterId", rel);
            var id = GetRequiredString(root, "id", rel);
            var title = GetRequiredString(root, "title", rel);
            var titleI18n = root.GetProperty("titleI18n");
            var titleZh = GetRequiredString(titleI18n, "zh-CN", rel);
            var titleEn = GetRequiredString(titleI18n, "en", rel);
            var territoryId = root.GetProperty("territoryId").GetUInt32();

            Assert.Equal(acrId, folderAcrId);
            Assert.Equal($"{encounterId}.job.json", parts[3]);
            Assert.True(encounters.TryGetValue(encounterId, out var enc), $"{rel}: unknown encounterId '{encounterId}'.");
            Assert.Equal(enc!.Tier, tier);
            Assert.Equal(enc.TerritoryId, territoryId);

            Assert.True(profileJobNames.TryGetValue(acrId, out var profileJobName), $"{rel}: missing job profile for '{acrId}'.");
            Assert.Equal($"{profileJobName!.ToLowerInvariant()}-{encounterId}", id);

            Assert.True(gameDictJobs.TryGetValue(acrId, out var jobDict), $"{rel}: missing game-dict entry for '{acrId}'.");
            var expectedZh = $"{enc.TitleZh} · {jobDict!.ZhCn} ({acrId})";
            var expectedEn = $"{enc.TitleEn} · {jobDict.En} ({acrId})";
            Assert.Equal(expectedZh, title);
            Assert.Equal(expectedZh, titleZh);
            Assert.Equal(expectedEn, titleEn);

            var jobDir = Path.GetDirectoryName(file)!;
            var expectedPrefix = $"scripts/{encounterId}/";
            Assert.True(root.TryGetProperty("scripts", out var scriptsEl) && scriptsEl.ValueKind == JsonValueKind.Array, $"{rel}: missing scripts[].");
            foreach (var scriptEntry in scriptsEl.EnumerateArray())
            {
                var scriptRel = scriptEntry.GetString();
                Assert.False(string.IsNullOrWhiteSpace(scriptRel), $"{rel}: empty script entry.");
                Assert.StartsWith(expectedPrefix, scriptRel!, StringComparison.Ordinal);
                Assert.True(File.Exists(Path.Combine(jobDir, scriptRel!)), $"{rel}: missing script file '{scriptRel}'.");
            }
        }

        // 3. 确认各职业 scripts/ 根目录下不存在散落的 .cs 文件。
        var looseScripts = new List<string>();
        foreach (var tierDir in Directory.EnumerateDirectories(jobsRoot))
        {
            foreach (var acrDir in Directory.EnumerateDirectories(tierDir))
            {
                var scriptsDir = Path.Combine(acrDir, "scripts");
                if (!Directory.Exists(scriptsDir))
                    continue;

                foreach (var csFile in Directory.EnumerateFiles(scriptsDir, "*.cs", SearchOption.TopDirectoryOnly))
                    looseScripts.Add(Path.GetRelativePath(baselineRoot, csFile).Replace('\\', '/'));
            }
        }
        Assert.Empty(looseScripts);
    }

    private static Dictionary<string, string> LoadProfileJobNames(string profilesDir)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(profilesDir, "*.json", SearchOption.TopDirectoryOnly))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            var root = doc.RootElement;
            map[GetRequiredString(root, "acrId", file)] = GetRequiredString(root, "jobName", file);
        }
        return map;
    }

    private static Dictionary<string, JobDictEntry> LoadGameDictJobs(string gameDictPath)
    {
        var map = new Dictionary<string, JobDictEntry>(StringComparer.Ordinal);
        using var doc = JsonDocument.Parse(File.ReadAllText(gameDictPath));
        foreach (var prop in doc.RootElement.GetProperty("jobs").EnumerateObject())
        {
            map[prop.Name] = new JobDictEntry(
                GetRequiredString(prop.Value, "zh-CN", gameDictPath),
                GetRequiredString(prop.Value, "en", gameDictPath));
        }
        return map;
    }

    private static string GetRequiredString(JsonElement element, string propertyName, string origin)
    {
        Assert.True(element.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.String,
            $"{origin}: missing string property '{propertyName}'.");
        var value = prop.GetString();
        Assert.False(string.IsNullOrWhiteSpace(value), $"{origin}: property '{propertyName}' is empty.");
        return value!;
    }
}
