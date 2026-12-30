using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.ViperAI.ViperPolicy;
using static AEAssist4.Jobs.Viper.ViperActions;
using static AEAssist4.Jobs.Viper.ViperJobFacts;

namespace AEAssist.ACR.ViperAI;

/// <summary>
/// 蝰蛇剑士单帧栈上求值上下文（<c>readonly ref struct</c>）：仅承载轻量帧核、目标与量谱，
/// 距离、AoE 命中、时间轴、小怪健康度、双 buff 与团辅窗口均按需通过 <c>readonly</c> 属性零堆分配计算。
/// </summary>
internal readonly ref struct ViperContext
{
    public readonly ViperGauge Gauge;
    public readonly EntitySnapshot Target;

    /// <summary>构造轻量蝰蛇剑士单帧求值上下文。</summary>
    public ViperContext(
        ICombatFrame frame,
        ICallbackContext? callbackContext,
        ViperPolicy policy,
        AcrTimelineView timeline,
        byte level,
        bool hasGauge,
        ViperGauge gauge,
        bool hasTarget,
        EntitySnapshot target,
        ulong? native,
        GcdEvalMode evalMode,
        bool isOgcd)
    {
        Frame = frame;
        CallbackContext = callbackContext;
        Policy = policy;
        Timeline = timeline;
        Level = level;
        HasGauge = hasGauge;
        Gauge = gauge;
        HasTarget = hasTarget;
        Target = target;
        Native = native;
        EvalMode = evalMode;
        IsOgcd = isOgcd;
    }

    public ICombatFrame Frame { get; }
    public ICallbackContext? CallbackContext { get; }
    public ViperPolicy Policy { get; }
    public AcrTimelineView Timeline { get; }
    public byte Level { get; }
    public bool HasGauge { get; }
    public bool HasTarget { get; }
    public ulong? Native { get; }
    public GcdEvalMode EvalMode { get; }
    public bool IsOgcd { get; }

    public bool Forecast => EvalMode != GcdEvalMode.Execute;
    public bool InCombat => Frame.Encounter.InCombat == true;
    public ActionTarget Hostile => HasTarget ? ActionTarget.ForObjectId(Target.ObjectId) : default;
    public float? Distance => HasTarget ? FrameQuery.HitboxDistanceYalms(Frame.Player, Target) : null;
    public bool WithinMelee => HasTarget && Distance is <= MeleeRange;
    public bool WithinFollowup => HasTarget && Distance is <= FollowupRange;
    public bool WithinRanged => HasTarget && Distance is <= RangedReach;

    public bool MeleeReach
    {
        get
        {
            if (!HasTarget)
                return false;

            var target = Target;
            return CanReach(Frame, SteelFangs, in target, WithinMelee);
        }
    }

    public bool NativeMeleeBlocked =>
        HasTarget && WithinMelee && Frame.IsActionTargetReachable(SteelFangs.Key, Target.ObjectId) == false;

    public int AoeHits => Policy.CountAoeHits(Frame);
    public bool HasCombatTargetOrAoe => HasTarget || AoeHits > 0;
    public bool ApproachingMeleeSoon => HasTarget
        && Policy.TrackerSnapshot.MeleeEngagement.IsApproachingMeleeSoon(in Target, Distance, MeleeRange);
    public bool Aoe => AoeHits >= AoeThreshold || (!NativeMeleeBlocked && !MeleeReach && AoeHits >= 2 && !ApproachingMeleeSoon);

    public bool SaveBurst => !Frame.DungeonSaveBurstDisabled;

    public DungeonPackMetrics TrashPack
    {
        get
        {
            if (!HasTarget)
                return default;

            var target = Target;
            return Policy.MeasureTrash(Frame, in target);
        }
    }

    public bool SaveTrashBurst => HasTarget && TrashPack.IsDungeonTrash && SaveBurst;
    public bool PackDying => HasTarget && DungeonTrashQuery.IsDyingDungeonPackOrBoss(Frame, in Target, TrashPack, FightRemainingMs);
    public bool IsDyingNonBossTarget => HasTarget && TargetQuery.IsDyingNonBossTarget(in Target);

    public long GcdMs => Frame.ExecutionWindow.GcdDurationMs is > 0 and { } ms ? ms : NormalRecastMs;
    public long BaseGcdMs => ViperMicroRollout.ComputeBaseGcdMs(GcdMs, SwiftscaledMs);
    public long GcdLeadMs => !IsOgcd && InCombat && Frame.ExecutionWindow.GcdRemainingMs is > 0 and { } rem ? rem : 0L;
    public long NowMs => Policy.TimelineNowMs(Frame);
    public long EffectiveNowMs => NowMs + GcdLeadMs;
    public long FightRemainingMs => Timeline.FightRemainingMs(EffectiveNowMs);
    public long DowntimeInMs
    {
        get
        {
            var timelineDowntime = Timeline.NextDowntimeInMs(EffectiveNowMs);
            if (Frame.WorldHints.IsAvailable && Frame.WorldHints.NextDowntimeInMs is >= 0 and var hintDowntime)
                return Math.Min(timelineDowntime, hintDowntime);
            return timelineDowntime;
        }
    }
    public bool DumpBeforeFightEnd => FightRemainingMs <= 6L * BaseGcdMs;
    public bool DowntimeSoon => DowntimeInMs <= DowntimeDumpMs;
    public bool TimelineBurstHold => Policy.IsTimelineBurstHeld(EffectiveNowMs, FightRemainingMs);
    public bool DowntimeBurstHold => DowntimeInMs is > 0 and <= 10_000;
    public long MedicatedMs => Remaining(Frame, BurstPotionGuard.MedicatedStatusId);

    public long HuntersInstinctMs => Remaining(Frame, HuntersInstinctStatus);
    public long SwiftscaledMs => Remaining(Frame, SwiftscaledStatus);
    public bool NeedHuntersInstinct => Level >= HuntersStingLevel && HuntersInstinctMs == 0;
    public bool NeedSwiftscaled => Level >= SwiftskinsStingLevel && SwiftscaledMs == 0;

    public long ReawakenedMs => Remaining(Frame, ReawakenedStatus);
    public long ReadyToReawakenMs => Remaining(Frame, ReadyToReawakenStatus);
    public bool IsSerpentsIrePending =>
        !HasStatus(Frame, ReadyToReawakenStatus)
        && PendingEffectQuery.IsTransitionPending(Frame, SerpentsIre.Key, SerpentsIreGraceMs, ReawakenFollowUpIds);
    public byte MaxTribute => Level >= OuroborosLevel ? AnguineTributeCap : BaseAnguineTributeCap;
    public bool InReawakenWindow => ReawakenedMs > 0 && Gauge.AnguineTribute > 0;

    public bool InOwnBurst => ReawakenedMs > 0
        || ReadyToReawakenMs > 0
        || FrameQuery.RecentlyUsedAction(Frame, SerpentsIre.Key, 20_000);

    private bool Own120BurstActive =>
        ReadyToReawakenMs > 0
        || FrameQuery.RecentlyUsedAction(Frame, SerpentsIre.Key, 20_000);

    public BurstWindowSnapshot BurstClock
    {
        get
        {
            EntitySnapshot? targetOpt = HasTarget ? Target : null;
            var ireState = Level >= SerpentsIreLevel ? FrameQuery.Action(Frame, SerpentsIre.Key) : null;
            long? ownCycleCd = ireState is { IsUnlocked: true, CooldownRemainingMs: >= 0 and < long.MaxValue and var cd }
                ? cd
                : null;
            var hasPartyBuffer = RaidBuffQuery.HasPartyBuffer(Frame);
            var inOwnBurst = !hasPartyBuffer && Own120BurstActive;
            return Policy.ReadBurstWindow(Frame, targetOpt, NowMs, inOwnBurst, GcdLeadMs, ownCycleCd);
        }
    }

    public bool HasPartyOrTimelineBurst => RaidBuffQuery.HasPartyBuffer(Frame) || Timeline.HasBurstWindows;
    public byte CoilCap => Level >= EnhancedRattleLevel ? RattlingCoilCap : BaseRattlingCoilCap;

    public bool IreWindowReady
    {
        get
        {
            var burst = BurstClock;
            return burst.RemainingMs > 0
                || burst.ExpectedWithin(6_000)
                || !RaidBuffQuery.HasPartyBuffer(Frame);
        }
    }

    public bool CanGainCoilSafely => Gauge.RattlingCoilStacks < CoilCap
        || BurstClock.RemainingMs > 0
        || FightRemainingMs <= 15_000;

    // 追击仍显示就绪，不代表宿主还有插槽。GCD 已转好时即使 0/0 空闲窗允许能力技，也要先推进战技。
    public bool CanWeaveFollowup => !Forecast
        && InCombat
        && Frame.ExecutionWindow is { GcdRemainingMs: > 0, CanSubmitOgcd: true };

    public bool YieldForFollowup
    {
        get
        {
            if (InReawakenWindow || !CanWeaveFollowup)
                return false;

            var gauge = Gauge;
            var target = Target;
            return HasPendingOgcdFollowup(Frame, Level, in gauge, in target, WithinFollowup, WithinRanged, AoeHits, Native);
        }
    }

    public bool AllowStandardGcd => !InReawakenWindow && !YieldForFollowup;

    public bool AllowWrithingSnap
    {
        get
        {
            if (!HasTarget)
                return false;
            var enabled = SettingQuery.ReadBoolOrDefault(CallbackContext, ViperSettings.AutoRangedFiller, true);
            var target = Target;
            return Policy.TrackerSnapshot.MeleeEngagement.ShouldAllowLowPotencyRangedFiller(
                Frame, in target, Distance, DowntimeInMs, enabled, MeleeRange);
        }
    }

    public bool InCoilCombo => Gauge.DreadCombo is ViperDreadCombo.Dreadwinder
        or ViperDreadCombo.HuntersCoil or ViperDreadCombo.SwiftskinsCoil;

    public bool AllowMeleeOrAoe => AllowStandardGcd && (MeleeReach || (Aoe && !InCoilCombo));

    public bool AllowCountdownZeroPull => HasTarget
        && TargetQuery.IsBossOrHighEndTarget(Frame, in Target)
        && Frame.Encounter.CountdownRemainingMs is >= 0 and <= CountdownLeadMs;

    public bool AllowPullWindowFallback => Frame.ExecutionWindow.PullWindowOpen
        && Frame.ExecutionWindow.PrePullOpenMs is not > 0;

    public bool BypassedOutOfCombatForPull => !InCombat
        && !Frame.IsProactiveAttack
        && !FrameQuery.IsCurrentTargetInCombat(Frame);

    public bool IsPrePullBlocked => EvalMode == GcdEvalMode.Execute
        && (Frame.ExecutionWindow.PrePullOpenMs is > 0
            || (BypassedOutOfCombatForPull && !AllowCountdownZeroPull && !AllowPullWindowFallback));

    /// <summary>构建用于第 2 层微前瞻及残差特征求值的栈上紧凑快照（零堆分配）。</summary>
    public ViperMiniState BuildMiniState()
    {
        var aoeHits = AoeHits;
        var aoe = aoeHits >= AoeThreshold || (!NativeMeleeBlocked && !MeleeReach && aoeHits >= 2 && !ApproachingMeleeSoon);
        var viceState = FrameQuery.Action(Frame, aoe ? Vicepit.Key : Vicewinder.Key);
        var ireCd = FrameQuery.Action(Frame, SerpentsIre.Key)?.CooldownRemainingMs ?? long.MaxValue;
        var burst = BurstClock;
        var hasPendingPoised = HasPendingPoised(Frame, Level);
        return ViperMicroRollout.FromContext(in this, viceState, ireCd, in burst, aoeHits, hasPendingPoised);
    }
}
