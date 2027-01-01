using AEAssist4.Framework.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using AEAssist4.Config;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Modules;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;

namespace AEAssist4.TargetSelector;

/// <summary>向外部插件暴露目标选择器状态查询与配置修改 IPC 端点。</summary>
internal sealed class TargetSelectorIpcProvider : IDisposable
{
    internal const string GetEnabledChannel = "AEAssist4.GetTargetSelectorEnabled";
    internal const string SetEnabledChannel = "AEAssist4.SetTargetSelectorEnabled";
    internal const string GetPriorityChannel = "AEAssist4.GetTargetSelectorPriority";
    internal const string SetPriorityChannel = "AEAssist4.SetTargetSelectorPriority";
    internal const string GetConfigChannel = "AEAssist4.GetTargetSelectorConfig";
    internal const string SetConfigChannel = "AEAssist4.SetTargetSelectorConfig";
    internal const string GetStateChannel = "AEAssist4.GetTargetSelectorState";

    private readonly IDalamudPluginInterface _plugins;
    private readonly Configuration _configuration;
    private readonly ICombatFrameTargetSelector? _targetSelector;
    private readonly ICallGateProvider<bool>? _getEnabled;
    private readonly ICallGateProvider<bool, object?>? _setEnabled;
    private readonly ICallGateProvider<int>? _getPriority;
    private readonly ICallGateProvider<int, bool>? _setPriority;
    private readonly ICallGateProvider<string>? _getConfig;
    private readonly ICallGateProvider<string, bool>? _setConfig;
    private readonly ICallGateProvider<string>? _getState;
    private bool _disposed;

    public TargetSelectorIpcProvider(
        IDalamudPluginInterface plugins,
        Configuration configuration,
        ICombatFrameTargetSelector? targetSelector = null)
    {
        ArgumentNullException.ThrowIfNull(plugins);
        ArgumentNullException.ThrowIfNull(configuration);

        _plugins = plugins;
        _configuration = configuration;
        _targetSelector = targetSelector;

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
            _setEnabled = plugins.GetIpcProvider<bool, object?>(SetEnabledChannel);
            _setEnabled.RegisterAction(SetEnabled);
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"IPC registration failed for '{SetEnabledChannel}': {ex.Message}");
            _setEnabled = null;
        }

        try
        {
            _getPriority = plugins.GetIpcProvider<int>(GetPriorityChannel);
            _getPriority.RegisterFunc(GetPriority);
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"IPC registration failed for '{GetPriorityChannel}': {ex.Message}");
            _getPriority = null;
        }

        try
        {
            _setPriority = plugins.GetIpcProvider<int, bool>(SetPriorityChannel);
            _setPriority.RegisterFunc(SetPriority);
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"IPC registration failed for '{SetPriorityChannel}': {ex.Message}");
            _setPriority = null;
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

    private TargetSelectorSettings GetSettings() => _configuration.TargetSelector ??= new TargetSelectorSettings();

    private bool GetEnabled() => !_disposed && GetSettings().Enabled;

    private void SetEnabled(bool enabled)
    {
        if (_disposed)
            return;

        var settings = GetSettings();
        if (settings.Enabled == enabled)
            return;

        settings.Enabled = enabled;
        _configuration.Save(_plugins);
        _targetSelector?.InvalidateEvaluationThrottle();
        CoreLogger.Info($"Target selector IPC state: enabled={enabled}");
    }

    private int GetPriority() => _disposed ? (int)TargetSelectorPriority.Nearest : (int)GetSettings().Priority.Normalize();

    private bool SetPriority(int value)
    {
        if (_disposed)
            return false;

        var priority = (TargetSelectorPriority)value;
        if (!Enum.IsDefined(priority))
            return false;

        var settings = GetSettings();
        if (settings.Priority == priority)
            return true;

        settings.Priority = priority;
        _configuration.Save(_plugins);
        _targetSelector?.InvalidateEvaluationThrottle();
        CoreLogger.Info($"Target selector IPC state: priority={priority}");
        return true;
    }

    private string GetConfig() => _disposed ? "{}" : BuildConfigObject(GetSettings()).ToJsonString();

    private bool SetConfig(string json)
    {
        if (_disposed || string.IsNullOrWhiteSpace(json))
            return false;

        ConfigPatch patch;
        try
        {
            using var document = JsonDocument.Parse(json);
            if (!TryParseConfigPatch(document.RootElement, out patch))
                return false;
        }
        catch (JsonException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return false;
        }

        var settings = GetSettings();
        var changed = false;

        if (patch.Enabled is { } enabled && settings.Enabled != enabled)
        {
            settings.Enabled = enabled;
            changed = true;
        }
        if (patch.DisableOnDeath is { } disableOnDeath && settings.DisableOnDeath != disableOnDeath)
        {
            settings.DisableOnDeath = disableOnDeath;
            changed = true;
        }
        if (patch.PrioritizeAttackMarkers is { } prioritizeAttackMarkers && settings.PrioritizeAttackMarkers != prioritizeAttackMarkers)
        {
            settings.PrioritizeAttackMarkers = prioritizeAttackMarkers;
            changed = true;
        }
        if (patch.ExcludeIgnoreMarkedTargets is { } excludeIgnoreMarkedTargets && settings.ExcludeIgnoreMarkedTargets != excludeIgnoreMarkedTargets)
        {
            settings.ExcludeIgnoreMarkedTargets = excludeIgnoreMarkedTargets;
            changed = true;
        }
        if (patch.ExcludeTrainingDummies is { } excludeTrainingDummies && settings.ExcludeTrainingDummies != excludeTrainingDummies)
        {
            settings.ExcludeTrainingDummies = excludeTrainingDummies;
            changed = true;
        }
        if (patch.AllowUnengagedInDeepDungeon is { } allowUnengaged && settings.AllowUnengagedInDeepDungeon != allowUnengaged)
        {
            settings.AllowUnengagedInDeepDungeon = allowUnengaged;
            changed = true;
        }
        if (patch.KeepCurrentTarget is { } keepCurrentTarget && settings.KeepCurrentTarget != keepCurrentTarget)
        {
            settings.KeepCurrentTarget = keepCurrentTarget;
            changed = true;
        }
        if (patch.AttackEnemiesWhileTargetingAlly is { } attackWhileAlly && settings.AttackEnemiesWhileTargetingAlly != attackWhileAlly)
        {
            settings.AttackEnemiesWhileTargetingAlly = attackWhileAlly;
            changed = true;
        }
        if (patch.Priority is { } priority && settings.Priority != priority)
        {
            settings.Priority = priority;
            changed = true;
        }

        if (changed)
        {
            _configuration.Save(_plugins);
            _targetSelector?.InvalidateEvaluationThrottle();
            CoreLogger.Info($"Target selector IPC config updated: enabled={settings.Enabled}, priority={settings.Priority}");
        }

        return true;
    }

    private string GetState()
    {
        if (_disposed)
            return "{}";

        var settings = GetSettings();
        var runtime = _targetSelector?.RuntimeState ?? TargetSelectorRuntimeState.Empty;
        var isSuspended = runtime.IsExternalSuspended || runtime.IsTimelineSuspended;
        var priority = settings.Priority.Normalize();

        var state = new JsonObject
        {
            ["enabled"] = settings.Enabled,
            ["isActive"] = settings.Enabled && !isSuspended,
            ["isSuspended"] = isSuspended,
            ["isExternalSuspended"] = runtime.IsExternalSuspended,
            ["isTimelineSuspended"] = runtime.IsTimelineSuspended,
            ["activeScene"] = string.IsNullOrEmpty(runtime.ActiveScene) ? "None" : runtime.ActiveScene,
            ["automaticTargetObjectId"] = runtime.AutomaticTargetObjectId,
            ["virtualAttackTargetObjectId"] = runtime.VirtualAttackTargetObjectId,
            ["lastSelectionIsVirtualTarget"] = runtime.LastSelectionIsVirtualTarget,
            ["lastSwitchTriggeredByDutyRule"] = runtime.LastSwitchTriggeredByDutyRule,
            ["lastSwitchDutyRuleNameKey"] = runtime.LastSwitchDutyRuleNameKey,
            ["priority"] = (int)priority,
            ["priorityName"] = priority.ToString(),
            ["timelinePriorityOverride"] = runtime.TimelinePriorityOverride.ToString(),
            ["config"] = BuildConfigObject(settings),
        };
        return state.ToJsonString();
    }

    private static JsonObject BuildConfigObject(TargetSelectorSettings settings) => new()
    {
        ["enabled"] = settings.Enabled,
        ["disableOnDeath"] = settings.DisableOnDeath,
        ["prioritizeAttackMarkers"] = settings.PrioritizeAttackMarkers,
        ["excludeIgnoreMarkedTargets"] = settings.ExcludeIgnoreMarkedTargets,
        ["excludeTrainingDummies"] = settings.ExcludeTrainingDummies,
        ["allowUnengagedInDeepDungeon"] = settings.AllowUnengagedInDeepDungeon,
        ["keepCurrentTarget"] = settings.KeepCurrentTarget,
        ["attackEnemiesWhileTargetingAlly"] = settings.AttackEnemiesWhileTargetingAlly,
        ["priority"] = (int)settings.Priority.Normalize(),
    };

    private static bool TryParseConfigPatch(JsonElement root, out ConfigPatch patch)
    {
        patch = default;
        if (root.ValueKind != JsonValueKind.Object)
            return false;

        foreach (var property in root.EnumerateObject())
        {
            var value = property.Value;
            if (property.Name.Equals("enabled", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadBoolean(value, out var parsed)) return false;
                patch.Enabled = parsed;
            }
            else if (property.Name.Equals("disableOnDeath", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadBoolean(value, out var parsed)) return false;
                patch.DisableOnDeath = parsed;
            }
            else if (property.Name.Equals("prioritizeAttackMarkers", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadBoolean(value, out var parsed)) return false;
                patch.PrioritizeAttackMarkers = parsed;
            }
            else if (property.Name.Equals("excludeIgnoreMarkedTargets", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadBoolean(value, out var parsed)) return false;
                patch.ExcludeIgnoreMarkedTargets = parsed;
            }
            else if (property.Name.Equals("excludeTrainingDummies", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadBoolean(value, out var parsed)) return false;
                patch.ExcludeTrainingDummies = parsed;
            }
            else if (property.Name.Equals("allowUnengagedInDeepDungeon", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadBoolean(value, out var parsed)) return false;
                patch.AllowUnengagedInDeepDungeon = parsed;
            }
            else if (property.Name.Equals("keepCurrentTarget", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadBoolean(value, out var parsed)) return false;
                patch.KeepCurrentTarget = parsed;
            }
            else if (property.Name.Equals("attackEnemiesWhileTargetingAlly", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadBoolean(value, out var parsed)) return false;
                patch.AttackEnemiesWhileTargetingAlly = parsed;
            }
            else if (property.Name.Equals("priority", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadPriority(value, out var parsed)) return false;
                patch.Priority = parsed;
            }
            else
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryReadBoolean(JsonElement element, out bool value)
    {
        if (element.ValueKind == JsonValueKind.True)
        {
            value = true;
            return true;
        }
        if (element.ValueKind == JsonValueKind.False)
        {
            value = false;
            return true;
        }

        value = false;
        return false;
    }

    private static bool TryReadPriority(JsonElement element, out TargetSelectorPriority priority)
    {
        if (element.ValueKind == JsonValueKind.Number)
        {
            if (element.TryGetInt32(out var raw) && Enum.IsDefined((TargetSelectorPriority)raw))
            {
                priority = (TargetSelectorPriority)raw;
                return true;
            }

            priority = default;
            return false;
        }

        if (element.ValueKind == JsonValueKind.String)
            return TargetSelectorPriorityExtensions.TryParse(element.GetString(), out priority);

        priority = default;
        return false;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        TryUnregisterFunc(_getEnabled);
        TryUnregisterAction(_setEnabled);
        TryUnregisterFunc(_getPriority);
        TryUnregisterFunc(_setPriority);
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

    private struct ConfigPatch
    {
        public bool? Enabled;
        public bool? DisableOnDeath;
        public bool? PrioritizeAttackMarkers;
        public bool? ExcludeIgnoreMarkedTargets;
        public bool? ExcludeTrainingDummies;
        public bool? AllowUnengagedInDeepDungeon;
        public bool? KeepCurrentTarget;
        public bool? AttackEnemiesWhileTargetingAlly;
        public TargetSelectorPriority? Priority;
    }
}
