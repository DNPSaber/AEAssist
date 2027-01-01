using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Log;
using AEAssist4.Mechanics;

namespace AEAssist4.CombatRoutine.Ui;

// 机制控制仅在当前 Draw 与包会话内可用；同一 Draw 对同一字段只接受一个归一化值。
internal sealed class HostMechanicsControlsFacade(IMechanicsControlService? mechanics, IRotationUiService? ui = null) : IHostMechanicsControls
{
    private bool _inScope;
    private long _scopeId;
    private IRotationUiSession? _scopeSession;
    private PackageSessionKey _scopeSessionKey;
    private string? _scopeRotationKey;
    private readonly Dictionary<string, object> _writtenValues = new(StringComparer.Ordinal);
    private bool _rateLimitLoggedThisScope;

    public bool IsAvailable => IsScopeActive();

    public string GetConfig() => IsScopeActive() ? mechanics!.GetConfig() : string.Empty;

    public string GetState() => IsScopeActive() ? mechanics!.GetState() : string.Empty;

    internal DrawScope BeginScope(PackageSessionKey sessionKey, string? rotationKey)
    {
        _scopeId++;
        _inScope = true;
        _scopeSessionKey = sessionKey;
        _scopeSession = ui?.Current;
        _scopeRotationKey = rotationKey;
        _writtenValues.Clear();
        _rateLimitLoggedThisScope = false;
        return new DrawScope(this, _scopeId);
    }

    public HostSettingWriteResult SetConfig(string json)
    {
        if (mechanics is null)
            return new(HostSettingWriteOutcome.Unavailable);
        if (!IsScopeActive())
            return new(HostSettingWriteOutcome.SessionInactive);
        if (!MechanicsControlService.TryParseConfigPatch(json, out var patch))
            return new(HostSettingWriteOutcome.InvalidValue);

        var values = patch.GetValues();
        foreach (var (key, value) in values)
        {
            if (_writtenValues.TryGetValue(key, out var previous) && !Equals(previous, value))
            {
                LogRateLimitOnce(key);
                return new(HostSettingWriteOutcome.RateLimited);
            }
        }

        var result = mechanics.SetConfig(json);
        if (result.Accepted)
        {
            foreach (var (key, value) in values)
                _writtenValues[key] = value;
        }
        return result;
    }

    private bool IsScopeActive()
    {
        if (!_inScope || mechanics is null)
            return false;
        if (ui is not null && (ui.Current is not { } current || !ReferenceEquals(current, _scopeSession)
            || current.SessionKey != _scopeSessionKey
            || (_scopeRotationKey is not null && !string.Equals(current.Owner.Rotation.ToString(), _scopeRotationKey, StringComparison.Ordinal))))
        {
            _inScope = false;
            return false;
        }
        return true;
    }

    private void EndScope(long scopeId)
    {
        if (scopeId != _scopeId)
            return;
        _inScope = false;
        _scopeSessionKey = default;
        _scopeSession = null;
        _scopeRotationKey = null;
        _writtenValues.Clear();
        _rateLimitLoggedThisScope = false;
    }

    private void LogRateLimitOnce(string target)
    {
        if (_rateLimitLoggedThisScope)
            return;
        _rateLimitLoggedThisScope = true;
        CoreLogger.Warning($"ACR panel mechanics control write rate-limited within single draw: target={target} rotation={_scopeRotationKey ?? string.Empty}");
    }

    // 作用域代号防止旧 Draw 的重复释放终止后续 Draw。
    internal readonly struct DrawScope(HostMechanicsControlsFacade owner, long scopeId) : IDisposable
    {
        public void Dispose() => owner.EndScope(scopeId);
    }
}
