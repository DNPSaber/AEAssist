using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using AEAssist4.Mechanics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AEAssist4.DutyDataGen.Bmr;

/// <summary>
/// CLI 子命令 <c>export-bmr-extras</c>：一次性导出 BMR 剩余资产：
/// <list type="bullet">
/// <item><c>global/deepdungeon/</c>: <c>trash-casts.json</c>、<c>traps.json</c>、<c>floors.json</c></item>
/// <item><c>global/quest-battles/</c>: <c>quest-flows.json</c>、<c>roleplay-ids.json</c></item>
/// <item><c>global/duties/metadata.json</c>: 富化 BMR <c>BossModuleInfo</c> 元数据字段并修正分类误标</item>
/// </list>
/// 绝不复制 <c>ObstacleMaps/*.bmp</c>。
/// </summary>
internal static class BmrExtrasExporter
{
    private static readonly CSharpParseOptions ParseOptions =
        CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest);

    private static readonly JsonSerializerOptions JsonWriteOptions = new()
    {
        WriteIndented = true
    };

    private static readonly HashSet<string> ExcludedDutyBaseFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        "QuestBattle.cs",
        "QuestBattleWithOpeningTarget.cs",
        "UnmanagedRotation.cs"
    };

    internal static void PrintUsage()
    {
        Console.WriteLine("  export-bmr-extras --bmr-dir <path-to-BossmodReborn> --data <data/packs/_official>");
    }

    internal static int Run(string[] args)
    {
        var opts = Program.ParseStrictOptions(args, ["bmr-dir", "data"], []);
        var bmrDir = opts.GetValueOrDefault("bmr-dir");
        var dataDir = opts.GetValueOrDefault("data");

        if (string.IsNullOrWhiteSpace(bmrDir) || string.IsNullOrWhiteSpace(dataDir))
        {
            Console.Error.WriteLine("[export-bmr-extras] Missing required options --bmr-dir and --data.");
            PrintUsage();
            return 1;
        }

        var summary = ExportExtras(bmrDir, dataDir);
        Console.WriteLine($"[export-bmr-extras] deepdungeon(trash={summary.TrashCasts}, traps={summary.TrapCoords}, floors={summary.FloorSets}), quests(flows={summary.QuestFlows}, roleplayAids={summary.RoleplayAids}, roleplaySids={summary.RoleplaySids}), scaffolds(strategies={summary.StrategiesCreated}, waymarks={summary.WaymarksCreated}), metadataEnriched={summary.DutiesEnriched}.");
        return 0;
    }

    internal sealed record ExtrasExportSummary(
        int TrashCasts,
        int TrapCoords,
        int FloorSets,
        int QuestFlows,
        int RoleplayAids,
        int RoleplaySids,
        int StrategiesCreated,
        int WaymarksCreated,
        int DutiesEnriched);

    internal static ExtrasExportSummary ExportExtras(string bmrDir, string dataDir)
    {
        var fullBmr = Path.GetFullPath(bmrDir);
        var bossModRoot = Directory.Exists(Path.Combine(fullBmr, "BossMod"))
            ? Path.Combine(fullBmr, "BossMod")
            : fullBmr;
        var modulesRoot = Path.Combine(bossModRoot, "Modules");
        var fullData = DutyDataValidator.ResolvePackRoot(dataDir);

        var (trashCasts, trapCoords, floorSets) = ExportDeepDungeon(bossModRoot, modulesRoot, Path.Combine(fullData, "global", "deepdungeon"));
        var (questFlows, roleplayAids, roleplaySids) = ExportQuestBattles(bossModRoot, Path.Combine(fullData, "global", "quest-battles"));
        var (stratCreated, wmCreated) = (0, 0);
        var dutiesEnriched = EnrichDutiesMetadata(modulesRoot, Path.Combine(fullData, "global", "duties", "metadata.json"));

        return new ExtrasExportSummary(trashCasts, trapCoords, floorSets, questFlows, roleplayAids, roleplaySids, stratCreated, wmCreated, dutiesEnriched);
    }

    private static (int TrashCasts, int TrapCoords, int FloorSets) ExportDeepDungeon(string bossModRoot, string modulesRoot, string outDir)
    {
        Directory.CreateDirectory(outDir);
        var globalDdDir = Path.Combine(modulesRoot, "Global", "DeepDungeon");

        // 1. trash-casts.json from Modules/Global/DeepDungeon/* + 4 *FloorModule.cs
        var castEntries = new JsonArray();
        var floorFiles = Directory.Exists(modulesRoot)
            ? Directory.GetFiles(modulesRoot, "*FloorModule.cs", SearchOption.AllDirectories)
            : [];
        var ddFiles = new List<string>(floorFiles);
        if (Directory.Exists(globalDdDir))
        {
            foreach (var f in Directory.GetFiles(globalDdDir, "*.cs", SearchOption.TopDirectoryOnly))
            {
                var name = Path.GetFileName(f);
                if (name is not ("TrapData.cs" or "LoadedFloors.cs" or "BadTraps.cs"))
                    ddFiles.Add(f);
            }
        }

        var seenCasts = new HashSet<uint>();
        foreach (var file in ddFiles.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            var root = CSharpSyntaxTree.ParseText(File.ReadAllText(file), ParseOptions, file).GetCompilationUnitRoot();
            var sourceName = Path.GetFileName(file);
            var aidNamesById = new Dictionary<uint, string>();
            var aidIdsByName = new Dictionary<string, uint>(StringComparer.Ordinal);
            foreach (var en in root.DescendantNodes().OfType<EnumDeclarationSyntax>())
            {
                if (en.Identifier.ValueText != "AID")
                    continue;
                uint nextVal = 0u;
                foreach (var member in en.Members)
                {
                    if (member.EqualsValue is not null && TryParseLiteralUInt(member.EqualsValue.Value, out var explicitVal))
                        nextVal = explicitVal;
                    var val = nextVal;
                    unchecked { nextVal++; }
                    if (val == 0u)
                        continue;
                    aidIdsByName.TryAdd(member.Identifier.ValueText, val);
                    if (seenCasts.Add(val))
                        aidNamesById[val] = member.Identifier.ValueText;
                }
            }

            var behaviorsById = ExtractDeepDungeonBehaviorHints(root, aidIdsByName);
            foreach (var (val, name) in aidNamesById)
            {
                var entry = new JsonObject
                {
                    ["actionId"] = val,
                    ["name"] = name,
                    ["source"] = sourceName
                };
                if (behaviorsById.TryGetValue(val, out var behavior))
                {
                    if (behavior.IsGaze)
                        entry["isGaze"] = true;
                    if (behavior.RequiresInterrupt)
                        entry["requiresInterrupt"] = true;
                    if (behavior.RequiresStun)
                        entry["requiresStun"] = true;
                    if (behavior.IsDonut && behavior.OuterRadiusYalms > behavior.InnerRadiusYalms)
                    {
                        entry["isDonut"] = true;
                        entry["innerRadiusYalms"] = MathF.Round(behavior.InnerRadiusYalms, 2);
                        entry["outerRadiusYalms"] = MathF.Round(behavior.OuterRadiusYalms, 2);
                    }
                    if (behavior.RequiresLineOfSight)
                        entry["requiresLineOfSight"] = true;
                    if (behavior.IsKnockback && behavior.KnockbackDistanceYalms > 0f)
                    {
                        entry["isKnockback"] = true;
                        entry["knockbackDistanceYalms"] = MathF.Round(behavior.KnockbackDistanceYalms, 2);
                    }
                }
                castEntries.Add(entry);
            }
        }
        Program.WriteTextAtomic(
            Path.Combine(outDir, "trash-casts.json"),
            new JsonObject { ["schemaVersion"] = 1, ["casts"] = castEntries }.ToJsonString(JsonWriteOptions));

        // 2. traps.json from TrapData.cs + BadTraps.cs + AutoClear.cs (revealed traps / bronze chests OIDs)
        var trapByTerritory = new JsonObject();
        var totalTraps = 0;
        var trapDataFile = Path.Combine(globalDdDir, "TrapData.cs");
        if (File.Exists(trapDataFile))
        {
            var root = CSharpSyntaxTree.ParseText(File.ReadAllText(trapDataFile), ParseOptions, trapDataFile).GetCompilationUnitRoot();
            foreach (var init in root.DescendantNodes().OfType<InitializerExpressionSyntax>())
            {
                if (!init.IsKind(SyntaxKind.ComplexElementInitializerExpression) || init.Expressions.Count < 2)
                    continue;
                if (!TryParseLiteralUInt(init.Expressions[0], out var terrId) || terrId == 0u)
                    continue;
                var coords = new JsonArray();
                foreach (var obj in init.Expressions[1].DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>())
                {
                    if (obj.ArgumentList is not { Arguments.Count: >= 2 } al)
                        continue;
                    if (TryParseLiteralFloat(al.Arguments[0].Expression, out var x)
                        && TryParseLiteralFloat(al.Arguments[1].Expression, out var z))
                    {
                        coords.Add(new JsonArray(MathF.Round(x, 3), MathF.Round(z, 3)));
                        totalTraps++;
                    }
                }
                trapByTerritory[terrId.ToString(CultureInfo.InvariantCulture)] = coords;
            }
        }

        var badTraps = new JsonArray();
        var badTrapsFile = Path.Combine(globalDdDir, "BadTraps.cs");
        if (File.Exists(badTrapsFile))
        {
            var root = CSharpSyntaxTree.ParseText(File.ReadAllText(badTrapsFile), ParseOptions, badTrapsFile).GetCompilationUnitRoot();
            foreach (var obj in root.DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>())
            {
                if (obj.ArgumentList is not { Arguments.Count: >= 2 } al)
                    continue;
                if (TryParseLiteralFloat(al.Arguments[0].Expression, out var x)
                    && TryParseLiteralFloat(al.Arguments[1].Expression, out var z))
                {
                    badTraps.Add(new JsonArray(MathF.Round(x, 3), MathF.Round(z, 3)));
                }
            }
        }

        var revealedTrapOids = new JsonArray();
        var bronzeChestOids = new JsonArray();
        var autoClearFile = Path.Combine(globalDdDir, "AutoClear.cs");
        if (File.Exists(autoClearFile))
        {
            var text = File.ReadAllText(autoClearFile);
            var root = CSharpSyntaxTree.ParseText(text, ParseOptions, autoClearFile).GetCompilationUnitRoot();
            foreach (var f in root.DescendantNodes().OfType<FieldDeclarationSyntax>())
            {
                foreach (var v in f.Declaration.Variables)
                {
                    var fn = v.Identifier.ValueText;
                    if (fn.Contains("Trap", StringComparison.OrdinalIgnoreCase) && v.Initializer is not null)
                    {
                        foreach (var lit in v.Initializer.Value.DescendantNodesAndSelf().OfType<LiteralExpressionSyntax>())
                        {
                            if (lit.IsKind(SyntaxKind.NumericLiteralExpression) && TryParseLiteralUInt(lit, out var oid) && oid > 0x1000u)
                                revealedTrapOids.Add(oid);
                        }
                    }
                    else if (fn.Contains("Bronze", StringComparison.OrdinalIgnoreCase) && v.Initializer is not null)
                    {
                        foreach (var lit in v.Initializer.Value.DescendantNodesAndSelf().OfType<LiteralExpressionSyntax>())
                        {
                            if (lit.IsKind(SyntaxKind.NumericLiteralExpression) && TryParseLiteralUInt(lit, out var oid) && oid > 0x1000u)
                                bronzeChestOids.Add(oid);
                        }
                    }
                }
            }
        }

        Program.WriteTextAtomic(
            Path.Combine(outDir, "traps.json"),
            new JsonObject
            {
                ["schemaVersion"] = 1,
                ["revealedTrapOids"] = revealedTrapOids,
                ["bronzeChestOids"] = bronzeChestOids,
                ["badTraps"] = badTraps,
                ["trapsByTerritory"] = trapByTerritory
            }.ToJsonString(JsonWriteOptions));

        // 3. floors.json from LoadedFloors.cs
        var floorsObj = new JsonObject();
        var floorSetCount = 0;
        var loadedFloorsFile = Path.Combine(globalDdDir, "LoadedFloors.cs");
        if (File.Exists(loadedFloorsFile))
        {
            var root = CSharpSyntaxTree.ParseText(File.ReadAllText(loadedFloorsFile), ParseOptions, loadedFloorsFile).GetCompilationUnitRoot();
            foreach (var assign in root.DescendantNodes().OfType<AssignmentExpressionSyntax>())
            {
                if (assign.Left is not ImplicitElementAccessSyntax iea || iea.ArgumentList.Arguments.Count != 1)
                    continue;
                if (iea.ArgumentList.Arguments[0].Expression is not LiteralExpressionSyntax keyLit || !keyLit.IsKind(SyntaxKind.StringLiteralExpression))
                    continue;
                var floorKey = keyLit.Token.ValueText;
                var walls = new JsonArray();
                foreach (var obj in assign.Right.DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>())
                {
                    if (obj.ArgumentList is not { Arguments.Count: 2 } al)
                        continue;
                    if (al.Arguments[0].Expression is BaseObjectCreationExpressionSyntax posObj
                        && posObj.ArgumentList is { Arguments.Count: 2 } posAl
                        && TryParseLiteralFloat(posAl.Arguments[0].Expression, out var wx)
                        && TryParseLiteralFloat(posAl.Arguments[1].Expression, out var wz)
                        && TryParseLiteralFloat(al.Arguments[1].Expression, out var wr))
                    {
                        walls.Add(new JsonObject
                        {
                            ["x"] = MathF.Round(wx, 3),
                            ["z"] = MathF.Round(wz, 3),
                            ["r"] = MathF.Round(wr, 3)
                        });
                    }
                }
                floorsObj[floorKey] = walls;
                floorSetCount++;
            }
        }

        Program.WriteTextAtomic(
            Path.Combine(outDir, "floors.json"),
            new JsonObject
            {
                ["schemaVersion"] = 1,
                ["floorSetCount"] = floorSetCount,
                ["floors"] = floorsObj
            }.ToJsonString(JsonWriteOptions));

        return (castEntries.Count, totalTraps, floorSetCount);
    }

    private static (int QuestFlows, int RoleplayAids, int RoleplaySids) ExportQuestBattles(string bossModRoot, string outDir)
    {
        Directory.CreateDirectory(outDir);

        // 1. quest-flows.json from Automation/Duty/**
        var dutyAutoDir = Path.Combine(bossModRoot, "Automation", "Duty");
        var flows = new JsonArray();
        if (Directory.Exists(dutyAutoDir))
        {
            var files = Directory.GetFiles(dutyAutoDir, "*.cs", SearchOption.AllDirectories)
                .Where(f => !ExcludedDutyBaseFiles.Contains(Path.GetFileName(f)))
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase);

            foreach (var file in files)
            {
                var rel = Path.GetRelativePath(dutyAutoDir, file).Replace('\\', '/');
                var text = File.ReadAllText(file);
                var root = CSharpSyntaxTree.ParseText(text, ParseOptions, file).GetCompilationUnitRoot();
                var cls = root.DescendantNodes().OfType<ClassDeclarationSyntax>().FirstOrDefault();
                if (cls is null)
                    continue;

                var objHints = new JsonArray();
                var interactables = new JsonArray();
                foreach (var lit in root.DescendantNodes().OfType<LiteralExpressionSyntax>())
                {
                    if (!lit.IsKind(SyntaxKind.NumericLiteralExpression))
                        continue;
                    if (TryParseLiteralUInt(lit, out var num) && num >= 2000000u && num <= 2999999u)
                        interactables.Add(num);
                }

                foreach (var m in cls.Members.OfType<MethodDeclarationSyntax>())
                {
                    if (m.Identifier.ValueText is "AddQuestObjectives" or "CalculateRotation" or "Execute" or "Configure")
                        objHints.Add(m.Identifier.ValueText);
                }

                flows.Add(new JsonObject
                {
                    ["className"] = cls.Identifier.ValueText,
                    ["sourcePath"] = rel,
                    ["baseType"] = cls.BaseList?.Types.FirstOrDefault()?.Type.ToString() ?? string.Empty,
                    ["methods"] = objHints,
                    ["interactableIds"] = interactables
                });
            }
        }

        Program.WriteTextAtomic(
            Path.Combine(outDir, "quest-flows.json"),
            new JsonObject
            {
                ["schemaVersion"] = 1,
                ["count"] = flows.Count,
                ["flows"] = flows
            }.ToJsonString(JsonWriteOptions));

        // 2. roleplay-ids.json from Automation/Actions/Definitions/Roleplay.cs
        var aids = new JsonArray();
        var sids = new JsonArray();
        var roleplayFile = Path.Combine(bossModRoot, "Automation", "Actions", "Definitions", "Roleplay.cs");
        if (File.Exists(roleplayFile))
        {
            var root = CSharpSyntaxTree.ParseText(File.ReadAllText(roleplayFile), ParseOptions, roleplayFile).GetCompilationUnitRoot();
            foreach (var en in root.DescendantNodes().OfType<EnumDeclarationSyntax>())
            {
                var target = en.Identifier.ValueText switch
                {
                    "AID" => aids,
                    "SID" => sids,
                    _ => null
                };
                if (target is null)
                    continue;
                uint nextVal = 0u;
                foreach (var member in en.Members)
                {
                    if (member.EqualsValue is not null && TryParseLiteralUInt(member.EqualsValue.Value, out var explicitVal))
                        nextVal = explicitVal;
                    var val = nextVal;
                    unchecked { nextVal++; }
                    target.Add(new JsonObject
                    {
                        ["id"] = val,
                        ["name"] = member.Identifier.ValueText
                    });
                }
            }
        }

        Program.WriteTextAtomic(
            Path.Combine(outDir, "roleplay-ids.json"),
            new JsonObject
            {
                ["schemaVersion"] = 1,
                ["actionIds"] = aids,
                ["statusIds"] = sids
            }.ToJsonString(JsonWriteOptions));

        return (flows.Count, aids.Count, sids.Count);
    }

    private static int EnrichDutiesMetadata(string modulesRoot, string dutiesPath)
    {
        if (!File.Exists(dutiesPath) || !Directory.Exists(modulesRoot))
            return 0;

        var doc = JsonSerializer.Deserialize(File.ReadAllText(dutiesPath), MechanicsJsonContext.Default.DutiesMetadataDocument);
        if (doc is null)
            return 0;

        var parser = new BmrAstParser();
        var allModules = parser.ParseAllModules(modulesRoot);
        var byCfc = allModules
            .Where(m => m.GroupId != 0u && m.GroupType is "CFC" or "RemovedUnreal" or "MaskedCarnivale"
                or "BaldesionArsenal" or "CastrumLacusLitore" or "TheDalriada"
                or "TheForkedTowerBlood" or "TheForkedTowerMagicNormal" or "TheForkedTowerMagicExtreme"
                or "CriticalEngagement" or "BozjaDuel" or "EurekaNM" or "CrucibleOfTheUnbroken")
            .GroupBy(m => m.GroupId)
            .ToDictionary(g => g.Key, g => g.OrderBy(m => m.SortOrder).First());

        var enriched = 0;
        foreach (var entry in doc.Duties)
        {
            if (!byCfc.TryGetValue(entry.ContentFinderConditionId, out var mod))
                continue;

            entry.BmrCategory = string.IsNullOrWhiteSpace(mod.Category) ? entry.BmrCategory : mod.Category;
            entry.Expansion = string.IsNullOrWhiteSpace(mod.Expansion) ? entry.Expansion : mod.Expansion;
            entry.GroupType = string.IsNullOrWhiteSpace(mod.GroupType) ? entry.GroupType : mod.GroupType;
            entry.Maturity = string.IsNullOrWhiteSpace(mod.Maturity) ? entry.Maturity : mod.Maturity;
            if (mod.PlanLevel is > 0)
                entry.PlanLevel = mod.PlanLevel;
            if (mod.PrimaryActorOid != 0u)
                entry.PrimaryActorOid = mod.PrimaryActorOid;
            if (mod.SortOrder != 0)
                entry.SortOrder = mod.SortOrder;
            if (string.Equals(mod.GroupType, "RemovedUnreal", StringComparison.Ordinal))
                entry.IsRemovedUnreal = true;

            // Fix Variant/Criterion/Unknown mislabels without clobbering curated Dungeon/Trial/Raid/Ultimate.
            if (entry.ContentType == DutyContentType.Unknown)
            {
                entry.ContentType = mod.Category switch
                {
                    "Dungeon" => DutyContentType.Dungeon,
                    "Trial" or "Extreme" or "Unreal" => DutyContentType.Trial,
                    "Raid" or "Savage" or "Alliance" or "Chaotic" => DutyContentType.Raid,
                    "Ultimate" => DutyContentType.Ultimate,
                    "DeepDungeon" => DutyContentType.DeepDungeon,
                    "VariantCriterion" or "Foray" or "MaskedCarnivale" or "Quantum" or "CrucibleOfTheUnbroken" => DutyContentType.Special,
                    _ => entry.ContentType
                };
            }
            else if (string.Equals(mod.Category, "VariantCriterion", StringComparison.Ordinal) && entry.ContentType != DutyContentType.Special)
            {
                entry.ContentType = DutyContentType.Special;
            }

            enriched++;
        }

        var json = JsonSerializer.Serialize(doc, MechanicsJsonContext.Default.DutiesMetadataDocument);
        Program.WriteTextAtomic(dutiesPath, json);
        return enriched;
    }

    private static bool TryParseLiteralUInt(ExpressionSyntax expr, out uint value)
    {
        value = 0u;
        if (expr is CastExpressionSyntax cast)
            return TryParseLiteralUInt(cast.Expression, out value);
        if (expr is ParenthesizedExpressionSyntax par)
            return TryParseLiteralUInt(par.Expression, out value);
        if (expr is LiteralExpressionSyntax lit && lit.IsKind(SyntaxKind.NumericLiteralExpression))
        {
            try
            {
                value = Convert.ToUInt32(lit.Token.Value, CultureInfo.InvariantCulture);
                return true;
            }
            catch
            {
                return false;
            }
        }
        return false;
    }

    private static bool TryParseLiteralFloat(ExpressionSyntax expr, out float value)
    {
        value = 0f;
        if (expr is PrefixUnaryExpressionSyntax pu && pu.IsKind(SyntaxKind.UnaryMinusExpression)
            && TryParseLiteralFloat(pu.Operand, out var neg))
        {
            value = -neg;
            return true;
        }
        if (expr is CastExpressionSyntax cast)
            return TryParseLiteralFloat(cast.Expression, out value);
        if (expr is LiteralExpressionSyntax lit && lit.IsKind(SyntaxKind.NumericLiteralExpression))
        {
            try
            {
                value = Convert.ToSingle(lit.Token.Value, CultureInfo.InvariantCulture);
                return true;
            }
            catch
            {
                return false;
            }
        }
        return false;
    }

    private struct DeepDungeonBehaviorHint
    {
        public bool IsGaze;
        public bool RequiresInterrupt;
        public bool RequiresStun;
        public bool IsDonut;
        public float InnerRadiusYalms;
        public float OuterRadiusYalms;
        public bool RequiresLineOfSight;
        public bool IsKnockback;
        public float KnockbackDistanceYalms;
    }

    private static Dictionary<uint, DeepDungeonBehaviorHint> ExtractDeepDungeonBehaviorHints(
        CompilationUnitSyntax root,
        IReadOnlyDictionary<string, uint> aidIdsByName)
    {
        var result = new Dictionary<uint, DeepDungeonBehaviorHint>();
        if (aidIdsByName.Count == 0)
            return result;

        foreach (var section in root.DescendantNodes().OfType<SwitchSectionSyntax>())
        {
            var matchedAids = CollectCaseActionIds(section.Labels, aidIdsByName);
            if (matchedAids.Count == 0)
                continue;

            var parsed = ParseBehaviorHintFromSyntax(section);
            if (!HasAnyBehaviorHint(in parsed))
                continue;

            foreach (var aid in matchedAids)
            {
                result.TryGetValue(aid, out var existing);
                result[aid] = MergeBehaviorHints(in existing, in parsed);
            }
        }

        return result;
    }

    private static List<uint> CollectCaseActionIds(
        SyntaxList<SwitchLabelSyntax> labels,
        IReadOnlyDictionary<string, uint> aidIdsByName)
    {
        var ids = new List<uint>();
        foreach (var label in labels)
        {
            ExpressionSyntax? expr = label switch
            {
                CaseSwitchLabelSyntax c => c.Value,
                CasePatternSwitchLabelSyntax { Pattern: ConstantPatternSyntax cp } => cp.Expression,
                _ => null
            };
            if (expr is not null && TryResolveAidExpression(expr, aidIdsByName, out var aid) && aid != 0u && !ids.Contains(aid))
                ids.Add(aid);
        }
        return ids;
    }

    private static bool TryResolveAidExpression(
        ExpressionSyntax expr,
        IReadOnlyDictionary<string, uint> aidIdsByName,
        out uint aid)
    {
        while (expr is CastExpressionSyntax or ParenthesizedExpressionSyntax)
        {
            expr = expr is CastExpressionSyntax cast
                ? cast.Expression
                : ((ParenthesizedExpressionSyntax)expr).Expression;
        }

        if (expr is MemberAccessExpressionSyntax ma
            && ma.Expression is IdentifierNameSyntax { Identifier.ValueText: "AID" }
            && aidIdsByName.TryGetValue(ma.Name.Identifier.ValueText, out aid))
        {
            return true;
        }

        return TryParseLiteralUInt(expr, out aid);
    }

    private static DeepDungeonBehaviorHint ParseBehaviorHintFromSyntax(SyntaxNode node)
    {
        var hint = default(DeepDungeonBehaviorHint);
        foreach (var inv in node.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            var methodName = inv.Expression switch
            {
                IdentifierNameSyntax id => id.Identifier.ValueText,
                MemberAccessExpressionSyntax ma => ma.Name.Identifier.ValueText,
                _ => null
            };
            var receiverName = inv.Expression is MemberAccessExpressionSyntax m
                ? m.Expression.ToString()
                : string.Empty;

            if (string.Equals(methodName, "AddGaze", StringComparison.Ordinal))
            {
                hint.IsGaze = true;
            }
            else if (string.Equals(methodName, "AddLOS", StringComparison.Ordinal)
                || string.Equals(methodName, "AddLineOfSight", StringComparison.Ordinal))
            {
                hint.RequiresLineOfSight = true;
            }
            else if (string.Equals(methodName, "AddInterrupt", StringComparison.Ordinal)
                || (string.Equals(methodName, "Add", StringComparison.Ordinal)
                    && receiverName.EndsWith("Interrupts", StringComparison.Ordinal)))
            {
                hint.RequiresInterrupt = true;
            }
            else if (string.Equals(methodName, "AddStun", StringComparison.Ordinal)
                || (string.Equals(methodName, "Add", StringComparison.Ordinal)
                    && receiverName.EndsWith("Stuns", StringComparison.Ordinal)))
            {
                hint.RequiresStun = true;
            }
            else if (string.Equals(methodName, "AddDonut", StringComparison.Ordinal))
            {
                var floats = new List<float>();
                foreach (var arg in inv.ArgumentList.Arguments)
                {
                    if (TryParseLiteralFloat(arg.Expression, out var f) && f > 0f)
                        floats.Add(f);
                }
                if (floats.Count >= 2 && floats[1] > floats[0])
                {
                    hint.IsDonut = true;
                    hint.InnerRadiusYalms = floats[0];
                    hint.OuterRadiusYalms = floats[1];
                }
            }
            else if (string.Equals(methodName, "AddKnockback", StringComparison.Ordinal)
                || (string.Equals(methodName, "Add", StringComparison.Ordinal)
                    && receiverName.EndsWith("Knockbacks", StringComparison.Ordinal)))
            {
                foreach (var arg in inv.ArgumentList.Arguments)
                {
                    if (TryParseLiteralFloat(arg.Expression, out var dist) && dist > 0f)
                    {
                        hint.IsKnockback = true;
                        hint.KnockbackDistanceYalms = dist;
                        break;
                    }
                }
            }
        }
        return hint;
    }

    private static bool HasAnyBehaviorHint(in DeepDungeonBehaviorHint h) =>
        h.IsGaze
        || h.RequiresInterrupt
        || h.RequiresStun
        || (h.IsDonut && h.OuterRadiusYalms > h.InnerRadiusYalms)
        || h.RequiresLineOfSight
        || (h.IsKnockback && h.KnockbackDistanceYalms > 0f);

    private static DeepDungeonBehaviorHint MergeBehaviorHints(in DeepDungeonBehaviorHint a, in DeepDungeonBehaviorHint b) =>
        new()
        {
            IsGaze = a.IsGaze || b.IsGaze,
            RequiresInterrupt = a.RequiresInterrupt || b.RequiresInterrupt,
            RequiresStun = a.RequiresStun || b.RequiresStun,
            IsDonut = a.IsDonut || b.IsDonut,
            InnerRadiusYalms = b.IsDonut ? b.InnerRadiusYalms : a.InnerRadiusYalms,
            OuterRadiusYalms = b.IsDonut ? b.OuterRadiusYalms : a.OuterRadiusYalms,
            RequiresLineOfSight = a.RequiresLineOfSight || b.RequiresLineOfSight,
            IsKnockback = a.IsKnockback || b.IsKnockback,
            KnockbackDistanceYalms = b.IsKnockback ? b.KnockbackDistanceYalms : a.KnockbackDistanceYalms
        };
}
