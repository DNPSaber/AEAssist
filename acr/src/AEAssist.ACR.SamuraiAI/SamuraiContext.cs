using System.Numerics;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.SamuraiAI.SamuraiPolicy;
using static AEAssist4.Jobs.Samurai.SamuraiActions;
using static AEAssist4.Jobs.Samurai.SamuraiJobFacts;

namespace AEAssist.ACR.SamuraiAI;

/// <summary>
/// 武士单帧栈上求值上下文（<c>readonly ref struct</c>）：仅承载轻量帧核与量谱，
/// 距离、AoE 命中、时间轴、小怪健康度与团辅窗口均按需通过 <c>readonly</c> 属性零堆分配计算。
/// </summary>
internal readonly ref struct SamuraiContext
{
    private readonly EntitySnapshot _target;

    /// <summary>构造轻量武士单帧求值上下文。</summary>
    public SamuraiContext(
        ICombatFrame frame,
        ICallbackContext? callbackContext,
        SamuraiPolicy policy,
        AcrTimelineView timeline,
        byte level,
        SamuraiGauge gauge,
        bool hasTarget,
        EntitySnapshot target,
        GcdEvalMode evalMode,
        bool isOgcd)
    {
        Frame = frame;
        CallbackContext = callbackContext;
        Policy = policy;
        Timeline = timeline;
        Level = level;
        Gauge = gauge;
        HasTarget = hasTarget;
        _target = target;
        EvalMode = evalMode;
        IsOgcd = isOgcd;
    }

    public ICombatFrame Frame { get; }
    public ICallbackContext? CallbackContext { get; }
    public SamuraiPolicy Policy { get; }
    public AcrTimelineView Timeline { get; }
    public byte Level { get; }
    public SamuraiGauge Gauge { get; }
    public bool HasTarget { get; }
    public GcdEvalMode EvalMode { get; }
    public bool IsOgcd { get; }

    public EntitySnapshot? Target => HasTarget ? _target : null;
    public bool Forecast => EvalMode != GcdEvalMode.Execute;
    public bool InCombat => Frame.Encounter.InCombat == true;
    public bool Moving => EvalMode != GcdEvalMode.ForecastUnconstrained && FrameQuery.CannotHardcast(Frame);
    public ActionTarget Hostile => HasTarget ? ActionTarget.ForObjectId(_target.ObjectId) : default;
    public float? Distance => HasTarget ? FrameQuery.HitboxDistanceYalms(Frame.Player, _target) : null;
    public bool WithinMelee => Distance is <= MeleeRange;
    public bool MeleeReach => HasTarget && CanReach(Frame, Hakaze, _target, WithinMelee);
    public bool NativeMeleeBlocked => HasTarget && WithinMelee && Frame.IsActionTargetReachable(Hakaze.Key, _target.ObjectId) == false;

    public (int CircleHits, int GokenHits) NearbyHits => Policy.NearbyTargets(Frame);
    public int CircleHits => NearbyHits.CircleHits;
    public int GokenHits => NearbyHits.GokenHits;
    public bool HasUptime => MeleeReach || (!Frame.AoeDisabled && CircleHits > 0);
    public bool HasTargetOrUptime => HasTarget || HasUptime;
    public bool HasCombatTargetOrAoe => HasTarget || CircleHits > 0 || GokenHits > 0;

    public long GcdMs => Frame.ExecutionWindow.GcdDurationMs is > 0 and { } ms ? ms : 2_500;
    public long TimelineNowMs => Policy.TrackerSnapshot.TimelineNowMs(Frame);
    public long FightRemainingMs => Timeline.FightRemainingMs(TimelineNowMs);
    public long DowntimeInMs => Timeline.NextDowntimeInMs(TimelineNowMs);
    public bool DumpBeforeFightEnd => FightRemainingMs <= 3 * GcdMs;
    public bool DowntimeSoon => DowntimeInMs <= 2 * GcdMs;

    public byte Kenki => Gauge.Kenki;
    public byte EffectiveKenki => (byte)Math.Max(0, Kenki - PendingSubmittedKenkiCost(Frame));
    public byte Meditation => Gauge.MeditationStacks;
    public SamuraiSen Sen => Gauge.Sen;
    public int SenCount => BitOperations.PopCount((uint)Gauge.Sen);
    public SamuraiKaeshi Kaeshi => Gauge.Kaeshi;
    public bool HasKaeshiGokenReady => Kaeshi == SamuraiKaeshi.Goken
        || HasStatus(Frame, KaeshiGokenReadyStatus)
        || HasStatus(Frame, TendoKaeshiGokenReadyStatus);
    public bool HasKaeshiSetsugekkaReady => Kaeshi == SamuraiKaeshi.Setsugekka
        || HasStatus(Frame, TsubameGaeshiReadyStatus)
        || HasStatus(Frame, TendoKaeshiSetsugekkaReadyStatus);
    public bool HasAnyKaeshiReady => Kaeshi != SamuraiKaeshi.None
        || HasKaeshiGokenReady
        || HasKaeshiSetsugekkaReady;

    public bool HasMeikyo => HasStatus(Frame, MeikyoShisuiStatus);
    public bool IsMeikyoPending =>
        !HasMeikyo && PendingEffectQuery.IsTransitionPending(Frame, MeikyoShisui.Key, MeikyoGraceMs, MeikyoFinisherIds);
    public bool IsPostCastPending => !Forecast && Policy.IsPostCastPending(Frame, Gauge);
    public bool HasTendo => Level >= TendoLevel && HasStatus(Frame, TendoStatus);
    public bool HasFugetsu => Level < JinpuLevel || HasStatus(Frame, FugetsuStatus);
    public bool HasFuka => Level < ShifuLevel || HasStatus(Frame, FukaStatus);
    public bool HasZanshinReady => Level >= ZanshinLevel && HasStatus(Frame, ZanshinReadyStatus);

    public bool InOwnBurst => HasTendo
        || HasStatus(Frame, OgiNamikiriReadyStatus)
        || HasZanshinReady
        || FrameQuery.RecentlyUsedAction(Frame, Ikishoten.Key, 20_000);

    public bool SaveBurst => SettingQuery.ReadBoolOrDefault(CallbackContext, SamuraiSettings.DungeonSaveBurst, true);

    public DungeonPackMetrics TrashPack
    {
        get
        {
            if (!HasTarget)
                return default;

            var target = _target;
            return Policy.MeasureTrash(Frame, in target);
        }
    }

    public bool SaveTrashBurst => HasTarget && TrashPack.IsDungeonTrash && SaveBurst;
    public bool PackDying => SaveTrashBurst && TrashPack.IsDyingPack();
    public bool SkipTrashHiganbana => (SaveTrashBurst && TrashPack.IsDyingPack(maxSingleHp: 40f, maxPackAvgHp: 45f))
        || (HasTarget && Frame.Encounter.IsHighEndDuty == true && _target.IsBoss != true && _target.IsDummy != true && FrameQuery.HpPercent(_target) is <= 35);

    /// <summary>构造武士栈上紧凑微前瞻快照（零堆分配）。</summary>
    public SamuraiMiniState BuildMiniState() => SamuraiMicroRollout.FromContext(in this);

    private BurstRelativeClock ReadAnchorOnlyBurstClock()
    {
        var activeRaidRemainingMs = Policy.ReadRaidBuffRemaining(Frame, HasTarget ? _target.ObjectId : null);
        return Policy.TrackerSnapshot.ReadBurstClock(
            Frame,
            Timeline,
            TimelineNowMs,
            activeRaidRemainingMs,
            raidExpectedInMs: null,
            ownAnchorActive: false,
            ownCycleCooldownRemainingMs: null);
    }

    public PartyBurstWindow Raid => Policy.ReadPartyBurst(Frame, Target, TimelineNowMs, InOwnBurst, ReadAnchorOnlyBurstClock());

    public BurstRelativeClock BurstClock
    {
        get
        {
            var activeRaidRemainingMs = Policy.ReadRaidBuffRemaining(Frame, HasTarget ? _target.ObjectId : null);
            var ikiCd = FrameQuery.Action(Frame, Ikishoten.Key)?.CooldownRemainingMs;
            long? ownCycleCd = ikiCd is > 0 and < long.MaxValue ? ikiCd : null;
            var rawClock = Policy.TrackerSnapshot.ReadBurstClock(
                Frame,
                Timeline,
                TimelineNowMs,
                activeRaidRemainingMs,
                raidExpectedInMs: null,
                InOwnBurst,
                ownCycleCd);
            if (rawClock.HasObservedBurst || Timeline.HasBurstWindows)
                return rawClock;

            var raid = Raid;
            return Policy.TrackerSnapshot.ReadBurstClock(
                Frame,
                Timeline,
                TimelineNowMs,
                activeRaidRemainingMs,
                raid.ExpectedInMs,
                InOwnBurst,
                ownCycleCd);
        }
    }
    public bool ExpectedSoon => !DumpBeforeFightEnd
        && (Raid.ExpectedInMs is not { } exp || exp < FightRemainingMs)
        && Raid.ExpectedSoon(GcdMs);

    public bool UseAoeRotation => !Frame.AoeDisabled
        && (CircleHits >= 3
            || (!NativeMeleeBlocked && !MeleeReach && CircleHits > 0
                && !HasStatus(Frame, EnhancedEnpiStatus)
                && (Level >= FukoLevel || (HasMeikyo && Level >= MangetsuLevel))));

    // 40–49 级还没有雪风，月花两闪已是上限。保留两闪会卡住下次彼岸花。
    public bool UseAoeIaijutsu => !Frame.AoeDisabled
        && (GokenHits >= 3
            || (Level is >= TenkaGokenLevel and < YukikazeLevel && GokenHits > 0)
            || (!NativeMeleeBlocked && !MeleeReach && GokenHits > 0 && (Sen & SamuraiSen.Setsu) == 0 && !HasMeikyo));

    public bool NeedsHiganbana => !SkipTrashHiganbana
        && HasTarget
        && SamuraiPolicy.NeedsHiganbana(
            Frame,
            _target,
            Level,
            Timeline,
            TimelineNowMs,
            FightRemainingMs,
            DowntimeInMs,
            GcdMs,
            Raid.RemainingMs,
            !Frame.AoeDisabled && GokenHits >= 3);

    public bool AllowCountdownZeroPull =>
        (Frame.ExecutionWindow.PullWindowOpen && Frame.ExecutionWindow.PrePullOpenMs is not > 0)
        || (SettingQuery.ReadBoolOrDefault(CallbackContext, SamuraiSettings.CountdownPull, false)
            && HasTarget
            && TargetQuery.IsBossOrHighEndTarget(Frame, in _target)
            && Frame.Encounter.CountdownRemainingMs is >= 0 and <= EnpiPullLeadMs);

    public bool BypassedOutOfCombatForPull =>
        Frame.Encounter.InCombat != true
        && !Frame.IsProactiveAttack
        && !FrameQuery.IsCurrentTargetInCombat(Frame);

    public bool IsPrePullBlocked =>
        EvalMode == GcdEvalMode.Execute
        && (Frame.ExecutionWindow.PrePullOpenMs is > 0 || (BypassedOutOfCombatForPull && !AllowCountdownZeroPull));
}
