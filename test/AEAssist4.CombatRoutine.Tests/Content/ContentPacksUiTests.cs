using System.Text.Json.Nodes;
using AEAssist4.ContentPacks;
using AEAssist4.ContentPacks.UI;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Content;

/// <summary>
/// 内容包管理 UI 纯逻辑 ViewModel 验收：
/// 官方只读置顶、登出禁用授权、按角色授权/撤权、草稿停用与显式 Rebase 清空旧授权、
/// 多源歧义显式选择、临时回放覆写横幅与清除、旧版 local 目录告警与搜索过滤。
/// </summary>
public sealed class ContentPacksUiTests
{
    private const string StrategyRelPath = "m10s/strategies.json";
    private const string StrategyBundlePath = "duties/" + StrategyRelPath;
    private const ulong CharA = 0x1111222233334444UL;
    private const ulong CharB = 0xAAAABBBBCCCCDDDDUL;

    private static string CreatePackSource(
        ContentPackTestFixtures.TempDirectory temp,
        string dirName,
        string packId,
        string version,
        string content,
        string? sourceId = null,
        string origin = "managed")
    {
        var dir = Path.Combine(temp.Path, dirName);
        var duties = Path.Combine(dir, "duties");
        Directory.CreateDirectory(duties);
        Directory.CreateDirectory(Path.Combine(dir, "global"));
        Directory.CreateDirectory(Path.Combine(dir, "index"));
        var effSourceId = sourceId ?? packId;
        var sha = ContentPackTestFixtures.WriteFile(duties, StrategyRelPath, content);
        var entry = ContentPackTestFixtures.Entry("m10s", ContentPackRoles.Strategy, "default", "bundle", StrategyBundlePath, sha, e =>
        {
            e["strategyId"] = "default";
        });
        var dutyDesc = ContentPackTestFixtures.WriteDutyIndex(dir, packId, effSourceId, "m10s", [entry]);
        ContentPackTestFixtures.WritePackFile(
            dir,
            ContentPackTestFixtures.PackDocument(packId, origin, effSourceId, dutyIndexes: [dutyDesc], version: version));
        return dir;
    }

    private static string CreatePackWithJobAxisAndFoldedScript(
        ContentPackTestFixtures.TempDirectory temp,
        string dirName,
        string packId,
        string version)
    {
        var dir = Path.Combine(temp.Path, dirName);
        var duties = Path.Combine(dir, "duties");
        Directory.CreateDirectory(duties);
        Directory.CreateDirectory(Path.Combine(dir, "global"));
        Directory.CreateDirectory(Path.Combine(dir, "index"));

        const string encRel = "m10s/timeline/encounter.json";
        const string jobRel = "m10s/timeline/jobs/ai.bard/m10s.job.json";
        const string scriptRel = "m10s/timeline/jobs/ai.bard/P1.cs";
        const string encJson = "{\"schemaVersion\":4,\"id\":\"m10s\",\"territoryId\":1323,\"phases\":[{\"id\":\"p1\",\"name\":\"P1\"}]}";
        const string jobJson = "{\"schemaVersion\":4,\"id\":\"bard-m10s\",\"encounterId\":\"m10s\",\"acrId\":\"ai.bard\",\"scripts\":[\"P1.cs\"]}";
        const string scriptCs = "public sealed class P1Script {}";

        var encSha = ContentPackTestFixtures.WriteFile(duties, encRel, encJson);
        var jobSha = ContentPackTestFixtures.WriteFile(duties, jobRel, jobJson);
        var scriptSha = ContentPackTestFixtures.WriteFile(duties, scriptRel, scriptCs);

        var encEntry = ContentPackTestFixtures.Entry("m10s", ContentPackRoles.EncounterAxis, "m10s", "bundle", "duties/" + encRel, encSha, e =>
        {
            e["territoryId"] = 1323;
            e["cfcId"] = 1001;
            e["encounterId"] = "m10s";
            e["phaseIds"] = new JsonArray("p1");
        });
        var jobEntry = ContentPackTestFixtures.Entry("m10s", ContentPackRoles.JobAxis, "ai.bard", "bundle", "duties/" + jobRel, jobSha, e =>
        {
            e["territoryId"] = 1323;
            e["encounterId"] = "m10s";
            e["acrId"] = "ai.bard";
            e["axisId"] = "bard-m10s";
            e["encounterHash"] = new string('a', 16);
            e["files"] = new JsonArray(ContentPackTestFixtures.JobAxisFile("duties/" + scriptRel, scriptSha, "p1"));
        });

        var shardDesc = ContentPackTestFixtures.WriteJobShard(dir, packId, packId, "m10s", "ai.bard", [jobEntry]);
        var dutyDesc = ContentPackTestFixtures.WriteDutyIndex(
            dir,
            packId,
            packId,
            "m10s",
            [encEntry],
            jobShards: [shardDesc],
            territoryId: 1323,
            cfcId: 1001,
            encounterId: "m10s");
        ContentPackTestFixtures.WritePackFile(
            dir,
            ContentPackTestFixtures.PackDocument(packId, "managed", packId, dutyIndexes: [dutyDesc], version: version));
        return dir;
    }

    private sealed class FakeCharacterIdentity(ulong initialCid) : ICharacterIdentityProvider
    {
        private ulong _cid = initialCid;
        public ulong CurrentContentId => _cid;
        public bool IsLoggedIn => _cid != 0UL;
        public event Action<ulong, ulong>? CharacterChanged;

        public void Switch(ulong nextCid)
        {
            var prev = _cid;
            _cid = nextCid;
            CharacterChanged?.Invoke(prev, nextCid);
        }
    }

    [Fact]
    public void OfficialPinnedReadOnlyAndLoggedOutDisablesAuthorization()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("ui-official");
        var packsRoot = Path.Combine(temp.Path, "packs");
        var officialDir = CreatePackSource(temp, "official", "_official", "1.0.0", "{\"strategies\":[{\"v\":0}]}", "_official", "official");
        var managedSrc = CreatePackSource(temp, "managed-alpha", "alpha", "1.0.0", "{\"strategies\":[{\"v\":1}]}");

        using var lifecycle = new ContentPackLifecycleService(packsRoot, officialDir);
        Assert.True(lifecycle.InstallPack(managedSrc).Succeeded);

        var identity = new FakeCharacterIdentity(0UL);
        using var runtime = new ContentPackRuntimeService(lifecycle, identity);
        using var vm = new ContentPacksViewModel(runtime, installService: null, identity);

        Assert.True(vm.IsLoggedOut);
        Assert.False(vm.CanAuthorize);
        Assert.Equal(2, vm.InstalledPacks.Count);
        Assert.Equal("_official", vm.InstalledPacks[0].PackId);
        Assert.True(vm.InstalledPacks[0].IsOfficial);
        Assert.True(vm.InstalledPacks[0].IsReadOnly);
        Assert.False(vm.UninstallPack("_official"));
        Assert.False(vm.ApplyPackAuthorizations("alpha", [ContentPackRoles.Strategy]));

        // Login as CharA enables authorization
        identity.Switch(CharA);
        Assert.False(vm.IsLoggedOut);
        Assert.True(vm.CanAuthorize);
        Assert.True(vm.ApplyPackAuthorizations("alpha", [ContentPackRoles.Strategy]));
        Assert.True(lifecycle.IsRoleAuthorized("alpha", ContentPackRoles.Strategy, CharA));
        Assert.False(lifecycle.IsRoleAuthorized("alpha", ContentPackRoles.Strategy, CharB));

        // Revoke removes auth for CharA
        Assert.True(vm.RevokeAllPackAuthorizations("alpha"));
        Assert.False(lifecycle.IsRoleAuthorized("alpha", ContentPackRoles.Strategy, CharA));
    }

    [Fact]
    public void DraftDisableRebaseClearsAuthorizationsAndDeleteDraftWorks()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("ui-draft");
        var packsRoot = Path.Combine(temp.Path, "packs");
        var srcV1 = CreatePackSource(temp, "alpha-v1", "alpha", "1.0.0", "{\"strategies\":[{\"v\":1}]}");
        var srcV2 = CreatePackSource(temp, "alpha-v2", "alpha", "2.0.0", "{\"strategies\":[{\"v\":2}]}");

        using var lifecycle = new ContentPackLifecycleService(packsRoot);
        Assert.True(lifecycle.InstallPack(srcV1).Succeeded);
        Assert.NotNull(lifecycle.SaveLocalDraft("alpha", "draft-one", "bundle", StrategyBundlePath, "{\"strategies\":[{\"v\":9}]}"));
        Assert.NotNull(lifecycle.AuthorizeDraft("draft-one", [ContentPackRoles.Strategy], CharA));
        Assert.NotNull(lifecycle.AuthorizeDraft("draft-one", [ContentPackRoles.Strategy], CharB));

        // Upgrade base pack -> draft becomes Disabled (preserved)
        Assert.True(lifecycle.InstallPack(srcV2).Succeeded);

        var identity = new FakeCharacterIdentity(CharA);
        using var runtime = new ContentPackRuntimeService(lifecycle, identity);
        using var vm = new ContentPacksViewModel(runtime, installService: null, identity);

        var draft = Assert.Single(vm.Drafts);
        Assert.Equal(ContentPackDraftStatus.Disabled, draft.Status);
        Assert.Equal("base-pack-changed", draft.ReasonCode);
        Assert.True(draft.IsCompatibleWithCurrentBase);
        Assert.True(draft.CanRebase);

        // Explicit rebase updates binding and clears ALL character authorizations
        Assert.True(vm.RebaseDraft("draft-one"));
        var rebased = Assert.Single(vm.Drafts);
        Assert.Equal(ContentPackDraftStatus.Active, rebased.Status);
        Assert.False(lifecycle.IsDraftRoleAuthorized("draft-one", ContentPackRoles.Strategy, CharA));
        Assert.False(lifecycle.IsDraftRoleAuthorized("draft-one", ContentPackRoles.Strategy, CharB));

        // Delete draft removes folder and clears list
        Assert.True(vm.DeleteDraft("draft-one"));
        Assert.Empty(vm.Drafts);
        Assert.False(Directory.Exists(Path.Combine(lifecycle.LocalDraftsRoot, "draft-one")));
    }

    [Fact]
    public void AmbiguousSourcesSelectionReplayBannerLegacyDetectionAndSearchFilter()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("ui-conflict");
        var packsRoot = Path.Combine(temp.Path, "packs");
        var officialDir = CreatePackSource(temp, "official", "_official", "1.0.0", "{\"strategies\":[{\"v\":0}]}", "_official", "official");
        var srcA = CreatePackSource(temp, "alpha", "alpha", "1.0.0", "{\"strategies\":[{\"v\":1}]}", "src-a");
        var srcB = CreatePackSource(temp, "beta", "beta", "1.0.0", "{\"strategies\":[{\"v\":2}]}", "src-b");

        // Create non-empty legacy unmigrated folder without draft.json
        var legacyDutiesDir = Path.Combine(packsRoot, "local", "duties");
        Directory.CreateDirectory(legacyDutiesDir);
        File.WriteAllText(Path.Combine(legacyDutiesDir, "legacy.json"), "{}");

        using var lifecycle = new ContentPackLifecycleService(packsRoot, officialDir);
        Assert.True(lifecycle.InstallPack(srcA).Succeeded);
        Assert.True(lifecycle.InstallPack(srcB).Succeeded);
        Assert.NotNull(lifecycle.AuthorizePack("alpha", [ContentPackRoles.Strategy], CharA));
        Assert.NotNull(lifecycle.AuthorizePack("beta", [ContentPackRoles.Strategy], CharA));

        var identity = new FakeCharacterIdentity(CharA);
        using var runtime = new ContentPackRuntimeService(lifecycle, identity);
        using var vm = new ContentPacksViewModel(runtime, installService: null, identity);

        Assert.True(vm.HasLegacyLocalFolders);
        var conflict = Assert.Single(vm.Conflicts);
        Assert.Equal("m10s", conflict.DutyKey);
        Assert.Null(conflict.SelectedSourceId);

        // Explicit source selection resolves ambiguity
        vm.SelectSource("m10s", ContentPackRoles.Strategy, "default", "src-b");
        Assert.Empty(vm.Conflicts);
        Assert.True(runtime.TryResolve("m10s", ContentPackRoles.Strategy, "default", null, out var entry, out _));
        Assert.Equal("src-b", entry!.SourceId);

        // Temporary replay override banner & clear
        Assert.True(lifecycle.SetTemporaryReplayOverride("m10s", ContentPackRoles.Strategy, "default", "bundle", StrategyBundlePath, "{\"strategies\":[]}"));
        Assert.True(vm.HasTempReplayOverride);
        Assert.Equal(1, vm.TempReplayOverrideCount);
        vm.ClearTemporaryReplayOverrides();
        Assert.False(vm.HasTempReplayOverride);

        // Search filter narrows packs
        vm.SearchQuery = "beta";
        var filtered = Assert.Single(vm.InstalledPacks);
        Assert.Equal("beta", filtered.PackId);

        vm.SearchQuery = "nonexistent-pack";
        Assert.Empty(vm.InstalledPacks);
    }

    [Fact]
    public void JobAxisScriptsScopeIsIndependentAndOfficialCardStaysLazy()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("ui-jobaxis-scripts");
        var packsRoot = Path.Combine(temp.Path, "packs");
        var officialDir = CreatePackSource(temp, "official", "_official", "1.0.0", "{\"strategies\":[{\"v\":0}]}", "_official", "official");
        var jobPackDir = CreatePackWithJobAxisAndFoldedScript(temp, "jobpack", "jobpack", "1.0.0");

        using var lifecycle = new ContentPackLifecycleService(packsRoot, officialDir);
        var install = lifecycle.InstallPack(jobPackDir);
        Assert.True(install.Succeeded, install.Error);

        var identity = new FakeCharacterIdentity(CharA);
        using var runtime = new ContentPackRuntimeService(lifecycle, identity);
        using var vm = new ContentPacksViewModel(runtime, installService: null, identity);

        // Official card must NOT eagerly load L1/L2 shards
        Assert.NotNull(runtime.Current.OfficialResolver);
        Assert.Equal(0, runtime.Current.OfficialResolver!.LoadedShardCount);
        Assert.Equal(1, vm.InstalledPacks[0].EntryCount);

        var managed = vm.InstalledPacks.Single(p => p.PackId == "jobpack");
        Assert.True(managed.ContainsScripts);
        Assert.DoesNotContain(managed.RoleGroups, g => g.Role == ContentPackRoles.OverworldScript);

        var jobAxisGroup = Assert.Single(managed.RoleGroups, g => g.Role == ContentPackRoles.JobAxis);
        var jobAxisScriptsGroup = Assert.Single(managed.RoleGroups, g => g.Role == ContentPackAuthorizationScopes.JobAxisScripts);
        Assert.False(jobAxisGroup.IsScriptRole);
        Assert.True(jobAxisScriptsGroup.IsScriptRole);
        Assert.Equal(1, jobAxisScriptsGroup.EntryCount);

        // Authorizing jobAxis JSON alone must NOT authorize jobAxisScripts
        Assert.True(vm.ApplyPackAuthorizations("jobpack", [ContentPackRoles.JobAxis]));
        Assert.True(lifecycle.IsRoleAuthorized("jobpack", ContentPackRoles.JobAxis, CharA));
        Assert.False(lifecycle.IsRoleAuthorized("jobpack", ContentPackAuthorizationScopes.JobAxisScripts, CharA));

        // Authorizing jobAxisScripts independently persists only for CharA
        Assert.True(vm.ApplyPackAuthorizations("jobpack", [ContentPackRoles.JobAxis, ContentPackAuthorizationScopes.JobAxisScripts]));
        Assert.True(lifecycle.IsRoleAuthorized("jobpack", ContentPackAuthorizationScopes.JobAxisScripts, CharA));
        Assert.False(lifecycle.IsRoleAuthorized("jobpack", ContentPackAuthorizationScopes.JobAxisScripts, CharB));
        Assert.True(runtime.TryResolveJobAxis("m10s", "ai.bard", out var resolved));
        Assert.True(resolved!.AllowJobAxisScripts);
    }
}
