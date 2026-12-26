using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using static AEAssist4.Jobs.Reaper.ReaperActions;
using static AEAssist4.Jobs.Reaper.ReaperJobFacts;

namespace AEAssist.ACR.ReaperAI;

/// <summary>按国服 7.58 钐镰客机制、死亡烙印覆盖、魂衣/夜游魂爆发与时间轴前瞻管理跨帧状态与纯优先级调度。</summary>
internal sealed class ReaperPolicy(ICombatTimeline? timelineSource = null)
{
    internal const long HarpePullLeadMs = 1_400;
    internal const long EnhancedHarpePullLeadMs = 300;
    internal const long FightEndDumpMs = 12_000;
    internal const long DowntimeDumpMs = 5_000;
    internal const long DowntimeBurstHoldMs = 12_000;
    internal const long TransitionEffectGraceMs = 1_500;

    internal static readonly BurstWindowOptions BurstOptions = new(
        OpenerDelayMs: 5_000,
        ExcludePlayerSource: true,
        CarryHorizonMs: 15_000);

    private readonly struct AdviceEvalState(ReaperPolicy policy, ICallbackContext? context, ActionKind kind)
    {
        public readonly ReaperPolicy Policy = policy;
        public readonly ICallbackContext? Context = context;
        public readonly ActionKind Kind = kind;
    }

    private readonly struct ForecastEvalState(ReaperPolicy policy, ICallbackContext? context, EntitySnapshot? aimedAt)
    {
        public readonly ReaperPolicy Policy = policy;
        public readonly ICallbackContext? Context = context;
        public readonly EntitySnapshot? AimedAt = aimedAt;
    }

    private static readonly CandidateTargetEvaluator<AdviceEvalState> AdviceEvaluator = EvaluateAdviceCandidate;
    private static readonly Func<ICombatFrame, EntitySnapshot, ActionCatalogKey, bool> AdviceCanAim = CanAimAdviceCandidate;
    private static readonly GcdForecastEvaluator<ForecastEvalState> ForecastEvaluator = EvaluateGcdForecast;

    private readonly AcrTimelineView _timeline = new();
    private readonly ReaperTracker _tracker = new();
    private readonly MotionStateTracker _motion = new();
    private FrameSliceMemo<EntitySnapshot, DungeonPackMetrics> _trashMemo;
    private FrameSliceMemo<StatusSnapshot, long> _raidMemo;
    private GcdForecastMemo _gcdForecastMemo;

    /// <summary>重置跨帧时间轴、战斗计时器、相对爆发锚点与单帧缓存。</summary>
    public void Reset()
    {
        _timeline.Reset();
        _tracker.Reset();
        _motion.Reset();
        _trashMemo.Reset();
        _raidMemo.Reset();
        _gcdForecastMemo.Reset();
    }

    /// <summary>按帧刷新时间轴并追踪入战时刻、移动状态与自身核心爆发节拍。</summary>
    public void Observe(ICombatFrame frame)
    {
        _timeline.Refresh(timelineSource);
        var hasTarget = TargetQuery.TryAttackTarget(frame, out var attackTarget, out _, RangedRange);
        _motion.Observe(frame, hasTarget);
        _tracker.Observe(frame, hasTarget ? attackTarget : null);
    }

    internal BurstWindowSnapshot ReadBurstWindow(
        ICombatFrame frame,
        in EntitySnapshot target,
        long timelineNowMs,
        bool arcaneCircleActive,
        long cachedRaidRemainingMs)
    {
        var timeline = RefreshTimeline();
        var acState = FrameQuery.Action(frame, ArcaneCircle.Key);
        long? ownCycleCd = acState is { IsUnlocked: true, CooldownRemainingMs: >= 0 and < long.MaxValue and var cd }
            ? cd
            : null;
        return BurstWindowSnapshot.Read(
            frame,
            target,
            timeline,
            timelineNowMs,
            _tracker.Snapshot.BurstCadence,
            arcaneCircleActive,
            ownCycleCd,
            in BurstOptions,
            cachedRaidRemainingMs: cachedRaidRemainingMs);
    }

    internal ReaperTrackerSnapshot TrackerSnapshot => _tracker.Snapshot;
    internal MotionStateTracker Motion => _motion;

    /// <summary>评估脱战拉怪前的播魂种与倒计时勾刃。</summary>
    public ResolverResult Pull(ICombatFrame frame, IResolverContext? context = null) =>
        PickPull(frame, context);

    /// <summary>求值当前帧 GCD 动作。</summary>
    public ResolverResult Gcd(ICombatFrame frame, IResolverContext? context = null) =>
        Gcd(frame, context, out _);

    /// <summary>求值当前帧 GCD 动作并输出命中规则标识。</summary>
    public ResolverResult Gcd(ICombatFrame frame, IResolverContext? context, out string? matchedRuleId)
    {
        var state = new AdviceEvalState(this, context, ActionKind.Gcd);
        if (AoeTargetingHelper.TryResolveAdvice(
                frame,
                RangedRange,
                in state,
                AdviceEvaluator,
                out var suggested,
                out matchedRuleId,
                AdviceCanAim))
        {
            return suggested;
        }

        return EvaluateGcdCore(frame, aimedAt: null, GcdEvalMode.Execute, context, out matchedRuleId);
    }

    /// <summary>求值当前帧 oGCD 动作。</summary>
    public ResolverResult Ogcd(ICombatFrame frame, IResolverContext? context = null) =>
        Ogcd(frame, context, out _);

    /// <summary>求值当前帧 oGCD 动作并输出命中规则标识。</summary>
    public ResolverResult Ogcd(ICombatFrame frame, IResolverContext? context, out string? matchedRuleId)
    {
        var state = new AdviceEvalState(this, context, ActionKind.Ogcd);
        if (AoeTargetingHelper.TryResolveAdvice(
                frame,
                RangedRange,
                in state,
                AdviceEvaluator,
                out var suggested,
                out matchedRuleId,
                AdviceCanAim))
        {
            return suggested;
        }

        return PickOgcd(frame, aimedAt: null, context, out matchedRuleId);
    }

    private static bool CanAimAdviceCandidate(
        ICombatFrame frame,
        EntitySnapshot candidate,
        ActionCatalogKey actionKey) =>
        TryState(frame, out var level, out _)
        && FrameQuery.Action(frame, actionKey) is { ResolvedId: > 0 and var resolvedId }
        && AoeTargetingHelper.CanAim(frame, in candidate, actionKey, ReaperTargeting.MaxRangeFor(level, resolvedId));

    private static ResolverResult EvaluateAdviceCandidate(
        ICombatFrame frame,
        in EntitySnapshot candidate,
        in AdviceEvalState state,
        out string? matchedRuleId) =>
        state.Kind == ActionKind.Gcd
            ? state.Policy.EvaluateGcdCore(frame, candidate, GcdEvalMode.Execute, state.Context, out matchedRuleId)
            : state.Policy.PickOgcd(frame, candidate, state.Context, out matchedRuleId);

    private static ResolverResult EvaluateGcdForecast(
        ICombatFrame frame,
        GcdEvalMode mode,
        ulong _,
        in ForecastEvalState state,
        out string? matchedRuleId) =>
        state.Policy.EvaluateGcdCore(frame, state.AimedAt, mode, state.Context, out matchedRuleId);

    private static ResolverResult PickPull(ICombatFrame frame, ICallbackContext? context)
    {
        if (frame.Encounter.InCombat == true
            || frame.Encounter.DutyState == DutyState.Complete
            || frame.Encounter.IsBetweenAreas == true
            || FrameQuery.IsCurrentTargetInCombat(frame)
            || (frame.ExecutionWindow.PullWindowOpen && frame.ExecutionWindow.PrePullOpenMs is not > 0)
            || !frame.ExecutionWindow.CanSubmitGcd
            || !TryState(frame, out var level, out _))
        {
            return ResolverResult.NoDecision;
        }

        var countdown = frame.ExecutionWindow.PrePullOpenMs;
        if (countdown is > 0 and <= HarpePullLeadMs)
        {
            var hasEnhancedHarpe = HasStatus(frame, EnhancedHarpeStatus);
            var pullLeadMs = hasEnhancedHarpe ? EnhancedHarpePullLeadMs : HarpePullLeadMs;
            if (countdown <= pullLeadMs
                && (hasEnhancedHarpe || !FrameQuery.CannotHardcast(frame))
                && TargetQuery.TryAttackTarget(frame, out var target, out var native, RangedRange)
                && TargetQuery.IsBossOrHighEndTarget(frame, in target)
                && ReadyOnTarget(frame, Harpe, target, FrameQuery.HitboxDistanceYalms(frame.Player, target) is <= RangedRange, native))
            {
                return IntentBuild.Gcd(Harpe.Key, ActionTarget.ForObjectId(target.ObjectId), prePull: true);
            }

            return ResolverResult.NoDecision;
        }

        if (level >= SoulsowLevel && !HasStatus(frame, SoulsowStatus)
            && !FrameQuery.RecentlyUsedAction(frame, Soulsow.Key, 1_500)
            && ActionReadyQuery.TryReadyResolved(FrameQuery.Action(frame, Soulsow.Key), Soulsow, frame.AoeDisabled, out var soulsowResolved)
            && soulsowResolved == SoulsowId)
        {
            return IntentBuild.Gcd(Soulsow.Key, ActionTarget.Self, prePull: countdown is > 0);
        }

        return ResolverResult.NoDecision;
    }

    /// <summary>预测下一发 GCD 战技所需的身位方向，供宿主身位提示 fact 与自动真北使用（远离躲机制时不置空）。</summary>
    internal byte EvaluateDesiredPositional(ICombatFrame frame, ICallbackContext? context)
    {
        var plan = EvaluatePositionalPlan(frame, context);
        return plan.TrueNorthBuffActive ? JobActionPositional.None : plan.Primary.RequiredSide;
    }

    /// <summary>
    /// 构建忽略近战 3 码射程约束的 4 步前瞻钐镰客身位计划（零堆分配）：
    /// 覆盖妖异之镰/处刑人 1–2 连发（缢杀背 ↔ 绞决侧）、无强化可重排备选身位，以及灵魂 ≥ 50 即将触发隐匿/暴食时的下步预站位。
    /// </summary>
    internal MeleePositionalPlan EvaluatePositionalPlan(ICombatFrame frame, ICallbackContext? context)
    {
        if (!MeleePositionalQuery.CanEvaluateForPlan(frame, out var target, out var trueNorthActive, RangedRange)
            || !TryState(frame, out var level, out var gauge)
            || level < SoulReaverLevel)
        {
            return MeleePositionalPlan.None;
        }

        _timeline.Refresh(timelineSource);
        var publishedAtMs = unchecked((int)frame.Header.SampledAtMs);
        var withinMelee = FrameQuery.HitboxDistanceYalms(frame.Player, target) is <= MeleeRange;

        var planFlags = MeleePositionalPlanFlags.None;
        if (trueNorthActive)
            planFlags |= MeleePositionalPlanFlags.TrueNorthBuffActive;
        if (!withinMelee)
            planFlags |= MeleePositionalPlanFlags.RangeUnconstrainedForecast;

        var enshrouded = HasStatus(frame, EnshroudedStatus) || gauge.LemureShroud > 0 || gauge.EnshroudedRemainingMs > 0;
        if (enshrouded)
            return MeleePositionalPlan.Create(target.ObjectId, publishedAtMs, planFlags, ReadOnlySpan<MeleePositionalStep>.Empty);

        var circleHits = TargetQuery.CountHostileInCircle(frame.Entities.Span, frame.Player.PositionYalms, CircleRadius);
        var coneHits = CountHostileInCone(frame, target, ConeRange, ConeHalfAngleRadians);
        var enhanced = level >= PotencyMastery3Level && (HasStatus(frame, EnhancedGibbetStatus) || HasStatus(frame, EnhancedGallowsStatus));
        if (!frame.AoeDisabled && (coneHits >= (enhanced ? 4 : 3) || circleHits >= 4))
            return MeleePositionalPlan.Create(target.ObjectId, publishedAtMs, planFlags, ReadOnlySpan<MeleePositionalStep>.Empty);

        var hasExec = HasStatus(frame, ExecutionerStatus);
        var hasReaver = !hasExec && HasStatus(frame, SoulReaverStatus);
        var procStacks = hasExec
            ? Math.Max(1, StatusQuery.OwnedStacks(frame, frame.Player.ObjectId, ExecutionerStatus))
            : hasReaver
                ? Math.Max(1, StatusQuery.OwnedStacks(frame, frame.Player.ObjectId, SoulReaverStatus))
                : 0;

        var burstCongested = HasStatus(frame, ArcaneCircleStatus) || hasExec;
        if (burstCongested)
            planFlags |= MeleePositionalPlanFlags.BurstWeaveCongested;

        var gcdMs = MeleePositionalQuery.EffectiveGcdDurationMs(frame, (int)BaseGcdMs);
        var etaMs = MeleePositionalQuery.NextGcdEtaMs(frame);
        var hasEnhGallows = HasStatus(frame, EnhancedGallowsStatus);
        var hasEnhGibbet = !hasEnhGallows && HasStatus(frame, EnhancedGibbetStatus);

        Span<MeleePositionalStep> steps = stackalloc MeleePositionalStep[MeleePositionalPlan.MaxSteps];
        var count = 0;

        if (procStacks > 0)
        {
            byte firstSide;
            byte altSide = JobActionPositional.None;
            if (hasEnhGallows)
            {
                firstSide = JobActionPositional.Rear;
            }
            else if (hasEnhGibbet)
            {
                firstSide = JobActionPositional.Flank;
            }
            else
            {
                var pref = ReaperBudget.ParseFirstPositional(SettingQuery.ReadOptionOrDefault(context, ReaperSettings.FirstPositional, ReaperSettings.FirstPosAuto));
                // 计划通道使用不依赖机制反馈的规范化主身位（Auto 按玩家当前几何扇区就近判定），防止与全局规划器产生 60Hz 振荡。
                var preferRear = pref switch
                {
                    ReaperFirstPositional.Rear => true,
                    ReaperFirstPositional.Flank => false,
                    _ => ReaperPositional.EvaluatePlayerSector(frame.Player, in target) == JobActionPositional.Rear,
                };
                firstSide = preferRear ? JobActionPositional.Rear : JobActionPositional.Flank;
                if (pref == ReaperFirstPositional.Auto)
                {
                    altSide = JobActionPositional.OppositePositionalSide(firstSide);
                    planFlags |= MeleePositionalPlanFlags.HasReorderableCombo;
                }
            }

            var s0Flags = MeleePositionalStepFlags.AllowsTrueNorth
                | (hasExec ? MeleePositionalStepFlags.BurstCritical : MeleePositionalStepFlags.Committed);
            if (burstCongested)
                s0Flags |= MeleePositionalStepFlags.WeaveCongested;
            steps[count++] = new MeleePositionalStep(etaMs, firstSide, 60, altSide, 0, s0Flags);

            if (procStacks >= 2)
            {
                var secondSide = JobActionPositional.OppositePositionalSide(firstSide);
                var s1Flags = MeleePositionalStepFlags.Committed | MeleePositionalStepFlags.AllowsTrueNorth;
                if (hasExec)
                    s1Flags |= MeleePositionalStepFlags.BurstCritical;
                steps[count++] = new MeleePositionalStep(etaMs + gcdMs, secondSide, 60, 0, 0, s1Flags);
            }

            return MeleePositionalPlan.Create(target.ObjectId, publishedAtMs, planFlags, steps[..count]);
        }

        // 未持妖异之镰/处刑人但灵魂 >= 50 且即将进入暴食/隐匿挥割时，在 Slot[1] 发出即将到来的背/侧预站位提示（Slot[0] 为当前无身位 GCD）。
        if (gauge.Soul >= SoulCost)
        {
            byte upcomingSide;
            byte upcomingAlt = JobActionPositional.None;
            if (hasEnhGallows)
            {
                upcomingSide = JobActionPositional.Rear;
            }
            else if (hasEnhGibbet)
            {
                upcomingSide = JobActionPositional.Flank;
            }
            else
            {
                var pref = ReaperBudget.ParseFirstPositional(SettingQuery.ReadOptionOrDefault(context, ReaperSettings.FirstPositional, ReaperSettings.FirstPosAuto));
                // 计划通道使用不依赖机制反馈的规范化主身位（Auto 按玩家当前几何扇区就近判定），防止与全局规划器产生 60Hz 振荡。
                var preferRear = pref switch
                {
                    ReaperFirstPositional.Rear => true,
                    ReaperFirstPositional.Flank => false,
                    _ => ReaperPositional.EvaluatePlayerSector(frame.Player, in target) == JobActionPositional.Rear,
                };
                upcomingSide = preferRear ? JobActionPositional.Rear : JobActionPositional.Flank;
                if (pref == ReaperFirstPositional.Auto)
                {
                    upcomingAlt = JobActionPositional.OppositePositionalSide(upcomingSide);
                    planFlags |= MeleePositionalPlanFlags.HasReorderableCombo;
                }
            }

            steps[count++] = new MeleePositionalStep(etaMs, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.None);
            steps[count++] = new MeleePositionalStep(etaMs + gcdMs, upcomingSide, 60, upcomingAlt, 0, MeleePositionalStepFlags.AllowsTrueNorth);
            var gluttonyReadySoon = level >= GluttonyLevel
                && FrameQuery.Action(frame, Gluttony.Key) is { IsUnlocked: true, CooldownRemainingMs: <= 2_500 };
            if (gluttonyReadySoon)
            {
                steps[count++] = new MeleePositionalStep(
                    etaMs + 2 * gcdMs,
                    JobActionPositional.OppositePositionalSide(upcomingSide),
                    60,
                    0,
                    0,
                    MeleePositionalStepFlags.AllowsTrueNorth | MeleePositionalStepFlags.BurstCritical);
            }

            return MeleePositionalPlan.Create(target.ObjectId, publishedAtMs, planFlags, steps[..count]);
        }

        return MeleePositionalPlan.Create(target.ObjectId, publishedAtMs, planFlags, ReadOnlySpan<MeleePositionalStep>.Empty);
    }

    internal static bool ResolveUnbuffedPreferRear(ICombatFrame frame, in EntitySnapshot target)
    {
        var feedback = frame.WorldHints.MeleePositional;
        if (feedback.IsAvailable
            && (feedback.TargetObjectId == 0 || feedback.TargetObjectId == target.ObjectId)
            && !feedback.IsWallOrGeometricallyOmni)
        {
            if (feedback.RecommendedSide == JobActionPositional.Rear)
                return true;
            if (feedback.RecommendedSide == JobActionPositional.Flank)
                return false;
            if (feedback.SafeSectorsAtNextPosMask != PositionalSectorMask.None)
            {
                var rearSafe = feedback.IsSideSafeAtNextPos(JobActionPositional.Rear);
                var flankSafe = feedback.IsSideSafeAtNextPos(JobActionPositional.Flank);
                if (rearSafe != flankSafe)
                    return rearSafe;
            }
        }

        return ReaperPositional.EvaluatePlayerSector(frame.Player, in target) == JobActionPositional.Rear;
    }

    internal ResolverResult ForecastGcd(
        ICombatFrame frame,
        GcdEvalMode mode,
        EntitySnapshot? aimedAt,
        ICallbackContext? context,
        out string? matchedRuleId)
    {
        var targetKey = aimedAt?.ObjectId ?? frame.CurrentTarget.ObjectId ?? 0UL;
        var extraFlags = PackGcdMemoFlags(frame, aimedAt.HasValue, context);
        var state = new ForecastEvalState(this, context, aimedAt);
        return _gcdForecastMemo.GetOrEvaluate(
            frame,
            targetKey,
            mode,
            extraFlags,
            in state,
            ForecastEvaluator,
            out matchedRuleId);
    }

    internal ResolverResult PickGcd(
        ICombatFrame frame,
        EntitySnapshot? aimedAt = null,
        bool forecast = false,
        ICallbackContext? context = null) =>
        PickGcd(frame, aimedAt, forecast, context, out _);

    internal ResolverResult PickGcd(
        ICombatFrame frame,
        EntitySnapshot? aimedAt,
        bool forecast,
        ICallbackContext? context,
        out string? matchedRuleId) =>
        forecast
            ? ForecastGcd(frame, GcdEvalMode.ForecastConstrained, aimedAt, context, out matchedRuleId)
            : EvaluateGcdCore(frame, aimedAt, GcdEvalMode.Execute, context, out matchedRuleId);

    private ResolverResult EvaluateGcdCore(
        ICombatFrame frame,
        EntitySnapshot? aimedAt,
        GcdEvalMode mode,
        ICallbackContext? context,
        out string? matchedRuleId)
    {
        if (mode == GcdEvalMode.Execute && !frame.ExecutionWindow.CanSubmitGcd)
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        var pullWindowEngage = frame.ExecutionWindow.PullWindowOpen && frame.ExecutionWindow.PrePullOpenMs is not > 0;
        if (frame.Encounter.InCombat != true && !frame.IsProactiveAttack && !FrameQuery.IsCurrentTargetInCombat(frame) && !pullWindowEngage)
        {
            if (mode != GcdEvalMode.Execute)
            {
                matchedRuleId = null;
                return ResolverResult.NoDecision;
            }

            var pullResult = PickPull(frame, context);
            matchedRuleId = pullResult.Outcome == ResolverOutcome.NoDecision ? null : "rpr.gcd.pull";
            return pullResult;
        }

        if (!TryState(frame, out var level, out var gauge))
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        if (!TryAttackTarget(frame, aimedAt, out var target, out var native))
        {
            if (mode == GcdEvalMode.Execute
                && frame.Encounter.InCombat == true
                && TryCastDowntimeSoulsow(frame, context, level, out var downtimeSoulsow))
            {
                matchedRuleId = "rpr.gcd.downtime-soulsow";
                return downtimeSoulsow;
            }

            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        var ctx = new ReaperGcdContext(
            frame,
            context,
            this,
            level,
            gauge,
            target,
            native,
            mode);
        return ReaperGcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    internal ResolverResult PickOgcd(ICombatFrame frame, EntitySnapshot? aimedAt = null, ICallbackContext? context = null) =>
        PickOgcd(frame, aimedAt, context, out _);

    internal ResolverResult PickOgcd(
        ICombatFrame frame,
        EntitySnapshot? aimedAt,
        ICallbackContext? context,
        out string? matchedRuleId)
    {
        if (frame.Encounter.InCombat != true || !TryState(frame, out var level, out var gauge))
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        if (!TryAttackTarget(frame, aimedAt, out var target, out var native))
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        var ctx = new ReaperOgcdContext(
            frame,
            context,
            this,
            level,
            gauge,
            target,
            native);
        return ReaperOgcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    internal AcrTimelineView RefreshTimeline()
    {
        _timeline.Refresh(timelineSource);
        return _timeline;
    }

    internal long TimelineNowMs(ICombatFrame frame) => _tracker.TimelineNowMs(frame);

    internal bool IsTimelineBurstHeld(long nowMs, long fightRemainingMs)
    {
        var timeline = RefreshTimeline();
        if (!timeline.HasBurstWindows || timeline.IsBurstAllowed(nowMs))
            return false;

        var nextIn = timeline.NextAllowedBurstInMs(nowMs);
        return nextIn <= 35_000 && (fightRemainingMs == long.MaxValue || fightRemainingMs > nextIn + 10_000);
    }

    internal DungeonPackMetrics MeasureTrashCached(ICombatFrame frame, in EntitySnapshot target) =>
        FrameMemo.GetDungeonPack(ref _trashMemo, frame, in target);

    internal long ReadRaidBuffRemainingCached(ICombatFrame frame, ulong targetObjectId) =>
        FrameMemo.GetRaidBuffRemainingMs(ref _raidMemo, frame, targetObjectId, excludePlayerSource: true);

    internal static bool IsHarvestMoonReady(ICombatFrame frame, ulong? native, bool forecast)
    {
        if (Ready(frame, HarvestMoon, native, forecast))
            return true;

        var soulsowState = FrameQuery.Action(frame, Soulsow.Key);
        if (ActionReadyQuery.TryReadyResolved(soulsowState, Soulsow, frame.AoeDisabled, out var current)
            && current == HarvestMoonId
            && ActionReadyQuery.AcceptsNativeTarget(soulsowState, native))
        {
            return true;
        }

        return forecast && ActionReadyQuery.TryReadyByResolved(
                soulsowState,
                Soulsow,
                Math.Max(0, frame.ExecutionWindow.GcdRemainingMs ?? 0),
                frame.AoeDisabled,
                out var future,
                native)
            && future == HarvestMoonId;
    }

    internal static ActionCatalogEntry? PickReplacement(
        ICombatFrame frame,
        in ActionCatalogEntry replacement,
        in ActionCatalogEntry baseAction,
        ulong? native = null,
        bool forecast = false)
    {
        if (Ready(frame, replacement, native, forecast))
            return replacement;

        if (replacement.CanonicalId == baseAction.CanonicalId
            || replacement.TargetCompatibility != baseAction.TargetCompatibility)
        {
            return null;
        }

        var state = FrameQuery.Action(frame, baseAction.Key);
        if (ActionReadyQuery.TryReadyResolved(state, baseAction, frame.AoeDisabled, out var current)
            && current == replacement.CanonicalId
            && ActionReadyQuery.AcceptsNativeTarget(state, native))
        {
            return baseAction;
        }

        if (forecast && ActionReadyQuery.TryReadyByResolved(
                state,
                baseAction,
                Math.Max(0, frame.ExecutionWindow.GcdRemainingMs ?? 0),
                frame.AoeDisabled,
                out var future,
                native)
            && future == replacement.CanonicalId)
        {
            return baseAction;
        }

        return null;
    }

    internal static bool NearChargeCap(ActionStateSnapshot? action, long horizonMs) =>
        action is { CurrentCharges: { } charges, MaximumCharges: > 1 and { } max }
        && (charges >= max || charges == max - 1 && action.Value.NextChargeRemainingMs is > 0 and { } next && next <= horizonMs);

    internal static int CountHostileInCone(ICombatFrame frame, EntitySnapshot target, float range, float halfAngleRadians)
    {
        if (frame.Player.PositionYalms is not { } origin || target.PositionYalms is not { } targetPos)
            return 0;

        var direction = targetPos - origin;
        var facing = direction.X != 0 || direction.Z != 0
            ? MathF.Atan2(direction.X, direction.Z)
            : frame.Player.FacingRadians ?? float.NaN;
        if (float.IsNaN(facing))
            return 0;

        var cone = new AoeCone(origin, facing, range, halfAngleRadians);
        var count = 0;
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (TargetQuery.CanBeHitByAoe(entity) && cone.Contains(entity))
                count++;
        }

        return count;
    }

    // 战斗中全图无可攻击敌对目标（典型上天/转场停手）时，静止读条播魂种白嫖下一轮 800 威力收获月。
    private bool TryCastDowntimeSoulsow(
        ICombatFrame frame,
        ICallbackContext? context,
        byte level,
        out ResolverResult result)
    {
        if (level < SoulsowLevel
            || frame.Player.IsDead == true
            || HasStatus(frame, SoulsowStatus)
            || HasStatus(frame, EnshroudedStatus)
            || HasStatus(frame, ExecutionerStatus)
            || HasStatus(frame, SoulReaverStatus)
            || (HasStatus(frame, PerfectioParataStatus) && Remaining(frame, PerfectioParataStatus) <= 10_000)
            || FrameQuery.CannotHardcast(frame)
            || FrameQuery.RecentlyUsedAction(frame, Soulsow.Key, 6_000)
            || HasAnyTargetableHostile(frame))
        {
            result = ResolverResult.NoDecision;
            return false;
        }

        if (frame.WorldHints.IsAvailable
            && frame.WorldHints.NextDowntimeInMs == 0
            && frame.WorldHints.NextDowntimeEndInMs is < 5_500)
        {
            result = ResolverResult.NoDecision;
            return false;
        }

        var nowMs = TimelineNowMs(frame);
        var fightRemainingMs = RefreshTimeline().FightRemainingMs(nowMs);
        if (fightRemainingMs <= 6_000)
        {
            result = ResolverResult.NoDecision;
            return false;
        }

        if (ActionReadyQuery.TryReadyResolved(FrameQuery.Action(frame, Soulsow.Key), Soulsow, frame.AoeDisabled, out var resolved)
            && resolved == SoulsowId)
        {
            result = SelfGcd(Soulsow);
            return true;
        }

        result = ResolverResult.NoDecision;
        return false;
    }

    private static bool HasAnyTargetableHostile(ICombatFrame frame)
    {
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity.IsHostile == true && entity.IsDead != true && entity.IsTargetable != false)
                return true;
        }

        return false;
    }

    internal static long GcdDuration(ICombatFrame frame) =>
        frame.ExecutionWindow.GcdDurationMs is > 0 and var gcd ? gcd : BaseGcdMs;

    internal static long ArcaneCircleCooldown(ICombatFrame frame) =>
        FrameQuery.Action(frame, ArcaneCircle.Key) is { IsUnlocked: true, CooldownRemainingMs: { } ms }
            ? ms
            : ArcaneCircleRecastMs;

    internal static long GluttonyCooldown(ICombatFrame frame) =>
        FrameQuery.Action(frame, Gluttony.Key) is { IsUnlocked: true, CooldownRemainingMs: { } ms }
            ? ms
            : GluttonyRecastMs;

    internal static bool TryState(ICombatFrame frame, out byte level, out ReaperGauge gauge)
    {
        gauge = frame.JobGauge?.Reaper ?? default;
        return RoutineGuard.TryActiveLevel(frame, JobId.Reaper, MinLevel, MaxLevel, out level)
            && frame.JobGauge?.Reaper is not null;
    }

    internal static bool Ready(ICombatFrame frame, in ActionCatalogEntry action, ulong? native = null, bool forecast = false)
    {
        var state = FrameQuery.Action(frame, action.Key);
        if (ActionReadyQuery.TryReadyResolved(state, action, frame.AoeDisabled, out var current)
            && (action.RequiresReplacementResolution || current == action.CanonicalId)
            && ActionReadyQuery.AcceptsNativeTarget(state, native))
        {
            return true;
        }

        return forecast && ActionReadyQuery.TryReadyByResolved(
                state,
                action,
                Math.Max(0, frame.ExecutionWindow.GcdRemainingMs ?? 0),
                frame.AoeDisabled,
                out var future,
                native)
            && (action.RequiresReplacementResolution || future == action.CanonicalId);
    }

    internal static bool ReadyOnTarget(
        ICombatFrame frame,
        in ActionCatalogEntry action,
        EntitySnapshot? target,
        bool withinRange,
        ulong? native = null,
        bool forecast = false) =>
        Ready(frame, action, native, forecast) && CanReach(frame, action, target, withinRange);

    internal static bool CanReach(ICombatFrame frame, in ActionCatalogEntry action, EntitySnapshot? target, bool withinRange) =>
        action.TargetCompatibility == ActionTargetCompatibility.Self
        || (target is { } enemy
            && (enemy.IsHostile == true || FrameQuery.Action(frame, action.Key)?.NativeAcceptedTargetObjectId == enemy.ObjectId)
            && TargetQuery.CanReach(frame, action.Key, enemy.ObjectId, withinRange));

    private static bool TryAttackTarget(ICombatFrame frame, EntitySnapshot? aimedAt, out EntitySnapshot target, out ulong? native)
    {
        if (aimedAt is not { } candidate)
            return TargetQuery.TryAttackTarget(frame, out target, out native);

        target = candidate;
        native = candidate.IsHostile == true ? null : candidate.ObjectId;
        return true;
    }

    // 播魂种（Soulsow）为无倒计时的常驻状态，真机采样时 RemainingMs 可为 0，切图后 SourceObjectId 可为空或无效哨兵。
    internal static bool HasStatus(ICombatFrame frame, uint statusId) =>
        FrameQuery.HasOwnedPlayerStatus(in frame, statusId);

    private static readonly ActionCatalogKey[] AvatarTriggerKeys =
    [
        BloodStalk.Key, UnveiledGibbet.Key, UnveiledGallows.Key, GrimSwathe.Key
    ];

    private static ReadOnlySpan<uint> EnshroudSpenderIds =>
        [VoidReapingId, CrossReapingId, GrimReapingId, CommunioId];

    private static ReadOnlySpan<uint> ReaverSpenderIds =>
        [GibbetId, GallowsId, GuillotineId, ExecutionersGibbetId, ExecutionersGallowsId, ExecutionersGuillotineId];

    internal static bool IsEnshroudPending(ICombatFrame frame)
    {
        if (HasStatus(frame, EnshroudedStatus))
            return false;

        if (PendingEffectQuery.IsTransitionPending(frame, Enshroud.Key, TransitionEffectGraceMs, EnshroudSpenderIds))
            return true;

        return !PendingEffectQuery.IsActionOnDebounce(frame, Enshroud.Key, TransitionEffectGraceMs)
            && PendingEffectQuery.IsSingleChargeCooldownRecentlyStarted(frame, Enshroud.Key, TransitionEffectGraceMs, [EnshroudId]);
    }

    internal static bool IsReaverOrExecutionerPending(ICombatFrame frame)
    {
        if (HasStatus(frame, EnshroudedStatus)
            || HasStatus(frame, ExecutionerStatus)
            || HasStatus(frame, SoulReaverStatus))
        {
            return false;
        }

        var gluttonyPending = PendingEffectQuery.IsTransitionPending(frame, Gluttony.Key, TransitionEffectGraceMs, ReaverSpenderIds)
            || (!PendingEffectQuery.IsActionOnDebounce(frame, Gluttony.Key, TransitionEffectGraceMs)
                && PendingEffectQuery.IsSingleChargeCooldownRecentlyStarted(frame, Gluttony.Key, TransitionEffectGraceMs, [GluttonyId]));
        if (gluttonyPending)
            return true;

        if (PendingEffectQuery.IsTransitionPending(frame, AvatarTriggerKeys, TransitionEffectGraceMs, ReaverSpenderIds))
            return true;

        if (FrameQuery.TryFindLatestActiveAction(frame, AvatarTriggerKeys, TransitionEffectGraceMs, out _))
            return false;

        // 仅在未紧邻夜游魂切割/钐割时检查化身系冷却起转，避免刚退出夜游魂附体时误判共组冷却。
        return !PendingEffectQuery.IsActionOnDebounce(frame, LemuresSlice.Key, AvatarRecastMs)
            && !PendingEffectQuery.IsActionOnDebounce(frame, LemuresScythe.Key, AvatarRecastMs)
            && (PendingEffectQuery.IsSingleChargeCooldownRecentlyStarted(
                    frame, BloodStalk.Key, TransitionEffectGraceMs,
                    [BloodStalkId, UnveiledGibbetId, UnveiledGallowsId, GrimSwatheId])
                || PendingEffectQuery.IsSingleChargeCooldownRecentlyStarted(
                    frame, UnveiledGibbet.Key, TransitionEffectGraceMs, [UnveiledGibbetId])
                || PendingEffectQuery.IsSingleChargeCooldownRecentlyStarted(
                    frame, UnveiledGallows.Key, TransitionEffectGraceMs, [UnveiledGallowsId])
                || PendingEffectQuery.IsSingleChargeCooldownRecentlyStarted(
                    frame, GrimSwathe.Key, TransitionEffectGraceMs, [GrimSwatheId]));
    }

    internal static long Remaining(ICombatFrame frame, uint statusId) =>
        FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, statusId) ?? 0;

    internal static long RemainingOnTarget(ICombatFrame frame, ulong targetObjectId, uint statusId) =>
        FrameQuery.OwnedStatusRemaining(frame, targetObjectId, statusId) ?? 0;

    internal static ResolverResult GcdIntent(in ActionCatalogEntry action, ActionTarget hostile) =>
        IntentBuild.Gcd(action.Key, action.TargetCompatibility == ActionTargetCompatibility.Self ? ActionTarget.Self : hostile);

    internal static ResolverResult SelfGcd(in ActionCatalogEntry action) =>
        IntentBuild.Gcd(action.Key, ActionTarget.Self);

    internal static ResolverResult OgcdIntent(in ActionCatalogEntry action, ActionTarget hostile) =>
        IntentBuild.Ogcd(action.Key, target: action.TargetCompatibility == ActionTargetCompatibility.Self ? ActionTarget.Self : hostile);

    internal static ResolverResult SelfOgcd(in ActionCatalogEntry action) =>
        IntentBuild.Ogcd(action.Key, target: ActionTarget.Self);

    private static ulong PackGcdMemoFlags(ICombatFrame frame, bool hasAimedAt, ICallbackContext? context)
    {
        var burstMode = (ulong)ReaperBudget.ParseBurstMode(SettingQuery.ReadOptionOrDefault(context, ReaperSettings.BurstMode, ReaperSettings.BurstModeAuto));
        var openerTiming = (ulong)ReaperBudget.ParseOpenerTiming(SettingQuery.ReadOptionOrDefault(context, ReaperSettings.OpenerArcaneGcd, ReaperSettings.OpenerGcd1));
        var firstPos = (ulong)ReaperBudget.ParseFirstPositional(SettingQuery.ReadOptionOrDefault(context, ReaperSettings.FirstPositional, ReaperSettings.FirstPosAuto));
        var harvestMode = (ulong)ReaperBudget.ParseHarvestMoonMode(SettingQuery.ReadOptionOrDefault(context, ReaperSettings.HarvestMoonMode, ReaperSettings.HarvestMoonSmart));
        var potionCadence = (ulong)ReaperBudget.ParsePotionCadence(SettingQuery.ReadOptionOrDefault(context, ReaperSettings.PotionCadence, ReaperSettings.PotionCadence06));
        var ddRefreshBucket = (ulong)Math.Clamp((SettingQuery.ReadIntOrDefault(context, ReaperSettings.DeathsDesignRefreshMs, 4_500) - 2_000) / 500, 0, 15);
        byte playerSector = 0;
        if (TargetQuery.TryAttackTarget(frame, out var target, out _))
            playerSector = ReaperPositional.EvaluatePlayerSector(frame.Player, in target);

        var flags = (hasAimedAt ? 1UL : 0UL)
            | (frame.AoeDisabled ? 1UL << 1 : 0UL)
            | (frame.BurstDisabled ? 1UL << 2 : 0UL)
            | (frame.HoldCasts ? 1UL << 3 : 0UL)
            | (frame.IsProactiveAttack ? 1UL << 4 : 0UL)
            | (frame.Player.IsMoving == true ? 1UL << 5 : 0UL)
            | (frame.Encounter.InCombat == true ? 1UL << 6 : 0UL)
            | (!frame.DungeonSaveBurstDisabled ? 1UL << 7 : 0UL)
            | (frame.ExecutionWindow.PullWindowOpen ? 1UL << 10 : 0UL)
            | (frame.AutoPotionEnabled ? 1UL << 11 : 0UL)
            | (SettingQuery.ReadBoolOrDefault(context, ReaperSettings.AutoEnshroud, true) ? 1UL << 12 : 0UL)
            | ((burstMode & 3UL) << 13)
            | ((openerTiming & 3UL) << 15)
            | ((firstPos & 3UL) << 17)
            | ((harvestMode & 3UL) << 19)
            | ((potionCadence & 1UL) << 21)
            | ((ddRefreshBucket & 15UL) << 22)
            | (((ulong)playerSector & 3UL) << 26);
        var gcdRem = (ulong)(uint)Math.Max(0, frame.ExecutionWindow.GcdRemainingMs ?? 0) & 0xFFFFFUL;
        return flags | (gcdRem << 28);
    }
}
