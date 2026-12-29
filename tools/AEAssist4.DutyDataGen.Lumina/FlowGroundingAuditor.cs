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

    private static (DutyAuditSummaryDto Summary, List<FlowAnomalyDto> Anomalies, List<float> NodeAbsDys, bool Modified) AuditSingleFlow(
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
        }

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
        sb.AppendLine("| Duty | T | Tris | ListPcb | Tera | Pts | Anom | Vert | SmallH | Manual | Seg | Med \\|ΔY\\| |");
        sb.AppendLine("|---|---:|---:|:---:|:---:|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var d in r.Duties.Where(static x => x.AnomalyCount > 0).OrderByDescending(static x => x.AnomalyCount).ThenBy(static x => x.DutyKey))
        {
            var med = d.MedianAbsDeltaY.HasValue ? $"{d.MedianAbsDeltaY.Value:F3}y" : "n/a";
            sb.AppendLine($"| `{d.DutyKey}` | {d.TerritoryId} | {d.Collision.TriangleCount:N0} | {(d.Collision.HasListPcb ? "Y" : "N")} | {(d.Collision.HasTerrainTera ? "Y" : "N")} | {d.AuditedPointCount} | **{d.AnomalyCount}** | {d.HighConfidenceVerticalCount} | {d.HighConfidenceSmallHorizontalCount} | {d.NeedsManualReviewCount} | {d.SegmentDiscontinuityCount} | {med} |");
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
