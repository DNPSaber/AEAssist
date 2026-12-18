using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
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
    ulong ShouldCleanseMask = 0);

// 在当前副本帧读取 BMR 提示；高频提示每帧实时读取，低频 Timeline.* 通道在短窗内按经过时间线性递减节流。
internal sealed class BossModRebornIpc : IDisposable
{
    private const long TimelineThrottleMs = 50;
    private const int StateUnknown = 0;
    private const int StateNotLoaded = 1;
    private const int StateLoaded = 2;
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
    // 与 BMR 默认热病保护阈值（1.0s）对齐；<= 0 表示机制已生效，同样需持续停手。
    internal const float PyreticSuppressLeadSeconds = 1f;
    internal const long KnockbackLeadMs = 3_000;

    private readonly IDalamudPluginInterface _plugins;
    private int _bmrLoadedState;
    private uint _unavailableChannels;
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
    private long _lastWorldTimelineSampledAtMs = long.MinValue;
    private uint? _lastTimelineTerritoryId;
    private DutyState? _lastTimelineDutyState;
    private float? _cachedTimelineDowntimeIn;
    private float? _cachedTimelineDowntimeEndIn;
    private float? _cachedTimelineVulnerableIn;
    private float? _cachedTimelineVulnerableEndIn;
    private long _lastCombatTimelineSampledAtMs = long.MinValue;
    private float? _cachedTimelineRaidwide;
    private float? _cachedTimelineTankBuster;
    private float? _cachedTimelineKnockback;
    private string? _unavailableLoggedFightId;
    private string? _lastHintFightId;
    private bool _hasLoggedHints;
    private BossModLoggedHintState _lastLoggedHint;

    public BossModRebornIpc(IDalamudPluginInterface plugins)
    {
        _plugins = plugins;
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

    public BossModFrameHints Read(in CombatFrame frame, IReadOnlySet<uint>? skipDashSafetyActionIds = null)
    {
        if (_disposed || frame.Encounter is not { DutyState: DutyState.InProgress, IsPvp: false })
        {
            ResetTimelineCache();
            return default;
        }

        if (!IsLoaded())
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

        var now = frame.Header.SampledAtMs;
        var territoryId = frame.Encounter.TerritoryId;
        var dutyState = frame.Encounter.DutyState;
        var sameScope = territoryId == _lastTimelineTerritoryId && dutyState == _lastTimelineDutyState;

        var holdCasts = Read(ref _movement, "BossMod.Movement.IsMoving", ChannelMovement) == true;
        var forceCancelCast = Read(ref _forceCancelCast, "BossMod.Hints.ForceCancelCastMechanic", ChannelForceCancelCast) == true
            || Read(ref _forceCancelCastAi, "BossMod.Hints.ForceCancelCastMechanicAI", ChannelForceCancelCastAi) == true;
        var specialModeType = Read(ref _specialModeType, "BossMod.Hints.SpecialModeType", ChannelSpecialModeType);
        var specialModeIn = Read(ref _specialModeIn, "BossMod.Hints.SpecialModeIn", ChannelSpecialModeIn);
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
        var suppressActions = imminentSpecialMode is WorldSpecialMode.Pyretic or WorldSpecialMode.Freezing;
        var castTime = Read(ref _maxCastTime, "BossMod.Hints.MaxCastTime", ChannelMaxCastTime) * 1000f;
        // float.MaxValue 表示不限制，0 表示只允许瞬发。向下取整，避免放行超过时限的读条。
        long? maxCastTimeMs = castTime is >= 0 and < long.MaxValue
            ? (long)MathF.Floor(castTime.Value)
            : null;
        float? rawDowntimeIn;
        float? rawDowntimeEndIn;
        float? rawVulnerableIn;
        float? rawVulnerableEndIn;
        if (sameScope && _lastWorldTimelineSampledAtMs != long.MinValue
            && now > _lastWorldTimelineSampledAtMs && now - _lastWorldTimelineSampledAtMs < TimelineThrottleMs)
        {
            var elapsedMs = now - _lastWorldTimelineSampledAtMs;
            rawDowntimeIn = DecaySeconds(_cachedTimelineDowntimeIn, elapsedMs);
            rawDowntimeEndIn = DecaySeconds(_cachedTimelineDowntimeEndIn, elapsedMs);
            rawVulnerableIn = DecaySeconds(_cachedTimelineVulnerableIn, elapsedMs);
            rawVulnerableEndIn = DecaySeconds(_cachedTimelineVulnerableEndIn, elapsedMs);
        }
        else
        {
            rawDowntimeIn = Read(ref _timelineDowntimeIn, "BossMod.Timeline.NextDowntimeIn", ChannelTimelineDowntimeIn);
            rawDowntimeEndIn = Read(ref _timelineDowntimeEndIn, "BossMod.Timeline.NextDowntimeEndIn", ChannelTimelineDowntimeEndIn);
            rawVulnerableIn = Read(ref _timelineVulnerableIn, "BossMod.Timeline.NextVulnerableIn", ChannelTimelineVulnerableIn);
            rawVulnerableEndIn = Read(ref _timelineVulnerableEndIn, "BossMod.Timeline.NextVulnerableEndIn", ChannelTimelineVulnerableEndIn);
            _cachedTimelineDowntimeIn = rawDowntimeIn;
            _cachedTimelineDowntimeEndIn = rawDowntimeEndIn;
            _cachedTimelineVulnerableIn = rawVulnerableIn;
            _cachedTimelineVulnerableEndIn = rawVulnerableEndIn;
            _lastWorldTimelineSampledAtMs = now;
            _lastTimelineTerritoryId = territoryId;
            _lastTimelineDutyState = dutyState;
        }
        var nextDowntimeInMs = NormalizeSecondsToMs(rawDowntimeIn);
        var nextDowntimeEndInMs = NormalizeSecondsToMs(rawDowntimeEndIn);
        var nextVulnerableInMs = NormalizeSecondsToMs(rawVulnerableIn);
        var nextVulnerableEndInMs = NormalizeSecondsToMs(rawVulnerableEndIn);
        var shouldCleanseMask = Read(ref _shouldCleansePlayers, "BossMod.Hints.ShouldCleansePlayers", ChannelShouldCleansePlayers) ?? 0UL;
        var shouldCleansePlayers = shouldCleanseMask != 0UL;
        var forbiddenDirectionsActive = Read(ref _forbiddenDirectionsCount, "BossMod.Hints.ForbiddenDirectionsCount", ChannelForbiddenDirectionsCount) > 0;
        var isPositionSafe = frame.Player.PositionYalms is { } playerPos
            ? Read(ref _isPositionSafe, "BossMod.Hints.IsPositionSafe", playerPos, ChannelIsPositionSafe)
            : null;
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

            if (hasCurrentTarget && !MovementActionCatalog.AreAllJobActionsSkipped(jobId, MovementActionKind.TargetDash, skipDashSafetyActionIds))
            {
                var dashDest = MovementActionCatalog.ComputeTargetDashDestination(
                    safePlayerPos, targetPos, currentTarget.HitboxRadiusYalms ?? 0f);
                isDashSafe = Read(ref _isDashSafe, "BossMod.Hints.IsDashSafe", safePlayerPos, dashDest, ChannelIsDashSafe);
            }

            if (!MovementActionCatalog.AreAllJobActionsSkipped(jobId, MovementActionKind.FixedDash, skipDashSafetyActionIds)
                && MovementActionCatalog.TryGetDefaultFixedDash(jobId, out var fixedRange, out var fixedBackwards))
            {
                isFixedDashSafe = Read(ref _isFixedDashSafe, "BossMod.Hints.IsFixedDashSafe", fixedRange, fixedBackwards, ChannelIsFixedDashSafe);
            }

            if (hasCurrentTarget
                && jobId is null or JobId.RedMage or JobId.Samurai or JobId.Bard
                && !MovementActionCatalog.AreAllJobActionsSkipped(jobId, MovementActionKind.BackdashFromTarget, skipDashSafetyActionIds))
            {
                isBackdashSafe = Read(
                    ref _isBackdashSafe,
                    "BossMod.Hints.IsBackdashSafe",
                    targetPos,
                    MovementActionCatalog.DefaultBackdashRange(jobId),
                    ChannelIsBackdashSafe);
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
            var idleHints = new BossModFrameHints(null, holdCasts, null, maxCastTimeMs, forceCancelCast, suppressActions, null, worldHints, shouldCleanseMask);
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
            rawTimelineRaidwide = Read(ref _timelineRaidwide, "BossMod.Timeline.NextRaidwideIn", ChannelTimelineRaidwide);
            rawTimelineTankBuster = Read(ref _timelineTankBuster, "BossMod.Timeline.NextTankbusterIn", ChannelTimelineTankBuster);
            rawTimelineKnockback = Read(ref _timelineKnockback, "BossMod.Timeline.NextKnockbackIn", ChannelTimelineKnockback);
            _cachedTimelineRaidwide = rawTimelineRaidwide;
            _cachedTimelineTankBuster = rawTimelineTankBuster;
            _cachedTimelineKnockback = rawTimelineKnockback;
            _lastCombatTimelineSampledAtMs = now;
        }
        var raidwide = ImpactAt(now, rawTimelineRaidwide,
            Read(ref _predictedRaidwide, "BossMod.Hints.NextRaidwideDamageIn", ChannelPredictedRaidwide), IncomingDamageMitigation.LeadMs);
        var tankBuster = ImpactAt(now, rawTimelineTankBuster,
            Read(ref _predictedTankBuster, "BossMod.Hints.NextTankbusterDamageIn", ChannelPredictedTankBuster), IncomingDamageMitigation.TankBusterLeadMs);
        var knockback = ImpactAt(now, rawTimelineKnockback,
            Read(ref _predictedKnockback, "BossMod.Hints.NextKnockbackIn", ChannelPredictedKnockback), KnockbackLeadMs);
        var activeHints = new BossModFrameHints(raidwide, holdCasts, tankBuster, maxCastTimeMs, forceCancelCast, suppressActions, knockback, worldHints, shouldCleanseMask);
        ObserveHintsForCombatLog(in activeHints);
        return activeHints;
    }

    internal bool IsPositionSafe(in CombatFrame frame, Vector3 destination)
    {
        if (_disposed || frame.Encounter is not { DutyState: DutyState.InProgress, IsPvp: false } || !IsLoaded())
            return true;

        return Read(ref _isPositionSafe, "BossMod.Hints.IsPositionSafe", destination, ChannelIsPositionSafe) ?? true;
    }

    internal bool IsDashSafe(in CombatFrame frame, Vector3 from, Vector3 to)
    {
        if (_disposed || frame.Encounter is not { DutyState: DutyState.InProgress, IsPvp: false } || !IsLoaded())
            return true;

        if (frame.WorldHints.ImminentSpecialMode == WorldSpecialMode.NoMovement)
            return false;

        return Read(ref _isDashSafe, "BossMod.Hints.IsDashSafe", from, to, ChannelIsDashSafe) ?? true;
    }

    internal bool IsFixedDashSafe(in CombatFrame frame, float range, bool backwards)
    {
        if (_disposed || frame.Encounter is not { DutyState: DutyState.InProgress, IsPvp: false } || !IsLoaded())
            return true;

        if (frame.WorldHints.ImminentSpecialMode == WorldSpecialMode.NoMovement)
            return false;

        return Read(ref _isFixedDashSafe, "BossMod.Hints.IsFixedDashSafe", range, backwards, ChannelIsFixedDashSafe) ?? true;
    }

    internal bool IsBackdashSafe(in CombatFrame frame, Vector3 enemyPos, float range)
    {
        if (_disposed || frame.Encounter is not { DutyState: DutyState.InProgress, IsPvp: false } || !IsLoaded())
            return true;

        if (frame.WorldHints.ImminentSpecialMode == WorldSpecialMode.NoMovement)
            return false;

        return Read(ref _isBackdashSafe, "BossMod.Hints.IsBackdashSafe", enemyPos, range, ChannelIsBackdashSafe) ?? true;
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
            || !IsLoaded())
        {
            return true;
        }

        if (frame.WorldHints.ImminentSpecialMode == WorldSpecialMode.NoMovement)
            return false;

        switch (spec.Kind)
        {
            case MovementActionKind.TargetDash:
                if (frame.Player.PositionYalms is { } playerPos
                    && TryResolveTargetPosition(in frame, target, liveTarget, out var dashTargetPos, out var hitbox))
                {
                    var dest = MovementActionCatalog.ComputeTargetDashDestination(playerPos, dashTargetPos, hitbox);
                    return IsDashSafe(in frame, playerPos, dest);
                }
                return true;

            case MovementActionKind.BackdashFromTarget:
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

    public void Dispose()
    {
        if (_disposed)
            return;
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
        Volatile.Write(ref _bmrLoadedState, StateUnknown);
        Volatile.Write(ref _unavailableChannels, 0);
        ResetTimelineCache();
    }

    private void OnActivePluginsChanged(IActivePluginsChangedEventArgs _)
    {
        Volatile.Write(ref _bmrLoadedState, StateUnknown);
        Volatile.Write(ref _unavailableChannels, 0);
        ResetTimelineCache();
    }

    private void ResetTimelineCache()
    {
        _lastWorldTimelineSampledAtMs = long.MinValue;
        _lastCombatTimelineSampledAtMs = long.MinValue;
        _lastTimelineTerritoryId = null;
        _lastTimelineDutyState = null;
        _cachedTimelineDowntimeIn = null;
        _cachedTimelineDowntimeEndIn = null;
        _cachedTimelineVulnerableIn = null;
        _cachedTimelineVulnerableEndIn = null;
        _cachedTimelineRaidwide = null;
        _cachedTimelineTankBuster = null;
        _cachedTimelineKnockback = null;
        _hasLoggedHints = false;
        _lastLoggedHint = default;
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

    private bool IsLoaded()
    {
        var cached = Volatile.Read(ref _bmrLoadedState);
        if (cached != StateUnknown)
            return cached == StateLoaded;

        bool loaded;
        try
        {
            loaded = _plugins.InstalledPlugins?.Any(static plugin => plugin is { IsLoaded: true, InternalName: "BossModReborn" }) == true;
        }
        catch (Exception)
        {
            // 插件列表不可用时按未接入继续处理当前战斗帧。
            Volatile.Write(ref _bmrLoadedState, StateNotLoaded);
            return false;
        }

        Volatile.Write(ref _bmrLoadedState, loaded ? StateLoaded : StateNotLoaded);
        return loaded;
    }

    private T? Read<T>(ref ICallGateSubscriber<T>? subscriber, string channel, int channelIndex) where T : struct
    {
        var mask = 1u << channelIndex;
        if ((Volatile.Read(ref _unavailableChannels) & mask) != 0)
            return null;

        if (subscriber is null)
        {
            try
            {
                subscriber = _plugins.GetIpcSubscriber<T>(channel);
            }
            catch (Exception)
            {
                // 通道缺失或签名不匹配时记住直至插件变化，避免稳态帧反复抛异常造成堆分配。
                Volatile.Write(ref _unavailableChannels, Volatile.Read(ref _unavailableChannels) | mask);
                return null;
            }
        }

        try
        {
            return subscriber is { HasFunction: true } ? subscriber.InvokeFunc() : null;
        }
        catch (Exception)
        {
            // 插件重载、缺接口或外部回调失败时丢弃该提示。
            return null;
        }
    }

    private T? Read<TArg, T>(ref ICallGateSubscriber<TArg, T>? subscriber, string channel, TArg arg, int channelIndex) where T : struct
    {
        var mask = 1u << channelIndex;
        if ((Volatile.Read(ref _unavailableChannels) & mask) != 0)
            return null;

        if (subscriber is null)
        {
            try
            {
                subscriber = _plugins.GetIpcSubscriber<TArg, T>(channel);
            }
            catch (Exception)
            {
                Volatile.Write(ref _unavailableChannels, Volatile.Read(ref _unavailableChannels) | mask);
                return null;
            }
        }

        try
        {
            return subscriber is { HasFunction: true } ? subscriber.InvokeFunc(arg) : null;
        }
        catch (Exception)
        {
            // 插件重载、缺接口或外部回调失败时丢弃该提示。
            return null;
        }
    }

    private T? Read<TArg1, TArg2, T>(ref ICallGateSubscriber<TArg1, TArg2, T>? subscriber, string channel, TArg1 arg1, TArg2 arg2, int channelIndex) where T : struct
    {
        var mask = 1u << channelIndex;
        if ((Volatile.Read(ref _unavailableChannels) & mask) != 0)
            return null;

        if (subscriber is null)
        {
            try
            {
                subscriber = _plugins.GetIpcSubscriber<TArg1, TArg2, T>(channel);
            }
            catch (Exception)
            {
                Volatile.Write(ref _unavailableChannels, Volatile.Read(ref _unavailableChannels) | mask);
                return null;
            }
        }

        try
        {
            return subscriber is { HasFunction: true } ? subscriber.InvokeFunc(arg1, arg2) : null;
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

    private static long? NormalizeSecondsToMs(float? seconds)
    {
        if (seconds is not { } value || !float.IsFinite(value) || value <= 0f || value >= long.MaxValue / 1000f)
            return null;
        var ms = Math.Round(value * 1000d);
        return ms >= long.MaxValue ? null : (long)ms;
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
