using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Paladin;
using static AEAssist4.Jobs.Paladin.PaladinActions;
using static AEAssist4.Jobs.Paladin.PaladinJobFacts;

namespace AEAssist.ACR.PaladinAI;

/// <summary>按游戏连击、实际范围命中数、战逃/安魂窗与时间轴状态构建骑士帧上下文并调度优先级链。</summary>
internal sealed class PaladinPolicy
{
    internal const long ProcMarginMs = 250;

    internal static readonly PartyBurstOptions BurstOptions = new(
        ExpectedBuffStartMs: 9_000,
        CarryHorizonMs: 15_000,
        AllowNullBossInHighEndDuty: true);

    internal static readonly TankEnmitySpec EnmitySpec = new(
        JobId.Paladin,
        MinLevel: 1,
        MaxLevel: 100,
        PaladinSettings.AutoPull,
        FastBlade,
        ShieldLob,
        ShieldLobLevel,
        TotalEclipse,
        Prominence,
        Provoke,
        MeleeRange,
        RangedReach,
        ProvokeRange,
        CircleRadius,
        static (entry, id) => Accepts(in entry, id),
        ChannelGuardStatusId: PassageOfArmsStatus,
        ChannelActionKey: PassageOfArms.Key);

    private FrameSliceMemo<EntitySnapshot, int> _nearbyMemo;
    private FrameSliceMemo<EntitySnapshot, DungeonPackMetrics> _packMemo;
    private FrameSliceMemo<StatusSnapshot, long> _raidMemo;
    private BurstAnchorTracker _burstAnchor;
    private long _combatStartSampledAtMs = long.MinValue;

    public void Reset()
    {
        _nearbyMemo.Reset();
        _packMemo.Reset();
        _raidMemo.Reset();
        _burstAnchor.Reset();
        _combatStartSampledAtMs = long.MinValue;
    }

    /// <summary>在每帧更新时观测战斗起止、团队爆发与时间轴允许爆发窗。</summary>
    public void Observe(ICombatFrame frame, AcrTimelineView? timeline = null)
    {
        var inCombat = frame.Encounter.InCombat == true;
        if (inCombat && _combatStartSampledAtMs == long.MinValue)
            _combatStartSampledAtMs = frame.Header.SampledAtMs;
        else if (!inCombat)
            _combatStartSampledAtMs = long.MinValue;

        if (!inCombat)
        {
            _burstAnchor.Observe(frame, false);
            return;
        }

        var target = AttackTarget(frame);
        var timelineNowMs = TimelineNowMs(frame);
        var raidBuffActive = RaidBuffQuery.ActiveRemainingMs(frame, target?.ObjectId, excludePlayerSource: true) > 0;
        var timelineInAllowedBurst = timeline?.CurrentAllowedBurstEndMs(timelineNowMs) is not null;
        var soloMedicated = !RaidBuffQuery.HasPartyBuffer(frame)
            && FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, BurstPotionGuard.MedicatedStatusId) is > 0;
        _burstAnchor.Observe(frame, raidBuffActive || timelineInAllowedBurst || soloMedicated);
    }

    internal long? OpenerElapsedMs(ICombatFrame frame)
    {
        if (frame.Encounter.InCombat != true)
            return null;
        if (_combatStartSampledAtMs != long.MinValue)
            return Math.Max(0L, frame.Header.SampledAtMs - _combatStartSampledAtMs);
        return frame.Encounter.CombatElapsedMs;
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

        var target = AttackTarget(frame) ?? TankDungeonEnmity.OwnedTarget(frame, context, in EnmitySpec);
        var ctx = new PaladinGcdContext(
            this,
            frame,
            context,
            timeline,
            level,
            target.HasValue,
            target ?? default);

        return PaladinGcdRules.Evaluate(in ctx, out matchedRuleId);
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

        var target = AttackTarget(frame) ?? TankDungeonEnmity.OwnedTarget(frame, context, in EnmitySpec);
        var ctx = new PaladinOgcdContext(
            this,
            frame,
            context,
            timeline,
            level,
            target.HasValue,
            target ?? default,
            motion);

        return PaladinOgcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    internal static uint ActiveCombo(ICombatFrame frame) =>
        frame.Player.Combo is { RemainingMs: > 0 } active ? active.LastActionId : 0u;

    internal static long TimelineNowMs(ICombatFrame frame) =>
        frame.Encounter.InCombat == true && frame.Encounter.CombatElapsedMs is { } elapsed
            ? Math.Max(0L, elapsed)
            : 0L;

    internal static bool NearChargeCap(ActionStateSnapshot? action, long horizon) =>
        action is { CurrentCharges: { } charges, MaximumCharges: > 1 and { } max }
        && (charges >= max || charges == max - 1 && action.Value.NextChargeRemainingMs is > 0 and { } next && next <= horizon);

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
        RoutineGuard.TryActiveLevel(frame, JobId.Paladin, 1, 100, out level);

    internal static bool Ready(ICombatFrame frame, in ActionCatalogEntry action) =>
        ActionReadyQuery.TryReadyResolved(FrameQuery.Action(frame, action.Key), action, frame.AoeDisabled, out var id)
        && Accepts(action, id);

    // 无敌对标志的当前目标必须由游戏逐技能确认；超出常规射程时仍查原生射程和视线。
    internal static bool ReadyOnTarget(ICombatFrame frame, in ActionCatalogEntry action, EntitySnapshot? target, bool withinRange) =>
        Ready(frame, action) && CanReach(frame, action, target, withinRange);

    internal static bool CanReach(ICombatFrame frame, in ActionCatalogEntry action, EntitySnapshot? target, bool withinRange) =>
        target is { } enemy
        && (enemy.IsHostile == true || FrameQuery.Action(frame, action.Key)?.NativeAcceptedTargetObjectId == enemy.ObjectId)
        && TargetQuery.CanReach(frame, action.Key, enemy.ObjectId, withinRange);

    internal static ResolverResult SelfOgcd(in ActionCatalogEntry action) =>
        IntentBuild.Ogcd(action.Key, target: ActionTarget.Self);

    internal static bool HasStatus(ICombatFrame frame, uint statusId) =>
        FrameQuery.HasPlayerStatus(in frame, statusId);

    internal static long Remaining(ICombatFrame frame, uint statusId) =>
        FrameQuery.Status(frame, frame.Player.ObjectId, statusId)?.RemainingMs ?? 0;

    internal static EntitySnapshot? AttackTarget(ICombatFrame frame) =>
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

    internal DungeonPackMetrics GetPackMetrics(ICombatFrame frame, in EntitySnapshot target) =>
        FrameMemo.GetDungeonPack(ref _packMemo, frame, in target);

    internal PartyBurstWindow ReadPartyBurst(
        ICombatFrame frame,
        EntitySnapshot? target,
        AcrTimelineView? timeline,
        long timelineNowMs,
        bool inOwnBurst)
    {
        var cachedRaidRemainingMs = FrameMemo.GetRaidBuffRemainingMs(ref _raidMemo, frame, target?.ObjectId);
        var burstClock = _burstAnchor.Read(
            frame,
            timeline,
            timelineNowMs,
            cachedRaidRemainingMs,
            raidExpectedInMs: null,
            ownAnchorActive: false);
        return PartyBurstWindow.Read(
            frame,
            target,
            timeline,
            timelineNowMs,
            inOwnBurst,
            in BurstOptions,
            cachedRaidRemainingMs: cachedRaidRemainingMs,
            burstClock: burstClock);
    }

    internal BurstRelativeClock ReadBurstClock(
        ICombatFrame frame,
        AcrTimelineView? timeline,
        long nowMs,
        long activeRaidRemainingMs,
        long? raidExpectedInMs) =>
        _burstAnchor.Read(
            frame,
            timeline,
            nowMs,
            activeRaidRemainingMs,
            raidExpectedInMs,
            ownAnchorActive: false);

    internal static bool AssumesStandardRaidBuffs(ICombatFrame frame, EntitySnapshot? target) =>
        frame.Encounter.IsHighEndDuty == true
        && TargetQuery.IsBossOrHighEndTarget(frame, target)
        && frame.Party.Length <= 1
        && (frame.Encounter.DutyMode == CombatDutyMode.HighEnd
            || frame.Header.TerritoryId == 1191);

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
