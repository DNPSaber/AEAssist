using System.Globalization;
using System.Numerics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AEAssist4.DutyDataGen.Bmr;

/// <summary>
/// 基于 Roslyn CSharpSyntaxTree 的 BossModReborn 首领模块解析器。
/// 按命名空间索引枚举与类以准确解析多文件副本，严格过滤 <c>GroupType == BossModuleInfo.GroupType.CFC</c>，
/// 并在组件或模块使用未转译逻辑时输出结构化自定义逻辑标记。
/// </summary>
internal sealed partial class BmrAstParser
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
}
