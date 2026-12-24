using System.Runtime.CompilerServices;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Repository;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 运行时路径布局与分层目录加载：验证平铺 Core 路径、开发布局、生产持久化拆分布局，
// 以及 RotationManager / EncounterTimelineLoader 跨插件内置只读目录与用户持久化目录的分层解析。
// DebugRpcPaths.LogDirectory 会回退读取进程级静态 App.LogDirectory，需与初始化 CoreEntry 的测试串行执行。
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class RuntimePathLayoutTests
{
    [Fact]
    public void DevLayoutResolvesFlatCoreAndSiblingDirectoriesWithoutBundledSplit()
    {
        using var root = new TemporaryDirectory();
        var pluginDir = Path.Combine(root.Path, "Release", "AEAssist4");
        var resourcesDir = Path.Combine(pluginDir, "Resources");
        Directory.CreateDirectory(resourcesDir);
        File.WriteAllBytes(Path.Combine(pluginDir, "AEAssist4.dll"), []);

        var configDir = Path.Combine(root.Path, "pluginConfigs", "AEAssist4");
        var layout = RuntimePathLayout.Resolve(pluginDir, configDir);

        Assert.Equal(pluginDir, layout.RuntimeRoot);
        Assert.Equal(pluginDir, layout.CoreDirectory);
        Assert.Equal(resourcesDir, layout.ResourcesDirectory);
        Assert.Equal(Path.Combine(root.Path, "Release", "ACR"), layout.AcrRootDirectory);
        Assert.Null(layout.BundledAcrRootDirectory);
        Assert.Equal(Path.Combine(root.Path, "Release", "TimelineSkills"), layout.TimelineSkillsDirectory);
        Assert.Equal(Path.Combine(root.Path, "Release", "Timelines"), layout.TimelinesDirectory);
        Assert.Null(layout.BundledTimelinesDirectory);
        Assert.Equal(Path.Combine(root.Path, "Release", "Duties"), layout.DutiesDirectory);
        Assert.Equal(Path.Combine(root.Path, "Release", "Log", "AEAssist4"), layout.LogDirectory);
    }

    [Fact]
    public void ProdLayoutSplitsPersistentUserDataToConfigDirAndKeepsBundledReadOnlyInInstallDir()
    {
        using var root = new TemporaryDirectory();
        var installDir = Path.Combine(root.Path, "installedPlugins", "AEAssist4", "1.4.0.0");
        Directory.CreateDirectory(installDir);
        File.WriteAllBytes(Path.Combine(installDir, "AEAssist4.dll"), []);
        var configDir = Path.Combine(root.Path, "pluginConfigs", "AEAssist4");

        var layout = RuntimePathLayout.Resolve(installDir, configDir);

        Assert.Equal(installDir, layout.RuntimeRoot);
        Assert.Equal(installDir, layout.CoreDirectory);
        Assert.Equal(Path.Combine(configDir, "Log"), layout.LogDirectory);
        Assert.Equal(Path.Combine(configDir, "ACR"), layout.AcrRootDirectory);
        Assert.Equal(Path.Combine(installDir, "ACR"), layout.BundledAcrRootDirectory);
        Assert.Equal(Path.Combine(configDir, "Timelines"), layout.TimelinesDirectory);
        Assert.Equal(Path.Combine(installDir, "Timelines"), layout.BundledTimelinesDirectory);
        Assert.Equal(Path.Combine(configDir, "Duties"), layout.DutiesDirectory);
        Assert.Equal(Path.Combine(installDir, "Duties"), layout.BundledDutiesDirectory);
        Assert.Equal(Path.Combine(configDir, "Tools"), layout.ToolsDirectory);
        Assert.Equal(Path.Combine(configDir, "Tools", "TimelineSkills"), layout.TimelineSkillsDirectory);
        Assert.Equal(configDir, layout.EffectiveDataRootDirectory);
    }

    [Fact]
    public void DataRootOverrideRedirectsAllWritableDirectoriesAndKeepsBundledReadOnly()
    {
        using var root = new TemporaryDirectory();
        var installDir = Path.Combine(root.Path, "installedPlugins", "AEAssist4", "1.4.0.0");
        var configDir = Path.Combine(root.Path, "pluginConfigs", "AEAssist4");
        var customDataDir = Path.Combine(root.Path, "CustomAE4Data");
        Directory.CreateDirectory(installDir);

        var layout = RuntimePathLayout.Resolve(installDir, configDir, customDataDir);

        Assert.Equal(customDataDir, layout.EffectiveDataRootDirectory);
        Assert.Equal(Path.Combine(customDataDir, "Log"), layout.LogDirectory);
        Assert.Equal(Path.Combine(customDataDir, "ACR"), layout.AcrRootDirectory);
        Assert.Equal(Path.Combine(installDir, "ACR"), layout.BundledAcrRootDirectory);
        Assert.Equal(Path.Combine(customDataDir, "Timelines"), layout.TimelinesDirectory);
        Assert.Equal(Path.Combine(installDir, "Timelines"), layout.BundledTimelinesDirectory);
        Assert.Equal(Path.Combine(customDataDir, "Duties"), layout.DutiesDirectory);
        Assert.Equal(Path.Combine(installDir, "Duties"), layout.BundledDutiesDirectory);
        Assert.Equal(Path.Combine(customDataDir, "Tools"), layout.ToolsDirectory);
        Assert.Equal(Path.Combine(customDataDir, "Tools", "TimelineSkills"), layout.TimelineSkillsDirectory);

        // 相对路径等非法覆盖值须被安全忽略，回退到默认 pluginConfigs 目录。
        var fallback = RuntimePathLayout.Resolve(installDir, configDir, "relative/bad-path");
        Assert.Equal(configDir, fallback.EffectiveDataRootDirectory);
        Assert.Equal(Path.Combine(configDir, "Log"), fallback.LogDirectory);
    }

    [Fact]
    public void FlatUserTimelinesRemainVisibleAlongsideBundledBaselineRepository()
    {
        using var root = new TemporaryDirectory();
        var installDir = Path.Combine(root.Path, "install");
        var configDir = Path.Combine(root.Path, "config");
        var bundledTimelines = Path.Combine(installDir, "Timelines");
        var userTimelines = Path.Combine(configDir, "Timelines");
        WriteTimelineManifest(bundledTimelines, "_baseline", official: true);
        var encHash = WriteTestEncounter(bundledTimelines, "_baseline/encounters/1228/m2s.encounter.json", "m2s", 1228);
        WriteTestJob(userTimelines, "jobs/1228/ai.bard/m2s.job.json", "ai.bard", "m2s", encHash, 1228);

        var layout = RuntimePathLayout.Resolve(installDir, configDir);
        var loader = new EncounterTimelineLoader(pluginInterface: null, layout);
        var candidates = loader.FindCandidatesInTimelinesRoots(userTimelines, bundledTimelines, 1228, "ai.bard");

        var local = Assert.Single(candidates, c => c.RepositoryId == "local");
        Assert.Equal("local", local.RepositoryId);
        Assert.EndsWith("@local", local.Name, StringComparison.Ordinal);
        Assert.Contains(candidates, c => c.RepositoryId == TimelineRepositoryLayout.BaselineRepositoryId);

        var loaded = loader.LoadWithoutScriptCompilation(
            local.FilePath,
            PackageSessionKey.Create("test"),
            mutationKeys: new HashSet<string> { "burst.on" },
            commandNames: new HashSet<string>(),
            hotkeyKeys: new HashSet<string>(),
            actionKeys: new HashSet<string>(),
            factNames: new HashSet<string>());
        Assert.Equal(EncounterTimelineLoadOutcome.Loaded, loaded.Outcome);
        Assert.Equal(
            Path.Combine(bundledTimelines, "_baseline", "encounters", "1228", "m2s.encounter.json"),
            loaded.EncounterFilePath);
    }

    [Fact]
    public void NonDevLayoutWithoutConfigDirectoryFallsBackToRuntimeRootWithNullBundledRoots()
    {
        using var root = new TemporaryDirectory();
        var installDir = Path.Combine(root.Path, "installedPlugins", "AEAssist4", "1.4.0.0");
        Directory.CreateDirectory(installDir);

        var layout = RuntimePathLayout.Resolve(installDir, pluginConfigDirectory: null);

        Assert.Equal(installDir, layout.CoreDirectory);
        Assert.Equal(Path.Combine(installDir, "Log"), layout.LogDirectory);
        Assert.Equal(Path.Combine(installDir, "ACR"), layout.AcrRootDirectory);
        Assert.Null(layout.BundledAcrRootDirectory);
        Assert.Equal(Path.Combine(installDir, "Timelines"), layout.TimelinesDirectory);
        Assert.Null(layout.BundledTimelinesDirectory);
        Assert.Equal(Path.Combine(installDir, "Duties"), layout.DutiesDirectory);
        Assert.Equal(Path.Combine(installDir, "TimelineSkills"), layout.TimelineSkillsDirectory);
    }

    [Fact]
    public void ProdLayoutOmitsBundledRootsWhenInstallAndConfigDirectoriesAreIdentical()
    {
        using var root = new TemporaryDirectory();

        var layout = RuntimePathLayout.Resolve(root.Path, root.Path);

        Assert.Equal(Path.Combine(root.Path, "ACR"), layout.AcrRootDirectory);
        Assert.Null(layout.BundledAcrRootDirectory);
        Assert.Equal(Path.Combine(root.Path, "Timelines"), layout.TimelinesDirectory);
        Assert.Null(layout.BundledTimelinesDirectory);
    }

    [Fact]
    public void FlatCoreAssemblyPathIsPreferredOverLegacyCoreSubdirectory()
    {
        using var root = new TemporaryDirectory();
        var baseDir = Path.Combine(root.Path, "AEAssist4");
        var legacyCore = Path.Combine(baseDir, "Core", "AEAssist4.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(legacyCore)!);
        File.WriteAllBytes(legacyCore, []);

        Assert.Equal(legacyCore, RuntimePathLayout.ResolveCoreAssemblyFilePath(baseDir, assemblyLocation: null));
        Assert.Equal(Path.Combine(baseDir, "Core"), RuntimePathLayout.Resolve(baseDir, null).CoreDirectory);

        var flatCore = Path.Combine(baseDir, "AEAssist4.dll");
        File.WriteAllBytes(flatCore, []);

        Assert.Equal(flatCore, RuntimePathLayout.ResolveCoreAssemblyFilePath(baseDir, assemblyLocation: null));
        Assert.Equal(baseDir, RuntimePathLayout.Resolve(baseDir, null).CoreDirectory);
    }

    [Fact]
    public void ServiceRegistrarRegistersSplitProdLayoutForRotationManagerDebugRpcAndTimelineRepository()
    {
        using var root = new TemporaryDirectory();
        var installDir = Path.Combine(root.Path, "installedPlugins", "AEAssist4", "1.4.0.0");
        Directory.CreateDirectory(Path.Combine(installDir, "ACR"));
        Directory.CreateDirectory(Path.Combine(installDir, "Timelines"));
        File.WriteAllBytes(Path.Combine(installDir, "AEAssist4.dll"), []);
        var configDir = Path.Combine(root.Path, "pluginConfigs", "AEAssist4");
        Directory.CreateDirectory(configDir);

        var pluginInterface = DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) => method.Name switch
        {
            "get_AssemblyLocation" => new FileInfo(Path.Combine(installDir, "AEAssist4.dll")),
            "GetPluginConfigDirectory" => configDir,
            "get_UiLanguage" => "en",
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

        using var host = new MockDalamudHost(new SimulatedCombatWorld());
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        ServiceRegistrar.Register(services);
        services.AddSingleton(pluginInterface);

        using var provider = services.BuildServiceProvider();
        var layout = provider.GetRequiredService<RuntimePathLayout>();
        var rotations = provider.GetRequiredService<RotationManager>();
        var paths = provider.GetRequiredService<IDebugRpcPaths>();
        var timelineRepos = provider.GetRequiredService<TimelineRepositoryService>();

        Assert.Equal(Path.Combine(configDir, "ACR"), layout.AcrRootDirectory);
        Assert.Equal(Path.Combine(installDir, "ACR"), layout.BundledAcrRootDirectory);
        Assert.Equal(layout.AcrRootDirectory, rotations.AcrRootDirectory);
        Assert.Equal(layout.BundledAcrRootDirectory, rotations.BundledAcrRootDirectory);
        Assert.Equal(Path.Combine(configDir, "Log"), paths.LogDirectory);
        Assert.Equal(Path.Combine(configDir, "Timelines"), timelineRepos.TimelinesRoot);
        Assert.Equal(Path.Combine(installDir, "Timelines"), timelineRepos.BundledTimelinesRoot);
    }

    [Fact]
    public void RotationManagerLoadsFromBundledAndUserAcrRootsWithUserOverridePrecedence()
    {
        using var root = new TemporaryDirectory();
        var installDir = Path.Combine(root.Path, "installedPlugins", "AEAssist4", "1.4.0.0");
        var configDir = Path.Combine(root.Path, "pluginConfigs", "AEAssist4");
        var bundledAcr = Path.Combine(installDir, "ACR");
        var userAcr = Path.Combine(configDir, "ACR");
        Directory.CreateDirectory(Path.Combine(bundledAcr, "BundledOnly"));
        Directory.CreateDirectory(Path.Combine(bundledAcr, "SharedFolder"));
        Directory.CreateDirectory(Path.Combine(userAcr, "SharedFolder"));
        Directory.CreateDirectory(Path.Combine(userAcr, "UserOnly"));

        var pluginInterface = DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) => method.Name switch
        {
            "get_AssemblyLocation" => new FileInfo(Path.Combine(installDir, "AEAssist4.dll")),
            "GetPluginConfigDirectory" => configDir,
            "get_UiLanguage" => "en",
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var layout = RuntimePathLayout.Resolve(installDir, configDir);
        var (manager, services) = CreateRotationManager(pluginInterface, layout);
        using var _servicesScope = services;
        using var _managerScope = manager;

        manager.ReloadAll();

        var records = manager.Snapshot.Records;
        Assert.Equal(3, records.Count);
        Assert.Contains(records, r => r.FolderName == "BundledOnly"
            && string.Equals(r.FolderPath, Path.Combine(bundledAcr, "BundledOnly"), StringComparison.OrdinalIgnoreCase));
        Assert.Contains(records, r => r.FolderName == "UserOnly"
            && string.Equals(r.FolderPath, Path.Combine(userAcr, "UserOnly"), StringComparison.OrdinalIgnoreCase));
        // 同名目录由用户持久化 ACR 目录覆盖只读内置目录。
        var sharedRecord = Assert.Single(records, r => r.FolderName == "SharedFolder");
        Assert.Equal(Path.Combine(userAcr, "SharedFolder"), sharedRecord.FolderPath);

        // 单目录重载：用户目录没有时自动回退到只读内置目录。
        manager.Reload("BundledOnly");
        Assert.Equal(Path.Combine(bundledAcr, "BundledOnly"), manager.Snapshot.Records[^1].FolderPath);

        // 显式指定 ACR 目录后清除内置目录（模拟器与单测隔离）。
        manager.SetAcrRootDirectory(userAcr);
        Assert.Null(manager.BundledAcrRootDirectory);
    }

    [Fact]
    public void TimelineDiscoveryMergesBundledBaselineWithUserReposAndResolvesCrossRootEncounters()
    {
        using var root = new TemporaryDirectory();
        var installDir = Path.Combine(root.Path, "installedPlugins", "AEAssist4", "1.4.0.0");
        var configDir = Path.Combine(root.Path, "pluginConfigs", "AEAssist4");
        var bundledTimelines = Path.Combine(installDir, "Timelines");
        var userTimelines = Path.Combine(configDir, "Timelines");

        // 只读内置目录提供官方 _baseline（含副本轴与职业轴）和一个可被用户覆盖的第三方仓 id。
        WriteTimelineManifest(bundledTimelines, "_baseline", official: true);
        var encHash = WriteTestEncounter(bundledTimelines, "_baseline/encounters/1228/m2s.encounter.json", "m2s", 1228);
        WriteTestJob(bundledTimelines, "_baseline/jobs/1228/bard/baseline-bard.job.json", "bard", "m2s", encHash, 1228);

        WriteTimelineManifest(bundledTimelines, "shared-repo", official: false);
        WriteTestJob(bundledTimelines, "shared-repo/jobs/1228/bard/from-bundled.job.json", "bard", "m2s", encHash, 1228);

        // 用户持久化目录安装一个第三方仓（仅提供职业轴，跨根目录引用内置 _baseline 的副本轴）并覆盖 shared-repo。
        WriteTimelineManifest(userTimelines, "user-repo", official: false);
        WriteTestJob(userTimelines, "user-repo/jobs/1228/bard/custom-bard.job.json", "bard", "m2s", encHash, 1228);

        WriteTimelineManifest(userTimelines, "shared-repo", official: false);
        WriteTestJob(userTimelines, "shared-repo/jobs/1228/bard/from-user.job.json", "bard", "m2s", encHash, 1228);

        var layout = RuntimePathLayout.Resolve(installDir, configDir);
        var loader = new EncounterTimelineLoader(pluginInterface: null, layout);

        var candidates = loader.FindCandidatesInTimelinesRoots(layout.TimelinesDirectory, layout.BundledTimelinesDirectory, 1228, "bard");

        Assert.Equal(3, candidates.Count);
        Assert.Equal("baseline-bard.job", candidates[0].Name);
        Assert.Equal("_baseline", candidates[0].RepositoryId);
        Assert.Equal("from-user.job@shared-repo", candidates[1].Name);
        Assert.Equal("custom-bard.job@user-repo", candidates[2].Name);

        // 加载用户目录下的第三方职业轴，必须能跨目录找到内置 _baseline 的 m2s.encounter.json。
        var loaded = loader.LoadWithoutScriptCompilation(
            candidates[2].FilePath,
            PackageSessionKey.Create("test"),
            mutationKeys: new HashSet<string> { "burst.on" },
            commandNames: new HashSet<string>(),
            hotkeyKeys: new HashSet<string>(),
            actionKeys: new HashSet<string>(),
            factNames: new HashSet<string>());
        Assert.True(
            loaded.Outcome == EncounterTimelineLoadOutcome.Loaded,
            $"Expected Loaded, got {loaded.Outcome}: {loaded.Diagnostic}");
        Assert.Equal(
            Path.Combine(bundledTimelines, "_baseline", "encounters", "1228", "m2s.encounter.json"),
            loaded.EncounterFilePath);

        // Coordinator 显式设置 TimelinesDirectory 时清空只读内置目录。
        var pluginInterface = DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) => method.Name switch
        {
            "get_AssemblyLocation" => new FileInfo(Path.Combine(installDir, "AEAssist4.dll")),
            "GetPluginConfigDirectory" => configDir,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var coordinator = new TimelineSessionCoordinator(loader, pluginInterface, pathLayout: layout);
        Assert.Equal(bundledTimelines, coordinator.EffectiveBundledTimelinesDirectory);
        coordinator.SetTimelinesDirectory(userTimelines);
        Assert.Null(coordinator.EffectiveBundledTimelinesDirectory);
    }

    [Fact]
    public void LegacyFlatUserTimelinesUseLocalFlatWhenExplicitLocalRepoExists()
    {
        using var root = new TemporaryDirectory();
        var installDir = Path.Combine(root.Path, "installedPlugins", "AEAssist4", "1.4.0.0");
        var configDir = Path.Combine(root.Path, "pluginConfigs", "AEAssist4");
        var bundledTimelines = Path.Combine(installDir, "Timelines");
        var userTimelines = Path.Combine(configDir, "Timelines");

        WriteTimelineManifest(bundledTimelines, "_baseline", official: true);
        var encHash = WriteTestEncounter(bundledTimelines, "_baseline/encounters/1228/m2s.encounter.json", "m2s", 1228);

        // User directory has BOTH an explicit Timelines/local/ repo (from Studio Deploy) AND legacy flat jobs/.
        WriteTimelineManifest(userTimelines, "local", official: false);
        WriteTestJob(userTimelines, "local/jobs/1228/bard/deployed-bard.job.json", "bard", "m2s", encHash, 1228);
        WriteTestJob(userTimelines, "jobs/1228/bard/flat-bard.job.json", "bard", "m2s", encHash, 1228);

        var layout = RuntimePathLayout.Resolve(installDir, configDir);
        var loader = new EncounterTimelineLoader(pluginInterface: null, layout);
        var candidates = loader.FindCandidatesInTimelinesRoots(layout.TimelinesDirectory, layout.BundledTimelinesDirectory, 1228, "bard");

        Assert.Contains(candidates, c => c.RepositoryId == "local" && c.Name == "deployed-bard.job@local");
        Assert.Contains(candidates, c => c.RepositoryId == "local-flat" && c.Name == "flat-bard.job@local-flat");
    }

    [Fact]
    public void DutyFlowStudioLauncherEmitsUserAcrDirWhenDistinctFromBundled()
    {
        var args = new List<string>();
        AEAssist4.DutyFlow.DutyFlowStudioLauncher.AppendStudioArguments(
            args,
            bundledDutiesDir: @"C:\Install\Duties",
            userDutiesDir: @"C:\Data\Duties",
            logsDir: @"C:\Data\Log",
            acrDir: @"C:\Install\ACR",
            uiLanguage: "zh-CN",
            openDuty: "m2s",
            userAcrDir: @"C:\Data\ACR");

        Assert.Contains("--acr-dir", args);
        Assert.Contains(@"C:\Install\ACR", args);
        Assert.Contains("--user-acr-dir", args);
        Assert.Contains(@"C:\Data\ACR", args);

        var sameArgs = new List<string>();
        AEAssist4.DutyFlow.DutyFlowStudioLauncher.AppendStudioArguments(
            sameArgs,
            bundledDutiesDir: @"C:\Dev\Duties",
            userDutiesDir: @"C:\Dev\Duties",
            logsDir: @"C:\Dev\Log",
            acrDir: @"C:\Dev\ACR",
            uiLanguage: "en",
            openDuty: null,
            userAcrDir: @"C:\Dev\ACR");

        Assert.DoesNotContain("--user-acr-dir", sameArgs);
    }

    private static (RotationManager Manager, ServiceProvider Services) CreateRotationManager(IDalamudPluginInterface pluginInterface, RuntimePathLayout layout)
    {
        var combatRoutine = (CombatRoutineService)RuntimeHelpers.GetUninitializedObject(typeof(CombatRoutineService));
        typeof(CombatRoutineService).GetField("_execution", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(combatRoutine, new CombatScheduler());
        var client = DispatchProxyStub.Create<IMemApiClient>((method, _) =>
            method.Name == "get_CurrentJob" ? (JobId?)JobId.Bard : DispatchProxyStub.Default(method.ReturnType));
        var commands = DispatchProxyStub.Create<ICommandManager>((method, _) =>
            method.Name is "AddHandler" or "RemoveHandler" ? false : DispatchProxyStub.Default(method.ReturnType));
        var chatGui = DispatchProxyStub.Create<IChatGui>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        var toastGui = DispatchProxyStub.Create<IToastGui>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        var duty = DispatchProxyStub.Create<IMemApiDuty>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        var services = new ServiceCollection().AddSingleton<IClock>(new Clock()).BuildServiceProvider();

        var manager = new RotationManager(
            combatRoutine,
            client,
            new RotationUiService(),
            new StubLocalization(),
            pluginInterface,
            commands,
            chatGui,
            toastGui,
            new Configuration(),
            services,
            new TimelineInterpreter(),
            layout,
            duty);
        return (manager, services);
    }

    private static void WriteTimelineManifest(string timelinesRoot, string id, bool official)
    {
        var path = Path.Combine(timelinesRoot, id, TimelineRepositoryLayout.ManifestFileName);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(new
        {
            schema = "aeassist4-timeline-repo-v1",
            id,
            displayName = id,
            official,
            version = "1.0.0",
        }));
    }

    private static string WriteTestEncounter(string timelinesRoot, string relativePath, string encounterId, uint territoryId)
    {
        var path = Path.Combine(timelinesRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var json = JsonSerializer.Serialize(new
        {
            schemaVersion = 4,
            kind = "encounter",
            id = encounterId,
            territoryId,
            schedule = new
            {
                lengthMs = 1000,
                segments = Array.Empty<object>(),
            },
        });
        File.WriteAllText(path, json);
        using var doc = JsonDocument.Parse(json);
        var schedule = TimelineScheduleReader.Read(doc.RootElement.GetProperty("schedule"), path);
        return TimelineScheduleHash.Of(schedule);
    }

    private static void WriteTestJob(string timelinesRoot, string relativePath, string acrId, string encounterId, string encounterHash, uint territoryId)
    {
        var path = Path.Combine(timelinesRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
        var jobDir = Path.GetDirectoryName(path)!;
        var scriptsDir = Path.Combine(jobDir, "scripts");
        Directory.CreateDirectory(scriptsDir);
        File.WriteAllText(Path.Combine(scriptsDir, "Job.cs"), """
            using AEAssist4.CombatRoutine.Contracts;
            public sealed class TestJobScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("*");
                    plan.OnPhaseEnter("*").ApplyMutation("burst.on");
                }
            }
            """);
        var json = JsonSerializer.Serialize(new
        {
            schemaVersion = 4,
            kind = "job",
            acrId,
            territoryId,
            encounterId,
            encounterHash,
            scripts = new[] { "scripts/Job.cs" },
        });
        File.WriteAllText(path, json);
    }
}
