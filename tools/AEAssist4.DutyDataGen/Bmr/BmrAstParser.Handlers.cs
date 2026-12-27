using System.Globalization;
using System.Numerics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AEAssist4.DutyDataGen.Bmr;

/// <summary>BmrAstParser 枚举引用提取与常量/几何表达式求值分部类。</summary>
internal sealed partial class BmrAstParser
{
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

    internal static bool TryEvalShape(
        ExpressionSyntax expr,
        NamespaceIndex index,
        string owner,
        out BmrAoeShape shape,
        int depth = 0,
        string? expectedType = null)
    {
        shape = default;
        if (depth > MaxEvalDepth)
            return false;

        if (expr is ParenthesizedExpressionSyntax par)
            return TryEvalShape(par.Expression, index, owner, out shape, depth + 1, expectedType);

        if (expr is IdentifierNameSyntax id
            && index.TryGetStaticMemberWithType(owner, owner, id.Identifier.ValueText, out var f, out var fType))
            return TryEvalShape(f, index, owner, out shape, depth + 1, fType ?? expectedType);

        if (expr is MemberAccessExpressionSyntax ma)
        {
            var leftType = LastSegment(ma.Expression.ToString());
            var member = ma.Name.Identifier.ValueText;
            var key = $"{leftType}.{member}";
            if (index.StaticFields.TryGetValue(key, out var mf))
            {
                var mType = index.StaticFieldTypes.GetValueOrDefault(key) ?? expectedType;
                return TryEvalShape(mf, index, leftType, out shape, depth + 1, mType);
            }
            var fullKey = ma.ToString();
            if (index.StaticFields.TryGetValue(fullKey, out mf))
            {
                var mType = index.StaticFieldTypes.GetValueOrDefault(fullKey) ?? expectedType;
                return TryEvalShape(mf, index, leftType, out shape, depth + 1, mType);
            }
            if (index.TryGetStaticMemberWithType(owner, owner, member, out mf, out var mType2))
                return TryEvalShape(mf, index, leftType, out shape, depth + 1, mType2 ?? expectedType);
        }

        if (TryEvalFloat(expr, index, owner, out var radius, depth + 1) && radius > 0f)
        {
            shape = new BmrAoeShape("Circle", radius, 0f, 0f);
            return true;
        }

        if (expr is not BaseObjectCreationExpressionSyntax obj || obj.ArgumentList is null)
            return false;

        var typeName = NormalizeTypeName(GetCreatedTypeName(obj, expectedType ?? string.Empty));
        var a = obj.ArgumentList.Arguments;
        switch (typeName)
        {
            case "AOEShapeCircle":
                if (a.Count >= 1 && TryEvalFloat(a[0].Expression, index, owner, out var cr, depth + 1))
                {
                    var inv = TryEvalNamedOrPosBool(a, 1, "invertForbiddenZone");
                    shape = new BmrAoeShape("Circle", MathF.Max(0.5f, cr), 0f, 0f, InvertForbiddenZone: inv);
                    return true;
                }
                return false;
            case "AOEShapeDonut":
                if (a.Count >= 2
                    && TryEvalFloat(a[0].Expression, index, owner, out var di, depth + 1)
                    && TryEvalFloat(a[1].Expression, index, owner, out var douter, depth + 1))
                {
                    var inv = TryEvalNamedOrPosBool(a, 2, "invertForbiddenZone");
                    shape = new BmrAoeShape("Donut", MathF.Max(1f, douter), MathF.Max(0.1f, di), 0f, InvertForbiddenZone: inv);
                    return true;
                }
                return false;
            case "AOEShapeCone":
                if (a.Count >= 2
                    && TryEvalFloat(a[0].Expression, index, owner, out var cor, depth + 1)
                    && TryEvalAngleRad(a[1].Expression, index, owner, out var coa, depth + 1))
                {
                    var dirOff = TryEvalNamedOrPosAngle(a, 2, "directionOffset", index, owner, depth + 1);
                    var inv = TryEvalNamedOrPosBool(a, 3, "invertForbiddenZone");
                    shape = new BmrAoeShape("Cone", MathF.Max(0.5f, cor), Math.Clamp(MathF.Abs(coa), 0.05f, MathF.PI), 0f, DirectionOffsetRad: dirOff, InvertForbiddenZone: inv);
                    return true;
                }
                return false;
            case "AOEShapeTriCone":
                if (a.Count >= 2
                    && TryEvalFloat(a[0].Expression, index, owner, out var tcr, depth + 1)
                    && TryEvalAngleRad(a[1].Expression, index, owner, out var tca, depth + 1))
                {
                    var dirOff = TryEvalNamedOrPosAngle(a, 2, "directionOffset", index, owner, depth + 1);
                    var inv = TryEvalNamedOrPosBool(a, 3, "invertForbiddenZone");
                    shape = new BmrAoeShape("TriCone", MathF.Max(0.5f, tcr), Math.Clamp(MathF.Abs(tca), 0.05f, MathF.PI), 0f, DirectionOffsetRad: dirOff, InvertForbiddenZone: inv);
                    return true;
                }
                return false;
            case "AOEShapeRect":
                if (a.Count >= 2
                    && TryEvalFloat(a[0].Expression, index, owner, out var rlen, depth + 1)
                    && TryEvalFloat(a[1].Expression, index, owner, out var rhw, depth + 1))
                {
                    var back = a.Count >= 3 && a[2].NameColon is null && TryEvalFloat(a[2].Expression, index, owner, out var rb, depth + 1) ? MathF.Max(0f, rb) : 0f;
                    var dirOff = TryEvalNamedOrPosAngle(a, 3, "directionOffset", index, owner, depth + 1);
                    var inv = TryEvalNamedOrPosBool(a, 4, "invertForbiddenZone");
                    shape = new BmrAoeShape("Rect", MathF.Max(0.5f, rlen), MathF.Max(0.25f, rhw), back, DirectionOffsetRad: dirOff, InvertForbiddenZone: inv);
                    return true;
                }
                return false;
            case "AOEShapeCross":
                if (a.Count >= 2
                    && TryEvalFloat(a[0].Expression, index, owner, out var xlen, depth + 1)
                    && TryEvalFloat(a[1].Expression, index, owner, out var xhw, depth + 1))
                {
                    var dirOff = TryEvalNamedOrPosAngle(a, 2, "directionOffset", index, owner, depth + 1);
                    var inv = TryEvalNamedOrPosBool(a, 3, "invertForbiddenZone");
                    shape = new BmrAoeShape("Cross", MathF.Max(0.5f, xlen), MathF.Max(0.25f, xhw), 0f, DirectionOffsetRad: dirOff, InvertForbiddenZone: inv);
                    return true;
                }
                return false;
            case "AOEShapeDonutSector":
                if (a.Count >= 3
                    && TryEvalFloat(a[0].Expression, index, owner, out var dsi, depth + 1)
                    && TryEvalFloat(a[1].Expression, index, owner, out var dso, depth + 1)
                    && TryEvalAngleRad(a[2].Expression, index, owner, out var dsa, depth + 1))
                {
                    var dirOff = TryEvalNamedOrPosAngle(a, 3, "directionOffset", index, owner, depth + 1);
                    var inv = TryEvalNamedOrPosBool(a, 4, "invertForbiddenZone");
                    // Canonical AE4 order: Param1 = outerRadius, Param2 = innerRadius, Param3 = halfAngleRad.
                    shape = new BmrAoeShape("DonutSector", MathF.Max(1f, dso), MathF.Max(0.1f, dsi), Math.Clamp(MathF.Abs(dsa), 0.05f, MathF.PI), DirectionOffsetRad: dirOff, InvertForbiddenZone: inv);
                    return true;
                }
                return false;
            case "AOEShapeCapsule":
                if (a.Count >= 2
                    && TryEvalFloat(a[0].Expression, index, owner, out var capR, depth + 1)
                    && TryEvalFloat(a[1].Expression, index, owner, out var capLen, depth + 1))
                {
                    var dirOff = TryEvalNamedOrPosAngle(a, 2, "directionOffset", index, owner, depth + 1);
                    var inv = TryEvalNamedOrPosBool(a, 3, "invertForbiddenZone");
                    shape = new BmrAoeShape("Capsule", MathF.Max(0.5f, capLen), MathF.Max(0.25f, capR), 0f, DirectionOffsetRad: dirOff, InvertForbiddenZone: inv);
                    return true;
                }
                return false;
            case "AOEShapeArcCapsule":
                if (a.Count >= 2
                    && TryEvalFloat(a[0].Expression, index, owner, out var arcR, depth + 1)
                    && TryEvalAngleRad(a[1].Expression, index, owner, out var arcLen, depth + 1))
                {
                    var inv = TryEvalNamedOrPosBool(a, 3, "invertForbiddenZone");
                    // AE4 ArcCapsule: Param1 = radius, Param2 = halfAngleRad, Param3 = pipeHalfWidth.
                    shape = new BmrAoeShape("ArcCapsule", MathF.Max(0.5f, arcR), Math.Clamp(MathF.Abs(arcLen) * 0.5f, 0.05f, MathF.PI), 2f, InvertForbiddenZone: inv);
                    return true;
                }
                return false;
            default:
                return false;
        }
    }

    private static float TryEvalNamedOrPosAngle(
        SeparatedSyntaxList<ArgumentSyntax> a,
        int posIndex,
        string name,
        NamespaceIndex index,
        string owner,
        int depth)
    {
        foreach (var arg in a)
        {
            if (arg.NameColon is not null && string.Equals(arg.NameColon.Name.Identifier.ValueText, name, StringComparison.OrdinalIgnoreCase))
                return TryEvalAngleRad(arg.Expression, index, owner, out var named, depth) ? named : 0f;
        }
        if (posIndex < a.Count && a[posIndex].NameColon is null)
            return TryEvalAngleRad(a[posIndex].Expression, index, owner, out var pos, depth) ? pos : 0f;
        return 0f;
    }

    private static bool TryEvalNamedOrPosBool(SeparatedSyntaxList<ArgumentSyntax> a, int posIndex, string name)
    {
        foreach (var arg in a)
        {
            if (arg.NameColon is not null && string.Equals(arg.NameColon.Name.Identifier.ValueText, name, StringComparison.OrdinalIgnoreCase))
                return arg.Expression.ToString().Contains("true", StringComparison.OrdinalIgnoreCase);
        }
        if (posIndex < a.Count && a[posIndex].NameColon is null)
            return a[posIndex].Expression.ToString().Contains("true", StringComparison.OrdinalIgnoreCase);
        return false;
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
