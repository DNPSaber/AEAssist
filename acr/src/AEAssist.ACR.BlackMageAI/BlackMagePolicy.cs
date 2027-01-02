using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.BlackMage.BlackMageActions;
using static AEAssist4.Jobs.BlackMage.BlackMageJobFacts;

namespace AEAssist.ACR.BlackMageAI;

/// <summary>单帧 4 人本小怪波次健康度缓存值。</summary>
internal readonly record struct BlackMagePackState(
    int AliveCombatEnemies,
    int PackAvgHpPercent,
    int TargetHpPercent,
    bool HasHealthyPack,
    bool PackDying);

/// <summary>国服 7.58 黑魔法师跨帧运行态、共享前瞻查询与 GCD/oGCD 入口调度。</summary>
internal sealed partial class BlackMagePolicy
{
    internal const byte BuffSwiftcast = 1 << 0;
    internal const byte BuffTriplecast = 1 << 1;
    internal const byte BuffLeyLines = 1 << 2;
    internal const byte BuffThunderhead = 1 << 3;
    internal const byte BuffFirestarter = 1 << 4;
    internal const int TriplecastStacksShift = 5;
    internal const byte TriplecastStacksMask = 0b0110_0000;
    internal const byte BuffCircleOfPower = 1 << 7;
    internal const long InstantExpirySafetyMarginMs = 150L;

    private readonly record struct AdviceEvalState(
        BlackMagePolicy Policy,
        ICallbackContext? Context,
        ActionKind Kind);

    private readonly record struct GcdEvalState(
        BlackMagePolicy Policy,
        ICallbackContext? Context,
        EntitySnapshot? AimedAt,
        int? CircleHits,
        bool IgnoreWorldMaxCastTime);

    private static readonly CandidateTargetEvaluator<AdviceEvalState> EvaluateAdviceCandidate =
        static (ICombatFrame frame, in EntitySnapshot candidate, in AdviceEvalState state, out string? matchedRuleId) =>
            state.Kind == ActionKind.Gcd
                ? state.Policy.PickGcd(
                    frame,
                    candidate,
                    circleHits: null,
                    GcdEvalMode.Execute,
                    state.Context,
                    ignoreWorldMaxCastTime: false,
                    out matchedRuleId)
                : state.Policy.PickOgcd(frame, candidate, circleHits: null, state.Context, out matchedRuleId);

    private static readonly GcdForecastEvaluator<GcdEvalState> EvaluateGcdForecast =
        static (ICombatFrame frame, GcdEvalMode mode, ulong _, in GcdEvalState state, out string? matchedRuleId) =>
            state.Policy.EvaluateGcdCore(
                frame,
                state.AimedAt,
                state.CircleHits,
                mode,
                state.Context,
                state.IgnoreWorldMaxCastTime,
                out matchedRuleId);

    private readonly ICombatTimeline? _timelineSource;
    private readonly ICasterMoveCommitmentChannel? _commitmentChannel;
    private readonly AcrTimelineView _timeline = new();
    private readonly BlackMageTracker _tracker = new();
    private readonly BlackMageExperimentState _experiments = new();
    private bool _hasObservedCircleOfPowerStatus;
    private FrameSliceMemo<EntitySnapshot, DungeonPackMetrics> _packMemo;
    private FrameSliceMemo<StatusSnapshot, long> _raidMemo;
    private FrameSliceMemo<StatusSnapshot, byte> _playerBuffMemo;
    private FrameSliceMemo<StatusSnapshot, long> _dotMemo;
    private FrameSliceMemo<EntitySnapshot, int> _circleHitsMemo;
    private FrameSliceMemo<EntitySnapshot, bool> _leyLinesPackMemo;
    private GcdForecastMemo _gcdForecastMemo;

    public BlackMagePolicy(ICombatTimeline? timelineSource = null)
        : this(timelineSource, null)
    {
    }

    public BlackMagePolicy(ICombatTimeline? timelineSource, ICasterMoveCommitmentChannel? commitmentChannel)
    {
        _timelineSource = timelineSource;
        _commitmentChannel = commitmentChannel;
    }

    /// <summary>暴露黑魔法师跨帧追踪器供命名命令写入零分配脚本租约。</summary>
    internal BlackMageTracker Tracker => _tracker;

    /// <summary>暴露最近一次发布的移动承诺供测试与调试读取。</summary>
    internal CasterMoveCommitment LatestCommitment => _tracker.LatestCommitment;

    /// <summary>是否已在本场战斗中观测到魔纹加速状态（738），供兼容旧纯旋转单测。</summary>
    internal bool HasObservedCircleOfPowerStatus => _hasObservedCircleOfPowerStatus;

    /// <summary>B15b 独立实验状态（双锚点黑魔纹）；默认关闭，不影响既有规则。</summary>
    internal BlackMageExperimentState Experiments => _experiments;

    /// <summary>重置跨帧运行态与单帧缓存。</summary>
    public void Reset()
    {
        _timeline.Reset();
        _tracker.Reset();
        _experiments.Reset();
        _commitmentChannel?.Clear();
        _hasObservedCircleOfPowerStatus = false;
        _packMemo.Reset();
        _raidMemo.Reset();
        _playerBuffMemo.Reset();
        _dotMemo.Reset();
        _circleHitsMemo.Reset();
        _leyLinesPackMemo.Reset();
        _gcdForecastMemo.Reset();
    }

    /// <summary>在每帧更新时观测战斗状态、咏唱回蓝事件、移动防抖、CVaR 预留、时间轴并发布移动承诺。</summary>
    public void Observe(ICombatFrame frame)
    {
        _timeline.Refresh(_timelineSource);
        var buffs = GetPlayerBuffMask(frame);
        var hasAttackTarget = TryAttackTarget(frame, null, out var target, out _);
        var dotRemainingMs = hasAttackTarget ? GetDotRemainingMs(frame, target.ObjectId) : 0;
        var inHighBuff = false;
        if (hasAttackTarget)
        {
            var level = frame.Player.Level ?? 0;
            var timelineNowMs = _tracker.TimelineNowMs(frame);
            var inOwnBurst = (buffs & BuffLeyLines) != 0 || FrameQuery.RecentlyUsedAction(frame, Amplifier.Key, 20_000);
            long? ampCd = level >= AmplifierLevel
                && FrameQuery.Action(frame, Amplifier.Key) is { IsUnlocked: true, CooldownRemainingMs: { } cd }
                    ? Math.Max(0L, cd)
                    : null;
            var cadence = _tracker.BurstCadenceSnapshot;
            inHighBuff = ReadBurstWindow(frame, in target, timelineNowMs, in cadence, inOwnBurst, ampCd).InActiveBurst;
        }

        _tracker.Observe(frame, hasAttackTarget, _timeline, buffs, dotRemainingMs, inHighBuff);
        _experiments.Observe(frame, buffs);
        var commitment = _tracker.LatestCommitment;
        if (commitment.IsValid)
            _commitmentChannel?.Publish(in commitment, frame.Header.SampledAtMs);
    }

    /// <summary>计算候选法术在指定 GCD 时长下的零成本可移动时长（秒，含 0.45s 滑步与读条后间隙）。</summary>
    internal static float FreeMoveSec(long castTimeMs, int gcdMs) =>
        BlackMageContext.ComputeFreeMoveSec(castTimeMs, gcdMs);

    /// <summary>计算候选法术在指定 GCD 时长下的零成本可移动距离（yalms）。</summary>
    internal static float FreeMoveYalms(long castTimeMs, int gcdMs) =>
        BlackMageContext.ComputeFreeMoveYalms(castTimeMs, gcdMs);

    /// <summary>判断非紧急位移是否可由当前候选法术的滑步 + 读条后间隙零成本覆盖。</summary>
    internal bool CanCoverNonUrgentMove(
        ICombatFrame frame,
        byte level,
        in BlackMageGauge gauge,
        ActionCatalogEntry spell,
        int gcdMs)
    {
        var mob = frame.WorldHints.CasterMobility;
        if (!mob.IsAvailable || mob.Regime == CasterMovementRegime.EmergencyBreak)
            return false;

        var buffs = GetPlayerBuffMask(frame);
        var instantReady = HasUsableInstantForNextGcd(frame, buffs);
        var firestarter = (buffs & BuffFirestarter) != 0;
        var thunderhead = (buffs & BuffThunderhead) != 0;
        var castMs = BlackMageContext.ResolveEffectiveCastTimeMs(
            frame, level, in gauge, spell, instantReady, firestarter, thunderhead);
        var freeSec = BlackMageContext.ComputeFreeMoveSec(castMs, gcdMs);
        var requiredSec = mob.RequiredMoveDurationMs > 0
            ? mob.RequiredMoveDurationMs * 0.001f
            : 0f;
        if (mob.RequiredMoveDistanceYalms > 0f)
            requiredSec = Math.Max(requiredSec, mob.RequiredMoveDistanceYalms / BlackMageContext.PlayerMoveSpeedYps);

        return requiredSec <= freeSec;
    }

    /// <summary>查询当前帧生效的非 Boss 小怪转火模式。</summary>
    internal BlmAddRetargetMode GetActiveAddRetargetMode(ICombatFrame frame) =>
        _tracker.GetActiveAddRetargetMode(frame.Header.SampledAtMs);

    /// <summary>评估脱战拉怪前的星灵移位/灵极魂维持决策。</summary>
    public ResolverResult Pull(ICombatFrame frame, ICallbackContext? context = null)
    {
        _timeline.Refresh(_timelineSource);
        var result = PickPull(frame, context);
        _tracker.TrackPostDecision(frame, in result);
        return result;
    }

    /// <summary>评估当前帧 GCD 动作。</summary>
    public ResolverResult Gcd(ICombatFrame frame, ICallbackContext? context = null) =>
        Gcd(frame, context, out _);

    /// <summary>评估当前帧 GCD 动作并输出命中的稳定规则标识。</summary>
    public ResolverResult Gcd(ICombatFrame frame, ICallbackContext? context, out string? matchedRuleId)
    {
        _timeline.Refresh(_timelineSource);
        var adviceState = new AdviceEvalState(this, context, ActionKind.Gcd);
        var result = AoeTargetingHelper.TryResolveAdvice(
                frame,
                AttackRange,
                in adviceState,
                EvaluateAdviceCandidate,
                out var suggested,
                out matchedRuleId)
            ? suggested
            : PickGcd(
                frame,
                aimedAt: null,
                circleHits: null,
                GcdEvalMode.Execute,
                context,
                ignoreWorldMaxCastTime: false,
                out matchedRuleId);
        _tracker.TrackPostDecision(frame, in result);
        PublishDecisionCommitment(frame);
        return result;
    }

    /// <summary>评估当前帧 oGCD 动作。</summary>
    public ResolverResult Ogcd(ICombatFrame frame, ICallbackContext? context = null) =>
        Ogcd(frame, context, out _);

    /// <summary>评估当前帧 oGCD 动作并输出命中的稳定规则标识。</summary>
    public ResolverResult Ogcd(ICombatFrame frame, ICallbackContext? context, out string? matchedRuleId)
    {
        _timeline.Refresh(_timelineSource);
        var adviceState = new AdviceEvalState(this, context, ActionKind.Ogcd);
        var result = AoeTargetingHelper.TryResolveAdvice(
                frame,
                AttackRange,
                in adviceState,
                EvaluateAdviceCandidate,
                out var suggested,
                out matchedRuleId)
            ? suggested
            : PickOgcd(frame, aimedAt: null, circleHits: null, context, out matchedRuleId);
        _tracker.TrackPostDecision(frame, in result, matchedRuleId);
        PublishDecisionCommitment(frame);
        return result;
    }

    /// <summary>在不可正常织入但允许空闲能力技时评估脱战/移动空闲 oGCD 动作。</summary>
    public ResolverResult IdleOgcd(ICombatFrame frame, ICallbackContext? context = null) =>
        IdleOgcd(frame, context, out _);

    /// <summary>在不可正常织入但允许空闲能力技时评估脱战/移动空闲 oGCD 动作并输出规则标识。</summary>
    public ResolverResult IdleOgcd(ICombatFrame frame, ICallbackContext? context, out string? matchedRuleId)
    {
        _timeline.Refresh(_timelineSource);
        var rawResult = PickOgcd(frame, aimedAt: null, circleHits: null, context, out var rawRuleId, idleOnly: true);
        var result = AcrResolverRouter.FilterIdleOgcd(in rawResult, rawRuleId, out matchedRuleId);
        _tracker.TrackPostDecision(frame, in result, matchedRuleId);
        PublishDecisionCommitment(frame);
        return result;
    }

    /// <summary>在 GCD 尾段排队窗内评估允许强插的群体星灵移位（避免玄冰/耀星后干等 GCD 归零）。</summary>
    public ResolverResult GcdTailOgcd(ICombatFrame frame, ICallbackContext? context, out string? matchedRuleId)
    {
        _timeline.Refresh(_timelineSource);
        if (!TryState(frame, out var level, out var gauge))
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        var snapshot = _tracker.CaptureSnapshot(frame);
        var ctx = new BlackMageContext(
            frame,
            context,
            this,
            _timeline,
            level,
            in gauge,
            GcdEvalMode.Execute,
            ignoreWorldMaxCastTime: false,
            isOgcd: true,
            aimedAt: null,
            circleHits: null,
            in snapshot);
        var result = BlackMageOgcdRules.EvaluateGcdTailTranspose(in ctx, out matchedRuleId);
        _tracker.TrackPostDecision(frame, in result, matchedRuleId);
        PublishDecisionCommitment(frame);
        return result;
    }

    private void PublishDecisionCommitment(ICombatFrame frame)
    {
        if (_commitmentChannel is null)
            return;
        var commitment = _tracker.LatestCommitment;
        if (!commitment.IsValid)
        {
            var buffs = GetPlayerBuffMask(frame);
            var hasTarget = TryAttackTarget(frame, null, out var target, out _);
            var dotRemainingMs = hasTarget ? GetDotRemainingMs(frame, target.ObjectId) : 0;
            commitment = _tracker.RefreshCommitment(frame, buffs, dotRemainingMs, hasTarget);
        }
        _commitmentChannel.Publish(in commitment, frame.Header.SampledAtMs);
    }

    /// <summary>路由 GCD 决策与目标前瞻评估至 <see cref="BlackMageGcdRules.Evaluate"/>。</summary>
    internal ResolverResult PickGcd(
        ICombatFrame frame,
        EntitySnapshot? aimedAt = null,
        int? circleHits = null,
        bool forecast = false,
        ICallbackContext? context = null,
        bool ignoreWorldMaxCastTime = false)
    {
        var mode = !forecast
            ? GcdEvalMode.Execute
            : (ignoreWorldMaxCastTime ? GcdEvalMode.ForecastUnconstrained : GcdEvalMode.ForecastConstrained);
        return mode == GcdEvalMode.Execute
            ? PickGcd(frame, aimedAt, circleHits, mode, context, ignoreWorldMaxCastTime, out _)
            : ForecastGcd(frame, aimedAt, circleHits, mode, context, ignoreWorldMaxCastTime, out _);
    }

    internal ResolverResult PickGcd(
        ICombatFrame frame,
        EntitySnapshot? aimedAt,
        int? circleHits,
        GcdEvalMode evalMode,
        ICallbackContext? context,
        bool ignoreWorldMaxCastTime,
        out string? matchedRuleId) =>
        evalMode == GcdEvalMode.Execute
            ? EvaluateGcdCore(frame, aimedAt, circleHits, evalMode, context, ignoreWorldMaxCastTime, out matchedRuleId)
            : ForecastGcd(frame, aimedAt, circleHits, evalMode, context, ignoreWorldMaxCastTime, out matchedRuleId);

    /// <summary>经 <see cref="GcdForecastMemo"/> 读取或求值指定前瞻模态的 GCD 决策（零堆分配）。</summary>
    internal ResolverResult ForecastGcd(
        ICombatFrame frame,
        EntitySnapshot? aimedAt,
        int? circleHits,
        GcdEvalMode evalMode,
        ICallbackContext? context,
        bool ignoreWorldMaxCastTime,
        out string? matchedRuleId)
    {
        var targetKey = aimedAt?.ObjectId ?? frame.CurrentTarget.ObjectId ?? 0UL;
        var ignoreCastFlag = ignoreWorldMaxCastTime ? 1UL : 0UL;
        var saveBurstFlag = !frame.DungeonSaveBurstDisabled ? 1UL : 0UL;
        var circleFlags = circleHits is { } hits
            ? (1UL << 2) | ((ulong)(uint)hits << 3)
            : 0UL;
        var extraFlags = ignoreCastFlag | (saveBurstFlag << 1) | circleFlags | ((ulong)BlackMageContext.ReadSettingFlags(context) << 35);
        var evalState = new GcdEvalState(this, context, aimedAt, circleHits, ignoreWorldMaxCastTime);
        return _gcdForecastMemo.GetOrEvaluate(
            frame,
            targetKey,
            evalMode,
            extraFlags,
            in evalState,
            EvaluateGcdForecast,
            out matchedRuleId);
    }

    private ResolverResult EvaluateGcdCore(
        ICombatFrame frame,
        EntitySnapshot? aimedAt,
        int? circleHits,
        GcdEvalMode evalMode,
        ICallbackContext? context,
        bool ignoreWorldMaxCastTime,
        out string? matchedRuleId)
    {
        if ((evalMode == GcdEvalMode.Execute && !frame.ExecutionWindow.CanSubmitGcd)
            || !TryState(frame, out var level, out var gauge))
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        var snapshot = _tracker.CaptureSnapshot(frame);
        var ctx = new BlackMageContext(
            frame,
            context,
            this,
            _timeline,
            level,
            in gauge,
            evalMode,
            ignoreWorldMaxCastTime,
            isOgcd: false,
            aimedAt,
            circleHits,
            in snapshot);
        return BlackMageGcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    /// <summary>路由 oGCD 决策与目标前瞻评估至 <see cref="BlackMageOgcdRules.Evaluate"/>。</summary>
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
        out string? matchedRuleId,
        bool idleOnly = false)
    {
        if (!TryState(frame, out var level, out var gauge))
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        var snapshot = _tracker.CaptureSnapshot(frame);
        var ctx = new BlackMageContext(
            frame,
            context,
            this,
            _timeline,
            level,
            in gauge,
            GcdEvalMode.Execute,
            ignoreWorldMaxCastTime: false,
            isOgcd: true,
            aimedAt,
            circleHits,
            in snapshot);
        return BlackMageOgcdRules.Evaluate(in ctx, out matchedRuleId, idleOnly);
    }

    private ResolverResult PickPull(ICombatFrame frame, ICallbackContext? context)
    {
        if (!TryState(frame, out var level, out var gauge)
            || frame.Encounter.InCombat == true
            || TargetSelection.PhaseOf(frame) == TargetSelectionPhase.Countdown
            || frame.Player.IsDead == true
            || frame.Encounter.IsBetweenAreas == true
            || frame.Encounter.DutyState == DutyState.Complete)
            return ResolverResult.NoDecision;

        if (gauge.InAstralFire)
        {
            if (gauge.AstralFireStacks == ElementStackCap && _tracker.IsFreshPrecombatFire(frame.Header.SampledAtMs))
                return ResolverResult.NoDecision;

            if ((level >= UmbralSoulLevel
                    || (level >= TransposeLevel && level < UmbralSoulLevel && frame.Player.CurrentMp < 9_000))
                && (frame.ExecutionWindow.CanSubmitOgcd || frame.ExecutionWindow.CanSubmitIdleOgcd)
                && Ready(frame, Transpose))
                return ResolverResult.Execute(IntentBuild.Ogcd(Transpose.Key, target: ActionTarget.Self).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });
        }

        if (gauge.InUmbralIce && level >= UmbralSoulLevel)
        {
            var snapshot = _tracker.CaptureSnapshot(frame);
            var effectiveMp = frame.Player.CurrentMp is { } rawMp
                ? Math.Min(MaxMp, rawMp + snapshot.GetPendingIceMpGain(frame, in gauge))
                : (uint?)null;
            var heartsPending = snapshot.IsIceHeartsPending(frame, in gauge);
            if ((gauge.UmbralIceStacks < ElementStackCap
                    || (level >= BlizzardIVLevel && gauge.UmbralHearts < UmbralHeartCap && !heartsPending)
                    || effectiveMp < MaxMp)
                && frame.ExecutionWindow.CanSubmitGcd
                && Ready(frame, UmbralSoul))
                return IntentBuild.Gcd(UmbralSoul.Key, ActionTarget.Self);
        }

        return ResolverResult.NoDecision;
    }

    internal AcrTimelineView RefreshTimeline()
    {
        _timeline.Refresh(_timelineSource);
        return _timeline;
    }

    internal byte GetPlayerBuffMask(ICombatFrame frame)
    {
        var playerId = frame.Player.ObjectId;
        if (_playerBuffMemo.TryGet(frame.Header, frame.Statuses, playerId, out var cached))
            return cached;

        byte mask = 0;
        var statuses = frame.Statuses.Span;
        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var status = ref statuses[i];
            if (status.TargetObjectId != playerId || status.SourceObjectId != playerId || !FrameQuery.IsStatusActive(in status))
                continue;

            switch (status.StatusId)
            {
                case SwiftcastStatus:
                    if (status.RemainingMs is <= 0)
                        break;
                    mask |= BuffSwiftcast;
                    break;
                case TriplecastStatus:
                {
                    if (status.RemainingMs is <= 0)
                        break;
                    var stacks = Math.Clamp((int)(status.Stacks ?? 1), 1, 3);
                    mask = (byte)((mask & ~TriplecastStacksMask) | BuffTriplecast | (stacks << TriplecastStacksShift));
                    break;
                }
                case LeyLinesStatus:
                    if (status.RemainingMs is <= 0)
                        break;
                    mask |= BuffLeyLines;
                    break;
                case CircleOfPowerStatus:
                    mask |= BuffCircleOfPower;
                    _hasObservedCircleOfPowerStatus = true;
                    break;
                case ThunderheadStatus:
                    mask |= BuffThunderhead;
                    break;
                case FirestarterStatus:
                    mask |= BuffFirestarter;
                    break;
            }
        }

        return _playerBuffMemo.Store(frame.Header, frame.Statuses, mask, playerId);
    }

    /// <summary>校验即刻/三连剩余时间是否足以覆盖当前 GCD 排队窗（及可选能力技动画锁）与安全余量，避免排队落地时过期导致硬读。</summary>
    internal static bool HasUsableInstantForNextGcd(ICombatFrame frame, byte playerBuffs, long minLeadMs = 0L)
    {
        if ((playerBuffs & (BuffSwiftcast | BuffTriplecast)) == 0)
            return false;

        var playerId = frame.Player.ObjectId;
        var minRemainingMs = Math.Max(minLeadMs, Math.Max(0L, frame.ExecutionWindow.GcdRemainingMs ?? 0L)) + InstantExpirySafetyMarginMs;
        var statuses = frame.Statuses.Span;
        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var status = ref statuses[i];
            if (status.TargetObjectId != playerId || status.SourceObjectId != playerId)
                continue;
            if (status.StatusId is SwiftcastStatus or TriplecastStatus
                && (status.RemainingMs is null || status.RemainingMs > minRemainingMs))
            {
                return true;
            }
        }

        return false;
    }

    internal long GetDotRemainingMs(ICombatFrame frame, ulong targetId)
    {
        var playerId = frame.Player.ObjectId;
        if (_dotMemo.TryGet(frame.Header, frame.Statuses, targetId, playerId, out var cached))
            return cached;

        long best = 0;
        var statuses = frame.Statuses.Span;
        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var status = ref statuses[i];
            if (status.TargetObjectId != targetId || status.SourceObjectId != playerId)
                continue;

            if (status.StatusId is HighThunderStatus or ThunderIIIStatus or ThunderStatus
                or HighThunderIIStatus or ThunderIVStatus or ThunderIIStatus
                && status.RemainingMs is { } left
                && left > best)
            {
                best = left;
            }
        }

        return _dotMemo.Store(frame.Header, frame.Statuses, best, targetId, playerId);
    }

    internal long GetMaxSingleTargetThunderRemainingInCircleMs(ICombatFrame frame, in EntitySnapshot target)
    {
        if (target.PositionYalms is not { } center)
            return 0;

        var playerId = frame.Player.ObjectId;
        var statuses = frame.Statuses.Span;
        var entities = frame.Entities.Span;
        long best = 0;
        var maxDistSq = SplashRadius * SplashRadius;

        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var status = ref statuses[i];
            if (status.SourceObjectId != playerId
                || status.StatusId is not (HighThunderStatus or ThunderIIIStatus or ThunderStatus)
                || status.RemainingMs is not { } left
                || left <= best)
            {
                continue;
            }

            if (status.TargetObjectId == target.ObjectId)
            {
                best = left;
                continue;
            }

            for (var j = 0; j < entities.Length; j++)
            {
                ref readonly var entity = ref entities[j];
                if (entity.ObjectId != status.TargetObjectId)
                    continue;
                if (entity.PositionYalms is { } pos
                    && System.Numerics.Vector3.DistanceSquared(center, pos) <= maxDistSq)
                {
                    best = left;
                }
                break;
            }
        }

        return best;
    }

    internal int GetCircleHits(ICombatFrame frame, in EntitySnapshot target, int? circleHitsInput)
    {
        if (frame.AoeDisabled)
            return 1;
        if (circleHitsInput is { } explicitHits)
            return explicitHits;

        var targetId = target.ObjectId;
        if (_circleHitsMemo.TryGet(frame.Header, frame.Entities, targetId, out var cached))
            return cached;

        var hits = TargetQuery.CountHostileInCircle(frame.Entities.Span, target.PositionYalms, SplashRadius);
        return _circleHitsMemo.Store(frame.Header, frame.Entities, hits, targetId);
    }

    // 只为道中放纹统计当前群攻能覆盖的参战怪，其他爆发和 DoT 仍使用整波指标。
    internal bool HasHealthyLeyLinesPack(ICombatFrame frame, in EntitySnapshot target)
    {
        if (target.PositionYalms is not { } center)
            return false;
        if (_leyLinesPackMemo.TryGet(frame.Header, frame.Entities, target.ObjectId, out var cached))
            return cached;

        var circle = new AoeCircle(center, SplashRadius);
        var count = 0;
        var hpSum = 0f;
        foreach (ref readonly var enemy in frame.Entities.Span)
        {
            if (!TargetQuery.CanBeHitByAoe(enemy)
                || (enemy.InCombat != true && enemy.ObjectId != target.ObjectId)
                || !circle.Contains(enemy))
                continue;

            // 与 DungeonTrashQuery.Measure 一致，未知血量按满血计。
            hpSum += enemy.CurrentHp is { } hp && enemy.MaxHp is > 0 and { } maxHp
                ? Math.Clamp((float)hp / maxHp * 100f, 0f, 100f)
                : 100f;
            count++;
        }

        var healthy = count >= 3 && hpSum / count >= 45f;
        return _leyLinesPackMemo.Store(frame.Header, frame.Entities, healthy, target.ObjectId);
    }

    private static readonly BurstWindowOptions BurstOptions = new(
        OpenerDelayMs: 9_000,
        AllowNullBossInHighEndDuty: true);

    internal long GetRaidBuffRemainingMs(ICombatFrame frame, ulong targetObjectId) =>
        FrameMemo.GetRaidBuffRemainingMs(ref _raidMemo, frame, targetObjectId, excludePlayerSource: true);

    internal BurstWindowSnapshot ReadBurstWindow(
        ICombatFrame frame,
        in EntitySnapshot target,
        long timelineNowMs,
        in SelfBurstCadenceSnapshot cadence,
        bool inOwnBurst,
        long? amplifierCdRemainingMs) =>
        BurstWindowSnapshot.Read(
            frame,
            target,
            _timeline,
            timelineNowMs,
            in cadence,
            inOwnBurst,
            amplifierCdRemainingMs,
            in BurstOptions,
            cachedRaidRemainingMs: GetRaidBuffRemainingMs(frame, target.ObjectId));

    internal BlackMagePackState GetDungeonPackState(
        ICombatFrame frame,
        in EntitySnapshot target,
        bool isDungeonTrash,
        bool saveBurst)
    {
        if (isDungeonTrash && saveBurst)
        {
            var metrics = FrameMemo.GetDungeonPack(ref _packMemo, frame, in target);
            var aliveCombatEnemies = metrics.AliveCombatEnemies;
            var packAvgHpPercent = (int)metrics.PackAvgHpPercent;
            var targetHpPercent = (int)metrics.TargetHpPercent;
            var hasHealthyPack = (aliveCombatEnemies >= 3 && packAvgHpPercent >= 35)
                || (aliveCombatEnemies >= 2 && packAvgHpPercent >= 55)
                || (aliveCombatEnemies == 1 && targetHpPercent >= 65);
            return new(aliveCombatEnemies, packAvgHpPercent, targetHpPercent, hasHealthyPack, !hasHealthyPack);
        }

        return new(1, 100, FrameQuery.HpPercent(target) ?? 100, true, false);
    }

    internal bool IsTimelineBurstHeld(long nowMs, long fightRemainingMs)
    {
        if (!_timeline.HasBurstWindows || _timeline.IsBurstAllowed(nowMs))
            return false;
        var nextIn = _timeline.NextAllowedBurstInMs(nowMs);
        return nextIn <= 35_000 && (fightRemainingMs == long.MaxValue || fightRemainingMs > nextIn + 10_000);
    }

    /// <summary>读取布尔设置项；未配置时返回默认值。</summary>
    internal static bool ReadBoolSetting(ICallbackContext? context, string key, bool fallback = true) =>
        SettingQuery.ReadBoolOrDefault(context, key, fallback);

    /// <summary>校验当前帧职业、等级与黑魔法师量谱是否可用。</summary>
    internal static bool TryState(ICombatFrame frame, out byte level, out BlackMageGauge gauge)
    {
        gauge = frame.JobGauge?.BlackMage ?? default;
        return RoutineGuard.TryActiveLevel(frame, JobId.BlackMage, MinLevel, MaxLevel, out level)
            && frame.JobGauge?.BlackMage is not null;
    }

    /// <summary>统一检查技能就绪、AoE 禁用与原生目标准入（可选前瞻 GCD 窗与显式退避目标）。</summary>
    internal static bool Ready(ICombatFrame frame, ActionCatalogEntry action, ulong? native = null, bool forecast = false,
        bool ignoreAoeDisabled = false, ulong? targetObjectId = null)
    {
        var state = FrameQuery.Action(frame, action.Key);
        var aoeDisabled = !ignoreAoeDisabled && frame.AoeDisabled;
        if (ActionReadyQuery.TryReadyResolved(
                frame,
                state,
                action,
                aoeDisabled,
                out var current,
                targetObjectId: targetObjectId,
                ignoreGcdRetryDeferral: forecast)
            && current == action.CanonicalId && ActionReadyQuery.AcceptsNativeTarget(state, native))
            return true;
        return forecast && ActionReadyQuery.TryReadyByResolved(state, action,
            Math.Max(0, frame.ExecutionWindow.GcdRemainingMs ?? 0), aoeDisabled, out var future, native)
            && future == action.CanonicalId;
    }

    internal static bool TryAttackTarget(ICombatFrame frame, EntitySnapshot? aimedAt, out EntitySnapshot target, out ulong? native)
    {
        if (aimedAt is not { } candidate)
        {
            if (!TargetQuery.TryAttackTarget(frame, out target, out native, AttackRange)
                || !TargetQuery.CanReach(frame, Blizzard.Key, target, AttackRange))
            {
                target = default;
                native = null;
                return false;
            }

            return true;
        }

        target = candidate;
        native = candidate.IsHostile == true ? null : candidate.ObjectId;
        return TargetQuery.CanReach(frame, Blizzard.Key, target, AttackRange);
    }

    internal static ActionCatalogEntry? ThunderFor(byte level, int hits)
    {
        if (hits >= 3 && level >= ThunderIILevel)
            return level >= HighThunderIILevel ? HighThunderII : level >= ThunderIVLevel ? ThunderIV : ThunderII;
        if (hits >= 2 && level >= ThunderIVLevel)
            return level >= HighThunderIILevel ? HighThunderII : ThunderIV;
        if (level >= HighThunderLevel)
            return HighThunder;
        if (level >= ThunderIIILevel)
            return ThunderIII;
        return level >= ThunderLevel ? Thunder : null;
    }

    internal static ActionCatalogEntry? PolyglotFor(byte level, bool cleave2, bool aoeDisabled = false)
    {
        if (aoeDisabled)
            return level >= XenoglossyLevel ? Xenoglossy : level >= FoulLevel ? Foul : null;
        if (cleave2 && level >= FoulLevel)
            return Foul;
        if (level >= XenoglossyLevel)
            return Xenoglossy;
        return level >= FoulLevel ? Foul : null;
    }
}
