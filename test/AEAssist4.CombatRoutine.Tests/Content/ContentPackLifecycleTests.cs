using System.Text.Json.Nodes;
using AEAssist4.ContentPacks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Content;

/// <summary>
/// S1 内容包生命周期与授权核心验收：安装/更新/卸载整组原子替换与失败回滚、角色显式授权（绑定版本+哈希，
/// 升级/撤销失效）、本地稿独立写并绑定基包（升级/卸载禁用保稿、不自动重绑、重启保留）、
/// 临时回放覆写不落盘、未授权不生效。
/// </summary>
[Collection(ContentPackLocatorCollection.Name)]
public sealed class ContentPackLifecycleTests
{
    private const string StrategyRelativePath = "m10s/strategies.json";
    private const string StrategyBundlePath = "duties/" + StrategyRelativePath;
    private const ulong CharA = 0x1111222233334444UL;
    private const ulong CharB = 0xAAAABBBBCCCCDDDDUL;

    private static string CreatePackSource(
        ContentPackTestFixtures.TempDirectory temp,
        string directoryName,
        string packId,
        string version,
        string strategyContent,
        string? waymarkContent = null)
    {
        var sourceDir = Path.Combine(temp.Path, directoryName);
        var dutiesRoot = Path.Combine(sourceDir, "duties");
        Directory.CreateDirectory(dutiesRoot);

        var entries = new List<JsonObject>();
        var strategySha = ContentPackTestFixtures.WriteFile(dutiesRoot, StrategyRelativePath, strategyContent);
        entries.Add(ContentPackTestFixtures.Entry("m10s", ContentPackRoles.Strategy, "default", "bundle", StrategyBundlePath, strategySha, e => e["strategyId"] = "default"));

        if (waymarkContent is not null)
        {
            var waymarkPath = "m10s/waymarks.json";
            var waymarkSha = ContentPackTestFixtures.WriteFile(dutiesRoot, waymarkPath, waymarkContent);
            entries.Add(ContentPackTestFixtures.Entry("m10s", ContentPackRoles.Waymark, "default", "bundle", "duties/" + waymarkPath, waymarkSha, e =>
            {
                e["strategyId"] = "default";
                e["mapId"] = 1071;
            }));
        }

        ContentPackTestFixtures.WritePackV2(sourceDir, packId, "managed", packId, entries, version);
        return sourceDir;
    }

    private static string StrategyFile(string packsRoot, string packId) =>
        Path.Combine(packsRoot, packId, "duties", "m10s", "strategies.json");

    private static string DraftFile(string packsRoot, string draftId) =>
        Path.Combine(packsRoot, "local", draftId, "files", "bundle", "duties", "m10s", "strategies.json");

    // 1. 安装/更新/卸载：整组原子、失败（源损坏/提交中断）回滚且旧包完整
    [Fact]
    public void InstallUpdateUninstallAreAtomicAndRollbackOnFailure()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("lifecycle");
        var packsRoot = Path.Combine(temp.Path, "packs");
        using var service = new ContentPackLifecycleService(packsRoot);
        var v1 = "{\"strategies\":[{\"strategyId\":\"default\",\"tag\":\"v1\"}]}";
        var v2 = "{\"strategies\":[{\"strategyId\":\"default\",\"tag\":\"v2\"}]}";
        var sourceV1 = CreatePackSource(temp, "src-alpha-v1", "alpha", "1.0.0", v1);
        var sourceV2 = CreatePackSource(temp, "src-alpha-v2", "alpha", "2.0.0", v2);

        var install1 = service.InstallPack(sourceV1);
        Assert.True(install1.Succeeded, install1.Error);
        Assert.Equal("alpha", install1.PackId);
        Assert.False(install1.WasUpdate);
        Assert.NotNull(install1.ContentHash);
        Assert.True(service.TryGetInstalledPackInfo("alpha", out var version1, out var hash1, out var infoError), infoError);
        Assert.Equal("1.0.0", version1);
        Assert.Equal(install1.ContentHash, hash1);
        Assert.Contains("\"v1\"", File.ReadAllText(StrategyFile(packsRoot, "alpha")));

        // 源包损坏（文件哈希失配）：安装失败且既有包不变。
        var brokenSource = Path.Combine(temp.Path, "src-alpha-broken");
        CopyDirectory(sourceV1, brokenSource);
        File.WriteAllText(Path.Combine(brokenSource, "duties", "m10s", "strategies.json"), "tampered");
        var brokenInstall = service.InstallPack(brokenSource);
        Assert.False(brokenInstall.Succeeded);
        Assert.Contains("invalid", brokenInstall.Error);
        Assert.Contains("\"v1\"", File.ReadAllText(StrategyFile(packsRoot, "alpha")));
        Assert.True(service.TryGetInstalledPackInfo("alpha", out var versionAfterBroken, out _, out _));
        Assert.Equal("1.0.0", versionAfterBroken);

        // 更新提交中断（模拟）：回滚恢复旧包，不留下半安装状态。
        var interrupted = service.InstallPack(sourceV2, beforeCommit: _ => throw new IOException("injected interruption"));
        Assert.False(interrupted.Succeeded);
        Assert.True(interrupted.WasUpdate);
        Assert.Contains("rolled back", interrupted.Error);
        Assert.Contains("\"v1\"", File.ReadAllText(StrategyFile(packsRoot, "alpha")));
        Assert.True(service.TryGetInstalledPackInfo("alpha", out var versionAfterRollback, out _, out _));
        Assert.Equal("1.0.0", versionAfterRollback);

        // 正常更新：整组替换为新版本，新授权/旧授权失效（见授权测试）。
        var update = service.InstallPack(sourceV2);
        Assert.True(update.Succeeded, update.Error);
        Assert.True(update.WasUpdate);
        Assert.Contains("\"v2\"", File.ReadAllText(StrategyFile(packsRoot, "alpha")));
        Assert.True(service.TryGetInstalledPackInfo("alpha", out var version2, out var hash2, out _));
        Assert.Equal("2.0.0", version2);
        Assert.NotEqual(hash1, hash2);

        // 官方 _official 只读：拒绝安装/卸载。
        var officialSource = CreatePackSource(temp, "src-official", "_official", "1.0.0", v1);
        var officialInstall = service.InstallPack(officialSource);
        Assert.False(officialInstall.Succeeded);
        Assert.Contains("read-only", officialInstall.Error);
        Assert.False(service.UninstallPack("_official"));

        // 卸载：目录移除；重复卸载返回 false；残留暂存/备份目录不影响。
        Assert.True(service.UninstallPack("alpha"));
        Assert.False(Directory.Exists(Path.Combine(packsRoot, "alpha")));
        Assert.False(service.UninstallPack("alpha"));
        Assert.DoesNotContain("alpha", service.ListInstalledPacks());
    }

    // 2. 角色显式授权：未授权不生效；按角色授权/撤销；授权绑定版本与哈希；重启从磁盘恢复
    [Fact]
    public void AuthorizationIsExplicitRoleBoundAndSurvivesRestart()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("auth");
        var packsRoot = Path.Combine(temp.Path, "packs");
        var source = CreatePackSource(temp, "src-beta", "beta", "1.0.0",
            "{\"strategies\":[{\"strategyId\":\"default\",\"tag\":\"strat\"}]}",
            "{\"mapId\":1071,\"presets\":[{\"strategyId\":\"default\",\"tag\":\"waymark\"}]}");
        string packHash;
        using (var service = new ContentPackLifecycleService(packsRoot))
        {
            Assert.True(service.InstallPack(source).Succeeded);
            Assert.True(service.TryGetInstalledPackInfo("beta", out _, out packHash, out _));

            // 未授权：不解析、不返回路径。
            Assert.False(service.IsRoleAuthorized("beta", ContentPackRoles.Strategy, CharA));
            Assert.False(service.TryResolveAuthorized("m10s", ContentPackRoles.Strategy, "default", CharA, out var denied));
            Assert.False(denied.Resolved);
            Assert.Equal("unauthorized", denied.Reason);
            Assert.Null(denied.AbsolutePath);

            // ContentId == 0 fail-closed。
            Assert.Null(service.AuthorizePack("beta", [ContentPackRoles.Strategy], 0UL));

            // 只为 CharA 授权 strategy：CharA 的 strategy 可解析，waymark 与 CharB 均不可。
            var authStrategy = service.AuthorizePack("beta", [ContentPackRoles.Strategy], CharA);
            Assert.NotNull(authStrategy);
            Assert.Equal("1.0.0", authStrategy!.Version);
            Assert.Equal(packHash, authStrategy.ContentHash);
            Assert.Equal(CharA, authStrategy.CharacterContentId);
            Assert.Equal([ContentPackRoles.Strategy], authStrategy.Roles.ToArray());
            Assert.True(service.IsRoleAuthorized("beta", ContentPackRoles.Strategy, CharA));
            Assert.False(service.IsRoleAuthorized("beta", ContentPackRoles.Strategy, CharB));
            Assert.False(service.IsRoleAuthorized("beta", ContentPackRoles.Strategy, 0UL));
            Assert.False(service.IsRoleAuthorized("beta", ContentPackRoles.Waymark, CharA));
            Assert.True(service.TryResolveAuthorized("m10s", ContentPackRoles.Strategy, "default", CharA, out var strategyResolved));
            Assert.True(strategyResolved.Resolved);
            Assert.Equal("beta", strategyResolved.PackId);
            Assert.Equal("beta", strategyResolved.SourceId);
            Assert.Equal("bundle", strategyResolved.RootAlias);
            Assert.Equal(StrategyBundlePath, strategyResolved.RelativePath);
            Assert.Equal(Path.GetFullPath(StrategyFile(packsRoot, "beta")), strategyResolved.AbsolutePath);
            Assert.Contains("\"strat\"", File.ReadAllText(strategyResolved.AbsolutePath!));
            Assert.False(service.TryResolveAuthorized("m10s", ContentPackRoles.Waymark, "default", CharA, out var waymarkDenied));
            Assert.Equal("unauthorized", waymarkDenied.Reason);
            Assert.False(service.TryResolveAuthorized("m10s", ContentPackRoles.Strategy, "default", CharB, out var charBDenied));
            Assert.Equal("unauthorized", charBDenied.Reason);

            Assert.NotNull(service.AuthorizePack("beta", [ContentPackRoles.Strategy, ContentPackRoles.Waymark], CharA));
            Assert.True(service.TryResolveAuthorized("m10s", ContentPackRoles.Waymark, "default", CharA, out var waymarkResolved));
            Assert.EndsWith("duties/m10s/waymarks.json", waymarkResolved.AbsolutePath!.Replace('\\', '/'));
        }

        // 重启（新服务实例）：授权记录从 schemaVersion=2 磁盘读回并仍按 ContentId 隔离生效。
        using (var restarted = new ContentPackLifecycleService(packsRoot))
        {
            Assert.True(restarted.IsRoleAuthorized("beta", ContentPackRoles.Strategy, CharA));
            Assert.True(restarted.IsRoleAuthorized("beta", ContentPackRoles.Waymark, CharA));
            Assert.False(restarted.IsRoleAuthorized("beta", ContentPackRoles.Strategy, CharB));
            Assert.Equal(packHash, restarted.GetAuthorization("beta", CharA)!.ContentHash);
            Assert.Null(restarted.GetAuthorization("beta", CharB));
            Assert.True(restarted.TryResolveAuthorized("m10s", ContentPackRoles.Strategy, "default", CharA, out var resolvedAfterRestart));
            Assert.True(resolvedAfterRestart.Resolved);

            // 按角色撤销：仅 waymark 失效，strategy 保留。
            Assert.True(restarted.RevokeRole("beta", ContentPackRoles.Waymark, CharA));
            Assert.False(restarted.RevokeRole("beta", ContentPackRoles.Waymark, CharA));
            Assert.False(restarted.IsRoleAuthorized("beta", ContentPackRoles.Waymark, CharA));
            Assert.True(restarted.IsRoleAuthorized("beta", ContentPackRoles.Strategy, CharA));
            Assert.False(restarted.TryResolveAuthorized("m10s", ContentPackRoles.Waymark, "default", CharA, out _));

            // 整包撤销：全部失效，且重启后依旧未授权。
            Assert.True(restarted.RevokePack("beta", CharA));
            Assert.False(restarted.IsRoleAuthorized("beta", ContentPackRoles.Strategy, CharA));
            Assert.False(restarted.TryResolveAuthorized("m10s", ContentPackRoles.Strategy, "default", CharA, out _));
        }

        using var afterRevoke = new ContentPackLifecycleService(packsRoot);
        Assert.False(afterRevoke.IsRoleAuthorized("beta", ContentPackRoles.Strategy, CharA));
        Assert.Null(afterRevoke.GetAuthorization("beta", CharA));
    }

    // 3. 本地稿：独立写不改基包；绑定 basePackId/version/hash；重启保留；升级禁用保稿且不自动重绑
    [Fact]
    public void UpdateInvalidatesAuthorizationAndDisablesDraftWithoutRebinding()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("draft");
        var packsRoot = Path.Combine(temp.Path, "packs");
        var sourceV1 = CreatePackSource(temp, "src-gamma-v1", "gamma", "1.0.0", "{\"strategies\":[{\"strategyId\":\"default\",\"tag\":\"v1\"}]}");
        var sourceV2 = CreatePackSource(temp, "src-gamma-v2", "gamma", "2.0.0", "{\"strategies\":[{\"strategyId\":\"default\",\"tag\":\"v2\"}]}");
        const string draftContent = "{\"strategies\":[{\"strategyId\":\"default\",\"tag\":\"draft-edit\"}]}";

        using (var service = new ContentPackLifecycleService(packsRoot))
        {
            Assert.True(service.InstallPack(sourceV1).Succeeded);
            Assert.NotNull(service.AuthorizePack("gamma", [ContentPackRoles.Strategy], CharA));

            // 保存独立本地稿：基包文件不变。
            var draft = service.SaveLocalDraft("gamma", "edit-gamma", "bundle", StrategyBundlePath, draftContent);
            Assert.NotNull(draft);
            Assert.Equal(ContentPackDraftStatus.Active, draft!.Status);
            Assert.Equal("gamma", draft.BasePackId);
            Assert.Equal("1.0.0", draft.BaseVersion);
            Assert.Equal(64, draft.BaseHash.Length);
            Assert.Contains("\"v1\"", File.ReadAllText(StrategyFile(packsRoot, "gamma")));
            Assert.Contains("\"draft-edit\"", File.ReadAllText(DraftFile(packsRoot, "edit-gamma")));

            // 未授权的本地稿不生效；显式授权后仅对 CharA 生效。
            Assert.False(service.IsDraftRoleAuthorized("edit-gamma", ContentPackRoles.Strategy, CharA));
            Assert.False(service.TryResolveDraftFile("edit-gamma", ContentPackRoles.Strategy, "bundle", StrategyBundlePath, CharA, out _, out var draftDenied));
            Assert.Equal("unauthorized", draftDenied);
            Assert.NotNull(service.AuthorizeDraft("edit-gamma", [ContentPackRoles.Strategy], CharA));
            Assert.True(service.IsDraftRoleAuthorized("edit-gamma", ContentPackRoles.Strategy, CharA));
            Assert.False(service.IsDraftRoleAuthorized("edit-gamma", ContentPackRoles.Strategy, CharB));
            Assert.True(service.TryResolveDraftFile("edit-gamma", ContentPackRoles.Strategy, "bundle", StrategyBundlePath, CharA, out var draftPath, out _));
            Assert.Equal(Path.GetFullPath(DraftFile(packsRoot, "edit-gamma")), Path.GetFullPath(draftPath!));
            Assert.Contains("\"draft-edit\"", File.ReadAllText(draftPath!));
            // 基包解析仍返回原内容（草稿不原地改写基包）。
            Assert.True(service.TryResolveAuthorized("m10s", ContentPackRoles.Strategy, "default", CharA, out var baseResolved));
            Assert.Contains("\"v1\"", File.ReadAllText(baseResolved.AbsolutePath!));
        }

        // 重启：草稿、授权、基包绑定均保留且 Active。
        using (var restarted = new ContentPackLifecycleService(packsRoot))
        {
            var state = restarted.GetDraftState("edit-gamma");
            Assert.NotNull(state);
            Assert.Equal(ContentPackDraftStatus.Active, state!.Status);
            Assert.True(restarted.IsDraftRoleAuthorized("edit-gamma", ContentPackRoles.Strategy, CharA));
            Assert.True(restarted.TryResolveDraftFile("edit-gamma", ContentPackRoles.Strategy, "bundle", StrategyBundlePath, CharA, out var path, out _));
            Assert.Equal(Path.GetFullPath(DraftFile(packsRoot, "edit-gamma")), Path.GetFullPath(path!));

            // 升级基包：旧授权（绑定旧版本/哈希）失效；本地稿因基包变化禁用但文件保留，不得自动重绑。
            var update = restarted.InstallPack(sourceV2);
            Assert.True(update.Succeeded, update.Error);
            Assert.False(restarted.IsRoleAuthorized("gamma", ContentPackRoles.Strategy, CharA));
            Assert.False(restarted.TryResolveAuthorized("m10s", ContentPackRoles.Strategy, "default", CharA, out var afterUpdate));
            Assert.Equal("unauthorized", afterUpdate.Reason);

            var disabled = restarted.GetDraftState("edit-gamma");
            Assert.NotNull(disabled);
            Assert.Equal(ContentPackDraftStatus.Disabled, disabled!.Status);
            Assert.Equal("base-pack-changed", disabled.Reason);
            Assert.True(File.Exists(DraftFile(packsRoot, "edit-gamma")));
            Assert.False(restarted.IsDraftRoleAuthorized("edit-gamma", ContentPackRoles.Strategy, CharA));
            Assert.False(restarted.TryResolveDraftFile("edit-gamma", ContentPackRoles.Strategy, "bundle", StrategyBundlePath, CharA, out _, out var reason));
            Assert.Equal("base-pack-changed", reason);
            // 禁止静默把旧草稿改绑到新基包：保存必须显式 rebase（当前返回 null 拒绝）。
            Assert.Null(restarted.SaveLocalDraft("gamma", "edit-gamma", "bundle", StrategyBundlePath, "{\"rebased\":true}"));
            Assert.Contains("\"v2\"", File.ReadAllText(StrategyFile(packsRoot, "gamma")));

            // 重新授权新版本：基包生效，但旧草稿仍保持禁用（不自动恢复）。
            Assert.NotNull(restarted.AuthorizePack("gamma", [ContentPackRoles.Strategy], CharA));
            Assert.True(restarted.TryResolveAuthorized("m10s", ContentPackRoles.Strategy, "default", CharA, out var resolvedV2));
            Assert.Contains("\"v2\"", File.ReadAllText(resolvedV2.AbsolutePath!));
            Assert.Equal(ContentPackDraftStatus.Disabled, restarted.GetDraftState("edit-gamma")!.Status);

            // 显式 RebaseLocalDraft：更新基包版本/哈希并强制清除该草稿在所有角色上的旧授权。
            var rebased = restarted.RebaseLocalDraft("edit-gamma", CharA);
            Assert.NotNull(rebased);
            Assert.Equal(ContentPackDraftStatus.Active, rebased!.Status);
            Assert.Equal("2.0.0", rebased.BaseVersion);
            Assert.False(restarted.IsDraftRoleAuthorized("edit-gamma", ContentPackRoles.Strategy, CharA));
            Assert.Null(restarted.GetAuthorization("edit-gamma", CharA));
            Assert.NotNull(restarted.AuthorizeDraft("edit-gamma", [ContentPackRoles.Strategy], CharA));
            Assert.True(restarted.IsDraftRoleAuthorized("edit-gamma", ContentPackRoles.Strategy, CharA));
            Assert.True(restarted.DeleteLocalDraft("edit-gamma"));
            Assert.Null(restarted.GetDraftState("edit-gamma"));
            Assert.Null(restarted.GetAuthorization("edit-gamma", CharA));
        }
    }

    // 4. 卸载保稿：删除受管包后本地稿文件保留、状态 Disabled；_official 不允许卸载
    [Fact]
    public void UninstallKeepsDraftsAndBlocksOfficial()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("uninstall");
        var packsRoot = Path.Combine(temp.Path, "packs");
        using var service = new ContentPackLifecycleService(packsRoot);
        var source = CreatePackSource(temp, "src-delta", "delta", "1.0.0", "{\"strategies\":[{\"strategyId\":\"default\",\"tag\":\"base\"}]}");
        Assert.True(service.InstallPack(source).Succeeded);
        Assert.NotNull(service.AuthorizePack("delta", [ContentPackRoles.Strategy], CharA));
        var draft = service.SaveLocalDraft("delta", "edit-delta", "bundle", StrategyBundlePath, "{\"strategies\":[{\"strategyId\":\"default\",\"tag\":\"draft-delta\"}]}");
        Assert.NotNull(draft);
        Assert.NotNull(service.AuthorizeDraft("edit-delta", [ContentPackRoles.Strategy], CharA));
        Assert.Equal(ContentPackDraftStatus.Active, service.GetDraftState("edit-delta")!.Status);

        Assert.True(service.UninstallPack("delta"));
        Assert.False(Directory.Exists(Path.Combine(packsRoot, "delta")));
        Assert.False(service.IsRoleAuthorized("delta", ContentPackRoles.Strategy, CharA));
        Assert.Null(service.GetAuthorization("delta", CharA));

        var state = service.GetDraftState("edit-delta");
        Assert.NotNull(state);
        Assert.Equal(ContentPackDraftStatus.Disabled, state!.Status);
        Assert.Equal("base-pack-missing", state.Reason);
        Assert.True(File.Exists(DraftFile(packsRoot, "edit-delta")));
        Assert.Contains("\"draft-delta\"", File.ReadAllText(DraftFile(packsRoot, "edit-delta")));
        Assert.False(service.TryResolveDraftFile("edit-delta", ContentPackRoles.Strategy, "bundle", StrategyBundlePath, CharA, out _, out var reason));
        Assert.Equal("base-pack-missing", reason);
        Assert.Single(service.ListDraftStates());
        Assert.Equal(ContentPackDraftStatus.Disabled, service.ListDraftStates()[0].Status);
        Assert.False(service.UninstallPack("_official"));
    }

    // 5. 临时回放覆写：会话内生效、不写包/本地稿、重启不可见、清除后恢复基包
    [Fact]
    public void TemporaryReplayOverrideIsSessionOnlyAndDoesNotTouchPacks()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("replay");
        var packsRoot = Path.Combine(temp.Path, "packs");
        const string baseContent = "{\"strategies\":[{\"strategyId\":\"default\",\"tag\":\"base\"}]}";
        const string overrideContent = "{\"strategies\":[{\"strategyId\":\"default\",\"tag\":\"replay-override\"}]}";
        var source = CreatePackSource(temp, "src-epsilon", "epsilon", "1.0.0", baseContent);

        using (var service = new ContentPackLifecycleService(packsRoot))
        {
            Assert.True(service.InstallPack(source).Succeeded);
            Assert.NotNull(service.AuthorizePack("epsilon", [ContentPackRoles.Strategy], CharA));
            Assert.True(service.SetTemporaryReplayOverride("m10s", ContentPackRoles.Strategy, "default", "bundle", StrategyBundlePath, overrideContent));

            Assert.True(service.TryResolveAuthorized("m10s", ContentPackRoles.Strategy, "default", CharA, out var overridden));
            Assert.True(overridden.Resolved);
            Assert.Null(overridden.PackId);
            Assert.Equal("replay-override", overridden.SourceId);
            Assert.Equal("bundle", overridden.RootAlias);
            Assert.Equal(StrategyBundlePath, overridden.RelativePath);
            Assert.Contains("\"replay-override\"", File.ReadAllText(overridden.AbsolutePath!));
            // 基包/本地稿未写入覆写内容。
            Assert.Contains("\"base\"", File.ReadAllText(StrategyFile(packsRoot, "epsilon")));
            Assert.DoesNotContain("\"replay-override\"", File.ReadAllText(StrategyFile(packsRoot, "epsilon")));
            Assert.False(Directory.Exists(Path.Combine(packsRoot, "local")));
            Assert.DoesNotContain(
                Directory.GetFiles(packsRoot, "*", SearchOption.AllDirectories),
                file => File.ReadAllText(file).Contains("\"replay-override\"", StringComparison.Ordinal));
        }

        // 重启（新服务实例）：临时覆写不可见，解析回基包。
        using (var restarted = new ContentPackLifecycleService(packsRoot))
        {
            Assert.True(restarted.TryResolveAuthorized("m10s", ContentPackRoles.Strategy, "default", CharA, out var afterRestart));
            Assert.Equal("epsilon", afterRestart.PackId);
            Assert.Contains("\"base\"", File.ReadAllText(afterRestart.AbsolutePath!));
        }

        // 旧实例清除覆写：恢复基包。
        using (var service = new ContentPackLifecycleService(packsRoot))
        {
            Assert.True(service.SetTemporaryReplayOverride("m10s", ContentPackRoles.Strategy, "default", "bundle", StrategyBundlePath, overrideContent));
            Assert.True(service.TryResolveAuthorized("m10s", ContentPackRoles.Strategy, "default", CharA, out var overridden));
            Assert.Equal("replay-override", overridden.SourceId);
            var overlayPath = overridden.AbsolutePath!;
            service.ClearTemporaryReplayOverrides();
            Assert.False(File.Exists(overlayPath));
            Assert.True(service.TryResolveAuthorized("m10s", ContentPackRoles.Strategy, "default", CharA, out var restored));
            Assert.Equal("epsilon", restored.PackId);
            Assert.Contains("\"base\"", File.ReadAllText(restored.AbsolutePath!));
        }
    }

    // 6. 本地稿只允许编辑基包已有文件；路径安全；授权按角色；基包不存在时拒绝
    [Fact]
    public void DraftRequiresExplicitAuthorizationAndOnlyExistingBaseFiles()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("draftguard");
        var packsRoot = Path.Combine(temp.Path, "packs");
        using var service = new ContentPackLifecycleService(packsRoot);
        var source = CreatePackSource(temp, "src-zeta", "zeta", "1.0.0", "{\"strategies\":[{\"strategyId\":\"default\",\"tag\":\"base\"}]}");
        Assert.True(service.InstallPack(source).Succeeded);

        // 非基包文件、越界路径、非法草稿 id、未安装基包均拒绝。
        Assert.Null(service.SaveLocalDraft("zeta", "draft-z", "bundle", "duties/m10s/not-in-base.json", "{}"));
        Assert.Null(service.SaveLocalDraft("zeta", "draft-z", "bundle", "../escape.json", "{}"));
        Assert.Null(service.SaveLocalDraft("zeta", "../bad", "bundle", StrategyBundlePath, "{}"));
        Assert.Null(service.SaveLocalDraft("missing-base", "draft-z", "bundle", StrategyBundlePath, "{}"));
        Assert.Null(service.SaveLocalDraft("_official", "draft-z", "bundle", StrategyBundlePath, "{}"));
        Assert.Null(service.GetDraftState("draft-z"));

        var draft = service.SaveLocalDraft("zeta", "draft-z", "bundle", StrategyBundlePath, "{\"strategies\":[{\"strategyId\":\"default\",\"tag\":\"z-draft\"}]}");
        Assert.NotNull(draft);
        Assert.Equal(ContentPackDraftStatus.Active, draft!.Status);
        // 未授权草稿不可解析。
        Assert.False(service.TryResolveDraftFile("draft-z", ContentPackRoles.Strategy, "bundle", StrategyBundlePath, CharA, out _, out var reason));
        Assert.Equal("unauthorized", reason);
        // 授权仅 strategy：waymark 角色仍不可解析。
        Assert.NotNull(service.AuthorizeDraft("draft-z", [ContentPackRoles.Strategy], CharA));
        Assert.True(service.TryResolveDraftFile("draft-z", ContentPackRoles.Strategy, "bundle", StrategyBundlePath, CharA, out var path, out _));
        Assert.Contains("\"z-draft\"", File.ReadAllText(path!));
        Assert.False(service.TryResolveDraftFile("draft-z", ContentPackRoles.Waymark, "bundle", StrategyBundlePath, CharA, out _, out var roleReason));
        Assert.Equal("unauthorized", roleReason);
        // 基包始终未被改写。
        Assert.Contains("\"base\"", File.ReadAllText(StrategyFile(packsRoot, "zeta")));
    }

    // 7. 分片受管包（Pack v2 L0→L1→L2）可整组安装，且本地稿可引用位于 L1 副本索引与 L2 职业分片内的基包文件。
    [Fact]
    public void ShardedManagedPackInstallsAndSupportsDraftingShardEntry()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("sharded-lifecycle");
        var sourceDir = Path.Combine(temp.Path, "src-sharded");
        var dutiesDir = Path.Combine(sourceDir, "duties");
        Directory.CreateDirectory(dutiesDir);

        var strategySha = ContentPackTestFixtures.WriteFile(dutiesDir, StrategyRelativePath, "{\"strategies\":[{\"strategyId\":\"default\",\"tag\":\"root\"}]}");
        var scriptSha = ContentPackTestFixtures.WriteFile(sourceDir, "duties/m10s/scripts/M10sEncounterScript.cs", "// original");
        var groupSha = ContentPackPathPolicy.ComputeScriptGroupHash([new ContentPackFile("duties/m10s/scripts/M10sEncounterScript.cs", scriptSha)]);

        ContentPackTestFixtures.WritePackV2(sourceDir, "shardedpack", "managed", "shardedpack",
        [
            ContentPackTestFixtures.Entry("m10s", ContentPackRoles.Strategy, "default", "bundle", StrategyBundlePath, strategySha, e => e["strategyId"] = "default"),
            ContentPackTestFixtures.Entry("m10s", ContentPackRoles.EncounterScript, "main", "bundle", "duties/m10s/scripts", groupSha, e =>
            {
                e["scriptDirectory"] = "duties/m10s/scripts";
                e["files"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["path"] = "duties/m10s/scripts/M10sEncounterScript.cs",
                        ["sha256"] = scriptSha,
                    },
                };
            }),
        ], forceDutyIndex: true);

        var packsRoot = Path.Combine(temp.Path, "packs");
        using var service = new ContentPackLifecycleService(packsRoot);
        var installed = service.InstallPack(sourceDir);
        Assert.True(installed.Succeeded, installed.Error);
        Assert.True(File.Exists(Path.Combine(packsRoot, "shardedpack", "index", "duties", "m10s.index.json")));

        var draft = service.SaveLocalDraft("shardedpack", "draft-enc", "bundle", "duties/m10s/scripts/M10sEncounterScript.cs", "// edited");
        Assert.NotNull(draft);
        Assert.Equal(ContentPackDraftStatus.Active, draft!.Status);
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(destination, Path.GetRelativePath(source, directory)));
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(destination, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }
}
