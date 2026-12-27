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
    public long IaijutsuCastMs => Level >= EnhancedIaijutsuLevel ? 1_300L : 1_800L;
    public bool Moving => EvalMode != GcdEvalMode.ForecastUnconstrained && FrameQuery.CannotHardcast(Frame);
    public bool CannotCastIaijutsu => EvalMode != GcdEvalMode.ForecastUnconstrained
        && HardcastGuard.CannotHardcast(Frame, IaijutsuCastMs, Policy.TrackerSnapshot.LastCastCancelledAtMs, SamuraiTracker.CastCancelGraceMs);
    public bool CannotCastOgi => EvalMode != GcdEvalMode.ForecastUnconstrained
        && HardcastGuard.CannotHardcast(Frame, 1_300L, Policy.TrackerSnapshot.LastCastCancelledAtMs, SamuraiTracker.CastCancelGraceMs);
    public ActionTarget Hostile => HasTarget ? ActionTarget.ForObjectId(_target.ObjectId) : default;
    public float? Distance => HasTarget ? FrameQuery.HitboxDistanceYalms(Frame.Player, _target) : null;
    public bool WithinMelee => Distance is <= MeleeRange;
    public bool MeleeReach => HasTarget && CanReach(Frame, Hakaze, _target, WithinMelee);
    public bool NativeMeleeBlocked => HasTarget && WithinMelee && Frame.IsActionTargetReachable(Hakaze.Key, _target.ObjectId) == false;

    public (int CircleHits, int GokenHits) NearbyHits => Policy.NearbyTargets(Frame);
    public int CircleHits => NearbyHits.CircleHits;
    public int GokenHits => NearbyHits.GokenHits;
    public bool HasUptime => MeleeReach || CircleHits > 0;
    public bool HasTargetOrUptime => HasTarget || HasUptime;
    public bool HasCombatTargetOrAoe => HasTarget || HasUptime || (!Frame.AoeDisabled && GokenHits > 0);

    public long GcdMs => Frame.ExecutionWindow.GcdDurationMs is > 0 and { } ms ? ms : 2_500;
    public long TimelineNowMs => Policy.TrackerSnapshot.TimelineNowMs(Frame);
    public long FightRemainingMs => Timeline.FightRemainingMs(TimelineNowMs);
    public long DowntimeInMs
    {
        get
        {
            var timelineDowntime = Timeline.NextDowntimeInMs(TimelineNowMs);
            if (Frame.WorldHints.IsAvailable && Frame.WorldHints.NextDowntimeInMs is >= 0 and var hintDowntime)
                return Math.Min(timelineDowntime, hintDowntime);
            return timelineDowntime;
        }
    }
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

    public bool SaveBurst => !Frame.DungeonSaveBurstDisabled;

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

    // 小怪（非 Boss/训练假人/玩家）默认不挂彼岸花，避免 60 秒 DoT 的持续伤害打不满；
    // 只有最大生命足够高的厚血小怪（团本精英、高难 add、副本厚血小怪）才值得挂，
    // 倍数由设置 trash-higanbana-hp-multiple 控制；时间轴明确给出目标离场且剩余 >= 24s 时优先信时间轴。
    // 与上游统一高难目标识别（TargetQuery.IsBossOrHighEndTarget）对齐：Boss/假人/高难未知目标不按小怪处理；
    // 玩家角色（PvP/特殊场景）也不按小怪处理。
    public bool IsTrashTarget => HasTarget
        && !TargetQuery.IsBossOrHighEndTarget(Frame, in _target)
        && _target.IsPlayerCharacter != true;

    private int TrashHiganbanaHpMultiple => Math.Clamp(
        SettingQuery.ReadIntOrDefault(
            CallbackContext,
            SamuraiSettings.TrashHiganbanaHpMultiple,
            SamuraiSettings.DefaultTrashHiganbanaHpMultiple),
        SamuraiSettings.MinTrashHiganbanaHpMultiple,
        SamuraiSettings.MaxTrashHiganbanaHpMultiple);

    public bool IsThickTrash => IsTrashTarget
        && _target.MaxHp is { } maxHp
        && Frame.Player.MaxHp is > 0 and var playerMaxHp
        && (ulong)maxHp >= (ulong)playerMaxHp * (ulong)TrashHiganbanaHpMultiple;

    private bool TimelineConfirmsLongLivedTrash =>
        _target.DataId != 0
        && Timeline.TargetDespawnMs(_target.DataId) is { } despawn
        && Math.Max(0, despawn - TimelineNowMs) >= HiganbanaMinHorizonMs;

    public bool SkipTrashHiganbana
    {
        get
        {
            if (IsTrashTarget && !IsThickTrash && !TimelineConfirmsLongLivedTrash)
                return true;
            // 4 人本残血波次保留长冷却爆发时，厚血小怪也跳过残血 DoT。
            if (SaveTrashBurst && TrashPack.IsDyingPack(maxSingleHp: 40f, maxPackAvgHp: 45f))
                return true;
            var targetHpPercent = HasTarget ? FrameQuery.HpPercent(_target) : null;
            // 无时间轴时：厚血小怪（如 24 人团本精英）血量 <= 35% 跳过 60 秒彼岸花；
            // 非高难常规首领残血 <= 8% 同样不再续低收益 DoT。
            if (FightRemainingMs == long.MaxValue && !TimelineConfirmsLongLivedTrash && targetHpPercent is { } hp)
            {
                if (IsThickTrash && (!TrashPack.IsDungeonTrash || SaveBurst) && hp <= 35)
                    return true;
                if (Frame.Encounter.IsHighEndDuty != true
                    && _target.IsDummy != true
                    && _target.IsPlayerCharacter != true
                    && hp <= 8)
                {
                    return true;
                }
            }
            // 高难非 Boss 目标残血时不再续低收益 DoT。
            return HasTarget
                && Frame.Encounter.IsHighEndDuty == true
                && _target.IsBoss != true
                && _target.IsDummy != true
                && _target.IsPlayerCharacter != true
                && targetHpPercent is <= 35;
        }
    }

    /// <summary>构造武士栈上紧凑微前瞻快照（零堆分配）。</summary>
    public SamuraiMiniState BuildMiniState() => SamuraiMicroRollout.FromContext(in this);

    public BurstWindowSnapshot BurstClock
    {
        get
        {
            var ikiState = Level >= IkishotenLevel ? FrameQuery.Action(Frame, Ikishoten.Key) : null;
            long? ownCycleCd = ikiState is { IsUnlocked: true, CooldownRemainingMs: >= 0 and < long.MaxValue and var cd }
                ? cd
                : null;
            var hasPartyBuffer = RaidBuffQuery.HasPartyBuffer(Frame);
            var inOwnBurst = !hasPartyBuffer
                && (HasZanshinReady
                    || HasStatus(Frame, OgiNamikiriReadyStatus)
                    || FrameQuery.RecentlyUsedAction(Frame, Ikishoten.Key, 20_000));
            return Policy.ReadBurstWindow(
                Frame,
                Target,
                TimelineNowMs,
                inOwnBurst,
                ownCycleCd);
        }
    }
    public bool ExpectedSoon
    {
        get
        {
            if (DumpBeforeFightEnd)
                return false;

            var burst = BurstClock;
            return (burst.ExpectedInMs is not { } exp || exp < FightRemainingMs)
                && burst.ExpectedSoon(GcdMs);
        }
    }

    public bool ApproachingMeleeSoon => HasTarget
        && Policy.TrackerSnapshot.MeleeEngagement.IsApproachingMeleeSoon(in _target, Distance, MeleeRange);

    public bool UseAoeRotation => !Frame.AoeDisabled
        && (CircleHits >= 3
            || (!NativeMeleeBlocked && !MeleeReach && CircleHits >= 2
                && !ApproachingMeleeSoon
                && !HasStatus(Frame, EnhancedEnpiStatus)
                && (Level >= FukoLevel || (HasMeikyo && Level >= MangetsuLevel))));

    // 40–49 级还没有雪风，月花两闪已是上限。保留两闪会卡住下次彼岸花。
    public bool UseAoeIaijutsu => !Frame.AoeDisabled
        && (GokenHits >= 3
            || (Level is >= TenkaGokenLevel and < YukikazeLevel && GokenHits > 0)
            || (!NativeMeleeBlocked && !MeleeReach && GokenHits >= 2 && !ApproachingMeleeSoon && !HasTendo && (Sen & SamuraiSen.Setsu) == 0 && !HasMeikyo));

    public bool NeedsHiganbanaPrep => !SkipTrashHiganbana
        && HasTarget
        && SamuraiPolicy.NeedsHiganbanaPrep(
            Frame,
            _target,
            Level,
            Timeline,
            TimelineNowMs,
            FightRemainingMs,
            DowntimeInMs,
            GcdMs,
            BurstClock.RemainingMs,
            !Frame.AoeDisabled && GokenHits >= 3);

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
            BurstClock.RemainingMs,
            !Frame.AoeDisabled && GokenHits >= 3);

    public bool AllowCountdownZeroPull =>
        (Frame.ExecutionWindow.PullWindowOpen && Frame.ExecutionWindow.PrePullOpenMs is not > 0)
        || (HasTarget
            && TargetQuery.IsBossOrHighEndTarget(Frame, in _target)
            && Frame.Encounter.CountdownRemainingMs is >= 0 and <= EnpiPullLeadMs);

    public bool BypassedOutOfCombatForPull =>
        Frame.Encounter.InCombat != true
        && !Frame.IsProactiveAttack
        && !FrameQuery.IsCurrentTargetInCombat(Frame);

    public bool AutoDamageDashEnabled =>
        SettingQuery.ReadBoolOrDefault(CallbackContext, SamuraiSettings.AutoDamageDash, true);

    public bool AutoThirdEyeForKenkiEnabled =>
        SettingQuery.ReadBoolOrDefault(CallbackContext, SamuraiSettings.AutoThirdEyeForKenki, true);

    public bool IsDyingNonBossTarget => HasTarget && TargetQuery.IsDyingNonBossTarget(in _target);

    public bool AllowUnenhancedEnpi
    {
        get
        {
            if (!HasTarget)
                return false;
            var enabled = SettingQuery.ReadBoolOrDefault(CallbackContext, SamuraiSettings.AutoRangedFiller, true);
            var isHighEnd = Frame.Encounter.IsHighEndDuty == true || Frame.Encounter.DutyMode == CombatDutyMode.HighEnd;
            var baseHoldMs = isHighEnd ? 750L : 450L;
            var target = _target;
            return Policy.TrackerSnapshot.MeleeEngagement.ShouldAllowLowPotencyRangedFiller(
                Frame, in target, Distance, DowntimeInMs, enabled, MeleeRange, baseHoldMs: baseHoldMs);
        }
    }

    public bool IsPrePullBlocked =>
        EvalMode == GcdEvalMode.Execute
        && (Frame.ExecutionWindow.PrePullOpenMs is > 0 || (BypassedOutOfCombatForPull && !AllowCountdownZeroPull));
}
