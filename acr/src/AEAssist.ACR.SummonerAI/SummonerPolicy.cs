using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Summoner.SummonerActions;
using static AEAssist4.Jobs.Summoner.SummonerJobFacts;

namespace AEAssist.ACR.SummonerAI;

/// <summary>召唤师跨帧运行态、时间轴视图与公共帧查询；决策细节委托给 GCD/oGCD 优先级规则表。</summary>
internal sealed class SummonerPolicy(ICombatTimeline? timelineSource = null)
{
    internal const long FightEndDumpMs = 12_000;
    internal const long DowntimeDumpMs = 5_000;
    internal const long UrgentProcMs = 4_500;
    internal const long UrgentAttunementMs = 3_500;
    internal const long DemiDowntimeHoldMs = 8_500;

    private readonly AcrTimelineView _timeline = new();
    private readonly SummonerTracker _tracker = new();
    private FrameSliceMemo<EntitySnapshot, DungeonPackMetrics> _packMemo;
    private FrameSliceMemo<StatusSnapshot, long> _raidMemo;
    private GcdForecastMemo _gcdMemo;

    private readonly ref struct AdviceEvalState(SummonerPolicy policy, ICallbackContext? context)
    {
        public readonly SummonerPolicy Policy = policy;
        public readonly ICallbackContext? Context = context;
    }

    private readonly ref struct GcdEvalState(
        SummonerPolicy policy,
        byte level,
        SummonerGauge gauge,
        EntitySnapshot? aimedAt,
        int? circleHits5,
        int? circleHits8,
        ICallbackContext? context)
    {
        public readonly SummonerPolicy Policy = policy;
        public readonly byte Level = level;
        public readonly SummonerGauge Gauge = gauge;
        public readonly EntitySnapshot? AimedAt = aimedAt;
        public readonly int? CircleHits5 = circleHits5;
        public readonly int? CircleHits8 = circleHits8;
        public readonly ICallbackContext? Context = context;
    }

    private static readonly BurstWindowOptions BurstOptions = new(
        OpenerDelayMs: 5_000,
        SelfBurstDurationMs: 20_000,
        CarryHorizonMs: 5_000,
        ExcludePlayerSource: true,
        AllowNullBossInHighEndDuty: true,
        TimelineSettleDelayMs: 5_000,
        MinSettledWindowMs: 15_000);

    private static readonly CandidateTargetEvaluator<AdviceEvalState> GcdAdviceEvaluator = EvaluateGcdAdvice;
    private static readonly CandidateTargetEvaluator<AdviceEvalState> OgcdAdviceEvaluator = EvaluateOgcdAdvice;
    private static readonly GcdForecastEvaluator<GcdEvalState> GcdForecastEvaluator = EvaluateGcdForecast;

    internal AcrTimelineView Timeline => _timeline;

    internal SelfBurstCadenceSnapshot BurstCadence => _tracker.BurstCadence;

    public void Reset()
    {
        _timeline.Reset();
        _tracker.Reset();
        _packMemo.Reset();
        _raidMemo.Reset();
        _gcdMemo.Reset();
    }

    public void Observe(ICombatFrame frame)
    {
        _timeline.Refresh(timelineSource);
        _tracker.Observe(frame, _timeline);
    }

    internal void PublishMobilityLease(ICombatFrame frame, ICallbackContext context)
    {
        if (frame.Encounter.InCombat != true)
        {
            context.ClearMobilityLease();
            return;
        }

        var nowMs = TimelineNowMs(frame);
        var fightRemainingMs = _timeline.FightRemainingMs(nowMs);
        var reserveNow = frame.BurstDisabled || IsTimelineBurstHeld(nowMs, fightRemainingMs);
        AcrMobilityLeasePublisher.PublishBurstPoolOnlyRevoke(frame, context, reserveNow, actionId: 25835u);
    }

    private static readonly Func<ICombatFrame, EntitySnapshot, ActionCatalogKey, bool> CanAimGcdAdvice =
        static (frame, candidate, key) => SummonerTargeting.CanAim(frame, in candidate, key, key == CrimsonStrike.Key ? MeleeRange : AttackRange);

    public ResolverResult Gcd(ICombatFrame frame, ICallbackContext? context, out string? matchedRuleId)
    {
        var state = new AdviceEvalState(this, context);
        if (AoeTargetingHelper.TryResolveAdvice(
                frame,
                AttackRange,
                in state,
                GcdAdviceEvaluator,
                out var suggested,
                out matchedRuleId,
                CanAimGcdAdvice))
        {
            return suggested;
        }

        return PickGcd(frame, out matchedRuleId, context: context);
    }

    public ResolverResult Ogcd(ICombatFrame frame, ICallbackContext? context, out string? matchedRuleId)
    {
        var state = new AdviceEvalState(this, context);
        if (AoeTargetingHelper.TryResolveAdvice(
                frame,
                AttackRange,
                in state,
                OgcdAdviceEvaluator,
                out var suggested,
                out matchedRuleId))
        {
            return suggested;
        }

        return PickOgcd(frame, out matchedRuleId, context: context);
    }

    public ResolverResult IdleOgcd(ICombatFrame frame, ICallbackContext? context, out string? matchedRuleId)
    {
        var result = PickOgcd(frame, out var rawRuleId, context: context);
        return AcrResolverRouter.FilterIdleOgcd(in result, rawRuleId, out matchedRuleId);
    }

    internal ResolverResult PickGcd(ICombatFrame frame, out string? matchedRuleId, EntitySnapshot? aimedAt = null,
        int? circleHits5 = null, int? circleHits8 = null, bool forecast = false, ICallbackContext? context = null) =>
        PickGcd(
            frame,
            forecast ? GcdEvalMode.ForecastConstrained : GcdEvalMode.Execute,
            out matchedRuleId,
            aimedAt,
            circleHits5,
            circleHits8,
            context);

    internal ResolverResult PickGcd(ICombatFrame frame, GcdEvalMode mode, out string? matchedRuleId,
        EntitySnapshot? aimedAt = null, int? circleHits5 = null, int? circleHits8 = null, ICallbackContext? context = null)
    {
        if ((mode == GcdEvalMode.Execute && !frame.ExecutionWindow.CanSubmitGcd)
            || !TryState(frame, out var level, out var gauge))
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        if (mode == GcdEvalMode.Execute)
        {
            var ctx = SummonerContext.ForGcd(
                frame, this, level, gauge, aimedAt, circleHits5, circleHits8, mode, context);
            return SummonerGcdRules.Evaluate(in ctx, out matchedRuleId);
        }

        var targetKey = aimedAt?.ObjectId ?? 0UL;
        var extraFlags = PackGcdMemoFlags(frame, aimedAt.HasValue, circleHits5, circleHits8, context);
        var state = new GcdEvalState(this, level, gauge, aimedAt, circleHits5, circleHits8, context);
        return _gcdMemo.GetOrEvaluate(
            frame,
            targetKey,
            mode,
            extraFlags,
            in state,
            GcdForecastEvaluator,
            out matchedRuleId);
    }

    internal ResolverResult PickOgcd(ICombatFrame frame, out string? matchedRuleId, EntitySnapshot? aimedAt = null,
        int? circleHits5 = null, int? circleHits8 = null, ICallbackContext? context = null)
    {
        if (!TryState(frame, out var level, out var gauge) || frame.Encounter.InCombat != true
            || !TryAttackTarget(frame, aimedAt, out var target, out var native))
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        var ctx = SummonerContext.ForOgcd(
            frame, this, level, gauge, target, native, circleHits5, circleHits8, context);
        return SummonerOgcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    internal void RefreshTimeline() => _timeline.Refresh(timelineSource);

    internal long TimelineNowMs(ICombatFrame frame) => _tracker.TimelineNowMs(frame);

    internal BurstWindowSnapshot ReadBurstWindow(
        ICombatFrame frame,
        EntitySnapshot? target,
        long timelineNowMs,
        long activeRaidRemainingMs,
        bool inOwnBurst,
        long? ownMajorCdRemainingMs) =>
        BurstWindowSnapshot.Read(
            frame,
            target,
            _timeline,
            timelineNowMs,
            _tracker.BurstCadence,
            inOwnBurst,
            ownMajorCdRemainingMs,
            in BurstOptions,
            cachedRaidRemainingMs: activeRaidRemainingMs);

    internal bool IsAetherflowSpendPending(ICombatFrame frame, int currentStacks) =>
        _tracker.IsAetherflowSpendPending(frame, currentStacks);

    internal bool IsTimelineBurstHeld(long nowMs, long fightRemainingMs)
    {
        if (!_timeline.HasBurstWindows || _timeline.IsBurstAllowed(nowMs))
            return false;
        var nextIn = _timeline.NextAllowedBurstInMs(nowMs);
        return nextIn <= 35_000 && (fightRemainingMs == long.MaxValue || fightRemainingMs > nextIn + 10_000);
    }

    internal long EffectiveSearingLightCooldown(long rawSearingCd, long nowMs, long fightRemainingMs)
    {
        if (!IsTimelineBurstHeld(nowMs, fightRemainingMs))
            return rawSearingCd;
        return Math.Max(rawSearingCd, _timeline.NextAllowedBurstInMs(nowMs));
    }

    internal bool NoTargetBeforeProcExpires(long nowMs, long remainingMs, long gcdRemainingMs)
    {
        if (remainingMs <= 0)
            return false;

        var schedule = _timeline.HasFacts ? timelineSource?.Current : null;
        if (schedule is null)
            return false;

        var nextGcdInMs = Math.Max(0L, gcdRemainingMs) + NormalRecastMs;
        if (nextGcdInMs >= remainingMs)
            return true;

        var segments = schedule.Segments;
        for (var i = 0; i < segments.Count; i++)
        {
            var seg = segments[i];
            if ((seg.Window & (TimelineWindowFlags.Untargetable | TimelineWindowFlags.Invulnerable
                    | TimelineWindowFlags.ActionLocked | TimelineWindowFlags.PlayerDead)) == 0)
            {
                continue;
            }

            if (seg.StartMs - nowMs <= nextGcdInMs && seg.EndMs - nowMs >= remainingMs - 500)
                return true;
        }

        var targets = schedule.Targets;
        if (targets.Count == 0)
            return false;

        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            if (target.SpawnMs - nowMs >= remainingMs || target.DespawnMs - nowMs <= nextGcdInMs)
                continue;
            var intervals = target.Targetable;
            if (intervals.Count == 0)
                return false;
            for (var j = 0; j < intervals.Count; j++)
            {
                if (intervals[j].StartMs - nowMs < remainingMs - 500 && intervals[j].EndMs - nowMs > nextGcdInMs)
                    return false;
            }
        }

        return true;
    }

    internal DungeonPackMetrics MeasurePack(ICombatFrame frame, in EntitySnapshot target)
    {
        if (!DungeonTrashQuery.IsDungeonTrash(frame, in target))
            return new(false, 0, 100f, 100f);

        return FrameMemo.GetDungeonPack(ref _packMemo, frame, in target);
    }

    internal long GetRaidBuffRemainingMs(ICombatFrame frame, ulong targetObjectId) =>
        FrameMemo.GetRaidBuffRemainingMs(ref _raidMemo, frame, targetObjectId, excludePlayerSource: true);

    internal static bool TryState(ICombatFrame frame, out byte level, out SummonerGauge gauge)
    {
        gauge = frame.JobGauge?.Summoner ?? default;
        return RoutineGuard.TryActiveLevel(frame, JobId.Summoner, MinLevel, MaxLevel, out level)
            && frame.JobGauge?.Summoner is not null;
    }

    internal static bool Ready(ICombatFrame frame, in ActionCatalogEntry action, ulong? native = null, bool forecast = false)
    {
        var state = FrameQuery.Action(frame, action.Key);
        if (ActionReadyQuery.TryReadyResolved(frame, state, action, frame.AoeDisabled, out var current, ignoreGcdRetryDeferral: forecast)
            && current == action.CanonicalId && ActionReadyQuery.AcceptsNativeTarget(state, native))
            return true;
        return forecast && ActionReadyQuery.TryReadyByResolved(state, action,
            Math.Max(0, frame.ExecutionWindow.GcdRemainingMs ?? 0), frame.AoeDisabled, out var future, native)
            && future == action.CanonicalId
            && HasGcdForecastPrerequisite(frame, action, future);
    }

    // 共享 GCD 的奥义、毁绝与三蛮神召唤在复唱转好时不能证明已满足前置条件。仅在按冷却前瞻时补查状态或量谱，保留当前帧的可用判定。
    private static bool HasGcdForecastPrerequisite(ICombatFrame frame, in ActionCatalogEntry action, uint actionId)
    {
        if (actionId == CrimsonStrike.CanonicalId)
            return HasStatus(frame, CrimsonStrikeReadyStatus);
        if (actionId == CrimsonCyclone.CanonicalId)
            return HasStatus(frame, IfritsFavorStatus);
        if (actionId == Slipstream.CanonicalId)
            return HasStatus(frame, GarudasFavorStatus);
        if (actionId == RuinIV.CanonicalId)
            return HasStatus(frame, FurtherRuinStatus);
        if (action.Key == SummonRuby.Key)
            return frame.JobGauge?.Summoner is { HasCarbuncle: true, SummonRemainingMs: <= 0, IsIfritReady: true };
        if (action.Key == SummonTopaz.Key)
            return frame.JobGauge?.Summoner is { HasCarbuncle: true, SummonRemainingMs: <= 0, IsTitanReady: true };
        if (action.Key == SummonEmerald.Key)
            return frame.JobGauge?.Summoner is { HasCarbuncle: true, SummonRemainingMs: <= 0, IsGarudaReady: true };
        return true;
    }

    internal static bool TryReadyResolvedAny(ICombatFrame frame, in ActionCatalogEntry action, ulong? native, bool forecast, out uint resolvedId)
    {
        var state = FrameQuery.Action(frame, action.Key);
        if (ActionReadyQuery.TryReadyResolved(frame, state, action, frame.AoeDisabled, out resolvedId, ignoreGcdRetryDeferral: forecast)
            && ActionReadyQuery.AcceptsNativeTarget(state, native))
            return true;
        return forecast && ActionReadyQuery.TryReadyByResolved(state, action,
            Math.Max(0, frame.ExecutionWindow.GcdRemainingMs ?? 0), frame.AoeDisabled, out resolvedId, native)
            && HasGcdForecastPrerequisite(frame, action, resolvedId);
    }

    internal static bool TryAttackTarget(ICombatFrame frame, EntitySnapshot? aimedAt, out EntitySnapshot target, out ulong? native)
    {
        if (aimedAt is not { } candidate)
        {
            if (!TargetQuery.TryAttackTarget(frame, out target, out native, AttackRange)
                || !TargetQuery.CanReach(frame, Ruin.Key, target.ObjectId,
                    FrameQuery.HitboxDistanceYalms(frame.Player, target) is not > AttackRange))
            {
                target = default;
                native = null;
                return false;
            }

            return true;
        }

        target = candidate;
        native = candidate.IsHostile == true ? null : candidate.ObjectId;
        return TargetQuery.CanReach(frame, Ruin.Key, target.ObjectId,
            FrameQuery.HitboxDistanceYalms(frame.Player, target) is not > AttackRange);
    }

    internal static bool IsDyingDungeonBoss(ICombatFrame frame, in EntitySnapshot target, in DungeonPackMetrics pack,
        long fightRemainingMs, bool saveBurst) =>
        saveBurst
        && frame.Encounter.IsDungeon == true
        && fightRemainingMs == long.MaxValue
        && target.IsDummy != true
        && !pack.IsDungeonTrash
        && FrameQuery.HpPercent(target) is <= 5;

    internal static bool CanReachMelee(ICombatFrame frame, in EntitySnapshot target) =>
        TargetQuery.CanReach(frame, CrimsonStrike.Key, target, MeleeRange);

    internal static int CircleHits(ICombatFrame frame, in EntitySnapshot target, float radius, int? presetHits) =>
        frame.AoeDisabled ? 1 : presetHits ?? TargetQuery.CountHostileInCircle(frame.Entities.Span, target.PositionYalms, radius);

    internal static long DemiCooldown(ICombatFrame frame)
    {
        if (FrameQuery.Action(frame, SummonSolarBahamut.Key) is { IsUnlocked: true, CooldownRemainingMs: { } solarMs })
            return Math.Max(0, solarMs);
        if (FrameQuery.Action(frame, SummonBahamut.Key) is { IsUnlocked: true, CooldownRemainingMs: { } bahamutMs })
            return Math.Max(0, bahamutMs);
        if (FrameQuery.Action(frame, DreadwyrmTrance.Key) is { IsUnlocked: true, CooldownRemainingMs: { } tranceMs })
            return Math.Max(0, tranceMs);
        if (FrameQuery.Action(frame, Aethercharge.Key) is { IsUnlocked: true, CooldownRemainingMs: { } chargeMs })
            return Math.Max(0, chargeMs);
        return DemiRecastMs;
    }

    internal static long SearingLightCooldown(ICombatFrame frame) =>
        FrameQuery.Action(frame, SearingLight.Key) is { IsUnlocked: true, CooldownRemainingMs: { } ms }
            ? ms : SearingLightRecastMs;

    internal static long Remaining(ICombatFrame frame, uint status) =>
        FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, status) ?? 0;

    internal static bool HasStatus(ICombatFrame frame, uint status) =>
        FrameQuery.HasOwnedPlayerStatus(in frame, status);

    internal static ResolverResult SelfGcd(in ActionCatalogEntry action) => IntentBuild.Gcd(action.Key, ActionTarget.Self);
    internal static ResolverResult Hit(in ActionCatalogEntry action) => IntentBuild.Gcd(action.Key);
    internal static ResolverResult SelfOgcd(in ActionCatalogEntry action, bool allowIdle = false) =>
        ResolverResult.Execute(IntentBuild.Ogcd(action.Key, target: ActionTarget.Self).Intent with { AllowIdleOgcd = allowIdle });
    internal static ResolverResult Strike(in ActionCatalogEntry action) => IntentBuild.Ogcd(action.Key);

    private static ResolverResult EvaluateGcdAdvice(
        ICombatFrame frame,
        in EntitySnapshot candidate,
        in AdviceEvalState state,
        out string? matchedRuleId) =>
        state.Policy.PickGcd(frame, out matchedRuleId, candidate, context: state.Context);

    private static ResolverResult EvaluateOgcdAdvice(
        ICombatFrame frame,
        in EntitySnapshot candidate,
        in AdviceEvalState state,
        out string? matchedRuleId) =>
        state.Policy.PickOgcd(frame, out matchedRuleId, candidate, context: state.Context);

    private static ResolverResult EvaluateGcdForecast(
        ICombatFrame frame,
        GcdEvalMode mode,
        ulong _,
        in GcdEvalState state,
        out string? matchedRuleId)
    {
        var ctx = SummonerContext.ForGcd(
            frame,
            state.Policy,
            state.Level,
            state.Gauge,
            state.AimedAt,
            state.CircleHits5,
            state.CircleHits8,
            mode,
            state.Context);
        return SummonerGcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    private static ulong PackGcdMemoFlags(
        ICombatFrame frame,
        bool hasAimedAt,
        int? circleHits5,
        int? circleHits8,
        ICallbackContext? context)
    {
        var flags = (hasAimedAt ? 1UL : 0UL)
            | (frame.AoeDisabled ? 1UL << 1 : 0UL)
            | (frame.BurstDisabled ? 1UL << 2 : 0UL)
            | (frame.HoldCasts ? 1UL << 3 : 0UL)
            | (frame.IsProactiveAttack ? 1UL << 4 : 0UL)
            | (frame.Player.IsMoving == true ? 1UL << 5 : 0UL)
            | (frame.Encounter.InCombat == true ? 1UL << 6 : 0UL)
            | (!frame.DungeonSaveBurstDisabled ? 1UL << 7 : 0UL)
            | (SettingQuery.ReadBoolOrDefault(context, SummonerSettings.AutoCrimsonCyclone, true) ? 1UL << 8 : 0UL)
            | (SettingQuery.ReadBoolOrDefault(context, SummonerSettings.HoldCrimsonCycloneWhileMoving, true) ? 1UL << 9 : 0UL)
            | (SettingQuery.ReadBoolOrDefault(context, SummonerSettings.CrimsonCycloneMeleeOnly, false) ? 1UL << 10 : 0UL);
        var h5 = circleHits5.HasValue ? (ulong)Math.Clamp(circleHits5.Value + 1, 1, 255) : 0UL;
        var h8 = circleHits8.HasValue ? (ulong)Math.Clamp(circleHits8.Value + 1, 1, 255) : 0UL;
        var gcdRem = (ulong)(uint)Math.Max(0, frame.ExecutionWindow.GcdRemainingMs ?? 0) & 0xFFFFFUL;
        return flags | (h5 << 11) | (h8 << 19) | (gcdRem << 27);
    }
}
