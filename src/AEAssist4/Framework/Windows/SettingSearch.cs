using System.Numerics;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.Framework.Windows;

// 页面绘制时按稳定标识定位，等待卡片高度和展开动画稳定后交还滚动控制。
[System.Diagnostics.CodeAnalysis.SuppressMessage("AEAssist4", "AEAS0011", Justification = "Only accessed on the ImGui thread.")]
internal static class SettingSearch
{
    private const double HighlightSeconds = 1.5;
    private static double _seekUntil;
    private static double _highlightUntil;
    private static int _markedFrame;
    public static string? Target { get; private set; }
    public static string? CategoryKey { get; private set; }
    public static bool Seeking => Target is not null && ImGui.GetTime() < _seekUntil;

    internal static void Start(SettingSearchEntry entry)
    {
        Target = entry.Target;
        CategoryKey = entry.CategoryKey;
        _seekUntil = ImGui.GetTime() + 1;
        _highlightUntil = 0;
        _markedFrame = -1;
    }

    internal static void Clear()
    {
        Target = null;
        CategoryKey = null;
    }

    internal static void BeginFrame()
    {
        if (Target is null)
            return;

        if (ImGui.GetIO().MouseWheel != 0 || ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            _seekUntil = _highlightUntil = 0;
    }

    internal static void FinishContent(bool hub = false)
    {
        if (Seeking && _markedFrame != ImGui.GetFrameCount() && Target != "hud_edit.snap_grid"
            && Target!.StartsWith("hub:", StringComparison.Ordinal) == hub)
            UiScroll.MeasureClippedChildren();
    }

    public static bool IsTarget(string key) => key == Target;

    public static string Label(string key)
    {
        Mark(key);
        return App.Loc(key);
    }

    public static void Mark(string key)
    {
        if (IsTarget(key))
            Mark(key, ImGui.GetCursorScreenPos(), ImGui.GetFrameHeight());
    }

    public static void MarkLastItem(string key)
    {
        if (IsTarget(key))
            Mark(key, ImGui.GetItemRectMin(), ImGui.GetItemRectSize().Y, ImGui.GetItemRectSize().X);
    }

    public static void Mark(string key, Vector2 pos, float height, float? width = null)
    {
        if (!IsTarget(key) || _markedFrame == ImGui.GetFrameCount())
            return;

        _markedFrame = ImGui.GetFrameCount();
        var now = ImGui.GetTime();
        if (Seeking)
        {
            UiScroll.Reveal(pos.Y + height * 0.5f);
            if (_highlightUntil == 0 && ImGui.IsRectVisible(pos, pos + new Vector2(1f, height)))
            {
                _seekUntil = now + 0.22;
                _highlightUntil = now + HighlightSeconds;
            }
        }

        if (now >= _highlightUntil)
            return;

        var scale = ImGuiHelpers.GlobalScale;
        var accent = UiColors.Accent() with { W = 0.24f * (float)((_highlightUntil - now) / HighlightSeconds) };
        ImGui.GetWindowDrawList().AddRectFilled(pos, pos + new Vector2(width ?? ImGui.GetContentRegionAvail().X, height),
            ImGui.GetColorU32(accent), 4f * scale);
    }
}
