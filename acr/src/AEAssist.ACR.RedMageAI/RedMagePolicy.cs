using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.RedMage.RedMageActions;
using static AEAssist4.Jobs.RedMage.RedMageJobFacts;

namespace AEAssist.ACR.RedMageAI;

/// <summary>国服 7.58 赤魔法师跨帧运行态、共享魔元/目标辅助与 GCD/oGCD 入口调度。</summary>
internal sealed class RedMagePolicy(ICombatTimeline? timelineSource = null)
{

    private readonly struct AdviceEvalState(RedMagePolicy policy, ICallbackContext? context)
    {
        public readonly RedMagePolicy Policy = policy;
        public readonly ICallbackContext? Context = context;
    }

    private readonly struct ForecastEvalState(
        RedMagePolicy policy,
        ICallbackContext? context,
        EntitySnapshot? aimedAt,
        int? circleHits,
        int? coneHits)
    {
        public readonly RedMagePolicy Policy = policy;
        public readonly ICallbackContext? Context = context;
        public readonly EntitySnapshot? AimedAt = aimedAt;
        public readonly int? CircleHits = circleHits;
        public readonly int? ConeHits = coneHits;
    }

    private static readonly CandidateTargetEvaluator<AdviceEvalState> GcdAdviceEvaluator = EvaluateGcdAdvice;
    private static readonly CandidateTargetEvaluator<AdviceEvalState> OgcdAdviceEvaluator = EvaluateOgcdAdvice;
    private static readonly GcdForecastEvaluator<ForecastEvalState> ForecastEvaluator = EvaluateGcdForecast;

    internal const uint VerraiseMpCost = 2_400u;
    internal const uint VercureMpCost = 500u;
    private const uint RaisePendingSpecialStatus = 1140u;
    private const uint ResurrectionRestrictedStatus = 3380u;
    private const long RaiseDebounceMs = 1_000L;
    private const long CoHealerInstantSkipRemainingMs = 2_500L;
    private const int CoHealerContestPenalty = 100;

    private static readonly BurstWindowOptions BurstOptions = new(ExcludePlayerSource: true);

    private readonly AcrTimelineView _timeline = new();
    private readonly RedMageTracker _tracker = new();
    private FrameSliceMemo<EntitySnapshot, DungeonPackMetrics> _packMemo;
    private FrameSliceMemo<StatusSnapshot, long> _raidMemo;
    private GcdForecastMemo _gcdForecastMemo;

    /// <summary>重置跨帧追踪态、时间轴视图与单帧缓存。</summary>
    public void Reset()
    {
        _timeline.Reset();
        _tracker.Reset();
        _packMemo.Reset();
        _raidMemo.Reset();
        _gcdForecastMemo.Reset();
    }

    /// <summary>在每帧更新时刷新时间轴视图并推进跨帧状态追踪器。</summary>
    public void Observe(ICombatFrame frame, ICallbackContext? context = null)
    {
        _timeline.Refresh(timelineSource);
        _tracker.Observe(frame, context, _timeline);
    }

    /// <summary>评估当前帧 GCD 动作。</summary>
    public ResolverResult Gcd(ICombatFrame frame, ICallbackContext? context = null) =>
        Gcd(frame, context, out _);

    private static readonly Func<ICombatFrame, EntitySnapshot, ActionCatalogKey, bool> CanAimAdvice =
        static (frame, candidate, key) => RedMageTargeting.CanAim(frame, in candidate, key);

    /// <summary>评估当前帧 GCD 动作并输出命中的稳定规则标识。</summary>
    internal ResolverResult Gcd(ICombatFrame frame, ICallbackContext? context, out string? ruleId)
    {
        var adviceState = new AdviceEvalState(this, context);
        var result = AoeTargetingHelper.TryResolveAdvice(
                frame,
                SpellRange,
                in adviceState,
                GcdAdviceEvaluator,
                out var suggested,
                out ruleId,
                CanAimAdvice)
            ? suggested
            : EvaluateGcd(frame, aimedAt: null, circleHits: null, coneHits: null, GcdEvalMode.Execute, context, out ruleId);

        var dualcastPending = _tracker.Snapshot.IsDualcastPending(frame.Header.SampledAtMs)
            && !HasStatus(frame, DualcastStatus);
        if (result.Outcome == ResolverOutcome.NoDecision
            && !dualcastPending
            && frame.ExecutionWindow is { CanSubmitIdleOgcd: true, CanSubmitOgcd: false, OgcdQueueOpen: true }
            && PickOgcd(frame, aimedAt: null, circleHits: null, context: context, out var idleRuleId) is { Outcome: ResolverOutcome.Execute } idleOgcd
            && (idleOgcd.Intent.ActionKey != Acceleration.Key
                && (idleOgcd.Intent.ActionKey != Swiftcast.Key || idleRuleId == RedMageOgcdRules.RaiseSwiftcastRuleId)
                || frame.Player.IsMoving == true))
        {
            result = ResolverResult.Execute(idleOgcd.Intent with { AllowIdleOgcd = true });
            ruleId = idleRuleId;
        }

        return result;
    }

    /// <summary>脱战且非倒计时期间评估自动赤复活（含即刻与赤治疗起手连续咏唱准备）。</summary>
    internal ResolverResult PullRaise(ICombatFrame frame, ICallbackContext? context, out string? ruleId)
    {
        ruleId = null;
        if (frame.Encounter.InCombat == true
            || frame.Encounter.CountdownRemainingMs is >= 0
            || frame.Encounter.IsPvp == true
            || !TryState(frame, out var level, out var gauge))
        {
            return ResolverResult.NoDecision;
        }

        var trackerSnapshot = _tracker.Snapshot;
        var ctx = new RedMageContext(
            frame,
            context,
            this,
            level,
            in gauge,
            hasAttackTarget: false,
            target: default,
            nativeTarget: null,
            GcdEvalMode.Execute,
            isOgcd: false,
            aimedAt: null,
            circleHitsInput: null,
            coneHitsInput: null,
            in trackerSnapshot);

        if (!TryFindRaiseTarget(in ctx, out var targetId))
            return ResolverResult.NoDecision;

        var window = frame.ExecutionWindow;
        if ((ctx.Dualcast || ctx.Swift) && window.CanSubmitGcd)
        {
            ruleId = "rdm.pull.verraise";
            return IntentBuild.Gcd(Verraise.Key, ActionTarget.ForObjectId(targetId));
        }

        if (ctx.DualcastPending || PendingEffectQuery.IsActionOnDebounce(frame, Swiftcast.Key, 1_500))
            return ResolverResult.NoDecision;

        if ((window.CanSubmitOgcd || window.CanSubmitIdleOgcd)
            && ctx.Level >= SwiftcastLevel
            && !ctx.Dualcast
            && !ctx.Swift
            && !ctx.Accel
            && ctx.ReadySelf(Swiftcast))
        {
            ruleId = "rdm.pull.raise-swiftcast";
            return ResolverResult.Execute(IntentBuild.Ogcd(Swiftcast.Key, target: ActionTarget.Self).Intent with { AllowIdleOgcd = true });
        }

        if (window.CanSubmitGcd
            && !ctx.CannotHardcast
            && ctx.Level >= VercureLevel
            && ctx.ReadySelf(Vercure)
            && (!frame.Player.CurrentMp.HasValue || ctx.Mp >= VerraiseMpCost + VercureMpCost))
        {
            ruleId = "rdm.pull.raise-vercure";
            return IntentBuild.Gcd(Vercure.Key, ActionTarget.Self);
        }

        return ResolverResult.NoDecision;
    }

    /// <summary>评估当前帧 oGCD 动作。</summary>
    public ResolverResult Ogcd(ICombatFrame frame, ICallbackContext? context = null) =>
        Ogcd(frame, context, out _);

    /// <summary>评估当前帧 oGCD 动作并输出命中的稳定规则标识。</summary>
    public ResolverResult Ogcd(ICombatFrame frame, ICallbackContext? context, out string? ruleId)
    {
        var adviceState = new AdviceEvalState(this, context);
        return AoeTargetingHelper.TryResolveAdvice(
                frame,
                SpellRange,
                in adviceState,
                OgcdAdviceEvaluator,
                out var suggested,
                out ruleId)
            ? suggested
            : PickOgcd(frame, aimedAt: null, circleHits: null, context: context, out ruleId);
    }

    /// <summary>在不可正常织入但允许空闲能力技时评估移动空闲 oGCD 动作。</summary>
    public ResolverResult IdleOgcd(ICombatFrame frame, ICallbackContext? context = null) =>
        IdleOgcd(frame, context, out _);

    /// <summary>在不可正常织入但允许空闲能力技时评估移动空闲 oGCD 动作并输出规则标识。</summary>
    public ResolverResult IdleOgcd(ICombatFrame frame, ICallbackContext? context, out string? ruleId)
    {
        var ogcdResult = PickOgcd(frame, aimedAt: null, circleHits: null, context: context, out var ogcdRuleId);
        return AcrResolverRouter.FilterIdleOgcd(in ogcdResult, ogcdRuleId, out ruleId);
    }

    /// <summary>经单帧多模态缓存查询或求值指定模态下的 GCD 预测结果。</summary>
    internal ResolverResult ForecastGcd(
        ICombatFrame frame,
        GcdEvalMode mode,
        EntitySnapshot? aimedAt = null,
        int? circleHits = null,
        int? coneHits = null,
        ICallbackContext? context = null) =>
        ForecastGcd(frame, mode, aimedAt, circleHits, coneHits, context, out _);

    /// <summary>经单帧多模态缓存查询或求值指定模态下的 GCD 预测结果并输出规则标识。</summary>
    internal ResolverResult ForecastGcd(
        ICombatFrame frame,
        GcdEvalMode mode,
        EntitySnapshot? aimedAt,
        int? circleHits,
        int? coneHits,
        ICallbackContext? context,
        out string? matchedRuleId)
    {
        var targetKey = aimedAt?.ObjectId ?? frame.CurrentTarget.ObjectId ?? 0UL;
        var saveBurst = !frame.DungeonSaveBurstDisabled;
        var holdComboOutOfRange = SettingQuery.ReadBoolOrDefault(context, RedMageSettings.HoldComboOutOfRange, false);
        var autoReprise = SettingQuery.ReadBoolOrDefault(context, RedMageSettings.AutoReprise, true);
        var extraFlags = (aimedAt.HasValue ? 1UL : 0UL)
            | (saveBurst ? 2UL : 0UL)
            | (((ulong)(uint)((circleHits ?? -1) + 1) & 0xFFFFUL) << 2)
            | (((ulong)(uint)((coneHits ?? -1) + 1) & 0xFFFFUL) << 18)
            | (holdComboOutOfRange ? 1UL << 34 : 0UL)
            | (autoReprise ? 1UL << 35 : 0UL);
        var state = new ForecastEvalState(this, context, aimedAt, circleHits, coneHits);
        return _gcdForecastMemo.GetOrEvaluate(
            frame,
            targetKey,
            mode,
            extraFlags,
            in state,
            ForecastEvaluator,
            out matchedRuleId);
    }

    /// <summary>路由 GCD 决策与目标前瞻评估至 <see cref="RedMageGcdRules.Evaluate"/>。</summary>
    internal ResolverResult PickGcd(
        ICombatFrame frame,
        EntitySnapshot? aimedAt = null,
        int? circleHits = null,
        int? coneHits = null,
        bool forecast = false,
        ICallbackContext? context = null) =>
        forecast
            ? ForecastGcd(frame, GcdEvalMode.ForecastConstrained, aimedAt, circleHits, coneHits, context, out _)
            : EvaluateGcd(frame, aimedAt, circleHits, coneHits, GcdEvalMode.Execute, context, out _);

    private ResolverResult EvaluateGcd(
        ICombatFrame frame,
        EntitySnapshot? aimedAt,
        int? circleHits,
        int? coneHits,
        GcdEvalMode mode,
        ICallbackContext? context,
        out string? matchedRuleId)
    {
        if ((mode == GcdEvalMode.Execute && !frame.ExecutionWindow.CanSubmitGcd)
            || !TryState(frame, out var level, out var gauge))
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        var hasTarget = TryAttackTarget(frame, aimedAt, out var target, out var native);
        if (!hasTarget && mode != GcdEvalMode.Execute)
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        var trackerSnapshot = _tracker.Snapshot;
        var ctx = new RedMageContext(
            frame,
            context,
            this,
            level,
            in gauge,
            hasTarget,
            in target,
            native,
            mode,
            isOgcd: false,
            aimedAt,
            circleHits,
            coneHits,
            in trackerSnapshot);
        return RedMageGcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    /// <summary>路由 oGCD 决策与目标前瞻评估至 <see cref="RedMageOgcdRules.Evaluate"/>。</summary>
    internal ResolverResult PickOgcd(
        ICombatFrame frame,
        EntitySnapshot? aimedAt = null,
        int? circleHits = null,
        ICallbackContext? context = null) =>
        PickOgcd(frame, aimedAt, circleHits, context, out _);

    internal ResolverResult PickOgcd(
        ICombatFrame frame,
        EntitySnapshot? aimedAt,
        int? circleHits,
        ICallbackContext? context,
        out string? matchedRuleId)
    {
        if (!TryState(frame, out var level, out var gauge)
            || frame.Encounter.InCombat != true)
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        var hasTarget = TryAttackTarget(frame, aimedAt, out var target, out var native);
        var trackerSnapshot = _tracker.Snapshot;
        var ctx = new RedMageContext(
            frame,
            context,
            this,
            level,
            in gauge,
            hasAttackTarget: hasTarget,
            in target,
            native,
            GcdEvalMode.Execute,
            isOgcd: true,
            aimedAt,
            circleHits,
            coneHitsInput: null,
            in trackerSnapshot);

        if (!hasTarget)
        {
            var raiseSwift = RedMageOgcdRules.RaiseSwiftcastRule(in ctx);
            matchedRuleId = raiseSwift.Outcome == ResolverOutcome.Execute ? RedMageOgcdRules.RaiseSwiftcastRuleId : null;
            return raiseSwift;
        }

        return RedMageOgcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    private static ResolverResult EvaluateGcdAdvice(
        ICombatFrame frame,
        in EntitySnapshot candidate,
        in AdviceEvalState state,
        out string? matchedRuleId) =>
        state.Policy.EvaluateGcd(
            frame,
            candidate,
            circleHits: null,
            coneHits: null,
            GcdEvalMode.Execute,
            state.Context,
            out matchedRuleId);

    private static ResolverResult EvaluateOgcdAdvice(
        ICombatFrame frame,
        in EntitySnapshot candidate,
        in AdviceEvalState state,
        out string? matchedRuleId) =>
        state.Policy.PickOgcd(frame, candidate, circleHits: null, state.Context, out matchedRuleId);

    private static ResolverResult EvaluateGcdForecast(
        ICombatFrame frame,
        GcdEvalMode mode,
        ulong extraFlags,
        in ForecastEvalState state,
        out string? matchedRuleId) =>
        state.Policy.EvaluateGcd(
            frame,
            state.AimedAt,
            state.CircleHits,
            state.ConeHits,
            mode,
            state.Context,
            out matchedRuleId);

    internal AcrTimelineView RefreshTimeline()
    {
        _timeline.Refresh(timelineSource);
        return _timeline;
    }

    internal long GetRaidBuffRemainingMs(ICombatFrame frame, ulong targetObjectId) =>
        FrameMemo.GetRaidBuffRemainingMs(ref _raidMemo, frame, targetObjectId, excludePlayerSource: true);

    internal void PublishMobilityLease(ICombatFrame frame, ICallbackContext context)
    {
        if (frame.Encounter.InCombat != true)
        {
            context.ClearMobilityLease();
            return;
        }

        var hasTarget = TargetQuery.TryAttackTarget(frame, out var targetEntity, out _);
        EntitySnapshot? target = hasTarget ? targetEntity : null;
        var trackerSnap = _tracker.Snapshot;
        var timelineNowMs = TimelineNowMs(frame, in trackerSnap);
        var inOwnBurst = Remaining(frame, EmboldenSelfStatus) > 0;
        var cadence = trackerSnap.BurstCadence;
        var burst = ReadBurstWindow(frame, target, timelineNowMs, in cadence, inOwnBurst, EmboldenCooldown(frame));
        // 通配赤魔法师全部带威力位移（短兵相接 7506u / 移转 7515u），允许返场/避险/后撤。
        AcrMobilityLeasePublisher.PublishDamagingGapCloserPolicy(
            frame,
            context,
            in burst,
            actionId: 0u,
            minChargesToReserveOutsideBurst: 1,
            allowEarlyWhenCappedOrOutOfMelee: true,
            allowedUsage: MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade | MobilityUsageFlags.Backstep);
    }

    internal BurstWindowSnapshot ReadBurstWindow(
        ICombatFrame frame,
        EntitySnapshot? target,
        long timelineNowMs,
        in SelfBurstCadenceSnapshot cadence,
        bool inOwnBurst,
        long? emboldenCdRemainingMs) =>
        BurstWindowSnapshot.Read(
            frame,
            target,
            _timeline,
            timelineNowMs,
            in cadence,
            inOwnBurst,
            emboldenCdRemainingMs,
            in BurstOptions,
            cachedRaidRemainingMs: target is { } t ? GetRaidBuffRemainingMs(frame, t.ObjectId) : 0L);

    internal DungeonPackMetrics MeasurePack(ICombatFrame frame, in EntitySnapshot target)
    {
        if (!DungeonTrashQuery.IsDungeonTrash(frame, in target))
            return new(false, 0, 100f, 100f);

        return FrameMemo.GetDungeonPack(ref _packMemo, frame, in target);
    }

    internal bool NoTargetBeforeProcExpires(long nowMs, long remainingMs, long gcdRemainingMs)
    {
        if (timelineSource?.Current?.Targets is not { Count: > 0 } targets)
            return false;

        var nextGcdInMs = gcdRemainingMs + EnchantedMeleeShortRecastMs;
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            if (target.SpawnMs - nowMs >= remainingMs || target.DespawnMs - nowMs <= nextGcdInMs)
                continue;
            var intervals = target.Targetable;
            if (intervals.Count == 0)
                return false;
            for (var j = 0; j < intervals.Count; j++)
                if (intervals[j].StartMs - nowMs < remainingMs && intervals[j].EndMs - nowMs > nextGcdInMs)
                    return false;
        }
        return true;
    }

    internal long TimelineNowMs(ICombatFrame frame, in RedMageTrackerSnapshot tracker) =>
        tracker.TimelineNowMs(frame, _timeline.HasFacts);

    internal bool IsTimelineBurstHeld(long nowMs, long fightRemainingMs)
    {
        if (!_timeline.HasBurstWindows || _timeline.IsBurstAllowed(nowMs))
            return false;
        var nextIn = _timeline.NextAllowedBurstInMs(nowMs);
        return nextIn <= 35_000 && (fightRemainingMs == long.MaxValue || fightRemainingMs > nextIn + 10_000);
    }

    internal static bool ShortCooldownSoon(ICombatFrame frame, long horizon) =>
        (FrameQuery.Action(frame, Fleche.Key) is { IsUnlocked: true, CooldownRemainingMs: > 0 and var f } && f <= horizon)
        || (FrameQuery.Action(frame, ContreSixte.Key) is { IsUnlocked: true, CooldownRemainingMs: > 0 and var c } && c <= horizon);

    internal static bool ShortCooldownSoonOrReady(ICombatFrame frame, long horizon) =>
        (FrameQuery.Action(frame, Fleche.Key) is { IsUnlocked: true, CooldownRemainingMs: >= 0 and var f } && f <= horizon)
        || (FrameQuery.Action(frame, ContreSixte.Key) is { IsUnlocked: true, CooldownRemainingMs: >= 0 and var c } && c <= horizon);

    internal static long ThirdBladeWeaveLeadMs(ICombatFrame frame)
    {
        var window = frame.ExecutionWindow;
        var lockMs = Math.Max(600L, window.WeaveLockBudgetMs ?? 600);
        var reserve = 2 * lockMs + (window.EstimatedLatencyMs ?? 0) + (window.SafetyMarginMs ?? 0);
        var latest = Math.Max(0L, EnchantedRedoublementRecastMs - reserve);
        return Math.Max(0L, window.GcdRemainingMs ?? 0) + 2L * EnchantedMeleeShortRecastMs + latest;
    }

    /// <summary>读取布尔设置项；未配置时返回默认值。</summary>
    internal static bool ReadBoolSetting(ICallbackContext? context, string key, bool fallback = true) =>
        SettingQuery.ReadBoolOrDefault(context, key, fallback);

    /// <summary>查询倒地队友首次被观测为死亡的采样时刻（毫秒）。</summary>
    internal bool TryGetDeadSinceMs(ulong objectId, out long firstDeadAtMs) =>
        _tracker.TryGetDeadSinceMs(objectId, out firstDeadAtMs);

    /// <summary>读取自动赤复活延迟（毫秒，兼容浮点秒与整数秒，约束在 0–10 秒）。</summary>
    internal static long ReadRaiseDelayMs(ICallbackContext? context)
    {
        if (context is not null && context.TryGetSetting(RedMageSettings.RaiseDelaySec, out var value))
        {
            if (value.Kind == SettingValueKind.FiniteDouble && double.IsFinite(value.Number))
                return (long)Math.Round(Math.Clamp(value.Number, 0d, RedMageSettings.MaxRaiseDelaySec) * 1_000d);
            if (value.Kind == SettingValueKind.Int64)
            {
                var sec = SettingQuery.ReadIntOrDefault(context, RedMageSettings.RaiseDelaySec, (int)RedMageSettings.DefaultRaiseDelaySec);
                return Math.Clamp(sec, 0, (int)RedMageSettings.MaxRaiseDelaySec) * 1_000L;
            }
        }

        return (long)Math.Round(RedMageSettings.DefaultRaiseDelaySec * 1_000d);
    }

    /// <summary>校验赤复活动作在当前帧是否已解锁、资源足够且处于可用/可入队复唱窗内。</summary>
    internal static bool IsVerraiseActionReady(ICombatFrame frame)
    {
        if (frame.Player.CurrentMp is { } mp && mp < VerraiseMpCost)
            return false;

        if (FrameQuery.Action(frame, Verraise.Key) is not
            {
                Availability: Availability.Available,
                IsUnlocked: true,
                ResolvedId: var resolved
            } state
            || resolved != Verraise.CanonicalId
            || state.IsResourceSufficient == false)
        {
            return false;
        }

        if (state.IsUsable == true || state.IsOffCooldown == true)
            return true;

        var gcdRemaining = Math.Max(0L, frame.ExecutionWindow.GcdRemainingMs ?? 0L);
        return state.CooldownRemainingMs is >= 0 and var cd && cd <= gcdRemaining + 1;
    }

    /// <summary>
    /// 按赤复活开关、延迟、魔三连保护、状态与射程过滤，选出优先级最高的可复活倒地队友（治疗 &gt; 坦克 &gt; 其他）。
    /// </summary>
    internal static bool TryFindRaiseTarget(in RedMageContext ctx, out ulong targetId)
    {
        targetId = 0;
        var frame = ctx.Frame;
        var playerId = frame.Player.ObjectId;
        if (!ctx.AutoRaise
            || ctx.Level < VerraiseLevel
            || frame.Encounter.IsPvp == true
            || frame.Player.IsDead == true
            || frame.Encounter.CountdownRemainingMs is >= 0
            || (ctx.RaiseSkipMeleeCombo && ctx.InCombo)
            || FrameQuery.HasStatus(in frame, playerId, ResurrectionRestrictedStatus)
            || FrameQuery.RecentlyUsedAction(frame, Verraise.Key, RaiseDebounceMs)
            || !IsVerraiseActionReady(frame))
        {
            return false;
        }

        var delayMs = ctx.RaiseDelayMs;
        var nowMs = frame.Header.SampledAtMs;
        var bestPriority = int.MaxValue;
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId == 0
                || member.ObjectId == playerId
                || member is not { IsDead: true, IsTargetable: true }
                || PartyQuery.IsBlocked(frame, member.ObjectId)
                || FrameQuery.HitboxDistanceYalms(frame.Player, member) is not { } distance
                || distance > HealRange
                || !TargetQuery.IsReachableOrUnknown(frame, Verraise.Key, member.ObjectId)
                || HasPendingRaiseStatus(frame, member.ObjectId))
            {
                continue;
            }

            if (delayMs > 0
                && (!ctx.Policy.TryGetDeadSinceMs(member.ObjectId, out var deadSinceMs)
                    || nowMs - deadSinceMs < delayMs))
            {
                continue;
            }

            var priority = member.Role switch
            {
                JobRole.Healer => 0,
                JobRole.Tank => 1,
                _ => 2
            };
            if (IsAnotherPlayerCastingRaiseOn(frame, member.ObjectId, out var otherRemainMs))
            {
                if (otherRemainMs <= CoHealerInstantSkipRemainingMs)
                    continue;
                priority += CoHealerContestPenalty;
            }

            if (priority < bestPriority)
            {
                bestPriority = priority;
                targetId = member.ObjectId;
            }
        }

        return targetId != 0;
    }

    private static bool HasPendingRaiseStatus(ICombatFrame frame, ulong targetId) =>
        FrameQuery.HasStatus(in frame, targetId, RaisePendingStatus)
        || FrameQuery.HasStatus(in frame, targetId, RaisePendingSpecialStatus);

    private static bool IsAnotherPlayerCastingRaiseOn(ICombatFrame frame, ulong targetId, out long minRemainingMs)
    {
        minRemainingMs = long.MaxValue;
        if (targetId == 0)
            return false;

        var selfId = frame.Player.ObjectId;
        var found = false;
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity.ObjectId == 0
                || entity.ObjectId == selfId
                || entity.IsDead == true
                || entity.IsHostile == true
                || entity.IsCasting != true
                || entity.CastActionId is not { } castActionId
                || !IsRaiseActionId(castActionId)
                || entity.CastTargetObjectId != targetId)
            {
                continue;
            }

            found = true;
            var remaining = entity.CastRemainingMs is >= 0 and var r ? r : long.MaxValue;
            if (remaining < minRemainingMs)
                minRemainingMs = remaining;
        }

        return found;
    }

    private static bool IsRaiseActionId(uint actionId) => actionId switch
    {
        125u => true,   // 复活（白魔/幻术）
        173u => true,   // 复生（学者/召唤/秘术）
        3603u => true,  // 生辰（占星）
        7523u => true,  // 赤复活（赤魔）
        18317u => true, // 天使的低语（青魔）
        24287u => true, // 复苏（贤者）
        29731u => true, // 多变复活
        29734u => true, // 多变复活 II
        _ => false
    };

    /// <summary>读取自动赤治疗血量百分比阈值（兼容浮点滑块与整数设置，约束在 1–100）。</summary>
    internal static int ReadHealThresholdPercent(ICallbackContext? context)
    {
        if (context is not null && context.TryGetSetting(RedMageSettings.HealThreshold, out var value))
        {
            if (value.Kind == SettingValueKind.FiniteDouble && double.IsFinite(value.Number))
                return (int)Math.Clamp(Math.Round(value.Number), 1, 100);
            if (value.Kind == SettingValueKind.Int64)
            {
                return Math.Clamp(
                    SettingQuery.ReadIntOrDefault(context, RedMageSettings.HealThreshold, (int)RedMageSettings.DefaultHealThreshold),
                    1,
                    100);
            }
        }

        return (int)RedMageSettings.DefaultHealThreshold;
    }

    /// <summary>校验当前帧职业、等级与赤魔法师量谱是否可用。</summary>
    internal static bool TryState(ICombatFrame frame, out byte level, out RedMageGauge gauge)
    {
        gauge = frame.JobGauge?.RedMage ?? default;
        return RoutineGuard.TryActiveLevel(frame, JobId.RedMage, MinLevel, MaxLevel, out level)
            && frame.JobGauge?.RedMage is not null;
    }

    internal static uint NormalizedCombo(ICombatFrame frame) =>
        NormalizeBlade(OpenerAndManualRecoveryPolicy.ComboAction(frame,
            [Riposte.CanonicalId, EnchantedRiposte.CanonicalId, RangedRiposte.CanonicalId,
                Zwerchhau.CanonicalId, EnchantedZwerchhau.CanonicalId, RangedZwerchhau.CanonicalId,
                EnchantedMoulinet.CanonicalId, EnchantedMoulinetDeux.CanonicalId,
                Verflare.CanonicalId, Verholy.CanonicalId, Scorch.CanonicalId, Resolution.CanonicalId]));

    internal static bool IsInCombo(in RedMageGauge gauge, uint combo) =>
        gauge.ManaStacks > 0
        || combo == Riposte.CanonicalId || combo == EnchantedRiposte.CanonicalId
        || combo == Zwerchhau.CanonicalId || combo == EnchantedZwerchhau.CanonicalId
        || combo == EnchantedMoulinet.CanonicalId || combo == EnchantedMoulinetDeux.CanonicalId
        || combo == Verflare.CanonicalId || combo == Verholy.CanonicalId || combo == Scorch.CanonicalId;

    /// <summary>统一检查技能就绪、AoE 禁用与原生目标准入（可选前瞻 GCD 窗）。</summary>
    internal static bool Ready(ICombatFrame frame, ActionCatalogEntry action, ulong? native = null, bool forecast = false)
    {
        var state = FrameQuery.Action(frame, action.Key);
        if (ActionReadyQuery.TryReadyResolved(frame, state, action, frame.AoeDisabled, out var current, ignoreGcdRetryDeferral: forecast)
            && current == action.CanonicalId && ActionReadyQuery.AcceptsNativeTarget(state, native))
            return true;
        return forecast && ActionReadyQuery.TryReadyByResolved(state, action,
            Math.Max(0, frame.ExecutionWindow.GcdRemainingMs ?? 0), frame.AoeDisabled, out var future, native)
            && future == action.CanonicalId;
    }

    /// <summary>检查目标是否处于指定技能射程内（或可判定为未知距离）。</summary>
    internal static bool CanReach(ICombatFrame frame, ActionCatalogEntry action, in EntitySnapshot target, float fallbackRange) =>
        TargetQuery.CanReach(frame, action.Key, target, fallbackRange);

    internal static bool TryAttackTarget(ICombatFrame frame, EntitySnapshot? aimedAt, out EntitySnapshot target, out ulong? native)
    {
        if (aimedAt is not { } candidate)
        {
            if (!TargetQuery.TryAttackTarget(frame, out target, out native, SpellRange)
                || !TargetQuery.IsReachableOrUnknown(frame, Jolt.Key, target.ObjectId))
            {
                target = default;
                native = null;
                return false;
            }

            return true;
        }

        target = candidate;
        native = candidate.IsHostile == true ? null : candidate.ObjectId;
        return TargetQuery.IsReachableOrUnknown(frame, Jolt.Key, target.ObjectId);
    }

    internal static bool ShouldEnterMelee(in RedMageContext ctx)
    {
        ref readonly var tune = ref RedMageTuning.Active;
        var entryManaReq = MeleeEntryManaCost(ctx.Level);
        var swordplay = ctx.Swordplay;
        var swordplayLeft = ctx.SwordplayLeftMs;
        var white = ctx.WhiteMana;
        var black = ctx.BlackMana;
        var emboldenLeft = ctx.EmboldenLeftMs;
        var emboldenCd = ctx.EmboldenCdMs;
        var doubleWindow = ctx.GcdDoubleWindow;
        var fightEnding = ctx.FightEnding;
        var downtimeImminent = ctx.DowntimeImminent;

        var canAffordMelee = swordplay > 0 || swordplayLeft > 0 || (white >= entryManaReq && black >= entryManaReq);
        var holdWindowMs = (long)Math.Round(tune.MeleeHoldWindowMs);
        var repeatHoldMaxCdMs = (long)Math.Round(tune.RepeatMeleeHoldMaxCdMs);

        var holdForEmbolden = false;
        if (doubleWindow)
        {
            if (swordplay == 0 && emboldenCd <= repeatHoldMaxCdMs
                && emboldenCd > ThirdBladeWeaveLeadMs(ctx.Frame)
                && Math.Min(white, black) < ManaCap)
            {
                var mini = RedMageMicroRollout.FromContext(in ctx);
                holdForEmbolden = !RedMageMicroRollout.CanSpendExtraMeleeBeforeBurst(in mini);
            }
        }
        else
        {
            holdForEmbolden = !ctx.ManaficationRange && !ctx.Frame.BurstDisabled && !fightEnding && !downtimeImminent
                && swordplay == 0 && emboldenLeft == 0 && ctx.RaidBuffLeftMs == 0
                && emboldenCd <= holdWindowMs
                && Math.Min(white, black) < 82
                && Math.Max(white, black) < 92;
        }

        var urgentSwordplay = swordplay > 0 && swordplayLeft <= 8_000;
        var canIdleMoveAccel = ctx.Moving
            && ctx.CannotHardcast
            && !ctx.FightEnding
            && !ctx.DowntimeImminent
            && !ctx.HoldDungeonBurst
            && !ctx.InCombo
            && ctx.GrandImpactLeftMs == 0
            && ctx.Level >= AccelerationLevel
            && ctx.ReadySelf(Acceleration)
            && ctx.Frame.ExecutionWindow is { CanSubmitIdleOgcd: true, CanSubmitOgcd: false, OgcdQueueOpen: true };

        var moveBreakHold = holdForEmbolden
            && ctx.EvalMode != GcdEvalMode.ForecastLosslessInstant
            && !canIdleMoveAccel
            && tune.MoveInstantMode >= 0.5
            && ctx.CannotHardcast
            && !ctx.Dualcast
            && !ctx.Swift
            && !ctx.Accel
            && ctx.GrandImpactLeftMs == 0
            && swordplay == 0
            && emboldenCd > ThirdBladeWeaveLeadMs(ctx.Frame)
            && white >= entryManaReq
            && black >= entryManaReq
            && CanReach(ctx.Frame, ctx.ManaficationRange ? RangedRiposte : EnchantedRiposte, ctx.Target, ctx.ManaficationRange ? SpellRange : MeleeRange);
        return canAffordMelee
            && !(ctx.HoldDungeonBurst && swordplay == 0)
            && (!ctx.Dualcast || urgentSwordplay || fightEnding)
            && (!holdForEmbolden || moveBreakHold || (!doubleWindow && ctx.InBurst) || swordplay > 0 || fightEnding || downtimeImminent);
    }

    /// <summary>
    /// 按当前连击步与魔元化远程段推导魔法剑/魔划圆斩连击的下一招、所需射程与魔元消耗；
    /// 下一步不存在或等级不足时返回 false。
    /// </summary>
    internal static bool TryPendingMeleeComboStep(
        in RedMageContext ctx,
        out ActionCatalogEntry next,
        out float range,
        out byte manaCost)
    {
        var manaficationRange = ctx.ManaficationRange;
        var bladeRange = manaficationRange ? SpellRange : MeleeRange;
        var second = manaficationRange ? RangedZwerchhau : EnchantedZwerchhau;
        var third = manaficationRange ? RangedRedoublement : EnchantedRedoublement;
        var combo = ctx.Combo;

        if (combo == EnchantedMoulinetDeux.CanonicalId)
        {
            next = EnchantedMoulinetTrois;
            range = MoulinetRange;
            manaCost = MoulinetTroisManaCost;
            return true;
        }

        if (combo == EnchantedMoulinet.CanonicalId)
        {
            next = EnchantedMoulinetDeux;
            range = MoulinetRange;
            manaCost = MoulinetDeuxManaCost;
            return true;
        }

        if ((combo == EnchantedZwerchhau.CanonicalId || combo == Zwerchhau.CanonicalId)
            && ctx.Level >= RedoublementLevel)
        {
            next = third;
            range = bladeRange;
            manaCost = RedoublementManaCost;
            return true;
        }

        if ((combo == EnchantedRiposte.CanonicalId || combo == Riposte.CanonicalId)
            && ctx.Level >= ZwerchhauLevel)
        {
            next = second;
            range = bladeRange;
            manaCost = ZwerchhauManaCost;
            return true;
        }

        next = default;
        range = 0;
        manaCost = 0;
        return false;
    }

    internal static int CircleHits(ICombatFrame frame, in EntitySnapshot target, int? circleHits) =>
        frame.AoeDisabled ? 1 : circleHits ?? TargetQuery.CountHostileInCircle(frame.Entities.Span, target.PositionYalms, SplashRadius);

    internal static int ConeHits(ICombatFrame frame, in EntitySnapshot target, int? coneHits)
    {
        if (frame.AoeDisabled)
            return 1;
        if (coneHits is { } precomputed)
            return precomputed;
        if (frame.Player.PositionYalms is not { } origin || target.PositionYalms is not { } targetPos)
            return 1;

        var dir = targetPos - origin;
        var facing = dir.X != 0 || dir.Z != 0
            ? MathF.Atan2(dir.X, dir.Z)
            : frame.Player.FacingRadians ?? 0f;
        var cone = new AoeCone(origin, facing, MoulinetRange, MoulinetConeHalfAngleRadians);
        var count = 0;
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity.IsHostile == true && !entity.IsInvincible && entity.IsDead != true && entity.IsTargetable != false
                && cone.Contains(entity))
                count++;
        }

        return Math.Max(1, count);
    }

    internal static byte MeleeEntryManaCost(byte level) => level switch
    {
        >= RedoublementLevel => (byte)(RiposteManaCost + ZwerchhauManaCost + RedoublementManaCost),
        >= ZwerchhauLevel => (byte)(RiposteManaCost + ZwerchhauManaCost),
        _ => RiposteManaCost
    };

    internal static ActionCatalogEntry? PickFinisher(in RedMageContext ctx)
    {
        var canFlare = ctx.Level >= VerflareLevel && ctx.CanUse(Verflare);
        var canHoly = ctx.Level >= VerholyLevel && ctx.CanUse(Verholy);
        if (!canFlare && !canHoly)
            return null;
        if (canHoly && !canFlare)
            return Verholy;
        if (canFlare && !canHoly)
            return Verflare;

        const int finisherManaGain = 11;
        var white = ctx.WhiteMana;
        var black = ctx.BlackMana;
        if (ctx.VerstoneLeftMs == 0 && ctx.VerfireLeftMs > 0 && white + finisherManaGain - black < ManaImbalanceThreshold)
            return Verholy;
        if (ctx.VerfireLeftMs == 0 && ctx.VerstoneLeftMs > 0 && black + finisherManaGain - white < ManaImbalanceThreshold)
            return Verflare;
        return white <= black ? Verholy : Verflare;
    }

    internal static ActionCatalogEntry? PickDualcastSpell(in RedMageContext ctx)
    {
        var thunder = ctx.Level >= VerthunderIIILevel ? VerthunderIII : Verthunder;
        var aero = ctx.Level >= VeraeroIIILevel ? VeraeroIII : Veraero;
        var canThunder = ctx.Level >= VerthunderLevel && ctx.CanUse(thunder);
        var canAero = ctx.Level >= VeraeroLevel && ctx.CanUse(aero);

        if (canThunder && !canAero)
            return thunder;
        if (canAero && !canThunder)
            return aero;
        if (canThunder && canAero)
        {
            const int manaGain = 6;
            var white = ctx.WhiteMana;
            var black = ctx.BlackMana;
            if (ctx.VerfireLeftMs > 0 && ctx.VerstoneLeftMs == 0 && white + manaGain - black < ManaImbalanceThreshold
                && (white + manaGain <= ManaCap || white == black))
                return aero;
            if (ctx.VerstoneLeftMs > 0 && ctx.VerfireLeftMs == 0 && black + manaGain - white < ManaImbalanceThreshold
                && (black + manaGain <= ManaCap || white == black))
                return thunder;
            return black < white ? thunder : aero;
        }

        return PickJolt(in ctx);
    }

    internal static ActionCatalogEntry? PickAoeStarter(in RedMageContext ctx)
    {
        var canThunderII = ctx.Level >= VerthunderIILevel && ctx.CanUse(VerthunderII);
        var canAeroII = ctx.Level >= VeraeroIILevel && ctx.CanUse(VeraeroII);
        if (canThunderII && canAeroII)
            return ctx.BlackMana <= ctx.WhiteMana ? VerthunderII : VeraeroII;
        if (canAeroII)
            return VeraeroII;
        if (canThunderII)
            return VerthunderII;
        if (ctx.Level >= ImpactLevel && ctx.CanUse(Impact))
            return Impact;
        if (ctx.Level >= ScatterLevel && ctx.CanUse(Scatter))
            return Scatter;
        return PickJolt(in ctx);
    }

    internal static ActionCatalogEntry? PickSingleProc(in RedMageContext ctx)
    {
        var verfireLeft = ctx.VerfireLeftMs;
        var verstoneLeft = ctx.VerstoneLeftMs;
        var canFire = ctx.Level >= VerfireLevel && verfireLeft > 0 && ctx.CanUse(Verfire);
        var canStone = ctx.Level >= VerstoneLevel && verstoneLeft > 0 && ctx.CanUse(Verstone);
        if (!canFire && !canStone)
            return null;

        var white = ctx.WhiteMana;
        var black = ctx.BlackMana;
        var urgentProcMs = (long)Math.Round(RedMageTuning.Active.UrgentProcMs);
        if (canFire && canStone)
        {
            if (verfireLeft <= urgentProcMs && verstoneLeft > urgentProcMs)
                return Verfire;
            if (verstoneLeft <= urgentProcMs && verfireLeft > urgentProcMs)
                return Verstone;
            return black <= white ? Verfire : Verstone;
        }

        if (canFire && (black - white < ManaImbalanceThreshold || verfireLeft <= urgentProcMs))
            return Verfire;
        if (canStone && (white - black < ManaImbalanceThreshold || verstoneLeft <= urgentProcMs))
            return Verstone;
        return null;
    }

    internal static ActionCatalogEntry? PickJolt(in RedMageContext ctx)
    {
        if (ctx.Level >= JoltIIILevel && ctx.CanUse(JoltIII))
            return JoltIII;
        if (ctx.Level >= JoltIILevel && ctx.CanUse(JoltII))
            return JoltII;
        if (ctx.Level >= JoltLevel && ctx.CanUse(Jolt))
            return Jolt;
        return null;
    }

    /// <summary>检查充能技能是否满足“开启保留则需至少 2 层”条件。</summary>
    internal static bool CanSpendCharge(ICombatFrame frame, ActionCatalogEntry action, bool reserve) =>
        !reserve || FrameQuery.Action(frame, action.Key) is { CurrentCharges: >= 2 };

    internal static long Remaining(ICombatFrame frame, uint status) =>
        FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, status) ?? 0;

    internal static int Stacks(ICombatFrame frame, uint status) =>
        StatusQuery.OwnedStacks(frame, frame.Player.ObjectId, status);

    internal static bool HasStatus(ICombatFrame frame, uint status) =>
        FrameQuery.HasOwnedPlayerStatus(in frame, status);

    internal static long EmboldenCooldown(ICombatFrame frame) =>
        FrameQuery.Action(frame, Embolden.Key) is { IsUnlocked: true, CooldownRemainingMs: { } ms }
            ? ms
            : EmboldenRecastMs;
}
