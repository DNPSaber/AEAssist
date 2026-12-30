using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Lumina;

namespace AEAssist4.DutyDataGen.Lumina;

/// <summary>单个异常路点审计记录。</summary>
internal sealed record FlowAnomalyDto(
    string DutyKey,
    uint TerritoryId,
    string NodeId,
    string NodeKind,
    string? InteractableKind,
    string FieldPath,
    string PrimaryAnomaly,
    List<string> AllAnomalies,
    Vec3Dto Original,
    float? FloorY,
    float? DeltaY,
    float? FloorNormalY,
    string? FloorMaterialHex,
    bool FloorIsWater,
    bool FloorIsDynamicSgb,
    string? FloorSource,
    float MinWallDistYalms,
    float MinCeilingClearanceYalms,
    bool InsideStaticPushOutBox,
    string? HitBoxName,
    string? NearestWallSource,
    Vec3Dto? CandidateFix,
    string ConfidenceTier,
    bool BypassNavmesh,
    bool HasDirectMoveDuration,
    bool AllowZeroElevation,
    string Reason);

/// <summary>基准回归自检项结果。</summary>
internal sealed record BenchmarkCheckDto(
    string Name,
    string DutyKey,
    string TargetDescription,
    bool Passed,
    string Summary);

/// <summary>单个副本的审计摘要。</summary>
internal sealed record DutyAuditSummaryDto(
    string DutyKey,
    uint TerritoryId,
    bool AllowZeroElevation,
    int NodeCount,
    int WaypointCount,
    int ExpectedDestinationCount,
    int AuditedPointCount,
    int AnomalyCount,
    int HighConfidenceVerticalCount,
    int HighConfidenceSmallHorizontalCount,
    int NeedsManualReviewCount,
    int SegmentDiscontinuityCount,
    int BossArenaInsetAnomalyCount,
    int RecoveryAnomalyCount,
    float? MedianAbsDeltaY,
    float? P95AbsDeltaY,
    float? MaxAbsDeltaY,
    int AppliedFixCount,
    CollisionLoadSummary Collision,
    Dictionary<string, int> AnomaliesByCategory);

/// <summary>全量贴地审计报告文档。</summary>
internal sealed record FlowGroundingAuditReportDto(
    int SchemaVersion,
    string GeneratedAtUtc,
    string GameDir,
    string DataDir,
    bool FixApplied,
    bool DryRun,
    string? ApplyTier,
    double ElapsedSeconds,
    int TotalDutiesAudited,
    int DutiesWithAnomalies,
    int TotalNodePositionsAudited,
    int TotalAllPointsAudited,
    float MedianAbsDeltaYAllNodes,
    float P90AbsDeltaYAllNodes,
    float P95AbsDeltaYAllNodes,
    int TotalAnomalies,
    int TotalAppliedFixes,
    Dictionary<string, int> AnomaliesByCategory,
    Dictionary<string, int> AnomaliesByTier,
    List<BenchmarkCheckDto> Benchmarks,
    List<DutyAuditSummaryDto> Duties,
    List<FlowAnomalyDto> Anomalies);

/// <summary>
/// 离线 DutyFlow 路点贴地审计与修复命令（audit-flows）。
/// 支持单/全副本扫描、回归基准自检（#338/#336 与全量 |ΔY| 中位数）及按置信度层级安全原地修复。
/// </summary>
internal static class FlowGroundingAuditor
{
    public const float BossArenaEntryInsetYalms = 2.5f;
    public const float BossArenaStagingInsetYalms = 4.0f;
    public const float DefaultRoleEngageDistanceYalms = 24.0f;
    public const float RecoveryShortcutSearchRadiusYalms = 25.0f;
    public const float EntranceShortcutRecoverySearchRadiusYalms = 55.0f;
    public const float EntranceShortcutRecoveryMaxHeightDeltaYalms = 15.0f;
    public const float RecoveryShortcutInteractDistYalms = 3.5f;
    public const float DeathSameSectionMaxDistanceYalms = 60.0f;
    public const float CrossFloorDeltaYalms = 15.0f;
    public const float MaxArrivalHeightDeltaYalms = 5.0f;
    public const float LiftDestinationHeightToleranceYalms = 1.2f;
    public const float MaxAdjacentJumpYalms = 120.0f;
    private const uint DungeonEntranceShortcutDataId = 2000700u;
    private const float BossStagingMaxElevationDriftYalms = 3.5f;
    private const float MedianAbsDeltaYGate = 0.15f;
    private const float ArenaContainmentEpsilon = 0.05f;
    private const string Issue338Commit = "2c23eff45";
    private const string Issue336Commit = "14d6d5a0f";

    private static readonly JsonSerializerOptions ReportJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private static readonly JsonSerializerOptions FlowWriteOptions = new()
    {
        WriteIndented = true,
        NewLine = "\n",
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>执行 <c>audit-flows</c> CLI 子命令。</summary>
    public static int Run(Dictionary<string, string> opts, HashSet<string> flags)
    {
        var gameDir = Program.RequireOption(opts, "game");
        var dataDir = Program.RequireOption(opts, "data");
        opts.TryGetValue("out", out var outBasePath);
        opts.TryGetValue("duty", out var dutyFilterRaw);
        opts.TryGetValue("apply-tier", out var applyTierRaw);

        var fixMode = flags.Contains("fix");
        var dryRun = flags.Contains("dry-run") || !fixMode;
        var allowedTiers = ParseApplyTiers(applyTierRaw, fixMode);
        var applyTierSummary = allowedTiers.Count == 0 ? null : string.Join(",", allowedTiers.OrderBy(static t => t).Select(static t => t.ToString()));

        var packRoot = Program.ResolvePackRoot(dataDir);
        var dutiesDir = Path.Combine(packRoot, "duties");
        if (!Directory.Exists(dutiesDir))
            throw new DirectoryNotFoundException($"Duties directory not found: {dutiesDir}");

        var dutyFilters = ParseDutyFilters(dutyFilterRaw);
        var flowFiles = Directory.EnumerateFiles(dutiesDir, "flow.json", SearchOption.AllDirectories)
            .OrderBy(static p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var targets = new List<(string DutyKey, string FlowPath, uint TerritoryId, JsonObject Root)>();
        foreach (var path in flowFiles)
        {
            var dutyKey = Path.GetFileName(Path.GetDirectoryName(path)!) ?? string.Empty;
            var root = JsonNode.Parse(File.ReadAllText(path))?.AsObject();
            if (root is null)
                continue;
            var tid = root["territoryId"]?.GetValue<uint>() ?? 0u;
            if (dutyFilters.Count > 0
                && !dutyFilters.Contains(dutyKey)
                && !dutyFilters.Contains(tid.ToString(CultureInfo.InvariantCulture)))
                continue;
            targets.Add((dutyKey, path, tid, root));
        }

        if (targets.Count == 0)
            throw new ArgumentException("No matching flow.json files found to audit.");

        var sw = Stopwatch.StartNew();
        var dutiesSummaries = new List<DutyAuditSummaryDto>(targets.Count);
        var allAnomalies = new List<FlowAnomalyDto>();
        var allNodeAbsDeltaYs = new List<float>(2048);
        var totalAppliedFixes = 0;
        var loadedWorlds = new Dictionary<uint, LoadedCollisionWorld>();
        var benchmarks = new List<BenchmarkCheckDto>();

        using (var gameData = Program.OpenGameData(gameDir))
        {
            var loader = new SqpackCollisionLoader(gameData);

            foreach (var (dutyKey, flowPath, tid, root) in targets)
            {
                if (!loadedWorlds.TryGetValue(tid, out var loaded))
                {
                    loaded = loader.LoadTerritory(tid);
                    loadedWorlds[tid] = loaded;
                }

                var (summary, anomalies, nodeAbsDys, modified) = AuditSingleFlow(
                    dutyKey,
                    tid,
                    root,
                    loaded,
                    applyFixes: fixMode && !dryRun,
                    allowedApplyTiers: allowedTiers);

                if (modified && fixMode && !dryRun)
                {
                    var text = root.ToJsonString(FlowWriteOptions) + "\n";
                    FlowJsonOptions.WriteTextAtomic(flowPath, text);
                }

                dutiesSummaries.Add(summary);
                allAnomalies.AddRange(anomalies);
                allNodeAbsDeltaYs.AddRange(nodeAbsDys);
                totalAppliedFixes += summary.AppliedFixCount;

                Console.WriteLine(
                    $"[audit-flows] {dutyKey,-34} T={tid,-4} tris={loaded.Summary.TriangleCount,7} " +
                    $"pts={summary.AuditedPointCount,3} anom={summary.AnomalyCount,2} " +
                    $"med|dY|={(summary.MedianAbsDeltaY.HasValue ? summary.MedianAbsDeltaY.Value.ToString("F3", CultureInfo.InvariantCulture) : "n/a"),5}" +
                    (summary.AppliedFixCount > 0 ? $" fixed={summary.AppliedFixCount}" : string.Empty));
            }

            // Always run #338 / #336 regression self-tests when auditing full set (or explicitly matching duties).
            var runBenchmarks = dutyFilters.Count == 0
                || dutyFilters.Contains("d03qitana_ravel")
                || dutyFilters.Contains("d04malikahs_well");
            if (runBenchmarks)
            {
                var repoRoot = FindGitRepoRoot(packRoot);
                if (repoRoot is not null)
                    RunMandatoryBenchmarks(repoRoot, loader, loadedWorlds, targets, benchmarks);
            }
        }

        sw.Stop();

        var medianAll = ComputePercentile(allNodeAbsDeltaYs, 0.50f);
        var p90All = ComputePercentile(allNodeAbsDeltaYs, 0.90f);
        var p95All = ComputePercentile(allNodeAbsDeltaYs, 0.95f);

        if (dutyFilters.Count == 0)
        {
            benchmarks.Add(new BenchmarkCheckDto(
                Name: "MedianAbsDeltaYGate",
                DutyKey: "ALL_76",
                TargetDescription: $"Median |deltaY| across all node positions <= {MedianAbsDeltaYGate:F2}y",
                Passed: medianAll <= MedianAbsDeltaYGate,
                Summary: $"Median |deltaY| = {medianAll:F4}y (P90={p90All:F3}y, P95={p95All:F3}y, N={allNodeAbsDeltaYs.Count})."));
        }

        var byCategory = allAnomalies
            .GroupBy(static a => a.PrimaryAnomaly, StringComparer.Ordinal)
            .OrderByDescending(static g => g.Count())
            .ToDictionary(static g => g.Key, static g => g.Count(), StringComparer.Ordinal);

        var byTier = allAnomalies
            .GroupBy(static a => a.ConfidenceTier, StringComparer.Ordinal)
            .OrderByDescending(static g => g.Count())
            .ToDictionary(static g => g.Key, static g => g.Count(), StringComparer.Ordinal);

        var report = new FlowGroundingAuditReportDto(
            SchemaVersion: 1,
            GeneratedAtUtc: DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture),
            GameDir: Path.GetFullPath(gameDir),
            DataDir: packRoot,
            FixApplied: fixMode && !dryRun,
            DryRun: dryRun,
            ApplyTier: applyTierSummary,
            ElapsedSeconds: Math.Round(sw.Elapsed.TotalSeconds, 2),
            TotalDutiesAudited: dutiesSummaries.Count,
            DutiesWithAnomalies: dutiesSummaries.Count(static d => d.AnomalyCount > 0),
            TotalNodePositionsAudited: dutiesSummaries.Sum(static d => d.NodeCount),
            TotalAllPointsAudited: dutiesSummaries.Sum(static d => d.AuditedPointCount),
            MedianAbsDeltaYAllNodes: MathF.Round(medianAll, 4),
            P90AbsDeltaYAllNodes: MathF.Round(p90All, 4),
            P95AbsDeltaYAllNodes: MathF.Round(p95All, 4),
            TotalAnomalies: allAnomalies.Count,
            TotalAppliedFixes: totalAppliedFixes,
            AnomaliesByCategory: byCategory,
            AnomaliesByTier: byTier,
            Benchmarks: benchmarks,
            Duties: dutiesSummaries,
            Anomalies: allAnomalies);

        if (!string.IsNullOrWhiteSpace(outBasePath))
        {
            var jsonPath = outBasePath.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                ? outBasePath
                : outBasePath + ".json";
            var mdPath = outBasePath.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                ? Path.ChangeExtension(outBasePath, ".md")
                : outBasePath + ".md";

            FlowJsonOptions.WriteTextAtomic(jsonPath, JsonSerializer.Serialize(report, ReportJsonOptions) + "\n");
            FlowJsonOptions.WriteTextAtomic(mdPath, BuildMarkdownReport(report));
            Console.WriteLine($"[audit-flows] Wrote report -> {Path.GetFullPath(jsonPath)} & {Path.GetFullPath(mdPath)}");
        }

        Console.WriteLine(
            $"[audit-flows] DONE in {report.ElapsedSeconds:F2}s | duties={report.TotalDutiesAudited} " +
            $"withAnom={report.DutiesWithAnomalies} | nodes={report.TotalNodePositionsAudited} " +
            $"pts={report.TotalAllPointsAudited} | median|dY|={report.MedianAbsDeltaYAllNodes:F4}y | " +
            $"anomalies={report.TotalAnomalies} | applied={report.TotalAppliedFixes}");

        foreach (var b in benchmarks)
            Console.WriteLine($"[benchmark] {(b.Passed ? "PASS" : "FAIL")} {b.Name}: {b.Summary}");

        return benchmarks.All(static b => b.Passed) ? 0 : 3;
    }

    /// <summary>对单份 <c>flow.json</c> 文档与离线碰撞世界执行全量路点贴地、Boss 候战内缩与团灭恢复可达性审计（零 Lumina 依赖入口）。</summary>
    internal static (DutyAuditSummaryDto Summary, List<FlowAnomalyDto> Anomalies, List<float> NodeAbsDys, bool Modified) AuditSingleFlow(
        string dutyKey,
        uint territoryId,
        JsonObject root,
        SpatialCollisionWorld world,
        TerritoryRecoveryMarkers? recoveryMarkers = null,
        CollisionLoadSummary? collisionSummary = null,
        bool applyFixes = false,
        HashSet<FixConfidenceTier>? allowedApplyTiers = null)
    {
        var summaryMeta = collisionSummary ?? new CollisionLoadSummary(
            TerritoryId: territoryId,
            BgPath: string.Empty,
            LevelDir: string.Empty,
            ZoneDir: string.Empty,
            HasListPcb: false,
            HasTerrainTera: false,
            UsedTrilistFallback: false,
            TerrainTileCount: 0,
            TerrainPlateCount: 0,
            LoadedLgbCount: 0,
            ScannedSgbCount: 0,
            BgReplaceInstanceCount: 0,
            BgBoxOnlyInstanceCount: 0,
            UniqueAssetPcbCount: 0,
            PushOutBoxCount: world.PushOutBoxCount,
            ActiveStaticPushOutBoxCount: world.PushOutBoxes.Count(static b => b.PushPlayerOut && b.Enabled && !b.IsControllableSgb),
            TriangleCount: world.TriangleCount,
            WaterTriangleCount: 0,
            DynamicSgbTriangleCount: 0,
            BadOffsets: 0,
            Warnings: []);
        var loaded = new LoadedCollisionWorld(world, summaryMeta, recoveryMarkers);
        return AuditSingleFlow(dutyKey, territoryId, root, loaded, applyFixes, allowedApplyTiers ?? []);
    }

    internal static (DutyAuditSummaryDto Summary, List<FlowAnomalyDto> Anomalies, List<float> NodeAbsDys, bool Modified) AuditSingleFlow(
        string dutyKey,
        uint territoryId,
        JsonObject root,
        LoadedCollisionWorld loaded,
        bool applyFixes,
        HashSet<FixConfidenceTier> allowedApplyTiers)
    {
        var world = loaded.World;
        var allowZeroElevation = root["allowZeroElevation"]?.GetValue<bool>() ?? false;
        var nodesArr = root["nodes"]?.AsArray() ?? [];

        var anomalies = new List<FlowAnomalyDto>();
        var nodeAbsDys = new List<float>(nodesArr.Count);
        var waypointCount = 0;
        var expectedDestCount = 0;
        var auditedPointCount = 0;
        var appliedFixes = 0;
        var modified = false;

        // Pre-parse node positions for neighbor Y continuity checks.
        var nodePositions = new Vector3?[nodesArr.Count];
        for (var i = 0; i < nodesArr.Count; i++)
        {
            if (nodesArr[i] is JsonObject obj && TryReadVec3(obj["position"], out var pos))
                nodePositions[i] = pos;
        }

        for (var i = 0; i < nodesArr.Count; i++)
        {
            if (nodesArr[i] is not JsonObject nodeObj)
                continue;

            var nodeId = nodeObj["id"]?.GetValue<string>() ?? $"#{i}";
            var kind = nodeObj["kind"]?.GetValue<string>() ?? "PullAnchor";
            var interactKind = nodeObj["interactableKind"]?.GetValue<string>();
            var bypassNavmesh = nodeObj["bypassNavmesh"]?.GetValue<bool>() ?? false;
            var directMoveDur = nodeObj["directMoveDurationSec"]?.GetValue<float>() ?? 0f;
            var hasDirectMove = directMoveDur > 0f;
            var nextNodeId = nodeObj["nextNodeId"]?.GetValue<string>();

            var neighborY = GetNeighborY(nodePositions, i);
            float? nextNeighborY = i + 1 < nodePositions.Length ? nodePositions[i + 1]?.Y : null;
            var isElevatedInteract = kind == "Interactable" && interactKind is "Lever" or "Generic" or "Door" or "Npc" or "Chest";
            var isLiftOrPortal = kind == "Interactable" && interactKind is "Lift" or "Portal";
            var isBoss = kind == "BossArena";
            var isWarpOrDrop = kind is "Shortcut" or "Transition" || isLiftOrPortal || (bypassNavmesh && hasDirectMove);

            Func<Vector3, bool>? arenaContains = isBoss ? BuildArenaContainsFunc(nodeObj["arenaBounds"] as JsonObject) : null;

            // 1. Audit node.position
            if (nodeObj["position"] is JsonObject posObj && TryReadVec3(posObj, out var pos))
            {
                auditedPointCount++;
                var allowHoriz = !isBoss && !isElevatedInteract && !isWarpOrDrop;
                var res = world.AuditPoint(
                    pos,
                    neighborY: neighborY,
                    isElevatedInteractable: isElevatedInteract,
                    allowSmallHorizontalFix: allowHoriz,
                    isBossArenaPosition: isBoss,
                    arenaContains: arenaContains,
                    nextNeighborY: nextNeighborY);

                if (res.DeltaY.HasValue)
                    nodeAbsDys.Add(MathF.Abs(res.DeltaY.Value));

                if (res.PrimaryAnomaly != GroundingAnomalyKind.Ok)
                {
                    if (isWarpOrDrop && res.ConfidenceTier is FixConfidenceTier.HighConfidenceVertical or FixConfidenceTier.HighConfidenceSmallHorizontal)
                        res = res with { ConfidenceTier = FixConfidenceTier.NeedsManualReview, Reason = res.Reason + " (Warp/drop/lift trigger node; manual review required.)" };
                    anomalies.Add(ToAnomalyDto(dutyKey, territoryId, nodeId, kind, interactKind, $"{nodeId}.position", res, bypassNavmesh, hasDirectMove, allowZeroElevation));
                    if (applyFixes && ShouldApply(res, allowedApplyTiers, isElevatedInteract, isWarpOrDrop))
                    {
                        WriteVec3(posObj, res.CandidateFix!.Value);
                        appliedFixes++;
                        modified = true;
                    }
                }
            }

            // 2. Audit node.waypoints[]
            Vector3? prevWp = nodePositions[i];
            if (i > 0 && nodesArr[i - 1] is JsonObject prevNodeObj)
            {
                var prevKind = prevNodeObj["kind"]?.GetValue<string>() ?? "";
                var prevInteract = prevNodeObj["interactableKind"]?.GetValue<string>();
                var prevIsWarp = prevKind is "Shortcut" or "Transition" || (prevKind == "Interactable" && prevInteract is "Portal" or "Lift");
                if (prevIsWarp && TryReadVec3(prevNodeObj["expectedDestination"], out var prevDest))
                    prevWp = prevDest;
                else if (TryReadVec3(prevNodeObj["position"], out var prevPos))
                    prevWp = prevPos;
            }

            if (nodeObj["waypoints"] is JsonArray wpsArr)
            {
                for (var w = 0; w < wpsArr.Count; w++)
                {
                    if (wpsArr[w] is not JsonObject wpObj || !TryReadVec3(wpObj, out var wp))
                        continue;

                    waypointCount++;
                    auditedPointCount++;
                    var wpNeighborY = prevWp?.Y ?? neighborY;
                    float? wpNextY = w + 1 < wpsArr.Count && TryReadVec3(wpsArr[w + 1], out var nWp) ? nWp.Y : nodePositions[i]?.Y;
                    var res = world.AuditPoint(
                        wp,
                        neighborY: wpNeighborY,
                        isElevatedInteractable: false,
                        allowSmallHorizontalFix: !hasDirectMove,
                        isBossArenaPosition: false,
                        arenaContains: null,
                        nextNeighborY: wpNextY);

                    if (res.PrimaryAnomaly != GroundingAnomalyKind.Ok)
                    {
                        if (isWarpOrDrop && res.ConfidenceTier is FixConfidenceTier.HighConfidenceVertical or FixConfidenceTier.HighConfidenceSmallHorizontal)
                            res = res with { ConfidenceTier = FixConfidenceTier.NeedsManualReview, Reason = res.Reason + " (Warp/drop/directMove waypoint; manual review required.)" };
                        anomalies.Add(ToAnomalyDto(dutyKey, territoryId, nodeId, kind, interactKind, $"{nodeId}.waypoints[{w}]", res, bypassNavmesh, hasDirectMove, allowZeroElevation));
                        if (applyFixes && ShouldApply(res, allowedApplyTiers, isElevatedInteract: false, isWarpOrDrop: isWarpOrDrop))
                        {
                            WriteVec3(wpObj, res.CandidateFix!.Value);
                            appliedFixes++;
                            modified = true;
                        }
                    }

                    // Segment continuity between consecutive waypoints on non-drop/non-warp routes.
                    if (!bypassNavmesh && !hasDirectMove && w > 0 && wpsArr[w - 1] is JsonObject prevWpObj && TryReadVec3(prevWpObj, out var pWp))
                    {
                        if (world.CheckSegmentDiscontinuity(pWp, wp, out var segReason))
                        {
                            anomalies.Add(MakeSegmentAnomaly(dutyKey, territoryId, nodeId, kind, interactKind, $"{nodeId}.waypoints[{w - 1}->{w}]", wp, bypassNavmesh, hasDirectMove, allowZeroElevation, segReason));
                        }
                    }

                    prevWp = wp;
                }
            }

            // 3. Audit node.expectedDestination
            if (nodeObj["expectedDestination"] is JsonObject destObj && TryReadVec3(destObj, out var dest))
            {
                expectedDestCount++;
                auditedPointCount++;
                var res = world.AuditPoint(
                    dest,
                    neighborY: null,
                    isElevatedInteractable: false,
                    allowSmallHorizontalFix: false,
                    isBossArenaPosition: false,
                    arenaContains: null);

                if (res.PrimaryAnomaly != GroundingAnomalyKind.Ok)
                {
                    anomalies.Add(ToAnomalyDto(dutyKey, territoryId, nodeId, kind, interactKind, $"{nodeId}.expectedDestination", res, bypassNavmesh, hasDirectMove, allowZeroElevation));
                    if (applyFixes && ShouldApply(res, allowedApplyTiers, isElevatedInteract: false, isWarpOrDrop: false))
                    {
                        WriteVec3(destObj, res.CandidateFix!.Value);
                        appliedFixes++;
                        modified = true;
                    }
                }
            }

            // 4. Segment continuity between consecutive non-warp nodes.
            if (i > 0 && nodesArr[i - 1] is JsonObject pObj)
            {
                var pNext = pObj["nextNodeId"]?.GetValue<string>();
                if (!string.IsNullOrWhiteSpace(pNext) && !string.Equals(pNext, nodeId, StringComparison.Ordinal))
                    continue;

                var pKind = pObj["kind"]?.GetValue<string>() ?? "";
                var pInteract = pObj["interactableKind"]?.GetValue<string>();
                var pBypass = pObj["bypassNavmesh"]?.GetValue<bool>() ?? false;
                var pDirect = (pObj["directMoveDurationSec"]?.GetValue<float>() ?? 0f) > 0f;
                var pIsWarp = pKind is "Shortcut" or "Transition" || (pKind == "Interactable" && pInteract is "Portal" or "Lift") || pBypass || pDirect;

                if (!pIsWarp && !isWarpOrDrop && !bypassNavmesh && !hasDirectMove
                    && nodePositions[i - 1].HasValue && nodePositions[i].HasValue)
                {
                    var from = nodePositions[i - 1]!.Value;
                    var to = nodePositions[i]!.Value;
                    // If node has waypoints, check consecutive segments along the waypoint chain.
                    if (nodeObj["waypoints"] is JsonArray { Count: > 0 } segWps)
                    {
                        if (TryReadVec3(segWps[0], out var firstWp) && world.CheckSegmentDiscontinuity(from, firstWp, out var r1))
                            anomalies.Add(MakeSegmentAnomaly(dutyKey, territoryId, nodeId, kind, interactKind, $"{pObj["id"]}->{nodeId}.waypoints[0]", firstWp, bypassNavmesh, hasDirectMove, allowZeroElevation, r1));
                        if (TryReadVec3(segWps[^1], out var lastWp) && world.CheckSegmentDiscontinuity(lastWp, to, out var r2))
                            anomalies.Add(MakeSegmentAnomaly(dutyKey, territoryId, nodeId, kind, interactKind, $"{nodeId}.waypoints[{segWps.Count - 1}]->pos", to, bypassNavmesh, hasDirectMove, allowZeroElevation, r2));
                    }
                    else if (world.CheckSegmentDiscontinuity(from, to, out var r0))
                    {
                        anomalies.Add(MakeSegmentAnomaly(dutyKey, territoryId, nodeId, kind, interactKind, $"{pObj["id"]}->{nodeId}", to, bypassNavmesh, hasDirectMove, allowZeroElevation, r0));
                    }
                }
            }

            // 4b. Transition approach cliff / missing direct-walk drop / direct-walk wall block audit (diagnostic-only).
            AuditTransitionAndDirectWalkSegments(
                dutyKey,
                territoryId,
                nodesArr,
                nodePositions,
                i,
                nodeObj,
                nodeId,
                kind,
                interactKind,
                bypassNavmesh,
                hasDirectMove,
                allowZeroElevation,
                world,
                anomalies);

            // 5. BossArena staging/entry inset grounding (2.5y entry crossover & 4.0y staging/perimeter inset; diagnostic-only, never mutates bounds).
            if (isBoss && nodePositions[i].HasValue && nodeObj["arenaBounds"] is JsonObject arenaBoundsObj)
            {
                AuditBossArenaStagingInsets(
                    dutyKey,
                    territoryId,
                    root,
                    nodesArr,
                    nodePositions,
                    i,
                    nodeId,
                    arenaBoundsObj,
                    nodePositions[i]!.Value,
                    bypassNavmesh,
                    hasDirectMove,
                    allowZeroElevation,
                    world,
                    anomalies,
                    ref auditedPointCount);
            }
        }

        // 6. Duty start / post-wipe respawn entry anchor & Shortcut/Transition recovery landing reachability audit.
        AuditWipeRespawnAndRecoveryReachability(
            dutyKey,
            territoryId,
            nodesArr,
            nodePositions,
            allowZeroElevation,
            world,
            loaded.RecoveryMarkers,
            anomalies,
            ref auditedPointCount);

        var catCounts = anomalies
            .GroupBy(static a => a.PrimaryAnomaly, StringComparer.Ordinal)
            .ToDictionary(static g => g.Key, static g => g.Count(), StringComparer.Ordinal);

        var summary = new DutyAuditSummaryDto(
            DutyKey: dutyKey,
            TerritoryId: territoryId,
            AllowZeroElevation: allowZeroElevation,
            NodeCount: nodesArr.Count,
            WaypointCount: waypointCount,
            ExpectedDestinationCount: expectedDestCount,
            AuditedPointCount: auditedPointCount,
            AnomalyCount: anomalies.Count,
            HighConfidenceVerticalCount: anomalies.Count(static a => a.ConfidenceTier == nameof(FixConfidenceTier.HighConfidenceVertical)),
            HighConfidenceSmallHorizontalCount: anomalies.Count(static a => a.ConfidenceTier == nameof(FixConfidenceTier.HighConfidenceSmallHorizontal)),
            NeedsManualReviewCount: anomalies.Count(static a => a.ConfidenceTier == nameof(FixConfidenceTier.NeedsManualReview)),
            SegmentDiscontinuityCount: anomalies.Count(static a => a.PrimaryAnomaly == nameof(GroundingAnomalyKind.SegmentDiscontinuity)),
            BossArenaInsetAnomalyCount: anomalies.Count(static a => a.PrimaryAnomaly == nameof(GroundingAnomalyKind.BossArenaInsetUngrounded)),
            RecoveryAnomalyCount: anomalies.Count(static a => a.PrimaryAnomaly is nameof(GroundingAnomalyKind.RespawnAnchorUngrounded) or nameof(GroundingAnomalyKind.RecoveryReachabilityBroken)),
            MedianAbsDeltaY: nodeAbsDys.Count > 0 ? MathF.Round(ComputePercentile(nodeAbsDys, 0.50f), 4) : null,
            P95AbsDeltaY: nodeAbsDys.Count > 0 ? MathF.Round(ComputePercentile(nodeAbsDys, 0.95f), 4) : null,
            MaxAbsDeltaY: nodeAbsDys.Count > 0 ? MathF.Round(nodeAbsDys.Max(), 4) : null,
            AppliedFixCount: appliedFixes,
            Collision: loaded.Summary,
            AnomaliesByCategory: catCounts);

        return (summary, anomalies, nodeAbsDys, modified);
    }

    private static void RunMandatoryBenchmarks(
        string repoRoot,
        SqpackCollisionLoader loader,
        Dictionary<uint, LoadedCollisionWorld> loadedWorlds,
        List<(string DutyKey, string FlowPath, uint TerritoryId, JsonObject Root)> targets,
        List<BenchmarkCheckDto> benchmarks)
    {
        // Issue #338: d03qitana_ravel pre-fix vs post-fix
        var qitanaPre = TryGitShowJson(repoRoot, $"{Issue338Commit}~1:data/packs/_official/duties/d03qitana_ravel/flow.json");
        var qitanaPost = targets.FirstOrDefault(t => string.Equals(t.DutyKey, "d03qitana_ravel", StringComparison.OrdinalIgnoreCase)).Root;
        if (qitanaPre is not null && qitanaPost is not null)
        {
            var tid = qitanaPre["territoryId"]!.GetValue<uint>();
            if (!loadedWorlds.TryGetValue(tid, out var loaded))
                loadedWorlds[tid] = loaded = loader.LoadTerritory(tid);

            var (_, preAnom, _, _) = AuditSingleFlow("d03qitana_ravel_pre", tid, qitanaPre, loaded, false, []);
            var (_, postAnom, _, _) = AuditSingleFlow("d03qitana_ravel_post", tid, qitanaPost, loaded, false, []);

            var hit13Pre = preAnom.Any(a => a.FieldPath == "lgb_wp_13.position" && a.PrimaryAnomaly is nameof(GroundingAnomalyKind.Airborne));
            var hit14aPre = preAnom.Any(a => a.FieldPath == "lgb_wp_14a.position" && (a.PrimaryAnomaly is nameof(GroundingAnomalyKind.WallClipped) or nameof(GroundingAnomalyKind.LowClearance) or nameof(GroundingAnomalyKind.OffFloor) or nameof(GroundingAnomalyKind.InsidePushOutBox)));
            var hitTrans15Pre = preAnom.Any(a => a.FieldPath == "trans_15.waypoints[0]" && a.PrimaryAnomaly is nameof(GroundingAnomalyKind.Airborne));

            var clean13Post = !postAnom.Any(a => a.FieldPath == "lgb_wp_13.position");
            var clean14aPost = !postAnom.Any(a => a.FieldPath == "lgb_wp_14a.position");
            var cleanTrans15Post = !postAnom.Any(a => a.FieldPath == "trans_15.waypoints[0]");

            var details14a = preAnom.FirstOrDefault(a => a.FieldPath == "lgb_wp_14a.position");
            benchmarks.Add(new BenchmarkCheckDto(
                Name: "Issue338_QitanaRavel_All3",
                DutyKey: "d03qitana_ravel",
                TargetDescription: "Flag lgb_wp_13 (AIRBORNE), lgb_wp_14a (WALL/CLEAR/OFF_FLOOR), trans_15.waypoints[0] (AIRBORNE) in pre-fix; clean in post-fix.",
                Passed: hit13Pre && hit14aPre && hitTrans15Pre && clean13Post && clean14aPost && cleanTrans15Post,
                Summary: $"Pre=[wp13:{hit13Pre}, wp14a:{hit14aPre}({details14a?.PrimaryAnomaly ?? "OK"}), trans15.wp0:{hitTrans15Pre}] Post=[wp13:{clean13Post}, wp14a:{clean14aPost}, trans15.wp0:{cleanTrans15Post}]"));
        }

        // Issue #336: d04malikahs_well pre-fix vs post-fix
        var malikahPre = TryGitShowJson(repoRoot, $"{Issue336Commit}~1:data/packs/_official/duties/d04malikahs_well/flow.json");
        var malikahPost = targets.FirstOrDefault(t => string.Equals(t.DutyKey, "d04malikahs_well", StringComparison.OrdinalIgnoreCase)).Root;
        if (malikahPre is not null && malikahPost is not null)
        {
            var tid = malikahPre["territoryId"]!.GetValue<uint>();
            if (!loadedWorlds.TryGetValue(tid, out var loaded))
                loadedWorlds[tid] = loaded = loader.LoadTerritory(tid);

            var (_, preAnom, _, _) = AuditSingleFlow("d04malikahs_well_pre", tid, malikahPre, loaded, false, []);
            var (_, postAnom, _, _) = AuditSingleFlow("d04malikahs_well_post", tid, malikahPost, loaded, false, []);

            var hitPre = preAnom.Any(a => a.FieldPath == "lgb_wp_1.position" && a.PrimaryAnomaly is nameof(GroundingAnomalyKind.OffFloor) or nameof(GroundingAnomalyKind.WallClipped) or nameof(GroundingAnomalyKind.InsidePushOutBox));
            var cleanPost = !postAnom.Any(a => a.FieldPath == "lgb_wp_1.position");

            benchmarks.Add(new BenchmarkCheckDto(
                Name: "Issue336_MalikahsWell_OpeningWp",
                DutyKey: "d04malikahs_well",
                TargetDescription: "Flag lgb_wp_1 (75.7,120,59.2) in pre-fix; clean in post-fix.",
                Passed: hitPre && cleanPost,
                Summary: $"Pre=[wp1:{hitPre}({preAnom.FirstOrDefault(a => a.FieldPath == "lgb_wp_1.position")?.PrimaryAnomaly ?? "OK"})] Post=[wp1:{cleanPost}]"));
        }

        // Issue #376: d03qitana_ravel waterfall transition (trans_15 / trans_24)
        var qitanaFor376 = targets.FirstOrDefault(t => string.Equals(t.DutyKey, "d03qitana_ravel", StringComparison.OrdinalIgnoreCase)).Root;
        if (qitanaFor376 is not null)
        {
            var tid = qitanaFor376["territoryId"]!.GetValue<uint>();
            if (!loadedWorlds.TryGetValue(tid, out var loaded))
                loadedWorlds[tid] = loaded = loader.LoadTerritory(tid);

            var pre376 = JsonNode.Parse(qitanaFor376.ToJsonString())!.AsObject();
            if (pre376["nodes"] is JsonArray preNodes)
            {
                foreach (var n in preNodes)
                {
                    if (n is JsonObject no && string.Equals(no["id"]?.GetValue<string>(), "trans_15", StringComparison.Ordinal))
                    {
                        no.Remove("bypassNavmesh");
                        no.Remove("directMoveDurationSec");
                        break;
                    }
                }
            }

            var (_, pre376Anom, _, _) = AuditSingleFlow("d03qitana_ravel_pre376", tid, pre376, loaded, false, []);
            var (_, post376Anom, _, _) = AuditSingleFlow("d03qitana_ravel_post376", tid, qitanaFor376, loaded, false, []);

            var hitApproachCliff = pre376Anom.Any(a => a.NodeId == "trans_15" && a.PrimaryAnomaly == nameof(GroundingAnomalyKind.TransitionApproachCliff));
            var hitDropMissing = pre376Anom.Any(a => a.NodeId == "trans_15" && a.PrimaryAnomaly == nameof(GroundingAnomalyKind.TransitionDropMissingDirectWalk));
            var cleanPost15 = !post376Anom.Any(a => a.NodeId == "trans_15" && a.PrimaryAnomaly is nameof(GroundingAnomalyKind.TransitionApproachCliff) or nameof(GroundingAnomalyKind.TransitionDropMissingDirectWalk));
            var cleanPost24 = !post376Anom.Any(a => a.NodeId == "trans_24" && a.PrimaryAnomaly is nameof(GroundingAnomalyKind.TransitionApproachCliff) or nameof(GroundingAnomalyKind.TransitionDropMissingDirectWalk));

            benchmarks.Add(new BenchmarkCheckDto(
                Name: "Issue376_QitanaRavel_WaterfallDrop",
                DutyKey: "d03qitana_ravel",
                TargetDescription: "Flag trans_15 (TransitionApproachCliff + TransitionDropMissingDirectWalk) when bypass/directMove removed; clean on current trans_15 & trans_24.",
                Passed: hitApproachCliff && hitDropMissing && cleanPost15 && cleanPost24,
                Summary: $"Pre=[approachCliff:{hitApproachCliff}, dropMissing:{hitDropMissing}] Post=[trans15Clean:{cleanPost15}, trans24Clean:{cleanPost24}]"));
        }
    }

    private static readonly string[] DropLabelKeywords = ["drop", "waterfall", "fall", "jump", "slide", "cliff"];

    private static void AuditTransitionAndDirectWalkSegments(
        string dutyKey,
        uint territoryId,
        JsonArray nodesArr,
        Vector3?[] nodePositions,
        int index,
        JsonObject nodeObj,
        string nodeId,
        string kind,
        string? interactKind,
        bool bypassNavmesh,
        bool hasDirectMove,
        bool allowZeroElevation,
        SpatialCollisionWorld world,
        List<FlowAnomalyDto> anomalies)
    {
        var dataId = nodeObj["dataId"]?.GetValue<uint>() ?? 0u;
        var isInteractWarp = kind == "Interactable" && interactKind is "Portal" or "Lift" or "Shortcut";
        var isNonInteractiveTransition = kind == "Transition" && dataId == 0u && !isInteractWarp;
        var label = nodeObj["label"]?.GetValue<string>() ?? string.Empty;

        // Build approach chain from previous node exit -> waypoints[] -> node.position
        Vector3? prevExit = null;
        string prevLabel = string.Empty;
        if (index > 0 && nodesArr[index - 1] is JsonObject prevObj)
        {
            prevLabel = prevObj["id"]?.GetValue<string>() ?? $"#{index - 1}";
            var prevIsWarp = IsWarpOrPortalLiftNode(prevObj);
            if (prevIsWarp && TryReadVec3(prevObj["expectedDestination"], out var prevDest))
                prevExit = prevDest;
            else if (nodePositions[index - 1].HasValue)
                prevExit = nodePositions[index - 1]!.Value;
        }

        // 1. Non-interactive Transition approach cliff detection (when bypassNavmesh/directMove not enabled)
        if (isNonInteractiveTransition && !bypassNavmesh && !hasDirectMove && prevExit.HasValue && nodePositions[index].HasValue)
        {
            var chain = new List<(string Label, Vector3 From, Vector3 To)>();
            var cursor = prevExit.Value;
            var cursorLabel = prevLabel;
            if (nodeObj["waypoints"] is JsonArray wpsArr)
            {
                for (var w = 0; w < wpsArr.Count; w++)
                {
                    if (!TryReadVec3(wpsArr[w], out var wp))
                        continue;
                    chain.Add(($"{cursorLabel}->{nodeId}.waypoints[{w}]", cursor, wp));
                    cursor = wp;
                    cursorLabel = $"{nodeId}.waypoints[{w}]";
                }
            }
            chain.Add(($"{cursorLabel}->{nodeId}.position", cursor, nodePositions[index]!.Value));

            foreach (var seg in chain)
            {
                var profile = world.AnalyzeSegmentProfile(seg.From, seg.To);
                var segDrop = seg.From.Y - seg.To.Y;
                if (profile.HasVoidGap || profile.MaxStepDropY > 6.0f || segDrop > CrossFloorDeltaYalms)
                {
                    anomalies.Add(MakeStructuralAnomaly(
                        dutyKey,
                        territoryId,
                        nodeId,
                        kind,
                        interactKind,
                        seg.Label,
                        GroundingAnomalyKind.TransitionApproachCliff,
                        seg.To,
                        pointResult: null,
                        bypassNavmesh,
                        hasDirectMove,
                        allowZeroElevation,
                        $"Transition approach drops steeply or crosses void gap (dropY={segDrop:F1}y, {profile.Reason}) without bypassNavmesh."));
                    break;
                }
            }
        }

        // 2. Non-interactive Transition physical drop missing bypassNavmesh / directMoveDurationSec
        if (isNonInteractiveTransition
            && nodePositions[index].HasValue
            && TryReadVec3(nodeObj["expectedDestination"], out var dest))
        {
            var pos = nodePositions[index]!.Value;
            var dropY = pos.Y - dest.Y;
            var horiz = MathF.Sqrt(Program.HorizDistSq(pos, dest));
            if (dropY >= 4.0f && horiz <= 45.0f)
            {
                var profile = world.AnalyzeSegmentProfile(pos, dest);
                var hasDropLabel = DropLabelKeywords.Any(kw => label.Contains(kw, StringComparison.OrdinalIgnoreCase));
                var hasDropEvidence = profile.HasVoidGap
                    || profile.MaxStepDropY >= 3.5f
                    || (profile.DistanceToFirstDropEdgeYalms.HasValue && profile.DistanceToFirstDropEdgeYalms.Value <= 15.0f)
                    || hasDropLabel;

                var missingDirectWalk = !bypassNavmesh || !hasDirectMove;
                var needsFix = missingDirectWalk && (dropY > CrossFloorDeltaYalms || (profile.DistanceToFirstDropEdgeYalms ?? 0f) >= 1.2f || !hasDirectMove);
                if (hasDropEvidence && needsFix)
                {
                    anomalies.Add(MakeStructuralAnomaly(
                        dutyKey,
                        territoryId,
                        nodeId,
                        kind,
                        interactKind,
                        $"{nodeId}.position->expectedDestination",
                        GroundingAnomalyKind.TransitionDropMissingDirectWalk,
                        pos,
                        pointResult: null,
                        bypassNavmesh,
                        hasDirectMove,
                        allowZeroElevation,
                        $"Physical drop transition (dropY={dropY:F1}y, horiz={horiz:F1}y, {profile.Reason}) lacks bypassNavmesh={bypassNavmesh}/directMoveDurationSec={hasDirectMove}."));
                }
            }
        }

        // 3. Explicit bypassNavmesh direct-walk segments blocked by static wall/push-out box
        if (bypassNavmesh && !isInteractWarp && kind != "Shortcut" && prevExit.HasValue && nodePositions[index].HasValue)
        {
            var cursor = prevExit.Value;
            var cursorLabel = prevLabel;
            if (nodeObj["waypoints"] is JsonArray wpsArr)
            {
                for (var w = 0; w < wpsArr.Count; w++)
                {
                    if (!TryReadVec3(wpsArr[w], out var wp))
                        continue;
                    var prof = world.AnalyzeSegmentProfile(cursor, wp);
                    if (prof.HasStaticWallBlock)
                    {
                        anomalies.Add(MakeStructuralAnomaly(
                            dutyKey,
                            territoryId,
                            nodeId,
                            kind,
                            interactKind,
                            $"{cursorLabel}->{nodeId}.waypoints[{w}]",
                            GroundingAnomalyKind.DirectWalkWallBlocked,
                            wp,
                            pointResult: null,
                            bypassNavmesh,
                            hasDirectMove,
                            allowZeroElevation,
                            $"Explicit direct-walk segment hits static wall/push-out box ({prof.WallBlockSource ?? "static"}; {prof.Reason})."));
                    }
                    cursor = wp;
                    cursorLabel = $"{nodeId}.waypoints[{w}]";
                }
            }

            var finalPos = nodePositions[index]!.Value;
            var finalProf = world.AnalyzeSegmentProfile(cursor, finalPos);
            if (finalProf.HasStaticWallBlock)
            {
                anomalies.Add(MakeStructuralAnomaly(
                    dutyKey,
                    territoryId,
                    nodeId,
                    kind,
                    interactKind,
                    $"{cursorLabel}->{nodeId}.position",
                    GroundingAnomalyKind.DirectWalkWallBlocked,
                    finalPos,
                    pointResult: null,
                    bypassNavmesh,
                    hasDirectMove,
                    allowZeroElevation,
                    $"Explicit direct-walk segment hits static wall/push-out box ({finalProf.WallBlockSource ?? "static"}; {finalProf.Reason})."));
            }
        }
    }

    private static bool ShouldApply(PointGroundingResult res, HashSet<FixConfidenceTier> allowedTiers, bool isElevatedInteract, bool isWarpOrDrop)
    {
        if (allowedTiers.Count == 0 || res.CandidateFix is null)
            return false;
        if (isElevatedInteract || isWarpOrDrop)
            return false;
        if (res.ConfidenceTier is FixConfidenceTier.NeedsManualReview or FixConfidenceTier.None)
            return false;
        return allowedTiers.Contains(res.ConfidenceTier);
    }

    private static FlowAnomalyDto ToAnomalyDto(
        string dutyKey,
        uint territoryId,
        string nodeId,
        string kind,
        string? interactKind,
        string fieldPath,
        PointGroundingResult res,
        bool bypassNavmesh,
        bool hasDirectMove,
        bool allowZeroElevation)
    {
        return new FlowAnomalyDto(
            DutyKey: dutyKey,
            TerritoryId: territoryId,
            NodeId: nodeId,
            NodeKind: kind,
            InteractableKind: interactKind,
            FieldPath: fieldPath,
            PrimaryAnomaly: res.PrimaryAnomaly.ToString(),
            AllAnomalies: res.AllAnomalies.Select(static a => a.ToString()).ToList(),
            Original: Program.ToVec(res.Original),
            FloorY: res.FloorY.HasValue ? MathF.Round(res.FloorY.Value, 3) : null,
            DeltaY: res.DeltaY.HasValue ? MathF.Round(res.DeltaY.Value, 3) : null,
            FloorNormalY: res.FloorNormalY.HasValue ? MathF.Round(res.FloorNormalY.Value, 3) : null,
            FloorMaterialHex: res.FloorMaterialFlags.HasValue ? $"0x{res.FloorMaterialFlags.Value:X4}" : null,
            FloorIsWater: res.FloorIsWater,
            FloorIsDynamicSgb: res.FloorIsDynamicSgb,
            FloorSource: res.FloorSource,
            MinWallDistYalms: res.Clearance.MinWallDistYalms >= 0f ? MathF.Round(res.Clearance.MinWallDistYalms, 3) : -1f,
            MinCeilingClearanceYalms: res.Clearance.MinCeilingClearanceYalms >= 0f ? MathF.Round(res.Clearance.MinCeilingClearanceYalms, 3) : -1f,
            InsideStaticPushOutBox: res.Clearance.InsideStaticPushOutBox,
            HitBoxName: res.Clearance.HitBoxName,
            NearestWallSource: res.Clearance.NearestWallSource,
            CandidateFix: res.CandidateFix.HasValue ? Program.ToVec(res.CandidateFix.Value) : null,
            ConfidenceTier: res.ConfidenceTier.ToString(),
            BypassNavmesh: bypassNavmesh,
            HasDirectMoveDuration: hasDirectMove,
            AllowZeroElevation: allowZeroElevation,
            Reason: res.Reason);
    }

    private static FlowAnomalyDto MakeSegmentAnomaly(
        string dutyKey,
        uint territoryId,
        string nodeId,
        string kind,
        string? interactKind,
        string fieldPath,
        Vector3 refPos,
        bool bypassNavmesh,
        bool hasDirectMove,
        bool allowZeroElevation,
        string reason)
    {
        return new FlowAnomalyDto(
            DutyKey: dutyKey,
            TerritoryId: territoryId,
            NodeId: nodeId,
            NodeKind: kind,
            InteractableKind: interactKind,
            FieldPath: fieldPath,
            PrimaryAnomaly: nameof(GroundingAnomalyKind.SegmentDiscontinuity),
            AllAnomalies: [nameof(GroundingAnomalyKind.SegmentDiscontinuity)],
            Original: Program.ToVec(refPos),
            FloorY: null,
            DeltaY: null,
            FloorNormalY: null,
            FloorMaterialHex: null,
            FloorIsWater: false,
            FloorIsDynamicSgb: false,
            FloorSource: null,
            MinWallDistYalms: -1f,
            MinCeilingClearanceYalms: -1f,
            InsideStaticPushOutBox: false,
            HitBoxName: null,
            NearestWallSource: null,
            CandidateFix: null,
            ConfidenceTier: nameof(FixConfidenceTier.NeedsManualReview),
            BypassNavmesh: bypassNavmesh,
            HasDirectMoveDuration: hasDirectMove,
            AllowZeroElevation: allowZeroElevation,
            Reason: reason);
    }

    private static FlowAnomalyDto MakeStructuralAnomaly(
        string dutyKey,
        uint territoryId,
        string nodeId,
        string kind,
        string? interactKind,
        string fieldPath,
        GroundingAnomalyKind anomalyKind,
        Vector3 probePos,
        PointGroundingResult? pointResult,
        bool bypassNavmesh,
        bool hasDirectMove,
        bool allowZeroElevation,
        string reason)
    {
        var allAnoms = new List<string>(3) { anomalyKind.ToString() };
        if (pointResult is not null && pointResult.PrimaryAnomaly != GroundingAnomalyKind.Ok)
        {
            foreach (var sub in pointResult.AllAnomalies)
            {
                var subName = sub.ToString();
                if (!allAnoms.Contains(subName, StringComparer.Ordinal))
                    allAnoms.Add(subName);
            }
        }

        return new FlowAnomalyDto(
            DutyKey: dutyKey,
            TerritoryId: territoryId,
            NodeId: nodeId,
            NodeKind: kind,
            InteractableKind: interactKind,
            FieldPath: fieldPath,
            PrimaryAnomaly: anomalyKind.ToString(),
            AllAnomalies: allAnoms,
            Original: Program.ToVec(probePos),
            FloorY: pointResult?.FloorY is { } fy ? MathF.Round(fy, 3) : null,
            DeltaY: pointResult?.DeltaY is { } dy ? MathF.Round(dy, 3) : null,
            FloorNormalY: pointResult?.FloorNormalY is { } ny ? MathF.Round(ny, 3) : null,
            FloorMaterialHex: pointResult?.FloorMaterialFlags is { } mf ? $"0x{mf:X4}" : null,
            FloorIsWater: pointResult?.FloorIsWater ?? false,
            FloorIsDynamicSgb: pointResult?.FloorIsDynamicSgb ?? false,
            FloorSource: pointResult?.FloorSource,
            MinWallDistYalms: pointResult is not null && pointResult.Clearance.MinWallDistYalms >= 0f ? MathF.Round(pointResult.Clearance.MinWallDistYalms, 3) : -1f,
            MinCeilingClearanceYalms: pointResult is not null && pointResult.Clearance.MinCeilingClearanceYalms >= 0f ? MathF.Round(pointResult.Clearance.MinCeilingClearanceYalms, 3) : -1f,
            InsideStaticPushOutBox: pointResult?.Clearance.InsideStaticPushOutBox ?? false,
            HitBoxName: pointResult?.Clearance.HitBoxName,
            NearestWallSource: pointResult?.Clearance.NearestWallSource,
            CandidateFix: null,
            ConfidenceTier: nameof(FixConfidenceTier.NeedsManualReview),
            BypassNavmesh: bypassNavmesh,
            HasDirectMoveDuration: hasDirectMove,
            AllowZeroElevation: allowZeroElevation,
            Reason: reason);
    }

    private static void AuditBossArenaStagingInsets(
        string dutyKey,
        uint territoryId,
        JsonObject root,
        JsonArray nodesArr,
        Vector3?[] nodePositions,
        int nodeIdx,
        string nodeId,
        JsonObject arenaObj,
        Vector3 engagePos,
        bool bypassNavmesh,
        bool hasDirectMove,
        bool allowZeroElevation,
        SpatialCollisionWorld world,
        List<FlowAnomalyDto> anomalies,
        ref int auditedPointCount)
    {
        var shape = arenaObj["shape"]?.GetValue<string>() ?? "Unbounded";
        if (string.Equals(shape, "Unbounded", StringComparison.OrdinalIgnoreCase))
            return;
        if (!TryReadVec3(arenaObj["center"], out var arenaCenter))
            return;

        var maxRoleEngageDist = ResolveMaxRoleEngageDistance(root);
        var hasApproach = TryResolveBossApproachOrigin(nodesArr, nodePositions, nodeIdx, engagePos, out var approachOrigin);

        if (hasApproach)
        {
            var dx = approachOrigin.X - engagePos.X;
            var dz = approachOrigin.Z - engagePos.Z;
            var horizLen = MathF.Sqrt(dx * dx + dz * dz);
            if (horizLen >= 1.0f)
            {
                var dirX = dx / horizLen;
                var dirZ = dz / horizLen;
                var boundaryDist = ComputeDistanceToArenaBoundaryXZ(arenaObj, engagePos, dirX, dirZ);

                if (boundaryDist > BossArenaStagingInsetYalms)
                {
                    var stagingDist = MathF.Min(maxRoleEngageDist, MathF.Max(0f, boundaryDist - BossArenaStagingInsetYalms));
                    var stagingPt = new Vector3(
                        engagePos.X + dirX * stagingDist,
                        engagePos.Y,
                        engagePos.Z + dirZ * stagingDist);
                    auditedPointCount++;
                    var stagingRes = world.AuditPoint(stagingPt, neighborY: engagePos.Y, allowSmallHorizontalFix: false);
                    if (!IsBossInsetPointSupported(stagingRes, engagePos.Y, checkWallClip: true, out var stagingFailReason))
                    {
                        anomalies.Add(MakeStructuralAnomaly(
                            dutyKey,
                            territoryId,
                            nodeId,
                            "BossArena",
                            interactKind: null,
                            $"{nodeId}.stagingInset",
                            GroundingAnomalyKind.BossArenaInsetUngrounded,
                            stagingPt,
                            stagingRes,
                            bypassNavmesh,
                            hasDirectMove,
                            allowZeroElevation,
                            $"BossArena 4.0y entrance staging point ({stagingPt.X:F2}, {stagingPt.Y:F2}, {stagingPt.Z:F2}) lacks walkable support: {stagingFailReason}"));
                    }
                }

                if (boundaryDist > BossArenaEntryInsetYalms)
                {
                    var entryDist = MathF.Min(horizLen, MathF.Max(0f, boundaryDist - BossArenaEntryInsetYalms));
                    var entryPt = new Vector3(
                        engagePos.X + dirX * entryDist,
                        engagePos.Y,
                        engagePos.Z + dirZ * entryDist);
                    auditedPointCount++;
                    var entryRes = world.AuditPoint(entryPt, neighborY: engagePos.Y, allowSmallHorizontalFix: false);
                    if (!IsBossInsetPointSupported(entryRes, engagePos.Y, checkWallClip: false, out var entryFailReason))
                    {
                        anomalies.Add(MakeStructuralAnomaly(
                            dutyKey,
                            territoryId,
                            nodeId,
                            "BossArena",
                            interactKind: null,
                            $"{nodeId}.entryInset",
                            GroundingAnomalyKind.BossArenaInsetUngrounded,
                            entryPt,
                            entryRes,
                            bypassNavmesh,
                            hasDirectMove,
                            allowZeroElevation,
                            $"BossArena 2.5y safe-entry crossover point ({entryPt.X:F2}, {entryPt.Y:F2}, {entryPt.Z:F2}) lacks walkable support: {entryFailReason}"));
                    }
                }
            }
        }

        // Cardinal 4.0y perimeter staging ring check: strict (any unsupported side) when no entrance predecessor exists
        // (e.g. single-arena trials / standalone BossArena), and majority-overhang check (>= 2 of 4 sides unsupported) otherwise.
        var baseRot = string.Equals(shape, "Rect", StringComparison.OrdinalIgnoreCase)
            ? (arenaObj["rotationRad"]?.GetValue<float>() ?? 0f)
            : 0f;
        var originForPerimeter = new Vector3(arenaCenter.X, engagePos.Y, arenaCenter.Z);
        var testedSides = 0;
        var unsupportedSides = 0;
        Vector3? firstFailedPt = null;
        PointGroundingResult? firstFailedRes = null;
        string? firstFailedReason = null;

        for (var c = 0; c < 4; c++)
        {
            var angle = baseRot + c * (MathF.PI * 0.5f);
            var dirX = MathF.Sin(angle);
            var dirZ = MathF.Cos(angle);
            var bDist = ComputeDistanceToArenaBoundaryXZ(arenaObj, originForPerimeter, dirX, dirZ);
            if (bDist <= BossArenaStagingInsetYalms + 0.5f)
                continue;

            testedSides++;
            var sampleDist = MathF.Min(maxRoleEngageDist, bDist - BossArenaStagingInsetYalms);
            var samplePt = new Vector3(
                originForPerimeter.X + dirX * sampleDist,
                engagePos.Y,
                originForPerimeter.Z + dirZ * sampleDist);
            auditedPointCount++;
            var sampleRes = world.AuditPoint(samplePt, neighborY: engagePos.Y, allowSmallHorizontalFix: false);
            if (!IsBossInsetPointSupported(sampleRes, engagePos.Y, checkWallClip: false, out var sideFail))
            {
                unsupportedSides++;
                if (firstFailedPt is null)
                {
                    firstFailedPt = samplePt;
                    firstFailedRes = sampleRes;
                    firstFailedReason = sideFail;
                }
            }
        }

        var requiredUnsupportedToFlag = hasApproach ? 2 : 1;
        if (testedSides > 0 && unsupportedSides >= requiredUnsupportedToFlag && firstFailedPt.HasValue)
        {
            anomalies.Add(MakeStructuralAnomaly(
                dutyKey,
                territoryId,
                nodeId,
                "BossArena",
                interactKind: null,
                $"{nodeId}.perimeterInset",
                GroundingAnomalyKind.BossArenaInsetUngrounded,
                firstFailedPt.Value,
                firstFailedRes,
                bypassNavmesh,
                hasDirectMove,
                allowZeroElevation,
                $"BossArena 4.0y perimeter staging ring unsupported on {unsupportedSides}/{testedSides} cardinal directions (first at ({firstFailedPt.Value.X:F2}, {firstFailedPt.Value.Y:F2}, {firstFailedPt.Value.Z:F2}): {firstFailedReason})."));
        }
    }

    private static bool IsBossInsetPointSupported(
        PointGroundingResult res,
        float referenceY,
        bool checkWallClip,
        out string failReason)
    {
        if (!res.FloorY.HasValue)
        {
            failReason = $"OffFloor ({res.Reason})";
            return false;
        }

        if (res.Clearance.InsideStaticPushOutBox)
        {
            failReason = $"InsideStaticPushOutBox ({res.Clearance.HitBoxName ?? "box"})";
            return false;
        }

        if (res.Clearance.MinCeilingClearanceYalms > 0f
            && res.Clearance.MinCeilingClearanceYalms < SpatialCollisionWorld.MinHeadroomYalms)
        {
            failReason = $"LowClearance ({res.Clearance.MinCeilingClearanceYalms:F2}y < {SpatialCollisionWorld.MinHeadroomYalms:F2}y)";
            return false;
        }

        var floorDrift = MathF.Abs(res.FloorY.Value - referenceY);
        if (floorDrift > BossStagingMaxElevationDriftYalms)
        {
            failReason = $"Floor elevation mismatch (floorY={res.FloorY.Value:F2} vs arenaY={referenceY:F2}, |dY|={floorDrift:F2}y > {BossStagingMaxElevationDriftYalms:F1}y)";
            return false;
        }

        if (checkWallClip
            && res.Clearance.MinWallDistYalms >= 0f
            && res.Clearance.MinWallDistYalms < 0.35f)
        {
            failReason = $"Clipped into static wall ({res.Clearance.MinWallDistYalms:F2}y from {res.Clearance.NearestWallSource ?? "wall"})";
            return false;
        }

        failReason = string.Empty;
        return true;
    }

    private static float ResolveMaxRoleEngageDistance(JsonObject root)
    {
        var maxDist = 0f;
        if (root["roleProfiles"] is JsonArray profiles)
        {
            for (var i = 0; i < profiles.Count; i++)
            {
                if (profiles[i] is not JsonObject pObj)
                    continue;
                var d = pObj["engageDistanceYalms"]?.GetValue<float>() ?? 0f;
                if (float.IsFinite(d) && d > maxDist)
                    maxDist = d;
            }
        }
        return maxDist > 0f ? maxDist : DefaultRoleEngageDistanceYalms;
    }

    private static bool TryResolveBossApproachOrigin(
        JsonArray nodesArr,
        Vector3?[] nodePositions,
        int bossIdx,
        Vector3 engagePos,
        out Vector3 approachOrigin)
    {
        approachOrigin = default;
        if (nodesArr[bossIdx] is JsonObject bossObj && bossObj["waypoints"] is JsonArray wps)
        {
            for (var w = wps.Count - 1; w >= 0; w--)
            {
                if (TryReadVec3(wps[w], out var wp) && Program.HorizDistSq(wp, engagePos) >= 1.0f)
                {
                    approachOrigin = wp;
                    return true;
                }
            }
        }

        var bossId = (nodesArr[bossIdx] as JsonObject)?["id"]?.GetValue<string>() ?? string.Empty;
        var predIdx = -1;
        if (bossIdx > 0 && nodesArr[bossIdx - 1] is JsonObject seqPrev)
        {
            var seqNext = seqPrev["nextNodeId"]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(seqNext) || string.Equals(seqNext, bossId, StringComparison.Ordinal))
                predIdx = bossIdx - 1;
        }

        if (predIdx < 0 && !string.IsNullOrEmpty(bossId))
        {
            for (var k = 0; k < nodesArr.Count; k++)
            {
                if (k == bossIdx || nodesArr[k] is not JsonObject candObj)
                    continue;
                if (string.Equals(candObj["nextNodeId"]?.GetValue<string>(), bossId, StringComparison.Ordinal))
                {
                    predIdx = k;
                    break;
                }
            }
        }

        if (predIdx >= 0 && nodesArr[predIdx] is JsonObject predObj)
        {
            if (IsWarpOrPortalLiftNode(predObj) && TryReadVec3(predObj["expectedDestination"], out var predDest))
            {
                approachOrigin = predDest;
                return Program.HorizDistSq(approachOrigin, engagePos) >= 1.0f;
            }
            if (nodePositions[predIdx].HasValue)
            {
                approachOrigin = nodePositions[predIdx]!.Value;
                return Program.HorizDistSq(approachOrigin, engagePos) >= 1.0f;
            }
        }

        return false;
    }

    private static float ComputeDistanceToArenaBoundaryXZ(
        JsonObject arenaObj,
        Vector3 origin,
        float dirX,
        float dirZ)
    {
        var shape = arenaObj["shape"]?.GetValue<string>() ?? "Unbounded";
        if (!TryReadVec3(arenaObj["center"], out var center))
            return 0f;

        if (string.Equals(shape, "Circle", StringComparison.OrdinalIgnoreCase))
        {
            var r = MathF.Max(0f, arenaObj["radius"]?.GetValue<float>() ?? 0f);
            if (r <= 0f)
                return 0f;
            var px = origin.X - center.X;
            var pz = origin.Z - center.Z;
            var b = (px * dirX) + (pz * dirZ);
            var c = (px * px) + (pz * pz) - (r * r);
            if (c > 0f)
                return 0f;
            var disc = (b * b) - c;
            return MathF.Max(0f, -b + MathF.Sqrt(MathF.Max(0f, disc)));
        }

        if (string.Equals(shape, "Rect", StringComparison.OrdinalIgnoreCase))
        {
            var hw = arenaObj["halfWidth"]?.GetValue<float>() ?? 0f;
            var hd = arenaObj["halfDepth"]?.GetValue<float>() ?? 0f;
            var rot = arenaObj["rotationRad"]?.GetValue<float>() ?? 0f;
            if (hw <= 0f || hd <= 0f)
                return 0f;

            var ox = origin.X - center.X;
            var oz = origin.Z - center.Z;
            var cos = MathF.Cos(rot);
            var sin = MathF.Sin(rot);
            var originForward = (ox * sin) + (oz * cos);
            var originSide = (ox * cos) - (oz * sin);
            if (MathF.Abs(originSide) > hw || MathF.Abs(originForward) > hd)
                return 0f;

            var dirForward = (dirX * sin) + (dirZ * cos);
            var dirSide = (dirX * cos) - (dirZ * sin);
            var tSide = dirSide > 1e-5f
                ? (hw - originSide) / dirSide
                : dirSide < -1e-5f
                    ? (-hw - originSide) / dirSide
                    : float.PositiveInfinity;
            var tForward = dirForward > 1e-5f
                ? (hd - originForward) / dirForward
                : dirForward < -1e-5f
                    ? (-hd - originForward) / dirForward
                    : float.PositiveInfinity;
            var dist = MathF.Min(tSide, tForward);
            return float.IsFinite(dist) ? MathF.Max(0f, dist) : 0f;
        }

        if (string.Equals(shape, "ConvexPolygon", StringComparison.OrdinalIgnoreCase)
            && arenaObj["vertices"] is JsonArray vertsArr
            && vertsArr.Count >= 3)
        {
            var verts = new List<Vector2>(vertsArr.Count);
            foreach (var v in vertsArr)
            {
                if (TryReadVec3(v, out var vv))
                    verts.Add(new Vector2(vv.X, vv.Z));
            }
            if (verts.Count < 3)
                return 0f;

            var minT = float.PositiveInfinity;
            for (int i = 0, j = verts.Count - 1; i < verts.Count; j = i++)
            {
                var ax = verts[j].X;
                var az = verts[j].Y;
                var ex = verts[i].X - ax;
                var ez = verts[i].Y - az;
                var denom = (dirX * ez) - (dirZ * ex);
                if (MathF.Abs(denom) <= 1e-6f)
                    continue;

                var wx = ax - origin.X;
                var wz = az - origin.Z;
                var t = ((wx * ez) - (wz * ex)) / denom;
                var u = ((wx * dirZ) - (wz * dirX)) / denom;
                if (t >= 0f && u >= -1e-4f && u <= 1.0001f && t < minT)
                    minT = t;
            }

            return float.IsFinite(minT) ? MathF.Max(0f, minT) : 0f;
        }

        return 0f;
    }

    private static void AuditWipeRespawnAndRecoveryReachability(
        string dutyKey,
        uint territoryId,
        JsonArray nodesArr,
        Vector3?[] nodePositions,
        bool allowZeroElevation,
        SpatialCollisionWorld world,
        TerritoryRecoveryMarkers? markers,
        List<FlowAnomalyDto> anomalies,
        ref int auditedPointCount)
    {
        if (nodesArr.Count == 0 || nodesArr[0] is not JsonObject firstNodeObj)
            return;

        var firstNodeId = firstNodeObj["id"]?.GetValue<string>() ?? "#0";
        var firstKind = firstNodeObj["kind"]?.GetValue<string>() ?? "PullAnchor";
        var firstInteract = firstNodeObj["interactableKind"]?.GetValue<string>();
        var firstBypass = firstNodeObj["bypassNavmesh"]?.GetValue<bool>() ?? false;
        var firstDirect = (firstNodeObj["directMoveDurationSec"]?.GetValue<float>() ?? 0f) > 0f;

        if (!TryResolveNodeEntryPoint(firstNodeObj, out var flowEntryPos))
            return;

        // 1. Flow duty-start / respawn entry anchor floor support check.
        auditedPointCount++;
        var entryAudit = world.AuditPoint(flowEntryPos, neighborY: nodePositions[0]?.Y, allowSmallHorizontalFix: false);
        var entryFloorY = entryAudit.FloorY ?? flowEntryPos.Y;
        var flowEntryGrounded = new Vector3(flowEntryPos.X, entryFloorY, flowEntryPos.Z);

        if (!entryAudit.FloorY.HasValue
            || entryAudit.Clearance.InsideStaticPushOutBox
            || entryAudit.PrimaryAnomaly is GroundingAnomalyKind.Airborne or GroundingAnomalyKind.Buried or GroundingAnomalyKind.LowClearance)
        {
            anomalies.Add(MakeStructuralAnomaly(
                dutyKey,
                territoryId,
                firstNodeId,
                firstKind,
                firstInteract,
                $"{firstNodeId}.respawnAnchor",
                GroundingAnomalyKind.RespawnAnchorUngrounded,
                flowEntryPos,
                entryAudit,
                firstBypass,
                firstDirect,
                allowZeroElevation,
                $"Duty start / respawn entry anchor ({flowEntryPos.X:F2}, {flowEntryPos.Y:F2}, {flowEntryPos.Z:F2}) lacks valid floor support ({entryAudit.PrimaryAnomaly}: {entryAudit.Reason})."));
        }

        // 2. Optional LGB respawn marker & entrance shortcut (2000700) 25y/55y & dY<=15y recovery reachability check.
        var respawnRef = flowEntryGrounded;
        if (markers is not null && TryResolveLgbRespawnAnchor(markers, flowEntryPos, out var lgbRespawnRaw))
        {
            auditedPointCount++;
            var lgbAudit = world.AuditPoint(lgbRespawnRaw, neighborY: flowEntryGrounded.Y, allowSmallHorizontalFix: false);
            var nearSpawnFloor = lgbRespawnRaw;
            if (!lgbAudit.FloorY.HasValue
                && !world.HasWalkableFloorWithinRadius(lgbRespawnRaw, 3.0f, MaxArrivalHeightDeltaYalms, out nearSpawnFloor, out _))
            {
                anomalies.Add(MakeStructuralAnomaly(
                    dutyKey,
                    territoryId,
                    firstNodeId,
                    firstKind,
                    firstInteract,
                    $"{firstNodeId}.lgbRespawnAnchor",
                    GroundingAnomalyKind.RespawnAnchorUngrounded,
                    lgbRespawnRaw,
                    lgbAudit,
                    firstBypass,
                    firstDirect,
                    allowZeroElevation,
                    $"LGB start/respawn marker ({lgbRespawnRaw.X:F2}, {lgbRespawnRaw.Y:F2}, {lgbRespawnRaw.Z:F2}) has no walkable floor support within 3.0y."));
            }
            else
            {
                respawnRef = lgbAudit.FloorY.HasValue
                    ? new Vector3(lgbRespawnRaw.X, lgbAudit.FloorY.Value, lgbRespawnRaw.Z)
                    : nearSpawnFloor;

                var distToEntry = MathF.Sqrt(Program.HorizDistSq(respawnRef, flowEntryGrounded));
                var dyToEntry = MathF.Abs(respawnRef.Y - flowEntryGrounded.Y);
                var hasReanchorNode = HasAnyDeathReanchorCandidate(nodePositions, respawnRef);

                if ((dyToEntry > CrossFloorDeltaYalms || distToEntry > DeathSameSectionMaxDistanceYalms) && !hasReanchorNode)
                {
                    anomalies.Add(MakeStructuralAnomaly(
                        dutyKey,
                        territoryId,
                        firstNodeId,
                        firstKind,
                        firstInteract,
                        $"{firstNodeId}.respawnToEntry",
                        GroundingAnomalyKind.RecoveryReachabilityBroken,
                        respawnRef,
                        lgbAudit,
                        firstBypass,
                        firstDirect,
                        allowZeroElevation,
                        $"Post-wipe LGB respawn ({respawnRef.X:F2}, {respawnRef.Y:F2}, {respawnRef.Z:F2}) cannot reach initial route entry (horiz={distToEntry:F1}y, |dY|={dyToEntry:F1}y; limit <=60y & |dY|<=15y) and has no same-floor reanchor node within |dY|<=5y."));
                }
            }
        }

        if (markers is { EntranceShortcuts.Count: > 0 })
        {
            var closestShortcut = markers.EntranceShortcuts
                .OrderBy(s => Vector3.DistanceSquared(s, respawnRef))
                .First();
            auditedPointCount++;
            var scHoriz = MathF.Sqrt(Program.HorizDistSq(respawnRef, closestShortcut));
            var scDy = MathF.Abs(respawnRef.Y - closestShortcut.Y);

            if (!world.HasWalkableFloorWithinRadius(closestShortcut, RecoveryShortcutInteractDistYalms, MaxArrivalHeightDeltaYalms, out _, out _))
            {
                var scAudit = world.AuditPoint(closestShortcut, neighborY: respawnRef.Y, allowSmallHorizontalFix: false);
                anomalies.Add(MakeStructuralAnomaly(
                    dutyKey,
                    territoryId,
                    firstNodeId,
                    firstKind,
                    firstInteract,
                    $"{firstNodeId}.entranceShortcut",
                    GroundingAnomalyKind.RecoveryReachabilityBroken,
                    closestShortcut,
                    scAudit,
                    firstBypass,
                    firstDirect,
                    allowZeroElevation,
                    $"Entrance recovery shortcut 2000700 at ({closestShortcut.X:F2}, {closestShortcut.Y:F2}, {closestShortcut.Z:F2}) has no walkable approach floor within {RecoveryShortcutInteractDistYalms:F1}y."));
            }
            else if (scHoriz > EntranceShortcutRecoverySearchRadiusYalms || scDy > EntranceShortcutRecoveryMaxHeightDeltaYalms)
            {
                var scAudit = world.AuditPoint(closestShortcut, neighborY: respawnRef.Y, allowSmallHorizontalFix: false);
                anomalies.Add(MakeStructuralAnomaly(
                    dutyKey,
                    territoryId,
                    firstNodeId,
                    firstKind,
                    firstInteract,
                    $"{firstNodeId}.entranceShortcut",
                    GroundingAnomalyKind.RecoveryReachabilityBroken,
                    closestShortcut,
                    scAudit,
                    firstBypass,
                    firstDirect,
                    allowZeroElevation,
                    $"Entrance recovery shortcut 2000700 at ({closestShortcut.X:F2}, {closestShortcut.Y:F2}, {closestShortcut.Z:F2}) lies outside DutyFlowEngine recovery search envelope from respawn (horiz={scHoriz:F1}y > {EntranceShortcutRecoverySearchRadiusYalms:F0}y or |dY|={scDy:F1}y > {EntranceShortcutRecoveryMaxHeightDeltaYalms:F0}y)."));
            }
        }

        // Build node ID -> index lookup for explicit NextNodeId resolution.
        var idToIndex = new Dictionary<string, int>(nodesArr.Count, StringComparer.Ordinal);
        for (var i = 0; i < nodesArr.Count; i++)
        {
            if (nodesArr[i] is JsonObject nObj && nObj["id"]?.GetValue<string>() is { Length: > 0 } id)
                idToIndex.TryAdd(id, i);
        }

        // 3. Audit Shortcut / Transition / Portal / Lift nodes for trigger approachability, landing floor support, and downstream reachability.
        for (var i = 0; i < nodesArr.Count; i++)
        {
            if (nodesArr[i] is not JsonObject nodeObj || !IsWarpOrPortalLiftNode(nodeObj))
                continue;

            var nodeId = nodeObj["id"]?.GetValue<string>() ?? $"#{i}";
            var kind = nodeObj["kind"]?.GetValue<string>() ?? "Transition";
            var interactKind = nodeObj["interactableKind"]?.GetValue<string>();
            var bypassNavmesh = nodeObj["bypassNavmesh"]?.GetValue<bool>() ?? false;
            var hasDirectMove = (nodeObj["directMoveDurationSec"]?.GetValue<float>() ?? 0f) > 0f;
            var dataId = nodeObj["dataId"]?.GetValue<uint>() ?? 0u;
            var isShortcut = kind == "Shortcut" || string.Equals(interactKind, "Shortcut", StringComparison.OrdinalIgnoreCase);

            if (isShortcut && nodePositions[i].HasValue)
            {
                var scPos = nodePositions[i]!.Value;
                auditedPointCount++;
                if (!world.HasWalkableFloorWithinRadius(scPos, RecoveryShortcutInteractDistYalms, MaxArrivalHeightDeltaYalms, out _, out _))
                {
                    var scRes = world.AuditPoint(scPos, allowSmallHorizontalFix: false);
                    anomalies.Add(MakeStructuralAnomaly(
                        dutyKey,
                        territoryId,
                        nodeId,
                        kind,
                        interactKind,
                        $"{nodeId}.shortcutTrigger",
                        GroundingAnomalyKind.RecoveryReachabilityBroken,
                        scPos,
                        scRes,
                        bypassNavmesh,
                        hasDirectMove,
                        allowZeroElevation,
                        $"Shortcut trigger at ({scPos.X:F2}, {scPos.Y:F2}, {scPos.Z:F2}) has no walkable floor within {RecoveryShortcutInteractDistYalms:F1}y interact distance."));
                }

                if (dataId == DungeonEntranceShortcutDataId)
                {
                    var scHoriz = MathF.Sqrt(Program.HorizDistSq(respawnRef, scPos));
                    var scDy = MathF.Abs(respawnRef.Y - scPos.Y);
                    if (scHoriz > EntranceShortcutRecoverySearchRadiusYalms || scDy > EntranceShortcutRecoveryMaxHeightDeltaYalms)
                    {
                        anomalies.Add(MakeStructuralAnomaly(
                            dutyKey,
                            territoryId,
                            nodeId,
                            kind,
                            interactKind,
                            $"{nodeId}.shortcutTrigger",
                            GroundingAnomalyKind.RecoveryReachabilityBroken,
                            scPos,
                            pointResult: null,
                            bypassNavmesh,
                            hasDirectMove,
                            allowZeroElevation,
                            $"Entrance Shortcut node (2000700) exceeds recovery search envelope from respawn (horiz={scHoriz:F1}y > {EntranceShortcutRecoverySearchRadiusYalms:F0}y or |dY|={scDy:F1}y > {EntranceShortcutRecoveryMaxHeightDeltaYalms:F0}y)."));
                    }
                }
            }

            var hasDest = TryReadVec3(nodeObj["expectedDestination"], out var dest);
            if (!hasDest)
            {
                // Walk-through / drop transitions with bypassNavmesh + directMoveDurationSec may land directly at node.position.
                if (kind == "Transition" && bypassNavmesh && hasDirectMove)
                    continue;

                var fallbackProbe = nodePositions[i] ?? Vector3.Zero;
                anomalies.Add(MakeStructuralAnomaly(
                    dutyKey,
                    territoryId,
                    nodeId,
                    kind,
                    interactKind,
                    $"{nodeId}.recoveryLanding",
                    GroundingAnomalyKind.RecoveryReachabilityBroken,
                    fallbackProbe,
                    pointResult: null,
                    bypassNavmesh,
                    hasDirectMove,
                    allowZeroElevation,
                    $"Missing expectedDestination on {kind} node '{nodeId}'; post-transition/recovery landing support cannot be verified."));
                continue;
            }

            auditedPointCount++;
            var destRes = world.AuditPoint(dest, neighborY: null, allowSmallHorizontalFix: false);
            var arrivalHeightLimit = kind == "Interactable" && string.Equals(interactKind, "Lift", StringComparison.OrdinalIgnoreCase)
                ? LiftDestinationHeightToleranceYalms
                : MaxArrivalHeightDeltaYalms;

            if (!destRes.FloorY.HasValue
                || destRes.Clearance.InsideStaticPushOutBox
                || destRes.PrimaryAnomaly == GroundingAnomalyKind.LowClearance
                || MathF.Abs(dest.Y - destRes.FloorY.Value) > arrivalHeightLimit)
            {
                var detail = !destRes.FloorY.HasValue
                    ? $"OffFloor ({destRes.Reason})"
                    : destRes.Clearance.InsideStaticPushOutBox
                        ? $"InsideStaticPushOutBox ({destRes.Clearance.HitBoxName ?? "box"})"
                        : destRes.PrimaryAnomaly == GroundingAnomalyKind.LowClearance
                            ? $"LowClearance ({destRes.Clearance.MinCeilingClearanceYalms:F2}y)"
                            : $"Landing |dY|={MathF.Abs(dest.Y - destRes.FloorY.Value):F2}y exceeds runtime arrival height tolerance {arrivalHeightLimit:F1}y (floorY={destRes.FloorY.Value:F2})";

                anomalies.Add(MakeStructuralAnomaly(
                    dutyKey,
                    territoryId,
                    nodeId,
                    kind,
                    interactKind,
                    $"{nodeId}.recoveryLanding",
                    GroundingAnomalyKind.RecoveryReachabilityBroken,
                    dest,
                    destRes,
                    bypassNavmesh,
                    hasDirectMove,
                    allowZeroElevation,
                    $"Recovery/transition landing expectedDestination ({dest.X:F2}, {dest.Y:F2}, {dest.Z:F2}) strands player off-collision or fails arrival confirmation: {detail}."));
                continue;
            }

            var landingGrounded = new Vector3(dest.X, destRes.FloorY.Value, dest.Z);

            // For Shortcut nodes, verify ReanchorAfterDeath / FindDeathRecoveryReanchorNodeIndex can find a same-floor node within |dY| <= 5y & <= 60y.
            if (isShortcut && !HasAnyDeathReanchorCandidate(nodePositions, landingGrounded))
            {
                anomalies.Add(MakeStructuralAnomaly(
                    dutyKey,
                    territoryId,
                    nodeId,
                    kind,
                    interactKind,
                    $"{nodeId}.recoveryLanding",
                    GroundingAnomalyKind.RecoveryReachabilityBroken,
                    dest,
                    destRes,
                    bypassNavmesh,
                    hasDirectMove,
                    allowZeroElevation,
                    $"Shortcut landing ({landingGrounded.X:F2}, {landingGrounded.Y:F2}, {landingGrounded.Z:F2}) has no reachable reanchor node within |dY|<={MaxArrivalHeightDeltaYalms:F1}y and <={DeathSameSectionMaxDistanceYalms:F0}y."));
                continue;
            }

            var targetIdx = ResolveNextNodeIndex(nodeObj, i, nodesArr.Count, idToIndex);
            if (targetIdx < 0 || nodesArr[targetIdx] is not JsonObject targetNodeObj)
                continue;
            if (!TryResolveNodeEntryPoint(targetNodeObj, out var targetEntryPos))
                continue;

            var targetBypass = targetNodeObj["bypassNavmesh"]?.GetValue<bool>() ?? false;
            var targetDirect = (targetNodeObj["directMoveDurationSec"]?.GetValue<float>() ?? 0f) > 0f;
            var targetIsWarp = IsWarpOrPortalLiftNode(targetNodeObj) || targetBypass || targetDirect;

            var horizToNext = MathF.Sqrt(Program.HorizDistSq(landingGrounded, targetEntryPos));
            var dyToNext = MathF.Abs(landingGrounded.Y - targetEntryPos.Y);
            var targetId = targetNodeObj["id"]?.GetValue<string>() ?? $"#{targetIdx}";

            if (horizToNext > MaxAdjacentJumpYalms)
            {
                anomalies.Add(MakeStructuralAnomaly(
                    dutyKey,
                    territoryId,
                    nodeId,
                    kind,
                    interactKind,
                    $"{nodeId}.recoveryLanding",
                    GroundingAnomalyKind.RecoveryReachabilityBroken,
                    dest,
                    destRes,
                    bypassNavmesh,
                    hasDirectMove,
                    allowZeroElevation,
                    $"Landing ({landingGrounded.X:F2}, {landingGrounded.Y:F2}, {landingGrounded.Z:F2}) -> '{targetId}' horizontal distance {horizToNext:F1}y exceeds {MaxAdjacentJumpYalms:F0}y."));
            }
            else if (!targetIsWarp && dyToNext > CrossFloorDeltaYalms && dyToNext > horizToNext)
            {
                anomalies.Add(MakeStructuralAnomaly(
                    dutyKey,
                    territoryId,
                    nodeId,
                    kind,
                    interactKind,
                    $"{nodeId}.recoveryLanding",
                    GroundingAnomalyKind.RecoveryReachabilityBroken,
                    dest,
                    destRes,
                    bypassNavmesh,
                    hasDirectMove,
                    allowZeroElevation,
                    $"Landing ({landingGrounded.X:F2}, {landingGrounded.Y:F2}, {landingGrounded.Z:F2}) -> '{targetId}' has unwalkable cross-floor vertical drop |dY|={dyToNext:F1}y over {horizToNext:F1}y horiz."));
            }
            else if (!targetIsWarp && horizToNext >= 2.0f && horizToNext <= 26.0f
                && world.CheckSegmentDiscontinuity(landingGrounded, targetEntryPos, out var gapReason))
            {
                anomalies.Add(MakeStructuralAnomaly(
                    dutyKey,
                    territoryId,
                    nodeId,
                    kind,
                    interactKind,
                    $"{nodeId}.recoveryLanding",
                    GroundingAnomalyKind.RecoveryReachabilityBroken,
                    dest,
                    destRes,
                    bypassNavmesh,
                    hasDirectMove,
                    allowZeroElevation,
                    $"Landing -> '{targetId}' path crosses an unwalkable void/cliff discontinuity: {gapReason}"));
            }
        }
    }

    private static bool IsWarpOrPortalLiftNode(JsonObject nodeObj)
    {
        var kind = nodeObj["kind"]?.GetValue<string>() ?? string.Empty;
        if (kind is "Shortcut" or "Transition")
            return true;
        if (kind == "Interactable")
        {
            var interactKind = nodeObj["interactableKind"]?.GetValue<string>();
            return interactKind is "Portal" or "Lift" or "Shortcut";
        }
        return false;
    }

    private static bool TryResolveNodeEntryPoint(JsonObject nodeObj, out Vector3 entryPos)
    {
        if (nodeObj["waypoints"] is JsonArray { Count: > 0 } wps && TryReadVec3(wps[0], out entryPos))
            return true;
        return TryReadVec3(nodeObj["position"], out entryPos);
    }

    private static int ResolveNextNodeIndex(
        JsonObject nodeObj,
        int currentIdx,
        int totalNodes,
        Dictionary<string, int> idToIndex)
    {
        var explicitNext = nodeObj["nextNodeId"]?.GetValue<string>();
        if (!string.IsNullOrWhiteSpace(explicitNext))
            return idToIndex.TryGetValue(explicitNext, out var idx) && idx != currentIdx ? idx : -1;
        return currentIdx + 1 < totalNodes ? currentIdx + 1 : -1;
    }

    private static bool HasAnyDeathReanchorCandidate(Vector3?[] nodePositions, Vector3 playerPos)
    {
        var maxDistSq = DeathSameSectionMaxDistanceYalms * DeathSameSectionMaxDistanceYalms;
        for (var i = 0; i < nodePositions.Length; i++)
        {
            if (!nodePositions[i].HasValue)
                continue;
            var pos = nodePositions[i]!.Value;
            if (MathF.Abs(playerPos.Y - pos.Y) <= MaxArrivalHeightDeltaYalms
                && Program.HorizDistSq(playerPos, pos) <= maxDistSq)
            {
                return true;
            }
        }
        return false;
    }

    private static bool TryResolveLgbRespawnAnchor(
        TerritoryRecoveryMarkers markers,
        Vector3 flowEntryPos,
        out Vector3 respawnPos)
    {
        respawnPos = default;
        var candidates = new List<Vector3>(markers.StartRings.Count + markers.SpawnPopRanges.Count);

        for (var i = 0; i < markers.StartRings.Count; i++)
        {
            var sr = markers.StartRings[i];
            var coincidesWithExit = markers.ExitPoints.Any(ex => Program.HorizDistSq(sr, ex) <= 4.0f && MathF.Abs(sr.Y - ex.Y) <= 3.0f);
            if (!coincidesWithExit)
                candidates.Add(sr);
        }

        if (candidates.Count > 0)
        {
            respawnPos = candidates.OrderBy(c => Vector3.DistanceSquared(c, flowEntryPos)).First();
            return true;
        }

        // Only fall back to a SpawnPopRange if one lies plausibly in the entrance neighborhood (avoid picking boss PopRanges in multi-zone dungeons without a 2000182 ring).
        if (markers.SpawnPopRanges.Count > 0)
        {
            var nearestPop = markers.SpawnPopRanges.OrderBy(p => Vector3.DistanceSquared(p, flowEntryPos)).First();
            if (Program.HorizDistSq(nearestPop, flowEntryPos) <= 80f * 80f && MathF.Abs(nearestPop.Y - flowEntryPos.Y) <= 20f)
            {
                respawnPos = nearestPop;
                return true;
            }
        }

        return false;
    }

    private static Func<Vector3, bool>? BuildArenaContainsFunc(JsonObject? arenaObj)
    {
        if (arenaObj is null)
            return null;
        var shape = arenaObj["shape"]?.GetValue<string>() ?? "Unbounded";
        if (string.Equals(shape, "Unbounded", StringComparison.OrdinalIgnoreCase))
            return null;
        if (!TryReadVec3(arenaObj["center"], out var center))
            return null;

        if (string.Equals(shape, "Circle", StringComparison.OrdinalIgnoreCase))
        {
            var r = arenaObj["radius"]?.GetValue<float>() ?? 0f;
            if (r <= 0f) return null;
            return p =>
            {
                if (MathF.Abs(p.Y - center.Y) > 5.05f) return false;
                var dx = p.X - center.X;
                var dz = p.Z - center.Z;
                return MathF.Sqrt(dx * dx + dz * dz) <= r + ArenaContainmentEpsilon;
            };
        }

        if (string.Equals(shape, "Rect", StringComparison.OrdinalIgnoreCase))
        {
            var hw = arenaObj["halfWidth"]?.GetValue<float>() ?? 0f;
            var hd = arenaObj["halfDepth"]?.GetValue<float>() ?? 0f;
            var rot = arenaObj["rotationRad"]?.GetValue<float>() ?? 0f;
            if (hw <= 0f || hd <= 0f) return null;
            var cos = MathF.Cos(-rot);
            var sin = MathF.Sin(-rot);
            return p =>
            {
                if (MathF.Abs(p.Y - center.Y) > 5.05f) return false;
                var dx = p.X - center.X;
                var dz = p.Z - center.Z;
                var lx = dx * cos - dz * sin;
                var lz = dx * sin + dz * cos;
                return MathF.Abs(lx) <= hw + ArenaContainmentEpsilon && MathF.Abs(lz) <= hd + ArenaContainmentEpsilon;
            };
        }

        if (string.Equals(shape, "ConvexPolygon", StringComparison.OrdinalIgnoreCase)
            && arenaObj["vertices"] is JsonArray vertsArr && vertsArr.Count >= 3)
        {
            var verts = new List<Vector2>(vertsArr.Count);
            foreach (var v in vertsArr)
            {
                if (TryReadVec3(v, out var vv))
                    verts.Add(new Vector2(vv.X, vv.Z));
            }
            if (verts.Count < 3) return null;
            return p =>
            {
                if (MathF.Abs(p.Y - center.Y) > 5.05f) return false;
                var inside = false;
                for (int i = 0, j = verts.Count - 1; i < verts.Count; j = i++)
                {
                    var vi = verts[i];
                    var vj = verts[j];
                    if ((vi.Y > p.Z) != (vj.Y > p.Z)
                        && p.X < (vj.X - vi.X) * (p.Z - vi.Y) / (vj.Y - vi.Y + 1e-8f) + vi.X)
                        inside = !inside;
                }
                return inside;
            };
        }

        return null;
    }

    private static float? GetNeighborY(Vector3?[] positions, int idx)
    {
        if (idx > 0 && positions[idx - 1].HasValue)
            return positions[idx - 1]!.Value.Y;
        if (idx + 1 < positions.Length && positions[idx + 1].HasValue)
            return positions[idx + 1]!.Value.Y;
        return null;
    }

    private static bool TryReadVec3(JsonNode? node, out Vector3 vec)
    {
        vec = default;
        if (node is not JsonObject obj)
            return false;
        if (obj["x"] is null || obj["y"] is null || obj["z"] is null)
            return false;
        try
        {
            var x = obj["x"]!.GetValue<float>();
            var y = obj["y"]!.GetValue<float>();
            var z = obj["z"]!.GetValue<float>();
            if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z))
                return false;
            vec = new Vector3(x, y, z);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void WriteVec3(JsonObject obj, Vector3 v)
    {
        obj["x"] = MathF.Round(v.X, 3);
        obj["y"] = MathF.Round(v.Y, 3);
        obj["z"] = MathF.Round(v.Z, 3);
    }

    private static HashSet<FixConfidenceTier> ParseApplyTiers(string? raw, bool fixMode)
    {
        var set = new HashSet<FixConfidenceTier>();
        if (string.IsNullOrWhiteSpace(raw))
        {
            if (fixMode)
                set.Add(FixConfidenceTier.HighConfidenceVertical);
            return set;
        }

        foreach (var part in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!Enum.TryParse<FixConfidenceTier>(part, ignoreCase: true, out var tier)
                || tier is FixConfidenceTier.None or FixConfidenceTier.NeedsManualReview)
                throw new ArgumentException($"Invalid --apply-tier value: '{part}'. Expected HighConfidenceVertical and/or HighConfidenceSmallHorizontal.");
            set.Add(tier);
        }
        return set;
    }

    private static HashSet<string> ParseDutyFilters(string? raw)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(raw))
            return set;
        foreach (var part in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            set.Add(part);
        return set;
    }

    private static float ComputePercentile(List<float> values, float percentile)
    {
        if (values.Count == 0)
            return 0f;
        var sorted = values.OrderBy(static x => x).ToList();
        var idx = (int)Math.Clamp(Math.Round((sorted.Count - 1) * percentile), 0, sorted.Count - 1);
        return sorted[idx];
    }

    private static string? FindGitRepoRoot(string startDir)
    {
        var cur = new DirectoryInfo(startDir);
        while (cur is not null)
        {
            if (Directory.Exists(Path.Combine(cur.FullName, ".git")) || File.Exists(Path.Combine(cur.FullName, ".git")))
                return cur.FullName;
            cur = cur.Parent;
        }
        return null;
    }

    private static JsonObject? TryGitShowJson(string repoRoot, string spec)
    {
        try
        {
            var psi = new ProcessStartInfo("git")
            {
                WorkingDirectory = repoRoot,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            psi.ArgumentList.Add("show");
            psi.ArgumentList.Add(spec);
            using var p = Process.Start(psi);
            if (p is null) return null;
            var stdout = p.StandardOutput.ReadToEnd();
            p.WaitForExit(10000);
            if (p.ExitCode != 0 || string.IsNullOrWhiteSpace(stdout))
                return null;
            return JsonNode.Parse(stdout)?.AsObject();
        }
        catch
        {
            return null;
        }
    }

    private static string BuildMarkdownReport(FlowGroundingAuditReportDto r)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# DutyFlow Grounding Audit Report");
        sb.AppendLine();
        sb.AppendLine($"- Generated: `{r.GeneratedAtUtc}`");
        sb.AppendLine($"- GameDir: `{r.GameDir}`");
        sb.AppendLine($"- DataDir: `{r.DataDir}`");
        sb.AppendLine($"- Mode: `{(r.FixApplied ? $"FIX ({r.ApplyTier})" : "DRY-RUN AUDIT")}`");
        sb.AppendLine($"- Elapsed: `{r.ElapsedSeconds:F2}s`");
        sb.AppendLine();

        sb.AppendLine("## Global Metrics");
        sb.AppendLine();
        sb.AppendLine("| Metric | Value |");
        sb.AppendLine("|---|---|");
        sb.AppendLine($"| Duties Audited | **{r.TotalDutiesAudited}** ({r.DutiesWithAnomalies} with anomalies) |");
        sb.AppendLine($"| Node Positions Audited | **{r.TotalNodePositionsAudited}** |");
        sb.AppendLine($"| Total Points Audited (pos + wp + expectedDest) | **{r.TotalAllPointsAudited}** |");
        sb.AppendLine($"| Median \\|ΔY\\| (all nodes) | **`{r.MedianAbsDeltaYAllNodes:F4}y`** (gate ≤ 0.15y) |");
        sb.AppendLine($"| P90 / P95 \\|ΔY\\| (all nodes) | `{r.P90AbsDeltaYAllNodes:F3}y` / `{r.P95AbsDeltaYAllNodes:F3}y` |");
        sb.AppendLine($"| Total Anomalies | **{r.TotalAnomalies}** |");
        sb.AppendLine($"| Applied Fixes | **{r.TotalAppliedFixes}** |");
        sb.AppendLine();

        if (r.Benchmarks.Count > 0)
        {
            sb.AppendLine("## Mandatory Benchmarks");
            sb.AppendLine();
            sb.AppendLine("| Benchmark | Status | Summary |");
            sb.AppendLine("|---|---|---|");
            foreach (var b in r.Benchmarks)
                sb.AppendLine($"| `{b.Name}` | **{(b.Passed ? "PASS" : "FAIL")}** | {b.Summary} |");
            sb.AppendLine();
        }

        sb.AppendLine("## Anomalies by Category");
        sb.AppendLine();
        sb.AppendLine("| Category | Count |");
        sb.AppendLine("|---|---|");
        foreach (var kv in r.AnomaliesByCategory)
            sb.AppendLine($"| `{kv.Key}` | {kv.Value} |");
        sb.AppendLine();

        sb.AppendLine("## Anomalies by Confidence Tier");
        sb.AppendLine();
        sb.AppendLine("| Tier | Count |");
        sb.AppendLine("|---|---|");
        foreach (var kv in r.AnomaliesByTier)
            sb.AppendLine($"| `{kv.Key}` | {kv.Value} |");
        sb.AppendLine();

        sb.AppendLine("## Per-Duty Summary (Duties with Anomalies)");
        sb.AppendLine();
        sb.AppendLine("| Duty | T | Tris | ListPcb | Tera | Pts | Anom | Vert | SmallH | Manual | Seg | BossInset | Recovery | Med \\|ΔY\\| |");
        sb.AppendLine("|---|---:|---:|:---:|:---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var d in r.Duties.Where(static x => x.AnomalyCount > 0).OrderByDescending(static x => x.AnomalyCount).ThenBy(static x => x.DutyKey))
        {
            var med = d.MedianAbsDeltaY.HasValue ? $"{d.MedianAbsDeltaY.Value:F3}y" : "n/a";
            sb.AppendLine($"| `{d.DutyKey}` | {d.TerritoryId} | {d.Collision.TriangleCount:N0} | {(d.Collision.HasListPcb ? "Y" : "N")} | {(d.Collision.HasTerrainTera ? "Y" : "N")} | {d.AuditedPointCount} | **{d.AnomalyCount}** | {d.HighConfidenceVerticalCount} | {d.HighConfidenceSmallHorizontalCount} | {d.NeedsManualReviewCount} | {d.SegmentDiscontinuityCount} | {d.BossArenaInsetAnomalyCount} | {d.RecoveryAnomalyCount} | {med} |");
        }
        sb.AppendLine();

        sb.AppendLine("## Clean Duties (0 Anomalies)");
        sb.AppendLine();
        var clean = r.Duties.Where(static x => x.AnomalyCount == 0).Select(static x => $"`{x.DutyKey}`").ToList();
        sb.AppendLine(clean.Count == 0 ? "_None_" : string.Join(", ", clean));
        sb.AppendLine();

        return sb.ToString();
    }
}
