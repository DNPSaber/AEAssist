using AEAssist4.ContentPacks;
using AEAssist4.CombatRoutine.Tests.Content;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// S2 全量迁移后的独立复核：内容包撤权不混编（不静默使用同键他包），以及 verify/gate/CI/打包/词典/工具脚本
/// 的增量路由与旧根退役静态守卫（实际路由执行见 <c>tools/gate/test-verify-routes.mjs</c>）。
/// 旧 v1 时间轴仓库安装器与旧根回退测试已随 S2 退役删除。
/// </summary>
public sealed class ContentPackIncrementalRouteTests
{
    // 1. 内容包撤权不混编：撤销 alpha 的角色授权后，即使同键的 beta 已安装且（授权给）另一角色，也不得静默用 alpha 旧内容或 beta 顶替。
    [Fact]
    public void RevokingPackAuthorizationDoesNotMixAnotherPack()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("s2-revoke");
        var packsRoot = Path.Combine(temp.Path, "packs");
        const string relative = "m10s/strategies.json";

        var alphaSource = CreateStrategyPackSource(temp, "src-alpha", "alpha", "{\"strategies\":[{\"strategyId\":\"default\",\"tag\":\"alpha\"}]}");
        var betaSource = CreateStrategyPackSource(temp, "src-beta", "beta", "{\"strategies\":[{\"strategyId\":\"default\",\"tag\":\"beta\"}]}");

        const ulong charId = 0x1111222233334444UL;
        using (var service = new ContentPackLifecycleService(packsRoot))
        {
            Assert.True(service.InstallPack(alphaSource).Succeeded);
            Assert.True(service.InstallPack(betaSource).Succeeded);
            Assert.NotNull(service.AuthorizePack("alpha", [ContentPackRoles.Strategy], charId));
            // 只授权 alpha 的 strategy 角色；beta 尚未授权。
            Assert.True(service.TryResolveAuthorized("m10s", ContentPackRoles.Strategy, "default", charId, out var alphaResolved));
            Assert.Equal("alpha", alphaResolved.PackId);
            Assert.Contains("\"alpha\"", File.ReadAllText(alphaResolved.AbsolutePath!));

            // 撤权 alpha → 立即失效；不得回退到同键 beta（未授权），也不得返回 alpha 的陈旧路径。
            Assert.True(service.RevokePack("alpha", charId));
            Assert.False(service.IsRoleAuthorized("alpha", ContentPackRoles.Strategy, charId));
            Assert.False(service.TryResolveAuthorized("m10s", ContentPackRoles.Strategy, "default", charId, out var afterRevocation));
            Assert.False(afterRevocation.Resolved);
            Assert.Null(afterRevocation.AbsolutePath);
            Assert.Equal("unauthorized", afterRevocation.Reason);

            // beta 独立授权后只解析 beta；alpha 的旧授权不延续。
            Assert.NotNull(service.AuthorizePack("beta", [ContentPackRoles.Strategy], charId));
            Assert.True(service.TryResolveAuthorized("m10s", ContentPackRoles.Strategy, "default", charId, out var betaResolved));
            Assert.Equal("beta", betaResolved.PackId);
            Assert.Contains("\"beta\"", File.ReadAllText(betaResolved.AbsolutePath!));
            Assert.DoesNotContain("alpha", File.ReadAllText(betaResolved.AbsolutePath!));
        }

        // 重启：alpha 撤权保持、beta 解析的仍是自己的内容（不混编）；alpha 的包目录仍在磁盘（卸载才移除文件）。
        using (var restarted = new ContentPackLifecycleService(packsRoot))
        {
            Assert.False(restarted.IsRoleAuthorized("alpha", ContentPackRoles.Strategy, charId));
            Assert.Null(restarted.GetAuthorization("alpha", charId));
            Assert.True(restarted.TryResolveAuthorized("m10s", ContentPackRoles.Strategy, "default", charId, out var resolved));
            Assert.Equal("beta", resolved.PackId);
            Assert.Contains("\"beta\"", File.ReadAllText(resolved.AbsolutePath!));
            Assert.True(File.Exists(Path.Combine(packsRoot, "alpha", "duties", relative.Replace('/', Path.DirectorySeparatorChar))));
        }
    }

    // 2. 静态守卫：全量迁移后 verify/gate/CI/打包/词典/工具脚本统一走 data/packs/** 与作者规划源根，旧根路由/必需路径不再出现。
    [Fact]
    public void IncrementalScriptsRouteContentPackAndAuthorPlanningSources()
    {
        var repoRoot = FindRepoRoot();
        string Read(params string[] parts) => File.ReadAllText(Path.Combine([repoRoot, .. parts]));

        var verifyPs1 = Read(".agents", "scripts", "verify.ps1");
        var verifyMjs = Read(".agents", "scripts", "verify.mjs");
        var gateRun = Read("tools", "gate", "gate-run.ps1");
        var gateYml = Read(".github", "workflows", "gate.yml");
        var linuxYml = Read(".github", "workflows", "linux-headless.yml");
        var routeProbe = Read("tools", "gate", "test-verify-routes.mjs");
        var stageScript = Read("tools", "stage-dev-timelines.ps1");
        var packageSmoke = Read("tools", "package-timeline-skills.ps1");
        var packageStudioTools = Read("tools", "package-studio-tools.ps1");
        var packageRelease = Read("tools", "package-dalamud-release.ps1");
        var syncDict = Read("tools", "sync-timeline-i18n-dict.mjs");
        var auditTool = Read("acr", "config", "timelines", "tools", "audit_pos_matrix.py");

        foreach (var script in new[] { verifyPs1, verifyMjs })
        {
            Assert.Contains("data/packs/", script, StringComparison.Ordinal);
            Assert.Contains("forecast.json", script, StringComparison.Ordinal);
            Assert.Contains("acr/config/timelines/plans/", script, StringComparison.Ordinal);
            Assert.Contains("acr/config/timelines/tools/", script, StringComparison.Ordinal);
            Assert.Contains("validate-pack", script, StringComparison.Ordinal);
            Assert.Contains("'--pack'", script, StringComparison.Ordinal);
            Assert.Contains("Timeline forecast companion L1", script, StringComparison.Ordinal);
            Assert.Contains("Timeline encounter axis L1,L2", script, StringComparison.Ordinal);
            Assert.Contains("Timeline job axis L1", script, StringComparison.Ordinal);
            Assert.Contains("Timeline pos-plan audit (m10s)", script, StringComparison.Ordinal);
            Assert.Contains("Timeline tools unit tests", script, StringComparison.Ordinal);
            Assert.Contains("ContentPack validate-pack", script, StringComparison.Ordinal);
            Assert.Contains("Timeline pack validate --level=all", script, StringComparison.Ordinal);
            Assert.Contains("DutyDataGen validate (cached)", script, StringComparison.Ordinal);
            // 旧运行时根不再进入路由/校验命令。
            Assert.DoesNotContain("data/duties", script, StringComparison.Ordinal);
            Assert.DoesNotContain("_baseline", script, StringComparison.Ordinal);
        }

        Assert.Contains("data/packs/_official/duties/[^/]+/timeline/", verifyPs1, StringComparison.Ordinal);
        Assert.Contains("data\\/packs\\/_official\\/duties\\/[^/]+\\/timeline\\/", verifyMjs, StringComparison.Ordinal);

        Assert.Contains("content-pack-only", gateRun, StringComparison.Ordinal);
        Assert.Contains("ContentPack validate-pack", gateRun, StringComparison.Ordinal);
        Assert.Contains("Timeline pack validate", gateRun, StringComparison.Ordinal);
        Assert.Contains("audit_pos_matrix.py", gateRun, StringComparison.Ordinal);
        Assert.DoesNotContain("data/duties", gateRun, StringComparison.Ordinal);
        Assert.DoesNotContain("_baseline", gateRun, StringComparison.Ordinal);
        Assert.DoesNotContain("duty-data-only", gateRun, StringComparison.Ordinal);

        foreach (var workflow in new[] { gateYml, linuxYml })
        {
            Assert.Contains("validate-pack --pack data/packs/_official", workflow, StringComparison.Ordinal);
            Assert.Contains("validate --level=all --pack data/packs/_official", workflow, StringComparison.Ordinal);
            Assert.Contains("audit_pos_matrix.py --slug m10s", workflow, StringComparison.Ordinal);
            Assert.DoesNotContain("data/duties", workflow, StringComparison.Ordinal);
            Assert.DoesNotContain("acr/config/timelines/_baseline", workflow, StringComparison.Ordinal);
        }
        Assert.Contains("data/packs/*", linuxYml, StringComparison.Ordinal);
        Assert.Contains("content-pack-host", gateYml, StringComparison.Ordinal);
        Assert.Contains("content-pack-acr", gateYml, StringComparison.Ordinal);
        Assert.Contains("Upload content pack reports", linuxYml, StringComparison.Ordinal);

        // 路由验证脚本样本：Pack v2 包索引/global 元数据/duties 脚本/预报/包内 timeline 轴/作者规划源/plans pos-plan/混合，旧根样本移除。
        Assert.Contains("data/packs/_official/duties/m10s/timeline/encounter.json", routeProbe, StringComparison.Ordinal);
        Assert.Contains("data/packs/_official/duties/m10s/timeline/jobs/ai.blm/m10s.job.json", routeProbe, StringComparison.Ordinal);
        Assert.Contains("data/packs/_official/global/duties/manifest.json", routeProbe, StringComparison.Ordinal);
        Assert.Contains("acr/config/timelines/plans/m10s.pos-plan.json", routeProbe, StringComparison.Ordinal);
        Assert.Contains("acr/config/timelines/tools/audit_pos_matrix.py", routeProbe, StringComparison.Ordinal);
        Assert.DoesNotContain("_baseline", routeProbe, StringComparison.Ordinal);
        Assert.DoesNotContain("data/duties", routeProbe, StringComparison.Ordinal);

        // 开发 staging：只镜像 data/packs/_official → Output/<Config>/Packs/_official，不要求/不 staging 旧时间轴仓库布局。
        Assert.Contains("data\\packs\\_official", stageScript, StringComparison.Ordinal);
        Assert.Contains("Packs", stageScript, StringComparison.Ordinal);
        Assert.Contains("pack.json", stageScript, StringComparison.Ordinal);
        Assert.DoesNotContain("acr\\config\\timelines\\_baseline", stageScript, StringComparison.Ordinal);
        Assert.DoesNotContain("timeline-repo.json", stageScript, StringComparison.Ordinal);

        // 发布打包：Packs 为唯一运行时内容必需产物，ZIP 只携带 Packs/_official/<path>，移除旧必需/旧映射。
        Assert.Contains("Packs/_official/pack.json", packageRelease, StringComparison.Ordinal);
        Assert.Contains("aeassist4-content-pack-v2", packageRelease, StringComparison.Ordinal);
        Assert.Contains("root must be 'bundle'", packageRelease, StringComparison.Ordinal);
        Assert.Contains("legacy root must not be shipped", packageRelease, StringComparison.Ordinal);
        Assert.Contains("Packs/_official/$RelativePath", packageRelease, StringComparison.Ordinal);
        Assert.DoesNotContain("Timelines/_baseline/timeline-repo.json", packageRelease, StringComparison.Ordinal);
        Assert.DoesNotContain("Duties/manifest.json", packageRelease, StringComparison.Ordinal);
        Assert.DoesNotContain("timeline-repo.json", packageRelease, StringComparison.Ordinal);

        // 发布 smoke：基准改为 data/packs/_official/duties/<dutyKey>/timeline，缺失硬失败；Studio 用新 Packs 参数。
        Assert.DoesNotContain("SKIP CLI smoke", packageSmoke, StringComparison.Ordinal);
        Assert.Contains("data\\packs\\_official\\duties\\uwu\\timeline\\encounter.json", packageSmoke, StringComparison.Ordinal);
        Assert.Contains("baseline encounter/job not found", packageSmoke, StringComparison.Ordinal);
        Assert.Contains("content pack index not found", packageSmoke, StringComparison.Ordinal);
        Assert.Contains("validate --level=all --pack", packageSmoke, StringComparison.Ordinal);
        Assert.Contains("--packs-dir", packageSmoke, StringComparison.Ordinal);
        Assert.Contains("--bundled-packs-dir", packageSmoke, StringComparison.Ordinal);
        Assert.DoesNotContain("acr\\config\\timelines\\_baseline", packageSmoke, StringComparison.Ordinal);
        Assert.Contains("--packs-dir", packageStudioTools, StringComparison.Ordinal);
        Assert.Contains("--bundled-packs-dir", packageStudioTools, StringComparison.Ordinal);
        Assert.DoesNotContain("--duties-dir", packageStudioTools, StringComparison.Ordinal);

        // 词典同步与 Validator csproj 指向 Pack v2 global/i18n/game-dict.json；工具脚本指向 duties/author 根。
        Assert.Contains("data/packs/_official/global/i18n/game-dict.json", syncDict, StringComparison.Ordinal);
        Assert.Contains("data/packs/_official/duties", syncDict, StringComparison.Ordinal);
        Assert.DoesNotContain("_baseline", syncDict, StringComparison.Ordinal);
        var validatorCsproj = Read("acr", "tools", "AEAssist4.Timeline.Validator", "AEAssist4.Timeline.Validator.csproj");
        Assert.Contains(@"..\..\..\data\packs\_official\global\i18n\game-dict.json", validatorCsproj, StringComparison.Ordinal);
        Assert.Contains(@"..\..\config\job-profiles\*.json", validatorCsproj, StringComparison.Ordinal);
        Assert.Contains("\"data\" / \"packs\" / \"_official\" / \"duties\"", auditTool, StringComparison.Ordinal);
        Assert.Contains("\"acr\" / \"config\" / \"timelines\" / \"plans\"", auditTool, StringComparison.Ordinal);
        Assert.DoesNotContain("_baseline", auditTool, StringComparison.Ordinal);
    }

    private static string CreateStrategyPackSource(ContentPackTestFixtures.TempDirectory temp, string directoryName, string packId, string strategyContent)
    {
        var sourceDir = Path.Combine(temp.Path, directoryName);
        var strategySha = ContentPackTestFixtures.WriteFile(sourceDir, "duties/m10s/strategies.json", strategyContent);
        var entries = new[]
        {
            ContentPackTestFixtures.Entry("m10s", ContentPackRoles.Strategy, "default", "bundle", "duties/m10s/strategies.json", strategySha, e => e["strategyId"] = "default"),
        };
        ContentPackTestFixtures.WritePackV2(sourceDir, packId, "managed", packId, entries);
        return sourceDir;
    }

    private static string FindRepoRoot()
    {
        var cursor = new DirectoryInfo(AppContext.BaseDirectory);
        while (cursor is not null)
        {
            if (File.Exists(Path.Combine(cursor.FullName, ".agents", "scripts", "verify.ps1"))
                && File.Exists(Path.Combine(cursor.FullName, "tools", "gate", "test-verify-routes.mjs")))
            {
                return cursor.FullName;
            }
            cursor = cursor.Parent;
        }
        throw new DirectoryNotFoundException("Repository root (with .agents/scripts/verify.ps1) not found above test output directory.");
    }
}
