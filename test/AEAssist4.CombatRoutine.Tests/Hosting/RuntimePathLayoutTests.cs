using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.CombatRoutine.Tests.Content;
using AEAssist4.Config;
using AEAssist4.ContentPacks;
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

// 运行时路径布局与官方内容包定位：验证平铺 Core 路径、开发布局、生产持久化拆分布局、
// Packs/_official 解析优先级（内置只读优先于用户可写），以及时间轴候选只来自官方内容包。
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
        Assert.Equal(Path.Combine(root.Path, "Release", "Packs"), layout.PacksDirectory);
        Assert.Null(layout.BundledPacksDirectory);
        Assert.Null(layout.BundledOfficialPackDirectory);
        Assert.Equal(Path.Combine(root.Path, "Release", "Packs", "_official"), layout.OfficialPackDirectory);
        Assert.Equal(Path.Combine(root.Path, "Release", "Packs", "_official", "duties"), layout.OfficialDutiesDirectory);
        Assert.Equal(Path.Combine(root.Path, "Release", "Packs", "_official", "timeline"), layout.OfficialTimelineDirectory);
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
        Assert.Equal(Path.Combine(configDir, "Packs"), layout.PacksDirectory);
        Assert.Equal(Path.Combine(installDir, "Packs"), layout.BundledPacksDirectory);
        Assert.Equal(Path.Combine(installDir, "Packs", "_official"), layout.BundledOfficialPackDirectory);
        Assert.Equal(Path.Combine(configDir, "Packs", "_official"), layout.UserOfficialPackDirectory);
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
        Assert.Equal(Path.Combine(customDataDir, "Packs"), layout.PacksDirectory);
        Assert.Equal(Path.Combine(installDir, "Packs"), layout.BundledPacksDirectory);
        Assert.Equal(Path.Combine(customDataDir, "Tools"), layout.ToolsDirectory);
        Assert.Equal(Path.Combine(customDataDir, "Tools", "TimelineSkills"), layout.TimelineSkillsDirectory);

        // 相对路径等非法覆盖值须被安全忽略，回退到默认 pluginConfigs 目录。
        var fallback = RuntimePathLayout.Resolve(installDir, configDir, "relative/bad-path");
        Assert.Equal(configDir, fallback.EffectiveDataRootDirectory);
        Assert.Equal(Path.Combine(configDir, "Log"), fallback.LogDirectory);
        Assert.Equal(Path.Combine(configDir, "Packs"), fallback.PacksDirectory);
    }

    [Fact]
    public void OfficialPackResolutionPrefersBundledPackJsonThenUserPackJson()
    {
        using var root = new TemporaryDirectory();
        var installDir = Path.Combine(root.Path, "installedPlugins", "AEAssist4", "1.4.0.0");
        var configDir = Path.Combine(root.Path, "pluginConfigs", "AEAssist4");
        var bundledPack = Path.Combine(installDir, "Packs", "_official");
        var userPack = Path.Combine(configDir, "Packs", "_official");
        Directory.CreateDirectory(bundledPack);
        Directory.CreateDirectory(userPack);

        var layout = RuntimePathLayout.Resolve(installDir, configDir);

        // 两者都无 pack.json：回退内置候选路径。
        Assert.Equal(bundledPack, layout.OfficialPackDirectory);
        Assert.Equal(Path.Combine(bundledPack, "duties"), layout.OfficialDutiesDirectory);
        Assert.Equal(Path.Combine(bundledPack, "timeline"), layout.OfficialTimelineDirectory);

        // 仅用户包存在 pack.json：用户可写官方包生效。
        File.WriteAllText(Path.Combine(userPack, "pack.json"), "{}");
        Assert.Equal(userPack, layout.OfficialPackDirectory);
        Assert.Equal(Path.Combine(userPack, "duties"), layout.OfficialDutiesDirectory);

        // 内置只读包含 pack.json 时优先于用户包。
        File.WriteAllText(Path.Combine(bundledPack, "pack.json"), "{}");
        Assert.Equal(bundledPack, layout.OfficialPackDirectory);
        Assert.Equal(Path.Combine(bundledPack, "timeline"), layout.OfficialTimelineDirectory);

        // 删除内置 pack.json 后重新落回用户包。
        File.Delete(Path.Combine(bundledPack, "pack.json"));
        Assert.Equal(userPack, layout.OfficialPackDirectory);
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
        Assert.Equal(Path.Combine(installDir, "Packs"), layout.PacksDirectory);
        Assert.Null(layout.BundledPacksDirectory);
        Assert.Null(layout.BundledOfficialPackDirectory);
        Assert.Equal(Path.Combine(installDir, "Packs", "_official"), layout.OfficialPackDirectory);
        Assert.Equal(Path.Combine(installDir, "TimelineSkills"), layout.TimelineSkillsDirectory);
    }

    [Fact]
    public void ProdLayoutOmitsBundledRootsWhenInstallAndConfigDirectoriesAreIdentical()
    {
        using var root = new TemporaryDirectory();

        var layout = RuntimePathLayout.Resolve(root.Path, root.Path);

        Assert.Equal(Path.Combine(root.Path, "ACR"), layout.AcrRootDirectory);
        Assert.Null(layout.BundledAcrRootDirectory);
        Assert.Equal(Path.Combine(root.Path, "Packs"), layout.PacksDirectory);
        Assert.Null(layout.BundledPacksDirectory);
        Assert.Null(layout.BundledOfficialPackDirectory);
        Assert.Equal(Path.Combine(root.Path, "Packs", "_official"), layout.OfficialPackDirectory);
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
    public void ServiceRegistrarRegistersSplitProdLayoutForRotationManagerDebugRpcAndPacks()
    {
        using var root = new TemporaryDirectory();
        var installDir = Path.Combine(root.Path, "installedPlugins", "AEAssist4", "1.4.0.0");
        Directory.CreateDirectory(Path.Combine(installDir, "ACR"));
        Directory.CreateDirectory(Path.Combine(installDir, "Packs", "_official"));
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

        Assert.Equal(Path.Combine(configDir, "ACR"), layout.AcrRootDirectory);
        Assert.Equal(Path.Combine(installDir, "ACR"), layout.BundledAcrRootDirectory);
        Assert.Equal(Path.Combine(configDir, "Packs"), layout.PacksDirectory);
        Assert.Equal(Path.Combine(installDir, "Packs"), layout.BundledPacksDirectory);
        Assert.Equal(Path.Combine(installDir, "Packs", "_official"), layout.OfficialPackDirectory);
        Assert.Equal(layout.AcrRootDirectory, rotations.AcrRootDirectory);
        Assert.Equal(layout.BundledAcrRootDirectory, rotations.BundledAcrRootDirectory);
        Assert.Equal(Path.Combine(configDir, "Log"), paths.LogDirectory);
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
    public void OfficialPackTimelineCandidatesComeOnlyFromOfficialPack()
    {
        using var root = new TemporaryDirectory();
        var installDir = Path.Combine(root.Path, "installedPlugins", "AEAssist4", "1.4.0.0");
        var configDir = Path.Combine(root.Path, "pluginConfigs", "AEAssist4");
        Directory.CreateDirectory(installDir);
        Directory.CreateDirectory(configDir);
        var packDir = WriteOfficialPack(installDir);

        // 旧布局残留（用户 Timelines 与旧 _baseline 扫描根）写有同场景职业轴，不得再被扫描成候选。
        var legacyUser = Path.Combine(configDir, "Timelines", "raidteam", "jobs", "savage", "ai.bard");
        Directory.CreateDirectory(legacyUser);
        File.WriteAllText(Path.Combine(legacyUser, "legacy-bard.job.json"), """
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "ai.bard",
              "encounterId": "m2s",
              "territoryId": 1228
            }
            """);

        var layout = RuntimePathLayout.Resolve(installDir, configDir);
        var loader = new EncounterTimelineLoader(pluginInterface: null, layout);

        var candidates = loader.FindCandidates(layout.PacksDirectory, 1321, "ai.bard");
        var official = Assert.Single(candidates);
        Assert.Equal("m9s", official.Name);
        Assert.Equal(TimelineRepositoryLayout.BaselineRepositoryId, official.RepositoryId);
        Assert.Equal(
            Path.Combine(packDir, "timeline", "jobs", "savage", "ai.bard", "m9s.job.json"),
            official.FilePath);
        Assert.Equal(1321u, official.TerritoryId);
        Assert.Equal("M9S-ZH", official.GetDisplayName("zh-CN"));
        Assert.Equal("M9S-EN", official.GetDisplayName("en"));

        // 不匹配的场景不返回候选；无对应职业轴时，独立副本轴按 territory 作为 encounter-only 候选返回。
        Assert.Empty(loader.FindCandidates(layout.PacksDirectory, 9999, "ai.bard"));
        var encounterOnly = Assert.Single(loader.FindCandidates(layout.PacksDirectory, 1321, "ai.whm"));
        Assert.Equal("m9s", encounterOnly.Name);
        Assert.Equal("ai.whm", encounterOnly.AcrId);
        Assert.Equal(
            Path.Combine(packDir, "timeline", "encounters", "savage", "m9s.encounter.json"),
            encounterOnly.FilePath);
    }

    [Fact]
    public void CoordinatorUsesOfficialTimelineDirectoryAndIgnoresLegacyOverride()
    {
        using var root = new TemporaryDirectory();
        var installDir = Path.Combine(root.Path, "installedPlugins", "AEAssist4", "1.4.0.0");
        var configDir = Path.Combine(root.Path, "pluginConfigs", "AEAssist4");
        Directory.CreateDirectory(installDir);
        Directory.CreateDirectory(configDir);
        WriteOfficialPack(installDir);

        var layout = RuntimePathLayout.Resolve(installDir, configDir);
        var pluginInterface = DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) => method.Name switch
        {
            "get_AssemblyLocation" => new FileInfo(Path.Combine(installDir, "AEAssist4.dll")),
            "GetPluginConfigDirectory" => configDir,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var loader = new EncounterTimelineLoader(pluginInterface: null, layout);
        var coordinator = new TimelineSessionCoordinator(loader, pluginInterface, pathLayout: layout);

        Assert.Equal(layout.OfficialTimelineDirectory, coordinator.EffectiveTimelinesDirectory);
        Assert.Equal(Path.Combine(installDir, "Packs", "_official", "timeline"), coordinator.EffectiveTimelinesDirectory);
        Assert.Null(coordinator.EffectiveBundledTimelinesDirectory);

        // 旧仓库/第三方时间轴目录覆盖已退役：显式 SetTimelinesDirectory 不再改变生效根。
        var legacyDir = Path.Combine(configDir, "Timelines", "raidteam");
        Directory.CreateDirectory(legacyDir);
        coordinator.SetTimelinesDirectory(legacyDir);
        Assert.Equal(layout.OfficialTimelineDirectory, coordinator.EffectiveTimelinesDirectory);
    }

    [Fact]
    public void DutyFlowStudioLauncherEmitsUserAcrDirWhenDistinctFromBundled()
    {
        var args = new List<string>();
        AEAssist4.DutyFlow.DutyFlowStudioLauncher.AppendStudioArguments(
            args,
            packsDir: @"C:\Data\Packs",
            bundledPacksDir: @"C:\Install\Packs",
            logsDir: @"C:\Data\Log",
            acrDir: @"C:\Install\ACR",
            uiLanguage: "zh-CN",
            openDuty: "m2s",
            userAcrDir: @"C:\Data\ACR");

        Assert.Contains("--packs-dir", args);
        Assert.Contains(@"C:\Data\Packs", args);
        Assert.Contains("--bundled-packs-dir", args);
        Assert.Contains(@"C:\Install\Packs", args);
        Assert.Contains("--pack-id", args);
        Assert.Equal("local", args[args.IndexOf("--pack-id") + 1]);
        Assert.DoesNotContain("--duties-dir", args);
        Assert.DoesNotContain("--user-duties-dir", args);
        Assert.Contains("--acr-dir", args);
        Assert.Contains(@"C:\Install\ACR", args);
        Assert.Contains("--user-acr-dir", args);
        Assert.Contains(@"C:\Data\ACR", args);

        var sameArgs = new List<string>();
        AEAssist4.DutyFlow.DutyFlowStudioLauncher.AppendStudioArguments(
            sameArgs,
            packsDir: @"C:\Dev\Packs",
            bundledPacksDir: null,
            logsDir: @"C:\Dev\Log",
            acrDir: @"C:\Dev\ACR",
            uiLanguage: "en",
            openDuty: null,
            userAcrDir: @"C:\Dev\ACR");

        Assert.Contains("--packs-dir", sameArgs);
        Assert.DoesNotContain("--bundled-packs-dir", sameArgs);
        Assert.DoesNotContain("--user-acr-dir", sameArgs);
    }

    /// <summary>在 installDir/Packs/_official 写一个最小官方内容包（encounterAxis + jobAxis + jobScript）。</summary>
    private static string WriteOfficialPack(string installDir)
    {
        var packDir = Path.Combine(installDir, "Packs", "_official");
        var encRelative = "timeline/encounters/savage/m9s.encounter.json";
        var jobRelative = "timeline/jobs/savage/ai.bard/m9s.job.json";
        var scriptRelative = "timeline/jobs/savage/ai.bard/scripts/m9s/P01.cs";
        var encSha = ContentPackTestFixtures.WriteFile(packDir, encRelative, """
            {
              "schemaVersion": 4,
              "kind": "encounter",
              "id": "m9s",
              "territoryId": 1321,
              "schedule": { "lengthMs": 1000, "segments": [] }
            }
            """);
        var jobSha = ContentPackTestFixtures.WriteFile(packDir, jobRelative, """
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "ai.bard",
              "encounterId": "m9s",
              "territoryId": 1321,
              "title": "M9S-Fallback",
              "titleI18n": { "zh-CN": "M9S-ZH", "en": "M9S-EN" }
            }
            """);
        var scriptSha = ContentPackTestFixtures.WriteFile(packDir, scriptRelative, "// layout probe\n");
        ContentPackTestFixtures.WritePackFile(packDir, ContentPackTestFixtures.PackDocument("_official", "official", null,
        [
            ContentPackTestFixtures.Entry("m9s", ContentPackRoles.EncounterAxis, "m9s", "bundle", encRelative, encSha, e =>
            {
                e["territoryId"] = 1321u;
                e["cfcId"] = 100u;
                e["encounterId"] = "m9s";
            }),
            ContentPackTestFixtures.Entry("m9s", ContentPackRoles.JobAxis, "ai.bard", "bundle", jobRelative, jobSha, e =>
            {
                e["territoryId"] = 1321u;
                e["encounterId"] = "m9s";
                e["acrId"] = "ai.bard";
                e["encounterHash"] = "0123456789abcdef";
                e["scripts"] = new JsonArray(scriptRelative);
            }),
            ContentPackTestFixtures.Entry("m9s", ContentPackRoles.JobScript, "ai.bard/P01", "bundle", scriptRelative, scriptSha, e =>
            {
                e["encounterId"] = "m9s";
                e["acrId"] = "ai.bard";
            }),
        ]));
        return packDir;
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
}
