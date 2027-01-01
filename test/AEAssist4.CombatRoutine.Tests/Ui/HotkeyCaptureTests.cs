using AEAssist4.CombatRoutine.Contracts;
using Xunit;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Framework.Windows;
using AEAssist4.Framework.Services;
using AEAssist4.TankSupportBar;

namespace AEAssist4.CombatRoutine.Tests;

// 按键边沿采集测试：仅主键按下帧产生单次边沿、修饰键不产出边沿但随键位记录、
// `TakeCapturedChord` 取走清空、录制期 `CombatRoutineHotkeys.Process` 不派发且退出后不误触发按住键。
public sealed class HotkeyCaptureTests
{
    [Fact]
    public void TheEdgeIsTheFrameTheKeyGoesDown()
    {
        var capture = new HotkeyCapture();
        capture.Begin("command");

        capture.Observe(Pressed(VirtualKeys.VK_J));
        Assert.Equal(new HotkeyChord(VirtualKeys.VK_J), capture.TakeCapturedChord());

        // 按住不放的第二帧没有边沿：界面上那个按钮背后绑的是"按下"，不是"按着"。
        capture.Observe(Pressed(VirtualKeys.VK_J));
        Assert.Null(capture.TakeCapturedChord());

        // 松开再按，才算新的一次。
        capture.Observe(Pressed());
        Assert.Null(capture.TakeCapturedChord());
        capture.Observe(Pressed(VirtualKeys.VK_J));
        Assert.Equal(new HotkeyChord(VirtualKeys.VK_J), capture.TakeCapturedChord());
    }

    // 通用码（0x10/0x11/0x12）与左右分体的码（0xA0-0xA5）都不是主键。
    [Theory]
    [InlineData(0x10)] // VK_SHIFT
    [InlineData(0x11)] // VK_CONTROL
    [InlineData(0x12)] // VK_MENU（Alt）
    [InlineData(0xA0)] // VK_LSHIFT
    [InlineData(0xA1)] // VK_RSHIFT
    [InlineData(0xA2)] // VK_LCONTROL
    [InlineData(0xA3)] // VK_RCONTROL
    [InlineData(0xA4)] // VK_LMENU
    [InlineData(0xA5)] // VK_RMENU
    public void ModifiersAloneAreNotAnEdge(int modifier)
    {
        var capture = new HotkeyCapture();
        capture.Begin("command");

        capture.Observe(Pressed(modifier));
        Assert.Null(capture.TakeCapturedChord());

        // 录制"只按修饰键"不算一次成功的录制：主键按下时才算。
        // 这里录到的是 "按修饰键 + J"，修饰键作为键位的一部分被带上（不是主键）。
        capture.Observe(Pressed(modifier, VirtualKeys.VK_J));
        Assert.Equal(expected: ModifierOf(modifier) with { KeyCode = VirtualKeys.VK_J }, capture.TakeCapturedChord());
    }

    [Fact]
    public void TheCapturedChordCarriesTheModifiersHeldOnTheEdgeFrame()
    {
        var capture = new HotkeyCapture();
        // 顺序不能反：`Begin` 会清掉录制开始之前的边沿（那个键是用户点按钮之前按下的），
        // 所以"边沿"必须发生在 `Begin` 之后。
        capture.Begin("command");

        capture.Observe(Pressed(0x11, VirtualKeys.VK_J));
        // 边沿之后 Ctrl 松开、J 还按着：不是新边沿，而且交回的仍是边沿那一帧的组合。
        // 这条同时钉住"记的是按下那一刻，不是取值那一刻"——取值的键盘状态已经变了。
        capture.Observe(Pressed(VirtualKeys.VK_J));

        Assert.Equal(new HotkeyChord(VirtualKeys.VK_J, Control: true), capture.TakeCapturedChord());

        // Shift/Alt 那一族（左右分体码）同样要带上。
        var second = new HotkeyCapture();
        second.Begin("command");
        second.Observe(Pressed(0xA0, 0xA4, VirtualKeys.VK_K));
        Assert.Equal(new HotkeyChord(VirtualKeys.VK_K, Shift: true, Alt: true), second.TakeCapturedChord());
    }

    [Fact]
    public void TakeConsumesOnlyTheLatest()
    {
        var capture = new HotkeyCapture();
        capture.Begin("command");

        capture.Observe(Pressed(VirtualKeys.VK_J));
        // 同一帧里只多按了一个 K：J 是上一帧就按住的，没有边沿；边沿只有 K。
        capture.Observe(Pressed(VirtualKeys.VK_J, VirtualKeys.VK_K));
        Assert.Equal(new HotkeyChord(VirtualKeys.VK_K), capture.TakeCapturedChord());

        // 取走即清空：同一个边沿不会被写两次。
        Assert.Null(capture.TakeCapturedChord());
    }

    [Fact]
    public async Task RecordingSuppressesDispatch()
    {
        var (ui, session, directory) = Session();
        using var _ = directory;
        await using var __ = session;

        var input = new RecordingInput();
        var dispatcher = new RecordingDispatcher();
        var capture = new HotkeyCapture();
        var hotkeys = new CombatRoutineHotkeys(ui, dispatcher, input, capture);
        ui.SetCurrent(session);

        input.State = State(VirtualKeys.VK_J);
        capture.Begin("command");
        hotkeys.Process(true, false, false, true, 1);

        // 一个键都不许派发：录制期间按下去的那一下不能真的打出动作。
        Assert.Equal(0, dispatcher.Dispatches);
        // 但边沿照采——录制的全部意义就在这里。
        Assert.Equal(new HotkeyChord(VirtualKeys.VK_J), capture.TakeCapturedChord());
        Assert.Equal(HotkeyGateReason.None, ui.LastGateDiagnosis.Reason);
        Assert.True(session.InvokeHotkey("command", static _ => true));
    }

    [Fact]
    public async Task TankSupportRecordingSuppressesOnlyKeyboardDispatch()
    {
        var (ui, session, directory) = Session();
        using var _ = directory;
        await using var __ = session;
        var input = new RecordingInput { State = State(VirtualKeys.VK_J) };
        var dispatcher = new RecordingDispatcher();
        var capture = new HotkeyCapture();
        using var tankInput = new TankSupportBarInput(null!, new(), capture: capture);
        var hotkeys = new CombatRoutineHotkeys(ui, dispatcher, input, capture, tankInput);
        ui.SetCurrent(session);
        Assert.True(tankInput.BeginRecording(2));

        hotkeys.Process(true, false, false, true, 1);

        Assert.Equal(0, dispatcher.Dispatches);
        Assert.Equal(HotkeyGateReason.None, ui.LastGateDiagnosis.Reason);
        Assert.True(session.InvokeHotkey("command", static _ => true));
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    public async Task RecordingPreservesRealHostGatesForClicks(bool enabled, bool paused, bool stopped)
    {
        var (ui, session, directory) = Session();
        using var _ = directory;
        await using var __ = session;
        var input = new RecordingInput { State = State(VirtualKeys.VK_J) };
        var dispatcher = new RecordingDispatcher();
        var capture = new HotkeyCapture();
        var hotkeys = new CombatRoutineHotkeys(ui, dispatcher, input, capture);
        ui.SetCurrent(session);
        capture.Begin("command");

        hotkeys.Process(enabled, paused, stopped, true, 1);

        Assert.Equal(0, dispatcher.Dispatches);
        Assert.False(session.InvokeHotkey("command", static _ => true));
    }

    [Fact]
    public async Task TheHeldSetKeepsBeingObservedWhileRecording()
    {
        // `Observe` 必须先于 `IsRecording` 判断执行，否则退出录制时仍按住的键会被误判为新按下。
        var (ui, session, directory) = Session();
        using var _ = directory;
        await using var __ = session;

        var input = new RecordingInput();
        var dispatcher = new RecordingDispatcher();
        var capture = new HotkeyCapture();
        var hotkeys = new CombatRoutineHotkeys(ui, dispatcher, input, capture);
        ui.SetCurrent(session);

        input.State = State(VirtualKeys.VK_J);
        capture.Begin("command");
        hotkeys.Process(true, false, false, true, 1);
        capture.TakeCapturedChord();

        // 退出录制，键还按着：不是新边沿，也不是一次新派发。
        capture.Cancel();
        hotkeys.Process(true, false, false, true, 2);
        Assert.Null(capture.TakeCapturedChord());
        Assert.Equal(0, dispatcher.Dispatches);

        // 松手再按才是新的一次。
        input.State = State();
        hotkeys.Process(true, false, false, true, 3);
        input.State = State(VirtualKeys.VK_J);
        hotkeys.Process(true, false, false, true, 4);
        Assert.Equal(1, dispatcher.Dispatches);
    }

    // 修饰键码 → 它对应的 HotkeyChord 布尔位（Theory 里用，九个码的期望值只写一处）。
    private static HotkeyChord ModifierOf(int modifier) => modifier switch
    {
        0x10 or 0xA0 or 0xA1 => new(0, Shift: true),
        0x11 or 0xA2 or 0xA3 => new(0, Control: true),
        _ => new(0, Alt: true),
    };

    private static (RotationUiService Ui, IRotationUiSession Session, TemporaryDirectory Directory) Session()
    {
        var directory = new TemporaryDirectory();
        var ui = new RotationUiService();
        var session = ui.CreateSession(
            new(new("package"), new("rotation")),
            PackageSessionKey.Create("capture"),
            directory.Path,
            new([], [], [new("command", "command", new(VirtualKeys.VK_J), new(BindingKind.Command, "command"))]),
            new HashSet<string> { "command" });
        return (ui, session, directory);
    }

    private static IReadOnlySet<int> Pressed(params int[] keys) => new HashSet<int>(keys);

    private static HostInputState State(int? pressedKey = null) => new(
        IsFocused: true,
        IsTyping: false,
        IsPaused: false,
        InCombat: true,
        PressedKeys: pressedKey is { } key ? Pressed(key) : Pressed(),
        Control: false,
        Shift: false,
        Alt: false);

}
