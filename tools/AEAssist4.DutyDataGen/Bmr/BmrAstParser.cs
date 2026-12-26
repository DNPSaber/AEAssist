using System.Globalization;
using System.Numerics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AEAssist4.DutyDataGen.Bmr;

/// <summary>
/// Roslyn CSharpSyntaxTree-based parser for BossModReborn boss modules.
/// Indexes enums and classes per namespace so multi-file encounters resolve accurately,
/// filters strictly to <c>GroupType == BossModuleInfo.GroupType.CFC</c>, and emits
/// structured custom-logic flags whenever a component or module uses untranslated behavior.
/// </summary>
internal sealed class BmrAstParser
{
    private static readonly CSharpParseOptions ParseOptions =
        CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest);

    private static readonly HashSet<string> ForayGroupTypes = new(StringComparer.Ordinal)
    {
        "BaldesionArsenal",
        "EurekaNM",
        "CastrumLacusLitore",
        "TheDalriada",
        "CriticalEngagement",
        "BozjaDuel",
        "ForayFATE",
        "CrucibleOfTheUnbroken",
        "TheForkedTowerBlood",
        "TheForkedTowerMagicNormal",
        "TheForkedTowerMagicExtreme",
        "MaskedCarnivale"
    };

    private const int MaxEvalDepth = 16;

    internal sealed class NamespaceIndex
    {
        public Dictionary<string, Dictionary<string, uint>> Enums { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, ClassDeclarationSyntax> Classes { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, string> ClassFiles { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, ExpressionSyntax> StaticFields { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, string> StaticFieldTypes { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, HashSet<string>> UnqualifiedOwners { get; } = new(StringComparer.Ordinal);

        public void AddStaticMember(string ownerType, string memberName, ExpressionSyntax expr, string? declaredType = null)
        {
            var qualified = $"{ownerType}.{memberName}";
            StaticFields.TryAdd(qualified, expr);
            if (!string.IsNullOrWhiteSpace(declaredType))
                StaticFieldTypes.TryAdd(qualified, declaredType);
            if (!UnqualifiedOwners.TryGetValue(memberName, out var owners))
            {
                owners = new HashSet<string>(StringComparer.Ordinal);
                UnqualifiedOwners[memberName] = owners;
            }
            owners.Add(ownerType);
            if (owners.Count == 1)
            {
                StaticFields.TryAdd(memberName, expr);
                if (!string.IsNullOrWhiteSpace(declaredType))
                    StaticFieldTypes.TryAdd(memberName, declaredType);
            }
            else
            {
                StaticFields.Remove(memberName);
                StaticFieldTypes.Remove(memberName);
            }
        }

        public bool TryGetStaticMember(string? ownerType, string? moduleClass, string memberName, out ExpressionSyntax expr) =>
            TryGetStaticMemberWithType(ownerType, moduleClass, memberName, out expr, out _);

        public bool TryGetStaticMemberWithType(
            string? ownerType,
            string? moduleClass,
            string memberName,
            out ExpressionSyntax expr,
            out string? declaredType)
        {
            if (!string.IsNullOrEmpty(ownerType))
            {
                var key = $"{ownerType}.{memberName}";
                if (StaticFields.TryGetValue(key, out expr!))
                {
                    declaredType = StaticFieldTypes.GetValueOrDefault(key);
                    return true;
                }
            }
            if (!string.IsNullOrEmpty(moduleClass))
            {
                var key = $"{moduleClass}.{memberName}";
                if (StaticFields.TryGetValue(key, out expr!))
                {
                    declaredType = StaticFieldTypes.GetValueOrDefault(key);
                    return true;
                }
            }
            if (StaticFields.TryGetValue(memberName, out expr!))
            {
                declaredType = StaticFieldTypes.GetValueOrDefault(memberName);
                return true;
            }
            expr = null!;
            declaredType = null;
            return false;
        }
    }

    internal sealed record IndexedModuleEntry(
        string File,
        string Namespace,
        ClassDeclarationSyntax ClassDecl,
        AttributeSyntax ModuleInfoAttr,
        NamespaceIndex Index);

    /// <summary>Parses all CFC BossModule classes under <paramref name="modulesRoot"/>.</summary>
    public List<BmrParsedModule> ParseAllCfcModules(string modulesRoot) =>
        ParseCfcAndForayModules(modulesRoot).Cfc;

    /// <summary>Parses all Foray/CE/Duel/BA/CLL/Dalriada/Forked Tower BossModule classes under <paramref name="modulesRoot"/>.</summary>
    public List<BmrParsedModule> ParseForayModules(string modulesRoot) =>
        ParseCfcAndForayModules(modulesRoot).Foray;

    /// <summary>Indexes all namespaces, enums, classes, static fields/properties, and [ModuleInfo] declarations under <paramref name="modulesRoot"/>.</summary>
    internal static (List<IndexedModuleEntry> Entries, Dictionary<string, NamespaceIndex> Namespaces) IndexDirectory(string modulesRoot)
    {
        if (!Directory.Exists(modulesRoot))
            throw new DirectoryNotFoundException($"BMR modules directory not found: {modulesRoot}");

        var files = Directory.GetFiles(modulesRoot, "*.cs", SearchOption.AllDirectories);
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);

        var nsIndexes = new Dictionary<string, NamespaceIndex>(StringComparer.Ordinal);
        var entries = new List<IndexedModuleEntry>();

        foreach (var file in files)
        {
            string text;
            try
            {
                text = File.ReadAllText(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            if (!text.Contains("enum ", StringComparison.Ordinal)
                && !text.Contains("ModuleInfo", StringComparison.Ordinal)
                && !text.Contains("BossComponent", StringComparison.Ordinal)
                && !text.Contains("Components.", StringComparison.Ordinal)
                && !text.Contains("StateMachineBuilder", StringComparison.Ordinal)
                && !text.Contains("ArenaBounds", StringComparison.Ordinal))
            {
                continue;
            }

            IndexSourceText(text, file, nsIndexes, entries);
        }

        return (entries, nsIndexes);
    }

    /// <summary>Indexes a single in-memory BMR C# source string (used by tests and fact extraction).</summary>
    internal static void IndexSourceText(
        string text,
        string filePath,
        Dictionary<string, NamespaceIndex> nsIndexes,
        List<IndexedModuleEntry> entries)
    {
        var tree = CSharpSyntaxTree.ParseText(text, ParseOptions, filePath);
        var root = tree.GetCompilationUnitRoot();
        var ns = GetNamespace(root);
        if (!nsIndexes.TryGetValue(ns, out var index))
        {
            index = new NamespaceIndex();
            nsIndexes[ns] = index;
        }

        foreach (var en in root.DescendantNodes().OfType<EnumDeclarationSyntax>())
        {
            var enumName = en.Identifier.ValueText;
            if (!index.Enums.TryGetValue(enumName, out var dict))
            {
                dict = new Dictionary<string, uint>(StringComparer.Ordinal);
                index.Enums[enumName] = dict;
            }
            PopulateEnum(en, dict);
        }

        foreach (var cls in root.DescendantNodes().OfType<ClassDeclarationSyntax>())
        {
            var name = cls.Identifier.ValueText;
            index.Classes.TryAdd(name, cls);
            index.ClassFiles.TryAdd(name, filePath);
            IndexTypeStaticMembers(cls, name, index);

            var modAttr = FindModuleInfoAttribute(cls);
            if (modAttr is not null)
                entries.Add(new IndexedModuleEntry(filePath, ns, cls, modAttr, index));
        }

        foreach (var st in root.DescendantNodes().OfType<StructDeclarationSyntax>())
        {
            IndexTypeStaticMembers(st, st.Identifier.ValueText, index);
        }
    }

    private static void IndexTypeStaticMembers(TypeDeclarationSyntax typeDecl, string ownerName, NamespaceIndex index)
    {
        foreach (var field in typeDecl.Members.OfType<FieldDeclarationSyntax>())
        {
            if (!field.Modifiers.Any(m => m.IsKind(SyntaxKind.StaticKeyword) || m.IsKind(SyntaxKind.ConstKeyword)))
                continue;
            var fieldType = field.Declaration.Type.ToString();
            foreach (var v in field.Declaration.Variables)
            {
                if (v.Initializer is not null)
                    index.AddStaticMember(ownerName, v.Identifier.ValueText, v.Initializer.Value, fieldType);
            }
        }

        foreach (var prop in typeDecl.Members.OfType<PropertyDeclarationSyntax>())
        {
            if (!prop.Modifiers.Any(m => m.IsKind(SyntaxKind.StaticKeyword)))
                continue;
            var expr = TryExtractStaticPropertyExpression(prop);
            if (expr is not null)
                index.AddStaticMember(ownerName, prop.Identifier.ValueText, expr, prop.Type.ToString());
        }
    }

    private static ExpressionSyntax? TryExtractStaticPropertyExpression(PropertyDeclarationSyntax prop)
    {
        if (prop.ExpressionBody is not null)
            return prop.ExpressionBody.Expression;
        if (prop.Initializer is not null)
            return prop.Initializer.Value;
        var getter = prop.AccessorList?.Accessors.FirstOrDefault(a => a.IsKind(SyntaxKind.GetAccessorDeclaration));
        if (getter is null)
            return null;
        if (getter.ExpressionBody is not null)
            return getter.ExpressionBody.Expression;
        if (getter.Body is { Statements.Count: 1 } body && body.Statements[0] is ReturnStatementSyntax ret)
            return ret.Expression;
        return null;
    }

    /// <summary>Parses both CFC and Foray BossModule classes under <paramref name="modulesRoot"/> in a single pass.</summary>
    public (List<BmrParsedModule> Cfc, List<BmrParsedModule> Foray) ParseCfcAndForayModules(string modulesRoot)
    {
        var (moduleDecls, _) = IndexDirectory(modulesRoot);

        // Pass 2: build IR separately for strict CFC and Foray buckets.
        var cfcResults = new List<BmrParsedModule>();
        var forayResults = new List<BmrParsedModule>();
        foreach (var entry in moduleDecls)
        {
            var parsed = ParseModule(modulesRoot, entry.File, entry.Namespace, entry.ClassDecl, entry.ModuleInfoAttr, entry.Index);
            if (parsed is null || parsed.GroupId == 0u)
                continue;

            if (IsForayModule(parsed))
            {
                parsed.GroupId = ResolveForayBucketId(parsed.GroupType, parsed.GroupId);
                forayResults.Add(parsed);
            }
            else if (string.Equals(parsed.GroupType, "CFC", StringComparison.Ordinal))
            {
                cfcResults.Add(parsed);
            }
        }

        Comparison<BmrParsedModule> moduleComparison = static (a, b) =>
        {
            var cmp = a.GroupId.CompareTo(b.GroupId);
            if (cmp != 0) return cmp;
            cmp = a.SortOrder.CompareTo(b.SortOrder);
            if (cmp != 0) return cmp;
            cmp = a.NameId.CompareTo(b.NameId);
            return cmp != 0 ? cmp : StringComparer.Ordinal.Compare(a.ClassName, b.ClassName);
        };
        cfcResults.Sort(moduleComparison);
        forayResults.Sort(moduleComparison);

        return (cfcResults, forayResults);
    }

    internal static uint ResolveForayBucketId(string groupType, uint groupId) => groupType switch
    {
        "TheForkedTowerMagicExtreme" => 1093u,
        "MaskedCarnivale" => 610u,
        _ => groupId
    };

    internal static bool IsForayModule(BmrParsedModule parsed)
    {
        if (ForayGroupTypes.Contains(parsed.GroupType))
            return true;

        return string.Equals(parsed.GroupType, "CFC", StringComparison.Ordinal)
               && parsed.GroupId == 639u
               && parsed.RelativePath.Contains("Hydatos", StringComparison.OrdinalIgnoreCase);
    }

    private static string GetNamespace(CompilationUnitSyntax root)
    {
        var fileScoped = root.Members.OfType<FileScopedNamespaceDeclarationSyntax>().FirstOrDefault();
        if (fileScoped is not null)
            return fileScoped.Name.ToString();

        var block = root.Members.OfType<NamespaceDeclarationSyntax>().FirstOrDefault();
        return block is not null ? block.Name.ToString() : string.Empty;
    }

    private static void PopulateEnum(EnumDeclarationSyntax en, Dictionary<string, uint> dict)
    {
        uint nextValue = 0u;
        foreach (var member in en.Members)
        {
            if (member.EqualsValue is not null)
            {
                if (TryEvalUIntSimple(member.EqualsValue.Value, dict, out var evaluated))
                    nextValue = evaluated;
            }
            dict[member.Identifier.ValueText] = nextValue;
            unchecked { nextValue++; }
        }
    }

    private static AttributeSyntax? FindModuleInfoAttribute(ClassDeclarationSyntax cls)
    {
        foreach (var list in cls.AttributeLists)
        {
            foreach (var attr in list.Attributes)
            {
                var name = attr.Name.ToString();
                if (name is "ModuleInfo" or "ModuleInfoAttribute" || name.EndsWith(".ModuleInfo", StringComparison.Ordinal))
                    return attr;
            }
        }
        return null;
    }

    private static BmrParsedModule? ParseModule(
        string modulesRoot,
        string file,
        string ns,
        ClassDeclarationSyntax cls,
        AttributeSyntax attr,
        NamespaceIndex index)
    {
        var rel = Path.GetRelativePath(modulesRoot, file).Replace('\\', '/');
        var mod = new BmrParsedModule
        {
            ClassName = cls.Identifier.ValueText,
            Namespace = ns,
            FilePath = file,
            RelativePath = rel
        };

        foreach (var kv in index.Enums)
            mod.Enums[kv.Key] = kv.Value;

        string? statesTypeName = null;
        if (attr.ArgumentList is not null)
        {
            foreach (var arg in attr.ArgumentList.Arguments)
            {
                if (arg.NameEquals is null)
                {
                    var txt = arg.Expression.ToString();
                    if (txt.Contains("Maturity.", StringComparison.Ordinal))
                        mod.Maturity = LastSegment(txt);
                    continue;
                }

                var prop = arg.NameEquals.Name.Identifier.ValueText;
                var expr = arg.Expression;
                switch (prop)
                {
                    case "GroupType":
                        mod.GroupType = LastSegment(expr.ToString());
                        break;
                    case "GroupID":
                        if (TryEvalUInt(expr, index, mod.ClassName, out var gid))
                            mod.GroupId = gid;
                        break;
                    case "NameID":
                        if (TryEvalUInt(expr, index, mod.ClassName, out var nid))
                            mod.NameId = nid;
                        break;
                    case "SortOrder":
                        if (TryEvalInt(expr, index, mod.ClassName, out var so))
                            mod.SortOrder = so;
                        break;
                    case "Expansion":
                        mod.Expansion = LastSegment(expr.ToString());
                        break;
                    case "Category":
                        mod.Category = LastSegment(expr.ToString());
                        break;
                    case "PrimaryActorOID":
                        if (TryEvalUInt(expr, index, mod.ClassName, out var oid))
                            mod.PrimaryActorOid = oid;
                        break;
                    case "StatesType":
                        if (expr is TypeOfExpressionSyntax toe)
                            statesTypeName = LastSegment(toe.Type.ToString());
                        break;
                }
            }
        }

        // Infer primary actor OID if omitted (BMR convention: OID.Boss).
        if (mod.PrimaryActorOid == 0u && index.Enums.TryGetValue("OID", out var oids))
        {
            if (oids.TryGetValue("Boss", out var bossOid))
                mod.PrimaryActorOid = bossOid;
            else if (oids.TryGetValue(StripPrefixDigits(mod.ClassName), out var namedOid))
                mod.PrimaryActorOid = namedOid;
            else if (oids.Count > 0)
            {
                foreach (var kv in oids)
                {
                    if (!string.Equals(kv.Key, "Helper", StringComparison.OrdinalIgnoreCase) && kv.Value != 0u)
                    {
                        mod.PrimaryActorOid = kv.Value;
                        break;
                    }
                }
            }
        }

        // Parse module expansion/category fallback from path if omitted.
        var parts = rel.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (string.IsNullOrEmpty(mod.Expansion) && parts.Length >= 1)
            mod.Expansion = parts[0];
        if (string.IsNullOrEmpty(mod.Category) && parts.Length >= 2)
            mod.Category = parts[1];

        // Parse module arena bounds.
        mod.Arena = ParseModuleArena(cls, index);

        // Scan module-level custom overrides.
        var clsText = cls.ToString();
        if (clsText.Contains("CalculateModuleAIHints", StringComparison.Ordinal))
        {
            mod.HasModuleCustomHints = true;
            mod.ModuleCustomReasons.Add($"{mod.ClassName}: overrides CalculateModuleAIHints");
        }
        if (clsText.Contains("Arena.Bounds", StringComparison.Ordinal))
            mod.Arena.IsDynamic = true;
        if (clsText.Contains("InteractWithTarget", StringComparison.Ordinal))
        {
            mod.HasInteractWithTarget = true;
            mod.ModuleCustomReasons.Add($"{mod.ClassName}: uses InteractWithTarget");
        }
        if (clsText.Contains("Teleporters", StringComparison.Ordinal))
        {
            mod.HasTeleporters = true;
            mod.ModuleCustomReasons.Add($"{mod.ClassName}: uses Teleporters");
        }
        if (clsText.Contains("TemporaryObstacles", StringComparison.Ordinal))
        {
            mod.HasTemporaryObstacles = true;
            mod.ModuleCustomReasons.Add($"{mod.ClassName}: uses TemporaryObstacles");
        }

        // Find StateMachineBuilder class (explicit StatesType or <ClassName>States convention).
        statesTypeName ??= $"{mod.ClassName}States";
        var activeComponentNames = new List<string>();
        if (index.Classes.TryGetValue(statesTypeName, out var statesCls))
        {
            ParseStateMachine(statesCls, mod, activeComponentNames);
        }
        else
        {
            // Fallback: pick components in the same file when no States class is found.
            var sameFile = cls.SyntaxTree.GetCompilationUnitRoot().DescendantNodes().OfType<ClassDeclarationSyntax>();
            foreach (var c in sameFile)
            {
                if (ReferenceEquals(c, cls) || c.BaseList is null)
                    continue;
                var bt = c.BaseList.Types.FirstOrDefault()?.Type.ToString() ?? string.Empty;
                if (bt.Contains("Components.", StringComparison.Ordinal) || bt.Contains("BossComponent", StringComparison.Ordinal))
                    activeComponentNames.Add(c.Identifier.ValueText);
            }
            if (activeComponentNames.Count > 0)
            {
                mod.IsTrivialPhase = false;
                mod.ModuleCustomReasons.Add($"{mod.ClassName}: missing StateMachineBuilder '{statesTypeName}'");
            }
        }

        var seenComp = new HashSet<string>(StringComparer.Ordinal);
        foreach (var compName in activeComponentNames)
        {
            if (!seenComp.Add(compName))
                continue;
            if (!index.Classes.TryGetValue(compName, out var compCls))
            {
                mod.ModuleCustomReasons.Add($"{mod.ClassName}: component '{compName}' not found in namespace");
                continue;
            }
            var compFile = index.ClassFiles.GetValueOrDefault(compName, file);
            var compSpec = ParseComponent(compCls, compFile, index, mod);
            mod.Components.Add(compSpec);
        }

        return mod;
    }

    private static string StripPrefixDigits(string className)
    {
        var i = 0;
        if (i < className.Length && (className[i] == 'D' || className[i] == 'T' || className[i] == 'R' || className[i] == 'M' || className[i] == 'A' || className[i] == 'V' || className[i] == 'C' || className[i] == 'P'))
        {
            var j = i + 1;
            while (j < className.Length && char.IsDigit(className[j])) j++;
            if (j > i + 1)
                return className[j..];
        }
        return className;
    }

    private static void ParseStateMachine(ClassDeclarationSyntax statesCls, BmrParsedModule mod, List<string> activeComponentNames)
    {
        var text = statesCls.ToString();
        var trivial = text.Contains("TrivialPhase(", StringComparison.Ordinal)
                      && !text.Contains("Timeout(", StringComparison.Ordinal)
                      && !text.Contains("ComponentCondition(", StringComparison.Ordinal)
                      && !text.Contains("Cast(", StringComparison.Ordinal)
                      && !text.Contains("CastStart(", StringComparison.Ordinal)
                      && !text.Contains("CastEnd(", StringComparison.Ordinal)
                      && !text.Contains("Targetable(", StringComparison.Ordinal)
                      && !text.Contains("MultiPhase(", StringComparison.Ordinal);
        mod.IsTrivialPhase = trivial;
        if (!trivial)
            mod.ModuleCustomReasons.Add($"{mod.ClassName}: non-trivial state machine '{statesCls.Identifier.ValueText}'");

        if (text.Contains("Raw.Update", StringComparison.Ordinal) && !text.Contains("AllDeadOrDestroyed", StringComparison.Ordinal))
        {
            mod.HasModuleCustomUpdate = true;
            mod.ModuleCustomReasons.Add($"{mod.ClassName}: custom Raw.Update in '{statesCls.Identifier.ValueText}'");
        }

        foreach (var inv in statesCls.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (inv.Expression is MemberAccessExpressionSyntax ma
                && ma.Name is GenericNameSyntax gn
                && gn.Identifier.ValueText is "ActivateOnEnter" or "ActivateOnEnterOr" or "ActivateOnEnterIf")
            {
                if (gn.TypeArgumentList.Arguments.Count > 0)
                {
                    var name = LastSegment(gn.TypeArgumentList.Arguments[0].ToString());
                    activeComponentNames.Add(name);
                }
            }
        }
    }

    internal static BmrArenaSpec ParseModuleArena(ClassDeclarationSyntax cls, NamespaceIndex index)
    {
        var spec = new BmrArenaSpec();

        // Check primary constructor base initializer or explicit constructor base initializer.
        BaseTypeSyntax? baseType = cls.BaseList?.Types.FirstOrDefault();
        var baseName = baseType is null ? string.Empty : StripGenericArgs(LastSegment(baseType.Type.ToString()));
        if (IsUnboundedBaseClass(baseName))
        {
            spec.Kind = BmrArenaKind.Unbounded;
            spec.IsSimpleBossModule = true;
            spec.ArenaResolved = true;
            spec.CenterResolved = true;
            spec.CenterXZ = Vector2.Zero;
            spec.HalfWidthOrRadius = 0f;
            spec.HalfLength = 0f;
            return spec;
        }

        ArgumentListSyntax? args = null;
        if (baseType is PrimaryConstructorBaseTypeSyntax pbt)
        {
            args = pbt.ArgumentList;
        }
        else
        {
            var ctor = cls.Members.OfType<ConstructorDeclarationSyntax>()
                .FirstOrDefault(c => c.Initializer?.IsKind(SyntaxKind.BaseConstructorInitializer) == true);
            args = ctor?.Initializer?.ArgumentList;
        }

        var owner = cls.Identifier.ValueText;

        // If ctor delegates to BuildArena() / this(...), inspect BuildArena method body or static arena field/property.
        if (args is not null && args.Arguments.Count >= 4)
        {
            if (TryEvalVector2(args.Arguments[2].Expression, index, owner, out var center))
            {
                spec.CenterXZ = center;
                spec.CenterResolved = true;
            }
            TryParseArenaBoundsExpr(args.Arguments[3].Expression, index, owner, spec, 0);
        }
        else
        {
            if (index.TryGetStaticMember(owner, owner, "ArenaCenter", out var centerExpr)
                || index.TryGetStaticMember(owner, owner, "DefaultCenter", out centerExpr))
            {
                if (TryEvalVector2(centerExpr, index, owner, out var center))
                {
                    spec.CenterXZ = center;
                    spec.CenterResolved = true;
                }
            }

            if (index.TryGetStaticMemberWithType(owner, owner, "arena", out var arenaExpr, out var arenaType)
                || index.TryGetStaticMemberWithType(owner, owner, "ArenaBounds", out arenaExpr, out arenaType)
                || index.TryGetStaticMemberWithType(owner, owner, "DefaultBounds", out arenaExpr, out arenaType)
                || index.TryGetStaticMemberWithType(owner, owner, "defaultBounds", out arenaExpr, out arenaType))
            {
                TryParseArenaBoundsExpr(arenaExpr, index, owner, spec, 0, arenaType);
            }
        }

        // Inspect BuildArena() / MakeArena() if present.
        var buildArena = cls.Members.OfType<MethodDeclarationSyntax>()
            .FirstOrDefault(m => m.Identifier.ValueText is "BuildArena" or "MakeArena");
        if (buildArena is not null)
        {
            foreach (var obj in buildArena.DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>())
            {
                var typeName = LastSegment(GetCreatedTypeName(obj, "ArenaBounds"));
                if (typeName.StartsWith("ArenaBounds", StringComparison.Ordinal))
                {
                    TryParseArenaBoundsExpr(obj, index, owner, spec, 0);
                    break;
                }
            }
        }

        return spec;
    }

    private static bool IsUnboundedBaseClass(string baseName) =>
        string.Equals(baseName, "SimpleBossModule", StringComparison.Ordinal)
        || string.Equals(baseName, "OpenWorldFate", StringComparison.Ordinal)
        || baseName.StartsWith("OpenWorld", StringComparison.Ordinal);

    private static void TryParseArenaBoundsExpr(
        ExpressionSyntax expr,
        NamespaceIndex index,
        string ownerClass,
        BmrArenaSpec spec,
        int depth,
        string? expectedType = null)
    {
        if (depth > MaxEvalDepth)
            return;

        if (expr is ParenthesizedExpressionSyntax par)
        {
            TryParseArenaBoundsExpr(par.Expression, index, ownerClass, spec, depth + 1, expectedType);
            return;
        }

        if (expr is IdentifierNameSyntax id
            && index.TryGetStaticMemberWithType(ownerClass, ownerClass, id.Identifier.ValueText, out var resolved, out var declType))
        {
            TryParseArenaBoundsExpr(resolved, index, ownerClass, spec, depth + 1, declType ?? expectedType);
            return;
        }

        if (expr is MemberAccessExpressionSyntax ma)
        {
            var member = ma.Name.Identifier.ValueText;
            var leftType = LastSegment(ma.Expression.ToString());
            var key = $"{leftType}.{member}";
            if (index.StaticFields.TryGetValue(key, out var mResolved))
            {
                var mType = index.StaticFieldTypes.GetValueOrDefault(key) ?? expectedType;
                TryParseArenaBoundsExpr(mResolved, index, leftType, spec, depth + 1, mType);
                return;
            }
            if (index.TryGetStaticMemberWithType(ownerClass, ownerClass, member, out mResolved, out var mType2))
            {
                TryParseArenaBoundsExpr(mResolved, index, leftType, spec, depth + 1, mType2 ?? expectedType);
                return;
            }
        }

        if (expr is not BaseObjectCreationExpressionSyntax obj || obj.ArgumentList is null)
            return;

        var typeName = NormalizeTypeName(GetCreatedTypeName(obj, expectedType ?? string.Empty));
        var a = obj.ArgumentList.Arguments;

        switch (typeName)
        {
            case "ArenaBoundsCircle":
                spec.Kind = BmrArenaKind.Circle;
                if (a.Count >= 1 && TryEvalFloat(a[0].Expression, index, ownerClass, out var r))
                {
                    spec.HalfWidthOrRadius = MathF.Max(1f, r);
                    spec.ArenaResolved = true;
                }
                break;
            case "ArenaBoundsSquare":
                spec.Kind = BmrArenaKind.Square;
                if (a.Count >= 1 && TryEvalFloat(a[0].Expression, index, ownerClass, out var hw))
                {
                    spec.HalfWidthOrRadius = MathF.Max(1f, hw);
                    spec.HalfLength = MathF.Max(1f, hw);
                    spec.ArenaResolved = true;
                }
                break;
            case "ArenaBoundsRect":
                spec.Kind = BmrArenaKind.Rect;
                if (a.Count >= 2
                    && TryEvalFloat(a[0].Expression, index, ownerClass, out var rhw)
                    && TryEvalFloat(a[1].Expression, index, ownerClass, out var rhl))
                {
                    spec.HalfWidthOrRadius = MathF.Max(1f, rhw);
                    spec.HalfLength = MathF.Max(1f, rhl);
                    spec.ArenaResolved = true;
                }
                if (a.Count >= 3 && TryEvalAngleRad(a[2].Expression, index, ownerClass, out var rot))
                    spec.RotationRad = rot;
                break;
            case "ArenaBoundsCustom":
            case "ArenaBoundsComplex":
                spec.Kind = BmrArenaKind.Custom;
                spec.IsDynamic = true;
                if (a.Count >= 1)
                {
                    var (unionExpr, unionType, unionOwner) = ResolveStaticExprWithType(a[0].Expression, index, ownerClass, depth + 1);
                    if (TryGetCollectionElements(unionExpr, out var unionItems) && unionItems.Count > 0)
                    {
                        var elemType = TryGetCollectionElementType(unionType);
                        var first = ResolveStaticExprWithType(unionItems[0], index, unionOwner, depth + 1, elemType);
                        if (IsPolygonCustomCreation(first.Expr, first.DeclaredType))
                            TryParseCustomPolygonsBounds(unionItems, elemType, index, unionOwner, spec, depth + 1);
                        else if (string.Equals(elemType, "WPos", StringComparison.Ordinal))
                            TryApplyVertexBoundingBox(unionExpr, index, unionOwner, spec, depth + 1);
                        else if (unionItems.Count == 1)
                            TryParseFirstCustomOuterShape(first.Expr, first.DeclaredType, index, first.OwnerClass, spec, depth + 1);
                    }
                }
                break;
        }
    }

    private static (ExpressionSyntax Expr, string? DeclaredType, string OwnerClass) ResolveStaticExprWithType(
        ExpressionSyntax expr,
        NamespaceIndex index,
        string ownerClass,
        int depth,
        string? expectedType = null)
    {
        if (depth > MaxEvalDepth)
            return (expr, expectedType, ownerClass);
        if (expr is ParenthesizedExpressionSyntax par)
            return ResolveStaticExprWithType(par.Expression, index, ownerClass, depth + 1, expectedType);
        if (expr is IdentifierNameSyntax id
            && index.TryGetStaticMemberWithType(ownerClass, ownerClass, id.Identifier.ValueText, out var f, out var fType))
        {
            return ResolveStaticExprWithType(f, index, ownerClass, depth + 1, fType ?? expectedType);
        }
        if (expr is MemberAccessExpressionSyntax ma)
        {
            var leftType = LastSegment(ma.Expression.ToString());
            var member = ma.Name.Identifier.ValueText;
            var key = $"{leftType}.{member}";
            if (index.StaticFields.TryGetValue(key, out var mf))
            {
                var mType = index.StaticFieldTypes.GetValueOrDefault(key) ?? expectedType;
                return ResolveStaticExprWithType(mf, index, leftType, depth + 1, mType);
            }
            if (index.TryGetStaticMemberWithType(ownerClass, ownerClass, member, out mf, out var mType2))
                return ResolveStaticExprWithType(mf, index, leftType, depth + 1, mType2 ?? expectedType);
        }
        return (expr, expectedType, ownerClass);
    }

    private static bool IsPolygonCustomCreation(ExpressionSyntax expr, string? expectedType)
    {
        if (expr is not BaseObjectCreationExpressionSyntax obj)
            return false;
        return string.Equals(NormalizeTypeName(GetCreatedTypeName(obj, expectedType ?? string.Empty)), "PolygonCustom", StringComparison.Ordinal);
    }

    private static void TryParseCustomPolygonsBounds(
        List<ExpressionSyntax> unionItems,
        string? elemType,
        NamespaceIndex index,
        string ownerClass,
        BmrArenaSpec spec,
        int depth)
    {
        var vertices = new List<Vector2>();
        foreach (var item in unionItems)
        {
            var resolved = ResolveStaticExprWithType(item, index, ownerClass, depth + 1, elemType);
            if (!IsPolygonCustomCreation(resolved.Expr, resolved.DeclaredType)
                || resolved.Expr is not BaseObjectCreationExpressionSyntax pcObj
                || pcObj.ArgumentList is not { Arguments.Count: >= 1 } al)
            {
                return;
            }
            TryCollectVertexList(al.Arguments[0].Expression, index, resolved.OwnerClass, depth + 1, vertices);
        }

        ApplyVertexBoundingBox(vertices, spec);
    }

    private static bool TryApplyVertexBoundingBox(
        ExpressionSyntax expr,
        NamespaceIndex index,
        string ownerClass,
        BmrArenaSpec spec,
        int depth)
    {
        var vertices = new List<Vector2>();
        TryCollectVertexList(expr, index, ownerClass, depth + 1, vertices);
        return ApplyVertexBoundingBox(vertices, spec);
    }

    private static bool ApplyVertexBoundingBox(List<Vector2> vertices, BmrArenaSpec spec)
    {
        if (vertices.Count == 0)
            return false;

        var minX = vertices[0].X;
        var maxX = vertices[0].X;
        var minZ = vertices[0].Y;
        var maxZ = vertices[0].Y;
        for (var i = 1; i < vertices.Count; i++)
        {
            var v = vertices[i];
            if (v.X < minX) minX = v.X;
            if (v.X > maxX) maxX = v.X;
            if (v.Y < minZ) minZ = v.Y;
            if (v.Y > maxZ) maxZ = v.Y;
        }

        spec.Kind = BmrArenaKind.Custom;
        spec.CenterXZ = new Vector2((minX + maxX) * 0.5f, (minZ + maxZ) * 0.5f);
        spec.HalfWidthOrRadius = MathF.Max(1f, (maxX - minX) * 0.5f);
        spec.HalfLength = MathF.Max(1f, (maxZ - minZ) * 0.5f);
        spec.CenterResolved = true;
        spec.ArenaResolved = true;
        return true;
    }

    private static void TryCollectVertexList(
        ExpressionSyntax expr,
        NamespaceIndex index,
        string ownerClass,
        int depth,
        List<Vector2> output)
    {
        if (depth > MaxEvalDepth)
            return;

        var (resolved, _, resolvedOwner) = ResolveStaticExprWithType(expr, index, ownerClass, depth + 1);
        if (resolved is CollectionExpressionSyntax ce)
        {
            foreach (var el in ce.Elements)
            {
                if (el is ExpressionElementSyntax ee && TryEvalVector2(ee.Expression, index, resolvedOwner, out var v, depth + 1))
                    output.Add(v);
                else if (el is SpreadElementSyntax se)
                    TryCollectVertexList(se.Expression, index, resolvedOwner, depth + 1, output);
            }
            return;
        }

        if (TryGetCollectionElements(resolved, out var items))
        {
            foreach (var item in items)
            {
                if (TryEvalVector2(item, index, resolvedOwner, out var v, depth + 1))
                    output.Add(v);
            }
        }
    }

    private static string NormalizeTypeName(string rawType)
    {
        var t = rawType.Trim();
        if (t.StartsWith("global::", StringComparison.Ordinal))
            t = t["global::".Length..];
        if (t.EndsWith('?'))
            t = t[..^1].TrimEnd();
        return LastSegment(t);
    }

    private static string? TryGetCollectionElementType(string? rawType)
    {
        if (string.IsNullOrWhiteSpace(rawType))
            return null;
        var t = rawType.Trim();
        if (t.EndsWith('?'))
            t = t[..^1].TrimEnd();
        if (t.EndsWith("[]", StringComparison.Ordinal))
            return NormalizeTypeName(t[..^2]);
        var lt = t.IndexOf('<');
        var gt = t.LastIndexOf('>');
        if (lt > 0 && gt > lt)
            return NormalizeTypeName(t[(lt + 1)..gt]);
        return null;
    }

    private static void TryParseFirstCustomOuterShape(
        ExpressionSyntax expr,
        string? expectedType,
        NamespaceIndex index,
        string ownerClass,
        BmrArenaSpec spec,
        int depth)
    {
        if (expr is not BaseObjectCreationExpressionSyntax obj || obj.ArgumentList is null)
            return;
        var typeName = NormalizeTypeName(GetCreatedTypeName(obj, expectedType ?? string.Empty));
        var a = obj.ArgumentList.Arguments;
        switch (typeName)
        {
            case "Square":
                spec.Kind = BmrArenaKind.Square;
                if (a.Count >= 1 && TryEvalVector2(a[0].Expression, index, ownerClass, out var sc, depth + 1))
                {
                    spec.CenterXZ = sc;
                    spec.CenterResolved = true;
                }
                if (a.Count >= 2 && TryEvalFloat(a[1].Expression, index, ownerClass, out var shw, depth + 1))
                {
                    spec.HalfWidthOrRadius = MathF.Max(1f, shw);
                    spec.HalfLength = MathF.Max(1f, shw);
                    spec.ArenaResolved = true;
                }
                break;
            case "Rectangle":
                spec.Kind = BmrArenaKind.Rect;
                if (a.Count >= 1 && TryEvalVector2(a[0].Expression, index, ownerClass, out var rc, depth + 1))
                {
                    spec.CenterXZ = rc;
                    spec.CenterResolved = true;
                }
                if (a.Count >= 3
                    && TryEvalFloat(a[1].Expression, index, ownerClass, out var rhw, depth + 1)
                    && TryEvalFloat(a[2].Expression, index, ownerClass, out var rhl, depth + 1))
                {
                    spec.HalfWidthOrRadius = MathF.Max(1f, rhw);
                    spec.HalfLength = MathF.Max(1f, rhl);
                    spec.ArenaResolved = true;
                }
                break;
            case "Polygon":
            case "Circle":
                spec.Kind = BmrArenaKind.Circle;
                if (a.Count >= 1 && TryEvalVector2(a[0].Expression, index, ownerClass, out var pc, depth + 1))
                {
                    spec.CenterXZ = pc;
                    spec.CenterResolved = true;
                }
                if (a.Count >= 2 && TryEvalFloat(a[1].Expression, index, ownerClass, out var pr, depth + 1))
                {
                    spec.HalfWidthOrRadius = MathF.Max(1f, pr);
                    spec.ArenaResolved = true;
                }
                break;
            case "PolygonCustom":
                if (a.Count >= 1)
                    TryApplyVertexBoundingBox(a[0].Expression, index, ownerClass, spec, depth + 1);
                break;
        }
    }

    private static BmrComponentSpec ParseComponent(
        ClassDeclarationSyntax cls,
        string file,
        NamespaceIndex index,
        BmrParsedModule mod)
    {
        var spec = new BmrComponentSpec
        {
            ClassName = cls.Identifier.ValueText,
            SourceFile = Path.GetFileName(file)
        };

        var baseType = cls.BaseList?.Types.FirstOrDefault();
        ArgumentListSyntax? baseArgs = null;
        if (baseType is PrimaryConstructorBaseTypeSyntax pbt)
        {
            spec.BaseTypeName = StripGenericArgs(LastSegment(pbt.Type.ToString()));
            baseArgs = pbt.ArgumentList;
        }
        else if (baseType is not null)
        {
            spec.BaseTypeName = StripGenericArgs(LastSegment(baseType.Type.ToString()));
            var ctor = cls.Members.OfType<ConstructorDeclarationSyntax>()
                .FirstOrDefault(c => c.Initializer?.IsKind(SyntaxKind.BaseConstructorInitializer) == true);
            baseArgs = ctor?.Initializer?.ArgumentList;
        }

        // Check custom overrides & dangerous/special hints.
        var bodyMethods = cls.Members.OfType<MethodDeclarationSyntax>().ToList();
        var bodyText = cls.ToString();
        var hasCustomOverride = false;
        foreach (var m in bodyMethods)
        {
            var mname = m.Identifier.ValueText;
            if (mname is "DrawArenaForeground" or "DrawArenaBackground" or "AddHints" or "AddGlobalHints" or "AddMovementHints" or "AddAIHints" && mname != "AddAIHints")
                continue;
            if (mname is "DrawArenaForeground" or "DrawArenaBackground" or "AddHints" or "AddGlobalHints" or "AddMovementHints")
                continue;

            if (mname == "AddAIHints")
            {
                hasCustomOverride = true;
                spec.CustomReasons.Add($"{spec.ClassName}: custom AddAIHints()");
            }
            else if (mname == "Update")
            {
                hasCustomOverride = true;
                spec.CustomReasons.Add($"{spec.ClassName}: custom Update()");
            }
            else if (mname is "OnMapEffect")
            {
                mod.Arena.IsDynamic = true;
                hasCustomOverride = true;
                spec.CustomReasons.Add($"{spec.ClassName}: custom OnMapEffect()");
            }
            else if (mname is "OnCastStarted" or "OnCastFinished" or "OnEventCast" or "OnActorCreated" or "OnActorDestroyed" or "OnStatusGain" or "OnStatusLose" or "OnEventIcon" or "OnTethered" or "OnUntethered" or "OnActorEState" or "OnActorModelStateChange" or "OnActorPlayActionTimelineEvent" or "OnActorNpcYell")
            {
                hasCustomOverride = true;
            }
        }

        if (bodyText.Contains("InteractWithTarget", StringComparison.Ordinal))
        {
            mod.HasInteractWithTarget = true;
            spec.CustomReasons.Add($"{spec.ClassName}: InteractWithTarget");
            hasCustomOverride = true;
        }
        if (bodyText.Contains("Teleporters", StringComparison.Ordinal))
        {
            mod.HasTeleporters = true;
            spec.CustomReasons.Add($"{spec.ClassName}: Teleporters");
            hasCustomOverride = true;
        }
        if (bodyText.Contains("TemporaryObstacles", StringComparison.Ordinal))
        {
            mod.HasTemporaryObstacles = true;
            spec.CustomReasons.Add($"{spec.ClassName}: TemporaryObstacles");
            hasCustomOverride = true;
        }

        // Translate known BMR component base classes directly to Phase 2 components.
        var translated = TryTranslateBaseComponent(spec, baseArgs, cls, index, mod.ClassName);

        // If not translated directly or custom logic remains, record TODO(BMR-CUSTOM).
        if (!translated && spec.BaseTypeName is not "CastCounter" and not "CastCounterMulti" and not "BossComponent")
        {
            spec.HasCustomLogic = true;
            if (spec.CustomReasons.Count == 0)
                spec.CustomReasons.Add($"{spec.ClassName}: untranslated component '{spec.BaseTypeName}'");
        }
        else if (spec.BaseTypeName is "BossComponent" or "GenericAOEs" or "GenericKnockback" or "GenericTowers" or "GenericBaitAway" or "GenericLineOfSightAOE" or "UniformStackSpread" or "GenericStackSpread" or "GenericGaze" or "GenericRotatingAOE" or "GenericChasingAOEs" or "GenericTwister" or "GenericWildCharge" or "InverseWildCharge" or "GenericInvincible" or "GenericProtean" or "GenericForcedMarch" or "GenericSharedTankbuster" or "GenericBaitStack" or "GenericBaitProximity")
        {
            if (spec.Emissions.Count == 0)
            {
                spec.HasCustomLogic = true;
                if (spec.CustomReasons.Count == 0)
                    spec.CustomReasons.Add($"{spec.ClassName}: custom '{spec.BaseTypeName}' subclass");
            }
        }
        else if (hasCustomOverride && spec.BaseTypeName is not "CastCounter" and not "CastCounterMulti")
        {
            spec.HasCustomLogic = true;
            if (spec.CustomReasons.Count == 0)
                spec.CustomReasons.Add($"{spec.ClassName}: custom overrides on '{spec.BaseTypeName}'");
        }

        if (spec.HasCustomLogic && spec.CustomReasons.Count > 0)
        {
            foreach (var r in spec.CustomReasons)
                mod.ModuleCustomReasons.Add(r);
        }

        return spec;
    }

    private static bool TryTranslateBaseComponent(
        BmrComponentSpec spec,
        ArgumentListSyntax? args,
        ClassDeclarationSyntax cls,
        NamespaceIndex index,
        string moduleClass)
    {
        var a = args?.Arguments;
        var owner = spec.ClassName;

        // Helper for positional/named arg lookup (index 0 is always `module`).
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
                            return item.Expression;
                    }
                }
            }
            if (idx < a.Value.Count && a.Value[idx].NameColon is null)
                return a.Value[idx].Expression;
            return null;
        }

        uint[] Aids(int idx, params string[] names)
        {
            var e = Arg(idx, names);
            if (e is null) return [];
            return EvalUIntArray(e, index, owner, moduleClass);
        }

        float Flt(int idx, float fallback, params string[] names)
        {
            var e = Arg(idx, names);
            return e is not null && TryEvalFloat(e, index, owner, out var v) && float.IsFinite(v) ? v : fallback;
        }

        int Int(int idx, int fallback, params string[] names)
        {
            var e = Arg(idx, names);
            return e is not null && TryEvalInt(e, index, owner, out var v) ? v : fallback;
        }

        BmrAoeShape Shape(int idx, params string[] names)
        {
            var e = Arg(idx, names);
            if (e is not null && TryEvalShape(e, index, owner, out var sh))
                return sh;
            return new BmrAoeShape("Circle", 5f, 0f, 0f, IsFallback: true);
        }

        switch (spec.BaseTypeName)
        {
            case "SimpleAOEs":
            case "SimpleAOEGroups":
            case "SimpleAOEGroupsByTimewindow":
            case "ProximityAOEs":
            {
                var aids = Aids(1, "aid", "aids", "actionID");
                if (aids.Length == 0) return false;
                var sh = Shape(2, "shape", "radius", "aoe");
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "SimpleAoe",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Shape = sh.Kind,
                    Param1 = sh.Param1,
                    Param2 = sh.Param2,
                    Param3 = sh.Param3,
                    Flag1 = sh.IsCharge,
                    Flag2 = spec.BaseTypeName == "ProximityAOEs"
                });
                return true;
            }
            case "ChargeAOEs":
            case "SimpleChargeAOEGroups":
            {
                var aids = Aids(1, "aid", "aids");
                if (aids.Length == 0) return false;
                var halfW = Flt(2, 2.5f, "halfWidth", "width");
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "SimpleAoe",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Shape = "Rect",
                    Param1 = 20f,
                    Param2 = halfW,
                    Flag1 = true
                });
                return true;
            }
            case "CastLineOfSightAOE":
            {
                var aids = Aids(1, "aid");
                if (aids.Length == 0) return false;
                var maxR = Flt(2, 30f, "maxRange");
                var rect = Arg(4, "rect")?.ToString().Contains("true", StringComparison.OrdinalIgnoreCase) == true;
                var blockers = ExtractBlockerOids(cls, index);
                if (blockers.Length == 0)
                {
                    spec.HasCustomLogic = true;
                    spec.CustomReasons.Add($"{spec.ClassName}: CastLineOfSightAOE blocker OIDs could not be resolved statically");
                }
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "LineOfSight",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    DataIds = blockers,
                    Param1 = maxR,
                    Flag1 = rect
                });
                return true;
            }
            case "SpreadFromCastTargets":
            {
                var aids = Aids(1, "aid");
                if (aids.Length == 0) return false;
                var radius = Flt(2, 5f, "radius");
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "SpreadFromCast",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Param1 = radius
                });
                return true;
            }
            case "SpreadFromIcon":
            {
                var icons = Aids(1, "spreadIcon", "iconID", "icon");
                var aids = Aids(2, "aid");
                var radius = Flt(3, 5f, "radius");
                var delay = Flt(4, 5f, "activationDelay");
                if (icons.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "SpreadFromIcon",
                    SourceComponent = spec.ClassName,
                    IconIds = icons,
                    ActionIds = aids,
                    Param1 = radius,
                    DurationSec = delay > 0.5f ? delay : 5f
                });
                return true;
            }
            case "StackWithCastTargets":
            case "DonutStack":
            {
                var aids = Aids(1, "aid");
                if (aids.Length == 0) return false;
                var outer = Flt(2, 6f, "radius", "outerRadius");
                var isDonut = spec.BaseTypeName == "DonutStack";
                var inner = isDonut ? Flt(3, 4f, "innerRadius") : 0f;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "StackWithCast",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Param1 = outer,
                    Param2 = inner,
                    Flag1 = isDonut
                });
                return true;
            }
            case "StackWithIcon":
            {
                var icons = Aids(1, "stackIcon", "iconID", "icon");
                var aids = Aids(2, "aid");
                var radius = Flt(3, 6f, "radius");
                var delay = Flt(4, 5f, "activationDelay");
                if (icons.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "StackWithIcon",
                    SourceComponent = spec.ClassName,
                    IconIds = icons,
                    ActionIds = aids,
                    Param1 = radius,
                    DurationSec = delay > 0.5f ? delay : 5f
                });
                return true;
            }
            case "LineStack":
            {
                var icons = Aids(1, "iconID", "icon");
                var markerAid = Arg(1, "aidMarker") is { } m ? EvalUIntArray(m, index, owner, moduleClass) : [];
                var aids = Aids(2, "aid", "aidResolve");
                var delay = Flt(3, 6.2f, "activationDelay");
                var range = Flt(4, 50f, "range");
                var halfW = Flt(5, 2.5f, "halfWidth");
                if (aids.Length == 0 && icons.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "LineStack",
                    SourceComponent = spec.ClassName,
                    IconIds = icons,
                    ActionIds = aids,
                    SecondaryActionIds = markerAid,
                    Param1 = range,
                    Param2 = halfW,
                    DurationSec = delay > 0.5f ? delay : 6.2f
                });
                return true;
            }
            case "BaitAwayCast":
            case "BaitAwayChargeCast":
            {
                var aids = Aids(1, "aid");
                if (aids.Length == 0) return false;
                var sh = Shape(2, "shape", "radius", "halfWidth");
                var isTb = Arg(3, "tankbuster")?.ToString().Contains("true", StringComparison.OrdinalIgnoreCase) == true;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "BaitAway",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Shape = spec.BaseTypeName == "BaitAwayChargeCast" ? "Rect" : sh.Kind,
                    Param1 = spec.BaseTypeName == "BaitAwayChargeCast" ? 20f : sh.Param1,
                    Param2 = spec.BaseTypeName == "BaitAwayChargeCast" ? Flt(2, 2.5f, "halfWidth") : sh.Param2,
                    Flag1 = isTb
                });
                return true;
            }
            case "BaitAwayIcon":
            case "BaitAwayIconMulti":
            {
                var sh = Shape(1, "shape", "radius");
                var icons = Aids(2, "iconID", "icon");
                var aids = Aids(3, "aid");
                if (icons.Length == 0 && aids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "BaitAway",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    IconIds = icons,
                    Shape = sh.Kind,
                    Param1 = sh.Param1,
                    Param2 = sh.Param2
                });
                return true;
            }
            case "BaitAwayTethers":
            case "BaitAwayChargeTether":
            {
                var sh = Shape(1, "shape", "radius");
                var tethers = Aids(2, "tetherID", "tether");
                var aids = Aids(3, "aid");
                if (tethers.Length == 0 && aids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "BaitAway",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    TetherIds = tethers,
                    Shape = sh.Kind,
                    Param1 = sh.Param1,
                    Param2 = sh.Param2
                });
                return true;
            }
            case "CastSharedTankbuster":
            {
                var aids = Aids(1, "aid");
                var r = Flt(2, 5f, "radius");
                if (aids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "SharedTankbuster",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Param1 = r
                });
                return true;
            }
            case "IconSharedTankbuster":
            {
                var icons = Aids(1, "iconID", "icon");
                var aids = Aids(2, "aid");
                var r = Flt(3, 5f, "radius");
                if (icons.Length == 0 && aids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "SharedTankbuster",
                    SourceComponent = spec.ClassName,
                    IconIds = icons,
                    ActionIds = aids,
                    Param1 = r
                });
                return true;
            }
            case "Cleave":
            {
                var aids = Aids(1, "aid");
                var sh = Shape(2, "shape", "radius");
                if (aids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Cleave",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Shape = sh.Kind,
                    Param1 = sh.Param1,
                    Param2 = sh.Param2
                });
                return true;
            }
            case "SimpleKnockbacks":
            case "SimpleKnockbackGroups":
            {
                var aids = Aids(1, "aid", "aids");
                if (aids.Length == 0) return false;
                var dist = Flt(2, 12f, "distance");
                var kindTxt = Arg(6, "kind")?.ToString() ?? string.Empty;
                var isDrawIn = kindTxt.Contains("TowardsOrigin", StringComparison.Ordinal) || kindTxt.Contains("DirBackward", StringComparison.Ordinal);
                var isDir = kindTxt.Contains("Dir", StringComparison.Ordinal);
                var ignoreImm = Arg(3, "ignoreImmunes")?.ToString().Contains("true", StringComparison.OrdinalIgnoreCase) == true;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Knockback",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Param1 = MathF.Max(0.5f, dist),
                    Flag1 = !isDir,
                    Flag2 = ignoreImm,
                    Flag3 = isDrawIn
                });
                return true;
            }
            case "CastGaze":
            case "CastGazes":
            {
                var aids = Aids(1, "aid", "aids");
                if (aids.Length == 0) return false;
                var inverted = Arg(2, "inverted")?.ToString().Contains("true", StringComparison.OrdinalIgnoreCase) == true;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Gaze",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Flag1 = inverted
                });
                return true;
            }
            case "CastTowers":
            case "CastTowersOpenWorld":
            {
                var aids = Aids(1, "aid");
                if (aids.Length == 0) return false;
                var r = Flt(2, 3f, "radius");
                var minS = Int(3, 1, "minSoakers");
                var maxS = Int(4, 1, "maxSoakers");
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Tower",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Param1 = r,
                    IntParam1 = Math.Max(1, minS),
                    IntParam2 = Math.Max(1, maxS)
                });
                return true;
            }
            case "CastTwister":
            {
                var aids = Aids(1, "aid");
                if (aids.Length == 0) return false;
                var r = Flt(2, 2f, "radius");
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Twister",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Param1 = r
                });
                return true;
            }
            case "Voidzone":
            case "VoidzoneAtCastTarget":
            case "VoidzoneAtCastTargetGroup":
            case "PersistentInvertibleVoidzone":
            case "PersistentInvertibleVoidzoneByCast":
            {
                var r = Flt(1, 3f, "radius");
                var aids = spec.BaseTypeName.Contains("Cast", StringComparison.Ordinal) ? Aids(2, "aid", "aids") : [];
                var oids = ExtractOidReferences(cls, index);
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Voidzone",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    DataIds = oids,
                    Param1 = MathF.Max(0.5f, r)
                });
                return true;
            }
            case "Adds":
            case "AddsMulti":
            {
                var oids = Aids(1, "oid", "oids");
                if (oids.Length == 0)
                    oids = ExtractOidReferences(cls, index);
                if (oids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Adds",
                    SourceComponent = spec.ClassName,
                    DataIds = oids,
                    IntParam1 = 10
                });
                return true;
            }
            case "AddsPointless":
            {
                var oids = Aids(1, "oid", "oids");
                if (oids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Adds",
                    SourceComponent = spec.ClassName,
                    DataIds = oids,
                    IntParam1 = -1
                });
                return true;
            }
            case "StretchTetherDuo":
            case "StretchTetherSingle":
            case "InterceptTether":
            case "InterceptTetherAOE":
            case "InterceptTetherStatus":
            case "TankbusterTether":
            case "Chains":
            {
                var tethers = Aids(1, "tetherID", "tether", "aid");
                var kind = spec.BaseTypeName == "Chains" ? "Chains"
                    : spec.BaseTypeName.StartsWith("Stretch", StringComparison.Ordinal) ? "StretchTether"
                    : "InterceptTether";
                var dist = Flt(2, 20f, "length", "distance", "minimumDistance");
                if (tethers.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Tether",
                    SourceComponent = spec.ClassName,
                    TetherIds = tethers,
                    StringParam = kind,
                    Param1 = MathF.Max(2f, dist)
                });
                return true;
            }
            case "RaidwideCast":
            case "RaidwideCasts":
            case "RaidwideCastDelay":
            case "RaidwideCastsDelay":
            {
                var aids = Aids(1, "aid", "aids");
                if (aids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Hints",
                    SourceComponent = spec.ClassName,
                    Hints = aids.Select(id => new BmrHintEntry("Raidwide", id, 0u, 3, "raidwide")).ToList()
                });
                return true;
            }
            case "SingleTargetCast":
            case "SingleTargetCasts":
            case "SingleTargetDelayableCast":
            case "SingleTargetDelayableCasts":
            case "SingleTargetCastDelay":
            {
                var aids = Aids(1, "aid", "aids");
                if (aids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Hints",
                    SourceComponent = spec.ClassName,
                    Hints = aids.Select(id => new BmrHintEntry("TankBuster", id, 0u, 4, "tankbuster")).ToList()
                });
                return true;
            }
            case "CastInterruptHint":
            {
                var aids = Aids(1, "aid", "aids");
                if (aids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Hints",
                    SourceComponent = spec.ClassName,
                    Hints = aids.Select(id => new BmrHintEntry("Interrupt", id, 0u, 4, "interrupt")).ToList()
                });
                return true;
            }
            case "Dispel":
            {
                var sids = Aids(1, "sid", "statusID");
                if (sids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Hints",
                    SourceComponent = spec.ClassName,
                    Hints = sids.Select(id => new BmrHintEntry("Dispel", 0u, id, 3, "dispel")).ToList()
                });
                return true;
            }
            case "CleansableDebuff":
            {
                var sids = Aids(1, "sid", "statusID");
                if (sids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Hints",
                    SourceComponent = spec.ClassName,
                    Hints = sids.Select(id => new BmrHintEntry("Cleanse", 0u, id, 4, "cleanse")).ToList()
                });
                return true;
            }
            case "TankSwap":
            {
                var aids = Aids(1, "aid");
                if (aids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Hints",
                    SourceComponent = spec.ClassName,
                    Hints = aids.Select(id => new BmrHintEntry("TankSwap", id, 0u, 5, "tank_swap")).ToList()
                });
                return true;
            }
            case "StayMove":
            {
                // Extract SID references in class body if any.
                var sids = ExtractSidReferences(cls, index);
                if (sids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "StayMove",
                    SourceComponent = spec.ClassName,
                    StatusIds = sids
                });
                return true;
            }
            case "StatusDrivenForcedMarch":
            {
                var f = Flt(1, 12f, "duration");
                var fwd = Aids(2, "statusForward");
                var bwd = Aids(3, "statusBackward");
                var lft = Aids(4, "statusLeft");
                var rgt = Aids(5, "statusRight");
                if (fwd.Length == 0 && bwd.Length == 0 && lft.Length == 0 && rgt.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "ForcedMarch",
                    SourceComponent = spec.ClassName,
                    StatusIds =
                    [
                        fwd.Length > 0 ? fwd[0] : 0u,
                        bwd.Length > 0 ? bwd[0] : 0u,
                        lft.Length > 0 ? lft[0] : 0u,
                        rgt.Length > 0 ? rgt[0] : 0u
                    ],
                    Param1 = MathF.Max(4f, f)
                });
                return true;
            }
            case "ThinIce":
            {
                var sids = ExtractSidReferences(cls, index);
                if (sids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "ThinIce",
                    SourceComponent = spec.ClassName,
                    StatusIds = [sids[0]],
                    Param1 = Flt(1, 10f, "distance")
                });
                return true;
            }
            case "TemporaryMisdirection":
            {
                // BMR ctor takes an ActionID in arg 1, NOT a StatusID. Resolve real misdirection SID from class body or default 1422u.
                var sids = ExtractSidReferences(cls, index);
                var sid = sids.FirstOrDefault(s => s is 1422u or 2936u or 3694u or 3909u);
                if (sid == 0u) sid = 1422u;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Misdirection",
                    SourceComponent = spec.ClassName,
                    StatusIds = [sid]
                });
                return true;
            }
            case "CastHint":
            case "SingleTargetInstant":
            case "RaidwideInstant":
            {
                var aids = Aids(1, "aid", "aids");
                if (aids.Length == 0) return false;
                var hintText = Arg(2, "hint")?.ToString() ?? string.Empty;
                var kind = spec.BaseTypeName switch
                {
                    "SingleTargetInstant" => "TankBuster",
                    "RaidwideInstant" => "Raidwide",
                    _ when hintText.Contains("Raidwide", StringComparison.OrdinalIgnoreCase) => "Raidwide",
                    _ when hintText.Contains("Tankbuster", StringComparison.OrdinalIgnoreCase) => "TankBuster",
                    _ when hintText.Contains("Interrupt", StringComparison.OrdinalIgnoreCase) => "Interrupt",
                    _ => "Mitigation"
                };
                var code = kind.ToLowerInvariant();
                var sev = kind is "TankBuster" or "Interrupt" ? (byte)4 : (byte)3;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Hints",
                    SourceComponent = spec.ClassName,
                    Hints = aids.Select(id => new BmrHintEntry(kind, id, 0u, sev, code)).ToList()
                });
                return true;
            }
            case "DirectionalParry":
            {
                var sids = ExtractSidReferences(cls, index);
                if (sids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "DirectionalParry",
                    SourceComponent = spec.ClassName,
                    StatusIds = [sids[0]]
                });
                return true;
            }
            default:
                return false;
        }
    }

    private static uint[] ExtractBlockerOids(ClassDeclarationSyntax cls, NamespaceIndex index)
    {
        var list = new List<uint>();
        var blockerMethod = cls.Members.OfType<MethodDeclarationSyntax>()
            .FirstOrDefault(m => m.Identifier.ValueText == "BlockerActors");
        if (blockerMethod is not null)
        {
            CollectEnumRefs(blockerMethod, "OID", index, list);
            if (list.Count == 0 && blockerMethod.ToString().Contains("arena", StringComparison.OrdinalIgnoreCase))
            {
                // Resolve common `arena.<field>` blocker references if present in namespace.
                foreach (var c in index.Classes.Values)
                {
                    if (c.Identifier.ValueText.Contains("Arena", StringComparison.OrdinalIgnoreCase))
                    {
                        foreach (var f in c.Members.OfType<FieldDeclarationSyntax>())
                            CollectEnumRefs(f, "OID", index, list);
                    }
                }
            }
        }
        return list.Distinct().Where(id => id != 0u).ToArray();
    }

    private static uint[] ExtractOidReferences(SyntaxNode node, NamespaceIndex index)
    {
        var list = new List<uint>();
        CollectEnumRefs(node, "OID", index, list);
        return list.Distinct().Where(id => id != 0u).ToArray();
    }

    private static uint[] ExtractSidReferences(SyntaxNode node, NamespaceIndex index)
    {
        var list = new List<uint>();
        CollectEnumRefs(node, "SID", index, list);
        return list.Distinct().Where(id => id != 0u).ToArray();
    }

    private static void CollectEnumRefs(SyntaxNode node, string enumName, NamespaceIndex index, List<uint> output)
    {
        if (!index.Enums.TryGetValue(enumName, out var dict))
            return;
        foreach (var ma in node.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
        {
            if (ma.Expression.ToString().EndsWith(enumName, StringComparison.Ordinal)
                && dict.TryGetValue(ma.Name.Identifier.ValueText, out var val)
                && val != 0u)
            {
                output.Add(val);
            }
        }
    }

    internal static uint[] EvalUIntArray(ExpressionSyntax expr, NamespaceIndex index, string owner, string moduleClass, int depth = 0)
    {
        if (depth > MaxEvalDepth)
            return [];

        if (expr is IdentifierNameSyntax id && index.TryGetStaticMember(owner, moduleClass, id.Identifier.ValueText, out var f))
            return EvalUIntArray(f, index, owner, moduleClass, depth + 1);

        if (expr is MemberAccessExpressionSyntax ma)
        {
            var leftType = LastSegment(ma.Expression.ToString());
            var member = ma.Name.Identifier.ValueText;
            if (index.StaticFields.TryGetValue($"{leftType}.{member}", out var mf)
                || index.StaticFields.TryGetValue(ma.ToString(), out mf))
                return EvalUIntArray(mf, index, leftType, moduleClass, depth + 1);
        }

        if (TryGetCollectionElements(expr, out var items))
        {
            var result = new List<uint>(items.Count);
            foreach (var item in items)
            {
                if (TryEvalUInt(item, index, owner, out var val) && val != 0u)
                    result.Add(val);
            }
            return result.Distinct().ToArray();
        }

        if (TryEvalUInt(expr, index, owner, out var single) && single != 0u)
            return [single];

        return [];
    }

    internal static bool TryGetCollectionElements(ExpressionSyntax expr, out List<ExpressionSyntax> items)
    {
        items = [];
        switch (expr)
        {
            case CollectionExpressionSyntax ce:
                foreach (var el in ce.Elements)
                {
                    if (el is ExpressionElementSyntax ee)
                        items.Add(ee.Expression);
                }
                return true;
            case ImplicitArrayCreationExpressionSyntax ia:
                items.AddRange(ia.Initializer.Expressions);
                return true;
            case ArrayCreationExpressionSyntax ac when ac.Initializer is not null:
                items.AddRange(ac.Initializer.Expressions);
                return true;
            default:
                return false;
        }
    }

    internal static bool TryEvalShape(ExpressionSyntax expr, NamespaceIndex index, string owner, out BmrAoeShape shape, int depth = 0)
    {
        shape = default;
        if (depth > MaxEvalDepth)
            return false;

        if (expr is ParenthesizedExpressionSyntax par)
            return TryEvalShape(par.Expression, index, owner, out shape, depth + 1);

        if (expr is IdentifierNameSyntax id && index.TryGetStaticMember(owner, owner, id.Identifier.ValueText, out var f))
            return TryEvalShape(f, index, owner, out shape, depth + 1);

        if (expr is MemberAccessExpressionSyntax ma)
        {
            var leftType = LastSegment(ma.Expression.ToString());
            var member = ma.Name.Identifier.ValueText;
            if (index.StaticFields.TryGetValue($"{leftType}.{member}", out var mf)
                || index.TryGetStaticMember(owner, owner, member, out mf))
                return TryEvalShape(mf, index, leftType, out shape, depth + 1);
        }

        if (TryEvalFloat(expr, index, owner, out var radius, depth + 1) && radius > 0f)
        {
            shape = new BmrAoeShape("Circle", radius, 0f, 0f);
            return true;
        }

        if (expr is not BaseObjectCreationExpressionSyntax obj || obj.ArgumentList is null)
            return false;

        var typeName = LastSegment(GetCreatedTypeName(obj, string.Empty));
        var a = obj.ArgumentList.Arguments;
        switch (typeName)
        {
            case "AOEShapeCircle":
                if (a.Count >= 1 && TryEvalFloat(a[0].Expression, index, owner, out var cr, depth + 1))
                {
                    shape = new BmrAoeShape("Circle", MathF.Max(0.5f, cr), 0f, 0f);
                    return true;
                }
                return false;
            case "AOEShapeDonut":
                if (a.Count >= 2
                    && TryEvalFloat(a[0].Expression, index, owner, out var di, depth + 1)
                    && TryEvalFloat(a[1].Expression, index, owner, out var douter, depth + 1))
                {
                    shape = new BmrAoeShape("Donut", MathF.Max(1f, douter), MathF.Max(0.1f, di), 0f);
                    return true;
                }
                return false;
            case "AOEShapeCone":
                if (a.Count >= 2
                    && TryEvalFloat(a[0].Expression, index, owner, out var cor, depth + 1)
                    && TryEvalAngleRad(a[1].Expression, index, owner, out var coa, depth + 1))
                {
                    shape = new BmrAoeShape("Cone", MathF.Max(0.5f, cor), Math.Clamp(MathF.Abs(coa), 0.05f, MathF.PI), 0f);
                    return true;
                }
                return false;
            case "AOEShapeRect":
                if (a.Count >= 2
                    && TryEvalFloat(a[0].Expression, index, owner, out var rlen, depth + 1)
                    && TryEvalFloat(a[1].Expression, index, owner, out var rhw, depth + 1))
                {
                    var back = a.Count >= 3 && TryEvalFloat(a[2].Expression, index, owner, out var rb, depth + 1) ? MathF.Max(0f, rb) : 0f;
                    shape = new BmrAoeShape("Rect", MathF.Max(0.5f, rlen), MathF.Max(0.25f, rhw), back);
                    return true;
                }
                return false;
            case "AOEShapeCross":
                if (a.Count >= 2
                    && TryEvalFloat(a[0].Expression, index, owner, out var xlen, depth + 1)
                    && TryEvalFloat(a[1].Expression, index, owner, out var xhw, depth + 1))
                {
                    shape = new BmrAoeShape("Cross", MathF.Max(0.5f, xlen), MathF.Max(0.25f, xhw), 0f);
                    return true;
                }
                return false;
            case "AOEShapeDonutSector":
                if (a.Count >= 3
                    && TryEvalFloat(a[0].Expression, index, owner, out var dsi, depth + 1)
                    && TryEvalFloat(a[1].Expression, index, owner, out var dso, depth + 1)
                    && TryEvalAngleRad(a[2].Expression, index, owner, out var dsa, depth + 1))
                {
                    // Canonical AE4 order: Param1 = outerRadius, Param2 = innerRadius, Param3 = halfAngleRad.
                    shape = new BmrAoeShape("DonutSector", MathF.Max(1f, dso), MathF.Max(0.1f, dsi), Math.Clamp(MathF.Abs(dsa), 0.05f, MathF.PI));
                    return true;
                }
                return false;
            case "AOEShapeCapsule":
                if (a.Count >= 2
                    && TryEvalFloat(a[0].Expression, index, owner, out var capR, depth + 1)
                    && TryEvalFloat(a[1].Expression, index, owner, out var capLen, depth + 1))
                {
                    shape = new BmrAoeShape("Capsule", MathF.Max(0.5f, capLen), MathF.Max(0.25f, capR), 0f);
                    return true;
                }
                return false;
            default:
                return false;
        }
    }

    internal static bool TryEvalVector2(ExpressionSyntax expr, NamespaceIndex index, string owner, out Vector2 result, int depth = 0)
    {
        result = Vector2.Zero;
        if (depth > MaxEvalDepth)
            return false;

        if (expr is ParenthesizedExpressionSyntax par)
            return TryEvalVector2(par.Expression, index, owner, out result, depth + 1);

        if (expr is CastExpressionSyntax cast)
            return TryEvalVector2(cast.Expression, index, owner, out result, depth + 1);

        if (expr is InvocationExpressionSyntax inv && inv.Expression is MemberAccessExpressionSyntax invMa
            && invMa.Name.Identifier.ValueText is "Quantized")
        {
            return TryEvalVector2(invMa.Expression, index, owner, out result, depth + 1);
        }

        if (expr is IdentifierNameSyntax id && index.TryGetStaticMember(owner, owner, id.Identifier.ValueText, out var f))
            return TryEvalVector2(f, index, owner, out result, depth + 1);

        if (expr is MemberAccessExpressionSyntax ma)
        {
            var leftType = LastSegment(ma.Expression.ToString());
            var member = ma.Name.Identifier.ValueText;
            if (index.StaticFields.TryGetValue($"{leftType}.{member}", out var mf)
                || index.StaticFields.TryGetValue(ma.ToString(), out mf))
                return TryEvalVector2(mf, index, leftType, out result, depth + 1);
            if (string.Equals(member, "Center", StringComparison.Ordinal))
            {
                var tempSpec = new BmrArenaSpec();
                TryParseArenaBoundsExpr(ma.Expression, index, owner, tempSpec, depth + 1);
                if (tempSpec.CenterResolved)
                {
                    result = tempSpec.CenterXZ;
                    return true;
                }
            }
            if (index.TryGetStaticMember(owner, owner, member, out mf))
                return TryEvalVector2(mf, index, leftType, out result, depth + 1);
        }

        if (expr is BinaryExpressionSyntax bin)
        {
            if (TryEvalVector2(bin.Left, index, owner, out var l, depth + 1)
                && TryEvalVector2(bin.Right, index, owner, out var r, depth + 1))
            {
                if (bin.IsKind(SyntaxKind.AddExpression)) { result = l + r; return true; }
                if (bin.IsKind(SyntaxKind.SubtractExpression)) { result = l - r; return true; }
            }
            return false;
        }

        if (expr is BaseObjectCreationExpressionSyntax obj && obj.ArgumentList is { Arguments.Count: >= 2 } al)
        {
            if (TryEvalFloat(al.Arguments[0].Expression, index, owner, out var x, depth + 1)
                && TryEvalFloat(al.Arguments[1].Expression, index, owner, out var z, depth + 1))
            {
                result = new Vector2(x, z);
                return true;
            }
        }
        return false;
    }

    internal static bool TryEvalAngleRad(ExpressionSyntax expr, NamespaceIndex index, string owner, out float rad, int depth = 0)
    {
        rad = 0f;
        if (depth > MaxEvalDepth)
            return false;

        if (expr is ParenthesizedExpressionSyntax par)
            return TryEvalAngleRad(par.Expression, index, owner, out rad, depth + 1);

        if (expr is PrefixUnaryExpressionSyntax pu && pu.IsKind(SyntaxKind.UnaryMinusExpression))
        {
            if (TryEvalAngleRad(pu.Operand, index, owner, out var inner, depth + 1))
            {
                rad = -inner;
                return true;
            }
            return false;
        }

        if (expr is PrefixUnaryExpressionSyntax pup && pup.IsKind(SyntaxKind.UnaryPlusExpression))
            return TryEvalAngleRad(pup.Operand, index, owner, out rad, depth + 1);

        if (expr is InvocationExpressionSyntax inv && inv.Expression is MemberAccessExpressionSyntax ma)
        {
            var mName = ma.Name.Identifier.ValueText;
            if (mName == "Degrees" && TryEvalFloat(ma.Expression, index, owner, out var deg, depth + 1))
            {
                rad = deg * (MathF.PI / 180f);
                return true;
            }
            if (mName == "Radians" && TryEvalFloat(ma.Expression, index, owner, out var r, depth + 1))
            {
                rad = r;
                return true;
            }
            if (mName == "FromDegrees" && inv.ArgumentList.Arguments.Count >= 1
                && TryEvalFloat(inv.ArgumentList.Arguments[0].Expression, index, owner, out var fdeg, depth + 1))
            {
                rad = fdeg * (MathF.PI / 180f);
                return true;
            }
            if (mName == "FromRadians" && inv.ArgumentList.Arguments.Count >= 1
                && TryEvalFloat(inv.ArgumentList.Arguments[0].Expression, index, owner, out var frad, depth + 1))
            {
                rad = frad;
                return true;
            }
        }

        if (expr is IdentifierNameSyntax id && index.TryGetStaticMember(owner, owner, id.Identifier.ValueText, out var f))
            return TryEvalAngleRad(f, index, owner, out rad, depth + 1);

        if (expr is MemberAccessExpressionSyntax propMa)
        {
            var leftType = LastSegment(propMa.Expression.ToString());
            var member = propMa.Name.Identifier.ValueText;
            if (member == "Rad")
                return TryEvalAngleRad(propMa.Expression, index, owner, out rad, depth + 1);
            if (index.StaticFields.TryGetValue($"{leftType}.{member}", out var mf)
                || index.StaticFields.TryGetValue(propMa.ToString(), out mf))
                return TryEvalAngleRad(mf, index, leftType, out rad, depth + 1);
        }

        if (expr is BinaryExpressionSyntax bin)
        {
            if (bin.IsKind(SyntaxKind.AddExpression) || bin.IsKind(SyntaxKind.SubtractExpression))
            {
                if (TryEvalAngleRad(bin.Left, index, owner, out var al, depth + 1)
                    && TryEvalAngleRad(bin.Right, index, owner, out var ar, depth + 1))
                {
                    rad = bin.IsKind(SyntaxKind.AddExpression) ? al + ar : al - ar;
                    return true;
                }
            }
            else if (bin.IsKind(SyntaxKind.MultiplyExpression))
            {
                if (TryEvalAngleRad(bin.Left, index, owner, out var ml, depth + 1)
                    && TryEvalFloat(bin.Right, index, owner, out var mr, depth + 1))
                {
                    rad = ml * mr;
                    return true;
                }
                if (TryEvalFloat(bin.Left, index, owner, out var ml2, depth + 1)
                    && TryEvalAngleRad(bin.Right, index, owner, out var mr2, depth + 1))
                {
                    rad = ml2 * mr2;
                    return true;
                }
            }
            else if (bin.IsKind(SyntaxKind.DivideExpression))
            {
                if (TryEvalAngleRad(bin.Left, index, owner, out var dl, depth + 1)
                    && TryEvalFloat(bin.Right, index, owner, out var dr, depth + 1)
                    && MathF.Abs(dr) > 1e-6f)
                {
                    rad = dl / dr;
                    return true;
                }
            }
        }

        return TryEvalFloat(expr, index, owner, out rad, depth + 1);
    }

    internal static bool TryEvalFloat(ExpressionSyntax expr, NamespaceIndex index, string owner, out float value, int depth = 0)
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
                if (TryEvalFloat(pu.Operand, index, owner, out var neg, depth + 1)) { value = -neg; return true; }
                return false;
            case PrefixUnaryExpressionSyntax pu when pu.IsKind(SyntaxKind.UnaryPlusExpression):
                return TryEvalFloat(pu.Operand, index, owner, out value, depth + 1);
            case CastExpressionSyntax cast:
                return TryEvalFloat(cast.Expression, index, owner, out value, depth + 1);
            case ParenthesizedExpressionSyntax par:
                return TryEvalFloat(par.Expression, index, owner, out value, depth + 1);
            case IdentifierNameSyntax id:
                if (index.TryGetStaticMember(owner, owner, id.Identifier.ValueText, out var f))
                    return TryEvalFloat(f, index, owner, out value, depth + 1);
                return false;
            case MemberAccessExpressionSyntax ma:
            {
                var left = LastSegment(ma.Expression.ToString());
                var member = ma.Name.Identifier.ValueText;
                if (left is "MathF" or "Math")
                {
                    if (member == "PI") { value = MathF.PI; return true; }
                    if (member == "Tau") { value = MathF.Tau; return true; }
                }
                if (member == "Rad")
                    return TryEvalAngleRad(ma.Expression, index, owner, out value, depth + 1);
                if (index.StaticFields.TryGetValue($"{left}.{member}", out var mf)
                    || index.StaticFields.TryGetValue(ma.ToString(), out mf)
                    || index.TryGetStaticMember(owner, owner, member, out mf))
                    return TryEvalFloat(mf, index, left, out value, depth + 1);
                return false;
            }
            case InvocationExpressionSyntax inv when inv.Expression is MemberAccessExpressionSyntax invMa:
            {
                var left = LastSegment(invMa.Expression.ToString());
                var mName = invMa.Name.Identifier.ValueText;
                if (left is "MathF" or "Math" && inv.ArgumentList.Arguments.Count >= 1
                    && TryEvalFloat(inv.ArgumentList.Arguments[0].Expression, index, owner, out var argVal, depth + 1))
                {
                    if (mName == "Sqrt" && argVal >= 0f) { value = MathF.Sqrt(argVal); return true; }
                    if (mName == "Abs") { value = MathF.Abs(argVal); return true; }
                }
                if (mName == "Degrees" && TryEvalFloat(invMa.Expression, index, owner, out var deg, depth + 1))
                {
                    value = deg * (MathF.PI / 180f);
                    return true;
                }
                if (mName == "Radians")
                    return TryEvalFloat(invMa.Expression, index, owner, out value, depth + 1);
                if (mName == "FromDegrees" && inv.ArgumentList.Arguments.Count >= 1
                    && TryEvalFloat(inv.ArgumentList.Arguments[0].Expression, index, owner, out var fdeg, depth + 1))
                {
                    value = fdeg * (MathF.PI / 180f);
                    return true;
                }
                if (mName == "FromRadians" && inv.ArgumentList.Arguments.Count >= 1)
                    return TryEvalFloat(inv.ArgumentList.Arguments[0].Expression, index, owner, out value, depth + 1);
                return false;
            }
            case BinaryExpressionSyntax bin:
                if (TryEvalFloat(bin.Left, index, owner, out var l, depth + 1)
                    && TryEvalFloat(bin.Right, index, owner, out var r, depth + 1))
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

    internal static bool TryEvalInt(ExpressionSyntax expr, NamespaceIndex index, string owner, out int value, int depth = 0)
    {
        value = 0;
        if (depth > MaxEvalDepth)
            return false;
        if (TryEvalUInt(expr, index, owner, out var u, depth))
        {
            value = unchecked((int)u);
            return true;
        }
        if (expr is PrefixUnaryExpressionSyntax pu && pu.IsKind(SyntaxKind.UnaryMinusExpression)
            && TryEvalUInt(pu.Operand, index, owner, out var un, depth + 1))
        {
            value = -unchecked((int)un);
            return true;
        }
        return false;
    }

    internal static bool TryEvalUInt(ExpressionSyntax expr, NamespaceIndex index, string owner, out uint value, int depth = 0)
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
                return TryEvalUInt(cast.Expression, index, owner, out value, depth + 1);
            case ParenthesizedExpressionSyntax par:
                return TryEvalUInt(par.Expression, index, owner, out value, depth + 1);
            case MemberAccessExpressionSyntax ma:
            {
                var left = LastSegment(ma.Expression.ToString());
                var member = ma.Name.Identifier.ValueText;
                if (index.Enums.TryGetValue(left, out var dict) && dict.TryGetValue(member, out value))
                    return true;
                if (index.StaticFields.TryGetValue($"{left}.{member}", out var sf)
                    || index.StaticFields.TryGetValue(ma.ToString(), out sf))
                    return TryEvalUInt(sf, index, left, out value, depth + 1);
                return false;
            }
            case IdentifierNameSyntax id:
                if (index.TryGetStaticMember(owner, owner, id.Identifier.ValueText, out var f))
                    return TryEvalUInt(f, index, owner, out value, depth + 1);
                return false;
            case BinaryExpressionSyntax bin:
                if (TryEvalUInt(bin.Left, index, owner, out var l, depth + 1)
                    && TryEvalUInt(bin.Right, index, owner, out var r, depth + 1))
                {
                    if (bin.IsKind(SyntaxKind.AddExpression)) { value = unchecked(l + r); return true; }
                    if (bin.IsKind(SyntaxKind.SubtractExpression)) { value = unchecked(l - r); return true; }
                    if (bin.IsKind(SyntaxKind.BitwiseOrExpression)) { value = l | r; return true; }
                    if (bin.IsKind(SyntaxKind.LeftShiftExpression)) { value = l << (int)(r & 31u); return true; }
                }
                return false;
            default:
                return false;
        }
    }

    private static bool TryEvalUIntSimple(ExpressionSyntax expr, Dictionary<string, uint> selfEnum, out uint value)
    {
        value = 0u;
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
                return TryEvalUIntSimple(cast.Expression, selfEnum, out value);
            case IdentifierNameSyntax id:
                return selfEnum.TryGetValue(id.Identifier.ValueText, out value);
            default:
                return false;
        }
    }

    private static string GetCreatedTypeName(BaseObjectCreationExpressionSyntax obj, string fallback) =>
        obj switch
        {
            ObjectCreationExpressionSyntax oc => oc.Type.ToString(),
            _ => fallback
        };

    internal static string LastSegment(string dotted)
    {
        var idx = dotted.LastIndexOf('.');
        return idx >= 0 ? dotted[(idx + 1)..] : dotted;
    }

    internal static string StripGenericArgs(string name)
    {
        var idx = name.IndexOf('<');
        return idx >= 0 ? name[..idx] : name;
    }
}
