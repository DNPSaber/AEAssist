using System.Text.Json;
using System.Text.Json.Nodes;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.ContentPacks;
using AEAssist4.DutyFlow;
using AEAssist4.Framework;
using AEAssist4.Scripting;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Content;

/// <summary>
/// B7 安全回归套件（Pack v2 适配）：
/// 验证伪造 <c>_official</c> 拒绝、<c>ListInstalledPacks</c> 跳过 <c>_official</c>、
/// 符号链接逃逸拒绝、未授权 <c>Packs/local/duties/flow-scripts/</c> C# 自动加载阻断、
/// 非官方包 <c>jobAxis</c> 与折叠脚本 <c>jobAxisScripts</c> 独立授权隔离、
/// 未授权内容包零编译/零缓存/零执行、跨副本同名脚本拒绝，以及时间轴脚本沙箱拒绝危险 API。
/// </summary>
[Collection(ContentPackLocatorCollection.Name)]
public sealed class ContentPackSecurityTests
{
    private const ulong CharA = 0x1111_2222_3333_4444UL;

    [Fact]
    public void OfficialPackSpoofInUserPacksDirectoryIsRejectedAndSkipped()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("sec-spoof");
        var installDir = Path.Combine(temp.Path, "installedPlugins", "AEAssist4", "1.0.0.0");
        var configDir = Path.Combine(temp.Path, "pluginConfigs", "AEAssist4");
        Directory.CreateDirectory(installDir);
        Directory.CreateDirectory(configDir);

        var spoofedOfficial = Path.Combine(configDir, "Packs", "_official");
        Directory.CreateDirectory(Path.Combine(spoofedOfficial, "duties"));
        var sha = ContentPackTestFixtures.WriteFile(
            Path.Combine(spoofedOfficial, "duties"),
            "m10s/strategies.json",
            "{\"spoofed\":true}");
        ContentPackTestFixtures.WritePackV2(
            spoofedOfficial,
            "_official",
            "official",
            "_official",
            [
                ContentPackTestFixtures.Entry("m10s", ContentPackRoles.Strategy, "default", "bundle", "duties/m10s/strategies.json", sha, e => e["strategyId"] = "default"),
            ],
            "1.0.0",
            forceDutyIndex: true);

        var layout = RuntimePathLayout.Resolve(installDir, configDir);
        Assert.Null(OfficialPackTrustAnchor.ResolveTrustedOfficialPackDirectory(layout));
        Assert.False(OfficialPackTrustAnchor.IsTrustedOfficialPackDirectory(layout, spoofedOfficial));

        using var lifecycle = new ContentPackLifecycleService(layout.PacksDirectory, spoofedOfficial);
        Assert.Null(lifecycle.TrustedOfficialPackDirectory);
        Assert.Empty(lifecycle.ListInstalledPacks());
        Assert.False(lifecycle.IsRoleAuthorized("_official", ContentPackRoles.Strategy, CharA));

        // 自报 origin="official" 的普通 packId 也必须被拒绝安装。
        var fakeOriginSource = Path.Combine(temp.Path, "fake-origin-src");
        Directory.CreateDirectory(Path.Combine(fakeOriginSource, "duties"));
        var fakeSha = ContentPackTestFixtures.WriteFile(Path.Combine(fakeOriginSource, "duties"), "m10s/strategies.json", "{\"fake\":true}");
        ContentPackTestFixtures.WritePackV2(
            fakeOriginSource,
            "evil-pack",
            "official",
            "evil-pack",
            [
                ContentPackTestFixtures.Entry("m10s", ContentPackRoles.Strategy, "default", "bundle", "duties/m10s/strategies.json", fakeSha, e => e["strategyId"] = "default"),
            ],
            "1.0.0",
            forceDutyIndex: true);
        var install = lifecycle.InstallPack(fakeOriginSource);
        Assert.False(install.Succeeded);
        Assert.Contains("official", install.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SymlinkInSourcePackIsRejectedDuringStaging()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("sec-symlink");
        var packsRoot = Path.Combine(temp.Path, "packs");
        var sourceDir = Path.Combine(temp.Path, "src-link");
        var dutiesDir = Path.Combine(sourceDir, "duties", "m10s");
        Directory.CreateDirectory(dutiesDir);

        var outsideFile = Path.Combine(temp.Path, "secret.txt");
        File.WriteAllText(outsideFile, "{\"secret\":true}");

        var linkPath = Path.Combine(dutiesDir, "strategies.json");
        try
        {
            File.CreateSymbolicLink(linkPath, outsideFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return;
        }

        var sha = ContentPackPathPolicy.Sha256File(outsideFile);
        ContentPackTestFixtures.WritePackV2(
            sourceDir,
            "link-pack",
            "managed",
            "link-pack",
            [
                ContentPackTestFixtures.Entry("m10s", ContentPackRoles.Strategy, "default", "bundle", "duties/m10s/strategies.json", sha, e => e["strategyId"] = "default"),
            ],
            "1.0.0",
            forceDutyIndex: true);

        using var lifecycle = new ContentPackLifecycleService(packsRoot);
        var result = lifecycle.InstallPack(sourceDir);
        Assert.False(result.Succeeded);
    }

    [Fact]
    public void UnauthorizedLocalDutiesFlowScriptsAreBlocked()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("sec-local-flow");
        var installDir = Path.Combine(temp.Path, "installedPlugins", "AEAssist4", "1.0.0.0");
        var configDir = Path.Combine(temp.Path, "pluginConfigs", "AEAssist4");
        Directory.CreateDirectory(installDir);
        var localFlowScriptsDir = Path.Combine(configDir, "Packs", "local", "duties", "flow-scripts");
        Directory.CreateDirectory(localFlowScriptsDir);

        File.WriteAllText(
            Path.Combine(localFlowScriptsDir, "unauthorized_local.cs"),
            "public sealed class EvilFlow : IDutyFlowScript { public DutyFlowScriptResult ExecuteStep(string s, DutyFlowScriptContext c) => DutyFlowScriptResult.Succeeded; }");

        var layout = RuntimePathLayout.Resolve(installDir, configDir);
        var config = new Configuration();
        using var scriptHost = new DutyFlowScriptHost(config, layout);
        Assert.False(scriptHost.TryResolve("unauthorized_local", out var script, out var error));
        Assert.Null(script);
        Assert.Contains("not found", error, StringComparison.OrdinalIgnoreCase);
        Assert.False(Directory.Exists(Path.Combine(localFlowScriptsDir, ".cache")));
    }

    [Fact]
    public void UnauthorizedPackWithFoldedJobAxisScriptsProducesZeroCompilesAndZeroCacheFiles()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("sec-zero-exec");
        var packsRoot = Path.Combine(temp.Path, "packs");
        var sourceDir = BuildManagedJobAxisPack(temp, "unauth-script-pack", "unauth-pack", out _, out _);

        using var lifecycle = new ContentPackLifecycleService(packsRoot);
        var install = lifecycle.InstallPack(sourceDir);
        Assert.True(install.Succeeded, install.Error);
        using var runtime = new ContentPackRuntimeService(lifecycle);
        var loader = new EncounterTimelineLoader(pluginInterface: null, pathLayout: null, contentPackRuntime: runtime);

        var candidates = loader.FindCandidatesInTimelinesRoots(string.Empty, null, 1122, "ai.sam");
        Assert.Empty(candidates);
        Assert.False(Directory.Exists(Path.Combine(packsRoot, ".cache")));
    }

    [Fact]
    public void JobAxisAuthorizationDoesNotImplicitlyAuthorizeFoldedJobAxisScripts()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("sec-jobaxis-scope");
        var packsRoot = Path.Combine(temp.Path, "packs");
        var sourceDir = BuildManagedJobAxisPack(temp, "scoped-pack-src", "scoped-pack", out _, out _);

        var world = new SimulatedCombatWorld();
        var client = new MockClientState(world);
        var player = new MockPlayerState(world) { ContentId = CharA };
        using var identity = new CharacterIdentityService(client, player);
        using var lifecycle = new ContentPackLifecycleService(packsRoot);
        var install = lifecycle.InstallPack(sourceDir);
        Assert.True(install.Succeeded, install.Error);
        using var runtime = new ContentPackRuntimeService(lifecycle, identity);
        var loader = new EncounterTimelineLoader(pluginInterface: null, pathLayout: null, contentPackRuntime: runtime);

        // 仅授权 encounterAxis + jobAxis，未授权 jobAxisScripts：轴 JSON 可列出，但 C# 脚本编译必须被拒绝。
        Assert.NotNull(lifecycle.AuthorizePack("scoped-pack", [ContentPackRoles.EncounterAxis, ContentPackRoles.JobAxis], CharA));
        var candidates = loader.FindCandidatesInTimelinesRoots(string.Empty, null, 1122, "ai.sam");
        var cand = Assert.Single(candidates);
        var denied = loader.Load(
            cand.FilePath,
            AEAssist4.CombatRoutine.PackageSessionKey.Create("test.pkg"),
            new HashSet<string>(),
            new HashSet<string>(),
            new HashSet<string>(),
            new HashSet<string>(),
            new HashSet<string>(),
            commandSpecs: null);
        Assert.Equal(EncounterTimelineLoadOutcome.InvalidReference, denied.Outcome);
        Assert.Contains(ContentPackAuthorizationScopes.JobAxisScripts, denied.Diagnostic, StringComparison.Ordinal);

        // 显式追加 jobAxisScripts 后放行加载。
        Assert.NotNull(lifecycle.AuthorizePack(
            "scoped-pack",
            [ContentPackRoles.EncounterAxis, ContentPackRoles.JobAxis, ContentPackAuthorizationScopes.JobAxisScripts],
            CharA));
        var allowed = loader.Load(
            cand.FilePath,
            AEAssist4.CombatRoutine.PackageSessionKey.Create("test.pkg"),
            new HashSet<string>(),
            new HashSet<string>(),
            new HashSet<string>(),
            new HashSet<string>(),
            new HashSet<string>(),
            commandSpecs: null);
        Assert.Equal(EncounterTimelineLoadOutcome.Loaded, allowed.Outcome);
        allowed.CompiledScript?.Dispose();
    }

    [Fact]
    public void TimelineScriptCompilerRejectsUnsafeAndSystemIoWithSecurityCodes()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("sec-tl-sandbox");
        var cacheDir = Path.Combine(temp.Path, ".cache");
        const string badCode = """
            using System.IO;
            using AEAssist4.CombatRoutine.Contracts;
            public sealed class Bad : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan p) { p.Phases("*"); p.OnPhaseEnter("*").Run(H); }
                private static void H(in CombatFrame f, ITimelineJobContext c) { _ = File.Exists("x"); }
            }
            """;
        var src = new TimelineScriptSource("Bad.cs", Path.Combine(temp.Path, "Bad.cs"), badCode);
        var result = TimelineScriptCompiler.CompileOrLoadFromCache([src], cacheDir, cancellationToken: TestContext.Current.CancellationToken);
        Assert.False(result.Success);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptSafetyScanner.CodeForbiddenSymbol);
        Assert.False(Directory.Exists(cacheDir));
    }

    [Fact]
    public void NonOfficialJobAxisCannotCrossMatchSameNamedScriptFromDifferentDuty()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("sec-no-cross-duty-script");
        var packsRoot = Path.Combine(temp.Path, "packs");
        using var lifecycle = new ContentPackLifecycleService(packsRoot);

        // 1. Pack v2 安装门禁：jobAxis.files[] 引用其他副本目录下的 P01.cs 必须被 FILES_INVALID 拒绝。
        var srcDir = BuildManagedJobAxisPack(temp, "cross-src", "cross-pack", out _, out _, crossDutyScriptInFilesManifest: true);
        var install = lifecycle.InstallPack(srcDir);
        Assert.False(install.Succeeded);
        Assert.Contains("FILES_INVALID", install.Error, StringComparison.Ordinal);

        // 2. 运行时加载器门禁：即使通过临时回放覆写在 other 副本登记同名 EncounterScript，m10s 也不得跨副本命中。
        const string encJson = """
            {
              "schemaVersion": 4,
              "kind": "encounter",
              "id": "m10s",
              "territoryId": 1122,
              "schedule": { "lengthMs": 60000 },
              "scripts": ["scripts/common.cs"]
            }
            """;
        const string otherScript = "using AEAssist4.CombatRoutine.Contracts; public sealed class OtherEnc : ITimelineEncounterScript { public void Configure(ITimelineEncounterPlan p) { p.Phases(\"*\"); } }";
        Assert.True(lifecycle.SetTemporaryReplayOverride("other", ContentPackRoles.EncounterScript, "common", "bundle", "duties/other/timeline/scripts/common.cs", otherScript));
        Assert.True(lifecycle.SetTemporaryReplayOverride("m10s", ContentPackRoles.EncounterAxis, "m10s", "bundle", "duties/m10s/timeline/encounter.json", encJson));

        var world = new SimulatedCombatWorld();
        var client = new MockClientState(world);
        var player = new MockPlayerState(world) { ContentId = CharA };
        using var identity = new CharacterIdentityService(client, player);
        using var runtime = new ContentPackRuntimeService(lifecycle, identity);
        var loader = new EncounterTimelineLoader(pluginInterface: null, pathLayout: null, contentPackRuntime: runtime);

        var candidates = loader.FindCandidatesInTimelinesRoots(string.Empty, null, 1122, "ai.sam");
        var cand = Assert.Single(candidates);
        var loadResult = loader.Load(
            cand.FilePath,
            AEAssist4.CombatRoutine.PackageSessionKey.Create("test.pkg"),
            new HashSet<string>(),
            new HashSet<string>(),
            new HashSet<string>(),
            new HashSet<string>(),
            new HashSet<string>(),
            commandSpecs: null);
        Assert.Equal(EncounterTimelineLoadOutcome.InvalidReference, loadResult.Outcome);
        Assert.Contains("not staged", loadResult.Diagnostic, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("null")]
    public void JobAxisRootMustBeAnObjectEvenWhenHashesMatch(string json)
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("invalid-job-axis-root");
        var source = BuildManagedJobAxisPack(temp, "invalid-job", "test-pack", out _, out _, jobOverride: json);
        var result = ContentPackValidator.ValidateForDistribution(source, new ContentPackRoots(source));
        Assert.Contains(result.Issues, i => i.Code == "ENTRY_INVALID" && i.Role == ContentPackRoles.JobAxis);
    }

    private static string BuildManagedJobAxisPack(
        ContentPackTestFixtures.TempDirectory temp,
        string dirName,
        string packId,
        out string encHash,
        out string scriptFullPath,
        bool crossDutyScriptInFilesManifest = false,
        string? jobOverride = null)
    {
        var sourceDir = Path.Combine(temp.Path, dirName);
        const string encJson = """
            {
              "schemaVersion": 4,
              "kind": "encounter",
              "id": "m10s",
              "territoryId": 1122,
              "schedule": { "lengthMs": 60000 }
            }
            """;
        using (var encDoc = JsonDocument.Parse(encJson))
        {
            encHash = TimelineScheduleHash.Of(
                TimelineScheduleReader.Read(encDoc.RootElement.GetProperty("schedule"), "m10s"));
        }

        const string scriptCode = """
            using AEAssist4.CombatRoutine.Contracts;
            public sealed class ScopedScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan) { plan.Phases("*"); }
            }
            """;
        const string encRel = "duties/m10s/timeline/encounter.json";
        const string jobRel = "duties/m10s/timeline/jobs/ai.sam/m10s.job.json";
        const string scriptRel = "duties/m10s/timeline/jobs/ai.sam/P01.cs";

        var encSha = ContentPackTestFixtures.WriteFile(sourceDir, encRel, encJson);
        var scriptSha = ContentPackTestFixtures.WriteFile(sourceDir, scriptRel, scriptCode);
        scriptFullPath = Path.Combine(sourceDir, scriptRel.Replace('/', Path.DirectorySeparatorChar));

        var jobJson = jobOverride ?? $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "id": "sam-m10s",
              "territoryId": 1122,
              "acrId": "ai.sam",
              "encounterId": "m10s",
              "encounterHash": "{{encHash}}",
              "scripts": ["P01.cs"]
            }
            """;
        var jobSha = ContentPackTestFixtures.WriteFile(sourceDir, jobRel, jobJson);

        var filesArray = new JsonArray();
        if (crossDutyScriptInFilesManifest)
        {
            const string otherScriptRel = "duties/other/timeline/jobs/ai.sam/P01.cs";
            var otherSha = ContentPackTestFixtures.WriteFile(sourceDir, otherScriptRel, scriptCode);
            filesArray.Add(new JsonObject
            {
                ["path"] = otherScriptRel,
                ["sha256"] = otherSha,
            });
        }
        else
        {
            filesArray.Add(new JsonObject
            {
                ["path"] = scriptRel,
                ["sha256"] = scriptSha,
            });
        }

        var encHashLocal = encHash;
        ContentPackTestFixtures.WritePackV2(
            sourceDir,
            packId,
            "managed",
            packId,
            [
                ContentPackTestFixtures.Entry("m10s", ContentPackRoles.EncounterAxis, "m10s", "bundle", encRel, encSha, e =>
                {
                    e["territoryId"] = 1122;
                    e["cfcId"] = 999;
                    e["encounterId"] = "m10s";
                }),
                ContentPackTestFixtures.Entry("m10s", ContentPackRoles.JobAxis, "ai.sam", "bundle", jobRel, jobSha, e =>
                {
                    e["territoryId"] = 1122;
                    e["encounterId"] = "m10s";
                    e["acrId"] = "ai.sam";
                    e["encounterHash"] = encHashLocal;
                    e["files"] = filesArray;
                }),
            ],
            "1.0.0",
            forceDutyIndex: true);
        return sourceDir;
    }
}
