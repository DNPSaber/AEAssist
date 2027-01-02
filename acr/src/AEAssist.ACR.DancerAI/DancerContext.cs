using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Dancer;
using static AEAssist.ACR.DancerAI.DancerPolicy;
using static AEAssist4.Jobs.Dancer.DancerJobFacts;

namespace AEAssist.ACR.DancerAI;

/// <summary>
/// 舞者 GCD 优先级链只读帧上下文（栈上值类型，零堆分配）：
/// 仅装载轻量帧核，其余状态、AoE 命中、小怪健康度与团辅查询按需通过只读属性惰性计算并复用单帧缓存。
/// </summary>
internal readonly ref struct DancerGcdContext
{
    public readonly DancerPolicy Policy;
    public readonly ICombatFrame Frame;
    public readonly ICallbackContext? CallbackContext;
    public readonly byte Level;
    public readonly DancerGauge Gauge;
    public readonly DancerTrackerSnapshot Tracker;
    public readonly GcdEvalMode EvalMode;
    public readonly bool IsPull;
    public readonly bool HasTarget;
    public readonly EntitySnapshot Target;
    public readonly ulong? Native;

    /// <summary>构造舞者 GCD 轻量求值上下文（全部值类型参数按值传入）。</summary>
    public DancerGcdContext(
        DancerPolicy policy,
        ICombatFrame frame,
        ICallbackContext? callbackContext,
        byte level,
        DancerGauge gauge,
        DancerTrackerSnapshot tracker,
        GcdEvalMode evalMode,
        bool isPull,
        bool hasTarget,
        EntitySnapshot target,
        ulong? native)
    {
        Policy = policy;
        Frame = frame;
        CallbackContext = callbackContext;
        Level = level;
        Gauge = gauge;
        Tracker = tracker;
        EvalMode = evalMode;
        IsPull = isPull;
        HasTarget = hasTarget;
        Target = target;
        Native = native;
    }

    public bool Forecast => EvalMode != GcdEvalMode.Execute;
    public bool IsCombatOrEngaged =>
        Frame.Encounter.InCombat == true
        || Frame.IsProactiveAttack
        || FrameQuery.IsCurrentTargetInCombat(Frame)
        || (Frame.ExecutionWindow.PullWindowOpen && Frame.ExecutionWindow.PrePullOpenMs is not > 0);

    public bool AutoPartner => SettingQuery.ReadBoolOrDefault(CallbackContext, DancerSettings.AutoPartner, true);
    public bool AutoPreDance => SettingQuery.ReadBoolOrDefault(CallbackContext, DancerSettings.AutoPreDance, false);
    public bool AutoDowntimeDance => SettingQuery.ReadBoolOrDefault(CallbackContext, DancerSettings.AutoDowntimeDance, true);
    public bool SaveBurst => !Frame.DungeonSaveBurstDisabled;

    public long GcdRemainingMs => Math.Max(0, Frame.ExecutionWindow.GcdRemainingMs ?? 0);
    public long WeaponskillGcdMs => DancerTracker.SampleWeaponskillGcd(Frame) ?? Tracker.LastWeaponskillGcdMs ?? BaseGcdMs;
    public long SharedDanceDeadlineMs => GcdRemainingMs + WeaponskillGcdMs * 4 / 10;
    public bool IsSharedDanceReadinessReserved(uint resolvedId) =>
        GcdRemainingMs == 0
        && Tracker.SharedDanceWait is { } wait && wait.Matches(Frame, resolvedId) && wait.CanHoldAtZero(Frame);
    public long NowMs => Tracker.TimelineNowMs(Frame);
    public long FightRemainingMs => Policy.Timeline.FightRemainingMs(Frame, NowMs);
    public long NextDowntimeInMs => Policy.EffectiveNextDowntimeInMs(Frame, NowMs, HasTarget);
    public long? DowntimeRemainingMs => Policy.DowntimeRemainingMs(Frame, NowMs);
    public bool FightEnding => FightRemainingMs <= (long)Math.Round(DancerTuning.Active.FightEndDumpMs);
    public bool DowntimeImminent => NextDowntimeInMs > 0 && NextDowntimeInMs <= (long)Math.Round(DancerTuning.Active.DowntimeDumpMs);
    public bool DowntimeDanceHold => NextDowntimeInMs > 0 && NextDowntimeInMs <= (long)Math.Round(DancerTuning.Active.DowntimeDanceHoldMs);
    public bool TimelineBurstHold => Policy.IsTimelineBurstHeld(NowMs, FightRemainingMs);
    public bool TimelineDanceHold => Policy.IsTimelineDanceHeld(NowMs, FightRemainingMs);

    public bool InBurst =>
        Remaining(Frame, TechnicalFinishStatus) > GcdRemainingMs
        || Remaining(Frame, DevilmentStatus) > GcdRemainingMs
        || IsDevilmentStarfallPending
        || Policy.GetAllyRaidBuffRemainingMs(Frame, Target.ObjectId) > GcdRemainingMs
        || (Frame.WorldHints is { IsAvailable: true, NextVulnerableInMs: 0, NextVulnerableEndInMs: > 0 and var vulnEnd } && vulnEnd > GcdRemainingMs);

    public bool IsFlourishPending =>
        Level >= FinishingMoveLevel
        && FinishingMoveLeft <= GcdRemainingMs
        && PendingEffectQuery.IsTransitionPending(Frame, DancerActions.Flourish.Key, TransitionGraceMs, FinishingMoveFollowUpIds);

    public bool IsDevilmentStarfallPending =>
        Level >= StarfallDanceLevel
        && StarfallLeft <= GcdRemainingMs
        && PendingEffectQuery.IsTransitionPending(Frame, DancerActions.Devilment.Key, TransitionGraceMs, StarfallFollowUpIds);

    public long TechCd => Policy.EffectiveTechnicalCooldown(TechnicalCooldown(Frame), NowMs, FightRemainingMs);
    public bool TargetInFinishRange => IsInFinishRange(Frame, in Target);
    public int SelfHits => Frame.AoeDisabled ? 1 : Policy.GetSelfCircleHits(Frame);
    public bool AoeFiller => !Frame.AoeDisabled && Level >= WindmillLevel && SelfHits >= 2;
    public bool SaveDying => Policy.IsDyingDungeonPackOrBoss(Frame, in Target, SaveBurst, FightRemainingMs);

    public long ImprovisationLeft => Remaining(Frame, ImprovisationStatus);
    public byte EffectiveFeathers => (byte)Math.Max(0, Gauge.Feathers - PendingSubmittedFeatherCost(Frame));
    public long StarfallLeft => Remaining(Frame, FlourishingStarfallStatus);
    public long TillanaLeft => Remaining(Frame, FlourishingFinishStatus);
    public long DawnLeft => DanceOfTheDawnRemaining(Frame);
    public long FinishingMoveLeft => Remaining(Frame, FinishingMoveReadyStatus);
    public long LastDanceLeft => Remaining(Frame, LastDanceReadyStatus);
    public long FlowLeft => MaxStatusRemaining(Frame, SilkenFlowStatus, FlourishingFlowStatus);
    public long SymmetryLeft => MaxStatusRemaining(Frame, SilkenSymmetryStatus, FlourishingSymmetryStatus);
    public long ComboRemainingMs => DancerPolicy.ComboRemainingMs(Frame, GcdRemainingMs);
}

/// <summary>
/// 舞者 oGCD 优先级链只读帧上下文（栈上值类型，零堆分配）：
/// 仅装载轻量帧核，其余状态、可达性与爆发窗口判定按需惰性计算并复用单帧缓存。
/// </summary>
internal readonly ref struct DancerOgcdContext
{
    public readonly DancerPolicy Policy;
    public readonly ICombatFrame Frame;
    public readonly ICallbackContext? CallbackContext;
    public readonly byte Level;
    public readonly DancerGauge Gauge;
    public readonly DancerTrackerSnapshot Tracker;
    public readonly bool AllowIdle;
    public readonly bool HasTarget;
    public readonly EntitySnapshot Target;
    public readonly ulong? Native;

    /// <summary>构造舞者 oGCD 轻量求值上下文（全部值类型参数按值传入）。</summary>
    public DancerOgcdContext(
        DancerPolicy policy,
        ICombatFrame frame,
        ICallbackContext? callbackContext,
        byte level,
        DancerGauge gauge,
        DancerTrackerSnapshot tracker,
        bool allowIdle,
        bool hasTarget,
        EntitySnapshot target,
        ulong? native)
    {
        Policy = policy;
        Frame = frame;
        CallbackContext = callbackContext;
        Level = level;
        Gauge = gauge;
        Tracker = tracker;
        AllowIdle = allowIdle;
        HasTarget = hasTarget;
        Target = target;
        Native = native;
    }

    public bool AutoPartner => SettingQuery.ReadBoolOrDefault(CallbackContext, DancerSettings.AutoPartner, true);
    public bool AutoImprovisation => SettingQuery.ReadBoolOrDefault(CallbackContext, DancerSettings.AutoImprovisation, true);
    public bool SaveBurst => !Frame.DungeonSaveBurstDisabled;

    public long ImprovisationLeft => Remaining(Frame, ImprovisationStatus);
    public byte EffectiveFeathers => (byte)Math.Max(0, Gauge.Feathers - PendingSubmittedFeatherCost(Frame));
    public bool CanRunCombatTargetOgcd => HasTarget && (!AllowIdle || Frame.ExecutionWindow.CanSubmitOgcd);
    public long NowMs => Tracker.TimelineNowMs(Frame);
    public long FightRemainingMs => Policy.Timeline.FightRemainingMs(Frame, NowMs);
    public long NextDowntimeInMs => Policy.EffectiveNextDowntimeInMs(Frame, NowMs, HasTarget);
    public bool SaveDying => HasTarget && Policy.IsDyingDungeonPackOrBoss(Frame, in Target, SaveBurst, FightRemainingMs);
    public bool FightEnding => FightRemainingMs <= (long)Math.Round(DancerTuning.Active.FightEndDumpMs);
    public bool DowntimeImminent => NextDowntimeInMs > 0 && NextDowntimeInMs <= (long)Math.Round(DancerTuning.Active.DowntimeDumpMs);
    public bool DowntimeBurstHold => NextDowntimeInMs > 0 && NextDowntimeInMs <= (long)Math.Round(DancerTuning.Active.TechMinRemainingMs);
    public bool TimelineBurstHold => Policy.IsTimelineBurstHeld(NowMs, FightRemainingMs);
    public bool TimelineDanceHold => Policy.IsTimelineDanceHeld(NowMs, FightRemainingMs);

    public long TechBuffLeft => Remaining(Frame, TechnicalFinishStatus);
    public long RawTechCd => TechnicalCooldown(Frame);
    public long TechCd => Policy.EffectiveTechnicalCooldown(RawTechCd, NowMs, FightRemainingMs);
    public bool TechReadySoon =>
        Level >= TechnicalStepLevel
        && !Frame.BurstDisabled
        && !TimelineDanceHold
        && !DowntimeBurstHold
        && !SaveDying
        && RawTechCd <= (long)Math.Round(DancerTuning.Active.PotionPreTechMs)
        && FightRemainingMs > (long)Math.Round(DancerTuning.Active.TechMinRemainingMs);

    public bool InBurst =>
        TechBuffLeft > 0
        || Remaining(Frame, DevilmentStatus) > 0
        || (HasTarget && Policy.GetAllyRaidBuffRemainingMs(Frame, Target.ObjectId) > 0)
        || Frame.WorldHints is { IsAvailable: true, NextVulnerableInMs: 0, NextVulnerableEndInMs: > 0 };

    public bool SpendFeathersFreely =>
        InBurst || FightEnding || DowntimeImminent
        || Frame.BurstDisabled || Level < TechnicalStepLevel;

    // 单体和群体产羽战技共用两组触发。下个 GCD 前就会消失的预备不会造成溢出。
    public bool HasFeatherProc
    {
        get
        {
            var nextGcdMs = Math.Max(0, Frame.ExecutionWindow.GcdRemainingMs ?? 0);
            return MaxStatusRemaining(Frame, SilkenSymmetryStatus, FlourishingSymmetryStatus) > nextGcdMs
                || MaxStatusRemaining(Frame, SilkenFlowStatus, FlourishingFlowStatus) > nextGcdMs;
        }
    }

    public bool FanDanceReady =>
        CanRunCombatTargetOgcd
        && Remaining(Frame, ThreefoldFanDanceStatus) > 0
        && TargetQuery.CanReach(Frame, DancerActions.FanDanceIII.Key, in Target, AttackRange)
        && Ready(Frame, DancerActions.FanDanceIII, Native);

    public long FourfoldLeft => Remaining(Frame, FourfoldFanDanceStatus);

    public bool FanDanceFourReady
    {
        get
        {
            if (!CanRunCombatTargetOgcd || FourfoldLeft <= 0)
                return false;

            ref readonly var tune = ref DancerTuning.Active;
            var holdTechMs = (long)Math.Round(tune.FanDanceFourHoldTechMs);
            var urgentMs = (long)Math.Round(tune.UrgentProcMs);
            var canSpend = InBurst
                || FightEnding
                || DowntimeImminent
                || FourfoldLeft <= urgentMs
                || Frame.BurstDisabled
                || TechCd > holdTechMs
                || FourfoldLeft <= TechCd + 7_000;
            return canSpend
                && TargetQuery.CanReach(Frame, DancerActions.FanDanceIV.Key, in Target, FanDanceIVRange)
                && Ready(Frame, DancerActions.FanDanceIV, Native);
        }
    }
}
