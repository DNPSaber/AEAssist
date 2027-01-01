using System.IO.Compression;
using System.Text;
using System.Text.Json;
using AEAssist4.ContentPacks;
using AEAssist4.Framework;
using AEAssist4.Framework.Services;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Content;

/// <summary>
/// Studio 工作区隔离、发布到本地稿、Pack v2 确定性导出内容包、runtime-paths.json v3/v2 兼容与旧版 local 目录迁移回归测试。
/// </summary>
public sealed class StudioWorkspacePublishTests
{
    private const ulong CharA = 0x1111_2222_3333_4444UL;
    private const ulong CharB = 0x5555_6666_7777_8888UL;

    [Fact]
    public void RuntimePathsV3WriteAndV2BackwardCompatibleRead()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("ws-runtime-paths");
        var installDir = Path.Combine(temp.Path, "installedPlugins", "AEAssist4", "1.5.0.0");
        var dataDir = Path.Combine(temp.Path, "pluginConfigs", "AEAssist4");
        var toolsDir = Path.Combine(dataDir, "Tools");
        var studioBinDir = Path.Combine(toolsDir, "Studio");
        Directory.CreateDirectory(installDir);
        Directory.CreateDirectory(studioBinDir);

        var layout = RuntimePathLayout.Resolve(installDir, dataDir);
        Assert.Equal(Path.Combine(dataDir, "StudioWorkspace"), layout.StudioWorkspaceDirectory);

        using var toolsService = new StudioToolsService(layout, "1.5.0", "https://example.invalid/t.zip", "https://example.invalid/l.zip", handler: null);
        toolsService.WriteRuntimePathsPointerIfToolsExist();

        var pointerPath = Path.Combine(toolsDir, StudioToolsService.RuntimePathsFileName);
        Assert.True(File.Exists(pointerPath));

        var v3 = AEAssist4.Studio.Program.TryLoadRuntimePathsPointer(studioBinDir);
        Assert.NotNull(v3);
        Assert.Equal(3, v3!.SchemaVersion);
        Assert.Equal(layout.StudioWorkspaceDirectory, v3.StudioWorkspaceDir);

        // 模拟旧版 schemaVersion=2 指针（无 studioWorkspaceDir），确认读取端保持向后兼容。
        File.WriteAllText(pointerPath, """
            {
              "schemaVersion": 2,
              "installDir": "C:\\Install\\AEAssist4",
              "dataRootDir": "C:\\Data\\AEAssist4",
              "packsDir": "C:\\Data\\AEAssist4\\Packs",
              "bundledPacksDir": "C:\\Install\\AEAssist4\\Packs",
              "acrDir": "C:\\Data\\AEAssist4\\ACR"
            }
            """);

        var v2 = AEAssist4.Studio.Program.TryLoadRuntimePathsPointer(studioBinDir);
        Assert.NotNull(v2);
        Assert.Equal(2, v2!.SchemaVersion);
        Assert.Null(v2.StudioWorkspaceDir);
        Assert.Equal(@"C:\Data\AEAssist4", v2.DataRootDir);
    }

    [Fact]
    public void PublishWorkspaceToDraftCreatesValidDraftAndActivatesOnlyAfterPerCharacterAuth()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("ws-publish-draft");
        var officialDir = Path.Combine(temp.Path, "install", "Packs", "_official");
        var packsRoot = Path.Combine(temp.Path, "data", "Packs");
        Directory.CreateDirectory(packsRoot);

        var flowRel = "duties/d26snowcloak/flow.json";
        var baseFlow = """
            {
              "schemaVersion": 1,
              "territoryId": 1062,
              "contentFinderConditionId": 27,
              "dutyKey": "d26snowcloak",
              "displayName": "Official Flow",
              "nodes": []
            }
            """;
        var baseSha = ContentPackTestFixtures.WriteFile(officialDir, flowRel, baseFlow);
        var entry = ContentPackTestFixtures.Entry(
            "d26snowcloak",
            ContentPackRoles.Flow,
            "default",
            "bundle",
            flowRel,
            baseSha,
            e =>
            {
                e["territoryId"] = 1062u;
                e["cfcId"] = 27u;
            });
        ContentPackTestFixtures.WritePackV2(officialDir, "_official", "official", "_official", [entry], "1.0.0");

        using var lifecycle = new ContentPackLifecycleService(packsRoot, officialDir);
        var charIdProvider = new StubCharacterIdentity(CharA);
        using var runtime = new ContentPackRuntimeService(lifecycle, charIdProvider);

        var draftFlow = baseFlow.Replace("Official Flow", "Draft Flow", StringComparison.Ordinal);
        var publish = ContentPackWorkspacePublisher.PublishWorkspaceToDraft(
            lifecycle,
            "_official",
            "my-snowcloak-draft",
            [("bundle", flowRel, draftFlow)]);

        Assert.True(publish.Succeeded, publish.Error);
        Assert.NotNull(publish.DraftDirectory);
        Assert.True(File.Exists(Path.Combine(publish.DraftDirectory!, "draft.json")));
        Assert.True(File.Exists(Path.Combine(publish.DraftDirectory!, "files", "bundle", flowRel.Replace('/', Path.DirectorySeparatorChar))));

        // 发布后不自动修改官方包，也不自动授权启用。
        Assert.Contains("Official Flow", File.ReadAllText(Path.Combine(officialDir, flowRel.Replace('/', Path.DirectorySeparatorChar))));
        Assert.False(lifecycle.IsDraftRoleAuthorized("my-snowcloak-draft", ContentPackRoles.Flow, CharA));

        runtime.Refresh(ContentPackChangeReason.ManualRefresh);
        Assert.True(runtime.TryResolve("d26snowcloak", ContentPackRoles.Flow, "default", sourceId: null, out var beforeAuth, out _));
        Assert.Equal("_official", beforeAuth!.PackId);

        // 显式为角色 A 授权后立即激活；角色 B 仍回退官方包。
        Assert.NotNull(lifecycle.AuthorizeDraft("my-snowcloak-draft", [ContentPackRoles.Flow], CharA));
        runtime.Refresh(ContentPackChangeReason.AuthorizationChanged);
        Assert.True(runtime.TryResolve("d26snowcloak", ContentPackRoles.Flow, "default", sourceId: null, out var charARes, out _));
        Assert.Equal("my-snowcloak-draft", charARes!.PackId);
        Assert.Contains("Draft Flow", File.ReadAllText(charARes.AbsolutePath));

        charIdProvider.Current = CharB;
        runtime.Refresh(ContentPackChangeReason.CharacterChanged);
        Assert.True(runtime.TryResolve("d26snowcloak", ContentPackRoles.Flow, "default", sourceId: null, out var charBRes, out _));
        Assert.Equal("_official", charBRes!.PackId);
    }

    [Fact]
    public void ExportWorkspaceToPackBundleProducesDeterministicValidPackV2ExcludesArtifactsAndInstallsCleanly()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("ws-export-pack");
        var workspaceDir = Path.Combine(temp.Path, "StudioWorkspace", "default");
        var flowDir = Path.Combine(workspaceDir, "duties", "d26snowcloak");
        var timelineDir = Path.Combine(workspaceDir, "duties", "m10s", "timeline");
        var jobDir = Path.Combine(timelineDir, "jobs", "ai.bard");
        Directory.CreateDirectory(flowDir);
        Directory.CreateDirectory(jobDir);
        ContentPackTestFixtures.WriteFile(workspaceDir, "duties/m10s/scripts/Encounter.cs", "// Script group");

        var flowJson = """
            {
              "schemaVersion": 1,
              "territoryId": 1062,
              "contentFinderConditionId": 27,
              "dutyKey": "d26snowcloak",
              "displayName": "Exported Snowcloak",
              "nodes": []
            }
            """;
        File.WriteAllText(Path.Combine(flowDir, "flow.json"), flowJson, new UTF8Encoding(false));
        // 写入应被排除的备份/临时/录制样本/隐藏文件。
        File.WriteAllText(Path.Combine(flowDir, "flow.json.bak.20260101"), "backup");
        File.WriteAllText(Path.Combine(flowDir, "1062.recording.json"), "{}");
        File.WriteAllText(Path.Combine(flowDir, "recording.json"), "{}");
        File.WriteAllText(Path.Combine(flowDir, "scratch.tmp"), "tmp");
        File.WriteAllText(Path.Combine(flowDir, ".hidden"), "hidden");

        // 同时放入一个高难副本（encounterAxis + jobAxis + 折叠脚本）验证 L1/L2 分片与无 jobScript 角色。
        File.WriteAllText(Path.Combine(timelineDir, "encounter.json"), """
            {
              "schemaVersion": 4,
              "id": "m10s",
              "territoryId": 1327,
              "contentId": 1080,
              "schedule": {
                "lengthMs": 10000,
                "phaseGraph": {
                  "phases": [
                    { "id": "p1", "transitions": [] }
                  ]
                }
              }
            }
            """, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(jobDir, "m10s.job.json"), """
            {
              "schemaVersion": 4,
              "id": "bard-m10s",
              "encounterId": "m10s",
              "acrId": "ai.bard",
              "encounterHash": "0123456789abcdef",
              "scripts": [ "P01_P1.cs" ]
            }
            """, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(jobDir, "P01_P1.cs"), "plan.Phases(\"p1\");\n", new UTF8Encoding(false));

        // 拒绝保留 id：local 与 _official。
        var localRejected = ContentPackWorkspacePublisher.ExportWorkspaceToPackBundle(
            workspaceDir, "local", "1.0.0", "local", null, Path.Combine(temp.Path, "out-local"), exportAsZip: false);
        Assert.False(localRejected.Succeeded);

        var officialRejected = ContentPackWorkspacePublisher.ExportWorkspaceToPackBundle(
            workspaceDir, "_official", "1.0.0", "_official", null, Path.Combine(temp.Path, "out-official"), exportAsZip: false);
        Assert.False(officialRejected.Succeeded);

        // 两次导出目录结果字节确定。
        var outDir1 = Path.Combine(temp.Path, "export-1");
        var outDir2 = Path.Combine(temp.Path, "export-2");
        var exp1 = ContentPackWorkspacePublisher.ExportWorkspaceToPackBundle(
            workspaceDir, "community-pack", "1.2.3", "community", "Community Pack", outDir1, exportAsZip: false);
        var exp2 = ContentPackWorkspacePublisher.ExportWorkspaceToPackBundle(
            workspaceDir, "community-pack", "1.2.3", "community", "Community Pack", outDir2, exportAsZip: false);

        Assert.True(exp1.Succeeded, exp1.Error);
        Assert.True(exp2.Succeeded, exp2.Error);
        Assert.Equal(4, exp1.EntryCount);
        Assert.Equal(exp1.PackHash, exp2.PackHash);
        Assert.Equal(
            File.ReadAllBytes(Path.Combine(outDir1, "pack.json")),
            File.ReadAllBytes(Path.Combine(outDir2, "pack.json")));

        // 验证 Pack v2 物理布局、L1/L2 索引与无旧 jobScript 角色。
        Assert.True(File.Exists(Path.Combine(outDir1, "index", "duties", "bucket-global.index.json")));
        Assert.True(File.Exists(Path.Combine(outDir1, "index", "duties", "m10s.index.json")));
        Assert.True(File.Exists(Path.Combine(outDir1, "index", "timeline", "m10s", "ai.bard.shard.json")));
        var shardJson = File.ReadAllText(Path.Combine(outDir1, "index", "timeline", "m10s", "ai.bard.shard.json"));
        Assert.DoesNotContain("\"jobScript\"", shardJson, StringComparison.Ordinal);
        Assert.Contains("\"files\"", shardJson, StringComparison.Ordinal);
        Assert.Contains("\"p1\"", shardJson, StringComparison.Ordinal);

        // 确认备份/临时/录制样本/隐藏文件均被排除。
        Assert.False(File.Exists(Path.Combine(outDir1, "duties", "d26snowcloak", "flow.json.bak.20260101")));
        Assert.False(File.Exists(Path.Combine(outDir1, "duties", "d26snowcloak", "1062.recording.json")));
        Assert.False(File.Exists(Path.Combine(outDir1, "duties", "d26snowcloak", "recording.json")));
        Assert.False(File.Exists(Path.Combine(outDir1, "duties", "d26snowcloak", "scratch.tmp")));
        Assert.False(File.Exists(Path.Combine(outDir1, "duties", "d26snowcloak", ".hidden")));

        // 导出目录可直接通过 Pack v2 校验与生命周期安装。
        var validation = ContentPackValidator.Validate(outDir1, new ContentPackRoots(outDir1), expectedSourceId: "community");
        Assert.True(validation.IsValid, string.Join("; ", validation.Issues.Select(static i => i.Format())));
        Assert.Equal("aeassist4-content-pack-v2", validation.Schema);
        Assert.Equal(2, validation.SchemaVersion);
        Assert.Equal(1327u, Assert.Single(validation.Entries, e => e.Role == ContentPackRoles.EncounterScript).TerritoryId);

        var packsRoot = Path.Combine(temp.Path, "install-packs");
        using var lifecycle = new ContentPackLifecycleService(packsRoot);
        var install = lifecycle.InstallPack(outDir1);
        Assert.True(install.Succeeded, install.Error);

        // 导出 .zip 并核验内容。
        var zipPath = Path.Combine(temp.Path, "community-pack-1.2.3.zip");
        var zipExport = ContentPackWorkspacePublisher.ExportWorkspaceToPackBundle(
            workspaceDir, "community-pack", "1.2.3", "community", "Community Pack", zipPath, exportAsZip: true);
        Assert.True(zipExport.Succeeded, zipExport.Error);
        Assert.True(File.Exists(zipPath));

        using var archive = ZipFile.OpenRead(zipPath);
        var entryNames = archive.Entries.Select(static e => e.FullName).ToArray();
        Assert.Contains("pack.json", entryNames);
        Assert.Contains("duties/d26snowcloak/flow.json", entryNames);
        Assert.Contains("index/duties/bucket-global.index.json", entryNames);
        Assert.Contains("index/duties/m10s.index.json", entryNames);
        Assert.Contains("index/timeline/m10s/ai.bard.shard.json", entryNames);
        Assert.DoesNotContain(entryNames, static n => n.Contains(".bak.", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(entryNames, static n => n.EndsWith(".recording.json", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void LegacyLocalPacksMigrationMovesLegacyFoldersWithoutTouchingValidDraftsOrOverwriting()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("ws-legacy-migrate");
        var packsRoot = Path.Combine(temp.Path, "Packs");
        var workspaceDir = Path.Combine(temp.Path, "StudioWorkspace");

        // 1) 仅有合法本地稿时，不应误判为旧版自由目录。
        var draftDir = Path.Combine(packsRoot, "local", "my-draft");
        Directory.CreateDirectory(Path.Combine(draftDir, "files", "bundle", "duties", "d26snowcloak"));
        File.WriteAllText(Path.Combine(draftDir, "draft.json"), """{"draftId":"my-draft","basePackId":"_official","baseVersion":"1.0.0","baseHash":"abc","files":[]}""");
        File.WriteAllText(Path.Combine(draftDir, "files", "bundle", "duties", "d26snowcloak", "flow.json"), "draft-flow");

        Assert.False(LegacyLocalPacksMigration.HasLegacyLocalFolders(packsRoot));

        // 2) 创建旧版 Packs/local/duties 与 Packs/local/timeline。
        var legacyDutiesFlow = Path.Combine(packsRoot, "local", "duties", "flows", "9991.flow.json");
        var legacyDutiesConflict = Path.Combine(packsRoot, "local", "duties", "flows", "9992.flow.json");
        var legacyTimeline = Path.Combine(packsRoot, "local", "timeline", "encounters", "1327", "m10s.encounter.json");
        Directory.CreateDirectory(Path.GetDirectoryName(legacyDutiesFlow)!);
        Directory.CreateDirectory(Path.GetDirectoryName(legacyTimeline)!);
        File.WriteAllText(legacyDutiesFlow, "legacy-flow-9991");
        File.WriteAllText(legacyDutiesConflict, "legacy-flow-9992-src");
        File.WriteAllText(legacyTimeline, "legacy-timeline-m10s");

        // 在迁移目标预置同名冲突文件，验证绝不覆盖。
        var existingDest = Path.Combine(workspaceDir, "migrated-local", "duties", "flows", "9992.flow.json");
        Directory.CreateDirectory(Path.GetDirectoryName(existingDest)!);
        File.WriteAllText(existingDest, "existing-dest-content");

        Assert.True(LegacyLocalPacksMigration.HasLegacyLocalFolders(packsRoot));

        var result = LegacyLocalPacksMigration.MigrateLegacyLocalFolders(packsRoot, workspaceDir);
        Assert.True(result.Migrated);
        Assert.Equal(2, result.MovedFileCount);
        Assert.Equal(1, result.SkippedFileCount);

        // 验证已迁移文件到达目标、冲突文件保留原样、合法草稿完全未被触碰。
        Assert.Equal("legacy-flow-9991", File.ReadAllText(Path.Combine(workspaceDir, "migrated-local", "duties", "flows", "9991.flow.json")));
        Assert.Equal("legacy-timeline-m10s", File.ReadAllText(Path.Combine(workspaceDir, "migrated-local", "timeline", "encounters", "1327", "m10s.encounter.json")));
        Assert.Equal("existing-dest-content", File.ReadAllText(existingDest));
        Assert.Equal("legacy-flow-9992-src", File.ReadAllText(legacyDutiesConflict));
        Assert.True(File.Exists(Path.Combine(draftDir, "draft.json")));
        Assert.Equal("draft-flow", File.ReadAllText(Path.Combine(draftDir, "files", "bundle", "duties", "d26snowcloak", "flow.json")));
    }

    [Fact]
    public void PublishWorkspaceToDraftReplacesAtomicallyAndRemovesStaleFiles()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("ws-atomic-draft");
        var officialDir = Path.Combine(temp.Path, "install", "Packs", "_official");
        var packsRoot = Path.Combine(temp.Path, "data", "Packs");
        Directory.CreateDirectory(packsRoot);

        var flowRel = "duties/d26snowcloak/flow.json";
        var sha = ContentPackTestFixtures.WriteFile(officialDir, flowRel, """{"schemaVersion":1,"territoryId":1062,"contentFinderConditionId":27,"dutyKey":"d26snowcloak","nodes":[]}""");
        var entry = ContentPackTestFixtures.Entry("d26snowcloak", ContentPackRoles.Flow, "default", "bundle", flowRel, sha, e =>
        {
            e["territoryId"] = 1062u;
            e["cfcId"] = 27u;
        });
        ContentPackTestFixtures.WritePackV2(officialDir, "_official", "official", "_official", [entry], "1.0.0");

        using var lifecycle = new ContentPackLifecycleService(packsRoot, officialDir);

        var first = ContentPackWorkspacePublisher.PublishWorkspaceToDraft(
            lifecycle,
            "_official",
            "atomic-draft",
            [("bundle", flowRel, "v1"), ("bundle", "duties/stale/flow.json", "stale")]);
        Assert.True(first.Succeeded, first.Error);
        var stalePath = Path.Combine(first.DraftDirectory!, "files", "bundle", "duties", "stale", "flow.json");
        Assert.True(File.Exists(stalePath));

        var second = ContentPackWorkspacePublisher.PublishWorkspaceToDraft(
            lifecycle,
            "_official",
            "atomic-draft",
            [("bundle", flowRel, "v2")]);
        Assert.True(second.Succeeded, second.Error);
        Assert.False(File.Exists(stalePath));
        Assert.Equal("v2", File.ReadAllText(Path.Combine(second.DraftDirectory!, "files", "bundle", flowRel.Replace('/', Path.DirectorySeparatorChar))));
        Assert.Empty(Directory.EnumerateDirectories(lifecycle.LocalDraftsRoot, ".staging-*"));
        Assert.Empty(Directory.EnumerateDirectories(lifecycle.LocalDraftsRoot, ".backup-*"));
    }

    [Fact]
    public void ExportWorkspaceToPackBundleRejectsJobScriptPathTraversalWithoutReadingOutsideRoot()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("ws-export-traversal");
        var secretPath = Path.Combine(temp.Path, "secret.cs");
        File.WriteAllText(secretPath, "plan.Phases(\"LEAKED_SECRET\");");

        var workspaceDir = Path.Combine(temp.Path, "StudioWorkspace", "default");
        var jobDir = Path.Combine(workspaceDir, "duties", "enc-test", "timeline", "jobs", "ai.bard");
        Directory.CreateDirectory(jobDir);
        var jobJson = """
            {
              "schemaVersion": 4,
              "id": "bard-test",
              "encounterId": "enc-test",
              "acrId": "ai.bard",
              "encounterHash": "0123456789abcdef",
              "scripts": ["../../../../../../secret.cs"]
            }
            """;
        File.WriteAllText(Path.Combine(jobDir, "enc-test.job.json"), jobJson, new UTF8Encoding(false));

        var outDir = Path.Combine(temp.Path, "out-traversal");
        var result = ContentPackWorkspacePublisher.ExportWorkspaceToPackBundle(
            workspaceDir, "safe-pack", "1.0.0", "safe", null, outDir, exportAsZip: false);

        Assert.False(result.Succeeded);
        Assert.False(Directory.Exists(outDir));
        Assert.DoesNotContain(result.ValidationErrors, static e => e.Contains("LEAKED_SECRET", StringComparison.Ordinal));
    }

    private sealed class StubCharacterIdentity(ulong initial) : ICharacterIdentityProvider
    {
        private ulong _current = initial;

        public ulong Current
        {
            get => _current;
            set
            {
                var prev = _current;
                _current = value;
                if (prev != value)
                    CharacterChanged?.Invoke(prev, value);
            }
        }

        public ulong CurrentContentId => _current;
        public bool IsLoggedIn => _current != 0UL;
        public event Action<ulong, ulong>? CharacterChanged;
    }
}
