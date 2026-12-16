using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using static AEAssist4.Jobs.Reaper.ReaperActions;
using static AEAssist4.Jobs.Reaper.ReaperJobFacts;

namespace AEAssist.ACR.ReaperAI;

/// <summary>按国服 7.58 钐镰客机制、死亡烙印覆盖、魂衣/夜游魂爆发与时间轴前瞻管理跨帧状态与纯优先级调度。</summary>
internal sealed class ReaperPolicy(ICombatTimeline? timelineSource = null)
{
    private const long HarpePullLeadMs = 1_400;
    private const long FightEndDumpMs = 12_000;
    private const long DowntimeDumpMs = 5_000;
    private const long DowntimeBurstHoldMs = 12_000;

    private readonly AcrTimelineView _timeline = new();
    private bool _inCombat;
    private long _combatStartSampledAtMs = long.MinValue;
    private FrameSliceMemo<EntitySnapshot, DungeonPackMetrics> _trashMemo;
    private FrameSliceMemo<StatusSnapshot, long> _raidMemo;

    public void Reset()
    {
        _timeline.Reset();
        _inCombat = false;
        _combatStartSampledAtMs = long.MinValue;
        _trashMemo.Reset();
        _raidMemo.Reset();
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
    }

    public ResolverResult Pull(ICombatFrame frame, IResolverContext? context = null) =>
        PickPull(frame, context);

    public ResolverResult Gcd(ICombatFrame frame, IResolverContext? context = null) =>
        Gcd(frame, context, out _);

    public ResolverResult Gcd(ICombatFrame frame, IResolverContext? context, out string? matchedRuleId)
    {
        if (TrySuggested(frame, ActionKind.Gcd, context, out var suggested, out matchedRuleId))
            return suggested;

        return PickGcd(frame, aimedAt: null, forecast: false, context, out matchedRuleId);
    }

    public ResolverResult Ogcd(ICombatFrame frame, IResolverContext? context = null) =>
        Ogcd(frame, context, out _);

    public ResolverResult Ogcd(ICombatFrame frame, IResolverContext? context, out string? matchedRuleId)
    {
        if (TrySuggested(frame, ActionKind.Ogcd, context, out var suggested, out matchedRuleId))
            return suggested;

        return PickOgcd(frame, aimedAt: null, context, out matchedRuleId);
    }

    private bool TrySuggested(
        ICombatFrame frame,
        ActionKind kind,
        IResolverContext? context,
        out ResolverResult result,
        out string? matchedRuleId)
    {
        result = ResolverResult.NoDecision;
        matchedRuleId = null;
        var advice = frame.AoeTargeting;
        if (frame.AoeDisabled || !advice.IsValid
            || TargetSelection.PhaseOf(frame) == TargetSelectionPhase.Countdown
            || !TryState(frame, out var level, out _)
            || FrameQuery.Action(frame, advice.ActionKey) is not
                { TargetCompatibility: ActionTargetCompatibility.Hostile, ResolvedId: > 0 and var resolvedId }
            || !TargetSelection.TryFindEntity(frame, advice.ObjectId, out var candidate)
            || !AoeTargetingHelper.CanAim(frame, in candidate, advice.ActionKey, ReaperTargeting.MaxRangeFor(level, resolvedId)))
        {
            return false;
        }

        var decision = kind == ActionKind.Gcd
            ? PickGcd(frame, candidate, forecast: false, context: context, out matchedRuleId)
            : PickOgcd(frame, candidate, context, out matchedRuleId);
        if (decision.Outcome != ResolverOutcome.Execute || decision.Intent.ActionKey != advice.ActionKey)
        {
            matchedRuleId = null;
            return false;
        }

        result = ResolverResult.Execute(decision.Intent with { Target = ActionTarget.ForObjectId(advice.ObjectId) });
        return true;
    }

    private static ResolverResult PickPull(ICombatFrame frame, ICallbackContext? context)
    {
        if (frame.Encounter.InCombat == true
            || frame.Encounter.DutyState == DutyState.Complete
            || frame.Encounter.IsBetweenAreas == true
            || FrameQuery.IsCurrentTargetInCombat(frame)
            || !frame.ExecutionWindow.CanSubmitGcd
            || !TryState(frame, out var level, out _))
        {
            return ResolverResult.NoDecision;
        }

        var autoSoulsow = SettingQuery.ReadBoolOrDefault(context, ReaperSettings.AutoSoulsow, true);
        var countdown = frame.ExecutionWindow.PrePullOpenMs;
        if (countdown is > 0 and <= HarpePullLeadMs)
        {
            if (SettingQuery.ReadBoolOrDefault(context, ReaperSettings.CountdownPull, true)
                && !FrameQuery.CannotHardcast(frame)
                && TargetQuery.TryAttackTarget(frame, out var target, out var native, RangedRange)
                && target is ({ IsBoss: true } or { IsDummy: true })
                && ReadyOnTarget(frame, Harpe, target, FrameQuery.HitboxDistanceYalms(frame.Player, target) is <= RangedRange, native))
            {
                return IntentBuild.Gcd(Harpe.Key, ActionTarget.ForObjectId(target.ObjectId), prePull: true);
            }

            return ResolverResult.NoDecision;
        }

        if (autoSoulsow && level >= SoulsowLevel && !HasStatus(frame, SoulsowStatus)
            && ActionReadyQuery.TryReadyResolved(FrameQuery.Action(frame, Soulsow.Key), Soulsow, frame.AoeDisabled, out var soulsowResolved)
            && soulsowResolved == SoulsowId)
        {
            return IntentBuild.Gcd(Soulsow.Key, ActionTarget.Self, prePull: countdown is > 0);
        }

        return ResolverResult.NoDecision;
    }

    internal byte EvaluateDesiredPositional(ICombatFrame frame, ICallbackContext? context)
    {
        if (frame.Encounter.InCombat != true
            || frame.Encounter.IsPvp == true
            || frame.Player.IsDead == true
            || HasStatus(frame, TrueNorthStatus)
            || !TargetQuery.TryAttackTarget(frame, out var target, out _)
            || target.IsDead == true
            || target.IsOmnidirectional == true)
        {
            return JobActionPositional.None;
        }

        var predicted = PickGcd(frame, context: context, forecast: true);
        if (predicted.Outcome != ResolverOutcome.Execute || predicted.Intent.Kind != ActionKind.Gcd)
            return JobActionPositional.None;

        return FrameQuery.Action(frame, predicted.Intent.ActionKey)?.ResolvedId is { } resolvedId
            ? JobActionPositional.Of(resolvedId)
            : JobActionPositional.None;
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
        out string? matchedRuleId)
    {
        if (!forecast && !frame.ExecutionWindow.CanSubmitGcd)
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        if (frame.Encounter.InCombat != true && !frame.IsProactiveAttack && !FrameQuery.IsCurrentTargetInCombat(frame))
        {
            if (forecast)
            {
                matchedRuleId = null;
                return ResolverResult.NoDecision;
            }

            var pullResult = PickPull(frame, context);
            matchedRuleId = pullResult.Outcome == ResolverOutcome.NoDecision ? null : "rpr.gcd.pull";
            return pullResult;
        }

        if (!TryState(frame, out var level, out var gauge)
            || !TryAttackTarget(frame, aimedAt, out var target, out var native))
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        _timeline.Refresh(timelineSource);
        var nowMs = TimelineNowMs(frame);
        var fightRemainingMs = _timeline.FightRemainingMs(nowMs);
        var downtimeInMs = _timeline.NextDowntimeInMs(nowMs);
        var fightEnding = fightRemainingMs <= FightEndDumpMs;
        var downtimeSoon = downtimeInMs is > 0 and <= DowntimeDumpMs;

        var distance = FrameQuery.HitboxDistanceYalms(frame.Player, target);
        var withinGeometryMelee = distance is <= MeleeRange;
        var withinMelee = CanReach(frame, Slice, target, withinGeometryMelee);
        var withinRanged = distance is <= RangedRange;
        var moving = FrameQuery.CannotHardcast(frame);
        var hostile = ActionTarget.ForObjectId(target.ObjectId);
        var saveBurst = SettingQuery.ReadBoolOrDefault(context, ReaperSettings.DungeonSaveBurst, true);
        var pack = MeasureTrashCached(frame, target);
        var saveTrashBurst = pack.IsDungeonTrash && saveBurst;
        var packDying = saveTrashBurst && pack.IsDyingPack();
        var circleHits = frame.AoeDisabled
            ? 0
            : TargetQuery.CountHostileInCircle(frame.Entities.Span, frame.Player.PositionYalms, CircleRadius);
        var coneHits = frame.AoeDisabled
            ? 0
            : CountHostileInCone(frame, target, ConeRange, ConeHalfAngleRadians);

        var gcdLeadMs = Math.Max(0, frame.ExecutionWindow.GcdRemainingMs ?? 0);
        var nextGcdMs = forecast ? gcdLeadMs : 0;
        var arcaneCircleLeft = Remaining(frame, ArcaneCircleStatus);
        var allyRaidBuffLeft = ReadRaidBuffRemainingCached(frame, target.ObjectId);
        var inBurst = arcaneCircleLeft > nextGcdMs
            || allyRaidBuffLeft > nextGcdMs
            || _timeline.CurrentAllowedBurstEndMs(nowMs + gcdLeadMs) is not null;
        var arcaneCircleCd = ArcaneCircleCooldown(frame);

        var ddRemaining = RemainingOnTarget(frame, target.ObjectId, DeathsDesignStatus);
        var recentlyAppliedDd = FrameQuery.RecentlyUsedAction(frame, ShadowOfDeath.Key, 900)
            || FrameQuery.RecentlyUsedAction(frame, WhorlOfDeath.Key, 900);
        var enshrouded = HasStatus(frame, EnshroudedStatus) && gauge.LemureShroud > 0;
        var hasExecutioner = HasStatus(frame, ExecutionerStatus);
        var hasSoulReaver = HasStatus(frame, SoulReaverStatus);
        var perfectioLeft = Remaining(frame, PerfectioParataStatus);

        var ctx = new ReaperGcdContext(
            frame,
            level,
            in gauge,
            target,
            hostile,
            native,
            distance,
            withinMelee,
            withinRanged,
            moving,
            saveTrashBurst,
            packDying,
            circleHits,
            coneHits,
            fightRemainingMs,
            downtimeInMs,
            fightEnding,
            downtimeSoon,
            nextGcdMs,
            inBurst,
            arcaneCircleCd,
            ddRemaining,
            recentlyAppliedDd,
            enshrouded,
            hasExecutioner,
            hasSoulReaver,
            perfectioLeft,
            forecast);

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

        // 1. 浴血需要附近有可攻击的敌人。
        if (frame.AutoMitigationEnabled && FrameQuery.HpPercent(frame.Player) is <= 65
            && level >= BloodbathLevel && Ready(frame, Bloodbath) && HasNearbyHostile(frame))
        {
            matchedRuleId = "rpr.ogcd.bloodbath";
            return SelfOgcd(Bloodbath);
        }

        if (!TryAttackTarget(frame, aimedAt, out var target, out var native))
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        _timeline.Refresh(timelineSource);
        var nowMs = TimelineNowMs(frame);
        var fightRemainingMs = _timeline.FightRemainingMs(nowMs);
        var downtimeInMs = _timeline.NextDowntimeInMs(nowMs);
        var fightEnding = fightRemainingMs <= FightEndDumpMs;
        var downtimeSoon = downtimeInMs is > 0 and <= DowntimeDumpMs;
        var downtimeBurstHold = downtimeInMs is > 0 and <= DowntimeBurstHoldMs;
        var timelineBurstHold = IsTimelineBurstHeld(nowMs, fightRemainingMs);

        var distance = FrameQuery.HitboxDistanceYalms(frame.Player, target);
        var withinGeometryMelee = distance is <= MeleeRange;
        var withinMelee = CanReach(frame, Slice, target, withinGeometryMelee);
        var withinRanged = distance is <= RangedRange;
        var hostile = ActionTarget.ForObjectId(target.ObjectId);
        var saveBurst = SettingQuery.ReadBoolOrDefault(context, ReaperSettings.DungeonSaveBurst, true);
        var pack = MeasureTrashCached(frame, target);
        var packDying = pack.IsDungeonTrash && saveBurst && pack.IsDyingPack();
        var circleHits = frame.AoeDisabled
            ? 0
            : TargetQuery.CountHostileInCircle(frame.Entities.Span, frame.Player.PositionYalms, CircleRadius);
        var coneHits = frame.AoeDisabled
            ? 0
            : CountHostileInCone(frame, target, ConeRange, ConeHalfAngleRadians);

        var arcaneCircleLeft = Remaining(frame, ArcaneCircleStatus);
        var allyRaidBuffLeft = ReadRaidBuffRemainingCached(frame, target.ObjectId);
        var inBurst = arcaneCircleLeft > 0
            || allyRaidBuffLeft > 0
            || _timeline.CurrentAllowedBurstEndMs(nowMs) is not null;
        var arcaneCircleCd = ArcaneCircleCooldown(frame);
        var ddRemaining = RemainingOnTarget(frame, target.ObjectId, DeathsDesignStatus);
        var enshrouded = HasStatus(frame, EnshroudedStatus);
        var hasReaverOrExecutioner = HasStatus(frame, SoulReaverStatus) || HasStatus(frame, ExecutionerStatus);
        var hasPerfectio = HasStatus(frame, PerfectioParataStatus);
        var nextAllowedBurst = _timeline.HasBurstWindows && !_timeline.IsBurstAllowed(nowMs)
            ? _timeline.NextAllowedBurstInMs(nowMs)
            : long.MaxValue;

        var ctx = new ReaperOgcdContext(
            frame,
            context,
            level,
            in gauge,
            target,
            hostile,
            native,
            distance,
            withinMelee,
            withinRanged,
            packDying,
            circleHits,
            coneHits,
            fightRemainingMs,
            fightEnding,
            downtimeSoon,
            downtimeBurstHold,
            timelineBurstHold,
            arcaneCircleLeft,
            inBurst,
            arcaneCircleCd,
            nextAllowedBurst,
            ddRemaining,
            enshrouded,
            hasReaverOrExecutioner,
            hasPerfectio);

        return ReaperOgcdRules.Evaluate(in ctx, out matchedRuleId);
    }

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

    private static int CountHostileInCone(ICombatFrame frame, EntitySnapshot target, float range, float halfAngleRadians)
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

    private static bool HasNearbyHostile(ICombatFrame frame)
    {
        if (frame.Player.PositionYalms is not { } origin)
            return false;

        return TargetQuery.CountHostileInCircle(frame.Entities.Span, origin, CircleRadius) > 0;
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

    private bool IsTimelineBurstHeld(long nowMs, long fightRemainingMs)
    {
        if (!_timeline.HasBurstWindows || _timeline.IsBurstAllowed(nowMs))
            return false;

        var nextIn = _timeline.NextAllowedBurstInMs(nowMs);
        return nextIn <= 35_000 && (fightRemainingMs == long.MaxValue || fightRemainingMs > nextIn + 10_000);
    }

    private static long ArcaneCircleCooldown(ICombatFrame frame) =>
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

    private DungeonPackMetrics MeasureTrashCached(ICombatFrame frame, in EntitySnapshot target) =>
        FrameMemo.GetDungeonPack(ref _trashMemo, frame, in target);

    private long ReadRaidBuffRemainingCached(ICombatFrame frame, ulong targetObjectId) =>
        FrameMemo.GetRaidBuffRemainingMs(ref _raidMemo, frame, targetObjectId, excludePlayerSource: true);

    private static bool TryAttackTarget(ICombatFrame frame, EntitySnapshot? aimedAt, out EntitySnapshot target, out ulong? native)
    {
        if (aimedAt is not { } candidate)
            return TargetQuery.TryAttackTarget(frame, out target, out native);

        target = candidate;
        native = candidate.IsHostile == true ? null : candidate.ObjectId;
        return true;
    }

    // 播魂种（Soulsow）为无倒计时的常驻状态，真机采样时 RemainingMs 可为 0。
    internal static bool HasStatus(ICombatFrame frame, uint statusId) =>
        FrameQuery.Status(frame, frame.Player.ObjectId, statusId) is { SourceObjectId: var src }
        && src == frame.Player.ObjectId;

    internal static long Remaining(ICombatFrame frame, uint statusId) =>
        FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, statusId) ?? 0;

    private static long RemainingOnTarget(ICombatFrame frame, ulong targetObjectId, uint statusId) =>
        FrameQuery.OwnedStatusRemaining(frame, targetObjectId, statusId) ?? 0;

    internal static ResolverResult GcdIntent(in ActionCatalogEntry action, ActionTarget hostile) =>
        IntentBuild.Gcd(action.Key, action.TargetCompatibility == ActionTargetCompatibility.Self ? ActionTarget.Self : hostile);

    internal static ResolverResult SelfGcd(in ActionCatalogEntry action) =>
        IntentBuild.Gcd(action.Key, ActionTarget.Self);

    internal static ResolverResult OgcdIntent(in ActionCatalogEntry action, ActionTarget hostile) =>
        IntentBuild.Ogcd(action.Key, target: action.TargetCompatibility == ActionTargetCompatibility.Self ? ActionTarget.Self : hostile);

    internal static ResolverResult SelfOgcd(in ActionCatalogEntry action) =>
        IntentBuild.Ogcd(action.Key, target: ActionTarget.Self);
}
