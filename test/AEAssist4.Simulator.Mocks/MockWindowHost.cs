using AEAssist4.Framework.Windows;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace AEAssist4.Simulator.Mocks;

// `IWindowHost` 模拟实现：用裸 ImGui 绘制已开启窗口（替代依赖 Dalamud 内部服务容器而会在宿主外阻塞的 `WindowSystem`）。
// 对齐规则：`IsOpen` 为假时不画；宿主负责 `ImGui.Begin`/`End`，窗口 `Draw()` 仅绘内容；标题沿用 `Window.WindowName`。
// `PreDraw` / `PostDraw` 与真机一样在 `Begin` 之前、`End` 之后调用：窗口在这两个钩子里推入 / 释放主题，
// 不调用的话模拟器里看到的窗口样子就和游戏里不一样，截图核对会漏掉问题。
// 不模拟焦点管理、位置持久化、`DrawConditions` 与 ATK 事件抑制。
public sealed class MockWindowHost : IWindowHost
{
    private readonly List<Window> _windows = [];

    /// <summary>注册进来的窗口（注册顺序）。测试靠它断言"生产窗口是从同一条路径注册的"。</summary>
    public IReadOnlyList<Window> Windows => _windows;

    public void Add(Window window) => _windows.Add(window);

    public void RemoveAll() => _windows.Clear();

    public void Draw()
    {
        foreach (var window in _windows)
        {
            if (!window.IsOpen)
                continue;

            window.PreDraw();
            if (window.ForceMainWindow)
                ImGui.SetNextWindowViewport(ImGui.GetMainViewport().ID);
            if (window.SizeConstraints is { } constraints)
                ImGui.SetNextWindowSizeConstraints(constraints.MinimumSize, constraints.MaximumSize);

            // 用户点标题栏上的 X 时 ImGui 把 open 置假——与真机一样，关掉就是关掉。
            var open = true;
            if (ImGui.Begin(window.WindowName, ref open, ImGuiWindowFlags.NoCollapse))
                window.Draw();
            // `Begin` 返回 false（被裁剪等）仍然必须 `End`，否则 ImGui 的窗口栈错位。
            ImGui.End();
            window.PostDraw();
            window.IsOpen = open;
        }
    }
}
