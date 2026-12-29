using System.Runtime.InteropServices;
using AEAssist4.ImGuiEx.Automation;
using Dalamud.Bindings.ImGui;

namespace AEAssist4.ImGuiEx.Primitives;

/// <summary>
/// 鼠标的两件小事：可点的东西上换成手形光标；以及"这一帧有没有在任何地方按下鼠标"。
/// 后者不能只问 ImGui：游戏里 Dalamud 只在鼠标压着插件窗口时才把按键交给 ImGui，点在游戏画面上的那一下 ImGui 根本收不到，
/// 所以"点别处就收起"的面板还要直接问系统鼠标键的状态。
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("AEAssist4", "AEAS0011", Justification = "UI-thread-only per-frame mouse button edge tracking and native click flag.")]
public static class UiMouse
{
    private const int VkLeftButton = 0x01;
    private const int VkRightButton = 0x02;
    private static readonly uint CurrentProcessId = (uint)Environment.ProcessId;

    private static int _polledFrame = int.MinValue;
    private static bool _wasDown;
    private static bool _clicked;

    /// <summary>
    /// 是否直接读系统鼠标键。只有真正跑在游戏里才打开；模拟器与界面自动化里保持关闭（那里的点击全部经过 ImGui，
    /// 读真实鼠标反而会被测试机上的无关点击干扰）。
    /// </summary>
    public static bool NativeClicksEnabled { get; set; }

    /// <summary>鼠标停在可点的控件上时调用：换成手形光标，一眼看出这里能点。</summary>
    public static void Hand() => ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);

    /// <summary>
    /// 这一帧有没有按下鼠标左键或右键——不管按在插件窗口上还是游戏画面上。
    /// 要连续每帧调用才能认出"刚按下"；隔了几帧没调用后的第一次只记录状态，不算点击。
    /// </summary>
    public static bool ClickedAnywhere()
    {
        var nativeActive = NativeClicksEnabled && !UiAutomationProbe.Enabled && OperatingSystem.IsWindows();
        if (ImGui.IsMouseClicked(ImGuiMouseButton.Left) || ImGui.IsMouseClicked(ImGuiMouseButton.Right))
        {
            if (nativeActive)
            {
                _polledFrame = ImGui.GetFrameCount();
                _wasDown = true;
                _clicked = true;
            }
            return true;
        }
        if (!nativeActive)
            return false;

        var frame = ImGui.GetFrameCount();
        if (frame == _polledFrame)
            return _clicked;

        // 无按键帧（95%+）直接短路，跳过前景窗口与进程归属 Win32 查询。
        var down = (IsDown(VkLeftButton) || IsDown(VkRightButton)) && IsOwnWindowInFront();
        // 无符号帧差：上下文重置导致 FrameCount 回绕或归零时不会误判为连续帧。
        var framesSinceLast = (uint)(frame - _polledFrame);
        _clicked = IsPressEdge(down, _wasDown, framesSinceLast == 1u ? 1 : 0);
        _wasDown = down;
        _polledFrame = frame;
        return _clicked;
    }

    /// <summary>纯函数：上一帧没按、这一帧按着，并且上一帧确实采过样，才算"刚按下"。</summary>
    public static bool IsPressEdge(bool down, bool wasDown, int framesSinceLastPoll)
        => down && !wasDown && framesSinceLastPoll == 1;

    /// <summary>重置静态采样状态（供测试或上下文重建时调用）。</summary>
    internal static void ResetState()
    {
        _polledFrame = int.MinValue;
        _wasDown = false;
        _clicked = false;
    }

    private static bool IsDown(int virtualKey) => (GetAsyncKeyState(virtualKey) & 0x8000) != 0;

    // 只认本进程窗口在最前面时的按键：切到别的程序里点鼠标不该把游戏里的面板收起来。
    private static bool IsOwnWindowInFront()
    {
        var window = GetForegroundWindow();
        if (window == nint.Zero)
            return false;
        _ = GetWindowThreadProcessId(window, out var processId);
        return processId == CurrentProcessId;
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint processId);
}