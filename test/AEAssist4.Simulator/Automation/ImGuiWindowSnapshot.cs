using System.Numerics;
using AEAssist4.ImGuiEx.Automation;

namespace AEAssist4.Simulator.Automation;

// ImGui 窗口实时状态快照：直接采自 ImGuiContext 内部窗体列表，供布局审计、窗口聚焦与针对性裁剪截图使用。
public sealed record ImGuiWindowSnapshot(
    // 完整窗口名称（含 ### 稳定 ID 后缀）。
    string Name,
    // 剥离 ##/### 后的显示标题。
    string Title,
    // 稳定后缀或名称标识。
    string StableId,
    // 窗口左上角屏幕坐标。
    Vector2 Pos,
    // 窗口外部尺寸。
    Vector2 Size,
    // 内容裁切矩形左上角。
    Vector2 InnerMin,
    // 内容可达的右下角（含父窗向下滚动可露出的部分）。
    Vector2 InnerMax,
    // 内容实际尺寸。
    Vector2 ContentSize,
    // 当前滚动位置。
    Vector2 Scroll,
    // 最大可滚动距离。
    Vector2 ScrollMax,
    // 本帧是否处于激活可见态（Active && !Hidden && !Collapsed）。
    bool Visible,
    // 是否折叠。
    bool Collapsed,
    // 是否为 ImGui 子窗口。
    bool IsChild,
    // 是否为弹出层。
    bool IsPopup,
    // Z 序索引（越高越靠前）。
    int ZOrder)
{
    /// <summary>转换为纯托管布局审计模型。</summary>
    public UiWindowAuditInfo ToAuditInfo()
        => new(Name, Pos, Size, InnerMin, InnerMax, ScrollMax, Visible, IsChild, IsPopup);
}
