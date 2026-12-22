using AEAssist4.CombatRoutine.Contracts;
using Xunit;
using ContractExecutionResult = AEAssist4.CombatRoutine.Contracts.ActionExecutionResult;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Framework.Windows;
using AEAssist4.Framework.Services;

namespace AEAssist4.CombatRoutine.Tests;

// 热键通道：只捕获一次输入、焦点与按住和弦的抑制、拒绝后继续、mutation 绑定写设置。
public sealed class CombatRoutineHotkeysTests
{
    [Fact]
    public async Task CapturesInputOnceAndSuppressesFocusTypingAndHeldReloadChord()
    {
        using var directory = new TemporaryDirectory();
        var ui = new RotationUiService();
        var input = new RecordingInput();
        var dispatcher = new RecordingDispatcher();
        var combat = new CombatRoutineStub();
        var hotkeys = new CombatRoutineHotkeys(ui, dispatcher, input, new HotkeyCapture());
        await using var first = CreateSession(ui, directory.Path);
        ui.SetCurrent(first);

        input.State = State(65, focused: false);
        hotkeys.Process(true, false, false, true, 1);
        input.State = State(65, typing: true);
        hotkeys.Process(true, false, false, true, 2);
        input.State = State();
        hotkeys.Process(true, false, false, true, 3);
        input.State = State(65);
        hotkeys.Process(true, false, false, true, 4);

        Assert.Equal(4, input.Captures);
        Assert.Equal(1, dispatcher.Dispatches);

        await using var reloaded = CreateSession(ui, directory.Path);
        ui.SetCurrent(reloaded);
        input.State = State();
        hotkeys.Process(true, false, false, true, 4);
        input.State = State(65);
        hotkeys.Process(true, false, false, true, 5);

        Assert.Equal(2, dispatcher.Dispatches);
    }

    [Fact]
    public async Task RejectedConsumeOnAcceptedCandidateContinuesDeterministically()
    {
        using var directory = new TemporaryDirectory();
        var ui = new RotationUiService();
        await using var session = ui.CreateSession(new(new("package"), new("rotation")), PackageSessionKey.Create("hotkeys"), directory.Path,
            new([], [], [
                new("first", "first", new(65), new(BindingKind.Command, "first"), Priority: 10),
                new("second", "second", new(65), new(BindingKind.Command, "second"), Priority: 0)]),
            new HashSet<string> { "first", "second" });
        var attempted = new List<string>();

        Assert.True(session.EvaluateHotkeys(State(65), candidate => { attempted.Add(candidate.Name); return candidate.Name == "second"; }));
        Assert.Equal(["first", "second"], attempted);
    }

    [Fact]
    public async Task MutationBindingWritesTheDeclaredSettingThroughTheDispatcher()
    {
        // 绑到 mutation 的热键/按钮就是"外部设置一种偏好"的声明式形态：派发即写值，
        // ACR 下一帧读设置后自己决定行为。写值走的是与时间轴 SettingMutationAction 同一条 ApplyMutation。
        using var directory = new TemporaryDirectory();
        var ui = new RotationUiService();
        var definition = new RotationUi([], [new("songs", "songs", UiControlKind.OrderedUniqueList, SettingValue.FromOrderedUniqueList(["wanderer", "mage", "army"]), [new("wanderer", "wanderer"), new("mage", "mage"), new("army", "army")], Capacity: 3)], [], [new("songs.reverse", "songs", SettingValue.FromOrderedUniqueList(["army", "mage", "wanderer"]))]);
        await using var session = ui.CreateSession(new(new("package"), new("rotation")), PackageSessionKey.Create("mutation"), directory.Path, definition, new HashSet<string>());
        ui.SetCurrent(session);
        var dispatcher = new BindingDispatcher(new CombatRoutineStub(), ui);

        Assert.True(dispatcher.Dispatch(new Binding(BindingKind.Mutation, "songs.reverse"), session.SessionKey).Accepted);
        // 设置改动按帧发布：派发这一帧还读不到，PublishFrame 之后才是新值。
        Assert.Equal(["wanderer", "mage", "army"], session.ContractSettings["songs"].Items);
        session.PublishFrame();
        Assert.Equal(["army", "mage", "wanderer"], session.ContractSettings["songs"].Items);
        // 未声明的 mutation key 被拒，不改任何值。
        Assert.False(dispatcher.Dispatch(new Binding(BindingKind.Mutation, "no.such.mutation"), session.SessionKey).Accepted);
        Assert.Equal(["army", "mage", "wanderer"], session.ContractSettings["songs"].Items);
    }

    private static IRotationUiSession CreateSession(RotationUiService ui, string path) => ui.CreateSession(
        new(new("package"), new("rotation")),
        PackageSessionKey.Create("hotkeys"),
        path,
        new([], [], [new("command", "command", new(65), new(BindingKind.Command, "command"))]),
        new HashSet<string> { "command" });

    private static HostInputState State(int? pressedKey = null, bool focused = true, bool typing = false) => new(
        focused,
        typing,
        false,
        true,
        pressedKey is { } key ? new HashSet<int> { key } : new HashSet<int>(),
        false,
        false,
        false);

    private sealed class CombatRoutineStub : ICombatRoutineService
    {
        public bool IsEnabled { get; set; } = true;
        public bool IsPaused { get; set; }
        public bool IsStopped { get; set; }
        public bool IsAutoMitigationEnabled { get; set; }
        public bool IsAutoPotionEnabled { get; set; }
        public bool IsBurstEnabled { get; set; } = true;
        public bool IsAoeEnabled { get; set; } = true;
        public bool IsAutoInterruptEnabled { get; set; } = true;
        public bool IsProactiveAttackEnabled { get; set; }
        public CombatDutyMode DutyMode { get; set; }
        public CombatRoutineSnapshot Snapshot => throw new NotSupportedException();
        public ContractExecutionResult RequestSprint(string source = "ui-sprint") => throw new NotSupportedException();
        public bool InvokeNamedCommand(string name, string? invokerKey = null) => throw new NotSupportedException();
    }

}
