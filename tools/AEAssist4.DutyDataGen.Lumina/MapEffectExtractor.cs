using System.Diagnostics;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Lumina;
using Lumina.Data.Files;
using Lumina.Data.Parsing.Layer;
using Lumina.Excel.Sheets;

namespace AEAssist4.DutyDataGen.Lumina;

/// <summary>MapEffect 对应的单个受控碰撞目标（含世界坐标与 AABB）。</summary>
internal sealed record MapEffectCollisionTargetDto(
    uint InstanceId,
    string Kind,
    string AssetName,
    bool DefaultEnabled,
    bool IsPushPlayerOut,
    bool IsSubSgbWithCollision,
    float[] WorldCenter,
    float[] WorldMin,
    float[] WorldMax);

/// <summary>MapEffect 单个 StateHiBit 对应的碰撞变更摘要。</summary>
internal sealed record MapEffectStateTransitionDto(
    int TimelineIndex,
    string StateHiHex,
    uint StateHiBit,
    int TimelineId,
    int DurationFrames,
    bool AffectsCollision,
    List<string> ChangeKinds,
    List<string> Changes);

/// <summary>单条 ContentDirectorManagedSG（即一个 MapEffect Index）的完整逆向记录。</summary>
internal sealed record MapEffectIndexDto(
    ushort Index,
    uint LayoutId,
    string? SourceLgb,
    string? LayerName,
    string? SgbPath,
    float[]? WorldPosition,
    float[]? WorldRotationRad,
    float[]? WorldMin,
    float[]? WorldMax,
    bool HasDirectCollision,
    bool HasSubSgbCollision,
    bool AffectsCollision,
    bool IsGateOrSealLike,
    List<string> ChangeKinds,
    List<MapEffectCollisionTargetDto> CollisionTargets,
    List<MapEffectStateTransitionDto> States,
    bool IsVfxArenaCandidate = false);

/// <summary>单个 TerritoryId 的离线 MapEffect 逆向导出文档。</summary>
internal sealed record MapEffectTerritoryDumpDto(
    uint TerritoryId,
    uint ContentFinderConditionId,
    uint InstanceContentId,
    uint ManagedSgRowId,
    string DutyName,
    string BgPath,
    int TotalIndices,
    int MatchedIndices,
    int CollisionAffectingIndices,
    int NonGateCollisionIndices,
    List<MapEffectIndexDto> Entries,
    List<string> Warnings);

/// <summary>dump-mapeffects 多副本导出报告。</summary>
internal sealed record MapEffectDumpReportDto(
    int SchemaVersion,
    string GeneratedAtUtc,
    string GameDir,
    double ElapsedSeconds,
    int TerritoryCount,
    int TotalIndices,
    int CollisionAffectingIndices,
    List<MapEffectTerritoryDumpDto> Territories);

/// <summary>单个 Boss 场地的 MapEffect 盲区审计结果。</summary>
internal sealed record MapEffectAuditFindingDto(
    string DutyKey,
    uint TerritoryId,
    string ContentType,
    string ModuleName,
    int StageIndex,
    string Severity,
    bool UsesMapEffect,
    bool HasScriptArenaDefense,
    uint ManagedSgRowId,
    int InArenaDynamicIndicesCount,
    int GateOrOutsideIndicesCount,
    List<string> ChangeKinds,
    List<ushort> InArenaIndices,
    List<ushort> GateOrSealIndices,
    string Summary,
    List<ushort>? VfxOnlyInArenaIndices = null,
    List<ushort>? UncoveredCollisionIndices = null);

/// <summary>全量 Boss 场地 MapEffect 碰撞盲区体检报告。</summary>
internal sealed record MapEffectAuditReportDto(
    int SchemaVersion,
    string GeneratedAtUtc,
    string GameDir,
    string CatalogPath,
    double ElapsedSeconds,
    int TotalArenasInCatalog,
    int AuditedArenas,
    int NoManagedSgArenas,
    Dictionary<string, int> CountsBySeverity,
    Dictionary<string, int> CountsByChangeKind,
    List<BenchmarkCheckDto> Benchmarks,
    List<string> Warnings,
    List<MapEffectAuditFindingDto> Findings);

/// <summary>
/// FFXIV 离线 MapEffect 逆向提取器与全仓盲区审计器（dump-mapeffects / audit-mapeffects）：
/// 通过 TerritoryType -> InstanceContent -> ContentDirectorManagedSG -> LGB SharedGroup -> SGB1 Timeline
/// 还原每个 MapEffect (Index, StateHiBit) 对碰撞体与世界坐标的影响。
/// </summary>
internal sealed class MapEffectExtractor
{
    private const int MaxSubSgbProbeDepth = 3;
    private const float ArenaOverlapPaddingYalms = 15f;

    private static readonly string[] LgbNames = ["bg.lgb", "vfx.lgb", "planmap.lgb", "planevent.lgb", "planlive.lgb"];

    private static readonly string[] GateOrSealTokens =
    [
        "door", "gate", "seal", "barrier", "fence", "_dor", "_sec", "lvd_zone", "lvd_remake_zone", "bossgate", "wall_seal"
    ];

    private static readonly string[] VfxArenaTokens =
    [
        "sgvf_", "_vfx", "vfx_", "gimmick", "ring", "wall", "fire", "elec", "poison", "floor", "arena", "stage", "field", "border", "circle", "death"
    ];

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly GameData _gameData;
    private readonly Dictionary<string, SgbFile?> _sgbCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, bool> _subSgbHasColCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (Vector3 Min, Vector3 Max)?> _pcbBoundsCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<uint, InstanceContentLink> _icByTerr = new();
    private readonly Dictionary<uint, InstanceContentLink> _icByCfc = new();

    private readonly record struct InstanceContentLink(uint InstanceContentId, uint CfcId, uint ManagedSgRowId, string DutyName);

    private readonly record struct ManagedSgPlacement(
        string SourceLgb,
        string LayerName,
        string ObjectName,
        string AssetPath,
        Vector3 Translation,
        Vector3 Rotation,
        Vector3 Scale);

    public MapEffectExtractor(GameData gameData)
    {
        _gameData = gameData;
        IndexInstanceContents();
    }

    /// <summary>CLI 入口：dump-mapeffects。</summary>
    public static int RunDump(Dictionary<string, string> opts, HashSet<string> flags)
    {
        var gameDir = Program.RequireOption(opts, "game");
        var territoryRaw = opts.GetValueOrDefault("territory");
        var allManaged = flags.Contains("all-managed");
        var collisionOnly = flags.Contains("collision-only");
        var outPath = opts.GetValueOrDefault("out");

        if (string.IsNullOrWhiteSpace(territoryRaw) && !allManaged)
            throw new ArgumentException("dump-mapeffects requires --territory <id[,id...]> or --all-managed.");

        var sw = Stopwatch.StartNew();
        using var gameData = Program.OpenGameData(gameDir);
        var extractor = new MapEffectExtractor(gameData);

        var targets = new List<uint>();
        if (allManaged)
        {
            targets.AddRange(extractor._icByTerr.Keys.OrderBy(static id => id));
        }
        else
        {
            foreach (var part in territoryRaw!.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!uint.TryParse(part, out var tid))
                    throw new ArgumentException($"Invalid territory id: '{part}'.");
                targets.Add(tid);
            }
        }

        var dumps = new List<MapEffectTerritoryDumpDto>(targets.Count);
        foreach (var tid in targets)
        {
            var dump = extractor.ExtractTerritory(tid);
            if (collisionOnly)
            {
                var filtered = dump.Entries.Where(static e => e.AffectsCollision).ToList();
                dump = dump with { Entries = filtered };
            }
            dumps.Add(dump);
            PrintTerritorySummary(dump, verbose: !allManaged);
        }

        sw.Stop();
        var totalIdx = dumps.Sum(static d => d.TotalIndices);
        var colIdx = dumps.Sum(static d => d.CollisionAffectingIndices);
        Console.WriteLine($"[dump-mapeffects] Done in {sw.Elapsed.TotalSeconds:F2}s: territories={dumps.Count}, totalIndices={totalIdx}, collisionAffecting={colIdx}");

        if (!string.IsNullOrWhiteSpace(outPath))
        {
            var report = new MapEffectDumpReportDto(
                SchemaVersion: 1,
                GeneratedAtUtc: DateTime.UtcNow.ToString("O"),
                GameDir: gameDir,
                ElapsedSeconds: Math.Round(sw.Elapsed.TotalSeconds, 3),
                TerritoryCount: dumps.Count,
                TotalIndices: totalIdx,
                CollisionAffectingIndices: colIdx,
                Territories: dumps);
            var full = Path.GetFullPath(outPath);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, JsonSerializer.Serialize(report, WriteOptions), new UTF8Encoding(false));
            Console.WriteLine($"[dump-mapeffects] Wrote JSON: {full}");
        }

        return 0;
    }

    /// <summary>CLI 入口：audit-mapeffects。</summary>
    public static int RunAudit(Dictionary<string, string> opts)
    {
        var gameDir = Program.RequireOption(opts, "game");
        var catalogPath = Program.RequireOption(opts, "catalog");
        var outPath = opts.GetValueOrDefault("out");

        if (!File.Exists(catalogPath))
        {
            Console.Error.WriteLine($"[audit-mapeffects] Catalog file not found: {catalogPath}");
            return 1;
        }

        var dutyFilter = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (opts.TryGetValue("duty", out var dutyRaw) && !string.IsNullOrWhiteSpace(dutyRaw))
        {
            foreach (var part in dutyRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                dutyFilter.Add(part);
        }

        var catalog = JsonSerializer.Deserialize<ArenaCatalogFile>(File.ReadAllText(catalogPath), ReadOptions)
            ?? throw new InvalidOperationException("Failed to deserialize arena catalog.");

        var targets = dutyFilter.Count > 0
            ? catalog.Entries.Where(e => dutyFilter.Contains(e.DutyKey)).ToList()
            : catalog.Entries;

        var sw = Stopwatch.StartNew();
        using var gameData = Program.OpenGameData(gameDir);
        var extractor = new MapEffectExtractor(gameData);
        var dumpCache = new Dictionary<uint, MapEffectTerritoryDumpDto>();
        var findings = new List<MapEffectAuditFindingDto>();
        var warnings = new List<string>();
        var benchmarks = new List<BenchmarkCheckDto>();
        var noManagedSg = 0;

        foreach (var group in targets.GroupBy(static e => e.TerritoryId).OrderBy(static g => g.Key))
        {
            var terrId = group.Key;
            if (terrId == 0u)
            {
                noManagedSg += group.Count();
                continue;
            }

            if (!dumpCache.TryGetValue(terrId, out var dump))
            {
                dump = extractor.ExtractTerritory(terrId);
                dumpCache[terrId] = dump;
                foreach (var w in dump.Warnings)
                    warnings.Add($"Terr={terrId}: {w}");
            }

            if (dump.ManagedSgRowId == 0u)
            {
                noManagedSg += group.Count();
                continue;
            }

            foreach (var item in group)
                findings.Add(AuditArenaAgainstDump(item, dump));
        }

        // 内置门禁校验：P7N (1085) 与 P12N (1153)
        if (dutyFilter.Count == 0 || dutyFilter.Contains("p7nagdistis"))
        {
            if (!dumpCache.TryGetValue(1085u, out var p7n))
            {
                p7n = extractor.ExtractTerritory(1085u);
                dumpCache[1085u] = p7n;
            }
            benchmarks.Add(VerifyP7nBenchmark(p7n));
        }

        if (dutyFilter.Count == 0 || dutyFilter.Contains("p12nathena"))
        {
            if (!dumpCache.TryGetValue(1153u, out var p12n))
            {
                p12n = extractor.ExtractTerritory(1153u);
                dumpCache[1153u] = p12n;
            }
            benchmarks.Add(VerifyP12nBenchmark(p12n));
        }

        sw.Stop();

        var sorted = findings
            .OrderBy(static f => SeverityOrder(f.Severity))
            .ThenByDescending(static f => f.InArenaDynamicIndicesCount)
            .ThenBy(static f => f.DutyKey, StringComparer.OrdinalIgnoreCase)
            .ThenBy(static f => f.StageIndex)
            .ToList();

        var bySeverity = sorted
            .GroupBy(static f => f.Severity, StringComparer.Ordinal)
            .OrderBy(static g => SeverityOrder(g.Key))
            .ToDictionary(static g => g.Key, static g => g.Count(), StringComparer.Ordinal);

        var byKind = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var f in sorted)
        {
            foreach (var k in f.ChangeKinds)
                byKind[k] = byKind.GetValueOrDefault(k) + 1;
        }

        var report = new MapEffectAuditReportDto(
            SchemaVersion: 1,
            GeneratedAtUtc: DateTime.UtcNow.ToString("O"),
            GameDir: gameDir,
            CatalogPath: catalogPath,
            ElapsedSeconds: Math.Round(sw.Elapsed.TotalSeconds, 3),
            TotalArenasInCatalog: targets.Count,
            AuditedArenas: sorted.Count,
            NoManagedSgArenas: noManagedSg,
            CountsBySeverity: bySeverity,
            CountsByChangeKind: byKind.OrderByDescending(static kv => kv.Value).ToDictionary(static kv => kv.Key, static kv => kv.Value, StringComparer.Ordinal),
            Benchmarks: benchmarks,
            Warnings: warnings,
            Findings: sorted);

        Console.WriteLine($"[audit-mapeffects] Done in {sw.Elapsed.TotalSeconds:F2}s: audited={sorted.Count}, noManagedSg={noManagedSg}");
        foreach (var kv in bySeverity)
            Console.WriteLine($"  Severity {kv.Key}: {kv.Value}");
        foreach (var bm in benchmarks)
            Console.WriteLine($"  Benchmark {bm.Name}: {(bm.Passed ? "PASS" : "FAIL")} — {bm.Summary}");

        if (!string.IsNullOrWhiteSpace(outPath))
        {
            var full = Path.GetFullPath(outPath);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, JsonSerializer.Serialize(report, WriteOptions), new UTF8Encoding(false));
            var mdPath = Path.ChangeExtension(full, ".md");
            File.WriteAllText(mdPath, BuildMarkdownReport(report), new UTF8Encoding(false));
            Console.WriteLine($"[audit-mapeffects] Wrote JSON: {full}");
            Console.WriteLine($"[audit-mapeffects] Wrote MD:   {mdPath}");
        }

        if (opts.TryGetValue("coverage-out", out var coverage))
        {
            if (dutyFilter.Count != 0 || warnings.Count != 0 || benchmarks.Any(b => !b.Passed))
                throw new InvalidDataException("Coverage export requires a full audit with successful benchmarks and no read errors.");

            var fixture = MapEffectCoverage.Capture(dumpCache.Values, findings);
            var added = MapEffectCoverage.Regressions(targets, fixture, out var replayed);
            if (added.Count > 0 || replayed.Count != fixture.KnownGaps.Count
                || replayed.Sum(g => g.Indices.Length) != fixture.KnownGaps.Sum(g => g.Indices.Length))
                throw new InvalidDataException("Offline collision coverage differs from the live data audit.");
            MapEffectCoverage.Write(coverage, fixture);
        }

        return benchmarks.All(static b => b.Passed) ? 0 : 1;
    }

    /// <summary>提取指定 TerritoryId 的全量 ContentDirectorManagedSG 及其 SGB Timeline 碰撞变化。</summary>
    public MapEffectTerritoryDumpDto ExtractTerritory(uint territoryId)
    {
        var warnings = new List<string>();
        var terrSheet = _gameData.GetExcelSheet<TerritoryType>()
            ?? throw new InvalidOperationException("Failed to load TerritoryType sheet.");
        if (!terrSheet.TryGetRow(territoryId, out var terr))
            return EmptyDump(territoryId, string.Empty, string.Empty, ["TerritoryType row not found."]);

        var bgPath = terr.Bg.ToString();
        var cfcId = terr.ContentFinderCondition.RowId;
        var dutyName = string.Empty;
        uint icId = 0u;
        uint managedSgRowId = 0u;

        if (cfcId > 0u && _icByCfc.TryGetValue(cfcId, out var byCfc))
        {
            icId = byCfc.InstanceContentId;
            managedSgRowId = byCfc.ManagedSgRowId;
            dutyName = byCfc.DutyName;
        }
        else if (_icByTerr.TryGetValue(territoryId, out var byTerr))
        {
            icId = byTerr.InstanceContentId;
            cfcId = byTerr.CfcId;
            managedSgRowId = byTerr.ManagedSgRowId;
            dutyName = byTerr.DutyName;
        }

        if (managedSgRowId == 0u)
            return EmptyDump(territoryId, dutyName, bgPath, []);

        var cdSheet = _gameData.GetSubrowExcelSheet<ContentDirectorManagedSG>();
        if (cdSheet is null || !cdSheet.HasRow(managedSgRowId))
            return EmptyDump(territoryId, dutyName, bgPath, [$"ContentDirectorManagedSG row {managedSgRowId} missing."]);

        var levelDir = StripLastSegment(bgPath);
        var placements = IndexManagedSgbPlacements(levelDir, warnings);
        var subRows = cdSheet.GetRow(managedSgRowId);
        var entries = new List<MapEffectIndexDto>(subRows.Count);

        var matched = 0;
        var colAffecting = 0;
        var nonGateCol = 0;

        foreach (var sr in subRows)
        {
            var layoutId = sr.LayoutId > 0 ? (uint)sr.LayoutId : 0u;
            if (layoutId == 0u || !placements.TryGetValue(layoutId, out var placement))
            {
                entries.Add(new MapEffectIndexDto(
                    Index: sr.SubrowId,
                    LayoutId: layoutId,
                    SourceLgb: null,
                    LayerName: null,
                    SgbPath: null,
                    WorldPosition: null,
                    WorldRotationRad: null,
                    WorldMin: null,
                    WorldMax: null,
                    HasDirectCollision: false,
                    HasSubSgbCollision: false,
                    AffectsCollision: false,
                    IsGateOrSealLike: false,
                    ChangeKinds: [],
                    CollisionTargets: [],
                    States: []));
                continue;
            }

            matched++;
            var dto = AnalyzePlacement(sr.SubrowId, layoutId, placement, warnings);
            if (dto.AffectsCollision)
            {
                colAffecting++;
                if (!dto.IsGateOrSealLike)
                    nonGateCol++;
            }
            entries.Add(dto);
        }

        return new MapEffectTerritoryDumpDto(
            TerritoryId: territoryId,
            ContentFinderConditionId: cfcId,
            InstanceContentId: icId,
            ManagedSgRowId: managedSgRowId,
            DutyName: dutyName,
            BgPath: bgPath,
            TotalIndices: subRows.Count,
            MatchedIndices: matched,
            CollisionAffectingIndices: colAffecting,
            NonGateCollisionIndices: nonGateCol,
            Entries: entries,
            Warnings: warnings);
    }

    private void IndexInstanceContents()
    {
        var icSheet = _gameData.GetExcelSheet<InstanceContent>();
        if (icSheet is null)
            return;

        foreach (var ic in icSheet)
        {
            var mgId = ic.ContentDirectorManagedSG.RowId;
            if (mgId == 0u)
                continue;

            var cfc = ic.ContentFinderCondition.ValueNullable;
            if (!cfc.HasValue)
                continue;

            var cfcId = cfc.Value.RowId;
            var terrId = cfc.Value.TerritoryType.RowId;
            var name = cfc.Value.Name.ToString();
            var link = new InstanceContentLink(ic.RowId, cfcId, mgId, name);
            if (cfcId > 0u)
                _icByCfc.TryAdd(cfcId, link);
            if (terrId > 0u)
                _icByTerr.TryAdd(terrId, link);
        }
    }

    private Dictionary<uint, ManagedSgPlacement> IndexManagedSgbPlacements(string levelDir, List<string> warnings)
    {
        var map = new Dictionary<uint, ManagedSgPlacement>();
        if (string.IsNullOrWhiteSpace(levelDir))
            return map;

        foreach (var lgbName in LgbNames)
        {
            var lgbPath = $"bg/{levelDir}/{lgbName}";
            if (!_gameData.FileExists(lgbPath))
                continue;

            LgbFile? lgb;
            try
            {
                lgb = _gameData.GetFile<LgbFile>(lgbPath);
            }
            catch (Exception ex)
            {
                warnings.Add($"Failed to load {lgbPath}: {ex.Message}");
                continue;
            }
            if (lgb is null)
                continue;

            foreach (var layer in lgb.Layers)
            {
                var layerName = layer.Name ?? string.Empty;
                foreach (var obj in layer.InstanceObjects)
                {
                    if (obj.Object is not LayerCommon.SharedGroupInstanceObject sg)
                        continue;
                    if (string.IsNullOrWhiteSpace(sg.AssetPath))
                        continue;

                    var t = Program.ToSys(obj.Transform.Translation);
                    var r = Program.ToSys(obj.Transform.Rotation);
                    var s = Program.ToSys(obj.Transform.Scale);
                    if (!Program.IsFinite(t) || !Program.IsFinite(r) || !Program.IsFinite(s))
                        continue;

                    map.TryAdd(obj.InstanceId, new ManagedSgPlacement(
                        lgbName,
                        layerName,
                        obj.Name ?? string.Empty,
                        sg.AssetPath,
                        t, r, s));
                }
            }
        }

        return map;
    }

    private MapEffectIndexDto AnalyzePlacement(ushort index, uint layoutId, ManagedSgPlacement placement, List<string> warnings)
    {
        var rootWorld = PcbCollisionParser.BuildTransformMatrix(placement.Translation, placement.Rotation, placement.Scale);
        var sgb = LoadSgbCached(placement.AssetPath, warnings);
        if (sgb is null)
        {
            return new MapEffectIndexDto(
                Index: index,
                LayoutId: layoutId,
                SourceLgb: placement.SourceLgb,
                LayerName: placement.LayerName,
                SgbPath: placement.AssetPath,
                WorldPosition: RoundVec(placement.Translation),
                WorldRotationRad: RoundVec(placement.Rotation),
                WorldMin: null,
                WorldMax: null,
                HasDirectCollision: false,
                HasSubSgbCollision: false,
                AffectsCollision: false,
                IsGateOrSealLike: false,
                ChangeKinds: [],
                CollisionTargets: [],
                States: []);
        }

        var parserTargets = new List<SgbCollisionTarget>();
        var dtoTargets = new List<MapEffectCollisionTargetDto>();
        var hasDirect = false;
        var hasSubSgbCol = false;
        var hasBounds = false;
        var aggMin = new Vector3(float.PositiveInfinity);
        var aggMax = new Vector3(float.NegativeInfinity);

        foreach (var grp in sgb.LayerGroups)
        {
            foreach (var lyr in grp.Layers)
            {
                foreach (var obj in lyr.InstanceObjects)
                {
                    var t = Program.ToSys(obj.Transform.Translation);
                    var r = Program.ToSys(obj.Transform.Rotation);
                    var s = Program.ToSys(obj.Transform.Scale);
                    if (!Program.IsFinite(t) || !Program.IsFinite(r) || !Program.IsFinite(s))
                        continue;

                    var localMat = PcbCollisionParser.BuildTransformMatrix(t, r, s);
                    var worldMat = localMat * rootWorld;

                    switch (obj.Object)
                    {
                        case LayerCommon.CollisionBoxInstanceObject cb:
                        {
                            var pushOut = cb.PushPlayerOut != 0;
                            if (!pushOut)
                                break;
                            var enabled = cb.ParentData.Enabled != 0;
                            hasDirect = true;
                            var (wMin, wMax) = TransformBoxBounds(new Vector3(-1f, -1f, -1f), new Vector3(1f, 1f, 1f), worldMat);
                            var wCenter = new Vector3(worldMat.M41, worldMat.M42, worldMat.M43);
                            var assetLabel = string.IsNullOrWhiteSpace(obj.Name) ? $"cbox_{obj.InstanceId}" : obj.Name;
                            parserTargets.Add(new SgbCollisionTarget(obj.InstanceId, "CollisionBox(PushOut)", assetLabel, enabled, t, s, IsPushPlayerOut: true));
                            dtoTargets.Add(new MapEffectCollisionTargetDto(obj.InstanceId, "CollisionBox(PushOut)", assetLabel, enabled, true, false, RoundVec(wCenter), RoundVec(wMin), RoundVec(wMax)));
                            ExpandBounds(ref hasBounds, ref aggMin, ref aggMax, wMin, wMax);
                            break;
                        }
                        case LayerCommon.BGInstanceObject bg:
                        {
                            var colType = (int)bg.CollisionType;
                            if (colType is not (1 or 2))
                                break;

                            var kind = colType == 1 ? "BG(ColReplace)" : "BG(ColBox)";
                            var pcbPath = colType == 1 ? bg.CollisionAssetPath : bg.AssetPath;
                            var assetName = string.IsNullOrWhiteSpace(pcbPath) ? $"bg_{obj.InstanceId}" : Path.GetFileName(pcbPath);
                            hasDirect = true;

                            Vector3 wMin;
                            Vector3 wMax;
                            var localBounds = colType == 1 && !string.IsNullOrWhiteSpace(pcbPath) ? GetPcbLocalBounds(pcbPath) : null;
                            if (localBounds.HasValue)
                                (wMin, wMax) = TransformBoxBounds(localBounds.Value.Min, localBounds.Value.Max, worldMat);
                            else
                                (wMin, wMax) = TransformBoxBounds(new Vector3(-1f), new Vector3(1f), worldMat);

                            var wCenter = (wMin + wMax) * 0.5f;
                            parserTargets.Add(new SgbCollisionTarget(obj.InstanceId, kind, assetName, true, t, s));
                            dtoTargets.Add(new MapEffectCollisionTargetDto(obj.InstanceId, kind, assetName, true, false, false, RoundVec(wCenter), RoundVec(wMin), RoundVec(wMax)));
                            ExpandBounds(ref hasBounds, ref aggMin, ref aggMax, wMin, wMax);
                            break;
                        }
                        case LayerCommon.SharedGroupInstanceObject subSg:
                        {
                            if (string.IsNullOrWhiteSpace(subSg.AssetPath))
                                break;
                            var subHasCol = ProbeSubSgbHasCollision(subSg.AssetPath, depth: 1, warnings);
                            if (!subHasCol)
                                break;
                            hasSubSgbCol = true;
                            var subName = Path.GetFileName(subSg.AssetPath);
                            var wCenter = new Vector3(worldMat.M41, worldMat.M42, worldMat.M43);
                            var (wMin, wMax) = TransformBoxBounds(new Vector3(-1f), new Vector3(1f), worldMat);
                            parserTargets.Add(new SgbCollisionTarget(obj.InstanceId, "SharedGroup", subName, true, t, s, IsSubSgbWithCollision: true));
                            dtoTargets.Add(new MapEffectCollisionTargetDto(obj.InstanceId, "SharedGroup", subName, true, false, true, RoundVec(wCenter), RoundVec(wMin), RoundVec(wMax)));
                            ExpandBounds(ref hasBounds, ref aggMin, ref aggMax, wMin, wMax);
                            break;
                        }
                    }
                }
            }
        }

        var timelines = SgbTimelineParser.ParseTimelines(sgb.Data);
        var analyzed = SgbTimelineParser.AnalyzeCollisionStates(parserTargets, timelines);
        var states = new List<MapEffectStateTransitionDto>(analyzed.Count);
        var changeKinds = new HashSet<string>(StringComparer.Ordinal);
        var affectsCol = false;

        foreach (var st in analyzed)
        {
            if (st.AffectsCollision)
            {
                affectsCol = true;
                foreach (var k in st.ChangeKinds)
                    changeKinds.Add(k);
            }

            states.Add(new MapEffectStateTransitionDto(
                TimelineIndex: st.TimelineIndex,
                StateHiHex: $"0x{st.StateHiBit:X4}",
                StateHiBit: st.StateHiBit,
                TimelineId: st.TimelineId,
                DurationFrames: st.DurationFrames,
                AffectsCollision: st.AffectsCollision,
                ChangeKinds: st.ChangeKinds,
                Changes: st.Changes.Select(static c => $"{c.AssetName}(#{c.InstanceId}): {c.Detail}").ToList()));
        }

        var isGate = IsGateOrSealLike(placement, dtoTargets);
        var isVfxArena = !affectsCol
            && !isGate
            && states.Count > 0
            && (ContainsAnyToken(placement.AssetPath, VfxArenaTokens)
                || ContainsAnyToken(placement.LayerName, VfxArenaTokens)
                || ContainsAnyToken(placement.ObjectName, VfxArenaTokens));
        return new MapEffectIndexDto(
            Index: index,
            LayoutId: layoutId,
            SourceLgb: placement.SourceLgb,
            LayerName: placement.LayerName,
            SgbPath: placement.AssetPath,
            WorldPosition: RoundVec(placement.Translation),
            WorldRotationRad: RoundVec(placement.Rotation),
            WorldMin: hasBounds ? RoundVec(aggMin) : null,
            WorldMax: hasBounds ? RoundVec(aggMax) : null,
            HasDirectCollision: hasDirect,
            HasSubSgbCollision: hasSubSgbCol,
            AffectsCollision: affectsCol,
            IsGateOrSealLike: isGate,
            ChangeKinds: changeKinds.OrderBy(static k => k, StringComparer.Ordinal).ToList(),
            CollisionTargets: dtoTargets,
            States: states,
            IsVfxArenaCandidate: isVfxArena);
    }

    private bool ProbeSubSgbHasCollision(string sgbPath, int depth, List<string> warnings)
    {
        if (depth > MaxSubSgbProbeDepth)
            return false;
        if (_subSgbHasColCache.TryGetValue(sgbPath, out var cached))
            return cached;

        var sgb = LoadSgbCached(sgbPath, warnings);
        if (sgb is null)
        {
            _subSgbHasColCache[sgbPath] = false;
            return false;
        }

        var found = false;
        foreach (var grp in sgb.LayerGroups)
        {
            foreach (var lyr in grp.Layers)
            {
                foreach (var obj in lyr.InstanceObjects)
                {
                    if (obj.Object is LayerCommon.CollisionBoxInstanceObject cb && cb.PushPlayerOut != 0)
                    {
                        found = true;
                        break;
                    }
                    if (obj.Object is LayerCommon.BGInstanceObject bg && ((int)bg.CollisionType is 1 or 2))
                    {
                        found = true;
                        break;
                    }
                    if (obj.Object is LayerCommon.SharedGroupInstanceObject sub && !string.IsNullOrWhiteSpace(sub.AssetPath)
                        && !string.Equals(sub.AssetPath, sgbPath, StringComparison.OrdinalIgnoreCase))
                    {
                        if (ProbeSubSgbHasCollision(sub.AssetPath, depth + 1, warnings))
                        {
                            found = true;
                            break;
                        }
                    }
                }
                if (found) break;
            }
            if (found) break;
        }

        _subSgbHasColCache[sgbPath] = found;
        return found;
    }

    private (Vector3 Min, Vector3 Max)? GetPcbLocalBounds(string pcbPath)
    {
        if (_pcbBoundsCache.TryGetValue(pcbPath, out var cached))
            return cached;

        (Vector3 Min, Vector3 Max)? bounds = null;
        try
        {
            if (_gameData.FileExists(pcbPath))
            {
                var bytes = _gameData.GetFile(pcbPath)?.Data;
                if (bytes is not null)
                {
                    var tris = new List<CollisionTriangle>();
                    var stats = new PcbParseStats();
                    PcbCollisionParser.ParseResourcePcb(bytes, Matrix4x4.Identity, 0, isDynamicSgb: true, tris, stats);
                    if (tris.Count > 0)
                    {
                        var min = new Vector3(float.PositiveInfinity);
                        var max = new Vector3(float.NegativeInfinity);
                        foreach (var tri in tris)
                        {
                            min = Vector3.Min(min, Vector3.Min(tri.A, Vector3.Min(tri.B, tri.C)));
                            max = Vector3.Max(max, Vector3.Max(tri.A, Vector3.Max(tri.B, tri.C)));
                        }
                        bounds = (min, max);
                    }
                }
            }
        }
        catch
        {
            bounds = null;
        }

        _pcbBoundsCache[pcbPath] = bounds;
        return bounds;
    }

    private SgbFile? LoadSgbCached(string path, List<string> warnings)
    {
        if (_sgbCache.TryGetValue(path, out var cached))
            return cached;

        SgbFile? loaded = null;
        try
        {
            if (_gameData.FileExists(path))
                loaded = _gameData.GetFile<SgbFile>(path);
        }
        catch (Exception ex)
        {
            warnings.Add($"Failed to load SGB {path}: {ex.Message}");
        }

        _sgbCache[path] = loaded;
        return loaded;
    }

    private static bool IsGateOrSealLike(ManagedSgPlacement placement, List<MapEffectCollisionTargetDto> targets)
    {
        if (ContainsAnyToken(placement.AssetPath, GateOrSealTokens)
            || ContainsAnyToken(placement.LayerName, GateOrSealTokens)
            || ContainsAnyToken(placement.ObjectName, GateOrSealTokens))
        {
            return true;
        }

        if (targets.Count == 0)
            return false;

        // 如果所有碰撞目标都是高瘦薄墙（厚度 <= 2.5 且名字带 door/gate/seal/fence 等），视为封门墙。
        var allGateNamed = targets.All(static t => ContainsAnyToken(t.AssetName, GateOrSealTokens));
        if (allGateNamed)
            return true;

        var allThinVerticalBoxes = targets.All(static t =>
        {
            if (!t.IsPushPlayerOut) return false;
            var dx = MathF.Abs(t.WorldMax[0] - t.WorldMin[0]);
            var dz = MathF.Abs(t.WorldMax[2] - t.WorldMin[2]);
            var minHoriz = MathF.Min(dx, dz);
            var maxHoriz = MathF.Max(dx, dz);
            var dy = MathF.Abs(t.WorldMax[1] - t.WorldMin[1]);
            return minHoriz <= 2.5f && maxHoriz >= 6f && dy >= 3f;
        });
        return allThinVerticalBoxes;
    }

    internal static MapEffectAuditFindingDto AuditArenaAgainstDump(ArenaCatalogItem item, MapEffectTerritoryDumpDto dump)
    {
        var arenaRadius = MathF.Max(item.HalfWidthOrRadius, item.HalfLength > 0f ? item.HalfLength : item.HalfWidthOrRadius);
        if (arenaRadius <= 1f)
            arenaRadius = 20f;
        var aMinX = item.CenterX - arenaRadius - ArenaOverlapPaddingYalms;
        var aMaxX = item.CenterX + arenaRadius + ArenaOverlapPaddingYalms;
        var aMinZ = item.CenterZ - arenaRadius - ArenaOverlapPaddingYalms;
        var aMaxZ = item.CenterZ + arenaRadius + ArenaOverlapPaddingYalms;

        var inArena = new List<ushort>();
        var vfxOnlyInArena = new List<ushort>();
        var gateOrOut = new List<ushort>();
        var kinds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var entry in dump.Entries)
        {
            if (entry.AffectsCollision)
            {
                if (entry.IsGateOrSealLike)
                {
                    gateOrOut.Add(entry.Index);
                    continue;
                }

                if (OverlapsArena(entry, item.CenterX, item.CenterZ, arenaRadius, aMinX, aMaxX, aMinZ, aMaxZ))
                {
                    inArena.Add(entry.Index);
                    foreach (var k in entry.ChangeKinds)
                        kinds.Add(k);
                }
                else
                {
                    gateOrOut.Add(entry.Index);
                }
                continue;
            }

            if (entry.IsVfxArenaCandidate
                && !entry.IsGateOrSealLike
                && OverlapsArena(entry, item.CenterX, item.CenterZ, arenaRadius, aMinX, aMaxX, aMinZ, aMaxZ))
            {
                vfxOnlyInArena.Add(entry.Index);
                kinds.Add("VfxOnlyArenaCandidate");
            }
        }

        List<ushort>? uncovered = null;
        string severity;
        if (inArena.Count > 0)
        {
            if (!item.UsesMapEffect)
            {
                severity = "HighRisk";
            }
            else if (item.HandledMapEffectIndices is { Count: > 0 } handled)
            {
                var handledSet = new HashSet<ushort>(handled);
                var missing = inArena.Where(idx => !handledSet.Contains(idx)).ToList();
                if (missing.Count > 0)
                {
                    uncovered = missing;
                    severity = "PartialCoverage";
                }
                else
                {
                    severity = "CoveredByScript";
                }
            }
            else
            {
                severity = "UnverifiedCoverage";
            }
        }
        else if (vfxOnlyInArena.Count > 0 && !item.UsesMapEffect)
        {
            severity = "VfxOnlyWarning";
        }
        else
        {
            severity = "GateOrOutsideOnly";
        }

        var sortedKinds = kinds.OrderBy(static k => k, StringComparer.Ordinal).ToList();
        var summary = severity switch
        {
            "PartialCoverage" => $"inArena=[{string.Join(",", inArena.Take(16))}{(inArena.Count > 16 ? ",..." : "")}] uncovered=[{string.Join(",", uncovered!.Take(16))}{(uncovered!.Count > 16 ? ",..." : "")}] kinds=[{string.Join(",", sortedKinds)}] usesMapEffect=True",
            "VfxOnlyWarning" => $"vfxOnlyInArena=[{string.Join(",", vfxOnlyInArena.Take(16))}{(vfxOnlyInArena.Count > 16 ? ",..." : "")}] (no collision MapEffect, script lacks OnMapEffect)",
            _ when inArena.Count == 0 => $"No non-gate dynamic collision MapEffect near arena (gate/outside={gateOrOut.Count}).",
            _ => $"inArena=[{string.Join(",", inArena.Take(16))}{(inArena.Count > 16 ? ",..." : "")}] kinds=[{string.Join(",", sortedKinds)}] usesMapEffect={item.UsesMapEffect}"
        };

        return new MapEffectAuditFindingDto(
            DutyKey: item.DutyKey,
            TerritoryId: item.TerritoryId,
            ContentType: item.ContentType,
            ModuleName: item.ModuleName,
            StageIndex: item.StageIndex,
            Severity: severity,
            UsesMapEffect: item.UsesMapEffect,
            HasScriptArenaDefense: item.HasSetArenaModifier || item.UsesComplexPolygon || item.UsesPlatformIsland,
            ManagedSgRowId: dump.ManagedSgRowId,
            InArenaDynamicIndicesCount: inArena.Count,
            GateOrOutsideIndicesCount: gateOrOut.Count,
            ChangeKinds: sortedKinds,
            InArenaIndices: inArena,
            GateOrSealIndices: gateOrOut,
            Summary: summary,
            VfxOnlyInArenaIndices: vfxOnlyInArena.Count > 0 ? vfxOnlyInArena : null,
            UncoveredCollisionIndices: uncovered);
    }

    private static bool OverlapsArena(
        MapEffectIndexDto entry,
        float cx,
        float cz,
        float radius,
        float aMinX,
        float aMaxX,
        float aMinZ,
        float aMaxZ)
    {
        if (entry.WorldMin is { Length: 3 } wMin && entry.WorldMax is { Length: 3 } wMax)
        {
            var overlapX = wMax[0] >= aMinX && wMin[0] <= aMaxX;
            var overlapZ = wMax[2] >= aMinZ && wMin[2] <= aMaxZ;
            if (overlapX && overlapZ)
                return true;
        }

        if (entry.WorldPosition is { Length: 3 } wp)
        {
            var dx = wp[0] - cx;
            var dz = wp[2] - cz;
            if (dx * dx + dz * dz <= (radius + ArenaOverlapPaddingYalms) * (radius + ArenaOverlapPaddingYalms))
                return true;
        }

        return false;
    }

    private static BenchmarkCheckDto VerifyP7nBenchmark(MapEffectTerritoryDumpDto p7n)
    {
        var idx0 = p7n.Entries.FirstOrDefault(static e => e.Index == 0);
        var hasIdx0States = idx0 is not null
            && idx0.ChangeKinds.Contains("TransformYShift")
            && idx0.States.Any(static s => s.StateHiBit == 0x0020u && s.AffectsCollision)
            && idx0.States.Any(static s => s.StateHiBit == 0x0080u && s.AffectsCollision)
            && idx0.States.Any(static s => s.StateHiBit == 0x0800u && s.AffectsCollision);

        var bridgesOk = true;
        foreach (ushort bi in new ushort[] { 1, 2, 3 })
        {
            var b = p7n.Entries.FirstOrDefault(e => e.Index == bi);
            if (b is null
                || !b.States.Any(static s => s.StateHiBit == 0x0002u && s.AffectsCollision)
                || !b.States.Any(static s => s.StateHiBit == 0x0008u && s.AffectsCollision))
            {
                bridgesOk = false;
            }
        }

        return new BenchmarkCheckDto(
            Name: "P7N_T1085_ArenaAndBridges",
            DutyKey: "p7nagdistis",
            TargetDescription: "Index 0 has TransformYShift (0x0020/0x0080/0x0800) and Index 1/2/3 bridges have 0x0002/0x0008.",
            Passed: hasIdx0States && bridgesOk,
            Summary: $"idx0Ok={hasIdx0States} bridgesOk={bridgesOk} colIndices={p7n.CollisionAffectingIndices}/{p7n.TotalIndices}");
    }

    private static BenchmarkCheckDto VerifyP12nBenchmark(MapEffectTerritoryDumpDto p12n)
    {
        var okTiles = 0;
        for (ushort ti = 0; ti < 8; ti++)
        {
            var tile = p12n.Entries.FirstOrDefault(e => e.Index == ti);
            if (tile is not null
                && tile.ChangeKinds.Contains("CollisionToggle")
                && tile.States.Any(static s => s.StateHiBit == 0x0004u && s.AffectsCollision)
                && tile.States.Any(static s => s.StateHiBit == 0x0008u && s.AffectsCollision))
            {
                okTiles++;
            }
        }

        return new BenchmarkCheckDto(
            Name: "P12N_T1153_EightFloorTiles",
            DutyKey: "p12nathena",
            TargetDescription: "Index 0..7 have CollisionToggle (C055) with stateHi 0x0004/0x0008.",
            Passed: okTiles == 8,
            Summary: $"matchedTiles={okTiles}/8 colIndices={p12n.CollisionAffectingIndices}/{p12n.TotalIndices}");
    }

    private static void PrintTerritorySummary(MapEffectTerritoryDumpDto dump, bool verbose)
    {
        Console.WriteLine($"[T={dump.TerritoryId}] {dump.DutyName} (CFC={dump.ContentFinderConditionId}, ManagedSG={dump.ManagedSgRowId}): total={dump.TotalIndices}, matched={dump.MatchedIndices}, colAffecting={dump.CollisionAffectingIndices}, nonGateCol={dump.NonGateCollisionIndices}");
        if (!verbose)
            return;

        foreach (var e in dump.Entries)
        {
            var pos = e.WorldPosition is { Length: 3 } wp ? $"({wp[0]:F1},{wp[1]:F1},{wp[2]:F1})" : "-";
            var sgbName = e.SgbPath is null ? "-" : Path.GetFileName(e.SgbPath);
            var activeStates = e.States
                .Where(static s => s.AffectsCollision)
                .Select(static s => $"{s.StateHiHex}[{string.Join("/", s.ChangeKinds)}]")
                .ToList();
            var gateTag = e.IsGateOrSealLike ? " [GATE]" : string.Empty;
            Console.WriteLine($"  idx={e.Index,2} layout={e.LayoutId,-8} {sgbName,-28} pos={pos,-20}{gateTag} states={string.Join(", ", activeStates.Take(10))}{(activeStates.Count > 10 ? ", ..." : "")}");
        }
    }

    private static (Vector3 Min, Vector3 Max) TransformBoxBounds(Vector3 localMin, Vector3 localMax, Matrix4x4 world)
    {
        var min = new Vector3(float.PositiveInfinity);
        var max = new Vector3(float.NegativeInfinity);
        for (var i = 0; i < 8; i++)
        {
            var corner = new Vector3(
                (i & 1) == 0 ? localMin.X : localMax.X,
                (i & 2) == 0 ? localMin.Y : localMax.Y,
                (i & 4) == 0 ? localMin.Z : localMax.Z);
            var w = Vector3.Transform(corner, world);
            min = Vector3.Min(min, w);
            max = Vector3.Max(max, w);
        }
        return (min, max);
    }

    private static void ExpandBounds(ref bool hasBounds, ref Vector3 min, ref Vector3 max, Vector3 addMin, Vector3 addMax)
    {
        if (!hasBounds)
        {
            min = addMin;
            max = addMax;
            hasBounds = true;
            return;
        }
        min = Vector3.Min(min, addMin);
        max = Vector3.Max(max, addMax);
    }

    private static float[] RoundVec(Vector3 v) =>
        [MathF.Round(v.X, 2), MathF.Round(v.Y, 2), MathF.Round(v.Z, 2)];

    private static string StripLastSegment(string path)
    {
        var idx = path.LastIndexOf('/');
        return idx > 0 ? path[..idx] : path;
    }

    private static bool ContainsAnyToken(string? text, string[] tokens)
    {
        if (string.IsNullOrEmpty(text))
            return false;
        for (var i = 0; i < tokens.Length; i++)
        {
            if (text.Contains(tokens[i], StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static MapEffectTerritoryDumpDto EmptyDump(uint terrId, string name, string bgPath, List<string> warnings) =>
        new(terrId, 0u, 0u, 0u, name, bgPath, 0, 0, 0, 0, [], warnings);

    private static int SeverityOrder(string severity) => severity switch
    {
        "HighRisk" => 0,
        "PartialCoverage" or "UnverifiedCoverage" => 1,
        "VfxOnlyWarning" => 2,
        "CoveredByScript" => 3,
        "GateOrOutsideOnly" => 4,
        _ => 5
    };

    private static string BuildMarkdownReport(MapEffectAuditReportDto r)
    {
        var sb = new StringBuilder(8192);
        sb.AppendLine("# 全仓副本 MapEffect 碰撞盲区体检报告 (`audit-mapeffects`)");
        sb.AppendLine();
        sb.AppendLine($"- 生成时间（UTC）：`{r.GeneratedAtUtc}`");
        sb.AppendLine($"- 游戏目录：`{r.GameDir}`");
        sb.AppendLine($"- 耗时：`{r.ElapsedSeconds:F2}s`");
        sb.AppendLine($"- 目录总数：`{r.TotalArenasInCatalog}`，已审计：**`{r.AuditedArenas}`**，无 `ContentDirectorManagedSG`：`{r.NoManagedSgArenas}`");
        sb.AppendLine();
        sb.AppendLine("## 门禁结果");
        sb.AppendLine();
        foreach (var bm in r.Benchmarks)
            sb.AppendLine($"- **`{bm.Name}`**：{(bm.Passed ? "PASS" : "FAIL")} — {bm.Summary}");
        sb.AppendLine();
        sb.AppendLine("## 分级统计");
        sb.AppendLine();
        sb.AppendLine("| 分级 | 数量 |");
        sb.AppendLine("|---|---:|");
        foreach (var kv in r.CountsBySeverity)
            sb.AppendLine($"| `{kv.Key}` | {kv.Value} |");
        sb.AppendLine();
        sb.AppendLine("## 变更类型分布");
        sb.AppendLine();
        sb.AppendLine("| 变更类型 | 涉及场地数 |");
        sb.AppendLine("|---|---:|");
        foreach (var kv in r.CountsByChangeKind)
            sb.AppendLine($"| `{kv.Key}` | {kv.Value} |");
        sb.AppendLine();
        sb.AppendLine("## HighRisk 明细（场地内存在动态碰撞 MapEffect 但脚本未监听 OnMapEffect）");
        sb.AppendLine();
        var high = r.Findings.Where(static f => f.Severity == "HighRisk").ToList();
        if (high.Count == 0)
        {
            sb.AppendLine("无。");
        }
        else
        {
            sb.AppendLine("| 副本 | Territory | 模块 | 类别 | 场内 Index 数 | 变更类型 | Index 列表 |");
            sb.AppendLine("|---|---:|---|---|---:|---|---|");
            foreach (var f in high)
            {
                var idxList = string.Join(",", f.InArenaIndices.Take(12)) + (f.InArenaIndices.Count > 12 ? ",..." : "");
                sb.AppendLine($"| `{f.DutyKey}` | {f.TerritoryId} | `{f.ModuleName}` (S{f.StageIndex}) | {f.ContentType} | {f.InArenaDynamicIndicesCount} | `{string.Join(",", f.ChangeKinds)}` | `{idxList}` |");
            }
        }

        var partial = r.Findings.Where(static f => f.Severity == "PartialCoverage").ToList();
        if (partial.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## PartialCoverage 明细（脚本已监听 OnMapEffect，但未覆盖全部场内动态碰撞 Index）");
            sb.AppendLine();
            sb.AppendLine("| 副本 | Territory | 模块 | 未覆盖 Index | 全部场内 Index |");
            sb.AppendLine("|---|---:|---|---|---|");
            foreach (var f in partial)
            {
                var miss = f.UncoveredCollisionIndices is { Count: > 0 } u ? string.Join(",", u.Take(12)) + (u.Count > 12 ? ",..." : "") : "-";
                var all = string.Join(",", f.InArenaIndices.Take(12)) + (f.InArenaIndices.Count > 12 ? ",..." : "");
                sb.AppendLine($"| `{f.DutyKey}` | {f.TerritoryId} | `{f.ModuleName}` (S{f.StageIndex}) | `{miss}` | `{all}` |");
            }
        }

        var vfxOnly = r.Findings.Where(static f => f.Severity == "VfxOnlyWarning").ToList();
        if (vfxOnly.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## VfxOnlyWarning 明细（场地内存在非碰撞 VFX/外圈环形 MapEffect 候选且脚本未监听 OnMapEffect）");
            sb.AppendLine();
            sb.AppendLine("| 副本 | Territory | 模块 | 类别 | 候选 VFX Index |");
            sb.AppendLine("|---|---:|---|---|---|");
            foreach (var f in vfxOnly)
            {
                var vfx = f.VfxOnlyInArenaIndices is { Count: > 0 } v ? string.Join(",", v.Take(12)) + (v.Count > 12 ? ",..." : "") : "-";
                sb.AppendLine($"| `{f.DutyKey}` | {f.TerritoryId} | `{f.ModuleName}` (S{f.StageIndex}) | {f.ContentType} | `{vfx}` |");
            }
        }
        return sb.ToString();
    }
}
