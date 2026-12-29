using System.Text.Json;
using AEAssist4.CombatRoutine.Tests;
using Xunit;

namespace AEAssist4.CombatRoutine.AcrTests.Timeline;

/// <summary>校验官方内容包（Pack v2）时间轴的文件名、ID、双语标题、补丁版本与平铺脚本布局一致性。</summary>
public sealed class BaselineTimelineNamingTests
{
    private sealed record EncounterMeta(string Id, uint TerritoryId, string TitleZh, string TitleEn);
    private sealed record JobDictEntry(string ZhCn, string En);

    [Fact]
    public void OfficialBaselineEncountersAndJobsUseUnifiedNamingAndLayout()
    {
        var acrRoot = RepositoryRoots.Find();
        var packRoot = RepositoryRoots.PackRoot;
        var dutiesRoot = RepositoryRoots.PackDutiesRoot;
        var profilesDir = Path.Combine(acrRoot, "config", "job-profiles");
        var gameDictPath = RepositoryRoots.PackGameDictPath;

        var profileJobNames = LoadProfileJobNames(profilesDir);
        var gameDictJobs = LoadGameDictJobs(gameDictPath);

        // 1. 校验全部官方副本轴（duties/<dutyKey>/timeline/encounter.json：id == dutyKey、双语 title、patch、territoryId、contentId）。
        var encounterFiles = Directory.EnumerateDirectories(dutiesRoot)
            .Select(static d => Path.Combine(d, "timeline", "encounter.json"))
            .Where(File.Exists)
            .OrderBy(static p => p, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        Assert.Equal(13, encounterFiles.Length);

        var encounters = new Dictionary<string, EncounterMeta>(StringComparer.Ordinal);
        foreach (var file in encounterFiles)
        {
            var rel = Path.GetRelativePath(packRoot, file).Replace('\\', '/');
            var parts = rel.Split('/');
            Assert.Equal(4, parts.Length);
            Assert.Equal("duties", parts[0]);
            var dutyKey = parts[1];
            Assert.Equal("timeline", parts[2]);
            Assert.Equal("encounter.json", parts[3]);

            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            var root = doc.RootElement;
            var id = GetRequiredString(root, "id", rel);
            Assert.Equal(dutyKey, id);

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

            encounters[id] = new EncounterMeta(id, territoryId, titleZh, titleEn);
        }

        // 2. 校验全部官方职业轴（duties/<dutyKey>/timeline/jobs/<acrId>/<dutyKey>.job.json + 平铺 P*.cs）。
        var jobFiles = Directory.EnumerateDirectories(dutiesRoot)
            .Select(static d => Path.Combine(d, "timeline", "jobs"))
            .Where(Directory.Exists)
            .SelectMany(static jobsDir => Directory.EnumerateFiles(jobsDir, "*.job.json", SearchOption.AllDirectories))
            .OrderBy(static p => p, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        Assert.Equal(273, jobFiles.Length);

        var legacyScriptDirs = new List<string>();
        var orphanScripts = new List<string>();

        foreach (var file in jobFiles)
        {
            var rel = Path.GetRelativePath(packRoot, file).Replace('\\', '/');
            var parts = rel.Split('/');
            Assert.Equal(6, parts.Length);
            Assert.Equal("duties", parts[0]);
            var folderDutyKey = parts[1];
            Assert.Equal("timeline", parts[2]);
            Assert.Equal("jobs", parts[3]);
            var folderAcrId = parts[4];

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

            Assert.Equal(folderDutyKey, encounterId);
            Assert.Equal(acrId, folderAcrId);
            Assert.Equal($"{encounterId}.job.json", parts[5]);
            Assert.True(encounters.TryGetValue(encounterId, out var enc), $"{rel}: unknown encounterId '{encounterId}'.");
            Assert.Equal(enc!.TerritoryId, territoryId);

            Assert.True(profileJobNames.TryGetValue(acrId, out var profileJobName), $"{rel}: missing job profile for '{acrId}'.");
            Assert.Equal($"{profileJobName!.ToLowerInvariant()}-{encounterId}", id);

            Assert.True(gameDictJobs.TryGetValue(acrId, out var jobDict), $"{rel}: missing game-dict entry for '{acrId}'.");
            var expectedZh = $"{enc.TitleZh} · {jobDict!.ZhCn} ({acrId})";
            var expectedEn = $"{enc.TitleEn} · {jobDict.En} ({acrId})";
            Assert.Equal(expectedZh, title);
            Assert.Equal(expectedZh, titleZh);
            Assert.Equal(expectedEn, titleEn);

            var jobDir = Path.GetDirectoryName(file)!;
            Assert.True(root.TryGetProperty("scripts", out var scriptsEl) && scriptsEl.ValueKind == JsonValueKind.Array, $"{rel}: missing scripts[].");
            var declaredScripts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var scriptEntry in scriptsEl.EnumerateArray())
            {
                var scriptRel = scriptEntry.GetString();
                Assert.False(string.IsNullOrWhiteSpace(scriptRel), $"{rel}: empty script entry.");
                Assert.DoesNotContain('/', scriptRel!);
                Assert.DoesNotContain('\\', scriptRel!);
                Assert.EndsWith(".cs", scriptRel!, StringComparison.OrdinalIgnoreCase);
                Assert.True(File.Exists(Path.Combine(jobDir, scriptRel!)), $"{rel}: missing flat script file '{scriptRel}'.");
                declaredScripts.Add(scriptRel!);
            }
            Assert.NotEmpty(declaredScripts);

            // 3. 确认 Pack v2 职业轴目录内无旧 scripts/ 子目录，且无未索引的孤儿 .cs 文件。
            if (Directory.Exists(Path.Combine(jobDir, "scripts")))
                legacyScriptDirs.Add(Path.GetRelativePath(packRoot, Path.Combine(jobDir, "scripts")).Replace('\\', '/'));

            foreach (var csFile in Directory.EnumerateFiles(jobDir, "*.cs", SearchOption.TopDirectoryOnly))
            {
                var name = Path.GetFileName(csFile);
                if (!declaredScripts.Contains(name))
                    orphanScripts.Add(Path.GetRelativePath(packRoot, csFile).Replace('\\', '/'));
            }
        }

        Assert.Empty(legacyScriptDirs);
        Assert.Empty(orphanScripts);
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
