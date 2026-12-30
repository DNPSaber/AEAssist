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
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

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
    /// <summary>Optional overworld registry entry count validated.</summary>
    public int OverworldEntryCount { get; set; }
    /// <summary>Optional overworld script group count validated via Roslyn.</summary>
    public int OverworldScriptGroupCount { get; set; }
    /// <summary>Optional deepdungeon/quest-battles JSON file count validated.</summary>
    public int OptionalRegistryFileCount { get; set; }
    /// <summary>All validation errors (ASCII).</summary>
    public List<string> Errors { get; } = [];
    /// <summary>All validation warnings (ASCII).</summary>
    public List<string> Warnings { get; } = [];
    /// <summary>Whether validation succeeded with zero errors.</summary>
    public bool IsSuccess => Errors.Count == 0;
}

/// <summary>
/// Strict offline validator for Pack v2 root (<c>data/packs/_official/</c>):
/// verifies <c>global/duties/{manifest,metadata}.json</c> parity, per-duty <c>strategies.json</c>/<c>waymarks.json</c> parity,
/// <c>duties/&lt;dutyKey&gt;/flow.json</c> graphs, <c>duties/&lt;dutyKey&gt;/flow-script.cs</c> pre-scan checks,
/// optional <c>global/{overworld,deepdungeon,quest-battles}/</c>, and parallel SHA-256 cached Roslyn compilation +
/// <see cref="ScriptSafetyPolicy.CreateTrustEcsPolicy"/> semantic validation +
/// concrete <see cref="IEncounterScript"/> instantiation across all <c>duties/&lt;dutyKey&gt;/scripts/*.cs</c>.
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

    [GeneratedRegex(@"\bScriptKey\b\s*(?:=>|=)\s*""([^""]+)""", RegexOptions.CultureInvariant)]
    private static partial Regex FlowScriptKeyRegex();

    /// <summary>
    /// Normalizes a Pack v2 root argument: accepts canonical <c>&lt;packRoot&gt;</c>
    /// (containing <c>global/duties/manifest.json</c>) and also gracefully maps <c>&lt;packRoot&gt;/duties</c> to its parent pack root.
    /// </summary>
    internal static string ResolvePackRoot(string rootDir)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootDir));
        if (File.Exists(Path.Combine(full, "global", "duties", "manifest.json")))
            return full;
        if (string.Equals(Path.GetFileName(full), "duties", StringComparison.OrdinalIgnoreCase)
            && Directory.GetParent(full) is { } parent
            && File.Exists(Path.Combine(parent.FullName, "global", "duties", "manifest.json")))
            return parent.FullName;
        return full;
    }

    private static string GetEffectivePackScriptDirectory(DutyManifestEntry entry) =>
        !string.IsNullOrWhiteSpace(entry.ScriptDirectory)
            ? entry.ScriptDirectory.Trim()
            : $"duties/{entry.DutyKey}/scripts";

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

        var fullRoot = ResolvePackRoot(rootDir);
        var manifestPath = Path.Combine(fullRoot, "global", "duties", "manifest.json");
        if (!File.Exists(manifestPath))
        {
            report.Errors.Add($"Missing global/duties/manifest.json at: {manifestPath}");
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
                var relScriptDir = GetEffectivePackScriptDirectory(entry);
                var scriptDir = ResolveContainedPath(fullRoot, relScriptDir, $"{entry.DutyKey}.hasCustomScript", report);
                if (scriptDir is null || !Directory.Exists(scriptDir) || Directory.GetFiles(scriptDir, "*.cs", SearchOption.AllDirectories).Length == 0)
                    report.Errors.Add($"[{entry.DutyKey}] hasCustomScript=true but no .cs script found under {relScriptDir}.");
                else
                    manifestByScriptDir[Path.TrimEndingDirectorySeparator(Path.GetFullPath(scriptDir))] = entry;
            }

            var stratResult = !string.IsNullOrWhiteSpace(entry.StrategiesFile)
                ? ValidateStrategiesFile(fullRoot, entry, report)
                : default;

            DutyWaymarksDocument? waymarksDoc = null;
            if (!string.IsNullOrWhiteSpace(entry.WaymarksFile))
                waymarksDoc = ValidateWaymarksFile(fullRoot, entry, meta, stratResult.Ids, report);

            if (stratResult.Doc is not null)
                GroupingGuardrailChecker.ValidateStrategiesIntegrity(entry.DutyKey, stratResult.Doc, waymarksDoc, report.Errors.Add);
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

        var dutiesDir = Path.Combine(fullRoot, "duties");
        var referencedFlowScripts = ValidateFlows(fullRoot, dutiesDir, metaByTerr, matchedTerritories, report);
        if (filterSet is null)
            RejectLegacyFactsArtifacts(fullRoot, report);
        var resolvedCacheDir = ResolveDefaultCacheDir(fullRoot, scriptCacheDir);
        ValidateEncounterScriptsRoslyn(dutiesDir, manifestByScriptDir, manifestByKey, matchedKeys, resolvedCacheDir, bypassScriptCache, report);
        ValidateFlowScripts(fullRoot, dutiesDir, referencedFlowScripts, filterSet is not null, report);

        if (filterSet is null)
        {
            ValidateOptionalOverworld(fullRoot, resolvedCacheDir, bypassScriptCache, report);
            ValidateOptionalDeepDungeon(fullRoot, report);
            ValidateOptionalQuestBattles(fullRoot, report);
        }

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
        var parent3 = parent2?.Parent;
        if (parent1 is not null
            && parent2 is not null
            && parent3 is not null
            && string.Equals(parent1.Name, "packs", StringComparison.OrdinalIgnoreCase)
            && string.Equals(parent2.Name, "data", StringComparison.OrdinalIgnoreCase))
        {
            return Path.Combine(parent3.FullName, "artifacts", "script-validate-cache");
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

    private static (DutyStrategiesDocument? Doc, HashSet<string>? Ids) ValidateStrategiesFile(string rootDir, DutyManifestEntry entry, DutyDataValidationReport report)
    {
        var full = ResolveContainedPath(rootDir, entry.StrategiesFile, $"{entry.DutyKey}:strategiesFile", report);
        if (full is null)
            return default;

        if (!File.Exists(full))
        {
            report.Errors.Add($"[{entry.DutyKey}] Missing strategies file: {entry.StrategiesFile}");
            return default;
        }

        var doc = TryDeserialize(full, MechanicsJsonContext.Default.DutyStrategiesDocument, $"{entry.DutyKey}:strategies", report);
        if (doc is null)
            return default;

        report.StrategyFileCount++;
        if (doc.SchemaVersion != DutyManifest.CurrentSchemaVersion)
            report.Errors.Add($"[{entry.DutyKey}] Strategies schemaVersion {doc.SchemaVersion} != {DutyManifest.CurrentSchemaVersion}.");
        if (!string.Equals(doc.DutyKey, entry.DutyKey, StringComparison.OrdinalIgnoreCase))
            report.Errors.Add($"[{entry.DutyKey}] Strategies dutyKey '{doc.DutyKey}' != manifest '{entry.DutyKey}'.");

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in doc.Strategies)
        {
            if (s is null || string.IsNullOrWhiteSpace(s.StrategyId))
                report.Errors.Add($"[{entry.DutyKey}] Strategy entry has empty strategyId.");
            else if (!ids.Add(s.StrategyId))
                report.Errors.Add($"[{entry.DutyKey}] Duplicate strategyId: {s.StrategyId}");
        }
        return (doc, ids);
    }

    private static DutyWaymarksDocument? ValidateWaymarksFile(
        string rootDir,
        DutyManifestEntry entry,
        DutyMetadataEntry meta,
        HashSet<string>? strategyIds,
        DutyDataValidationReport report)
    {
        var full = ResolveContainedPath(rootDir, entry.WaymarksFile, $"{entry.DutyKey}:waymarksFile", report);
        if (full is null)
            return null;

        if (!File.Exists(full))
        {
            report.Errors.Add($"[{entry.DutyKey}] Missing waymarks file: {entry.WaymarksFile}");
            return null;
        }

        var doc = TryDeserialize(full, MechanicsJsonContext.Default.DutyWaymarksDocument, $"{entry.DutyKey}:waymarks", report);
        if (doc is null)
            return null;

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

        return doc;
    }

    private static HashSet<string> ValidateFlows(
        string packRoot,
        string dutiesDir,
        Dictionary<uint, DutyMetadataEntry> metaByTerr,
        HashSet<uint>? territoryFilter,
        DutyDataValidationReport report)
    {
        var referencedScripts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(dutiesDir))
            return referencedScripts;

        var dutyDirs = Directory.GetDirectories(dutiesDir, "*", SearchOption.TopDirectoryOnly);
        Array.Sort(dutyDirs, StringComparer.OrdinalIgnoreCase);

        foreach (var dutyDir in dutyDirs)
        {
            var dutyKey = Path.GetFileName(dutyDir);
            if (dutyKey.StartsWith('.'))
                continue;
            var file = Path.Combine(dutyDir, "flow.json");
            if (!File.Exists(file))
                continue;

            var label = $"duties/{dutyKey}/flow.json";
            var doc = TryDeserialize(file, DutyFlowJsonContext.Default.DutyFlowDocument, $"flow:{label}", report);
            if (doc is null)
                continue;

            if (territoryFilter is not null && !territoryFilter.Contains(doc.TerritoryId))
                continue;

            report.FlowFileCount++;

            if (!string.Equals(doc.DutyKey, dutyKey, StringComparison.OrdinalIgnoreCase))
                report.Errors.Add($"[flow:{label}] dutyKey '{doc.DutyKey}' does not match directory '{dutyKey}'.");

            if (metaByTerr.TryGetValue(doc.TerritoryId, out var meta))
            {
                if (doc.ContentFinderConditionId != 0u && doc.ContentFinderConditionId != meta.ContentFinderConditionId)
                    report.Errors.Add($"[flow:{label}] ContentFinderConditionId {doc.ContentFinderConditionId} != metadata {meta.ContentFinderConditionId}.");
            }
            else if (doc.TerritoryId != 0u)
            {
                report.Warnings.Add($"[flow:{label}] TerritoryId {doc.TerritoryId} not found in global/duties/metadata.json.");
            }

            var res = DutyFlowValidator.Validate(doc);
            foreach (var issue in res.Issues)
            {
                var msg = $"[flow:{label}] {issue.Code} ({issue.NodeId}): {issue.Message}";
                if (issue.Severity == DutyFlowValidationSeverity.Error)
                    report.Errors.Add(msg);
                else
                    report.Warnings.Add(msg);
            }

            var siblingFlowScript = Path.Combine(dutyDir, "flow-script.cs");
            string? siblingScriptKey = null;
            if (File.Exists(siblingFlowScript))
            {
                var m = FlowScriptKeyRegex().Match(File.ReadAllText(siblingFlowScript));
                if (m.Success)
                    siblingScriptKey = m.Groups[1].Value;
            }

            foreach (var node in doc.Nodes)
            {
                if (node is null || node.Kind != DutyFlowNodeKind.Script)
                    continue;

                if (string.IsNullOrWhiteSpace(node.ScriptKey) || !ValidScriptKeyRegex().IsMatch(node.ScriptKey))
                {
                    report.Errors.Add($"[flow:{label}] Invalid scriptKey '{node.ScriptKey}' for node '{node.Id}'.");
                    continue;
                }

                var relScript = $"duties/{dutyKey}/flow-script.cs";
                referencedScripts.Add(relScript);
                if (!File.Exists(siblingFlowScript))
                {
                    report.Errors.Add($"[flow:{label}] Missing sibling flow script '{relScript}' for node '{node.Id}' (scriptKey='{node.ScriptKey}').");
                }
                else if (!string.Equals(siblingScriptKey, node.ScriptKey, StringComparison.OrdinalIgnoreCase))
                {
                    report.Errors.Add($"[flow:{label}] Sibling '{relScript}' ScriptKey '{siblingScriptKey ?? "<missing>"}' does not match node '{node.Id}' scriptKey '{node.ScriptKey}'.");
                }
            }
        }

        _ = packRoot;
        return referencedScripts;
    }

    private static void ValidateEncounterScriptsRoslyn(
        string dutiesDir,
        Dictionary<string, DutyManifestEntry> manifestByScriptDir,
        Dictionary<string, DutyManifestEntry> manifestByKey,
        HashSet<string>? dutyKeyFilter,
        string cacheDir,
        bool bypassCache,
        DutyDataValidationReport report)
    {
        if (!Directory.Exists(dutiesDir))
            return;

        var dutyDirs = Directory.GetDirectories(dutiesDir, "*", SearchOption.TopDirectoryOnly);
        Array.Sort(dutyDirs, StringComparer.OrdinalIgnoreCase);

        var groups = new List<(string GroupKey, string FullDir, string[] Files)>();
        var totalFiles = 0;
        foreach (var dutyDir in dutyDirs)
        {
            var groupKey = Path.GetFileName(dutyDir);
            if (groupKey.StartsWith('.'))
                continue;
            var scriptsSubDir = Path.Combine(dutyDir, "scripts");
            if (!Directory.Exists(scriptsSubDir))
                continue;

            var fullDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(scriptsSubDir));
            if (dutyKeyFilter is not null
                && !manifestByScriptDir.ContainsKey(fullDir)
                && !dutyKeyFilter.Contains(groupKey))
            {
                continue;
            }

            var csFiles = Directory.GetFiles(scriptsSubDir, "*.cs", SearchOption.AllDirectories);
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
                    CheckEmptyRegisterBossCalls(group.GroupKey, sources, errors.Enqueue);
                    GroupingGuardrailChecker.CheckSyntaxTrees(group.GroupKey, sources, errors.Enqueue);
                    HazardAndActionGuardrailChecker.CheckSyntaxTrees(group.GroupKey, sources, errors.Enqueue, warnings.Enqueue);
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

    [GeneratedRegex(@"\bTODO\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TodoMarkerRegex();

    internal static void CheckEmptyRegisterBossCalls(string groupKey, ScriptSource[] sources, Action<string> addError)
    {
        for (var i = 0; i < sources.Length; i++)
        {
            var src = sources[i];
            if (string.IsNullOrEmpty(src.SourceText))
                continue;

            var root = CSharpSyntaxTree.ParseText(src.SourceText, path: src.RelativePath).GetRoot();
            foreach (var inv in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                var methodName = inv.Expression switch
                {
                    IdentifierNameSyntax id => id.Identifier.ValueText,
                    MemberAccessExpressionSyntax ma => ma.Name.Identifier.ValueText,
                    _ => null
                };
                if (methodName != "RegisterBoss")
                    continue;

                var args = inv.ArgumentList.Arguments;
                ArgumentSyntax? oidArg = null;
                foreach (var a in args)
                {
                    if (a.NameColon is not null && string.Equals(a.NameColon.Name.Identifier.ValueText, "bossDataIds", StringComparison.Ordinal))
                    {
                        oidArg = a;
                        break;
                    }
                }
                if (oidArg is null && args.Count >= 2 && args[1].NameColon is null)
                    oidArg = args[1];

                if (oidArg is null || !IsEmptyOidArrayExpression(oidArg.Expression))
                    continue;

                var line = inv.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                addError($"[script:{groupKey}] {src.RelativePath}:{line} RegisterBoss(...) has an empty boss OID array; provide at least one non-zero DataId.");
            }
        }
    }

    private static bool IsEmptyOidArrayExpression(ExpressionSyntax expr) =>
        expr switch
        {
            ParenthesizedExpressionSyntax p => IsEmptyOidArrayExpression(p.Expression),
            CollectionExpressionSyntax c => c.Elements.Count == 0,
            ImplicitArrayCreationExpressionSyntax ia => ia.Initializer.Expressions.Count == 0,
            ArrayCreationExpressionSyntax ac =>
                (ac.Initializer is not null && ac.Initializer.Expressions.Count == 0)
                || (ac.Initializer is null
                    && ac.Type.RankSpecifiers.Count > 0
                    && ac.Type.RankSpecifiers[0].Sizes.Count == 1
                    && ac.Type.RankSpecifiers[0].Sizes[0] is LiteralExpressionSyntax lit
                    && lit.Token.Value is 0 or 0u or 0L or 0UL),
            InvocationExpressionSyntax inv when inv.Expression is MemberAccessExpressionSyntax ma
                && ma.Name is GenericNameSyntax gn
                && gn.Identifier.ValueText == "Empty"
                && inv.ArgumentList.Arguments.Count == 0 => true,
            _ => false
        };

    private static void ValidateOptionalOverworld(string fullRoot, string cacheDir, bool bypassCache, DutyDataValidationReport report)
    {
        var overworldDir = Path.Combine(fullRoot, "global", "overworld");
        if (!Directory.Exists(overworldDir))
            return;

        var registryPath = Path.Combine(overworldDir, "overworld.json");
        var seenEntryKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenScriptPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var groupsByDir = new Dictionary<string, (string GroupKey, string FullDir, string[] Files)>(StringComparer.OrdinalIgnoreCase);

        if (File.Exists(registryPath))
        {
            if (HasUtf8Bom(registryPath))
                report.Errors.Add("[overworld:overworld.json] File must not contain a UTF-8 BOM.");

            var doc = TryDeserialize(registryPath, MechanicsJsonContext.Default.OverworldRegistryDocument, "overworld:overworld.json", report);
            if (doc is not null)
            {
                if (doc.SchemaVersion != DutyManifest.CurrentSchemaVersion)
                    report.Errors.Add($"[overworld:overworld.json] Unsupported schemaVersion {doc.SchemaVersion}; expected {DutyManifest.CurrentSchemaVersion}.");

                report.OverworldEntryCount = doc.Entries.Count;
                for (var i = 0; i < doc.Entries.Count; i++)
                {
                    var entry = doc.Entries[i];
                    if (entry is null)
                    {
                        report.Errors.Add($"[overworld:overworld.json] Entry[{i}] is null.");
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(entry.EntryKey))
                    {
                        report.Errors.Add($"[overworld:overworld.json] Entry[{i}] has empty entryKey.");
                        continue;
                    }

                    if (!seenEntryKeys.Add(entry.EntryKey))
                        report.Errors.Add($"[overworld:overworld.json] Duplicate entryKey: {entry.EntryKey}");

                    if (entry.DataId == 0u)
                        report.Errors.Add($"[overworld:{entry.EntryKey}] DataId must be non-zero.");

                    if (string.IsNullOrWhiteSpace(entry.Name))
                        report.Errors.Add($"[overworld:{entry.EntryKey}] Name must not be empty.");

                    if (!entry.HasCustomScript)
                        continue;

                    var scriptDir = ResolveOverworldScriptDir(fullRoot, overworldDir, entry.EntryKey);
                    if (scriptDir is null)
                    {
                        report.Errors.Add($"[overworld:{entry.EntryKey}] hasCustomScript=true but no .cs script directory found under overworld/scripts/{entry.EntryKey}, overworld/{entry.EntryKey}, or scripts/{entry.EntryKey}.");
                        continue;
                    }

                    var normDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(scriptDir));
                    var csFiles = Directory.GetFiles(normDir, "*.cs", SearchOption.AllDirectories);
                    if (csFiles.Length == 0)
                    {
                        report.Errors.Add($"[overworld:{entry.EntryKey}] hasCustomScript=true but directory '{Path.GetRelativePath(fullRoot, normDir).Replace('\\', '/')}' contains no .cs files.");
                        continue;
                    }

                    Array.Sort(csFiles, StringComparer.OrdinalIgnoreCase);
                    foreach (var file in csFiles)
                    {
                        var relToRoot = Path.GetRelativePath(fullRoot, file).Replace('\\', '/');
                        if (!seenScriptPaths.Add(relToRoot))
                            report.Errors.Add($"[overworld:{entry.EntryKey}] Duplicate script path reference: {relToRoot}");
                    }

                    groupsByDir.TryAdd(normDir, (entry.EntryKey, normDir, csFiles));
                }
            }
        }

        // Also discover any standalone script groups under overworld/scripts/.
        var owScriptsRoot = Path.Combine(overworldDir, "scripts");
        if (Directory.Exists(owScriptsRoot))
        {
            var subDirs = Directory.GetDirectories(owScriptsRoot, "*", SearchOption.TopDirectoryOnly);
            Array.Sort(subDirs, StringComparer.OrdinalIgnoreCase);
            foreach (var dir in subDirs)
            {
                var normDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir));
                if (groupsByDir.ContainsKey(normDir))
                    continue;
                var csFiles = Directory.GetFiles(normDir, "*.cs", SearchOption.AllDirectories);
                if (csFiles.Length == 0)
                    continue;
                Array.Sort(csFiles, StringComparer.OrdinalIgnoreCase);
                groupsByDir[normDir] = (Path.GetFileName(normDir), normDir, csFiles);
            }

            var topFiles = Directory.GetFiles(owScriptsRoot, "*.cs", SearchOption.TopDirectoryOnly);
            Array.Sort(topFiles, StringComparer.OrdinalIgnoreCase);
            foreach (var file in topFiles)
            {
                var groupKey = Path.GetFileNameWithoutExtension(file);
                groupsByDir.TryAdd(Path.GetFullPath(file), (groupKey, owScriptsRoot, [file]));
            }
        }

        if (groupsByDir.Count == 0)
            return;

        var groups = groupsByDir.Values.OrderBy(static g => g.GroupKey, StringComparer.OrdinalIgnoreCase).ToList();
        report.OverworldScriptGroupCount = groups.Count;

        Directory.CreateDirectory(cacheDir);
        var compiler = new RoslynScriptCompiler();
        var options = new RoslynScriptCompileOptions
        {
            CacheVersionSalt = "overworld-script-v1",
            AssemblyNamePrefix = "OwScript_",
            LoadContextPrefix = "OwScript",
            SafetyPolicy = ScriptSafetyPolicy.CreateTrustEcsPolicy(),
            AllowUnsafe = false,
            ImplicitGlobalUsingsSource = "global using System;\nglobal using System.Numerics;\n",
            ExtraSharedAssemblies = MechanicsSharedAssemblies,
            BypassCache = bypassCache
        };

        var errors = new ConcurrentQueue<string>();
        var warnings = new ConcurrentQueue<string>();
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
                    var rel = Path.GetRelativePath(group.FullDir, file).Replace('\\', '/');
                    try
                    {
                        var bytes = File.ReadAllBytes(file);
                        if (bytes.Length > MaxScriptFileBytes)
                        {
                            errors.Enqueue($"[overworld-script:{group.GroupKey}] File exceeds size limit ({MaxScriptFileBytes} bytes): {rel}");
                            return;
                        }
                        if (HasUtf8Bom(bytes))
                            errors.Enqueue($"[overworld-script:{group.GroupKey}] File must not contain a UTF-8 BOM: {rel}");

                        var text = Encoding.UTF8.GetString(bytes);
                        if (ContainsNonAscii(text))
                            errors.Enqueue($"[overworld-script:{group.GroupKey}] File must be ASCII-only: {rel}");

                        if (TodoMarkerRegex().IsMatch(text))
                            errors.Enqueue($"[overworld-script:{group.GroupKey}] File contains forbidden TODO marker: {rel}");

                        sources[i] = new ScriptSource(rel, file, text);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        errors.Enqueue($"[overworld-script:{group.GroupKey}] Failed to read '{rel}': {ex.Message}");
                        return;
                    }
                }

                var result = compiler.CompileOrLoadFromCache(sources, cacheDir, options);
                try
                {
                    if (!result.Success || result.Assembly is null)
                    {
                        errors.Enqueue($"[overworld-script:{group.GroupKey}] Compile/safety failed: {result.ErrorSummary ?? "unspecified error"}");
                        return;
                    }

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
                        errors.Enqueue($"[overworld-script:{group.GroupKey}] No concrete public IEncounterScript with parameterless constructor found.");
                        return;
                    }

                    if (Activator.CreateInstance(scriptType) is not IEncounterScript instance)
                    {
                        errors.Enqueue($"[overworld-script:{group.GroupKey}] Failed to instantiate {scriptType.Name}.");
                        return;
                    }

                    ArenaScriptInvariantChecker.CheckRuntimeInstance($"overworld:{group.GroupKey}", instance, errors.Enqueue, warnings.Enqueue);
                    ArenaScriptInvariantChecker.CheckSyntaxTrees($"overworld:{group.GroupKey}", sources, errors.Enqueue, warnings.Enqueue);
                    CheckEmptyRegisterBossCalls($"overworld:{group.GroupKey}", sources, errors.Enqueue);
                    GroupingGuardrailChecker.CheckSyntaxTrees($"overworld:{group.GroupKey}", sources, errors.Enqueue);
                    HazardAndActionGuardrailChecker.CheckSyntaxTrees($"overworld:{group.GroupKey}", sources, errors.Enqueue, warnings.Enqueue);
                }
                catch (Exception ex)
                {
                    errors.Enqueue($"[overworld-script:{group.GroupKey}] Activation failed: {ex.Message}");
                }
                finally
                {
                    result.LoadContext?.Unload();
                }
            });

        var sortedErrors = errors.ToArray();
        Array.Sort(sortedErrors, StringComparer.Ordinal);
        report.Errors.AddRange(sortedErrors);

        var sortedWarnings = warnings.ToArray();
        Array.Sort(sortedWarnings, StringComparer.Ordinal);
        report.Warnings.AddRange(sortedWarnings);
    }

    private static string? ResolveOverworldScriptDir(string fullRoot, string overworldDir, string entryKey)
    {
        var candidates = new[]
        {
            TryResolveContainedPath(Path.Combine(overworldDir, "scripts"), entryKey),
            TryResolveContainedPath(overworldDir, entryKey),
            TryResolveContainedPath(Path.Combine(fullRoot, "scripts"), entryKey),
        };
        foreach (var candidate in candidates)
        {
            if (candidate is not null && Directory.Exists(candidate))
                return candidate;
        }
        return null;
    }

    private static void ValidateOptionalDeepDungeon(string fullRoot, DutyDataValidationReport report)
    {
        var dir = Path.Combine(fullRoot, "global", "deepdungeon");
        if (!Directory.Exists(dir))
            return;

        ValidateOptionalJsonFile(dir, "deepdungeon", "trash-casts.json", ["entries", "casts", "rules", "items"], report);
        ValidateOptionalJsonFile(dir, "deepdungeon", "traps.json", ["entries", "traps", "rules", "items"], report);
        ValidateOptionalJsonFile(dir, "deepdungeon", "floors.json", ["entries", "floors", "rules", "items"], report);
    }

    private static void ValidateOptionalQuestBattles(string fullRoot, DutyDataValidationReport report)
    {
        var dir = Path.Combine(fullRoot, "global", "quest-battles");
        if (!Directory.Exists(dir))
            return;

        ValidateOptionalJsonFile(dir, "quest-battles", "quest-flows.json", ["entries", "flows", "quests", "items"], report);
        ValidateOptionalJsonFile(dir, "quest-battles", "roleplay-ids.json", ["entries", "roleplays", "roleplayIds", "ids", "items"], report);
    }

    private static void ValidateOptionalJsonFile(
        string directory,
        string section,
        string fileName,
        string[] expectedArrayKeys,
        DutyDataValidationReport report)
    {
        var fullPath = Path.Combine(directory, fileName);
        if (!File.Exists(fullPath))
            return;

        var label = $"{section}:{fileName}";
        try
        {
            var bytes = File.ReadAllBytes(fullPath);
            if (HasUtf8Bom(bytes))
                report.Errors.Add($"[{label}] File must not contain a UTF-8 BOM.");

            using var doc = JsonDocument.Parse(bytes);
            report.OptionalRegistryFileCount++;
            var root = doc.RootElement;
            if (root.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
            {
                report.Errors.Add($"[{label}] JSON root must be an object or array (got {root.ValueKind}).");
                return;
            }

            if (root.ValueKind != JsonValueKind.Object)
                return;

            if (root.TryGetProperty("schemaVersion", out var versionProp))
            {
                if (versionProp.ValueKind != JsonValueKind.Number || !versionProp.TryGetInt32(out var version) || version <= 0)
                    report.Errors.Add($"[{label}] Field 'schemaVersion' must be a positive integer.");
            }

            for (var i = 0; i < expectedArrayKeys.Length; i++)
            {
                var key = expectedArrayKeys[i];
                if (root.TryGetProperty(key, out var prop) && prop.ValueKind != JsonValueKind.Array)
                    report.Errors.Add($"[{label}] Field '{key}' must be a JSON array (got {prop.ValueKind}).");
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            report.Errors.Add($"[{label}] Failed to read/parse JSON: {ex.Message}");
        }
    }

    private static bool HasUtf8Bom(string path)
    {
        try
        {
            using var fs = File.OpenRead(path);
            if (fs.Length < 3)
                return false;
            Span<byte> header = stackalloc byte[3];
            return fs.Read(header) == 3 && HasUtf8Bom(header);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool HasUtf8Bom(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;

    private static bool ContainsNonAscii(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] > 127)
                return true;
        }
        return false;
    }

    private static void ValidateFlowScripts(string packRoot, string dutiesDir, HashSet<string> referencedScripts, bool onlyReferenced, DutyDataValidationReport report)
    {
        if (!Directory.Exists(dutiesDir))
            return;

        if (onlyReferenced)
        {
            if (referencedScripts.Count == 0)
                return;
            foreach (var rel in referencedScripts.OrderBy(static r => r, StringComparer.OrdinalIgnoreCase))
            {
                var full = TryResolveContainedPath(packRoot, rel);
                if (full is not null && File.Exists(full))
                    ValidateSingleScriptPreScan(packRoot, full, report);
            }
            return;
        }

        var dutyDirs = Directory.GetDirectories(dutiesDir, "*", SearchOption.TopDirectoryOnly);
        Array.Sort(dutyDirs, StringComparer.OrdinalIgnoreCase);
        foreach (var dutyDir in dutyDirs)
        {
            var dutyKey = Path.GetFileName(dutyDir);
            if (dutyKey.StartsWith('.'))
                continue;
            var flowScriptPath = Path.Combine(dutyDir, "flow-script.cs");
            if (!File.Exists(flowScriptPath))
                continue;
            ValidateSingleScriptPreScan(packRoot, flowScriptPath, report);
            var rel = $"duties/{dutyKey}/flow-script.cs";
            if (!referencedScripts.Contains(rel))
                report.Warnings.Add($"[flow-script:{rel}] Orphan flow script is not referenced by sibling flow.json.");
        }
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
