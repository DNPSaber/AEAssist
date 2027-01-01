using AEAssist4.Framework.Diagnostics;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;

namespace AEAssist4.CombatRoutine;

/// <summary>向外部插件暴露 AEAssist4 自动循环状态、近战身位广播与定时停手控制 IPC 端点。</summary>
internal sealed class CombatRoutineIpcProvider : IDisposable
{
    internal const string AutorotationActiveChannel = "AEAssist4.AutorotationActive";
    internal const string GetDesiredPositionalChannel = "AEAssist4.GetDesiredPositional";
    internal const string DesiredPositionalChangedChannel = "AEAssist4.DesiredPositionalChanged";
    internal const string TriggerNoCastingChannel = "AEAssist4.TriggerNoCasting";
    internal const string EndNoCastingChannel = "AEAssist4.EndNoCasting";
    internal const string TriggerFaceAwayChannel = "AEAssist4.TriggerFaceAway";
    internal const string EndFaceAwayChannel = "AEAssist4.EndFaceAway";
    internal const string GetProactiveAttackEnabledChannel = "AEAssist4.GetProactiveAttackEnabled";
    internal const string SetProactiveAttackEnabledChannel = "AEAssist4.SetProactiveAttackEnabled";
    internal const string GetProactiveAttackStateChannel = "AEAssist4.GetProactiveAttackState";

    private readonly ICallGateProvider<bool>? _autorotationActive;
    private readonly ICallGateProvider<byte>? _getDesiredPositional;
    private readonly ICallGateProvider<byte, object?>? _desiredPositionalChanged;
    private readonly ICallGateProvider<float, object?>? _triggerNoCasting;
    private readonly ICallGateProvider<object?>? _endNoCasting;
    private readonly ICallGateProvider<float, object?>? _triggerFaceAway;
    private readonly ICallGateProvider<object?>? _endFaceAway;
    private readonly ICallGateProvider<bool>? _getProactiveAttackEnabled;
    private readonly ICallGateProvider<bool, object?>? _setProactiveAttackEnabled;
    private readonly ICallGateProvider<string>? _getProactiveAttackState;
    private byte _desiredPositional;
    private bool _disposed;

    public CombatRoutineIpcProvider(
        IDalamudPluginInterface plugins,
        Func<bool> isAutorotationActive,
        Action<float> triggerNoCasting,
        Action endNoCasting,
        Action<float>? triggerFaceAway = null,
        Action? endFaceAway = null,
        Func<bool>? getProactiveAttackEnabled = null,
        Action<bool>? setProactiveAttackEnabled = null,
        Func<string>? getProactiveAttackState = null)
    {
        ArgumentNullException.ThrowIfNull(plugins);
        ArgumentNullException.ThrowIfNull(isAutorotationActive);
        ArgumentNullException.ThrowIfNull(triggerNoCasting);
        ArgumentNullException.ThrowIfNull(endNoCasting);

        try
        {
            _autorotationActive = plugins.GetIpcProvider<bool>(AutorotationActiveChannel);
            _autorotationActive.RegisterFunc(isAutorotationActive);
        }
        catch (Exception ex)
        {
            AEAssist4.Framework.Log.CoreLogger.Warning($"IPC registration failed for '{AutorotationActiveChannel}': {ex.Message}");
            _autorotationActive = null;
        }

        try
        {
            _getDesiredPositional = plugins.GetIpcProvider<byte>(GetDesiredPositionalChannel);
            _getDesiredPositional.RegisterFunc(() => Volatile.Read(ref _desiredPositional));
        }
        catch (Exception ex)
        {
            AEAssist4.Framework.Log.CoreLogger.Warning($"IPC registration failed for '{GetDesiredPositionalChannel}': {ex.Message}");
            _getDesiredPositional = null;
        }

        try
        {
            _desiredPositionalChanged = plugins.GetIpcProvider<byte, object?>(DesiredPositionalChangedChannel);
        }
        catch (Exception ex)
        {
            AEAssist4.Framework.Log.CoreLogger.Warning($"IPC registration failed for '{DesiredPositionalChangedChannel}': {ex.Message}");
            _desiredPositionalChanged = null;
        }

        try
        {
            _triggerNoCasting = plugins.GetIpcProvider<float, object?>(TriggerNoCastingChannel);
            _triggerNoCasting.RegisterAction(triggerNoCasting);
        }
        catch (Exception ex)
        {
            AEAssist4.Framework.Log.CoreLogger.Warning($"IPC registration failed for '{TriggerNoCastingChannel}': {ex.Message}");
            _triggerNoCasting = null;
        }

        try
        {
            _endNoCasting = plugins.GetIpcProvider<object?>(EndNoCastingChannel);
            _endNoCasting.RegisterAction(endNoCasting);
        }
        catch (Exception ex)
        {
            AEAssist4.Framework.Log.CoreLogger.Warning($"IPC registration failed for '{EndNoCastingChannel}': {ex.Message}");
            _endNoCasting = null;
        }

        if (triggerFaceAway is not null)
        {
            try
            {
                _triggerFaceAway = plugins.GetIpcProvider<float, object?>(TriggerFaceAwayChannel);
                _triggerFaceAway.RegisterAction(triggerFaceAway);
            }
            catch (Exception ex)
            {
                AEAssist4.Framework.Log.CoreLogger.Warning($"IPC registration failed for '{TriggerFaceAwayChannel}': {ex.Message}");
                _triggerFaceAway = null;
            }
        }

        if (endFaceAway is not null)
        {
            try
            {
                _endFaceAway = plugins.GetIpcProvider<object?>(EndFaceAwayChannel);
                _endFaceAway.RegisterAction(endFaceAway);
            }
            catch (Exception ex)
            {
                AEAssist4.Framework.Log.CoreLogger.Warning($"IPC registration failed for '{EndFaceAwayChannel}': {ex.Message}");
                _endFaceAway = null;
            }
        }

        if (getProactiveAttackEnabled is not null)
        {
            try
            {
                _getProactiveAttackEnabled = plugins.GetIpcProvider<bool>(GetProactiveAttackEnabledChannel);
                _getProactiveAttackEnabled.RegisterFunc(() => !_disposed && getProactiveAttackEnabled());
            }
            catch (Exception ex)
            {
                AEAssist4.Framework.Log.CoreLogger.Warning($"IPC registration failed for '{GetProactiveAttackEnabledChannel}': {ex.Message}");
                _getProactiveAttackEnabled = null;
            }
        }

        if (setProactiveAttackEnabled is not null)
        {
            try
            {
                _setProactiveAttackEnabled = plugins.GetIpcProvider<bool, object?>(SetProactiveAttackEnabledChannel);
                _setProactiveAttackEnabled.RegisterAction(enabled =>
                {
                    if (!_disposed)
                        setProactiveAttackEnabled(enabled);
                });
            }
            catch (Exception ex)
            {
                AEAssist4.Framework.Log.CoreLogger.Warning($"IPC registration failed for '{SetProactiveAttackEnabledChannel}': {ex.Message}");
                _setProactiveAttackEnabled = null;
            }
        }

        if (getProactiveAttackState is not null)
        {
            try
            {
                _getProactiveAttackState = plugins.GetIpcProvider<string>(GetProactiveAttackStateChannel);
                _getProactiveAttackState.RegisterFunc(() => _disposed ? "{}" : getProactiveAttackState());
            }
            catch (Exception ex)
            {
                AEAssist4.Framework.Log.CoreLogger.Warning($"IPC registration failed for '{GetProactiveAttackStateChannel}': {ex.Message}");
                _getProactiveAttackState = null;
            }
        }
    }

    public byte DesiredPositional => Volatile.Read(ref _desiredPositional);

    /// <summary>仅当期望身位字节发生变化时更新缓存并向订阅方推送变更事件；稳态帧零分配。</summary>
    public void PublishDesiredPositional(byte positional)
    {
        if (_disposed || Volatile.Read(ref _desiredPositional) == positional)
            return;

        Volatile.Write(ref _desiredPositional, positional);
        try
        {
            _desiredPositionalChanged?.SendMessage(positional);
        }
        catch (Exception boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            // 外部监听回调异常不应影响宿主每帧调度。
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        if (Volatile.Read(ref _desiredPositional) != MeleePositionalAdvisor.None)
        {
            Volatile.Write(ref _desiredPositional, MeleePositionalAdvisor.None);
            try
            {
                _desiredPositionalChanged?.SendMessage(MeleePositionalAdvisor.None);
            }
            catch (Exception boundaryError)
            {
                BoundaryDiagnostics.Record(boundaryError);
                // 卸载阶段忽略外部回调异常。
            }
        }

        _disposed = true;
        TryUnregisterFunc(_autorotationActive);
        TryUnregisterFunc(_getDesiredPositional);
        TryUnregisterAction(_triggerNoCasting);
        TryUnregisterAction(_endNoCasting);
        TryUnregisterAction(_triggerFaceAway);
        TryUnregisterAction(_endFaceAway);
        TryUnregisterFunc(_getProactiveAttackEnabled);
        TryUnregisterAction(_setProactiveAttackEnabled);
        TryUnregisterFunc(_getProactiveAttackState);
    }

    private static void TryUnregisterFunc<TRet>(ICallGateProvider<TRet>? provider)
    {
        try
        {
            provider?.UnregisterFunc();
        }
        catch (Exception boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            // 忽略宿主接口在卸载期的重复注销或不支持异常。
        }
    }

    private static void TryUnregisterAction<TRet>(ICallGateProvider<TRet>? provider)
    {
        try
        {
            provider?.UnregisterAction();
        }
        catch (Exception boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            // 忽略宿主接口在卸载期的重复注销或不支持异常。
        }
    }

    private static void TryUnregisterAction<T1, TRet>(ICallGateProvider<T1, TRet>? provider)
    {
        try
        {
            provider?.UnregisterAction();
        }
        catch (Exception boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            // 忽略宿主接口在卸载期的重复注销或不支持异常。
        }
    }
}
