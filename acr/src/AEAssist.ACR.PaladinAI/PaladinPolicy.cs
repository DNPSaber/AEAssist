using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Paladin;
using static AEAssist4.Jobs.Paladin.PaladinActions;
using static AEAssist4.Jobs.Paladin.PaladinJobFacts;

namespace AEAssist.ACR.PaladinAI;

/// <summary>按游戏连击、实际范围命中数、战逃/安魂窗与时间轴状态构建骑士帧上下文并调度优先级链。</summary>
internal sealed class PaladinPolicy
{
    internal const long ProcMarginMs = 250;

    internal const long TimelineBurstHoldLimitMs = 5_000;

    internal static readonly BurstWindowOptions BurstOptions = new(
        OpenerDelayMs: 6_000,
        CarryHorizonMs: 15_000,
        AllowNullBossInHighEndDuty: true);

    internal static readonly TankEnmitySpec EnmitySpec = new(
        JobId.Paladin,
        MinLevel: 1,
        MaxLevel: 100,
        PaladinSettings.AutoPull,
        FastBlade,
        ShieldLob,
        ShieldLobLevel,
        TotalEclipse,
        Prominence,
        Provoke,
        MeleeRange,
        RangedReach,
        ProvokeRange,
        CircleRadius,
        static (entry, id) => Accepts(in entry, id),
        ChannelGuardStatusId: PassageOfArmsStatus,
        ChannelActionKey: PassageOfArms.Key);

    private FrameSliceMemo<EntitySnapshot, int> _nearbyMemo;
    private FrameSliceMemo<EntitySnapshot, DungeonPackMetrics> _packMemo;
    private FrameSliceMemo<StatusSnapshot, long> _raidMemo;
    private SelfBurstCadenceTracker _burstCadence;
    private MeleeEngagementTracker _meleeEngagement;
    private readonly TankHpToOneTracker _hpToOne = new();
    private long _combatStartSampledAtMs = long.MinValue;

    internal SelfBurstCadenceSnapshot BurstCadence => _burstCadence.Snapshot;
    internal MeleeEngagementSnapshot MeleeEngagement => _meleeEngagement.Snapshot;

    public void Reset()
    {
        _nearbyMemo.Reset();
        _packMemo.Reset();
        _raidMemo.Reset();
        _burstCadence.Reset();
        _meleeEngagement.Reset();
        _hpToOne.Reset();
        _combatStartSampledAtMs = long.MinValue;
    }

    /// <summary>当前是否应暂缓自动无敌（强制 1 血抑制窗口，或时间轴接管无敌调度）。</summary>
    internal bool SuppressAutoInvuln(ICombatFrame frame, AcrTimelineView? timeline = null) =>
        _hpToOne.IsSuppressed(frame) || TankMitigationQuery.TimelineControlsInvulnerability(timeline);

    /// <summary>在每帧更新时观测战斗起止与自身战逃反应节拍（60 秒奇偶轮）。</summary>
    public void Observe(ICombatFrame frame, AcrTimelineView? timeline = null)
    {
        _ = timeline;
        _hpToOne.Observe(frame);
        EntitySnapshot? engageTarget = TargetQuery.TryAttackTarget(frame, out var activeTarget, out _) ? activeTarget : null;
        _meleeEngagement.Observe(frame, engageTarget, MeleeRange);
        var inCombat = frame.Encounter.InCombat == true;
        if (inCombat && _combatStartSampledAtMs == long.MinValue)
            _combatStartSampledAtMs = frame.Header.SampledAtMs;
        else if (!inCombat)
            _combatStartSampledAtMs = long.MinValue;

        var ownBurstActive = inCombat
            && (HasStatus(frame, FightOrFlightStatus)
                || FrameQuery.RecentlyUsedAction(frame, FightOrFlight.Key, 15_000));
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
        var inOwnBurst = HasStatus(frame, FightOrFlightStatus)
            || FrameQuery.RecentlyUsedAction(frame, FightOrFlight.Key, 15_000);
        var burst = ReadBurstWindow(frame, target, timeline, TimelineNowMs(frame), inOwnBurst);
        AcrMobilityLeasePublisher.PublishDamagingGapCloserPolicy(
            frame,
            context,
            in burst,
            actionId: 16461u,
            minChargesToReserveOutsideBurst: 1,
            allowEarlyWhenCappedOrOutOfMelee: true);
    }

    internal long? OpenerElapsedMs(ICombatFrame frame)
    {
        if (frame.Encounter.InCombat != true)
            return null;
        if (_combatStartSampledAtMs != long.MinValue)
            return Math.Max(0L, frame.Header.SampledAtMs - _combatStartSampledAtMs);
        return frame.Encounter.CombatElapsedMs;
    }

    public ResolverResult Gcd(
        ICombatFrame frame,
        IResolverContext context,
        AcrTimelineView? timeline = null,
        MotionStateTracker? motion = null) =>
        Gcd(frame, context, timeline, out _, motion);

    private readonly ref struct AdviceEvalState(
        PaladinPolicy policy,
        ICallbackContext? context,
        AcrTimelineView? timeline,
        MotionStateTracker? motion)
    {
        public readonly PaladinPolicy Policy = policy;
        public readonly ICallbackContext? Context = context;
        public readonly AcrTimelineView? Timeline = timeline;
        public readonly MotionStateTracker? Motion = motion;
    }

    private static readonly CandidateTargetEvaluator<AdviceEvalState> GcdAdviceEvaluator =
        static (ICombatFrame frame, in EntitySnapshot candidate, in AdviceEvalState state, out string? ruleId) =>
            state.Policy.EvaluateGcdCore(frame, state.Context, state.Timeline, out ruleId, candidate);

    private static readonly CandidateTargetEvaluator<AdviceEvalState> OgcdAdviceEvaluator =
        static (ICombatFrame frame, in EntitySnapshot candidate, in AdviceEvalState state, out string? ruleId) =>
            state.Policy.EvaluateOgcdCore(frame, state.Context, state.Timeline, out ruleId, state.Motion, candidate);

    private static readonly Func<ICombatFrame, EntitySnapshot, ActionCatalogKey, bool> AdviceCanAim =
        static (frame, candidate, key) => PaladinTargeting.CanAim(frame, in candidate, key);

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
                SpellRange,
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

        var target = aimedAt ?? AttackTarget(frame) ?? TankDungeonEnmity.OwnedTarget(frame, context, in EnmitySpec);
        var ctx = new PaladinGcdContext(
            this,
            frame,
            context,
            timeline,
            level,
            target.HasValue,
            target ?? default);

        return PaladinGcdRules.Evaluate(in ctx, out matchedRuleId);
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
                SpellRange,
                in state,
                OgcdAdviceEvaluator,
                out var suggested,
                out matchedRuleId,
                AdviceCanAim))
        {
            return suggested;
        }

        return EvaluateOgcdCore(frame, context, timeline, out matchedRuleId, motion, aimedAt: null);
    }

    internal ResolverResult EvaluateOgcdCore(
        ICombatFrame frame,
        ICallbackContext? context,
        AcrTimelineView? timeline,
        out string? matchedRuleId,
        MotionStateTracker? motion = null,
        EntitySnapshot? aimedAt = null)
    {
        if (!TryLevel(frame, out var level) || frame.Encounter.InCombat != true)
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        var target = aimedAt ?? AttackTarget(frame) ?? TankDungeonEnmity.OwnedTarget(frame, context, in EnmitySpec);
        var ctx = new PaladinOgcdContext(
            this,
            frame,
            context,
            timeline,
            level,
            target.HasValue,
            target ?? default,
            motion);

        return PaladinOgcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    internal static uint ActiveCombo(ICombatFrame frame) =>
        frame.Player.Combo is { RemainingMs: > 0 } active ? active.LastActionId : 0u;

    internal static long TimelineNowMs(ICombatFrame frame) =>
        frame.Encounter.InCombat == true && frame.Encounter.CombatElapsedMs is { } elapsed
            ? Math.Max(0L, elapsed)
            : 0L;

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
        RoutineGuard.TryActiveLevel(frame, JobId.Paladin, 1, 100, out level);

    internal static bool Ready(ICombatFrame frame, in ActionCatalogEntry action) =>
        ActionReadyQuery.TryReadyResolved(frame, FrameQuery.Action(frame, action.Key), action, frame.AoeDisabled, out var id)
        && Accepts(action, id);

    // 无敌对标志的当前目标必须由游戏逐技能确认；超出常规射程时仍查原生射程和视线。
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

    internal static long CooldownRemaining(ICombatFrame frame, in ActionCatalogEntry action) =>
        FrameQuery.Action(frame, action.Key) is { IsUnlocked: true, CooldownRemainingMs: { } ms } ? Math.Max(0L, ms) : long.MaxValue;

    internal static EntitySnapshot? AttackTarget(ICombatFrame frame) =>
        TargetQuery.TryAttackTarget(frame, out var target, out _) ? target : null;

    internal int GetNearbyTargets(ICombatFrame frame)
    {
        var pos = frame.Player.PositionYalms;
        var key1 = pos is { } p
            ? (ulong)BitConverter.SingleToUInt32Bits(p.X) | ((ulong)BitConverter.SingleToUInt32Bits(p.Z) << 32)
            : 0UL;
        var key2 = (pos is { } py ? (ulong)BitConverter.SingleToUInt32Bits(py.Y) : 0UL)
            | (pos.HasValue ? 1UL << 32 : 0UL)
            | (frame.AoeDisabled ? 1UL << 33 : 0UL);
        if (_nearbyMemo.TryGet(frame.Header, frame.Entities, key1, key2, out var cached))
            return cached;

        return _nearbyMemo.Store(frame.Header, frame.Entities, NearbyTargets(frame), key1, key2);
    }

    internal DungeonPackMetrics GetPackMetrics(ICombatFrame frame, in EntitySnapshot target) =>
        FrameMemo.GetDungeonPack(ref _packMemo, frame, in target);

    internal BurstWindowSnapshot ReadBurstWindow(
        ICombatFrame frame,
        EntitySnapshot? target,
        AcrTimelineView? timeline,
        long timelineNowMs,
        bool inOwnBurst)
    {
        var cachedRaidRemainingMs = FrameMemo.GetRaidBuffRemainingMs(ref _raidMemo, frame, target?.ObjectId);
        var cadence = _burstCadence.Snapshot;
        var isCurrentMajor = cadence.IsCurrentBurstMajorFor60sJob;
        var fofCd = FrameQuery.Action(frame, FightOrFlight.Key) is { IsUnlocked: true, CooldownRemainingMs: > 0 and var cd }
            ? cd
            : (long?)null;
        var inMajorOwnBurst = inOwnBurst
            && isCurrentMajor
            && !PendingEffectQuery.IsTransitionPending(frame, FightOrFlight.Key, 1_500);
        var untilNextMajor = cadence.UntilNextMajorBurstMsFor60sJob(fofCd, inMajorOwnBurst);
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

    private static int NearbyTargets(ICombatFrame frame)
    {
        if (frame.AoeDisabled || frame.Player.PositionYalms is not { } position)
            return 0;

        var circle = new AoeCircle(position, CircleRadius);
        var hits = 0;
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (TargetQuery.CanBeHitByAoe(entity) && circle.Contains(entity))
                hits++;
        }

        return hits;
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
