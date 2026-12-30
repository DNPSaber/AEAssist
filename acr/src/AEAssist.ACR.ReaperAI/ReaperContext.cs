using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Reaper;
using static AEAssist4.Jobs.Reaper.ReaperActions;
using static AEAssist4.Jobs.Reaper.ReaperJobFacts;

namespace AEAssist.ACR.ReaperAI;

/// <summary>钐镰客单帧 GCD 栈上求值上下文（轻量帧核与按需只读属性，零堆分配）。</summary>
internal readonly ref struct ReaperGcdContext(
    ICombatFrame frame,
    ICallbackContext? callbackContext,
    ReaperPolicy policy,
    byte level,
    ReaperGauge gauge,
    EntitySnapshot target,
    ulong? native,
    GcdEvalMode evalMode)
{
    public readonly ICombatFrame Frame = frame;
    public readonly ICallbackContext? CallbackContext = callbackContext;
    public readonly ReaperPolicy Policy = policy;
    public readonly byte Level = level;
    public readonly ReaperGauge Gauge = gauge;
    public readonly EntitySnapshot Target = target;
    public readonly ulong? Native = native;
    public readonly GcdEvalMode EvalMode = evalMode;

    public bool Forecast => EvalMode != GcdEvalMode.Execute;
    public ActionTarget Hostile => ActionTarget.ForObjectId(Target.ObjectId);
    public float? Distance => FrameQuery.HitboxDistanceYalms(Frame.Player, Target);
    public bool WithinMelee => ReaperPolicy.CanReach(Frame, Slice, Target, Distance is <= MeleeRange);
    public bool WithinRanged => Distance is <= RangedRange;
    public bool Moving => EvalMode != GcdEvalMode.ForecastUnconstrained && FrameQuery.CannotHardcast(Frame);
    public bool CannotCastCommunio => EvalMode != GcdEvalMode.ForecastUnconstrained
        && HardcastGuard.CannotHardcast(Frame, 1_300L, Policy.TrackerSnapshot.LastCastCancelledAtMs);

    public bool SaveBurst => !Frame.DungeonSaveBurstDisabled;
    public DungeonPackMetrics Pack => Policy.MeasureTrashCached(Frame, in Target);
    public bool SaveTrashBurst => Pack.IsDungeonTrash && SaveBurst;
    public bool BossNearlyDead => DungeonTrashQuery.IsDyingDungeonBoss(Frame, in Target, FightRemainingMs);
    public bool PackDying
    {
        get
        {
            var pack = Pack;
            return DungeonTrashQuery.IsDyingDungeonPackOrBoss(Frame, in Target, in pack, FightRemainingMs);
        }
    }
    public bool IsDyingNonBossTarget => TargetQuery.IsDyingNonBossTarget(in Target);
    public bool IsDyingSingleNonBossAdd => IsDyingNonBossTarget && CircleHits <= 1 && ConeHits <= 1;

    public int CircleHits => Frame.AoeDisabled
        ? 0
        : TargetQuery.CountHostileInCircle(Frame.Entities.Span, Frame.Player.PositionYalms, CircleRadius);

    // 关闭 AoE 时 CircleHits 归零只服务于群攻阈值；非群攻爆发判断需要真实近敌数。
    public bool HasNearbyHostileInCircle => CircleHits > 0
        || (Frame.AoeDisabled && Frame.Player.PositionYalms is { } position
            && TargetQuery.CountHostileInCircle(Frame.Entities.Span, position, CircleRadius) > 0);

    public int ConeHits => Frame.AoeDisabled
        ? 0
        : ReaperPolicy.CountHostileInCone(Frame, Target, ConeRange, ConeHalfAngleRadians);

    public long NowMs => Policy.TimelineNowMs(Frame);
    public long CombatElapsedMs => Frame.Encounter.CombatElapsedMs is { } ms ? Math.Max(0, ms) : NowMs;
    public long FightRemainingMs => Policy.RefreshTimeline().FightRemainingMs(NowMs);
    public long DowntimeInMs
    {
        get
        {
            var timelineDowntime = Policy.RefreshTimeline().NextDowntimeInMs(NowMs);
            if (Frame.WorldHints.IsAvailable && Frame.WorldHints.NextDowntimeInMs is >= 0 and var hintDowntime)
                return Math.Min(timelineDowntime, hintDowntime);
            return timelineDowntime;
        }
    }

    public long NextAllowedBurst
    {
        get
        {
            var timeline = Policy.RefreshTimeline();
            return timeline.HasBurstWindows && !timeline.IsBurstAllowed(NowMs)
                ? timeline.NextAllowedBurstInMs(NowMs)
                : long.MaxValue;
        }
    }

    public bool FightEnding => FightRemainingMs <= ReaperPolicy.FightEndDumpMs;
    public bool DowntimeSoon => DowntimeInMs is > 0 and <= ReaperPolicy.DowntimeDumpMs;
    public bool DowntimeBurstHold => DowntimeInMs is > 0 and <= ReaperPolicy.DowntimeBurstHoldMs;
    public bool TimelineBurstHold => Policy.IsTimelineBurstHeld(NowMs, FightRemainingMs);

    public long GcdMs => ReaperPolicy.GcdDuration(Frame);
    public long GcdLeadMs => Math.Max(0, Frame.ExecutionWindow.GcdRemainingMs ?? 0);
    public long NextGcdMs => Forecast ? GcdLeadMs : 0;
    public long MovingDurationMs => Policy.Motion.MovingDurationMs(Frame);
    public long OutOfConeDurationMs => Policy.TrackerSnapshot.OutOfConeDurationMs(Frame);
    public long ArcaneCircleLeft => ReaperPolicy.Remaining(Frame, ArcaneCircleStatus);
    public long AllyRaidBuffLeft => Policy.ReadRaidBuffRemainingCached(Frame, Target.ObjectId);
    public long GluttonyCd => ReaperPolicy.GluttonyCooldown(Frame);
    public bool HasIdealHost => ReaperPolicy.HasStatus(Frame, IdealHostStatus);
    public bool HasPerfectioOcculta => ReaperPolicy.HasStatus(Frame, PerfectioOccultaStatus);
    public bool HasSoulsow => ReaperPolicy.HasStatus(Frame, SoulsowStatus);
    public bool HasEnhancedHarpe => ReaperPolicy.HasStatus(Frame, EnhancedHarpeStatus);

    public bool ApproachingMeleeSoon =>
        Policy.TrackerSnapshot.MeleeEngagement.IsApproachingMeleeSoon(in Target, Distance, MeleeRange);

    public bool AllowSingleTargetMidRangeWhorl =>
        Policy.TrackerSnapshot.MeleeEngagement.ShouldAllowLowPotencyRangedFiller(
            Frame, in Target, Distance, DowntimeInMs, autoRangedFillerEnabled: true, MeleeRange);

    public bool AllowHardcastHarpe
    {
        get
        {
            if (HardcastGuard.CannotHardcast(Frame, 1_300L, Policy.TrackerSnapshot.LastCastCancelledAtMs)
                || Policy.Motion.MovedRecently(Frame, 150))
            {
                return false;
            }

            var enabled = SettingQuery.ReadBoolOrDefault(CallbackContext, ReaperSettings.AutoRangedFiller, true);
            if (!enabled)
                return false;

            // 机制避险正在驱动近战自动贴近回圈时让出静止读条勾刃，避免读条反向锁死 AutoApproachTargetInCombat；
            // 真实强制远离（活跃机制期间 IsMoveToAddOnly=false）、Boss 即将上天/斩杀与强化勾刃瞬发不受影响。
            var imminentFlush = DowntimeInMs is > 0 and <= MeleeEngagementSnapshot.ImminentDowntimeFlushMs
                || FrameQuery.HpPercent(Target) is <= 1;
            if (!imminentFlush && IsMechanicsApproaching(Frame))
                return false;

            return Policy.TrackerSnapshot.MeleeEngagement.ShouldAllowLowPotencyRangedFiller(
                Frame, in Target, Distance, DowntimeInMs, enabled, MeleeRange);
        }
    }

    private static bool IsMechanicsApproaching(ICombatFrame frame)
    {
        var hints = frame.WorldHints;
        if (!hints.IsAvailable)
            return false;

        if (hints.CasterMobility is { IsAvailable: true, IsMoveToAddOnly: true } mobility
            && (mobility.RequiredMoveDistanceYalms > 0.35f
                || (mobility.RequiredMoveDistanceYalms == 0f && mobility.RequiredMoveDurationMs > 60)))
        {
            return true;
        }

        if (hints.MovementPlan is { IsAvailable: true, SegmentCount: > 0 } plan)
        {
            var first = plan.GetSegment(0);
            if ((first.Flags & MovementSegmentFlags.IsAddRangeOnly) != 0
                && first.StartEarliestMs <= 250
                && first.DistanceYalms > 0.35f)
            {
                return true;
            }
        }

        return false;
    }
    public bool HasImmortalSacrifice => ReaperPolicy.HasStatus(Frame, ImmortalSacrificeStatus);
    public long BloodsownRemaining => ReaperPolicy.Remaining(Frame, BloodsownCircleStatus);

    public bool InBurst =>
        ArcaneCircleLeft > NextGcdMs
        || AllyRaidBuffLeft > NextGcdMs
        || Policy.RefreshTimeline().CurrentAllowedBurstEndMs(NowMs + GcdLeadMs) is not null;

    public long ArcaneCircleCd => ReaperPolicy.ArcaneCircleCooldown(Frame);
    public BurstWindowSnapshot BurstClock => Policy.ReadBurstWindow(
        Frame,
        in Target,
        NowMs,
        ArcaneCircleLeft > 0,
        AllyRaidBuffLeft);
    public long DdRemaining => ReaperPolicy.RemainingOnTarget(Frame, Target.ObjectId, DeathsDesignStatus);

    public bool RecentlyAppliedDd =>
        FrameQuery.RecentlyUsedAction(Frame, ShadowOfDeath.Key, 900)
        || FrameQuery.RecentlyUsedAction(Frame, WhorlOfDeath.Key, 900);

    public bool Enshrouded => ReaperPolicy.HasStatus(Frame, EnshroudedStatus) && Gauge.LemureShroud > 0;
    public bool HasExecutioner => ReaperPolicy.HasStatus(Frame, ExecutionerStatus);
    public bool HasSoulReaver => ReaperPolicy.HasStatus(Frame, SoulReaverStatus);
    public bool IsPostComboLocked => Enshrouded || HasExecutioner || HasSoulReaver;
    public bool PendingEnshroud => !Enshrouded && ReaperPolicy.IsEnshroudPending(Frame);
    public bool PendingReaverOrExecutioner => !HasExecutioner && !HasSoulReaver && ReaperPolicy.IsReaverOrExecutionerPending(Frame);
    public long PerfectioLeft => ReaperPolicy.Remaining(Frame, PerfectioParataStatus);
    public byte PlayerSector => ReaperPositional.EvaluatePlayerSector(Frame.Player, in Target);

    /// <summary>构造零分配栈上微前瞻快照。</summary>
    public ReaperMiniState BuildMiniState(ActionStateSnapshot? soulSliceState = null) =>
        ReaperMicroRollout.FromGcdContext(in this, soulSliceState ?? FrameQuery.Action(Frame, SoulSlice.Key));

    /// <summary>按需计算当前帧的策略配置与魂衣预算计划（栈上值类型，零堆分配）。</summary>
    public ReaperBudgetPlan EvaluatePlan()
    {
        var acCd = ArcaneCircleCd;
        var acLeft = ArcaneCircleLeft;
        var burstClock = BurstClock;
        return ReaperBudget.Evaluate(
            Frame,
            CallbackContext,
            Level,
            in Gauge,
            in burstClock,
            CombatElapsedMs,
            acCd,
            acLeft,
            GluttonyCd,
            DdRemaining,
            NextAllowedBurst,
            FightRemainingMs,
            DowntimeInMs,
            InBurst,
            FightEnding,
            DowntimeSoon,
            TimelineBurstHold,
            DowntimeBurstHold,
            Enshrouded,
            BloodsownRemaining > 0,
            HasImmortalSacrifice,
            HasIdealHost,
            PerfectioLeft > 0);
    }
}

/// <summary>钐镰客单帧 oGCD 栈上求值上下文（轻量帧核与按需只读属性，零堆分配）。</summary>
internal readonly ref struct ReaperOgcdContext(
    ICombatFrame frame,
    ICallbackContext? context,
    ReaperPolicy policy,
    byte level,
    ReaperGauge gauge,
    EntitySnapshot target,
    ulong? native)
{
    public readonly ICombatFrame Frame = frame;
    public readonly ICallbackContext? Context = context;
    public readonly ReaperPolicy Policy = policy;
    public readonly byte Level = level;
    public readonly ReaperGauge Gauge = gauge;
    public readonly EntitySnapshot Target = target;
    public readonly ulong? Native = native;

    public ActionTarget Hostile => ActionTarget.ForObjectId(Target.ObjectId);
    public float? Distance => FrameQuery.HitboxDistanceYalms(Frame.Player, Target);
    public bool WithinMelee => ReaperPolicy.CanReach(Frame, Slice, Target, Distance is <= MeleeRange);
    public bool WithinRanged => Distance is <= RangedRange;
    public bool ApproachingMeleeSoon =>
        Policy.TrackerSnapshot.MeleeEngagement.IsApproachingMeleeSoon(in Target, Distance, MeleeRange);

    public bool SaveBurst => !Frame.DungeonSaveBurstDisabled;
    public DungeonPackMetrics Pack => Policy.MeasureTrashCached(Frame, in Target);
    public bool BossNearlyDead => DungeonTrashQuery.IsDyingDungeonBoss(Frame, in Target, FightRemainingMs);
    public bool PackDying
    {
        get
        {
            var pack = Pack;
            return DungeonTrashQuery.IsDyingDungeonPackOrBoss(Frame, in Target, in pack, FightRemainingMs);
        }
    }
    public bool IsDyingNonBossTarget => TargetQuery.IsDyingNonBossTarget(in Target);
    public bool IsDyingSingleNonBossAdd => IsDyingNonBossTarget && CircleHits <= 1 && ConeHits <= 1;
    public bool AutoArcaneCrestEnabled =>
        SettingQuery.ReadBoolOrDefault(Context, ReaperSettings.AutoArcaneCrest, true);
    public long GcdRemainingMs => Math.Max(0L, Frame.ExecutionWindow.GcdRemainingMs ?? 0L);

    public int CircleHits => Frame.AoeDisabled
        ? 0
        : TargetQuery.CountHostileInCircle(Frame.Entities.Span, Frame.Player.PositionYalms, CircleRadius);

    // 关闭 AoE 时 CircleHits 归零只服务于群攻阈值；非群攻爆发判断需要真实近敌数。
    public bool HasNearbyHostileInCircle => CircleHits > 0
        || (Frame.AoeDisabled && Frame.Player.PositionYalms is { } position
            && TargetQuery.CountHostileInCircle(Frame.Entities.Span, position, CircleRadius) > 0);

    public int ConeHits => Frame.AoeDisabled
        ? 0
        : ReaperPolicy.CountHostileInCone(Frame, Target, ConeRange, ConeHalfAngleRadians);

    public long NowMs => Policy.TimelineNowMs(Frame);
    public long CombatElapsedMs => Frame.Encounter.CombatElapsedMs is { } ms ? Math.Max(0, ms) : NowMs;
    public long FightRemainingMs => Policy.RefreshTimeline().FightRemainingMs(NowMs);
    public long DowntimeInMs
    {
        get
        {
            var timelineDowntime = Policy.RefreshTimeline().NextDowntimeInMs(NowMs);
            if (Frame.WorldHints.IsAvailable && Frame.WorldHints.NextDowntimeInMs is >= 0 and var hintDowntime)
                return Math.Min(timelineDowntime, hintDowntime);
            return timelineDowntime;
        }
    }

    public bool FightEnding => FightRemainingMs <= ReaperPolicy.FightEndDumpMs;
    public bool DowntimeSoon => DowntimeInMs is > 0 and <= ReaperPolicy.DowntimeDumpMs;
    public bool DowntimeBurstHold => DowntimeInMs is > 0 and <= ReaperPolicy.DowntimeBurstHoldMs;
    public bool TimelineBurstHold => Policy.IsTimelineBurstHeld(NowMs, FightRemainingMs);

    public long GcdMs => ReaperPolicy.GcdDuration(Frame);
    public long MovingDurationMs => Policy.Motion.MovingDurationMs(Frame);
    public long OutOfConeDurationMs => Policy.TrackerSnapshot.OutOfConeDurationMs(Frame);
    public long GluttonyCd => ReaperPolicy.GluttonyCooldown(Frame);
    public long BloodsownRemaining => ReaperPolicy.Remaining(Frame, BloodsownCircleStatus);
    public long ArcaneCircleLeft => ReaperPolicy.Remaining(Frame, ArcaneCircleStatus);
    public long AllyRaidBuffLeft => Policy.ReadRaidBuffRemainingCached(Frame, Target.ObjectId);

    public bool InBurst =>
        ArcaneCircleLeft > 0
        || AllyRaidBuffLeft > 0
        || Policy.RefreshTimeline().CurrentAllowedBurstEndMs(NowMs) is not null;

    public long ArcaneCircleCd => ReaperPolicy.ArcaneCircleCooldown(Frame);
    public BurstWindowSnapshot BurstClock => Policy.ReadBurstWindow(
        Frame,
        in Target,
        NowMs,
        ArcaneCircleLeft > 0,
        AllyRaidBuffLeft);

    public long NextAllowedBurst
    {
        get
        {
            var timeline = Policy.RefreshTimeline();
            return timeline.HasBurstWindows && !timeline.IsBurstAllowed(NowMs)
                ? timeline.NextAllowedBurstInMs(NowMs)
                : long.MaxValue;
        }
    }

    public long DdRemaining => ReaperPolicy.RemainingOnTarget(Frame, Target.ObjectId, DeathsDesignStatus);
    public bool Enshrouded => ReaperPolicy.HasStatus(Frame, EnshroudedStatus);

    public bool HasReaverOrExecutioner =>
        ReaperPolicy.HasStatus(Frame, SoulReaverStatus)
        || ReaperPolicy.HasStatus(Frame, ExecutionerStatus);

    public bool PendingSoulOrShroudTransition =>
        !Enshrouded
        && !HasReaverOrExecutioner
        && (ReaperPolicy.IsEnshroudPending(Frame) || ReaperPolicy.IsReaverOrExecutionerPending(Frame));

    public bool HasPerfectio => ReaperPolicy.HasStatus(Frame, PerfectioParataStatus);

    /// <summary>构造零分配栈上微前瞻快照。</summary>
    public ReaperMiniState BuildMiniState(ActionStateSnapshot? soulSliceState = null) =>
        ReaperMicroRollout.FromOgcdContext(in this, soulSliceState ?? FrameQuery.Action(Frame, SoulSlice.Key));

    /// <summary>按需计算当前帧的策略配置与魂衣预算计划（栈上值类型，零堆分配）。</summary>
    public ReaperBudgetPlan EvaluatePlan()
    {
        var acCd = ArcaneCircleCd;
        var acLeft = ArcaneCircleLeft;
        var burstClock = BurstClock;
        return ReaperBudget.Evaluate(
            Frame,
            Context,
            Level,
            in Gauge,
            in burstClock,
            CombatElapsedMs,
            acCd,
            acLeft,
            GluttonyCd,
            DdRemaining,
            NextAllowedBurst,
            FightRemainingMs,
            DowntimeInMs,
            InBurst,
            FightEnding,
            DowntimeSoon,
            TimelineBurstHold,
            DowntimeBurstHold,
            Enshrouded,
            BloodsownRemaining > 0,
            ReaperPolicy.HasStatus(Frame, ImmortalSacrificeStatus),
            ReaperPolicy.HasStatus(Frame, IdealHostStatus),
            HasPerfectio);
    }
}
