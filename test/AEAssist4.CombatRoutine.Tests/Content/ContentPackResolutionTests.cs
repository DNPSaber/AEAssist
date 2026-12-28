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
/// S2 全量 bundle 内容包验收：真实官方 <c>data/packs/_official/pack.json</c> 的全量校验/解析、
/// dsr↔dsw2 别名与 1062 三步骤/超时/失败分支、M10S 21 职业轴同 hash、FRU 分支、跨仓/跨来源同名同哈希并存、
/// 同源冲突/重复键/路径越界/设备名/符号链接/哈希失配/越界根别名拒绝、缺包/损坏不回退旧根、野外不静默激活；
/// 宿主与工具消费点（定位器、EncounterTimelineLoader、EncounterHost、DutyFlowScriptHost、CombatReplay）只读官方包。
/// </summary>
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

    // 1. 官方索引：schema/元数据、全量条目可校验、全量条目可解析（含角色计数与唯一身份）
    [Fact]
    public void OfficialPackLoadsValidatesAndResolvesEveryEntry()
    {
        var repoRoot = RepoRoot();
        var roots = ContentPackRoots.FromRepository(repoRoot);
        Assert.Equal(Path.Combine(repoRoot, "data", "packs", "_official"), roots.BundleRoot);
        Assert.Equal(Path.Combine(repoRoot, "data", "packs", "_official", "duties"), roots.DutiesRoot);
        Assert.Equal(Path.Combine(repoRoot, "data", "packs", "_official", "timeline"), roots.TimelineRoot);
        Assert.Equal(["bundle"], ContentPackRoots.AllowedAliases);

        var resolver = ContentPackResolver.LoadOfficial(repoRoot);
        Assert.Empty(resolver.LoadIssues);
        var loaded = Assert.Single(resolver.Sources);
        Assert.True(loaded.IsLoaded);
        Assert.Empty(loaded.Validation.Issues);
        Assert.Equal("aeassist4-content-pack-v1", loaded.Validation.Schema);
        Assert.Equal(1, loaded.Validation.SchemaVersion);
        Assert.Equal("_official", loaded.Validation.PackId);
        Assert.Equal("official", loaded.Validation.Origin);
        Assert.Equal("_official", loaded.Validation.SourceId);
        Assert.Equal("1.0.0", loaded.Validation.Version);
        Assert.Equal(0, loaded.Validation.Priority);
        Assert.False(resolver.IsEmpty);
        Assert.Equal(14, resolver.DeclaredShardCount);
        Assert.Equal(14, resolver.LoadedShardCount);

        var entries = resolver.Entries;
        // 当前基线没有 .forecast.json；索引中的 forecast 条数必须与实际伴随文件数一致。
        var forecastFiles = Directory.Exists(Path.Combine(roots.TimelineRoot, "encounters"))
            ? Directory.GetFiles(Path.Combine(roots.TimelineRoot, "encounters"), "*.forecast.json", SearchOption.AllDirectories)
            : Array.Empty<string>();
        Assert.Equal(2446 + forecastFiles.Length, entries.Count);
        var counts = entries.GroupBy(e => e.Role).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(13, counts.GetValueOrDefault(ContentPackRoles.EncounterAxis));
        Assert.Equal(420, counts.GetValueOrDefault(ContentPackRoles.EncounterScript));
        Assert.Equal(76, counts.GetValueOrDefault(ContentPackRoles.Flow));
        Assert.Equal(2, counts.GetValueOrDefault(ContentPackRoles.FlowScript));
        Assert.Equal(273, counts.GetValueOrDefault(ContentPackRoles.JobAxis));
        Assert.Equal(1576, counts.GetValueOrDefault(ContentPackRoles.JobScript));
        Assert.Equal(8, counts.GetValueOrDefault(ContentPackRoles.Static));
        Assert.Equal(39, counts.GetValueOrDefault(ContentPackRoles.Strategy));
        Assert.Equal(39, counts.GetValueOrDefault(ContentPackRoles.Waymark));

        Assert.Equal(forecastFiles.Length, counts.GetValueOrDefault(ContentPackRoles.Forecast));

        // 全量条目根别名恒为 bundle；唯一身份 (sourceId,dutyKey,role,variant) 与包元数据一致；野外与 overworld/ 路径零条目。
        var identities = entries
            .Select(e => $"{e.SourceId}|{e.DutyKey}|{e.Role}|{e.Variant}".ToLowerInvariant())
            .ToHashSet(StringComparer.Ordinal);
        Assert.Equal(entries.Count, identities.Count);
        Assert.All(entries, entry =>
        {
            Assert.Equal("_official", entry.SourceId);
            Assert.Equal("_official", entry.PackId);
            Assert.Equal("bundle", entry.RootAlias);
            Assert.True(
                entry.Path.StartsWith("duties/", StringComparison.OrdinalIgnoreCase)
                || entry.Path.StartsWith("timeline/", StringComparison.OrdinalIgnoreCase),
                $"entry path must be relative to pack root: {entry.Path}");
            Assert.False(resolver.IsOverworldDutyKey(entry.DutyKey));
            Assert.False(entry.Path.StartsWith("duties/overworld/", StringComparison.OrdinalIgnoreCase));
            Assert.Equal(64, entry.Sha256.Length);
        });

        // 全量 2446 条均能经解析入口复核路径/哈希并返回包内命中。
        foreach (var entry in entries)
        {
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

    // 2. dsr↔dsw2 别名与 1062 三步骤 / 超时 / 失败分支无损
    [Fact]
    public void OfficialPackPreservesDsw2AliasAnd1062FlowScriptChain()
    {
        var resolver = LoadOfficial();

        // dsr 轴/职业轴/职业脚本归一到 dsw2，但保留 encounterId=dsr 与原始包内路径；manifest/数值桥接无冲突。
        Assert.True(resolver.TryResolve("dsw2", ContentPackRoles.EncounterAxis, "dsr", out var dsrAxis));
        Assert.Equal(ContentPackResolutionKind.Pack, dsrAxis.Kind);
        var axisEntry = dsrAxis.Entry!;
        Assert.Equal("dsw2", axisEntry.DutyKey);
        Assert.Equal("dsr", axisEntry.Variant);
        Assert.Equal("dsr", axisEntry.EncounterId);
        Assert.Equal(968u, axisEntry.TerritoryId);
        Assert.Equal(788u, axisEntry.CfcId);
        Assert.Equal("timeline/encounters/ultimate/dsr.encounter.json", axisEntry.Path);
        Assert.EndsWith("timeline/encounters/ultimate/dsr.encounter.json", dsrAxis.AbsolutePath!.Replace('\\', '/'));

        Assert.True(resolver.TryResolve("dsw2", ContentPackRoles.JobAxis, "ai.sam", out var dsrJob));
        var jobEntry = dsrJob.Entry!;
        Assert.Equal("dsw2", jobEntry.DutyKey);
        Assert.Equal("dsr", jobEntry.EncounterId);
        Assert.Equal("ai.sam", jobEntry.AcrId);
        Assert.Equal("cb1838d85b3fac98", jobEntry.EncounterHash);
        Assert.Equal("timeline/jobs/ultimate/ai.sam/dsr.job.json", jobEntry.Path);

        Assert.True(resolver.TryResolve("dsw2", ContentPackRoles.JobScript, "ai.sam/P01_P1", out var dsrScript));
        Assert.Equal("timeline/jobs/ultimate/ai.sam/scripts/dsr/P01_P1.cs", dsrScript.Entry!.Path);
        Assert.Equal("dsw2", dsrScript.Entry.DutyKey);
        Assert.Equal("dsr", dsrScript.Entry.EncounterId);

        // 别名不产生重复身份：不存在 dutyKey=dsr 的包条目；用原键 dsr 查不命中（规范键为 dsw2），绝不回退旧根。
        Assert.DoesNotContain(resolver.Entries, e => string.Equals(e.DutyKey, "dsr", StringComparison.OrdinalIgnoreCase));
        Assert.False(resolver.TryResolve("dsr", ContentPackRoles.EncounterAxis, "dsr", out var aliasQuery));
        Assert.Equal(ContentPackResolutionKind.NotFound, aliasQuery.Kind);
        Assert.Null(aliasQuery.AbsolutePath);
        Assert.Null(aliasQuery.Entry);

        // dsw2 绑定策略/标点通过规范 dutyKey 解析；标点 mapId=788 与 CFC 788 对应。
        Assert.True(resolver.TryResolve("dsw2", ContentPackRoles.Strategy, "default", out var dsw2Strategy));
        Assert.Equal("duties/strategies/dsw2.strategies.json", dsw2Strategy.Entry!.Path);
        Assert.True(resolver.TryResolve("dsw2", ContentPackRoles.Waymark, "default", out var dsw2Waymark));
        Assert.Equal("duties/waymarks/dsw2.waymarks.json", dsw2Waymark.Entry!.Path);
        Assert.Equal(788u, dsw2Waymark.Entry.MapId);

        // 1062 硬样本：territoryId 1062 ↔ dutyKey d26snowcloak ↔ scriptKey 1062_snowcloak，三步骤与超时/失败分支。
        Assert.True(resolver.TryResolve("d26snowcloak", ContentPackRoles.Flow, "default", out var flow));
        var flowEntry = flow.Entry!;
        Assert.Equal(1062u, flowEntry.TerritoryId);
        Assert.Equal(27u, flowEntry.CfcId);
        Assert.Equal("bundle", flowEntry.RootAlias);
        Assert.Equal("duties/flows/1062.flow.json", flowEntry.Path);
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
        Assert.Equal("duties/flow-scripts/1062_snowcloak.cs", scriptEntry.Path);
        var flowScriptSource = File.ReadAllText(flowScript.AbsolutePath!);
        Assert.Contains("key1_and_door", flowScriptSource);
        Assert.Contains("gauntlet_room", flowScriptSource);
        Assert.Contains("key2_and_door", flowScriptSource);
        Assert.Contains("DutyFlowScriptResult.Fail", flowScriptSource);
        Assert.Contains("TickStep", flowScriptSource);

        // 1036 对照：2 个步骤、15/45 秒超时、同脚本键；别名不破坏其它流程。
        Assert.True(resolver.TryResolve("d01sastasha", ContentPackRoles.FlowScript, "1036_sastasha", out var flowScript1036));
        Assert.Equal(["read_memo", "coral_and_switch"], flowScript1036.Entry!.ScriptSteps.ToArray());
        Assert.Equal("fail", flowScript1036.Entry.UnknownStepResult);
        Assert.True(resolver.TryResolve("d01sastasha", ContentPackRoles.Flow, "default", out var flow1036));
        Assert.Equal(new int?[] { 15, 45 }, flow1036.Entry!.ScriptNodes.Select(n => n.ScriptTimeoutSec).ToArray());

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

    // 3. M10S 21 轴同 hash、82 脚本、8 位置计划对应物与 FRU 7 阶段分支/脚本阶段声明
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

        var m10sScripts = resolver.Entries.Where(e => e.DutyKey == "m10s" && e.Role == ContentPackRoles.JobScript).ToArray();
        Assert.Equal(82, m10sScripts.Length);
        // ai.bard/ai.mch 的 P03_p3_p4 声明阶段 p3,p4（20+0 其它职业是单阶段 P03_P3）。
        var bardP03 = Assert.Single(m10sScripts, s => s.AcrId == "ai.bard" && s.Path.EndsWith("P03_p3_p4.cs", StringComparison.Ordinal));
        Assert.Equal(["p3", "p4"], bardP03.PhaseIds.ToArray());
        var mchP03 = Assert.Single(m10sScripts, s => s.AcrId == "ai.mch" && s.Path.EndsWith("P03_p3_p4.cs", StringComparison.Ordinal));
        Assert.Equal(["p3", "p4"], mchP03.PhaseIds.ToArray());
        var samP03 = Assert.Single(m10sScripts, s => s.AcrId == "ai.sam" && s.Path.EndsWith("P03_P3.cs", StringComparison.Ordinal));
        Assert.Equal(["p3"], samP03.PhaseIds.ToArray());

        // M10S 机制脚本组、3 策略、3 标点均来自绑定项；静态表共 8 条（含 manifest/metadata/i18n/deepdungeon/quest-battles）。
        Assert.True(resolver.TryResolve("m10s", ContentPackRoles.EncounterScript, "main", out var m10sScript));
        var files = m10sScript.Entry!.Files;
        var scriptFile = Assert.Single(files);
        Assert.Equal("duties/scripts/m10s/M10sEncounterScript.cs", scriptFile.Path);
        Assert.Equal("duties/scripts/m10s", m10sScript.Entry.ScriptDirectory);
        var strategyVariants = resolver.Entries.Where(e => e.DutyKey == "m10s" && e.Role == ContentPackRoles.Strategy).Select(e => e.Variant).OrderBy(v => v, StringComparer.Ordinal).ToArray();
        Assert.Equal(["cn_moogle", "default", "game8"], strategyVariants);
        var waymarkVariants = resolver.Entries.Where(e => e.DutyKey == "m10s" && e.Role == ContentPackRoles.Waymark).Select(e => e.Variant).OrderBy(v => v, StringComparer.Ordinal).ToArray();
        Assert.Equal(["cn_moogle", "default", "game8"], waymarkVariants);
        var m10sWaymark = Assert.Single(resolver.Entries, e => e.DutyKey == "m10s" && e.Role == ContentPackRoles.Waymark && e.Variant == "default");
        Assert.Equal(1071u, m10sWaymark.MapId);
        Assert.Equal(8, resolver.Entries.Count(e => e.Role == ContentPackRoles.Static));

        // FRU：副本轴 7 阶段（含 p3-end/p4-end 过渡阶段），p3/p4 分支与 entryOffsetMs 优先级完整保留。
        var fruAxis = Assert.Single(resolver.Entries, e => e.DutyKey == "fru" && e.Role == ContentPackRoles.EncounterAxis);
        Assert.Equal(["p1", "p2", "p3", "p3-end", "p4", "p4-end", "p5"], fruAxis.PhaseIds.ToArray());
        // BranchTargets 汇总所有阶段转场目标（含普通顺序 p2/p3/...），必须包含 FRU 的除尾部阶段 p3-end/p4-end 之外的分支目标。
        Assert.Contains("p3-end", fruAxis.BranchTargets);
        Assert.Contains("p4", fruAxis.BranchTargets);
        Assert.Contains("p4-end", fruAxis.BranchTargets);
        Assert.Contains("p5", fruAxis.BranchTargets);
        Assert.DoesNotContain("p1", fruAxis.BranchTargets);
        Assert.True(resolver.TryResolve("fru", ContentPackRoles.EncounterAxis, "fru", out var fruAxisRes));
        Assert.Equal(ContentPackResolutionKind.Pack, fruAxisRes.Kind);
        var fruAxisPath = fruAxisRes.AbsolutePath!.Replace('\\', '/');
        Assert.EndsWith("data/packs/_official/timeline/encounters/ultimate/fru.encounter.json", fruAxisPath);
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

        // FRU 21 份轴同 hash 508e4171ceb50a9f；105 份脚本；ai.blm/ai.bard 的 P03/P04 声明尾部阶段（常量或字面量均解析）。
        var fruAxes = resolver.Entries.Where(e => e.DutyKey == "fru" && e.Role == ContentPackRoles.JobAxis).ToArray();
        Assert.Equal(21, fruAxes.Length);
        Assert.All(fruAxes, axis => Assert.Equal("508e4171ceb50a9f", axis.EncounterHash));
        Assert.Equal(ExpectedAcrIds.OrderBy(x => x, StringComparer.Ordinal), fruAxes.Select(a => a.AcrId!).OrderBy(x => x, StringComparer.Ordinal));
        var fruScripts = resolver.Entries.Where(e => e.DutyKey == "fru" && e.Role == ContentPackRoles.JobScript).ToArray();
        Assert.Equal(105, fruScripts.Length);
        foreach (var acrId in new[] { "ai.blm", "ai.bard", "ai.sam" })
        {
            var p03 = Assert.Single(fruScripts, s => s.AcrId == acrId && s.Path.EndsWith("P03_P3.cs", StringComparison.Ordinal));
            Assert.Equal(["p3", "p3-end"], p03.PhaseIds.ToArray());
            var p04 = Assert.Single(fruScripts, s => s.AcrId == acrId && s.Path.EndsWith("P04_P4.cs", StringComparison.Ordinal));
            Assert.Equal(["p4", "p4-end"], p04.PhaseIds.ToArray());
        }

        Assert.True(resolver.TryResolve("fru", ContentPackRoles.JobScript, "ai.blm/P03_P3", out var blmP03));
        Assert.Equal(ContentPackResolutionKind.Pack, blmP03.Kind);
        Assert.EndsWith("timeline/jobs/ultimate/ai.blm/scripts/fru/P03_P3.cs", blmP03.AbsolutePath!.Replace('\\', '/'));
    }

    // 4. 校验器：重复键、同源冲突、角色关联键缺失、schema/origin/packId/sourceId 错误
    [Fact]
    public void ValidatorRejectsDuplicateKeysSameSourceConflictsAndInvalidRoleKeys()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("dup");
        var roots = ContentPackTestFixtures.CreateRoots(temp);
        var manifestSha = ContentPackTestFixtures.WriteFile(roots.DutiesRoot, "manifest.json", "{}");
        var sharedSha = ContentPackTestFixtures.WriteFile(roots.DutiesRoot, "shared.json", "{\"shared\":true}");

        // (a) 重复键：同源同 (dutyKey,role,variant) 两次出现；第二条报 DUPLICATE_KEY 并指向 entries[0]。
        var duplicatePack = ContentPackTestFixtures.WritePack(temp, "pack-dup", "dup", "managed", null,
        [
            ContentPackTestFixtures.StaticEntry("duties/manifest", "duties", "manifest.json", manifestSha),
            ContentPackTestFixtures.StaticEntry("duties/manifest", "duties", "manifest.json", manifestSha),
        ]);
        var duplicateResult = Validate(duplicatePack, roots);
        Assert.False(duplicateResult.IsValid);
        var duplicateIssue = Assert.Single(duplicateResult.Issues, i => i.Code == "DUPLICATE_KEY");
        Assert.Equal(1, duplicateIssue.EntryIndex);
        Assert.Equal("@global", duplicateIssue.DutyKey);
        Assert.Equal("static", duplicateIssue.Role);
        Assert.Equal("duties/manifest", duplicateIssue.Variant);
        Assert.Equal("duties/manifest.json", duplicateIssue.Path);
        Assert.Contains("entries[0]", duplicateIssue.Message);
        Assert.Contains("entries[1]", duplicateIssue.Format());
        Assert.Contains("DUPLICATE_KEY", duplicateIssue.Format());

        // (b) 同源冲突：同路径同哈希但被两个不同身份占用（static 不允许一文件多身份）。
        var conflictPack = ContentPackTestFixtures.WritePack(temp, "pack-conflict", "conflict", "managed", null,
        [
            ContentPackTestFixtures.StaticEntry("a", "duties", "shared.json", sharedSha),
            ContentPackTestFixtures.StaticEntry("b", "duties", "shared.json", sharedSha),
        ]);
        var conflictResult = Validate(conflictPack, roots);
        Assert.False(conflictResult.IsValid);
        var conflictIssue = Assert.Single(conflictResult.Issues, i => i.Code == "SAME_SOURCE_CONFLICT");
        Assert.Equal(1, conflictIssue.EntryIndex);
        Assert.Equal("duties/shared.json", conflictIssue.Path);
        Assert.Contains("entries[0]", conflictIssue.Message);

        // (c) 同键不同内容：同时命中 DUPLICATE_KEY + SAME_SOURCE_CONFLICT。
        var otherSha = ContentPackTestFixtures.WriteFile(roots.DutiesRoot, "other.json", "{\"other\":true}");
        var mixedPack = ContentPackTestFixtures.WritePack(temp, "pack-mixed", "mixed", "managed", null,
        [
            ContentPackTestFixtures.StaticEntry("duties/manifest", "duties", "manifest.json", manifestSha),
            ContentPackTestFixtures.StaticEntry("duties/manifest", "duties", "other.json", otherSha),
        ]);
        var mixedResult = Validate(mixedPack, roots);
        Assert.False(mixedResult.IsValid);
        Assert.Contains(mixedResult.Issues, i => i.EntryIndex == 1 && i.Code == "DUPLICATE_KEY");
        Assert.Contains(mixedResult.Issues, i => i.EntryIndex == 1 && i.Code == "SAME_SOURCE_CONFLICT");

        // (d) 角色关联键缺失：strategy 缺 strategyId、waymark 缺 mapId、forecast 缺 encounterId/encounterHash。
        var strategySha = ContentPackTestFixtures.WriteFile(roots.DutiesRoot, "strategies/m10s.strategies.json", "{\"strategies\":[]}");
        var waymarkSha = ContentPackTestFixtures.WriteFile(roots.DutiesRoot, "waymarks/m10s.waymarks.json", "{\"presets\":[]}");
        var forecastSha = ContentPackTestFixtures.WriteFile(roots.TimelineRoot, "encounters/savage/demo.forecast.json", "{}");
        var roleKeyPack = ContentPackTestFixtures.WritePack(temp, "pack-rolekeys", "rolekeys", "managed", null,
        [
            ContentPackTestFixtures.Entry("m10s", ContentPackRoles.Strategy, "default", "duties", "strategies/m10s.strategies.json", strategySha),
            ContentPackTestFixtures.Entry("m10s", ContentPackRoles.Waymark, "default", "duties", "waymarks/m10s.waymarks.json", waymarkSha, e => e["strategyId"] = "default"),
            ContentPackTestFixtures.Entry("m10s", ContentPackRoles.Forecast, "demo", "timeline", "encounters/savage/demo.forecast.json", forecastSha, e => e["encounterId"] = "demo"),
        ]);
        var roleKeyResult = Validate(roleKeyPack, roots);
        Assert.False(roleKeyResult.IsValid);
        Assert.Contains(roleKeyResult.Issues, i => i.EntryIndex == 0 && i.Code == "ROLE_KEY_MISMATCH" && i.Role == "strategy");
        Assert.Contains(roleKeyResult.Issues, i => i.EntryIndex == 1 && i.Code == "ROLE_KEY_MISMATCH" && i.Role == "waymark");
        Assert.True(roleKeyResult.Issues.Count(i => i.EntryIndex == 2 && i.Code == "ROLE_KEY_MISMATCH") >= 1);
        Assert.All(roleKeyResult.Issues, i => Assert.NotNull(i.Format()));

        // (e) 包级 schema/packId/origin/version/sourceId 错误均定位到 pack。
        var badDoc = new JsonObject
        {
            ["schema"] = "wrong-schema",
            ["schemaVersion"] = 2,
            ["packId"] = "bad id",
            ["origin"] = "official",
            ["sourceId"] = "actual-source",
            ["version"] = "",
            ["priority"] = "not-an-int",
            ["entries"] = new JsonArray(),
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

    // 5. 校验器：路径越界（..）、绝对路径、设备名、越界根别名、符号链接/联接逃逸
    [Fact]
    public void ValidatorRejectsTraversalAbsolutePathsDevicesBadRootsAndSymlinkEscape()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("paths");
        var roots = ContentPackTestFixtures.CreateRoots(temp);
        var manifestSha = ContentPackTestFixtures.WriteFile(roots.DutiesRoot, "manifest.json", "{}");

        // (a) .. 路径穿越
        var traversalPack = ContentPackTestFixtures.WritePack(temp, "pack-traversal", "traversal", "managed", null,
        [
            ContentPackTestFixtures.StaticEntry("duties/manifest", "duties", "../outside/secret.txt", manifestSha),
        ]);
        var traversalResult = Validate(traversalPack, roots);
        var traversalIssue = Assert.Single(traversalResult.Issues);
        Assert.Equal("PATH_TRAVERSAL", traversalIssue.Code);
        Assert.Equal(0, traversalIssue.EntryIndex);
        Assert.Equal("../outside/secret.txt", traversalIssue.Path);
        Assert.Contains("entries[0]", traversalIssue.Format());

        // (b) 绝对路径（盘符；直接传 root=bundle，避免 Linux 下 Path.IsPathRooted 误把盘符路径当成相对路径拼接 duties/）
        var absolutePack = ContentPackTestFixtures.WritePack(temp, "pack-absolute", "absolute", "managed", null,
        [
            ContentPackTestFixtures.StaticEntry("duties/manifest", "bundle", "C:/outside/secret.txt", manifestSha),
        ]);
        var absoluteResult = Validate(absolutePack, roots);
        var absoluteIssue = Assert.Single(absoluteResult.Issues);
        Assert.Equal("PATH_ABSOLUTE", absoluteIssue.Code);
        Assert.Equal(0, absoluteIssue.EntryIndex);

        // (c) Windows 设备名（含扩展名变体）
        var devicePack = ContentPackTestFixtures.WritePack(temp, "pack-device", "device", "managed", null,
        [
            ContentPackTestFixtures.StaticEntry("con", "duties", "CON", manifestSha),
            ContentPackTestFixtures.StaticEntry("nul", "duties", "nul.txt", manifestSha),
        ]);
        var deviceResult = Validate(devicePack, roots);
        Assert.False(deviceResult.IsValid);
        var deviceIssues = deviceResult.Issues.Where(i => i.Code == "DEVICE_NAME").ToArray();
        Assert.Equal(2, deviceIssues.Length);
        Assert.Equal([0, 1], deviceIssues.Select(i => i.EntryIndex!.Value).OrderBy(i => i).ToArray());

        // (d) 越界根别名（仅 bundle 允许；旧 duties/timeline 别名也已拒绝）
        var rootAliasDoc = ContentPackTestFixtures.PackDocument("rootalias2", "managed", null,
        [
            ContentPackTestFixtures.StaticEntry("duties/manifest", "secrets", "manifest.json", manifestSha),
        ]);
        var rootAliasDir = Path.Combine(temp.Path, "pack-rootalias2");
        ContentPackTestFixtures.WritePackFile(rootAliasDir, rootAliasDoc);
        var rootAliasResult = Validate(rootAliasDir, roots);
        var rootAliasIssue = Assert.Single(rootAliasResult.Issues);
        Assert.Equal("ROOT_ALIAS_INVALID", rootAliasIssue.Code);
        Assert.Equal(0, rootAliasIssue.EntryIndex);
        Assert.Equal("@global", rootAliasIssue.DutyKey);
        Assert.Contains("only 'bundle'", rootAliasIssue.Message);

        // (e) 符号链接/联接逃逸：根内 link 指向根外目录，拒绝且不读外部文件。
        var outsideDir = Path.Combine(temp.Path, "outside");
        Directory.CreateDirectory(outsideDir);
        var outsideFile = Path.Combine(outsideDir, "secret.txt");
        File.WriteAllText(outsideFile, "outside-secret");
        var outsideSha = ContentPackPathPolicy.Sha256File(outsideFile);
        var linkPath = Path.Combine(roots.DutiesRoot, "linked");
        Assert.True(ContentPackTestFixtures.TryCreateDirectoryLink(linkPath, outsideDir), "无法创建符号链接/junction 夹具");
        try
        {
            var symlinkPack = ContentPackTestFixtures.WritePack(temp, "pack-symlink", "symlink", "managed", null,
            [
                ContentPackTestFixtures.StaticEntry("duties/linked", "duties", "linked/secret.txt", outsideSha),
            ]);
            var symlinkResult = Validate(symlinkPack, roots);
            Assert.False(symlinkResult.IsValid);
            var symlinkIssue = Assert.Single(symlinkResult.Issues);
            Assert.Equal("SYMLINK_ESCAPE", symlinkIssue.Code);
            Assert.Equal(0, symlinkIssue.EntryIndex);
            Assert.Equal("duties/linked/secret.txt", symlinkIssue.Path);
            Assert.Contains("linked", symlinkIssue.Message);
        }
        finally
        {
            try { Directory.Delete(linkPath); } catch { /* Best-effort link cleanup. */ }
        }

        // (f) 反斜杠路径与 ADS 冒号同样拒绝（跨平台确定性）。
        var backslashPack = ContentPackTestFixtures.WritePack(temp, "pack-backslash", "backslash", "managed", null,
        [
            ContentPackTestFixtures.StaticEntry("duties/manifest", "duties", "sub\\manifest.json", manifestSha),
        ]);
        var backslashResult = Validate(backslashPack, roots);
        Assert.Contains(backslashResult.Issues, i => i.Code == "PATH_INVALID" && i.EntryIndex == 0);
    }

    // 6. 校验器：不存在文件、哈希失配、overworld 条目一律拒绝
    [Fact]
    public void ValidatorRejectsMissingFilesHashMismatchAndOverworldEntries()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("filecheck");
        var roots = ContentPackTestFixtures.CreateRoots(temp);
        var manifestSha = ContentPackTestFixtures.WriteFile(roots.DutiesRoot, "manifest.json", "{}");

        // (a) 不存在文件
        var missingPack = ContentPackTestFixtures.WritePack(temp, "pack-missing", "missing", "managed", null,
        [
            ContentPackTestFixtures.StaticEntry("duties/missing", "duties", "missing.json", manifestSha),
        ]);
        var missingResult = Validate(missingPack, roots);
        var missingIssue = Assert.Single(missingResult.Issues);
        Assert.Equal("FILE_NOT_FOUND", missingIssue.Code);
        Assert.Equal(0, missingIssue.EntryIndex);
        Assert.Equal("duties/missing.json", missingIssue.Path);

        // (b) 哈希失配（条目声明的哈希与文件实际内容不一致）
        var wrongHashPack = ContentPackTestFixtures.WritePack(temp, "pack-hash", "hash", "managed", null,
        [
            ContentPackTestFixtures.StaticEntry("duties/manifest", "duties", "manifest.json", Sha256Zeros()),
        ]);
        var wrongHashResult = Validate(wrongHashPack, roots);
        var wrongHashIssue = Assert.Single(wrongHashResult.Issues);
        Assert.Equal("HASH_MISMATCH", wrongHashIssue.Code);
        Assert.Equal(0, wrongHashIssue.EntryIndex);
        Assert.Equal("@global", wrongHashIssue.DutyKey);
        Assert.Equal("duties/manifest.json", wrongHashIssue.Path);
        Assert.Equal(ContentPackPathPolicy.Sha256File(Path.Combine(roots.DutiesRoot, "manifest.json")), manifestSha);

        // (c) overworld 路径与 overworld entryKey 均不得进入包（不静默激活）。
        var overworldRegistry = "{\"schemaVersion\":1,\"entries\":[{\"entryKey\":\"fate_test\",\"dataId\":999999}]}";
        var overworldSha = ContentPackTestFixtures.WriteFile(roots.DutiesRoot, "overworld/overworld.json", overworldRegistry);
        var overworldPack = ContentPackTestFixtures.WritePack(temp, "pack-overworld", "overworld", "managed", null,
        [
            ContentPackTestFixtures.StaticEntry("overworld/registry", "duties", "overworld/overworld.json", overworldSha, tableId: "overworld"),
            ContentPackTestFixtures.Entry("fate_test", ContentPackRoles.Static, "fate", "duties", "manifest.json", manifestSha, e => e["tableId"] = "fate"),
        ]);
        var overworldResult = Validate(overworldPack, roots);
        Assert.False(overworldResult.IsValid);
        var overworldIssues = overworldResult.Issues.Where(i => i.Code == "OVERWORLD_NOT_INDEXABLE").ToArray();
        Assert.Equal(2, overworldIssues.Length);
        Assert.Equal([0, 1], overworldIssues.Select(i => i.EntryIndex!.Value).OrderBy(i => i).ToArray());
        Assert.Contains(overworldIssues, i => i.DutyKey == "@global" && i.Path == "duties/overworld/overworld.json");
        Assert.Contains(overworldIssues, i => i.DutyKey == "fate_test" && i.Path == "duties/manifest.json");
    }

    // 7. 跨来源同名同哈希并存、不折叠；同 sourceId 跨包重复键按同源冲突排除
    [Fact]
    public void CrossRepositorySameNameSameHashCoexistsAndSameSourceConflictsFail()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("cross");
        var alphaRoots = ContentPackTestFixtures.CreateRoots(temp, "alpha-");
        var betaRoots = ContentPackTestFixtures.CreateRoots(temp, "beta-");
        const string content = "{\"strategies\":[]}";
        var alphaSha = ContentPackTestFixtures.WriteFile(alphaRoots.DutiesRoot, "strategies/m10s.strategies.json", content);
        var betaSha = ContentPackTestFixtures.WriteFile(betaRoots.DutiesRoot, "strategies/m10s.strategies.json", content);
        Assert.Equal(alphaSha, betaSha);

        var alphaEntry = ContentPackTestFixtures.Entry("m10s", ContentPackRoles.Strategy, "default", "duties", "strategies/m10s.strategies.json", alphaSha, e => e["strategyId"] = "default");
        var betaEntry = ContentPackTestFixtures.Entry("m10s", ContentPackRoles.Strategy, "default", "duties", "strategies/m10s.strategies.json", betaSha, e => e["strategyId"] = "default");
        ContentPackTestFixtures.WritePackFile(alphaRoots.BundleRoot, ContentPackTestFixtures.PackDocument("alpha", "managed", "alpha", [alphaEntry]));
        ContentPackTestFixtures.WritePackFile(betaRoots.BundleRoot, ContentPackTestFixtures.PackDocument("beta", "managed", "beta", [betaEntry]));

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
        Assert.EndsWith(Path.Combine("duties", "strategies", "m10s.strategies.json"), betaPicked.AbsolutePath!);
        Assert.StartsWith(Path.GetFullPath(betaRoots.BundleRoot), Path.GetFullPath(betaPicked.AbsolutePath!), StringComparison.OrdinalIgnoreCase);
        Assert.False(resolver.TryResolve("m10s", ContentPackRoles.Strategy, "default", out var ambiguous));
        Assert.Equal("ambiguous-sources", ambiguous.Reason);

        // 同 sourceId 跨包重复键 → SAME_SOURCE_CONFLICT，双方条目均排除。
        var gamma1Roots = ContentPackTestFixtures.CreateRoots(temp, "gamma1-");
        var gamma2Roots = ContentPackTestFixtures.CreateRoots(temp, "gamma2-");
        var g1Sha = ContentPackTestFixtures.WriteFile(gamma1Roots.DutiesRoot, "strategies/m10s.strategies.json", content);
        var g2Sha = ContentPackTestFixtures.WriteFile(gamma2Roots.DutiesRoot, "strategies/m10s.strategies.json", content);
        ContentPackTestFixtures.WritePackFile(gamma1Roots.BundleRoot, ContentPackTestFixtures.PackDocument("gamma1", "managed", "shared-source",
        [
            ContentPackTestFixtures.Entry("m10s", ContentPackRoles.Strategy, "default", "duties", "strategies/m10s.strategies.json", g1Sha, e => e["strategyId"] = "default"),
        ]));
        ContentPackTestFixtures.WritePackFile(gamma2Roots.BundleRoot, ContentPackTestFixtures.PackDocument("gamma2", "managed", "shared-source",
        [
            ContentPackTestFixtures.Entry("m10s", ContentPackRoles.Strategy, "default", "duties", "strategies/m10s.strategies.json", g2Sha, e => e["strategyId"] = "default"),
        ]));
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
            ("@global", ContentPackRoles.Static, "timeline/game-dict"),
        })
        {
            Assert.False(missing.TryResolve(query.DutyKey, query.Role, query.Variant, out var resolution), $"{query.Role}/{query.Variant} must not resolve without a pack");
            Assert.Equal(ContentPackResolutionKind.NotFound, resolution.Kind);
            Assert.Null(resolution.AbsolutePath);
            Assert.Null(resolution.Entry);
            Assert.Empty(missing.ResolveAll(query.DutyKey, query.Role, query.Variant));
        }

        // 只有旧式 duties/timeline 目录、没有 pack.json 的目录：也不能被发现或解析。
        using var loose = new ContentPackTestFixtures.TempDirectory("loose");
        ContentPackTestFixtures.WriteFile(loose.Path, "duties/manifest.json", "{}");
        ContentPackTestFixtures.WriteFile(loose.Path, "duties/strategies/m10s.strategies.json", "{\"strategies\":[]}");
        ContentPackTestFixtures.WriteFile(loose.Path, "timeline/encounters/savage/m10s.encounter.json", "{}");
        var looseResolver = ContentPackResolver.Load([new ContentPackSource(loose.Path)]);
        Assert.Contains(looseResolver.LoadIssues, i => i.Code == "PACK_NOT_FOUND");
        Assert.True(looseResolver.IsEmpty);
        Assert.False(looseResolver.TryResolve("m10s", ContentPackRoles.Strategy, "default", out _));
        Assert.False(ContentPackLocator.TryCreate(Path.Combine(loose.Path, "duties"), out _));
        Assert.False(ContentPackLocator.TryCreate(Path.Combine(loose.Path, "timeline"), out _));

        // 包损坏（哈希失配）：整包拒绝，不部分放行，也不回退旧根。
        var badRoots = ContentPackTestFixtures.CreateRoots(temp, "bad-");
        ContentPackTestFixtures.WriteFile(badRoots.DutiesRoot, "manifest.json", "{}");
        ContentPackTestFixtures.WritePackFile(badRoots.BundleRoot, ContentPackTestFixtures.PackDocument("bad", "managed", null,
        [
            ContentPackTestFixtures.StaticEntry("duties/manifest", "duties", "manifest.json", Sha256Zeros()),
        ]));
        var badResolver = ContentPackResolver.Load([new ContentPackSource(badRoots.BundleRoot)]);
        Assert.Contains(badResolver.LoadIssues, i => i.Code == "HASH_MISMATCH" && i.EntryIndex == 0);
        Assert.True(badResolver.IsEmpty);
        Assert.False(badResolver.TryResolve("@global", ContentPackRoles.Static, "duties/manifest", out var manifestFallback));
        Assert.Equal(ContentPackResolutionKind.NotFound, manifestFallback.Kind);
        Assert.Null(manifestFallback.AbsolutePath);
        Assert.Null(manifestFallback.Entry);
    }

    // 9. 野外 194 条：永不从包解析/激活（overworld 文件不进入任何包条目）
    [Fact]
    public void ResolverKeepsOverworldUnresolvableAndNeverActivatesFromPack()
    {
        var resolver = LoadOfficial();
        Assert.True(resolver.IsOverworldDutyKey("fate_archaeotania"));
        Assert.True(resolver.IsOverworldDutyKey("hunt_aegeiros"));
        Assert.True(resolver.IsOverworldDutyKey("goldsaucer_the_slice_is_right"));
        Assert.False(resolver.IsOverworldDutyKey("m10s"));

        // 官方索引没有任何 overworld 条目（登记/脚本/路径）。
        Assert.DoesNotContain(resolver.Entries, e =>
            e.Role == ContentPackRoles.EncounterScript && e.DutyKey.StartsWith("fate_", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(resolver.Entries, e => resolver.IsOverworldDutyKey(e.DutyKey));
        Assert.DoesNotContain(resolver.Entries, e => e.Path.StartsWith("duties/overworld/", StringComparison.OrdinalIgnoreCase));

        // 即使包内也存在 overworld/scripts/fate_archaeotania/*.cs，也不得被解析为活跃内容。
        Assert.True(File.Exists(Path.Combine(RepoRoot(), "data", "packs", "_official", "duties", "overworld", "scripts", "fate_archaeotania", "FateArchaeotaniaEncounterScript.cs")));
        foreach (var query in new (string DutyKey, string Role, string Variant)[]
        {
            ("fate_archaeotania", ContentPackRoles.EncounterScript, "main"),
            ("fate_archaeotania", ContentPackRoles.FlowScript, "fate_archaeotania"),
            ("hunt_aegeiros", ContentPackRoles.EncounterScript, "main"),
            ("fate_darkscale1", ContentPackRoles.Strategy, "default"),
        })
        {
            Assert.False(resolver.TryResolve(query.DutyKey, query.Role, query.Variant, out var resolution), $"overworld {query.DutyKey} must stay unresolved");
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

    // 10. forecast 角色：合法条目校验/解析，绑定键 encounterId+encounterHash 必需
    [Fact]
    public void ForecastEntryValidatesAndResolvesWithEncounterHashBinding()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("forecast");
        var roots = ContentPackTestFixtures.CreateRoots(temp);
        var forecastPath = "encounters/savage/demo.forecast.json";
        var forecastSha = ContentPackTestFixtures.WriteFile(roots.TimelineRoot, forecastPath,
            "{\"schemaVersion\":1,\"dutyKey\":\"demo\",\"encounterId\":\"demo\",\"encounterHash\":\"0123456789abcdef\",\"coverage\":[],\"windows\":[]}");
        var forecastEntry = ContentPackTestFixtures.Entry("demo", ContentPackRoles.Forecast, "demo", "timeline", forecastPath, forecastSha, e =>
        {
            e["encounterId"] = "demo";
            e["encounterHash"] = "0123456789abcdef";
        });
        ContentPackTestFixtures.WritePackFile(roots.BundleRoot, ContentPackTestFixtures.PackDocument("forecast", "managed", null, [forecastEntry]));
        var validation = Validate(roots.BundleRoot, roots);
        Assert.True(validation.IsValid, string.Join(Environment.NewLine, validation.Issues.Select(i => i.Format())));
        var resolver = ContentPackResolver.Load([new ContentPackSource(roots.BundleRoot)]);
        Assert.Empty(resolver.LoadIssues);
        Assert.True(resolver.TryResolve("demo", ContentPackRoles.Forecast, "demo", out var resolved));
        Assert.Equal(ContentPackResolutionKind.Pack, resolved.Kind);
        Assert.Equal("0123456789abcdef", resolved.Entry!.EncounterHash);
        Assert.Equal("demo", resolved.Entry.EncounterId);
        Assert.Equal(Path.GetFullPath(ContentPackTestFixtures.RootFile(roots, "timeline", forecastPath)), resolved.AbsolutePath);

        // 缺 encounterHash 的 forecast 条目必须被拒绝（不存在“无绑定预报”）。
        var badEntry = ContentPackTestFixtures.Entry("demo", ContentPackRoles.Forecast, "demo", "timeline", forecastPath, forecastSha, e => e["encounterId"] = "demo");
        ContentPackTestFixtures.WritePackFile(roots.BundleRoot, ContentPackTestFixtures.PackDocument("forecastbad", "managed", null, [badEntry]));
        var badValidation = Validate(roots.BundleRoot, roots);
        Assert.False(badValidation.IsValid);
        Assert.Contains(badValidation.Issues, i => i.EntryIndex == 0 && i.Code == "ROLE_KEY_MISMATCH" && i.Role == ContentPackRoles.Forecast);
    }

    // 11. 定位器：由包内 duties/timeline 目录、包目录、Packs 根发现官方包；无 pack.json 的散落目录不发现
    [Fact]
    public void LocatorFindsOfficialPackFromPackSubtreeAndRejectsLooseRoots()
    {
        var repoRoot = RepoRoot();
        var packDir = Path.Combine(repoRoot, "data", "packs", "_official");
        var duties = Path.Combine(packDir, "duties");
        var timeline = Path.Combine(packDir, "timeline");

        Assert.True(ContentPackLocator.TryCreate(duties, out var dutiesResolver));
        Assert.False(dutiesResolver.IsEmpty);
        Assert.True(dutiesResolver.TryResolveEncounterAxis("m10s", out var axis));
        Assert.Equal(ContentPackResolutionKind.Pack, axis.Kind);
        Assert.Equal(Path.Combine(packDir, "timeline", "encounters", "savage", "m10s.encounter.json"), axis.AbsolutePath);
        Assert.True(dutiesResolver.TryResolve("m10s", ContentPackRoles.EncounterScript, "main", out var scriptGroup));
        Assert.Equal(ContentPackResolutionKind.Pack, scriptGroup.Kind);
        Assert.NotNull(scriptGroup.Entry);
        Assert.True(dutiesResolver.TryResolveEntryFiles(scriptGroup.Entry!, out var files));
        Assert.Equal(Path.Combine(packDir, "duties", "scripts", "m10s", "M10sEncounterScript.cs"), Assert.Single(files));

        Assert.True(ContentPackLocator.TryResolvePackDirectory(duties, out var fromDuties));
        Assert.Equal(packDir, fromDuties);
        Assert.True(ContentPackLocator.TryResolvePackDirectory(timeline, out var fromTimeline));
        Assert.Equal(packDir, fromTimeline);
        Assert.True(ContentPackLocator.TryResolvePackDirectory(Path.Combine(repoRoot, "data", "packs"), out var fromPacksRoot));
        Assert.Equal(packDir, fromPacksRoot);
        // 仓库根不自动发现 data/packs（仅显式 data/packs 或 <root>/Packs/_official 子树可发现），避免临时根沿祖先误命中仓库官方包。
        Assert.False(ContentPackLocator.TryResolvePackDirectory(repoRoot, out _));
        Assert.True(ContentPackLocator.TryResolveDutiesRootFromPack(packDir, out var declaredDuties));
        Assert.Equal(duties, declaredDuties);

        Assert.True(ContentPackLocator.TryCreate(timeline, out var timelineResolver));
        Assert.True(timelineResolver.TryResolveEncounterAxis("m10s", out var axisFromTimeline));
        Assert.Equal(ContentPackResolutionKind.Pack, axisFromTimeline.Kind);
        Assert.True(timelineResolver.TryResolveEncounterAxis("dsw2", out _) == false); // encounterId 键是 dsr，不是 dutyKey
        Assert.True(timelineResolver.TryResolveEncounterAxis("dsr", out var dsrAxis));
        Assert.Equal("dsw2", dsrAxis.Entry!.DutyKey);
        Assert.True(timelineResolver.TryResolveJobAxis("m10s", "ai.sam", out var jobAxis));
        Assert.Equal("m10s", jobAxis.Entry!.DutyKey);
        Assert.True(timelineResolver.TryResolveJobAxis("dsr", "ai.sam", out var dsrJob));
        Assert.Equal("dsw2", dsrJob.Entry!.DutyKey);

        // 仓库内临时根（无 pack.json）不得沿祖先命中仓库官方包，也不得把散落旧目录当作包。
        var tempRoot = Path.Combine(repoRoot, ".tmp", "ae4test", "ae4-s2-locator-" + Guid.NewGuid().ToString("N"));
        try
        {
            var looseDuties = Path.Combine(tempRoot, "duties");
            var looseTimeline = Path.Combine(tempRoot, "timeline");
            Directory.CreateDirectory(looseDuties);
            Directory.CreateDirectory(looseTimeline);
            Assert.False(ContentPackLocator.TryCreate(looseDuties, out _));
            Assert.False(ContentPackLocator.TryCreate(looseTimeline, out _));
            Assert.False(ContentPackLocator.TryResolveDutiesRootFromPack(tempRoot, out _));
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
        var duties = Path.Combine(repoRoot, "data", "packs", "_official", "duties");
        Assert.True(ContentPackLocator.TryCreate(duties, out var resolver));

        Assert.True(resolver.TryResolveFlowScript("1062_snowcloak", out var snowcloak));
        Assert.Equal(ContentPackResolutionKind.Pack, snowcloak.Kind);
        Assert.Equal(Path.Combine(duties, "flow-scripts", "1062_snowcloak.cs"), snowcloak.AbsolutePath);
        Assert.Equal(ContentPackRoles.FlowScript, snowcloak.Role);
        Assert.Equal("d26snowcloak", snowcloak.Entry!.DutyKey);
        Assert.Equal("1062_snowcloak", snowcloak.Entry.ScriptKey);
        Assert.Equal(["key1_and_door", "gauntlet_room", "key2_and_door"], snowcloak.Entry.ScriptSteps);
        Assert.Equal("fail", snowcloak.Entry.UnknownStepResult);

        Assert.True(resolver.TryResolveFlowScript("1036_sastasha", out var sastasha));
        Assert.Equal(Path.Combine(duties, "flow-scripts", "1036_sastasha.cs"), sastasha.AbsolutePath);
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
        var packDuties = Path.Combine(root, "Packs", "_official", "duties");

        // 包内脚本声明在非旧约定路径（flow-scripts/impl/...）；不存在旧 bundled 回退路径。
        var packScriptSha = ContentPackTestFixtures.WriteFile(packDuties, "flow-scripts/impl/pack_probe_impl.cs", """
            using AEAssist4.DutyFlow;

            namespace AEAssist4.DutyFlow.Scripts;

            public sealed class PackProbeScript : IDutyFlowScript
            {
                public string ScriptKey => "pack_probe";
                public void Reset() { }
                public DutyFlowScriptResult TickStep(in DutyFlowScriptContext ctx) => DutyFlowScriptResult.Complete();
            }
            """);
        var flowFileSha = ContentPackTestFixtures.WriteFile(packDuties, "flows/9999.flow.json", "{}");
        ContentPackTestFixtures.WritePack(temp, Path.Combine("Packs", "_official"), "_official", "official", null,
        [
            ContentPackTestFixtures.Entry("d00probe", ContentPackRoles.FlowScript, "pack_probe", "duties", "flow-scripts/impl/pack_probe_impl.cs", packScriptSha, e =>
            {
                e["scriptKey"] = "pack_probe";
                e["scriptSteps"] = new JsonArray("probe_step");
                e["unknownStepResult"] = "fail";
            }),
            // 跨条目规则要求 flowScript 被同一 dutyKey 的 flow Script 节点按步骤引用。
            ContentPackTestFixtures.Entry("d00probe", ContentPackRoles.Flow, "default", "duties", "flows/9999.flow.json", flowFileSha, e =>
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

    // 14. EncounterHost manifest/metadata：只读官方包 duties 根（含 static 优先/自定义目录完全替代），无旧根合并
    [Fact]
    public void EncounterHostLoadsCatalogFromOfficialPackAndHonorsCustomDutiesReplacement()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("catalogstatic");
        var root = temp.Path;
        var packDir = Path.Combine(root, "Packs", "_official");
        var packDuties = Path.Combine(packDir, "duties");
        Directory.CreateDirectory(packDuties);
        Directory.CreateDirectory(Path.Combine(root, "Timelines", "_baseline")); // 旧根残留不得参与

        var packManifestSha = ContentPackTestFixtures.WriteFile(packDuties, "manifest.json", JsonSerializer.Serialize(new DutyManifest
        {
            DutiesFile = "metadata/duties.json",
            Entries = [new DutyManifestEntry { DutyKey = "pack_duty", TerritoryId = 9001u, ContentFinderConditionId = 9001u }],
        }));
        var packMetadataSha = ContentPackTestFixtures.WriteFile(packDuties, "metadata/duties.json", JsonSerializer.Serialize(new DutiesMetadataDocument
        {
            Duties = [new DutyMetadataEntry { DutyKey = "pack_duty", TerritoryId = 9001u, ContentFinderConditionId = 9001u, Name = "Pack Duty" }],
        }));
        ContentPackTestFixtures.WritePack(temp, Path.Combine("Packs", "_official"), "_official", "official", null,
        [
            ContentPackTestFixtures.StaticEntry("duties/manifest", "duties", "manifest.json", packManifestSha, "manifest"),
            ContentPackTestFixtures.StaticEntry("duties/metadata", "duties", "metadata/duties.json", packMetadataSha, "metadata"),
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
            DutiesFile = "metadata/duties.json",
            Entries = [new DutyManifestEntry { DutyKey = "legacy_duty", TerritoryId = 9002u, ContentFinderConditionId = 9002u }],
        }));
        ContentPackTestFixtures.WriteFile(root, "Duties/metadata/duties.json", JsonSerializer.Serialize(new DutiesMetadataDocument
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
        ContentPackTestFixtures.WriteFile(customDuties, "manifest.json", JsonSerializer.Serialize(new DutyManifest
        {
            DutiesFile = "metadata/duties.json",
            Entries = [new DutyManifestEntry { DutyKey = "custom_duty", TerritoryId = 9003u, ContentFinderConditionId = 9003u }],
        }));
        ContentPackTestFixtures.WriteFile(customDuties, "metadata/duties.json", JsonSerializer.Serialize(new DutiesMetadataDocument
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

        // 包 static 哈希损坏 → 定位器拒绝包，回退到官方包 duties 物理目录（不再有旧 Duties/Timelines 根）。
        ContentPackTestFixtures.WritePack(temp, Path.Combine("Packs", "_official"), "_official", "official", null,
        [
            ContentPackTestFixtures.StaticEntry("duties/manifest", "duties", "manifest.json", Sha256Zeros(), "manifest"),
            ContentPackTestFixtures.StaticEntry("duties/metadata", "duties", "metadata/duties.json", packMetadataSha, "metadata"),
        ]);
        using (var invalidPackHost = new EncounterHost(new Configuration(), pathLayout: layout))
        {
            invalidPackHost.EnsureCatalogLoaded();
            Assert.Equal(1, invalidPackHost.LoadedDutyCount);
        }
    }

    // 15. CombatReplay ResolveDutiesDirectory：显式包目录/Packs 根/包内 duties 目录解析为 <pack>/duties；非包目录原样返回
    [Fact]
    public void CombatReplayDutiesDirectoryResolvesPackDirectoriesToDeclaredDutiesRoot()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("replaypack");
        var root = temp.Path;
        var packDir = Path.Combine(root, "Packs", "_official");
        var duties = Path.Combine(packDir, "duties");
        Directory.CreateDirectory(duties);
        var manifestSha = ContentPackTestFixtures.WriteFile(duties, "manifest.json", JsonSerializer.Serialize(new DutyManifest
        {
            DutiesFile = "metadata/duties.json",
            Entries = [new DutyManifestEntry { DutyKey = "m2s", TerritoryId = 1228u, ContentFinderConditionId = 2u }],
        }));
        var metadataSha = ContentPackTestFixtures.WriteFile(duties, "metadata/duties.json", JsonSerializer.Serialize(new DutiesMetadataDocument
        {
            Duties = [new DutyMetadataEntry { DutyKey = "m2s", TerritoryId = 1228u, ContentFinderConditionId = 2u, Name = "M2S" }],
        }));
        ContentPackTestFixtures.WritePack(temp, Path.Combine("Packs", "_official"), "_official", "official", null,
        [
            ContentPackTestFixtures.StaticEntry("duties/manifest", "duties", "manifest.json", manifestSha, "manifest"),
            ContentPackTestFixtures.StaticEntry("duties/metadata", "duties", "metadata/duties.json", metadataSha, "metadata"),
        ]);

        Assert.Equal(duties, ReplayActionGeometryFactory.ResolveDutiesDirectory(packDir));
        Assert.Equal(duties, ReplayActionGeometryFactory.ResolveDutiesDirectory(root));
        Assert.Equal(duties, ReplayActionGeometryFactory.ResolveDutiesDirectory(duties));

        using var looseTemp = new ContentPackTestFixtures.TempDirectory("replayloose");
        var looseDuties = Path.Combine(looseTemp.Path, "loose", "duties");
        Directory.CreateDirectory(looseDuties);
        Assert.Equal(Path.GetFullPath(looseDuties), ReplayActionGeometryFactory.ResolveDutiesDirectory(looseDuties));

        var repoRoot = RepoRoot();
        Assert.Equal(
            Path.Combine(repoRoot, "data", "packs", "_official", "duties"),
            ReplayActionGeometryFactory.ResolveDutiesDirectory(Path.Combine(repoRoot, "data", "packs", "_official")));
    }

    // 16. bundle 路径安全：越界、未知别名、overworld（bundle/duties/overworld 与 fate_ 键）仍拒绝
    [Fact]
    public void BundleRootValidatorRejectsTraversalUnknownAliasAndOverworldPaths()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("bundlebad");
        var roots = ContentPackTestFixtures.CreateRoots(temp);
        var packDir = roots.BundleRoot;
        ContentPackTestFixtures.WriteFile(roots.DutiesRoot, "overworld/overworld.json", "{\"entries\":[{\"entryKey\":\"fate_test\"}]}\n");

        var manifestSha = ContentPackTestFixtures.WriteFile(packDir, "duties/manifest.json", "{}");
        var overworldSha = ContentPackTestFixtures.WriteFile(packDir, "duties/overworld/overworld.json", "{}");
        var entries = new List<JsonObject>
        {
            ContentPackTestFixtures.StaticEntry("duties/traversal", "bundle", "../outside.json", manifestSha),
            ContentPackTestFixtures.StaticEntry("duties/overworld", "bundle", "duties/overworld/overworld.json", overworldSha),
            ContentPackTestFixtures.Entry("fate_test", ContentPackRoles.Static, "fate_test", "bundle", "duties/manifest.json", manifestSha, e => e["tableId"] = "duties/manifest"),
            ContentPackTestFixtures.StaticEntry("duties/unknown", "bogus", "duties/manifest.json", manifestSha),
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
        var shaA = ContentPackTestFixtures.WriteFile(packA, "duties/manifest.json", "{\"pack\":\"alpha\"}\n");
        var shaB = ContentPackTestFixtures.WriteFile(packB, "duties/manifest.json", "{\"pack\":\"beta\"}\n");
        ContentPackTestFixtures.WritePackFile(packA, ContentPackTestFixtures.PackDocument("alpha", "managed", "alpha",
        [
            ContentPackTestFixtures.StaticEntry("duties/manifest", "bundle", "duties/manifest.json", shaA, "manifest"),
        ]));
        ContentPackTestFixtures.WritePackFile(packB, ContentPackTestFixtures.PackDocument("beta", "managed", "beta",
        [
            ContentPackTestFixtures.StaticEntry("duties/manifest", "bundle", "duties/manifest.json", shaB, "manifest"),
        ]));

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
        Assert.Equal(Path.Combine(packA, "duties", "manifest.json"), all.Single(r => r.SourceId == "alpha").AbsolutePath);
        Assert.Equal(Path.Combine(packB, "duties", "manifest.json"), all.Single(r => r.SourceId == "beta").AbsolutePath);
        Assert.True(resolver.TryResolve("@global", ContentPackRoles.Static, "duties/manifest", "alpha", out var alphaOnly));
        Assert.Equal(Path.Combine(packA, "duties", "manifest.json"), alphaOnly.AbsolutePath);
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
        var shaA = ContentPackTestFixtures.WriteFile(packDir, "duties/strategies/a.strategies.json", stratAContent);
        var shaB = ContentPackTestFixtures.WriteFile(packDir, "duties/strategies/b.strategies.json", stratBContent);

        var entryA = ContentPackTestFixtures.Entry("demoa", ContentPackRoles.Strategy, "default", "bundle", "duties/strategies/a.strategies.json", shaA, e => e["strategyId"] = "default");
        var entryB = ContentPackTestFixtures.Entry("demob", ContentPackRoles.Strategy, "alt", "bundle", "duties/strategies/b.strategies.json", shaB, e => e["strategyId"] = "alt");
        ContentPackTestFixtures.WritePackFile(packDir, ContentPackTestFixtures.PackDocument("idxonly", "managed", "idxonly", [entryA, entryB]));

        // 1) 删除 demoA：Full 整包拒绝；IndexOnly 加载成功但 TryResolve(demoA) 返回 FILE_NOT_FOUND，demoB 正常命中。
        var pathA = Path.Combine(packDir, "duties", "strategies", "a.strategies.json");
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
        ContentPackTestFixtures.WriteFile(packDir, "duties/strategies/a.strategies.json", "{\"tampered\":true}\n");
        var fullTampered = ContentPackResolver.Load([new ContentPackSource(packDir)], ContentPackValidationMode.Full);
        Assert.True(fullTampered.IsEmpty);
        Assert.Contains(fullTampered.LoadIssues, i => i.Code == "HASH_MISMATCH" && i.DutyKey == "demoa");

        var indexOnlyTampered = ContentPackResolver.Load([new ContentPackSource(packDir)], ContentPackValidationMode.IndexOnly);
        Assert.Empty(indexOnlyTampered.LoadIssues);
        Assert.False(indexOnlyTampered.TryResolve("demoa", ContentPackRoles.Strategy, "default", out var tamperedA));
        Assert.Equal("pack-entry-invalid:HASH_MISMATCH", tamperedA.Reason);

        // 3) 恢复 demoA：无需重新加载，TryResolve(demoA) 立即成功。
        ContentPackTestFixtures.WriteFile(packDir, "duties/strategies/a.strategies.json", stratAContent);
        Assert.True(indexOnlyTampered.TryResolve("demoa", ContentPackRoles.Strategy, "default", out var restoredA));
        Assert.Equal(ContentPackResolutionKind.Pack, restoredA.Kind);

        // 4) 词法越界与编译组聚合哈希错误仍须在 IndexOnly 加载期整包拒绝。
        var badTraversal = ContentPackTestFixtures.StaticEntry("duties/escape", "bundle", "duties/../escape.json", Sha256Zeros());
        var badGroup = ContentPackTestFixtures.Entry(
            "badgroup",
            ContentPackRoles.EncounterScript,
            "main",
            "bundle",
            "duties/scripts/badgroup",
            Sha256Zeros(),
            e =>
            {
                e["scriptDirectory"] = "duties/scripts/badgroup";
                e["files"] = new System.Text.Json.Nodes.JsonArray
                {
                    new System.Text.Json.Nodes.JsonObject
                    {
                        ["path"] = "duties/scripts/badgroup/Bad.cs",
                        ["sha256"] = shaA,
                    },
                };
            });
        ContentPackTestFixtures.WritePackFile(packDir, ContentPackTestFixtures.PackDocument("badidx", "managed", "badidx", [badTraversal, badGroup]));
        var badIndex = ContentPackResolver.Load([new ContentPackSource(packDir)], ContentPackValidationMode.IndexOnly);
        Assert.True(badIndex.IsEmpty);
        Assert.Contains(badIndex.LoadIssues, i => i.EntryIndex == 0 && i.Code is "PATH_INVALID" or "PATH_TRAVERSAL");
        Assert.Contains(badIndex.LoadIssues, i => i.EntryIndex == 1 && i.Code == "GROUP_HASH_MISMATCH");
    }

    // 19. 官方包按需分片惰性加载 + O(1) 索引查询：启动 0 分片加载，切入目标 territoryId 仅加载对应分片。
    [Fact]
    public void IndexedQueriesMatchOfficialPackByRoleTerritoryAndRelativePath()
    {
        var packDir = Path.Combine(RepoRoot(), "data", "packs", "_official");
        ContentPackLocator.InvalidateCache();
        Assert.True(ContentPackLocator.TryCreate(packDir, out var resolver));
        Assert.Equal(ContentPackValidationMode.IndexOnly, resolver.ValidationMode);
        Assert.Equal(14, resolver.DeclaredShardCount);
        Assert.Equal(0, resolver.LoadedShardCount);

        // 根条目查询与非高难地图查询均不应触发任何分片读盘。
        var uwuEnc = Assert.Single(resolver.GetEncounterAxes(777u));
        Assert.Equal("uwu", uwuEnc.DutyKey);
        Assert.Equal(13, resolver.GetEncounterAxes(0u).Count);
        Assert.Equal(76, resolver.GetEntriesByRole(ContentPackRoles.Flow).Count);
        Assert.Equal(3, resolver.GetEntriesByDutyAndRole("m10s", ContentPackRoles.Strategy).Count);
        Assert.Empty(resolver.GetEntriesByDutyAndRole("nonexistent_duty", ContentPackRoles.Strategy));
        Assert.True(resolver.TryResolve("@global", ContentPackRoles.Static, "duties/manifest", out _));
        Assert.Empty(resolver.GetJobAxes("ai.bard", 129u));
        Assert.Equal(0, resolver.LoadedShardCount);

        // 切入绝神兵 (777)：仅加载 uwu 单个分片。
        var uwuBard = Assert.Single(resolver.GetJobAxes("ai.bard", 777u));
        Assert.Equal("uwu", uwuBard.DutyKey);
        Assert.Equal(1, resolver.LoadedShardCount);

        // 同副本职业脚本命中已加载索引，不额外加载分片。
        Assert.True(resolver.TryResolveJobScriptByRelativePath("jobs/ultimate/ai.bard/scripts/uwu/P3_Titan.cs", out var script));
        Assert.Equal(ContentPackResolutionKind.Pack, script.Kind);
        Assert.Equal(Path.Combine(packDir, "timeline", "jobs", "ultimate", "ai.bard", "scripts", "uwu", "P3_Titan.cs"), script.AbsolutePath);
        Assert.Equal(1, resolver.LoadedShardCount);

        // dsr 别名查询仅额外加载 dsw2 分片。
        Assert.True(resolver.TryResolveJobAxis("dsr", "ai.sam", out var dsrSam));
        Assert.Equal("dsw2", dsrSam.DutyKey);
        Assert.Equal(2, resolver.LoadedShardCount);

        // encounterScript 查询仅额外加载 duties/encounter-scripts 分片。
        Assert.True(resolver.TryResolve("m10s", ContentPackRoles.EncounterScript, "main", out var m10sScript));
        Assert.Equal(ContentPackResolutionKind.Pack, m10sScript.Kind);
        Assert.Equal(3, resolver.LoadedShardCount);

        // 全量枚举职业轴（territoryId=0）加载全部 13 个时间轴分片（合计 14/14）。
        Assert.Equal(13, resolver.GetJobAxes("ai.bard", 0u).Count);
        Assert.Equal(14, resolver.LoadedShardCount);
    }

    // 20. 分片包惰性加载、篡改拒绝、自动恢复、Full 原子拒绝与作用域/路径校验。
    [Fact]
    public void ShardedPackLazyLoadingTamperRejectionAndScopeValidation()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("sharded");
        var roots = ContentPackTestFixtures.CreateRoots(temp);
        var packDir = roots.BundleRoot;

        var alphaEncSha = ContentPackTestFixtures.WriteFile(packDir, "timeline/encounters/savage/alpha.encounter.json", "{\"id\":\"alpha\"}");
        var betaEncSha = ContentPackTestFixtures.WriteFile(packDir, "timeline/encounters/savage/beta.encounter.json", "{\"id\":\"beta\"}");
        var alphaJobSha = ContentPackTestFixtures.WriteFile(packDir, "timeline/jobs/savage/ai.sam/alpha.job.json", "{\"id\":\"alpha-sam\"}");
        var betaJobSha = ContentPackTestFixtures.WriteFile(packDir, "timeline/jobs/savage/ai.sam/beta.job.json", "{\"id\":\"beta-sam\"}");
        var alphaScriptSha = ContentPackTestFixtures.WriteFile(packDir, "timeline/jobs/savage/ai.sam/scripts/alpha/P1.cs", "// alpha");
        var betaScriptSha = ContentPackTestFixtures.WriteFile(packDir, "timeline/jobs/savage/ai.sam/scripts/beta/P1.cs", "// beta");
        var encScriptSha = ContentPackTestFixtures.WriteFile(packDir, "duties/scripts/alpha/AlphaEncounterScript.cs", "// enc");
        var encGroupSha = ContentPackPathPolicy.ComputeScriptGroupHash([new ContentPackFile("duties/scripts/alpha/AlphaEncounterScript.cs", encScriptSha)]);
        const string encHash = "0123456789abcdef";

        var rootEntries = new[]
        {
            ContentPackTestFixtures.Entry("alpha", ContentPackRoles.EncounterAxis, "alpha", "bundle", "timeline/encounters/savage/alpha.encounter.json", alphaEncSha, e =>
            {
                e["encounterId"] = "alpha";
                e["territoryId"] = 1001;
                e["cfcId"] = 2001;
                e["phaseIds"] = new JsonArray("p1");
            }),
            ContentPackTestFixtures.Entry("beta", ContentPackRoles.EncounterAxis, "beta", "bundle", "timeline/encounters/savage/beta.encounter.json", betaEncSha, e =>
            {
                e["encounterId"] = "beta";
                e["territoryId"] = 1002;
                e["cfcId"] = 2002;
                e["phaseIds"] = new JsonArray("p1");
            }),
        };

        JsonObject WriteShard(string id, string path, IEnumerable<JsonObject> entries, uint[] territories, string[] dutyKeys, string[] encounterIds, string[] acrIds, string[] roles)
        {
            var entryArr = new JsonArray();
            foreach (var item in entries)
                entryArr.Add(item);
            var shardDoc = new JsonObject
            {
                ["schema"] = ContentPackValidator.ExpectedShardSchema,
                ["schemaVersion"] = ContentPackValidator.ExpectedShardSchemaVersion,
                ["packId"] = "sharded",
                ["sourceId"] = "sharded",
                ["shardId"] = id,
                ["entries"] = entryArr,
            };
            var shardJson = shardDoc.ToJsonString(new JsonSerializerOptions { WriteIndented = true }).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
            var shardSha = ContentPackTestFixtures.WriteFile(packDir, path, shardJson);
            var desc = new JsonObject
            {
                ["id"] = id,
                ["path"] = path,
                ["sha256"] = shardSha,
                ["entryCount"] = entryArr.Count,
                ["roles"] = new JsonArray(roles.Select(r => (JsonNode)r).ToArray()),
            };
            if (dutyKeys.Length > 0) desc["dutyKeys"] = new JsonArray(dutyKeys.Select(d => (JsonNode)d).ToArray());
            if (territories.Length > 0) desc["territoryIds"] = new JsonArray(territories.Select(t => (JsonNode)t).ToArray());
            if (encounterIds.Length > 0) desc["encounterIds"] = new JsonArray(encounterIds.Select(e => (JsonNode)e).ToArray());
            if (acrIds.Length > 0) desc["acrIds"] = new JsonArray(acrIds.Select(a => (JsonNode)a).ToArray());
            return desc;
        }

        var alphaShard = WriteShard(
            "timeline/alpha",
            "shards/timeline/alpha.shard.json",
            [
                ContentPackTestFixtures.Entry("alpha", ContentPackRoles.JobAxis, "ai.sam", "bundle", "timeline/jobs/savage/ai.sam/alpha.job.json", alphaJobSha, e =>
                {
                    e["encounterId"] = "alpha";
                    e["acrId"] = "ai.sam";
                    e["territoryId"] = 1001;
                    e["encounterHash"] = encHash;
                    e["scripts"] = new JsonArray("timeline/jobs/savage/ai.sam/scripts/alpha/P1.cs");
                }),
                ContentPackTestFixtures.Entry("alpha", ContentPackRoles.JobScript, "ai.sam/P1", "bundle", "timeline/jobs/savage/ai.sam/scripts/alpha/P1.cs", alphaScriptSha, e =>
                {
                    e["encounterId"] = "alpha";
                    e["acrId"] = "ai.sam";
                    e["phaseIds"] = new JsonArray("p1");
                }),
            ],
            [1001u], ["alpha"], ["alpha"], ["ai.sam"], [ContentPackRoles.JobAxis, ContentPackRoles.JobScript]);

        var betaShard = WriteShard(
            "timeline/beta",
            "shards/timeline/beta.shard.json",
            [
                ContentPackTestFixtures.Entry("beta", ContentPackRoles.JobAxis, "ai.sam", "bundle", "timeline/jobs/savage/ai.sam/beta.job.json", betaJobSha, e =>
                {
                    e["encounterId"] = "beta";
                    e["acrId"] = "ai.sam";
                    e["territoryId"] = 1002;
                    e["encounterHash"] = encHash;
                    e["scripts"] = new JsonArray("timeline/jobs/savage/ai.sam/scripts/beta/P1.cs");
                }),
                ContentPackTestFixtures.Entry("beta", ContentPackRoles.JobScript, "ai.sam/P1", "bundle", "timeline/jobs/savage/ai.sam/scripts/beta/P1.cs", betaScriptSha, e =>
                {
                    e["encounterId"] = "beta";
                    e["acrId"] = "ai.sam";
                    e["phaseIds"] = new JsonArray("p1");
                }),
            ],
            [1002u], ["beta"], ["beta"], ["ai.sam"], [ContentPackRoles.JobAxis, ContentPackRoles.JobScript]);

        var encShard = WriteShard(
            "duties/encounter-scripts",
            "shards/duties/encounter-scripts.shard.json",
            [
                ContentPackTestFixtures.Entry("alpha", ContentPackRoles.EncounterScript, "main", "bundle", "duties/scripts/alpha", encGroupSha, e =>
                {
                    e["scriptDirectory"] = "duties/scripts/alpha";
                    e["files"] = new JsonArray
                    {
                        new JsonObject
                        {
                            ["path"] = "duties/scripts/alpha/AlphaEncounterScript.cs",
                            ["sha256"] = encScriptSha,
                        },
                    };
                }),
            ],
            [], [], [], [], [ContentPackRoles.EncounterScript]);

        var packDoc = ContentPackTestFixtures.PackDocument("sharded", "managed", "sharded", rootEntries);
        packDoc["shards"] = new JsonArray(alphaShard, betaShard, encShard);
        ContentPackTestFixtures.WritePackFile(packDir, packDoc);

        // 1) IndexOnly 启动加载 0 分片；查 territoryId=1001 仅加载 alpha。
        var resolver = ContentPackResolver.Load([new ContentPackSource(packDir)], ContentPackValidationMode.IndexOnly);
        Assert.Empty(resolver.LoadIssues);
        Assert.Equal(3, resolver.DeclaredShardCount);
        Assert.Equal(0, resolver.LoadedShardCount);
        Assert.Single(resolver.GetJobAxes("ai.sam", 1001u));
        Assert.Equal(1, resolver.LoadedShardCount);

        // 2) 篡改 beta 分片：IndexOnly 下 alpha 仍正常，beta 查询失败且不标记已加载；Full 下整包原子拒绝。
        var betaShardFull = Path.Combine(packDir, "shards", "timeline", "beta.shard.json");
        var betaOriginal = File.ReadAllText(betaShardFull);
        File.WriteAllText(betaShardFull, "{\"tampered\":true}\n");
        Assert.Empty(resolver.GetJobAxes("ai.sam", 1002u));
        Assert.Equal(1, resolver.LoadedShardCount);
        Assert.Single(resolver.GetJobAxes("ai.sam", 1001u));

        var fullTampered = ContentPackResolver.Load([new ContentPackSource(packDir)], ContentPackValidationMode.Full);
        Assert.True(fullTampered.IsEmpty);
        Assert.Contains(fullTampered.LoadIssues, i => i.Code == "SHARD_HASH_MISMATCH" && i.ShardId == "timeline/beta");

        // 3) 恢复 beta 分片（未改 pack.json）：立即恢复成功。
        File.WriteAllText(betaShardFull, betaOriginal);
        Assert.Single(resolver.GetJobAxes("ai.sam", 1002u));
        Assert.Equal(2, resolver.LoadedShardCount);
        Assert.True(resolver.TryResolve("alpha", ContentPackRoles.EncounterScript, "main", out _));
        Assert.Equal(3, resolver.LoadedShardCount);

        // 4) 词法越界与重复分片 id 在 IndexOnly 加载期即拒绝。
        var badDoc = ContentPackTestFixtures.PackDocument("badshard", "managed", "badshard", rootEntries.Select(e => (JsonObject)e.DeepClone()));
        badDoc["shards"] = new JsonArray(
            new JsonObject
            {
                ["id"] = "dup",
                ["path"] = "shards/../escape.shard.json",
                ["sha256"] = Sha256Zeros(),
                ["entryCount"] = 0,
                ["roles"] = new JsonArray(ContentPackRoles.JobAxis),
            },
            new JsonObject
            {
                ["id"] = "dup",
                ["path"] = "shards/timeline/alpha.shard.json",
                ["sha256"] = Sha256Zeros(),
                ["entryCount"] = 0,
                ["roles"] = new JsonArray(ContentPackRoles.JobAxis),
            });
        ContentPackTestFixtures.WritePackFile(packDir, badDoc);
        var badRes = ContentPackResolver.Load([new ContentPackSource(packDir)], ContentPackValidationMode.IndexOnly);
        Assert.Contains(badRes.LoadIssues, i => i.Code is "PATH_TRAVERSAL" or "PATH_INVALID");
        Assert.Contains(badRes.LoadIssues, i => i.Code == "SHARD_DUPLICATE");

        // 5) SHARD_SCOPE_MISMATCH：分片内条目 dutyKey/role 超出描述符声明时拒绝。
        var wrongScopeShard = WriteShard(
            "timeline/wrong",
            "shards/timeline/wrong.shard.json",
            [
                ContentPackTestFixtures.Entry("beta", ContentPackRoles.JobAxis, "ai.sam", "bundle", "timeline/jobs/savage/ai.sam/beta.job.json", betaJobSha, e =>
                {
                    e["encounterId"] = "beta";
                    e["acrId"] = "ai.sam";
                    e["territoryId"] = 1002;
                    e["encounterHash"] = encHash;
                    e["scripts"] = new JsonArray("timeline/jobs/savage/ai.sam/scripts/beta/P1.cs");
                }),
            ],
            [1001u], ["alpha"], ["alpha"], ["ai.sam"], [ContentPackRoles.JobAxis]);
        var wrongScopeDoc = ContentPackTestFixtures.PackDocument("wrongscope", "managed", "wrongscope", rootEntries.Select(e => (JsonObject)e.DeepClone()));
        wrongScopeDoc["shards"] = new JsonArray(wrongScopeShard);
        ContentPackTestFixtures.WritePackFile(packDir, wrongScopeDoc);
        var wrongScopeFull = ContentPackResolver.Load([new ContentPackSource(packDir)], ContentPackValidationMode.Full);
        Assert.Contains(wrongScopeFull.LoadIssues, i => i.Code == "SHARD_SCOPE_MISMATCH");
    }
}
