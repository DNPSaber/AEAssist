using System.Numerics;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using static AEAssist4.Jobs.Ninja.NinjaActions;
using static AEAssist4.Jobs.Ninja.NinjaJobFacts;

namespace AEAssist.ACR.NinjaAI;

/// <summary>
/// 忍者 7.58 跨帧状态与纯优先级调度入口：聚合单帧切片缓存、多模态前瞻缓存、
/// 身位提示查询及 GCD/oGCD 分层规则链求值（零堆分配）。
/// </summary>
internal sealed class NinjaPolicy(IOwnStatusControl? statusControl = null)
{
    private readonly IOwnStatusControl? _statusControl = statusControl;
    private NinjaCommands? _commands;
    private long _lastHideCancelAttemptMs = long.MinValue / 2;
    private bool _autoHidePending;
    private bool _autoHideObserved;
    private long _autoHideRequestedAtMs;

    /// <summary>绑定本会话的命名命令实例，用于补发结印期间被延迟的命令。</summary>
    internal void AttachCommands(NinjaCommands commands) => _commands = commands;

    internal const long ProcMarginMs = 250;
    internal const long BurstHoldWindowMs = 8_500;
    internal const long BurstHoldArriveThresholdMs = 600;
    internal const long MudraRollbackWindowMs = 900;
    internal const long TransitionGraceMs = 1_200;
    /// <summary>水遁预备提前量：在百雷铳/攻其不备真正可用前约 6 秒内铺设忍隐，避免 20 秒忍隐在等待窗口时过期。</summary>
    internal const long SuitonPrepLeadMs = 6_000;
    /// <summary>时间轴爆发窗外最多暂缓上限（20 秒）：仅在下一允许窗临近且非终战收尾时暂缓，避免窄窗或转阶段相位漂移导致整轮爆发空转。</summary>
    internal const long TimelineBurstHoldLimitMs = 20_000;
    private const long StationaryDotonThresholdMs = 1_500;

    private static readonly uint[] TenChiJinTerminalIds =
    [
        TcjHuton.CanonicalId,
        TcjDoton.CanonicalId,
        TcjSuiton.CanonicalId,
    ];

    private static readonly uint[] KassatsuFollowUpIds =
    [
        HyoshoRanryuId,
        GokaMekkyakuId,
        Ninjutsu.CanonicalId,
    ];

    private readonly ref struct GcdForecastState(
        NinjaPolicy policy,
        ICallbackContext? context,
        AcrTimelineView? timeline,
        MotionStateTracker? motion)
    {
        public readonly NinjaPolicy Policy = policy;
        public readonly ICallbackContext? Context = context;
        public readonly AcrTimelineView? Timeline = timeline;
        public readonly MotionStateTracker? Motion = motion;
    }

    private static readonly BurstWindowOptions BurstOptions = new(
        OpenerDelayMs: 8_500,
        SelfBurstDurationMs: 20_000,
        CarryHorizonMs: 15_000,
        ExcludePlayerSource: true,
        AllowNullBossInHighEndDuty: true,
        TimelineSettleDelayMs: 3_500,
        MinSettledWindowMs: 15_000);

    private static readonly GcdForecastEvaluator<GcdForecastState> GcdForecastEvaluator = EvaluateGcdForecast;

    private readonly NinjaTracker _tracker = new();
    private FrameSliceMemo<EntitySnapshot, DungeonPackMetrics> _trashMemo;
    private FrameSliceMemo<StatusSnapshot, long> _raidMemo;
    private FrameSliceMemo<EntitySnapshot, int> _selfHitsMemo;
    private FrameSliceMemo<EntitySnapshot, int> _targetAoeHitsMemo;
    private FrameSliceMemo<EntitySnapshot, int> _frogHitsMemo;
    private GcdForecastMemo _gcdForecastMemo;

    /// <summary>重置跨帧追踪态、单帧切片缓存与前瞻缓存。</summary>
    public void Reset()
    {
        _lastHideCancelAttemptMs = long.MinValue / 2;
        _autoHidePending = false;
        _autoHideObserved = false;
        _tracker.Reset();
        _trashMemo.Reset();
        _raidMemo.Reset();
        _selfHitsMemo.Reset();
        _targetAoeHitsMemo.Reset();
        _frogHitsMemo.Reset();
        _gcdForecastMemo.Reset();
    }

    /// <summary>按帧观测战斗状态、自身爆发节拍与倒计时水遁追踪状态。</summary>
    public void Observe(ICombatFrame frame, AcrTimelineView? timeline = null, ICallbackContext? context = null)
    {
        _tracker.Observe(frame, AttackTarget(frame));
        if (TryLevel(frame, out var level))
            TryCancelHideAfterRefresh(frame, context, level);
    }

    internal void PublishMobilityLease(ICombatFrame frame, ICallbackContext context, AcrTimelineView? timeline)
    {
        if (frame.Encounter.InCombat != true)
        {
            context.ClearMobilityLease();
            return;
        }

        var autoDamageDash = SettingQuery.ReadBoolOrDefault(context, NinjaSettings.AutoDamageDash, true);
        if (!autoDamageDash)
        {
            // 关闭自动突进时仅撤销月影雷兽牙（25777u），避免阻塞 Tier-0 缩地。
            AcrMobilityLeasePublisher.PublishBurstPoolOnlyRevoke(frame, context, reserveNow: true, actionId: 25777u);
            return;
        }

        var hasTarget = TargetQuery.TryAttackTarget(frame, out var targetEntity, out _);
        EntitySnapshot? target = hasTarget ? targetEntity : null;
        var snapshot = _tracker.CaptureSnapshot();
        var burst = ReadBurstWindow(frame, target, timeline, TimelineNowMs(frame), in snapshot);
        // 仅针对月影雷兽牙（25777u）发布租约，避免阻塞 Tier-0 缩地。
        AcrMobilityLeasePublisher.PublishDamagingGapCloserPolicy(
            frame,
            context,
            in burst,
            actionId: 25777u,
            minChargesToReserveOutsideBurst: 0,
            allowEarlyWhenCappedOrOutOfMelee: false);
    }

    /// <summary>求值脱战隐遁刷新忍术充能决策。</summary>
    public ResolverResult Pull(ICombatFrame frame, IResolverContext? context = null) =>
        Pull(frame, context, out _);

    /// <summary>求值脱战隐遁刷新忍术充能决策并输出命中规则标识。</summary>
    public ResolverResult Pull(ICombatFrame frame, ICallbackContext? context, out string? matchedRuleId)
    {
        if (!TryLevel(frame, out var level))
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        var snapshot = _tracker.CaptureSnapshot();
        var ctx = new NinjaOgcdContext(
            this,
            frame,
            context,
            timeline: null,
            motion: null,
            level,
            target: null,
            snapshot,
            isPull: true);
        var result = NinjaOgcdRules.Evaluate(in ctx, out matchedRuleId);
        if (matchedRuleId == "nin.ogcd.hide")
        {
            _autoHidePending = true;
            _autoHideObserved = false;
            _autoHideRequestedAtMs = frame.Header.SampledAtMs;
        }
        return result;
    }

    // 脱战隐遁刷满忍术充能后自动取消隐遁，避免移速惩罚残留。
    // 守卫与 OgcdHide 镜像：倒计时/开怪窗内不取消，保留隐遁供起手百雷铳/攻其不备；
    // 与自动隐遁共用同一开关，关闭自动隐遁时不干预玩家手动上的隐遁。
    private void TryCancelHideAfterRefresh(ICombatFrame frame, ICallbackContext? context, byte level)
    {
        if (!_autoHidePending)
            return;

        var hasHide = HasStatus(frame, HideStatus);
        if (hasHide)
            _autoHideObserved = true;

        // 旗标生命周期：请求超时未落地、已观测隐遁消失、死亡/切图/关开关/进战/倒计时/开怪窗/副本完成即清，
        // 避免残留旗标误杀之后的手动隐遁；倒计时与开怪窗保留隐遁供起手百雷铳/攻其不备。
        if (frame.Encounter.InCombat == true
            || TargetSelection.PhaseOf(frame) == TargetSelectionPhase.Countdown
            || frame.ExecutionWindow.PrePullOpenMs is > 0
            || frame.Encounter.IsBetweenAreas == true
            || frame.Encounter.DutyState == DutyState.Complete
            || frame.Player.IsDead == true
            || !SettingQuery.ReadBoolOrDefault(context, NinjaSettings.AutoHide, true)
            || (_autoHideObserved && !hasHide)
            || (!_autoHideObserved && frame.Header.SampledAtMs - _autoHideRequestedAtMs > 5_000))
        {
            _autoHidePending = false;
            _autoHideObserved = false;
            return;
        }

        if (_statusControl is null || level < HideLevel || level < TenLevel || !hasHide)
            return;

        var tenState = FrameQuery.Action(frame, Ten.Key);
        if (tenState is not { CurrentCharges: >= 2 })
            return;

        var nowMs = frame.Header.SampledAtMs;
        if (nowMs - _lastHideCancelAttemptMs < 1_000)
            return;

        _lastHideCancelAttemptMs = nowMs;
        if (_statusControl.CancelOwnStatus(HideStatus))
        {
            _autoHidePending = false;
            _autoHideObserved = false;
        }
    }

    /// <summary>通过共享身位原语与 4 步前瞻计划推导下一发 GCD/攻其不备期望身位（远离躲机制时不置空）。</summary>
    internal byte EvaluateDesiredPositional(
        ICombatFrame frame,
        ICallbackContext? context,
        AcrTimelineView? timeline = null,
        MotionStateTracker? motion = null)
    {
        var plan = EvaluatePositionalPlan(frame, context, timeline, motion);
        return plan.TrueNorthBuffActive ? JobActionPositional.None : plan.Primary.RequiredSide;
    }

    /// <summary>
    /// 构建忽略近战 3 码射程约束的 8 步前瞻忍者身位计划（零堆分配）：
    /// 覆盖旋风刃（背 60p）、强甲破点突（侧 60p）、92 级前攻其不备（背 100p）以及风缠 1–3 层可无损重排分支。
    /// </summary>
    internal MeleePositionalPlan EvaluatePositionalPlan(
        ICombatFrame frame,
        ICallbackContext? context,
        AcrTimelineView? timeline = null,
        MotionStateTracker? motion = null)
    {
        if (!MeleePositionalQuery.CanEvaluateForPlan(frame, out var target, out var trueNorthActive, RangedReach)
            || !TryLevel(frame, out var level)
            || level < TrickAttackLevel)
        {
            return MeleePositionalPlan.None;
        }

        var publishedAtMs = unchecked((int)frame.Header.SampledAtMs);
        var withinMelee = FrameQuery.HitboxDistanceYalms(frame.Player, target) is <= MeleeRange;

        var planFlags = MeleePositionalPlanFlags.None;
        if (trueNorthActive)
            planFlags |= MeleePositionalPlanFlags.TrueNorthBuffActive;
        if (!withinMelee)
            planFlags |= MeleePositionalPlanFlags.RangeUnconstrainedForecast;

        var selfHits = GetSelfHitsCached(frame);
        var areaThreshold = level >= 94 && !HasStatus(frame, DotonStatus) ? 4 : 3;
        if (!frame.AoeDisabled && selfHits >= areaThreshold)
            return MeleePositionalPlan.Create(target.ObjectId, publishedAtMs, planFlags, ReadOnlySpan<MeleePositionalStep>.Empty);

        var tracker = _tracker.CaptureSnapshot();
        var timelineNowMs = tracker.TimelineNowMs(frame);
        var burstClock = ReadBurstWindow(frame, target, timeline, timelineNowMs, in tracker);
        var inBurst = HasOwnBurst(frame, target) || burstClock.RemainingMs > ProcMarginMs;
        if (inBurst)
            planFlags |= MeleePositionalPlanFlags.BurstWeaveCongested;

        var gcdMs = MeleePositionalQuery.EffectiveGcdDurationMs(frame, (int)HastedGcdRecastMs);
        var etaMs = MeleePositionalQuery.NextGcdEtaMs(frame);
        var kazematoi = frame.JobGauge?.Ninja?.Kazematoi ?? 0;
        var combo = CurrentCombo(frame);
        var tcjActive = HasStatus(frame, TenChiJinStatus) || IsTenChiJinPending(frame);
        var mudraActive = IsMudraActiveOrPending(frame);
        var mudraOrTcjLocked = tcjActive || mudraActive;
        var fightRemainingMs = timeline?.FightRemainingMs(timelineNowMs) ?? long.MaxValue;

        Span<MeleePositionalStep> steps = stackalloc MeleePositionalStep[MeleePositionalPlan.MaxSteps];
        var count = 0;

        // 92 级前攻其不备（Trick Attack）具有背面 100 威力身位惩罚；当水遁已就位且攻其不备即将开启时优先标记背面。
        var trickAttackImminent = level is >= TrickAttackLevel and < KunaisBaneLevel
            && !mudraOrTcjLocked
            && (HasStatus(frame, ShadowWalkerStatus) || HasStatus(frame, HideStatus))
            && FrameQuery.Action(frame, TrickAttack.Key) is { IsUnlocked: true, CooldownRemainingMs: <= 2_200 };
        if (trickAttackImminent)
        {
            var taFlags = MeleePositionalStepFlags.BurstCritical | MeleePositionalStepFlags.AllowsTrueNorth | MeleePositionalStepFlags.WeaveCongested;
            steps[count++] = new MeleePositionalStep(etaMs, JobActionPositional.Rear, 100, 0, 0, taFlags);
        }

        // 近战可达且非结印/天地人锁定时，先与受限前瞻对齐首拍。
        var constrainedPrimaryId = 0u;
        if (withinMelee && !mudraOrTcjLocked && count == 0)
        {
            var predicted = ForecastGcd(frame, context, timeline, motion, GcdEvalMode.ForecastConstrained, out _);
            if (predicted.Outcome == ResolverOutcome.Execute
                && predicted.Intent.Kind == ActionKind.Gcd
                && FrameQuery.Action(frame, predicted.Intent.ActionKey)?.ResolvedId is { } rid)
            {
                constrainedPrimaryId = rid;
            }
        }

        // 推演当前未完成的天地人（每步 1.0s）与结印剩余步数，期间禁止输出身位避免机制侧走位打断天地人/结印。
        var simTcjSteps = 0;
        if (tcjActive)
        {
            if (HasStatus(frame, TenChiJinStatus))
            {
                var tcjSeals = PredictTenChiJinSeals(frame, out var tcjFinished);
                simTcjSteps = tcjFinished ? 0 : tcjSeals == 0 ? 3 : tcjSeals is >= 1 and <= 3 ? 2 : 1;
            }
            else
            {
                simTcjSteps = 3;
            }
        }

        var simActiveMudraMs = 0;
        if (!tcjActive && mudraActive)
        {
            var mudraSeals = PredictMudraSeals(frame, out _, out _, out var hasPendingNinjutsu);
            if (!hasPendingNinjutsu)
            {
                simActiveMudraMs = mudraSeals == 0 ? 2_500
                    : mudraSeals is >= 1 and <= 3 ? 2_000
                    : 1_500;
            }
        }

        var simKassatsu = !mudraOrTcjLocked && (HasStatus(frame, KassatsuStatus) || IsKassatsuPending(frame));
        var simRaiju = (int)ReadRaiju(frame).Stacks;
        var kamaitachiRem = Remaining(frame, PhantomKamaitachiReadyStatus);
        var simKamaitachi = kamaitachiRem > 0
            && (inBurst
                || kamaitachiRem <= 2L * gcdMs + ProcMarginMs
                || EffectiveDowntimeInMs(frame, timeline, timelineNowMs, target.ObjectId != 0) <= 2L * gcdMs
                || fightRemainingMs <= 4L * gcdMs);

        var simCombo = combo;
        var simKazematoi = (int)kazematoi;
        var startSlot = count;
        var accumEta = etaMs;
        for (var i = startSlot; i < MeleePositionalPlan.MaxSteps; i++)
        {
            var baseFlags = MeleePositionalStepFlags.AllowsTrueNorth;
            if (inBurst)
                baseFlags |= MeleePositionalStepFlags.WeaveCongested;

            if (simTcjSteps > 0)
            {
                steps[count++] = new MeleePositionalStep(accumEta, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.None);
                accumEta += (int)TcjGcdRecastMs;
                simTcjSteps--;
                continue;
            }

            if (simActiveMudraMs > 0)
            {
                steps[count++] = new MeleePositionalStep(accumEta, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.None);
                accumEta += simActiveMudraMs;
                simActiveMudraMs = 0;
                continue;
            }

            if (i == 0 && constrainedPrimaryId != 0u)
            {
                var pos = JobActionPositional.Of(constrainedPrimaryId);
                if (pos is JobActionPositional.Rear or JobActionPositional.Flank)
                {
                    var canReorder = level >= ArmorCrushLevel && simKazematoi is >= 1 and <= 3;
                    var canonicalPos = pos;
                    if (canReorder && simCombo == GustSlash.CanonicalId)
                    {
                        // 风缠中段可重排时始终发布规范化主身位（不吸收反馈重排结果），避免闭环 60Hz 振荡。
                        var defaultNeedArmorCrush = simKazematoi == 0
                            || (simKazematoi == 1 && !inBurst && fightRemainingMs > 5L * gcdMs)
                            || (simKazematoi <= 2 && !inBurst && fightRemainingMs > 18_000);
                        canonicalPos = defaultNeedArmorCrush ? JobActionPositional.Flank : JobActionPositional.Rear;
                    }
                    var altSide = canReorder ? JobActionPositional.OppositePositionalSide(canonicalPos) : JobActionPositional.None;
                    if (canReorder)
                        planFlags |= MeleePositionalPlanFlags.HasReorderableCombo;
                    steps[count++] = new MeleePositionalStep(accumEta, canonicalPos, 60, altSide, 0, baseFlags | MeleePositionalStepFlags.Committed);
                    simKazematoi = canonicalPos == JobActionPositional.Flank ? Math.Min(KazematoiCap, simKazematoi + 2) : Math.Max(0, simKazematoi - 1);
                    simCombo = 0;
                    accumEta += gcdMs;
                    continue;
                }

                // 无身位首拍：仅真实基础连击起手/二段才推进 simCombo，结印/雷兽/镰鼬均保留当前连击进度，避免把双刃旋误推进为绝风触发虚假身位。
                steps[count++] = new MeleePositionalStep(accumEta, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.None);
                if (constrainedPrimaryId == SpinningEdge.CanonicalId)
                {
                    simCombo = SpinningEdge.CanonicalId;
                    accumEta += gcdMs;
                }
                else if (constrainedPrimaryId == GustSlash.CanonicalId)
                {
                    simCombo = GustSlash.CanonicalId;
                    accumEta += gcdMs;
                }
                else if (constrainedPrimaryId is 2259 or 18805 or 2261 or 18806 or 2263 or 18807)
                {
                    // 起印：2 印忍术约 2.5s（0.5+0.5+1.5），生杀予夺时清掉模拟生杀标志。
                    accumEta += 2_500;
                    simKassatsu = false;
                }
                else if (constrainedPrimaryId == FleetingRaiju.CanonicalId || constrainedPrimaryId == ForkedRaiju.CanonicalId)
                {
                    if (simRaiju > 0)
                        simRaiju--;
                    accumEta += gcdMs;
                }
                else if (constrainedPrimaryId == PhantomKamaitachi.CanonicalId)
                {
                    simKamaitachi = false;
                    accumEta += gcdMs;
                }
                else
                {
                    accumEta += gcdMs;
                }
                continue;
            }

            if (simKassatsu)
            {
                steps[count++] = new MeleePositionalStep(accumEta, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.None);
                accumEta += 2_500;
                simKassatsu = false;
                continue;
            }

            if (simRaiju > 0)
            {
                steps[count++] = new MeleePositionalStep(accumEta, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.None);
                accumEta += gcdMs;
                simRaiju--;
                continue;
            }

            if (simKamaitachi)
            {
                steps[count++] = new MeleePositionalStep(accumEta, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.None);
                accumEta += gcdMs;
                simKamaitachi = false;
                continue;
            }

            if (simCombo == GustSlash.CanonicalId && level >= AeolianEdgeLevel)
            {
                var defaultNeedArmorCrush = level >= ArmorCrushLevel
                    && (simKazematoi == 0
                        || (simKazematoi == 1 && !inBurst && fightRemainingMs > 5L * gcdMs)
                        || (simKazematoi <= 2 && !inBurst && fightRemainingMs > 18_000));
                var defaultSide = defaultNeedArmorCrush ? JobActionPositional.Flank : JobActionPositional.Rear;
                var canReorder = level >= ArmorCrushLevel && simKazematoi is >= 1 and <= 3;
                var altSide = canReorder ? JobActionPositional.OppositePositionalSide(defaultSide) : JobActionPositional.None;
                if (canReorder)
                    planFlags |= MeleePositionalPlanFlags.HasReorderableCombo;
                steps[count++] = new MeleePositionalStep(accumEta, defaultSide, 60, altSide, 0, baseFlags | MeleePositionalStepFlags.Committed);
                simKazematoi = defaultSide == JobActionPositional.Flank ? Math.Min(KazematoiCap, simKazematoi + 2) : Math.Max(0, simKazematoi - 1);
                simCombo = 0;
                accumEta += gcdMs;
            }
            else if (simCombo == SpinningEdge.CanonicalId && level >= GustSlashLevel)
            {
                steps[count++] = new MeleePositionalStep(accumEta, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.None);
                simCombo = GustSlash.CanonicalId;
                accumEta += gcdMs;
            }
            else
            {
                steps[count++] = new MeleePositionalStep(accumEta, JobActionPositional.None, 0, 0, 0, MeleePositionalStepFlags.None);
                simCombo = SpinningEdge.CanonicalId;
                accumEta += gcdMs;
            }
        }

        return MeleePositionalPlan.Create(target.ObjectId, publishedAtMs, planFlags, steps[..count]);
    }

    /// <summary>求值当前帧 GCD 动作。</summary>
    public ResolverResult Gcd(
        ICombatFrame frame,
        IResolverContext context,
        AcrTimelineView? timeline = null,
        MotionStateTracker? motion = null) =>
        Gcd(frame, context, timeline, out _, motion);

    private readonly ref struct AdviceEvalState(
        NinjaPolicy policy,
        ICallbackContext? context,
        AcrTimelineView? timeline,
        MotionStateTracker? motion)
    {
        public readonly NinjaPolicy Policy = policy;
        public readonly ICallbackContext? Context = context;
        public readonly AcrTimelineView? Timeline = timeline;
        public readonly MotionStateTracker? Motion = motion;
    }

    private static readonly CandidateTargetEvaluator<AdviceEvalState> GcdAdviceEvaluator =
        static (ICombatFrame frame, in EntitySnapshot candidate, in AdviceEvalState state, out string? ruleId) =>
            state.Policy.EvaluateGcdCore(frame, state.Context, state.Timeline, state.Motion, GcdEvalMode.Execute, out ruleId, candidate);

    private static readonly CandidateTargetEvaluator<AdviceEvalState> OgcdAdviceEvaluator =
        static (ICombatFrame frame, in EntitySnapshot candidate, in AdviceEvalState state, out string? ruleId) =>
            state.Policy.EvaluateOgcdCore(frame, state.Context, state.Timeline, state.Motion, candidate, out ruleId);

    private static readonly Func<ICombatFrame, EntitySnapshot, ActionCatalogKey, bool> AdviceCanAim =
        static (frame, candidate, key) => NinjaTargeting.CanAim(frame, in candidate, key);

    /// <summary>求值当前帧 GCD 动作并输出命中规则标识，同时在规则求值外部提交结印意图。</summary>
    public ResolverResult Gcd(
        ICombatFrame frame,
        IResolverContext context,
        AcrTimelineView? timeline,
        out string? matchedRuleId,
        MotionStateTracker? motion = null)
    {
        Observe(frame, timeline);
        if (!TryLevel(frame, out var level))
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        var adviceState = new AdviceEvalState(this, context, timeline, motion);
        if (AoeTargetingHelper.TryResolveAdvice(
                frame,
                25f,
                in adviceState,
                GcdAdviceEvaluator,
                out var suggested,
                out matchedRuleId,
                AdviceCanAim))
        {
            _tracker.CommitGcdDecision(frame, in suggested, MudraGoal.None);
            return suggested;
        }

        var target = AttackTarget(frame);
        var snapshot = _tracker.CaptureSnapshot();
        var ctx = new NinjaGcdContext(
            this,
            frame,
            context,
            timeline,
            motion,
            level,
            target,
            snapshot,
            GcdEvalMode.Execute);
        var result = NinjaGcdRules.Evaluate(in ctx, out matchedRuleId);
        var startedGoal = NinjaGcdRules.ResolveStartedMudraGoal(in ctx, matchedRuleId, in result);
        _tracker.CommitGcdDecision(frame, in result, startedGoal);
        return result;
    }

    /// <summary>求值当前帧 oGCD 动作。</summary>
    public ResolverResult Ogcd(
        ICombatFrame frame,
        IResolverContext context,
        AcrTimelineView? timeline = null,
        MotionStateTracker? motion = null) =>
        Ogcd(frame, context, timeline, out _, motion);

    /// <summary>求值当前帧 oGCD 动作并输出命中规则标识。</summary>
    public ResolverResult Ogcd(
        ICombatFrame frame,
        IResolverContext context,
        AcrTimelineView? timeline,
        out string? matchedRuleId,
        MotionStateTracker? motion = null)
    {
        // 结印或天地人（含本地派发/落地过渡期）期间严禁插入任何能力技，否则会立刻打断忍术或结印失败（变兔子）。
        if (IsMudraOrTcjLocked(frame))
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        // 结印/天地人期间被延迟的命名命令：解除后按原命令语义在第一个可提交窗口补发。
        if (_commands is not null && _commands.TryConsumeDeferred(frame, out var deferredIntent, out var deferredRuleId))
        {
            matchedRuleId = deferredRuleId;
            return ResolverResult.Execute(deferredIntent);
        }

        var adviceState = new AdviceEvalState(this, context, timeline, motion);
        if (AoeTargetingHelper.TryResolveAdvice(
                frame,
                25f,
                in adviceState,
                OgcdAdviceEvaluator,
                out var suggested,
                out matchedRuleId,
                AdviceCanAim))
        {
            return suggested;
        }

        return EvaluateOgcdCore(frame, context, timeline, motion, aimedAt: null, out matchedRuleId);
    }

    internal ResolverResult EvaluateOgcdCore(
        ICombatFrame frame,
        ICallbackContext? context,
        AcrTimelineView? timeline,
        MotionStateTracker? motion,
        EntitySnapshot? aimedAt,
        out string? matchedRuleId)
    {
        if (!TryLevel(frame, out var level) || frame.Encounter.InCombat != true || IsMudraOrTcjLocked(frame))
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        var target = aimedAt ?? AttackTarget(frame);
        var snapshot = _tracker.CaptureSnapshot();
        var ctx = new NinjaOgcdContext(
            this,
            frame,
            context,
            timeline,
            motion,
            level,
            target,
            snapshot,
            isPull: false);
        return NinjaOgcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    /// <summary>经 <see cref="GcdForecastMemo"/> 读取或求值指定前瞻模态的 GCD 决策（零堆分配）。</summary>
    internal ResolverResult ForecastGcd(
        ICombatFrame frame,
        ICallbackContext? context,
        AcrTimelineView? timeline,
        MotionStateTracker? motion,
        GcdEvalMode mode,
        out string? matchedRuleId)
    {
        var targetKey = frame.CurrentTarget.ObjectId ?? 0UL;
        var saveBurst = !frame.DungeonSaveBurstDisabled;
        var extraFlags = (saveBurst ? 2UL : 0UL)
            | (motion is not null ? 4UL : 0UL)
            | (timeline is not null ? 8UL : 0UL)
            | (frame.ExecutionWindow.PullWindowOpen ? 16UL : 0UL);
        var state = new GcdForecastState(this, context, timeline, motion);
        return _gcdForecastMemo.GetOrEvaluate(
            frame,
            targetKey,
            mode,
            extraFlags,
            in state,
            GcdForecastEvaluator,
            out matchedRuleId);
    }

    private static ResolverResult EvaluateGcdForecast(
        ICombatFrame frame,
        GcdEvalMode mode,
        ulong _,
        in GcdForecastState state,
        out string? matchedRuleId) =>
        state.Policy.EvaluateGcdCore(frame, state.Context, state.Timeline, state.Motion, mode, out matchedRuleId);

    internal ResolverResult EvaluateGcdCore(
        ICombatFrame frame,
        ICallbackContext? context,
        AcrTimelineView? timeline,
        MotionStateTracker? motion,
        GcdEvalMode mode,
        out string? matchedRuleId,
        EntitySnapshot? aimedAt = null)
    {
        if (!TryLevel(frame, out var level))
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        var target = aimedAt ?? AttackTarget(frame);
        var snapshot = _tracker.CaptureSnapshot();
        var ctx = new NinjaGcdContext(
            this,
            frame,
            context,
            timeline,
            motion,
            level,
            target,
            snapshot,
            mode);
        return NinjaGcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    internal DungeonPackMetrics MeasureTrashCached(ICombatFrame frame, EntitySnapshot target) =>
        FrameMemo.GetDungeonPack(ref _trashMemo, frame, in target);

    internal long ReadRaidBuffRemainingCached(ICombatFrame frame, ulong? targetObjectId) =>
        FrameMemo.GetRaidBuffRemainingMs(ref _raidMemo, frame, targetObjectId, excludePlayerSource: true);

    internal int GetSelfHitsCached(ICombatFrame frame) =>
        frame.AoeDisabled ? 0 : GetNearbyHostilesCached(frame);

    // 自身中心真实近敌数，不受 AoeDisabled 影响；与 GetSelfHitsCached 共用帧缓存。
    internal int GetNearbyHostilesCached(ICombatFrame frame)
    {
        if (frame.Player.PositionYalms is not { } position)
            return 0;

        var key1 = PackPositionXZ(position);
        var key2 = BitConverter.SingleToUInt32Bits(position.Y);
        if (_selfHitsMemo.TryGet(frame.Header, frame.Entities, key1, key2, out var cached))
            return cached;

        var hits = FrameQuery.CountHostileHits(frame, new AoeCircle(position, AoeCircleRadius));
        return _selfHitsMemo.Store(frame.Header, frame.Entities, hits, key1, key2);
    }

    internal int GetTargetAoeHitsCached(ICombatFrame frame, EntitySnapshot? target)
    {
        if (frame.AoeDisabled || target is not { PositionYalms: { } position } selected)
            return 0;

        var key1 = selected.ObjectId;
        var key2 = PackPositionXZ(position) ^ BitConverter.SingleToUInt32Bits(position.Y);
        if (_targetAoeHitsMemo.TryGet(frame.Header, frame.Entities, key1, key2, out var cached))
            return cached;

        var hits = TargetQuery.CountHostileInCircle(frame.Entities.Span, position, AoeCircleRadius);
        return _targetAoeHitsMemo.Store(frame.Header, frame.Entities, hits, key1, key2);
    }

    internal int GetFrogHitsCached(ICombatFrame frame, EntitySnapshot? target)
    {
        if (frame.AoeDisabled || target is not { PositionYalms: { } position } selected)
            return 0;

        var key1 = selected.ObjectId;
        var key2 = PackPositionXZ(position) ^ BitConverter.SingleToUInt32Bits(position.Y);
        if (_frogHitsMemo.TryGet(frame.Header, frame.Entities, key1, key2, out var cached))
            return cached;

        var hits = TargetQuery.CountHostileInCircle(frame.Entities.Span, position, HellfrogRadius);
        return _frogHitsMemo.Store(frame.Header, frame.Entities, hits, key1, key2);
    }

    internal bool HasOwnBurst(ICombatFrame frame, EntitySnapshot? target) =>
        HasTargetDebuff(frame, target, KunaisBaneDebuffStatus)
        || HasTargetDebuff(frame, target, TrickAttackDebuffStatus)
        || HasTargetDebuff(frame, target, DokumoriDebuffStatus);

    internal static bool HasOwn120Burst(ICombatFrame frame, EntitySnapshot? target) =>
        HasTargetDebuff(frame, target, DokumoriDebuffStatus)
        || HasTargetDebuff(frame, target, MugDebuffStatus);

    internal static long KunaiOrTrickRemaining(ICombatFrame frame, EntitySnapshot? target)
    {
        if (target is not { } enemy)
            return 0;

        var kunai = FrameQuery.OwnedStatusRemaining(frame, enemy.ObjectId, KunaisBaneDebuffStatus) ?? 0;
        var trick = FrameQuery.OwnedStatusRemaining(frame, enemy.ObjectId, TrickAttackDebuffStatus) ?? 0;
        return Math.Max(kunai, trick);
    }

    internal static bool IsTimelineBurstHeld(AcrTimelineView? timeline, long nowMs, long fightRemainingMs)
    {
        if (timeline is not { HasBurstWindows: true } || timeline.IsBurstAllowed(nowMs))
            return false;

        var nextIn = timeline.NextAllowedBurstInMs(nowMs);
        return nextIn <= TimelineBurstHoldLimitMs
            && (fightRemainingMs == long.MaxValue || fightRemainingMs > nextIn + 15_000);
    }

    internal static long EffectiveBurstWaitMs(
        AcrTimelineView? timeline,
        long nowMs,
        long actionCdMs,
        long fightRemainingMs = long.MaxValue)
    {
        if (!IsTimelineBurstHeld(timeline, nowMs, fightRemainingMs))
            return actionCdMs;

        return Math.Max(actionCdMs, timeline!.NextAllowedBurstInMs(nowMs));
    }

    internal BurstWindowSnapshot ReadBurstWindow(
        ICombatFrame frame,
        EntitySnapshot? target,
        AcrTimelineView? timeline,
        long timelineNowMs,
        in NinjaTrackerSnapshot tracker)
    {
        var mugState = FrameQuery.Action(frame, Mug.Key);
        long? ownCycleCd = mugState is { IsUnlocked: true, CooldownRemainingMs: >= 0 and < long.MaxValue and var cd }
            ? cd
            : null;
        return BurstWindowSnapshot.Read(
            frame,
            target,
            timeline,
            timelineNowMs,
            tracker.BurstCadence,
            HasOwn120Burst(frame, target),
            ownCycleCd,
            in BurstOptions,
            cachedRaidRemainingMs: ReadRaidBuffRemainingCached(frame, target?.ObjectId));
    }

    internal static long EffectiveDowntimeInMs(ICombatFrame frame, AcrTimelineView? timeline, long timelineNowMs, bool hasAttackableTarget = false)
    {
        if (timeline is not null)
            return timeline.EffectiveDowntimeInMs(frame.WorldHints, timelineNowMs, hasAttackableTarget);
        return frame.WorldHints is { IsAvailable: true, NextDowntimeInMs: >= 0 and var hintMs }
            ? hintMs
            : long.MaxValue;
    }

    internal static long TimelineNowMs(ICombatFrame frame) =>
        frame.Encounter.InCombat == true && frame.Encounter.CombatElapsedMs is { } elapsed
            ? Math.Max(0L, elapsed)
            : 0L;

    internal static long GcdDuration(ICombatFrame frame) =>
        frame.ExecutionWindow.GcdDurationMs is > 0 and { } ms ? ms : (long)HastedGcdRecastMs;

    internal static bool NearChargeCap(ActionStateSnapshot? action, long horizon) =>
        action is { CurrentCharges: { } charges, MaximumCharges: > 1 and { } max }
        && (charges >= max || charges == max - 1 && action.Value.NextChargeRemainingMs is > 0 and { } next && next <= horizon);

    internal static ResolverResult WeaponSkill(in ActionCatalogEntry action, ActionTarget hostile) =>
        IntentBuild.Gcd(action.Key, action.TargetCompatibility == ActionTargetCompatibility.Self ? ActionTarget.Self : hostile);

    internal static bool TryLevel(ICombatFrame frame, out byte level) =>
        RoutineGuard.TryActiveLevel(frame, JobId.Ninja, MinLevel, MaxLevel, out level);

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

    internal static bool ReadyOnTarget(ICombatFrame frame, in ActionCatalogEntry action, EntitySnapshot? target, bool withinRange, bool forecast = false) =>
        Ready(frame, action, forecast) && CanReach(frame, action, target, withinRange);

    internal static bool CanReach(ICombatFrame frame, in ActionCatalogEntry action, EntitySnapshot? target, bool withinRange) =>
        target is { } enemy
        && (enemy.IsHostile == true || FrameQuery.Action(frame, action.Key)?.NativeAcceptedTargetObjectId == enemy.ObjectId)
        && TargetQuery.CanReach(frame, action.Key, enemy.ObjectId, withinRange);

    internal static bool IsSettledForDoton(ICombatFrame frame, MotionStateTracker? motion) =>
        motion?.IsSettled(frame, StationaryDotonThresholdMs) ?? (frame.Player.IsMoving != true);

    internal static ResolverResult SelfOgcd(in ActionCatalogEntry action) =>
        IntentBuild.Ogcd(action.Key, target: ActionTarget.Self);

    internal static bool HasStatus(ICombatFrame frame, uint statusId) =>
        FrameQuery.HasPlayerStatus(in frame, statusId);

    internal static long Remaining(ICombatFrame frame, uint statusId) =>
        StatusQuery.RemainingMs(frame, statusId);

    internal static (byte Stacks, long RemainingMs) ReadRaiju(ICombatFrame frame) =>
        StatusQuery.TryGetActive(frame, frame.Player.ObjectId, RaijuReadyStatus, out var stacks, out var remaining)
            ? ((byte)Math.Clamp(stacks, 0, byte.MaxValue), remaining == long.MaxValue ? 0 : remaining)
            : ((byte)0, 0L);

    internal static byte MudraStacks(ICombatFrame frame) =>
        StatusQuery.TryGetActive(frame, frame.Player.ObjectId, MudraStatus, out var stacks, out _, defaultStacks: 0)
            ? (byte)Math.Clamp(stacks, 0, byte.MaxValue)
            : (byte)0;

    internal static uint CurrentCombo(ICombatFrame frame) =>
        OpenerAndManualRecoveryPolicy.ComboAction(frame,
            [SpinningEdge.CanonicalId, GustSlash.CanonicalId, DeathBlossom.CanonicalId,
                AeolianEdge.CanonicalId, ArmorCrush.CanonicalId, HakkeMujinsatsu.CanonicalId]);

    internal static bool HasPendingMudra(ICombatFrame frame)
    {
        PredictMudraSeals(frame, out _, out var hasPendingDispatch, out _);
        return hasPendingDispatch;
    }

    internal static bool IsMudraActiveOrPending(ICombatFrame frame) =>
        HasStatus(frame, MudraStatus) || HasPendingMudra(frame);

    internal static bool IsTenChiJinPending(ICombatFrame frame) =>
        !HasStatus(frame, TenChiJinStatus)
        && OpenerAndManualRecoveryPolicy.AwaitingFollowUp(frame, TenChiJin, TransitionGraceMs, TenChiJinTerminalIds);

    internal static bool IsTenChiJinActiveOrPending(ICombatFrame frame) =>
        HasStatus(frame, TenChiJinStatus) || IsTenChiJinPending(frame);

    internal static bool IsMudraOrTcjLocked(ICombatFrame frame) =>
        IsMudraActiveOrPending(frame) || IsTenChiJinActiveOrPending(frame);

    internal static bool IsKassatsuPending(ICombatFrame frame) =>
        !HasStatus(frame, KassatsuStatus)
        && OpenerAndManualRecoveryPolicy.AwaitingFollowUp(frame, Kassatsu, TransitionGraceMs, KassatsuFollowUpIds);

    /// <summary>检查自天地人开启以来是否已提交/确认终结技（水遁/土遁/风遁），用于区分正常收尾与走位早断。</summary>
    internal static bool WasTcjCompletedNormally(ICombatFrame frame, long tcjStartedAtMs)
    {
        var entries = frame.ExecutionHistory.Entries.Span;
        if (entries.IsEmpty)
            return false;

        var sinceMs = tcjStartedAtMs != long.MinValue
            ? tcjStartedAtMs - 500
            : frame.Header.SampledAtMs - 6_500;
        for (var i = entries.Length - 1; i >= 0; i--)
        {
            ref readonly var entry = ref entries[i];
            if (entry.OccurredAtMs < sinceMs)
                break;
            if (entry.State is ExecutionHistoryState.Submitted or ExecutionHistoryState.Confirmed
                && TryGetTcjStepKind(in entry) == 3)
            {
                return true;
            }
        }

        return false;
    }

    internal static int PendingSubmittedNinkiCost(ICombatFrame frame)
    {
        var entries = frame.ExecutionHistory.Entries.Span;
        if (entries.IsEmpty)
            return 0;

        var sinceMs = frame.Header.SampledAtMs - TransitionGraceMs;
        Span<AttemptId> seenAttempts = stackalloc AttemptId[16];
        var seenCount = 0;
        var pendingCost = 0;

        for (var i = entries.Length - 1; i >= 0; i--)
        {
            ref readonly var entry = ref entries[i];
            if (entry.OccurredAtMs < sinceMs)
                continue;
            if (entry.AttemptId != default && ContainsAttempt(seenAttempts[..seenCount], entry.AttemptId))
                continue;
            if (entry.AttemptId != default && seenCount < seenAttempts.Length)
                seenAttempts[seenCount++] = entry.AttemptId;

            if (entry.State == ExecutionHistoryState.Submitted && IsNinkiSpenderKey(entry.ActionKey))
                pendingCost += NinkiCost;
        }

        return pendingCost;
    }

    /// <summary>
    /// 结合本地派发（900ms 回滚窗）与真实结印状态推演当前已结手印编码，避免低帧/延迟下重复按印变兔子；零堆分配。
    /// </summary>
    internal static byte PredictMudraSeals(
        ICombatFrame frame,
        out byte realSeals,
        out bool hasPendingDispatch,
        out bool hasPendingNinjutsu)
    {
        var hasMudraStatus = HasStatus(frame, MudraStatus);
        realSeals = MudraStacks(frame);
        hasPendingDispatch = false;
        hasPendingNinjutsu = false;

        Span<byte> realCodes = stackalloc byte[3];
        var realCount = 0;
        if (hasMudraStatus && !TryDecodeMudraCodes(realSeals, realCodes, out realCount))
            return realSeals;

        var entries = frame.ExecutionHistory.Entries.Span;
        if (entries.IsEmpty)
            return realSeals;

        var sinceMs = frame.Header.SampledAtMs - MudraRollbackWindowMs;
        Span<AttemptId> seenAttempts = stackalloc AttemptId[16];
        Span<byte> histCodes = stackalloc byte[3];
        var seenCount = 0;
        var histCount = 0;

        for (var i = entries.Length - 1; i >= 0; i--)
        {
            ref readonly var entry = ref entries[i];
            if (entry.AttemptId != default && ContainsAttempt(seenAttempts[..seenCount], entry.AttemptId))
                continue;
            if (entry.AttemptId != default && seenCount < seenAttempts.Length)
                seenAttempts[seenCount++] = entry.AttemptId;

            if (entry.State is not (ExecutionHistoryState.Submitted or ExecutionHistoryState.Confirmed))
                continue;

            if (IsNinjutsuEntry(in entry))
            {
                if (hasMudraStatus && entry.OccurredAtMs >= sinceMs)
                    hasPendingNinjutsu = true;
                break;
            }

            if (OpenerAndManualRecoveryPolicy.Matches(in entry, TenChiJin) || TryGetTcjStepKind(in entry) != 0)
                break;

            if (entry.OccurredAtMs < sinceMs)
                continue;

            var code = TryGetMudraCode(in entry);
            if (code != 0 && histCount < histCodes.Length)
                histCodes[histCount++] = code;
        }

        if (histCount == 0)
            return realSeals;

        hasPendingDispatch = true;
        ReverseSpan(histCodes[..histCount]);

        var maxOverlap = Math.Min(realCount, histCount);
        var overlap = 0;
        for (var k = maxOverlap; k >= 1; k--)
        {
            var matched = true;
            for (var j = 0; j < k; j++)
            {
                if (realCodes[realCount - k + j] != histCodes[j])
                {
                    matched = false;
                    break;
                }
            }

            if (matched)
            {
                overlap = k;
                break;
            }
        }

        Span<byte> merged = stackalloc byte[3];
        var mergedCount = 0;
        for (var i = 0; i < realCount && mergedCount < 3; i++)
            merged[mergedCount++] = realCodes[i];
        for (var i = overlap; i < histCount && mergedCount < 3; i++)
            merged[mergedCount++] = histCodes[i];

        if (mergedCount == 0)
            return 0;
        if (mergedCount == 1)
            return merged[0];
        if (mergedCount == 2)
            return merged[0] == merged[1] ? (byte)255 : (byte)(merged[0] | (merged[1] << 2));
        if (merged[0] == merged[1] || merged[0] == merged[2] || merged[1] == merged[2])
            return 255;
        return (byte)(merged[0] | (merged[1] << 2) | (merged[2] << 4));
    }

    /// <summary>
    /// 结合本地派发（900ms 回滚窗）与真实天地人状态推演当前天地人手势进度；零堆分配。
    /// </summary>
    internal static byte PredictTenChiJinSeals(ICombatFrame frame, out bool isFinishedLocally)
    {
        isFinishedLocally = false;
        var realSeals = FrameQuery.Status(frame, frame.Player.ObjectId, TenChiJinStatus)?.Stacks ?? 0;
        var entries = frame.ExecutionHistory.Entries.Span;
        if (entries.IsEmpty)
            return realSeals;

        var sinceMs = frame.Header.SampledAtMs - MudraRollbackWindowMs;
        Span<AttemptId> seenAttempts = stackalloc AttemptId[16];
        var seenCount = 0;
        byte histStep1 = 0;
        byte histStep2 = 0;

        for (var i = entries.Length - 1; i >= 0; i--)
        {
            ref readonly var entry = ref entries[i];
            if (entry.AttemptId != default && ContainsAttempt(seenAttempts[..seenCount], entry.AttemptId))
                continue;
            if (entry.AttemptId != default && seenCount < seenAttempts.Length)
                seenAttempts[seenCount++] = entry.AttemptId;

            if (entry.State is not (ExecutionHistoryState.Submitted or ExecutionHistoryState.Confirmed))
                continue;

            if (OpenerAndManualRecoveryPolicy.Matches(in entry, TenChiJin) || IsNinjutsuEntry(in entry) || TryGetMudraCode(in entry) != 0)
                break;

            if (entry.OccurredAtMs < sinceMs)
                continue;

            var tcjKind = TryGetTcjStepKind(in entry);
            if (tcjKind == 3)
            {
                isFinishedLocally = true;
                return realSeals;
            }
            if (tcjKind == 2 && histStep2 == 0)
                histStep2 = TryGetTcjStepCode(in entry);
            else if (tcjKind == 1 && histStep1 == 0)
                histStep1 = TryGetTcjStepCode(in entry);
        }

        if (realSeals == 0)
        {
            if (histStep1 != 0 && histStep2 != 0)
                return (byte)(histStep1 | (histStep2 << 2));
            return histStep1 != 0 ? histStep1 : (byte)0;
        }

        if (realSeals is >= 1 and <= 3 && histStep2 != 0)
            return (byte)(realSeals | (histStep2 << 2));

        return realSeals;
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

    private static void ReverseSpan(Span<byte> span)
    {
        for (int i = 0, j = span.Length - 1; i < j; i++, j--)
            (span[i], span[j]) = (span[j], span[i]);
    }

    private static bool TryDecodeMudraCodes(byte seals, Span<byte> codes, out int count)
    {
        count = 0;
        if (seals is >= 1 and <= 3)
        {
            codes[0] = seals;
            count = 1;
            return true;
        }

        if (seals is >= 5 and <= 15)
        {
            var c1 = (byte)(seals & 3);
            var c2 = (byte)((seals >> 2) & 3);
            if (c1 == 0 || c2 == 0 || c1 == c2)
                return false;
            codes[0] = c1;
            codes[1] = c2;
            count = 2;
            return true;
        }

        if (seals is >= 21 and <= 63)
        {
            var c1 = (byte)(seals & 3);
            var c2 = (byte)((seals >> 2) & 3);
            var c3 = (byte)((seals >> 4) & 3);
            if (c1 == 0 || c2 == 0 || c3 == 0 || c1 == c2 || c1 == c3 || c2 == c3)
                return false;
            codes[0] = c1;
            codes[1] = c2;
            codes[2] = c3;
            count = 3;
            return true;
        }

        return false;
    }

    private static bool IsNinkiSpenderKey(ActionCatalogKey key) =>
        key == Bunshin.Key
        || key == Bhavacakra.Key
        || key == HellfrogMedium.Key
        || key == ZeshoMeppo.Key
        || key == DeathfrogMedium.Key;

    private static bool IsNinjutsuEntry(in ExecutionHistoryEntry entry) =>
        entry.ActionKey == Ninjutsu.Key
        || entry.ActualId is 2260 or FumaShurikenId or KatonId or RaitonId
            or HyotonId or HutonId or DotonId or SuitonId or GokaMekkyakuId or HyoshoRanryuId;

    private static byte TryGetMudraCode(in ExecutionHistoryEntry entry)
    {
        if (entry.ActionKey == Ten.Key || entry.ActualId is 2259 or 18805)
            return 1;
        if (entry.ActionKey == Chi.Key || entry.ActualId is 2261 or 18806)
            return 2;
        if (entry.ActionKey == Jin.Key || entry.ActualId is 2263 or 18807)
            return 3;
        return 0;
    }

    private static byte TryGetTcjStepKind(in ExecutionHistoryEntry entry)
    {
        if (entry.ActionKey == TcjFuma.Key || entry.ActionKey == TcjFumaChi.Key || entry.ActionKey == TcjFumaJin.Key
            || entry.ActualId is 18873 or 18874 or 18875)
            return 1;
        if (entry.ActionKey == TcjKaton.Key || entry.ActionKey == TcjRaiton.Key || entry.ActionKey == TcjHyoton.Key
            || entry.ActualId is 18876 or 18877 or 18878)
            return 2;
        if (entry.ActionKey == TcjHuton.Key || entry.ActionKey == TcjDoton.Key || entry.ActionKey == TcjSuiton.Key
            || entry.ActualId is 18879 or 18880 or 18881)
            return 3;
        return 0;
    }

    private static byte TryGetTcjStepCode(in ExecutionHistoryEntry entry)
    {
        if (entry.ActionKey == TcjFuma.Key || entry.ActualId == 18873
            || entry.ActionKey == TcjKaton.Key || entry.ActualId == 18876)
            return 1;
        if (entry.ActionKey == TcjFumaChi.Key || entry.ActualId == 18874
            || entry.ActionKey == TcjRaiton.Key || entry.ActualId == 18877)
            return 2;
        if (entry.ActionKey == TcjFumaJin.Key || entry.ActualId == 18875
            || entry.ActionKey == TcjHyoton.Key || entry.ActualId == 18878)
            return 3;
        return 0;
    }

    internal static long CooldownRemaining(ICombatFrame frame, in ActionCatalogEntry action) =>
        FrameQuery.Action(frame, action.Key)?.CooldownRemainingMs ?? long.MaxValue;

    private static bool HasTargetDebuff(ICombatFrame frame, EntitySnapshot? target, uint statusId) =>
        target is { } enemy
        && FrameQuery.OwnedStatusRemaining(frame, enemy.ObjectId, statusId) is > 0;

    private static EntitySnapshot? AttackTarget(ICombatFrame frame) =>
        TargetQuery.TryAttackTarget(frame, out var target, out _) ? target : null;

    private static ulong PackPositionXZ(Vector3 position) =>
        ((ulong)BitConverter.SingleToUInt32Bits(position.X) << 32) | BitConverter.SingleToUInt32Bits(position.Z);
}
