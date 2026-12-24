using System.Numerics;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;

namespace AEAssist4.ImGuiEx.Controls;

/// <summary>
/// 危险操作二次确认按钮状态机（纯单调时间戳驱动，不直接访问系统时钟，满足 AEAS0008）。
/// </summary>
public struct UiDangerButtonState
{
    /// <summary>默认二次确认超时窗口（毫秒）。</summary>
    public const long DefaultConfirmWindowMs = 3_000;

    private long _armedUntilMs;

    /// <summary>当前是否仍处于待确认窗口内。</summary>
    public readonly bool IsArmed(long nowMs) => nowMs < _armedUntilMs;

    /// <summary>立即取消待确认状态。</summary>
    public void Reset() => _armedUntilMs = 0;

    /// <summary>
    /// 响应一次点击：首次点击（或超时后）进入待确认窗口并返回 false；
    /// 窗口内再次点击则重置状态并返回 true。
    /// </summary>
    public bool OnClick(long nowMs, long confirmWindowMs = DefaultConfirmWindowMs)
    {
        if (IsArmed(nowMs))
        {
            _armedUntilMs = 0;
            return true;
        }

        var window = Math.Max(1L, confirmWindowMs);
        _armedUntilMs = nowMs > long.MaxValue - window ? long.MaxValue : nowMs + window;
        return false;
    }
}

/// <summary>
/// 危险操作二次确认按钮：首次点击切换为确认提示态，超时未确认自动回退。
/// </summary>
public static class UiDangerButton
{
    /// <summary>绘制二次确认危险按钮；用户在确认窗口内完成第二次点击时返回 true。</summary>
    public static bool Draw(
        string label,
        string confirmLabel,
        ref UiDangerButtonState state,
        long nowMs,
        long confirmWindowMs = UiDangerButtonState.DefaultConfirmWindowMs,
        float widthLogical = 0f,
        float heightLogical = 0f)
    {
        var armed = state.IsArmed(nowMs);
        var activeLabel = ResolveStableLabel(label, armed ? confirmLabel : label);
        Vector4 baseColor, hoverColor, activeColor, textColor;
        if (armed)
        {
            baseColor = UiColors.ReadableFill(UiColors.Error, out textColor);
            hoverColor = UiColors.ScaleRgb(baseColor, 1.12f);
            activeColor = UiColors.ScaleRgb(baseColor, 0.92f);
        }
        else
        {
            baseColor = UiColors.Error with { W = 0.25f };
            hoverColor = UiColors.Error with { W = 0.42f };
            activeColor = UiColors.Error with { W = 0.55f };
            textColor = UiColors.TextDefault();
        }

        using var cBtn = UiColors.Push(ImGuiCol.Button, baseColor);
        using var cHov = UiColors.Push(ImGuiCol.ButtonHovered, hoverColor);
        using var cAct = UiColors.Push(ImGuiCol.ButtonActive, activeColor);
        using var cTxt = UiColors.Push(ImGuiCol.Text, textColor);

        return ScaledButton.Draw(activeLabel, widthLogical, heightLogical)
            && state.OnClick(nowMs, confirmWindowMs);
    }

    private static string ResolveStableLabel(string anchorLabel, string displayLabel)
    {
        if (displayLabel.Contains("###", StringComparison.Ordinal))
            return displayLabel;
        var sep = displayLabel.IndexOf("##", StringComparison.Ordinal);
        var visible = sep >= 0 ? displayLabel[..sep] : displayLabel;
        return string.Concat(visible, "###", anchorLabel);
    }
}
