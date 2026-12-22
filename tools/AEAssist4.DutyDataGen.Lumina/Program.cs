using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Lumina;
using Lumina.Data;
using Lumina.Data.Files;
using Lumina.Data.Parsing.Layer;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace AEAssist4.DutyDataGen.Lumina;

/// <summary>
/// Standalone Lumina/sqpack metadata synchronizer and LGB 3D DutyFlow draft extractor.
/// Zero ProjectReference to src/ so it builds cleanly without locking host MSBuild artifacts.
/// </summary>
public static partial class Program
{
    private const uint ShortcutEObjId = 2000700;
    private const uint ExitPointEObjId = 2000139;
    private const uint BossBoundaryMarkerEObjId = 2002735;
    private const uint BossGateEObjId = 2007457;
    private const float SameFloorDeltaY = 5.0f;
    private const float MaxClusterEdgeHorizY = 75.0f;
    private const float MaxValidJumpHorizY = 120.0f;
    private const float MinAnchorSpacingY = 8.0f;

    public static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            PrintUsage();
            return 1;
        }

        var cmd = args[0].ToLowerInvariant();
        var opts = ParseOptions(args.Skip(1).ToArray());

        try
        {
            return cmd switch
            {
                "sync-metadata" => RunSyncMetadata(opts),
                "extract-flows" => RunExtractFlows(opts),
                _ => UnknownCommand(cmd)
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[DutyDataGen.Lumina] ERROR: {ex.Message}");
            return 2;
        }
    }

    private static int RunSyncMetadata(Dictionary<string, string> opts)
    {
        var gameDir = RequireOption(opts, "game");
        var dataDir = RequireOption(opts, "data");

        var gameData = OpenGameData(gameDir);
        var entries = LoadDawnEntries(gameData);
        Console.WriteLine($"[sync-metadata] Loaded {entries.Count} valid DawnContent entries (Dungeons={entries.Count(e => !e.IsTrial)}, Trials={entries.Count(e => e.IsTrial)}).");

        var dutiesPath = Path.Combine(dataDir, "metadata", "duties.json");
        var manifestPath = Path.Combine(dataDir, "manifest.json");

        var dutiesRoot = JsonNode.Parse(File.ReadAllText(dutiesPath))!.AsObject();
        var manifestRoot = JsonNode.Parse(File.ReadAllText(manifestPath))!.AsObject();
        var dutiesArr = dutiesRoot["duties"]!.AsArray();
        var manifestArr = manifestRoot["entries"]!.AsArray();

        var existingDutyByCfc = new Dictionary<uint, JsonObject>();
        var existingDutyByTerr = new Dictionary<uint, JsonObject>();
        var usedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var node in dutiesArr)
        {
            var obj = node!.AsObject();
            var cfc = obj["contentFinderConditionId"]!.GetValue<uint>();
            var terr = obj["territoryId"]!.GetValue<uint>();
            var key = obj["dutyKey"]!.GetValue<string>();
            existingDutyByCfc[cfc] = obj;
            existingDutyByTerr[terr] = obj;
            usedKeys.Add(key);
        }

        var existingManifestByCfc = new Dictionary<uint, JsonObject>();
        foreach (var node in manifestArr)
        {
            var obj = node!.AsObject();
            existingManifestByCfc[obj["contentFinderConditionId"]!.GetValue<uint>()] = obj;
        }

        var updated = 0;
        var added = 0;
        var mechanicsUpdated = 0;

        foreach (var e in entries)
        {
            if (existingDutyByCfc.TryGetValue(e.ContentFinderConditionId, out var existingDuty))
            {
                var oldTerr = existingDuty["territoryId"]!.GetValue<uint>();
                var key = existingDuty["dutyKey"]!.GetValue<string>();
                var changed = false;
                if (oldTerr != e.TerritoryId)
                {
                    existingDuty["territoryId"] = e.TerritoryId;
                    if (existingManifestByCfc.TryGetValue(e.ContentFinderConditionId, out var existingMan))
                    {
                        existingMan["territoryId"] = e.TerritoryId;
                        if (existingMan["mechanicsFile"]?.GetValue<string>() is { } mechRel)
                        {
                            var mechFull = Path.Combine(dataDir, mechRel.Replace('/', Path.DirectorySeparatorChar));
                            if (File.Exists(mechFull) && UpdateMechanicsTerritoryId(mechFull, oldTerr, e.TerritoryId))
                                mechanicsUpdated++;
                        }
                    }

                    Console.WriteLine($"  UPDATED {key} (CFC={e.ContentFinderConditionId}): TerritoryId {oldTerr} -> {e.TerritoryId}");
                    changed = true;
                }

                var oldParty = existingDuty["partySize"]?.GetValue<int>() ?? 0;
                if (oldParty != e.PartySize)
                {
                    existingDuty["partySize"] = e.PartySize;
                    Console.WriteLine($"  UPDATED {key} (CFC={e.ContentFinderConditionId}): PartySize {oldParty} -> {e.PartySize}");
                    changed = true;
                }

                if (changed) updated++;
                continue;
            }

            if (existingDutyByTerr.ContainsKey(e.TerritoryId))
            {
                Console.WriteLine($"  SKIP collision Terr={e.TerritoryId} CFC={e.ContentFinderConditionId}");
                continue;
            }

            var newKey = BuildUniqueDutyKey(e, usedKeys);
            usedKeys.Add(newKey);

            var newDuty = new JsonObject
            {
                ["dutyKey"] = newKey,
                ["territoryId"] = e.TerritoryId,
                ["contentFinderConditionId"] = e.ContentFinderConditionId,
                ["name"] = BuildAsciiDisplayName(e, newKey),
                ["contentType"] = e.IsTrial ? "Trial" : "Dungeon",
                ["partySize"] = e.PartySize,
                ["isHighEnd"] = false
            };
            dutiesArr.Add(newDuty);

            var newManifest = new JsonObject
            {
                ["dutyKey"] = newKey,
                ["territoryId"] = e.TerritoryId,
                ["contentFinderConditionId"] = e.ContentFinderConditionId,
                ["hasCustomScript"] = false
            };
            manifestArr.Add(newManifest);

            Console.WriteLine($"  ADDED   {newKey} (Terr={e.TerritoryId}, CFC={e.ContentFinderConditionId}, Type={(e.IsTrial ? "Trial" : "Dungeon")}, Trust={e.SupportsTrust})");
            added++;
        }

        // Keep both arrays deterministically sorted by territoryId (ultimates stay at front in manifest).
        SortJsonArrayByTerritory(dutiesArr, keepUltimatesFirst: true);
        SortJsonArrayByTerritory(manifestArr, keepUltimatesFirst: true);

        File.WriteAllText(dutiesPath, dutiesRoot.ToJsonString(FlowJsonOptions.Write), FlowJsonOptions.Utf8NoBom);
        File.WriteAllText(manifestPath, manifestRoot.ToJsonString(FlowJsonOptions.Write), FlowJsonOptions.Utf8NoBom);

        Console.WriteLine($"[sync-metadata] Done: Updated={updated}, Added={added}, MechanicsTerritoryUpdated={mechanicsUpdated}, TotalDuties={dutiesArr.Count}, TotalManifest={manifestArr.Count}.");
        return 0;
    }

    private static int RunExtractFlows(Dictionary<string, string> opts)
    {
        var gameDir = RequireOption(opts, "game");
        var dataDir = RequireOption(opts, "data");
        var reportPath = opts.GetValueOrDefault("report");
        var skipSet = new HashSet<uint> { 1040 }; // Never overwrite hand-verified Haukke Manor 1040.flow.json.

        if (opts.TryGetValue("skip-territories", out var skipRaw))
        {
            foreach (var part in skipRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (uint.TryParse(part, out var tid))
                    skipSet.Add(tid);
            }
        }

        var gameData = OpenGameData(gameDir);
        var dawnEntries = LoadDawnEntries(gameData);
        var eobjNameSheet = gameData.GetExcelSheet<EObjName>()!;
        var eobjSheet = gameData.GetExcelSheet<EObj>()!;
        var dutyMetaByTerr = LoadDutyMetadataByTerritory(Path.Combine(dataDir, "metadata", "duties.json"));
        var flowsDir = Path.Combine(dataDir, "flows");
        Directory.CreateDirectory(flowsDir);

        var generated = new List<object>();
        var skipped = new List<object>();
        var needsCapture = new List<object>();

        foreach (var entry in dawnEntries)
        {
            if (skipSet.Contains(entry.TerritoryId))
            {
                skipped.Add(new { entry.TerritoryId, entry.ContentFinderConditionId, reason = "explicitly_skipped_preserve_manual" });
                continue;
            }

            if (!dutyMetaByTerr.TryGetValue(entry.TerritoryId, out var meta))
            {
                needsCapture.Add(new { entry.TerritoryId, entry.ContentFinderConditionId, entry.ZhName, reason = "missing_metadata_entry" });
                continue;
            }

            var extraction = ExtractFlowFromLgb(gameData, eobjNameSheet, eobjSheet, entry, meta, dataDir);
            if (extraction.Document is null)
            {
                needsCapture.Add(new
                {
                    entry.TerritoryId,
                    entry.ContentFinderConditionId,
                    meta.DutyKey,
                    entry.ZhName,
                    entry.IsTrial,
                    entry.SupportsTrust,
                    reason = extraction.RejectReason,
                    stats = extraction.Stats
                });
                continue;
            }

            // Strictly validate with steep-only warning aligned with DutyFlowValidator Option A.
            var issues = FlowSelfValidator.Validate(extraction.Document, steepOnlyElevationWarning: true);
            var blocking = issues.Where(i => i.IsError || i.Code == "DF_LARGE_ELEVATION_STEP").ToList();
            if (blocking.Count > 0)
            {
                needsCapture.Add(new
                {
                    entry.TerritoryId,
                    entry.ContentFinderConditionId,
                    meta.DutyKey,
                    entry.ZhName,
                    entry.IsTrial,
                    entry.SupportsTrust,
                    reason = $"validation_failed:{blocking[0].Code}:{blocking[0].Message}",
                    errorCount = blocking.Count,
                    stats = extraction.Stats
                });
                continue;
            }

            var outFile = Path.Combine(flowsDir, $"{entry.TerritoryId}.flow.json");
            var json = JsonSerializer.Serialize(extraction.Document, FlowJsonOptions.Write);
            File.WriteAllText(outFile, json, FlowJsonOptions.Utf8NoBom);

            var warnings = issues.Where(i => !i.IsError).ToList();
            generated.Add(new
            {
                entry.TerritoryId,
                entry.ContentFinderConditionId,
                meta.DutyKey,
                entry.ZhName,
                entry.IsTrial,
                entry.SupportsTrust,
                nodeCount = extraction.Document.Nodes.Count,
                bossCount = extraction.Document.Nodes.Count(n => n.Kind == "BossArena"),
                warpCount = extraction.Document.Nodes.Count(FlowSelfValidator.IsWarpNode),
                warningCount = warnings.Count,
                warnings = warnings.Select(w => $"{w.Code}({w.NodeId})").ToArray(),
                file = $"flows/{entry.TerritoryId}.flow.json"
            });
        }

        Console.WriteLine($"[extract-flows] Generated={generated.Count}, Skipped={skipped.Count}, NeedsCapture={needsCapture.Count} (TotalDawn={dawnEntries.Count})");
        foreach (dynamic g in generated)
            Console.WriteLine($"  OK    T={g.TerritoryId,4} C={g.ContentFinderConditionId,4} nodes={g.nodeCount,2} boss={g.bossCount} warp={g.warpCount} warn={g.warningCount} {g.DutyKey}");
        Console.WriteLine("--- Needs In-Game Capture ---");
        foreach (dynamic nc in needsCapture)
            Console.WriteLine($"  MISS  T={nc.TerritoryId,4} C={nc.ContentFinderConditionId,4} {nc.reason}");

        if (!string.IsNullOrWhiteSpace(reportPath))
        {
            var rDir = Path.GetDirectoryName(Path.GetFullPath(reportPath));
            if (!string.IsNullOrEmpty(rDir)) Directory.CreateDirectory(rDir);
            var reportObj = new { generatedCount = generated.Count, skippedCount = skipped.Count, needsCaptureCount = needsCapture.Count, generated, skipped, needsCapture };
            File.WriteAllText(reportPath, JsonSerializer.Serialize(reportObj, FlowJsonOptions.Write), FlowJsonOptions.Utf8NoBom);
            Console.WriteLine($"[extract-flows] Report written to {reportPath}");
        }

        return 0;
    }

    private static ExtractionResult ExtractFlowFromLgb(
        GameData gameData,
        ExcelSheet<EObjName> eobjNameSheet,
        ExcelSheet<EObj> eobjSheet,
        DawnEntry entry,
        DutyMetaInfo meta,
        string dataDir)
    {
        var levelDir = entry.BgPath.Contains('/') ? entry.BgPath[..entry.BgPath.LastIndexOf('/')] : entry.BgPath;
        var pmObjects = LoadLgbObjects(gameData, $"bg/{levelDir}/planmap.lgb");
        var peObjects = LoadLgbObjects(gameData, $"bg/{levelDir}/planevent.lgb");
        var bgObjects = LoadLgbObjects(gameData, $"bg/{levelDir}/bg.lgb");
        var allPlan = pmObjects.Concat(peObjects).ToList();

        var pops = allPlan.Where(o => o.AssetType == LayerEntryType.PopRange)
            .Select(o => new RawAnchor("PopRange", o.InstanceId, 0u, ToSys(o.Transform.Translation), string.Empty, "PopRange", o.Name ?? string.Empty))
            .Where(a => IsFinite(a.Pos))
            .ToList();

        var eobjs = new List<RawAnchor>();
        foreach (var o in allPlan.Where(o => o.AssetType == LayerEntryType.EventObject))
        {
            var pos = ToSys(o.Transform.Translation);
            if (o.Object is not LayerCommon.EventInstanceObject eio || !IsFinite(pos))
                continue;
            var baseId = eio.ParentData.BaseId;
            var name = eobjNameSheet.TryGetRow(baseId, out var nm) ? nm.Singular.ToString() : string.Empty;
            var kind = ClassifyEventObject(baseId, name, eobjSheet);
            eobjs.Add(new RawAnchor("EventObject", o.InstanceId, baseId, pos, name, kind, o.Name ?? string.Empty));
        }

        var eranges = allPlan.Where(o => o.AssetType == LayerEntryType.EventRange)
            .Select(o => new RawAnchor("EventRange", o.InstanceId, 0u, ToSys(o.Transform.Translation), string.Empty, "EventRange", o.Name ?? string.Empty))
            .Where(a => IsFinite(a.Pos))
            .ToList();

        var mranges = allPlan.Where(o => o.AssetType == LayerEntryType.MapRange)
            .Select(o => new RawAnchor("MapRange", o.InstanceId, 0u, ToSys(o.Transform.Translation), string.Empty, "MapRange", o.Name ?? string.Empty))
            .Where(a => IsFinite(a.Pos))
            .ToList();

        var colBoxes = bgObjects.Where(o => o.AssetType == LayerEntryType.CollisionBox)
            .Select(o => ToSys(o.Transform.Translation))
            .Where(IsFinite)
            .ToList();

        var bossStages = LoadMechanicsBossStages(dataDir, meta.MechanicsFile);
        var stats = $"pop={pops.Count},eobj={eobjs.Count},erange={eranges.Count},mrange={mranges.Count},col={colBoxes.Count},bg={bgObjects.Count},stages={bossStages.Count}";

        if (entry.IsTrial)
            return BuildTrialFlow(entry, meta, pops, eobjs, mranges, colBoxes, bossStages, stats);

        return BuildDungeonFlow(entry, meta, pops, eobjs, eranges, mranges, bossStages, stats);
    }

    private static ExtractionResult BuildTrialFlow(
        DawnEntry entry,
        DutyMetaInfo meta,
        List<RawAnchor> pops,
        List<RawAnchor> eobjs,
        List<RawAnchor> mranges,
        List<Vector3> colBoxes,
        List<string> bossStages,
        string stats)
    {
        // Trials are single-arena duties: require a real non-zero elevation anchor or verified DefaultArena.
        var centerRef = meta.DefaultArena is { } da
            ? new Vector3(da.CenterX, 0f, da.CenterZ)
            : Vector3.Zero;

        var elevCandidates = pops.Select(p => p.Pos)
            .Concat(eobjs.Select(e => e.Pos))
            .Concat(mranges.Select(m => m.Pos))
            .Concat(colBoxes)
            .Where(IsFinite)
            .ToList();

        if (elevCandidates.Count == 0 && meta.DefaultArena is null)
            return new ExtractionResult(null, "no_lgb_or_arena_anchors", stats);

        // Pick closest real LGB anchor to the arena center (or first PopRange) for authentic Y elevation.
        var hasArena = meta.DefaultArena is not null;
        var spawn = pops.Count > 0
            ? (hasArena ? pops.OrderBy(p => HorizDistSq(p.Pos, centerRef)).First().Pos : pops[0].Pos)
            : (elevCandidates.Count > 0 ? elevCandidates.OrderBy(p => HorizDistSq(p, centerRef)).First() : centerRef);

        var arenaCenter = hasArena
            ? new Vector3(meta.DefaultArena!.CenterX, spawn.Y, meta.DefaultArena.CenterZ)
            : spawn;

        var nodes = new List<FlowNodeDto>();
        if (MathF.Sqrt(HorizDistSq(spawn, arenaCenter)) > 2.5f && MathF.Sqrt(HorizDistSq(spawn, arenaCenter)) <= MaxValidJumpHorizY)
        {
            nodes.Add(new FlowNodeDto
            {
                Id = "trial_spawn",
                Kind = "PullAnchor",
                Position = ToVec(spawn),
                ToleranceYalms = 2.5f,
                ClearRadiusYalms = 10f,
                PullPolicy = "NpcTankLead"
            });
        }

        nodes.Add(new FlowNodeDto
        {
            Id = bossStages.Count > 0 ? $"boss_1_{SanitizeId(bossStages[0])}" : "boss_1",
            Kind = "BossArena",
            Position = ToVec(arenaCenter),
            ToleranceYalms = 3f,
            BossKey = bossStages.Count > 0 ? bossStages[0] : meta.DutyKey,
            PrimaryBossDataId = 0u,
            ArenaBounds = meta.DefaultArena is { } a ? ToFlowArena(a, arenaCenter.Y) : new FlowArenaBoundsDto { Shape = "Unbounded", Center = ToVec(arenaCenter) },
            WaitForParty = true,
            PartyGatherDistanceYalms = 18f
        });

        // Single-arena trial check: reject multi-room trials (like Porta Decumana 1048 with 46 PopRanges).
        if (pops.Count > 6)
            return new ExtractionResult(null, $"trial_has_multiple_zones_pops({pops.Count})_needs_capture", stats);

        var hasNonZeroY = nodes.Any(n => MathF.Abs(n.Position.Y) > 0.01f);
        var doc = new FlowDocumentDto
        {
            SchemaVersion = 1,
            TerritoryId = entry.TerritoryId,
            ContentFinderConditionId = entry.ContentFinderConditionId,
            DutyKey = meta.DutyKey,
            DisplayName = meta.DutyKey,
            MinLevel = Math.Clamp(entry.MinLevel, 1, 100),
            PartySize = entry.PartySize,
            SupportsTrust = entry.SupportsTrust,
            SupportsDutySupport = true,
            SupportsDutyFinder = true,
            AllowZeroElevation = !hasNonZeroY && elevCandidates.Count > 0, // Single flat trial arena verified against client LGB.
            RoleProfiles = DefaultRoleProfiles.Create(),
            Nodes = nodes
        };

        return new ExtractionResult(doc, string.Empty, stats);
    }

    private static ExtractionResult BuildDungeonFlow(
        DawnEntry entry,
        DutyMetaInfo meta,
        List<RawAnchor> pops,
        List<RawAnchor> eobjs,
        List<RawAnchor> eranges,
        List<RawAnchor> mranges,
        List<string> bossStages,
        string stats)
    {
        if (pops.Count == 0)
            return new ExtractionResult(null, "no_poprange_spawn", stats);

        // Identify dungeon exit point (final boss room marker) and boss seal gates (2007457) / room markers (2002735).
        var exitPoint = eobjs.FirstOrDefault(e => e.BaseId == ExitPointEObjId);
        var shortcuts = eobjs.Where(e => e.BaseId == ShortcutEObjId).ToList();
        var portalOrLift = eobjs.Where(e => e.Kind is "Portal" or "Lift").ToList();
        var bossMarkers = eobjs.Where(e => e.BaseId == BossBoundaryMarkerEObjId).ToList();
        var bossGates = eobjs.Where(e => e.BaseId == BossGateEObjId).ToList();

        // Cluster boss gates / markers to find genuine BossArena centers.
        var bossClusters = DetectBossArenas(bossMarkers, bossGates, pops, exitPoint, meta.DefaultArena);

        // Entry spawn: prefer PopRange farthest from exitPoint (or first PopRange if no exitPoint).
        var startPop = exitPoint is not null
            ? pops.OrderByDescending(p => Vector3.DistanceSquared(p.Pos, exitPoint.Pos)).First()
            : pops[0];

        // Collect real ground anchors from planmap.lgb / planevent.lgb (exclude wipe-recovery Shortcut 2000700).
        var allCandidates = new List<RawAnchor>();
        allCandidates.AddRange(pops);
        allCandidates.AddRange(mranges);
        allCandidates.AddRange(eranges);
        allCandidates.AddRange(portalOrLift);
        allCandidates.AddRange(bossMarkers);
        allCandidates.AddRange(eobjs.Where(e => e.Kind is "Door" or "Lever"));

        // Build real 3D elevation check: refuse dungeons where all extracted planmap points collapsed to Y=0.
        var nonZeroCount = allCandidates.Count(c => MathF.Abs(c.Pos.Y) > 0.01f);
        if (nonZeroCount == 0)
            return new ExtractionResult(null, "all_lgb_anchors_y_zero", stats);

        // Build end target: exitPoint (preferred) or farthest boss arena center.
        var endTarget = exitPoint?.Pos
            ?? (bossClusters.Count > 0 ? bossClusters[^1].Center : allCandidates.OrderByDescending(c => Vector3.DistanceSquared(c.Pos, startPop.Pos)).First().Pos);

        // Cluster connected anchors into 3D floor-connected components (same floor |dY|<=5y, horizontal<=75y).
        var nodes = allCandidates;
        var startIdx = nodes.IndexOf(startPop);
        var endIdx = FindClosestIndex(nodes, endTarget);
        if (startIdx < 0 || endIdx < 0)
            return new ExtractionResult(null, "cannot_locate_start_or_end", stats);

        // STRICT ZERO-FAKE-WARP: only allow real walking edges OR explicit Portal/Lift EventObjects with non-zero BaseId.
        // Never allow dataId=0 EventRange or wipe-recovery Shortcut (2000700) to skip across a dungeon.
        var path = FindConnectedPath(nodes, startIdx, endIdx, out var rejectReason);
        if (path is null || path.Count < 2)
            return new ExtractionResult(null, rejectReason, stats);

        // Convert the ordered real 3D path into DutyFlowNode[] with explicit Shortcut/Transition nodes on real warps.
        var flowNodes = new List<FlowNodeDto>();
        var bossAdded = new HashSet<int>();
        var seq = 0;

        for (var i = 0; i < path.Count; i++)
        {
            var cur = path[i];
            var next = i + 1 < path.Count ? path[i + 1] : null;

            // Check if this step is a warp jump to next.
            var isWarpStep = next is not null && !IsWalkableEdge(cur.Anchor.Pos, next.Anchor.Pos);
            if (isWarpStep && next is not null)
            {
                var isShortcut = cur.Anchor.BaseId == ShortcutEObjId;
                var kind = cur.Anchor.Kind is "Portal" or "Lift"
                    ? "Interactable"
                    : isShortcut ? "Shortcut" : "Transition";

                var warpNode = new FlowNodeDto
                {
                    Id = $"warp_{++seq}_{(cur.Anchor.BaseId != 0 ? cur.Anchor.BaseId.ToString() : cur.Anchor.Source.ToLowerInvariant())}",
                    Kind = kind,
                    Position = ToVec(cur.Anchor.Pos),
                    ToleranceYalms = 2.5f,
                    DataId = cur.Anchor.BaseId,
                    InteractableKind = cur.Anchor.Kind is "Portal" ? "Portal" : cur.Anchor.Kind is "Lift" ? "Lift" : isShortcut ? "Shortcut" : "Generic",
                    RequiresYesNo = false,
                    MaxInteractDistanceYalms = 3.5f,
                    SearchRadiusYalms = 15f,
                    TransitionMinDisplacementYalms = 12f,
                    TransitionTimeoutSec = 20f,
                    ExpectedDestination = ToVec(next.Anchor.Pos)
                };
                if (kind == "Interactable")
                {
                    warpNode.AllowInCombat = false;
                    warpNode.InteractTimeoutSec = 15f;
                }

                flowNodes.Add(warpNode);
                continue;
            }

            // Skip intermediate anchors that sit too close to the previous emitted non-boss node.
            var matchedBossIdx = FindMatchingBossCluster(bossClusters, cur.Anchor.Pos, 18f);
            if (matchedBossIdx >= 0 && bossAdded.Add(matchedBossIdx))
            {
                var bc = bossClusters[matchedBossIdx];
                var stageName = matchedBossIdx < bossStages.Count ? bossStages[matchedBossIdx] : $"{meta.DutyKey}_b{matchedBossIdx + 1}";
                flowNodes.Add(new FlowNodeDto
                {
                    Id = $"boss_{bossAdded.Count}_{SanitizeId(stageName)}",
                    Kind = "BossArena",
                    Position = ToVec(bc.Center),
                    ToleranceYalms = 3f,
                    BossKey = stageName,
                    PrimaryBossDataId = 0u,
                    ArenaBounds = bc.Bounds,
                    WaitForParty = true,
                    PartyGatherDistanceYalms = 18f
                });
                continue;
            }

            if (flowNodes.Count > 0)
            {
                var prev = flowNodes[^1];
                var d = Vector3.Distance(prev.Position.ToVector3(), cur.Anchor.Pos);
                if (d < MinAnchorSpacingY && i != path.Count - 1)
                    continue;

                // Ensure any long same-floor edge (>55y) is still within 120y without inventing fake Y=0.
                // Since we only use real LGB anchors, we keep the node as-is.
            }

            flowNodes.Add(new FlowNodeDto
            {
                Id = $"wp_{++seq}_{SanitizeId(cur.Anchor.Source)}",
                Kind = "PullAnchor",
                Position = ToVec(cur.Anchor.Pos),
                ToleranceYalms = 2.5f,
                ClearRadiusYalms = 18f,
                PullPolicy = "NpcTankLead"
            });
        }

        // Ensure every dungeon flow has at least one BossArena near exitPoint or final node.
        if (!flowNodes.Any(n => n.Kind == "BossArena"))
        {
            if (bossClusters.Count > 0)
            {
                var last = bossClusters[^1];
                if (flowNodes.Count > 0 && HorizDistSq(flowNodes[^1].Position.ToVector3(), last.Center) <= MaxValidJumpHorizY * MaxValidJumpHorizY)
                {
                    var stage = bossStages.Count > 0 ? bossStages[^1] : $"{meta.DutyKey}_boss";
                    flowNodes.Add(new FlowNodeDto
                    {
                        Id = $"boss_1_{SanitizeId(stage)}",
                        Kind = "BossArena",
                        Position = ToVec(last.Center),
                        ToleranceYalms = 3f,
                        BossKey = stage,
                        PrimaryBossDataId = 0u,
                        ArenaBounds = last.Bounds,
                        WaitForParty = true,
                        PartyGatherDistanceYalms = 18f
                    });
                }
            }
            else if (exitPoint is not null && flowNodes.Count > 0)
            {
                // Promote final node to BossArena only if it is genuinely at the dungeon exit area.
                var lastNode = flowNodes[^1];
                if (lastNode.Kind == "PullAnchor" && HorizDistSq(lastNode.Position.ToVector3(), exitPoint.Pos) <= 45f * 45f)
                {
                    var stage = bossStages.Count > 0 ? bossStages[^1] : $"{meta.DutyKey}_final_boss";
                    lastNode.Id = $"boss_1_{SanitizeId(stage)}";
                    lastNode.Kind = "BossArena";
                    lastNode.ToleranceYalms = 3f;
                    lastNode.BossKey = stage;
                    lastNode.PrimaryBossDataId = 0u;
                    lastNode.ClearRadiusYalms = null;
                    lastNode.PullPolicy = null;
                    lastNode.ArenaBounds = meta.DefaultArena is { } a ? ToFlowArena(a, lastNode.Position.Y) : new FlowArenaBoundsDto { Shape = "Circle", Center = lastNode.Position, Radius = 20f };
                    lastNode.WaitForParty = true;
                    lastNode.PartyGatherDistanceYalms = 18f;
                }
            }
        }

        if (flowNodes.Count < 3)
            return new ExtractionResult(null, $"too_few_connected_nodes({flowNodes.Count})", stats);

        if (!flowNodes.Any(n => n.Kind == "BossArena"))
            return new ExtractionResult(null, "no_boss_arena_identified", stats);

        // Require non-zero elevation for real multi-node dungeon flows.
        if (flowNodes.All(n => MathF.Abs(n.Position.Y) <= 0.01f && (n.ExpectedDestination is null || MathF.Abs(n.ExpectedDestination.Y) <= 0.01f)))
            return new ExtractionResult(null, "flow_collapsed_to_y_zero", stats);

        var doc = new FlowDocumentDto
        {
            SchemaVersion = 1,
            TerritoryId = entry.TerritoryId,
            ContentFinderConditionId = entry.ContentFinderConditionId,
            DutyKey = meta.DutyKey,
            DisplayName = meta.DutyKey,
            MinLevel = Math.Clamp(entry.MinLevel, 1, 100),
            PartySize = 4,
            SupportsTrust = entry.SupportsTrust,
            SupportsDutySupport = true,
            SupportsDutyFinder = true,
            AllowZeroElevation = false,
            RoleProfiles = DefaultRoleProfiles.Create(),
            Nodes = flowNodes
        };

        return new ExtractionResult(doc, string.Empty, stats);
    }

    private static List<PathStep>? FindConnectedPath(List<RawAnchor> nodes, int startIdx, int endIdx, out string rejectReason)
    {
        var n = nodes.Count;
        var dist = new float[n];
        var prev = new int[n];
        var visited = new bool[n];
        Array.Fill(dist, float.PositiveInfinity);
        Array.Fill(prev, -1);
        dist[startIdx] = 0f;

        var pq = new PriorityQueue<int, float>();
        pq.Enqueue(startIdx, 0f);

        while (pq.Count > 0)
        {
            var u = pq.Dequeue();
            if (visited[u]) continue;
            visited[u] = true;
            if (u == endIdx) break;

            var a = nodes[u];
            // Only explicit Portal/Lift EventObjects with real BaseId != 0 may bridge disconnected areas.
            var canWarpOut = a.BaseId != 0u && a.Kind is "Portal" or "Lift";

            for (var v = 0; v < n; v++)
            {
                if (v == u || visited[v]) continue;
                var b = nodes[v];
                var walkable = IsWalkableEdge(a.Pos, b.Pos);
                var warpable = canWarpOut && b.Source == "PopRange" && Vector3.Distance(a.Pos, b.Pos) > 12f;

                if (!walkable && !warpable)
                    continue;

                var hDist = MathF.Sqrt(HorizDistSq(a.Pos, b.Pos));
                var dy = MathF.Abs(a.Pos.Y - b.Pos.Y);
                var cost = walkable
                    ? hDist + dy * 1.5f + 2f
                    : 80f + hDist * 0.25f;

                var nd = dist[u] + cost;
                if (nd < dist[v])
                {
                    dist[v] = nd;
                    prev[v] = u;
                    pq.Enqueue(v, nd);
                }
            }
        }

        if (float.IsPositiveInfinity(dist[endIdx]))
        {
            rejectReason = "disconnected_lgb_graph_needs_capture";
            return null;
        }

        var path = new List<PathStep>();
        for (var cur = endIdx; cur != -1; cur = prev[cur])
            path.Add(new PathStep(nodes[cur]));
        path.Reverse();
        rejectReason = string.Empty;
        return path;
    }

    private static bool IsWalkableEdge(Vector3 a, Vector3 b)
    {
        var h = MathF.Sqrt(HorizDistSq(a, b));
        if (h > MaxClusterEdgeHorizY) return false;
        var dy = MathF.Abs(a.Y - b.Y);
        // Same floor OR genuine walkable ramp/staircase (slope <= 1.0).
        return dy <= SameFloorDeltaY || dy <= h;
    }

    private static List<BossCluster> DetectBossArenas(
        List<RawAnchor> bossMarkers,
        List<RawAnchor> bossGates,
        List<RawAnchor> pops,
        RawAnchor? exitPoint,
        ArenaDto? defaultArena)
    {
        var clusters = new List<BossCluster>();
        var usedGates = new HashSet<int>();

        // Group boss seal gates (2007457) that sit within 55y of each other and same floor (|dY|<=8y).
        for (var i = 0; i < bossGates.Count; i++)
        {
            if (usedGates.Contains(i)) continue;
            var group = new List<Vector3> { bossGates[i].Pos };
            usedGates.Add(i);

            for (var j = i + 1; j < bossGates.Count; j++)
            {
                if (usedGates.Contains(j)) continue;
                var p = bossGates[j].Pos;
                if (group.Any(g => MathF.Abs(g.Y - p.Y) <= 8f && MathF.Sqrt(HorizDistSq(g, p)) <= 55f))
                {
                    group.Add(p);
                    usedGates.Add(j);
                }
            }

            if (group.Count < 2) continue;
            var avg = group.Aggregate(Vector3.Zero, static (acc, v) => acc + v) / group.Count;
            var maxR = group.Max(g => MathF.Sqrt(HorizDistSq(g, avg)));
            var radius = Math.Clamp(maxR, 12f, 30f);

            // Refine center using nearby PopRange or BossBoundaryMarker if present.
            var nearbyPop = pops.Where(p => MathF.Abs(p.Pos.Y - avg.Y) <= 8f && MathF.Sqrt(HorizDistSq(p.Pos, avg)) <= radius + 5f)
                .OrderBy(p => HorizDistSq(p.Pos, avg))
                .FirstOrDefault();
            var center = nearbyPop is not null ? new Vector3(avg.X, nearbyPop.Pos.Y, avg.Z) : avg;

            clusters.Add(new BossCluster(center, new FlowArenaBoundsDto
            {
                Shape = "Circle",
                Center = ToVec(center),
                Radius = MathF.Round(radius, 1)
            }));
        }

        // Fallback: use boss boundary markers (2002735) when no seal gates exist.
        if (clusters.Count == 0 && bossMarkers.Count > 0)
        {
            foreach (var m in bossMarkers)
            {
                if (clusters.Any(c => HorizDistSq(c.Center, m.Pos) < 35f * 35f && MathF.Abs(c.Center.Y - m.Pos.Y) < 8f))
                    continue;
                clusters.Add(new BossCluster(m.Pos, new FlowArenaBoundsDto
                {
                    Shape = "Circle",
                    Center = ToVec(m.Pos),
                    Radius = 20f
                }));
            }
        }

        // Sort clusters so final boss near exitPoint is last.
        if (exitPoint is not null && clusters.Count > 1)
            clusters.Sort((a, b) => Vector3.DistanceSquared(b.Center, exitPoint.Pos).CompareTo(Vector3.DistanceSquared(a.Center, exitPoint.Pos)));

        // If we have a verified defaultArena from metadata, apply it to the closest matching cluster.
        if (defaultArena is not null && clusters.Count > 0)
        {
            var daVec = new Vector3(defaultArena.CenterX, 0f, defaultArena.CenterZ);
            var idx = -1;
            var best = 35f * 35f;
            for (var i = 0; i < clusters.Count; i++)
            {
                var d = HorizDistSq(clusters[i].Center, daVec);
                if (d < best) { best = d; idx = i; }
            }
            if (idx >= 0)
                clusters[idx] = clusters[idx] with { Bounds = ToFlowArena(defaultArena, clusters[idx].Center.Y) };
        }

        return clusters;
    }

    private static int FindMatchingBossCluster(List<BossCluster> clusters, Vector3 pos, float maxDistY)
    {
        var maxSq = maxDistY * maxDistY;
        for (var i = 0; i < clusters.Count; i++)
        {
            if (MathF.Abs(clusters[i].Center.Y - pos.Y) <= 8f && HorizDistSq(clusters[i].Center, pos) <= maxSq)
                return i;
        }
        return -1;
    }

    private static readonly string[] LiftTokens = ["\u5347\u964d", "\u7535\u68af", "Lift", "Elevator"];
    private static readonly string[] PortalTokens = ["\u4f20\u9001", "\u9b54\u6cd5\u9635", "\u9b54\u529b\u5954\u6d41", "Portal", "Teleporter", "Aetherial Flow"];
    private static readonly string[] DoorTokens = ["\u95e8", "\u95f8", "Door", "Gate"];
    private static readonly string[] LeverTokens = ["\u5f00\u5173", "\u62c9\u6746", "Lever", "Switch"];

    private static string ClassifyEventObject(uint baseId, string name, ExcelSheet<EObj> eobjSheet)
    {
        if (baseId == ShortcutEObjId) return "Shortcut";
        if (ContainsAny(name, LiftTokens)) return "Lift";
        if (ContainsAny(name, PortalTokens)) return "Portal";
        if (ContainsAny(name, DoorTokens)) return "Door";
        if (ContainsAny(name, LeverTokens)) return "Lever";
        return "Generic";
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

    private static List<LayerCommon.InstanceObject> LoadLgbObjects(GameData gameData, string path)
    {
        if (!gameData.FileExists(path)) return [];
        var lgb = gameData.GetFile<LgbFile>(path);
        if (lgb is null) return [];
        return lgb.Layers.SelectMany(l => l.InstanceObjects).ToList();
    }

    private static GameData OpenGameData(string gameDir)
    {
        var sqpack = Directory.Exists(Path.Combine(gameDir, "sqpack"))
            ? Path.Combine(gameDir, "sqpack")
            : Directory.Exists(Path.Combine(gameDir, "game", "sqpack"))
                ? Path.Combine(gameDir, "game", "sqpack")
                : gameDir;

        if (!Directory.Exists(sqpack))
            throw new DirectoryNotFoundException($"sqpack directory not found under: {gameDir}");

        return new GameData(sqpack, new LuminaOptions
        {
            DefaultExcelLanguage = Language.ChineseSimplified
        });
    }

    private static List<DawnEntry> LoadDawnEntries(GameData gameData)
    {
        var dawn = gameData.GetExcelSheet<DawnContent>()!;
        var seenCfc = new HashSet<uint>();
        var list = new List<DawnEntry>();

        foreach (var row in dawn)
        {
            if (!row.Content.IsValid || row.Content.RowId == 0) continue;
            var cfc = row.Content.Value;
            if (!cfc.TerritoryType.IsValid || cfc.TerritoryType.RowId == 0) continue;
            if (!seenCfc.Add(cfc.RowId)) continue;

            var terr = cfc.TerritoryType.Value;
            var ctId = cfc.ContentType.IsValid ? cfc.ContentType.RowId : 0u;
            var bg = terr.Bg.ToString();
            if (string.IsNullOrWhiteSpace(bg)) continue;
            var cmt = cfc.ContentMemberType.IsValid ? cfc.ContentMemberType.Value : default;
            var rawSize = cmt.HealersPerParty + cmt.TanksPerParty + cmt.MeleesPerParty + cmt.RangedPerParty;
            var partySize = rawSize > 0 ? rawSize : (ctId == 4 ? 8 : 4);

            list.Add(new DawnEntry(
                RowId: row.RowId,
                TerritoryId: terr.RowId,
                ContentFinderConditionId: cfc.RowId,
                MinLevel: cfc.ClassJobLevelRequired,
                PartySize: partySize,
                IsTrial: ctId == 4,
                SupportsTrust: row.Unknown13,
                BgPath: bg,
                ZhName: cfc.Name.ToString()));
        }

        return list.OrderBy(e => e.TerritoryId).ToList();
    }

    private static Dictionary<uint, DutyMetaInfo> LoadDutyMetadataByTerritory(string dutiesPath)
    {
        var map = new Dictionary<uint, DutyMetaInfo>();
        using var doc = JsonDocument.Parse(File.ReadAllText(dutiesPath));
        var manifestPath = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(dutiesPath)!)!, "manifest.json");
        var mechByKey = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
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

        foreach (var d in doc.RootElement.GetProperty("duties").EnumerateArray())
        {
            var tid = d.GetProperty("territoryId").GetUInt32();
            var key = d.GetProperty("dutyKey").GetString() ?? "";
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
            map[tid] = new DutyMetaInfo(key, tid, mechFile, arena);
        }

        return map;
    }

    private static List<string> LoadMechanicsBossStages(string dataDir, string? mechRel)
    {
        if (string.IsNullOrWhiteSpace(mechRel)) return [];
        var full = Path.Combine(dataDir, mechRel.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(full)) return [];
        using var doc = JsonDocument.Parse(File.ReadAllText(full));
        if (!doc.RootElement.TryGetProperty("stages", out var stages) || stages.ValueKind != JsonValueKind.Array)
            return [];
        return stages.EnumerateArray()
            .Select(s => s.TryGetProperty("stageId", out var id) ? id.GetString() ?? "" : "")
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .ToList();
    }

    private static bool UpdateMechanicsTerritoryId(string path, uint oldTerr, uint newTerr)
    {
        var text = File.ReadAllText(path);
        var pattern = $"\"territoryId\": {oldTerr}";
        if (!text.Contains(pattern, StringComparison.Ordinal))
            return false;
        var updated = text.Replace(pattern, $"\"territoryId\": {newTerr}", StringComparison.Ordinal);
        File.WriteAllText(path, updated, FlowJsonOptions.Utf8NoBom);
        return true;
    }

    private static string BuildUniqueDutyKey(DawnEntry e, HashSet<string> usedKeys)
    {
        // Deterministic ASCII key derived from bg code + territoryId (e.g. d_y6d1_1167 / t_x6t1_1195).
        var leaf = e.BgPath.Contains('/') ? e.BgPath[(e.BgPath.LastIndexOf('/') + 1)..] : e.BgPath;
        leaf = SanitizeId(leaf);
        var prefix = e.IsTrial ? "t" : "d";
        var candidate = $"{prefix}_{leaf}_{e.TerritoryId}";
        if (usedKeys.Contains(candidate))
            candidate = $"{prefix}_{leaf}_{e.TerritoryId}_{e.ContentFinderConditionId}";
        return candidate;
    }

    private static string BuildAsciiDisplayName(DawnEntry e, string key) =>
        $"{(e.IsTrial ? "Trial" : "Dungeon")} {e.TerritoryId} (CFC {e.ContentFinderConditionId})";

    private static void SortJsonArrayByTerritory(JsonArray arr, bool keepUltimatesFirst)
    {
        var items = arr.Select(n => n!.DeepClone().AsObject()).ToList();
        var ultimates = keepUltimatesFirst
            ? items.Where(o => o.TryGetPropertyValue("contentType", out var ct) && ct?.GetValue<string>() == "Ultimate"
                || (o.TryGetPropertyValue("hasCustomScript", out var hs) && hs?.GetValue<bool>() == true)).ToList()
            : [];
        var ultSet = new HashSet<uint>(ultimates.Select(o => o["territoryId"]!.GetValue<uint>()));
        var rest = items.Where(o => !ultSet.Contains(o["territoryId"]!.GetValue<uint>()))
            .OrderBy(o => o["territoryId"]!.GetValue<uint>())
            .ToList();

        arr.Clear();
        foreach (var u in ultimates) arr.Add(u);
        foreach (var r in rest) arr.Add(r);
    }

    private static FlowArenaBoundsDto ToFlowArena(ArenaDto a, float y) => a.Shape switch
    {
        1 => new FlowArenaBoundsDto { Shape = "Circle", Center = new Vec3Dto(a.CenterX, y, a.CenterZ), Radius = MathF.Round(a.HalfWidthOrRadius, 2) },
        2 => new FlowArenaBoundsDto { Shape = "Rect", Center = new Vec3Dto(a.CenterX, y, a.CenterZ), HalfWidth = MathF.Round(a.HalfWidthOrRadius, 2), HalfDepth = MathF.Round(a.HalfLength > 0f ? a.HalfLength : a.HalfWidthOrRadius, 2), RotationRad = MathF.Round(a.RotationRad, 4) },
        _ => new FlowArenaBoundsDto { Shape = "Circle", Center = new Vec3Dto(a.CenterX, y, a.CenterZ), Radius = MathF.Round(MathF.Max(12f, a.HalfWidthOrRadius), 2) }
    };

    private static int FindClosestIndex(List<RawAnchor> list, Vector3 target)
    {
        var bestIdx = -1;
        var bestDist = float.PositiveInfinity;
        for (var i = 0; i < list.Count; i++)
        {
            var d = Vector3.DistanceSquared(list[i].Pos, target);
            if (d < bestDist) { bestDist = d; bestIdx = i; }
        }
        return bestIdx;
    }

    private static Vector3 ToSys(global::Lumina.Data.Parsing.Common.Vector3 v) => new(v.X, v.Y, v.Z);
    private static Vec3Dto ToVec(Vector3 v) => new(v.X, v.Y, v.Z);
    private static bool IsFinite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
    private static float HorizDistSq(Vector3 a, Vector3 b) => (a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z);

    private static string SanitizeId(string raw)
    {
        var s = NonIdChars().Replace(raw.ToLowerInvariant(), "_").Trim('_');
        return string.IsNullOrEmpty(s) ? "node" : s;
    }

    [GeneratedRegex("[^a-z0-9_]+")]
    private static partial Regex NonIdChars();

    private static string RequireOption(Dictionary<string, string> opts, string key)
    {
        if (!opts.TryGetValue(key, out var val) || string.IsNullOrWhiteSpace(val))
            throw new ArgumentException($"Missing required option --{key}");
        return val;
    }

    private static Dictionary<string, string> ParseOptions(string[] args)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal)) continue;
            var key = args[i][2..];
            if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                map[key] = args[++i];
            else
                map[key] = "true";
        }
        return map;
    }

    private static int UnknownCommand(string cmd)
    {
        Console.Error.WriteLine($"Unknown command: {cmd}");
        PrintUsage();
        return 1;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("AEAssist4.DutyDataGen.Lumina - Standalone DawnContent & LGB 3D Flow extractor");
        Console.WriteLine("Usage:");
        Console.WriteLine("  sync-metadata --game <ffxiv-game-dir> --data <data/duties>");
        Console.WriteLine("  extract-flows --game <ffxiv-game-dir> --data <data/duties> [--skip-territories 1040] [--report <json>]");
    }

    private sealed record DawnEntry(uint RowId, uint TerritoryId, uint ContentFinderConditionId, int MinLevel, int PartySize, bool IsTrial, bool SupportsTrust, string BgPath, string ZhName);
    private sealed record ArenaDto(int Shape, float CenterX, float CenterZ, float HalfWidthOrRadius, float HalfLength, float RotationRad);
    private sealed record DutyMetaInfo(string DutyKey, uint TerritoryId, string? MechanicsFile, ArenaDto? DefaultArena);
    private sealed record RawAnchor(string Source, uint InstanceId, uint BaseId, Vector3 Pos, string EObjName, string Kind, string LayerName);
    private sealed record PathStep(RawAnchor Anchor);
    private sealed record BossCluster(Vector3 Center, FlowArenaBoundsDto Bounds);
    private sealed record ExtractionResult(FlowDocumentDto? Document, string RejectReason, string Stats);
}
