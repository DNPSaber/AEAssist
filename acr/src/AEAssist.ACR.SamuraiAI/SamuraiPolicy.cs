using System.Numerics;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using static AEAssist4.Jobs.Samurai.SamuraiActions;
using static AEAssist4.Jobs.Samurai.SamuraiJobFacts;

namespace AEAssist.ACR.SamuraiAI;

/// <summary>武士纯优先级决策：维护跨帧时间轴、单帧切片与 GCD 前瞻缓存，并路由至分层规则表。</summary>
internal sealed class SamuraiPolicy(ICombatTimeline? timelineSource = null, Func<IGameLogHost?>? logProvider = null)
{
    internal const long EnpiPullLeadMs = 500;
    internal const long MeleePullLeadMs = 300;
    internal const long PrePullMeikyoMinLeadMs = 1_000;
    internal const long PrePullMeikyoMaxLeadMs = 14_000;
    internal const long MeikyoGraceMs = 1_500;
    internal const long TrueNorthDebounceMs = 1_500;
    internal const long KenkiGuardMs = 1_500;
    internal const long HiganbanaRefreshMs = 5_000;
    private const long HiganbanaBurstRefreshMs = 8_000;
    private const long HiganbanaMedicatedBurstRefreshMs = 10_000;
    internal const long HiganbanaMinHorizonMs = 24_000;
    private const long IaijutsuSkipLogPeriodMs = 5_000;

    internal static uint CurrentCombo(ICombatFrame frame) =>
        OpenerAndManualRecoveryPolicy.ComboAction(frame,
            [Hakaze.CanonicalId, GyofuId, Jinpu.CanonicalId, Shifu.CanonicalId, Fuga.CanonicalId, Fuko.CanonicalId,
                Gekko.CanonicalId, Kasha.CanonicalId, Yukikaze.CanonicalId, Mangetsu.CanonicalId, Oka.CanonicalId]);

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
    private readonly SamuraiExperimentState _experiments = new();
    private FrameSliceMemo<EntitySnapshot, DungeonPackMetrics> _trashMemo;
    private FrameSliceMemo<StatusSnapshot, long> _raidMemo;
    private FrameSliceMemo<EntitySnapshot, (int CircleHits, int GokenHits)> _aoeHitsMemo;
    private GcdForecastMemo _gcdForecastMemo;
    private long _stationaryIaijutsuSkipCycle = long.MinValue;
    private int _stationaryIaijutsuSkipStreak;
    private long _lastIaijutsuSkipLogAtMs = long.MinValue;

    /// <summary>重置跨帧时间轴、读条追踪与单帧缓存。</summary>
    public void Reset()
    {
        _timeline.Reset();
        _tracker.Reset();
        _experiments.Reset();
        _experiments.BindPolicy(this);
        _trashMemo.Reset();
        _raidMemo.Reset();
        _aoeHitsMemo.Reset();
        _gcdForecastMemo.Reset();
        _stationaryIaijutsuSkipCycle = long.MinValue;
        _stationaryIaijutsuSkipStreak = 0;
        _lastIaijutsuSkipLogAtMs = long.MinValue;
    }

    /// <summary>按帧刷新时间轴视图快照并推进读条完成防重入与自身爆发节拍追踪。</summary>
    public void Observe(ICombatFrame frame)
    {
        _timeline.Refresh(timelineSource);
        _experiments.BindPolicy(this);
        var hasTarget = TargetQuery.TryAttackTarget(frame, out var attackTarget, out _, EnpiRange);
        _tracker.Observe(frame, hasTarget ? attackTarget : null);
    }

    /// <summary>按帧刷新时间轴/追踪器并推进 B15b 独立实验状态（开关、自动默想状态机、触发计数）。</summary>
    public void Observe(ICombatFrame frame, ICallbackContext? context)
    {
        Observe(frame);
        _experiments.Observe(frame, context);
    }

    internal SamuraiExperimentState Experiments => _experiments;

    internal long TimelineNextDowntimeInMs(long timelineNowMs) => _timeline.NextDowntimeInMs(timelineNowMs);

    internal long? TimelineDowntimeEndMs(long timelineNowMs) => _timeline.DowntimeEndMs(timelineNowMs, timelineNowMs);

    /// <summary>通道守卫是否应挂起 GCD/oGCD/减伤：手动默想始终保护；自动实验默想仅在未请求退出时保护。</summary>
    public bool ShouldHoldMeditateChannel(ICombatFrame frame) => _experiments.ShouldHoldMeditateChannel(frame);

    internal void PublishMobilityLease(ICombatFrame frame, ICallbackContext context)
    {
        if (frame.Encounter.InCombat != true)
        {
            context.ClearMobilityLease();
            return;
        }

        var kenki = frame.JobGauge?.Samurai?.Kenki ?? 0;
        var level = RoutineGuard.EffectiveLevel(frame);
        var zanshinReserve = level >= ZanshinLevel && HasStatus(frame, ZanshinReadyStatus) ? ZanshinCost : 0;
        var seneiSoon = !frame.BurstDisabled && level >= GurenLevel
            && (level >= SeneiLevel || !frame.AoeDisabled)
            && FrameQuery.Action(frame, level >= SeneiLevel ? Senei.Key : Guren.Key) is
                { IsUnlocked: true, CooldownRemainingMs: >= 0 and <= 5_000 };
        var requiredKenki = GyotenCost + zanshinReserve + (seneiSoon ? SeneiGurenCost : 0);
        var autoDamageDash = SettingQuery.ReadBoolOrDefault(context, SamuraiSettings.AutoDamageDash, true);
        // 剑气不足、爆发受限或关闭自动突进时撤销晓天（7492u）/夜天（7493u）非紧急自动位移。
        var reserveNow = !autoDamageDash || frame.BurstDisabled || kenki < requiredKenki;
        AcrMobilityLeasePublisher.PublishBurstPoolOnlyRevoke(
            frame,
            context,
            reserveNow,
            actionId: 0u,
            allowedUsage: MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade | MobilityUsageFlags.Backstep);
    }

    internal SamuraiTrackerSnapshot TrackerSnapshot => _tracker.Snapshot;

    /// <summary>预测下一发 GCD 战技所需的身位方向，供宿主身位提示与自动真北共用（远离躲机制时不置空，支持明镜在途双插）。</summary>
    public byte EvaluateDesiredPositional(ICombatFrame frame, ICallbackContext? context)
    {
        var plan = EvaluatePositionalPlan(frame, context);
        return ResolveDesiredPositional(frame, in plan);
    }

    /// <summary>从已构建的身位计划解析兼容旧事实面与独立模式的期望身位方向。</summary>
    internal static byte ResolveDesiredPositional(ICombatFrame frame, in MeleePositionalPlan plan)
    {
        if (plan.TrueNorthBuffActive)
            return JobActionPositional.None;

        var primary = plan.Primary;
        // 未启用机制反馈时，明镜双 buff 健康且玩家已站定无损备选侧时与 GCD 选招保持一致，避免无机制模式误耗真北。
        if (!frame.WorldHints.MeleePositional.IsAvailable
            && primary.HasAlternate
            && primary.AlternatePenaltyPotency == 0
            && TargetQuery.TryAttackTarget(frame, out var target, out _, EnpiRange)
            && MeleePositionalQuery.EvaluatePlayerSector(frame.Player, in target) == primary.AlternateSide)
        {
            return primary.AlternateSide;
        }

        return primary.RequiredSide;
    }

    /// <summary>
    /// 构建忽略近战 3 码射程约束的 8 步前瞻近战身位计划（零堆分配）：
    /// 覆盖阵风→月光、士风→花车、明镜止水连续月光/花车（含明镜在途与即将开启预测）以及可无损重排分支。
    /// </summary>
    public MeleePositionalPlan EvaluatePositionalPlan(ICombatFrame frame, ICallbackContext? context)
    {
        if (!MeleePositionalQuery.CanEvaluateForPlan(frame, out var target, out var trueNorthActive, EnpiRange)
            || !TryLevel(frame, out var level)
            || level < GekkoLevel)
        {
            return MeleePositionalPlan.None;
        }

        _timeline.Refresh(timelineSource);
        var publishedAtMs = unchecked((int)frame.Header.SampledAtMs);
        var gauge = frame.JobGauge?.Samurai ?? default;
        var (circleHits, gokenHits) = NearbyTargets(frame);
        var withinMelee = FrameQuery.HitboxDistanceYalms(frame.Player, target) is <= MeleeRange;

        var planFlags = MeleePositionalPlanFlags.None;
        if (trueNorthActive)
            planFlags |= MeleePositionalPlanFlags.TrueNorthBuffActive;
        if (!withinMelee)
            planFlags |= MeleePositionalPlanFlags.RangeUnconstrainedForecast;

        var isAoePack = !frame.AoeDisabled
            && (circleHits >= 3
                || (gokenHits >= 3 && BitOperations.PopCount((uint)gauge.Sen) >= 2)
                || (!withinMelee && FrameQuery.CountNearTarget(frame, GokenRadius) >= 3));
        if (isAoePack)
            return MeleePositionalPlan.Create(target.ObjectId, publishedAtMs, planFlags, ReadOnlySpan<MeleePositionalStep>.Empty);

        var hasMeikyo = HasStatus(frame, MeikyoShisuiStatus);
        var isMeikyoPending = !hasMeikyo
            && OpenerAndManualRecoveryPolicy.AwaitingFollowUp(frame, MeikyoShisui, MeikyoGraceMs, MeikyoFinisherIds);
        var meikyoState = level >= MeikyoShisuiLevel ? FrameQuery.Action(frame, MeikyoShisui.Key) : null;
        var meikyoCharges = meikyoState?.CurrentCharges ?? 0;
        var meikyoMaxCharges = meikyoState?.MaximumCharges ?? (byte)(level >= EnhancedMeikyoShisuiLevel ? 2 : 1);
        var meikyoImminentAfterReset = !hasMeikyo
            && !isMeikyoPending
            && !frame.BurstDisabled
            && level >= MeikyoShisuiLevel
            && meikyoCharges >= 1
            && (meikyoCharges >= meikyoMaxCharges
                || (meikyoState?.NextChargeRemainingMs is > 0 and <= 7_500)
                || HasStatus(frame, OgiNamikiriReadyStatus)
                || HasStatus(frame, ZanshinReadyStatus)
                || FrameQuery.RecentlyUsedAction(frame, Ikishoten.Key, 15_000));
        var meikyoStacks = hasMeikyo
            ? Math.Max(1, StatusQuery.OwnedStacks(frame, frame.Player.ObjectId, MeikyoShisuiStatus))
            : isMeikyoPending ? 3 : 0;

        var burstCongested = meikyoStacks > 0
            || meikyoImminentAfterReset
            || HasStatus(frame, TendoStatus)
            || HasStatus(frame, OgiNamikiriReadyStatus)
            || HasStatus(frame, ZanshinReadyStatus)
            || FrameQuery.RecentlyUsedAction(frame, Ikishoten.Key, 15_000);
        if (burstCongested)
            planFlags |= MeleePositionalPlanFlags.BurstWeaveCongested;

        var gcdMs = MeleePositionalQuery.EffectiveGcdDurationMs(frame, 2_140);
        var etaMs = MeleePositionalQuery.NextGcdEtaMs(frame);
        var sen = gauge.Sen;
        var kaeshi = gauge.Kaeshi;
        var kaeshiSetsugekkaReady = kaeshi == SamuraiKaeshi.Setsugekka
            || HasStatus(frame, TsubameGaeshiReadyStatus)
            || HasStatus(frame, TendoKaeshiSetsugekkaReadyStatus);
        var ogiReady = level >= OgiNamikiriLevel && HasStatus(frame, OgiNamikiriReadyStatus);
        var lastCombo = CurrentCombo(frame);
        var fugetsuMs = level < JinpuLevel ? 40_000L : Remaining(frame, FugetsuStatus);
        var fukaMs = level < ShifuLevel ? 40_000L : Remaining(frame, FukaStatus);
        var hasHiganbana = level >= HiganbanaLevel
            && TargetQuery.IsBossOrHighEndTarget(frame, in target)
            && (FrameQuery.OwnedStatusRemaining(frame, target.ObjectId, HiganbanaStatus) ?? 0L) > 8_000L;

        Span<MeleePositionalStep> steps = stackalloc MeleePositionalStep[MeleePositionalPlan.MaxSteps];
        var count = 0;
        var castBeforeNext = false;

        // 若近战可达且非明镜在途，用纯意图前瞻（忽略 IsMoving）对齐首拍，避免走位微步导致居合/斩浪与身位技 60Hz 振荡及误交真北。
        var unconstrainedPrimaryId = 0u;
        if (withinMelee && !isMeikyoPending)
        {
            var predicted = ForecastGcd(frame, GcdEvalMode.ForecastUnconstrained, context, out _);
            if (predicted.Outcome == ResolverOutcome.Execute
                && predicted.Intent.Kind == ActionKind.Gcd
                && FrameQuery.Action(frame, predicted.Intent.ActionKey)?.ResolvedId is { } rid)
            {
                unconstrainedPrimaryId = rid;
            }
        }

        var branchReorderable = false;

        for (var i = 0; i < MeleePositionalPlan.MaxSteps; i++)
        {
            var stepEta = etaMs + i * gcdMs;
            if (i > 0)
            {
                if (fugetsuMs > 0)
                    fugetsuMs = Math.Max(0, fugetsuMs - gcdMs);
                if (fukaMs > 0)
                    fukaMs = Math.Max(0, fukaMs - gcdMs);
            }
            var baseStepFlags = MeleePositionalStepFlags.AllowsTrueNorth;
            if (castBeforeNext)
                baseStepFlags |= MeleePositionalStepFlags.CastBeforeGcd;
            if (burstCongested)
                baseStepFlags |= MeleePositionalStepFlags.WeaveCongested;
            castBeforeNext = false;

            if (i == 0 && unconstrainedPrimaryId != 0u)
            {
                if (IsCastGcdAction(unconstrainedPrimaryId))
                {
                    steps[count++] = CreateCastGcdStep(stepEta);
                    if (unconstrainedPrimaryId == OgiNamikiri.CanonicalId)
                    {
                        ogiReady = false;
                        kaeshi = SamuraiKaeshi.Namikiri;
                    }
                    else if (unconstrainedPrimaryId == Higanbana.CanonicalId)
                    {
                        sen = SamuraiSen.None;
                        hasHiganbana = true;
                        castBeforeNext = true;
                        if (meikyoStacks == 0 && meikyoImminentAfterReset && lastCombo == 0)
                        {
                            meikyoStacks = 3;
                            meikyoImminentAfterReset = false;
                        }
                    }
                    else
                    {
                        sen = SamuraiSen.None;
                        kaeshiSetsugekkaReady = level >= TsubameGaeshiLevel;
                        castBeforeNext = !kaeshiSetsugekkaReady;
                    }
                    continue;
                }

                var constrainedPos = JobActionPositional.Of(unconstrainedPrimaryId);
                if (constrainedPos is JobActionPositional.Rear or JobActionPositional.Flank)
                {
                    var canReorderNow = meikyoStacks > 0
                        && level >= KashaLevel
                        && (sen & SamuraiSen.Getsu) == 0
                        && (sen & SamuraiSen.Ka) == 0
                        && fugetsuMs > 12_000
                        && fukaMs > 12_000;
                    // 可无损重排的明镜首拍始终以规范化主身位发布（不吸收反馈重排结果），防止与全局规划器产生 60Hz 振荡。
                    var canonicalPos = canReorderNow
                        ? (fugetsuMs <= fukaMs ? JobActionPositional.Rear : JobActionPositional.Flank)
                        : constrainedPos;
                    var altSide = canReorderNow ? JobActionPositional.OppositePositionalSide(canonicalPos) : JobActionPositional.None;
                    if (canReorderNow)
                        planFlags |= MeleePositionalPlanFlags.HasReorderableCombo;

                    var sFlags = baseStepFlags | (meikyoStacks > 0 ? MeleePositionalStepFlags.BurstCritical : MeleePositionalStepFlags.Committed);
                    steps[count++] = new MeleePositionalStep(stepEta, canonicalPos, 50, altSide, 0, sFlags);
                    if (canonicalPos == JobActionPositional.Rear)
                    {
                        sen |= SamuraiSen.Getsu;
                        fugetsuMs = BuffDurationMs;
                    }
                    else
                    {
                        sen |= SamuraiSen.Ka;
                        fukaMs = BuffDurationMs;
                    }
                    lastCombo = 0;
                    if (meikyoStacks > 0)
                        meikyoStacks--;
                    continue;
                }
            }

            if (kaeshi == SamuraiKaeshi.Namikiri)
            {
                steps[count++] = new MeleePositionalStep(stepEta, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.None);
                kaeshi = SamuraiKaeshi.None;
                if (meikyoStacks == 0 && meikyoImminentAfterReset && lastCombo == 0 && BitOperations.PopCount((uint)sen) < 3)
                {
                    meikyoStacks = 3;
                    meikyoImminentAfterReset = false;
                }
                continue;
            }

            if (kaeshiSetsugekkaReady)
            {
                steps[count++] = new MeleePositionalStep(stepEta, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.None);
                kaeshiSetsugekkaReady = false;
                kaeshi = SamuraiKaeshi.None;
                if (meikyoStacks == 0 && meikyoImminentAfterReset && lastCombo == 0 && BitOperations.PopCount((uint)sen) < 3)
                {
                    meikyoStacks = 3;
                    meikyoImminentAfterReset = false;
                }
                continue;
            }

            if (ogiReady && fugetsuMs > 0 && fukaMs > 0)
            {
                steps[count++] = CreateCastGcdStep(stepEta);
                ogiReady = false;
                kaeshi = SamuraiKaeshi.Namikiri;
                continue;
            }

            var senCount = BitOperations.PopCount((uint)sen);
            if (senCount >= 3 && level >= MidareSetsugekkaLevel)
            {
                steps[count++] = CreateCastGcdStep(stepEta);
                sen = SamuraiSen.None;
                kaeshiSetsugekkaReady = level >= TsubameGaeshiLevel;
                castBeforeNext = !kaeshiSetsugekkaReady;
                continue;
            }

            if (senCount == 1 && !hasHiganbana && fugetsuMs > 0 && fukaMs > 0 && level >= HiganbanaLevel)
            {
                steps[count++] = CreateCastGcdStep(stepEta);
                sen = SamuraiSen.None;
                hasHiganbana = true;
                castBeforeNext = true;
                if (meikyoStacks == 0 && meikyoImminentAfterReset && lastCombo == 0)
                {
                    meikyoStacks = 3;
                    meikyoImminentAfterReset = false;
                }
                continue;
            }

            if (meikyoStacks > 0)
            {
                var missingGetsu = (sen & SamuraiSen.Getsu) == 0;
                var missingKa = (sen & SamuraiSen.Ka) == 0 && level >= KashaLevel;
                var canReorderMeikyo = missingGetsu && missingKa && fugetsuMs > 12_000 && fukaMs > 12_000;
                byte chosenSide = JobActionPositional.None;
                if (missingGetsu && missingKa)
                {
                    // 规范化发布：仅由双 buff 剩余时长决定默认主身位，交由宿主全局规划器统一裁决安全重排。
                    chosenSide = fugetsuMs <= fukaMs ? JobActionPositional.Rear : JobActionPositional.Flank;
                }
                else if (missingGetsu)
                {
                    chosenSide = JobActionPositional.Rear;
                }
                else if (missingKa)
                {
                    chosenSide = JobActionPositional.Flank;
                }

                if (chosenSide is JobActionPositional.Rear or JobActionPositional.Flank)
                {
                    var altSide = canReorderMeikyo ? JobActionPositional.OppositePositionalSide(chosenSide) : JobActionPositional.None;
                    if (canReorderMeikyo)
                        planFlags |= MeleePositionalPlanFlags.HasReorderableCombo;
                    steps[count++] = new MeleePositionalStep(stepEta, chosenSide, 50, altSide, 0, baseStepFlags | MeleePositionalStepFlags.BurstCritical);
                    if (chosenSide == JobActionPositional.Rear)
                    {
                        sen |= SamuraiSen.Getsu;
                        fugetsuMs = BuffDurationMs;
                    }
                    else
                    {
                        sen |= SamuraiSen.Ka;
                        fukaMs = BuffDurationMs;
                    }
                }
                else
                {
                    steps[count++] = new MeleePositionalStep(stepEta, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.None);
                    sen |= SamuraiSen.Setsu;
                }

                lastCombo = 0;
                meikyoStacks--;
                continue;
            }

            // 常规连击推演：3 段收尾（月光/花车） -> 2 段分歧（阵风/士风/雪风） -> 1 段起手（刃风/晓风）。
            if (lastCombo == Jinpu.CanonicalId)
            {
                var altSide = branchReorderable ? JobActionPositional.Flank : JobActionPositional.None;
                var sFlags = branchReorderable ? baseStepFlags : (baseStepFlags | MeleePositionalStepFlags.Committed);
                steps[count++] = new MeleePositionalStep(stepEta, JobActionPositional.Rear, 50, altSide, 0, sFlags);
                sen |= SamuraiSen.Getsu;
                fugetsuMs = BuffDurationMs;
                lastCombo = 0;
                branchReorderable = false;
                continue;
            }

            if (lastCombo == Shifu.CanonicalId && level >= KashaLevel)
            {
                var altSide = branchReorderable ? JobActionPositional.Rear : JobActionPositional.None;
                var sFlags = branchReorderable ? baseStepFlags : (baseStepFlags | MeleePositionalStepFlags.Committed);
                steps[count++] = new MeleePositionalStep(stepEta, JobActionPositional.Flank, 50, altSide, 0, sFlags);
                sen |= SamuraiSen.Ka;
                fukaMs = BuffDurationMs;
                lastCombo = 0;
                branchReorderable = false;
                continue;
            }

            if (lastCombo == Hakaze.CanonicalId || lastCombo == GyofuId)
            {
                var missingGetsu = (sen & SamuraiSen.Getsu) == 0;
                var missingKa = (sen & SamuraiSen.Ka) == 0 && level >= ShifuLevel;
                var canReorderBranch = missingGetsu && missingKa && fugetsuMs > 12_000 && fukaMs > 12_000;
                steps[count++] = new MeleePositionalStep(stepEta, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.None);
                branchReorderable = false;

                if (fugetsuMs <= 0)
                {
                    lastCombo = Jinpu.CanonicalId;
                    fugetsuMs = BuffDurationMs;
                }
                else if (fukaMs <= 0 && level >= ShifuLevel)
                {
                    lastCombo = Shifu.CanonicalId;
                    fukaMs = BuffDurationMs;
                }
                else if (senCount == 0 && !hasHiganbana && fugetsuMs > 12_000 && fukaMs > 12_000 && level >= YukikazeLevel)
                {
                    sen |= SamuraiSen.Setsu;
                    lastCombo = 0;
                }
                else if (missingGetsu && missingKa)
                {
                    var defaultSide = fugetsuMs <= fukaMs + 4_000 ? JobActionPositional.Rear : JobActionPositional.Flank;
                    if (canReorderBranch)
                    {
                        planFlags |= MeleePositionalPlanFlags.HasReorderableCombo;
                        branchReorderable = true;
                    }
                    lastCombo = defaultSide == JobActionPositional.Flank ? Shifu.CanonicalId : Jinpu.CanonicalId;
                }
                else if (missingGetsu)
                {
                    lastCombo = Jinpu.CanonicalId;
                }
                else if (missingKa)
                {
                    lastCombo = Shifu.CanonicalId;
                }
                else if ((sen & SamuraiSen.Setsu) == 0 && level >= YukikazeLevel)
                {
                    sen |= SamuraiSen.Setsu;
                    lastCombo = 0;
                }
                else
                {
                    lastCombo = fukaMs < fugetsuMs && level >= ShifuLevel ? Shifu.CanonicalId : Jinpu.CanonicalId;
                }
                continue;
            }

            steps[count++] = new MeleePositionalStep(stepEta, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.None);
            lastCombo = Hakaze.CanonicalId;
        }

        return MeleePositionalPlan.Create(target.ObjectId, publishedAtMs, planFlags, steps[..count]);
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
        Observe(frame, context);
        if (!ShouldHoldMeditateChannel(frame))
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
        Observe(frame, context);
        if (!ShouldHoldMeditateChannel(frame))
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

    /// <summary>
    /// B15b 自动默想实验的 idle oGCD 入口（Always / IdleOgcd 通道）：仅在无任何合法目标、已知停手窗口、
    /// 开关开启且至少有一跳有效收益时返回带 <c>OgcdWeavePolicy.AllowIdle</c> 的默想意图；默认关闭时恒为 NoDecision。
    /// </summary>
    public ResolverResult IdleOgcd(ICombatFrame frame, ICallbackContext? context, out string? matchedRuleId)
    {
        matchedRuleId = null;
        Observe(frame, context);
        if (frame.Encounter.InCombat != true
            || !_experiments.MeditateEnabled
            || !TryLevel(frame, out var level))
        {
            return ResolverResult.NoDecision;
        }

        if (frame.ExecutionWindow is not { CanSubmitOgcd: false, CanSubmitIdleOgcd: true })
            return ResolverResult.NoDecision;

        var ctx = CreateContext(frame, context, level, GcdEvalMode.Execute, isOgcd: true);
        if (_experiments.TryBuildAutoMeditate(in ctx, out var result, out _))
        {
            matchedRuleId = "sam.idle.meditate-experiment";
            return result;
        }

        return ResolverResult.NoDecision;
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
        if (!TryLevel(frame, out var level)
            || (frame.Encounter.InCombat != true && frame.ExecutionWindow.PrePullOpenMs is not > 0))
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

    /// <summary>
    /// v3 纯前瞻（<see cref="OutlookPlan"/>）：只读地预告下一发硬读条的起手提前量与真实读条时长，
    /// 不产生动作、不写 tracker/承诺/待生效状态、不建立任何冻结；未获选前的停步预告仅走此通道。
    /// 仅在普通战斗决策点、下一发为可证明合法且当前可启动的敌对目标读条战技时返回非空计划。
    /// </summary>
    public OutlookPlan BuildOutlook(ICombatFrame frame, in DecisionView view)
    {
        _ = view;
        if (SamuraiResidualOverride.IsActive
            || !TryLevel(frame, out var level)
            || frame.Encounter.InCombat != true
            || frame.ExecutionWindow.PrePullOpenMs is > 0
            || frame.Player.IsCasting == true)
        {
            return default;
        }

        // 引导中/刚起手默想、读条落地待结算期间，实际执行模态会挂起战斗 GCD，前瞻不得预告下一发。
        if (ShouldHoldMeditateChannel(frame))
            return default;
        var gauge = frame.JobGauge?.Samurai ?? default;
        if (IsPostCastPending(frame, in gauge))
            return default;

        // 纯前瞻回答“若此刻开始停步，下一发硬读条会是什么”：移动中的当前实测位移只阻止“立刻起读”，
        // 不阻止预告停步提前量；其余约束（停手/危险站位/读条预算/射程/资源）仍保持执行模态的保守口径。
        var result = EvaluateGcdCore(frame, context: null, GcdEvalMode.ForecastConstrained, out _, ignoreMeasuredMovement: true);
        if (result.Outcome != ResolverOutcome.Execute
            || result.Intent.Kind != ActionKind.Gcd
            || !IsHardcastGcdKey(result.Intent.ActionKey))
        {
            return default;
        }

        var key = result.Intent.ActionKey;
        // 只预告敌对当前目标读条：自身中心 AoE 五剑/天道五剑无法证明与当前目标一致，不预告。
        if (result.Intent.Target.Kind != ActionTargetKind.ObjectId
            || result.Intent.Target.Value == 0UL
            || frame.CurrentTarget.ObjectId is not { } currentTargetId
            || currentTargetId == 0UL
            || result.Intent.Target.Value != currentTargetId
            || !TargetQuery.TryAttackTarget(frame, out var target, out _, EnpiRange)
            || target.ObjectId != currentTargetId)
        {
            return default;
        }

        // 资源/解锁证据：与宿主预告校验一致；读条 GCD 允许在滚动 GCD 内预告，不要求此刻 IsUsable。
        var state = FrameQuery.Action(frame, key);
        if (state is not { Availability: Availability.Available, IsUnlocked: true, ResolvedId: { } resolvedId }
            || resolvedId == 0
            || state.Value.IsResourceSufficient == false)
        {
            return default;
        }

        var maxRange = key == OgiNamikiri.Key ? ConeRadius : IaijutsuRange;
        if (FrameQuery.HitboxDistanceYalms(frame.Player, target) is not { } distance || distance > maxRange)
            return default;

        var ctx = CreateContext(frame, null, level, GcdEvalMode.ForecastConstrained, isOgcd: false, ignoreMeasuredMovement: true);
        var castMs = ctx.EffectiveCastMs(key);
        if (castMs <= 0 || !ctx.CanStartHardcast(castMs))
            return default;

        var gcdRemaining = frame.ExecutionWindow.GcdRemainingMs ?? 0L;
        var startOffsetMs = (int)Math.Clamp(gcdRemaining, 0L, int.MaxValue);
        if (startOffsetMs > OutlookPlan.MaxHorizonMs)
            return default;

        var castIntMs = (int)Math.Min(castMs, int.MaxValue);
        var effectOffsetMs = (int)Math.Min(int.MaxValue, (long)startOffsetMs + castIntMs);
        var step = new PlannedGcdStep
        {
            ActionKey = key,
            Target = result.Intent.Target,
            StartOffsetMs = startOffsetMs,
            EffectOffsetMs = effectOffsetMs,
            CastTimeMs = castIntMs,
            PositionLockMs = 0,
            RangeYalms = maxRange,
        };
        return new OutlookPlan
        {
            HorizonMs = OutlookPlan.MaxHorizonMs,
            Gcd = PlannedGcdPlan.Create([step]),
        };
    }

    private ResolverResult EvaluateGcdCore(
        ICombatFrame frame,
        ICallbackContext? context,
        GcdEvalMode mode,
        out string? matchedRuleId,
        EntitySnapshot? aimedAt = null,
        bool ignoreMeasuredMovement = false)
    {
        if (!TryLevel(frame, out var level))
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        var ctx = CreateContext(frame, context, level, mode, isOgcd: false, aimedAt, ignoreMeasuredMovement);
        var result = SamuraiGcdRules.Evaluate(in ctx, out matchedRuleId);
        if (mode == GcdEvalMode.Execute && result.Outcome == ResolverOutcome.Execute)
            ObserveStationaryIaijutsuSkip(in ctx, result.Intent.ActionKey);
        return result;
    }

    // 构造读条 GCD（居合术/奥义斩浪）前瞻步骤并标记 IsCastGcd，避免宿主将其当作普通瞬发垫步抢跑或提前织入真北。
    private static MeleePositionalStep CreateCastGcdStep(int stepEta) =>
        new(stepEta, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.IsCastGcd);

    private static bool IsCastGcdAction(uint actionId) =>
        actionId == Higanbana.CanonicalId
        || actionId == TenkaGoken.CanonicalId
        || actionId == MidareSetsugekka.CanonicalId
        || actionId == TendoGoken.CanonicalId
        || actionId == TendoSetsugekka.CanonicalId
        || actionId == OgiNamikiri.CanonicalId;

    private static bool IsHardcastGcdKey(ActionCatalogKey key) =>
        key == Higanbana.Key
        || key == MidareSetsugekka.Key
        || key == TendoSetsugekka.Key
        || key == OgiNamikiri.Key;

    private static bool IsIaijutsuOrKaeshiOrOgiKey(ActionCatalogKey key) =>
        key == Higanbana.Key
        || key == TenkaGoken.Key
        || key == TendoGoken.Key
        || key == MidareSetsugekka.Key
        || key == TendoSetsugekka.Key
        || key == KaeshiGoken.Key
        || key == TendoKaeshiGoken.Key
        || key == KaeshiSetsugekka.Key
        || key == TendoKaeshiSetsugekka.Key
        || key == OgiNamikiri.Key
        || key == KaeshiNamikiri.Key;

    private void ObserveStationaryIaijutsuSkip(in SamuraiContext ctx, ActionCatalogKey chosenKey)
    {
        var frame = ctx.Frame;
        var eligibleTwoSenAoe = ctx.SenCount == 2 && ctx.UseAoeIaijutsu;
        var eligibleThreeSenSt = ctx.SenCount == 3 && ctx.MeleeReach && ctx.HasFugetsu;
        if (IsIaijutsuOrKaeshiOrOgiKey(chosenKey)
            || (!eligibleTwoSenAoe && !eligibleThreeSenSt)
            || ctx.HasAnyKaeshiReady
            || frame.Player.IsMoving == true
            || frame.Encounter.InCombat != true)
        {
            _stationaryIaijutsuSkipStreak = 0;
            _stationaryIaijutsuSkipCycle = long.MinValue;
            return;
        }

        var cycle = frame.ExecutionWindow.GcdCycle;
        if (cycle != _stationaryIaijutsuSkipCycle)
        {
            _stationaryIaijutsuSkipCycle = cycle;
            _stationaryIaijutsuSkipStreak++;
        }

        if (_stationaryIaijutsuSkipStreak < 2)
            return;

        var nowMs = frame.Header.SampledAtMs;
        if (_lastIaijutsuSkipLogAtMs != long.MinValue
            && nowMs >= _lastIaijutsuSkipLogAtMs
            && nowMs - _lastIaijutsuSkipLogAtMs < IaijutsuSkipLogPeriodMs)
        {
            return;
        }

        var log = logProvider?.Invoke();
        if (log is null)
            return;

        _lastIaijutsuSkipLogAtMs = nowMs;
        var maxCastText = frame.WorldHints.MaxCastTimeMs is { } maxCast ? maxCast.ToString() : "null";
        log.Warning(
            $"iaijutsu_skip streak={_stationaryIaijutsuSkipStreak} chosen={chosenKey.Value} sen={ctx.SenCount} tendo={ctx.HasTendo} cannotCast={ctx.CannotCastIaijutsu} holdCasts={frame.HoldCasts} isMoving={frame.Player.IsMoving == true} maxCastMs={maxCastText} tendoReady={Ready(frame, TendoGoken)} gokenReady={Ready(frame, TenkaGoken)} midareReady={Ready(frame, MidareSetsugekka)} tendoMidareReady={Ready(frame, TendoSetsugekka)} gokenHits={ctx.GokenHits}");
    }

    private SamuraiContext CreateContext(
        ICombatFrame frame,
        ICallbackContext? context,
        byte level,
        GcdEvalMode mode,
        bool isOgcd,
        EntitySnapshot? aimedAt = null,
        bool ignoreMeasuredMovement = false)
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
            isOgcd,
            ignoreMeasuredMovement);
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
        var fightRemainingMs = _timeline.FightRemainingMs(frame, timelineNowMs);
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

        var despawnMs = timeline is not null && target.DataId != 0 ? timeline.TargetDespawnMs(target.DataId, timelineNowMs) : null;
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

        var despawnMs = timeline is not null && target.DataId != 0 ? timeline.TargetDespawnMs(target.DataId, timelineNowMs) : null;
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
        if (ActionReadyQuery.TryReadyResolved(frame, state, action, frame.AoeDisabled, out var id, ignoreGcdRetryDeferral: forecast)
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
                pending += KenkiCostOf(in entry);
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

    private static int KenkiCostOf(in ExecutionHistoryEntry entry)
    {
        var id = entry.ActualId;
        if (id == Zanshin.CanonicalId)
            return ZanshinCost;
        if (id == Senei.CanonicalId || id == Guren.CanonicalId || id == Shinten.CanonicalId || id == Kyuten.CanonicalId)
            return SeneiGurenCost;
        if (id == Gyoten.CanonicalId || id == Yaten.CanonicalId)
            return GyotenCost;

        var key = entry.ActionKey;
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
