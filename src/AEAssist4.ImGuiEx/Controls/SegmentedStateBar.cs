using System.Numerics;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.ImGuiEx.Controls;

/// <summary>战斗调度三态控制状态。</summary>
public enum CombatControlState : byte
{
    /// <summary>运行中。</summary>
    Running = 0,
    /// <summary>已暂停。</summary>
    Paused = 1,
    /// <summary>已停止。</summary>
    Stopped = 2,
}

/// <summary>
/// 三态胶囊状态栏（运行 / 暂停 / 停止），当前激活项按语义色高亮，零堆分配绘制。
/// </summary>
public static class SegmentedStateBar
{
    private const float HorizontalPadding = 12f;
    private const float SegmentGap = 6f;

    /// <summary>将服务运行标记映射为三态枚举。</summary>
    public static CombatControlState MapState(bool isEnabled, bool isPaused, bool isStopped)
    {
        if (!isEnabled || isStopped)
            return CombatControlState.Stopped;
        return isPaused ? CombatControlState.Paused : CombatControlState.Running;
    }

    /// <summary>获取各状态激活时的语义强调色。</summary>
    public static Vector4 StateAccentColor(CombatControlState state) => state switch
    {
        CombatControlState.Running => UiColors.StateRunning,
        CombatControlState.Paused => UiColors.StatePaused,
        _ => UiColors.StateStopped,
    };

    /// <summary>纯函数计算单个分段的宽度。</summary>
    public static float ComputeSegmentWidth(float labelWidth, float minWidth, float horizontalPadding)
        => MathF.Max(MathF.Max(1f, minWidth), MathF.Max(0f, labelWidth) + MathF.Max(0f, horizontalPadding) * 2f);

    /// <summary>绘制三态胶囊条并返回用户点击后的新状态（未点击时原样返回 <paramref name="current"/>）。</summary>
    public static CombatControlState Draw(
        string id,
        CombatControlState current,
        string runLabel,
        string pauseLabel,
        string stopLabel,
        float logicalHeight = 26f)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var height = MathF.Max(16f, logicalHeight) * scale;
        var pad = HorizontalPadding * scale;
        var gap = SegmentGap * scale;

        var runW = ComputeSegmentWidth(ImGui.CalcTextSize(AEAssist4.ImGuiEx.Primitives.UiText.VisibleSpan(runLabel)).X, height * 2.1f, pad);
        var pauseW = ComputeSegmentWidth(ImGui.CalcTextSize(AEAssist4.ImGuiEx.Primitives.UiText.VisibleSpan(pauseLabel)).X, height * 2.1f, pad);
        var stopW = ComputeSegmentWidth(ImGui.CalcTextSize(AEAssist4.ImGuiEx.Primitives.UiText.VisibleSpan(stopLabel)).X, height * 2.1f, pad);

        var next = current;
        ImGui.PushID(id);
        try
        {
            if (PillToggle.DrawWithRole("##state-run", runLabel, current == CombatControlState.Running,
                    UiColors.StateRunning, new Vector2(runW, height), UiWidgetRole.StateSegment))
                next = CombatControlState.Running;

            ImGui.SameLine(0f, gap);
            if (PillToggle.DrawWithRole("##state-pause", pauseLabel, current == CombatControlState.Paused,
                    UiColors.StatePaused, new Vector2(pauseW, height), UiWidgetRole.StateSegment))
                next = CombatControlState.Paused;

            ImGui.SameLine(0f, gap);
            if (PillToggle.DrawWithRole("##state-stop", stopLabel, current == CombatControlState.Stopped,
                    UiColors.StateStopped, new Vector2(stopW, height), UiWidgetRole.StateSegment))
                next = CombatControlState.Stopped;
        }
        finally
        {
            ImGui.PopID();
        }

        return next;
    }
}
