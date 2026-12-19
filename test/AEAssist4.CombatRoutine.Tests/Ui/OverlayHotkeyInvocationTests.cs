using AEAssist4.CombatRoutine.Contracts;
using Xunit;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Framework.Windows;
using AEAssist4.Framework.Services;

namespace AEAssist4.CombatRoutine.Tests;

// 浮层热键点击路径与按键路径的等价性测试：`IRotationUiSession.InvokeHotkey` 与 `EvaluateHotkeys` 共用同一判定链与 1 秒保底状态。
// 同属 `[Collection("CoreLogger Dalamud sink")]` 以避免修改静态日志目标时与其他类并行冲突。
[Collection("CoreLogger Dalamud sink")]
public sealed class OverlayHotkeyInvocationTests
{
    // 未知键：没有任何声明，按不动。
    [Fact]
    public async Task AnUnknownKeyReturnsFalse()
    {
        using var directory = new TemporaryDirectory();
        var ui = new RotationUiService();
        await using var session = CreateSession(ui, directory.Path);
        ui.SetCurrent(session);
        Seed(session, nowMs: 1_000, inCombat: true);

        var fired = new List<HotkeyDispatch>();
        Assert.False(session.InvokeHotkey("no-such-hotkey", candidate => { fired.Add(candidate); return true; }));
        Assert.Empty(fired);
    }

    // 热键自己关掉了：与按键路径一样，按不出东西。
    [Fact]
    public async Task InvokingADisabledHotkeyDoesNothing()
    {
        using var directory = new TemporaryDirectory();
        var ui = new RotationUiService();
        await using var session = CreateSession(ui, directory.Path);
        ui.SetCurrent(session);
        Seed(session, nowMs: 1_000, inCombat: true);
        Assert.True(session.SetHotkey("fire", enabled: false, Chord()));

        var fired = new List<HotkeyDispatch>();
        Assert.False(session.InvokeHotkey("fire", candidate => { fired.Add(candidate); return true; }));
        Assert.Empty(fired);
    }

    // 仅战斗的热键在战斗外按不动——判据取"最后一帧战斗态"，与按键路径同一份事实。
    [Fact]
    public async Task InvokingRespectsCombatOnly()
    {
        using var directory = new TemporaryDirectory();
        var ui = new RotationUiService();
        await using var session = CreateSession(ui, directory.Path);
        ui.SetCurrent(session);
        Seed(session, nowMs: 1_000, inCombat: false);

        var fired = new List<HotkeyDispatch>();
        Assert.False(session.InvokeHotkey("fire", candidate => { fired.Add(candidate); return true; }));
        Assert.Empty(fired);

        // 同一会话、同一时刻，只把"最后一帧"换成战斗中：这次该派发。
        Seed(session, nowMs: 2_000, inCombat: true);
        Assert.True(session.InvokeHotkey("fire", candidate => { fired.Add(candidate); return true; }));
        Assert.Single(fired);
    }

    // 宿主暂停时按不动 —— 这条门与按键路径同一份状态（不是点击专用的第三条规则）。
    [Fact]
    public async Task InvokingWhilePausedDoesNothing()
    {
        using var directory = new TemporaryDirectory();
        var ui = new RotationUiService();
        await using var session = CreateSession(ui, directory.Path);
        ui.SetCurrent(session);
        Seed(session, nowMs: 1_000, inCombat: true, paused: true);

        var fired = new List<HotkeyDispatch>();
        Assert.False(session.InvokeHotkey("fire", candidate => { fired.Add(candidate); return true; }));
        Assert.Empty(fired);
    }

    // 停手时同样按不动。
    [Fact]
    public async Task InvokingWhileStoppedDoesNothing()
    {
        using var directory = new TemporaryDirectory();
        var ui = new RotationUiService();
        await using var session = CreateSession(ui, directory.Path);
        ui.SetCurrent(session);
        Seed(session, nowMs: 1_000, inCombat: true, stopped: true);

        var fired = new List<HotkeyDispatch>();
        Assert.False(session.InvokeHotkey("fire", candidate => { fired.Add(candidate); return true; }));
        Assert.Empty(fired);
    }

    // 宿主能力关着（整个循环未启用）时同样按不动。
    [Fact]
    public async Task InvokingWhileTheHostIsDisabledDoesNothing()
    {
        using var directory = new TemporaryDirectory();
        var ui = new RotationUiService();
        await using var session = CreateSession(ui, directory.Path);
        ui.SetCurrent(session);
        Seed(session, nowMs: 1_000, inCombat: true, hostEnabled: false);

        var fired = new List<HotkeyDispatch>();
        Assert.False(session.InvokeHotkey("fire", candidate => { fired.Add(candidate); return true; }));
        Assert.Empty(fired);
    }

    // 1 秒保底：连点两次只派发一次。计数来自 `MinRefireIntervalMs`（生产常量），不在这里另写一个数。
    [Fact]
    public async Task InvokingHonoursTheOneSecondFloor()
    {
        using var directory = new TemporaryDirectory();
        var ui = new RotationUiService();
        await using var session = CreateSession(ui, directory.Path);
        ui.SetCurrent(session);
        Seed(session, nowMs: 1_000, inCombat: true);

        var fired = new List<HotkeyDispatch>();
        Assert.True(session.InvokeHotkey("fire", candidate => { fired.Add(candidate); return true; }));

        // 同一时刻再点一次：被保底吃掉。
        Assert.False(session.InvokeHotkey("fire", candidate => { fired.Add(candidate); return true; }));
        // 还差 1ms 也不行。
        Seed(session, nowMs: 1_000 + RotationUiService.MinRefireIntervalMs - 1, inCombat: true);
        Assert.False(session.InvokeHotkey("fire", candidate => { fired.Add(candidate); return true; }));
        // 刚好到期就可以。
        Seed(session, nowMs: 1_000 + RotationUiService.MinRefireIntervalMs, inCombat: true);
        Assert.True(session.InvokeHotkey("fire", candidate => { fired.Add(candidate); return true; }));

        Assert.Equal(2, fired.Count);
    }

    // 两个入口共用同一份保底状态：先按一下（走 `EvaluateHotkeys`）再点一下，只算一次。
    // 这条钉的是"共用状态"而不是"两边各有一个 1 秒计时器"——后者在用户眼里就是"浮层会比键盘多响一次"。
    [Fact]
    public async Task InvokingAndPressingTheSameHotkeyShareTheFloor()
    {
        using var directory = new TemporaryDirectory();
        var ui = new RotationUiService();
        await using var session = CreateSession(ui, directory.Path);
        ui.SetCurrent(session);

        var fired = new List<HotkeyDispatch>();
        // 按一下：键位在 PressedKeys 里，边沿成立。
        Assert.True(session.EvaluateHotkeys(State(pressedKey: VirtualKeys.VK_J, inCombat: true, nowMs: 1_000),
            candidate => { fired.Add(candidate); return true; }));
        Assert.Single(fired);

        // 松手那一帧（同一时刻 +500ms）之后点一下：仍在 1 秒保底里，不许再派发。
        Assert.False(session.EvaluateHotkeys(State(inCombat: true, nowMs: 1_500), _ => true));
        Assert.False(session.InvokeHotkey("fire", candidate => { fired.Add(candidate); return true; }));
        Assert.Single(fired);
    }

    // 点击与按键共用同一份派发序列：逐字段比较类别 / 目标名 / 热键键 / 是否消费。
    [Fact]
    public async Task InvokingAndPressingProduceTheSameDispatchSequence()
    {
        using var pressedDirectory = new TemporaryDirectory();
        using var invokedDirectory = new TemporaryDirectory();
        var pressedUi = new RotationUiService();
        var invokedUi = new RotationUiService();
        await using var pressedSession = CreateSession(pressedUi, pressedDirectory.Path);
        await using var invokedSession = CreateSession(invokedUi, invokedDirectory.Path);
        pressedUi.SetCurrent(pressedSession);
        invokedUi.SetCurrent(invokedSession);

        var pressed = new List<HotkeyDispatch>();
        var invoked = new List<HotkeyDispatch>();
        Assert.True(pressedSession.EvaluateHotkeys(
            State(pressedKey: VirtualKeys.VK_J, inCombat: true, nowMs: 1_000),
            candidate => { pressed.Add(candidate); return true; }));
        Seed(invokedSession, nowMs: 1_000, inCombat: true);
        Assert.True(invokedSession.InvokeHotkey("fire", candidate => { invoked.Add(candidate); return true; }));

        Assert.Equal(pressed.Count, invoked.Count);
        Assert.Equal(pressed[0], invoked[0]);
    }

    // 声明的启用条件不满足时，点也按不动（与按键路径同一条 `DependenciesMatch`）。
    // 这里用"条件依赖一个值为 false 的开关"表达。
    [Fact]
    public async Task InvokingRespectsTheDeclaredConditions()
    {
        using var directory = new TemporaryDirectory();
        var ui = new RotationUiService();
        var definition = new RotationUi(
            [new("enabled", "enabled", UiControlKind.Toggle, SettingValue.FromBool(false))],
            [],
            [
                new("fire", "fire", Chord(), new(BindingKind.Command, "fire"), Priority: 0,
                    Conditions: [new("enabled", UiDependencyOperator.Equals, SettingValue.FromBool(true))])
            ]);
        await using var session = ui.CreateSession(new(new("package"), new("rotation")),
            PackageSessionKey.Create("invocation"), directory.Path, definition, new HashSet<string> { "fire" });
        ui.SetCurrent(session);
        Seed(session, nowMs: 1_000, inCombat: true);

        var fired = new List<HotkeyDispatch>();
        Assert.False(session.InvokeHotkey("fire", candidate => { fired.Add(candidate); return true; }));
        Assert.Empty(fired);

        // 把开关打开之后同一条热键就能点动了——这条反向断言防"永远返回 false"的实现。
        Assert.True(session.SetControl("enabled", SettingValue.FromBool(true)));
        Assert.True(session.InvokeHotkey("fire", candidate => { fired.Add(candidate); return true; }));
        Assert.Single(fired);
    }

    // 禁用热键：点击路径不派发、不点亮高亮框。
    [Fact]
    public async Task DisabledHotkeyClickNeitherDispatchesNorLightsUp()
    {
        using var directory = new TemporaryDirectory();
        var ui = new RotationUiService();
        await using var session = CreateSession(ui, directory.Path);
        ui.SetCurrent(session);
        Seed(session, nowMs: 1_000, inCombat: true);
        Assert.True(session.SetHotkey("fire", enabled: false, Chord()));

        var dispatcher = new RecordingDispatcher(BindingDispatchOutcome.Accepted);
        var renderer = NewRenderer(ui, dispatcher, new FakeClock(500));
        Assert.False(renderer.TryInvokeHotkey(session, HotkeyItem()));
        Assert.Equal(0, dispatcher.Calls);
        Assert.False(renderer.IsHotkeyActive("fire"));
    }

    // 派发被拒（如命令返回 false）：同样不点亮高亮框，避免被拒指令误闪。
    [Fact]
    public async Task RejectedHotkeyClickDoesNotLightUp()
    {
        using var directory = new TemporaryDirectory();
        var ui = new RotationUiService();
        await using var session = CreateSession(ui, directory.Path);
        ui.SetCurrent(session);
        Seed(session, nowMs: 1_000, inCombat: true);

        var dispatcher = new RecordingDispatcher(BindingDispatchOutcome.Rejected);
        var renderer = NewRenderer(ui, dispatcher, new FakeClock(500));
        Assert.False(renderer.TryInvokeHotkey(session, HotkeyItem()));
        Assert.Equal(1, dispatcher.Calls);
        Assert.False(renderer.IsHotkeyActive("fire"));
    }

    // 只有真正派发成功才点亮高亮框，并在 600ms 后熄灭。
    [Fact]
    public async Task AcceptedHotkeyClickLightsUpUntilThePulseExpires()
    {
        using var directory = new TemporaryDirectory();
        var ui = new RotationUiService();
        await using var session = CreateSession(ui, directory.Path);
        ui.SetCurrent(session);
        Seed(session, nowMs: 1_000, inCombat: true);

        var clock = new FakeClock(500);
        var dispatcher = new RecordingDispatcher(BindingDispatchOutcome.Accepted);
        var renderer = NewRenderer(ui, dispatcher, clock);
        Assert.True(renderer.TryInvokeHotkey(session, HotkeyItem()));
        Assert.Equal(1, dispatcher.Calls);
        Assert.True(renderer.IsHotkeyActive("fire"));
        clock.Advance(599);
        Assert.True(renderer.IsHotkeyActive("fire"));
        clock.Advance(1);
        Assert.False(renderer.IsHotkeyActive("fire"));
    }

    // ── 夹具 ─────────────────────────────────────────────────────

    private static RotationOverlayRenderer NewRenderer(RotationUiService ui, IBindingDispatcher dispatcher, FakeClock clock)
        => new(ui, dispatcher, clock, null!, null!, null!);

    private static RotationOverlayRenderer.OverlayItem HotkeyItem()
        => new("fire", OverlayItemRenderKind.Action, "fire", new Binding(BindingKind.Command, "fire"), isHotkey: true);

    private sealed class RecordingDispatcher(BindingDispatchOutcome outcome) : IBindingDispatcher
    {
        public int Calls { get; private set; }

        public BindingDispatchResult Dispatch(Binding binding, PackageSessionKey? sessionKey = null, string? invokerKey = null)
        {
            Calls++;
            return new(outcome);
        }
    }

    private sealed class FakeClock(long initialMs) : IClock
    {
        private long _elapsedMs = initialMs;
        public long ElapsedMs => _elapsedMs;
        public long ElapsedMicroseconds => _elapsedMs * 1_000L;
        public void Advance(long deltaMs) => _elapsedMs += deltaMs;
    }

    // 一条 Command 档热键（Ctrl+J）。Command 档不需要真命令名之外的声明。
    private static IReadOnlyList<RotationHotkey> Hotkeys() =>
    [
        new("fire", "fire", Chord(), new(BindingKind.Command, "fire"))
    ];

    private static HotkeyChord Chord() => new(VirtualKeys.VK_J, Control: true);

    private static IRotationUiSession CreateSession(RotationUiService ui, string path) => ui.CreateSession(
        new(new("package"), new("rotation")),
        PackageSessionKey.Create("invocation"),
        path,
        new RotationUi([], [], Hotkeys()),
        new HashSet<string> { "fire" });

    // 喂一帧"什么都没按"的输入：只为了把 `_lastInputMs` / `_lastInCombat` / 三条宿主门交给会话。
    // 点击路径刻意没有自己的时钟与战斗态（那会是第二个来源），它读的就是这里记下的最后一帧。
    private static void Seed(IRotationUiSession session, long nowMs, bool inCombat,
        bool paused = false, bool stopped = false, bool hostEnabled = true) =>
        session.EvaluateHotkeys(
            new HostInputState(IsFocused: true, IsTyping: false, IsPaused: paused, InCombat: inCombat,
                PressedKeys: new HashSet<int>(), Control: false, Shift: false, Alt: false,
                MonotonicMs: nowMs, IsEnabled: hostEnabled, IsStopped: stopped),
            static _ => false);

    private static HostInputState State(int? pressedKey = null, bool inCombat = true, long nowMs = 0) => new(
        IsFocused: true,
        IsTyping: false,
        IsPaused: false,
        InCombat: inCombat,
        PressedKeys: pressedKey is { } key ? new HashSet<int> { key } : new HashSet<int>(),
        Control: pressedKey == VirtualKeys.VK_J,
        Shift: false,
        Alt: false,
        MonotonicMs: nowMs);

}
