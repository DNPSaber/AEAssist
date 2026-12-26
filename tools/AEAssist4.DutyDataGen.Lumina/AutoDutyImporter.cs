using System.Globalization;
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
/// Converts downloaded erdelf/AutoDuty path JSON files into validated DutyFlowDocument v1 JSONs
/// enriched with CN Lumina DawnContent metadata, LGB EventObject lookups, and each duty's
/// existing C# encounter script boss OIDs and concrete ArenaBounds.
/// Never overwrites existing flow files.
/// </summary>
internal static partial class AutoDutyImporter
{
    private const float MaxSegmentHorizY = 95f;
    private const float MaxHardJumpHorizY = 120f;
    private const float SteepElevationThresholdY = 15f;
    private const float DuplicatePointHorizY = 2.0f;
    private const float DuplicatePointDeltaY = 2.5f;
    private const float BossInsetYalms = 3.2f;

    private static readonly JsonSerializerOptions ReadOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static readonly string[] PortalTokens =
    [
        "\u4f20\u9001", "\u9b54\u6cd5\u9635", "\u9b54\u529b\u7684\u5954\u6d41", "\u9b54\u529b\u5954\u6d41",
        "\u626d\u66f2\u7a7a\u95f4", "Portal", "Teleporter", "Aetherial Flow", "Flow", "Distortion", "Waypoint",
        "Transfer", "Transport", "Transporter", "Exit", "Shortcut"
    ];

    private static readonly string[] LiftTokens =
    [
        "\u5347\u964d", "\u7535\u68af", "Lift", "Elevator", "Platform", "Hoist"
    ];

    private static readonly string[] DoorTokens =
    [
        "\u95e8", "\u95f8", "\u7ed3\u754c", "Door", "Gate", "Barrier", "Seal", "Hatch", "Bulkhead", "Cell"
    ];

    private static readonly string[] LeverTokens =
    [
        "\u5f00\u5173", "\u62c9\u6746", "\u7ec8\u7aef", "\u88c5\u7f6e", "\u63a7\u5236",
        "Lever", "Switch", "Terminal", "Console", "Mechanism", "Detonator", "Device", "Pedestal", "Button"
    ];

    public static int Run(Dictionary<string, string> opts)
    {
        var gameDir = RequireOption(opts, "game");
        var dataDir = RequireOption(opts, "data");
        var autoDutyDir = RequireOption(opts, "autoduty-dir");
        var reportPath = opts.GetValueOrDefault("report") ?? Path.Combine("artifacts", "handoff", "import-autoduty-report.json");

        HashSet<uint>? territoryFilter = null;
        if (opts.TryGetValue("territories", out var rawTerrs) && !string.IsNullOrWhiteSpace(rawTerrs))
        {
            territoryFilter = [];
            foreach (var part in rawTerrs.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!uint.TryParse(part, out var tid) || tid == 0u)
                    throw new ArgumentException($"Invalid territoryId in --territories: '{part}'.");
                territoryFilter.Add(tid);
            }
        }

        if (!Directory.Exists(autoDutyDir))
            throw new DirectoryNotFoundException($"AutoDuty directory not found: {autoDutyDir}");

        var autoDutyFiles = IndexAutoDutyFiles(autoDutyDir);
        Console.WriteLine($"[import-autoduty] Indexed {autoDutyFiles.Count} AutoDuty path files.");

        using var gameData = OpenGameData(gameDir, Language.ChineseSimplified);
        var dawnEntries = LoadDawnEntries(gameData)
            .GroupBy(e => e.TerritoryId)
            .ToDictionary(g => g.Key, g => g.First());
        var terrSheet = gameData.GetExcelSheet<TerritoryType>()
            ?? throw new InvalidOperationException("Failed to load TerritoryType sheet.");
        var eobjZh = gameData.GetExcelSheet<EObjName>(Language.ChineseSimplified)!;
        var eobjEn = TryGetExcelSheet<EObjName>(gameData, Language.English);

        var metaByTerr = LoadDutyMetadata(dataDir);
        var flowsDir = Path.Combine(dataDir, "flows");
        var scriptsDir = Path.Combine(dataDir, "scripts");
        Directory.CreateDirectory(flowsDir);

        var targets = dawnEntries.Values
            .Where(d => territoryFilter is null || territoryFilter.Contains(d.TerritoryId))
            .OrderBy(d => d.TerritoryId)
            .ToList();

        var report = new AutoDutyImportReport
        {
            GeneratedAtUtc = DateTime.UtcNow.ToString("O"),
            AutoDutyDir = autoDutyDir.Replace('\\', '/')
        };

        var generated = 0;
        var skippedExisting = 0;
        var skippedMissingAd = 0;

        foreach (var dawn in targets)
        {
            var outFile = Path.Combine(flowsDir, $"{dawn.TerritoryId}.flow.json");
            if (File.Exists(outFile))
            {
                skippedExisting++;
                continue;
            }

            if (!autoDutyFiles.TryGetValue(dawn.TerritoryId, out var adPath))
            {
                skippedMissingAd++;
                report.Duties.Add(new AutoDutyDutyReport
                {
                    TerritoryId = dawn.TerritoryId,
                    ContentFinderConditionId = dawn.ContentFinderConditionId,
                    Status = "missing_autoduty"
                });
                Console.WriteLine($"  MISS  T={dawn.TerritoryId,4} C={dawn.ContentFinderConditionId,4} no AutoDuty JSON");
                continue;
            }

            var meta = metaByTerr.GetValueOrDefault(dawn.TerritoryId);
            var dutyKey = meta?.DutyKey ?? $"duty_{dawn.TerritoryId}";
            var adDoc = JsonSerializer.Deserialize<AutoDutyPathDoc>(File.ReadAllText(adPath), ReadOpts)
                ?? throw new InvalidDataException($"Failed to parse AutoDuty JSON: {adPath}");

            string? bgPath = null;
            if (terrSheet.TryGetRow(dawn.TerritoryId, out var terrRow))
                bgPath = terrRow.Bg.ToString();

            var lgbObjects = LoadLgbInteractables(gameData, bgPath, eobjZh, eobjEn);
            var scriptBosses = ExtractScriptBosses(scriptsDir, dutyKey);

            var doc = BuildFlowDocument(dawn, dutyKey, adDoc, lgbObjects, scriptBosses, meta?.DefaultArena, out var notes);
            var issues = FlowSelfValidator.Validate(doc, steepOnlyElevationWarning: true);
            var errs = issues.Where(i => i.IsError).Select(i => $"{i.Code}({i.NodeId}): {i.Message}").ToList();
            var warns = issues.Where(i => !i.IsError).Select(i => $"{i.Code}({i.NodeId}): {i.Message}").ToList();

            FlowJsonOptions.WriteTextAtomic(outFile, JsonSerializer.Serialize(doc, FlowJsonOptions.Write));
            generated++;

            var bossNodes = doc.Nodes.Where(n => n.Kind == "BossArena").ToList();
            var bossWithId = bossNodes.Count(n => (n.PrimaryBossDataId ?? 0u) > 0u);
            var concreteBounds = bossNodes.Count(n => n.ArenaBounds is not null && n.ArenaBounds.Shape != "Unbounded");

            report.Duties.Add(new AutoDutyDutyReport
            {
                TerritoryId = dawn.TerritoryId,
                ContentFinderConditionId = dawn.ContentFinderConditionId,
                DutyKey = dutyKey,
                AutoDutyFile = Path.GetFileName(adPath),
                Status = errs.Count == 0 ? "ok" : "has_errors",
                NodeCount = doc.Nodes.Count,
                BossCount = bossNodes.Count,
                BossWithDataIdCount = bossWithId,
                BossWithConcreteBoundsCount = concreteBounds,
                InteractableCount = doc.Nodes.Count(n => n.Kind == "Interactable"),
                TransitionCount = doc.Nodes.Count(n => n.Kind == "Transition"),
                ErrorCount = errs.Count,
                WarningCount = warns.Count,
                Errors = errs,
                Warnings = warns,
                Notes = notes
            });
            report.TotalErrors += errs.Count;
            report.TotalWarnings += warns.Count;

            Console.WriteLine($"  ADD   T={dawn.TerritoryId,4} C={dawn.ContentFinderConditionId,4} {dutyKey,-34} nodes={doc.Nodes.Count,2} boss={bossWithId}/{bossNodes.Count} bounds={concreteBounds}/{bossNodes.Count} err={errs.Count} warn={warns.Count}");
        }

        report.GeneratedCount = generated;
        report.SkippedExistingCount = skippedExisting;
        report.SkippedMissingAutoDutyCount = skippedMissingAd;
        FlowJsonOptions.WriteTextAtomic(reportPath, JsonSerializer.Serialize(report, FlowJsonOptions.Write));

        Console.WriteLine($"[import-autoduty] Done: Generated={generated}, SkippedExisting={skippedExisting}, MissingAD={skippedMissingAd}, TotalErrors={report.TotalErrors}, TotalWarnings={report.TotalWarnings}.");
        Console.WriteLine($"[import-autoduty] Report: {reportPath}");
        return 0;
    }

    private static FlowDocumentDto BuildFlowDocument(
        DawnEntry dawn,
        string dutyKey,
        AutoDutyPathDoc adDoc,
        List<LgbInteractable> lgbObjects,
        List<ScriptBossInfo> scriptBosses,
        ArenaDto? defaultMetaArena,
        out List<string> notes)
    {
        notes = [];
        var doc = new FlowDocumentDto
        {
            SchemaVersion = 1,
            TerritoryId = dawn.TerritoryId,
            ContentFinderConditionId = dawn.ContentFinderConditionId,
            DutyKey = dutyKey,
            DisplayName = dutyKey,
            MinLevel = Math.Max(1, dawn.MinLevel),
            PartySize = dawn.PartySize > 0 ? dawn.PartySize : 4,
            SupportsTrust = dawn.SupportsTrust,
            SupportsDutySupport = true,
            SupportsDutyFinder = true,
            AllowZeroElevation = false,
            RoleProfiles = DefaultRoleProfiles.Create()
        };

        var actions = adDoc.Actions ?? [];
        var pendingWaypoints = new List<Vec3Dto>();
        var nodes = new List<FlowNodeDto>();
        var usedBossIndices = new HashSet<int>();
        var bossOrd = 0;
        var nodeSeq = 0;
        var inCombatPullActive = true;
        var lastKnownPos = Vector3.Zero;
        var hasLastPos = false;

        void UpdateLastPos(Vector3 p)
        {
            lastKnownPos = p;
            hasLastPos = true;
        }

        bool IsFiniteNonZero(AutoDutyVec3? v)
        {
            if (v is null) return false;
            return float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z)
                   && (MathF.Abs(v.X) > 0.01f || MathF.Abs(v.Y) > 0.01f || MathF.Abs(v.Z) > 0.01f);
        }

        void FlushWaypointsTo(FlowNodeDto target)
        {
            if (pendingWaypoints.Count == 0) return;
            var cleaned = new List<Vec3Dto>();
            foreach (var wp in pendingWaypoints)
            {
                if (cleaned.Count > 0 && IsNearSame(cleaned[^1].ToVector3(), wp.ToVector3()))
                    continue;
                if (IsNearSame(wp.ToVector3(), target.Position.ToVector3()))
                    continue;
                cleaned.Add(wp);
            }
            if (cleaned.Count > 0)
            {
                target.Waypoints ??= [];
                target.Waypoints.AddRange(cleaned);
            }
            pendingWaypoints.Clear();
        }

        void EnsureSafeStep(Vector3 nextPos, bool forceTransition)
        {
            if (!hasLastPos) return;
            var prev = nodes.Count > 0 ? nodes[^1].Position.ToVector3() : lastKnownPos;
            var cur = pendingWaypoints.Count > 0 ? pendingWaypoints[^1].ToVector3() : prev;
            var d = nextPos - cur;
            var hDist = MathF.Sqrt(d.X * d.X + d.Z * d.Z);
            var dy = MathF.Abs(d.Y);

            if (forceTransition || (dy > SteepElevationThresholdY && dy > hDist) || hDist > MaxHardJumpHorizY - 10f)
            {
                // Flush accumulated waypoints into a bridge PullAnchor if far from previous node.
                if (pendingWaypoints.Count > 0 && nodes.Count > 0)
                {
                    var lastWp = pendingWaypoints[^1];
                    pendingWaypoints.RemoveAt(pendingWaypoints.Count - 1);
                    var wpNode = new FlowNodeDto
                    {
                        Id = $"wp_{++nodeSeq}",
                        Kind = "PullAnchor",
                        Position = lastWp,
                        ToleranceYalms = 2.5f,
                        ClearRadiusYalms = 18f,
                        PullPolicy = "NpcTankLead"
                    };
                    FlushWaypointsTo(wpNode);
                    nodes.Add(wpNode);
                    cur = lastWp.ToVector3();
                    d = nextPos - cur;
                    hDist = MathF.Sqrt(d.X * d.X + d.Z * d.Z);
                }

                // Only insert a Transition if displacement is actually significant (> 8y 3D).
                if (d.Length() > 8f)
                {
                    nodes.Add(new FlowNodeDto
                    {
                        Id = $"trans_{++nodeSeq}",
                        Kind = "Transition",
                        Label = "auto_transition",
                        Position = new Vec3Dto(cur.X, cur.Y, cur.Z),
                        ToleranceYalms = 2.5f,
                        ExpectedDestination = new Vec3Dto(nextPos.X, nextPos.Y, nextPos.Z),
                        TransitionMinDisplacementYalms = MathF.Round(Math.Clamp(d.Length() * 0.5f, 3f, 25f), 2),
                        TransitionTimeoutSec = 18f,
                        BypassNavmesh = true
                    });
                }
            }
            else if (hDist > MaxSegmentHorizY)
            {
                var steps = (int)MathF.Ceiling(hDist / (MaxSegmentHorizY * 0.7f));
                for (var s = 1; s < steps; s++)
                {
                    var t = s / (float)steps;
                    var mid = Vector3.Lerp(cur, nextPos, t);
                    pendingWaypoints.Add(new Vec3Dto(mid.X, mid.Y, mid.Z));
                }
            }
        }

        // Track next valid coordinate for ExpectedDestination lookahead.
        Vector3? PeekNextValidPos(int startIndex)
        {
            for (var j = startIndex + 1; j < actions.Count; j++)
            {
                var a = actions[j];
                if (IsFiniteNonZero(a.Position) && a.Name is not ("<-- Comment -->" or "Revival" or "BLULoad" or "Rotation"))
                    return new Vector3(a.Position!.X, a.Position.Y, a.Position.Z);
                if (a.Name == "Boss" && TryParseAngleVec3(a.Arguments ?? [], out var bossAlt))
                    return bossAlt;
            }
            return null;
        }

        for (var i = 0; i < actions.Count; i++)
        {
            var act = actions[i];
            var name = (act.Name ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(name) || name is "<-- Comment -->" or "Revival" or "BLULoad" or "Rotation" or "ConditionAction" or "ModifyIndex" or "Action")
                continue;

            var hasPos = IsFiniteNonZero(act.Position);
            var pos = hasPos ? new Vector3(act.Position!.X, act.Position.Y, act.Position.Z) : lastKnownPos;
            var args = act.Arguments ?? [];
            var firstArg = args.Count > 0 ? (args[0] ?? string.Empty).Trim() : string.Empty;
            var note = (act.Note ?? string.Empty).Trim();

            switch (name)
            {
                case "MoveTo":
                case "MoveToObject":
                {
                    if (!hasPos) break;
                    EnsureSafeStep(pos, forceTransition: false);
                    pendingWaypoints.Add(new Vec3Dto(pos.X, pos.Y, pos.Z));
                    UpdateLastPos(pos);
                    break;
                }

                case "AutoMoveFor":
                {
                    var durSec = 2.0f;
                    if (float.TryParse(firstArg, NumberStyles.Float, CultureInfo.InvariantCulture, out var ms) && ms > 0f)
                        durSec = Math.Clamp(ms / 1000f, 0.5f, 20f);
                    var nextPos = PeekNextValidPos(i);
                    var origin = hasPos ? pos : lastKnownPos;
                    if (!hasPos && !hasLastPos)
                        break;
                    var dest = nextPos ?? origin;
                    var node = new FlowNodeDto
                    {
                        Id = $"trans_automove_{++nodeSeq}",
                        Kind = "Transition",
                        Label = string.IsNullOrWhiteSpace(note) ? "auto_move_for" : SanitizeId(note, "auto_move_for"),
                        Position = new Vec3Dto(origin.X, origin.Y, origin.Z),
                        ToleranceYalms = 2.5f,
                        ExpectedDestination = new Vec3Dto(dest.X, dest.Y, dest.Z),
                        TransitionMinDisplacementYalms = MathF.Round(Math.Clamp(Vector3.Distance(origin, dest) * 0.4f, 2f, 20f), 2),
                        TransitionTimeoutSec = MathF.Max(10f, durSec + 6f),
                        BypassNavmesh = true,
                        DirectMoveDurationSec = MathF.Round(durSec, 2)
                    };
                    FlushWaypointsTo(node);
                    nodes.Add(node);
                    UpdateLastPos(dest);
                    break;
                }

                case "StopForCombat":
                {
                    var val = !string.Equals(firstArg, "FALSE", StringComparison.OrdinalIgnoreCase);
                    inCombatPullActive = val;
                    if (val && hasPos)
                    {
                        EnsureSafeStep(pos, forceTransition: false);
                        var node = new FlowNodeDto
                        {
                            Id = $"pull_{++nodeSeq}",
                            Kind = "PullAnchor",
                            Position = new Vec3Dto(pos.X, pos.Y, pos.Z),
                            ToleranceYalms = 2.5f,
                            ClearRadiusYalms = 18f,
                            PullPolicy = "NpcTankLead"
                        };
                        FlushWaypointsTo(node);
                        nodes.Add(node);
                        UpdateLastPos(pos);
                    }
                    break;
                }

                case "KillInRange":
                {
                    if (!hasPos) break;
                    var range = 18f;
                    if (float.TryParse(firstArg, NumberStyles.Float, CultureInfo.InvariantCulture, out var r) && r > 4f)
                        range = Math.Clamp(r, 8f, 35f);
                    EnsureSafeStep(pos, forceTransition: false);
                    var node = new FlowNodeDto
                    {
                        Id = $"pull_{++nodeSeq}",
                        Kind = "PullAnchor",
                        Position = new Vec3Dto(pos.X, pos.Y, pos.Z),
                        ToleranceYalms = 2.5f,
                        ClearRadiusYalms = MathF.Round(range, 1),
                        PullPolicy = "NpcTankLead"
                    };
                    FlushWaypointsTo(node);
                    nodes.Add(node);
                    UpdateLastPos(pos);
                    break;
                }

                case "Wait":
                {
                    var ms = 0f;
                    float.TryParse(firstArg, NumberStyles.Float, CultureInfo.InvariantCulture, out ms);
                    if (hasPos)
                        UpdateLastPos(pos);
                    if (ms >= 2000f && !inCombatPullActive)
                    {
                        if (hasPos) pendingWaypoints.Add(new Vec3Dto(pos.X, pos.Y, pos.Z));
                        var node = new FlowNodeDto
                        {
                            Id = $"wait_{++nodeSeq}",
                            Kind = "Wait",
                            Position = new Vec3Dto(pos.X, pos.Y, pos.Z),
                            ToleranceYalms = 2.5f,
                            WaitCondition = "None",
                            WaitThreshold = MathF.Round(Math.Clamp(ms / 1000f, 1f, 30f), 1),
                            WaitTimeoutSec = MathF.Round(Math.Clamp(ms / 1000f + 5f, 5f, 40f), 1)
                        };
                        FlushWaypointsTo(node);
                        nodes.Add(node);
                    }
                    else if (hasPos)
                    {
                        EnsureSafeStep(pos, forceTransition: false);
                        pendingWaypoints.Add(new Vec3Dto(pos.X, pos.Y, pos.Z));
                    }
                    break;
                }

                case "WaitFor":
                {
                    if (hasPos)
                    {
                        EnsureSafeStep(pos, forceTransition: false);
                        pendingWaypoints.Add(new Vec3Dto(pos.X, pos.Y, pos.Z));
                        UpdateLastPos(pos);
                    }
                    if (string.Equals(firstArg, "Combat", StringComparison.OrdinalIgnoreCase))
                    {
                        var node = new FlowNodeDto
                        {
                            Id = $"pull_wave_{++nodeSeq}",
                            Kind = "PullAnchor",
                            Label = "wait_for_combat",
                            Position = new Vec3Dto(pos.X, pos.Y, pos.Z),
                            ToleranceYalms = 2.5f,
                            ClearRadiusYalms = 24f,
                            PullPolicy = "NpcTankLead",
                            PostCombatWaveGraceSec = 3f
                        };
                        FlushWaypointsTo(node);
                        nodes.Add(node);
                    }
                    break;
                }

                case "TreasureCoffer":
                {
                    if (!hasPos) break;
                    EnsureSafeStep(pos, forceTransition: false);
                    var chestObj = FindNearestLgb(lgbObjects, pos, 18f, onlyChests: true);
                    var node = new FlowNodeDto
                    {
                        Id = $"chest_{++nodeSeq}",
                        Kind = "Interactable",
                        Label = string.IsNullOrWhiteSpace(note) ? "treasure_coffer" : SanitizeAscii(note, "treasure_coffer"),
                        Position = new Vec3Dto(pos.X, pos.Y, pos.Z),
                        ToleranceYalms = 2.5f,
                        DataId = chestObj?.BaseId ?? 0u,
                        InteractableKind = "Chest",
                        RequiresYesNo = false,
                        AllowInCombat = false,
                        Optional = true,
                        MaxInteractDistanceYalms = 3.5f,
                        SearchRadiusYalms = 15f,
                        InteractTimeoutSec = 10f
                    };
                    FlushWaypointsTo(node);
                    nodes.Add(node);
                    UpdateLastPos(pos);
                    break;
                }

                case "Interactable":
                {
                    uint dataId = 0u;
                    uint.TryParse(firstArg, NumberStyles.Integer, CultureInfo.InvariantCulture, out dataId);
                    LgbInteractable? matched = null;
                    if (dataId != 0u)
                    {
                        matched = hasPos
                            ? lgbObjects.Where(o => o.BaseId == dataId).OrderBy(o => Vector3.DistanceSquared(o.Pos, pos)).FirstOrDefault()
                            : lgbObjects.Where(o => o.BaseId == dataId).OrderBy(o => hasLastPos ? Vector3.DistanceSquared(o.Pos, lastKnownPos) : 0f).FirstOrDefault();
                    }
                    else if (hasPos)
                    {
                        matched = FindNearestLgb(lgbObjects, pos, 25f, onlyChests: false);
                        if (matched is not null) dataId = matched.BaseId;
                    }

                    var targetPos = hasPos ? pos : (matched?.Pos ?? lastKnownPos);
                    if (!hasPos && matched is null)
                    {
                        notes.Add($"Skipped Interactable without position/LGB match (arg={firstArg}, note={note}).");
                        break;
                    }

                    var iKind = ClassifyInteractable(matched?.Name ?? note, dataId);
                    var nextPos = PeekNextValidPos(i);
                    var isWarpInteract = iKind is "Portal" or "Lift";
                    if (isWarpInteract && nextPos.HasValue && Vector3.Distance(targetPos, nextPos.Value) < 4f)
                        isWarpInteract = false;

                    EnsureSafeStep(targetPos, forceTransition: false);
                    var node = new FlowNodeDto
                    {
                        Id = $"{iKind.ToLowerInvariant()}_{++nodeSeq}",
                        Kind = "Interactable",
                        Label = SanitizeAscii(!string.IsNullOrWhiteSpace(note) ? note : (matched?.Name ?? iKind), iKind.ToLowerInvariant()),
                        Position = new Vec3Dto(targetPos.X, targetPos.Y, targetPos.Z),
                        ToleranceYalms = 2.5f,
                        DataId = dataId,
                        InteractableKind = iKind,
                        RequiresYesNo = iKind == "Portal",
                        AllowInCombat = false,
                        MaxInteractDistanceYalms = 3.5f,
                        SearchRadiusYalms = 20f,
                        InteractTimeoutSec = 15f
                    };
                    if (isWarpInteract && nextPos.HasValue)
                    {
                        var disp = Vector3.Distance(targetPos, nextPos.Value);
                        node.ExpectedDestination = new Vec3Dto(nextPos.Value.X, nextPos.Value.Y, nextPos.Value.Z);
                        node.TransitionMinDisplacementYalms = MathF.Round(Math.Clamp(disp * 0.45f, 4f, 25f), 2);
                        node.TransitionTimeoutSec = 18f;
                    }
                    FlushWaypointsTo(node);
                    nodes.Add(node);
                    UpdateLastPos(node.ExpectedDestination?.ToVector3() ?? targetPos);
                    break;
                }

                case "Boss":
                case "BossMod":
                {
                    if (name == "BossMod" && !hasPos)
                        break;
                    var bossPos = hasPos ? pos : lastKnownPos;
                    if (!hasPos && TryParseAngleVec3(args, out var altPos))
                    {
                        bossPos = altPos;
                        hasPos = true;
                    }
                    if (!hasPos) break;

                    bossOrd++;
                    var matchedBoss = MatchScriptBoss(scriptBosses, usedBossIndices, bossPos, bossOrd - 1);
                    var bounds = BuildConcreteBounds(matchedBoss?.Arena, bossPos, defaultMetaArena);
                    var entryPos = ClampInsideBounds(bossPos, bounds);

                    EnsureSafeStep(entryPos, forceTransition: false);
                    var bossSlug = matchedBoss is not null
                        ? SanitizeId(matchedBoss.ClassName.Replace("Module", ""), $"boss_{bossOrd}")
                        : SanitizeId(note, $"boss_{bossOrd}");
                    var node = new FlowNodeDto
                    {
                        Id = $"boss_{bossOrd}_{bossSlug}",
                        Kind = "BossArena",
                        Label = SanitizeAscii(note, bossSlug),
                        Position = new Vec3Dto(entryPos.X, entryPos.Y, entryPos.Z),
                        ToleranceYalms = 2.5f,
                        BossKey = $"{dutyKey}_b{bossOrd}",
                        PrimaryBossDataId = matchedBoss?.PrimaryOid ?? 0u,
                        ArenaBounds = bounds,
                        WaitForParty = true,
                        PartyGatherDistanceYalms = 25f
                    };
                    FlushWaypointsTo(node);
                    nodes.Add(node);
                    UpdateLastPos(entryPos);
                    break;
                }

                case "DutySpecificCode":
                {
                    if (hasPos)
                    {
                        EnsureSafeStep(pos, forceTransition: false);
                        var node = new FlowNodeDto
                        {
                            Id = $"pull_dsc_{++nodeSeq}",
                            Kind = "PullAnchor",
                            Label = SanitizeAscii(note, "duty_specific_code"),
                            Position = new Vec3Dto(pos.X, pos.Y, pos.Z),
                            ToleranceYalms = 2.5f,
                            ClearRadiusYalms = 20f,
                            PullPolicy = "NpcTankLead"
                        };
                        FlushWaypointsTo(node);
                        nodes.Add(node);
                        UpdateLastPos(pos);
                        notes.Add($"DutySpecificCode arg={firstArg} note='{note}' converted to PullAnchor for review.");
                    }
                    else
                    {
                        notes.Add($"DutySpecificCode arg={firstArg} note='{note}' had no position; verify manually.");
                    }
                    break;
                }
            }
        }

        // Flush any trailing waypoints as a final PullAnchor.
        if (pendingWaypoints.Count > 0)
        {
            var last = pendingWaypoints[^1];
            pendingWaypoints.RemoveAt(pendingWaypoints.Count - 1);
            var endNode = new FlowNodeDto
            {
                Id = $"end_{++nodeSeq}",
                Kind = "PullAnchor",
                Position = last,
                ToleranceYalms = 2.5f,
                ClearRadiusYalms = 18f,
                PullPolicy = "NpcTankLead"
            };
            FlushWaypointsTo(endNode);
            nodes.Add(endNode);
        }

        doc.Nodes = nodes;
        return doc;
    }

    private static FlowArenaBoundsDto BuildConcreteBounds(ScriptArenaInfo? scriptArena, Vector3 bossPos, ArenaDto? fallback)
    {
        if (scriptArena is not null)
        {
            var centerY = bossPos.Y;
            if (scriptArena.Shape == "Circle" && scriptArena.Param1 > 1f)
            {
                return new FlowArenaBoundsDto
                {
                    Shape = "Circle",
                    Center = new Vec3Dto(scriptArena.Center.X, centerY, scriptArena.Center.Y),
                    Radius = MathF.Round(scriptArena.Param1, 2)
                };
            }
            if (scriptArena.Shape == "Rect" && scriptArena.Param1 > 1f && scriptArena.Param2 > 1f)
            {
                return new FlowArenaBoundsDto
                {
                    Shape = "Rect",
                    Center = new Vec3Dto(scriptArena.Center.X, centerY, scriptArena.Center.Y),
                    HalfWidth = MathF.Round(scriptArena.Param1, 2),
                    HalfDepth = MathF.Round(scriptArena.Param2, 2),
                    RotationRad = MathF.Abs(scriptArena.Rotation) > 0.001f ? MathF.Round(scriptArena.Rotation, 4) : null
                };
            }
        }

        if (fallback is not null && fallback.HalfWidthOrRadius > 2f)
        {
            if (fallback.Shape == 1)
            {
                return new FlowArenaBoundsDto
                {
                    Shape = "Circle",
                    Center = new Vec3Dto(bossPos.X, bossPos.Y, bossPos.Z),
                    Radius = MathF.Round(fallback.HalfWidthOrRadius, 2)
                };
            }
            if (fallback.Shape == 2 && fallback.HalfLength > 2f)
            {
                return new FlowArenaBoundsDto
                {
                    Shape = "Rect",
                    Center = new Vec3Dto(bossPos.X, bossPos.Y, bossPos.Z),
                    HalfWidth = MathF.Round(fallback.HalfWidthOrRadius, 2),
                    HalfDepth = MathF.Round(fallback.HalfLength, 2)
                };
            }
        }

        return new FlowArenaBoundsDto
        {
            Shape = "Circle",
            Center = new Vec3Dto(bossPos.X, bossPos.Y, bossPos.Z),
            Radius = 20f
        };
    }

    private static Vector3 ClampInsideBounds(Vector3 pos, FlowArenaBoundsDto bounds)
    {
        var c = bounds.Center.ToVector3();
        var dx = pos.X - c.X;
        var dz = pos.Z - c.Z;
        if (bounds.Shape == "Circle" && bounds.Radius is float r && r > BossInsetYalms + 1f)
        {
            var dist = MathF.Sqrt(dx * dx + dz * dz);
            var maxDist = r - BossInsetYalms;
            if (dist > maxDist && dist > 0.001f)
            {
                var scale = maxDist / dist;
                return new Vector3(c.X + dx * scale, pos.Y, c.Z + dz * scale);
            }
        }
        else if (bounds.Shape == "Rect" && bounds.HalfWidth is float hw && bounds.HalfDepth is float hd)
        {
            var maxX = MathF.Max(1f, hw - BossInsetYalms);
            var maxZ = MathF.Max(1f, hd - BossInsetYalms);
            var clampedX = Math.Clamp(dx, -maxX, maxX);
            var clampedZ = Math.Clamp(dz, -maxZ, maxZ);
            return new Vector3(c.X + clampedX, pos.Y, c.Z + clampedZ);
        }
        return pos;
    }

    private static ScriptBossInfo? MatchScriptBoss(
        List<ScriptBossInfo> bosses,
        HashSet<int> used,
        Vector3 bossPos,
        int preferredIndex)
    {
        if (bosses.Count == 0) return null;
        var xz = new Vector2(bossPos.X, bossPos.Z);
        int bestIdx = -1;
        float bestDistSq = float.MaxValue;
        for (var i = 0; i < bosses.Count; i++)
        {
            if (used.Contains(i)) continue;
            var a = bosses[i].Arena;
            if (a is null) continue;
            var dSq = Vector2.DistanceSquared(xz, a.Center);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestIdx = i;
            }
        }

        if (bestIdx >= 0 && bestDistSq <= 80f * 80f)
        {
            used.Add(bestIdx);
            return bosses[bestIdx];
        }

        if (preferredIndex >= 0 && preferredIndex < bosses.Count && used.Add(preferredIndex))
            return bosses[preferredIndex];

        for (var i = 0; i < bosses.Count; i++)
        {
            if (used.Add(i))
                return bosses[i];
        }
        return null;
    }

    private static List<ScriptBossInfo> ExtractScriptBosses(string scriptsDir, string dutyKey)
    {
        var list = new List<ScriptBossInfo>();
        var dir = Path.Combine(scriptsDir, dutyKey);
        if (!Directory.Exists(dir)) return list;

        var fullText = string.Join("\n", Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories)
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .Select(File.ReadAllText));

        var oidsByClass = new Dictionary<string, uint>(StringComparer.Ordinal);
        foreach (Match m in RegisterBossRegex().Matches(fullText))
        {
            var cls = m.Groups[1].Value;
            var oidHex = m.Groups[2].Value;
            if (uint.TryParse(oidHex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var oid))
                oidsByClass.TryAdd(cls, oid);
        }

        foreach (Match cm in ClassBlockRegex().Matches(fullText))
        {
            var cls = cm.Groups[1].Value;
            var start = cm.Index;
            var end = FindNextClassStart(fullText, start + cm.Length);
            var body = fullText[start..end];
            var oid = oidsByClass.GetValueOrDefault(cls);
            if (oid == 0u)
            {
                var om = OidCallRegex().Match(body);
                if (om.Success)
                    uint.TryParse(om.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out oid);
            }
            var arena = ParseArenaFromBody(body);
            list.Add(new ScriptBossInfo(cls, oid, arena));
        }

        return list;
    }

    private static int FindNextClassStart(string text, int from)
    {
        var m = ClassBlockRegex().Match(text, from);
        return m.Success ? m.Index : text.Length;
    }

    private static ScriptArenaInfo? ParseArenaFromBody(string body)
    {
        var cm = CircleArenaRegex().Match(body);
        if (cm.Success
            && float.TryParse(cm.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var cx)
            && float.TryParse(cm.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var cz)
            && float.TryParse(cm.Groups[3].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var r))
        {
            return new ScriptArenaInfo("Circle", new Vector2(cx, cz), r, 0f, 0f);
        }

        var rm = RectArenaRegex().Match(body);
        if (rm.Success
            && float.TryParse(rm.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var rx)
            && float.TryParse(rm.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var rz)
            && float.TryParse(rm.Groups[3].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var hw)
            && float.TryParse(rm.Groups[4].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var hd))
        {
            var rot = 0f;
            if (rm.Groups[5].Success)
                float.TryParse(rm.Groups[5].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out rot);
            return new ScriptArenaInfo("Rect", new Vector2(rx, rz), hw, hd, rot);
        }

        return null;
    }

    private static ExcelSheet<T>? TryGetExcelSheet<T>(GameData gameData, Language language) where T : struct, IExcelRow<T>
    {
        try
        {
            return gameData.GetExcelSheet<T>(language);
        }
        catch
        {
            return null;
        }
    }

    private static List<LgbInteractable> LoadLgbInteractables(
        GameData gameData,
        string? bgPath,
        ExcelSheet<EObjName> eobjZh,
        ExcelSheet<EObjName>? eobjEn)
    {
        var list = new List<LgbInteractable>();
        if (string.IsNullOrWhiteSpace(bgPath)) return list;
        var levelDir = bgPath.Contains('/') ? bgPath[..bgPath.LastIndexOf('/')] : bgPath;
        var allPlan = LoadLgbObjects(gameData, $"bg/{levelDir}/planmap.lgb")
            .Concat(LoadLgbObjects(gameData, $"bg/{levelDir}/planevent.lgb"));

        foreach (var entry in allPlan)
        {
            var o = entry.Obj;
            if (o.AssetType != LayerEntryType.EventObject || o.Object is not LayerCommon.EventInstanceObject eio)
                continue;
            var pos = ToSys(o.Transform.Translation);
            if (!IsFinite(pos)) continue;
            var baseId = eio.ParentData.BaseId;
            if (baseId == StartRingEObjId || baseId == ExitPointEObjId || baseId == BossBoundaryMarkerEObjId
                || baseId == BossGateEObjId || baseId == ModernBossGateEObjId)
                continue;
            var zh = eobjZh.TryGetRow(baseId, out var rZh) ? rZh.Singular.ToString() : string.Empty;
            var en = eobjEn is not null && eobjEn.TryGetRow(baseId, out var rEn) ? rEn.Singular.ToString() : string.Empty;
            var label = !string.IsNullOrWhiteSpace(en) ? en : zh;
            list.Add(new LgbInteractable(baseId, pos, label));
        }

        return list;
    }

    private static LgbInteractable? FindNearestLgb(List<LgbInteractable> objs, Vector3 pos, float maxDist, bool onlyChests)
    {
        var maxSq = maxDist * maxDist;
        LgbInteractable? best = null;
        var bestSq = maxSq;
        foreach (var o in objs)
        {
            var isChest = o.Name.Contains("Coffer", StringComparison.OrdinalIgnoreCase)
                          || o.Name.Contains("Chest", StringComparison.OrdinalIgnoreCase)
                          || o.Name.Contains("\u5b9d\u7bb1", StringComparison.Ordinal);
            if (onlyChests && !isChest) continue;
            if (!onlyChests && isChest) continue;
            var dSq = Vector3.DistanceSquared(o.Pos, pos);
            if (dSq < bestSq)
            {
                bestSq = dSq;
                best = o;
            }
        }
        return best;
    }

    private static string ClassifyInteractable(string name, uint dataId)
    {
        if (dataId == ShortcutEObjId) return "Portal";
        if (LiftTokens.Any(t => name.Contains(t, StringComparison.OrdinalIgnoreCase))) return "Lift";
        if (PortalTokens.Any(t => name.Contains(t, StringComparison.OrdinalIgnoreCase))) return "Portal";
        if (DoorTokens.Any(t => name.Contains(t, StringComparison.OrdinalIgnoreCase))) return "Door";
        if (LeverTokens.Any(t => name.Contains(t, StringComparison.OrdinalIgnoreCase))) return "Lever";
        return "Generic";
    }

    private static Dictionary<uint, string> IndexAutoDutyFiles(string dir)
    {
        var map = new Dictionary<uint, string>();
        foreach (var file in Directory.GetFiles(dir, "*.json", SearchOption.TopDirectoryOnly).OrderBy(f => f.Length))
        {
            var stem = Path.GetFileName(file);
            if (stem.StartsWith('_')) continue;
            var m = AutoDutyFilePrefixRegex().Match(stem);
            if (m.Success && uint.TryParse(m.Groups[1].Value, out var tid))
                map.TryAdd(tid, file);
        }
        return map;
    }

    private static bool TryParseAngleVec3(List<string> args, out Vector3 vec)
    {
        vec = default;
        if (args.Count == 0) return false;
        var m = AngleVec3Regex().Match(args[0] ?? string.Empty);
        if (!m.Success) return false;
        if (float.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
            && float.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
            && float.TryParse(m.Groups[3].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var z))
        {
            vec = new Vector3(x, y, z);
            return true;
        }
        return false;
    }

    private static bool IsNearSame(Vector3 a, Vector3 b)
    {
        var dx = a.X - b.X;
        var dz = a.Z - b.Z;
        return dx * dx + dz * dz <= DuplicatePointHorizY * DuplicatePointHorizY
               && MathF.Abs(a.Y - b.Y) <= DuplicatePointDeltaY;
    }

    private static string SanitizeId(string raw, string fallback)
    {
        var s = NonIdRegex().Replace(raw.ToLowerInvariant(), "_").Trim('_');
        while (s.Contains("__", StringComparison.Ordinal))
            s = s.Replace("__", "_", StringComparison.Ordinal);
        return string.IsNullOrEmpty(s) ? fallback : (s.Length > 40 ? s[..40].TrimEnd('_') : s);
    }

    private static string SanitizeAscii(string raw, string fallback)
    {
        var chars = raw.Where(c => c >= 32 && c <= 126).ToArray();
        var s = new string(chars).Trim();
        return string.IsNullOrEmpty(s) ? fallback : s;
    }

    [GeneratedRegex(@"^\((\d+)\)", RegexOptions.CultureInvariant)]
    private static partial Regex AutoDutyFilePrefixRegex();

    [GeneratedRegex(@"<\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*>", RegexOptions.CultureInvariant)]
    private static partial Regex AngleVec3Regex();

    [GeneratedRegex(@"RegisterBoss\s*\(\s*new\s+(\w+)\s*\([^)]*\)\s*,\s*\[\s*0x([0-9A-Fa-f]+)u?", RegexOptions.CultureInvariant)]
    private static partial Regex RegisterBossRegex();

    [GeneratedRegex(@"class\s+(\w+)\s*:\s*(?:EcsEncounterModule|EncounterModule)", RegexOptions.CultureInvariant)]
    private static partial Regex ClassBlockRegex();

    [GeneratedRegex(@"b\.Oid\s*\(\s*0x([0-9A-Fa-f]+)u", RegexOptions.CultureInvariant)]
    private static partial Regex OidCallRegex();

    [GeneratedRegex(@"ArenaBoundsSpec\.Circle\s*\(\s*new\s+Vector2\s*\(\s*(-?\d+(?:\.\d+)?)f?\s*,\s*(-?\d+(?:\.\d+)?)f?\s*\)\s*,\s*(-?\d+(?:\.\d+)?)f?\s*\)", RegexOptions.CultureInvariant)]
    private static partial Regex CircleArenaRegex();

    [GeneratedRegex(@"ArenaBoundsSpec\.Rect\s*\(\s*new\s+Vector2\s*\(\s*(-?\d+(?:\.\d+)?)f?\s*,\s*(-?\d+(?:\.\d+)?)f?\s*\)\s*,\s*(-?\d+(?:\.\d+)?)f?\s*,\s*(-?\d+(?:\.\d+)?)f?(?:\s*,\s*(-?\d+(?:\.\d+)?)f?)?\s*\)", RegexOptions.CultureInvariant)]
    private static partial Regex RectArenaRegex();

    [GeneratedRegex(@"[^a-z0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex NonIdRegex();

    private sealed record LgbInteractable(uint BaseId, Vector3 Pos, string Name);
    private sealed record ScriptArenaInfo(string Shape, Vector2 Center, float Param1, float Param2, float Rotation);
    private sealed record ScriptBossInfo(string ClassName, uint PrimaryOid, ScriptArenaInfo? Arena);

    private sealed class AutoDutyPathDoc
    {
        public List<AutoDutyAction>? Actions { get; set; }
    }

    private sealed class AutoDutyAction
    {
        public string? Tag { get; set; }
        public string? Name { get; set; }
        public AutoDutyVec3? Position { get; set; }
        public List<string>? Arguments { get; set; }
        public string? Note { get; set; }
    }

    private sealed class AutoDutyVec3
    {
        public float X { get; set; }
        public float Y { get; set; }
        public float Z { get; set; }
    }

    private sealed class AutoDutyImportReport
    {
        public string GeneratedAtUtc { get; set; } = string.Empty;
        public string AutoDutyDir { get; set; } = string.Empty;
        public int GeneratedCount { get; set; }
        public int SkippedExistingCount { get; set; }
        public int SkippedMissingAutoDutyCount { get; set; }
        public int TotalErrors { get; set; }
        public int TotalWarnings { get; set; }
        public List<AutoDutyDutyReport> Duties { get; set; } = [];
    }

    private sealed class AutoDutyDutyReport
    {
        public uint TerritoryId { get; set; }
        public uint ContentFinderConditionId { get; set; }
        public string DutyKey { get; set; } = string.Empty;
        public string AutoDutyFile { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public int NodeCount { get; set; }
        public int BossCount { get; set; }
        public int BossWithDataIdCount { get; set; }
        public int BossWithConcreteBoundsCount { get; set; }
        public int InteractableCount { get; set; }
        public int TransitionCount { get; set; }
        public int ErrorCount { get; set; }
        public int WarningCount { get; set; }
        public List<string> Errors { get; set; } = [];
        public List<string> Warnings { get; set; } = [];
        public List<string> Notes { get; set; } = [];
    }
}
