using System.Numerics;
using System.Text;
using System.Text.Json;
using AEAssist4.CombatRoutine.Tests.Content;
using AEAssist4.Config;
using AEAssist4.ContentPacks;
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
/// 1) <see cref="EncounterHost.ResolveDutiesDirectories"/> 不再回退到未授权的 <c>Packs/local/duties</c>；
/// 2) DutyFlow 录制保存写入 <c>StudioWorkspace/recordings/duties/flows/&lt;dutyKey&gt;/{flow,recording}.json</c> 且不自动叠加进运行时目录；
/// 3) 显式 <c>CustomDutiesDirectory</c> 覆写语义保持不变。
/// </summary>
public sealed class DutyFlowDefaultRecordingSaveTests
{
    private const uint OfficialTerritoryId = 1062u;
    private const uint OfficialConditionId = 27u;
    private const uint NewTerritoryId = 9999u;

    [Fact]
    public void ResolveDutiesDirectoriesDoesNotFallbackToLocalDutiesAndPreservesCustomOverride()
    {
        var tempRoot = Directory.CreateTempSubdirectory("ae4-df-resolve-").FullName;
        try
        {
            var installDir = Path.Combine(tempRoot, "installedPlugins", "AEAssist4", "1.4.0.0");
            var configDir = Path.Combine(tempRoot, "pluginConfigs", "AEAssist4");
            var customDir = Path.Combine(tempRoot, "custom-duties");
            Directory.CreateDirectory(installDir);

            var layout = RuntimePathLayout.Resolve(installDir, configDir);
            Assert.Equal(Path.Combine(configDir, "StudioWorkspace"), layout.StudioWorkspaceDirectory);
            Assert.False(Directory.Exists(Path.Combine(configDir, "Packs")));
            Assert.False(Directory.Exists(layout.StudioWorkspaceDirectory));

            var (bundledDir, userDir) = EncounterHost.ResolveDutiesDirectories(layout, customOverride: null);
            Assert.Equal(layout.OfficialDutiesDirectory, bundledDir);
            Assert.Null(userDir);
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
    public void SaveRecordingAndRawWriteToStudioWorkspaceWithoutAutoOverlayingOfficialPackFlow()
    {
        var tempRoot = Directory.CreateTempSubdirectory("ae4-df-default-save-").FullName;
        try
        {
            var installDir = Path.Combine(tempRoot, "installedPlugins", "AEAssist4", "1.4.0.0");
            var configDir = Path.Combine(tempRoot, "pluginConfigs", "AEAssist4");
            Directory.CreateDirectory(configDir);

            var officialPackDir = Path.Combine(installDir, "Packs", "_official");
            var officialDutiesDir = Path.Combine(officialPackDir, "duties");
            var officialFlowRel = "duties/d26snowcloak/flow.json";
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
            var flowSha256 = ContentPackTestFixtures.WriteFile(officialPackDir, officialFlowRel, officialFlowJson);
            ContentPackTestFixtures.WritePackV2(officialPackDir, "_official", "official", "_official",
            [
                ContentPackTestFixtures.Entry("d26snowcloak", ContentPackRoles.Flow, "default", "bundle", officialFlowRel, flowSha256, e =>
                {
                    e["territoryId"] = OfficialTerritoryId;
                    e["cfcId"] = OfficialConditionId;
                }),
            ]);

            // 预置旧版未授权 Packs/local/duties/<dutyKey>/flow.json 文件，确认运行时绝不再自动叠加。
            var legacyLocalDutyDir = Path.Combine(configDir, "Packs", "local", "duties", "d26snowcloak");
            Directory.CreateDirectory(legacyLocalDutyDir);
            File.WriteAllText(
                Path.Combine(legacyLocalDutyDir, "flow.json"),
                officialFlowJson.Replace("Official Snowcloak", "Unauthorized Legacy Snowcloak", StringComparison.Ordinal),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            var layout = RuntimePathLayout.Resolve(installDir, configDir);
            var expectedWorkspaceFlowsDir = Path.Combine(configDir, "StudioWorkspace", "recordings", "duties", "flows");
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
            Assert.Equal(officialDutiesDir, bundledFlowsDir);
            Assert.Null(userFlowsDir);
            Assert.Equal(expectedWorkspaceFlowsDir, dutyService.ResolveFlowsDirectoryPath());

            // 只读加载官方包流程不得预先创建 StudioWorkspace 或被旧版 Packs/local 叠加覆盖。
            var beforeFlows = dutyService.GetAvailableFlows();
            var officialDoc = Assert.Single(beforeFlows, d => d.TerritoryId == OfficialTerritoryId);
            Assert.Equal("Official Snowcloak", officialDoc.DisplayName);
            Assert.False(Directory.Exists(layout.StudioWorkspaceDirectory));

            // 录制同副本流程并保存：应写入 StudioWorkspace/recordings/duties/flows/d26snowcloak/flow.json 且不自动接管官方条目。
            Assert.True(dutyService.StartRecording(OfficialConditionId, "d26snowcloak", "Recorded Snowcloak"));
            recorder.MarkManualNode(DutyFlowNodeKind.BossArena, new Vector3(45f, 1f, 6f), dataId: 3001u, label: "recorded_boss");
            dutyService.StopRecording();

            var saveResult = dutyService.SaveRecording();
            Assert.True(saveResult.Succeeded, saveResult.ErrorMessage);
            var expectedFlowFile = Path.Combine(expectedWorkspaceFlowsDir, "d26snowcloak", "flow.json");
            Assert.Equal(expectedFlowFile, saveResult.FilePath);
            Assert.True(File.Exists(expectedFlowFile));

            // 运行时预览目录仍保持官方版本（未被工作区录制草稿静默接管）。
            var afterFlows = dutyService.GetAvailableFlows(forceReload: true);
            var stillOfficial = Assert.Single(afterFlows, d => d.TerritoryId == OfficialTerritoryId);
            Assert.Equal("Official Snowcloak", stillOfficial.DisplayName);

            // 验证原始录制保存也落到同一个 StudioWorkspace 录制目录。
            var rawResult = dutyService.SaveRecordingRaw();
            Assert.True(rawResult.Succeeded, rawResult.ErrorMessage);
            var expectedRawFile = Path.Combine(expectedWorkspaceFlowsDir, "d26snowcloak", "recording.json");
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
    public void SaveRecordingAndRawSucceedWithoutAnyOfficialPackInStudioWorkspace()
    {
        var tempRoot = Directory.CreateTempSubdirectory("ae4-df-no-pack-save-").FullName;
        try
        {
            var installDir = Path.Combine(tempRoot, "installedPlugins", "AEAssist4", "1.4.0.0");
            var configDir = Path.Combine(tempRoot, "pluginConfigs", "AEAssist4");
            Directory.CreateDirectory(installDir);
            Directory.CreateDirectory(configDir);

            var layout = RuntimePathLayout.Resolve(installDir, configDir);
            var expectedWorkspaceFlowsDir = Path.Combine(configDir, "StudioWorkspace", "recordings", "duties", "flows");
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
            var expectedFlowFile = Path.Combine(expectedWorkspaceFlowsDir, "custom_new_duty", "flow.json");
            Assert.Equal(expectedFlowFile, saveResult.FilePath);
            Assert.True(File.Exists(expectedFlowFile));
            Assert.False(Directory.Exists(Path.Combine(configDir, "Packs")));
            Assert.Empty(dutyService.GetAvailableFlows(forceReload: true));

            var rawResult = dutyService.SaveRecordingRaw();
            Assert.True(rawResult.Succeeded, rawResult.ErrorMessage);
            var expectedRawFile = Path.Combine(expectedWorkspaceFlowsDir, "custom_new_duty", "recording.json");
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
