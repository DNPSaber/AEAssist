using System.Collections.Generic;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.TankSupportBar;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>验证无会话时的录制、取消和按键边沿。</summary>
public sealed class TankSupportInputTests
{
    private static HostInputState Snapshot(params int[] keys) =>
        default(HostInputState) with { IsFocused = true, PressedKeys = new HashSet<int>(keys) };

    [Fact]
    public void RecordingConsumesModifiersAndBindsNextMainKeyWithoutSession()
    {
        var config = new Configuration();
        var input = new TankSupportBarInput(null!, config);
        Assert.False(input.BeginRecording(1));
        Assert.False(input.BeginRecording(9));
        Assert.True(input.BeginRecording(8));
        Assert.Equal(8, input.RecordingSlot);
        Assert.True(input.Process(Snapshot(0x11, 0xA0), false));
        Assert.True(input.IsRecording);
        var pressed = Snapshot(0x11, 49) with { Control = true };
        Assert.True(input.Process(pressed, false));
        Assert.False(input.IsRecording);
        Assert.Equal(new HotkeyChord(49, true, false, false), config.TankSupportBar.GetChord(6));
        Assert.False(input.Process(pressed, false));
    }

    [Fact]
    public void EscapeWinsOverOtherKeysAndPreservesBinding()
    {
        var config = new Configuration();
        var original = new HotkeyChord(50, false, false, true);
        config.TankSupportBar.SetBinding(0, original);
        var input = new TankSupportBarInput(null!, config);
        input.BeginRecording(2);
        Assert.True(input.Process(Snapshot(49, 0x1B), false));
        Assert.Equal(-1, input.RecordingSlot);
        Assert.Equal(original, config.TankSupportBar.GetChord(0));
    }

    [Fact]
    public void HeldKeysAndTypingDoNotCreateFreshEdges()
    {
        var config = new Configuration();
        var input = new TankSupportBarInput(null!, config);
        Assert.False(input.Process(Snapshot(49), false));
        input.BeginRecording(2);
        Assert.True(input.Process(Snapshot(49), false));
        Assert.True(input.IsRecording);
        Assert.False(input.Process(Snapshot(50) with { IsTyping = true }, false));
        Assert.True(input.Process(Snapshot(50), false));
        Assert.True(input.IsRecording);
        Assert.True(input.Process(Snapshot(), false));
        Assert.True(input.Process(Snapshot(50), false));
        Assert.Equal(50, config.TankSupportBar.GetChord(0).KeyCode);
        Assert.False(input.IsRecording);
    }

    [Fact]
    public void FirstRecordedFrameRebuildsHeldKeyBaseline()
    {
        var config = new Configuration();
        var input = new TankSupportBarInput(null!, config);
        Assert.False(input.Process(Snapshot(49), false));
        input.BeginRecording(2);

        // 上一段会话留下的按键集合不应把本帧按住的键误判成新边沿。
        Assert.True(input.Process(Snapshot(48), false));
        Assert.True(input.IsRecording);
        Assert.True(input.Process(Snapshot(), false));
        Assert.True(input.Process(Snapshot(48), false));
        Assert.Equal(48, config.TankSupportBar.GetChord(0).KeyCode);
        Assert.False(input.IsRecording);
    }

    [Fact]
    public void AcrAndSupportRecordingAreMutuallyExclusive()
    {
        var config = new Configuration();
        var capture = new AEAssist4.CombatRoutine.HotkeyCapture();
        var input = new TankSupportBarInput(null!, config, capture: capture);

        Assert.True(input.BeginRecording(2));
        capture.Begin("acr.hotkey");
        Assert.False(input.IsRecording);
        Assert.True(capture.IsRecording);

        Assert.True(input.BeginRecording(3));
        Assert.False(capture.IsRecording);
        Assert.Equal(3, input.RecordingSlot);
    }
}
