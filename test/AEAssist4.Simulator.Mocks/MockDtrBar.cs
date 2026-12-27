using System.Numerics;
using Dalamud.Game.Gui.Dtr;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Plugin.Services;

namespace AEAssist4.Simulator.Mocks;

// 离线保留 DTR 条目和点击回调，供模拟器和宿主测试观察。
internal sealed class MockDtrBar : IDtrBar
{
    private readonly List<Entry> _entries = [];
    public IReadOnlyList<IReadOnlyDtrBarEntry> Entries => _entries;

    public IDtrBarEntry Get(string title, SeString? text = null)
    {
        var existing = _entries.Find(entry => entry.Title == title);
        if (existing is not null)
        {
            if (text is not null)
                existing.Text = text;
            return existing;
        }
        var entry = new Entry(this, title) { Text = text };
        _entries.Add(entry);
        return entry;
    }

    public void Remove(string title) => _entries.RemoveAll(entry => entry.Title == title);

    private sealed class Entry(MockDtrBar owner, string title) : IDtrBarEntry
    {
        public string Title => title;
        public bool HasClickAction => OnClick is not null;
        public SeString? Text { get; set; }
        public SeString? Tooltip { get; set; }
        public bool Shown { get; set; } = true;
        public ushort MinimumWidth { get; set; }
        public bool UserHidden { get; set; }
        public Action<DtrInteractionEvent>? OnClick { get; set; }
        public (Vector2, Vector2) ScreenBounds => default;
        public void Remove() => owner.Remove(title);
        public void Dispose() => Remove();
    }
}
