using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.ContentPacks;
using static AEAssist4.ContentPacks.ContentPackPathPolicy;
using FlowNode = AEAssist4.ContentPacks.ContentPackFlowScriptNode;
using PackEntry = AEAssist4.ContentPacks.ContentPackEntry;
using PackRoots = AEAssist4.ContentPacks.ContentPackRoots;

namespace AEAssist4.Timeline.Validator.Validation;

/// <summary>
/// Runs shared Pack v2 validation, then checks phase graphs, forecast bindings, flows and script references.
/// Pack mode checks job timelines at L1. Individual timeline validation covers L3 through L5.
/// </summary>
internal static class ContentPackValidateCommand
{
    /// <summary>执行 Pack v2 校验。</summary>
    public static int Run(Dictionary<string, string> options, string levelSpec)
    {
        if (!TimelineValidatorRunner.TryParseLevels(levelSpec, out var requestedLevels, out var levelError))
        {
            Console.Error.WriteLine(levelError);
            return 2;
        }

        var packArg = options.GetValueOrDefault("pack");
        if (string.IsNullOrWhiteSpace(packArg))
        {
            Console.Error.WriteLine("error: --pack requires a directory argument.");
            return 2;
        }

        var packDir = Path.GetFullPath(packArg);
        if (!Directory.Exists(Path.Combine(packDir, "duties"))
            || !Directory.Exists(Path.Combine(packDir, "global"))
            || !Directory.Exists(Path.Combine(packDir, "index")))
        {
            Console.Error.WriteLine("error: --pack requires Pack v2 layout: expected '<pack>/duties', '<pack>/global', and '<pack>/index'.");
            return 2;
        }

        var roots = new PackRoots(packDir);
        var allFindings = new List<ValidationFinding>();
        var packPath = Path.Combine(packDir, "pack.json");

        var runL1 = requestedLevels.Contains(ValidationLevel.L1);
        var runL2 = requestedLevels.Contains(ValidationLevel.L2);
        var runL3 = requestedLevels.Contains(ValidationLevel.L3);

        var validation = ContentPackValidator.ValidateForDistribution(packDir, roots);
        var packId = validation.PackId ?? Path.GetFileName(Path.TrimEndingDirectorySeparator(packDir));
        foreach (var issue in validation.Issues)
        {
            var code = issue.Code switch
            {
                "PACK_NOT_FOUND" => "PACK-MANIFEST-MISSING",
                "PACK_INVALID_JSON" => "PACK-MANIFEST-JSON",
                "LEGACY_MANIFEST_FIELD" => "PACK-SCHEMA",
                "SHARD_HASH_MISMATCH" when issue.Role == ContentPackRoles.JobAxis => "PACK-SHARD-HASH",
                "SHARD_HASH_MISMATCH" when issue.DutyKey is not null => "PACK-INDEX-HASH",
                "SHARD_HASH_MISMATCH" => "PACK-BUCKET-HASH",
                _ => "PACK-" + issue.Code.Replace('_', '-')
            };
            allFindings.Add(PackFinding(ValidationLevel.L1, code, issue.Format(), issue.Path ?? packPath));
        }

        var entries = validation.Entries.ToList();
        if (validation.IsValid && entries.Count > 0)
        {
            if (runL2 || runL3)
                ValidateCrossReferences(entries, roots, runL2, runL3, allFindings);

            // 副本轴：L1+L2（含同目录 forecast.json 伴随的 L1 校验）；job 轴：仅 L1（不编译，避免在 pack 模式触发 1576 份脚本编译）。
            if (runL1 || runL2)
                RunTimelineLevels(entries, roots, requestedLevels, allFindings);

            // forecast v1：L1 结构/白名单/哈希 + L2 phaseId/槽位绑定 + L3 索引关联。
            if (runL1 || runL2 || runL3)
                ValidateForecasts(entries, roots, runL1, runL2, runL3, allFindings);
        }

        var errorCount = allFindings.Count(f => f.Severity == ValidationSeverity.Error);
        var warningCount = allFindings.Count(f => f.Severity == ValidationSeverity.Warning);
        var passed = errorCount == 0;
        var levels = new List<ValidationLevel>();
        if (runL1) levels.Add(ValidationLevel.L1);
        if (runL2) levels.Add(ValidationLevel.L2);
        if (runL3) levels.Add(ValidationLevel.L3);

        foreach (var finding in allFindings)
        {
            var prefix = finding.Severity switch
            {
                ValidationSeverity.Error => "ERR ",
                ValidationSeverity.Warning => "WARN",
                _ => "INFO",
            };
            Console.WriteLine($"{prefix} [{finding.Level}/{finding.Code}] {finding.Message}{(finding.Location is null ? string.Empty : $" ({finding.Location})")}");
        }

        var roleCounts = entries.GroupBy(e => e.Role).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key}={g.Count()}");
        var indexLabel = $" dutyIndexes={validation.DutyIndexes.Count} buckets={validation.DutyBuckets.Count} jobShards={validation.JobShards.Count}";
        Console.WriteLine($"PACK {(passed ? "PASS" : "FAIL")} packId={packId}{indexLabel} entries={entries.Count} ({string.Join(", ", roleCounts)}) levels=[{string.Join(",", levels)}] errors={errorCount} warnings={warningCount}");
        Console.WriteLine("PACK coverage: Pack v2 Merkle L0->L1->L2 + manifest L1-L3 + encounter axes L1-L2 (incl forecast companion) + job axes L1; L4/L5 and job L2/L3 capability scripts are validated via per-axis `validate --level=all --encounter ... --job ...`.");

        var jsonPath = options.GetValueOrDefault("json");
        if (!string.IsNullOrWhiteSpace(jsonPath))
        {
            var report = new ValidationReport
            {
                Passed = passed,
                EncounterPath = packPath,
                Levels = levels
                    .Select(l => new ValidationLevelResult(l.ToString(), !allFindings.Any(f => f.Level == l && f.Severity == ValidationSeverity.Error), allFindings.Count(f => f.Level == l && f.Severity == ValidationSeverity.Error), allFindings.Count(f => f.Level == l && f.Severity == ValidationSeverity.Warning), allFindings.Where(f => f.Level == l).ToArray()))
                    .ToArray(),
                Findings = allFindings,
                Summary = $"{(passed ? "PASS" : "FAIL")} pack levels=[{string.Join(",", levels)}] errors={errorCount} warnings={warningCount}",
            };
            var outDir = Path.GetDirectoryName(Path.GetFullPath(jsonPath));
            if (!string.IsNullOrEmpty(outDir))
                Directory.CreateDirectory(outDir);
            File.WriteAllText(jsonPath, ValidationReportSerializer.Serialize(report));
        }

        return passed ? 0 : 1;
    }

    private static ValidationFinding PackFinding(ValidationLevel level, string code, string message, string? location = null) =>
        new(level, ValidationSeverity.Error, code, message, location);

    private static void ValidateCrossReferences(List<PackEntry> entries, PackRoots roots, bool runL2, bool runL3, List<ValidationFinding> findings)
    {
        var flows = entries.Where(e => e.Role == "flow").ToList();
        var flowScripts = entries.Where(e => e.Role == "flowScript").ToList();
        var axes = entries.Where(e => e.Role == "jobAxis").ToList();
        var encounters = entries.Where(e => e.Role == "encounterAxis").ToList();

        // flow Script 节点 ↔ flowScript 步骤/超时/失败分支（L2/L3）。
        var flowScriptByKey = new Dictionary<string, PackEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var fs in flowScripts)
        {
            if (!flowScriptByKey.TryAdd(fs.ScriptKey ?? string.Empty, fs))
                findings.Add(PackFinding(ValidationLevel.L2, "PACK-FLOWSCRIPT-DUPLICATE", $"{fs.IdentityLabel}: duplicate flowScript scriptKey '{fs.ScriptKey}'.", fs.Path));
        }

        var flowNodesByKey = new Dictionary<string, List<(PackEntry Flow, FlowNode Node)>>(StringComparer.OrdinalIgnoreCase);
        foreach (var flow in flows)
        {
            foreach (var node in flow.ScriptNodes)
            {
                if (!flowNodesByKey.TryGetValue(node.ScriptKey, out var list))
                {
                    list = [];
                    flowNodesByKey[node.ScriptKey] = list;
                }

                list.Add((flow, node));
            }
        }

        foreach (var (key, fs) in flowScriptByKey)
        {
            if (!flowNodesByKey.TryGetValue(key, out var nodes) || nodes.Count == 0)
            {
                findings.Add(PackFinding(ValidationLevel.L2, "PACK-FLOW-REF", $"{fs.IdentityLabel}: flowScript scriptKey '{key}' is not referenced by any flow Script node.", fs.Path));
                continue;
            }

            var stepSet = new HashSet<string>(fs.ScriptSteps, StringComparer.Ordinal);
            var nodeSteps = nodes.Select(n => n.Node.ScriptStep).ToHashSet(StringComparer.Ordinal);
            if (!stepSet.SetEquals(nodeSteps))
                findings.Add(PackFinding(ValidationLevel.L2, "PACK-FLOW-REF", $"{fs.IdentityLabel}: scriptSteps [{string.Join(",", fs.ScriptSteps)}] do not match flow Script node steps [{string.Join(",", nodeSteps)}].", fs.Path));
            if (!string.Equals(fs.UnknownStepResult, "fail", StringComparison.OrdinalIgnoreCase))
                findings.Add(PackFinding(ValidationLevel.L2, "PACK-FLOW-FAILURE", $"{fs.IdentityLabel}: flowScript must declare unknownStepResult='fail' (failure branch).", fs.Path));
            foreach (var (flow, node) in nodes)
            {
                if (node.ScriptTimeoutSec is null or <= 0)
                    findings.Add(PackFinding(ValidationLevel.L2, "PACK-FLOW-TIMEOUT", $"{flow.IdentityLabel}: node '{node.Id}' missing scriptTimeoutSec > 0.", flow.Path));
                if (!string.Equals(flow.DutyKey, fs.DutyKey, StringComparison.OrdinalIgnoreCase))
                    findings.Add(PackFinding(ValidationLevel.L3, "PACK-FLOW-BINDING", $"{flow.IdentityLabel}: node '{node.Id}' references scriptKey '{key}' owned by dutyKey '{fs.DutyKey}'.", flow.Path));
            }
        }

        foreach (var (key, nodes) in flowNodesByKey)
        {
            if (flowScriptByKey.ContainsKey(key))
                continue;
            foreach (var (flow, node) in nodes)
                findings.Add(PackFinding(ValidationLevel.L2, "PACK-FLOW-REF", $"{flow.IdentityLabel}: step '{node.ScriptStep}' references missing flowScript scriptKey '{key}'.", flow.Path));
        }

        // Pack v2 jobAxis .job.json scripts[] ↔ 折叠 files[] ↔ 磁盘 .cs 闭合（L3，spec §5.5）。
        if (runL3)
        {
            foreach (var axis in axes)
            {
                if (!ContentPackRoots.IsAllowedAlias(axis.RootAlias) || !roots.TryGetRoot(axis.RootAlias, out var rootDirectory))
                    continue;
                if (!TryResolveWithinRoot(rootDirectory, axis.Path, out var jobFull, out _, out _) || !File.Exists(jobFull))
                    continue;

                var jobDirRel = DirOf(axis.Path);
                var declaredInJobJson = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(jobFull));
                    if (doc.RootElement.TryGetProperty("scripts", out var scriptsEl) && scriptsEl.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in scriptsEl.EnumerateArray())
                        {
                            if (item.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(item.GetString()))
                                continue;
                            if (!TimelineDocumentValidator.TryValidateRelativeScriptPath(item.GetString()!, out var cleanRel, out _))
                                continue;
                            var bundleRel = string.IsNullOrEmpty(jobDirRel) ? cleanRel : $"{jobDirRel}/{cleanRel}";
                            declaredInJobJson.Add(bundleRel);
                        }
                    }
                }
                catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
                {
                    findings.Add(PackFinding(ValidationLevel.L3, "PACK-SCRIPT-BINDING", $"{axis.IdentityLabel}: cannot read .job.json scripts[]: {ex.Message}", axis.Path));
                    continue;
                }

                var indexedFiles = axis.Files.Select(static f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var scriptPath in declaredInJobJson)
                {
                    if (!indexedFiles.Contains(scriptPath))
                        findings.Add(PackFinding(ValidationLevel.L3, "PACK-SCRIPT-BINDING", $"{axis.IdentityLabel}: script '{scriptPath}' declared in .job.json is missing from jobAxis files[].", axis.Path));
                }

                foreach (var indexedPath in indexedFiles)
                {
                    if (!declaredInJobJson.Contains(indexedPath))
                        findings.Add(PackFinding(ValidationLevel.L3, "PACK-SCRIPT-BINDING", $"{axis.IdentityLabel}: folded file '{indexedPath}' is not referenced by .job.json scripts[].", axis.Path));
                }

                var jobDirFull = Path.GetDirectoryName(jobFull);
                if (!string.IsNullOrEmpty(jobDirFull) && Directory.Exists(jobDirFull))
                {
                    foreach (var csFull in Directory.EnumerateFiles(jobDirFull, "*.cs", SearchOption.AllDirectories))
                    {
                        var relToBundle = Path.GetRelativePath(roots.BundleRoot, csFull).Replace('\\', '/');
                        if (!indexedFiles.Contains(relToBundle))
                            findings.Add(PackFinding(ValidationLevel.L3, "PACK-SCRIPT-ORPHAN", $"{axis.IdentityLabel}: unindexed orphan script on disk '{relToBundle}'.", relToBundle));
                    }
                }
            }
        }

        // 副本轴/职业轴关联：encounterId 必须存在；全部职业轴同 hash；hash 必须等于实际副本轴的 TimelineScheduleHash；折叠脚本 phaseIds 命中阶段图。
        var encounterByVariant = new Dictionary<string, PackEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var encounter in encounters)
        {
            if (!string.IsNullOrWhiteSpace(encounter.EncounterId) && !encounterByVariant.TryAdd(encounter.EncounterId, encounter))
                findings.Add(PackFinding(ValidationLevel.L3, "PACK-ENCOUNTER-DUPLICATE", $"{encounter.IdentityLabel}: duplicate encounterId '{encounter.EncounterId}'.", encounter.Path));
        }

        var actualHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var encounter in encounters)
        {
            if (string.IsNullOrWhiteSpace(encounter.EncounterId) || !ContentPackRoots.IsAllowedAlias(encounter.RootAlias))
                continue;
            if (!roots.TryGetRoot(encounter.RootAlias, out var rootDirectory))
                continue;
            if (!TryResolveWithinRoot(rootDirectory, encounter.Path, out var fullPath, out _, out _) || !File.Exists(fullPath))
                continue;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(fullPath));
                var schedule = TimelineScheduleReader.Read(doc.RootElement.GetProperty("schedule"), fullPath);
                var actualHash = TimelineScheduleHash.Of(schedule);
                actualHashes[encounter.EncounterId] = actualHash;
                if (runL2)
                {
                    var phases = schedule.PhaseGraph?.Phases.Select(p => p.Id).ToHashSet(StringComparer.Ordinal) ?? [];
                    foreach (var axis in axes.Where(a => string.Equals(a.EncounterId, encounter.EncounterId, StringComparison.OrdinalIgnoreCase)))
                    {
                        foreach (var file in axis.Files)
                        {
                            foreach (var phase in file.EffectivePhaseIds)
                            {
                                if (phases.Count > 0 && !phases.Contains(phase))
                                    findings.Add(PackFinding(ValidationLevel.L2, "PACK-PHASE-REF", $"{axis.IdentityLabel}: file '{file.Path}' phaseIds contains '{phase}' not present in encounterAxis '{encounter.EncounterId}' phaseGraph.", file.Path));
                            }
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException or FormatException)
            {
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-ENCOUNTER-READ", $"{encounter.IdentityLabel}: cannot read schedule: {ex.Message}", encounter.Path));
            }
        }

        if (runL3)
        {
            foreach (var group in axes.GroupBy(a => a.EncounterId ?? string.Empty, StringComparer.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(group.Key))
                    continue;
                if (!encounterByVariant.ContainsKey(group.Key))
                    findings.Add(PackFinding(ValidationLevel.L3, "PACK-ENCOUNTER-BINDING", $"jobAxis entries reference encounterId '{group.Key}' with no encounterAxis entry.", group.First().Path));
                var firstHash = group.First().EncounterHash;
                foreach (var axis in group.Skip(1))
                {
                    if (!string.Equals(axis.EncounterHash, firstHash, StringComparison.Ordinal))
                        findings.Add(PackFinding(ValidationLevel.L3, "PACK-ENCOUNTER-HASH", $"{axis.IdentityLabel}: encounterHash '{axis.EncounterHash}' differs from '{firstHash}' used by other axes of '{group.Key}'.", axis.Path));
                }

                if (actualHashes.TryGetValue(group.Key, out var actual))
                {
                    foreach (var axis in group)
                    {
                        if (!string.Equals(axis.EncounterHash, actual, StringComparison.Ordinal))
                            findings.Add(PackFinding(ValidationLevel.L3, "PACK-ENCOUNTER-HASH", $"{axis.IdentityLabel}: encounterHash '{axis.EncounterHash}' does not match actual schedule hash '{actual}' of encounterId '{group.Key}'.", axis.Path));
                    }
                }
            }

            // strategy / waymark 与实际文件及 global/duties/manifest.json 绑定（L3）。
            var manifestDutyKeys = LoadManifestDutyKeys(ResolveManifestFilePath(entries, roots));
            foreach (var entry in entries.Where(e => e.Role is "strategy" or "waymark"))
            {
                if (manifestDutyKeys.Count > 0 && !manifestDutyKeys.Contains(entry.DutyKey))
                    findings.Add(PackFinding(ValidationLevel.L3, "PACK-PRESET-BINDING", $"{entry.IdentityLabel}: dutyKey not present in duties manifest."));
                if (!TryValidateRelativePath(entry.Path, out _, out _))
                    continue;
                if (!roots.TryGetRoot(entry.RootAlias, out var rootDirectory))
                    continue;
                if (!TryResolveWithinRoot(rootDirectory, entry.Path, out var fullPath, out _, out _) || !File.Exists(fullPath))
                    continue;
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(fullPath));
                    var arrayName = entry.Role == "strategy" ? "strategies" : "presets";
                    if (!doc.RootElement.TryGetProperty(arrayName, out var array) || array.ValueKind != JsonValueKind.Array)
                        findings.Add(PackFinding(ValidationLevel.L3, "PACK-PRESET-BINDING", $"{entry.IdentityLabel}: file '{entry.Path}' has no {arrayName}[] array."));
                    else
                    {
                        var found = array.EnumerateArray().Any(item => string.Equals(GetString(item, "strategyId"), entry.StrategyId, StringComparison.OrdinalIgnoreCase));
                        if (!found)
                            findings.Add(PackFinding(ValidationLevel.L3, "PACK-PRESET-BINDING", $"{entry.IdentityLabel}: strategyId '{entry.StrategyId}' not found in '{entry.Path}'."));
                    }

                    if (entry.Role == "waymark")
                    {
                        var actualMapId = GetUInt(doc.RootElement, "mapId");
                        if (entry.MapId is { } expected && actualMapId != expected)
                            findings.Add(PackFinding(ValidationLevel.L3, "PACK-PRESET-BINDING", $"{entry.IdentityLabel}: mapId {expected} does not match file mapId {actualMapId?.ToString() ?? "null"}."));
                    }
                }
                catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
                {
                    findings.Add(PackFinding(ValidationLevel.L3, "PACK-PRESET-BINDING", $"{entry.IdentityLabel}: cannot read preset file: {ex.Message}"));
                }
            }
        }
    }

    private static void RunTimelineLevels(List<PackEntry> entries, PackRoots roots, HashSet<ValidationLevel> requestedLevels, List<ValidationFinding> findings)
    {
        var encounters = entries.Where(e => e.Role == "encounterAxis").ToList();
        var encounterPathByVariant = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var encounter in encounters)
        {
            if (string.IsNullOrWhiteSpace(encounter.EncounterId) || !ContentPackRoots.IsAllowedAlias(encounter.RootAlias))
                continue;
            if (!roots.TryGetRoot(encounter.RootAlias, out var rootDirectory))
                continue;
            if (!TryResolveWithinRoot(rootDirectory, encounter.Path, out var fullPath, out _, out _) || !File.Exists(fullPath))
                continue;
            encounterPathByVariant[encounter.EncounterId] = fullPath;
            var level = requestedLevels.Contains(ValidationLevel.L2) ? "L1,L2" : "L1";
            try
            {
                var report = TimelineValidatorRunner.Run(new ValidationRequest { EncounterPath = fullPath, Level = level });
                AddRunnerFindings(report, encounter.IdentityLabel, findings);
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
            {
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-RUNNER", $"{encounter.IdentityLabel}: timeline validation failed: {ex.Message}", fullPath));
            }
        }

        foreach (var axis in entries.Where(e => e.Role == "jobAxis"))
        {
            if (string.IsNullOrWhiteSpace(axis.EncounterId) || string.IsNullOrWhiteSpace(axis.AcrId))
                continue;
            if (!encounterPathByVariant.TryGetValue(axis.EncounterId, out var encounterPath))
                continue;
            if (!roots.TryGetRoot(axis.RootAlias, out var rootDirectory))
                continue;
            if (!TryResolveWithinRoot(rootDirectory, axis.Path, out var jobPath, out _, out _) || !File.Exists(jobPath))
                continue;
            try
            {
                // 仅 L1（结构与脚本引用/哈希）；L2 需要编译全部脚本（1576 份），L3–L5 由逐轴 Axis 验收。
                var report = TimelineValidatorRunner.Run(new ValidationRequest { EncounterPath = encounterPath, JobPath = jobPath, Level = "L1" });
                AddRunnerFindings(report, axis.IdentityLabel, findings);
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
            {
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-RUNNER", $"{axis.IdentityLabel}: timeline validation failed: {ex.Message}", jobPath));
            }
        }
    }

    private static void AddRunnerFindings(ValidationReport report, string label, List<ValidationFinding> findings)
    {
        foreach (var f in report.Findings)
        {
            if (f.Severity == ValidationSeverity.Info)
                continue;
            findings.Add(new ValidationFinding(f.Level, f.Severity, f.Code, $"{label}: {f.Message}", f.Location, f.Args));
        }
    }

    private static void ValidateForecasts(List<PackEntry> entries, PackRoots roots, bool runL1, bool runL2, bool runL3, List<ValidationFinding> findings)
    {
        var forecasts = entries.Where(e => e.Role == "forecast").ToList();
        var encounters = ContentPackValidator.IndexEncounterAxes(entries);
        foreach (var forecast in forecasts)
        {
            // The shared validator has already bound script-only profiles to their complete group digest.
            if (ContentPackForecastBinding.IsScriptOnly(forecast))
                continue;
            var encounterId = forecast.EncounterId ?? forecast.Variant;
            if (!encounters.TryGetValue(forecast, out var encounter))
            {
                findings.Add(PackFinding(ValidationLevel.L3, "PACK-FORECAST-INDEX", $"{forecast.IdentityLabel}: no encounterAxis entry for encounterId '{encounterId}'.", forecast.Path));
                continue;
            }

            if (!ContentPackRoots.IsAllowedAlias(forecast.RootAlias) || !roots.TryGetRoot(forecast.RootAlias, out var rootDirectory))
                continue;
            if (!TryResolveWithinRoot(rootDirectory, forecast.Path, out var forecastPath, out _, out _) || !File.Exists(forecastPath))
                continue;
            if (!ContentPackRoots.IsAllowedAlias(encounter.RootAlias) || !roots.TryGetRoot(encounter.RootAlias, out var encounterRoot))
                continue;
            if (!TryResolveWithinRoot(encounterRoot, encounter.Path, out var encounterPath, out _, out _) || !File.Exists(encounterPath))
                continue;

            // L3 索引关联：Pack v2 副本轴为 encounter.json 时伴随文件为同目录 forecast.json。
            var expectedPath = ResolveExpectedForecastPath(encounterPath, encounterId);
            if (!string.Equals(Path.GetFullPath(expectedPath), Path.GetFullPath(forecastPath), StringComparison.OrdinalIgnoreCase))
                findings.Add(PackFinding(ValidationLevel.L3, "PACK-FORECAST-INDEX", $"{forecast.IdentityLabel}: forecast must be same-directory companion '{Path.GetFileName(expectedPath)}' of encounterAxis '{encounter.Path}'.", forecast.Path));

            TimelineSchedule schedule;
            try
            {
                using var encDoc = JsonDocument.Parse(File.ReadAllText(encounterPath));
                schedule = TimelineScheduleReader.Read(encDoc.RootElement.GetProperty("schedule"), encounterPath);
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException or FormatException)
            {
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-FORECAST-READ", $"{forecast.IdentityLabel}: cannot read bound encounter schedule: {ex.Message}", encounterPath));
                continue;
            }

            var actualHash = TimelineScheduleHash.Of(schedule);
            if (runL3 && !string.Equals(forecast.EncounterHash, actualHash, StringComparison.Ordinal))
                findings.Add(PackFinding(ValidationLevel.L3, "PACK-FORECAST-HASH", $"{forecast.IdentityLabel}: entry encounterHash '{forecast.EncounterHash}' does not match actual schedule hash '{actualHash}'.", forecast.Path));
            if (runL3 && !string.Equals(forecast.DutyKey, encounter.DutyKey, StringComparison.OrdinalIgnoreCase))
                findings.Add(PackFinding(ValidationLevel.L3, "PACK-FORECAST-INDEX", $"{forecast.IdentityLabel}: dutyKey '{forecast.DutyKey}' does not match encounterAxis dutyKey '{encounter.DutyKey}'.", forecast.Path));

            string json;
            try
            {
                var info = new FileInfo(forecastPath);
                if (info.Length > 2 * 1024 * 1024)
                {
                    findings.Add(PackFinding(ValidationLevel.L1, "PACK-FORECAST-SIZE", $"{forecast.IdentityLabel}: forecast exceeds 2 MiB limit.", forecast.Path));
                    continue;
                }

                json = File.ReadAllText(forecastPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                findings.Add(PackFinding(ValidationLevel.L1, "PACK-FORECAST-READ", $"{forecast.IdentityLabel}: forecast read failed: {ex.Message}", forecast.Path));
                continue;
            }

            if (runL1)
            {
                if (!EncounterForecastDocument.TryParse(json, out var annotation, out var parseIssues, forecastPath) || annotation is null)
                {
                    foreach (var issue in parseIssues)
                        findings.Add(new ValidationFinding(ValidationLevel.L1, issue.IsError ? ValidationSeverity.Error : ValidationSeverity.Warning, "PACK-" + issue.Code, $"{forecast.IdentityLabel}: {issue.Message}", forecastPath));
                    continue;
                }

                if (runL3)
                {
                    if (!string.Equals(annotation.EncounterId, encounterId, StringComparison.OrdinalIgnoreCase))
                        findings.Add(PackFinding(ValidationLevel.L3, "PACK-FORECAST-INDEX", $"{forecast.IdentityLabel}: annotation encounterId '{annotation.EncounterId}' != index encounterId '{encounterId}'.", forecastPath));
                    if (!string.Equals(annotation.DutyKey, forecast.DutyKey, StringComparison.OrdinalIgnoreCase))
                        findings.Add(PackFinding(ValidationLevel.L3, "PACK-FORECAST-INDEX", $"{forecast.IdentityLabel}: annotation dutyKey '{annotation.DutyKey}' != index dutyKey '{forecast.DutyKey}'.", forecastPath));
                    if (!string.Equals(annotation.EncounterHash, forecast.EncounterHash, StringComparison.OrdinalIgnoreCase))
                        findings.Add(PackFinding(ValidationLevel.L3, "PACK-FORECAST-HASH", $"{forecast.IdentityLabel}: annotation encounterHash '{annotation.EncounterHash}' != index entry '{forecast.EncounterHash}'.", forecastPath));
                }

                if (runL2)
                {
                    var bindIssues = EncounterForecastDocument.Bind(annotation, encounter.DutyKey, encounter.EncounterId ?? encounter.Variant, actualHash, schedule, strategyId: null, out _);
                    foreach (var issue in bindIssues)
                        findings.Add(new ValidationFinding(ValidationLevel.L2, issue.IsError ? ValidationSeverity.Error : ValidationSeverity.Warning, "PACK-" + issue.Code, $"{forecast.IdentityLabel}: {issue.Message}", forecastPath));
                }
            }
        }

        // 伴随文件存在于 encounter 目录时，索引必须有条目（L3 无损）。
        if (runL3)
        {
            foreach (var encounter in entries.Where(e => e.Role == "encounterAxis" && ContentPackRoots.IsAllowedAlias(e.RootAlias)))
            {
                if (string.IsNullOrWhiteSpace(encounter.EncounterId))
                    continue;
                if (!roots.TryGetRoot(encounter.RootAlias, out var rootDirectory))
                    continue;
                if (!TryResolveWithinRoot(rootDirectory, encounter.Path, out var encounterPath, out _, out _))
                    continue;
                var companion = ResolveExpectedForecastPath(encounterPath, encounter.EncounterId);
                if (File.Exists(companion) && !forecasts.Any(f => string.Equals(f.EncounterId ?? f.Variant, encounter.EncounterId, StringComparison.OrdinalIgnoreCase)))
                    findings.Add(PackFinding(ValidationLevel.L3, "PACK-FORECAST-INDEX", $"{encounter.IdentityLabel}: companion '{Path.GetFileName(companion)}' exists but has no forecast index entry.", companion));
            }
        }
    }

    private static string ResolveExpectedForecastPath(string encounterPath, string encounterId)
    {
        var dir = Path.GetDirectoryName(encounterPath)!;
        var fileName = Path.GetFileName(encounterPath);
        return string.Equals(fileName, "encounter.json", StringComparison.OrdinalIgnoreCase)
            ? Path.Combine(dir, "forecast.json")
            : Path.Combine(dir, $"{encounterId}.forecast.json");
    }

    private static string ResolveManifestFilePath(IReadOnlyList<PackEntry> entries, PackRoots roots)
    {
        var manifest = entries.FirstOrDefault(e => e.Role == "static" && e.TableId == "manifest" && ContentPackRoots.IsAllowedAlias(e.RootAlias));
        if (manifest is not null
            && roots.TryGetRoot(manifest.RootAlias, out var rootDirectory)
            && TryResolveWithinRoot(rootDirectory, manifest.Path, out var fullPath, out _, out _)
            && File.Exists(fullPath))
            return fullPath;
        return Path.Combine(roots.GlobalRoot, "duties", "manifest.json");
    }

    private static HashSet<string> LoadManifestDutyKeys(string manifestPath)
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (!File.Exists(manifestPath))
                return keys;
            using var doc = JsonDocument.Parse(File.ReadAllText(manifestPath));
            if (!doc.RootElement.TryGetProperty("entries", out var entries) || entries.ValueKind != JsonValueKind.Array)
                return keys;
            foreach (var entry in entries.EnumerateArray())
            {
                var key = GetString(entry, "dutyKey");
                if (!string.IsNullOrWhiteSpace(key))
                    keys.Add(key);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
        }

        return keys;
    }

    private static string DirOf(string relativePath)
    {
        var slash = relativePath.LastIndexOf('/');
        return slash > 0 ? relativePath[..slash] : string.Empty;
    }

    private static string? GetString(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static uint? GetUInt(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number)
            return null;
        return value.TryGetUInt32(out var result) ? result : null;
    }
}
