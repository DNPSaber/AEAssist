using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Gunbreaker;
using static AEAssist4.Jobs.Gunbreaker.GunbreakerActions;
using static AEAssist4.Jobs.Gunbreaker.GunbreakerJobFacts;

namespace AEAssist.ACR.GunbreakerAI;

/// <summary>绝枪战士 7.58 纯优先级循环：构建轻量单帧上下文并调度分层优先级链（单帧缓存怪群、团辅与近战目标统计）。</summary>
internal sealed class GunbreakerPolicy
{
    internal const long ProcMarginMs = 250;
    internal const long TimelineBurstHoldLimitMs = 10_000;

    private static readonly PartyBurstOptions BurstOptions = new(
        ExpectedBuffStartMs: 5_000,
        CarryHorizonMs: 15_000);

    internal static readonly TankEnmitySpec EnmitySpec = new(
        JobId.Gunbreaker,
        MinLevel,
        MaxLevel,
        GunbreakerSettings.AutoPull,
        KeenEdge,
        LightningShot,
        LightningShotLevel,
        DemonSlice,
        DemonSlaughter,
        Provoke,
        MeleeRange,
        RangedReach,
        ProvokeRange,
        CircleRadius,
        static (entry, id) => Accepts(in entry, id));

    private FrameSliceMemo<EntitySnapshot, int> _nearbyMemo;
    private FrameSliceMemo<EntitySnapshot, DungeonPackMetrics> _packMemo;
    private FrameSliceMemo<StatusSnapshot, long> _raidMemo;

    /// <summary>重置单帧切片缓存。</summary>
    public void Reset()
    {
        _nearbyMemo.Reset();
        _packMemo.Reset();
        _raidMemo.Reset();
    }

    public ResolverResult Gcd(
        ICombatFrame frame,
        IResolverContext context,
        AcrTimelineView? timeline = null,
        MotionStateTracker? motion = null) =>
        Gcd(frame, context, timeline, out _, motion);

    public ResolverResult Gcd(
        ICombatFrame frame,
        IResolverContext context,
        AcrTimelineView? timeline,
        out string? matchedRuleId,
        MotionStateTracker? motion = null)
    {
        _ = motion;
        if (!TryLevel(frame, out var level))
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        var ctx = new GunbreakerGcdContext(
            frame,
            context,
            this,
            timeline,
            level,
            ResolveTarget(frame, context));

        return GunbreakerGcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    public ResolverResult Ogcd(
        ICombatFrame frame,
        IResolverContext context,
        AcrTimelineView? timeline = null,
        MotionStateTracker? motion = null) =>
        Ogcd(frame, context, timeline, out _, motion);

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

        var isSettled = motion?.IsSettled(frame, 1_000) ?? (frame.Player.IsMoving != true);
        var ctx = new GunbreakerOgcdContext(
            frame,
            context,
            this,
            timeline,
            level,
            ResolveTarget(frame, context),
            isSettled);

        return GunbreakerOgcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    internal static EntitySnapshot? ResolveTarget(ICombatFrame frame, IResolverContext context) =>
        AttackTarget(frame) ?? TankDungeonEnmity.OwnedTarget(frame, context, in EnmitySpec);

    internal static ResolverResult? TryPickContinuation(
        ICombatFrame frame,
        EntitySnapshot? target,
        bool withinMeleeRange,
        ActionTarget hostile,
        int hits)
    {
        if (HasStatus(frame, ReadyToRipStatus) && ReadyOnTarget(frame, JugularRip, target, withinMeleeRange))
            return IntentBuild.Ogcd(JugularRip.Key, target: hostile);
        if (HasStatus(frame, ReadyToTearStatus) && ReadyOnTarget(frame, AbdomenTear, target, withinMeleeRange))
            return IntentBuild.Ogcd(AbdomenTear.Key, target: hostile);
        if (HasStatus(frame, ReadyToGougeStatus) && ReadyOnTarget(frame, EyeGouge, target, withinMeleeRange))
            return IntentBuild.Ogcd(EyeGouge.Key, target: hostile);
        if (HasStatus(frame, ReadyToBlastStatus) && ReadyOnTarget(frame, Hypervelocity, target, withinMeleeRange))
            return IntentBuild.Ogcd(Hypervelocity.Key, target: hostile);
        if (hits > 0 && HasStatus(frame, ReadyToRazeStatus) && Ready(frame, FatedBrand))
            return SelfOgcd(FatedBrand);
        return null;
    }

    internal static ActionCatalogEntry? PickCombo(ICombatFrame frame, byte level, EntitySnapshot? target,
        bool withinMeleeRange, int hits)
    {
        var combo = frame.Player.Combo is { RemainingMs: > 0 } active ? active.LastActionId : 0;

        if (hits > 0 && combo == DemonSlice.CanonicalId && Ready(frame, DemonSlaughter))
            return DemonSlaughter;

        var preferAreaCombo = (hits >= 3 || hits == 2 && (level < SolidBarrelLevel
            || level is >= DemonSlaughterLevel and < MeleeMasteryIILevel && combo != BrutalShell.CanonicalId
            || !CanReach(frame, KeenEdge, target, withinMeleeRange)))
            && level >= DemonSliceLevel && Ready(frame, DemonSlice);
        if (preferAreaCombo)
            return DemonSlice;

        if (combo == BrutalShell.CanonicalId && ReadyOnTarget(frame, SolidBarrel, target, withinMeleeRange))
            return SolidBarrel;
        if (combo == KeenEdge.CanonicalId && ReadyOnTarget(frame, BrutalShell, target, withinMeleeRange))
            return BrutalShell;
        return ReadyOnTarget(frame, KeenEdge, target, withinMeleeRange) ? KeenEdge : null;
    }

    internal static ActionCatalogEntry? PickCartridgeSpender(ICombatFrame frame, byte level, EntitySnapshot? target,
        bool withinMeleeRange, int hits)
    {
        var singleReady = ReadyOnTarget(frame, BurstStrike, target, withinMeleeRange);
        var singleInRange = withinMeleeRange || singleReady;
        if (hits >= 2 || (hits > 0 && !singleInRange))
        {
            if (level >= FatedCircleLevel && Ready(frame, FatedCircle))
                return FatedCircle;
        }

        return singleReady && hits < 3 ? BurstStrike : null;
    }

    internal static bool NearChargeCap(ActionStateSnapshot? action, long horizon) =>
        action is { CurrentCharges: { } charges, MaximumCharges: > 1 and { } max }
        && (charges >= max || charges == max - 1 && action.Value.NextChargeRemainingMs is > 0 and { } next && next <= horizon);

    internal static long TimelineNowMs(ICombatFrame frame) =>
        frame.Encounter.InCombat == true && frame.Encounter.CombatElapsedMs is { } elapsed
            ? Math.Max(0L, elapsed)
            : 0L;

    internal static long ResolveDowntimeInMs(
        AcrTimelineView? timeline,
        long timelineNowMs,
        long fightRemainingMs,
        ICombatFrame frame)
    {
        var timelineDowntime = timeline?.NextDowntimeInMs(timelineNowMs) ?? long.MaxValue;
        if (timelineDowntime < long.MaxValue)
            return timelineDowntime;

        return fightRemainingMs == long.MaxValue
            && frame.WorldHints is { IsAvailable: true, NextDowntimeInMs: >= 0 and var worldDowntime }
            ? worldDowntime
            : long.MaxValue;
    }

    internal static long GcdDuration(ICombatFrame frame) =>
        frame.ExecutionWindow.GcdDurationMs is > 0 and { } ms ? ms : 2500;

    internal static ResolverResult WeaponSkill(in ActionCatalogEntry action, ActionTarget hostile) =>
        IntentBuild.Gcd(action.Key, action.TargetCompatibility == ActionTargetCompatibility.Self ? ActionTarget.Self : hostile);

    internal static bool TryLevel(ICombatFrame frame, out byte level) =>
        RoutineGuard.TryActiveLevel(frame, JobId.Gunbreaker, MinLevel, MaxLevel, out level);

    internal static bool Ready(ICombatFrame frame, in ActionCatalogEntry action) =>
        ActionReadyQuery.TryReadyResolved(FrameQuery.Action(frame, action.Key), action, frame.AoeDisabled, out var id)
        && Accepts(action, id);

    internal static bool ReadyOnTarget(ICombatFrame frame, in ActionCatalogEntry action, EntitySnapshot? target, bool withinRange) =>
        Ready(frame, action) && CanReach(frame, action, target, withinRange);

    internal static bool CanReach(ICombatFrame frame, in ActionCatalogEntry action, EntitySnapshot? target, bool withinRange) =>
        target is { } enemy
        && (enemy.IsHostile == true || FrameQuery.Action(frame, action.Key)?.NativeAcceptedTargetObjectId == enemy.ObjectId)
        && TargetQuery.CanReach(frame, action.Key, enemy.ObjectId, withinRange);

    internal static ResolverResult SelfOgcd(in ActionCatalogEntry action) =>
        IntentBuild.Ogcd(action.Key, target: ActionTarget.Self);

    internal static bool HasStatus(ICombatFrame frame, uint statusId) =>
        FrameQuery.Status(frame, frame.Player.ObjectId, statusId) is { RemainingMs: null or > 0 };

    internal static long Remaining(ICombatFrame frame, uint statusId) =>
        FrameQuery.Status(frame, frame.Player.ObjectId, statusId)?.RemainingMs ?? 0;

    internal static long CooldownRemaining(ICombatFrame frame, in ActionCatalogEntry action) =>
        FrameQuery.Action(frame, action.Key) is { IsUnlocked: true, CooldownRemainingMs: { } ms } ? Math.Max(0L, ms) : long.MaxValue;

    private static EntitySnapshot? AttackTarget(ICombatFrame frame) =>
        TargetQuery.TryAttackTarget(frame, out var target, out _) ? target : null;

    internal int GetNearbyTargets(ICombatFrame frame)
    {
        var pos = frame.Player.PositionYalms;
        var key1 = pos is { } p
            ? (ulong)BitConverter.SingleToUInt32Bits(p.X) | ((ulong)BitConverter.SingleToUInt32Bits(p.Z) << 32)
            : 0UL;
        var key2 = (pos is { } py ? (ulong)BitConverter.SingleToUInt32Bits(py.Y) : 0UL)
            | (pos.HasValue ? 1UL << 32 : 0UL)
            | (frame.AoeDisabled ? 1UL << 33 : 0UL);
        if (_nearbyMemo.TryGet(frame.Header, frame.Entities, key1, key2, out var cached))
            return cached;

        return _nearbyMemo.Store(frame.Header, frame.Entities, NearbyTargets(frame), key1, key2);
    }

    internal DungeonPackMetrics GetPackMetrics(ICombatFrame frame, EntitySnapshot? target) =>
        target is { } targetEntity
            ? FrameMemo.GetDungeonPack(ref _packMemo, frame, in targetEntity)
            : default;

    internal PartyBurstWindow ReadPartyBurst(
        ICombatFrame frame,
        EntitySnapshot? target,
        AcrTimelineView? timeline,
        long timelineNowMs,
        bool inOwnBurst) =>
        PartyBurstWindow.Read(
            frame,
            target,
            timeline,
            timelineNowMs,
            inOwnBurst,
            in BurstOptions,
            cachedRaidRemainingMs: FrameMemo.GetRaidBuffRemainingMs(ref _raidMemo, frame, target?.ObjectId));

    private static int NearbyTargets(ICombatFrame frame)
    {
        if (frame.AoeDisabled || frame.Player.PositionYalms is not { } position)
            return 0;

        var circle = new AoeCircle(position, CircleRadius);
        var hits = 0;
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (TargetQuery.CanBeHitByAoe(entity) && circle.Contains(entity))
                hits++;
        }

        return hits;
    }
}
