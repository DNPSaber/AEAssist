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
    internal const long TimelineBurstHoldLimitMs = 15_000;

    internal static readonly BurstWindowOptions BurstOptions = new(
        OpenerDelayMs: 5_000,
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
    private SelfBurstCadenceTracker _burstCadence;
    private MeleeEngagementTracker _meleeEngagement;
    private readonly TankHpToOneTracker _hpToOne = new();
    private long _lastOutOfMeleeObservedAtMs = -1;
    private long _outOfMeleeDurationMs;

    internal long OutOfMeleeDurationMs => _outOfMeleeDurationMs;
    internal SelfBurstCadenceSnapshot BurstCadence => _burstCadence.Snapshot;
    internal MeleeEngagementSnapshot MeleeEngagement => _meleeEngagement.Snapshot;

    /// <summary>重置单帧切片缓存与跨帧自身爆发节拍状态。</summary>
    public void Reset()
    {
        _nearbyMemo.Reset();
        _packMemo.Reset();
        _raidMemo.Reset();
        _burstCadence.Reset();
        _meleeEngagement.Reset();
        _hpToOne.Reset();
        _lastOutOfMeleeObservedAtMs = -1;
        _outOfMeleeDurationMs = 0;
    }

    /// <summary>当前是否应暂缓自动无敌（强制 1 血抑制窗口，或时间轴接管无敌调度）。</summary>
    internal bool SuppressAutoInvuln(ICombatFrame frame, AcrTimelineView? timeline = null) =>
        _hpToOne.IsSuppressed(frame) || TankMitigationQuery.TimelineControlsInvulnerability(timeline);

    /// <summary>在每帧更新时观测战斗起止、脱战/近战距离时长与自身核心爆发节拍。</summary>
    public void Observe(ICombatFrame frame, AcrTimelineView? timeline = null)
    {
        _ = timeline;
        _hpToOne.Observe(frame);
        if (frame.Encounter.InCombat != true)
        {
            _lastOutOfMeleeObservedAtMs = -1;
            _outOfMeleeDurationMs = 0;
            _meleeEngagement.Observe(frame, null, MeleeRange);
            _burstCadence.ObserveOwnBurst(frame, false);
            return;
        }

        var target = AttackTarget(frame);
        _meleeEngagement.Observe(frame, target, MeleeRange);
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

        var ownBurstActive = TryLevel(frame, out var level) && level >= LivingShadowLevel
            ? IsLivingShadowActive(frame)
            : HasStatus(frame, Delirium3836Status)
                || HasStatus(frame, Delirium1972Status)
                || HasStatus(frame, BloodWeaponStatus)
                || FrameQuery.RecentlyUsedAction(frame, BloodWeapon.Key, 15_000);
        _burstCadence.ObserveOwnBurst(frame, ownBurstActive);
    }

    internal void PublishMobilityLease(ICombatFrame frame, ICallbackContext context, AcrTimelineView? timeline)
    {
        if (frame.Encounter.InCombat != true)
        {
            context.ClearMobilityLease();
            return;
        }

        var hasTarget = TargetQuery.TryAttackTarget(frame, out var targetEntity, out _);
        EntitySnapshot? target = hasTarget ? targetEntity : null;
        var inOwnBurst = HasStatus(frame, Delirium3836Status)
            || HasStatus(frame, Delirium1972Status)
            || HasStatus(frame, BloodWeaponStatus)
            || IsLivingShadowActive(frame);
        var burst = ReadBurstWindow(frame, target, timeline, TimelineNowMs(frame), inOwnBurst);
        AcrMobilityLeasePublisher.PublishDamagingGapCloserPolicy(
            frame,
            context,
            in burst,
            actionId: 36926u,
            minChargesToReserveOutsideBurst: 1,
            allowEarlyWhenCappedOrOutOfMelee: true);
    }

    internal static bool IsLivingShadowActive(ICombatFrame frame) =>
        (frame.JobGauge?.DarkKnight?.ShadowRemainingMs ?? 0) > 0
        || FrameQuery.RecentlyUsedAction(frame, LivingShadow.Key, 20_000);

    public ResolverResult Gcd(
        ICombatFrame frame,
        IResolverContext context,
        AcrTimelineView? timeline = null,
        MotionStateTracker? motion = null) =>
        Gcd(frame, context, timeline, out _, motion);

    private readonly ref struct AdviceEvalState(
        DarkKnightPolicy policy,
        ICallbackContext? context,
        AcrTimelineView? timeline,
        MotionStateTracker? motion)
    {
        public readonly DarkKnightPolicy Policy = policy;
        public readonly ICallbackContext? Context = context;
        public readonly AcrTimelineView? Timeline = timeline;
        public readonly MotionStateTracker? Motion = motion;
    }

    private static readonly CandidateTargetEvaluator<AdviceEvalState> GcdAdviceEvaluator =
        static (ICombatFrame frame, in EntitySnapshot candidate, in AdviceEvalState state, out string? ruleId) =>
            state.Policy.EvaluateGcdCore(frame, state.Context, state.Timeline, out ruleId, candidate);

    private static readonly CandidateTargetEvaluator<AdviceEvalState> OgcdAdviceEvaluator =
        static (ICombatFrame frame, in EntitySnapshot candidate, in AdviceEvalState state, out string? ruleId) =>
            state.Policy.EvaluateOgcdCore(
                frame,
                state.Context,
                state.Timeline,
                out ruleId,
                state.Motion,
                candidate,
                DarkKnightTargeting.CountLineHits(frame, in candidate));

    private static readonly Func<ICombatFrame, EntitySnapshot, ActionCatalogKey, bool> AdviceCanAim =
        static (frame, candidate, key) => DarkKnightTargeting.CanAim(frame, in candidate, key);

    public ResolverResult Gcd(
        ICombatFrame frame,
        IResolverContext context,
        AcrTimelineView? timeline,
        out string? matchedRuleId,
        MotionStateTracker? motion = null)
    {
        _ = motion;
        var state = new AdviceEvalState(this, context, timeline, motion: null);
        if (AoeTargetingHelper.TryResolveAdvice(
                frame,
                RangedReach,
                in state,
                GcdAdviceEvaluator,
                out var suggested,
                out matchedRuleId,
                AdviceCanAim))
        {
            return suggested;
        }

        return EvaluateGcdCore(frame, context, timeline, out matchedRuleId, aimedAt: null);
    }

    internal ResolverResult EvaluateGcdCore(
        ICombatFrame frame,
        ICallbackContext? context,
        AcrTimelineView? timeline,
        out string? matchedRuleId,
        EntitySnapshot? aimedAt = null)
    {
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
            aimedAt ?? ResolveTarget(frame, context));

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
        var state = new AdviceEvalState(this, context, timeline, motion);
        if (AoeTargetingHelper.TryResolveAdvice(
                frame,
                RangedReach,
                in state,
                OgcdAdviceEvaluator,
                out var suggested,
                out matchedRuleId,
                AdviceCanAim))
        {
            return suggested;
        }

        return EvaluateOgcdCore(frame, context, timeline, out matchedRuleId, motion, aimedAt: null, lineHits: null);
    }

    internal ResolverResult EvaluateOgcdCore(
        ICombatFrame frame,
        ICallbackContext? context,
        AcrTimelineView? timeline,
        out string? matchedRuleId,
        MotionStateTracker? motion = null,
        EntitySnapshot? aimedAt = null,
        int? lineHits = null)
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
            aimedAt ?? ResolveTarget(frame, context),
            isSettled,
            lineHits);

        return DarkKnightOgcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    internal static EntitySnapshot? ResolveTarget(ICombatFrame frame, ICallbackContext? context) =>
        AttackTarget(frame) ?? TankDungeonEnmity.OwnedTarget(frame, context, in EnmitySpec);

    internal static long TimelineNowMs(ICombatFrame frame) =>
        frame.Encounter.InCombat == true && frame.Encounter.CombatElapsedMs is { } elapsed
            ? Math.Max(0L, elapsed)
            : 0L;

    internal static ActionCatalogEntry? PickCombo(ICombatFrame frame, byte level, EntitySnapshot? target,
        bool withinMeleeRange, int hits)
    {
        var combo = frame.Player.Combo is { RemainingMs: > 0 } active ? active.LastActionId : 0;
        var allowAreaComboContinue = hits >= 2
            || (hits > 0 && withinMeleeRange && target is { } enemy && !TargetQuery.IsBossOrHighEndTarget(frame, in enemy));
        if (allowAreaComboContinue && combo == Unleash.CanonicalId && Ready(frame, StalwartSoul))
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
        if (hits >= 3 || (hits > 0 && preferAreaSpenders) || (hits >= 2 && !withinMeleeRange))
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

        return hits >= 2 && Ready(frame, Impalement) ? Impalement : null;
    }

    internal static ActionCatalogEntry? PickBloodSpender(ICombatFrame frame, byte level, EntitySnapshot? target,
        bool withinMeleeRange, int hits, bool preferAreaSpenders)
    {
        var singleReady = ReadyOnTarget(frame, Bloodspiller, target, withinMeleeRange);
        var singleInRange = singleReady || CanReach(frame, Bloodspiller, target, withinMeleeRange);
        if (hits > 0 && (preferAreaSpenders || (hits >= 2 && !singleInRange)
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

    internal static bool NeedsBloodRoomBeforeDelirium(
        ICombatFrame frame,
        byte level,
        byte blood,
        long gcdMs,
        bool raidBuffExpectedSoon = false) =>
        !frame.BurstDisabled
        && level >= BloodspillerLevel
        && blood > (raidBuffExpectedSoon ? BloodCap - 2 * BloodWeaponBloodGain : BloodCap - 3 * BloodWeaponBloodGain)
        && !HasStatus(frame, Delirium3836Status)
        && !HasStatus(frame, Delirium1972Status)
        && !HasStatus(frame, BloodWeaponStatus)
        && FrameQuery.ActionReadySoon(frame, BloodWeapon.Key, raidBuffExpectedSoon ? gcdMs : 2 * gcdMs);

    internal static bool NearChargeCap(ActionStateSnapshot? action, long horizon) =>
        action is { CurrentCharges: { } charges, MaximumCharges: > 1 and { } max }
        && (charges >= max || charges == max - 1 && action.Value.NextChargeRemainingMs is > 0 and { } next && next <= horizon);

    internal static long ResolveDowntimeInMs(
        AcrTimelineView? timeline,
        long timelineNowMs,
        long fightRemainingMs,
        ICombatFrame frame,
        bool hasAttackableTarget = false)
    {
        var ignoreCurrentUntargetable = hasAttackableTarget
            && timeline is not null
            && timeline.IsUntargetableAt(timelineNowMs)
            && !timeline.IsActionLockedAt(timelineNowMs);
        var timelineDowntime = ignoreCurrentUntargetable ? long.MaxValue : (timeline?.NextDowntimeInMs(timelineNowMs) ?? long.MaxValue);
        if (timelineDowntime < long.MaxValue)
            return timelineDowntime;

        return fightRemainingMs == long.MaxValue
            && frame.WorldHints is { IsAvailable: true, NextDowntimeInMs: >= 0 and var worldDowntime }
            && !(worldDowntime == 0 && ignoreCurrentUntargetable)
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
        ActionReadyQuery.TryReadyResolved(frame, FrameQuery.Action(frame, action.Key), action, frame.AoeDisabled, out var id)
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
        FrameQuery.HasPlayerStatus(in frame, statusId);

    internal static long Remaining(ICombatFrame frame, uint statusId) =>
        StatusQuery.RemainingMs(frame, statusId);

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

    internal BurstWindowSnapshot ReadBurstWindow(
        ICombatFrame frame,
        EntitySnapshot? target,
        AcrTimelineView? timeline,
        long timelineNowMs,
        bool inOwnBurst)
    {
        var cachedRaidRemainingMs = FrameMemo.GetRaidBuffRemainingMs(ref _raidMemo, frame, target?.ObjectId);
        var cadence = _burstCadence.Snapshot;
        if (TryLevel(frame, out var level) && level >= LivingShadowLevel)
        {
            var shadowActive = IsLivingShadowActive(frame)
                || FrameQuery.RecentlyUsedAction(frame, LivingShadow.Key, 22_000);
            var lsCd = FrameQuery.Action(frame, LivingShadow.Key) is { IsUnlocked: true, CooldownRemainingMs: > 0 and var cd }
                ? cd
                : (long?)null;
            return BurstWindowSnapshot.Read(
                frame,
                target,
                timeline,
                timelineNowMs,
                in cadence,
                shadowActive,
                lsCd,
                in BurstOptions,
                cachedRaidRemainingMs: cachedRaidRemainingMs,
                ownCycleMs: RaidBuffQuery.CycleMs,
                isCurrentOwnBurstMajor: true);
        }

        var isCurrentMajor = cadence.IsCurrentBurstMajorFor60sJob;
        var bwCd = FrameQuery.Action(frame, BloodWeapon.Key) is { IsUnlocked: true, CooldownRemainingMs: > 0 and var bwRem }
            ? bwRem
            : (long?)null;
        var untilNextMajor = cadence.UntilNextMajorBurstMsFor60sJob(bwCd, inOwnBurst);
        var inMajorOwnBurst = inOwnBurst && isCurrentMajor;
        return BurstWindowSnapshot.Read(
            frame,
            target,
            timeline,
            timelineNowMs,
            in cadence,
            inMajorOwnBurst,
            untilNextMajor,
            in BurstOptions,
            cachedRaidRemainingMs: cachedRaidRemainingMs,
            ownCycleMs: RaidBuffQuery.CycleMs,
            isCurrentOwnBurstMajor: isCurrentMajor);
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

    internal static bool HasHostileInCircle(ICombatFrame frame)
    {
        if (frame.Player.PositionYalms is not { } position)
            return false;

        var circle = new AoeCircle(position, CircleRadius);
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (TargetQuery.CanBeHitByAoe(entity) && circle.Contains(entity))
                return true;
        }

        return false;
    }
}
