using Dalamud.Bindings.ImGui;

namespace AEAssist4.ImGuiEx.Controls;

/// <summary>
/// 内联瞬时反馈提示状态（由调用方传入单调时间戳驱动过期，满足 AEAS0008）。
/// </summary>
public struct UiToastState
{
    /// <summary>默认提示持续时长（毫秒）。</summary>
    public const long DefaultDurationMs = 2_000;

    private long _expiresAtMs;
    private string? _message;

    /// <summary>当前要显示的提示文案。</summary>
    public readonly string Message => _message ?? string.Empty;

    /// <summary>当前提示在 <paramref name="nowMs"/> 时刻是否仍有效。</summary>
    public readonly bool IsVisible(long nowMs) => !string.IsNullOrEmpty(_message) && nowMs < _expiresAtMs;

    /// <summary>距离消失还剩多少毫秒（已消失为 0）。</summary>
    public readonly long RemainingMs(long nowMs) => IsVisible(nowMs) ? _expiresAtMs - nowMs : 0;

    /// <summary>触发显示一条瞬时提示。</summary>
    public void Show(string message, long nowMs, long durationMs = DefaultDurationMs)
    {
        _message = message;
        _expiresAtMs = nowMs + Math.Max(1L, durationMs);
    }

    /// <summary>立即隐藏当前提示。</summary>
    public void Clear()
    {
        _message = string.Empty;
        _expiresAtMs = 0;
    }
}

/// <summary>
/// 内联瞬时确认反馈控件（如复制成功提示），在到期时间之前渲染为成功状态徽章。
/// </summary>
public static class UiToast
{
    /// <summary>纯函数判定原始过期时间戳在 <paramref name="nowMs"/> 时刻是否仍应显示。</summary>
    public static bool IsActive(long expiresAtMs, long nowMs) => nowMs < expiresAtMs;

    /// <summary>根据 <see cref="UiToastState"/> 与当前单调毫秒数绘制内联提示，未过期且非空时返回 true。</summary>
    public static bool Draw(ref UiToastState state, long nowMs)
    {
        if (!state.IsVisible(nowMs))
            return false;

        // 快消失时淡出，不是到点直接没掉；固定 ID 避免连续提示切换文案时重新淡入。
        using var fade = Dalamud.Interface.Utility.Raii.ImRaii.PushStyle(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * FadeOut(state.RemainingMs(nowMs)));
        StatusBadge.Draw(state.Message, AEAssist4.ImGuiEx.Safety.UiColors.Success, "##ui-toast");
        return true;
    }

    /// <summary>纯函数：还剩 remainingMs 毫秒时提示的不透明度——最后 250 毫秒从 1 匀速降到 0。</summary>
    public static float FadeOut(long remainingMs) => Math.Clamp(remainingMs / 250f, 0.02f, 1f);

    /// <summary>仅在提示有效时调用 <c>ImGui.SameLine()</c> 并绘制内联提示（避免隐藏态空占位与闭包分配）。</summary>
    public static bool DrawSameLine(ref UiToastState state, long nowMs)
    {
        if (!state.IsVisible(nowMs))
            return false;

        ImGui.SameLine();
        return Draw(ref state, nowMs);
    }
}
