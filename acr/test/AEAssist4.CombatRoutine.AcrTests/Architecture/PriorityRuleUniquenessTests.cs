using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 静态校验 <c>acr/src</c> 全部 <c>PriorityRule&lt;T&gt;</c> 与 <c>PriorityPhase&lt;T&gt;</c> 规则表的规则标识：
/// 确保每条规则标识非空且同一规则表/阶段表内无重复，同时允许互斥表与 <c>SubChain</c> 回退共享标识。
/// </summary>
public sealed class PriorityRuleUniquenessTests
{
    private static readonly CSharpParseOptions ParseOptions =
        CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest);

    /// <summary>扫描 <c>acr/src</c> 全部 C# 源码并校验每张规则表与阶段表的标识非空且表内唯一。</summary>
    [Fact]
    public void AllAcrSourcePriorityRuleTablesAndPhasesHaveNonEmptyUniqueIds()
    {
        var acrSrcRoot = Path.Combine(RepositoryRoots.Find(), "src");
        Assert.True(Directory.Exists(acrSrcRoot), $"ACR source root not found: {acrSrcRoot}");

        var sourceFiles = Directory.EnumerateFiles(acrSrcRoot, "*.cs", SearchOption.AllDirectories)
            .Where(path => !IsBuildOutputPath(acrSrcRoot, path))
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        Assert.True(sourceFiles.Length > 0, $"No C# source files found under {acrSrcRoot}");

        var cancellationToken = TestContext.Current.CancellationToken;
        var summary = new ValidationSummary();

        foreach (var filePath in sourceFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var source = File.ReadAllText(filePath);
            var relativePath = Path.GetRelativePath(acrSrcRoot, filePath).Replace('\\', '/');
            ValidateSource(source, relativePath, summary, cancellationToken);
        }

        Assert.True(summary.RuleTableCount > 0, "Expected at least one PriorityRule<T> table in acr/src.");
        Assert.True(summary.PhaseTableCount > 0, "Expected at least one PriorityPhase<T> table in acr/src.");
        Assert.True(summary.RuleEntryCount > 0, "Expected at least one PriorityRule/PriorityPhase rule entry in acr/src.");
        Assert.Empty(summary.Violations);
    }

    /// <summary>验证校验器能捕获同表重复标识与空白标识，且不误报跨表复用及 <c>SubChain</c> 回退共享标识。</summary>
    [Fact]
    public void ValidatorCatchesDuplicatesAndWhitespaceButAllowsCrossTableAndSubChainReuse()
    {
        const string badSource = """
            namespace Sample;

            internal static class BrokenRules
            {
                private const string SharedConstId = "job.gcd.dup-const";

                private static readonly PriorityRule<Ctx>[] BadRules =
                [
                    new("job.gcd.dup-const", Eval),
                    new(SharedConstId, Eval),
                    new("   ", Eval),
                ];

                private static readonly PriorityPhase<Ctx> Standalone =
                    PriorityPhase<Ctx>.Rule("job.gcd.phase-dup", Eval);

                private static readonly PriorityPhase<Ctx>[] BadPhases =
                [
                    Standalone,
                    PriorityPhase<Ctx>.Rule("job.gcd.phase-dup", Eval),
                    PriorityPhase<Ctx>.Rule("", Eval),
                    PriorityPhase<Ctx>.SubChain(null, SubEval, "  "),
                ];
            }
            """;

        var badSummary = new ValidationSummary();
        ValidateSource(badSource, "BrokenRules.cs", badSummary, TestContext.Current.CancellationToken);

        Assert.Contains(badSummary.Violations, v => v.Contains("Duplicate PriorityRule Id 'job.gcd.dup-const'", StringComparison.Ordinal));
        Assert.Contains(badSummary.Violations, v => v.Contains("PriorityRule Id must not be empty or whitespace", StringComparison.Ordinal));
        Assert.Contains(badSummary.Violations, v => v.Contains("Duplicate PriorityPhase.Rule Id 'job.gcd.phase-dup'", StringComparison.Ordinal));
        Assert.Contains(badSummary.Violations, v => v.Contains("PriorityPhase.Rule Id must not be empty or whitespace", StringComparison.Ordinal));
        Assert.Contains(badSummary.Violations, v => v.Contains("PriorityPhase.SubChain fallbackRuleId must not be empty or whitespace", StringComparison.Ordinal));

        const string validSource = """
            namespace Sample;

            internal static class ValidRules
            {
                private const string SharedWaitId = "job.gcd.wait";

                private static readonly PriorityRule<Ctx>[] TableA =
                [
                    new("job.gcd.shared", Eval),
                ];

                private static readonly PriorityRule<Ctx>[] TableB =
                [
                    new("job.gcd.shared", Eval),
                ];

                private static readonly PriorityPhase<Ctx>[] Phases =
                [
                    PriorityPhase<Ctx>.SubChain(null, SubEval, SharedWaitId),
                    PriorityPhase<Ctx>.Rule(SharedWaitId, Eval),
                    PriorityPhase<Ctx>.Rule("job.gcd.shared", Eval),
                    PriorityPhase<Ctx>.Table(null, TableA),
                ];
            }
            """;

        var validSummary = new ValidationSummary();
        ValidateSource(validSource, "ValidRules.cs", validSummary, TestContext.Current.CancellationToken);
        Assert.Empty(validSummary.Violations);
    }

    private static bool IsBuildOutputPath(string rootPath, string filePath)
    {
        var relative = Path.GetRelativePath(rootPath, filePath);
        var segments = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        foreach (var segment in segments)
        {
            if (string.Equals(segment, "bin", StringComparison.OrdinalIgnoreCase)
                || string.Equals(segment, "obj", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static void ValidateSource(
        string source,
        string displayPath,
        ValidationSummary summary,
        CancellationToken cancellationToken)
    {
        var tree = CSharpSyntaxTree.ParseText(source, ParseOptions, path: displayPath, cancellationToken: cancellationToken);
        var root = tree.GetCompilationUnitRoot(cancellationToken);
        var emptyConstants = new Dictionary<string, string>(StringComparer.Ordinal);
        var visitedInitializers = new HashSet<SyntaxNode>();

        foreach (var member in root.Members)
        {
            if (member is BaseNamespaceDeclarationSyntax ns)
            {
                InspectNamespace(ns, emptyConstants, displayPath, visitedInitializers, summary);
            }
            else if (member is TypeDeclarationSyntax typeDecl)
            {
                InspectType(typeDecl, emptyConstants, displayPath, visitedInitializers, summary);
            }
        }
    }

    private static void InspectNamespace(
        BaseNamespaceDeclarationSyntax ns,
        IReadOnlyDictionary<string, string> inheritedConstants,
        string displayPath,
        HashSet<SyntaxNode> visitedInitializers,
        ValidationSummary summary)
    {
        foreach (var member in ns.Members)
        {
            if (member is BaseNamespaceDeclarationSyntax nestedNs)
            {
                InspectNamespace(nestedNs, inheritedConstants, displayPath, visitedInitializers, summary);
            }
            else if (member is TypeDeclarationSyntax typeDecl)
            {
                InspectType(typeDecl, inheritedConstants, displayPath, visitedInitializers, summary);
            }
        }
    }

    private static void InspectType(
        TypeDeclarationSyntax typeDecl,
        IReadOnlyDictionary<string, string> inheritedConstants,
        string displayPath,
        HashSet<SyntaxNode> visitedInitializers,
        ValidationSummary summary)
    {
        var constants = CollectConstants(typeDecl, inheritedConstants);
        var standalonePhases = new Dictionary<string, StandalonePhaseInfo>(StringComparer.Ordinal);

        foreach (var member in typeDecl.Members)
        {
            if (member is TypeDeclarationSyntax nestedType)
            {
                InspectType(nestedType, constants, displayPath, visitedInitializers, summary);
                continue;
            }

            if (member is FieldDeclarationSyntax field)
            {
                InspectVariableDeclaration(
                    field.Declaration,
                    constants,
                    standalonePhases,
                    displayPath,
                    visitedInitializers,
                    summary);
            }
            else if (member is PropertyDeclarationSyntax prop)
            {
                InspectPropertyDeclaration(
                    prop,
                    constants,
                    standalonePhases,
                    displayPath,
                    visitedInitializers,
                    summary);
            }

            InspectFallbackExpressions(member, constants, standalonePhases, displayPath, visitedInitializers, summary);
        }
    }

    private static Dictionary<string, string> CollectConstants(
        TypeDeclarationSyntax typeDecl,
        IReadOnlyDictionary<string, string> inheritedConstants)
    {
        var constants = new Dictionary<string, string>(inheritedConstants, StringComparer.Ordinal);
        foreach (var field in typeDecl.Members.OfType<FieldDeclarationSyntax>())
        {
            if (!field.Modifiers.Any(SyntaxKind.ConstKeyword) || !IsStringType(field.Declaration.Type))
                continue;

            foreach (var declarator in field.Declaration.Variables)
            {
                if (declarator.Initializer?.Value is { } expr
                    && TryResolveStringConstant(expr, constants, out var resolved))
                {
                    constants[declarator.Identifier.ValueText] = resolved;
                }
            }
        }

        return constants;
    }

    private static void InspectVariableDeclaration(
        VariableDeclarationSyntax declaration,
        IReadOnlyDictionary<string, string> constants,
        Dictionary<string, StandalonePhaseInfo> standalonePhases,
        string displayPath,
        HashSet<SyntaxNode> visitedInitializers,
        ValidationSummary summary)
    {
        if (IsCollectionOfGenericType(declaration.Type, "PriorityRule"))
        {
            foreach (var declarator in declaration.Variables)
            {
                if (declarator.Initializer?.Value is { } initExpr)
                {
                    ValidatePriorityRuleInitializer(
                        initExpr,
                        declarator.Identifier.ValueText,
                        constants,
                        displayPath,
                        visitedInitializers,
                        summary);
                }
            }

            return;
        }

        if (IsCollectionOfGenericType(declaration.Type, "PriorityPhase"))
        {
            foreach (var declarator in declaration.Variables)
            {
                if (declarator.Initializer?.Value is { } initExpr)
                {
                    ValidatePriorityPhaseInitializer(
                        initExpr,
                        declarator.Identifier.ValueText,
                        constants,
                        standalonePhases,
                        displayPath,
                        visitedInitializers,
                        summary);
                }
            }

            return;
        }

        if (IsSingleGenericType(declaration.Type, "PriorityPhase"))
        {
            foreach (var declarator in declaration.Variables)
            {
                if (declarator.Initializer?.Value is InvocationExpressionSyntax invocation
                    && TryExtractStandalonePhase(invocation, constants, displayPath, summary) is { } info)
                {
                    standalonePhases[declarator.Identifier.ValueText] = info;
                }
            }
        }
    }

    private static void InspectPropertyDeclaration(
        PropertyDeclarationSyntax property,
        IReadOnlyDictionary<string, string> constants,
        Dictionary<string, StandalonePhaseInfo> standalonePhases,
        string displayPath,
        HashSet<SyntaxNode> visitedInitializers,
        ValidationSummary summary)
    {
        var initExpr = property.Initializer?.Value ?? property.ExpressionBody?.Expression;
        if (initExpr is null)
            return;

        if (IsCollectionOfGenericType(property.Type, "PriorityRule"))
        {
            ValidatePriorityRuleInitializer(
                initExpr,
                property.Identifier.ValueText,
                constants,
                displayPath,
                visitedInitializers,
                summary);
        }
        else if (IsCollectionOfGenericType(property.Type, "PriorityPhase"))
        {
            ValidatePriorityPhaseInitializer(
                initExpr,
                property.Identifier.ValueText,
                constants,
                standalonePhases,
                displayPath,
                visitedInitializers,
                summary);
        }
        else if (IsSingleGenericType(property.Type, "PriorityPhase")
            && initExpr is InvocationExpressionSyntax invocation
            && TryExtractStandalonePhase(invocation, constants, displayPath, summary) is { } info)
        {
            standalonePhases[property.Identifier.ValueText] = info;
        }
    }

    private static void InspectFallbackExpressions(
        MemberDeclarationSyntax member,
        IReadOnlyDictionary<string, string> constants,
        Dictionary<string, StandalonePhaseInfo> standalonePhases,
        string displayPath,
        HashSet<SyntaxNode> visitedInitializers,
        ValidationSummary summary)
    {
        foreach (var node in member.DescendantNodes(static n => n is not TypeDeclarationSyntax))
        {
            switch (node)
            {
                case LocalDeclarationStatementSyntax local:
                    InspectVariableDeclaration(
                        local.Declaration,
                        constants,
                        standalonePhases,
                        displayPath,
                        visitedInitializers,
                        summary);
                    break;

                case ArrayCreationExpressionSyntax arrayCreation when arrayCreation.Initializer is not null:
                    if (IsCollectionOfGenericType(arrayCreation.Type, "PriorityRule"))
                    {
                        ValidatePriorityRuleInitializer(
                            arrayCreation,
                            "<inline>",
                            constants,
                            displayPath,
                            visitedInitializers,
                            summary);
                    }
                    else if (IsCollectionOfGenericType(arrayCreation.Type, "PriorityPhase"))
                    {
                        ValidatePriorityPhaseInitializer(
                            arrayCreation,
                            "<inline>",
                            constants,
                            standalonePhases,
                            displayPath,
                            visitedInitializers,
                            summary);
                    }

                    break;

                case ImplicitArrayCreationExpressionSyntax implicitArray:
                    if (ContainsExplicitPriorityRuleCreation(implicitArray.Initializer))
                    {
                        ValidatePriorityRuleInitializer(
                            implicitArray,
                            "<inline>",
                            constants,
                            displayPath,
                            visitedInitializers,
                            summary);
                    }

                    break;
            }
        }
    }

    private static void ValidatePriorityRuleInitializer(
        ExpressionSyntax initExpr,
        string tableName,
        IReadOnlyDictionary<string, string> constants,
        string displayPath,
        HashSet<SyntaxNode> visitedInitializers,
        ValidationSummary summary)
    {
        var elements = UnwrapInitializerElements(initExpr, out var initializerNode);
        if (elements is null || !visitedInitializers.Add(initializerNode))
            return;

        summary.RuleTableCount++;
        var seenIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var element in elements)
        {
            if (element is not BaseObjectCreationExpressionSyntax creation)
                continue;

            var line = GetLineNumber(creation);
            var idExpr = TryGetArgumentExpression(creation.ArgumentList, "Id", 0);
            if (idExpr is null || !TryResolveStringConstant(idExpr, constants, out var id))
            {
                summary.Violations.Add(
                    $"{displayPath}:{line} ({tableName}): Unable to resolve PriorityRule Id expression '{idExpr}'.");
                continue;
            }

            summary.RuleEntryCount++;

            if (string.IsNullOrWhiteSpace(id))
            {
                summary.Violations.Add(
                    $"{displayPath}:{line} ({tableName}): PriorityRule Id must not be empty or whitespace.");
                continue;
            }

            if (!seenIds.Add(id))
            {
                summary.Violations.Add(
                    $"{displayPath}:{line} ({tableName}): Duplicate PriorityRule Id '{id}' in the same rule table.");
            }
        }
    }

    private static void ValidatePriorityPhaseInitializer(
        ExpressionSyntax initExpr,
        string tableName,
        IReadOnlyDictionary<string, string> constants,
        IReadOnlyDictionary<string, StandalonePhaseInfo> standalonePhases,
        string displayPath,
        HashSet<SyntaxNode> visitedInitializers,
        ValidationSummary summary)
    {
        var elements = UnwrapInitializerElements(initExpr, out var initializerNode);
        if (elements is null || !visitedInitializers.Add(initializerNode))
            return;

        summary.PhaseTableCount++;
        var seenRuleIds = new HashSet<string>(StringComparer.Ordinal);
        var seenSubChainFallbackIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var element in elements)
        {
            if (element is IdentifierNameSyntax ident
                && standalonePhases.TryGetValue(ident.Identifier.ValueText, out var standalone))
            {
                var identLine = GetLineNumber(ident);
                summary.RuleEntryCount++;
                if (standalone.IsSubChainFallback)
                {
                    if (!seenSubChainFallbackIds.Add(standalone.Id))
                    {
                        summary.Violations.Add(
                            $"{displayPath}:{identLine} ({tableName}): Duplicate PriorityPhase.SubChain fallbackRuleId '{standalone.Id}' in the same phase table.");
                    }
                }
                else if (!seenRuleIds.Add(standalone.Id))
                {
                    summary.Violations.Add(
                        $"{displayPath}:{identLine} ({tableName}): Duplicate PriorityPhase.Rule Id '{standalone.Id}' in the same phase table.");
                }

                continue;
            }

            if (element is not InvocationExpressionSyntax invocation
                || invocation.Expression is not MemberAccessExpressionSyntax memberAccess)
            {
                continue;
            }

            var methodName = memberAccess.Name.Identifier.ValueText;
            var line = GetLineNumber(invocation);

            if (string.Equals(methodName, "Rule", StringComparison.Ordinal))
            {
                var idExpr = TryGetArgumentExpression(invocation.ArgumentList, "id", 0);
                if (idExpr is null || !TryResolveStringConstant(idExpr, constants, out var id))
                {
                    summary.Violations.Add(
                        $"{displayPath}:{line} ({tableName}): Unable to resolve PriorityPhase.Rule id expression '{idExpr}'.");
                    continue;
                }

                summary.RuleEntryCount++;

                if (string.IsNullOrWhiteSpace(id))
                {
                    summary.Violations.Add(
                        $"{displayPath}:{line} ({tableName}): PriorityPhase.Rule Id must not be empty or whitespace.");
                    continue;
                }

                if (!seenRuleIds.Add(id))
                {
                    summary.Violations.Add(
                        $"{displayPath}:{line} ({tableName}): Duplicate PriorityPhase.Rule Id '{id}' in the same phase table.");
                }
            }
            else if (string.Equals(methodName, "SubChain", StringComparison.Ordinal))
            {
                var fallbackExpr = TryGetArgumentExpression(invocation.ArgumentList, "fallbackRuleId", 2);
                if (fallbackExpr is null || fallbackExpr.IsKind(SyntaxKind.NullLiteralExpression))
                    continue;

                if (!TryResolveStringConstant(fallbackExpr, constants, out var fallbackId))
                {
                    summary.Violations.Add(
                        $"{displayPath}:{line} ({tableName}): Unable to resolve PriorityPhase.SubChain fallbackRuleId expression '{fallbackExpr}'.");
                    continue;
                }

                summary.RuleEntryCount++;

                if (string.IsNullOrWhiteSpace(fallbackId))
                {
                    summary.Violations.Add(
                        $"{displayPath}:{line} ({tableName}): PriorityPhase.SubChain fallbackRuleId must not be empty or whitespace.");
                    continue;
                }

                if (!seenSubChainFallbackIds.Add(fallbackId))
                {
                    summary.Violations.Add(
                        $"{displayPath}:{line} ({tableName}): Duplicate PriorityPhase.SubChain fallbackRuleId '{fallbackId}' in the same phase table.");
                }
            }
            else if (string.Equals(methodName, "Table", StringComparison.Ordinal))
            {
                var rulesExpr = TryGetArgumentExpression(invocation.ArgumentList, "rules", 1);
                if (rulesExpr is CollectionExpressionSyntax or ArrayCreationExpressionSyntax or ImplicitArrayCreationExpressionSyntax)
                {
                    ValidatePriorityRuleInitializer(
                        rulesExpr,
                        $"{tableName}.Table",
                        constants,
                        displayPath,
                        visitedInitializers,
                        summary);
                }
            }
        }
    }

    private static StandalonePhaseInfo? TryExtractStandalonePhase(
        InvocationExpressionSyntax invocation,
        IReadOnlyDictionary<string, string> constants,
        string displayPath,
        ValidationSummary summary)
    {
        if (invocation.Expression is not MemberAccessExpressionSyntax memberAccess)
            return null;

        var methodName = memberAccess.Name.Identifier.ValueText;
        var line = GetLineNumber(invocation);

        if (string.Equals(methodName, "Rule", StringComparison.Ordinal))
        {
            var idExpr = TryGetArgumentExpression(invocation.ArgumentList, "id", 0);
            if (idExpr is null || !TryResolveStringConstant(idExpr, constants, out var id))
            {
                summary.Violations.Add(
                    $"{displayPath}:{line}: Unable to resolve standalone PriorityPhase.Rule id expression '{idExpr}'.");
                return null;
            }

            summary.RuleEntryCount++;

            if (string.IsNullOrWhiteSpace(id))
            {
                summary.Violations.Add(
                    $"{displayPath}:{line}: Standalone PriorityPhase.Rule Id must not be empty or whitespace.");
                return null;
            }

            return new StandalonePhaseInfo(id, IsSubChainFallback: false);
        }

        if (string.Equals(methodName, "SubChain", StringComparison.Ordinal))
        {
            var fallbackExpr = TryGetArgumentExpression(invocation.ArgumentList, "fallbackRuleId", 2);
            if (fallbackExpr is null || fallbackExpr.IsKind(SyntaxKind.NullLiteralExpression))
                return null;

            if (!TryResolveStringConstant(fallbackExpr, constants, out var fallbackId))
            {
                summary.Violations.Add(
                    $"{displayPath}:{line}: Unable to resolve standalone PriorityPhase.SubChain fallbackRuleId expression '{fallbackExpr}'.");
                return null;
            }

            summary.RuleEntryCount++;

            if (string.IsNullOrWhiteSpace(fallbackId))
            {
                summary.Violations.Add(
                    $"{displayPath}:{line}: Standalone PriorityPhase.SubChain fallbackRuleId must not be empty or whitespace.");
                return null;
            }

            return new StandalonePhaseInfo(fallbackId, IsSubChainFallback: true);
        }

        return null;
    }

    private static IReadOnlyList<ExpressionSyntax>? UnwrapInitializerElements(
        ExpressionSyntax initExpr,
        out SyntaxNode initializerNode)
    {
        switch (initExpr)
        {
            case CollectionExpressionSyntax collection:
                initializerNode = collection;
                return collection.Elements
                    .OfType<ExpressionElementSyntax>()
                    .Select(static e => e.Expression)
                    .ToArray();

            case ArrayCreationExpressionSyntax arrayCreation when arrayCreation.Initializer is not null:
                initializerNode = arrayCreation.Initializer;
                return arrayCreation.Initializer.Expressions.ToArray();

            case ImplicitArrayCreationExpressionSyntax implicitArray:
                initializerNode = implicitArray.Initializer;
                return implicitArray.Initializer.Expressions.ToArray();

            case InitializerExpressionSyntax initializer:
                initializerNode = initializer;
                return initializer.Expressions.ToArray();

            default:
                initializerNode = initExpr;
                return null;
        }
    }

    private static bool ContainsExplicitPriorityRuleCreation(InitializerExpressionSyntax initializer)
    {
        foreach (var expr in initializer.Expressions)
        {
            if (expr is ObjectCreationExpressionSyntax creation && IsSingleGenericType(creation.Type, "PriorityRule"))
                return true;
        }

        return false;
    }

    private static bool IsCollectionOfGenericType(TypeSyntax? type, string genericTypeName)
    {
        if (type is ArrayTypeSyntax arrayType)
            return IsSingleGenericType(arrayType.ElementType, genericTypeName);

        if (UnwrapSimpleName(type) is GenericNameSyntax wrapper
            && wrapper.TypeArgumentList.Arguments.Count == 1
            && wrapper.Identifier.ValueText is "ReadOnlySpan" or "Span" or "ImmutableArray" or "IReadOnlyList" or "IReadOnlyCollection")
        {
            return IsSingleGenericType(wrapper.TypeArgumentList.Arguments[0], genericTypeName);
        }

        return false;
    }

    private static bool IsSingleGenericType(TypeSyntax? type, string genericTypeName) =>
        UnwrapSimpleName(type) is GenericNameSyntax generic
        && generic.TypeArgumentList.Arguments.Count == 1
        && string.Equals(generic.Identifier.ValueText, genericTypeName, StringComparison.Ordinal);

    private static SimpleNameSyntax? UnwrapSimpleName(TypeSyntax? type) => type switch
    {
        SimpleNameSyntax simple => simple,
        QualifiedNameSyntax qualified => UnwrapSimpleName(qualified.Right),
        AliasQualifiedNameSyntax aliasQualified => aliasQualified.Name,
        _ => null,
    };

    private static bool IsStringType(TypeSyntax? type) => type switch
    {
        PredefinedTypeSyntax predefined => predefined.Keyword.IsKind(SyntaxKind.StringKeyword),
        IdentifierNameSyntax ident => string.Equals(ident.Identifier.ValueText, "String", StringComparison.Ordinal),
        QualifiedNameSyntax qualified => string.Equals(qualified.Right.Identifier.ValueText, "String", StringComparison.Ordinal),
        _ => false,
    };

    private static ExpressionSyntax? TryGetArgumentExpression(
        ArgumentListSyntax? argumentList,
        string parameterName,
        int positionalIndex)
    {
        if (argumentList is null)
            return null;

        foreach (var arg in argumentList.Arguments)
        {
            if (arg.NameColon is not null
                && string.Equals(arg.NameColon.Name.Identifier.ValueText, parameterName, StringComparison.Ordinal))
            {
                return arg.Expression;
            }
        }

        var index = 0;
        foreach (var arg in argumentList.Arguments)
        {
            if (arg.NameColon is not null)
                break;

            if (index == positionalIndex)
                return arg.Expression;

            index++;
        }

        return null;
    }

    private static bool TryResolveStringConstant(
        ExpressionSyntax expression,
        IReadOnlyDictionary<string, string> constants,
        out string value)
    {
        switch (expression)
        {
            case ParenthesizedExpressionSyntax parens:
                return TryResolveStringConstant(parens.Expression, constants, out value);

            case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression):
                value = literal.Token.ValueText;
                return true;

            case IdentifierNameSyntax ident when constants.TryGetValue(ident.Identifier.ValueText, out var constValue):
                value = constValue;
                return true;

            case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AddExpression):
                if (TryResolveStringConstant(binary.Left, constants, out var left)
                    && TryResolveStringConstant(binary.Right, constants, out var right))
                {
                    value = left + right;
                    return true;
                }

                break;
        }

        value = string.Empty;
        return false;
    }

    private static int GetLineNumber(SyntaxNode node) =>
        node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

    private readonly record struct StandalonePhaseInfo(string Id, bool IsSubChainFallback);

    private sealed class ValidationSummary
    {
        public int RuleTableCount { get; set; }
        public int PhaseTableCount { get; set; }
        public int RuleEntryCount { get; set; }
        public List<string> Violations { get; } = [];
    }
}
