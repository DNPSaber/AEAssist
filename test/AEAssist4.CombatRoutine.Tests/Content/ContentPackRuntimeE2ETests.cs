using System.Text.Json.Nodes;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.ContentPacks;
using AEAssist4.Framework;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Content;

/// <summary>
/// B7 内容包运行时端到端验收（Pack v2 适配）：
/// 覆盖完整生命周期（安装→按角色授权→激活→升级失效→重授→撤权→卸载保稿→Rebase 清权→回退官方）、
/// 多源歧义回退与显式消解、source-selections.json 持久化与损坏备份、
/// 角色隔离（切换/登出）、临时回放不落盘、损坏授权备份 fail-closed、
/// v1 全局授权不自动迁移、多文件草稿与刷新前订阅，以及官方包 Pack v2 惰性分片零预加载。
/// </summary>
[Collection(ContentPackLocatorCollection.Name)]
public sealed class ContentPackRuntimeE2ETests
{
    private const ulong CharA = 0x0000_0000_0000_1001UL;
    private const ulong CharB = 0x0000_0000_0000_2002UL;
    private const string StrategyRel = "m10s/strategies.json";
    private const string StrategyBundle = "duties/" + StrategyRel;

    private static string CreatePackSource(
        ContentPackTestFixtures.TempDirectory temp,
        string dirName,
        string packId,
        string version,
        string strategyJson,
        string? sourceId = null,
        string origin = "managed")
    {
        var sourceDir = Path.Combine(temp.Path, dirName);
        var dutiesRoot = Path.Combine(sourceDir, "duties");
        Directory.CreateDirectory(dutiesRoot);
        var sha = ContentPackTestFixtures.WriteFile(dutiesRoot, StrategyRel, strategyJson);
        var entries = new[]
        {
            ContentPackTestFixtures.Entry("m10s", ContentPackRoles.Strategy, "default", "bundle", StrategyBundle, sha, e =>
            {
                e["strategyId"] = "default";
                e["sourceId"] = sourceId ?? packId;
            }),
        };
        ContentPackTestFixtures.WritePackV2(sourceDir, packId, origin, sourceId ?? packId, entries, version, forceDutyIndex: true);
        return sourceDir;
    }

    private static (string PacksRoot, string OfficialDir) CreateIsolatedRoots(ContentPackTestFixtures.TempDirectory temp)
    {
        var officialParent = Path.Combine(temp.Path, "bundled", "Packs");
        var officialDir = Path.Combine(officialParent, "_official");
        Directory.CreateDirectory(Path.Combine(officialDir, "duties"));
        var sha = ContentPackTestFixtures.WriteFile(Path.Combine(officialDir, "duties"), StrategyRel, "{\"strategies\":[{\"strategyId\":\"default\",\"tag\":\"official\"}]}");
        var entries = new[]
        {
            ContentPackTestFixtures.Entry("m10s", ContentPackRoles.Strategy, "default", "bundle", StrategyBundle, sha, e =>
            {
                e["strategyId"] = "default";
                e["sourceId"] = "_official";
            }),
        };
        ContentPackTestFixtures.WritePackV2(officialDir, "_official", "official", "_official", entries, "1.0.0", forceDutyIndex: true);

        var packsRoot = Path.Combine(temp.Path, "user", "Packs");
        Directory.CreateDirectory(packsRoot);
        return (packsRoot, officialDir);
    }

    [Fact]
    public void OfficialResolverStaysLazyWithZeroShardLoadsOnSnapshotBuild()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("e2e-lazy-v2");
        var (packsRoot, officialDir) = CreateIsolatedRoots(temp);
        using var lifecycle = new ContentPackLifecycleService(packsRoot, officialDir);
        using var runtime = new ContentPackRuntimeService(lifecycle);

        var snapshot = runtime.Current;
        Assert.True(snapshot.HasOfficialPack);
        Assert.NotNull(snapshot.OfficialResolver);
        Assert.Equal(ContentPackValidationMode.IndexOnly, snapshot.OfficialResolver!.ValidationMode);
        Assert.Equal(0, snapshot.OfficialResolver.LoadedShardCount);
        Assert.True(snapshot.OfficialResolver.DeclaredShardCount > 0);

        // 仅在真正解析 m10s 时才按需加载对应 1 个 L1。
        Assert.True(runtime.TryResolve("m10s", ContentPackRoles.Strategy, "default", null, out var entry, out _));
        Assert.Equal(ContentPackOriginKind.Official, entry!.OriginKind);
        Assert.Equal(1, snapshot.OfficialResolver.LoadedShardCount);

        // Refresh() 重建快照也不得预加载 L1/L2。
        var refreshed = runtime.Refresh();
        Assert.Equal(0, refreshed.OfficialResolver!.LoadedShardCount);
    }

    [Fact]
    public void ScriptOnlyOverlayWithoutATerritoryUsesTheOfficialDutyMapping()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("script-forecast-overlay");
        var packsRoot = Path.Combine(temp.Path, "Packs");
        var officialDir = ContentPackRoots.FromRepository(ContentAuditFixtures.FindRepoRoot()).BundleRoot;
        var world = new SimulatedCombatWorld();
        var client = new MockClientState(world);
        var player = new MockPlayerState(world) { ContentId = CharA };
        using var identity = new CharacterIdentityService(client, player);
        using var lifecycle = new ContentPackLifecycleService(packsRoot, officialDir);
        using var runtime = new ContentPackRuntimeService(lifecycle, identity);
        using var source = new ScriptForecastSource(runtime, dispatcher: null);
        const string key = "a10aquarius";
        const string directory = "duties/a10aquarius/scripts";
        const string file = directory + "/Replacement.cs";
        const string companion = "duties/a10aquarius/timeline/forecast.json";
        var dir = Path.Combine(temp.Path, "managed-overlay");
        var sha = ContentPackTestFixtures.WriteFile(dir, file, "public sealed class Replacement { }");
        var digest = ContentPackPathPolicy.ComputeScriptGroupHash([new ContentPackFile(file, sha)]);
        var script = ContentPackTestFixtures.Entry(key, ContentPackRoles.EncounterScript, "main", "bundle", directory, digest, e =>
        {
            e["scriptDirectory"] = directory;
            e["files"] = new JsonArray(new JsonObject { ["path"] = file, ["sha256"] = sha });
        });
        var id = ContentPackForecastBinding.ScriptId(key);
        var contentHash = ForecastCastProfile.ComputeContentHash([], [], [], [44444]);
        var revision = ContentPackForecastBinding.ScriptRevision(contentHash);
        var forecastSha = ContentPackTestFixtures.WriteFile(dir, companion, $$$"""
            {"schemaVersion":1,"dutyKey":"{{{key}}}","encounterId":"{{{id}}}","encounterHash":"{{{revision}}}",
             "coverage":[],"windows":[],"liveCasts":{"contentHash":"{{{contentHash}}}","knockback":[44444]}}
            """);
        var forecast = ContentPackTestFixtures.Entry(key, ContentPackRoles.Forecast, id, "bundle", companion, forecastSha, e =>
        {
            e["encounterId"] = id;
            e["encounterHash"] = revision;
        });
        ContentPackTestFixtures.WritePackV2(dir, "alternative", "managed", "alternative", [script, forecast]);
        var installed = lifecycle.InstallPack(dir);
        Assert.True(installed.Succeeded, installed.Error);
        source.Prepare(1248);
        Assert.Equal(ForecastWindowKind.Move, source.Current(1248)?.LiveCasts?.Classify(40650));
        Assert.NotNull(lifecycle.AuthorizePack("alternative", [ContentPackRoles.EncounterScript, ContentPackRoles.Forecast], CharA));
        Assert.Null(source.Current(1248));
        source.Prepare(1248);
        Assert.Equal(ForecastWindowKind.Move, source.Current(1248)?.LiveCasts?.Classify(44444));
        Assert.Equal(ForecastWindowKind.ObservedCast, source.Current(1248)?.LiveCasts?.Classify(40650));
        source.Prepare(uint.MaxValue);
        Assert.Null(source.Current(uint.MaxValue));
        Assert.True(lifecycle.UninstallPack("alternative"));
        source.Prepare(1248);
        Assert.Equal(ForecastWindowKind.Move, source.Current(1248)?.LiveCasts?.Classify(40650));
    }

    [Fact]
    public void FullLifecycleUpgradeRevokeUninstallAndRebaseWorkEndToEnd()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("e2e-lifecycle");
        var (packsRoot, officialDir) = CreateIsolatedRoots(temp);
        var world = new SimulatedCombatWorld();
        var client = new MockClientState(world);
        var player = new MockPlayerState(world) { ContentId = CharA };
        using var identity = new CharacterIdentityService(client, player);
        using var lifecycle = new ContentPackLifecycleService(packsRoot, officialDir);
        using var runtime = new ContentPackRuntimeService(lifecycle, identity);

        var reasons = new List<ContentPackChangeReason>();
        runtime.SnapshotChanged += (_, r) => reasons.Add(r);

        // 1. 初始仅官方生效。
        Assert.True(runtime.TryResolve("m10s", ContentPackRoles.Strategy, "default", null, out var official, out _));
        Assert.Equal(ContentPackOriginKind.Official, official!.OriginKind);
        Assert.Equal("_official", official.PackId);

        // 2. 安装 alpha v1：未授权前仍回退官方。
        var alphaV1 = CreatePackSource(temp, "alpha-v1", "alpha", "1.0.0", "{\"strategies\":[{\"strategyId\":\"default\",\"tag\":\"alpha-v1\"}]}");
        Assert.True(lifecycle.InstallPack(alphaV1).Succeeded);
        Assert.True(runtime.TryResolve("m10s", ContentPackRoles.Strategy, "default", null, out var beforeAuth, out _));
        Assert.Equal("_official", beforeAuth!.PackId);

        // 3. 为 CharA 授权 alpha v1：立即生效。
        Assert.NotNull(lifecycle.AuthorizePack("alpha", [ContentPackRoles.Strategy], CharA));
        Assert.True(runtime.TryResolve("m10s", ContentPackRoles.Strategy, "default", null, out var activeV1, out _));
        Assert.Equal(ContentPackOriginKind.Managed, activeV1!.OriginKind);
        Assert.Equal("alpha", activeV1.PackId);

        // 4. 保存并授权本地稿：草稿覆盖 alpha v1。
        Assert.NotNull(lifecycle.SaveLocalDraft("alpha", "draft-alpha", "bundle", StrategyBundle, "{\"strategies\":[{\"strategyId\":\"default\",\"tag\":\"draft-1\"}]}"));
        Assert.NotNull(lifecycle.AuthorizeDraft("draft-alpha", [ContentPackRoles.Strategy], CharA));
        Assert.True(runtime.TryResolve("m10s", ContentPackRoles.Strategy, "default", null, out var activeDraft, out _));
        Assert.Equal(ContentPackOriginKind.Draft, activeDraft!.OriginKind);
        Assert.Equal("draft-alpha", activeDraft.PackId);

        // 5. 升级 alpha v2：旧授权失效、草稿 Disabled、自动安全回退官方。
        var alphaV2 = CreatePackSource(temp, "alpha-v2", "alpha", "2.0.0", "{\"strategies\":[{\"strategyId\":\"default\",\"tag\":\"alpha-v2\"}]}");
        Assert.True(lifecycle.InstallPack(alphaV2).Succeeded);
        Assert.Equal(ContentPackDraftStatus.Disabled, lifecycle.GetDraftState("draft-alpha")!.Status);
        Assert.True(runtime.TryResolve("m10s", ContentPackRoles.Strategy, "default", null, out var afterUpgrade, out _));
        Assert.Equal(ContentPackOriginKind.Official, afterUpgrade!.OriginKind);

        // 6. RebaseLocalDraft：状态恢复 Active 但清空所有旧授权（未重新授权前仍回退官方）。
        var rebased = lifecycle.RebaseLocalDraft("draft-alpha", CharA);
        Assert.NotNull(rebased);
        Assert.Equal(ContentPackDraftStatus.Active, rebased!.Status);
        Assert.False(lifecycle.IsDraftRoleAuthorized("draft-alpha", ContentPackRoles.Strategy, CharA));
        Assert.True(runtime.TryResolve("m10s", ContentPackRoles.Strategy, "default", null, out var afterRebase, out _));
        Assert.Equal("_official", afterRebase!.PackId);

        // 7. 重新授权 v2 并随后撤权：立即回退官方。
        Assert.NotNull(lifecycle.AuthorizePack("alpha", [ContentPackRoles.Strategy], CharA));
        Assert.True(runtime.TryResolve("m10s", ContentPackRoles.Strategy, "default", null, out var reauthV2, out _));
        Assert.Equal("alpha", reauthV2!.PackId);
        Assert.True(lifecycle.RevokePack("alpha", CharA));
        Assert.True(runtime.TryResolve("m10s", ContentPackRoles.Strategy, "default", null, out var afterRevoke, out _));
        Assert.Equal("_official", afterRevoke!.PackId);

        // 8. 卸载 alpha：草稿文件保留但状态 Disabled。
        Assert.True(lifecycle.UninstallPack("alpha"));
        Assert.Equal(ContentPackDraftStatus.Disabled, lifecycle.GetDraftState("draft-alpha")!.Status);
        Assert.Contains(ContentPackChangeReason.PackChanged, reasons);
        Assert.Contains(ContentPackChangeReason.AuthorizationChanged, reasons);
        Assert.Contains(ContentPackChangeReason.DraftChanged, reasons);
    }

    [Fact]
    public void MultiSourceAmbiguityFallsBackToOfficialAndExplicitSourcePersists()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("e2e-ambig");
        var (packsRoot, officialDir) = CreateIsolatedRoots(temp);
        var world = new SimulatedCombatWorld();
        var client = new MockClientState(world);
        var player = new MockPlayerState(world) { ContentId = CharA };
        using var identity = new CharacterIdentityService(client, player);

        var srcA = CreatePackSource(temp, "src-aaa", "aaa-pack", "1.0.0", "{\"strategies\":[{\"strategyId\":\"default\",\"tag\":\"aaa\"}]}");
        var srcB = CreatePackSource(temp, "src-bbb", "bbb-pack", "1.0.0", "{\"strategies\":[{\"strategyId\":\"default\",\"tag\":\"bbb\"}]}");

        using (var lifecycle = new ContentPackLifecycleService(packsRoot, officialDir))
        using (var runtime = new ContentPackRuntimeService(lifecycle, identity))
        {
            Assert.True(lifecycle.InstallPack(srcA).Succeeded);
            Assert.True(lifecycle.InstallPack(srcB).Succeeded);
            Assert.NotNull(lifecycle.AuthorizePack("aaa-pack", [ContentPackRoles.Strategy], CharA));
            Assert.NotNull(lifecycle.AuthorizePack("bbb-pack", [ContentPackRoles.Strategy], CharA));

            // ≥2 个已授权受管包竞争同一键且未显式选择：记录 AmbiguousSources 并安全回退 _official（绝不按字母序选 aaa-pack）。
            var snapshot = runtime.Refresh();
            Assert.Single(snapshot.AmbiguousSources);
            Assert.True(runtime.TryResolve("m10s", ContentPackRoles.Strategy, "default", null, out var resolved, out var reason));
            Assert.Equal(ContentPackOriginKind.Official, resolved!.OriginKind);
            Assert.Equal("ambiguous-sources-fallback-official", reason);

            // 显式指定 bbb-pack 消解歧义并持久化至 source-selections.json。
            runtime.SelectSource("m10s", ContentPackRoles.Strategy, "default", "bbb-pack");
            Assert.Equal("bbb-pack", runtime.GetSelectedSource("m10s", ContentPackRoles.Strategy, "default"));
            Assert.True(runtime.TryResolve("m10s", ContentPackRoles.Strategy, "default", null, out var explicitPick, out _));
            Assert.Equal("bbb-pack", explicitPick!.PackId);
            Assert.Empty(runtime.Current.AmbiguousSources);
        }

        // 重启后 source-selections.json 仍生效。
        using (var restartedLifecycle = new ContentPackLifecycleService(packsRoot, officialDir))
        using (var restartedRuntime = new ContentPackRuntimeService(restartedLifecycle, identity))
        {
            Assert.True(restartedRuntime.TryResolve("m10s", ContentPackRoles.Strategy, "default", null, out var reloadedPick, out _));
            Assert.Equal("bbb-pack", reloadedPick!.PackId);
            Assert.Equal("bbb-pack", restartedRuntime.GetSelectedSource("m10s", ContentPackRoles.Strategy, "default"));
        }
    }

    [Fact]
    public void CorruptSourceSelectionsBackupAndFailClosed()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("e2e-corrupt-sel");
        var (packsRoot, officialDir) = CreateIsolatedRoots(temp);
        var selFile = Path.Combine(packsRoot, "source-selections.json");
        File.WriteAllText(selFile, "{ broken");

        using var lifecycle = new ContentPackLifecycleService(packsRoot, officialDir);
        using var runtime = new ContentPackRuntimeService(lifecycle);
        _ = runtime.Current;

        Assert.Contains(Directory.GetFiles(packsRoot, "source-selections.json.corrupt-*.bak"), _ => true);
        runtime.SelectSource("m10s", ContentPackRoles.Strategy, "default", "aaa-pack");
        Assert.Equal("{ broken", File.ReadAllText(selFile));
    }

    [Fact]
    public void CharacterIsolationAndLogoutImmediatelyDenyAndFallBackToOfficial()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("e2e-char-iso");
        var (packsRoot, officialDir) = CreateIsolatedRoots(temp);
        var world = new SimulatedCombatWorld();
        var client = new MockClientState(world);
        var player = new MockPlayerState(world) { ContentId = CharA };
        using var identity = new CharacterIdentityService(client, player);
        using var lifecycle = new ContentPackLifecycleService(packsRoot, officialDir);
        using var runtime = new ContentPackRuntimeService(lifecycle, identity);

        var src = CreatePackSource(temp, "src-iso", "iso-pack", "1.0.0", "{\"strategies\":[{\"strategyId\":\"default\",\"tag\":\"iso\"}]}");
        Assert.True(lifecycle.InstallPack(src).Succeeded);
        Assert.NotNull(lifecycle.AuthorizePack("iso-pack", [ContentPackRoles.Strategy], CharA));

        Assert.True(runtime.TryResolve("m10s", ContentPackRoles.Strategy, "default", null, out var charARes, out _));
        Assert.Equal("iso-pack", charARes!.PackId);

        // 切换到 CharB：立即拒绝 iso-pack 并回退 _official。
        player.ContentId = CharB;
        identity.SyncNow();
        Assert.Equal(CharB, runtime.Current.CharacterContentId);
        Assert.True(runtime.TryResolve("m10s", ContentPackRoles.Strategy, "default", null, out var charBRes, out _));
        Assert.Equal("_official", charBRes!.PackId);

        // 登出（ContentId = 0）：即使切回 CharA 但未登录也必须 fail-closed。
        player.ContentId = CharA;
        world.SetLoggedIn(false);
        client.RaiseLogout();
        Assert.Equal(0UL, runtime.Current.CharacterContentId);
        Assert.True(runtime.TryResolve("m10s", ContentPackRoles.Strategy, "default", null, out var loggedOutRes, out _));
        Assert.Equal("_official", loggedOutRes!.PackId);

        // 重新登录 CharA：自动恢复 iso-pack。
        world.SetLoggedIn(true);
        client.RaiseLogin();
        Assert.Equal(CharA, runtime.Current.CharacterContentId);
        Assert.True(runtime.TryResolve("m10s", ContentPackRoles.Strategy, "default", null, out var reloginRes, out _));
        Assert.Equal("iso-pack", reloginRes!.PackId);
    }

    [Fact]
    public void CorruptAuthorizationsBackupAndFailClosedAndV1DoesNotMigrate()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("e2e-corrupt");
        var (packsRoot, officialDir) = CreateIsolatedRoots(temp);
        var authFile = Path.Combine(packsRoot, "authorizations.json");

        // 1. 损坏 JSON：自动备份为 .corrupt-*.bak 并 fail-closed，且不被空表静默覆盖。
        File.WriteAllText(authFile, "{ not valid json");
        using (var lifecycle = new ContentPackLifecycleService(packsRoot, officialDir))
        {
            var src = CreatePackSource(temp, "src-corrupt", "c-pack", "1.0.0", "{\"strategies\":[{\"strategyId\":\"default\",\"tag\":\"c\"}]}");
            Assert.True(lifecycle.InstallPack(src).Succeeded);
            Assert.Null(lifecycle.GetAuthorization("c-pack", CharA));
            Assert.Null(lifecycle.AuthorizePack("c-pack", [ContentPackRoles.Strategy], CharA));
            Assert.Equal("{ not valid json", File.ReadAllText(authFile));
            Assert.Contains(Directory.GetFiles(packsRoot, "authorizations.json.corrupt-*.bak"), _ => true);
        }

        // 2. 旧版 v1 全局授权文件：绝不自动迁移给任何角色。
        File.WriteAllText(authFile, """
            {
              "schemaVersion": 1,
              "records": [
                { "packId": "c-pack", "version": "1.0.0", "contentHash": "abc", "roles": ["strategy"] }
              ]
            }
            """);
        using (var lifecycle = new ContentPackLifecycleService(packsRoot, officialDir))
        {
            Assert.Null(lifecycle.GetAuthorization("c-pack", CharA));
            Assert.Null(lifecycle.GetAuthorization("c-pack", CharB));
        }
    }

    [Fact]
    public void TemporaryReplayOverrideIsNonPersistentAcrossFreshInstances()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("e2e-replay-np");
        var (packsRoot, officialDir) = CreateIsolatedRoots(temp);
        var world = new SimulatedCombatWorld();
        var client = new MockClientState(world);
        var player = new MockPlayerState(world) { ContentId = CharA };
        using var identity = new CharacterIdentityService(client, player);

        using (var lifecycle = new ContentPackLifecycleService(packsRoot, officialDir))
        using (var runtime = new ContentPackRuntimeService(lifecycle, identity))
        {
            Assert.True(lifecycle.SetTemporaryReplayOverride("m10s", ContentPackRoles.Strategy, "default", "bundle", StrategyBundle, "{\"replay\":true}"));
            Assert.True(runtime.TryResolve("m10s", ContentPackRoles.Strategy, "default", null, out var ov, out _));
            Assert.Equal(ContentPackOriginKind.ReplayOverride, ov!.OriginKind);
        }

        using (var freshLifecycle = new ContentPackLifecycleService(packsRoot, officialDir))
        using (var freshRuntime = new ContentPackRuntimeService(freshLifecycle, identity))
        {
            Assert.True(freshRuntime.TryResolve("m10s", ContentPackRoles.Strategy, "default", null, out var restored, out _));
            Assert.Equal(ContentPackOriginKind.Official, restored!.OriginKind);
        }
    }

    [Fact]
    public void MultiFileDraftResolvesEachEntryToItsOwnFileAndRole()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("e2e-multifile-draft");
        var (packsRoot, officialDir) = CreateIsolatedRoots(temp);
        var world = new SimulatedCombatWorld();
        var client = new MockClientState(world);
        var player = new MockPlayerState(world) { ContentId = CharA };
        using var identity = new CharacterIdentityService(client, player);
        using var lifecycle = new ContentPackLifecycleService(packsRoot, officialDir);
        using var runtime = new ContentPackRuntimeService(lifecycle, identity);

        var sourceDir = Path.Combine(temp.Path, "src-multi");
        var dutiesRoot = Path.Combine(sourceDir, "duties");
        Directory.CreateDirectory(dutiesRoot);
        var s1Sha = ContentPackTestFixtures.WriteFile(dutiesRoot, "m10s/strategies.json", "{\"tag\":\"base-m10s-strat\"}");
        var s2Sha = ContentPackTestFixtures.WriteFile(dutiesRoot, "m11s/strategies.json", "{\"tag\":\"base-m11s-strat\"}");
        var w1Sha = ContentPackTestFixtures.WriteFile(dutiesRoot, "m10s/waymarks.json", "{\"mapId\":1071,\"tag\":\"base-m10s-wm\"}");
        ContentPackTestFixtures.WritePackV2(
            sourceDir,
            "multi-pack",
            "managed",
            "multi-pack",
            [
                ContentPackTestFixtures.Entry("m10s", ContentPackRoles.Strategy, "default", "bundle", "duties/m10s/strategies.json", s1Sha, e => e["strategyId"] = "default"),
                ContentPackTestFixtures.Entry("m11s", ContentPackRoles.Strategy, "default", "bundle", "duties/m11s/strategies.json", s2Sha, e => e["strategyId"] = "default"),
                ContentPackTestFixtures.Entry("m10s", ContentPackRoles.Waymark, "default", "bundle", "duties/m10s/waymarks.json", w1Sha, e =>
                {
                    e["strategyId"] = "default";
                    e["mapId"] = 1071;
                }),
            ],
            "1.0.0",
            forceDutyIndex: true);

        Assert.True(lifecycle.InstallPack(sourceDir).Succeeded);
        Assert.NotNull(lifecycle.AuthorizePack("multi-pack", [ContentPackRoles.Strategy, ContentPackRoles.Waymark], CharA));

        Assert.NotNull(lifecycle.SaveLocalDraft("multi-pack", "multi-draft", "bundle", "duties/m10s/strategies.json", "{\"tag\":\"draft-m10s-strat\"}"));
        Assert.NotNull(lifecycle.SaveLocalDraft("multi-pack", "multi-draft", "bundle", "duties/m11s/strategies.json", "{\"tag\":\"draft-m11s-strat\"}"));
        Assert.NotNull(lifecycle.SaveLocalDraft("multi-pack", "multi-draft", "bundle", "duties/m10s/waymarks.json", "{\"mapId\":1071,\"tag\":\"draft-m10s-wm\"}"));
        Assert.NotNull(lifecycle.AuthorizeDraft("multi-draft", [ContentPackRoles.Strategy, ContentPackRoles.Waymark], CharA));

        Assert.True(runtime.TryResolve("m10s", ContentPackRoles.Strategy, "default", null, out var m10sStrat, out _));
        Assert.True(runtime.TryResolve("m11s", ContentPackRoles.Strategy, "default", null, out var m11sStrat, out _));
        Assert.True(runtime.TryResolve("m10s", ContentPackRoles.Waymark, "default", null, out var m10sWm, out _));

        Assert.Equal(ContentPackOriginKind.Draft, m10sStrat!.OriginKind);
        Assert.Equal(ContentPackOriginKind.Draft, m11sStrat!.OriginKind);
        Assert.Equal(ContentPackOriginKind.Draft, m10sWm!.OriginKind);

        Assert.Contains("draft-m10s-strat", File.ReadAllText(m10sStrat.AbsolutePath));
        Assert.Contains("draft-m11s-strat", File.ReadAllText(m11sStrat.AbsolutePath));
        Assert.Contains("draft-m10s-wm", File.ReadAllText(m10sWm.AbsolutePath));

        // 撤销草稿的 waymark 角色后，两份 strategy 草稿保持生效，waymark 回退至基包。
        Assert.True(lifecycle.RevokeRole("multi-draft", ContentPackRoles.Waymark, CharA));
        Assert.True(runtime.TryResolve("m10s", ContentPackRoles.Strategy, "default", null, out var s1After, out _));
        Assert.True(runtime.TryResolve("m11s", ContentPackRoles.Strategy, "default", null, out var s2After, out _));
        Assert.True(runtime.TryResolve("m10s", ContentPackRoles.Waymark, "default", null, out var wmAfter, out _));
        Assert.Equal(ContentPackOriginKind.Draft, s1After!.OriginKind);
        Assert.Equal(ContentPackOriginKind.Draft, s2After!.OriginKind);
        Assert.Equal(ContentPackOriginKind.Managed, wmAfter!.OriginKind);
        Assert.Contains("base-m10s-wm", File.ReadAllText(wmAfter.AbsolutePath));
    }

    [Fact]
    public void RefreshBeforeCurrentStillSubscribesToCharacterAndLifecycleEvents()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("e2e-refresh-first");
        var (packsRoot, officialDir) = CreateIsolatedRoots(temp);
        var world = new SimulatedCombatWorld();
        var client = new MockClientState(world);
        var player = new MockPlayerState(world) { ContentId = CharA };
        using var identity = new CharacterIdentityService(client, player);
        using var lifecycle = new ContentPackLifecycleService(packsRoot, officialDir);
        using var runtime = new ContentPackRuntimeService(lifecycle, identity);

        var reasons = new List<ContentPackChangeReason>();
        runtime.SnapshotChanged += (_, r) => reasons.Add(r);

        // 在首次读取 Current 之前先调用 Refresh()（如 CombatReplay 路径）。
        _ = runtime.Refresh(ContentPackChangeReason.ReplayOverrideChanged);
        reasons.Clear();

        var src = CreatePackSource(temp, "src-rf", "rf-pack", "1.0.0", "{\"strategies\":[{\"strategyId\":\"default\",\"tag\":\"rf\"}]}");
        Assert.True(lifecycle.InstallPack(src).Succeeded);
        Assert.NotNull(lifecycle.AuthorizePack("rf-pack", [ContentPackRoles.Strategy], CharA));

        Assert.Contains(ContentPackChangeReason.PackChanged, reasons);
        Assert.Contains(ContentPackChangeReason.AuthorizationChanged, reasons);
        Assert.True(runtime.TryResolve("m10s", ContentPackRoles.Strategy, "default", null, out var resolvedA, out _));
        Assert.Equal("rf-pack", resolvedA!.PackId);

        player.ContentId = CharB;
        identity.SyncNow();
        Assert.Contains(ContentPackChangeReason.CharacterChanged, reasons);
        Assert.True(runtime.TryResolve("m10s", ContentPackRoles.Strategy, "default", null, out var resolvedB, out _));
        Assert.Equal("_official", resolvedB!.PackId);
    }
}
