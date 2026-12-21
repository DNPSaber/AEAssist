using AEAssist4.ReleaseTool.Core;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.ReleaseTool;

// 独立可选内容包（timelines / timeline-skills）发布：清单构建、版本推导、主清单剥离与索引序列化。
public sealed class ReleaseModulePublishingTests
{
    [Fact]
    public void BuildModuleForTimelinesCollectsOfficialBaselineOnly()
    {
        using var temp = new TemporaryDirectory();
        var baselineDir = Path.Combine(temp.Path, "timelines");
        Directory.CreateDirectory(Path.Combine(baselineDir, "encounters", "savage"));
        Directory.CreateDirectory(Path.Combine(baselineDir, "i18n"));
        Directory.CreateDirectory(Path.Combine(baselineDir, "jobs", "savage", "ai.bard"));
        File.WriteAllText(Path.Combine(baselineDir, "timeline-repo.json"), "{}");
        File.WriteAllText(Path.Combine(baselineDir, "encounters", "savage", "m9s.encounter.json"), "{}");
        File.WriteAllText(Path.Combine(baselineDir, "i18n", "game-dict.json"), "{}");
        File.WriteAllText(Path.Combine(baselineDir, "jobs", "savage", "ai.bard", "m9s.job.json"), "{}");
        File.WriteAllText(Path.Combine(baselineDir, "ignored-note.txt"), "ignore-me");

        var result = ReleaseManifestBuilder.BuildModule(
            new ReleaseModuleBuildOptions
            {
                ModuleId = ReleaseModuleCatalog.TimelinesId,
                SourceDirectory = baselineDir,
                ReleaseVersion = "1.0.8",
            },
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("timelines", result.ModuleId);
        Assert.Equal("1.0.8", result.Manifest.ReleaseVersion);
        Assert.Null(result.Manifest.Loader);
        Assert.Equal(
            [
                "Timelines/_baseline/encounters/savage/m9s.encounter.json",
                "Timelines/_baseline/i18n/game-dict.json",
                "Timelines/_baseline/jobs/savage/ai.bard/m9s.job.json",
                "Timelines/_baseline/timeline-repo.json",
            ],
            result.Manifest.Files.Select(static f => f.Path));
        Assert.All(result.Manifest.Files, static f => Assert.Equal("timelines", f.Module));
        var opt = Assert.Single(result.Manifest.OptionalModules);
        Assert.Equal("timelines", opt.Id);
        Assert.True(opt.DefaultSelected);
        Assert.Equal(4, opt.FileCount);
    }

    [Fact]
    public void BuildModuleForTimelinesRejectsMissingManifestOrEmptyEncounters()
    {
        using var temp = new TemporaryDirectory();
        var dir = Path.Combine(temp.Path, "timelines");
        Directory.CreateDirectory(Path.Combine(dir, "encounters"));

        Assert.Throws<FileNotFoundException>(() => ReleaseManifestBuilder.BuildModule(
            new ReleaseModuleBuildOptions
            {
                ModuleId = ReleaseModuleCatalog.TimelinesId,
                SourceDirectory = dir,
                ReleaseVersion = "1.0.8",
            },
            cancellationToken: TestContext.Current.CancellationToken));

        File.WriteAllText(Path.Combine(dir, "timeline-repo.json"), "{}");
        Assert.Throws<InvalidDataException>(() => ReleaseManifestBuilder.BuildModule(
            new ReleaseModuleBuildOptions
            {
                ModuleId = ReleaseModuleCatalog.TimelinesId,
                SourceDirectory = dir,
                ReleaseVersion = "1.0.8",
            },
            cancellationToken: TestContext.Current.CancellationToken));

        Directory.CreateDirectory(Path.Combine(dir, "encounters", "savage"));
        File.WriteAllText(Path.Combine(dir, "encounters", "savage", "m9s.encounter.json"), "{}");
        Assert.Throws<FileNotFoundException>(() => ReleaseManifestBuilder.BuildModule(
            new ReleaseModuleBuildOptions
            {
                ModuleId = ReleaseModuleCatalog.TimelinesId,
                SourceDirectory = dir,
                ReleaseVersion = "1.0.8",
            },
            cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public void BuildModuleForTimelineSkillsFiltersLogsXmlAndOptionalPdb()
    {
        using var temp = new TemporaryDirectory();
        var skillsDir = Path.Combine(temp.Path, "TimelineSkills");
        Directory.CreateDirectory(Path.Combine(skillsDir, "cli", "Log"));
        File.WriteAllText(Path.Combine(skillsDir, "open-studio.bat"), "@echo off");
        File.WriteAllText(Path.Combine(skillsDir, "cli", "AEAssist4.Timeline.Validator.dll"), "dll");
        File.WriteAllText(Path.Combine(skillsDir, "cli", "AEAssist4.Timeline.Validator.xml"), "xml");
        File.WriteAllText(Path.Combine(skillsDir, "cli", "AEAssist4.Timeline.Validator.pdb"), "pdb");
        File.WriteAllText(Path.Combine(skillsDir, "cli", "runtime.log"), "log");
        File.WriteAllText(Path.Combine(skillsDir, "cli", "Log", "inner.txt"), "log");

        var withoutPdb = ReleaseManifestBuilder.BuildModule(
            new ReleaseModuleBuildOptions
            {
                ModuleId = ReleaseModuleCatalog.TimelineSkillsId,
                SourceDirectory = skillsDir,
                ReleaseVersion = "1.0.8",
                IncludePdb = false,
            },
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(
            [
                "TimelineSkills/cli/AEAssist4.Timeline.Validator.dll",
                "TimelineSkills/open-studio.bat",
            ],
            withoutPdb.Manifest.Files.Select(static f => f.Path));

        var withPdb = ReleaseManifestBuilder.BuildModule(
            new ReleaseModuleBuildOptions
            {
                ModuleId = ReleaseModuleCatalog.TimelineSkillsId,
                SourceDirectory = skillsDir,
                ReleaseVersion = "1.0.8",
                IncludePdb = true,
            },
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Contains(withPdb.Manifest.Files, static f => f.Path == "TimelineSkills/cli/AEAssist4.Timeline.Validator.pdb");
    }

    [Fact]
    public void BuildExcludesOptionalModulesWhenRequested()
    {
        using var temp = new TemporaryDirectory();
        var oss = ReleaseManifestBuilderTests.CreateOss(
            temp.Path,
            ("Core/AEAssist4.dll", "core"),
            ("Timelines/_baseline/timeline-repo.json", "repo"),
            ("TimelineSkills/open-studio.bat", "bat"));
        var manifestPath = Path.Combine(oss, "manifest.json");
        var ossManifest = ReleaseManifestJson.Read(manifestPath);
        ossManifest.OptionalModules =
        [
            new ReleaseOptionalModule
            {
                Id = "timelines",
                DisplayKey = "updater.optional.timelines",
                DefaultSelected = true,
                FileCount = 1,
                SizeBytes = 4,
            },
            new ReleaseOptionalModule
            {
                Id = "timeline-skills",
                DisplayKey = "updater.optional.timelineSkills",
                DefaultSelected = false,
                FileCount = 1,
                SizeBytes = 3,
            },
        ];
        ReleaseManifestJson.Write(manifestPath, ossManifest);

        var acr = Path.Combine(temp.Path, "ACR");
        ReleaseManifestBuilderTests.WriteAcrPackage(acr, "BardAI", ("BardAI.dll", "bard"));

        var result = ReleaseManifestBuilder.Build(
            new ReleaseBuildOptions
            {
                OssDirectory = oss,
                AcrDirectory = acr,
                ReleaseVersion = "1.0.8",
                ExcludeOptionalModules = true,
            },
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(["ACR/BardAI/BardAI.dll", "Core/AEAssist4.dll"], result.Manifest.Files.Select(static f => f.Path));
        Assert.Empty(result.Manifest.OptionalModules);
    }

    [Fact]
    public void VersionIndexRoundTripsModulesAndOmitsEmptyModules()
    {
        var index = new ReleaseVersionIndex();
        index.Upsert(new ReleaseVersionEntry { Version = "1.0.7", ReleaseId = "core1" });
        Assert.DoesNotContain("\"modules\"", index.Serialize(), StringComparison.Ordinal);

        index.UpsertModule("timelines", new ReleaseModuleIndexEntry
        {
            Version = "1.0.8",
            ReleaseId = "tl1",
            DisplayKey = "updater.optional.timelines",
            DefaultSelected = true,
            FileCount = 10,
            SizeBytes = 2048,
        });

        var parsed = ReleaseVersionIndex.ReadFromJson(index.Serialize());
        Assert.True(parsed.TryGetModule("timelines", out var entry));
        Assert.NotNull(entry);
        Assert.Equal("1.0.8", entry.Version);
        Assert.Equal("tl1", entry.ReleaseId);
        Assert.True(entry.DefaultSelected);
    }

    [Fact]
    public void ModuleVersioningResolvesInitialNoOpBumpForceAndExplicit()
    {
        var index = new ReleaseVersionIndex();
        index.Upsert(new ReleaseVersionEntry { Version = "1.0.7", ReleaseId = "core7" });

        // 首次独立发布从 latest Core 的下一 patch 起跳，让旧版可选包用户能正常收到更新提示。
        var firstStandalone = ReleaseModuleVersioning.ResolveNextVersion(index, "timelines", "tl-a");
        Assert.False(firstStandalone.IsNoOp);
        Assert.Equal("1.0.8", firstStandalone.Version.ToString());

        // 全量发布首次登记可沿用当前主版本号。
        var firstFull = ReleaseModuleVersioning.ResolveNextVersion(
            index,
            "timelines",
            "tl-a",
            preferredInitialVersion: "1.0.7");
        Assert.Equal("1.0.7", firstFull.Version.ToString());

        index.UpsertModule("timelines", new ReleaseModuleIndexEntry
        {
            Version = "1.0.8",
            ReleaseId = "tl-a",
            DisplayKey = "updater.optional.timelines",
            DefaultSelected = true,
            FileCount = 1,
            SizeBytes = 10,
        });

        var unchanged = ReleaseModuleVersioning.ResolveNextVersion(index, "timelines", "tl-a");
        Assert.True(unchanged.IsNoOp);
        Assert.Equal("1.0.8", unchanged.Version.ToString());

        var forced = ReleaseModuleVersioning.ResolveNextVersion(index, "timelines", "tl-a", force: true);
        Assert.False(forced.IsNoOp);
        Assert.Equal("1.0.9", forced.Version.ToString());

        var changed = ReleaseModuleVersioning.ResolveNextVersion(index, "timelines", "tl-b");
        Assert.False(changed.IsNoOp);
        Assert.Equal("1.0.9", changed.Version.ToString());

        var explicitVer = ReleaseModuleVersioning.ResolveNextVersion(index, "timelines", "tl-b", explicitVersion: "2.0.0");
        Assert.False(explicitVer.IsNoOp);
        Assert.Equal("2.0.0", explicitVer.Version.ToString());
    }

    [Fact]
    public void ReleaseObjectKeysFormatsModulePaths()
    {
        Assert.Equal("AEAssist4/Release/modules/timelines/", ReleaseObjectKeys.ModuleRootPrefix("AEAssist4/Release", "timelines"));
        Assert.Equal(
            "AEAssist4/Release/modules/timelines/1.0.8/manifest.json",
            ReleaseObjectKeys.ModuleManifestKey("AEAssist4/Release", "timelines", "1.0.8"));
        Assert.Equal(
            "AEAssist4/Release/modules/timelines/1.0.8/Timelines/_baseline/timeline-repo.json",
            ReleaseObjectKeys.ModuleFileKey("AEAssist4/Release", "timelines", "1.0.8", "Timelines/_baseline/timeline-repo.json"));
    }
}
