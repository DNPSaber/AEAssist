using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using static AEAssist4.Jobs.Samurai.SamuraiActions;
using static AEAssist4.Jobs.Samurai.SamuraiJobFacts;

namespace AEAssist.ACR.SamuraiAI;

/// <summary>武士纯优先级决策：维护跨帧时间轴、单帧切片与 GCD 前瞻缓存，并路由至分层规则表。</summary>
internal sealed class SamuraiPolicy(ICombatTimeline? timelineSource = null)
{
    internal const long EnpiPullLeadMs = 500;
    internal const long MeikyoGraceMs = 1_500;
    internal const long TrueNorthDebounceMs = 1_500;
    internal const long KenkiGuardMs = 1_500;
    private const long HiganbanaRefreshMs = 5_000;
    private const long HiganbanaBurstRefreshMs = 8_000;
    private const long HiganbanaMedicatedBurstRefreshMs = 10_000;
    internal const long HiganbanaMinHorizonMs = 24_000;

    internal static readonly uint[] MeikyoFinisherIds =
    [
        Gekko.CanonicalId,
        Kasha.CanonicalId,
        Yukikaze.CanonicalId,
        Mangetsu.CanonicalId,
        Oka.CanonicalId,
    ];

    private readonly struct ForecastEvalState(SamuraiPolicy policy, ICallbackContext? context)
    {
        public readonly SamuraiPolicy Policy = policy;
        public readonly ICallbackContext? Context = context;
    }

    private static readonly GcdForecastEvaluator<ForecastEvalState> ForecastEvaluator = EvaluateGcdForecast;

    private static readonly BurstWindowOptions BurstOptions = new(
        OpenerDelayMs: 5_000,
        AllowNullBossInHighEndDuty: true,
        CarryHorizonMs: 15_000,
        TimelineSettleDelayMs: 4_000,
        MinSettledWindowMs: 15_000,
        OwnBurstLeadDelayMs: 4_300);

    private static readonly BurstWindowOptions ReburstOptions = new(
        OpenerDelayMs: 5_000,
        AllowNullBossInHighEndDuty: true,
        CarryHorizonMs: 15_000,
        TimelineSettleDelayMs: 2_000,
        MinSettledWindowMs: 15_000,
        OwnBurstLeadDelayMs: 4_300);

    private static readonly BurstWindowOptions ShiftedReburstOptions = new(
        OpenerDelayMs: 5_000,
        AllowNullBossInHighEndDuty: true,
        CarryHorizonMs: 15_000,
        TimelineSettleDelayMs: 2_000,
        MinSettledWindowMs: 15_000,
        OwnBurstLeadDelayMs: 0);
    private readonly AcrTimelineView _timeline = new();
    private readonly SamuraiTracker _tracker = new();
    private FrameSliceMemo<EntitySnapshot, DungeonPackMetrics> _trashMemo;
    private FrameSliceMemo<StatusSnapshot, long> _raidMemo;
    private FrameSliceMemo<EntitySnapshot, (int CircleHits, int GokenHits)> _aoeHitsMemo;
    private GcdForecastMemo _gcdForecastMemo;

    /// <summary>重置跨帧时间轴、读条追踪与单帧缓存。</summary>
    public void Reset()
    {
        _timeline.Reset();
        _tracker.Reset();
        _trashMemo.Reset();
        _raidMemo.Reset();
        _aoeHitsMemo.Reset();
        _gcdForecastMemo.Reset();
    }

    /// <summary>按帧刷新时间轴视图快照并推进读条完成防重入与自身爆发节拍追踪。</summary>
    public void Observe(ICombatFrame frame)
    {
        _timeline.Refresh(timelineSource);
        var hasTarget = TargetQuery.TryAttackTarget(frame, out var attackTarget, out _, EnpiRange);
        _tracker.Observe(frame, hasTarget ? attackTarget : null);
    }

    internal void PublishMobilityLease(ICombatFrame frame, ICallbackContext context)
    {
        if (frame.Encounter.InCombat != true)
        {
            context.ClearMobilityLease();
            return;
        }

        var kenki = frame.JobGauge?.Samurai?.Kenki ?? 0;
        var level = frame.Player.Level;
        var zanshinReserve = level >= ZanshinLevel && HasStatus(frame, ZanshinReadyStatus) ? ZanshinCost : 0;
        var seneiSoon = !frame.BurstDisabled && level >= GurenLevel
            && (level >= SeneiLevel || !frame.AoeDisabled)
            && FrameQuery.Action(frame, level >= SeneiLevel ? Senei.Key : Guren.Key) is
                { IsUnlocked: true, CooldownRemainingMs: >= 0 and <= 5_000 };
        var requiredKenki = GyotenCost + zanshinReserve + (seneiSoon ? SeneiGurenCost : 0);
        // 剑气不足或爆发受限时撤销晓天（7492u）/夜天（7493u）非紧急自动位移。
        var reserveNow = frame.BurstDisabled || kenki < requiredKenki;
        AcrMobilityLeasePublisher.PublishBurstPoolOnlyRevoke(
            frame,
            context,
            reserveNow,
            actionId: 0u,
            allowedUsage: MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade | MobilityUsageFlags.Backstep);
    }

    internal SamuraiTrackerSnapshot TrackerSnapshot => _tracker.Snapshot;

    /// <summary>预测下一发 GCD 战技所需的身位方向，供宿主身位提示与自动真北共用。</summary>
    public byte EvaluateDesiredPositional(ICombatFrame frame, ICallbackContext? context)
    {
        if (!MeleePositionalQuery.CanEvaluate(frame, TrueNorthStatus, out _)
            || !TryLevel(frame, out _))
        {
            return JobActionPositional.None;
        }

        _timeline.Refresh(timelineSource);
        var predicted = ForecastGcd(frame, GcdEvalMode.ForecastConstrained, context, out _);
        return MeleePositionalQuery.FromPredictedGcd(frame, TrueNorthStatus, in predicted);
    }

    private readonly ref struct AdviceEvalState(SamuraiPolicy policy, ICallbackContext? context)
    {
        public readonly SamuraiPolicy Policy = policy;
        public readonly ICallbackContext? Context = context;
    }

    private static readonly CandidateTargetEvaluator<AdviceEvalState> GcdAdviceEvaluator =
        static (ICombatFrame frame, in EntitySnapshot candidate, in AdviceEvalState state, out string? ruleId) =>
            state.Policy.EvaluateGcdCore(frame, state.Context, GcdEvalMode.Execute, out ruleId, candidate);

    private static readonly CandidateTargetEvaluator<AdviceEvalState> OgcdAdviceEvaluator =
        static (ICombatFrame frame, in EntitySnapshot candidate, in AdviceEvalState state, out string? ruleId) =>
            state.Policy.PickOgcd(frame, state.Context, candidate, out ruleId);

    private static readonly Func<ICombatFrame, EntitySnapshot, ActionCatalogKey, bool> AdviceCanAim =
        static (frame, candidate, key) => SamuraiTargeting.CanAim(frame, in candidate, key);

    /// <summary>求值武士 GCD 动作并返回命中规则标识。</summary>
    public ResolverResult Gcd(ICombatFrame frame, IResolverContext? context, out string? matchedRuleId)
    {
        Observe(frame);
        if (ChannelGuard.HoldIfChannelingOrStarting(frame, ChannelGuard.SamuraiMeditateStatus, Meditate.Key) is null)
        {
            var state = new AdviceEvalState(this, context);
            if (AoeTargetingHelper.TryResolveAdvice(
                    frame,
                    LineLength,
                    in state,
                    GcdAdviceEvaluator,
                    out var suggested,
                    out matchedRuleId,
                    AdviceCanAim))
            {
                return suggested;
            }
        }

        return EvaluateGcdCore(frame, context, GcdEvalMode.Execute, out matchedRuleId);
    }

    /// <summary>求值武士 oGCD 动作并返回命中规则标识。</summary>
    public ResolverResult Ogcd(ICombatFrame frame, IResolverContext? context, out string? matchedRuleId)
    {
        _timeline.Refresh(timelineSource);
        if (ChannelGuard.HoldIfChannelingOrStarting(frame, ChannelGuard.SamuraiMeditateStatus, Meditate.Key) is null)
        {
            var state = new AdviceEvalState(this, context);
            if (AoeTargetingHelper.TryResolveAdvice(
                    frame,
                    LineLength,
                    in state,
                    OgcdAdviceEvaluator,
                    out var suggested,
                    out matchedRuleId,
                    AdviceCanAim))
            {
                return suggested;
            }
        }

        return PickOgcd(frame, context, aimedAt: null, out matchedRuleId);
    }

    internal ResolverResult PickGcd(
        ICombatFrame frame,
        ICallbackContext? context,
        GcdEvalMode mode,
        EntitySnapshot? aimedAt,
        out string? matchedRuleId) =>
        EvaluateGcdCore(frame, context, mode, out matchedRuleId, aimedAt);

    internal ResolverResult PickOgcd(
        ICombatFrame frame,
        ICallbackContext? context,
        EntitySnapshot? aimedAt,
        out string? matchedRuleId)
    {
        if (!TryLevel(frame, out var level) || frame.Encounter.InCombat != true)
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        var ctx = CreateContext(frame, context, level, GcdEvalMode.Execute, isOgcd: true, aimedAt);
        return SamuraiOgcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    /// <summary>经 <see cref="GcdForecastMemo"/> 读取或求值指定前瞻模态的 GCD 决策（零堆分配）。</summary>
    internal ResolverResult ForecastGcd(
        ICombatFrame frame,
        GcdEvalMode mode,
        ICallbackContext? context,
        out string? matchedRuleId)
    {
        var targetKey = frame.CurrentTarget.ObjectId ?? 0UL;
        var saveBurst = !frame.DungeonSaveBurstDisabled;
        var extraFlags = saveBurst ? 1UL : 0UL;
        var state = new ForecastEvalState(this, context);
        return _gcdForecastMemo.GetOrEvaluate(
            frame,
            targetKey,
            mode,
            extraFlags,
            in state,
            ForecastEvaluator,
            out matchedRuleId);
    }

    private static ResolverResult EvaluateGcdForecast(
        ICombatFrame frame,
        GcdEvalMode mode,
        ulong _,
        in ForecastEvalState state,
        out string? matchedRuleId) =>
        state.Policy.EvaluateGcdCore(frame, state.Context, mode, out matchedRuleId);

    private ResolverResult EvaluateGcdCore(
        ICombatFrame frame,
        ICallbackContext? context,
        GcdEvalMode mode,
        out string? matchedRuleId,
        EntitySnapshot? aimedAt = null)
    {
        if (!TryLevel(frame, out var level))
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        var ctx = CreateContext(frame, context, level, mode, isOgcd: false, aimedAt);
        return SamuraiGcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    private SamuraiContext CreateContext(
        ICombatFrame frame,
        ICallbackContext? context,
        byte level,
        GcdEvalMode mode,
        bool isOgcd,
        EntitySnapshot? aimedAt = null)
    {
        bool hasTarget;
        EntitySnapshot target;
        if (aimedAt is { } explicitTarget)
        {
            hasTarget = true;
            target = explicitTarget;
        }
        else
        {
            hasTarget = TargetQuery.TryAttackTarget(frame, out target, out _);
        }
        var gauge = frame.JobGauge?.Samurai ?? default;
        return new SamuraiContext(
            frame,
            context,
            this,
            _timeline,
            level,
            gauge,
            hasTarget,
            target,
            mode,
            isOgcd);
    }

    internal DungeonPackMetrics MeasureTrash(ICombatFrame frame, in EntitySnapshot target) =>
        FrameMemo.GetDungeonPack(ref _trashMemo, frame, in target);

    internal BurstWindowSnapshot ReadBurstWindow(
        ICombatFrame frame,
        EntitySnapshot? target,
        long timelineNowMs,
        bool inOwnBurst,
        long? ownMajorCdRemainingMs)
    {
        var trackerSnap = _tracker.Snapshot;
        var fightRemainingMs = _timeline.FightRemainingMs(timelineNowMs);
        var sinceLastOwn = trackerSnap.BurstCadence.SinceLastOwnBurstMs(frame);
        var shiftedOrEnding = trackerSnap.LastOwnBurstIntervalMs > 124_000
            || sinceLastOwn is > 124_000
            || fightRemainingMs <= 25_000;
        ref readonly var reburstOpts = ref (shiftedOrEnding ? ref ShiftedReburstOptions : ref ReburstOptions);
        ref readonly var options = ref (timelineNowMs < 25_000 ? ref BurstOptions : ref reburstOpts);
        return BurstWindowSnapshot.Read(
            frame,
            target,
            _timeline,
            timelineNowMs,
            trackerSnap.BurstCadence,
            inOwnBurst,
            ownMajorCdRemainingMs,
            in options,
            cachedRaidRemainingMs: ReadRaidBuffRemaining(frame, target?.ObjectId));
    }

    internal long ReadRaidBuffRemaining(ICombatFrame frame, ulong? targetObjectId) =>
        FrameMemo.GetRaidBuffRemainingMs(ref _raidMemo, frame, targetObjectId);

    internal static bool NeedsHiganbana(
        ICombatFrame frame,
        EntitySnapshot target,
        byte level,
        AcrTimelineView? timeline,
        long timelineNowMs,
        long fightRemainingMs,
        long downtimeInMs,
        long gcdMs,
        long raidRemainingMs,
        bool useAoeIaijutsu)
    {
        if (level < HiganbanaLevel || useAoeIaijutsu)
            return false;
        if (timeline is not null && target.DataId != 0 && timeline.IsDotBlacklisted(target.DataId))
            return false;

        var despawnMs = timeline is not null && target.DataId != 0 ? timeline.TargetDespawnMs(target.DataId) : null;
        var targetRemainingMs = despawnMs is { } despawn ? Math.Max(0, despawn - timelineNowMs) : long.MaxValue;
        var horizonMs = Math.Min(fightRemainingMs, Math.Min(downtimeInMs, targetRemainingMs));
        if (horizonMs < HiganbanaMinHorizonMs)
            return false;

        var dotRemaining = FrameQuery.OwnedStatusRemaining(frame, target.ObjectId, HiganbanaStatus) ?? 0;
        var threshold = raidRemainingMs > 0 && raidRemainingMs <= gcdMs + 500
            ? (HasStatus(frame, BurstPotionGuard.MedicatedStatusId) ? HiganbanaMedicatedBurstRefreshMs : HiganbanaBurstRefreshMs)
            : HiganbanaRefreshMs;
        return dotRemaining <= threshold;
    }

    internal static bool NeedsHiganbanaPrep(
        ICombatFrame frame,
        EntitySnapshot target,
        byte level,
        AcrTimelineView? timeline,
        long timelineNowMs,
        long fightRemainingMs,
        long downtimeInMs,
        long gcdMs,
        long raidRemainingMs,
        bool useAoeIaijutsu)
    {
        if (level < HiganbanaLevel || useAoeIaijutsu)
            return false;
        if (timeline is not null && target.DataId != 0 && timeline.IsDotBlacklisted(target.DataId))
            return false;

        var despawnMs = timeline is not null && target.DataId != 0 ? timeline.TargetDespawnMs(target.DataId) : null;
        var targetRemainingMs = despawnMs is { } despawn ? Math.Max(0, despawn - timelineNowMs) : long.MaxValue;
        var horizonMs = Math.Min(fightRemainingMs, Math.Min(downtimeInMs, targetRemainingMs));
        if (horizonMs < HiganbanaMinHorizonMs)
            return false;

        var dotRemaining = FrameQuery.OwnedStatusRemaining(frame, target.ObjectId, HiganbanaStatus) ?? 0;
        var prepThreshold = Math.Max(2L * gcdMs + 1_000L, raidRemainingMs > 0 && raidRemainingMs <= 2L * gcdMs + 500L ? HiganbanaBurstRefreshMs : HiganbanaRefreshMs);
        return dotRemaining <= prepThreshold;
    }

    internal static bool NearChargeCap(ActionStateSnapshot? action, long horizon) =>
        action is { CurrentCharges: { } charges, MaximumCharges: > 1 and { } max }
        && (charges >= max || charges == max - 1 && action.Value.NextChargeRemainingMs is > 0 and { } next && next <= horizon);

    internal static ResolverResult WeaponSkill(in ActionCatalogEntry action, ActionTarget hostile) =>
        IntentBuild.Gcd(action.Key, action.TargetCompatibility == ActionTargetCompatibility.Self ? ActionTarget.Self : hostile);

    internal static ResolverResult SelfGcd(in ActionCatalogEntry action) =>
        IntentBuild.Gcd(action.Key, ActionTarget.Self);

    internal static ResolverResult SelfOgcd(in ActionCatalogEntry action) =>
        IntentBuild.Ogcd(action.Key, target: ActionTarget.Self);

    internal static bool TryLevel(ICombatFrame frame, out byte level) =>
        RoutineGuard.TryActiveLevel(frame, JobId.Samurai, MinLevel, MaxLevel, out level);

    internal static bool Ready(ICombatFrame frame, in ActionCatalogEntry action, bool forecast = false)
    {
        var state = FrameQuery.Action(frame, action.Key);
        if (ActionReadyQuery.TryReadyResolved(state, action, frame.AoeDisabled, out var id)
            && Accepts(action, id))
            return true;

        return forecast
            && ActionReadyQuery.TryReadyByResolved(state, action,
                Math.Max(0, frame.ExecutionWindow.GcdRemainingMs ?? 0), frame.AoeDisabled, out var future)
            && Accepts(action, future);
    }

    internal static bool ReadyOnTarget(ICombatFrame frame, EntitySnapshot target, bool withinRange, in ActionCatalogEntry action, bool forecast = false) =>
        ReadyOnTarget(frame, action, target, withinRange, forecast);

    internal static bool ReadyOnTarget(ICombatFrame frame, in ActionCatalogEntry action, EntitySnapshot? target, bool withinRange, bool forecast = false) =>
        Ready(frame, action, forecast) && CanReach(frame, action, target, withinRange);

    internal static bool CanReach(ICombatFrame frame, in ActionCatalogEntry action, EntitySnapshot? target, bool withinRange) =>
        target is { } enemy
        && (enemy.IsHostile == true || FrameQuery.Action(frame, action.Key)?.NativeAcceptedTargetObjectId == enemy.ObjectId)
        && TargetQuery.CanReach(frame, action.Key, enemy.ObjectId, withinRange);

    internal bool IsPostCastPending(ICombatFrame frame, in SamuraiGauge gauge) =>
        _tracker.IsPostCastPending(frame, in gauge);

    internal static int PendingSubmittedKenkiCost(ICombatFrame frame)
    {
        var entries = frame.ExecutionHistory.Entries.Span;
        if (entries.IsEmpty)
            return 0;

        var sinceMs = frame.Header.SampledAtMs - KenkiGuardMs;
        Span<AttemptId> seenAttempts = stackalloc AttemptId[16];
        var seenCount = 0;
        var pending = 0;

        for (var i = entries.Length - 1; i >= 0; i--)
        {
            ref readonly var entry = ref entries[i];
            if (entry.OccurredAtMs < sinceMs)
                continue;
            if (entry.AttemptId != default && ContainsAttempt(seenAttempts[..seenCount], entry.AttemptId))
                continue;
            if (entry.AttemptId != default && seenCount < seenAttempts.Length)
                seenAttempts[seenCount++] = entry.AttemptId;

            if (entry.State == ExecutionHistoryState.Submitted
                || (entry.State == ExecutionHistoryState.Confirmed && entry.Evidence != ExecutionEvidenceKind.ActionEffect))
            {
                pending += KenkiCostOf(entry.ActionKey);
            }
        }

        return pending;
    }

    private static bool ContainsAttempt(ReadOnlySpan<AttemptId> seen, AttemptId id)
    {
        for (var i = 0; i < seen.Length; i++)
        {
            if (seen[i] == id)
                return true;
        }
        return false;
    }

    private static int KenkiCostOf(ActionCatalogKey key)
    {
        if (key == Zanshin.Key)
            return ZanshinCost;
        if (key == Senei.Key || key == Guren.Key || key == Shinten.Key || key == Kyuten.Key)
            return SeneiGurenCost;
        if (key == Gyoten.Key || key == Yaten.Key)
            return GyotenCost;
        return 0;
    }

    internal static bool HasStatus(ICombatFrame frame, uint statusId) =>
        FrameQuery.HasPlayerStatus(in frame, statusId);

    internal static long Remaining(ICombatFrame frame, uint statusId) =>
        StatusQuery.RemainingMs(frame, statusId);

    // 红莲与五剑的覆盖范围不同，按当前目标方向检查是否能顺劈第二个敌人。
    internal static bool GurenHitsAnotherEnemy(ICombatFrame frame, EntitySnapshot target)
    {
        if (frame.Player.PositionYalms is not { } origin || target.PositionYalms is not { } position)
            return false;

        var direction = position - origin;
        var facing = direction.X != 0 || direction.Z != 0
            ? MathF.Atan2(direction.X, direction.Z)
            : frame.Player.FacingRadians ?? float.NaN;
        var line = new AoeRect(origin, facing, LineLength, LineHalfWidth);
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity.ObjectId != target.ObjectId && TargetQuery.CanBeHitByAoe(entity) && line.Contains(entity))
                return true;
        }

        return false;
    }

    internal (int CircleHits, int GokenHits) NearbyTargets(ICombatFrame frame)
    {
        if (frame.Player.PositionYalms is not { } position)
            return default;

        var key1 = ((ulong)BitConverter.SingleToUInt32Bits(position.X) << 32) | BitConverter.SingleToUInt32Bits(position.Z);
        var key2 = BitConverter.SingleToUInt32Bits(position.Y);
        if (_aoeHitsMemo.TryGet(frame.Header, frame.Entities, key1, key2, out var cached))
            return cached;

        var circle5 = new AoeCircle(position, CircleRadius);
        var circle8 = new AoeCircle(position, GokenRadius);
        var hits5 = 0;
        var hits8 = 0;
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (!TargetQuery.CanBeHitByAoe(entity))
                continue;
            if (circle5.Contains(entity))
                hits5++;
            if (circle8.Contains(entity))
                hits8++;
        }

        return _aoeHitsMemo.Store(frame.Header, frame.Entities, (hits5, hits8), key1, key2);
    }
}
