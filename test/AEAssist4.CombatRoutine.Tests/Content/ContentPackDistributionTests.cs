using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.ContentPacks;
using AEAssist4.Framework;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Content;

/// <summary>
/// S2 全量迁移 B 的发布回读验收：开发 staging 只铺 <c>Output/&lt;Config&gt;/Packs/_official</c>；发布 ZIP 只携带
/// <c>Packs/_official</c>（无旧 Duties/Timelines 根）；readback 对索引全部条目按 <c>Packs/_official/&lt;path&gt;</c>
/// 校验存在 + SHA-256（缺包/哈希错/旧 root 别名硬失败）；解压后在无源码、无旧根、干净用户根下回读全部角色与
/// M10S/FRU/1062 试点。
/// </summary>
[Collection(ContentPackLocatorCollection.Name)]
public sealed class ContentPackDistributionTests
{
    private const string StageScript = "tools/stage-dev-timelines.ps1";
    private const string PackageScript = "tools/package-dalamud-release.ps1";

    [Fact]
    public void StageDevScriptStagesOnlyOfficialPackAndStagedLayoutResolves()
    {
        var repoRoot = FindRepoRoot();
        using var temp = new ContentPackTestFixtures.TempDirectory("s2stage");
        var configRoot = Path.Combine(temp.Path, "config");
        // 旧布局残留（build-owned）：stage 后必须被清理；非 build-owned 的第三目录保留。
        Directory.CreateDirectory(Path.Combine(configRoot, "Duties"));
        File.WriteAllText(Path.Combine(configRoot, "Duties", "stale.txt"), "stale");
        Directory.CreateDirectory(Path.Combine(configRoot, "Timelines", "_baseline"));
        File.WriteAllText(Path.Combine(configRoot, "Timelines", "_baseline", "stale.txt"), "stale");
        Directory.CreateDirectory(Path.Combine(configRoot, "Timelines", "third"));
        File.WriteAllText(Path.Combine(configRoot, "Timelines", "third", "keep.txt"), "user");

        var result = RunPowerShell(repoRoot, StageScript, "-Configuration", "Release", "-DestinationRoot", configRoot);
        Assert.True(result.ExitCode == 0, result.Output);
        Assert.Contains("staged official Packs", result.Output, StringComparison.OrdinalIgnoreCase);

        var stagedPack = Path.Combine(configRoot, "Packs", "_official");
        var sourcePack = Path.Combine(repoRoot, "data", "packs", "_official");
        Assert.True(File.Exists(Path.Combine(stagedPack, "pack.json")), "staged Packs/_official/pack.json missing");
        Assert.Equal(
            ContentPackPathPolicy.Sha256File(Path.Combine(sourcePack, "pack.json")),
            ContentPackPathPolicy.Sha256File(Path.Combine(stagedPack, "pack.json")));
        Assert.True(Directory.Exists(Path.Combine(stagedPack, "index")), "staged Packs/_official/index missing");
        Assert.True(Directory.Exists(Path.Combine(stagedPack, "global")), "staged Packs/_official/global missing");
        Assert.True(Directory.Exists(Path.Combine(stagedPack, "duties")), "staged Packs/_official/duties missing");
        Assert.False(Directory.Exists(Path.Combine(stagedPack, "timeline")), "legacy timeline/ dir must not exist in Pack v2");
        Assert.False(Directory.Exists(Path.Combine(stagedPack, "shards")), "legacy shards/ dir must not exist in Pack v2");
        Assert.False(Directory.Exists(Path.Combine(stagedPack, ".cache")), "staged pack must not contain .cache");

        // 只输出 Packs：旧 build-owned 根被清理，非 build-owned 的第三方目录保留。
        Assert.False(Directory.Exists(Path.Combine(configRoot, "Duties")), "legacy Duties root must be removed from dev output");
        Assert.False(Directory.Exists(Path.Combine(configRoot, "Timelines", "_baseline")), "legacy Timelines/_baseline must be removed from dev output");
        Assert.True(File.Exists(Path.Combine(configRoot, "Timelines", "third", "keep.txt")), "non-build-owned third-party dir must be preserved");

        var sourceEntries = ReadPackEntryCount(Path.Combine(sourcePack, "pack.json"));
        Assert.Equal(1585, sourceEntries);
        Assert.Equal(9, ReadStaticEntryCount(Path.Combine(sourcePack, "pack.json")));
        Assert.Equal(13, ReadDutyIndexCount(Path.Combine(sourcePack, "pack.json")));
        Assert.Equal(8, ReadBucketCount(Path.Combine(sourcePack, "pack.json")));
        Assert.Equal(sourceEntries, ReadPackEntryCount(Path.Combine(stagedPack, "pack.json")));
        Assert.All(ReadPackRoots(Path.Combine(stagedPack, "pack.json")), root => Assert.Equal("bundle", root));

        // 旧调用形态（-DestinationRoot <Config>/Timelines）仍把 Packs 落在兄弟目录，且不再生成旧 _baseline。
        var legacyConfig = Path.Combine(temp.Path, "legacy-config");
        Directory.CreateDirectory(Path.Combine(legacyConfig, "Timelines"));
        var legacyResult = RunPowerShell(repoRoot, StageScript, "-Configuration", "Release", "-DestinationRoot", Path.Combine(legacyConfig, "Timelines"));
        Assert.True(legacyResult.ExitCode == 0, legacyResult.Output);
        Assert.True(File.Exists(Path.Combine(legacyConfig, "Packs", "_official", "pack.json")));
        Assert.False(Directory.Exists(Path.Combine(legacyConfig, "Timelines", "_baseline")));

        // Staged 布局只经 Packs 包根三层惰性解析：启动 0 L1/L2 加载，按需命中 m10s L1 与 ai.sam L2。
        ContentPackLocator.InvalidateCache();
        Assert.True(ContentPackLocator.TryCreate(Path.Combine(configRoot, "Packs"), out var resolver));
        Assert.Equal(13, resolver.DeclaredDutyIndexCount);
        Assert.Equal(8, resolver.DeclaredBucketCount);
        Assert.Equal(273, resolver.DeclaredJobShardCount);
        Assert.Equal(294, resolver.DeclaredShardCount);
        Assert.Equal(0, resolver.LoadedShardCount);
        Assert.True(resolver.TryResolveEncounterAxis("m10s", out var axis));
        Assert.Equal(Path.Combine(stagedPack, "duties", "m10s", "timeline", "encounter.json"), axis.AbsolutePath);
        Assert.Equal(1, resolver.LoadedDutyIndexCount);
        Assert.Equal(0, resolver.LoadedJobShardCount);
        Assert.True(resolver.TryResolveJobAxis("m10s", "ai.sam", out var job));
        Assert.Equal(Path.Combine(stagedPack, "duties", "m10s", "timeline", "jobs", "ai.sam", "m10s.job.json"), job.AbsolutePath);
        Assert.Equal(1, resolver.LoadedDutyIndexCount);
        Assert.Equal(1, resolver.LoadedJobShardCount);
        Assert.True(resolver.TryResolveFlowScript("1062_snowcloak", out var flow));
        Assert.Equal(Path.Combine(stagedPack, "duties", "d26snowcloak", "flow-script.cs"), flow.AbsolutePath);
        Assert.Equal(1, resolver.LoadedBucketCount);
        Assert.Equal(sourceEntries, resolver.Entries.Count);
        Assert.Equal(294, resolver.LoadedShardCount);
        Assert.All(resolver.Entries, entry => Assert.Equal("bundle", entry.RootAlias));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void StageDevScriptMirrorsOfficialPackWithoutRobocopy(bool linkedSource, bool linkedOutput)
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("mirror");
        var source = ContentPackTestFixtures.CreateRoots(temp, "workspace/source ").BundleRoot;
        const string timeline = "duties/trial/timeline";
        const string encounter = timeline + "/encounter.json";
        const string job = timeline + "/jobs/ai.sam/trial.job.json";
        var encounterSha = ContentPackTestFixtures.WriteFile(source, encounter, """{"version":2}""");
        var jobSha = ContentPackTestFixtures.WriteFile(source, job, "{}");
        ContentPackTestFixtures.WritePackV2(source, "_official", "official", "_official",
        [
            ContentPackTestFixtures.Entry("trial", ContentPackRoles.EncounterAxis, "trial", "bundle", encounter, encounterSha),
            ContentPackTestFixtures.Entry("trial", ContentPackRoles.JobAxis, "ai.sam", "bundle", job, jobSha),
        ]);
        ContentPackTestFixtures.WriteFile(source, timeline + "/.cache/local.bin", "cache");
        ContentPackTestFixtures.WriteFile(source, encounter + ".tmp-123", "partial");

        var workspace = Path.Combine(temp.Path, "workspace");
        var config = Path.Combine(workspace, "output");
        var staged = Path.Combine(config, "Packs", "_official");
        ContentPackTestFixtures.WriteFile(staged, encounter, """{"version":1}""");
        ContentPackTestFixtures.WriteFile(staged, timeline + "/removed.json", "stale");
        ContentPackTestFixtures.WriteFile(staged, timeline + "/obsolete/nested/file", "stale");
        ContentPackTestFixtures.WriteFile(staged, timeline + "/jobs", "was a file");
        ContentPackTestFixtures.WriteFile(staged, "pack.json/old", "was a directory");
        ContentPackTestFixtures.WriteFile(config, "Packs/third/keep.txt", "user pack");
        ContentPackTestFixtures.WriteFile(config, "Timelines/third/keep.txt", "user timeline");

        var alias = Path.Combine(temp.Path, "alias");
        if (linkedSource || linkedOutput)
            Assert.True(ContentPackTestFixtures.TryCreateDirectoryLink(alias, workspace));
        var result = StageWithoutRobocopy(temp,
            linkedSource ? Path.Combine(alias, "source pack") : source,
            linkedOutput ? Path.Combine(alias, "output") : config);
        Assert.True(result.ExitCode == 0, result.Output);
        Assert.Equal(2, ReadPackEntryCount(Path.Combine(staged, "pack.json")));
        Assert.Equal(encounterSha, ContentPackPathPolicy.Sha256File(Path.Combine(staged, encounter)));
        Assert.Equal(jobSha, ContentPackPathPolicy.Sha256File(Path.Combine(staged, job)));
        Assert.True(Directory.Exists(Path.Combine(staged, "global")));
        Assert.False(Path.Exists(Path.Combine(staged, timeline, "removed.json")));
        Assert.False(Path.Exists(Path.Combine(staged, timeline, "obsolete")));
        Assert.False(Path.Exists(Path.Combine(staged, timeline, ".cache")));
        Assert.False(Path.Exists(Path.Combine(staged, encounter + ".tmp-123")));
        Assert.Equal("user pack", File.ReadAllText(Path.Combine(config, "Packs", "third", "keep.txt")));
        Assert.Equal("user timeline", File.ReadAllText(Path.Combine(config, "Timelines", "third", "keep.txt")));
    }

    [Theory]
    [InlineData("Packs/_official", "")]
    [InlineData("Packs/_official/source", "")]
    // Exclude the nested output from copying even if the overlap guard regresses.
    [InlineData("source", "source/.cache/output")]
    [InlineData("Duties/source", "")]
    [InlineData("Timelines/_baseline/source", "")]
    public void StageDevScriptRejectsOverlappingPathsBeforeWriting(string sourcePath, string outputPath)
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("overlap");
        var source = Path.Combine(temp.Path, sourcePath);
        var config = Path.Combine(temp.Path, outputPath);
        ContentPackTestFixtures.WritePackV2(source, "_official", "official", "_official", []);
        var index = Path.Combine(source, "pack.json");
        var indexSha = ContentPackPathPolicy.Sha256File(index);
        ContentPackTestFixtures.WriteFile(source, ".cache/original.txt", "original");
        ContentPackTestFixtures.WriteFile(config, "Packs/_official/keep.txt", "previous");

        var result = StageWithoutRobocopy(temp, source, config);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("paths overlap", result.Output, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(indexSha, ContentPackPathPolicy.Sha256File(index));
        Assert.Equal("original", File.ReadAllText(Path.Combine(source, ".cache", "original.txt")));
        Assert.Equal("previous", File.ReadAllText(Path.Combine(config, "Packs", "_official", "keep.txt")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StageDevScriptPreservesSourceInsideOldPackThroughLinkedParent(bool linkedOutput)
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("linked-source");
        var config = Path.Combine(temp.Path, "output");
        var staged = Path.Combine(config, "Packs", "_official");
        var source = Path.Combine(staged, "source");
        ContentPackTestFixtures.WritePackV2(source, "_official", "official", "_official", []);
        var index = Path.Combine(source, "pack.json");
        var indexSha = ContentPackPathPolicy.Sha256File(index);
        var alias = Path.Combine(temp.Path, "alias");
        Assert.True(ContentPackTestFixtures.TryCreateDirectoryLink(alias, linkedOutput ? config : staged));

        var result = StageWithoutRobocopy(temp,
            linkedOutput ? source : Path.Combine(alias, "source"),
            linkedOutput ? alias : config);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("paths overlap", result.Output, StringComparison.OrdinalIgnoreCase);
        Assert.True(File.Exists(index), result.Output);
        Assert.Equal(indexSha, ContentPackPathPolicy.Sha256File(index));
        Assert.False(File.Exists(Path.Combine(staged, "pack.json")));
    }

    [Theory]
    [InlineData("Packs")]
    [InlineData("Packs/_official")]
    [InlineData("Duties")]
    [InlineData("Timelines")]
    [InlineData("Timelines/_baseline")]
    public void StageDevScriptRejectsLinksInManagedOutput(string relativePath)
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("linked-output");
        var source = ContentPackTestFixtures.CreateRoots(temp).BundleRoot;
        ContentPackTestFixtures.WritePackV2(source, "_official", "official", "_official", []);
        var config = Path.Combine(temp.Path, "output");
        var link = Path.Combine(config, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        var outside = Path.Combine(temp.Path, "user");
        ContentPackTestFixtures.WriteFile(outside, "keep.txt", "original");
        Assert.True(ContentPackTestFixtures.TryCreateDirectoryLink(link, outside));

        var result = StageWithoutRobocopy(temp, source, config);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("linked output directory", result.Output, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("original", File.ReadAllText(Path.Combine(outside, "keep.txt")));
        Assert.False(File.Exists(Path.Combine(config, "Packs", "_official", "pack.json")));
    }

    [Fact]
    public void ReleasePackageShipsOnlyPacksAndReadsBackEveryEntryFromCleanRoot()
    {
        var repoRoot = FindRepoRoot();
        using var temp = new ContentPackTestFixtures.TempDirectory("s2readback");
        var configDir = Path.Combine(temp.Path, "build-output");
        WriteFakeBuildArtifacts(configDir);
        var sourceEntries = ReadPackEntryCount(Path.Combine(repoRoot, "data", "packs", "_official", "pack.json"));
        Assert.Equal(1585, sourceEntries);

        // 真实 staging 脚本铺官方 Packs 到隔离输出；不创建任何旧 Duties/Timelines 根。
        var stage = RunPowerShell(repoRoot, StageScript, "-Configuration", "Release", "-DestinationRoot", configDir);
        Assert.True(stage.ExitCode == 0, stage.Output);

        var zipPath = Path.Combine(temp.Path, "out", "AEAssist4.zip");
        var package = RunPackage(repoRoot, configDir, zipPath, Path.Combine(temp.Path, "out", "pluginmaster.json"));
        Assert.True(package.ExitCode == 0, package.Output);
        Assert.Contains($"content-pack readback: {sourceEntries} entries,", package.Output, StringComparison.OrdinalIgnoreCase);

        var extracted = Path.Combine(temp.Path, "extracted");
        ZipFile.ExtractToDirectory(zipPath, extracted);

        using (var archive = ZipFile.OpenRead(zipPath))
        {
            var names = archive.Entries.Select(entry => entry.FullName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            // 只携带 Pack v2 Packs/_official 运行时内容；旧 Duties/、Timelines/_baseline/、TimelineSkills/ 与旧 shards/timeline 不再出现。
            Assert.Contains("Packs/_official/pack.json", names);
            Assert.Contains("AEAssist4.ContentPacks.dll", names);
            Assert.DoesNotContain("ACR/TestAcr/AEAssist4.ContentPacks.dll", names);
            Assert.Contains("Packs/_official/duties/m10s/timeline/forecast.json", names);
            Assert.Contains("Packs/_official/duties/d26snowcloak/timeline/forecast.json", names);
            Assert.Contains("Packs/_official/index/duties/m10s.index.json", names);
            Assert.Contains("Packs/_official/index/duties/fru.index.json", names);
            Assert.Contains("Packs/_official/index/duties/bucket-arr.index.json", names);
            Assert.Contains("Packs/_official/index/timeline/m10s/ai.sam.shard.json", names);
            Assert.Contains("Packs/_official/global/duties/manifest.json", names);
            Assert.Contains("Packs/_official/global/duties/metadata.json", names);
            Assert.Contains("Packs/_official/global/i18n/game-dict.json", names);
            Assert.Contains("Packs/_official/duties/m10s/scripts/M10sEncounterScript.cs", names);
            Assert.Contains("Packs/_official/duties/d26snowcloak/scripts/D26snowcloakEncounterScript.cs", names);
            Assert.Contains("Packs/_official/duties/d26snowcloak/flow.json", names);
            Assert.Contains("Packs/_official/duties/d26snowcloak/flow-script.cs", names);
            Assert.Contains("Packs/_official/duties/m10s/strategies.json", names);
            Assert.Contains("Packs/_official/duties/m10s/waymarks.json", names);
            Assert.Contains("Packs/_official/duties/m10s/timeline/encounter.json", names);
            Assert.Contains("Packs/_official/duties/fru/timeline/encounter.json", names);
            Assert.Contains("Packs/_official/duties/dsw2/timeline/encounter.json", names);
            Assert.Contains("Packs/_official/duties/m10s/timeline/jobs/ai.sam/m10s.job.json", names);
            Assert.Contains("Packs/_official/duties/m10s/timeline/jobs/ai.sam/P01_P1.cs", names);
            Assert.Contains("Packs/_official/duties/fru/timeline/jobs/ai.blm/fru.job.json", names);

            Assert.DoesNotContain(names, name => name.StartsWith("Duties/", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(names, name => name.StartsWith("Timelines/", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(names, name => name.StartsWith("TimelineSkills/", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(names, name => name.StartsWith("Packs/_official/shards/", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(names, name => name.StartsWith("Packs/_official/timeline/", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(names, name => name.Contains("_bmr_drafts", StringComparison.OrdinalIgnoreCase)
                || name.Contains("/drafts/", StringComparison.OrdinalIgnoreCase)
                || name.Contains("job-profiles", StringComparison.OrdinalIgnoreCase)
                || name.Contains("/.cache/", StringComparison.OrdinalIgnoreCase)
                || name.Contains(".tmp-", StringComparison.OrdinalIgnoreCase));
        }

        // ── 干净用户根：无源码目录、无旧根；只靠安装目录的 Packs/_official 回读全部角色与试点 ──
        var cleanConfig = Path.Combine(temp.Path, "cleanConfig");
        Directory.CreateDirectory(cleanConfig);
        var layout = RuntimePathLayout.Resolve(extracted, cleanConfig);
        Assert.Equal(Path.Combine(extracted, "Packs"), layout.BundledPacksDirectory);
        Assert.Equal(Path.Combine(cleanConfig, "Packs"), layout.PacksDirectory);
        Assert.Equal(Path.Combine(extracted, "Packs", "_official"), layout.BundledOfficialPackDirectory);
        Assert.Equal(Path.Combine(extracted, "Packs", "_official"), layout.OfficialPackDirectory);
        Assert.Equal(Path.Combine(extracted, "Packs", "_official", "duties"), layout.OfficialDutiesDirectory);
        Assert.Equal(Path.Combine(extracted, "Packs", "_official", "global"), layout.OfficialGlobalDirectory);
        Assert.False(Directory.Exists(Path.Combine(cleanConfig, "Packs")), "clean user root must not need its own Packs");

        Assert.True(ContentPackLocator.TryCreate(layout.PacksDirectory, layout.BundledPacksDirectory, out var resolver));
        Assert.Equal(sourceEntries, resolver.Entries.Count);
        Assert.All(resolver.Entries, entry => Assert.Equal("bundle", entry.RootAlias));
        Assert.Equal(13, resolver.Entries.Count(e => e.Role == ContentPackRoles.EncounterAxis));
        Assert.Equal(428, resolver.Entries.Count(e => e.Role == ContentPackRoles.EncounterScript));
        Assert.Equal(428, resolver.Entries.Count(e => e.Role == ContentPackRoles.Forecast));
        Assert.Equal(76, resolver.Entries.Count(e => e.Role == ContentPackRoles.Flow));
        Assert.Equal(2, resolver.Entries.Count(e => e.Role == ContentPackRoles.FlowScript));
        Assert.Equal(273, resolver.Entries.Count(e => e.Role == ContentPackRoles.JobAxis));
        Assert.Equal(1576, resolver.Entries.Where(e => e.Role == ContentPackRoles.JobAxis).Sum(e => e.Files.Count));
        Assert.Equal(194, resolver.Entries.Count(e => e.Role == ContentPackRoles.OverworldScript));
        Assert.Equal(9, resolver.Entries.Count(e => e.Role == ContentPackRoles.Static));
        Assert.Equal(81, resolver.Entries.Count(e => e.Role == ContentPackRoles.Strategy));
        Assert.Equal(81, resolver.Entries.Count(e => e.Role == ContentPackRoles.Waymark));

        string PackPath(params string[] relativeParts) => Path.Combine([extracted, "Packs", "_official", .. relativeParts]);

        Assert.True(resolver.TryResolveEncounterAxis("m10s", out var m10sAxis));
        Assert.Equal(PackPath("duties", "m10s", "timeline", "encounter.json"), m10sAxis.AbsolutePath);
        Assert.True(resolver.TryResolveEncounterAxis("fru", out var fruAxis));
        Assert.Equal(PackPath("duties", "fru", "timeline", "encounter.json"), fruAxis.AbsolutePath);
        Assert.True(resolver.TryResolveJobAxis("m10s", "ai.sam", out var m10sJob));
        Assert.Equal(PackPath("duties", "m10s", "timeline", "jobs", "ai.sam", "m10s.job.json"), m10sJob.AbsolutePath);
        Assert.True(resolver.TryResolveJobAxis("fru", "ai.blm", out var fruJob));
        Assert.Equal(PackPath("duties", "fru", "timeline", "jobs", "ai.blm", "fru.job.json"), fruJob.AbsolutePath);
        Assert.Equal(21, resolver.Entries.Count(e => e.Role == ContentPackRoles.JobAxis && e.EncounterId == "fru"));

        Assert.True(resolver.TryResolve("m10s", ContentPackRoles.EncounterScript, "main", out var script));
        Assert.NotNull(script.Entry);
        Assert.True(resolver.TryResolveEntryFiles(script.Entry!, out var scriptFiles));
        Assert.NotEmpty(scriptFiles);
        Assert.All(scriptFiles, file => Assert.StartsWith(extracted, Path.GetFullPath(file), StringComparison.OrdinalIgnoreCase));
        Assert.Contains(scriptFiles, file => file.EndsWith("M10sEncounterScript.cs", StringComparison.OrdinalIgnoreCase));

        Assert.True(resolver.TryResolveFlowScript("1062_snowcloak", out var flowScript));
        Assert.Equal(PackPath("duties", "d26snowcloak", "flow-script.cs"), flowScript.AbsolutePath);
        Assert.True(resolver.TryResolve("@global", ContentPackRoles.Static, "duties/manifest", out var manifest));
        Assert.Equal(PackPath("global", "duties", "manifest.json"), manifest.AbsolutePath);
        Assert.True(resolver.TryResolve("@global", ContentPackRoles.Static, "timeline/game-dict", out var gameDict));
        Assert.Equal(PackPath("global", "i18n", "game-dict.json"), gameDict.AbsolutePath);

        Assert.True(ContentPackLocator.TryResolvePackRootFromPack(layout.OfficialPackDirectory, out var resolvedPackRoot));
        Assert.Equal(layout.OfficialPackDirectory, resolvedPackRoot);
        Assert.False(ContentPackLocator.TryCreate(cleanConfig, out _), "clean user root without pack must not resolve by ancestor/source lookup");

        // 内容包轴候选发现与加载：只从包内 duties/<dutyKey>/timeline/jobs 读取，关联 encounter 也在包内。
        var loader = new EncounterTimelineLoader();
        var candidates = loader.FindCandidatesInTimelinesRoots(layout.PacksDirectory, layout.BundledPacksDirectory, 1323u, "ai.sam");
        var candidate = Assert.Single(candidates, c => c.Name == "m10s");
        Assert.Equal(PackPath("duties", "m10s", "timeline", "jobs", "ai.sam", "m10s.job.json"), candidate.FilePath);
        var loaded = loader.LoadWithoutScriptCompilation(
            candidate.FilePath,
            PackageSessionKey.Create("s2-readback"),
            mutationKeys: new HashSet<string>(StringComparer.Ordinal),
            commandNames: new HashSet<string>(["mit.party.feint", "mit.self.tengentsu", "util.anti_kb"], StringComparer.Ordinal),
            hotkeyKeys: new HashSet<string>(StringComparer.Ordinal),
            actionKeys: new HashSet<string>(StringComparer.Ordinal),
            factNames: new HashSet<string>(StringComparer.Ordinal));
        Assert.True(loaded.Outcome == EncounterTimelineLoadOutcome.Loaded, loaded.Diagnostic);
        Assert.NotNull(loaded.EncounterFilePath);
        Assert.StartsWith(extracted, loaded.EncounterFilePath, StringComparison.OrdinalIgnoreCase);
        var phases = loaded.Publication!.Schedule!.PhaseGraph!.Phases.Select(phase => phase.Id).ToArray();
        Assert.Contains("p1", phases);
        Assert.Contains("p4", phases);

        // 权威目录：EncounterHost 只从包内 duties 根加载（无需旧 Duties 目录）。
        using (var host = new EncounterHost(new Configuration(), pathLayout: layout))
        {
            host.EnsureCatalogLoaded();
            Assert.True(host.LoadedDutyCount > 100, $"unexpected catalog count {host.LoadedDutyCount}");
            Assert.True(host.ReloadCatalog().IsSuccess);
        }

        // 任何回读路径都不得依赖源码仓库目录。
        // 注意：FullGate 可能把 TEMP 重定向到仓库内 `.tmp/`，因此不能以仓库根前缀判断；
        // 这里校验不得引用源码内容根（旧根已删除，新根为 data/packs/_official）。
        var sourcePackRoot = Path.Combine(repoRoot, "data", "packs", "_official");
        var sourceTimelineRoot = Path.Combine(repoRoot, "acr", "config", "timelines");
        foreach (var path in new[]
                 {
                     m10sAxis.AbsolutePath!, fruAxis.AbsolutePath!, m10sJob.AbsolutePath!, fruJob.AbsolutePath!,
                     scriptFiles[0], flowScript.AbsolutePath!, manifest.AbsolutePath!, gameDict.AbsolutePath!,
                     candidate.FilePath, loaded.EncounterFilePath!,
                 })
        {
            Assert.StartsWith(extracted, path, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(sourcePackRoot, path, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(sourceTimelineRoot, path, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void ReleasePackageHardFailsOnMissingPackHashMismatchAndLegacyRootMapping()
    {
        var repoRoot = FindRepoRoot();
        using var temp = new ContentPackTestFixtures.TempDirectory("s2packfail");
        var configDir = Path.Combine(temp.Path, "config");
        WriteFakeBuildArtifacts(configDir);

        var packDir = Path.Combine(configDir, "Packs", "_official");
        Directory.CreateDirectory(Path.Combine(packDir, "duties"));
        Directory.CreateDirectory(Path.Combine(packDir, "index"));
        var manifestPath = Path.Combine(packDir, "global", "duties", "manifest.json");
        Directory.CreateDirectory(Path.GetDirectoryName(manifestPath)!);
        File.WriteAllText(manifestPath, "{}", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        var manifestSha = ContentPackPathPolicy.Sha256File(manifestPath);
        ContentPackTestFixtures.WritePackV2(packDir, "_official", "official", "_official",
        [
            ContentPackTestFixtures.StaticEntry("duties/manifest", "global/duties/manifest.json", manifestSha, "manifest"),
        ]);
        Directory.CreateDirectory(Path.Combine(packDir, "index"));

        var outDir = Path.Combine(temp.Path, "out");
        var good = RunPackage(repoRoot, configDir, Path.Combine(outDir, "good.zip"), Path.Combine(outDir, "master.json"));
        Assert.True(good.ExitCode == 0, good.Output);
        Assert.Contains("content-pack readback: 1 entries, 1 files verified", good.Output, StringComparison.OrdinalIgnoreCase);
        using (var archive = ZipFile.OpenRead(Path.Combine(outDir, "good.zip")))
        {
            var names = archive.Entries.Select(entry => entry.FullName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            Assert.Contains("Packs/_official/pack.json", names);
            Assert.Contains("Packs/_official/global/duties/manifest.json", names);
            Assert.DoesNotContain(names, name => name.StartsWith("Duties/", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(names, name => name.StartsWith("Timelines/", StringComparison.OrdinalIgnoreCase));
        }

        // (a) pack 索引缺失：硬失败（非静默跳过）。
        var packIndexPath = Path.Combine(packDir, "pack.json");
        var packBackup = Path.Combine(temp.Path, "pack.backup.json");
        File.Copy(packIndexPath, packBackup, overwrite: true);
        File.Delete(packIndexPath);
        var missingPack = RunPackage(repoRoot, configDir, Path.Combine(outDir, "missing-pack.zip"), Path.Combine(outDir, "missing-master.json"));
        Assert.NotEqual(0, missingPack.ExitCode);
        Assert.Contains("Required build artifact not found", missingPack.Output, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("pack.json", missingPack.Output, StringComparison.OrdinalIgnoreCase);
        File.Copy(packBackup, packIndexPath, overwrite: true);

        // (b) 索引条目哈希与 ZIP 内文件不符：打包回读硬失败并指向条目（Packs/_official/<path>）。
        var doc = JsonNode.Parse(File.ReadAllText(packIndexPath))!.AsObject();
        var entry = doc["static"]!.AsArray()[0]!.AsObject();
        var originalSha = (string)entry["sha256"]!;
        entry["sha256"] = new string('0', 64);
        WritePackJson(packDir, doc);
        var tampered = RunPackage(repoRoot, configDir, Path.Combine(outDir, "tampered.zip"), Path.Combine(outDir, "tampered-master.json"));
        Assert.NotEqual(0, tampered.ExitCode);
        Assert.Contains("content pack entry", tampered.Output, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("@global/static/duties/manifest", tampered.Output, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("sha256 mismatch", tampered.Output, StringComparison.OrdinalIgnoreCase);

        // (c) 旧 root 别名映射已移除：root=duties 的索引必须被拒绝。
        entry["sha256"] = originalSha;
        entry["root"] = "duties";
        entry["path"] = "manifest.json";
        WritePackJson(packDir, doc);
        var legacyMapping = RunPackage(repoRoot, configDir, Path.Combine(outDir, "legacy-root.zip"), Path.Combine(outDir, "legacy-master.json"));
        Assert.NotEqual(0, legacyMapping.ExitCode);
        Assert.Contains("root must be 'bundle'", legacyMapping.Output, StringComparison.OrdinalIgnoreCase);

        // (d) L1 dutyIndex、L1 bucket 与 L2 jobShard 篡改：打包回读全部硬失败。
        var shardPackDir = Path.Combine(temp.Path, "shard-fail-config");
        WriteFakeBuildArtifacts(shardPackDir);
        var shardStage = RunPowerShell(repoRoot, StageScript, "-Configuration", "Release", "-DestinationRoot", shardPackDir);
        Assert.True(shardStage.ExitCode == 0, shardStage.Output);

        var m10sDutyIndexPath = Path.Combine(shardPackDir, "Packs", "_official", "index", "duties", "m10s.index.json");
        var m10sDutyOriginal = File.ReadAllText(m10sDutyIndexPath);
        File.AppendAllText(m10sDutyIndexPath, "\n");
        var dutyIndexTampered = RunPackage(repoRoot, shardPackDir, Path.Combine(outDir, "duty-tampered.zip"), Path.Combine(outDir, "duty-tampered-master.json"));
        Assert.NotEqual(0, dutyIndexTampered.ExitCode);
        Assert.Contains("dutyIndex 'm10s' sha256 mismatch", dutyIndexTampered.Output, StringComparison.OrdinalIgnoreCase);
        File.WriteAllText(m10sDutyIndexPath, m10sDutyOriginal, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        var m10sJobShardPath = Path.Combine(shardPackDir, "Packs", "_official", "index", "timeline", "m10s", "ai.sam.shard.json");
        var m10sJobOriginal = File.ReadAllText(m10sJobShardPath);
        File.AppendAllText(m10sJobShardPath, "\n");
        var jobShardTampered = RunPackage(repoRoot, shardPackDir, Path.Combine(outDir, "job-tampered.zip"), Path.Combine(outDir, "job-tampered-master.json"));
        Assert.NotEqual(0, jobShardTampered.ExitCode);
        Assert.Contains("jobShard 'm10s/ai.sam' sha256 mismatch", jobShardTampered.Output, StringComparison.OrdinalIgnoreCase);
        File.WriteAllText(m10sJobShardPath, m10sJobOriginal, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        var bucketArrPath = Path.Combine(shardPackDir, "Packs", "_official", "index", "duties", "bucket-arr.index.json");
        File.AppendAllText(bucketArrPath, "\n");
        var bucketTampered = RunPackage(repoRoot, shardPackDir, Path.Combine(outDir, "bucket-tampered.zip"), Path.Combine(outDir, "bucket-tampered-master.json"));
        Assert.NotEqual(0, bucketTampered.ExitCode);
        Assert.Contains("dutyBucket 'duties/bucket-arr' sha256 mismatch", bucketTampered.Output, StringComparison.OrdinalIgnoreCase);

        // (e) 旧 Duties/Timelines 必需产物已移除：仅 Packs 的构建输出即可成功打包（好样本已证明），
        //     旧根被硬编码为必需时会再次要求它们；这里验证缺失旧根目录时打包仍然成功。
        Assert.False(Directory.Exists(Path.Combine(configDir, "Duties")), "legacy Duties output dir must not be required by packaging");
        Assert.False(Directory.Exists(Path.Combine(configDir, "Timelines")), "legacy Timelines output dir must not be required by packaging");
    }

    private static void WritePackJson(string packDir, JsonObject document)
    {
        var json = document.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(Path.Combine(packDir, "pack.json"), json + "\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private static (int ExitCode, string Output) StageWithoutRobocopy(
        ContentPackTestFixtures.TempDirectory temp, string source, string config) =>
        RunPowerShell(FindRepoRoot(), StageScript, ["-SourceDir", source, "-DestinationRoot", config],
            pathOverride: Directory.CreateDirectory(Path.Combine(temp.Path, "empty")).FullName);

    private static (int ExitCode, string Output) RunPackage(string repoRoot, string configDir, string outZip, string outPluginMaster) =>
        RunPowerShell(
            repoRoot,
            PackageScript,
            "-OutputDirectory", configDir,
            "-OutZip", outZip,
            "-OutPluginMaster", outPluginMaster,
            "-Version", "1.0.0",
            "-Force");

    private static (int ExitCode, string Output) RunPowerShell(string repoRoot, string scriptRelativePath, params string[] arguments) =>
        RunPowerShell(repoRoot, scriptRelativePath, arguments, pathOverride: null);

    private static (int ExitCode, string Output) RunPowerShell(
        string repoRoot, string scriptRelativePath, string[] arguments, string? pathOverride)
    {
        var shellExecutable = ResolvePowerShellExecutable();
        if (shellExecutable is null)
            Assert.Skip("PowerShell (powershell/pwsh) is not installed on this platform.");

        var startInfo = new ProcessStartInfo
        {
            FileName = shellExecutable,
            WorkingDirectory = repoRoot,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        startInfo.Environment["NO_COLOR"] = "1";
        if (pathOverride is not null)
            startInfo.Environment["PATH"] = pathOverride;
        startInfo.ArgumentList.Add("-NoProfile");
        if (OperatingSystem.IsWindows())
        {
            startInfo.ArgumentList.Add("-ExecutionPolicy");
            startInfo.ArgumentList.Add("Bypass");
        }
        startInfo.ArgumentList.Add("-File");
        startInfo.ArgumentList.Add(Path.Combine(repoRoot, scriptRelativePath.Replace('/', Path.DirectorySeparatorChar)));
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);

        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException($"Failed to start {shellExecutable}.");
        var stdout = process.StandardOutput.ReadToEnd();
        var stderr = process.StandardError.ReadToEnd();
        if (!process.WaitForExit(300_000))
        {
            try { process.Kill(entireProcessTree: true); } catch { /* best effort */ }
            throw new TimeoutException($"PowerShell script timed out: {scriptRelativePath}");
        }
        process.WaitForExit();
        // PowerShell 7 prefixes wrapped diagnostics with a gutter on narrow terminals.
        if (process.ExitCode != 0)
            stderr = Regex.Replace(stderr, @"\r?\n[ \t]+\|[ \t]+", " ");
        return (process.ExitCode, stdout + stderr);
    }

    private static string? ResolvePowerShellExecutable()
    {
        if (OperatingSystem.IsWindows())
            return "powershell";

        var pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(pathEnv))
            return null;

        foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(dir, "pwsh");
            if (File.Exists(candidate))
                return candidate;
        }

        return null;
    }

    private static void WriteFakeBuildArtifacts(string configurationDir)
    {
        var plugin = Path.Combine(configurationDir, "AEAssist4");
        Directory.CreateDirectory(Path.Combine(plugin, "images"));
        File.WriteAllText(Path.Combine(plugin, "AEAssist4.dll"), "stub");
        File.WriteAllText(Path.Combine(plugin, "AEAssist4.ContentPacks.dll"), "stub");
        File.WriteAllText(Path.Combine(plugin, "AEAssist4.deps.json"), "{}");
        File.WriteAllText(Path.Combine(plugin, "AEAssist4.json"), """{"InternalName":"AEAssist4","AssemblyVersion":"1.0.0","Name":"AEAssist4"}""");
        File.WriteAllText(Path.Combine(plugin, "pack-combat-logs.bat"), "rem");
        File.WriteAllBytes(Path.Combine(plugin, "images", "icon.png"), [1, 2, 3, 4]);
        var acr = Path.Combine(configurationDir, "ACR", "TestAcr");
        Directory.CreateDirectory(acr);
        File.WriteAllText(Path.Combine(acr, "TestAcr.dll"), "stub");
        File.WriteAllText(Path.Combine(acr, "AEAssist4.ContentPacks.dll"), "stale");
    }

    private static int ReadStaticEntryCount(string packIndexPath)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(packIndexPath));
        return document.RootElement.GetProperty("static").GetArrayLength();
    }

    private static int ReadDutyIndexCount(string packIndexPath)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(packIndexPath));
        return document.RootElement.TryGetProperty("dutyIndexes", out var items) ? items.GetArrayLength() : 0;
    }

    private static int ReadBucketCount(string packIndexPath)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(packIndexPath));
        return document.RootElement.TryGetProperty("dutyBuckets", out var items) ? items.GetArrayLength() : 0;
    }

    private static int ReadPackEntryCount(string packIndexPath)
    {
        var packDir = Path.GetDirectoryName(packIndexPath)!;
        using var document = JsonDocument.Parse(File.ReadAllText(packIndexPath));
        var count = document.RootElement.GetProperty("static").GetArrayLength();
        if (document.RootElement.TryGetProperty("dutyIndexes", out var dutyIndexes) && dutyIndexes.ValueKind == JsonValueKind.Array)
        {
            foreach (var dutyDesc in dutyIndexes.EnumerateArray())
            {
                var relPath = dutyDesc.GetProperty("path").GetString()!;
                var declaredSha = dutyDesc.GetProperty("sha256").GetString()!;
                var declaredCount = dutyDesc.GetProperty("entryCount").GetInt32();
                var declaredJobShards = dutyDesc.GetProperty("jobShardCount").GetInt32();
                var dutyPath = Path.Combine(packDir, relPath.Replace('/', Path.DirectorySeparatorChar));
                Assert.True(File.Exists(dutyPath), $"dutyIndex missing: {dutyPath}");
                Assert.Equal(declaredSha, ContentPackPathPolicy.Sha256File(dutyPath));
                using var dutyDoc = JsonDocument.Parse(File.ReadAllText(dutyPath));
                var actualCount = dutyDoc.RootElement.GetProperty("entries").GetArrayLength();
                Assert.Equal(declaredCount, actualCount);
                count += actualCount;

                var jobShards = dutyDoc.RootElement.GetProperty("jobShards");
                Assert.Equal(declaredJobShards, jobShards.GetArrayLength());
                foreach (var jobDesc in jobShards.EnumerateArray())
                {
                    var jsRel = jobDesc.GetProperty("path").GetString()!;
                    var jsSha = jobDesc.GetProperty("sha256").GetString()!;
                    var jsCount = jobDesc.GetProperty("entryCount").GetInt32();
                    var jsPath = Path.Combine(packDir, jsRel.Replace('/', Path.DirectorySeparatorChar));
                    Assert.True(File.Exists(jsPath), $"jobShard missing: {jsPath}");
                    Assert.Equal(jsSha, ContentPackPathPolicy.Sha256File(jsPath));
                    using var jsDoc = JsonDocument.Parse(File.ReadAllText(jsPath));
                    var actualJsCount = jsDoc.RootElement.GetProperty("entries").GetArrayLength();
                    Assert.Equal(jsCount, actualJsCount);
                    count += actualJsCount;
                }
            }
        }

        if (document.RootElement.TryGetProperty("dutyBuckets", out var buckets) && buckets.ValueKind == JsonValueKind.Array)
        {
            foreach (var bucketDesc in buckets.EnumerateArray())
            {
                var relPath = bucketDesc.GetProperty("path").GetString()!;
                var declaredSha = bucketDesc.GetProperty("sha256").GetString()!;
                var declaredCount = bucketDesc.GetProperty("entryCount").GetInt32();
                var bucketPath = Path.Combine(packDir, relPath.Replace('/', Path.DirectorySeparatorChar));
                Assert.True(File.Exists(bucketPath), $"dutyBucket missing: {bucketPath}");
                Assert.Equal(declaredSha, ContentPackPathPolicy.Sha256File(bucketPath));
                using var bucketDoc = JsonDocument.Parse(File.ReadAllText(bucketPath));
                var actualCount = bucketDoc.RootElement.GetProperty("entries").GetArrayLength();
                Assert.Equal(declaredCount, actualCount);
                count += actualCount;
            }
        }

        return count;
    }

    private static IReadOnlyList<string> ReadPackRoots(string packIndexPath)
    {
        var packDir = Path.GetDirectoryName(packIndexPath)!;
        var roots = new List<string>();
        using var document = JsonDocument.Parse(File.ReadAllText(packIndexPath));
        foreach (var entry in document.RootElement.GetProperty("static").EnumerateArray())
            roots.Add(entry.TryGetProperty("root", out var root) ? root.GetString() ?? string.Empty : string.Empty);

        if (document.RootElement.TryGetProperty("dutyIndexes", out var dutyIndexes) && dutyIndexes.ValueKind == JsonValueKind.Array)
        {
            foreach (var dutyDesc in dutyIndexes.EnumerateArray())
            {
                var dutyPath = Path.Combine(packDir, dutyDesc.GetProperty("path").GetString()!.Replace('/', Path.DirectorySeparatorChar));
                using var dutyDoc = JsonDocument.Parse(File.ReadAllText(dutyPath));
                foreach (var entry in dutyDoc.RootElement.GetProperty("entries").EnumerateArray())
                    roots.Add(entry.TryGetProperty("root", out var root) ? root.GetString() ?? string.Empty : string.Empty);
                foreach (var jobDesc in dutyDoc.RootElement.GetProperty("jobShards").EnumerateArray())
                {
                    var jsPath = Path.Combine(packDir, jobDesc.GetProperty("path").GetString()!.Replace('/', Path.DirectorySeparatorChar));
                    using var jsDoc = JsonDocument.Parse(File.ReadAllText(jsPath));
                    foreach (var entry in jsDoc.RootElement.GetProperty("entries").EnumerateArray())
                        roots.Add(entry.TryGetProperty("root", out var root) ? root.GetString() ?? string.Empty : string.Empty);
                }
            }
        }

        if (document.RootElement.TryGetProperty("dutyBuckets", out var buckets) && buckets.ValueKind == JsonValueKind.Array)
        {
            foreach (var bucketDesc in buckets.EnumerateArray())
            {
                var bucketPath = Path.Combine(packDir, bucketDesc.GetProperty("path").GetString()!.Replace('/', Path.DirectorySeparatorChar));
                using var bucketDoc = JsonDocument.Parse(File.ReadAllText(bucketPath));
                foreach (var entry in bucketDoc.RootElement.GetProperty("entries").EnumerateArray())
                    roots.Add(entry.TryGetProperty("root", out var root) ? root.GetString() ?? string.Empty : string.Empty);
            }
        }

        return roots;
    }

    private static string FindRepoRoot()
    {
        var cursor = new DirectoryInfo(AppContext.BaseDirectory);
        while (cursor is not null)
        {
            if (File.Exists(Path.Combine(cursor.FullName, "tools", "stage-dev-timelines.ps1"))
                && File.Exists(Path.Combine(cursor.FullName, "data", "packs", "_official", "pack.json")))
            {
                return cursor.FullName;
            }
            cursor = cursor.Parent;
        }
        throw new DirectoryNotFoundException("Repository root (with data/packs/_official/pack.json) not found above test output directory.");
    }
}
