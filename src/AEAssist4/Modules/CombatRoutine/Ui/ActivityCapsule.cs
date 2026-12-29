using System.Globalization;
using System.Numerics;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.CombatRoutine;

// 状态胶囊下方动态弹出的实时决策提示胶囊（方案 A · 灵动单胶囊）：
// 仅在宿主或 ACR 产生内部控制/关键决策时弹出，静默超时后平滑上收；完全不显示任何推理耗时（ms）。
internal sealed class ActivityCapsule
{
    internal const string WindowId = "###aeassist-activity-capsule";

    private const float RowHeight = 24f;
    private const float PaddingX = 10f;
    private const float PaddingY = 5f;
    private const float Radius = 17f;
    private const float Gap = 8f;
    private const float AnchorGap = 10f;
    private const float ViewportMargin = 8f;
    private const float SlideDistance = 12f;
    private const float BadgePadX = 6f;
    private const float BadgePadY = 2f;
    private const float BadgeGap = 4f;
    private const float IconSize = 12f;
    private const float PulseSize = 18f;
    private const float ArrowWidth = 10f;
    private const float ShimmerSeconds = 0.85f;
    private const float FilamentFlashSeconds = 0.55f;
    private const float OrbitPeriodSeconds = 2.2f;
    private const float HairlineHeight = 2f;
    private const int MaxCountdownTenths = 300;
    private const int MaxExtraCount = 7;

    private static readonly string[] CountdownTexts = CreateCountdownTexts();
    private static readonly string[] ExtraCountTexts = CreateExtraCountTexts();

    private readonly ICombatRoutineService _combatRoutine;
    private readonly ILocalization? _localization;

    private bool _hasCachedEntry;
    private CombatActivityEntry _cachedEntry;
    private int _cachedActiveCount;
    private long _lastSequence;
    private double _lastEventTimeSeconds = -10.0;
    private bool _hasShownColor;
    private Vector4 _shownColor;
    private float _lastKnownWidth = 260f;
    private float _lastKnownHeight = 34f;

    // 按 (Sequence, Kind, Detail, 语言) 缓存显示字符串，确保 Draw 稳态零堆分配。
    private long _textSequence = -1;
    private CombatActivityKind _textKind;
    private string? _textDetail;
    private string? _textLang;
    private string _cachedBadgeText = string.Empty;
    private string _cachedReasonText = string.Empty;
    private string _cachedActionText = string.Empty;

    public ActivityCapsule(ICombatRoutineService combatRoutine, ILocalization? localization = null)
    {
        _combatRoutine = combatRoutine;
        _localization = localization ?? App.GetService<ILocalization>();
    }

    private string? CurrentUiLanguage => _localization?.CurrentLanguage;

    /// <summary>清空展示缓存并重置动效进度（状态胶囊隐藏时调用）。</summary>
    public void Reset()
    {
        _hasCachedEntry = false;
        _cachedEntry = default;
        _cachedActiveCount = 0;
        _lastSequence = 0;
        _textSequence = -1;
        _hasShownColor = false;
    }

    // 纯函数：计算提示胶囊左上角坐标——默认水平居中于状态胶囊正下方，放不下而上方更宽敞时翻到上方。
    internal static Vector2 ComputePosition(
        Vector2 anchorMin,
        Vector2 anchorMax,
        float capsuleWidth,
        float capsuleHeight,
        Vector2 viewportPos,
        Vector2 viewportSize,
        float gap,
        float margin,
        out bool placedAbove)
    {
        var centerX = (anchorMin.X + anchorMax.X) * 0.5f;
        var maxX = viewportPos.X + MathF.Max(margin, viewportSize.X - margin - capsuleWidth);
        var minX = viewportPos.X + margin;
        var x = Math.Clamp(centerX - capsuleWidth * 0.5f, minX, maxX);

        var belowY = anchorMax.Y + gap;
        var spaceBelow = viewportPos.Y + viewportSize.Y - margin - anchorMax.Y - gap;
        var spaceAbove = anchorMin.Y - gap - (viewportPos.Y + margin);
        placedAbove = spaceBelow < capsuleHeight && spaceAbove > spaceBelow;

        var y = placedAbove
            ? anchorMin.Y - gap - capsuleHeight
            : belowY;
        var maxY = viewportPos.Y + MathF.Max(margin, viewportSize.Y - margin - capsuleHeight);
        var minY = viewportPos.Y + margin;
        y = Math.Clamp(y, minY, maxY);

        return new Vector2(MathF.Floor(x), MathF.Floor(y));
    }

    // 纯函数：将目标倒计时时间戳格式化为预分配字符串（0.0s..30.0s）；无倒计时或已过期返回 null。
    internal static string? FormatCountdown(long? countdownUntilMs, long nowMs)
    {
        if (countdownUntilMs is not { } untilMs)
            return null;
        var remainingMs = untilMs - nowMs;
        if (remainingMs <= 0)
            return null;
        var tenths = (int)Math.Clamp((remainingMs + 50L) / 100L, 1L, MaxCountdownTenths);
        return CountdownTexts[tenths];
    }

    // 纯函数：并发条数超过 1 时返回 "+1".."+7"，否则返回 null。
    internal static string? FormatExtraCount(int activeCount)
    {
        if (activeCount <= 1)
            return null;
        var extra = Math.Clamp(activeCount - 1, 1, MaxExtraCount);
        return ExtraCountTexts[extra];
    }

    public void Draw(OverlayLayout layout, Vector2 anchorMin, Vector2 anchorMax, Vector4 accent, bool suppressedByFlyout)
    {
        var allowed = layout.CapsuleVisible && layout.CapsuleActivityVisible && !suppressedByFlyout;
        var snapshot = allowed ? _combatRoutine.ReadActivitySnapshot() : default;
        var time = ImGui.GetTime();

        if (snapshot.HasActive)
        {
            if (snapshot.Primary.Sequence != _lastSequence)
            {
                _lastSequence = snapshot.Primary.Sequence;
                _lastEventTimeSeconds = time;
            }
            _cachedEntry = snapshot.Primary;
            _cachedActiveCount = snapshot.ActiveCount;
            _hasCachedEntry = true;
        }

        var openTarget = allowed && snapshot.HasActive;
        var progress = UiAnim.Toggle(0xAE00AC71u, openTarget, openTarget ? UiAnim.EnterSeconds : UiAnim.StateSeconds);
        if (progress <= 0.005f || !_hasCachedEntry)
        {
            if (!openTarget)
                _hasCachedEntry = false;
            return;
        }

        var uiScale = ImGuiHelpers.GlobalScale;
        var capsuleScale = StatusCapsule.NormalizeScale(layout.CapsuleScale);
        var scale = uiScale * capsuleScale;
        var backgroundAlpha = StatusCapsule.NormalizeBackgroundAlpha(layout.CapsuleBackgroundAlpha);
        var fontSize = MathF.Abs(capsuleScale - 1f) >= 0.001f ? ImGui.GetFontSize() * capsuleScale : 0f;
        var entry = _cachedEntry;
        var targetColor = ColorFor(entry, accent);
        var colorLerp = Math.Clamp(ImGui.GetIO().DeltaTime / UiAnim.StateSeconds, 0f, 1f);
        _shownColor = _hasShownColor
            ? Vector4.Lerp(_shownColor, targetColor, colorLerp)
            : targetColor;
        _hasShownColor = true;
        var sourceColor = _shownColor;

        EnsureCachedTexts(entry);

        var viewport = ImGui.GetMainViewport();
        var basePos = ComputePosition(
            anchorMin,
            anchorMax,
            _lastKnownWidth,
            _lastKnownHeight,
            viewport.Pos,
            viewport.Size,
            AnchorGap * scale,
            ViewportMargin * uiScale,
            out var placedAbove);

        var eased = openTarget
            ? UiAnim.EaseOutBack(progress, 1.15f)
            : UiAnim.EaseOutCubic(progress);
        var slideOffset = (1f - eased) * SlideDistance * scale * (placedAbove ? 1f : -1f);
        ImGui.SetNextWindowPos(new Vector2(basePos.X, MathF.Floor(basePos.Y + slideOffset)), ImGuiCond.Always);

        var alpha = Math.Clamp(UiAnim.EaseOutCubic(progress), 0.02f, 1f);
        using var fade = UiLayout.WithAlpha(alpha);
        var borderColor = UiColors.Mix(UiColors.IslandBorder, sourceColor, 0.45f) with { W = 0.72f * backgroundAlpha };
        // IslandPanel 内部会再乘一次 GlobalScale，因此这里只传乘 capsuleScale 后的逻辑像素。
        var style = new IslandPanelStyle(
            backgroundAlpha,
            Radius * capsuleScale,
            PaddingX * capsuleScale,
            PaddingY * capsuleScale,
            Border: backgroundAlpha > 0f ? borderColor : null,
            Shadow: backgroundAlpha > 0f);
        using var windowStyle = IslandPanel.PushWindowStyle(style);
        using var spacing = UiLayout.WithItemSpacing(new Vector2(Gap * scale, 0f));
        using var window = UiWindow.Begin(
            WindowId,
            IslandPanel.WindowFlags
            | ImGuiWindowFlags.NoInputs
            | ImGuiWindowFlags.NoNav
            | ImGuiWindowFlags.NoMove
            | ImGuiWindowFlags.NoFocusOnAppearing
            | ImGuiWindowFlags.NoSavedSettings);
        if (!window.Visible)
            return;

        var drawList = ImGui.GetWindowDrawList();
        var row = RowHeight * scale;
        var countdownText = snapshot.HasActive
            ? FormatCountdown(entry.CountdownUntilMs, snapshot.NowMs)
            : null;
        var extraText = FormatExtraCount(_cachedActiveCount);

        using (IslandPanel.Begin(style))
        {
            // 1. 左侧 AI 思考动态脉冲（微轨道旋转弧 + 三段谐波竖条）
            UiLayout.Placeholder(new Vector2(PulseSize * scale, row));
            var pulseCenter = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f;
            DrawAiPulse(drawList, pulseCenter, sourceColor, time, scale);

            // 2. 来源微标（图标形状 + 文字标签双通道区分宿主与 ACR）
            ImGui.SameLine();
            DrawSourceBadge(drawList, entry.Source, _cachedBadgeText, sourceColor, row, scale, fontSize);

            // 3. 简短依据 → 执行动作
            if (_cachedReasonText.Length > 0)
            {
                ImGui.SameLine();
                RowText(drawList, _cachedReasonText, UiColors.IslandGrip, row, fontSize);

                ImGui.SameLine(0f, 5f * scale);
                UiLayout.Placeholder(new Vector2(ArrowWidth * scale, row));
                DrawRightArrow(drawList, (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f, sourceColor, scale);
                ImGui.SameLine(0f, 5f * scale);
            }
            else
            {
                ImGui.SameLine();
            }

            RowText(drawList, _cachedActionText, UiColors.IslandText, row, fontSize);

            // 4. 并发条数角标（>1 时显示 +N）
            if (extraText is not null)
            {
                ImGui.SameLine();
                DrawExtraBadge(drawList, extraText, row, scale, fontSize);
            }

            // 5. 仅在有真实倒计时时显示剩余秒数（绝不显示任何 ms 耗时）
            if (countdownText is not null)
            {
                ImGui.SameLine();
                RowText(drawList, countdownText, sourceColor, row, fontSize);
            }
        }

        var backingMin = IslandPanel.LastBackingMin;
        var backingMax = IslandPanel.LastBackingMax;
        _lastKnownWidth = MathF.Max(1f, backingMax.X - backingMin.X);
        _lastKnownHeight = MathF.Max(1f, backingMax.Y - backingMin.Y);

        // 顶部边缘单次扫光（仅新事件触发后播放 0.85s）
        var eventAge = (float)(time - _lastEventTimeSeconds);
        if (eventAge >= 0f && eventAge < ShimmerSeconds)
            DrawTopShimmer(drawList, backingMin, backingMax, sourceColor, eventAge / ShimmerSeconds, scale);

        // 底部贴边 TTL 衰减进度条
        DrawBottomProgressBar(drawList, backingMin, backingMax, sourceColor, entry, snapshot, time, scale);

        // 状态胶囊与提示胶囊之间的能量连接细丝与脉冲点
        using (ClipRectScope.FullScreen(drawList))
        {
            DrawEnergyFilament(drawList, anchorMin, anchorMax, backingMin, backingMax, sourceColor, placedAbove, alpha, eventAge, scale);
        }
    }

    private static Vector4 ColorFor(in CombatActivityEntry entry, Vector4 accent)
    {
        if (entry.Source == CombatActivitySource.Host)
            return entry.Tone == CombatActivityTone.Warning ? UiColors.IslandPaused : UiColors.Info;
        return entry.Tone == CombatActivityTone.Warning ? UiColors.IslandPaused : accent;
    }

    private static void DrawAiPulse(ImDrawListPtr drawList, Vector2 center, Vector4 color, double time, float scale)
    {
        var ringRadius = 7.5f * scale;
        drawList.AddCircle(center, ringRadius, ImGui.GetColorU32(color with { W = 0.25f }), 20, MathF.Max(1f, 1.2f * scale));

        var angle = (float)((time % OrbitPeriodSeconds) / OrbitPeriodSeconds) * MathF.Tau;
        const float ArcSpan = MathF.PI * 0.55f;
        drawList.PathArcTo(center, ringRadius, angle, angle + ArcSpan, 10);
        drawList.PathStroke(ImGui.GetColorU32(color with { W = 0.92f }), ImDrawFlags.None, MathF.Max(1.3f, 1.6f * scale));

        var barWidth = 1.8f * scale;
        var barGap = 2.6f * scale;
        var col = ImGui.GetColorU32(color with { W = 0.95f });
        for (var i = -1; i <= 1; i++)
        {
            var phase = (float)(time * 5.6 + (i + 1) * 1.15);
            var wave = 0.35f + 0.65f * (0.5f + 0.5f * MathF.Sin(phase));
            var maxHalf = i == 0 ? 4.4f * scale : 3.2f * scale;
            var halfH = maxHalf * wave;
            var x = center.X + i * barGap;
            drawList.AddRectFilled(
                new Vector2(x - barWidth * 0.5f, center.Y - halfH),
                new Vector2(x + barWidth * 0.5f, center.Y + halfH),
                col,
                barWidth * 0.5f);
        }
    }

    private static void DrawSourceBadge(
        ImDrawListPtr drawList,
        CombatActivitySource source,
        string label,
        Vector4 color,
        float rowHeight,
        float scale,
        float fontSize)
    {
        var textSize = MeasureTextSize(label, fontSize);
        var padX = BadgePadX * scale;
        var padY = BadgePadY * scale;
        var iconW = IconSize * scale;
        var gap = BadgeGap * scale;
        var badgeW = padX * 2f + iconW + gap + textSize.X;
        var badgeH = MathF.Min(rowHeight, textSize.Y + padY * 2f);

        UiLayout.Placeholder(new Vector2(badgeW, rowHeight));
        var itemMin = ImGui.GetItemRectMin();
        var top = MathF.Floor(itemMin.Y + (rowHeight - badgeH) * 0.5f);
        var min = new Vector2(MathF.Floor(itemMin.X), top);
        var max = new Vector2(min.X + MathF.Ceiling(badgeW), top + MathF.Ceiling(badgeH));
        var rounding = badgeH * 0.5f;

        drawList.AddRectFilled(min, max, ImGui.GetColorU32(color with { W = 0.16f }), rounding);
        drawList.AddRect(min, max, ImGui.GetColorU32(color with { W = 0.44f }), rounding, ImDrawFlags.None, MathF.Max(1f, scale));

        var iconCenter = new Vector2(min.X + padX + iconW * 0.5f, (min.Y + max.Y) * 0.5f);
        if (source == CombatActivitySource.Host)
            DrawShieldIcon(drawList, iconCenter, iconW * 0.46f, color, scale);
        else
            DrawSparkIcon(drawList, iconCenter, iconW * 0.48f, color);

        var textPos = new Vector2(
            MathF.Floor(min.X + padX + iconW + gap),
            MathF.Floor(min.Y + (badgeH - textSize.Y) * 0.5f));
        DrawText(drawList, textPos, ImGui.GetColorU32(color), label, fontSize);
    }

    // 宿主来源：盾牌 + 核心圆点图标。
    private static void DrawShieldIcon(ImDrawListPtr drawList, Vector2 center, float r, Vector4 color, float scale)
    {
        drawList.PathLineTo(new Vector2(center.X, center.Y - r));
        drawList.PathLineTo(new Vector2(center.X + r * 0.85f, center.Y - r * 0.55f));
        drawList.PathLineTo(new Vector2(center.X + r * 0.72f, center.Y + r * 0.25f));
        drawList.PathLineTo(new Vector2(center.X, center.Y + r));
        drawList.PathLineTo(new Vector2(center.X - r * 0.72f, center.Y + r * 0.25f));
        drawList.PathLineTo(new Vector2(center.X - r * 0.85f, center.Y - r * 0.55f));
        drawList.PathStroke(ImGui.GetColorU32(color), ImDrawFlags.Closed, MathF.Max(1.1f, 1.25f * scale));
        drawList.AddCircleFilled(new Vector2(center.X, center.Y - r * 0.05f), MathF.Max(1.2f, r * 0.30f), ImGui.GetColorU32(color), 8);
    }

    // ACR 来源：四角星火棱晶图标。
    private static void DrawSparkIcon(ImDrawListPtr drawList, Vector2 center, float r, Vector4 color)
    {
        var inner = r * 0.36f;
        var col = ImGui.GetColorU32(color);
        drawList.AddQuadFilled(
            new Vector2(center.X, center.Y - r),
            new Vector2(center.X + inner, center.Y - inner),
            new Vector2(center.X, center.Y + r),
            new Vector2(center.X - inner, center.Y + inner),
            col);
        drawList.AddQuadFilled(
            new Vector2(center.X - r, center.Y),
            new Vector2(center.X - inner, center.Y - inner),
            new Vector2(center.X + r, center.Y),
            new Vector2(center.X + inner, center.Y + inner),
            col);
    }

    private static void DrawRightArrow(ImDrawListPtr drawList, Vector2 center, Vector4 color, float scale)
    {
        var col = ImGui.GetColorU32(color with { W = 0.90f });
        var thickness = MathF.Max(1.2f, 1.4f * scale);
        var half = 3.5f * scale;
        drawList.AddLine(new Vector2(center.X - half, center.Y), new Vector2(center.X + half, center.Y), col, thickness);
        drawList.AddLine(new Vector2(center.X + half - 2.6f * scale, center.Y - 2.4f * scale), new Vector2(center.X + half, center.Y), col, thickness);
        drawList.AddLine(new Vector2(center.X + half - 2.6f * scale, center.Y + 2.4f * scale), new Vector2(center.X + half, center.Y), col, thickness);
    }

    private static void DrawExtraBadge(ImDrawListPtr drawList, string text, float rowHeight, float scale, float fontSize)
    {
        var textSize = MeasureTextSize(text, fontSize);
        var padX = 5f * scale;
        var padY = 1.5f * scale;
        var badgeW = textSize.X + padX * 2f;
        var badgeH = MathF.Min(rowHeight, textSize.Y + padY * 2f);

        UiLayout.Placeholder(new Vector2(badgeW, rowHeight));
        var itemMin = ImGui.GetItemRectMin();
        var top = MathF.Floor(itemMin.Y + (rowHeight - badgeH) * 0.5f);
        var min = new Vector2(MathF.Floor(itemMin.X), top);
        var max = new Vector2(min.X + MathF.Ceiling(badgeW), top + MathF.Ceiling(badgeH));

        drawList.AddRectFilled(min, max, ImGui.GetColorU32(UiColors.IslandTile with { W = 0.92f }), badgeH * 0.5f);
        var pos = new Vector2(MathF.Floor(min.X + padX), MathF.Floor(min.Y + (badgeH - textSize.Y) * 0.5f));
        DrawText(drawList, pos, ImGui.GetColorU32(UiColors.IslandText), text, fontSize);
    }

    private static void DrawTopShimmer(ImDrawListPtr drawList, Vector2 min, Vector2 max, Vector4 color, float t, float scale)
    {
        var eased = UiAnim.EaseOutCubic(t);
        var width = max.X - min.X;
        var inset = Radius * scale;
        var usable = MathF.Max(0f, width - inset * 2f);
        if (usable <= 8f)
            return;

        var bandW = MathF.Min(usable * 0.36f, 110f * scale);
        var left = min.X + inset + (usable + bandW) * eased - bandW;
        var right = left + bandW;
        var clipLeft = MathF.Max(min.X + inset, left);
        var clipRight = MathF.Min(max.X - inset, right);
        if (clipRight <= clipLeft)
            return;

        var fade = MathF.Sin(Math.Clamp(t, 0f, 1f) * MathF.PI);
        var mid = (clipLeft + clipRight) * 0.5f;
        var y = min.Y + 0.8f * scale;
        var h = MathF.Max(1.2f, 1.6f * scale);
        var edge = ImGui.GetColorU32(color with { W = 0f });
        var peak = ImGui.GetColorU32(UiColors.Mix(color, UiColors.TextOnAccent, 0.45f) with { W = 0.88f * fade });
        drawList.AddRectFilledMultiColor(new Vector2(clipLeft, y), new Vector2(mid, y + h), edge, peak, peak, edge);
        drawList.AddRectFilledMultiColor(new Vector2(mid, y), new Vector2(clipRight, y + h), peak, edge, edge, peak);
    }

    private static void DrawBottomProgressBar(
        ImDrawListPtr drawList,
        Vector2 min,
        Vector2 max,
        Vector4 color,
        in CombatActivityEntry entry,
        in CombatActivitySnapshot snapshot,
        double time,
        float scale)
    {
        var inset = Radius * scale * 0.85f;
        var left = min.X + inset;
        var right = max.X - inset;
        if (right <= left + 4f)
            return;

        var barH = MathF.Max(1.5f, HairlineHeight * scale);
        var top = max.Y - barH - 0.8f * scale;
        drawList.AddRectFilled(
            new Vector2(left, top),
            new Vector2(right, top + barH),
            ImGui.GetColorU32(UiColors.TextOnAccent with { W = 0.06f }),
            barH * 0.5f);

        float ratio;
        float barAlpha;
        if (entry.Continuous)
        {
            ratio = 1f;
            barAlpha = 0.45f + 0.35f * (0.5f + 0.5f * MathF.Sin((float)(time * 3.2)));
        }
        else if (snapshot.HasActive && entry.ExpiresAtMs > entry.CreatedAtMs)
        {
            var span = (float)(entry.ExpiresAtMs - entry.CreatedAtMs);
            var remain = MathF.Max(0f, entry.ExpiresAtMs - snapshot.NowMs);
            ratio = Math.Clamp(remain / span, 0f, 1f);
            barAlpha = 0.85f;
        }
        else
        {
            return;
        }

        var fillRight = left + (right - left) * ratio;
        if (fillRight > left + 1f)
        {
            drawList.AddRectFilled(
                new Vector2(left, top),
                new Vector2(fillRight, top + barH),
                ImGui.GetColorU32(color with { W = barAlpha }),
                barH * 0.5f);
        }
    }

    private static void DrawEnergyFilament(
        ImDrawListPtr drawList,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 backingMin,
        Vector2 backingMax,
        Vector4 color,
        bool placedAbove,
        float capsuleAlpha,
        float eventAge,
        float scale)
    {
        var centerX = MathF.Floor((anchorMin.X + anchorMax.X) * 0.5f);
        var yStart = placedAbove ? backingMax.Y : anchorMax.Y;
        var yEnd = placedAbove ? anchorMin.Y : backingMin.Y;
        if (yEnd - yStart <= 1f)
            return;

        var flash = eventAge >= 0f && eventAge < FilamentFlashSeconds
            ? 1f - UiAnim.EaseOutCubic(eventAge / FilamentFlashSeconds)
            : 0f;
        var lineAlpha = (0.36f + 0.55f * flash) * capsuleAlpha;
        var lineWidth = MathF.Max(1f, (1.1f + 0.8f * flash) * scale);
        drawList.AddLine(new Vector2(centerX, yStart), new Vector2(centerX, yEnd), ImGui.GetColorU32(color with { W = lineAlpha }), lineWidth);

        var nodePos = new Vector2(centerX, placedAbove ? yStart : yEnd);
        drawList.AddCircleFilled(nodePos, (2.2f + 1.2f * flash) * scale, ImGui.GetColorU32(color with { W = (0.65f + 0.35f * flash) * capsuleAlpha }), 10);
    }

    private static Vector2 MeasureTextSize(string text, float fontSize)
        => fontSize > 0f ? UiFont.MeasureScaled(text, fontSize) : ImGui.CalcTextSize(text);

    private static void DrawText(ImDrawListPtr drawList, Vector2 position, uint color, string text, float fontSize)
    {
        if (fontSize > 0f)
            UiFont.DrawScaled(drawList, position, color, text, fontSize);
        else
            drawList.AddText(position, color, text);
    }

    private static void RowText(ImDrawListPtr drawList, string text, Vector4 color, float rowHeight, float fontSize = 0f)
    {
        var size = MeasureTextSize(text, fontSize);
        UiLayout.Placeholder(new Vector2(size.X, rowHeight));
        var min = ImGui.GetItemRectMin();
        var position = new Vector2(MathF.Floor(min.X), MathF.Floor(min.Y + (rowHeight - size.Y) * 0.5f));
        DrawText(drawList, position, ImGui.GetColorU32(color), text, fontSize);
    }

    private void EnsureCachedTexts(in CombatActivityEntry entry)
    {
        var lang = CurrentUiLanguage;
        if (_textSequence == entry.Sequence
            && _textKind == entry.Kind
            && string.Equals(_textDetail, entry.Detail, StringComparison.Ordinal)
            && string.Equals(_textLang, lang, StringComparison.Ordinal))
        {
            return;
        }

        _textSequence = entry.Sequence;
        _textKind = entry.Kind;
        _textDetail = entry.Detail;
        _textLang = lang;

        ResolveTexts(entry.Source, entry.Kind, entry.Detail, out _cachedBadgeText, out _cachedReasonText, out _cachedActionText);
    }

    private static void ResolveTexts(
        CombatActivitySource source,
        CombatActivityKind kind,
        string? detail,
        out string badge,
        out string reason,
        out string action)
    {
        var hasDetail = !string.IsNullOrWhiteSpace(detail);
        switch (kind)
        {
            case CombatActivityKind.HostNoCastingHold:
                badge = App.Loc("combat.activity_badge_host_guard"); // 宿主·保护
                reason = hasDetail ? detail! : App.Loc("combat.activity_reason_nocast_status"); // 触发停手状态
                action = App.Loc("combat.activity_action_hold_all"); // 强制停手保护
                return;

            case CombatActivityKind.HostRaiseInvulnHold:
                badge = App.Loc("combat.activity_badge_host_guard"); // 宿主·保护
                reason = App.Loc("combat.activity_reason_raise_invuln"); // 复活无敌避险
                action = App.Loc("combat.activity_action_raise_invuln"); // 暂缓技能保留无敌
                return;

            case CombatActivityKind.HostMechanicSuppressActions:
                badge = App.Loc("combat.activity_badge_host_mechanic"); // 宿主·机制
                reason = App.Loc("combat.activity_reason_mech_suppress"); // 机制要求停手
                action = App.Loc("combat.activity_action_hold_all"); // 强制停手保护
                return;

            case CombatActivityKind.HostExternalNoCasting:
                badge = App.Loc("combat.activity_badge_host_ipc"); // 宿主·联动
                reason = App.Loc("combat.activity_reason_external_hold"); // 外部指令停手
                action = App.Loc("combat.activity_action_hold_all"); // 强制停手保护
                return;

            case CombatActivityKind.HostMechanicHoldCasts:
                badge = App.Loc("combat.activity_badge_host_mechanic"); // 宿主·机制
                reason = App.Loc("combat.activity_reason_mech_hold_casts"); // 危险区需移动
                action = App.Loc("combat.activity_action_hold_casts"); // 暂缓咏唱读条
                return;

            case CombatActivityKind.HostMechanicSuppressFacing:
                badge = App.Loc("combat.activity_badge_host_mechanic"); // 宿主·机制
                reason = App.Loc("combat.activity_reason_mech_facing"); // 防凝视/背对保护
                action = App.Loc("combat.activity_action_skip_facing"); // 跳过朝向目标技
                return;

            case CombatActivityKind.HostMechanicDashUnsafe:
                badge = App.Loc("combat.activity_badge_host_mechanic"); // 宿主·机制
                reason = App.Loc("combat.activity_reason_mech_dash"); // 落点存在危险
                action = App.Loc("combat.activity_action_block_dash"); // 禁用突进位移
                return;

            case CombatActivityKind.HostMechanicKnockbackWarn:
                badge = App.Loc("combat.activity_badge_host_mechanic"); // 宿主·机制
                reason = string.Empty;
                action = App.Loc("combat.activity_action_warn_kb"); // 预判击退即将命中
                return;

            case CombatActivityKind.HostMechanicRaidwideWarn:
                badge = App.Loc("combat.activity_badge_host_mechanic"); // 宿主·机制
                reason = string.Empty;
                action = App.Loc("combat.activity_action_warn_aoe"); // 预判团伤即将命中
                return;

            case CombatActivityKind.HostMechanicTankBusterWarn:
                badge = App.Loc("combat.activity_badge_host_mechanic"); // 宿主·机制
                reason = string.Empty;
                action = App.Loc("combat.activity_action_warn_tb"); // 预判死刑即将命中
                return;

            case CombatActivityKind.HostCastCancel:
                badge = App.Loc("combat.activity_badge_host_guard"); // 宿主·保护
                reason = hasDetail ? detail! : string.Empty;
                action = App.Loc("combat.activity_action_cancel_cast"); // 强制打断当前读条
                return;

            case CombatActivityKind.HostTimelinePhase:
                badge = App.Loc("combat.activity_badge_host_timeline"); // 宿主·时间轴
                reason = string.Empty;
                action = hasDetail
                    ? App.Loc("combat.activity_action_timeline_phase_named", detail!) // 进入阶段 {0}
                    : App.Loc("combat.activity_action_timeline_phase"); // 切换战斗阶段
                return;

            case CombatActivityKind.HostTimelineHoldBurst:
                badge = App.Loc("combat.activity_badge_host_timeline"); // 宿主·时间轴
                reason = App.Loc("combat.activity_reason_timeline_window"); // 对齐后续阶段
                action = App.Loc("combat.activity_action_hold_burst"); // 暂缓爆发窗口
                return;

            case CombatActivityKind.HostTimelineHoldAoe:
                badge = App.Loc("combat.activity_badge_host_timeline"); // 宿主·时间轴
                reason = App.Loc("combat.activity_reason_timeline_window"); // 对齐后续阶段
                action = App.Loc("combat.activity_action_hold_aoe"); // 暂缓范围攻击
                return;

            case CombatActivityKind.HostTimelineHoldInterrupt:
                badge = App.Loc("combat.activity_badge_host_timeline"); // 宿主·时间轴
                reason = App.Loc("combat.activity_reason_timeline_window"); // 对齐后续阶段
                action = App.Loc("combat.activity_action_hold_interrupt"); // 暂缓自动打断
                return;

            case CombatActivityKind.HostTimelineCommand:
                badge = App.Loc("combat.activity_badge_host_timeline"); // 宿主·时间轴
                reason = App.Loc("combat.activity_reason_timeline_cmd"); // 轴脚本派发
                action = hasDetail ? detail! : App.Loc("combat.activity_action_dispatch"); // 执行调度指令
                return;

            case CombatActivityKind.HostTargetSwitch:
                badge = App.Loc("combat.activity_badge_host_target"); // 宿主·选敌
                reason = hasDetail ? App.Loc(detail!) : App.Loc("combat.activity_reason_duty_target"); // 副本专属规则
                action = App.Loc("combat.activity_action_switch_target"); // 切换至优先目标
                return;

            case CombatActivityKind.HostAntiKnockback:
                badge = App.Loc("combat.activity_badge_host_common"); // 宿主·共通
                reason = App.Loc("combat.activity_reason_anti_kb"); // 击退预警响应
                action = hasDetail ? detail! : App.Loc("combat.activity_action_anti_kb"); // 插入防击退
                return;

            case CombatActivityKind.HostInterrupt:
                badge = App.Loc("combat.activity_badge_host_common"); // 宿主·共通
                reason = App.Loc("combat.activity_reason_interrupt"); // 目标咏唱可打断
                action = hasDetail ? detail! : App.Loc("combat.activity_action_interrupt"); // 压制打断读条
                return;

            case CombatActivityKind.HostRaise:
                badge = App.Loc("combat.activity_badge_host_common"); // 宿主·共通
                reason = App.Loc("combat.activity_reason_raise"); // 队友倒地
                action = hasDetail ? detail! : App.Loc("combat.activity_action_raise"); // 自动拉起队友
                return;

            case CombatActivityKind.HostCleanse:
                badge = App.Loc("combat.activity_badge_host_common"); // 宿主·共通
                reason = App.Loc("combat.activity_reason_cleanse"); // 检测到可驱散状态
                action = hasDetail ? detail! : App.Loc("combat.activity_action_cleanse"); // 自动康复驱散
                return;

            case CombatActivityKind.HostTrueNorth:
                badge = App.Loc("combat.activity_badge_host_common"); // 宿主·共通
                reason = App.Loc("combat.activity_reason_true_north"); // 需身位修正
                action = hasDetail ? detail! : App.Loc("combat.activity_action_true_north"); // 自动补发真北
                return;

            case CombatActivityKind.HostTankStance:
                badge = App.Loc("combat.activity_badge_host_common"); // 宿主·共通
                reason = App.Loc("combat.activity_reason_stance"); // 盾姿未开启
                action = hasDetail ? detail! : App.Loc("combat.activity_action_stance"); // 自动开启盾姿
                return;

            case CombatActivityKind.HostFrameworkUtility:
                badge = App.Loc("combat.activity_badge_host_common"); // 宿主·共通
                reason = string.Empty;
                action = hasDetail ? detail! : App.Loc("combat.activity_action_common_util"); // 自动触发共通技
                return;

            case CombatActivityKind.HostDutyAction:
                badge = App.Loc("combat.activity_badge_host_duty"); // 宿主·副本
                reason = string.Empty;
                action = hasDetail ? detail! : App.Loc("combat.activity_action_duty"); // 触发副本特殊技
                return;

            case CombatActivityKind.HostUtilityAction:
                badge = App.Loc("combat.activity_badge_host_common"); // 宿主·共通
                reason = string.Empty;
                action = hasDetail ? detail! : App.Loc("combat.activity_action_dispatch"); // 执行调度指令
                return;

            case CombatActivityKind.HostManualQueue:
                badge = App.Loc("combat.activity_badge_host_queue"); // 宿主·队列
                reason = App.Loc("combat.activity_reason_manual_queue"); // 玩家预输入
                action = hasDetail ? detail! : App.Loc("combat.activity_action_queue_fire"); // 插入队列执行
                return;

            case CombatActivityKind.HostHotkeyQueue:
                badge = App.Loc("combat.activity_badge_host_queue"); // 宿主·队列
                reason = App.Loc("combat.activity_reason_hotkey_queue"); // 热键插队
                action = hasDetail ? detail! : App.Loc("combat.activity_action_queue_fire"); // 插入队列执行
                return;

            case CombatActivityKind.AcrMitigation:
                badge = App.Loc("combat.activity_badge_acr_mit"); // ACR·减伤
                reason = App.Loc("combat.activity_reason_acr_aoe"); // 响应团伤预警
                action = hasDetail ? detail! : App.Loc("combat.activity_action_acr_mit"); // 开启团队减伤
                return;

            case CombatActivityKind.AcrTankBusterMitigation:
                badge = App.Loc("combat.activity_badge_acr_mit"); // ACR·减伤
                reason = App.Loc("combat.activity_reason_acr_tb"); // 响应死刑预警
                action = hasDetail ? detail! : App.Loc("combat.activity_action_acr_tb"); // 开启死刑减伤
                return;

            case CombatActivityKind.AcrPlanStep:
                badge = App.Loc("combat.activity_badge_acr_plan"); // ACR·计划
                reason = App.Loc("combat.activity_reason_acr_plan"); // 按预设序列推进
                action = hasDetail ? detail! : App.Loc("combat.activity_action_dispatch"); // 执行调度指令
                return;

            case CombatActivityKind.AcrPotion:
                badge = App.Loc("combat.activity_badge_acr_burst"); // ACR·爆发
                reason = App.Loc("combat.activity_reason_acr_potion"); // 对齐团辅增益
                action = hasDetail ? detail! : App.Loc("combat.activity_action_acr_potion"); // 饮用爆发药
                return;

            case CombatActivityKind.AcrPullPrep:
                badge = App.Loc("combat.activity_badge_acr_prep"); // ACR·准备
                reason = App.Loc("combat.activity_reason_acr_prep"); // 战前状态整备
                action = hasDetail ? detail! : App.Loc("combat.activity_action_dispatch"); // 执行调度指令
                return;

            default:
                badge = source == CombatActivitySource.Host
                    ? App.Loc("combat.activity_badge_host_guard") // 宿主·保护
                    : App.Loc("combat.activity_badge_acr_plan"); // ACR·计划
                reason = string.Empty;
                action = hasDetail ? detail! : App.Loc("combat.activity_action_dispatch"); // 执行调度指令
                return;
        }
    }

    private static string[] CreateCountdownTexts()
    {
        var values = new string[MaxCountdownTenths + 1];
        for (var i = 0; i <= MaxCountdownTenths; i++)
            values[i] = string.Create(CultureInfo.InvariantCulture, $"{i / 10f:F1}s");
        return values;
    }

    private static string[] CreateExtraCountTexts()
    {
        var values = new string[MaxExtraCount + 1];
        for (var i = 0; i <= MaxExtraCount; i++)
            values[i] = string.Create(CultureInfo.InvariantCulture, $"+{i}");
        return values;
    }
}
