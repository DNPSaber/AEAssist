using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Machinist;
using static AEAssist.ACR.MachinistAI.MachinistPolicy;

namespace AEAssist.ACR.MachinistAI;

/// <summary>机工士当前目标与原生目标准入只读快照。</summary>
internal readonly record struct MachinistAttackContext(EntitySnapshot Target, byte Level, ulong? NativeTarget);

/// <summary>人偶召唤决策。即将溢电或只剩最后一次完整收尾机会时，召唤优先于药和枪管。</summary>
internal readonly record struct MachinistQueenDispatch(bool PrioritizeSummon, bool SummonNow);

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
    private const uint MedicatedStatusId = 49;
    private const long TransitionGraceMs = 1_500;
    internal const long DefaultWeaveLockBudgetMs = 600;
    // 宿主按战技的估计动画锁划分前后半窗。执行窗口只提供当前开关和每插预算。
    private const long EstimatedGcdLockMs = 500;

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
    public bool SaveBurst => !Frame.DungeonSaveBurstDisabled;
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
    // 排队战技按出手时刻判断能否为野火让位，当前插槽仍以宿主实时许可为准。
    public bool TimelineBurstAllowed => StrategyLeadMs > 0
        ? MachinistBurstForecast.Allows(in this, EffectiveNowMs)
        : Timeline.IsBurstAllowed(TimelineNowMs);
    public long TimeToAllowedBurstMs => TimelineBurstAllowed ? 0L : Timeline.NextAllowedBurstInMs(EffectiveNowMs);
    public bool IsDotBlacklisted => HasAttack && Timeline.IsDotBlacklisted(Attack.Target.DataId);
    public long FightRemainingMs => Timeline.FightRemainingMs(Frame, EffectiveNowMs);
    public long NextDowntimeInMs =>
        !Timeline.HasFacts && Frame.WorldHints is { IsAvailable: true, NextDowntimeInMs: >= 0 and var hintMs }
            ? Math.Max(0L, hintMs - Math.Max(0L, StrategyLeadMs))
            : Timeline.EffectiveDowntimeInMs(Frame, EffectiveNowMs, HasAttack);

    /// <summary>与停手预告使用同一时钟和来源。没有有效结束时刻时，不推断回场。</summary>
    public long? DowntimeEndInMs(long stopMs, bool targetOnly = false)
    {
        if (Timeline.HasFacts)
        {
            var now = EffectiveNowMs;
            return Timeline.DowntimeEndMs(now, now + stopMs, targetOnly) - now;
        }
        if (Frame.WorldHints is not { IsAvailable: true, NextDowntimeEndInMs: < int.MaxValue and var end })
            return null;
        var restart = end - Math.Max(0L, StrategyLeadMs);
        return restart > stopMs ? restart : null;
    }

    public long TargetDespawnRemainingMs =>
        HasAttack && Timeline.TargetDespawnMs(Attack.Target.DataId, EffectiveNowMs) is { } despawnMs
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
                    || (tlTimeToNext < long.MaxValue && MachinistBurstForecast.MayOpen(in this, EffectiveNowMs + tlTimeToNext));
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

    public bool CircleBlocked => Frame is MachinistNoSplashFrame { BlocksCircle: true };

    // 禁止溅射时仍走单体循环，掘地的可用性取决于目标周围的敌人。
    public bool CanPlanExcavator => Level >= MachinistJobFacts.ExcavatorLevel
        && (Frame is MachinistNoSplashFrame filtered ? !filtered.BlocksCircle : !Frame.AoeDisabled);

    public long FullMetalRemainingMs => CircleBlocked
        ? 0
        : FrameQuery.OwnedStatusRemaining(Frame, Frame.Player.ObjectId, MachinistJobFacts.FullMetalMachinist) ?? 0;

    public bool FullMetal =>
        HasAttack
        && FullMetalRemainingMs > (ForecastMs ?? 0)
        && ReadyForGcd(Frame, MachinistActions.FullMetal, Attack.NativeTarget, ForecastMs);

    public bool EndDumpFullMetal => UptimeRemainingMs <= DowntimeFullMetalDumpMs;

    // 当前战技能吃到增伤、下一次全金属赶不上时，才保留这拍给全金属。
    public bool InFullMetalBuffTail(long? deadlineMs = null)
    {
        var raidBuffMs = SupportWindow.RaidBuffRemainingMs;
        var medicatedMs = FrameQuery.OwnedStatusRemaining(Frame, Frame.Player.ObjectId, MedicatedStatusId) ?? 0;
        var tailWindowMs = deadlineMs ?? NextGcdMs + 2 * NormalGcdMs;
        return (raidBuffMs > NextGcdMs && raidBuffMs <= tailWindowMs)
            || (medicatedMs > NextGcdMs && medicatedMs <= tailWindowMs);
    }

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

    public bool SaveDyingTrash => HasAttack
        && DungeonTrashQuery.IsDyingDungeonPackOrBoss(Frame, Attack.Target, Pack, FightRemainingMs);

    public long FreeHeatRemainingMs =>
        FrameQuery.OwnedStatusRemaining(Frame, Frame.Player.ObjectId, MachinistJobFacts.Hypercharged) ?? 0;

    public bool FreeHeat => FreeHeatRemainingMs > 0;

    public bool OgcdFullMetal => HasSelfStatus(Frame, MachinistJobFacts.FullMetalMachinist);

    public bool ProtectReassemble =>
        ReassembleRemainingMs > Math.Max(0L, Frame.ExecutionWindow.GcdRemainingMs ?? 0)
        || ReassemblePending;

    public bool CanHeat => CanPrepareHeat && Ready(Frame, MachinistActions.Hypercharge);

    private bool CanPrepareHeat =>
        HasGauge
        && Gauge is { IsOverheated: false } heat
        && !ProtectReassemble
        && !PendingEffectQuery.IsActionOnDebounce(Frame, MachinistActions.Hypercharge.Key, TransitionGraceMs)
        && (FreeHeat || heat.Heat >= MachinistJobFacts.HeatCost);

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

    // 只推迟新的爆发，不改变目标准入、野火原始复唱保护和已交野火的配对。
    public bool DeferWildfire => MayLoseTarget(DowntimeWildfireMinMs);

    private bool MayLoseTarget(long requiredMs) => HasAttack && TargetRemainingMs >= int.MaxValue
        && Tracker.MayLoseTarget(Attack.Target.ObjectId, Frame.Header.SampledAtMs, requiredMs);

    // 人偶、枪管和整备还可以利用其他目标。按同一掉血速度逐个消耗，剩余目标足够时不延后。
    public bool DeferOnTransientPack(long requiredMs)
    {
        if (!MayLoseTarget(requiredMs))
            return false;

        var targetId = Attack.Target.ObjectId;
        return Policy.OtherEnemyHp(Frame, targetId, IsPreview) is { } extraHp
            && Tracker.MayLoseTarget(targetId, Frame.Header.SampledAtMs, requiredMs, extraHp);
    }

    private bool WildfireAvailableNow =>
        AllowWildfire && TimelineBurstAllowed && Ready(WildfireState, MachinistActions.Wildfire, Attack.NativeTarget);

    public bool WildfireReady => WildfireAvailableNow && !DeferWildfire;

    private static long WildfireReserveMs => (long)Math.Round(MachinistTuning.Active.WildfireHeatReserveMs);

    public long WildfireLeadMs
    {
        get
        {
            var ready = Math.Max(WildfireState?.CooldownRemainingMs ?? 0, TimeToAllowedBurstMs);
            if (ready <= 0 || ready > WildfireReserveMs)
                return ready;

            var now = TimelineNowMs;
            return MachinistBurstForecast.FirstOpportunity(in this, now + ready, now + WildfireReserveMs) - now
                ?? long.MaxValue;
        }
    }

    public bool WildfireSoon
    {
        get
        {
            var fightRemainingMs = FightRemainingMs;
            var dumpingAtEnd = fightRemainingMs >= DowntimeHeatMinMs && fightRemainingMs <= DowntimeAbilityDumpMs;
            // 暂缓对当前目标施放野火时，仍按其实际复唱留热。
            if (!AllowWildfire || dumpingAtEnd)
                return false;

            var leadMs = WildfireLeadMs;
            return leadMs > 0 && leadMs <= WildfireReserveMs
                && leadMs + DowntimeWildfireMinMs <= TargetRemainingMs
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
                return ReserveForLimitedWildfire() || ReserveForReturningWildfire();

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

    // 当前打不完野火。仅在已知回场首拍能双插且能引爆时，为已就绪的野火保护超荷。
    private bool ReserveForReturningWildfire()
    {
        var stop = NextDowntimeInMs;
        if (stop is < DowntimeHeatMinMs or >= DowntimeWildfireMinMs
            || !Burst || !HasAttack || Attack.Target is not { IsBoss: true, IsDummy: false }
            || Coverage.IsPack || WildfireUp || !TimelineBurstAllowed
            || !Ready(WildfireState, MachinistActions.Wildfire, Attack.NativeTarget)
            || DowntimeEndInMs(stop) is not { } resume || resume <= stop)
            return false;

        var lockMs = Frame.ExecutionWindow.WeaveLockBudgetMs ?? DefaultWeaveLockBudgetMs;
        var unlock = AtSample(lockMs);
        if (2 * unlock + lockMs + TimingMarginMs >= NormalGcdMs)
            return false;

        var returnGcd = AtSample(resume);
        var wildfireAt = returnGcd + unlock;
        var pairAt = wildfireAt + unlock;
        var freeMs = FreeHeatRemainingMs;
        if (freeMs <= pairAt && Gauge.Heat < MachinistJobFacts.HeatCost)
            return false;

        var now = EffectiveNowMs;
        var nextStop = Timeline.NextDowntimeStartMs(now, now + resume) - now ?? long.MaxValue;
        var end = Math.Min(nextStop, Math.Min(FightRemainingMs, TargetDespawnRemainingMs));
        if (wildfireAt + DowntimeWildfireMinMs > end || !MachinistBurstForecast.Allows(in this, now + wildfireAt))
            return false;

        var costNow = freeMs > 0 ? 0 : MachinistJobFacts.HeatCost;
        if (Gauge.Heat < costNow + MachinistJobFacts.HeatCost)
            return true;

        // CanPrepareWildfire 要求第一插时超荷就绪。若两次都付得起，允许在回场同拍等复唱再双插。
        var ready = AtSample(MachinistJobFacts.HyperchargeRecastMs);
        return ready > wildfireAt
            && (ready + unlock + lockMs + TimingMarginMs >= returnGcd + NormalGcdMs
                || ready + DowntimeWildfireMinMs > end
                || !MachinistBurstForecast.Allows(in this, now + ready));
    }

    // 常规留热窗外，乐观地假设过热后的每一拍都产热。只为确定会关窗的野火或首领收尾留热。
    private bool ReserveForLimitedWildfire()
    {
        if (!HasGauge || FreeHeat || Gauge.Heat >= 2 * MachinistJobFacts.HeatCost
            || !AllowWildfire || Coverage.IsPack || WildfireState is not
            {
                Availability: Availability.Available, IsUnlocked: true, ResolvedId: MachinistJobFacts.Wildfire,
                CooldownRemainingMs: > 0 and var lead
            } wf || !AcceptsTarget(wf, Attack.NativeTarget))
            return false;

        var firstCombo = OgcdNextGcdMs + HeatSequenceMs;
        var gcd = NormalGcdMs;
        var needed = (2 * MachinistJobFacts.HeatCost - Gauge.Heat + MachinistJobFacts.ComboHeat - 1)
            / MachinistJobFacts.ComboHeat;
        var refillMs = firstCombo + (needed - 1) * gcd;
        if (refillMs <= lead || lead + DowntimeWildfireMinMs > TargetRemainingMs)
            return false;

        var barrelMs = BarrelState is { IsUnlocked: true, CooldownRemainingMs: >= 0 and var barrel }
            ? barrel : long.MaxValue;
        var now = TimelineNowMs;
        // 枪管也占一插。只信静态轴能确认的窗尾，不把实时预告当成完整窗口。
        if (Timeline.HasBurstWindows && Policy.TimelineSource is { BurstState.IsLive: false, Current.PhaseGraph: null }
            && MachinistBurstForecast.FirstOpportunity(in this, now + lead, now + refillMs) is { } at
            && at - now + DowntimeWildfireMinMs <= TargetRemainingMs
            && Timeline.CurrentAllowedBurstEndMs(at) is { } end && end - now <= refillMs
            && !CanFundWildfireWithBarrel(barrelMs, end))
            return true;

        if (lead <= WildfireReserveMs || !TimelineBurstAllowed || barrelMs <= lead
            || Attack.Target is not { IsBoss: true, IsDummy: false }
            || !MachinistBurstForecast.Allows(in this, now + lead))
            return false;

        var remaining = FightRemainingMs;
        if (remaining == long.MaxValue)
        {
            // 掉血速度只能外推到下一次停手或当前目标退场之前。
            if (Tracker.BossRemainingMs(Frame, Attack.Target.ObjectId) is not { } estimate || estimate >= TargetRemainingMs)
                return false;
            remaining = estimate;
        }
        var finish = lead + DowntimeWildfireMinMs;
        return remaining >= finish && remaining < finish + needed * gcd;
    }

    // 枪管同样受爆发许可约束，冷却结束不等于可以提前使用。窗尾本身不能提交野火。
    private bool CanFundWildfireWithBarrel(long barrelMs, long endMs)
    {
        var now = TimelineNowMs;
        var lockMs = Frame.ExecutionWindow.WeaveLockBudgetMs ?? DefaultWeaveLockBudgetMs;
        var lastBarrelMs = endMs - lockMs - TimingMarginMs - 1;
        return barrelMs <= lastBarrelMs - now
            && MachinistBurstForecast.FirstOpportunity(in this, now + barrelMs, lastBarrelMs) is not null;
    }

    private bool CanReserveForWildfire =>
        !IsOverheated && !WildfireUp && !FreeHeat && !OgcdFullMetal
        && UptimeRemainingMs > DowntimeAbilityDumpMs;

    public bool PoolForWildfire => CanReserveForWildfire && WildfireSoon && !DeferWildfire;

    // 仅整备覆盖零等待。野火已就绪但当前目标短命时，下一目标可立即接续。
    private bool ReserveReassemble => CanReserveForWildfire
        && (WildfireSoon || (WildfireAvailableNow && DeferWildfire));

    private bool HoldWildfireForSupport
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
                && !IsLastWildfireOpportunity
                && MachinistBurstForecast.Allows(in this, EffectiveNowMs + waitMs);
        }
    }

    // 等团辅只推迟新野火的提交，不解除钻头前瞻的资源保护，也不推迟已交野火的配对。
    public bool CanPrepareWildfire => CanHeat && !OgcdFullMetal && WildfireReady && !WildfireUp;

    public bool PairWithWildfire =>
        CanPrepareWildfire && !HoldWildfireForSupport && Frame.ExecutionWindow.GcdRemainingMs is > 0
        && (HasSecondWeave || Frame.ExecutionWindow.SecondHalfOpen || ShouldHoldForCrossCycleWildfire)
        && CanFundHyperchargeAt(NextWeaveDelayMs(forWildfire: false));

    // 当前仅剩跨拍晚插能力（含实测原版 RTT 锁膨胀使同拍双插已放不下、后半窗尚未开启的死区，
    // 或已进后半窗但仍早于实机落地余量），只要本拍仍可达跨拍安全晚插窗就持续保留野火准入。
    internal bool ShouldHoldForCrossCycleWildfire
    {
        get
        {
            var window = Frame.ExecutionWindow;
            if (Attack.Level < MachinistJobFacts.WildfireLevel
                || Coverage.IsPack
                || window.GcdDurationMs is not > MachinistJobFacts.BlazingGcdMs
                || window.GcdRemainingMs is not > 0
                || window.RemainingWeaveCapacity < 1
                || HasSecondWeave
                || !CanPrepareWildfire
                || HoldWildfireForSupport)
            {
                return false;
            }

            var lockMs = window.WeaveLockBudgetMs ?? DefaultWeaveLockBudgetMs;
            if (!window.SecondHalfOpen && Tracker.ObservedWeaveLockMs <= lockMs && !IsLastWildfireOpportunity)
                return false;

            var crossDelayMs = CrossCycleWildfireDelayMs;
            if (crossDelayMs <= 0)
                return false;

            if (!FitsWildfireWeave(crossDelayMs))
                return false;

            var crossTargetMs = TimelineNowMs + crossDelayMs;
            var heatAtMs = NextWeaveDelayMs(forWildfire: false, afterGcd: true);
            return TargetRemainingMs >= DowntimeWildfireMinMs + crossDelayMs
                && MachinistBurstForecast.Allows(in this, crossTargetMs)
                && CanFundHyperchargeAt(heatAtMs)
                && (!FreeHeat || FreeHeatRemainingMs > heatAtMs);
        }
    }

    // 仅在野火已满足工具/连击/钻头前置、正等待跨拍安全晚插窗时对外激活留位拦截。
    private bool IsHoldingCrossCycleWildfireSlot =>
        ShouldHoldForCrossCycleWildfire
        && !PendingEffectQuery.IsActionOnDebounce(Frame, MachinistActions.Wildfire.Key, TransitionGraceMs)
        && !ComboDuringHeat
        && !FixedToolReadyBy(Frame, Attack.NativeTarget, Coverage.IsPack, HeatDeadlineMs)
        && !DrillCaps;

    private long CrossCycleWildfireDelayMs
    {
        get
        {
            var secondHalfWaitMs = Frame.ExecutionWindow.SecondHalfOpen
                ? 0L
                : AtSample(Math.Max(0L, OgcdNextGcdMs - (NormalGcdMs - EstimatedGcdLockMs) / 2));
            return Math.Max(WildfireDelayForLanding(), secondHalfWaitMs);
        }
    }

    // 野火确认会改变团辅窗判断。若配对还缺一发连击的热量，仍须留出这一拍。
    public bool NeedsComboForWildfirePair =>
        HasGauge && Gauge.Heat < MachinistJobFacts.HeatCost
        && Gauge.Heat + MachinistJobFacts.ComboHeat >= MachinistJobFacts.HeatCost
        && Burst && !SaveDyingTrash && !IsOverheated && WildfirePairReady && !HyperchargePending
        && FreeHeatRemainingMs <= NextWeaveDelayMs(forWildfire: false, afterGcd: true)
        && FillerReady;

    // 野火配对与提前清层共用支付判断。钻头前瞻不能反向调用这里预测下一发战技。
    private bool CanFundHyperchargeAt(long heatAtMs)
    {
        if (Gauge.Heat >= MachinistJobFacts.HeatCost || FreeHeatRemainingMs > heatAtMs)
            return true;

        // 仅跨过战技时计入该发的确定产热，不能把钻头等工具技当成连击。
        if (heatAtMs < OgcdNextGcdMs || Gauge.Heat + MachinistJobFacts.ScattergunHeat < MachinistJobFacts.HeatCost)
            return false;

        var gain = NextGcd?.CanonicalId switch
        {
            MachinistJobFacts.SplitShot or MachinistJobFacts.SlugShot or MachinistJobFacts.CleanShot
                => MachinistJobFacts.ComboHeat,
            MachinistJobFacts.SpreadShot => Level >= MachinistJobFacts.ScattergunLevel
                ? MachinistJobFacts.ScattergunHeat : MachinistJobFacts.ComboHeat,
            _ => 0,
        };
        return Gauge.Heat + gain >= MachinistJobFacts.HeatCost;
    }

    // 爆发药只为当前确实可安排的野火配对让出第一插。
    public bool CanSubmitWildfire =>
        !PendingEffectQuery.IsActionOnDebounce(Frame, MachinistActions.Wildfire.Key, TransitionGraceMs)
        && ((PairWithWildfire && !ComboDuringHeat
                && !FixedToolReadyBy(Frame, Attack.NativeTarget, Coverage.IsPack, HeatDeadlineMs)
                && !DrillCaps)
            || (!HasSecondWeave && WildfireReady && !HoldWildfireForSupport && CanHeat && WildfireWeaveSlot is { WaitMs: 0 }));

    // 整备会锁住超荷，枪管会改变全金属顺序。即使普通清层后还来得及插入野火，也不能先用这两招。
    public bool SetupWouldBlockWildfire => WildfireWeaveSlot is { WaitMs: > 0 };

    public bool WaitForWildfireWeave
    {
        get
        {
            // 无时间轴开窗时，最后一次野火也要在人偶防溢、枪管和整备之前留位。
            if (WildfireWeaveSlot is not { WaitMs: > 0 } slot)
                return IsHoldingCrossCycleWildfireSlot && IsLastWildfireOpportunity;

            // 本窗仍有余量时，只要清层后能同拍开野火并保住后续轮次，就允许先清层。
            return !HasReliableSecondWeave
                || slot.EndMs <= TimelineNowMs + NextWeaveDelayMs(forWildfire: false, afterGcd: true)
                || !MachinistBurstForecast.CanDelayWildfire(in this, NextWeaveDelayMs(forWildfire: true), slot.WaitMs);
        }
    }

    // 留位与提交使用同一计划，等待为零表示现在能交，空值表示没有可用插槽。
    private (long WaitMs, long EndMs)? WildfireWeaveSlot
    {
        get
        {
            var gcdMs = OgcdNextGcdMs;
            if (!Timeline.HasBurstWindows || !AllowWildfire || Coverage.IsPack || WildfireUp
                || WeaveReadyInMs(MachinistActions.Wildfire, Attack.NativeTarget) is not { } wildfireMs || wildfireMs >= gcdMs
                || !CanPrepareHeat || WeaveReadyInMs(MachinistActions.Hypercharge) is not { } heatMs || heatMs >= gcdMs
                || DeferWildfire
                || MachinistBurstForecast.FindWildfireWeave(in this, Math.Max(wildfireMs, heatMs)) is not { } slot)
                return null;

            var lateMs = CrossCycleWildfireDelayMs;
            if (slot.WaitMs < lateMs)
            {
                // 等后半拍会丢掉本轮或下一轮。能双插则立即配对，否则只等到第六发来得及落地。
                if (slot.EndMs <= TimelineNowMs + lateMs
                    || ((slot.WaitMs > 0 || !HasReliableSecondWeave)
                        && !MachinistBurstForecast.CanDelayWildfire(in this, lateMs, slot.WaitMs)))
                {
                    if (slot.WaitMs > 0 && CanPairBeforeGcd(slot.WaitMs))
                        return slot;
                    // 比较两个实际能提交的插槽。窄窗早插须能挽回本轮或后续野火，才值得缩短结算余量。
                    var earlyMs = Math.Max(slot.WaitMs, WildfireDelayForLanding());
                    var early = MachinistBurstForecast.FindWildfireWeave(in this, earlyMs);
                    if (early is { } candidate && !CanOpenWildfireBeforeGcd(candidate))
                        early = null;
                    if (Policy.TimelineSource is { Current.PhaseGraph: null, BurstState.IsLive: false }
                        && TightWildfireSlot(slot.WaitMs, lateMs) is { } tight
                        && (early is not { } normal
                            || !MachinistBurstForecast.CanDelayWildfire(in this, normal.WaitMs, tight.WaitMs)))
                        return tight;
                    if (early.HasValue)
                        return early;
                }

                if (MachinistBurstForecast.FindWildfireWeave(in this, lateMs) is not { } late)
                    return null;
                slot = late;
            }

            return CanOpenWildfireBeforeGcd(slot) ? slot : null;
        }
    }

    // 静态轴确认等到常规晚插会丢掉本轮或下一轮时，才允许沿用原有的窄窗余量。
    private (long WaitMs, long EndMs)? TightWildfireSlot(long readyMs, long lateMs)
    {
        var earliestMs = Math.Max(readyMs, WildfireDelayForLanding(TightWindowLandingMarginMs));
        if (MachinistBurstForecast.FindWildfireWeave(in this, earliestMs) is not { } slot
            || slot.WaitMs >= lateMs || !CanOpenWildfireBeforeGcd(slot, TightWindowLandingMarginMs))
            return null;

        // 窄窗内尽量晚插。多等一帧前，给本轮提交和下一轮复唱边界都留一帧采样余量。
        if (slot.WaitMs == 0 && Tracker.SampleGapMs is > 0 and <= 100 and var stepMs
            && 2 * stepMs < lateMs && TimelineNowMs + 2 * stepMs < slot.EndMs
            && FitsWildfireWeave(2 * stepMs)
            && MachinistBurstForecast.CanDelayWildfire(in this, 2 * stepMs))
            return (stepMs, slot.EndMs);
        return slot;
    }

    private bool FitsWildfireWeave(long waitMs) =>
        OgcdNextGcdMs - waitMs > (Frame.ExecutionWindow.WeaveLockBudgetMs ?? DefaultWeaveLockBudgetMs) + TimingMarginMs;

    private long WildfireDelayForLanding(long landingMarginMs = WildfireLandingMarginMs) => AtSample(Math.Max(0L,
        AtSample(OgcdNextGcdMs) + NormalGcdMs + FirstToLastHeatShotMs + TimingMarginMs
        + landingMarginMs - MachinistJobFacts.WildfireDurationMs + 1));

    // 首帧没有采样间隔，不能把两段锁之外的几毫秒当作可靠的第二插。
    private bool HasReliableSecondWeave => HasSecondWeave
        && (Tracker.SampleGapMs > 0 || OgcdNextGcdMs > TwoLockBudgetMs + PairFrameMarginMs);

    private bool CanPairBeforeGcd(long waitMs) =>
        HasSecondWeave && OgcdNextGcdMs - waitMs >= TwoLockBudgetMs
        && !OgcdFullMetal && !ComboDuringHeat
        && TargetRemainingMs >= waitMs + DowntimeWildfireMinMs
        && CanFundHyperchargeAt(waitMs + AtSample(EffectiveFirstWeaveLockMs))
        && !FixedToolReadyBy(Frame, Attack.NativeTarget, false, HeatDeadlineMs);

    // 只有明确的正冷却可以提前留位。冷却为零或未知时仍要求本帧可用，不能把其它禁用原因当成冷却。
    private long? WeaveReadyInMs(ActionCatalogEntry entry, ulong? target = null)
    {
        var state = FrameQuery.Action(Frame, entry.Key);
        if (state is not { CooldownRemainingMs: > 0 and var cd })
            return Ready(state, entry, target, Frame.AoeDisabled) ? 0 : null;

        return ActionReadyQuery.TryReadyByResolved(state, entry, cd, Frame.AoeDisabled, out var actual, target)
            && MachinistActions.Accepts(entry, actual) ? cd : null;
    }

    // 在下一战技前交野火。超荷要等第一发战技解锁，提前插入也须为五发烈焰弹留足时间。
    private bool CanOpenWildfireBeforeGcd((long WaitMs, long EndMs) slot,
        long landingMarginMs = WildfireLandingMarginMs)
    {
        var (waitMs, endMs) = slot;
        var window = Frame.ExecutionWindow;
        if (window.GcdRemainingMs is not > 0 || TargetRemainingMs < waitMs + DowntimeWildfireMinMs)
            return false;

        var gcdMs = OgcdNextGcdMs;
        var heatAt = NextWeaveDelayMs(forWildfire: false, afterGcd: true);
        if (!FitsWildfireWeave(waitMs)
            || !CanWeaveAfterNormalGcd
            || waitMs < WildfireDelayForLanding(landingMarginMs)
            || (Gauge.Heat < MachinistJobFacts.HeatCost && FreeHeatRemainingMs <= heatAt)
            || ComboExpiresBy(Frame, gcdMs + NormalGcdMs + HeatSequenceMs + TimingMarginMs))
            return false;

        // 本窗允许跨拍，但配对推迟一拍会挤掉后续野火。
        if ((waitMs > 0 || !window.SecondHalfOpen) && endMs > TimelineNowMs + heatAt)
        {
            return !OgcdFullMetal && !FixedToolReadyBy(Frame, Attack.NativeTarget, false, HeatDeadlineMs)
                && !MachinistBurstForecast.CanDelayWildfire(in this, DeferredPairMs, waitMs);
        }

        if (CanLeadHeatWithDrill)
            return true;

        // 下一战技解锁时许可已结束。能以原定连击或工具开头时，不能让清层占走这次野火。
        if (endMs > TimelineNowMs + heatAt)
            return false;
        var first = NextGcd;
        // 连击前若两招已就绪且能可靠双插，原有晚插判断足以保护野火，允许先用人偶或枪管。
        if (!OgcdFullMetal && first is not null && first == Filler)
            return !HasReliableSecondWeave || !CanPrepareWildfire;
        return first == MachinistActions.FullMetal || (IsTool(first) &&
            (!OgcdFullMetal || FullMetalRemainingMs > gcdMs + NormalGcdMs + HeatSequenceMs + TimingMarginMs));
    }

    // 在全金属前排入一层钻头。野火提交和战技排队分别按采样时的剩余时间复核，不能挤掉固定工具。
    public bool CanLeadHeatWithDrill
    {
        get
        {
            if (!OgcdFullMetal || Coverage.IsPack || !CanHeat || NeedsComboForWildfirePair)
                return false;

            var atMs = NextGcdMs;
            var afterHeat = atMs + NormalGcdMs + HeatSequenceMs + TimingMarginMs;
            return FullMetalRemainingMs > afterHeat
                && TargetRemainingMs > afterHeat - Math.Max(0L, StrategyLeadMs)
                && !ComboExpiresBy(Frame, afterHeat + NormalGcdMs)
                && !FixedToolReadyBy(Frame, Attack.NativeTarget, false, afterHeat)
                && ReadyForGcd(Frame, MachinistActions.FullMetal, Attack.NativeTarget, atMs)
                && ReadyForGcd(Frame, MachinistActions.Drill, Attack.NativeTarget, atMs)
                && DrillCapsBy(Frame, Attack.NativeTarget, afterHeat)
                && !InFullMetalBuffTail(afterHeat);
        }
    }

    // 独立超荷和提前清层共用野火保护，按超荷预计出手的时间检查。
    private bool OverlapsWildfire(long heatWaitMs)
    {
        if (!AllowWildfire || WildfireState is not
            {
                Availability: Availability.Available,
                IsUnlocked: true,
                ResolvedId: MachinistJobFacts.Wildfire,
            } wf || !AcceptsTarget(wf, Attack.NativeTarget))
            return false;

        // 只有明确已转好时才以零代替缺失的 CD 读数。
        if (wf.CooldownRemainingMs is null && wf.IsOffCooldown != true)
            return false;

        var cooldownMs = wf.CooldownRemainingMs ?? 0;
        if (cooldownMs == 0 && Gauge.Heat == MachinistJobFacts.GaugeMax && !WildfireUp)
        {
            // 错窗后野火的复唱会一直为零。满热足够支付两次超荷，仍须为下窗留出清层、复唱和延迟。
            var nextMs = TimeToAllowedBurstMs;
            if (nextMs < long.MaxValue && nextMs >= heatWaitMs + AtSample(MachinistJobFacts.HyperchargeRecastMs + TimingMarginMs))
                return false;
        }

        return cooldownMs >= 0 && cooldownMs <= heatWaitMs + HeatSequenceMs
            && TargetRemainingMs >= cooldownMs + DowntimeWildfireMinMs;
    }

    public bool StandaloneHeat =>
        CanHeat && !OgcdFullMetal && !SaveDyingTrash && Frame.ExecutionWindow.GcdRemainingMs is > 0
        && !WildfireReady && !OverlapsWildfire(0) && !ReserveHeat;

    public long HeatDeadlineMs => OgcdNextGcdMs + HeatSequenceMs + TimingMarginMs;

    public bool ComboDuringHeat => !Coverage.IsPack && ComboExpiresBy(Frame, HeatDeadlineMs);

    public bool WillUseBurstPotion
    {
        get
        {
            var window = Frame.ExecutionWindow;
            if (!Burst || !Frame.AutoPotionEnabled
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

    // 实测常规动作锁高于宿主理论预算时，按实测锁计入第一插占用；尚未观测到锁膨胀时保持宿主默认值。
    internal long EffectiveFirstWeaveLockMs => Math.Max(
        Frame.ExecutionWindow.WeaveLockBudgetMs ?? DefaultWeaveLockBudgetMs,
        Tracker.ObservedWeaveLockMs);

    // 首插解锁后在第一个采样帧复核宿主的第二插门槛。剩余时间恰好够锁、延迟和安全余量时仍可提交。
    private long TwoLockBudgetMs => AtSample(EffectiveFirstWeaveLockMs)
        + (Frame.ExecutionWindow.WeaveLockBudgetMs ?? DefaultWeaveLockBudgetMs) + TimingMarginMs;

    public bool HasSecondWeave => Frame.ExecutionWindow.RemainingWeaveCapacity >= 2
        && OgcdNextGcdMs >= TwoLockBudgetMs;

    // 当前插入后，配对超荷可以在解锁后立即提交，野火只剩一插时还要等后半窗。
    internal long NextWeaveDelayMs(bool forWildfire, bool afterGcd = false)
    {
        var window = Frame.ExecutionWindow;
        var lockMs = window.WeaveLockBudgetMs ?? DefaultWeaveLockBudgetMs;
        var firstLockMs = EffectiveFirstWeaveLockMs;
        var gcdMs = OgcdNextGcdMs;
        if (!afterGcd && HasSecondWeave)
        {
            var waitMs = firstLockMs;
            if (forWildfire && !window.SecondHalfOpen)
            {
                var secondHalfMs = ((window.GcdDurationMs ?? MachinistJobFacts.BaseGcdMs) - EstimatedGcdLockMs) / 2;
                waitMs = Math.Max(waitMs, gcdMs - secondHalfMs);
            }

            var nextMs = AtSample(waitMs);
            if (gcdMs >= nextMs + lockMs + TimingMarginMs)
                return nextMs;
        }

        // 跨拍时先等战技，再等战技解锁，两次都只能在采样帧提交。
        return AtSample(gcdMs) + AtSample(firstLockMs);
    }

    internal long AtSample(long delayMs)
    {
        var gapMs = Tracker.SampleGapMs;
        return gapMs is > 0 and <= 100 ? (delayMs + gapMs - 1) / gapMs * gapMs : delayMs;
    }

    // 解锁后的首个采样帧可能已进入另一段行动锁。只接受截止时间内真正能提交的帧。
    internal long NextAvailableSample(long delayMs, long latestMs)
    {
        var atMs = AtSample(delayMs);
        while (atMs <= latestMs && DowntimeEndInMs(atMs) is { } endMs)
        {
            if (endMs <= atMs || endMs > latestMs)
                return latestMs + 1;
            atMs = AtSample(endMs);
        }
        return atMs;
    }

    // 只剩最后一次机会时，时间轴算出的立即提交优先于通用的跨拍晚插。
    public bool LastWildfireWeave
    {
        get
        {
            if (!IsLastWildfireOpportunity || !CanSubmitWildfire)
                return false;

            if (HasReliableSecondWeave)
                return true;

            var slot = WildfireWeaveSlot;
            if (slot is { WaitMs: 0 })
                return true;

            return !ShouldHoldForCrossCycleWildfire
                && (Frame.ExecutionWindow.SecondHalfOpen
                    || slot is not { } pending
                    || !MachinistBurstForecast.CanDelayWildfire(in this, pending.WaitMs));
        }
    }

    private bool IsLastWildfireOpportunity
    {
        get
        {
            var remainingMs = TargetRemainingMs;
            if (remainingMs < DowntimeWildfireMinMs)
                return false;

            // 目标要撑到野火结算，允许窗只需覆盖提交帧。窗尾本身已经不能提交。
            var delayMs = NextWeaveDelayMs(forWildfire: true);
            var nowMs = TimelineNowMs;
            if (remainingMs < DowntimeWildfireMinMs + delayMs
                || Timeline.CurrentAllowedBurstEndMs(nowMs) <= nowMs + delayMs)
                return true;

            // 同拍还有晚插时只算到该插槽。跨拍后还可能等待配对，清层和枪管按钻头让位的整拍预算检查后续轮次。
            var pairDelayMs = delayMs < OgcdNextGcdMs ? delayMs : DeferredPairMs;
            return WildfireAvailableNow && !Coverage.IsPack && !MachinistBurstForecast.CanDelayWildfire(in this, pairDelayMs);
        }
    }

    internal long NextNormalGcdDurationMs => NormalGcdMs;

    public bool CanWeaveAfterNormalGcd => NextNormalGcdDurationMs > TwoLockBudgetMs;

    // 飞锯自身的动作锁与人偶插入都要放进同一拍。若放不下，掘地的回电也要提前结算。
    internal int BatteryGainBeforeWeave(ActionCatalogEntry? nextGcd)
    {
        var gain = BatteryGain(nextGcd);
        if (nextGcd != MachinistActions.ChainSaw || Level < MachinistJobFacts.ExcavatorLevel || CircleBlocked)
            return gain;

        return !CanWeaveAfterNormalGcd && UptimeRemainingMs > OgcdNextGcdMs + NextNormalGcdDurationMs
            ? gain + MachinistJobFacts.ToolBattery : gain;
    }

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
            if (mini.Battery + mini.BatteryGainBeforeWeave <= MachinistJobFacts.GaugeMax
                && Level >= MachinistJobFacts.QueensGambitLevel
                && DeferOnTransientPack(MachinistOverdrive.LastHitMs))
                return default;
            if (MachinistQueenPlanner.PlanTransition(in this, in mini, nextGcd) is { } transition)
                return transition;
            var dispatch = MachinistMicroRollout.EvaluateAutomaticQueen(in mini);
            if (!dispatch.PrioritizeSummon)
                return dispatch;

            var summonNow = dispatch.SummonNow || (Burst && support.RaidBuffRemainingMs >= QueenRaidBuffMinMs);
            var nextGcdMs = OgcdNextGcdMs;
            var projectedBattery = mini.Battery + mini.BatteryGainBeforeWeave;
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
                && HasReliableSecondWeave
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

            return new(projectedBattery > MachinistJobFacts.GaugeMax, summonNow);
        }
    }

    public ActionCatalogEntry? NextGcd => HasAttack ? Policy.ForecastNextGcd(in this) : null;

    private long DeferredPairMs => OgcdNextGcdMs + NormalGcdMs;

    public bool CanDeferPairWindow =>
        PairWithWildfire
        && TargetRemainingMs > DowntimeWildfireMinMs + DeferredPairMs
        && (!FreeHeat || FreeHeatRemainingMs > DeferredPairMs)
        && MachinistBurstForecast.Allows(in this, TimelineNowMs + DeferredPairMs);

    private bool DrillWouldCap => !Coverage.IsPack && Attack.Level >= MachinistJobFacts.EnhancedDrillLevel
        && DrillCapsBy(Frame, Attack.NativeTarget, HeatDeadlineMs);

    public bool DrillCaps => CanDeferPairWindow && DrillWouldCap
        && MachinistBurstForecast.CanDelayWildfire(in this, DeferredPairMs);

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

    public bool NeedsChargeDrain => CanStandaloneHeatNow
        && PickOverheatGcd(in this, OgcdNextGcdMs) == MachinistActions.HeatShot
        && ChargeDrainWeaves > 0;

    private int ChargeDrainWeaves
    {
        get
        {
            var first = RawFirstReady;
            var second = RawSecondReady;
            if (!first && !second)
                return 0;

            var count = (first ? Math.Max(0, (FirstCharge?.CurrentCharges ?? 0) - 1) : 0)
                + (second ? Math.Max(0, (SecondCharge?.CurrentCharges ?? 0) - 1) : 0);
            if (count > 0)
                return count;

            // 单层也可能在五发期间回满。清这一层同样占用插槽，必须纳入跨拍留热判断。
            return ShouldPrepareChargeShots(
                ChargeShotForSimulation(FirstCharge, MachinistActions.Gauss),
                ChargeShotForSimulation(SecondCharge, MachinistActions.Ricochet),
                OgcdNextGcdMs + TimingMarginMs) ? 1 : 0;
        }
    }

    public bool WillStandaloneHeat
    {
        get
        {
            if (!CanStandaloneHeatNow || PickOverheatGcd(in this, OgcdNextGcdMs) != MachinistActions.HeatShot)
                return false;

            var drainWeaves = ChargeDrainWeaves;
            if (drainWeaves == 0)
                return true;

            var window = Frame.ExecutionWindow;
            var weaveLockMs = window.WeaveLockBudgetMs ?? DefaultWeaveLockBudgetMs;
            var unlockMs = AtSample(weaveLockMs);
            var lastLockMs = weaveLockMs + TimingMarginMs;
            // 当前拍先清一层。计数还剩两插时，也要确认解锁后的采样帧容得下第二插。
            var slots = Math.Min(window.RemainingWeaveCapacity, OgcdNextGcdMs > unlockMs + lastLockMs ? 2 : 1);
            var heatWaitMs = unlockMs;
            if (drainWeaves >= slots)
            {
                // 跨拍先等战技，再逐次等动作锁。每段等待独立对齐，长锁时每拍可能只够一插。
                var gcdMs = NextNormalGcdDurationMs;
                if (gcdMs <= unlockMs + lastLockMs)
                    return false;
                var slotsPerGcd = gcdMs > 2 * unlockMs + lastLockMs ? 2 : 1;
                var remainingDrains = drainWeaves - slots;
                heatWaitMs = AtSample(OgcdNextGcdMs) + remainingDrains / slotsPerGcd * AtSample(gcdMs)
                    + (1 + remainingDrains % slotsPerGcd) * unlockMs;
            }
            return CanFundHyperchargeAt(heatWaitMs)
                && !OverlapsWildfire(heatWaitMs)
                && (!WildfireSoon || WildfireLeadMs - heatWaitMs >= MachinistJobFacts.HyperchargeRecastMs);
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

            // 整备可留给下一个目标，当前目标短命不会让最后一层提前放行。
            var holdReassemble = reassemble is { CurrentCharges: 1, MaximumCharges: > 1, NextChargeRemainingMs: { } nextReassembleMs }
                && ReserveReassemble && nextReassembleMs > WildfireLeadMs
                && !SupportWindow.InSupportWindow;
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

    // 整备由下一发战技消费。排队不代表已经出手，短暂停手时仍可在回场首拍消费。
    public bool CanSpendReassemble
    {
        get
        {
            var deadline = Math.Min(MachinistJobFacts.ReassembleDurationMs - TimingMarginMs, FightRemainingMs);
            var at = AtSample(OgcdNextGcdMs);
            var stop = NextDowntimeInMs;
            if (stop <= at && Timeline.HasFacts)
                at = NextAvailableSample(at, deadline - 1);
            else if (stop <= at)
            {
                if (DowntimeEndInMs(stop) is not { } resume)
                    return false;
                at = Math.Max(at, AtSample(resume));
            }

            if (at >= deadline || DeferOnTransientPack(at + TimingMarginMs))
                return false;
            return TargetDespawnRemainingMs > at
                || MachinistPolicy.ExtendUptime(Frame, Timeline, EffectiveNowMs, Attack.Target.ObjectId,
                    TargetDespawnRemainingMs, FightRemainingMs) > at;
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
