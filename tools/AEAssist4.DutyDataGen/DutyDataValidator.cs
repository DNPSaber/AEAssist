using System.Text.Json;
using AEAssist4.DutyFlow;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyDataGen;

/// <summary>副本数据包离线严格校验报告。</summary>
public sealed class DutyDataValidationReport
{
    /// <summary>已校验副本总数。</summary>
    public int DutyCount { get; set; }
    /// <summary>机制 JSON 文件数。</summary>
    public int MechanicsFileCount { get; set; }
    /// <summary>机制规则总数。</summary>
    public int MechanicsRuleCount { get; set; }
    /// <summary>攻略 JSON 文件数。</summary>
    public int StrategyFileCount { get; set; }
    /// <summary>标点 JSON 文件数。</summary>
    public int WaymarkFileCount { get; set; }
    /// <summary>流程 JSON 文件数。</summary>
    public int FlowFileCount { get; set; }
    /// <summary>非编译绝本脚本文件数。</summary>
    public int ScriptFileCount { get; set; }
    /// <summary>全部错误消息（纯 ASCII）。</summary>
    public List<string> Errors { get; } = [];
    /// <summary>是否零错误。</summary>
    public bool IsSuccess => Errors.Count == 0;
}

/// <summary>
/// 副本纯 JSON 数据包严格校验器：验证 0 死引用、0 TerritoryId 冲突、
/// 0 MapID 错填、0 假规则（trigger.id == 0）、0 Y=0 假流程及脚本安全策略合规性。
/// </summary>
public static class DutyDataValidator
{
    private static readonly string[] ForbiddenScriptTokens =
    [
        "IRunBlackboard",
        "AEAssist4.Trust.EncounterSdk",
        "System.IO",
        "System.Net",
        "System.Diagnostics",
        "System.Reflection",
        "System.Runtime.InteropServices",
        "System.Runtime.Loader",
        "System.Threading",
        "System.Security",
        "System.CodeDom",
        "System.Management",
        "Microsoft.Win32",
        "AEAssist4.Framework",
        "AEAssist4.Modules",
        "AEAssist4.Loader",
        "SetPos(",
        "SetPosition(",
        "unsafe ",
        "extern "
    ];

    /// <summary>对指定 <c>data/duties/</c> 目录执行全量离线严格校验。</summary>
    public static DutyDataValidationReport ValidateDirectory(string rootDir)
    {
        var report = new DutyDataValidationReport();
        if (string.IsNullOrWhiteSpace(rootDir) || !Directory.Exists(rootDir))
        {
            report.Errors.Add($"Data directory not found: {rootDir}");
            return report;
        }

        var manifestPath = Path.Combine(rootDir, "manifest.json");
        if (!File.Exists(manifestPath))
        {
            report.Errors.Add($"Missing manifest.json at: {manifestPath}");
            return report;
        }

        var manifest = JsonSerializer.Deserialize(File.ReadAllText(manifestPath), MechanicsJsonContext.Default.DutyManifest);
        if (manifest is null)
        {
            report.Errors.Add("manifest.json deserialized to null.");
            return report;
        }

        var dutiesPath = Path.Combine(rootDir, manifest.DutiesFile);
        if (!File.Exists(dutiesPath))
        {
            report.Errors.Add($"Missing duties metadata file: {manifest.DutiesFile}");
            return report;
        }

        var dutiesDoc = JsonSerializer.Deserialize(File.ReadAllText(dutiesPath), MechanicsJsonContext.Default.DutiesMetadataDocument);
        if (dutiesDoc is null)
        {
            report.Errors.Add("duties.json deserialized to null.");
            return report;
        }

        var metaByKey = ValidateMetadata(dutiesDoc, report);
        report.DutyCount = dutiesDoc.Duties.Count;

        var seenManifestKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenManifestTerr = new HashSet<uint>();
        foreach (var entry in manifest.Entries)
        {
            if (string.IsNullOrWhiteSpace(entry.DutyKey))
            {
                report.Errors.Add("Manifest entry has empty dutyKey.");
                continue;
            }

            if (!seenManifestKeys.Add(entry.DutyKey))
                report.Errors.Add($"Duplicate manifest dutyKey: {entry.DutyKey}");

            if (entry.TerritoryId == 0u || entry.ContentFinderConditionId == 0u)
                report.Errors.Add($"[{entry.DutyKey}] Manifest has zero TerritoryId/CFC.");

            if (!seenManifestTerr.Add(entry.TerritoryId))
                report.Errors.Add($"Duplicate manifest territoryId: {entry.TerritoryId} ({entry.DutyKey})");

            if (!metaByKey.TryGetValue(entry.DutyKey, out var meta))
            {
                report.Errors.Add($"[{entry.DutyKey}] Manifest entry missing in {manifest.DutiesFile}.");
                continue;
            }

            if (meta.TerritoryId != entry.TerritoryId || meta.ContentFinderConditionId != entry.ContentFinderConditionId)
                report.Errors.Add($"[{entry.DutyKey}] Manifest/metadata ID mismatch.");

            if (!string.IsNullOrWhiteSpace(entry.MechanicsFile))
                ValidateMechanicsFile(rootDir, entry, report);

            var stratIds = !string.IsNullOrWhiteSpace(entry.StrategiesFile)
                ? ValidateStrategiesFile(rootDir, entry, report)
                : null;

            if (!string.IsNullOrWhiteSpace(entry.WaymarksFile))
                ValidateWaymarksFile(rootDir, entry, meta, stratIds, report);
        }

        ValidateFlows(Path.Combine(rootDir, "flows"), report);
        ValidateScripts(Path.Combine(rootDir, "scripts"), report);

        return report;
    }

    private static Dictionary<string, DutyMetadataEntry> ValidateMetadata(DutiesMetadataDocument doc, DutyDataValidationReport report)
    {
        var byKey = new Dictionary<string, DutyMetadataEntry>(StringComparer.OrdinalIgnoreCase);
        var byTerr = new Dictionary<uint, string>();
        var byCfc = new Dictionary<uint, string>();

        foreach (var d in doc.Duties)
        {
            if (string.IsNullOrWhiteSpace(d.DutyKey))
            {
                report.Errors.Add("Metadata entry has empty dutyKey.");
                continue;
            }

            if (!byKey.TryAdd(d.DutyKey, d))
                report.Errors.Add($"Duplicate metadata dutyKey: {d.DutyKey}");

            if (d.TerritoryId == 0u)
                report.Errors.Add($"[{d.DutyKey}] Metadata TerritoryId is 0.");
            else if (!byTerr.TryAdd(d.TerritoryId, d.DutyKey))
                report.Errors.Add($"[{d.DutyKey}] TerritoryId {d.TerritoryId} collides with {byTerr[d.TerritoryId]}.");

            if (d.ContentFinderConditionId == 0u)
                report.Errors.Add($"[{d.DutyKey}] Metadata ContentFinderConditionId is 0.");
            else if (!byCfc.TryAdd(d.ContentFinderConditionId, d.DutyKey))
                report.Errors.Add($"[{d.DutyKey}] CFC {d.ContentFinderConditionId} collides with {byCfc[d.ContentFinderConditionId]}.");

            if (d.TerritoryId != 0u && d.TerritoryId == d.ContentFinderConditionId)
                report.Errors.Add($"[{d.DutyKey}] Suspect TerritoryId == CFC ({d.TerritoryId}).");

            if (d.LocalizedNames is not null)
            {
                var seenLangs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in d.LocalizedNames)
                {
                    if (string.IsNullOrWhiteSpace(kv.Key))
                        report.Errors.Add($"[{d.DutyKey}] LocalizedNames contains an empty language key.");
                    else if (!seenLangs.Add(kv.Key.Trim()))
                        report.Errors.Add($"[{d.DutyKey}] LocalizedNames contains duplicate language key '{kv.Key}'.");

                    if (string.IsNullOrWhiteSpace(kv.Value))
                        report.Errors.Add($"[{d.DutyKey}] LocalizedNames['{kv.Key}'] is empty.");
                }
            }
        }

        return byKey;
    }

    private static void ValidateMechanicsFile(string rootDir, DutyManifestEntry entry, DutyDataValidationReport report)
    {
        var full = Path.Combine(rootDir, entry.MechanicsFile!);
        if (!File.Exists(full))
        {
            report.Errors.Add($"[{entry.DutyKey}] Missing mechanics file: {entry.MechanicsFile}");
            return;
        }

        var doc = JsonSerializer.Deserialize(File.ReadAllText(full), MechanicsJsonContext.Default.DutyMechanicsDocument);
        if (doc is null)
        {
            report.Errors.Add($"[{entry.DutyKey}] Mechanics file deserialized to null.");
            return;
        }

        report.MechanicsFileCount++;
        var stageIds = doc.Stages.Select(static s => s.StageId).ToHashSet(StringComparer.Ordinal);
        foreach (var st in doc.Stages)
            ValidateRules(entry.DutyKey, st.StageId, st.Rules, stageIds, report);
        ValidateRules(entry.DutyKey, "GLOBAL", doc.GlobalRules, stageIds, report);
    }

    private static void ValidateRules(
        string dutyKey,
        string scope,
        List<MechanicRuleDef> rules,
        HashSet<string> stageIds,
        DutyDataValidationReport report)
    {
        for (var i = 0; i < rules.Count; i++)
        {
            var r = rules[i];
            report.MechanicsRuleCount++;
            if (r.Trigger.Kind != MechanicTriggerKind.Timeout && r.Trigger.Id == 0u)
                report.Errors.Add($"[{dutyKey}:{scope}] Rule '{r.RuleId}' has trigger.id == 0.");
            if (r.Shape == MechanicShapeKind.Polygon && (r.Polygon is null || r.Polygon.Count < 3))
                report.Errors.Add($"[{dutyKey}:{scope}] Rule '{r.RuleId}' Polygon has fewer than 3 vertices.");
            if (r.Action == MechanicActionKind.PhaseTransition && (string.IsNullOrWhiteSpace(r.TargetStageId) || !stageIds.Contains(r.TargetStageId)))
                report.Errors.Add($"[{dutyKey}:{scope}] Rule '{r.RuleId}' targets missing stage '{r.TargetStageId}'.");
        }
    }

    private static HashSet<string>? ValidateStrategiesFile(string rootDir, DutyManifestEntry entry, DutyDataValidationReport report)
    {
        var full = Path.Combine(rootDir, entry.StrategiesFile!);
        if (!File.Exists(full))
        {
            report.Errors.Add($"[{entry.DutyKey}] Missing strategies file: {entry.StrategiesFile}");
            return null;
        }

        var doc = JsonSerializer.Deserialize(File.ReadAllText(full), MechanicsJsonContext.Default.DutyStrategiesDocument);
        if (doc is null)
        {
            report.Errors.Add($"[{entry.DutyKey}] Strategies file deserialized to null.");
            return null;
        }

        report.StrategyFileCount++;
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in doc.Strategies)
        {
            if (string.IsNullOrWhiteSpace(s.StrategyId))
                report.Errors.Add($"[{entry.DutyKey}] Strategy entry has empty strategyId.");
            else if (!ids.Add(s.StrategyId))
                report.Errors.Add($"[{entry.DutyKey}] Duplicate strategyId: {s.StrategyId}");
        }
        return ids;
    }

    private static void ValidateWaymarksFile(
        string rootDir,
        DutyManifestEntry entry,
        DutyMetadataEntry meta,
        HashSet<string>? strategyIds,
        DutyDataValidationReport report)
    {
        var full = Path.Combine(rootDir, entry.WaymarksFile!);
        if (!File.Exists(full))
        {
            report.Errors.Add($"[{entry.DutyKey}] Missing waymarks file: {entry.WaymarksFile}");
            return;
        }

        var doc = JsonSerializer.Deserialize(File.ReadAllText(full), MechanicsJsonContext.Default.DutyWaymarksDocument);
        if (doc is null)
        {
            report.Errors.Add($"[{entry.DutyKey}] Waymarks file deserialized to null.");
            return;
        }

        report.WaymarkFileCount++;
        if (doc.MapId != meta.ContentFinderConditionId)
            report.Errors.Add($"[{entry.DutyKey}] Waymark mapId {doc.MapId} != CFC {meta.ContentFinderConditionId}.");

        var wmIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in doc.Presets)
        {
            if (p.MapId != meta.ContentFinderConditionId)
                report.Errors.Add($"[{entry.DutyKey}] Preset '{p.StrategyId}' mapId {p.MapId} != CFC {meta.ContentFinderConditionId}.");
            wmIds.Add(p.StrategyId);
            if (strategyIds is not null && !strategyIds.Contains(p.StrategyId))
                report.Errors.Add($"[{entry.DutyKey}] Waymark strategyId '{p.StrategyId}' missing in strategies file.");
        }

        if (strategyIds is not null)
        {
            foreach (var sid in strategyIds)
            {
                if (!wmIds.Contains(sid))
                    report.Errors.Add($"[{entry.DutyKey}] Strategy '{sid}' has no matching waymark preset.");
            }
        }
    }

    private static void ValidateFlows(string flowsDir, DutyDataValidationReport report)
    {
        if (!Directory.Exists(flowsDir))
            return;

        foreach (var file in Directory.GetFiles(flowsDir, "*.flow.json", SearchOption.TopDirectoryOnly))
        {
            report.FlowFileCount++;
            var doc = JsonSerializer.Deserialize(File.ReadAllText(file), DutyFlowJsonContext.Default.DutyFlowDocument);
            var res = DutyFlowValidator.Validate(doc);
            if (!res.IsValid)
            {
                foreach (var issue in res.Issues)
                {
                    if (issue.Severity == DutyFlowValidationSeverity.Error)
                        report.Errors.Add($"[flow:{Path.GetFileName(file)}] {issue.Code} ({issue.NodeId}): {issue.Message}");
                }
            }
        }
    }

    private static void ValidateScripts(string scriptsDir, DutyDataValidationReport report)
    {
        if (!Directory.Exists(scriptsDir))
            return;

        foreach (var file in Directory.GetFiles(scriptsDir, "*.cs", SearchOption.AllDirectories))
        {
            report.ScriptFileCount++;
            var text = File.ReadAllText(file);
            var name = Path.GetRelativePath(scriptsDir, file).Replace('\\', '/');
            foreach (var token in ForbiddenScriptTokens)
            {
                if (text.Contains(token, StringComparison.Ordinal))
                    report.Errors.Add($"[script:{name}] Forbidden token '{token}' found.");
            }
        }
    }
}
