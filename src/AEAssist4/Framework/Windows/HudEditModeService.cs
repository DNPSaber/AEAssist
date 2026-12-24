using System.Numerics;
using AEAssist4.Framework.Di;

namespace AEAssist4.Framework.Windows;

/// <summary>
/// 统一 HUD 布局编辑模式服务：管理编辑态开关、网格吸附、以及向各浮层广播进入/退出与一键重置位置事件。
/// </summary>
[Service]
public sealed class HudEditModeService
{
    /// <summary>默认网格吸附步长（逻辑像素）。</summary>
    public const float DefaultGridStep = 16f;

    /// <summary>当前是否处于 HUD 布局编辑模式。</summary>
    public bool IsActive { get; private set; }

    /// <summary>拖拽结束时是否自动吸附到网格。</summary>
    public bool SnapToGrid { get; set; } = true;

    /// <summary>网格吸附步长（逻辑像素，最小 4）。</summary>
    public float GridStep { get; set; } = DefaultGridStep;

    /// <summary>状态变更事件（参数为新的编辑态）。</summary>
    public event Action<bool>? StateChanged;

    /// <summary>请求所有已注册浮层恢复默认位置。</summary>
    public event Action? ResetAllRequested;

    /// <summary>切换 HUD 布局编辑模式。</summary>
    public void Toggle() => SetActive(!IsActive);

    /// <summary>进入 HUD 布局编辑模式。</summary>
    public void Enter() => SetActive(true);

    /// <summary>退出 HUD 布局编辑模式并恢复锁定状态。</summary>
    public void Exit() => SetActive(false);

    /// <summary>显式设置编辑态，仅在发生变化时通知订阅者。</summary>
    public void SetActive(bool active)
    {
        if (IsActive == active)
            return;

        IsActive = active;
        StateChanged?.Invoke(active);
    }

    /// <summary>触发所有浮层重置到默认位置。</summary>
    public void RequestResetAll() => ResetAllRequested?.Invoke();

    /// <summary>纯函数：将坐标按当前网格步长吸附。</summary>
    public Vector2 Snap(Vector2 position, float scale = 1f)
    {
        if (!SnapToGrid)
            return position;

        var step = MathF.Max(4f, GridStep * MathF.Max(0.5f, scale));
        return new Vector2(
            MathF.Round(position.X / step) * step,
            MathF.Round(position.Y / step) * step);
    }
}
