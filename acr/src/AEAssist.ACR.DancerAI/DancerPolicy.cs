using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Dancer.DancerActions;
using static AEAssist4.Jobs.Dancer.DancerJobFacts;

namespace AEAssist.ACR.DancerAI;

/// <summary>按舞步状态机、灵光/幻扇蓄能、技巧爆发窗口与时间轴前瞻选择零分配舞者动作。</summary>
internal sealed class DancerPolicy(ICombatTimeline? timelineSource = null)
{
    internal const long FightEndDumpMs = 12_000;
    internal const long DowntimeDumpMs = 5_000;
    internal const long DowntimeDanceHoldMs = 14_000;
    internal const long TechnicalDancePrepLeadMs = DanceStartGcdMs + TechnicalStepsRequired * StepGcdMs;
    internal const long ImprovisedFinishBeforeExpireMs = 1_800;
    internal const long TransitionGraceMs = 1_500;
    internal const long FeatherDebounceMs = 1_200;

    internal static readonly uint[] FinishingMoveFollowUpIds = [FinishingMoveId, StandardStepId];
    internal static readonly uint[] StarfallFollowUpIds = [StarfallDanceId];

    private readonly record struct AdviceEvalState(
        DancerPolicy Policy,
        ICallbackContext? Context,
        ActionKind Kind);

    private readonly record struct GcdForecastState(
        DancerPolicy Policy,
        ICallbackContext? Context,
        EntitySnapshot? AimedAt);

    private static readonly Func<ICombatFrame, EntitySnapshot, ActionCatalogKey, bool> CanAimAdvice =
        static (frame, candidate, key) => DancerTargeting.CanAim(frame, in candidate, key);

    private static readonly CandidateTargetEvaluator<AdviceEvalState> EvaluateAdviceCandidate =
        static (ICombatFrame frame, in EntitySnapshot candidate, in AdviceEvalState state, out string? matchedRuleId) =>
            state.Kind == ActionKind.Gcd
                ? state.Policy.EvaluateGcdCore(
                    frame,
                    state.Context,
                    candidate,
                    GcdEvalMode.Execute,
                    isPull: false,
                    out matchedRuleId)
                : state.Policy.PickOgcd(
                    frame,
                    state.Context,
                    candidate,
                    allowIdle: false,
                    out matchedRuleId);

    private static readonly GcdForecastEvaluator<GcdForecastState> EvaluateGcdForecast =
        static (ICombatFrame frame, GcdEvalMode mode, ulong _, in GcdForecastState state, out string? matchedRuleId) =>
            state.Policy.EvaluateGcdCore(
                frame,
                state.Context,
                state.AimedAt,
                mode,
                isPull: false,
                out matchedRuleId);

    private readonly AcrTimelineView _timeline = new();
    private readonly DancerTracker _tracker = new();
    private FrameSliceMemo<EntitySnapshot, DungeonPackMetrics> _packMemo;
    private FrameSliceMemo<StatusSnapshot, long> _raidMemo;
    private FrameSliceMemo<EntitySnapshot, int> _selfHitsMemo;
    private GcdForecastMemo _gcdForecastMemo;

    internal AcrTimelineView Timeline => _timeline;
    internal DancerSaberDanceOverride SaberDanceThreshold { get; } = new(timelineSource);

    /// <summary>重置跨帧追踪态、时间轴视图与单帧缓存。</summary>
    public void Reset()
    {
        SaberDanceThreshold.Reset();
        _timeline.Reset();
        _tracker.Reset();
        _packMemo.Reset();
        _raidMemo.Reset();
        _selfHitsMemo.Reset();
        _gcdForecastMemo.Reset();
    }

    /// <summary>在每帧更新时刷新时间轴视图并推进跨帧入战时钟。</summary>
    public void Observe(ICombatFrame frame, long epoch)
    {
        _timeline.Refresh(timelineSource);
        SaberDanceThreshold.Observe(frame, epoch);
        _tracker.Observe(frame);
    }

    /// <summary>刷新时间轴视图，供不经由 Observe 的回调入口直接调用。</summary>
    internal void RefreshTimeline() => _timeline.Refresh(timelineSource);

    /// <summary>评估脱战拉怪前的闭式舞伴与预跳标准舞步决策。</summary>
    public ResolverResult Pull(ICombatFrame frame, ICallbackContext? context = null) =>
        Pull(frame, context, out _);

    /// <summary>评估脱战拉怪前决策并输出命中规则标识。</summary>
    public ResolverResult Pull(ICombatFrame frame, ICallbackContext? context, out string? matchedRuleId)
    {
        _timeline.Refresh(timelineSource);
        var result = EvaluateGcdCore(frame, context, aimedAt: null, GcdEvalMode.Execute, isPull: true, out matchedRuleId);
        _tracker.CommitGcdDecision(frame, in result);
        return result;
    }

    /// <summary>在不可正常织入但允许空闲能力技时评估脱战/停手空闲 oGCD 动作。</summary>
    public ResolverResult IdleOgcd(ICombatFrame frame, ICallbackContext? context = null) =>
        IdleOgcd(frame, context, out _);

    /// <summary>在不可正常织入但允许空闲能力技时评估脱战/停手空闲 oGCD 动作并输出规则标识。</summary>
    public ResolverResult IdleOgcd(ICombatFrame frame, ICallbackContext? context, out string? matchedRuleId)
    {
        _timeline.Refresh(timelineSource);
        var rawResult = PickOgcd(frame, context, aimedAt: null, allowIdle: true, out var rawRuleId);
        return AcrResolverRouter.FilterIdleOgcd(in rawResult, rawRuleId, out matchedRuleId);
    }

    /// <summary>评估当前帧 GCD 动作。</summary>
    public ResolverResult Gcd(ICombatFrame frame, ICallbackContext? context = null) =>
        Gcd(frame, context, out _);

    /// <summary>评估当前帧 GCD 动作并输出命中的稳定规则标识。</summary>
    public ResolverResult Gcd(ICombatFrame frame, ICallbackContext? context, out string? matchedRuleId)
    {
        _timeline.Refresh(timelineSource);
        var adviceState = new AdviceEvalState(this, context, ActionKind.Gcd);
        var hasAdvice = AoeTargetingHelper.TryResolveAdvice(
                frame,
                AttackRange,
                in adviceState,
                EvaluateAdviceCandidate,
                out var suggested,
                out matchedRuleId,
                CanAimAdvice);
        var result = hasAdvice
            ? suggested
            : EvaluateGcdCore(frame, context, aimedAt: null, GcdEvalMode.Execute, isPull: false, out matchedRuleId, commitGcdWait: true);
        if (hasAdvice)
        {
            _tracker.CommitTechnicalStepWait(frame, null);
            _tracker.CommitSharedDanceWait(frame);
        }
        _tracker.CommitGcdDecision(frame, in result);
        return result;
    }

    /// <summary>评估当前帧 oGCD 动作。</summary>
    public ResolverResult Ogcd(ICombatFrame frame, ICallbackContext? context = null) =>
        Ogcd(frame, context, out _);

    /// <summary>评估当前帧 oGCD 动作并输出命中的稳定规则标识。</summary>
    public ResolverResult Ogcd(ICombatFrame frame, ICallbackContext? context, out string? matchedRuleId)
    {
        _timeline.Refresh(timelineSource);
        var adviceState = new AdviceEvalState(this, context, ActionKind.Ogcd);
        if (AoeTargetingHelper.TryResolveAdvice(
                frame,
                AttackRange,
                in adviceState,
                EvaluateAdviceCandidate,
                out var suggested,
                out matchedRuleId,
                CanAimAdvice))
        {
            _tracker.CommitFlourishWait(frame);
            return suggested;
        }
        return PickOgcd(frame, context, aimedAt: null, allowIdle: false, out matchedRuleId, commitFlourishWait: true);
    }

    /// <summary>经 <see cref="GcdForecastMemo"/> 读取或求值指定前瞻模态的 GCD 决策（零堆分配）。</summary>
    internal ResolverResult ForecastGcd(
        ICombatFrame frame,
        GcdEvalMode mode,
        ICallbackContext? context,
        EntitySnapshot? aimedAt,
        out string? matchedRuleId)
    {
        _timeline.Refresh(timelineSource);
        var targetKey = aimedAt is { } candidate
            ? candidate.ObjectId
            : (frame.CurrentTarget.ObjectId ?? 0UL);
        var saveBurst = !frame.DungeonSaveBurstDisabled;
        var strongAlign = SettingQuery.ReadBoolOrDefault(context, DancerSettings.StrongAlign, false);
        var threshold = SaberDanceThreshold.Read(frame, context).GetValueOrDefault();
        var extraFlags = (saveBurst ? 1UL : 0UL) | (aimedAt.HasValue ? 2UL : 0UL) | (strongAlign ? 4UL : 0UL)
            | ((ulong)threshold << 3);
        var state = new GcdForecastState(this, context, aimedAt);
        return _gcdForecastMemo.GetOrEvaluate(
            frame,
            targetKey,
            mode,
            extraFlags,
            in state,
            EvaluateGcdForecast,
            out matchedRuleId);
    }

    internal ResolverResult EvaluateGcdCore(
        ICombatFrame frame,
        ICallbackContext? context,
        EntitySnapshot? aimedAt,
        GcdEvalMode evalMode,
        bool isPull,
        out string? matchedRuleId,
        bool commitGcdWait = false)
    {
        matchedRuleId = null;
        if (commitGcdWait && (frame.Encounter.InCombat != true || frame.JobGauge?.Dancer is not { IsDancing: false }))
        {
            _tracker.CommitTechnicalStepWait(frame, null);
            _tracker.CommitSharedDanceWait(frame);
            commitGcdWait = false;
        }
        if (!TryState(frame, out var level, out var gauge))
            return ResolverResult.NoDecision;

        if (isPull)
        {
            var pullCtx = new DancerGcdContext(
                this,
                frame,
                context,
                level,
                gauge,
                _tracker.CaptureSnapshot(),
                evalMode,
                isPull: true,
                hasTarget: false,
                target: default,
                native: null);
            return DancerGcdRules.Evaluate(in pullCtx, out matchedRuleId);
        }

        var pullWindowFallback = frame.ExecutionWindow.PullWindowOpen
            && frame.ExecutionWindow.PrePullOpenMs is not > 0;
        if (frame.Encounter.InCombat != true
            && !frame.IsProactiveAttack
            && !FrameQuery.IsCurrentTargetInCombat(frame)
            && !pullWindowFallback)
            return ResolverResult.NoDecision;

        EntitySnapshot target = default;
        ulong? native = null;
        var hasTarget = !gauge.IsDancing && TryAttackTarget(frame, aimedAt, out target, out native);

        var ctx = new DancerGcdContext(
            this,
            frame,
            context,
            level,
            gauge,
            _tracker.CaptureSnapshot(),
            evalMode,
            isPull: false,
            hasTarget,
            target,
            native);

        var result = DancerGcdRules.Evaluate(in ctx, out matchedRuleId);
        if (commitGcdWait)
        {
            if (result.Outcome == ResolverOutcome.NoDecision)
            {
                var cooldown = DancerGcdRules.TechnicalStepWaitCooldown(in ctx, out var reserveWindow);
                _tracker.CommitTechnicalStepWait(frame, cooldown, reserveWindow);
            }
            else
            {
                _tracker.CommitTechnicalStepWait(frame, null);
            }

            if (result.Outcome == ResolverOutcome.StopLane && matchedRuleId == DancerGcdRules.SharedDanceWaitRuleId
                && DancerGcdRules.TrySharedRecast(in ctx, ctx.SharedDanceDeadlineMs, out var sharedCooldown, out var resolved)
                && (sharedCooldown > ctx.GcdRemainingMs || sharedCooldown == 0 && ctx.GcdRemainingMs == 0))
            {
                _tracker.CommitSharedDanceWait(frame, resolved, sharedCooldown, ctx.SharedDanceDeadlineMs);
            }
            else
            {
                _tracker.CommitSharedDanceWait(frame);
            }
        }
        return result;
    }

    internal ResolverResult PickOgcd(
        ICombatFrame frame,
        ICallbackContext? context,
        EntitySnapshot? aimedAt,
        bool allowIdle,
        out string? matchedRuleId,
        bool commitFlourishWait = false)
    {
        matchedRuleId = null;
        // 跳舞中禁止穿插进攻型能力技（只允许减伤/职能命令）。
        if (!TryState(frame, out var level, out var gauge) || gauge.IsDancing
            || (frame.Encounter.InCombat != true && !frame.IsProactiveAttack && !FrameQuery.IsCurrentTargetInCombat(frame)))
        {
            if (commitFlourishWait)
                _tracker.CommitFlourishWait(frame);
            return ResolverResult.NoDecision;
        }

        var hasTarget = TryAttackTarget(frame, aimedAt, out var target, out var native);
        var ctx = new DancerOgcdContext(
            this,
            frame,
            context,
            level,
            gauge,
            _tracker.CaptureSnapshot(),
            allowIdle,
            hasTarget,
            target,
            native);

        var result = DancerOgcdRules.Evaluate(in ctx, out matchedRuleId);
        if (commitFlourishWait)
        {
            if (result.Outcome == ResolverOutcome.StopLane && matchedRuleId == DancerOgcdRules.BurstWeaveWaitRuleId)
            {
                var cooldown = DancerOgcdRules.FlourishWaitCooldown(in ctx, out var weaveBudgetMs);
                _tracker.CommitFlourishWait(frame, cooldown, weaveBudgetMs);
            }
            else
            {
                _tracker.CommitFlourishWait(frame);
            }
        }
        return result;
    }

    internal ResolverResult? PickFeatherSpender(ICombatFrame frame, byte level, in EntitySnapshot target, ulong? native)
    {
        if (!frame.AoeDisabled && level >= FanDanceIILevel && GetSelfCircleHits(frame) >= 2)
        {
            if (Ready(frame, FanDanceII))
                return SelfOgcd(FanDanceII);

            // 扇舞·破仅在 1s CD 或防抖期间不可用，切勿回退打成单体扇舞·序导致双花幻扇。
            if (PendingEffectQuery.IsActionOnDebounce(frame, FanDanceII.Key, FeatherDebounceMs)
                || FrameQuery.Action(frame, FanDanceII.Key) is { IsUnlocked: true, CooldownRemainingMs: > 0 })
            {
                return null;
            }
        }

        if (TargetQuery.CanReach(frame, FanDance.Key, in target, AttackRange)
            && Ready(frame, FanDance, native))
        {
            return StrikeOgcd(FanDance);
        }

        return null;
    }

    internal static int PendingSubmittedFeatherCost(ICombatFrame frame)
    {
        var entries = frame.ExecutionHistory.Entries.Span;
        if (entries.IsEmpty)
            return 0;

        var sinceMs = frame.Header.SampledAtMs - FeatherDebounceMs;
        Span<AttemptId> seenAttempts = stackalloc AttemptId[12];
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
                && (entry.ActionKey == FanDance.Key || entry.ActionKey == FanDanceII.Key))
            {
                pending++;
            }
        }

        return pending;
    }

    internal static bool IsRecentlyFinishedImprovisation(ICombatFrame frame)
    {
        if (HasStatus(frame, ImprovisedFinishStatus))
            return true;

        var entries = frame.ExecutionHistory.Entries.Span;
        if (entries.IsEmpty)
            return false;

        var sinceMs = frame.Header.SampledAtMs - TransitionGraceMs;
        Span<AttemptId> seenAttempts = stackalloc AttemptId[12];
        var seenCount = 0;

        for (var i = entries.Length - 1; i >= 0; i--)
        {
            ref readonly var entry = ref entries[i];
            if (entry.OccurredAtMs < sinceMs)
                continue;
            if (entry.AttemptId != default && ContainsAttempt(seenAttempts[..seenCount], entry.AttemptId))
                continue;
            if (entry.AttemptId != default && seenCount < seenAttempts.Length)
                seenAttempts[seenCount++] = entry.AttemptId;

            if (entry.State is not (ExecutionHistoryState.Submitted or ExecutionHistoryState.Confirmed))
                continue;

            if (entry.ActionKey == ImprovisedFinish.Key || entry.ActualId == ImprovisedFinishId)
                return true;
            if (entry.ActionKey == Improvisation.Key && entry.ActualId == ImprovisationId)
                return false;
        }

        return false;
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

    internal int GetSelfCircleHits(ICombatFrame frame, float radius = AoeSelfRadius)
    {
        if (frame.Player.PositionYalms is not { } pos)
            return TargetQuery.CountHostileInCircle(frame.Entities.Span, null, radius);

        var key1 = ((ulong)BitConverter.SingleToUInt32Bits(pos.X) << 32)
            | BitConverter.SingleToUInt32Bits(pos.Z);
        var key2 = ((ulong)BitConverter.SingleToUInt32Bits(pos.Y) << 32)
            | BitConverter.SingleToUInt32Bits(radius);
        if (_selfHitsMemo.TryGet(frame.Header, frame.Entities, key1, key2, out var cached))
            return cached;

        var hits = TargetQuery.CountHostileInCircle(frame.Entities.Span, pos, radius);
        return _selfHitsMemo.Store(frame.Header, frame.Entities, hits, key1, key2);
    }

    internal long GetAllyRaidBuffRemainingMs(ICombatFrame frame, ulong targetObjectId) =>
        FrameMemo.GetRaidBuffRemainingMs(ref _raidMemo, frame, targetObjectId, excludePlayerSource: true);

    internal bool IsDyingDungeonPackOrBoss(
        ICombatFrame frame, in EntitySnapshot target, bool saveBurst, long fightRemainingMs)
    {
        if (!saveBurst)
            return false;

        var pack = MeasurePack(frame, in target);
        return DungeonTrashQuery.IsDyingDungeonPackOrBoss(frame, in target, in pack, fightRemainingMs);
    }

    internal ResolverResult PickDanceGcd(ICombatFrame frame, DancerGauge gauge, in DancerTrackerSnapshot tracker, bool forecast)
    {
        var isTechnical = HasStatus(frame, TechnicalStepStatus) || gauge.CompletedSteps > StandardStepsRequired;
        var requiredSteps = isTechnical ? TechnicalStepsRequired : StandardStepsRequired;
        var effectiveCompleted = tracker.EffectiveCompletedSteps(frame, in gauge);

        if (isTechnical)
        {
            if (gauge.CompletedSteps >= TechnicalStepsRequired)
            {
                return (CanFinishDanceInRange(frame) || DanceBuffExpiring(frame, isTechnical: true))
                    && PickTechnicalFinish(frame, forecast) is { } techFinish
                        ? SelfGcd(techFinish) : ResolverResult.NoDecision;
            }
        }
        else if (gauge.CompletedSteps >= StandardStepsRequired)
        {
            return (CanFinishDanceInRange(frame) || DanceBuffExpiring(frame, isTechnical: false))
                && PickStandardFinish(frame, forecast) is { } stdFinish
                    ? SelfGcd(stdFinish) : ResolverResult.NoDecision;
        }

        // 本地已派发当前舞步但量谱尚未推进时等待量谱对账（1000ms 超时自动回滚），避免重复按印或抢发未满结束舞步。
        if (effectiveCompleted > gauge.CompletedSteps || effectiveCompleted >= requiredSteps)
            return ResolverResult.NoDecision;

        if (StepAction(gauge.NextStepActionId) is { } step && Ready(frame, step, forecast: forecast))
            return LocalGcd(step);

        return ResolverResult.NoDecision;
    }

    internal static bool IsInFinishRange(ICombatFrame frame, in EntitySnapshot target) =>
        frame.Player.PositionYalms is { } playerPos && target.PositionYalms is not null
            ? new AoeCircle(playerPos, FinishRadius).Contains(target)
            : FrameQuery.HitboxDistanceYalms(frame.Player, target) is not > FinishRadius;

    private bool CanFinishDanceInRange(ICombatFrame frame)
    {
        if (TryAttackTarget(frame, null, out var target, out _) && IsInFinishRange(frame, in target))
            return true;

        return frame.Player.PositionYalms is not null
            && GetSelfCircleHits(frame, FinishRadius) > 0;
    }

    private static bool DanceBuffExpiring(ICombatFrame frame, bool isTechnical) =>
        Remaining(frame, isTechnical ? TechnicalStepStatus : StandardStepStatus) is > 0 and <= 2_500;

    internal static ActionCatalogEntry? StepAction(uint nextStepActionId) => nextStepActionId switch
    {
        EmboiteId => Emboite,
        EntrechatId => Entrechat,
        JeteId => Jete,
        PirouetteId => Pirouette,
        _ => null
    };

    internal static ActionCatalogEntry? PickStandardFinish(ICombatFrame frame, bool forecast = false)
    {
        if (Ready(frame, DoubleStandardFinish, forecast: forecast))
            return DoubleStandardFinish;
        if (Ready(frame, SingleStandardFinish, forecast: forecast))
            return SingleStandardFinish;
        if (Ready(frame, StandardFinish, forecast: forecast))
            return StandardFinish;

        var state = FrameQuery.Action(frame, StandardStep.Key);
        if (state is { Availability: Availability.Available, IsUnlocked: true, IsUsable: true,
                ResolvedId: StandardFinishId or SingleStandardFinishId or DoubleStandardFinishId })
            return StandardStep;

        return null;
    }

    internal static ActionCatalogEntry? PickTechnicalFinish(ICombatFrame frame, bool forecast = false)
    {
        if (Ready(frame, QuadrupleTechnicalFinish, forecast: forecast))
            return QuadrupleTechnicalFinish;
        if (Ready(frame, TripleTechnicalFinish, forecast: forecast))
            return TripleTechnicalFinish;
        if (Ready(frame, DoubleTechnicalFinish, forecast: forecast))
            return DoubleTechnicalFinish;
        if (Ready(frame, SingleTechnicalFinish, forecast: forecast))
            return SingleTechnicalFinish;
        if (Ready(frame, TechnicalFinish, forecast: forecast))
            return TechnicalFinish;

        var state = FrameQuery.Action(frame, TechnicalStep.Key);
        if (state is { Availability: Availability.Available, IsUnlocked: true, IsUsable: true,
                ResolvedId: TechnicalFinishId or SingleTechnicalFinishId or DoubleTechnicalFinishId or TripleTechnicalFinishId or QuadrupleTechnicalFinishId })
            return TechnicalStep;

        return null;
    }

    internal static bool CanStartStandardStep(ICombatFrame frame, bool forecast = false) =>
        Ready(frame, StandardStep, forecast: forecast)
        && FrameQuery.Action(frame, StandardStep.Key)?.ResolvedId == StandardStepId;

    internal static bool CanStartTechnicalStep(ICombatFrame frame, bool forecast = false) =>
        Ready(frame, TechnicalStep, forecast: forecast)
        && FrameQuery.Action(frame, TechnicalStep.Key)?.ResolvedId == TechnicalStepId;

    internal static bool CanStartImprovisation(ICombatFrame frame) =>
        !FrameQuery.IsPositionUnsafe(frame)
        && Ready(frame, Improvisation)
        && FrameQuery.Action(frame, Improvisation.Key)?.ResolvedId == ImprovisationId;

    internal static ActionCatalogEntry? PickImprovisedFinish(ICombatFrame frame)
    {
        if (Ready(frame, ImprovisedFinish))
            return ImprovisedFinish;
        var state = FrameQuery.Action(frame, Improvisation.Key);
        return state is { Availability: Availability.Available, IsUnlocked: true, IsUsable: true, ResolvedId: ImprovisedFinishId }
            ? Improvisation
            : null;
    }

    internal static ActionCatalogEntry? PickTillana(ICombatFrame frame, bool forecast)
    {
        if (Ready(frame, Tillana, forecast: forecast))
            return Tillana;
        var state = FrameQuery.Action(frame, TechnicalStep.Key);
        return state is { Availability: Availability.Available, IsUnlocked: true, IsUsable: true, ResolvedId: TillanaId }
            ? TechnicalStep
            : null;
    }

    internal static ActionCatalogEntry? PickFinishingMove(ICombatFrame frame, bool forecast)
    {
        if (Ready(frame, FinishingMove, forecast: forecast))
            return FinishingMove;
        return FrameQuery.Action(frame, StandardStep.Key)?.ResolvedId == FinishingMoveId
            && Ready(frame, StandardStep, forecast: forecast)
            ? StandardStep
            : null;
    }

    internal static ActionCatalogEntry? PickDanceOfTheDawn(ICombatFrame frame, in EntitySnapshot target, ulong? native, bool forecast)
    {
        if (ReadyOnTarget(frame, DanceOfTheDawn, in target, native, forecast))
            return DanceOfTheDawn;
        var state = FrameQuery.Action(frame, SaberDance.Key);
        return state is { Availability: Availability.Available, IsUnlocked: true, IsUsable: true, ResolvedId: DanceOfTheDawnId }
            && ActionReadyQuery.AcceptsNativeTarget(state, native)
            && TargetQuery.CanReach(frame, SaberDance.Key, target.ObjectId, FrameQuery.HitboxDistanceYalms(frame.Player, target) is not > AttackRange)
            ? SaberDance
            : null;
    }

    internal static ActionCatalogEntry? PickSaberDance(ICombatFrame frame, in EntitySnapshot target, ulong? native, bool forecast)
    {
        if (!ReadyOnTarget(frame, SaberDance, in target, native, forecast))
            return null;
        var remainingGcdMs = Math.Max(0, frame.ExecutionWindow.GcdRemainingMs ?? 0);
        return FrameQuery.Action(frame, SaberDance.Key)?.ResolvedId switch
        {
            SaberDanceId => SaberDance,
            DanceOfTheDawnId when DanceOfTheDawnRemaining(frame) > remainingGcdMs => SaberDance,
            _ => null,
        };
    }

    internal static ActionCatalogEntry? PickComboFinisher(ICombatFrame frame, bool aoeFiller, int selfHits, in EntitySnapshot target, ulong? native, bool forecast)
    {
        if (frame.Player.Combo is not { RemainingMs: > 0, LastActionId: var lastActionId })
            return null;

        if (aoeFiller && lastActionId == WindmillId && Ready(frame, Bladeshower, null, forecast))
            return Bladeshower;
        if (lastActionId == CascadeId && (!aoeFiller || selfHits < 3) && ReadyOnTarget(frame, Fountain, in target, native, forecast))
            return Fountain;

        return null;
    }

    internal static long ComboRemainingMs(ICombatFrame frame, long nextGcdMs) =>
        frame.Player.Combo is { LastActionId: CascadeId or WindmillId, RemainingMs: var remaining }
        && remaining > nextGcdMs
            ? remaining
            : 0;

    internal static ulong? BestPartner(ICombatFrame frame)
    {
        // 选中敌人时闭式舞姿可能显示不可用，按指定队友检查就绪，同时排除已变招的动作。
        if (FrameQuery.Action(frame, ClosedPosition.Key)?.ResolvedId != ClosedPosition.CanonicalId
            || !FrameQuery.ActionReadyForExplicitTarget(frame, ClosedPosition.Key))
            return null;

        ulong? bestId = null;
        var bestScore = int.MinValue;
        byte bestSlot = byte.MaxValue;

        foreach (ref readonly var member in frame.Party.Span)
        {
            if (!IsAllyReachableForPartner(frame, in member, ClosedPositionRange))
                continue;

            var role = EffectiveRole(in member);
            var score = role switch
            {
                JobRole.MeleeDps => 400,
                JobRole.RangedDps => member.JobId == JobId.Dancer ? 250 : 300,
                JobRole.MagicDps => 200,
                JobRole.Tank => 100,
                JobRole.Healer => 10,
                _ => 50
            };

            if ((score > bestScore || (score == bestScore && member.Slot < bestSlot))
                && TargetQuery.IsReachableOrUnknown(frame, ClosedPosition.Key, member.ObjectId))
            {
                bestScore = score;
                bestSlot = member.Slot;
                bestId = member.ObjectId;
            }
        }

        return bestId;
    }

    private static bool IsAllyReachableForPartner(ICombatFrame frame, in PartyMemberSnapshot member, float maxRangeYalms)
    {
        if (PartyQuery.IsAllyReachable(frame, member, maxRangeYalms))
            return true;

        if (member.ObjectId == 0
            || member.ObjectId == frame.Player.ObjectId
            || member.IsDead == true
            || PartyQuery.IsBlocked(frame, member.ObjectId))
        {
            return false;
        }

        if (!FrameQuery.TryPartyEntity(frame, in member, out var entity))
            return false;

        var targetable = entity.IsTargetable ?? member.IsTargetable;
        return entity.IsDead != true
            && targetable == true
            && FrameQuery.HitboxDistanceYalms(frame.Player, entity) is { } distance
            && distance <= maxRangeYalms;
    }

    private static JobRole EffectiveRole(in PartyMemberSnapshot member)
    {
        if (member.Role is { } role && role != JobRole.None)
            return role;

        return member.JobId switch
        {
            JobId.Paladin or JobId.Warrior or JobId.DarkKnight or JobId.Gunbreaker => JobRole.Tank,
            JobId.WhiteMage or JobId.Scholar or JobId.Astrologian or JobId.Sage => JobRole.Healer,
            JobId.Monk or JobId.Dragoon or JobId.Ninja or JobId.Samurai or JobId.Reaper or JobId.Viper => JobRole.MeleeDps,
            JobId.Bard or JobId.Machinist or JobId.Dancer => JobRole.RangedDps,
            JobId.BlackMage or JobId.Summoner or JobId.RedMage or JobId.Pictomancer or JobId.BlueMage => JobRole.MagicDps,
            _ => JobRole.None
        };
    }

    private DungeonPackMetrics MeasurePack(ICombatFrame frame, in EntitySnapshot target)
    {
        if (!DungeonTrashQuery.IsDungeonTrash(frame, in target))
            return new(false, 0, 100f, 100f);

        return FrameMemo.GetDungeonPack(ref _packMemo, frame, in target);
    }

    internal static bool TryState(ICombatFrame frame, out byte level, out DancerGauge gauge)
    {
        gauge = frame.JobGauge?.Dancer ?? default;
        return RoutineGuard.TryActiveLevel(frame, JobId.Dancer, MinLevel, MaxLevel, out level)
            && frame.JobGauge?.Dancer is not null;
    }

    internal static bool ReadyOnTarget(
        ICombatFrame frame, in ActionCatalogEntry action, in EntitySnapshot target, ulong? native = null, bool forecast = false, float maxRange = AttackRange) =>
        TargetQuery.CanReach(frame, action.Key, target.ObjectId,
            FrameQuery.HitboxDistanceYalms(frame.Player, target) is not { } distance || distance <= maxRange)
        && Ready(frame, action, native, forecast);

    internal static bool Ready(ICombatFrame frame, in ActionCatalogEntry action, ulong? native = null, bool forecast = false)
    {
        var state = FrameQuery.Action(frame, action.Key);
        if (ActionReadyQuery.TryReadyResolved(frame, state, action, frame.AoeDisabled, out var current, ignoreGcdRetryDeferral: forecast)
            && (action.RequiresReplacementResolution || current == action.CanonicalId)
            && ActionReadyQuery.AcceptsNativeTarget(state, native))
        {
            return true;
        }

        return forecast && ActionReadyQuery.TryReadyByResolved(state, action,
            Math.Max(0, frame.ExecutionWindow.GcdRemainingMs ?? 0), frame.AoeDisabled, out var future, native)
            && (action.RequiresReplacementResolution || future == action.CanonicalId);
    }

    private static bool TryAttackTarget(ICombatFrame frame, EntitySnapshot? aimedAt, out EntitySnapshot target, out ulong? native)
    {
        if (aimedAt is not { } candidate)
            return TargetQuery.TryAttackTarget(frame, out target, out native, AttackRange);

        target = candidate;
        native = candidate.IsHostile == true ? null : candidate.ObjectId;
        return true;
    }

    internal long EffectiveNextDowntimeInMs(ICombatFrame frame, long nowMs, bool hasAttackableTarget = false)
    {
        var ignoreCurrentUntargetable = hasAttackableTarget
            && _timeline.IsUntargetableAt(nowMs)
            && !_timeline.IsActionLockedAt(nowMs);
        var timelineDowntime = ignoreCurrentUntargetable ? long.MaxValue : _timeline.NextDowntimeInMs(nowMs);
        if (!_timeline.HasFacts
            && frame.WorldHints is { IsAvailable: true, NextDowntimeInMs: >= 0 and var worldDowntime })
        {
            return worldDowntime;
        }

        return timelineDowntime;
    }

    /// <summary>当前停手窗口剩余毫秒：时间轴声明优先，其次回退世界提示的回场倒计时；未知返回 null。</summary>
    internal long? DowntimeRemainingMs(ICombatFrame frame, long nowMs)
    {
        if (_timeline.HasFacts)
        {
            return _timeline.DowntimeEndMs(nowMs, nowMs) is { } end && end > nowMs ? end - nowMs : null;
        }

        if (frame.WorldHints is { IsAvailable: true, NextDowntimeEndInMs: >= 0 and < int.MaxValue and var hintEnd } hints
            && hints.NextDowntimeInMs is null or 0)
        {
            return hintEnd;
        }

        return null;
    }

    internal bool IsTimelineBurstHeld(long nowMs, long fightRemainingMs)
    {
        if (!_timeline.HasBurstWindows || _timeline.IsBurstAllowed(nowMs))
            return false;

        var nextIn = _timeline.NextAllowedBurstInMs(nowMs);
        return nextIn <= 35_000 && (fightRemainingMs == long.MaxValue || fightRemainingMs > nextIn + 10_000);
    }

    internal bool IsTimelineDanceHeld(long nowMs, long fightRemainingMs)
    {
        if (!_timeline.HasBurstWindows || _timeline.IsBurstAllowed(nowMs))
            return false;

        var nextIn = _timeline.NextAllowedBurstInMs(nowMs);
        return nextIn > TechnicalDancePrepLeadMs
            && nextIn <= 35_000
            && (fightRemainingMs == long.MaxValue || fightRemainingMs > nextIn + 10_000);
    }

    internal long EffectiveTechnicalCooldown(long rawTechCd, long nowMs, long fightRemainingMs)
    {
        if (!IsTimelineDanceHeld(nowMs, fightRemainingMs))
            return rawTechCd;
        return Math.Max(rawTechCd, _timeline.NextAllowedBurstInMs(nowMs) - TechnicalDancePrepLeadMs);
    }

    // 技巧舞步变为提拉纳或舞步收尾时，按钮上的公共冷却不能作为下次大舞的复唱。
    internal static long TechnicalCooldown(ICombatFrame frame) =>
        FrameQuery.Action(frame, TechnicalStep.Key) is
            { IsUnlocked: true, ResolvedId: TechnicalStepId, CooldownRemainingMs: >= 0 and { } ms }
            ? ms
            : TechnicalStepRecastMs;

    internal static long DanceOfTheDawnRemaining(ICombatFrame frame) =>
        Remaining(frame, DanceOfTheDawnReadyStatus);

    internal static long MaxStatusRemaining(ICombatFrame frame, uint first, uint second) =>
        Math.Max(Remaining(frame, first), Remaining(frame, second));

    internal static long Remaining(ICombatFrame frame, uint statusId) =>
        FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, statusId) ?? 0;

    internal static bool HasStatus(ICombatFrame frame, uint statusId) =>
        FrameQuery.HasOwnedPlayerStatus(in frame, statusId);

    internal static ResolverResult Hit(in ActionCatalogEntry action) => IntentBuild.Gcd(action.Key);
    internal static ResolverResult SelfGcd(in ActionCatalogEntry action) => IntentBuild.Gcd(action.Key, ActionTarget.Self);
    internal static ResolverResult LocalGcd(in ActionCatalogEntry action)
    {
        var result = IntentBuild.Gcd(action.Key, ActionTarget.Self);
        return ResolverResult.Execute(result.Intent with { ConfirmPolicy = ConfirmPolicy.LocalDispatch });
    }
    internal static ResolverResult SelfOgcd(in ActionCatalogEntry action) => IntentBuild.Ogcd(action.Key, target: ActionTarget.Self);
    internal static ResolverResult StrikeOgcd(in ActionCatalogEntry action) => IntentBuild.Ogcd(action.Key);
}
