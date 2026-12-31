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
    internal const uint StartRingEObjId = 2000182;
    internal const uint ShortcutEObjId = 2000700;
    internal const uint ExitPointEObjId = 2000139;
    internal const uint BossBoundaryMarkerEObjId = 2002735;
    internal const uint ModernBossGateEObjId = 2002872;
    internal const uint BossGateEObjId = 2007457;
    internal const float SameFloorDeltaY = 5.0f;
    internal const float MaxClusterEdgeHorizY = 75.0f;
    internal const float MaxValidJumpHorizY = 120.0f;
    internal const float MinAnchorSpacingY = 8.0f;

    public static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            PrintUsage();
            return 1;
        }

        var cmd = args[0].ToLowerInvariant();
        try
        {
            return cmd switch
            {
                "sync-metadata" => RunSyncMetadata(ParseStrictOptions(args, ["game", "data"], [])),
                "sync-cfc" => RunSyncCfc(ParseStrictOptions(args, ["game", "data", "inventory", "tiers", "exclude-cfcs", "extra-special-cfcs"], [])),
                "sync-localized-names" => RunSyncLocalizedNames(ParseStrictOptions(args, ["data", "game-cn", "game-global", "csv-dir"], ["allow-mismatch"])),
                "extract-flows" => RunExtractFlows(ParseStrictOptions(args, ["game", "data", "skip-territories", "report"], [])),
                "extract-terrain" => TerrainExtractor.Run(ParseStrictOptions(args, ["game", "territory", "out", "data"], [])),
                "extract-deathwall-prior" => DeathwallPriorExtractor.Run(ParseStrictOptions(args, ["game", "territory", "out", "data", "max-sgb-depth"], [])),
                "import-trust" => TrustImporter.Run(ParseStrictOptions(args, ["game", "data", "trust-dir", "audit", "report"], [])),
                "import-autoduty" => AutoDutyImporter.Run(ParseStrictOptions(args, ["game", "data", "autoduty-dir", "territories", "report"], [])),
                "audit-flows" => RunAuditFlows(args),
                "audit-arenas" => ArenaTopologyAuditor.Run(ParseStrictOptions(args, ["game", "catalog", "duty", "out"], [])),
                "dump-mapeffects" => RunDumpMapEffects(args),
                "audit-mapeffects" => MapEffectExtractor.RunAudit(ParseStrictOptions(args, ["game", "catalog", "duty", "out", "coverage-out"], [])),
                "check-mapeffects" => MapEffectCoverage.Check(ParseStrictOptions(args, ["catalog", "fixture", "out"], [])),
                "dump-actions" => ExcelSheetDumper.RunDumpActions(ParseStrictOptions(args, ["game", "game-dir", "ids", "ids-file", "name-contains", "name-exact", "id-min", "id-max", "limit", "out"], [])),
                "dump-statuses" => ExcelSheetDumper.RunDumpStatuses(ParseStrictOptions(args, ["game", "game-dir", "ids", "ids-file", "name-contains", "name-exact", "id-min", "id-max", "limit", "out"], [])),
                _ => UnknownCommand(cmd)
            };
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine($"[DutyDataGen.Lumina] ERROR: {ex.Message}");
            PrintUsage();
            return 2;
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

        List<DawnEntry> entries;
        using (var gameData = OpenGameData(gameDir))
        {
            entries = LoadDawnEntries(gameData);
        }
        Console.WriteLine($"[sync-metadata] Loaded {entries.Count} valid DawnContent entries (Dungeons={entries.Count(e => !e.IsTrial)}, Trials={entries.Count(e => e.IsTrial)}).");

        var packRoot = ResolvePackRoot(dataDir);
        var dutiesPath = Path.Combine(packRoot, "global", "duties", "metadata.json");
        var manifestPath = Path.Combine(packRoot, "global", "duties", "manifest.json");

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

        foreach (var e in entries)
        {
            if (existingDutyByCfc.TryGetValue(e.ContentFinderConditionId, out var existingDuty))
            {
                var oldTerr = existingDuty["territoryId"]!.GetValue<uint>();
                var key = existingDuty["dutyKey"]!.GetValue<string>();
                var changed = false;
                if (oldTerr != e.TerritoryId)
                {
                    if (existingDutyByTerr.TryGetValue(e.TerritoryId, out var collider) && !ReferenceEquals(collider, existingDuty))
                    {
                        Console.Error.WriteLine($"  SKIP collision remapping {key} (CFC={e.ContentFinderConditionId}): TerritoryId {oldTerr} -> {e.TerritoryId} already owned by {collider["dutyKey"]?.GetValue<string>()}");
                        continue;
                    }

                    existingDutyByTerr.Remove(oldTerr);
                    existingDutyByTerr[e.TerritoryId] = existingDuty;
                    existingDuty["territoryId"] = e.TerritoryId;
                    if (existingManifestByCfc.TryGetValue(e.ContentFinderConditionId, out var existingMan))
                    {
                        existingMan["territoryId"] = e.TerritoryId;
                    }

                    Console.WriteLine($"  UPDATED {key} (CFC={e.ContentFinderConditionId}): TerritoryId {oldTerr} -> {e.TerritoryId}");
                    changed = true;
                }

                var oldParty = existingDuty["partySize"] is JsonValue pv && pv.TryGetValue<int>(out var oldP) ? oldP : 0;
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
                ["name"] = BuildAsciiDisplayName(e),
                ["contentType"] = e.IsTrial ? "Trial" : "Dungeon",
                ["partySize"] = e.PartySize,
                ["isHighEnd"] = false
            };
            if (!string.IsNullOrWhiteSpace(e.ZhName))
            {
                newDuty["localizedNames"] = new JsonObject
                {
                    ["zh"] = NormalizeLocalizedName("zh", e.ZhName)
                };
            }
            dutiesArr.Add(newDuty);
            existingDutyByTerr[e.TerritoryId] = newDuty;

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

        // Keep both arrays deterministically sorted by territoryId (ultimates stay at front).
        SortJsonArrayByTerritory(dutiesArr, keepUltimatesFirst: true, isManifest: false);
        SortJsonArrayByTerritory(manifestArr, keepUltimatesFirst: true, isManifest: true);

        FlowJsonOptions.WriteTextAtomic(dutiesPath, dutiesRoot.ToJsonString(FlowJsonOptions.Write));
        FlowJsonOptions.WriteTextAtomic(manifestPath, manifestRoot.ToJsonString(FlowJsonOptions.Write));

        Console.WriteLine($"[sync-metadata] Done: Updated={updated}, Added={added}, TotalDuties={dutiesArr.Count}, TotalManifest={manifestArr.Count}.");
        return 0;
    }

    private static int RunSyncCfc(Dictionary<string, string> opts)
    {
        var gameDir = RequireOption(opts, "game");
        var dataDir = RequireOption(opts, "data");
        var inventoryPath = RequireOption(opts, "inventory");

        var allowedTiers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var includeAllTiers = false;
        if (opts.TryGetValue("tiers", out var tiersRaw) && !string.IsNullOrWhiteSpace(tiersRaw))
        {
            foreach (var part in tiersRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (string.Equals(part, "all", StringComparison.OrdinalIgnoreCase))
                    includeAllTiers = true;
                else
                    allowedTiers.Add(part);
            }
        }
        else
        {
            allowedTiers.Add("normal_pve");
            allowedTiers.Add("Normal PVE");
        }

        var excludedCfcs = new HashSet<uint>();
        if (opts.TryGetValue("exclude-cfcs", out var exclRaw) && !string.IsNullOrWhiteSpace(exclRaw))
        {
            foreach (var part in exclRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!uint.TryParse(part, out var id))
                    throw new ArgumentException($"Invalid CFC ID in --exclude-cfcs: '{part}'.");
                excludedCfcs.Add(id);
            }
        }

        opts.TryGetValue("extra-special-cfcs", out var extraSpecialRaw);
        var targets = LoadTargetsFromInventory(inventoryPath, allowedTiers, includeAllTiers, excludedCfcs, extraSpecialRaw);
        Console.WriteLine($"[sync-cfc] Loaded {targets.Count} targets (tiers={(includeAllTiers ? "all" : string.Join(",", allowedTiers))}, excluded={excludedCfcs.Count}).");

        var packRoot = ResolvePackRoot(dataDir);
        var dutiesPath = Path.Combine(packRoot, "global", "duties", "metadata.json");
        var manifestPath = Path.Combine(packRoot, "global", "duties", "manifest.json");

        var dutiesRoot = JsonNode.Parse(File.ReadAllText(dutiesPath))!.AsObject();
        var manifestRoot = JsonNode.Parse(File.ReadAllText(manifestPath))!.AsObject();
        var dutiesArr = dutiesRoot["duties"]!.AsArray();
        var manifestArr = manifestRoot["entries"]!.AsArray();

        var existingCfc = new HashSet<uint>();
        var existingTerr = new HashSet<uint>();
        var usedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var node in dutiesArr)
        {
            var obj = node!.AsObject();
            existingCfc.Add(obj["contentFinderConditionId"]!.GetValue<uint>());
            existingTerr.Add(obj["territoryId"]!.GetValue<uint>());
            usedKeys.Add(obj["dutyKey"]!.GetValue<string>());
        }

        foreach (var node in manifestArr)
        {
            var obj = node!.AsObject();
            existingCfc.Add(obj["contentFinderConditionId"]!.GetValue<uint>());
            existingTerr.Add(obj["territoryId"]!.GetValue<uint>());
            usedKeys.Add(obj["dutyKey"]!.GetValue<string>());
        }

        var existingDutiesCount = dutiesArr.Count;
        var existingManifestCount = manifestArr.Count;
        var addedKeys = new List<string>();
        var addedCfcs = new List<uint>();
        var skipped = new List<(uint CfcId, string Category, string Reason)>();
        var highEndFlagged = new List<(string DutyKey, uint CfcId, uint TerritoryId, string Category, string ZhName)>();
        var partySizeNotes = new List<string>();

        using (var gameData = OpenGameData(gameDir, Language.ChineseSimplified))
        {
            var cfcSheet = gameData.GetExcelSheet<ContentFinderCondition>(Language.ChineseSimplified)
                           ?? throw new InvalidOperationException("Failed to load ContentFinderCondition sheet from CN Lumina.");

            foreach (var target in targets)
            {
                if (existingCfc.Contains(target.CfcId))
                {
                    skipped.Add((target.CfcId, target.Category, "cfc_already_exists_in_duties_json"));
                    continue;
                }

                if (!cfcSheet.TryGetRow(target.CfcId, out var cfc))
                {
                    skipped.Add((target.CfcId, target.Category, "not_found_in_cn_lumina"));
                    continue;
                }

                var territoryId = cfc.TerritoryType.IsValid ? cfc.TerritoryType.RowId : 0u;
                if (territoryId == 0u)
                {
                    skipped.Add((target.CfcId, target.Category, "territory_id_is_zero"));
                    continue;
                }

                if (territoryId == target.CfcId)
                {
                    skipped.Add((target.CfcId, target.Category, $"territory_id_equals_cfc_id({territoryId})"));
                    continue;
                }

                if (existingTerr.Contains(territoryId))
                {
                    skipped.Add((target.CfcId, target.Category, $"territory_id_collision({territoryId})"));
                    continue;
                }

                var contentType = MapInventoryCategoryToContentType(target.Category);
                var cmt = cfc.ContentMemberType.IsValid ? cfc.ContentMemberType.Value : default;
                var rawMemberSize = cmt.HealersPerParty + cmt.TanksPerParty + cmt.MeleesPerParty + cmt.RangedPerParty;
                var partySize = ResolvePartySize(target.Category, rawMemberSize);
                var isHighEnd = cfc.HighEndDuty
                    || target.Category is "Extreme" or "Savage" or "CriterionSavage" or "CriterionAdvanced" or "ForaySavage";

                var expectedDefault = target.Category switch
                {
                    "AllianceRaid" or "ForayNormal" or "PVP" => 24,
                    "ForaySavage" => 48,
                    "NormalTrial" or "NormalRaid" or "Extreme" or "Savage" or "TreasureHunt" or "SpecialForay" => 8,
                    "Quest" => 1,
                    _ => 4
                };
                if (!string.Equals(target.Category, "AllianceRaid", StringComparison.OrdinalIgnoreCase) && partySize != expectedDefault)
                    partySizeNotes.Add($"CFC={target.CfcId} cat={target.Category} partySize={partySize} (rawMember={rawMemberSize})");

                var (dutyKey, displaySeed) = BuildInventoryDutyKey(target, territoryId, usedKeys);
                usedKeys.Add(dutyKey);
                existingCfc.Add(target.CfcId);
                existingTerr.Add(territoryId);

                var zhName = NormalizeLocalizedName("zh", cfc.Name.ToString());
                var newDuty = new JsonObject
                {
                    ["dutyKey"] = dutyKey,
                    ["territoryId"] = territoryId,
                    ["contentFinderConditionId"] = target.CfcId,
                    ["name"] = displaySeed
                };
                if (!string.IsNullOrWhiteSpace(zhName))
                {
                    newDuty["localizedNames"] = new JsonObject
                    {
                        ["zh"] = zhName
                    };
                }
                newDuty["contentType"] = contentType;
                newDuty["partySize"] = partySize;
                newDuty["isHighEnd"] = isHighEnd;
                dutiesArr.Add(newDuty);

                var newManifest = new JsonObject
                {
                    ["dutyKey"] = dutyKey,
                    ["territoryId"] = territoryId,
                    ["contentFinderConditionId"] = target.CfcId,
                    ["strategiesFile"] = null,
                    ["waymarksFile"] = null,
                    ["hasCustomScript"] = false,
                    ["scriptDirectory"] = null
                };
                manifestArr.Add(newManifest);

                addedKeys.Add(dutyKey);
                addedCfcs.Add(target.CfcId);
                if (isHighEnd)
                    highEndFlagged.Add((dutyKey, target.CfcId, territoryId, target.Category, zhName));

                Console.WriteLine($"  ADDED   {dutyKey,-32} CFC={target.CfcId,4} Terr={territoryId,4} Type={contentType,-7} Size={partySize,2} HighEnd={isHighEnd} Cat={target.Category}");
            }
        }

        FlowJsonOptions.WriteTextAtomic(dutiesPath, dutiesRoot.ToJsonString(FlowJsonOptions.Write));
        FlowJsonOptions.WriteTextAtomic(manifestPath, manifestRoot.ToJsonString(FlowJsonOptions.Write));

        Console.WriteLine($"[sync-cfc] Summary: Added={addedKeys.Count}, Skipped={skipped.Count}, ExistingPreserved={existingDutiesCount}/{existingManifestCount}, TotalDuties={dutiesArr.Count}, TotalManifest={manifestArr.Count}.");
        Console.WriteLine($"[sync-cfc] AddedKeys: {string.Join(",", addedKeys)}");
        Console.WriteLine($"[sync-cfc] AddedCfcs: {string.Join(",", addedCfcs)}");
        if (skipped.Count > 0)
        {
            Console.WriteLine("[sync-cfc] Skipped entries:");
            foreach (var (cfcId, cat, reason) in skipped)
                Console.WriteLine($"  SKIP    CFC={cfcId,4} Cat={cat,-16} Reason={reason}");
        }
        if (highEndFlagged.Count > 0)
        {
            Console.WriteLine("[sync-cfc] HighEndDuty=true entries:");
            foreach (var (key, cfcId, terr, cat, zh) in highEndFlagged)
                Console.WriteLine($"  HIGHEND {key,-32} CFC={cfcId,4} Terr={terr,4} Cat={cat,-16} Zh={zh}");
        }
        if (partySizeNotes.Count > 0)
        {
            Console.WriteLine("[sync-cfc] Non-default partySize notes:");
            foreach (var note in partySizeNotes)
                Console.WriteLine($"  PARTY   {note}");
        }

        return 0;
    }

    private static List<InventoryDutyTarget> LoadTargetsFromInventory(
        string inventoryPath,
        HashSet<string> allowedTiers,
        bool includeAllTiers,
        HashSet<uint> excludedCfcs,
        string? extraSpecialRaw)
    {
        if (!File.Exists(inventoryPath))
            throw new FileNotFoundException($"Inventory JSON not found: {inventoryPath}");

        using var doc = JsonDocument.Parse(File.ReadAllText(inventoryPath));
        if (!doc.RootElement.TryGetProperty("missingDuties", out var arr) || arr.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Inventory JSON missing 'missingDuties' array.");

        var list = new List<InventoryDutyTarget>();
        var seenCfcs = new HashSet<uint>();
        foreach (var el in arr.EnumerateArray())
        {
            var tier = el.TryGetProperty("tier", out var tp) && tp.ValueKind == JsonValueKind.String ? tp.GetString() ?? string.Empty : string.Empty;
            var tierMatched = includeAllTiers
                || allowedTiers.Contains(tier)
                || (string.Equals(tier, "normal_pve", StringComparison.OrdinalIgnoreCase) && allowedTiers.Contains("Normal PVE"));
            if (!tierMatched)
                continue;

            if (!el.TryGetProperty("cfcId", out var cp) || !cp.TryGetUInt32(out var cfcId) || cfcId == 0u)
                continue;

            if (excludedCfcs.Contains(cfcId))
                continue;

            var category = el.TryGetProperty("category", out var catP) && catP.ValueKind == JsonValueKind.String ? catP.GetString() ?? string.Empty : string.Empty;
            if (category is not (
                "Dungeon" or "CriterionNormal" or "CriterionSavage" or "CriterionAdvanced"
                or "NormalTrial" or "NormalRaid" or "AllianceRaid"
                or "Extreme" or "Savage" or "ForaySavage" or "ForayNormal"
                or "Quest" or "TreasureHunt" or "HallOfTheNovice" or "PVP"))
            {
                continue;
            }

            var bmrFolder = el.TryGetProperty("bmrFolder", out var fp) && fp.ValueKind == JsonValueKind.String ? fp.GetString() ?? string.Empty : string.Empty;
            var sampleClass = el.TryGetProperty("sampleClassName", out var sp) && sp.ValueKind == JsonValueKind.String ? sp.GetString() ?? string.Empty : string.Empty;
            if (seenCfcs.Add(cfcId))
                list.Add(new InventoryDutyTarget(cfcId, category, bmrFolder, sampleClass));
        }

        if (!string.IsNullOrWhiteSpace(extraSpecialRaw))
        {
            foreach (var entry in extraSpecialRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var sep = entry.IndexOf(':');
                if (sep <= 0 || sep >= entry.Length - 1)
                    throw new ArgumentException($"Invalid --extra-special-cfcs entry '{entry}'; expected '<cfcId>:<keySeed>'.");
                if (!uint.TryParse(entry[..sep], out var cfcId) || cfcId == 0u)
                    throw new ArgumentException($"Invalid CFC ID in --extra-special-cfcs entry '{entry}'.");
                if (excludedCfcs.Contains(cfcId))
                    continue;
                var seed = entry[(sep + 1)..].Trim();
                if (seenCfcs.Add(cfcId))
                    list.Add(new InventoryDutyTarget(cfcId, "SpecialForay", seed, seed));
            }
        }

        return list.OrderBy(t => t.CfcId).ToList();
    }

    private static string MapInventoryCategoryToContentType(string category) => category switch
    {
        "Dungeon" or "CriterionNormal" or "CriterionSavage" or "CriterionAdvanced" => "Dungeon",
        "NormalTrial" or "Extreme" => "Trial",
        "NormalRaid" or "Savage" or "AllianceRaid" or "ForayNormal" or "ForaySavage" => "Raid",
        "TreasureHunt" or "Quest" or "HallOfTheNovice" or "PVP" => "Unknown",
        "SpecialForay" => "Special",
        _ => throw new InvalidOperationException($"Unsupported inventory category '{category}'.")
    };

    private static int ResolvePartySize(string category, int rawMemberSize) => category switch
    {
        "AllianceRaid" => 24,
        "ForaySavage" => rawMemberSize > 0 ? rawMemberSize : 48,
        "ForayNormal" => rawMemberSize > 0 ? rawMemberSize : 24,
        "PVP" => rawMemberSize > 0 ? rawMemberSize : 24,
        "NormalTrial" or "NormalRaid" or "Extreme" or "Savage" or "TreasureHunt" or "SpecialForay" => rawMemberSize > 0 ? rawMemberSize : 8,
        "Quest" => rawMemberSize > 0 ? rawMemberSize : 1,
        "Dungeon" or "CriterionNormal" or "CriterionSavage" or "CriterionAdvanced" or "HallOfTheNovice" => rawMemberSize > 0 ? rawMemberSize : 4,
        _ => 4
    };

    private static (string DutyKey, string DisplaySeed) BuildInventoryDutyKey(
        InventoryDutyTarget target,
        uint territoryId,
        HashSet<string> usedKeys)
    {
        var parts = target.BmrFolder.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var leaf = parts.Length > 0 ? parts[^1] : string.Empty;
        var isGenericLeaf = leaf is "Alliance" or "Raid" or "Dungeon" or "Trial" or "Criterion"
            or "Savage" or "Extreme" or "Quest" or "MSQ" or "Hildibrand"
            or "HallOfTheNovice" or "TreasureHunt" or "PVP" or "Foray" or "Advanced"
            or "Role" or "Job";
        var source = (!isGenericLeaf && !string.IsNullOrWhiteSpace(leaf))
            ? leaf
            : (!string.IsNullOrWhiteSpace(target.SampleClassName) ? target.SampleClassName : $"cfc_{target.CfcId}");

        var displaySeed = SanitizeAsciiPrintable(source);
        var key = SanitizeDutyKey(source);
        if (string.Equals(target.Category, "CriterionSavage", StringComparison.OrdinalIgnoreCase)
            && !key.EndsWith("_savage", StringComparison.Ordinal))
        {
            key += "_savage";
        }
        if (usedKeys.Contains(key))
            key = $"{key}_{territoryId}";
        if (usedKeys.Contains(key))
            key = $"{key}_{target.CfcId}";
        return (key, string.IsNullOrEmpty(displaySeed) ? key : displaySeed);
    }

    private static string SanitizeDutyKey(string raw)
    {
        var s = NonIdChars().Replace(raw.ToLowerInvariant(), "_").Trim('_');
        while (s.Contains("__", StringComparison.Ordinal))
            s = s.Replace("__", "_", StringComparison.Ordinal);
        if (string.IsNullOrEmpty(s))
            return "d_unknown";
        if (!char.IsAsciiLetterLower(s[0]))
            s = "d_" + s;
        return s;
    }

    private static string SanitizeAsciiPrintable(string raw)
    {
        var sb = new System.Text.StringBuilder(raw.Length);
        foreach (var ch in raw)
        {
            if (ch >= 32 && ch <= 126)
                sb.Append(ch);
        }
        return sb.ToString().Trim();
    }

    private static int RunSyncLocalizedNames(Dictionary<string, string> opts)
    {
        var dataDir = RequireOption(opts, "data");
        opts.TryGetValue("game-cn", out var gameCnDir);
        opts.TryGetValue("game-global", out var gameGlobalDir);
        opts.TryGetValue("csv-dir", out var csvDir);
        var allowMismatch = opts.ContainsKey("allow-mismatch");

        if (string.IsNullOrWhiteSpace(gameCnDir)
            && string.IsNullOrWhiteSpace(gameGlobalDir)
            && string.IsNullOrWhiteSpace(csvDir))
        {
            throw new ArgumentException("At least one of --game-cn, --game-global, or --csv-dir is required.");
        }

        string[] orderedLangs = ["zh", "en", "ja", "de", "fr"];
        var tables = new Dictionary<string, Dictionary<uint, CfcNameRow>>(StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(gameCnDir))
        {
            using var cnData = OpenGameData(gameCnDir, Language.ChineseSimplified);
            tables["zh"] = LoadCfcNamesFromLumina(cnData, Language.ChineseSimplified);
            Console.WriteLine($"[sync-localized-names] Loaded zh from Lumina CN: {tables["zh"].Count} CFC rows.");
        }

        if (!string.IsNullOrWhiteSpace(gameGlobalDir))
        {
            using var globalData = OpenGameData(gameGlobalDir, Language.English);
            (string Code, Language Lang)[] globalLangs =
            [
                ("en", Language.English),
                ("ja", Language.Japanese),
                ("de", Language.German),
                ("fr", Language.French)
            ];
            foreach (var (code, lang) in globalLangs)
            {
                var map = LoadCfcNamesFromLumina(globalData, lang);
                if (map.Count > 0)
                {
                    tables[code] = map;
                    Console.WriteLine($"[sync-localized-names] Loaded {code} from Lumina Global: {map.Count} CFC rows.");
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(csvDir))
        {
            foreach (var lang in orderedLangs)
            {
                if (tables.ContainsKey(lang))
                    continue;

                var csvPath = Path.Combine(csvDir, $"ContentFinderCondition.{lang}.csv");
                if (!File.Exists(csvPath))
                    continue;

                var map = LoadCfcNamesFromCsv(csvPath);
                if (map.Count > 0)
                {
                    tables[lang] = map;
                    Console.WriteLine($"[sync-localized-names] Loaded {lang} from CSV ({Path.GetFileName(csvPath)}): {map.Count} CFC rows.");
                }
            }
        }

        if (tables.Count == 0)
            throw new InvalidOperationException("No ContentFinderCondition name tables were loaded from the provided sources.");

        var packRoot = ResolvePackRoot(dataDir);
        var dutiesPath = Path.Combine(packRoot, "global", "duties", "metadata.json");
        var dutiesRoot = JsonNode.Parse(File.ReadAllText(dutiesPath))!.AsObject();
        var dutiesArr = dutiesRoot["duties"]!.AsArray();

        var coverage = orderedLangs.ToDictionary(l => l, _ => 0, StringComparer.OrdinalIgnoreCase);
        var mismatches = 0;

        for (var i = 0; i < dutiesArr.Count; i++)
        {
            var obj = dutiesArr[i]!.AsObject();
            var dutyKey = obj["dutyKey"]!.GetValue<string>();
            var territoryId = obj["territoryId"]!.GetValue<uint>();
            var cfcId = obj["contentFinderConditionId"]!.GetValue<uint>();

            var merged = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (obj["localizedNames"] is JsonObject existingLoc)
            {
                foreach (var kv in existingLoc)
                {
                    if (kv.Value is JsonValue jv && jv.TryGetValue<string>(out var val)
                        && !string.IsNullOrWhiteSpace(kv.Key) && !string.IsNullOrWhiteSpace(val))
                    {
                        merged[kv.Key.Trim().ToLowerInvariant()] = val.Trim();
                    }
                }
            }

            foreach (var lang in orderedLangs)
            {
                if (!tables.TryGetValue(lang, out var map) || !map.TryGetValue(cfcId, out var row))
                    continue;

                if (row.TerritoryId != 0u && row.TerritoryId != territoryId)
                {
                    Console.Error.WriteLine($"  WARN [{dutyKey}] ({lang}) CFC {cfcId} territory mismatch: duties.json={territoryId} vs source={row.TerritoryId}");
                    mismatches++;
                }

                var normalized = NormalizeLocalizedName(lang, row.Name);
                if (!string.IsNullOrWhiteSpace(normalized))
                    merged[lang] = normalized;
            }

            if (merged.Count > 0)
            {
                var locObj = new JsonObject();
                foreach (var lang in orderedLangs)
                {
                    if (merged.TryGetValue(lang, out var val))
                    {
                        locObj[lang] = val;
                        coverage[lang]++;
                    }
                }
                foreach (var kv in merged.OrderBy(k => k.Key, StringComparer.Ordinal))
                {
                    if (!locObj.ContainsKey(kv.Key))
                        locObj[kv.Key] = kv.Value;
                }

                dutiesArr[i] = RebuildDutyObjectWithLocalizedNames(obj, locObj);
            }
        }

        if (mismatches > 0 && !allowMismatch)
        {
            Console.Error.WriteLine($"[sync-localized-names] Aborted write due to {mismatches} territory mismatch(es) (pass --allow-mismatch to override).");
            return 3;
        }

        FlowJsonOptions.WriteTextAtomic(dutiesPath, dutiesRoot.ToJsonString(FlowJsonOptions.Write));
        Console.WriteLine($"[sync-localized-names] Updated {dutiesArr.Count} duties (territoryMismatches={mismatches}).");
        foreach (var lang in orderedLangs)
            Console.WriteLine($"  {lang}: {coverage[lang]}/{dutiesArr.Count}");

        return mismatches == 0 ? 0 : 3;
    }

    private static JsonObject RebuildDutyObjectWithLocalizedNames(JsonObject source, JsonObject localizedNames)
    {
        var rebuilt = new JsonObject();
        var inserted = false;
        foreach (var kv in source)
        {
            if (string.Equals(kv.Key, "localizedNames", StringComparison.Ordinal))
                continue;

            rebuilt[kv.Key] = kv.Value?.DeepClone();
            if (string.Equals(kv.Key, "name", StringComparison.Ordinal))
            {
                rebuilt["localizedNames"] = localizedNames;
                inserted = true;
            }
        }

        if (!inserted)
            rebuilt["localizedNames"] = localizedNames;

        return rebuilt;
    }

    private static Dictionary<uint, CfcNameRow> LoadCfcNamesFromLumina(GameData gameData, Language language)
    {
        var sheet = gameData.GetExcelSheet<ContentFinderCondition>(language);
        var map = new Dictionary<uint, CfcNameRow>();
        if (sheet is null)
            return map;

        foreach (var row in sheet)
        {
            var name = row.Name.ToString();
            if (string.IsNullOrWhiteSpace(name))
                continue;

            var terrId = row.TerritoryType.IsValid ? row.TerritoryType.RowId : 0u;
            map[row.RowId] = new CfcNameRow(name, terrId);
        }

        return map;
    }

    private static Dictionary<uint, CfcNameRow> LoadCfcNamesFromCsv(string csvPath)
    {
        var map = new Dictionary<uint, CfcNameRow>();
        using var reader = new StreamReader(csvPath, FlowJsonOptions.Utf8NoBom);
        var header = ReadCsvRecord(reader);
        if (header is null)
            return map;

        var idIdx = header.IndexOf("#");
        var nameIdx = header.IndexOf("Name");
        var terrIdx = header.IndexOf("TerritoryType");

        if (idIdx < 0 || nameIdx < 0)
        {
            // Support 3-header-row SaintCoinach/EXD CSV format where line 1 is key,0,1,... and line 2 is #,Name,...
            var second = ReadCsvRecord(reader);
            if (second is not null)
            {
                header = second;
                idIdx = header.IndexOf("#");
                nameIdx = header.IndexOf("Name");
                terrIdx = header.IndexOf("TerritoryType");
            }
        }

        if (idIdx < 0 || nameIdx < 0)
            throw new InvalidDataException($"CSV '{csvPath}' missing '#' or 'Name' column.");

        while (ReadCsvRecord(reader) is { } cols)
        {
            if (cols.Count == 1 && string.IsNullOrWhiteSpace(cols[0]))
                continue;
            if (idIdx >= cols.Count || nameIdx >= cols.Count)
                continue;

            if (!uint.TryParse(cols[idIdx], out var cfcId) || cfcId == 0u)
                continue;

            var name = cols[nameIdx];
            if (string.IsNullOrWhiteSpace(name))
                continue;

            var terrId = 0u;
            if (terrIdx >= 0 && terrIdx < cols.Count)
                uint.TryParse(cols[terrIdx], out terrId);

            map[cfcId] = new CfcNameRow(name, terrId);
        }

        return map;
    }

    private static List<string>? ReadCsvRecord(StreamReader reader)
    {
        var line = reader.ReadLine();
        if (line is null)
            return null;

        var fields = new List<string>();
        var sb = new System.Text.StringBuilder(line.Length);
        var inQuotes = false;

        while (true)
        {
            for (var i = 0; i < line.Length; i++)
            {
                var c = line[i];
                if (inQuotes)
                {
                    if (c == '"' && i + 1 < line.Length && line[i + 1] == '"')
                    {
                        sb.Append('"');
                        i++;
                    }
                    else if (c == '"')
                    {
                        inQuotes = false;
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }
                else if (c == '"')
                {
                    inQuotes = true;
                }
                else if (c == ',')
                {
                    fields.Add(sb.ToString());
                    sb.Clear();
                }
                else
                {
                    sb.Append(c);
                }
            }

            if (!inQuotes)
                break;

            var cont = reader.ReadLine();
            if (cont is null)
                break;
            sb.Append('\n');
            line = cont;
        }

        fields.Add(sb.ToString());
        return fields;
    }

    private static string NormalizeLocalizedName(string lang, string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        // Strip invisible soft hyphens (U+00AD) so substring search matches naturally.
        var cleaned = raw.Replace("\u00AD", string.Empty, StringComparison.Ordinal).Trim();
        if (cleaned.Length == 0)
            return string.Empty;

        if (string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase))
        {
            // Normalize FFXIV en-dash (U+2013) in names like Tam-Tara / Toto-Rak to ASCII hyphen.
            cleaned = cleaned.Replace('\u2013', '-');
        }

        if (lang is "en" or "de" or "fr" && char.IsLower(cleaned[0]))
        {
            // Match FFXIV Duty Finder title casing (capitalize leading article/letter).
            cleaned = string.Concat(char.ToUpper(cleaned[0], System.Globalization.CultureInfo.InvariantCulture).ToString(), cleaned.AsSpan(1));
        }

        return cleaned;
    }

    private static int RunExtractFlows(Dictionary<string, string> opts)
    {
        var gameDir = RequireOption(opts, "game");
        var dataDir = RequireOption(opts, "data");
        var reportPath = opts.GetValueOrDefault("report");
        var skipSet = new HashSet<uint>();

        if (opts.TryGetValue("skip-territories", out var skipRaw))
        {
            foreach (var part in skipRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!uint.TryParse(part, out var tid))
                    throw new ArgumentException($"Invalid territoryId in --skip-territories: '{part}'.");
                skipSet.Add(tid);
            }
        }
        else
        {
            // Default preserves hand-verified Haukke Manor 1040.flow.json when --skip-territories is omitted.
            skipSet.Add(1040u);
        }

        using var gameData = OpenGameData(gameDir);
        var dawnEntries = LoadDawnEntries(gameData);
        var eobjNameSheet = gameData.GetExcelSheet<EObjName>()!;
        var packRoot = ResolvePackRoot(dataDir);
        var dutyMetaByTerr = LoadDutyMetadata(packRoot);
        var dutiesDir = Path.Combine(packRoot, "duties");
        Directory.CreateDirectory(dutiesDir);

        var generated = new List<ExtractedFlowEntry>();
        var skipped = new List<SkippedFlowEntry>();
        var needsCapture = new List<NeedsCaptureEntry>();

        foreach (var entry in dawnEntries)
        {
            if (skipSet.Contains(entry.TerritoryId))
            {
                skipped.Add(new SkippedFlowEntry(entry.TerritoryId, entry.ContentFinderConditionId, "explicitly_skipped_preserve_manual"));
                continue;
            }

            if (!dutyMetaByTerr.TryGetValue(entry.TerritoryId, out var meta))
            {
                needsCapture.Add(new NeedsCaptureEntry(entry.TerritoryId, entry.ContentFinderConditionId, null, entry.ZhName, entry.IsTrial, entry.SupportsTrust, "missing_metadata_entry", 0, null));
                continue;
            }

            var extraction = ExtractFlowFromLgb(gameData, eobjNameSheet, entry, meta, dataDir);
            if (extraction.Document is null)
            {
                needsCapture.Add(new NeedsCaptureEntry(
                    entry.TerritoryId,
                    entry.ContentFinderConditionId,
                    meta.DutyKey,
                    entry.ZhName,
                    entry.IsTrial,
                    entry.SupportsTrust,
                    extraction.RejectReason,
                    0,
                    extraction.Stats));
                continue;
            }

            // Strictly validate with steep-only warning aligned with DutyFlowValidator Option A.
            var issues = FlowSelfValidator.Validate(extraction.Document, steepOnlyElevationWarning: true);
            var blocking = issues.Where(i => i.IsError || i.Code == "DF_LARGE_ELEVATION_STEP").ToList();
            if (blocking.Count > 0)
            {
                needsCapture.Add(new NeedsCaptureEntry(
                    entry.TerritoryId,
                    entry.ContentFinderConditionId,
                    meta.DutyKey,
                    entry.ZhName,
                    entry.IsTrial,
                    entry.SupportsTrust,
                    $"validation_failed:{blocking[0].Code}:{blocking[0].Message}",
                    blocking.Count,
                    extraction.Stats));
                continue;
            }

            var outFile = Path.Combine(dutiesDir, meta.DutyKey, "flow.json");
            var json = JsonSerializer.Serialize(extraction.Document, FlowJsonOptions.Write);
            FlowJsonOptions.WriteTextAtomic(outFile, json);

            var warnings = issues.Where(i => !i.IsError).ToList();
            generated.Add(new ExtractedFlowEntry(
                entry.TerritoryId,
                entry.ContentFinderConditionId,
                meta.DutyKey,
                entry.ZhName,
                entry.IsTrial,
                entry.SupportsTrust,
                extraction.Document.Nodes.Count,
                extraction.Document.Nodes.Count(n => n.Kind == "BossArena"),
                extraction.Document.Nodes.Count(FlowSelfValidator.IsWarpNode),
                warnings.Count,
                warnings.Select(w => $"{w.Code}({w.NodeId})").ToArray(),
                $"duties/{meta.DutyKey}/flow.json"));
        }

        Console.WriteLine($"[extract-flows] Generated={generated.Count}, Skipped={skipped.Count}, NeedsCapture={needsCapture.Count} (TotalDawn={dawnEntries.Count})");
        foreach (var g in generated)
            Console.WriteLine($"  OK    T={g.TerritoryId,4} C={g.ContentFinderConditionId,4} nodes={g.NodeCount,2} boss={g.BossCount} warp={g.WarpCount} warn={g.WarningCount} {g.DutyKey}");
        Console.WriteLine("--- Needs In-Game Capture ---");
        foreach (var nc in needsCapture)
            Console.WriteLine($"  MISS  T={nc.TerritoryId,4} C={nc.ContentFinderConditionId,4} {nc.Reason}");

        if (!string.IsNullOrWhiteSpace(reportPath))
        {
            var reportObj = new { generatedCount = generated.Count, skippedCount = skipped.Count, needsCaptureCount = needsCapture.Count, generated, skipped, needsCapture };
            FlowJsonOptions.WriteTextAtomic(reportPath, JsonSerializer.Serialize(reportObj, FlowJsonOptions.Write));
            Console.WriteLine($"[extract-flows] Report written to {reportPath}");
        }

        return 0;
    }

    private static ExtractionResult ExtractFlowFromLgb(
        GameData gameData,
        ExcelSheet<EObjName> eobjNameSheet,
        DawnEntry entry,
        DutyMetaRich meta,
        string dataDir)
    {
        var levelDir = entry.BgPath.Contains('/') ? entry.BgPath[..entry.BgPath.LastIndexOf('/')] : entry.BgPath;
        var pmObjects = LoadLgbObjects(gameData, $"bg/{levelDir}/planmap.lgb");
        var peObjects = LoadLgbObjects(gameData, $"bg/{levelDir}/planevent.lgb");
        var bgObjects = entry.IsTrial ? LoadLgbObjects(gameData, $"bg/{levelDir}/bg.lgb") : [];
        var allPlan = pmObjects.Concat(peObjects).ToList();

        var pops = allPlan.Where(o => o.Obj.AssetType == LayerEntryType.PopRange)
            .Select(o => new RawAnchor("PopRange", o.Obj.InstanceId, 0u, ToSys(o.Obj.Transform.Translation), string.Empty, "PopRange", o.LayerName))
            .Where(a => IsFinite(a.Pos))
            .ToList();

        var eobjs = new List<RawAnchor>();
        foreach (var entryObj in allPlan.Where(o => o.Obj.AssetType == LayerEntryType.EventObject))
        {
            var o = entryObj.Obj;
            var pos = ToSys(o.Transform.Translation);
            if (o.Object is not LayerCommon.EventInstanceObject eio || !IsFinite(pos))
                continue;
            var baseId = eio.ParentData.BaseId;
            var name = eobjNameSheet.TryGetRow(baseId, out var nm) ? nm.Singular.ToString() : string.Empty;
            var kind = ClassifyEventObject(baseId, name);
            eobjs.Add(new RawAnchor("EventObject", o.InstanceId, baseId, pos, name, kind, entryObj.LayerName));
        }

        var eranges = allPlan.Where(o => o.Obj.AssetType == LayerEntryType.EventRange)
            .Select(o => new RawAnchor("EventRange", o.Obj.InstanceId, 0u, ToSys(o.Obj.Transform.Translation), string.Empty, "EventRange", o.LayerName))
            .Where(a => IsFinite(a.Pos))
            .ToList();

        var mranges = allPlan.Where(o => o.Obj.AssetType == LayerEntryType.MapRange)
            .Select(o => new RawAnchor("MapRange", o.Obj.InstanceId, 0u, ToSys(o.Obj.Transform.Translation), string.Empty, "MapRange", o.LayerName))
            .Where(a => IsFinite(a.Pos))
            .ToList();

        var colBoxes = bgObjects.Where(o => o.Obj.AssetType == LayerEntryType.CollisionBox)
            .Select(o => ToSys(o.Obj.Transform.Translation))
            .Where(IsFinite)
            .ToList();

        var bossStages = LoadBossStagesFromFlow(dataDir, meta.TerritoryId).Select(s => s.StageId).ToList();
        var stats = $"pop={pops.Count},eobj={eobjs.Count},erange={eranges.Count},mrange={mranges.Count},col={colBoxes.Count},bg={bgObjects.Count},stages={bossStages.Count}";

        if (entry.IsTrial)
            return BuildTrialFlow(entry, meta, pops, eobjs, mranges, colBoxes, bossStages, stats);

        return BuildDungeonFlow(entry, meta, pops, eobjs, eranges, mranges, bossStages, stats);
    }

    private static ExtractionResult BuildTrialFlow(
        DawnEntry entry,
        DutyMetaRich meta,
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
        var spawnArenaDist = MathF.Sqrt(HorizDistSq(spawn, arenaCenter));
        if (spawnArenaDist > 2.5f && spawnArenaDist <= MaxValidJumpHorizY)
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
        DutyMetaRich meta,
        List<RawAnchor> pops,
        List<RawAnchor> eobjs,
        List<RawAnchor> eranges,
        List<RawAnchor> mranges,
        List<string> bossStages,
        string stats)
    {
        if (pops.Count == 0)
            return new ExtractionResult(null, "no_poprange_spawn", stats);

        // Identify dungeon exit point, verified entrance markers, boss seal gates (2007457/2002872) and markers (2002735).
        var exitPoint = eobjs.FirstOrDefault(e => e.BaseId == ExitPointEObjId);
        var startRings = eobjs.Where(e => e.BaseId == StartRingEObjId).ToList();
        var shortcuts = eobjs.Where(e => e.BaseId == ShortcutEObjId).ToList();
        var portalOrLift = eobjs.Where(e => e.Kind is "Portal" or "Lift").ToList();
        var bossMarkers = eobjs.Where(e => e.BaseId == BossBoundaryMarkerEObjId).ToList();
        var bossGates = eobjs.Where(e =>
            e.BaseId == BossGateEObjId
            || (e.BaseId == ModernBossGateEObjId
                && (e.LayerName.Contains("Boss", StringComparison.OrdinalIgnoreCase)
                    || bossMarkers.Any(m => MathF.Abs(m.Pos.Y - e.Pos.Y) <= 8f && HorizDistSq(m.Pos, e.Pos) <= 35f * 35f))))
            .ToList();

        // 1. Resolve true dungeon entrance strictly from verified EObj 2000182 / 2000700 markers (never farthest PopRange).
        var trueEntrance = ResolveVerifiedEntrance(startRings, shortcuts, exitPoint);
        if (trueEntrance is null)
            return new ExtractionResult(null, "missing_verified_entrance_marker", stats);

        // 2. Cluster boss gates / markers to find genuine BossArena centers and explicit Boss1/2/3 layer ordering.
        var bossClusters = DetectBossArenas(bossMarkers, bossGates, pops, meta.DefaultArena);

        // 3. Collect real ground anchors from planmap.lgb / planevent.lgb (exclude wipe-recovery Shortcut 2000700 from warp graph).
        var entranceAnchor = new RawAnchor("Entrance", 0u, StartRingEObjId, trueEntrance.Value, "Entrance", "Entrance", "Entrance");
        var allCandidates = new List<RawAnchor> { entranceAnchor };
        allCandidates.AddRange(pops);
        allCandidates.AddRange(mranges);
        allCandidates.AddRange(eranges);
        allCandidates.AddRange(portalOrLift);
        allCandidates.AddRange(bossMarkers);
        allCandidates.AddRange(eobjs.Where(e => e.Kind is "Door" or "Lever"));

        // Inject each detected BossCluster center so staged pathfinding passes straight through each boss arena.
        var bossCandidateIndices = new int[bossClusters.Count];
        for (var i = 0; i < bossClusters.Count; i++)
        {
            bossCandidateIndices[i] = allCandidates.Count;
            allCandidates.Add(new RawAnchor("BossCenter", 0u, 0u, bossClusters[i].Center, string.Empty, "BossCenter", bossClusters[i].LayerName));
        }

        // Build real 3D elevation check: refuse dungeons where all extracted planmap points collapsed to Y=0.
        var nonZeroCount = allCandidates.Count(c => MathF.Abs(c.Pos.Y) > 0.01f);
        if (nonZeroCount == 0)
            return new ExtractionResult(null, "all_lgb_anchors_y_zero", stats);

        const int startIdx = 0;

        // 4. Build strictly directed verified warp edges from *_Gmck / *_Gimmick layers (never wildcard Portal->PopRange).
        var verifiedWarps = BuildVerifiedWarpEdges(allCandidates);

        // 5. Build adjacency list once and compute shortest-path distances from true entrance.
        var walkableAdj = BuildWalkableAdjacency(allCandidates);
        var (startDist, _) = ComputeShortestPaths(allCandidates.Count, walkableAdj, verifiedWarps, startIdx);

        // Keep only reachable boss clusters and sort by explicit layer boss index (if present), else graph distance.
        var reachableBosses = new List<(BossCluster Cluster, int CandidateIdx, float GraphDist)>();
        for (var i = 0; i < bossClusters.Count; i++)
        {
            var cIdx = bossCandidateIndices[i];
            if (!float.IsPositiveInfinity(startDist[cIdx]))
                reachableBosses.Add((bossClusters[i], cIdx, startDist[cIdx]));
        }

        reachableBosses.Sort(static (a, b) =>
        {
            if (a.Cluster.LayerBossOrder > 0 && b.Cluster.LayerBossOrder > 0 && a.Cluster.LayerBossOrder != b.Cluster.LayerBossOrder)
                return a.Cluster.LayerBossOrder.CompareTo(b.Cluster.LayerBossOrder);
            return a.GraphDist.CompareTo(b.GraphDist);
        });

        // Deduplicate boss rooms that landed within 30y of each other on the same floor.
        var orderedBosses = new List<(BossCluster Cluster, int CandidateIdx)>();
        foreach (var rb in reachableBosses)
        {
            if (orderedBosses.Any(ob => MathF.Abs(ob.Cluster.Center.Y - rb.Cluster.Center.Y) <= 8f && HorizDistSq(ob.Cluster.Center, rb.Cluster.Center) <= 30f * 30f))
                continue;
            orderedBosses.Add((rb.Cluster, rb.CandidateIdx));
        }

        // Check if exitPoint sits beyond the last ordered boss (or if no boss cluster was detected).
        var exitIdx = exitPoint is not null ? FindClosestIndex(allCandidates, exitPoint.Pos) : -1;
        var exitReachable = exitIdx >= 0 && !float.IsPositiveInfinity(startDist[exitIdx]);

        // Completeness gate: for dungeons with 3+ known boss stages, reject truncated half-dungeon paths.
        if (bossStages.Count >= 3 && orderedBosses.Count < 2)
            return new ExtractionResult(null, $"incomplete_boss_chain_needs_capture(found={orderedBosses.Count},expected={bossStages.Count})", stats);

        if (exitPoint is not null && !exitReachable)
            return new ExtractionResult(null, "exit_unreachable_from_entrance_needs_capture", stats);

        // Build staged waypoints: Entrance -> Boss 1 -> Boss 2 -> ... -> Final Boss.
        var stageTargets = new List<(int CandidateIdx, BossCluster? Boss, int StageIdx)>();
        for (var i = 0; i < orderedBosses.Count; i++)
        {
            var stageIdx = orderedBosses[i].Cluster.LayerBossOrder > 0
                ? orderedBosses[i].Cluster.LayerBossOrder - 1
                : i;
            stageTargets.Add((orderedBosses[i].CandidateIdx, orderedBosses[i].Cluster, stageIdx));
        }

        if (exitReachable && (stageTargets.Count == 0 || HorizDistSq(allCandidates[stageTargets[^1].CandidateIdx].Pos, exitPoint!.Pos) > 55f * 55f || MathF.Abs(allCandidates[stageTargets[^1].CandidateIdx].Pos.Y - exitPoint.Pos.Y) > 10f))
        {
            var promotedCluster = new BossCluster(
                exitPoint!.Pos,
                meta.DefaultArena is { } a ? ToFlowArena(a, exitPoint.Pos.Y) : new FlowArenaBoundsDto { Shape = "Circle", Center = ToVec(exitPoint.Pos), Radius = 20f },
                LayerName: "exit",
                LayerBossOrder: bossStages.Count > 0 ? bossStages.Count : stageTargets.Count + 1);
            stageTargets.Add((exitIdx, promotedCluster, Math.Max(0, bossStages.Count - 1)));
        }

        if (stageTargets.Count == 0)
            return new ExtractionResult(null, "no_boss_arena_identified", stats);

        // Stitch shortest path across every stage in order.
        var stitched = new List<PathStep>();
        var bossStepIndices = new Dictionary<int, (BossCluster Cluster, int StageIdx)>();
        var curStart = startIdx;
        for (var s = 0; s < stageTargets.Count; s++)
        {
            var target = stageTargets[s];
            var seg = FindPathSegment(allCandidates, walkableAdj, verifiedWarps, curStart, target.CandidateIdx);
            if (seg is null || seg.Count == 0)
                return new ExtractionResult(null, $"disconnected_stage_{s + 1}_needs_capture", stats);

            var appendFrom = stitched.Count == 0 ? 0 : 1;
            for (var k = appendFrom; k < seg.Count; k++)
                stitched.Add(seg[k]);

            if (target.Boss is not null && stitched.Count > 0)
                bossStepIndices[stitched.Count - 1] = (target.Boss, target.StageIdx);

            curStart = target.CandidateIdx;
        }

        if (stitched.Count < 2)
            return new ExtractionResult(null, "disconnected_lgb_graph_needs_capture", stats);

        // Convert ordered real 3D path into DutyFlowNode[] with explicit Transition / Interactable nodes on verified warps.
        var flowNodes = new List<FlowNodeDto>();
        var seq = 0;
        var bossEmitted = 0;

        for (var i = 0; i < stitched.Count; i++)
        {
            var cur = stitched[i];
            var next = i + 1 < stitched.Count ? stitched[i + 1] : null;

            if (bossStepIndices.TryGetValue(i, out var bossInfo))
            {
                bossEmitted++;
                var stageName = bossInfo.StageIdx >= 0 && bossInfo.StageIdx < bossStages.Count
                    ? bossStages[bossInfo.StageIdx]
                    : $"{meta.DutyKey}_b{bossEmitted}";
                flowNodes.Add(new FlowNodeDto
                {
                    Id = $"boss_{bossEmitted}_{SanitizeId(stageName)}",
                    Kind = "BossArena",
                    Position = ToVec(bossInfo.Cluster.Center),
                    ToleranceYalms = 3f,
                    BossKey = stageName,
                    PrimaryBossDataId = 0u,
                    ArenaBounds = bossInfo.Cluster.Bounds,
                    WaitForParty = true,
                    PartyGatherDistanceYalms = 18f
                });
                continue;
            }

            var isWarpStep = next is not null && (!IsWalkableEdge(cur.Anchor.Pos, next.Anchor.Pos) || verifiedWarps.Contains((cur.CandidateIdx, next.CandidateIdx)));
            if (isWarpStep && next is not null)
            {
                var isExplicitPortalOrLift = cur.Anchor.BaseId != 0u && cur.Anchor.Kind is "Portal" or "Lift";
                var kind = isExplicitPortalOrLift ? "Interactable" : "Transition";

                var warpNode = new FlowNodeDto
                {
                    Id = $"warp_{++seq}_{(cur.Anchor.BaseId != 0 ? cur.Anchor.BaseId.ToString() : cur.Anchor.Source.ToLowerInvariant())}",
                    Kind = kind,
                    Position = ToVec(cur.Anchor.Pos),
                    ToleranceYalms = isExplicitPortalOrLift ? 2.5f : 1.5f,
                    DataId = isExplicitPortalOrLift ? cur.Anchor.BaseId : 0u,
                    InteractableKind = cur.Anchor.Kind is "Portal" ? "Portal" : cur.Anchor.Kind is "Lift" ? "Lift" : "Generic",
                    RequiresYesNo = false,
                    TransitionMinDisplacementYalms = 12f,
                    TransitionTimeoutSec = 20f,
                    ExpectedDestination = ToVec(next.Anchor.Pos)
                };
                if (isExplicitPortalOrLift)
                {
                    warpNode.AllowInCombat = false;
                    warpNode.MaxInteractDistanceYalms = 3.5f;
                    warpNode.SearchRadiusYalms = 15f;
                    warpNode.InteractTimeoutSec = 15f;
                }

                flowNodes.Add(warpNode);
                continue;
            }

            if (i > 0 && flowNodes.Count > 0)
            {
                var prev = flowNodes[^1];
                var d = Vector3.Distance(prev.Position.ToVector3(), cur.Anchor.Pos);
                if (d < MinAnchorSpacingY && i != stitched.Count - 1)
                    continue;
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

        // Trim any trailing PullAnchor nodes after the final BossArena.
        var lastBossPos = flowNodes.FindLastIndex(n => n.Kind == "BossArena");
        if (lastBossPos < 0)
            return new ExtractionResult(null, "no_boss_arena_identified", stats);
        if (lastBossPos < flowNodes.Count - 1)
            flowNodes.RemoveRange(lastBossPos + 1, flowNodes.Count - 1 - lastBossPos);

        // Hard sanity check: nodes[0] must actually start at the verified dungeon entrance.
        if (flowNodes.Count == 0
            || MathF.Sqrt(HorizDistSq(flowNodes[0].Position.ToVector3(), trueEntrance.Value)) > 45f
            || MathF.Abs(flowNodes[0].Position.Y - trueEntrance.Value.Y) > 8f)
        {
            return new ExtractionResult(null, "start_node_not_at_verified_entrance", stats);
        }

        if (flowNodes.Count < 3)
            return new ExtractionResult(null, $"too_few_connected_nodes({flowNodes.Count})", stats);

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

    internal static Vector3? ResolveVerifiedEntrance(
        List<RawAnchor> startRings,
        List<RawAnchor> shortcuts,
        RawAnchor? exitPoint)
    {
        // Prefer an EObj 2000182 sitting together with an entrance shortcut 2000700 (within 45y horiz, |dY| <= 10y).
        foreach (var sr in startRings)
        {
            if (shortcuts.Any(sc => MathF.Abs(sc.Pos.Y - sr.Pos.Y) <= 10f && HorizDistSq(sc.Pos, sr.Pos) <= 45f * 45f))
                return sr.Pos;
        }

        // Next prefer an EObj 2000700 sufficiently separated from the final exit point.
        foreach (var sc in shortcuts)
        {
            if (exitPoint is null || Vector3.Distance(sc.Pos, exitPoint.Pos) > 60f)
                return sc.Pos;
        }

        // Finally fall back to EObj 2000182 separated from the final exit point.
        foreach (var sr in startRings)
        {
            if (exitPoint is null || Vector3.Distance(sr.Pos, exitPoint.Pos) > 60f)
                return sr.Pos;
        }

        return null;
    }

    internal static HashSet<(int FromIdx, int ToIdx)> BuildVerifiedWarpEdges(List<RawAnchor> candidates)
    {
        var warps = new HashSet<(int, int)>();
        var gmck = new List<(int CandidateIdx, RawAnchor Anchor)>();

        for (var i = 0; i < candidates.Count; i++)
        {
            var a = candidates[i];
            if (a.InstanceId == 0u)
                continue;

            var isGimmickLayer = (a.LayerName.Contains("Gmck", StringComparison.OrdinalIgnoreCase)
                    || a.LayerName.Contains("Gimmick", StringComparison.OrdinalIgnoreCase))
                && !a.LayerName.Contains("Route00", StringComparison.OrdinalIgnoreCase);
            if (isGimmickLayer && (a.Source == "EventRange" || a.Source == "PopRange" || a.Kind is "Portal" or "Lift"))
                gmck.Add((i, a));
        }

        gmck.Sort(static (x, y) => x.Anchor.InstanceId.CompareTo(y.Anchor.InstanceId));

        for (var i = 0; i < gmck.Count; i++)
        {
            var (fromIdx, o1) = gmck[i];
            if (o1.Source != "EventRange" && o1.Kind is not ("Portal" or "Lift"))
                continue;

            for (var j = i + 1; j < gmck.Count && j <= i + 4; j++)
            {
                var (toIdx, o2) = gmck[j];
                if (o2.InstanceId - o1.InstanceId > 8u)
                    break;
                if (o2.Source == "EventRange")
                    break; // Stop on intervening trigger range so each warp stays 1-to-1.
                if (o2.Source != "PopRange")
                    continue;

                var dist = Vector3.Distance(o1.Pos, o2.Pos);
                if (dist > 15f && (!IsWalkableEdge(o1.Pos, o2.Pos) || MathF.Abs(o1.Pos.Y - o2.Pos.Y) > 12f))
                {
                    warps.Add((fromIdx, toIdx));
                    break;
                }
            }
        }

        return warps;
    }

    internal static List<(int To, float Cost)>[] BuildWalkableAdjacency(List<RawAnchor> nodes)
    {
        var n = nodes.Count;
        var adj = new List<(int To, float Cost)>[n];
        for (var i = 0; i < n; i++)
            adj[i] = [];

        // Bucket nodes in 75y XZ grid cells so neighbor discovery avoids scanning all N^2 pairs on large maps.
        const float cellSize = MaxClusterEdgeHorizY;
        var grid = new Dictionary<(int Cx, int Cz), List<int>>();
        for (var i = 0; i < n; i++)
        {
            var key = ((int)MathF.Floor(nodes[i].Pos.X / cellSize), (int)MathF.Floor(nodes[i].Pos.Z / cellSize));
            if (!grid.TryGetValue(key, out var list))
            {
                list = [];
                grid[key] = list;
            }
            list.Add(i);
        }

        for (var u = 0; u < n; u++)
        {
            var a = nodes[u].Pos;
            var cx = (int)MathF.Floor(a.X / cellSize);
            var cz = (int)MathF.Floor(a.Z / cellSize);
            for (var dx = -1; dx <= 1; dx++)
            {
                for (var dz = -1; dz <= 1; dz++)
                {
                    if (!grid.TryGetValue((cx + dx, cz + dz), out var bucket))
                        continue;
                    for (var k = 0; k < bucket.Count; k++)
                    {
                        var v = bucket[k];
                        if (v <= u) continue;
                        var b = nodes[v].Pos;
                        if (!IsWalkableEdge(a, b)) continue;
                        var hDist = MathF.Sqrt(HorizDistSq(a, b));
                        var dy = MathF.Abs(a.Y - b.Y);
                        var cost = hDist + dy * 1.5f + 2f;
                        adj[u].Add((v, cost));
                        adj[v].Add((u, cost));
                    }
                }
            }
        }

        return adj;
    }

    internal static (float[] Dist, int[] Prev) ComputeShortestPaths(
        int nodeCount,
        List<(int To, float Cost)>[] walkableAdj,
        HashSet<(int FromIdx, int ToIdx)> verifiedWarps,
        int startIdx)
    {
        var dist = new float[nodeCount];
        var prev = new int[nodeCount];
        var visited = new bool[nodeCount];
        Array.Fill(dist, float.PositiveInfinity);
        Array.Fill(prev, -1);
        dist[startIdx] = 0f;

        Dictionary<int, List<int>>? outWarps = null;
        if (verifiedWarps.Count > 0)
        {
            outWarps = new Dictionary<int, List<int>>();
            foreach (var (from, to) in verifiedWarps)
            {
                if (!outWarps.TryGetValue(from, out var list))
                {
                    list = [];
                    outWarps[from] = list;
                }
                list.Add(to);
            }
        }

        var pq = new PriorityQueue<int, float>();
        pq.Enqueue(startIdx, 0f);

        while (pq.Count > 0)
        {
            var u = pq.Dequeue();
            if (visited[u]) continue;
            visited[u] = true;

            var neighbors = walkableAdj[u];
            for (var i = 0; i < neighbors.Count; i++)
            {
                var (v, cost) = neighbors[i];
                if (visited[v]) continue;
                var nd = dist[u] + cost;
                if (nd < dist[v])
                {
                    dist[v] = nd;
                    prev[v] = u;
                    pq.Enqueue(v, nd);
                }
            }

            if (outWarps is not null && outWarps.TryGetValue(u, out var targets))
            {
                for (var t = 0; t < targets.Count; t++)
                {
                    var v = targets[t];
                    if (visited[v]) continue;
                    var nd = dist[u] + 80f;
                    if (nd < dist[v])
                    {
                        dist[v] = nd;
                        prev[v] = u;
                        pq.Enqueue(v, nd);
                    }
                }
            }
        }

        return (dist, prev);
    }

    internal static List<PathStep>? FindPathSegment(
        List<RawAnchor> nodes,
        List<(int To, float Cost)>[] walkableAdj,
        HashSet<(int FromIdx, int ToIdx)> verifiedWarps,
        int startIdx,
        int endIdx)
    {
        var (dist, prev) = ComputeShortestPaths(nodes.Count, walkableAdj, verifiedWarps, startIdx);
        if (float.IsPositiveInfinity(dist[endIdx]))
            return null;

        var path = new List<PathStep>();
        for (var cur = endIdx; cur != -1; cur = prev[cur])
            path.Add(new PathStep(cur, nodes[cur]));
        path.Reverse();
        return path;
    }

    internal static bool IsWalkableEdge(Vector3 a, Vector3 b)
    {
        var h = MathF.Sqrt(HorizDistSq(a, b));
        if (h > MaxClusterEdgeHorizY) return false;
        var dy = MathF.Abs(a.Y - b.Y);
        if (dy > 15f) return false;
        return dy <= SameFloorDeltaY || dy <= h;
    }

    internal static List<BossCluster> DetectBossArenas(
        List<RawAnchor> bossMarkers,
        List<RawAnchor> bossGates,
        List<RawAnchor> pops,
        ArenaDto? defaultArena)
    {
        var clusters = new List<BossCluster>();
        var usedGates = new HashSet<int>();

        // Group boss seal gates (2007457 / 2002872) that sit within 58y horizontally on the same floor (|dY|<=8y).
        for (var i = 0; i < bossGates.Count; i++)
        {
            if (usedGates.Contains(i)) continue;
            var group = new List<RawAnchor> { bossGates[i] };
            usedGates.Add(i);

            for (var j = i + 1; j < bossGates.Count; j++)
            {
                if (usedGates.Contains(j)) continue;
                var p = bossGates[j].Pos;
                if (group.Any(g => MathF.Abs(g.Pos.Y - p.Y) <= 8f && MathF.Sqrt(HorizDistSq(g.Pos, p)) <= 58f))
                {
                    group.Add(bossGates[j]);
                    usedGates.Add(j);
                }
            }

            if (group.Count == 1)
            {
                var only = group[0];
                if (!bossMarkers.Any(m => MathF.Abs(m.Pos.Y - only.Pos.Y) <= 8f && HorizDistSq(m.Pos, only.Pos) <= 35f * 35f))
                    continue;
            }

            var avg = group.Aggregate(Vector3.Zero, static (acc, a) => acc + a.Pos) / group.Count;
            var maxR = group.Max(g => MathF.Sqrt(HorizDistSq(g.Pos, avg)));
            var radius = Math.Clamp(maxR, 12f, 30f);

            var nearbyPop = pops.Where(p => MathF.Abs(p.Pos.Y - avg.Y) <= 8f && MathF.Sqrt(HorizDistSq(p.Pos, avg)) <= radius + 5f)
                .OrderBy(p => HorizDistSq(p.Pos, avg))
                .FirstOrDefault();
            var center = nearbyPop is not null ? new Vector3(avg.X, nearbyPop.Pos.Y, avg.Z) : avg;
            var layerName = group.Select(g => g.LayerName).FirstOrDefault(l => ParseBossOrder(l) > 0) ?? group[0].LayerName;
            var bossOrder = ParseBossOrder(layerName);

            clusters.Add(new BossCluster(center, new FlowArenaBoundsDto
            {
                Shape = "Circle",
                Center = ToVec(center),
                Radius = MathF.Round(radius, 1)
            }, layerName, bossOrder));
        }

        // Supplement any boss boundary markers (2002735) not already covered by a gate cluster.
        foreach (var m in bossMarkers)
        {
            if (clusters.Any(c => HorizDistSq(c.Center, m.Pos) < 35f * 35f && MathF.Abs(c.Center.Y - m.Pos.Y) < 8f))
                continue;
            clusters.Add(new BossCluster(m.Pos, new FlowArenaBoundsDto
            {
                Shape = "Circle",
                Center = ToVec(m.Pos),
                Radius = 20f
            }, m.LayerName, ParseBossOrder(m.LayerName)));
        }

        // If we have a verified defaultArena from metadata, apply it only to an unambiguous matching cluster.
        if (defaultArena is not null && clusters.Count > 0)
        {
            var daVec = new Vector3(defaultArena.CenterX, 0f, defaultArena.CenterZ);
            var idx = -1;
            var best = 35f * 35f;
            var matchCount = 0;
            for (var i = 0; i < clusters.Count; i++)
            {
                var d = HorizDistSq(clusters[i].Center, daVec);
                if (d < 35f * 35f)
                {
                    matchCount++;
                    if (d < best) { best = d; idx = i; }
                }
            }
            if (matchCount == 1 && idx >= 0)
                clusters[idx] = clusters[idx] with { Bounds = ToFlowArena(defaultArena, clusters[idx].Center.Y) };
            else if (matchCount > 1)
                Console.Error.WriteLine($"  WARN defaultArena ({defaultArena.CenterX:F1}, {defaultArena.CenterZ:F1}) matches {matchCount} clusters on XZ; skipping ambiguous override.");
        }

        return clusters;
    }

    private static int ParseBossOrder(string? layerName)
    {
        if (string.IsNullOrEmpty(layerName))
            return 0;
        var m = BossLayerRegex().Match(layerName);
        return m.Success && int.TryParse(m.Groups[1].Value, out var order) ? order : 0;
    }

    [GeneratedRegex(@"Boss0?([1-9])", RegexOptions.IgnoreCase)]
    private static partial Regex BossLayerRegex();

    private static readonly string[] LiftTokens = ["\u5347\u964d", "\u7535\u68af", "Lift", "Elevator"];
    private static readonly string[] PortalTokens = ["\u4f20\u9001", "\u9b54\u6cd5\u9635", "\u9b54\u529b\u5954\u6d41", "Portal", "Teleporter", "Aetherial Flow"];
    private static readonly string[] DoorTokens = ["\u95e8", "\u95f8", "Door", "Gate"];
    private static readonly string[] LeverTokens = ["\u5f00\u5173", "\u62c9\u6746", "Lever", "Switch"];

    private static string ClassifyEventObject(uint baseId, string name)
    {
        if (baseId == ShortcutEObjId) return "Shortcut";
        if (ContainsAny(name, LiftTokens)) return "Lift";
        if (ContainsAny(name, PortalTokens)) return "Portal";
        if (ContainsAny(name, DoorTokens)) return "Door";
        if (ContainsAny(name, LeverTokens)) return "Lever";
        return "Generic";
    }

    internal static bool ContainsAny(string text, string[] tokens)
    {
        if (string.IsNullOrEmpty(text)) return false;
        for (var i = 0; i < tokens.Length; i++)
        {
            if (text.Contains(tokens[i], StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    internal static List<(string LayerName, LayerCommon.InstanceObject Obj)> LoadLgbObjects(GameData gameData, string path)
    {
        if (!gameData.FileExists(path)) return [];
        var lgb = gameData.GetFile<LgbFile>(path);
        if (lgb is null) return [];
        return lgb.Layers.SelectMany(l => l.InstanceObjects.Select(o => (l.Name ?? string.Empty, o))).ToList();
    }

    internal static GameData OpenGameData(string gameDir, Language defaultLanguage = Language.ChineseSimplified)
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
            DefaultExcelLanguage = defaultLanguage
        });
    }

    internal static List<DawnEntry> LoadDawnEntries(GameData gameData)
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
                // Verified in Lumina.Excel 7.0.0.0: Unknown13 is the Boolean distinguishing Trust from Duty Support.
                SupportsTrust: row.Unknown13,
                BgPath: bg,
                ZhName: cfc.Name.ToString()));
        }

        return list.OrderBy(e => e.TerritoryId).ToList();
    }

    internal static string? ResolveContainedPath(string rootDir, string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath))
            return null;
        if (relativePath.Length >= 2 && relativePath[1] == ':' && char.IsAsciiLetter(relativePath[0]))
            return null;

        var normalized = relativePath.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
        var fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootDir));
        var combined = Path.GetFullPath(Path.Combine(fullRoot, normalized));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return combined.StartsWith(fullRoot + Path.DirectorySeparatorChar, comparison) ? combined : null;
    }

    internal static string ResolvePackRoot(string dataDir)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataDir));
        if (File.Exists(Path.Combine(full, "global", "duties", "manifest.json"))
            || File.Exists(Path.Combine(full, "global", "duties", "metadata.json")))
            return full;
        if (string.Equals(Path.GetFileName(full), "duties", StringComparison.OrdinalIgnoreCase)
            && Directory.GetParent(full) is { } parent
            && (File.Exists(Path.Combine(parent.FullName, "global", "duties", "manifest.json"))
                || File.Exists(Path.Combine(parent.FullName, "global", "duties", "metadata.json"))))
            return parent.FullName;
        return full;
    }

    internal static Dictionary<uint, DutyMetaRich> LoadDutyMetadata(string dataDir)
    {
        var map = new Dictionary<uint, DutyMetaRich>();
        var packRoot = ResolvePackRoot(dataDir);
        var dutiesPath = Path.Combine(packRoot, "global", "duties", "metadata.json");
        if (!File.Exists(dutiesPath)) return map;

        using var doc = JsonDocument.Parse(File.ReadAllText(dutiesPath));
        if (!doc.RootElement.TryGetProperty("duties", out var duties) || duties.ValueKind != JsonValueKind.Array)
            return map;

        foreach (var d in duties.EnumerateArray())
        {
            if (!d.TryGetProperty("territoryId", out var tp) || !tp.TryGetUInt32(out var tid)) continue;
            var cfc = d.TryGetProperty("contentFinderConditionId", out var cp) && cp.TryGetUInt32(out var cfcVal) ? cfcVal : 0u;
            var key = d.TryGetProperty("dutyKey", out var kp) && kp.ValueKind == JsonValueKind.String ? kp.GetString() ?? "" : "";
            var ct = d.TryGetProperty("contentType", out var ctp) && ctp.ValueKind == JsonValueKind.String ? ctp.GetString() ?? "Dungeon" : "Dungeon";
            var partySize = d.TryGetProperty("partySize", out var psp) && psp.TryGetInt32(out var psVal) ? psVal : 4;
            var arena = TryReadArenaDto(d, "defaultArena");
            map[tid] = new DutyMetaRich(key, tid, cfc, ct, partySize, arena);
        }

        return map;
    }

    internal static List<MechStageInfo> LoadBossStagesFromFlow(string dataDir, uint territoryId)
    {
        if (territoryId == 0u) return [];
        var packRoot = ResolvePackRoot(dataDir);
        var metaByTerr = LoadDutyMetadata(packRoot);
        if (!metaByTerr.TryGetValue(territoryId, out var meta) || string.IsNullOrWhiteSpace(meta.DutyKey))
            return [];
        var flowPath = Path.Combine(packRoot, "duties", meta.DutyKey, "flow.json");
        if (!File.Exists(flowPath)) return [];
        using var doc = JsonDocument.Parse(File.ReadAllText(flowPath));
        if (!doc.RootElement.TryGetProperty("nodes", out var nodes) || nodes.ValueKind != JsonValueKind.Array)
            return [];

        var list = new List<MechStageInfo>();
        foreach (var n in nodes.EnumerateArray())
        {
            if (!n.TryGetProperty("kind", out var kp) || !string.Equals(kp.GetString(), "BossArena", StringComparison.OrdinalIgnoreCase))
                continue;
            var id = n.TryGetProperty("bossKey", out var bk) && bk.ValueKind == JsonValueKind.String ? bk.GetString() ?? "" : "";
            if (string.IsNullOrWhiteSpace(id) || TrashStageRegex().IsMatch(id)) continue;

            ArenaDto? arena = null;
            if (n.TryGetProperty("arenaBounds", out var ap) && ap.ValueKind == JsonValueKind.Object)
            {
                var cx = 0f;
                var cz = 0f;
                if (ap.TryGetProperty("center", out var cp) && cp.ValueKind == JsonValueKind.Object)
                {
                    cx = cp.TryGetProperty("x", out var xp) && xp.TryGetSingle(out var xv) ? xv : 0f;
                    cz = cp.TryGetProperty("z", out var zp) && zp.TryGetSingle(out var zv) ? zv : 0f;
                }
                var shapeName = ap.TryGetProperty("shape", out var sp) && sp.ValueKind == JsonValueKind.String ? sp.GetString() : "Circle";
                var shape = string.Equals(shapeName, "Rect", StringComparison.OrdinalIgnoreCase) ? 2 : 1;
                var hw = ap.TryGetProperty("halfWidthOrRadius", out var hwp) && hwp.TryGetSingle(out var hwv) ? hwv : 20f;
                var hl = ap.TryGetProperty("halfLength", out var hlp) && hlp.TryGetSingle(out var hlv) ? hlv : 0f;
                var rr = ap.TryGetProperty("rotationRad", out var rrp) && rrp.TryGetSingle(out var rrv) ? rrv : 0f;
                arena = new ArenaDto(shape, cx, cz, hw, hl, rr);
            }
            list.Add(new MechStageInfo(id, arena));
        }
        return list;
    }

    private static ArenaDto? TryReadArenaDto(JsonElement parent, string propName)
    {
        if (!parent.TryGetProperty(propName, out var ap) || ap.ValueKind != JsonValueKind.Object)
            return null;
        if (!ap.TryGetProperty("shape", out var sp) || !sp.TryGetInt32(out var shape)) return null;
        if (!ap.TryGetProperty("centerX", out var cx) || !cx.TryGetSingle(out var centerX)) return null;
        if (!ap.TryGetProperty("centerZ", out var cz) || !cz.TryGetSingle(out var centerZ)) return null;
        if (!ap.TryGetProperty("halfWidthOrRadius", out var hw) || !hw.TryGetSingle(out var halfW)) return null;
        var halfL = ap.TryGetProperty("halfLength", out var hl) && hl.TryGetSingle(out var hlv) ? hlv : 0f;
        var rot = ap.TryGetProperty("rotationRad", out var rr) && rr.TryGetSingle(out var rrv) ? rrv : 0f;
        return new ArenaDto(shape, centerX, centerZ, halfW, halfL, rot);
    }

    [GeneratedRegex(@"^d\d{2}0", RegexOptions.IgnoreCase)]
    private static partial Regex TrashStageRegex();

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

    private static string BuildAsciiDisplayName(DawnEntry e) =>
        $"{(e.IsTrial ? "Trial" : "Dungeon")} {e.TerritoryId} (CFC {e.ContentFinderConditionId})";

    private static void SortJsonArrayByTerritory(JsonArray arr, bool keepUltimatesFirst, bool isManifest)
    {
        var items = arr.Select(n => n!.DeepClone().AsObject()).ToList();
        var ultimates = keepUltimatesFirst
            ? items.Where(o => isManifest
                ? (o["hasCustomScript"] is JsonValue hs && hs.TryGetValue<bool>(out var hsv) && hsv)
                : (o["contentType"] is JsonValue ct && ct.TryGetValue<string>(out var ctv) && string.Equals(ctv, "Ultimate", StringComparison.OrdinalIgnoreCase)))
                .OrderBy(o => o["territoryId"]!.GetValue<uint>())
                .ToList()
            : [];
        var ultKeys = new HashSet<string>(
            ultimates.Select(o => o["dutyKey"]?.GetValue<string>() ?? string.Empty),
            StringComparer.OrdinalIgnoreCase);
        var rest = items.Where(o => !ultKeys.Contains(o["dutyKey"]?.GetValue<string>() ?? string.Empty))
            .OrderBy(o => o["territoryId"]!.GetValue<uint>())
            .ToList();

        arr.Clear();
        foreach (var u in ultimates) arr.Add(u);
        foreach (var r in rest) arr.Add(r);
    }

    internal static FlowArenaBoundsDto ToFlowArena(ArenaDto a, float y) => a.Shape switch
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

    internal static Vector3 ToSys(global::Lumina.Data.Parsing.Common.Vector3 v) => new(v.X, v.Y, v.Z);
    internal static Vec3Dto ToVec(Vector3 v) => new(v.X, v.Y, v.Z);
    internal static bool IsFinite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
    internal static float HorizDistSq(Vector3 a, Vector3 b) => (a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z);

    internal static string SanitizeId(string raw)
    {
        var s = NonIdChars().Replace(raw.ToLowerInvariant(), "_").Trim('_');
        return string.IsNullOrEmpty(s) ? "node" : s;
    }

    [GeneratedRegex("[^a-z0-9_]+")]
    private static partial Regex NonIdChars();

    internal static string RequireOption(Dictionary<string, string> opts, string key)
    {
        if (!opts.TryGetValue(key, out var val) || string.IsNullOrWhiteSpace(val))
            throw new ArgumentException($"Missing required option --{key}");
        return val;
    }

    private static Dictionary<string, string> ParseStrictOptions(string[] args, string[] valueOptions, string[] flagOptions)
    {
        var allowedValues = new HashSet<string>(valueOptions, StringComparer.OrdinalIgnoreCase);
        var allowedFlags = new HashSet<string>(flagOptions, StringComparer.OrdinalIgnoreCase);
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        for (var i = 1; i < args.Length; i++)
        {
            var token = args[i];
            if (!token.StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException($"Unexpected positional argument: '{token}'.");

            var key = token[2..];
            if (string.IsNullOrEmpty(key))
                throw new ArgumentException("Empty option name '--'.");

            if (allowedFlags.Contains(key))
            {
                if (!map.TryAdd(key, "true"))
                    throw new ArgumentException($"Duplicate option: '--{key}'.");
                continue;
            }

            if (!allowedValues.Contains(key))
                throw new ArgumentException($"Unknown option: '--{key}'.");

            if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException($"Missing value for option '--{key}'.");

            if (!map.TryAdd(key, args[++i]))
                throw new ArgumentException($"Duplicate option: '--{key}'.");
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
        Console.WriteLine("  sync-metadata --game <ffxiv-game-dir> --data <data/packs/_official>");
        Console.WriteLine("  sync-cfc --game <ffxiv-game-dir> --data <data/packs/_official> --inventory <json> [--tiers <normal_pve,high_end,other|all>] [--exclude-cfcs <id1,id2>] [--extra-special-cfcs <id:key,...>]");
        Console.WriteLine("  sync-localized-names --data <data/packs/_official> [--game-cn <cn-dir>] [--game-global <global-dir>] [--csv-dir <csv-dir>] [--allow-mismatch]");
        Console.WriteLine("  extract-flows --game <ffxiv-game-dir> --data <data/packs/_official> [--skip-territories 1040] [--report <json>]");
        Console.WriteLine("  extract-terrain --game <ffxiv-game-dir> --territory <territoryId> [--out <path.json>] [--data <data/packs/_official>]");
        Console.WriteLine("  extract-deathwall-prior --game <ffxiv-game-dir> --territory <id[,id...]> [--out <path.json>] [--data <data/packs/_official>] [--max-sgb-depth <0..8>]");
        Console.WriteLine("  import-trust --game <ffxiv-game-dir> --data <data/packs/_official> --trust-dir <dir> --audit <json> [--report <json>]");
        Console.WriteLine("  import-autoduty --game <ffxiv-game-dir> --data <data/packs/_official> --autoduty-dir <dir> [--territories 838,898,...] [--report <json>]");
        Console.WriteLine("  audit-flows --game <ffxiv-game-dir> --data <data/packs/_official> [--out <report-path>] [--duty <key[,id...]>] [--dry-run] [--fix] [--apply-tier <HighConfidenceVertical|HighConfidenceSmallHorizontal>]");
        Console.WriteLine("  audit-arenas --game <ffxiv-game-dir> --catalog <arena-catalog.json> [--duty <key[,key...]>] [--out <report.json>]");
        Console.WriteLine("  dump-mapeffects --game <ffxiv-game-dir> (--territory <id[,id...]> | --all-managed) [--collision-only] [--out <report.json>]");
        Console.WriteLine("  audit-mapeffects --game <ffxiv-game-dir> --catalog <arena-catalog.json> [--duty <key[,key...]>] [--out <report.json>] [--coverage-out <fixture.json>]");
        Console.WriteLine("  check-mapeffects --catalog <arena-catalog.json> --fixture <fixture.json> [--out <report.json>]");
        Console.WriteLine("  dump-actions [--game-dir <ffxiv-game-dir>] [--ids <1,2>] [--ids-file <path>] [--name-contains <a,b>] [--name-exact <a,b>] [--id-min <n>] [--id-max <n>] [--limit <n>] [--out <path.json>]");
        Console.WriteLine("  dump-statuses [--game-dir <ffxiv-game-dir>] [--ids <1,2>] [--ids-file <path>] [--name-contains <a,b>] [--name-exact <a,b>] [--id-min <n>] [--id-max <n>] [--limit <n>] [--out <path.json>]");
    }

    private static int RunAuditFlows(string[] args)
    {
        var opts = ParseStrictOptions(
            args,
            ["game", "data", "out", "duty", "apply-tier"],
            ["dry-run", "fix"]);
        var flags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (opts.ContainsKey("dry-run")) flags.Add("dry-run");
        if (opts.ContainsKey("fix")) flags.Add("fix");
        return FlowGroundingAuditor.Run(opts, flags);
    }

    private static int RunDumpMapEffects(string[] args)
    {
        var opts = ParseStrictOptions(
            args,
            ["game", "territory", "out"],
            ["all-managed", "collision-only"]);
        var flags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (opts.ContainsKey("all-managed")) flags.Add("all-managed");
        if (opts.ContainsKey("collision-only")) flags.Add("collision-only");
        return MapEffectExtractor.RunDump(opts, flags);
    }

    private sealed record CfcNameRow(string Name, uint TerritoryId);
    private sealed record InventoryDutyTarget(uint CfcId, string Category, string BmrFolder, string SampleClassName);

    internal sealed record DawnEntry(uint RowId, uint TerritoryId, uint ContentFinderConditionId, int MinLevel, int PartySize, bool IsTrial, bool SupportsTrust, string BgPath, string ZhName);
    internal sealed record ArenaDto(int Shape, float CenterX, float CenterZ, float HalfWidthOrRadius, float HalfLength, float RotationRad);
    internal sealed record DutyMetaRich(string DutyKey, uint TerritoryId, uint ContentFinderConditionId, string ContentType, int PartySize, ArenaDto? DefaultArena);
    internal sealed record MechStageInfo(string StageId, ArenaDto? Arena);
    internal sealed record RawAnchor(string Source, uint InstanceId, uint BaseId, Vector3 Pos, string EObjName, string Kind, string LayerName);
    internal sealed record PathStep(int CandidateIdx, RawAnchor Anchor);
    internal sealed record BossCluster(Vector3 Center, FlowArenaBoundsDto Bounds, string LayerName, int LayerBossOrder);
    private sealed record ExtractionResult(FlowDocumentDto? Document, string RejectReason, string Stats);
    private sealed record ExtractedFlowEntry(uint TerritoryId, uint ContentFinderConditionId, string DutyKey, string ZhName, bool IsTrial, bool SupportsTrust, int NodeCount, int BossCount, int WarpCount, int WarningCount, string[] Warnings, string File);
    private sealed record SkippedFlowEntry(uint TerritoryId, uint ContentFinderConditionId, string Reason);
    private sealed record NeedsCaptureEntry(uint TerritoryId, uint ContentFinderConditionId, string? DutyKey, string ZhName, bool IsTrial, bool SupportsTrust, string Reason, int ErrorCount, string? Stats);
}
