using System.Globalization;
using System.Numerics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AEAssist4.DutyDataGen.Bmr;

/// <summary>
/// 基于 Roslyn AST 扫描 AE4 副本脚本目录（含全部 partial <c>*.cs</c> 文件），
/// 提取每个 Boss 阶段的场地、组件参数、全量引用 uint ID 与 DonutSector 直接构造事实。
/// </summary>
internal static class Ae4FactExtractor
{
    private static readonly CSharpParseOptions ParseOptions =
        CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest);

    private const int MaxEvalDepth = 16;

    private sealed class ScriptSymbolTable
    {
        public Dictionary<string, Dictionary<string, uint>> Enums { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, List<ClassDeclarationSyntax>> ClassesByName { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, ExpressionSyntax> StaticMembers { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, List<MethodDeclarationSyntax>> MethodsByName { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, List<uint>> RegisteredOidsByStage { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, string> ClassFileByName { get; } = new(StringComparer.Ordinal);

        public void AddMember(string owner, string name, ExpressionSyntax expr)
        {
            StaticMembers.TryAdd($"{owner}.{name}", expr);
            StaticMembers.TryAdd(name, expr);
        }

        public bool TryGetMember(string owner, string outer, string name, out ExpressionSyntax expr)
        {
            if (!string.IsNullOrEmpty(owner) && StaticMembers.TryGetValue($"{owner}.{name}", out expr!))
                return true;
            if (!string.IsNullOrEmpty(outer) && StaticMembers.TryGetValue($"{outer}.{name}", out expr!))
                return true;
            if (StaticMembers.TryGetValue(name, out expr!))
                return true;
            expr = null!;
            return false;
        }
    }

    /// <summary>从 <c>data/packs/_official/duties/scripts/&lt;dutyKey&gt;/</c> 目录提取全部 Boss 阶段事实。</summary>
    public static List<Ae4StageFact> ExtractFromDirectory(string dutyDir, string dutyKey, uint territoryId)
    {
        if (!Directory.Exists(dutyDir))
            return [];

        var files = Directory.GetFiles(dutyDir, "*.cs", SearchOption.AllDirectories);
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);
        var sources = new List<(string FileName, string Source)>(files.Length);
        foreach (var file in files)
        {
            var rel = Path.GetFileName(file);
            sources.Add((rel, File.ReadAllText(file)));
        }
        return ExtractFromSources(sources, dutyKey, territoryId);
    }

    /// <summary>从内存中的 C# partial 文件列表提取 AE4 阶段事实（供单元测试使用）。</summary>
    public static List<Ae4StageFact> ExtractFromSources(
        IEnumerable<(string FileName, string Source)> sources,
        string dutyKey,
        uint territoryId = 0u)
    {
        var table = new ScriptSymbolTable();
        var allTrees = new List<(string FileName, CompilationUnitSyntax Root)>();

        foreach (var (fileName, source) in sources)
        {
            var tree = CSharpSyntaxTree.ParseText(source, ParseOptions, fileName);
            var root = tree.GetCompilationUnitRoot();
            allTrees.Add((fileName, root));

            foreach (var en in root.DescendantNodes().OfType<EnumDeclarationSyntax>())
            {
                var enumName = en.Identifier.ValueText;
                if (!table.Enums.TryGetValue(enumName, out var dict))
                {
                    dict = new Dictionary<string, uint>(StringComparer.Ordinal);
                    table.Enums[enumName] = dict;
                }
                PopulateEnum(en, dict);
            }

            foreach (var cls in root.DescendantNodes().OfType<ClassDeclarationSyntax>())
            {
                var name = cls.Identifier.ValueText;
                if (!table.ClassesByName.TryGetValue(name, out var list))
                {
                    list = [];
                    table.ClassesByName[name] = list;
                }
                list.Add(cls);
                table.ClassFileByName.TryAdd(name, fileName);

                IndexClassMembers(cls, name, table);

                foreach (var method in cls.Members.OfType<MethodDeclarationSyntax>())
                {
                    var mKey = $"{name}.{method.Identifier.ValueText}";
                    if (!table.MethodsByName.TryGetValue(mKey, out var ml))
                    {
                        ml = [];
                        table.MethodsByName[mKey] = ml;
                    }
                    ml.Add(method);
                }
            }
        }

        // Discover outer script classes and RegisterBoss calls.
        var outerScriptNames = new List<string>();
        var registerOrder = new List<string>();
        var seenStages = new HashSet<string>(StringComparer.Ordinal);

        foreach (var (name, partials) in table.ClassesByName)
        {
            var isScript = partials.Any(p =>
            {
                var bt = p.BaseList?.ToString() ?? string.Empty;
                return bt.Contains("MultiBossEncounterScript", StringComparison.Ordinal)
                       || bt.Contains("IEncounterScript", StringComparison.Ordinal)
                       || bt.Contains("EcsEncounterModule", StringComparison.Ordinal);
            });
            if (!isScript)
                continue;
            outerScriptNames.Add(name);

            foreach (var p in partials)
            {
                foreach (var inv in p.DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    var invName = inv.Expression switch
                    {
                        IdentifierNameSyntax id => id.Identifier.ValueText,
                        MemberAccessExpressionSyntax ma => ma.Name.Identifier.ValueText,
                        _ => string.Empty
                    };
                    if (invName != "RegisterBoss" || inv.ArgumentList.Arguments.Count == 0)
                        continue;

                    var firstArg = inv.ArgumentList.Arguments[0].Expression;
                    if (firstArg is not ObjectCreationExpressionSyntax oc)
                        continue;
                    var stageName = BmrAstParser.LastSegment(oc.Type.ToString());
                    if (seenStages.Add(stageName))
                        registerOrder.Add(stageName);

                    if (!table.RegisteredOidsByStage.TryGetValue(stageName, out var oidList))
                    {
                        oidList = [];
                        table.RegisteredOidsByStage[stageName] = oidList;
                    }

                    if (inv.ArgumentList.Arguments.Count >= 2)
                    {
                        var oidArg = inv.ArgumentList.Arguments[1].Expression;
                        foreach (var oid in EvalUIntArray(oidArg, table, name, name))
                        {
                            if (oid != 0u && !oidList.Contains(oid))
                                oidList.Add(oid);
                        }
                    }
                }
            }
        }

        var results = new List<Ae4StageFact>();
        if (registerOrder.Count > 0)
        {
            var defaultOuter = outerScriptNames.FirstOrDefault() ?? string.Empty;
            foreach (var stageName in registerOrder)
            {
                if (!table.ClassesByName.TryGetValue(stageName, out var stagePartials))
                    continue;
                var outerName = FindEnclosingClassName(stagePartials[0]) ?? defaultOuter;
                var fact = BuildStageFact(dutyKey, territoryId, stageName, outerName, stagePartials, table, isSingleBoss: false);
                if (table.RegisteredOidsByStage.TryGetValue(stageName, out var regOids))
                    fact.RegisteredOids.AddRange(regOids);
                results.Add(fact);
            }
        }
        else
        {
            // Single-boss script.
            foreach (var scriptName in outerScriptNames)
            {
                if (!table.ClassesByName.TryGetValue(scriptName, out var partials))
                    continue;
                var isEncounterModule = partials.Any(p =>
                {
                    var bt = p.BaseList?.ToString() ?? string.Empty;
                    return bt.Contains("EncounterModule", StringComparison.Ordinal)
                           || bt.Contains("EcsEncounterModule", StringComparison.Ordinal);
                });
                if (!isEncounterModule)
                    continue;
                results.Add(BuildStageFact(dutyKey, territoryId, scriptName, scriptName, partials, table, isSingleBoss: true));
            }
        }

        return results;
    }

    private static Ae4StageFact BuildStageFact(
        string dutyKey,
        uint territoryId,
        string stageName,
        string outerName,
        List<ClassDeclarationSyntax> stagePartials,
        ScriptSymbolTable table,
        bool isSingleBoss)
    {
        var scriptPath = table.ClassFileByName.GetValueOrDefault(stageName, string.Empty);
        var fact = new Ae4StageFact
        {
            DutyKey = dutyKey,
            TerritoryId = territoryId,
            StageName = stageName,
            ScriptPath = scriptPath,
            IsSingleBoss = isSingleBoss
        };

        // Extract arena from constructor base(...) or BuildArena().
        fact.Arena = ParseStageArena(stageName, outerName, stagePartials, table);

        // Track reachable classes & methods starting from the stage module (follows private helper components & shared helpers!).
        var visitedClasses = new HashSet<string>(StringComparer.Ordinal) { stageName };
        var classQueue = new Queue<(string Name, List<ClassDeclarationSyntax> Partials)>();
        classQueue.Enqueue((stageName, stagePartials));
        var visitedMethods = new HashSet<string>(StringComparer.Ordinal);
        var methodQueue = new Queue<(string Owner, MethodDeclarationSyntax Method)>();

        while (classQueue.Count > 0 || methodQueue.Count > 0)
        {
            while (classQueue.Count > 0)
            {
                var (clsName, partials) = classQueue.Dequeue();
                var isStage = string.Equals(clsName, stageName, StringComparison.Ordinal);

                foreach (var p in partials)
                {
                    if (!isStage)
                    {
                        var bt = p.BaseList?.ToString() ?? string.Empty;
                        var isCustomComp = bt.Contains("EncounterComponent", StringComparison.Ordinal)
                                           || bt.Contains("Component", StringComparison.Ordinal);
                        if (isCustomComp)
                            CollectUIntIds(p, clsName, outerName, table, fact.CustomHandledActionIds);
                    }

                    CollectUIntIds(p, clsName, outerName, table, fact.AllReferencedUIntIds);
                    ExtractComponentsFromNode(p, clsName, outerName, table, fact);
                    ExtractBlueprintCallsFromNode(p, clsName, outerName, table, fact);
                    ExtractDirectDonutSectors(p, clsName, outerName, table, fact);
                    EnqueueReferencedHelpers(p, clsName, outerName, table, visitedClasses, classQueue, visitedMethods, methodQueue);
                    if (ContainsArenaMutationCall(p))
                        fact.Arena = fact.Arena with { IsDynamic = true, HasSetArenaBounds = true };
                }
            }

            while (methodQueue.Count > 0)
            {
                var (owner, method) = methodQueue.Dequeue();
                CollectUIntIds(method, owner, outerName, table, fact.AllReferencedUIntIds);
                ExtractComponentsFromNode(method, owner, outerName, table, fact);
                ExtractBlueprintCallsFromNode(method, owner, outerName, table, fact);
                ExtractDirectDonutSectors(method, owner, outerName, table, fact);
                EnqueueReferencedHelpers(method, owner, outerName, table, visitedClasses, classQueue, visitedMethods, methodQueue);
                if (ContainsArenaMutationCall(method))
                    fact.Arena = fact.Arena with { IsDynamic = true, HasSetArenaBounds = true };
            }
        }

        // Also include RegisteredOids if already known.
        if (table.RegisteredOidsByStage.TryGetValue(stageName, out var roids))
        {
            foreach (var o in roids)
                fact.AllReferencedUIntIds.Add(o);
        }

        return fact;
    }

    private static void EnqueueReferencedHelpers(
        SyntaxNode node,
        string currentOwner,
        string outerName,
        ScriptSymbolTable table,
        HashSet<string> visitedClasses,
        Queue<(string, List<ClassDeclarationSyntax>)> classQueue,
        HashSet<string> visitedMethods,
        Queue<(string, MethodDeclarationSyntax)> methodQueue)
    {
        foreach (var oc in node.DescendantNodes().OfType<ObjectCreationExpressionSyntax>())
        {
            var created = BmrAstParser.StripGenericArgs(BmrAstParser.LastSegment(oc.Type.ToString()));
            if (created == outerName)
                continue;
            if (table.ClassesByName.TryGetValue(created, out var cPartials) && visitedClasses.Add(created))
                classQueue.Enqueue((created, cPartials));
        }

        foreach (var inv in node.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            string? targetOwner = null;
            string? methodName = null;
            if (inv.Expression is IdentifierNameSyntax id)
            {
                methodName = id.Identifier.ValueText;
                targetOwner = table.MethodsByName.ContainsKey($"{currentOwner}.{methodName}")
                    ? currentOwner
                    : outerName;
            }
            else if (inv.Expression is MemberAccessExpressionSyntax ma)
            {
                methodName = ma.Name.Identifier.ValueText;
                var left = BmrAstParser.LastSegment(ma.Expression.ToString());
                if (table.MethodsByName.ContainsKey($"{left}.{methodName}"))
                    targetOwner = left;
            }

            if (targetOwner is null || methodName is null || visitedClasses.Contains(targetOwner))
                continue;
            var key = $"{targetOwner}.{methodName}";
            if (!table.MethodsByName.TryGetValue(key, out var methods) || !visitedMethods.Add(key))
                continue;
            foreach (var m in methods)
                methodQueue.Enqueue((targetOwner, m));
        }
    }

    private static FactArena ParseStageArena(
        string stageName,
        string outerName,
        List<ClassDeclarationSyntax> stagePartials,
        ScriptSymbolTable table)
    {
        var hasSetArenaBounds = stagePartials.Any(ContainsArenaMutationCall);
        BmrArenaKind kind = BmrArenaKind.Circle;
        var center = Vector2.Zero;
        var hwOrR = 20f;
        var hl = 20f;
        var rot = 0f;
        var resolved = false;
        var centerResolved = false;

        // Prefer declarative b.BaseArena(...) inside BuildBlueprint(...) because DutyEcsBuilder overrides constructor defaultBounds.
        foreach (var p in stagePartials)
        {
            var buildBp = p.Members.OfType<MethodDeclarationSyntax>()
                .FirstOrDefault(m => m.Identifier.ValueText == "BuildBlueprint");
            if (buildBp is null)
                continue;

            foreach (var inv in buildBp.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (inv.Expression is MemberAccessExpressionSyntax ma
                    && ma.Name.Identifier.ValueText == "BaseArena"
                    && inv.ArgumentList.Arguments.Count >= 1
                    && TryResolveArenaInvocation(inv.ArgumentList.Arguments[0].Expression, stageName, outerName, table, out kind, out center, out centerResolved, out hwOrR, out hl, out rot))
                {
                    resolved = true;
                    break;
                }
            }
            if (resolved)
                break;
        }

        if (!resolved)
        {
            foreach (var p in stagePartials)
            {
                ExpressionSyntax? arenaExpr = null;
                var baseType = p.BaseList?.Types.FirstOrDefault();
                if (baseType is PrimaryConstructorBaseTypeSyntax pbt && pbt.ArgumentList.Arguments.Count >= 1)
                {
                    arenaExpr = pbt.ArgumentList.Arguments[0].Expression;
                }
                else
                {
                    var ctor = p.Members.OfType<ConstructorDeclarationSyntax>()
                        .FirstOrDefault(c => c.Initializer?.IsKind(SyntaxKind.BaseConstructorInitializer) == true);
                    if (ctor?.Initializer?.ArgumentList is { Arguments.Count: >= 1 } al)
                        arenaExpr = al.Arguments[0].Expression;
                }

                if (arenaExpr is not null)
                {
                    if (TryResolveArenaInvocation(arenaExpr, stageName, outerName, table, out kind, out center, out centerResolved, out hwOrR, out hl, out rot))
                    {
                        resolved = true;
                        break;
                    }
                }

                var buildArena = p.Members.OfType<MethodDeclarationSyntax>()
                    .FirstOrDefault(m => m.Identifier.ValueText is "BuildArena" or "MakeArena");
                if (buildArena is not null)
                {
                    foreach (var inv in buildArena.DescendantNodes().OfType<InvocationExpressionSyntax>())
                    {
                        if (TryResolveArenaInvocation(inv, stageName, outerName, table, out kind, out center, out centerResolved, out hwOrR, out hl, out rot))
                        {
                            resolved = true;
                            break;
                        }
                    }
                    if (resolved)
                        break;
                }
            }
        }

        return new FactArena(
            IsSimpleBossModule: kind == BmrArenaKind.Unbounded,
            ArenaResolved: resolved,
            CenterResolved: centerResolved,
            Kind: kind,
            CenterXZ: center,
            HalfWidthOrRadius: hwOrR,
            HalfLength: hl,
            RotationRad: rot,
            IsDynamic: hasSetArenaBounds,
            HasSetArenaBounds: hasSetArenaBounds);
    }

    private static bool TryResolveArenaInvocation(
        ExpressionSyntax expr,
        string owner,
        string outer,
        ScriptSymbolTable table,
        out BmrArenaKind kind,
        out Vector2 center,
        out bool centerResolved,
        out float hwOrR,
        out float hl,
        out float rot,
        int depth = 0)
    {
        kind = BmrArenaKind.Circle;
        center = Vector2.Zero;
        centerResolved = false;
        hwOrR = 20f;
        hl = 20f;
        rot = 0f;
        if (depth > MaxEvalDepth)
            return false;

        if (expr is IdentifierNameSyntax id)
        {
            if (table.TryGetMember(owner, outer, id.Identifier.ValueText, out var memberExpr))
                return TryResolveArenaInvocation(memberExpr, owner, outer, table, out kind, out center, out centerResolved, out hwOrR, out hl, out rot, depth + 1);
            return false;
        }

        if (expr is InvocationExpressionSyntax inv)
        {
            // Follow local BuildArena() call.
            if (inv.Expression is IdentifierNameSyntax callId)
            {
                var mName = callId.Identifier.ValueText;
                if ((table.MethodsByName.TryGetValue($"{owner}.{mName}", out var methods)
                     || table.MethodsByName.TryGetValue($"{outer}.{mName}", out methods))
                    && methods.Count > 0)
                {
                    var m = methods[0];
                    if (m.ExpressionBody is not null)
                        return TryResolveArenaInvocation(m.ExpressionBody.Expression, owner, outer, table, out kind, out center, out centerResolved, out hwOrR, out hl, out rot, depth + 1);
                    if (m.Body is not null)
                    {
                        foreach (var ret in m.Body.DescendantNodes().OfType<ReturnStatementSyntax>())
                        {
                            if (ret.Expression is not null
                                && TryResolveArenaInvocation(ret.Expression, owner, outer, table, out kind, out center, out centerResolved, out hwOrR, out hl, out rot, depth + 1))
                                return true;
                        }
                    }
                }
                return false;
            }

            if (inv.Expression is MemberAccessExpressionSyntax ma && ma.Expression.ToString().EndsWith("ArenaBoundsSpec", StringComparison.Ordinal))
            {
                var factory = ma.Name.Identifier.ValueText;
                var a = inv.ArgumentList.Arguments;
                switch (factory)
                {
                    case "Unbounded":
                        kind = BmrArenaKind.Unbounded;
                        centerResolved = true;
                        hwOrR = 0f;
                        hl = 0f;
                        return true;
                    case "Circle":
                        kind = BmrArenaKind.Circle;
                        if (a.Count >= 1 && TryEvalVector2(a[0].Expression, table, owner, outer, out center))
                            centerResolved = true;
                        if (a.Count >= 2 && TryEvalFloat(a[1].Expression, table, owner, outer, out hwOrR))
                        {
                            hl = hwOrR;
                            return true;
                        }
                        return false;
                    case "Rect":
                        kind = BmrArenaKind.Rect;
                        if (a.Count >= 1 && TryEvalVector2(a[0].Expression, table, owner, outer, out center))
                            centerResolved = true;
                        if (a.Count >= 3
                            && TryEvalFloat(a[1].Expression, table, owner, outer, out hwOrR)
                            && TryEvalFloat(a[2].Expression, table, owner, outer, out hl))
                        {
                            if (a.Count >= 4)
                                TryEvalFloat(a[3].Expression, table, owner, outer, out rot);
                            return true;
                        }
                        return false;
                    case "CustomDiff":
                    case "CustomMultiDiff":
                    case "ConvexPolygon":
                        kind = BmrArenaKind.Custom;
                        if (a.Count >= 1 && TryEvalVector2(a[0].Expression, table, owner, outer, out center))
                            centerResolved = true;
                        return true;
                }
            }
        }

        return false;
    }

    private static bool ContainsArenaMutationCall(SyntaxNode node)
    {
        foreach (var inv in node.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            var name = inv.Expression switch
            {
                MemberAccessExpressionSyntax ma => ma.Name.Identifier.ValueText,
                IdentifierNameSyntax id => id.Identifier.ValueText,
                _ => null
            };
            if (name is "SetArenaBounds" or "SetArenaModifier")
                return true;
        }
        return false;
    }

    private static bool IsBuilderContext(InvocationExpressionSyntax inv)
    {
        var method = inv.FirstAncestorOrSelf<MethodDeclarationSyntax>();
        if (method is null)
            return false;
        if (method.Identifier.ValueText == "BuildBlueprint")
            return true;
        foreach (var param in method.ParameterList.Parameters)
        {
            var t = param.Type?.ToString() ?? string.Empty;
            if (t.Contains("DutyEcsBuilder", StringComparison.Ordinal)
                || t.Contains("TriggerRuleBuilder", StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    private static void ExtractBlueprintCallsFromNode(
        SyntaxNode node,
        string owner,
        string outer,
        ScriptSymbolTable table,
        Ae4StageFact fact)
    {
        var declaredTaggedFacts = new List<(string Kind, uint Id, ushort Tag)>();
        var consumedTags = new HashSet<ushort>();
        var hasTransformer = false;
        var hasAnyRuleConsumer = false;

        foreach (var inv in node.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (inv.Expression is not MemberAccessExpressionSyntax ma)
                continue;
            var methodName = ma.Name.Identifier.ValueText;
            if (methodName == "RegisterOwnedActionId" && inv.ArgumentList.Arguments.Count == 1
                && TryEvalUInt(inv.ArgumentList.Arguments[0].Expression, table, owner, outer, out var ownedId) && ownedId != 0)
                fact.RegisteredActionIds.Add(ownedId);
            if (!IsBuilderContext(inv))
                continue;

            var args = inv.ArgumentList.Arguments;

            ExpressionSyntax? Arg(int idx, params string[] names)
            {
                if (args.Count == 0)
                    return null;
                foreach (var item in args)
                {
                    if (item.NameColon is not null)
                    {
                        var n = item.NameColon.Name.Identifier.ValueText;
                        foreach (var target in names)
                        {
                            if (string.Equals(n, target, StringComparison.OrdinalIgnoreCase))
                                return item.Expression;
                        }
                    }
                }
                return idx < args.Count && args[idx].NameColon is null ? args[idx].Expression : null;
            }

            bool TryUInt(int idx, out uint val, params string[] names)
            {
                val = 0u;
                var e = Arg(idx, names);
                return e is not null && TryEvalUInt(e, table, owner, outer, out val);
            }

            bool TryFlt(int idx, out float val, params string[] names)
            {
                val = 0f;
                var e = Arg(idx, names);
                return e is not null && TryEvalFloat(e, table, owner, outer, out val) && float.IsFinite(val);
            }

            bool TryBool(int idx, bool fallback, params string[] names)
            {
                var e = Arg(idx, names);
                if (e is null) return fallback;
                var s = e.ToString();
                if (s.Contains("true", StringComparison.OrdinalIgnoreCase)) return true;
                if (s.Contains("false", StringComparison.OrdinalIgnoreCase)) return false;
                return fallback;
            }

            switch (methodName)
            {
                case "SimpleAoe":
                {
                    if (!TryUInt(0, out var aid, "actionId") || aid == 0u)
                        break;
                    fact.AllReferencedUIntIds.Add(aid);
                    var shapeExpr = Arg(1, "shape");
                    var shape = shapeExpr is null ? "Circle" : BmrAstParser.LastSegment(shapeExpr.ToString());
                    if (!TryFlt(2, out var p1, "param1"))
                        break;
                    var p2 = TryFlt(3, out var v2, "param2") ? v2 : 0f;
                    var p3 = TryFlt(4, out var v3, "param3") ? v3 : 0f;
                    var originExpr = Arg(5, "origin");
                    var origin = originExpr is null ? "CastLocation" : BmrAstParser.LastSegment(originExpr.ToString());
                    var isCharge = TryBool(6, false, "isCharge");
                    fact.AoeFacts.Add(new FactAoe(aid, "SimpleAoe", ExpectCastLocation: false, origin, shape, p1, p2, p3, isCharge, "BuildBlueprint"));
                    break;
                }
                case "Action":
                {
                    if (!TryUInt(0, out var aid, "actionId") || aid == 0u)
                        break;
                    fact.AllReferencedUIntIds.Add(aid);
                    fact.RegisteredActionIds.Add(aid);
                    if (TryUInt(1, out var aTag, "semanticTag") && aTag > 0u && aTag <= ushort.MaxValue)
                        declaredTaggedFacts.Add(("Action", aid, (ushort)aTag));
                    if (TryFlt(3, out var p1, "param1") && p1 > 0f)
                    {
                        var shapeExpr = Arg(2, "shape");
                        var shape = shapeExpr is null ? "Circle" : BmrAstParser.LastSegment(shapeExpr.ToString());
                        var p2 = TryFlt(4, out var v2, "param2") ? v2 : 0f;
                        var p3 = TryFlt(5, out var v3, "param3") ? v3 : 0f;
                        var originExpr = Arg(6, "origin");
                        var origin = originExpr is null ? "CastLocation" : BmrAstParser.LastSegment(originExpr.ToString());
                        var isCharge = TryBool(7, false, "isCharge");
                        fact.AoeFacts.Add(new FactAoe(aid, "Action", ExpectCastLocation: false, origin, shape, p1, p2, p3, isCharge, "BuildBlueprint"));
                    }
                    break;
                }
                case "StayMoveStatus":
                {
                    if (!TryUInt(0, out var sid, "statusId") || sid == 0u)
                        break;
                    fact.AllReferencedUIntIds.Add(sid);
                    var polExpr = Arg(1, "polarity");
                    var role = MapPolarityToStayMoveRole(polExpr is null ? string.Empty : BmrAstParser.LastSegment(polExpr.ToString()));
                    if (role != StayMoveRole.Unknown)
                        fact.KinematicsStatusFacts.Add(new FactKinematicsStatus("StayMove", [sid], [role], "BuildBlueprint"));
                    break;
                }
                case "Status":
                {
                    if (!TryUInt(0, out var sid, "statusId") || sid == 0u)
                        break;
                    fact.AllReferencedUIntIds.Add(sid);
                    if (TryUInt(2, out var rangeLen, "rangeLen") && rangeLen > 1u && rangeLen <= 32u)
                    {
                        for (uint off = 1u; off < rangeLen; off++)
                            fact.AllReferencedUIntIds.Add(sid + off);
                    }
                    var polExpr = Arg(5, "polarity");
                    var role = MapPolarityToStayMoveRole(polExpr is null ? string.Empty : BmrAstParser.LastSegment(polExpr.ToString()));
                    if (role != StayMoveRole.Unknown)
                        fact.KinematicsStatusFacts.Add(new FactKinematicsStatus("StayMove", [sid], [role], "BuildBlueprint"));
                    else if (TryUInt(1, out var sTag, "semanticTag") && sTag > 0u && sTag <= ushort.MaxValue)
                        declaredTaggedFacts.Add(("Status(None)", sid, (ushort)sTag));
                    break;
                }
                case "CombatHint":
                {
                    var kindExpr = Arg(0, "kind");
                    var kind = kindExpr is null ? string.Empty : BmrAstParser.LastSegment(kindExpr.ToString());
                    var aid = TryUInt(1, out var aVal, "actionId") ? aVal : 0u;
                    var sid = TryUInt(2, out var sVal, "statusId") ? sVal : 0u;
                    if (aid != 0u)
                        fact.AllReferencedUIntIds.Add(aid);
                    if (sid != 0u)
                        fact.AllReferencedUIntIds.Add(sid);
                    var sev = TryUInt(3, out var sevVal, "severity") ? (byte)Math.Clamp(sevVal, 0u, 255u) : (byte)3;
                    var codeExpr = Arg(4, "hintCode");
                    var code = codeExpr is not null && TryEvalString(codeExpr, table, owner, outer, out var cStr) ? cStr : string.Empty;
                    if (!string.IsNullOrEmpty(kind))
                        fact.CombatHintFacts.Add(new FactCombatHint(kind, aid, sid, sev, code, "BuildBlueprint"));
                    break;
                }
                case "Icon":
                {
                    if (TryUInt(0, out var iconId, "iconId") && iconId != 0u)
                    {
                        fact.AllReferencedUIntIds.Add(iconId);
                        if (TryUInt(1, out var iTag, "semanticTag") && iTag > 0u && iTag <= ushort.MaxValue)
                            declaredTaggedFacts.Add(("Icon", iconId, (ushort)iTag));
                    }
                    var clearAid = TryUInt(4, out var ca, "clearActionId") ? ca : 0u;
                    if (clearAid != 0u)
                        fact.AllReferencedUIntIds.Add(clearAid);
                    if (iconId != 0u && TryFlt(2, out var r, "radiusYalms") && r > 0f)
                    {
                        var isStack = TryBool(5, false, "isStack");
                        fact.SpreadStackFacts.Add(new FactSpreadStack(isStack ? "StackWithIcon" : "SpreadFromIcon", clearAid, iconId, r, 0f, 0f, "BuildBlueprint"));
                    }
                    break;
                }
                case "On":
                {
                    hasAnyRuleConsumer = true;
                    if (TryUInt(1, out var matchTag, "matchTag") && matchTag > 0u && matchTag <= ushort.MaxValue)
                        consumedTags.Add((ushort)matchTag);
                    break;
                }
                case "OnOid":
                    hasAnyRuleConsumer = true;
                    break;
                case "Transformer":
                    hasTransformer = true;
                    break;
                case "Oid":
                {
                    if (!TryUInt(0, out var dataId, "dataId") || dataId == 0u)
                        break;
                    fact.AllReferencedUIntIds.Add(dataId);
                    if (TryBool(2, false, "isBoss") && !fact.RegisteredOids.Contains(dataId))
                        fact.RegisteredOids.Add(dataId);
                    break;
                }
                case "MapEffect":
                {
                    if (TryUInt(1, out var state, "state") && state != 0u)
                        fact.AllReferencedUIntIds.Add(state);
                    break;
                }
                case "DirectorUpdate":
                {
                    if (TryUInt(0, out var updateId, "updateId") && updateId != 0u)
                        fact.AllReferencedUIntIds.Add(updateId);
                    if (TryUInt(1, out var param1, "param1") && param1 != 0u)
                        fact.AllReferencedUIntIds.Add(param1);
                    break;
                }
                case "SetArenaModifier":
                {
                    fact.Arena = fact.Arena with { IsDynamic = true, HasSetArenaBounds = true };
                    break;
                }
            }
        }

        if (hasAnyRuleConsumer)
            fact.HasAnyRuleConsumer = true;
        if (hasTransformer)
            fact.HasTransformer = true;
        if (!hasTransformer)
        {
            foreach (var (kind, id, tag) in declaredTaggedFacts)
            {
                if (!consumedTags.Contains(tag))
                    fact.InertDeclarations.Add($"{kind}({id}, tag={tag})");
            }
        }
    }

    private static StayMoveRole MapPolarityToStayMoveRole(string polarityName) => polarityName switch
    {
        "Pyretic" => StayMoveRole.Pyretic,
        "NoMovement" => StayMoveRole.NoMovement,
        "Freezing" => StayMoveRole.Freezing,
        _ => StayMoveRole.Unknown
    };

    private static void ExtractComponentsFromNode(
        SyntaxNode node,
        string owner,
        string outer,
        ScriptSymbolTable table,
        Ae4StageFact fact)
    {
        foreach (var oc in node.DescendantNodes().OfType<ObjectCreationExpressionSyntax>())
        {
            var typeName = BmrAstParser.StripGenericArgs(BmrAstParser.LastSegment(oc.Type.ToString()));
            if (oc.ArgumentList is null && oc.Initializer is null)
                continue;
            var args = oc.ArgumentList?.Arguments ?? default;

            ExpressionSyntax? Arg(int idx, params string[] names)
            {
                if (args.Count == 0)
                    return null;
                foreach (var item in args)
                {
                    if (item.NameColon is not null)
                    {
                        var n = item.NameColon.Name.Identifier.ValueText;
                        foreach (var target in names)
                        {
                            if (string.Equals(n, target, StringComparison.OrdinalIgnoreCase))
                                return item.Expression;
                        }
                    }
                }
                return idx < args.Count && args[idx].NameColon is null ? args[idx].Expression : null;
            }

            bool TryUInt(int idx, out uint val, params string[] names)
            {
                val = 0u;
                var e = Arg(idx, names);
                return e is not null && TryEvalUInt(e, table, owner, outer, out val);
            }

            bool TryFlt(int idx, out float val, params string[] names)
            {
                val = 0f;
                var e = Arg(idx, names);
                return e is not null && TryEvalFloat(e, table, owner, outer, out val) && float.IsFinite(val);
            }

            bool TryInt(int idx, out int val, params string[] names)
            {
                val = 0;
                var e = Arg(idx, names);
                return e is not null && TryEvalInt(e, table, owner, outer, out val);
            }

            bool TryBool(int idx, bool fallback, params string[] names)
            {
                var e = Arg(idx, names);
                if (e is null) return fallback;
                var s = e.ToString();
                if (s.Contains("true", StringComparison.OrdinalIgnoreCase)) return true;
                if (s.Contains("false", StringComparison.OrdinalIgnoreCase)) return false;
                return fallback;
            }

            switch (typeName)
            {
                case "SimpleAoeComponent":
                {
                    if (!TryUInt(1, out var aid, "actionId") || aid == 0u)
                        break;
                    var shapeExpr = Arg(2, "shape");
                    var shape = shapeExpr is null ? "Circle" : BmrAstParser.LastSegment(shapeExpr.ToString());
                    if (!TryFlt(3, out var p1, "param1"))
                        break;
                    var p2 = TryFlt(4, out var v2, "param2") ? v2 : 0f;
                    var p3 = TryFlt(5, out var v3, "param3") ? v3 : 0f;
                    var originExpr = Arg(6, "originSource");
                    var origin = originExpr is null ? "SourceActor" : BmrAstParser.LastSegment(originExpr.ToString());
                    var isCharge = TryBool(7, false, "isChargeRect");
                    fact.AoeFacts.Add(new FactAoe(aid, typeName, ExpectCastLocation: false, origin, shape, p1, p2, p3, isCharge, typeName));
                    break;
                }
                case "CleaveComponent":
                {
                    if (!TryUInt(1, out var aid, "actionId") || aid == 0u)
                        break;
                    var shapeExpr = Arg(2, "shape");
                    var shape = shapeExpr is null ? "Cone" : BmrAstParser.LastSegment(shapeExpr.ToString());
                    if (!TryFlt(3, out var p1, "param1"))
                        break;
                    var p2 = TryFlt(4, out var v2, "param2") ? v2 : 0f;
                    fact.AoeFacts.Add(new FactAoe(aid, typeName, ExpectCastLocation: false, "SourceActor", shape, p1, p2, 0f, IsCharge: false, typeName));
                    break;
                }
                case "SpreadFromCastComponent":
                {
                    if (TryUInt(1, out var aid, "actionId") && TryFlt(2, out var r, "radiusYalms"))
                        fact.SpreadStackFacts.Add(new FactSpreadStack("SpreadFromCast", aid, 0u, r, 0f, 0f, typeName));
                    break;
                }
                case "SpreadFromIconComponent":
                {
                    if (TryUInt(1, out var icon, "iconId") && TryFlt(2, out var r, "radiusYalms"))
                    {
                        var clearAid = TryUInt(4, out var ca, "clearActionId") ? ca : 0u;
                        fact.SpreadStackFacts.Add(new FactSpreadStack("SpreadFromIcon", clearAid, icon, r, 0f, 0f, typeName));
                    }
                    break;
                }
                case "StackWithCastComponent":
                {
                    if (TryUInt(1, out var aid, "actionId") && TryFlt(2, out var r, "radiusYalms"))
                    {
                        var inner = TryFlt(6, out var iv, "donutInnerRadiusYalms") ? iv : 0f;
                        fact.SpreadStackFacts.Add(new FactSpreadStack("StackWithCast", aid, 0u, r, inner, 0f, typeName));
                    }
                    break;
                }
                case "StackWithIconComponent":
                {
                    if (TryUInt(1, out var icon, "iconId") && TryFlt(3, out var r, "radiusYalms"))
                    {
                        var aid = TryUInt(2, out var ra, "resolveActionId") ? ra : 0u;
                        fact.SpreadStackFacts.Add(new FactSpreadStack("StackWithIcon", aid, icon, r, 0f, 0f, typeName));
                    }
                    break;
                }
                case "LineStackComponent":
                {
                    var icon = TryUInt(1, out var ic, "iconId") ? ic : 0u;
                    var aid = TryUInt(2, out var ra, "resolveActionId") ? ra : 0u;
                    var len = TryFlt(3, out var lv, "lengthYalms") ? lv : 50f;
                    var hw = TryFlt(4, out var hv, "halfWidthYalms") ? hv : 2.5f;
                    fact.SpreadStackFacts.Add(new FactSpreadStack("LineStack", aid, icon, len, 0f, hw, typeName));
                    break;
                }
                case "BaitAwayComponent":
                {
                    if (!TryFlt(2, out var p1, "param1"))
                        break;
                    var p2 = TryFlt(3, out var v2, "param2") ? v2 : 0f;
                    var aid = TryUInt(4, out var aId, "actionId") ? aId : 0u;
                    var icon = TryUInt(5, out var iId, "iconId") ? iId : 0u;
                    fact.SpreadStackFacts.Add(new FactSpreadStack("BaitAway", aid, icon, p1, 0f, p2, typeName));
                    break;
                }
                case "SharedTankbusterComponent":
                {
                    if (!TryFlt(1, out var r, "radiusYalms"))
                        break;
                    var aid = TryUInt(2, out var aId, "actionId") ? aId : 0u;
                    var icon = TryUInt(3, out var iId, "iconId") ? iId : 0u;
                    fact.SpreadStackFacts.Add(new FactSpreadStack("SharedTankbuster", aid, icon, r, 0f, 0f, typeName));
                    break;
                }
                case "KnockbackComponent":
                {
                    if (!TryUInt(1, out var aid, "actionId") || !TryFlt(2, out var dist, "distanceYalms"))
                        break;
                    var isRadial = TryBool(3, true, "isRadial");
                    var ignoreImm = TryBool(4, false, "ignoreImmunity");
                    var isDrawIn = TryBool(5, false, "isDrawIn");
                    fact.KnockbackFacts.Add(new FactKnockback(aid, dist, isRadial, isDrawIn, ignoreImm, typeName));
                    break;
                }
                case "Gaze":
                {
                    if (TryUInt(1, out var aid, "actionId") && aid != 0u)
                        fact.GazeFacts.Add(new FactGaze(aid, TryBool(2, false, "invertLookAt"), typeName));
                    break;
                }
                case "TowerComponent":
                {
                    var aid = TryUInt(1, out var aId, "actionId") ? aId : 0u;
                    var r = TryFlt(2, out var rv, "defaultRadiusYalms") ? rv : 3f;
                    var minS = TryInt(3, out var minv, "defaultMinSoakers") ? minv : 1;
                    var maxS = TryInt(4, out var maxv, "defaultMaxSoakers") ? maxv : 1;
                    fact.TowerFacts.Add(new FactTower(aid, r, minS, maxS, typeName));
                    break;
                }
                case "ForcedMarchComponent":
                {
                    var fwd = TryUInt(1, out var fv, "forwardStatusId") ? fv : 0u;
                    var bwd = TryUInt(2, out var bv, "backwardStatusId") ? bv : 0u;
                    var lft = TryUInt(3, out var lv, "leftStatusId") ? lv : 0u;
                    var rgt = TryUInt(4, out var rv, "rightStatusId") ? rv : 0u;
                    fact.KinematicsStatusFacts.Add(new FactKinematicsStatus("ForcedMarch", [fwd, bwd, lft, rgt], [], typeName));
                    break;
                }
                case "StayMoveComponent":
                {
                    var pyr = TryUInt(1, out var pv, "pyreticStatusId") ? pv : 0u;
                    var noMove = TryUInt(2, out var nv, "noMovementStatusId") ? nv : 0u;
                    var frz = TryUInt(3, out var fv, "freezingStatusId") ? fv : 0u;
                    var sids = new List<uint>(3);
                    var roles = new List<StayMoveRole>(3);
                    if (pyr != 0u) { sids.Add(pyr); roles.Add(StayMoveRole.Pyretic); }
                    if (noMove != 0u) { sids.Add(noMove); roles.Add(StayMoveRole.NoMovement); }
                    if (frz != 0u) { sids.Add(frz); roles.Add(StayMoveRole.Freezing); }
                    if (sids.Count > 0)
                        fact.KinematicsStatusFacts.Add(new FactKinematicsStatus("StayMove", sids.ToArray(), roles.ToArray(), typeName));
                    break;
                }
                case "MisdirectionComponent":
                {
                    if (TryUInt(1, out var sid, "statusId") && sid != 0u)
                        fact.KinematicsStatusFacts.Add(new FactKinematicsStatus("Misdirection", [sid], [], typeName));
                    break;
                }
                case "VoidzoneComponent":
                {
                    if (!TryFlt(1, out var r, "radiusYalms"))
                        break;
                    var oid = TryUInt(2, out var oidv, "entityDataId") ? oidv : 0u;
                    var aid = TryUInt(3, out var aidv, "dropActionId") ? aidv : 0u;
                    fact.VoidzoneFacts.Add(new FactVoidzone(r, aid, oid != 0u ? [oid] : [], typeName));
                    break;
                }
                case "CombatHintRule":
                {
                    if (oc.Initializer is null)
                        break;
                    var kind = string.Empty;
                    var aid = 0u;
                    var sid = 0u;
                    byte sev = 3;
                    var code = string.Empty;
                    foreach (var init in oc.Initializer.Expressions.OfType<AssignmentExpressionSyntax>())
                    {
                        var left = init.Left.ToString();
                        switch (left)
                        {
                            case "Kind":
                                kind = BmrAstParser.LastSegment(init.Right.ToString());
                                break;
                            case "ActionId":
                                TryEvalUInt(init.Right, table, owner, outer, out aid);
                                break;
                            case "StatusId":
                                TryEvalUInt(init.Right, table, owner, outer, out sid);
                                break;
                            case "Severity":
                                if (TryEvalUInt(init.Right, table, owner, outer, out var sevVal))
                                    sev = (byte)Math.Clamp(sevVal, 0u, 255u);
                                break;
                            case "HintCode":
                                TryEvalString(init.Right, table, owner, outer, out code);
                                break;
                        }
                    }
                    if (aid != 0u)
                        fact.AllReferencedUIntIds.Add(aid);
                    if (sid != 0u)
                        fact.AllReferencedUIntIds.Add(sid);
                    if (!string.IsNullOrEmpty(kind))
                        fact.CombatHintFacts.Add(new FactCombatHint(kind, aid, sid, sev, code, "CombatHintsComponent"));
                    break;
                }
            }
        }
    }

    private static void ExtractDirectDonutSectors(
        SyntaxNode node,
        string owner,
        string outer,
        ScriptSymbolTable table,
        Ae4StageFact fact)
    {
        foreach (var obj in node.DescendantNodes().OfType<ObjectCreationExpressionSyntax>())
        {
            if (BmrAstParser.LastSegment(obj.Type.ToString()) != "HazardSpec" || obj.Initializer is null)
                continue;

            var isDonutSector = false;
            float p1 = 0f, p2 = 0f, p3 = 0f;
            var hasP3 = false;
            foreach (var init in obj.Initializer.Expressions.OfType<AssignmentExpressionSyntax>())
            {
                var left = init.Left.ToString();
                switch (left)
                {
                    case "Shape":
                        isDonutSector = init.Right.ToString().EndsWith("DonutSector", StringComparison.Ordinal);
                        break;
                    case "Param1":
                        TryEvalFloat(init.Right, table, owner, outer, out p1);
                        break;
                    case "Param2":
                        TryEvalFloat(init.Right, table, owner, outer, out p2);
                        break;
                    case "Param3":
                        hasP3 = TryEvalFloat(init.Right, table, owner, outer, out p3);
                        break;
                }
            }
            if (isDonutSector && hasP3)
            {
                var line = obj.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                fact.DirectDonutSectors.Add(new FactDirectHazardSwap($"HazardSpec@{owner}:{line}", "DonutSector", p1, p2, p3));
            }
        }

        foreach (var inv in node.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (inv.Expression is not MemberAccessExpressionSyntax ma
                || ma.Name.Identifier.ValueText != "CreateDonutSector")
                continue;

            ExpressionSyntax? halfAngleExpr = null;
            ExpressionSyntax? innerExpr = null;
            ExpressionSyntax? outerExpr = null;
            foreach (var a in inv.ArgumentList.Arguments)
            {
                var nc = a.NameColon?.Name.Identifier.ValueText;
                if (nc is "halfAngleRadians") halfAngleExpr = a.Expression;
                else if (nc is "innerRadiusYalms") innerExpr = a.Expression;
                else if (nc is "outerRadiusYalms") outerExpr = a.Expression;
            }
            if (halfAngleExpr is null && inv.ArgumentList.Arguments.Count >= 5 && inv.ArgumentList.Arguments[4].NameColon is null)
                halfAngleExpr = inv.ArgumentList.Arguments[4].Expression;
            if (innerExpr is null && inv.ArgumentList.Arguments.Count >= 3 && inv.ArgumentList.Arguments[2].NameColon is null)
                innerExpr = inv.ArgumentList.Arguments[2].Expression;
            if (outerExpr is null && inv.ArgumentList.Arguments.Count >= 4 && inv.ArgumentList.Arguments[3].NameColon is null)
                outerExpr = inv.ArgumentList.Arguments[3].Expression;

            if (halfAngleExpr is not null && TryEvalFloat(halfAngleExpr, table, owner, outer, out var ha))
            {
                var iVal = innerExpr is not null && TryEvalFloat(innerExpr, table, owner, outer, out var iv) ? iv : 0f;
                var oVal = outerExpr is not null && TryEvalFloat(outerExpr, table, owner, outer, out var ov) ? ov : 0f;
                var line = inv.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                fact.DirectDonutSectors.Add(new FactDirectHazardSwap($"CreateDonutSector@{owner}:{line}", "DonutSector", oVal, iVal, ha));
            }
        }
    }

    private static void CollectUIntIds(
        SyntaxNode node,
        string owner,
        string outer,
        ScriptSymbolTable table,
        HashSet<uint> output)
    {
        foreach (var desc in node.DescendantNodes())
        {
            if (desc is LiteralExpressionSyntax lit && lit.IsKind(SyntaxKind.NumericLiteralExpression))
            {
                try
                {
                    var val = Convert.ToUInt64(lit.Token.Value, CultureInfo.InvariantCulture);
                    if (val > 0 && val <= uint.MaxValue)
                        output.Add((uint)val);
                }
                catch
                {
                    // Ignore non-integer literals (floats/doubles).
                }
            }
            else if (desc is MemberAccessExpressionSyntax ma)
            {
                var left = BmrAstParser.LastSegment(ma.Expression.ToString());
                var member = ma.Name.Identifier.ValueText;
                if (table.Enums.TryGetValue(left, out var dict) && dict.TryGetValue(member, out var ev) && ev != 0u)
                    output.Add(ev);
                else if (table.StaticMembers.TryGetValue($"{left}.{member}", out var sf)
                         && TryEvalUInt(sf, table, left, outer, out var sv) && sv != 0u)
                    output.Add(sv);
            }
            else if (desc is IdentifierNameSyntax id)
            {
                if (id.Parent is MemberAccessExpressionSyntax pma && pma.Name == id)
                    continue;
                if (table.TryGetMember(owner, outer, id.Identifier.ValueText, out var sf))
                {
                    foreach (var v in EvalUIntArray(sf, table, owner, outer))
                    {
                        if (v != 0u)
                            output.Add(v);
                    }
                }
            }
        }
    }

    private static void IndexClassMembers(ClassDeclarationSyntax cls, string ownerName, ScriptSymbolTable table)
    {
        foreach (var field in cls.Members.OfType<FieldDeclarationSyntax>())
        {
            if (!field.Modifiers.Any(m => m.IsKind(SyntaxKind.StaticKeyword) || m.IsKind(SyntaxKind.ConstKeyword)))
                continue;
            foreach (var v in field.Declaration.Variables)
            {
                if (v.Initializer is not null)
                    table.AddMember(ownerName, v.Identifier.ValueText, v.Initializer.Value);
            }
        }

        foreach (var prop in cls.Members.OfType<PropertyDeclarationSyntax>())
        {
            if (!prop.Modifiers.Any(m => m.IsKind(SyntaxKind.StaticKeyword)))
                continue;
            var expr = prop.ExpressionBody?.Expression ?? prop.Initializer?.Value;
            if (expr is null)
            {
                var getter = prop.AccessorList?.Accessors.FirstOrDefault(a => a.IsKind(SyntaxKind.GetAccessorDeclaration));
                if (getter?.ExpressionBody is not null)
                    expr = getter.ExpressionBody.Expression;
                else if (getter?.Body is { Statements.Count: 1 } b && b.Statements[0] is ReturnStatementSyntax ret)
                    expr = ret.Expression;
            }
            if (expr is not null)
                table.AddMember(ownerName, prop.Identifier.ValueText, expr);
        }
    }

    private static void PopulateEnum(EnumDeclarationSyntax en, Dictionary<string, uint> dict)
    {
        uint nextValue = 0u;
        foreach (var member in en.Members)
        {
            if (member.EqualsValue is not null)
            {
                if (member.EqualsValue.Value is LiteralExpressionSyntax lit && lit.IsKind(SyntaxKind.NumericLiteralExpression))
                {
                    try { nextValue = Convert.ToUInt32(lit.Token.Value, CultureInfo.InvariantCulture); }
                    catch { /* keep sequential */ }
                }
            }
            dict[member.Identifier.ValueText] = nextValue;
            unchecked { nextValue++; }
        }
    }

    private static string? FindEnclosingClassName(ClassDeclarationSyntax cls) =>
        cls.Ancestors().OfType<ClassDeclarationSyntax>().FirstOrDefault()?.Identifier.ValueText;

    private static uint[] EvalUIntArray(ExpressionSyntax expr, ScriptSymbolTable table, string owner, string outer, int depth = 0)
    {
        if (depth > MaxEvalDepth)
            return [];
        if (expr is IdentifierNameSyntax id && table.TryGetMember(owner, outer, id.Identifier.ValueText, out var f))
            return EvalUIntArray(f, table, owner, outer, depth + 1);
        if (BmrAstParser.TryGetCollectionElements(expr, out var items))
        {
            var res = new List<uint>(items.Count);
            foreach (var item in items)
            {
                if (TryEvalUInt(item, table, owner, outer, out var v) && v != 0u)
                    res.Add(v);
            }
            return res.Distinct().ToArray();
        }
        return TryEvalUInt(expr, table, owner, outer, out var single) && single != 0u ? [single] : [];
    }

    private static bool TryEvalVector2(ExpressionSyntax expr, ScriptSymbolTable table, string owner, string outer, out Vector2 result, int depth = 0)
    {
        result = Vector2.Zero;
        if (depth > MaxEvalDepth)
            return false;
        if (expr is ParenthesizedExpressionSyntax par)
            return TryEvalVector2(par.Expression, table, owner, outer, out result, depth + 1);
        if (expr is IdentifierNameSyntax id && table.TryGetMember(owner, outer, id.Identifier.ValueText, out var f))
            return TryEvalVector2(f, table, owner, outer, out result, depth + 1);
        if (expr is MemberAccessExpressionSyntax ma)
        {
            var left = BmrAstParser.LastSegment(ma.Expression.ToString());
            var member = ma.Name.Identifier.ValueText;
            if (left == "Vector2" && member == "Zero") { result = Vector2.Zero; return true; }
            if (table.StaticMembers.TryGetValue($"{left}.{member}", out var mf))
                return TryEvalVector2(mf, table, left, outer, out result, depth + 1);
        }
        if (expr is BinaryExpressionSyntax bin)
        {
            if (TryEvalVector2(bin.Left, table, owner, outer, out var l, depth + 1)
                && TryEvalVector2(bin.Right, table, owner, outer, out var r, depth + 1))
            {
                if (bin.IsKind(SyntaxKind.AddExpression)) { result = l + r; return true; }
                if (bin.IsKind(SyntaxKind.SubtractExpression)) { result = l - r; return true; }
            }
            return false;
        }
        if (expr is BaseObjectCreationExpressionSyntax obj && obj.ArgumentList is { Arguments.Count: >= 2 } al)
        {
            if (TryEvalFloat(al.Arguments[0].Expression, table, owner, outer, out var x, depth + 1)
                && TryEvalFloat(al.Arguments[1].Expression, table, owner, outer, out var z, depth + 1))
            {
                result = new Vector2(x, z);
                return true;
            }
        }
        return false;
    }

    private static bool TryEvalFloat(ExpressionSyntax expr, ScriptSymbolTable table, string owner, string outer, out float value, int depth = 0)
    {
        value = 0f;
        if (depth > MaxEvalDepth)
            return false;
        switch (expr)
        {
            case LiteralExpressionSyntax lit when lit.IsKind(SyntaxKind.NumericLiteralExpression):
                value = Convert.ToSingle(lit.Token.Value, CultureInfo.InvariantCulture);
                return true;
            case LiteralExpressionSyntax lit when lit.IsKind(SyntaxKind.DefaultLiteralExpression):
                value = 0f;
                return true;
            case DefaultExpressionSyntax:
                value = 0f;
                return true;
            case PrefixUnaryExpressionSyntax pu when pu.IsKind(SyntaxKind.UnaryMinusExpression):
                if (TryEvalFloat(pu.Operand, table, owner, outer, out var neg, depth + 1)) { value = -neg; return true; }
                return false;
            case PrefixUnaryExpressionSyntax pu when pu.IsKind(SyntaxKind.UnaryPlusExpression):
                return TryEvalFloat(pu.Operand, table, owner, outer, out value, depth + 1);
            case CastExpressionSyntax cast:
                return TryEvalFloat(cast.Expression, table, owner, outer, out value, depth + 1);
            case ParenthesizedExpressionSyntax par:
                return TryEvalFloat(par.Expression, table, owner, outer, out value, depth + 1);
            case IdentifierNameSyntax id:
                if (table.TryGetMember(owner, outer, id.Identifier.ValueText, out var f))
                    return TryEvalFloat(f, table, owner, outer, out value, depth + 1);
                return false;
            case MemberAccessExpressionSyntax ma:
            {
                var left = BmrAstParser.LastSegment(ma.Expression.ToString());
                var member = ma.Name.Identifier.ValueText;
                if (left is "MathF" or "Math")
                {
                    if (member == "PI") { value = MathF.PI; return true; }
                    if (member == "Tau") { value = MathF.Tau; return true; }
                }
                if (table.StaticMembers.TryGetValue($"{left}.{member}", out var mf))
                    return TryEvalFloat(mf, table, left, outer, out value, depth + 1);
                return false;
            }
            case BinaryExpressionSyntax bin:
                if (TryEvalFloat(bin.Left, table, owner, outer, out var l, depth + 1)
                    && TryEvalFloat(bin.Right, table, owner, outer, out var r, depth + 1))
                {
                    if (bin.IsKind(SyntaxKind.AddExpression)) { value = l + r; return true; }
                    if (bin.IsKind(SyntaxKind.SubtractExpression)) { value = l - r; return true; }
                    if (bin.IsKind(SyntaxKind.MultiplyExpression)) { value = l * r; return true; }
                    if (bin.IsKind(SyntaxKind.DivideExpression) && MathF.Abs(r) > 1e-6f) { value = l / r; return true; }
                }
                return false;
            default:
                return false;
        }
    }

    private static bool TryEvalInt(ExpressionSyntax expr, ScriptSymbolTable table, string owner, string outer, out int value, int depth = 0)
    {
        value = 0;
        if (TryEvalUInt(expr, table, owner, outer, out var u, depth))
        {
            value = unchecked((int)u);
            return true;
        }
        if (expr is PrefixUnaryExpressionSyntax pu && pu.IsKind(SyntaxKind.UnaryMinusExpression)
            && TryEvalUInt(pu.Operand, table, owner, outer, out var un, depth + 1))
        {
            value = -unchecked((int)un);
            return true;
        }
        return false;
    }

    private static bool TryEvalUInt(ExpressionSyntax expr, ScriptSymbolTable table, string owner, string outer, out uint value, int depth = 0)
    {
        value = 0u;
        if (depth > MaxEvalDepth)
            return false;
        switch (expr)
        {
            case LiteralExpressionSyntax lit when lit.IsKind(SyntaxKind.NumericLiteralExpression):
                try
                {
                    value = Convert.ToUInt32(lit.Token.Value, CultureInfo.InvariantCulture);
                    return true;
                }
                catch
                {
                    return false;
                }
            case CastExpressionSyntax cast:
                return TryEvalUInt(cast.Expression, table, owner, outer, out value, depth + 1);
            case ParenthesizedExpressionSyntax par:
                return TryEvalUInt(par.Expression, table, owner, outer, out value, depth + 1);
            case IdentifierNameSyntax id:
                if (table.TryGetMember(owner, outer, id.Identifier.ValueText, out var f))
                    return TryEvalUInt(f, table, owner, outer, out value, depth + 1);
                return false;
            case MemberAccessExpressionSyntax ma:
            {
                var left = BmrAstParser.LastSegment(ma.Expression.ToString());
                var member = ma.Name.Identifier.ValueText;
                if (table.Enums.TryGetValue(left, out var dict) && dict.TryGetValue(member, out value))
                    return true;
                if (table.StaticMembers.TryGetValue($"{left}.{member}", out var sf))
                    return TryEvalUInt(sf, table, left, outer, out value, depth + 1);
                return false;
            }
            case BinaryExpressionSyntax bin:
                if (TryEvalUInt(bin.Left, table, owner, outer, out var l, depth + 1)
                    && TryEvalUInt(bin.Right, table, owner, outer, out var r, depth + 1))
                {
                    if (bin.IsKind(SyntaxKind.AddExpression)) { value = unchecked(l + r); return true; }
                    if (bin.IsKind(SyntaxKind.SubtractExpression)) { value = unchecked(l - r); return true; }
                    if (bin.IsKind(SyntaxKind.BitwiseOrExpression)) { value = l | r; return true; }
                }
                return false;
            default:
                return false;
        }
    }

    private static bool TryEvalString(ExpressionSyntax expr, ScriptSymbolTable table, string owner, string outer, out string value, int depth = 0)
    {
        value = string.Empty;
        if (depth > MaxEvalDepth)
            return false;
        switch (expr)
        {
            case LiteralExpressionSyntax lit when lit.IsKind(SyntaxKind.StringLiteralExpression):
                value = lit.Token.ValueText;
                return true;
            case ParenthesizedExpressionSyntax par:
                return TryEvalString(par.Expression, table, owner, outer, out value, depth + 1);
            case IdentifierNameSyntax id:
                if (table.TryGetMember(owner, outer, id.Identifier.ValueText, out var f))
                    return TryEvalString(f, table, owner, outer, out value, depth + 1);
                return false;
            case MemberAccessExpressionSyntax ma:
            {
                var left = BmrAstParser.LastSegment(ma.Expression.ToString());
                var member = ma.Name.Identifier.ValueText;
                if (table.StaticMembers.TryGetValue($"{left}.{member}", out var sf))
                    return TryEvalString(sf, table, left, outer, out value, depth + 1);
                return false;
            }
            default:
                return false;
        }
    }
}
