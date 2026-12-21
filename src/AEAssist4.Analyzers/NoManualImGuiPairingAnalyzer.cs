using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace AEAssist4.Analyzers;

/// <summary>
/// AEAS0009：Core 与 ACR 内禁止手写成对 ImGui / ImGuiP / ImDrawListPtr / ImPlot 调用
/// （Begin/End、Push/Pop、TreeNode、Indent/Unindent、Columns、DrawList 裁剪与纹理栈等），
/// 须改用 <c>ImRaii</c> 或 <c>AEAssist4.ImGuiEx</c>（如 <c>ClipRectScope</c>）。<c>AEAssist4.ImGuiEx.*</c> 命名空间豁免。
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NoManualImGuiPairingAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "AEAS0009";

    private const string ImGuiType = "Dalamud.Bindings.ImGui.ImGui";
    private const string ImGuiPType = "Dalamud.Bindings.ImGui.ImGuiP";
    private const string ImDrawListPtrType = "Dalamud.Bindings.ImGui.ImDrawListPtr";
    private const string ImPlotType = "Dalamud.Bindings.ImPlot.ImPlot";

    private static readonly ImmutableHashSet<string> ImGuiPairedCalls = ImmutableHashSet.Create(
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

    private static readonly ImmutableHashSet<string> ImGuiPPairedCalls = ImGuiPairedCalls.Union(new[]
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

    private static readonly ImmutableHashSet<string> ImDrawListPairedCalls = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "PushClipRect",
        "PushClipRectFullScreen",
        "PopClipRect",
        "PushTextureID",
        "PopTextureID",
        "ChannelsSplit",
        "ChannelsMerge");

    private static readonly ImmutableHashSet<string> ImPlotPairedCalls = ImmutableHashSet.Create(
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

    private static readonly ImmutableHashSet<string> AllCandidateNames = ImGuiPPairedCalls
        .Union(ImDrawListPairedCalls)
        .Union(ImPlotPairedCalls);

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        title: "禁手写成对的 ImGui 调用",
        messageFormat: "不得手写 {0}()：成对的 Begin/End、Push/Pop 一律走 ImRaii 或 AEAssist4.ImGuiEx 的封装（漏一次配对就是界面错位，且没有任何异常与日志）",
        category: "Architecture",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics
        => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(OnCompilationStart);
    }

    private static void OnCompilationStart(CompilationStartAnalysisContext context)
    {
        var symbols = new WellKnownSymbols(context.Compilation);
        if (!symbols.HasAnyTarget)
            return;

        context.RegisterSyntaxNodeAction(
            ctx => Analyze(ctx, symbols),
            SyntaxKind.InvocationExpression);
    }

    private static void Analyze(SyntaxNodeAnalysisContext context, WellKnownSymbols symbols)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;

        var name = invocation.Expression switch
        {
            MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
            MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
            SimpleNameSyntax simple => simple.Identifier.ValueText,
            _ => null,
        };
        if (name is null || !AllCandidateNames.Contains(name))
            return;

        if (context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol is not IMethodSymbol methodSymbol)
            return;

        var owner = methodSymbol.ContainingType;
        if (owner is null || !symbols.IsForbiddenPairedCall(owner, methodSymbol.Name))
            return;

        if (IsExemptNamespace(context.ContainingSymbol))
            return;

        context.ReportDiagnostic(Diagnostic.Create(Rule, invocation.GetLocation(), $"{owner.Name}.{methodSymbol.Name}"));
    }

    private static bool IsExemptNamespace(ISymbol? symbol)
        => AnalyzerHelpers.IsInImGuiExNamespace(symbol);

    private sealed class WellKnownSymbols
    {
        private readonly INamedTypeSymbol? _imGui;
        private readonly INamedTypeSymbol? _imGuiP;
        private readonly INamedTypeSymbol? _imDrawListPtr;
        private readonly INamedTypeSymbol? _imPlot;

        public WellKnownSymbols(Compilation compilation)
        {
            _imGui = compilation.GetTypeByMetadataName(ImGuiType);
            _imGuiP = compilation.GetTypeByMetadataName(ImGuiPType);
            _imDrawListPtr = compilation.GetTypeByMetadataName(ImDrawListPtrType);
            _imPlot = compilation.GetTypeByMetadataName(ImPlotType);
        }

        public bool HasAnyTarget =>
            _imGui is not null || _imGuiP is not null || _imDrawListPtr is not null || _imPlot is not null;

        public bool IsForbiddenPairedCall(INamedTypeSymbol owner, string methodName)
        {
            var cmp = SymbolEqualityComparer.Default;
            if (cmp.Equals(owner, _imGui))
                return ImGuiPairedCalls.Contains(methodName);
            if (cmp.Equals(owner, _imGuiP))
                return ImGuiPPairedCalls.Contains(methodName);
            if (cmp.Equals(owner, _imDrawListPtr))
                return ImDrawListPairedCalls.Contains(methodName);
            if (cmp.Equals(owner, _imPlot))
                return ImPlotPairedCalls.Contains(methodName);
            return false;
        }
    }
}
