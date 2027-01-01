using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Log;

namespace AEAssist4.CombatRoutine.Ui;

// 交给 ACR 自绘页签与独立面板的宿主全局开关门面：
// 通过单次 Draw 作用域、会话键校验与同帧防翻转掩码，防止跨帧缓存、过期会话写入与高频写盘震荡。
internal sealed class HostCombatControlsFacade(ICombatRoutineService? combatRoutine, IRotationUiService? ui = null) : IHostCombatControls
{
    private bool _inScope;
    private long _scopeId;
    private IRotationUiSession? _scopeSession;
    private PackageSessionKey _scopeSessionKey;
    private string? _scopeRotationKey;
    private byte _writtenToggleMask;
    private byte _writtenToggleValues;
    private byte _writtenRunMask;
    private byte _writtenRunValues;
    private bool _dutyModeWritten;
    private CombatDutyMode _writtenDutyMode;
    private bool _rateLimitLoggedThisScope;

    public bool IsAvailable => IsScopeActive();

    public HostCombatRunState RunState
        => IsScopeActive() && combatRoutine is not null
            ? new(combatRoutine.IsEnabled, combatRoutine.IsPaused, combatRoutine.IsStopped)
            : default;

    internal DrawScope BeginScope(PackageSessionKey sessionKey, string? rotationKey)
    {
        _scopeId++;
        _inScope = true;
        _scopeSession = ui?.Current;
        _scopeSessionKey = sessionKey;
        _scopeRotationKey = rotationKey;
        _writtenToggleMask = 0;
        _writtenToggleValues = 0;
        _writtenRunMask = 0;
        _writtenRunValues = 0;
        _dutyModeWritten = false;
        _writtenDutyMode = default;
        _rateLimitLoggedThisScope = false;
        return new DrawScope(this, _scopeId);
    }

    private void EndScope(long scopeId)
    {
        if (scopeId != _scopeId)
            return;
        _inScope = false;
        _scopeSession = null;
        _scopeSessionKey = default;
        _scopeRotationKey = null;
        _writtenToggleMask = 0;
        _writtenToggleValues = 0;
        _writtenRunMask = 0;
        _writtenRunValues = 0;
        _dutyModeWritten = false;
        _writtenDutyMode = default;
        _rateLimitLoggedThisScope = false;
    }

    public HostSettingWriteResult SetEnabled(bool enabled) => SetRunState(0, enabled);

    public HostSettingWriteResult SetPaused(bool paused) => SetRunState(1, paused);

    public HostSettingWriteResult SetStopped(bool stopped) => SetRunState(2, stopped);

    private HostSettingWriteResult SetRunState(int bitIndex, bool value)
    {
        if (combatRoutine is null)
            return new(HostSettingWriteOutcome.Unavailable);
        if (!IsScopeActive())
            return new(HostSettingWriteOutcome.SessionInactive);

        var mask = (byte)(1 << bitIndex);
        if ((_writtenRunMask & mask) != 0)
        {
            if (((_writtenRunValues & mask) != 0) == value)
                return new(HostSettingWriteOutcome.Accepted);
            LogRateLimitOnce(bitIndex switch { 0 => "Enabled", 1 => "Paused", _ => "Stopped" });
            return new(HostSettingWriteOutcome.RateLimited);
        }

        // 沿用原生属性的调度与清理语义；重复值不再触发暂停同步或持久化。
        switch (bitIndex)
        {
            case 0 when combatRoutine.IsEnabled != value:
                combatRoutine.IsEnabled = value;
                break;
            case 1 when combatRoutine.IsPaused != value:
                combatRoutine.IsPaused = value;
                break;
            case 2 when combatRoutine.IsStopped != value:
                combatRoutine.IsStopped = value;
                break;
        }

        _writtenRunMask |= mask;
        if (value)
            _writtenRunValues |= mask;
        else
            _writtenRunValues &= (byte)~mask;
        return new(HostSettingWriteOutcome.Accepted);
    }

    public bool TryReadToggle(HostCombatToggle toggle, out HostToggleState state)
    {
        if (!IsScopeActive() || combatRoutine is null)
        {
            state = default;
            return false;
        }
        return combatRoutine.TryReadHostToggleState(toggle, out state);
    }

    public HostSettingWriteResult SetToggle(HostCombatToggle toggle, bool enabled)
    {
        if (combatRoutine is null)
            return new(HostSettingWriteOutcome.Unavailable);
        if (!IsScopeActive())
            return new(HostSettingWriteOutcome.SessionInactive);

        var bitIndex = (int)toggle;
        if ((uint)bitIndex >= 8u)
            return new(HostSettingWriteOutcome.Unsupported);

        var mask = (byte)(1 << bitIndex);
        if ((_writtenToggleMask & mask) != 0)
        {
            var prev = (_writtenToggleValues & mask) != 0;
            if (prev == enabled)
                return new(HostSettingWriteOutcome.Accepted);
            LogRateLimitOnce(toggle.ToString());
            return new(HostSettingWriteOutcome.RateLimited);
        }

        var result = combatRoutine.SetHostToggleFromPanel(toggle, enabled, _scopeRotationKey);
        if (result.Accepted)
        {
            _writtenToggleMask |= mask;
            if (enabled)
                _writtenToggleValues |= mask;
            else
                _writtenToggleValues &= (byte)~mask;
        }
        return result;
    }

    public bool TryReadDutyMode(out HostDutyModeState state)
    {
        if (!IsScopeActive() || combatRoutine is null)
        {
            state = default;
            return false;
        }
        state = combatRoutine.ReadHostDutyModeState();
        return true;
    }

    public HostSettingWriteResult SetDutyMode(CombatDutyMode mode)
    {
        if (combatRoutine is null)
            return new(HostSettingWriteOutcome.Unavailable);
        if (!IsScopeActive())
            return new(HostSettingWriteOutcome.SessionInactive);
        if (!Enum.IsDefined(mode))
            return new(HostSettingWriteOutcome.InvalidValue);

        if (_dutyModeWritten)
        {
            if (_writtenDutyMode == mode)
                return new(HostSettingWriteOutcome.Accepted);
            LogRateLimitOnce("DutyMode");
            return new(HostSettingWriteOutcome.RateLimited);
        }

        var result = combatRoutine.SetDutyModeFromPanel(mode, _scopeRotationKey);
        if (result.Accepted)
        {
            _dutyModeWritten = true;
            _writtenDutyMode = mode;
        }
        return result;
    }

    private bool IsScopeActive()
    {
        if (!_inScope || combatRoutine is null)
            return false;
        if (ui is not null)
        {
            var current = ui.Current;
            if (current is null || !ReferenceEquals(current, _scopeSession) || current.SessionKey != _scopeSessionKey
                || (_scopeRotationKey is not null && !string.Equals(current.Owner.Rotation.ToString(), _scopeRotationKey, StringComparison.Ordinal)))
            {
                _inScope = false;
                return false;
            }
        }
        return true;
    }

    private void LogRateLimitOnce(string target)
    {
        if (_rateLimitLoggedThisScope)
            return;
        _rateLimitLoggedThisScope = true;
        CoreLogger.Warning($"ACR panel host control write rate-limited within single draw: target={target} rotation={_scopeRotationKey ?? string.Empty}");
    }

    internal readonly struct DrawScope(HostCombatControlsFacade owner, long scopeId) : IDisposable
    {
        public void Dispose() => owner.EndScope(scopeId);
    }
}
