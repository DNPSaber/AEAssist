using System;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace AEAssist4.Analyzers;

/// <summary>
/// 分析器与增量源生成器共用的零分配符号、语法解包、生成文件、ImGui 成对调用与 <c>nameof</c> 判定辅助方法。
/// </summary>
internal static class AnalyzerHelpers
{
    private static readonly object BoxedTrue = new();
    private static readonly object BoxedFalse = new();
    private static readonly ConditionalWeakTable<SyntaxTree, object> GeneratedTreeCache = new();
    private static readonly char[] PathSeparators = ['\\', '/'];

    /// <summary>ImGui 成对调用名集合（与 <see cref="NoManualImGuiPairingAnalyzer"/> 和 <see cref="HostBoundaryInvariantsAnalyzer"/> 共享）。</summary>
    public static readonly ImmutableHashSet<string> ImGuiPairedCalls = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        // 窗口、容器与分栏
        "Begin",
        "End",
        "BeginChild",
        "EndChild",
        "BeginChildFrame",
        "EndChildFrame",
        "BeginGroup",
        "EndGroup",
        "BeginCombo",
        "EndCombo",
        "BeginListBox",
        "EndListBox",
        "BeginTabBar",
        "EndTabBar",
        "BeginTabItem",
        "EndTabItem",
        "BeginMenu",
        "EndMenu",
        "BeginMenuBar",
        "EndMenuBar",
        "BeginMainMenuBar",
        "EndMainMenuBar",
        "BeginTable",
        "EndTable",
        "BeginDisabled",
        "EndDisabled",
        "BeginDragDropSource",
        "EndDragDropSource",
        "BeginDragDropTarget",
        "EndDragDropTarget",
        "Columns",
        "TreeNode",
        "TreeNodeEx",
        "TreePush",
        "TreePop",
        "Indent",
        "Unindent",
        // 弹出层 / tooltip
        "BeginPopup",
        "BeginPopupModal",
        "BeginPopupContextItem",
        "BeginPopupContextWindow",
        "BeginPopupContextVoid",
        "EndPopup",
        "BeginTooltip",
        "BeginItemTooltip",
        "EndTooltip",
        // 状态栈
        "PushStyleColor",
        "PopStyleColor",
        "PushStyleVar",
        "PopStyleVar",
        "PushID",
        "PopID",
        "PushFont",
        "PopFont",
        "PushItemWidth",
        "PopItemWidth",
        "PushClipRect",
        "PopClipRect",
        "PushTextWrapPos",
        "PopTextWrapPos",
        "PushTabStop",
        "PopTabStop",
        "PushAllowKeyboardFocus",
        "PopAllowKeyboardFocus",
        "PushButtonRepeat",
        "PopButtonRepeat",
        "PushTextureID",
        "PopTextureID",
        "PushItemFlag",
        "PopItemFlag");

    public static readonly ImmutableHashSet<string> ImGuiPPairedCalls = ImGuiPairedCalls.Union(new[]
    {
        "BeginChildEx",
        "BeginPopupEx",
        "BeginColumns",
        "EndColumns",
        "BeginViewportSideBar",
        "PushColumnsBackground",
        "PopColumnsBackground",
        "PushFocusScope",
        "PopFocusScope",
        "PushMultiItemsWidths",
        "TreeNodeBehavior",
    });

    public static readonly ImmutableHashSet<string> ImDrawListPairedCalls = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "PushClipRect",
        "PushClipRectFullScreen",
        "PopClipRect",
        "PushTextureID",
        "PopTextureID",
        "ChannelsSplit",
        "ChannelsMerge");

    public static readonly ImmutableHashSet<string> ImPlotPairedCalls = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "BeginPlot",
        "EndPlot",
        "BeginSubplots",
        "EndSubplots",
        "BeginLegendPopup",
        "EndLegendPopup",
        "BeginAlignedPlots",
        "EndAlignedPlots",
        "BeginDragDropTargetPlot",
        "BeginDragDropTargetAxis",
        "BeginDragDropTargetLegend",
        "EndDragDropTarget",
        "BeginDragDropSourcePlot",
        "BeginDragDropSourceAxis",
        "BeginDragDropSourceItem",
        "EndDragDropSource",
        "PushStyleColor",
        "PopStyleColor",
        "PushStyleVar",
        "PopStyleVar",
        "PushColormap",
        "PopColormap",
        "PushPlotClipRect",
        "PopPlotClipRect");

    public static readonly ImmutableHashSet<string> AllImGuiPairedCallNames = ImGuiPPairedCalls
        .Union(ImDrawListPairedCalls)
        .Union(ImPlotPairedCalls);

    /// <summary>提取调用表达式中的方法简单名（支持成员访问、简单名、泛型名与条件成员绑定）。</summary>
    public static string? ExtractInvokedName(ExpressionSyntax expression) => expression switch
    {
        MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
        GenericNameSyntax generic => generic.Identifier.ValueText,
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
        _ => null,
    };

    /// <summary>剥离外层括号与强制转换表达式。</summary>
    public static ExpressionSyntax UnwrapExpression(ExpressionSyntax expression)
    {
        var current = expression;
        while (true)
        {
            switch (current)
            {
                case ParenthesizedExpressionSyntax paren:
                    current = paren.Expression;
                    break;
                case CastExpressionSyntax cast:
                    current = cast.Expression;
                    break;
                default:
                    return current;
            }
        }
    }

    /// <summary>剥离外层括号、强制转换以及单实参委托构造器（如 <c>new Action(...)</c>、<c>new ThreadStart(...)</c>）。</summary>
    public static ExpressionSyntax UnwrapDelegateExpression(
        ExpressionSyntax expression,
        SemanticModel semanticModel,
        CancellationToken ct)
    {
        var current = expression;
        while (true)
        {
            current = UnwrapExpression(current);
            if (current is ObjectCreationExpressionSyntax { ArgumentList.Arguments.Count: 1 } creation
                && semanticModel.GetTypeInfo(creation, ct).Type is { TypeKind: TypeKind.Delegate })
            {
                current = creation.ArgumentList.Arguments[0].Expression;
                continue;
            }

            return current;
        }
    }

    /// <summary>判断程序集名是否为生产 ACR 包（<c>AEAssist.ACR.*</c> 或 <c>AEAssist4.ACR.Common</c>）。</summary>
    public static bool IsAcrAssemblyName(string? assemblyName)
        => !string.IsNullOrEmpty(assemblyName)
            && (assemblyName!.StartsWith("AEAssist.ACR.", StringComparison.Ordinal)
                || string.Equals(assemblyName, "AEAssist4.ACR.Common", StringComparison.Ordinal));

    /// <summary>判断编译单元是否为生产 ACR 包（按程序集名约定，或非 <c>AEAssist4*</c> 且引用 <c>AEAssist4.ACR.Common</c>）。</summary>
    public static bool IsAcrCompilation(Compilation compilation)
    {
        var assemblyName = compilation.AssemblyName ?? string.Empty;
        if (IsAcrAssemblyName(assemblyName))
            return true;

        // ACR 包将 <AssemblyName> 设为 <Job>AI（如 GunbreakerAI），按引用 AEAssist4.ACR.Common 识别；宿主工程一律排除。
        if (assemblyName.StartsWith("AEAssist4", StringComparison.Ordinal))
            return false;

        foreach (var reference in compilation.ReferencedAssemblyNames)
        {
            if (string.Equals(reference.Name, "AEAssist4.ACR.Common", StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    /// <summary>判断语法节点是否位于 XML 文档注释的 <c>cref</c> 引用内部。</summary>
    public static bool IsInsideCref(SyntaxNode node)
    {
        for (var current = node.Parent; current is not null; current = current.Parent)
        {
            if (current is CrefSyntax or XmlCrefAttributeSyntax)
                return true;
        }

        return false;
    }

    /// <summary>判断语法节点是否位于编译期常量 <c>nameof(...)</c> 实参内部。</summary>
    public static bool IsInsideNameOf(SyntaxNode node, SemanticModel semanticModel, CancellationToken ct)
    {
        for (var current = node.Parent; current is not null; current = current.Parent)
        {
            if (current is InvocationExpressionSyntax
                {
                    Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" }
                } inv
                && (semanticModel.GetOperation(inv, ct) is INameOfOperation
                    || semanticModel.GetConstantValue(inv, ct).HasValue))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>判断指定位置是否落在生成文件语法树中。</summary>
    public static bool IsGeneratedLocation(Location location)
        => IsGeneratedSyntaxTree(location.SourceTree);

    /// <summary>判断语法树是否为自动生成代码（按文件名约定或文件头 <c>&lt;auto-generated&gt;</c> 注释判定并按树弱引用缓存）。</summary>
    public static bool IsGeneratedSyntaxTree(SyntaxTree? tree)
    {
        if (tree is null)
            return false;

        if (GeneratedTreeCache.TryGetValue(tree, out var cached))
            return ReferenceEquals(cached, BoxedTrue);

        var computed = IsGeneratedFilePath(tree.FilePath) || HasAutoGeneratedHeader(tree);
        try
        {
            GeneratedTreeCache.Add(tree, computed ? BoxedTrue : BoxedFalse);
        }
        catch (ArgumentException)
        {
            // 并发线程已写入同一 SyntaxTree 的判定结果。
        }

        return computed;
    }

    /// <summary>判断符号所在命名空间是否为 <c>AEAssist4.ImGuiEx</c> 或其子命名空间（零分配）。</summary>
    public static bool IsInImGuiExNamespace(ISymbol? symbol)
    {
        for (var container = symbol; container is not null; container = container.ContainingSymbol)
        {
            if (container is INamespaceSymbol ns && IsNamespaceOrChild(ns, "AEAssist4", "ImGuiEx"))
                return true;
        }

        return false;
    }

    /// <summary>判断命名空间是否为 <c>Dalamud</c> 或其子命名空间（零分配）。</summary>
    public static bool IsDalamudNamespace(INamespaceSymbol? ns)
        => IsNamespaceOrChild(ns, "Dalamud");

    /// <summary>判断命名空间是否为指定的 1 段根命名空间或其子命名空间（零分配）。</summary>
    public static bool IsNamespaceOrChild(INamespaceSymbol? ns, string first)
    {
        if (ns is null || ns.IsGlobalNamespace)
            return false;

        var current = ns;
        while (!current.ContainingNamespace.IsGlobalNamespace)
            current = current.ContainingNamespace;

        return current.Name == first;
    }

    /// <summary>判断命名空间是否为指定的 2 段命名空间或其子命名空间（零分配）。</summary>
    public static bool IsNamespaceOrChild(INamespaceSymbol? ns, string first, string second)
    {
        if (ns is null || ns.IsGlobalNamespace)
            return false;

        for (var current = ns; !current.IsGlobalNamespace; current = current.ContainingNamespace)
        {
            if (current.Name == second
                && current.ContainingNamespace is { IsGlobalNamespace: false } parent
                && parent.Name == first
                && parent.ContainingNamespace.IsGlobalNamespace)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>判断命名空间是否为指定的 3 段命名空间或其子命名空间（零分配）。</summary>
    public static bool IsNamespaceOrChild(INamespaceSymbol? ns, string first, string second, string third)
    {
        if (ns is null || ns.IsGlobalNamespace)
            return false;

        for (var current = ns; !current.IsGlobalNamespace; current = current.ContainingNamespace)
        {
            if (IsExactNamespace(current, first, second, third))
                return true;
        }

        return false;
    }

    /// <summary>精确匹配 2 段命名空间（零分配）。</summary>
    public static bool IsExactNamespace(INamespaceSymbol? ns, string first, string second)
        => ns is { IsGlobalNamespace: false }
            && ns.Name == second
            && ns.ContainingNamespace is { IsGlobalNamespace: false } p1
            && p1.Name == first
            && p1.ContainingNamespace.IsGlobalNamespace;

    /// <summary>精确匹配 3 段命名空间（零分配）。</summary>
    public static bool IsExactNamespace(INamespaceSymbol? ns, string first, string second, string third)
        => ns is { IsGlobalNamespace: false }
            && ns.Name == third
            && ns.ContainingNamespace is { IsGlobalNamespace: false } p2
            && p2.Name == second
            && p2.ContainingNamespace is { IsGlobalNamespace: false } p1
            && p1.Name == first
            && p1.ContainingNamespace.IsGlobalNamespace;

    /// <summary>从根命名空间按段查找指定 3 段命名空间是否存在。</summary>
    public static bool ContainsNamespace(INamespaceSymbol root, string first, string second, string third)
    {
        var n1 = FindChildNamespace(root, first);
        if (n1 is null)
            return false;
        var n2 = FindChildNamespace(n1, second);
        if (n2 is null)
            return false;
        return FindChildNamespace(n2, third) is not null;
    }

    /// <summary>判断指定类型自身或任意外层包含类型是否为未闭合泛型定义（包含泛型类型参数）。</summary>
    public static bool HasOpenTypeParameters(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (current.TypeParameters.Length > 0 && !IsClosedGeneric(current))
                return true;
        }

        return false;
    }

    private static bool IsClosedGeneric(INamedTypeSymbol type)
    {
        if (type.IsUnboundGenericType)
            return false;

        foreach (var arg in type.TypeArguments)
        {
            if (arg.TypeKind == TypeKind.TypeParameter)
                return false;
            if (arg is INamedTypeSymbol named && HasOpenTypeParameters(named))
                return false;
        }

        return true;
    }

    private static INamespaceSymbol? FindChildNamespace(INamespaceSymbol parent, string name)
    {
        foreach (var child in parent.GetNamespaceMembers())
        {
            if (child.Name == name)
                return child;
        }

        return null;
    }

    private static bool IsGeneratedFilePath(string? filePath)
    {
        if (string.IsNullOrEmpty(filePath))
            return false;

        if (filePath!.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase)
            || filePath.EndsWith(".g.i.cs", StringComparison.OrdinalIgnoreCase)
            || filePath.EndsWith(".generated.cs", StringComparison.OrdinalIgnoreCase)
            || filePath.EndsWith(".designer.cs", StringComparison.OrdinalIgnoreCase)
            || filePath.EndsWith(".i.cs", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var lastSlash = filePath.LastIndexOfAny(PathSeparators);
        var fileNameStart = lastSlash >= 0 ? lastSlash + 1 : 0;
        return filePath.Length - fileNameStart >= "TemporaryGeneratedFile_".Length
            && string.Compare(
                filePath,
                fileNameStart,
                "TemporaryGeneratedFile_",
                0,
                "TemporaryGeneratedFile_".Length,
                StringComparison.OrdinalIgnoreCase) == 0;
    }

    private static bool HasAutoGeneratedHeader(SyntaxTree tree)
    {
        if (!tree.TryGetRoot(out var root))
            return false;

        var trivia = root.GetLeadingTrivia();
        for (var i = 0; i < trivia.Count; i++)
        {
            var item = trivia[i];
            if (!item.IsKind(SyntaxKind.SingleLineCommentTrivia)
                && !item.IsKind(SyntaxKind.MultiLineCommentTrivia))
            {
                continue;
            }

            var text = item.ToString();
            if (text.IndexOf("<auto-generated", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("<autogenerated", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }

        return false;
    }
}
