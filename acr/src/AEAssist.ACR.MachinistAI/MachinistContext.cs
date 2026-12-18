using System.Globalization;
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
    bool InSupportWindow,
    long TimeToNextSupportMs,
    long SupportRemainingMs = 0,
    bool WaitingForDriftedBuff = false);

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

    private static readonly PartyBurstOptions SupportBurstOptions = new(
        ExpectedBuffStartMs: PartySupportStartMs,
        ReactiveBurstEndMs: PartySupportEndMs,
        CarryHorizonMs: RaidBuffQuery.CycleMs,
        TimelineSettledStartMs: PartySupportStartMs,
        MinSettledWindowMs: 15_000,
        OnTimeBurstTailLimitMs: 35_000,
        ExcludePlayerSource: true,
        AllowNullBossInHighEndDuty: true,
        RequireOwnBurstForPhaseFallback: false);

    private static readonly PartyBurstOptions AnchoredSupportBurstOptions = new(
        ExpectedBuffStartMs: 0,
        ReactiveBurstEndMs: PartySupportDurationMs,
        CarryHorizonMs: RaidBuffQuery.CycleMs,
        TimelineSettledStartMs: PartySupportStartMs,
        MinSettledWindowMs: 15_000,
        OnTimeBurstTailLimitMs: 35_000,
        ExcludePlayerSource: true,
        AllowNullBossInHighEndDuty: true,
        RequireOwnBurstForPhaseFallback: false);

    private static readonly uint[] OverheatFollowUpIds =
    [
        MachinistJobFacts.HeatBlast,
        MachinistJobFacts.BlazingShot,
        MachinistJobFacts.AutoCrossbow,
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
    public bool CanSubmitGcdWindow => Frame.ExecutionWindow.PrePullOpenMs is not > 0 && Frame.ExecutionWindow.CanSubmitGcd;
    public bool CanEvaluateAttackGcd => HasLevel && HasAttack && (Forecast || CanSubmitGcdWindow);
    public bool CanEvaluateCombatOgcd => Frame.ExecutionWindow.PrePullOpenMs is not > 0 && HasLevel && HasAttack;
    public bool IsOverheated => HasGauge && Gauge.IsOverheated;
    public bool Burst => !Frame.BurstDisabled;
    public bool SaveBurst => SettingQuery.ReadBoolOrDefault(CallbackContext, MachinistSettings.DungeonSaveBurst, true);
    public bool WildfireBossOnly => SettingQuery.ReadBoolOrDefault(CallbackContext, MachinistSettings.WildfireBossOnly, false);

    public long NormalGcdMs => Math.Max(MachinistJobFacts.BaseGcdMs, Frame.ExecutionWindow.GcdDurationMs ?? 0);
    public long NextGcdMs => Math.Max(0L, ForecastMs ?? Frame.ExecutionWindow.GcdRemainingMs ?? 0);
    public long OgcdNextGcdMs => Frame.ExecutionWindow.GcdRemainingMs ?? MachinistJobFacts.BaseGcdMs;

    public long TimelineNowMs => Tracker.TimelineNowMs(Frame);
    public long EffectiveNowMs => TimelineNowMs + Math.Max(0L, StrategyLeadMs);
    public bool TimelineBurstAllowed => Timeline.IsBurstAllowed(EffectiveNowMs);
    public bool IsDotBlacklisted => HasAttack && Timeline.IsDotBlacklisted(Attack.Target.DataId);
    public long FightRemainingMs => Timeline.FightRemainingMs(EffectiveNowMs);
    public long NextDowntimeInMs => Timeline.NextDowntimeInMs(EffectiveNowMs);

    public long EffectiveRemainingMs
    {
        get
        {
            var effectiveNowMs = EffectiveNowMs;
            var fightRemainingMs = Timeline.FightRemainingMs(effectiveNowMs);
            var nextDowntimeInMs = Timeline.NextDowntimeInMs(effectiveNowMs);
            var targetDespawnRemainingMs = HasAttack && Timeline.TargetDespawnMs(Attack.Target.DataId) is { } despawnMs
                ? Math.Max(0L, despawnMs - effectiveNowMs)
                : long.MaxValue;
            return Math.Min(fightRemainingMs, Math.Min(nextDowntimeInMs, targetDespawnRemainingMs));
        }
    }

    public BurstRelativeClock BurstClock
    {
        get
        {
            var leadMs = Math.Max(0L, StrategyLeadMs);
            var rawRaidBuffRemainingMs = HasAttack
                ? Policy.GetRaidBuffRemainingMs(Frame, Attack.Target.ObjectId, IsPreview)
                : 0L;
            var raidRemainingMs = Math.Max(0L, rawRaidBuffRemainingMs - leadMs);
            var ownAnchor = WildfireUp
                || OgcdFullMetal
                || (FrameQuery.OwnedStatusRemaining(Frame, Frame.Player.ObjectId, BurstPotionGuard.MedicatedStatusId) ?? 0) > 0;
            var wfCd = WildfireState?.CooldownRemainingMs;
            long? ownCycleCd = wfCd is > 0 and < long.MaxValue ? wfCd : null;

            long? expectedInMs = null;
            if (raidRemainingMs <= 0 && HasAttack && !Timeline.HasBurstWindows)
            {
                var initialClock = Tracker.ReadBurstClock(
                    Frame,
                    Timeline,
                    EffectiveNowMs,
                    raidRemainingMs,
                    raidExpectedInMs: null,
                    ownAnchorActive: ownAnchor,
                    ownCycleCooldownRemainingMs: null);
                ref readonly var options = ref (initialClock.IsAnchored && !Timeline.HasBurstWindows
                    ? ref AnchoredSupportBurstOptions
                    : ref SupportBurstOptions);
                var target = Attack.Target;
                var raid = PartyBurstWindow.Read(
                    Frame,
                    target,
                    Timeline,
                    EffectiveNowMs,
                    inOwnBurst: ownAnchor,
                    in options,
                    leadMs: leadMs,
                    cachedRaidRemainingMs: rawRaidBuffRemainingMs,
                    burstClock: initialClock);
                if (raid.RemainingMs > 0)
                    raidRemainingMs = raid.RemainingMs;
                expectedInMs = raid.ExpectedInMs;
            }

            return Tracker.ReadBurstClock(
                Frame,
                Timeline,
                EffectiveNowMs,
                raidRemainingMs,
                expectedInMs,
                ownAnchor,
                ownCycleCd);
        }
    }

    public MachinistSupportWindow SupportWindow
    {
        get
        {
            var effectiveNowMs = EffectiveNowMs;
            var leadMs = Math.Max(0L, StrategyLeadMs);
            var hasPartyBuffer = Policy.HasPartyBuffer(Frame, IsPreview);
            var hasTimelineBurstWindows = Timeline.HasBurstWindows;
            var hasPartyCoordination = hasPartyBuffer || hasTimelineBurstWindows;
            var rawRaidBuffRemainingMs = HasAttack
                ? Policy.GetRaidBuffRemainingMs(Frame, Attack.Target.ObjectId, IsPreview)
                : 0L;
            var raidBuffRemainingMs = Math.Max(0L, rawRaidBuffRemainingMs - leadMs);

            var partyClock = hasPartyBuffer
                ? Tracker.ReadBurstClock(
                    Frame,
                    timeline: null,
                    effectiveNowMs,
                    raidBuffRemainingMs,
                    raidExpectedInMs: null,
                    ownAnchorActive: false,
                    ownCycleCooldownRemainingMs: null)
                : default;

            var cycleInSupport = false;
            var cycleTimeToNextSupport = long.MaxValue;
            var supportRemainingMs = raidBuffRemainingMs;
            var waitingForDriftedBuff = false;
            if (hasPartyBuffer && HasAttack)
            {
                ref readonly var options = ref (partyClock.IsAnchored
                    ? ref AnchoredSupportBurstOptions
                    : ref SupportBurstOptions);
                var target = Attack.Target;
                var raid = PartyBurstWindow.Read(
                    Frame,
                    target,
                    timeline: null,
                    effectiveNowMs,
                    inOwnBurst: WildfireUp || OgcdFullMetal,
                    in options,
                    leadMs: leadMs,
                    cachedRaidRemainingMs: rawRaidBuffRemainingMs,
                    burstClock: partyClock);
                if (raid.RemainingMs > 0)
                {
                    cycleInSupport = true;
                    cycleTimeToNextSupport = 0L;
                    supportRemainingMs = Math.Max(supportRemainingMs, raid.RemainingMs);
                }
                else if (raid.ExpectedInMs is { } exp)
                {
                    cycleTimeToNextSupport = exp;
                }

                var driftWaitMs = (long)Math.Round(MachinistTuning.Active.BuffDriftWaitMaxMs);
                if (!hasTimelineBurstWindows
                    && driftWaitMs > 0
                    && raidBuffRemainingMs <= 0
                    && partyClock.IsAnchored
                    && partyClock.HasObservedBurst
                    && partyClock.SinceLastBurstStartMs is >= 0 and var since)
                {
                    var driftPhase = (since + leadMs) % RaidBuffQuery.CycleMs;
                    if (driftPhase <= driftWaitMs && EffectiveRemainingMs > DowntimeWildfireMinMs + driftWaitMs)
                    {
                        waitingForDriftedBuff = true;
                        cycleInSupport = false;
                        supportRemainingMs = 0L;
                        cycleTimeToNextSupport = Math.Max(1L, driftWaitMs - driftPhase);
                    }
                }
            }

            var timelineClock = !hasPartyBuffer && hasTimelineBurstWindows
                ? Tracker.ReadBurstClock(
                    Frame,
                    Timeline,
                    effectiveNowMs,
                    raidBuffRemainingMs,
                    raidExpectedInMs: null,
                    ownAnchorActive: false,
                    ownCycleCooldownRemainingMs: null)
                : default;
            var timelineInBurst = !hasPartyBuffer && hasTimelineBurstWindows && timelineClock.InActiveBurst;
            var timelineTimeToNextBurst = !hasPartyBuffer && hasTimelineBurstWindows
                ? (timelineInBurst ? 0L : timelineClock.UntilNextBurstStartMs)
                : long.MaxValue;
            if (!hasPartyBuffer && timelineInBurst)
            {
                var burstEnd = Timeline.CurrentAllowedBurstEndMs(effectiveNowMs);
                var tlRem = burstEnd is { } end ? Math.Max(1L, end - effectiveNowMs) : PartySupportDurationMs;
                supportRemainingMs = Math.Max(supportRemainingMs, tlRem);
            }

            var inSupportWindow = raidBuffRemainingMs > 0 || cycleInSupport || (!hasPartyBuffer && timelineInBurst);
            var timeToNextSupportMs = raidBuffRemainingMs > 0
                ? 0L
                : hasPartyBuffer
                    ? cycleTimeToNextSupport
                    : timelineTimeToNextBurst;
            return new(
                hasPartyCoordination,
                inSupportWindow,
                timeToNextSupportMs,
                inSupportWindow ? supportRemainingMs : 0L,
                waitingForDriftedBuff);
        }
    }

    public bool HasPartyCoordination => SupportWindow.HasPartyCoordination;
    public bool InSupportWindow => SupportWindow.InSupportWindow;
    public long TimeToNextSupportMs => SupportWindow.TimeToNextSupportMs;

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

    public bool EndDumpFullMetal => EffectiveRemainingMs <= DowntimeFullMetalDumpMs;

    public bool HoldFullMetalForSupport
    {
        get
        {
            if (EndDumpFullMetal)
                return false;

            var support = SupportWindow;
            var deferMs = (long)Math.Round(MachinistTuning.Active.SupportLeadDeferMs);
            var waitMs = support.WaitingForDriftedBuff
                ? support.TimeToNextSupportMs
                : (support.TimeToNextSupportMs is > 0 && support.TimeToNextSupportMs <= deferMs ? support.TimeToNextSupportMs : 0L);
            return support.HasPartyCoordination
                && !support.InSupportWindow
                && waitMs > 0
                && waitMs < EffectiveRemainingMs - NormalGcdMs
                && FullMetalRemainingMs > waitMs + NormalGcdMs;
        }
    }

    public long ComboDeadlineMs =>
        NextGcdMs + NormalGcdMs + (Frame.ExecutionWindow.EstimatedLatencyMs ?? 0) + (Frame.ExecutionWindow.SafetyMarginMs ?? 0);

    public ActionCatalogEntry? Filler => HasAttack ? ResolveFiller(Frame, NextGcdMs, Attack.NativeTarget) : null;

    public bool FillerReady => Filler is { } entry && ReadyForGcd(Frame, entry, Attack.NativeTarget, ForecastMs);

    public bool IsDungeonTrash => Pack.IsDungeonTrash && SaveBurst;

    public bool SaveDyingTrash => IsDungeonTrash && Pack.IsDyingPack();

    public long FreeHeatRemainingMs =>
        FrameQuery.OwnedStatusRemaining(Frame, Frame.Player.ObjectId, MachinistJobFacts.Hypercharged) ?? 0;

    public bool FreeHeat => FreeHeatRemainingMs > 0;

    public bool OgcdFullMetal => !Frame.AoeDisabled && HasSelfStatus(Frame, MachinistJobFacts.FullMetalMachinist);

    public bool CanHeat =>
        HasGauge
        && Gauge is { IsOverheated: false } heat
        && !PendingEffectQuery.IsActionOnDebounce(Frame, MachinistActions.Hypercharge.Key, TransitionGraceMs)
        && (FreeHeat || heat.Heat >= MachinistJobFacts.HeatCost)
        && Ready(Frame, MachinistActions.Hypercharge);

    public bool WildfireUp =>
        HasAttack
        && (Tracker.IsWildfireActiveOn(Attack.Target.ObjectId, Frame.Header.SampledAtMs)
            || FrameQuery.OwnedStatusRemaining(Frame, Attack.Target.ObjectId, MachinistJobFacts.WildfireStatus) > 0
            || PendingEffectQuery.IsActionOnDebounce(Frame, MachinistActions.Wildfire.Key, TransitionGraceMs, Attack.Target.ObjectId));

    public bool AllowWildfire =>
        HasAttack
        && Burst
        && !SaveDyingTrash
        && TimelineBurstAllowed
        && !SupportWindow.WaitingForDriftedBuff
        && EffectiveRemainingMs >= DowntimeWildfireMinMs
        && (Attack.Target.IsBoss == true || !WildfireBossOnly);

    public ActionStateSnapshot? WildfireState => FrameQuery.Action(Frame, MachinistActions.Wildfire.Key);

    public bool WildfireReady => AllowWildfire && Ready(WildfireState, MachinistActions.Wildfire, Attack.NativeTarget);

    public bool WildfireSoon
    {
        get
        {
            var effectiveRemainingMs = EffectiveRemainingMs;
            var abilityEndDumpMs = (long)Math.Round(MachinistTuning.Active.AbilityEndDumpMs);
            var reserveWindowMs = (long)Math.Round(MachinistTuning.Active.WildfireHeatReserveMs);
            if (!AllowWildfire || effectiveRemainingMs is >= DowntimeHeatMinMs && effectiveRemainingMs <= abilityEndDumpMs)
                return false;

            return WildfireState is
                {
                    Availability: Availability.Available,
                    IsUnlocked: true,
                    ResolvedId: MachinistJobFacts.Wildfire,
                    CooldownRemainingMs: > 0 and var cd
                } wf
                && cd <= reserveWindowMs
                && cd + DowntimeWildfireMinMs <= effectiveRemainingMs
                && AcceptsTarget(wf, Attack.NativeTarget);
        }
    }

    public bool ReserveHeat
    {
        get
        {
            if (!WildfireSoon)
                return false;

            var wildfireCooldownMs = WildfireState?.CooldownRemainingMs ?? 0;
            if (FreeHeat)
            {
                return FreeHeatRemainingMs > wildfireCooldownMs + NormalGcdMs
                    && (wildfireCooldownMs < MachinistJobFacts.HyperchargeRecastMs
                        || (HasGauge && Gauge.Heat < MachinistJobFacts.HeatCost));
            }

            return wildfireCooldownMs < MachinistJobFacts.HyperchargeRecastMs
                || (HasGauge && Gauge.Heat < 2 * MachinistJobFacts.HeatCost);
        }
    }

    public bool PoolForWildfire =>
        WildfireSoon && !IsOverheated && !WildfireUp && !FreeHeat && !OgcdFullMetal
        && EffectiveRemainingMs > (long)Math.Round(MachinistTuning.Active.AbilityEndDumpMs);

    public bool CanStartHeat => CanHeat && !OgcdFullMetal && !Reassembled && !SaveDyingTrash;

    public bool PairWithWildfire =>
        CanStartHeat && WildfireReady && !WildfireUp
        && (Frame.ExecutionWindow.RemainingWeaveCapacity >= 2 || Frame.ExecutionWindow.SecondHalfOpen);

    public bool StandaloneHeat => CanStartHeat && !WildfireReady && !ReserveHeat;

    public long HeatDeadlineMs =>
        OgcdNextGcdMs + HeatSequenceMs
        + (Frame.ExecutionWindow.EstimatedLatencyMs ?? 0)
        + (Frame.ExecutionWindow.SafetyMarginMs ?? 0);

    public bool ComboDuringHeat => !Coverage.IsPack && ComboExpiresBy(Frame, HeatDeadlineMs);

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

            var summonBattery = SettingQuery.ReadOptionOrDefault(
                CallbackContext,
                MachinistSettings.RobotBattery,
                MachinistSettings.AutomaticRobotBattery);
            var threshold = 0;
            var useAutomatic = summonBattery == MachinistSettings.AutomaticRobotBattery
                || !int.TryParse(summonBattery, CultureInfo.InvariantCulture, out threshold);
            if (!useAutomatic)
                return new(false, Gauge.Battery >= threshold);

            var support = SupportWindow;
            var mini = MachinistMicroRollout.FromContext(in this, NextGcd, support);
            return MachinistMicroRollout.EvaluateAutomaticQueen(in mini, support.WaitingForDriftedBuff);
        }
    }

    public ActionCatalogEntry? NextGcd
    {
        get
        {
            if (!HasAttack)
                return null;

            var attack = Attack;
            var result = Policy.ForecastGcd(
                Frame,
                in attack,
                CallbackContext,
                GcdEvalMode.ForecastConstrained,
                OgcdNextGcdMs,
                StrategyLeadMs,
                IsPreview,
                out _);
            return result.Outcome == ResolverOutcome.Execute
                && MachinistActions.Catalog.TryGetEntry(result.Intent.ActionKey, out var entry)
                ? entry
                : null;
        }
    }

    public bool WillStandaloneHeat =>
        StandaloneHeat
        && !IsTool(NextGcd)
        && !ComboDuringHeat
        && PickOverheatGcd(in this, OgcdNextGcdMs) == MachinistActions.HeatShot;

    public ActionStateSnapshot? FirstCharge => FrameQuery.Action(Frame, MachinistActions.Gauss.Key);
    public ActionStateSnapshot? SecondCharge => FrameQuery.Action(Frame, MachinistActions.Ricochet.Key);

    public bool RawFirstReady => HasAttack && Ready(FirstCharge, MachinistActions.Gauss, Attack.NativeTarget, Frame.AoeDisabled);
    public bool RawSecondReady => HasAttack && Ready(SecondCharge, MachinistActions.Ricochet, Attack.NativeTarget, Frame.AoeDisabled);

    public bool FirstReady => RawFirstReady && CanSpendChargeShot(FirstCharge, in this, WillStandaloneHeat);
    public bool SecondReady => RawSecondReady && CanSpendChargeShot(SecondCharge, in this, WillStandaloneHeat);

    public bool NeedsChargeDrain =>
        WillStandaloneHeat
        && ((RawFirstReady && ShouldDrainBeforeOverheat(FirstCharge))
            || (RawSecondReady && ShouldDrainBeforeOverheat(SecondCharge)));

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

            var wildfireCooldownMs = WildfireState?.CooldownRemainingMs ?? 0;
            var holdReassemble = PoolForWildfire
                && reassemble is { CurrentCharges: 1, MaximumCharges: > 1, NextChargeRemainingMs: { } nextReassembleMs }
                && nextReassembleMs > wildfireCooldownMs;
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
        AcrTimelineView timeline)
    {
        var hasLevel = TryReadLevel(frame, out var level);
        EntitySnapshot target = default;
        ulong? nativeTarget = null;
        var hasAttack = hasLevel
            && TargetQuery.TryAttackTarget(frame, out target, out nativeTarget, MachinistJobFacts.WeaponRangeYalms);
        var attack = hasAttack ? new MachinistAttackContext(target, level, nativeTarget) : default;

        var gauge = frame.JobGauge?.Machinist ?? default;
        var hasGauge = frame.JobGauge?.Machinist is not null;
        return new MachinistContext(
            frame, callbackContext, policy, tracker, timeline,
            GcdEvalMode.Execute, forecastMs: null, strategyLeadMs: 0L, isPreview: false,
            level, hasAttack, attack, hasGauge, gauge);
    }
}
