using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using static AEAssist4.Jobs.Viper.ViperActions;
using static AEAssist4.Jobs.Viper.ViperJobFacts;

namespace AEAssist.ACR.ViperAI;

/// <summary>蝰蛇剑士（7.58 国服）纯优先级决策：维护跨帧时间轴、单帧切片与 GCD 前瞻缓存，并路由至分层规则表。</summary>
internal sealed class ViperPolicy(ICombatTimeline? timelineSource = null)
{
    internal const long CountdownLeadMs = 500;
    internal const long FightEndDumpMs = 10_000;
    internal const long DowntimeDumpMs = 5_000;
    internal const long SerpentsIreGraceMs = 1_500;
    internal const int AoeThreshold = 3;
    private const long TimelineBurstHoldMaxWaitMs = 35_000;

    internal static readonly uint[] ReawakenFollowUpIds = [Reawaken.CanonicalId];

    private readonly struct ForecastEvalState(ViperPolicy policy, ICallbackContext? context)
    {
        public readonly ViperPolicy Policy = policy;
        public readonly ICallbackContext? Context = context;
    }

    private static readonly GcdForecastEvaluator<ForecastEvalState> ForecastEvaluator = EvaluateGcdForecast;

    private static readonly BurstWindowOptions BurstOptions = new(
        OpenerDelayMs: 5_000,
        SelfBurstDurationMs: 20_000,
        CarryHorizonMs: 35_000,
        AllowNullBossInHighEndDuty: true,
        OwnBurstLeadDelayMs: 4_300);

    private static readonly BurstWindowOptions ShiftedBurstOptions = new(
        OpenerDelayMs: 5_000,
        SelfBurstDurationMs: 20_000,
        CarryHorizonMs: 35_000,
        AllowNullBossInHighEndDuty: true,
        OwnBurstLeadDelayMs: 0);

    private readonly AcrTimelineView _timeline = new();
    private readonly ViperTracker _tracker = new();
    private FrameSliceMemo<EntitySnapshot, DungeonPackMetrics> _trashMemo;
    private FrameSliceMemo<StatusSnapshot, long> _raidMemo;
    private FrameSliceMemo<EntitySnapshot, int> _aoeHitsMemo;
    private GcdForecastMemo _gcdForecastMemo;

    /// <summary>重置跨帧时间轴、战斗计时器与单帧切片缓存。</summary>
    public void Reset()
    {
        _timeline.Reset();
        _tracker.Reset();
        _trashMemo.Reset();
        _raidMemo.Reset();
        _aoeHitsMemo.Reset();
        _gcdForecastMemo.Reset();
    }

    /// <summary>按帧刷新时间轴视图快照并追踪入战时刻与自身核心爆发节拍。</summary>
    public void Observe(ICombatFrame frame)
    {
        _timeline.Refresh(timelineSource);
        var hasTarget = TargetQuery.TryAttackTarget(frame, out var attackTarget, out _, RangedReach);
        _tracker.Observe(frame, hasTarget ? attackTarget : null);
    }

    internal ViperTrackerSnapshot TrackerSnapshot => _tracker.Snapshot;

    internal long TimelineNowMs(ICombatFrame frame) => _tracker.TimelineNowMs(frame);

    /// <summary>预测下一发 GCD 战技所需的身位方向，供宿主身位提示 fact 使用（远离躲机制时不置空）。</summary>
    public byte EvaluateDesiredPositional(ICombatFrame frame, ICallbackContext? context)
    {
        var plan = EvaluatePositionalPlan(frame, context);
        return plan.TrueNorthBuffActive ? JobActionPositional.None : plan.Primary.RequiredSide;
    }

    /// <summary>
    /// 构建忽略近战 3 码射程约束的 8 步前瞻蝰蛇剑士身位计划（零堆分配）：
    /// 覆盖猛袭/疾速盘蛇 2 连发（侧↔背，双 buff 健康时附无损备选身位、次拍标记插槽拥挤）、
    /// 祖灵降临残余步接续基础连击，以及基础 1-2-3 侧/背终结技预站位。
    /// </summary>
    public MeleePositionalPlan EvaluatePositionalPlan(ICombatFrame frame, ICallbackContext? context)
    {
        if (!MeleePositionalQuery.CanEvaluateForPlan(frame, out var target, out var trueNorthActive, RangedReach)
            || !TryState(frame, out var level, out var gauge)
            || level < FinisherLevel)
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

        var aoeHits = CountAoeHits(frame);
        if (!frame.AoeDisabled && aoeHits >= AoeThreshold)
            return MeleePositionalPlan.Create(target.ObjectId, publishedAtMs, planFlags, ReadOnlySpan<MeleePositionalStep>.Empty);

        var huntersInstinctMs = Remaining(frame, HuntersInstinctStatus);
        var swiftscaledMs = Remaining(frame, SwiftscaledStatus);
        var rawGcdMs = MeleePositionalQuery.EffectiveGcdDurationMs(frame, NormalRecastMs);
        var baseGcdMs = (int)ViperMicroRollout.ComputeBaseGcdMs(rawGcdMs, swiftscaledMs);
        var unhastedBaseGcdMs = swiftscaledMs > 0
            ? Math.Clamp((int)MathF.Round(baseGcdMs / SwiftscaledHaste), 2_250, 2_520)
            : baseGcdMs;
        var hastedBaseGcdMs = swiftscaledMs > 0
            ? baseGcdMs
            : Math.Max(1_000, (int)(baseGcdMs * SwiftscaledHaste));
        var etaMs = MeleePositionalQuery.NextGcdEtaMs(frame);
        var bothBuffsHealthy = huntersInstinctMs > 12_000 && swiftscaledMs > 12_000;
        var maxTribute = level >= OuroborosLevel ? AnguineTributeCap : BaseAnguineTributeCap;
        var simTribute = HasStatus(frame, ReawakenedStatus) && gauge.AnguineTribute > 0
            ? (int)gauge.AnguineTribute
            : 0;
        var simDread = gauge.DreadCombo;
        var simCombo = frame.Player.Combo is { RemainingMs: > 0 } active ? active.LastActionId : 0u;
        var simHasHindVenom = HasStatus(frame, HindstungVenomStatus) || HasStatus(frame, HindsbaneVenomStatus);
        var simHasFlankVenom = HasStatus(frame, FlankstungVenomStatus) || HasStatus(frame, FlanksbaneVenomStatus);
        var burstCongested = ReadRaidBuffRemaining(frame, target.ObjectId) > 250
            || HasStatus(frame, ReadyToReawakenStatus)
            || HasStatus(frame, BurstPotionGuard.MedicatedStatusId);
        var nextWeaveCongested = HasPendingPoised(frame, level)
            || HasStatus(frame, HuntersVenomStatus)
            || HasStatus(frame, SwiftskinsVenomStatus)
            || HasStatus(frame, FellhuntersVenomStatus)
            || HasStatus(frame, FellskinsVenomStatus)
            || simDread is ViperDreadCombo.HuntersCoil or ViperDreadCombo.SwiftskinsCoil;

        // 近战可达且非祖灵/盘蛇态时先参考受限前瞻（例如即将插入强碎灵蛇、飞蛇之尾或祖灵降临）。
        var constrainedPrimaryId = 0u;
        if (withinMelee && simTribute == 0 && simDread == ViperDreadCombo.None)
        {
            var predicted = ForecastGcd(frame, GcdEvalMode.ForecastConstrained, context, out _);
            if (predicted.Outcome == ResolverOutcome.Execute
                && predicted.Intent.Kind == ActionKind.Gcd
                && FrameQuery.Action(frame, predicted.Intent.ActionKey)?.ResolvedId is { } rid)
            {
                constrainedPrimaryId = rid;
            }
        }

        Span<MeleePositionalStep> steps = stackalloc MeleePositionalStep[MeleePositionalPlan.MaxSteps];
        var count = 0;
        var accumEta = etaMs;
        var prevStepDelta = 0;
        var branchReorderable = false;

        for (var i = 0; i < MeleePositionalPlan.MaxSteps; i++)
        {
            if (i > 0 && prevStepDelta > 0)
            {
                if (huntersInstinctMs > 0)
                    huntersInstinctMs = Math.Max(0, huntersInstinctMs - prevStepDelta);
                if (swiftscaledMs > 0)
                    swiftscaledMs = Math.Max(0, swiftscaledMs - prevStepDelta);
                bothBuffsHealthy = huntersInstinctMs > 12_000 && swiftscaledMs > 12_000;
            }

            var hasSwiftNow = swiftscaledMs > 0;
            var normalStepMs = hasSwiftNow ? hastedBaseGcdMs : unhastedBaseGcdMs;
            var coilStepMs = hasSwiftNow ? (int)(CoilRecastMs * SwiftscaledHaste) : CoilRecastMs;
            var uncoiledStepMs = hasSwiftNow ? (int)(UncoiledRecastMs * SwiftscaledHaste) : UncoiledRecastMs;
            var reawakenStepMs = hasSwiftNow ? (int)(ReawakenRecastMs * SwiftscaledHaste) : ReawakenRecastMs;
            var genStepMs = hasSwiftNow ? (int)(GenerationRecastMs * SwiftscaledHaste) : GenerationRecastMs;
            var ouroborosStepMs = hasSwiftNow ? (int)(OuroborosRecastMs * SwiftscaledHaste) : OuroborosRecastMs;

            if (simTribute > 0)
            {
                steps[count++] = new MeleePositionalStep(accumEta, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.None);
                var isOuroboros = level >= OuroborosLevel && simTribute == 1;
                prevStepDelta = isOuroboros ? ouroborosStepMs : genStepMs;
                accumEta += prevStepDelta;
                simTribute--;
                nextWeaveCongested = !isOuroboros && level >= LegacyLevel;
                continue;
            }

            if (i == 0 && constrainedPrimaryId != 0u)
            {
                if (constrainedPrimaryId == Reawaken.CanonicalId)
                {
                    steps[count++] = new MeleePositionalStep(accumEta, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.None);
                    prevStepDelta = reawakenStepMs;
                    accumEta += prevStepDelta;
                    simTribute = maxTribute;
                    nextWeaveCongested = false;
                    continue;
                }

                if (constrainedPrimaryId == Vicewinder.CanonicalId)
                {
                    steps[count++] = new MeleePositionalStep(accumEta, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.None);
                    prevStepDelta = coilStepMs;
                    accumEta += prevStepDelta;
                    simDread = ViperDreadCombo.Dreadwinder;
                    // 强碎灵蛇后紧接双盘蛇双插拥挤窗，置位拥挤标志允许在强碎灵蛇空插槽提前穿插真北覆盖双盘蛇。
                    planFlags |= MeleePositionalPlanFlags.BurstWeaveCongested;
                    nextWeaveCongested = true;
                    continue;
                }

                if (constrainedPrimaryId == UncoiledFury.CanonicalId)
                {
                    steps[count++] = new MeleePositionalStep(accumEta, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.None);
                    prevStepDelta = uncoiledStepMs;
                    accumEta += prevStepDelta;
                    nextWeaveCongested = level >= UncoiledTwinLevel;
                    if (nextWeaveCongested)
                        planFlags |= MeleePositionalPlanFlags.BurstWeaveCongested;
                    continue;
                }
            }

            if (simDread == ViperDreadCombo.Dreadwinder)
            {
                // 规范化发布：仅由双 buff 剩余时长决定默认盘蛇方向，避免反馈重排回写导致 60Hz 振荡。
                var defaultSide = swiftscaledMs <= huntersInstinctMs ? JobActionPositional.Rear : JobActionPositional.Flank;
                var altSide = bothBuffsHealthy ? JobActionPositional.OppositePositionalSide(defaultSide) : JobActionPositional.None;
                if (bothBuffsHealthy)
                    planFlags |= MeleePositionalPlanFlags.HasReorderableCombo;
                var coilFlags = MeleePositionalStepFlags.Committed | MeleePositionalStepFlags.AllowsTrueNorth;
                if (burstCongested || nextWeaveCongested)
                {
                    coilFlags |= MeleePositionalStepFlags.WeaveCongested;
                    planFlags |= MeleePositionalPlanFlags.BurstWeaveCongested;
                }
                steps[count++] = new MeleePositionalStep(accumEta, defaultSide, 50, altSide, 0, coilFlags);
                prevStepDelta = coilStepMs;
                accumEta += prevStepDelta;
                if (defaultSide == JobActionPositional.Rear)
                    swiftscaledMs = BuffDurationMs;
                else
                    huntersInstinctMs = BuffDurationMs;
                simDread = defaultSide == JobActionPositional.Rear ? ViperDreadCombo.SwiftskinsCoil : ViperDreadCombo.HuntersCoil;
                nextWeaveCongested = level >= TwinfangLevel;
                continue;
            }

            if (simDread == ViperDreadCombo.HuntersCoil)
            {
                var coil2Flags = MeleePositionalStepFlags.Committed | MeleePositionalStepFlags.AllowsTrueNorth;
                if (level >= TwinfangLevel || burstCongested || nextWeaveCongested)
                {
                    coil2Flags |= MeleePositionalStepFlags.WeaveCongested;
                    planFlags |= MeleePositionalPlanFlags.BurstWeaveCongested;
                }
                steps[count++] = new MeleePositionalStep(accumEta, JobActionPositional.Rear, 50, 0, 0, coil2Flags);
                prevStepDelta = coilStepMs;
                accumEta += prevStepDelta;
                swiftscaledMs = BuffDurationMs;
                simDread = ViperDreadCombo.None;
                nextWeaveCongested = level >= TwinfangLevel;
                continue;
            }

            if (simDread == ViperDreadCombo.SwiftskinsCoil)
            {
                var coil2Flags = MeleePositionalStepFlags.Committed | MeleePositionalStepFlags.AllowsTrueNorth;
                if (level >= TwinfangLevel || burstCongested || nextWeaveCongested)
                {
                    coil2Flags |= MeleePositionalStepFlags.WeaveCongested;
                    planFlags |= MeleePositionalPlanFlags.BurstWeaveCongested;
                }
                steps[count++] = new MeleePositionalStep(accumEta, JobActionPositional.Flank, 50, 0, 0, coil2Flags);
                prevStepDelta = coilStepMs;
                accumEta += prevStepDelta;
                huntersInstinctMs = BuffDurationMs;
                simDread = ViperDreadCombo.None;
                nextWeaveCongested = level >= TwinfangLevel;
                continue;
            }

            if (simCombo == HuntersSting.CanonicalId)
            {
                var altSide = branchReorderable ? JobActionPositional.Rear : JobActionPositional.None;
                var stepFlags = branchReorderable
                    ? MeleePositionalStepFlags.AllowsTrueNorth
                    : (MeleePositionalStepFlags.Committed | MeleePositionalStepFlags.AllowsTrueNorth);
                if (burstCongested || nextWeaveCongested)
                {
                    stepFlags |= MeleePositionalStepFlags.WeaveCongested;
                    planFlags |= MeleePositionalPlanFlags.BurstWeaveCongested;
                }
                steps[count++] = new MeleePositionalStep(accumEta, JobActionPositional.Flank, 60, altSide, 0, stepFlags);
                prevStepDelta = normalStepMs;
                accumEta += prevStepDelta;
                simCombo = 0;
                branchReorderable = false;
                simHasHindVenom = true;
                simHasFlankVenom = false;
                nextWeaveCongested = false;
                continue;
            }

            if (simCombo == SwiftskinsSting.CanonicalId)
            {
                var altSide = branchReorderable ? JobActionPositional.Flank : JobActionPositional.None;
                var stepFlags = branchReorderable
                    ? MeleePositionalStepFlags.AllowsTrueNorth
                    : (MeleePositionalStepFlags.Committed | MeleePositionalStepFlags.AllowsTrueNorth);
                if (burstCongested || nextWeaveCongested)
                {
                    stepFlags |= MeleePositionalStepFlags.WeaveCongested;
                    planFlags |= MeleePositionalPlanFlags.BurstWeaveCongested;
                }
                steps[count++] = new MeleePositionalStep(accumEta, JobActionPositional.Rear, 60, altSide, 0, stepFlags);
                prevStepDelta = normalStepMs;
                accumEta += prevStepDelta;
                simCombo = 0;
                branchReorderable = false;
                simHasFlankVenom = true;
                simHasHindVenom = false;
                nextWeaveCongested = false;
                continue;
            }

            if (simCombo == SteelFangs.CanonicalId || simCombo == ReavingFangs.CanonicalId)
            {
                steps[count++] = new MeleePositionalStep(accumEta, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.None);
                prevStepDelta = normalStepMs;
                accumEta += prevStepDelta;
                var preferSwiftskin = level >= SwiftskinsStingLevel
                    && (swiftscaledMs == 0
                        || (huntersInstinctMs > 15_000 && swiftscaledMs < 15_000)
                        || (bothBuffsHealthy && simHasHindVenom)
                        || (swiftscaledMs < huntersInstinctMs && !simHasFlankVenom));
                branchReorderable = bothBuffsHealthy && !simHasHindVenom && !simHasFlankVenom && level >= SwiftskinsStingLevel;
                if (branchReorderable)
                    planFlags |= MeleePositionalPlanFlags.HasReorderableCombo;
                if (preferSwiftskin)
                {
                    simCombo = SwiftskinsSting.CanonicalId;
                    swiftscaledMs = BuffDurationMs;
                }
                else
                {
                    simCombo = HuntersSting.CanonicalId;
                    huntersInstinctMs = BuffDurationMs;
                }
                nextWeaveCongested = false;
                continue;
            }

            steps[count++] = new MeleePositionalStep(accumEta, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.None);
            prevStepDelta = normalStepMs;
            accumEta += prevStepDelta;
            simCombo = SteelFangs.CanonicalId;
            nextWeaveCongested = false;
        }

        return MeleePositionalPlan.Create(target.ObjectId, publishedAtMs, planFlags, steps[..count]);
    }

    private readonly ref struct AdviceEvalState(ViperPolicy policy, ICallbackContext? context)
    {
        public readonly ViperPolicy Policy = policy;
        public readonly ICallbackContext? Context = context;
    }

    private static readonly CandidateTargetEvaluator<AdviceEvalState> GcdAdviceEvaluator =
        static (ICombatFrame frame, in EntitySnapshot candidate, in AdviceEvalState state, out string? ruleId) =>
            state.Policy.EvaluateGcdCore(frame, state.Context, GcdEvalMode.Execute, out ruleId, candidate);

    private static readonly CandidateTargetEvaluator<AdviceEvalState> OgcdAdviceEvaluator =
        static (ICombatFrame frame, in EntitySnapshot candidate, in AdviceEvalState state, out string? ruleId) =>
            state.Policy.PickOgcd(frame, state.Context, candidate, out ruleId);

    private static readonly Func<ICombatFrame, EntitySnapshot, ActionCatalogKey, bool> AdviceCanAim =
        static (frame, candidate, key) => ViperTargeting.CanAim(frame, in candidate, key);

    /// <summary>求值蝰蛇剑士 GCD 动作并返回命中规则标识。</summary>
    public ResolverResult Gcd(ICombatFrame frame, IResolverContext? context, out string? matchedRuleId)
    {
        _timeline.Refresh(timelineSource);
        var state = new AdviceEvalState(this, context);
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

        return EvaluateGcdCore(frame, context, GcdEvalMode.Execute, out matchedRuleId);
    }

    /// <summary>求值蝰蛇剑士 oGCD 动作并返回命中规则标识。</summary>
    public ResolverResult Ogcd(ICombatFrame frame, IResolverContext? context, out string? matchedRuleId)
    {
        _timeline.Refresh(timelineSource);
        var state = new AdviceEvalState(this, context);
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
        if (!TryState(frame, out var level, out var gauge) || frame.Encounter.InCombat != true)
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        var ctx = CreateContext(frame, context, level, hasGauge: true, gauge, GcdEvalMode.Execute, isOgcd: true, aimedAt);
        return ViperOgcdRules.Evaluate(in ctx, out matchedRuleId);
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

        var hasGauge = frame.JobGauge?.Viper is not null;
        var gauge = frame.JobGauge?.Viper ?? default;
        if (mode != GcdEvalMode.Execute && !hasGauge)
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        var ctx = CreateContext(frame, context, level, hasGauge, gauge, mode, isOgcd: false, aimedAt);
        return ViperGcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    private ViperContext CreateContext(
        ICombatFrame frame,
        ICallbackContext? context,
        byte level,
        bool hasGauge,
        ViperGauge gauge,
        GcdEvalMode mode,
        bool isOgcd,
        EntitySnapshot? aimedAt = null)
    {
        bool hasTarget;
        EntitySnapshot target;
        ulong? native;
        if (aimedAt is { } explicitTarget)
        {
            hasTarget = true;
            target = explicitTarget;
            native = null;
        }
        else
        {
            hasTarget = TargetQuery.TryAttackTarget(frame, out target, out native, RangedReach);
        }
        return new ViperContext(
            frame,
            context,
            this,
            _timeline,
            level,
            hasGauge,
            gauge,
            hasTarget,
            target,
            native,
            mode,
            isOgcd);
    }

    internal static bool HasPendingOgcdFollowup(
        ICombatFrame frame,
        byte level,
        in ViperGauge gauge,
        in EntitySnapshot target,
        bool withinFollowup,
        bool withinRanged,
        int aoeHits,
        ulong? native)
    {
        if (level >= UncoiledTwinLevel
            && (ReadyOnTarget(frame, UncoiledTwinfang, in target, withinRanged, native)
                || ReadyOnTarget(frame, UncoiledTwinblood, in target, withinRanged, native)))
            return true;

        if (ReadyOnTarget(frame, TwinfangBite, in target, withinFollowup, native)
            || ReadyOnTarget(frame, TwinbloodBite, in target, withinFollowup, native))
            return true;
        if (level >= DeathRattleLevel && gauge.SerpentCombo == ViperSerpentCombo.DeathRattle
            && ReadyOnTarget(frame, DeathRattle, in target, withinFollowup, native))
            return true;

        // 与 Ogcd 的可命中条件一致，避免离开近战后一直等待打不到的群体追击。
        if (aoeHits > 0)
        {
            if (Ready(frame, TwinfangThresh) || Ready(frame, TwinbloodThresh))
                return true;
            if (level >= LastLashLevel && gauge.SerpentCombo == ViperSerpentCombo.LastLash && Ready(frame, LastLash))
                return true;
        }

        return false;
    }

    internal DungeonPackMetrics MeasureTrash(ICombatFrame frame, in EntitySnapshot target) =>
        FrameMemo.GetDungeonPack(ref _trashMemo, frame, in target);

    internal BurstWindowSnapshot ReadBurstWindow(
        ICombatFrame frame,
        EntitySnapshot? targetOpt,
        long timelineNowMs,
        bool inOwnBurst,
        long gcdLeadMs,
        long? ownMajorCdRemainingMs)
    {
        var trackerSnap = _tracker.Snapshot;
        var fightRemainingMs = _timeline.FightRemainingMs(timelineNowMs + Math.Max(0L, gcdLeadMs));
        var sinceLastOwn = trackerSnap.BurstCadence.SinceLastOwnBurstMs(frame);
        var shiftedOrEnding = trackerSnap.LastOwnBurstIntervalMs > 124_000
            || sinceLastOwn is > 124_000
            || fightRemainingMs <= 25_000;
        ref readonly var options = ref (shiftedOrEnding ? ref ShiftedBurstOptions : ref BurstOptions);
        return BurstWindowSnapshot.Read(
            frame,
            targetOpt,
            _timeline,
            timelineNowMs,
            trackerSnap.BurstCadence,
            inOwnBurst,
            ownMajorCdRemainingMs,
            in options,
            leadMs: gcdLeadMs,
            cachedRaidRemainingMs: ReadRaidBuffRemaining(frame, targetOpt?.ObjectId));
    }

    internal long ReadRaidBuffRemaining(ICombatFrame frame, ulong? targetObjectId) =>
        FrameMemo.GetRaidBuffRemainingMs(ref _raidMemo, frame, targetObjectId);

    internal bool IsTimelineBurstHeld(long nowMs, long fightRemainingMs)
    {
        if (!_timeline.HasBurstWindows || _timeline.IsBurstAllowed(nowMs))
            return false;

        var nextIn = _timeline.NextAllowedBurstInMs(nowMs);
        return nextIn <= TimelineBurstHoldMaxWaitMs
            && (fightRemainingMs == long.MaxValue || fightRemainingMs > nextIn + 10_000);
    }

    internal int CountAoeHits(ICombatFrame frame) =>
        frame.AoeDisabled ? 0 : CountNearbyHostiles(frame);

    // 与 CountAoeHits 共用同一份帧缓存；该计数始终按真实附近敌人计算，不受 AoeDisabled 影响。
    internal int CountNearbyHostiles(ICombatFrame frame)
    {
        if (frame.Player.PositionYalms is not { } position)
            return 0;

        var key1 = ((ulong)BitConverter.SingleToUInt32Bits(position.X) << 32) | BitConverter.SingleToUInt32Bits(position.Z);
        var key2 = BitConverter.SingleToUInt32Bits(position.Y);
        if (_aoeHitsMemo.TryGet(frame.Header, frame.Entities, key1, key2, out var cached))
            return cached;

        var hits = TargetQuery.CountHostileInCircle(frame.Entities.Span, position, CircleRadius);
        return _aoeHitsMemo.Store(frame.Header, frame.Entities, hits, key1, key2);
    }

    internal static bool HasPendingPoised(ICombatFrame frame, byte level) =>
        level >= UncoiledTwinLevel
        && (HasStatus(frame, PoisedForTwinfangStatus) || HasStatus(frame, PoisedForTwinbloodStatus));

    internal static bool NearChargeCap(ActionStateSnapshot? action, long horizon) =>
        action is { CurrentCharges: { } charges, MaximumCharges: > 1 and { } max }
        && (charges >= max || charges == max - 1 && action.Value.NextChargeRemainingMs is > 0 and { } next && next <= horizon);

    internal static ResolverResult WeaponSkill(in ActionCatalogEntry action, ActionTarget hostile) =>
        IntentBuild.Gcd(action.Key, action.TargetCompatibility == ActionTargetCompatibility.Self ? ActionTarget.Self : hostile);

    internal static ResolverResult SelfOgcd(in ActionCatalogEntry action) =>
        IntentBuild.Ogcd(action.Key, target: ActionTarget.Self);

    internal static bool TryLevel(ICombatFrame frame, out byte level) =>
        RoutineGuard.TryActiveLevel(frame, JobId.Viper, MinLevel, MaxLevel, out level);

    internal static bool TryState(ICombatFrame frame, out byte level, out ViperGauge gauge)
    {
        gauge = frame.JobGauge?.Viper ?? default;
        return TryLevel(frame, out level) && frame.JobGauge?.Viper is not null;
    }

    internal static bool Ready(ICombatFrame frame, in ActionCatalogEntry action, ulong? native = null, bool forecast = false)
    {
        var state = FrameQuery.Action(frame, action.Key);
        if (ActionReadyQuery.TryReadyResolved(frame, state, action, frame.AoeDisabled, out var id, ignoreGcdRetryDeferral: forecast)
            && Accepts(action, id)
            && ActionReadyQuery.AcceptsNativeTarget(state, native))
            return true;

        return forecast
            && ActionReadyQuery.TryReadyByResolved(state, action,
                Math.Max(0, frame.ExecutionWindow.GcdRemainingMs ?? 0), frame.AoeDisabled, out var future, native)
            && Accepts(action, future);
    }

    internal static bool ReadyOnTarget(
        ICombatFrame frame,
        in ActionCatalogEntry action,
        in EntitySnapshot target,
        bool withinGeometryRange,
        ulong? native = null,
        bool forecast = false) =>
        Ready(frame, action, native, forecast) && CanReach(frame, action, in target, withinGeometryRange);

    internal static bool CanReach(
        ICombatFrame frame,
        in ActionCatalogEntry action,
        in EntitySnapshot target,
        bool withinGeometryRange) =>
        action.TargetCompatibility == ActionTargetCompatibility.Self
        || (target.ObjectId != 0
            && (target.IsHostile == true || FrameQuery.Action(frame, action.Key)?.NativeAcceptedTargetObjectId == target.ObjectId)
            && TargetQuery.CanReach(frame, action.Key, target.ObjectId, withinGeometryRange));

    internal static bool HasStatus(ICombatFrame frame, uint statusId) =>
        FrameQuery.HasPlayerStatus(in frame, statusId);

    internal static long Remaining(ICombatFrame frame, uint statusId) =>
        FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, statusId) ?? 0;
}
