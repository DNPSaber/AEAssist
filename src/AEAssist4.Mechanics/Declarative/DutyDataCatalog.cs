using System.Text.Json;

namespace AEAssist4.Mechanics;

/// <summary>单一副本聚合数据束（元数据 + 机制规则 + 多攻略目录 + 标点预设）。</summary>
public sealed class DutyDataBundle
{
    /// <summary>统一副本键。</summary>
    public required string DutyKey { get; init; }
    /// <summary>副本元数据。</summary>
    public required DutyMetadataEntry Metadata { get; init; }
    /// <summary>声明式机制文档（纯 C# 脚本绝本可为 null）。</summary>
    public DutyMechanicsDocument? Mechanics { get; init; }
    /// <summary>多攻略目录。</summary>
    public DutyStrategyCatalog Strategies { get; init; } = DutyStrategyCatalog.Empty;
    /// <summary>标点预设文档。</summary>
    public DutyWaymarksDocument? Waymarks { get; init; }
}

/// <summary>目录加载与校验结果摘要。</summary>
public sealed class DutyCatalogLoadReport
{
    /// <summary>已成功加载的副本数。</summary>
    public int LoadedDutyCount { get; internal set; }
    /// <summary>加载或校验错误清单（纯 ASCII）。</summary>
    public List<string> Errors { get; } = [];
    /// <summary>是否零错误。</summary>
    public bool IsSuccess => Errors.Count == 0;
}

/// <summary>
/// 纯 JSON 副本机制数据目录：以 <c>manifest.json</c> 为单一真源加载、严格校验并支持原子热重载。
/// </summary>
public sealed class DutyDataCatalog
{
    private sealed class CatalogSnapshot
    {
        public static readonly CatalogSnapshot Empty = new(
            new Dictionary<string, DutyDataBundle>(StringComparer.OrdinalIgnoreCase),
            [],
            null,
            null,
            null,
            null,
            0);

        public readonly Dictionary<string, DutyDataBundle> ByKey;
        public readonly Dictionary<uint, DutyDataBundle> ByTerritory;
        public readonly DutyManifest? Manifest;
        public readonly string? RootDirectory;
        public readonly string? BundledRootDirectory;
        public readonly string? UserRootDirectory;
        public readonly int ReloadVersion;

        public CatalogSnapshot(
            Dictionary<string, DutyDataBundle> byKey,
            Dictionary<uint, DutyDataBundle> byTerritory,
            DutyManifest? manifest,
            string? rootDirectory,
            string? bundledRootDirectory,
            string? userRootDirectory,
            int reloadVersion)
        {
            ByKey = byKey;
            ByTerritory = byTerritory;
            Manifest = manifest;
            RootDirectory = rootDirectory;
            BundledRootDirectory = bundledRootDirectory;
            UserRootDirectory = userRootDirectory;
            ReloadVersion = reloadVersion;
        }
    }

    private CatalogSnapshot _snapshot = CatalogSnapshot.Empty;

    /// <summary>当前数据目录主根路径（双目录模式下为用户目录）。</summary>
    public string? RootDirectory => Volatile.Read(ref _snapshot).RootDirectory;
    /// <summary>只读内置基线数据目录路径（单目录模式下为 null）。</summary>
    public string? BundledRootDirectory => Volatile.Read(ref _snapshot).BundledRootDirectory;
    /// <summary>可写用户数据目录路径（单目录模式下等同 <see cref="RootDirectory"/>）。</summary>
    public string? UserRootDirectory => Volatile.Read(ref _snapshot).UserRootDirectory;
    /// <summary>当前加载的清单。</summary>
    public DutyManifest? Manifest => Volatile.Read(ref _snapshot).Manifest;
    /// <summary>已加载副本总数。</summary>
    public int Count => Volatile.Read(ref _snapshot).ByKey.Count;
    /// <summary>热重载版本号（每次成功加载递增）。</summary>
    public int ReloadVersion => Volatile.Read(ref _snapshot).ReloadVersion;

    /// <summary>从单目录加载并严格校验全部 JSON 资产。</summary>
    public DutyCatalogLoadReport LoadFromDirectory(string rootDirectory, IMechanicLogger? logger = null)
    {
        var report = new DutyCatalogLoadReport();
        var log = logger ?? NullMechanicLogger.Instance;

        if (string.IsNullOrWhiteSpace(rootDirectory) || !Directory.Exists(rootDirectory))
        {
            report.Errors.Add($"Manifest root directory not found: {rootDirectory}");
            return report;
        }

        var nextByKey = new Dictionary<string, DutyDataBundle>(StringComparer.OrdinalIgnoreCase);
        var nextByTerritory = new Dictionary<uint, DutyDataBundle>();
        var manifest = LoadManifestLayer(
            rootDirectory,
            overrideRoot: null,
            nextByKey,
            nextByTerritory,
            inheritedMetadata: null,
            report,
            required: true,
            out _);
        if (manifest is null)
            return report;

        var nextVersion = Volatile.Read(ref _snapshot).ReloadVersion + 1;
        Volatile.Write(ref _snapshot, new CatalogSnapshot(
            nextByKey, nextByTerritory, manifest, rootDirectory, null, rootDirectory, nextVersion));
        report.LoadedDutyCount = nextByKey.Count;

        if (!report.IsSuccess)
        {
            foreach (var err in report.Errors)
                log.Log(MechanicLogLevel.Warning, $"[DutyDataCatalog] {err}");
        }
        return report;
    }

    /// <summary>
    /// 从只读内置目录与可写用户目录合并加载 JSON 资产：
    /// 先载内置基线；再叠加用户目录下的 <c>manifest.json</c> 条目及同相对路径的覆写 JSON 文件（用户清单可省略 duties.json 以继承内置元数据）。
    /// </summary>
    public DutyCatalogLoadReport LoadFromDirectories(
        string? bundledRootDirectory,
        string? userRootDirectory,
        IMechanicLogger? logger = null)
    {
        var normalizedBundled = NormalizeOptionalDirectory(bundledRootDirectory);
        var normalizedUser = NormalizeOptionalDirectory(userRootDirectory);
        if (normalizedBundled is not null
            && normalizedUser is not null
            && string.Equals(normalizedBundled, normalizedUser, StringComparison.OrdinalIgnoreCase))
        {
            normalizedBundled = null;
        }

        if (normalizedBundled is null)
        {
            return normalizedUser is null
                ? new DutyCatalogLoadReport { Errors = { "No duties directory configured." } }
                : LoadFromDirectory(normalizedUser, logger);
        }

        var report = new DutyCatalogLoadReport();
        var log = logger ?? NullMechanicLogger.Instance;

        var hasBundled = Directory.Exists(normalizedBundled) && File.Exists(Path.Combine(normalizedBundled, "manifest.json"));
        var hasUser = normalizedUser is not null && Directory.Exists(normalizedUser);
        var hasUserManifest = hasUser && File.Exists(Path.Combine(normalizedUser!, "manifest.json"));
        if (!hasBundled && !hasUserManifest)
        {
            report.Errors.Add($"Manifest root directory not found: {normalizedBundled}");
            return report;
        }

        var nextByKey = new Dictionary<string, DutyDataBundle>(StringComparer.OrdinalIgnoreCase);
        var nextByTerritory = new Dictionary<uint, DutyDataBundle>();
        var mergedEntries = new List<DutyManifestEntry>();
        var entryIndexByKey = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, DutyMetadataEntry>? bundledMetadata = null;
        DutyManifest? effectiveManifest = null;

        if (hasBundled)
        {
            var bundledManifest = LoadManifestLayer(
                normalizedBundled,
                hasUser ? normalizedUser : null,
                nextByKey,
                nextByTerritory,
                inheritedMetadata: null,
                report,
                required: true,
                out bundledMetadata);
            if (bundledManifest is not null)
            {
                effectiveManifest = bundledManifest;
                foreach (var entry in bundledManifest.Entries)
                {
                    if (string.IsNullOrWhiteSpace(entry.DutyKey))
                        continue;
                    var key = entry.DutyKey.Trim();
                    entryIndexByKey[key] = mergedEntries.Count;
                    mergedEntries.Add(entry);
                }
            }
        }

        if (hasUserManifest)
        {
            var userManifest = LoadManifestLayer(
                normalizedUser!,
                overrideRoot: null,
                nextByKey,
                nextByTerritory,
                inheritedMetadata: bundledMetadata,
                report,
                required: !hasBundled,
                out _);
            if (userManifest is not null)
            {
                effectiveManifest ??= userManifest;
                foreach (var entry in userManifest.Entries)
                {
                    if (string.IsNullOrWhiteSpace(entry.DutyKey))
                        continue;
                    var key = entry.DutyKey.Trim();
                    if (entryIndexByKey.TryGetValue(key, out var idx))
                        mergedEntries[idx] = entry;
                    else
                    {
                        entryIndexByKey[key] = mergedEntries.Count;
                        mergedEntries.Add(entry);
                    }
                }
            }
        }

        if (effectiveManifest is null)
            return report;

        var mergedManifest = new DutyManifest
        {
            SchemaVersion = effectiveManifest.SchemaVersion,
            DutiesFile = effectiveManifest.DutiesFile,
            Entries = mergedEntries
        };

        var nextVersion = Volatile.Read(ref _snapshot).ReloadVersion + 1;
        Volatile.Write(ref _snapshot, new CatalogSnapshot(
            nextByKey,
            nextByTerritory,
            mergedManifest,
            normalizedUser ?? normalizedBundled,
            normalizedBundled,
            normalizedUser,
            nextVersion));
        report.LoadedDutyCount = nextByKey.Count;

        if (!report.IsSuccess)
        {
            foreach (var err in report.Errors)
                log.Log(MechanicLogLevel.Warning, $"[DutyDataCatalog] {err}");
        }
        return report;
    }

    private static DutyManifest? LoadManifestLayer(
        string rootDirectory,
        string? overrideRoot,
        Dictionary<string, DutyDataBundle> nextByKey,
        Dictionary<uint, DutyDataBundle> nextByTerritory,
        Dictionary<string, DutyMetadataEntry>? inheritedMetadata,
        DutyCatalogLoadReport report,
        bool required,
        out Dictionary<string, DutyMetadataEntry> loadedMetadata)
    {
        loadedMetadata = inheritedMetadata is not null
            ? new Dictionary<string, DutyMetadataEntry>(inheritedMetadata, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, DutyMetadataEntry>(StringComparer.OrdinalIgnoreCase);

        var manifestPath = Path.Combine(rootDirectory, "manifest.json");
        if (!File.Exists(manifestPath))
        {
            if (required)
                report.Errors.Add($"Missing manifest.json at: {manifestPath}");
            return null;
        }

        DutyManifest? manifest;
        try
        {
            var json = File.ReadAllText(manifestPath);
            manifest = JsonSerializer.Deserialize(json, MechanicsJsonContext.Default.DutyManifest);
        }
        catch (Exception ex)
        {
            report.Errors.Add($"Failed to parse manifest.json: {ex.Message}");
            return null;
        }

        if (manifest is null)
        {
            report.Errors.Add("manifest.json deserialized to null.");
            return null;
        }

        var dutiesPath = ResolveLayeredPath(rootDirectory, overrideRoot, manifest.DutiesFile, report, "manifest", "dutiesFile");
        if (dutiesPath is not null && File.Exists(dutiesPath))
        {
            try
            {
                var doc = JsonSerializer.Deserialize(File.ReadAllText(dutiesPath), MechanicsJsonContext.Default.DutiesMetadataDocument);
                if (doc?.Duties is not null)
                {
                    foreach (var d in doc.Duties)
                    {
                        if (!string.IsNullOrWhiteSpace(d.DutyKey))
                            loadedMetadata[d.DutyKey.Trim()] = d;
                    }
                }
            }
            catch (Exception ex)
            {
                report.Errors.Add($"Failed to parse duties file '{manifest.DutiesFile}': {ex.Message}");
            }
        }
        else if (inheritedMetadata is null && dutiesPath is not null)
        {
            // 用户叠加层省略 duties.json 时静默继承内置层元数据（MECH-021）。
            report.Errors.Add($"Missing duties file '{manifest.DutiesFile}' referenced by manifest.json.");
        }

        foreach (var entry in manifest.Entries)
        {
            if (string.IsNullOrWhiteSpace(entry.DutyKey))
            {
                report.Errors.Add("Manifest entry has empty dutyKey.");
                continue;
            }

            var key = entry.DutyKey.Trim();
            if (!loadedMetadata.TryGetValue(key, out var meta))
            {
                meta = new DutyMetadataEntry
                {
                    DutyKey = key,
                    TerritoryId = entry.TerritoryId,
                    ContentFinderConditionId = entry.ContentFinderConditionId,
                    Name = key
                };
            }

            DutyMechanicsDocument? mechanics = null;
            if (!string.IsNullOrWhiteSpace(entry.MechanicsFile))
            {
                var mechPath = ResolveLayeredPath(rootDirectory, overrideRoot, entry.MechanicsFile, report, key, "mechanicsFile");
                if (mechPath is not null && File.Exists(mechPath))
                {
                    try
                    {
                        mechanics = JsonSerializer.Deserialize(File.ReadAllText(mechPath), MechanicsJsonContext.Default.DutyMechanicsDocument);
                        ValidateMechanics(mechanics, key, report.Errors);
                    }
                    catch (Exception ex)
                    {
                        report.Errors.Add($"[{key}] Failed to parse mechanics '{entry.MechanicsFile}': {ex.Message}");
                    }
                }
                else if (mechPath is not null)
                {
                    report.Errors.Add($"[{key}] Missing mechanics file '{entry.MechanicsFile}'.");
                }
            }

            var strategies = DutyStrategyCatalog.Empty;
            if (!string.IsNullOrWhiteSpace(entry.StrategiesFile))
            {
                var stratPath = ResolveLayeredPath(rootDirectory, overrideRoot, entry.StrategiesFile, report, key, "strategiesFile");
                if (stratPath is not null && File.Exists(stratPath))
                {
                    try
                    {
                        var stratDoc = JsonSerializer.Deserialize(File.ReadAllText(stratPath), MechanicsJsonContext.Default.DutyStrategiesDocument);
                        if (stratDoc?.Strategies is not null)
                        {
                            foreach (var s in stratDoc.Strategies)
                            {
                                if (string.IsNullOrWhiteSpace(s.DutyKey)) s.DutyKey = key;
                            }
                            strategies = new DutyStrategyCatalog(stratDoc.Strategies);
                        }
                    }
                    catch (Exception ex)
                    {
                        report.Errors.Add($"[{key}] Failed to parse strategies '{entry.StrategiesFile}': {ex.Message}");
                    }
                }
                else if (stratPath is not null)
                {
                    report.Errors.Add($"[{key}] Missing strategies file '{entry.StrategiesFile}'.");
                }
            }

            DutyWaymarksDocument? waymarks = null;
            if (!string.IsNullOrWhiteSpace(entry.WaymarksFile))
            {
                var wmPath = ResolveLayeredPath(rootDirectory, overrideRoot, entry.WaymarksFile, report, key, "waymarksFile");
                if (wmPath is not null && File.Exists(wmPath))
                {
                    try
                    {
                        waymarks = JsonSerializer.Deserialize(File.ReadAllText(wmPath), MechanicsJsonContext.Default.DutyWaymarksDocument);
                    }
                    catch (Exception ex)
                    {
                        report.Errors.Add($"[{key}] Failed to parse waymarks '{entry.WaymarksFile}': {ex.Message}");
                    }
                }
                else if (wmPath is not null)
                {
                    report.Errors.Add($"[{key}] Missing waymarks file '{entry.WaymarksFile}'.");
                }
            }

            var bundle = new DutyDataBundle
            {
                DutyKey = key,
                Metadata = meta,
                Mechanics = mechanics,
                Strategies = strategies,
                Waymarks = waymarks
            };

            if (nextByKey.TryGetValue(key, out var prevBundle))
            {
                var prevTid = prevBundle.Metadata.TerritoryId;
                if (prevTid != 0u && nextByTerritory.TryGetValue(prevTid, out var mapped) && ReferenceEquals(mapped, prevBundle))
                    nextByTerritory.Remove(prevTid);
            }

            nextByKey[key] = bundle;
            var tid = meta.TerritoryId != 0u ? meta.TerritoryId : entry.TerritoryId;
            if (tid != 0u)
                nextByTerritory[tid] = bundle;
        }

        return manifest;
    }

    private static string? ResolveLayeredPath(
        string baseRoot,
        string? overrideRoot,
        string relativePath,
        DutyCatalogLoadReport report,
        string scope,
        string fieldName)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
            return null;
        if (Path.IsPathRooted(relativePath))
        {
            report.Errors.Add($"[{scope}] Rejected rooted path in {fieldName}: '{relativePath}'.");
            return null;
        }

        if (!string.IsNullOrWhiteSpace(overrideRoot))
        {
            var overrideFull = TryCombineUnderRoot(overrideRoot, relativePath);
            if (overrideFull is null)
            {
                report.Errors.Add($"[{scope}] Rejected path traversal in {fieldName}: '{relativePath}'.");
                return null;
            }
            if (File.Exists(overrideFull))
                return overrideFull;
        }

        var baseFull = TryCombineUnderRoot(baseRoot, relativePath);
        if (baseFull is null)
        {
            report.Errors.Add($"[{scope}] Rejected path traversal in {fieldName}: '{relativePath}'.");
            return null;
        }
        return baseFull;
    }

    private static string? TryCombineUnderRoot(string root, string relativePath)
    {
        var fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var combined = Path.GetFullPath(Path.Combine(fullRoot, relativePath));
        var prefix = fullRoot + Path.DirectorySeparatorChar;
        return combined.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            || string.Equals(combined, fullRoot, StringComparison.OrdinalIgnoreCase)
            ? combined
            : null;
    }

    private static string? NormalizeOptionalDirectory(string? path)
        => string.IsNullOrWhiteSpace(path) ? null : Path.TrimEndingDirectorySeparator(Path.GetFullPath(path.Trim()));

    /// <summary>热重载当前目录（单目录或双目录叠加）。</summary>
    public DutyCatalogLoadReport Reload(IMechanicLogger? logger = null)
    {
        var snap = Volatile.Read(ref _snapshot);
        if (!string.IsNullOrWhiteSpace(snap.BundledRootDirectory))
            return LoadFromDirectories(snap.BundledRootDirectory, snap.UserRootDirectory, logger);

        return string.IsNullOrWhiteSpace(snap.RootDirectory)
            ? new DutyCatalogLoadReport { Errors = { "Catalog has not been loaded yet." } }
            : LoadFromDirectory(snap.RootDirectory, logger);
    }

    /// <summary>按统一 dutyKey 查询副本束。</summary>
    public bool TryGetByDutyKey(string? dutyKey, out DutyDataBundle bundle)
    {
        var snap = Volatile.Read(ref _snapshot);
        if (!string.IsNullOrWhiteSpace(dutyKey) && snap.ByKey.TryGetValue(dutyKey.Trim(), out var found))
        {
            bundle = found;
            return true;
        }
        bundle = null!;
        return false;
    }

    /// <summary>按真实 TerritoryId 查询副本束。</summary>
    public bool TryGetByTerritoryId(uint territoryId, out DutyDataBundle bundle)
    {
        var snap = Volatile.Read(ref _snapshot);
        if (territoryId != 0u && snap.ByTerritory.TryGetValue(territoryId, out var found))
        {
            bundle = found;
            return true;
        }
        bundle = null!;
        return false;
    }

    private static void ValidateMechanics(DutyMechanicsDocument? doc, string dutyKey, List<string> errors)
    {
        if (doc is null)
        {
            errors.Add($"[{dutyKey}] Mechanics document deserialized to null.");
            return;
        }

        if (doc.SchemaVersion > DutyManifest.CurrentSchemaVersion)
            errors.Add($"[{dutyKey}] Unsupported mechanics schemaVersion {doc.SchemaVersion} (max {DutyManifest.CurrentSchemaVersion}).");

        var stageIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var stage in doc.Stages)
        {
            if (string.IsNullOrWhiteSpace(stage.StageId))
                errors.Add($"[{dutyKey}] Stage has empty stageId.");
            else if (!stageIds.Add(stage.StageId))
                errors.Add($"[{dutyKey}] Duplicate stageId '{stage.StageId}'.");
        }

        if (doc.Islands is not null)
        {
            var islandIds = new HashSet<byte>();
            foreach (var isl in doc.Islands)
            {
                if (!islandIds.Add(isl.IslandId))
                    errors.Add($"[{dutyKey}] Duplicate islandId {isl.IslandId}.");
            }
        }

        foreach (var stage in doc.Stages)
        {
            if (stage.ArenaChanges is not null)
            {
                foreach (var ch in stage.ArenaChanges)
                {
                    if (ch.Arena is null)
                        errors.Add($"[{dutyKey}:{stage.StageId}] StageArenaChange mapEffectId={ch.MapEffectId} missing arena.");
                }
            }
            ValidateRules(stage.Rules, dutyKey, stage.StageId, stageIds, errors);
        }
        ValidateRules(doc.GlobalRules, dutyKey, "GLOBAL", stageIds, errors);
    }

    private static void ValidateRules(
        List<MechanicRuleDef> rules,
        string dutyKey,
        string scope,
        HashSet<string> stageIds,
        List<string> errors)
    {
        var ruleIds = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < rules.Count; i++)
        {
            var r = rules[i];
            if (!string.IsNullOrWhiteSpace(r.RuleId) && !ruleIds.Add(r.RuleId))
                errors.Add($"[{dutyKey}:{scope}] Duplicate ruleId '{r.RuleId}'.");

            if (r.Shape == MechanicShapeKind.Polygon)
            {
                if (r.Polygon is null || r.Polygon.Count < 3)
                    errors.Add($"[{dutyKey}:{scope}] Rule '{r.RuleId}' declares Polygon shape with fewer than 3 vertices.");
                else if (r.Polygon.Count > 8)
                    errors.Add($"[{dutyKey}:{scope}] Rule '{r.RuleId}' declares Polygon shape with {r.Polygon.Count} vertices (max 8).");
            }

            if (r.Action == MechanicActionKind.PhaseTransition)
            {
                if (string.IsNullOrWhiteSpace(r.TargetStageId))
                    errors.Add($"[{dutyKey}:{scope}] Rule '{r.RuleId}' declares PhaseTransition without targetStageId.");
                else if (!stageIds.Contains(r.TargetStageId))
                    errors.Add($"[{dutyKey}:{scope}] Rule '{r.RuleId}' references unknown targetStageId '{r.TargetStageId}'.");
            }

            if (r.Action == MechanicActionKind.SpawnAffordance && r.Affordance is null)
                errors.Add($"[{dutyKey}:{scope}] Rule '{r.RuleId}' declares SpawnAffordance without affordance.");

            if (r.Trigger.Kind == MechanicTriggerKind.ActorCreated
                && r.Action != MechanicActionKind.PriorityTarget
                && r.VoidzoneObjectDataId == 0u
                && r.VoidzoneActorDataId == 0u)
            {
                errors.Add($"[{dutyKey}:{scope}] Rule '{r.RuleId}' uses ActorCreated trigger without PriorityTarget action or voidzone data ID.");
            }

            if (!float.IsFinite(r.DurationSec) || r.DurationSec < 0f)
                errors.Add($"[{dutyKey}:{scope}] Rule '{r.RuleId}' has invalid durationSec {r.DurationSec}.");
            if (!float.IsFinite(r.DelayAfterTriggerSec) || r.DelayAfterTriggerSec < 0f)
                errors.Add($"[{dutyKey}:{scope}] Rule '{r.RuleId}' has invalid delayAfterTriggerSec {r.DelayAfterTriggerSec}.");
            if (!float.IsFinite(r.SequenceStepDeltaSec) || r.SequenceStepDeltaSec < 0f)
                errors.Add($"[{dutyKey}:{scope}] Rule '{r.RuleId}' has invalid sequenceStepDeltaSec {r.SequenceStepDeltaSec}.");
            if (!float.IsFinite(r.PersistAfterCastSec) || r.PersistAfterCastSec < 0f)
                errors.Add($"[{dutyKey}:{scope}] Rule '{r.RuleId}' has invalid persistAfterCastSec {r.PersistAfterCastSec}.");
            if (!float.IsFinite(r.Param1) || !float.IsFinite(r.Param2) || !float.IsFinite(r.Param3))
                errors.Add($"[{dutyKey}:{scope}] Rule '{r.RuleId}' has non-finite geometry parameter.");
        }
    }
}
