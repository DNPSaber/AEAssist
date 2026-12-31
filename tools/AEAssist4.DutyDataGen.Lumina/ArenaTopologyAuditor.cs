using System.Diagnostics;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Lumina;

namespace AEAssist4.DutyDataGen.Lumina;

/// <summary>从 DutyDataGen 导出的 Boss 场地目录条目。</summary>
internal sealed record ArenaCatalogItem(
    string DutyKey,
    uint TerritoryId,
    string ContentType,
    string ModuleName,
    int StageIndex,
    string Shape,
    float CenterX,
    float CenterZ,
    float HalfWidthOrRadius,
    float HalfLength,
    float RotationRad,
    int CutoutCount,
    float? ReferenceFloorY,
    bool HasSetArenaModifier,
    bool UsesComplexPolygon,
    bool UsesPlatformIsland,
    bool UsesMapEffect,
    bool HasPointAnchorGoal,
    bool HasMandatoryPointAnchor,
    List<ushort>? HandledMapEffectIndices = null);

/// <summary>Boss 场地目录 JSON 文档。</summary>
internal sealed record ArenaCatalogFile(
    int SchemaVersion,
    string GeneratedAtUtc,
    string DataDir,
    int EntryCount,
    List<ArenaCatalogItem> Entries);

/// <summary>单个 Boss 场地的静态碰撞拓扑审计结果。</summary>
internal sealed record ArenaTopologyFindingDto(
    string DutyKey,
    uint TerritoryId,
    string ContentType,
    string ModuleName,
    int StageIndex,
    string Shape,
    float CenterX,
    float CenterZ,
    float HalfWidthOrRadius,
    float HalfLength,
    string Severity,
    List<string> Flags,
    int TotalSampleCells,
    int WalkableCells,
    int DynamicSgbCells,
    int MainComponentCount,
    int ErodedComponentCount,
    int MaxHoleCells,
    float HoleRatio,
    float DynamicSgbRatio,
    float ElevationSpreadY,
    bool HasScriptArenaDefense,
    bool UsesMapEffect,
    bool HasMandatoryPointAnchor,
    string Summary);

/// <summary>全量 Boss 场地静态碰撞拓扑体检报告。</summary>
internal sealed record ArenaTopologyReportDto(
    int SchemaVersion,
    string GeneratedAtUtc,
    string GameDir,
    string CatalogPath,
    double ElapsedSeconds,
    int TotalArenasInCatalog,
    int AuditedArenas,
    int SkippedUnsupportedOrNoData,
    Dictionary<string, int> CountsBySeverity,
    Dictionary<string, int> CountsByFlag,
    List<BenchmarkCheckDto> Benchmarks,
    List<string> Warnings,
    List<ArenaTopologyFindingDto> Findings);

/// <summary>
/// Boss 场地静态碰撞拓扑体检命令（audit-arenas）：
/// 结合 DutyDataGen 导出的 Boss 场地目录与 FFXIV sqpack 静态碰撞，
/// 检出多岛断裂、窄桥（如多恩美格老三独木桥）、内部空洞、动态 SGB 地板与多高程平台，并与脚本覆盖标记交叉评级。
/// </summary>
internal static class ArenaTopologyAuditor
{
    private const float SampleStepYalms = 1.0f;
    private const float EdgeInsetYalms = 1.0f;
    private const float HoleEdgeMarginYalms = 2.0f;
    private const float FloorBandHalfYalms = 6.0f;
    private const float RefFloorBandHalfYalms = 8.0f;
    private const int MinSampleCells = 25;
    private const int MinWalkableCells = 10;
    private const float MinWalkableRatio = 0.15f;
    private const int MinMainComponentCells = 8;
    private const int MinErodedComponentCells = 12;
    private const int MinHoleCells = 16;
    private const float MinHoleRatio = 0.10f;
    private const int MinDynamicSgbCells = 8;
    private const float MinDynamicSgbRatio = 0.05f;
    private const float MultiElevationSpreadThreshold = 4.0f;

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

    /// <summary>CLI 执行入口。</summary>
    public static int Run(Dictionary<string, string> opts)
    {
        var gameDir = opts.GetValueOrDefault("game");
        var catalogPath = opts.GetValueOrDefault("catalog");
        if (string.IsNullOrWhiteSpace(gameDir) || string.IsNullOrWhiteSpace(catalogPath))
        {
            Console.Error.WriteLine("[audit-arenas] Missing required --game <ffxiv-game-dir> --catalog <arena-catalog.json>.");
            return 1;
        }
        if (!File.Exists(catalogPath))
        {
            Console.Error.WriteLine($"[audit-arenas] Catalog file not found: {catalogPath}");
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
        var findings = new List<ArenaTopologyFindingDto>();
        var warnings = new List<string>();
        var benchmarks = new List<BenchmarkCheckDto>();
        var skipped = 0;

        using var gameData = Program.OpenGameData(gameDir);
        var loader = new SqpackCollisionLoader(gameData);
        var worldCache = new Dictionary<uint, LoadedCollisionWorld?>();

        var groupsByTerr = targets
            .GroupBy(static e => e.TerritoryId)
            .OrderBy(static g => g.Key)
            .ToList();

        foreach (var group in groupsByTerr)
        {
            var terrId = group.Key;
            if (terrId == 0u)
            {
                skipped += group.Count();
                continue;
            }

            LoadedCollisionWorld? loaded;
            if (!worldCache.TryGetValue(terrId, out loaded))
            {
                try
                {
                    loaded = loader.LoadTerritory(terrId);
                }
                catch (Exception ex)
                {
                    loaded = null;
                    warnings.Add($"Terr={terrId}: failed to load collision ({ex.Message})");
                }
                worldCache[terrId] = loaded;
            }

            if (loaded is null || loaded.World.TriangleCount == 0)
            {
                skipped += group.Count();
                continue;
            }

            foreach (var item in group)
            {
                var finding = AuditArenaInWorld(item, loaded.World);
                if (finding.Flags.Contains("NoStaticFloorData") || finding.Flags.Contains("UnsupportedShape"))
                {
                    skipped++;
                    continue;
                }
                findings.Add(finding);
            }
        }

        // 内置门禁：A31AngraMainyu_A35Atomos_MultiIslandCover（真实 sqpack 多岛 + 窄桥 + 盖板样本）
        var atomosItem = catalog.Entries.FirstOrDefault(static e =>
            string.Equals(e.DutyKey, "a31angramainyu", StringComparison.OrdinalIgnoreCase)
            && string.Equals(e.ModuleName, "A35AtomosModule", StringComparison.OrdinalIgnoreCase));
        if (atomosItem is not null && worldCache.TryGetValue(atomosItem.TerritoryId, out var atomosLoaded) && atomosLoaded is not null)
        {
            var currentRes = AuditArenaInWorld(atomosItem, atomosLoaded.World);
            var stripped = atomosItem with { HasSetArenaModifier = false, UsesComplexPolygon = false, UsesPlatformIsland = false };
            var strippedRes = AuditArenaInWorld(stripped, atomosLoaded.World);

            var hasTopologyFlag = currentRes.Flags.Contains("ArenaMultiIsland")
                && currentRes.Flags.Contains("ArenaNarrowBridgeOrSplit")
                && currentRes.Flags.Contains("ArenaBgPartCoverOverVoid");
            var currentCovered = currentRes.Severity == "CoveredByScript";
            var strippedHigh = strippedRes.Severity == "HighRisk";

            benchmarks.Add(new BenchmarkCheckDto(
                Name: "A31AngraMainyu_A35Atomos_MultiIslandCover",
                DutyKey: "a31angramainyu",
                TargetDescription: "Detect ArenaMultiIsland + ArenaNarrowBridgeOrSplit + ArenaBgPartCoverOverVoid on A35AtomosModule; CoveredByScript on current script, HighRisk when defense flags cleared.",
                Passed: hasTopologyFlag && currentCovered && strippedHigh,
                Summary: $"Module={atomosItem.ModuleName} Flags=[{string.Join(",", currentRes.Flags)}] Current={currentRes.Severity} Stripped={strippedRes.Severity} (main={currentRes.MainComponentCount}, eroded={currentRes.ErodedComponentCount}, holeMax={currentRes.MaxHoleCells}, holeRatio={currentRes.HoleRatio:P1})"));
        }
        else if (dutyFilter.Count == 0)
        {
            benchmarks.Add(new BenchmarkCheckDto(
                Name: "A31AngraMainyu_A35Atomos_MultiIslandCover",
                DutyKey: "a31angramainyu",
                TargetDescription: "Detect ArenaMultiIsland + ArenaNarrowBridgeOrSplit + ArenaBgPartCoverOverVoid on A35AtomosModule.",
                Passed: false,
                Summary: "a31angramainyu A35AtomosModule entry or collision world not available."));
        }

        sw.Stop();

        var sortedFindings = findings
            .OrderBy(static f => SeverityOrder(f.Severity))
            .ThenBy(static f => f.DutyKey, StringComparer.OrdinalIgnoreCase)
            .ThenBy(static f => f.StageIndex)
            .ToList();

        var bySeverity = sortedFindings
            .GroupBy(static f => f.Severity, StringComparer.Ordinal)
            .OrderBy(static g => SeverityOrder(g.Key))
            .ToDictionary(static g => g.Key, static g => g.Count(), StringComparer.Ordinal);

        var byFlag = sortedFindings
            .SelectMany(static f => f.Flags)
            .GroupBy(static x => x, StringComparer.Ordinal)
            .OrderByDescending(static g => g.Count())
            .ThenBy(static g => g.Key, StringComparer.Ordinal)
            .ToDictionary(static g => g.Key, static g => g.Count(), StringComparer.Ordinal);

        var report = new ArenaTopologyReportDto(
            SchemaVersion: 1,
            GeneratedAtUtc: DateTime.UtcNow.ToString("O"),
            GameDir: Path.GetFullPath(gameDir),
            CatalogPath: Path.GetFullPath(catalogPath),
            ElapsedSeconds: Math.Round(sw.Elapsed.TotalSeconds, 2),
            TotalArenasInCatalog: targets.Count,
            AuditedArenas: sortedFindings.Count,
            SkippedUnsupportedOrNoData: skipped,
            CountsBySeverity: bySeverity,
            CountsByFlag: byFlag,
            Benchmarks: benchmarks,
            Warnings: warnings,
            Findings: sortedFindings);

        if (opts.TryGetValue("out", out var outPath) && !string.IsNullOrWhiteSpace(outPath))
        {
            FlowJsonOptions.WriteTextAtomic(outPath, JsonSerializer.Serialize(report, WriteOptions) + "\n");
            var mdPath = Path.ChangeExtension(outPath, ".md");
            FlowJsonOptions.WriteTextAtomic(mdPath, BuildMarkdownReport(report));
            Console.WriteLine($"[audit-arenas] Report written: {Path.GetFullPath(outPath)} (+ {Path.GetFileName(mdPath)})");
        }

        Console.WriteLine($"[audit-arenas] Done in {report.ElapsedSeconds:F2}s | catalog={targets.Count}, audited={sortedFindings.Count}, skipped={skipped}");
        Console.WriteLine($"[audit-arenas] Severity: {string.Join(", ", bySeverity.Select(static kv => $"{kv.Key}={kv.Value}"))}");
        Console.WriteLine($"[audit-arenas] Flags   : {string.Join(", ", byFlag.Select(static kv => $"{kv.Key}={kv.Value}"))}");
        foreach (var bm in benchmarks)
            Console.WriteLine($"[audit-arenas] Benchmark {bm.Name}: {(bm.Passed ? "PASS" : "FAIL")} — {bm.Summary}");

        return benchmarks.All(static b => b.Passed) ? 0 : 1;
    }

    /// <summary>在给定静态碰撞世界内审计单个 Boss 场地（零 Lumina 依赖，供单测直调）。</summary>
    internal static ArenaTopologyFindingDto AuditArenaInWorld(ArenaCatalogItem item, SpatialCollisionWorld world)
    {
        var hasDefense = item.HasSetArenaModifier || item.UsesComplexPolygon || item.UsesPlatformIsland;
        var isCircleShape = string.Equals(item.Shape, "Circle", StringComparison.OrdinalIgnoreCase);
        var isRectShape = string.Equals(item.Shape, "Rect", StringComparison.OrdinalIgnoreCase);
        var isCustomDiffShape = string.Equals(item.Shape, "CustomDiff", StringComparison.OrdinalIgnoreCase);
        var customDiffIsRect = isCustomDiffShape && float.IsFinite(item.HalfLength) && item.HalfLength >= 4.0f && item.HalfLength <= 100.0f;

        var isSupportedShape = (isCircleShape || isRectShape || isCustomDiffShape)
            && float.IsFinite(item.HalfWidthOrRadius) && item.HalfWidthOrRadius >= 4.0f && item.HalfWidthOrRadius <= 100.0f
            && (!isRectShape || (float.IsFinite(item.HalfLength) && item.HalfLength >= 4.0f && item.HalfLength <= 100.0f));

        if (!isSupportedShape)
        {
            return new ArenaTopologyFindingDto(
                item.DutyKey, item.TerritoryId, item.ContentType, item.ModuleName, item.StageIndex,
                item.Shape, item.CenterX, item.CenterZ, item.HalfWidthOrRadius, item.HalfLength,
                Severity: hasDefense ? "CoveredByScript" : "Skipped",
                Flags: ["UnsupportedShape"],
                TotalSampleCells: 0, WalkableCells: 0, DynamicSgbCells: 0,
                MainComponentCount: 0, ErodedComponentCount: 0, MaxHoleCells: 0, HoleRatio: 0f,
                DynamicSgbRatio: 0f, ElevationSpreadY: 0f,
                HasScriptArenaDefense: hasDefense,
                UsesMapEffect: item.UsesMapEffect,
                HasMandatoryPointAnchor: item.HasMandatoryPointAnchor,
                Summary: $"Shape '{item.Shape}' skipped (non-Circle/Rect/CustomDiff or out of size range).");
        }

        var isCircle = isCircleShape || (isCustomDiffShape && !customDiffIsRect);
        var halfW = isCircle ? item.HalfWidthOrRadius : item.HalfWidthOrRadius;
        var halfL = isCircle ? item.HalfWidthOrRadius : item.HalfLength;
        var cos = MathF.Cos(-item.RotationRad);
        var sin = MathF.Sin(-item.RotationRad);
        var cosInv = MathF.Cos(item.RotationRad);
        var sinInv = MathF.Sin(item.RotationRad);

        var cols = Math.Clamp((int)MathF.Floor((halfW * 2f) / SampleStepYalms) + 1, 3, 205);
        var rows = Math.Clamp((int)MathF.Floor((halfL * 2f) / SampleStepYalms) + 1, 3, 205);

        var insideMask = new bool[rows, cols];
        var interiorMask = new bool[rows, cols];
        var rawWalkableList = new List<List<SurfaceHit>?>(rows * cols);
        var cellHits = new List<SurfaceHit>?[rows, cols];
        var allCandidateYs = new List<float>(rows * cols);
        var totalSamples = 0;
        var anyWalkableCount = 0;

        for (var r = 0; r < rows; r++)
        {
            var lz = -halfL + r * SampleStepYalms;
            for (var c = 0; c < cols; c++)
            {
                var lx = -halfW + c * SampleStepYalms;
                float edgeDist;
                if (isCircle)
                    edgeDist = halfW - MathF.Sqrt(lx * lx + lz * lz);
                else
                    edgeDist = MathF.Min(halfW - MathF.Abs(lx), halfL - MathF.Abs(lz));

                if (edgeDist < EdgeInsetYalms)
                    continue;

                insideMask[r, c] = true;
                if (edgeDist >= HoleEdgeMarginYalms)
                    interiorMask[r, c] = true;
                totalSamples++;

                var wx = item.CenterX + lx * cosInv - lz * sinInv;
                var wz = item.CenterZ + lx * sinInv + lz * cosInv;
                var hits = world.QueryVerticalHits(wx, wz);
                var walkable = world.FilterWalkableWithHeadroom(hits, out _, out _);
                if (walkable.Count > 0)
                {
                    anyWalkableCount++;
                    cellHits[r, c] = walkable;
                    rawWalkableList.Add(walkable);
                    foreach (var h in walkable)
                        allCandidateYs.Add(h.Y);
                }
            }
        }

        if (totalSamples < MinSampleCells || anyWalkableCount < MinWalkableCells || (float)anyWalkableCount / totalSamples < MinWalkableRatio)
        {
            return new ArenaTopologyFindingDto(
                item.DutyKey, item.TerritoryId, item.ContentType, item.ModuleName, item.StageIndex,
                item.Shape, item.CenterX, item.CenterZ, item.HalfWidthOrRadius, item.HalfLength,
                Severity: "Skipped",
                Flags: ["NoStaticFloorData"],
                TotalSampleCells: totalSamples, WalkableCells: anyWalkableCount, DynamicSgbCells: 0,
                MainComponentCount: 0, ErodedComponentCount: 0, MaxHoleCells: 0, HoleRatio: 0f,
                DynamicSgbRatio: 0f, ElevationSpreadY: 0f,
                HasScriptArenaDefense: hasDefense,
                UsesMapEffect: item.UsesMapEffect,
                HasMandatoryPointAnchor: item.HasMandatoryPointAnchor,
                Summary: $"Insufficient static floor coverage ({anyWalkableCount}/{totalSamples} cells).");
        }

        // 确定基准层 floorY
        float refY;
        float bandHalf;
        if (item.ReferenceFloorY.HasValue && float.IsFinite(item.ReferenceFloorY.Value))
        {
            refY = item.ReferenceFloorY.Value;
            bandHalf = RefFloorBandHalfYalms;
        }
        else
        {
            refY = FindDominantElevation(allCandidateYs);
            bandHalf = FloorBandHalfYalms;
        }

        var walkMask = new bool[rows, cols];
        var staticOnlyWalkMask = new bool[rows, cols];
        var terrainOnlyWalkMask = new bool[rows, cols];
        var floorYs = new List<float>(anyWalkableCount);
        var walkableCells = 0;
        var staticWalkableCells = 0;
        var terrainWalkableCells = 0;
        var dynamicSgbCells = 0;
        var interiorTotal = 0;
        var interiorHoleTotal = 0;
        var staticInteriorHoleTotal = 0;
        var terrainInteriorHoleTotal = 0;

        for (var r = 0; r < rows; r++)
        {
            for (var c = 0; c < cols; c++)
            {
                if (!insideMask[r, c])
                    continue;
                if (interiorMask[r, c])
                    interiorTotal++;

                var candidates = cellHits[r, c];
                if (candidates is not null)
                {
                    SurfaceHit? best = null;
                    var bestDist = float.PositiveInfinity;
                    SurfaceHit? bestStatic = null;
                    var bestStaticDist = float.PositiveInfinity;
                    SurfaceHit? bestTerrain = null;
                    var bestTerrainDist = float.PositiveInfinity;
                    foreach (var h in candidates)
                    {
                        var d = MathF.Abs(h.Y - refY);
                        if (d <= bandHalf && d < bestDist)
                        {
                            bestDist = d;
                            best = h;
                        }
                        if (!h.IsDynamicSgb && d <= bandHalf && d < bestStaticDist)
                        {
                            bestStaticDist = d;
                            bestStatic = h;
                        }
                        if (!h.IsDynamicSgb && IsTerrainBaseSource(world.GetSourceName(h.SourceId)) && d <= bandHalf && d < bestTerrainDist)
                        {
                            bestTerrainDist = d;
                            bestTerrain = h;
                        }
                    }

                    if (bestStatic.HasValue)
                    {
                        staticOnlyWalkMask[r, c] = true;
                        staticWalkableCells++;
                    }
                    else if (interiorMask[r, c])
                    {
                        staticInteriorHoleTotal++;
                    }

                    if (bestTerrain.HasValue)
                    {
                        terrainOnlyWalkMask[r, c] = true;
                        terrainWalkableCells++;
                    }
                    else if (interiorMask[r, c])
                    {
                        terrainInteriorHoleTotal++;
                    }

                    if (best.HasValue)
                    {
                        walkMask[r, c] = true;
                        walkableCells++;
                        floorYs.Add(best.Value.Y);
                        if (best.Value.IsDynamicSgb)
                            dynamicSgbCells++;
                        continue;
                    }
                }
                else if (interiorMask[r, c])
                {
                    staticInteriorHoleTotal++;
                    terrainInteriorHoleTotal++;
                }

                if (interiorMask[r, c])
                    interiorHoleTotal++;
            }
        }

        if (walkableCells < MinWalkableCells || (float)walkableCells / totalSamples < MinWalkableRatio)
        {
            return new ArenaTopologyFindingDto(
                item.DutyKey, item.TerritoryId, item.ContentType, item.ModuleName, item.StageIndex,
                item.Shape, item.CenterX, item.CenterZ, item.HalfWidthOrRadius, item.HalfLength,
                Severity: "Skipped",
                Flags: ["NoStaticFloorData"],
                TotalSampleCells: totalSamples, WalkableCells: walkableCells, DynamicSgbCells: dynamicSgbCells,
                MainComponentCount: 0, ErodedComponentCount: 0, MaxHoleCells: 0, HoleRatio: 0f,
                DynamicSgbRatio: 0f, ElevationSpreadY: 0f,
                HasScriptArenaDefense: hasDefense,
                UsesMapEffect: item.UsesMapEffect,
                HasMandatoryPointAnchor: item.HasMandatoryPointAnchor,
                Summary: $"Insufficient floor coverage near refY={refY:F1} ({walkableCells}/{totalSamples} cells).");
        }

        // 1. 4-邻域连通分量分析（主岛数量）
        var mainComponents = CountConnectedComponents(walkMask, rows, cols, MinMainComponentCells);

        // 2. 1 格 8-邻域腐蚀（3x3 全可行走才保留，宽度 < 3y 的窄桥会断开）
        var erodedComponents = CountConnectedComponents(Erode3x3(walkMask, rows, cols), rows, cols, MinErodedComponentCells);

        // 3. 内部空洞连通分量分析
        var holeMask = new bool[rows, cols];
        for (var r = 0; r < rows; r++)
        {
            for (var c = 0; c < cols; c++)
                holeMask[r, c] = interiorMask[r, c] && !walkMask[r, c];
        }
        var maxHoleCells = LargestConnectedComponent(holeMask, rows, cols);
        var holeRatio = interiorTotal > 0 ? (float)interiorHoleTotal / interiorTotal : 0f;

        // 4. 动态 SGB 占比与高程跨度
        var dynRatio = walkableCells > 0 ? (float)dynamicSgbCells / walkableCells : 0f;
        var hasDynamicSgbFloor = dynamicSgbCells >= MinDynamicSgbCells && dynRatio >= MinDynamicSgbRatio;

        // 若存在动态盖板且下方仍有有效静态地板，额外分析去动态盖板后的静态底层拓扑（检出平时被盖板掩盖的独木桥/大坑）
        if (hasDynamicSgbFloor && staticWalkableCells >= MinWalkableCells)
        {
            var staticMain = CountConnectedComponents(staticOnlyWalkMask, rows, cols, MinMainComponentCells);
            if (staticMain > mainComponents)
                mainComponents = staticMain;

            var staticEroded = CountConnectedComponents(Erode3x3(staticOnlyWalkMask, rows, cols), rows, cols, MinErodedComponentCells);
            if (staticEroded > erodedComponents)
                erodedComponents = staticEroded;

            var staticHoleMask = new bool[rows, cols];
            for (var r = 0; r < rows; r++)
            {
                for (var c = 0; c < cols; c++)
                    staticHoleMask[r, c] = interiorMask[r, c] && !staticOnlyWalkMask[r, c];
            }
            var staticMaxHole = LargestConnectedComponent(staticHoleMask, rows, cols);
            var staticHoleRatio = interiorTotal > 0 ? (float)staticInteriorHoleTotal / interiorTotal : 0f;
            if (staticMaxHole > maxHoleCells)
                maxHoleCells = staticMaxHole;
            if (staticHoleRatio > holeRatio)
                holeRatio = staticHoleRatio;
        }

        // 5. 纯地形底盘 (tr*.pcb / bgplate/*.pcb) vs bgparts 盖板差分检测
        // 精准检出“底层地形有窄桥/孤岛/大坑，但被同高度非 Controllable bgparts 盖板填平”（如多恩美格老三独木桥）
        var bgPartCoverOverVoid = false;
        var terrainMultiIsland = false;
        var terrainNarrowBridge = false;
        var terrainVoidHole = false;
        var terrainRatio = totalSamples > 0 ? (float)terrainWalkableCells / totalSamples : 0f;

        if (terrainWalkableCells >= 25 && terrainRatio >= 0.25f && terrainRatio <= 0.90f)
        {
            var terrainMain = CountConnectedComponents(terrainOnlyWalkMask, rows, cols, MinMainComponentCells);
            var terrainEroded = CountConnectedComponents(Erode3x3(terrainOnlyWalkMask, rows, cols), rows, cols, MinErodedComponentCells);
            var terrainHoleMask = new bool[rows, cols];
            for (var r = 0; r < rows; r++)
            {
                for (var c = 0; c < cols; c++)
                    terrainHoleMask[r, c] = interiorMask[r, c] && !terrainOnlyWalkMask[r, c];
            }
            var terrainMaxHole = LargestConnectedComponent(terrainHoleMask, rows, cols);
            var terrainHoleRatio = interiorTotal > 0 ? (float)terrainInteriorHoleTotal / interiorTotal : 0f;

            if (terrainEroded >= 2)
            {
                terrainNarrowBridge = true;
                bgPartCoverOverVoid = true;
                if (terrainEroded > erodedComponents)
                    erodedComponents = terrainEroded;
            }
            if (terrainMain >= 2)
            {
                terrainMultiIsland = true;
                bgPartCoverOverVoid = true;
                if (terrainMain > mainComponents)
                    mainComponents = terrainMain;
            }
            if (terrainMaxHole >= 36 && terrainHoleRatio >= 0.15f)
            {
                terrainVoidHole = true;
                bgPartCoverOverVoid = true;
                if (terrainMaxHole > maxHoleCells)
                    maxHoleCells = terrainMaxHole;
                if (terrainHoleRatio > holeRatio)
                    holeRatio = terrainHoleRatio;
            }
        }

        floorYs.Sort();
        var p05 = Percentile(floorYs, 0.05f);
        var p95 = Percentile(floorYs, 0.95f);
        var elevSpread = p95 - p05;

        var flags = new List<string>();
        if (mainComponents >= 2 || terrainMultiIsland)
            flags.Add("ArenaMultiIsland");
        if (erodedComponents >= 2 || terrainNarrowBridge)
            flags.Add("ArenaNarrowBridgeOrSplit");
        if ((maxHoleCells >= MinHoleCells && holeRatio >= MinHoleRatio) || terrainVoidHole)
            flags.Add("ArenaVoidHole");
        if (hasDynamicSgbFloor)
            flags.Add("ArenaDynamicSgbFloor");
        if (bgPartCoverOverVoid)
            flags.Add("ArenaBgPartCoverOverVoid");
        if (elevSpread >= MultiElevationSpreadThreshold)
            flags.Add("ArenaMultiElevation");

        var hasGeometrySplitRisk = flags.Contains("ArenaMultiIsland")
            || flags.Contains("ArenaNarrowBridgeOrSplit");
        var hasVoidRisk = flags.Contains("ArenaVoidHole") && !bgPartCoverOverVoid;
        var hasCoverOverVoidRisk = bgPartCoverOverVoid && !hasDefense && !item.UsesMapEffect;
        var hasDynamicRisk = flags.Contains("ArenaDynamicSgbFloor");
        var hasElevRisk = flags.Contains("ArenaMultiElevation");

        string severity;
        if (flags.Count == 0)
            severity = "Ok";
        else if ((hasGeometrySplitRisk || hasVoidRisk) && !hasDefense)
            severity = "HighRisk";
        else if (hasCoverOverVoidRisk)
            severity = "HighRisk";
        else if (hasDynamicRisk && !item.HasSetArenaModifier && !item.UsesMapEffect)
            severity = "HighRisk";
        else if (hasElevRisk && !item.HasSetArenaModifier && !item.UsesPlatformIsland)
            severity = "MediumRisk";
        else
            severity = "CoveredByScript";

        var terrainNote = bgPartCoverOverVoid
            ? $", terrainWalk={terrainWalkableCells}/{totalSamples} ({terrainRatio:P1})"
            : string.Empty;
        var summary = flags.Count == 0
            ? $"Flat/continuous floor ({walkableCells}/{totalSamples} walkable, spread={elevSpread:F1}y)."
            : $"Flags=[{string.Join(", ", flags)}] main={mainComponents}, eroded={erodedComponents}, maxHole={maxHoleCells} ({holeRatio:P1}), dynSgb={dynamicSgbCells} ({dynRatio:P1}), spread={elevSpread:F1}y{terrainNote}, scriptDefense={hasDefense}, mapEffect={item.UsesMapEffect}.";

        _ = cos;
        _ = sin;

        return new ArenaTopologyFindingDto(
            item.DutyKey, item.TerritoryId, item.ContentType, item.ModuleName, item.StageIndex,
            item.Shape, item.CenterX, item.CenterZ, item.HalfWidthOrRadius, item.HalfLength,
            Severity: severity,
            Flags: flags,
            TotalSampleCells: totalSamples,
            WalkableCells: walkableCells,
            DynamicSgbCells: dynamicSgbCells,
            MainComponentCount: mainComponents,
            ErodedComponentCount: erodedComponents,
            MaxHoleCells: maxHoleCells,
            HoleRatio: MathF.Round(holeRatio, 4),
            DynamicSgbRatio: MathF.Round(dynRatio, 4),
            ElevationSpreadY: MathF.Round(elevSpread, 2),
            HasScriptArenaDefense: hasDefense,
            UsesMapEffect: item.UsesMapEffect,
            HasMandatoryPointAnchor: item.HasMandatoryPointAnchor,
            Summary: summary);
    }

    private static bool[,] Erode3x3(bool[,] mask, int rows, int cols)
    {
        var eroded = new bool[rows, cols];
        for (var r = 1; r < rows - 1; r++)
        {
            for (var c = 1; c < cols - 1; c++)
            {
                if (!mask[r, c])
                    continue;
                var allWalk = true;
                for (var dr = -1; dr <= 1 && allWalk; dr++)
                {
                    for (var dc = -1; dc <= 1; dc++)
                    {
                        if (!mask[r + dr, c + dc])
                        {
                            allWalk = false;
                            break;
                        }
                    }
                }
                eroded[r, c] = allWalk;
            }
        }
        return eroded;
    }

    private static bool IsTerrainBaseSource(string? sourceName)
    {
        if (string.IsNullOrEmpty(sourceName))
            return false;
        if (sourceName.StartsWith("bgplate/", StringComparison.OrdinalIgnoreCase))
            return true;
        return sourceName.Length == 10
            && sourceName.StartsWith("tr", StringComparison.OrdinalIgnoreCase)
            && sourceName.EndsWith(".pcb", StringComparison.OrdinalIgnoreCase)
            && char.IsAsciiDigit(sourceName[2])
            && char.IsAsciiDigit(sourceName[3])
            && char.IsAsciiDigit(sourceName[4])
            && char.IsAsciiDigit(sourceName[5]);
    }

    private static float FindDominantElevation(List<float> ys)
    {
        if (ys.Count == 0)
            return 0f;
        var buckets = new Dictionary<int, int>();
        foreach (var y in ys)
        {
            var b = (int)MathF.Floor(y / 2.0f);
            buckets[b] = buckets.GetValueOrDefault(b) + 1;
        }
        var bestBucket = buckets.OrderByDescending(static kv => kv.Value).First().Key;
        return (bestBucket + 0.5f) * 2.0f;
    }

    private static int CountConnectedComponents(bool[,] mask, int rows, int cols, int minSize)
    {
        var visited = new bool[rows, cols];
        var queue = new Queue<(int R, int C)>();
        var count = 0;

        for (var r = 0; r < rows; r++)
        {
            for (var c = 0; c < cols; c++)
            {
                if (!mask[r, c] || visited[r, c])
                    continue;
                var size = FloodFill(mask, visited, queue, rows, cols, r, c);
                if (size >= minSize)
                    count++;
            }
        }
        return count;
    }

    private static int LargestConnectedComponent(bool[,] mask, int rows, int cols)
    {
        var visited = new bool[rows, cols];
        var queue = new Queue<(int R, int C)>();
        var max = 0;

        for (var r = 0; r < rows; r++)
        {
            for (var c = 0; c < cols; c++)
            {
                if (!mask[r, c] || visited[r, c])
                    continue;
                var size = FloodFill(mask, visited, queue, rows, cols, r, c);
                if (size > max)
                    max = size;
            }
        }
        return max;
    }

    private static int FloodFill(bool[,] mask, bool[,] visited, Queue<(int R, int C)> queue, int rows, int cols, int sr, int sc)
    {
        visited[sr, sc] = true;
        queue.Enqueue((sr, sc));
        var size = 0;

        while (queue.Count > 0)
        {
            var (r, c) = queue.Dequeue();
            size++;
            if (r > 0 && mask[r - 1, c] && !visited[r - 1, c]) { visited[r - 1, c] = true; queue.Enqueue((r - 1, c)); }
            if (r + 1 < rows && mask[r + 1, c] && !visited[r + 1, c]) { visited[r + 1, c] = true; queue.Enqueue((r + 1, c)); }
            if (c > 0 && mask[r, c - 1] && !visited[r, c - 1]) { visited[r, c - 1] = true; queue.Enqueue((r, c - 1)); }
            if (c + 1 < cols && mask[r, c + 1] && !visited[r, c + 1]) { visited[r, c + 1] = true; queue.Enqueue((r, c + 1)); }
        }
        return size;
    }

    private static float Percentile(List<float> sorted, float p)
    {
        if (sorted.Count == 0)
            return 0f;
        var idx = Math.Clamp((int)MathF.Floor((sorted.Count - 1) * p), 0, sorted.Count - 1);
        return sorted[idx];
    }

    private static int SeverityOrder(string severity) => severity switch
    {
        "HighRisk" => 0,
        "MediumRisk" => 1,
        "CoveredByScript" => 2,
        "Ok" => 3,
        _ => 4
    };

    private static string BuildMarkdownReport(ArenaTopologyReportDto r)
    {
        var sb = new StringBuilder(8192);
        sb.AppendLine("# Boss 场地静态碰撞拓扑体检报告 (`audit-arenas`)");
        sb.AppendLine();
        sb.AppendLine($"- 生成时间（UTC）：`{r.GeneratedAtUtc}`");
        sb.AppendLine($"- 游戏目录：`{r.GameDir}`");
        sb.AppendLine($"- 耗时：`{r.ElapsedSeconds:F2}s`");
        sb.AppendLine($"- 目录总数：`{r.TotalArenasInCatalog}`，已审计：**`{r.AuditedArenas}`**，跳过（无静态地板/非圆方）：`{r.SkippedUnsupportedOrNoData}`");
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
        sb.AppendLine("## 拓扑特征统计");
        sb.AppendLine();
        sb.AppendLine("| 特征 | 数量 |");
        sb.AppendLine("|---|---:|");
        foreach (var kv in r.CountsByFlag)
            sb.AppendLine($"| `{kv.Key}` | {kv.Value} |");

        sb.AppendLine();
        sb.AppendLine("## HighRisk 明细");
        sb.AppendLine();
        var high = r.Findings.Where(static f => f.Severity == "HighRisk").ToList();
        if (high.Count == 0)
        {
            sb.AppendLine("无。");
        }
        else
        {
            sb.AppendLine("| 副本 | Territory | 模块 | 形状 | 特征 | 说明 |");
            sb.AppendLine("|---|---:|---|---|---|---|");
            foreach (var f in high)
                sb.AppendLine($"| `{f.DutyKey}` | {f.TerritoryId} | `{f.ModuleName}` (S{f.StageIndex}) | {f.Shape} | `{string.Join(",", f.Flags)}` | {f.Summary} |");
        }

        sb.AppendLine();
        sb.AppendLine("## MediumRisk 明细");
        sb.AppendLine();
        var med = r.Findings.Where(static f => f.Severity == "MediumRisk").ToList();
        if (med.Count == 0)
        {
            sb.AppendLine("无。");
        }
        else
        {
            sb.AppendLine("| 副本 | Territory | 模块 | 形状 | 特征 | 说明 |");
            sb.AppendLine("|---|---:|---|---|---|---|");
            foreach (var f in med)
                sb.AppendLine($"| `{f.DutyKey}` | {f.TerritoryId} | `{f.ModuleName}` (S{f.StageIndex}) | {f.Shape} | `{string.Join(",", f.Flags)}` | {f.Summary} |");
        }

        return sb.ToString();
    }
}
