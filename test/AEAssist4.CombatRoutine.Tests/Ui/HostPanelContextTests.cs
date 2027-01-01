using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Mechanics;
using Dalamud.Plugin;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 通过三种作者绘制上下文验证空能力兼容、实际宿主读写及退出绘制后的权限撤销。
public sealed class HostPanelContextTests
{
    [Fact]
    public void ExistingContextAndControlImplementationsKeepUnavailableDefaults()
    {
        ICustomUiTabContext[] contexts =
        [
            new LegacyContext(),
            new CustomUiTabContext(),
            new AcrPanelContext(false),
            new AcrPanelContext(true),
        ];
        foreach (var context in contexts)
        {
            Assert.False(context.HotkeyBindings.IsAvailable);
            Assert.Empty(context.HotkeyBindings.GetSnapshot());
            Assert.Equal(HostSettingWriteOutcome.Unavailable, context.HotkeyBindings.Set("key", true, new(0x4A)).Outcome);
            Assert.Equal(HostSettingWriteOutcome.Unavailable, context.HotkeyBindings.Clear("key").Outcome);
            Assert.Equal(HostSettingWriteOutcome.Unavailable, context.HotkeyBindings.Reset("key").Outcome);
            Assert.Equal(HostSettingWriteOutcome.Unavailable, context.HotkeyBindings.BeginCapture("key").Outcome);
            Assert.Equal(HostHotkeyCaptureState.Idle, context.HotkeyBindings.PollCapture().State);
            Assert.Null(context.HotkeyBindings.RecordingFor);
            context.HotkeyBindings.CancelCapture();
            Assert.False(context.MechanicsControls.IsAvailable);
            Assert.Empty(context.MechanicsControls.GetConfig());
            Assert.Empty(context.MechanicsControls.GetState());
            Assert.Equal(HostSettingWriteOutcome.Unavailable, context.MechanicsControls.SetConfig("{}").Outcome);
        }

        IHostCombatControls controls = new LegacyControls();
        Assert.Equal(HostSettingWriteOutcome.Unavailable, controls.SetEnabled(true).Outcome);
        Assert.Equal(HostSettingWriteOutcome.Unavailable, controls.SetPaused(false).Outcome);
        Assert.Equal(HostSettingWriteOutcome.Unavailable, controls.SetStopped(false).Outcome);
    }

    [Theory]
    [InlineData("tab")]
    [InlineData("embedded")]
    [InlineData("popped-out")]
    public async Task ContextWritesReachNativeServicesAndBecomeInactiveAfterDraw(string surface)
    {
        var directory = Path.Combine(Path.GetTempPath(), "aeassist-panel-context", Guid.NewGuid().ToString("N"));
        try
        {
            var identity = new RotationIdentity(new("context-test"), new("bard"));
            var key = PackageSessionKey.Create("context-test");
            var ui = new RotationUiService();
            await using var session = ui.CreateSession(identity, key, directory,
                new RotationUi([], [], [new("command", "command.label", new(0x4A), new(BindingKind.Command, "command"))]),
                new HashSet<string>(["command"], StringComparer.Ordinal));
            ui.SetCurrent(session);
            var config = new Configuration();
            var plugins = DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) => DispatchProxyStub.Default(method.ReturnType));
            var mechanics = new MechanicsControlService(plugins, config);
            var enabled = false;
            var service = DispatchProxyStub.Create<ICombatRoutineService>((method, args) =>
            {
                if (method.Name == "set_IsEnabled")
                    enabled = (bool)args![0]!;
                return method.Name == "get_IsEnabled" ? enabled : DispatchProxyStub.Default(method.ReturnType);
            });
            var run = new HostCombatControlsFacade(service, ui);
            var bindings = new HostHotkeyBindingsFacade(ui, new HotkeyCapture());
            var mechanism = new HostMechanicsControlsFacade(mechanics, ui);
            ICustomUiTabContext context = surface == "tab"
                ? new CustomUiTabContext(run, bindings, mechanism)
                : new AcrPanelContext(surface == "popped-out", run, bindings, mechanism);

            // 异常退出也必须归还三项能力，且宿主原有状态保留已经接受的写入。
            Action drawWithFault = () =>
            {
                using var runScope = run.BeginScope(key, identity.ToString());
                using var bindingScope = bindings.BeginScope(key, identity.ToString());
                using var mechanicsScope = mechanism.BeginScope(key, identity.ToString());
                Assert.True(context.HostControls.SetEnabled(true).Accepted);
                Assert.True(context.HostControls.RunState.IsEnabled);
                Assert.True(context.HotkeyBindings.Set("command", false, new(0x4B, Control: true)).Accepted);
                Assert.Equal(new HotkeyChord(0x4B, Control: true), Assert.Single(context.HotkeyBindings.GetSnapshot()).Chord);
                Assert.True(context.MechanicsControls.SetConfig("""{"enabled":true}""").Accepted);
                using var state = JsonDocument.Parse(context.MechanicsControls.GetConfig());
                Assert.True(state.RootElement.GetProperty("enabled").GetBoolean());
                throw new InvalidOperationException("draw-fault");
            };
            Assert.Throws<InvalidOperationException>(drawWithFault);

            Assert.True(enabled);
            Assert.True(config.Mechanics.Enabled);
            Assert.Equal((false, new HotkeyChord(0x4B, Control: true)), session.ReadHotkey("command"));
            Assert.Equal(HostSettingWriteOutcome.SessionInactive, context.HostControls.SetEnabled(false).Outcome);
            Assert.Equal(HostSettingWriteOutcome.SessionInactive, context.HotkeyBindings.Clear("command").Outcome);
            Assert.Equal(HostSettingWriteOutcome.SessionInactive, context.MechanicsControls.SetConfig("""{"enabled":false}""").Outcome);
            Assert.Empty(context.HotkeyBindings.GetSnapshot());
            Assert.Empty(context.MechanicsControls.GetState());
            if (context is IAcrPanelContext panel)
                Assert.Equal(surface == "popped-out", panel.IsPoppedOut);
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task HiddenPoppedOutPanelCannotLendItsCaptureToAnotherVisiblePanel()
    {
        var directory = Path.Combine(Path.GetTempPath(), "aeassist-panel-capture", Guid.NewGuid().ToString("N"));
        try
        {
            var identity = new RotationIdentity(new("context-test"), new("bard"));
            var key = PackageSessionKey.Create("two-panels");
            var ui = new RotationUiService();
            await using var session = ui.CreateSession(identity, key, directory,
                new RotationUi([], [], [new("command", "command.label", new(0x4A), new(BindingKind.Command, "command"))]),
                new HashSet<string>(["command"], StringComparer.Ordinal));
            ui.SetCurrent(session);
            var capture = new HotkeyCapture();
            Action<string, IAcrPanelContext> draw = (_, _) => { };
            var host = DispatchProxyStub.Create<IRotationCallbackHost>((method, args) =>
            {
                if (method.Name == nameof(IRotationCallbackHost.DrawStandalonePanel))
                    draw((string)args![0]!, (IAcrPanelContext)args[1]!);
                return DispatchProxyStub.Default(method.ReturnType);
            });
            var rotation = new LoadedRotation("test", string.Empty, host, session, identity, key);
            using var renderer = new RotationOverlayRenderer(ui, null!, null!, null!, null!, null!, hotkeyCapture: capture);

            draw = (panelKey, context) =>
            {
                Assert.Equal("panel-a", panelKey);
                Assert.True(context.IsPoppedOut);
                Assert.True(context.HotkeyBindings.BeginCapture("command").Accepted);
            };
            using (renderer.BeginPanelDrawFrame())
                renderer.DrawStandalonePanelContent(session, rotation, "panel-a");
            capture.Observe(new HashSet<int> { 0x4B });

            // A 隐藏但 B 仍绘制；B 的 Poll 和同 key Begin 均不能消费或续租 A 的录制。
            draw = (panelKey, context) =>
            {
                Assert.Equal("panel-b", panelKey);
                Assert.Null(context.HotkeyBindings.RecordingFor);
                Assert.Equal(HostHotkeyCaptureState.Idle, context.HotkeyBindings.PollCapture().State);
                Assert.Equal(HostSettingWriteOutcome.RateLimited, context.HotkeyBindings.BeginCapture("command").Outcome);
            };
            using (renderer.BeginPanelDrawFrame())
                renderer.DrawStandalonePanelContent(session, rotation, "panel-b");
            Assert.False(capture.IsRecording);
            Assert.Equal((true, new HotkeyChord(0x4A)), session.ReadHotkey("command"));

            // 重显 A 不得应用隐藏期间留下的边沿；之后 B 能正常获取自己的录制。
            draw = (panelKey, context) =>
            {
                Assert.Equal(HostHotkeyCaptureState.Idle, context.HotkeyBindings.PollCapture().State);
                if (panelKey == "panel-b")
                    Assert.True(context.HotkeyBindings.BeginCapture("command").Accepted);
            };
            using (renderer.BeginPanelDrawFrame())
            {
                renderer.DrawStandalonePanelContent(session, rotation, "panel-a");
                renderer.DrawStandalonePanelContent(session, rotation, "panel-b");
            }
            Assert.Equal((true, new HotkeyChord(0x4A)), session.ReadHotkey("command"));
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }

    // 仅实现扩展前成员，模拟既有作者上下文加载到当前 Contracts。
    private sealed class LegacyContext : ICustomUiTabContext
    {
        public string Resolve(string textId) => textId;
        public string Resolve(string textId, params object?[] args) => textId;
    }

    // 既有门面实现无需实现新增运行控制方法。
    private sealed class LegacyControls : IHostCombatControls
    {
        public bool IsAvailable => false;
        public HostCombatRunState RunState => default;
        public bool TryReadToggle(HostCombatToggle toggle, out HostToggleState state) { state = default; return false; }
        public bool TryReadDutyMode(out HostDutyModeState state) { state = default; return false; }
        public HostSettingWriteResult SetToggle(HostCombatToggle toggle, bool enabled) => new(HostSettingWriteOutcome.Unavailable);
        public HostSettingWriteResult SetDutyMode(CombatDutyMode mode) => new(HostSettingWriteOutcome.Unavailable);
    }
}
