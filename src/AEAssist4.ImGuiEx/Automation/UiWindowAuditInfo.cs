using System.Numerics;

namespace AEAssist4.ImGuiEx.Automation;

/// <summary>
/// 用于布局审计的窗口几何只读信息（与 ImGui 原生指针解耦，可在纯单元测试中直接构造）。
/// </summary>
public sealed record UiWindowAuditInfo(
    // ImGui 窗口原始名称（含 ### 稳定后缀）。
    string Name,
    // 窗口左上角屏幕坐标。
    Vector2 Pos,
    // 窗口外部宽高。
    Vector2 Size,
    // 窗口内部内容裁切矩形左上角。
    Vector2 InnerMin,
    // 窗口内部内容可达的右下角（含父窗向下滚动可露出的部分）。
    Vector2 InnerMax,
    // 当前横向与纵向最大可滚动范围。
    Vector2 ScrollMax,
    // 窗口本帧是否活跃可见。
    bool Visible,
    // 是否为子窗口（ChildWindow）。
    bool IsChild,
    // 是否为弹出层（Popup）。
    bool IsPopup);
