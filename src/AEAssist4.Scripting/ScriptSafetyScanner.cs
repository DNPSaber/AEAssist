using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AEAssist4.Scripting;

/// <summary>
/// 基于 Roslyn <see cref="SemanticModel"/> 的严格白名单脚本安全扫描器：
/// 通过真实语义符号解析（自动穿透 <c>using</c> 别名、<c>using static</c>、<c>global::</c>、<c>var</c> 推断、泛型实参、
/// 扩展方法与委托绑定），彻底杜绝语法文本绕过（如 <c>using S = System; S.IO.File.Delete(...)</c>）。
/// </summary>
public static class ScriptSafetyScanner
{
    /// <summary>诊断码：禁止 <c>unsafe</c> 与指针语法。</summary>
    public const string CodeUnsafe = "SSEC001";

    /// <summary>诊断码：禁止的业务成员名（如 <c>SetPos</c>/<c>SetPosition</c>）。</summary>
    public const string CodeForbiddenMember = "SSEC002";

    /// <summary>诊断码：禁止的命名空间或类型（含不在白名单中的外部命名空间）。</summary>
    public const string CodeForbiddenSymbol = "SSEC003";

    /// <summary>诊断码：禁止 <c>dynamic</c> 动态绑定。</summary>
    public const string CodeDynamic = "SSEC004";

    /// <summary>诊断码：禁止 <c>extern</c> 方法/别名与 P/Invoke 特性。</summary>
    public const string CodeExtern = "SSEC005";

    /// <summary>诊断码：<c>IDutyRuleTransformer</c> 实现违反无状态 <c>public sealed class</c> 契约。</summary>
    public const string CodeStatefulTransformer = "SSEC006";

    private const string RuleTransformerInterfaceFullName = "AEAssist4.Mechanics.IDutyRuleTransformer";

    /// <summary>对给定编译单元的全部语法树执行语义安全扫描。</summary>
    public static IReadOnlyList<ScriptDiagnostic> Scan(
        CSharpCompilation compilation,
        ScriptSafetyPolicy? policy = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(compilation);
        policy ??= ScriptSafetyPolicy.Default;

        var diagnostics = new List<ScriptDiagnostic>();
        var seen = new HashSet<(string FilePath, int Start, string Code, string Message)>();
        var scriptAssembly = compilation.Assembly;

        foreach (var tree in compilation.SyntaxTrees)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var root = tree.GetRoot(cancellationToken);
            var semanticModel = compilation.GetSemanticModel(tree);
            var walker = new SemanticSafetyWalker(
                semanticModel,
                scriptAssembly,
                policy,
                diagnostics,
                seen,
                cancellationToken);
            walker.Visit(root);
        }

        return diagnostics;
    }

    private sealed class SemanticSafetyWalker(
        SemanticModel semanticModel,
        IAssemblySymbol scriptAssembly,
        ScriptSafetyPolicy policy,
        List<ScriptDiagnostic> diagnostics,
        HashSet<(string FilePath, int Start, string Code, string Message)> seen,
        CancellationToken cancellationToken) : CSharpSyntaxWalker
    {
        public override void Visit(SyntaxNode? node)
        {
            if (node is null)
                return;
            cancellationToken.ThrowIfCancellationRequested();
            base.Visit(node);
        }

        public override void VisitNamespaceDeclaration(NamespaceDeclarationSyntax node)
        {
            // 跳过脚本自身声明的命名空间名，仅扫描其内部成员与 using 指令。
            foreach (var externAlias in node.Externs)
                Visit(externAlias);
            foreach (var usingDir in node.Usings)
                Visit(usingDir);
            foreach (var member in node.Members)
                Visit(member);
        }

        public override void VisitFileScopedNamespaceDeclaration(FileScopedNamespaceDeclarationSyntax node)
        {
            foreach (var externAlias in node.Externs)
                Visit(externAlias);
            foreach (var usingDir in node.Usings)
                Visit(usingDir);
            foreach (var member in node.Members)
                Visit(member);
        }

        public override void VisitExternAliasDirective(ExternAliasDirectiveSyntax node)
        {
            if (policy.BlockExternMethods)
                Report(CodeExtern, "Forbidden 'extern alias' directive detected in script.", node.GetLocation());
        }

        public override void VisitUsingDirective(UsingDirectiveSyntax node)
        {
            var aliasInfo = semanticModel.GetAliasInfo(node, cancellationToken);
            if (aliasInfo is not null)
                ValidateSymbol(aliasInfo.Target, node.GetLocation());

            if (node.NamespaceOrType is { } targetSyntax)
            {
                var info = semanticModel.GetSymbolInfo(targetSyntax, cancellationToken);
                ValidateSymbolInfo(info, targetSyntax.GetLocation());
            }

            // 不再重复递归 NameSyntax 子节点（避免对同一 using 逐段重复报警）。
        }

        public override void VisitPointerType(PointerTypeSyntax node)
        {
            if (policy.BlockUnsafe)
                Report(CodeUnsafe, "Forbidden pointer type syntax detected in script.", node.GetLocation());
            base.VisitPointerType(node);
        }

        public override void VisitFunctionPointerType(FunctionPointerTypeSyntax node)
        {
            if (policy.BlockUnsafe)
                Report(CodeUnsafe, "Forbidden function pointer type syntax detected in script.", node.GetLocation());
            base.VisitFunctionPointerType(node);
        }

        public override void VisitFixedStatement(FixedStatementSyntax node)
        {
            if (policy.BlockUnsafe)
                Report(CodeUnsafe, "Forbidden 'fixed' statement detected in script.", node.GetLocation());
            base.VisitFixedStatement(node);
        }

        public override void VisitUnsafeStatement(UnsafeStatementSyntax node)
        {
            if (policy.BlockUnsafe)
                Report(CodeUnsafe, "Forbidden 'unsafe' block detected in script.", node.UnsafeKeyword.GetLocation());
            base.VisitUnsafeStatement(node);
        }

        public override void VisitPrefixUnaryExpression(PrefixUnaryExpressionSyntax node)
        {
            if (policy.BlockUnsafe && (node.IsKind(SyntaxKind.AddressOfExpression) || node.IsKind(SyntaxKind.PointerIndirectionExpression)))
                Report(CodeUnsafe, "Forbidden unsafe pointer operator detected in script.", node.OperatorToken.GetLocation());
            base.VisitPrefixUnaryExpression(node);
        }

        public override void VisitMethodDeclaration(MethodDeclarationSyntax node)
        {
            CheckUnsafeAndExternModifiers(node.Modifiers);
            CheckForbiddenMemberIdentifier(node.Identifier);
            ValidateDeclaredSymbol(semanticModel.GetDeclaredSymbol(node, cancellationToken), node.Identifier.GetLocation());
            base.VisitMethodDeclaration(node);
        }

        public override void VisitConstructorDeclaration(ConstructorDeclarationSyntax node)
        {
            CheckUnsafeAndExternModifiers(node.Modifiers);
            base.VisitConstructorDeclaration(node);
        }

        public override void VisitDestructorDeclaration(DestructorDeclarationSyntax node)
        {
            CheckUnsafeAndExternModifiers(node.Modifiers);
            base.VisitDestructorDeclaration(node);
        }

        public override void VisitOperatorDeclaration(OperatorDeclarationSyntax node)
        {
            CheckUnsafeAndExternModifiers(node.Modifiers);
            base.VisitOperatorDeclaration(node);
        }

        public override void VisitConversionOperatorDeclaration(ConversionOperatorDeclarationSyntax node)
        {
            CheckUnsafeAndExternModifiers(node.Modifiers);
            base.VisitConversionOperatorDeclaration(node);
        }

        public override void VisitPropertyDeclaration(PropertyDeclarationSyntax node)
        {
            CheckUnsafeAndExternModifiers(node.Modifiers);
            CheckForbiddenMemberIdentifier(node.Identifier);
            ValidateDeclaredSymbol(semanticModel.GetDeclaredSymbol(node, cancellationToken), node.Identifier.GetLocation());
            base.VisitPropertyDeclaration(node);
        }

        public override void VisitFieldDeclaration(FieldDeclarationSyntax node)
        {
            CheckUnsafeAndExternModifiers(node.Modifiers);
            base.VisitFieldDeclaration(node);
        }

        public override void VisitEventDeclaration(EventDeclarationSyntax node)
        {
            CheckUnsafeAndExternModifiers(node.Modifiers);
            CheckForbiddenMemberIdentifier(node.Identifier);
            base.VisitEventDeclaration(node);
        }

        public override void VisitEventFieldDeclaration(EventFieldDeclarationSyntax node)
        {
            CheckUnsafeAndExternModifiers(node.Modifiers);
            base.VisitEventFieldDeclaration(node);
        }

        public override void VisitClassDeclaration(ClassDeclarationSyntax node)
        {
            CheckUnsafeAndExternModifiers(node.Modifiers);
            if (policy.EnforceStatelessRuleTransformers
                && semanticModel.GetDeclaredSymbol(node, cancellationToken) is INamedTypeSymbol classSymbol)
            {
                ValidateRuleTransformerStatelessness(classSymbol, node.Identifier.GetLocation());
            }
            base.VisitClassDeclaration(node);
        }

        public override void VisitStructDeclaration(StructDeclarationSyntax node)
        {
            CheckUnsafeAndExternModifiers(node.Modifiers);
            if (policy.EnforceStatelessRuleTransformers
                && semanticModel.GetDeclaredSymbol(node, cancellationToken) is INamedTypeSymbol structSymbol
                && ImplementsRuleTransformer(structSymbol))
            {
                Report(
                    CodeStatefulTransformer,
                    $"IDutyRuleTransformer implementation '{structSymbol.Name}' must be a 'public sealed class'.",
                    node.Identifier.GetLocation());
            }
            base.VisitStructDeclaration(node);
        }

        private void ValidateRuleTransformerStatelessness(INamedTypeSymbol typeSymbol, Location typeLocation)
        {
            if (!ImplementsRuleTransformer(typeSymbol))
                return;

            if (typeSymbol.DeclaredAccessibility != Accessibility.Public || !typeSymbol.IsSealed || typeSymbol.IsAbstract)
            {
                Report(
                    CodeStatefulTransformer,
                    $"IDutyRuleTransformer '{typeSymbol.Name}' must be declared as 'public sealed class'.",
                    typeLocation);
            }

            foreach (var member in typeSymbol.GetMembers())
            {
                if (member is not IFieldSymbol field || field.IsConst)
                    continue;

                var loc = field.Locations.Length > 0 ? field.Locations[0] : typeLocation;
                var displayName = field.IsImplicitlyDeclared && field.AssociatedSymbol is not null
                    ? field.AssociatedSymbol.Name
                    : field.Name;

                if (!field.IsStatic)
                {
                    Report(
                        CodeStatefulTransformer,
                        $"IDutyRuleTransformer '{typeSymbol.Name}' must not declare instance field '{displayName}' (including readonly arrays/collections).",
                        loc);
                    continue;
                }

                if (!field.IsReadOnly)
                {
                    Report(
                        CodeStatefulTransformer,
                        $"IDutyRuleTransformer '{typeSymbol.Name}' must not declare mutable static field '{displayName}'.",
                        loc);
                    continue;
                }

                if (!IsImmutableStaticFieldType(field.Type))
                {
                    Report(
                        CodeStatefulTransformer,
                        $"IDutyRuleTransformer '{typeSymbol.Name}' static readonly field '{displayName}' must use an immutable primitive/string/readonly value type.",
                        loc);
                }
            }
        }

        private static bool ImplementsRuleTransformer(INamedTypeSymbol typeSymbol)
        {
            foreach (var iface in typeSymbol.AllInterfaces)
            {
                if (string.Equals(GetFullTypeName(iface.OriginalDefinition), RuleTransformerInterfaceFullName, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        private static bool IsImmutableStaticFieldType(ITypeSymbol typeSymbol, int depth = 0)
        {
            if (depth > 4)
                return false;

            if (typeSymbol.SpecialType is SpecialType.System_Boolean
                or SpecialType.System_Byte
                or SpecialType.System_SByte
                or SpecialType.System_Int16
                or SpecialType.System_UInt16
                or SpecialType.System_Int32
                or SpecialType.System_UInt32
                or SpecialType.System_Int64
                or SpecialType.System_UInt64
                or SpecialType.System_Single
                or SpecialType.System_Double
                or SpecialType.System_Decimal
                or SpecialType.System_Char
                or SpecialType.System_String)
            {
                return true;
            }

            if (typeSymbol.TypeKind == TypeKind.Enum)
                return true;

            if (typeSymbol is INamedTypeSymbol { IsValueType: true, IsReadOnly: true } named)
            {
                foreach (var member in named.GetMembers())
                {
                    if (member is IFieldSymbol { IsStatic: false } f && !IsImmutableStaticFieldType(f.Type, depth + 1))
                        return false;
                }
                return true;
            }

            return false;
        }

        public override void VisitRecordDeclaration(RecordDeclarationSyntax node)
        {
            CheckUnsafeAndExternModifiers(node.Modifiers);
            base.VisitRecordDeclaration(node);
        }

        public override void VisitInterfaceDeclaration(InterfaceDeclarationSyntax node)
        {
            CheckUnsafeAndExternModifiers(node.Modifiers);
            base.VisitInterfaceDeclaration(node);
        }

        public override void VisitDelegateDeclaration(DelegateDeclarationSyntax node)
        {
            CheckUnsafeAndExternModifiers(node.Modifiers);
            ValidateDeclaredSymbol(semanticModel.GetDeclaredSymbol(node, cancellationToken), node.Identifier.GetLocation());
            base.VisitDelegateDeclaration(node);
        }

        public override void VisitLocalFunctionStatement(LocalFunctionStatementSyntax node)
        {
            CheckUnsafeAndExternModifiers(node.Modifiers);
            ValidateDeclaredSymbol(semanticModel.GetDeclaredSymbol(node, cancellationToken), node.Identifier.GetLocation());
            base.VisitLocalFunctionStatement(node);
        }

        public override void VisitVariableDeclarator(VariableDeclaratorSyntax node)
        {
            if (semanticModel.GetDeclaredSymbol(node, cancellationToken) is ILocalSymbol local)
                ValidateType(local.Type, node.Identifier.GetLocation());
            else if (semanticModel.GetDeclaredSymbol(node, cancellationToken) is IFieldSymbol field)
                ValidateType(field.Type, node.Identifier.GetLocation());

            base.VisitVariableDeclarator(node);
        }

        public override void VisitParameter(ParameterSyntax node)
        {
            if (semanticModel.GetDeclaredSymbol(node, cancellationToken) is IParameterSymbol param)
                ValidateType(param.Type, node.Identifier.GetLocation());

            base.VisitParameter(node);
        }

        public override void VisitIdentifierName(IdentifierNameSyntax node)
        {
            var id = node.Identifier.ValueText;
            if (policy.BlockDynamic && string.Equals(id, "dynamic", StringComparison.Ordinal))
            {
                var typeInfo = semanticModel.GetTypeInfo(node, cancellationToken);
                if (typeInfo.Type?.TypeKind == TypeKind.Dynamic)
                    Report(CodeDynamic, "Forbidden 'dynamic' type usage detected in script.", node.GetLocation());
            }

            CheckForbiddenMemberSymbol(node, node.Identifier);
            ValidateNodeSemantics(node);
            base.VisitIdentifierName(node);
        }

        public override void VisitGenericName(GenericNameSyntax node)
        {
            CheckForbiddenMemberSymbol(node, node.Identifier);
            ValidateNodeSemantics(node);
            base.VisitGenericName(node);
        }

        public override void VisitQualifiedName(QualifiedNameSyntax node)
        {
            ValidateNodeSemantics(node);
            base.VisitQualifiedName(node);
        }

        public override void VisitAliasQualifiedName(AliasQualifiedNameSyntax node)
        {
            ValidateNodeSemantics(node);
            base.VisitAliasQualifiedName(node);
        }

        public override void VisitMemberAccessExpression(MemberAccessExpressionSyntax node)
        {
            CheckForbiddenMemberSymbol(node, node.Name.Identifier);
            ValidateNodeSemantics(node);
            base.VisitMemberAccessExpression(node);
        }

        public override void VisitMemberBindingExpression(MemberBindingExpressionSyntax node)
        {
            CheckForbiddenMemberSymbol(node, node.Name.Identifier);
            ValidateNodeSemantics(node);
            base.VisitMemberBindingExpression(node);
        }

        public override void VisitInvocationExpression(InvocationExpressionSyntax node)
        {
            ValidateNodeSemantics(node);
            base.VisitInvocationExpression(node);
        }

        public override void VisitObjectCreationExpression(ObjectCreationExpressionSyntax node)
        {
            ValidateNodeSemantics(node);
            base.VisitObjectCreationExpression(node);
        }

        public override void VisitImplicitObjectCreationExpression(ImplicitObjectCreationExpressionSyntax node)
        {
            ValidateNodeSemantics(node);
            base.VisitImplicitObjectCreationExpression(node);
        }

        public override void VisitTypeOfExpression(TypeOfExpressionSyntax node)
        {
            ValidateNodeSemantics(node.Type);
            base.VisitTypeOfExpression(node);
        }

        public override void VisitAttribute(AttributeSyntax node)
        {
            var info = semanticModel.GetSymbolInfo(node, cancellationToken);
            if (info.Symbol is IMethodSymbol ctor && policy.BlockExternMethods)
            {
                var fullAttrName = GetFullTypeName(ctor.ContainingType);
                if (fullAttrName is "System.Runtime.InteropServices.DllImportAttribute"
                    or "System.Runtime.InteropServices.LibraryImportAttribute"
                    or "System.Runtime.InteropServices.UnmanagedCallersOnlyAttribute")
                {
                    Report(CodeExtern, $"Forbidden P/Invoke attribute '{fullAttrName}' detected in script.", node.GetLocation());
                }
            }

            ValidateSymbolInfo(info, node.GetLocation());
            base.VisitAttribute(node);
        }

        private void CheckUnsafeAndExternModifiers(SyntaxTokenList modifiers)
        {
            for (var i = 0; i < modifiers.Count; i++)
            {
                var mod = modifiers[i];
                if (policy.BlockUnsafe && mod.IsKind(SyntaxKind.UnsafeKeyword))
                    Report(CodeUnsafe, "Forbidden 'unsafe' modifier detected in script.", mod.GetLocation());
                else if (policy.BlockExternMethods && mod.IsKind(SyntaxKind.ExternKeyword))
                    Report(CodeExtern, "Forbidden 'extern' modifier detected in script.", mod.GetLocation());
            }
        }

        private void CheckForbiddenMemberIdentifier(SyntaxToken identifier)
        {
            if (policy.ForbiddenMemberNames.Count == 0)
                return;

            var name = identifier.ValueText;
            if (!string.IsNullOrEmpty(name) && policy.ForbiddenMemberNames.Contains(name))
                Report(CodeForbiddenMember, $"Forbidden member identifier '{name}' detected in script.", identifier.GetLocation());
        }

        private void CheckForbiddenMemberSymbol(SyntaxNode node, SyntaxToken identifier)
        {
            if (policy.ForbiddenMemberNames.Count == 0)
                return;

            var name = identifier.ValueText;
            if (string.IsNullOrEmpty(name) || !policy.ForbiddenMemberNames.Contains(name))
                return;

            // nameof(...) 仅在编译期产生字符串常量，不执行成员访问。
            if (IsInsideNameOf(node))
                return;

            var symbolInfo = semanticModel.GetSymbolInfo(node, cancellationToken);
            var symbol = symbolInfo.Symbol;
            if (symbol is ILocalSymbol or IParameterSymbol or INamespaceSymbol or ITypeSymbol or IRangeVariableSymbol or ILabelSymbol)
                return;

            if (symbol is IMethodSymbol method && method.MethodKind == MethodKind.LocalFunction)
                return;

            if (symbol is IMethodSymbol or IPropertySymbol or IEventSymbol or IFieldSymbol)
            {
                Report(CodeForbiddenMember, $"Forbidden member identifier '{name}' detected in script.", identifier.GetLocation());
                return;
            }

            // 未解析出唯一符号但存在候选成员符号时，保守拦截真正的成员候选。
            if (symbol is null && symbolInfo.CandidateSymbols.Length > 0)
            {
                for (var i = 0; i < symbolInfo.CandidateSymbols.Length; i++)
                {
                    var candidate = symbolInfo.CandidateSymbols[i];
                    if (candidate is IMethodSymbol { MethodKind: not MethodKind.LocalFunction } or IPropertySymbol or IEventSymbol or IFieldSymbol)
                    {
                        Report(CodeForbiddenMember, $"Forbidden member identifier '{name}' detected in script.", identifier.GetLocation());
                        return;
                    }
                }
            }
        }

        private bool IsInsideNameOf(SyntaxNode node)
        {
            for (var current = node.Parent; current is not null; current = current.Parent)
            {
                if (current is InvocationExpressionSyntax inv
                    && inv.Expression is IdentifierNameSyntax id
                    && string.Equals(id.Identifier.ValueText, "nameof", StringComparison.Ordinal)
                    && semanticModel.GetSymbolInfo(inv.Expression, cancellationToken).Symbol is null)
                {
                    return true;
                }
            }

            return false;
        }

        private void ValidateNodeSemantics(SyntaxNode node)
        {
            var symbolInfo = semanticModel.GetSymbolInfo(node, cancellationToken);
            ValidateSymbolInfo(symbolInfo, node.GetLocation());

            var typeInfo = semanticModel.GetTypeInfo(node, cancellationToken);
            if (typeInfo.Type is not null)
                ValidateType(typeInfo.Type, node.GetLocation());
            if (typeInfo.ConvertedType is not null && !SymbolEqualityComparer.Default.Equals(typeInfo.ConvertedType, typeInfo.Type))
                ValidateType(typeInfo.ConvertedType, node.GetLocation());
        }

        private void ValidateDeclaredSymbol(ISymbol? symbol, Location location)
        {
            switch (symbol)
            {
                case IMethodSymbol method:
                    ValidateType(method.ReturnType, location);
                    foreach (var p in method.Parameters)
                        ValidateType(p.Type, location);
                    break;
                case IPropertySymbol prop:
                    ValidateType(prop.Type, location);
                    break;
                case IFieldSymbol field:
                    ValidateType(field.Type, location);
                    break;
            }
        }

        private void ValidateSymbolInfo(SymbolInfo info, Location location)
        {
            if (info.Symbol is not null)
                ValidateSymbol(info.Symbol, location);

            if (info.Symbol is null && info.CandidateSymbols.Length > 0)
            {
                for (var i = 0; i < info.CandidateSymbols.Length; i++)
                    ValidateSymbol(info.CandidateSymbols[i], location);
            }
        }

        private void ValidateSymbol(ISymbol? symbol, Location location)
        {
            if (symbol is null)
                return;

            // 递归穿透别名符号（例如 using S = System; / using F = System.IO.File;）。
            while (symbol is IAliasSymbol alias)
                symbol = alias.Target;

            if (symbol is IErrorTypeSymbol or ITypeParameterSymbol or ILabelSymbol or IRangeVariableSymbol)
                return;

            switch (symbol)
            {
                case INamespaceSymbol nsSymbol:
                    ValidateNamespaceSymbol(nsSymbol, location);
                    return;

                case ITypeSymbol typeSymbol:
                    ValidateType(typeSymbol, location);
                    return;

                case IMethodSymbol methodSymbol:
                    if (methodSymbol.ContainingType is not null)
                        ValidateType(methodSymbol.ContainingType, location);
                    if (methodSymbol.ReturnType is not null)
                        ValidateType(methodSymbol.ReturnType, location);
                    for (var i = 0; i < methodSymbol.TypeArguments.Length; i++)
                        ValidateType(methodSymbol.TypeArguments[i], location);
                    if (methodSymbol.ReducedFrom is not null && methodSymbol.ReducedFrom.ContainingType is not null)
                        ValidateType(methodSymbol.ReducedFrom.ContainingType, location);
                    return;

                case IPropertySymbol propSymbol:
                    ValidateType(propSymbol.ContainingType, location);
                    ValidateType(propSymbol.Type, location);
                    return;

                case IFieldSymbol fieldSymbol:
                    ValidateType(fieldSymbol.ContainingType, location);
                    ValidateType(fieldSymbol.Type, location);
                    return;

                case IEventSymbol eventSymbol:
                    ValidateType(eventSymbol.ContainingType, location);
                    ValidateType(eventSymbol.Type, location);
                    return;

                case ILocalSymbol localSymbol:
                    ValidateType(localSymbol.Type, location);
                    return;

                case IParameterSymbol paramSymbol:
                    ValidateType(paramSymbol.Type, location);
                    return;
            }
        }

        private void ValidateNamespaceSymbol(INamespaceSymbol nsSymbol, Location location)
        {
            if (nsSymbol.IsGlobalNamespace)
                return;

            // 纯脚本内部声明的命名空间（全部定义位置都在本次源码树内）不按外部命名空间拦截。
            var hasMetadataOrigin = false;
            var locations = nsSymbol.Locations;
            for (var i = 0; i < locations.Length; i++)
            {
                if (locations[i].IsInMetadata)
                {
                    hasMetadataOrigin = true;
                    break;
                }
            }

            if (!hasMetadataOrigin)
                return;

            var fullNs = GetFullNamespaceName(nsSymbol);
            if (!policy.IsNamespaceAllowed(fullNs, out var reason))
                Report(CodeForbiddenSymbol, $"{reason} referenced in script.", location);
        }

        private void ValidateType(ITypeSymbol? typeSymbol, Location location)
        {
            if (typeSymbol is null)
                return;

            if (typeSymbol.TypeKind == TypeKind.Error || typeSymbol.TypeKind == TypeKind.TypeParameter)
                return;

            if (typeSymbol.TypeKind == TypeKind.Dynamic)
            {
                if (policy.BlockDynamic)
                    Report(CodeDynamic, "Forbidden 'dynamic' type usage detected in script.", location);
                return;
            }

            switch (typeSymbol)
            {
                case IPointerTypeSymbol ptr:
                    if (policy.BlockUnsafe)
                        Report(CodeUnsafe, "Forbidden pointer type usage detected in script.", location);
                    ValidateType(ptr.PointedAtType, location);
                    return;

                case IFunctionPointerTypeSymbol fnPtr:
                    if (policy.BlockUnsafe)
                        Report(CodeUnsafe, "Forbidden function pointer type usage detected in script.", location);
                    ValidateType(fnPtr.Signature.ReturnType, location);
                    for (var i = 0; i < fnPtr.Signature.Parameters.Length; i++)
                        ValidateType(fnPtr.Signature.Parameters[i].Type, location);
                    return;

                case IArrayTypeSymbol array:
                    ValidateType(array.ElementType, location);
                    return;

                case INamedTypeSymbol named:
                {
                    if (named.IsTupleType)
                    {
                        for (var i = 0; i < named.TupleElements.Length; i++)
                            ValidateType(named.TupleElements[i].Type, location);
                    }

                    for (var i = 0; i < named.TypeArguments.Length; i++)
                        ValidateType(named.TypeArguments[i], location);

                    // 脚本自身程序集内定义的类型允许访问（但其泛型实参已在上方检查）。
                    if (SymbolEqualityComparer.Default.Equals(named.ContainingAssembly, scriptAssembly))
                        return;

                    var ns = GetFullNamespaceName(named.ContainingNamespace);
                    if (!policy.IsNamespaceAllowed(ns, out var nsReason))
                    {
                        Report(CodeForbiddenSymbol, $"{nsReason} via type '{GetFullTypeName(named)}'.", location);
                        return;
                    }

                    var fullTypeName = GetFullTypeName(named.OriginalDefinition);
                    if (policy.IsTypeForbidden(fullTypeName))
                        Report(CodeForbiddenSymbol, $"Forbidden type '{fullTypeName}' referenced in script.", location);

                    return;
                }
            }
        }

        private static string GetFullNamespaceName(INamespaceSymbol? ns)
        {
            if (ns is null || ns.IsGlobalNamespace)
                return string.Empty;

            return ns.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)["global::".Length..];
        }

        private static string GetFullTypeName(INamedTypeSymbol type)
        {
            var display = type.ToDisplayString(new SymbolDisplayFormat(
                globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Omitted,
                typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
                genericsOptions: SymbolDisplayGenericsOptions.None));
            return display;
        }

        private void Report(string code, string message, Location location)
        {
            var span = location.GetLineSpan();
            var filePath = string.IsNullOrEmpty(span.Path) ? "<script>" : span.Path;
            if (!seen.Add((filePath, location.SourceSpan.Start, code, message)))
                return;

            var line = span.StartLinePosition.Line + 1;
            var column = span.StartLinePosition.Character + 1;
            diagnostics.Add(new ScriptDiagnostic(
                ScriptDiagnosticSeverity.Error,
                code,
                message,
                filePath,
                line,
                column));
        }
    }
}
