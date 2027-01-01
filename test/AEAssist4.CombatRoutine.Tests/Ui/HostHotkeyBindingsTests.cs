using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 自绘热键与原生会话双向同步：作用域白名单、幂等写入、冲突提示和共享录制生命周期。
public sealed class HostHotkeyBindingsTests
{
    [Fact]
    public async Task SnapshotIncludesDeclaredAndCustomHotkeysAndReportsConflictsWithoutChangingBindings()
    {
        await using var fixture = new BindingFixture();
        var custom = Assert.IsType<CustomHotkeyDefinition>(fixture.Session.AddCustomHotkey(101, "Custom action"));
        Assert.True(fixture.Session.SetHotkey(custom.Key, false, new(0x4A)));
        using var scope = fixture.BeginScope();

        var snapshot = fixture.Facade.GetSnapshot();
        Assert.Equal(new[] { "command", "second", custom.Key }, snapshot.Select(item => item.Key));
        var declared = snapshot[0];
        Assert.Equal("command.label", declared.LabelKey);
        Assert.True(declared.Enabled);
        Assert.Equal(new HotkeyChord(0x4A), declared.Chord);
        Assert.True(declared.DefaultEnabled);
        Assert.Equal(new HotkeyChord(0x4A), declared.DefaultChord);
        Assert.Equal(new[] { custom.Key }, declared.ConflictKeys);
        Assert.False(snapshot[2].Enabled);
        Assert.Equal(new[] { "command" }, snapshot[2].ConflictKeys);

        // 冲突只报告当前 ACR 内相同和弦，禁用项仍报告，保存不暗中解绑对端。
        Assert.True(fixture.Facade.Set("second", true, new(0x4A)).Accepted);
        var changed = fixture.Facade.GetSnapshot();
        Assert.Equal(new[] { "second", custom.Key }, changed[0].ConflictKeys);
        Assert.Equal((true, new HotkeyChord(0x4A)), fixture.Session.ReadHotkey("command"));
        Assert.Equal(new HotkeyChord(0x4A), fixture.Session.ReadHotkey(custom.Key).Chord);
        Assert.Equal(new[] { custom.Key }, snapshot[0].ConflictKeys);
    }

    [Fact]
    public async Task WritesClearAndResetUseSessionPathsAndSkipRedundantPersistence()
    {
        await using var fixture = new BindingFixture();
        var sets = 0;
        var clears = 0;
        var counted = DispatchProxyStub.Create<IRotationUiSession>((method, args) =>
        {
            if (method.Name == nameof(IRotationUiSession.SetHotkey)) sets++;
            if (method.Name == nameof(IRotationUiSession.ClearHotkey)) clears++;
            return method.Invoke(fixture.Session, args);
        });
        fixture.Ui.SetCurrent(counted);
        using (fixture.BeginScope())
        {
            Assert.True(fixture.Facade.Set("command", true, new(0x4A)).Accepted);
            Assert.Equal(0, sets);
        }
        using (fixture.BeginScope())
        {
            Assert.True(fixture.Facade.Set("command", false, new(0x4B, Control: true)).Accepted);
            Assert.True(fixture.Facade.Set("command", false, new(0x4B, Control: true)).Accepted);
            Assert.Equal(1, sets);
            Assert.Equal((false, new HotkeyChord(0x4B, Control: true)), fixture.Session.ReadHotkey("command"));
        }
        using (fixture.BeginScope())
        {
            Assert.True(fixture.Facade.Clear("command").Accepted);
            Assert.True(fixture.Facade.Clear("command").Accepted);
            Assert.Equal(1, clears);
            Assert.Equal((false, default(HotkeyChord)), fixture.Session.ReadHotkey("command"));
        }
        using (fixture.BeginScope())
        {
            Assert.True(fixture.Facade.Reset("command").Accepted);
            Assert.True(fixture.Facade.Reset("command").Accepted);
            Assert.Equal(2, sets);
            Assert.Equal((true, new HotkeyChord(0x4A)), fixture.Session.ReadHotkey("command"));
        }
        Assert.True(fixture.Session.SetHotkey("command", false, new(0x4C, Alt: true)));
        using (fixture.BeginScope())
            Assert.Equal(new HotkeyChord(0x4C, Alt: true), fixture.Facade.GetSnapshot()[0].Chord);
    }

    [Fact]
    public async Task WritesAreWhitelistedAndCannotReverseWithinOneDraw()
    {
        await using var fixture = new BindingFixture();
        using (fixture.BeginScope())
        {
            Assert.Equal(HostSettingWriteOutcome.Unsupported, fixture.Facade.Clear("unknown").Outcome);
            Assert.Equal(HostSettingWriteOutcome.Unsupported, fixture.Facade.Reset("unknown").Outcome);
            Assert.Equal(HostSettingWriteOutcome.Unsupported, fixture.Facade.BeginCapture("unknown").Outcome);
            Assert.True(fixture.Facade.Set("command", false, new(0x4B)).Accepted);
            Assert.True(fixture.Facade.Set("command", false, new(0x4B)).Accepted);
            Assert.Equal(HostSettingWriteOutcome.RateLimited, fixture.Facade.Reset("command").Outcome);
            Assert.Equal(HostSettingWriteOutcome.RateLimited, fixture.Facade.Clear("command").Outcome);
            Assert.Equal((false, new HotkeyChord(0x4B)), fixture.Session.ReadHotkey("command"));
        }
        using (fixture.BeginScope())
            Assert.True(fixture.Facade.Reset("command").Accepted);
        Assert.Equal((true, new HotkeyChord(0x4A)), fixture.Session.ReadHotkey("command"));
    }

    [Fact]
    public async Task BindingSurvivesSessionReloadThroughExistingPersistence()
    {
        using var directory = new TemporaryDirectory();
        using var ui = new RotationUiService();
        var identity = new RotationIdentity(new("package"), new("rotation"));
        var definition = new RotationUi([], [], [new("command", "command.label", new(0x4A), new(BindingKind.Command, "command"))]);
        var commands = new HashSet<string> { "command" };
        await using (var session = ui.CreateSession(identity, PackageSessionKey.Create("first"), directory.Path, definition, commands))
        {
            ui.SetCurrent(session);
            var facade = new HostHotkeyBindingsFacade(ui, new HotkeyCapture());
            using (facade.BeginScope(session.SessionKey, identity.ToString()))
                Assert.True(facade.Set("command", false, new(0x4B, Shift: true)).Accepted);
            ui.SetCurrent(null);
        }

        await using var reloaded = ui.CreateSession(identity, PackageSessionKey.Create("second"), directory.Path, definition, commands);
        ui.SetCurrent(reloaded);
        for (var attempt = 0; attempt < 100; attempt++)
        {
            reloaded.PublishFrame();
            if (reloaded.ReadHotkey("command").Chord == new HotkeyChord(0x4B, Shift: true))
                break;
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
        var restored = new HostHotkeyBindingsFacade(ui, new HotkeyCapture());
        using var scope = restored.BeginScope(reloaded.SessionKey, identity.ToString());
        var state = Assert.Single(restored.GetSnapshot());
        Assert.False(state.Enabled);
        Assert.Equal(new HotkeyChord(0x4B, Shift: true), state.Chord);
        Assert.Equal(new HotkeyChord(0x4A), state.DefaultChord);
        ui.SetCurrent(null);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(256)]
    [InlineData(0x10)]
    [InlineData(0x11)]
    [InlineData(0x12)]
    [InlineData(0xA0)]
    [InlineData(0xA1)]
    [InlineData(0xA2)]
    [InlineData(0xA3)]
    [InlineData(0xA4)]
    [InlineData(0xA5)]
    public async Task InvalidMainKeyDoesNotChangeTheBinding(int keyCode)
    {
        await using var fixture = new BindingFixture();
        using var scope = fixture.BeginScope();
        Assert.Equal(HostSettingWriteOutcome.InvalidValue, fixture.Facade.Set("command", true, new(keyCode)).Outcome);
        Assert.Equal((true, new HotkeyChord(0x4A)), fixture.Session.ReadHotkey("command"));
    }

    [Fact]
    public async Task ScopeValidatesSessionObjectKeyRotationAndOldDisposal()
    {
        await using var fixture = new BindingFixture();
        Assert.False(fixture.Facade.IsAvailable);
        Assert.Empty(fixture.Facade.GetSnapshot());
        Assert.Equal(HostSettingWriteOutcome.SessionInactive, fixture.Facade.Clear("command").Outcome);
        using (fixture.Facade.BeginScope(PackageSessionKey.Create("other"), fixture.Session.Owner.Rotation.ToString()))
            Assert.False(fixture.Facade.IsAvailable);
        using (fixture.Facade.BeginScope(fixture.Session.SessionKey, "package::other"))
            Assert.False(fixture.Facade.IsAvailable);

        var oldScope = fixture.BeginScope();
        oldScope.Dispose();
        using (fixture.BeginScope())
        {
            oldScope.Dispose();
            Assert.True(fixture.Facade.IsAvailable);
            // 同一个 SessionKey 的另一对象也不能替换当前 Draw 捕获的会话。
            var replacement = DispatchProxyStub.Create<IRotationUiSession>((method, args) => method.Invoke(fixture.Session, args));
            fixture.Ui.SetCurrent(replacement);
            Assert.False(fixture.Facade.IsAvailable);
            fixture.Ui.SetCurrent(fixture.Session);
            Assert.False(fixture.Facade.IsAvailable);
            Assert.Equal(HostSettingWriteOutcome.SessionInactive, fixture.Facade.Reset("command").Outcome);
        }
        Assert.False(fixture.Facade.IsAvailable);
    }

    [Fact]
    public async Task CustomKeysAddedAfterDrawOrRemovedDuringDrawCannotBeWritten()
    {
        await using var fixture = new BindingFixture();
        string key;
        using (fixture.BeginScope())
        {
            key = Assert.IsType<CustomHotkeyDefinition>(fixture.Session.AddCustomHotkey(101, "Custom action")).Key;
            Assert.Equal(HostSettingWriteOutcome.Unsupported, fixture.Facade.Set(key, true, new(0x4B)).Outcome);
        }
        using (fixture.BeginScope())
        {
            Assert.True(fixture.Facade.Set(key, true, new(0x4B)).Accepted);
            Assert.True(fixture.Session.RemoveCustomHotkey(key));
            Assert.Equal(HostSettingWriteOutcome.Unsupported, fixture.Facade.Clear(key).Outcome);
        }
    }

    [Fact]
    public async Task CaptureRebindsThroughSharedInputAndSuppressesTheNewKeyUntilReleased()
    {
        await using var fixture = new BindingFixture(repeat: true);
        using (fixture.BeginScope())
        {
            Assert.True(fixture.Facade.BeginCapture("command").Accepted);
            Assert.Equal(HostHotkeyCaptureState.Recording, fixture.Facade.PollCapture().State);
        }
        fixture.Process(0x4B, 0x11);
        using (fixture.BeginScope())
        {
            // 重复 Begin 不得清掉已经采到的边沿。
            Assert.True(fixture.Facade.BeginCapture("command").Accepted);
            Assert.Equal("command", fixture.Facade.RecordingFor);
            var result = fixture.Facade.PollCapture();
            Assert.Equal(HostHotkeyCaptureState.Applied, result.State);
            Assert.True(result.Result.Accepted);
            Assert.Null(fixture.Facade.RecordingFor);
        }
        Assert.Equal((true, new HotkeyChord(0x4B, Control: true)), fixture.Session.ReadHotkey("command"));
        fixture.Clock.Advance(5000);
        fixture.Process(0x4B, 0x11);
        Assert.Equal(0, fixture.Dispatcher.Dispatches);
        fixture.Process();
        fixture.Process(0x4B, 0x11);
        Assert.Equal(1, fixture.Dispatcher.Dispatches);
    }

    [Fact]
    public async Task CompletingCaptureWithTheNewKeyHeldDoesNotReportDisabledOrBlockClicks()
    {
        await using var fixture = new BindingFixture();
        using (fixture.BeginScope())
            Assert.True(fixture.Facade.BeginCapture("command").Accepted);
        fixture.Process(0x4B);
        using (fixture.BeginScope())
            Assert.Equal(HostHotkeyCaptureState.Applied, fixture.Facade.PollCapture().State);

        // Draw 已写入新绑定，下一次采样手指仍按住该键；只抑制物理键派发。
        fixture.Process(0x4B);
        Assert.Equal(0, fixture.Dispatcher.Dispatches);
        Assert.Equal(HotkeyGateReason.None, fixture.Ui.LastGateDiagnosis.Reason);
        Assert.True(fixture.Session.InvokeHotkey("command", static _ => true));
    }

    [Fact]
    public async Task TextInputAndHeldKeysDoNotBecomeCapturedEdges()
    {
        await using var fixture = new BindingFixture();
        using var scope = fixture.BeginScope();
        Assert.True(fixture.Facade.BeginCapture("command").Accepted);
        fixture.Input.State = State(0x4B) with { IsTyping = true };
        fixture.Hotkeys.Process(true, false, false, true, 1);
        Assert.Equal(HostHotkeyCaptureState.Recording, fixture.Facade.PollCapture().State);
        fixture.Process(0x4B);
        Assert.Equal(HostHotkeyCaptureState.Recording, fixture.Facade.PollCapture().State);
        fixture.Process();
        fixture.Process(0x4B);
        Assert.Equal(HostHotkeyCaptureState.Applied, fixture.Facade.PollCapture().State);
        Assert.Equal(new HotkeyChord(0x4B), fixture.Session.ReadHotkey("command").Chord);
        Assert.Equal(0, fixture.Dispatcher.Dispatches);
    }

    [Fact]
    public async Task CaptureKeepsDisabledBindingsAndEnablesAnUnboundHotkeyLikeTheNativePanel()
    {
        await using var fixture = new BindingFixture();
        using (fixture.BeginScope())
            Assert.True(fixture.Facade.Set("command", false, new(0x4A)).Accepted);
        using (fixture.BeginScope())
            Assert.True(fixture.Facade.BeginCapture("command").Accepted);
        fixture.Process(0x4B);
        using (fixture.BeginScope())
            Assert.Equal(HostHotkeyCaptureState.Applied, fixture.Facade.PollCapture().State);
        Assert.Equal((false, new HotkeyChord(0x4B)), fixture.Session.ReadHotkey("command"));
        using (fixture.BeginScope())
            Assert.True(fixture.Facade.Clear("command").Accepted);
        using (fixture.BeginScope())
            Assert.True(fixture.Facade.BeginCapture("command").Accepted);
        fixture.Process();
        fixture.Process(0x4C);
        using (fixture.BeginScope())
            Assert.Equal(HostHotkeyCaptureState.Applied, fixture.Facade.PollCapture().State);
        Assert.Equal((true, new HotkeyChord(0x4C)), fixture.Session.ReadHotkey("command"));
        Assert.Equal(0, fixture.Dispatcher.Dispatches);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EscapeWinsOverOtherEdgesAndBackspaceClears(bool escapeFirst)
    {
        await using var fixture = new BindingFixture();
        using var scope = fixture.BeginScope();
        Assert.True(fixture.Facade.BeginCapture("command").Accepted);
        fixture.Process(escapeFirst ? [0x1B, 0x4B] : [0x4B, 0x1B]);
        fixture.Process(0x4C);
        Assert.Equal(HostHotkeyCaptureState.Cancelled, fixture.Facade.PollCapture().State);
        Assert.Equal((true, new HotkeyChord(0x4A)), fixture.Session.ReadHotkey("command"));
        Assert.True(fixture.Facade.BeginCapture("command").Accepted);
        fixture.Process(0x08);
        Assert.Equal(HostHotkeyCaptureState.Applied, fixture.Facade.PollCapture().State);
        Assert.Equal((false, default(HotkeyChord)), fixture.Session.ReadHotkey("command"));
        Assert.Equal(0, fixture.Dispatcher.Dispatches);
    }

    [Fact]
    public async Task NativeAndOtherPanelRecordingsCannotBeConsumedOrCancelledByThisPanel()
    {
        await using var fixture = new BindingFixture();
        var other = new HostHotkeyBindingsFacade(fixture.Ui, fixture.Capture);
        using var scope = fixture.BeginScope();
        using var otherScope = other.BeginScope(fixture.Session.SessionKey, fixture.Session.Owner.Rotation.ToString());
        Assert.True(fixture.Facade.BeginCapture("command").Accepted);
        Assert.Equal(HostSettingWriteOutcome.RateLimited, other.BeginCapture("command").Outcome);
        other.CancelCapture();
        other.CancelRecording();
        Assert.Equal(HostHotkeyCaptureState.Idle, other.PollCapture().State);
        Assert.True(fixture.Capture.IsPanelRecording);

        fixture.Capture.Begin("second");
        fixture.Process(0x4B);
        Assert.False(fixture.Capture.IsPanelRecording);
        Assert.Equal(HostHotkeyCaptureState.Idle, fixture.Facade.PollCapture().State);
        fixture.Facade.CancelCapture();
        fixture.Facade.CancelRecording();
        Assert.Equal("second", fixture.Capture.RecordingFor);
        Assert.Equal(HostSettingWriteOutcome.RateLimited, fixture.Facade.BeginCapture("command").Outcome);
        Assert.Equal(new HotkeyChord(0x4B), fixture.Capture.TakeCapturedChord());
        fixture.Capture.Cancel();
        Assert.True(fixture.Facade.BeginCapture("command").Accepted);
    }

    [Fact]
    public async Task HiddenPanelLeaseDiscardsPendingEdgesAndSuppressesTheExpiryFrame()
    {
        await using var fixture = new BindingFixture(repeat: true);
        using (fixture.BeginScope())
            Assert.True(fixture.Facade.BeginCapture("command").Accepted);
        fixture.Process(0x4B);
        fixture.Clock.Advance(2000);
        fixture.Process(0x4A);
        Assert.False(fixture.Capture.IsRecording);
        using (fixture.BeginScope())
        {
            Assert.Equal(HostHotkeyCaptureState.Idle, fixture.Facade.PollCapture().State);
            Assert.Equal((true, new HotkeyChord(0x4A)), fixture.Session.ReadHotkey("command"));
            Assert.True(fixture.Facade.BeginCapture("command").Accepted);
            Assert.Equal(HostHotkeyCaptureState.Recording, fixture.Facade.PollCapture().State);
            fixture.Facade.CancelCapture();
        }
        fixture.Clock.Advance(3000);
        fixture.Process(0x4A);
        Assert.Equal(0, fixture.Dispatcher.Dispatches);
        fixture.Process();
        fixture.Process(0x4A);
        Assert.Equal(1, fixture.Dispatcher.Dispatches);
    }

    [Fact]
    public async Task HostSurfaceCancellationDiscardsPendingEdgesAndDoesNotCancelAnotherOwner()
    {
        await using var fixture = new BindingFixture();
        var poppedOut = new HostHotkeyBindingsFacade(fixture.Ui, fixture.Capture);
        using (fixture.BeginScope())
            Assert.True(fixture.Facade.BeginCapture("command").Accepted);
        fixture.Process(0x4B);
        fixture.Facade.CancelRecording();
        using (poppedOut.BeginScope(fixture.Session.SessionKey, fixture.Session.Owner.Rotation.ToString()))
        {
            Assert.Equal(HostHotkeyCaptureState.Idle, poppedOut.PollCapture().State);
            Assert.True(poppedOut.BeginCapture("command").Accepted);
            fixture.Facade.CancelRecording();
            Assert.Equal(HostHotkeyCaptureState.Recording, poppedOut.PollCapture().State);
            poppedOut.CancelCapture();
        }
        Assert.Equal((true, new HotkeyChord(0x4A)), fixture.Session.ReadHotkey("command"));
        Assert.Equal(0, fixture.Dispatcher.Dispatches);
    }

    [Fact]
    public async Task CancellationDuringDrawSuppressesTheNextSampleAndHeldRepeatUntilRelease()
    {
        await using var fixture = new BindingFixture(repeat: true);
        using (fixture.BeginScope())
            Assert.True(fixture.Facade.BeginCapture("command").Accepted);
        // 模拟切页/隐藏发生在下一次输入采样之前。
        fixture.Facade.CancelRecording();
        fixture.Process(0x4A);
        fixture.Clock.Advance(5000);
        fixture.Process(0x4A);
        Assert.Equal(0, fixture.Dispatcher.Dispatches);
        fixture.Process();
        fixture.Process(0x4A);
        Assert.Equal(1, fixture.Dispatcher.Dispatches);
    }

    [Fact]
    public async Task PollRenewsLeaseAndSessionUnloadReleasesRecordingWithoutADraw()
    {
        await using var fixture = new BindingFixture();
        using (fixture.BeginScope())
            Assert.True(fixture.Facade.BeginCapture("command").Accepted);
        fixture.Clock.Advance(1500);
        using (fixture.BeginScope())
            Assert.Equal(HostHotkeyCaptureState.Recording, fixture.Facade.PollCapture().State);
        fixture.Clock.Advance(1500);
        fixture.Process(0x10);
        Assert.True(fixture.Capture.IsRecording);
        fixture.Ui.SetCurrent(null);
        fixture.Hotkeys.Process(true, false, false, true, fixture.Clock.ElapsedMs);
        Assert.False(fixture.Capture.IsRecording);
        Assert.Null(fixture.Capture.TakeCapturedChord());
        fixture.Ui.SetCurrent(fixture.Session);
        using (fixture.BeginScope())
            Assert.Equal(HostHotkeyCaptureState.Idle, fixture.Facade.PollCapture().State);
        // 无会话采样已结束旧录制，重新挂载后第一次主动按键不能继续受旧标记抑制。
        fixture.Process(0x4A);
        Assert.Equal(1, fixture.Dispatcher.Dispatches);
    }

    [Fact]
    public async Task RemovingTheCustomKeyReleasesItsCapture()
    {
        await using var fixture = new BindingFixture();
        var custom = Assert.IsType<CustomHotkeyDefinition>(fixture.Session.AddCustomHotkey(101, "Custom action"));
        using var scope = fixture.BeginScope();
        Assert.True(fixture.Facade.BeginCapture(custom.Key).Accepted);
        fixture.Process(0x4B);
        Assert.True(fixture.Session.RemoveCustomHotkey(custom.Key));
        Assert.Equal(HostHotkeyCaptureState.Idle, fixture.Facade.PollCapture().State);
        Assert.False(fixture.Capture.IsRecording);
        Assert.DoesNotContain(fixture.Facade.GetSnapshot(), item => item.Key == custom.Key);
    }

    [Fact]
    public void MissingHostReturnsUnavailable()
    {
        var facade = new HostHotkeyBindingsFacade(null, null);
        Assert.False(facade.IsAvailable);
        Assert.Empty(facade.GetSnapshot());
        Assert.Equal(HostSettingWriteOutcome.Unavailable, facade.Set("command", true, new(0x4B)).Outcome);
        Assert.Equal(HostSettingWriteOutcome.Unavailable, facade.BeginCapture("command").Outcome);
        Assert.Equal(HostSettingWriteOutcome.Unavailable, facade.PollCapture().Result.Outcome);
    }

    private static HostInputState State(params int[] keys) => new(
        IsFocused: true, IsTyping: false, IsPaused: false, InCombat: true,
        PressedKeys: new HashSet<int>(keys), Control: keys.Contains(0x11), Shift: keys.Contains(0x10), Alt: keys.Contains(0x12));

    // 用真实会话和统一 Process 入口验证录制后的状态与派发，避免依赖原生 ImGui。
    private sealed class BindingFixture : IAsyncDisposable
    {
        private readonly TemporaryDirectory _directory = new();
        public RotationUiService Ui { get; } = new();
        public IRotationUiSession Session { get; }
        public FakeClock Clock { get; } = new();
        public HotkeyCapture Capture { get; }
        public RecordingInput Input { get; } = new();
        public RecordingDispatcher Dispatcher { get; } = new();
        public CombatRoutineHotkeys Hotkeys { get; }
        public HostHotkeyBindingsFacade Facade { get; }

        public BindingFixture(bool repeat = false)
        {
            Session = Ui.CreateSession(new(new("package"), new("rotation")), PackageSessionKey.Create("panel-hotkeys"),
                _directory.Path, new([], [],
                [
                    new("command", "command.label", new(0x4A), new(BindingKind.Command, "command"), RepeatIntervalMs: repeat ? 10 : 0),
                    new("second", "second.label", new(0x4C), new(BindingKind.Command, "second"), DefaultEnabled: false)
                ]), new HashSet<string> { "command", "second" });
            Ui.SetCurrent(Session);
            Capture = new(Clock);
            Facade = new(Ui, Capture);
            Hotkeys = new(Ui, Dispatcher, Input, Capture);
        }

        public HostHotkeyBindingsFacade.DrawScope BeginScope()
            => Facade.BeginScope(Session.SessionKey, Session.Owner.Rotation.ToString());

        public void Process(params int[] keys)
        {
            Input.State = State(keys);
            Hotkeys.Process(true, false, false, true, Clock.ElapsedMs);
        }

        public async ValueTask DisposeAsync()
        {
            Ui.SetCurrent(null);
            await Session.DisposeAsync();
            Ui.Dispose();
            _directory.Dispose();
        }
    }
}
