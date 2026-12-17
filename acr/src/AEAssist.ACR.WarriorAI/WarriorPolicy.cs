using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Warrior;
using static AEAssist4.Jobs.Warrior.WarriorActions;
using static AEAssist4.Jobs.Warrior.WarriorJobFacts;

namespace AEAssist.ACR.WarriorAI;

/// <summary>按游戏连击、实际范围命中数和可用资源构建战士帧上下文并调度优先级链（单帧缓存怪群与近战目标统计）。</summary>
internal sealed class WarriorPolicy
{
    internal const long ProcMarginMs = 250;
    internal const long NascentChaosDurationMs = 30_000;
    internal static readonly uint[] ChaosFollowUpIds = [InnerChaos.CanonicalId, ChaoticCyclone.CanonicalId];
    internal static readonly uint[] SpenderFollowUpIds = [SingleSpender.CanonicalId, FellCleaveId, AreaSpender.CanonicalId, DecimateId];
    // 解放的三次消耗在 15 秒窗口内额外回转 15 秒战嚎。
    internal const long ReleaseChargeHorizonMs = ReleaseDurationMs + ReleaseStacks * InfuriateReductionMs;

    internal static readonly PartyBurstOptions BurstOptions = new(
        ExpectedBuffStartMs: 9_000,
        CarryHorizonMs: 24_000,
        TimelineSettledStartMs: 5_000,
        MinSettledWindowMs: 15_000,
        OnTimeBurstTailLimitMs: 36_000);

    internal static readonly TankEnmitySpec EnmitySpec = new(
        JobId.Warrior,
        MinLevel: 1,
        MaxLevel: 100,
        WarriorSettings.AutoPull,
        HeavySwing,
        Tomahawk,
        TomahawkLevel,
        Overpower,
        Tempest,
        Provoke,
        MeleeRange,
        RangedReach,
        ProvokeRange,
        CircleRadius,
        static (entry, id) => Accepts(in entry, id));

    private FrameSliceMemo<EntitySnapshot, (int Hits, bool PreferAreaSpenders)> _nearbyMemo;
    private FrameSliceMemo<EntitySnapshot, DungeonPackMetrics> _packMemo;
    private FrameSliceMemo<StatusSnapshot, long> _raidMemo;
    private BurstAnchorTracker _burstAnchor;

    public void Reset()
    {
        _nearbyMemo.Reset();
        _packMemo.Reset();
        _raidMemo.Reset();
        _burstAnchor.Reset();
    }

    /// <summary>在每帧更新时观测战斗起止、团队爆发与时间轴允许爆发窗。</summary>
    public void Observe(ICombatFrame frame, AcrTimelineView? timeline = null)
    {
        if (frame.Encounter.InCombat != true)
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
        var ctx = new WarriorGcdContext(
            this,
            frame,
            context,
            timeline,
            level,
            frame.JobGauge?.Warrior?.Beast,
            target.HasValue,
            target ?? default);

        return WarriorGcdRules.Evaluate(in ctx, out matchedRuleId);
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
        var ctx = new WarriorOgcdContext(
            this,
            frame,
            context,
            timeline,
            level,
            frame.JobGauge?.Warrior?.Beast,
            target.HasValue,
            target ?? default,
            motion);

        return WarriorOgcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    internal static long TimelineNowMs(ICombatFrame frame) =>
        frame.Encounter.InCombat == true && frame.Encounter.CombatElapsedMs is { } elapsed
            ? Math.Max(0L, elapsed)
            : 0L;

    internal static ActionCatalogEntry? PickCombo(ICombatFrame frame, byte level, EntitySnapshot? target,
        bool withinMeleeRange, int hits, bool refreshTempest)
    {
        var combo = frame.Player.Combo is { RemainingMs: > 0 } active ? active.LastActionId : 0;
        if (hits > 0 && combo == Overpower.CanonicalId && Ready(frame, Tempest))
            return Tempest;

        // 拉小怪时覆盖两只即可起手打范围连击。40–49 级也可用秘银暴风建立战场风暴。
        var preferAreaCombo = hits >= 3 || hits == 2
            && (level < 26 || target is { IsHostile: true, IsBoss: not true, IsDummy: not true });
        var needsAreaTempest = hits > 0 && refreshTempest && level is >= TempestAoeLevel and < TempestSingleLevel;
        if ((preferAreaCombo || needsAreaTempest) && Ready(frame, Overpower))
            return Overpower;

        if (combo == Maim.CanonicalId)
        {
            if (refreshTempest && ReadyOnTarget(frame, StormsEye, target, withinMeleeRange))
                return StormsEye;
            if (ReadyOnTarget(frame, StormsPath, target, withinMeleeRange))
                return StormsPath;
        }
        if (combo == HeavySwing.CanonicalId && ReadyOnTarget(frame, Maim, target, withinMeleeRange))
            return Maim;
        return ReadyOnTarget(frame, HeavySwing, target, withinMeleeRange) ? HeavySwing : null;
    }

    internal static ActionCatalogEntry? PickSpender(ICombatFrame frame, byte level, EntitySnapshot? target,
        bool withinMeleeRange, int hits, bool preferAreaSpenders)
    {
        var singleReady = ReadyOnTarget(frame, SingleSpender, target, withinMeleeRange);
        var singleInRange = withinMeleeRange || singleReady;
        if (hits > 0 && (preferAreaSpenders || !singleInRange
            || hits * WarriorActionTable.AreaSpenderPotency(level) > WarriorActionTable.SingleSpenderPotency(level))
            && Ready(frame, AreaSpender))
            return AreaSpender;
        return singleReady ? SingleSpender : null;
    }

    internal static ActionCatalogEntry? PickChaos(ICombatFrame frame, byte level, EntitySnapshot? target,
        bool withinMeleeRange, int hits, bool preferAreaSpenders)
    {
        var singleReady = ReadyOnTarget(frame, InnerChaos, target, withinMeleeRange);
        var singleInRange = withinMeleeRange || singleReady;
        if (hits > 0 && (preferAreaSpenders || !singleInRange || level < InnerChaosLevel
            || hits * WarriorActionTable.ChaoticCyclonePotency > WarriorActionTable.InnerChaosPotency)
            && Ready(frame, ChaoticCyclone))
            return ChaoticCyclone;
        return singleReady ? InnerChaos : null;
    }

    internal static bool NeedsInfuriateRoom(ICombatFrame frame, byte? beast, long horizon) =>
        beast is > BeastCap - BeastCost && !HasStatus(frame, NascentChaosStatus)
        && NearChargeCap(FrameQuery.Action(frame, Infuriate.Key), horizon);

    internal static bool NeedsRoomBeforeRelease(ICombatFrame frame, byte level, byte? beast, long gcdMs) =>
        !frame.BurstDisabled && level >= ReleaseLevel
        && !HasStatus(frame, ReleaseStatus) && !HasStatus(frame, WrathReadyStatus)
        && FrameQuery.ActionReadySoon(frame, Burst.Key, gcdMs)
        && NeedsInfuriateRoom(frame, beast, ReleaseChargeHorizonMs);

    internal static long InfuriateCapHorizon(byte level, long gcdMs) =>
        gcdMs + (level >= InfuriateMasteryLevel ? InfuriateReductionMs : 0);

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
        RoutineGuard.TryActiveLevel(frame, JobId.Warrior, 1, 100, out level);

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
        FrameQuery.Status(frame, frame.Player.ObjectId, statusId) is { RemainingMs: null or > 0 };

    internal static long Remaining(ICombatFrame frame, uint statusId) =>
        FrameQuery.Status(frame, frame.Player.ObjectId, statusId)?.RemainingMs ?? 0;

    internal static EntitySnapshot? AttackTarget(ICombatFrame frame) =>
        TargetQuery.TryAttackTarget(frame, out var target, out _) ? target : null;

    internal (int Hits, bool PreferAreaSpenders) GetNearbyTargets(ICombatFrame frame)
    {
        var pos = frame.Player.PositionYalms;
        var key1 = pos is { } p
            ? (ulong)BitConverter.SingleToUInt32Bits(p.X) | ((ulong)BitConverter.SingleToUInt32Bits(p.Z) << 32)
            : 0UL;
        var key2 = (pos is { } py ? (ulong)BitConverter.SingleToUInt32Bits(py.Y) : 0UL)
            | (pos.HasValue ? 1UL << 32 : 0UL)
            | (frame.AoeDisabled ? 1UL << 33 : 0UL)
            | (TriState(frame.Encounter.InCombat) << 34)
            | (TriState(frame.Encounter.InBossBattle) << 36)
            | (frame.Encounter.DutyState is { } duty ? (1UL << 38) | ((ulong)(byte)duty << 39) : 0UL);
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
        long effectiveNowMs,
        bool inOwnBurst,
        long leadMs = 0)
    {
        var cachedRaidRemainingMs = FrameMemo.GetRaidBuffRemainingMs(ref _raidMemo, frame, target?.ObjectId);
        var burstClock = _burstAnchor.Read(
            frame,
            timeline,
            effectiveNowMs,
            cachedRaidRemainingMs,
            raidExpectedInMs: null,
            ownAnchorActive: false);
        return PartyBurstWindow.Read(
            frame,
            target,
            timeline,
            effectiveNowMs,
            inOwnBurst,
            in BurstOptions,
            leadMs,
            cachedRaidRemainingMs: cachedRaidRemainingMs,
            burstClock: burstClock);
    }

    internal BurstRelativeClock ReadBurstClock(
        ICombatFrame frame,
        EntitySnapshot? target,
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

    private static ulong TriState(bool? value) => value switch
    {
        false => 1UL,
        true => 2UL,
        _ => 0UL,
    };

    private static (int Hits, bool PreferAreaSpenders) NearbyTargets(ICombatFrame frame)
    {
        if (frame.AoeDisabled || frame.Player.PositionYalms is not { } position)
            return default;

        var bossBattle = frame.Encounter is { InCombat: true, InBossBattle: true, DutyState: DutyState.InProgress };
        var circle = new AoeCircle(position, CircleRadius);
        var hits = 0;
        var includesBoss = false;
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (!TargetQuery.CanBeHitByAoe(entity) || !circle.Contains(entity))
                continue;

            hits++;
            includesBoss |= bossBattle
                && entity is { CurrentHp: > 1, IsDummy: not true, HasIgnoreMarker: false }
                && TargetQuery.IsBossOrHighEndTarget(frame, in entity);
        }

        // 同时命中首领与多个目标时，优先对部位和小怪分摊兽魂伤害。
        return (hits, includesBoss && hits >= 3);
    }
}
