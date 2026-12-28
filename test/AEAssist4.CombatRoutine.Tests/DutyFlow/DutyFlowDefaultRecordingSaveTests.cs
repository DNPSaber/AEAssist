using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AEAssist4.Config;
using AEAssist4.DutyFlow;
using AEAssist4.Framework;
using AEAssist4.Framework.Di;
using AEAssist4.Mechanics;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Plugin;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.DutyFlow;

/// <summary>
/// 回归测试：默认配置（CustomDutiesDirectory / CustomFlowsDirectory 为空）下，
/// DutyFlow 录制保存写入 <c>Packs/local/duties/flows</c> 并热重载进主目录与预览目录；
/// 且路径解析与只读目录加载不得预先创建 <c>Packs/</c> 或 <c>Packs/local/</c>。
/// </summary>
public sealed class DutyFlowDefaultRecordingSaveTests
{
    private const uint OfficialTerritoryId = 1062u;
    private const uint OfficialConditionId = 27u;
    private const uint NewTerritoryId = 9999u;

    [Fact]
    public void ResolveDutiesDirectoriesUsesLocalDutiesByDefaultAndPreservesCustomOverride()
    {
        var tempRoot = Directory.CreateTempSubdirectory("ae4-df-resolve-").FullName;
        try
        {
            var installDir = Path.Combine(tempRoot, "installedPlugins", "AEAssist4", "1.4.0.0");
            var configDir = Path.Combine(tempRoot, "pluginConfigs", "AEAssist4");
            var customDir = Path.Combine(tempRoot, "custom-duties");
            Directory.CreateDirectory(installDir);

            var layout = RuntimePathLayout.Resolve(installDir, configDir);
            Assert.Equal(Path.Combine(configDir, "Packs", "local", "duties"), layout.LocalDutiesDirectory);
            Assert.False(Directory.Exists(Path.Combine(configDir, "Packs")));

            var (bundledDir, userDir) = EncounterHost.ResolveDutiesDirectories(layout, customOverride: null);
            Assert.Equal(layout.OfficialDutiesDirectory, bundledDir);
            Assert.Equal(layout.LocalDutiesDirectory, userDir);
            Assert.False(Directory.Exists(Path.Combine(configDir, "Packs")));

            var (overrideBundled, overrideUser) = EncounterHost.ResolveDutiesDirectories(layout, $"  {customDir}  ");
            Assert.Null(overrideBundled);
            Assert.Equal(customDir, overrideUser);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void SaveRecordingAndRawSucceedUnderDefaultConfigAndOverlayOfficialPackFlow()
    {
        var tempRoot = Directory.CreateTempSubdirectory("ae4-df-default-save-").FullName;
        try
        {
            var installDir = Path.Combine(tempRoot, "installedPlugins", "AEAssist4", "1.4.0.0");
            var configDir = Path.Combine(tempRoot, "pluginConfigs", "AEAssist4");
            Directory.CreateDirectory(configDir);

            var officialPackDir = Path.Combine(installDir, "Packs", "_official");
            var officialFlowsDir = Path.Combine(officialPackDir, "duties", "flows");
            Directory.CreateDirectory(officialFlowsDir);

            var officialFlowPath = Path.Combine(officialFlowsDir, $"{OfficialTerritoryId}.flow.json");
            var officialFlowJson = """
                {
                  "schemaVersion": 1,
                  "territoryId": 1062,
                  "contentFinderConditionId": 27,
                  "dutyKey": "d26snowcloak",
                  "displayName": "Official Snowcloak",
                  "minLevel": 50,
                  "partySize": 4,
                  "nodes": [
                    { "id": "official_pull", "kind": "PullAnchor", "position": { "x": 0, "y": 0, "z": 0 } }
                  ]
                }
                """;
            File.WriteAllText(officialFlowPath, officialFlowJson, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            var flowSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(officialFlowPath))).ToLowerInvariant();
            File.WriteAllText(
                Path.Combine(officialPackDir, "pack.json"),
                $$"""
                {
                  "schema": "aeassist4-content-pack-v1",
                  "schemaVersion": 1,
                  "packId": "_official",
                  "origin": "official",
                  "sourceId": "_official",
                  "version": "1.0.0",
                  "priority": 0,
                  "entries": [
                    {
                      "dutyKey": "d26snowcloak",
                      "role": "flow",
                      "variant": "default",
                      "root": "bundle",
                      "path": "duties/flows/{{OfficialTerritoryId}}.flow.json",
                      "sha256": "{{flowSha256}}",
                      "sourceId": "_official",
                      "territoryId": {{OfficialTerritoryId}},
                      "cfcId": {{OfficialConditionId}}
                    }
                  ]
                }
                """);

            var layout = RuntimePathLayout.Resolve(installDir, configDir);
            var expectedUserFlowsDir = Path.Combine(configDir, "Packs", "local", "duties", "flows");
            var world = new SimulatedCombatWorld();
            world.SetHeader(OfficialTerritoryId, 1);
            world.SetPlayer(world.Player with { Level = 50, PositionYalms = new Vector3(12f, 1f, 3f) });
            using var host = new MockDalamudHost(world);
            var services = new ServiceCollection();
            services.AddSingleton<IDalamudHost>(host);
            ServiceRegistrar.Register(services);
            SimulatorEnvironment.Apply(services, world);
            var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
            Assert.Empty(config.Mechanics.CustomDutiesDirectory);
            Assert.Empty(config.DutyFlow.CustomFlowsDirectory);
            services.AddSingleton(config);
            services.AddSingleton(layout);
            using var provider = services.BuildServiceProvider();

            var dutyService = provider.GetRequiredService<DutyFlowService>();
            var recorder = provider.GetRequiredService<DutyFlowRecorder>();

            var (bundledFlowsDir, userFlowsDir) = dutyService.ResolveFlowsDirectories();
            Assert.Equal(Path.Combine(officialFlowsDir), bundledFlowsDir);
            Assert.Equal(expectedUserFlowsDir, userFlowsDir);
            Assert.Equal(expectedUserFlowsDir, dutyService.ResolveFlowsDirectoryPath());

            // 只读加载官方包流程不得预先创建用户 Packs/ 或 Packs/local/ 目录。
            var beforeFlows = dutyService.GetAvailableFlows();
            var officialDoc = Assert.Single(beforeFlows, d => d.TerritoryId == OfficialTerritoryId);
            Assert.Equal("Official Snowcloak", officialDoc.DisplayName);
            Assert.False(Directory.Exists(Path.Combine(configDir, "Packs")));

            // 录制同副本流程并保存：应创建 Packs/local/duties/flows 并覆盖官方包条目。
            Assert.True(dutyService.StartRecording(OfficialConditionId, "d26snowcloak", "Recorded Snowcloak"));
            recorder.MarkManualNode(DutyFlowNodeKind.BossArena, new Vector3(45f, 1f, 6f), dataId: 3001u, label: "recorded_boss");
            dutyService.StopRecording();

            var saveResult = dutyService.SaveRecording();
            Assert.True(saveResult.Succeeded, saveResult.ErrorMessage);
            var expectedFlowFile = Path.Combine(expectedUserFlowsDir, $"{OfficialTerritoryId}.flow.json");
            Assert.Equal(expectedFlowFile, saveResult.FilePath);
            Assert.True(File.Exists(expectedFlowFile));

            // 验证主目录热重载与预览目录均已加载用户覆盖版本且无重复条目。
            var activeMeta = dutyService.GetActiveDocumentMeta();
            Assert.NotNull(activeMeta);
            Assert.Equal(expectedFlowFile, activeMeta.Value.FilePath);

            var afterFlows = dutyService.GetAvailableFlows();
            var reloadedDoc = Assert.Single(afterFlows, d => d.TerritoryId == OfficialTerritoryId);
            Assert.Equal("Recorded Snowcloak", reloadedDoc.DisplayName);
            Assert.Contains(reloadedDoc.Nodes, n => n.Kind == DutyFlowNodeKind.BossArena && n.PrimaryBossDataId == 3001u);

            // 验证原始录制保存也落到同一个默认用户目录。
            var rawResult = dutyService.SaveRecordingRaw();
            Assert.True(rawResult.Succeeded, rawResult.ErrorMessage);
            var expectedRawFile = Path.Combine(expectedUserFlowsDir, $"{OfficialTerritoryId}.recording.json");
            Assert.Equal(expectedRawFile, rawResult.FilePath);
            Assert.True(File.Exists(expectedRawFile));
            var rawDoc = JsonSerializer.Deserialize(File.ReadAllText(expectedRawFile), DutyFlowJsonContext.Default.DutyFlowRecordingDocument);
            Assert.NotNull(rawDoc);
            Assert.Equal(OfficialTerritoryId, rawDoc.TerritoryId);
            Assert.NotEmpty(rawDoc.Samples);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void SaveRecordingAndRawSucceedWithoutAnyOfficialPackAndReloadIntoCatalog()
    {
        var tempRoot = Directory.CreateTempSubdirectory("ae4-df-no-pack-save-").FullName;
        try
        {
            var installDir = Path.Combine(tempRoot, "installedPlugins", "AEAssist4", "1.4.0.0");
            var configDir = Path.Combine(tempRoot, "pluginConfigs", "AEAssist4");
            Directory.CreateDirectory(installDir);
            Directory.CreateDirectory(configDir);

            var layout = RuntimePathLayout.Resolve(installDir, configDir);
            var expectedUserFlowsDir = Path.Combine(configDir, "Packs", "local", "duties", "flows");
            var world = new SimulatedCombatWorld();
            world.SetHeader(NewTerritoryId, 1);
            world.SetPlayer(world.Player with { Level = 100, PositionYalms = new Vector3(1f, 0f, 2f) });
            using var host = new MockDalamudHost(world);
            var services = new ServiceCollection();
            services.AddSingleton<IDalamudHost>(host);
            ServiceRegistrar.Register(services);
            SimulatorEnvironment.Apply(services, world);
            var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
            services.AddSingleton(config);
            services.AddSingleton(layout);
            using var provider = services.BuildServiceProvider();

            var dutyService = provider.GetRequiredService<DutyFlowService>();
            var recorder = provider.GetRequiredService<DutyFlowRecorder>();

            Assert.Empty(dutyService.GetAvailableFlows());
            Assert.False(Directory.Exists(Path.Combine(configDir, "Packs")));

            Assert.True(dutyService.StartRecording(0u, "custom_new_duty", "Custom New Duty"));
            recorder.MarkManualNode(DutyFlowNodeKind.BossArena, new Vector3(20f, 0f, 5f), dataId: 4002u, label: "boss_1");
            dutyService.StopRecording();

            var saveResult = dutyService.SaveRecording();
            Assert.True(saveResult.Succeeded, saveResult.ErrorMessage);
            var expectedFlowFile = Path.Combine(expectedUserFlowsDir, $"{NewTerritoryId}.flow.json");
            Assert.Equal(expectedFlowFile, saveResult.FilePath);
            Assert.True(File.Exists(expectedFlowFile));

            var activeMeta = dutyService.GetActiveDocumentMeta();
            Assert.NotNull(activeMeta);
            Assert.Equal(expectedFlowFile, activeMeta.Value.FilePath);

            var loaded = Assert.Single(dutyService.GetAvailableFlows(), d => d.TerritoryId == NewTerritoryId);
            Assert.Equal("Custom New Duty", loaded.DisplayName);

            var rawResult = dutyService.SaveRecordingRaw();
            Assert.True(rawResult.Succeeded, rawResult.ErrorMessage);
            var expectedRawFile = Path.Combine(expectedUserFlowsDir, $"{NewTerritoryId}.recording.json");
            Assert.Equal(expectedRawFile, rawResult.FilePath);
            Assert.True(File.Exists(expectedRawFile));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }
}
