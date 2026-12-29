using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using System.Text;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.ContentPacks;
using AEAssist4.Framework;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.Services;
using AEAssist4.Scripting;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.CombatRoutine;

// 时间轴会话协调器：负责场景/ACR 候选发现、外部轴加载、异步 C# 脚本编译协调、战后复盘与爆发暂缓控制。
[Service]
public sealed class TimelineSessionCoordinator : IDisposable
{
    private readonly EncounterTimelineLoader _timelineLoader;
    private readonly IDalamudPluginInterface _pluginInterface;
    // ACR 可读的当前时间轴快照。写入只在这里；ACR 经 ICombatTimeline 读到同一份对象。
    private readonly CombatTimelineService? _timelineSnapshot;
    private readonly FrameworkDispatcher? _dispatcher;
    private readonly IClock? _clock;
    private readonly bool _allowAsyncScriptCompilation;
    private readonly string _runtimeRoot;
    private readonly string _pluginConfigDirectory;
    private readonly RuntimePathLayout? _pathLayout;
    private readonly Configuration? _configuration;
    private readonly ICombatFrameTargetSelector? _targetSelector;
    private readonly IToastGui? _toastGui;
    private readonly ITimelineTurretGuidanceChannel? _turretGuidance;
    private readonly ITimelinePositionalGuidanceChannel? _positionalGuidance;
    private readonly IMobilityLeaseChannel? _mobilityLease;
    private readonly Action<string, TimelineNotifyKind> _notifySink;
    private readonly TimelineFightRecapTracker _recapTracker = new();

    private AsyncScriptCompileCoordinator? _scriptCompileCoordinator;
    private bool _disposed;
    private bool _timelineHoldsBurst;
    private bool _scopeHoldsBurst;
    private bool _timelineHoldsInterrupt;
    private bool _timelineHoldsAoe;
    private PackageSessionKey _timelineOwner;
    private string? _activeRotationKey;
    private uint _lastTerritoryId;
    private TimelinePublication? _activeTimeline;
    // 当前场景下属于当前 rotation 的候选（按显示名排过序）。UI 用它渲染下拉。
    private IReadOnlyList<TimelineCandidate> _timelineCandidates = [];
    private IReadOnlyList<string> _timelineCandidateNames = [];
    // 当前激活职业时间轴声明的受控策略选项与生效取值（稳态只读，零 UI 分配）。
    private TimelineOptionDefinition[] _activeOptions = [];
    private readonly Dictionary<string, string> _activeOptionValues = new(StringComparer.Ordinal);
    private string[] _activePhaseIds = [];
    // 用户指定的候选显示名（支持按 (territoryId, acrId) 持久化）；null = 自动取第一份。
    private string? _timelineOverride;
    // 上一次据此解析过时间轴的 override 值——它变了就得重新挑一份。
    private string? _appliedTimelineOverride;
    private string? _activeTimelineName;
    private TimelineCandidate? _activeCandidate;
    private TimelineScriptHost? _scriptHost;
    private EncounterSensorHost? _encounterSensorHost;
    private bool _timelineReloadRequested;
    private bool _legacyDirectoriesWarned;
    private string? _activeTimelineFilePath;
    private EncounterTimelineLoadOutcome _lastTimelineOutcome;
    private string? _lastTimelineDiagnostic;
    private TimelinePhaseState _lastObservedPhaseState;
    private string? _lastTrackedPhaseId;
    private long _lastObservedRunGeneration;
    private bool _scriptTripRecorded;
    // 阶段作用域清理标记：预推进已为某次 (run, transitionCount) 清过旧作用域时，后置 Tick 不重复清。
    private long _phaseScopesClearedRun = -1;
    private int _phaseScopesClearedTransitionCount = -1;
    // 早期阶段策略输出的所有权：只撤销自己写入且未被旧脚本覆写的覆写/暂缓/预站位。
    private bool _earlyPriorityOwned;
    private bool _earlyAutoTargetOwned;
    private bool _earlyPrePositionOwned;
    private string? _earlyPriorityOwnerId;
    private string? _earlyAutoTargetOwnerId;
    private string? _earlyPrePositionOwnerId;
    // 时间轴两条静默 continue 各一个集合：键直接取包内的声明键（已存在的字符串），不拼新的。
    private LogOnceSet _timelineHotkeyMissGate;
    private LogOnceSet _timelineRequestMissGate;
    // 时间轴命令被拒后的窗口内重试：同一命令按 2 秒节流提示，不重复记复盘。
    private LogChangeGate _timelineCommandRejectGate;

    [ActivatorUtilitiesConstructor]
    public TimelineSessionCoordinator(
        EncounterTimelineLoader timelineLoader,
        IDalamudPluginInterface pluginInterface,
        CombatTimelineService? timelineSnapshot = null,
        FrameworkDispatcher? frameworkDispatcher = null,
        IClock? clock = null,
        RuntimePathLayout? pathLayout = null,
        Configuration? configuration = null,
        ICombatFrameTargetSelector? targetSelector = null,
        IToastGui? toastGui = null,
        ITimelineTurretGuidanceChannel? turretGuidance = null,
        IMobilityLeaseChannel? mobilityLease = null,
        ITimelinePositionalGuidanceChannel? positionalGuidance = null)
    {
        _timelineLoader = timelineLoader;
        _pluginInterface = pluginInterface;
        _timelineSnapshot = timelineSnapshot;
        _dispatcher = frameworkDispatcher;
        _clock = clock;
        _allowAsyncScriptCompilation = frameworkDispatcher is not null && (clock is null or Clock);
        _pathLayout = pathLayout;
        _configuration = configuration;
        _targetSelector = targetSelector;
        _toastGui = toastGui;
        _turretGuidance = turretGuidance;
        _positionalGuidance = positionalGuidance;
        _mobilityLease = mobilityLease;
        _notifySink = EmitTimelineNotification;
        _runtimeRoot = pathLayout?.RuntimeRoot
            ?? pluginInterface.AssemblyLocation?.Directory?.FullName
            ?? Path.GetDirectoryName(typeof(TimelineSessionCoordinator).Assembly.Location)
            ?? AppContext.BaseDirectory;
        _pluginConfigDirectory = pluginInterface.GetPluginConfigDirectory();
    }

    public IReadOnlyList<string> CandidateNames => _timelineCandidateNames;
    public IReadOnlyList<TimelineCandidate> Candidates => _timelineCandidates;
    public int CandidateCount => _timelineCandidates.Count;
    public string? ActiveTimelineName => _activeTimelineName;
    public IReadOnlyList<TimelineOptionDefinition> ActiveOptions => _activeOptions;
    public IReadOnlyList<string> ActivePhaseIds => _activePhaseIds;
    public bool HoldsBurst => _timelineHoldsBurst || _scopeHoldsBurst;
    public bool HoldsInterrupt => _timelineHoldsInterrupt;
    public bool HoldsAoe => _timelineHoldsAoe;
    internal TimelineSchedule? CurrentSchedule => _activeTimeline?.Schedule;
    internal TimelinePhaseState CurrentPhaseState => _lastObservedPhaseState;

    /// <summary>官方内容包目录（<c>Packs/_official</c>，时间轴位于 <c>duties/&lt;dutyKey&gt;/timeline/</c>）；不再有用户/第三方时间轴仓库根。</summary>
    public string EffectiveTimelinesDirectory =>
        _pathLayout?.OfficialPackDirectory
        ?? RuntimePathLayout.Resolve(_runtimeRoot, _pluginConfigDirectory).OfficialPackDirectory;

    /// <summary>旧只读内置时间轴根已移除；保留属性以兼容查询，恒为 null。</summary>
    public string? EffectiveBundledTimelinesDirectory => null;

    public void SelectTimeline(string? candidateName)
    {
        _timelineOverride = string.IsNullOrWhiteSpace(candidateName) ? null : candidateName;
        if (_configuration is not null
            && _lastTerritoryId != 0
            && !string.IsNullOrWhiteSpace(_activeRotationKey)
            && _configuration.CombatRoutine.SetSelectedTimeline(_lastTerritoryId, _activeRotationKey, _timelineOverride))
        {
            _configuration.Save(_pluginInterface);
        }
    }

    /// <summary>读取当前生效时间轴指定策略选项的值（未声明时返回空字符串）。</summary>
    public string GetOptionValue(string key)
        => !string.IsNullOrEmpty(key) && _activeOptionValues.TryGetValue(key, out var val) ? val : string.Empty;

    /// <summary>更新当前生效时间轴指定策略选项的值并按 (territoryId, acrId, timelineId) 持久化。</summary>
    public bool SetOptionValue(string key, string value)
    {
        if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(value))
            return false;

        TimelineOptionDefinition? matched = null;
        for (var i = 0; i < _activeOptions.Length; i++)
        {
            if (string.Equals(_activeOptions[i].Key, key, StringComparison.Ordinal))
            {
                matched = _activeOptions[i];
                break;
            }
        }
        if (matched is null || !IsAllowedOptionValue(matched.AllowedValues, value))
            return false;

        _activeOptionValues[key] = value;
        _scriptHost?.SetOptionValue(key, value);

        if (_configuration is not null
            && _lastTerritoryId != 0
            && !string.IsNullOrWhiteSpace(_activeRotationKey)
            && !string.IsNullOrWhiteSpace(_activeTimelineName)
            && _configuration.CombatRoutine.SetTimelineOption(_lastTerritoryId, _activeRotationKey, _activeTimelineName, key, value))
        {
            _configuration.Save(_pluginInterface);
        }
        return true;
    }

    /// <summary>仅限调试或模拟器使用的手动阶段跳转入口；普通生产战斗中禁止调用。</summary>
    public bool TryDebugJumpToPhase(
        TimelineInterpreter timeline,
        string phaseId,
        long nowMs,
        long entryOffsetMs = 0,
        bool isDebugOrSimulator = false)
    {
        if (!isDebugOrSimulator || _activeTimeline is null || !timeline.TryDebugJumpToPhase(phaseId, nowMs, entryOffsetMs))
            return false;

        ClearPhaseBoundTimelineScopes(timeline);
        var phaseState = timeline.PhaseState;
        _lastTrackedPhaseId = phaseState.PhaseId;
        _phaseScopesClearedRun = timeline.RunGeneration;
        _phaseScopesClearedTransitionCount = phaseState.TransitionCount;
        PublishPhaseObservation(timeline, phaseState, timeline.DowntimeForecast);
        return true;
    }

    public void SetTimelinesDirectory(string directory)
    {
        // 全量迁移后时间轴只来自官方内容包；旧仓库/第三方目录覆盖已退役。保留空实现兼容调用方。
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
    }

    public void Reload()
    {
        ContentPackLocator.InvalidateCache();
        _timelineReloadRequested = true;
    }

    public TimelineRuntimeStatus GetStatus()
    {
        var scriptState = _scriptHost switch
        {
            null => TimelineScriptRuntimeState.None,
            { IsTripped: true } => TimelineScriptRuntimeState.Tripped,
            _ => TimelineScriptRuntimeState.Active,
        };
        var currentPhase = FindPhase(_activeTimeline?.Schedule?.PhaseGraph, _lastObservedPhaseState.PhaseId);
        return new TimelineRuntimeStatus(
            _activeTimelineName,
            _activeTimelineFilePath,
            _lastTimelineOutcome,
            _lastTimelineDiagnostic,
            _lastObservedPhaseState.PhaseId,
            _lastObservedPhaseState.PhaseElapsedMs,
            scriptState,
            _scriptHost?.TripReason,
            EffectiveTimelinesDirectory,
            _recapTracker.Count,
            _activeCandidate?.Title,
            _activeCandidate?.TitleI18n,
            _activeCandidate?.TerritoryId,
            currentPhase?.Name,
            currentPhase?.NameI18n,
            _activeCandidate?.RepositoryId,
            _activeCandidate?.RepositoryDisplayName,
            _activeCandidate?.RepositoryDisplayNameI18n);
    }

    public string BuildRecapMarkdown() => _recapTracker.BuildMarkdownSummary(GetStatus());

    public string BuildRecapMarkdown(Func<string, object?[], string>? localize, string? lang = null)
        => _recapTracker.BuildMarkdownSummary(GetStatus(), localize, lang);

    private static TimelinePhase? FindPhase(TimelinePhaseGraph? graph, string? phaseId)
    {
        if (graph is null || string.IsNullOrWhiteSpace(phaseId))
            return null;

        var phases = graph.Phases;
        for (var i = 0; i < phases.Count; i++)
        {
            if (string.Equals(phases[i].Id, phaseId, StringComparison.Ordinal))
                return phases[i];
        }

        return null;
    }

    public void ResetDispatchGates()
    {
        _timelineHotkeyMissGate.Reset();
        _timelineRequestMissGate.Reset();
        _timelineCommandRejectGate.Reset();
    }

    /// <summary>在当帧 Trust 消费者之前加载时间轴并同步只读阶段状态（不派发时间轴命令/开关），消除 1 帧阶段错位。</summary>
    public void SyncPhaseStateBeforeFrameConsumers(in CombatFrame frame, LoadedRotation active, TimelineInterpreter timeline)
    {
        EnsureTimelineLoaded(in frame, active, timeline);
        _timelineSnapshot?.Set(_activeTimeline?.Schedule);
        if (_activeTimeline is null)
            return;

        if (timeline.TryPreAdvancePhase(in frame, _encounterSensorHost, out var phaseState, out var forecast))
        {
            PublishPhaseObservation(timeline, phaseState, forecast);
            if (timeline.RunGeneration != _lastObservedRunGeneration)
            {
                // run 复位（换会话/脱战重进）：先撤销全部旧作用域，再允许新 run 的同名阶段 offset=0。
                ClearAllTimelineScopes();
                _timelineHoldsBurst = false;
                _scopeHoldsBurst = false;
                _timelineHoldsInterrupt = false;
                _timelineHoldsAoe = false;
                _lastObservedRunGeneration = timeline.RunGeneration;
                _lastTrackedPhaseId = null;
                _scriptTripRecorded = false;
                _recapTracker.Reset(_activeTimelineName, active.Identity.RotationId.Value, frame.Header.TerritoryId);
                _phaseScopesClearedRun = timeline.RunGeneration;
                _phaseScopesClearedTransitionCount = -1;
            }
            else if (timeline.PhaseTransitionedThisTick
                && (_phaseScopesClearedRun != timeline.RunGeneration
                    || _phaseScopesClearedTransitionCount != phaseState.TransitionCount))
            {
                // 阶段变化清旧作用域租约/请求，再允许新阶段 offset=0 的早期策略与监听生效。
                ClearPhaseBoundTimelineScopes(timeline);
                _phaseScopesClearedRun = timeline.RunGeneration;
                _phaseScopesClearedTransitionCount = phaseState.TransitionCount;
            }
        }
    }

    /// <summary>把同一次观测的 run、阶段与停手预报原子写入共享快照并同步协调器视图。</summary>
    private void PublishPhaseObservation(TimelineInterpreter timeline, TimelinePhaseState phaseState, TimelineDowntimeForecast forecast)
    {
        _lastObservedPhaseState = phaseState;
        _timelineSnapshot?.PublishObservation(timeline.RunGeneration, phaseState, forecast);
    }

    /// <summary>撤销阶段绑定的选敌覆写、在途目标请求、炮台/身位/位移阶段租约与早期策略所有权。</summary>
    private void ClearPhaseBoundTimelineScopes(TimelineInterpreter timeline)
    {
        _targetSelector?.ClearTimelinePhaseBoundOverrides();
        _turretGuidance?.ClearPhaseBound();
        _positionalGuidance?.OnPhaseChanged(timeline.PhaseState.TransitionCount);
        _mobilityLease?.ClearTimelinePhaseBound();
        ResetEarlyPolicyOwnership();
    }

    /// <summary>撤销全部时间轴作用域（run 复位/卸载/换轴）：含阶段绑定与非阶段绑定覆写与租约。</summary>
    private void ClearAllTimelineScopes()
    {
        _targetSelector?.ClearAllTimelineOverrides();
        _turretGuidance?.ClearAll();
        _positionalGuidance?.ResetRun();
        _mobilityLease?.ClearTimelineAll();
        ResetEarlyPolicyOwnership();
    }

    private void ResetEarlyPolicyOwnership()
    {
        _earlyPriorityOwned = false;
        _earlyAutoTargetOwned = false;
        _earlyPrePositionOwned = false;
        _earlyPriorityOwnerId = null;
        _earlyAutoTargetOwnerId = null;
        _earlyPrePositionOwnerId = null;
    }

    /// <summary>
    /// 在选敌之前求值并应用已通过装载期静态校验的早期阶段策略（纯静态声明，不执行任何脚本回调）。
    /// 调用方负责门控：仅在可执行、未暂停/未停手、未被机制抑制且非 PvP 时调用；手锁/不可选由选敌器与感知对象校验让权。
    /// 输出只有目标偏好、禁止自动选敌与可撤销预站位；条件不再成立、切阶段或策略失败时可撤销。
    /// </summary>
    internal void ApplyEarlyPolicies(in CombatFrame frame, TimelineInterpreter timeline)
    {
        var policies = timeline.EarlyPolicies;
        var nowMs = frame.Header.SampledAtMs;
        var phaseState = _lastObservedPhaseState;
        var phaseId = phaseState.PhaseId;
        var phaseElapsedMs = phaseState.PhaseElapsedMs;
        var partySlot = frame.Player.PartyPosition;
        var runGeneration = timeline.RunGeneration;

        TimelineEarlyPolicyTargetPreference? desiredPreference = null;
        string? preferenceOwner = null;
        var desiredSuppress = false;
        string? suppressOwner = null;
        TimelineEarlyPolicyEffect? positionEffect = null;
        var positionAnchor = Vector3.Zero;
        string? positionOwner = null;

        for (var p = 0; p < policies.Count; p++)
        {
            var policy = policies[p];
            if (!string.Equals(policy.PhaseId, phaseId, StringComparison.Ordinal))
                continue;

            var active = true;
            var perceivedPosition = Vector3.Zero;
            var hasPerceived = false;
            var conditions = policy.Conditions;
            for (var c = 0; c < conditions.Count; c++)
            {
                var condition = conditions[c];
                switch (condition.Kind)
                {
                    case TimelineEarlyPolicyInputKind.Phase:
                        if (condition.PhaseId is { Length: > 0 } conditionPhase
                            && !string.Equals(conditionPhase, phaseId, StringComparison.Ordinal))
                            active = false;
                        break;

                    case TimelineEarlyPolicyInputKind.PhaseTimeWindow:
                        if (phaseElapsedMs < condition.OffsetMs
                            || phaseElapsedMs - condition.OffsetMs >= condition.WindowMs)
                            active = false;
                        break;

                    case TimelineEarlyPolicyInputKind.PartySlot:
                        if (!condition.Slots.Matches(partySlot))
                            active = false;
                        break;

                    case TimelineEarlyPolicyInputKind.PerceivedObject:
                        if (!TryFindPerceivedObject(in frame, condition, out var perceived))
                        {
                            active = false;
                        }
                        else if (!hasPerceived)
                        {
                            hasPerceived = true;
                            perceivedPosition = perceived.PositionYalms ?? Vector3.Zero;
                        }
                        break;

                    default:
                        // 装载期校验已拒绝其它输入种类；运行期保守视为不成立并让权。
                        active = false;
                        break;
                }

                if (!active)
                    break;
            }

            if (!active)
                continue;

            var effects = policy.Effects;
            for (var e = 0; e < effects.Count; e++)
            {
                var effect = effects[e];
                switch (effect.Kind)
                {
                    case TimelineEarlyPolicyEffectKind.TargetPreference:
                        if (effect.Preference != TimelineEarlyPolicyTargetPreference.None)
                        {
                            desiredPreference = effect.Preference;
                            preferenceOwner = policy.Id;
                        }
                        break;

                    case TimelineEarlyPolicyEffectKind.SuppressAutoTarget:
                        if (effect.SuppressAutoTarget)
                        {
                            desiredSuppress = true;
                            suppressOwner = policy.Id;
                        }
                        break;

                    case TimelineEarlyPolicyEffectKind.PrePosition:
                        positionEffect = effect;
                        positionOwner = policy.Id;
                        positionAnchor = effect.AnchorAtPerceivedObject && hasPerceived
                            ? perceivedPosition
                            : Vector3.Zero;
                        break;
                }
            }
        }

        ApplyEarlyTargetPreference(timeline, desiredPreference, preferenceOwner);
        ApplyEarlyAutoTarget(timeline, desiredSuppress, suppressOwner);
        ApplyEarlyPrePosition(timeline, positionEffect, positionAnchor, positionOwner, phaseState.TransitionCount, nowMs, runGeneration);
    }

    private void ApplyEarlyTargetPreference(
        TimelineInterpreter timeline,
        TimelineEarlyPolicyTargetPreference? desired,
        string? ownerId)
    {
        if (desired is { } preference)
        {
            var mapped = MapEarlyPreference(preference);
            if (mapped == TimelineTargetPriority.Default)
                return;
            try
            {
                _targetSelector?.SetTimelinePriorityOverride(mapped, phaseBound: true);
                _earlyPriorityOwned = true;
                _earlyPriorityOwnerId = ownerId;
            }
            catch (Exception exception)
            {
                DisableFailedEarlyPolicy(timeline, ownerId, "SetTimelinePriorityOverride", exception);
            }
            return;
        }

        if (!_earlyPriorityOwned)
            return;
        var previousOwner = _earlyPriorityOwnerId;
        _earlyPriorityOwned = false;
        _earlyPriorityOwnerId = null;
        try
        {
            _targetSelector?.SetTimelinePriorityOverride(TimelineTargetPriority.Default, phaseBound: false);
        }
        catch (Exception exception)
        {
            DisableFailedEarlyPolicy(timeline, previousOwner, "SetTimelinePriorityOverride(revoke)", exception);
        }
    }

    private void ApplyEarlyAutoTarget(TimelineInterpreter timeline, bool desiredSuppress, string? ownerId)
    {
        if (desiredSuppress)
        {
            try
            {
                _targetSelector?.SetTimelineAutoTargetSuspended(true, phaseBound: true);
                _earlyAutoTargetOwned = true;
                _earlyAutoTargetOwnerId = ownerId;
            }
            catch (Exception exception)
            {
                DisableFailedEarlyPolicy(timeline, ownerId, "SetTimelineAutoTargetSuspended", exception);
            }
            return;
        }

        if (!_earlyAutoTargetOwned)
            return;
        var previousOwner = _earlyAutoTargetOwnerId;
        _earlyAutoTargetOwned = false;
        _earlyAutoTargetOwnerId = null;
        try
        {
            _targetSelector?.SetTimelineAutoTargetSuspended(false, phaseBound: false);
        }
        catch (Exception exception)
        {
            DisableFailedEarlyPolicy(timeline, previousOwner, "SetTimelineAutoTargetSuspended(revoke)", exception);
        }
    }

    private void ApplyEarlyPrePosition(
        TimelineInterpreter timeline,
        TimelineEarlyPolicyEffect? effect,
        Vector3 anchor,
        string? ownerId,
        int transitionCount,
        long nowMs,
        long runGeneration)
    {
        if (effect is not null)
        {
            var ttlMs = effect.TtlMs > 0 ? effect.TtlMs : 1L;
            var expiresAtMs = nowMs > long.MaxValue - ttlMs ? long.MaxValue : nowMs + ttlMs;
            var hint = new TurretPrePositionHint(
                Active: true,
                AnchorYalms: new Vector3(anchor.X, 0f, anchor.Z),
                ToleranceYalms: effect.ToleranceYalms,
                MaxDetourYalms: effect.MaxDetourYalms,
                PhaseBound: true,
                ExpiresAtMs: expiresAtMs,
                EntryTransitionCount: transitionCount);
            try
            {
                _turretGuidance?.SetPrePosition(in hint, nowMs, runGeneration);
                _earlyPrePositionOwned = true;
                _earlyPrePositionOwnerId = ownerId;
            }
            catch (Exception exception)
            {
                DisableFailedEarlyPolicy(timeline, ownerId, "SetTurretPrePosition", exception);
            }
            return;
        }

        if (!_earlyPrePositionOwned)
            return;
        var previousOwner = _earlyPrePositionOwnerId;
        _earlyPrePositionOwned = false;
        _earlyPrePositionOwnerId = null;
        try
        {
            _turretGuidance?.ClearPrePosition();
        }
        catch (Exception exception)
        {
            DisableFailedEarlyPolicy(timeline, previousOwner, "ClearTurretPrePosition", exception);
        }
    }

    private void DisableFailedEarlyPolicy(TimelineInterpreter timeline, string? policyId, string output, Exception exception)
    {
        if (!string.IsNullOrEmpty(policyId))
            timeline.DisableEarlyPolicy(policyId, $"{output}: {exception.GetType().Name}: {exception.Message}");
        RevokeEarlyOutputsFor(policyId);
    }

    private void RevokeEarlyOutputsFor(string? policyId)
    {
        if (string.IsNullOrEmpty(policyId))
            return;

        if (_earlyPriorityOwned && string.Equals(_earlyPriorityOwnerId, policyId, StringComparison.Ordinal))
        {
            _earlyPriorityOwned = false;
            _earlyPriorityOwnerId = null;
            try { _targetSelector?.SetTimelinePriorityOverride(TimelineTargetPriority.Default, phaseBound: false); }
            catch (Exception) { /* 失败策略已停用；保留旧调度。 */ }
        }

        if (_earlyAutoTargetOwned && string.Equals(_earlyAutoTargetOwnerId, policyId, StringComparison.Ordinal))
        {
            _earlyAutoTargetOwned = false;
            _earlyAutoTargetOwnerId = null;
            try { _targetSelector?.SetTimelineAutoTargetSuspended(false, phaseBound: false); }
            catch (Exception) { /* 失败策略已停用；保留旧调度。 */ }
        }

        if (_earlyPrePositionOwned && string.Equals(_earlyPrePositionOwnerId, policyId, StringComparison.Ordinal))
        {
            _earlyPrePositionOwned = false;
            _earlyPrePositionOwnerId = null;
            try { _turretGuidance?.ClearPrePosition(); }
            catch (Exception) { /* 失败策略已停用；保留旧调度。 */ }
        }
    }

    private static bool TryFindPerceivedObject(
        in CombatFrame frame,
        TimelineEarlyPolicyCondition condition,
        out EntitySnapshot entity)
    {
        entity = default;
        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var candidate = ref entities[i];
            if (candidate.ObjectId == frame.Player.ObjectId || candidate.IsDead == true)
                continue;
            if (!MatchesEarlyPerceivedObject(in candidate, condition))
                continue;
            entity = candidate;
            return true;
        }
        return false;
    }

    private static bool MatchesEarlyPerceivedObject(in EntitySnapshot entity, TimelineEarlyPolicyCondition condition)
    {
        if (condition.EntityDataId is { } dataId && entity.DataId != dataId)
            return false;
        if (condition.BattleNpcNameId is { } nameId && entity.BattleNpcNameId != nameId)
            return false;
        if (condition.EntityObjectId is { } objectId && entity.ObjectId != objectId)
            return false;
        if (condition.IsBoss is { } isBoss && entity.IsBoss != isBoss)
            return false;
        if (condition.Targetable is { } targetable)
        {
            if (entity.IsTargetable != targetable)
                return false;
        }
        else if (entity.IsTargetable != true)
        {
            return false;
        }

        // 未按 ID 指名时只接受可攻击的敌对对象；按 ID 指名时同样要求可攻击（非无敌、非 1HP）。
        var hasExplicitIdentity = condition.EntityDataId is not null
            || condition.BattleNpcNameId is not null
            || condition.EntityObjectId is not null
            || condition.IsBoss is not null;
        if (!hasExplicitIdentity && (entity.Category != CombatEntityCategory.Hostile || entity.IsHostile != true))
            return false;
        if (entity.IsInvincible == true || entity.CurrentHp is 0 or 1)
            return false;
        return true;
    }

    private static TimelineTargetPriority MapEarlyPreference(TimelineEarlyPolicyTargetPreference preference) => preference switch
    {
        TimelineEarlyPolicyTargetPreference.Nearest => TimelineTargetPriority.Nearest,
        TimelineEarlyPolicyTargetPreference.HighestMaxHp => TimelineTargetPriority.HighestMaxHp,
        TimelineEarlyPolicyTargetPreference.LowestMaxHp => TimelineTargetPriority.LowestMaxHp,
        TimelineEarlyPolicyTargetPreference.HighestCurrentHp => TimelineTargetPriority.HighestCurrentHp,
        TimelineEarlyPolicyTargetPreference.LowestCurrentHp => TimelineTargetPriority.LowestCurrentHp,
        _ => TimelineTargetPriority.Default,
    };

    private void EnsureTimelineLoaded(in CombatFrame frame, LoadedRotation active, TimelineInterpreter timeline)
    {
        var rotationKey = active.Identity.RotationId.Value;
        var territoryId = frame.Header.TerritoryId;
        var ownerChanged = _timelineOwner != active.SessionKey;
        var territoryChanged = _lastTerritoryId != 0 && _lastTerritoryId != territoryId;
        // 换 rotation 或切图时按 (territoryId, acrId) 加载持久化选择；首帧若外部尚未指定选择也尝试从配置恢复。
        if ((ownerChanged && _timelineOwner != default) || territoryChanged)
            _timelineOverride = _configuration?.CombatRoutine.GetSelectedTimeline(territoryId, rotationKey);
        else if (_timelineOwner == default && _timelineOverride is null)
            _timelineOverride = _configuration?.CombatRoutine.GetSelectedTimeline(territoryId, rotationKey);

        var needReload = _timelineReloadRequested
                         || ownerChanged
                         || _lastTerritoryId != territoryId
                         || _appliedTimelineOverride != _timelineOverride;
        if (!needReload)
            return;

        WarnIfLegacyUserDirectoriesNonEmpty();

        var prevTimelineBurst = _timelineHoldsBurst;
        var prevScopeBurst = _scopeHoldsBurst;
        var prevInterrupt = _timelineHoldsInterrupt;
        var prevPhaseId = _lastObservedPhaseState.PhaseId;

        _timelineReloadRequested = false;
        DisposeTimelineScript();
        _timelineHoldsBurst = false;
        _scopeHoldsBurst = false;
        _timelineHoldsInterrupt = false;
        _timelineHoldsAoe = false;
        ClearAllTimelineScopes();
        _phaseScopesClearedRun = -1;
        _phaseScopesClearedTransitionCount = -1;
        EmitHoldEdgesIfChanged(prevTimelineBurst, prevScopeBurst, prevInterrupt, "reload", prevPhaseId);

        _lastTerritoryId = territoryId;
        _timelineOwner = active.SessionKey;
        _activeRotationKey = rotationKey;
        _appliedTimelineOverride = _timelineOverride;
        _activeTimeline = ResolveActiveTimeline(active, territoryId, out var pendingScriptMount, out var resolveMeta);
        // Publish 拒绝或无有效时间轴时，清空解释器上一份计划，避免跨轴残留状态。
        if (_activeTimeline is null)
        {
            timeline.Clear();
            SyncActiveOptionsAndPhases(null, territoryId, rotationKey, null);
            _targetSelector?.SetTimelineSchedule(null);
            _timelineSnapshot?.ClearForecastAnnotation();
            if (resolveMeta.CandidateName is null)
            {
                if (CombatLog.IsActive)
                    EmitLoadRecord(CombatLogCategory.Job, "job.load", resolveMeta, EncounterTimelineLoadOutcome.None, null);
            }
            else
            {
                EmitLoadOutcome(resolveMeta, _lastTimelineOutcome, _lastTimelineDiagnostic);
            }
            CombatLog.Current?.UpdateTimelines(null, null);
        }
        else if (timeline.Publish(_activeTimeline, active.SessionKey) is var rejection
            && rejection != TimelineRejectionReason.None)
        {
            CoreLogger.Warning($"Timeline '{_activeTimelineName}' was rejected by the runtime ({rejection}); continuing without a timeline.");
            DisposeTimelineScript();
            _activeTimeline = null;
            _activeTimelineName = null;
            _activeCandidate = null;
            _lastTimelineOutcome = EncounterTimelineLoadOutcome.InvalidReference;
            _lastTimelineDiagnostic = $"Runtime rejected timeline: {rejection}";
            timeline.Clear();
            SyncActiveOptionsAndPhases(null, territoryId, rotationKey, null);
            _targetSelector?.SetTimelineSchedule(null);
            _timelineSnapshot?.ClearForecastAnnotation();
            EmitLoadOutcome(resolveMeta, EncounterTimelineLoadOutcome.InvalidReference, _lastTimelineDiagnostic);
            CombatLog.Current?.UpdateTimelines(null, null);
        }
        else
        {
            SyncActiveOptionsAndPhases(_activeTimeline, territoryId, rotationKey, _activeTimelineName);
            _targetSelector?.SetTimelineSchedule(_activeTimeline.Schedule);
            // 预报注解独立于帧/代次：注解缺失按旧轴运行；错误/哈希失配/歧义整份隔离并记录来源与原因。
            _timelineSnapshot?.SetForecastAnnotation(
                _activeTimeline.ForecastAnnotation,
                _activeTimeline.ForecastSourcePath,
                _activeTimeline.ForecastIsolationReason,
                _activeTimeline.ForecastContentRevision);
            if (_activeTimeline.ForecastIsolationReason is { } forecastIsolation)
                CoreLogger.Warning($"Timeline '{_activeTimelineName}' forecast annotation isolated: {forecastIsolation}");
            EmitLoadOutcome(resolveMeta, EncounterTimelineLoadOutcome.Loaded, null);
            CombatLog.Current?.UpdateTimelines(
                resolveMeta.EncounterName,
                resolveMeta.IsEncounterOnly ? null : resolveMeta.CandidateName);

            if (pendingScriptMount is { } mount && _dispatcher is { } frameworkDispatcher)
            {
                _scriptCompileCoordinator ??= new AsyncScriptCompileCoordinator(frameworkDispatcher, _clock);
                var compileGeneration = _scriptCompileCoordinator.Start(
                    mount.JobRequest,
                    mount.EncounterRequest,
                    (generation, elapsedMs, jobOutcome, encounterOutcome) =>
                        CompleteAsyncScriptCompile(generation, elapsedMs, mount, timeline, jobOutcome, encounterOutcome));
                if (CombatLog.IsActive)
                {
                    EmitCompileEvent(
                        CombatLogLevel.Info,
                        "start",
                        compileGeneration,
                        0L,
                        mount.JobRequest is not null,
                        mount.EncounterRequest is not null,
                        null);
                }
            }
        }

        _lastObservedPhaseState = _activeTimeline is null ? default : timeline.PhaseState;
        _lastObservedRunGeneration = timeline.RunGeneration;
        _lastTrackedPhaseId = null;
        _scriptTripRecorded = false;
        _recapTracker.Reset(_activeTimelineName, rotationKey, territoryId);
    }

    public void Tick(in CombatFrame frame, LoadedRotation active, TimelineInterpreter timeline, IBindingDispatcher dispatcher)
    {
        EnsureTimelineLoaded(in frame, active, timeline);

        // ACR 的 ICombatTimeline 与这里读的是同一份快照；加载/拒绝/换轴后立刻可见。
        // 放在 Tick 之前：本帧 resolver 读到的就是本帧生效的轴。
        _timelineSnapshot?.Set(_activeTimeline?.Schedule);
        if (_activeTimeline is null)
            return;

        // 解释器按帧携带的遭遇事实自己判断"战斗相关"，宿主不必每帧再喂身份四元组。
        // 命名事实由 ACR 在上一帧的 OnUpdate 里写（它在时间轴之后跑），所以这里拿到的是上一帧的值。
        var rotationKey = active.Identity.RotationId.Value;
        var territoryId = frame.Header.TerritoryId;
        var run = timeline.RunGeneration;
        var scriptHost = _scriptHost;
        var encounterSensorHost = _encounterSensorHost;
        var preTickTimelineBurst = _timelineHoldsBurst;
        var preTickScopeBurst = _scopeHoldsBurst;
        var preTickInterrupt = _timelineHoldsInterrupt;
        timeline.Tick(frame, active.Rotation.FactSource, scriptHost, encounterSensorHost);
        _scopeHoldsBurst = timeline.ScopeHoldsBurst;
        if (timeline.RunGeneration != run || timeline.RunGeneration != _lastObservedRunGeneration)
        {
            _timelineHoldsBurst = false;
            _timelineHoldsInterrupt = false;
            _timelineHoldsAoe = false;
            ClearAllTimelineScopes();
            EmitHoldEdgesIfChanged(preTickTimelineBurst, preTickScopeBurst, preTickInterrupt, "run_reset", timeline.PhaseState.PhaseId);
            _lastObservedRunGeneration = timeline.RunGeneration;
            _lastTrackedPhaseId = null;
            _scriptTripRecorded = false;
            _recapTracker.Reset(_activeTimelineName, rotationKey, territoryId);
            _phaseScopesClearedRun = timeline.RunGeneration;
            _phaseScopesClearedTransitionCount = -1;
        }
        else
        {
            if (timeline.PhaseTransitionedThisTick
                && (_phaseScopesClearedRun != timeline.RunGeneration
                    || _phaseScopesClearedTransitionCount != timeline.PhaseState.TransitionCount))
            {
                // 预推进未清（如直接调用 Tick）时在这里清；已清过则不重复清，保留新阶段 offset=0 的早期策略输出。
                ClearPhaseBoundTimelineScopes(timeline);
                _phaseScopesClearedRun = timeline.RunGeneration;
                _phaseScopesClearedTransitionCount = timeline.PhaseState.TransitionCount;
            }
            EmitHoldEdgesIfChanged(preTickTimelineBurst, preTickScopeBurst, preTickInterrupt, "scope", timeline.PhaseState.PhaseId);
        }

        var phaseState = timeline.PhaseState;
        PublishPhaseObservation(timeline, phaseState, timeline.DowntimeForecast);
        _timelineSnapshot?.SetBurstState(ResolveEffectiveBurstState(timeline.BurstState));

        if (frame.Encounter.InCombat != true && frame.Encounter.CountdownRemainingMs is not >= 0)
            return;

        var combatElapsedMs = frame.Encounter.CombatElapsedMs ?? 0L;
        var nowMs = frame.Header.SampledAtMs;
        var phaseId = phaseState.PhaseId;
        if (frame.Encounter.InCombat == true
            && !string.Equals(phaseId, _lastTrackedPhaseId, StringComparison.Ordinal))
        {
            _recapTracker.RecordPhaseTransition(combatElapsedMs, _lastTrackedPhaseId, phaseId);
            _lastTrackedPhaseId = phaseId;
        }

        var dispatchedActions = timeline.DrainDispatched();
        for (var i = 0; i < dispatchedActions.Length; i++)
        {
            var action = dispatchedActions[i];
            var nodeId = timeline.GetDispatchedNodeId(i);
            var watchIndex = timeline.GetDispatchedWatchIndex(i);
            if (action is SettingMutationAction mutation)
            {
                var prevTB = _timelineHoldsBurst;
                var prevSB = _scopeHoldsBurst;
                var prevInt = _timelineHoldsInterrupt;
                var isFramework = ApplyTimelineFrameworkMutation(mutation.MutationKey);
                if (!isFramework)
                    active.Ui.ApplyMutation(mutation.MutationKey);
                else
                    EmitHoldEdgesIfChanged(prevTB, prevSB, prevInt, "timeline", phaseId);

                _recapTracker.RecordActionDispatched(combatElapsedMs, phaseId, "mutation", mutation.MutationKey);
                if (CombatLog.IsActive)
                {
                    var kind = !isFramework
                        ? "setting"
                        : (FrameworkInterrupt.IsMutation(mutation.MutationKey) ? "interrupt"
                            : FrameworkAoe.IsMutation(mutation.MutationKey) ? "aoe" : "mutation");
                    var val = !isFramework
                        ? null
                        : (mutation.MutationKey == FrameworkBurst.Disable
                           || mutation.MutationKey == FrameworkInterrupt.Disable
                           || mutation.MutationKey == FrameworkAoe.Disable ? "hold" : "release");
                    EmitActionDispatch(kind, mutation.MutationKey, val, nodeId, phaseId);
                }
                continue;
            }

            if (action is HotkeyInvocationAction invocation)
            {
                DispatchHotkey(invocation.HotkeyKey, active, dispatcher, combatElapsedMs, phaseId, nodeId);
                continue;
            }

            if (action is NamedCommandInvocationAction command)
            {
                var dispatchResult = dispatcher.Dispatch(
                    new Binding(BindingKind.Command, command.Name),
                    active.SessionKey,
                    invokerKey: null,
                    arguments: command.Arguments);
                timeline.ReportDispatchedCommandResult(watchIndex, dispatchResult.Accepted);
                if (dispatchResult.Accepted)
                {
                    _recapTracker.RecordActionDispatched(combatElapsedMs, phaseId, "command", command.Name);
                    if (CombatLog.IsActive)
                        EmitActionDispatch("command", command.Name, FormatCommandArgs(command.Arguments), nodeId, phaseId);
                    continue;
                }

                // 被拒后仍会在触发窗口内重试：不记入复盘，同命令按 2 秒节流提示一次。
                if (CombatLog.IsActive
                    && _timelineCommandRejectGate.ShouldLog(command.Name.GetHashCode(), frame.Header.SampledAtMs, 2_000, out _))
                {
                    CombatLog.Write(
                        CombatLogLevel.Debug,
                        CombatLogCategory.Job,
                        "job.action.rejected",
                        nameof(TimelineSessionCoordinator),
                        null,
                        CombatLog.Field("kind", "command"),
                        CombatLog.Field("target", command.Name),
                        nodeId is null ? CombatLog.FieldNull("nodeId") : CombatLog.Field("nodeId", nodeId),
                        phaseId is null ? CombatLog.FieldNull("phaseId") : CombatLog.Field("phaseId", phaseId));
                }
            }
        }

        if (scriptHost is not null)
        {
            scriptHost.EndFrame();
            DrainScriptOutputs(scriptHost, active, dispatcher, combatElapsedMs, nowMs, phaseId, phaseState.TransitionCount, timeline.RunGeneration);
            if (scriptHost.IsTripped && !_scriptTripRecorded)
            {
                _targetSelector?.ClearAllTimelineOverrides();
                _turretGuidance?.ClearAll(clearedByCircuitBreaker: true);
                _positionalGuidance?.ResetRun(clearedByCircuitBreaker: true);
                _mobilityLease?.ClearTimelineAll();
                ResetEarlyPolicyOwnership();
                _recapTracker.RecordScriptTripped(combatElapsedMs, phaseId, scriptHost.TripReason ?? "script-tripped");
                _scriptTripRecorded = true;
            }
        }

        encounterSensorHost?.EndFrame();
        _timelineSnapshot?.SetBurstState(ResolveEffectiveBurstState(timeline.BurstState));
    }

    private TimelineBurstState ResolveEffectiveBurstState(TimelineBurstState state) =>
        _timelineHoldsBurst
            ? state with { Policy = TimelineBurstPolicy.Forbidden, WindowRemainingMs = 0L, WindowElapsedMs = null }
            : state;

    public void ResetSession()
    {
        var prevTB = _timelineHoldsBurst;
        var prevSB = _scopeHoldsBurst;
        var prevInt = _timelineHoldsInterrupt;
        var prevPhaseId = _lastObservedPhaseState.PhaseId;

        DisposeTimelineScript();
        _timelineOwner = default;
        _activeRotationKey = null;
        _timelineHoldsBurst = false;
        _scopeHoldsBurst = false;
        _timelineHoldsInterrupt = false;
        _timelineHoldsAoe = false;
        ClearAllTimelineScopes();
        _phaseScopesClearedRun = -1;
        _phaseScopesClearedTransitionCount = -1;
        _targetSelector?.SetTimelineSchedule(null);
        EmitHoldEdgesIfChanged(prevTB, prevSB, prevInt, "session_reset", prevPhaseId);
        CombatLog.Current?.UpdateTimelines(null, null);

        _timelineReloadRequested = false;
        _appliedTimelineOverride = null;
        _timelineOverride = null;
        _activeTimeline = null;
        _activeTimelineName = null;
        _activeCandidate = null;
        _activeTimelineFilePath = null;
        _activeOptions = [];
        _activeOptionValues.Clear();
        _activePhaseIds = [];
        _lastTimelineOutcome = EncounterTimelineLoadOutcome.None;
        _lastTimelineDiagnostic = null;
        _lastObservedPhaseState = default;
        _lastTrackedPhaseId = null;
        _lastObservedRunGeneration = 0;
        _scriptTripRecorded = false;
        _recapTracker.Reset(null, null, 0);
        _timelineSnapshot?.Set(null);
        _timelineCandidates = [];
        _timelineCandidateNames = [];
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        DisposeTimelineScript();
        _scriptCompileCoordinator?.Dispose();
    }

    private void DispatchHotkey(string hotkeyKey, LoadedRotation active, IBindingDispatcher dispatcher, long combatElapsedMs, string? phaseId, string? nodeId)
    {
        // 与物理热键同口径派发：PriorityRequest 须按 SourceKey 取模板重载。
        RotationHotkey? declared = null;
        var hotkeys = active.Ui?.Definition?.Hotkeys;
        if (hotkeys is not null)
        {
            for (var i = 0; i < hotkeys.Count; i++)
            {
                if (string.Equals(hotkeys[i].Key, hotkeyKey, StringComparison.Ordinal))
                {
                    declared = hotkeys[i];
                    break;
                }
            }
        }
        if (declared is null)
        {
            // 静默 continue 既不会报错也不会生效，作者只看到"这条时间轴动作没反应"。
            if (_timelineHotkeyMissGate.ShouldLog(hotkeyKey.GetHashCode()))
                CoreLogger.Warning($"ACR timeline: dropped dispatch hotkeyKey={hotkeyKey} reason=undeclared-hotkey");
            _recapTracker.RecordActionDropped(combatElapsedMs, phaseId, hotkeyKey, "undeclared-hotkey");
            if (CombatLog.IsActive)
                EmitActionDrop(hotkeyKey, "undeclared-hotkey", phaseId);
            return;
        }
        if (declared.Binding.Kind == BindingKind.PriorityRequest)
        {
            // 指向 PriorityRequest 的模板要按 SourceKey 从 Definition.PriorityRequests 里重载，
            // 解析不到就是作者把名字写错了；键空间来自包内声明表，有界。
            PriorityRequestTemplate? request = null;
            var requests = active.Ui?.Definition?.PriorityRequests;
            if (requests is not null)
            {
                for (var i = 0; i < requests.Count; i++)
                {
                    if (string.Equals(requests[i].SourceKey, declared.Binding.Name, StringComparison.Ordinal))
                    {
                        request = requests[i];
                        break;
                    }
                }
            }
            if (request is { } resolvedRequest)
            {
                dispatcher.Dispatch(resolvedRequest, InvocationKind.Hotkey, declared.Key, active.SessionKey);
                _recapTracker.RecordActionDispatched(combatElapsedMs, phaseId, "hotkey", declared.Key);
                if (CombatLog.IsActive)
                    EmitActionDispatch("hotkey", declared.Key, declared.Binding.Name, nodeId, phaseId);
            }
            else
            {
                if (_timelineRequestMissGate.ShouldLog(declared.Binding.Name.GetHashCode()))
                    CoreLogger.Warning($"ACR timeline: dropped dispatch hotkeyKey={declared.Key} requestKey={declared.Binding.Name} reason=unresolved-request-template");
                _recapTracker.RecordActionDropped(combatElapsedMs, phaseId, declared.Key, "unresolved-request-template");
                if (CombatLog.IsActive)
                    EmitActionDrop(declared.Key, "unresolved-request-template", phaseId);
            }
            return;
        }
        if (declared.Binding.Kind == BindingKind.Mutation)
        {
            var prevTB = _timelineHoldsBurst;
            var prevSB = _scopeHoldsBurst;
            var prevInt = _timelineHoldsInterrupt;
            if (ApplyTimelineFrameworkMutation(declared.Binding.Name))
            {
                EmitHoldEdgesIfChanged(prevTB, prevSB, prevInt, "hotkey", phaseId);
                _recapTracker.RecordActionDispatched(combatElapsedMs, phaseId, "hotkey", declared.Key);
                if (CombatLog.IsActive)
                {
                    var kind = FrameworkInterrupt.IsMutation(declared.Binding.Name) ? "interrupt" : "mutation";
                    EmitActionDispatch(kind, declared.Key, declared.Binding.Name, nodeId, phaseId);
                }
                return;
            }
        }
        dispatcher.Dispatch(declared.Binding, active.SessionKey, declared.Key);
        _recapTracker.RecordActionDispatched(combatElapsedMs, phaseId, "hotkey", declared.Key);
        if (CombatLog.IsActive)
            EmitActionDispatch("hotkey", declared.Key, declared.Binding.Name, nodeId, phaseId);
    }

    private void DrainScriptOutputs(
        TimelineScriptHost scriptHost,
        LoadedRotation active,
        IBindingDispatcher dispatcher,
        long combatElapsedMs,
        long nowMs,
        string? phaseId,
        int entryTransitionCount,
        long runGeneration)
    {
        var pendingMutations = scriptHost.PendingMutations;
        for (var i = 0; i < pendingMutations.Count; i++)
        {
            var key = pendingMutations[i];
            var prevTB = _timelineHoldsBurst;
            var prevSB = _scopeHoldsBurst;
            var prevInt = _timelineHoldsInterrupt;
            var isFramework = ApplyTimelineFrameworkMutation(key);
            if (!isFramework)
                active.Ui.ApplyMutation(key);
            else
                EmitHoldEdgesIfChanged(prevTB, prevSB, prevInt, "script", phaseId);

            _recapTracker.RecordActionDispatched(combatElapsedMs, phaseId, "mutation", key);
            if (CombatLog.IsActive)
            {
                var kind = !isFramework
                    ? "setting"
                    : (FrameworkInterrupt.IsMutation(key) ? "interrupt"
                        : FrameworkAoe.IsMutation(key) ? "aoe" : "mutation");
                EmitActionDispatch(kind, key, null, "script", phaseId);
            }
        }

        var pendingCommands = scriptHost.PendingCommandCalls;
        for (var i = 0; i < pendingCommands.Count; i++)
        {
            var call = pendingCommands[i];
            dispatcher.Dispatch(new Binding(BindingKind.Command, call.CommandName), active.SessionKey, invokerKey: null, arguments: call.Arguments);
            _recapTracker.RecordActionDispatched(combatElapsedMs, phaseId, "command", call.CommandName);
            if (CombatLog.IsActive)
                EmitActionDispatch("command", call.CommandName, FormatCommandArgs(call.Arguments), "script", phaseId);
        }

        var pendingHotkeys = scriptHost.PendingHotkeys;
        for (var i = 0; i < pendingHotkeys.Count; i++)
            DispatchHotkey(pendingHotkeys[i], active, dispatcher, combatElapsedMs, phaseId, "script");

        if (scriptHost.PendingBurstHold is { } hold)
        {
            var prevTB = _timelineHoldsBurst;
            var prevSB = _scopeHoldsBurst;
            var prevInt = _timelineHoldsInterrupt;
            _timelineHoldsBurst = hold;
            EmitHoldEdgesIfChanged(prevTB, prevSB, prevInt, "script", phaseId);
            if (CombatLog.IsActive)
                EmitActionDispatch("script", hold ? "HoldBurst" : "ReleaseBurst", hold ? "true" : "false", "script", phaseId);
        }

        if (scriptHost.PendingAutoTargetSuspend is { } suspendAutoTarget)
        {
            _targetSelector?.SetTimelineAutoTargetSuspended(suspendAutoTarget, scriptHost.PendingAutoTargetSuspendPhaseBound);
            // 旧脚本显式覆写接管该输出，早期策略不再撤销它；下一帧早期策略仍生效时会重新接管。
            _earlyAutoTargetOwned = false;
            _earlyAutoTargetOwnerId = null;
            if (CombatLog.IsActive)
                EmitActionDispatch("target", suspendAutoTarget ? "SuspendAutoTarget" : "ResumeAutoTarget", suspendAutoTarget ? "true" : "false", "script", phaseId);
        }

        if (scriptHost.PendingTargetPriority is { } targetPriority)
        {
            _targetSelector?.SetTimelinePriorityOverride(targetPriority, scriptHost.PendingTargetPriorityPhaseBound);
            _earlyPriorityOwned = false;
            _earlyPriorityOwnerId = null;
            if (CombatLog.IsActive)
                EmitActionDispatch("target", "SetTargetSelectorPriority", targetPriority.ToString(), "script", phaseId);
        }

        if (scriptHost.PendingRequestedTargetId != 0 && scriptHost.PendingRequestedTargetTtlMs > 0)
        {
            var ttl = scriptHost.PendingRequestedTargetTtlMs;
            var expiresAtMs = nowMs > long.MaxValue - ttl ? long.MaxValue : nowMs + ttl;
            _targetSelector?.SetTimelineRequestedTarget(scriptHost.PendingRequestedTargetId, expiresAtMs);
            if (CombatLog.IsActive)
                EmitActionDispatch("target", "RequestTarget", scriptHost.PendingRequestedTargetId.ToString(CultureInfo.InvariantCulture), "script", phaseId);
        }

        if (scriptHost.PendingTurretPrePosClear)
        {
            _turretGuidance?.ClearPrePosition();
            _earlyPrePositionOwned = false;
            _earlyPrePositionOwnerId = null;
            if (CombatLog.IsActive)
                EmitActionDispatch("turret", "ClearTurretPrePosition", null, "script", phaseId);
        }
        else if (scriptHost.PendingTurretPrePosSet && scriptHost.PendingTurretPrePosTtlMs > 0)
        {
            var expiresAtMs = checked(nowMs + scriptHost.PendingTurretPrePosTtlMs);
            var hint = new TurretPrePositionHint(
                Active: true,
                AnchorYalms: new Vector3(scriptHost.PendingTurretPrePosX, 0f, scriptHost.PendingTurretPrePosZ),
                ToleranceYalms: scriptHost.PendingTurretPrePosTolerance,
                MaxDetourYalms: scriptHost.PendingTurretPrePosMaxDetour,
                PhaseBound: scriptHost.PendingTurretPrePosPhaseBound,
                ExpiresAtMs: expiresAtMs,
                EntryTransitionCount: entryTransitionCount);
            _turretGuidance?.SetPrePosition(in hint, nowMs, runGeneration);
            _earlyPrePositionOwned = false;
            _earlyPrePositionOwnerId = null;
            if (CombatLog.IsActive)
                EmitActionDispatch("turret", "SetTurretPrePosition", FormattableString.Invariant($"{hint.AnchorYalms.X:F1},{hint.AnchorYalms.Z:F1}"), "script", phaseId);
        }

        if (scriptHost.PendingTurretHoldMode is { } holdMode && scriptHost.PendingTurretHoldTtlMs > 0)
        {
            var expiresAtMs = checked(nowMs + scriptHost.PendingTurretHoldTtlMs);
            var hint = new TurretHoldPolicyHint(
                Mode: holdMode,
                PhaseBound: scriptHost.PendingTurretHoldPhaseBound,
                ExpiresAtMs: expiresAtMs,
                EntryTransitionCount: entryTransitionCount);
            _turretGuidance?.SetHoldPolicy(in hint, nowMs, runGeneration);
            if (CombatLog.IsActive)
                EmitActionDispatch("turret", "SetTurretHoldPolicy", holdMode.ToString(), "script", phaseId);
        }

        if (scriptHost.PendingAmPreferredMask is { } amMask && scriptHost.PendingAmPreferredTtlMs > 0)
        {
            var expiresAtMs = checked(nowMs + scriptHost.PendingAmPreferredTtlMs);
            var hint = new PreferredAmAlliesHint(
                PreferredMask: amMask,
                PreferClosestInMask: scriptHost.PendingAmPreferClosest,
                PhaseBound: scriptHost.PendingAmPreferredPhaseBound,
                ExpiresAtMs: expiresAtMs,
                EntryTransitionCount: entryTransitionCount);
            _turretGuidance?.SetPreferredAmAllies(in hint, nowMs, runGeneration);
            if (CombatLog.IsActive)
                EmitActionDispatch("turret", "SetPreferredAmAllies", amMask.ToString(), "script", phaseId);
        }

        if (scriptHost.PendingTargetSwitchPolicy is { } switchPolicy)
        {
            _targetSelector?.SetTimelineTargetSwitchPolicy(switchPolicy, scriptHost.PendingTargetSwitchMaxRangeYalms, scriptHost.PendingTargetSwitchPhaseBound);
            if (CombatLog.IsActive)
                EmitActionDispatch("target", "SetTargetSwitchPolicy", switchPolicy.ToString(), "script", phaseId);
        }

        if (scriptHost.HasPendingMobilityLease)
        {
            var lease = scriptHost.PendingMobilityLease;
            _mobilityLease?.PublishTimelineLease(in lease, nowMs, scriptHost.PendingMobilityLeasePhaseBound);
            if (CombatLog.IsActive)
                EmitActionDispatch(
                    "mobility",
                    lease.IsRevoked ? "RevokeMobilityLease" : "GrantMobilityLease",
                    lease.ActionId.ToString(CultureInfo.InvariantCulture),
                    "script",
                    phaseId);
        }

        var tnReservations = scriptHost.PendingTrueNorthReservations;
        for (var i = 0; i < tnReservations.Length; i++)
        {
            ref readonly var res = ref tnReservations[i];
            _positionalGuidance?.ReserveTrueNorth(in res, nowMs, runGeneration);
            if (CombatLog.IsActive)
                EmitActionDispatch("positional", "ReserveTrueNorth", res.MinCharges.ToString(CultureInfo.InvariantCulture), "script", phaseId);
        }

        var posLocks = scriptHost.PendingPositionalLockWindows;
        for (var i = 0; i < posLocks.Length; i++)
        {
            ref readonly var win = ref posLocks[i];
            _positionalGuidance?.PlanTrueNorthWindow(in win, nowMs, runGeneration);
            if (CombatLog.IsActive)
                EmitActionDispatch("positional", "PlanTrueNorthWindow", win.Mode.ToString(), "script", phaseId);
        }

        if (scriptHost.PendingTrueNorthPolicy is { } tnPolicy && scriptHost.PendingTrueNorthPolicyTtlMs > 0)
        {
            var expiresAtMs = nowMs > long.MaxValue - scriptHost.PendingTrueNorthPolicyTtlMs
                ? long.MaxValue
                : nowMs + scriptHost.PendingTrueNorthPolicyTtlMs;
            _positionalGuidance?.SetTrueNorthPolicy(tnPolicy, expiresAtMs, scriptHost.PendingTrueNorthPolicyPhaseBound, nowMs, runGeneration);
            if (CombatLog.IsActive)
                EmitActionDispatch("positional", "SetTrueNorthPolicy", tnPolicy.ToString(), "script", phaseId);
        }

        scriptHost.ClearBufferedOutputs();
    }

    // 时间轴只能在当前一轮内暂缓爆发、抑制自动打断或暂缓自动 AoE；全局用户配置始终保留不污染。
    private bool ApplyTimelineFrameworkMutation(string key)
    {
        if (FrameworkBurst.IsMutation(key))
        {
            _timelineHoldsBurst = key == FrameworkBurst.Disable;
            return true;
        }

        if (FrameworkInterrupt.IsMutation(key))
        {
            _timelineHoldsInterrupt = key == FrameworkInterrupt.Disable;
            return true;
        }

        if (FrameworkAoe.IsMutation(key))
        {
            _timelineHoldsAoe = key == FrameworkAoe.Disable;
            return true;
        }

        return false;
    }

    private TimelinePublication? ResolveActiveTimeline(
        LoadedRotation rotation,
        uint territoryId,
        out PendingScriptMount? pendingScriptMount,
        out TimelineResolveMeta resolveMeta)
    {
        pendingScriptMount = null;

        // 外部 timeline 归主工程：场景（territory）→ 按 acrId 过滤 → 多份时用用户临时选择。
        // 无匹配则返回 null，职业循环照常跑。
        var rotationKey = rotation.Identity.RotationId.Value;
        var uiDefinition = rotation.Ui?.Definition;
        var mutationKeys = (uiDefinition?.Mutations ?? []).Select(m => m.Key).ToHashSet(StringComparer.Ordinal);
        mutationKeys.Add(FrameworkBurst.Enable);
        mutationKeys.Add(FrameworkBurst.Disable);
        mutationKeys.Add(FrameworkInterrupt.Enable);
        mutationKeys.Add(FrameworkInterrupt.Disable);
        mutationKeys.Add(FrameworkAoe.Enable);
        mutationKeys.Add(FrameworkAoe.Disable);
        // 没有 plan 名的白名单：外部数据不得命名 plan，时间轴影响 plan 激活只能靠写偏好（mutation）。
        var commandNames = rotation.Rotation.NamedCommands.Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var hostCmd in FrameworkHostCommands.All)
            commandNames.Add(hostCmd);
        var hotkeyKeys = (uiDefinition?.Hotkeys ?? []).Select(h => h.Key).ToHashSet(StringComparer.Ordinal);
        // action 确认键引用的是 catalog 键，也得进白名单——不校验的话，写错只会静默永不确认。
        var actionKeys = rotation.Rotation.ActionCatalog.Entries.Select(entry => entry.Key.Value).ToHashSet(StringComparer.Ordinal);
        // 命名事实名也进白名单：脚本中写错事实名要当场拒，不能等到运行期静默永不通过。
        var factNames = rotation.Rotation.FactDeclarations.Select(fact => fact.Name).ToHashSet(StringComparer.Ordinal);

        Dictionary<string, CommandSpec>? commandSpecs = null;
        foreach (var cmd in rotation.Rotation.NamedCommands)
        {
            if (cmd.Spec is { } spec)
            {
                commandSpecs ??= new Dictionary<string, CommandSpec>(StringComparer.Ordinal);
                commandSpecs[cmd.Name] = spec;
            }
        }
        foreach (var hostCmd in FrameworkHostCommands.All)
        {
            if (FrameworkHostCommands.TryGetSpec(hostCmd) is { } hostSpec)
            {
                commandSpecs ??= new Dictionary<string, CommandSpec>(StringComparer.Ordinal);
                commandSpecs.TryAdd(hostCmd, hostSpec);
            }
        }

        _timelineCandidates = _timelineLoader.FindCandidatesInTimelinesRoots(
            EffectiveTimelinesDirectory,
            EffectiveBundledTimelinesDirectory,
            territoryId,
            rotationKey);
        _timelineCandidateNames = _timelineCandidates.Select(candidate => candidate.Name).ToArray();

        if (PickTimelineCandidate() is not { } candidate)
        {
            _activeTimelineName = null;
            _activeCandidate = null;
            _activeTimelineFilePath = null;
            if (_timelineLoader.LastPackLoadDiagnostic is { Length: > 0 } packDiag)
            {
                _lastTimelineOutcome = EncounterTimelineLoadOutcome.InvalidJson;
                _lastTimelineDiagnostic = $"Official content pack failed validation: {packDiag}";
            }
            else
            {
                _lastTimelineOutcome = EncounterTimelineLoadOutcome.None;
                _lastTimelineDiagnostic = null;
            }
            resolveMeta = new TimelineResolveMeta(
                null,
                null,
                null,
                null,
                false,
                _timelineCandidates.Count,
                _timelineOverride,
                territoryId,
                rotationKey,
                0,
                false,
                false);
            return null;
        }

        var result = _allowAsyncScriptCompilation
            ? _timelineLoader.LoadWithoutScriptCompilation(candidate.FilePath, rotation.SessionKey, mutationKeys, commandNames, hotkeyKeys, actionKeys, factNames, commandSpecs)
            : _timelineLoader.Load(candidate.FilePath, rotation.SessionKey, mutationKeys, commandNames, hotkeyKeys, actionKeys, factNames, commandSpecs);

        _activeTimelineFilePath = result.FilePath ?? candidate.FilePath;
        _lastTimelineOutcome = result.Outcome;
        var hasEncounterScript = result.PendingEncounterScriptCompile is not null
            || result.Publication?.EncounterScriptPaths is { Length: > 0 }
            || result.CompiledEncounterScript is not null
            || result.EncounterScriptInitFailureReason is not null;
        var hasJobScript = !result.IsEncounterOnly
            && (result.PendingScriptCompile is not null
                || result.Publication?.ScriptPaths is { Length: > 0 }
                || result.CompiledScript is not null
                || result.ScriptInitFailureReason is not null);
        var phaseCount = result.Publication?.Schedule?.PhaseGraph?.Phases.Count ?? 0;
        var encounterName = result.IsEncounterOnly
            ? candidate.Name
            : (result.EncounterId ?? (result.EncounterFilePath is not null ? Path.GetFileNameWithoutExtension(result.EncounterFilePath) : null));
        resolveMeta = new TimelineResolveMeta(
            candidate.Name,
            _activeTimelineFilePath,
            encounterName,
            result.EncounterFilePath,
            result.IsEncounterOnly,
            _timelineCandidates.Count,
            _timelineOverride,
            territoryId,
            rotationKey,
            phaseCount,
            hasEncounterScript,
            hasJobScript);

        if (result.Outcome == EncounterTimelineLoadOutcome.Loaded && result.Publication is { } external)
        {
            _activeTimelineName = candidate.Name;
            _activeCandidate = candidate;
            _lastTimelineDiagnostic = null;

            if (result.PendingScriptCompile is not null || result.PendingEncounterScriptCompile is not null)
            {
                pendingScriptMount = new PendingScriptMount(
                    rotation.SessionKey,
                    territoryId,
                    candidate.Name,
                    _activeTimelineFilePath,
                    result.PendingScriptCompile,
                    result.PendingEncounterScriptCompile,
                    external.Schedule,
                    external.ScriptPaths,
                    external.EncounterScriptPaths,
                    mutationKeys,
                    commandNames,
                    hotkeyKeys,
                    actionKeys,
                    factNames,
                    commandSpecs,
                    resolveMeta);
            }
            else
            {
                if (result.CompiledScript is not null || result.ScriptInitFailureReason is not null)
                {
                    var persistedOptions = _configuration?.CombatRoutine.GetTimelineOptions(territoryId, rotationKey, candidate.Name);
                    try
                    {
                        _scriptHost = CreateScriptHost(
                            external.Schedule,
                            external.JobPlan,
                            mutationKeys,
                            commandNames,
                            hotkeyKeys,
                            commandSpecs,
                            result.CompiledScript,
                            result.ScriptInitFailureReason,
                            persistedOptions);
                    }
                    catch
                    {
                        result.CompiledScript?.Dispose();
                        result.CompiledEncounterScript?.Dispose();
                        throw;
                    }
                }

                if (result.CompiledEncounterScript is not null || result.EncounterScriptInitFailureReason is not null)
                {
                    try
                    {
                        _encounterSensorHost = CreateEncounterSensorHost(
                            external.Schedule,
                            external.EncounterPlan,
                            result.CompiledEncounterScript,
                            result.EncounterScriptInitFailureReason);
                    }
                    catch
                    {
                        result.CompiledEncounterScript?.Dispose();
                        throw;
                    }
                }
            }
            return external;
        }

        result.CompiledScript?.Dispose();
        result.CompiledEncounterScript?.Dispose();

        // 静默处理的话：文件写坏、引用写错、schema 版本不对，作者看到的只是"时间轴没生效"。
        // 数据从包里搬出来之后"忘了放"会变成常态，至少要留下一条能查的日志。
        CoreLogger.Warning($"Timeline '{candidate.Name}' failed to load ({result.Outcome}): {result.Diagnostic} [{result.FilePath}]");
        _activeTimelineName = null;
        _activeCandidate = null;
        _lastTimelineDiagnostic = result.Diagnostic;
        return null;
    }

    private void CompleteAsyncScriptCompile(
        long generation,
        long elapsedMs,
        PendingScriptMount mount,
        TimelineInterpreter timeline,
        TimelineScriptCompileOutcome? jobOutcome,
        TimelineScriptCompileOutcome? encounterOutcome)
    {
        if (encounterOutcome is not null)
            EncounterTimelineLoader.EmitScriptWarnings(encounterOutcome.Warnings);
        if (jobOutcome is not null)
            EncounterTimelineLoader.EmitScriptWarnings(jobOutcome.Warnings);

        var hasJobScript = mount.JobRequest is not null;
        var hasEncounterScript = mount.EncounterRequest is not null;

        if (_disposed
            || _scriptCompileCoordinator is null
            || generation != _scriptCompileCoordinator.Generation
            || _activeTimeline is null
            || _timelineOwner != mount.SessionKey
            || _lastTerritoryId != mount.TerritoryId
            || !string.Equals(_activeTimelineFilePath, mount.ActiveTimelineFilePath, StringComparison.OrdinalIgnoreCase))
        {
            jobOutcome?.CompiledScript?.Dispose();
            encounterOutcome?.CompiledScript?.Dispose();
            if (CombatLog.IsActive && _scriptCompileCoordinator?.TryMarkGenerationDiscarded(generation) == true)
                EmitCompileEvent(CombatLogLevel.Debug, "stale_discard", generation, elapsedMs, hasJobScript, hasEncounterScript, null);
            return;
        }

        _scriptCompileCoordinator.MarkGenerationCompleted(generation);

        if (encounterOutcome is { FailureOutcome: not EncounterTimelineLoadOutcome.None })
        {
            jobOutcome?.CompiledScript?.Dispose();
            FailAsyncMount(generation, elapsedMs, mount, timeline, encounterOutcome.FailureOutcome, encounterOutcome.FailureDiagnostic);
            return;
        }

        if (jobOutcome is { FailureOutcome: not EncounterTimelineLoadOutcome.None })
        {
            encounterOutcome?.CompiledScript?.Dispose();
            FailAsyncMount(generation, elapsedMs, mount, timeline, jobOutcome.FailureOutcome, jobOutcome.FailureDiagnostic);
            return;
        }

        CompiledTimelineScript? compiledEncounterScript = null;
        TimelineCompiledEncounterPlan? encounterPlan = null;
        string? encounterInitFailure = null;
        if (encounterOutcome is not null)
        {
            if (encounterOutcome.ScriptInitFailureReason is not null)
            {
                encounterInitFailure = encounterOutcome.ScriptInitFailureReason;
            }
            else if (encounterOutcome.CompiledScript is { } compiledEncounter)
            {
                var encExtraction = TimelineEncounterPlanExtractor.Extract(compiledEncounter, mount.Schedule);
                EncounterTimelineLoader.EmitPlanWarnings(encExtraction.Diagnostics);
                if (!encExtraction.Success || encExtraction.Plan is null)
                {
                    compiledEncounter.Dispose();
                    jobOutcome?.CompiledScript?.Dispose();
                    FailAsyncMount(
                        generation,
                        elapsedMs,
                        mount,
                        timeline,
                        EncounterTimelineLoadOutcome.InvalidJson,
                        EncounterTimelineLoader.FormatPlanDiagnostics(encExtraction.Diagnostics));
                    return;
                }

                compiledEncounterScript = compiledEncounter;
                encounterPlan = encExtraction.Plan;
            }
        }

        CompiledTimelineScript? compiledJobScript = null;
        TimelineCompiledJobPlan? jobPlan = null;
        string? jobInitFailure = null;
        if (jobOutcome is not null)
        {
            if (jobOutcome.ScriptInitFailureReason is not null)
            {
                jobInitFailure = jobOutcome.ScriptInitFailureReason;
            }
            else if (jobOutcome.CompiledScript is { } compiledJob)
            {
                var extraction = TimelineScriptPlanExtractor.Extract(compiledJob, mount.Schedule);
                EncounterTimelineLoader.EmitPlanWarnings(extraction.Diagnostics);
                if (!extraction.Success || extraction.Plan is null)
                {
                    compiledJob.Dispose();
                    compiledEncounterScript?.Dispose();
                    FailAsyncMount(
                        generation,
                        elapsedMs,
                        mount,
                        timeline,
                        EncounterTimelineLoadOutcome.InvalidJson,
                        EncounterTimelineLoader.FormatPlanDiagnostics(extraction.Diagnostics));
                    return;
                }

                if (!EncounterTimelineLoader.ValidateJobPlanReferences(
                        extraction.Plan,
                        mount.MutationKeys,
                        mount.CommandNames,
                        mount.CommandSpecs,
                        mount.HotkeyKeys,
                        mount.ActionKeys,
                        mount.FactNames,
                        out var refDiagnostic))
                {
                    compiledJob.Dispose();
                    compiledEncounterScript?.Dispose();
                    FailAsyncMount(generation, elapsedMs, mount, timeline, EncounterTimelineLoadOutcome.InvalidReference, refDiagnostic);
                    return;
                }

                compiledJobScript = compiledJob;
                jobPlan = extraction.Plan;
            }
        }

        var updatedSchedule = mount.Schedule is not null && jobPlan is not null && jobPlan.ProjectedBurstWindows.Count > 0
            ? mount.Schedule.WithBurstWindows(jobPlan.ProjectedBurstWindows)
            : mount.Schedule;

        var updatedPublication = new TimelinePublication(
            mount.SessionKey,
            updatedSchedule,
            mount.ScriptPaths,
            jobPlan,
            compiledJobScript,
            mount.EncounterScriptPaths,
            encounterPlan,
            compiledEncounterScript,
            _activeTimeline?.ForecastAnnotation,
            _activeTimeline?.ForecastSourcePath,
            _activeTimeline?.ForecastIsolationReason,
            _activeTimeline?.ForecastContentRevision ?? 0);

        var rejection = timeline.Publish(updatedPublication, mount.SessionKey);
        if (rejection != TimelineRejectionReason.None)
        {
            compiledJobScript?.Dispose();
            compiledEncounterScript?.Dispose();
            FailAsyncMount(
                generation,
                elapsedMs,
                mount,
                timeline,
                EncounterTimelineLoadOutcome.InvalidReference,
                $"Runtime rejected timeline: {rejection}");
            return;
        }

        _activeTimeline = updatedPublication;
        _timelineSnapshot?.Set(updatedSchedule);
        _targetSelector?.SetTimelineSchedule(updatedSchedule);
        SyncActiveOptionsAndPhases(updatedPublication, mount.TerritoryId, mount.ResolveMeta.RotationKey, mount.CandidateName);
        _lastObservedRunGeneration = timeline.RunGeneration;
        _lastObservedPhaseState = timeline.PhaseState;

        DisposeTimelineScriptHostOnly();
        if (compiledJobScript is not null || jobInitFailure is not null)
        {
            var persistedOptions = _configuration?.CombatRoutine.GetTimelineOptions(mount.TerritoryId, mount.ResolveMeta.RotationKey, mount.CandidateName);
            try
            {
                _scriptHost = CreateScriptHost(
                    updatedSchedule,
                    jobPlan,
                    mount.MutationKeys,
                    mount.CommandNames,
                    mount.HotkeyKeys,
                    mount.CommandSpecs,
                    compiledJobScript,
                    jobInitFailure,
                    persistedOptions);
            }
            catch
            {
                compiledJobScript?.Dispose();
                compiledEncounterScript?.Dispose();
                throw;
            }
        }

        DisposeEncounterSensorHostOnly();
        if (compiledEncounterScript is not null || encounterInitFailure is not null)
        {
            try
            {
                _encounterSensorHost = CreateEncounterSensorHost(
                    updatedSchedule,
                    encounterPlan,
                    compiledEncounterScript,
                    encounterInitFailure);
            }
            catch
            {
                compiledEncounterScript?.Dispose();
                throw;
            }
        }

        if (CombatLog.IsActive)
            EmitCompileEvent(CombatLogLevel.Info, "completed", generation, elapsedMs, hasJobScript, hasEncounterScript, null);
    }

    private void FailAsyncMount(
        long generation,
        long elapsedMs,
        PendingScriptMount mount,
        TimelineInterpreter timeline,
        EncounterTimelineLoadOutcome failureOutcome,
        string failureDiagnostic)
    {
        var prevTB = _timelineHoldsBurst;
        var prevSB = _scopeHoldsBurst;
        var prevInt = _timelineHoldsInterrupt;
        var prevPhaseId = _lastObservedPhaseState.PhaseId;

        CoreLogger.Warning($"Timeline '{mount.CandidateName}' failed to load ({failureOutcome}): {failureDiagnostic} [{mount.ActiveTimelineFilePath}]");
        DisposeTimelineScriptHostOnly();
        DisposeEncounterSensorHostOnly();
        _timelineHoldsBurst = false;
        _scopeHoldsBurst = false;
        _timelineHoldsInterrupt = false;
        _timelineHoldsAoe = false;
        ClearAllTimelineScopes();
        _phaseScopesClearedRun = -1;
        _phaseScopesClearedTransitionCount = -1;
        _targetSelector?.SetTimelineSchedule(null);
        EmitHoldEdgesIfChanged(prevTB, prevSB, prevInt, "compile_failed", prevPhaseId);

        _activeTimeline = null;
        _activeTimelineName = null;
        _activeCandidate = null;
        _timelineSnapshot?.ClearForecastAnnotation();
        _activeOptions = [];
        _activeOptionValues.Clear();
        _activePhaseIds = [];
        _lastTimelineOutcome = failureOutcome;
        _lastTimelineDiagnostic = failureDiagnostic;
        _lastObservedPhaseState = default;
        _lastTrackedPhaseId = null;
        timeline.Clear();
        _timelineSnapshot?.Set(null);

        if (CombatLog.IsActive)
        {
            EmitCompileEvent(
                CombatLogLevel.Warning,
                "failed",
                generation,
                elapsedMs,
                mount.JobRequest is not null,
                mount.EncounterRequest is not null,
                failureDiagnostic);
            EmitLoadOutcome(mount.ResolveMeta, failureOutcome, failureDiagnostic);
        }
        CombatLog.Current?.UpdateTimelines(null, null);
    }

    private TimelineScriptHost CreateScriptHost(
        TimelineSchedule? schedule,
        TimelineCompiledJobPlan? jobPlan,
        HashSet<string> mutationKeys,
        HashSet<string> commandNames,
        HashSet<string> hotkeyKeys,
        Dictionary<string, CommandSpec>? commandSpecs,
        CompiledTimelineScript? compiledScript,
        string? initFailureReason,
        IReadOnlyDictionary<string, string>? optionOverrides)
        => compiledScript is not null
            ? new TimelineScriptHost(
                compiledScript,
                jobPlan,
                schedule,
                mutationKeys,
                commandNames,
                hotkeyKeys,
                commandSpecs: commandSpecs,
                optionOverrides: optionOverrides,
                notifySink: _notifySink)
            : TimelineScriptHost.CreateTripped(
                initFailureReason ?? "script initialization failed",
                schedule,
                mutationKeys,
                commandNames,
                hotkeyKeys,
                commandSpecs: commandSpecs);

    private void SyncActiveOptionsAndPhases(
        TimelinePublication? publication,
        uint territoryId,
        string? rotationKey,
        string? timelineName)
    {
        _activeOptionValues.Clear();
        var declaredOptions = publication?.JobPlan?.Options;
        if (declaredOptions is { Count: > 0 })
        {
            var persisted = !string.IsNullOrWhiteSpace(rotationKey) && !string.IsNullOrWhiteSpace(timelineName)
                ? _configuration?.CombatRoutine.GetTimelineOptions(territoryId, rotationKey, timelineName)
                : null;
            var defs = new TimelineOptionDefinition[declaredOptions.Count];
            for (var i = 0; i < declaredOptions.Count; i++)
            {
                var def = declaredOptions[i].Definition;
                defs[i] = def;
                var value = def.DefaultValue;
                if (persisted is not null
                    && persisted.TryGetValue(def.Key, out var saved)
                    && IsAllowedOptionValue(def.AllowedValues, saved))
                {
                    value = saved;
                }
                _activeOptionValues[def.Key] = value;
            }
            _activeOptions = defs;
        }
        else
        {
            _activeOptions = [];
        }

        var phases = publication?.Schedule?.PhaseGraph?.Phases;
        if (phases is { Count: > 0 })
        {
            var ids = new string[phases.Count];
            for (var i = 0; i < phases.Count; i++)
                ids[i] = phases[i].Id;
            _activePhaseIds = ids;
        }
        else
        {
            _activePhaseIds = [];
        }
    }

    private void WarnIfLegacyUserDirectoriesNonEmpty()
    {
        if (_legacyDirectoriesWarned)
            return;
        _legacyDirectoriesWarned = true;

        if (string.IsNullOrWhiteSpace(_pluginConfigDirectory))
            return;

        string[] legacyDirs =
        [
            Path.Combine(_pluginConfigDirectory, "Timelines"),
            Path.Combine(_pluginConfigDirectory, "Duties"),
            Path.Combine(_pluginConfigDirectory, "Packs", "local", "timeline"),
        ];

        List<string>? nonEmpty = null;
        for (var i = 0; i < legacyDirs.Length; i++)
        {
            if (DirectoryContainsFiles(legacyDirs[i]))
                (nonEmpty ??= new List<string>(3)).Add(legacyDirs[i]);
        }

        if (nonEmpty is { Count: > 0 })
        {
            CoreLogger.Warning(
                $"Legacy or local timeline directories contain files that are not auto-loaded at runtime ({string.Join(", ", nonEmpty)}). " +
                "Runtime loads timelines exclusively from the official content pack (Packs/_official).");
        }
    }

    private static bool DirectoryContainsFiles(string directory)
    {
        try
        {
            if (!Directory.Exists(directory))
                return false;
            using var enumerator = Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).GetEnumerator();
            return enumerator.MoveNext();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool IsAllowedOptionValue(IReadOnlyList<string> allowedValues, string? value)
    {
        if (string.IsNullOrEmpty(value))
            return false;
        for (var i = 0; i < allowedValues.Count; i++)
        {
            if (string.Equals(allowedValues[i], value, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private void EmitTimelineNotification(string message, TimelineNotifyKind kind)
    {
        if (_configuration is { CombatRoutine.TimelineNotificationsEnabled: false } || _toastGui is null)
            return;
        try
        {
            if (kind == TimelineNotifyKind.Warning)
                _toastGui.ShowError(message);
            else
                _toastGui.ShowNormal(message);
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"Timeline toast notification failed ({ex.GetType().Name}: {ex.Message}).");
        }
    }

    private static EncounterSensorHost CreateEncounterSensorHost(
        TimelineSchedule? schedule,
        TimelineCompiledEncounterPlan? encounterPlan,
        CompiledTimelineScript? compiledEncounterScript,
        string? initFailureReason)
        => compiledEncounterScript is not null
            ? new EncounterSensorHost(compiledEncounterScript, encounterPlan, schedule)
            : EncounterSensorHost.CreateTripped(
                initFailureReason ?? "encounter sensor initialization failed",
                schedule);

    // 场景与 acrId 过滤已经由 FindCandidates 做完；这里只处理"仍有多份"：用户选过就用他选的，
    // 没选过（或选的那份在当前场景里不存在）就取排在最前的那份，结果是确定的。
    private TimelineCandidate? PickTimelineCandidate()
    {
        if (_timelineCandidates.Count == 0)
            return null;
        if (_timelineOverride is { } name)
        {
            foreach (var candidate in _timelineCandidates)
            {
                if (string.Equals(candidate.Name, name, StringComparison.Ordinal))
                    return candidate;
            }
        }
        return _timelineCandidates[0];
    }

    private void DisposeTimelineScript()
    {
        _scriptCompileCoordinator?.CancelPending();
        DisposeTimelineScriptHostOnly();
        DisposeEncounterSensorHostOnly();
    }

    private void DisposeTimelineScriptHostOnly()
    {
        var host = _scriptHost;
        _scriptHost = null;
        host?.Dispose();
    }

    private void DisposeEncounterSensorHostOnly()
    {
        var host = _encounterSensorHost;
        _encounterSensorHost = null;
        host?.Dispose();
    }

    private void EmitHoldEdgesIfChanged(
        bool prevTimelineBurst,
        bool prevScopeBurst,
        bool prevInterrupt,
        string source,
        string? phaseId)
    {
        if (!CombatLog.IsActive)
            return;

        if (prevTimelineBurst != _timelineHoldsBurst || prevScopeBurst != _scopeHoldsBurst)
        {
            CombatLog.Info(
                CombatLogCategory.Job,
                "job.hold_burst",
                nameof(TimelineSessionCoordinator),
                null,
                CombatLog.Field("holding", HoldsBurst),
                CombatLog.Field("timelineHold", _timelineHoldsBurst),
                CombatLog.Field("scopeHold", _scopeHoldsBurst),
                CombatLog.Field("source", source),
                phaseId is null ? CombatLog.FieldNull("phaseId") : CombatLog.Field("phaseId", phaseId));
        }

        if (prevInterrupt != _timelineHoldsInterrupt)
        {
            CombatLog.Info(
                CombatLogCategory.Job,
                "job.hold_interrupt",
                nameof(TimelineSessionCoordinator),
                null,
                CombatLog.Field("holding", _timelineHoldsInterrupt),
                CombatLog.Field("source", source),
                phaseId is null ? CombatLog.FieldNull("phaseId") : CombatLog.Field("phaseId", phaseId));
        }
    }

    private static void EmitActionDispatch(
        string kind,
        string target,
        string? value,
        string? nodeId,
        string? phaseId)
    {
        CombatLog.Info(
            CombatLogCategory.Job,
            "job.action.dispatch",
            nameof(TimelineSessionCoordinator),
            null,
            CombatLog.Field("kind", kind),
            CombatLog.Field("target", target),
            value is null ? CombatLog.FieldNull("value") : CombatLog.Field("value", value),
            nodeId is null ? CombatLog.FieldNull("nodeId") : CombatLog.Field("nodeId", nodeId),
            phaseId is null ? CombatLog.FieldNull("phaseId") : CombatLog.Field("phaseId", phaseId));
    }

    private static void EmitActionDrop(string target, string reason, string? phaseId)
    {
        CombatLog.Warning(
            CombatLogCategory.Job,
            "job.action.drop",
            nameof(TimelineSessionCoordinator),
            null,
            CombatLog.Field("target", target),
            CombatLog.Field("reason", reason),
            phaseId is null ? CombatLog.FieldNull("phaseId") : CombatLog.Field("phaseId", phaseId));
    }

    private static string? FormatCommandArgs(IReadOnlyDictionary<string, TimelineValue>? args)
    {
        if (args is null || args.Count == 0)
            return null;

        var sb = new StringBuilder(32);
        var first = true;
        foreach (var kv in args)
        {
            if (!first)
                sb.Append(',');
            first = false;
            sb.Append(kv.Key).Append('=');
            switch (kv.Value.Kind)
            {
                case TimelineValueKind.Bool:
                    sb.Append(kv.Value.Bool ? "true" : "false");
                    break;
                case TimelineValueKind.Int64:
                case TimelineValueKind.DurationMs:
                    sb.Append(kv.Value.Int64.ToString(CultureInfo.InvariantCulture));
                    break;
                case TimelineValueKind.FiniteDouble:
                    sb.Append(kv.Value.FiniteDouble.ToString(CultureInfo.InvariantCulture));
                    break;
                case TimelineValueKind.Utf8String:
                    sb.Append(kv.Value.Utf8String);
                    break;
            }
        }
        return sb.ToString();
    }

    private static void EmitLoadOutcome(
        TimelineResolveMeta meta,
        EncounterTimelineLoadOutcome outcome,
        string? diagnostic)
    {
        if (!CombatLog.IsActive)
            return;

        if (meta.IsEncounterOnly)
        {
            EmitLoadRecord(CombatLogCategory.Enc, "enc.load", meta, outcome, diagnostic);
            return;
        }

        if (meta.EncounterFilePath is not null || outcome == EncounterTimelineLoadOutcome.Loaded)
            EmitLoadRecord(CombatLogCategory.Enc, "enc.load", meta with { CandidateName = meta.EncounterName, FilePath = meta.EncounterFilePath ?? meta.FilePath }, outcome, diagnostic);

        EmitLoadRecord(CombatLogCategory.Job, "job.load", meta, outcome, diagnostic);
    }

    private static void EmitLoadRecord(
        CombatLogCategory category,
        string ev,
        TimelineResolveMeta meta,
        EncounterTimelineLoadOutcome outcome,
        string? diagnostic)
    {
        var level = outcome is EncounterTimelineLoadOutcome.Loaded or EncounterTimelineLoadOutcome.None
            ? CombatLogLevel.Info
            : CombatLogLevel.Warning;
        CombatLog.Write(
            level,
            category,
            ev,
            nameof(TimelineSessionCoordinator),
            diagnostic,
            meta.CandidateName is null ? CombatLog.FieldNull("name") : CombatLog.Field("name", meta.CandidateName),
            meta.FilePath is null ? CombatLog.FieldNull("filePath") : CombatLog.Field("filePath", meta.FilePath),
            CombatLog.Field("outcome", outcome.ToString()),
            diagnostic is null ? CombatLog.FieldNull("diagnostic") : CombatLog.Field("diagnostic", diagnostic),
            CombatLog.Field("candidateCount", (long)meta.CandidateCount),
            meta.OverrideName is null ? CombatLog.FieldNull("overrideName") : CombatLog.Field("overrideName", meta.OverrideName),
            CombatLog.Field("territoryId", (long)meta.TerritoryId),
            CombatLog.Field("rotationKey", meta.RotationKey),
            CombatLog.Field("phaseCount", (long)meta.PhaseCount),
            CombatLog.Field("hasEncounterScript", meta.HasEncounterScript),
            CombatLog.Field("hasJobScript", meta.HasJobScript));
    }

    private static void EmitCompileEvent(
        CombatLogLevel level,
        string status,
        long generation,
        long elapsedMs,
        bool hasJobScript,
        bool hasEncounterScript,
        string? error)
    {
        CombatLog.Write(
            level,
            CombatLogCategory.Job,
            "job.compile",
            nameof(TimelineSessionCoordinator),
            error,
            CombatLog.Field("status", status),
            CombatLog.Field("generation", generation),
            CombatLog.Field("elapsedMs", elapsedMs),
            CombatLog.Field("hasJobScript", hasJobScript),
            CombatLog.Field("hasEncounterScript", hasEncounterScript),
            error is null ? CombatLog.FieldNull("error") : CombatLog.Field("error", error));
    }

    private readonly record struct TimelineResolveMeta(
        string? CandidateName,
        string? FilePath,
        string? EncounterName,
        string? EncounterFilePath,
        bool IsEncounterOnly,
        int CandidateCount,
        string? OverrideName,
        uint TerritoryId,
        string RotationKey,
        int PhaseCount,
        bool HasEncounterScript,
        bool HasJobScript);

    private sealed record PendingScriptMount(
        PackageSessionKey SessionKey,
        uint TerritoryId,
        string CandidateName,
        string ActiveTimelineFilePath,
        TimelineScriptCompileRequest? JobRequest,
        TimelineScriptCompileRequest? EncounterRequest,
        TimelineSchedule? Schedule,
        string[]? ScriptPaths,
        string[]? EncounterScriptPaths,
        HashSet<string> MutationKeys,
        HashSet<string> CommandNames,
        HashSet<string> HotkeyKeys,
        HashSet<string> ActionKeys,
        HashSet<string> FactNames,
        Dictionary<string, CommandSpec>? CommandSpecs,
        TimelineResolveMeta ResolveMeta);

    // 后台执行冷 Roslyn 编译并通过 FrameworkDispatcher 切回框架线程挂载，同时按代次取消并丢弃过期产物。
    [SuppressMessage("AEAssist4", "AEAS0010",
        Justification = "Cold Roslyn compilation of optional timeline scripts runs off the framework thread and posts back via FrameworkDispatcher.")]
    [SuppressMessage("AEAssist4", "AEAS0008",
        Justification = "Measure background Roslyn compilation duration for combat log telemetry when no IClock is injected.")]
    private sealed class AsyncScriptCompileCoordinator(FrameworkDispatcher dispatcher, IClock? clock) : IDisposable
    {
        private CancellationTokenSource? _activeCts;
        private long _generation;
        private long _activeCompileStartMs;
        private bool _activeHasJobScript;
        private bool _activeHasEncounterScript;
        private bool _activePending;
        private long _lastLoggedDiscardGeneration;
        private int _disposed;

        private bool IsDisposed => Volatile.Read(ref _disposed) != 0;

        public long Generation => _generation;

        public void MarkGenerationCompleted(long generation)
        {
            if (generation == _generation)
                _activePending = false;
        }

        public bool TryMarkGenerationDiscarded(long generation)
        {
            if (_lastLoggedDiscardGeneration == generation)
                return false;
            _lastLoggedDiscardGeneration = generation;
            return true;
        }

        public void CancelPending()
        {
            var prevGeneration = _generation;
            var wasPending = _activePending;
            var startMs = _activeCompileStartMs;
            var hasJob = _activeHasJobScript;
            var hasEnc = _activeHasEncounterScript;
            _activePending = false;

            _generation++;
            var cts = _activeCts;
            _activeCts = null;
            if (cts is not null)
            {
                // CTS 由后台 Task.Run 的 finally 负责释放，避免 Roslyn 编译仍持有 token 时触发 ObjectDisposedException。
                try { cts.Cancel(); }
                catch (ObjectDisposedException) { }
            }

            if (wasPending && CombatLog.IsActive && TryMarkGenerationDiscarded(prevGeneration))
            {
                var elapsedMs = Math.Max(0L, NowMs() - startMs);
                EmitCompileEvent(CombatLogLevel.Debug, "stale_discard", prevGeneration, elapsedMs, hasJob, hasEnc, null);
            }
        }

        public long Start(
            TimelineScriptCompileRequest? jobRequest,
            TimelineScriptCompileRequest? encounterRequest,
            Action<long, long, TimelineScriptCompileOutcome?, TimelineScriptCompileOutcome?> onCompleted)
        {
            CancelPending();
            if (IsDisposed)
                return _generation;

            var generation = _generation;
            var startMs = NowMs();
            _activeCompileStartMs = startMs;
            _activeHasJobScript = jobRequest is not null;
            _activeHasEncounterScript = encounterRequest is not null;
            _activePending = true;

            var cts = new CancellationTokenSource();
            _activeCts = cts;
            var token = cts.Token;

            _ = Task.Run(() =>
            {
                try
                {
                    if (IsDisposed || token.IsCancellationRequested)
                        return;

                    TimelineScriptCompileOutcome? encounterOutcome = null;
                    if (encounterRequest is not null)
                        encounterOutcome = CompileSafely(encounterRequest, token);

                    if (IsDisposed || token.IsCancellationRequested)
                    {
                        DisposeOutcome(encounterOutcome);
                        return;
                    }

                    TimelineScriptCompileOutcome? jobOutcome = null;
                    if (jobRequest is not null)
                        jobOutcome = CompileSafely(jobRequest, token);

                    if (IsDisposed || token.IsCancellationRequested)
                    {
                        DisposeOutcome(encounterOutcome);
                        DisposeOutcome(jobOutcome);
                        return;
                    }

                    var elapsedMs = Math.Max(0L, NowMs() - startMs);
                    try
                    {
                        dispatcher.Post(() =>
                        {
                            if (IsDisposed)
                            {
                                DisposeOutcome(encounterOutcome);
                                DisposeOutcome(jobOutcome);
                                return;
                            }
                            onCompleted(generation, elapsedMs, jobOutcome, encounterOutcome);
                        });
                    }
                    catch (Exception ex)
                    {
                        DisposeOutcome(encounterOutcome);
                        DisposeOutcome(jobOutcome);
                        if (ex is not (InvalidOperationException or ObjectDisposedException))
                            CoreLogger.Warning($"Timeline script background compile post failed: {ex.Message}");
                    }
                }
                catch (Exception ex)
                {
                    if (ex is not (InvalidOperationException or ObjectDisposedException))
                        CoreLogger.Warning($"Timeline script background compile failed: {ex.Message}");
                }
                finally
                {
                    try { cts.Dispose(); }
                    catch (ObjectDisposedException) { }
                }
            }, CancellationToken.None);

            return generation;
        }

        private static void DisposeOutcome(TimelineScriptCompileOutcome? outcome)
        {
            try { outcome?.CompiledScript?.Dispose(); }
            catch (Exception ex) { CoreLogger.Warning($"Failed to dispose discarded script: {ex.Message}"); }
        }

        private long NowMs()
            => clock?.ElapsedMs ?? (Stopwatch.GetTimestamp() * 1000L / Stopwatch.Frequency);

        private static TimelineScriptCompileOutcome? CompileSafely(
            TimelineScriptCompileRequest request,
            CancellationToken token)
        {
            try
            {
                return EncounterTimelineLoader.CompilePreparedScripts(request, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return null;
            }
            catch (Exception ex)
            {
                return new TimelineScriptCompileOutcome(
                    null,
                    null,
                    EncounterTimelineLoadOutcome.InvalidJson,
                    $"Timeline script compilation failed: {ex.Message}",
                    []);
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
                return;
            CancelPending();
        }
    }
}
