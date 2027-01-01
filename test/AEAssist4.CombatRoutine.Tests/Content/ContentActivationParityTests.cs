using System.Diagnostics;
using System.Text.Json.Nodes;
using AEAssist4.CombatReplay.Waymarks;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Content;

/// <summary>
/// S0a 全量资产对账与激活等价验收（真实仓库数据 + 公开入口，不使用私有反射）：
/// 1) data/duties 与 _baseline 的身份/别名/脚本/计划/工具逐项对账；
/// 2) 野外 194 条：DataId 可解析到登记项，但常规切换入口 EvaluateFrame 只按 Territory 查找，
///    entryKey 与主清单匹配 0/194，默认 3 步查找回调同样失败 → 记录 inactive/unresolved、留旧根；
/// 3) 已知副本 M10S：经常规切换入口完成 脚本预热激活 → 代表事件产生可观测 Donut 危险 → 离场释放。
/// </summary>
public sealed class ContentActivationParityTests
{
    private const uint M10sTerritoryId = 1323u;
    private const uint Dsw2TerritoryId = 968u;
    private const uint Dsw2CfcId = 788u;
    private const uint OverworldArchaeotaniaDataId = 10157u;

    private static readonly string[] ExpectedAcrIds =
    [
        "ai.ast", "ai.bard", "ai.blm", "ai.dnc", "ai.drg", "ai.drk", "ai.gnb", "ai.mch", "ai.mnk", "ai.nin", "ai.pct",
        "ai.pld", "ai.rdm", "ai.rpr", "ai.sam", "ai.sch", "ai.sge", "ai.smn", "ai.vpr", "ai.war", "ai.whm",
    ];

    private static JsonNode Json(string relativePath) =>
        ContentAuditFixtures.ReadJson(ContentAuditFixtures.RepoPath(relativePath.Split('/')));

    private static string Text(string relativePath) =>
        File.ReadAllText(ContentAuditFixtures.RepoPath(relativePath.Split('/')));

    private static JsonNode[] Items(JsonNode? parent, string property) =>
        parent![property]!.AsArray().Select(n => n!).ToArray();

    private static JsonNode[] OptionalItems(JsonNode? parent, string property) =>
        parent?[property] is JsonArray array ? array.Select(n => n!).ToArray() : [];

    private static string Str(JsonNode? parent, string property) =>
        parent![property]!.GetValue<string>();

    private static int Int(JsonNode? parent, string property) =>
        parent![property]!.GetValue<int>();

    private static string[] Sources(JsonNode axis)
    {
        var list = new List<string>();
        foreach (var evidence in Items(axis, "evidence"))
        {
            if (evidence["sources"] is not JsonArray sources)
                continue;

            foreach (var source in sources)
            {
                if (source is not null)
                    list.Add(source.GetValue<string>());
            }
        }

        return list.ToArray();
    }

    private static string[] Categories(JsonNode metadata)
    {
        var list = new List<string>();
        foreach (var duty in Items(metadata, "duties"))
        {
            var node = duty["bmrCategory"];
            list.Add(node is null ? string.Empty : node.GetValue<string>());
        }

        return list.ToArray();
    }

    // 1. 主清单 / 元数据 / 机制脚本组 / 流程（Pack v2 物理布局）
    [Fact]
    public void ManifestMetadataScriptGroupsAndFlowsReconcileOneToOne()
    {
        var entries = Items(Json("data/packs/_official/global/duties/manifest.json"), "entries");
        var metadata = Json("data/packs/_official/global/duties/metadata.json");
        var duties = Items(metadata, "duties");
        Assert.Equal(430, entries.Length);
        Assert.Equal(430, duties.Length);

        var manifestKeys = entries.Select(e => Str(e, "dutyKey")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var metadataKeys = duties.Select(d => Str(d, "dutyKey")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Equal(430, manifestKeys.Count);
        Assert.All(manifestKeys, key => Assert.Contains(key, metadataKeys));
        Assert.All(metadataKeys, key => Assert.Contains(key, manifestKeys));

        // 清单内 Territory / CFC 唯一且非 0。
        var territories = entries.Select(e => Int(e, "territoryId")).ToArray();
        var cfcs = entries.Select(e => Int(e, "contentFinderConditionId")).ToArray();
        Assert.Equal(430, territories.Length);
        Assert.DoesNotContain(territories, t => t == 0);
        Assert.DoesNotContain(cfcs, c => c == 0);
        Assert.Equal(430, territories.Distinct().Count());
        Assert.Equal(430, cfcs.Distinct().Count());

        // 428 条 hasCustomScript=true ↔ 428 个 duties/<dutyKey>/scripts/ 目录；2 条深宫末层无脚本。
        var scriptKeys = entries
            .Where(e => e["hasCustomScript"]!.GetValue<bool>())
            .Select(e => Str(e, "dutyKey"))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Equal(428, scriptKeys.Count);
        var noScriptKeys = entries
            .Where(e => !e["hasCustomScript"]!.GetValue<bool>())
            .Select(e => Str(e, "dutyKey"))
            .OrderBy(k => k, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(["deepdungeon_607", "deepdungeon_785"], noScriptKeys);

        var dutyDirs = ContentAuditFixtures.Directories("data/packs/_official/duties");
        var scriptDirs = dutyDirs
            .Where(d => Directory.Exists(Path.Combine(d, "scripts")))
            .Select(d => Path.GetFileName(d)!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Equal(428, scriptDirs.Count);
        Assert.All(scriptKeys, key => Assert.Contains(key, scriptDirs));
        Assert.All(scriptDirs, dir => Assert.Contains(dir, scriptKeys));

        var scriptFiles = dutyDirs
            .SelectMany(d => Directory.Exists(Path.Combine(d, "scripts"))
                ? Directory.GetFiles(Path.Combine(d, "scripts"), "*.cs", SearchOption.AllDirectories)
                : Array.Empty<string>())
            .ToArray();
        Assert.Equal(449, scriptFiles.Length);
        var multiFileDirs = dutyDirs
            .Where(d => Directory.Exists(Path.Combine(d, "scripts")))
            .Select(d => (Name: Path.GetFileName(d)!, Count: Directory.GetFiles(Path.Combine(d, "scripts"), "*.cs", SearchOption.AllDirectories).Length))
            .Where(x => x.Count > 1)
            .ToDictionary(x => x.Name, x => x.Count);
        Assert.Equal(5, multiFileDirs.Count);
        Assert.Equal(7, multiFileDirs["ba1art"]);
        Assert.Equal(5, multiFileDirs["cll1brionac4thlegionhelldiver"]);
        Assert.Equal(5, multiFileDirs["criticalengagement"]);
        Assert.Equal(4, multiFileDirs["criticalengagement_1252"]);
        Assert.Equal(5, multiFileDirs["criticalengagement_1346"]);

        // 76 份流程 duties/<dutyKey>/flow.json 按 territoryId 命中 manifest 且目录名与内部 dutyKey 一致。
        var flowFiles = ContentAuditFixtures.Files("data/packs/_official/duties", "flow.json", recursive: true);
        Assert.Equal(76, flowFiles.Length);
        var dutyByTerritory = entries.ToDictionary(e => Int(e, "territoryId"), e => Str(e, "dutyKey"));
        var scriptNodeTotal = 0;
        var referencedScriptKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var flowPath in flowFiles)
        {
            var flow = ContentAuditFixtures.ReadJson(flowPath);
            var territory = Int(flow, "territoryId");
            Assert.True(dutyByTerritory.TryGetValue(territory, out var expectedDuty), $"流程 territoryId={territory} 未命中主清单：{flowPath}");
            Assert.Equal(expectedDuty, Str(flow, "dutyKey"));
            Assert.Equal(expectedDuty, Path.GetFileName(Path.GetDirectoryName(flowPath)!));
            foreach (var node in Items(flow, "nodes"))
            {
                var scriptKey = node["scriptKey"];
                if (scriptKey is null)
                    continue;

                scriptNodeTotal++;
                referencedScriptKeys.Add(scriptKey.GetValue<string>());
                var step = node["scriptStep"];
                Assert.NotNull(step);
                Assert.False(string.IsNullOrWhiteSpace(step!.GetValue<string>()));
            }
        }

        Assert.Equal(5, scriptNodeTotal);
        Assert.Equal(
            ["1036_sastasha", "1062_snowcloak"],
            referencedScriptKeys.OrderBy(k => k, StringComparer.Ordinal).ToArray());

        // 2 份 flow-script.cs 落在 d01sastasha 与 d26snowcloak 目录下。
        var flowScriptDuties = ContentAuditFixtures.Files("data/packs/_official/duties", "flow-script.cs", recursive: true)
            .Select(p => Path.GetFileName(Path.GetDirectoryName(p)!))
            .OrderBy(k => k, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(["d01sastasha", "d26snowcloak"], flowScriptDuties);

        // 1062 硬样本：16 节点 / 3 个 Script 节点 / scriptKey=1062_snowcloak / 三个步骤。
        var flow1062 = Json("data/packs/_official/duties/d26snowcloak/flow.json");
        Assert.Equal(16, Items(flow1062, "nodes").Length);
        var scriptNodes1062 = Items(flow1062, "nodes")
            .Where(n => n["scriptKey"] is not null)
            .Select(n => (Key: Str(n, "scriptKey"), Step: Str(n, "scriptStep")))
            .ToArray();
        Assert.Equal(3, scriptNodes1062.Length);
        Assert.All(scriptNodes1062, n => Assert.Equal("1062_snowcloak", n.Key));
        Assert.Equal(
            ["gauntlet_room", "key1_and_door", "key2_and_door"],
            scriptNodes1062.Select(n => n.Step).OrderBy(s => s, StringComparer.Ordinal).ToArray());

        // 深宫/任务战静态表存在且非空（Pack v2 global/ 下）。
        Assert.Equal(3, ContentAuditFixtures.Files("data/packs/_official/global/deepdungeon", "*.json").Length);
        Assert.Equal(2, ContentAuditFixtures.Files("data/packs/_official/global/quest-battles", "*.json").Length);
    }

    // 2. Pack v2 规范化：13 份副本轴全部与 manifest dutyKey 1:1 统一（原 dsr 统一为 dsw2，Territory 968 / CFC 788）
    [Fact]
    public void AliasDsrMapsToDsw2ByTerritoryAndCfcWithoutConflict()
    {
        var entries = Items(Json("data/packs/_official/global/duties/manifest.json"), "entries");
        var duties = Items(Json("data/packs/_official/global/duties/metadata.json"), "duties");
        var encounterFiles = ContentAuditFixtures.Files("data/packs/_official/duties", "encounter.json", recursive: true);
        Assert.Equal(13, encounterFiles.Length);

        var resolved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var usedTerritories = new HashSet<int>();
        var usedCfcs = new HashSet<int>();

        foreach (var path in encounterFiles)
        {
            var encounter = ContentAuditFixtures.ReadJson(path);
            var encounterId = Str(encounter, "id");
            var territoryId = Int(encounter, "territoryId");
            var contentId = Int(encounter, "contentId");
            var byTerritory = entries.Where(e => Int(e, "territoryId") == territoryId).ToArray();
            var byCfc = entries.Where(e => Int(e, "contentFinderConditionId") == contentId).ToArray();
            Assert.Single(byTerritory);
            Assert.Single(byCfc);
            var dutyKey = Str(byTerritory[0], "dutyKey");
            Assert.Equal(dutyKey, Str(byCfc[0], "dutyKey"));
            Assert.Equal(dutyKey, encounterId);
            var dirDutyKey = Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(path)!)!);
            Assert.Equal(dutyKey, dirDutyKey);

            resolved[encounterId] = dutyKey;
            Assert.True(usedTerritories.Add(territoryId), $"副本轴 Territory {territoryId} 重复：{path}");
            Assert.True(usedCfcs.Add(contentId), $"副本轴 CFC {contentId} 重复：{path}");
        }

        Assert.Equal(13, resolved.Count);
        Assert.Equal(13, resolved.Values.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal("dsw2", resolved["dsw2"]);

        // 数值核对：dsw2 轴与 manifest dsw2 同指 Territory 968 / CFC 788；metadata 名称亦为 DSR。
        var dsw2Encounter = Json("data/packs/_official/duties/dsw2/timeline/encounter.json");
        Assert.Equal("dsw2", Str(dsw2Encounter, "id"));
        Assert.Equal((int)Dsw2TerritoryId, Int(dsw2Encounter, "territoryId"));
        Assert.Equal((int)Dsw2CfcId, Int(dsw2Encounter, "contentId"));

        var dsw2Manifest = entries.Single(e => Str(e, "dutyKey") == "dsw2");
        Assert.Equal((int)Dsw2TerritoryId, Int(dsw2Manifest, "territoryId"));
        Assert.Equal((int)Dsw2CfcId, Int(dsw2Manifest, "contentFinderConditionId"));
        Assert.Equal("duties/dsw2/strategies.json", Str(dsw2Manifest, "strategiesFile"));
        Assert.Equal("duties/dsw2/waymarks.json", Str(dsw2Manifest, "waymarksFile"));
        Assert.True(dsw2Manifest["hasCustomScript"]!.GetValue<bool>());

        var dsw2Meta = duties.Single(d => Str(d, "dutyKey") == "dsw2");
        Assert.Equal((int)Dsw2TerritoryId, Int(dsw2Meta, "territoryId"));
        Assert.Equal((int)Dsw2CfcId, Int(dsw2Meta, "contentFinderConditionId"));
        Assert.Contains("Dragonsong's Reprise", Str(dsw2Meta, "name"));

        var dsw2Waymarks = Json("data/packs/_official/duties/dsw2/waymarks.json");
        Assert.Equal("dsw2", Str(dsw2Waymarks, "dutyKey"));
        Assert.Equal((int)Dsw2CfcId, Int(dsw2Waymarks, "mapId"));
        var dsw2Strategies = Json("data/packs/_official/duties/dsw2/strategies.json");
        Assert.Equal("dsw2", Str(dsw2Strategies, "dutyKey"));
        Assert.False(Directory.Exists(ContentAuditFixtures.RepoPath("data", "packs", "_official", "duties", "dsr")));
    }

    // 3. 八类外 bmrCategory：保留原始值，实际 101（文档 92 的口径差异）
    [Fact]
    public void BmrCategoriesPreserveOriginalValuesAndActualCounts()
    {
        var metadata = Json("data/packs/_official/global/duties/metadata.json");
        var duties = Items(metadata, "duties");
        var canonicalEight = new[] { "Ultimate", "Savage", "Extreme", "Unreal", "Alliance", "Raid", "Dungeon", "Trial" };
        var values = Categories(metadata);
        Assert.Equal(430, values.Length);

        var canonical = values.Count(v => canonicalEight.Contains(v, StringComparer.Ordinal));
        var outside = values.Where(v => !canonicalEight.Contains(v, StringComparer.Ordinal)).ToArray();
        Assert.Equal(329, canonical);
        Assert.Equal(101, outside.Length);
        Assert.Equal(48, values.Count(v => v == "DeepDungeon"));
        Assert.Equal(9, values.Count(v => v == "TreasureHunt"));
        Assert.Equal(2, values.Count(string.IsNullOrEmpty));
        Assert.Equal(99, outside.Count(v => !string.IsNullOrEmpty(v)));
        Assert.Equal(42, outside.Count(v => !string.IsNullOrEmpty(v) && v != "DeepDungeon" && v != "TreasureHunt"));

        // 文档 92 = 101 - 9(TreasureHunt)；以当前 HEAD 实际 101 为准并保留原值。
        Assert.Equal(92, outside.Length - values.Count(v => v == "TreasureHunt"));

        var byKey = duties.ToDictionary(d => Str(d, "dutyKey"), StringComparer.OrdinalIgnoreCase);
        Assert.Equal("DeepDungeon", Str(byKey["deepdungeon_562"], "bmrCategory"));
        Assert.Equal("TreasureHunt", Str(byKey["vaultoneiron"], "bmrCategory"));
        Assert.Equal("Foray", Str(byKey["ba1art"], "bmrCategory"));
        Assert.Equal("Quest", Str(byKey["thewarringtriad"], "bmrCategory"));
        Assert.Equal("Criterion", Str(byKey["c01ass"], "bmrCategory"));
        Assert.Equal("CrucibleOfTheUnbroken", Str(byKey["crucible_board1"], "bmrCategory"));
        Assert.Equal("HallOfTheNovice", Str(byKey["novicetank04"], "bmrCategory"));
        Assert.Equal("VariantCriterion", Str(byKey["v20shishuchochin"], "bmrCategory"));
        Assert.Equal("MaskedCarnivale", Str(byKey["masked_carnivale"], "bmrCategory"));
        Assert.Equal("Quantum", Str(byKey["q1"], "bmrCategory"));
        Assert.Equal("Variant", Str(byKey["v031quaqua"], "bmrCategory"));
        Assert.Equal("Chaotic", Str(byKey["ch01"], "bmrCategory"));
        Assert.Equal("PVP", Str(byKey["hiddengorge"], "bmrCategory"));

        // 空分类的两条深宫末层记录保留缺省（不按父目录猜分类、不丢弃）。
        Assert.Null(byKey["deepdungeon_607"]["bmrCategory"]);
        Assert.Null(byKey["deepdungeon_785"]["bmrCategory"]);
    }

    // 4. 攻略/标点：Pack v2 仅保留 27 份活跃有效预设（24 份空脚手架已清理，Wave 1 新增 ex73/ex_mh，Wave 2 新增 m5s-m8s/ex71/ex72，Wave 3 新增 m1s-m4s/ex70a/ex70b），与 manifest 绑定 1:1 闭合
    [Fact]
    public void StrategyAndWaymarkPresetsStayUnmountedUnlessManifestBound()
    {
        var entries = Items(Json("data/packs/_official/global/duties/manifest.json"), "entries");
        var boundFromManifest = entries
            .Where(e => e["strategiesFile"] is not null)
            .Select(e => Str(e, "dutyKey"))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Equal(27, boundFromManifest.Count);
        var expectedBound = new[] { "dmad", "dsw2", "ex70a", "ex70b", "ex71", "ex72", "ex73", "ex74", "ex75", "ex_mh", "fru", "m10s", "m11s", "m12s", "m1s", "m2s", "m3s", "m4s", "m5s", "m6s", "m7s", "m8s", "m9s", "tea", "top", "ucob", "uwu" };
        Assert.Equal(
            expectedBound.OrderBy(k => k, StringComparer.Ordinal),
            boundFromManifest.OrderBy(k => k, StringComparer.Ordinal));

        var strategyFiles = ContentAuditFixtures.Files("data/packs/_official/duties", "strategies.json", recursive: true);
        var waymarkFiles = ContentAuditFixtures.Files("data/packs/_official/duties", "waymarks.json", recursive: true);
        Assert.Equal(27, strategyFiles.Length);
        Assert.Equal(27, waymarkFiles.Length);

        var strategyKeys = strategyFiles.Select(p => Path.GetFileName(Path.GetDirectoryName(p)!)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var waymarkKeys = waymarkFiles.Select(p => Path.GetFileName(Path.GetDirectoryName(p)!)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Equal(boundFromManifest.OrderBy(k => k, StringComparer.Ordinal), strategyKeys.OrderBy(k => k, StringComparer.Ordinal));
        Assert.Equal(boundFromManifest.OrderBy(k => k, StringComparer.Ordinal), waymarkKeys.OrderBy(k => k, StringComparer.Ordinal));

        foreach (var path in strategyFiles)
        {
            var key = Path.GetFileName(Path.GetDirectoryName(path)!);
            var doc = ContentAuditFixtures.ReadJson(path);
            Assert.Equal(key, Str(doc, "dutyKey"));
            var strategies = OptionalItems(doc, "strategies");
            Assert.NotEmpty(strategies);
            Assert.All(strategies, s => Assert.Equal(key, Str(s, "dutyKey")));
        }

        foreach (var path in waymarkFiles)
        {
            var key = Path.GetFileName(Path.GetDirectoryName(path)!);
            var doc = ContentAuditFixtures.ReadJson(path);
            Assert.Equal(key, Str(doc, "dutyKey"));
            var presets = OptionalItems(doc, "presets");
            Assert.NotEmpty(presets);
            Assert.NotNull(doc["mapId"]);
        }

        Assert.Equal((int)Dsw2CfcId, Int(Json("data/packs/_official/duties/dsw2/waymarks.json"), "mapId"));
        Assert.Equal(1071, Int(Json("data/packs/_official/duties/m10s/waymarks.json"), "mapId"));
        Assert.Equal(3, Items(Json("data/packs/_official/duties/m10s/strategies.json"), "strategies").Length);

        // 真实宿主目录：只装载 manifest 绑定项；未绑定副本不激活策略/标点。
        var catalog = new DutyDataCatalog();
        var report = catalog.LoadFromDirectory(ContentAuditFixtures.RepoPath("data", "packs", "_official"));
        Assert.True(report.IsSuccess, string.Join(Environment.NewLine, report.Errors));
        Assert.Equal(430, catalog.Count);

        Assert.True(catalog.TryGetByDutyKey("m10s", out var m10sBundle));
        m10sBundle.EnsureAssetsLoaded();
        Assert.True(m10sBundle.Strategies.HasStrategies);
        Assert.NotNull(m10sBundle.Waymarks);
        Assert.EndsWith("duties/m10s/strategies.json", m10sBundle.StrategiesPath!.Replace('\\', '/'));
        Assert.EndsWith("duties/m10s/waymarks.json", m10sBundle.WaymarksPath!.Replace('\\', '/'));

        Assert.True(catalog.TryGetByDutyKey("p12s1athena", out var sameKeyUnbound));
        sameKeyUnbound.EnsureAssetsLoaded();
        Assert.False(sameKeyUnbound.Strategies.HasStrategies);
        Assert.Null(sameKeyUnbound.Waymarks);

        Assert.True(catalog.TryGetByDutyKey("dsw2", out var dsw2Bundle));
        dsw2Bundle.EnsureAssetsLoaded();
        Assert.True(dsw2Bundle.Strategies.HasStrategies);
        Assert.NotNull(dsw2Bundle.Waymarks);

        Assert.False(catalog.TryGetByDutyKey("m05sdancinggreen", out _));

        // CombatReplay/Studio 工具侧：WaymarkLibrary 枚举全部 27 个活跃标点并兼容 dsr→dsw2 规范化。
        var library = new WaymarkLibrary(ContentAuditFixtures.RepoPath("data", "packs", "_official", "duties"));
        Assert.Equal(27, library.Index.Encounters.Count);
        var dsw2Index = Assert.Single(library.Index.Encounters, e => string.Equals(e.EncounterKey, "dsw2", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(Dsw2CfcId, dsw2Index.MapId);
        Assert.Contains("dsr", dsw2Index.Aliases);
        Assert.Equal("dsw2", library.CanonicalizeEncounterKey("dsr"));

        var dsrWaymarks = library.Resolve("dsr", "default");
        Assert.True(dsrWaymarks.HasWaymarks);
        Assert.Equal("built-in", dsrWaymarks.Source);

        var m10sWaymarks = library.Resolve("m10s", "default");
        Assert.True(m10sWaymarks.HasWaymarks);
        Assert.Equal(3, library.ListStrategies("m10s").Count);

        Assert.False(library.Resolve("m05sdancinggreen", "default").HasWaymarks);
        Assert.Empty(library.ListStrategies("m05sdancinggreen"));
    }

    // 5. 273 职业轴 / 1576 平铺脚本 / 1849 文件 / 1269 OnMechanic 与 hash/脚本引用
    [Fact]
    public void JobAxesAndScriptsReconcileOneToOneWithHashes()
    {
        var axisFiles = ContentAuditFixtures.Files("data/packs/_official/duties", "*.job.json", recursive: true);
        var scriptFiles = ContentAuditFixtures.Directories("data/packs/_official/duties")
            .Select(d => Path.Combine(d, "timeline", "jobs"))
            .Where(Directory.Exists)
            .SelectMany(d => Directory.GetFiles(d, "*.cs", SearchOption.AllDirectories))
            .ToArray();
        Assert.Equal(273, axisFiles.Length);
        Assert.Equal(1576, scriptFiles.Length);
        Assert.Equal(1849, axisFiles.Length + scriptFiles.Length);

        var byEncounter = new Dictionary<string, List<(string AcrId, string Hash, int Scripts)>>(StringComparer.OrdinalIgnoreCase);
        var referenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in axisFiles)
        {
            var rel = Path.GetRelativePath(ContentAuditFixtures.FindRepoRoot(), path).Replace('\\', '/');
            var axis = ContentAuditFixtures.ReadJson(path);
            var acrId = Path.GetFileName(Path.GetDirectoryName(path)!);
            var slug = Path.GetFileName(path).Replace(".job.json", "");
            var planSlug = string.Equals(slug, "dsw2", StringComparison.OrdinalIgnoreCase) ? "dsr" : slug;
            Assert.Equal(acrId, Str(axis, "acrId"));
            Assert.Equal(slug, Str(axis, "encounterId"));
            Assert.Contains(acrId, ExpectedAcrIds);
            var hash = Str(axis, "encounterHash");
            Assert.Equal(16, hash.Length);

            var scripts = Items(axis, "scripts").Select(s => s.GetValue<string>()).ToArray();
            Assert.NotEmpty(scripts);
            var dirRel = Path.GetDirectoryName(rel)!.Replace('\\', '/');
            foreach (var script in scripts)
            {
                Assert.DoesNotContain('/', script);
                var fullPath = ContentAuditFixtures.RepoPath((dirRel + "/" + script).Split('/'));
                Assert.True(File.Exists(fullPath), $"职业轴 {rel} 引用脚本不存在：{script}");
                referenced.Add(fullPath);
            }

            var sources = Sources(axis);
            Assert.Contains($"acr/config/timelines/_baseline/plans/{planSlug}.pos-plan.json", sources);
            Assert.Contains($"artifacts/pos-evidence/{planSlug}.evidence.md", sources);
            if (slug is "ex75" or "m10s")
                Assert.Contains($"acr/config/timelines/_baseline/plans/{planSlug}.pos-plan.md", sources);
            foreach (var source in sources.Where(s => !s.StartsWith("artifacts/", StringComparison.Ordinal)))
            {
                Assert.True(AssetSourceExists(source), $"职业轴 {rel} evidence 源缺失：{source}");
            }

            if (!byEncounter.TryGetValue(slug, out var list))
            {
                list = [];
                byEncounter[slug] = list;
            }

            list.Add((acrId, hash, scripts.Length));
        }

        Assert.Equal(13, byEncounter.Count);
        var hashes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (slug, axes) in byEncounter)
        {
            Assert.Equal(21, axes.Count);
            Assert.Equal(
                ExpectedAcrIds.OrderBy(x => x, StringComparer.Ordinal),
                axes.Select(a => a.AcrId).OrderBy(x => x, StringComparer.Ordinal));
            var hash = axes[0].Hash;
            Assert.All(axes, a => Assert.Equal(hash, a.Hash));
            hashes.Add(hash);
        }

        Assert.Equal(13, hashes.Count);
        Assert.Equal("af7f216a96e396d6", byEncounter["m10s"][0].Hash);
        Assert.Equal("508e4171ceb50a9f", byEncounter["fru"][0].Hash);
        Assert.Equal("d1be142297a85c7d", byEncounter["dsw2"][0].Hash);

        // m10s：21 轴 = 19×4 脚本 + ai.bard/ai.mch 2×3 脚本（P03_p3_p4 合并 P3/P4）。
        Assert.Equal(19, byEncounter["m10s"].Count(a => a.Scripts == 4));
        Assert.Equal(2, byEncounter["m10s"].Count(a => a.Scripts == 3));
        Assert.All(byEncounter["m10s"].Where(a => a.AcrId is "ai.bard" or "ai.mch"), a => Assert.Equal(3, a.Scripts));

        // 脚本引用双向闭合：1576 个引用全部命中实际文件，1576 个 .cs 全部被引用。
        var scriptFullSet = scriptFiles.Select(Path.GetFullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var referencedFullSet = referenced.Select(Path.GetFullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Equal(1576, scriptFullSet.Count);
        Assert.Equal(1576, referencedFullSet.Count);
        Assert.All(scriptFullSet, p => Assert.Contains(p, referencedFullSet));
        Assert.All(referencedFullSet, p => Assert.Contains(p, scriptFullSet));

        // D1 牵制链保留：ai.sam P01/P03 在 D1 上绑定 mit.party.feint 并确认（timeout 4000ms / phaseBound）。
        var samP01 = Text("data/packs/_official/duties/m10s/timeline/jobs/ai.sam/P01_P1.cs");
        var samP03 = Text("data/packs/_official/duties/m10s/timeline/jobs/ai.sam/P03_P3.cs");
        Assert.Contains(".ForPositions(PartyPosition.D1)", samP01);
        Assert.Contains(".UseCommand(\"mit.party.feint\")", samP01);
        Assert.Contains(".Confirm(\"feint\", timeoutMs: 4000, phaseBound: true)", samP01);
        Assert.Contains("p1_46518_1", samP01);
        Assert.Contains(".ForPositions(PartyPosition.D1)", samP03);
        Assert.Contains(".UseCommand(\"mit.party.feint\")", samP03);
        Assert.Contains(".Confirm(\"feint\", timeoutMs: 4000, phaseBound: true)", samP03);
        Assert.Contains("p3_46464_1", samP03);
        var bardP03 = Text("data/packs/_official/duties/m10s/timeline/jobs/ai.bard/P03_p3_p4.cs");
        Assert.Contains("plan.Phases(\"p3\", \"p4\")", bardP03);
        Assert.Contains("delayPrison", bardP03);

        // 文本事实：1269/1576 份脚本含 OnMechanic(；不代表行为等价。
        var onMechanic = scriptFiles.Count(p => File.ReadAllText(p).Contains("OnMechanic(", StringComparison.Ordinal));
        Assert.Equal(1269, onMechanic);
    }

    // 6. 位置规划：13 对 plan、54 tankSwaps、20 shirkOptional；m10s 与 audit 工具输入一致
    [Fact]
    public void PositionPlansBackedByEvidenceAndAuditInputs()
    {
        var planJsons = ContentAuditFixtures.Files("acr/config/timelines/plans", "*.pos-plan.json");
        var planMds = ContentAuditFixtures.Files("acr/config/timelines/plans", "*.pos-plan.md");
        Assert.Equal(13, planJsons.Length);
        Assert.Equal(13, planMds.Length);

        var encounterSlugs = ContentAuditFixtures.Files("data/packs/_official/duties", "encounter.json", recursive: true)
            .Select(p => Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(p)!)!))
            .Select(k => string.Equals(k, "dsw2", StringComparison.OrdinalIgnoreCase) ? "dsr" : k)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var planSlugs = planJsons
            .Select(p => Path.GetFileName(p).Replace(".pos-plan.json", ""))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Equal(13, encounterSlugs.Count);
        Assert.All(encounterSlugs, slug => Assert.Contains(slug, planSlugs));
        Assert.All(planSlugs, slug => Assert.Contains(slug, encounterSlugs));

        var totalSwaps = 0;
        var totalOptional = 0;
        var optionalBySlug = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in planJsons)
        {
            var slug = Path.GetFileName(path).Replace(".pos-plan.json", "");
            var plan = ContentAuditFixtures.ReadJson(path);
            Assert.Equal(1, Int(plan, "schemaVersion"));
            // 计划内部身份字段不统一：m10s 用 slug；11 份用 encounterId；m12s 用 id。三者均与文件名 slug 一致。
            var internalId = plan["slug"] ?? plan["encounterId"] ?? plan["id"];
            Assert.NotNull(internalId);
            Assert.Equal(slug, internalId!.GetValue<string>());
            Assert.True(File.Exists(ContentAuditFixtures.RepoPath("acr", "config", "timelines", "plans", slug + ".pos-plan.md")));

            var swaps = Items(plan, "tankSwaps");
            totalSwaps += swaps.Length;
            var optional = swaps
                .Where(s => s["shirkOptional"] is not null && s["shirkOptional"]!.GetValue<bool>())
                .Select(s => $"{Str(s, "phaseId")}/{Str(s, "eventId")}")
                .OrderBy(s => s, StringComparer.Ordinal)
                .ToArray();
            optionalBySlug[slug] = optional;
            totalOptional += optional.Length;
        }

        Assert.Equal(54, totalSwaps);
        Assert.Equal(20, totalOptional);
        // 仅 m10s 使用 slug + sources.evidenceFile；m12s 用 id；其余 11 份用 encounterId（S0 索引需按文件名/显式身份映射）。
        var m12sPlan = Json("acr/config/timelines/plans/m12s.pos-plan.json");
        Assert.NotNull(m12sPlan["id"]);
        Assert.Null(m12sPlan["slug"]);
        Assert.Equal("m12s", m12sPlan["id"]!.GetValue<string>());
        var dsrPlan = Json("acr/config/timelines/plans/dsr.pos-plan.json");
        Assert.NotNull(dsrPlan["encounterId"]);
        Assert.Null(dsrPlan["slug"]);
        Assert.Null(dsrPlan["sources"]!["evidenceFile"]);

        // m10s 主计划：8 位置、3 个 tankSwaps；p3_45953_1 与 p4_46520_1 为 shirkOptional（audit 工具读取这两个标记）。
        var m10sPlan = Json("acr/config/timelines/plans/m10s.pos-plan.json");
        Assert.NotNull(m10sPlan["slug"]);
        var m10sPositions = Items(m10sPlan, "positions").Select(p => p.GetValue<string>()).ToArray();
        Assert.Equal(8, m10sPositions.Length);
        Assert.Equal(["MT", "ST", "H1", "H2", "D1", "D2", "D3", "D4"], m10sPositions);
        Assert.Equal(3, Items(m10sPlan, "tankSwaps").Length);
        Assert.Equal(["p3/p3_45953_1", "p4/p4_46520_1"], optionalBySlug["m10s"]);
        Assert.Equal("artifacts/pos-evidence/m10s.evidence.md", Str(m10sPlan["sources"], "evidenceFile"));
        // 13 份计划中仅 ex75/m10s/m11s 声明 positions[]。
        Assert.Equal(3, planJsons.Count(p => ContentAuditFixtures.ReadJson(p).AsObject().ContainsKey("positions")));

        // 273 份职业轴均引用对应计划 JSON 与 artifacts/pos-evidence/<slug>.evidence.md；
        // 仅 ex75/m10s 两组 42 份轴同时引用计划 MD（文档未要求全部同构，按实际计数记录）。
        var axisCount = 0;
        var axisMdCount = 0;
        foreach (var path in ContentAuditFixtures.Files("data/packs/_official/duties", "*.job.json", recursive: true))
        {
            var axis = ContentAuditFixtures.ReadJson(path);
            var slug = Str(axis, "encounterId");
            var planSlug = string.Equals(slug, "dsw2", StringComparison.OrdinalIgnoreCase) ? "dsr" : slug;
            var sources = Sources(axis);
            Assert.Contains($"acr/config/timelines/_baseline/plans/{planSlug}.pos-plan.json", sources);
            Assert.Contains($"artifacts/pos-evidence/{planSlug}.evidence.md", sources);
            if (sources.Contains($"acr/config/timelines/_baseline/plans/{planSlug}.pos-plan.md", StringComparer.Ordinal))
                axisMdCount++;
            axisCount++;
        }

        Assert.Equal(273, axisCount);
        Assert.Equal(42, axisMdCount);

        // 工具消费契约：audit_pos_matrix.py 仍从 PLANS_DIR 读取 <slug>.pos-plan.json 的 tankSwaps[].shirkOptional，
        // 并以 Output/Tools/Timeline.Validator 与 Output/Release/ACR 运行（实际 CLI 结果见 artifacts/collaboration/s0a）。
        var auditScript = Text("acr/config/timelines/tools/audit_pos_matrix.py");
        Assert.Contains("PLANS_DIR = REPO_ROOT / \"acr\" / \"config\" / \"timelines\" / \"plans\"", auditScript);
        Assert.Contains("plan_path = PLANS_DIR / f\"{slug}.pos-plan.json\"", auditScript);
        Assert.Contains("swap.get(\"shirkOptional\")", auditScript);
        Assert.Contains("\"Output\" / \"Tools\" / \"Timeline.Validator\"", auditScript);
        Assert.Contains("\"Output\" / \"Release\" / \"ACR\"", auditScript);
    }

    // 7. 基线仓库/工具/草稿/参考资产盘点
    [Fact]
    public void BaselineRepositoryAndToolingInventoryMatchesReconciliation()
    {
        var toolFiles = ContentAuditFixtures.Files("acr/config/timelines/tools", "*", recursive: true);
        Assert.Equal(58, toolFiles.Length);
        Assert.Equal(1, toolFiles.Count(p => p.EndsWith(".md", StringComparison.OrdinalIgnoreCase)));
        Assert.Equal(18, toolFiles.Count(p => p.EndsWith(".py", StringComparison.OrdinalIgnoreCase)));
        Assert.Equal(2, toolFiles.Count(p => p.EndsWith(".sh", StringComparison.OrdinalIgnoreCase)));
        Assert.Equal(33, toolFiles.Count(p => p.EndsWith(".json", StringComparison.OrdinalIgnoreCase)));
        Assert.Equal(4, toolFiles.Count(p => p.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)));
        Assert.Equal(2, toolFiles.Count(p => Path.GetFileName(p).StartsWith("test_", StringComparison.Ordinal)));
        Assert.Equal(36, ContentAuditFixtures.Files("acr/config/timelines/tools/specs", "*", recursive: true).Length);
        Assert.True(File.Exists(ContentAuditFixtures.RepoPath("acr", "config", "timelines", "tools", "audit_pos_matrix.py")));
        Assert.True(File.Exists(ContentAuditFixtures.RepoPath("acr", "config", "timelines", "tools", "README.md")));
        Assert.True(File.Exists(ContentAuditFixtures.RepoPath("acr", "config", "timelines", "tools", "sync-overrides.json")));

        // 职业攻略 8 份；5 份被 job evidence 引用（15 处）；3 份未被引用仍为作者来源。
        var guides = ContentAuditFixtures.Files("acr/config/timelines/guides", "*.md");
        Assert.Equal(8, guides.Length);
        var guideRefs = new List<string>();
        foreach (var path in ContentAuditFixtures.Files("data/packs/_official/duties", "*.job.json", recursive: true))
            guideRefs.AddRange(Sources(ContentAuditFixtures.ReadJson(path)).Where(s => s.StartsWith("acr/config/timelines/_baseline/guides/", StringComparison.Ordinal)));
        Assert.Equal(15, guideRefs.Count);
        Assert.Equal(5, guideRefs.Distinct(StringComparer.Ordinal).Count());
        Assert.All(guideRefs, g => Assert.True(AssetSourceExists(g)));
        Assert.DoesNotContain("acr/config/timelines/_baseline/guides/ai.bard.md", guideRefs);
        Assert.DoesNotContain("acr/config/timelines/_baseline/guides/ai.pld.md", guideRefs);
        Assert.DoesNotContain("acr/config/timelines/_baseline/guides/ai.sam.md", guideRefs);

        // 报告 14 = 13 副本 + summary；README 写 13 份为文档误差，以实际文件为准。
        var reports = ContentAuditFixtures.Files("acr/config/timelines/reports", "*.md");
        Assert.Equal(14, reports.Length);
        Assert.Contains(reports, p => Path.GetFileName(p) == "summary.md");

        // fights.json 13 条、fights.tsv 表头 + 13 行。
        Assert.Equal(13, Items(Json("acr/config/timelines/fights.json"), "fights").Length);
        var fightsTsv = File.ReadAllLines(ContentAuditFixtures.RepoPath("acr", "config", "timelines", "fights.tsv"))
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .ToArray();
        Assert.Equal(14, fightsTsv.Length);
        Assert.StartsWith("slug\t", fightsTsv[0]);

        // 隔离草稿 160 + README = 161；无仓库清单，不成为运行时仓库候选。
        var draftFiles = ContentAuditFixtures.Files("acr/config/timelines/_bmr_drafts", "*", recursive: true);
        Assert.Equal(161, draftFiles.Length);
        Assert.Equal(160, draftFiles.Count(p => p.EndsWith(".encounter.json", StringComparison.OrdinalIgnoreCase)));
        Assert.False(File.Exists(ContentAuditFixtures.RepoPath("acr", "config", "timelines", "_bmr_drafts", "timeline-repo.json")));
        Assert.Equal(1, draftFiles.Count(p => Path.GetFileName(p) == "README.md"));

        // Count forecasts separately from the original timeline and authoring assets.
        var timelineAssetCount = ContentAuditFixtures.Directories("data/packs/_official/duties")
            .Select(d => Path.Combine(d, "timeline"))
            .Where(Directory.Exists)
            .Sum(d => Directory.GetFiles(d, "*", SearchOption.AllDirectories).Length);
        var forecasts = ContentAuditFixtures.Files("data/packs/_official/duties", "forecast.json", recursive: true);
        Assert.Equal(428, forecasts.Length);
        Assert.Equal(1862 + forecasts.Length, timelineAssetCount);
        Assert.True(File.Exists(ContentAuditFixtures.RepoPath("data", "packs", "_official", "global", "i18n", "game-dict.json")));
        var movedTotal = timelineAssetCount
            + 1
            + ContentAuditFixtures.Files("acr/config/timelines/plans", "*", recursive: true).Length
            + ContentAuditFixtures.Files("acr/config/timelines/guides", "*", recursive: true).Length
            + ContentAuditFixtures.Files("acr/config/timelines/reports", "*", recursive: true).Length
            + ContentAuditFixtures.Files("acr/config/timelines", "fights.*").Length
            + ContentAuditFixtures.Files("acr/config/timelines", "BASELINE-README.md").Length;
        Assert.Equal(1914 + forecasts.Length, movedTotal);
    }

    // 8. 野外 194 条：与主清单零匹配、脚本组一一对应、目录级 Catalog 可解析 DataId
    [Fact]
    public void OverworldRegistryAndScriptsStayDisjointFromManifest()
    {
        var overworld = Json("data/packs/_official/global/overworld/overworld.json");
        var entries = Items(overworld, "entries");
        Assert.Equal(194, entries.Length);
        var keys = entries.Select(e => Str(e, "entryKey")).ToArray();
        var dataIds = entries.Select(e => Int(e, "dataId")).ToArray();
        Assert.Equal(194, keys.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(194, dataIds.Distinct().Count());
        Assert.All(entries, e =>
        {
            Assert.Equal(0, Int(e, "territoryId"));
            Assert.True(e["hasCustomScript"]!.GetValue<bool>());
        });
        Assert.Equal(66, keys.Count(k => k.StartsWith("hunt_", StringComparison.Ordinal)));
        Assert.Equal(9, keys.Count(k => k.StartsWith("fate_", StringComparison.Ordinal)));
        Assert.Equal(1, keys.Count(k => k.StartsWith("goldsaucer_", StringComparison.Ordinal)));
        Assert.Equal(111, keys.Count(k => k.StartsWith("quest_", StringComparison.Ordinal)));
        Assert.Equal(7, keys.Count(k => k.StartsWith("removed_", StringComparison.Ordinal)));

        // entryKey 与主清单 dutyKey 忽略大小写匹配 = 0/194。
        var manifestKeys = Items(Json("data/packs/_official/global/duties/manifest.json"), "entries")
            .Select(e => Str(e, "dutyKey"))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Equal(430, manifestKeys.Count);
        Assert.All(keys, key => Assert.DoesNotContain(key, manifestKeys));

        // 194 个 global/overworld/scripts/<entryKey>/ 目录各 1 个 .cs；Key 常量等于 entryKey；MapTerritoryId 全为 0。
        var scriptDirs = ContentAuditFixtures.Directories("data/packs/_official/global/overworld/scripts")
            .Select(d => Path.GetFileName(d)!)
            .ToArray();
        Assert.Equal(194, scriptDirs.Length);
        Assert.Equal(
            keys.OrderBy(k => k, StringComparer.Ordinal),
            scriptDirs.OrderBy(k => k, StringComparer.Ordinal));
        foreach (var key in keys)
        {
            var files = ContentAuditFixtures.Files("data/packs/_official/global/overworld/scripts/" + key, "*.cs", recursive: true);
            var scriptFile = Assert.Single(files);
            var source = File.ReadAllText(scriptFile);
            Assert.Contains($"public const string Key = \"{key}\"", source);
            Assert.Contains("MapTerritoryId = 0u", source);
        }

        Assert.Equal(194, ContentAuditFixtures.Files("data/packs/_official/global/overworld/scripts", "*.cs", recursive: true).Length);

        // 真实宿主目录：DataId → 逻辑身份可解析；该逻辑身份不能查 manifest/territory；正常副本(1323→m10s)仍可解析。
        var catalog = new DutyDataCatalog();
        var report = catalog.LoadFromDirectory(ContentAuditFixtures.RepoPath("data", "packs", "_official"));
        Assert.True(report.IsSuccess, string.Join(Environment.NewLine, report.Errors));
        Assert.Equal(430, catalog.Count);
        Assert.Equal(194, catalog.OverworldEntries.Count);

        Assert.True(catalog.TryGetOverworldByDataId(OverworldArchaeotaniaDataId, out var archaeotania));
        Assert.Equal("fate_archaeotania", archaeotania.EntryKey);
        Assert.Equal(0u, archaeotania.TerritoryId);
        Assert.False(catalog.TryGetByDutyKey(archaeotania.EntryKey, out _));
        Assert.False(catalog.TryGetByTerritoryId(0u, out _));

        Assert.True(catalog.TryGetByTerritoryId(M10sTerritoryId, out var m10sBundle));
        Assert.Equal("m10s", m10sBundle.DutyKey);
    }

    // 9. 野外常规入口：关闭总开关时 194 条全部 inactive；默认辅助 3 步查找仅查 manifest（不劫持）。
    [Fact]
    public void OverworldRegularSwitchEntryDoesNotActivateRegisteredDataIds()
    {
        var entries = Items(Json("data/packs/_official/global/overworld/overworld.json"), "entries");
        var packRoot = ContentAuditFixtures.RepoPath("data", "packs", "_official");
        var cacheDir = Path.Combine(Path.GetTempPath(), "ae4-s0a-overworld-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(cacheDir);
        try
        {
            var config = new Configuration();
            config.Mechanics.Enabled = true;
            config.Mechanics.EnableOverworldEncounters = false;
            config.Mechanics.CustomDutiesDirectory = packRoot;
            using var host = new EncounterHost(config, scriptCacheDirectoryOverride: cacheDir);
            host.EnsureCatalogLoaded();
            Assert.Equal(430, host.LoadedDutyCount);

            var sink = new EncounterMechanicSink();
            var nowSec = 0f;
            foreach (var entry in entries)
            {
                var dataId = (uint)Int(entry, "dataId");
                nowSec += 0.016f;
                var frame = ContentAuditFixtures.MakeFrame(
                    territoryId: 0u,
                    runtimeSessionId: 1UL,
                    sampledAtMs: (long)(nowSec * 1000f),
                    entities: [ContentAuditFixtures.MakeHostile(dataId)]);
                sink.BeginFrame(nowSec);
                Assert.False(host.EvaluateFrame(in frame, nowSec, 1L, sink), $"总开关关闭时野外 {Str(entry, "entryKey")} (DataId={dataId}) 不应激活");
                Assert.Null(host.ActiveDutyKey);
                Assert.False(host.IsCustomScriptActive);
                Assert.False(host.HasActiveEncounterEngine);
            }

            // 即使帧同时携带 ContentId（CFC）与野外 DataId，开关关闭时也不激活。
            nowSec += 1f;
            var contentFrame = ContentAuditFixtures.MakeFrame(
                territoryId: 0u,
                runtimeSessionId: 1UL,
                sampledAtMs: (long)(nowSec * 1000f),
                contentId: Dsw2CfcId,
                entities: [ContentAuditFixtures.MakeHostile(OverworldArchaeotaniaDataId)]);
            sink.BeginFrame(nowSec);
            Assert.False(host.EvaluateFrame(in contentFrame, nowSec, 1L, sink));
            Assert.Null(host.ActiveDutyKey);

            // 默认辅助 3 步查找：默认 LookupOverworldByActorDataIds 走 entryKey→manifest，命中 0/194 → false。
            Assert.False(host.TryResolveDutyBundle(territoryId: 0u, cfcId: 0u, liveHostileDataIds: [OverworldArchaeotaniaDataId], out var overworldBundle));
            Assert.Null(overworldBundle);
            Assert.False(host.TryResolveDutyBundle(territoryId: 99999u, cfcId: 0u, liveHostileDataIds: [OverworldArchaeotaniaDataId], out var overworldBundle2));
            Assert.Null(overworldBundle2);
            Assert.False(host.TryResolveDutyBundle(territoryId: 99999u, cfcId: 0u, liveHostileDataIds: [1u, 2u, 3u], out var overworldMiss));
            Assert.Null(overworldMiss);

            // 对照：同一辅助方法对 CFC 788 能解析 dsw2（说明辅助查找本身可用，但常规入口不调用它、也不用 ContentId）。
            Assert.True(host.TryResolveDutyBundle(territoryId: 99999u, cfcId: Dsw2CfcId, liveHostileDataIds: [], out var cfcBundle));
            Assert.NotNull(cfcBundle);
            Assert.Equal("dsw2", cfcBundle!.DutyKey);

            var info = host.GetDebugInfo();
            Assert.Equal(0u, info.TerritoryId);
            Assert.Equal(string.Empty, info.DutyKey);
            Assert.False(info.HasScript);
            Assert.Equal(EncounterScriptState.None, info.ScriptState);

            // 离场语义：从未激活则无脚本实例可释放；换图(0→99999)后同样未激活。
            nowSec += 0.016f;
            var leaveFrame = ContentAuditFixtures.MakeFrame(99999u, 1UL, (long)(nowSec * 1000f));
            sink.BeginFrame(nowSec);
            Assert.False(host.EvaluateFrame(in leaveFrame, nowSec, 1L, sink));
            Assert.Null(host.ActiveDutyKey);
            Assert.False(host.IsCustomScriptActive);
            Assert.False(host.HasActiveEncounterEngine);
        }
        finally
        {
            if (Directory.Exists(cacheDir))
                Directory.Delete(cacheDir, recursive: true);
        }
    }

    // 10. 已知副本 M10S：常规切换入口的完整闭环（预编译激活 → 代表事件可观测输出 → 离场释放）
    [Fact]
    public void KnownDutyRegularSwitchEntryActivatesScriptEmitsRepresentativeEventAndReleasesOnLeave()
    {
        var packRoot = ContentAuditFixtures.RepoPath("data", "packs", "_official");
        var cacheDir = Path.Combine(Path.GetTempPath(), "ae4-s0a-m10s-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(cacheDir);
        try
        {
            var config = new Configuration();
            config.Mechanics.Enabled = true;
            config.Mechanics.CustomDutiesDirectory = packRoot;
            using var host = new EncounterHost(config, scriptCacheDirectoryOverride: cacheDir);
            var sink = new EncounterMechanicSink();

            // 常规入口第一帧：Territory 1323 → manifest m10s；后台 Roslyn 预热 duties/m10s/scripts/M10sEncounterScript.cs。
            var enter = ContentAuditFixtures.MakeFrame(M10sTerritoryId, runtimeSessionId: 1UL, sampledAtMs: 1_000L);
            sink.BeginFrame(1f);
            _ = host.EvaluateFrame(in enter, 1f, 1L, sink);
            Assert.Equal("m10s", host.ActiveDutyKey);
            Assert.Equal(M10sTerritoryId, host.GetDebugInfo().TerritoryId);
            Assert.True(File.Exists(ContentAuditFixtures.RepoPath("data", "packs", "_official", "duties", "m10s", "scripts", "M10sEncounterScript.cs")));

            var stopwatch = Stopwatch.StartNew();
            var activated = false;
            while (stopwatch.Elapsed < TimeSpan.FromSeconds(120))
            {
                if (host.IsCustomScriptActive)
                {
                    activated = true;
                    break;
                }

                var state = host.GetDebugInfo().ScriptState;
                if (state is EncounterScriptState.Failed or EncounterScriptState.NegativeCached)
                    break;
                Thread.Sleep(25);
            }

            var afterWarmup = host.GetDebugInfo();
            Assert.True(activated, $"M10S 经常规切换入口未完成脚本激活：state={afterWarmup.ScriptState}, err={afterWarmup.ScriptErrorSummary}");
            Assert.True(host.HasActiveEncounterEngine);
            Assert.Equal(EncounterScriptState.Loaded, afterWarmup.ScriptState);

            // 代表事件：MapEffect index=0x01 / state=0x00200010 → ArenaChangesComponent 输出 Donut 危险（可观测 sink 输出）。
            var mapEffect = new CombatEvent(
                CombatEventKind.MapEffect,
                0UL,
                0x00200010u,
                2_000L,
                1,
                2,
                AuxiliaryValue: 0x01u);
            var eventFrame = ContentAuditFixtures.MakeFrame(
                M10sTerritoryId,
                runtimeSessionId: 1UL,
                sampledAtMs: 2_000L,
                events: [mapEffect]);
            sink.BeginFrame(2f);
            Assert.True(host.EvaluateFrame(in eventFrame, 2f, 1L, sink));

            var sawDonut = false;
            foreach (var hazard in sink.Hazards)
            {
                if (hazard.Kind == HazardKind.Donut)
                    sawDonut = true;
            }

            Assert.True(sawDonut, $"M10S 代表事件未产生可观测 Donut 危险（hazards={sink.Hazards.Length}）");

            // 离场：切到未登记 Territory → SwitchDuty 释放脚本、清空活动身份与状态。
            var leave = ContentAuditFixtures.MakeFrame(99999u, runtimeSessionId: 1UL, sampledAtMs: 3_000L);
            sink.BeginFrame(3f);
            Assert.False(host.EvaluateFrame(in leave, 3f, 1L, sink));
            Assert.Null(host.ActiveDutyKey);
            Assert.False(host.IsCustomScriptActive);
            Assert.False(host.HasActiveEncounterEngine);
            var afterLeave = host.GetDebugInfo();
            Assert.Equal(99999u, afterLeave.TerritoryId);
            Assert.Equal(string.Empty, afterLeave.DutyKey);
            Assert.Equal(EncounterScriptState.None, afterLeave.ScriptState);
            Assert.False(afterLeave.HasScript);
        }
        finally
        {
            if (Directory.Exists(cacheDir))
                Directory.Delete(cacheDir, recursive: true);
        }
    }

    // 包内历史 evidence 仍保留搬迁前的仓库相对路径；对账时映射到 Pack v2 新位置再验证存在性。
    private static string MapAssetSource(string source)
    {
        const string prefix = "acr/config/timelines/_baseline/";
        if (!source.StartsWith(prefix, StringComparison.Ordinal))
            return source;
        var rest = source[prefix.Length..];
        if (rest.StartsWith("encounters/", StringComparison.Ordinal))
        {
            var fileName = Path.GetFileName(rest);
            var slug = fileName.EndsWith(".encounter.json", StringComparison.OrdinalIgnoreCase)
                ? fileName[..^".encounter.json".Length]
                : Path.GetFileNameWithoutExtension(fileName);
            var dutyKey = string.Equals(slug, "dsr", StringComparison.OrdinalIgnoreCase) ? "dsw2" : slug;
            return $"data/packs/_official/duties/{dutyKey}/timeline/encounter.json";
        }
        if (rest.StartsWith("jobs/", StringComparison.Ordinal))
        {
            var parts = rest.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 4 && parts[^1].EndsWith(".job.json", StringComparison.OrdinalIgnoreCase))
            {
                var acrId = parts[2];
                var slug = parts[^1][..^".job.json".Length];
                var dutyKey = string.Equals(slug, "dsr", StringComparison.OrdinalIgnoreCase) ? "dsw2" : slug;
                return $"data/packs/_official/duties/{dutyKey}/timeline/jobs/{acrId}/{dutyKey}.job.json";
            }
        }
        return "acr/config/timelines/" + rest;
    }

    private static bool AssetSourceExists(string source)
    {
        var mapped = MapAssetSource(source);
        var parts = mapped.Split('/');
        return source.EndsWith("/", StringComparison.Ordinal)
            ? Directory.Exists(ContentAuditFixtures.RepoPath(parts))
            : File.Exists(ContentAuditFixtures.RepoPath(parts));
    }
}
