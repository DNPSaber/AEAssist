using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace AEAssist4.Analyzers;

/// <summary>
/// AEAS0011：生产侧禁用互斥原语、线程局部隐式状态与跨会话泄漏的可变静态状态/静态可变集合。
/// 单线程下互斥原语（<c>lock</c>、<c>Monitor</c>、<c>Lock</c>、<c>SpinLock</c>、<c>Concurrent*</c>、<c>[ThreadStatic]</c>、<c>AsyncLocal</c>、<c>ThreadLocal</c>）无正确性收益；
/// 可变 <c>static</c> 字段与运行期可改写的静态集合（<c>Dictionary</c>/<c>HashSet</c>/<c>List</c>/<c>Queue</c>/<c>Stack</c>）会跨 ALC 会话或重载泄漏状态。
/// 允许 <c>Volatile</c> / <c>Interlocked</c>（用于发布不可变快照或单调代数序号）与编译期/类加载期构造后只读查询的私有静态字典/集合查找表；
/// 后台 IO 接缝需在类型上标 <c>[SuppressMessage("AEAssist4", "AEAS0011", Justification = "...")]</c> 显式豁免。
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NoSharedMutableStateAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "AEAS0011";

    private static readonly ImmutableHashSet<string> PureCollectionReadMembers = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "TryGetValue",
        "ContainsKey",
        "ContainsValue",
        "Contains",
        "GetValueOrDefault",
        "Count",
        "Comparer",
        "Keys",
        "Values",
        "GetEnumerator",
        "CopyTo",
        "BinarySearch",
        "IndexOf",
        "LastIndexOf",
        "Find",
        "FindAll",
        "FindIndex",
        "FindLast",
        "FindLastIndex",
        "Exists",
        "TrueForAll",
        "Peek",
        "TryPeek",
        "IsSubsetOf",
        "IsSupersetOf",
        "IsProperSubsetOf",
        "IsProperSupersetOf",
        "Overlaps",
        "SetEquals",
        "ToString",
        "GetHashCode",
        "Equals");

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        title: "生产侧禁用互斥原语与可变静态状态",
        messageFormat: "生产侧不得使用 {0}：状态只归框架线程与实例会话；确属后台 IO 接缝的，在类型上标 [SuppressMessage(\"AEAssist4\", \"AEAS0011\", Justification = \"…\")]",
        category: "Threading",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "单线程生产侧不得使用 lock、Monitor、Lock、SpinLock、Concurrent 集合、ThreadStatic/AsyncLocal/ThreadLocal 及跨会话可变静态状态。");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics
        => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        // 生成的 partial 可能改写用户声明的私有字段，只分析引用，不向生成文件报错。
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(OnCompilationStart);
    }

    private static void OnCompilationStart(CompilationStartAnalysisContext context)
    {
        var symbols = new WellKnownSymbols(context.Compilation);

        context.RegisterSymbolStartAction(ctx => AnalyzeStaticMemberUses(ctx, symbols), SymbolKind.NamedType);
        context.RegisterSyntaxNodeAction(AnalyzeLock, SyntaxKind.LockStatement);
        context.RegisterSyntaxNodeAction(
            ctx => AnalyzeAttribute(ctx, symbols),
            SyntaxKind.Attribute);
        context.RegisterSyntaxNodeAction(
            ctx => AnalyzeFieldDeclaration(ctx, symbols),
            SyntaxKind.FieldDeclaration);
        context.RegisterSyntaxNodeAction(
            ctx => AnalyzeEventFieldDeclaration(ctx, symbols),
            SyntaxKind.EventFieldDeclaration);
        context.RegisterSyntaxNodeAction(
            ctx => AnalyzeEventDeclaration(ctx, symbols),
            SyntaxKind.EventDeclaration);
        context.RegisterSyntaxNodeAction(
            ctx => AnalyzePropertyDeclaration(ctx, symbols),
            SyntaxKind.PropertyDeclaration);
        context.RegisterSyntaxNodeAction(
            ctx => AnalyzeLocalDeclaration(ctx, symbols),
            SyntaxKind.LocalDeclarationStatement);
        context.RegisterSyntaxNodeAction(
            ctx => AnalyzeParameter(ctx, symbols),
            SyntaxKind.Parameter);
        context.RegisterSyntaxNodeAction(
            ctx => AnalyzeObjectCreation(ctx, symbols),
            SyntaxKind.ObjectCreationExpression,
            SyntaxKind.ImplicitObjectCreationExpression);
        if (symbols.HasAnyForbiddenMemberOwner)
        {
            context.RegisterSyntaxNodeAction(
                ctx => AnalyzeInvocation(ctx, symbols),
                SyntaxKind.InvocationExpression);
            context.RegisterSyntaxNodeAction(
                ctx => AnalyzeMemberAccess(ctx, symbols),
                SyntaxKind.SimpleMemberAccessExpression);
            context.RegisterSyntaxNodeAction(
                ctx => AnalyzeMemberBinding(ctx, symbols),
                SyntaxKind.MemberBindingExpression);
        }
    }

    private static void AnalyzeLock(SyntaxNodeAnalysisContext context)
    {
        if (AnalyzerHelpers.IsGeneratedSyntaxTree(context.Node.SyntaxTree))
            return;
        context.ReportDiagnostic(Diagnostic.Create(Rule, context.Node.GetLocation(), "lock 语句"));
    }

    private static void AnalyzeAttribute(SyntaxNodeAnalysisContext context, WellKnownSymbols symbols)
    {
        if (AnalyzerHelpers.IsGeneratedSyntaxTree(context.Node.SyntaxTree))
            return;
        var node = (AttributeSyntax)context.Node;
        var attrType = context.SemanticModel.GetTypeInfo(node, context.CancellationToken).Type as INamedTypeSymbol
            ?? context.SemanticModel.GetSymbolInfo(node, context.CancellationToken).Symbol?.ContainingType;

        if (attrType is not null && symbols.IsThreadStaticAttribute(attrType))
            context.ReportDiagnostic(Diagnostic.Create(Rule, node.GetLocation(), attrType.ToDisplayString()));
    }

    private static void AnalyzeFieldDeclaration(SyntaxNodeAnalysisContext context, WellKnownSymbols symbols)
    {
        if (AnalyzerHelpers.IsGeneratedSyntaxTree(context.Node.SyntaxTree))
            return;
        var node = (FieldDeclarationSyntax)context.Node;
        if (ReportIfForbiddenType(context, node.Declaration.Type, symbols))
            return;

        if (!node.Modifiers.Any(SyntaxKind.StaticKeyword)
            || node.Modifiers.Any(SyntaxKind.ConstKeyword)
            || HasThreadStaticAttribute(node, context, symbols))
        {
            return;
        }

        if (IsExemptFromStaticStateRule(context.ContainingSymbol))
            return;

        var isReadOnly = node.Modifiers.Any(SyntaxKind.ReadOnlyKeyword);
        var isVolatile = node.Modifiers.Any(SyntaxKind.VolatileKeyword);

        foreach (var declarator in node.Declaration.Variables)
        {
            if (context.SemanticModel.GetDeclaredSymbol(declarator, context.CancellationToken) is not IFieldSymbol fieldSymbol)
                continue;

            if (!isReadOnly)
            {
                if (isVolatile || fieldSymbol.DeclaredAccessibility == Accessibility.Private)
                    continue;

                context.ReportDiagnostic(
                    Diagnostic.Create(Rule, declarator.Identifier.GetLocation(), $"{fieldSymbol.ContainingType.Name}.{fieldSymbol.Name}"));
            }
            else if (symbols.IsDisallowedStaticCollection(fieldSymbol.Type, fieldSymbol.DeclaredAccessibility))
            {
                context.ReportDiagnostic(
                    Diagnostic.Create(Rule, declarator.Identifier.GetLocation(), fieldSymbol.Type.ToDisplayString()));
            }
        }
    }

    private static void AnalyzeEventFieldDeclaration(SyntaxNodeAnalysisContext context, WellKnownSymbols symbols)
    {
        if (AnalyzerHelpers.IsGeneratedSyntaxTree(context.Node.SyntaxTree))
            return;
        var node = (EventFieldDeclarationSyntax)context.Node;
        if (ReportIfForbiddenType(context, node.Declaration.Type, symbols))
            return;

        if (!node.Modifiers.Any(SyntaxKind.StaticKeyword))
            return;

        if (IsExemptFromStaticStateRule(context.ContainingSymbol))
            return;

        foreach (var declarator in node.Declaration.Variables)
        {
            if (context.SemanticModel.GetDeclaredSymbol(declarator, context.CancellationToken) is not IEventSymbol eventSymbol)
                continue;

            context.ReportDiagnostic(
                Diagnostic.Create(Rule, declarator.Identifier.GetLocation(), $"{eventSymbol.ContainingType.Name}.{eventSymbol.Name}"));
        }
    }

    private static void AnalyzeEventDeclaration(SyntaxNodeAnalysisContext context, WellKnownSymbols symbols)
    {
        if (AnalyzerHelpers.IsGeneratedSyntaxTree(context.Node.SyntaxTree))
            return;
        var node = (EventDeclarationSyntax)context.Node;
        if (ReportIfForbiddenType(context, node.Type, symbols))
            return;

        if (!node.Modifiers.Any(SyntaxKind.StaticKeyword))
            return;

        if (IsExemptFromStaticStateRule(context.ContainingSymbol))
            return;

        if (context.SemanticModel.GetDeclaredSymbol(node, context.CancellationToken) is IEventSymbol eventSymbol)
        {
            context.ReportDiagnostic(
                Diagnostic.Create(Rule, node.Identifier.GetLocation(), $"{eventSymbol.ContainingType.Name}.{eventSymbol.Name}"));
        }
    }

    private static void AnalyzePropertyDeclaration(SyntaxNodeAnalysisContext context, WellKnownSymbols symbols)
    {
        if (AnalyzerHelpers.IsGeneratedSyntaxTree(context.Node.SyntaxTree))
            return;
        var node = (PropertyDeclarationSyntax)context.Node;
        if (ReportIfForbiddenType(context, node.Type, symbols))
            return;

        if (!node.Modifiers.Any(SyntaxKind.StaticKeyword) || node.AccessorList is null)
            return;

        if (IsExemptFromStaticStateRule(context.ContainingSymbol))
            return;

        var hasAutoSetter = node.AccessorList.Accessors.Any(static a =>
            a.IsKind(SyntaxKind.SetAccessorDeclaration) && a.Body is null && a.ExpressionBody is null);

        if (hasAutoSetter)
        {
            var ownerName = context.ContainingSymbol?.ContainingType?.Name
                ?? (context.ContainingSymbol as INamedTypeSymbol)?.Name
                ?? string.Empty;
            var label = string.IsNullOrEmpty(ownerName) ? node.Identifier.ValueText : $"{ownerName}.{node.Identifier.ValueText}";
            context.ReportDiagnostic(Diagnostic.Create(Rule, node.Identifier.GetLocation(), label));
            return;
        }

        if (IsAutoGetter(node) && context.ContainingSymbol is IPropertySymbol propSymbol
            && symbols.IsDisallowedStaticCollection(propSymbol.Type, propSymbol.DeclaredAccessibility))
        {
            context.ReportDiagnostic(
                Diagnostic.Create(Rule, node.Identifier.GetLocation(), propSymbol.Type.ToDisplayString()));
        }
    }

    private static bool IsAutoGetter(PropertyDeclarationSyntax node) =>
        node.AccessorList is { Accessors.Count: 1 } list
        && list.Accessors[0] is { RawKind: (int)SyntaxKind.GetAccessorDeclaration, Body: null, ExpressionBody: null };

    private static void AnalyzeLocalDeclaration(SyntaxNodeAnalysisContext context, WellKnownSymbols symbols)
    {
        if (AnalyzerHelpers.IsGeneratedSyntaxTree(context.Node.SyntaxTree))
            return;
        var node = (LocalDeclarationStatementSyntax)context.Node;
        ReportIfForbiddenType(context, node.Declaration.Type, symbols);
    }

    private static void AnalyzeParameter(SyntaxNodeAnalysisContext context, WellKnownSymbols symbols)
    {
        if (AnalyzerHelpers.IsGeneratedSyntaxTree(context.Node.SyntaxTree))
            return;
        var node = (ParameterSyntax)context.Node;
        if (node.Type is not null)
            ReportIfForbiddenType(context, node.Type, symbols);
    }

    private static void AnalyzeObjectCreation(SyntaxNodeAnalysisContext context, WellKnownSymbols symbols)
    {
        if (AnalyzerHelpers.IsGeneratedSyntaxTree(context.Node.SyntaxTree))
            return;
        var node = (BaseObjectCreationExpressionSyntax)context.Node;
        var createdType = context.SemanticModel.GetTypeInfo(node, context.CancellationToken).Type;
        if (createdType is null || !symbols.ContainsForbiddenStateType(createdType))
            return;

        // 字段/局部变量/属性/参数的直接初始化器如果声明类型本身已命中禁止类型，跳过对象创建处避免同行双报。
        if (IsDirectInitializerOfForbiddenDeclaration(node, context.SemanticModel, symbols, context.CancellationToken))
            return;

        context.ReportDiagnostic(Diagnostic.Create(Rule, node.GetLocation(), createdType.ToDisplayString()));
    }

    private static void AnalyzeInvocation(SyntaxNodeAnalysisContext context, WellKnownSymbols symbols)
    {
        if (AnalyzerHelpers.IsGeneratedSyntaxTree(context.Node.SyntaxTree))
            return;
        var node = (InvocationExpressionSyntax)context.Node;
        if (node.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" })
            return;
        if (context.SemanticModel.GetSymbolInfo(node, context.CancellationToken).Symbol is not IMethodSymbol method)
            return;

        var owner = method.ContainingType;
        if (owner is not null && symbols.IsForbiddenMemberOwner(owner))
        {
            context.ReportDiagnostic(
                Diagnostic.Create(Rule, node.GetLocation(), $"{owner.ToDisplayString()}.{method.Name}"));
        }
    }

    private static void AnalyzeMemberAccess(SyntaxNodeAnalysisContext context, WellKnownSymbols symbols)
    {
        if (AnalyzerHelpers.IsGeneratedSyntaxTree(context.Node.SyntaxTree))
            return;
        var node = (MemberAccessExpressionSyntax)context.Node;
        if (AnalyzerHelpers.IsInsideNameOf(node, context.SemanticModel, context.CancellationToken))
            return;
        ReportForbiddenMember(context, node, symbols);
    }

    private static void AnalyzeMemberBinding(SyntaxNodeAnalysisContext context, WellKnownSymbols symbols)
    {
        if (AnalyzerHelpers.IsGeneratedSyntaxTree(context.Node.SyntaxTree))
            return;
        var node = (MemberBindingExpressionSyntax)context.Node;
        ReportForbiddenMember(context, node, symbols);
    }

    private static void ReportForbiddenMember(
        SyntaxNodeAnalysisContext context,
        SyntaxNode node,
        WellKnownSymbols symbols)
    {
        var symbol = context.SemanticModel.GetSymbolInfo(node, context.CancellationToken).Symbol;
        if (symbol is not (IPropertySymbol or IFieldSymbol))
            return;

        var owner = symbol.ContainingType;
        if (owner is not null && symbols.IsForbiddenMemberOwner(owner))
        {
            context.ReportDiagnostic(
                Diagnostic.Create(Rule, node.GetLocation(), $"{owner.ToDisplayString()}.{symbol.Name}"));
        }
    }

    private static bool ReportIfForbiddenType(
        SyntaxNodeAnalysisContext context,
        TypeSyntax typeSyntax,
        WellKnownSymbols symbols)
    {
        var type = context.SemanticModel.GetTypeInfo(typeSyntax, context.CancellationToken).Type;
        if (type is null || !symbols.ContainsForbiddenStateType(type))
            return false;

        context.ReportDiagnostic(Diagnostic.Create(Rule, typeSyntax.GetLocation(), type.ToDisplayString()));
        return true;
    }

    private static bool IsDirectInitializerOfForbiddenDeclaration(
        BaseObjectCreationExpressionSyntax node,
        SemanticModel semanticModel,
        WellKnownSymbols symbols,
        CancellationToken ct)
    {
        if (node.Parent is not EqualsValueClauseSyntax equals)
            return false;

        TypeSyntax? declaredTypeSyntax = equals.Parent switch
        {
            VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax { Parent: FieldDeclarationSyntax or LocalDeclarationStatementSyntax } varDecl }
                => varDecl.Type,
            PropertyDeclarationSyntax propDecl => propDecl.Type,
            ParameterSyntax paramDecl => paramDecl.Type,
            _ => null,
        };

        if (declaredTypeSyntax is null)
            return false;

        var declaredType = semanticModel.GetTypeInfo(declaredTypeSyntax, ct).Type;
        return declaredType is not null && symbols.ContainsForbiddenStateType(declaredType);
    }

    private static bool HasThreadStaticAttribute(
        FieldDeclarationSyntax fieldDecl,
        SyntaxNodeAnalysisContext context,
        WellKnownSymbols symbols)
    {
        foreach (var list in fieldDecl.AttributeLists)
        {
            foreach (var attr in list.Attributes)
            {
                var attrType = context.SemanticModel.GetTypeInfo(attr, context.CancellationToken).Type as INamedTypeSymbol
                    ?? context.SemanticModel.GetSymbolInfo(attr, context.CancellationToken).Symbol?.ContainingType;
                if (attrType is not null && symbols.IsThreadStaticAttribute(attrType))
                    return true;
            }
        }

        return false;
    }

    private static bool IsExemptFromStaticStateRule(ISymbol? symbol)
        => AnalyzerHelpers.IsInImGuiExNamespace(symbol);

    // 每个类型只观察其私有静态候选项，先筛名称再用当前语法树的语义模型排除同名遮蔽。
    private static void AnalyzeStaticMemberUses(SymbolStartAnalysisContext context, WellKnownSymbols symbols)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        Dictionary<string, StaticMemberUse>? tracked = null;
        foreach (var member in type.GetMembers())
        {
            if (member.Kind is not (SymbolKind.Field or SymbolKind.Property) || !member.IsStatic
                || member.DeclaredAccessibility != Accessibility.Private || member.IsImplicitlyDeclared
                || member.DeclaringSyntaxReferences.IsEmpty)
                continue;

            bool atomic;
            EqualsValueClauseSyntax? initializer;
            switch (member)
            {
                case IFieldSymbol { IsConst: false, IsVolatile: false } field
                    when (!field.IsReadOnly || symbols.IsLookupCapableMutableCollection(field.Type))
                         && !symbols.ContainsForbiddenStateType(field.Type)
                         && !field.GetAttributes().Any(a => a.AttributeClass is { } attr && symbols.IsThreadStaticAttribute(attr)):
                    atomic = !field.IsReadOnly;
                    initializer = atomic ? null
                        : (field.DeclaringSyntaxReferences[0].GetSyntax(context.CancellationToken) as VariableDeclaratorSyntax)?.Initializer;
                    break;
                case IPropertySymbol { SetMethod: null } property
                    when symbols.IsLookupCapableMutableCollection(property.Type)
                         && !symbols.ContainsForbiddenStateType(property.Type)
                         && property.DeclaringSyntaxReferences[0].GetSyntax(context.CancellationToken) is PropertyDeclarationSyntax node
                         && IsAutoGetter(node):
                    atomic = false;
                    initializer = node.Initializer;
                    break;
                default:
                    continue;
            }

            if (tracked is null && IsExemptFromStaticStateRule(type))
                return;
            tracked ??= new Dictionary<string, StaticMemberUse>(StringComparer.Ordinal);
            tracked[member.Name] = new StaticMemberUse(member, atomic, HasNonEmptyInitializer(initializer));
        }

        if (tracked is null)
            return;

        // 按声明扫描一次，包含可访问外层私有成员的嵌套类型。
        context.RegisterSyntaxNodeAction(ctx =>
        {
            if (!SymbolEqualityComparer.Default.Equals(ctx.ContainingSymbol, type))
                return;
            foreach (var id in ctx.Node.DescendantNodes().OfType<IdentifierNameSyntax>())
                Observe(id, ctx.SemanticModel, ctx.CancellationToken);
        }, SyntaxKind.ClassDeclaration, SyntaxKind.StructDeclaration, SyntaxKind.InterfaceDeclaration,
            SyntaxKind.RecordDeclaration, SyntaxKind.RecordStructDeclaration);

        void Observe(IdentifierNameSyntax id, SemanticModel model, CancellationToken ct)
        {
            if (!tracked.TryGetValue(id.Identifier.ValueText, out var use) || use.Invalid)
                return;
            if (AnalyzerHelpers.IsInsideNameOf(id, model, ct))
                return;

            if (!SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(id, ct).Symbol?.OriginalDefinition, use.Member))
                return;

            var expr = UnwrapFieldReferenceExpression(id);
            if (use.Atomic)
            {
                if (expr.Parent is ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax inv } }
                    && model.GetSymbolInfo(inv, ct).Symbol is IMethodSymbol { ContainingType: { } owner }
                    && symbols.IsAtomicHelperOwner(owner))
                {
                    use.HasEvidence = true;
                }
                else
                    use.Invalid = true;
            }
            else if (IsInsideStaticConstructorOrStaticFieldInitializer(id))
                use.HasEvidence = true;
            else if (!IsLookupRead(expr, model, symbols, ct))
                use.Invalid = true;
        }

        context.RegisterSymbolEndAction(ctx =>
        {
            foreach (var use in tracked.Values)
            {
                if (!use.Invalid && use.HasEvidence)
                    continue;

                var member = use.Member;
                var location = member.Locations[0];
                if (AnalyzerHelpers.IsGeneratedLocation(location))
                    continue;

                var label = use.Atomic ? $"{type.Name}.{member.Name}"
                    : member is IFieldSymbol field ? field.Type.ToDisplayString()
                    : ((IPropertySymbol)member).Type.ToDisplayString();
                ctx.ReportDiagnostic(Diagnostic.Create(Rule, location, label));
            }
        });
    }

    // 不同 partial 的回调可能并发，两项标志仅由 false 变为 true，类型结束时以违规为准。
    private sealed class StaticMemberUse(ISymbol member, bool atomic, bool hasEvidence)
    {
        public ISymbol Member { get; } = member;
        public bool Atomic { get; } = atomic;
        public volatile bool HasEvidence = hasEvidence;
        public volatile bool Invalid;
    }

    private static bool IsLookupRead(ExpressionSyntax expr, SemanticModel model, WellKnownSymbols symbols, CancellationToken ct)
    {
        if (expr.Parent is MemberAccessExpressionSyntax memberAccess && memberAccess.Expression == expr)
            return PureCollectionReadMembers.Contains(memberAccess.Name.Identifier.ValueText);

        if (expr.Parent is ConditionalAccessExpressionSyntax condAccess && condAccess.Expression == expr)
        {
            return condAccess.WhenNotNull switch
            {
                InvocationExpressionSyntax { Expression: MemberBindingExpressionSyntax mb } => PureCollectionReadMembers.Contains(mb.Name.Identifier.ValueText),
                MemberBindingExpressionSyntax prop => PureCollectionReadMembers.Contains(prop.Name.Identifier.ValueText),
                _ => false,
            };
        }

        if (expr.Parent is ElementAccessExpressionSyntax elemAccess && elemAccess.Expression == expr)
            return !IsMutatingElementAccess(elemAccess);

        if (expr.Parent is ForEachStatementSyntax foreachStmt && foreachStmt.Expression == expr)
            return true;

        var converted = model.GetTypeInfo(expr, ct).ConvertedType;
        return converted is not null && !symbols.IsMutableCollectionOrInterfaceType(converted) && converted.SpecialType != SpecialType.System_Object;
    }

    private static bool HasNonEmptyInitializer(EqualsValueClauseSyntax? initializer)
    {
        if (initializer?.Value is not { } initExpr)
            return false;

        return initExpr switch
        {
            BaseObjectCreationExpressionSyntax creation => creation.Initializer is { Expressions.Count: > 0 },
            CollectionExpressionSyntax collection => collection.Elements.Count > 0,
            _ => true,
        };
    }

    private static bool IsInsideStaticConstructorOrStaticFieldInitializer(SyntaxNode node)
    {
        for (var current = node.Parent; current is not null; current = current.Parent)
        {
            if (current is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax)
                return false;
            if (current is ConstructorDeclarationSyntax ctor)
                return ctor.Modifiers.Any(SyntaxKind.StaticKeyword);
            if (current is FieldDeclarationSyntax field)
                return field.Modifiers.Any(SyntaxKind.StaticKeyword);
            if (current is PropertyDeclarationSyntax prop)
                return prop.Modifiers.Any(SyntaxKind.StaticKeyword) && prop.Initializer is not null && prop.Initializer.Span.Contains(node.Span);
            if (current is BaseMethodDeclarationSyntax or AccessorDeclarationSyntax)
                return false;
        }

        return false;
    }

    private static ExpressionSyntax UnwrapFieldReferenceExpression(IdentifierNameSyntax id)
    {
        ExpressionSyntax current = id;
        if (current.Parent is MemberAccessExpressionSyntax ma && ma.Name == current)
            current = ma;
        return current;
    }

    private static bool IsMutatingElementAccess(ElementAccessExpressionSyntax elemAccess)
    {
        var parent = elemAccess.Parent;
        if (parent is AssignmentExpressionSyntax assign && assign.Left == elemAccess)
            return true;
        if (parent is PrefixUnaryExpressionSyntax pre
            && (pre.IsKind(SyntaxKind.PreIncrementExpression) || pre.IsKind(SyntaxKind.PreDecrementExpression)))
        {
            return true;
        }
        if (parent is PostfixUnaryExpressionSyntax post
            && (post.IsKind(SyntaxKind.PostIncrementExpression) || post.IsKind(SyntaxKind.PostDecrementExpression)))
        {
            return true;
        }
        if (parent is ArgumentSyntax arg && !arg.RefKindKeyword.IsKind(SyntaxKind.None))
            return true;

        return false;
    }

    // 缓存一次编译内用于符号比对的互斥原语、线程局部状态与可变集合类型。
    private sealed class WellKnownSymbols
    {
        private readonly INamedTypeSymbol? _monitor;
        private readonly INamedTypeSymbol? _interlocked;
        private readonly INamedTypeSymbol? _volatile;
        private readonly INamedTypeSymbol? _threadStaticAttribute;
        private readonly bool _hasConcurrentNamespace;
        private readonly ImmutableHashSet<INamedTypeSymbol> _forbiddenStateTypes;
        private readonly ImmutableHashSet<INamedTypeSymbol> _alwaysMutableCollectionTypes;
        private readonly ImmutableHashSet<INamedTypeSymbol> _lookupMutableCollectionTypes;
        private readonly ImmutableHashSet<INamedTypeSymbol> _mutableCollectionInterfaceTypes;

        public WellKnownSymbols(Compilation compilation)
        {
            _monitor = compilation.GetTypeByMetadataName("System.Threading.Monitor");
            _interlocked = compilation.GetTypeByMetadataName("System.Threading.Interlocked");
            _volatile = compilation.GetTypeByMetadataName("System.Threading.Volatile");
            _threadStaticAttribute = compilation.GetTypeByMetadataName("System.ThreadStaticAttribute");
            _hasConcurrentNamespace = AnalyzerHelpers.ContainsNamespace(compilation.GlobalNamespace, "System", "Collections", "Concurrent");

            var stateBuilder = ImmutableHashSet.CreateBuilder<INamedTypeSymbol>(SymbolEqualityComparer.Default);
            AddIfPresent(stateBuilder, compilation, "System.Threading.AsyncLocal`1");
            AddIfPresent(stateBuilder, compilation, "System.Threading.ThreadLocal`1");
            AddIfPresent(stateBuilder, compilation, "System.Threading.Lock");
            AddIfPresent(stateBuilder, compilation, "System.Threading.SpinLock");
            _forbiddenStateTypes = stateBuilder.ToImmutable();

            var alwaysMutableBuilder = ImmutableHashSet.CreateBuilder<INamedTypeSymbol>(SymbolEqualityComparer.Default);
            AddIfPresent(alwaysMutableBuilder, compilation, "System.Collections.Generic.List`1");
            AddIfPresent(alwaysMutableBuilder, compilation, "System.Collections.Generic.Queue`1");
            AddIfPresent(alwaysMutableBuilder, compilation, "System.Collections.Generic.Stack`1");
            AddIfPresent(alwaysMutableBuilder, compilation, "System.Collections.Generic.LinkedList`1");
            AddIfPresent(alwaysMutableBuilder, compilation, "System.Collections.Generic.PriorityQueue`2");
            _alwaysMutableCollectionTypes = alwaysMutableBuilder.ToImmutable();

            var lookupMutableBuilder = ImmutableHashSet.CreateBuilder<INamedTypeSymbol>(SymbolEqualityComparer.Default);
            AddIfPresent(lookupMutableBuilder, compilation, "System.Collections.Generic.Dictionary`2");
            AddIfPresent(lookupMutableBuilder, compilation, "System.Collections.Generic.HashSet`1");
            AddIfPresent(lookupMutableBuilder, compilation, "System.Collections.Generic.SortedDictionary`2");
            AddIfPresent(lookupMutableBuilder, compilation, "System.Collections.Generic.SortedSet`1");
            _lookupMutableCollectionTypes = lookupMutableBuilder.ToImmutable();

            var mutableInterfaceBuilder = ImmutableHashSet.CreateBuilder<INamedTypeSymbol>(SymbolEqualityComparer.Default);
            AddIfPresent(mutableInterfaceBuilder, compilation, "System.Collections.Generic.IDictionary`2");
            AddIfPresent(mutableInterfaceBuilder, compilation, "System.Collections.Generic.ISet`1");
            AddIfPresent(mutableInterfaceBuilder, compilation, "System.Collections.Generic.ICollection`1");
            AddIfPresent(mutableInterfaceBuilder, compilation, "System.Collections.Generic.IList`1");
            AddIfPresent(mutableInterfaceBuilder, compilation, "System.Collections.IDictionary");
            AddIfPresent(mutableInterfaceBuilder, compilation, "System.Collections.IList");
            _mutableCollectionInterfaceTypes = mutableInterfaceBuilder.ToImmutable();
        }

        public bool HasAnyForbiddenMemberOwner
            => _monitor is not null || !_forbiddenStateTypes.IsEmpty || _hasConcurrentNamespace;

        public bool IsThreadStaticAttribute(INamedTypeSymbol type)
            => _threadStaticAttribute is not null
                && SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, _threadStaticAttribute);

        public bool IsForbiddenStateType(INamedTypeSymbol type)
            => _forbiddenStateTypes.Contains(type.OriginalDefinition)
                || IsConcurrentCollectionNamespace(type.ContainingNamespace);

        public bool ContainsForbiddenStateType(ITypeSymbol? type)
        {
            if (type is null)
                return false;

            if (type is IArrayTypeSymbol array)
                return ContainsForbiddenStateType(array.ElementType);

            if (type is INamedTypeSymbol named)
            {
                if (IsForbiddenStateType(named))
                    return true;

                var typeArgs = named.TypeArguments;
                for (var i = 0; i < typeArgs.Length; i++)
                {
                    if (ContainsForbiddenStateType(typeArgs[i]))
                        return true;
                }
            }

            return false;
        }

        public bool IsForbiddenMemberOwner(INamedTypeSymbol owner)
            => (_monitor is not null && SymbolEqualityComparer.Default.Equals(owner.OriginalDefinition, _monitor))
                || IsForbiddenStateType(owner);

        public bool IsAtomicHelperOwner(INamedTypeSymbol owner)
        {
            var def = owner.OriginalDefinition;
            var cmp = SymbolEqualityComparer.Default;
            return (_interlocked is not null && cmp.Equals(def, _interlocked))
                || (_volatile is not null && cmp.Equals(def, _volatile));
        }

        public bool IsAlwaysMutableStaticCollection(ITypeSymbol? type)
            => type is INamedTypeSymbol named && _alwaysMutableCollectionTypes.Contains(named.OriginalDefinition);

        public bool IsLookupCapableMutableCollection(ITypeSymbol? type)
            => type is INamedTypeSymbol named && _lookupMutableCollectionTypes.Contains(named.OriginalDefinition);

        public bool IsMutableCollectionInterface(ITypeSymbol? type)
            => type is INamedTypeSymbol named && _mutableCollectionInterfaceTypes.Contains(named.OriginalDefinition);

        // 私有查找表由 AnalyzeStaticMemberUses 结合所有声明中的实际读写再判定。
        public bool IsDisallowedStaticCollection(ITypeSymbol type, Accessibility accessibility)
            => IsAlwaysMutableStaticCollection(type) || IsMutableCollectionInterface(type)
                || (accessibility != Accessibility.Private && IsLookupCapableMutableCollection(type));

        public bool IsMutableCollectionOrInterfaceType(ITypeSymbol? type)
            => IsAlwaysMutableStaticCollection(type)
                || IsLookupCapableMutableCollection(type)
                || IsMutableCollectionInterface(type);

        private static bool IsConcurrentCollectionNamespace(INamespaceSymbol? ns)
            => AnalyzerHelpers.IsExactNamespace(ns, "System", "Collections", "Concurrent");

        private static void AddIfPresent(
            ImmutableHashSet<INamedTypeSymbol>.Builder builder,
            Compilation compilation,
            string metadataName)
        {
            if (compilation.GetTypeByMetadataName(metadataName) is { } symbol)
                builder.Add(symbol);
        }
    }
}
