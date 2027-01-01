using AEAssist4.Config;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework.Log;
using AEAssist4.Movement;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;

namespace AEAssist4.Mechanics;

/// <summary>向外部插件暴露机制避险状态查询、总开关控制与核心配置修改 IPC 端点。</summary>
internal sealed class MechanicsIpcProvider : IDisposable
{
    internal const string GetEnabledChannel = "AEAssist4.GetMechanicsEnabled";
    internal const string SetEnabledChannel = "AEAssist4.SetMechanicsEnabled";
    internal const string GetControlMovementChannel = "AEAssist4.GetMechanicsControlMovement";
    internal const string SetControlMovementChannel = "AEAssist4.SetMechanicsControlMovement";
    internal const string GetConfigChannel = "AEAssist4.GetMechanicsConfig";
    internal const string SetConfigChannel = "AEAssist4.SetMechanicsConfig";
    internal const string GetStateChannel = "AEAssist4.GetMechanicsState";

    private readonly MechanicsControlService _controls;

    private readonly ICallGateProvider<bool>? _getEnabled;
    private readonly ICallGateProvider<bool, bool>? _setEnabled;
    private readonly ICallGateProvider<bool>? _getControlMovement;
    private readonly ICallGateProvider<bool, bool>? _setControlMovement;
    private readonly ICallGateProvider<string>? _getConfig;
    private readonly ICallGateProvider<string, bool>? _setConfig;
    private readonly ICallGateProvider<string>? _getState;
    private bool _disposed;

    /// <summary>构造并注册机制避险外部 IPC 端点。</summary>
    public MechanicsIpcProvider(
        IDalamudPluginInterface plugins,
        Configuration configuration,
        MechanicsCoordinator? coordinator = null,
        MovementArbiter? movementArbiter = null,
        MechanicsPluginConflictGuard? conflictGuard = null,
        MechanicsControlService? controls = null)
    {
        ArgumentNullException.ThrowIfNull(plugins);
        ArgumentNullException.ThrowIfNull(configuration);

        _controls = controls ?? new MechanicsControlService(plugins, configuration, coordinator, movementArbiter, conflictGuard);

        try
        {
            _getEnabled = plugins.GetIpcProvider<bool>(GetEnabledChannel);
            _getEnabled.RegisterFunc(GetEnabled);
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"IPC registration failed for '{GetEnabledChannel}': {ex.Message}");
            _getEnabled = null;
        }

        try
        {
            _setEnabled = plugins.GetIpcProvider<bool, bool>(SetEnabledChannel);
            _setEnabled.RegisterFunc(SetEnabled);
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"IPC registration failed for '{SetEnabledChannel}': {ex.Message}");
            _setEnabled = null;
        }

        try
        {
            _getControlMovement = plugins.GetIpcProvider<bool>(GetControlMovementChannel);
            _getControlMovement.RegisterFunc(GetControlMovement);
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"IPC registration failed for '{GetControlMovementChannel}': {ex.Message}");
            _getControlMovement = null;
        }

        try
        {
            _setControlMovement = plugins.GetIpcProvider<bool, bool>(SetControlMovementChannel);
            _setControlMovement.RegisterFunc(SetControlMovement);
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"IPC registration failed for '{SetControlMovementChannel}': {ex.Message}");
            _setControlMovement = null;
        }

        try
        {
            _getConfig = plugins.GetIpcProvider<string>(GetConfigChannel);
            _getConfig.RegisterFunc(GetConfig);
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"IPC registration failed for '{GetConfigChannel}': {ex.Message}");
            _getConfig = null;
        }

        try
        {
            _setConfig = plugins.GetIpcProvider<string, bool>(SetConfigChannel);
            _setConfig.RegisterFunc(SetConfig);
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"IPC registration failed for '{SetConfigChannel}': {ex.Message}");
            _setConfig = null;
        }

        try
        {
            _getState = plugins.GetIpcProvider<string>(GetStateChannel);
            _getState.RegisterFunc(GetState);
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"IPC registration failed for '{GetStateChannel}': {ex.Message}");
            _getState = null;
        }
    }

    private bool GetEnabled() => !_disposed && _controls.GetEnabled();
    private bool SetEnabled(bool enabled) => !_disposed && _controls.SetEnabled(enabled);
    private bool GetControlMovement() => !_disposed && _controls.GetControlMovement();
    private bool SetControlMovement(bool enabled) => !_disposed && _controls.SetControlMovement(enabled);
    private string GetConfig() => _disposed ? "{}" : _controls.GetConfig();
    private bool SetConfig(string json) => !_disposed && _controls.SetConfig(json).Accepted;
    private string GetState() => _disposed ? "{}" : _controls.GetState();

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        TryUnregisterFunc(_getEnabled);
        TryUnregisterFunc(_setEnabled);
        TryUnregisterFunc(_getControlMovement);
        TryUnregisterFunc(_setControlMovement);
        TryUnregisterFunc(_getConfig);
        TryUnregisterFunc(_setConfig);
        TryUnregisterFunc(_getState);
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

    private static void TryUnregisterFunc<T1, TRet>(ICallGateProvider<T1, TRet>? provider)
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

}
