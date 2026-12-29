using System.Text.Json;

namespace AEAssist4.Mechanics;

/// <summary>单一副本聚合数据束（索引元数据 + 懒加载多攻略目录与标点预设）。</summary>
public sealed class DutyDataBundle
{
    private readonly string? _strategiesPath;
    private readonly string? _waymarksPath;
    private bool _strategiesLoaded;
    private DutyStrategyCatalog _strategies = DutyStrategyCatalog.Empty;
    private bool _waymarksLoaded;
    private DutyWaymarksDocument? _waymarks;

    /// <summary>构造副本聚合数据束。</summary>
    public DutyDataBundle(
        string dutyKey,
        DutyMetadataEntry metadata,
        string? strategiesPath = null,
        string? waymarksPath = null,
        bool hasCustomScript = false,
        string? scriptDirectory = null)
    {
        DutyKey = dutyKey;
        Metadata = metadata;
        _strategiesPath = strategiesPath;
        _waymarksPath = waymarksPath;
        HasCustomScript = hasCustomScript;
        ScriptDirectory = !string.IsNullOrWhiteSpace(scriptDirectory) ? scriptDirectory : $"duties/{dutyKey}/scripts";
    }

    /// <summary>统一副本键。</summary>
    public string DutyKey { get; }
    /// <summary>副本元数据。</summary>
    public DutyMetadataEntry Metadata { get; }
    /// <summary>是否包含自定义 C# 机制脚本。</summary>
    public bool HasCustomScript { get; }
    /// <summary>脚本相对包根目录（默认 <c>duties/&lt;dutyKey&gt;/scripts</c>）。</summary>
    public string ScriptDirectory { get; }
    /// <summary>多攻略 JSON 解析路径（可空）。</summary>
    public string? StrategiesPath => _strategiesPath;
    /// <summary>标点预设 JSON 解析路径（可空）。</summary>
    public string? WaymarksPath => _waymarksPath;
    /// <summary>多攻略资产是否已完成懒加载。</summary>
    public bool IsStrategiesLoaded => Volatile.Read(ref _strategiesLoaded);
    /// <summary>标点预设资产是否已完成懒加载。</summary>
    public bool IsWaymarksLoaded => Volatile.Read(ref _waymarksLoaded);

    /// <summary>多攻略目录（首次访问时懒加载并缓存）。</summary>
    public DutyStrategyCatalog Strategies
    {
        get
        {
            if (!Volatile.Read(ref _strategiesLoaded))
                EnsureStrategiesLoaded(reportErrors: null);
            return _strategies;
        }
    }

    /// <summary>标点预设文档（首次访问时懒加载并缓存）。</summary>
    public DutyWaymarksDocument? Waymarks
    {
        get
        {
            if (!Volatile.Read(ref _waymarksLoaded))
                EnsureWaymarksLoaded(reportErrors: null);
            return _waymarks;
        }
    }

    /// <summary>强制加载并缓存本副本的攻略与标点 JSON 资产，可选收集解析错误。</summary>
    public void EnsureAssetsLoaded(List<string>? reportErrors = null)
    {
        if (!Volatile.Read(ref _strategiesLoaded))
            EnsureStrategiesLoaded(reportErrors);
        if (!Volatile.Read(ref _waymarksLoaded))
            EnsureWaymarksLoaded(reportErrors);
    }

    /// <summary>纯静态解析多攻略 JSON 文件（不修改任何实例状态，可供后台预热线程安全调用）。</summary>
    public static DutyStrategyCatalog LoadStrategiesFromFile(string dutyKey, string? strategiesPath, List<string>? reportErrors = null)
    {
        if (string.IsNullOrWhiteSpace(strategiesPath))
            return DutyStrategyCatalog.Empty;

        if (!File.Exists(strategiesPath))
        {
            reportErrors?.Add($"[{dutyKey}] Missing strategies file '{strategiesPath}'.");
            return DutyStrategyCatalog.Empty;
        }

        try
        {
            var stratDoc = JsonSerializer.Deserialize(File.ReadAllText(strategiesPath), MechanicsJsonContext.Default.DutyStrategiesDocument);
            if (stratDoc?.Strategies is not null)
            {
                var valid = new List<DutyStrategyProfile>(stratDoc.Strategies.Count);
                foreach (var s in stratDoc.Strategies)
                {
                    if (s is null)
                        continue;
                    if (string.IsNullOrWhiteSpace(s.DutyKey))
                        s.DutyKey = dutyKey;
                    valid.Add(s);
                }
                return new DutyStrategyCatalog(valid);
            }
        }
        catch (Exception ex)
        {
            reportErrors?.Add($"[{dutyKey}] Failed to parse strategies '{strategiesPath}': {ex.Message}");
        }

        return DutyStrategyCatalog.Empty;
    }

    /// <summary>纯静态解析标点预设 JSON 文件（不修改任何实例状态，可供后台预热线程安全调用）。</summary>
    public static DutyWaymarksDocument? LoadWaymarksFromFile(string dutyKey, string? waymarksPath, List<string>? reportErrors = null)
    {
        if (string.IsNullOrWhiteSpace(waymarksPath))
            return null;

        if (!File.Exists(waymarksPath))
        {
            reportErrors?.Add($"[{dutyKey}] Missing waymarks file '{waymarksPath}'.");
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize(File.ReadAllText(waymarksPath), MechanicsJsonContext.Default.DutyWaymarksDocument);
        }
        catch (Exception ex)
        {
            reportErrors?.Add($"[{dutyKey}] Failed to parse waymarks '{waymarksPath}': {ex.Message}");
            return null;
        }
    }

    /// <summary>在主线程提交后台预解析完成的攻略与标点资产（先写入值再发布加载标记）。</summary>
    public void ApplyPreloadedAssets(DutyStrategyCatalog? strategies, DutyWaymarksDocument? waymarks)
    {
        if (strategies is not null && !Volatile.Read(ref _strategiesLoaded))
        {
            _strategies = strategies;
            Volatile.Write(ref _strategiesLoaded, true);
        }
        if (!Volatile.Read(ref _waymarksLoaded))
        {
            _waymarks = waymarks;
            Volatile.Write(ref _waymarksLoaded, true);
        }
    }

    private void EnsureStrategiesLoaded(List<string>? reportErrors)
    {
        _strategies = LoadStrategiesFromFile(DutyKey, _strategiesPath, reportErrors);
        Volatile.Write(ref _strategiesLoaded, true);
    }

    private void EnsureWaymarksLoaded(List<string>? reportErrors)
    {
        _waymarks = LoadWaymarksFromFile(DutyKey, _waymarksPath, reportErrors);
        Volatile.Write(ref _waymarksLoaded, true);
    }
}

/// <summary>目录加载与校验结果摘要。</summary>
public sealed class DutyCatalogLoadReport
{
    /// <summary>已成功索引的副本数。</summary>
    public int LoadedDutyCount { get; internal set; }
    /// <summary>加载或校验错误清单（纯 ASCII）。</summary>
    public List<string> Errors { get; } = [];
    /// <summary>是否零错误。</summary>
    public bool IsSuccess => Errors.Count == 0;
}

/// <summary>
/// 副本机制数据目录：以包根下的 <c>global/duties/manifest.json</c> + <c>global/duties/metadata.json</c> 进行高速急切索引加载，
/// 按副本 TerritoryId/DutyKey 懒加载 <c>duties/&lt;dutyKey&gt;/strategies.json</c> 与 <c>duties/&lt;dutyKey&gt;/waymarks.json</c>，
/// 并支持可选 <c>global/overworld/overworld.json</c>、原子热重载与全量校验。
/// </summary>
public sealed class DutyDataCatalog
{
    /// <summary>清单相对包根路径（<c>global/duties/manifest.json</c>）。</summary>
    public const string ManifestRelativePath = "global/duties/manifest.json";

    /// <summary>野外注册表相对包根路径（<c>global/overworld/overworld.json</c>）。</summary>
    public const string OverworldRelativePath = "global/overworld/overworld.json";
    private sealed class CatalogSnapshot
    {
        public static readonly CatalogSnapshot Empty = new(
            new Dictionary<string, DutyDataBundle>(StringComparer.OrdinalIgnoreCase),
            [],
            [],
            [],
            new Dictionary<string, OverworldEntry>(StringComparer.OrdinalIgnoreCase),
            Array.Empty<OverworldEntry>(),
            null,
            null,
            null,
            null,
            0);

        public readonly Dictionary<string, DutyDataBundle> ByKey;
        public readonly Dictionary<uint, DutyDataBundle> ByTerritory;
        public readonly Dictionary<uint, DutyDataBundle> ByCfcId;
        public readonly Dictionary<uint, OverworldEntry> OverworldByDataId;
        public readonly Dictionary<string, OverworldEntry> OverworldByKey;
        public readonly IReadOnlyList<OverworldEntry> OverworldEntries;
        public readonly DutyManifest? Manifest;
        public readonly string? RootDirectory;
        public readonly string? BundledRootDirectory;
        public readonly string? UserRootDirectory;
        public readonly int ReloadVersion;

        public CatalogSnapshot(
            Dictionary<string, DutyDataBundle> byKey,
            Dictionary<uint, DutyDataBundle> byTerritory,
            Dictionary<uint, DutyDataBundle> byCfcId,
            Dictionary<uint, OverworldEntry> overworldByDataId,
            Dictionary<string, OverworldEntry> overworldByKey,
            IReadOnlyList<OverworldEntry> overworldEntries,
            DutyManifest? manifest,
            string? rootDirectory,
            string? bundledRootDirectory,
            string? userRootDirectory,
            int reloadVersion)
        {
            ByKey = byKey;
            ByTerritory = byTerritory;
            ByCfcId = byCfcId;
            OverworldByDataId = overworldByDataId;
            OverworldByKey = overworldByKey;
            OverworldEntries = overworldEntries;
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
    /// <summary>已索引副本总数。</summary>
    public int Count => Volatile.Read(ref _snapshot).ByKey.Count;
    /// <summary>热重载版本号（每次成功加载递增）。</summary>
    public int ReloadVersion => Volatile.Read(ref _snapshot).ReloadVersion;

    /// <summary>已索引野外/开放区域条目只读列表。</summary>
    public IReadOnlyList<OverworldEntry> OverworldEntries => Volatile.Read(ref _snapshot).OverworldEntries;

    /// <summary>从单个包根目录急切加载索引（<c>global/duties/manifest.json</c> + <c>global/duties/metadata.json</c>），攻略与标点按需懒加载。</summary>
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
        var nextByCfcId = new Dictionary<uint, DutyDataBundle>();
        var nextOverworldByDataId = new Dictionary<uint, OverworldEntry>();
        var nextOverworldByKey = new Dictionary<string, OverworldEntry>(StringComparer.OrdinalIgnoreCase);
        var nextOverworldList = new List<OverworldEntry>();
        var manifest = LoadManifestLayer(
            rootDirectory,
            overrideRoot: null,
            nextByKey,
            nextByTerritory,
            nextByCfcId,
            inheritedMetadata: null,
            report,
            required: true,
            out _);
        if (manifest is null)
            return report;

        LoadOptionalOverworldLayer(rootDirectory, nextOverworldByDataId, nextOverworldByKey, nextOverworldList, report);

        var nextVersion = Volatile.Read(ref _snapshot).ReloadVersion + 1;
        Volatile.Write(ref _snapshot, new CatalogSnapshot(
            nextByKey, nextByTerritory, nextByCfcId, nextOverworldByDataId, nextOverworldByKey, nextOverworldList,
            manifest, rootDirectory, null, rootDirectory, nextVersion));
        report.LoadedDutyCount = nextByKey.Count;

        if (!report.IsSuccess)
        {
            foreach (var err in report.Errors)
                log.Log(MechanicLogLevel.Warning, $"[DutyDataCatalog] {err}");
        }
        return report;
    }

    /// <summary>
    /// 从只读内置包根目录与可写用户包根目录合并急切加载索引：
    /// 先载内置基线索引；再叠加用户目录下的 <c>global/duties/manifest.json</c> 条目及同相对路径覆写路径（攻略与标点仍按需懒加载）。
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

        var hasBundled = Directory.Exists(normalizedBundled) && File.Exists(GetManifestFilePath(normalizedBundled));
        var hasUser = normalizedUser is not null && Directory.Exists(normalizedUser);
        var hasUserManifest = hasUser && File.Exists(GetManifestFilePath(normalizedUser!));
        if (!hasBundled && !hasUserManifest)
        {
            report.Errors.Add($"Manifest root directory not found: {normalizedBundled}");
            return report;
        }

        var nextByKey = new Dictionary<string, DutyDataBundle>(StringComparer.OrdinalIgnoreCase);
        var nextByTerritory = new Dictionary<uint, DutyDataBundle>();
        var nextByCfcId = new Dictionary<uint, DutyDataBundle>();
        var nextOverworldByDataId = new Dictionary<uint, OverworldEntry>();
        var nextOverworldByKey = new Dictionary<string, OverworldEntry>(StringComparer.OrdinalIgnoreCase);
        var nextOverworldList = new List<OverworldEntry>();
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
                nextByCfcId,
                inheritedMetadata: null,
                report,
                required: true,
                out bundledMetadata);
            LoadOptionalOverworldLayer(normalizedBundled, nextOverworldByDataId, nextOverworldByKey, nextOverworldList, report);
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
                nextByCfcId,
                inheritedMetadata: bundledMetadata,
                report,
                required: !hasBundled,
                out _);
            LoadOptionalOverworldLayer(normalizedUser!, nextOverworldByDataId, nextOverworldByKey, nextOverworldList, report);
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
            DataVersion = effectiveManifest.DataVersion,
            DutiesFile = effectiveManifest.DutiesFile,
            Entries = mergedEntries
        };

        var nextVersion = Volatile.Read(ref _snapshot).ReloadVersion + 1;
        Volatile.Write(ref _snapshot, new CatalogSnapshot(
            nextByKey,
            nextByTerritory,
            nextByCfcId,
            nextOverworldByDataId,
            nextOverworldByKey,
            nextOverworldList,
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

    /// <summary>强制全量加载并校验所有已索引副本的攻略与标点 JSON（供 DutyDataGen 离线验证使用）。</summary>
    public DutyCatalogLoadReport ValidateAllAssets(IMechanicLogger? logger = null)
    {
        var snap = Volatile.Read(ref _snapshot);
        var report = new DutyCatalogLoadReport { LoadedDutyCount = snap.ByKey.Count };
        var log = logger ?? NullMechanicLogger.Instance;

        foreach (var bundle in snap.ByKey.Values)
        {
            bundle.EnsureAssetsLoaded(report.Errors);
            ValidateChoreography(bundle, report.Errors);
        }

        if (!report.IsSuccess)
        {
            foreach (var err in report.Errors)
                log.Log(MechanicLogLevel.Warning, $"[DutyDataCatalog] {err}");
        }
        return report;
    }

    private static void ValidateChoreography(DutyDataBundle bundle, List<string> errors)
    {
        if (!bundle.Strategies.HasStrategies)
            return;

        var profiles = bundle.Strategies.Profiles;
        for (var p = 0; p < profiles.Count; p++)
        {
            var profile = profiles[p];
            if (profile.Choreography is null || profile.Choreography.Count == 0)
                continue;

            var preset = ChoreographyParsing.ResolveWaymarkPreset(bundle.Waymarks, profile.StrategyId);
            var scope = $"[{bundle.DutyKey}:{profile.StrategyId}]";

            for (var i = 0; i < profile.Choreography.Count; i++)
            {
                var cue = profile.Choreography[i];
                if (cue is null || string.IsNullOrWhiteSpace(cue.Id))
                {
                    errors.Add($"{scope} Choreography cue #{i} has empty id.");
                    continue;
                }

                var cueScope = $"{scope} cue '{cue.Id}'";
                if (cue.PreMoveLeadMs < 0)
                    errors.Add($"{cueScope} has negative preMoveLeadMs ({cue.PreMoveLeadMs}).");
                if (cue.HardCommitLeadMs < 0 || cue.HardCommitLeadMs > cue.PreMoveLeadMs)
                    errors.Add($"{cueScope} has invalid hardCommitLeadMs ({cue.HardCommitLeadMs}) > preMoveLeadMs ({cue.PreMoveLeadMs}).");
                if (cue.HoldAfterResolveMs < 0)
                    errors.Add($"{cueScope} has negative holdAfterResolveMs ({cue.HoldAfterResolveMs}).");
                if (!float.IsFinite(cue.SoftStartWeight) || cue.SoftStartWeight < 0f)
                    errors.Add($"{cueScope} has invalid softStartWeight ({cue.SoftStartWeight}).");
                if (!float.IsFinite(cue.SoftPeakWeight) || cue.SoftPeakWeight < 0f)
                    errors.Add($"{cueScope} has invalid softPeakWeight ({cue.SoftPeakWeight}).");
                if (!ChoreographyParsing.TryParseCueKind(cue.Kind, out var kind))
                    errors.Add($"{cueScope} has invalid kind '{cue.Kind}'.");

                if (cue.Assignments is null || cue.Assignments.Count == 0)
                {
                    errors.Add($"{cueScope} has no assignments.");
                    continue;
                }

                for (var a = 0; a < cue.Assignments.Count; a++)
                {
                    var assign = cue.Assignments[a];
                    if (assign is null || assign.Roles is null || assign.Roles.Count == 0)
                    {
                        errors.Add($"{cueScope} assignment #{a} has no roles.");
                        continue;
                    }

                    for (var r = 0; r < assign.Roles.Count; r++)
                    {
                        if (!ChoreographyParsing.TryParseRoleToken(assign.Roles[r], out _))
                            errors.Add($"{cueScope} assignment #{a} has invalid role '{assign.Roles[r]}'.");
                    }

                    if (kind == ChoreographyCueKind.BranchMinimax)
                    {
                        var count = assign.Branches?.Count ?? 0;
                        if (count < 2 || count > 8)
                            errors.Add($"{cueScope} assignment #{a} BranchMinimax requires 2..8 branches, got {count}.");
                        if (assign.Branches is not null)
                        {
                            for (var b = 0; b < assign.Branches.Count; b++)
                                ValidateAnchor(cueScope, $"branch #{b}", assign.Branches[b], preset, errors);
                        }
                    }
                    else
                    {
                        if (assign.Anchor is null)
                            errors.Add($"{cueScope} assignment #{a} missing anchor.");
                        else
                            ValidateAnchor(cueScope, "anchor", assign.Anchor, preset, errors);
                    }
                }
            }
        }
    }

    private static void ValidateAnchor(
        string cueScope,
        string label,
        ChoreographyAnchorDto anchor,
        DutyWaymarkPreset? preset,
        List<string> errors)
    {
        if (anchor is null)
        {
            errors.Add($"{cueScope} {label} is null.");
            return;
        }
        if (!ChoreographyParsing.TryParseFrame(anchor.Frame, out var frame))
            errors.Add($"{cueScope} {label} has invalid frame '{anchor.Frame}'.");
        if (!float.IsFinite(anchor.X) || !float.IsFinite(anchor.Z))
            errors.Add($"{cueScope} {label} has non-finite x/z coordinates.");
        if (!float.IsFinite(anchor.RadiusYalms))
            errors.Add($"{cueScope} {label} has non-finite radiusYalms.");
        if (anchor.HitboxOffsetYalms.HasValue && !float.IsFinite(anchor.HitboxOffsetYalms.Value))
            errors.Add($"{cueScope} {label} has non-finite hitboxOffsetYalms.");
        if (!float.IsFinite(anchor.ClockwiseDeg))
            errors.Add($"{cueScope} {label} has non-finite clockwiseDeg.");
        if (!float.IsFinite(anchor.ToleranceYalms) || anchor.ToleranceYalms <= 0f)
            errors.Add($"{cueScope} {label} has invalid toleranceYalms ({anchor.ToleranceYalms}).");

        if (frame == ChoreographyReferenceFrame.Waymark)
        {
            if (string.IsNullOrWhiteSpace(anchor.Waymark))
                errors.Add($"{cueScope} {label} uses Waymark frame without waymark key.");
            else if (preset?.Marks is null || !preset.Marks.ContainsKey(anchor.Waymark.Trim()))
                errors.Add($"{cueScope} {label} references missing waymark '{anchor.Waymark}'.");
        }
    }

    private static void LoadOptionalOverworldLayer(
        string rootDirectory,
        Dictionary<uint, OverworldEntry> nextByDataId,
        Dictionary<string, OverworldEntry> nextByKey,
        List<OverworldEntry> nextEntries,
        DutyCatalogLoadReport report)
    {
        var path = Path.Combine(rootDirectory, "global", "overworld", "overworld.json");
        if (!File.Exists(path))
            return;

        try
        {
            var doc = JsonSerializer.Deserialize(File.ReadAllText(path), MechanicsJsonContext.Default.OverworldRegistryDocument);
            if (doc?.Entries is null)
                return;

            foreach (var entry in doc.Entries)
            {
                if (entry is null || entry.DataId == 0u)
                    continue;
                if (nextByDataId.TryGetValue(entry.DataId, out var existing))
                {
                    var idx = nextEntries.IndexOf(existing);
                    if (idx >= 0)
                        nextEntries[idx] = entry;
                    else
                        nextEntries.Add(entry);
                }
                else
                {
                    nextEntries.Add(entry);
                }
                nextByDataId[entry.DataId] = entry;
                if (!string.IsNullOrWhiteSpace(entry.EntryKey))
                    nextByKey[entry.EntryKey] = entry;
            }
        }
        catch (Exception ex)
        {
            report.Errors.Add($"Failed to parse optional overworld registry '{path}': {ex.Message}");
        }
    }

    private static DutyManifest? LoadManifestLayer(
        string rootDirectory,
        string? overrideRoot,
        Dictionary<string, DutyDataBundle> nextByKey,
        Dictionary<uint, DutyDataBundle> nextByTerritory,
        Dictionary<uint, DutyDataBundle> nextByCfcId,
        Dictionary<string, DutyMetadataEntry>? inheritedMetadata,
        DutyCatalogLoadReport report,
        bool required,
        out Dictionary<string, DutyMetadataEntry> loadedMetadata)
    {
        loadedMetadata = inheritedMetadata is not null
            ? new Dictionary<string, DutyMetadataEntry>(inheritedMetadata, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, DutyMetadataEntry>(StringComparer.OrdinalIgnoreCase);

        var manifestPath = GetManifestFilePath(rootDirectory);
        if (!File.Exists(manifestPath))
        {
            if (required)
                report.Errors.Add($"Missing {ManifestRelativePath} at: {manifestPath}");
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
            report.Errors.Add($"Failed to parse {ManifestRelativePath}: {ex.Message}");
            return null;
        }

        if (manifest is null)
        {
            report.Errors.Add($"{ManifestRelativePath} deserialized to null.");
            return null;
        }

        if (manifest.Entries is null || manifest.Entries.Exists(static entry => entry is null))
        {
            report.Errors.Add($"{ManifestRelativePath} entries must be an array of non-null duty definitions.");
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
                        if (d is not null && !string.IsNullOrWhiteSpace(d.DutyKey))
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

            string? strategiesPath = null;
            if (!string.IsNullOrWhiteSpace(entry.StrategiesFile))
                strategiesPath = ResolveLayeredPath(rootDirectory, overrideRoot, entry.StrategiesFile, report, key, "strategiesFile");

            string? waymarksPath = null;
            if (!string.IsNullOrWhiteSpace(entry.WaymarksFile))
                waymarksPath = ResolveLayeredPath(rootDirectory, overrideRoot, entry.WaymarksFile, report, key, "waymarksFile");

            var bundle = new DutyDataBundle(
                key,
                meta,
                strategiesPath,
                waymarksPath,
                entry.HasCustomScript,
                entry.GetEffectiveScriptDirectory());

            if (nextByKey.TryGetValue(key, out var prevBundle))
            {
                var prevTid = prevBundle.Metadata.TerritoryId;
                if (prevTid != 0u && nextByTerritory.TryGetValue(prevTid, out var mapped) && ReferenceEquals(mapped, prevBundle))
                    nextByTerritory.Remove(prevTid);
                var prevCfc = prevBundle.Metadata.ContentFinderConditionId;
                if (prevCfc != 0u && nextByCfcId.TryGetValue(prevCfc, out var mappedCfc) && ReferenceEquals(mappedCfc, prevBundle))
                    nextByCfcId.Remove(prevCfc);
            }

            nextByKey[key] = bundle;
            var tid = meta.TerritoryId != 0u ? meta.TerritoryId : entry.TerritoryId;
            if (tid != 0u)
                nextByTerritory[tid] = bundle;
            var cfcId = meta.ContentFinderConditionId != 0u ? meta.ContentFinderConditionId : entry.ContentFinderConditionId;
            if (cfcId != 0u)
                nextByCfcId[cfcId] = bundle;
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

    private static string GetManifestFilePath(string packRoot)
        => Path.Combine(packRoot, "global", "duties", "manifest.json");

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

    /// <summary>按统一 dutyKey 查询副本束（不会主动加载未访问过的策略/标点 JSON）。</summary>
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

    /// <summary>按真实 TerritoryId 查询副本束（不会主动加载未访问过的策略/标点 JSON）。</summary>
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

    /// <summary>按真实 ContentFinderConditionId 查询副本束（不会主动加载未访问过的策略/标点 JSON）。</summary>
    public bool TryGetByCfcId(uint cfcId, out DutyDataBundle bundle)
    {
        var snap = Volatile.Read(ref _snapshot);
        if (cfcId != 0u && snap.ByCfcId.TryGetValue(cfcId, out var found))
        {
            bundle = found;
            return true;
        }
        bundle = null!;
        return false;
    }

    /// <summary>按野外/开放区域敌对目标 DataId/OID 查询可选注册条目。</summary>
    public bool TryGetOverworldByDataId(uint dataId, out OverworldEntry entry)
    {
        var snap = Volatile.Read(ref _snapshot);
        if (dataId != 0u && snap.OverworldByDataId.TryGetValue(dataId, out var found))
        {
            entry = found;
            return true;
        }
        entry = null!;
        return false;
    }

    /// <summary>按野外遭遇 entryKey 查询可选注册条目。</summary>
    public bool TryGetOverworldByKey(string? entryKey, out OverworldEntry entry)
    {
        var snap = Volatile.Read(ref _snapshot);
        if (!string.IsNullOrWhiteSpace(entryKey) && snap.OverworldByKey.TryGetValue(entryKey, out var found))
        {
            entry = found;
            return true;
        }
        entry = null!;
        return false;
    }
}
