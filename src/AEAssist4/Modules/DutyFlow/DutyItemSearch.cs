using TinyPinyin;

namespace AEAssist4.DutyFlow;

/// <summary>名称直接检索；首次输入拼音时分帧建立索引，避免一次转写整张装备表。</summary>
internal sealed class DutyItemSearch<T>(Func<T, string> nameOf)
{
    private IReadOnlyList<T>? _catalog;
    private (string Full, string Initials)?[]? _keys;
    private int _indexed;
    private string? _lastQuery;
    private readonly List<T> _results = [];

    public IReadOnlyList<T> Results => _results;

    public bool Update(IReadOnlyList<T> catalog, string query)
    {
        if (!ReferenceEquals(_catalog, catalog))
        {
            _catalog = catalog;
            _keys = null;
            _indexed = 0;
            _lastQuery = null;
        }
        if (_lastQuery == query) return true;
        _results.Clear();
        var text = query.Trim();
        if (text.Length == 0)
        {
            _lastQuery = query;
            return true;
        }

        var latin = text.AsSpan().IndexOfAnyInRange('a', 'z') >= 0 ||
                    text.AsSpan().IndexOfAnyInRange('A', 'Z') >= 0;
        if (latin && _indexed < catalog.Count && !IndexPinyin(catalog))
        {
            _lastQuery = null;
            return false;
        }

        var phonetic = latin ? text.Replace(" ", "").Replace("'", "") : "";
        for (var i = 0; i < catalog.Count; i++)
        {
            var item = catalog[i];
            if (nameOf(item).Contains(text, StringComparison.OrdinalIgnoreCase) ||
                latin && _keys?[i] is { } key &&
                (key.Full.Contains(phonetic, StringComparison.OrdinalIgnoreCase) ||
                 key.Initials.Contains(phonetic, StringComparison.OrdinalIgnoreCase)))
                _results.Add(item);
        }
        _lastQuery = query;
        return true;
    }

    // 每个目录只判断一次哪些名称需要拼音。纯西文目录不分配索引，也不占用转写预算。
    private bool IndexPinyin(IReadOnlyList<T> catalog)
    {
        var remaining = 1024;
        for (; _indexed < catalog.Count; _indexed++)
        {
            var name = nameOf(catalog[_indexed]);
            if (!HasChinese(name)) continue;
            if (remaining == 0) return false;
            remaining--;
            _keys ??= new (string, string)?[catalog.Count];
            _keys[_indexed] = (PinyinHelper.GetPinyin(name, ""), PinyinHelper.GetPinyinInitials(name));
        }
        return true;
    }

    private static bool HasChinese(string name)
    {
        foreach (var ch in name)
            if (!char.IsAscii(ch) && PinyinHelper.IsChinese(ch)) return true;
        return false;
    }
}
