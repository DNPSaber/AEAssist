using Microsoft.CodeAnalysis;

namespace AEAssist4.Analyzers;

/// <summary>
/// 类型符号的轻量值标识（完全限定名与嵌套可见显示名），供源生成器增量缓存与代码生成复用。
/// </summary>
internal readonly record struct TypeName(string Fqn, string Name)
{
    private static readonly SymbolDisplayFormat FqnFormat = SymbolDisplayFormat.FullyQualifiedFormat;

    private static readonly SymbolDisplayFormat NestedDisplayFormat = new(
        globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Omitted,
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypes,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes);

    public static TypeName From(INamedTypeSymbol symbol) => new(
        symbol.ToDisplayString(FqnFormat),
        DisplayNameOf(symbol));

    // 不带 `global::` 的可用名：非嵌套为简单名，嵌套类型为 `Outer.Inner`。
    private static string DisplayNameOf(INamedTypeSymbol symbol) =>
        symbol.ToDisplayString(NestedDisplayFormat);
}
