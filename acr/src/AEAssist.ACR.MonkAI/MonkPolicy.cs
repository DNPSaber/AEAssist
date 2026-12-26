using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Monk;
using static AEAssist4.Jobs.Monk.MonkActions;
using static AEAssist4.Jobs.Monk.MonkJobFacts;

namespace AEAssist.ACR.MonkAI;

/// <summary>按身形、功力、斗气、震脚必杀技、团辅与时间轴前瞻调度武僧优先级求值与单帧缓存。</summary>
internal sealed class MonkPolicy(ICombatTimeline? timelineSource = null)
{
    internal const long ProcMarginMs = 250;
    internal const long TimelineBurstHoldLimitMs = 25_000;
    internal const long FightEndDumpGcds = 4;
    internal const long DowntimeDumpGcds = 2;
    internal const long PerfectBalanceProtectGraceMs = 1_000;
    internal const long TrueNorthDebounceMs = 1_500;
    internal const long ChakraDebounceMs = 1_500;
    internal const long RangedChakraStallDebounceMs = 3_000;
    internal const byte ChakraHardOvercapThreshold = 9;
    internal const float EarthsReplyRadius = 15f;

    internal static long RiddleOfWindAlignHorizon(long gcdMs) => 3L * gcdMs;

    internal static long ChakraBurstYieldHorizon(long gcdMs) => gcdMs / 2L;

    internal static readonly BurstWindowOptions BurstOptions = new(
        OpenerDelayMs: 5_000,
        ExcludePlayerSource: true,
        CarryHorizonMs: 15_000,
        AllowNullBossInHighEndDuty: true,
        TimelineSettleDelayMs: 4_000,
        MinSettledWindowMs: 15_000);

    private readonly record struct GcdEvalState(
        MonkPolicy Policy,
        ICallbackContext? Context);

    private static readonly GcdForecastEvaluator<GcdEvalState> EvaluateGcdForecast =
        static (ICombatFrame frame, GcdEvalMode mode, ulong _, in GcdEvalState state, out string? matchedRuleId) =>
            state.Policy.EvaluateGcdCore(frame, state.Context, mode, out matchedRuleId);

    private readonly AcrTimelineView _timeline = new();
    private readonly MonkTracker _tracker = new();
    private FrameSliceMemo<EntitySnapshot, DungeonPackMetrics> _trashMemo;
    private FrameSliceMemo<StatusSnapshot, long> _raidMemo;
    private FrameSliceMemo<EntitySnapshot, int> _nearbyHitsMemo;
    private FrameSliceMemo<EntitySnapshot, int> _chakraLineHitsMemo;
    private GcdForecastMemo _gcdForecastMemo;

    /// <summary>重置跨帧追踪状态、时间轴视图与全部单帧缓存。</summary>
    public void Reset()
    {
        _timeline.Reset();
        _tracker.Reset();
        _trashMemo.Reset();
        _raidMemo.Reset();
        _nearbyHitsMemo.Reset();
        _chakraLineHitsMemo.Reset();
        _gcdForecastMemo.Reset();
    }

    /// <summary>在每帧更新时检测会话切换、刷新时间轴并推进跨帧状态追踪。</summary>
    public void Observe(ICombatFrame frame)
    {
        if (_tracker.NeedsSessionReset(frame))
            Reset();

        _timeline.Refresh(timelineSource);
        var target = AttackTarget(frame);
        _tracker.ObserveMeleeEngagement(frame, target);
        _tracker.Observe(frame, IsRangedChakraStalled(frame, target), _timeline, target);
    }

    private bool IsRangedChakraStalled(ICombatFrame frame, EntitySnapshot? target)
    {
        if (frame.Encounter.InCombat != true
            || frame.Player.IsDead == true
            || frame.AoeDisabled
            || frame.JobGauge?.Monk is not { Chakra: >= ChakraCost }
            || !RoutineGuard.TryActiveLevel(frame, JobId.Monk, MinLevel, MaxLevel, out var level)
            || level < HowlingFistLevel)
        {
            return false;
        }

        if (target is not { } enemy)
            return false;

        var distance = FrameQuery.HitboxDistanceYalms(frame.Player, enemy);
        var withinMelee = distance is <= MeleeRange;
        var meleeReachable = CanReach(frame, Bootshine, target, withinMelee);
        var nativeMeleeBlocked = withinMelee && frame.IsActionTargetReachable(Bootshine.Key, enemy.ObjectId) == false;
        var approachingMeleeSoon = _tracker.Snapshot.MeleeEngagement.IsApproachingMeleeSoon(in enemy, distance, MeleeRange);
        var hasUptime = meleeReachable
            || (!frame.AoeDisabled && ReadNearbyTargetsCached(frame) >= 2 && !nativeMeleeBlocked && !approachingMeleeSoon);
        return !hasUptime
            && !approachingMeleeSoon
            && CanReach(frame, HowlingFist, target, distance is <= EnlightenmentLineLength);
    }

    /// <summary>响应宿主执行事件并更新必杀技命轮补偿追踪。</summary>
    public void OnExecutionEvent(ExecutionEvent executionEvent, ICombatFrame frame) =>
        _tracker.OnExecutionEvent(executionEvent, frame);

    /// <summary>评估脱战拉怪前的斗气/演武/倒计时开怪决策。</summary>
    public ResolverResult Pull(ICombatFrame frame, ICallbackContext? context)
    {
        if (!TryState(frame, out var level, out var gauge))
            return ResolverResult.NoDecision;

        return MonkGcdRules.PickPull(frame, context, level, in gauge);
    }

    /// <summary>评估当前帧 GCD 动作。</summary>
    public ResolverResult Gcd(ICombatFrame frame, IResolverContext context) =>
        Gcd(frame, context, out _);

    private readonly ref struct AdviceEvalState(MonkPolicy policy, ICallbackContext? context)
    {
        public readonly MonkPolicy Policy = policy;
        public readonly ICallbackContext? Context = context;
    }

    private static readonly CandidateTargetEvaluator<AdviceEvalState> GcdAdviceEvaluator =
        static (ICombatFrame frame, in EntitySnapshot candidate, in AdviceEvalState state, out string? ruleId) =>
            state.Policy.EvaluateGcdCore(frame, state.Context, GcdEvalMode.Execute, out ruleId, candidate);

    private static readonly CandidateTargetEvaluator<AdviceEvalState> OgcdAdviceEvaluator =
        static (ICombatFrame frame, in EntitySnapshot candidate, in AdviceEvalState state, out string? ruleId) =>
            state.Policy.PickOgcd(frame, state.Context, candidate, out ruleId);

    private static readonly Func<ICombatFrame, EntitySnapshot, ActionCatalogKey, bool> AdviceCanAim =
        static (frame, candidate, key) => MonkTargeting.CanAim(frame, in candidate, key);

    /// <summary>评估当前帧 GCD 动作并输出命中的稳定规则标识。</summary>
    public ResolverResult Gcd(ICombatFrame frame, IResolverContext context, out string? matchedRuleId)
    {
        var state = new AdviceEvalState(this, context);
        var result = AoeTargetingHelper.TryResolveAdvice(
                frame,
                20f,
                in state,
                GcdAdviceEvaluator,
                out var suggested,
                out matchedRuleId,
                AdviceCanAim)
            ? suggested
            : EvaluateGcdCore(frame, context, GcdEvalMode.Execute, out matchedRuleId);
        _tracker.TrackGcdSubmission(frame, in result);
        return result;
    }

    /// <summary>评估当前帧 oGCD 动作。</summary>
    public ResolverResult Ogcd(ICombatFrame frame, IResolverContext context) =>
        Ogcd(frame, context, out _);

    /// <summary>评估当前帧 oGCD 动作并输出命中的稳定规则标识。</summary>
    public ResolverResult Ogcd(ICombatFrame frame, IResolverContext context, out string? matchedRuleId)
    {
        var state = new AdviceEvalState(this, context);
        if (AoeTargetingHelper.TryResolveAdvice(
                frame,
                20f,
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

        var ctx = new MonkOgcdContext(
            this,
            frame,
            context,
            _timeline,
            level,
            gauge,
            _tracker.Snapshot,
            aimedAt);
        return MonkOgcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    /// <summary>在不可正常织入但允许空闲能力技时评估远程空闲 oGCD 动作。</summary>
    public ResolverResult IdleOgcd(ICombatFrame frame, IResolverContext context) =>
        IdleOgcd(frame, context, out _);

    /// <summary>在不可正常织入但允许空闲能力技时评估远程空闲 oGCD 动作并输出命中的稳定规则标识。</summary>
    public ResolverResult IdleOgcd(ICombatFrame frame, IResolverContext context, out string? matchedRuleId)
    {
        var rawResult = Ogcd(frame, context, out var rawRuleId);
        return AcrResolverRouter.FilterIdleOgcd(in rawResult, rawRuleId, out matchedRuleId);
    }

    /// <summary>推导下一发 GCD 期望身位（供宿主身位引导事实与自动真北读取，远离躲机制时不置空）。</summary>
    internal byte EvaluateDesiredPositional(ICombatFrame frame, ICallbackContext? context)
    {
        var plan = EvaluatePositionalPlan(frame, context);
        return plan.TrueNorthBuffActive ? JobActionPositional.None : plan.Primary.RequiredSide;
    }

    /// <summary>
    /// 构建忽略近战 3 码射程约束的 8 步前瞻武僧身位计划（零堆分配）：
    /// 覆盖猛豹身形（破碎拳背 / 崩拳·猛豹掌侧）、太阳震脚身形顺序与震脚后必杀技→下轮猛豹续接，以及 1 层猛豹功力时的可重排备选身位。
    /// </summary>
    internal MeleePositionalPlan EvaluatePositionalPlan(ICombatFrame frame, ICallbackContext? context)
    {
        if (!MeleePositionalQuery.CanEvaluateForPlan(frame, out var target, out var trueNorthActive)
            || !TryState(frame, out var level, out var gauge)
            || level < SnapPunchLevel)
        {
            return MeleePositionalPlan.None;
        }

        _timeline.Refresh(timelineSource);
        var publishedAtMs = unchecked((int)frame.Header.SampledAtMs);
        var hits = ReadNearbyTargetsCached(frame);
        var withinMelee = FrameQuery.HitboxDistanceYalms(frame.Player, target) is <= MeleeRange;

        var planFlags = MeleePositionalPlanFlags.None;
        if (trueNorthActive)
            planFlags |= MeleePositionalPlanFlags.TrueNorthBuffActive;
        if (!withinMelee)
            planFlags |= MeleePositionalPlanFlags.RangeUnconstrainedForecast;

        var useAoeFinishers = !frame.AoeDisabled && hits >= (level >= BeastChakraMasteryLevel ? 4 : 3);
        if (useAoeFinishers)
            return MeleePositionalPlan.Create(target.ObjectId, publishedAtMs, planFlags, ReadOnlySpan<MeleePositionalStep>.Empty);

        var burstCongested = HasStatus(frame, RiddleOfFireStatus) || HasStatus(frame, BrotherhoodStatus);
        if (burstCongested)
            planFlags |= MeleePositionalPlanFlags.BurstWeaveCongested;

        var gcdMs = MeleePositionalQuery.EffectiveGcdDurationMs(frame, 1_940);
        var etaMs = MeleePositionalQuery.NextGcdEtaMs(frame);
        var pbStacks = StatusQuery.OwnedStacks(frame, frame.Player.ObjectId, PerfectBalanceStatus);
        var hasFormless = HasStatus(frame, FormlessFistStatus);
        var blitzReady = level >= MasterfulBlitzLevel && CountBeastChakras(in gauge) >= BeastChakraCount;
        var coeurlFury = gauge.CoeurlFury;

        // 0=OpoOpo, 1=Raptor, 2=Coeurl
        var form = hasFormless ? 0
            : HasStatus(frame, CoeurlFormStatus) ? 2
            : HasStatus(frame, RaptorFormStatus) ? 1
            : 0;

        var constrainedPrimaryId = 0u;
        if (withinMelee)
        {
            var predicted = ForecastGcd(frame, context, GcdEvalMode.ForecastConstrained, out _);
            if (predicted.Outcome == ResolverOutcome.Execute
                && predicted.Intent.Kind == ActionKind.Gcd
                && FrameQuery.Action(frame, predicted.Intent.ActionKey)?.ResolvedId is { } rid)
            {
                constrainedPrimaryId = rid;
            }
        }

        Span<MeleePositionalStep> steps = stackalloc MeleePositionalStep[MeleePositionalPlan.MaxSteps];
        var count = 0;

        if (pbStacks > 0)
        {
            var tracker = _tracker.Snapshot;
            var solarOpen = tracker.IsSolarNadiOpen(in gauge);
            var lunarOpen = tracker.IsLunarNadiOpen(in gauge);
            var timelineNowMs = tracker.TimelineNowMs(frame);
            var fightRemainingMs = _timeline.FightRemainingMs(timelineNowMs);
            var preferDoubleLunarOpener = lunarOpen
                && !solarOpen
                && frame.Encounter.IsDungeon != true
                && (RaidBuffQuery.HasPartyBuffer(frame) || _timeline.HasBurstWindows)
                && fightRemainingMs > 125_000;
            if (preferDoubleLunarOpener)
            {
                var burst = ReadBurstWindow(frame, target, timelineNowMs, in tracker, level, ReadRaidBuffRemainingCached(frame, target.ObjectId));
                var ownSince = tracker.BurstCadence.SinceLastOwnBurstMs(frame);
                preferDoubleLunarOpener = burst.OwnBurstCount <= 1
                    && (ownSince is null || ownSince <= 15L * gcdMs)
                    && (_timeline.LastAllowedBurstStartMs(timelineNowMs) is not { } tlBurstStart
                        || timelineNowMs - tlBurstStart <= 15L * gcdMs);
            }

            var wantDistinct = level >= MasterfulBlitzLevel
                && MonkOpenerBlitzPlan.WantDistinct(
                    MonkSettings.ReadOpenerBlitzPattern(context),
                    lunarOpen,
                    solarOpen,
                    tracker.OpenerBlitzCount,
                    preferDoubleLunarOpener);
            var twoDistinctNeedsThird = !wantDistinct
                && !solarOpen
                && gauge.BeastChakra1 != MonkBeastChakra.None
                && gauge.BeastChakra2 != MonkBeastChakra.None
                && gauge.BeastChakra1 != gauge.BeastChakra2;
            if (twoDistinctNeedsThird)
                wantDistinct = true;
            var sameChakraIsCoeurl = !wantDistinct
                && gauge.BeastChakra1 == MonkBeastChakra.Coeurl
                && (gauge.BeastChakra2 == MonkBeastChakra.None || gauge.BeastChakra2 == MonkBeastChakra.Coeurl);

            var hasCoeurl = HasBeastChakra(in gauge, MonkBeastChakra.Coeurl);
            var hasOpo = HasBeastChakra(in gauge, MonkBeastChakra.OpoOpo);
            var hasRaptor = HasBeastChakra(in gauge, MonkBeastChakra.Raptor);
            var opoFury = (int)gauge.OpoOpoFury;
            var raptorFury = (int)gauge.RaptorFury;
            var rofActive = HasStatus(frame, RiddleOfFireStatus);

            for (var i = 0; i < MeleePositionalPlan.MaxSteps; i++)
            {
                var stepEta = etaMs + i * gcdMs;
                if (blitzReady)
                {
                    steps[count++] = new MeleePositionalStep(stepEta, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.None);
                    blitzReady = false;
                    form = 0;
                    continue;
                }

                if (pbStacks > 0)
                {
                    var chosenChakra = MonkBeastChakra.OpoOpo;
                    if (i == 0 && constrainedPrimaryId != 0u)
                    {
                        var primarySide = JobActionPositional.Of(constrainedPrimaryId);
                        if (primarySide is JobActionPositional.Rear or JobActionPositional.Flank)
                            chosenChakra = MonkBeastChakra.Coeurl;
                        else if (constrainedPrimaryId is TrueStrikeId or RisingRaptorId or TwinSnakesId)
                            chosenChakra = MonkBeastChakra.Raptor;
                        else
                            chosenChakra = MonkBeastChakra.OpoOpo;
                    }
                    else if (sameChakraIsCoeurl)
                    {
                        chosenChakra = MonkBeastChakra.Coeurl;
                    }
                    else if (wantDistinct)
                    {
                        if (!rofActive)
                        {
                            if (!hasOpo && opoFury == 0) chosenChakra = MonkBeastChakra.OpoOpo;
                            else if (!hasRaptor && raptorFury == 0) chosenChakra = MonkBeastChakra.Raptor;
                            else if (!hasCoeurl && coeurlFury == 0) chosenChakra = MonkBeastChakra.Coeurl;
                            else if (!hasCoeurl) chosenChakra = MonkBeastChakra.Coeurl;
                            else if (!hasRaptor) chosenChakra = MonkBeastChakra.Raptor;
                            else chosenChakra = MonkBeastChakra.OpoOpo;
                        }
                        else
                        {
                            if (!hasOpo && opoFury > 0) chosenChakra = MonkBeastChakra.OpoOpo;
                            else if (!hasRaptor && raptorFury > 0) chosenChakra = MonkBeastChakra.Raptor;
                            else if (!hasCoeurl && coeurlFury > 0) chosenChakra = MonkBeastChakra.Coeurl;
                            else if (!hasRaptor) chosenChakra = MonkBeastChakra.Raptor;
                            else if (!hasCoeurl) chosenChakra = MonkBeastChakra.Coeurl;
                            else chosenChakra = MonkBeastChakra.OpoOpo;
                        }
                    }

                    if (chosenChakra == MonkBeastChakra.Coeurl)
                    {
                        var side = level >= DemolishLevel && coeurlFury == 0 ? JobActionPositional.Rear : JobActionPositional.Flank;
                        var canReorder = level >= DemolishLevel && coeurlFury == 1;
                        var altSide = canReorder ? JobActionPositional.Rear : JobActionPositional.None;
                        ushort altPen = canReorder ? (ushort)40 : (ushort)0;
                        if (canReorder)
                            planFlags |= MeleePositionalPlanFlags.HasReorderableCombo;
                        var sFlags = MeleePositionalStepFlags.BurstCritical | MeleePositionalStepFlags.AllowsTrueNorth;
                        if (burstCongested)
                            sFlags |= MeleePositionalStepFlags.WeaveCongested;
                        steps[count++] = new MeleePositionalStep(stepEta, side, 60, altSide, altPen, sFlags);
                        hasCoeurl = true;
                        coeurlFury = side == JobActionPositional.Rear ? 2 : Math.Max(0, coeurlFury - 1);
                    }
                    else
                    {
                        steps[count++] = new MeleePositionalStep(stepEta, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.None);
                        if (chosenChakra == MonkBeastChakra.Raptor)
                        {
                            hasRaptor = true;
                            raptorFury = raptorFury == 0 ? 1 : 0;
                        }
                        else
                        {
                            hasOpo = true;
                            opoFury = opoFury == 0 ? 1 : 0;
                        }
                    }

                    pbStacks--;
                    if (pbStacks == 0)
                        blitzReady = level >= MasterfulBlitzLevel;
                    continue;
                }

                // 震脚与必杀技结束后继续沿常规魔猿→盗龙→猛豹推进剩余 8 步视界。
                if (form == 2)
                {
                    var defaultSide = level >= DemolishLevel && coeurlFury == 0 ? JobActionPositional.Rear : JobActionPositional.Flank;
                    var canReorder = level >= DemolishLevel && coeurlFury == 1;
                    var altSide = canReorder ? JobActionPositional.Rear : JobActionPositional.None;
                    ushort altPen = canReorder ? (ushort)40 : (ushort)0;
                    if (canReorder)
                        planFlags |= MeleePositionalPlanFlags.HasReorderableCombo;
                    var sFlags = MeleePositionalStepFlags.Committed | MeleePositionalStepFlags.AllowsTrueNorth;
                    if (burstCongested)
                        sFlags |= MeleePositionalStepFlags.WeaveCongested;
                    steps[count++] = new MeleePositionalStep(stepEta, defaultSide, 60, altSide, altPen, sFlags);
                    coeurlFury = defaultSide == JobActionPositional.Rear ? 2 : Math.Max(0, coeurlFury - 1);
                    form = 0;
                }
                else
                {
                    steps[count++] = new MeleePositionalStep(stepEta, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.None);
                    form++;
                }
            }

            return MeleePositionalPlan.Create(target.ObjectId, publishedAtMs, planFlags, steps[..count]);
        }

        for (var i = 0; i < MeleePositionalPlan.MaxSteps; i++)
        {
            var stepEta = etaMs + i * gcdMs;
            if (i == 0 && blitzReady)
            {
                steps[count++] = new MeleePositionalStep(stepEta, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.None);
                blitzReady = false;
                form = 0;
                continue;
            }

            if (i == 0 && constrainedPrimaryId != 0u)
            {
                var primarySide = JobActionPositional.Of(constrainedPrimaryId);
                if (primarySide == JobActionPositional.None)
                {
                    steps[count++] = new MeleePositionalStep(stepEta, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.None);
                    if (constrainedPrimaryId is MasterfulBlitzId or ElixirFieldId or ElixirBurstId
                        or FlintStrikeId or RisingPhoenixId or CelestialRevolutionId
                        or TornadoKickId or PhantomRushId)
                    {
                        blitzReady = false;
                        form = 0;
                    }
                    else if (constrainedPrimaryId == FiresReplyId)
                    {
                        // 乾坤斗气弹清除当前身形并赋予无相身形，下一步回到魔猿（避免残余猛豹身形触发虚假提前真北）。
                        form = 0;
                    }
                    else if (constrainedPrimaryId != WindsReplyId
                        && constrainedPrimaryId != SixSidedStarId
                        && form < 2)
                    {
                        form++;
                    }
                    continue;
                }
            }

            if (form == 2)
            {
                // 计划通道始终发布规范化（不依赖机制反馈）的主身位与可重排备选身位，避免反馈闭环 60Hz 振荡。
                var defaultSide = level >= DemolishLevel && coeurlFury == 0 ? JobActionPositional.Rear : JobActionPositional.Flank;
                var canReorder = level >= DemolishLevel && coeurlFury == 1;
                var altSide = canReorder ? JobActionPositional.Rear : JobActionPositional.None;
                ushort altPen = canReorder ? (ushort)40 : (ushort)0;
                if (canReorder)
                    planFlags |= MeleePositionalPlanFlags.HasReorderableCombo;
                var sFlags = MeleePositionalStepFlags.Committed | MeleePositionalStepFlags.AllowsTrueNorth;
                if (burstCongested)
                    sFlags |= MeleePositionalStepFlags.WeaveCongested;
                steps[count++] = new MeleePositionalStep(stepEta, defaultSide, 60, altSide, altPen, sFlags);
                coeurlFury = defaultSide == JobActionPositional.Rear ? 2 : Math.Max(0, coeurlFury - 1);
                form = 0;
            }
            else
            {
                steps[count++] = new MeleePositionalStep(stepEta, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.None);
                form++;
            }
        }

        return MeleePositionalPlan.Create(target.ObjectId, publishedAtMs, planFlags, steps[..count]);
    }

    /// <summary>经 <see cref="GcdForecastMemo"/> 读取或求值指定前瞻模态的 GCD 预测结果（零堆分配）。</summary>
    internal ResolverResult ForecastGcd(
        ICombatFrame frame,
        ICallbackContext? context,
        GcdEvalMode mode,
        out string? matchedRuleId)
    {
        var targetKey = frame.CurrentTarget.ObjectId ?? 0UL;
        var extraFlags = PackForecastFlags(frame, context);
        var state = new GcdEvalState(this, context);
        return _gcdForecastMemo.GetOrEvaluate(
            frame,
            targetKey,
            mode,
            extraFlags,
            in state,
            EvaluateGcdForecast,
            out matchedRuleId);
    }

    private ResolverResult EvaluateGcdCore(
        ICombatFrame frame,
        ICallbackContext? context,
        GcdEvalMode mode,
        out string? matchedRuleId,
        EntitySnapshot? aimedAt = null)
    {
        if (!TryState(frame, out var level, out var gauge))
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        var ctx = new MonkGcdContext(
            this,
            frame,
            context,
            _timeline,
            level,
            gauge,
            _tracker.Snapshot,
            mode,
            aimedAt);
        return MonkGcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    private static ulong PackForecastFlags(ICombatFrame frame, ICallbackContext? context)
    {
        ulong flags = 0;
        if (SettingQuery.ReadBoolOrDefault(context, MonkSettings.HoldThunderclapWhileMoving, true))
            flags |= 1UL << 3;
        flags |= ((ulong)(byte)MonkSettings.ReadOpenerBlitzPattern(context)) << 12;
        if (frame.AoeDisabled)
            flags |= 1UL << 4;
        if (frame.BurstDisabled)
            flags |= 1UL << 5;
        if (frame.Encounter.InCombat == true)
            flags |= 1UL << 6;
        if (frame.IsProactiveAttack)
            flags |= 1UL << 7;
        flags |= ((ulong)(byte)TargetSelection.PhaseOf(frame)) << 8;
        return flags;
    }

    internal DungeonPackMetrics MeasureTrashCached(ICombatFrame frame, in EntitySnapshot target) =>
        FrameMemo.GetDungeonPack(ref _trashMemo, frame, in target);

    internal long ReadRaidBuffRemainingCached(ICombatFrame frame, ulong? targetObjectId) =>
        FrameMemo.GetRaidBuffRemainingMs(ref _raidMemo, frame, targetObjectId, excludePlayerSource: true);

    internal BurstWindowSnapshot ReadBurstWindow(
        ICombatFrame frame,
        EntitySnapshot? target,
        long timelineNowMs,
        in MonkTrackerSnapshot tracker,
        byte level,
        long cachedRaidRemainingMs)
    {
        if (level >= BrotherhoodLevel)
        {
            var brotherhoodActive = HasStatus(frame, BrotherhoodStatus);
            var bhState = FrameQuery.Action(frame, Brotherhood.Key);
            long? bhCd = bhState is { IsUnlocked: true, CooldownRemainingMs: >= 0 and < long.MaxValue and var cd }
                ? cd
                : null;
            return BurstWindowSnapshot.Read(
                frame,
                target,
                _timeline,
                timelineNowMs,
                tracker.BurstCadence,
                brotherhoodActive,
                bhCd,
                in BurstOptions,
                cachedRaidRemainingMs: cachedRaidRemainingMs);
        }

        var rofActive = HasStatus(frame, RiddleOfFireStatus);
        var rofState = FrameQuery.Action(frame, RiddleOfFire.Key);
        long? rofCd = rofState is { IsUnlocked: true, CooldownRemainingMs: >= 0 and < long.MaxValue and var rcd }
            ? rcd
            : null;
        var cadence = tracker.BurstCadence;
        var isMajor = cadence.IsCurrentBurstMajorFor60sJob;
        var untilMajor = cadence.UntilNextMajorBurstMsFor60sJob(rofCd, rofActive);
        return BurstWindowSnapshot.Read(
            frame,
            target,
            _timeline,
            timelineNowMs,
            in cadence,
            rofActive && isMajor,
            untilMajor,
            in BurstOptions,
            cachedRaidRemainingMs: cachedRaidRemainingMs,
            isCurrentOwnBurstMajor: isMajor);
    }

    internal int ReadNearbyTargetsCached(ICombatFrame frame)
    {
        if (frame.Player.PositionYalms is not { } position)
            return 0;

        var key1 = ((ulong)BitConverter.SingleToUInt32Bits(position.X) << 32)
            | BitConverter.SingleToUInt32Bits(position.Z);
        var key2 = BitConverter.SingleToUInt32Bits(position.Y);
        if (_nearbyHitsMemo.TryGet(frame.Header, frame.Entities, key1, key2, out var cached))
            return cached;

        return _nearbyHitsMemo.Store(
            frame.Header,
            frame.Entities,
            FrameQuery.CountHostileHits(frame, new AoeCircle(position, CircleRadius)),
            key1,
            key2);
    }

    internal int ReadChakraLineHitsCached(ICombatFrame frame, in EntitySnapshot target)
    {
        if (frame.Player.PositionYalms is not { } origin || target.PositionYalms is not { } position)
            return 0;

        var direction = position - origin;
        var facing = direction.X != 0 || direction.Z != 0
            ? MathF.Atan2(direction.X, direction.Z)
            : frame.Player.FacingRadians ?? float.NaN;
        var key2 = ((ulong)BitConverter.SingleToUInt32Bits(facing) << 32)
            ^ (ulong)HashCode.Combine(origin.X, origin.Y, origin.Z);
        if (_chakraLineHitsMemo.TryGet(frame.Header, frame.Entities, target.ObjectId, key2, out var cached))
            return cached;

        return _chakraLineHitsMemo.Store(
            frame.Header,
            frame.Entities,
            FrameQuery.CountHostileHits(frame, new AoeRect(origin, facing, EnlightenmentLineLength, EnlightenmentLineHalfWidth)),
            target.ObjectId,
            key2);
    }

    internal long TargetAvailableRemainingMs(in EntitySnapshot target, long nowMs)
    {
        var remaining = _timeline.NextDowntimeInMs(nowMs);
        if (timelineSource?.Current?.Targets is not { Count: > 0 } targets)
            return remaining;

        var matchedAny = false;
        for (var i = 0; i < targets.Count; i++)
        {
            var entry = targets[i];
            var matched = entry.ObjectId != 0 ? entry.ObjectId == target.ObjectId : entry.DataId == target.DataId;
            if (!matched)
                continue;

            matchedAny = true;
            remaining = Math.Min(remaining, EntryAvailableRemainingMs(entry, nowMs));
        }

        if (!matchedAny && target.IsDummy == true)
            remaining = Math.Min(remaining, EntryAvailableRemainingMs(targets[0], nowMs));

        return remaining;
    }

    private static long EntryAvailableRemainingMs(TimelineTarget entry, long nowMs)
    {
        var remaining = entry.DespawnMs is { } despawn ? Math.Max(0L, despawn - nowMs) : long.MaxValue;
        var intervals = entry.Targetable;
        if (intervals.Count == 0)
            return remaining;

        for (var j = 0; j < intervals.Count; j++)
        {
            var interval = intervals[j];
            if (nowMs >= interval.StartMs && nowMs < interval.EndMs)
                return Math.Min(remaining, interval.EndMs - nowMs);
        }

        return 0L;
    }

    internal static bool TryState(ICombatFrame frame, out byte level, out MonkGauge gauge)
    {
        gauge = frame.JobGauge?.Monk ?? default;
        return RoutineGuard.TryActiveLevel(frame, JobId.Monk, MinLevel, MaxLevel, out level)
            && frame.JobGauge?.Monk is not null;
    }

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

    internal static bool ReadyOnTarget(ICombatFrame frame, in ActionCatalogEntry action, EntitySnapshot? target, bool withinRange, bool forecast = false) =>
        Ready(frame, action, forecast) && CanReach(frame, action, target, withinRange);

    internal static bool CanReach(ICombatFrame frame, in ActionCatalogEntry action, EntitySnapshot? target, bool withinRange) =>
        target is { } enemy
        && (enemy.IsHostile == true || FrameQuery.Action(frame, action.Key)?.NativeAcceptedTargetObjectId == enemy.ObjectId)
        && TargetQuery.CanReach(frame, action.Key, enemy.ObjectId, withinRange);

    internal static bool NearChargeCap(ActionStateSnapshot? action, long horizon) =>
        action is { CurrentCharges: { } charges, MaximumCharges: > 1 and { } max }
        && (charges >= max || charges == max - 1 && action.Value.NextChargeRemainingMs is > 0 and { } next && next <= horizon);

    internal static bool HasAllyBelowHp(ICombatFrame frame, int threshold)
    {
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId != 0
                && member.IsDead != true
                && FrameQuery.HpPercent(member) is { } hp
                && hp <= threshold
                && frame.Player.PositionYalms is { } origin
                && new AoeCircle(origin, EarthsReplyRadius).Contains(member))
            {
                return true;
            }
        }

        return false;
    }

    internal static EntitySnapshot? AttackTarget(ICombatFrame frame) =>
        TargetQuery.TryAttackTarget(frame, out var target, out _) ? target : null;

    internal static long EffectiveDowntimeInMs(ICombatFrame frame, AcrTimelineView timeline, long timelineNowMs)
    {
        var timelineDowntime = timeline.NextDowntimeInMs(timelineNowMs);
        var hintDowntime = frame.WorldHints is { IsAvailable: true, NextDowntimeInMs: >= 0 and var hintMs }
            ? hintMs
            : long.MaxValue;
        return Math.Min(timelineDowntime, hintDowntime);
    }

    internal static long QueueLeadMs(ICombatFrame frame, ActionKind kind)
    {
        var animLead = Math.Max(0L, frame.ExecutionWindow.AnimationLockRemainingMs ?? 0L);
        var castLead = frame.Player.IsCasting == true ? Math.Max(0L, frame.Player.CastRemainingMs ?? 0L) : 0L;
        var gcdLead = kind == ActionKind.Gcd ? Math.Max(0L, frame.ExecutionWindow.GcdRemainingMs ?? 0L) : 0L;
        return Math.Max(gcdLead, Math.Max(animLead, castLead));
    }

    internal static long GcdDuration(ICombatFrame frame) =>
        frame.ExecutionWindow.GcdDurationMs is > 0 and { } ms ? ms : 2_000;

    internal static byte ReadPerfectBalanceStacks(ICombatFrame frame) =>
        StatusQuery.TryGetActive(frame, frame.Player.ObjectId, PerfectBalanceStatus, out var stacks, out _)
            ? (byte)Math.Clamp(stacks, 0, byte.MaxValue)
            : (byte)0;

    internal static bool IsPerfectBalanceRecentlyUsed(ICombatFrame frame) =>
        FrameQuery.RecentlyUsedAction(frame, PerfectBalance.Key, PerfectBalanceProtectGraceMs)
        || (FrameQuery.Action(frame, PerfectBalance.Key) is { NextChargeRemainingMs: > 0 and <= PerfectBalanceRecastMs } pb
            && PerfectBalanceRecastMs - pb.NextChargeRemainingMs <= PerfectBalanceProtectGraceMs);

    internal static bool IsChakraSpenderOnDebounce(ICombatFrame frame) =>
        PendingEffectQuery.IsActionOnDebounce(frame, SteelPeak.Key, ChakraDebounceMs)
        || PendingEffectQuery.IsActionOnDebounce(frame, HowlingFist.Key, ChakraDebounceMs);

    internal static bool HasStatus(ICombatFrame frame, uint statusId) =>
        FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, statusId) is > 0;

    internal static long Remaining(ICombatFrame frame, uint statusId) =>
        FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, statusId) ?? 0;

    internal static byte CountBeastChakras(in MonkGauge gauge)
    {
        byte count = 0;
        if (gauge.BeastChakra1 != MonkBeastChakra.None) count++;
        if (gauge.BeastChakra2 != MonkBeastChakra.None) count++;
        if (gauge.BeastChakra3 != MonkBeastChakra.None) count++;
        return count;
    }

    internal static bool HasBeastChakra(in MonkGauge gauge, MonkBeastChakra kind) =>
        gauge.BeastChakra1 == kind || gauge.BeastChakra2 == kind || gauge.BeastChakra3 == kind;

    internal static bool IsAllSameBeastChakra(in MonkGauge gauge) =>
        gauge.BeastChakra1 != MonkBeastChakra.None
        && gauge.BeastChakra1 == gauge.BeastChakra2
        && gauge.BeastChakra2 == gauge.BeastChakra3;

    internal static bool IsAllDistinctBeastChakra(in MonkGauge gauge) =>
        gauge.BeastChakra1 != MonkBeastChakra.None
        && gauge.BeastChakra2 != MonkBeastChakra.None
        && gauge.BeastChakra3 != MonkBeastChakra.None
        && gauge.BeastChakra1 != gauge.BeastChakra2
        && gauge.BeastChakra2 != gauge.BeastChakra3
        && gauge.BeastChakra1 != gauge.BeastChakra3;

    internal static ResolverResult WeaponSkill(in ActionCatalogEntry action, ActionTarget hostile) =>
        IntentBuild.Gcd(action.Key, action.TargetCompatibility == ActionTargetCompatibility.Self ? ActionTarget.Self : hostile);

    internal static ResolverResult SelfOgcd(in ActionCatalogEntry action) =>
        IntentBuild.Ogcd(action.Key, target: ActionTarget.Self);
}
