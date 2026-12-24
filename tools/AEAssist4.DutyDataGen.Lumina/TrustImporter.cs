using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Lumina;
using Lumina.Data;
using Lumina.Data.Parsing.Layer;
using Lumina.Excel;
using Lumina.Excel.Sheets;
using static AEAssist4.DutyDataGen.Lumina.Program;

namespace AEAssist4.DutyDataGen.Lumina;

/// <summary>
/// Converts legacy TrustConfig JSON files listed in trustconfig-audit.json into validated
/// DutyFlowDocument v1 JSON files enriched with Lumina LGB anchors and mechanics metadata.
/// </summary>
internal static partial class TrustImporter
{
    private const float MaxSplitHorizY = 100f;
    private const float MaxHardJumpHorizY = 120f;
    private const float SteepElevationThresholdY = 15f;
    private const float DuplicateInteractHorizY = 5.5f;
    private const float DuplicateInteractDeltaY = 5.0f;
    private const float FindNearestRadiusY = 15.0f;
    private const float EntranceMatchHorizY = 55.0f;
    private const float ReturnTargetHorizY = 55.0f;
    private const float SameFloorToleranceY = 10.0f;

    // Chinese & English classification tokens (ASCII-safe \u escapes).
    private static readonly string[] HighAltitudeOrTeleportRemarks =
    [
        "\u9ad8\u7a7a\u7275\u5f15", // 高空牵引
        "\u77ac\u79fb"              // 瞬移
    ];
    private static readonly string[] NpcPullResetRemarks =
    [
        "\u521d\u59cb",             // 初始
        "\u62c9\u626f"              // 拉扯
    ];
    private static readonly string[] ChestTokens = ["\u5b9d\u7bb1", "Chest", "Coffer"];
    private static readonly string[] NpcNameTokens = ["\u54e5\u5e03\u6797", "Goblin", "Pathfinder"];
    private static readonly string[] LiftTokens = ["\u5347\u964d", "\u7535\u68af", "Lift", "Elevator"];
    private static readonly string[] PortalTokens =
    [
        "\u4f20\u9001", "\u9b54\u6cd5\u9635", "\u9b54\u529b\u7684\u5954\u6d41", "\u9b54\u529b\u5954\u6d41",
        "\u626d\u66f2\u7a7a\u95f4", "Portal", "Teleporter", "Aetherial Flow", "Flow", "Distortion", "Waypoint"
    ];
    private static readonly string[] DoorTokens = ["\u95e8", "\u95f8", "\u7ed3\u754c", "Door", "Gate", "Barrier", "Seal"];
    private static readonly string[] LeverTokens =
    [
        "\u5f00\u5173", "\u62c9\u6746", "\u7ec8\u7aef", "\u88c5\u7f6e", "\u63a7\u5236",
        "Lever", "Switch", "Terminal", "Console", "Mechanism", "Detonator", "Device"
    ];

    // Cross-language hints when English Excel sheets are unavailable in CN client data.
    private static readonly Dictionary<string, string[]> EnglishNameAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Control Terminal"] = ["\u9b54\u5bfc\u7ec8\u7aef", "\u63a7\u5236\u7ec8\u7aef", "\u7ec8\u7aef", "Terminal"],
        ["Earthy Portal"] = ["\u4f20\u9001", "\u5730\u7075", "\u9b54\u6cd5\u9635", "Portal"]
    };

    private static readonly JsonSerializerOptions AuditReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static int Run(Dictionary<string, string> opts)
    {
        var gameDir = Program.RequireOption(opts, "game");
        var dataDir = Program.RequireOption(opts, "data");
        var trustDir = Program.RequireOption(opts, "trust-dir");
        var auditPath = Program.RequireOption(opts, "audit");
        var reportPath = opts.GetValueOrDefault("report") ?? Path.Combine("artifacts", "handoff", "import-trust-report.json");

        if (!File.Exists(auditPath))
            throw new FileNotFoundException($"Audit file not found: {auditPath}");
        if (!Directory.Exists(trustDir))
            throw new DirectoryNotFoundException($"TrustConfig directory not found: {trustDir}");

        var audit = JsonSerializer.Deserialize<TrustAuditDocument>(File.ReadAllText(auditPath), AuditReadOptions)
            ?? throw new InvalidOperationException($"Failed to deserialize audit JSON: {auditPath}");

        var gameData = Program.OpenGameData(gameDir);
        var dawnByTerr = Program.LoadDawnEntries(gameData)
            .GroupBy(e => e.TerritoryId)
            .ToDictionary(g => g.Key, g => g.First());
        var terrSheet = gameData.GetExcelSheet<TerritoryType>();
        var cfcSheet = gameData.GetExcelSheet<ContentFinderCondition>();
        var eobjNameZh = gameData.GetExcelSheet<EObjName>()!;
        var eobjNameEn = TryGetExcelSheet<EObjName>(gameData, Language.English);
        var eobjSheet = gameData.GetExcelSheet<EObj>()!;
        var enpcResZh = TryGetExcelSheet<ENpcResident>(gameData, Language.ChineseSimplified);
        var enpcResEn = TryGetExcelSheet<ENpcResident>(gameData, Language.English);

        var metaByTerr = LoadDutyMetadata(dataDir);
        var flowsDir = Path.Combine(dataDir, "flows");
        Directory.CreateDirectory(flowsDir);

        var report = new ImportTrustReport
        {
            GeneratedAtUtc = DateTime.UtcNow.ToString("O"),
            AuditPath = auditPath.Replace('\\', '/'),
            TrustDir = trustDir.Replace('\\', '/'),
            TotalAuditDuties = audit.Duties.Count
        };

        Console.WriteLine($"[import-trust] Loaded audit with {audit.Duties.Count} duties (EN EObjName={(eobjNameEn is not null ? "yes" : "no")}, ENpcResident={(enpcResZh is not null ? "yes" : "no")}).");

        foreach (var duty in audit.Duties)
        {
            var outFile = Path.Combine(flowsDir, $"{duty.TerritoryId}.flow.json");
            var existedBefore = File.Exists(outFile);
            var dutyReport = new ImportTrustDutyReport
            {
                TerritoryId = duty.TerritoryId,
                ContentFinderConditionId = duty.ContentFinderConditionId,
                DutyKey = duty.DutyKey,
                DisplayName = !string.IsNullOrWhiteSpace(duty.DutyKey) ? duty.DutyKey : $"duty_{duty.TerritoryId}",
                MinLevel = duty.MinLevel,
                PrimaryTrustFile = duty.PrimaryTrustFile,
                OutputFile = $"flows/{duty.TerritoryId}.flow.json"
            };
            report.Duties.Add(dutyReport);

            // Requirement 1: Never overwrite preserved existing flows (e.g. hand-verified 1040.flow.json).
            if (duty.PreserveExisting && existedBefore)
            {
                var existingDoc = TryReadExistingFlow(outFile);
                dutyReport.Status = "preserved";
                dutyReport.NodeCount = existingDoc?.Nodes.Count ?? 0;
                dutyReport.BossCount = existingDoc?.Nodes.Count(n => n.Kind == "BossArena") ?? 0;
                dutyReport.BossWithDataIdCount = existingDoc?.Nodes.Count(n => n.Kind == "BossArena" && (n.PrimaryBossDataId ?? 0u) > 0u) ?? 0;
                dutyReport.WarpCount = existingDoc?.Nodes.Count(FlowSelfValidator.IsWarpNode) ?? 0;
                dutyReport.InteractableCount = existingDoc?.Nodes.Count(n => n.Kind == "Interactable") ?? 0;
                if (existingDoc is not null)
                {
                    var issues = FlowSelfValidator.Validate(existingDoc, steepOnlyElevationWarning: true);
                    dutyReport.Errors.AddRange(issues.Where(i => i.IsError).Select(i => $"{i.Code}({i.NodeId}): {i.Message}"));
                    dutyReport.Warnings.AddRange(issues.Where(i => !i.IsError).Select(i => $"{i.Code}({i.NodeId}): {i.Message}"));
                    dutyReport.ErrorCount = dutyReport.Errors.Count;
                    dutyReport.WarningCount = dutyReport.Warnings.Count;
                }
                dutyReport.Notes.Add("Preserved existing flow per audit preserveExisting=true.");
                report.PreservedCount++;
                report.TotalErrors += dutyReport.ErrorCount;
                report.TotalWarnings += dutyReport.WarningCount;
                Console.WriteLine($"  KEEP  T={duty.TerritoryId,4} C={duty.ContentFinderConditionId,4} nodes={dutyReport.NodeCount,2} {duty.DutyKey}");
                continue;
            }

            try
            {
                var trustFilePath = ResolveTrustFilePath(trustDir, duty.PrimaryTrustFile);
                if (trustFilePath is null)
                {
                    dutyReport.Status = "failed";
                    dutyReport.Errors.Add($"TrustConfig file not found: {duty.PrimaryTrustFile}");
                    dutyReport.ErrorCount = 1;
                    report.FailedCount++;
                    report.TotalErrors++;
                    Console.WriteLine($"  FAIL  T={duty.TerritoryId,4} missing trust file: {duty.PrimaryTrustFile}");
                    continue;
                }

                var rawText = File.ReadAllText(trustFilePath).TrimStart('\uFEFF');
                var trustCfg = JsonSerializer.Deserialize<TrustConfigFile>(rawText, AuditReadOptions);
                if (trustCfg is null || trustCfg.AllSteps.Count == 0)
                {
                    dutyReport.Status = "failed";
                    dutyReport.Errors.Add($"TrustConfig file empty or invalid: {duty.PrimaryTrustFile}");
                    dutyReport.ErrorCount = 1;
                    report.FailedCount++;
                    report.TotalErrors++;
                    Console.WriteLine($"  FAIL  T={duty.TerritoryId,4} empty trust file: {duty.PrimaryTrustFile}");
                    continue;
                }

                dutyReport.RawStepCount = trustCfg.AllSteps.Count;

                // Resolve authoritative metadata & Lumina LGB path.
                metaByTerr.TryGetValue(duty.TerritoryId, out var meta);
                dawnByTerr.TryGetValue(duty.TerritoryId, out var dawn);
                var bgPath = ResolveBgPath(dawn, terrSheet, duty.TerritoryId);
                var lgbCtx = LoadLgbContext(gameData, bgPath, eobjNameZh, eobjNameEn, eobjSheet, enpcResZh, enpcResEn);
                var mechStages = LoadMechanicsStages(dataDir, meta?.MechanicsFile);
                var existingFlow = existedBefore ? TryReadExistingFlow(outFile) : null;

                var cfcId = duty.ContentFinderConditionId != 0 ? duty.ContentFinderConditionId
                    : (meta?.ContentFinderConditionId ?? dawn?.ContentFinderConditionId ?? 0u);
                var minLevel = duty.MinLevel > 0 ? duty.MinLevel
                    : (dawn?.MinLevel ?? (cfcId > 0 && cfcSheet is not null && cfcSheet.TryGetRow(cfcId, out var cfcRow) ? cfcRow.ClassJobLevelRequired : 1));
                var partySize = duty.PartySize > 0 ? duty.PartySize : (meta?.PartySize ?? dawn?.PartySize ?? 4);
                var dutyKey = !string.IsNullOrWhiteSpace(duty.DutyKey) ? duty.DutyKey : (meta?.DutyKey ?? $"d_{duty.TerritoryId}");
                var supportsTrust = duty.SupportsTrust || (dawn?.SupportsTrust ?? false);
                var supportsDutySupport = duty.SupportsDutySupport || dawn is not null;

                var doc = BuildFlowDocument(
                    duty,
                    dutyKey,
                    cfcId,
                    Math.Clamp(minLevel, 1, 100),
                    Math.Clamp(partySize, 1, 24),
                    supportsTrust,
                    supportsDutySupport,
                    trustCfg,
                    lgbCtx,
                    meta,
                    mechStages,
                    existingFlow,
                    dutyReport);

                // Validate strictly with steep-only elevation warnings.
                var validation = FlowSelfValidator.Validate(doc, steepOnlyElevationWarning: true);
                dutyReport.Errors.AddRange(validation.Where(i => i.IsError).Select(i => $"{i.Code}({i.NodeId}): {i.Message}"));
                dutyReport.Warnings.AddRange(validation.Where(i => !i.IsError).Select(i => $"{i.Code}({i.NodeId}): {i.Message}"));
                dutyReport.ErrorCount = dutyReport.Errors.Count;
                dutyReport.WarningCount = dutyReport.Warnings.Count;
                dutyReport.NodeCount = doc.Nodes.Count;
                dutyReport.BossCount = doc.Nodes.Count(n => n.Kind == "BossArena");
                dutyReport.BossWithDataIdCount = doc.Nodes.Count(n => n.Kind == "BossArena" && (n.PrimaryBossDataId ?? 0u) > 0u);
                dutyReport.WarpCount = doc.Nodes.Count(FlowSelfValidator.IsWarpNode);
                dutyReport.InteractableCount = doc.Nodes.Count(n => n.Kind == "Interactable");
                dutyReport.UnresolvedInteractableCount = dutyReport.UnresolvedInteractables.Count;

                // Always write valid docs (and still write invalid ones? No, refuse to write broken JSON with errors).
                if (dutyReport.ErrorCount > 0)
                {
                    dutyReport.Status = "failed";
                    report.FailedCount++;
                    Console.WriteLine($"  FAIL  T={duty.TerritoryId,4} C={cfcId,4} err={dutyReport.ErrorCount} warn={dutyReport.WarningCount} {dutyKey}: {dutyReport.Errors[0]}");
                }
                else
                {
                    var json = JsonSerializer.Serialize(doc, FlowJsonOptions.Write);
                    File.WriteAllText(outFile, json, FlowJsonOptions.Utf8NoBom);
                    dutyReport.Status = existedBefore ? "updated" : "generated";
                    if (existedBefore) report.UpdatedCount++;
                    else report.GeneratedCount++;
                    Console.WriteLine($"  {(existedBefore ? "UPD  " : "NEW  ")} T={duty.TerritoryId,4} C={cfcId,4} nodes={dutyReport.NodeCount,2} boss={dutyReport.BossCount} warp={dutyReport.WarpCount} int={dutyReport.InteractableCount}(unres={dutyReport.UnresolvedInteractableCount}) warn={dutyReport.WarningCount} {(dutyReport.ShortRouteMerged ? "[LGB] " : "")}{dutyKey}");
                }

                report.TotalErrors += dutyReport.ErrorCount;
                report.TotalWarnings += dutyReport.WarningCount;
                report.TotalUnresolvedInteractables += dutyReport.UnresolvedInteractableCount;
                report.TotalScriptStepsSkipped += dutyReport.SkippedScripts.Count;
                report.TotalOutliersDropped += dutyReport.DroppedOutliers.Count;
                report.TotalDuplicatesCollapsed += dutyReport.DuplicatesCollapsed;
            }
            catch (Exception ex)
            {
                dutyReport.Status = "failed";
                dutyReport.Errors.Add($"Exception: {ex.Message}");
                dutyReport.ErrorCount = 1;
                report.FailedCount++;
                report.TotalErrors++;
                Console.WriteLine($"  FAIL  T={duty.TerritoryId,4} EXCEPTION: {ex.Message}");
            }
        }

        var rDir = Path.GetDirectoryName(Path.GetFullPath(reportPath));
        if (!string.IsNullOrEmpty(rDir)) Directory.CreateDirectory(rDir);
        File.WriteAllText(reportPath, JsonSerializer.Serialize(report, FlowJsonOptions.Write), FlowJsonOptions.Utf8NoBom);

        Console.WriteLine($"[import-trust] Done: New={report.GeneratedCount}, Updated={report.UpdatedCount}, Preserved={report.PreservedCount}, Failed={report.FailedCount}, Errors={report.TotalErrors}, Warnings={report.TotalWarnings}, UnresolvedInt={report.TotalUnresolvedInteractables}, ScriptsSkipped={report.TotalScriptStepsSkipped}, OutliersDropped={report.TotalOutliersDropped}, DupCollapsed={report.TotalDuplicatesCollapsed}");
        Console.WriteLine($"[import-trust] Report written to {reportPath}");
        return report.FailedCount > 0 ? 1 : 0;
    }

    private static FlowDocumentDto BuildFlowDocument(
        TrustAuditDuty duty,
        string dutyKey,
        uint cfcId,
        int minLevel,
        int partySize,
        bool supportsTrust,
        bool supportsDutySupport,
        TrustConfigFile trustCfg,
        LgbContext lgb,
        DutyMetaRich? meta,
        List<MechStageInfo> mechStages,
        FlowDocumentDto? existingFlow,
        ImportTrustDutyReport report)
    {
        var isTrial = string.Equals(meta?.ContentType, "Trial", StringComparison.OrdinalIgnoreCase)
            || partySize == 8;

        // 1. Parse raw steps into typed internal list.
        var parsed = ParseSteps(trustCfg.AllSteps, report);

        // 2. Filter stray outliers, trailing FinishDungeon, and consecutive duplicate interactables.
        var cleaned = CleanSteps(parsed, lgb, report);
        report.CleanedStepCount = cleaned.Count;

        // 3. Build unified LGB + existing-flow path graph for short-route merging & gap bridging.
        var graph = BuildStitchGraph(lgb, existingFlow);

        var isShortRoute = !isTrial && (duty.ShortRouteNeedsLgbMerge || cleaned.Count <= 9);
        if (isShortRoute)
        {
            report.ShortRouteMerged = true;
            report.Notes.Add($"Short route merge active (auditFlag={duty.ShortRouteNeedsLgbMerge}, cleanedSteps={cleaned.Count}).");
        }

        // 4. Emit ordered FlowNodeDto list from cleaned steps (collapsing transit waypoints, resolving interactables/bosses/warps).
        var nodes = new List<FlowNodeDto>();
        var pendingWaypoints = new List<Vector3>();
        var usedMechStages = new HashSet<int>();
        var bossCount = 0;
        var stepSeq = 0;
        var lastBossIndexInCleaned = cleaned.FindLastIndex(s => s.ActionType == 5);
        var hasPendingCutscene = false;
        Vector3? pendingCutscenePos = null;
        var pendingWaitForParty = false;
        var pendingBossAnchorPos = (Vector3?)null;

        // If short route starts far from verified dungeon entrance, bridge entrance -> step[0].
        if (isShortRoute && cleaned.Count > 0 && lgb.VerifiedEntrance is { } entrance)
        {
            var firstPos = cleaned[0].Pos;
            var distToEntrance = HorizDist(entrance, firstPos);
            if (distToEntrance > 60f)
            {
                var bridge = StitchPathAnchors(graph, entrance, firstPos, allowWarps: true);
                if (bridge is { Count: >= 2 })
                {
                    EmitStitchedSegment(nodes, bridge, isStartBridge: true, ref stepSeq);
                    report.Notes.Add($"Prepended LGB entrance bridge ({bridge.Count} anchors, {distToEntrance:F0}y from step 0).");
                }
            }
        }

        for (var i = 0; i < cleaned.Count; i++)
        {
            var step = cleaned[i];
            var nextReal = FindNextRealStep(cleaned, i + 1);
            var isBeforeBoss = nextReal is { ActionType: 5 };

            // Determine whether this step is a pure transit waypoint.
            if (IsTransitStep(step, isBeforeBoss))
            {
                if (step.ActionType == 3)
                {
                    // Keep cutscene trigger pos so if the next step jumps across areas we emit Transition here.
                    hasPendingCutscene = true;
                    pendingCutscenePos = step.Pos;
                    if (isBeforeBoss)
                        pendingWaitForParty = true;
                }
                else if (step.ActionType == 6)
                {
                    if (isBeforeBoss)
                    {
                        pendingWaitForParty = true;
                        pendingBossAnchorPos = step.Pos;
                    }
                    else
                    {
                        pendingWaypoints.Add(step.Pos);
                    }
                }
                else
                {
                    pendingWaypoints.Add(step.Pos);
                }
                continue;
            }

            // Type 6 WaitForNpc standalone (not before a boss).
            if (step.ActionType == 6)
            {
                var prevPos = nodes.Count > 0 ? GetExitPos(nodes[^1]) : (Vector3?)null;
                if (prevPos is { } pp && Vector3.Distance(pp, step.Pos) < 6f)
                    continue; // Redundant wait right on top of previous node.

                pendingWaypoints.Add(step.Pos);
                continue;
            }

            // Type 1 Wait > 2s.
            if (step.ActionType == 1)
            {
                if (isBeforeBoss)
                {
                    pendingWaitForParty = true;
                    if (Vector3.Distance(step.Pos, nextReal!.Pos) > 8f)
                        pendingWaypoints.Add(step.Pos);
                    continue;
                }

                // Short standalone wait with safe WaitCondition=None (never stalls engine).
                var waitSec = Math.Clamp(step.TimeInSec > 0f ? step.TimeInSec : 3f, 2f, 10f);
                var waitPos = step.Pos;
                FlushWaypointsAndBridge(nodes, pendingWaypoints, waitPos, graph, lgb, hasPendingCutscene, pendingCutscenePos, isShortRoute, ref stepSeq);
                hasPendingCutscene = false;
                pendingCutscenePos = null;

                nodes.Add(new FlowNodeDto
                {
                    Id = $"wait_{++stepSeq}",
                    Kind = "Wait",
                    Position = Program.ToVec(waitPos),
                    ToleranceYalms = 2.5f,
                    WaitCondition = "None",
                    WaitThreshold = 0f,
                    WaitTimeoutSec = MathF.Round(waitSec, 1)
                });
                continue;
            }

            // Type 2 (BattleWithMonster) or Type 8 (WaitBattleCreate).
            if (step.ActionType is 2 or 8)
            {
                if (step.ActionType == 8 && isBeforeBoss)
                {
                    pendingWaitForParty = true;
                    if (Vector3.Distance(step.Pos, nextReal!.Pos) > 6f)
                        pendingWaypoints.Add(step.Pos);
                    continue;
                }

                var clearRadius = step.ActionType == 8
                    ? Math.Clamp(step.Distance > 0f ? step.Distance : 20f, 15f, 35f)
                    : 18f;

                var targetPos = step.Pos;
                // Bridge any jump > 100y or steep ΔY before adding this PullAnchor.
                BridgeFromPreviousIfNeeded(nodes, ref pendingWaypoints, targetPos, graph, lgb, ref hasPendingCutscene, ref pendingCutscenePos, isShortRoute, ref stepSeq);

                var pullWps = BuildSanitizedWaypoints(nodes.Count > 0 ? GetExitPos(nodes[^1]) : (Vector3?)null, pendingWaypoints, targetPos, out var extraSplitNodes, ref stepSeq);
                nodes.AddRange(extraSplitNodes);
                pendingWaypoints.Clear();

                // Merge with immediately preceding pure transit PullAnchor if super close (< 4y) and no warp between.
                if (nodes.Count > 0 && nodes[^1].Kind == "PullAnchor" && Vector3.Distance(nodes[^1].Position.ToVector3(), targetPos) < 4f)
                {
                    if (pullWps.Count > 0)
                    {
                        nodes[^1].Waypoints ??= [];
                        nodes[^1].Waypoints!.AddRange(pullWps);
                    }
                    nodes[^1].ClearRadiusYalms = MathF.Max(nodes[^1].ClearRadiusYalms ?? 18f, clearRadius);
                    continue;
                }

                nodes.Add(new FlowNodeDto
                {
                    Id = $"pull_{++stepSeq}",
                    Kind = "PullAnchor",
                    Position = Program.ToVec(targetPos),
                    ToleranceYalms = 2.5f,
                    Waypoints = pullWps.Count > 0 ? pullWps : null,
                    ClearRadiusYalms = MathF.Round(clearRadius, 1),
                    PullPolicy = "NpcTankLead"
                });
                continue;
            }

            // Type 4 (InteractWithUnit).
            if (step.ActionType == 4)
            {
                var resolved = ResolveInteractable(step, lgb);
                var nodePos = resolved.AnchorPos;

                // Flush waypoints and bridge from previous node to interactable position.
                FlushWaypointsAndBridge(nodes, pendingWaypoints, nodePos, graph, lgb, hasPendingCutscene, pendingCutscenePos, isShortRoute, ref stepSeq);
                hasPendingCutscene = false;
                pendingCutscenePos = null;

                var isPortalOrLift = resolved.Kind is "Portal" or "Lift" or "Shortcut";
                var nodeId = $"{SanitizeInteractId(resolved.Kind, resolved.UnitName)}_{++stepSeq}";

                // For Shortcut EObj (2000700) emit Kind="Shortcut"; for Portal/Lift emit Kind="Interactable" with InteractableKind.
                var dto = new FlowNodeDto
                {
                    Id = nodeId,
                    Kind = resolved.Kind == "Shortcut" ? "Shortcut" : "Interactable",
                    Label = !string.IsNullOrWhiteSpace(resolved.DisplayLabel) ? resolved.DisplayLabel : null,
                    Position = Program.ToVec(nodePos),
                    ToleranceYalms = 2.5f,
                    DataId = resolved.BaseId,
                    InteractableKind = resolved.Kind,
                    RequiresYesNo = step.NeedYes,
                    AllowInCombat = resolved.Kind == "Shortcut" ? null : false,
                    MaxInteractDistanceYalms = 3.5f,
                    SearchRadiusYalms = resolved.Kind == "Chest" ? 15f : 15f,
                    InteractTimeoutSec = resolved.Kind == "Shortcut" ? null : 15f
                };

                if (isPortalOrLift)
                {
                    dto.TransitionMinDisplacementYalms = 12f;
                    dto.TransitionTimeoutSec = 20f;
                    // ExpectedDestination is finalized in post-pass from next node (or LGB warp target).
                    if (resolved.WarpLanding is { } landing)
                        dto.ExpectedDestination = Program.ToVec(landing);
                }

                if (resolved.BaseId == 0u)
                {
                    report.UnresolvedInteractables.Add(new UnresolvedInteractableEntry(
                        step.RawIndex,
                        dto.Id,
                        resolved.UnitName,
                        resolved.Kind,
                        step.FindNearestObject,
                        dto.Position,
                        resolved.FailReason));
                }

                nodes.Add(dto);
                continue;
            }

            // Type 5 (AgainstBoss).
            if (step.ActionType == 5)
            {
                bossCount++;
                var bossAreaPos = ResolveBossCenterAndBounds(step, mechStages, usedMechStages, lgb, nodes, meta, out var bossKey, out var arenaBounds, out var matchedStage);
                if (string.IsNullOrEmpty(bossKey))
                    bossKey = $"{dutyKey}_b{bossCount}";

                // If previous node was on a non-zero floor and boss center Y is still 0, inherit real Y!
                if (MathF.Abs(bossAreaPos.Y) <= 0.01f && nodes.Count > 0)
                {
                    var prevExit = GetExitPos(nodes[^1]);
                    if (MathF.Abs(prevExit.Y) > 5f)
                    {
                        var nearLgbY = FindNearestLgbElevation(lgb, bossAreaPos, 45f);
                        var fixedY = nearLgbY ?? prevExit.Y;
                        bossAreaPos = new Vector3(bossAreaPos.X, fixedY, bossAreaPos.Z);
                        arenaBounds.Center = new Vec3Dto(arenaBounds.Center.X, fixedY, arenaBounds.Center.Z);
                    }
                }

                // Preserve PrimaryBossDataId from existing flow if matching bossKey or within 35y.
                var bossDataId = FindExistingBossDataId(existingFlow, bossKey, bossAreaPos);

                // If we had a pendingWaitForParty pos before boss that's near the arena entrance, use it as waypoint.
                if (pendingBossAnchorPos is { } wbPos && Vector3.Distance(wbPos, bossAreaPos) > 8f && HorizDist(wbPos, bossAreaPos) < 60f)
                {
                    pendingWaypoints.Add(wbPos);
                }

                FlushWaypointsAndBridge(nodes, pendingWaypoints, bossAreaPos, graph, lgb, hasPendingCutscene, pendingCutscenePos, isShortRoute, ref stepSeq);
                hasPendingCutscene = false;
                pendingCutscenePos = null;

                var waitForParty = pendingWaitForParty || step.WaitTimeInSec > 0f;
                pendingWaitForParty = false;
                pendingBossAnchorPos = null;

                // Use TrustConfig's approach pos only if inside/near arena and safer? Actually arena center (bossAreaPos) or step.Pos if step.Pos is inside bounds.
                var engagePos = bossAreaPos;
                if (HorizDist(step.Pos, bossAreaPos) <= 25f && MathF.Abs(step.Pos.Y - bossAreaPos.Y) <= 8f)
                    engagePos = new Vector3(step.Pos.X, bossAreaPos.Y, step.Pos.Z);

                nodes.Add(new FlowNodeDto
                {
                    Id = $"boss_{bossCount}_{Program.SanitizeId(bossKey)}",
                    Kind = "BossArena",
                    Position = Program.ToVec(engagePos),
                    ToleranceYalms = 3f,
                    BossKey = bossKey,
                    PrimaryBossDataId = bossDataId,
                    ArenaBounds = arenaBounds,
                    WaitForParty = waitForParty,
                    PartyGatherDistanceYalms = 18f
                });
                continue;
            }
        }

        // Flush any remaining waypoints only if there was NO boss arena after them or they are before the last boss.
        if (pendingWaypoints.Count > 0 && lastBossIndexInCleaned < 0)
        {
            var last = pendingWaypoints[^1];
            pendingWaypoints.RemoveAt(pendingWaypoints.Count - 1);
            var wps = BuildSanitizedWaypoints(nodes.Count > 0 ? GetExitPos(nodes[^1]) : (Vector3?)null, pendingWaypoints, last, out var extraSplit, ref stepSeq);
            nodes.AddRange(extraSplit);
            nodes.Add(new FlowNodeDto
            {
                Id = $"pull_{++stepSeq}",
                Kind = "PullAnchor",
                Position = Program.ToVec(last),
                ToleranceYalms = 2.5f,
                Waypoints = wps.Count > 0 ? wps : null,
                ClearRadiusYalms = 18f,
                PullPolicy = "NpcTankLead"
            });
        }

        // 5. Short-route boss completeness: promote PullAnchors matching unclaimed mechanics boss arenas, and log any still missing.
        if (isShortRoute && mechStages.Count > bossCount)
        {
            for (var i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                if (n.Kind != "PullAnchor") continue;
                var nPos = n.Position.ToVector3();
                for (var s = 0; s < mechStages.Count; s++)
                {
                    if (usedMechStages.Contains(s)) continue;
                    var st = mechStages[s];
                    if (st.Arena is not { } ar) continue;
                    if (MathF.Abs(ar.CenterX) < 0.1f && MathF.Abs(ar.CenterZ) < 0.1f) continue;
                    var dist = HorizDist(nPos, new Vector3(ar.CenterX, 0f, ar.CenterZ));
                    if (dist <= 28f)
                    {
                        usedMechStages.Add(s);
                        bossCount++;
                        var bPos = new Vector3(ar.CenterX, nPos.Y, ar.CenterZ);
                        nodes[i] = new FlowNodeDto
                        {
                            Id = $"boss_{bossCount}_{Program.SanitizeId(st.StageId)}",
                            Kind = "BossArena",
                            Position = Program.ToVec(bPos),
                            ToleranceYalms = 3f,
                            BossKey = st.StageId,
                            PrimaryBossDataId = FindExistingBossDataId(existingFlow, st.StageId, bPos),
                            ArenaBounds = Program.ToFlowArena(ar, nPos.Y),
                            WaitForParty = true,
                            PartyGatherDistanceYalms = 18f
                        };
                        report.Notes.Add($"Promoted PullAnchor '{n.Id}' to BossArena '{st.StageId}' (dist={dist:F1}y).");
                        break;
                    }
                }
            }
        }

        if (isShortRoute && (lgb.BossClusters.Count > bossCount || mechStages.Count > bossCount))
        {
            var missingStages = mechStages
                .Where((_, idx) => !usedMechStages.Contains(idx))
                .Select(s => s.StageId)
                .ToList();
            if (missingStages.Count > 0)
                report.Notes.Add($"Short route still missing mechanics boss stage(s): {string.Join(", ", missingStages)} (Trust={bossCount}, LGB={lgb.BossClusters.Count}, Mech={mechStages.Count}).");
            else if (lgb.BossClusters.Count > bossCount)
                report.Notes.Add($"LGB detected {lgb.BossClusters.Count} boss cluster(s) not explicitly in TrustConfig (Trust={bossCount}).");
        }

        // 6. Post-pass: guarantee every warp node has ExpectedDestination, split any remaining >100y non-warp hops, and verify elevations.
        FinalizeWarpsAndSplits(nodes, graph, lgb, ref stepSeq, report);

        // 7. Ensure nodes list is non-empty.
        if (nodes.Count == 0 && cleaned.Count > 0)
        {
            nodes.Add(new FlowNodeDto
            {
                Id = "anchor_1",
                Kind = isTrial ? "BossArena" : "PullAnchor",
                Position = Program.ToVec(cleaned[0].Pos),
                ToleranceYalms = isTrial ? 3f : 2.5f,
                BossKey = isTrial ? dutyKey : null,
                PrimaryBossDataId = isTrial ? 0u : null,
                ArenaBounds = isTrial ? new FlowArenaBoundsDto { Shape = "Unbounded", Center = Program.ToVec(cleaned[0].Pos) } : null,
                WaitForParty = isTrial ? true : null,
                PartyGatherDistanceYalms = isTrial ? 18f : null,
                ClearRadiusYalms = isTrial ? null : 18f,
                PullPolicy = isTrial ? null : "NpcTankLead"
            });
        }

        // 8. Check AllowZeroElevation (only allow for flat single-arena trials where every anchor is Y=0).
        var allYZero = nodes.All(n => MathF.Abs(n.Position.Y) <= 0.01f
            && (n.ExpectedDestination is null || MathF.Abs(n.ExpectedDestination.Y) <= 0.01f)
            && (n.Waypoints is null || n.Waypoints.All(w => MathF.Abs(w.Y) <= 0.01f)));
        var allowZero = isTrial && allYZero && nodes.Count <= 3;

        return new FlowDocumentDto
        {
            SchemaVersion = 1,
            TerritoryId = duty.TerritoryId,
            ContentFinderConditionId = cfcId,
            DutyKey = dutyKey,
            DisplayName = dutyKey,
            MinLevel = minLevel,
            PartySize = partySize,
            SupportsTrust = supportsTrust,
            SupportsDutySupport = supportsDutySupport,
            SupportsDutyFinder = true,
            AllowZeroElevation = allowZero,
            RoleProfiles = DefaultRoleProfiles.Create(),
            Nodes = nodes
        };
    }

    private static List<ParsedTrustStep> ParseSteps(List<TrustStep> rawSteps, ImportTrustDutyReport report)
    {
        var list = new List<ParsedTrustStep>(rawSteps.Count);
        for (var i = 0; i < rawSteps.Count; i++)
        {
            var s = rawSteps[i];
            var pos = s.TargetPos.ToVector3();
            if (!Program.IsFinite(pos))
            {
                report.DroppedOutliers.Add(new DroppedOutlierEntry(i, s.ArriveActionType, s.Remark ?? "", new Vec3Dto(0, 0, 0), "non_finite_pos"));
                continue;
            }

            // Requirement 3: Skip pure script steps (Type 9) cleanly and record them.
            if (s.ArriveActionType == 9)
            {
                var scriptText = GetStringProp(s.ArriveActionData, "ScriptOrigin");
                var preview = scriptText.Length > 120 ? scriptText[..120].Replace('\r', ' ').Replace('\n', ' ') + "..." : scriptText.Replace('\r', ' ').Replace('\n', ' ');
                report.SkippedScripts.Add(new SkippedScriptEntry(i, s.Remark ?? "", Program.ToVec(pos), preview));
                continue;
            }

            // Requirement 3: Drop FinishDungeon (Type 7).
            if (s.ArriveActionType == 7)
                continue;

            var ps = new ParsedTrustStep
            {
                RawIndex = i,
                Pos = pos,
                Remark = s.Remark ?? string.Empty,
                ActionType = s.ArriveActionType,
                IgnoreBattleState = s.IgnoreBattleState,
                HumanMove = s.HumanMove,
                TimeInSec = GetFloatProp(s.ArriveActionData, "TimeInSec"),
                WaitTimeInSec = GetFloatProp(s.ArriveActionData, "WaitTimeInSec"),
                TimeOut = GetFloatProp(s.ArriveActionData, "TimeOut"),
                Distance = GetFloatProp(s.ArriveActionData, "Distance"),
                UnitName = GetStringProp(s.ArriveActionData, "UnitName").Trim(),
                FindNearestObject = GetBoolProp(s.ArriveActionData, "FindNearestObject"),
                NeedYes = GetBoolProp(s.ArriveActionData, "NeedYes"),
                BossIndex = GetIntProp(s.ArriveActionData, "BossIndex"),
                BossAreas = ParseBossAreas(s.ArriveActionData)
            };
            list.Add(ps);
        }
        return list;
    }

    private static List<ParsedTrustStep> CleanSteps(List<ParsedTrustStep> steps, LgbContext lgb, ImportTrustDutyReport report)
    {
        if (steps.Count == 0) return steps;

        // Identify dungeon entrance reference for detecting entrance-reset WaitForNpc hacks.
        var entranceRef = lgb.VerifiedEntrance ?? steps[0].Pos;

        // Pass A: drop obvious outlier spikes, teleport/high-altitude NPC-pull hacks, and entrance-reset WaitForNpc hacks.
        var filtered = new List<ParsedTrustStep>(steps.Count);
        for (var i = 0; i < steps.Count; i++)
        {
            var cur = steps[i];
            var hasPrev = filtered.Count > 0;
            var prev = hasPrev ? filtered[^1] : null;
            var next = i + 1 < steps.Count ? steps[i + 1] : null;
            var next2 = i + 2 < steps.Count ? steps[i + 2] : null;

            // Explicit TrustConfig teleport / high-altitude NPC pull hacks ("高空牵引", "瞬移").
            if (cur.ActionType is 0 or 1 or 6 && ContainsAny(cur.Remark, HighAltitudeOrTeleportRemarks))
            {
                report.DroppedOutliers.Add(new DroppedOutlierEntry(cur.RawIndex, cur.ActionType, cur.Remark, Program.ToVec(cur.Pos), "npc_pull_or_teleport_hack"));
                continue;
            }

            // Dummy (0,0,0) coordinate on a non-zero map.
            if (MathF.Abs(cur.Pos.X) < 0.01f && MathF.Abs(cur.Pos.Y) < 0.01f && MathF.Abs(cur.Pos.Z) < 0.01f
                && (cur.ActionType is 0 or 1 or 6)
                && ((prev is not null && HorizDist(prev.Pos, cur.Pos) > MaxHardJumpHorizY)
                    || (next is not null && HorizDist(next.Pos, cur.Pos) > MaxHardJumpHorizY)))
            {
                report.DroppedOutliers.Add(new DroppedOutlierEntry(cur.RawIndex, cur.ActionType, cur.Remark, Program.ToVec(cur.Pos), "dummy_zero_origin"));
                continue;
            }

            // Leading WaitForNpc/transit outlier jumping >120y horizontally OR >=50y vertically before real start.
            if (!hasPrev && next is not null && cur.ActionType is 0 or 1 or 6)
            {
                var dNext = HorizDist(cur.Pos, next.Pos);
                var dyNext = MathF.Abs(cur.Pos.Y - next.Pos.Y);
                if (dNext > MaxHardJumpHorizY)
                {
                    var nearEntranceCur = lgb.VerifiedEntrance is { } ent && HorizDist(cur.Pos, ent) <= 80f;
                    var nearEntranceNext = lgb.VerifiedEntrance is { } ent2 && HorizDist(next.Pos, ent2) <= 80f;
                    if (!nearEntranceCur && (nearEntranceNext || cur.ActionType == 6))
                    {
                        report.DroppedOutliers.Add(new DroppedOutlierEntry(cur.RawIndex, cur.ActionType, cur.Remark, Program.ToVec(cur.Pos), $"leading_outlier_jump_{dNext:F0}y"));
                        continue;
                    }
                }
                else if (dyNext >= 50f && dNext <= 60f)
                {
                    report.DroppedOutliers.Add(new DroppedOutlierEntry(cur.RawIndex, cur.ActionType, cur.Remark, Program.ToVec(cur.Pos), $"leading_vertical_y_spike_{dyNext:F0}y"));
                    continue;
                }
            }

            // Entrance-reset WaitForNpc hack (e.g. "初始" / "拉扯" jumping back to entrance mid-dungeon and right back out).
            if (hasPrev && next is not null && cur.ActionType == 6)
            {
                var dPrev = HorizDist(prev!.Pos, cur.Pos);
                var dNext = HorizDist(cur.Pos, next.Pos);
                var nearEntrance = HorizDist(cur.Pos, entranceRef) <= 30f && MathF.Abs(cur.Pos.Y - entranceRef.Y) <= 15f;
                var hasPullRemark = ContainsAny(cur.Remark, NpcPullResetRemarks);
                if ((nearEntrance || hasPullRemark) && dPrev > 100f && dNext > 100f)
                {
                    report.DroppedOutliers.Add(new DroppedOutlierEntry(cur.RawIndex, cur.ActionType, cur.Remark, Program.ToVec(cur.Pos), $"entrance_reset_outlier(prev={dPrev:F0}y,next={dNext:F0}y)"));
                    continue;
                }
            }

            // Interior spike: WaitForNpc (Type 6) or transit (0/1) jumping >120y OR pure vertical Y-spike >=50y.
            if (hasPrev && next is not null && cur.ActionType is 0 or 1 or 6)
            {
                var dPrev = HorizDist(prev!.Pos, cur.Pos);
                var dNext = HorizDist(cur.Pos, next.Pos);
                var dSkip = HorizDist(prev.Pos, next.Pos);
                var dyPrev = MathF.Abs(cur.Pos.Y - prev.Pos.Y);
                var dyNext = MathF.Abs(cur.Pos.Y - next.Pos.Y);
                var extremeY = dyPrev >= 50f && dyNext >= 50f && dSkip <= MaxHardJumpHorizY;

                if ((dPrev > MaxHardJumpHorizY && dNext > MaxHardJumpHorizY && (dSkip <= MaxHardJumpHorizY || (dyPrev > 100f && dyNext > 100f))) || extremeY)
                {
                    report.DroppedOutliers.Add(new DroppedOutlierEntry(cur.RawIndex, cur.ActionType, cur.Remark, Program.ToVec(cur.Pos), extremeY ? $"vertical_y_spike(dyPrev={dyPrev:F0}y,dyNext={dyNext:F0}y)" : $"spike_outlier(prev={dPrev:F0}y,next={dNext:F0}y,skip={dSkip:F0}y)"));
                    continue;
                }

                // Two-step bounce back (e.g. outlier WaitForNpc followed by another outlier/wait before returning).
                if (cur.ActionType == 6 && next2 is not null && dPrev > MaxHardJumpHorizY)
                {
                    var dSkip2 = HorizDist(prev.Pos, next2.Pos);
                    var dNext2 = HorizDist(cur.Pos, next2.Pos);
                    if (dNext2 > MaxHardJumpHorizY && dSkip2 <= MaxHardJumpHorizY)
                    {
                        report.DroppedOutliers.Add(new DroppedOutlierEntry(cur.RawIndex, cur.ActionType, cur.Remark, Program.ToVec(cur.Pos), $"spike_outlier_2step(prev={dPrev:F0}y,skip2={dSkip2:F0}y)"));
                        continue;
                    }
                }
            }

            // Stray WaitForNpc/transit at the end jumping >120y after final step.
            if (hasPrev && next is null && cur.ActionType is 0 or 1 or 6 && HorizDist(prev!.Pos, cur.Pos) > MaxHardJumpHorizY)
            {
                report.DroppedOutliers.Add(new DroppedOutlierEntry(cur.RawIndex, cur.ActionType, cur.Remark, Program.ToVec(cur.Pos), $"trailing_outlier_jump_{HorizDist(prev.Pos, cur.Pos):F0}y"));
                continue;
            }

            filtered.Add(cur);
        }

        // Pass B: collapse consecutive duplicate InteractWithUnit retries (same UnitName within ~5.5y).
        var deduped = new List<ParsedTrustStep>(filtered.Count);
        for (var i = 0; i < filtered.Count; i++)
        {
            var cur = filtered[i];
            if (cur.ActionType == 4)
            {
                // Look back past any trivial Type 0 / Wait<=2s at the same spot.
                var prevIntIdx = -1;
                for (var j = deduped.Count - 1; j >= 0; j--)
                {
                    var p = deduped[j];
                    if (p.ActionType == 4) { prevIntIdx = j; break; }
                    if (p.ActionType is 0 || (p.ActionType == 1 && p.TimeInSec <= 2.0f) || p.ActionType == 6)
                        continue;
                    break;
                }

                if (prevIntIdx >= 0)
                {
                    var prev = deduped[prevIntIdx];
                    var sameName = string.Equals(prev.UnitName, cur.UnitName, StringComparison.OrdinalIgnoreCase);
                    var close = HorizDist(prev.Pos, cur.Pos) <= DuplicateInteractHorizY
                        && MathF.Abs(prev.Pos.Y - cur.Pos.Y) <= DuplicateInteractDeltaY;
                    if (sameName && close)
                    {
                        prev.NeedYes |= cur.NeedYes;
                        prev.FindNearestObject |= cur.FindNearestObject;
                        report.DuplicatesCollapsed++;
                        continue;
                    }
                }
            }

            deduped.Add(cur);
        }

        // Pass C: trim trailing non-boss transit/wait steps after the last BossArena.
        var lastBoss = deduped.FindLastIndex(s => s.ActionType == 5);
        if (lastBoss >= 0 && lastBoss < deduped.Count - 1)
        {
            for (var i = deduped.Count - 1; i > lastBoss; i--)
            {
                if (deduped[i].ActionType is 0 or 1 or 3 or 6 or 8)
                    deduped.RemoveAt(i);
                else
                    break;
            }
        }

        return deduped;
    }

    private static bool IsTransitStep(ParsedTrustStep s, bool isBeforeBoss)
    {
        if (s.ActionType == 0) return true;
        if (s.ActionType == 3) return true;
        if (s.ActionType == 1 && s.TimeInSec <= 2.0f) return true;
        if (s.IgnoreBattleState && s.ActionType is 0 or 1 or 6) return true;
        if (s.ActionType == 6 && isBeforeBoss) return true;
        return false;
    }

    private static ParsedTrustStep? FindNextRealStep(List<ParsedTrustStep> steps, int fromIdx)
    {
        for (var i = fromIdx; i < steps.Count; i++)
        {
            if (steps[i].ActionType is 2 or 4 or 5 or 8)
                return steps[i];
        }
        return null;
    }

    private static void FlushWaypointsAndBridge(
        List<FlowNodeDto> nodes,
        List<Vector3> pendingWaypoints,
        Vector3 destPos,
        StitchGraph graph,
        LgbContext lgb,
        bool hasPendingCutscene,
        Vector3? pendingCutscenePos,
        bool isShortRoute,
        ref int stepSeq)
    {
        // First bridge from last node to first waypoint (or directly to destPos).
        BridgeFromPreviousIfNeeded(nodes, ref pendingWaypoints, destPos, graph, lgb, ref hasPendingCutscene, ref pendingCutscenePos, isShortRoute, ref stepSeq);

        if (pendingWaypoints.Count == 0)
            return;

        // If the pending waypoints contain a big jump or are non-empty, materialize them into a PullAnchor
        // so DutyFlowEngine actually walks through them (only PullAnchor executes Waypoints!).
        var prevExit = nodes.Count > 0 ? GetExitPos(nodes[^1]) : (Vector3?)null;
        var lastWp = pendingWaypoints[^1];
        pendingWaypoints.RemoveAt(pendingWaypoints.Count - 1);

        // Skip trivial single waypoint that sits almost on top of destPos or prevExit.
        if (pendingWaypoints.Count == 0
            && (Vector3.Distance(lastWp, destPos) < 5f || (prevExit is { } pe && Vector3.Distance(lastWp, pe) < 4f)))
        {
            return;
        }

        // Split if jump from prevExit to lastWp would exceed MaxSplitHorizY.
        var wps = BuildSanitizedWaypoints(prevExit, pendingWaypoints, lastWp, out var extraSplitNodes, ref stepSeq);
        nodes.AddRange(extraSplitNodes);
        pendingWaypoints.Clear();

        if (prevExit is { } pExit && IsJumpOrSteep(pExit, lastWp, MaxSplitHorizY))
        {
            EmitBridge(nodes, pExit, lastWp, graph, lgb, false, null, ref stepSeq);
        }

        nodes.Add(new FlowNodeDto
        {
            Id = $"wp_{++stepSeq}",
            Kind = "PullAnchor",
            Position = Program.ToVec(lastWp),
            ToleranceYalms = 2.5f,
            Waypoints = wps.Count > 0 ? wps : null,
            ClearRadiusYalms = 14f,
            PullPolicy = "NpcTankLead"
        });
    }

    private static void BridgeFromPreviousIfNeeded(
        List<FlowNodeDto> nodes,
        ref List<Vector3> pendingWaypoints,
        Vector3 targetPos,
        StitchGraph graph,
        LgbContext lgb,
        ref bool hasPendingCutscene,
        ref Vector3? pendingCutscenePos,
        bool isShortRoute,
        ref int stepSeq)
    {
        if (nodes.Count == 0)
            return;

        // Walk through pending waypoints to spot the first segment that jumps or is steep.
        var prevNode = nodes[^1];
        var prevIsWarp = FlowSelfValidator.IsWarpNode(prevNode);
        var startPos = prevIsWarp && prevNode.ExpectedDestination is { IsFinite: true } dest
            ? dest.ToVector3()
            : prevNode.Position.ToVector3();

        var firstPos = pendingWaypoints.Count > 0 ? pendingWaypoints[0] : targetPos;
        if (!IsJumpOrSteep(startPos, firstPos, MaxSplitHorizY) && !(isShortRoute && HorizDist(startPos, firstPos) > 75f))
            return;

        // If previous node is ALREADY a Portal/Lift/Shortcut without an ExpectedDestination, wire it directly!
        if (prevIsWarp && prevNode.ExpectedDestination is null)
        {
            prevNode.ExpectedDestination = Program.ToVec(firstPos);
            hasPendingCutscene = false;
            pendingCutscenePos = null;
            return;
        }

        // If there is a jump inside pendingWaypoints (e.g. a CutScene or Return), split waypoints up to the jump.
        EmitBridge(nodes, startPos, firstPos, graph, lgb, hasPendingCutscene, pendingCutscenePos, ref stepSeq);
        hasPendingCutscene = false;
        pendingCutscenePos = null;
    }

    private static void EmitBridge(
        List<FlowNodeDto> nodes,
        Vector3 from,
        Vector3 to,
        StitchGraph graph,
        LgbContext lgb,
        bool hasPendingCutscene,
        Vector3? pendingCutscenePos,
        ref int stepSeq)
    {
        var hDist = HorizDist(from, to);
        var dy = MathF.Abs(to.Y - from.Y);
        var isHardJump = hDist > MaxHardJumpHorizY || (dy > SteepElevationThresholdY && dy * dy > hDist * hDist);

        // First try LGB shortest-path stitching (walkable-only preferred so we never fake warps in hallways!).
        if (graph.Candidates.Count > 0)
        {
            var walkableOnly = StitchPathAnchors(graph, from, to, allowWarps: false);
            if (walkableOnly is { Count: >= 2 })
            {
                EmitStitchedSegment(nodes, walkableOnly, isStartBridge: false, ref stepSeq);
                return;
            }

            if (isHardJump)
            {
                var withWarps = StitchPathAnchors(graph, from, to, allowWarps: true);
                if (withWarps is { Count: >= 2 })
                {
                    EmitStitchedSegment(nodes, withWarps, isStartBridge: false, ref stepSeq);
                    return;
                }
            }
        }

        // If walkable-ish (100y..120y and not steep), insert interpolated PullAnchor midpoint(s).
        if (!isHardJump && hDist > MaxSplitHorizY)
        {
            var segments = (int)MathF.Ceiling(hDist / 80f);
            for (var s = 1; s < segments; s++)
            {
                var t = s / (float)segments;
                var mid = Vector3.Lerp(from, to, t);
                nodes.Add(new FlowNodeDto
                {
                    Id = $"wp_{++stepSeq}_mid",
                    Kind = "PullAnchor",
                    Position = Program.ToVec(mid),
                    ToleranceYalms = 2.5f,
                    ClearRadiusYalms = 14f,
                    PullPolicy = "NpcTankLead"
                });
            }
            return;
        }

        // Hard jump without a walkable LGB bridge: emit an explicit Transition node with ExpectedDestination.
        var entranceRef = lgb.VerifiedEntrance ?? (nodes.Count > 0 ? nodes[0].Position.ToVector3() : (Vector3?)null);
        var isReturn = entranceRef is { } ent
            && HorizDist(to, ent) <= ReturnTargetHorizY
            && MathF.Abs(to.Y - ent.Y) <= SameFloorToleranceY
            && HorizDist(from, ent) > MaxHardJumpHorizY;

        var triggerPos = hasPendingCutscene && pendingCutscenePos is { } csPos && HorizDist(from, csPos) <= MaxSplitHorizY
            ? csPos
            : from;

        var label = isReturn ? "return_to_entrance" : hasPendingCutscene ? "cutscene_transition" : "area_transition";
        nodes.Add(new FlowNodeDto
        {
            Id = isReturn ? $"return_{++stepSeq}" : $"trans_{++stepSeq}",
            Kind = "Transition",
            Label = label,
            Position = Program.ToVec(triggerPos),
            ToleranceYalms = 2.5f,
            UseReturnSpell = isReturn ? true : null,
            ExpectedDestination = Program.ToVec(to),
            TransitionMinDisplacementYalms = 12f,
            TransitionTimeoutSec = 20f
        });
    }

    private static List<Vec3Dto> BuildSanitizedWaypoints(
        Vector3? prevExit,
        List<Vector3> rawWps,
        Vector3 destPos,
        out List<FlowNodeDto> extraSplitNodes,
        ref int stepSeq)
    {
        extraSplitNodes = [];
        var result = new List<Vec3Dto>();
        var cursor = prevExit;

        foreach (var wp in rawWps)
        {
            if (Vector3.Distance(wp, destPos) < 3.5f)
                continue;
            if (cursor is { } c && Vector3.Distance(wp, c) < 3.5f)
                continue;
            if (cursor is { } c2 && IsJumpOrSteep(c2, wp, MaxSplitHorizY))
            {
                // Flush accumulated waypoints into an intermediate PullAnchor, then emit a split/transition.
                if (result.Count > 0)
                {
                    var anchorPos = result[^1].ToVector3();
                    result.RemoveAt(result.Count - 1);
                    extraSplitNodes.Add(new FlowNodeDto
                    {
                        Id = $"wp_{++stepSeq}",
                        Kind = "PullAnchor",
                        Position = Program.ToVec(anchorPos),
                        ToleranceYalms = 2.5f,
                        Waypoints = result.Count > 0 ? new List<Vec3Dto>(result) : null,
                        ClearRadiusYalms = 14f,
                        PullPolicy = "NpcTankLead"
                    });
                    result.Clear();
                    c2 = anchorPos;
                }

                if (HorizDist(c2, wp) > MaxHardJumpHorizY || (MathF.Abs(wp.Y - c2.Y) > SteepElevationThresholdY && MathF.Abs(wp.Y - c2.Y) > HorizDist(c2, wp)))
                {
                    extraSplitNodes.Add(new FlowNodeDto
                    {
                        Id = $"trans_{++stepSeq}",
                        Kind = "Transition",
                        Position = Program.ToVec(c2),
                        ToleranceYalms = 2.5f,
                        ExpectedDestination = Program.ToVec(wp),
                        TransitionMinDisplacementYalms = 12f,
                        TransitionTimeoutSec = 20f
                    });
                }
                else
                {
                    extraSplitNodes.Add(new FlowNodeDto
                    {
                        Id = $"wp_{++stepSeq}",
                        Kind = "PullAnchor",
                        Position = Program.ToVec(Vector3.Lerp(c2, wp, 0.5f)),
                        ToleranceYalms = 2.5f,
                        ClearRadiusYalms = 14f,
                        PullPolicy = "NpcTankLead"
                    });
                }
            }

            result.Add(Program.ToVec(wp));
            cursor = wp;
        }

        // Also check final segment from last waypoint to destPos.
        if (result.Count > 0 && HorizDist(result[^1].ToVector3(), destPos) > MaxSplitHorizY)
        {
            var last = result[^1].ToVector3();
            result.RemoveAt(result.Count - 1);
            extraSplitNodes.Add(new FlowNodeDto
            {
                Id = $"wp_{++stepSeq}",
                Kind = "PullAnchor",
                Position = Program.ToVec(last),
                ToleranceYalms = 2.5f,
                Waypoints = result.Count > 0 ? new List<Vec3Dto>(result) : null,
                ClearRadiusYalms = 14f,
                PullPolicy = "NpcTankLead"
            });
            result.Clear();
        }

        return result;
    }

    private static void FinalizeWarpsAndSplits(
        List<FlowNodeDto> nodes,
        StitchGraph graph,
        LgbContext lgb,
        ref int stepSeq,
        ImportTrustDutyReport report)
    {
        // Pass 1: Ensure every warp node has ExpectedDestination populated.
        for (var i = 0; i < nodes.Count; i++)
        {
            var n = nodes[i];
            if (!FlowSelfValidator.IsWarpNode(n))
                continue;

            var next = i + 1 < nodes.Count ? nodes[i + 1] : null;
            if (n.ExpectedDestination is null)
            {
                if (next is not null)
                {
                    n.ExpectedDestination = new Vec3Dto(next.Position.X, next.Position.Y, next.Position.Z);
                }
                else
                {
                    // Trailing warp node: look for nearest verified LGB warp target, else self-offset.
                    var warpLanding = FindNearestWarpLanding(lgb, n.Position.ToVector3());
                    n.ExpectedDestination = Program.ToVec(warpLanding ?? n.Position.ToVector3());
                }
            }
            else if (next is not null && !FlowSelfValidator.IsWarpNode(next))
            {
                // Ensure ExpectedDestination -> next node is <= 120y.
                if (HorizDist(n.ExpectedDestination.ToVector3(), next.Position.ToVector3()) > MaxHardJumpHorizY)
                {
                    // Insert a bridge right after this warp node.
                    var extra = new List<FlowNodeDto>();
                    EmitBridge(extra, n.ExpectedDestination.ToVector3(), next.Position.ToVector3(), graph, lgb, false, null, ref stepSeq);
                    if (extra.Count > 0)
                    {
                        nodes.InsertRange(i + 1, extra);
                        report.Notes.Add($"Inserted {extra.Count} bridge node(s) after warp '{n.Id}'.");
                    }
                }
            }
        }

        // Pass 2: Split any remaining adjacent non-warp hops > 100y (or steep ΔY > 15y).
        for (var i = 1; i < nodes.Count; i++)
        {
            var prev = nodes[i - 1];
            var cur = nodes[i];
            if (FlowSelfValidator.IsWarpNode(prev) || FlowSelfValidator.IsWarpNode(cur))
                continue;

            var a = prev.Position.ToVector3();
            var b = cur.Position.ToVector3();
            var h = HorizDist(a, b);
            var dy = MathF.Abs(b.Y - a.Y);
            if (h <= MaxSplitHorizY && !(dy > SteepElevationThresholdY && dy * dy > h * h))
                continue;

            var extra = new List<FlowNodeDto>();
            EmitBridge(extra, a, b, graph, lgb, false, null, ref stepSeq);
            // Guarantee forward progress even if EmitBridge returned empty on a stitched corner case.
            if (extra.Count == 0)
            {
                extra.Add(new FlowNodeDto
                {
                    Id = $"trans_{++stepSeq}",
                    Kind = "Transition",
                    Label = "area_transition",
                    Position = Program.ToVec(a),
                    ToleranceYalms = 2.5f,
                    ExpectedDestination = Program.ToVec(b),
                    TransitionMinDisplacementYalms = 12f,
                    TransitionTimeoutSec = 20f
                });
            }
            nodes.InsertRange(i, extra);
            i += extra.Count;
        }

        // Pass 2b: Final safety net — ensure no non-warp node after a stitched PullAnchor exceeds 120y.
        for (var i = 1; i < nodes.Count; i++)
        {
            var prev = nodes[i - 1];
            var cur = nodes[i];
            if (FlowSelfValidator.IsWarpNode(prev) || FlowSelfValidator.IsWarpNode(cur))
                continue;
            var a = prev.Position.ToVector3();
            var b = cur.Position.ToVector3();
            if (HorizDist(a, b) > MaxHardJumpHorizY)
            {
                nodes.Insert(i, new FlowNodeDto
                {
                    Id = $"trans_{++stepSeq}",
                    Kind = "Transition",
                    Label = "area_transition",
                    Position = Program.ToVec(a),
                    ToleranceYalms = 2.5f,
                    ExpectedDestination = Program.ToVec(b),
                    TransitionMinDisplacementYalms = 12f,
                    TransitionTimeoutSec = 20f
                });
                i++;
            }
        }

        // Pass 3: Repair any BossArena sitting at Y=0 when adjacent non-warp node is on a non-zero floor.
        for (var i = 0; i < nodes.Count; i++)
        {
            var n = nodes[i];
            if (n.Kind != "BossArena" || MathF.Abs(n.Position.Y) > 0.01f)
                continue;
            var neighborY = (i > 0 && !FlowSelfValidator.IsWarpNode(nodes[i - 1]) && MathF.Abs(nodes[i - 1].Position.Y) > 5f)
                ? nodes[i - 1].Position.Y
                : (i + 1 < nodes.Count && !FlowSelfValidator.IsWarpNode(nodes[i + 1]) && MathF.Abs(nodes[i + 1].Position.Y) > 5f)
                    ? nodes[i + 1].Position.Y
                    : (float?)null;
            if (neighborY is { } ny)
            {
                var fixedY = FindNearestLgbElevation(lgb, n.Position.ToVector3(), 45f) ?? ny;
                n.Position = new Vec3Dto(n.Position.X, fixedY, n.Position.Z);
                if (n.ArenaBounds is not null)
                    n.ArenaBounds.Center = new Vec3Dto(n.ArenaBounds.Center.X, fixedY, n.ArenaBounds.Center.Z);
            }
        }
    }

    private static void EmitStitchedSegment(
        List<FlowNodeDto> nodes,
        List<PathStep> segment,
        bool isStartBridge,
        ref int stepSeq)
    {
        var endIdx = segment.Count - 1;
        // Never skip segment[0] if segment[0]->segment[1] is a warp edge!
        var firstIsWarp = segment.Count >= 2 && !Program.IsWalkableEdge(segment[0].Anchor.Pos, segment[1].Anchor.Pos);
        var startIdx = (isStartBridge || firstIsWarp) ? 0 : 1;
        for (var i = startIdx; i < endIdx; i++)
        {
            var cur = segment[i];
            var next = segment[i + 1];
            var isWarp = !Program.IsWalkableEdge(cur.Anchor.Pos, next.Anchor.Pos);

            if (isWarp)
            {
                var isExplicit = cur.Anchor.BaseId != 0u && cur.Anchor.Kind is "Portal" or "Lift";
                nodes.Add(new FlowNodeDto
                {
                    Id = $"lgb_warp_{++stepSeq}",
                    Kind = isExplicit ? "Interactable" : "Transition",
                    Position = Program.ToVec(cur.Anchor.Pos),
                    ToleranceYalms = isExplicit ? 2.5f : 2.0f,
                    DataId = isExplicit ? cur.Anchor.BaseId : 0u,
                    InteractableKind = cur.Anchor.Kind is "Portal" ? "Portal" : cur.Anchor.Kind is "Lift" ? "Lift" : "Generic",
                    RequiresYesNo = false,
                    AllowInCombat = isExplicit ? false : null,
                    MaxInteractDistanceYalms = isExplicit ? 3.5f : null,
                    SearchRadiusYalms = isExplicit ? 15f : null,
                    InteractTimeoutSec = isExplicit ? 15f : null,
                    TransitionMinDisplacementYalms = 12f,
                    TransitionTimeoutSec = 20f,
                    ExpectedDestination = Program.ToVec(next.Anchor.Pos)
                });
                continue;
            }

            if (nodes.Count > 0)
            {
                var prevExit = GetExitPos(nodes[^1]);
                if (Vector3.Distance(prevExit, cur.Anchor.Pos) < Program.MinAnchorSpacingY)
                    continue;
                if (!FlowSelfValidator.IsWarpNode(nodes[^1]) && HorizDist(prevExit, cur.Anchor.Pos) > MaxHardJumpHorizY)
                {
                    nodes.Add(new FlowNodeDto
                    {
                        Id = $"lgb_warp_{++stepSeq}",
                        Kind = "Transition",
                        Position = Program.ToVec(prevExit),
                        ToleranceYalms = 2.0f,
                        TransitionMinDisplacementYalms = 12f,
                        TransitionTimeoutSec = 20f,
                        ExpectedDestination = Program.ToVec(cur.Anchor.Pos)
                    });
                    continue;
                }
            }

            nodes.Add(new FlowNodeDto
            {
                Id = $"lgb_wp_{++stepSeq}",
                Kind = "PullAnchor",
                Position = Program.ToVec(cur.Anchor.Pos),
                ToleranceYalms = 2.5f,
                ClearRadiusYalms = 16f,
                PullPolicy = "NpcTankLead"
            });
        }
    }

    private static ResolvedInteractable ResolveInteractable(ParsedTrustStep step, LgbContext lgb)
    {
        var unitName = step.UnitName;
        var pos = step.Pos;
        var baseId = 0u;
        var resolvedName = unitName;
        var kind = ClassifyName(unitName);
        var anchorPos = pos;
        Vector3? warpLanding = null;
        var failReason = string.Empty;

        // 1. Named UnitName resolution against LGB EventObjects, EventNpcs, and Treasures.
        if (!string.IsNullOrEmpty(unitName))
        {
            var match = FindBestNamedObject(lgb, unitName, pos);
            if (match is not null)
            {
                baseId = match.BaseId;
                resolvedName = !string.IsNullOrEmpty(match.EObjName) ? match.EObjName : unitName;
                if (match.Source == "EventNpc") kind = "Npc";
                else if (match.Source == "Treasure") kind = "Chest";
                else if (match.BaseId == Program.ShortcutEObjId) kind = "Shortcut";
                else if (match.Kind is not "Generic") kind = match.Kind;
                else kind = ClassifyName(resolvedName);

                // Snap position to the actual LGB object only if reasonably close (<= 10y).
                if (Vector3.Distance(match.Pos, pos) <= 10f)
                    anchorPos = match.Pos;
                if (kind is "Portal" or "Lift" or "Shortcut")
                    warpLanding = FindNearestWarpLanding(lgb, anchorPos);
                if (baseId == 0u && match.Source == "Treasure")
                    failReason = "runtime_treasure_actor_dataid_0";
            }
            else if (step.FindNearestObject)
            {
                var nearest = lgb.InteractiveObjects
                    .Where(o => HorizDist(o.Pos, pos) <= FindNearestRadiusY && MathF.Abs(o.Pos.Y - pos.Y) <= 8f)
                    .OrderBy(o => o.Kind == kind ? 0 : (o.Kind is "Portal" or "Lift" or "Shortcut" or "Door" or "Lever" ? 1 : 2))
                    .ThenBy(o => Vector3.DistanceSquared(o.Pos, pos))
                    .FirstOrDefault();

                if (nearest is not null)
                {
                    baseId = nearest.BaseId;
                    resolvedName = !string.IsNullOrEmpty(nearest.EObjName) ? nearest.EObjName : unitName;
                    kind = nearest.BaseId == Program.ShortcutEObjId ? "Shortcut" : (nearest.Kind != "Generic" ? nearest.Kind : kind);
                    anchorPos = nearest.Pos;
                    if (kind is "Portal" or "Lift" or "Shortcut")
                        warpLanding = FindNearestWarpLanding(lgb, anchorPos);
                }
                else
                {
                    failReason = $"no_lgb_match_for_name:'{unitName}'_or_nearest_15y";
                }
            }
            else
            {
                failReason = $"no_lgb_match_for_name:'{unitName}'";
            }
        }
        // 2. Empty UnitName with FindNearestObject=true: nearest interactive LGB EventObject within 15y.
        else if (step.FindNearestObject)
        {
            var nearest = lgb.InteractiveObjects
                .Where(o => HorizDist(o.Pos, pos) <= FindNearestRadiusY && MathF.Abs(o.Pos.Y - pos.Y) <= 8f)
                .OrderBy(o => o.Kind is "Portal" or "Lift" or "Shortcut" or "Door" or "Lever" ? 0 : 1)
                .ThenBy(o => Vector3.DistanceSquared(o.Pos, pos))
                .FirstOrDefault();

            if (nearest is not null)
            {
                baseId = nearest.BaseId;
                resolvedName = nearest.EObjName;
                kind = nearest.BaseId == Program.ShortcutEObjId ? "Shortcut" : nearest.Kind;
                anchorPos = nearest.Pos;
                if (kind is "Portal" or "Lift" or "Shortcut")
                    warpLanding = FindNearestWarpLanding(lgb, anchorPos);
            }
            else
            {
                failReason = "no_interactive_eobj_within_15y";
            }
        }
        else
        {
            failReason = "empty_unit_name_and_find_nearest_false";
        }

        // Preserve accurate Y from LGB if step pos somehow had Y=0.
        if (MathF.Abs(anchorPos.Y) <= 0.01f && baseId == 0u)
        {
            var nearY = FindNearestLgbElevation(lgb, pos, 25f);
            if (nearY is { } ny) anchorPos = new Vector3(anchorPos.X, ny, anchorPos.Z);
        }

        var label = !string.IsNullOrEmpty(unitName) && IsAscii(unitName) ? unitName : (!string.IsNullOrEmpty(resolvedName) && IsAscii(resolvedName) ? resolvedName : string.Empty);
        return new ResolvedInteractable(baseId, unitName, label, kind, anchorPos, warpLanding, failReason);
    }

    private static RawAnchor? FindBestNamedObject(LgbContext lgb, string unitName, Vector3 pos)
    {
        var candidates = lgb.AllNamedInteractables;
        // Build search terms (original + optional English->Chinese alias terms).
        var terms = new List<string> { unitName };
        if (EnglishNameAliases.TryGetValue(unitName, out var aliases))
            terms.AddRange(aliases);

        // Priority 1: exact match on Zh or En name, within 30y (else 120y).
        foreach (var term in terms)
        {
            var exactClose = candidates
                .Where(o => string.Equals(o.EObjName, term, StringComparison.OrdinalIgnoreCase)
                    || (lgb.EnglishNames.TryGetValue(o.BaseId, out var en) && string.Equals(en, term, StringComparison.OrdinalIgnoreCase)))
                .Where(o => HorizDist(o.Pos, pos) <= 30f && MathF.Abs(o.Pos.Y - pos.Y) <= 10f)
                .OrderBy(o => Vector3.DistanceSquared(o.Pos, pos))
                .FirstOrDefault();
            if (exactClose is not null) return exactClose;
        }

        foreach (var term in terms)
        {
            var exactFar = candidates
                .Where(o => string.Equals(o.EObjName, term, StringComparison.OrdinalIgnoreCase)
                    || (lgb.EnglishNames.TryGetValue(o.BaseId, out var en) && string.Equals(en, term, StringComparison.OrdinalIgnoreCase)))
                .Where(o => HorizDist(o.Pos, pos) <= 120f)
                .OrderBy(o => Vector3.DistanceSquared(o.Pos, pos))
                .FirstOrDefault();
            if (exactFar is not null) return exactFar;
        }

        // Priority 2: substring match within 30y.
        foreach (var term in terms)
        {
            if (term.Length < 2) continue;
            var fuzzy = candidates
                .Where(o => (!string.IsNullOrEmpty(o.EObjName) && (o.EObjName.Contains(term, StringComparison.OrdinalIgnoreCase) || term.Contains(o.EObjName, StringComparison.OrdinalIgnoreCase)))
                    || (lgb.EnglishNames.TryGetValue(o.BaseId, out var en) && !string.IsNullOrEmpty(en) && (en.Contains(term, StringComparison.OrdinalIgnoreCase) || term.Contains(en, StringComparison.OrdinalIgnoreCase))))
                .Where(o => HorizDist(o.Pos, pos) <= 30f && MathF.Abs(o.Pos.Y - pos.Y) <= 10f)
                .OrderBy(o => Vector3.DistanceSquared(o.Pos, pos))
                .FirstOrDefault();
            if (fuzzy is not null) return fuzzy;
        }

        // Priority 3: chest name lookup in LGB Treasure entries or EObjName matching Chest tokens within 25y.
        if (ContainsAny(unitName, ChestTokens))
        {
            var chest = lgb.Treasures
                .Where(t => HorizDist(t.Pos, pos) <= 25f && MathF.Abs(t.Pos.Y - pos.Y) <= 8f)
                .OrderBy(t => Vector3.DistanceSquared(t.Pos, pos))
                .FirstOrDefault();
            if (chest is not null) return chest;
        }

        // Priority 4: global exact match in territory (e.g. reusable EObj BaseId for keys/corals/coffers spawned at runtime).
        foreach (var term in terms)
        {
            var anyExact = lgb.AllNamedInteractables
                .Where(o => string.Equals(o.EObjName, term, StringComparison.OrdinalIgnoreCase)
                    || (lgb.EnglishNames.TryGetValue(o.BaseId, out var en) && string.Equals(en, term, StringComparison.OrdinalIgnoreCase)))
                .OrderBy(o => Vector3.DistanceSquared(o.Pos, pos))
                .FirstOrDefault();
            if (anyExact is not null) return anyExact;
        }

        return null;
    }

    private static Vector3 ResolveBossCenterAndBounds(
        ParsedTrustStep step,
        List<MechStageInfo> mechStages,
        HashSet<int> usedMechStages,
        LgbContext lgb,
        List<FlowNodeDto> emittedNodes,
        DutyMetaRich? meta,
        out string bossKey,
        out FlowArenaBoundsDto bounds,
        out MechStageInfo? matchedStage)
    {
        matchedStage = null;
        bossKey = string.Empty;

        // 1. Parse TrustConfig BossArea for authentic 3D Y elevation and fallback bounds.
        FlowArenaBoundsDto? trustBounds = null;
        Vector3? trustCenter = null;
        if (step.BossAreas.Count > 0)
        {
            var ba = step.BossAreas[0];
            trustBounds = ba;
            trustCenter = ba.Center.ToVector3();
        }

        var refPos = trustCenter ?? step.Pos;

        // 2. Match nearest unused mechanics stage within 45y horizontally.
        var bestStageIdx = -1;
        var bestDistSq = 45f * 45f;
        for (var i = 0; i < mechStages.Count; i++)
        {
            if (usedMechStages.Contains(i)) continue;
            var st = mechStages[i];
            if (st.Arena is not { } ar) continue;
            var dx = refPos.X - ar.CenterX;
            var dz = refPos.Z - ar.CenterZ;
            var dSq = dx * dx + dz * dz;
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestStageIdx = i;
            }
        }

        // Fallback to BossIndex or sequential unused boss stage.
        if (bestStageIdx < 0 && step.BossIndex >= 0 && step.BossIndex < mechStages.Count && !usedMechStages.Contains(step.BossIndex))
            bestStageIdx = step.BossIndex;
        if (bestStageIdx < 0)
        {
            for (var i = 0; i < mechStages.Count; i++)
            {
                if (!usedMechStages.Contains(i)) { bestStageIdx = i; break; }
            }
        }

        if (bestStageIdx >= 0)
        {
            usedMechStages.Add(bestStageIdx);
            matchedStage = mechStages[bestStageIdx];
            bossKey = matchedStage.StageId;
        }

        // Pick authentic 3D Y elevation (prefer TrustConfig BossArea Y -> LGB nearby Y -> step.Pos.Y -> previous node Y).
        var realY = trustCenter is { } tc && MathF.Abs(tc.Y) > 0.01f ? tc.Y
            : MathF.Abs(step.Pos.Y) > 0.01f ? step.Pos.Y
            : FindNearestLgbElevation(lgb, refPos, 45f)
              ?? (emittedNodes.Count > 0 ? GetExitPos(emittedNodes[^1]).Y : 0f);

        // Prefer mechanics arena shape/size if available (and close to refPos), else TrustConfig BossArea, else metadata defaultArena, else LGB cluster.
        if (matchedStage?.Arena is { } mechArena
            && HorizDist(refPos, new Vector3(mechArena.CenterX, 0f, mechArena.CenterZ)) <= 50f)
        {
            bounds = Program.ToFlowArena(mechArena, realY);
            return new Vector3(mechArena.CenterX, realY, mechArena.CenterZ);
        }

        if (trustBounds is not null)
        {
            var c = trustBounds.Center;
            trustBounds.Center = new Vec3Dto(c.X, realY, c.Z);
            bounds = trustBounds;
            return new Vector3(c.X, realY, c.Z);
        }

        if (meta?.DefaultArena is { } defArena
            && HorizDist(refPos, new Vector3(defArena.CenterX, 0f, defArena.CenterZ)) <= 50f)
        {
            bounds = Program.ToFlowArena(defArena, realY);
            return new Vector3(defArena.CenterX, realY, defArena.CenterZ);
        }

        var nearCluster = lgb.BossClusters
            .Where(bc => HorizDist(bc.Center, refPos) <= 45f && MathF.Abs(bc.Center.Y - realY) <= 10f)
            .OrderBy(bc => Vector3.DistanceSquared(bc.Center, refPos))
            .FirstOrDefault();
        if (nearCluster is not null)
        {
            bounds = nearCluster.Bounds;
            return nearCluster.Center;
        }

        bounds = new FlowArenaBoundsDto { Shape = "Circle", Center = new Vec3Dto(refPos.X, realY, refPos.Z), Radius = 20f };
        return new Vector3(refPos.X, realY, refPos.Z);
    }

    private static uint FindExistingBossDataId(FlowDocumentDto? existing, string bossKey, Vector3 pos)
    {
        if (existing is null) return 0u;
        foreach (var n in existing.Nodes)
        {
            if (n.Kind != "BossArena" || (n.PrimaryBossDataId ?? 0u) == 0u) continue;
            if (!string.IsNullOrEmpty(bossKey) && string.Equals(n.BossKey, bossKey, StringComparison.OrdinalIgnoreCase))
                return n.PrimaryBossDataId!.Value;
        }
        foreach (var n in existing.Nodes)
        {
            if (n.Kind != "BossArena" || (n.PrimaryBossDataId ?? 0u) == 0u) continue;
            if (HorizDist(n.Position.ToVector3(), pos) <= 35f && MathF.Abs(n.Position.Y - pos.Y) <= 10f)
                return n.PrimaryBossDataId!.Value;
        }
        return 0u;
    }

    private static LgbContext LoadLgbContext(
        GameData gameData,
        string? bgPath,
        ExcelSheet<EObjName> eobjNameZh,
        ExcelSheet<EObjName>? eobjNameEn,
        ExcelSheet<EObj> eobjSheet,
        ExcelSheet<ENpcResident>? enpcResZh,
        ExcelSheet<ENpcResident>? enpcResEn)
    {
        var ctx = new LgbContext();
        if (string.IsNullOrWhiteSpace(bgPath))
            return ctx;

        var levelDir = bgPath.Contains('/') ? bgPath[..bgPath.LastIndexOf('/')] : bgPath;
        var allPlan = Program.LoadLgbObjects(gameData, $"bg/{levelDir}/planmap.lgb")
            .Concat(Program.LoadLgbObjects(gameData, $"bg/{levelDir}/planevent.lgb"))
            .ToList();

        var pops = new List<RawAnchor>();
        var eobjs = new List<RawAnchor>();
        var eranges = new List<RawAnchor>();
        var mranges = new List<RawAnchor>();

        foreach (var entryObj in allPlan)
        {
            var o = entryObj.Obj;
            var pos = Program.ToSys(o.Transform.Translation);
            if (!Program.IsFinite(pos)) continue;

            switch (o.AssetType)
            {
                case LayerEntryType.PopRange:
                    pops.Add(new RawAnchor("PopRange", o.InstanceId, 0u, pos, string.Empty, "PopRange", entryObj.LayerName));
                    break;
                case LayerEntryType.EventRange:
                    eranges.Add(new RawAnchor("EventRange", o.InstanceId, 0u, pos, string.Empty, "EventRange", entryObj.LayerName));
                    break;
                case LayerEntryType.MapRange:
                    mranges.Add(new RawAnchor("MapRange", o.InstanceId, 0u, pos, string.Empty, "MapRange", entryObj.LayerName));
                    break;
                case LayerEntryType.EventObject:
                    if (o.Object is LayerCommon.EventInstanceObject eio)
                    {
                        var baseId = eio.ParentData.BaseId;
                        var zh = eobjNameZh.TryGetRow(baseId, out var rZh) ? rZh.Singular.ToString() : string.Empty;
                        if (eobjNameEn is not null && eobjNameEn.TryGetRow(baseId, out var rEn))
                            ctx.EnglishNames[baseId] = rEn.Singular.ToString();
                        var kind = ClassifyWithExtraTokens(baseId, zh, ctx.EnglishNames.GetValueOrDefault(baseId) ?? string.Empty);
                        var anchor = new RawAnchor("EventObject", o.InstanceId, baseId, pos, zh, kind, entryObj.LayerName);
                        eobjs.Add(anchor);
                        if (!string.IsNullOrEmpty(zh) || ctx.EnglishNames.ContainsKey(baseId))
                            ctx.AllNamedInteractables.Add(anchor);
                        if (baseId != Program.StartRingEObjId
                            && baseId != Program.ExitPointEObjId
                            && baseId != Program.BossBoundaryMarkerEObjId
                            && baseId != Program.BossGateEObjId
                            && baseId != Program.ModernBossGateEObjId)
                        {
                            ctx.InteractiveObjects.Add(anchor);
                        }
                    }
                    break;
                case LayerEntryType.EventNPC:
                    if (o.Object is LayerCommon.ENPCInstanceObject enpc)
                    {
                        var baseId = enpc.ParentData.ParentData.BaseId;
                        var zh = enpcResZh is not null && enpcResZh.TryGetRow(baseId, out var rZh) ? rZh.Singular.ToString() : string.Empty;
                        if (enpcResEn is not null && enpcResEn.TryGetRow(baseId, out var rEn))
                            ctx.EnglishNames[baseId] = rEn.Singular.ToString();
                        var anchor = new RawAnchor("EventNpc", o.InstanceId, baseId, pos, zh, "Npc", entryObj.LayerName);
                        ctx.AllNamedInteractables.Add(anchor);
                        ctx.InteractiveObjects.Add(anchor);
                    }
                    break;
                case LayerEntryType.Treasure:
                    if (o.Object is LayerCommon.TreasureInstanceObject tr)
                    {
                        var baseId = tr.ParentData.BaseId;
                        var anchor = new RawAnchor("Treasure", o.InstanceId, baseId, pos, "\u5b9d\u7bb1", "Chest", entryObj.LayerName);
                        ctx.Treasures.Add(anchor);
                        ctx.AllNamedInteractables.Add(anchor);
                    }
                    break;
            }
        }

        var exitPoint = eobjs.FirstOrDefault(e => e.BaseId == Program.ExitPointEObjId);
        var startRings = eobjs.Where(e => e.BaseId == Program.StartRingEObjId).ToList();
        var shortcuts = eobjs.Where(e => e.BaseId == Program.ShortcutEObjId).ToList();
        var bossMarkers = eobjs.Where(e => e.BaseId == Program.BossBoundaryMarkerEObjId).ToList();
        var bossGates = eobjs.Where(e =>
            e.BaseId == Program.BossGateEObjId
            || (e.BaseId == Program.ModernBossGateEObjId
                && (e.LayerName.Contains("Boss", StringComparison.OrdinalIgnoreCase)
                    || bossMarkers.Any(m => MathF.Abs(m.Pos.Y - e.Pos.Y) <= 8f && Program.HorizDistSq(m.Pos, e.Pos) <= 35f * 35f))))
            .ToList();

        ctx.VerifiedEntrance = Program.ResolveVerifiedEntrance(startRings, shortcuts, exitPoint);
        ctx.BossClusters = Program.DetectBossArenas(bossMarkers, bossGates, pops, defaultArena: null);

        // 不把 MapRange 盒中心加入可行走寻路候选：L/U 型走廊的 MapRange 中心常落在网格外虚空（如 T1208 lgb_wp_6）。
        ctx.PathCandidates.AddRange(pops);
        ctx.PathCandidates.AddRange(eranges);
        ctx.PathCandidates.AddRange(eobjs.Where(e => e.Kind is "Portal" or "Lift" or "Door" or "Lever"));
        ctx.PathCandidates.AddRange(bossMarkers);
        ctx.VerifiedWarps = Program.BuildVerifiedWarpEdges(ctx.PathCandidates);

        ctx.AllElevationPoints.AddRange(pops.Select(p => p.Pos));
        ctx.AllElevationPoints.AddRange(eobjs.Select(e => e.Pos));
        ctx.AllElevationPoints.AddRange(eranges.Select(e => e.Pos));
        ctx.AllElevationPoints.AddRange(mranges.Select(e => e.Pos));

        return ctx;
    }

    private static StitchGraph BuildStitchGraph(LgbContext lgb, FlowDocumentDto? existingFlow)
    {
        var candidates = new List<RawAnchor>(lgb.PathCandidates);
        var existingCount = 0;
        if (existingFlow is not null && existingFlow.TerritoryId != 1040)
        {
            foreach (var n in existingFlow.Nodes)
            {
                if (!n.Position.IsFinite) continue;
                candidates.Add(new RawAnchor("ExistingFlow", 0u, 0u, n.Position.ToVector3(), string.Empty, n.Kind, "existing"));
                existingCount++;
            }
        }
        var warps = existingCount > 0 ? Program.BuildVerifiedWarpEdges(candidates) : lgb.VerifiedWarps;
        return new StitchGraph(candidates, warps);
    }

    private static List<PathStep>? StitchPathAnchors(StitchGraph graph, Vector3 from, Vector3 to, bool allowWarps)
    {
        if (graph.Candidates.Count == 0) return null;

        // Pick closest walkable graph nodes near from/to (within 55y horiz & 12y vertical).
        var startIdx = FindNearestCandidate(graph.Candidates, from, 55f, 12f);
        var endIdx = FindNearestCandidate(graph.Candidates, to, 55f, 12f);
        if (startIdx < 0 || endIdx < 0 || startIdx == endIdx)
            return null;

        var warps = allowWarps ? graph.Warps : EmptyWarps;
        var seg = Program.FindPathSegment(graph.Candidates, warps, startIdx, endIdx);
        if (seg is null || seg.Count < 2)
            return null;

        // Verify start->seg[0] and seg[^1]->end are actually walkable so we don't invent a jump.
        if (!Program.IsWalkableEdge(from, seg[0].Anchor.Pos) || !Program.IsWalkableEdge(seg[^1].Anchor.Pos, to))
            return null;

        return seg;
    }

    private static readonly HashSet<(int, int)> EmptyWarps = [];

    private static int FindNearestCandidate(List<RawAnchor> list, Vector3 target, float maxHoriz, float maxDy)
    {
        var bestIdx = -1;
        var bestScore = float.PositiveInfinity;
        for (var i = 0; i < list.Count; i++)
        {
            var p = list[i].Pos;
            var h = HorizDist(p, target);
            var dy = MathF.Abs(p.Y - target.Y);
            if (h > maxHoriz || dy > maxDy) continue;
            var score = h + dy * 1.5f;
            if (score < bestScore) { bestScore = score; bestIdx = i; }
        }
        return bestIdx;
    }

    private static Vector3? FindNearestWarpLanding(LgbContext lgb, Vector3 triggerPos)
    {
        foreach (var (fromIdx, toIdx) in lgb.VerifiedWarps)
        {
            var from = lgb.PathCandidates[fromIdx].Pos;
            if (HorizDist(from, triggerPos) <= 15f && MathF.Abs(from.Y - triggerPos.Y) <= 8f)
                return lgb.PathCandidates[toIdx].Pos;
        }
        return null;
    }

    private static float? FindNearestLgbElevation(LgbContext lgb, Vector3 pos, float maxHoriz)
    {
        var bestDistSq = maxHoriz * maxHoriz;
        float? bestY = null;
        foreach (var p in lgb.AllElevationPoints)
        {
            if (MathF.Abs(p.Y) <= 0.01f) continue;
            var dSq = Program.HorizDistSq(p, pos);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestY = p.Y;
            }
        }
        return bestY;
    }

    private static string ClassifyWithExtraTokens(uint baseId, string zhName, string enName)
    {
        if (baseId == Program.ShortcutEObjId) return "Shortcut";
        var combined = string.IsNullOrEmpty(enName) ? zhName : $"{zhName} {enName}";
        return ClassifyName(combined);
    }

    private static string ClassifyName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Generic";
        if (ContainsAny(name, ChestTokens)) return "Chest";
        if (ContainsAny(name, NpcNameTokens)) return "Npc";
        if (ContainsAny(name, LiftTokens)) return "Lift";
        if (ContainsAny(name, PortalTokens)) return "Portal";
        if (ContainsAny(name, DoorTokens)) return "Door";
        if (ContainsAny(name, LeverTokens)) return "Lever";
        return "Generic";
    }

    private static string SanitizeInteractId(string kind, string unitName)
    {
        var k = kind.ToLowerInvariant();
        if (!string.IsNullOrWhiteSpace(unitName) && IsAscii(unitName))
            return $"{k}_{Program.SanitizeId(unitName)}";
        return k;
    }

    private static bool ContainsAny(string text, string[] tokens)
    {
        if (string.IsNullOrEmpty(text)) return false;
        for (var i = 0; i < tokens.Length; i++)
        {
            if (text.Contains(tokens[i], StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static bool IsAscii(string s)
    {
        for (var i = 0; i < s.Length; i++)
            if (s[i] > 127) return false;
        return true;
    }

    private static Vector3 GetExitPos(FlowNodeDto node) =>
        FlowSelfValidator.IsWarpNode(node) && node.ExpectedDestination is { IsFinite: true } d
            ? d.ToVector3()
            : node.Position.ToVector3();

    private static bool IsJumpOrSteep(Vector3 a, Vector3 b, float maxHoriz)
    {
        var h = HorizDist(a, b);
        if (h > maxHoriz) return true;
        var dy = MathF.Abs(b.Y - a.Y);
        return dy > SteepElevationThresholdY && dy * dy > h * h;
    }

    private static float HorizDist(Vector3 a, Vector3 b) => MathF.Sqrt(Program.HorizDistSq(a, b));

    private static List<FlowArenaBoundsDto> ParseBossAreas(JsonElement? data)
    {
        var list = new List<FlowArenaBoundsDto>();
        if (data is not { ValueKind: JsonValueKind.Object } obj) return list;
        if (!obj.TryGetProperty("BossAreas", out var arr) || arr.ValueKind != JsonValueKind.Array) return list;

        foreach (var item in arr.EnumerateArray())
        {
            if (!item.TryGetProperty("AreaShape", out var shape) || shape.ValueKind != JsonValueKind.Object) continue;
            var shapeType = item.TryGetProperty("AreaShapeType", out var st) && st.TryGetInt32(out var stv) ? stv : -1;
            var typeStr = shape.TryGetProperty("$type", out var ts) ? ts.GetString() ?? "" : "";

            if (shapeType == 0 || typeStr.Contains("CircleShape", StringComparison.OrdinalIgnoreCase))
            {
                if (shape.TryGetProperty("Origin", out var org) && shape.TryGetProperty("Radius", out var rad))
                {
                    var center = ReadVec3(org);
                    var r = rad.GetSingle();
                    if (Program.IsFinite(center) && float.IsFinite(r) && r > 0f)
                    {
                        list.Add(new FlowArenaBoundsDto
                        {
                            Shape = "Circle",
                            Center = Program.ToVec(center),
                            Radius = MathF.Round(r, 2)
                        });
                    }
                }
            }
            else if (shapeType == 1 || typeStr.Contains("RectShape", StringComparison.OrdinalIgnoreCase))
            {
                if (shape.TryGetProperty("First", out var f1)
                    && shape.TryGetProperty("Second", out var f2)
                    && shape.TryGetProperty("Third", out var f3)
                    && shape.TryGetProperty("Fourth", out var f4))
                {
                    var p1 = ReadVec3(f1);
                    var p2 = ReadVec3(f2);
                    var p3 = ReadVec3(f3);
                    var p4 = ReadVec3(f4);
                    if (Program.IsFinite(p1) && Program.IsFinite(p2) && Program.IsFinite(p3) && Program.IsFinite(p4))
                    {
                        var center = (p1 + p2 + p3 + p4) * 0.25f;
                        var e1 = ((p2 - p1) + (p3 - p4)) * 0.5f;
                        var e2 = ((p3 - p2) + (p4 - p1)) * 0.5f;
                        var len1 = MathF.Sqrt(e1.X * e1.X + e1.Z * e1.Z);
                        var len2 = MathF.Sqrt(e2.X * e2.X + e2.Z * e2.Z);
                        if (len1 > 1f && len2 > 1f)
                        {
                            // Choose edge aligned closer to X axis as width for clean ~0 rad rotation.
                            var xScore1 = MathF.Abs(e1.X) / len1;
                            var xScore2 = MathF.Abs(e2.X) / len2;
                            var (wVec, hw, hd) = xScore1 >= xScore2 ? (e1, len1 * 0.5f, len2 * 0.5f) : (e2, len2 * 0.5f, len1 * 0.5f);
                            var rot = MathF.Atan2(wVec.Z, wVec.X);
                            if (rot > MathF.PI * 0.5f) rot -= MathF.PI;
                            if (rot < -MathF.PI * 0.5f) rot += MathF.PI;
                            if (MathF.Abs(rot) < 0.02f) rot = 0f;

                            list.Add(new FlowArenaBoundsDto
                            {
                                Shape = "Rect",
                                Center = Program.ToVec(center),
                                HalfWidth = MathF.Round(hw, 2),
                                HalfDepth = MathF.Round(hd, 2),
                                RotationRad = MathF.Round(rot, 4)
                            });
                        }
                    }
                }
            }
        }
        return list;
    }

    private static Vector3 ReadVec3(JsonElement el)
    {
        var x = el.TryGetProperty("X", out var px) ? px.GetSingle() : (el.TryGetProperty("x", out var px2) ? px2.GetSingle() : 0f);
        var y = el.TryGetProperty("Y", out var py) ? py.GetSingle() : (el.TryGetProperty("y", out var py2) ? py2.GetSingle() : 0f);
        var z = el.TryGetProperty("Z", out var pz) ? pz.GetSingle() : (el.TryGetProperty("z", out var pz2) ? pz2.GetSingle() : 0f);
        return new Vector3(x, y, z);
    }

    private static string GetStringProp(JsonElement? el, string name) =>
        el is { ValueKind: JsonValueKind.Object } obj && obj.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String
            ? p.GetString() ?? string.Empty
            : string.Empty;

    private static float GetFloatProp(JsonElement? el, string name) =>
        el is { ValueKind: JsonValueKind.Object } obj && obj.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number
            ? p.GetSingle()
            : 0f;

    private static int GetIntProp(JsonElement? el, string name) =>
        el is { ValueKind: JsonValueKind.Object } obj && obj.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number
            ? p.GetInt32()
            : -1;

    private static bool GetBoolProp(JsonElement? el, string name) =>
        el is { ValueKind: JsonValueKind.Object } obj && obj.TryGetProperty(name, out var p) && p.ValueKind is JsonValueKind.True;

    private static string? ResolveTrustFilePath(string trustDir, string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return null;
        if (Path.IsPathRooted(fileName) && File.Exists(fileName)) return fileName;
        var direct = Path.Combine(trustDir, fileName);
        if (File.Exists(direct)) return direct;
        return null;
    }

    private static string? ResolveBgPath(DawnEntry? dawn, ExcelSheet<TerritoryType>? terrSheet, uint territoryId)
    {
        if (dawn is not null && !string.IsNullOrWhiteSpace(dawn.BgPath)) return dawn.BgPath;
        if (terrSheet is not null && terrSheet.TryGetRow(territoryId, out var row))
        {
            var bg = row.Bg.ToString();
            if (!string.IsNullOrWhiteSpace(bg)) return bg;
        }
        return null;
    }

    private static ExcelSheet<T>? TryGetExcelSheet<T>(GameData gameData, Language lang) where T : struct, IExcelRow<T>
    {
        try
        {
            return gameData.GetExcelSheet<T>(lang);
        }
        catch
        {
            return null;
        }
    }

    private static FlowDocumentDto? TryReadExistingFlow(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<FlowDocumentDto>(File.ReadAllText(path), AuditReadOptions);
        }
        catch
        {
            return null;
        }
    }

    private static Dictionary<uint, DutyMetaRich> LoadDutyMetadata(string dataDir)
    {
        var map = new Dictionary<uint, DutyMetaRich>();
        var dutiesPath = Path.Combine(dataDir, "metadata", "duties.json");
        if (!File.Exists(dutiesPath)) return map;

        var mechByKey = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var manifestPath = Path.Combine(dataDir, "manifest.json");
        if (File.Exists(manifestPath))
        {
            using var man = JsonDocument.Parse(File.ReadAllText(manifestPath));
            foreach (var e in man.RootElement.GetProperty("entries").EnumerateArray())
            {
                var k = e.GetProperty("dutyKey").GetString() ?? "";
                var m = e.TryGetProperty("mechanicsFile", out var mp) ? mp.GetString() : null;
                mechByKey[k] = m;
            }
        }

        using var doc = JsonDocument.Parse(File.ReadAllText(dutiesPath));
        foreach (var d in doc.RootElement.GetProperty("duties").EnumerateArray())
        {
            var tid = d.GetProperty("territoryId").GetUInt32();
            var cfc = d.GetProperty("contentFinderConditionId").GetUInt32();
            var key = d.GetProperty("dutyKey").GetString() ?? "";
            var ct = d.TryGetProperty("contentType", out var ctp) ? ctp.GetString() ?? "Dungeon" : "Dungeon";
            var partySize = d.TryGetProperty("partySize", out var psp) ? psp.GetInt32() : 4;
            ArenaDto? arena = null;
            if (d.TryGetProperty("defaultArena", out var ap) && ap.ValueKind == JsonValueKind.Object)
            {
                arena = new ArenaDto(
                    Shape: ap.GetProperty("shape").GetInt32(),
                    CenterX: ap.GetProperty("centerX").GetSingle(),
                    CenterZ: ap.GetProperty("centerZ").GetSingle(),
                    HalfWidthOrRadius: ap.GetProperty("halfWidthOrRadius").GetSingle(),
                    HalfLength: ap.GetProperty("halfLength").GetSingle(),
                    RotationRad: ap.GetProperty("rotationRad").GetSingle());
            }
            mechByKey.TryGetValue(key, out var mechFile);
            map[tid] = new DutyMetaRich(key, tid, cfc, ct, partySize, mechFile, arena);
        }
        return map;
    }

    private static List<MechStageInfo> LoadMechanicsStages(string dataDir, string? mechRel)
    {
        if (string.IsNullOrWhiteSpace(mechRel)) return [];
        var full = Path.Combine(dataDir, mechRel.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(full)) return [];
        using var doc = JsonDocument.Parse(File.ReadAllText(full));
        if (!doc.RootElement.TryGetProperty("stages", out var stages) || stages.ValueKind != JsonValueKind.Array)
            return [];

        var list = new List<MechStageInfo>();
        foreach (var s in stages.EnumerateArray())
        {
            var id = s.TryGetProperty("stageId", out var idp) ? idp.GetString() ?? "" : "";
            if (string.IsNullOrWhiteSpace(id)) continue;
            if (TrashStageRegex().IsMatch(id)) continue;

            ArenaDto? arena = null;
            if (s.TryGetProperty("arena", out var ap) && ap.ValueKind == JsonValueKind.Object)
            {
                arena = new ArenaDto(
                    Shape: ap.TryGetProperty("shape", out var sp) ? sp.GetInt32() : 1,
                    CenterX: ap.TryGetProperty("centerX", out var cx) ? cx.GetSingle() : 0f,
                    CenterZ: ap.TryGetProperty("centerZ", out var cz) ? cz.GetSingle() : 0f,
                    HalfWidthOrRadius: ap.TryGetProperty("halfWidthOrRadius", out var hw) ? hw.GetSingle() : 20f,
                    HalfLength: ap.TryGetProperty("halfLength", out var hl) ? hl.GetSingle() : 0f,
                    RotationRad: ap.TryGetProperty("rotationRad", out var rr) ? rr.GetSingle() : 0f);
            }
            list.Add(new MechStageInfo(id, arena));
        }
        return list;
    }

    [GeneratedRegex(@"^d\d{2}0", RegexOptions.IgnoreCase)]
    private static partial Regex TrashStageRegex();

    private sealed class ParsedTrustStep
    {
        public int RawIndex { get; init; }
        public Vector3 Pos { get; init; }
        public string Remark { get; init; } = string.Empty;
        public int ActionType { get; init; }
        public bool IgnoreBattleState { get; init; }
        public bool HumanMove { get; init; }
        public float TimeInSec { get; init; }
        public float WaitTimeInSec { get; init; }
        public float TimeOut { get; init; }
        public float Distance { get; init; }
        public string UnitName { get; init; } = string.Empty;
        public bool FindNearestObject { get; set; }
        public bool NeedYes { get; set; }
        public int BossIndex { get; init; }
        public List<FlowArenaBoundsDto> BossAreas { get; init; } = [];
    }

    private sealed class LgbContext
    {
        public Vector3? VerifiedEntrance { get; set; }
        public List<BossCluster> BossClusters { get; set; } = [];
        public List<RawAnchor> PathCandidates { get; } = [];
        public HashSet<(int FromIdx, int ToIdx)> VerifiedWarps { get; set; } = [];
        public List<RawAnchor> InteractiveObjects { get; } = [];
        public List<RawAnchor> AllNamedInteractables { get; } = [];
        public List<RawAnchor> Treasures { get; } = [];
        public List<Vector3> AllElevationPoints { get; } = [];
        public Dictionary<uint, string> EnglishNames { get; } = [];
    }

    private sealed record StitchGraph(List<RawAnchor> Candidates, HashSet<(int FromIdx, int ToIdx)> Warps);
    private sealed record DutyMetaRich(string DutyKey, uint TerritoryId, uint ContentFinderConditionId, string ContentType, int PartySize, string? MechanicsFile, ArenaDto? DefaultArena);
    private sealed record MechStageInfo(string StageId, ArenaDto? Arena);
    private sealed record ResolvedInteractable(uint BaseId, string UnitName, string DisplayLabel, string Kind, Vector3 AnchorPos, Vector3? WarpLanding, string FailReason);
}
