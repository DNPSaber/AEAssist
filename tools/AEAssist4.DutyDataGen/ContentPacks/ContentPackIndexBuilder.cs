using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AEAssist4.DutyDataGen.ContentPacks;

/// <summary>
/// 全量 bundle 索引生成器：只读唯一包根 <c>data/packs/_official</c> 下的 <c>duties/</c> 与 <c>timeline/</c>，
/// 生成确定性 <c>pack.json</c> 文档（旧根 <c>data/duties</c> 与 <c>acr/config/timelines/_baseline</c> 已删除）。
/// 输出完全确定：无时间戳/绝对路径，条目与文件均按序数排序，SHA-256 由文件内容计算，多文件编译组用统一聚合哈希。
/// 野外（overworld/**）按 S0a 结论故意不进入索引（物理保留在包内，不激活）。
/// </summary>
internal static class ContentPackIndexBuilder
{
    private sealed record ManifestRow(
        string DutyKey,
        uint TerritoryId,
        uint CfcId,
        string? StrategiesFile,
        string? WaymarksFile,
        bool HasCustomScript);

    private sealed record EncounterInfo(string Id, string DutyKey, uint TerritoryId, uint CfcId, string Tier, string RelativePath);

    private sealed record FlowInfo(string DutyKey, uint TerritoryId, uint CfcId, string RelativePath, IReadOnlyList<ContentPackFlowNode> Nodes);

    private sealed record JobScriptInfo(string DutyKey, string EncounterId, string AcrId, string RelativePath, string RootAlias, string Path, string FullPath, string Variant, IReadOnlyList<string> Phases);

    /// <summary>一个逻辑文件的来源：恒为包根下的 bundle 副本（旧根已删除）。</summary>
    private sealed record SourceLocation(string FullPath, string RootAlias, string Path);

    /// <summary>从唯一包根构建完整索引文档；任何源数据不一致都抛出 <see cref="InvalidOperationException"/> 使生成失败。</summary>
    public static ContentPackIndexDocument Build(ContentPackIndexOptions options)
    {
        var packRoot = Path.GetFullPath(options.PackDirectory);
        var dutiesRoot = Path.Combine(packRoot, "duties");
        var timelineRoot = Path.Combine(packRoot, "timeline");
        var entries = new List<ContentPackIndexEntry>();

        // 全量 bundle 布局：所有内容均位于 <packDir>/<duties|timeline>/<相对路径>，根别名恒为 bundle。
        SourceLocation LocateFile(string rootAlias, string oldRelativePath)
        {
            var normalized = oldRelativePath.Replace('\\', '/');
            var bundleRelative = $"{rootAlias}/{normalized}";
            return new SourceLocation(Path.Combine(packRoot, bundleRelative.Replace('/', Path.DirectorySeparatorChar)), ContentPackSchema.BundleRootAlias, bundleRelative);
        }

        SourceLocation LocateDirectory(string rootAlias, string oldRelativePath)
        {
            var normalized = oldRelativePath.Replace('\\', '/');
            var bundleRelative = $"{rootAlias}/{normalized}";
            return new SourceLocation(Path.Combine(packRoot, bundleRelative.Replace('/', Path.DirectorySeparatorChar)), ContentPackSchema.BundleRootAlias, bundleRelative);
        }

        var manifestSource = LocateFile(ContentPackSchema.DutiesRootAlias, "manifest.json");
        if (!File.Exists(manifestSource.FullPath))
            throw new InvalidOperationException($"manifest.json not found under '{dutiesRoot}' (or bundle '{packRoot}').");
        var metadataSource = LocateFile(ContentPackSchema.DutiesRootAlias, "metadata/duties.json");
        if (!File.Exists(metadataSource.FullPath))
            throw new InvalidOperationException($"metadata/duties.json not found under '{dutiesRoot}' (or bundle '{packRoot}').");
        var manifestPath = manifestSource.FullPath;

        var manifest = ReadManifest(manifestPath, out var byKey, out var byTerritory, out var byCfc);

        // ── 副本轴 + 可选预报 ──
        var encounterBySlug = new Dictionary<string, EncounterInfo>(StringComparer.OrdinalIgnoreCase);
        var canonicalToEncounter = new Dictionary<string, EncounterInfo>(StringComparer.OrdinalIgnoreCase);
        var encounterDir = Path.Combine(timelineRoot, "encounters");
        foreach (var file in EnumerateFiles(encounterDir, "*.encounter.json", recursive: true))
        {
            var relative = ToRelative(timelineRoot, file);
            var axisSource = LocateFile(ContentPackSchema.TimelineRootAlias, relative);
            var tier = Path.GetFileName(Path.GetDirectoryName(file)!)!;
            using var document = JsonDocument.Parse(File.ReadAllText(axisSource.FullPath));
            var root = document.RootElement;
            var id = RequiredString(root, "id", relative);
            var territoryId = RequiredUInt(root, "territoryId", relative);
            var cfcId = RequiredUInt(root, "contentId", relative);
            var byTerritoryMatch = byTerritory.TryGetValue(territoryId, out var m1) ? m1 : null;
            var byCfcMatch = byCfc.TryGetValue(cfcId, out var m2) ? m2 : null;
            if (byTerritoryMatch is null || byCfcMatch is null || !string.Equals(byTerritoryMatch.DutyKey, byCfcMatch.DutyKey, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"encounter '{id}' (territoryId={territoryId}, cfcId={cfcId}) does not resolve uniquely to one manifest dutyKey.");
            var dutyKey = byTerritoryMatch.DutyKey;
            if (!encounterBySlug.TryAdd(id, new EncounterInfo(id, dutyKey, territoryId, cfcId, tier, relative)))
                throw new InvalidOperationException($"duplicate encounterId '{id}'.");
            if (!canonicalToEncounter.TryAdd(dutyKey, new EncounterInfo(id, dutyKey, territoryId, cfcId, tier, relative)))
                throw new InvalidOperationException($"multiple encounter axes resolve to dutyKey '{dutyKey}'.");

            var phaseIds = ReadPhaseIds(root, relative, out var branchTargets);
            entries.Add(new ContentPackIndexEntry
            {
                DutyKey = dutyKey,
                Role = ContentPackRoleIds.EncounterAxis,
                Variant = id,
                Root = axisSource.RootAlias,
                Path = axisSource.Path,
                Sha256 = ContentPackPathHelpers.FileSha256(axisSource.FullPath),
                SourceId = options.SourceId,
                EncounterId = id,
                TerritoryId = territoryId,
                CfcId = cfcId,
                PhaseIds = phaseIds,
                BranchTargets = branchTargets,
            });

            // 可选预报：同目录同名 <slug>.forecast.json；不存在则 0 条，不伪造。
            var forecastFile = Path.Combine(Path.GetDirectoryName(file)!, $"{id}.forecast.json");
            var forecastSource = LocateFile(ContentPackSchema.TimelineRootAlias, ToRelative(timelineRoot, forecastFile));
            if (File.Exists(forecastSource.FullPath))
            {
                var forecastRelative = forecastSource.Path;
                using var forecastDoc = JsonDocument.Parse(File.ReadAllText(forecastSource.FullPath));
                var froot = forecastDoc.RootElement;
                if (TryGetString(froot, "dutyKey") is { Length: > 0 } forecastDuty && !string.Equals(forecastDuty, dutyKey, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"forecast '{forecastRelative}' dutyKey '{forecastDuty}' does not match canonical dutyKey '{dutyKey}'.");
                if (TryGetString(froot, "encounterId") is { Length: > 0 } forecastEncounter && !string.Equals(forecastEncounter, id, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"forecast '{forecastRelative}' encounterId '{forecastEncounter}' does not match '{id}'.");
                var forecastHash = TryGetString(froot, "encounterHash");
                if (string.IsNullOrWhiteSpace(forecastHash))
                    throw new InvalidOperationException($"forecast '{forecastRelative}' is missing encounterHash.");
                entries.Add(new ContentPackIndexEntry
                {
                    DutyKey = dutyKey,
                    Role = ContentPackRoleIds.Forecast,
                    Variant = id,
                    Root = forecastSource.RootAlias,
                    Path = forecastRelative,
                    Sha256 = ContentPackPathHelpers.FileSha256(forecastSource.FullPath),
                    SourceId = options.SourceId,
                    EncounterId = id,
                    EncounterHash = forecastHash,
                    StrategyId = TryGetString(froot, "strategyId"),
                });
            }
        }

        // ── 职业轴 + 职业脚本 ──
        var jobDir = Path.Combine(timelineRoot, "jobs");
        var jobScripts = new Dictionary<string, JobScriptInfo>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(jobDir))
        {
            foreach (var file in EnumerateFiles(jobDir, "*.job.json", recursive: true))
            {
                var relative = ToRelative(timelineRoot, file);
                var axisSource = LocateFile(ContentPackSchema.TimelineRootAlias, relative);
                using var document = JsonDocument.Parse(File.ReadAllText(axisSource.FullPath));
                var root = document.RootElement;
                var acrId = Path.GetFileName(Path.GetDirectoryName(file)!)!;
                var encounterId = RequiredString(root, "encounterId", relative);
                if (!encounterBySlug.TryGetValue(encounterId, out var encounter))
                    throw new InvalidOperationException($"job axis '{relative}' references unknown encounterId '{encounterId}'.");
                var declaredAcr = TryGetString(root, "acrId");
                if (!string.Equals(declaredAcr, acrId, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"job axis '{relative}' acrId '{declaredAcr}' does not match directory '{acrId}'.");
                var encounterHash = RequiredString(root, "encounterHash", relative);
                var axisId = TryGetString(root, "id");
                var scriptPaths = new List<string>();
                if (!root.TryGetProperty("scripts", out var scriptsElement) || scriptsElement.ValueKind != JsonValueKind.Array)
                    throw new InvalidOperationException($"job axis '{relative}' has no scripts[] array.");
                foreach (var item in scriptsElement.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(item.GetString()))
                        throw new InvalidOperationException($"job axis '{relative}' scripts[] contains an empty/non-string entry.");
                    var scriptRel = item.GetString()!.Replace('\\', '/');
                    var scriptFull = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, scriptRel));
                    var scriptRelative = ToRelative(timelineRoot, scriptFull);
                    var scriptSource = LocateFile(ContentPackSchema.TimelineRootAlias, scriptRelative);
                    if (!File.Exists(scriptSource.FullPath))
                        throw new InvalidOperationException($"job axis '{relative}' references missing script '{scriptRel}'.");
                    if (!scriptPaths.Contains(scriptSource.Path, StringComparer.OrdinalIgnoreCase))
                        scriptPaths.Add(scriptSource.Path);
                    if (!jobScripts.ContainsKey(scriptRelative))
                    {
                        var fileStem = Path.GetFileNameWithoutExtension(scriptSource.FullPath);
                        jobScripts[scriptRelative] = new JobScriptInfo(
                            encounter.DutyKey,
                            encounterId,
                            acrId,
                            scriptRelative,
                            scriptSource.RootAlias,
                            scriptSource.Path,
                            scriptSource.FullPath,
                            $"{acrId}/{fileStem}",
                            ParsePhases(File.ReadAllText(scriptSource.FullPath)));
                    }
                }

                entries.Add(new ContentPackIndexEntry
                {
                    DutyKey = encounter.DutyKey,
                    Role = ContentPackRoleIds.JobAxis,
                    Variant = acrId,
                    Root = axisSource.RootAlias,
                    Path = axisSource.Path,
                    Sha256 = ContentPackPathHelpers.FileSha256(axisSource.FullPath),
                    SourceId = options.SourceId,
                    EncounterId = encounterId,
                    AcrId = acrId,
                    AxisId = axisId,
                    EncounterHash = encounterHash,
                    TerritoryId = encounter.TerritoryId,
                    Scripts = scriptPaths,
                });
            }

            var allJobCs = EnumerateFiles(jobDir, "*.cs", recursive: true)
                .Select(p => ToRelative(timelineRoot, p))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var orphan = allJobCs.Where(p => !jobScripts.ContainsKey(p)).OrderBy(p => p, StringComparer.Ordinal).ToArray();
            if (orphan.Length > 0)
                throw new InvalidOperationException($"job scripts not referenced by any jobAxis scripts[]: {string.Join(", ", orphan)}.");
        }

        foreach (var script in jobScripts.Values.OrderBy(s => s.RelativePath, StringComparer.Ordinal))
        {
            entries.Add(new ContentPackIndexEntry
            {
                DutyKey = script.DutyKey,
                Role = ContentPackRoleIds.JobScript,
                Variant = script.Variant,
                Root = script.RootAlias,
                Path = script.Path,
                Sha256 = ContentPackPathHelpers.FileSha256(script.FullPath),
                SourceId = options.SourceId,
                EncounterId = script.EncounterId,
                AcrId = script.AcrId,
                PhaseIds = script.Phases,
            });
        }

        // ── 机制脚本编译组（scripts/<dutyKey>/，按文件名 Ordinal 排序） ──
        var scriptsRoot = Path.Combine(dutiesRoot, "scripts");
        if (Directory.Exists(scriptsRoot))
        {
            foreach (var directory in Directory.EnumerateDirectories(scriptsRoot)
                         .Where(d => !Path.GetFileName(d).StartsWith('.'))
                         .OrderBy(d => d, StringComparer.Ordinal))
            {
                var dutyKey = Path.GetFileName(directory);
                var relativeDir = ToRelative(dutiesRoot, directory);
                var dirSource = LocateDirectory(ContentPackSchema.DutiesRootAlias, relativeDir);
                var files = EnumerateFiles(dirSource.FullPath, "*.cs", recursive: true)
                    .OrderBy(p => Path.GetFileName(p), StringComparer.Ordinal)
                    .ThenBy(p => p, StringComparer.Ordinal)
                    .ToList();
                if (files.Count == 0)
                    continue;
                var fileRefs = files
                    .Select(p => new ContentPackFileRef(
                        $"{dirSource.Path}/{Path.GetRelativePath(dirSource.FullPath, p).Replace('\\', '/')}",
                        ContentPackPathHelpers.FileSha256(p)))
                    .ToList();
                entries.Add(new ContentPackIndexEntry
                {
                    DutyKey = dutyKey,
                    Role = ContentPackRoleIds.EncounterScript,
                    Variant = "main",
                    Root = dirSource.RootAlias,
                    Path = dirSource.Path,
                    Sha256 = ContentPackPathHelpers.ComputeScriptGroupHash(fileRefs),
                    SourceId = options.SourceId,
                    ScriptDirectory = dirSource.Path,
                    Files = fileRefs,
                });
            }
        }

        // ── 流程 + 流程脚本 ──
        var flowInfos = new List<FlowInfo>();
        var flowFiles = EnumerateFiles(Path.Combine(dutiesRoot, "flows"), "*.flow.json", recursive: false)
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToList();
        foreach (var file in flowFiles)
        {
            var relative = ToRelative(dutiesRoot, file);
            var flowSource = LocateFile(ContentPackSchema.DutiesRootAlias, relative);
            using var document = JsonDocument.Parse(File.ReadAllText(flowSource.FullPath));
            var root = document.RootElement;
            var territoryId = RequiredUInt(root, "territoryId", relative);
            var internalDuty = RequiredString(root, "dutyKey", relative);
            if (!byTerritory.TryGetValue(territoryId, out var manifestRow))
                throw new InvalidOperationException($"flow '{relative}' territoryId {territoryId} is not in manifest.");
            if (!string.Equals(manifestRow.DutyKey, internalDuty, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"flow '{relative}' dutyKey '{internalDuty}' does not match manifest dutyKey '{manifestRow.DutyKey}' for territoryId {territoryId}.");
            var cfcId = TryGetUInt(root, "contentFinderConditionId") ?? manifestRow.CfcId;
            if (cfcId != manifestRow.CfcId)
                throw new InvalidOperationException($"flow '{relative}' cfcId {cfcId} does not match manifest cfcId {manifestRow.CfcId}.");
            var nodes = new List<ContentPackFlowNode>();
            if (root.TryGetProperty("nodes", out var nodesElement) && nodesElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var node in nodesElement.EnumerateArray())
                {
                    var scriptKey = TryGetString(node, "scriptKey");
                    var scriptStep = TryGetString(node, "scriptStep");
                    if (string.IsNullOrWhiteSpace(scriptKey) && string.IsNullOrWhiteSpace(scriptStep))
                        continue;
                    var nodeId = RequiredString(node, "id", $"{relative}#nodes");
                    if (string.IsNullOrWhiteSpace(scriptKey) || string.IsNullOrWhiteSpace(scriptStep))
                        throw new InvalidOperationException($"flow '{relative}' node '{nodeId}' requires both scriptKey and scriptStep.");
                    var timeout = TryGetInt(node, "scriptTimeoutSec");
                    if (timeout is null or <= 0)
                        throw new InvalidOperationException($"flow '{relative}' node '{nodeId}' is missing scriptTimeoutSec > 0 (timeout branch).");
                    nodes.Add(new ContentPackFlowNode(nodeId, scriptKey!, scriptStep!, timeout));
                }
            }

            flowInfos.Add(new FlowInfo(manifestRow.DutyKey, territoryId, cfcId, relative, nodes));
            entries.Add(new ContentPackIndexEntry
            {
                DutyKey = manifestRow.DutyKey,
                Role = ContentPackRoleIds.Flow,
                Variant = "default",
                Root = flowSource.RootAlias,
                Path = flowSource.Path,
                Sha256 = ContentPackPathHelpers.FileSha256(flowSource.FullPath),
                SourceId = options.SourceId,
                TerritoryId = territoryId,
                CfcId = cfcId,
                ScriptKey = nodes.Count > 0 ? string.Join(",", nodes.Select(n => n.ScriptKey).Distinct(StringComparer.Ordinal)) : null,
                ScriptNodes = nodes,
            });
        }

        var flowScriptFiles = EnumerateFiles(Path.Combine(dutiesRoot, "flow-scripts"), "*.cs", recursive: false)
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToList();
        var referencedScriptKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in flowScriptFiles)
        {
            var scriptKey = Path.GetFileNameWithoutExtension(file);
            var flowScriptSource = LocateFile(ContentPackSchema.DutiesRootAlias, ToRelative(dutiesRoot, file));
            var matchingFlows = flowInfos.Where(f => f.Nodes.Any(n => string.Equals(n.ScriptKey, scriptKey, StringComparison.OrdinalIgnoreCase))).ToList();
            if (matchingFlows.Count == 0)
                throw new InvalidOperationException($"flow script '{ToRelative(dutiesRoot, file)}' is not referenced by any flow Script node.");
            var dutyKeys = matchingFlows.Select(f => f.DutyKey).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (dutyKeys.Count != 1)
                throw new InvalidOperationException($"flow script '{scriptKey}' is referenced by flows with multiple dutyKeys: {string.Join(", ", dutyKeys)}.");
            var steps = new List<string>();
            foreach (var flow in matchingFlows.OrderBy(f => f.RelativePath, StringComparer.Ordinal))
            {
                foreach (var node in flow.Nodes.Where(n => string.Equals(n.ScriptKey, scriptKey, StringComparison.OrdinalIgnoreCase)))
                {
                    if (!steps.Contains(node.ScriptStep, StringComparer.Ordinal))
                        steps.Add(node.ScriptStep);
                }
            }

            var source = File.ReadAllText(flowScriptSource.FullPath);
            referencedScriptKeys.Add(scriptKey);
            entries.Add(new ContentPackIndexEntry
            {
                DutyKey = dutyKeys[0],
                Role = ContentPackRoleIds.FlowScript,
                Variant = scriptKey,
                Root = flowScriptSource.RootAlias,
                Path = flowScriptSource.Path,
                Sha256 = ContentPackPathHelpers.FileSha256(flowScriptSource.FullPath),
                SourceId = options.SourceId,
                TerritoryId = matchingFlows[0].TerritoryId,
                ScriptKey = scriptKey,
                ScriptStep = steps.Count == 1 ? steps[0] : null,
                ScriptSteps = steps,
                UnknownStepResult = source.Contains("DutyFlowScriptResult.Fail", StringComparison.Ordinal) ? "fail" : "unknown",
            });
        }

        foreach (var flowKey in flowInfos.SelectMany(f => f.Nodes).Select(n => n.ScriptKey).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!referencedScriptKeys.Contains(flowKey))
                throw new InvalidOperationException($"flow Script node references missing flow-script '{flowKey}'.");
        }

        // ── 攻略/标点预设：只索引 manifest 绑定的 13 份有内容预设；24 份空脚手架不进入（不激活） ──
        foreach (var row in manifest.OrderBy(r => r.DutyKey, StringComparer.Ordinal))
        {
            if (!string.IsNullOrWhiteSpace(row.StrategiesFile))
            {
                var relative = row.StrategiesFile.Replace('\\', '/');
                var presetSource = LocateFile(ContentPackSchema.DutiesRootAlias, relative);
                var full = presetSource.FullPath;
                if (!File.Exists(full))
                    throw new InvalidOperationException($"manifest strategiesFile '{relative}' not found for dutyKey '{row.DutyKey}'.");
                var sha = ContentPackPathHelpers.FileSha256(full);
                using var document = JsonDocument.Parse(File.ReadAllText(full));
                if (!document.RootElement.TryGetProperty("strategies", out var array) || array.ValueKind != JsonValueKind.Array)
                    throw new InvalidOperationException($"strategies file '{relative}' has no strategies[] array.");
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var item in array.EnumerateArray())
                {
                    var strategyId = RequiredString(item, "strategyId", relative);
                    if (!seen.Add(strategyId))
                        throw new InvalidOperationException($"duplicate strategyId '{strategyId}' in '{relative}'.");
                    entries.Add(new ContentPackIndexEntry
                    {
                        DutyKey = row.DutyKey,
                        Role = ContentPackRoleIds.Strategy,
                        Variant = strategyId,
                        Root = presetSource.RootAlias,
                        Path = presetSource.Path,
                        Sha256 = sha,
                        SourceId = options.SourceId,
                        StrategyId = strategyId,
                    });
                }
            }

            if (!string.IsNullOrWhiteSpace(row.WaymarksFile))
            {
                var relative = row.WaymarksFile.Replace('\\', '/');
                var presetSource = LocateFile(ContentPackSchema.DutiesRootAlias, relative);
                var full = presetSource.FullPath;
                if (!File.Exists(full))
                    throw new InvalidOperationException($"manifest waymarksFile '{relative}' not found for dutyKey '{row.DutyKey}'.");
                var sha = ContentPackPathHelpers.FileSha256(full);
                using var document = JsonDocument.Parse(File.ReadAllText(full));
                var mapId = TryGetUInt(document.RootElement, "mapId");
                if (mapId is null or 0)
                    throw new InvalidOperationException($"waymarks file '{relative}' is missing mapId.");
                if (!document.RootElement.TryGetProperty("presets", out var array) || array.ValueKind != JsonValueKind.Array)
                    throw new InvalidOperationException($"waymarks file '{relative}' has no presets[] array.");
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var item in array.EnumerateArray())
                {
                    var strategyId = RequiredString(item, "strategyId", relative);
                    if (!seen.Add(strategyId))
                        throw new InvalidOperationException($"duplicate waymark strategyId '{strategyId}' in '{relative}'.");
                    entries.Add(new ContentPackIndexEntry
                    {
                        DutyKey = row.DutyKey,
                        Role = ContentPackRoleIds.Waymark,
                        Variant = strategyId,
                        Root = presetSource.RootAlias,
                        Path = presetSource.Path,
                        Sha256 = sha,
                        SourceId = options.SourceId,
                        StrategyId = strategyId,
                        MapId = mapId,
                    });
                }
            }
        }

        // ── 全局静态表（保留作用域 @global；不含 overworld） ──
        AddStatic(entries, options.SourceId, packRoot, "duties/manifest", "manifest", "duties/manifest.json");
        AddStatic(entries, options.SourceId, packRoot, "duties/metadata", "metadata", "duties/metadata/duties.json");
        AddStatic(entries, options.SourceId, packRoot, "deepdungeon/floors", "floors", "duties/deepdungeon/floors.json");
        AddStatic(entries, options.SourceId, packRoot, "deepdungeon/traps", "traps", "duties/deepdungeon/traps.json");
        AddStatic(entries, options.SourceId, packRoot, "deepdungeon/trash-casts", "trash-casts", "duties/deepdungeon/trash-casts.json");
        AddStatic(entries, options.SourceId, packRoot, "quest-battles/quest-flows", "quest-flows", "duties/quest-battles/quest-flows.json");
        AddStatic(entries, options.SourceId, packRoot, "quest-battles/roleplay-ids", "roleplay-ids", "duties/quest-battles/roleplay-ids.json");
        AddStatic(entries, options.SourceId, packRoot, "timeline/game-dict", "game-dict", "timeline/i18n/game-dict.json");

        // 防御：绝不索引 overworld；保留 @global 只用于 static。
        foreach (var entry in entries)
        {
            var logicalPath = entry.Path;
            if (entry.Root == ContentPackSchema.BundleRootAlias && entry.Path.StartsWith("duties/", StringComparison.OrdinalIgnoreCase))
                logicalPath = entry.Path["duties/".Length..];
            var underDutiesLogicalRoot = entry.Root == ContentPackSchema.DutiesRootAlias
                || (entry.Root == ContentPackSchema.BundleRootAlias && entry.Path.StartsWith("duties/", StringComparison.OrdinalIgnoreCase));
            if (underDutiesLogicalRoot && logicalPath.StartsWith("overworld/", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"overworld path '{entry.Path}' must not be indexed.");
            if (entry.DutyKey == "@global" && entry.Role != ContentPackRoleIds.Static)
                throw new InvalidOperationException("reserved '@global' dutyKey is only allowed for role 'static'.");
        }

        // 排序与唯一性：确定性与同源冲突预防。
        var sorted = entries
            .OrderBy(e => e.DutyKey, StringComparer.Ordinal)
            .ThenBy(e => e.Role, StringComparer.Ordinal)
            .ThenBy(e => e.Variant, StringComparer.Ordinal)
            .ThenBy(e => e.Root, StringComparer.Ordinal)
            .ThenBy(e => e.Path, StringComparer.Ordinal)
            .ToList();
        var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in sorted)
        {
            if (!seenKeys.Add($"{entry.DutyKey}\u0000{entry.Role}\u0000{entry.Variant}"))
                throw new InvalidOperationException($"duplicate index identity (dutyKey={entry.DutyKey}, role={entry.Role}, variant={entry.Variant}).");
        }

        // 分片拆分：
        // - timeline/<dutyKey>: 该副本全部 jobAxis/jobScript/forecast 条目，按 territoryId/dutyKey 惰性加载；
        // - duties/encounter-scripts: 全部 encounterScript 条目，供 EncounterHost 按需加载；
        // - 根 entries[]: 轻量启动与路由角色（static/encounterAxis/flow/flowScript/strategy/waymark）。
        var rootEntries = new List<ContentPackIndexEntry>();
        var timelineGroups = new Dictionary<string, List<ContentPackIndexEntry>>(StringComparer.Ordinal);
        var encounterScriptEntries = new List<ContentPackIndexEntry>();
        foreach (var entry in sorted)
        {
            if (entry.Role is ContentPackRoleIds.JobAxis or ContentPackRoleIds.JobScript or ContentPackRoleIds.Forecast)
            {
                if (!timelineGroups.TryGetValue(entry.DutyKey, out var bucket))
                {
                    bucket = [];
                    timelineGroups[entry.DutyKey] = bucket;
                }

                bucket.Add(entry);
            }
            else if (entry.Role == ContentPackRoleIds.EncounterScript)
            {
                encounterScriptEntries.Add(entry);
            }
            else
            {
                rootEntries.Add(entry);
            }
        }

        var shardFiles = new List<ContentPackShardFile>();
        foreach (var (dutyKey, groupEntries) in timelineGroups.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            var shardId = $"timeline/{dutyKey}";
            var shardPath = $"shards/timeline/{dutyKey}.shard.json";
            var shardDoc = new ContentPackShardDocument
            {
                PackId = options.PackId,
                SourceId = options.SourceId,
                ShardId = shardId,
                Entries = groupEntries,
            };
            var shardJson = ContentPackIndexCodec.SerializeShard(shardDoc);
            var shardSha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(shardJson))).ToLowerInvariant();
            var roles = groupEntries
                .Select(e => e.Role)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(r => r, StringComparer.Ordinal)
                .ToArray();
            var territoryIds = groupEntries
                .Where(e => e.TerritoryId is > 0)
                .Select(e => e.TerritoryId!.Value)
                .Distinct()
                .OrderBy(t => t)
                .ToList();
            if (territoryIds.Count == 0 && canonicalToEncounter.TryGetValue(dutyKey, out var encInfo) && encInfo.TerritoryId > 0)
                territoryIds.Add(encInfo.TerritoryId);
            var encounterIds = groupEntries
                .Where(e => !string.IsNullOrWhiteSpace(e.EncounterId))
                .Select(e => e.EncounterId!)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(id => id, StringComparer.Ordinal)
                .ToArray();
            var acrIds = groupEntries
                .Where(e => !string.IsNullOrWhiteSpace(e.AcrId))
                .Select(e => e.AcrId!)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(id => id, StringComparer.Ordinal)
                .ToArray();

            var descriptor = new ContentPackShardDescriptor
            {
                Id = shardId,
                Path = shardPath,
                Sha256 = shardSha256,
                EntryCount = groupEntries.Count,
                Roles = roles,
                DutyKeys = [dutyKey],
                TerritoryIds = territoryIds,
                EncounterIds = encounterIds,
                AcrIds = acrIds,
            };
            shardFiles.Add(new ContentPackShardFile(descriptor, shardDoc, shardJson));
        }

        if (encounterScriptEntries.Count > 0)
        {
            const string shardId = "duties/encounter-scripts";
            const string shardPath = "shards/duties/encounter-scripts.shard.json";
            var shardDoc = new ContentPackShardDocument
            {
                PackId = options.PackId,
                SourceId = options.SourceId,
                ShardId = shardId,
                Entries = encounterScriptEntries,
            };
            var shardJson = ContentPackIndexCodec.SerializeShard(shardDoc);
            var shardSha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(shardJson))).ToLowerInvariant();
            var descriptor = new ContentPackShardDescriptor
            {
                Id = shardId,
                Path = shardPath,
                Sha256 = shardSha256,
                EntryCount = encounterScriptEntries.Count,
                Roles = [ContentPackRoleIds.EncounterScript],
            };
            shardFiles.Add(new ContentPackShardFile(descriptor, shardDoc, shardJson));
        }

        shardFiles = shardFiles
            .OrderBy(s => s.Descriptor.Id, StringComparer.Ordinal)
            .ThenBy(s => s.Descriptor.Path, StringComparer.Ordinal)
            .ToList();

        return new ContentPackIndexDocument
        {
            PackId = options.PackId,
            Origin = options.Origin,
            SourceId = options.SourceId,
            Version = options.Version,
            Priority = options.Priority,
            Shards = shardFiles.Select(s => s.Descriptor).ToArray(),
            Entries = rootEntries,
            ShardFiles = shardFiles,
        };
    }

    private static void AddStatic(
        List<ContentPackIndexEntry> entries,
        string sourceId,
        string packRoot,
        string variant,
        string tableId,
        string packRelativePath)
    {
        var full = Path.Combine(packRoot, packRelativePath.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(full))
            throw new InvalidOperationException($"static table '{packRelativePath}' not found under '{packRoot}'.");
        entries.Add(new ContentPackIndexEntry
        {
            DutyKey = "@global",
            Role = ContentPackRoleIds.Static,
            Variant = variant,
            Root = ContentPackSchema.BundleRootAlias,
            Path = packRelativePath,
            Sha256 = ContentPackPathHelpers.FileSha256(full),
            SourceId = sourceId,
            TableId = tableId,
        });
    }

    private static List<ManifestRow> ReadManifest(
        string manifestPath,
        out Dictionary<string, ManifestRow> byKey,
        out Dictionary<uint, ManifestRow> byTerritory,
        out Dictionary<uint, ManifestRow> byCfc)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(manifestPath));
        if (!document.RootElement.TryGetProperty("entries", out var array) || array.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException("manifest.json has no entries[] array.");
        var rows = new List<ManifestRow>();
        byKey = new Dictionary<string, ManifestRow>(StringComparer.OrdinalIgnoreCase);
        byTerritory = new Dictionary<uint, ManifestRow>();
        byCfc = new Dictionary<uint, ManifestRow>();
        foreach (var item in array.EnumerateArray())
        {
            var dutyKey = RequiredString(item, "dutyKey", "manifest.json");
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
            rows.Add(row);
        }

        return rows;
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

    private static IEnumerable<string> EnumerateFiles(string directory, string pattern, bool recursive)
    {
        if (!Directory.Exists(directory))
            return [];
        var options = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
        return Directory.EnumerateFiles(directory, pattern, options)
            .Where(p => !Path.GetRelativePath(directory, p)
                .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Any(segment => segment.StartsWith('.') || segment.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) || segment.Contains(".tmp-", StringComparison.OrdinalIgnoreCase)))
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

/// <summary>工具侧路径/哈希辅助（与宿主 <c>ContentPackPathPolicy</c> 的哈希口径保持一致）。</summary>
internal static class ContentPackPathHelpers
{
    /// <summary>文件 SHA-256 小写十六进制。</summary>
    public static string FileSha256(string fullPath)
    {
        using var stream = File.OpenRead(fullPath);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    /// <summary>多文件编译组聚合哈希：按路径序数排序后逐行 <c>path\0sha256\n</c> 的 UTF-8 SHA-256。</summary>
    public static string ComputeScriptGroupHash(IEnumerable<ContentPackFileRef> files)
    {
        var builder = new StringBuilder();
        foreach (var file in files.OrderBy(f => f.Path, StringComparer.Ordinal))
            builder.Append(file.Path).Append('\0').Append(file.Sha256).Append('\n');
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString()))).ToLowerInvariant();
    }
}
