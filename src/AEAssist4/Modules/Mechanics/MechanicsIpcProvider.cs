using System.Text.Json;
using System.Text.Json.Nodes;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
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

    private readonly IDalamudPluginInterface _plugins;
    private readonly Configuration _configuration;
    private readonly MechanicsCoordinator? _coordinator;
    private readonly MovementArbiter? _movementArbiter;
    private readonly MechanicsPluginConflictGuard? _conflictGuard;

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
        MechanicsPluginConflictGuard? conflictGuard = null)
    {
        ArgumentNullException.ThrowIfNull(plugins);
        ArgumentNullException.ThrowIfNull(configuration);

        _plugins = plugins;
        _configuration = configuration;
        _coordinator = coordinator;
        _movementArbiter = movementArbiter;
        _conflictGuard = conflictGuard;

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

    private MechanicsSettings GetSettings()
    {
        var settings = _configuration.Mechanics ??= new MechanicsSettings();
        settings.Radar ??= new RadarUiSettings();
        return settings;
    }

    private bool IsConflictBlockedAndEnforce()
    {
        if (_conflictGuard?.EnforceAutoDisableIfBlocked(_configuration) != true)
            return false;

        _coordinator?.DeactivateIfConflictBlocked();
        return true;
    }

    private bool GetEnabled()
    {
        if (_disposed || IsConflictBlockedAndEnforce())
            return false;

        return GetSettings().Enabled;
    }

    private bool SetEnabled(bool enabled)
    {
        if (_disposed)
            return false;

        if (IsConflictBlockedAndEnforce())
            return !enabled;

        var settings = GetSettings();
        if (settings.Enabled == enabled)
            return true;

        settings.Enabled = enabled;
        settings.Normalize();
        _coordinator?.InvalidateEpoch();
        _configuration.Save(_plugins);
        CoreLogger.Info($"Mechanics IPC state: enabled={enabled}");
        return true;
    }

    private bool GetControlMovement() => !_disposed && GetSettings().ControlMovement;

    private bool SetControlMovement(bool controlMovement)
    {
        if (_disposed)
            return false;

        if (IsConflictBlockedAndEnforce() && controlMovement)
            return false;

        var settings = GetSettings();
        if (settings.ControlMovement == controlMovement)
            return true;

        settings.ControlMovement = controlMovement;
        settings.Normalize();
        _coordinator?.InvalidateEpoch();
        _configuration.Save(_plugins);
        CoreLogger.Info($"Mechanics IPC state: controlMovement={controlMovement}");
        return true;
    }

    private string GetConfig()
    {
        if (_disposed)
            return "{}";

        _ = IsConflictBlockedAndEnforce();
        return BuildConfigObject(GetSettings()).ToJsonString();
    }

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
        catch (JsonException)
        {
            return false;
        }

        var conflictBlocked = IsConflictBlockedAndEnforce();
        if (conflictBlocked && (patch.Enabled == true || patch.ControlMovement == true || patch.RadarEnabled == true))
            return false;

        var settings = GetSettings();
        var radar = settings.Radar!;
        var changed = false;

        if (patch.Enabled is { } enabled && settings.Enabled != enabled)
        {
            settings.Enabled = enabled;
            changed = true;
        }
        if (patch.ControlMovement is { } controlMovement && settings.ControlMovement != controlMovement)
        {
            settings.ControlMovement = controlMovement;
            changed = true;
        }
        if (patch.RadarEnabled is { } radarEnabled && radar.Enabled != radarEnabled)
        {
            radar.Enabled = radarEnabled;
            changed = true;
        }
        if (patch.SceneGuideEnabled is { } sceneGuideEnabled && radar.ShowWorld3DOverlay != sceneGuideEnabled)
        {
            radar.ShowWorld3DOverlay = sceneGuideEnabled;
            changed = true;
        }
        if (patch.AutoSprintEnabled is { } autoSprintEnabled && settings.AutoSprintEnabled != autoSprintEnabled)
        {
            settings.AutoSprintEnabled = autoSprintEnabled;
            changed = true;
        }
        if (patch.AutoApproachTargetInCombat is { } autoApproach && settings.AutoApproachTargetInCombat != autoApproach)
        {
            settings.AutoApproachTargetInCombat = autoApproach;
            changed = true;
        }
        if (patch.EnableTimelineChoreography is { } enableChoreography && settings.EnableTimelineChoreography != enableChoreography)
        {
            settings.EnableTimelineChoreography = enableChoreography;
            changed = true;
        }
        if (patch.AutoInteractInCombat is { } autoInteract && settings.AutoInteractInCombat != autoInteract)
        {
            settings.AutoInteractInCombat = autoInteract;
            changed = true;
        }
        if (patch.AutoUseMechanicDutyActions is { } autoDutyActions && settings.AutoUseMechanicDutyActions != autoDutyActions)
        {
            settings.AutoUseMechanicDutyActions = autoDutyActions;
            changed = true;
        }
        if (patch.AsyncSolverEnabled is { } asyncSolver && settings.AsyncSolverEnabled != asyncSolver)
        {
            settings.AsyncSolverEnabled = asyncSolver;
            changed = true;
        }
        if (patch.MobilityPolicy is { } mobilityPolicy && settings.MobilityPolicy != mobilityPolicy)
        {
            settings.MobilityPolicy = mobilityPolicy;
            changed = true;
        }
        if (patch.ActiveStrategyProfileId is { } strategyProfileId
            && !string.Equals(settings.ActiveStrategyProfileId, strategyProfileId, StringComparison.Ordinal))
        {
            settings.ActiveStrategyProfileId = strategyProfileId;
            changed = true;
        }
        if (patch.EnableOverworldEncounters is { } enableOverworld && settings.EnableOverworldEncounters != enableOverworld)
        {
            settings.EnableOverworldEncounters = enableOverworld;
            changed = true;
        }
        if (patch.OverworldMaturity is { } overworldMaturity && settings.OverworldMaturity != overworldMaturity)
        {
            settings.OverworldMaturity = overworldMaturity;
            changed = true;
        }
        if (patch.PreferBuiltInHunts is { } preferBuiltInHunts && settings.PreferBuiltInHunts != preferBuiltInHunts)
        {
            settings.PreferBuiltInHunts = preferBuiltInHunts;
            changed = true;
        }

        if (changed)
        {
            settings.Normalize();
            _coordinator?.InvalidateEpoch();
            _configuration.Save(_plugins);
            CoreLogger.Info(
                $"Mechanics IPC config updated: enabled={settings.Enabled}, controlMovement={settings.ControlMovement}, mobilityPolicy={settings.MobilityPolicy}");
        }

        return true;
    }

    private string GetState()
    {
        if (_disposed)
            return "{}";

        var conflictBlocked = IsConflictBlockedAndEnforce();
        var settings = GetSettings();
        var mobilityPolicy = NormalizeMobilityPolicy(settings.MobilityPolicy);
        var overworldMaturity = NormalizeOverworldMaturity(settings.OverworldMaturity);
        var effectivelyActive = !conflictBlocked && settings.ComputeIsEffectivelyActive();
        var isTakeoverConfigured = !conflictBlocked && settings.Enabled && settings.ControlMovement;
        var mode = conflictBlocked
            ? "ConflictBlocked"
            : !effectivelyActive
                ? "Idle"
                : isTakeoverConfigured
                    ? "Takeover"
                    : "VisualAssist";

        var enc = _coordinator?.GetEncounterDebugInfo();
        var stats = _coordinator?.GetSolveStats();
        var arbiterOwner = _movementArbiter?.Owner ?? MovementOwner.None;

        var state = new JsonObject
        {
            ["enabled"] = settings.Enabled,
            ["controlMovement"] = settings.ControlMovement,
            ["effectivelyActive"] = effectivelyActive,
            ["isTakeoverConfigured"] = isTakeoverConfigured,
            ["mode"] = mode,
            ["pluginConflictBlocked"] = conflictBlocked,
            ["conflictingPlugin"] = _conflictGuard?.ConflictingPluginName ?? string.Empty,
            ["territoryId"] = enc?.TerritoryId ?? 0u,
            ["dutyKey"] = enc?.DutyKey ?? string.Empty,
            ["activeStageId"] = enc?.ActiveStageId ?? string.Empty,
            ["activeStrategyId"] = enc?.ActiveStrategyId ?? string.Empty,
            ["isBossEngaged"] = _coordinator?.IsBossEngaged ?? false,
            ["activeHazardCount"] = _coordinator?.LastHazardCount ?? 0,
            ["takeoverActive"] = _coordinator?.LastTakeoverActive ?? false,
            ["takeoverReason"] = (_coordinator?.LastTakeoverReason ?? MechanicsTakeoverReason.None).ToString(),
            ["arbiterOwner"] = arbiterOwner.ToString(),
            ["asyncThreadRunning"] = stats?.IsAsyncThreadRunning ?? false,
            ["mobilityPolicy"] = (int)mobilityPolicy,
            ["mobilityPolicyName"] = mobilityPolicy.ToString(),
            ["overworldMaturity"] = (int)overworldMaturity,
            ["overworldMaturityName"] = overworldMaturity.ToString(),
            ["config"] = BuildConfigObject(settings),
        };
        return state.ToJsonString();
    }

    private static MobilityExecutionPolicy NormalizeMobilityPolicy(MobilityExecutionPolicy policy) =>
        Enum.IsDefined(policy) ? policy : MobilityExecutionPolicy.Conservative;

    private static OverworldMaturityPolicy NormalizeOverworldMaturity(OverworldMaturityPolicy maturity) =>
        Enum.IsDefined(maturity) ? maturity : OverworldMaturityPolicy.VerifiedOnly;

    private static JsonObject BuildConfigObject(MechanicsSettings settings) => new()
    {
        ["enabled"] = settings.Enabled,
        ["controlMovement"] = settings.ControlMovement,
        ["radarEnabled"] = settings.Radar?.Enabled ?? false,
        ["sceneGuideEnabled"] = settings.Radar?.ShowWorld3DOverlay ?? true,
        ["autoSprintEnabled"] = settings.AutoSprintEnabled,
        ["autoApproachTargetInCombat"] = settings.AutoApproachTargetInCombat,
        ["enableTimelineChoreography"] = settings.EnableTimelineChoreography,
        ["autoInteractInCombat"] = settings.AutoInteractInCombat,
        ["autoUseMechanicDutyActions"] = settings.AutoUseMechanicDutyActions,
        ["asyncSolverEnabled"] = settings.AsyncSolverEnabled,
        ["mobilityPolicy"] = (int)NormalizeMobilityPolicy(settings.MobilityPolicy),
        ["activeStrategyProfileId"] = MechanicsSettings.NormalizeStrategyProfileId(settings.ActiveStrategyProfileId),
        ["enableOverworldEncounters"] = settings.EnableOverworldEncounters,
        ["overworldMaturity"] = (int)NormalizeOverworldMaturity(settings.OverworldMaturity),
        ["preferBuiltInHunts"] = settings.PreferBuiltInHunts,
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
            else if (property.Name.Equals("controlMovement", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadBoolean(value, out var parsed)) return false;
                patch.ControlMovement = parsed;
            }
            else if (property.Name.Equals("radarEnabled", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadBoolean(value, out var parsed)) return false;
                patch.RadarEnabled = parsed;
            }
            else if (property.Name.Equals("sceneGuideEnabled", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadBoolean(value, out var parsed)) return false;
                patch.SceneGuideEnabled = parsed;
            }
            else if (property.Name.Equals("autoSprintEnabled", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadBoolean(value, out var parsed)) return false;
                patch.AutoSprintEnabled = parsed;
            }
            else if (property.Name.Equals("autoApproachTargetInCombat", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadBoolean(value, out var parsed)) return false;
                patch.AutoApproachTargetInCombat = parsed;
            }
            else if (property.Name.Equals("enableTimelineChoreography", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadBoolean(value, out var parsed)) return false;
                patch.EnableTimelineChoreography = parsed;
            }
            else if (property.Name.Equals("autoInteractInCombat", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadBoolean(value, out var parsed)) return false;
                patch.AutoInteractInCombat = parsed;
            }
            else if (property.Name.Equals("autoUseMechanicDutyActions", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadBoolean(value, out var parsed)) return false;
                patch.AutoUseMechanicDutyActions = parsed;
            }
            else if (property.Name.Equals("asyncSolverEnabled", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadBoolean(value, out var parsed)) return false;
                patch.AsyncSolverEnabled = parsed;
            }
            else if (property.Name.Equals("mobilityPolicy", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadMobilityPolicy(value, out var parsed)) return false;
                patch.MobilityPolicy = parsed;
            }
            else if (property.Name.Equals("activeStrategyProfileId", StringComparison.OrdinalIgnoreCase))
            {
                if (value.ValueKind != JsonValueKind.String) return false;
                var raw = value.GetString();
                if (string.IsNullOrWhiteSpace(raw)) return false;
                patch.ActiveStrategyProfileId = MechanicsSettings.NormalizeStrategyProfileId(raw);
            }
            else if (property.Name.Equals("enableOverworldEncounters", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadBoolean(value, out var parsed)) return false;
                patch.EnableOverworldEncounters = parsed;
            }
            else if (property.Name.Equals("overworldMaturity", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadOverworldMaturity(value, out var parsed)) return false;
                patch.OverworldMaturity = parsed;
            }
            else if (property.Name.Equals("preferBuiltInHunts", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadBoolean(value, out var parsed)) return false;
                patch.PreferBuiltInHunts = parsed;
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

    private static bool TryReadMobilityPolicy(JsonElement element, out MobilityExecutionPolicy policy)
    {
        if (element.ValueKind == JsonValueKind.Number)
        {
            if (element.TryGetInt32(out var raw) && raw is >= 0 and <= byte.MaxValue)
            {
                var candidate = (MobilityExecutionPolicy)raw;
                if (Enum.IsDefined(candidate))
                {
                    policy = candidate;
                    return true;
                }
            }

            policy = default;
            return false;
        }

        if (element.ValueKind == JsonValueKind.String)
        {
            var token = NormalizeEnumToken(element.GetString());
            if (string.Equals(token, "conservative", StringComparison.Ordinal))
            {
                policy = MobilityExecutionPolicy.Conservative;
                return true;
            }
            if (string.Equals(token, "aggressive", StringComparison.Ordinal))
            {
                policy = MobilityExecutionPolicy.Aggressive;
                return true;
            }
            if (string.Equals(token, "disabled", StringComparison.Ordinal))
            {
                policy = MobilityExecutionPolicy.Disabled;
                return true;
            }
        }

        policy = default;
        return false;
    }

    private static bool TryReadOverworldMaturity(JsonElement element, out OverworldMaturityPolicy maturity)
    {
        if (element.ValueKind == JsonValueKind.Number)
        {
            if (element.TryGetInt32(out var raw) && raw is >= 0 and <= byte.MaxValue)
            {
                var candidate = (OverworldMaturityPolicy)raw;
                if (Enum.IsDefined(candidate))
                {
                    maturity = candidate;
                    return true;
                }
            }

            maturity = default;
            return false;
        }

        if (element.ValueKind == JsonValueKind.String)
        {
            var token = NormalizeEnumToken(element.GetString());
            if (string.Equals(token, "verifiedonly", StringComparison.Ordinal))
            {
                maturity = OverworldMaturityPolicy.VerifiedOnly;
                return true;
            }
            if (string.Equals(token, "includecontributed", StringComparison.Ordinal))
            {
                maturity = OverworldMaturityPolicy.IncludeContributed;
                return true;
            }
            if (string.Equals(token, "includeallwip", StringComparison.Ordinal))
            {
                maturity = OverworldMaturityPolicy.IncludeAllWip;
                return true;
            }
        }

        maturity = default;
        return false;
    }

    private static string NormalizeEnumToken(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        Span<char> buffer = text.Length <= 64 ? stackalloc char[text.Length] : new char[text.Length];
        var count = 0;
        foreach (var ch in text)
        {
            if (ch is '_' or '-' || char.IsWhiteSpace(ch))
                continue;
            buffer[count++] = char.ToLowerInvariant(ch);
        }
        return new string(buffer[..count]);
    }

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
        catch (Exception)
        {
            // 忽略宿主接口在卸载期的重复注销或不支持异常。
        }
    }

    private static void TryUnregisterFunc<T1, TRet>(ICallGateProvider<T1, TRet>? provider)
    {
        try
        {
            provider?.UnregisterFunc();
        }
        catch (Exception)
        {
            // 忽略宿主接口在卸载期的重复注销或不支持异常。
        }
    }

    private struct ConfigPatch
    {
        public bool? Enabled;
        public bool? ControlMovement;
        public bool? RadarEnabled;
        public bool? SceneGuideEnabled;
        public bool? AutoSprintEnabled;
        public bool? AutoApproachTargetInCombat;
        public bool? EnableTimelineChoreography;
        public bool? AutoInteractInCombat;
        public bool? AutoUseMechanicDutyActions;
        public bool? AsyncSolverEnabled;
        public MobilityExecutionPolicy? MobilityPolicy;
        public string? ActiveStrategyProfileId;
        public bool? EnableOverworldEncounters;
        public OverworldMaturityPolicy? OverworldMaturity;
        public bool? PreferBuiltInHunts;
    }
}
