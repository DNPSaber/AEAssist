using System.Text.Json;
using System.Text.Json.Nodes;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.ContentPacks;
using AEAssist4.DutyFlow;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.OnlineData;
using AEAssist4.Framework.Services;
using AEAssist4.Mechanics;
using AEAssist4.Studio;
using Xunit;
using ContentPackTestFixtures = AEAssist4.CombatRoutine.Tests.Content.ContentPackTestFixtures;

namespace AEAssist4.CombatRoutine.Tests;

// 平台侧系统性修复回归测试：JSON 空元素/类型防护、安装器回滚与残留清理、持久化防覆盖、内容包缓存恢复与目录清理重试。
public sealed class PlatformSystemicFixesTests
{
    [Fact]
    public void DutyDataCatalogAndStrategyCatalogSkipNullEntriesWithoutDroppingValidData()
    {
        using var dir = new TemporaryDirectory();
        Directory.CreateDirectory(Path.Combine(dir.Path, "metadata"));
        Directory.CreateDirectory(Path.Combine(dir.Path, "strategies"));

        File.WriteAllText(Path.Combine(dir.Path, "manifest.json"), """
            {
              "schemaVersion": 1,
              "dutiesFile": "metadata/duties.json",
              "entries": [
                {
                  "dutyKey": "demo_duty",
                  "territoryId": 9001,
                  "contentFinderConditionId": 8001,
                  "strategiesFile": "strategies/demo.strategies.json"
                }
              ]
            }
            """);

        File.WriteAllText(Path.Combine(dir.Path, "metadata", "duties.json"), """
            {
              "duties": [
                null,
                {
                  "dutyKey": "demo_duty",
                  "territoryId": 9001,
                  "contentFinderConditionId": 8001,
                  "name": "Demo Duty"
                }
              ]
            }
            """);

        File.WriteAllText(Path.Combine(dir.Path, "strategies", "demo.strategies.json"), """
            {
              "strategies": [
                null,
                {
                  "strategyId": "game8",
                  "name": "Game8"
                }
              ]
            }
            """);

        var catalog = new DutyDataCatalog();
        var report = catalog.LoadFromDirectory(dir.Path);
        Assert.True(report.IsSuccess, string.Join(" | ", report.Errors));
        Assert.True(catalog.TryGetByDutyKey("demo_duty", out var bundle));
        Assert.Equal("Demo Duty", bundle.Metadata.Name);
        Assert.True(bundle.Strategies.HasStrategies);
        Assert.True(bundle.Strategies.TryGetProfile("game8", out var profile));
        Assert.Equal("demo_duty", profile.DutyKey);

        // 直接构造 DutyStrategyCatalog 也必须跳过 null 元素，避免抛出 NullReferenceException。
        var direct = new DutyStrategyCatalog([null!, new DutyStrategyProfile { StrategyId = "jp", DisplayName = "JP" }]);
        Assert.Single(direct.Profiles);
        Assert.True(direct.TryGetProfile("jp", out _));
    }

    [Fact]
    public void ContentPackValidatorAndResolverTolerateMalformedOverworldRegistry()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("overworld-null");
        var roots = ContentPackTestFixtures.CreateRoots(temp);
        var packDir = roots.BundleRoot;
        var strategySha = ContentPackTestFixtures.WriteFile(
            Path.Combine(packDir, "duties"),
            "strategies/demo.strategies.json",
            "{\"strategies\":[{\"strategyId\":\"default\"}]}");

        // overworld.json 含 null 元素时不应抛出 InvalidOperationException。
        ContentPackTestFixtures.WriteFile(
            Path.Combine(packDir, "duties"),
            "overworld/overworld.json",
            "{\"entries\":[null, 42, {\"entryKey\":\"fate_demo\"}]}");

        var entry = ContentPackTestFixtures.Entry(
            "demo",
            ContentPackRoles.Strategy,
            "default",
            "bundle",
            "duties/strategies/demo.strategies.json",
            strategySha,
            e => e["strategyId"] = "default");
        ContentPackTestFixtures.WritePackFile(
            packDir,
            ContentPackTestFixtures.PackDocument("alpha", "managed", "alpha", [entry], "1.0.0"));

        var validation = ContentPackValidator.Validate(packDir, roots);
        Assert.True(validation.IsValid, string.Join(" | ", validation.Issues.Select(i => i.Format())));

        var resolver = ContentPackResolver.Load([new ContentPackSource(packDir)]);
        Assert.True(resolver.IsOverworldDutyKey("fate_demo"));

        // 根节点为非对象（如 JSON 数组）也不应抛出未捕获异常。
        ContentPackTestFixtures.WriteFile(Path.Combine(packDir, "duties"), "overworld/overworld.json", "[]");
        var arrayValidation = ContentPackValidator.Validate(packDir, roots);
        Assert.True(arrayValidation.IsValid);
    }

    [Fact]
    public void ContentPackLifecycleToleratesMalformedJsonAndVerifiesDraftHashAndPrunesSafely()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("lifecycle-fixes");
        var packsRoot = Path.Combine(temp.Path, "packs");
        using var service = new ContentPackLifecycleService(packsRoot);

        // 非对象 pack.json 应返回失败结果而非抛 InvalidOperationException。
        var nonObjectSource = Path.Combine(temp.Path, "src-array");
        Directory.CreateDirectory(nonObjectSource);
        File.WriteAllText(Path.Combine(nonObjectSource, "pack.json"), "[]");
        var nonObjectInstall = service.InstallPack(nonObjectSource);
        Assert.False(nonObjectInstall.Succeeded);
        Assert.Contains("JSON object", nonObjectInstall.Error);

        // 含 null / 非对象条目的 authorizations.json 必须保留其余有效授权。
        Directory.CreateDirectory(packsRoot);
        File.WriteAllText(Path.Combine(packsRoot, "authorizations.json"), """
            {
              "schemaVersion": 1,
              "records": [
                null,
                123,
                { "packId": "alpha", "version": "1.0.0", "contentHash": "abc", "roles": [null, "strategy"] }
              ]
            }
            """);
        var auth = service.GetAuthorization("alpha");
        Assert.NotNull(auth);
        Assert.Equal(["strategy"], auth!.Roles.ToArray());

        // 含 null 条目和非字符串字段的 draft.json 不应抛出 InvalidOperationException。
        var brokenDraftDir = Path.Combine(packsRoot, "local", "broken-draft");
        Directory.CreateDirectory(brokenDraftDir);
        File.WriteAllText(Path.Combine(brokenDraftDir, "draft.json"), """
            {
              "draftId": 999,
              "basePackId": null,
              "baseVersion": true,
              "baseHash": [],
              "files": [null, "bad", { "root": "bundle", "path": "duties/a.json", "sha256": "deadbeef" }]
            }
            """);
        var brokenState = service.GetDraftState("broken-draft");
        Assert.NotNull(brokenState);
        Assert.Equal(ContentPackDraftStatus.Disabled, brokenState!.Status);

        // 正常安装 v1，验证非 IO 异常也会回滚旧包。
        var srcV1 = CreateManagedPackSource(temp, "src-v1", "alpha", "1.0.0", "{\"strategies\":[{\"strategyId\":\"default\",\"tag\":\"v1\"}]}");
        var srcV2 = CreateManagedPackSource(temp, "src-v2", "alpha", "2.0.0", "{\"strategies\":[{\"strategyId\":\"default\",\"tag\":\"v2\"}]}");
        Assert.True(service.InstallPack(srcV1).Succeeded);
        var failedNonIo = service.InstallPack(srcV2, beforeCommit: _ => throw new ArgumentException("non-io failure"));
        Assert.False(failedNonIo.Succeeded);
        Assert.Contains("rolled back", failedNonIo.Error);
        Assert.True(service.TryGetInstalledPackInfo("alpha", out var versionAfterRollback, out _, out _));
        Assert.Equal("1.0.0", versionAfterRollback);

        // 本地稿授权后若磁盘文件被篡改，TryResolveDraftFile 必须以 hash-mismatch 拒绝。
        var savedDraft = service.SaveLocalDraft("alpha", "edit-alpha", "bundle", "duties/strategies/demo.strategies.json", "{\"strategies\":[{\"strategyId\":\"default\",\"tag\":\"draft\"}]}");
        Assert.NotNull(savedDraft);
        Assert.NotNull(service.AuthorizeDraft("edit-alpha", [ContentPackRoles.Strategy]));
        Assert.True(service.TryResolveDraftFile("edit-alpha", ContentPackRoles.Strategy, "bundle", "duties/strategies/demo.strategies.json", out var draftPath, out _));
        File.WriteAllText(draftPath!, "tampered-after-authorization");
        Assert.False(service.TryResolveDraftFile("edit-alpha", ContentPackRoles.Strategy, "bundle", "duties/strategies/demo.strategies.json", out _, out var tamperReason));
        Assert.Equal("hash-mismatch", tamperReason);

        // PruneStaleFoldersBefore：清理过期 staging/trash 与已存在活跃包的旧 backup，但保留活跃包缺失时的唯一 backup。
        var oldTime = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var staleStaging = Path.Combine(packsRoot, ".staging", $"alpha-{Guid.NewGuid():N}");
        var staleTrash = Path.Combine(packsRoot, ".trash", $"alpha-{Guid.NewGuid():N}");
        var activePackBackup = Path.Combine(packsRoot, ".backups", $"alpha-{Guid.NewGuid():N}");
        var missingPackBackup = Path.Combine(packsRoot, ".backups", $"orphan-{Guid.NewGuid():N}");
        foreach (var d in new[] { staleStaging, staleTrash, activePackBackup, missingPackBackup })
        {
            Directory.CreateDirectory(d);
            Directory.SetLastWriteTimeUtc(d, oldTime);
        }

        service.PruneStaleFoldersBefore(oldTime.AddMinutes(10));
        Assert.False(Directory.Exists(staleStaging));
        Assert.False(Directory.Exists(staleTrash));
        Assert.False(Directory.Exists(activePackBackup));
        Assert.True(Directory.Exists(missingPackBackup));
    }

    [Fact]
    public void ContentPackLifecycleDoesNotClobberAuthorizationsWhenFileIsUnreadable()
    {
        if (OperatingSystem.IsLinux() && Environment.UserName == "root")
            return;

        using var temp = new ContentPackTestFixtures.TempDirectory("auth-lock");
        var packsRoot = Path.Combine(temp.Path, "packs");
        using var service = new ContentPackLifecycleService(packsRoot);
        var srcA = CreateManagedPackSource(temp, "src-a", "pack-a", "1.0.0", "{\"strategies\":[{\"strategyId\":\"default\"}]}");
        var srcB = CreateManagedPackSource(temp, "src-b", "pack-b", "1.0.0", "{\"strategies\":[{\"strategyId\":\"default\"}]}");
        Assert.True(service.InstallPack(srcA).Succeeded);
        Assert.True(service.InstallPack(srcB).Succeeded);
        Assert.NotNull(service.AuthorizePack("pack-a", [ContentPackRoles.Strategy]));

        var authFile = Path.Combine(packsRoot, "authorizations.json");
        var originalJson = File.ReadAllText(authFile);

        using (LockFileUnreadable(authFile))
        {
            Assert.Null(service.AuthorizePack("pack-b", [ContentPackRoles.Strategy]));
            Assert.False(service.RevokePack("pack-a"));
        }

        Assert.Equal(originalJson, File.ReadAllText(authFile));
        Assert.True(service.IsRoleAuthorized("pack-a", ContentPackRoles.Strategy));
    }

    [Fact]
    public void StudioToolsPruneStaleArtifactsKeepsBackupWhenActiveToolsAreMissing()
    {
        using var dir = new TemporaryDirectory();
        var dataRoot = Path.Combine(dir.Path, "data");
        var toolsDir = Path.Combine(dataRoot, "Tools");
        Directory.CreateDirectory(dataRoot);

        var oldTime = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var staleZip = Path.Combine(dataRoot, ".ae4-tools-aaaa.zip");
        var staleStage = Path.Combine(dataRoot, ".ae4-tools-stage-bbbb");
        var staleBackup = Path.Combine(dataRoot, ".ae4-tools-bak-cccc");
        File.WriteAllText(staleZip, "zip");
        Directory.CreateDirectory(staleStage);
        Directory.CreateDirectory(staleBackup);
        File.WriteAllText(Path.Combine(staleBackup, "marker.txt"), "keep-me");
        File.SetLastWriteTimeUtc(staleZip, oldTime);
        Directory.SetLastWriteTimeUtc(staleStage, oldTime);
        Directory.SetLastWriteTimeUtc(staleBackup, oldTime);

        // 活跃 Tools 目录缺失时：清理 zip 与 stage，但必须保留 backup 供恢复。
        StudioToolsService.PruneStaleArtifactsBefore(toolsDir, oldTime.AddMinutes(10));
        Assert.False(File.Exists(staleZip));
        Assert.False(Directory.Exists(staleStage));
        Assert.True(Directory.Exists(staleBackup));

        // 写入完整活跃安装后，过期 backup 才会被清理。
        Directory.CreateDirectory(Path.Combine(toolsDir, "TimelineSkills", "cli"));
        Directory.CreateDirectory(Path.Combine(toolsDir, "Studio"));
        File.WriteAllText(Path.Combine(toolsDir, "TimelineSkills", "cli", "AEAssist4.Timeline.Validator.dll"), "ok");
        File.WriteAllText(Path.Combine(toolsDir, "Studio", "AEAssist4.Studio.dll"), "ok");
        File.WriteAllText(Path.Combine(toolsDir, StudioToolsService.ManifestFileName), JsonSerializer.Serialize(new StudioToolsManifest
        {
            Version = "1.6.1",
            TimelineStudioEntry = "TimelineSkills/cli/AEAssist4.Timeline.Validator.dll",
            DutyFlowStudioEntry = "Studio/AEAssist4.Studio.dll",
        }));

        StudioToolsService.PruneStaleArtifactsBefore(toolsDir, oldTime.AddMinutes(10));
        Assert.False(Directory.Exists(staleBackup));
    }

    [Fact]
    public async Task EnemyAoeRecorderDoesNotOverwriteExistingFileWhenRestoreCannotReadIt()
    {
        if (OperatingSystem.IsLinux() && Environment.UserName == "root")
            return;

        using var dir = new TemporaryDirectory();
        var path = Path.Combine(dir.Path, "RecordedAoeActions.json");
        var effects = new StubEnemyEffects();
        var settings = new Configuration { RecordEnemyAoes = true };

        using (var initial = new EnemyAoeRecorder(effects, settings, static () => null, path))
        {
            await initial.Start();
            initial.UpdateSetting();
            initial.Observe(MakeAoeFrame(100, 400));
            effects.Enqueue(400, 150, [1, 2, 3, 4]);
            initial.Observe(MakeAoeFrame(200));
            Assert.Equal(400u, Assert.Single(initial.Recorded));
            await initial.DisposeAsync();
        }

        var persistedBefore = File.ReadAllText(path);

        using (LockFileUnreadable(path))
        {
            using var blocked = new EnemyAoeRecorder(effects, settings, static () => null, path);
            await blocked.Start();
            blocked.UpdateSetting();
            blocked.Observe(MakeAoeFrame(300, 500));
            effects.Enqueue(500, 350, [1, 2, 3, 4]);
            blocked.Observe(MakeAoeFrame(400));
            await blocked.DisposeAsync();
        }

        Assert.Equal(persistedBefore, File.ReadAllText(path));
    }

    [Fact]
    public void DeepDungeonAndQuestBattleCatalogsHandleExplicitNullCollections()
    {
        var dd = new DeepDungeonFloorCatalog();
        dd.LoadTrashCastsFromJson("{\"casts\": null}");
        dd.LoadTrapsFromJson("{\"revealedTrapOids\": null, \"bronzeChestOids\": null, \"badTraps\": null, \"trapsByTerritory\": null}");
        dd.LoadFloorsFromJson("{\"floors\": [null, {\"floorKey\": \"f1\", \"traps\": null}]}");
        Assert.Equal(0, dd.TotalFloorTrapCount);

        var qb = new QuestBattleDataCatalog();
        qb.LoadFromJson(
            "{\"schemaVersion\": 1, \"flows\": [null, {\"className\": \"Demo\", \"interactableIds\": null}]}",
            "{\"schemaVersion\": 1, \"actionIds\": null, \"statusIds\": null}");
        Assert.Single(qb.Flows);
    }

    [Fact]
    public void StudioWorkspaceToleratesNullTerritoryIdInLocalizedMetadata()
    {
        using var dir = new TemporaryDirectory();
        var packsDir = Path.Combine(dir.Path, "packs");
        var officialDuties = Path.Combine(packsDir, "_official", "duties");
        Directory.CreateDirectory(Path.Combine(officialDuties, "metadata"));
        File.WriteAllText(Path.Combine(officialDuties, "manifest.json"), """
            {
              "schemaVersion": 1,
              "dutiesFile": "metadata/duties.json",
              "entries": []
            }
            """);
        File.WriteAllText(Path.Combine(officialDuties, "metadata", "duties.json"), """
            {
              "duties": [
                null,
                {
                  "dutyKey": "demo",
                  "territoryId": null,
                  "localizedNames": { "en": "Demo EN", "zh-cn": "Demo ZH" }
                }
              ]
            }
            """);

        var workspace = new StudioWorkspace(new StudioOptions { PacksDirectory = packsDir });
        var names = workspace.GetLocalizedNames("demo", 0u);
        Assert.NotNull(names);
        Assert.Equal("Demo EN", names!["en"]);
    }

    [Fact]
    public void ContentPackLocatorRecoversWithoutTouchingManifestWhenMissingAssetIsRestored()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("locator-recovery");
        var roots = ContentPackTestFixtures.CreateRoots(temp);
        var packDir = roots.BundleRoot;
        const string stratContent = "{\"strategies\":[{\"strategyId\":\"default\"}]}";
        var stratRel = "strategies/demo.strategies.json";
        var stratSha = ContentPackTestFixtures.WriteFile(Path.Combine(packDir, "duties"), stratRel, stratContent);

        var entry = ContentPackTestFixtures.Entry(
            "demo",
            ContentPackRoles.Strategy,
            "default",
            "bundle",
            "duties/" + stratRel,
            stratSha,
            e => e["strategyId"] = "default");
        ContentPackTestFixtures.WritePackFile(
            packDir,
            ContentPackTestFixtures.PackDocument("alpha", "managed", "alpha", [entry], "1.0.0"));

        // 删除被引用的资产文件（不改 pack.json）：运行期 ContentPackLocator 使用 IndexOnly，索引加载零错误，
        // 仅在真正解析缺失条目时按需校验磁盘并报 pack-entry-invalid:FILE_NOT_FOUND。
        var stratFull = Path.Combine(packDir, "duties", "strategies", "demo.strategies.json");
        File.Delete(stratFull);
        ContentPackLocator.InvalidateCache();

        Assert.True(ContentPackLocator.TryCreate(packDir, out var resolver));
        Assert.False(resolver.IsEmpty);
        Assert.Empty(resolver.LoadIssues);
        Assert.Equal(ContentPackValidationMode.IndexOnly, resolver.ValidationMode);
        Assert.False(resolver.TryResolve("demo", ContentPackRoles.Strategy, "default", out var missing));
        Assert.Equal(ContentPackResolutionKind.NotFound, missing.Kind);
        Assert.Equal("pack-entry-invalid:FILE_NOT_FOUND", missing.Reason);

        // 仅恢复被引用资产文件（pack.json 时间戳与长度完全未变，且无需清缓存），下次解析必须立即恢复成功。
        ContentPackTestFixtures.WriteFile(Path.Combine(packDir, "duties"), stratRel, stratContent);
        Assert.True(ContentPackLocator.TryCreate(packDir, out var recoveredResolver));
        Assert.Same(resolver, recoveredResolver);
        Assert.True(recoveredResolver.TryResolve("demo", ContentPackRoles.Strategy, "default", out var resolution));
        Assert.Equal(ContentPackResolutionKind.Pack, resolution.Kind);
    }

    [Fact]
    public void EncounterHostDeepDungeonRulesSkipNullItemsAndNullNumericFields()
    {
        using var dir = new TemporaryDirectory();
        var dutiesDir = Path.Combine(dir.Path, "duties");
        Directory.CreateDirectory(Path.Combine(dutiesDir, "deepdungeon"));
        Directory.CreateDirectory(Path.Combine(dutiesDir, "metadata"));
        File.WriteAllText(Path.Combine(dutiesDir, "manifest.json"), """
            {
              "schemaVersion": 1,
              "dutiesFile": "metadata/duties.json",
              "entries": []
            }
            """);
        File.WriteAllText(Path.Combine(dutiesDir, "metadata", "duties.json"), "{\"duties\":[]}");
        File.WriteAllText(Path.Combine(dutiesDir, "deepdungeon", "trash-casts.json"), """
            {
              "casts": [
                null,
                { "actionId": null },
                { "actionId": 12345, "isGaze": true, "innerRadiusYalms": null, "outerRadiusYalms": 8.0, "knockbackDistanceYalms": null }
              ]
            }
            """);

        var config = new Configuration();
        config.Mechanics.CustomDutiesDirectory = dutiesDir;
        using var host = new EncounterHost(config);
        var report = host.ReloadCatalog();
        Assert.True(report.IsSuccess, string.Join(" | ", report.Errors));
    }

    private static string CreateManagedPackSource(
        ContentPackTestFixtures.TempDirectory temp,
        string dirName,
        string packId,
        string version,
        string strategyContent)
    {
        var sourceDir = Path.Combine(temp.Path, dirName);
        var dutiesRoot = Path.Combine(sourceDir, "duties");
        Directory.CreateDirectory(dutiesRoot);
        var sha = ContentPackTestFixtures.WriteFile(dutiesRoot, "strategies/demo.strategies.json", strategyContent);
        var entry = ContentPackTestFixtures.Entry(
            "demo",
            ContentPackRoles.Strategy,
            "default",
            "bundle",
            "duties/strategies/demo.strategies.json",
            sha,
            e => e["strategyId"] = "default");
        ContentPackTestFixtures.WritePackFile(
            sourceDir,
            ContentPackTestFixtures.PackDocument(packId, "managed", packId, [entry], version));
        return sourceDir;
    }

    private static IDisposable LockFileUnreadable(string path)
    {
        if (OperatingSystem.IsWindows())
            return File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var original = File.GetUnixFileMode(path);
        File.SetUnixFileMode(path, UnixFileMode.None);
        return new RestoreUnixMode(path, original);
    }

    private sealed class RestoreUnixMode(string path, UnixFileMode mode) : IDisposable
    {
        public void Dispose()
        {
            if (!OperatingSystem.IsWindows() && File.Exists(path))
                File.SetUnixFileMode(path, mode);
        }
    }

    private static CombatFrame MakeAoeFrame(long now, uint? casting = null) => default(CombatFrame) with
    {
        Header = new(now, 1, 1),
        Player = default(PlayerSnapshot) with { ObjectId = 1 },
        Encounter = default(EncounterSnapshot) with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress },
        Party = Enumerable.Range(1, 4).Select(id => default(AEAssist4.CombatRoutine.Contracts.PartyMemberSnapshot) with { ObjectId = (ulong)id }).ToArray(),
        Entities = new[] { default(EntitySnapshot) with { ObjectId = 20, IsHostile = true, IsCasting = casting.HasValue, CastActionId = casting } },
    };

    private sealed class StubEnemyEffects : IMemApiEnemyActionEffects
    {
        private readonly Queue<EnemyActionEffect> _effects = new();
        public bool CaptureActive { get; set; }
        public string? Start() => null;
        public void Stop() { CaptureActive = false; _effects.Clear(); }
        public bool TryRead(out EnemyActionEffect effect) => _effects.TryDequeue(out effect);
        public void Enqueue(uint action, long at, ulong[] targets, ulong caster = 20) => _effects.Enqueue(new(caster, action, at, targets));
        public string? StartDamageSampling() => null;
        public void StopDamageSampling() => DamageSamplingActive = false;
        public bool DamageSamplingActive { get; set; }
        public bool TryReadDamage(out EnemyActionDamage damage) { damage = default; return false; }
    }
}
