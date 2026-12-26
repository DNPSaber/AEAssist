using System.Numerics;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.BlueMage.BlueMageActions;
using static AEAssist4.Jobs.BlueMage.BlueMageJobFacts;

namespace AEAssist.ACR.BlueMageAI;

/// <summary>
/// 青魔法师 1–80 级 PvE 纯优先级循环：动态识别已装载的 24 格青魔法，
/// 协调月之笛 15 秒爆发窗口、蛮神能力技、穿甲散弹四连、怒发冲冠快照 DoT、治疗驱散与时间轴前瞻。
/// </summary>
internal sealed class BlueMagePolicy(ICombatTimeline? timelineSource = null)
{
    internal const long FightEndDumpMs = 12_000;
    internal const long DowntimeHoldBurstMs = 15_000;
    internal const long DowntimeDumpMs = 4_500;
    internal const long BreathRefreshMs = 6_000;
    internal const long SongOfTormentRefreshMs = 3_000;
    internal const long StatusLandGuardMs = 2_500;
    internal const long WaxingExitSafetyMs = 900;
    internal const long TargetExitSafetyMs = 200;
    private const float PreQueueMeleeRangeBufferYalms = 0.75f;

    private readonly struct AdviceState(BlueMagePolicy policy, ICallbackContext context)
    {
        public readonly BlueMagePolicy Policy = policy;
        public readonly ICallbackContext Context = context;
    }

    private readonly struct GcdEvalState(
        BlueMagePolicy policy,
        EntitySnapshot? aimedAt,
        int? circleHits,
        ICallbackContext? context)
    {
        public readonly BlueMagePolicy Policy = policy;
        public readonly EntitySnapshot? AimedAt = aimedAt;
        public readonly int? CircleHits = circleHits;
        public readonly ICallbackContext? Context = context;
    }

    private static readonly CandidateTargetEvaluator<AdviceState> GcdAdviceEvaluator =
        static (ICombatFrame frame, in EntitySnapshot candidate, in AdviceState state, out string? ruleId) =>
            state.Policy.PickGcd(frame, candidate, circleHits: null, GcdEvalMode.Execute, state.Context, out ruleId);

    private static readonly CandidateTargetEvaluator<AdviceState> OgcdAdviceEvaluator =
        static (ICombatFrame frame, in EntitySnapshot candidate, in AdviceState state, out string? ruleId) =>
            state.Policy.PickOgcd(frame, candidate, circleHits: null, state.Context, out ruleId);

    private static readonly GcdForecastEvaluator<GcdEvalState> EvaluateGcdUncached =
        static (ICombatFrame frame, GcdEvalMode mode, ulong _, in GcdEvalState state, out string? ruleId) =>
            state.Policy.EvaluateGcdCore(frame, state.AimedAt, state.CircleHits, mode, state.Context, out ruleId);

    private readonly AcrTimelineView _timeline = new();
    private readonly HealerPartySnapshot _party = new(HealRange);
    public BlueMageMitigation Mitigation { get; } = new();
    private bool _inCombat;
    private long _combatStartSampledAtMs = long.MinValue;
    private FrameSliceMemo<EntitySnapshot, DungeonPackMetrics> _packMemo;
    private FrameSliceMemo<StatusSnapshot, long> _raidMemo;
    private GcdForecastMemo _gcdForecastMemo;

    private long _forecastSampledAtMs = long.MinValue;
    private ulong _forecastSessionId;
    private long _forecastSamplerGen;
    private ReadOnlyMemory<StatusSnapshot> _forecastStatuses;
    private ReadOnlyMemory<EntitySnapshot> _forecastEntities;
    private ReadOnlyMemory<PartyMemberSnapshot> _forecastParty;
    private ICallbackContext? _forecastContext;
    private bool _forecastAoeDisabled;
    private bool _forecastBurstDisabled;
    private bool _forecastHoldCasts;
    private bool? _forecastPlayerMoving;
    private Vector3? _forecastPlayerPos;
    private uint? _forecastPlayerMp;
    private long? _forecastGcdRemainingMs;
    private bool? _forecastInCombat;
    private bool _forecastProactive;

    public void Reset()
    {
        _timeline.Reset();
        _party.Invalidate();
        Mitigation.Reset();
        _inCombat = false;
        _combatStartSampledAtMs = long.MinValue;
        _packMemo.Reset();
        _raidMemo.Reset();
        _gcdForecastMemo.Reset();
        _forecastSampledAtMs = long.MinValue;
        _forecastStatuses = default;
        _forecastEntities = default;
        _forecastParty = default;
        _forecastContext = null;
    }

    public void Observe(ICombatFrame frame)
    {
        _timeline.Refresh(timelineSource);
        var inCombat = frame.Encounter.InCombat == true;
        if (!inCombat || !frame.AutoMitigationEnabled || frame.Player.IsDead == true
            || frame.Encounter.DutyState == DutyState.Complete || frame.Encounter.IsBetweenAreas == true)
        {
            Mitigation.Reset();
        }

        if (inCombat && !_inCombat)
            _combatStartSampledAtMs = frame.Header.SampledAtMs;
        else if (!inCombat)
            _combatStartSampledAtMs = long.MinValue;
        _inCombat = inCombat;
    }

    internal void PublishMobilityLease(ICombatFrame frame, ICallbackContext context)
    {
        if (frame.Encounter.InCombat != true)
        {
            context.ClearMobilityLease();
            return;
        }

        var nowMs = TimelineNowMs(frame);
        var fightRemainingMs = FightRemainingMs(nowMs);
        var holdForTarget = TargetQuery.TryAttackTarget(frame, out var target, out _)
            && ShouldHoldBurst(frame, in target, context, fightRemainingMs);
        var reserveNow = frame.BurstDisabled || holdForTarget || IsTimelineBurstHeld(nowMs, fightRemainingMs);
        // 仅针对正义飞踢（18325u）发布租约，避免影响 Tier-1 绒绒织。
        AcrMobilityLeasePublisher.PublishBurstPoolOnlyRevoke(frame, context, reserveNow, actionId: 18325u);
    }

    public ResolverResult Pull(ICombatFrame frame, ICallbackContext? context = null) =>
        PickPull(frame, context);

    public ResolverResult Gcd(ICombatFrame frame, ICallbackContext context) =>
        Gcd(frame, context, out _);

    private static readonly Func<ICombatFrame, EntitySnapshot, ActionCatalogKey, bool> CanAimAdvice =
        static (frame, candidate, key) => BlueMageTargeting.CanAim(frame, in candidate, key);

    public ResolverResult Gcd(ICombatFrame frame, ICallbackContext context, out string? matchedRuleId)
    {
        var state = new AdviceState(this, context);
        return AoeTargetingHelper.TryResolveAdvice(frame, AttackRange, in state, GcdAdviceEvaluator, out var suggested, out matchedRuleId, CanAimAdvice)
            ? suggested
            : PickGcd(frame, aimedAt: null, circleHits: null, GcdEvalMode.Execute, context, out matchedRuleId);
    }

    public ResolverResult Ogcd(ICombatFrame frame, ICallbackContext context) =>
        Ogcd(frame, context, out _);

    public ResolverResult Ogcd(ICombatFrame frame, ICallbackContext context, out string? matchedRuleId)
    {
        var state = new AdviceState(this, context);
        return AoeTargetingHelper.TryResolveAdvice(frame, AttackRange, in state, OgcdAdviceEvaluator, out var suggested, out matchedRuleId, CanAimAdvice)
            ? suggested
            : PickOgcd(frame, aimedAt: null, circleHits: null, context, out matchedRuleId);
    }

    public ResolverResult IdleOgcd(ICombatFrame frame, ICallbackContext? context = null) =>
        IdleOgcd(frame, context, out _);

    public ResolverResult IdleOgcd(ICombatFrame frame, ICallbackContext? context, out string? matchedRuleId)
    {
        var result = PickOgcd(frame, aimedAt: null, circleHits: null, context: context, out var ogcdRuleId);
        return AcrResolverRouter.FilterIdleOgcd(in result, ogcdRuleId, out matchedRuleId);
    }

    internal ResolverResult PickGcd(
        ICombatFrame frame,
        EntitySnapshot? aimedAt = null,
        int? circleHits = null,
        GcdEvalMode mode = GcdEvalMode.Execute,
        ICallbackContext? context = null) =>
        PickGcd(frame, aimedAt, circleHits, mode, context, out _);

    internal ResolverResult PickGcd(
        ICombatFrame frame,
        EntitySnapshot? aimedAt,
        int? circleHits,
        GcdEvalMode mode,
        ICallbackContext? context,
        out string? matchedRuleId)
    {
        if (mode == GcdEvalMode.Execute)
            return EvaluateGcdCore(frame, aimedAt, circleHits, mode, context, out matchedRuleId);

        EnsureForecastMemoFrameConsistency(frame, context);
        var targetKey = aimedAt?.ObjectId ?? frame.CurrentTarget.ObjectId ?? 0UL;
        var extraFlags = ((ulong)(uint)(circleHits ?? -1) << 1) | (aimedAt.HasValue ? 1UL : 0UL);
        var state = new GcdEvalState(this, aimedAt, circleHits, context);
        return _gcdForecastMemo.GetOrEvaluate(frame, targetKey, mode, extraFlags, in state, EvaluateGcdUncached, out matchedRuleId);
    }

    private ResolverResult EvaluateGcdCore(
        ICombatFrame frame,
        EntitySnapshot? aimedAt,
        int? circleHits,
        GcdEvalMode mode,
        ICallbackContext? context,
        out string? matchedRuleId)
    {
        matchedRuleId = null;
        var forecast = mode != GcdEvalMode.Execute;
        if ((!forecast && !frame.ExecutionWindow.CanSubmitGcd) || !TryLevel(frame, out _))
            return ResolverResult.NoDecision;

        if (HasStatus(frame, WaningNocturneStatus) || HasStatus(frame, DiamondbackStatus))
            return ResolverResult.NoDecision;

        if (!forecast
            && !IsRecentlyFinishedPhantomFlurry(frame)
            && ChannelGuard.HoldIfChannelingOrStarting(frame, PhantomFlurryStatus, PhantomFlurry.Key) is { } channelHold)
        {
            matchedRuleId = "blu.gcd.channel-guard";
            return channelHold;
        }
        if (HasStatus(frame, PhantomFlurryStatus))
            return ResolverResult.NoDecision;

        // 穿甲散弹连击中且仍有剩余可用层数时，不提前切 GCD 打断连击（含状态落地前防抖窗口）。
        if (!forecast && IsSurpanakhaChainBlockingGcd(frame))
            return ResolverResult.NoDecision;

        var pullWindowActive = frame.ExecutionWindow.PullWindowOpen
            && frame.ExecutionWindow.PrePullOpenMs is not > 0;
        var hasTarget = false;
        EntitySnapshot target = default;
        ulong? native = null;
        if (frame.Encounter.InCombat != true && !frame.IsProactiveAttack && !FrameQuery.IsCurrentTargetInCombat(frame))
        {
            if (!pullWindowActive || !(hasTarget = TryAttackTarget(frame, aimedAt, out target, out native)))
            {
                return PickPrecombatGcd(
                    frame,
                    ReadBoolSetting(context, BlueMageSettings.Cleanse),
                    out matchedRuleId);
            }
        }
        else
        {
            hasTarget = TryAttackTarget(frame, aimedAt, out target, out native);
        }
        var nowMs = 0L;
        var hits = 0;
        if (hasTarget)
        {
            _timeline.Refresh(timelineSource);
            nowMs = TimelineNowMs(frame);
            hits = CircleHits(frame, in target, circleHits);
        }

        var ctx = new BlueMageGcdContext(this, frame, context, mode, hasTarget, in target, native, hits, nowMs);
        return BlueMageGcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    internal ResolverResult PickOgcd(ICombatFrame frame, EntitySnapshot? aimedAt = null,
        int? circleHits = null, ICallbackContext? context = null) =>
        PickOgcd(frame, aimedAt, circleHits, context, out _);

    internal ResolverResult PickOgcd(ICombatFrame frame, EntitySnapshot? aimedAt,
        int? circleHits, ICallbackContext? context, out string? matchedRuleId)
    {
        matchedRuleId = null;
        if (!TryLevel(frame, out var level) || frame.Encounter.InCombat != true)
            return ResolverResult.NoDecision;

        if (HasStatus(frame, WaningNocturneStatus) || HasStatus(frame, DiamondbackStatus))
            return ResolverResult.NoDecision;

        var ogcdLeadMs = QueueLeadMs(frame, ActionKind.Ogcd);
        var waxingLeft = Remaining(frame, WaxingNocturneStatus);
        if (waxingLeft > 0 && waxingLeft <= ogcdLeadMs + WaxingExitSafetyMs)
            return ResolverResult.NoDecision;

        // 鬼宿脚引导或刚起手待落地期间不提前打断；仅在最后 0.7 秒尝试收尾技（若已替换为终结技）。
        if (HasStatus(frame, PhantomFlurryStatus))
        {
            var remaining = Remaining(frame, PhantomFlurryStatus);
            if (remaining is > 0 and <= 700
                && !PendingEffectQuery.IsActionOnDebounce(frame, PhantomFlurry.Key, 1_500)
                && FrameQuery.Action(frame, PhantomFlurry.Key) is
                {
                    Availability: Availability.Available,
                    IsUnlocked: true,
                    IsUsable: true,
                    ResolvedId: { } resolvedId
                }
                && resolvedId != PhantomFlurry.CanonicalId
                && !frame.AoeDisabled)
            {
                matchedRuleId = "blu.ogcd.phantom-flurry-finish";
                return IntentBuild.Ogcd(PhantomFlurry.Key, target: ActionTarget.Self);
            }

            matchedRuleId = "blu.ogcd.channel-guard";
            return ResolverResult.StopLane;
        }

        if (!IsRecentlyFinishedPhantomFlurry(frame)
            && ChannelGuard.HoldIfChannelingOrStarting(frame, PhantomFlurryStatus, PhantomFlurry.Key) is { } ogcdChannelHold)
        {
            matchedRuleId = "blu.ogcd.channel-guard";
            return ogcdChannelHold;
        }

        var hasTarget = TryAttackTarget(frame, aimedAt, out var target, out var native);
        var nowMs = 0L;
        if (hasTarget)
        {
            _timeline.Refresh(timelineSource);
            nowMs = TimelineNowMs(frame);
        }

        var ctx = new BlueMageOgcdContext(this, frame, context, level, circleHits, hasTarget, in target, native, nowMs);
        return BlueMageOgcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    internal HealerPartySnapshot GetPartySnapshot(ICombatFrame frame)
    {
        _party.Refresh(frame);
        return _party;
    }

    internal long FightRemainingMs(long nowMs) => _timeline.FightRemainingMs(nowMs);

    internal long NextDowntimeInMs(long nowMs) => _timeline.NextDowntimeInMs(nowMs);

    internal bool IsDotBlacklisted(uint dataId) => _timeline.IsDotBlacklisted(dataId);

    internal long GetRaidBuffRemainingMs(ICombatFrame frame, ulong targetObjectId) =>
        FrameMemo.GetRaidBuffRemainingMs(ref _raidMemo, frame, targetObjectId, excludePlayerSource: true);

    internal bool ShouldHoldBurst(ICombatFrame frame, in EntitySnapshot target, ICallbackContext? context, long fightRemainingMs)
    {
        if (frame.DungeonSaveBurstDisabled)
            return false;

        var pack = MeasurePack(frame, in target);
        if (pack.IsDyingPack())
            return true;

        return frame.Encounter.IsDungeon == true
            && !pack.IsDungeonTrash
            && target.IsDummy != true
            && fightRemainingMs == long.MaxValue
            && (FrameQuery.HpPercent(target) ?? 100) <= 5;
    }

    internal bool IsTimelineBurstHeld(long nowMs, long fightRemainingMs)
    {
        if (!_timeline.HasBurstWindows || _timeline.IsBurstAllowed(nowMs))
            return false;
        var nextIn = _timeline.NextAllowedBurstInMs(nowMs);
        return nextIn <= 35_000 && (fightRemainingMs == long.MaxValue || fightRemainingMs > nextIn + 10_000);
    }

    internal long TargetAvailableRemainingMs(in EntitySnapshot target, long nowMs, long nextDowntimeInMs)
    {
        var remaining = nextDowntimeInMs;
        if (timelineSource?.Current?.Targets is not { Count: > 0 } targets)
            return remaining;

        for (var i = 0; i < targets.Count; i++)
        {
            var entry = targets[i];
            var matched = entry.ObjectId != 0 ? entry.ObjectId == target.ObjectId : entry.DataId == target.DataId;
            if (!matched)
                continue;

            if (entry.DespawnMs is { } despawn)
                remaining = Math.Min(remaining, Math.Max(0L, despawn - nowMs));

            var intervals = entry.Targetable;
            if (intervals.Count > 0)
            {
                var windowEnd = 0L;
                for (var j = 0; j < intervals.Count; j++)
                {
                    var interval = intervals[j];
                    if (nowMs >= interval.StartMs && nowMs < interval.EndMs)
                    {
                        windowEnd = interval.EndMs - nowMs;
                        break;
                    }
                }

                remaining = Math.Min(remaining, windowEnd);
            }
        }

        return remaining;
    }

    private void EnsureForecastMemoFrameConsistency(ICombatFrame frame, ICallbackContext? context)
    {
        var header = frame.Header;
        if (_forecastSampledAtMs == header.SampledAtMs
            && _forecastSessionId == header.RuntimeSessionId
            && _forecastSamplerGen == header.SamplerGeneration)
        {
            if (!_forecastStatuses.Equals(frame.Statuses)
                || !_forecastEntities.Equals(frame.Entities)
                || !_forecastParty.Equals(frame.Party)
                || !ReferenceEquals(_forecastContext, context)
                || _forecastAoeDisabled != frame.AoeDisabled
                || _forecastBurstDisabled != frame.BurstDisabled
                || _forecastHoldCasts != frame.HoldCasts
                || _forecastPlayerMoving != frame.Player.IsMoving
                || _forecastPlayerPos != frame.Player.PositionYalms
                || _forecastPlayerMp != frame.Player.CurrentMp
                || _forecastGcdRemainingMs != frame.ExecutionWindow.GcdRemainingMs
                || _forecastInCombat != frame.Encounter.InCombat
                || _forecastProactive != frame.IsProactiveAttack)
            {
                _gcdForecastMemo.Reset();
            }
            else
            {
                return;
            }
        }

        _forecastSampledAtMs = header.SampledAtMs;
        _forecastSessionId = header.RuntimeSessionId;
        _forecastSamplerGen = header.SamplerGeneration;
        _forecastStatuses = frame.Statuses;
        _forecastEntities = frame.Entities;
        _forecastParty = frame.Party;
        _forecastContext = context;
        _forecastAoeDisabled = frame.AoeDisabled;
        _forecastBurstDisabled = frame.BurstDisabled;
        _forecastHoldCasts = frame.HoldCasts;
        _forecastPlayerMoving = frame.Player.IsMoving;
        _forecastPlayerPos = frame.Player.PositionYalms;
        _forecastPlayerMp = frame.Player.CurrentMp;
        _forecastGcdRemainingMs = frame.ExecutionWindow.GcdRemainingMs;
        _forecastInCombat = frame.Encounter.InCombat;
        _forecastProactive = frame.IsProactiveAttack;
    }

    private static ResolverResult PickPull(ICombatFrame frame, ICallbackContext? context)
    {
        if (!frame.ExecutionWindow.CanSubmitGcd
            || !TryLevel(frame, out _)
            || frame.Encounter.InCombat == true
            || TargetSelection.PhaseOf(frame) == TargetSelectionPhase.Countdown
            || frame.Player.IsDead == true
            || frame.Encounter.IsBetweenAreas == true
            || frame.Encounter.DutyState == DutyState.Complete)
        {
            return ResolverResult.NoDecision;
        }

        return PickPrecombatGcd(
            frame,
            ReadBoolSetting(context, BlueMageSettings.Cleanse),
            out _);
    }

    private static ResolverResult PickPrecombatGcd(ICombatFrame frame, bool cleanseEnabled, out string? matchedRuleId)
    {
        matchedRuleId = null;
        if (TargetSelection.PhaseOf(frame) == TargetSelectionPhase.Countdown
            || frame.Player.IsDead == true
            || frame.Encounter.IsBetweenAreas == true
            || frame.Encounter.DutyState == DutyState.Complete)
        {
            return ResolverResult.NoDecision;
        }

        if (cleanseEnabled && BlueMageHealing.SelectCleanse(frame) is { } cleanse)
        {
            matchedRuleId = "blu.gcd.cleanse";
            return cleanse;
        }

        // 脱战时若尚未模仿进攻职能且队友中有可模仿目标，自动复制进攻以太。
        if (!HasStatus(frame, MimicryDpsStatus)
            && !HasStatus(frame, MimicryHealerStatus)
            && !HasStatus(frame, MimicryTankStatus)
            && !FrameQuery.CannotHardcast(frame)
            && Ready(frame, AethericMimicry))
        {
            foreach (ref readonly var member in frame.Party.Span)
            {
                if (member.ObjectId != 0
                    && member.ObjectId != frame.Player.ObjectId
                    && member.IsDead != true
                    && member.IsTargetable == true
                    && member.Role is JobRole.MeleeDps or JobRole.RangedDps or JobRole.MagicDps
                    && TargetQuery.CanReach(frame, AethericMimicry.Key, member.ObjectId,
                        FrameQuery.HitboxDistanceYalms(frame.Player, member) is <= AttackRange))
                {
                    matchedRuleId = "blu.gcd.aetheric-mimicry";
                    return IntentBuild.Gcd(AethericMimicry.Key, ActionTarget.ForObjectId(member.ObjectId));
                }
            }
        }

        return ResolverResult.NoDecision;
    }

    internal static bool HasMajorBurstReady(ICombatFrame frame, in EntitySnapshot target, bool dotBlacklisted)
    {
        if (HasMajorBurstReadySoon(frame, in target, dotBlacklisted, 3_500))
            return true;

        // 仅装备了小爆发技能（如地火/轰雷/渔叉/穿甲）时也支持开启月之笛。
        var hasAnyMajor120Slotted = (!dotBlacklisted && IsSpellAvailable(frame, Nightbloom))
            || IsSpellAvailable(frame, BothEnds)
            || IsSpellAvailable(frame, SeaShanty)
            || IsSpellAvailable(frame, BeingMortal)
            || IsSpellAvailable(frame, PhantomFlurry);
        if (!hasAnyMajor120Slotted)
        {
            var native = target.IsHostile == true ? (ulong?)null : target.ObjectId;
            return (Ready(frame, Surpanakha) && IsTargetInSelfAoe(frame, in target, SurpanakhaRadius)
                    && (FrameQuery.Action(frame, Surpanakha.Key)?.CurrentCharges ?? 0) >= 2)
                || (Ready(frame, TripleTrident, native) && IsTargetReachable(frame, TripleTrident, in target, MeleeRange))
                || (Ready(frame, ShockStrike, native) && IsTargetReachable(frame, ShockStrike, in target, AttackRange))
                || (Ready(frame, MatraMagic, native) && IsTargetReachable(frame, MatraMagic, in target, AttackRange));
        }

        return false;
    }

    internal static bool HasMajorBurstReadySoon(ICombatFrame frame, in EntitySnapshot target, bool dotBlacklisted, long withinMs) =>
        (!dotBlacklisted && InRangeAndReadySoon(frame, in target, Nightbloom, NightbloomRadius, withinMs))
        || InRangeAndReadySoon(frame, in target, BothEnds, BothEndsRadius, withinMs)
        || InRangeAndReadySoon(frame, in target, SeaShanty, SeaShantyRadius, withinMs)
        || InRangeAndReadySoon(frame, in target, BeingMortal, BeingMortalRadius, withinMs)
        || InRangeAndReadySoon(frame, in target, PhantomFlurry, PhantomFlurryRadius, withinMs);

    private static bool InRangeAndReadySoon(ICombatFrame frame, in EntitySnapshot target, in ActionCatalogEntry action,
        float radius, long withinMs) =>
        IsTargetInSelfAoe(frame, in target, radius) && IsSpellAvailable(frame, in action)
        && (Ready(frame, in action) || CooldownRemaining(frame, in action) is > 0 and var cd && cd <= withinMs);

    private static bool IsSurpanakhaChainBlockingGcd(ICombatFrame frame) =>
        !frame.AoeDisabled
        && FrameQuery.Action(frame, Surpanakha.Key) is { IsUnlocked: true, CurrentCharges: > 0, CooldownRemainingMs: <= 1_200 }
        && (HasStatus(frame, SurpanakhaFuryStatus)
            || PendingEffectQuery.IsActionOnDebounce(frame, Surpanakha.Key, 1_500))
        && TryAttackTarget(frame, null, out var target, out _)
        && IsTargetInSelfAoe(frame, in target, SurpanakhaRadius);

    internal static bool HasAnyDeepFreeze(ICombatFrame frame)
    {
        if (frame.Player.PositionYalms is not { } origin)
            return false;
        var circle = new AoeCircle(origin, UltravibrationRadius);
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity.IsHostile != true || entity.IsInvincible || entity.IsDead == true || entity.IsTargetable != true || entity.IsDummy == true)
                continue;
            if (!circle.Contains(entity))
                continue;
            if (StatusQuery.HasActiveStatus(frame, entity.ObjectId, DeepFreezeStatus))
                return true;
        }

        return false;
    }

    private long TimelineNowMs(ICombatFrame frame)
    {
        if (frame.Encounter.InCombat != true)
            return 0;
        if (frame.Encounter.CombatElapsedMs is { } elapsed)
            return Math.Max(0, elapsed);
        return _combatStartSampledAtMs != long.MinValue
            ? Math.Max(0, frame.Header.SampledAtMs - _combatStartSampledAtMs)
            : 0;
    }

    internal static bool ReadBoolSetting(ICallbackContext? context, string key, bool fallback = true) =>
        SettingQuery.ReadBoolOrDefault(context, key, fallback);

    internal static bool TryLevel(ICombatFrame frame, out byte level) =>
        RoutineGuard.TryActiveLevel(frame, JobId.BlueMage, MinLevel, MaxLevel, out level);

    internal static bool IsSpellAvailable(ICombatFrame frame, in ActionCatalogEntry action) =>
        FrameQuery.Action(frame, action.Key) is { Availability: Availability.Available, IsUnlocked: true, ResolvedId: { } actual }
        && (!frame.AoeDisabled || !action.HasOffensiveAoe(actual));

    internal static bool Ready(ICombatFrame frame, in ActionCatalogEntry action, ulong? native = null, bool forecast = false)
    {
        var state = FrameQuery.Action(frame, action.Key);
        if (ActionReadyQuery.TryReadyResolved(state, action, frame.AoeDisabled, out var current)
            && (action.RequiresReplacementResolution || current == action.CanonicalId)
            && ActionReadyQuery.AcceptsNativeTarget(state, native))
        {
            return true;
        }

        return forecast
            && ActionReadyQuery.TryReadyByResolved(state, action,
                Math.Max(0, frame.ExecutionWindow.GcdRemainingMs ?? 0), frame.AoeDisabled, out var future, native)
            && (action.RequiresReplacementResolution || future == action.CanonicalId);
    }

    private DungeonPackMetrics MeasurePack(ICombatFrame frame, in EntitySnapshot target)
    {
        if (!DungeonTrashQuery.IsDungeonTrash(frame, in target))
            return new(false, 0, 100f, 100f);

        return FrameMemo.GetDungeonPack(ref _packMemo, frame, in target);
    }

    internal static bool CanCastWithMovement(ICombatFrame frame, in ActionCatalogEntry action, GcdEvalMode evalMode = GcdEvalMode.Execute)
    {
        if (evalMode == GcdEvalMode.ForecastUnconstrained)
            return true;

        var allowHardcast = evalMode == GcdEvalMode.ForecastLosslessInstant
            ? HasStatus(frame, SwiftcastStatus)
            : !FrameQuery.CannotHardcast(frame) || HasStatus(frame, SwiftcastStatus);
        if (allowHardcast)
            return true;

        return (FrameQuery.Action(frame, action.Key)?.CastTimeMs ?? 0) <= 0;
    }

    private static bool TryAttackTarget(ICombatFrame frame, EntitySnapshot? aimedAt, out EntitySnapshot target, out ulong? native)
    {
        if (aimedAt is not { } candidate)
            return TargetQuery.TryAttackTarget(frame, out target, out native, AttackRange);

        target = candidate;
        native = candidate.IsHostile == true ? null : candidate.ObjectId;
        return true;
    }

    private static int CircleHits(ICombatFrame frame, in EntitySnapshot target, int? circleHits) =>
        frame.AoeDisabled ? 1 : circleHits ?? TargetQuery.CountHostileInCircle(frame.Entities.Span, target.PositionYalms, BlazeRadius);

    internal static bool IsTargetReachable(ICombatFrame frame, in ActionCatalogEntry action, in EntitySnapshot target,
        float maxRange, bool preQueuing = false)
    {
        var applyPreQueueMargin = preQueuing && frame.Player.IsMoving == true && maxRange <= MeleeRange;
        if (!applyPreQueueMargin)
            return TargetQuery.CanReach(frame, action.Key, in target, maxRange);

        if (!TargetQuery.IsReachableOrUnknown(frame, action.Key, target.ObjectId))
            return false;

        var effectiveRange = MathF.Max(0.5f, maxRange - PreQueueMeleeRangeBufferYalms);
        return FrameQuery.HitboxDistanceYalms(frame.Player, target) is { } d && d <= effectiveRange;
    }

    internal static long QueueLeadMs(ICombatFrame frame, ActionKind kind)
    {
        var animLead = Math.Max(0L, frame.ExecutionWindow.AnimationLockRemainingMs ?? 0L);
        var castLead = frame.Player.IsCasting == true ? Math.Max(0L, frame.Player.CastRemainingMs ?? 0L) : 0L;
        var gcdLead = kind == ActionKind.Gcd ? Math.Max(0L, frame.ExecutionWindow.GcdRemainingMs ?? 0L) : 0L;
        return Math.Max(gcdLead, Math.Max(animLead, castLead));
    }

    internal static bool IsTargetInSelfAoe(ICombatFrame frame, in EntitySnapshot target, float radius)
    {
        if (frame.Player.PositionYalms is not { } origin || target.PositionYalms is not { } targetPos)
            return false;
        return new AoeCircle(origin, radius).Contains(target)
            || Vector3.Distance(origin, targetPos) <= radius;
    }

    internal static long CooldownRemaining(ICombatFrame frame, in ActionCatalogEntry action) =>
        Math.Max(0, FrameQuery.Action(frame, action.Key)?.CooldownRemainingMs ?? long.MaxValue);

    internal static bool WillCap(ICombatFrame frame, in ActionCatalogEntry action, long withinMs) =>
        FrameQuery.Action(frame, action.Key) is { CurrentCharges: { } current, MaximumCharges: { } maximum, NextChargeRemainingMs: var nextMs }
        && (current >= maximum || (current == maximum - 1 && nextMs <= withinMs));

    /// <summary>判断鬼宿脚是否刚打出终结技并已清除引导状态，避免误触发 1200ms 起手防抖。</summary>
    internal static bool IsRecentlyFinishedPhantomFlurry(ICombatFrame frame)
    {
        if (HasStatus(frame, PhantomFlurryStatus))
            return false;

        var entries = frame.ExecutionHistory.Entries.Span;
        if (entries.IsEmpty)
            return false;

        var sinceMs = frame.Header.SampledAtMs - 1_200;
        ExecutionHistoryEntry latest = default;
        var found = false;
        for (var i = 0; i < entries.Length; i++)
        {
            ref readonly var candidate = ref entries[i];
            if (candidate.ActionKey != PhantomFlurry.Key || candidate.OccurredAtMs < sinceMs)
                continue;
            if (!found || candidate.Sequence > latest.Sequence)
            {
                latest = candidate;
                found = true;
            }
        }

        return found
            && latest.State is ExecutionHistoryState.Submitted or ExecutionHistoryState.Confirmed
            && latest.ActualId != 0
            && latest.ActualId != PhantomFlurry.CanonicalId;
    }

    internal static bool HasStatus(ICombatFrame frame, uint statusId) =>
        FrameQuery.HasOwnedPlayerStatus(in frame, statusId);

    internal static long Remaining(ICombatFrame frame, uint statusId) =>
        FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, statusId) ?? 0;

    internal static long TargetStatusRemaining(ICombatFrame frame, ulong targetObjectId, uint statusId) =>
        FrameQuery.OwnedStatusRemaining(frame, targetObjectId, statusId) ?? 0;
}
