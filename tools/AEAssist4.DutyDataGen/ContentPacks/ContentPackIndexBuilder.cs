using AEAssist4.ContentPacks;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AEAssist4.DutyDataGen.ContentPacks;

/// <summary>
/// Pack v2 三层 Merkle 索引生成器：从包物理根（<c>global/</c> + <c>duties/</c>）全量枚举内容，
/// 生成确定性 L0 <c>pack.json</c>、L1 <c>index/duties/{&lt;dutyKey&gt;,bucket-&lt;exp&gt;}.index.json</c> 与
/// L2 <c>index/timeline/&lt;dutyKey&gt;/&lt;acrId&gt;.shard.json</c>（职业脚本折叠进 <c>jobAxis.files[]</c>）。
/// 输出完全确定：无时间戳/绝对路径，条目与文件均按序数排序。
/// 官方包 <c>_official</c> 将 <c>global/overworld/overworld.json</c> 纳入 L0 <c>static</c> 并生成专用 L1 分桶 <c>bucket-overworld</c>（含全部 <c>overworldScript</c>）；非官方包仍排除野外内容。
/// </summary>
internal static partial class ContentPackIndexBuilder
{
    private sealed record ManifestRow(
        string DutyKey,
        uint TerritoryId,
        uint CfcId,
        string? StrategiesFile,
        string? WaymarksFile,
        bool HasCustomScript);

    private sealed record EncounterInfo(
        string Id,
        string DutyKey,
        uint TerritoryId,
        uint CfcId,
        string RelativePath);

    private sealed record FlowInfo(
        string DutyKey,
        uint TerritoryId,
        uint CfcId,
        string RelativePath,
        IReadOnlyList<ContentPackFlowScriptNode> Nodes);

    private static readonly (string Variant, string TableId, string RelativePath)[] OfficialStaticTables =
    [
        ("deepdungeon/floors", "floors", "global/deepdungeon/floors.json"),
        ("deepdungeon/traps", "traps", "global/deepdungeon/traps.json"),
        ("deepdungeon/trash-casts", "trash-casts", "global/deepdungeon/trash-casts.json"),
        ("duties/manifest", "manifest", "global/duties/manifest.json"),
        ("duties/metadata", "metadata", "global/duties/metadata.json"),
        ("overworld/registry", "overworld-registry", "global/overworld/overworld.json"),
        ("quest-battles/quest-flows", "quest-flows", "global/quest-battles/quest-flows.json"),
        ("quest-battles/roleplay-ids", "roleplay-ids", "global/quest-battles/roleplay-ids.json"),
        ("timeline/game-dict", "game-dict", "global/i18n/game-dict.json"),
    ];

    [GeneratedRegex(@"\bScriptKey\b\s*(?:=>|=)\s*""([^""]+)""", RegexOptions.CultureInvariant)]
    private static partial Regex FlowScriptKeyRegex();

    /// <summary>从唯一包根构建完整 Pack v2 三层 Merkle 索引文档；任何源数据不一致都抛出 <see cref="InvalidOperationException"/>。</summary>
    public static ContentPackIndexDocument Build(ContentPackIndexOptions options)
    {
        var packRoot = Path.GetFullPath(options.PackDirectory);
        var dutiesRoot = Path.Combine(packRoot, "duties");
        var globalRoot = Path.Combine(packRoot, "global");
        var isOfficial = string.Equals(options.Origin, "official", StringComparison.Ordinal);

        if (!Directory.Exists(dutiesRoot))
            throw new InvalidOperationException($"duties/ directory not found under '{packRoot}'.");
        if (isOfficial && !Directory.Exists(globalRoot))
            throw new InvalidOperationException($"global/ directory not found under '{packRoot}'.");

        var manifestPath = Path.Combine(packRoot, "global", "duties", "manifest.json");
        var metadataPath = Path.Combine(packRoot, "global", "duties", "metadata.json");
        var hasManifest = File.Exists(manifestPath);
        if (isOfficial && !hasManifest)
            throw new InvalidOperationException($"global/duties/manifest.json not found under '{packRoot}'.");
        if (isOfficial && !File.Exists(metadataPath))
            throw new InvalidOperationException($"global/duties/metadata.json not found under '{packRoot}'.");

        var manifestByKey = new Dictionary<string, ManifestRow>(StringComparer.OrdinalIgnoreCase);
        var manifestByTerritory = new Dictionary<uint, ManifestRow>();
        var manifestByCfc = new Dictionary<uint, ManifestRow>();
        if (hasManifest)
            ReadManifest(manifestPath, manifestByKey, manifestByTerritory, manifestByCfc);

        var expansionByKey = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (File.Exists(metadataPath))
            ReadMetadataExpansions(metadataPath, expansionByKey);

        var staticEntries = new List<ContentPackEntry>();
        foreach (var (variant, tableId, relPath) in OfficialStaticTables)
        {
            var isOverworldRegistry = string.Equals(variant, "overworld/registry", StringComparison.Ordinal);
            if (isOverworldRegistry && !isOfficial)
                continue;

            var full = Path.Combine(packRoot, relPath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(full))
            {
                if (isOfficial && !isOverworldRegistry)
                    throw new InvalidOperationException($"static table '{relPath}' not found under '{packRoot}'.");
                continue;
            }

            staticEntries.Add(new ContentPackEntry
            {
                PackId = options.PackId,
                DutyKey = "@global",
                Role = ContentPackRoles.Static,
                Variant = variant,
                RootAlias = ContentPackRoots.BundleRootAlias,
                Path = relPath,
                Sha256 = ContentPackPathPolicy.Sha256File(full),
                SourceId = options.SourceId,
                TableId = tableId,
            });
        }

        staticEntries.Sort(static (a, b) => string.CompareOrdinal(a.Variant, b.Variant));

        var dutyEntries = new List<ContentPackEntry>();
        var encounterByDuty = new Dictionary<string, EncounterInfo>(StringComparer.OrdinalIgnoreCase);
        var encounterById = new Dictionary<string, EncounterInfo>(StringComparer.OrdinalIgnoreCase);

        // ── 遍历 duties/<dutyKey>/ ──
        var dutyDirs = Directory.EnumerateDirectories(dutiesRoot)
            .Where(d => !IsHiddenOrTemp(Path.GetFileName(d)))
            .OrderBy(d => Path.GetFileName(d), StringComparer.Ordinal)
            .ToList();

        foreach (var dutyDir in dutyDirs)
        {
            var dutyKey = Path.GetFileName(dutyDir);
            ManifestRow? manifestRow = null;
            if (hasManifest && !manifestByKey.TryGetValue(dutyKey, out manifestRow))
                throw new InvalidOperationException($"duty directory 'duties/{dutyKey}' is not registered in global/duties/manifest.json.");

            // 1) 流程（duties/<dutyKey>/flow.json）与流程脚本（duties/<dutyKey>/flow-script.cs）
            FlowInfo? flowInfo = null;
            var flowPath = Path.Combine(dutyDir, "flow.json");
            if (File.Exists(flowPath))
            {
                var relFlow = $"duties/{dutyKey}/flow.json";
                using var doc = JsonDocument.Parse(File.ReadAllText(flowPath));
                var root = doc.RootElement;
                var territoryId = RequiredUInt(root, "territoryId", relFlow);
                var internalDuty = RequiredString(root, "dutyKey", relFlow);
                if (!string.Equals(internalDuty, dutyKey, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"flow '{relFlow}' dutyKey '{internalDuty}' does not match directory '{dutyKey}'.");
                if (manifestRow is not null && manifestRow.TerritoryId != territoryId)
                    throw new InvalidOperationException($"flow '{relFlow}' territoryId {territoryId} does not match manifest territoryId {manifestRow.TerritoryId}.");
                var cfcId = TryGetUInt(root, "contentFinderConditionId") ?? manifestRow?.CfcId ?? 0u;
                if (manifestRow is not null && cfcId != manifestRow.CfcId)
                    throw new InvalidOperationException($"flow '{relFlow}' cfcId {cfcId} does not match manifest cfcId {manifestRow.CfcId}.");

                var nodes = new List<ContentPackFlowScriptNode>();
                if (root.TryGetProperty("nodes", out var nodesElement) && nodesElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (var node in nodesElement.EnumerateArray())
                    {
                        var sk = TryGetString(node, "scriptKey");
                        var step = TryGetString(node, "scriptStep");
                        if (string.IsNullOrWhiteSpace(sk) && string.IsNullOrWhiteSpace(step))
                            continue;
                        var nodeId = RequiredString(node, "id", $"{relFlow}#nodes");
                        if (string.IsNullOrWhiteSpace(sk) || string.IsNullOrWhiteSpace(step))
                            throw new InvalidOperationException($"flow '{relFlow}' node '{nodeId}' requires both scriptKey and scriptStep.");
                        var timeout = TryGetInt(node, "scriptTimeoutSec");
                        if (timeout is null or <= 0)
                            throw new InvalidOperationException($"flow '{relFlow}' node '{nodeId}' is missing scriptTimeoutSec > 0.");
                        nodes.Add(new ContentPackFlowScriptNode(nodeId, sk!, step!, timeout));
                    }
                }

                flowInfo = new FlowInfo(dutyKey, territoryId, cfcId, relFlow, nodes);
                dutyEntries.Add(new ContentPackEntry
                {
                    PackId = options.PackId,
                    DutyKey = dutyKey,
                    Role = ContentPackRoles.Flow,
                    Variant = "default",
                    RootAlias = ContentPackRoots.BundleRootAlias,
                    Path = relFlow,
                    Sha256 = ContentPackPathPolicy.Sha256File(flowPath),
                    SourceId = options.SourceId,
                    TerritoryId = territoryId,
                    CfcId = cfcId,
                    ScriptKey = nodes.Count > 0 ? string.Join(",", nodes.Select(n => n.ScriptKey).Distinct(StringComparer.Ordinal)) : null,
                    ScriptNodes = nodes,
                });
            }

            var flowScriptPath = Path.Combine(dutyDir, "flow-script.cs");
            if (File.Exists(flowScriptPath))
            {
                var relFlowScript = $"duties/{dutyKey}/flow-script.cs";
                var source = File.ReadAllText(flowScriptPath);
                var keyMatch = FlowScriptKeyRegex().Match(source);
                if (!keyMatch.Success)
                    throw new InvalidOperationException($"flow-script '{relFlowScript}' is missing a string literal ScriptKey property.");
                var scriptKey = keyMatch.Groups[1].Value;
                if (flowInfo is null)
                    throw new InvalidOperationException($"flow-script '{relFlowScript}' has no sibling flow.json.");
                var matchingNodes = flowInfo.Nodes
                    .Where(n => string.Equals(n.ScriptKey, scriptKey, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                if (matchingNodes.Count == 0)
                    throw new InvalidOperationException($"flow-script '{relFlowScript}' ScriptKey '{scriptKey}' is not referenced by sibling flow.json.");
                var steps = new List<string>();
                foreach (var node in matchingNodes)
                {
                    if (!steps.Contains(node.ScriptStep, StringComparer.Ordinal))
                        steps.Add(node.ScriptStep);
                }

                dutyEntries.Add(new ContentPackEntry
                {
                    PackId = options.PackId,
                    DutyKey = dutyKey,
                    Role = ContentPackRoles.FlowScript,
                    Variant = scriptKey,
                    RootAlias = ContentPackRoots.BundleRootAlias,
                    Path = relFlowScript,
                    Sha256 = ContentPackPathPolicy.Sha256File(flowScriptPath),
                    SourceId = options.SourceId,
                    TerritoryId = flowInfo.TerritoryId,
                    ScriptKey = scriptKey,
                    ScriptStep = steps.Count == 1 ? steps[0] : null,
                    ScriptSteps = steps,
                    UnknownStepResult = source.Contains("DutyFlowScriptResult.Fail", StringComparison.Ordinal) ? "fail" : "unknown",
                });
            }
            else if (flowInfo is { Nodes.Count: > 0 })
            {
                var missingKeys = string.Join(", ", flowInfo.Nodes.Select(n => n.ScriptKey).Distinct(StringComparer.Ordinal));
                throw new InvalidOperationException($"flow '{flowInfo.RelativePath}' references scriptKey(s) [{missingKeys}] but sibling duties/{dutyKey}/flow-script.cs is missing.");
            }

            // 2) 多攻略预设（duties/<dutyKey>/strategies.json）与标点预设（duties/<dutyKey>/waymarks.json）
            var stratPath = Path.Combine(dutyDir, "strategies.json");
            var stratExpected = manifestRow is not null ? !string.IsNullOrWhiteSpace(manifestRow.StrategiesFile) : File.Exists(stratPath);
            if (stratExpected)
            {
                var relStrat = $"duties/{dutyKey}/strategies.json";
                if (manifestRow is not null && !string.Equals(manifestRow.StrategiesFile?.Replace('\\', '/'), relStrat, StringComparison.Ordinal))
                    throw new InvalidOperationException($"manifest strategiesFile '{manifestRow.StrategiesFile}' for '{dutyKey}' must equal '{relStrat}'.");
                if (!File.Exists(stratPath))
                    throw new InvalidOperationException($"strategies file '{relStrat}' not found for dutyKey '{dutyKey}'.");
                var sha = ContentPackPathPolicy.Sha256File(stratPath);
                using var doc = JsonDocument.Parse(File.ReadAllText(stratPath));
                if (!doc.RootElement.TryGetProperty("strategies", out var arr) || arr.ValueKind != JsonValueKind.Array)
                    throw new InvalidOperationException($"strategies file '{relStrat}' has no strategies[] array.");
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var item in arr.EnumerateArray())
                {
                    var strategyId = RequiredString(item, "strategyId", relStrat);
                    if (!seen.Add(strategyId))
                        throw new InvalidOperationException($"duplicate strategyId '{strategyId}' in '{relStrat}'.");
                    dutyEntries.Add(new ContentPackEntry
                    {
                        PackId = options.PackId,
                        DutyKey = dutyKey,
                        Role = ContentPackRoles.Strategy,
                        Variant = strategyId,
                        RootAlias = ContentPackRoots.BundleRootAlias,
                        Path = relStrat,
                        Sha256 = sha,
                        SourceId = options.SourceId,
                        StrategyId = strategyId,
                    });
                }
            }
            else if (File.Exists(stratPath))
            {
                throw new InvalidOperationException($"unbound strategies file 'duties/{dutyKey}/strategies.json' exists on disk without manifest strategiesFile binding.");
            }

            var wmPath = Path.Combine(dutyDir, "waymarks.json");
            var wmExpected = manifestRow is not null ? !string.IsNullOrWhiteSpace(manifestRow.WaymarksFile) : File.Exists(wmPath);
            if (wmExpected)
            {
                var relWm = $"duties/{dutyKey}/waymarks.json";
                if (manifestRow is not null && !string.Equals(manifestRow.WaymarksFile?.Replace('\\', '/'), relWm, StringComparison.Ordinal))
                    throw new InvalidOperationException($"manifest waymarksFile '{manifestRow.WaymarksFile}' for '{dutyKey}' must equal '{relWm}'.");
                if (!File.Exists(wmPath))
                    throw new InvalidOperationException($"waymarks file '{relWm}' not found for dutyKey '{dutyKey}'.");
                var sha = ContentPackPathPolicy.Sha256File(wmPath);
                using var doc = JsonDocument.Parse(File.ReadAllText(wmPath));
                var mapId = TryGetUInt(doc.RootElement, "mapId");
                if (mapId is null or 0)
                    throw new InvalidOperationException($"waymarks file '{relWm}' is missing mapId.");
                if (!doc.RootElement.TryGetProperty("presets", out var arr) || arr.ValueKind != JsonValueKind.Array)
                    throw new InvalidOperationException($"waymarks file '{relWm}' has no presets[] array.");
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var item in arr.EnumerateArray())
                {
                    var strategyId = RequiredString(item, "strategyId", relWm);
                    if (!seen.Add(strategyId))
                        throw new InvalidOperationException($"duplicate waymark strategyId '{strategyId}' in '{relWm}'.");
                    dutyEntries.Add(new ContentPackEntry
                    {
                        PackId = options.PackId,
                        DutyKey = dutyKey,
                        Role = ContentPackRoles.Waymark,
                        Variant = strategyId,
                        RootAlias = ContentPackRoots.BundleRootAlias,
                        Path = relWm,
                        Sha256 = sha,
                        SourceId = options.SourceId,
                        StrategyId = strategyId,
                        MapId = mapId,
                    });
                }
            }
            else if (File.Exists(wmPath))
            {
                throw new InvalidOperationException($"unbound waymarks file 'duties/{dutyKey}/waymarks.json' exists on disk without manifest waymarksFile binding.");
            }

            var timelineDir = Path.Combine(dutyDir, "timeline");
            var encPath = Path.Combine(timelineDir, "encounter.json");
            var relEnc = $"duties/{dutyKey}/timeline/encounter.json";
            using var encDoc = File.Exists(encPath) ? JsonDocument.Parse(File.ReadAllText(encPath)) : null;
            uint? axisTerritory = encDoc is null ? null : RequiredUInt(encDoc.RootElement, "territoryId", relEnc);
            var scriptTerritory = axisTerritory ?? (manifestRow is { TerritoryId: > 0 } ? manifestRow.TerritoryId : flowInfo?.TerritoryId);

            // 3) 机制脚本编译组（duties/<dutyKey>/scripts/*.cs）
            var scriptsDir = Path.Combine(dutyDir, "scripts");
            if (Directory.Exists(scriptsDir))
            {
                var fileRefs = CollectScriptFiles(packRoot, scriptsDir);
                if (fileRefs.Count > 0)
                {
                    var relScriptDir = $"duties/{dutyKey}/scripts";
                    dutyEntries.Add(new ContentPackEntry
                    {
                        PackId = options.PackId,
                        DutyKey = dutyKey,
                        Role = ContentPackRoles.EncounterScript,
                        Variant = "main",
                        RootAlias = ContentPackRoots.BundleRootAlias,
                        Path = relScriptDir,
                        Sha256 = ContentPackPathPolicy.ComputeScriptGroupHash(fileRefs),
                        SourceId = options.SourceId,
                        TerritoryId = scriptTerritory,
                        ScriptDirectory = relScriptDir,
                        Files = fileRefs,
                    });
                }
            }

            // 4) 高难时间轴（duties/<dutyKey>/timeline/{encounter.json, forecast.json?, jobs/<acrId>/{<dutyKey>.job.json, P*.cs}}）
            if (Directory.Exists(timelineDir))
            {
                if (encDoc is null || axisTerritory is not { } territoryId)
                {
                    if (!File.Exists(Path.Combine(timelineDir, "forecast.json"))
                        || Directory.Exists(Path.Combine(timelineDir, "jobs")))
                        throw new InvalidOperationException($"timeline directory 'duties/{dutyKey}/timeline' is missing encounter.json.");

                    AddForecast(options, dutyEntries, dutyKey, timelineDir, ContentPackForecastBinding.ScriptId(dutyKey), scriptTerritory);
                    continue;
                }
                var encRoot = encDoc.RootElement;
                var encounterId = RequiredString(encRoot, "id", relEnc);
                var cfcId = RequiredUInt(encRoot, "contentId", relEnc);
                if (manifestRow is not null
                    && (manifestRow.TerritoryId != territoryId || manifestRow.CfcId != cfcId))
                {
                    throw new InvalidOperationException($"encounter '{relEnc}' (territoryId={territoryId}, contentId={cfcId}) does not match manifest entry '{dutyKey}' (territoryId={manifestRow.TerritoryId}, cfcId={manifestRow.CfcId}).");
                }

                var encInfo = new EncounterInfo(encounterId, dutyKey, territoryId, cfcId, relEnc);
                if (!encounterById.TryAdd(encounterId, encInfo))
                    throw new InvalidOperationException($"duplicate encounterId '{encounterId}'.");
                encounterByDuty[dutyKey] = encInfo;

                var phaseIds = ReadPhaseIds(encRoot, relEnc, out var branchTargets);
                dutyEntries.Add(new ContentPackEntry
                {
                    PackId = options.PackId,
                    DutyKey = dutyKey,
                    Role = ContentPackRoles.EncounterAxis,
                    Variant = encounterId,
                    RootAlias = ContentPackRoots.BundleRootAlias,
                    Path = relEnc,
                    Sha256 = ContentPackPathPolicy.Sha256File(encPath),
                    SourceId = options.SourceId,
                    TerritoryId = territoryId,
                    CfcId = cfcId,
                    EncounterId = encounterId,
                    PhaseIds = phaseIds,
                    BranchTargets = branchTargets,
                });

                // 可选伴随预报（duties/<dutyKey>/timeline/forecast.json）
                AddForecast(options, dutyEntries, dutyKey, timelineDir, encounterId, territoryId);

                var jobsDir = Path.Combine(timelineDir, "jobs");
                if (Directory.Exists(jobsDir))
                {
                    foreach (var acrDir in Directory.EnumerateDirectories(jobsDir)
                                 .Where(d => !IsHiddenOrTemp(Path.GetFileName(d)))
                                 .OrderBy(d => Path.GetFileName(d), StringComparer.Ordinal))
                    {
                        var acrId = Path.GetFileName(acrDir);
                        var jobFiles = EnumerateFiles(acrDir, "*.job.json", recursive: false).ToList();
                        var referencedCs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                        foreach (var jobFile in jobFiles)
                        {
                            var relJob = ToRelative(packRoot, jobFile);
                            using var jDoc = JsonDocument.Parse(File.ReadAllText(jobFile));
                            var jRoot = jDoc.RootElement;
                            var declaredAcr = RequiredString(jRoot, "acrId", relJob);
                            if (!string.Equals(declaredAcr, acrId, StringComparison.OrdinalIgnoreCase))
                                throw new InvalidOperationException($"job axis '{relJob}' acrId '{declaredAcr}' does not match directory '{acrId}'.");
                            var declaredEnc = RequiredString(jRoot, "encounterId", relJob);
                            if (!string.Equals(declaredEnc, encounterId, StringComparison.OrdinalIgnoreCase))
                                throw new InvalidOperationException($"job axis '{relJob}' encounterId '{declaredEnc}' does not match encounter '{encounterId}'.");
                            var encounterHash = RequiredString(jRoot, "encounterHash", relJob);
                            var axisId = TryGetString(jRoot, "id");

                            if (!jRoot.TryGetProperty("scripts", out var scriptsEl) || scriptsEl.ValueKind != JsonValueKind.Array)
                                throw new InvalidOperationException($"job axis '{relJob}' has no scripts[] array.");

                            var foldedFiles = new List<ContentPackFile>();
                            var seenScriptPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            foreach (var item in scriptsEl.EnumerateArray())
                            {
                                if (item.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(item.GetString()))
                                    throw new InvalidOperationException($"job axis '{relJob}' scripts[] contains an empty/non-string entry.");
                                var scriptRel = item.GetString()!.Replace('\\', '/');
                                if (!ContentPackPathPolicy.TryResolveWithinRoot(acrDir, scriptRel, out var scriptFull, out var code, out var msg))
                                    throw new InvalidOperationException($"job axis '{relJob}' script '{scriptRel}' invalid ({code}): {msg}");
                                if (!File.Exists(scriptFull))
                                    throw new InvalidOperationException($"job axis '{relJob}' references missing script '{scriptRel}'.");
                                if (!scriptFull.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                                    throw new InvalidOperationException($"job axis '{relJob}' script '{scriptRel}' must end with .cs.");

                                var bundleRel = ToRelative(packRoot, scriptFull);
                                if (!seenScriptPaths.Add(bundleRel))
                                    continue;
                                referencedCs.Add(bundleRel);
                                var phases = ParsePhases(File.ReadAllText(scriptFull));
                                foldedFiles.Add(new ContentPackFile(
                                    bundleRel,
                                    ContentPackPathPolicy.Sha256File(scriptFull),
                                    phases));
                            }

                            if (foldedFiles.Count == 0)
                                throw new InvalidOperationException($"job axis '{relJob}' must reference at least one script.");

                            foldedFiles.Sort(static (a, b) => string.CompareOrdinal(a.Path, b.Path));
                            dutyEntries.Add(new ContentPackEntry
                            {
                                PackId = options.PackId,
                                DutyKey = dutyKey,
                                Role = ContentPackRoles.JobAxis,
                                Variant = acrId,
                                RootAlias = ContentPackRoots.BundleRootAlias,
                                Path = relJob,
                                Sha256 = ContentPackPathPolicy.Sha256File(jobFile),
                                SourceId = options.SourceId,
                                TerritoryId = territoryId,
                                EncounterId = encounterId,
                                AcrId = acrId,
                                AxisId = axisId,
                                EncounterHash = encounterHash,
                                Files = foldedFiles,
                            });
                        }

                        var allAcrCs = EnumerateFiles(acrDir, "*.cs", recursive: true)
                            .Select(p => ToRelative(packRoot, p))
                            .ToList();
                        var orphans = allAcrCs.Where(p => !referencedCs.Contains(p)).OrderBy(p => p, StringComparer.Ordinal).ToArray();
                        if (orphans.Length > 0)
                            throw new InvalidOperationException($"orphan job script(s) under 'duties/{dutyKey}/timeline/jobs/{acrId}': {string.Join(", ", orphans)}.");
                    }
                }
            }
        }

        // 防御：常规副本条目绝不索引 overworld；官方包单独收集 overworldScript 至 bucket-overworld。
        var allEntries = staticEntries.Concat(dutyEntries).ToList();
        var overworldKeys = LoadOverworldKeys(Path.Combine(packRoot, "global"));
        var seenIdentities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in allEntries)
        {
            var isOfficialOverworldRegistry = isOfficial
                && entry.Role == ContentPackRoles.Static
                && string.Equals(entry.Variant, "overworld/registry", StringComparison.Ordinal)
                && string.Equals(entry.Path, "global/overworld/overworld.json", StringComparison.Ordinal);
            if (!isOfficialOverworldRegistry
                && (entry.Path.StartsWith("global/overworld/", StringComparison.OrdinalIgnoreCase)
                    || entry.Path.StartsWith("duties/overworld/", StringComparison.OrdinalIgnoreCase)
                    || overworldKeys.Contains(entry.DutyKey)))
            {
                throw new InvalidOperationException($"overworld entry '{entry.DutyKey}' ('{entry.Path}') must not be indexed outside official bucket-overworld.");
            }

            if (entry.DutyKey == "@global" && entry.Role != ContentPackRoles.Static)
                throw new InvalidOperationException("reserved '@global' dutyKey is only allowed for role 'static'.");
            if (!seenIdentities.Add($"{entry.DutyKey}\u0000{entry.Role}\u0000{entry.Variant}"))
                throw new InvalidOperationException($"duplicate index identity (dutyKey={entry.DutyKey}, role={entry.Role}, variant={entry.Variant}).");
        }

        var overworldScriptEntries = isOfficial
            ? BuildOfficialOverworldScriptEntries(options, packRoot, globalRoot, seenIdentities)
            : [];

        // ── 拆分 L0 / L1 / L2 Merkle 树 ──
        var entriesByDuty = dutyEntries
            .GroupBy(e => e.DutyKey, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        var highEndDutyKeys = entriesByDuty
            .Where(kv => kv.Value.Any(e => e.Role is ContentPackRoles.EncounterAxis or ContentPackRoles.JobAxis
                || e.Role == ContentPackRoles.Forecast && !ContentPackForecastBinding.IsScriptOnly(e)))
            .Select(kv => kv.Key)
            .OrderBy(k => k, StringComparer.Ordinal)
            .ToList();
        var highEndSet = new HashSet<string>(highEndDutyKeys, StringComparer.OrdinalIgnoreCase);

        var dutyIndexDescriptors = new List<ContentPackDutyIndexDescriptor>();
        var generatedFiles = new List<ContentPackGeneratedIndexFile>();

        // L1 高难副本索引 + L2 (dutyKey, acrId) 职业分片
        foreach (var dutyKey in highEndDutyKeys)
        {
            var group = entriesByDuty[dutyKey];
            var directEntries = group
                .Where(e => e.Role != ContentPackRoles.JobAxis)
                .OrderBy(e => e.Role, StringComparer.Ordinal)
                .ThenBy(e => e.Variant, StringComparer.Ordinal)
                .ThenBy(e => e.RootAlias, StringComparer.Ordinal)
                .ThenBy(e => e.Path, StringComparer.Ordinal)
                .ToList();

            var jobAxisEntries = group
                .Where(e => e.Role == ContentPackRoles.JobAxis)
                .OrderBy(e => e.AcrId ?? e.Variant, StringComparer.Ordinal)
                .ThenBy(e => e.Path, StringComparer.Ordinal)
                .ToList();

            var jobShardDescriptors = new List<ContentPackJobShardDescriptor>();
            foreach (var jobGroup in jobAxisEntries.GroupBy(e => e.AcrId ?? e.Variant, StringComparer.Ordinal))
            {
                var acrId = jobGroup.Key;
                var shardEntries = jobGroup.ToList();
                var shardPath = $"index/timeline/{dutyKey}/{acrId}.shard.json";
                var shardDoc = new ContentPackJobShardDocument
                {
                    PackId = options.PackId,
                    SourceId = options.SourceId,
                    DutyKey = dutyKey,
                    AcrId = acrId,
                    Entries = shardEntries,
                };
                var shardJson = ContentPackIndexCodec.SerializeJobShard(shardDoc);
                var shardSha = ContentPackPathPolicy.Sha256Utf8(shardJson);
                jobShardDescriptors.Add(new ContentPackJobShardDescriptor
                {
                    AcrId = acrId,
                    Path = shardPath,
                    Sha256 = shardSha,
                    EntryCount = shardEntries.Count,
                });
                generatedFiles.Add(new ContentPackGeneratedIndexFile(
                    "jobShard",
                    $"timeline/{dutyKey}/{acrId}",
                    shardPath,
                    shardSha,
                    shardJson,
                    shardEntries));
            }

            jobShardDescriptors.Sort(static (a, b) => string.CompareOrdinal(a.AcrId, b.AcrId));

            encounterByDuty.TryGetValue(dutyKey, out var encInfo);
            manifestByKey.TryGetValue(dutyKey, out var manRow);
            var tid = encInfo?.TerritoryId ?? manRow?.TerritoryId;
            var cfc = encInfo?.CfcId ?? manRow?.CfcId;
            var encId = encInfo?.Id;

            var dutyIndexPath = $"index/duties/{dutyKey}.index.json";
            var dutyIndexDoc = new ContentPackDutyIndexDocument
            {
                PackId = options.PackId,
                SourceId = options.SourceId,
                DutyKey = dutyKey,
                TerritoryId = tid is > 0 ? tid : null,
                CfcId = cfc is > 0 ? cfc : null,
                EncounterId = encId,
                Entries = directEntries,
                JobShards = jobShardDescriptors,
            };
            var dutyIndexJson = ContentPackIndexCodec.SerializeDutyIndex(dutyIndexDoc);
            var dutyIndexSha = ContentPackPathPolicy.Sha256Utf8(dutyIndexJson);

            var allRoles = directEntries.Select(e => e.Role)
                .Concat(jobShardDescriptors.Count > 0 ? [ContentPackRoles.JobAxis] : [])
                .Distinct(StringComparer.Ordinal)
                .OrderBy(r => r, StringComparer.Ordinal)
                .ToArray();

            dutyIndexDescriptors.Add(new ContentPackDutyIndexDescriptor
            {
                DutyKey = dutyKey,
                TerritoryId = dutyIndexDoc.TerritoryId,
                CfcId = dutyIndexDoc.CfcId,
                EncounterId = encId,
                Path = dutyIndexPath,
                Sha256 = dutyIndexSha,
                EntryCount = directEntries.Count,
                JobShardCount = jobShardDescriptors.Count,
                Roles = allRoles,
            });
            generatedFiles.Add(new ContentPackGeneratedIndexFile(
                "duty",
                $"duties/{dutyKey}",
                dutyIndexPath,
                dutyIndexSha,
                dutyIndexJson,
                directEntries));
        }

        // L1 常规副本大版本桶（index/duties/bucket-<exp>.index.json）
        var bucketMap = new Dictionary<string, List<ContentPackEntry>>(StringComparer.Ordinal);
        foreach (var (dutyKey, group) in entriesByDuty)
        {
            if (highEndSet.Contains(dutyKey))
                continue;
            var expansionSlug = NormalizeExpansionSlug(expansionByKey.GetValueOrDefault(dutyKey));
            if (!bucketMap.TryGetValue(expansionSlug, out var list))
            {
                list = [];
                bucketMap[expansionSlug] = list;
            }

            list.AddRange(group);
        }

        var bucketDescriptors = new List<ContentPackDutyBucketDescriptor>();
        foreach (var (expSlug, rawEntries) in bucketMap.OrderBy(kv => $"duties/bucket-{kv.Key}", StringComparer.Ordinal))
        {
            var sortedBucketEntries = rawEntries
                .OrderBy(e => e.DutyKey, StringComparer.Ordinal)
                .ThenBy(e => e.Role, StringComparer.Ordinal)
                .ThenBy(e => e.Variant, StringComparer.Ordinal)
                .ThenBy(e => e.RootAlias, StringComparer.Ordinal)
                .ThenBy(e => e.Path, StringComparer.Ordinal)
                .ToList();
            if (sortedBucketEntries.Count == 0)
                continue;

            var bucketId = $"duties/bucket-{expSlug}";
            var bucketPath = $"index/duties/bucket-{expSlug}.index.json";
            var bucketDoc = new ContentPackDutyBucketDocument
            {
                PackId = options.PackId,
                SourceId = options.SourceId,
                BucketId = bucketId,
                Expansion = expSlug,
                Entries = sortedBucketEntries,
            };
            var bucketJson = ContentPackIndexCodec.SerializeDutyBucket(bucketDoc);
            var bucketSha = ContentPackPathPolicy.Sha256Utf8(bucketJson);

            var roles = sortedBucketEntries
                .Select(e => e.Role)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(r => r, StringComparer.Ordinal)
                .ToArray();
            var dutyKeys = sortedBucketEntries
                .Select(e => e.DutyKey)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(k => k, StringComparer.Ordinal)
                .ToArray();
            var territorySet = new SortedSet<uint>();
            foreach (var entry in sortedBucketEntries)
            {
                if (entry.TerritoryId is > 0)
                    territorySet.Add(entry.TerritoryId.Value);
                if (manifestByKey.TryGetValue(entry.DutyKey, out var manRow) && manRow.TerritoryId > 0)
                    territorySet.Add(manRow.TerritoryId);
            }

            var scriptKeys = sortedBucketEntries
                .Where(e => e.Role == ContentPackRoles.FlowScript && !string.IsNullOrWhiteSpace(e.ScriptKey))
                .Select(e => e.ScriptKey!)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(k => k, StringComparer.Ordinal)
                .ToArray();

            bucketDescriptors.Add(new ContentPackDutyBucketDescriptor
            {
                Id = bucketId,
                Expansion = expSlug,
                Path = bucketPath,
                Sha256 = bucketSha,
                EntryCount = sortedBucketEntries.Count,
                Roles = roles,
                TerritoryIds = territorySet.ToArray(),
                DutyKeys = dutyKeys,
                ScriptKeys = scriptKeys,
            });
            generatedFiles.Add(new ContentPackGeneratedIndexFile(
                "bucket",
                bucketId,
                bucketPath,
                bucketSha,
                bucketJson,
                sortedBucketEntries));
        }

        // L1 官方专用野外分桶（index/duties/bucket-overworld.index.json）
        if (overworldScriptEntries.Count > 0)
        {
            var sortedOverworld = overworldScriptEntries
                .OrderBy(e => e.DutyKey, StringComparer.Ordinal)
                .ThenBy(e => e.Path, StringComparer.Ordinal)
                .ToList();
            const string overworldBucketId = "duties/bucket-overworld";
            const string overworldExpansion = "overworld";
            const string overworldBucketPath = "index/duties/bucket-overworld.index.json";
            var owDoc = new ContentPackDutyBucketDocument
            {
                PackId = options.PackId,
                SourceId = options.SourceId,
                BucketId = overworldBucketId,
                Expansion = overworldExpansion,
                Entries = sortedOverworld,
            };
            var owJson = ContentPackIndexCodec.SerializeDutyBucket(owDoc);
            var owSha = ContentPackPathPolicy.Sha256Utf8(owJson);
            var owDutyKeys = sortedOverworld
                .Select(e => e.DutyKey)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(k => k, StringComparer.Ordinal)
                .ToArray();

            bucketDescriptors.Add(new ContentPackDutyBucketDescriptor
            {
                Id = overworldBucketId,
                Expansion = overworldExpansion,
                Path = overworldBucketPath,
                Sha256 = owSha,
                EntryCount = sortedOverworld.Count,
                Roles = [ContentPackRoles.OverworldScript],
                TerritoryIds = [],
                DutyKeys = owDutyKeys,
                ScriptKeys = [],
            });
            bucketDescriptors.Sort(static (a, b) => string.CompareOrdinal(a.Id, b.Id));
            generatedFiles.Add(new ContentPackGeneratedIndexFile(
                "bucket",
                overworldBucketId,
                overworldBucketPath,
                owSha,
                owJson,
                sortedOverworld));
        }

        generatedFiles.Sort(static (a, b) => string.CompareOrdinal(a.Path, b.Path));

        return new ContentPackIndexDocument
        {
            PackId = options.PackId,
            Origin = options.Origin,
            SourceId = options.SourceId,
            Version = options.Version,
            Priority = options.Priority,
            Static = staticEntries,
            DutyIndexes = dutyIndexDescriptors,
            DutyBuckets = bucketDescriptors,
            IndexFiles = generatedFiles,
        };
    }

    internal static string NormalizeExpansionSlug(string? expansion) =>
        expansion?.Trim() switch
        {
            "RealmReborn" => "arr",
            "Heavensward" => "hw",
            "Stormblood" => "sb",
            "Shadowbringers" => "shb",
            "Endwalker" => "ew",
            "Dawntrail" => "dt",
            _ => "global",
        };

    private static void ReadManifest(
        string manifestPath,
        Dictionary<string, ManifestRow> byKey,
        Dictionary<uint, ManifestRow> byTerritory,
        Dictionary<uint, ManifestRow> byCfc)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(manifestPath));
        if (!document.RootElement.TryGetProperty("entries", out var array) || array.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException("global/duties/manifest.json has no entries[] array.");
        foreach (var item in array.EnumerateArray())
        {
            var dutyKey = RequiredString(item, "dutyKey", "global/duties/manifest.json");
            var territoryId = RequiredUInt(item, "territoryId", $"manifest.json#{dutyKey}");
            var cfcId = RequiredUInt(item, "contentFinderConditionId", $"manifest.json#{dutyKey}");
            var row = new ManifestRow(
                dutyKey,
                territoryId,
                cfcId,
                TryGetString(item, "strategiesFile"),
                TryGetString(item, "waymarksFile"),
                item.TryGetProperty("hasCustomScript", out var flag) && flag.ValueKind == JsonValueKind.True);
            if (!byKey.TryAdd(dutyKey, row))
                throw new InvalidOperationException($"duplicate manifest dutyKey '{dutyKey}'.");
            if (!byTerritory.TryAdd(territoryId, row))
                throw new InvalidOperationException($"duplicate manifest territoryId {territoryId}.");
            if (!byCfc.TryAdd(cfcId, row))
                throw new InvalidOperationException($"duplicate manifest contentFinderConditionId {cfcId}.");
        }
    }

    private static void ReadMetadataExpansions(string metadataPath, Dictionary<string, string> expansionByKey)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(metadataPath));
        if (!document.RootElement.TryGetProperty("duties", out var array) || array.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException("global/duties/metadata.json has no duties[] array.");
        foreach (var item in array.EnumerateArray())
        {
            var dutyKey = TryGetString(item, "dutyKey");
            if (string.IsNullOrWhiteSpace(dutyKey))
                continue;
            var expansion = TryGetString(item, "expansion");
            if (!string.IsNullOrWhiteSpace(expansion))
                expansionByKey[dutyKey] = expansion;
        }
    }

    private static List<ContentPackEntry> BuildOfficialOverworldScriptEntries(
        ContentPackIndexOptions options,
        string packRoot,
        string globalRoot,
        HashSet<string> seenIdentities)
    {
        var registryPath = Path.Combine(globalRoot, "overworld", "overworld.json");
        var scriptsRoot = Path.Combine(globalRoot, "overworld", "scripts");
        var entries = new List<ContentPackEntry>();
        if (!File.Exists(registryPath))
            return entries;

        using var doc = JsonDocument.Parse(File.ReadAllText(registryPath));
        if (doc.RootElement.ValueKind != JsonValueKind.Object
            || !doc.RootElement.TryGetProperty("entries", out var arr)
            || arr.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("global/overworld/overworld.json has no entries[] array.");
        }

        var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenDataIds = new HashSet<uint>();
        foreach (var item in arr.EnumerateArray())
        {
            var entryKey = RequiredString(item, "entryKey", "global/overworld/overworld.json");
            var dataId = RequiredUInt(item, "dataId", $"overworld.json#{entryKey}");
            if (dataId == 0u)
                throw new InvalidOperationException($"overworld.json entry '{entryKey}' must have dataId > 0.");
            var maturity = RequiredString(item, "maturity", $"overworld.json#{entryKey}");
            if (maturity is not ("Verified" or "Contributed" or "WIP"))
                throw new InvalidOperationException($"overworld.json entry '{entryKey}' has invalid maturity '{maturity}'.");
            var category = ParseOverworldCategory(entryKey);
            if (category is null)
                throw new InvalidOperationException($"overworld.json entry '{entryKey}' has unrecognized category prefix.");
            if (!seenKeys.Add(entryKey))
                throw new InvalidOperationException($"duplicate entryKey '{entryKey}' in global/overworld/overworld.json.");
            if (!seenDataIds.Add(dataId))
                throw new InvalidOperationException($"duplicate dataId {dataId} in global/overworld/overworld.json.");
            if (!seenIdentities.Add($"{entryKey}\u0000{ContentPackRoles.OverworldScript}\u0000main"))
                throw new InvalidOperationException($"overworldScript '{entryKey}' collides with an existing pack identity.");

            var scriptDir = Path.Combine(scriptsRoot, entryKey);
            if (!Directory.Exists(scriptDir))
                throw new InvalidOperationException($"overworld script directory 'global/overworld/scripts/{entryKey}' not found.");

            var csFiles = EnumerateFiles(scriptDir, "*.cs", recursive: true)
                .OrderBy(p => Path.GetFileName(p), StringComparer.Ordinal)
                .ThenBy(p => p, StringComparer.Ordinal)
                .ToList();
            if (csFiles.Count == 0)
                throw new InvalidOperationException($"overworld script directory 'global/overworld/scripts/{entryKey}' contains no .cs files.");

            var relScriptDir = $"global/overworld/scripts/{entryKey}";
            var fileRefs = csFiles
                .Select(p => new ContentPackFile(
                    $"{relScriptDir}/{Path.GetRelativePath(scriptDir, p).Replace('\\', '/')}",
                    ContentPackPathPolicy.Sha256File(p)))
                .OrderBy(f => f.Path, StringComparer.Ordinal)
                .ToList();

            entries.Add(new ContentPackEntry
            {
                PackId = options.PackId,
                DutyKey = entryKey,
                Role = ContentPackRoles.OverworldScript,
                Variant = "main",
                RootAlias = ContentPackRoots.BundleRootAlias,
                Path = relScriptDir,
                Sha256 = ContentPackPathPolicy.ComputeScriptGroupHash(fileRefs),
                SourceId = options.SourceId,
                ScriptDirectory = relScriptDir,
                DataId = dataId,
                OverworldCategory = category,
                Maturity = maturity,
                Files = fileRefs,
            });
        }

        if (Directory.Exists(scriptsRoot))
        {
            var orphans = Directory.EnumerateDirectories(scriptsRoot)
                .Select(Path.GetFileName)
                .Where(name => !string.IsNullOrEmpty(name) && !IsHiddenOrTemp(name) && !seenKeys.Contains(name!))
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToArray();
            if (orphans.Length > 0)
                throw new InvalidOperationException($"orphan overworld script director(y/ies) under 'global/overworld/scripts': {string.Join(", ", orphans)}.");
        }

        _ = packRoot;
        return entries;
    }

    private static string? ParseOverworldCategory(string entryKey)
    {
        if (entryKey.StartsWith("fate_", StringComparison.OrdinalIgnoreCase)) return "fate";
        if (entryKey.StartsWith("hunt_", StringComparison.OrdinalIgnoreCase)) return "hunt";
        if (entryKey.StartsWith("quest_", StringComparison.OrdinalIgnoreCase)) return "quest";
        if (entryKey.StartsWith("goldsaucer_", StringComparison.OrdinalIgnoreCase)) return "goldsaucer";
        if (entryKey.StartsWith("removed_", StringComparison.OrdinalIgnoreCase)) return "removed";
        return null;
    }

    private static HashSet<string> LoadOverworldKeys(string globalRoot)
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var registry = Path.Combine(globalRoot, "overworld", "overworld.json");
        if (!File.Exists(registry))
            return keys;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(registry));
            if (doc.RootElement.TryGetProperty("entries", out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in arr.EnumerateArray())
                {
                    var key = TryGetString(item, "entryKey");
                    if (!string.IsNullOrWhiteSpace(key))
                        keys.Add(key);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
        }

        return keys;
    }

    private static List<string> ReadPhaseIds(JsonElement root, string label, out List<string> branchTargets)
    {
        var phaseIds = new List<string>();
        var branches = new SortedSet<string>(StringComparer.Ordinal);
        if (root.TryGetProperty("schedule", out var schedule)
            && schedule.TryGetProperty("phaseGraph", out var graph)
            && graph.TryGetProperty("phases", out var phases)
            && phases.ValueKind == JsonValueKind.Array)
        {
            foreach (var phase in phases.EnumerateArray())
            {
                var id = TryGetString(phase, "id");
                if (string.IsNullOrWhiteSpace(id))
                    throw new InvalidOperationException($"encounter '{label}' phase without id.");
                phaseIds.Add(id!);
                if (phase.TryGetProperty("transitions", out var transitions) && transitions.ValueKind == JsonValueKind.Array)
                {
                    foreach (var transition in transitions.EnumerateArray())
                    {
                        var target = TryGetString(transition, "targetPhaseId");
                        if (!string.IsNullOrWhiteSpace(target))
                            branches.Add(target!);
                    }
                }
            }
        }

        if (phaseIds.Count == 0)
            throw new InvalidOperationException($"encounter '{label}' has no phaseGraph.phases[].");
        branchTargets = branches.ToList();
        return phaseIds;
    }

    private static IReadOnlyList<string> ParsePhases(string source)
    {
        var constants = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match match in Regex.Matches(source, "const\\s+string\\s+(\\w+)\\s*=\\s*\"([^\"]*)\""))
            constants[match.Groups[1].Value] = match.Groups[2].Value;

        var result = new List<string>();
        foreach (Match match in Regex.Matches(source, "Phases\\s*\\(([^)]*)\\)"))
        {
            foreach (var raw in match.Groups[1].Value.Split(','))
            {
                var arg = raw.Trim();
                string? value = null;
                var literal = Regex.Match(arg, "^\"([^\"]*)\"$");
                if (literal.Success)
                    value = literal.Groups[1].Value;
                else if (constants.TryGetValue(arg, out var constant))
                    value = constant;
                if (!string.IsNullOrWhiteSpace(value) && !result.Contains(value, StringComparer.Ordinal))
                    result.Add(value);
            }
        }

        return result;
    }

    private static void AddForecast(ContentPackIndexOptions options, List<ContentPackEntry> dutyEntries,
        string dutyKey, string timelineDir, string encounterId, uint? territoryId)
    {
        var forecastPath = Path.Combine(timelineDir, "forecast.json");
        if (File.Exists(forecastPath))
        {
            var relForecast = $"duties/{dutyKey}/timeline/forecast.json";
            using var fDoc = JsonDocument.Parse(File.ReadAllText(forecastPath));
            var fRoot = fDoc.RootElement;
            if (TryGetString(fRoot, "dutyKey") is { Length: > 0 } fDuty && !string.Equals(fDuty, dutyKey, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"forecast '{relForecast}' dutyKey '{fDuty}' does not match '{dutyKey}'.");
            if (TryGetString(fRoot, "encounterId") is { Length: > 0 } fEnc && !string.Equals(fEnc, encounterId, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"forecast '{relForecast}' encounterId '{fEnc}' does not match '{encounterId}'.");
            var forecastHash = TryGetString(fRoot, "encounterHash");
            if (string.IsNullOrWhiteSpace(forecastHash))
                throw new InvalidOperationException($"forecast '{relForecast}' is missing encounterHash.");

            dutyEntries.Add(new ContentPackEntry
            {
                PackId = options.PackId,
                DutyKey = dutyKey,
                Role = ContentPackRoles.Forecast,
                TerritoryId = territoryId,
                Variant = encounterId,
                RootAlias = ContentPackRoots.BundleRootAlias,
                Path = relForecast,
                Sha256 = ContentPackPathPolicy.Sha256File(forecastPath),
                SourceId = options.SourceId,
                EncounterId = encounterId,
                EncounterHash = forecastHash,
                StrategyId = TryGetString(fRoot, "strategyId"),
            });
        }
    }

    internal static IReadOnlyList<ContentPackFile> CollectScriptFiles(string root, string directory) =>
        EnumerateFiles(directory, "*.cs", recursive: true)
            .Select(p => new ContentPackFile(ToRelative(root, p), ContentPackPathPolicy.Sha256File(p)))
            .OrderBy(f => f.Path, StringComparer.Ordinal)
            .ToList();

    private static bool IsHiddenOrTemp(string segment) =>
        segment.StartsWith('.')
        || segment.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
        || segment.Contains(".tmp-", StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<string> EnumerateFiles(string directory, string pattern, bool recursive)
    {
        if (!Directory.Exists(directory))
            return [];
        var options = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
        return Directory.EnumerateFiles(directory, pattern, options)
            .Where(p => !Path.GetRelativePath(directory, p)
                .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Any(IsHiddenOrTemp))
            .OrderBy(p => p, StringComparer.Ordinal);
    }

    private static string ToRelative(string root, string fullPath)
    {
        var relative = Path.GetRelativePath(Path.GetFullPath(root), Path.GetFullPath(fullPath)).Replace('\\', '/');
        if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative))
            throw new InvalidOperationException($"path '{fullPath}' escapes root '{root}'.");
        return relative;
    }

    private static string RequiredString(JsonElement element, string name, string label)
    {
        var value = TryGetString(element, name);
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidOperationException($"'{label}' is missing required string '{name}'.");
        return value!;
    }

    private static uint RequiredUInt(JsonElement element, string name, string label)
    {
        var value = TryGetUInt(element, name);
        if (value is null)
            throw new InvalidOperationException($"'{label}' is missing required integer '{name}'.");
        return value.Value;
    }

    private static string? TryGetString(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static uint? TryGetUInt(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number)
            return null;
        return value.TryGetUInt32(out var result) ? result : null;
    }

    private static int? TryGetInt(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number)
            return null;
        return value.TryGetInt32(out var result) ? result : null;
    }
}
