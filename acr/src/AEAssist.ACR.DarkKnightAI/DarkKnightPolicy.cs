using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.DarkKnight;
using static AEAssist4.Jobs.DarkKnight.DarkKnightActions;
using static AEAssist4.Jobs.DarkKnight.DarkKnightJobFacts;

namespace AEAssist.ACR.DarkKnightAI;

/// <summary>按游戏连击、实际范围命中数、暗血、魔力与暗黑时长构建暗黑骑士轻量帧上下文并调度分层优先级链（单帧缓存怪群、团辅与近战目标统计）。</summary>
internal sealed class DarkKnightPolicy
{
    internal const long ProcMarginMs = 250;
    internal const long DarksideRefreshThresholdMs = 5_000;
    internal const uint MpCapReserveThreshold = 8_800;

    internal static readonly PartyBurstOptions BurstOptions = new(
        ExpectedBuffStartMs: 5_000,
        CarryHorizonMs: 15_000,
        AllowNullBossInHighEndDuty: true);

    internal static readonly TankEnmitySpec EnmitySpec = new(
        JobId.DarkKnight,
        MinLevel,
        MaxLevel,
        DarkKnightSettings.AutoPull,
        HardSlash,
        Unmend,
        UnmendLevel,
        Unleash,
        StalwartSoul,
        Provoke,
        MeleeRange,
        RangedReach,
        ProvokeRange,
        CircleRadius,
        static (entry, id) => Accepts(in entry, id));

    private FrameSliceMemo<EntitySnapshot, (int Hits, bool PreferAreaSpenders)> _nearbyMemo;
    private FrameSliceMemo<EntitySnapshot, DungeonPackMetrics> _packMemo;
    private FrameSliceMemo<StatusSnapshot, long> _raidMemo;
    private BurstAnchorTracker _burstAnchor;
    private bool _hasAnchoredBurst;
    private long _lastOutOfMeleeObservedAtMs = -1;
    private long _outOfMeleeDurationMs;

    internal long OutOfMeleeDurationMs => _outOfMeleeDurationMs;

    /// <summary>重置单帧切片缓存与跨帧爆发锚点。</summary>
    public void Reset()
    {
        _nearbyMemo.Reset();
        _packMemo.Reset();
        _raidMemo.Reset();
        _burstAnchor.Reset();
        _hasAnchoredBurst = false;
        _lastOutOfMeleeObservedAtMs = -1;
        _outOfMeleeDurationMs = 0;
    }

    /// <summary>在每帧更新时观测战斗起止、团队爆发与时间轴允许爆发窗。</summary>
    public void Observe(ICombatFrame frame, AcrTimelineView? timeline = null)
    {
        if (frame.Encounter.InCombat != true)
        {
            _hasAnchoredBurst = false;
            _lastOutOfMeleeObservedAtMs = -1;
            _outOfMeleeDurationMs = 0;
            _burstAnchor.Observe(frame, false);
            return;
        }

        var target = AttackTarget(frame);
        var nowMs = frame.Header.SampledAtMs;
        if (target is { } enemy && FrameQuery.HitboxDistanceYalms(frame.Player, enemy) is > MeleeRange)
        {
            if (_lastOutOfMeleeObservedAtMs >= 0 && nowMs > _lastOutOfMeleeObservedAtMs)
                _outOfMeleeDurationMs += nowMs - _lastOutOfMeleeObservedAtMs;
            _lastOutOfMeleeObservedAtMs = nowMs;
        }
        else
        {
            _lastOutOfMeleeObservedAtMs = -1;
            _outOfMeleeDurationMs = 0;
        }
        var timelineNowMs = TimelineNowMs(frame);
        var raidBuffActive = RaidBuffQuery.ActiveRemainingMs(frame, target?.ObjectId, excludePlayerSource: true) > 0;
        var timelineInAllowedBurst = timeline?.CurrentAllowedBurstEndMs(timelineNowMs) is not null;
        var hasPartyBuffer = RaidBuffQuery.HasPartyBuffer(frame);
        var soloMedicated = !hasPartyBuffer
            && FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, BurstPotionGuard.MedicatedStatusId) is > 0;
        var shadowActive = (frame.JobGauge?.DarkKnight?.ShadowRemainingMs ?? 0) > 0
            || FrameQuery.RecentlyUsedAction(frame, LivingShadow.Key, 20_000);
        var soloTwoMinuteAnchor = !hasPartyBuffer
            && shadowActive
            && (_hasAnchoredBurst || frame.Encounter.CombatElapsedMs is null or < 30_000);
        var anchorSignal = raidBuffActive || timelineInAllowedBurst || soloMedicated || soloTwoMinuteAnchor;
        if (anchorSignal)
            _hasAnchoredBurst = true;
        _burstAnchor.Observe(frame, anchorSignal);
    }

    public ResolverResult Gcd(
        ICombatFrame frame,
        IResolverContext context,
        AcrTimelineView? timeline = null,
        MotionStateTracker? motion = null) =>
        Gcd(frame, context, timeline, out _, motion);

    public ResolverResult Gcd(
        ICombatFrame frame,
        IResolverContext context,
        AcrTimelineView? timeline,
        out string? matchedRuleId,
        MotionStateTracker? motion = null)
    {
        _ = motion;
        if (!TryLevel(frame, out var level))
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        var ctx = new DarkKnightGcdContext(
            frame,
            context,
            this,
            timeline,
            level,
            ResolveTarget(frame, context));

        return DarkKnightGcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    public ResolverResult Ogcd(
        ICombatFrame frame,
        IResolverContext context,
        AcrTimelineView? timeline = null,
        MotionStateTracker? motion = null) =>
        Ogcd(frame, context, timeline, out _, motion);

    public ResolverResult Ogcd(
        ICombatFrame frame,
        IResolverContext context,
        AcrTimelineView? timeline,
        out string? matchedRuleId,
        MotionStateTracker? motion = null)
    {
        if (!TryLevel(frame, out var level) || frame.Encounter.InCombat != true)
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        var isSettled = motion?.IsSettled(frame, 1_000) ?? (frame.Player.IsMoving != true);
        var ctx = new DarkKnightOgcdContext(
            frame,
            context,
            this,
            timeline,
            level,
            ResolveTarget(frame, context),
            isSettled);

        return DarkKnightOgcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    internal static EntitySnapshot? ResolveTarget(ICombatFrame frame, IResolverContext context) =>
        AttackTarget(frame) ?? TankDungeonEnmity.OwnedTarget(frame, context, in EnmitySpec);

    internal static long TimelineNowMs(ICombatFrame frame) =>
        frame.Encounter.InCombat == true && frame.Encounter.CombatElapsedMs is { } elapsed
            ? Math.Max(0L, elapsed)
            : 0L;

    internal static ActionCatalogEntry? PickCombo(ICombatFrame frame, byte level, EntitySnapshot? target,
        bool withinMeleeRange, int hits)
    {
        var combo = frame.Player.Combo is { RemainingMs: > 0 } active ? active.LastActionId : 0;
        if (hits > 0 && combo == Unleash.CanonicalId && Ready(frame, StalwartSoul))
            return StalwartSoul;

        // 刚魂解锁后双目标能更快回蓝和积累暗血，94 级近战精通后单体连击反超。
        var preferAreaCombo = hits >= 3 || hits == 2
            && (level < SouleaterLevel || level is >= StalwartSoulLevel and < MeleeMastery2Level
                || !CanReach(frame, HardSlash, target, withinMeleeRange));
        if (preferAreaCombo && Ready(frame, Unleash))
            return Unleash;

        if (combo == SyphonStrike.CanonicalId && ReadyOnTarget(frame, Souleater, target, withinMeleeRange))
            return Souleater;
        if (combo == HardSlash.CanonicalId && ReadyOnTarget(frame, SyphonStrike, target, withinMeleeRange))
            return SyphonStrike;
        return ReadyOnTarget(frame, HardSlash, target, withinMeleeRange) ? HardSlash : null;
    }

    internal static ActionCatalogEntry? PickDelirium3Step(ICombatFrame frame, DarkKnightDeliriumStep step,
        EntitySnapshot? target, bool withinMeleeRange, int hits, bool preferAreaSpenders)
    {
        if (hits >= 3 || (hits > 0 && (preferAreaSpenders || !withinMeleeRange)))
        {
            if (Ready(frame, Impalement))
                return Impalement;
        }

        var candidate = step switch
        {
            DarkKnightDeliriumStep.Comeuppance => Comeuppance,
            DarkKnightDeliriumStep.Torcleaver => Torcleaver,
            _ => ScarletDelirium
        };
        if (ReadyOnTarget(frame, candidate, target, withinMeleeRange))
            return candidate;

        return hits > 0 && Ready(frame, Impalement) ? Impalement : null;
    }

    internal static ActionCatalogEntry? PickBloodSpender(ICombatFrame frame, byte level, EntitySnapshot? target,
        bool withinMeleeRange, int hits, bool preferAreaSpenders)
    {
        var singleReady = ReadyOnTarget(frame, Bloodspiller, target, withinMeleeRange);
        var singleInRange = singleReady || CanReach(frame, Bloodspiller, target, withinMeleeRange);
        if (hits > 0 && (preferAreaSpenders || !singleInRange
            || hits * DarkKnightActionTable.QuietusPotency > DarkKnightActionTable.BloodspillerPotency(level))
            && Ready(frame, Quietus))
            return Quietus;

        return singleReady ? Bloodspiller : null;
    }

    internal static ActionCatalogEntry? PickDarksideSpender(ICombatFrame frame, byte level, EntitySnapshot? target,
        bool withinMeleeRange, float? distance, int hits, bool preferArea)
    {
        var edgeReady = ReadyOnTarget(frame, EdgeOfDarkness, target, withinMeleeRange);
        var floodReady = ReadyOnTarget(frame, FloodOfDarkness, target, distance is <= LineLength);
        var edgeInRange = edgeReady || CanReach(frame, EdgeOfDarkness, target, withinMeleeRange);
        // 30–39 级只有暗黑波动能维持暗黑。直线技能只需主目标可达，不要求身边另有敌人。
        if (floodReady && (level < EdgeOfDarknessLevel || !edgeInRange || preferArea
            || hits * DarkKnightActionTable.FloodPotency(level) > DarkKnightActionTable.EdgePotency(level)))
            return FloodOfDarkness;

        return edgeReady ? EdgeOfDarkness : null;
    }

    internal static bool NeedsBloodRoomBeforeDelirium(ICombatFrame frame, byte level, byte blood, long gcdMs) =>
        !frame.BurstDisabled
        && level >= BloodspillerLevel
        && blood > BloodCap - 3 * BloodWeaponBloodGain
        && !HasStatus(frame, Delirium3836Status)
        && !HasStatus(frame, Delirium1972Status)
        && !HasStatus(frame, BloodWeaponStatus)
        && FrameQuery.ActionReadySoon(frame, BloodWeapon.Key, gcdMs);

    internal static bool NearChargeCap(ActionStateSnapshot? action, long horizon) =>
        action is { CurrentCharges: { } charges, MaximumCharges: > 1 and { } max }
        && (charges >= max || charges == max - 1 && action.Value.NextChargeRemainingMs is > 0 and { } next && next <= horizon);

    internal static long ResolveDowntimeInMs(
        AcrTimelineView? timeline,
        long timelineNowMs,
        long fightRemainingMs,
        ICombatFrame frame)
    {
        var timelineDowntime = timeline?.NextDowntimeInMs(timelineNowMs) ?? long.MaxValue;
        if (timelineDowntime < long.MaxValue)
            return timelineDowntime;

        return fightRemainingMs == long.MaxValue
            && frame.WorldHints is { IsAvailable: true, NextDowntimeInMs: >= 0 and var worldDowntime }
            ? worldDowntime
            : long.MaxValue;
    }

    internal static long GcdDuration(ICombatFrame frame) =>
        frame.ExecutionWindow.GcdDurationMs is > 0 and { } ms ? ms : 2500;

    internal static ResolverResult WeaponSkill(in ActionCatalogEntry action, ActionTarget hostile) =>
        IntentBuild.Gcd(action.Key, action.TargetCompatibility == ActionTargetCompatibility.Self ? ActionTarget.Self : hostile);

    internal static bool TryLevel(ICombatFrame frame, out byte level) =>
        RoutineGuard.TryActiveLevel(frame, JobId.DarkKnight, MinLevel, MaxLevel, out level);

    internal static bool Ready(ICombatFrame frame, in ActionCatalogEntry action) =>
        ActionReadyQuery.TryReadyResolved(FrameQuery.Action(frame, action.Key), action, frame.AoeDisabled, out var id)
        && Accepts(action, id);

    internal static bool ReadyOnTarget(ICombatFrame frame, in ActionCatalogEntry action, EntitySnapshot? target, bool withinRange) =>
        Ready(frame, action) && CanReach(frame, action, target, withinRange);

    internal static bool CanReach(ICombatFrame frame, in ActionCatalogEntry action, EntitySnapshot? target, bool withinRange) =>
        target is { } enemy
        && (enemy.IsHostile == true || FrameQuery.Action(frame, action.Key)?.NativeAcceptedTargetObjectId == enemy.ObjectId)
        && TargetQuery.CanReach(frame, action.Key, enemy.ObjectId, withinRange);

    internal static ResolverResult SelfOgcd(in ActionCatalogEntry action) =>
        IntentBuild.Ogcd(action.Key, target: ActionTarget.Self);

    internal static bool HasStatus(ICombatFrame frame, uint statusId) =>
        FrameQuery.Status(frame, frame.Player.ObjectId, statusId) is { RemainingMs: null or > 0 };

    internal static long Remaining(ICombatFrame frame, uint statusId) =>
        FrameQuery.Status(frame, frame.Player.ObjectId, statusId)?.RemainingMs ?? 0;

    private static EntitySnapshot? AttackTarget(ICombatFrame frame) =>
        TargetQuery.TryAttackTarget(frame, out var target, out _) ? target : null;

    internal (int Hits, bool PreferAreaSpenders) GetNearbyTargets(ICombatFrame frame)
    {
        var pos = frame.Player.PositionYalms;
        var key1 = pos is { } p
            ? (ulong)BitConverter.SingleToUInt32Bits(p.X) | ((ulong)BitConverter.SingleToUInt32Bits(p.Z) << 32)
            : 0UL;
        var key2 = (pos is { } py ? (ulong)BitConverter.SingleToUInt32Bits(py.Y) : 0UL)
            | (pos.HasValue ? 1UL << 32 : 0UL)
            | (frame.AoeDisabled ? 1UL << 33 : 0UL)
            | (TriState(frame.Encounter.InCombat) << 34)
            | (TriState(frame.Encounter.InBossBattle) << 36)
            | (frame.Encounter.DutyState is { } duty ? (1UL << 38) | ((ulong)(byte)duty << 39) : 0UL);
        if (_nearbyMemo.TryGet(frame.Header, frame.Entities, key1, key2, out var cached))
            return cached;

        return _nearbyMemo.Store(frame.Header, frame.Entities, NearbyTargets(frame), key1, key2);
    }

    internal DungeonPackMetrics GetPackMetrics(ICombatFrame frame, EntitySnapshot? target) =>
        target is { } targetEntity
            ? FrameMemo.GetDungeonPack(ref _packMemo, frame, in targetEntity)
            : default;

    internal PartyBurstWindow ReadPartyBurst(
        ICombatFrame frame,
        EntitySnapshot? target,
        AcrTimelineView? timeline,
        long timelineNowMs,
        bool inOwnBurst)
    {
        var cachedRaidRemainingMs = FrameMemo.GetRaidBuffRemainingMs(ref _raidMemo, frame, target?.ObjectId);
        var burstClock = ReadBurstClock(frame, timeline, timelineNowMs, cachedRaidRemainingMs, raidExpectedInMs: null);
        return PartyBurstWindow.Read(
            frame,
            target,
            timeline,
            timelineNowMs,
            inOwnBurst,
            in BurstOptions,
            cachedRaidRemainingMs: cachedRaidRemainingMs,
            burstClock: burstClock);
    }

    internal BurstRelativeClock ReadBurstClock(
        ICombatFrame frame,
        AcrTimelineView? timeline,
        long nowMs,
        long activeRaidRemainingMs,
        long? raidExpectedInMs)
    {
        var allowOwnTwoMinuteFallback = !RaidBuffQuery.HasPartyBuffer(frame)
            && (_hasAnchoredBurst || frame.Encounter.CombatElapsedMs is null or < 30_000);
        var shadowActive = allowOwnTwoMinuteFallback
            && ((frame.JobGauge?.DarkKnight?.ShadowRemainingMs ?? 0) > 0
                || FrameQuery.RecentlyUsedAction(frame, LivingShadow.Key, 20_000));
        var lsCd = FrameQuery.Action(frame, LivingShadow.Key)?.CooldownRemainingMs;
        long? ownCycleCd = allowOwnTwoMinuteFallback && lsCd is > 0 and < long.MaxValue ? lsCd : null;
        return _burstAnchor.Read(
            frame,
            timeline,
            nowMs,
            activeRaidRemainingMs,
            raidExpectedInMs,
            shadowActive,
            ownCycleCd);
    }

    internal static bool AssumesStandardRaidBuffs(ICombatFrame frame, EntitySnapshot? target) =>
        frame.Encounter.IsHighEndDuty == true
        && TargetQuery.IsBossOrHighEndTarget(frame, target)
        && frame.Party.Length <= 1
        && (frame.Encounter.DutyMode == CombatDutyMode.HighEnd
            || frame.Header.TerritoryId == 1191);

    private static ulong TriState(bool? value) => value switch
    {
        false => 1UL,
        true => 2UL,
        _ => 0UL,
    };

    private static (int Hits, bool PreferAreaSpenders) NearbyTargets(ICombatFrame frame)
    {
        if (frame.AoeDisabled || frame.Player.PositionYalms is not { } position)
            return default;

        var bossBattle = frame.Encounter is { InCombat: true, InBossBattle: true, DutyState: DutyState.InProgress };
        var circle = new AoeCircle(position, CircleRadius);
        var hits = 0;
        var includesBoss = false;
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (!TargetQuery.CanBeHitByAoe(entity) || !circle.Contains(entity))
                continue;

            hits++;
            includesBoss |= bossBattle
                && entity is { CurrentHp: > 1, IsDummy: not true, HasIgnoreMarker: false }
                && TargetQuery.IsBossOrHighEndTarget(frame, in entity);
        }

        return (hits, includesBoss && hits >= 3);
    }
}
