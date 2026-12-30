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
    /// <summary>确认可滑步读条的滑步信用毫秒（与宿主提交门 450ms 口径一致）。</summary>
    public const long SlidecastCreditMs = 450L;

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
        bool isOgcd,
        bool ignoreMeasuredMovement = false)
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
        IgnoreMeasuredMovement = ignoreMeasuredMovement;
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
    /// <summary>纯前瞻“若此刻停步”求值时忽略当前实测移动（StopFlush 预停语义）；其余约束保持保守。</summary>
    public bool IgnoreMeasuredMovement { get; }

    public EntitySnapshot? Target => HasTarget ? _target : null;
    public bool Forecast => EvalMode != GcdEvalMode.Execute;
    public bool InCombat => Frame.Encounter.InCombat == true;
    public long IaijutsuCastMs => Level >= EnhancedIaijutsuLevel ? 1_300L : 1_800L;
    public bool Moving => EvalMode != GcdEvalMode.ForecastUnconstrained && !IgnoreMeasuredMovement && FrameQuery.CannotHardcast(Frame);
    public bool CannotCastIaijutsu => !CanStartHardcast(IaijutsuCastMs);
    public bool CannotCastOgi => !CanStartHardcast(EffectiveCastMs(OgiNamikiri.Key));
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
    /// <summary>当前是否处于全局行动锁或自身死亡（与目标退场分开判定）。</summary>
    public bool GlobalActionLocked => Frame.Player.IsDead == true || Timeline.IsActionLockedAt(TimelineNowMs);
    /// <summary>场上是否仍有任一可攻击的敌对目标（不只当前目标；用于区分主目标退场与全局停手）。</summary>
    public bool HasAnyAttackableHostile
    {
        get
        {
            foreach (ref readonly var entity in Frame.Entities.Span)
            {
                if (TargetQuery.CanBeHitByAoe(entity))
                    return true;
            }

            return false;
        }
    }
    /// <summary>是否仍有合法可攻击目标（当前目标或任一可攻击敌对目标）。</summary>
    public bool HasAttackableTarget => HasTarget || HasAnyAttackableHostile;
    /// <summary>
    /// 用于停手/倾泻/预攒判断的全局停手剩余毫秒：<see cref="DowntimeInMs"/> 保留统一输入语义（与是否仍有可攻击目标分开）。
    /// 全局行动锁/自身死亡、或已无任何可攻击目标时沿用统一输入；仍有可攻击目标时，仅“当前已处于不可选中窗口”的
    /// 停手提示（时间轴 Untargetable 且世界提示为 0/缺失）不算全局停手（如 M10S 水牢/FRU 水晶可转火），
    /// 明确的世界停手前瞻提示（&gt;0）仍按既有停手处理。
    /// </summary>
    public long GlobalDowntimeInMs
    {
        get
        {
            if (GlobalActionLocked || !HasAttackableTarget)
                return DowntimeInMs;
            var inUntargetableWindow = Timeline.IsUntargetableAt(TimelineNowMs);
            var timelineDowntime = inUntargetableWindow ? long.MaxValue : Timeline.NextDowntimeInMs(TimelineNowMs);
            var worldDowntime = Frame.WorldHints.IsAvailable && Frame.WorldHints.NextDowntimeInMs is >= 0 and var hint
                ? (hint == 0 && inUntargetableWindow ? long.MaxValue : hint)
                : long.MaxValue;
            return Math.Min(timelineDowntime, worldDowntime);
        }
    }
    public bool DowntimeSoon => GlobalDowntimeInMs <= 2 * GcdMs;

    /// <summary>下一发真实起手的预计等待（当前 GCD 剩余时间；仅计一次）。</summary>
    public long CastStartDelayMs
    {
        get
        {
            var remaining = Frame.ExecutionWindow.GcdRemainingMs ?? 0L;
            return remaining > 0 ? remaining : 0L;
        }
    }

    /// <summary>读取动作在本帧的真实有效读条时长；缺失时按当前等级事实回退（74 级起 1.3s，以下 1.8s；奥义斩浪 1.3s）。</summary>
    public long EffectiveCastMs(ActionCatalogKey key)
    {
        if (FrameQuery.Action(Frame, key) is { CastTimeMs: > 0 and var cast })
            return cast;
        return key == OgiNamikiri.Key ? 1_300L : IaijutsuCastMs;
    }

    /// <summary>
    /// 判断指定时长的读条当前能否启动：先过 HardcastGuard（移动/停手/位置不安全/断条防抖），
    /// 已知同源纯驻留预算 <see cref="WorldHints.MaxStationaryMs"/> 时扣起手等待后与滑步信用共同判定；
    /// 未知安全驻留时按旧保守门控（含旧 <see cref="WorldHints.MaxCastTimeMs"/>），不用滑步信用放宽。
    /// </summary>
    public bool CanStartHardcast(long castMs)
    {
        if (EvalMode == GcdEvalMode.ForecastUnconstrained)
            return true;
        if (Frame.Player.IsMoving == true && !IgnoreMeasuredMovement)
            return false;

        // 先做不含旧读条上限的硬阻塞/断条防抖判定（停手/位置不安全/断条宽限）。
        if (HardBlockedWithoutMeasuredMovement())
            return false;
        if (castMs <= 0)
            return true;

        var hints = Frame.WorldHints;
        if (hints.IsAvailable && hints.MaxStationaryMs is { } stationary)
        {
            if (stationary < 0)
                return false;
            var credit = Math.Min(castMs, SlidecastCreditMs);
            var requiredStill = castMs - credit;
            var startDelay = CastStartDelayMs;
            if (startDelay > stationary)
                return false;
            return requiredStill <= stationary - startDelay;
        }

        // 未知安全驻留：按旧保守上限，不用滑步信用放宽。
        return !(hints.IsAvailable && hints.MaxCastTimeMs is >= 0 and var maxCast && maxCast < castMs);
    }

    // HardcastGuard.CannotHardcast 去掉实测移动项后的硬阻塞/断条防抖判定（纯前瞻停步计划可忽略当前位移）。
    private bool HardBlockedWithoutMeasuredMovement()
    {
        var hints = Frame.WorldHints;
        if (Frame.HoldCasts
            || hints.MaxCastTimeMs is <= 0
            || hints is { IsPositionSafe: false, MaxCastTimeMs: null })
        {
            return true;
        }

        var lastCancelledAtMs = Policy.TrackerSnapshot.LastCastCancelledAtMs;
        if (!HardcastGuard.WasCastCancelledRecently(Frame, lastCancelledAtMs, SamuraiTracker.CastCancelGraceMs)
            || !hints.IsAvailable)
        {
            return false;
        }

        return HardcastGuard.HasActiveMovePressure(Frame)
            || hints.ImminentSpecialMode != WorldSpecialMode.None
            || HardcastGuard.WasCastCancelledRecently(
                Frame,
                lastCancelledAtMs,
                Math.Min(SamuraiTracker.CastCancelGraceMs, HardcastGuard.DefaultUnconditionalCancelGraceMs));
    }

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
    public bool DyingDungeonBoss => HasTarget && DungeonTrashQuery.IsDyingDungeonBoss(Frame, in _target, FightRemainingMs);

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
        && Timeline.TargetDespawnMs(_target.DataId, TimelineNowMs) is { } despawn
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
            GlobalDowntimeInMs,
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
            GlobalDowntimeInMs,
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
                Frame, in target, Distance, GlobalDowntimeInMs, enabled, MeleeRange, baseHoldMs: baseHoldMs);
        }
    }

    public bool IsPrePullBlocked =>
        EvalMode == GcdEvalMode.Execute
        && (Frame.ExecutionWindow.PrePullOpenMs is > 0 || (BypassedOutOfCombatForPull && !AllowCountdownZeroPull));
}
