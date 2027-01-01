using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine.Ui;

// 自绘面板的热键门面：只读当前会话声明，写入和录制都复用宿主现有路径。
internal sealed class HostHotkeyBindingsFacade(IRotationUiService? ui, HotkeyCapture? capture) : IHostHotkeyBindings
{
    private readonly Dictionary<string, RotationHotkey> _scopeHotkeys = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (bool Enabled, HotkeyChord Chord)> _written = new(StringComparer.Ordinal);
    private IRotationUiSession? _scopeSession;
    private PackageSessionKey _scopeSessionKey;
    private string? _scopeRotationKey;
    private bool _inScope;
    private long _scopeVersion;

    public bool IsAvailable => GetSession() is not null;

    public string? RecordingFor
        => GetSession() is not null && capture?.IsOwnedBy(this) == true ? capture.RecordingFor : null;

    internal DrawScope BeginScope(PackageSessionKey sessionKey, string? rotationKey)
    {
        _inScope = true;
        _scopeVersion++;
        _scopeSessionKey = sessionKey;
        _scopeRotationKey = rotationKey;
        _scopeSession = ui?.Current;
        _scopeHotkeys.Clear();
        _written.Clear();
        if (GetSession() is { } session)
        {
            foreach (var item in session.AllHotkeys)
                _scopeHotkeys[item.Key] = item;
        }
        return new DrawScope(this, _scopeVersion);
    }

    private void EndScope(long version)
    {
        if (version != _scopeVersion)
            return;
        _inScope = false;
        _scopeSession = null;
        _scopeSessionKey = default;
        _scopeRotationKey = null;
        _scopeHotkeys.Clear();
        _written.Clear();
    }

    public IReadOnlyList<HostHotkeyBindingState> GetSnapshot()
    {
        if (GetSession() is not { } session)
            return [];

        var hotkeys = session.AllHotkeys;
        var peers = HotkeyConflicts.FindPeers(hotkeys, session);
        var result = new List<HostHotkeyBindingState>(hotkeys.Count);
        foreach (var item in hotkeys)
        {
            if (!_scopeHotkeys.ContainsKey(item.Key))
                continue;
            var (enabled, chord) = session.ReadHotkey(item.Key);
            IReadOnlyList<string> conflicts = peers.TryGetValue(item.Key, out var keys)
                ? Array.AsReadOnly(keys.ToArray())
                : Array.Empty<string>();
            result.Add(new(item.Key, item.LabelKey, enabled, chord, item.DefaultEnabled, item.DefaultChord, conflicts));
        }
        return result.AsReadOnly();
    }

    public HostSettingWriteResult Set(string key, bool enabled, HotkeyChord chord)
        => Write(key, enabled, chord, clear: false);

    public HostSettingWriteResult Clear(string key)
        => Write(key, enabled: false, default, clear: true);

    public HostSettingWriteResult Reset(string key)
    {
        if (GetSession() is null)
            return InactiveResult();
        if (string.IsNullOrEmpty(key) || !_scopeHotkeys.TryGetValue(key, out var item))
            return new(HostSettingWriteOutcome.Unsupported);
        return Write(key, item.DefaultEnabled, item.DefaultChord, clear: false);
    }

    private HostSettingWriteResult Write(string key, bool enabled, HotkeyChord chord, bool clear)
    {
        if (GetSession() is not { } session)
            return InactiveResult();
        if (!IsAllowedKey(session, key))
            return new(HostSettingWriteOutcome.Unsupported);
        if (chord.KeyCode < 0 || chord.KeyCode > 0xFF || HotkeyCapture.IsModifier(chord.KeyCode))
            return new(HostSettingWriteOutcome.InvalidValue);

        var desired = (Enabled: enabled, Chord: chord.KeyCode == 0 ? default : chord);
        if (_written.TryGetValue(key, out var previous) && previous != desired)
            return new(HostSettingWriteOutcome.RateLimited);

        if (session.ReadHotkey(key) != desired &&
            !(clear ? session.ClearHotkey(key) : session.SetHotkey(key, desired.Enabled, desired.Chord)))
            return new(HostSettingWriteOutcome.SessionInactive);

        _written[key] = desired;
        if (string.Equals(RecordingFor, key, StringComparison.Ordinal))
            capture?.CancelPanel(this);
        return new(HostSettingWriteOutcome.Accepted);
    }

    public HostSettingWriteResult BeginCapture(string key)
    {
        if (GetSession() is not { } session)
            return InactiveResult();
        if (!IsAllowedKey(session, key))
            return new(HostSettingWriteOutcome.Unsupported);
        if (capture is null)
            return new(HostSettingWriteOutcome.Unavailable);
        if (capture.IsOwnedBy(this) && !string.Equals(capture.RecordingFor, key, StringComparison.Ordinal))
            return new(HostSettingWriteOutcome.RateLimited);

        return capture.BeginPanel(key, this, () => ReferenceEquals(ui?.Current, session) &&
            ContainsKey(session, key))
            ? new(HostSettingWriteOutcome.Accepted)
            : new(HostSettingWriteOutcome.RateLimited);
    }

    public HostHotkeyCaptureResult PollCapture()
    {
        if (GetSession() is not { } session)
            return new(HostHotkeyCaptureState.Idle, InactiveResult());
        if (capture is null)
            return new(HostHotkeyCaptureState.Idle, new(HostSettingWriteOutcome.Unavailable));
        if (!capture.PollPanel(this) || capture.RecordingFor is not { } key)
            return new(HostHotkeyCaptureState.Idle, new(HostSettingWriteOutcome.Accepted));
        if (!IsAllowedKey(session, key))
        {
            capture.CancelPanel(this);
            return new(HostHotkeyCaptureState.Idle, new(HostSettingWriteOutcome.Unsupported));
        }
        if (capture.TakeCapturedChord() is not { } chord)
            return new(HostHotkeyCaptureState.Recording, new(HostSettingWriteOutcome.Accepted));
        if (chord.KeyCode == 0x1B)
        {
            capture.CancelPanel(this);
            return new(HostHotkeyCaptureState.Cancelled, new(HostSettingWriteOutcome.Accepted));
        }

        var (enabled, currentChord) = session.ReadHotkey(key);
        var result = chord.KeyCode == 0x08 ? Clear(key) : Set(key, currentChord.KeyCode <= 0 || enabled, chord);
        capture.CancelPanel(this);
        return new(result.Accepted ? HostHotkeyCaptureState.Applied : HostHotkeyCaptureState.Idle, result);
    }

    public void CancelCapture()
    {
        if (GetSession() is not null)
            CancelRecording();
    }

    // 窗口隐藏、切页、弹出切换和卸载时由宿主撤销，仅影响本门面拥有的录制。
    internal void CancelRecording() => capture?.CancelPanel(this);

    private IRotationUiSession? GetSession()
    {
        capture?.ValidatePanelRecording();
        if (!_inScope)
            return null;
        if (ui?.Current is not { } session || !ReferenceEquals(session, _scopeSession) ||
            session.SessionKey != _scopeSessionKey ||
            (_scopeRotationKey is not null && !string.Equals(session.Owner.Rotation.ToString(), _scopeRotationKey, StringComparison.Ordinal)))
        {
            _inScope = false;
            CancelRecording();
            return null;
        }
        return session;
    }

    private bool IsAllowedKey(IRotationUiSession session, string key)
        => !string.IsNullOrEmpty(key) && _scopeHotkeys.ContainsKey(key) &&
            ContainsKey(session, key);

    private static bool ContainsKey(IRotationUiSession session, string key)
    {
        var hotkeys = session.AllHotkeys;
        for (var i = 0; i < hotkeys.Count; i++)
        {
            if (string.Equals(hotkeys[i].Key, key, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private HostSettingWriteResult InactiveResult()
        => new(ui is null ? HostSettingWriteOutcome.Unavailable : HostSettingWriteOutcome.SessionInactive);

    internal readonly struct DrawScope(HostHotkeyBindingsFacade owner, long version) : IDisposable
    {
        public void Dispose() => owner.EndScope(version);
    }
}
