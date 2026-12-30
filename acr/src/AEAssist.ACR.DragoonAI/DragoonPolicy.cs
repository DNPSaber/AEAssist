using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using static AEAssist4.Jobs.Dragoon.DragoonActions;
using static AEAssist4.Jobs.Dragoon.DragoonJobFacts;

namespace AEAssist.ACR.DragoonAI;

/// <summary>按 7.58 龙骑士 5 段双循环、天龙眼、苍天龙血与时间轴/团辅对齐装配零分配求值上下文。</summary>
internal sealed class DragoonPolicy(ICombatTimeline? timelineSource = null)
{
    private const long CountdownPullLeadMs = 500;
    internal const long FightEndDumpMs = 12_000;
    internal const long DowntimeDumpMs = 4_500;
    internal const long OpenerWindowMs = 15_000;
    internal const long OpenerLitanyMinElapsedMs = 4_500;
    private const long PowerSurgeRefreshThresholdMs = 16_000;
    private const long DotRefreshThresholdMs = 11_000;
    private const long SecondaryDotRefreshThresholdMs = 11_000;
    internal const long DotBreakEvenThresholdMs = 14_500;
    internal const long CoreBuffWaitMs = 2_500;
    // 实机坠星冲长动画锁（ms）；仅供 ACR 严格单插模式与防抖使用，宿主动作表保持上游 800ms 模型。
    internal const long StardiverExpectedLockMs = 1_500;

    internal static readonly BurstWindowOptions BurstOptions = new(
        OpenerDelayMs: 5_000,
        ExcludePlayerSource: true,
        CarryHorizonMs: 15_000,
        AllowNullBossInHighEndDuty: true);

    private readonly struct AdviceEvalState(DragoonPolicy policy, ICallbackContext? context, ActionKind kind)
    {
        public readonly DragoonPolicy Policy = policy;
        public readonly ICallbackContext? Context = context;
        public readonly ActionKind Kind = kind;
    }

    private readonly struct ForecastEvalState(
        DragoonPolicy policy,
        ICallbackContext? context,
        EntitySnapshot? aimedAt,
        int? lineHits)
    {
        public readonly DragoonPolicy Policy = policy;
        public readonly ICallbackContext? Context = context;
        public readonly EntitySnapshot? AimedAt = aimedAt;
        public readonly int? LineHits = lineHits;
    }

    private static readonly CandidateTargetEvaluator<AdviceEvalState> AdviceEvaluator = EvaluateAdviceCandidate;
    private static readonly Func<ICombatFrame, EntitySnapshot, ActionCatalogKey, bool> AdviceCanAim = CanAimAdviceCandidate;
    private static readonly GcdForecastEvaluator<ForecastEvalState> ForecastEvaluator = EvaluateGcdForecast;

    private readonly AcrTimelineView _timeline = new();
    private readonly DragoonTracker _tracker = new();
    private FrameSliceMemo<EntitySnapshot, DungeonPackMetrics> _trashMemo;
    private FrameSliceMemo<StatusSnapshot, long> _raidMemo;
    private GcdForecastMemo _gcdForecastMemo;

    /// <summary>重置跨帧时间轴、入战时间戳与单帧切片缓存。</summary>
    public void Reset()
    {
        _timeline.Reset();
        _tracker.Reset();
        _trashMemo.Reset();
        _raidMemo.Reset();
        _gcdForecastMemo.Reset();
    }

    /// <summary>按帧刷新时间轴并追踪入战时刻与自身核心爆发节拍。</summary>
    public void Observe(ICombatFrame frame)
    {
        _timeline.Refresh(timelineSource);
        var hasTarget = TargetQuery.TryAttackTarget(frame, out var attackTarget, out _, RangedReach);
        _tracker.Observe(frame, hasTarget ? attackTarget : null);
    }

    internal void PublishMobilityLease(ICombatFrame frame, ICallbackContext context)
    {
        if (frame.Encounter.InCombat != true)
        {
            context.ClearMobilityLease();
            return;
        }

        var autoDamageDash = SettingQuery.ReadBoolOrDefault(context, DragoonSettings.AutoDamageDash, true);
        var level = RoutineGuard.EffectiveLevel(frame);
        var nowMs = TimelineNowMs(frame);
        var fightRemainingMs = _timeline.FightRemainingMs(nowMs);
        var hasTarget = TargetQuery.TryAttackTarget(frame, out var target, out _, RangedReach);
        var isDungeonTrash = hasTarget
            ? DungeonTrashQuery.IsDungeonTrash(frame, in target)
            : (frame.Encounter.IsDungeon == true && frame.Encounter.InBossBattle != true);
        var lifeActive = frame.JobGauge?.Dragoon?.IsLifeOfTheDragonActive == true;
        var missingPowerSurge = level >= DisembowelLevel && Remaining(frame, PowerSurgeStatus) <= 0;
        var raidBuffActive = hasTarget && ReadRaidBuffRemainingCached(frame, target.ObjectId) > 0;
        var inBurstWindow = Remaining(frame, LanceChargeStatus) > 0
            || Remaining(frame, BattleLitanyStatus) > 0
            || lifeActive
            || raidBuffActive;
        var reserveNow = !autoDamageDash
            || frame.BurstDisabled
            || isDungeonTrash
            || IsTimelineBurstHeld(nowMs, fightRemainingMs, 35_000)
            || missingPowerSurge
            || !inBurstWindow;
        // 龙炎冲（96u）与坠星冲（16480u）均为纯爆发冷却；红龙血激活且坠星冲已解锁就绪时保护坠星冲，不误封 Tier-0 后跳/翼跃。
        var stardiverReady = lifeActive && level >= StardiverLevel
            && FrameQuery.Action(frame, Stardiver.Key) is { IsUnlocked: true, CooldownRemainingMs: <= 0 };
        var targetActionId = stardiverReady ? 16480u : 96u;
        AcrMobilityLeasePublisher.PublishBurstPoolOnlyRevoke(frame, context, reserveNow, targetActionId);
    }

    internal DragoonTrackerSnapshot TrackerSnapshot => _tracker.Snapshot;

    /// <summary>求值龙骑士 GCD 动作并返回命中规则标识。</summary>
    public ResolverResult Gcd(ICombatFrame frame, IResolverContext? context, out string? matchedRuleId)
    {
        var state = new AdviceEvalState(this, context, ActionKind.Gcd);
        if (AoeTargetingHelper.TryResolveAdvice(
                frame,
                DiveRange,
                in state,
                AdviceEvaluator,
                out var suggested,
                out matchedRuleId,
                AdviceCanAim))
        {
            return suggested;
        }

        return EvaluateGcdCore(frame, context, GcdEvalMode.Execute, out matchedRuleId);
    }

    /// <summary>求值龙骑士 oGCD 动作并返回命中规则标识。</summary>
    public ResolverResult Ogcd(ICombatFrame frame, IResolverContext? context, out string? matchedRuleId)
    {
        var state = new AdviceEvalState(this, context, ActionKind.Ogcd);
        if (AoeTargetingHelper.TryResolveAdvice(
                frame,
                DiveRange,
                in state,
                AdviceEvaluator,
                out var suggested,
                out matchedRuleId,
                AdviceCanAim))
        {
            return suggested;
        }

        return PickOgcd(frame, context, out matchedRuleId);
    }

    private static bool CanAimAdviceCandidate(
        ICombatFrame frame,
        EntitySnapshot candidate,
        ActionCatalogKey actionKey) =>
        AoeTargetingHelper.CanAim(frame, in candidate, actionKey, MaxRangeForKey(actionKey));

    private static ResolverResult EvaluateAdviceCandidate(
        ICombatFrame frame,
        in EntitySnapshot candidate,
        in AdviceEvalState state,
        out string? matchedRuleId)
    {
        var lineHits = frame.Player.PositionYalms is { } origin && candidate.PositionYalms is { } pos
            ? DragoonTargeting.CountLineHits(origin, pos, frame.Player.FacingRadians, frame.Entities.Span, DoomSpikeLineLength)
            : 1;

        return state.Kind == ActionKind.Gcd
            ? state.Policy.EvaluateGcdCore(frame, state.Context, GcdEvalMode.Execute, out matchedRuleId, candidate, lineHits)
            : state.Policy.PickOgcd(frame, state.Context, out matchedRuleId, candidate, lineHits);
    }

    private static ResolverResult EvaluateGcdForecast(
        ICombatFrame frame,
        GcdEvalMode mode,
        ulong _,
        in ForecastEvalState state,
        out string? matchedRuleId) =>
        state.Policy.EvaluateGcdCore(frame, state.Context, mode, out matchedRuleId, state.AimedAt, state.LineHits);

    /// <summary>预测下一发 GCD 战技所需的身位方向，供宿主身位提示 fact 使用（远离躲机制时不置空）。</summary>
    internal byte EvaluateDesiredPositional(ICombatFrame frame, ICallbackContext? context)
    {
        var plan = EvaluatePositionalPlan(frame, context);
        return plan.TrueNorthBuffActive ? JobActionPositional.None : plan.Primary.RequiredSide;
    }

    /// <summary>
    /// 构建忽略近战 3 码射程约束的 8 步前瞻龙骑士身位计划（零堆分配）：
    /// 沿 5 段双循环精确展开樱花怒放(背)→山境酷刑(背)与苍穹刺→龙牙龙爪(侧)，供机制预站位与宿主全局真北规划器协同。
    /// </summary>
    internal MeleePositionalPlan EvaluatePositionalPlan(ICombatFrame frame, ICallbackContext? context)
    {
        _ = context;
        if (!MeleePositionalQuery.CanEvaluateForPlan(frame, out var target, out var trueNorthActive, RangedReach)
            || !TryState(frame, out var level, out var gauge)
            || level < ChaosThrustLevel)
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

        if (!frame.AoeDisabled && level >= DoomSpikeLevel && LineHits(frame, in target, null) >= 3)
            return MeleePositionalPlan.Create(target.ObjectId, publishedAtMs, planFlags, ReadOnlySpan<MeleePositionalStep>.Empty);

        var burstCongested = HasStatus(frame, LanceChargeStatus)
            || Remaining(frame, BattleLitanyStatus) > 0
            || gauge.IsLifeOfTheDragonActive
            || HasStatus(frame, StarcrossReadyStatus)
            || HasStatus(frame, NastrondReadyStatus)
            || HasStatus(frame, DragonsFlightStatus)
            || HasStatus(frame, DiveReadyStatus);
        if (burstCongested)
            planFlags |= MeleePositionalPlanFlags.BurstWeaveCongested;

        var gcdMs = MeleePositionalQuery.EffectiveGcdDurationMs(frame, 2_500);
        var etaMs = MeleePositionalQuery.NextGcdEtaMs(frame);
        var nowMs = _tracker.Snapshot.TimelineNowMs(frame);
        var fightRemainingMs = _timeline.FightRemainingMs(nowMs);
        var downtimeInMs = _timeline.NextDowntimeInMs(nowMs);
        if (frame.WorldHints.IsAvailable && frame.WorldHints.NextDowntimeInMs is >= 0 and var hintDowntime)
            downtimeInMs = Math.Min(downtimeInMs, hintDowntime);
        var saveBurst = !frame.DungeonSaveBurstDisabled;
        var simCombo = frame.Player.Combo is { RemainingMs: > 0 } active ? active.LastActionId : 0u;

        var dotStatusId = level >= ChaoticSpringLevel ? ChaoticSpringStatus : ChaosThrustStatus;
        var simPowerSurgeMs = Remaining(frame, PowerSurgeStatus);
        var simDotMs = FrameQuery.OwnedStatusRemaining(frame, target.ObjectId, dotStatusId) ?? 0;
        var dotBlacklisted = _timeline.IsDotBlacklisted(target.DataId);
        var dyingNonBoss = TargetQuery.IsDyingNonBossTarget(in target, maxHpPercent: 15);
        var pack = MeasureTrashCached(frame, in target);
        var dyingTrash = pack.IsDungeonTrash && saveBurst && pack.IsDyingPack();

        Span<MeleePositionalStep> steps = stackalloc MeleePositionalStep[MeleePositionalPlan.MaxSteps];
        var count = 0;

        for (var i = 0; i < MeleePositionalPlan.MaxSteps; i++)
        {
            var stepEta = etaMs + i * gcdMs;
            var elapsedStepMs = i == 0 ? etaMs : gcdMs;
            simPowerSurgeMs = Math.Max(0, simPowerSurgeMs - elapsedStepMs);
            simDotMs = Math.Max(0, simDotMs - elapsedStepMs);

            var posFlags = MeleePositionalStepFlags.Committed | MeleePositionalStepFlags.AllowsTrueNorth;
            if (burstCongested)
                posFlags |= MeleePositionalStepFlags.WeaveCongested | MeleePositionalStepFlags.BurstCritical;

            if (simCombo is FangAndClawId or WheelingThrustId && level >= DrakesbaneLevel)
            {
                steps[count++] = new MeleePositionalStep(stepEta, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.None);
                simCombo = 0;
            }
            else if (simCombo is FullThrustId or HeavensThrustId && level >= FangAndClawLevel)
            {
                steps[count++] = new MeleePositionalStep(stepEta, JobActionPositional.Flank, 40, 0, 0, posFlags);
                simCombo = FangAndClawId;
            }
            else if (simCombo is ChaosThrustId or ChaoticSpringId && level >= WheelingThrustLevel)
            {
                steps[count++] = new MeleePositionalStep(stepEta, JobActionPositional.Rear, 40, 0, 0, posFlags);
                simCombo = WheelingThrustId;
            }
            else if (simCombo is VorpalThrustId or LanceBarrageId && level >= FullThrustLevel)
            {
                steps[count++] = new MeleePositionalStep(stepEta, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.None);
                simCombo = FullThrustId;
            }
            else if (simCombo is DisembowelId or SpiralBlowId && level >= ChaosThrustLevel)
            {
                steps[count++] = new MeleePositionalStep(stepEta, JobActionPositional.Rear, 40, 0, 0, posFlags);
                simCombo = ChaosThrustId;
                simDotMs = ChaosDotDurationMs;
            }
            else if (simCombo is TrueThrustId or RaidenThrustId)
            {
                steps[count++] = new MeleePositionalStep(stepEta, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.None);
                var stepFightRem = fightRemainingMs == long.MaxValue ? long.MaxValue : Math.Max(0, fightRemainingMs - stepEta);
                var stepDowntime = downtimeInMs == long.MaxValue ? long.MaxValue : Math.Max(0, downtimeInMs - stepEta);
                var stepNowMs = nowMs + stepEta;
                var takeDisembowel = ShouldTakeSimulatedDisembowelBranch(
                    level,
                    gcdMs,
                    simPowerSurgeMs,
                    simDotMs,
                    target.DataId,
                    dotBlacklisted,
                    dyingTrash,
                    dyingNonBoss,
                    stepNowMs,
                    stepFightRem,
                    stepDowntime);
                if (takeDisembowel)
                {
                    simCombo = DisembowelId;
                    simPowerSurgeMs = PowerSurgeDurationMs;
                }
                else
                {
                    simCombo = VorpalThrustId;
                }
            }
            else
            {
                steps[count++] = new MeleePositionalStep(stepEta, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.None);
                simCombo = TrueThrustId;
            }
        }

        return MeleePositionalPlan.Create(target.ObjectId, publishedAtMs, planFlags, steps[..count]);
    }

    private bool ShouldTakeSimulatedDisembowelBranch(
        byte level,
        long gcdMs,
        long powerSurgeLeft,
        long dotRemaining,
        uint targetDataId,
        bool dotBlacklisted,
        bool dyingTrash,
        bool dyingNonBoss,
        long nowMs,
        long fightRemainingMs,
        long downtimeInMs)
    {
        if (level < DisembowelLevel || dyingTrash)
            return false;

        var powerSurgeCoversFight = fightRemainingMs != long.MaxValue && powerSurgeLeft >= fightRemainingMs;
        if (level < ChaosThrustLevel)
            return !powerSurgeCoversFight && powerSurgeLeft <= 4 * gcdMs;

        var effectivePsRefreshMs = dyingNonBoss ? 5_000L : PowerSurgeRefreshThresholdMs;
        if (!powerSurgeCoversFight && powerSurgeLeft <= effectivePsRefreshMs)
            return true;

        if (fightRemainingMs > DotBreakEvenThresholdMs && powerSurgeLeft <= 20_000
            && (downtimeInMs is > 0 and <= 6_000 || AllTargetsUntargetableSoon(nowMs, 6_000)))
            return true;

        if (dyingNonBoss || fightRemainingMs < DotBreakEvenThresholdMs || downtimeInMs < DotBreakEvenThresholdMs)
            return false;

        return !dotBlacklisted
            && !IsTargetUntargetableSoon(targetDataId, nowMs, DotBreakEvenThresholdMs)
            && dotRemaining <= DotRefreshThresholdMs;
    }

    internal ResolverResult ForecastGcd(
        ICombatFrame frame,
        ICallbackContext? context,
        GcdEvalMode mode,
        out string? matchedRuleId,
        EntitySnapshot? aimedAt = null,
        int? lineHits = null)
    {
        var targetKey = aimedAt?.ObjectId ?? frame.CurrentTarget.ObjectId ?? 0UL;
        var extraFlags = PackGcdMemoFlags(frame, aimedAt.HasValue, lineHits, context);
        var state = new ForecastEvalState(this, context, aimedAt, lineHits);
        return _gcdForecastMemo.GetOrEvaluate(
            frame,
            targetKey,
            mode,
            extraFlags,
            in state,
            ForecastEvaluator,
            out matchedRuleId);
    }

    internal ResolverResult PickGcd(ICombatFrame frame, ICallbackContext? context,
        out string? matchedRuleId, EntitySnapshot? aimedAt = null, int? lineHits = null, bool forecast = false) =>
        forecast
            ? ForecastGcd(frame, context, GcdEvalMode.ForecastConstrained, out matchedRuleId, aimedAt, lineHits)
            : EvaluateGcdCore(frame, context, GcdEvalMode.Execute, out matchedRuleId, aimedAt, lineHits);

    private ResolverResult EvaluateGcdCore(ICombatFrame frame, ICallbackContext? context, GcdEvalMode mode,
        out string? matchedRuleId, EntitySnapshot? aimedAt = null, int? lineHits = null)
    {
        if ((mode == GcdEvalMode.Execute && !frame.ExecutionWindow.CanSubmitGcd) || !TryState(frame, out var level, out _))
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        var pullWindowFallback = frame.ExecutionWindow.PullWindowOpen
            && frame.ExecutionWindow.PrePullOpenMs is not > 0;
        if (!pullWindowFallback && TargetSelection.PhaseOf(frame) == TargetSelectionPhase.Countdown)
        {
            var pull = CountdownPull(frame, context);
            matchedRuleId = pull.Outcome == ResolverOutcome.Execute ? "drg.gcd.countdown-pull" : null;
            return pull;
        }

        if (!pullWindowFallback && frame.Encounter.InCombat != true && !frame.IsProactiveAttack)
        {
            var preCombat = PickPreCombatJoinGcd(frame, context, level, lineHits, forecast: mode != GcdEvalMode.Execute);
            matchedRuleId = preCombat.Outcome == ResolverOutcome.Execute ? "drg.gcd.pre-combat-join" : null;
            return preCombat;
        }

        if (!TryAttackTarget(frame, aimedAt, out var target, out var native))
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        var ctx = new DragoonGcdContext(
            this,
            frame,
            context,
            level,
            target,
            native,
            aimedAt,
            lineHits,
            mode);
        return DragoonGcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    internal ResolverResult PickOgcd(ICombatFrame frame, ICallbackContext? context,
        out string? matchedRuleId, EntitySnapshot? aimedAt = null, int? lineHits = null)
    {
        if (!TryState(frame, out var level, out var gauge) || frame.Encounter.InCombat != true
            || !TryAttackTarget(frame, aimedAt, out var target, out var native))
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        var ctx = new DragoonOgcdContext(
            this,
            frame,
            context,
            level,
            gauge,
            target,
            native,
            lineHits);
        return DragoonOgcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    private ResolverResult PickPreCombatJoinGcd(ICombatFrame frame, ICallbackContext? context, byte level, int? lineHits, bool forecast)
    {
        if (TargetQuery.TryAttackTarget(frame, out var preTarget, out var preNative, RangedReach)
            && preTarget.InCombat == true)
        {
            _timeline.Refresh(timelineSource);
            var preDist = FrameQuery.HitboxDistanceYalms(frame.Player, preTarget);
            var preHits = LineHits(frame, in preTarget, lineHits);
            var preAoe = !frame.AoeDisabled && level >= DoomSpikeLevel && preHits >= 3;
            var preDraconianFire = Remaining(frame, DraconianFireStatus) > 0;

            if (preAoe)
            {
                if (preDraconianFire && level >= DraconianFuryLevel
                    && ReadyOnTarget(frame, DraconianFury, in preTarget, preDist, DoomSpikeLineLength, preNative, forecast))
                    return HostileGcd(DraconianFury, in preTarget);
                if (ReadyOnTarget(frame, DoomSpike, in preTarget, preDist, DoomSpikeLineLength, preNative, forecast))
                    return HostileGcd(DoomSpike, in preTarget);
            }

            if (preDraconianFire && level >= RaidenThrustLevel
                && ReadyOnTarget(frame, RaidenThrust, in preTarget, preDist, MeleeRange, preNative, forecast))
                return HostileGcd(RaidenThrust, in preTarget);
            if (ReadyOnTarget(frame, TrueThrust, in preTarget, preDist, MeleeRange, preNative, forecast))
                return HostileGcd(TrueThrust, in preTarget);
            var autoRangedFiller = SettingQuery.ReadBoolOrDefault(context, DragoonSettings.AutoRangedFiller, true);
            var preDowntime = EffectiveDowntimeInMs(frame, _timeline, TimelineNowMs(frame));
            if (level >= PiercingTalonLevel
                && _tracker.Snapshot.MeleeEngagement.ShouldAllowLowPotencyRangedFiller(
                    frame, in preTarget, preDist, preDowntime, autoRangedFiller, MeleeRange)
                && ReadyOnTarget(frame, PiercingTalon, in preTarget, preDist, RangedReach, preNative, forecast))
                return HostileGcd(PiercingTalon, in preTarget);
        }

        return ResolverResult.NoDecision;
    }

    internal AcrTimelineView RefreshTimeline()
    {
        _timeline.Refresh(timelineSource);
        return _timeline;
    }

    internal long TimelineNowMs(ICombatFrame frame) => _tracker.TimelineNowMs(frame);

    internal DungeonPackMetrics MeasureTrashCached(ICombatFrame frame, in EntitySnapshot target) =>
        FrameMemo.GetDungeonPack(ref _trashMemo, frame, in target);

    internal long ReadRaidBuffRemainingCached(ICombatFrame frame, ulong targetObjectId) =>
        FrameMemo.GetRaidBuffRemainingMs(ref _raidMemo, frame, targetObjectId, excludePlayerSource: true);

    private static ResolverResult CountdownPull(ICombatFrame frame, ICallbackContext? context)
    {
        if (frame.ExecutionWindow.PrePullOpenMs is not (> 0 and { } countdown))
            return ResolverResult.NoDecision;

        if (!TargetQuery.TryAttackTarget(frame, out var target, out var native, RangedReach)
            || !TargetQuery.IsBossOrHighEndTarget(frame, in target))
            return ResolverResult.StopLane;

        if (countdown > CountdownPullLeadMs)
            return ResolverResult.StopLane;

        var distance = FrameQuery.HitboxDistanceYalms(frame.Player, target);
        if (ReadyOnTarget(frame, TrueThrust, in target, distance, MeleeRange, native))
            return IntentBuild.Gcd(TrueThrust.Key, ActionTarget.ForObjectId(target.ObjectId), prePull: true);

        return ReadyOnTarget(frame, PiercingTalon, in target, distance, RangedReach, native)
            ? IntentBuild.Gcd(PiercingTalon.Key, ActionTarget.ForObjectId(target.ObjectId), prePull: true)
            : ResolverResult.StopLane;
    }

    internal bool ShouldTakeDisembowelBranch(ICombatFrame frame, in EntitySnapshot target, byte level, long gcdMs,
        long nowMs, long fightRemainingMs, long downtimeInMs, bool saveBurst, bool allowSecondaryDot, bool forecast)
    {
        if (level < DisembowelLevel)
            return false;

        var pack = MeasureTrashCached(frame, in target);
        if (pack.IsDungeonTrash && saveBurst && pack.IsDyingPack())
            return false;

        var dyingNonBoss = TargetQuery.IsDyingNonBossTarget(in target, maxHpPercent: 15);
        var powerSurgeLeft = Remaining(frame, PowerSurgeStatus);
        var powerSurgeCoversFight = fightRemainingMs != long.MaxValue && powerSurgeLeft >= fightRemainingMs;
        if (level < ChaosThrustLevel)
            return !powerSurgeCoversFight && powerSurgeLeft <= 4 * gcdMs;

        var effectivePsRefreshMs = dyingNonBoss ? 5_000L : PowerSurgeRefreshThresholdMs;
        if (!powerSurgeCoversFight && powerSurgeLeft <= effectivePsRefreshMs)
            return true;

        if (fightRemainingMs > DotBreakEvenThresholdMs && powerSurgeLeft <= 20_000
            && (downtimeInMs is > 0 and <= 6_000 || AllTargetsUntargetableSoon(nowMs, 6_000)))
            return true;

        if (fightRemainingMs < DotBreakEvenThresholdMs || downtimeInMs < DotBreakEvenThresholdMs)
            return false;

        var dotStatusId = level >= ChaoticSpringLevel ? ChaoticSpringStatus : ChaosThrustStatus;
        if (!dyingNonBoss
            && !_timeline.IsDotBlacklisted(target.DataId)
            && !IsTargetUntargetableSoon(target.DataId, nowMs, DotBreakEvenThresholdMs))
        {
            var dotRemaining = FrameQuery.OwnedStatusRemaining(frame, target.ObjectId, dotStatusId) ?? 0;
            if (dotRemaining <= DotRefreshThresholdMs)
                return true;
        }

        return allowSecondaryDot
            && TryFindSecondaryDotTarget(frame, target.ObjectId, level, nowMs, saveBurst,
                SecondaryDotRefreshThresholdMs, forecast, out _);
    }

    internal bool TryFindSecondaryDotTarget(ICombatFrame frame, ulong primaryId, byte level, long nowMs, bool saveBurst,
        long refreshThresholdMs, bool forecast, out EntitySnapshot secondaryTarget)
    {
        Span<ulong> candidateIds = stackalloc ulong[8];
        var count = TargetSelection.Collect(frame, candidateIds);
        if (count <= 1)
        {
            secondaryTarget = default;
            return false;
        }

        var dotStatusId = level >= ChaoticSpringLevel ? ChaoticSpringStatus : ChaosThrustStatus;
        var bestRemaining = long.MaxValue;
        secondaryTarget = default;
        var found = false;

        for (var i = 0; i < count; i++)
        {
            var id = candidateIds[i];
            if (id == 0 || id == primaryId)
                continue;
            if (!FrameQuery.TryFindEntity(frame, id, out var candidate)
                || candidate is not { IsHostile: true, IsTargetable: true, IsDead: false }
                || _timeline.IsDotBlacklisted(candidate.DataId)
                || IsTargetUntargetableSoon(candidate.DataId, nowMs, 12_000))
                continue;

            var candPack = MeasureTrashCached(frame, in candidate);
            if (candPack.IsDungeonTrash && saveBurst && !candPack.HasHealthyPack())
                continue;

            var candDistance = FrameQuery.HitboxDistanceYalms(frame.Player, candidate);
            if (!ReadyOnTarget(frame, ChaosThrust, in candidate, candDistance, MeleeRange, native: null, forecast))
                continue;

            var remaining = FrameQuery.OwnedStatusRemaining(frame, candidate.ObjectId, dotStatusId) ?? 0;
            if (remaining > refreshThresholdMs || remaining >= bestRemaining)
                continue;

            bestRemaining = remaining;
            secondaryTarget = candidate;
            found = true;
        }

        return found;
    }

    internal bool IsTargetUntargetableSoon(uint dataId, long nowMs, long windowMs)
    {
        var timeline = RefreshTimeline();
        var window = timeline.TargetWindow(dataId, nowMs);
        return (window.DespawnMs is { } despawn && despawn <= nowMs + windowMs)
            || window.AvailableRemainingMs < windowMs;
    }

    internal bool AllTargetsUntargetableSoon(long nowMs, long windowMs)
    {
        var timeline = RefreshTimeline();
        if (timeline.HasPhaseGraph || timelineSource?.Current?.Targets is not { Count: > 0 } targets)
            return false;

        var checkAt = nowMs + windowMs;
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            if (target.DespawnMs <= checkAt || target.SpawnMs > checkAt)
                continue;
            var intervals = target.Targetable;
            if (intervals.Count == 0)
                return false;
            for (var j = 0; j < intervals.Count; j++)
            {
                if (intervals[j].StartMs <= checkAt && intervals[j].EndMs > checkAt)
                    return false;
            }
        }
        return true;
    }

    internal bool IsTimelineBurstHeld(long nowMs, long fightRemainingMs, long maxHoldMs)
    {
        var timeline = RefreshTimeline();
        if (!timeline.HasBurstWindows || timeline.IsBurstAllowed(nowMs))
            return false;
        var nextIn = timeline.NextAllowedBurstInMs(nowMs);
        return nextIn <= maxHoldMs && (fightRemainingMs == long.MaxValue || fightRemainingMs > nextIn + 10_000);
    }

    internal static bool TryState(ICombatFrame frame, out byte level, out DragoonGauge gauge)
    {
        gauge = frame.JobGauge?.Dragoon ?? default;
        return RoutineGuard.TryActiveLevel(frame, JobId.Dragoon, MinLevel, MaxLevel, out level)
            && frame.JobGauge?.Dragoon is not null;
    }

    internal static bool Ready(ICombatFrame frame, in ActionCatalogEntry action, ulong? native = null, bool forecast = false)
    {
        var state = FrameQuery.Action(frame, action.Key);
        if (ActionReadyQuery.TryReadyResolved(frame, state, action, frame.AoeDisabled, out var current, ignoreGcdRetryDeferral: forecast)
            && Accepts(action, current) && ActionReadyQuery.AcceptsNativeTarget(state, native))
            return true;

        return forecast && ActionReadyQuery.TryReadyByResolved(state, action,
            Math.Max(0, frame.ExecutionWindow.GcdRemainingMs ?? 0), frame.AoeDisabled, out var future, native)
            && Accepts(action, future);
    }

    internal static bool ReadyOnTarget(ICombatFrame frame, in ActionCatalogEntry action, in EntitySnapshot target,
        float? distance, float maxRange, ulong? native = null, bool forecast = false) =>
        Ready(frame, action, native, forecast) && CanReach(frame, action, in target, distance, maxRange);

    internal static bool CanReach(ICombatFrame frame, in ActionCatalogEntry action, in EntitySnapshot target,
        float? distance, float maxRange)
    {
        if (target.IsHostile != true && FrameQuery.Action(frame, action.Key)?.NativeAcceptedTargetObjectId != target.ObjectId)
            return false;

        return TargetQuery.CanReach(frame, action.Key, target.ObjectId, distance is { } d && d <= maxRange);
    }

    internal static bool NearChargeCap(ActionStateSnapshot? action, long horizon) =>
        action is { CurrentCharges: { } charges, MaximumCharges: > 1 and { } max }
        && (charges >= max || (charges == max - 1 && action.Value.NextChargeRemainingMs is > 0 and { } next && next <= horizon));

    private static bool TryAttackTarget(ICombatFrame frame, EntitySnapshot? aimedAt, out EntitySnapshot target, out ulong? native)
    {
        if (aimedAt is not { } candidate)
            return TargetQuery.TryAttackTarget(frame, out target, out native, RangedReach);

        target = candidate;
        native = candidate.IsHostile == true ? null : candidate.ObjectId;
        return true;
    }

    internal static int LineHits(ICombatFrame frame, in EntitySnapshot target, int? lineHits)
    {
        if (frame.AoeDisabled)
            return 1;
        if (lineHits is { } precomputed)
            return precomputed;
        if (frame.Player.PositionYalms is not { } origin || target.PositionYalms is not { } pos)
            return 1;
        return DragoonTargeting.CountLineHits(origin, pos, frame.Player.FacingRadians, frame.Entities.Span, DoomSpikeLineLength);
    }

    private static float MaxRangeForKey(ActionCatalogKey key)
    {
        if (key == DoomSpike.Key || key == DraconianFury.Key || key == SonicThrust.Key || key == CoerthanTorment.Key)
            return DoomSpikeLineLength;
        if (key == Geirskogul.Key || key == Nastrond.Key || key == WyrmwindThrust.Key)
            return DragonLineLength;
        return DiveRange;
    }

    internal static long EffectiveDowntimeInMs(ICombatFrame frame, AcrTimelineView timeline, long nowMs)
    {
        var timelineDowntime = timeline.NextDowntimeInMs(nowMs);
        var hintDowntime = frame.WorldHints is { IsAvailable: true, NextDowntimeInMs: >= 0 and var hintMs }
            ? hintMs
            : long.MaxValue;
        return Math.Min(timelineDowntime, hintDowntime);
    }

    internal static long GcdDuration(ICombatFrame frame) =>
        frame.ExecutionWindow.GcdDurationMs is > 0 and { } ms ? ms : BaseGcdMs;

    internal static long Cooldown(ICombatFrame frame, in ActionCatalogEntry action) =>
        FrameQuery.Action(frame, action.Key) is { IsUnlocked: true, CooldownRemainingMs: { } ms }
            ? Math.Max(0, ms) : long.MaxValue;

    internal static long Remaining(ICombatFrame frame, uint statusId) =>
        FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, statusId) ?? 0;

    internal static bool HasStatus(ICombatFrame frame, uint statusId) =>
        FrameQuery.HasPlayerStatus(in frame, statusId);

    internal static ResolverResult HostileGcd(in ActionCatalogEntry action, in EntitySnapshot target) =>
        IntentBuild.Gcd(action.Key, ActionTarget.ForObjectId(target.ObjectId));

    internal static ResolverResult HostileOgcd(in ActionCatalogEntry action, in EntitySnapshot target) =>
        IntentBuild.Ogcd(action.Key, target: ActionTarget.ForObjectId(target.ObjectId));

    internal static ResolverResult SelfOgcd(in ActionCatalogEntry action) =>
        IntentBuild.Ogcd(action.Key, target: ActionTarget.Self);

    private static ulong PackGcdMemoFlags(
        ICombatFrame frame,
        bool hasAimedAt,
        int? lineHits,
        ICallbackContext? context)
    {
        var flags = (hasAimedAt ? 1UL : 0UL)
            | (frame.AoeDisabled ? 1UL << 1 : 0UL)
            | (frame.BurstDisabled ? 1UL << 2 : 0UL)
            | (frame.IsProactiveAttack ? 1UL << 3 : 0UL)
            | (frame.Encounter.InCombat == true ? 1UL << 4 : 0UL)
            | (!frame.DungeonSaveBurstDisabled ? 1UL << 5 : 0UL)
            | (((ulong)(byte)TargetSelection.PhaseOf(frame) & 0x3UL) << 7);
        var hits = lineHits.HasValue ? (ulong)Math.Clamp(lineHits.Value + 1, 1, 255) : 0UL;
        var gcdRem = (ulong)(uint)Math.Max(0, frame.ExecutionWindow.GcdRemainingMs ?? 0) & 0xFFFFFUL;
        return flags | (hits << 9) | (gcdRem << 17);
    }
}
