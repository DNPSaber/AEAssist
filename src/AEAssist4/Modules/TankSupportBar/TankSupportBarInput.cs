using System.Collections.Generic;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Services;
using Dalamud.Plugin;

namespace AEAssist4.TankSupportBar;

/// <summary>复用宿主输入快照，处理支援栏录制和按下边沿。</summary>
[Service]
public sealed class TankSupportBarInput : IDisposable
{
    private const int Escape = 0x1B;
    private readonly TankSupportBarService _bar;
    private readonly Configuration _configuration;
    private readonly IDalamudPluginInterface? _pluginInterface;
    private readonly HotkeyCapture? _capture;
    private readonly HashSet<int> _previous = [];
    private int _recordingSlot = -1;
    private bool _recordingBaselinePending;

    public TankSupportBarInput(TankSupportBarService bar, Configuration configuration,
        IDalamudPluginInterface? pluginInterface = null, HotkeyCapture? capture = null)
    {
        _bar = bar;
        _configuration = configuration;
        _pluginInterface = pluginInterface;
        _capture = capture;
        if (_capture is not null)
            _capture.RecordingStarted += CancelRecording;
    }

    public bool IsRecording => _recordingSlot >= 0;
    public int RecordingSlot => _recordingSlot;

    public bool BeginRecording(byte slot)
    {
        if (slot < TankSupportBarSettings.FirstSlot ||
            slot >= TankSupportBarSettings.FirstSlot + TankSupportBarSettings.SlotCount)
            return false;

        // 另一套录制器正在等按键时先取消它，避免同一按键被两边同时录取。
        if (_capture?.IsRecording == true)
            _capture.Cancel();

        // 无会话时没有逐帧刷新按键集合，首帧先按当前按键集合重建基线。
        _recordingSlot = slot;
        _recordingBaselinePending = true;
        return true;
    }

    public void CancelRecording()
    {
        _recordingSlot = -1;
        _recordingBaselinePending = false;
    }

    public bool Process(HostInputState input, bool allowDispatch)
    {
        if (_recordingBaselinePending)
        {
            _recordingBaselinePending = false;
            _previous.Clear();
            _previous.UnionWith(input.PressedKeys);
            if (input.IsTyping)
                return false;

            // 首帧只重建基线；Esc 是明确的取消动作，不受旧按住集合影响。
            if (IsRecording && input.PressedKeys.Contains(Escape))
            {
                CancelRecording();
                return true;
            }

            return IsRecording;
        }

        var settings = _configuration.TankSupportBar;
        var key = 0;
        var index = -1;
        foreach (var pressed in input.PressedKeys)
        {
            if (_previous.Contains(pressed) || !TankSupportSlotBinding.IsMainKey(pressed))
                continue;

            if (IsRecording)
            {
                if (key == 0 || pressed == Escape || (key != Escape && pressed < key))
                    key = pressed;
            }
            else if (allowDispatch && settings.Enabled)
            {
                // 同帧还有其它按键时，优先选择命中的最靠前槽位。
                var match = settings.SlotIndexOf(pressed, input.Control, input.Shift, input.Alt);
                if (match >= 0 && (index < 0 || match < index))
                    index = match;
            }
        }

        _previous.Clear();
        _previous.UnionWith(input.PressedKeys);
        if (input.IsTyping)
            return false;

        if (IsRecording)
        {
            if (key == Escape)
                CancelRecording();
            else if (key != 0)
            {
                settings.SetBinding(_recordingSlot - TankSupportBarSettings.FirstSlot,
                    new HotkeyChord(key, input.Control, input.Shift, input.Alt));
                CancelRecording();
                if (_pluginInterface is not null)
                    _configuration.Save(_pluginInterface);
            }

            return true;
        }

        if (index < 0 || !_bar.IsBarActive)
            return false;

        _bar.TryActivate((byte)(index + TankSupportBarSettings.FirstSlot));
        return true;
    }

    /// <summary>取消订阅录制互斥事件。</summary>
    public void Dispose()
    {
        if (_capture is not null)
            _capture.RecordingStarted -= CancelRecording;
    }
}
