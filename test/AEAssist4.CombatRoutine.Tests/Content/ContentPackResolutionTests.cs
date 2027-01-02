using System.Text.Json;
using System.Text.Json.Nodes;
using AEAssist4.CombatReplay.Engine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.ContentPacks;
using AEAssist4.DutyFlow;
using AEAssist4.Framework;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Content;

/// <summary>
/// Pack v2 三层 Merkle 索引内容包验收：真实官方 <c>data/packs/_official/pack.json</c> 的全量校验/解析、
/// 统一规范化 <c>dsw2</c> 身份与 1062 三步骤/超时/失败分支、M10S 21 职业轴同 hash 与折叠脚本、FRU 分支、
/// 跨来源同名同哈希并存、同源冲突/重复键/路径越界/设备名/符号链接/哈希失配/越界根别名拒绝、缺包/损坏不回退旧根、
/// 野外不静默激活、三层（L0→L1→L2）按需惰性加载，以及 L1 高难索引/L1 分桶/L2 职业分片/折叠脚本文件篡改拒绝。
/// </summary>
[Collection(ContentPackLocatorCollection.Name)]
public sealed class ContentPackResolutionTests
{
    private static readonly string[] ExpectedAcrIds =
    [
        "ai.ast", "ai.bard", "ai.blm", "ai.dnc", "ai.drg", "ai.drk", "ai.gnb", "ai.mch", "ai.mnk", "ai.nin", "ai.pct",
        "ai.pld", "ai.rdm", "ai.rpr", "ai.sam", "ai.sch", "ai.sge", "ai.smn", "ai.vpr", "ai.war", "ai.whm",
    ];

    private static string RepoRoot() => ContentAuditFixtures.FindRepoRoot();

    private static ContentPackResolver LoadOfficial() => ContentPackResolver.LoadOfficial(RepoRoot());

    private static ContentPackValidationResult Validate(string packDir, ContentPackRoots roots) =>
        ContentPackValidator.Validate(packDir, roots);

    private static string RelativePath(string root, string absolutePath) =>
        Path.GetRelativePath(root, absolutePath).Replace('\\', '/');

    private static string Sha256Zeros() => new('0', 64);

    private static RuntimePathLayout CreateLayoutWithPacks(string tempRoot) =>
        new(
            RuntimeRoot: tempRoot,
            CoreDirectory: AppContext.BaseDirectory,
            ResourcesDirectory: tempRoot,
            AcrRootDirectory: tempRoot,
            TimelineSkillsDirectory: tempRoot,
            LogDirectory: Path.Combine(tempRoot, "Log"),
            PacksDirectory: Path.Combine(tempRoot, "Packs"),
            BundledAcrRootDirectory: null,
            ToolsDirectory: null,
            DataRootDirectory: tempRoot,
            BundledPacksDirectory: null);

    [Fact]
    public void BackgroundForecastFollowsTerritoryAndSnapshotBeforePublishing()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("script-forecast-switch");
        var roots = ContentPackRoots.FromRepository(RepoRoot());
        using var lifecycle = new ContentPackLifecycleService(Path.Combine(temp.Path, "Packs"), roots.BundleRoot);
        using var runtime = new ContentPackRuntimeService(lifecycle);
        var dispatcher = new AEAssist4.Framework.Services.FrameworkDispatcher();
        dispatcher.MarkFrameworkThread();
        using var source = new ScriptForecastSource(runtime, dispatcher);

        source.Prepare(1248);
        source.Prepare(1321);
        runtime.Refresh(ContentPackChangeReason.ManualRefresh);
        source.Prepare(1321);
        Assert.Null(source.Current(1321));
        Assert.True(SpinWait.SpinUntil(() =>
        {
            dispatcher.OnFrameworkUpdate();
            return source.Current(1321) is not null;
        }, TimeSpan.FromSeconds(10)));
        Assert.Equal("m9s", source.Current(1321)?.DutyKey);
        Assert.Null(source.Current(1248));
        source.Prepare(0);
        dispatcher.OnFrameworkUpdate();
        Assert.Null(source.Current(1321));
        Assert.Null(source.Current(0));
    }

    [Fact]
    public void OfficialScriptForecastsFollowEveryTerritoryWithoutAnActiveJobAxis()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("live-cast-coverage");
        var roots = ContentPackRoots.FromRepository(RepoRoot());
        using var lifecycle = new ContentPackLifecycleService(Path.Combine(temp.Path, "Packs"), roots.BundleRoot);
        using var runtime = new ContentPackRuntimeService(lifecycle);
        using var source = new ScriptForecastSource(runtime, dispatcher: null);
        var scripts = LoadOfficial().GetEntriesByRole(ContentPackRoles.EncounterScript);
        Assert.Equal(428, scripts.Count);
        foreach (var script in scripts)
        {
            var territory = script.TerritoryId.GetValueOrDefault();
            Assert.NotEqual(0u, territory);
            source.Prepare(territory);
            var forecast = source.Current(territory);
            Assert.True(forecast is not null, script.DutyKey);
            Assert.Equal(script.DutyKey, forecast.DutyKey);
            Assert.NotNull(forecast.LiveCasts?.ContentHash);
            Assert.True(ContentPackPathPolicy.IsSha256Hex(forecast.LiveCasts!.ContentHash));
            Assert.Null(source.Current(0u));
            if (forecast.EncounterId == ContentPackForecastBinding.ScriptId(script.DutyKey))
            {
                Assert.Equal(ContentPackForecastBinding.ScriptRevision(forecast.LiveCasts.ContentHash), forecast.EncounterHash);
                Assert.Empty(forecast.Windows);
                Assert.Empty(forecast.Coverage);
            }
        }

        source.Prepare(0);
        Assert.Null(source.Current(0));
        source.Prepare(1321);
        var first = source.Current(1321);
        Assert.NotNull(first);
        Assert.Equal(ForecastWindowKind.Damage, first.LiveCasts!.Classify(45956));
        Assert.Contains(first.Windows, w => w.Id == "timeline.event:p1_45956_1" && w.StartMs == 11125);
        runtime.Refresh(ContentPackChangeReason.ManualRefresh);
        Assert.Null(source.Current(1321));
        source.Prepare(1321);
        Assert.Equal(first.ContentRevision, source.Current(1321)?.ContentRevision);
    }

    [Fact]
    public void OfficialPackLoadsValidatesAndResolvesEveryEntry()
    {
        var repoRoot = RepoRoot();
        var roots = ContentPackRoots.FromRepository(repoRoot);
        Assert.Equal(Path.Combine(repoRoot, "data", "packs", "_official"), roots.BundleRoot);
        Assert.Equal(Path.Combine(repoRoot, "data", "packs", "_official", "duties"), roots.DutiesRoot);
        Assert.Equal(Path.Combine(repoRoot, "data", "packs", "_official", "global"), roots.GlobalRoot);
        Assert.Equal(["bundle"], ContentPackRoots.AllowedAliases);

        var resolver = ContentPackResolver.LoadOfficial(repoRoot);
        Assert.Empty(resolver.LoadIssues);
        var loaded = Assert.Single(resolver.Sources);
        Assert.True(loaded.IsLoaded);
        Assert.Empty(loaded.Validation.Issues);
        Assert.Equal(ContentPackValidator.ExpectedSchema, loaded.Validation.Schema);
        Assert.Equal(ContentPackValidator.ExpectedSchemaVersion, loaded.Validation.SchemaVersion);
        Assert.Equal("_official", loaded.Validation.PackId);
        Assert.Equal("official", loaded.Validation.Origin);
        Assert.Equal("_official", loaded.Validation.SourceId);
        Assert.Equal("1.0.0", loaded.Validation.Version);
        Assert.Equal(0, loaded.Validation.Priority);
        Assert.False(resolver.IsEmpty);
        Assert.Equal(13, resolver.DeclaredDutyIndexCount);
        Assert.Equal(13, resolver.LoadedDutyIndexCount);
        Assert.Equal(8, resolver.DeclaredBucketCount);
        Assert.Equal(8, resolver.LoadedBucketCount);
        Assert.Equal(273, resolver.DeclaredJobShardCount);
        Assert.Equal(273, resolver.LoadedJobShardCount);
        Assert.Equal(294, resolver.DeclaredShardCount);
        Assert.Equal(294, resolver.LoadedShardCount);

        var entries = resolver.Entries;
        var forecastFiles = Directory.Exists(roots.DutiesRoot)
            ? Directory.GetFiles(roots.DutiesRoot, "forecast.json", SearchOption.AllDirectories)
            : Array.Empty<string>();
        Assert.Equal(428, forecastFiles.Length);
        Assert.Equal(1157 + forecastFiles.Length, entries.Count);
        var counts = entries.GroupBy(e => e.Role).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(13, counts.GetValueOrDefault(ContentPackRoles.EncounterAxis));
        Assert.Equal(428, counts.GetValueOrDefault(ContentPackRoles.EncounterScript));
        Assert.Equal(194, counts.GetValueOrDefault(ContentPackRoles.OverworldScript));
        Assert.Equal(76, counts.GetValueOrDefault(ContentPackRoles.Flow));
        Assert.Equal(2, counts.GetValueOrDefault(ContentPackRoles.FlowScript));
        Assert.Equal(273, counts.GetValueOrDefault(ContentPackRoles.JobAxis));
        Assert.Equal(9, counts.GetValueOrDefault(ContentPackRoles.Static));
        Assert.Equal(81, counts.GetValueOrDefault(ContentPackRoles.Strategy));
        Assert.Equal(81, counts.GetValueOrDefault(ContentPackRoles.Waymark));
        Assert.Equal(forecastFiles.Length, counts.GetValueOrDefault(ContentPackRoles.Forecast));

        // 1576 份职业阶段脚本已全部折叠进 273 条 jobAxis.files[]，不再有独立 jobScript 角色。
        var foldedJobScriptCount = entries
            .Where(e => e.Role == ContentPackRoles.JobAxis)
            .Sum(e => e.Files.Count);
        Assert.Equal(1576, foldedJobScriptCount);

        // 全量条目根别名恒为 bundle；唯一身份 (sourceId,dutyKey,role,variant) 无重；路径前缀严格隔离 global/ 与 duties/<dutyKey>/。
        var identities = entries
            .Select(e => $"{e.SourceId}|{e.DutyKey}|{e.Role}|{e.Variant}".ToLowerInvariant())
            .ToHashSet(StringComparer.Ordinal);
        Assert.Equal(entries.Count, identities.Count);
        Assert.All(entries, entry =>
        {
            Assert.Equal("_official", entry.SourceId);
            Assert.Equal("_official", entry.PackId);
            Assert.Equal("bundle", entry.RootAlias);
            if (entry.Role == ContentPackRoles.Static)
            {
                Assert.True(entry.Path.StartsWith("global/", StringComparison.Ordinal), $"static path must start with global/: {entry.Path}");
            }
            else if (entry.Role == ContentPackRoles.OverworldScript)
            {
                Assert.Equal($"global/overworld/scripts/{entry.DutyKey}", entry.Path);
            }
            else
            {
                Assert.True(entry.Path.StartsWith($"duties/{entry.DutyKey}/", StringComparison.OrdinalIgnoreCase), $"non-static path must be under duties/{entry.DutyKey}/: {entry.Path}");
            }

            if (entry.Role != ContentPackRoles.OverworldScript && entry.Variant != "overworld/registry")
            {
                Assert.False(resolver.IsOverworldDutyKey(entry.DutyKey));
                Assert.False(ContentPackPathPolicy.IsOverworldPath(entry.Path));
            }
            Assert.Equal(64, entry.Sha256.Length);
        });

        // Resolve every indexed leaf and reject removed duties.
        foreach (var entry in entries)
        {
            if (ContentPackResolver.IsRemovedOverworldDutyKey(entry.DutyKey))
            {
                Assert.False(resolver.TryResolve(entry.DutyKey, entry.Role, entry.Variant, out var removedRes));
                Assert.Equal("overworld-removed", removedRes.Reason);
                continue;
            }
            Assert.True(
                resolver.TryResolve(entry.DutyKey, entry.Role, entry.Variant, out var resolution),
                $"entry not resolvable: {entry.IdentityLabel} path={entry.Path} role={entry.Role}");
            Assert.Equal(ContentPackResolutionKind.Pack, resolution.Kind);
            Assert.NotNull(resolution.AbsolutePath);
            Assert.True(
                File.Exists(resolution.AbsolutePath!) || Directory.Exists(resolution.AbsolutePath!),
                $"resolved path missing: {resolution.AbsolutePath}");
            Assert.Equal(entry.Path, resolution.RelativePath);
        }
    }

    // 2. 统一 dsw2 身份（彻底移除 dsr 别名）与 1062 三步骤 / 超时 / 失败分支无损
    [Fact]
    public void OfficialPackPreservesDsw2UnifiedIdentityAnd1062FlowScriptChain()
    {
        var resolver = LoadOfficial();

        // Pack v2 全面统一为 dsw2（encounterId/variant/dutyKey/文件名均为 dsw2）。
        Assert.True(resolver.TryResolve("dsw2", ContentPackRoles.EncounterAxis, "dsw2", out var dsw2Axis));
        Assert.Equal(ContentPackResolutionKind.Pack, dsw2Axis.Kind);
        var axisEntry = dsw2Axis.Entry!;
        Assert.Equal("dsw2", axisEntry.DutyKey);
        Assert.Equal("dsw2", axisEntry.Variant);
        Assert.Equal("dsw2", axisEntry.EncounterId);
        Assert.Equal(968u, axisEntry.TerritoryId);
        Assert.Equal(788u, axisEntry.CfcId);
        Assert.Equal("duties/dsw2/timeline/encounter.json", axisEntry.Path);
        Assert.EndsWith("duties/dsw2/timeline/encounter.json", dsw2Axis.AbsolutePath!.Replace('\\', '/'));

        Assert.True(resolver.TryResolve("dsw2", ContentPackRoles.JobAxis, "ai.sam", out var dsw2Job));
        var jobEntry = dsw2Job.Entry!;
        Assert.Equal("dsw2", jobEntry.DutyKey);
        Assert.Equal("dsw2", jobEntry.EncounterId);
        Assert.Equal("ai.sam", jobEntry.AcrId);
        Assert.Equal("d1be142297a85c7d", jobEntry.EncounterHash);
        Assert.Equal("duties/dsw2/timeline/jobs/ai.sam/dsw2.job.json", jobEntry.Path);

        Assert.True(resolver.TryResolveJobScript("dsw2", "ai.sam", "P01_P1.cs", out var dsw2Script));
        Assert.Equal(ContentPackResolutionKind.Pack, dsw2Script.Kind);
        Assert.Equal("duties/dsw2/timeline/jobs/ai.sam/P01_P1.cs", dsw2Script.RelativePath);
        Assert.Equal("dsw2", dsw2Script.Entry!.DutyKey);
        Assert.Equal("dsw2", dsw2Script.Entry.EncounterId);

        // 旧 dsr 别名已彻底统一为 dsw2：索引中不存在 dsr 键，按 dsr 查询不命中。
        Assert.DoesNotContain(resolver.Entries, e =>
            string.Equals(e.DutyKey, "dsr", StringComparison.OrdinalIgnoreCase)
            || string.Equals(e.EncounterId, "dsr", StringComparison.OrdinalIgnoreCase));
        Assert.False(resolver.TryResolve("dsr", ContentPackRoles.EncounterAxis, "dsr", out var aliasQuery));
        Assert.Equal(ContentPackResolutionKind.NotFound, aliasQuery.Kind);
        Assert.Null(aliasQuery.AbsolutePath);
        Assert.Null(aliasQuery.Entry);
        Assert.False(resolver.TryResolveEncounterAxis("dsr", out _));
        Assert.False(resolver.TryResolveJobAxis("dsr", "ai.sam", out _));

        // dsw2 绑定策略/标点通过规范 dutyKey 解析；标点 mapId=788 与 CFC 788 对应。
        Assert.True(resolver.TryResolve("dsw2", ContentPackRoles.Strategy, "default", out var dsw2Strategy));
        Assert.Equal("duties/dsw2/strategies.json", dsw2Strategy.Entry!.Path);
        Assert.True(resolver.TryResolve("dsw2", ContentPackRoles.Waymark, "default", out var dsw2Waymark));
        Assert.Equal("duties/dsw2/waymarks.json", dsw2Waymark.Entry!.Path);
        Assert.Equal(788u, dsw2Waymark.Entry.MapId);

        // 1062 硬样本：territoryId 1062 ↔ dutyKey d26snowcloak ↔ scriptKey 1062_snowcloak，三步骤与超时/失败分支。
        Assert.True(resolver.TryResolve("d26snowcloak", ContentPackRoles.Flow, "default", out var flow));
        var flowEntry = flow.Entry!;
        Assert.Equal(1062u, flowEntry.TerritoryId);
        Assert.Equal(27u, flowEntry.CfcId);
        Assert.Equal("bundle", flowEntry.RootAlias);
        Assert.Equal("duties/d26snowcloak/flow.json", flowEntry.Path);
        Assert.Equal(3, flowEntry.ScriptNodes.Count);
        Assert.Equal(["key1_and_door", "gauntlet_room", "key2_and_door"], flowEntry.ScriptNodes.Select(n => n.ScriptStep).ToArray());
        Assert.Equal(["script_key1_and_door", "script_gauntlet_room", "script_key2_and_door"], flowEntry.ScriptNodes.Select(n => n.Id).ToArray());
        Assert.All(flowEntry.ScriptNodes, node => Assert.Equal("1062_snowcloak", node.ScriptKey));
        Assert.Equal(new int?[] { 60, 120, 45 }, flowEntry.ScriptNodes.Select(n => n.ScriptTimeoutSec).ToArray());

        Assert.True(resolver.TryResolve("d26snowcloak", ContentPackRoles.FlowScript, "1062_snowcloak", out var flowScript));
        var scriptEntry = flowScript.Entry!;
        Assert.Equal("1062_snowcloak", scriptEntry.ScriptKey);
        Assert.Equal("d26snowcloak", scriptEntry.DutyKey);
        Assert.Equal(1062u, scriptEntry.TerritoryId);
        Assert.Equal(["key1_and_door", "gauntlet_room", "key2_and_door"], scriptEntry.ScriptSteps.ToArray());
        Assert.Equal("fail", scriptEntry.UnknownStepResult);
        Assert.Equal("duties/d26snowcloak/flow-script.cs", scriptEntry.Path);
        var flowScriptSource = File.ReadAllText(flowScript.AbsolutePath!);
        Assert.Contains("key1_and_door", flowScriptSource);
        Assert.Contains("gauntlet_room", flowScriptSource);
        Assert.Contains("key2_and_door", flowScriptSource);
        Assert.Contains("DutyFlowScriptResult.Fail", flowScriptSource);
        Assert.Contains("TickStep", flowScriptSource);

        // 1036 对照：2 个步骤、15/45 秒超时、同脚本键。
        Assert.True(resolver.TryResolve("d01sastasha", ContentPackRoles.FlowScript, "1036_sastasha", out var flowScript1036));
        Assert.Equal("duties/d01sastasha/flow-script.cs", flowScript1036.Entry!.Path);
        Assert.Equal(["read_memo", "coral_and_switch"], flowScript1036.Entry.ScriptSteps.ToArray());
        Assert.Equal("fail", flowScript1036.Entry.UnknownStepResult);
        Assert.True(resolver.TryResolve("d01sastasha", ContentPackRoles.Flow, "default", out var flow1036));
        Assert.Equal("duties/d01sastasha/flow.json", flow1036.Entry!.Path);
        Assert.Equal(new int?[] { 15, 45 }, flow1036.Entry.ScriptNodes.Select(n => n.ScriptTimeoutSec).ToArray());

        // 流程节点与脚本步骤互为引用：每个 scriptNode 的 scriptKey/step 均可在 flowScript 条目中找到。
        var flowScriptByKey = resolver.Entries
            .Where(e => e.Role == ContentPackRoles.FlowScript)
            .ToDictionary(e => e.ScriptKey!, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(2, flowScriptByKey.Count);
        foreach (var flowAxis in resolver.Entries.Where(e => e.Role == ContentPackRoles.Flow))
        {
            foreach (var node in flowAxis.ScriptNodes)
            {
                Assert.True(flowScriptByKey.TryGetValue(node.ScriptKey, out var owner), $"flow {flowAxis.DutyKey} node '{node.Id}' references missing scriptKey '{node.ScriptKey}'");
                Assert.Contains(node.ScriptStep, owner.ScriptSteps);
                Assert.Equal(flowAxis.DutyKey, owner.DutyKey);
            }
        }
    }

    // 3. M10S 21 轴同 hash、82 折叠脚本与 FRU 7 阶段分支/折叠脚本阶段声明
    [Fact]
    public void OfficialPackCoversM10sAxesFruBranchesAndForecastShape()
    {
        var resolver = LoadOfficial();

        // M10S：21 份职业轴同 hash af7f216a96e396d6；覆盖全部 21 acrId。
        var m10sAxes = resolver.Entries.Where(e => e.DutyKey == "m10s" && e.Role == ContentPackRoles.JobAxis).ToArray();
        Assert.Equal(21, m10sAxes.Length);
        Assert.All(m10sAxes, axis =>
        {
            Assert.Equal("af7f216a96e396d6", axis.EncounterHash);
            Assert.Equal("m10s", axis.EncounterId);
            Assert.Equal(1323u, axis.TerritoryId);
        });
        Assert.Equal(ExpectedAcrIds.OrderBy(x => x, StringComparer.Ordinal), m10sAxes.Select(a => a.AcrId!).OrderBy(x => x, StringComparer.Ordinal));

        var m10sFoldedScripts = m10sAxes.SelectMany(a => a.Files.Select(f => (AcrId: a.AcrId!, File: f))).ToArray();
        Assert.Equal(82, m10sFoldedScripts.Length);
        var bardP03 = Assert.Single(m10sFoldedScripts, s => s.AcrId == "ai.bard" && s.File.Path.EndsWith("P03_p3_p4.cs", StringComparison.Ordinal));
        Assert.Equal(["p3", "p4"], bardP03.File.EffectivePhaseIds.ToArray());
        var mchP03 = Assert.Single(m10sFoldedScripts, s => s.AcrId == "ai.mch" && s.File.Path.EndsWith("P03_p3_p4.cs", StringComparison.Ordinal));
        Assert.Equal(["p3", "p4"], mchP03.File.EffectivePhaseIds.ToArray());
        var samP03 = Assert.Single(m10sFoldedScripts, s => s.AcrId == "ai.sam" && s.File.Path.EndsWith("P03_P3.cs", StringComparison.Ordinal));
        Assert.Equal(["p3"], samP03.File.EffectivePhaseIds.ToArray());

        // M10S 机制脚本组、3 策略、3 标点均位于 duties/m10s/；静态表共 8 条。
        Assert.True(resolver.TryResolve("m10s", ContentPackRoles.EncounterScript, "main", out var m10sScript));
        var scriptFile = Assert.Single(m10sScript.Entry!.Files);
        Assert.Equal("duties/m10s/scripts/M10sEncounterScript.cs", scriptFile.Path);
        Assert.Equal("duties/m10s/scripts", m10sScript.Entry.ScriptDirectory);
        var strategyVariants = resolver.Entries.Where(e => e.DutyKey == "m10s" && e.Role == ContentPackRoles.Strategy).Select(e => e.Variant).OrderBy(v => v, StringComparer.Ordinal).ToArray();
        Assert.Equal(["cn_moogle", "default", "game8"], strategyVariants);
        var waymarkVariants = resolver.Entries.Where(e => e.DutyKey == "m10s" && e.Role == ContentPackRoles.Waymark).Select(e => e.Variant).OrderBy(v => v, StringComparer.Ordinal).ToArray();
        Assert.Equal(["cn_moogle", "default", "game8"], waymarkVariants);
        var m10sWaymark = Assert.Single(resolver.Entries, e => e.DutyKey == "m10s" && e.Role == ContentPackRoles.Waymark && e.Variant == "default");
        Assert.Equal(1071u, m10sWaymark.MapId);
        Assert.Equal(9, resolver.Entries.Count(e => e.Role == ContentPackRoles.Static));

        // FRU：副本轴 7 阶段（含 p3-end/p4-end 过渡阶段），p3/p4 分支与 entryOffsetMs 优先级完整保留。
        var fruAxis = Assert.Single(resolver.Entries, e => e.DutyKey == "fru" && e.Role == ContentPackRoles.EncounterAxis);
        Assert.Equal(["p1", "p2", "p3", "p3-end", "p4", "p4-end", "p5"], fruAxis.PhaseIds.ToArray());
        Assert.Contains("p3-end", fruAxis.BranchTargets);
        Assert.Contains("p4", fruAxis.BranchTargets);
        Assert.Contains("p4-end", fruAxis.BranchTargets);
        Assert.Contains("p5", fruAxis.BranchTargets);
        Assert.DoesNotContain("p1", fruAxis.BranchTargets);
        Assert.True(resolver.TryResolve("fru", ContentPackRoles.EncounterAxis, "fru", out var fruAxisRes));
        Assert.Equal(ContentPackResolutionKind.Pack, fruAxisRes.Kind);
        var fruAxisPath = fruAxisRes.AbsolutePath!.Replace('\\', '/');
        Assert.EndsWith("data/packs/_official/duties/fru/timeline/encounter.json", fruAxisPath);
        using (var document = JsonDocument.Parse(File.ReadAllText(fruAxisRes.AbsolutePath!)))
        {
            var phases = document.RootElement.GetProperty("schedule").GetProperty("phaseGraph").GetProperty("phases").EnumerateArray().ToArray();
            var p3 = phases.Single(p => p.GetProperty("id").GetString() == "p3");
            var p3Transitions = p3.GetProperty("transitions").EnumerateArray()
                .Select(t => (Target: t.GetProperty("targetPhaseId").GetString()!, Priority: t.GetProperty("priority").GetInt32(), EntryOffsetMs: t.TryGetProperty("entryOffsetMs", out var offset) ? offset.GetInt32() : (int?)null))
                .ToArray();
            Assert.Equal(4, p3Transitions.Length);
            Assert.Contains(p3Transitions, t => t.Target == "p3-end" && t.Priority == 3 && t.EntryOffsetMs is null);
            Assert.Contains(p3Transitions, t => t.Target == "p4" && t.Priority == 2 && t.EntryOffsetMs is null);
            Assert.Contains(p3Transitions, t => t.Target == "p4" && t.Priority == 0 && t.EntryOffsetMs == 14220);
            Assert.Contains(p3Transitions, t => t.Target == "p4" && t.Priority == -10 && t.EntryOffsetMs == 20191);

            var p4 = phases.Single(p => p.GetProperty("id").GetString() == "p4");
            var p4Transitions = p4.GetProperty("transitions").EnumerateArray()
                .Select(t => (Target: t.GetProperty("targetPhaseId").GetString()!, Priority: t.GetProperty("priority").GetInt32(), EntryOffsetMs: t.TryGetProperty("entryOffsetMs", out var offset) ? offset.GetInt32() : (int?)null))
                .ToArray();
            Assert.Equal(3, p4Transitions.Length);
            Assert.Contains(p4Transitions, t => t.Target == "p4-end" && t.Priority == 3);
            Assert.Contains(p4Transitions, t => t.Target == "p5" && t.Priority == 2);
            Assert.Contains(p4Transitions, t => t.Target == "p5" && t.Priority == 0 && t.EntryOffsetMs == 10071);
        }

        // FRU 21 份轴同 hash 508e4171ceb50a9f；105 份折叠脚本；ai.blm/ai.bard/ai.sam 的 P03/P04 声明尾部阶段。
        var fruAxes = resolver.Entries.Where(e => e.DutyKey == "fru" && e.Role == ContentPackRoles.JobAxis).ToArray();
        Assert.Equal(21, fruAxes.Length);
        Assert.All(fruAxes, axis => Assert.Equal("508e4171ceb50a9f", axis.EncounterHash));
        Assert.Equal(ExpectedAcrIds.OrderBy(x => x, StringComparer.Ordinal), fruAxes.Select(a => a.AcrId!).OrderBy(x => x, StringComparer.Ordinal));
        var fruFoldedScripts = fruAxes.SelectMany(a => a.Files.Select(f => (AcrId: a.AcrId!, File: f))).ToArray();
        Assert.Equal(105, fruFoldedScripts.Length);
        foreach (var acrId in new[] { "ai.blm", "ai.bard", "ai.sam" })
        {
            var p03 = Assert.Single(fruFoldedScripts, s => s.AcrId == acrId && s.File.Path.EndsWith("P03_P3.cs", StringComparison.Ordinal));
            Assert.Equal(["p3", "p3-end"], p03.File.EffectivePhaseIds.ToArray());
            var p04 = Assert.Single(fruFoldedScripts, s => s.AcrId == acrId && s.File.Path.EndsWith("P04_P4.cs", StringComparison.Ordinal));
            Assert.Equal(["p4", "p4-end"], p04.File.EffectivePhaseIds.ToArray());
        }

        Assert.True(resolver.TryResolveJobScriptByRelativePath("duties/fru/timeline/jobs/ai.blm/P03_P3.cs", out var blmP03));
        Assert.Equal(ContentPackResolutionKind.Pack, blmP03.Kind);
        Assert.EndsWith("duties/fru/timeline/jobs/ai.blm/P03_P3.cs", blmP03.AbsolutePath!.Replace('\\', '/'));
    }

    // 4. 校验器：重复键、同源冲突、角色关联键缺失、Pack v2 jobAxis 禁冗余 scripts[]、schema/origin/packId/sourceId 错误
    [Fact]
    public void ValidatorRejectsDuplicateKeysSameSourceConflictsAndInvalidRoleKeys()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("dup");
        var roots = ContentPackTestFixtures.CreateRoots(temp);
        var manifestSha = ContentPackTestFixtures.WriteFile(roots.BundleRoot, "global/duties/manifest.json", "{}");
        var sharedSha = ContentPackTestFixtures.WriteFile(roots.BundleRoot, "global/duties/shared.json", "{\"shared\":true}");

        // (a) 重复键：同源同 (dutyKey,role,variant) 两次出现；第二条报 DUPLICATE_KEY 并指向 entries[0]。
        var duplicatePack = ContentPackTestFixtures.WritePack(temp, "pack-dup", "dup", "managed", null,
        [
            ContentPackTestFixtures.StaticEntry("duties/manifest", "global/duties/manifest.json", manifestSha),
            ContentPackTestFixtures.StaticEntry("duties/manifest", "global/duties/manifest.json", manifestSha),
        ]);
        var duplicateResult = Validate(duplicatePack, roots);
        Assert.False(duplicateResult.IsValid);
        var duplicateIssue = Assert.Single(duplicateResult.Issues, i => i.Code == "DUPLICATE_KEY");
        Assert.Equal(1, duplicateIssue.EntryIndex);
        Assert.Equal("@global", duplicateIssue.DutyKey);
        Assert.Equal("static", duplicateIssue.Role);
        Assert.Equal("duties/manifest", duplicateIssue.Variant);
        Assert.Equal("global/duties/manifest.json", duplicateIssue.Path);
        Assert.Contains("entries[0]", duplicateIssue.Message);
        Assert.Contains("entries[1]", duplicateIssue.Format());
        Assert.Contains("DUPLICATE_KEY", duplicateIssue.Format());

        // (b) 同源冲突：同路径同哈希但被两个不同身份占用（static 不允许一文件多身份）。
        var conflictPack = ContentPackTestFixtures.WritePack(temp, "pack-conflict", "conflict", "managed", null,
        [
            ContentPackTestFixtures.StaticEntry("a", "global/duties/shared.json", sharedSha),
            ContentPackTestFixtures.StaticEntry("b", "global/duties/shared.json", sharedSha),
        ]);
        var conflictResult = Validate(conflictPack, roots);
        Assert.False(conflictResult.IsValid);
        var conflictIssue = Assert.Single(conflictResult.Issues, i => i.Code == "SAME_SOURCE_CONFLICT");
        Assert.Equal(1, conflictIssue.EntryIndex);
        Assert.Equal("global/duties/shared.json", conflictIssue.Path);
        Assert.Contains("entries[0]", conflictIssue.Message);

        // (c) 同键不同内容：同时命中 DUPLICATE_KEY + SAME_SOURCE_CONFLICT。
        var otherSha = ContentPackTestFixtures.WriteFile(roots.BundleRoot, "global/duties/other.json", "{\"other\":true}");
        var mixedPack = ContentPackTestFixtures.WritePack(temp, "pack-mixed", "mixed", "managed", null,
        [
            ContentPackTestFixtures.StaticEntry("duties/manifest", "global/duties/manifest.json", manifestSha),
            ContentPackTestFixtures.StaticEntry("duties/manifest", "global/duties/other.json", otherSha),
        ]);
        var mixedResult = Validate(mixedPack, roots);
        Assert.False(mixedResult.IsValid);
        Assert.Contains(mixedResult.Issues, i => i.EntryIndex == 1 && i.Code == "DUPLICATE_KEY");
        Assert.Contains(mixedResult.Issues, i => i.EntryIndex == 1 && i.Code == "SAME_SOURCE_CONFLICT");

        // (d) 角色关联键缺失：strategy 缺 strategyId、waymark 缺 mapId、forecast 缺 encounterHash、jobAxis 带冗余 scripts[]。
        var strategySha = ContentPackTestFixtures.WriteFile(roots.BundleRoot, "duties/m10s/strategies.json", "{\"strategies\":[]}");
        var waymarkSha = ContentPackTestFixtures.WriteFile(roots.BundleRoot, "duties/m10s/waymarks.json", "{\"presets\":[]}");
        var forecastSha = ContentPackTestFixtures.WriteFile(roots.BundleRoot, "duties/m10s/timeline/forecast.json", "{}");
        var jobSha = ContentPackTestFixtures.WriteFile(roots.BundleRoot, "duties/m10s/timeline/jobs/ai.sam/m10s.job.json", "{\"scripts\":[\"P1.cs\"]}");
        var scriptSha = ContentPackTestFixtures.WriteFile(roots.BundleRoot, "duties/m10s/timeline/jobs/ai.sam/P1.cs", "// p1");
        var roleKeyPack = ContentPackTestFixtures.WritePack(temp, "pack-rolekeys", "rolekeys", "managed", null,
        [
            ContentPackTestFixtures.Entry("m10s", ContentPackRoles.Strategy, "default", "bundle", "duties/m10s/strategies.json", strategySha),
            ContentPackTestFixtures.Entry("m10s", ContentPackRoles.Waymark, "default", "bundle", "duties/m10s/waymarks.json", waymarkSha, e => e["strategyId"] = "default"),
            ContentPackTestFixtures.Entry("m10s", ContentPackRoles.Forecast, "m10s", "bundle", "duties/m10s/timeline/forecast.json", forecastSha, e => e["encounterId"] = "m10s"),
        ]);
        var roleKeyResult = Validate(roleKeyPack, roots);
        Assert.False(roleKeyResult.IsValid);
        Assert.Contains(roleKeyResult.Issues, i => i.Code == "ROLE_KEY_MISMATCH" && i.Role == ContentPackRoles.Strategy);
        Assert.Contains(roleKeyResult.Issues, i => i.Code == "ROLE_KEY_MISMATCH" && i.Role == ContentPackRoles.Waymark);
        Assert.Contains(roleKeyResult.Issues, i => i.Code == "ROLE_KEY_MISMATCH" && i.Role == ContentPackRoles.Forecast);
        Assert.All(roleKeyResult.Issues, i => Assert.NotNull(i.Format()));

        // Pack v2 jobAxis 不允许冗余 scripts[]（须独立于上述损坏 dutyIndex，以便进入 L2 jobShard 校验）。
        var jobAxisPack = ContentPackTestFixtures.WritePack(temp, "pack-jobscripts", "jobscripts", "managed", null,
        [
            ContentPackTestFixtures.Entry("m10s", ContentPackRoles.JobAxis, "ai.sam", "bundle", "duties/m10s/timeline/jobs/ai.sam/m10s.job.json", jobSha, e =>
            {
                e["encounterId"] = "m10s";
                e["acrId"] = "ai.sam";
                e["encounterHash"] = "0123456789abcdef";
                e["scripts"] = new JsonArray("duties/m10s/timeline/jobs/ai.sam/P1.cs");
                e["files"] = new JsonArray(ContentPackTestFixtures.JobAxisFile("duties/m10s/timeline/jobs/ai.sam/P1.cs", scriptSha));
            }),
        ]);
        var jobAxisResult = Validate(jobAxisPack, roots);
        Assert.False(jobAxisResult.IsValid);
        Assert.Contains(jobAxisResult.Issues, i => i.Code == "ROLE_KEY_MISMATCH" && i.Role == ContentPackRoles.JobAxis);

        // (e) 包级 schema/packId/origin/version/sourceId/缺失顶层数组错误均定位到 pack。
        var badDoc = new JsonObject
        {
            ["schema"] = "wrong-schema",
            ["schemaVersion"] = 1,
            ["packId"] = "bad id",
            ["origin"] = "official",
            ["sourceId"] = "actual-source",
            ["version"] = "",
            ["priority"] = "not-an-int",
            ["static"] = new JsonArray(),
            ["dutyIndexes"] = new JsonArray(),
            ["dutyBuckets"] = new JsonArray(),
        };
        var badPackDir = Path.Combine(temp.Path, "pack-bad-doc");
        ContentPackTestFixtures.WritePackFile(badPackDir, badDoc);
        var badResult = ContentPackValidator.Validate(badPackDir, roots, expectedSourceId: "expected-source");
        Assert.False(badResult.IsValid);
        Assert.Contains(badResult.Issues, i => i.Code == "SCHEMA_UNSUPPORTED");
        Assert.Contains(badResult.Issues, i => i.Code == "PACK_ID_INVALID");
        Assert.Contains(badResult.Issues, i => i.Code == "ORIGIN_INVALID");
        Assert.Contains(badResult.Issues, i => i.Code == "PACK_FIELD_INVALID");
        Assert.Contains(badResult.Issues, i => i.Code == "SOURCE_ID_MISMATCH");
        Assert.All(badResult.Issues, i => Assert.Null(i.EntryIndex));
    }

    // 5. 校验器：路径越界（..）、绝对路径、设备名、越界/遗留根别名、禁止前缀、符号链接/联接逃逸
    [Fact]
    public void ValidatorRejectsTraversalAbsolutePathsDevicesBadRootsAndSymlinkEscape()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("paths");
        var roots = ContentPackTestFixtures.CreateRoots(temp);
        var manifestSha = ContentPackTestFixtures.WriteFile(roots.BundleRoot, "global/duties/manifest.json", "{}");

        // (a) .. 路径穿越
        var traversalPack = ContentPackTestFixtures.WritePack(temp, "pack-traversal", "traversal", "managed", null,
        [
            ContentPackTestFixtures.StaticEntry("duties/manifest", "../outside/secret.txt", manifestSha),
        ]);
        var traversalResult = Validate(traversalPack, roots);
        var traversalIssue = Assert.Single(traversalResult.Issues);
        Assert.Equal("PATH_TRAVERSAL", traversalIssue.Code);
        Assert.Equal(0, traversalIssue.EntryIndex);
        Assert.Equal("../outside/secret.txt", traversalIssue.Path);
        Assert.Contains("entries[0]", traversalIssue.Format());

        // (b) 绝对路径（盘符）
        var absolutePack = ContentPackTestFixtures.WritePack(temp, "pack-absolute", "absolute", "managed", null,
        [
            ContentPackTestFixtures.StaticEntry("duties/manifest", "C:/outside/secret.txt", manifestSha),
        ]);
        var absoluteResult = Validate(absolutePack, roots);
        var absoluteIssue = Assert.Single(absoluteResult.Issues);
        Assert.Equal("PATH_ABSOLUTE", absoluteIssue.Code);
        Assert.Equal(0, absoluteIssue.EntryIndex);

        // (c) Windows 设备名（含扩展名变体）
        var devicePack = ContentPackTestFixtures.WritePack(temp, "pack-device", "device", "managed", null,
        [
            ContentPackTestFixtures.StaticEntry("con", "global/CON", manifestSha),
            ContentPackTestFixtures.StaticEntry("nul", "global/nul.txt", manifestSha),
        ]);
        var deviceResult = Validate(devicePack, roots);
        Assert.False(deviceResult.IsValid);
        var deviceIssues = deviceResult.Issues.Where(i => i.Code == "DEVICE_NAME").ToArray();
        Assert.Equal(2, deviceIssues.Length);
        Assert.Equal([0, 1], deviceIssues.Select(i => i.EntryIndex!.Value).OrderBy(i => i).ToArray());

        // (d) 越界与遗留根别名（仅 bundle 允许；旧 duties/timeline 与任意自定义别名均拒绝）
        var rootAliasDoc = ContentPackTestFixtures.PackDocument("rootalias2", "managed", null,
        [
            ContentPackTestFixtures.StaticEntry("duties/manifest", "global/duties/manifest.json", manifestSha, root: "secrets"),
            ContentPackTestFixtures.StaticEntry("duties/legacy", "global/duties/manifest.json", manifestSha, root: "duties"),
        ]);
        var rootAliasDir = Path.Combine(temp.Path, "pack-rootalias2");
        ContentPackTestFixtures.WritePackFile(rootAliasDir, rootAliasDoc);
        var rootAliasResult = Validate(rootAliasDir, roots);
        Assert.Equal(2, rootAliasResult.Issues.Count(i => i.Code == "ROOT_ALIAS_INVALID"));
        Assert.Contains(rootAliasResult.Issues, i => i.EntryIndex == 0 && i.Code == "ROOT_ALIAS_INVALID" && i.Message.Contains("only 'bundle'", StringComparison.Ordinal));

        // (e) 符号链接/联接逃逸：global/linked 指向根外目录，拒绝且不读外部文件。
        var outsideDir = Path.Combine(temp.Path, "outside");
        Directory.CreateDirectory(outsideDir);
        var outsideFile = Path.Combine(outsideDir, "secret.txt");
        File.WriteAllText(outsideFile, "outside-secret");
        var outsideSha = ContentPackPathPolicy.Sha256File(outsideFile);
        var linkPath = Path.Combine(roots.GlobalRoot, "linked");
        Assert.True(ContentPackTestFixtures.TryCreateDirectoryLink(linkPath, outsideDir), "无法创建符号链接/junction 夹具");
        try
        {
            var symlinkPack = ContentPackTestFixtures.WritePack(temp, "pack-symlink", "symlink", "managed", null,
            [
                ContentPackTestFixtures.StaticEntry("duties/linked", "global/linked/secret.txt", outsideSha),
            ]);
            var symlinkResult = Validate(symlinkPack, roots);
            Assert.False(symlinkResult.IsValid);
            var symlinkIssue = Assert.Single(symlinkResult.Issues);
            Assert.Equal("SYMLINK_ESCAPE", symlinkIssue.Code);
            Assert.Equal(0, symlinkIssue.EntryIndex);
            Assert.Equal("global/linked/secret.txt", symlinkIssue.Path);
            Assert.Contains("linked", symlinkIssue.Message);
        }
        finally
        {
            try { Directory.Delete(linkPath); } catch { /* Best-effort link cleanup. */ }
        }

        // (f) 反斜杠路径与禁止的遗留/系统前缀同样拒绝。
        var badPrefixPack = ContentPackTestFixtures.WritePack(temp, "pack-badprefix", "badprefix", "managed", null,
        [
            ContentPackTestFixtures.StaticEntry("duties/backslash", "global/sub\\manifest.json", manifestSha),
            ContentPackTestFixtures.StaticEntry("duties/legacy-timeline", "timeline/encounters/m10s.json", manifestSha),
            ContentPackTestFixtures.StaticEntry("duties/index-prefix", "index/duties/m10s.index.json", manifestSha),
        ]);
        var badPrefixResult = Validate(badPrefixPack, roots);
        Assert.Equal(3, badPrefixResult.Issues.Count(i => i.Code == "PATH_INVALID"));
    }

    // 6. 校验器：不存在文件、哈希失配、overworld 条目一律拒绝
    [Fact]
    public void ValidatorRejectsMissingFilesHashMismatchAndOverworldEntries()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("filecheck");
        var roots = ContentPackTestFixtures.CreateRoots(temp);
        var manifestSha = ContentPackTestFixtures.WriteFile(roots.BundleRoot, "global/duties/manifest.json", "{}");

        // (a) 不存在文件
        var missingPack = ContentPackTestFixtures.WritePack(temp, "pack-missing", "missing", "managed", null,
        [
            ContentPackTestFixtures.StaticEntry("duties/missing", "global/duties/missing.json", manifestSha),
        ]);
        var missingResult = Validate(missingPack, roots);
        var missingIssue = Assert.Single(missingResult.Issues);
        Assert.Equal("FILE_NOT_FOUND", missingIssue.Code);
        Assert.Equal(0, missingIssue.EntryIndex);
        Assert.Equal("global/duties/missing.json", missingIssue.Path);

        // (b) 哈希失配（条目声明的哈希与文件实际内容不一致）
        var wrongHashPack = ContentPackTestFixtures.WritePack(temp, "pack-hash", "hash", "managed", null,
        [
            ContentPackTestFixtures.StaticEntry("duties/manifest", "global/duties/manifest.json", Sha256Zeros()),
        ]);
        var wrongHashResult = Validate(wrongHashPack, roots);
        var wrongHashIssue = Assert.Single(wrongHashResult.Issues);
        Assert.Equal("HASH_MISMATCH", wrongHashIssue.Code);
        Assert.Equal(0, wrongHashIssue.EntryIndex);
        Assert.Equal("@global", wrongHashIssue.DutyKey);
        Assert.Equal("global/duties/manifest.json", wrongHashIssue.Path);
        Assert.Equal(ContentPackPathPolicy.Sha256File(Path.Combine(roots.BundleRoot, "global", "duties", "manifest.json")), manifestSha);

        // (c) overworld 路径与 overworld entryKey 均不得进入包（不静默激活）。
        var overworldRegistry = "{\"schemaVersion\":1,\"entries\":[{\"entryKey\":\"fate_test\",\"dataId\":999999}]}";
        var overworldSha = ContentPackTestFixtures.WriteFile(roots.BundleRoot, "global/overworld/overworld.json", overworldRegistry);
        var overworldDoc = ContentPackTestFixtures.PackDocument("overworld", "managed", null,
        [
            ContentPackTestFixtures.StaticEntry("overworld/registry", "global/overworld/overworld.json", overworldSha, tableId: "overworld"),
            ContentPackTestFixtures.Entry("fate_test", ContentPackRoles.Static, "fate", "bundle", "global/duties/manifest.json", manifestSha, e => e["tableId"] = "fate"),
        ]);
        var overworldPackDir = Path.Combine(temp.Path, "pack-overworld");
        ContentPackTestFixtures.WritePackFile(overworldPackDir, overworldDoc);
        var overworldResult = Validate(overworldPackDir, roots);
        Assert.False(overworldResult.IsValid);
        var overworldIssues = overworldResult.Issues.Where(i => i.Code == "OVERWORLD_NOT_INDEXABLE").ToArray();
        Assert.Equal(2, overworldIssues.Length);
        Assert.Equal([0, 1], overworldIssues.Select(i => i.EntryIndex!.Value).OrderBy(i => i).ToArray());
        Assert.Contains(overworldIssues, i => i.DutyKey == "@global" && i.Path == "global/overworld/overworld.json");
        Assert.Contains(overworldIssues, i => i.DutyKey == "fate_test" && i.Path == "global/duties/manifest.json");
    }

    // 7. 跨来源同名同哈希并存、不折叠；同 sourceId 跨包重复键按同源冲突排除
    [Fact]
    public void CrossRepositorySameNameSameHashCoexistsAndSameSourceConflictsFail()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("cross");
        var alphaRoots = ContentPackTestFixtures.CreateRoots(temp, "alpha-");
        var betaRoots = ContentPackTestFixtures.CreateRoots(temp, "beta-");
        const string content = "{\"strategies\":[]}";
        var alphaSha = ContentPackTestFixtures.WriteFile(alphaRoots.BundleRoot, "duties/m10s/strategies.json", content);
        var betaSha = ContentPackTestFixtures.WriteFile(betaRoots.BundleRoot, "duties/m10s/strategies.json", content);
        Assert.Equal(alphaSha, betaSha);

        var alphaEntry = ContentPackTestFixtures.Entry("m10s", ContentPackRoles.Strategy, "default", "bundle", "duties/m10s/strategies.json", alphaSha, e => e["strategyId"] = "default");
        var betaEntry = ContentPackTestFixtures.Entry("m10s", ContentPackRoles.Strategy, "default", "bundle", "duties/m10s/strategies.json", betaSha, e => e["strategyId"] = "default");
        ContentPackTestFixtures.WritePackV2(alphaRoots.BundleRoot, "alpha", "managed", "alpha", [alphaEntry]);
        ContentPackTestFixtures.WritePackV2(betaRoots.BundleRoot, "beta", "managed", "beta", [betaEntry]);

        var resolver = ContentPackResolver.Load(
        [
            new ContentPackSource(alphaRoots.BundleRoot),
            new ContentPackSource(betaRoots.BundleRoot),
        ]);
        Assert.Empty(resolver.LoadIssues);
        Assert.Equal(2, resolver.Entries.Count);
        Assert.Equal(2, resolver.Entries.Select(e => e.SourceId).Distinct(StringComparer.OrdinalIgnoreCase).Count());

        // 同名同哈希跨来源不折叠：ResolveAll 返回两条，各自 sourceId/packId/绝对路径不同，哈希相同。
        var all = resolver.ResolveAll("m10s", ContentPackRoles.Strategy, "default");
        Assert.Equal(2, all.Count);
        Assert.All(all, r =>
        {
            Assert.Equal(ContentPackResolutionKind.Pack, r.Kind);
            Assert.Equal("m10s", r.DutyKey);
            Assert.Equal("default", r.Variant);
            Assert.NotNull(r.Entry);
            Assert.Equal(alphaSha, r.Entry!.Sha256);
            Assert.True(File.Exists(r.AbsolutePath!));
        });
        Assert.Equal(["alpha", "beta"], all.Select(r => r.SourceId!).OrderBy(s => s, StringComparer.Ordinal).ToArray());
        Assert.Equal(["alpha", "beta"], all.Select(r => r.PackId!).OrderBy(s => s, StringComparer.Ordinal).ToArray());
        Assert.Equal(2, all.Select(r => Path.GetFullPath(r.AbsolutePath!)).Distinct(StringComparer.OrdinalIgnoreCase).Count());

        // 指定 sourceId 可唯一选择；不指定时两个来源并存视为歧义（不暗中择一）。
        Assert.True(resolver.TryResolve("m10s", ContentPackRoles.Strategy, "default", sourceId: "beta", out var betaPicked));
        Assert.Equal("beta", betaPicked.SourceId);
        Assert.EndsWith(Path.Combine("duties", "m10s", "strategies.json"), betaPicked.AbsolutePath!);
        Assert.StartsWith(Path.GetFullPath(betaRoots.BundleRoot), Path.GetFullPath(betaPicked.AbsolutePath!), StringComparison.OrdinalIgnoreCase);
        Assert.False(resolver.TryResolve("m10s", ContentPackRoles.Strategy, "default", out var ambiguous));
        Assert.Equal("ambiguous-sources", ambiguous.Reason);

        // 同 sourceId 跨包重复键 → SAME_SOURCE_CONFLICT，双方条目均排除。
        var gamma1Roots = ContentPackTestFixtures.CreateRoots(temp, "gamma1-");
        var gamma2Roots = ContentPackTestFixtures.CreateRoots(temp, "gamma2-");
        var g1Sha = ContentPackTestFixtures.WriteFile(gamma1Roots.BundleRoot, "duties/m10s/strategies.json", content);
        var g2Sha = ContentPackTestFixtures.WriteFile(gamma2Roots.BundleRoot, "duties/m10s/strategies.json", content);
        ContentPackTestFixtures.WritePackV2(gamma1Roots.BundleRoot, "gamma1", "managed", "shared-source",
        [
            ContentPackTestFixtures.Entry("m10s", ContentPackRoles.Strategy, "default", "bundle", "duties/m10s/strategies.json", g1Sha, e => e["strategyId"] = "default"),
        ]);
        ContentPackTestFixtures.WritePackV2(gamma2Roots.BundleRoot, "gamma2", "managed", "shared-source",
        [
            ContentPackTestFixtures.Entry("m10s", ContentPackRoles.Strategy, "default", "bundle", "duties/m10s/strategies.json", g2Sha, e => e["strategyId"] = "default"),
        ]);
        var conflictResolver = ContentPackResolver.Load(
        [
            new ContentPackSource(gamma1Roots.BundleRoot),
            new ContentPackSource(gamma2Roots.BundleRoot),
        ]);
        Assert.Contains(conflictResolver.LoadIssues, i => i.Code == "SAME_SOURCE_CONFLICT" && i.DutyKey == "m10s" && i.Role == ContentPackRoles.Strategy);
        Assert.True(conflictResolver.IsEmpty);
        Assert.DoesNotContain(conflictResolver.Entries, e => e.DutyKey == "m10s" && e.Role == ContentPackRoles.Strategy);
        Assert.Empty(conflictResolver.ResolveAll("m10s", ContentPackRoles.Strategy, "default"));
    }

    // 8. 缺包/损坏：整包拒绝且不回退任何旧根（旧 duties/timeline 布局不再被解析）
    [Fact]
    public void ResolverReturnsNotFoundWhenPackMissingOrInvalidAndNeverFallsBackToLegacyRoots()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("legacy");
        var missingPackDir = Path.Combine(temp.Path, "no-such-pack");
        var missing = ContentPackResolver.Load([new ContentPackSource(missingPackDir)]);
        Assert.Contains(missing.LoadIssues, i => i.Code == "PACK_NOT_FOUND");
        Assert.True(missing.IsEmpty);
        Assert.Empty(missing.Entries);
        foreach (var query in new (string DutyKey, string Role, string? Variant)[]
        {
            ("m10s", ContentPackRoles.EncounterScript, "main"),
            ("m10s", ContentPackRoles.Strategy, "default"),
            ("m10s", ContentPackRoles.EncounterAxis, "m10s"),
            ("m10s", ContentPackRoles.JobAxis, "ai.sam"),
            ("@global", ContentPackRoles.Static, "duties/manifest"),
            ("@global", ContentPackRoles.Static, "i18n/game-dict"),
        })
        {
            Assert.False(missing.TryResolve(query.DutyKey, query.Role, query.Variant, out var resolution), $"{query.Role}/{query.Variant} must not resolve without a pack");
            Assert.Equal(ContentPackResolutionKind.NotFound, resolution.Kind);
            Assert.Null(resolution.AbsolutePath);
            Assert.Null(resolution.Entry);
            Assert.Empty(missing.ResolveAll(query.DutyKey, query.Role, query.Variant));
        }

        // 只有散落 global/duties 目录、没有 pack.json 的目录：也不能被发现或解析。
        using var loose = new ContentPackTestFixtures.TempDirectory("loose");
        ContentPackTestFixtures.WriteFile(loose.Path, "global/duties/manifest.json", "{}");
        ContentPackTestFixtures.WriteFile(loose.Path, "duties/m10s/strategies.json", "{\"strategies\":[]}");
        ContentPackTestFixtures.WriteFile(loose.Path, "duties/m10s/timeline/encounter.json", "{}");
        var looseResolver = ContentPackResolver.Load([new ContentPackSource(loose.Path)]);
        Assert.Contains(looseResolver.LoadIssues, i => i.Code == "PACK_NOT_FOUND");
        Assert.True(looseResolver.IsEmpty);
        Assert.False(looseResolver.TryResolve("m10s", ContentPackRoles.Strategy, "default", out _));
        Assert.False(ContentPackLocator.TryCreate(Path.Combine(loose.Path, "duties"), out _));
        Assert.False(ContentPackLocator.TryCreate(Path.Combine(loose.Path, "global"), out _));

        // 包损坏（哈希失配）：整包拒绝，不部分放行，也不回退旧根。
        var badRoots = ContentPackTestFixtures.CreateRoots(temp, "bad-");
        ContentPackTestFixtures.WriteFile(badRoots.BundleRoot, "global/duties/manifest.json", "{}");
        ContentPackTestFixtures.WritePackV2(badRoots.BundleRoot, "bad", "managed", null,
        [
            ContentPackTestFixtures.StaticEntry("duties/manifest", "global/duties/manifest.json", Sha256Zeros()),
        ]);
        var badResolver = ContentPackResolver.Load([new ContentPackSource(badRoots.BundleRoot)]);
        Assert.Contains(badResolver.LoadIssues, i => i.Code == "HASH_MISMATCH" && i.EntryIndex == 0);
        Assert.True(badResolver.IsEmpty);
        Assert.False(badResolver.TryResolve("@global", ContentPackRoles.Static, "duties/manifest", out var manifestFallback));
        Assert.Equal(ContentPackResolutionKind.NotFound, manifestFallback.Kind);
        Assert.Null(manifestFallback.AbsolutePath);
        Assert.Null(manifestFallback.Entry);
    }

    // 9. 官方包允许按需解析 overworldScript 与 static:overworld/registry；非官方/错误角色/removed_* 仍拒绝
    [Fact]
    public void ResolverKeepsOverworldUnresolvableAndNeverActivatesFromPack()
    {
        var resolver = LoadOfficial();
        Assert.True(resolver.IsOverworldDutyKey("fate_archaeotania"));
        Assert.True(resolver.IsOverworldDutyKey("hunt_aegeiros"));
        Assert.True(resolver.IsOverworldDutyKey("goldsaucer_the_slice_is_right"));
        Assert.False(resolver.IsOverworldDutyKey("m10s"));

        // 官方索引包含 194 条 overworldScript 与 1 条 static:overworld/registry，零 encounterScript 伪造条目。
        Assert.DoesNotContain(resolver.Entries, e =>
            e.Role == ContentPackRoles.EncounterScript && e.DutyKey.StartsWith("fate_", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(194, resolver.Entries.Count(e => e.Role == ContentPackRoles.OverworldScript));
        Assert.True(resolver.TryResolve("@global", ContentPackRoles.Static, "overworld/registry", out var registryRes));
        Assert.Equal(ContentPackResolutionKind.Pack, registryRes.Kind);
        Assert.True(resolver.TryResolve("fate_archaeotania", ContentPackRoles.OverworldScript, "main", out var archRes));
        Assert.Equal(ContentPackResolutionKind.Pack, archRes.Kind);
        Assert.True(resolver.TryResolveEntryFiles(archRes.Entry!, out var archFiles));
        Assert.Single(archFiles);

        // removed_* 在任何角色下都恒拒绝。
        Assert.False(resolver.TryResolve("removed_unreal_un1ultima", ContentPackRoles.OverworldScript, "main", out var removedRes));
        Assert.Equal("overworld-removed", removedRes.Reason);

        // 错误角色查询仍拒绝（overworld-legacy-only）。
        foreach (var query in new (string DutyKey, string Role, string Variant)[]
        {
            ("fate_archaeotania", ContentPackRoles.EncounterScript, "main"),
            ("fate_archaeotania", ContentPackRoles.FlowScript, "fate_archaeotania"),
            ("hunt_aegeiros", ContentPackRoles.EncounterScript, "main"),
            ("fate_darkscale1", ContentPackRoles.Strategy, "default"),
        })
        {
            Assert.False(resolver.TryResolve(query.DutyKey, query.Role, query.Variant, out var resolution), $"overworld {query.DutyKey} must stay unresolved under role {query.Role}");
            Assert.Equal(ContentPackResolutionKind.NotFound, resolution.Kind);
            Assert.Equal("overworld-legacy-only", resolution.Reason);
            Assert.Null(resolution.AbsolutePath);
            Assert.Null(resolution.Entry);
            Assert.Empty(resolver.ResolveAll(query.DutyKey, query.Role, query.Variant));
        }

        // 对照：普通副本包内解析仍工作，且路径不落在 overworld 目录。
        Assert.True(resolver.TryResolve("d26snowcloak", ContentPackRoles.EncounterScript, "main", out var normalScript));
        Assert.Equal(ContentPackResolutionKind.Pack, normalScript.Kind);
        Assert.False(RelativePath(RepoRoot(), normalScript.AbsolutePath!).Contains("overworld", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("entries")]
    [InlineData("shards")]
    public void DistributionRejectsLegacyFieldsWithoutChangingInstalledPackCompatibility(string field)
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("mixed-schema");
        var roots = ContentPackTestFixtures.CreateRoots(temp);
        ContentPackTestFixtures.WritePackV2(roots.BundleRoot, "mixed", "managed", "mixed", []);
        var path = Path.Combine(roots.BundleRoot, "pack.json");
        var manifest = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        manifest[field] = field == "entries" ? new JsonArray() : null;
        File.WriteAllText(path, manifest.ToJsonString());

        var installed = ContentPackValidator.Validate(roots.BundleRoot, roots);
        Assert.True(installed.IsValid, string.Join(Environment.NewLine, installed.Issues.Select(i => i.Format())));
        Assert.True(ContentPackValidator.Validate(roots.BundleRoot, roots, mode: ContentPackValidationMode.IndexOnly).IsValid);
        var release = ContentPackValidator.ValidateForDistribution(roots.BundleRoot, roots);
        Assert.Contains(release.Issues, i => i.Code == "LEGACY_MANIFEST_FIELD");
    }

    [Theory]
    [InlineData(null, null, false)]
    [InlineData("demo", "wrong", false)]
    [InlineData("other", "demo", false)]
    [InlineData("demo", "demo", true)]
    [InlineData("demo", "demo", true, "FORECAST")]
    [InlineData("demo", "DEMO", true)]
    public void DistributedForecastRequiresItsOwnEncounterAxisEvenWithNoPhases(
        string? duty, string? encounter, bool valid, string? source = null)
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("forecast-reference");
        var roots = ContentPackTestFixtures.CreateRoots(temp);
        const string path = "duties/demo/timeline/forecast.json";
        var revision = TimelineScheduleHash.Of(new TimelineSchedule(60_000, [], [], [], []));
        var sha = ContentPackTestFixtures.WriteFile(roots.BundleRoot, path,
            $$$"""{"schemaVersion":1,"dutyKey":"demo","encounterId":"demo","encounterHash":"{{{revision}}}","coverage":[],"windows":[]}""");
        var forecast = ContentPackTestFixtures.Entry("demo", ContentPackRoles.Forecast, "demo", "bundle", path, sha, e =>
        {
            if (source is not null)
                e["sourceId"] = source;
            e["encounterId"] = "demo";
            e["encounterHash"] = revision;
        });
        var entries = new List<JsonObject> { forecast };
        if (duty is not null && encounter is not null)
        {
            var axisPath = $"duties/{duty}/timeline/encounter.json";
            var axisSha = ContentPackTestFixtures.WriteFile(roots.BundleRoot, axisPath,
                JsonSerializer.Serialize(new { id = encounter, territoryId = 1001, contentId = 2001, schedule = new { lengthMs = 60_000 } }));
            entries.Add(ContentPackTestFixtures.Entry(duty, ContentPackRoles.EncounterAxis, encounter, "bundle", axisPath, axisSha, e =>
            {
                e["encounterId"] = encounter;
                e["territoryId"] = 1001;
                e["cfcId"] = 2001;
            }));
        }
        ContentPackTestFixtures.WritePackV2(roots.BundleRoot, "forecast", "managed", null, entries);
        var result = ContentPackValidator.ValidateForDistribution(roots.BundleRoot, roots);
        if (valid)
            Assert.True(result.IsValid, string.Join(Environment.NewLine, result.Issues.Select(i => i.Format())));
        else
            Assert.Contains(result.Issues, i => i.Code == "CROSS_REFERENCE" && i.Role == ContentPackRoles.Forecast);
    }

    // 10. forecast 角色：合法条目校验/解析，绑定键 encounterId+encounterHash 必需
    [Fact]
    public void StandaloneManagedForecastPreservesBindingMetadataForRuntimeAxisLookup()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("forecast");
        var roots = ContentPackTestFixtures.CreateRoots(temp);
        const string forecastPath = "duties/demo/timeline/forecast.json";
        var forecastSha = ContentPackTestFixtures.WriteFile(roots.BundleRoot, forecastPath,
            "{\"schemaVersion\":1,\"dutyKey\":\"demo\",\"encounterId\":\"demo\",\"encounterHash\":\"0123456789abcdef\",\"coverage\":[],\"windows\":[]}");
        var forecastEntry = ContentPackTestFixtures.Entry("demo", ContentPackRoles.Forecast, "demo", "bundle", forecastPath, forecastSha, e =>
        {
            e["encounterId"] = "demo";
            e["encounterHash"] = "0123456789abcdef";
        });
        ContentPackTestFixtures.WritePackV2(roots.BundleRoot, "forecast", "managed", null, [forecastEntry]);
        var validation = Validate(roots.BundleRoot, roots);
        Assert.True(validation.IsValid, string.Join(Environment.NewLine, validation.Issues.Select(i => i.Format())));
        var resolver = ContentPackResolver.Load([new ContentPackSource(roots.BundleRoot)]);
        Assert.Empty(resolver.LoadIssues);
        Assert.True(resolver.TryResolve("demo", ContentPackRoles.Forecast, "demo", out var resolved));
        Assert.Equal(ContentPackResolutionKind.Pack, resolved.Kind);
        Assert.Equal("0123456789abcdef", resolved.Entry!.EncounterHash);
        Assert.Equal("demo", resolved.Entry.EncounterId);
        Assert.Equal(Path.GetFullPath(ContentPackTestFixtures.RootFile(roots, "bundle", forecastPath)), resolved.AbsolutePath);

        // 缺 encounterHash 的 forecast 条目必须被拒绝（不存在“无绑定预报”）。
        var badEntry = ContentPackTestFixtures.Entry("demo", ContentPackRoles.Forecast, "demo", "bundle", forecastPath, forecastSha, e => e["encounterId"] = "demo");
        ContentPackTestFixtures.WritePackV2(roots.BundleRoot, "forecastbad", "managed", null, [badEntry]);
        var badValidation = Validate(roots.BundleRoot, roots);
        Assert.False(badValidation.IsValid);
        Assert.Contains(badValidation.Issues, i => i.Code == "ROLE_KEY_MISMATCH" && i.Role == ContentPackRoles.Forecast);
    }

    // 11. 定位器：由包内 duties/global 目录、包目录、Packs 根发现官方包；无 pack.json 的散落目录不发现
    [Fact]
    public void LocatorFindsOfficialPackFromPackSubtreeAndRejectsLooseRoots()
    {
        var repoRoot = RepoRoot();
        var packDir = Path.Combine(repoRoot, "data", "packs", "_official");
        var duties = Path.Combine(packDir, "duties");
        var globalDir = Path.Combine(packDir, "global");

        Assert.True(ContentPackLocator.TryCreate(duties, out var dutiesResolver));
        Assert.False(dutiesResolver.IsEmpty);
        Assert.True(dutiesResolver.TryResolveEncounterAxis("m10s", out var axis));
        Assert.Equal(ContentPackResolutionKind.Pack, axis.Kind);
        Assert.Equal(Path.Combine(packDir, "duties", "m10s", "timeline", "encounter.json"), axis.AbsolutePath);
        Assert.True(dutiesResolver.TryResolve("m10s", ContentPackRoles.EncounterScript, "main", out var scriptGroup));
        Assert.Equal(ContentPackResolutionKind.Pack, scriptGroup.Kind);
        Assert.NotNull(scriptGroup.Entry);
        Assert.True(dutiesResolver.TryResolveEntryFiles(scriptGroup.Entry!, out var files));
        Assert.Equal(Path.Combine(packDir, "duties", "m10s", "scripts", "M10sEncounterScript.cs"), Assert.Single(files));

        Assert.True(ContentPackLocator.TryResolvePackDirectory(duties, out var fromDuties));
        Assert.Equal(packDir, fromDuties);
        Assert.True(ContentPackLocator.TryResolvePackDirectory(globalDir, out var fromGlobal));
        Assert.Equal(packDir, fromGlobal);
        Assert.True(ContentPackLocator.TryResolvePackDirectory(Path.Combine(repoRoot, "data", "packs"), out var fromPacksRoot));
        Assert.Equal(packDir, fromPacksRoot);
        // 仓库根不自动发现 data/packs（仅显式 data/packs 或 <root>/Packs/_official 子树可发现），避免临时根沿祖先误命中仓库官方包。
        Assert.False(ContentPackLocator.TryResolvePackDirectory(repoRoot, out _));
        Assert.True(ContentPackLocator.TryResolvePackRootFromPack(packDir, out var declaredPackRoot));
        Assert.Equal(packDir, declaredPackRoot);
        Assert.True(ContentPackLocator.TryResolveDutiesRootFromPack(packDir, out var compatPackRoot));
        Assert.Equal(packDir, compatPackRoot);

        Assert.True(ContentPackLocator.TryCreate(globalDir, out var globalResolver));
        Assert.True(globalResolver.TryResolveEncounterAxis("m10s", out var axisFromGlobal));
        Assert.Equal(ContentPackResolutionKind.Pack, axisFromGlobal.Kind);
        Assert.True(globalResolver.TryResolveEncounterAxis("dsw2", out var dsw2Axis));
        Assert.Equal("dsw2", dsw2Axis.Entry!.DutyKey);
        Assert.False(globalResolver.TryResolveEncounterAxis("dsr", out _));
        Assert.True(globalResolver.TryResolveJobAxis("m10s", "ai.sam", out var jobAxis));
        Assert.Equal("m10s", jobAxis.Entry!.DutyKey);
        Assert.True(globalResolver.TryResolveJobAxis("dsw2", "ai.sam", out var dsw2Job));
        Assert.Equal("dsw2", dsw2Job.Entry!.DutyKey);
        Assert.False(globalResolver.TryResolveJobAxis("dsr", "ai.sam", out _));

        // 仓库内临时根（无 pack.json）不得沿祖先命中仓库官方包，也不得把散落旧目录当作包。
        var tempRoot = Path.Combine(repoRoot, ".tmp", "ae4test", "ae4-s2-locator-" + Guid.NewGuid().ToString("N"));
        try
        {
            var looseDuties = Path.Combine(tempRoot, "duties");
            var looseGlobal = Path.Combine(tempRoot, "global");
            Directory.CreateDirectory(looseDuties);
            Directory.CreateDirectory(looseGlobal);
            Assert.False(ContentPackLocator.TryCreate(looseDuties, out _));
            Assert.False(ContentPackLocator.TryCreate(looseGlobal, out _));
            Assert.False(ContentPackLocator.TryResolvePackRootFromPack(tempRoot, out _));
        }
        finally
        {
            try
            {
                if (Directory.Exists(tempRoot))
                    Directory.Delete(tempRoot, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 清理失败不掩盖断言结果。
            }
        }
    }

    // 12. 官方包 flowScript：由 resolver 按脚本键解析，未知/非法键不命中（无旧根回退）
    [Fact]
    public void OfficialPackResolvesFlowScriptsAndRejectsUnknownKeys()
    {
        var repoRoot = RepoRoot();
        var packDir = Path.Combine(repoRoot, "data", "packs", "_official");
        Assert.True(ContentPackLocator.TryCreate(packDir, out var resolver));

        Assert.True(resolver.TryResolveFlowScript("1062_snowcloak", out var snowcloak));
        Assert.Equal(ContentPackResolutionKind.Pack, snowcloak.Kind);
        Assert.Equal(Path.Combine(packDir, "duties", "d26snowcloak", "flow-script.cs"), snowcloak.AbsolutePath);
        Assert.Equal(ContentPackRoles.FlowScript, snowcloak.Role);
        Assert.Equal("d26snowcloak", snowcloak.Entry!.DutyKey);
        Assert.Equal("1062_snowcloak", snowcloak.Entry.ScriptKey);
        Assert.Equal(["key1_and_door", "gauntlet_room", "key2_and_door"], snowcloak.Entry.ScriptSteps);
        Assert.Equal("fail", snowcloak.Entry.UnknownStepResult);

        Assert.True(resolver.TryResolveFlowScript("1036_sastasha", out var sastasha));
        Assert.Equal(Path.Combine(packDir, "duties", "d01sastasha", "flow-script.cs"), sastasha.AbsolutePath);
        Assert.Equal(["read_memo", "coral_and_switch"], sastasha.Entry!.ScriptSteps);

        // 未知/非法键不命中，且不回退旧 flow-scripts 根。
        Assert.False(resolver.TryResolveFlowScript("no_such_script", out _));
        Assert.False(resolver.TryResolveFlowScript("../escape", out _));
        Assert.False(resolver.TryResolveFlowScript(string.Empty, out _));
    }

    // 13. DutyFlowScriptHost：flowScript 由官方包解析；CustomDutiesDirectory 完全替代官方包；无包布局找不到脚本
    [Fact]
    public void DutyFlowScriptHostResolvesPackFlowScriptsWithCustomReplacement()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("flowhostpack");
        var root = temp.Path;
        var packDir = Path.Combine(root, "Packs", "_official");

        var packScriptSha = ContentPackTestFixtures.WriteFile(packDir, "duties/d00probe/flow-script.cs", """
            using AEAssist4.DutyFlow;

            namespace AEAssist4.DutyFlow.Scripts;

            public sealed class PackProbeScript : IDutyFlowScript
            {
                public string ScriptKey => "pack_probe";
                public void Reset() { }
                public DutyFlowScriptResult TickStep(in DutyFlowScriptContext ctx) => DutyFlowScriptResult.Complete();
            }
            """);
        var flowFileSha = ContentPackTestFixtures.WriteFile(packDir, "duties/d00probe/flow.json", "{}");
        ContentPackTestFixtures.WritePackV2(packDir, "_official", "official", null,
        [
            ContentPackTestFixtures.Entry("d00probe", ContentPackRoles.FlowScript, "pack_probe", "bundle", "duties/d00probe/flow-script.cs", packScriptSha, e =>
            {
                e["scriptKey"] = "pack_probe";
                e["scriptSteps"] = new JsonArray("probe_step");
                e["unknownStepResult"] = "fail";
            }),
            ContentPackTestFixtures.Entry("d00probe", ContentPackRoles.Flow, "default", "bundle", "duties/d00probe/flow.json", flowFileSha, e =>
            {
                e["territoryId"] = 9999u;
                e["cfcId"] = 9999u;
                e["scriptNodes"] = new JsonArray(new JsonObject
                {
                    ["id"] = "script_pack_probe",
                    ["scriptKey"] = "pack_probe",
                    ["scriptStep"] = "probe_step",
                    ["scriptTimeoutSec"] = 15,
                });
            }),
        ]);

        var layout = CreateLayoutWithPacks(root);
        using (var packHost = new DutyFlowScriptHost(new Configuration(), layout))
        {
            Assert.True(packHost.TryResolve("pack_probe", out var script, out var error), error);
            Assert.NotNull(script);
            Assert.Equal("pack_probe", script!.ScriptKey);
            Assert.Equal(0, packHost.NegativeCacheCount);
        }

        // CustomDutiesDirectory 完全替代官方包：自定义目录无脚本时不得静默落到官方包；有同名脚本时优先自定义。
        var customDuties = Path.Combine(root, "customDuties");
        Directory.CreateDirectory(customDuties);
        var customConfig = new Configuration();
        customConfig.Mechanics.CustomDutiesDirectory = customDuties;
        using (var emptyCustomHost = new DutyFlowScriptHost(customConfig, layout))
        {
            Assert.False(emptyCustomHost.TryResolve("pack_probe", out var script, out var error));
            Assert.Null(script);
            Assert.Contains("not found", error, StringComparison.OrdinalIgnoreCase);
        }
        ContentPackTestFixtures.WriteFile(customDuties, "flow-scripts/pack_probe.cs", """
            using AEAssist4.DutyFlow;

            namespace AEAssist4.DutyFlow.Scripts;

            public sealed class CustomProbeScript : IDutyFlowScript
            {
                public string ScriptKey => "pack_probe_user";
                public void Reset() { }
                public DutyFlowScriptResult TickStep(in DutyFlowScriptContext ctx) => DutyFlowScriptResult.Complete();
            }
            """);
        using (var customHost = new DutyFlowScriptHost(customConfig, layout))
        {
            Assert.True(customHost.TryResolve("pack_probe", out var script, out var error), error);
            Assert.Equal("pack_probe_user", script!.ScriptKey);
        }

        // 无包布局：旧 Duties 根已退役，不再可读。
        using var legacyTemp = new ContentPackTestFixtures.TempDirectory("flowhostlegacy");
        var legacyOnlyDuties = Path.Combine(legacyTemp.Path, "Duties");
        ContentPackTestFixtures.WriteFile(legacyOnlyDuties, "flow-scripts/legacy_probe.cs", "public sealed class LegacyProbeScript { }");
        var legacyLayout = new RuntimePathLayout(
            RuntimeRoot: legacyTemp.Path,
            CoreDirectory: AppContext.BaseDirectory,
            ResourcesDirectory: legacyTemp.Path,
            AcrRootDirectory: legacyTemp.Path,
            TimelineSkillsDirectory: legacyTemp.Path,
            LogDirectory: Path.Combine(legacyTemp.Path, "Log"),
            PacksDirectory: Path.Combine(legacyTemp.Path, "Packs"),
            BundledAcrRootDirectory: null,
            ToolsDirectory: null,
            DataRootDirectory: legacyTemp.Path,
            BundledPacksDirectory: null);
        using (var legacyHost = new DutyFlowScriptHost(new Configuration(), legacyLayout))
        {
            Assert.False(legacyHost.TryResolve("legacy_probe", out _, out _));
        }
    }

    // 14. EncounterHost manifest/metadata：只读官方包 global/duties（含 static 优先/自定义目录完全替代），无旧根合并
    [Fact]
    public void EncounterHostLoadsCatalogFromOfficialPackAndHonorsCustomDutiesReplacement()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("catalogstatic");
        var root = temp.Path;
        var packDir = Path.Combine(root, "Packs", "_official");
        Directory.CreateDirectory(packDir);
        Directory.CreateDirectory(Path.Combine(root, "Timelines", "_baseline")); // 旧根残留不得参与

        var packManifestSha = ContentPackTestFixtures.WriteFile(packDir, "global/duties/manifest.json", JsonSerializer.Serialize(new DutyManifest
        {
            DutiesFile = "global/duties/metadata.json",
            Entries = [new DutyManifestEntry { DutyKey = "pack_duty", TerritoryId = 9001u, ContentFinderConditionId = 9001u }],
        }));
        var packMetadataSha = ContentPackTestFixtures.WriteFile(packDir, "global/duties/metadata.json", JsonSerializer.Serialize(new DutiesMetadataDocument
        {
            Duties = [new DutyMetadataEntry { DutyKey = "pack_duty", TerritoryId = 9001u, ContentFinderConditionId = 9001u, Name = "Pack Duty" }],
        }));
        ContentPackTestFixtures.WritePackV2(packDir, "_official", "official", null,
        [
            ContentPackTestFixtures.StaticEntry("duties/manifest", "global/duties/manifest.json", packManifestSha, "manifest"),
            ContentPackTestFixtures.StaticEntry("duties/metadata", "global/duties/metadata.json", packMetadataSha, "metadata"),
        ]);

        var layout = CreateLayoutWithPacks(root);
        using (var host = new EncounterHost(new Configuration(), pathLayout: layout))
        {
            host.EnsureCatalogLoaded();
            Assert.Equal(1, host.LoadedDutyCount);
            var reload = host.ReloadCatalog();
            Assert.True(reload.IsSuccess, string.Join("; ", reload.Errors));
            Assert.Equal(1, reload.LoadedDutyCount);
        }

        // 旧 Duties 根残留不参与：在非包目录写入 legacy_duty manifest，加载仍只来自官方包根。
        ContentPackTestFixtures.WriteFile(root, "Duties/manifest.json", JsonSerializer.Serialize(new DutyManifest
        {
            DutiesFile = "metadata.json",
            Entries = [new DutyManifestEntry { DutyKey = "legacy_duty", TerritoryId = 9002u, ContentFinderConditionId = 9002u }],
        }));
        ContentPackTestFixtures.WriteFile(root, "Duties/metadata.json", JsonSerializer.Serialize(new DutiesMetadataDocument
        {
            Duties = [new DutyMetadataEntry { DutyKey = "legacy_duty", TerritoryId = 9002u, ContentFinderConditionId = 9002u, Name = "Legacy Duty" }],
        }));
        using (var host = new EncounterHost(new Configuration(), pathLayout: layout))
        {
            host.EnsureCatalogLoaded();
            Assert.Equal(1, host.LoadedDutyCount);
        }

        // CustomDutiesDirectory 完全替代官方包：只加载自定义目录的 manifest。
        var customDuties = Path.Combine(root, "customDuties");
        ContentPackTestFixtures.WriteFile(customDuties, "global/duties/manifest.json", JsonSerializer.Serialize(new DutyManifest
        {
            DutiesFile = "global/duties/metadata.json",
            Entries = [new DutyManifestEntry { DutyKey = "custom_duty", TerritoryId = 9003u, ContentFinderConditionId = 9003u }],
        }));
        ContentPackTestFixtures.WriteFile(customDuties, "global/duties/metadata.json", JsonSerializer.Serialize(new DutiesMetadataDocument
        {
            Duties = [new DutyMetadataEntry { DutyKey = "custom_duty", TerritoryId = 9003u, ContentFinderConditionId = 9003u, Name = "Custom Duty" }],
        }));
        var customConfig = new Configuration();
        customConfig.Mechanics.CustomDutiesDirectory = customDuties;
        using (var customHost = new EncounterHost(customConfig, pathLayout: layout))
        {
            customHost.EnsureCatalogLoaded();
            Assert.Equal(1, customHost.LoadedDutyCount);
        }

        // 包 static 哈希损坏 → 定位器拒绝包，回退到官方包物理目录（不再有旧 Duties/Timelines 根）。
        ContentPackTestFixtures.WritePackV2(packDir, "_official", "official", null,
        [
            ContentPackTestFixtures.StaticEntry("duties/manifest", "global/duties/manifest.json", Sha256Zeros(), "manifest"),
            ContentPackTestFixtures.StaticEntry("duties/metadata", "global/duties/metadata.json", packMetadataSha, "metadata"),
        ]);
        using (var invalidPackHost = new EncounterHost(new Configuration(), pathLayout: layout))
        {
            invalidPackHost.EnsureCatalogLoaded();
            Assert.Equal(1, invalidPackHost.LoadedDutyCount);
        }
    }

    // 15. CombatReplay ResolveDutiesDirectory：显式包目录/Packs 根/包内子目录解析为 Pack v2 包根；非包目录原样返回
    [Fact]
    public void CombatReplayDutiesDirectoryResolvesPackDirectoriesToDeclaredDutiesRoot()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("replaypack");
        var root = temp.Path;
        var packDir = Path.Combine(root, "Packs", "_official");
        var duties = Path.Combine(packDir, "duties");
        var globalDir = Path.Combine(packDir, "global");
        Directory.CreateDirectory(duties);
        Directory.CreateDirectory(globalDir);

        var manifestSha = ContentPackTestFixtures.WriteFile(packDir, "global/duties/manifest.json", JsonSerializer.Serialize(new DutyManifest
        {
            DutiesFile = "global/duties/metadata.json",
            Entries = [new DutyManifestEntry { DutyKey = "m2s", TerritoryId = 1228u, ContentFinderConditionId = 2u }],
        }));
        var metadataSha = ContentPackTestFixtures.WriteFile(packDir, "global/duties/metadata.json", JsonSerializer.Serialize(new DutiesMetadataDocument
        {
            Duties = [new DutyMetadataEntry { DutyKey = "m2s", TerritoryId = 1228u, ContentFinderConditionId = 2u, Name = "M2S" }],
        }));
        ContentPackTestFixtures.WritePackV2(packDir, "_official", "official", null,
        [
            ContentPackTestFixtures.StaticEntry("duties/manifest", "global/duties/manifest.json", manifestSha, "manifest"),
            ContentPackTestFixtures.StaticEntry("duties/metadata", "global/duties/metadata.json", metadataSha, "metadata"),
        ]);

        Assert.Equal(packDir, ReplayActionGeometryFactory.ResolveDutiesDirectory(packDir));
        Assert.Equal(packDir, ReplayActionGeometryFactory.ResolveDutiesDirectory(root));
        Assert.Equal(packDir, ReplayActionGeometryFactory.ResolveDutiesDirectory(duties));
        Assert.Equal(packDir, ReplayActionGeometryFactory.ResolveDutiesDirectory(globalDir));

        using var looseTemp = new ContentPackTestFixtures.TempDirectory("replayloose");
        var looseDuties = Path.Combine(looseTemp.Path, "loose", "duties");
        Directory.CreateDirectory(looseDuties);
        Assert.Equal(Path.GetFullPath(looseDuties), ReplayActionGeometryFactory.ResolveDutiesDirectory(looseDuties));

        var repoRoot = RepoRoot();
        var officialPack = Path.Combine(repoRoot, "data", "packs", "_official");
        Assert.Equal(
            officialPack,
            ReplayActionGeometryFactory.ResolveDutiesDirectory(officialPack));
    }

    // 16. bundle 路径安全：越界、未知别名、overworld（global/overworld 与 fate_ 键）仍拒绝
    [Fact]
    public void BundleRootValidatorRejectsTraversalUnknownAliasAndOverworldPaths()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("bundlebad");
        var roots = ContentPackTestFixtures.CreateRoots(temp);
        var packDir = roots.BundleRoot;
        ContentPackTestFixtures.WriteFile(packDir, "global/overworld/overworld.json", "{\"entries\":[{\"entryKey\":\"fate_test\"}]}\n");

        var manifestSha = ContentPackTestFixtures.WriteFile(packDir, "global/duties/manifest.json", "{}");
        var overworldSha = ContentPackTestFixtures.WriteFile(packDir, "global/overworld/overworld.json", "{\"entries\":[{\"entryKey\":\"fate_test\"}]}\n");
        var entries = new List<JsonObject>
        {
            ContentPackTestFixtures.StaticEntry("duties/traversal", "../outside.json", manifestSha),
            ContentPackTestFixtures.StaticEntry("duties/overworld", "global/overworld/overworld.json", overworldSha),
            ContentPackTestFixtures.Entry("fate_test", ContentPackRoles.Static, "fate_test", "bundle", "global/duties/manifest.json", manifestSha, e => e["tableId"] = "duties/manifest"),
            ContentPackTestFixtures.StaticEntry("duties/unknown", "global/duties/manifest.json", manifestSha, root: "bogus"),
        };
        ContentPackTestFixtures.WritePackFile(packDir, ContentPackTestFixtures.PackDocument("bad", "managed", null, entries));

        var validation = ContentPackValidator.Validate(packDir, roots);
        Assert.False(validation.IsValid);
        Assert.Contains(validation.Issues, i => i.EntryIndex == 0 && i.Code == "PATH_TRAVERSAL");
        Assert.Contains(validation.Issues, i => i.EntryIndex == 1 && i.Code == "OVERWORLD_NOT_INDEXABLE");
        Assert.Contains(validation.Issues, i => i.EntryIndex == 2 && i.Code == "OVERWORLD_NOT_INDEXABLE");
        Assert.Contains(validation.Issues, i => i.EntryIndex == 3 && i.Code == "ROOT_ALIAS_INVALID");
    }

    // 17. 跨来源 bundle：不同 sourceId 的同名同哈希条目并存、不折叠；未指定 sourceId 时歧义不解析，指定后各取自身包目录。
    [Fact]
    public void BundleEntriesAcrossSourcesStayDistinctAndAmbiguousUntilSourceSelected()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("bundlecross");
        var packA = Path.Combine(temp.Path, "Packs", "alpha");
        var packB = Path.Combine(temp.Path, "Packs", "beta");
        var shaA = ContentPackTestFixtures.WriteFile(packA, "global/duties/manifest.json", "{\"pack\":\"alpha\"}\n");
        var shaB = ContentPackTestFixtures.WriteFile(packB, "global/duties/manifest.json", "{\"pack\":\"beta\"}\n");
        ContentPackTestFixtures.WritePackV2(packA, "alpha", "managed", "alpha",
        [
            ContentPackTestFixtures.StaticEntry("duties/manifest", "global/duties/manifest.json", shaA, "manifest"),
        ]);
        ContentPackTestFixtures.WritePackV2(packB, "beta", "managed", "beta",
        [
            ContentPackTestFixtures.StaticEntry("duties/manifest", "global/duties/manifest.json", shaB, "manifest"),
        ]);

        var resolver = ContentPackResolver.Load(
        [
            new ContentPackSource(packA),
            new ContentPackSource(packB),
        ]);
        Assert.False(resolver.IsEmpty);
        Assert.Equal(2, resolver.Entries.Count);
        Assert.All(resolver.Entries, e => Assert.Equal("bundle", e.RootAlias));
        Assert.False(resolver.TryResolve("@global", ContentPackRoles.Static, "duties/manifest", out var ambiguous));
        Assert.Equal("ambiguous-sources", ambiguous.Reason);

        var all = resolver.ResolveAll("@global", ContentPackRoles.Static, "duties/manifest");
        Assert.Equal(2, all.Count);
        Assert.All(all, r => Assert.Equal(ContentPackResolutionKind.Pack, r.Kind));
        Assert.Equal(Path.Combine(packA, "global", "duties", "manifest.json"), all.Single(r => r.SourceId == "alpha").AbsolutePath);
        Assert.Equal(Path.Combine(packB, "global", "duties", "manifest.json"), all.Single(r => r.SourceId == "beta").AbsolutePath);
        Assert.True(resolver.TryResolve("@global", ContentPackRoles.Static, "duties/manifest", "alpha", out var alphaOnly));
        Assert.Equal(Path.Combine(packA, "global", "duties", "manifest.json"), alphaOnly.AbsolutePath);
    }

    // 18. IndexOnly 模式：跳过启动期全量扫盘哈希，查询命中时复核缺失/篡改，且仍原子拒绝词法越界与聚合哈希错误。
    [Fact]
    public void IndexOnlyModeDefersFileHashingToResolveWhileKeepingStructuralRejection()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("indexonly");
        var roots = ContentPackTestFixtures.CreateRoots(temp);
        var packDir = roots.BundleRoot;
        const string stratAContent = "{\"strategies\":[{\"strategyId\":\"default\"}]}\n";
        const string stratBContent = "{\"strategies\":[{\"strategyId\":\"alt\"}]}\n";
        var shaA = ContentPackTestFixtures.WriteFile(packDir, "duties/demoa/strategies.json", stratAContent);
        var shaB = ContentPackTestFixtures.WriteFile(packDir, "duties/demob/strategies.json", stratBContent);

        var entryA = ContentPackTestFixtures.Entry("demoa", ContentPackRoles.Strategy, "default", "bundle", "duties/demoa/strategies.json", shaA, e => e["strategyId"] = "default");
        var entryB = ContentPackTestFixtures.Entry("demob", ContentPackRoles.Strategy, "alt", "bundle", "duties/demob/strategies.json", shaB, e => e["strategyId"] = "alt");
        ContentPackTestFixtures.WritePackV2(packDir, "idxonly", "managed", "idxonly", [entryA, entryB]);

        // 1) 删除 demoA：Full 整包拒绝；IndexOnly 加载成功但 TryResolve(demoA) 返回 FILE_NOT_FOUND，demoB 正常命中。
        var pathA = Path.Combine(packDir, "duties", "demoa", "strategies.json");
        File.Delete(pathA);
        var fullMissing = ContentPackResolver.Load([new ContentPackSource(packDir)], ContentPackValidationMode.Full);
        Assert.True(fullMissing.IsEmpty);
        Assert.Contains(fullMissing.LoadIssues, i => i.Code == "FILE_NOT_FOUND" && i.DutyKey == "demoa");

        var indexOnlyMissing = ContentPackResolver.Load([new ContentPackSource(packDir)], ContentPackValidationMode.IndexOnly);
        Assert.False(indexOnlyMissing.IsEmpty);
        Assert.Empty(indexOnlyMissing.LoadIssues);
        Assert.Equal(ContentPackValidationMode.IndexOnly, indexOnlyMissing.ValidationMode);
        Assert.True(indexOnlyMissing.TryResolve("demob", ContentPackRoles.Strategy, "alt", out var okB));
        Assert.Equal(ContentPackResolutionKind.Pack, okB.Kind);
        Assert.False(indexOnlyMissing.TryResolve("demoa", ContentPackRoles.Strategy, "default", out var missingA));
        Assert.Equal("pack-entry-invalid:FILE_NOT_FOUND", missingA.Reason);

        // 2) 篡改 demoA 内容：Full 整包拒绝；IndexOnly 在 TryResolve(demoA) 时报 HASH_MISMATCH。
        ContentPackTestFixtures.WriteFile(packDir, "duties/demoa/strategies.json", "{\"tampered\":true}\n");
        var fullTampered = ContentPackResolver.Load([new ContentPackSource(packDir)], ContentPackValidationMode.Full);
        Assert.True(fullTampered.IsEmpty);
        Assert.Contains(fullTampered.LoadIssues, i => i.Code == "HASH_MISMATCH" && i.DutyKey == "demoa");

        var indexOnlyTampered = ContentPackResolver.Load([new ContentPackSource(packDir)], ContentPackValidationMode.IndexOnly);
        Assert.Empty(indexOnlyTampered.LoadIssues);
        Assert.False(indexOnlyTampered.TryResolve("demoa", ContentPackRoles.Strategy, "default", out var tamperedA));
        Assert.Equal("pack-entry-invalid:HASH_MISMATCH", tamperedA.Reason);

        // 3) 恢复 demoA：无需重新加载，TryResolve(demoA) 立即成功。
        ContentPackTestFixtures.WriteFile(packDir, "duties/demoa/strategies.json", stratAContent);
        Assert.True(indexOnlyTampered.TryResolve("demoa", ContentPackRoles.Strategy, "default", out var restoredA));
        Assert.Equal(ContentPackResolutionKind.Pack, restoredA.Kind);

        // 4) L0 词法越界在 IndexOnly 加载期整包拒绝；L1 聚合哈希错误在 Full 与按需加载该 L1 时均拒绝。
        var badTraversal = ContentPackTestFixtures.StaticEntry("duties/escape", "global/../escape.json", Sha256Zeros());
        ContentPackTestFixtures.WritePackFile(packDir, ContentPackTestFixtures.PackDocument("badidx", "managed", "badidx", [badTraversal]));
        var badTraversalIndex = ContentPackResolver.Load([new ContentPackSource(packDir)], ContentPackValidationMode.IndexOnly);
        Assert.True(badTraversalIndex.IsEmpty);
        Assert.Contains(badTraversalIndex.LoadIssues, i => i.EntryIndex == 0 && i.Code is "PATH_INVALID" or "PATH_TRAVERSAL");

        var badGroup = ContentPackTestFixtures.Entry(
            "badgroup",
            ContentPackRoles.EncounterScript,
            "main",
            "bundle",
            "duties/badgroup/scripts",
            Sha256Zeros(),
            e =>
            {
                e["scriptDirectory"] = "duties/badgroup/scripts";
                e["files"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["path"] = "duties/badgroup/scripts/Bad.cs",
                        ["sha256"] = shaA,
                    },
                };
            });
        ContentPackTestFixtures.WritePackV2(packDir, "badgrp", "managed", "badgrp", [badGroup], forceDutyIndex: true);
        var badGroupFull = ContentPackResolver.Load([new ContentPackSource(packDir)], ContentPackValidationMode.Full);
        Assert.True(badGroupFull.IsEmpty);
        Assert.Contains(badGroupFull.LoadIssues, i => i.Code == "GROUP_HASH_MISMATCH" && i.DutyKey == "badgroup");

        var badGroupLazy = ContentPackResolver.Load([new ContentPackSource(packDir)], ContentPackValidationMode.IndexOnly);
        Assert.False(badGroupLazy.TryResolve("badgroup", ContentPackRoles.EncounterScript, "main", out _));
        Assert.Equal(0, badGroupLazy.LoadedDutyIndexCount);
    }

    // 19. 官方包三层（L0→L1→L2）按需惰性加载：启动 0 L1 / 0 L2，按 territoryId/acrId 仅加载命中的单个 L1 与单个 L2。
    [Fact]
    public void OfficialPackThreeTierLazyLoadingLoadsOnlyQueriedDutyBucketAndJobShard()
    {
        var packDir = Path.Combine(RepoRoot(), "data", "packs", "_official");
        ContentPackLocator.InvalidateCache();
        Assert.True(ContentPackLocator.TryCreate(packDir, out var resolver));
        Assert.Equal(ContentPackValidationMode.IndexOnly, resolver.ValidationMode);
        Assert.Equal(13, resolver.DeclaredDutyIndexCount);
        Assert.Equal(8, resolver.DeclaredBucketCount);
        Assert.Equal(273, resolver.DeclaredJobShardCount);
        Assert.Equal(294, resolver.DeclaredShardCount);
        Assert.Equal(0, resolver.LoadedDutyIndexCount);
        Assert.Equal(0, resolver.LoadedBucketCount);
        Assert.Equal(0, resolver.LoadedJobShardCount);

        // 1) L0 static[] 查询与主城（129，无高难轴也无流程）查询：0 L1 / 0 L2 读盘。
        Assert.True(resolver.TryResolve("@global", ContentPackRoles.Static, "duties/manifest", out _));
        Assert.Empty(resolver.GetEncounterAxes(129u));
        Assert.Empty(resolver.GetJobAxes("ai.bard", 129u));
        Assert.False(resolver.TryResolveFlowByTerritory(129u, out _));
        Assert.Equal(0, resolver.LoadedDutyIndexCount);
        Assert.Equal(0, resolver.LoadedBucketCount);
        Assert.Equal(0, resolver.LoadedJobShardCount);

        // 2) 查询绝神兵 (777) 副本轴：仅加载 uwu 单个 L1，0 个 L2 职业分片。
        var uwuEnc = Assert.Single(resolver.GetEncounterAxes(777u));
        Assert.Equal("uwu", uwuEnc.DutyKey);
        Assert.Equal(1, resolver.LoadedDutyIndexCount);
        Assert.Equal(0, resolver.LoadedBucketCount);
        Assert.Equal(0, resolver.LoadedJobShardCount);

        // 3) 查询绝神兵诗人职业轴：仅加载 uwu/ai.bard 单个 L2（其余 20 职业分片不动）。
        var uwuBard = Assert.Single(resolver.GetJobAxes("ai.bard", 777u));
        Assert.Equal("uwu", uwuBard.DutyKey);
        Assert.Equal(1, resolver.LoadedDutyIndexCount);
        Assert.Equal(0, resolver.LoadedBucketCount);
        Assert.Equal(1, resolver.LoadedJobShardCount);

        // 4) 查询同副本同职业折叠脚本：命中已加载 L2，零额外分片读盘。
        Assert.True(resolver.TryResolveJobScript("uwu", "ai.bard", "P3_Titan.cs", out var script));
        Assert.Equal(ContentPackResolutionKind.Pack, script.Kind);
        Assert.Equal(Path.Combine(packDir, "duties", "uwu", "timeline", "jobs", "ai.bard", "P3_Titan.cs"), script.AbsolutePath);
        Assert.Equal(1, resolver.LoadedDutyIndexCount);
        Assert.Equal(0, resolver.LoadedBucketCount);
        Assert.Equal(1, resolver.LoadedJobShardCount);

        // 5) 切换职业到舞者（ai.dnc）：仅额外加载 1 个 L2（共 2 个 L2）。
        var uwuDnc = Assert.Single(resolver.GetJobAxes("ai.dnc", 777u));
        Assert.Equal("uwu", uwuDnc.DutyKey);
        Assert.Equal(1, resolver.LoadedDutyIndexCount);
        Assert.Equal(0, resolver.LoadedBucketCount);
        Assert.Equal(2, resolver.LoadedJobShardCount);

        // 6) 进入常规四人本（1036 沙斯塔夏，ARR 分桶）：仅加载 1 个 L1 分桶，0 个额外 L2。
        Assert.True(resolver.TryResolveFlowByTerritory(1036u, out var sastashaFlow));
        Assert.Equal("d01sastasha", sastashaFlow.Entry!.DutyKey);
        Assert.Equal(1, resolver.LoadedDutyIndexCount);
        Assert.Equal(1, resolver.LoadedBucketCount);
        Assert.Equal(2, resolver.LoadedJobShardCount);

        // 7) 同属 ARR 分桶的雪景（CFC 27）与流程脚本（1062_snowcloak）：命中已加载分桶，零额外读盘。
        Assert.True(resolver.TryResolveFlowByConditionId(27u, out var snowcloakFlow));
        Assert.Equal("d26snowcloak", snowcloakFlow.Entry!.DutyKey);
        Assert.True(resolver.TryResolveFlowScript("1062_snowcloak", out var snowcloakScript));
        Assert.Equal("d26snowcloak", snowcloakScript.Entry!.DutyKey);
        Assert.Equal(1, resolver.LoadedDutyIndexCount);
        Assert.Equal(1, resolver.LoadedBucketCount);
        Assert.Equal(2, resolver.LoadedJobShardCount);

        // 8) 按角色枚举全部 flow（76 条）：只加载含 flow 的分桶（跳过不含 flow 的 bucket-global），且零额外 L2。
        Assert.Equal(76, resolver.GetEntriesByRole(ContentPackRoles.Flow).Count);
        Assert.InRange(resolver.LoadedBucketCount, 1, 6);
        Assert.Equal(2, resolver.LoadedJobShardCount);

        // 9) 查询 dsw2/ai.sam：仅额外加载 1 个高难 L1（dsw2）与 1 个 L2（dsw2/ai.sam），bucket-overworld 仍未加载。
        Assert.True(resolver.TryResolveJobAxis("dsw2", "ai.sam", out var dsw2Sam));
        Assert.Equal("dsw2", dsw2Sam.Entry!.DutyKey);
        Assert.Equal(2, resolver.LoadedDutyIndexCount);
        Assert.Equal(3, resolver.LoadedJobShardCount);

        // 10) 查询野外脚本 fate_archaeotania：仅按需加载 bucket-overworld（+1 桶），零额外 L1/L2。
        var bucketsBeforeOverworld = resolver.LoadedBucketCount;
        Assert.True(resolver.TryResolve("fate_archaeotania", ContentPackRoles.OverworldScript, "main", out var archOw));
        Assert.Equal("global/overworld/scripts/fate_archaeotania", archOw.RelativePath);
        Assert.Equal(bucketsBeforeOverworld + 1, resolver.LoadedBucketCount);
        Assert.Equal(2, resolver.LoadedDutyIndexCount);
        Assert.Equal(3, resolver.LoadedJobShardCount);
    }

    // 20. 三层（L1 高难索引 / L1 分桶 / L2 职业分片 / 折叠脚本文件）篡改拒绝、即时恢复、Full 原子拒绝与作用域/路径校验。
    [Fact]
    public void ThreeTierPackLazyLoadingTamperRejectionAndScopeValidation()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("shardedv2");
        var roots = ContentPackTestFixtures.CreateRoots(temp);
        var packDir = roots.BundleRoot;

        const string encHash = "0123456789abcdef";
        const string alphaSamScriptContent = "// alpha sam p1\n";
        var alphaEncSha = ContentPackTestFixtures.WriteFile(packDir, "duties/alpha/timeline/encounter.json", "{\"id\":\"alpha\"}");
        var betaEncSha = ContentPackTestFixtures.WriteFile(packDir, "duties/beta/timeline/encounter.json", "{\"id\":\"beta\"}");
        var alphaSamJobSha = ContentPackTestFixtures.WriteFile(packDir, "duties/alpha/timeline/jobs/ai.sam/alpha.job.json", "{\"scripts\":[\"P1.cs\"]}");
        var alphaBardJobSha = ContentPackTestFixtures.WriteFile(packDir, "duties/alpha/timeline/jobs/ai.bard/alpha.job.json", "{\"scripts\":[\"P1.cs\"]}");
        var betaSamJobSha = ContentPackTestFixtures.WriteFile(packDir, "duties/beta/timeline/jobs/ai.sam/beta.job.json", "{\"scripts\":[\"P1.cs\"]}");
        var betaBardJobSha = ContentPackTestFixtures.WriteFile(packDir, "duties/beta/timeline/jobs/ai.bard/beta.job.json", "{\"scripts\":[\"P1.cs\"]}");
        var alphaSamScriptSha = ContentPackTestFixtures.WriteFile(packDir, "duties/alpha/timeline/jobs/ai.sam/P1.cs", alphaSamScriptContent);
        var alphaBardScriptSha = ContentPackTestFixtures.WriteFile(packDir, "duties/alpha/timeline/jobs/ai.bard/P1.cs", "// alpha bard p1\n");
        var betaSamScriptSha = ContentPackTestFixtures.WriteFile(packDir, "duties/beta/timeline/jobs/ai.sam/P1.cs", "// beta sam p1\n");
        var betaBardScriptSha = ContentPackTestFixtures.WriteFile(packDir, "duties/beta/timeline/jobs/ai.bard/P1.cs", "// beta bard p1\n");
        var encScriptSha = ContentPackTestFixtures.WriteFile(packDir, "duties/alpha/scripts/AlphaEncounterScript.cs", "// enc\n");
        var encGroupSha = ContentPackPathPolicy.ComputeScriptGroupHash([new ContentPackFile("duties/alpha/scripts/AlphaEncounterScript.cs", encScriptSha)]);
        var arrFlowSha = ContentPackTestFixtures.WriteFile(packDir, "duties/d01demo/flow.json", "{\"territoryId\":1036}\n");
        var arrFlowScriptSha = ContentPackTestFixtures.WriteFile(packDir, "duties/d01demo/flow-script.cs", "// flow script\n");

        JsonObject MakeEncounterAxis(string dutyKey, uint territoryId, uint cfcId) =>
            ContentPackTestFixtures.Entry(dutyKey, ContentPackRoles.EncounterAxis, dutyKey, "bundle", $"duties/{dutyKey}/timeline/encounter.json", dutyKey == "alpha" ? alphaEncSha : betaEncSha, e =>
            {
                e["encounterId"] = dutyKey;
                e["territoryId"] = territoryId;
                e["cfcId"] = cfcId;
                e["phaseIds"] = new JsonArray("p1");
            });

        JsonObject MakeJobAxis(string dutyKey, string acrId, uint territoryId, string jobSha, string scriptSha) =>
            ContentPackTestFixtures.Entry(dutyKey, ContentPackRoles.JobAxis, acrId, "bundle", $"duties/{dutyKey}/timeline/jobs/{acrId}/{dutyKey}.job.json", jobSha, e =>
            {
                e["encounterId"] = dutyKey;
                e["acrId"] = acrId;
                e["territoryId"] = territoryId;
                e["encounterHash"] = encHash;
                e["files"] = new JsonArray(ContentPackTestFixtures.JobAxisFile($"duties/{dutyKey}/timeline/jobs/{acrId}/P1.cs", scriptSha, "p1"));
            });

        var allEntries = new JsonObject[]
        {
            MakeEncounterAxis("alpha", 1001u, 2001u),
            ContentPackTestFixtures.Entry("alpha", ContentPackRoles.EncounterScript, "main", "bundle", "duties/alpha/scripts", encGroupSha, e =>
            {
                e["scriptDirectory"] = "duties/alpha/scripts";
                e["files"] = new JsonArray
                {
                    new JsonObject { ["path"] = "duties/alpha/scripts/AlphaEncounterScript.cs", ["sha256"] = encScriptSha },
                };
            }),
            MakeJobAxis("alpha", "ai.sam", 1001u, alphaSamJobSha, alphaSamScriptSha),
            MakeJobAxis("alpha", "ai.bard", 1001u, alphaBardJobSha, alphaBardScriptSha),
            MakeEncounterAxis("beta", 1002u, 2002u),
            MakeJobAxis("beta", "ai.sam", 1002u, betaSamJobSha, betaSamScriptSha),
            MakeJobAxis("beta", "ai.bard", 1002u, betaBardJobSha, betaBardScriptSha),
            ContentPackTestFixtures.Entry("d01demo", ContentPackRoles.Flow, "default", "bundle", "duties/d01demo/flow.json", arrFlowSha, e =>
            {
                e["territoryId"] = 1036u;
                e["cfcId"] = 4u;
                e["scriptNodes"] = new JsonArray(new JsonObject
                {
                    ["id"] = "script_step1",
                    ["scriptKey"] = "1036_demo",
                    ["scriptStep"] = "step1",
                    ["scriptTimeoutSec"] = 30,
                });
            }),
            ContentPackTestFixtures.Entry("d01demo", ContentPackRoles.FlowScript, "1036_demo", "bundle", "duties/d01demo/flow-script.cs", arrFlowScriptSha, e =>
            {
                e["territoryId"] = 1036u;
                e["scriptKey"] = "1036_demo";
                e["scriptSteps"] = new JsonArray("step1");
                e["unknownStepResult"] = "fail";
            }),
        };

        ContentPackTestFixtures.WritePackV2(packDir, "shardedv2", "managed", "shardedv2", allEntries, defaultBucketExpansion: "arr");

        // 1) IndexOnly 启动 0 L1 / 0 L2；查 alpha/ai.sam 仅加载 1 个 L1 与 1 个 L2（alpha/ai.bard 不动）。
        var resolver = ContentPackResolver.Load([new ContentPackSource(packDir)], ContentPackValidationMode.IndexOnly);
        Assert.Empty(resolver.LoadIssues);
        Assert.Equal(2, resolver.DeclaredDutyIndexCount);
        Assert.Equal(1, resolver.DeclaredBucketCount);
        Assert.Equal(4, resolver.DeclaredJobShardCount);
        Assert.Equal(0, resolver.LoadedDutyIndexCount);
        Assert.Equal(0, resolver.LoadedBucketCount);
        Assert.Equal(0, resolver.LoadedJobShardCount);

        Assert.Single(resolver.GetJobAxes("ai.sam", 1001u));
        Assert.Equal(1, resolver.LoadedDutyIndexCount);
        Assert.Equal(0, resolver.LoadedBucketCount);
        Assert.Equal(1, resolver.LoadedJobShardCount);

        // 2) 篡改 L1 高难副本索引（index/duties/beta.index.json）：IndexOnly 拒绝 beta 且不影响 alpha；Full 原子拒绝。
        var betaDutyIndexPath = Path.Combine(packDir, "index", "duties", "beta.index.json");
        var betaDutyIndexOriginal = File.ReadAllText(betaDutyIndexPath);
        File.WriteAllText(betaDutyIndexPath, "{\"tampered\":true}\n");
        Assert.Empty(resolver.GetEncounterAxes(1002u));
        Assert.Empty(resolver.GetJobAxes("ai.sam", 1002u));
        Assert.Equal(1, resolver.LoadedDutyIndexCount);
        Assert.Single(resolver.GetJobAxes("ai.sam", 1001u));

        var fullTamperedDuty = ContentPackResolver.Load([new ContentPackSource(packDir)], ContentPackValidationMode.Full);
        Assert.True(fullTamperedDuty.IsEmpty);
        Assert.Contains(fullTamperedDuty.LoadIssues, i => i.Code == "SHARD_HASH_MISMATCH" && i.ShardId == "duties/beta");

        File.WriteAllText(betaDutyIndexPath, betaDutyIndexOriginal);
        Assert.Single(resolver.GetJobAxes("ai.sam", 1002u));
        Assert.Equal(2, resolver.LoadedDutyIndexCount);
        Assert.Equal(2, resolver.LoadedJobShardCount);

        // 3) 篡改 L1 资料片分桶索引（index/duties/bucket-arr.index.json）：IndexOnly 拒绝流程查询；Full 原子拒绝；恢复即成功。
        var bucketArrPath = Path.Combine(packDir, "index", "duties", "bucket-arr.index.json");
        var bucketArrOriginal = File.ReadAllText(bucketArrPath);
        File.WriteAllText(bucketArrPath, "{\"tampered\":true}\n");
        Assert.False(resolver.TryResolveFlowByTerritory(1036u, out _));
        Assert.Equal(0, resolver.LoadedBucketCount);

        var fullTamperedBucket = ContentPackResolver.Load([new ContentPackSource(packDir)], ContentPackValidationMode.Full);
        Assert.True(fullTamperedBucket.IsEmpty);
        Assert.Contains(fullTamperedBucket.LoadIssues, i => i.Code == "SHARD_HASH_MISMATCH" && i.ShardId == "duties/bucket-arr");

        File.WriteAllText(bucketArrPath, bucketArrOriginal);
        Assert.True(resolver.TryResolveFlowByTerritory(1036u, out var flowRes));
        Assert.Equal("d01demo", flowRes.Entry!.DutyKey);
        Assert.Equal(1, resolver.LoadedBucketCount);

        // 4) 篡改 L2 职业轴分片（index/timeline/beta/ai.bard.shard.json）：IndexOnly 拒绝 beta/ai.bard，beta/ai.sam 不受影响；Full 原子拒绝。
        var betaBardShardPath = Path.Combine(packDir, "index", "timeline", "beta", "ai.bard.shard.json");
        var betaBardShardOriginal = File.ReadAllText(betaBardShardPath);
        File.WriteAllText(betaBardShardPath, "{\"tampered\":true}\n");
        Assert.Empty(resolver.GetJobAxes("ai.bard", 1002u));
        Assert.Equal(2, resolver.LoadedJobShardCount);
        Assert.Single(resolver.GetJobAxes("ai.sam", 1002u));

        var fullTamperedJobShard = ContentPackResolver.Load([new ContentPackSource(packDir)], ContentPackValidationMode.Full);
        Assert.True(fullTamperedJobShard.IsEmpty);
        Assert.Contains(fullTamperedJobShard.LoadIssues, i => i.Code == "SHARD_HASH_MISMATCH" && i.ShardId == "timeline/beta/ai.bard");

        File.WriteAllText(betaBardShardPath, betaBardShardOriginal);
        Assert.Single(resolver.GetJobAxes("ai.bard", 1002u));
        Assert.Equal(3, resolver.LoadedJobShardCount);

        // 5) 篡改折叠 jobAxis.files[] 中的 .cs 脚本文件：IndexOnly 解析该脚本报 HASH_MISMATCH，Full 整包拒绝；恢复即成功。
        var alphaSamScriptPath = Path.Combine(packDir, "duties", "alpha", "timeline", "jobs", "ai.sam", "P1.cs");
        File.WriteAllText(alphaSamScriptPath, "// tampered script\n");
        Assert.False(resolver.TryResolveJobScript("alpha", "ai.sam", "P1.cs", out var tamperedScriptRes));
        Assert.Equal("pack-entry-invalid:HASH_MISMATCH", tamperedScriptRes.Reason);
        Assert.True(resolver.TryResolveJobAxis("alpha", "ai.sam", out var alphaSamAxisRes));
        Assert.False(resolver.TryResolveEntryFiles(alphaSamAxisRes.Entry!, out _));

        var fullTamperedScript = ContentPackResolver.Load([new ContentPackSource(packDir)], ContentPackValidationMode.Full);
        Assert.True(fullTamperedScript.IsEmpty);
        Assert.Contains(fullTamperedScript.LoadIssues, i => i.Code == "HASH_MISMATCH" && i.Role == ContentPackRoles.JobAxis);

        ContentPackTestFixtures.WriteFile(packDir, "duties/alpha/timeline/jobs/ai.sam/P1.cs", alphaSamScriptContent);
        Assert.True(resolver.TryResolveJobScript("alpha", "ai.sam", "P1.cs", out var restoredScriptRes));
        Assert.Equal(ContentPackResolutionKind.Pack, restoredScriptRes.Kind);
        Assert.True(resolver.TryResolveEntryFiles(alphaSamAxisRes.Entry!, out var restoredFiles));
        Assert.Single(restoredFiles);

        // 6) L0 词法越界与重复 dutyIndex 在 IndexOnly 加载期即拒绝。
        var badDoc = ContentPackTestFixtures.PackDocument("badshard", "managed", "badshard",
            dutyIndexes:
            [
                new JsonObject
                {
                    ["dutyKey"] = "dup",
                    ["path"] = "index/duties/../escape.index.json",
                    ["sha256"] = Sha256Zeros(),
                    ["entryCount"] = 0,
                    ["jobShardCount"] = 0,
                    ["roles"] = new JsonArray(ContentPackRoles.EncounterAxis),
                },
                new JsonObject
                {
                    ["dutyKey"] = "dup",
                    ["path"] = "index/duties/dup.index.json",
                    ["sha256"] = Sha256Zeros(),
                    ["entryCount"] = 0,
                    ["jobShardCount"] = 0,
                    ["roles"] = new JsonArray(ContentPackRoles.EncounterAxis),
                },
            ]);
        ContentPackTestFixtures.WritePackFile(packDir, badDoc);
        var badRes = ContentPackResolver.Load([new ContentPackSource(packDir)], ContentPackValidationMode.IndexOnly);
        Assert.Contains(badRes.LoadIssues, i => i.Code is "PATH_TRAVERSAL" or "SHARD_INVALID");
        Assert.Contains(badRes.LoadIssues, i => i.Code == "SHARD_DUPLICATE");

        // 7) SHARD_SCOPE_MISMATCH：L2 职业分片内条目 dutyKey 超出描述符声明时拒绝。
        var wrongJobShardDesc = ContentPackTestFixtures.WriteJobShard(
            packDir,
            "wrongscope",
            "wrongscope",
            "alpha",
            "ai.sam",
            [MakeJobAxis("beta", "ai.sam", 1002u, betaSamJobSha, betaSamScriptSha)]);
        var wrongDutyDesc = ContentPackTestFixtures.WriteDutyIndex(
            packDir,
            "wrongscope",
            "wrongscope",
            "alpha",
            [MakeEncounterAxis("alpha", 1001u, 2001u)],
            [wrongJobShardDesc],
            territoryId: 1001u,
            cfcId: 2001u,
            encounterId: "alpha");
        ContentPackTestFixtures.WritePackFile(packDir, ContentPackTestFixtures.PackDocument("wrongscope", "managed", "wrongscope", dutyIndexes: [wrongDutyDesc]));
        var wrongScopeFull = ContentPackResolver.Load([new ContentPackSource(packDir)], ContentPackValidationMode.Full);
        Assert.Contains(wrongScopeFull.LoadIssues, i => i.Code == "SHARD_SCOPE_MISMATCH");
    }
}
