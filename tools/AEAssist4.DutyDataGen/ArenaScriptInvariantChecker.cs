using System.Numerics;
using AEAssist4.Mechanics;
using AEAssist4.Scripting;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AEAssist4.DutyDataGen;

/// <summary>
/// 动态场地脚本两级不变量检查器：
/// A. 运行时实例化检查（默认边界与 Reset() 幂等性、非 NaN/非正尺寸）；
/// B. Roslyn 语法树检查（常量非法边界尺寸报错、常驻动态边界组件缺 Reset() 告警）。
/// </summary>
internal static class ArenaScriptInvariantChecker
{
    private static readonly HashSet<string> ExcludedComponentNames = new(StringComparer.Ordinal)
    {
        "ArenaObstacleTracker",
        "TileGridMapEffectComponent"
    };

    /// <summary>执行 A 级运行时实例化不变量检查。</summary>
    public static void CheckRuntimeInstance(
        string groupKey,
        IEncounterScript instance,
        Action<string> addError,
        Action<string> addWarning)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(addError);
        ArgumentNullException.ThrowIfNull(addWarning);

        if (instance is EncounterModule module)
        {
            ValidateBounds(groupKey, "DefaultBounds", module.DefaultBounds, addError);
            ValidateBounds(groupKey, "CurrentBounds", module.CurrentBounds, addError);
            InvokeResetTwice(groupKey, module.ResetRun, addError);
            ValidateBounds(groupKey, "DefaultBounds(post-reset)", module.DefaultBounds, addError);
            ValidateBounds(groupKey, "CurrentBounds(post-reset)", module.CurrentBounds, addError);
            return;
        }

        if (instance is MultiBossEncounterScript multi)
        {
            if (multi.ActiveBossModule is { } activeBefore)
            {
                ValidateBounds(groupKey, "ActiveBoss.DefaultBounds", activeBefore.DefaultBounds, addError);
                ValidateBounds(groupKey, "ActiveBoss.CurrentBounds", activeBefore.CurrentBounds, addError);
            }

            InvokeResetTwice(groupKey, multi.ResetRun, addError);

            if (multi.ActiveBossModule is { } activeAfter)
            {
                ValidateBounds(groupKey, "ActiveBoss.DefaultBounds(post-reset)", activeAfter.DefaultBounds, addError);
                ValidateBounds(groupKey, "ActiveBoss.CurrentBounds(post-reset)", activeAfter.CurrentBounds, addError);
            }
        }
    }

    /// <summary>执行 B 级 Roslyn 语法树不变量检查。</summary>
    public static void CheckSyntaxTrees(
        string groupKey,
        ScriptSource[] sources,
        Action<string> addError,
        Action<string> addWarning)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(addError);
        ArgumentNullException.ThrowIfNull(addWarning);

        for (var i = 0; i < sources.Length; i++)
        {
            var src = sources[i];
            if (string.IsNullOrEmpty(src.SourceText))
                continue;

            var tree = CSharpSyntaxTree.ParseText(src.SourceText, path: src.RelativePath);
            var root = tree.GetRoot();
            CheckConstantBoundsCalls(groupKey, src.RelativePath, root, addError);
            CheckPersistentDynamicComponents(groupKey, root, addWarning);
        }
    }

    private static void InvokeResetTwice(string groupKey, Action resetAction, Action<string> addError)
    {
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                resetAction();
            }
            catch (Exception ex)
            {
                addError($"[script:{groupKey}] ResetRun() call #{attempt} threw {ex.GetType().Name}: {ex.Message}");
                return;
            }
        }
    }

    private static void ValidateBounds(string groupKey, string label, ArenaBoundsSpec bounds, Action<string> addError)
    {
        if (!IsFinite(bounds.CenterXZ))
            addError($"[script:{groupKey}] {label} has non-finite CenterXZ ({bounds.CenterXZ.X}, {bounds.CenterXZ.Y}).");

        if (!float.IsFinite(bounds.RotationRad))
            addError($"[script:{groupKey}] {label} has non-finite RotationRad ({bounds.RotationRad}).");

        if (!float.IsFinite(bounds.PlayerEdgeInsetYalms) || bounds.PlayerEdgeInsetYalms < 0f)
            addError($"[script:{groupKey}] {label} has invalid PlayerEdgeInsetYalms ({bounds.PlayerEdgeInsetYalms}).");

        switch (bounds.Shape)
        {
            case ArenaShape.Circle:
                if (!float.IsFinite(bounds.HalfWidthOrRadius) || bounds.HalfWidthOrRadius <= 0f)
                    addError($"[script:{groupKey}] {label} Circle has non-positive/non-finite radius ({bounds.HalfWidthOrRadius}).");
                break;

            case ArenaShape.Rect:
                if (!float.IsFinite(bounds.HalfWidthOrRadius) || bounds.HalfWidthOrRadius <= 0f
                    || !float.IsFinite(bounds.HalfLength) || bounds.HalfLength <= 0f)
                {
                    addError($"[script:{groupKey}] {label} Rect has non-positive/non-finite size ({bounds.HalfWidthOrRadius}, {bounds.HalfLength}).");
                }
                break;

            case ArenaShape.ConvexPolygon:
                if (bounds.VertexCount < 3 || bounds.VertexCount > 8)
                {
                    addError($"[script:{groupKey}] {label} ConvexPolygon has invalid vertex count ({bounds.VertexCount}).");
                }
                else
                {
                    for (var v = 0; v < bounds.VertexCount; v++)
                    {
                        if (!IsFinite(bounds.Vertices[v]))
                        {
                            addError($"[script:{groupKey}] {label} ConvexPolygon vertex[{v}] is non-finite.");
                            break;
                        }
                    }
                }
                break;

            case ArenaShape.CustomDiff:
                if (bounds.VertexCount >= 3)
                {
                    if (bounds.VertexCount > 8)
                    {
                        addError($"[script:{groupKey}] {label} CustomDiff polygon outer has invalid vertex count ({bounds.VertexCount}).");
                    }
                    else
                    {
                        for (var v = 0; v < bounds.VertexCount; v++)
                        {
                            if (!IsFinite(bounds.Vertices[v]))
                            {
                                addError($"[script:{groupKey}] {label} CustomDiff polygon outer vertex[{v}] is non-finite.");
                                break;
                            }
                        }
                    }
                }
                else
                {
                    if (!float.IsFinite(bounds.HalfWidthOrRadius) || bounds.HalfWidthOrRadius <= 0f)
                        addError($"[script:{groupKey}] {label} CustomDiff has non-positive/non-finite outer radius/halfWidth ({bounds.HalfWidthOrRadius}).");
                    if (!float.IsFinite(bounds.HalfLength) || bounds.HalfLength < 0f)
                        addError($"[script:{groupKey}] {label} CustomDiff has invalid outer halfLength ({bounds.HalfLength}).");
                }
                if (!IsFinite(bounds.CutoutCenterXZ))
                    addError($"[script:{groupKey}] {label} CustomDiff has non-finite CutoutCenterXZ.");
                if (!float.IsFinite(bounds.CutoutRadiusOrHalfWidth) || bounds.CutoutRadiusOrHalfWidth < 0f)
                    addError($"[script:{groupKey}] {label} CustomDiff has invalid CutoutRadiusOrHalfWidth ({bounds.CutoutRadiusOrHalfWidth}).");
                if (!float.IsFinite(bounds.CutoutHalfLength) || bounds.CutoutHalfLength < 0f)
                    addError($"[script:{groupKey}] {label} CustomDiff has invalid CutoutHalfLength ({bounds.CutoutHalfLength}).");
                break;
        }

        if (bounds.CutoutCount > ArenaBoundsSpec.MaxCutouts)
        {
            addError($"[script:{groupKey}] {label} has invalid CutoutCount ({bounds.CutoutCount} > {ArenaBoundsSpec.MaxCutouts}).");
            return;
        }

        for (var i = 0; i < bounds.CutoutCount; i++)
        {
            var c = bounds.Cutouts[i];
            if (!IsFinite(c.CenterXZ) || !float.IsFinite(c.RotationRad))
                addError($"[script:{groupKey}] {label} Cutout[{i}] has non-finite center/rotation.");
            if (!float.IsFinite(c.Radius) || c.Radius <= 0f)
                addError($"[script:{groupKey}] {label} Cutout[{i}] has non-positive/non-finite radius/halfWidth ({c.Radius}).");
            if (c.IsRect && (!float.IsFinite(c.HalfLength) || c.HalfLength <= 0f))
                addError($"[script:{groupKey}] {label} Cutout[{i}] Rect has non-positive/non-finite halfLength ({c.HalfLength}).");
        }
    }

    private static void CheckConstantBoundsCalls(string groupKey, string relPath, SyntaxNode root, Action<string> addError)
    {
        foreach (var inv in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (inv.Expression is not MemberAccessExpressionSyntax ma)
                continue;

            var typeName = GetSimpleTypeName(ma.Expression);
            var methodName = ma.Name.Identifier.ValueText;
            if (typeName is not ("ArenaBoundsSpec" or "ArenaCutout") || methodName is not ("Circle" or "Rect"))
                continue;

            var args = inv.ArgumentList.Arguments;
            var line = inv.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

            if (methodName == "Circle")
            {
                CheckPositiveArg(groupKey, relPath, line, $"{typeName}.Circle", args, positionalIndex: 1, "radiusYalms", addError);
                if (typeName == "ArenaBoundsSpec")
                    CheckNonNegativeArg(groupKey, relPath, line, $"{typeName}.Circle", args, positionalIndex: 2, "edgeInsetYalms", addError);
            }
            else
            {
                CheckPositiveArg(groupKey, relPath, line, $"{typeName}.Rect", args, positionalIndex: 1, "halfWidthYalms", addError);
                CheckPositiveArg(groupKey, relPath, line, $"{typeName}.Rect", args, positionalIndex: 2, "halfLengthYalms", addError);
                CheckFiniteArg(groupKey, relPath, line, $"{typeName}.Rect", args, positionalIndex: 3, "rotationRad", addError);
                if (typeName == "ArenaBoundsSpec")
                    CheckNonNegativeArg(groupKey, relPath, line, $"{typeName}.Rect", args, positionalIndex: 4, "edgeInsetYalms", addError);
            }
        }
    }

    private static void CheckPositiveArg(
        string groupKey,
        string relPath,
        int line,
        string target,
        SeparatedSyntaxList<ArgumentSyntax> args,
        int positionalIndex,
        string paramName,
        Action<string> addError)
    {
        var arg = FindArgument(args, positionalIndex, paramName);
        if (arg is null || !TryEvaluateConstantDouble(arg.Expression, out var val))
            return;

        if (!double.IsFinite(val) || val <= 0d)
            addError($"[script:{groupKey}] {relPath}:{line} {target} argument '{paramName}' must be positive and finite (got {arg.Expression}).");
    }

    private static void CheckNonNegativeArg(
        string groupKey,
        string relPath,
        int line,
        string target,
        SeparatedSyntaxList<ArgumentSyntax> args,
        int positionalIndex,
        string paramName,
        Action<string> addError)
    {
        var arg = FindArgument(args, positionalIndex, paramName);
        if (arg is null || !TryEvaluateConstantDouble(arg.Expression, out var val))
            return;

        if (!double.IsFinite(val) || val < 0d)
            addError($"[script:{groupKey}] {relPath}:{line} {target} argument '{paramName}' must be non-negative and finite (got {arg.Expression}).");
    }

    private static void CheckFiniteArg(
        string groupKey,
        string relPath,
        int line,
        string target,
        SeparatedSyntaxList<ArgumentSyntax> args,
        int positionalIndex,
        string paramName,
        Action<string> addError)
    {
        var arg = FindArgument(args, positionalIndex, paramName);
        if (arg is null || !TryEvaluateConstantDouble(arg.Expression, out var val))
            return;

        if (!double.IsFinite(val))
            addError($"[script:{groupKey}] {relPath}:{line} {target} argument '{paramName}' must be finite (got {arg.Expression}).");
    }

    private static ArgumentSyntax? FindArgument(SeparatedSyntaxList<ArgumentSyntax> args, int positionalIndex, string paramName)
    {
        foreach (var a in args)
        {
            if (a.NameColon is not null && string.Equals(a.NameColon.Name.Identifier.ValueText, paramName, StringComparison.Ordinal))
                return a;
        }

        if (positionalIndex < args.Count && args[positionalIndex].NameColon is null)
            return args[positionalIndex];

        return null;
    }

    private static bool TryEvaluateConstantDouble(ExpressionSyntax expr, out double value)
    {
        value = 0d;
        switch (expr)
        {
            case ParenthesizedExpressionSyntax paren:
                return TryEvaluateConstantDouble(paren.Expression, out value);

            case PrefixUnaryExpressionSyntax unary when unary.IsKind(SyntaxKind.UnaryMinusExpression):
                if (TryEvaluateConstantDouble(unary.Operand, out var neg))
                {
                    value = -neg;
                    return true;
                }
                return false;

            case PrefixUnaryExpressionSyntax unary when unary.IsKind(SyntaxKind.UnaryPlusExpression):
                return TryEvaluateConstantDouble(unary.Operand, out value);

            case LiteralExpressionSyntax lit when lit.IsKind(SyntaxKind.NumericLiteralExpression):
                if (lit.Token.Value is float f) { value = f; return true; }
                if (lit.Token.Value is double d) { value = d; return true; }
                if (lit.Token.Value is decimal dec) { value = (double)dec; return true; }
                if (lit.Token.Value is int i) { value = i; return true; }
                if (lit.Token.Value is long l) { value = l; return true; }
                if (lit.Token.Value is uint ui) { value = ui; return true; }
                if (lit.Token.Value is ulong ul) { value = ul; return true; }
                return false;

            case MemberAccessExpressionSyntax ma:
            {
                var owner = GetSimpleTypeName(ma.Expression);
                if (owner is not ("float" or "Single" or "double" or "Double"))
                    return false;
                var member = ma.Name.Identifier.ValueText;
                if (member == "NaN") { value = double.NaN; return true; }
                if (member == "PositiveInfinity") { value = double.PositiveInfinity; return true; }
                if (member == "NegativeInfinity") { value = double.NegativeInfinity; return true; }
                if (member == "Epsilon") { value = owner is "float" or "Single" ? float.Epsilon : double.Epsilon; return true; }
                return false;
            }

            default:
                return false;
        }
    }

    private static void CheckPersistentDynamicComponents(string groupKey, SyntaxNode root, Action<string> addWarning)
    {
        foreach (var cls in root.DescendantNodes().OfType<ClassDeclarationSyntax>())
        {
            var className = cls.Identifier.ValueText;
            if (ExcludedComponentNames.Contains(className))
                continue;

            if (!InheritsEncounterComponent(cls))
                continue;

            if (!DeclaresModulePersistentLifetime(cls))
                continue;

            if (!CallsArenaMutationMethod(cls))
                continue;

            if (!HasMutableInstanceField(cls))
                continue;

            if (OverridesReset(cls))
                continue;

            addWarning($"[script:{groupKey}] Dynamic arena component '{className}' mutates SetCurrentBounds/SetArenaModifier without overriding Reset().");
        }
    }

    private static bool InheritsEncounterComponent(ClassDeclarationSyntax cls)
    {
        if (cls.BaseList is null)
            return false;

        foreach (var bt in cls.BaseList.Types)
        {
            var baseName = GetSimpleTypeName(bt.Type);
            if (baseName == "EncounterComponent")
                return true;
        }
        return false;
    }

    private static bool DeclaresModulePersistentLifetime(ClassDeclarationSyntax cls)
    {
        foreach (var prop in cls.Members.OfType<PropertyDeclarationSyntax>())
        {
            if (prop.Identifier.ValueText != "Lifetime")
                continue;

            if (prop.ExpressionBody is not null && ReferencesModulePersistent(prop.ExpressionBody.Expression))
                return true;

            if (prop.AccessorList is not null)
            {
                foreach (var acc in prop.AccessorList.Accessors)
                {
                    if (!acc.IsKind(SyntaxKind.GetAccessorDeclaration))
                        continue;
                    if (acc.ExpressionBody is not null && ReferencesModulePersistent(acc.ExpressionBody.Expression))
                        return true;
                    if (acc.Body is not null)
                    {
                        foreach (var ret in acc.Body.DescendantNodes().OfType<ReturnStatementSyntax>())
                        {
                            if (ret.Expression is not null && ReferencesModulePersistent(ret.Expression))
                                return true;
                        }
                    }
                }
            }
        }
        return false;
    }

    private static bool ReferencesModulePersistent(ExpressionSyntax expr) =>
        expr switch
        {
            MemberAccessExpressionSyntax ma => ma.Name.Identifier.ValueText == "ModulePersistent",
            IdentifierNameSyntax id => id.Identifier.ValueText == "ModulePersistent",
            _ => false
        };

    private static bool CallsArenaMutationMethod(ClassDeclarationSyntax cls)
    {
        foreach (var node in cls.DescendantNodes(n => n == cls || n is not TypeDeclarationSyntax))
        {
            if (node is not InvocationExpressionSyntax inv)
                continue;

            var name = inv.Expression switch
            {
                MemberAccessExpressionSyntax ma => ma.Name.Identifier.ValueText,
                IdentifierNameSyntax id => id.Identifier.ValueText,
                _ => null
            };
            if (name is "SetCurrentBounds" or "SetArenaModifier")
                return true;
        }
        return false;
    }

    private static readonly HashSet<string> MutableCollectionTypeNames = new(StringComparer.Ordinal)
    {
        "List",
        "Dictionary",
        "HashSet",
        "Queue",
        "Stack",
        "LinkedList",
        "SortedDictionary",
        "SortedList",
        "SortedSet",
        "Collection",
        "ObservableCollection",
        "ConcurrentDictionary",
        "ConcurrentQueue",
        "ConcurrentBag",
        "ConcurrentStack",
        "StringBuilder",
        "BitArray"
    };

    private static bool HasMutableInstanceField(ClassDeclarationSyntax cls)
    {
        foreach (var field in cls.Members.OfType<FieldDeclarationSyntax>())
        {
            var isStaticOrConst = false;
            var isReadOnly = false;
            foreach (var mod in field.Modifiers)
            {
                if (mod.IsKind(SyntaxKind.StaticKeyword) || mod.IsKind(SyntaxKind.ConstKeyword))
                {
                    isStaticOrConst = true;
                    break;
                }
                if (mod.IsKind(SyntaxKind.ReadOnlyKeyword))
                    isReadOnly = true;
            }
            if (isStaticOrConst || field.Declaration.Variables.Count == 0)
                continue;

            if (!isReadOnly || IsMutableContainerType(field.Declaration.Type))
                return true;
        }
        return false;
    }

    private static bool IsMutableContainerType(TypeSyntax type) =>
        type switch
        {
            ArrayTypeSyntax => true,
            NullableTypeSyntax n => IsMutableContainerType(n.ElementType),
            _ => MutableCollectionTypeNames.Contains(GetSimpleTypeName(type))
        };

    private static bool OverridesReset(ClassDeclarationSyntax cls)
    {
        foreach (var method in cls.Members.OfType<MethodDeclarationSyntax>())
        {
            if (method.Identifier.ValueText != "Reset")
                continue;
            if (method.ParameterList.Parameters.Count != 0)
                continue;
            foreach (var mod in method.Modifiers)
            {
                if (mod.IsKind(SyntaxKind.OverrideKeyword))
                    return true;
            }
        }
        return false;
    }

    private static string GetSimpleTypeName(SyntaxNode node) =>
        node switch
        {
            IdentifierNameSyntax id => id.Identifier.ValueText,
            QualifiedNameSyntax qn => qn.Right.Identifier.ValueText,
            AliasQualifiedNameSyntax aqn => aqn.Name.Identifier.ValueText,
            MemberAccessExpressionSyntax ma => ma.Name.Identifier.ValueText,
            PredefinedTypeSyntax pt => pt.Keyword.ValueText,
            GenericNameSyntax gn => gn.Identifier.ValueText,
            _ => string.Empty
        };

    private static bool IsFinite(Vector2 v) => float.IsFinite(v.X) && float.IsFinite(v.Y);
}
