using System.Collections.ObjectModel;
using System.Text.Json;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 时间轴多语言标识规范化、回退解析与 schema v4 本地化映射 JSON 校验工具。
/// 以 <c>zh-CN</c> 与 <c>en</c> 为主语言（同时兼容 <c>ja</c> 标识），纯 BCL 零外部依赖。
/// </summary>
public static class TimelineLocale
{
    /// <summary>简体中文语言标识。</summary>
    public const string ZhCn = "zh-CN";

    /// <summary>英文语言标识。</summary>
    public const string En = "en";

    /// <summary>日文语言标识。</summary>
    public const string Ja = "ja";

    /// <summary>
    /// 将任意语言标签（如 <c>zh-cn</c>、<c>zh-Hans</c>、<c>en-US</c>、<c>ja-JP</c>）规范化为统一语言标识：
    /// <c>zh*</c> → <c>zh-CN</c>，<c>ja*</c> → <c>ja</c>，其余（含空值）→ <c>en</c>。
    /// </summary>
    public static string Normalize(string? lang)
    {
        if (string.IsNullOrWhiteSpace(lang))
            return En;

        var trimmed = lang.Trim();
        if (trimmed.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
            return ZhCn;
        if (trimmed.StartsWith("ja", StringComparison.OrdinalIgnoreCase))
            return Ja;
        return En;
    }

    /// <summary>
    /// 从本地化映射中按指定语言解析展示文本：
    /// 依次查找规范化后的 <paramref name="lang"/>、<c>en</c>、<c>zh-CN</c>，最后回退 <paramref name="fallback"/> 或空串。
    /// </summary>
    public static string Resolve(
        IReadOnlyDictionary<string, string>? map,
        string? fallback,
        string? lang)
    {
        if (map is { Count: > 0 })
        {
            var normalized = Normalize(lang);
            if (TryGetNonBlank(map, normalized, out var exact))
                return exact;
            if (!string.Equals(normalized, En, StringComparison.Ordinal) && TryGetNonBlank(map, En, out var en))
                return en;
            if (!string.Equals(normalized, ZhCn, StringComparison.Ordinal) && TryGetNonBlank(map, ZhCn, out var zh))
                return zh;
        }

        return fallback ?? string.Empty;
    }

    /// <summary>
    /// 从时间轴文档根 JSON 元素按指定语言解析展示标题：
    /// 优先使用顶层 <c>titleI18n</c>，缺失时回退顶层 <c>title</c> 与 <paramref name="fallback"/>。
    /// </summary>
    public static string GetDisplayTitle(JsonElement root, string? lang, string? fallback = null)
    {
        string? title = null;
        if (root.ValueKind == JsonValueKind.Object)
        {
            if (root.TryGetProperty("title", out var titleEl)
                && titleEl.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(titleEl.GetString()))
            {
                title = titleEl.GetString();
            }

            if (root.TryGetProperty("titleI18n", out var mapEl) && mapEl.ValueKind == JsonValueKind.Object)
            {
                Dictionary<string, string>? map = null;
                foreach (var entry in mapEl.EnumerateObject())
                {
                    if (string.IsNullOrWhiteSpace(entry.Name) || entry.Value.ValueKind != JsonValueKind.String)
                        continue;
                    var text = entry.Value.GetString();
                    if (string.IsNullOrWhiteSpace(text))
                        continue;
                    map ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    map[entry.Name.Trim()] = text;
                }

                if (map is not null)
                    return Resolve(map, title ?? fallback, lang);
            }
        }

        return title ?? fallback ?? string.Empty;
    }

    /// <summary>
    /// 读取并校验 JSON 对象中的可选本地化字符串映射（如 <c>titleI18n</c>、<c>nameI18n</c>）；
    /// 字段缺失或为 <c>null</c> 返回 <see langword="null"/>，结构非法或含空白键值时抛 <see cref="FormatException"/>。
    /// </summary>
    public static IReadOnlyDictionary<string, string>? ReadOptionalJsonMap(
        JsonElement element,
        string propertyName,
        string origin)
    {
        if (!element.TryGetProperty(propertyName, out var value) || value.ValueKind == JsonValueKind.Null)
            return null;

        if (value.ValueKind != JsonValueKind.Object)
            throw new FormatException($"{origin}: field '{propertyName}' must be a JSON object or null.");

        Dictionary<string, string>? map = null;
        foreach (var entry in value.EnumerateObject())
        {
            if (string.IsNullOrWhiteSpace(entry.Name))
                throw new FormatException($"{origin}: field '{propertyName}' cannot contain an empty locale key.");

            if (entry.Value.ValueKind != JsonValueKind.String
                || entry.Value.GetString() is not { Length: > 0 } text
                || string.IsNullOrWhiteSpace(text))
            {
                throw new FormatException(
                    $"{origin}: field '{propertyName}.{entry.Name}' must be a non-empty string.");
            }

            map ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var key = entry.Name.Trim();
            if (!map.TryAdd(key, text))
                throw new FormatException($"{origin}: field '{propertyName}' declares duplicate locale key '{entry.Name}'.");
        }

        return map is null ? null : new ReadOnlyDictionary<string, string>(map);
    }

    /// <summary>从双语文本构造只读本地化映射（过滤空白项，全为空时返回 <see langword="null"/>）。</summary>
    public static IReadOnlyDictionary<string, string>? CreateBilingualMap(string? zhCn, string? en)
    {
        Dictionary<string, string>? map = null;
        if (!string.IsNullOrWhiteSpace(zhCn))
        {
            map ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            map[ZhCn] = zhCn;
        }

        if (!string.IsNullOrWhiteSpace(en))
        {
            map ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            map[En] = en;
        }

        return map is null ? null : new ReadOnlyDictionary<string, string>(map);
    }

    /// <summary>归一化并复制外部传入的本地化映射，忽略空白键值；无有效条目时返回 <see langword="null"/>。</summary>
    internal static IReadOnlyDictionary<string, string>? NormalizeOptionalMap(IReadOnlyDictionary<string, string>? source)
    {
        if (source is null || source.Count == 0)
            return null;

        Dictionary<string, string>? copy = null;
        foreach (var (key, value) in source)
        {
            if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(value))
                continue;

            copy ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            copy[key.Trim()] = value.Trim();
        }

        return copy is null ? null : new ReadOnlyDictionary<string, string>(copy);
    }

    private static bool TryGetNonBlank(IReadOnlyDictionary<string, string> map, string normalizedTarget, out string resolved)
    {
        if (map.TryGetValue(normalizedTarget, out var direct) && !string.IsNullOrWhiteSpace(direct))
        {
            resolved = direct;
            return true;
        }

        foreach (var (key, value) in map)
        {
            if (string.IsNullOrWhiteSpace(value))
                continue;

            if (string.Equals(key.Trim(), normalizedTarget, StringComparison.OrdinalIgnoreCase)
                || string.Equals(Normalize(key), normalizedTarget, StringComparison.Ordinal))
            {
                resolved = value;
                return true;
            }
        }

        resolved = string.Empty;
        return false;
    }
}
