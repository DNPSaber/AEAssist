using System.Text.Json;
using System.Text.Json.Nodes;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework.Log;
using AEAssist4.Movement;
using Dalamud.Plugin;

namespace AEAssist4.Mechanics;

/// <summary>机制 IPC 与当次绘制门面共用的配置校验、冲突保护与持久化入口。</summary>
[Service]
internal sealed class MechanicsControlService : IMechanicsControlService
{
    private readonly IDalamudPluginInterface _plugins;
    private readonly Configuration _configuration;
    private readonly MechanicsCoordinator? _coordinator;
    private readonly MovementArbiter? _movementArbiter;
    private readonly MechanicsPluginConflictGuard? _conflictGuard;

    public MechanicsControlService(
        IDalamudPluginInterface plugins,
        Configuration configuration,
        MechanicsCoordinator? coordinator = null,
        MovementArbiter? movementArbiter = null,
        MechanicsPluginConflictGuard? conflictGuard = null)
    {
        _plugins = plugins ?? throw new ArgumentNullException(nameof(plugins));
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _coordinator = coordinator;
        _movementArbiter = movementArbiter;
        _conflictGuard = conflictGuard;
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

    internal bool GetEnabled()
    {
        if (IsConflictBlockedAndEnforce())
            return false;

        return GetSettings().Enabled;
    }

    internal bool SetEnabled(bool enabled)
    {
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

    internal bool GetControlMovement() => GetSettings().ControlMovement;

    internal bool SetControlMovement(bool controlMovement)
    {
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

    public string GetConfig()
    {
        _ = IsConflictBlockedAndEnforce();
        return BuildConfigObject(GetSettings()).ToJsonString();
    }

    public HostSettingWriteResult SetConfig(string json)
        => TryParseConfigPatch(json, out var patch)
            ? ApplyConfigPatch(patch)
            : new(HostSettingWriteOutcome.InvalidValue);

    internal static bool TryParseConfigPatch(string json, out ConfigPatch patch)
    {
        patch = default;
        if (string.IsNullOrWhiteSpace(json))
            return false;
        try
        {
            using var document = JsonDocument.Parse(json);
            return TryParseConfigPatch(document.RootElement, out patch);
        }
        catch (JsonException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return false;
        }
    }

    internal HostSettingWriteResult ApplyConfigPatch(ConfigPatch patch)
    {
        var conflictBlocked = IsConflictBlockedAndEnforce();
        if (conflictBlocked && (patch.Enabled == true || patch.ControlMovement == true || patch.RadarEnabled == true))
            return new(HostSettingWriteOutcome.Unavailable);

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
        if (patch.ShowFuturePathSegments is { } showFuturePathSegments && radar.ShowFuturePathSegments != showFuturePathSegments)
        {
            radar.ShowFuturePathSegments = showFuturePathSegments;
            changed = true;
        }
        if (patch.ShowKnockbackChevrons is { } showKnockbackChevrons && radar.ShowKnockbackChevrons != showKnockbackChevrons)
        {
            radar.ShowKnockbackChevrons = showKnockbackChevrons;
            changed = true;
        }
        if (patch.ShowTraversalGuides is { } showTraversalGuides && radar.ShowTraversalGuides != showTraversalGuides)
        {
            radar.ShowTraversalGuides = showTraversalGuides;
            changed = true;
        }
        if (patch.ShowBossHitboxRings is { } showBossHitboxRings && radar.ShowBossHitboxRings != showBossHitboxRings)
        {
            radar.ShowBossHitboxRings = showBossHitboxRings;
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

        return new(HostSettingWriteOutcome.Accepted);
    }

    public string GetState()
    {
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
        ["showFuturePathSegments"] = settings.Radar?.ShowFuturePathSegments ?? true,
        ["showKnockbackChevrons"] = settings.Radar?.ShowKnockbackChevrons ?? true,
        ["showTraversalGuides"] = settings.Radar?.ShowTraversalGuides ?? true,
        ["showBossHitboxRings"] = settings.Radar?.ShowBossHitboxRings ?? true,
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
            else if (property.Name.Equals("showFuturePathSegments", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadBoolean(value, out var parsed)) return false;
                patch.ShowFuturePathSegments = parsed;
            }
            else if (property.Name.Equals("showKnockbackChevrons", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadBoolean(value, out var parsed)) return false;
                patch.ShowKnockbackChevrons = parsed;
            }
            else if (property.Name.Equals("showTraversalGuides", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadBoolean(value, out var parsed)) return false;
                patch.ShowTraversalGuides = parsed;
            }
            else if (property.Name.Equals("showBossHitboxRings", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryReadBoolean(value, out var parsed)) return false;
                patch.ShowBossHitboxRings = parsed;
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

    internal struct ConfigPatch
    {
        public bool? Enabled;
        public bool? ControlMovement;
        public bool? RadarEnabled;
        public bool? SceneGuideEnabled;
        public bool? ShowFuturePathSegments;
        public bool? ShowKnockbackChevrons;
        public bool? ShowTraversalGuides;
        public bool? ShowBossHitboxRings;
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

        internal Dictionary<string, object> GetValues()
        {
            var values = new Dictionary<string, object>(StringComparer.Ordinal);
            if (Enabled is { } valueEnabled) values.Add(nameof(Enabled), valueEnabled);
            if (ControlMovement is { } valueControlMovement) values.Add(nameof(ControlMovement), valueControlMovement);
            if (RadarEnabled is { } valueRadarEnabled) values.Add(nameof(RadarEnabled), valueRadarEnabled);
            if (SceneGuideEnabled is { } valueSceneGuideEnabled) values.Add(nameof(SceneGuideEnabled), valueSceneGuideEnabled);
            if (ShowFuturePathSegments is { } valueShowFuturePathSegments) values.Add(nameof(ShowFuturePathSegments), valueShowFuturePathSegments);
            if (ShowKnockbackChevrons is { } valueShowKnockbackChevrons) values.Add(nameof(ShowKnockbackChevrons), valueShowKnockbackChevrons);
            if (ShowTraversalGuides is { } valueShowTraversalGuides) values.Add(nameof(ShowTraversalGuides), valueShowTraversalGuides);
            if (ShowBossHitboxRings is { } valueShowBossHitboxRings) values.Add(nameof(ShowBossHitboxRings), valueShowBossHitboxRings);
            if (AutoSprintEnabled is { } valueAutoSprintEnabled) values.Add(nameof(AutoSprintEnabled), valueAutoSprintEnabled);
            if (AutoApproachTargetInCombat is { } valueAutoApproachTargetInCombat) values.Add(nameof(AutoApproachTargetInCombat), valueAutoApproachTargetInCombat);
            if (EnableTimelineChoreography is { } valueEnableTimelineChoreography) values.Add(nameof(EnableTimelineChoreography), valueEnableTimelineChoreography);
            if (AutoInteractInCombat is { } valueAutoInteractInCombat) values.Add(nameof(AutoInteractInCombat), valueAutoInteractInCombat);
            if (AutoUseMechanicDutyActions is { } valueAutoUseMechanicDutyActions) values.Add(nameof(AutoUseMechanicDutyActions), valueAutoUseMechanicDutyActions);
            if (AsyncSolverEnabled is { } valueAsyncSolverEnabled) values.Add(nameof(AsyncSolverEnabled), valueAsyncSolverEnabled);
            if (MobilityPolicy is { } valueMobilityPolicy) values.Add(nameof(MobilityPolicy), valueMobilityPolicy);
            if (ActiveStrategyProfileId is { } valueActiveStrategyProfileId) values.Add(nameof(ActiveStrategyProfileId), valueActiveStrategyProfileId);
            if (EnableOverworldEncounters is { } valueEnableOverworldEncounters) values.Add(nameof(EnableOverworldEncounters), valueEnableOverworldEncounters);
            if (OverworldMaturity is { } valueOverworldMaturity) values.Add(nameof(OverworldMaturity), valueOverworldMaturity);
            if (PreferBuiltInHunts is { } valuePreferBuiltInHunts) values.Add(nameof(PreferBuiltInHunts), valuePreferBuiltInHunts);
            return values;
        }
    }
}
