using System.ComponentModel;
using System.Diagnostics;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.ContentPacks.UI;

/// <summary>配置仓库源探查状态的统一视觉枚举。</summary>
internal enum RepositoryProbeVisualState : byte
{
    /// <summary>尚未探查。</summary>
    Idle = 0,

    /// <summary>正在探查仓库清单。</summary>
    Probing = 1,

    /// <summary>清单探查成功并就绪。</summary>
    Ready = 2,

    /// <summary>清单探查或校验失败。</summary>
    Failed = 3,
}

/// <summary>
/// 机制避险与副本流程共用的「配置仓库」浮岛界面绘制基元：
/// 统一分节标题与计数徽章、淡色路径/空态文本、全宽搜索框、探查状态徽章、两步确认危险按钮、表格旗标与目录打开行为。
/// </summary>
internal static class RepositoryUiPrimitives
{
    /// <summary>统一的配置包表格旗标。</summary>
    public const ImGuiTableFlags PackageTableFlags =
        ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp;

    /// <summary>绘制带分隔线的卡片分节标题，并在提供计数文案时于右侧附加信息徽章。</summary>
    public static void DrawSectionHeader(string title, string? countBadgeText = null)
    {
        UiText.Label(title);
        if (!string.IsNullOrEmpty(countBadgeText))
        {
            UiLayout.SameLine();
            StatusBadge.Info(countBadgeText);
        }

        UiLayout.Divider();
    }

    /// <summary>绘制淡色折行说明文本（如根目录路径或空状态提示）。</summary>
    public static void DrawMutedWrapped(string text)
    {
        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Wrapped(text);
    }

    /// <summary>绘制自适应卡片宽度的全宽浮岛搜索框。</summary>
    public static bool DrawSearchBox(string id, string hint, ref string query, int maxLength = 128)
    {
        var searchWidth = MathF.Max(160f * ImGuiHelpers.GlobalScale, ImGui.GetContentRegionAvail().X);
        return IslandSearchBox.Draw(id, hint, ref query, searchWidth, maxLength: maxLength);
    }

    /// <summary>绘制统一语义的仓库源探查状态徽章。</summary>
    public static void DrawProbeStatusBadge(
        RepositoryProbeVisualState state,
        string idleLabel,
        string probingLabel,
        string readyLabel,
        string failedLabel)
    {
        switch (state)
        {
            case RepositoryProbeVisualState.Probing:
                StatusBadge.Info(probingLabel);
                break;
            case RepositoryProbeVisualState.Ready:
                StatusBadge.Success(readyLabel);
                break;
            case RepositoryProbeVisualState.Failed:
                StatusBadge.Error(failedLabel);
                break;
            default:
                StatusBadge.Warning(idleLabel);
                break;
        }
    }

    /// <summary>绘制带两步确认状态管理的危险操作按钮。</summary>
    public static bool DrawDangerAction(
        Dictionary<string, UiDangerButtonState> states,
        string key,
        string label,
        string confirmLabel,
        long nowMs)
    {
        states.TryGetValue(key, out var state);
        var confirmed = UiDangerButton.Draw(label, confirmLabel, ref state, nowMs);
        states[key] = state;
        return confirmed;
    }

    /// <summary>确保目录存在后在系统资源管理器中打开；失败时返回错误消息。</summary>
    public static bool TryOpenDirectory(string directoryPath, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(directoryPath))
            return false;

        try
        {
            Directory.CreateDirectory(directoryPath);
            using var _ = Process.Start(new ProcessStartInfo
            {
                FileName = directoryPath,
                UseShellExecute = true,
            });
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
        {
            error = ex.Message;
            return false;
        }
    }
}
