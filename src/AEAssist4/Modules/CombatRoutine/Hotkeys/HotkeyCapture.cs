using System;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Services;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 按键边沿的唯一采集点与热键录制状态：每帧接收 <see cref="DalamudKeyStateHotkeyInput"/> 的虚键码集合，
/// 计算"上一帧未按、本帧新按下"的边沿；主键与修饰键同帧同源采样，同一时刻仅录制一个热键。
/// </summary>
[Service]
public sealed class HotkeyCapture
{
    private const int Escape = 0x1B;
    private const long PanelLeaseMs = 2000;
    private readonly IClock _clock;
    private object? _recordingOwner;
    private Func<bool>? _recordingIsActive;
    private long _lastPanelPollMs;
    private bool _suppressNextInput;

    public HotkeyCapture(IClock? clock = null) => _clock = clock ?? new Clock();

    // 共享 Win32 修饰键虚键码（通用码 0x10-0x12 与左右分体码 0xA0-0xA5）。
    internal const int VkShift = 0x10;
    internal const int VkControl = 0x11;
    internal const int VkMenu = 0x12;
    internal const int VkLShift = 0xA0;
    internal const int VkRShift = 0xA1;
    internal const int VkLControl = 0xA2;
    internal const int VkRControl = 0xA3;
    internal const int VkLMenu = 0xA4;
    internal const int VkRMenu = 0xA5;

    // 上一帧按住的键。复用同一个集合：这条路径每帧都跑，不能每帧新建 HashSet。
    private readonly HashSet<int> _previous = [];

    // 本帧边沿（主键 + 同帧修饰键），取走即清，保证与 PressedKeys 同源不脱节。
    private HotkeyChord? _captured;

    /// <summary>正在录制的热键 key；没有在录制时为 null。</summary>
    public string? RecordingFor { get; private set; }

    /// <summary>是否正在录制。派生自 <see cref="RecordingFor"/>：两者不可能是两个答案。</summary>
    public bool IsRecording => RecordingFor is not null;

    // 原生热键页面只维护自己的可见性；自绘录制的可见性由轮询租约管理。
    internal bool IsPanelRecording => _recordingOwner is not null && IsRecording;

    /// <summary>开始录制任意热键时触发，供其它录制器互斥取消。</summary>
    public event Action? RecordingStarted;

    /// <summary>开始录制某个热键；已有边沿一并清掉。</summary>
    public void Begin(string key)
    {
        _recordingOwner = null;
        _recordingIsActive = null;
        RecordingFor = key;
        // 上一个录制会话留下的边沿不许漏进来：它发生在用户点按钮之前。
        _captured = null;
        RecordingStarted?.Invoke();
    }

    /// <summary>结束录制（取消或已写入都一样）。</summary>
    public void Cancel()
    {
        _suppressNextInput |= IsRecording;
        RecordingFor = null;
        _captured = null;
        _recordingOwner = null;
        _recordingIsActive = null;
    }

    // 自绘面板共享唯一录制器，不能取走原生页面或另一个面板的录制结果。
    internal bool IsOwnedBy(object owner) => ReferenceEquals(_recordingOwner, owner) && IsRecording;

    internal bool BeginPanel(string key, object owner, Func<bool> isActive)
    {
        ValidatePanelRecording();
        if (IsRecording && !IsOwnedBy(owner))
            return false;
        if (!IsOwnedBy(owner) || !string.Equals(RecordingFor, key, StringComparison.Ordinal))
            Begin(key);
        _recordingOwner = owner;
        _recordingIsActive = isActive;
        _lastPanelPollMs = _clock.ElapsedMs;
        return true;
    }

    internal bool PollPanel(object owner)
    {
        ValidatePanelRecording();
        if (!IsOwnedBy(owner))
            return false;
        _lastPanelPollMs = _clock.ElapsedMs;
        return true;
    }

    internal void CancelPanel(object owner)
    {
        if (IsOwnedBy(owner))
            Cancel();
    }

    // Draw 中先结束录制时，下一次统一输入采样仍须吞掉完成/取消帧。
    internal bool TakeDispatchSuppression()
    {
        var suppress = _suppressNextInput;
        _suppressNextInput = false;
        return suppress;
    }

    // 即使面板隐藏后不再 Draw/Poll，也由现有宿主输入循环释放录制态和会话引用。
    internal void ValidatePanelRecording()
    {
        if (_recordingOwner is not null &&
            (_clock.ElapsedMs - _lastPanelPollMs >= PanelLeaseMs || _recordingIsActive?.Invoke() != true))
            Cancel();
    }

    /// <summary>取走最近一次按下边沿的完整键位（主键 + 那一刻的修饰键），并清空。</summary>
    public HotkeyChord? TakeCapturedChord()
    {
        var chord = _captured;
        _captured = null;
        return chord;
    }

    /// <summary>采一帧"当前按住的键"，算出本帧的新按下键。每帧调一次（框架线程）。</summary>
    internal void Observe(IReadOnlySet<int> pressed, bool suppressCapture = false)
    {
        // 只有录制中且未处于文本输入时才留边沿：录制外的键留在字段里没有读者，
        // 而 `Begin` 之后第一次取会把它当成用户刚按下的键——那不是"录制"，是拿一个陈旧的值覆盖用户的键位。
        // 即使 suppressCapture 为 true，仍无条件更新 _previous，避免离开输入框时把按住的键误判为新边沿。
        if (!suppressCapture && RecordingFor is not null && pressed.Count > 0)
        {
            // 同一帧里有多个新键时 Esc 优先，其余取最后一个。
            int? edge = null;
            if (pressed is HashSet<int> pressedSet)
            {
                foreach (var key in pressedSet)
                {
                    if (_previous.Contains(key) || IsModifier(key))
                        continue;
                    if (edge != Escape)
                        edge = key;
                }
            }
            else
            {
                foreach (var key in pressed)
                {
                    // 上一帧就按住了：不是边沿。
                    if (_previous.Contains(key))
                        continue;
                    // 修饰键只是键位的一部分，不是主键。
                    if (IsModifier(key))
                        continue;
                    if (edge != Escape)
                        edge = key;
                }
            }

            if (edge is { } keyCode && _captured?.KeyCode != Escape)
                // 修饰键取**这一帧**的集合：与主键同一个来源、同一帧，所以不可能对不上。
                _captured = new HotkeyChord(keyCode, ControlHeld(pressed), ShiftHeld(pressed), AltHeld(pressed));
        }

        // 上一帧集合无条件更新（连清空一起，不分配）：这是上面第 3 条语义的落点。
        if (_previous.Count > 0)
            _previous.Clear();
        if (pressed.Count > 0)
        {
            if (pressed is HashSet<int> set)
            {
                foreach (var key in set)
                    _previous.Add(key);
            }
            else
            {
                _previous.UnionWith(pressed);
            }
        }
    }

    // 修饰键整族：通用码 VK_SHIFT/VK_CONTROL/VK_MENU 与左右分体码。
    internal static bool IsModifier(int keyCode) => keyCode is (>= VkShift and <= VkMenu) or (>= VkLShift and <= VkRMenu);

    // 与 DalamudKeyStateHotkeyInput 使用相同的 Win32 通用+左右分体修饰键码。
    private static bool ControlHeld(IReadOnlySet<int> pressed) => pressed.Contains(VkControl) || pressed.Contains(VkLControl) || pressed.Contains(VkRControl);

    // 0x10 = VK_SHIFT，0xA0/0xA1 = 左/右 Shift。
    private static bool ShiftHeld(IReadOnlySet<int> pressed) => pressed.Contains(VkShift) || pressed.Contains(VkLShift) || pressed.Contains(VkRShift);

    // 0x12 = VK_MENU，0xA4/0xA5 = 左/右 Alt（Win32 的命名里 Alt 叫 MENU）。
    private static bool AltHeld(IReadOnlySet<int> pressed) => pressed.Contains(VkMenu) || pressed.Contains(VkLMenu) || pressed.Contains(VkRMenu);
}
