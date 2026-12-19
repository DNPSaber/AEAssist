using System.Text.Json;
using AEAssist4.Framework.Log;

namespace AEAssist4.Framework;

// 由构建脚本随 Core 嵌入；展示顺序按数字版本而非字符串排序。
internal sealed record ReleaseNotes(Version Version, ReleaseNote[] Items)
{
    internal static Version? Parse(string? value) =>
        Version.TryParse(value, out var version) && version.Build >= 0 && version.Revision == -1 ? version : null;

    internal static ReleaseNotes[] Load(Version current)
    {
        try
        {
            using var stream = typeof(ReleaseNotes).Assembly.GetManifestResourceStream("AEAssist4.ReleaseNotes.json");
            return stream == null ? [] : Read(stream, current);
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            CoreLogger.Warning($"Could not load release notes: {ex.Message}");
            return [];
        }
    }

    internal static ReleaseNotes[] Read(Stream stream, Version current)
    {
        var entries = JsonSerializer.Deserialize<Dictionary<string, ReleaseNote[]>>(stream, JsonSerializerOptions.Web);
        if (entries == null) return [];
        var history = new List<ReleaseNotes>();
        foreach (var (key, items) in entries)
        {
            if (Parse(key) is { } version && version <= current && items != null)
                history.Add(new(version, items.Where(item => item != null && !string.IsNullOrWhiteSpace(item.Zh)
                    && !string.IsNullOrWhiteSpace(item.En)).ToArray()));
        }
        return history.OrderByDescending(entry => entry.Version).ToArray();
    }

    // 老版本没有已读标记。Loader 确认 Core 启动后会清除 pendingApply，必须在构造主窗口时读取。
    internal static Version? PreviousInstallation(string directory, Version current)
    {
        try
        {
            var path = Path.Combine(directory, "runtime-state.json");
            if (!File.Exists(path)) return null;
            using var stream = File.OpenRead(path);
            var state = JsonSerializer.Deserialize<LoaderState>(stream, JsonSerializerOptions.Web);
            return state?.PendingApply is { HasPreviousSnapshot: true } pending && Parse(state.ReleaseVersion) == current
                ? Parse(pending.PreviousReleaseVersion) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            CoreLogger.Warning($"Could not read previous release: {ex.Message}");
            return null;
        }
    }

    private const int MaxPrefixLength = 24;

    // 尝试拆分标题前缀（如「黑魔法师：...」「COMBAT: ...」），避免 URL、时间或长句中的冒号被误拆。
    internal static bool TrySplitPrefix(string text, out string prefix, out string body)
    {
        prefix = string.Empty;
        body = string.Empty;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var limit = Math.Min(text.Length, MaxPrefixLength + 1);
        var delimiter = -1;
        for (var i = 0; i < limit; i++)
        {
            var ch = text[i];
            if (ch == '\uFF1A' || (ch == ':' && i + 1 < text.Length && char.IsWhiteSpace(text[i + 1]))) // 中文全角冒号或带空白的英文冒号
            {
                delimiter = i;
                break;
            }
        }

        if (delimiter <= 0)
            return false;

        var candidate = text.AsSpan(0, delimiter).Trim();
        if (candidate.Length == 0 || candidate.Length > MaxPrefixLength)
            return false;

        for (var i = 0; i < candidate.Length; i++)
        {
            if (IsDisallowedPrefixChar(candidate[i]))
                return false;
        }

        var rest = text.AsSpan(delimiter + 1).TrimStart();
        if (rest.Length == 0)
            return false;

        prefix = candidate.ToString();
        body = rest.ToString();
        return true;
    }

    // 按分类及标题前缀合并同一版本下的更新条目，保持分类与组的首现顺序。
    internal static ReleaseNoteSection[] GroupByCategoryAndPrefix(ReleaseNote[] items, bool chinese)
    {
        if (items.Length == 0)
            return [];

        var sections = new List<SectionBuilder>();
        var sectionIndexByCategory = new Dictionary<string, int>(StringComparer.Ordinal);
        var nullCategoryIndex = -1;

        for (var i = 0; i < items.Length; i++)
        {
            var item = items[i];
            var text = chinese ? item.Zh : item.En;
            if (string.IsNullOrWhiteSpace(text))
                continue;

            int sectionIndex;
            if (item.Category is null)
            {
                if (nullCategoryIndex < 0)
                {
                    nullCategoryIndex = sections.Count;
                    sections.Add(new SectionBuilder(null));
                }
                sectionIndex = nullCategoryIndex;
            }
            else if (!sectionIndexByCategory.TryGetValue(item.Category, out sectionIndex))
            {
                sectionIndex = sections.Count;
                sectionIndexByCategory[item.Category] = sectionIndex;
                sections.Add(new SectionBuilder(item.Category));
            }

            sections[sectionIndex].Add(text);
        }

        var result = new ReleaseNoteSection[sections.Count];
        for (var i = 0; i < sections.Count; i++)
            result[i] = sections[i].Build();
        return result;
    }

    // 排除句号、逗号、分号、括号、引号与路径分隔符（避免把正文子句误判为标题前缀）。
    private static bool IsDisallowedPrefixChar(char ch) => ch is
        '\u3002' or '\uFF0C' or ',' or '.' or '\uFF1B' or ';'
        or '(' or ')' or '\uFF08' or '\uFF09'
        or '\u300C' or '\u300D' or '"' or '\'' or '/' or '\\';

    private sealed class SectionBuilder(string? category)
    {
        private readonly List<GroupBuilder> _groups = [];
        private readonly Dictionary<string, int> _groupIndexByPrefix = new(StringComparer.OrdinalIgnoreCase);

        public void Add(string text)
        {
            if (TrySplitPrefix(text, out var prefix, out var body))
            {
                if (_groupIndexByPrefix.TryGetValue(prefix, out var existingIndex))
                {
                    _groups[existingIndex].Entries.Add(body);
                    return;
                }

                _groupIndexByPrefix[prefix] = _groups.Count;
                _groups.Add(new GroupBuilder(prefix, body, text));
                return;
            }

            _groups.Add(new GroupBuilder(null, text, text));
        }

        public ReleaseNoteSection Build()
        {
            var groups = new ReleaseNoteGroup[_groups.Count];
            for (var i = 0; i < _groups.Count; i++)
            {
                var builder = _groups[i];
                groups[i] = new ReleaseNoteGroup(builder.Prefix, builder.Entries.ToArray(), builder.SingleFullText);
            }
            return new ReleaseNoteSection(category, groups);
        }
    }

    private sealed class GroupBuilder(string? prefix, string firstEntry, string singleFullText)
    {
        public string? Prefix { get; } = prefix;
        public List<string> Entries { get; } = [firstEntry];
        public string SingleFullText { get; } = singleFullText;
    }

    private sealed record LoaderState(string? ReleaseVersion, PreviousSnapshot? PendingApply);
    private sealed record PreviousSnapshot(bool HasPreviousSnapshot, string? PreviousReleaseVersion);
}

// 同一分类下按标题前缀合并后的条目组；单条或无前缀组保留完整原文。
internal sealed record ReleaseNoteGroup(string? Prefix, string[] Entries, string? SingleFullText);

// 同一分类及其下的条目组集合。
internal sealed record ReleaseNoteSection(string? Category, ReleaseNoteGroup[] Groups);

// 单条发布说明；生成器缺少翻译时保留原文。
internal sealed record ReleaseNote(string Zh, string En, string? Category = null);
