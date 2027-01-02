using System.Numerics;
using AEAssist4.Actions;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Framework.Automation;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.OnlineData;
using AEAssist4.Framework.Services;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using AEAssist4.TargetSelector;
using Dalamud.Game.DutyState;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.CombatRoutine;

// 协调帧发布、动作调度与战斗循环生命周期。
[Service]
public sealed partial class CombatRoutineService : ICombatRoutineService, ICombatRoutineHost, IActionExecutionHost, IManualActionExecutionHost, IFaceAwayControl, AEAssist4.Movement.ICombatPositioningRangeFeedbackSource, AEAssist4.Movement.IExternalFacingSource, IEncounterForecastSource, IDisposable
{
    private const int SnapshotSchemaVersion = 7;
    private readonly CombatActionServices _api;
    private readonly CombatFrameInputs _inputs;
    private readonly ICombatFrameTargetSelector? _targetSelector;
    private readonly CombatCollaborationHub _collaboration;
    private readonly CombatIpcFacade _ipc;
    private readonly CombatRoutineTelemetry _telemetry;
    private readonly CombatCastTracker _casts;
    private readonly CombatActivityFeed _activity = new();
    private uint _cachedNoCastingNameStatusId;
    private string? _cachedNoCastingStatusName;
    private long? _lastWarnedKnockbackAtMs;
    private readonly IEncounterCombatHook[] _encounterCombatHooks = [];
    private long? _lastWarnedRaidwideAtMs;
    private long? _lastWarnedTankBusterAtMs;
    private bool _lastTimelineHoldsBurst;
    private bool _lastTimelineHoldsAoe;
    private bool _lastTimelineHoldsInterrupt;
    private int _previewActivityIndex;
    private readonly CombatScheduler _execution;
    private TimelineFaceAwayController? _faceAway;
    // 反射/未初始化实例（如契约握手测试）没有构造期注入；按需回退为无战斗能力的空实现。
    private TimelineFaceAwayController FaceAwayController => _faceAway ??= new TimelineFaceAwayController(null);
    private readonly DamageMarkerTracker? _damageMarkers;
    private bool _frameConsumersNotified;
    private readonly GcdCycleTracker _gcdCycles = new();
    private readonly DutyActionAutomation _dutyActions;
    private HotbarPressSequence _hotbarPresses;
    private readonly PartyCooldownTracker _partyCooldownTracker = new();
    private readonly ExtendedCombatEvent[] _extendedEventScratch = new ExtendedCombatEvent[64];
    private readonly Func<ManualActionPress, bool> _captureManualAction;
    private readonly CombatFrameHandler<(TimelineInterpreter Timeline, IBindingDispatcher Dispatcher)> _runFrameHandler;
    private readonly CombatTimelineService? _timelineSnapshot;
    private readonly ICombatTimeline? _combatTimeline;
    private readonly TimelineSessionCoordinator? _timelineCoordinator;
    private readonly IDutyState? _dutyState;
    private readonly IPotionItemResolver _potions;
    private readonly Configuration _configuration;
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly CombatFramePublisher _frames;
    private readonly MemApiCombatFrameSnapshotSource? _nativeSource;
    private readonly IRotationUiService? _rotationUi;
    // 视线拒绝记忆：ValidateLive 与包侧 IsActionTargetReachable 拿到游戏的 562 就记一笔，发布器把未过期的项上帧，选择时跳过它们。
    private readonly TargetRejectionMemory _rejections = new();
    // 构造期预分配的 562 观测委托，避免热路径委托分配。
    private readonly Action<ulong, long> _observeLineOfSightBlocked;
    // 目标准入的限流日志与"来源不支持敌对列表"的一次性告警。
    private readonly TargetSelectionLog _targetAdmissionLog = new();
    // 目标准入的只读计数（按结论分桶 + 列表不可用帧数）。
    private TargetSelectionDiagnostics _targetSelectionDiagnostics;
    private LoadedRotation? _rotation;
    private EntitySnapshot[] _acrEntitiesBuffer = [];
    private ulong? _realCurrentTargetId;
    private CombatFrame? _activeTimelineFrame;
    private TimelineInterpreter? _lastTimelineInterpreter;
    private bool _inTimelineDispatch;
    private bool _updating;
    private bool _enabled;
    private bool _paused;
    private bool _stopped;
    private long _burstSuppressedUntilMs = long.MinValue;
    private long _externalNoCastingUntilMs = long.MinValue;
    private bool _externalCombatSuppressed;
    private readonly AEAssist4.Movement.MovementStartLatch _movementStartLatch = new();

    // 同源当前运动约束快照：供 v3 DecisionView.Constraints 合并与提交门使用（默认未知，不扩大许可）。
    private MotionConstraintSnapshot _lastMotionConstraintSnapshot;

    /// <summary>当前 800ms 起步锁存是否处于有效期内（测试与诊断）。</summary>
    internal bool IsMovementStartLatchActive => _movementStartLatch.IsActive;

    /// <summary>当前起步锁存起算时刻（毫秒；未激活时为 0）。</summary>
    internal long MovementStartLatchArmedAtMs => _movementStartLatch.ArmedAtMs;

    /// <summary>当前起步锁存到期时刻（毫秒；未激活时为 0）。</summary>
    internal long MovementStartLatchDeadlineMs => _movementStartLatch.DeadlineMs;

    /// <summary>起步锁存累计武装次数（同请求重复采样不得增加）。</summary>
    internal int MovementStartLatchArmCount => _movementStartLatch.ArmCount;

    /// <summary>起步锁存累计提前解除次数。</summary>
    internal int MovementStartLatchEarlyReleaseCount => _movementStartLatch.EarlyReleaseCount;

    /// <summary>最近一次起步锁存解除原因。</summary>
    internal AEAssist4.Movement.MovementStartLatchRelease MovementStartLatchLastRelease => _movementStartLatch.ReleaseReason;
    private (ulong RuntimeSessionId, uint TerritoryId, JobId? JobId)? _burstScope;
    private bool _burstObservedInCombat;
    private PartyPosition? _partyPositionOverride;
    private (ulong RuntimeSessionId, uint TerritoryId, JobId? JobId)? _partyPositionOverrideScope;
    private (ulong RuntimeSessionId, uint TerritoryId, JobId? JobId)? _lastObservedPartyPositionScope;
    private JobId? _lastObservedJobId;
    private JobRole? _lastObservedJobRole;
    private uint? _noCastingStatusId;
    private bool _disposed;
    private const float MaxExternalNoCastingSeconds = 30f;

    /// <summary>单帧停手状态评估结果：立即停手的状态 ID 与对新读条允许的最大时长（毫秒）。</summary>
    internal readonly record struct NoCastingStatusEvaluation(uint? SuppressingStatusId, long? MaxCastTimeMs);

    // 供测试注入停手规则表；为 null 时读取 OnlineDataCenter.NoCastingStatusRules。
    internal Func<NoCastingStatusTable?>? NoCastingStatusRulesOverride { get; set; }
    internal Func<IReadOnlySet<uint>?>? InvincibleStatusOverride { get; set; }
    /// <summary>供外部或测试注入敌方反伤刺（EnemySpikes）状态判定委托；仅抑制自动攻击。</summary>
    internal Func<uint, bool>? EnemySpikesStatusPredicate { get; set; }

    [ActivatorUtilitiesConstructor]
    public CombatRoutineService(
        CombatActionServices api,
        CombatFrameInputs inputs,
        CombatCollaborationHub collaboration,
        Configuration configuration,
        IDalamudPluginInterface pluginInterface,
        TimelineSessionCoordinator timelineCoordinator,
        CombatTimelineService? timelineSnapshot = null,
        IDutyState? dutyState = null,
        IRotationUiService? rotationUi = null,
        ICombatTimeline? combatTimeline = null)
    {
        _api = api;
        _inputs = inputs;
        _targetSelector = inputs.TargetSelector;
        _collaboration = collaboration;
        _configuration = configuration;
        _pluginInterface = pluginInterface;
        _timelineCoordinator = timelineCoordinator;
        _timelineSnapshot = timelineSnapshot;
        _combatTimeline = combatTimeline ?? (timelineSnapshot is null ? null : new CombatTimelineProvider(timelineSnapshot));
        _dutyState = dutyState;
        _rotationUi = rotationUi;
        _faceAway = new TimelineFaceAwayController(api.Combat, delegateFacingToArbiter: collaboration.MovementArbiter is not null);
        _potions = new PotionItemResolver(configuration);
        _nativeSource = inputs.Source as MemApiCombatFrameSnapshotSource;
        _dutyActions = api.CreateDutyActions(configuration);
        _damageMarkers = inputs.CreateDamageMarkers();
        _observeLineOfSightBlocked = _rejections.Observe;
        _frames = inputs.CreatePublisher(configuration, _rejections,
            () => InvincibleStatusOverride?.Invoke() ?? inputs.OnlineData?.InvincibleStatus);
        var onlineData = inputs.OnlineData;
        var actuation = collaboration.Actuation;
        _execution = new(configuration.CombatRoutine, onlineData is null ? null : () => onlineData.AoeActions,
            frameworkActionDecision: new(configuration.CombatRoutine, api.Actions, api.Data, configuration.DutyActions, api.Duty),
            tankBusterActions: onlineData is null ? null : () => onlineData.TankDeathSentence, damageMarkers: _damageMarkers,
            actions: api.Actions, dutyActions: _dutyActions,
            timelineEvents: _combatTimeline is null ? null : () => _combatTimeline.Current?.Events,
            onLineOfSightBlocked: _observeLineOfSightBlocked,
            timelineContext: ReadTimelineMitigationContext,
            isServerActionEffectAvailable: () => IsServerActionEffectAvailable,
            onActionCommitted: OnActionCommitted,
            damageForecast: collaboration.DamageForecast,
            timelineMitigationCoverage: IsTimelineMitigationCovered,
            onMechanicActionSubmitted: actuation is not null ? actuation.ConfirmDutyActionSubmitted : null,
            outlookPreview: collaboration.Outlook,
            mobilitySource: actuation)
        {
            ActionEffectTargetSource = inputs.EventCapture as IActionEffectTargetSource,
            MovementApi = api.Movement
        };
        _captureManualAction = press => CanCaptureManualActions && _execution.TryQueueManualAction(press);
        _runFrameHandler = RunFrameFromPublisher;
        _casts = new(this, api, inputs, collaboration.MovementArbiter, configuration, _execution, _activity);
        _telemetry = new(this, api, inputs, configuration, _execution, _frames, timelineCoordinator);
        _enabled = configuration.CombatRoutine.IsEnabled;
        _ipc = new(this, pluginInterface, configuration, _targetSelector,
            TriggerExternalNoCasting, EndExternalNoCasting, TriggerExternalFaceAway, EndExternalFaceAway);
        _encounterCombatHooks = DsrSanctityKnockback.CreateDefaultHooks(ReadTimelinePhaseState);
        _nativeActionHost = new NativeActionExecutionHost(_api, _inputs, _configuration, _execution, () => ProbeRotationSettings);
        if (_dutyState is not null)
            _dutyState.DutyWiped += OnDutyWiped;
    }

    public bool IsEnabled
    {
        get => _enabled;
        set => SetEnabled(value);
    }

    /// <summary>受控发布一帧供无头夹具直接驱动，与服务内部帧发布器同源，避免反射访问私有字段。</summary>
    public bool TryPublishFrame(Action<CombatFrame> callback) => _frames.TryPublish(callback);

    public bool IsAutoMitigationEnabled
    {
        get => _configuration.CombatRoutine.AutoMitigation;
        set
        {
            if (IsAutoMitigationEnabled == value)
                return;
            _configuration.CombatRoutine.AutoMitigation = value;
            _configuration.Save(_pluginInterface);
            CombatRoutineTelemetry.EmitToggleLog("autoMitigation", value);
        }
    }

    public bool IsAutoPotionEnabled
    {
        get => _configuration.CombatRoutine.AutoPotion;
        set
        {
            if (IsAutoPotionEnabled == value)
                return;
            _configuration.CombatRoutine.AutoPotion = value;
            _configuration.Save(_pluginInterface);
            CombatRoutineTelemetry.EmitToggleLog("autoPotion", value);
        }
    }

    public bool IsBurstEnabled
    {
        get => _configuration.CombatRoutine.BurstEnabled;
        set
        {
            if (value)
                _burstSuppressedUntilMs = long.MinValue;
            if (IsBurstEnabled == value)
                return;
            _configuration.CombatRoutine.BurstEnabled = value;
            _configuration.Save(_pluginInterface);
            CoreLogger.Info($"ACR state: burstEnabled={value}");
            CombatRoutineTelemetry.EmitToggleLog("burst", value);
        }
    }

    private bool BurstDisabledAt(long nowMs) =>
        !IsBurstEnabled || (_timelineCoordinator?.HoldsBurst == true) || nowMs < _burstSuppressedUntilMs;

    private bool BurstHeldByTimelineOnlyAt(long nowMs) =>
        IsBurstEnabled && ((_timelineCoordinator?.HoldsBurst == true) || nowMs < _burstSuppressedUntilMs);

    private bool AoeDisabledAt() =>
        !IsAoeEnabled || (_timelineCoordinator?.HoldsAoe == true);

    public bool IsAoeEnabled
    {
        get => _configuration.CombatRoutine.AoeEnabled;
        set
        {
            if (IsAoeEnabled == value)
                return;
            _configuration.CombatRoutine.AoeEnabled = value;
            _configuration.Save(_pluginInterface);
            CoreLogger.Info($"ACR state: aoeEnabled={value}");
            CombatRoutineTelemetry.EmitToggleLog("aoe", value);
        }
    }

    public bool IsAutoInterruptEnabled
    {
        get => _configuration.CombatRoutine.AutoInterrupt;
        set
        {
            if (IsAutoInterruptEnabled == value)
                return;
            _configuration.CombatRoutine.AutoInterrupt = value;
            _configuration.Save(_pluginInterface);
            CoreLogger.Info($"ACR state: autoInterruptEnabled={value}");
            CombatRoutineTelemetry.EmitToggleLog("autoInterrupt", value);
        }
    }

    public bool IsDungeonSaveBurstEnabled
    {
        get => _configuration.CombatRoutine.DungeonSaveBurst;
        set
        {
            if (IsDungeonSaveBurstEnabled == value)
                return;
            _configuration.CombatRoutine.DungeonSaveBurst = value;
            _configuration.Save(_pluginInterface);
            CoreLogger.Info($"ACR state: dungeonSaveBurst={value}");
            CombatRoutineTelemetry.EmitToggleLog("dungeonSaveBurst", value);
        }
    }

    public bool IsAutoPelotonEnabled
    {
        get => _configuration.CombatRoutine.AutoPeloton;
        set
        {
            if (IsAutoPelotonEnabled == value)
                return;
            _configuration.CombatRoutine.AutoPeloton = value;
            _configuration.Save(_pluginInterface);
            CoreLogger.Info($"ACR state: autoPeloton={value}");
            CombatRoutineTelemetry.EmitToggleLog("autoPeloton", value);
        }
    }

    public bool IsProactiveAttackEnabled
    {
        get => _configuration.CombatRoutine.ProactiveAttackEnabled;
        set
        {
            if (IsProactiveAttackEnabled == value)
                return;
            _configuration.CombatRoutine.ProactiveAttackEnabled = value;
            _configuration.Save(_pluginInterface);
            CoreLogger.Info($"ACR state: proactiveAttackEnabled={value}");
            CombatRoutineTelemetry.EmitToggleLog("proactiveAttack", value);
        }
    }

    public CombatDutyMode DutyMode
    {
        get => _configuration.CombatRoutine.EffectiveDutyMode;
        set
        {
            var normalized = Enum.IsDefined(value) ? value : CombatDutyMode.Auto;
            if (DutyMode == normalized)
                return;
            _configuration.CombatRoutine.DutyMode = normalized;
            _configuration.Save(_pluginInterface);
            CoreLogger.Info($"ACR state: dutyMode={normalized}");
        }
    }

    public bool TryReadHostToggleState(HostCombatToggle toggle, out HostToggleState state)
    {
        var nowMs = _execution.LastFrame.Header.SampledAtMs;
        switch (toggle)
        {
            case HostCombatToggle.Burst:
            {
                var setting = IsBurstEnabled;
                var restrictions = HostToggleRestriction.None;
                if (_timelineCoordinator?.HoldsBurst == true)
                    restrictions |= HostToggleRestriction.Timeline;
                if (_burstSuppressedUntilMs != long.MinValue && nowMs < _burstSuppressedUntilMs)
                    restrictions |= HostToggleRestriction.CommandSuppression;
                state = new(setting, setting && restrictions == HostToggleRestriction.None, restrictions);
                return true;
            }
            case HostCombatToggle.Aoe:
            {
                var setting = IsAoeEnabled;
                var restrictions = _timelineCoordinator?.HoldsAoe == true
                    ? HostToggleRestriction.Timeline
                    : HostToggleRestriction.None;
                state = new(setting, setting && restrictions == HostToggleRestriction.None, restrictions);
                return true;
            }
            case HostCombatToggle.AutoInterrupt:
            {
                var setting = IsAutoInterruptEnabled;
                var restrictions = _timelineCoordinator?.HoldsInterrupt == true
                    ? HostToggleRestriction.Timeline
                    : HostToggleRestriction.None;
                state = new(setting, setting && restrictions == HostToggleRestriction.None, restrictions);
                return true;
            }
            case HostCombatToggle.AutoMitigation:
            {
                var setting = IsAutoMitigationEnabled;
                state = new(setting, setting, HostToggleRestriction.None);
                return true;
            }
            case HostCombatToggle.AutoPotion:
            {
                var setting = IsAutoPotionEnabled;
                TryReadHostToggleState(HostCombatToggle.Burst, out var burstState);
                var restrictions = burstState.Effective
                    ? HostToggleRestriction.None
                    : HostToggleRestriction.DependencyDisabled;
                state = new(setting, setting && restrictions == HostToggleRestriction.None, restrictions);
                return true;
            }
            case HostCombatToggle.DungeonSaveBurst:
            {
                var setting = IsDungeonSaveBurstEnabled;
                state = new(setting, setting, HostToggleRestriction.None);
                return true;
            }
            case HostCombatToggle.AutoPeloton:
            {
                var setting = IsAutoPelotonEnabled;
                state = new(setting, setting, HostToggleRestriction.None);
                return true;
            }
            default:
                state = default;
                return false;
        }
    }

    public HostSettingWriteResult SetHostToggleFromPanel(HostCombatToggle toggle, bool enabled, string? rotationKey = null)
    {
        var settings = _configuration.CombatRoutine;
        string logName;
        switch (toggle)
        {
            case HostCombatToggle.Burst:
                // 面板写入只改玩家偏好，绝不清除时间轴暂缓或命令限时爆发抑制。
                if (settings.BurstEnabled == enabled)
                    return new(HostSettingWriteOutcome.Accepted);
                settings.BurstEnabled = enabled;
                logName = "burst";
                break;
            case HostCombatToggle.Aoe:
                if (settings.AoeEnabled == enabled)
                    return new(HostSettingWriteOutcome.Accepted);
                settings.AoeEnabled = enabled;
                logName = "aoe";
                break;
            case HostCombatToggle.AutoInterrupt:
                if (settings.AutoInterrupt == enabled)
                    return new(HostSettingWriteOutcome.Accepted);
                settings.AutoInterrupt = enabled;
                logName = "autoInterrupt";
                break;
            case HostCombatToggle.AutoMitigation:
                if (settings.AutoMitigation == enabled)
                    return new(HostSettingWriteOutcome.Accepted);
                settings.AutoMitigation = enabled;
                logName = "autoMitigation";
                break;
            case HostCombatToggle.AutoPotion:
                if (settings.AutoPotion == enabled)
                    return new(HostSettingWriteOutcome.Accepted);
                settings.AutoPotion = enabled;
                logName = "autoPotion";
                break;
            case HostCombatToggle.DungeonSaveBurst:
                if (settings.DungeonSaveBurst == enabled)
                    return new(HostSettingWriteOutcome.Accepted);
                settings.DungeonSaveBurst = enabled;
                logName = "dungeonSaveBurst";
                break;
            case HostCombatToggle.AutoPeloton:
                if (settings.AutoPeloton == enabled)
                    return new(HostSettingWriteOutcome.Accepted);
                settings.AutoPeloton = enabled;
                logName = "autoPeloton";
                break;
            default:
                return new(HostSettingWriteOutcome.Unsupported);
        }

        _configuration.Save(_pluginInterface);
        CoreLogger.Info($"ACR state: {logName}={enabled} source=acr-panel rotation={rotationKey ?? string.Empty}");
        CombatRoutineTelemetry.EmitToggleLog(logName, enabled, "acr-panel", rotationKey);
        return new(HostSettingWriteOutcome.Accepted);
    }

    public HostDutyModeState ReadHostDutyModeState()
    {
        var mode = DutyMode;
        var effectiveHighEnd = mode switch
        {
            CombatDutyMode.HighEnd => true,
            CombatDutyMode.Casual => false,
            _ => _api.Duty is not null
                ? _api.Duty.IsHighEndDuty()
                : _execution.LastFrame.Encounter.IsHighEndDuty == true
        };
        return new(mode, effectiveHighEnd);
    }

    public HostSettingWriteResult SetDutyModeFromPanel(CombatDutyMode mode, string? rotationKey = null)
    {
        if (!Enum.IsDefined(mode))
            return new(HostSettingWriteOutcome.InvalidValue);
        if (DutyMode == mode)
            return new(HostSettingWriteOutcome.Accepted);
        _configuration.CombatRoutine.DutyMode = mode;
        _configuration.Save(_pluginInterface);
        CoreLogger.Info($"ACR state: dutyMode={mode} source=acr-panel rotation={rotationKey ?? string.Empty}");
        CombatRoutineTelemetry.EmitDutyModeLog(mode, "acr-panel", rotationKey);
        return new(HostSettingWriteOutcome.Accepted);
    }

    public PartyPosition PartyPosition
        => ResolveEffectivePartyPosition(CurrentObservedJobId(), _lastObservedJobRole);

    public PartyPosition? PartyPositionOverride
    {
        get => _partyPositionOverride;
        set
        {
            var normalized = value is { } pos && Enum.IsDefined(pos) && pos != PartyPosition.None
                ? pos
                : (PartyPosition?)null;
            if (_partyPositionOverride == normalized)
                return;

            var prevEffective = PartyPosition;
            _partyPositionOverride = normalized;
            _partyPositionOverrideScope = normalized.HasValue ? _lastObservedPartyPositionScope : null;
            var nextEffective = PartyPosition;
            var overrideText = normalized?.ToShortCode() ?? "none";
            var effectiveText = nextEffective != PartyPosition.None ? nextEffective.ToShortCode() : "none";
            CoreLogger.Info($"ACR state: partyPositionOverride={overrideText} effective={effectiveText}");
            if (CombatLog.IsActive)
            {
                CombatLog.Info(
                    CombatLogCategory.Acr,
                    "acr.state.party_position",
                    nameof(CombatRoutineService),
                    null,
                    CombatLog.Field("oldVal", prevEffective.ToShortCode()),
                    CombatLog.Field("newVal", nextEffective.ToShortCode()),
                    CombatLog.Field("isOverride", normalized.HasValue),
                    CombatLog.Field("source", "override"));
            }
        }
    }

    public PartyPosition GetPreferredPartyPosition(JobId job)
        => _configuration.CombatRoutine.TryGetPreferredPartyPosition(job, out var custom)
            ? custom
            : PartyPositionDefaults.For(job);

    public bool HasCustomPreferredPartyPosition(JobId job)
        => _configuration.CombatRoutine.TryGetPreferredPartyPosition(job, out _);

    public void SetPreferredPartyPosition(JobId job, PartyPosition? position)
    {
        var map = _configuration.CombatRoutine.JobPartyPositions ??= new();
        var prevEffective = PartyPosition;
        var changed = false;
        var normalized = position is { } pos && Enum.IsDefined(pos) && pos != PartyPosition.None
            ? pos
            : (PartyPosition?)null;

        if (!normalized.HasValue)
        {
            changed = map.Remove(job);
        }
        else if (!map.TryGetValue(job, out var existing) || existing != normalized.Value)
        {
            map[job] = normalized.Value;
            changed = true;
        }

        if (!changed)
            return;

        _configuration.Save(_pluginInterface);
        var nextPref = GetPreferredPartyPosition(job);
        CoreLogger.Info($"ACR state: preferredPartyPosition job={job} value={nextPref.ToShortCode()} custom={normalized.HasValue}");

        if (CombatLog.IsActive && CurrentObservedJobId() == job && !_partyPositionOverride.HasValue)
        {
            CombatLog.Info(
                CombatLogCategory.Acr,
                "acr.state.party_position",
                nameof(CombatRoutineService),
                null,
                CombatLog.Field("oldVal", prevEffective.ToShortCode()),
                CombatLog.Field("newVal", PartyPosition.ToShortCode()),
                CombatLog.Field("isOverride", false),
                CombatLog.Field("source", "preference"));
        }
    }

    private JobId? CurrentObservedJobId()
        => _lastObservedJobId ?? _execution.LastFrame.Player.JobId ?? _api.Client.CurrentJob;

    private PartyPosition ResolveEffectivePartyPosition(JobId? jobId, JobRole? role)
    {
        if (_partyPositionOverride is { } overridden && overridden != PartyPosition.None)
            return overridden;

        if (jobId is { } job)
            return _configuration.CombatRoutine.TryGetPreferredPartyPosition(job, out var custom)
                ? custom
                : PartyPositionDefaults.For(job, role);

        return PartyPositionDefaults.For(null, role);
    }

    private void SetEnabled(bool value)
    {
        if (_enabled == value)
            return;
        _enabled = value;
        if (value)
        {
            if (!_stopped)
                _execution.Restart(_rotation?.Rotation);
        }
        else
        {
            _casts?.ResetCastTracking();
            _burstSuppressedUntilMs = long.MinValue;
            _hotbarPresses.Reset();
            ResetQueuedGcdTracking();
            _externalNoCastingUntilMs = long.MinValue;
            _externalCombatSuppressed = false;
            _movementStartLatch.Reset();
            _collaboration.ClearCommitments();
            ClearDesiredPositional();
            ClearActivityState();
            FaceAwayController.Stop();
            _execution.Stop(_rotation?.Rotation, _execution.LastFrame);
        }
        _configuration.CombatRoutine.IsEnabled = value;
        _configuration.Save(_pluginInterface);
        // 只在这次真的翻转时记一条：这三个开关是"整个循环到底跑不跑"的第一现场，
        // 日志里没有它的话，看到满屏静止的读数根本不知道是没启用还是被卡住了。
        CoreLogger.Info($"ACR state: enabled={value} rotation={_rotation?.Key ?? "<none>"}");
        CombatRoutineTelemetry.EmitToggleLog("enabled", value);
    }

    public bool IsPaused
    {
        get => _paused;
        set
        {
            var changed = _paused != value;
            _paused = value;
            if (changed && value)
            {
                _hotbarPresses.Reset();
                ResetQueuedGcdTracking();
                ClearDesiredPositional();
            }
            // 使用帧时间而非 IClock，确保与 PlanStateMachine.Resume 处于同一时基；且每次调用均刷新以便暂停恢复对齐。
            _execution.SetPaused(
                value
                    || _noCastingStatusId.HasValue
                    || IsExternalNoCastingActive(_execution.LastFrame.Header.SampledAtMs)
                    || _externalCombatSuppressed,
                _execution.LastFrame.Header.SampledAtMs);
            if (changed)
            {
                CoreLogger.Info($"ACR state: paused={value}");
                CombatRoutineTelemetry.EmitToggleLog("paused", value);
            }
        }
    }

    public bool IsStopped
    {
        get => _stopped;
        set
        {
            if (_stopped == value)
                return;

            _stopped = value;
            if (value)
            {
                _casts?.ResetCastTracking();
                _burstSuppressedUntilMs = long.MinValue;
                _hotbarPresses.Reset();
                ResetQueuedGcdTracking();
                _externalNoCastingUntilMs = long.MinValue;
                _externalCombatSuppressed = false;
                _movementStartLatch.Reset();
                _collaboration.ClearCommitments();
                ClearDesiredPositional();
                ClearActivityState();
                FaceAwayController.Stop();
                _execution.Stop(_rotation?.Rotation, _execution.LastFrame);
            }
            else if (_enabled)
                _execution.Restart(_rotation?.Rotation);
            CoreLogger.Info($"ACR state: stopped={value}");
            CombatRoutineTelemetry.EmitToggleLog("stopped", value);
        }
    }

    public uint? NoCastingStatusId => _noCastingStatusId;

    public bool IsExternalCombatSuppressed => _externalCombatSuppressed;

    public void SetExternalCombatSuppressed(bool suppressed)
    {
        if (_externalCombatSuppressed == suppressed)
            return;

        _externalCombatSuppressed = suppressed;
        _execution.SetPaused(
            _paused
                || _noCastingStatusId.HasValue
                || IsExternalNoCastingActive(_execution.LastFrame.Header.SampledAtMs)
                || _externalCombatSuppressed,
            _execution.LastFrame.Header.SampledAtMs);
    }

    AEAssist4.Movement.ExternalFacingRequest AEAssist4.Movement.IExternalFacingSource.LatestExternalFacingRequest
        => FaceAwayController.LatestExternalFacingRequest;

    public bool IsPvpArea => _execution.LastFrame.Encounter.IsPvp == true;

    // 切到「停止」三态；与界面点停止走同一组属性，已停止时不重复触发。
    private void StopForPvp()
    {
        if (!IsEnabled && IsStopped && !IsPaused)
            return;
        IsPaused = false;
        IsStopped = true;
        IsEnabled = false;
    }

    public CombatRoutineOverviewState OverviewState => new(
        IsEnabled,
        IsPaused,
        IsStopped,
        _noCastingStatusId,
        _execution.LastFault,
        _execution.LastSubmitFailure);

    internal bool IsServerActionEffectAvailable =>
        (_inputs.EventCapture?.IsActionEffectHookActive ?? false)
        || _inputs.Source.GetType().FullName == "AEAssist4.Simulation.SimulatedCombatWorld";

    internal bool IsAutorotationActive => IsEnabled && !IsPaused && !IsStopped && _rotation is not null;

    internal byte DesiredPositional => _ipc?.DesiredPositional ?? MeleePositionalAdvisor.None;

    public CombatActivitySnapshot ReadActivitySnapshot() => _activity.ReadSnapshot(_inputs.Source.MonotonicTimeMs);

    public void TriggerActivityPreview()
    {
        var nowMs = _inputs.Source.MonotonicTimeMs;
        switch (_previewActivityIndex % 3)
        {
            case 0:
                _activity.Record(
                    CombatActivitySource.Host,
                    CombatActivityTone.Warning,
                    CombatActivityKind.HostMechanicSuppressActions,
                    detail: null,
                    nowMs,
                    holdMs: CombatActivityFeed.DefaultHoldMs,
                    countdownUntilMs: nowMs + 2_400);
                break;
            case 1:
                _activity.Record(
                    CombatActivitySource.Host,
                    CombatActivityTone.Info,
                    CombatActivityKind.HostTimelineHoldBurst,
                    detail: null,
                    nowMs,
                    holdMs: CombatActivityFeed.DefaultHoldMs);
                break;
            default:
                _activity.Record(
                    CombatActivitySource.Acr,
                    CombatActivityTone.Accent,
                    CombatActivityKind.AcrMitigation,
                    detail: null,
                    nowMs,
                    holdMs: CombatActivityFeed.DefaultHoldMs);
                break;
        }
        _previewActivityIndex++;
    }

    private void OnActionCommitted(CommittedActionNotice notice)
    {
        var detail = notice.ActualActionId != 0
            ? _api.Data?.GetActionName(notice.ActualActionId)
            : null;
        if (string.IsNullOrWhiteSpace(detail))
            detail = null;
        _activity.Record(notice.Source, notice.Tone, notice.Kind, detail, notice.NowMs, countdownUntilMs: notice.CountdownUntilMs);
    }

    private string? ResolveNoCastingStatusName(uint statusId)
    {
        if (statusId == 0)
            return null;
        if (_cachedNoCastingNameStatusId == statusId)
            return _cachedNoCastingStatusName;
        _cachedNoCastingNameStatusId = statusId;
        var name = _api.Data?.GetStatusName(statusId);
        _cachedNoCastingStatusName = string.IsNullOrWhiteSpace(name) ? null : name;
        return _cachedNoCastingStatusName;
    }

    private void ClearActivityState()
    {
        _activity?.Clear();
        _lastWarnedKnockbackAtMs = null;
        _lastWarnedRaidwideAtMs = null;
        _lastWarnedTankBusterAtMs = null;
        _lastTimelineHoldsBurst = false;
        _lastTimelineHoldsAoe = false;
        _lastTimelineHoldsInterrupt = false;
    }

    private void ObserveWarningEdge(
        long? impactAtMs,
        ref long? lastWarnedAtMs,
        CombatActivityKind kind,
        CombatActivityTone tone,
        long nowMs)
    {
        if (impactAtMs is not { } targetMs || targetMs <= nowMs)
        {
            lastWarnedAtMs = null;
            return;
        }
        if (lastWarnedAtMs is { } previous && Math.Abs(targetMs - previous) <= 1_500L)
            return;
        lastWarnedAtMs = targetMs;
        _activity.Record(CombatActivitySource.Host, tone, kind, detail: null, nowMs, countdownUntilMs: targetMs);
    }

    internal MeleePositionalHint? PositionalHint { get; private set; }
    internal MeleePositionalGuides? PositionalGuides { get; private set; }
    /// <summary>本帧近战身位评估的最新轻量只读快照（零堆分配），供机制空间规划直接复用。</summary>
    public MeleePositionalSnapshot LatestMeleePositional { get; private set; }

    private void ClearDesiredPositional()
    {
        PositionalHint = null;
        PositionalGuides = null;
        LatestMeleePositional = MeleePositionalSnapshot.Empty;
        _collaboration?.Positionals?.Clear();
        _ipc?.PublishDesiredPositional(MeleePositionalAdvisor.None);
    }

    private byte ResolveDesiredPositionalWithPlan(in CombatFrame frame, uint resolvedGcdActionId, byte? acrForecastPositional)
    {
        if (resolvedGcdActionId == 0u
            && _collaboration.PositionalPlan is { } planChannel
            && frame.CurrentTarget.ObjectId is > 0UL and var targetId)
        {
            var plan = planChannel.Current;
            if (plan.HasSteps
                && (plan.TargetObjectId == 0UL || plan.TargetObjectId == targetId)
                && plan.Primary.HasPositional)
            {
                return MeleePositionalAdvisor.Evaluate(in frame, resolvedGcdActionId: 0u, acrForecastPositional: plan.Primary.RequiredSide);
            }
        }

        return MeleePositionalAdvisor.Evaluate(in frame, resolvedGcdActionId, acrForecastPositional);
    }

    private void PublishMeleePositionalSnapshot(in CombatFrame frame, byte desiredPositional, uint resolvedGcdActionId)
    {
        var targetId = frame.CurrentTarget.ObjectId ?? 0UL;
        var hasTrueNorth = frame.Player.ObjectId != 0UL
            && FrameQuery.Status(in frame, frame.Player.ObjectId, JobActionPositional.TrueNorthStatusId) is not null;
        var isValid = desiredPositional is MeleePositionalAdvisor.Rear or MeleePositionalAdvisor.Flank
            && targetId != 0UL;
        var snapshot = new MeleePositionalSnapshot(
            desiredPositional,
            targetId,
            resolvedGcdActionId,
            hasTrueNorth,
            isValid,
            frame.Header.SampledAtMs);
        LatestMeleePositional = snapshot;
        _collaboration.Positionals?.Publish(in snapshot);
    }

    public CombatRoutineSnapshot Snapshot => new(SnapshotSchemaVersion, IsEnabled, IsPaused, IsStopped, _execution.Epoch, _rotation?.Key, _execution.LastWindow, _execution.Attempts.ToArray(), _execution.PlanState, _execution.LastResult, _execution.Diagnostics.ToArray(), _frames.Diagnostics, _execution.ActivePlanSnapshot, _execution.LastFrame, _execution.LastHostState, _execution.Verdicts, _targetSelectionDiagnostics)
    {
        NoCastingStatusId = _noCastingStatusId,
        DesiredPositional = _ipc?.DesiredPositional ?? MeleePositionalAdvisor.None
    };

    private bool CanCaptureManualActions => _configuration.CombatRoutine.QueueManualActions
        && IsEnabled && !IsPaused && !IsStopped && _rotation is not null;

    internal void ProcessFrame(CombatRoutineHotkeys hotkeys, TimelineInterpreter timeline, IBindingDispatcher dispatcher)
    {
        if (_updating)
            return;

        // 复用框架派发的 Update 作用域；直接调用时自成一次 Update（独立配额与序号）。
        using var updateLease = FrameworkUpdateScope.Enter();
        var updateScope = updateLease.Scope!;
        // 入口先使战斗运动发布槽无效，只有本帧完整走完才重新标记有效。
        updateScope.InvalidateCombatMovement();
        _updating = true;
        // Read the clock inside the try block so a failed read still clears the reentry guard.
        long monotonicMs = 0;
        try
        {
            monotonicMs = _inputs.Source.MonotonicTimeMs;
            _inputs.AoeRecorder?.UpdateSetting();
            // 输入采样独立于帧发布：跳帧（未登录/采样失败）时热键仍要处理，否则按住的键无法等待释放。
            hotkeys.Process(IsEnabled, IsPaused, IsStopped, _api.Auras.IsInCombat(), monotonicMs);
            _api.ManualActions?.SetCapture(CanCaptureManualActions ? _captureManualAction : null);
            // 设置随框架更新发布；没有本地玩家时也要让界面显示本次修改和已加载的配置。
            if (_rotation is { } rotation)
            {
                rotation.Ui.PublishFrame();
                rotation.Rotation.SettingsValues = rotation.Ui.ContractSettings;
            }
            _telemetry.ObserveProcessFrame();
            // 调度器显式禁用或停止且不在战斗/倒计时内，且没有任何依赖全量实体/状态/动作的旁路启用时，
            // 跳过非玩家实体、状态与动作状态采样；进入战斗或倒计时瞬时由来源侧实时解禁。
            var fullSampling = AnyFrameConsumerRequiresFullSampling();
            var idleStopped = (!IsEnabled || IsStopped)
                && !_api.Auras.IsInCombat()
                && _execution.LastFrame.Encounter.CountdownRemainingMs is null
                && !_configuration.TargetSelector.Enabled
                && !(_configuration.CombatRoutine.ShowMeleePositionalIndicator && _configuration.CombatRoutine.MeleePositionalStyle.HasRangeRing)
                && !_inputs.Probe.IsEnabled
                && !_configuration.DebugRpc.Enabled
                && !fullSampling;
            _nativeSource?.SetIdleSampling(idleStopped);
            _nativeSource?.SetTrustActiveSampling(fullSampling);
            _frameConsumersNotified = false;
            var framePublished = _frames.TryPublish((timeline, dispatcher), _runFrameHandler);
            if (!framePublished)
            {
                _realCurrentTargetId = null;
                _inputs.AoeRecorder?.Idle();
                _collaboration.DamageForecast?.Idle();
                _damageMarkers?.Reset();
                NotifyFrameConsumersUnavailable(monotonicMs);
                FaceAwayController.ClearRequest();
                _collaboration.MovementArbiter?.SetChannelFreeze(monotonicMs, active: false);
                _collaboration.MovementArbiter?.SetPendingQueuedCastFreeze(monotonicMs, active: false);
                _api.Movement?.SetCastMovementLock(false);
                _collaboration.Outlook?.Clear();
                _collaboration.WorldHints?.Reset();
                _hotbarPresses.Reset();
                ResetQueuedGcdTracking();
                ClearDesiredPositional();
                _execution.ResetManualActions();
                _inputs?.TargetOutlineController.Clear();
            }
            _telemetry.EmitPublishDiagnostics(monotonicMs);
            _telemetry.EmitGaugeDiagnostics(monotonicMs);
            _telemetry.EmitHeartbeat(monotonicMs);
            if (framePublished)
            {
                // 只有本次战斗决策完整成功后才发布给 P10/P11；失败或跳帧时本帧发布槽不可见。
                var micro = _collaboration.MicroMovement?.LatestMicroRequest ?? AEAssist4.Movement.MicroMovementRequest.None;
                var range = LatestRangeFeedback;
                updateScope.PublishCombatMovement(
                    in micro,
                    new AEAssist4.Movement.CombatPositioningRangeFeedback(
                        range.TargetObjectId,
                        range.IsOutOfRange,
                        range.IsLineOfSightBlocked,
                        range.AtMs),
                    monotonicMs);
            }
        }
        catch (Exception exception)
        {
            updateScope.InvalidateCombatMovement();
            // 某个消费者抛错会让后面的消费者收不到本帧，统一作废，避免继续沿用上一帧的移动请求。
            if (!_frameConsumersNotified)
                NotifyFrameConsumersUnavailable(monotonicMs);

            FaceAwayController.ClearRequest();
            _api.Movement?.SetCastMovementLock(false);
            _collaboration.Outlook?.Clear();
            _hotbarPresses.Reset();
            ResetQueuedGcdTracking();
            ClearDesiredPositional();
            _execution.ResetManualActions();
            _inputs?.TargetOutlineController.Clear();
            _telemetry.EmitPipelineFault(exception, monotonicMs);
        }
        finally
        {
            _nativeSource?.SetIdleSampling(false);
            _nativeSource?.SetTrustActiveSampling(false);
            _updating = false;
        }
    }

    private void NotifyFrameConsumersUnavailable(long monotonicMs)
    {
        foreach (var preConsumer in _collaboration.PreTargetConsumers)
        {
            try
            {
                preConsumer.OnFrameUnavailable();
            }
            catch (Exception ex)
            {
                CoreLogger.Warning($"Pre-target combat frame consumer '{preConsumer.GetType().Name}' failed in OnFrameUnavailable at {monotonicMs}ms: {ex.Message}");
            }
        }

        foreach (var consumer in _collaboration.FrameConsumers)
        {
            try
            {
                consumer.OnFrameUnavailable();
            }
            catch (Exception ex)
            {
                CoreLogger.Warning($"Combat frame consumer '{consumer.GetType().Name}' failed in OnFrameUnavailable at {monotonicMs}ms: {ex.Message}");
            }
        }
    }

    private bool AnyFrameConsumerRequiresFullSampling()
    {
        foreach (var preConsumer in _collaboration.PreTargetConsumers)
        {
            if (preConsumer.RequiresFullFrameSampling)
                return true;
        }

        foreach (var consumer in _collaboration.FrameConsumers)
        {
            if (consumer.RequiresFullFrameSampling)
                return true;
        }

        return false;
    }

    private void RunFrameFromPublisher(in CombatFrame frame, (TimelineInterpreter Timeline, IBindingDispatcher Dispatcher) state)
        => RunFrame(in frame, state.Timeline, state.Dispatcher);

    private void RunFrame(in CombatFrame publishedFrame, TimelineInterpreter timeline, IBindingDispatcher dispatcher)
    {
        var frame = EvaluateFramePreconditions(
            in publishedFrame,
            timeline,
            out var isDead,
            out var betweenAreas,
            out var occupied,
            out var playerUntargetable,
            out var executionEnabled);

        ResolveWorldHintsAndNoCasting(
            in frame,
            executionEnabled,
            out var externalNoCasting,
            out var noCastingRules,
            out var activeCastId,
            out var preNoCasting,
            out var externalCombatSuppressed,
            out var worldHintsActivePre,
            out var effectiveRaidwideLeadMs,
            out var worldHintsOptions,
            out var preWorldHintsOutput,
            out var preEvaluatedNonMechanicsHints,
            out var preActionsSuppressed);

        RunTargetSelectionAndTimeline(
            ref frame,
            timeline,
            dispatcher,
            isDead,
            betweenAreas,
            occupied,
            playerUntargetable,
            executionEnabled,
            externalNoCasting,
            noCastingRules,
            activeCastId,
            in preNoCasting,
            externalCombatSuppressed,
            worldHintsActivePre,
            effectiveRaidwideLeadMs,
            in worldHintsOptions,
            in preWorldHintsOutput,
            preEvaluatedNonMechanicsHints,
            preActionsSuppressed,
            out var worldHintsOutput,
            out var effectivePaused,
            out var actionsSuppressed,
            out var raiseInvulnHold,
            out var raiseInvulnRemainingMs,
            out var state);

        DispatchSchedulerAndPublishTelemetry(
            ref frame,
            timeline,
            isDead,
            betweenAreas,
            occupied,
            playerUntargetable,
            executionEnabled,
            effectivePaused,
            externalNoCasting,
            actionsSuppressed,
            raiseInvulnHold,
            raiseInvulnRemainingMs,
            in worldHintsOutput,
            ref state);
    }

    private CombatFrame EvaluateFramePreconditions(
        in CombatFrame publishedFrame,
        TimelineInterpreter timeline,
        out bool isDead,
        out bool betweenAreas,
        out bool occupied,
        out bool playerUntargetable,
        out bool executionEnabled)
    {
        // 禁用 PVP：PVP 地图中自动停止战斗循环；PVP 中手动点「运行」会在下一帧被再次停止，离开 PVP 后保持停止。
        if (publishedFrame.Encounter.IsPvp == true && _configuration.DisableInPvp)
            StopForPvp();

        isDead = _api.Client.IsDead;
        betweenAreas = _api.Auras.IsBetweenAreas();
        var currentBurstScope = (publishedFrame.Header.RuntimeSessionId, publishedFrame.Header.TerritoryId, publishedFrame.Player.JobId);
        var inCombatNow = publishedFrame.Encounter.InCombat == true;
        var scopeChanged = _burstScope is { } prevBurstScope && prevBurstScope != currentBurstScope;
        var leftCombat = _burstObservedInCombat && !inCombatNow;
        if (scopeChanged || leftCombat || isDead || betweenAreas)
        {
            _burstSuppressedUntilMs = long.MinValue;
            _movementStartLatch.Reset();
            _casts.ClearForceCancelHold();
            _collaboration.ClearCommitments();
            _execution.SetStopFlushState(false);
            for (var i = 0; i < _encounterCombatHooks.Length; i++)
                _encounterCombatHooks[i].Reset();
            if (scopeChanged || leftCombat)
                _externalCombatSuppressed = false;
            if (scopeChanged || betweenAreas)
                _partyCooldownTracker.Reset();
        }
        _burstScope = currentBurstScope;
        _burstObservedInCombat = inCombatNow;

        if (_partyPositionOverride.HasValue)
        {
            if (_partyPositionOverrideScope is { } prevPosScope && prevPosScope != currentBurstScope)
            {
                _partyPositionOverride = null;
                _partyPositionOverrideScope = null;
                CoreLogger.Info($"ACR state: partyPositionOverride cleared on scope change (territory={publishedFrame.Header.TerritoryId}, job={publishedFrame.Player.JobId})");
            }
            else if (_partyPositionOverrideScope is null)
            {
                _partyPositionOverrideScope = currentBurstScope;
            }
        }
        _lastObservedPartyPositionScope = currentBurstScope;
        _lastObservedJobId = publishedFrame.Player.JobId;
        _lastObservedJobRole = publishedFrame.Player.Role;

        var frameEvents = publishedFrame.Events.Events.Span;
        for (var i = 0; i < frameEvents.Length; i++)
            _partyCooldownTracker.ObserveEvent(in frameEvents[i], publishedFrame.Player.ObjectId, publishedFrame.Party.Span, publishedFrame.Header.SampledAtMs);

        var extendedCount = _nativeSource is not null
            ? _nativeSource.DrainExtendedEvents(_extendedEventScratch)
            : (_inputs.EventCapture?.DrainExtendedEvents(_extendedEventScratch) ?? 0);
        if (extendedCount > 0)
        {
            var extNowSec = publishedFrame.Header.SampledAtMs / 1000f;
            for (var i = 0; i < extendedCount; i++)
            {
                ref readonly var extEv = ref _extendedEventScratch[i];
                if (extEv.Kind == ExtendedCombatEventKind.DirectorUpdate
                    && _partyCooldownTracker.ObserveDirectorUpdate(extEv.Param1, extEv.Param2))
                {
                    // 团灭 DirectorUpdate 已同步重置小队冷却追踪器。
                }

                if (CombatLog.IsActive)
                    CombatRoutineTelemetry.LogExtendedNativeEvent(in publishedFrame, in extEv);

                foreach (var preConsumer in _collaboration.PreTargetConsumers)
                {
                    if (preConsumer is EncounterPerceptionPipeline pipeline)
                    {
                        if (pipeline.DispatchExtendedNativeEvent(in extEv, extNowSec, out var signalsWipe) && signalsWipe)
                            _partyCooldownTracker.Reset();
                    }
                }
            }
        }

        var liveWaymarks = _nativeSource is not null ? _nativeSource.ReadLiveFieldWaymarks() : publishedFrame.FieldWaymarks;
        var liveTargetSigns = _nativeSource is not null ? _nativeSource.ReadLiveTargetSigns() : publishedFrame.TargetSigns;
        var (nextPartyBuffInMs, anyPartyInterruptReady) = _partyCooldownTracker.UpdateParty(in publishedFrame, _api.Actions);
        nextPartyBuffInMs ??= publishedFrame.NextPartyRaidBuffInMs;

        var initialBurstDisabled = BurstDisabledAt(publishedFrame.Header.SampledAtMs);
        var aoeDisabled = AoeDisabledAt();
        var reservedDash = JobMobilityProfile.ResolveReservedDashActionId(publishedFrame.Player.JobId, _rotation?.Rotation);
        var overriddenEncounter = ApplyDutyModeOverride(publishedFrame.Encounter, _configuration.CombatRoutine.EffectiveDutyMode);
        var effectivePartyPosition = ResolveEffectivePartyPosition(publishedFrame.Player.JobId, publishedFrame.Player.Role);
        var overriddenPlayer = publishedFrame.Player.PartyPosition == effectivePartyPosition
            ? publishedFrame.Player
            : publishedFrame.Player with { PartyPosition = effectivePartyPosition };
        var frame = publishedFrame.BurstDisabled == initialBurstDisabled
            && publishedFrame.AoeDisabled == aoeDisabled
            && publishedFrame.ReservedDashActionId == reservedDash
            && overriddenEncounter == publishedFrame.Encounter
            && overriddenPlayer == publishedFrame.Player
            && liveWaymarks.ActiveMask == publishedFrame.FieldWaymarks.ActiveMask
            && liveTargetSigns.ActiveMask == publishedFrame.TargetSigns.ActiveMask
            && nextPartyBuffInMs == publishedFrame.NextPartyRaidBuffInMs
            && anyPartyInterruptReady == publishedFrame.AnyPartyInterruptReady
            ? publishedFrame
            : publishedFrame with
            {
                BurstDisabled = initialBurstDisabled,
                AoeDisabled = aoeDisabled,
                ReservedDashActionId = reservedDash,
                Encounter = overriddenEncounter,
                Player = overriddenPlayer,
                FieldWaymarks = liveWaymarks,
                TargetSigns = liveTargetSigns,
                NextPartyRaidBuffInMs = nextPartyBuffInMs,
                AnyPartyInterruptReady = anyPartyInterruptReady
            };
        _telemetry.ObserveCombatLogStartAndScope(in frame);
        _telemetry.EmitFrameEventsAndLoss(in frame);
        _telemetry.ObserveCountdownLog(in frame);
        _inputs.AoeRecorder?.Observe(frame);
        _collaboration.DamageForecast?.Observe(frame);
        _targetAdmissionLog.ObserveEnemyList(frame.EnemyList);
        if (!frame.EnemyList.IsAvailable)
            _targetSelectionDiagnostics = _targetSelectionDiagnostics.WithEnemyListUnavailableFrame();
        if (isDead && !betweenAreas && _configuration.TargetSelector is { Enabled: true, DisableOnDeath: true } targeting)
        {
            targeting.Enabled = false;
            _configuration.Save(_pluginInterface);
        }

        // 骑乘/过场等占用或切图首帧自身不可选中时禁止提交动作。
        occupied = _api.Auras.IsPlayerOccupied();
        playerUntargetable = FrameQuery.TryFindEntity(frame, frame.Player.ObjectId, out var selfEntity)
            && selfEntity.IsTargetable != true;
        executionEnabled = IsEnabled && !isDead && !betweenAreas && !occupied && !playerUntargetable;
        _damageMarkers?.Observe(frame, executionEnabled && !IsStopped && _inputs.OnlineData?.HasDamageVfx == true
            && (_configuration.CombatRoutine.AutoMitigation || _dutyActions.IsMitigationEnabled(frame)
                || _configuration.CombatRoutine.PauseOnRaiseDanger));

        // 显式暂停/死亡/过图/未启用时先于预推进生效：暂停帧不推进阶段、不采集 HP 样本，恢复不重放。
        timeline.SetPaused(IsPaused || IsStopped || !executionEnabled);
        _timelineSnapshot?.BeginFrame();

        // 先于 Trust 帧消费者同步当帧只读时间轴与阶段状态，消除 1 帧阶段感知错位。
        if (_rotation is { } activeForPhase && _timelineCoordinator is { } phaseCoordinator
            && !betweenAreas && frame.Encounter.IsPvp != true)
        {
            phaseCoordinator.SyncPhaseStateBeforeFrameConsumers(in frame, activeForPhase, timeline);
        }

        // 将时间轴停手预测前移至帧消费者与 CompositeWorldHintsProvider.Evaluate 之前合入。
        if (executionEnabled && !IsStopped
            && !frame.WorldHints.NextDowntimeInMs.HasValue
            && _combatTimeline?.DowntimeForecast is { IsValid: true } preDowntimeForecast
            && frame.Encounter.CombatElapsedMs is { } preCombatElapsedMs)
        {
            var preDtInMs = Math.Max(0L, preDowntimeForecast.DowntimeAtMs - preCombatElapsedMs);
            if (!(preDtInMs == 0L && EncounterTimingProjector.ShouldSuppressZeroDowntimeWorldHint(in frame, _combatTimeline.Current, _combatTimeline.PhaseState)))
            {
                frame = frame with
                {
                    WorldHints = MergeDowntimeForecastIntoWorldHints(frame.WorldHints, preDtInMs)
                };
            }
        }

        return frame;
    }

    private void ResolveWorldHintsAndNoCasting(
        in CombatFrame frame,
        bool executionEnabled,
        out bool externalNoCasting,
        out NoCastingStatusTable? noCastingRules,
        out uint activeCastId,
        out NoCastingStatusEvaluation preNoCasting,
        out bool externalCombatSuppressed,
        out bool worldHintsActivePre,
        out long effectiveRaidwideLeadMs,
        out WorldHintsReadOptions worldHintsOptions,
        out WorldHintsFrameOutput preWorldHintsOutput,
        out bool preEvaluatedNonMechanicsHints,
        out bool preActionsSuppressed)
    {
        // 1. 选敌前置消费者（机制感知等）：严格早于 ApplyTargetSelection 执行。
        foreach (var preConsumer in _collaboration.PreTargetConsumers)
            preConsumer.OnPreTargetFrame(in frame, IsPaused, IsStopped);

        if (frame.Encounter.IsPvp == true || IsStopped)
            _externalNoCastingUntilMs = long.MinValue;
        externalNoCasting = executionEnabled && !IsStopped && frame.Encounter.IsPvp != true && IsExternalNoCastingActive(frame.Header.SampledAtMs);
        noCastingRules = NoCastingStatusRulesOverride?.Invoke() ?? _inputs.OnlineData?.NoCastingStatusRules;
        activeCastId = frame.Player.IsCasting == true ? (frame.Player.CastActionId ?? 0u) : 0u;
        preNoCasting = executionEnabled && !IsStopped
            ? EvaluateNoCastingStatus(in frame, noCastingRules, activeCastId)
            : default;
        externalCombatSuppressed = executionEnabled && !IsStopped && frame.Encounter.IsPvp != true && _externalCombatSuppressed;

        worldHintsActivePre = executionEnabled && !IsPaused && !IsStopped && _collaboration.WorldHints?.IsActiveFor(in frame) == true;
        effectiveRaidwideLeadMs = _configuration.CombatRoutine.PauseOnRaiseDanger
            && RaiseInvulnGuard.HasTranscendent(in frame)
            ? Math.Max(IncomingDamageMitigation.LeadMs, RaiseInvulnGuard.MaxUpcomingAoeWindowMs)
            : IncomingDamageMitigation.LeadMs;
        worldHintsOptions = worldHintsActivePre
            ? new WorldHintsReadOptions(
                RaidwideLeadMs: effectiveRaidwideLeadMs,
                TankBusterLeadMs: IncomingDamageMitigation.TankBusterLeadMs,
                KnockbackLeadMs: AEAssist4.Actions.FrameworkActionDecision.DefaultKnockbackLeadMs,
                SkipDashSafetyActionIds: null)
            : default;
        preWorldHintsOutput = default;
        preEvaluatedNonMechanicsHints = false;
        if (worldHintsActivePre)
        {
            preWorldHintsOutput = _collaboration.WorldHints!.Evaluate(in frame, in worldHintsOptions);
            preEvaluatedNonMechanicsHints = _collaboration.WorldHints is not CompositeWorldHintsProvider { IsMechanicsSolverActive: true };
        }
        else if (_collaboration.WorldHints is not null && _collaboration.WorldHints is not CompositeWorldHintsProvider)
        {
            _collaboration.WorldHints.Reset();
            preEvaluatedNonMechanicsHints = true;
        }

        preActionsSuppressed = preNoCasting.SuppressingStatusId.HasValue
            || preWorldHintsOutput.SuppressActions
            || externalNoCasting
            || externalCombatSuppressed;
    }

    private void RunTargetSelectionAndTimeline(
        ref CombatFrame frame,
        TimelineInterpreter timeline,
        IBindingDispatcher dispatcher,
        bool isDead,
        bool betweenAreas,
        bool occupied,
        bool playerUntargetable,
        bool executionEnabled,
        bool externalNoCasting,
        NoCastingStatusTable? noCastingRules,
        uint activeCastId,
        in NoCastingStatusEvaluation preNoCasting,
        bool externalCombatSuppressed,
        bool worldHintsActivePre,
        long effectiveRaidwideLeadMs,
        in WorldHintsReadOptions worldHintsOptions,
        in WorldHintsFrameOutput preWorldHintsOutput,
        bool preEvaluatedNonMechanicsHints,
        bool preActionsSuppressed,
        out WorldHintsFrameOutput worldHintsOutput,
        out bool effectivePaused,
        out bool actionsSuppressed,
        out bool raiseInvulnHold,
        out long? raiseInvulnRemainingMs,
        out ExecutionHostState state)
    {
        // 2a. 早期静态阶段策略：仅在选敌前生效，不执行任何旧职业回调/命令。
        if (executionEnabled && !IsPaused && !IsStopped && !preActionsSuppressed
            && frame.Encounter.IsPvp != true && frame.Encounter.CountdownRemainingMs is not >= 0
            && _rotation is not null && _timelineCoordinator is { } earlyCoordinator)
        {
            earlyCoordinator.ApplyEarlyPolicies(in frame, timeline);
        }

        var gcdRemMsForPonr = _api.Actions.GetRemainingGCDMs();
        var gcdDurationMs = _api.Actions.GetGCDDurationMs();
        var previousTargetId = frame.CurrentTarget.ObjectId;
        frame = frame with
        {
            ExecutionWindow = _execution.LastWindow with
            {
                GcdRemainingMs = float.IsFinite(gcdRemMsForPonr) && gcdRemMsForPonr >= 0f ? (long)gcdRemMsForPonr : null,
                GcdDurationMs = float.IsFinite(gcdDurationMs) && gcdDurationMs > 0f ? (long)gcdDurationMs : null
            }
        };

        // 2. 自动选敌：严格晚于 IPreTargetFrameConsumer 且严格早于 ICombatFrameConsumer。
        if (!isDead && !betweenAreas && !occupied && !playerUntargetable && !preActionsSuppressed && _targetSelector is { } selector)
        {
            var preMaxCastTimeMs = MinNullable(preWorldHintsOutput.MaxCastTimeMs, preNoCasting.MaxCastTimeMs);
            var preTargetHints = preNoCasting.MaxCastTimeMs.HasValue
                && (!preWorldHintsOutput.WorldHints.IsAvailable || preMaxCastTimeMs != preWorldHintsOutput.WorldHints.MaxCastTimeMs)
                ? preWorldHintsOutput.WorldHints with { IsAvailable = true, MaxCastTimeMs = preMaxCastTimeMs }
                : preWorldHintsOutput.WorldHints;
            if (!preTargetHints.NextDowntimeInMs.HasValue && frame.WorldHints.NextDowntimeInMs.HasValue)
            {
                preTargetHints = preTargetHints with
                {
                    NextDowntimeInMs = frame.WorldHints.NextDowntimeInMs,
                    NextDowntimeEndInMs = frame.WorldHints.NextDowntimeEndInMs
                };
            }
            ApplyTargetSelection(selector, ref frame, preTargetHints, preWorldHintsOutput.HoldCasts, previousTargetId);
        }
        else
        {
            _targetSelector?.OnSelectionSkipped();
            _realCurrentTargetId = null;
        }

        var preConsumerPositionalActive = executionEnabled && !IsPaused && !IsStopped && !preActionsSuppressed && _rotation is not null;
        var preConsumerDesiredPositional = preConsumerPositionalActive
            ? ResolveDesiredPositionalWithPlan(in frame, resolvedGcdActionId: 0u, _rotation!.Rotation.TryReadDesiredPositional())
            : MeleePositionalAdvisor.None;
        PublishMeleePositionalSnapshot(in frame, preConsumerDesiredPositional, resolvedGcdActionId: 0u);

        // 3. 同步帧观察回调槽。
        var schedulerNowMs = frame.Header.SampledAtMs;
        var pendingCastTotalMs = 0L;
        var pendingCastRemainingMs = 0L;
        var hasPendingQueuedHardcast = executionEnabled && !IsPaused && !IsStopped
            && _execution.TryGetPendingQueuedHardcast(schedulerNowMs, out pendingCastTotalMs, out pendingCastRemainingMs);
        var hasRecentMobilityAction = executionEnabled && !IsPaused && !IsStopped
            && _execution.HasRecentMobilitySubmission(schedulerNowMs);
        var hasRecentChannelAction = executionEnabled && !IsPaused && !IsStopped
            && _execution.HasRecentChannelSubmission(schedulerNowMs);
        foreach (var consumer in _collaboration.FrameConsumers)
        {
            if (consumer is MechanicsCoordinator mechanicsCoordinator)
            {
                mechanicsCoordinator.ObjectiveBuilder.UpdateSchedulerRuntimeHints(
                    schedulerNowMs,
                    hasPendingQueuedHardcast,
                    pendingCastTotalMs,
                    pendingCastRemainingMs,
                    hasRecentMobilityAction,
                    hasRecentChannelAction);
            }
            consumer.OnCombatFrame(in frame, IsPaused, IsStopped);
        }
        _frameConsumersNotified = true;

        if (_collaboration.Actuation is not null)
        {
            if (_collaboration.Actuation.PendingDutyActionRequest is { } pendingMechAction)
                _execution.RequestMechanicActionScheduled(in pendingMechAction);
            else if (_collaboration.Actuation.ShouldCancelPendingDutyAction)
                _execution.CancelScheduledMechanicAction(MechanicsActuationCoordinator.ScheduleSource);
        }

        if (executionEnabled && !IsPaused && !IsStopped && _collaboration.WorldHints is not null)
        {
            var compositeMechanicsActiveNow = _collaboration.WorldHints is CompositeWorldHintsProvider { IsMechanicsSolverActive: true };
            if (preEvaluatedNonMechanicsHints && !compositeMechanicsActiveNow)
            {
                worldHintsOutput = preWorldHintsOutput;
            }
            else if (_collaboration.WorldHints.IsActiveFor(in frame))
            {
                var postOptions = worldHintsActivePre
                    ? worldHintsOptions
                    : new WorldHintsReadOptions(
                        RaidwideLeadMs: effectiveRaidwideLeadMs,
                        TankBusterLeadMs: IncomingDamageMitigation.TankBusterLeadMs,
                        KnockbackLeadMs: AEAssist4.Actions.FrameworkActionDecision.DefaultKnockbackLeadMs,
                        SkipDashSafetyActionIds: null);
                worldHintsOutput = _collaboration.WorldHints.Evaluate(in frame, in postOptions);
            }
            else
            {
                _collaboration.WorldHints?.Reset();
                worldHintsOutput = default;
            }
        }
        else
        {
            if (!preEvaluatedNonMechanicsHints)
                _collaboration.WorldHints?.Reset();
            worldHintsOutput = default;
        }
        var noCasting = executionEnabled && !IsStopped && frame.CurrentTarget.ObjectId != previousTargetId
            ? EvaluateNoCastingStatus(in frame, noCastingRules, activeCastId)
            : preNoCasting;
        _noCastingStatusId = noCasting.SuppressingStatusId;
        var effectiveMaxCastTimeMs = MinNullable(worldHintsOutput.MaxCastTimeMs, noCasting.MaxCastTimeMs);
        var effectiveWorldHints = noCasting.MaxCastTimeMs.HasValue
            && (!worldHintsOutput.WorldHints.IsAvailable || effectiveMaxCastTimeMs != worldHintsOutput.WorldHints.MaxCastTimeMs)
            ? worldHintsOutput.WorldHints with { IsAvailable = true, MaxCastTimeMs = effectiveMaxCastTimeMs }
            : worldHintsOutput.WorldHints;
        if (executionEnabled && !IsStopped
            && effectiveWorldHints.ImminentSpecialMode == WorldSpecialMode.None
            && HasHoldMovementStatus(in frame, noCastingRules))
        {
            effectiveWorldHints = effectiveWorldHints with
            {
                IsAvailable = true,
                ImminentSpecialMode = WorldSpecialMode.NoMovement,
                IsDashSafe = false,
                IsFixedDashSafe = false,
                IsBackdashSafe = false
            };
        }
        if (executionEnabled && !IsStopped
            && !effectiveWorldHints.NextDowntimeInMs.HasValue
            && _combatTimeline?.DowntimeForecast is { IsValid: true } downtimeForecast
            && frame.Encounter.CombatElapsedMs is { } combatElapsedMs)
        {
            var dtInMs = Math.Max(0L, downtimeForecast.DowntimeAtMs - combatElapsedMs);
            if (!(dtInMs == 0L && EncounterTimingProjector.ShouldSuppressZeroDowntimeWorldHint(in frame, _combatTimeline.Current, _combatTimeline.PhaseState)))
                effectiveWorldHints = MergeDowntimeForecastIntoWorldHints(effectiveWorldHints, dtInMs);
        }
        var timingProjection = EncounterTimingProjector.Project(
            in frame,
            _combatTimeline?.Current,
            _combatTimeline?.PhaseState ?? default,
            _combatTimeline?.DowntimeForecast ?? default,
            in effectiveWorldHints);
        if (frame.WorldHints != effectiveWorldHints || frame.TimingProjection != timingProjection)
            frame = frame with { WorldHints = effectiveWorldHints, TimingProjection = timingProjection };
        var castingForbidden = _noCastingStatusId.HasValue || externalNoCasting;
        var transformationBlocked = executionEnabled && !IsStopped
            && CastSubmissionGate.IsActionBlockedByTransformationStatus(in frame);
        raiseInvulnRemainingMs = null;
        raiseInvulnHold = executionEnabled && !IsStopped
            && _configuration.CombatRoutine.PauseOnRaiseDanger
            && EvaluateRaiseInvulnHold(in frame, in worldHintsOutput, out raiseInvulnRemainingMs);
        actionsSuppressed = castingForbidden || worldHintsOutput.SuppressActions || externalCombatSuppressed || transformationBlocked || raiseInvulnHold;

        var enemySpikesSuppressAa = false;
        if (executionEnabled && !IsPaused && !IsStopped)
        {
            var curTargetId = frame.CurrentTarget.ObjectId ?? 0UL;
            if (curTargetId != 0UL)
            {
                enemySpikesSuppressAa = ShouldSuppressAutoAttackForEnemySpikes(in frame, curTargetId, EnemySpikesStatusPredicate);
                if (!enemySpikesSuppressAa)
                {
                    foreach (var preConsumer in _collaboration.PreTargetConsumers)
                    {
                        if (preConsumer is EncounterPerceptionPipeline spikePipeline)
                        {
                            var spikeTargets = spikePipeline.EnemySpikesTargetIds;
                            for (var s = 0; s < spikeTargets.Length; s++)
                            {
                                if (spikeTargets[s] == curTargetId)
                                {
                                    enemySpikesSuppressAa = true;
                                    break;
                                }
                            }
                            if (enemySpikesSuppressAa)
                                break;
                        }
                    }
                }
            }

            if (_api.CancelOwnStatus is not null)
            {
                foreach (var preConsumer in _collaboration.PreTargetConsumers)
                {
                    if (preConsumer is EncounterPerceptionPipeline cancelPipeline)
                    {
                        var toCancel = cancelPipeline.StatusesToCancel;
                        for (var c = 0; c < toCancel.Length; c++)
                            TryCancelOwnStatusIfNeeded(toCancel[c], _api.CancelOwnStatus);
                    }
                }
            }
        }

        if (_configuration.CombatRoutine.AutoAutos && executionEnabled && !IsPaused && !IsStopped
            && (actionsSuppressed || enemySpikesSuppressAa || frame.Encounter.CountdownRemainingMs is >= 0))
            _api.Actions.SuppressAutoAttack(frame.Player.ObjectId);
        effectivePaused = IsPaused || actionsSuppressed;
        _execution.SetPaused(effectivePaused, frame.Header.SampledAtMs);

        var sprintHardPonrCancel = executionEnabled && !IsPaused && !IsStopped && !actionsSuppressed
            && _execution.RequiresHardPonrCastCancel(in frame, gcdRemMsForPonr);
        if (_collaboration.Actuation is not null
            && (IsPaused || _rotation is null)
            && !IsStopped
            && _collaboration.Actuation.PendingDutyActionRequest is { } pausedMechReq)
        {
            var specialBlocks = effectiveWorldHints.ImminentSpecialMode == WorldSpecialMode.Pyretic;
            if (TryExecutePausedMechanicActionDirect(in pausedMechReq, actionsSuppressed, specialBlocks))
                _collaboration.Actuation.ConfirmDutyActionSubmitted(pausedMechReq.ActionId, frame.Header.SampledAtMs);
        }
        var effectiveForceCancelCast = worldHintsOutput.ForceCancelCast || sprintHardPonrCancel;
        CastCancelReason? suppressionCancelReason = worldHintsOutput.SuppressActions || effectiveForceCancelCast
            ? CastCancelReason.MechanicForceCancelCast
            : castingForbidden ? CastCancelReason.ManualOrOther : null;
        var (isAnyCasting, castSettleHold) = _casts.Observe(
            _rotation,
            in frame,
            isDead,
            betweenAreas,
            effectiveForceCancelCast,
            suppressionCancelReason,
            executionEnabled,
            actionsSuppressed,
            worldHintsOutput.FacingGate);
        var forceCancelHold = effectiveForceCancelCast
            || _casts.IsForceCancelHoldActive(frame.Header.SampledAtMs);
        var movementHoldCasts = EvaluateMovementHoldCasts(
            frame.Header.SampledAtMs,
            executionEnabled && !IsPaused && !IsStopped && !actionsSuppressed,
            in frame,
            isAnyCasting);
        _execution.SetCastSettleHold(castSettleHold || forceCancelHold, worldHintsOutput.HoldCasts || movementHoldCasts || forceCancelHold);
        SyncStopFlushState(frame.Header.SampledAtMs, executionEnabled && !IsPaused && !IsStopped, frame.Player.IsMoving == true);
        if (!executionEnabled || effectivePaused || IsStopped)
            _collaboration.Outlook?.Clear();

        var gcdRemainingMs = gcdRemMsForPonr;
        var startDelayMs = gcdRemainingMs > 0f && gcdRemainingMs <= CombatScheduler.ActionQueueWindowMs
            ? (long)MathF.Ceiling(gcdRemainingMs)
            : 0L;
        state = new ExecutionHostState(
            frame.Header.SampledAtMs,
            frame.Player.ObjectId,
            gcdRemainingMs,
            gcdDurationMs,
            _api.Actions.AnimationLock,
            isAnyCasting,
            SafetyMarginMs: ReadWeaveSafetyMarginMs(),
            GcdCycle: _gcdCycles.Advance(frame.Header.SampledAtMs, gcdRemainingMs, gcdDurationMs),
            MaxWeaves: _configuration.CombatRoutine.AllowTripleWeave ? 3 : 2,
            AllowTripleWeave: _configuration.CombatRoutine.AllowTripleWeave)
        {
            ActionsSuppressed = actionsSuppressed,
            PendingCastEffect = frame.Encounter.InCombat == false ? _casts.PendingCastEffectAtCombatEnd(frame.Header.SampledAtMs) : null,
            HoldCasts = worldHintsOutput.HoldCasts || castSettleHold || movementHoldCasts || forceCancelHold,
            RaidwideAtMs = worldHintsOutput.RaidwideAtMs,
            TankBusterAtMs = worldHintsOutput.TankBusterAtMs,
            MaxCastTimeMs = forceCancelHold
                ? (effectiveMaxCastTimeMs is { } clampedMaxCast ? Math.Min(clampedMaxCast, 0L) : 0L)
                : effectiveMaxCastTimeMs,
            IsTerrainOnlyCastLimit = worldHintsOutput.IsTerrainOnlyCastLimit && worldHintsOutput.IsExclusive
                && !noCasting.MaxCastTimeMs.HasValue && !actionsSuppressed && !forceCancelHold
                && !worldHintsOutput.SuppressTargetFacingActions && !effectiveWorldHints.ForbiddenDirectionsActive
                && effectiveWorldHints.ImminentSpecialMode == WorldSpecialMode.None,
            MaxStationaryMs = effectiveWorldHints.MaxStationaryMs,
            ExternalMaxCastTimeMs = forceCancelHold || effectiveForceCancelCast
                ? 0L
                : noCasting.MaxCastTimeMs,
            StartDelayMs = startDelayMs,
            ForceCancelCast = effectiveForceCancelCast,
            SuppressActions = worldHintsOutput.SuppressActions,
            ExternalNoCasting = externalNoCasting || externalCombatSuppressed,
            RaiseInvulnHold = raiseInvulnHold,
            KnockbackAtMs = worldHintsOutput.KnockbackAtMs,
            ManualActionsEnabled = CanCaptureManualActions,
            CleansePartyMask = worldHintsOutput.ShouldCleanseMask,
            TankBusterPlayersMask = worldHintsOutput.TankBusterPlayersMask,
            SuppressTargetFacingActions = worldHintsOutput.SuppressTargetFacingActions,
            ForbiddenDirectionsNextInMs = worldHintsOutput.ForbiddenDirectionsNextInMs,
            FacingGate = worldHintsOutput.FacingGate
        };
        _lastMotionConstraintSnapshot = state.MaxStationaryMs is { } knownStationary
            ? MotionConstraintBudget.FromStationary(
                knownStationary,
                state.StartDelayMs,
                state.ExternalMaxCastTimeMs,
                state.HoldCasts || state.ForceCancelCast,
                hardBlocked: state.ForceCancelCast)
            : MotionConstraintBudget.FromLegacy(
                state.MaxCastTimeMs,
                state.HoldCasts || state.ForceCancelCast,
                hardBlocked: state.ForceCancelCast);
        if (executionEnabled && !IsStopped)
        {
            frame = frame with
            {
                DamageDashMaxRangeYalms = _configuration.CombatRoutine.EffectiveDamageDashMaxRangeYalms(frame.Player.Role)
            };
        }
        ApplyDamageExclusionsToFrame(ref frame);
        var gateBits = (IsEnabled ? 1 : 0) | (isDead ? 2 : 0) | (betweenAreas ? 4 : 0) | (occupied ? 8 : 0) | (actionsSuppressed ? 16 : 0) | (playerUntargetable ? 32 : 0) | (raiseInvulnHold ? 64 : 0);
        if (_executionGate.ShouldLog(gateBits, frame.Header.SampledAtMs, 5_000, out var gateSuppressed))
        {
            CoreLogger.Info($"ACR state: executionGate={executionEnabled} enabled={IsEnabled} dead={isDead} betweenAreas={betweenAreas} occupied={occupied} untargetable={playerUntargetable} suppressed={actionsSuppressed} raiseInvulnHold={raiseInvulnHold} paused={IsPaused} stopped={IsStopped}");
            if (CombatLog.IsActive)
            {
                CombatLog.Info(
                    CombatLogCategory.Sched,
                    "sched.exec.gate",
                    nameof(CombatRoutineService),
                    null,
                    CombatLog.Field("executionEnabled", executionEnabled),
                    CombatLog.Field("enabled", IsEnabled),
                    CombatLog.Field("dead", isDead),
                    CombatLog.Field("betweenAreas", betweenAreas),
                    CombatLog.Field("occupied", occupied),
                    CombatLog.Field("playerUntargetable", playerUntargetable),
                    CombatLog.Field("actionsSuppressed", actionsSuppressed),
                    CombatLog.Field("raiseInvulnHold", raiseInvulnHold),
                    CombatLog.Field("paused", IsPaused),
                    CombatLog.Field("stopped", IsStopped),
                    CombatLog.Field("suppressed", gateSuppressed));
            }
        }
        timeline.SetPaused(effectivePaused || IsStopped || !executionEnabled);
        _lastTimelineInterpreter = timeline;
        if (_rotation is { } active && _timelineCoordinator is { } coordinator)
        {
            var timelineFrame = frame with { ExecutionHistory = _execution.TimelineHistory };
            _activeTimelineFrame = timelineFrame;
            _inTimelineDispatch = true;
            try
            {
                coordinator.Tick(in timelineFrame, active, timeline, dispatcher);
            }
            finally
            {
                _inTimelineDispatch = false;
                _activeTimelineFrame = null;
            }
            if (timeline.PhaseTransitionedThisTick)
                _execution.CancelPriorityRequestsBySource(InvocationKind.Timeline, frame.Header.SampledAtMs, frame.Header.SampledAtMs);
        }
        _telemetry.UpdateCombatLogTimelineAndPhase(in frame);
        _telemetry.ObserveEncounterTelemetry(in frame);
    }

    private void DispatchSchedulerAndPublishTelemetry(
        ref CombatFrame frame,
        TimelineInterpreter timeline,
        bool isDead,
        bool betweenAreas,
        bool occupied,
        bool playerUntargetable,
        bool executionEnabled,
        bool effectivePaused,
        bool externalNoCasting,
        bool actionsSuppressed,
        bool raiseInvulnHold,
        long? raiseInvulnRemainingMs,
        in WorldHintsFrameOutput worldHintsOutput,
        ref ExecutionHostState state)
    {
        if (executionEnabled && !IsPaused && !IsStopped && state.KnockbackAtMs is null
            && ComputeTimelineKnockbackAtMs(in frame) is { } timelineKnockbackAtMs)
        {
            state = state with { KnockbackAtMs = timelineKnockbackAtMs };
        }

        for (var i = 0; i < _encounterCombatHooks.Length; i++)
        {
            var hook = _encounterCombatHooks[i];
            if (hook.TerritoryId == frame.Header.TerritoryId
                && hook.TryEvaluateKnockbackOverride(in frame, out var overrideKnockbackAtMs)
                && state.KnockbackAtMs.HasValue)
            {
                state = state with { KnockbackAtMs = overrideKnockbackAtMs };
                break;
            }
        }

        var activityNowMs = frame.Header.SampledAtMs;
        var activeNoCasting = executionEnabled && !IsStopped && _noCastingStatusId.HasValue;
        _activity.SetContinuous(
            0,
            activeNoCasting,
            CombatActivitySource.Host,
            CombatActivityTone.Warning,
            CombatActivityKind.HostNoCastingHold,
            activeNoCasting ? ResolveNoCastingStatusName(_noCastingStatusId!.Value) : null,
            activityNowMs);
        _activity.SetContinuous(
            1,
            executionEnabled && !IsStopped && worldHintsOutput.SuppressActions,
            CombatActivitySource.Host,
            CombatActivityTone.Warning,
            CombatActivityKind.HostMechanicSuppressActions,
            detail: null,
            activityNowMs);
        _activity.SetContinuous(
            2,
            externalNoCasting,
            CombatActivitySource.Host,
            CombatActivityTone.Warning,
            CombatActivityKind.HostExternalNoCasting,
            detail: null,
            activityNowMs,
            countdownUntilMs: externalNoCasting ? _externalNoCastingUntilMs : null);
        _activity.SetContinuous(
            3,
            executionEnabled && !IsStopped && worldHintsOutput.HoldCasts && !actionsSuppressed,
            CombatActivitySource.Host,
            CombatActivityTone.Warning,
            CombatActivityKind.HostMechanicHoldCasts,
            detail: null,
            activityNowMs);
        _activity.SetContinuous(
            4,
            executionEnabled && !IsStopped && worldHintsOutput.SuppressTargetFacingActions && !actionsSuppressed,
            CombatActivitySource.Host,
            CombatActivityTone.Info,
            CombatActivityKind.HostMechanicSuppressFacing,
            detail: null,
            activityNowMs);
        var dashUnsafe = executionEnabled && !IsStopped && worldHintsOutput.WorldHints.IsAvailable
            && (worldHintsOutput.WorldHints.IsDashSafe == false
                || worldHintsOutput.WorldHints.IsFixedDashSafe == false
                || worldHintsOutput.WorldHints.IsBackdashSafe == false);
        _activity.SetContinuous(
            5,
            dashUnsafe,
            CombatActivitySource.Host,
            CombatActivityTone.Warning,
            CombatActivityKind.HostMechanicDashUnsafe,
            detail: null,
            activityNowMs);
        _activity.SetContinuous(
            6,
            executionEnabled && !IsStopped && raiseInvulnHold,
            CombatActivitySource.Host,
            CombatActivityTone.Warning,
            CombatActivityKind.HostRaiseInvulnHold,
            detail: null,
            activityNowMs,
            countdownUntilMs: raiseInvulnHold && raiseInvulnRemainingMs is > 0 and var invulnRemMs
                ? activityNowMs + invulnRemMs
                : null);

        if (executionEnabled && !IsPaused && !IsStopped)
        {
            ObserveWarningEdge(state.KnockbackAtMs, ref _lastWarnedKnockbackAtMs, CombatActivityKind.HostMechanicKnockbackWarn, CombatActivityTone.Warning, activityNowMs);
            ObserveWarningEdge(state.RaidwideAtMs, ref _lastWarnedRaidwideAtMs, CombatActivityKind.HostMechanicRaidwideWarn, CombatActivityTone.Info, activityNowMs);
            ObserveWarningEdge(state.TankBusterAtMs, ref _lastWarnedTankBusterAtMs, CombatActivityKind.HostMechanicTankBusterWarn, CombatActivityTone.Warning, activityNowMs);
        }
        else
        {
            _lastWarnedKnockbackAtMs = null;
            _lastWarnedRaidwideAtMs = null;
            _lastWarnedTankBusterAtMs = null;
        }

        if (_timelineCoordinator is { } activeCoord)
        {
            if (timeline.PhaseTransitionedThisTick)
                _activity.Record(CombatActivitySource.Host, CombatActivityTone.Info, CombatActivityKind.HostTimelinePhase, activeCoord.CurrentPhaseState.PhaseId, activityNowMs);
            var holdsBurstNow = activeCoord.HoldsBurst;
            if (holdsBurstNow && !_lastTimelineHoldsBurst)
                _activity.Record(CombatActivitySource.Host, CombatActivityTone.Info, CombatActivityKind.HostTimelineHoldBurst, detail: null, activityNowMs);
            _lastTimelineHoldsBurst = holdsBurstNow;
            var holdsAoeNow = activeCoord.HoldsAoe;
            if (holdsAoeNow && !_lastTimelineHoldsAoe)
                _activity.Record(CombatActivitySource.Host, CombatActivityTone.Info, CombatActivityKind.HostTimelineHoldAoe, detail: null, activityNowMs);
            _lastTimelineHoldsAoe = holdsAoeNow;
            var holdsInterruptNow = activeCoord.HoldsInterrupt;
            if (holdsInterruptNow && !_lastTimelineHoldsInterrupt)
                _activity.Record(CombatActivitySource.Host, CombatActivityTone.Info, CombatActivityKind.HostTimelineHoldInterrupt, detail: null, activityNowMs);
            _lastTimelineHoldsInterrupt = holdsInterruptNow;
        }

        var finalBurstDisabled = BurstDisabledAt(frame.Header.SampledAtMs);
        var finalAoeDisabled = AoeDisabledAt();
        if (finalBurstDisabled != frame.BurstDisabled || finalAoeDisabled != frame.AoeDisabled)
            frame = frame with { BurstDisabled = finalBurstDisabled, AoeDisabled = finalAoeDisabled };
        var holdInterrupt = _timelineCoordinator?.HoldsInterrupt == true;
        var burstHeldByTimelineOnly = BurstHeldByTimelineOnlyAt(frame.Header.SampledAtMs);
        if (holdInterrupt || burstHeldByTimelineOnly)
            state = state with { HoldInterrupt = holdInterrupt, BurstHeldByTimeline = burstHeldByTimelineOnly };
        var faceAwayAllowed = IsEnabled && _rotation is not null && !isDead && !betweenAreas && !occupied && !playerUntargetable && !IsStopped;
        if (!faceAwayAllowed)
            FaceAwayController.Stop();
        if (FaceAwayController.IsActiveAt(in frame, faceAwayAllowed))
            state = state with { SuppressTargetFacingActions = true, ExternalSuppressTargetFacingActions = true };
        _execution.ExecuteFrame(in frame, state, this, _rotation?.Rotation, executionEnabled, effectivePaused);
        var postExecNowMs = frame.Header.SampledAtMs;
        if (_collaboration.MovementArbiter is not null && _collaboration.MovementArbiter.IsManualTakeoverActive)
            _collaboration.Outlook?.Clear();
        var freezeForChannel = executionEnabled && !IsStopped
            && (SprintJobGuardrails.HasActiveMovementCancellingChannel(in frame)
                || _execution.HasRecentChannelSubmission(postExecNowMs));
        var freezeForPendingCast = executionEnabled && !IsPaused && !IsStopped
            && _execution.TryGetPendingQueuedHardcast(postExecNowMs, out _, out _);
        _collaboration.MovementArbiter?.SetChannelFreeze(postExecNowMs, freezeForChannel);
        _collaboration.MovementArbiter?.SetPendingQueuedCastFreeze(postExecNowMs, freezeForPendingCast);
        FaceAwayController.Tick(in frame, faceAwayAllowed);
        if (!executionEnabled || effectivePaused || IsStopped)
            ResetQueuedGcdTracking();
        else
            ObserveQueuedGcdQueueState(in frame, state, deliver: true);
        FinalizePendingQueuedGcd(_execution.LastResult);
        var positionalActive = executionEnabled && !effectivePaused && !IsStopped && _rotation is not null;
        var baseDesiredPositional = positionalActive
            ? ResolveDesiredPositionalWithPlan(in frame, _execution.LastGcdActionId, _rotation!.Rotation.TryReadDesiredPositional())
            : MeleePositionalAdvisor.None;
        var posFeedback = frame.WorldHints.MeleePositional;
        var desiredPositional = positionalActive
            && posFeedback.IsAvailable
            && (posFeedback.TargetObjectId == 0UL || posFeedback.TargetObjectId == (frame.CurrentTarget.ObjectId ?? 0UL))
            ? (posFeedback.IsWallOrGeometricallyOmni
                ? MeleePositionalAdvisor.None
                : (JobActionPositional.IsPositionalSide(posFeedback.EffectiveDesiredSide)
                    ? posFeedback.EffectiveDesiredSide
                    : baseDesiredPositional))
            : baseDesiredPositional;
        PublishMeleePositionalSnapshot(in frame, desiredPositional, positionalActive ? _execution.LastGcdActionId : 0u);
        _ipc?.PublishDesiredPositional(desiredPositional);
        if (_configuration.CombatRoutine.ShowMeleePositionalIndicator && !isDead && !betweenAreas && !occupied && !playerUntargetable)
        {
            var style = _configuration.CombatRoutine.MeleePositionalStyle;
            PositionalHint = MeleePositionalHint.Capture(in frame, desiredPositional, _execution.LastWindow, _inputs.WorldProjection);
            PositionalGuides = MeleePositionalGuides.Capture(in frame, style, _inputs.WorldProjection, PositionalHint);
        }
        else
        {
            PositionalHint = null;
            PositionalGuides = null;
        }
        _inputs.TargetOutlineController?.Refresh(frame, executionEnabled && !actionsSuppressed, IsPaused, IsStopped);
        if (_configuration.CombatRoutine.SimulateHotbarPress && executionEnabled && !effectivePaused && !IsStopped)
            _hotbarPresses.Advance(_api.Actions, frame, state);
        else
            _hotbarPresses.Reset();

        // 探针放在最后，传入经调度器补齐窗口与历史的 _execution.LastFrame。
        _inputs.Probe.ObserveFrame(_execution.LastFrame, ProbeRotationSettings);
        _telemetry.ObserveCombatLogEnd(in frame);
    }

    private TimelinePhaseState ReadTimelinePhaseState() => ReadTimelineMitigationContext().PhaseState;

    internal static EncounterSnapshot ApplyDutyModeOverride(EncounterSnapshot encounter, CombatDutyMode dutyMode) =>
        dutyMode switch
        {
            CombatDutyMode.HighEnd => encounter with
            {
                DutyMode = CombatDutyMode.HighEnd,
                IsHighEndDuty = true,
                IsDungeon = false,
                InBossBattle = encounter.InCombat == true ? true : encounter.InBossBattle
            },
            CombatDutyMode.Casual => encounter with
            {
                DutyMode = CombatDutyMode.Casual,
                IsHighEndDuty = false
            },
            _ => encounter.DutyMode == CombatDutyMode.Auto
                ? encounter
                : encounter with { DutyMode = CombatDutyMode.Auto }
        };

    private float ReadWeaveSafetyMarginMs()
    {
        var read = _rotationUi?.Current?.ReadPreference(HostPreferenceKey.WeaveSafetyMarginMs, SettingValueKind.FiniteDouble);
        return read is { Kind: HostPreferenceReadKind.Found } found && double.IsFinite(found.Value.Number)
            ? (float)Math.Clamp(found.Value.Number, 0d, 500d)
            : 100f;
    }

    internal static NoCastingStatusEvaluation EvaluateNoCastingStatus(in CombatFrame frame, NoCastingStatusTable? rules, uint pendingActionId = 0u)
    {
        if (rules is null || rules.Count == 0)
            return default;

        var actionDelayMs = pendingActionId != 0u
            && ActionApplicationDelayCatalog.TryGetApplicationDelaySec(pendingActionId, out var delaySec)
            && delaySec > 0f
            ? (long)MathF.Round(delaySec * 1000f)
            : 0L;
        long? minMaxCastTimeMs = null;
        foreach (ref readonly var status in frame.Statuses.Span)
        {
            if (status.TargetObjectId != frame.Player.ObjectId || !rules.TryGetRule(status.StatusId, out var rule))
                continue;

            if (rule.Mode == NoCastingStopMode.FullDuration)
                return new(status.StatusId, null);

            var leadMs = (long)rule.EffectiveLeadMs + actionDelayMs;
            // RemainingMs 缺失或已落入结束前停手窗（含 0ms 结算临界帧）时立即停手。
            if (status.RemainingMs is not { } remainingMs || remainingMs <= leadMs)
            {
                // 条件规则：危险区形状已知且剩余时间可读时，只有会波及队友才停手。
                if (status.RemainingMs is not null && rule.HasHazard && IsHazardSafe(in frame, rule))
                    continue;
                return new(status.StatusId, null);
            }

            var allowedCastMs = remainingMs - leadMs;
            minMaxCastTimeMs = minMaxCastTimeMs is { } current ? Math.Min(current, allowedCastMs) : allowedCastMs;
        }

        return new(null, minMaxCastTimeMs);
    }

    internal static bool HasHoldMovementStatus(in CombatFrame frame, NoCastingStatusTable? rules)
    {
        if (rules is null)
            return false;
        var holdMovementStatusIds = rules.HoldMovementStatusIds;
        foreach (ref readonly var status in frame.Statuses.Span)
        {
            if (status.TargetObjectId != frame.Player.ObjectId)
                continue;
            if (holdMovementStatusIds.Contains(status.StatusId))
                return true;
            if (rules.TryGetRule(status.StatusId, out var rule) && rule.HoldMovement)
                return true;
        }

        return false;
    }

    private static bool IsMovementActionHeldByWorldHints(in CombatFrame frame, uint actionId)
        => frame.WorldHints.ImminentSpecialMode == WorldSpecialMode.NoMovement
            && MovementActionCatalog.TryGet(actionId, out _);

    private static bool IsHazardSafe(in CombatFrame frame, NoCastingStatusRule rule)
    {
        if (frame.Player.PositionYalms is not { } origin || frame.Player.FacingRadians is not { } facing)
            return false;

        var targetFacing = TryResolveFacingTowardsTarget(in frame, origin, out var resolved) ? resolved : (float?)null;

        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId == frame.Player.ObjectId || member.IsDead == true || member.PositionYalms is not { } pos)
                continue;
            if (HazardHits(in rule, origin, facing, targetFacing, pos, member.HitboxRadiusYalms ?? 0f))
                return false;
        }

        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity.ObjectId == frame.Player.ObjectId || entity.IsPlayerCharacter != true || entity.IsDead == true
                || entity.PositionYalms is not { } pos)
                continue;
            if (HazardHits(in rule, origin, facing, targetFacing, pos, entity.HitboxRadiusYalms ?? 0f))
                return false;
        }

        return true;
    }

    private static bool TryResolveFacingTowardsTarget(in CombatFrame frame, Vector3 origin, out float facing)
    {
        facing = 0f;
        if (frame.CurrentTarget.ObjectId is not { } targetId
            || !FrameQuery.TryFindEntity(in frame, targetId, out var target)
            || target.PositionYalms is not { } targetPos)
            return false;
        var dx = targetPos.X - origin.X;
        var dz = targetPos.Z - origin.Z;
        if (dx * dx + dz * dz <= 0.0001f)
            return false;
        facing = MathF.Atan2(dx, dz);
        return true;
    }

    private static bool HazardHits(
        in NoCastingStatusRule rule,
        Vector3 origin,
        float facing,
        float? targetFacing,
        Vector3 point,
        float pointHitboxRadius)
    {
        if (!float.IsFinite(pointHitboxRadius) || pointHitboxRadius < 0f)
            return true;
        return rule.HazardKind switch
        {
            NoCastingHazardKind.SelfCircle =>
                HazardShapeHits(new AoeCircle(origin, rule.HazardRange), point, pointHitboxRadius),
            NoCastingHazardKind.FacingCone =>
                HazardShapeHits(
                    new AoeCone(origin, facing, rule.HazardRange, rule.HazardHalfAngleDegrees * (MathF.PI / 180f)),
                    point,
                    pointHitboxRadius)
                || (targetFacing is { } tf && HazardShapeHits(
                    new AoeCone(origin, tf, rule.HazardRange, rule.HazardHalfAngleDegrees * (MathF.PI / 180f)),
                    point,
                    pointHitboxRadius)),
            _ => true
        };
    }

    private static bool HazardShapeHits<TShape>(TShape shape, Vector3 point, float pointHitboxRadius)
        where TShape : struct, IAoeShape
    {
        var distance = shape.Distance(point);
        // 坐标非法/非有限时 Distance 为 NaN：判不了按命中处理，保守停手。
        return !float.IsFinite(distance) || distance <= pointHitboxRadius;
    }

    private static long? MinNullable(long? first, long? second) => (first, second) switch
    {
        (null, null) => null,
        ({ } a, null) => a,
        (null, { } b) => b,
        ({ } a, { } b) => Math.Min(a, b)
    };


    private static WorldHints MergeDowntimeForecastIntoWorldHints(WorldHints hints, long downtimeInMs)
    {
        var plan = hints.MovementPlan;
        if (plan.IsAvailable && plan.NextUntargetableInMs < 0)
        {
            var untargInMs = (int)Math.Min(int.MaxValue, downtimeInMs);
            var tFlags = plan.TargetabilityFlags;
            if (untargInMs <= plan.HorizonMs)
                tFlags |= TargetabilityFlags.UntargetableSoon;
            Span<MovementSegment> segs = stackalloc MovementSegment[MovementPlanIntent.MaxSegments];
            var segCount = Math.Min((int)plan.SegmentCount, MovementPlanIntent.MaxSegments);
            for (var i = 0; i < segCount; i++)
            {
                var seg = plan.GetSegment(i);
                if (MechanicsSolverHintsAdapter.OverlapsUntargetableWindow(
                        seg.StartEarliestMs,
                        seg.DeadlineMs,
                        untargInMs,
                        plan.NextUntargetableDurationMs))
                {
                    seg = seg with { Flags = seg.Flags | MovementSegmentFlags.OverlapsUntargetable };
                }
                segs[i] = seg;
            }
            plan = MovementPlanIntent.Create(
                untargInMs,
                plan.NextUntargetableDurationMs,
                plan.HorizonMs,
                tFlags,
                plan.IntentFlags,
                segs[..segCount]);
        }

        return hints with
        {
            IsAvailable = true,
            NextDowntimeInMs = downtimeInMs,
            MovementPlan = plan
        };
    }

    private bool EvaluateMovementHoldCasts(long nowMs, bool active, in CombatFrame frame, bool isCasting = false)
    {
        if (!active || _collaboration.MovementArbiter is null)
        {
            _movementStartLatch.Reset();
            return false;
        }

        var arbiter = _collaboration.MovementArbiter;
        var starvation = arbiter.ShouldHoldCastsForMovement;
        // 同一持续饥饿信号只能建立一次 800ms 上限；读条期间暂缓起算，待读条结束后获得完整起步机会，
        // 且重复采样绝不刷新期限。
        var sessionKey = ComputeMovementLatchSessionKey(in frame, arbiter.SessionGeneration);
        var targetKey = ComputeMovementLatchTargetKey(frame.CurrentTarget.ObjectId ?? 0UL);
        var arrivedAndReleased = arbiter.LastDecision.WithinArrivalDeadband
            && !arbiter.LastDecision.LocalMovementActive;
        return _movementStartLatch.Evaluate(
            nowMs,
            active,
            starvation,
            arbiter.HasActiveMovementRequest,
            arbiter.ActiveMovementRequestKey,
            sessionKey,
            targetKey,
            arbiter.IsManualTakeoverActive,
            arrivedAndReleased,
            isCasting);
    }

    private static int ComputeMovementLatchSessionKey(in CombatFrame frame, int arbiterSessionGeneration)
    {
        unchecked
        {
            var hash = 17;
            hash = (hash * 31) + (int)(frame.Encounter.TerritoryId ?? 0u);
            hash = (hash * 31) + (int)(frame.Header.RuntimeSessionId ^ (frame.Header.RuntimeSessionId >> 32));
            hash = (hash * 31) + arbiterSessionGeneration;
            hash = (hash * 31) + (frame.Encounter.InCombat == true ? 1 : 0);
            return hash;
        }
    }

    private static int ComputeMovementLatchTargetKey(ulong targetId) =>
        unchecked((int)(targetId ^ (targetId >> 32)));

    /// <summary>当前 StopFlush 是否正在延后新硬读条（仅当玩家/仲裁确实在移动且存在受理承诺或有效纯预告）。</summary>
    public bool IsStopFlushDeferringCastNow => _execution.IsStopFlushDeferringCast(_execution.LastHostState);

    /// <summary>
    /// 按最后帧采样时刻读取当前纯前瞻只读“下一发读条”预告（过期/无计划/撤销/旧包时返回 false）。
    /// 预告不是受理承诺，不证明已停稳，不建立排队冻结。
    /// </summary>
    public bool TryGetOutlookCastPreview(out OutlookCastPreview preview)
    {
        preview = default;
        return _collaboration.Outlook is not null
            && _collaboration.Outlook.TryGetLatest(_execution.LastFrame.Header.SampledAtMs, out preview)
            && preview.IsValid;
    }

    /// <summary>当前是否存在已受理且记账后的排队硬读条冻结（未获选/仅预告/拒绝/超时/取消/换代后为 false）。</summary>
    public bool IsPendingQueuedCastFreezeActive => _collaboration.MovementArbiter is { } arbiter
        ? arbiter.IsPendingQueuedCastFreezeActive(_execution.LastFrame.Header.SampledAtMs)
        : _execution.IsPendingQueuedCastActive;

    /// <summary>当前是否已由受理事务建立排队硬读条待发状态（不含纯预告）。</summary>
    public bool IsPendingQueuedCastActive => _execution.IsPendingQueuedCastActive;

    private void SyncStopFlushState(long sampledAtMs, bool active, bool playerIsMoving = false)
    {
        if (!active)
        {
            _execution.SetStopFlushState(false);
            return;
        }

        var localMovementActive = _collaboration.MovementArbiter is not null && _collaboration.MovementArbiter.LastDecision.LocalMovementActive;
        var microRequestActive = _collaboration.MicroMovement is not null && _collaboration.MicroMovement.LatestMicroRequest.IsActive;
        // 玩家与本地运动仲裁均已静止时无需再做读条前刹停延后，避免 450ms 队列窗内产生不必要的 sched.cast.block。
        if (!playerIsMoving && !localMovementActive && !microRequestActive)
        {
            _execution.SetStopFlushState(false);
            return;
        }

        var awaitingArbiterStop = _collaboration.MovementArbiter is not null
            && localMovementActive
            && !_collaboration.MovementArbiter.IsStopFlushActive;

        if (_collaboration.MicroMovement is not null)
        {
            var micro = _collaboration.MicroMovement.LatestMicroRequest;
            if (micro.AllowEmergencyBreak)
            {
                _execution.SetStopFlushState(false);
                return;
            }

            if (micro.NeedStopBeforeNextCast && micro.PlannedNextCastMs > 0)
            {
                _execution.SetStopFlushState(true, micro.StopFlushMarginMs, micro.PlannedNextCastMs, awaitingArbiterStop);
                return;
            }
        }

        if (_collaboration.MoveCommitment is not null
            && _collaboration.MoveCommitment.TryGetLatest(sampledAtMs, out var commitment)
            && commitment.NeedStopBeforeNextCast
            && commitment.PlannedNextCastMs > 0)
        {
            _execution.SetStopFlushState(true, commitment.StopFlushMarginMs, commitment.PlannedNextCastMs, awaitingArbiterStop);
            return;
        }

        // v3 纯前瞻只读预告：只影响“移动中即将起读”的预停；它不是承诺、不证明停稳、不建冻结。
        // 手动接管（用户正在手操移动）与暂停/停止/无计划/过期时都不消费预告。
        var manualTakeover = _collaboration.MovementArbiter is not null
            && (_collaboration.MovementArbiter.IsManualTakeoverActive
                || _collaboration.MovementArbiter.LastLockReason is AEAssist4.Movement.MovementLockReason.ManualOverride or AEAssist4.Movement.MovementLockReason.ManualHysteresis);
        if (!manualTakeover
            && _collaboration.Outlook is not null
            && _collaboration.Outlook.TryGetLatest(sampledAtMs, out var outlookPreview)
            && outlookPreview.IsValid
            && outlookPreview.CastTimeMs > 0)
        {
            _execution.SetStopFlushState(true, outlookPreview.StopFlushMarginMs, outlookPreview.CastTimeMs, awaitingArbiterStop);
            return;
        }

        _execution.SetStopFlushState(false);
    }


    /// <summary>
    /// 判定是否应仅因敌方反伤刺（EnemySpikes）状态抑制自动攻击（不影响常规 GCD/oGCD 施法）。
    /// 委托为空时返回 false（等待合并后接入对应状态表）。
    /// </summary>
    internal static bool ShouldSuppressAutoAttackForEnemySpikes(
        in CombatFrame frame,
        ulong targetObjectId,
        Func<uint, bool>? isEnemySpikesStatus = null)
    {
        if (isEnemySpikesStatus is null || targetObjectId == 0UL)
            return false;
        var statuses = frame.Statuses.Span;
        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var st = ref statuses[i];
            if (st.TargetObjectId == targetObjectId && isEnemySpikesStatus(st.StatusId))
                return true;
        }
        return false;
    }

    /// <summary>安全尝试取消自身指定状态（用于 EnemySpikes/有害 Buff 解除就绪入口）。</summary>
    internal static bool TryCancelOwnStatusIfNeeded(uint statusId, Func<uint, bool>? cancelOwnStatus)
        => statusId != 0u && cancelOwnStatus is not null && cancelOwnStatus(statusId);

    /// <summary>通过宿主 <see cref="IMemApiStatus.CancelOwnStatus"/> 安全尝试取消自身指定状态。</summary>
    internal bool CancelOwnStatusIfNeeded(uint statusId) => TryCancelOwnStatusIfNeeded(statusId, _api.CancelOwnStatus);


    private void ApplyTargetSelection(
        ICombatFrameTargetSelector selector,
        ref CombatFrame frame,
        in WorldHints targetWorldHints,
        bool holdCasts,
        ulong? previousTargetId)
    {
        try
        {
            var provider = !frame.AoeDisabled && IsEnabled && !IsPaused && !IsStopped && _execution.PlanState != PlanState.Active
                ? _rotation?.Rotation : null;
            var targetingFrame = frame with
            {
                WorldHints = targetWorldHints,
                HoldCasts = holdCasts,
                ExecutionHistory = _execution.TimelineHistory,
                PriorityRequestHistory = _execution.PriorityRequestHistory
            };
            var switched = selector.TrySelectTarget(targetingFrame, provider, _execution.Epoch, out var objectId, out var aoe);
            var effectiveAoe = frame.AoeDisabled ? default : aoe;
            if (!switched)
            {
                _realCurrentTargetId = null;
                if (effectiveAoe != frame.AoeTargeting)
                    frame = frame with { AoeTargeting = effectiveAoe };
                return;
            }

            ulong? confirmedTarget = objectId == 0 ? null : objectId;
            if (selector.LastSelectionIsVirtualTarget)
            {
                // 虚拟攻击目标：仅覆盖本帧供循环与选敌下游消费的攻击目标，不改动游戏硬目标，也不触发程序化硬目标回写跟踪。
                _realCurrentTargetId = previousTargetId;
                frame = frame with
                {
                    AoeTargeting = effectiveAoe,
                    CurrentTarget = new CurrentTargetSnapshot(confirmedTarget),
                    Player = frame.Player with { CurrentTargetObjectId = confirmedTarget }
                };
                return;
            }

            _realCurrentTargetId = null;
            frame = frame with
            {
                AoeTargeting = effectiveAoe,
                CurrentTarget = new CurrentTargetSnapshot(confirmedTarget),
                Player = frame.Player with { CurrentTargetObjectId = confirmedTarget }
            };
            _inputs.Source.OnProgrammaticTargetSelected(objectId);
            if (objectId != 0 && objectId != previousTargetId && selector.LastSwitchTriggeredByDutyRule)
            {
                _activity.Record(
                    CombatActivitySource.Host,
                    CombatActivityTone.Info,
                    CombatActivityKind.HostTargetSwitch,
                    detail: selector.LastSwitchDutyRuleNameKey,
                    frame.Header.SampledAtMs);
            }
        }
        catch (Exception exception)
        {
            // 副本规则或目标适配器故障不应中断本帧的循环与动作结算。
            if (_targetSelectorFaultGate.ShouldLog(frame.Header.SampledAtMs, 5_000))
                CoreLogger.Warning($"Target selector failed: {exception}");
        }
    }

    private void ApplyDamageExclusionsToFrame(ref CombatFrame frame)
    {
        if (_targetSelector is not { } selector)
            return;
        var entities = frame.Entities.Span;
        if (entities.IsEmpty)
            return;

        var firstExcluded = -1;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.IsHostile == true && !entity.IsInvincible && selector.IsDamageExcluded(in frame, in entity))
            {
                firstExcluded = i;
                break;
            }
        }
        if (firstExcluded < 0)
            return;

        if (_acrEntitiesBuffer.Length < entities.Length)
            _acrEntitiesBuffer = new EntitySnapshot[Math.Max(entities.Length, 32)];
        entities.CopyTo(_acrEntitiesBuffer);
        for (var i = firstExcluded; i < entities.Length; i++)
        {
            ref var entity = ref _acrEntitiesBuffer[i];
            if (entity.IsHostile == true && !entity.IsInvincible && selector.IsDamageExcluded(in frame, in entity))
                entity = entity with { IsInvincible = true };
        }
        frame = frame with { Entities = _acrEntitiesBuffer.AsMemory(0, entities.Length) };
    }

    private bool EvaluateRaiseInvulnHold(
        in CombatFrame frame,
        in WorldHintsFrameOutput worldHintsOutput,
        out long? transcendentRemainingMs)
    {
        if (!RaiseInvulnGuard.TryGetTranscendentRemainingMs(in frame, out transcendentRemainingMs))
            return false;

        var visualAssistUnsafe = false;
        long? visualAssistNextAoeInMs = null;
        if (!worldHintsOutput.IsExclusive)
        {
            foreach (var consumer in _collaboration.FrameConsumers)
            {
                if (consumer is MechanicsCoordinator mechanicsCoordinator)
                {
                    mechanicsCoordinator.ReadRaiseDangerHints(out visualAssistUnsafe, out visualAssistNextAoeInMs);
                    break;
                }
            }
        }

        var (schedule, phaseState) = ReadTimelineMitigationContext();
        return RaiseInvulnGuard.ShouldHoldActions(
            in frame,
            in worldHintsOutput,
            out transcendentRemainingMs,
            visualAssistUnsafe,
            visualAssistNextAoeInMs,
            _inputs.OnlineData?.AoeActions,
            schedule,
            phaseState,
            _damageMarkers?.Party?.ImpactAtMs);
    }

    private (TimelineSchedule? Schedule, TimelinePhaseState PhaseState) ReadTimelineMitigationContext()
    {
        if (_combatTimeline?.Current is { } snapshotSchedule)
            return (snapshotSchedule, _combatTimeline.PhaseState);
        if (_timelineCoordinator is not null)
            return (_timelineCoordinator.CurrentSchedule, _timelineCoordinator.CurrentPhaseState);
        return default;
    }

    // 当前阶段这个机制事件是否已由职业时间轴脚本的 mit.* 命令接管（自动减伤避让，避免抢同一口的冷却）。
    private bool IsTimelineMitigationCovered(string? phaseId, string eventId)
        => _lastTimelineInterpreter?.IsMitigationCoveredEvent(phaseId, eventId) == true;

    private long? ComputeTimelineKnockbackAtMs(in CombatFrame frame)
    {
        var (schedule, phaseState) = ReadTimelineMitigationContext();
        if (schedule is null)
            return null;

        var now = frame.Header.SampledAtMs;
        var maxLeadMs = AEAssist4.Actions.FrameworkActionDecision.DefaultKnockbackLeadMs + 1_000L;
        long? earliest = null;

        var phaseId = phaseState.PhaseId;
        var hasGlobalCombatTime = frame.Encounter is { InCombat: true, CombatElapsedMs: { } };
        var combatElapsedMs = hasGlobalCombatTime ? frame.Encounter.CombatElapsedMs!.Value : 0L;

        if (phaseId is not null && schedule.PhaseGraph is { } graph)
        {
            var phases = graph.Phases;
            for (var p = 0; p < phases.Count; p++)
            {
                if (!string.Equals(phases[p].Id, phaseId, StringComparison.Ordinal))
                    continue;
                ConsiderKnockbackEvents(phases[p].Events, phaseState.PhaseElapsedMs, now, maxLeadMs, ref earliest);
                break;
            }
        }

        if (phaseId is not null || hasGlobalCombatTime)
        {
            var events = schedule.Events;
            for (var index = 0; index < events.Count; index++)
            {
                var ev = events[index];
                if (ev.Kind != TimelineEncounterEventKind.Knockback)
                    continue;

                long elapsedMs;
                if (ev.PhaseId is null)
                {
                    if (!hasGlobalCombatTime)
                        continue;
                    elapsedMs = combatElapsedMs;
                }
                else if (phaseId is not null && string.Equals(ev.PhaseId, phaseId, StringComparison.Ordinal))
                {
                    elapsedMs = phaseState.PhaseElapsedMs;
                }
                else
                {
                    continue;
                }

                var remaining = ev.ImpactAtMs - elapsedMs;
                if (remaining <= 0 || remaining > maxLeadMs)
                    continue;

                var candidate = now + remaining;
                if (earliest is null || candidate < earliest.Value)
                    earliest = candidate;
            }
        }

        return earliest;
    }

    private static void ConsiderKnockbackEvents(
        IReadOnlyList<TimelineEncounterEvent> events,
        long elapsedMs,
        long now,
        long maxLeadMs,
        ref long? earliest)
    {
        for (var index = 0; index < events.Count; index++)
        {
            var ev = events[index];
            if (ev.Kind != TimelineEncounterEventKind.Knockback)
                continue;

            var remaining = ev.ImpactAtMs - elapsedMs;
            if (remaining <= 0 || remaining > maxLeadMs)
                continue;

            var candidate = now + remaining;
            if (earliest is null || candidate < earliest.Value)
                earliest = candidate;
        }
    }

    private bool IsExternalNoCastingActive(long nowMs) => nowMs < _externalNoCastingUntilMs;

    private void TriggerExternalNoCasting(float durationSeconds)
    {
        if (!float.IsFinite(durationSeconds) || durationSeconds <= 0f || IsStopped)
            return;
        var clampedMs = (long)MathF.Ceiling(Math.Clamp(durationSeconds, 0f, MaxExternalNoCastingSeconds) * 1000f);
        var untilMs = _inputs.Source.MonotonicTimeMs + clampedMs;
        if (untilMs > _externalNoCastingUntilMs)
            _externalNoCastingUntilMs = untilMs;
    }

    private void EndExternalNoCasting() => _externalNoCastingUntilMs = long.MinValue;

    private void TriggerExternalFaceAway(float durationSeconds)
    {
        if (!float.IsFinite(durationSeconds) || durationSeconds <= 0f || IsStopped)
            return;
        var ms = (long)MathF.Ceiling(
            Math.Clamp(durationSeconds, 0f, FrameworkHostCommands.FaceAwayMaxDurationMs / 1000f) * 1000f);
        ArmFaceAway(ms);
    }

    private void EndExternalFaceAway() => FaceAwayController.Stop();

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _externalCombatSuppressed = false;
        _api?.Movement?.SetCastMovementLock(false);
        _movementStartLatch.Reset();
        _rotation = null;
        _lastTimelineInterpreter = null;
        _collaboration?.ClearCommitments();
        _execution.UnloadPublication();
        PositionalHint = null;
        PositionalGuides = null;
        FaceAwayController.Stop();
        _telemetry?.EndActiveFight(CombatEndReason.Shutdown);
        if (_dutyState is not null)
            _dutyState.DutyWiped -= OnDutyWiped;
        _ipc?.Dispose();
        _timelineCoordinator?.Dispose();
    }

    private IReadOnlyDictionary<string, SettingValue>? ProbeRotationSettings => _rotation?.Rotation.SettingsValues;

    void ICombatRoutineHost.SetCurrentRotation(LoadedRotation? rotation)
    {
        if (ReferenceEquals(_rotation, rotation))
            return;
        FaceAwayController.Stop();

        if (CombatLog.IsActive)
        {
            CombatLog.Info(
                CombatLogCategory.Combat,
                "combat.rotation",
                nameof(CombatRoutineService),
                null,
                CombatLog.Field("key", rotation?.Key),
                CombatLog.Field("name", rotation?.DisplayName));
        }
        _telemetry?.EndActiveFight(CombatEndReason.RotationUnloaded);
        _lastTimelineInterpreter = null;

        // rotation 切换是 publication 边界：先去掉旧包状态，才能允许其 session 关闭和 ALC 回收。
        _execution.UnloadPublication();
        _collaboration?.ClearCommitments();
        _execution.SetStopFlushState(false);
        _casts?.ResetCastTracking();
        _inputs?.TargetOutlineController.Clear();
        _hotbarPresses.Reset();
        ResetQueuedGcdTracking();
        ClearDesiredPositional();
        ClearActivityState();
        _execution.MarkEntered(false);
        _rotation = rotation;
        if (rotation?.Rotation is PackageRotationProxy proxy)
        {
            proxy.AttachActions(_api?.Actions, _observeLineOfSightBlocked, _execution.RangeChecks);
            proxy.AttachMobilityLeaseSink(_collaboration?.MobilityLease as IMobilityLeaseSink);
            proxy.AttachForecastSource(this);
        }
        // 换 rotation 就是换会话：服务侧的门控一起清掉，否则"每个 key 只报一次"这类会跨会话串。
        ResetGates();
        // 没有这条日志就分不清"没选中 ACR"与"选中了但一个动作都不出"——后者是调度器直接返回。
        CoreLogger.Info(rotation is null
            ? "ACR rotation: none selected"
            : $"ACR rotation: selected key={rotation.Key} session={rotation.SessionKey} jobs=[{string.Join(",", rotation.SupportedJobs)}]");
        var catalog = rotation?.Rotation is PackageRotationProxy package
            ? package.Metadata.ActionCatalog.Entries
            : rotation?.Rotation.ActionCatalog.Entries ?? [];
        _frames.ConfigureActions(catalog.Select(ActionSamplerEntry.FromCatalogEntry).ToArray());
        // 换 rotation 就是换时间轴数据源：候选、生效项、用户的临时选择全部作废，下一帧重新解析。
        _timelineCoordinator?.ResetSession();
        if (rotation != null)
        {
            _execution.InstallPublication(rotation.Rotation);
            // RotationManager 在选定后立即调用 Enter；之后的停止/重启切换由调度器负责。
            _execution.MarkEntered(true);
        }
    }

}
