using System.Numerics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AEAssist4.DutyDataGen.Bmr;

/// <summary>
/// 基于 Roslyn AST 从 BossModReborn 源码提取 Layer 1 规范化机制事实（<see cref="BmrBossFact"/>）。
/// 严格只输出参数真实解析成功的事实，绝不使用 fallback 猜测值。
/// </summary>
internal static class BmrFactExtractor
{
    private static readonly HashSet<string> VisualOnlyMethods = new(StringComparer.Ordinal)
    {
        "DrawArenaForeground",
        "DrawArenaBackground",
        "AddHints",
        "AddGlobalHints",
        "AddMovementHints"
    };

    private static readonly HashSet<string> ExcludedEnumNames = new(StringComparer.Ordinal)
    {
        "OID"
    };

    private static readonly HashSet<string> AoeCastLocationTypes = new(StringComparer.Ordinal)
    {
        "SimpleAOEs",
        "SimpleAOEGroups",
        "SimpleAOEGroupsByTimewindow",
        "ProximityAOEs"
    };

    private static readonly HashSet<string> AoeChargeTypes = new(StringComparer.Ordinal)
    {
        "ChargeAOEs",
        "SimpleChargeAOEGroups"
    };

    /// <summary>从 BMR Modules 目录提取全部 CFC 与 Foray 模块的规范化事实。</summary>
    public static (List<BmrBossFact> Cfc, List<BmrBossFact> Foray) ExtractCfcAndForayFacts(string modulesRoot)
    {
        var (entries, nsIndexes) = BmrAstParser.IndexDirectory(modulesRoot);
        var cfc = new List<BmrBossFact>();
        var foray = new List<BmrBossFact>();

        foreach (var entry in entries)
        {
            var effectiveIndex = BmrAstParser.BuildEffectiveScope(entry.Index, entry.Usings, nsIndexes, entry.Namespace);
            var fact = ExtractModuleFact(modulesRoot, entry with { Index = effectiveIndex });
            if (fact is null || fact.CfcId == 0u)
                continue;

            var probe = new BmrParsedModule
            {
                GroupType = fact.GroupType,
                GroupId = fact.CfcId,
                RelativePath = fact.RelativePath
            };
            if (BmrAstParser.IsForayModule(probe))
            {
                fact.CfcId = BmrAstParser.ResolveForayBucketId(fact.GroupType, fact.CfcId);
                foray.Add(fact);
            }
            else if (string.Equals(fact.GroupType, "CFC", StringComparison.Ordinal))
                cfc.Add(fact);
        }

        Comparison<BmrBossFact> cmp = static (a, b) =>
        {
            var c = a.CfcId.CompareTo(b.CfcId);
            return c != 0 ? c : StringComparer.Ordinal.Compare(a.BossClassName, b.BossClassName);
        };
        cfc.Sort(cmp);
        foray.Sort(cmp);
        return (cfc, foray);
    }

    /// <summary>从内存中的 BMR C# 源码片段提取事实（供单元测试使用）。</summary>
    public static List<BmrBossFact> ExtractFromSources(
        IEnumerable<(string FileName, string Source)> sources,
        string dutyKey = "synthetic",
        uint territoryId = 0u,
        uint cfcId = 0u)
    {
        var nsIndexes = new Dictionary<string, BmrAstParser.NamespaceIndex>(StringComparer.Ordinal);
        var entries = new List<BmrAstParser.IndexedModuleEntry>();
        foreach (var (fileName, source) in sources)
            BmrAstParser.IndexSourceText(source, fileName, nsIndexes, entries);

        var results = new List<BmrBossFact>();
        foreach (var entry in entries)
        {
            var effectiveIndex = BmrAstParser.BuildEffectiveScope(entry.Index, entry.Usings, nsIndexes, entry.Namespace);
            var fact = ExtractModuleFact(string.Empty, entry with { Index = effectiveIndex });
            if (fact is null)
                continue;
            fact.DutyKey = dutyKey;
            fact.TerritoryId = territoryId;
            if (fact.CfcId == 0u)
                fact.CfcId = cfcId;
            results.Add(fact);
        }
        return results;
    }

    private static BmrBossFact? ExtractModuleFact(string modulesRoot, BmrAstParser.IndexedModuleEntry entry)
    {
        var cls = entry.ClassDecl;
        var index = entry.Index;
        var attr = entry.ModuleInfoAttr;
        var rel = string.IsNullOrEmpty(modulesRoot)
            ? entry.File.Replace('\\', '/')
            : Path.GetRelativePath(modulesRoot, entry.File).Replace('\\', '/');

        var groupType = string.Empty;
        uint groupId = 0u;
        uint primaryOid = 0u;
        string? statesTypeName = null;

        if (attr.ArgumentList is not null)
        {
            foreach (var arg in attr.ArgumentList.Arguments)
            {
                if (arg.NameEquals is null)
                    continue;
                var prop = arg.NameEquals.Name.Identifier.ValueText;
                switch (prop)
                {
                    case "GroupType":
                        groupType = BmrAstParser.LastSegment(arg.Expression.ToString());
                        break;
                    case "GroupID":
                        BmrAstParser.TryEvalUInt(arg.Expression, index, cls.Identifier.ValueText, out groupId);
                        break;
                    case "PrimaryActorOID":
                        BmrAstParser.TryEvalUInt(arg.Expression, index, cls.Identifier.ValueText, out primaryOid);
                        break;
                    case "StatesType":
                        if (arg.Expression is TypeOfExpressionSyntax toe)
                            statesTypeName = BmrAstParser.LastSegment(toe.Type.ToString());
                        break;
                }
            }
        }

        if (primaryOid == 0u && index.Enums.TryGetValue("OID", out var oids))
        {
            if (oids.TryGetValue("Boss", out var bossOid))
                primaryOid = bossOid;
            else if (oids.TryGetValue(StripPrefixDigits(cls.Identifier.ValueText), out var namedOid))
                primaryOid = namedOid;
            else
            {
                foreach (var kv in oids)
                {
                    if (!string.Equals(kv.Key, "Helper", StringComparison.OrdinalIgnoreCase) && kv.Value != 0u)
                    {
                        primaryOid = kv.Value;
                        break;
                    }
                }
            }
        }

        var arenaSpec = BmrAstParser.ParseModuleArena(cls, index);
        var clsText = cls.ToString();
        if (clsText.Contains("Arena.Bounds", StringComparison.Ordinal))
            arenaSpec.IsDynamic = true;

        var fact = new BmrBossFact
        {
            BossClassName = cls.Identifier.ValueText,
            Namespace = entry.Namespace,
            RelativePath = rel,
            GroupType = groupType,
            CfcId = groupId,
            PrimaryActorOid = primaryOid,
            Arena = new FactArena(
                arenaSpec.IsSimpleBossModule,
                arenaSpec.ArenaResolved,
                arenaSpec.CenterResolved,
                arenaSpec.Kind,
                arenaSpec.CenterXZ,
                arenaSpec.HalfWidthOrRadius,
                arenaSpec.HalfLength,
                arenaSpec.RotationRad,
                arenaSpec.IsDynamic)
        };

        // Locate states class (walking StateMachineBuilder inheritance hierarchy) and active components.
        statesTypeName ??= $"{fact.BossClassName}States";
        var activeCompNames = new List<string>();
        if (index.Classes.TryGetValue(statesTypeName, out var statesCls))
        {
            var visitedStates = new HashSet<string>(StringComparer.Ordinal);
            ClassDeclarationSyntax? curStates = statesCls;
            while (curStates is not null && visitedStates.Add(curStates.Identifier.ValueText))
            {
                ExtractSecondaryBossOids(curStates, index, fact);
                foreach (var inv in curStates.DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    if (inv.Expression is MemberAccessExpressionSyntax ma
                        && ma.Name is GenericNameSyntax gn
                        && gn.Identifier.ValueText is "ActivateOnEnter" or "ActivateOnEnterOr" or "ActivateOnEnterIf"
                        && gn.TypeArgumentList.Arguments.Count > 0)
                    {
                        activeCompNames.Add(BmrAstParser.LastSegment(gn.TypeArgumentList.Arguments[0].ToString()));
                    }
                }
                var sb = curStates.BaseList?.Types.FirstOrDefault();
                var sbName = sb is null ? string.Empty : BmrAstParser.StripGenericArgs(BmrAstParser.LastSegment(sb.Type.ToString()));
                if (string.IsNullOrEmpty(sbName) || sbName == "StateMachineBuilder")
                    break;
                curStates = index.Classes.GetValueOrDefault(sbName);
            }
        }
        else
        {
            var sameFile = cls.SyntaxTree.GetCompilationUnitRoot().DescendantNodes().OfType<ClassDeclarationSyntax>();
            foreach (var c in sameFile)
            {
                if (ReferenceEquals(c, cls) || c.BaseList is null)
                    continue;
                var bt = c.BaseList.Types.FirstOrDefault()?.Type.ToString() ?? string.Empty;
                if (bt.Contains("Components.", StringComparison.Ordinal) || bt.Contains("BossComponent", StringComparison.Ordinal))
                    activeCompNames.Add(c.Identifier.ValueText);
            }
        }

        // Also scan module class body for secondary boss OID checks (e.g., Enemies((uint)OID.X)).
        ExtractSecondaryBossOidsFromModule(cls, index, fact);

        // Collect active IDs from module body (excluding visual-only methods).
        CollectActiveMechanicIds(cls, index, fact);

        // Parse each active component.
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var compName in activeCompNames)
        {
            if (!seen.Add(compName))
                continue;
            if (!index.Classes.TryGetValue(compName, out var compCls))
                continue;

            CollectActiveMechanicIds(compCls, index, fact);
            CollectMapEffectIndices(compCls, fact);
            ExtractComponentFacts(compCls, index, fact);
        }

        // Also check module-level OnMapEffect if any.
        CollectMapEffectIndices(cls, fact);

        // Ensure secondary OIDs never include PrimaryActorOid or OID.Helper.
        fact.SecondaryBossOids.Remove(0u);
        fact.SecondaryBossOids.Remove(primaryOid);
        if (index.Enums.TryGetValue("OID", out var oidMap) && oidMap.TryGetValue("Helper", out var helperOid))
            fact.SecondaryBossOids.Remove(helperOid);

        return fact;
    }

    private static void ExtractSecondaryBossOids(ClassDeclarationSyntax statesCls, BmrAstParser.NamespaceIndex index, BmrBossFact fact)
    {
        if (!index.Enums.TryGetValue("OID", out var oids))
            return;

        // Inspect Raw.Update lambdas and Death/AllDeadOrDestroyed checks inside *States.
        var text = statesCls.ToString();
        if (!text.Contains("Raw.Update", StringComparison.Ordinal)
            && !text.Contains("AllDeadOrDestroyed", StringComparison.Ordinal)
            && !text.Contains("IsDeadOrDestroyed", StringComparison.Ordinal))
        {
            return;
        }

        foreach (var inv in statesCls.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            var invName = inv.Expression switch
            {
                IdentifierNameSyntax id => id.Identifier.ValueText,
                MemberAccessExpressionSyntax ma => ma.Name.Identifier.ValueText,
                _ => string.Empty
            };
            if (invName is not ("Enemies" or "Check" or "AllDeadOrDestroyed" or "IsDeadOrDestroyed" or "FindActor" or "Condition"))
                continue;

            foreach (var ma in inv.ArgumentList.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
            {
                if (ma.Expression.ToString().EndsWith("OID", StringComparison.Ordinal)
                    && oids.TryGetValue(ma.Name.Identifier.ValueText, out var val)
                    && val != 0u)
                {
                    fact.SecondaryBossOids.Add(val);
                }
            }
        }

        foreach (var assign in statesCls.DescendantNodes().OfType<AssignmentExpressionSyntax>())
        {
            if (!assign.Left.ToString().Contains("Raw.Update", StringComparison.Ordinal))
                continue;
            foreach (var ma in assign.Right.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
            {
                if (ma.Expression.ToString().EndsWith("OID", StringComparison.Ordinal)
                    && oids.TryGetValue(ma.Name.Identifier.ValueText, out var val)
                    && val != 0u)
                {
                    fact.SecondaryBossOids.Add(val);
                }
            }
        }
    }

    private static void ExtractSecondaryBossOidsFromModule(ClassDeclarationSyntax cls, BmrAstParser.NamespaceIndex index, BmrBossFact fact)
    {
        if (!index.Enums.TryGetValue("OID", out var oids))
            return;

        foreach (var inv in cls.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            var invName = inv.Expression switch
            {
                IdentifierNameSyntax id => id.Identifier.ValueText,
                MemberAccessExpressionSyntax ma => ma.Name.Identifier.ValueText,
                _ => string.Empty
            };
            if (invName is not ("Enemies" or "Check" or "AllDeadOrDestroyed" or "IsDeadOrDestroyed"))
                continue;

            var parentText = inv.Parent?.ToString() ?? string.Empty;
            var isDeathOrTargetCheck = parentText.Contains("Dead", StringComparison.Ordinal)
                                       || parentText.Contains("Destroy", StringComparison.Ordinal)
                                       || inv.Ancestors().OfType<MethodDeclarationSyntax>()
                                           .Any(m => m.Identifier.ValueText is "Update" or "CheckPull");
            if (!isDeathOrTargetCheck)
                continue;

            foreach (var ma in inv.ArgumentList.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
            {
                if (ma.Expression.ToString().EndsWith("OID", StringComparison.Ordinal)
                    && oids.TryGetValue(ma.Name.Identifier.ValueText, out var val)
                    && val != 0u)
                {
                    fact.SecondaryBossOids.Add(val);
                }
            }
        }
    }

    private static void CollectActiveMechanicIds(ClassDeclarationSyntax cls, BmrAstParser.NamespaceIndex index, BmrBossFact fact)
    {
        foreach (var node in cls.DescendantNodes())
        {
            if (node is MemberAccessExpressionSyntax ma)
            {
                if (IsInsideVisualOnlyMethod(ma, cls))
                    continue;

                var enumName = BmrAstParser.LastSegment(ma.Expression.ToString());
                if (ExcludedEnumNames.Contains(enumName))
                    continue;

                var memberName = ma.Name.Identifier.ValueText;
                if (enumName is "AID" && memberName.StartsWith("AutoAttack", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (!index.Enums.TryGetValue(enumName, out var dict) || !dict.TryGetValue(memberName, out var val) || val == 0u)
                    continue;

                switch (enumName)
                {
                    case "AID":
                        fact.ActionIds.Add(val);
                        break;
                    case "SID":
                        fact.StatusIds.Add(val);
                        break;
                    case "IconID":
                        fact.IconIds.Add(val);
                        break;
                    case "TetherID":
                        fact.TetherIds.Add(val);
                        break;
                }
            }
            else if (node is IdentifierNameSyntax id)
            {
                if (IsInsideVisualOnlyMethod(id, cls))
                    continue;
                if (id.Parent is MemberAccessExpressionSyntax parentMa && parentMa.Name == id)
                    continue;
                if (!index.TryGetStaticMember(cls.Identifier.ValueText, fact.BossClassName, id.Identifier.ValueText, out var sf))
                    continue;
                // Follow static field/property references to enum arrays or single IDs inside active components.
                var arr = BmrAstParser.EvalUIntArray(sf, index, cls.Identifier.ValueText, fact.BossClassName);
                if (arr.Length == 0)
                    continue;
                var sfText = sf.ToString();
                if (sfText.Contains("AID.", StringComparison.Ordinal) && !sfText.Contains("AutoAttack", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var v in arr) fact.ActionIds.Add(v);
                }
                else if (sfText.Contains("SID.", StringComparison.Ordinal))
                {
                    foreach (var v in arr) fact.StatusIds.Add(v);
                }
                else if (sfText.Contains("IconID.", StringComparison.Ordinal))
                {
                    foreach (var v in arr) fact.IconIds.Add(v);
                }
                else if (sfText.Contains("TetherID.", StringComparison.Ordinal))
                {
                    foreach (var v in arr) fact.TetherIds.Add(v);
                }
            }
        }
    }

    private static void CollectMapEffectIndices(ClassDeclarationSyntax cls, BmrBossFact fact)
    {
        var method = cls.Members.OfType<MethodDeclarationSyntax>()
            .FirstOrDefault(m => m.Identifier.ValueText == "OnMapEffect");
        if (method is null || method.ParameterList.Parameters.Count == 0)
            return;

        var indexParam = method.ParameterList.Parameters[0].Identifier.ValueText;
        foreach (var sw in method.DescendantNodes().OfType<SwitchStatementSyntax>())
        {
            if (sw.Expression.ToString() != indexParam)
                continue;
            foreach (var section in sw.Sections)
            {
                foreach (var label in section.Labels.OfType<CaseSwitchLabelSyntax>())
                {
                    if (label.Value is LiteralExpressionSyntax lit && lit.IsKind(SyntaxKind.NumericLiteralExpression))
                        fact.MapEffectIndices.Add(Convert.ToInt32(lit.Token.Value));
                }
            }
        }
    }

    private static bool IsInsideVisualOnlyMethod(SyntaxNode node, ClassDeclarationSyntax boundary)
    {
        for (var cur = node.Parent; cur is not null && cur != boundary; cur = cur.Parent)
        {
            if (cur is MethodDeclarationSyntax m && VisualOnlyMethods.Contains(m.Identifier.ValueText))
                return true;
        }
        return false;
    }

    private static void ExtractComponentFacts(ClassDeclarationSyntax cls, BmrAstParser.NamespaceIndex index, BmrBossFact fact)
    {
        var compName = cls.Identifier.ValueText;
        var (baseName, args, paramBindings) = BmrAstParser.ResolveComponentBase(cls, index);
        if (string.IsNullOrEmpty(baseName))
            return;

        var a = args?.Arguments;

        ExpressionSyntax? Bind(ExpressionSyntax? e) => BmrAstParser.SubstituteParam(e, paramBindings);

        ExpressionSyntax? Arg(int idx, params string[] names)
        {
            if (a is null) return null;
            foreach (var item in a.Value)
            {
                if (item.NameColon is not null)
                {
                    var n = item.NameColon.Name.Identifier.ValueText;
                    foreach (var target in names)
                    {
                        if (string.Equals(n, target, StringComparison.OrdinalIgnoreCase))
                            return Bind(item.Expression);
                    }
                }
            }
            return idx < a.Value.Count && a.Value[idx].NameColon is null ? Bind(a.Value[idx].Expression) : null;
        }

        uint[] Aids(int idx, params string[] names)
        {
            var e = Arg(idx, names);
            return e is null ? [] : BmrAstParser.EvalUIntArray(e, index, compName, fact.BossClassName);
        }

        bool TryFlt(int idx, out float val, params string[] names)
        {
            val = 0f;
            var e = Arg(idx, names);
            return e is not null && BmrAstParser.TryEvalFloat(e, index, compName, out val) && float.IsFinite(val);
        }

        bool TryInt(int idx, out int val, params string[] names)
        {
            val = 0;
            var e = Arg(idx, names);
            return e is not null && BmrAstParser.TryEvalInt(e, index, compName, out val);
        }

        bool TryShape(int idx, out BmrAoeShape shape, params string[] names)
        {
            shape = default;
            var e = Arg(idx, names);
            return e is not null && BmrAstParser.TryEvalShape(e, index, compName, out shape) && !shape.IsFallback;
        }

        if (AoeCastLocationTypes.Contains(baseName))
        {
            var aids = Aids(1, "aid", "aids", "actionID");
            if (aids.Length == 0 || !TryShape(2, out var sh, "shape", "radius", "aoe"))
                return;
            foreach (var aid in aids)
            {
                fact.AoeFacts.Add(new FactAoe(
                    aid, baseName, ExpectCastLocation: !sh.IsCharge, OriginSource: sh.IsCharge ? "SourceActor" : "CastLocation",
                    sh.Kind, sh.Param1, sh.Param2, sh.Param3, sh.IsCharge, compName));
            }
            return;
        }

        if (AoeChargeTypes.Contains(baseName))
        {
            var aids = Aids(1, "aid", "aids");
            if (aids.Length == 0 || !TryFlt(2, out var halfW, "halfWidth", "width"))
                return;
            foreach (var aid in aids)
            {
                fact.AoeFacts.Add(new FactAoe(
                    aid, baseName, ExpectCastLocation: false, OriginSource: "SourceActor",
                    "Rect", 20f, MathF.Max(0.25f, halfW), 0f, IsCharge: true, compName));
            }
            return;
        }

        switch (baseName)
        {
            case "Cleave":
            {
                var aids = Aids(1, "aid");
                if (aids.Length == 0 || !TryShape(2, out var sh, "shape", "radius"))
                    return;
                foreach (var aid in aids)
                {
                    fact.AoeFacts.Add(new FactAoe(
                        aid, baseName, ExpectCastLocation: false, OriginSource: "SourceActor",
                        sh.Kind, sh.Param1, sh.Param2, sh.Param3, IsCharge: false, compName));
                }
                break;
            }
            case "SpreadFromCastTargets":
            {
                var aids = Aids(1, "aid");
                if (aids.Length == 0 || !TryFlt(2, out var r, "radius"))
                    return;
                foreach (var aid in aids)
                    fact.SpreadStackFacts.Add(new FactSpreadStack("SpreadFromCast", aid, 0u, r, 0f, 0f, compName));
                break;
            }
            case "SpreadFromIcon":
            {
                var icons = Aids(1, "spreadIcon", "iconID", "icon");
                var aids = Aids(2, "aid");
                if (icons.Length == 0 || !TryFlt(3, out var r, "radius"))
                    return;
                var aid = aids.Length > 0 ? aids[0] : 0u;
                foreach (var icon in icons)
                    fact.SpreadStackFacts.Add(new FactSpreadStack("SpreadFromIcon", aid, icon, r, 0f, 0f, compName));
                break;
            }
            case "StackWithCastTargets":
            case "DonutStack":
            {
                var aids = Aids(1, "aid");
                if (aids.Length == 0 || !TryFlt(2, out var outer, "radius", "outerRadius"))
                    return;
                var inner = baseName == "DonutStack" && TryFlt(3, out var iv, "innerRadius") ? iv : 0f;
                foreach (var aid in aids)
                    fact.SpreadStackFacts.Add(new FactSpreadStack("StackWithCast", aid, 0u, outer, inner, 0f, compName));
                break;
            }
            case "StackWithIcon":
            {
                var icons = Aids(1, "stackIcon", "iconID", "icon");
                var aids = Aids(2, "aid");
                if (icons.Length == 0 || !TryFlt(3, out var r, "radius"))
                    return;
                var aid = aids.Length > 0 ? aids[0] : 0u;
                foreach (var icon in icons)
                    fact.SpreadStackFacts.Add(new FactSpreadStack("StackWithIcon", aid, icon, r, 0f, 0f, compName));
                break;
            }
            case "LineStack":
            {
                var icons = Aids(1, "iconID", "icon");
                var aids = Aids(2, "aid", "aidResolve");
                if (aids.Length == 0 && icons.Length == 0)
                    return;
                var range = TryFlt(4, out var rg, "range") ? rg : 0f;
                var hw = TryFlt(5, out var h, "halfWidth") ? h : 0f;
                if (range <= 0f && hw <= 0f)
                    return;
                fact.SpreadStackFacts.Add(new FactSpreadStack(
                    "LineStack",
                    aids.Length > 0 ? aids[0] : 0u,
                    icons.Length > 0 ? icons[0] : 0u,
                    range, 0f, hw, compName));
                break;
            }
            case "BaitAwayCast":
            {
                var aids = Aids(1, "aid");
                if (aids.Length == 0 || !TryShape(2, out var sh, "shape", "radius"))
                    return;
                foreach (var aid in aids)
                    fact.SpreadStackFacts.Add(new FactSpreadStack("BaitAway", aid, 0u, sh.Param1, 0f, sh.Param2, compName));
                break;
            }
            case "BaitAwayIcon":
            case "BaitAwayIconMulti":
            {
                if (!TryShape(1, out var sh, "shape", "radius"))
                    return;
                var icons = Aids(2, "iconID", "icon");
                var aids = Aids(3, "aid");
                if (icons.Length == 0 && aids.Length == 0)
                    return;
                fact.SpreadStackFacts.Add(new FactSpreadStack(
                    "BaitAway",
                    aids.Length > 0 ? aids[0] : 0u,
                    icons.Length > 0 ? icons[0] : 0u,
                    sh.Param1, 0f, sh.Param2, compName));
                break;
            }
            case "CastSharedTankbuster":
            {
                var aids = Aids(1, "aid");
                if (aids.Length == 0 || !TryFlt(2, out var r, "radius"))
                    return;
                foreach (var aid in aids)
                    fact.SpreadStackFacts.Add(new FactSpreadStack("SharedTankbuster", aid, 0u, r, 0f, 0f, compName));
                break;
            }
            case "IconSharedTankbuster":
            {
                var icons = Aids(1, "iconID", "icon");
                var aids = Aids(2, "aid");
                if ((icons.Length == 0 && aids.Length == 0) || !TryFlt(3, out var r, "radius"))
                    return;
                fact.SpreadStackFacts.Add(new FactSpreadStack(
                    "SharedTankbuster",
                    aids.Length > 0 ? aids[0] : 0u,
                    icons.Length > 0 ? icons[0] : 0u,
                    r, 0f, 0f, compName));
                break;
            }
            case "SimpleKnockbacks":
            case "SimpleKnockbackGroups":
            {
                var aids = Aids(1, "aid", "aids");
                if (aids.Length == 0 || !TryFlt(2, out var dist, "distance"))
                    return;
                var kindTxt = Arg(6, "kind")?.ToString() ?? string.Empty;
                var isDrawIn = kindTxt.Contains("TowardsOrigin", StringComparison.Ordinal) || kindTxt.Contains("DirBackward", StringComparison.Ordinal);
                var isDir = kindTxt.Contains("Dir", StringComparison.Ordinal);
                var ignoreImm = Arg(3, "ignoreImmunes")?.ToString().Contains("true", StringComparison.OrdinalIgnoreCase) == true;
                foreach (var aid in aids)
                    fact.KnockbackFacts.Add(new FactKnockback(aid, dist, IsRadial: !isDir, isDrawIn, ignoreImm, compName));
                break;
            }
            case "CastGaze":
            case "CastGazes":
            {
                var aids = Aids(1, "aid", "aids");
                var inverted = Arg(2, "inverted")?.ToString().Contains("true", StringComparison.OrdinalIgnoreCase) == true;
                foreach (var aid in aids)
                    fact.GazeFacts.Add(new FactGaze(aid, inverted, compName));
                break;
            }
            case "CastTowers":
            case "CastTowersOpenWorld":
            {
                var aids = Aids(1, "aid");
                if (aids.Length == 0 || !TryFlt(2, out var r, "radius"))
                    return;
                var minS = TryInt(3, out var minVal, "minSoakers") ? Math.Max(1, minVal) : 1;
                var maxS = TryInt(4, out var maxVal, "maxSoakers") ? Math.Max(1, maxVal) : minS;
                foreach (var aid in aids)
                    fact.TowerFacts.Add(new FactTower(aid, r, minS, maxS, compName));
                break;
            }
            case "StatusDrivenForcedMarch":
            {
                // Real BMR ctor: (module, duration, statusForward, statusBackward, statusLeft, statusRight, ...)
                var fwd = Aids(2, "statusForward");
                var bwd = Aids(3, "statusBackward");
                var lft = Aids(4, "statusLeft");
                var rgt = Aids(5, "statusRight");
                var sids = new[]
                {
                    fwd.Length > 0 ? fwd[0] : 0u,
                    bwd.Length > 0 ? bwd[0] : 0u,
                    lft.Length > 0 ? lft[0] : 0u,
                    rgt.Length > 0 ? rgt[0] : 0u
                };
                if (sids.All(s => s == 0u))
                    return;
                fact.KinematicsStatusFacts.Add(new FactKinematicsStatus("ForcedMarch", sids, [], compName));
                break;
            }
            case "StayMove":
            {
                ExtractStayMoveFact(cls, index, fact, compName);
                break;
            }
            case "TemporaryMisdirection":
            {
                // Real BMR ctor: TemporaryMisdirection(BossModule module, uint aid, string hint = ...)
                // Always tracks status IDs 1422, 2936, 3694, 3909.
                fact.KinematicsStatusFacts.Add(new FactKinematicsStatus("Misdirection", [1422u, 2936u, 3694u, 3909u], [], compName));
                break;
            }
            case "ThinIce":
            {
                var sids = CollectSids(cls, index);
                if (sids.Length == 0)
                    return;
                fact.KinematicsStatusFacts.Add(new FactKinematicsStatus("ThinIce", sids, [], compName));
                break;
            }
            case "Voidzone":
            case "VoidzoneAtCastTarget":
            case "VoidzoneAtCastTargetGroup":
            case "PersistentInvertibleVoidzone":
            case "PersistentInvertibleVoidzoneByCast":
            {
                if (!TryFlt(1, out var r, "radius"))
                    return;
                var aids = baseName.Contains("Cast", StringComparison.Ordinal) ? Aids(2, "aid", "aids") : [];
                var oids = CollectOids(cls, index);
                fact.VoidzoneFacts.Add(new FactVoidzone(r, aids.Length > 0 ? aids[0] : 0u, oids, compName));
                break;
            }
        }
    }

    private static void ExtractStayMoveFact(ClassDeclarationSyntax cls, BmrAstParser.NamespaceIndex index, BmrBossFact fact, string compName)
    {
        var dedup = ExtractStayMovePairs(cls, index);
        if (dedup.Length == 0)
            return;

        fact.KinematicsStatusFacts.Add(new FactKinematicsStatus(
            "StayMove",
            dedup.Select(d => d.StatusId).ToArray(),
            dedup.Select(d => d.Role).ToArray(),
            compName));
    }

    /// <summary>从 BMR StayMove 子类提取每个 SID 到 Requirement.Stay / Stay2 / Move 语义角色的精确映射。</summary>
    internal static (uint StatusId, StayMoveRole Role)[] ExtractStayMovePairs(ClassDeclarationSyntax cls, BmrAstParser.NamespaceIndex index)
    {
        if (!index.Enums.TryGetValue("SID", out var sidEnum))
            return [];

        var pairs = new List<(uint Sid, StayMoveRole Role)>();
        var onGain = cls.Members.OfType<MethodDeclarationSyntax>()
            .FirstOrDefault(m => m.Identifier.ValueText == "OnStatusGain");

        if (onGain?.Body is not null)
        {
            foreach (var sw in onGain.Body.DescendantNodes().OfType<SwitchStatementSyntax>())
            {
                foreach (var section in sw.Sections)
                {
                    var role = DetectStayMoveRole(section.Statements.ToString());
                    if (role == StayMoveRole.Unknown)
                        continue;
                    foreach (var label in section.Labels.OfType<CaseSwitchLabelSyntax>())
                    {
                        foreach (var sid in ResolveSidsInNode(label.Value, sidEnum))
                            pairs.Add((sid, role));
                    }
                }
            }

            foreach (var ifs in onGain.Body.DescendantNodes().OfType<IfStatementSyntax>())
            {
                var role = DetectStayMoveRole(ifs.Statement.ToString());
                if (role == StayMoveRole.Unknown)
                    continue;
                foreach (var sid in ResolveSidsInNode(ifs.Condition, sidEnum))
                    pairs.Add((sid, role));
            }
        }

        if (pairs.Count == 0)
        {
            var fallbackSids = CollectSids(cls, index);
            if (fallbackSids.Length == 0)
                return [];
            var wholeRole = DetectStayMoveRole(cls.ToString());
            foreach (var s in fallbackSids)
                pairs.Add((s, wholeRole));
        }

        return pairs
            .Where(p => p.Sid != 0u)
            .GroupBy(p => p.Sid)
            .Select(g => (StatusId: g.Key, Role: g.Select(x => x.Role).FirstOrDefault(r => r != StayMoveRole.Unknown)))
            .ToArray();
    }

    private static StayMoveRole DetectStayMoveRole(string text)
    {
        if (text.Contains("Requirement.Stay2", StringComparison.Ordinal))
            return StayMoveRole.NoMovement;
        if (text.Contains("Requirement.Move", StringComparison.Ordinal))
            return StayMoveRole.Freezing;
        if (text.Contains("Requirement.Stay", StringComparison.Ordinal))
            return StayMoveRole.Pyretic;
        return StayMoveRole.Unknown;
    }

    private static IEnumerable<uint> ResolveSidsInNode(SyntaxNode node, Dictionary<string, uint> sidEnum)
    {
        foreach (var ma in node.DescendantNodesAndSelf().OfType<MemberAccessExpressionSyntax>())
        {
            if (ma.Expression.ToString().EndsWith("SID", StringComparison.Ordinal)
                && sidEnum.TryGetValue(ma.Name.Identifier.ValueText, out var val)
                && val != 0u)
            {
                yield return val;
            }
        }
    }

    private static uint[] CollectSids(SyntaxNode node, BmrAstParser.NamespaceIndex index)
    {
        if (!index.Enums.TryGetValue("SID", out var dict))
            return [];
        var list = new List<uint>();
        foreach (var ma in node.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
        {
            if (ma.Expression.ToString().EndsWith("SID", StringComparison.Ordinal)
                && dict.TryGetValue(ma.Name.Identifier.ValueText, out var val)
                && val != 0u)
            {
                list.Add(val);
            }
        }
        return list.Distinct().ToArray();
    }

    private static uint[] CollectOids(SyntaxNode node, BmrAstParser.NamespaceIndex index)
    {
        if (!index.Enums.TryGetValue("OID", out var dict))
            return [];
        var list = new List<uint>();
        foreach (var ma in node.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
        {
            if (ma.Expression.ToString().EndsWith("OID", StringComparison.Ordinal)
                && dict.TryGetValue(ma.Name.Identifier.ValueText, out var val)
                && val != 0u)
            {
                list.Add(val);
            }
        }
        return list.Distinct().ToArray();
    }

    private static string StripPrefixDigits(string className)
    {
        if (className.Length > 1 && className[0] is 'D' or 'T' or 'R' or 'M' or 'A' or 'V' or 'C' or 'P')
        {
            var j = 1;
            while (j < className.Length && char.IsDigit(className[j])) j++;
            if (j > 1)
                return className[j..];
        }
        return className;
    }
}
