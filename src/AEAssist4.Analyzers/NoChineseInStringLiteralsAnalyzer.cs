using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace AEAssist4.Analyzers;

/// <summary>
/// 禁止字符串字面量（含 UTF-8 字面量与插值字符串）中出现中文。所有中文 UI 文案必须经 i18n
/// （App.Loc("key")）取自 Config/loc/*.json。
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NoChineseInStringLiteralsAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "AEAS0001";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        title: "字符串字面量不得包含中文",
        messageFormat: "字符串字面量不得包含中文；请改用 App.Loc(\"key\") 经 i18n 取文案（Config/loc/*.json）",
        category: "Globalization",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "所有中文文案必须经国际化取（App.Loc），禁止硬编码在 C# 字符串字面量中。");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics
        => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(
            AnalyzeStringLiteral,
            SyntaxKind.StringLiteralExpression,
            SyntaxKind.Utf8StringLiteralExpression);
        context.RegisterSyntaxNodeAction(AnalyzeInterpolatedString, SyntaxKind.InterpolatedStringExpression);
    }

    private static void AnalyzeStringLiteral(SyntaxNodeAnalysisContext context)
    {
        var token = ((LiteralExpressionSyntax)context.Node).Token;
        ReportIfChinese(token.ValueText, context.Node.GetLocation(), context);
    }

    private static void AnalyzeInterpolatedString(SyntaxNodeAnalysisContext context)
    {
        // 插值字符串 $"...文本{x}..."：仅检查文本段，不下降进入 {x} 表达式子树（嵌套字面量会独立触发）。
        var interpolated = (InterpolatedStringExpressionSyntax)context.Node;
        foreach (var content in interpolated.Contents)
        {
            if (content is InterpolatedStringTextSyntax text)
                ReportIfChinese(text.TextToken.ValueText, text.TextToken.GetLocation(), context);
        }
    }

    private static void ReportIfChinese(string text, Location location, SyntaxNodeAnalysisContext context)
    {
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (char.IsHighSurrogate(ch) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                var codePoint = char.ConvertToUtf32(ch, text[i + 1]);
                i++;
                if (IsChineseSupplementary(codePoint))
                {
                    context.ReportDiagnostic(Diagnostic.Create(Rule, location));
                    return;
                }

                continue;
            }

            if (IsChinese(ch))
            {
                context.ReportDiagnostic(Diagnostic.Create(Rule, location));
                return;
            }
        }
    }

    private static bool IsChinese(char c) =>
        c is >= '\u4E00' and <= '\u9FFF'    // CJK Unified Ideographs（主体汉字）
        or >= '\u3400' and <= '\u4DBF'      // CJK Extension A
        or >= '\uF900' and <= '\uFAFF'      // CJK Compatibility Ideographs
        or >= '\u3000' and <= '\u303F'      // CJK 符号与标点（，。、等）
        or >= '\uFF00' and <= '\uFF60'      // 全角 ASCII 与全角标点（！？，等，排除半角片假名 U+FF61–FF9F）
        or >= '\uFFE0' and <= '\uFFEF';     // 全角货币与符号

    private static bool IsChineseSupplementary(int codePoint) =>
        codePoint is >= 0x20000 and <= 0x323AF; // CJK Extension B–I（代理对汉字）
}
