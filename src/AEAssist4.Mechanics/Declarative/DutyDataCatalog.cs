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
/// 纯 JSON 副本机制数据目录：以 <c>manifest.json</c> 为单一真源加载、严格校验并支持热重载。
/// </summary>
public sealed class DutyDataCatalog
{
    private Dictionary<string, DutyDataBundle> _byKey = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<uint, DutyDataBundle> _byTerritory = [];
    private DutyManifest? _manifest;
    private string? _rootDirectory;
    private int _reloadVersion;

    /// <summary>当前数据目录根路径。</summary>
    public string? RootDirectory => _rootDirectory;
    /// <summary>当前加载的清单。</summary>
    public DutyManifest? Manifest => _manifest;
    /// <summary>已加载副本总数。</summary>
    public int Count => _byKey.Count;
    /// <summary>热重载版本号（每次成功加载递增）。</summary>
    public int ReloadVersion => _reloadVersion;

    /// <summary>从目录加载并严格校验全部 JSON 资产。</summary>
    public DutyCatalogLoadReport LoadFromDirectory(string rootDirectory, IMechanicLogger? logger = null)
    {
        var report = new DutyCatalogLoadReport();
        var log = logger ?? NullMechanicLogger.Instance;

        if (string.IsNullOrWhiteSpace(rootDirectory) || !Directory.Exists(rootDirectory))
        {
            report.Errors.Add($"Manifest root directory not found: {rootDirectory}");
            return report;
        }

        var manifestPath = Path.Combine(rootDirectory, "manifest.json");
        if (!File.Exists(manifestPath))
        {
            report.Errors.Add($"Missing manifest.json at: {manifestPath}");
            return report;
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
            return report;
        }

        if (manifest is null)
        {
            report.Errors.Add("manifest.json deserialized to null.");
            return report;
        }

        var dutiesPath = Path.Combine(rootDirectory, manifest.DutiesFile);
        var metadataByKey = new Dictionary<string, DutyMetadataEntry>(StringComparer.OrdinalIgnoreCase);
        if (File.Exists(dutiesPath))
        {
            try
            {
                var doc = JsonSerializer.Deserialize(File.ReadAllText(dutiesPath), MechanicsJsonContext.Default.DutiesMetadataDocument);
                if (doc?.Duties is not null)
                {
                    foreach (var d in doc.Duties)
                    {
                        if (!string.IsNullOrWhiteSpace(d.DutyKey))
                            metadataByKey[d.DutyKey.Trim()] = d;
                    }
                }
            }
            catch (Exception ex)
            {
                report.Errors.Add($"Failed to parse duties file '{manifest.DutiesFile}': {ex.Message}");
            }
        }
        else
        {
            report.Errors.Add($"Missing duties file '{manifest.DutiesFile}' referenced by manifest.json.");
        }

        var nextByKey = new Dictionary<string, DutyDataBundle>(manifest.Entries.Count, StringComparer.OrdinalIgnoreCase);
        var nextByTerritory = new Dictionary<uint, DutyDataBundle>(manifest.Entries.Count);

        foreach (var entry in manifest.Entries)
        {
            if (string.IsNullOrWhiteSpace(entry.DutyKey))
            {
                report.Errors.Add("Manifest entry has empty dutyKey.");
                continue;
            }

            var key = entry.DutyKey.Trim();
            if (!metadataByKey.TryGetValue(key, out var meta))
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
                var mechPath = Path.Combine(rootDirectory, entry.MechanicsFile);
                if (File.Exists(mechPath))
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
                else
                {
                    report.Errors.Add($"[{key}] Missing mechanics file '{entry.MechanicsFile}'.");
                }
            }

            var strategies = DutyStrategyCatalog.Empty;
            if (!string.IsNullOrWhiteSpace(entry.StrategiesFile))
            {
                var stratPath = Path.Combine(rootDirectory, entry.StrategiesFile);
                if (File.Exists(stratPath))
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
                else
                {
                    report.Errors.Add($"[{key}] Missing strategies file '{entry.StrategiesFile}'.");
                }
            }

            DutyWaymarksDocument? waymarks = null;
            if (!string.IsNullOrWhiteSpace(entry.WaymarksFile))
            {
                var wmPath = Path.Combine(rootDirectory, entry.WaymarksFile);
                if (File.Exists(wmPath))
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
                else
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
            nextByKey[key] = bundle;
            var tid = meta.TerritoryId != 0u ? meta.TerritoryId : entry.TerritoryId;
            if (tid != 0u)
                nextByTerritory[tid] = bundle;
        }

        // 原子切换已加载快照（无锁读安全）。
        _rootDirectory = rootDirectory;
        _manifest = manifest;
        _byKey = nextByKey;
        _byTerritory = nextByTerritory;
        _reloadVersion++;
        report.LoadedDutyCount = nextByKey.Count;

        if (!report.IsSuccess)
        {
            foreach (var err in report.Errors)
                log.Log(MechanicLogLevel.Warning, $"[DutyDataCatalog] {err}");
        }
        return report;
    }

    /// <summary>热重载当前根目录。</summary>
    public DutyCatalogLoadReport Reload(IMechanicLogger? logger = null) =>
        string.IsNullOrWhiteSpace(_rootDirectory)
            ? new DutyCatalogLoadReport { Errors = { "Catalog has not been loaded yet." } }
            : LoadFromDirectory(_rootDirectory, logger);

    /// <summary>按统一 dutyKey 查询副本束。</summary>
    public bool TryGetByDutyKey(string? dutyKey, out DutyDataBundle bundle)
    {
        if (!string.IsNullOrWhiteSpace(dutyKey) && _byKey.TryGetValue(dutyKey.Trim(), out var found))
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
        if (territoryId != 0u && _byTerritory.TryGetValue(territoryId, out var found))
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

        foreach (var stage in doc.Stages)
        {
            ValidateRules(stage.Rules, dutyKey, stage.StageId, errors);
        }
        ValidateRules(doc.GlobalRules, dutyKey, "GLOBAL", errors);
    }

    private static void ValidateRules(List<MechanicRuleDef> rules, string dutyKey, string scope, List<string> errors)
    {
        for (var i = 0; i < rules.Count; i++)
        {
            var r = rules[i];
            if (r.Shape == MechanicShapeKind.Polygon && (r.Polygon is null || r.Polygon.Count < 3))
                errors.Add($"[{dutyKey}:{scope}] Rule '{r.RuleId}' declares Polygon shape with fewer than 3 vertices.");
            if (r.Action == MechanicActionKind.PhaseTransition && string.IsNullOrWhiteSpace(r.TargetStageId))
                errors.Add($"[{dutyKey}:{scope}] Rule '{r.RuleId}' declares PhaseTransition without targetStageId.");
        }
    }
}
