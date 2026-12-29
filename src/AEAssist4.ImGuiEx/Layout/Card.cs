using System.Numerics;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.ImGuiEx.Layout;

/// <summary>
/// 卡片式容器（圆角背景 + 边框 + 可选标题），内容绘制在受约束的独立子窗口中。
/// 子窗口 ID 与高度缓存均按 <see cref="Id"/>（缺省取 <see cref="Label"/>）索引，调用方可每帧新建实例。
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("AEAssist4", "AEAS0011", Justification = "UI-thread-only bounded card ID prefix cache.")]
public class Card
{
    /// <summary>卡片强调色（标题竖条、边框高亮）。</summary>
    public Vector4 AccentColor { get; set; } = UiColors.IslandBorder;

    /// <summary>卡片背景色。</summary>
    public Vector4 BackgroundColor { get; set; } = UiColors.SurfaceCard();

    /// <summary>卡片标题（空字符串表示无标题）。</summary>
    public string Label { get; set; } = "";

    /// <summary>
    /// 卡片标识，决定内容区子窗口的 ImGui ID 与高度缓存的键。
    /// 空字符串时取 <see cref="Label"/>；两者都空时 <see cref="Draw"/> 会抛。
    /// 同一个窗口里两张标题相同的卡片必须显式给不同的 Id，否则它们共用一个子窗口 ID。
    /// </summary>
    public string Id { get; set; } = "";

    /// <summary>卡片内容绘制回调。</summary>
    public Action ContentsAction { get; set; } = () => { };

    /// <summary>内容区最大高度；超过时在内容区内部滚动。0 表示不限制。</summary>
    public float BodyMaxHeight { get; set; }

    /// <summary>内容区最小高度；不足时卡片仍按此高度撑开。0 表示不限制。</summary>
    public float BodyMinHeight { get; set; }

    /// <summary>卡片左右内边距。</summary>
    public static float PadX => 14f * ImGuiHelpers.GlobalScale;

    /// <summary>卡片上下内边距。</summary>
    public static float PadY => 12f * ImGuiHelpers.GlobalScale;

    /// <summary>相邻两张卡片之间的间距（卡片画完后自动留出）。</summary>
    public static float Gap => 12f * ImGuiHelpers.GlobalScale;

    private const float EnterSlide = 8f;

    private const string IdPrefix = "###AECard/";
    private const int MaxCachedIds = 256;
    private static readonly Dictionary<string, string> PrefixedIds = new(StringComparer.Ordinal);
    private string? _lastRawId;
    private string? _lastRawLabel;
    private string? _cachedCardId;

    /// <summary>由 id / label 派生内容区子窗口的稳定 ImGui 标识；两者均为空时抛异常。</summary>
    public static string MakeId(string? id, string? label)
    {
        var key = !string.IsNullOrEmpty(id) ? id : label;

        // 在压栈前校验标识，避免无名卡片每帧撞 ID 或丢滚动位置。
        if (string.IsNullOrEmpty(key))
            throw new InvalidOperationException("Card needs a stable id: set Card.Id (or Card.Label) to a non-empty value.");

        if (key.StartsWith(IdPrefix, StringComparison.Ordinal))
            return key;
        if (PrefixedIds.TryGetValue(key, out var cached))
            return cached;
        var created = IdPrefix + key;
        if (PrefixedIds.Count >= MaxCachedIds)
            PrefixedIds.Clear();
        PrefixedIds[key] = created;
        return created;
    }

    /// <summary>绘制卡片。</summary>
    /// <exception cref="InvalidOperationException"><see cref="Id"/> 与 <see cref="Label"/> 都为空。</exception>
    public void Draw()
    {
        if (_cachedCardId is null
            || !string.Equals(_lastRawId, Id, StringComparison.Ordinal)
            || !string.Equals(_lastRawLabel, Label, StringComparison.Ordinal))
        {
            _cachedCardId = MakeId(Id, Label);
            _lastRawId = Id;
            _lastRawLabel = Label;
        }
        var cardId = _cachedCardId;

        // 入场：卡片刚出现（换页、开窗）时淡入并从下方 8 像素滑到位；位移只影响这张卡片自己，不挤后面的内容。
        var enter = UiAnim.EaseOutCubic(UiAnim.Enter(ImGui.GetID(cardId)));
        var slide = MathF.Floor((1f - enter) * EnterSlide * ImGuiHelpers.GlobalScale);
        var pushedFade = enter < 1f;
        if (pushedFade)
            ImGui.PushStyleVar(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * MathF.Max(0.02f, enter));
        try
        {

        var start = ImGui.GetCursorScreenPos() + new Vector2(0f, slide);
        var width = ImGui.GetContentRegionAvail().X;
        var drawList = ImGui.GetWindowDrawList();
        var rounding = UiColors.RadiusMd * ImGuiHelpers.GlobalScale;
        var padX = PadX;
        var padY = PadY;

        var hasLabel = !string.IsNullOrEmpty(Label);
        var titleSize = hasLabel ? ImGui.CalcTextSize(Label) : Vector2.Zero;

        var bodyTop = start.Y + padY;
        float dividerY = 0;
        if (hasLabel)
        {
            dividerY = bodyTop + titleSize.Y + 7f * ImGuiHelpers.GlobalScale;
            bodyTop = dividerY + 8f * ImGuiHelpers.GlobalScale;
        }

        // 计算内容区高度：上一帧量到的高度（按窗口 ID + 卡片 ID 缓存）优先于"一行"
        var windowId = UiWindow.CurrentWindowId();
        var bodyHeight = MathF.Max(CardHeightCache.TryGet(windowId, cardId, out var cached) ? cached : 0f, ImGui.GetTextLineHeight());
        if (BodyMinHeight > 0 && bodyHeight < BodyMinHeight)
            bodyHeight = BodyMinHeight;
        var scrolling = BodyMaxHeight > 0 && bodyHeight > BodyMaxHeight;
        if (scrolling)
            bodyHeight = BodyMaxHeight;

        var childFlags = scrolling
            ? ImGuiWindowFlags.NoBackground | UiScroll.Flags
            : ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoBackground;

        var childWidth = MathF.Max(1f, width - padX * 2);

        // 使用 ImRaii 保证栈安全；子窗口在这个块结束时关闭，之后才能在父窗口里摆光标。
        ImGui.SetCursorScreenPos(new Vector2(start.X + padX, bodyTop));
        using (ImRaii.PushColor(ImGuiCol.ChildBg, Vector4.Zero))
        using (ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, Vector2.Zero))
        using (var child = ImRaii.Child(cardId, new Vector2(childWidth, bodyHeight), false, childFlags))
        {
            if (child)
            {
                using var scroll = scrolling ? UiScroll.Begin() : default;
                // 内容高度取整组内容的外框：一行里前面的控件比最后一个高时（勾选框后面跟键帽），
                // 只量最后一个控件会少算，卡片就把内容裁掉一截。
                using (ImRaii.Group())
                    ContentsAction();
                CardHeightCache.Remember(windowId, cardId, MathF.Max(ImGui.GetItemRectSize().Y, ImGui.GetTextLineHeight()));
            }
        }

        // 在父窗口 DrawList 上绘制卡片框架
        var cardEnd = new Vector2(start.X + width, bodyTop + bodyHeight + padY);

        // 毛玻璃生效时卡片底色也半透明，窗口底下的模糊画面和鼠标光能透上来。
        drawList.AddRectFilled(start, cardEnd, ImGui.GetColorU32(BackgroundColor with { W = AEAssist4.ImGuiEx.Effects.UiGlass.SurfaceAlpha(BackgroundColor.W, AEAssist4.ImGuiEx.Effects.UiGlass.CardSurfaceAlpha) }), rounding);

        // 浮岛卡片靠底色和圆角分块，描边只是一条和窗口描边同色的细线。
        drawList.AddRect(start, cardEnd, ImGui.GetColorU32(AccentColor), rounding);

        if (hasLabel)
        {
            // 卡片标题：弱化色，和正文拉开层级；窄卡片下裁切避免溢出边框。
            using (new ClipRectScope(drawList, new Vector2(start.X + padX, start.Y), new Vector2(MathF.Max(start.X + padX + 1f, cardEnd.X - padX), dividerY)))
            {
                UiFont.Text(drawList, new Vector2(start.X + padX, start.Y + padY), ImGui.GetColorU32(UiColors.TextMuted()), Label);
            }
            drawList.AddLine(
                new Vector2(start.X + padX, dividerY),
                new Vector2(cardEnd.X - padX, dividerY),
                ImGui.GetColorU32(UiColors.IslandBorder));
        }

        // 卡片画完后把光标放到卡片底边之下，并留出卡片间距：下一张卡片、窗口的内容高度都以此为准，
        // 最后一张卡片的下边框才不会被窗口底边裁掉。
        ImGui.SetCursorScreenPos(new Vector2(start.X, cardEnd.Y - slide));
        ImGui.Dummy(new Vector2(width, MathF.Max(0f, Gap - ImGui.GetStyle().ItemSpacing.Y)));

        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordCustom(UiWidgetRole.Card, $"{Label}{cardId}", start, cardEnd, valueText: Label);
        }
        finally
        {
            if (pushedFade)
                ImGui.PopStyleVar();
        }
    }
}
