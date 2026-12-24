using AEAssist4.Framework.Di;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Plugin.Services;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Framework.Windows;
using AEAssist4.Framework.Services;

namespace AEAssist4.CombatRoutine;

// 从 Dalamud IKeyState 捕获热键输入（全仓唯一键盘读取入口）：直接采样 Win32 虚键码，与作者声明对齐。
[Service(typeof(ICombatHotkeyInput))]
public sealed class DalamudKeyStateHotkeyInput(IKeyState keys) : ICombatHotkeyInput
{
    // 每帧复用同一个集合与有效虚键表：热键采样在框架线程的每帧路径上，避免每帧分配集合或枚举器。
    private readonly HashSet<int> _pressedKeys = [];
    private VirtualKey[]? _validKeys;

    public HostInputState Capture(bool isPaused, bool inCombat)
    {
        // WantTextInput 仅表示 ImGui 文本输入框激活（不可用 WantCaptureKeyboard，否则主窗弹出时会拦截全部热键）。
        var isTyping = ImGui.GetIO().WantTextInput;
        var validKeys = _validKeys ??= [.. keys.GetValidVirtualKeys()];
        return CaptureCore(keys, validKeys, _pressedKeys, isTyping, isPaused, inCombat);
    }

    // `Capture` 去掉 ImGui 之后剩下的部分：抽成纯函数，无头测试才能直接驱动整条采样链
    // （没有 ImGui context 时 `ImGui.GetIO()` 是进程级访问违例，连 catch 都走不到）。
    public static HostInputState CaptureCore(IKeyState keys, HashSet<int> pressedKeys, bool isTyping, bool isPaused, bool inCombat)
    {
        CollectPressedKeys(keys, pressedKeys);
        return BuildState(keys, pressedKeys, isTyping, isPaused, inCombat);
    }

    private static HostInputState CaptureCore(IKeyState keys, VirtualKey[] validKeys, HashSet<int> pressedKeys, bool isTyping, bool isPaused, bool inCombat)
    {
        CollectPressedKeys(keys, validKeys, pressedKeys);
        return BuildState(keys, pressedKeys, isTyping, isPaused, inCombat);
    }

    private static HostInputState BuildState(IKeyState keys, HashSet<int> pressedKeys, bool isTyping, bool isPaused, bool inCombat) => new(
        // 恒真，且这是**修正**而不是权宜：宿主是游戏插件的进程内窗口，后台窗口收不到键盘消息，
        // 所以"某个键按下了"这个事实本身就已经证明了当时是前台。焦点门没有第三态可表达，
        // 而它错一次的代价是所有热键静默失效。
        IsFocused: true,
        IsTyping: isTyping,
        IsPaused: isPaused,
        InCombat: inCombat,
        PressedKeys: pressedKeys,
        // 三个修饰键也一律取自这台键盘：`io.KeyCtrl` 那一路是第二个来源，
        // 两个来源在录制（按下什么）与派发（匹配什么）之间迟早给出不同答案。
        Control: CtrlHeld(keys),
        Shift: ShiftHeld(keys),
        Alt: AltHeld(keys));

    // 采样循环的语义只有一句："虚键码 → 按住"，不做任何过滤。
    // 修饰键也在集合里——它们是"按住的键"，而"这次按键算不算某条热键"是下游
    // `MatchesHeld` 的判据（键位命中且三个修饰键位相等），在采集层过滤会让两处各自维护一份规则。
    public static void CollectPressedKeys(IKeyState keys, HashSet<int> target)
    {
        target.Clear();
        // 手写 foreach，不用 LINQ：这条循环每帧都跑，而 `GetValidVirtualKeys()` 每次调用都返回一份新枚举。
        foreach (var key in keys.GetValidVirtualKeys())
        {
            if (keys[key])
                target.Add((int)key);
        }
    }

    private static void CollectPressedKeys(IKeyState keys, VirtualKey[] validKeys, HashSet<int> target)
    {
        target.Clear();
        for (var index = 0; index < validKeys.Length; index++)
        {
            var key = validKeys[index];
            if (keys[key])
                target.Add((int)key);
        }
    }

    // 左右两侧任一都算按住；与 HotkeyCapture 共用同一组 Win32 修饰键虚键码常量。
    private static bool CtrlHeld(IKeyState keys) => keys[(VirtualKey)HotkeyCapture.VkControl] || keys[(VirtualKey)HotkeyCapture.VkLControl] || keys[(VirtualKey)HotkeyCapture.VkRControl];

    private static bool ShiftHeld(IKeyState keys) => keys[(VirtualKey)HotkeyCapture.VkShift] || keys[(VirtualKey)HotkeyCapture.VkLShift] || keys[(VirtualKey)HotkeyCapture.VkRShift];

    // Alt 在老 Win32 命名里叫 `MENU`。
    private static bool AltHeld(IKeyState keys) => keys[(VirtualKey)HotkeyCapture.VkMenu] || keys[(VirtualKey)HotkeyCapture.VkLMenu] || keys[(VirtualKey)HotkeyCapture.VkRMenu];
}
