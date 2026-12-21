using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Machinist;
using static AEAssist.ACR.MachinistAI.MachinistPolicy;

namespace AEAssist.ACR.MachinistAI;

/// <summary>机工士当前目标与原生目标准入只读快照。</summary>
internal readonly record struct MachinistAttackContext(EntitySnapshot Target, byte Level, ulong? NativeTarget);

/// <summary>人偶召唤分派与电能防溢出判定快照。</summary>
internal readonly record struct MachinistQueenDispatch(bool PreventBatteryOvercap, bool SummonNow);

/// <summary>团队辅窗与时间轴爆发窗聚合状态。</summary>
internal readonly record struct MachinistSupportWindow(
    bool HasPartyCoordination,
    bool HasPartyBuffer,
    bool InSupportWindow,
    long TimeToNextSupportMs,
    long SupportRemainingMs = 0,
    long RaidBuffRemainingMs = 0,
    bool SupportBurstAllowed = true);

/// <summary>
/// 机工士单帧零分配策略上下文（<c>readonly ref struct</c>）：仅承载轻量帧核、目标与量谱，
/// 扇形覆盖、4 人本小怪健康度、团辅与时间轴前瞻均按需通过 <c>readonly</c> 属性延迟求值。
/// </summary>
internal readonly ref struct MachinistContext
{
    public const long PartySupportStartMs = 5_000;
    public const long PartySupportDurationMs = 20_000;
    public const long PartySupportEndMs = PartySupportStartMs + PartySupportDurationMs;
    private const long TransitionGraceMs = 1_500;
    internal const long DefaultWeaveLockBudgetMs = 600;

    private static readonly BurstWindowOptions PartyOpenerBurstOptions = new(
        OpenerDelayMs: PartySupportStartMs,
        SelfBurstDurationMs: PartySupportDurationMs,
        CarryHorizonMs: RaidBuffQuery.CycleMs,
        ExcludePlayerSource: true,
        AllowNullBossInHighEndDuty: true,
        TimelineSettleDelayMs: 4_000,
        MinSettledWindowMs: 15_000,
        OwnBurstLeadDelayMs: 4_300);

    private static readonly BurstWindowOptions PartyReburstOptions = new(
        OpenerDelayMs: PartySupportStartMs,
        SelfBurstDurationMs: PartySupportDurationMs,
        CarryHorizonMs: RaidBuffQuery.CycleMs,
        ExcludePlayerSource: true,
        AllowNullBossInHighEndDuty: true,
        TimelineSettleDelayMs: 0,
        MinSettledWindowMs: 15_000,
        OwnBurstLeadDelayMs: 4_300);

    private static readonly BurstWindowOptions SoloBurstOptions = new(
        OpenerDelayMs: PartySupportStartMs,
        SelfBurstDurationMs: PartySupportDurationMs,
        CarryHorizonMs: RaidBuffQuery.CycleMs,
        ExcludePlayerSource: true,
        AllowNullBossInHighEndDuty: true);

    private static readonly uint[] OverheatFollowUpIds =
    [
        MachinistJobFacts.HeatBlast,
        MachinistJobFacts.BlazingShot,
        MachinistJobFacts.AutoCrossbow,
    ];

    private static readonly uint[] HyperchargeFollowUpIds =
    [
        MachinistJobFacts.Hypercharge,
    ];

    private static readonly uint[] ReassembleFollowUpIds =
    [
        MachinistJobFacts.Drill,
        MachinistJobFacts.HotShot,
        MachinistJobFacts.AirAnchor,
        MachinistJobFacts.ChainSaw,
        MachinistJobFacts.Excavator,
        MachinistJobFacts.SpreadShot,
        MachinistJobFacts.Scattergun,
        MachinistJobFacts.CleanShot,
        MachinistJobFacts.HeatedCleanShot,
        MachinistJobFacts.SplitShot,
        MachinistJobFacts.HeatedSplitShot,
        MachinistJobFacts.SlugShot,
        MachinistJobFacts.HeatedSlugShot,
        MachinistJobFacts.Bioblaster,
        MachinistJobFacts.HeatBlast,
        MachinistJobFacts.BlazingShot,
        MachinistJobFacts.AutoCrossbow,
    ];

    private MachinistContext(
        ICombatFrame frame,
        ICallbackContext? callbackContext,
        MachinistPolicy policy,
        MachinistTracker tracker,
        AcrTimelineView timeline,
        GcdEvalMode evalMode,
        long? forecastMs,
        long strategyLeadMs,
        bool isPreview,
        byte level,
        bool hasAttack,
        MachinistAttackContext attack,
        bool hasGauge,
        MachinistGauge gauge)
    {
        Frame = frame;
        CallbackContext = callbackContext;
        Policy = policy;
        Tracker = tracker;
        Timeline = timeline;
        EvalMode = evalMode;
        ForecastMs = forecastMs;
        StrategyLeadMs = strategyLeadMs;
        IsPreview = isPreview;
        Level = level;
        HasAttack = hasAttack;
        Attack = attack;
        HasGauge = hasGauge;
        Gauge = gauge;
    }

    public ICombatFrame Frame { get; }
    public ICallbackContext? CallbackContext { get; }
    public MachinistPolicy Policy { get; }
    public MachinistTracker Tracker { get; }
    public AcrTimelineView Timeline { get; }
    public GcdEvalMode EvalMode { get; }
    public long? ForecastMs { get; }
    public long StrategyLeadMs { get; }
    public bool IsPreview { get; }
    public byte Level { get; }
    public bool HasAttack { get; }
    public MachinistAttackContext Attack { get; }
    public bool HasGauge { get; }
    public MachinistGauge Gauge { get; }

    public bool Forecast => EvalMode != GcdEvalMode.Execute;
    public bool HasLevel => Level > 0;
    public bool CanSubmitGcdWindow => !Tracker.IsCountdownCancelled && Frame.ExecutionWindow.PrePullOpenMs is not > 0 && Frame.ExecutionWindow.CanSubmitGcd;
    public bool CanEvaluateAttackGcd => HasLevel && HasAttack && (Forecast || CanSubmitGcdWindow);
    public bool CanEvaluateCombatOgcd =>
        !Tracker.IsCountdownCancelled
        && Frame.ExecutionWindow.PrePullOpenMs is not > 0
        && Frame.ExecutionWindow.CanSubmitOgcd
        && HasLevel
        && HasAttack;
    public bool IsOverheated => HasGauge && Gauge.IsOverheated;
    public bool Burst => !Frame.BurstDisabled;
    public bool SaveBurst => SettingQuery.ReadBoolOrDefault(CallbackContext, MachinistSettings.DungeonSaveBurst, true);
    public bool WildfireBossOnly => SettingQuery.ReadBoolOrDefault(CallbackContext, MachinistSettings.WildfireBossOnly, false);

    public long NormalGcdMs =>
        Frame.ExecutionWindow.GcdDurationMs is > MachinistJobFacts.BlazingGcdMs and var duration
            ? duration
            : (Tracker.LastNormalGcdMs ?? MachinistJobFacts.BaseGcdMs);
    public long NextGcdMs => Math.Max(0L, ForecastMs ?? Frame.ExecutionWindow.GcdRemainingMs ?? 0);
    public long OgcdNextGcdMs => Frame.ExecutionWindow.GcdRemainingMs ?? MachinistJobFacts.BaseGcdMs;
    public long TimingMarginMs => (Frame.ExecutionWindow.EstimatedLatencyMs ?? 0) + (Frame.ExecutionWindow.SafetyMarginMs ?? 0);

    public long TimelineNowMs => Tracker.TimelineNowMs(Frame);
    public long EffectiveNowMs => TimelineNowMs + Math.Max(0L, StrategyLeadMs);
    public bool TimelineBurstAllowed => Timeline.IsBurstAllowed(EffectiveNowMs);
    public long TimeToAllowedBurstMs => TimelineBurstAllowed ? 0L : Timeline.NextAllowedBurstInMs(EffectiveNowMs);
    public bool IsDotBlacklisted => HasAttack && Timeline.IsDotBlacklisted(Attack.Target.DataId);
    public long FightRemainingMs => Timeline.FightRemainingMs(EffectiveNowMs);
    public long NextDowntimeInMs =>
        !Timeline.HasFacts && Frame.WorldHints is { IsAvailable: true, NextDowntimeInMs: >= 0 and var hintMs }
            ? Math.Max(0L, hintMs - Math.Max(0L, StrategyLeadMs))
            : Timeline.NextDowntimeInMs(EffectiveNowMs);

    public long TargetDespawnRemainingMs =>
        HasAttack && Timeline.TargetDespawnMs(Attack.Target.DataId) is { } despawnMs
            ? Math.Max(0L, despawnMs - EffectiveNowMs)
            : long.MaxValue;

    /// <summary>当前目标剩余可攻击时间（受终战、全员停手、当前目标退场共同约束）。</summary>
    public long TargetRemainingMs => Math.Min(FightRemainingMs, Math.Min(NextDowntimeInMs, TargetDespawnRemainingMs));

    /// <summary>射程内可攻击目标的最长剩余时间，最多到终战或下次全员停手。</summary>
    public long UptimeRemainingMs
    {
        get
        {
            var fightOrDowntimeMs = Math.Min(FightRemainingMs, NextDowntimeInMs);
            var targetRemainingMs = Math.Min(fightOrDowntimeMs, TargetDespawnRemainingMs);
            return HasAttack && targetRemainingMs < fightOrDowntimeMs
                ? MachinistPolicy.ExtendUptime(Frame, Timeline, EffectiveNowMs, Attack.Target.ObjectId, targetRemainingMs, fightOrDowntimeMs)
                : targetRemainingMs;
        }
    }

    public BurstWindowSnapshot BurstClock
    {
        get
        {
            var leadMs = Math.Max(0L, StrategyLeadMs);
            var rawRaidBuffRemainingMs = HasAttack
                ? Policy.GetRaidBuffRemainingMs(Frame, Attack.Target.ObjectId, IsPreview)
                : 0L;
            var ownAnchor = WildfireUp;
            var cycleCd = Level >= MachinistJobFacts.BarrelStabilizerLevel
                ? BarrelState?.CooldownRemainingMs
                : WildfireState?.CooldownRemainingMs;
            long? ownCycleCd = cycleCd is >= 0 and < long.MaxValue ? cycleCd : null;
            EntitySnapshot? target = HasAttack ? Attack.Target : null;
            ref readonly var options = ref (!Policy.HasPartyBuffer(Frame, IsPreview)
                ? ref SoloBurstOptions
                : ref (TimelineNowMs < 25_000
                    ? ref PartyOpenerBurstOptions
                    : ref PartyReburstOptions));
            return BurstWindowSnapshot.Read(
                Frame,
                target,
                Timeline,
                TimelineNowMs,
                Tracker.BurstCadence,
                ownAnchor,
                ownCycleCd,
                in options,
                leadMs: leadMs,
                cachedRaidRemainingMs: rawRaidBuffRemainingMs);
        }
    }

    public MachinistSupportWindow SupportWindow
    {
        get
        {
            var snap = BurstClock;
            var hasPartyBuffer = Policy.HasPartyBuffer(Frame, IsPreview);
            var hasTimelineBurstWindows = snap.Source == BurstSource.Timeline || Timeline.HasBurstWindows;
            var hasPartyCoordination = hasPartyBuffer || hasTimelineBurstWindows;
            var raidBuffRemainingMs = snap.ActiveRaidBuffRemainingMs;
            if (snap.Source == BurstSource.Timeline)
            {
                var inTlSupport = snap.InActiveBurst || raidBuffRemainingMs > 0;
                var tlTimeToNext = inTlSupport
                    ? 0L
                    : Math.Min(snap.UntilNextBurstMs, snap.ExpectedInMs ?? long.MaxValue);
                var tlSupportRemaining = inTlSupport
                    ? Math.Max(snap.InActiveBurst ? snap.RemainingMs : 0L, raidBuffRemainingMs)
                    : 0L;
                var tlSupportAllowed = inTlSupport
                    || (tlTimeToNext < long.MaxValue && Timeline.IsBurstAllowed(EffectiveNowMs + tlTimeToNext));
                return new(
                    hasPartyCoordination,
                    hasPartyBuffer,
                    inTlSupport,
                    tlTimeToNext,
                    tlSupportRemaining,
                    raidBuffRemainingMs,
                    tlSupportAllowed);
            }

            var inSupportWindow = snap.ActiveRaidBuffRemainingMs > 0 || (hasPartyBuffer && snap.InActiveBurst);
            var supportRemainingMs = inSupportWindow
                ? Math.Max(snap.ActiveRaidBuffRemainingMs, snap.RemainingMs)
                : 0L;
            var timeToNextSupportMs = inSupportWindow
                ? 0L
                : (hasPartyBuffer
                    ? Math.Min(snap.UntilNextBurstMs, snap.ExpectedInMs ?? long.MaxValue)
                    : (snap.ExpectedInMs ?? long.MaxValue));
            return new(
                hasPartyCoordination,
                hasPartyBuffer,
                inSupportWindow,
                timeToNextSupportMs,
                supportRemainingMs,
                raidBuffRemainingMs,
                SupportBurstAllowed: true);
        }
    }

    public DungeonPackMetrics Pack
    {
        get
        {
            if (!HasAttack)
                return new(false, 0, 100f, 100f);

            var target = Attack.Target;
            return Policy.MeasurePack(Frame, in target, IsPreview);
        }
    }

    public MachinistConeCoverage Coverage
    {
        get
        {
            if (!HasAttack || Frame.AoeDisabled)
                return default;

            var attack = Attack;
            return Policy.MeasureCurrentCone(Frame, in attack, IsPreview);
        }
    }

    public long ReassembleRemainingMs =>
        FrameQuery.OwnedStatusRemaining(Frame, Frame.Player.ObjectId, MachinistJobFacts.Reassembled) ?? 0;

    public bool Reassembled => ReassembleRemainingMs > (ForecastMs ?? 0);
    public bool ReassemblePending =>
        !Reassembled
        && !Tracker.IsReassembleTransitionSettled(Frame, TransitionGraceMs)
        && PendingEffectQuery.IsTransitionPending(
            Frame, MachinistActions.Reassemble.Key, TransitionGraceMs, ReassembleFollowUpIds);
    public bool EffectiveReassembled => Reassembled || ReassemblePending;

    public bool HyperchargePending =>
        !IsOverheated
        && PendingEffectQuery.IsTransitionPending(
            Frame, MachinistActions.Hypercharge.Key, TransitionGraceMs, OverheatFollowUpIds);

    public bool IsLastOverheatStackSpent => Tracker.IsLastOverheatStackSpent(Frame);

    public long FullMetalRemainingMs =>
        FrameQuery.OwnedStatusRemaining(Frame, Frame.Player.ObjectId, MachinistJobFacts.FullMetalMachinist) ?? 0;

    public bool FullMetal =>
        HasAttack
        && FullMetalRemainingMs > (ForecastMs ?? 0)
        && ReadyForGcd(Frame, MachinistActions.FullMetal, Attack.NativeTarget, ForecastMs);

    public bool EndDumpFullMetal => UptimeRemainingMs <= DowntimeFullMetalDumpMs;

    public bool HoldFullMetalForSupport
    {
        get
        {
            if (EndDumpFullMetal)
                return false;

            var support = SupportWindow;
            var waitMs = support.TimeToNextSupportMs;
            return support.HasPartyCoordination
                && !support.InSupportWindow
                && waitMs > 0
                && waitMs <= SupportLeadDeferMs
                && waitMs < UptimeRemainingMs - NormalGcdMs
                && FullMetalRemainingMs > Math.Max(0L, StrategyLeadMs) + waitMs + NormalGcdMs;
        }
    }

    public long ComboDeadlineMs => NextGcdMs + NormalGcdMs + TimingMarginMs;

    public ActionCatalogEntry? Filler => HasAttack ? ResolveFiller(Frame, NextGcdMs, Attack.NativeTarget) : null;

    public bool FillerReady => Filler is { } entry && ReadyForGcd(Frame, entry, Attack.NativeTarget, ForecastMs);

    public bool IsDungeonTrash => Pack.IsDungeonTrash && SaveBurst;

    public bool SaveDyingTrash => IsDungeonTrash && Pack.IsDyingPack();

    public long FreeHeatRemainingMs =>
        FrameQuery.OwnedStatusRemaining(Frame, Frame.Player.ObjectId, MachinistJobFacts.Hypercharged) ?? 0;

    public bool FreeHeat => FreeHeatRemainingMs > 0;

    public bool OgcdFullMetal => HasSelfStatus(Frame, MachinistJobFacts.FullMetalMachinist);

    public bool ProtectReassemble =>
        ReassembleRemainingMs > Math.Max(0L, Frame.ExecutionWindow.GcdRemainingMs ?? 0)
        || ReassemblePending;

    public bool CanHeat =>
        HasGauge
        && Gauge is { IsOverheated: false } heat
        && !ProtectReassemble
        && !PendingEffectQuery.IsActionOnDebounce(Frame, MachinistActions.Hypercharge.Key, TransitionGraceMs)
        && (FreeHeat || heat.Heat >= MachinistJobFacts.HeatCost)
        && Ready(Frame, MachinistActions.Hypercharge);

    public bool WildfireUp =>
        HasAttack
        && (Tracker.IsWildfireActiveOn(Frame, Attack.Target.ObjectId)
            || Tracker.IsPendingWildfireAfterDeath(Frame, Attack.Target.ObjectId, TransitionGraceMs));

    public bool WildfirePairReady
    {
        get
        {
            if (!HasAttack || Frame.ExecutionWindow.GcdDurationMs is not > 0)
                return false;

            var now = Frame.Header.SampledAtMs;
            var target = Attack.Target.ObjectId;
            if (Tracker.IsWildfirePairPendingOn(target, now))
                return Tracker.WildfireRemainingOn(target, now) > Math.Max(0L, Frame.ExecutionWindow.GcdRemainingMs ?? 0);

            return !Tracker.HasSettledWildfireOn(target, now)
                && Tracker.IsPendingWildfireAfterDeath(Frame, target, TransitionGraceMs)
                && PendingEffectQuery.IsTransitionPending(Frame, MachinistActions.Wildfire.Key, TransitionGraceMs, HyperchargeFollowUpIds);
        }
    }

    public bool AllowWildfire =>
        HasAttack
        && Burst
        && !SaveDyingTrash
        && TargetRemainingMs >= DowntimeWildfireMinMs
        && (Attack.Target.IsBoss == true || !WildfireBossOnly);

    public ActionStateSnapshot? WildfireState => FrameQuery.Action(Frame, MachinistActions.Wildfire.Key);
    public ActionStateSnapshot? BarrelState => FrameQuery.Action(Frame, MachinistActions.Barrel.Key);

    public bool WildfireReady =>
        AllowWildfire && TimelineBurstAllowed && Ready(WildfireState, MachinistActions.Wildfire, Attack.NativeTarget);

    public long WildfireLeadMs =>
        Math.Max(WildfireState?.CooldownRemainingMs ?? 0, TimeToAllowedBurstMs);

    public bool WildfireSoon
    {
        get
        {
            var fightRemainingMs = FightRemainingMs;
            var dumpingAtEnd = fightRemainingMs >= DowntimeHeatMinMs && fightRemainingMs <= DowntimeAbilityDumpMs;
            if (!AllowWildfire || dumpingAtEnd)
                return false;

            var leadMs = WildfireLeadMs;
            return leadMs > 0 && leadMs <= (long)Math.Round(MachinistTuning.Active.WildfireHeatReserveMs)
                && leadMs + DowntimeWildfireMinMs <= TargetRemainingMs
                && Timeline.IsBurstAllowed(TimelineNowMs + leadMs)
                && WildfireState is
                {
                    Availability: Availability.Available,
                    IsUnlocked: true,
                    ResolvedId: MachinistJobFacts.Wildfire,
                } wf
                && AcceptsTarget(wf, Attack.NativeTarget);
        }
    }

    public bool ReserveHeat
    {
        get
        {
            if (!WildfireSoon)
                return false;

            var wildfireLeadMs = WildfireLeadMs;
            if (FreeHeat)
            {
                return FreeHeatRemainingMs > wildfireLeadMs + NormalGcdMs
                    && (wildfireLeadMs < MachinistJobFacts.HyperchargeRecastMs
                        || (HasGauge && Gauge.Heat < MachinistJobFacts.HeatCost));
            }

            return wildfireLeadMs < MachinistJobFacts.HyperchargeRecastMs
                || (HasGauge && Gauge.Heat < 2 * MachinistJobFacts.HeatCost);
        }
    }

    public bool PoolForWildfire =>
        WildfireSoon && !IsOverheated && !WildfireUp && !FreeHeat && !OgcdFullMetal
        && UptimeRemainingMs > DowntimeAbilityDumpMs;

    public bool HoldWildfireForSupport
    {
        get
        {
            var support = SupportWindow;
            var waitMs = support.TimeToNextSupportMs;
            var maxWaitMs = (long)Math.Round(MachinistTuning.Active.BuffDriftWaitMaxMs);
            return support.HasPartyCoordination
                && (Timeline.HasBurstWindows || BurstClock.HasOpenedBurst)
                && !support.InSupportWindow
                && waitMs > 0
                && waitMs <= maxWaitMs
                && waitMs + DowntimeWildfireMinMs < TargetRemainingMs
                && (!FreeHeat || FreeHeatRemainingMs > waitMs + NormalGcdMs)
                && Timeline.IsBurstAllowed(TimelineNowMs + waitMs);
        }
    }

    // 钻头前瞻与野火共用配对条件。仅实际插入时要求当前有可用插槽。
    public bool CanPrepareWildfire => CanHeat && !OgcdFullMetal && WildfireReady && !WildfireUp && !HoldWildfireForSupport;

    public bool PairWithWildfire =>
        CanPrepareWildfire && Frame.ExecutionWindow.GcdRemainingMs is > 0
        && (Frame.ExecutionWindow.RemainingWeaveCapacity >= 2 || Frame.ExecutionWindow.SecondHalfOpen);

    // 爆发药只为当前确实可安排的野火配对让出第一插。
    public bool CanSubmitWildfire =>
        PairWithWildfire && !ComboDuringHeat
        && !PendingEffectQuery.IsActionOnDebounce(Frame, MachinistActions.Wildfire.Key, TransitionGraceMs)
        && !FixedToolReadyBy(Frame, Attack.NativeTarget, Coverage.IsPack, HeatDeadlineMs)
        && !DrillCaps;

    public bool StandaloneHeat =>
        CanHeat && !OgcdFullMetal && !SaveDyingTrash && Frame.ExecutionWindow.GcdRemainingMs is > 0
        && !WildfireReady && !ReserveHeat;

    public long HeatDeadlineMs => OgcdNextGcdMs + HeatSequenceMs + TimingMarginMs;

    public bool ComboDuringHeat => !Coverage.IsPack && ComboExpiresBy(Frame, HeatDeadlineMs);

    public bool WillUseBurstPotion
    {
        get
        {
            var window = Frame.ExecutionWindow;
            if (!Burst || !SettingQuery.ReadBoolOrDefault(CallbackContext, MachinistSettings.Potion, false)
                || window.GcdDurationMs is not > MachinistJobFacts.BlazingGcdMs
                || window.ConfirmedWeaveCount != 0
                || window.SubmittedWeaveReservations != 0
                || IsOverheated || SaveDyingTrash || !TimelineBurstAllowed)
            {
                return false;
            }

            var support = SupportWindow;
            var inBurstWindow = WildfireReady
                || OgcdFullMetal
                || support.InSupportWindow
                || (support.HasPartyCoordination && support.TimeToNextSupportMs <= SupportLeadDeferMs);
            if (!inBurstWindow && !support.HasPartyCoordination)
            {
                var clock = BurstClock;
                inBurstWindow = !clock.HasOpenedBurst || clock.IsWithinBurstWindow(22_000, preStartMs: 2_500);
            }
            if (!inBurstWindow)
                return false;

            var target = Attack.Target;
            return BurstPotionGuard.CanUse(Frame, MachinistActions.Potion.Key, in target, FightRemainingMs, UptimeRemainingMs)
                && !CanSubmitWildfire
                && !Tracker.HasAnyOwnedWildfire(Frame, TransitionGraceMs);
        }
    }

    public bool CanSummon =>
        HasGauge
        && Gauge is { IsRobotActive: false }
        && Gauge.Battery >= MachinistJobFacts.RobotMinimumBattery
        && Ready(Frame, MachinistActions.Robot);

    public MachinistQueenDispatch QueenDispatch
    {
        get
        {
            if (!CanSummon || SaveDyingTrash)
                return default;

            if (!UsesAutomaticBattery(CallbackContext, out var threshold))
                return new(false, Gauge.Battery >= threshold);

            var support = SupportWindow;
            var nextGcd = NextGcd;
            var mini = MachinistMicroRollout.FromContext(in this, nextGcd, support);
            var dispatch = MachinistMicroRollout.EvaluateAutomaticQueen(in mini);
            if (!dispatch.PreventBatteryOvercap)
                return dispatch;

            var summonNow = dispatch.SummonNow || (Burst && support.RaidBuffRemainingMs >= QueenRaidBuffMinMs);
            var nextGcdMs = OgcdNextGcdMs;
            var projectedBattery = mini.Battery + mini.NextGcdBatteryGain;
            if (summonNow && mini.Battery < MachinistJobFacts.GaugeMax
                && (projectedBattery == MachinistJobFacts.GaugeMax
                    || (mini.Battery == 70 && nextGcd == MachinistActions.Excavator && support.InSupportWindow))
                && !mini.WildfireUp && !PairWithWildfire && !mini.IsOverheated
                && mini.EffectiveRemainingMs > DowntimeQueenDumpMs + nextGcdMs
                && TargetRemainingMs > nextGcdMs + NormalGcdMs)
            {
                summonNow = false;
            }

            // 团辅能在第二插开始前到来时，先让枪管占第一插；若爆发药将占满整个插入窗则保住人偶。
            if (projectedBattery > MachinistJobFacts.GaugeMax
                && Frame.ExecutionWindow.RemainingWeaveCapacity >= 2
                && Burst && mini.TimelineBurstAllowed
                && support.TimeToNextSupportMs is > 0
                && support.TimeToNextSupportMs <= (Frame.ExecutionWindow.WeaveLockBudgetMs ?? DefaultWeaveLockBudgetMs)
                && !mini.FreeHeat && !mini.FullMetalReady && Ready(Frame, MachinistActions.Barrel)
                && !WillUseBurstPotion)
            {
                return new(false, summonNow);
            }

            if (!summonNow && Burst && mini.Battery == MachinistJobFacts.RobotMinimumBattery
                && !mini.IsPack && !mini.IsOverheated && !Pack.IsDungeonTrash
                && CanRebuildForSupport(in this))
            {
                summonNow = true;
            }

            return new(true, summonNow);
        }
    }

    public ActionCatalogEntry? NextGcd => HasAttack ? Policy.ForecastNextGcd(in this) : null;

    private long DeferredPairMs => OgcdNextGcdMs + NormalGcdMs;

    public bool CanDeferPairWindow =>
        PairWithWildfire
        && TargetRemainingMs > DowntimeWildfireMinMs + DeferredPairMs
        && (!FreeHeat || FreeHeatRemainingMs > DeferredPairMs)
        && Timeline.IsBurstAllowed(TimelineNowMs + DeferredPairMs);

    public bool CanDeferForDrill =>
        CanDeferPairWindow && !Coverage.IsPack && Attack.Level >= MachinistJobFacts.EnhancedDrillLevel;

    public bool DrillCaps => CanDeferForDrill && DrillCapsBy(Frame, Attack.NativeTarget, HeatDeadlineMs);

    private ActionStateSnapshot? ChargeShotForSimulation(ActionStateSnapshot? state, in ActionCatalogEntry entry) =>
        ActionReadyQuery.TryUnlockedResolved(state, out var actual, Attack.NativeTarget)
        && MachinistActions.Accepts(entry, actual)
        && (!Frame.AoeDisabled || !entry.HasOffensiveAoe(actual))
            ? state
            : null;

    public ActionCatalogEntry? PrepareChargeShot
    {
        get
        {
            if (!CanDeferPairWindow || (!RawFirstReady && !RawSecondReady)
                || !ShouldPrepareChargeShots(
                    ChargeShotForSimulation(FirstCharge, MachinistActions.Gauss),
                    ChargeShotForSimulation(SecondCharge, MachinistActions.Ricochet),
                    OgcdNextGcdMs + TimingMarginMs)
                || PickOverheatGcd(in this, OgcdNextGcdMs) != MachinistActions.HeatShot)
            {
                return null;
            }

            return RawFirstReady && (!RawSecondReady || CompareCharge(FirstCharge!.Value, SecondCharge!.Value) >= 0)
                ? MachinistActions.Gauss
                : MachinistActions.Ricochet;
        }
    }

    public bool HeatFitsRemaining
    {
        get
        {
            var fightRemainingMs = FightRemainingMs;
            var uptimeRemainingMs = UptimeRemainingMs;
            var fightEnding = fightRemainingMs <= uptimeRemainingMs && fightRemainingMs < long.MaxValue;
            if (fightEnding || FreeHeat)
                return uptimeRemainingMs >= DowntimeHeatMinMs;

            var lastHeatShotMs = OgcdNextGcdMs + FirstToLastHeatShotMs + TimingMarginMs;
            return uptimeRemainingMs >= HeatSequenceMs && uptimeRemainingMs > lastHeatShotMs;
        }
    }

    public bool CanStandaloneHeatNow
    {
        get
        {
            if (!StandaloneHeat || !HeatFitsRemaining || IsTool(NextGcd) || ComboDuringHeat)
                return false;

            var nextHeatGcd = PickOverheatGcd(in this, OgcdNextGcdMs);
            if (nextHeatGcd is null)
                return true;

            if (!Coverage.IsPack && Attack.Level >= MachinistJobFacts.EnhancedDrillLevel)
            {
                return !FixedToolReadyBy(Frame, Attack.NativeTarget, aoe: false, HeatDeadlineMs)
                    && !DrillCapsBy(Frame, Attack.NativeTarget, HeatDeadlineMs);
            }

            return PickTool(in this, HeatDeadlineMs, reassembled: false, allowSupportDefer: false) is null;
        }
    }

    public bool NeedsChargeDrain =>
        CanStandaloneHeatNow
        && PickOverheatGcd(in this, OgcdNextGcdMs) == MachinistActions.HeatShot
        && (RawFirstReady || RawSecondReady)
        && ((RawFirstReady && ShouldDrainBeforeOverheat(FirstCharge))
            || (RawSecondReady && ShouldDrainBeforeOverheat(SecondCharge))
            || ShouldPrepareChargeShots(
                ChargeShotForSimulation(FirstCharge, MachinistActions.Gauss),
                ChargeShotForSimulation(SecondCharge, MachinistActions.Ricochet),
                OgcdNextGcdMs + TimingMarginMs));

    public bool WillStandaloneHeat
    {
        get
        {
            if (!CanStandaloneHeatNow || PickOverheatGcd(in this, OgcdNextGcdMs) != MachinistActions.HeatShot)
                return false;

            var drainFirst = RawFirstReady && ShouldDrainBeforeOverheat(FirstCharge);
            var drainSecond = RawSecondReady && ShouldDrainBeforeOverheat(SecondCharge);
            if (!drainFirst && !drainSecond)
                return true;

            if (!WildfireSoon)
                return true;

            var drainWeaves = (drainFirst ? Math.Max(1, (FirstCharge!.Value.CurrentCharges ?? 2) - 1) : 0)
                + (drainSecond ? Math.Max(1, (SecondCharge!.Value.CurrentCharges ?? 2) - 1) : 0);
            var window = Frame.ExecutionWindow;
            var weaveLockMs = window.WeaveLockBudgetMs ?? DefaultWeaveLockBudgetMs;
            // 跨拍后每两次清层占满一拍，余下一次会把超荷推到最后一拍的第二插。
            var remainingDrains = Math.Max(0, drainWeaves - window.RemainingWeaveCapacity);
            var heatWaitMs = window.RemainingWeaveCapacity > drainWeaves
                ? drainWeaves * weaveLockMs
                : OgcdNextGcdMs + remainingDrains / 2 * NormalGcdMs + (1 + remainingDrains % 2) * weaveLockMs;
            return WildfireLeadMs - heatWaitMs >= MachinistJobFacts.HyperchargeRecastMs;
        }
    }

    public ActionStateSnapshot? FirstCharge => FrameQuery.Action(Frame, MachinistActions.Gauss.Key);
    public ActionStateSnapshot? SecondCharge => FrameQuery.Action(Frame, MachinistActions.Ricochet.Key);

    public bool RawFirstReady => HasAttack && Ready(FirstCharge, MachinistActions.Gauss, Attack.NativeTarget, Frame.AoeDisabled);
    public bool RawSecondReady => HasAttack && Ready(SecondCharge, MachinistActions.Ricochet, Attack.NativeTarget, Frame.AoeDisabled);

    public bool FirstReady => RawFirstReady && CanSpendChargeShot(FirstCharge, in this, WillStandaloneHeat);
    public bool SecondReady => RawSecondReady && CanSpendChargeShot(SecondCharge, in this, WillStandaloneHeat);

    public bool CanReassemble
    {
        get
        {
            if (!Burst || IsOverheated || EffectiveReassembled)
                return false;

            var reassemble = FrameQuery.Action(Frame, MachinistActions.Reassemble.Key);
            if (!Ready(reassemble, MachinistActions.Reassemble)
                || !Tracker.IsReassembleAfterCountdownAllowed(Frame.Header.SampledAtMs))
            {
                return false;
            }

            var wildfireLeadMs = WildfireLeadMs;
            var holdReassemble = PoolForWildfire
                && !SupportWindow.InSupportWindow
                && reassemble is { CurrentCharges: 1, MaximumCharges: > 1, NextChargeRemainingMs: { } nextReassembleMs }
                && nextReassembleMs > wildfireLeadMs;
            if (holdReassemble)
                return false;

            var holdReassembleForDungeon = IsDungeonTrash
                && (reassemble is { MaximumCharges: >= 2 } reassembleState
                    ? !(reassembleState.CurrentCharges >= 2
                        || (reassembleState.CurrentCharges == 1
                            && (reassembleState.NextChargeRemainingMs ?? long.MaxValue) <= ReassembleDungeonNearCapMs))
                    : SaveDyingTrash);
            return !holdReassembleForDungeon;
        }
    }

    /// <summary>构建机工士 GCD 单帧求值上下文。</summary>
    public static MachinistContext ForGcd(
        ICombatFrame frame,
        ICallbackContext? callbackContext,
        MachinistPolicy policy,
        MachinistTracker tracker,
        AcrTimelineView timeline,
        GcdEvalMode evalMode,
        long? forecastMs,
        long strategyLeadMs,
        bool isPreview,
        MachinistAttackContext? preResolvedAttack = null,
        EntitySnapshot? aimedAt = null)
    {
        var hasLevel = TryReadLevel(frame, out var level);
        MachinistAttackContext attack = default;
        var hasAttack = false;
        if (hasLevel)
        {
            if (preResolvedAttack is { } pre)
            {
                attack = pre;
                hasAttack = true;
            }
            else if (aimedAt is { } explicitTarget)
            {
                var nativeTarget = explicitTarget.IsHostile == true ? null : (ulong?)explicitTarget.ObjectId;
                attack = new MachinistAttackContext(explicitTarget, level, nativeTarget);
                hasAttack = true;
            }
            else if (TargetQuery.TryAttackTarget(frame, out var target, out var nativeTarget, MachinistJobFacts.WeaponRangeYalms))
            {
                attack = new MachinistAttackContext(target, level, nativeTarget);
                hasAttack = true;
            }
        }

        var gauge = frame.JobGauge?.Machinist ?? default;
        var hasGauge = frame.JobGauge?.Machinist is not null;
        return new MachinistContext(
            frame, callbackContext, policy, tracker, timeline,
            evalMode, forecastMs, strategyLeadMs, isPreview,
            level, hasAttack, attack, hasGauge, gauge);
    }

    /// <summary>构建机工士 oGCD 单帧求值上下文。</summary>
    public static MachinistContext ForOgcd(
        ICombatFrame frame,
        ICallbackContext? callbackContext,
        MachinistPolicy policy,
        MachinistTracker tracker,
        AcrTimelineView timeline,
        EntitySnapshot? aimedAt = null,
        bool isPreview = false)
    {
        var hasLevel = TryReadLevel(frame, out var level);
        EntitySnapshot target = default;
        ulong? nativeTarget = null;
        var hasAttack = false;
        if (hasLevel)
        {
            if (aimedAt is { } explicitTarget)
            {
                target = explicitTarget;
                nativeTarget = explicitTarget.IsHostile == true ? null : (ulong?)explicitTarget.ObjectId;
                hasAttack = true;
            }
            else if (TargetQuery.TryAttackTarget(frame, out target, out nativeTarget, MachinistJobFacts.WeaponRangeYalms))
            {
                hasAttack = true;
            }
        }
        var attack = hasAttack ? new MachinistAttackContext(target, level, nativeTarget) : default;

        var gauge = frame.JobGauge?.Machinist ?? default;
        var hasGauge = frame.JobGauge?.Machinist is not null;
        return new MachinistContext(
            frame, callbackContext, policy, tracker, timeline,
            GcdEvalMode.Execute, forecastMs: null, strategyLeadMs: 0L, isPreview,
            level, hasAttack, attack, hasGauge, gauge);
    }
}
