using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;

namespace AEAssist4.CombatRoutine;

// BossModReborn 单帧提示快照：保留既有标量字段并同步提供零分配 WorldHints 供宿主与包侧消费。
internal readonly record struct BossModFrameHints(
    long? RaidwideAtMs,
    bool HoldCasts,
    long? TankBusterAtMs,
    long? MaxCastTimeMs,
    bool ForceCancelCast,
    bool SuppressActions,
    long? KnockbackAtMs,
    WorldHints WorldHints = default,
    ulong ShouldCleanseMask = 0,
    ulong TankBusterPlayersMask = 0,
    bool SuppressTargetFacingActions = false,
    long? ForbiddenDirectionsNextInMs = null,
    bool HasActiveModule = false);

// 在当前副本帧读取 BMR 提示；高频提示每帧实时读取，低频 Timeline.* 通道在短窗内按经过时间线性递减节流。
[Service]
internal sealed class BossModRebornIpc : IDisposable
{
    private const long TimelineThrottleMs = 50;
    private const int StateUnknown = 0;
    private const int StateNotLoaded = 1;
    private const int StateLoaded = 2;
    // 未加载结果只缓存一个短窗：插件列表瞬时不可用或 BMR 晚于 AE4 加载时，
    // 不能把“未接入”钉死到下一次插件装卸事件；已加载仍走事件失效，不做周期枚举。
    private const long NotLoadedRecheckMs = 1_000;
    // BMR AIHints.SpecialMode：1=Pyretic（热病），2=NoMovement（禁移动），3=Freezing（冻结）。
    private const int SpecialModePyretic = 1;
    private const int SpecialModeNoMovement = 2;
    private const int SpecialModeFreezing = 3;
    private const int ChannelMovement = 0;
    private const int ChannelTimelineRaidwide = 1;
    private const int ChannelPredictedRaidwide = 2;
    private const int ChannelTimelineTankBuster = 3;
    private const int ChannelPredictedTankBuster = 4;
    private const int ChannelMaxCastTime = 5;
    private const int ChannelForceCancelCast = 6;
    private const int ChannelForceCancelCastAi = 7;
    private const int ChannelSpecialModeType = 8;
    private const int ChannelSpecialModeIn = 9;
    private const int ChannelTimelineKnockback = 10;
    private const int ChannelPredictedKnockback = 11;
    private const int ChannelTimelineDowntimeIn = 12;
    private const int ChannelTimelineDowntimeEndIn = 13;
    private const int ChannelTimelineVulnerableIn = 14;
    private const int ChannelTimelineVulnerableEndIn = 15;
    private const int ChannelShouldCleansePlayers = 16;
    private const int ChannelForbiddenDirectionsCount = 17;
    private const int ChannelIsPositionSafe = 18;
    private const int ChannelIsDashSafe = 19;
    private const int ChannelIsFixedDashSafe = 20;
    private const int ChannelIsBackdashSafe = 21;
    private const int ChannelNextDamageIn = 22;
    private const int ChannelNextDamageType = 23;
    private const int ChannelPredictedDamagePlayers = 24;
    private const int ChannelNextTankbusterDamagePlayers = 25;
    private const int ChannelForbiddenZonesNextActivation = 26;
    private const int ChannelForbiddenDirectionsNextActivation = 27;
    private const int ChannelHasActiveModule = 28;
    private const int ChannelActiveModuleName = 29;
    private const int ChannelActiveModuleType = 30;
    // BMR AIHints.PredictedDamageType：1=Tankbuster, 2=Raidwide, 3=Shared。
    private const int DamageTypeTankbuster = 1;
    private const int DamageTypeRaidwide = 2;
    private const int DamageTypeShared = 3;
    // 双前缀探测：优先新版 BossModReborn.*（IPC V2），回退兼容旧版 BMR / 原版 BossMod.*。
    private const string RebornIpcPrefix = "BossModReborn.";
    private const string LegacyIpcPrefix = "BossMod.";
    private const int PrefixUnknown = 0;
    private const int PrefixReborn = 1;
    private const int PrefixLegacy = 2;
    private const long PrefixProbeIntervalMs = 500;
    // 通过 BMR 预设接口驱动自动身位：GoToPositional 预设模块与身位轨道。
    private const string PresetGoToPositionalModule = "BossMod.Autorotation.MiscAI.GoToPositional";
    private const string PresetPositionalTrack = "Positional";
    private const long PresetPositionalPollIntervalMs = 1_000;
    private const string PositionalBridgeConfigOwner = "AEAssist4.PositionalBridge";
    private const string CompatibilityConfigOwner = "AEAssist4.Compatibility";
    private const string FollowRsrDesiredPositionalConfigPath = "ai.FollowRSRDesiredPositional";
    private const string DesiredPositionalConfigPath = "ai.DesiredPositional";
    private const string AlwaysGoToPositionalConfigPath = "ai.AlwaysGoToPositional";
    private const string SmartTargetingConfigPath = "actions.tweaks.SmartTargeting";
    private const string PreventMovingWhileCastingConfigPath = "actions.tweaks.PreventMovingWhileCasting";
    private const string AiEnabledConfigPath = "ai.Enabled";
    private const string AiForbidMovementConfigPath = "ai.ForbidMovement";
    private const long AiStatusPollIntervalMs = 500;
    private const long CompatibilityPollIntervalMs = 1_000;
    // 与 BMR 默认热病保护阈值（1.0s）对齐；<= 0 表示机制已生效，同样需持续停手。
    internal const float PyreticSuppressLeadSeconds = 1f;
    internal const long KnockbackLeadMs = 3_000;
    internal const float UnsafePositionCastMarginSeconds = 0.5f;
    internal const float GazeCastMarginSeconds = 0.75f;
    internal const float GazeDashBlockLeadSeconds = 1.5f;
    private const float MaxDerivedCastHorizonSeconds = 10f;

    private readonly IDalamudPluginInterface _plugins;
    private readonly BossModRebornReflectionFallback _reflectionFallback;
    private readonly ulong[] _bmrPartySlotIds = new ulong[16];
    private int _bmrLoadedState;
    private int _ipcPrefixState;
    private long _nextLoadedRecheckAtMs = long.MinValue;
    private long _nextPrefixProbeAtMs = long.MinValue;
    private ulong _unavailableChannels;
    private bool _subscribed;
    private bool _disposed;
    private ICallGateSubscriber<bool>? _movement;
    private ICallGateSubscriber<float>? _timelineRaidwide;
    private ICallGateSubscriber<float>? _predictedRaidwide;
    private ICallGateSubscriber<float>? _timelineTankBuster;
    private ICallGateSubscriber<float>? _predictedTankBuster;
    private ICallGateSubscriber<float>? _maxCastTime;
    private ICallGateSubscriber<bool>? _forceCancelCast;
    private ICallGateSubscriber<bool>? _forceCancelCastAi;
    private ICallGateSubscriber<int>? _specialModeType;
    private ICallGateSubscriber<float>? _specialModeIn;
    private ICallGateSubscriber<float>? _timelineKnockback;
    private ICallGateSubscriber<float>? _predictedKnockback;
    private ICallGateSubscriber<float>? _timelineDowntimeIn;
    private ICallGateSubscriber<float>? _timelineDowntimeEndIn;
    private ICallGateSubscriber<float>? _timelineVulnerableIn;
    private ICallGateSubscriber<float>? _timelineVulnerableEndIn;
    private ICallGateSubscriber<ulong>? _shouldCleansePlayers;
    private ICallGateSubscriber<int>? _forbiddenDirectionsCount;
    private ICallGateSubscriber<Vector3, bool>? _isPositionSafe;
    private ICallGateSubscriber<Vector3, Vector3, bool>? _isDashSafe;
    private ICallGateSubscriber<float, bool, bool>? _isFixedDashSafe;
    private ICallGateSubscriber<Vector3, float, bool>? _isBackdashSafe;
    private ICallGateSubscriber<float>? _nextDamageIn;
    private ICallGateSubscriber<int>? _nextDamageType;
    private ICallGateSubscriber<ulong>? _predictedDamagePlayers;
    private ICallGateSubscriber<ulong>? _nextTankbusterDamagePlayers;
    private ICallGateSubscriber<float>? _forbiddenZonesNextActivation;
    private ICallGateSubscriber<float>? _forbiddenDirectionsNextActivation;
    private ICallGateSubscriber<bool>? _hasActiveModule;
    private ICallGateSubscriber<string?>? _activeModuleName;
    private ICallGateSubscriber<string?>? _activeModuleType;
    private ICallGateSubscriber<string?>? _activePresetName;
    private ICallGateSubscriber<string?>? _aiPresetName;
    private ICallGateSubscriber<string, string, string, string, bool>? _addTransientStrategy;
    private ICallGateSubscriber<string, string, string, bool>? _clearTransientStrategy;
    private ICallGateSubscriber<string, string, string, bool>? _setTemporaryConfig;
    private ICallGateSubscriber<string, int>? _clearTemporaryConfig;
    private ICallGateSubscriber<string, string?>? _getConfig;
    private ICallGateSubscriber<bool>? _aiEnabled;
    private ICallGateSubscriber<bool>? _aiMovementPaused;
    private bool _aiPresetUnavailable;
    private bool _aiStatusIpcUnavailable;
    private bool _configApiUnavailable;
    private bool _getConfigUnavailable;
    private bool _positionalBridgeConfigApplied;
    private bool _compatChecked;
    private bool _compatConfigApplied;
    private long _compatNextPollAtMs = long.MinValue;
    private int _lastPluginsQueryFailed;
    private long _aiStatusNextPollAtMs = long.MinValue;
    private bool? _cachedAiEnabled;
    private bool? _cachedAiMovementPaused;
    private string? _cachedActivePresetName;
    private string? _presetPositionalPreset;
    private byte _presetPositionalValue;
    private bool _presetPositionalApplied;
    private bool _presetBridgeEnabled;
    private long _presetPositionalNextPollAtMs = long.MinValue;
    private long _lastWorldTimelineSampledAtMs = long.MinValue;
    private uint? _lastTimelineTerritoryId;
    private DutyState? _lastTimelineDutyState;
    private float? _cachedTimelineDowntimeIn;
    private float? _cachedTimelineDowntimeEndIn;
    private float? _cachedTimelineVulnerableIn;
    private float? _cachedTimelineVulnerableEndIn;
    private bool _cachedHasActiveModule;
    private string? _cachedActiveModuleName;
    private string? _cachedActiveModuleType;
    private uint? _cachedActiveModuleTerritoryId;
    private float? _lastForbiddenDirInSeconds;
    private BossModFrameHints _lastReadHints;
    private long _lastReadSampledAtMs = long.MinValue;
    private uint? _lastReadTerritoryId;
    private long _lastCombatTimelineSampledAtMs = long.MinValue;
    private float? _cachedTimelineRaidwide;
    private float? _cachedTimelineTankBuster;
    private float? _cachedTimelineKnockback;
    private string? _unavailableLoggedFightId;
    private string? _lastHintFightId;
    private bool _hasLoggedHints;
    private BossModLoggedHintState _lastLoggedHint;

    public BossModRebornIpc(IDalamudPluginInterface plugins)
        : this(plugins, null)
    {
    }

    internal BossModRebornIpc(IDalamudPluginInterface plugins, BossModRebornReflectionFallback? reflectionFallback)
    {
        _plugins = plugins;
        _reflectionFallback = reflectionFallback ?? new BossModRebornReflectionFallback();
        try
        {
            _plugins.ActivePluginsChanged += OnActivePluginsChanged;
            _subscribed = true;
        }
        catch (Exception)
        {
            // 插件事件不可用时在首次读取时回退为按列表检测。
        }
    }

    public BossModFrameHints Read(
        in CombatFrame frame,
        IReadOnlySet<uint>? skipDashSafetyActionIds = null,
        long raidwideLeadMs = IncomingDamageMitigation.LeadMs,
        long tankBusterLeadMs = IncomingDamageMitigation.TankBusterLeadMs,
        long knockbackLeadMs = KnockbackLeadMs)
    {
        if (_disposed || frame.Encounter is not { DutyState: DutyState.InProgress, IsPvp: false })
        {
            ResetTimelineCache();
            return default;
        }

        if (!IsLoaded(frame.Header.SampledAtMs))
        {
            if (CombatLog.IsActive)
            {
                var fightId = CombatLog.Current?.ActiveFightId;
                if (!string.Equals(_unavailableLoggedFightId, fightId, StringComparison.Ordinal))
                {
                    _unavailableLoggedFightId = fightId;
                    CombatLog.Info(CombatLogCategory.Enc, "enc.bmr.unavailable", nameof(BossModRebornIpc));
                }
            }
            ResetTimelineCache();
            return default;
        }

        EnsurePrefixResolved(frame.Header.SampledAtMs);

        var now = frame.Header.SampledAtMs;
        var territoryId = frame.Encounter.TerritoryId;
        var dutyState = frame.Encounter.DutyState;
        var sameScope = territoryId == _lastTimelineTerritoryId && dutyState == _lastTimelineDutyState;
        if (!sameScope)
        {
            _cachedActiveModuleName = null;
            _cachedActiveModuleType = null;
            _cachedActiveModuleTerritoryId = null;
        }

        var holdCasts = Read(ref _movement, "Movement.IsMoving", ChannelMovement) == true;
        var forceCancelCast = Read(ref _forceCancelCast, "Hints.ForceCancelCastMechanic", ChannelForceCancelCast) == true
            || Read(ref _forceCancelCastAi, "Hints.ForceCancelCastMechanicAI", ChannelForceCancelCastAi) == true;
        var specialModeType = Read(ref _specialModeType, "Hints.SpecialModeType", ChannelSpecialModeType);
        var specialModeIn = Read(ref _specialModeIn, "Hints.SpecialModeIn", ChannelSpecialModeIn);
        var imminentSpecialMode = WorldSpecialMode.None;
        if (specialModeIn is { } modeIn && float.IsFinite(modeIn) && modeIn <= PyreticSuppressLeadSeconds)
        {
            imminentSpecialMode = specialModeType switch
            {
                SpecialModePyretic => WorldSpecialMode.Pyretic,
                SpecialModeNoMovement => WorldSpecialMode.NoMovement,
                SpecialModeFreezing => WorldSpecialMode.Freezing,
                _ => WorldSpecialMode.None
            };
        }
        // 仅 Pyretic（热病）需要全面停手并关自动攻击；Freezing（冻结/保持移动）仅禁止站桩读条，允许瞬发与普攻继续输出。
        var suppressActions = imminentSpecialMode == WorldSpecialMode.Pyretic;
        // 原版 BMR 未装 RSR 时不会置位 ForceCancelCastMechanic，热病进入阈内时在 AE4 侧兜底强断读条。
        if (imminentSpecialMode == WorldSpecialMode.Pyretic)
            forceCancelCast = true;
        var castTime = Read(ref _maxCastTime, "Hints.MaxCastTime", ChannelMaxCastTime) * 1000f;
        // float.MaxValue 表示不限制，0 表示只允许瞬发。向下取整，避免放行超过时限的读条。
        long? maxCastTimeMs = castTime is >= 0 and < long.MaxValue
            ? (long)MathF.Floor(castTime.Value)
            : null;
        if (imminentSpecialMode == WorldSpecialMode.Freezing)
            maxCastTimeMs = 0L;
        float? rawDowntimeIn;
        float? rawDowntimeEndIn;
        float? rawVulnerableIn;
        float? rawVulnerableEndIn;
        bool hasActiveModule;
        // 仅在时间戳严格递增的帧间节流；同时间戳重读允许刷新（既有单测与显式同帧重采样依赖此语义）。
        if (sameScope && _lastWorldTimelineSampledAtMs != long.MinValue
            && now > _lastWorldTimelineSampledAtMs && now - _lastWorldTimelineSampledAtMs < TimelineThrottleMs)
        {
            var elapsedMs = now - _lastWorldTimelineSampledAtMs;
            rawDowntimeIn = DecaySeconds(_cachedTimelineDowntimeIn, elapsedMs);
            rawDowntimeEndIn = DecaySeconds(_cachedTimelineDowntimeEndIn, elapsedMs);
            rawVulnerableIn = DecaySeconds(_cachedTimelineVulnerableIn, elapsedMs);
            rawVulnerableEndIn = DecaySeconds(_cachedTimelineVulnerableEndIn, elapsedMs);
            hasActiveModule = _cachedHasActiveModule;
        }
        else
        {
            rawDowntimeIn = Read(ref _timelineDowntimeIn, "Timeline.NextDowntimeIn", ChannelTimelineDowntimeIn);
            rawDowntimeEndIn = Read(ref _timelineDowntimeEndIn, "Timeline.NextDowntimeEndIn", ChannelTimelineDowntimeEndIn);
            rawVulnerableIn = Read(ref _timelineVulnerableIn, "Timeline.NextVulnerableIn", ChannelTimelineVulnerableIn);
            rawVulnerableEndIn = Read(ref _timelineVulnerableEndIn, "Timeline.NextVulnerableEndIn", ChannelTimelineVulnerableEndIn);
            hasActiveModule = Read(ref _hasActiveModule, "HasActiveModule", ChannelHasActiveModule) == true;
            _cachedTimelineDowntimeIn = rawDowntimeIn;
            _cachedTimelineDowntimeEndIn = rawDowntimeEndIn;
            _cachedTimelineVulnerableIn = rawVulnerableIn;
            _cachedTimelineVulnerableEndIn = rawVulnerableEndIn;
            _cachedHasActiveModule = hasActiveModule;
            if (!hasActiveModule)
            {
                _cachedActiveModuleName = null;
                _cachedActiveModuleType = null;
                _cachedActiveModuleTerritoryId = null;
            }
            _lastWorldTimelineSampledAtMs = now;
            _lastTimelineTerritoryId = territoryId;
            _lastTimelineDutyState = dutyState;
        }
        var nextDowntimeInMs = NormalizeSecondsToMs(rawDowntimeIn);
        var nextDowntimeEndInMs = NormalizeSecondsToMs(rawDowntimeEndIn);
        var nextVulnerableInMs = NormalizeSecondsToMs(rawVulnerableIn);
        var nextVulnerableEndInMs = NormalizeSecondsToMs(rawVulnerableEndIn);
        var rawShouldCleanseMask = Read(ref _shouldCleansePlayers, "Hints.ShouldCleansePlayers", ChannelShouldCleansePlayers) ?? 0UL;
        var bmrSlotCount = -1;
        var shouldCleanseMask = 0UL;
        if (rawShouldCleanseMask != 0UL)
        {
            bmrSlotCount = frame.Party.IsEmpty ? 0 : _reflectionFallback.TryReadPartySlotEntityIds(_bmrPartySlotIds, now);
            shouldCleanseMask = RemapPartyMaskToFrame(
                rawShouldCleanseMask,
                in frame,
                bmrSlotCount > 0 ? _bmrPartySlotIds.AsSpan(0, bmrSlotCount) : default);
        }
        var shouldCleansePlayers = shouldCleanseMask != 0UL;
        var forbiddenDirectionsActive = Read(ref _forbiddenDirectionsCount, "Hints.ForbiddenDirectionsCount", ChannelForbiddenDirectionsCount) > 0;
        var isPositionSafe = frame.Player.PositionYalms is { } playerPos
            ? Read(ref _isPositionSafe, "Hints.IsPositionSafe", playerPos, ChannelIsPositionSafe)
            : null;
        if (isPositionSafe == false)
        {
            var nextZoneIn = Read(ref _forbiddenZonesNextActivation, "Hints.ForbiddenZonesNextActivation", ChannelForbiddenZonesNextActivation);
            if (nextZoneIn is { } zoneSec && float.IsFinite(zoneSec) && zoneSec <= MaxDerivedCastHorizonSeconds)
            {
                var unsafeCastLimitMs = Math.Max(0L, (long)MathF.Floor((zoneSec - UnsafePositionCastMarginSeconds) * 1000f));
                maxCastTimeMs = MinNullable(maxCastTimeMs, unsafeCastLimitMs);
            }
        }

        long? forbiddenDirNextInMs = null;
        var suppressTargetFacingActions = false;
        var gazeBlocksDash = false;
        if (forbiddenDirectionsActive)
        {
            var forbiddenDirIn = Read(ref _forbiddenDirectionsNextActivation, "Hints.ForbiddenDirectionsNextActivation", ChannelForbiddenDirectionsNextActivation)
                ?? _reflectionFallback.TryReadForbiddenDirectionsNextActivation(now);
            _lastForbiddenDirInSeconds = forbiddenDirIn;
            if (forbiddenDirIn is { } dirSec && float.IsFinite(dirSec))
            {
                forbiddenDirNextInMs = dirSec <= 0f ? 0L : NormalizeSecondsToMs(dirSec);
                if (dirSec <= MaxDerivedCastHorizonSeconds)
                {
                    var gazeCastLimitMs = Math.Max(0L, (long)MathF.Floor((dirSec - GazeCastMarginSeconds) * 1000f));
                    maxCastTimeMs = MinNullable(maxCastTimeMs, gazeCastLimitMs);
                }
                suppressTargetFacingActions = dirSec <= GazeCastMarginSeconds;
                gazeBlocksDash = dirSec <= GazeDashBlockLeadSeconds;
            }
        }
        else
        {
            _lastForbiddenDirInSeconds = null;
        }

        bool? isDashSafe = null;
        bool? isFixedDashSafe = null;
        bool? isBackdashSafe = null;
        if (imminentSpecialMode == WorldSpecialMode.NoMovement)
        {
            isDashSafe = false;
            isFixedDashSafe = false;
            isBackdashSafe = false;
        }
        else if (frame.Player.PositionYalms is { } safePlayerPos)
        {
            var hasCurrentTarget = TryFindCurrentTarget(in frame, out var currentTarget)
                && currentTarget.PositionYalms is not null;
            var targetPos = hasCurrentTarget ? currentTarget.PositionYalms!.Value : default;
            var jobId = frame.Player.JobId;

            if (gazeBlocksDash)
            {
                isDashSafe = false;
                isBackdashSafe = false;
            }
            else
            {
                if (hasCurrentTarget && !MovementActionCatalog.AreAllJobActionsSkipped(jobId, MovementActionKind.TargetDash, skipDashSafetyActionIds))
                {
                    var dashDest = MovementActionCatalog.ComputeTargetDashDestination(
                        safePlayerPos, targetPos, currentTarget.HitboxRadiusYalms ?? 0f);
                    isDashSafe = Read(ref _isDashSafe, "Hints.IsDashSafe", safePlayerPos, dashDest, ChannelIsDashSafe);
                }

                if (hasCurrentTarget
                    && jobId is null or JobId.RedMage or JobId.Samurai or JobId.Bard
                    && !MovementActionCatalog.AreAllJobActionsSkipped(jobId, MovementActionKind.BackdashFromTarget, skipDashSafetyActionIds))
                {
                    isBackdashSafe = Read(
                        ref _isBackdashSafe,
                        "Hints.IsBackdashSafe",
                        targetPos,
                        MovementActionCatalog.DefaultBackdashRange(jobId),
                        ChannelIsBackdashSafe);
                }
            }

            if (!MovementActionCatalog.AreAllJobActionsSkipped(jobId, MovementActionKind.FixedDash, skipDashSafetyActionIds)
                && MovementActionCatalog.TryGetDefaultFixedDash(jobId, out var fixedRange, out var fixedBackwards))
            {
                isFixedDashSafe = Read(ref _isFixedDashSafe, "Hints.IsFixedDashSafe", fixedRange, fixedBackwards, ChannelIsFixedDashSafe);
            }
        }

        var worldHints = new WorldHints
        {
            IsAvailable = true,
            MaxCastTimeMs = maxCastTimeMs,
            NextDowntimeInMs = nextDowntimeInMs,
            NextDowntimeEndInMs = nextDowntimeEndInMs,
            NextVulnerableInMs = nextVulnerableInMs,
            NextVulnerableEndInMs = nextVulnerableEndInMs,
            ImminentSpecialMode = imminentSpecialMode,
            ForbiddenDirectionsActive = forbiddenDirectionsActive,
            ShouldCleansePlayers = shouldCleansePlayers,
            IsPositionSafe = isPositionSafe,
            IsDashSafe = isDashSafe,
            IsFixedDashSafe = isFixedDashSafe,
            IsBackdashSafe = isBackdashSafe
        };

        if (frame.Encounter.InCombat != true)
        {
            _lastCombatTimelineSampledAtMs = long.MinValue;
            var idleHints = new BossModFrameHints(
                null, holdCasts, null, maxCastTimeMs, forceCancelCast, suppressActions, null,
                worldHints, shouldCleanseMask, 0UL, suppressTargetFacingActions, forbiddenDirNextInMs, hasActiveModule);
            RecordLastRead(in idleHints, now, territoryId);
            ObserveHintsForCombatLog(in idleHints);
            return idleHints;
        }

        float? rawTimelineRaidwide;
        float? rawTimelineTankBuster;
        float? rawTimelineKnockback;
        if (sameScope && _lastCombatTimelineSampledAtMs != long.MinValue
            && now > _lastCombatTimelineSampledAtMs && now - _lastCombatTimelineSampledAtMs < TimelineThrottleMs)
        {
            var elapsedMs = now - _lastCombatTimelineSampledAtMs;
            rawTimelineRaidwide = DecaySeconds(_cachedTimelineRaidwide, elapsedMs);
            rawTimelineTankBuster = DecaySeconds(_cachedTimelineTankBuster, elapsedMs);
            rawTimelineKnockback = DecaySeconds(_cachedTimelineKnockback, elapsedMs);
        }
        else
        {
            rawTimelineRaidwide = Read(ref _timelineRaidwide, "Timeline.NextRaidwideIn", ChannelTimelineRaidwide);
            rawTimelineTankBuster = Read(ref _timelineTankBuster, "Timeline.NextTankbusterIn", ChannelTimelineTankBuster);
            rawTimelineKnockback = Read(ref _timelineKnockback, "Timeline.NextKnockbackIn", ChannelTimelineKnockback);
            _cachedTimelineRaidwide = rawTimelineRaidwide;
            _cachedTimelineTankBuster = rawTimelineTankBuster;
            _cachedTimelineKnockback = rawTimelineKnockback;
            _lastCombatTimelineSampledAtMs = now;
        }

        var nextDamageIn = Read(ref _nextDamageIn, "Hints.NextDamageIn", ChannelNextDamageIn);
        var nextDamageType = Read(ref _nextDamageType, "Hints.NextDamageType", ChannelNextDamageType);
        var predictedRaidwide = Read(ref _predictedRaidwide, "Hints.NextRaidwideDamageIn", ChannelPredictedRaidwide);
        if (nextDamageType is DamageTypeRaidwide or DamageTypeShared)
            predictedRaidwide = MinPositiveFinite(predictedRaidwide, nextDamageIn);

        var predictedTankBuster = Read(ref _predictedTankBuster, "Hints.NextTankbusterDamageIn", ChannelPredictedTankBuster);
        if (nextDamageType == DamageTypeTankbuster)
            predictedTankBuster = MinPositiveFinite(predictedTankBuster, nextDamageIn);

        var raidwide = ImpactAt(now, rawTimelineRaidwide, predictedRaidwide, raidwideLeadMs);
        var tankBuster = ImpactAt(now, rawTimelineTankBuster, predictedTankBuster, tankBusterLeadMs);
        var knockback = ImpactAt(now, rawTimelineKnockback,
            Read(ref _predictedKnockback, "Hints.NextKnockbackIn", ChannelPredictedKnockback), knockbackLeadMs);
        var tankBusterPlayersMask = 0UL;
        if (tankBuster.HasValue)
        {
            var rawTbMask = Read(ref _nextTankbusterDamagePlayers, "Hints.NextTankbusterDamagePlayers", ChannelNextTankbusterDamagePlayers)
                ?? _reflectionFallback.TryReadNextTankbusterDamagePlayers(now);
            var unresolvedTbMask = rawTbMask ?? 0UL;
            if (unresolvedTbMask == 0UL && nextDamageType == DamageTypeTankbuster
                && nextDamageIn is > 0f && nextDamageIn <= tankBusterLeadMs / 1000f)
            {
                unresolvedTbMask = Read(ref _predictedDamagePlayers, "Hints.PredictedDamagePlayers", ChannelPredictedDamagePlayers) ?? 0UL;
            }
            if (unresolvedTbMask != 0UL)
            {
                if (bmrSlotCount < 0)
                    bmrSlotCount = frame.Party.IsEmpty ? 0 : _reflectionFallback.TryReadPartySlotEntityIds(_bmrPartySlotIds, now);
                tankBusterPlayersMask = RemapPartyMaskToFrame(
                    unresolvedTbMask,
                    in frame,
                    bmrSlotCount > 0 ? _bmrPartySlotIds.AsSpan(0, bmrSlotCount) : default);
            }
        }
        var nextRaidwideInMs = RemainingFromImpact(raidwide, now);
        var nextTankBusterInMs = RemainingFromImpact(tankBuster, now);
        if (nextRaidwideInMs.HasValue || nextTankBusterInMs.HasValue)
        {
            worldHints = worldHints with
            {
                NextRaidwideInMs = nextRaidwideInMs,
                NextTankBusterInMs = nextTankBusterInMs
            };
        }
        var activeHints = new BossModFrameHints(
            raidwide, holdCasts, tankBuster, maxCastTimeMs, forceCancelCast, suppressActions, knockback,
            worldHints, shouldCleanseMask, tankBusterPlayersMask, suppressTargetFacingActions, forbiddenDirNextInMs, hasActiveModule);
        RecordLastRead(in activeHints, now, territoryId);
        ObserveHintsForCombatLog(in activeHints);
        return activeHints;
    }

    internal bool IsPositionSafe(in CombatFrame frame, Vector3 destination)
    {
        if (_disposed || frame.Encounter is not { DutyState: DutyState.InProgress, IsPvp: false } || !IsLoaded(frame.Header.SampledAtMs))
            return true;

        EnsurePrefixResolved(frame.Header.SampledAtMs);
        return Read(ref _isPositionSafe, "Hints.IsPositionSafe", destination, ChannelIsPositionSafe) ?? true;
    }

    internal bool IsDashSafe(in CombatFrame frame, Vector3 from, Vector3 to)
    {
        if (_disposed || frame.Encounter is not { DutyState: DutyState.InProgress, IsPvp: false } || !IsLoaded(frame.Header.SampledAtMs))
            return true;

        if (frame.WorldHints.ImminentSpecialMode == WorldSpecialMode.NoMovement)
            return false;

        EnsurePrefixResolved(frame.Header.SampledAtMs);
        return Read(ref _isDashSafe, "Hints.IsDashSafe", from, to, ChannelIsDashSafe) ?? true;
    }

    internal bool IsFixedDashSafe(in CombatFrame frame, float range, bool backwards)
    {
        if (_disposed || frame.Encounter is not { DutyState: DutyState.InProgress, IsPvp: false } || !IsLoaded(frame.Header.SampledAtMs))
            return true;

        if (frame.WorldHints.ImminentSpecialMode == WorldSpecialMode.NoMovement)
            return false;

        EnsurePrefixResolved(frame.Header.SampledAtMs);
        return Read(ref _isFixedDashSafe, "Hints.IsFixedDashSafe", range, backwards, ChannelIsFixedDashSafe) ?? true;
    }

    internal bool IsBackdashSafe(in CombatFrame frame, Vector3 enemyPos, float range)
    {
        if (_disposed || frame.Encounter is not { DutyState: DutyState.InProgress, IsPvp: false } || !IsLoaded(frame.Header.SampledAtMs))
            return true;

        if (frame.WorldHints.ImminentSpecialMode == WorldSpecialMode.NoMovement)
            return false;

        EnsurePrefixResolved(frame.Header.SampledAtMs);
        return Read(ref _isBackdashSafe, "Hints.IsBackdashSafe", enemyPos, range, ChannelIsBackdashSafe) ?? true;
    }

    internal bool IsMovementActionSafe(
        in CombatFrame frame,
        uint actionId,
        ResolvedActionTarget target,
        EntitySnapshot? liveTarget,
        ICombatFrameSnapshotSource? source,
        IReadOnlySet<uint>? skipActionIds = null)
    {
        if (_disposed
            || frame.Encounter is not { DutyState: DutyState.InProgress, IsPvp: false }
            || !MovementActionCatalog.TryGet(actionId, out var spec)
            || (skipActionIds is not null && skipActionIds.Contains(actionId))
            || !IsLoaded(frame.Header.SampledAtMs))
        {
            return true;
        }

        if (frame.WorldHints.ImminentSpecialMode == WorldSpecialMode.NoMovement)
            return false;

        switch (spec.Kind)
        {
            case MovementActionKind.TargetDash:
                if (IsGazeBlockingDirectionalDash(in frame))
                    return false;
                if (frame.Player.PositionYalms is { } playerPos
                    && TryResolveTargetPosition(in frame, target, liveTarget, out var dashTargetPos, out var hitbox))
                {
                    var dest = MovementActionCatalog.ComputeTargetDashDestination(playerPos, dashTargetPos, hitbox);
                    return IsDashSafe(in frame, playerPos, dest);
                }
                return true;

            case MovementActionKind.BackdashFromTarget:
                if (IsGazeBlockingDirectionalDash(in frame))
                    return false;
                return !TryResolveTargetPosition(in frame, target, liveTarget, out var enemyPos, out _)
                    || IsBackdashSafe(in frame, enemyPos, spec.RangeYalms);

            case MovementActionKind.FixedDash:
                return IsFixedDashSafe(in frame, spec.RangeYalms, spec.Backwards);

            case MovementActionKind.ObjectTeleport:
                if (source is not null && source.TryReadOwnedObjectPosition(spec.OwnedObjectDataId, out var objPos))
                {
                    if (!IsPositionSafe(in frame, objPos))
                        return false;

                    return frame.Player.PositionYalms is not { } objPlayerPos
                        || IsDashSafe(in frame, objPlayerPos, objPos);
                }
                return true;

            case MovementActionKind.GroundTeleport:
                return target.Kind != ResolvedActionTargetKind.Location
                    || frame.Player.PositionYalms is not { } groundPlayerPos
                    || IsDashSafe(in frame, groundPlayerPos, target.Location);

            default:
                return true;
        }
    }

    internal void Reset() => ResetTimelineCache();

    /// <summary>循环运行期间把 AE4 期望身位写入 BMR 当前预设的「移动至指定身位」模块；停手、关闭或卸载时清除瞬态身位。</summary>
    internal void SyncPresetPositional(byte desiredPositional, bool loopActive, bool enabled, long nowMs)
    {
        if (_disposed)
            return;

        if (!enabled || !loopActive)
        {
            ReleasePresetPositional();
            _presetPositionalValue = 0;
            _presetBridgeEnabled = false;
            return;
        }

        if (!IsLoaded(nowMs))
        {
            _presetPositionalPreset = null;
            _presetPositionalValue = 0;
            _presetPositionalApplied = false;
            _presetBridgeEnabled = false;
            return;
        }

        EnsurePrefixResolved(nowMs);

        // AE4 的 0/1/2/3 对应 无/背/侧/正；未知值按不绕位处理。
        var wanted = desiredPositional is 1 or 2 or 3 ? desiredPositional : (byte)0;
        var positionalChanged = wanted != _presetPositionalValue;
        if (!positionalChanged && _presetBridgeEnabled && nowMs < _presetPositionalNextPollAtMs)
            return;

        _presetPositionalValue = wanted;
        _presetBridgeEnabled = true;
        _presetPositionalNextPollAtMs = nowMs + PresetPositionalPollIntervalMs;

        if (Volatile.Read(ref _ipcPrefixState) == PrefixReborn)
        {
            if (!positionalChanged && _presetPositionalApplied && _positionalBridgeConfigApplied)
                return;

            _presetPositionalPreset = null;
            var option = FormatPositionalOption(wanted);
            if (!_positionalBridgeConfigApplied)
            {
                var followDisabled = TrySetTemporaryConfig(PositionalBridgeConfigOwner, FollowRsrDesiredPositionalConfigPath, "false");
                var alwaysEnabled = TrySetTemporaryConfig(PositionalBridgeConfigOwner, AlwaysGoToPositionalConfigPath, "true");
                var positionalSet = TrySetTemporaryConfig(PositionalBridgeConfigOwner, DesiredPositionalConfigPath, option);
                _positionalBridgeConfigApplied = followDisabled || alwaysEnabled || positionalSet;
                _presetPositionalApplied = positionalSet;
            }
            else
            {
                _presetPositionalApplied = TrySetTemporaryConfig(PositionalBridgeConfigOwner, DesiredPositionalConfigPath, option);
            }
            return;
        }

        var preset = ReadActivePresetName();
        var presetChanged = !string.Equals(preset, _presetPositionalPreset, StringComparison.Ordinal);
        if (presetChanged)
        {
            // 切换预设后清掉旧预设上由 AE4 写入的瞬态身位。
            ReleasePresetPositional();
            _presetPositionalPreset = preset;
        }

        if (string.IsNullOrEmpty(preset))
            return;
        if (!presetChanged && !positionalChanged && _presetPositionalApplied)
            return;

        _presetPositionalApplied = TryAddPresetPositional(preset!, wanted);
        if (_presetPositionalApplied && !_positionalBridgeConfigApplied)
            _positionalBridgeConfigApplied = TrySetTemporaryConfig(PositionalBridgeConfigOwner, FollowRsrDesiredPositionalConfigPath, "false");
    }

    /// <summary>检测到原版或未修改第三方 BMR 时，经官方临时配置通道避让智能选敌与咏唱阻止移动；退出或卸载时自动清理。</summary>
    internal void SyncOriginalBmrCompatibility(bool loopActive, bool integrationEnabled, long nowMs)
    {
        if (_disposed)
            return;

        if (!integrationEnabled || !loopActive)
        {
            ReleaseCompatibilityOverrides();
            return;
        }

        if (!IsLoaded(nowMs))
        {
            // 插件列表查询瞬态异常时保留 _compatConfigApplied，避免丢失后续临时配置清理状态。
            if (Volatile.Read(ref _lastPluginsQueryFailed) == 0)
            {
                _compatChecked = false;
                _compatConfigApplied = false;
                _compatNextPollAtMs = long.MinValue;
            }
            return;
        }

        if (_compatChecked && nowMs < _compatNextPollAtMs)
            return;

        EnsurePrefixResolved(nowMs);
        _compatChecked = true;
        _compatNextPollAtMs = nowMs + CompatibilityPollIntervalMs;

        var isCustomizedBmr = HasChannelFunction(
                ref _forbiddenDirectionsNextActivation,
                "Hints.ForbiddenDirectionsNextActivation",
                ChannelForbiddenDirectionsNextActivation)
            || HasChannelFunction(
                ref _predictedKnockback,
                "Hints.NextKnockbackIn",
                ChannelPredictedKnockback);

        if (isCustomizedBmr)
        {
            ReleaseCompatibilityOverrides();
            return;
        }

        if (_compatConfigApplied)
            return;

        var smartTargetDisabled = TrySetTemporaryConfig(CompatibilityConfigOwner, SmartTargetingConfigPath, "false");
        var preventMoveDisabled = TrySetTemporaryConfig(CompatibilityConfigOwner, PreventMovingWhileCastingConfigPath, "false");
        _compatConfigApplied = smartTargetDisabled || preventMoveDisabled;
    }

    private void ReleaseCompatibilityOverrides()
    {
        var applied = _compatConfigApplied;
        _compatConfigApplied = false;
        _compatChecked = false;
        _compatNextPollAtMs = long.MinValue;
        if (applied)
            ClearTemporaryConfig(CompatibilityConfigOwner);
    }

    private void ReleasePresetPositional()
    {
        if (_positionalBridgeConfigApplied)
        {
            _positionalBridgeConfigApplied = false;
            ClearTemporaryConfig(PositionalBridgeConfigOwner);
        }

        var preset = _presetPositionalPreset;
        var applied = _presetPositionalApplied;
        _presetPositionalApplied = false;
        if (!applied || string.IsNullOrEmpty(preset))
            return;

        try
        {
            _clearTransientStrategy ??= _plugins.GetIpcSubscriber<string, string, string, bool>(ActivePrefix + "Presets.ClearTransientStrategy");
            if (_clearTransientStrategy is { HasFunction: true })
                _clearTransientStrategy.InvokeFunc(preset!, PresetGoToPositionalModule, PresetPositionalTrack);
        }
        catch (Exception)
        {
            // BMR 卸载或通道不可用时忽略清理失败。
        }
    }

    private string? ReadActivePresetName()
    {
        var primaryAvailable = false;
        try
        {
            _activePresetName ??= _plugins.GetIpcSubscriber<string?>(ActivePrefix + "Presets.GetActive");
            if (_activePresetName is { HasFunction: true })
            {
                primaryAvailable = true;
                var name = _activePresetName.InvokeFunc();
                return string.IsNullOrEmpty(name) ? null : name;
            }
        }
        catch (Exception)
        {
            primaryAvailable = false;
        }

        if (primaryAvailable || _aiPresetUnavailable)
            return null;

        try
        {
            _aiPresetName ??= _plugins.GetIpcSubscriber<string?>(ActivePrefix + "AI.GetPreset");
            if (_aiPresetName is { HasFunction: true })
            {
                var name = _aiPresetName.InvokeFunc();
                return string.IsNullOrEmpty(name) ? null : name;
            }
        }
        catch (Exception)
        {
            _aiPresetUnavailable = true;
        }

        return null;
    }

    private bool TrySetTemporaryConfig(string owner, string path, string value)
    {
        if (_configApiUnavailable)
            return false;

        try
        {
            _setTemporaryConfig ??= _plugins.GetIpcSubscriber<string, string, string, bool>(ActivePrefix + "Config.SetTemporary");
            return _setTemporaryConfig is { HasFunction: true }
                && _setTemporaryConfig.InvokeFunc(owner, path, value);
        }
        catch (Exception)
        {
            _configApiUnavailable = true;
            return false;
        }
    }

    private void ClearTemporaryConfig(string owner)
    {
        if (_configApiUnavailable)
            return;

        try
        {
            _clearTemporaryConfig ??= _plugins.GetIpcSubscriber<string, int>(ActivePrefix + "Config.ClearTemporary");
            if (_clearTemporaryConfig is { HasFunction: true })
                _clearTemporaryConfig.InvokeFunc(owner);
        }
        catch (Exception)
        {
            _configApiUnavailable = true;
        }
    }

    private static string FormatPositionalOption(byte positional) => positional switch
    {
        1 => "Rear",
        2 => "Flank",
        3 => "Front",
        _ => "Any",
    };

    private bool TryAddPresetPositional(string preset, byte positional)
    {
        var option = FormatPositionalOption(positional);

        try
        {
            _addTransientStrategy ??= _plugins.GetIpcSubscriber<string, string, string, string, bool>(ActivePrefix + "Presets.AddTransientStrategy");
            return _addTransientStrategy is { HasFunction: true }
                && _addTransientStrategy.InvokeFunc(preset, PresetGoToPositionalModule, PresetPositionalTrack, option);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private bool? TryReadAiEnabled()
    {
        if (_aiStatusIpcUnavailable)
            return null;

        try
        {
            _aiEnabled ??= _plugins.GetIpcSubscriber<bool>(ActivePrefix + "AI.IsEnabled");
            return _aiEnabled is { HasFunction: true } ? _aiEnabled.InvokeFunc() : null;
        }
        catch (Exception)
        {
            _aiStatusIpcUnavailable = true;
            return null;
        }
    }

    private bool? TryReadAiMovementPaused()
    {
        if (_aiStatusIpcUnavailable)
            return null;

        try
        {
            _aiMovementPaused ??= _plugins.GetIpcSubscriber<bool>(ActivePrefix + "AI.IsMovementPaused");
            return _aiMovementPaused is { HasFunction: true } ? _aiMovementPaused.InvokeFunc() : null;
        }
        catch (Exception)
        {
            _aiStatusIpcUnavailable = true;
            return null;
        }
    }

    private bool? TryReadConfigBool(string path)
    {
        if (_getConfigUnavailable)
            return null;

        try
        {
            _getConfig ??= _plugins.GetIpcSubscriber<string, string?>(ActivePrefix + "Config.Get");
            if (_getConfig is not { HasFunction: true })
                return null;

            var raw = _getConfig.InvokeFunc(path);
            return bool.TryParse(raw, out var parsed) ? parsed : null;
        }
        catch (Exception)
        {
            _getConfigUnavailable = true;
            return null;
        }
    }

    // 非热路径 UI 状态查询：按需读取当前活跃 Boss 模块名称与类型，避免在每帧热路径分配字符串。
    internal BossModStatusSnapshot ReadStatusSnapshot(bool integrationEnabled, long nowMs)
    {
        if (_disposed)
            return default;

        var loaded = IsLoaded(nowMs);
        if (!integrationEnabled || !loaded)
            return new(integrationEnabled, loaded, false, null, null, false, false, false, false, null, WorldSpecialMode.None, false, null, false, null, null, null, null, null, null, null, null, null, null);

        EnsurePrefixResolved(nowMs);
        var usesConfigPositionalBridge = Volatile.Read(ref _ipcPrefixState) == PrefixReborn;

        if (_aiStatusNextPollAtMs == long.MinValue || nowMs >= _aiStatusNextPollAtMs)
        {
            _cachedActivePresetName = usesConfigPositionalBridge ? null : ReadActivePresetName();
            _cachedAiEnabled = TryReadAiEnabled() ?? TryReadConfigBool(AiEnabledConfigPath) ?? _reflectionFallback.TryReadAiEnabled();
            _cachedAiMovementPaused = TryReadAiMovementPaused() ?? TryReadConfigBool(AiForbidMovementConfigPath);
            _aiStatusNextPollAtMs = nowMs + AiStatusPollIntervalMs;
        }

        if (_cachedHasActiveModule
            && (_cachedActiveModuleTerritoryId != _lastReadTerritoryId || _cachedActiveModuleName is null))
        {
            _cachedActiveModuleName = ReadRef(ref _activeModuleName, "ActiveModuleName", ChannelActiveModuleName);
            _cachedActiveModuleType = ReadRef(ref _activeModuleType, "ActiveModuleType", ChannelActiveModuleType);
            _cachedActiveModuleTerritoryId = _lastReadTerritoryId;
        }
        else if (!_cachedHasActiveModule)
        {
            _cachedActiveModuleName = null;
            _cachedActiveModuleType = null;
            _cachedActiveModuleTerritoryId = null;
        }

        var hints = _lastReadHints;
        var world = hints.WorldHints;
        var elapsedSinceRead = _lastReadSampledAtMs != long.MinValue && nowMs >= _lastReadSampledAtMs
            ? nowMs - _lastReadSampledAtMs
            : 0L;
        var effectiveNowMs = _lastReadSampledAtMs != long.MinValue ? _lastReadSampledAtMs + elapsedSinceRead : nowMs;
        return new(
            IntegrationEnabled: true,
            PluginLoaded: true,
            HasActiveModule: _cachedHasActiveModule || hints.HasActiveModule,
            ActiveModuleName: _cachedActiveModuleName,
            ActiveModuleType: _cachedActiveModuleType,
            HoldCasts: hints.HoldCasts,
            ForceCancelCast: hints.ForceCancelCast,
            SuppressActions: hints.SuppressActions,
            SuppressTargetFacingActions: hints.SuppressTargetFacingActions,
            MaxCastTimeMs: hints.MaxCastTimeMs,
            SpecialMode: world.ImminentSpecialMode,
            ForbiddenDirectionsActive: world.ForbiddenDirectionsActive,
            ForbiddenDirectionsNextInMs: hints.ForbiddenDirectionsNextInMs,
            ShouldCleansePlayers: world.ShouldCleansePlayers,
            IsPositionSafe: world.IsPositionSafe,
            IsDashSafe: world.IsDashSafe,
            IsFixedDashSafe: world.IsFixedDashSafe,
            IsBackdashSafe: world.IsBackdashSafe,
            RaidwideInMs: RemainingFromImpact(hints.RaidwideAtMs, effectiveNowMs),
            TankBusterInMs: RemainingFromImpact(hints.TankBusterAtMs, effectiveNowMs),
            KnockbackInMs: RemainingFromImpact(hints.KnockbackAtMs, effectiveNowMs),
            NextDowntimeInMs: world.NextDowntimeInMs,
            NextVulnerableInMs: world.NextVulnerableInMs,
            NextVulnerableEndInMs: world.NextVulnerableEndInMs,
            AiEnabled: _cachedAiEnabled,
            AiMovementPaused: _cachedAiMovementPaused,
            ActivePresetName: _cachedActivePresetName,
            UsesConfigPositionalBridge: usesConfigPositionalBridge);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        ReleasePresetPositional();
        ReleaseCompatibilityOverrides();
        _reflectionFallback.Reset();
        _presetPositionalPreset = null;
        _presetBridgeEnabled = false;
        _disposed = true;
        if (_subscribed)
        {
            _subscribed = false;
            try
            {
                _plugins.ActivePluginsChanged -= OnActivePluginsChanged;
            }
            catch (Exception)
            {
                // 卸载期间忽略插件接口异常。
            }
        }
        Volatile.Write(ref _nextLoadedRecheckAtMs, long.MinValue);
        Volatile.Write(ref _bmrLoadedState, StateUnknown);
        Volatile.Write(ref _ipcPrefixState, PrefixUnknown);
        Volatile.Write(ref _nextPrefixProbeAtMs, long.MinValue);
        Volatile.Write(ref _unavailableChannels, 0);
        ResetTimelineCache();
    }

    private void OnActivePluginsChanged(IActivePluginsChangedEventArgs _)
    {
        ReleasePresetPositional();
        ReleaseCompatibilityOverrides();
        _reflectionFallback.Reset();
        Volatile.Write(ref _nextLoadedRecheckAtMs, long.MinValue);
        Volatile.Write(ref _bmrLoadedState, StateUnknown);
        Volatile.Write(ref _ipcPrefixState, PrefixUnknown);
        Volatile.Write(ref _nextPrefixProbeAtMs, long.MinValue);
        Volatile.Write(ref _lastPluginsQueryFailed, 0);
        Volatile.Write(ref _unavailableChannels, 0);
        ClearSubscribers();
        _presetPositionalPreset = null;
        _presetPositionalValue = 0;
        _presetPositionalApplied = false;
        _presetBridgeEnabled = false;
        _presetPositionalNextPollAtMs = long.MinValue;
        ResetTimelineCache();
    }

    private void ClearSubscribers()
    {
        _movement = null;
        _timelineRaidwide = null;
        _predictedRaidwide = null;
        _timelineTankBuster = null;
        _predictedTankBuster = null;
        _maxCastTime = null;
        _forceCancelCast = null;
        _forceCancelCastAi = null;
        _specialModeType = null;
        _specialModeIn = null;
        _timelineKnockback = null;
        _predictedKnockback = null;
        _timelineDowntimeIn = null;
        _timelineDowntimeEndIn = null;
        _timelineVulnerableIn = null;
        _timelineVulnerableEndIn = null;
        _shouldCleansePlayers = null;
        _forbiddenDirectionsCount = null;
        _isPositionSafe = null;
        _isDashSafe = null;
        _isFixedDashSafe = null;
        _isBackdashSafe = null;
        _nextDamageIn = null;
        _nextDamageType = null;
        _predictedDamagePlayers = null;
        _nextTankbusterDamagePlayers = null;
        _forbiddenZonesNextActivation = null;
        _forbiddenDirectionsNextActivation = null;
        _hasActiveModule = null;
        _activeModuleName = null;
        _activeModuleType = null;
        _activePresetName = null;
        _aiPresetName = null;
        _addTransientStrategy = null;
        _clearTransientStrategy = null;
        _setTemporaryConfig = null;
        _clearTemporaryConfig = null;
        _getConfig = null;
        _aiEnabled = null;
        _aiMovementPaused = null;
        _aiPresetUnavailable = false;
        _aiStatusIpcUnavailable = false;
        _configApiUnavailable = false;
        _getConfigUnavailable = false;
    }

    private void ResetTimelineCache()
    {
        _aiStatusNextPollAtMs = long.MinValue;
        _cachedAiEnabled = null;
        _cachedAiMovementPaused = null;
        _cachedActivePresetName = null;
        _lastWorldTimelineSampledAtMs = long.MinValue;
        _lastCombatTimelineSampledAtMs = long.MinValue;
        _lastTimelineTerritoryId = null;
        _lastTimelineDutyState = null;
        _cachedTimelineDowntimeIn = null;
        _cachedTimelineDowntimeEndIn = null;
        _cachedTimelineVulnerableIn = null;
        _cachedTimelineVulnerableEndIn = null;
        _cachedHasActiveModule = false;
        _cachedActiveModuleName = null;
        _cachedActiveModuleType = null;
        _cachedActiveModuleTerritoryId = null;
        _lastForbiddenDirInSeconds = null;
        _lastReadHints = default;
        _lastReadSampledAtMs = long.MinValue;
        _lastReadTerritoryId = null;
        _cachedTimelineRaidwide = null;
        _cachedTimelineTankBuster = null;
        _cachedTimelineKnockback = null;
        _hasLoggedHints = false;
        _lastLoggedHint = default;
    }

    private void RecordLastRead(in BossModFrameHints hints, long now, uint? territoryId)
    {
        _lastReadHints = hints;
        _lastReadSampledAtMs = now;
        _lastReadTerritoryId = territoryId;
    }

    private void ObserveHintsForCombatLog(in BossModFrameHints hints)
    {
        if (!CombatLog.IsActive)
            return;

        var fightId = CombatLog.Current?.ActiveFightId;
        if (!string.Equals(_lastHintFightId, fightId, StringComparison.Ordinal))
        {
            _lastHintFightId = fightId;
            _hasLoggedHints = false;
        }

        var world = hints.WorldHints;
        var nextState = new BossModLoggedHintState(
            hints.HoldCasts,
            hints.ForceCancelCast,
            hints.SuppressActions,
            hints.MaxCastTimeMs,
            world.ImminentSpecialMode,
            world.ForbiddenDirectionsActive,
            world.ShouldCleansePlayers,
            world.IsPositionSafe,
            world.IsDashSafe,
            world.IsFixedDashSafe,
            world.IsBackdashSafe,
            hints.RaidwideAtMs.HasValue,
            hints.RaidwideAtMs,
            hints.TankBusterAtMs.HasValue,
            hints.TankBusterAtMs,
            hints.KnockbackAtMs.HasValue,
            hints.KnockbackAtMs,
            world.NextDowntimeInMs.HasValue,
            world.NextVulnerableInMs.HasValue);

        if (!_hasLoggedHints)
        {
            if (!HasAnyNotableHint(in nextState))
                return;
        }
        else if (AreHintStatesEquivalent(in _lastLoggedHint, in nextState))
        {
            return;
        }

        _hasLoggedHints = true;
        _lastLoggedHint = nextState;

        CombatLog.Info(
            CombatLogCategory.Enc,
            "enc.bmr.hint",
            nameof(BossModRebornIpc),
            null,
            CombatLog.Field("holdCasts", hints.HoldCasts),
            CombatLog.Field("forceCancelCast", hints.ForceCancelCast),
            CombatLog.Field("suppressActions", hints.SuppressActions),
            hints.MaxCastTimeMs.HasValue ? CombatLog.Field("maxCastTimeMs", hints.MaxCastTimeMs.Value) : CombatLog.FieldNull("maxCastTimeMs"),
            CombatLog.Field("specialMode", SpecialModeName(world.ImminentSpecialMode)),
            CombatLog.Field("forbiddenDirs", world.ForbiddenDirectionsActive),
            CombatLog.Field("cleansePlayers", world.ShouldCleansePlayers),
            world.IsPositionSafe.HasValue ? CombatLog.Field("posSafe", world.IsPositionSafe.Value) : CombatLog.FieldNull("posSafe"),
            hints.RaidwideAtMs.HasValue ? CombatLog.Field("raidwideAtMs", hints.RaidwideAtMs.Value) : CombatLog.FieldNull("raidwideAtMs"),
            hints.TankBusterAtMs.HasValue ? CombatLog.Field("tankBusterAtMs", hints.TankBusterAtMs.Value) : CombatLog.FieldNull("tankBusterAtMs"),
            hints.KnockbackAtMs.HasValue ? CombatLog.Field("knockbackAtMs", hints.KnockbackAtMs.Value) : CombatLog.FieldNull("knockbackAtMs"),
            world.NextDowntimeInMs.HasValue ? CombatLog.Field("downtimeInMs", world.NextDowntimeInMs.Value) : CombatLog.FieldNull("downtimeInMs"),
            world.NextVulnerableInMs.HasValue ? CombatLog.Field("vulnerableInMs", world.NextVulnerableInMs.Value) : CombatLog.FieldNull("vulnerableInMs"));
    }

    private static bool HasAnyNotableHint(in BossModLoggedHintState state) =>
        state.HoldCasts
        || state.ForceCancelCast
        || state.SuppressActions
        || state.MaxCastTimeMs.HasValue
        || state.SpecialMode != WorldSpecialMode.None
        || state.ForbiddenDirectionsActive
        || state.ShouldCleansePlayers
        || state.IsPositionSafe == false
        || state.IsDashSafe == false
        || state.IsFixedDashSafe == false
        || state.IsBackdashSafe == false
        || state.HasRaidwide
        || state.HasTankBuster
        || state.HasKnockback
        || state.HasDowntime
        || state.HasVulnerable;

    private static bool AreHintStatesEquivalent(in BossModLoggedHintState prev, in BossModLoggedHintState next) =>
        prev.HoldCasts == next.HoldCasts
        && prev.ForceCancelCast == next.ForceCancelCast
        && prev.SuppressActions == next.SuppressActions
        && prev.MaxCastTimeMs == next.MaxCastTimeMs
        && prev.SpecialMode == next.SpecialMode
        && prev.ForbiddenDirectionsActive == next.ForbiddenDirectionsActive
        && prev.ShouldCleansePlayers == next.ShouldCleansePlayers
        && prev.IsPositionSafe == next.IsPositionSafe
        && prev.IsDashSafe == next.IsDashSafe
        && prev.IsFixedDashSafe == next.IsFixedDashSafe
        && prev.IsBackdashSafe == next.IsBackdashSafe
        && prev.HasRaidwide == next.HasRaidwide
        && SameImpactWindow(prev.RaidwideAtMs, next.RaidwideAtMs)
        && prev.HasTankBuster == next.HasTankBuster
        && SameImpactWindow(prev.TankBusterAtMs, next.TankBusterAtMs)
        && prev.HasKnockback == next.HasKnockback
        && SameImpactWindow(prev.KnockbackAtMs, next.KnockbackAtMs)
        && prev.HasDowntime == next.HasDowntime
        && prev.HasVulnerable == next.HasVulnerable;

    private static bool SameImpactWindow(long? a, long? b) =>
        a == b || (a.HasValue && b.HasValue && Math.Abs(a.Value - b.Value) <= 250);

    private static string SpecialModeName(WorldSpecialMode mode) => mode switch
    {
        WorldSpecialMode.Pyretic => "Pyretic",
        WorldSpecialMode.NoMovement => "NoMovement",
        WorldSpecialMode.Freezing => "Freezing",
        _ => "None",
    };

    private readonly record struct BossModLoggedHintState(
        bool HoldCasts,
        bool ForceCancelCast,
        bool SuppressActions,
        long? MaxCastTimeMs,
        WorldSpecialMode SpecialMode,
        bool ForbiddenDirectionsActive,
        bool ShouldCleansePlayers,
        bool? IsPositionSafe,
        bool? IsDashSafe,
        bool? IsFixedDashSafe,
        bool? IsBackdashSafe,
        bool HasRaidwide,
        long? RaidwideAtMs,
        bool HasTankBuster,
        long? TankBusterAtMs,
        bool HasKnockback,
        long? KnockbackAtMs,
        bool HasDowntime,
        bool HasVulnerable);

    private static float? DecaySeconds(float? cachedSeconds, long elapsedMs)
    {
        if (cachedSeconds is not { } value || !float.IsFinite(value) || value <= 0f || value >= long.MaxValue / 1000f)
            return cachedSeconds;
        return value - elapsedMs / 1000f;
    }

    private bool IsLoaded(long nowMs)
    {
        var cached = Volatile.Read(ref _bmrLoadedState);
        if (cached == StateLoaded)
            return true;
        if (cached == StateNotLoaded && nowMs < Volatile.Read(ref _nextLoadedRecheckAtMs))
            return false;

        bool loaded;
        try
        {
            loaded = _plugins.InstalledPlugins?.Any(static plugin => IsBossModPlugin(plugin)) == true;
            Volatile.Write(ref _lastPluginsQueryFailed, 0);
        }
        catch (Exception)
        {
            // 插件列表不可用时按未接入继续处理当前战斗帧，并标记瞬态查询失败。
            Volatile.Write(ref _lastPluginsQueryFailed, 1);
            Volatile.Write(ref _nextLoadedRecheckAtMs, nowMs + NotLoadedRecheckMs);
            Volatile.Write(ref _bmrLoadedState, StateNotLoaded);
            return false;
        }

        // 先发布重查时间，再发布状态，避免其他线程看到未加载状态却读到旧的截止时间。
        Volatile.Write(ref _nextLoadedRecheckAtMs, nowMs + NotLoadedRecheckMs);
        Volatile.Write(ref _bmrLoadedState, loaded ? StateLoaded : StateNotLoaded);
        return loaded;
    }

    private static bool IsBossModPlugin(IExposedPlugin? plugin) =>
        plugin is { IsLoaded: true }
        && (string.Equals(plugin.InternalName, "BossModReborn", StringComparison.OrdinalIgnoreCase)
            || string.Equals(plugin.InternalName, "BossMod", StringComparison.OrdinalIgnoreCase));

    private string ActivePrefix => Volatile.Read(ref _ipcPrefixState) == PrefixReborn ? RebornIpcPrefix : LegacyIpcPrefix;

    private void EnsurePrefixResolved(long nowMs)
    {
        if (Volatile.Read(ref _ipcPrefixState) != PrefixUnknown)
            return;

        if (nowMs > 0)
        {
            var nextProbe = Volatile.Read(ref _nextPrefixProbeAtMs);
            if (nextProbe != long.MinValue && nowMs < nextProbe)
                return;
        }

        if (HasProbeFunction<(int, int)>(RebornIpcPrefix + "ApiVersion")
            || HasProbeFunction<bool>(RebornIpcPrefix + "Movement.IsMoving")
            || HasProbeFunction<bool>(RebornIpcPrefix + "AI.IsEnabled")
            || HasProbeFunction<string, string?>(RebornIpcPrefix + "Config.Get")
            || HasProbeFunction<string, string, string, bool>(RebornIpcPrefix + "Config.SetTemporary")
            || HasProbeFunction<Vector3, bool>(RebornIpcPrefix + "Hints.IsPositionSafe")
            || HasProbeFunction<Vector3, Vector3, bool>(RebornIpcPrefix + "Hints.IsDashSafe")
            || HasProbeFunction<float, bool, bool>(RebornIpcPrefix + "Hints.IsFixedDashSafe")
            || HasProbeFunction<Vector3, float, bool>(RebornIpcPrefix + "Hints.IsBackdashSafe"))
        {
            LockResolvedPrefix(PrefixReborn);
            return;
        }

        if (HasProbeFunction<bool>(LegacyIpcPrefix + "Movement.IsMoving")
            || HasProbeFunction<string?>(LegacyIpcPrefix + "Presets.GetActive")
            || HasProbeFunction<string?>(LegacyIpcPrefix + "AI.GetPreset")
            || HasProbeFunction<string, string?>(LegacyIpcPrefix + "Config.Get")
            || HasProbeFunction<string, string, string, bool>(LegacyIpcPrefix + "Config.SetTemporary")
            || HasProbeFunction<bool>(LegacyIpcPrefix + "HasActiveModule")
            || HasProbeFunction<Vector3, bool>(LegacyIpcPrefix + "Hints.IsPositionSafe")
            || HasProbeFunction<Vector3, Vector3, bool>(LegacyIpcPrefix + "Hints.IsDashSafe")
            || HasProbeFunction<float, bool, bool>(LegacyIpcPrefix + "Hints.IsFixedDashSafe")
            || HasProbeFunction<Vector3, float, bool>(LegacyIpcPrefix + "Hints.IsBackdashSafe"))
        {
            LockResolvedPrefix(PrefixLegacy);
            return;
        }

        if (nowMs > 0)
            Volatile.Write(ref _nextPrefixProbeAtMs, nowMs + PrefixProbeIntervalMs);
    }

    private void LockResolvedPrefix(int resolvedState)
    {
        ClearSubscribers();
        Volatile.Write(ref _unavailableChannels, 0);
        Volatile.Write(ref _nextPrefixProbeAtMs, long.MinValue);
        Volatile.Write(ref _ipcPrefixState, resolvedState);
    }

    private bool HasProbeFunction<TRet>(string channel)
    {
        try
        {
            return _plugins.GetIpcSubscriber<TRet>(channel) is { HasFunction: true };
        }
        catch (Exception)
        {
            return false;
        }
    }

    private bool HasProbeFunction<T1, TRet>(string channel)
    {
        try
        {
            return _plugins.GetIpcSubscriber<T1, TRet>(channel) is { HasFunction: true };
        }
        catch (Exception)
        {
            return false;
        }
    }

    private bool HasProbeFunction<T1, T2, TRet>(string channel)
    {
        try
        {
            return _plugins.GetIpcSubscriber<T1, T2, TRet>(channel) is { HasFunction: true };
        }
        catch (Exception)
        {
            return false;
        }
    }

    private bool HasProbeFunction<T1, T2, T3, TRet>(string channel)
    {
        try
        {
            return _plugins.GetIpcSubscriber<T1, T2, T3, TRet>(channel) is { HasFunction: true };
        }
        catch (Exception)
        {
            return false;
        }
    }

    private ICallGateSubscriber<T>? ResolveSubscriber<T>(string channelSuffix, int channelIndex)
    {
        var mask = 1ul << channelIndex;
        var state = Volatile.Read(ref _ipcPrefixState);
        if (state == PrefixReborn)
        {
            try
            {
                return _plugins.GetIpcSubscriber<T>(RebornIpcPrefix + channelSuffix);
            }
            catch (Exception)
            {
                Volatile.Write(ref _unavailableChannels, Volatile.Read(ref _unavailableChannels) | mask);
                return null;
            }
        }

        if (state == PrefixLegacy)
        {
            try
            {
                return _plugins.GetIpcSubscriber<T>(LegacyIpcPrefix + channelSuffix);
            }
            catch (Exception)
            {
                Volatile.Write(ref _unavailableChannels, Volatile.Read(ref _unavailableChannels) | mask);
                return null;
            }
        }

        var rebornThrew = false;
        try
        {
            var reborn = _plugins.GetIpcSubscriber<T>(RebornIpcPrefix + channelSuffix);
            if (reborn is { HasFunction: true })
            {
                Volatile.Write(ref _nextPrefixProbeAtMs, long.MinValue);
                Volatile.Write(ref _ipcPrefixState, PrefixReborn);
                return reborn;
            }
        }
        catch (Exception)
        {
            rebornThrew = true;
        }

        var legacyThrew = false;
        try
        {
            var legacy = _plugins.GetIpcSubscriber<T>(LegacyIpcPrefix + channelSuffix);
            if (legacy is { HasFunction: true })
            {
                Volatile.Write(ref _nextPrefixProbeAtMs, long.MinValue);
                Volatile.Write(ref _ipcPrefixState, PrefixLegacy);
                return legacy;
            }
        }
        catch (Exception)
        {
            legacyThrew = true;
        }

        if (rebornThrew && legacyThrew)
            Volatile.Write(ref _unavailableChannels, Volatile.Read(ref _unavailableChannels) | mask);

        return null;
    }

    private ICallGateSubscriber<TArg, T>? ResolveSubscriber<TArg, T>(string channelSuffix, int channelIndex)
    {
        var mask = 1ul << channelIndex;
        var state = Volatile.Read(ref _ipcPrefixState);
        if (state == PrefixReborn)
        {
            try
            {
                return _plugins.GetIpcSubscriber<TArg, T>(RebornIpcPrefix + channelSuffix);
            }
            catch (Exception)
            {
                Volatile.Write(ref _unavailableChannels, Volatile.Read(ref _unavailableChannels) | mask);
                return null;
            }
        }

        if (state == PrefixLegacy)
        {
            try
            {
                return _plugins.GetIpcSubscriber<TArg, T>(LegacyIpcPrefix + channelSuffix);
            }
            catch (Exception)
            {
                Volatile.Write(ref _unavailableChannels, Volatile.Read(ref _unavailableChannels) | mask);
                return null;
            }
        }

        var rebornThrew = false;
        try
        {
            var reborn = _plugins.GetIpcSubscriber<TArg, T>(RebornIpcPrefix + channelSuffix);
            if (reborn is { HasFunction: true })
            {
                Volatile.Write(ref _nextPrefixProbeAtMs, long.MinValue);
                Volatile.Write(ref _ipcPrefixState, PrefixReborn);
                return reborn;
            }
        }
        catch (Exception)
        {
            rebornThrew = true;
        }

        var legacyThrew = false;
        try
        {
            var legacy = _plugins.GetIpcSubscriber<TArg, T>(LegacyIpcPrefix + channelSuffix);
            if (legacy is { HasFunction: true })
            {
                Volatile.Write(ref _nextPrefixProbeAtMs, long.MinValue);
                Volatile.Write(ref _ipcPrefixState, PrefixLegacy);
                return legacy;
            }
        }
        catch (Exception)
        {
            legacyThrew = true;
        }

        if (rebornThrew && legacyThrew)
            Volatile.Write(ref _unavailableChannels, Volatile.Read(ref _unavailableChannels) | mask);

        return null;
    }

    private ICallGateSubscriber<TArg1, TArg2, T>? ResolveSubscriber<TArg1, TArg2, T>(string channelSuffix, int channelIndex)
    {
        var mask = 1ul << channelIndex;
        var state = Volatile.Read(ref _ipcPrefixState);
        if (state == PrefixReborn)
        {
            try
            {
                return _plugins.GetIpcSubscriber<TArg1, TArg2, T>(RebornIpcPrefix + channelSuffix);
            }
            catch (Exception)
            {
                Volatile.Write(ref _unavailableChannels, Volatile.Read(ref _unavailableChannels) | mask);
                return null;
            }
        }

        if (state == PrefixLegacy)
        {
            try
            {
                return _plugins.GetIpcSubscriber<TArg1, TArg2, T>(LegacyIpcPrefix + channelSuffix);
            }
            catch (Exception)
            {
                Volatile.Write(ref _unavailableChannels, Volatile.Read(ref _unavailableChannels) | mask);
                return null;
            }
        }

        var rebornThrew = false;
        try
        {
            var reborn = _plugins.GetIpcSubscriber<TArg1, TArg2, T>(RebornIpcPrefix + channelSuffix);
            if (reborn is { HasFunction: true })
            {
                Volatile.Write(ref _nextPrefixProbeAtMs, long.MinValue);
                Volatile.Write(ref _ipcPrefixState, PrefixReborn);
                return reborn;
            }
        }
        catch (Exception)
        {
            rebornThrew = true;
        }

        var legacyThrew = false;
        try
        {
            var legacy = _plugins.GetIpcSubscriber<TArg1, TArg2, T>(LegacyIpcPrefix + channelSuffix);
            if (legacy is { HasFunction: true })
            {
                Volatile.Write(ref _nextPrefixProbeAtMs, long.MinValue);
                Volatile.Write(ref _ipcPrefixState, PrefixLegacy);
                return legacy;
            }
        }
        catch (Exception)
        {
            legacyThrew = true;
        }

        if (rebornThrew && legacyThrew)
            Volatile.Write(ref _unavailableChannels, Volatile.Read(ref _unavailableChannels) | mask);

        return null;
    }

    private bool HasChannelFunction<T>(ref ICallGateSubscriber<T>? subscriber, string channelSuffix, int channelIndex) where T : struct
    {
        if (subscriber is not null)
        {
            try
            {
                return subscriber.HasFunction;
            }
            catch (Exception)
            {
                return false;
            }
        }

        var mask = 1ul << channelIndex;
        if ((Volatile.Read(ref _unavailableChannels) & mask) != 0)
            return false;

        subscriber = ResolveSubscriber<T>(channelSuffix, channelIndex);
        if (subscriber is null)
            return false;

        try
        {
            return subscriber.HasFunction;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private T? Read<T>(ref ICallGateSubscriber<T>? subscriber, string channelSuffix, int channelIndex) where T : struct
    {
        if (subscriber is null)
        {
            var mask = 1ul << channelIndex;
            if ((Volatile.Read(ref _unavailableChannels) & mask) != 0)
                return null;

            subscriber = ResolveSubscriber<T>(channelSuffix, channelIndex);
            if (subscriber is null)
                return null;
        }

        try
        {
            return subscriber.HasFunction ? subscriber.InvokeFunc() : null;
        }
        catch (Exception)
        {
            // 插件重载、缺接口或外部回调失败时丢弃该提示。
            return null;
        }
    }

    private T? ReadRef<T>(ref ICallGateSubscriber<T?>? subscriber, string channelSuffix, int channelIndex) where T : class
    {
        if (subscriber is null)
        {
            var mask = 1ul << channelIndex;
            if ((Volatile.Read(ref _unavailableChannels) & mask) != 0)
                return null;

            subscriber = ResolveSubscriber<T?>(channelSuffix, channelIndex);
            if (subscriber is null)
                return null;
        }

        try
        {
            return subscriber.HasFunction ? subscriber.InvokeFunc() : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private T? Read<TArg, T>(ref ICallGateSubscriber<TArg, T>? subscriber, string channelSuffix, TArg arg, int channelIndex) where T : struct
    {
        if (subscriber is null)
        {
            var mask = 1ul << channelIndex;
            if ((Volatile.Read(ref _unavailableChannels) & mask) != 0)
                return null;

            subscriber = ResolveSubscriber<TArg, T>(channelSuffix, channelIndex);
            if (subscriber is null)
                return null;
        }

        try
        {
            return subscriber.HasFunction ? subscriber.InvokeFunc(arg) : null;
        }
        catch (Exception)
        {
            // 插件重载、缺接口或外部回调失败时丢弃该提示。
            return null;
        }
    }

    private T? Read<TArg1, TArg2, T>(ref ICallGateSubscriber<TArg1, TArg2, T>? subscriber, string channelSuffix, TArg1 arg1, TArg2 arg2, int channelIndex) where T : struct
    {
        if (subscriber is null)
        {
            var mask = 1ul << channelIndex;
            if ((Volatile.Read(ref _unavailableChannels) & mask) != 0)
                return null;

            subscriber = ResolveSubscriber<TArg1, TArg2, T>(channelSuffix, channelIndex);
            if (subscriber is null)
                return null;
        }

        try
        {
            return subscriber.HasFunction ? subscriber.InvokeFunc(arg1, arg2) : null;
        }
        catch (Exception)
        {
            // 插件重载、缺接口或外部回调失败时丢弃该提示。
            return null;
        }
    }

    private static bool TryFindCurrentTarget(in CombatFrame frame, out EntitySnapshot entity)
    {
        if (frame.CurrentTarget.ObjectId is { } targetId && targetId != 0
            && FrameQuery.TryFindEntity(in frame, targetId, out entity))
        {
            return true;
        }

        entity = default;
        return false;
    }

    private static bool TryResolveTargetPosition(in CombatFrame frame, ResolvedActionTarget target, EntitySnapshot? liveTarget, out Vector3 targetPos, out float hitboxRadius)
    {
        if (liveTarget is { PositionYalms: { } livePos })
        {
            targetPos = livePos;
            hitboxRadius = liveTarget.Value.HitboxRadiusYalms ?? 0f;
            return true;
        }

        var targetId = target.Kind == ResolvedActionTargetKind.ObjectId ? target.ObjectId : 0UL;
        if (targetId != 0 && FrameQuery.TryFindEntity(in frame, targetId, out var entity) && entity.PositionYalms is { } framePos)
        {
            targetPos = framePos;
            hitboxRadius = entity.HitboxRadiusYalms ?? 0f;
            return true;
        }

        targetPos = default;
        hitboxRadius = 0f;
        return false;
    }

    private bool IsGazeBlockingDirectionalDash(in CombatFrame frame) =>
        frame.WorldHints.ForbiddenDirectionsActive
        && _lastForbiddenDirInSeconds is { } dirSec
        && float.IsFinite(dirSec)
        && dirSec <= GazeDashBlockLeadSeconds;

    private static long? MinNullable(long? first, long? second) => (first, second) switch
    {
        (null, _) => second,
        (_, null) => first,
        ({ } a, { } b) => Math.Min(a, b)
    };

    private static float? MinPositiveFinite(float? first, float? second)
    {
        var validFirst = first is { } a && float.IsFinite(a) && a > 0f && a < long.MaxValue / 1000f;
        var validSecond = second is { } b && float.IsFinite(b) && b > 0f && b < long.MaxValue / 1000f;
        return (validFirst, validSecond) switch
        {
            (true, true) => Math.Min(first!.Value, second!.Value),
            (true, false) => first,
            (false, true) => second,
            _ => first
        };
    }

    private static long? RemainingFromImpact(long? impactAtMs, long nowMs) =>
        impactAtMs is { } at && at >= nowMs ? at - nowMs : null;

    private static long? NormalizeSecondsToMs(float? seconds)
    {
        if (seconds is not { } value || !float.IsFinite(value) || value <= 0f || value >= long.MaxValue / 1000f)
            return null;
        var ms = Math.Round(value * 1000d);
        return ms >= long.MaxValue ? null : (long)ms;
    }

    /// <summary>
    /// 将 BossModReborn (<c>PartyState</c>) 槽位掩码重映射到 <c>frame.Party</c> 坐标系（bit = <c>member.Slot - 1</c>）。
    /// 优先使用反射读取的 BMR <c>WorldState.Party</c> 实体 ID 表精确对齐；无反射表时按 BMR 固定本地玩家在 bit 0、
    /// 其余队友按入队顺序排在 bit 1..N 的确定性规则重映射。
    /// </summary>
    internal static ulong RemapPartyMaskToFrame(
        ulong bmrMask,
        in CombatFrame frame,
        ReadOnlySpan<ulong> bmrSlotEntityIds = default)
    {
        if (bmrMask == 0UL || frame.Party.IsEmpty)
            return bmrMask;

        var party = frame.Party.Span;
        var hasNonZeroReflectionSlot = false;
        for (var i = 0; i < bmrSlotEntityIds.Length; i++)
        {
            if (bmrSlotEntityIds[i] != 0UL)
            {
                hasNonZeroReflectionSlot = true;
                break;
            }
        }

        if (hasNonZeroReflectionSlot)
        {
            var remapped = 0UL;
            var limit = Math.Min(64, bmrSlotEntityIds.Length);
            for (var bit = 0; bit < limit; bit++)
            {
                if (((bmrMask >> bit) & 1UL) == 0UL)
                    continue;
                var entityId = bmrSlotEntityIds[bit];
                if (entityId == 0UL)
                    continue;

                var found = false;
                for (var i = 0; i < party.Length; i++)
                {
                    ref readonly var member = ref party[i];
                    if (member.ObjectId != entityId)
                        continue;
                    found = true;
                    if (member.Slot is >= 1 and <= 64)
                        remapped |= 1UL << (member.Slot - 1);
                    break;
                }

                if (!found && entityId == frame.Player.ObjectId)
                    remapped |= 1UL;
            }
            return remapped;
        }

        var selfId = frame.Player.ObjectId;
        if (selfId == 0UL)
            return bmrMask;

        byte selfSlot = 0;
        for (var i = 0; i < party.Length; i++)
        {
            if (party[i].ObjectId == selfId)
            {
                selfSlot = party[i].Slot;
                break;
            }
        }

        if (selfSlot == 0 || selfSlot == 1)
            return bmrMask;

        var mapped = 0UL;
        if (selfSlot <= 64 && (bmrMask & 1UL) != 0UL)
            mapped |= 1UL << (selfSlot - 1);

        var bmrSlot = 1;
        for (var i = 0; i < party.Length && bmrSlot < 64; i++)
        {
            ref readonly var member = ref party[i];
            if (member.ObjectId == 0UL || member.ObjectId == selfId)
                continue;
            if (((bmrMask >> bmrSlot) & 1UL) != 0UL && member.Slot is >= 1 and <= 64)
                mapped |= 1UL << (member.Slot - 1);
            bmrSlot++;
        }

        return mapped;
    }

    private static long Normalize(float? seconds, long leadMs) =>
        seconds is > 0 && seconds.Value <= leadMs / 1000f
            ? (long)Math.Round(seconds.Value * 1000d)
            : long.MaxValue;

    private static long? ImpactAt(long now, float? timeline, float? prediction, long leadMs)
    {
        var remaining = Math.Min(Normalize(timeline, leadMs), Normalize(prediction, leadMs));
        return remaining == long.MaxValue ? null : now + remaining;
    }
}
