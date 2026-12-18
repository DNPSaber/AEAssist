using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Pictomancer.PictomancerActions;
using static AEAssist4.Jobs.Pictomancer.PictomancerJobFacts;

namespace AEAssist.ACR.PictomancerAI;

/// <summary>绘灵法师跨帧运行态、时间轴视图与公共帧查询；决策细节委托给 GCD/oGCD 优先级规则表。</summary>
internal sealed class PictomancerPolicy(ICombatTimeline? timelineSource = null)
{
    internal const long CreatureReserveMs = 28_000;
    internal const long PortraitReserveMs = 48_000;
    internal const long MadeenReserveMs = 72_000;
    internal const long WeaponReserveMs = 16_000;
    internal const long PaletteReserveMs = 22_000;
    internal const long CometReserveMs = 28_000;
    internal const long OpeningWindowMs = 12_000;
    internal const long FightEndDumpMs = 12_000;
    internal const long DowntimeDumpMs = 4_500;
    internal const long UrgentProcMs = 4_500;
    internal const long TrashStarrySettledMs = 1_500;

    private readonly AcrTimelineView _timeline = new();
    private bool _inCombat;
    private long _combatStartSampledAtMs = long.MinValue;
    private BurstAnchorTracker _burstAnchor;
    private FrameSliceMemo<EntitySnapshot, DungeonPackMetrics> _packMemo;
    private FrameSliceMemo<StatusSnapshot, long> _raidMemo;
    private GcdForecastMemo _gcdMemo;

    private static readonly PartyBurstOptions BurstOptions = new(
        ExpectedBuffStartMs: 5_000,
        ExcludePlayerSource: true);

    private readonly ref struct AdviceEvalState(
        PictomancerPolicy policy,
        ICallbackContext? context,
        MotionStateTracker? motion = null)
    {
        public readonly PictomancerPolicy Policy = policy;
        public readonly ICallbackContext? Context = context;
        public readonly MotionStateTracker? Motion = motion;
    }

    private readonly ref struct GcdEvalState(
        PictomancerPolicy policy,
        byte level,
        PictomancerGauge gauge,
        EntitySnapshot? aimedAt,
        int? circleHits,
        ICallbackContext? context)
    {
        public readonly PictomancerPolicy Policy = policy;
        public readonly byte Level = level;
        public readonly PictomancerGauge Gauge = gauge;
        public readonly EntitySnapshot? AimedAt = aimedAt;
        public readonly int? CircleHits = circleHits;
        public readonly ICallbackContext? Context = context;
    }

    private static readonly CandidateTargetEvaluator<AdviceEvalState> GcdAdviceEvaluator = EvaluateGcdAdvice;
    private static readonly CandidateTargetEvaluator<AdviceEvalState> OgcdAdviceEvaluator = EvaluateOgcdAdvice;
    private static readonly GcdForecastEvaluator<GcdEvalState> GcdForecastEvaluator = EvaluateGcdForecast;

    internal AcrTimelineView Timeline => _timeline;

    public void Reset()
    {
        _timeline.Reset();
        _inCombat = false;
        _combatStartSampledAtMs = long.MinValue;
        _burstAnchor.Reset();
        _packMemo.Reset();
        _raidMemo.Reset();
        _gcdMemo.Reset();
    }

    public void Observe(ICombatFrame frame)
    {
        _timeline.Refresh(timelineSource);
        var inCombat = frame.Encounter.InCombat == true;
        if (inCombat && !_inCombat)
            _combatStartSampledAtMs = frame.Header.SampledAtMs;
        else if (!inCombat)
            _combatStartSampledAtMs = long.MinValue;
        _inCombat = inCombat;

        if (inCombat)
        {
            var hasTarget = TryAttackTarget(frame, null, out var target, out _);
            ulong? targetId = hasTarget ? target.ObjectId : frame.CurrentTarget.ObjectId;
            var hasPartyBuffer = RaidBuffQuery.HasPartyBuffer(frame);
            var raidBuffActive = RaidBuffQuery.ActiveRemainingMs(frame, targetId, excludePlayerSource: true) > 0;
            var starryActive = Remaining(frame, Starry) > 0;
            var medicated = Remaining(frame, BurstPotionGuard.MedicatedStatusId) > 0;
            var timelineNowMs = TimelineNowMs(frame);
            var timelineInAllowedBurst = _timeline.HasBurstWindows && _timeline.CurrentAllowedBurstEndMs(timelineNowMs) is not null;
            _burstAnchor.Observe(frame, raidBuffActive || starryActive || timelineInAllowedBurst || (!hasPartyBuffer && medicated));
        }
        else
        {
            _burstAnchor.Observe(frame, false);
        }
    }

    internal BurstRelativeClock ReadBurstClock(
        ICombatFrame frame,
        long timelineNowMs,
        long activeRaidRemainingMs,
        long? raidExpectedInMs,
        bool ownAnchorActive,
        long? ownCycleCooldownRemainingMs = null) =>
        _burstAnchor.Read(
            frame,
            _timeline,
            timelineNowMs,
            activeRaidRemainingMs,
            raidExpectedInMs,
            ownAnchorActive,
            ownCycleCooldownRemainingMs);

    internal PartyBurstWindow ReadPartyBurst(
        ICombatFrame frame,
        in EntitySnapshot target,
        long timelineNowMs,
        bool inOwnBurst,
        in BurstRelativeClock burstClock) =>
        PartyBurstWindow.Read(
            frame,
            target,
            _timeline,
            timelineNowMs,
            inOwnBurst,
            in BurstOptions,
            cachedRaidRemainingMs: GetRaidBuffRemainingMs(frame, target.ObjectId),
            burstClock: burstClock);

    public ResolverResult Gcd(ICombatFrame frame, ICallbackContext? context, out string? matchedRuleId)
    {
        var state = new AdviceEvalState(this, context);
        if (AoeTargetingHelper.TryResolveAdvice(
                frame,
                AttackRange,
                in state,
                GcdAdviceEvaluator,
                out var suggested,
                out matchedRuleId))
        {
            return suggested;
        }

        return PickGcd(frame, out matchedRuleId, context: context);
    }

    public ResolverResult Ogcd(ICombatFrame frame, ICallbackContext? context, MotionStateTracker? motion, out string? matchedRuleId)
    {
        var state = new AdviceEvalState(this, context, motion);
        if (AoeTargetingHelper.TryResolveAdvice(
                frame,
                AttackRange,
                in state,
                OgcdAdviceEvaluator,
                out var suggested,
                out matchedRuleId))
        {
            return suggested;
        }

        return PickOgcd(frame, out matchedRuleId, context: context, motion: motion);
    }

    public ResolverResult IdleOgcd(ICombatFrame frame, ICallbackContext? context, MotionStateTracker? motion, out string? matchedRuleId)
    {
        var result = PickOgcd(frame, out var rawRuleId, context: context, motion: motion);
        return AcrResolverRouter.FilterIdleOgcd(in result, rawRuleId, out matchedRuleId);
    }

    internal ResolverResult PickGcd(ICombatFrame frame, out string? matchedRuleId, EntitySnapshot? aimedAt = null,
        int? circleHits = null, bool forecast = false, ICallbackContext? context = null) =>
        PickGcd(
            frame,
            forecast ? GcdEvalMode.ForecastConstrained : GcdEvalMode.Execute,
            out matchedRuleId,
            aimedAt,
            circleHits,
            context);

    internal ResolverResult PickGcd(ICombatFrame frame, GcdEvalMode mode, out string? matchedRuleId,
        EntitySnapshot? aimedAt = null, int? circleHits = null, ICallbackContext? context = null)
    {
        if ((mode == GcdEvalMode.Execute && !frame.ExecutionWindow.CanSubmitGcd)
            || !TryState(frame, out var level, out var gauge))
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        if (mode == GcdEvalMode.Execute)
        {
            var ctx = PictomancerContext.ForGcd(
                frame, this, level, gauge, aimedAt, circleHits, mode, context);
            return PictomancerGcdRules.Evaluate(in ctx, out matchedRuleId);
        }

        var targetKey = aimedAt?.ObjectId ?? 0UL;
        var extraFlags = PackGcdMemoFlags(frame, aimedAt.HasValue, circleHits, context);
        var state = new GcdEvalState(this, level, gauge, aimedAt, circleHits, context);
        return _gcdMemo.GetOrEvaluate(
            frame,
            targetKey,
            mode,
            extraFlags,
            in state,
            GcdForecastEvaluator,
            out matchedRuleId);
    }

    internal ResolverResult PickOgcd(ICombatFrame frame, out string? matchedRuleId, EntitySnapshot? aimedAt = null,
        int? circleHits = null, ICallbackContext? context = null, MotionStateTracker? motion = null)
    {
        if (!TryState(frame, out var level, out var gauge) || frame.Encounter.InCombat != true
            || !TryAttackTarget(frame, aimedAt, out var target, out var native))
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        var ctx = PictomancerContext.ForOgcd(
            frame, this, motion, level, gauge, target, native, circleHits, context);
        return PictomancerOgcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    internal void RefreshTimeline() => _timeline.Refresh(timelineSource);

    internal static bool IsSettledForStarry(ICombatFrame frame, MotionStateTracker? motion) =>
        motion is not null
            ? motion.IsSettled(frame, TrashStarrySettledMs)
            : frame.Player.IsMoving != true;

    internal long TimelineNowMs(ICombatFrame frame)
    {
        if (frame.Encounter.InCombat != true)
            return 0;
        if (frame.Encounter.CombatElapsedMs is { } elapsed)
            return Math.Max(0, elapsed);
        return _combatStartSampledAtMs != long.MinValue
            ? Math.Max(0, frame.Header.SampledAtMs - _combatStartSampledAtMs)
            : 0;
    }

    internal bool IsTimelineBurstHeld(long nowMs, long fightRemainingMs)
    {
        if (!_timeline.HasBurstWindows || _timeline.IsBurstAllowed(nowMs))
            return false;
        var nextIn = _timeline.NextAllowedBurstInMs(nowMs);
        return nextIn <= 35_000 && (fightRemainingMs == long.MaxValue || fightRemainingMs > nextIn + 10_000);
    }

    internal long EffectiveStarryCooldown(long rawStarryCd, long nowMs, long fightRemainingMs)
    {
        if (!IsTimelineBurstHeld(nowMs, fightRemainingMs))
            return rawStarryCd;
        return Math.Max(rawStarryCd, _timeline.NextAllowedBurstInMs(nowMs));
    }

    internal DungeonPackMetrics MeasurePack(ICombatFrame frame, in EntitySnapshot target)
    {
        if (!DungeonTrashQuery.IsDungeonTrash(frame, in target))
            return new(false, 0, 100f, 100f);

        return FrameMemo.GetDungeonPack(ref _packMemo, frame, in target);
    }

    internal long GetRaidBuffRemainingMs(ICombatFrame frame, ulong targetObjectId) =>
        FrameMemo.GetRaidBuffRemainingMs(ref _raidMemo, frame, targetObjectId, excludePlayerSource: true);

    internal bool HasBurstAlignment(ICombatFrame frame) =>
        _timeline.HasBurstWindows || RaidBuffQuery.HasPartyBuffer(frame);

    internal static bool ReadBoolSetting(ICallbackContext? context, string key, bool fallback = true) =>
        SettingQuery.ReadBoolOrDefault(context, key, fallback);

    internal static bool HasAttackTarget(ICombatFrame frame) =>
        TryAttackTarget(frame, null, out _, out _);

    internal static bool TryState(ICombatFrame frame, out byte level, out PictomancerGauge gauge)
    {
        gauge = frame.JobGauge?.Pictomancer ?? default;
        return RoutineGuard.TryActiveLevel(frame, JobId.Pictomancer, MinLevel, MaxLevel, out level)
            && frame.JobGauge?.Pictomancer is not null;
    }

    internal static bool Ready(ICombatFrame frame, ActionCatalogEntry action, ulong? native = null, bool forecast = false)
    {
        var state = FrameQuery.Action(frame, action.Key);
        if (ActionReadyQuery.TryReadyResolved(state, action, frame.AoeDisabled, out var current)
            && current == action.CanonicalId && ActionReadyQuery.AcceptsNativeTarget(state, native))
            return true;
        return forecast && ActionReadyQuery.TryReadyByResolved(state, action,
            Math.Max(0, frame.ExecutionWindow.GcdRemainingMs ?? 0), frame.AoeDisabled, out var future, native)
            && future == action.CanonicalId;
    }

    internal static bool TryAttackTarget(ICombatFrame frame, EntitySnapshot? aimedAt, out EntitySnapshot target, out ulong? native)
    {
        if (aimedAt is not { } candidate)
        {
            if (!TargetQuery.TryAttackTarget(frame, out target, out native, AttackRange)
                || !TargetQuery.IsReachableOrUnknown(frame, Red.Key, target.ObjectId))
            {
                target = default;
                native = null;
                return false;
            }

            return true;
        }

        target = candidate;
        native = candidate.IsHostile == true ? null : candidate.ObjectId;
        return TargetQuery.CanReach(frame, Red.Key, target, AttackRange);
    }

    internal static int CircleHits(ICombatFrame frame, in EntitySnapshot target, int? circleHits) =>
        frame.AoeDisabled ? 1 : circleHits ?? TargetQuery.CountHostileInCircle(frame.Entities.Span, target.PositionYalms, SplashRadius);

    internal static ActionCatalogEntry? CreatureMotif(PictomancerGauge gauge, byte level)
    {
        if ((gauge.CanvasFlags & CreatureCanvas) != 0)
            return null;
        return NextCreature(gauge.CreatureFlags, level) switch
        {
            PictomancerCanvasFlags.Wing => WingMotif,
            PictomancerCanvasFlags.Claw => ClawMotif,
            PictomancerCanvasFlags.Maw => MawMotif,
            _ => PomMotif
        };
    }

    internal static ActionCatalogEntry? CreatureMuse(PictomancerCanvasFlags canvas) => (canvas & CreatureCanvas) switch
    {
        PictomancerCanvasFlags.Pom => PomMuse,
        PictomancerCanvasFlags.Wing => WingMuse,
        PictomancerCanvasFlags.Claw => ClawMuse,
        PictomancerCanvasFlags.Maw => MawMuse,
        _ => null
    };

    internal static ActionCatalogEntry NextCreatureMuse(PictomancerGauge gauge, byte level) =>
        NextCreature(gauge.CreatureFlags, level) switch
        {
            PictomancerCanvasFlags.Wing => WingMuse,
            PictomancerCanvasFlags.Claw => ClawMuse,
            PictomancerCanvasFlags.Maw => MawMuse,
            _ => PomMuse
        };

    internal static bool ShouldPaintCreature(ICombatFrame frame, PictomancerGauge gauge, byte level,
        long rawStarryCd, long starryCd, bool aoe, bool subtracting, bool isOpening)
    {
        if (isOpening && !frame.BurstDisabled && rawStarryCd == 0
            && CreatureMotif(gauge, level) == WingMotif)
            return true;
        var moon = NextCreatureMuse(gauge, level);
        var charges = FrameQuery.Action(frame, moon.Key);
        var creatureReserveMs = (long)Math.Round(PictomancerTuning.Active.CreatureReserveMs);
        return WillCap(frame, moon, MotifRecastMs + SubtractiveRecastMs + NormalRecastMs)
            || !frame.BurstDisabled && starryCd <= creatureReserveMs && charges?.CurrentCharges > 0
            || !subtracting && charges?.CurrentCharges >= (aoe ? 1 : 2);
    }

    internal static bool WillCap(ICombatFrame frame, ActionCatalogEntry muse, long withinMs) =>
        FrameQuery.Action(frame, muse.Key) is { CurrentCharges: { } current, MaximumCharges: { } maximum, NextChargeRemainingMs: var nextMs }
        && (current >= maximum || current == maximum - 1 && nextMs <= withinMs);

    internal static ActionCatalogEntry Color(ICombatFrame frame, byte level, bool aoe, bool subtracting)
    {
        var next = Math.Max(0, frame.ExecutionWindow.GcdRemainingMs ?? 0);
        if (level < 15)
            return level >= 5 && Remaining(frame, Hue) > next ? Green : Red;
        return (subtracting, aoe, Remaining(frame, HueTwo) > next, Remaining(frame, Hue) > next) switch
        {
            (false, false, true, _) => Blue,
            (false, false, _, true) => Green,
            (false, false, _, _) => Red,
            (false, true, true, _) => level >= AreaBlueLevel ? AreaBlue : Blue,
            (false, true, _, true) => level >= AreaGreenLevel ? AreaGreen : Green,
            (false, true, _, _) => level >= AreaRedLevel ? AreaRed : Red,
            (true, false, true, _) => Magenta,
            (true, false, _, true) => Yellow,
            (true, false, _, _) => Cyan,
            (true, true, true, _) => AreaMagenta,
            (true, true, _, true) => AreaYellow,
            _ => AreaCyan
        };
    }

    internal static ActionCatalogEntry? HammerSpell(ICombatFrame frame, byte level, long remaining, ulong? native, bool forecast)
    {
        if (remaining <= 0)
            return null;
        if (level >= HammerComboLevel)
        {
            if (forecast && FrameQuery.Status(frame, frame.Player.ObjectId, Hammer)?.Stacks is >= 1 and <= 3 and { } stacks)
            {
                var next = stacks switch { 1 => Polish, 2 => Brush, _ => Stamp };
                return Ready(frame, next, native, forecast: true) ? next : null;
            }
            if (Ready(frame, Polish, native))
                return Polish;
            if (Ready(frame, Brush, native))
                return Brush;
        }
        return Ready(frame, Stamp, native, forecast) ? Stamp : null;
    }

    internal static long Remaining(ICombatFrame frame, uint status) =>
        FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, status) ?? 0;

    // 国服减色混合与色调反转是无倒计时的状态，存在时剩余时间可以为 0。
    internal static bool HasStatus(ICombatFrame frame, uint status) =>
        FrameQuery.Status(frame, frame.Player.ObjectId, status) is { SourceObjectId: var source }
        && source == frame.Player.ObjectId;

    internal static long StarryCooldown(ICombatFrame frame) =>
        FrameQuery.Action(frame, StarryMuse.Key) is { IsUnlocked: true, CooldownRemainingMs: { } ms }
            ? ms : StarryRecastMs;

    internal static ResolverResult Paint(ActionCatalogEntry action) => IntentBuild.Gcd(action.Key, ActionTarget.Self);
    internal static ResolverResult Hit(ActionCatalogEntry action) => IntentBuild.Gcd(action.Key);
    internal static ResolverResult Ability(ActionCatalogEntry action, bool allowIdle = false) =>
        ResolverResult.Execute(IntentBuild.Ogcd(action.Key, target: ActionTarget.Self).Intent with { AllowIdleOgcd = allowIdle });
    internal static ResolverResult Strike(ActionCatalogEntry action) => IntentBuild.Ogcd(action.Key);

    private static ResolverResult EvaluateGcdAdvice(
        ICombatFrame frame,
        in EntitySnapshot candidate,
        in AdviceEvalState state,
        out string? matchedRuleId) =>
        state.Policy.PickGcd(frame, out matchedRuleId, candidate, context: state.Context);

    private static ResolverResult EvaluateOgcdAdvice(
        ICombatFrame frame,
        in EntitySnapshot candidate,
        in AdviceEvalState state,
        out string? matchedRuleId) =>
        state.Policy.PickOgcd(frame, out matchedRuleId, candidate, context: state.Context, motion: state.Motion);

    private static ResolverResult EvaluateGcdForecast(
        ICombatFrame frame,
        GcdEvalMode mode,
        ulong _,
        in GcdEvalState state,
        out string? matchedRuleId)
    {
        var ctx = PictomancerContext.ForGcd(
            frame,
            state.Policy,
            state.Level,
            state.Gauge,
            state.AimedAt,
            state.CircleHits,
            mode,
            state.Context);
        return PictomancerGcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    private static ulong PackGcdMemoFlags(
        ICombatFrame frame,
        bool hasAimedAt,
        int? circleHits,
        ICallbackContext? context)
    {
        var flags = (hasAimedAt ? 1UL : 0UL)
            | (frame.AoeDisabled ? 1UL << 1 : 0UL)
            | (frame.BurstDisabled ? 1UL << 2 : 0UL)
            | (frame.HoldCasts ? 1UL << 3 : 0UL)
            | (frame.IsProactiveAttack ? 1UL << 4 : 0UL)
            | (frame.Player.IsMoving == true ? 1UL << 5 : 0UL)
            | (frame.Encounter.InCombat == true ? 1UL << 6 : 0UL)
            | (SettingQuery.ReadBoolOrDefault(context, PictomancerSettings.DungeonSaveBurst, true) ? 1UL << 7 : 0UL)
            | (SettingQuery.ReadBoolOrDefault(context, PictomancerSettings.AutoPaint, true) ? 1UL << 8 : 0UL);
        var hits = circleHits.HasValue ? (ulong)Math.Clamp(circleHits.Value + 1, 1, 255) : 0UL;
        var gcdRem = (ulong)(uint)Math.Max(0, frame.ExecutionWindow.GcdRemainingMs ?? 0) & 0xFFFFFUL;
        return flags | (hits << 9) | (gcdRem << 17);
    }
}
