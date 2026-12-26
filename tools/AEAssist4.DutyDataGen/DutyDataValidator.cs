using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AEAssist4.DutyFlow;
using AEAssist4.Mechanics;
using AEAssist4.Scripting;

namespace AEAssist4.DutyDataGen;

/// <summary>Duty data package offline strict validation report.</summary>
public sealed class DutyDataValidationReport
{
    /// <summary>Validated duty metadata count.</summary>
    public int DutyCount { get; set; }
    /// <summary>Strategy JSON file count.</summary>
    public int StrategyFileCount { get; set; }
    /// <summary>Waymark JSON file count.</summary>
    public int WaymarkFileCount { get; set; }
    /// <summary>Flow JSON file count.</summary>
    public int FlowFileCount { get; set; }
    /// <summary>Total C# script file count (encounter scripts + flow scripts).</summary>
    public int ScriptFileCount { get; set; }
    /// <summary>Encounter script directory count validated via Roslyn.</summary>
    public int EncounterScriptGroupCount { get; set; }
    /// <summary>Encounter script groups compiled freshly during this run.</summary>
    public int CompiledScriptGroupCount { get; set; }
    /// <summary>Encounter script groups loaded from disk SHA-256 cache.</summary>
    public int CachedScriptGroupCount { get; set; }
    /// <summary>Encounter script groups failing ScriptSafetyPolicy scanning.</summary>
    public int SafetyFailureCount { get; set; }
    /// <summary>Elapsed milliseconds for parallel Roslyn script validation.</summary>
    public long ScriptValidationElapsedMs { get; set; }
    /// <summary>All validation errors (ASCII).</summary>
    public List<string> Errors { get; } = [];
    /// <summary>All validation warnings (ASCII).</summary>
    public List<string> Warnings { get; } = [];
    /// <summary>Whether validation succeeded with zero errors.</summary>
    public bool IsSuccess => Errors.Count == 0;
}

/// <summary>
/// Strict offline validator for <c>data/duties/</c>:
/// verifies manifest/metadata parity, strategies/waymarks parity, DutyFlow graphs,
/// flow-script pre-scan checks, and parallel SHA-256 cached Roslyn compilation +
/// <see cref="ScriptSafetyPolicy.CreateTrustEcsPolicy"/> semantic validation +
/// concrete <see cref="IEncounterScript"/> instantiation across all <c>scripts/*/*.cs</c>.
/// </summary>
public static partial class DutyDataValidator
{
    private const long MaxScriptFileBytes = 1024L * 1024L;
    private static readonly FrozenDictionary<string, Assembly> MechanicsSharedAssemblies = CreateSharedAssemblies();

    private static FrozenDictionary<string, Assembly> CreateSharedAssemblies()
    {
        var mechanicsAssembly = typeof(EncounterModule).Assembly;
        var simpleName = mechanicsAssembly.GetName().Name ?? "AEAssist4.Mechanics";
        return new Dictionary<string, Assembly>(1, StringComparer.OrdinalIgnoreCase)
        {
            [simpleName] = mechanicsAssembly
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    private static readonly string[] ForbiddenScriptNamespacesAndTypes =
    [
        "IRunBlackboard",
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
        "System.Environment",
        "System.AppDomain",
        "System.Activator",
        "System.Console",
        "System.GC",
        "System.Runtime.CompilerServices.Unsafe",
        "System.Runtime.CompilerServices.RuntimeHelpers",
        "Microsoft.Win32",
        "AEAssist4.Framework",
        "AEAssist4.Modules",
        "AEAssist4.Loader",
    ];

    private static readonly Regex[] ForbiddenScriptPatterns =
    [
        BuildWordBoundaryRegex("unsafe"),
        BuildWordBoundaryRegex("extern"),
        BuildWordBoundaryRegex("dynamic"),
        new(@"\bSetPos\s*\(", RegexOptions.Compiled | RegexOptions.CultureInvariant),
        new(@"\bSetPosition\s*\(", RegexOptions.Compiled | RegexOptions.CultureInvariant),
    ];

    private static Regex BuildWordBoundaryRegex(string keyword) =>
        new($@"\b{Regex.Escape(keyword)}\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    [GeneratedRegex(@"^[A-Za-z0-9_-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex ValidScriptKeyRegex();

    /// <summary>Runs full strict offline validation on <paramref name="rootDir"/>.</summary>
    public static DutyDataValidationReport ValidateDirectory(string rootDir, string? scriptCacheDir = null, bool bypassScriptCache = false)
        => ValidateDirectory(rootDir, scriptCacheDir, bypassScriptCache, dutyFilter: null);

    /// <summary>
    /// Runs strict offline validation on <paramref name="rootDir"/>. When <paramref name="dutyFilter"/>
    /// is non-empty, only matching duty keys (and their strategies, waymarks, flows, and scripts) are validated.
    /// </summary>
    public static DutyDataValidationReport ValidateDirectory(
        string rootDir,
        string? scriptCacheDir,
        bool bypassScriptCache,
        IReadOnlyCollection<string>? dutyFilter)
    {
        var report = new DutyDataValidationReport();
        if (string.IsNullOrWhiteSpace(rootDir) || !Directory.Exists(rootDir))
        {
            report.Errors.Add($"Data directory not found: {rootDir}");
            return report;
        }

        HashSet<string>? filterSet = null;
        if (dutyFilter is { Count: > 0 })
        {
            filterSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in dutyFilter)
            {
                if (!string.IsNullOrWhiteSpace(raw))
                    filterSet.Add(raw.Trim());
            }
            if (filterSet.Count == 0)
                filterSet = null;
        }

        var fullRoot = Path.GetFullPath(rootDir);
        var manifestPath = Path.Combine(fullRoot, "manifest.json");
        if (!File.Exists(manifestPath))
        {
            report.Errors.Add($"Missing manifest.json at: {manifestPath}");
            return report;
        }

        var manifest = TryDeserialize(manifestPath, MechanicsJsonContext.Default.DutyManifest, "manifest", report);
        if (manifest is null)
            return report;

        if (manifest.SchemaVersion != DutyManifest.CurrentSchemaVersion)
            report.Errors.Add($"[manifest] Unsupported schemaVersion {manifest.SchemaVersion}; expected {DutyManifest.CurrentSchemaVersion}.");

        var dutiesPath = ResolveContainedPath(fullRoot, manifest.DutiesFile, "manifest.dutiesFile", report);
        if (dutiesPath is null)
            return report;

        if (!File.Exists(dutiesPath))
        {
            report.Errors.Add($"Missing duties metadata file: {manifest.DutiesFile}");
            return report;
        }

        var dutiesDoc = TryDeserialize(dutiesPath, MechanicsJsonContext.Default.DutiesMetadataDocument, manifest.DutiesFile, report);
        if (dutiesDoc is null)
            return report;

        if (dutiesDoc.SchemaVersion != DutyManifest.CurrentSchemaVersion)
            report.Errors.Add($"[{manifest.DutiesFile}] Unsupported schemaVersion {dutiesDoc.SchemaVersion}; expected {DutyManifest.CurrentSchemaVersion}.");

        var metaByKey = ValidateMetadata(dutiesDoc, report);
        var metaByTerr = new Dictionary<uint, DutyMetadataEntry>();
        foreach (var d in dutiesDoc.Duties)
        {
            if (d.TerritoryId != 0u)
                metaByTerr.TryAdd(d.TerritoryId, d);
        }

        report.DutyCount = dutiesDoc.Duties.Count;

        var seenManifestKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenManifestTerr = new HashSet<uint>();
        var seenManifestCfc = new HashSet<uint>();
        var manifestByKey = new Dictionary<string, DutyManifestEntry>(StringComparer.OrdinalIgnoreCase);
        var manifestByScriptDir = new Dictionary<string, DutyManifestEntry>(StringComparer.OrdinalIgnoreCase);
        var matchedTerritories = filterSet is not null ? new HashSet<uint>() : null;
        var matchedKeys = filterSet is not null ? new HashSet<string>(StringComparer.OrdinalIgnoreCase) : null;

        foreach (var entry in manifest.Entries)
        {
            if (string.IsNullOrWhiteSpace(entry.DutyKey))
            {
                report.Errors.Add("Manifest entry has empty dutyKey.");
                continue;
            }

            if (!seenManifestKeys.Add(entry.DutyKey))
                report.Errors.Add($"Duplicate manifest dutyKey: {entry.DutyKey}");

            manifestByKey[entry.DutyKey] = entry;

            if (entry.TerritoryId == 0u || entry.ContentFinderConditionId == 0u)
                report.Errors.Add($"[{entry.DutyKey}] Manifest has zero TerritoryId/CFC.");

            if (entry.TerritoryId != 0u && !seenManifestTerr.Add(entry.TerritoryId))
                report.Errors.Add($"Duplicate manifest territoryId: {entry.TerritoryId} ({entry.DutyKey})");

            if (entry.ContentFinderConditionId != 0u && !seenManifestCfc.Add(entry.ContentFinderConditionId))
                report.Errors.Add($"Duplicate manifest contentFinderConditionId: {entry.ContentFinderConditionId} ({entry.DutyKey})");

            var isSelected = filterSet is null || filterSet.Contains(entry.DutyKey);
            if (!isSelected)
                continue;

            matchedKeys?.Add(entry.DutyKey);
            if (entry.TerritoryId != 0u)
                matchedTerritories?.Add(entry.TerritoryId);

            if (!metaByKey.TryGetValue(entry.DutyKey, out var meta))
            {
                report.Errors.Add($"[{entry.DutyKey}] Manifest entry missing in {manifest.DutiesFile}.");
                continue;
            }

            if (meta.TerritoryId != entry.TerritoryId || meta.ContentFinderConditionId != entry.ContentFinderConditionId)
                report.Errors.Add($"[{entry.DutyKey}] Manifest/metadata ID mismatch.");

            if (entry.HasCustomScript)
            {
                var relScriptDir = entry.GetEffectiveScriptDirectory();
                var scriptDir = ResolveContainedPath(fullRoot, relScriptDir, $"{entry.DutyKey}.hasCustomScript", report);
                if (scriptDir is null || !Directory.Exists(scriptDir) || Directory.GetFiles(scriptDir, "*.cs", SearchOption.AllDirectories).Length == 0)
                    report.Errors.Add($"[{entry.DutyKey}] hasCustomScript=true but no .cs script found under {relScriptDir}.");
                else
                    manifestByScriptDir[Path.TrimEndingDirectorySeparator(Path.GetFullPath(scriptDir))] = entry;
            }

            var stratIds = !string.IsNullOrWhiteSpace(entry.StrategiesFile)
                ? ValidateStrategiesFile(fullRoot, entry, report)
                : null;

            if (!string.IsNullOrWhiteSpace(entry.WaymarksFile))
                ValidateWaymarksFile(fullRoot, entry, meta, stratIds, report);
        }

        if (filterSet is not null && matchedKeys is not null)
        {
            var unknownKeys = filterSet.Where(k => !matchedKeys.Contains(k)).OrderBy(static k => k, StringComparer.OrdinalIgnoreCase).ToArray();
            if (unknownKeys.Length > 0)
                report.Errors.Add($"[validate] Unknown --duty key(s) not found in manifest.json: {string.Join(", ", unknownKeys)}");
            report.DutyCount = matchedKeys.Count;
            if (matchedKeys.Count == 0)
                return report;
        }
        else
        {
            // Reverse parity: every duty in duties.json must be indexed in manifest.json.
            foreach (var d in dutiesDoc.Duties)
            {
                if (!string.IsNullOrWhiteSpace(d.DutyKey) && !seenManifestKeys.Contains(d.DutyKey))
                    report.Errors.Add($"[{d.DutyKey}] Metadata entry missing in manifest.json.");
            }
        }

        var referencedFlowScripts = ValidateFlows(fullRoot, Path.Combine(fullRoot, "flows"), metaByTerr, matchedTerritories, report);
        if (filterSet is null)
            RejectLegacyFactsArtifacts(fullRoot, report);
        var resolvedCacheDir = ResolveDefaultCacheDir(fullRoot, scriptCacheDir);
        ValidateEncounterScriptsRoslyn(Path.Combine(fullRoot, "scripts"), manifestByScriptDir, manifestByKey, matchedKeys, resolvedCacheDir, bypassScriptCache, report);
        ValidateFlowScripts(Path.Combine(fullRoot, "flow-scripts"), referencedFlowScripts, filterSet is not null, report);

        return report;
    }

    private static void RejectLegacyFactsArtifacts(string fullRoot, DutyDataValidationReport report)
    {
        var factsDir = Path.Combine(fullRoot, "facts");
        if (Directory.Exists(factsDir))
            report.Errors.Add("[facts] Legacy JSON mechanic rule directory 'facts/' is forbidden; use pure C# EcsEncounterModule scripts.");

        foreach (var file in Directory.EnumerateFiles(fullRoot, "*.facts.json", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(fullRoot, file).Replace('\\', '/');
            report.Errors.Add($"[facts:{rel}] Legacy '*.facts.json' mechanic rule file is forbidden; use pure C# EcsEncounterModule scripts.");
        }
    }

    private static string ResolveDefaultCacheDir(string fullRoot, string? explicitCacheDir)
    {
        if (!string.IsNullOrWhiteSpace(explicitCacheDir))
            return Path.GetFullPath(explicitCacheDir);

        var parent1 = Directory.GetParent(fullRoot);
        var parent2 = parent1?.Parent;
        if (parent1 is not null
            && parent2 is not null
            && string.Equals(Path.GetFileName(fullRoot), "duties", StringComparison.OrdinalIgnoreCase)
            && string.Equals(parent1.Name, "data", StringComparison.OrdinalIgnoreCase))
        {
            return Path.Combine(parent2.FullName, "artifacts", "script-validate-cache");
        }

        return Path.Combine(Directory.GetCurrentDirectory(), "artifacts", "script-validate-cache");
    }

    internal static string? ResolveContainedPath(string rootDir, string? relativePath, string context, DutyDataValidationReport report)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            report.Errors.Add($"[{context}] Path must not be empty.");
            return null;
        }

        var resolved = TryResolveContainedPath(rootDir, relativePath);
        if (resolved is null)
            report.Errors.Add($"[{context}] Path escapes data directory or is rooted: '{relativePath}'.");
        return resolved;
    }

    internal static string? TryResolveContainedPath(string rootDir, string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath))
            return null;

        if (relativePath.Length >= 2 && relativePath[1] == ':' && char.IsAsciiLetter(relativePath[0]))
            return null;

        var normalized = relativePath.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
        var fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootDir));
        var combined = Path.GetFullPath(Path.Combine(fullRoot, normalized));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var rootWithSep = fullRoot + Path.DirectorySeparatorChar;
        return combined.StartsWith(rootWithSep, comparison) ? combined : null;
    }

    private static T? TryDeserialize<T>(
        string fullPath,
        System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo,
        string label,
        DutyDataValidationReport report) where T : class
    {
        try
        {
            var doc = JsonSerializer.Deserialize(File.ReadAllText(fullPath), typeInfo);
            if (doc is null)
                report.Errors.Add($"[{label}] File deserialized to null.");
            return doc;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            report.Errors.Add($"[{label}] Failed to read/parse JSON: {ex.Message}");
            return null;
        }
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

    private static HashSet<string>? ValidateStrategiesFile(string rootDir, DutyManifestEntry entry, DutyDataValidationReport report)
    {
        var full = ResolveContainedPath(rootDir, entry.StrategiesFile, $"{entry.DutyKey}:strategiesFile", report);
        if (full is null)
            return null;

        if (!File.Exists(full))
        {
            report.Errors.Add($"[{entry.DutyKey}] Missing strategies file: {entry.StrategiesFile}");
            return null;
        }

        var doc = TryDeserialize(full, MechanicsJsonContext.Default.DutyStrategiesDocument, $"{entry.DutyKey}:strategies", report);
        if (doc is null)
            return null;

        report.StrategyFileCount++;
        if (doc.SchemaVersion != DutyManifest.CurrentSchemaVersion)
            report.Errors.Add($"[{entry.DutyKey}] Strategies schemaVersion {doc.SchemaVersion} != {DutyManifest.CurrentSchemaVersion}.");
        if (!string.Equals(doc.DutyKey, entry.DutyKey, StringComparison.OrdinalIgnoreCase))
            report.Errors.Add($"[{entry.DutyKey}] Strategies dutyKey '{doc.DutyKey}' != manifest '{entry.DutyKey}'.");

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
        var full = ResolveContainedPath(rootDir, entry.WaymarksFile, $"{entry.DutyKey}:waymarksFile", report);
        if (full is null)
            return;

        if (!File.Exists(full))
        {
            report.Errors.Add($"[{entry.DutyKey}] Missing waymarks file: {entry.WaymarksFile}");
            return;
        }

        var doc = TryDeserialize(full, MechanicsJsonContext.Default.DutyWaymarksDocument, $"{entry.DutyKey}:waymarks", report);
        if (doc is null)
            return;

        report.WaymarkFileCount++;
        if (doc.SchemaVersion != DutyManifest.CurrentSchemaVersion)
            report.Errors.Add($"[{entry.DutyKey}] Waymarks schemaVersion {doc.SchemaVersion} != {DutyManifest.CurrentSchemaVersion}.");
        if (!string.Equals(doc.DutyKey, entry.DutyKey, StringComparison.OrdinalIgnoreCase))
            report.Errors.Add($"[{entry.DutyKey}] Waymarks dutyKey '{doc.DutyKey}' != manifest '{entry.DutyKey}'.");
        if (doc.MapId != meta.ContentFinderConditionId)
            report.Errors.Add($"[{entry.DutyKey}] Waymark mapId {doc.MapId} != CFC {meta.ContentFinderConditionId}.");

        var wmIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in doc.Presets)
        {
            if (p.MapId != meta.ContentFinderConditionId)
                report.Errors.Add($"[{entry.DutyKey}] Preset '{p.StrategyId}' mapId {p.MapId} != CFC {meta.ContentFinderConditionId}.");
            if (string.IsNullOrWhiteSpace(p.StrategyId))
                report.Errors.Add($"[{entry.DutyKey}] Waymark preset has empty strategyId.");
            else if (!wmIds.Add(p.StrategyId))
                report.Errors.Add($"[{entry.DutyKey}] Duplicate waymark preset strategyId: {p.StrategyId}");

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

    private static HashSet<string> ValidateFlows(
        string rootDir,
        string flowsDir,
        Dictionary<uint, DutyMetadataEntry> metaByTerr,
        HashSet<uint>? territoryFilter,
        DutyDataValidationReport report)
    {
        var referencedScripts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(flowsDir))
            return referencedScripts;

        var files = Directory.GetFiles(flowsDir, "*.flow.json", SearchOption.TopDirectoryOnly);
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);

        var flowScriptsDir = Path.Combine(rootDir, "flow-scripts");
        foreach (var file in files)
        {
            var fileName = Path.GetFileName(file);
            const string suffix = ".flow.json";
            if (territoryFilter is not null
                && fileName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
                && uint.TryParse(fileName.AsSpan(0, fileName.Length - suffix.Length), out var quickTerrId)
                && !territoryFilter.Contains(quickTerrId))
            {
                continue;
            }

            var doc = TryDeserialize(file, DutyFlowJsonContext.Default.DutyFlowDocument, $"flow:{fileName}", report);
            if (doc is null)
                continue;

            if (territoryFilter is not null && !territoryFilter.Contains(doc.TerritoryId))
                continue;

            report.FlowFileCount++;

            if (fileName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
                && uint.TryParse(fileName.AsSpan(0, fileName.Length - suffix.Length), out var fileTerrId)
                && doc.TerritoryId != fileTerrId)
            {
                report.Errors.Add($"[flow:{fileName}] TerritoryId {doc.TerritoryId} does not match filename '{fileName}'.");
            }

            if (metaByTerr.TryGetValue(doc.TerritoryId, out var meta))
            {
                if (doc.ContentFinderConditionId != 0u && doc.ContentFinderConditionId != meta.ContentFinderConditionId)
                    report.Errors.Add($"[flow:{fileName}] ContentFinderConditionId {doc.ContentFinderConditionId} != metadata {meta.ContentFinderConditionId}.");
            }
            else if (doc.TerritoryId != 0u)
            {
                report.Warnings.Add($"[flow:{fileName}] TerritoryId {doc.TerritoryId} not found in metadata/duties.json.");
            }

            var res = DutyFlowValidator.Validate(doc);
            foreach (var issue in res.Issues)
            {
                var msg = $"[flow:{fileName}] {issue.Code} ({issue.NodeId}): {issue.Message}";
                if (issue.Severity == DutyFlowValidationSeverity.Error)
                    report.Errors.Add(msg);
                else
                    report.Warnings.Add(msg);
            }

            foreach (var node in doc.Nodes)
            {
                if (node is null || node.Kind != DutyFlowNodeKind.Script)
                    continue;

                if (string.IsNullOrWhiteSpace(node.ScriptKey) || !ValidScriptKeyRegex().IsMatch(node.ScriptKey))
                {
                    report.Errors.Add($"[flow:{fileName}] Invalid scriptKey '{node.ScriptKey}' for node '{node.Id}'.");
                    continue;
                }

                var scriptRel = $"{node.ScriptKey}.cs";
                referencedScripts.Add(scriptRel);
                var scriptFull = TryResolveContainedPath(flowScriptsDir, scriptRel);
                if (scriptFull is null || !File.Exists(scriptFull))
                    report.Errors.Add($"[flow:{fileName}] Missing flow script 'flow-scripts/{scriptRel}' for node '{node.Id}'.");
            }
        }

        return referencedScripts;
    }

    private static void ValidateEncounterScriptsRoslyn(
        string scriptsDir,
        Dictionary<string, DutyManifestEntry> manifestByScriptDir,
        Dictionary<string, DutyManifestEntry> manifestByKey,
        HashSet<string>? dutyKeyFilter,
        string cacheDir,
        bool bypassCache,
        DutyDataValidationReport report)
    {
        if (!Directory.Exists(scriptsDir))
            return;

        var subDirs = Directory.GetDirectories(scriptsDir, "*", SearchOption.TopDirectoryOnly);
        Array.Sort(subDirs, StringComparer.OrdinalIgnoreCase);

        var groups = new List<(string GroupKey, string FullDir, string[] Files)>();
        var totalFiles = 0;
        foreach (var dir in subDirs)
        {
            var fullDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir));
            var groupKey = Path.GetFileName(dir);
            if (dutyKeyFilter is not null
                && !manifestByScriptDir.ContainsKey(fullDir)
                && !dutyKeyFilter.Contains(groupKey))
            {
                continue;
            }

            var csFiles = Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories);
            if (csFiles.Length == 0)
                continue;
            Array.Sort(csFiles, static (a, b) =>
            {
                var byName = StringComparer.Ordinal.Compare(Path.GetFileName(a), Path.GetFileName(b));
                return byName != 0 ? byName : StringComparer.Ordinal.Compare(a, b);
            });
            groups.Add((groupKey, fullDir, csFiles));
            totalFiles += csFiles.Length;
        }

        report.ScriptFileCount += totalFiles;
        report.EncounterScriptGroupCount = groups.Count;
        if (groups.Count == 0)
            return;

        Directory.CreateDirectory(cacheDir);
        var sw = Stopwatch.StartNew();
        var compiler = new RoslynScriptCompiler();
        var options = new RoslynScriptCompileOptions
        {
            CacheVersionSalt = "encounter-script-v1",
            AssemblyNamePrefix = "EncScript_",
            LoadContextPrefix = "EncScript",
            SafetyPolicy = ScriptSafetyPolicy.CreateTrustEcsPolicy(),
            AllowUnsafe = false,
            ImplicitGlobalUsingsSource = "global using System;\nglobal using System.Numerics;\n",
            ExtraSharedAssemblies = MechanicsSharedAssemblies,
            BypassCache = bypassCache
        };

        var errors = new ConcurrentQueue<string>();
        var warnings = new ConcurrentQueue<string>();
        var compiledCount = 0;
        var cachedCount = 0;
        var safetyFailCount = 0;

        var maxParallelism = Math.Clamp(Environment.ProcessorCount, 1, 16);
        Parallel.ForEach(
            groups,
            new ParallelOptions { MaxDegreeOfParallelism = maxParallelism },
            group =>
            {
                var sources = new ScriptSource[group.Files.Length];
                for (var i = 0; i < group.Files.Length; i++)
                {
                    var file = group.Files[i];
                    try
                    {
                        var info = new FileInfo(file);
                        if (info.Length > MaxScriptFileBytes)
                        {
                            errors.Enqueue($"[script:{group.GroupKey}] File exceeds size limit ({MaxScriptFileBytes} bytes): {Path.GetFileName(file)}");
                            return;
                        }
                        var rel = Path.GetRelativePath(group.FullDir, file).Replace('\\', '/');
                        sources[i] = new ScriptSource(rel, file, File.ReadAllText(file));
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        errors.Enqueue($"[script:{group.GroupKey}] Failed to read '{Path.GetFileName(file)}': {ex.Message}");
                        return;
                    }
                }

                var result = compiler.CompileOrLoadFromCache(sources, cacheDir, options);
                try
                {
                    if (!result.Success || result.Assembly is null)
                    {
                        var isSafety = false;
                        foreach (var diag in result.Diagnostics)
                        {
                            if (diag.Code.StartsWith("SCRIPT-SEC", StringComparison.OrdinalIgnoreCase)
                                || diag.Code.StartsWith("SEC", StringComparison.OrdinalIgnoreCase)
                                || diag.Code.StartsWith("SSEC", StringComparison.OrdinalIgnoreCase))
                            {
                                isSafety = true;
                                break;
                            }
                        }
                        if (isSafety)
                            Interlocked.Increment(ref safetyFailCount);

                        errors.Enqueue($"[script:{group.GroupKey}] Compile/safety failed: {result.ErrorSummary ?? "unspecified error"}");
                        return;
                    }

                    if (result.FromCache)
                        Interlocked.Increment(ref cachedCount);
                    else
                        Interlocked.Increment(ref compiledCount);

                    Type? scriptType = null;
                    foreach (var type in result.Assembly.GetExportedTypes())
                    {
                        if (type.IsAbstract || type.IsInterface || !typeof(IEncounterScript).IsAssignableFrom(type))
                            continue;
                        if (type.GetConstructor(Type.EmptyTypes) is null)
                            continue;
                        scriptType = type;
                        break;
                    }

                    if (scriptType is null)
                    {
                        errors.Enqueue($"[script:{group.GroupKey}] No concrete public IEncounterScript with parameterless constructor found.");
                        return;
                    }

                    if (Activator.CreateInstance(scriptType) is not IEncounterScript instance)
                    {
                        errors.Enqueue($"[script:{group.GroupKey}] Failed to instantiate {scriptType.Name}.");
                        return;
                    }

                    if (string.IsNullOrWhiteSpace(instance.DutyKey) || instance.TerritoryId == 0u)
                    {
                        errors.Enqueue($"[script:{group.GroupKey}] Invalid DutyKey='{instance.DutyKey}' or TerritoryId={instance.TerritoryId} on {scriptType.Name}.");
                        return;
                    }

                    if (manifestByScriptDir.TryGetValue(group.FullDir, out var manEntry)
                        || manifestByKey.TryGetValue(group.GroupKey, out manEntry))
                    {
                        if (!string.Equals(instance.DutyKey, manEntry.DutyKey, StringComparison.OrdinalIgnoreCase))
                            errors.Enqueue($"[script:{group.GroupKey}] Script DutyKey '{instance.DutyKey}' != manifest '{manEntry.DutyKey}'.");
                        if (instance.TerritoryId != manEntry.TerritoryId)
                            errors.Enqueue($"[script:{group.GroupKey}] Script TerritoryId {instance.TerritoryId} != manifest {manEntry.TerritoryId}.");
                    }

                    ArenaScriptInvariantChecker.CheckRuntimeInstance(group.GroupKey, instance, errors.Enqueue, warnings.Enqueue);
                    ArenaScriptInvariantChecker.CheckSyntaxTrees(group.GroupKey, sources, errors.Enqueue, warnings.Enqueue);
                }
                catch (Exception ex)
                {
                    errors.Enqueue($"[script:{group.GroupKey}] Activation failed: {ex.Message}");
                }
                finally
                {
                    result.LoadContext?.Unload();
                }
            });

        sw.Stop();
        report.ScriptValidationElapsedMs = sw.ElapsedMilliseconds;
        report.CompiledScriptGroupCount = compiledCount;
        report.CachedScriptGroupCount = cachedCount;
        report.SafetyFailureCount = safetyFailCount;

        var sortedErrors = errors.ToArray();
        Array.Sort(sortedErrors, StringComparer.Ordinal);
        report.Errors.AddRange(sortedErrors);

        var sortedWarnings = warnings.ToArray();
        Array.Sort(sortedWarnings, StringComparer.Ordinal);
        report.Warnings.AddRange(sortedWarnings);
    }

    private static void ValidateFlowScripts(string flowScriptsDir, HashSet<string> referencedScripts, bool onlyReferenced, DutyDataValidationReport report)
    {
        if (!Directory.Exists(flowScriptsDir))
            return;

        if (onlyReferenced)
        {
            if (referencedScripts.Count == 0)
                return;
            foreach (var rel in referencedScripts.OrderBy(static r => r, StringComparer.OrdinalIgnoreCase))
            {
                var full = TryResolveContainedPath(flowScriptsDir, rel);
                if (full is not null && File.Exists(full))
                    ValidateSingleScriptPreScan(flowScriptsDir, full, report);
            }
            return;
        }

        var files = ValidateScriptsPreScan(flowScriptsDir, report);
        foreach (var file in files)
        {
            var rel = Path.GetRelativePath(flowScriptsDir, file).Replace('\\', '/');
            if (!referencedScripts.Contains(rel))
                report.Warnings.Add($"[flow-script:{rel}] Orphan flow script is not referenced by any flow document.");
        }
    }

    private static string[] ValidateScriptsPreScan(string scriptsDir, DutyDataValidationReport report)
    {
        if (!Directory.Exists(scriptsDir))
            return [];

        var files = Directory.GetFiles(scriptsDir, "*.cs", SearchOption.AllDirectories);
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);

        foreach (var file in files)
            ValidateSingleScriptPreScan(scriptsDir, file, report);

        return files;
    }

    private static void ValidateSingleScriptPreScan(string scriptsDir, string file, DutyDataValidationReport report)
    {
        report.ScriptFileCount++;
        string raw;
        try
        {
            raw = File.ReadAllText(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            var errName = Path.GetRelativePath(scriptsDir, file).Replace('\\', '/');
            report.Errors.Add($"[script:{errName}] Failed to read file: {ex.Message}");
            return;
        }

        var name = Path.GetRelativePath(scriptsDir, file).Replace('\\', '/');
        var stripped = StripCommentsAndLiterals(raw);
        var compact = CollapseDotWhitespace(stripped);

        foreach (var token in ForbiddenScriptNamespacesAndTypes)
        {
            if (ContainsTokenBoundary(compact, token))
                report.Errors.Add($"[script:{name}] Forbidden token '{token}' found.");
        }

        for (var i = 0; i < ForbiddenScriptPatterns.Length; i++)
        {
            var match = ForbiddenScriptPatterns[i].Match(stripped);
            if (match.Success)
                report.Errors.Add($"[script:{name}] Forbidden syntax '{match.Value.Trim()}' found.");
        }
    }

    private static bool ContainsTokenBoundary(string text, string token)
    {
        var idx = 0;
        while ((idx = text.IndexOf(token, idx, StringComparison.Ordinal)) >= 0)
        {
            var beforeOk = idx == 0 || !IsIdentChar(text[idx - 1]);
            var afterIdx = idx + token.Length;
            var afterOk = afterIdx >= text.Length || !IsIdentChar(text[afterIdx]);
            if (beforeOk && afterOk)
                return true;
            idx += 1;
        }
        return false;
    }

    private static bool IsIdentChar(char c) => char.IsLetterOrDigit(c) || c == '_';

    private static string CollapseDotWhitespace(string text)
    {
        var sb = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (char.IsWhiteSpace(c))
            {
                var prevDot = sb.Length > 0 && sb[^1] == '.';
                var j = i;
                while (j < text.Length && char.IsWhiteSpace(text[j])) j++;
                var nextDot = j < text.Length && text[j] == '.';
                if (prevDot || nextDot)
                {
                    i = j - 1;
                    continue;
                }
            }
            sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>Strips C# comments, string literals, and char literals so pre-scan avoids doc/comment false positives.</summary>
    internal static string StripCommentsAndLiterals(string source)
    {
        var sb = new StringBuilder(source.Length);
        for (var i = 0; i < source.Length; i++)
        {
            var c = source[i];
            var next = i + 1 < source.Length ? source[i + 1] : '\0';

            if (c == '/' && next == '/')
            {
                while (i < source.Length && source[i] != '\n') i++;
                sb.Append('\n');
                continue;
            }

            if (c == '/' && next == '*')
            {
                i += 2;
                while (i + 1 < source.Length && !(source[i] == '*' && source[i + 1] == '/'))
                {
                    if (source[i] == '\n') sb.Append('\n');
                    i++;
                }
                i++;
                sb.Append(' ');
                continue;
            }

            if ((c == '@' && next == '"') || (c == '$' && next == '@' && i + 2 < source.Length && source[i + 2] == '"') || (c == '@' && next == '$' && i + 2 < source.Length && source[i + 2] == '"'))
            {
                i = c == '@' && next == '"' ? i + 2 : i + 3;
                while (i < source.Length)
                {
                    if (source[i] == '"')
                    {
                        if (i + 1 < source.Length && source[i + 1] == '"') { i += 2; continue; }
                        break;
                    }
                    if (source[i] == '\n') sb.Append('\n');
                    i++;
                }
                sb.Append(' ');
                continue;
            }

            if (c == '"')
            {
                i++;
                while (i < source.Length)
                {
                    if (source[i] == '\\') { i += 2; continue; }
                    if (source[i] == '"') break;
                    if (source[i] == '\n') sb.Append('\n');
                    i++;
                }
                sb.Append(' ');
                continue;
            }

            if (c == '\'')
            {
                i++;
                while (i < source.Length)
                {
                    if (source[i] == '\\') { i += 2; continue; }
                    if (source[i] == '\'') break;
                    i++;
                }
                sb.Append(' ');
                continue;
            }

            sb.Append(c);
        }
        return sb.ToString();
    }
}
