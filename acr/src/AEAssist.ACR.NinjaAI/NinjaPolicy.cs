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
internal sealed class NinjaPolicy
{
    internal const long ProcMarginMs = 250;
    internal const long BurstHoldWindowMs = 8_500;
    internal const long BurstHoldArriveThresholdMs = 1_500;
    private const long StationaryDotonThresholdMs = 1_500;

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

    private static readonly PartyBurstOptions BurstOptions = new(
        ExpectedBuffStartMs: 8_500,
        ReactiveBurstEndMs: 24_000,
        CarryHorizonMs: 15_000);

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
        _tracker.Reset();
        _trashMemo.Reset();
        _raidMemo.Reset();
        _selfHitsMemo.Reset();
        _targetAoeHitsMemo.Reset();
        _frogHitsMemo.Reset();
        _gcdForecastMemo.Reset();
    }

    /// <summary>按帧观测战斗状态与倒计时水遁追踪状态。</summary>
    public void Observe(ICombatFrame frame) => _tracker.Observe(frame);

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

        var ctx = new NinjaOgcdContext(
            this,
            frame,
            context,
            timeline: null,
            motion: null,
            level,
            target: null,
            isPull: true);
        return NinjaOgcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    /// <summary>通过共享身位原语与多模态前瞻缓存推导下一发 GCD 期望身位。</summary>
    internal byte EvaluateDesiredPositional(
        ICombatFrame frame,
        ICallbackContext? context,
        AcrTimelineView? timeline = null,
        MotionStateTracker? motion = null)
    {
        if (!MeleePositionalQuery.CanEvaluate(frame, TrueNorthStatus, out _))
            return JobActionPositional.None;

        var predicted = ForecastGcd(frame, context, timeline, motion, GcdEvalMode.ForecastConstrained, out _);
        return MeleePositionalQuery.FromPredictedGcd(frame, TrueNorthStatus, in predicted);
    }

    /// <summary>求值当前帧 GCD 动作。</summary>
    public ResolverResult Gcd(
        ICombatFrame frame,
        IResolverContext context,
        AcrTimelineView? timeline = null,
        MotionStateTracker? motion = null) =>
        Gcd(frame, context, timeline, out _, motion);

    /// <summary>求值当前帧 GCD 动作并输出命中规则标识，同时在规则求值外部提交结印意图。</summary>
    public ResolverResult Gcd(
        ICombatFrame frame,
        IResolverContext context,
        AcrTimelineView? timeline,
        out string? matchedRuleId,
        MotionStateTracker? motion = null)
    {
        Observe(frame);
        if (!TryLevel(frame, out var level))
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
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
        if (!TryLevel(frame, out var level) || frame.Encounter.InCombat != true)
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        // 结印或天地人期间严禁插入任何能力技，否则会立刻打断忍术或结印失败（变兔子）。
        if (HasStatus(frame, MudraStatus) || HasStatus(frame, TenChiJinStatus))
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        var target = AttackTarget(frame);
        var ctx = new NinjaOgcdContext(
            this,
            frame,
            context,
            timeline,
            motion,
            level,
            target,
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
        var countdownPull = SettingQuery.ReadBoolOrDefault(context, NinjaSettings.CountdownPull, true);
        var saveBurst = SettingQuery.ReadBoolOrDefault(context, NinjaSettings.DungeonSaveBurst, true);
        var extraFlags = (countdownPull ? 1UL : 0UL)
            | (saveBurst ? 2UL : 0UL)
            | (motion is not null ? 4UL : 0UL)
            | (timeline is not null ? 8UL : 0UL);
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

    private ResolverResult EvaluateGcdCore(
        ICombatFrame frame,
        ICallbackContext? context,
        AcrTimelineView? timeline,
        MotionStateTracker? motion,
        GcdEvalMode mode,
        out string? matchedRuleId)
    {
        if (!TryLevel(frame, out var level))
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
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
            mode);
        return NinjaGcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    internal DungeonPackMetrics MeasureTrashCached(ICombatFrame frame, EntitySnapshot target) =>
        FrameMemo.GetDungeonPack(ref _trashMemo, frame, in target);

    internal long ReadRaidBuffRemainingCached(ICombatFrame frame, ulong? targetObjectId) =>
        FrameMemo.GetRaidBuffRemainingMs(ref _raidMemo, frame, targetObjectId);

    internal int GetSelfHitsCached(ICombatFrame frame)
    {
        if (frame.AoeDisabled || frame.Player.PositionYalms is not { } position)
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

    internal PartyBurstWindow ReadPartyBurst(
        ICombatFrame frame,
        EntitySnapshot? target,
        AcrTimelineView? timeline,
        long timelineNowMs)
    {
        var inOwnBurst = HasOwnBurst(frame, target);
        return PartyBurstWindow.Read(
            frame,
            target,
            timeline,
            timelineNowMs,
            inOwnBurst,
            in BurstOptions,
            cachedRaidRemainingMs: ReadRaidBuffRemainingCached(frame, target?.ObjectId));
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

    internal static bool IsSettledForDoton(ICombatFrame frame, MotionStateTracker? motion) =>
        motion?.IsSettled(frame, StationaryDotonThresholdMs) ?? (frame.Player.IsMoving != true);

    internal static ResolverResult SelfOgcd(in ActionCatalogEntry action) =>
        IntentBuild.Ogcd(action.Key, target: ActionTarget.Self);

    internal static bool HasStatus(ICombatFrame frame, uint statusId) =>
        FrameQuery.Status(frame, frame.Player.ObjectId, statusId) is { RemainingMs: null or > 0 };

    internal static long Remaining(ICombatFrame frame, uint statusId) =>
        FrameQuery.Status(frame, frame.Player.ObjectId, statusId)?.RemainingMs ?? 0;

    internal static (byte Stacks, long RemainingMs) ReadRaiju(ICombatFrame frame)
    {
        var raiju = FrameQuery.Status(frame, frame.Player.ObjectId, RaijuReadyStatus);
        var stacks = raiju is { RemainingMs: null or > 0 } ? raiju.Value.Stacks ?? 1 : (byte)0;
        var remaining = raiju?.RemainingMs ?? 0;
        return (stacks, remaining);
    }

    internal static byte MudraStacks(ICombatFrame frame) =>
        FrameQuery.Status(frame, frame.Player.ObjectId, MudraStatus) is { RemainingMs: null or > 0 } mudra
            ? mudra.Stacks ?? 0
            : (byte)0;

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
