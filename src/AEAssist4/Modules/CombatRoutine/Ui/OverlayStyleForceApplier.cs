using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Windows;

namespace AEAssist4.CombatRoutine.Ui;

// 宿主设置「刷新全部 ACR 外观配置」：遍历 RotationManager 当前已加载的每个 ACR 会话，
// 复用外观页那套 ResetStyle(默认值) 回填外观字段，再走会话自己的 ApplyOverlayLayout 落盘。
// 只覆盖外观，不碰每个 ACR 的窗格位置、显隐与独立面板弹出态；调用方须在框架线程。
[Service(typeof(IOverlayStyleForceApplier))]
internal sealed class OverlayStyleForceApplier : IOverlayStyleForceApplier
{
    private readonly RotationManager _rotationManager;

    public OverlayStyleForceApplier(RotationManager rotationManager)
    {
        _rotationManager = rotationManager;
    }

    public int ForceApplyAll(OverlayStyleDefaults defaults)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        var normalized = defaults.Normalize();
        var applied = 0;
        foreach (var rotation in _rotationManager.Snapshot.LoadedRotations)
            if (ApplyTo(rotation.Ui, normalized))
                applied++;
        return applied;
    }

    /// <summary>对单个会话回填默认外观：抽出纯应用路径便于会话级测试，走的是会话自己的落盘队列。</summary>
    internal static bool ApplyTo(IRotationUiSession ui, OverlayStyleDefaults normalized)
        => ui.ApplyOverlayLayout(OverlayLayoutEdit.ResetStyle(ui.OverlayLayout, normalized));
}
