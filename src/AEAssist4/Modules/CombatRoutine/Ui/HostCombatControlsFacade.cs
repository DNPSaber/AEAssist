using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Log;

namespace AEAssist4.CombatRoutine.Ui;

// 交给 ACR 自绘页签与独立面板的宿主全局开关门面：
// 通过单次 Draw 作用域、会话键校验与同帧防翻转掩码，防止跨帧缓存、过期会话写入与高频写盘震荡。
internal sealed class HostCombatControlsFacade(ICombatRoutineService? combatRoutine, IRotationUiService? ui = null) : IHostCombatControls
{
    private bool _inScope;
    private PackageSessionKey _scopeSessionKey;
    private string? _scopeRotationKey;
    private byte _writtenToggleMask;
    private byte _writtenToggleValues;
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
        _inScope = true;
        _scopeSessionKey = sessionKey;
        _scopeRotationKey = rotationKey;
        _writtenToggleMask = 0;
        _writtenToggleValues = 0;
        _dutyModeWritten = false;
        _writtenDutyMode = default;
        _rateLimitLoggedThisScope = false;
        return new DrawScope(this);
    }

    private void EndScope()
    {
        _inScope = false;
        _scopeSessionKey = default;
        _scopeRotationKey = null;
        _writtenToggleMask = 0;
        _writtenToggleValues = 0;
        _dutyModeWritten = false;
        _writtenDutyMode = default;
        _rateLimitLoggedThisScope = false;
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
            if (current is null || current.SessionKey != _scopeSessionKey)
                return false;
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

    internal readonly struct DrawScope(HostCombatControlsFacade owner) : IDisposable
    {
        public void Dispose() => owner.EndScope();
    }
}
