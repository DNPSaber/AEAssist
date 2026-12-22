using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;
using ContractExecutionResult = AEAssist4.CombatRoutine.Contracts.ActionExecutionResult;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Framework.Windows;
using AEAssist4.Framework.Services;

namespace AEAssist4.CombatRoutine.Tests;

// 设置预设测试：验证会话层校验与 `BindingDispatcher` / 热键的多项设置原子应用。
public sealed class SettingPresetTests
{
    [Fact]
    public async Task DispatchingAPresetWritesEverySettingItNames()
    {
        using var directory = new TemporaryDirectory();
        var definition = new RotationUi(
            [new("one", "one", UiControlKind.Toggle, SettingValue.FromBool(true)),
             new("two", "two", UiControlKind.Toggle, SettingValue.FromBool(true)),
             new("preset", "preset", UiControlKind.Button, Binding: new(BindingKind.Preset, "both-off"))],
            [],
            [],
            // 两条 mutation 各写一个开关，预设引用这两条。
            [new("one.off", "one", SettingValue.FromBool(false)), new("two.off", "two", SettingValue.FromBool(false))])
        {
            Presets = [new NamedSettingPreset("both-off", ["one.off", "two.off"])],
        };

        var service = new RotationUiService();
        var session = service.CreateSession(new(new("package"), new("rotation")),
            PackageSessionKey.Create("rotation"), directory.Path, definition, new HashSet<string>());
        try
        {
            Assert.True(session.ApplyPreset("both-off"));
            session.PublishFrame();
            Assert.False(session.Snapshot.Controls.Read("one", SettingValueKind.Bool).Value.Bool);
            Assert.False(session.Snapshot.Controls.Read("two", SettingValueKind.Bool).Value.Bool);
        }
        finally
        {
            session.Close();
            await session.DisposeAsync();
        }
    }

    [Fact]
    public void APresetNamingAnUnknownMutationIsRejectedAtCreateSession()
    {
        using var directory = new TemporaryDirectory();
        var service = new RotationUiService();
        var definition = new RotationUi(
            [new("one", "one", UiControlKind.Toggle, SettingValue.FromBool(true))],
            [],
            [])
        {
            Presets = [new NamedSettingPreset("bad", ["missing.mutation"])],
        };

        // 校验失败必须是 CreateSession 的原子拒绝，而不是运行时点了没反应。
        Assert.Throws<ArgumentException>(() => service.CreateSession(new(new("p"), new("r")),
            PackageSessionKey.Create("rotation"), directory.Path, definition, new HashSet<string>()));
    }

    // 热键也是预设的把手（"按钮/热键一键应用"）。这条单独钉派发类别：
    // `EvaluateHotkeys` 里那条 `_ => PriorityRequest` 会把预设键当成请求模板去查，
    // 查不到就直接抛 `InvalidOperationException`——按下去不是"没反应"，是把当帧打断。
    [Fact]
    public async Task APresetBoundHotkeyDispatchesAsAPresetAndAppliesIt()
    {
        using var directory = new TemporaryDirectory();
        var definition = new RotationUi(
            [new("one", "one", UiControlKind.Toggle, SettingValue.FromBool(true))],
            [],
            [new("hotkey.preset", "hotkey.preset", new(0x31, Control: true, Shift: true), new(BindingKind.Preset, "one-off"))],
            [new("one.off", "one", SettingValue.FromBool(false))])
        {
            Presets = [new NamedSettingPreset("one-off", ["one.off"])],
        };

        var service = new RotationUiService();
        var session = service.CreateSession(new(new("package"), new("rotation")),
            PackageSessionKey.Create("rotation"), directory.Path, definition, new HashSet<string>());
        try
        {
            // 战斗中、窗口有焦点、没在打字、没暂停：热键判定的其它门都放行，只剩"这一档怎么派发"。
            var input = new HostInputState(true, false, false, true, new HashSet<int> { 0x31 }, true, true, false);
            var dispatch = session.EvaluateHotkey(input);
            Assert.Equal(HotkeyDispatchKind.Preset, dispatch.Kind);
            Assert.Equal("one-off", dispatch.Name);

            Assert.True(session.ApplyPreset(dispatch.Name));
            session.PublishFrame();
            Assert.False(session.Snapshot.Controls.Read("one", SettingValueKind.Bool).Value.Bool);
        }
        finally
        {
            session.Close();
            await session.DisposeAsync();
        }
    }

    // 第二条兜底分支的正面钉子。`BindingDispatcher.Dispatch` 的 `_ => false` 漏了 Preset 时，
    // 按钮/热键只会显示"请求被拒绝"（界面上的一行字），不抛、不报错——所以判据必须走 dispatcher，
    // 只调 `session.ApplyPreset` 是看不出来的。
    [Fact]
    public async Task DispatchingAPresetThroughTheDispatcherWritesEverySettingItNames()
    {
        using var directory = new TemporaryDirectory();
        var ui = new RotationUiService();
        var definition = new RotationUi(
            [new("one", "one", UiControlKind.Toggle, SettingValue.FromBool(true)),
             new("two", "two", UiControlKind.Toggle, SettingValue.FromBool(true)),
             new("preset", "preset", UiControlKind.Button, Binding: new(BindingKind.Preset, "both-off"))],
            [],
            [],
            [new("one.off", "one", SettingValue.FromBool(false)), new("two.off", "two", SettingValue.FromBool(false))])
        {
            Presets = [new NamedSettingPreset("both-off", ["one.off", "two.off"])],
        };
        await using var session = ui.CreateSession(new(new("package"), new("rotation")),
            PackageSessionKey.Create("preset"), directory.Path, definition, new HashSet<string>());
        ui.SetCurrent(session);
        var dispatcher = new BindingDispatcher(new CombatRoutineStub(), ui);

        // 按钮派发的就是这一条：BindingKind.Preset + 预设键。
        Assert.True(dispatcher.Dispatch(new Binding(BindingKind.Preset, "both-off"), session.SessionKey).Accepted);
        session.PublishFrame();
        Assert.False(session.Snapshot.Controls.Read("one", SettingValueKind.Bool).Value.Bool);
        Assert.False(session.Snapshot.Controls.Read("two", SettingValueKind.Bool).Value.Bool);
        // 未声明的预设键被拒，且不改任何值。
        Assert.False(dispatcher.Dispatch(new Binding(BindingKind.Preset, "no.such.preset"), session.SessionKey).Accepted);
    }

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
