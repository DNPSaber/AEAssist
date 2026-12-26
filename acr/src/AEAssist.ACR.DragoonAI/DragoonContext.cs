using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Dragoon.DragoonActions;
using static AEAssist4.Jobs.Dragoon.DragoonJobFacts;

namespace AEAssist.ACR.DragoonAI;

/// <summary>龙骑士单帧 GCD 求值上下文（轻量帧核与按需只读属性，栈上零堆分配）。</summary>
internal readonly ref struct DragoonGcdContext(
    DragoonPolicy policy,
    ICombatFrame frame,
    ICallbackContext? context,
    byte level,
    EntitySnapshot target,
    ulong? native,
    EntitySnapshot? aimedAt,
    int? lineHitsInput,
    GcdEvalMode evalMode)
{
    public readonly DragoonPolicy Policy = policy;
    public readonly ICombatFrame Frame = frame;
    public readonly ICallbackContext? Context = context;
    public readonly byte Level = level;
    public readonly EntitySnapshot Target = target;
    public readonly ulong? Native = native;
    public readonly EntitySnapshot? AimedAt = aimedAt;
    public readonly int? LineHitsInput = lineHitsInput;
    public readonly GcdEvalMode EvalMode = evalMode;

    public bool Forecast => EvalMode != GcdEvalMode.Execute;
    public AcrTimelineView Timeline => Policy.RefreshTimeline();
    public long GcdMs => DragoonPolicy.GcdDuration(Frame);
    public float? Distance => FrameQuery.HitboxDistanceYalms(Frame.Player, Target);
    public int Hits => DragoonPolicy.LineHits(Frame, in Target, LineHitsInput);
    public bool Aoe => !Frame.AoeDisabled && Level >= DoomSpikeLevel && Hits >= 3;

    public uint ComboAction =>
        Frame.Player.Combo is { RemainingMs: > 0 } activeCombo ? activeCombo.LastActionId : 0u;

    public bool DraconianFire => DragoonPolicy.Remaining(Frame, DraconianFireStatus) > 0;
    public bool SaveBurst => !Frame.DungeonSaveBurstDisabled;

    public bool MeleeReach
    {
        get
        {
            var meleeEntry = ComboAction == 0 && DraconianFire && Level >= RaidenThrustLevel
                ? RaidenThrust
                : TrueThrust;
            return DragoonPolicy.CanReach(Frame, meleeEntry, in Target, Distance, MeleeRange);
        }
    }

    public long NowMs => Policy.TimelineNowMs(Frame);
    public long FightRemainingMs => Timeline.FightRemainingMs(NowMs);
    public long DowntimeInMs => DragoonPolicy.EffectiveDowntimeInMs(Frame, Timeline, NowMs);

    public bool AllowLowPotencyRangedFiller
    {
        get
        {
            var enabled = SettingQuery.ReadBoolOrDefault(Context, DragoonSettings.AutoRangedFiller, true);
            return Policy.TrackerSnapshot.MeleeEngagement.ShouldAllowLowPotencyRangedFiller(
                Frame, in Target, Distance, DowntimeInMs, enabled, MeleeRange);
        }
    }
}

/// <summary>龙骑士单帧 oGCD 求值上下文（轻量帧核与按需只读属性，栈上零堆分配）。</summary>
internal readonly ref struct DragoonOgcdContext(
    DragoonPolicy policy,
    ICombatFrame frame,
    ICallbackContext? context,
    byte level,
    DragoonGauge gauge,
    EntitySnapshot target,
    ulong? native,
    int? lineHitsInput)
{
    public readonly DragoonPolicy Policy = policy;
    public readonly ICombatFrame Frame = frame;
    public readonly ICallbackContext? Context = context;
    public readonly byte Level = level;
    public readonly DragoonGauge Gauge = gauge;
    public readonly EntitySnapshot Target = target;
    public readonly ulong? Native = native;
    public readonly int? LineHitsInput = lineHitsInput;

    public AcrTimelineView Timeline => Policy.RefreshTimeline();
    public float? Distance => FrameQuery.HitboxDistanceYalms(Frame.Player, Target);
    public bool WithinMelee => DragoonPolicy.CanReach(Frame, TrueThrust, in Target, Distance, MeleeRange);
    public bool ApproachingMeleeSoon =>
        Policy.TrackerSnapshot.MeleeEngagement.IsApproachingMeleeSoon(in Target, Distance, MeleeRange);
    public int Hits => DragoonPolicy.LineHits(Frame, in Target, LineHitsInput);
    public bool Aoe => !Frame.AoeDisabled && Level >= DoomSpikeLevel && Hits >= 3;

    public uint ComboAction =>
        Frame.Player.Combo is { RemainingMs: > 0 } activeCombo ? activeCombo.LastActionId : 0u;

    public long NowMs => Policy.TimelineNowMs(Frame);
    public long FightRemainingMs => Timeline.FightRemainingMs(NowMs);
    public long DowntimeInMs => DragoonPolicy.EffectiveDowntimeInMs(Frame, Timeline, NowMs);
    public bool FightEnding => FightRemainingMs <= DragoonPolicy.FightEndDumpMs;
    public bool DowntimeImminent => DowntimeInMs is > 0 and <= DragoonPolicy.DowntimeDumpMs;
    public bool DowntimeBurstHold => DowntimeInMs is > 0 and <= 10_000;
    public bool LitanyBurstHold => Policy.IsTimelineBurstHeld(NowMs, FightRemainingMs, 35_000);
    public bool ShortBurstHold => Policy.IsTimelineBurstHeld(NowMs, FightRemainingMs, 30_000);

    public bool SaveBurst => !Frame.DungeonSaveBurstDisabled;
    public DungeonPackMetrics Pack => Policy.MeasureTrashCached(Frame, in Target);
    public bool TrashSave => Pack.IsDungeonTrash && SaveBurst;
    public bool BossNearlyDead =>
        SaveBurst
        && Frame.Encounter.IsDungeon == true
        && FightRemainingMs == long.MaxValue
        && Target.IsDummy != true
        && FrameQuery.HpPercent(Target) is <= 5;
    public bool HoldLongTrashBurst => (TrashSave && !Pack.HasHealthyPack()) || BossNearlyDead;
    public bool HoldShortTrashBurst => (TrashSave && Pack.IsDyingPack()) || BossNearlyDead;
    public bool IsDyingPack => Pack.IsDyingPack() || BossNearlyDead;
    public bool IsDyingNonBossTarget => TargetQuery.IsDyingNonBossTarget(in Target);
    public bool IsDyingSingleNonBossAdd => IsDyingNonBossTarget && Hits <= 1;

    public long PowerSurgeLeft => DragoonPolicy.Remaining(Frame, PowerSurgeStatus);

    public BurstWindowSnapshot BurstClock
    {
        get
        {
            var cadence = Policy.TrackerSnapshot.BurstCadence;
            if (Level >= BattleLitanyLevel)
            {
                long? ownCycleCd = BattleLitanyCd is >= 0 and < long.MaxValue ? BattleLitanyCd : null;
                return BurstWindowSnapshot.Read(
                    Frame,
                    Target,
                    Timeline,
                    NowMs,
                    in cadence,
                    BattleLitanyLeft > 0,
                    ownCycleCd,
                    in DragoonPolicy.BurstOptions,
                    cachedRaidRemainingMs: RaidBuffLeft);
            }

            long? lcCd = LanceChargeCd is >= 0 and < long.MaxValue ? LanceChargeCd : null;
            var isMajor = cadence.IsCurrentBurstMajorFor60sJob;
            var untilMajor = cadence.UntilNextMajorBurstMsFor60sJob(lcCd, LanceChargeLeft > 0);
            return BurstWindowSnapshot.Read(
                Frame,
                Target,
                Timeline,
                NowMs,
                in cadence,
                LanceChargeLeft > 0 && isMajor,
                untilMajor,
                in DragoonPolicy.BurstOptions,
                cachedRaidRemainingMs: RaidBuffLeft,
                isCurrentOwnBurstMajor: isMajor);
        }
    }

    public bool OpenerWaitingPowerSurge =>
        Level >= DisembowelLevel
        && PowerSurgeLeft <= 0
        && Frame.Encounter.InCombat == true
        && NowMs < DragoonPolicy.OpenerWindowMs
        && BurstClock.OwnBurstCount <= 1
        && (BurstClock.SinceBurstStartMs is null || BurstClock.SinceBurstStartMs < DragoonPolicy.OpenerWindowMs);

    public bool CanRefreshPowerSurgeSoon =>
        ComboAction is 0 or TrueThrustId or RaidenThrustId or DoomSpikeId or DraconianFuryId
        && (WithinMelee
            || (Level >= SonicThrustLevel && DragoonPolicy.CanReach(Frame, DoomSpike, in Target, Distance, DoomSpikeLineLength)));

    /// <summary>开场或停手/复活后缺失龙枪增伤（+10%）且 1–2 个 GCD 内可补齐时，暂缓交出核心爆发与独立能力技。</summary>
    public bool WaitingForPowerSurge =>
        Level >= DisembowelLevel
        && PowerSurgeLeft <= 0
        && Frame.Encounter.InCombat == true
        && !FightEnding
        && !DowntimeImminent
        && !HoldShortTrashBurst
        && !IsDyingSingleNonBossAdd
        && (OpenerWaitingPowerSurge || CanRefreshPowerSurgeSoon);

    public bool OpenerEarlyForLitany =>
        Frame.Encounter.InCombat == true
        && NowMs < DragoonPolicy.OpenerLitanyMinElapsedMs
        && BurstClock.OwnBurstCount <= 1
        && (BurstClock.SinceBurstStartMs is null || BurstClock.SinceBurstStartMs < DragoonPolicy.OpenerLitanyMinElapsedMs);

    public long LanceChargeLeft => DragoonPolicy.Remaining(Frame, LanceChargeStatus);
    public long BattleLitanyLeft => DragoonPolicy.Remaining(Frame, BattleLitanyStatus);
    public long LifeLeft => Gauge.IsLifeOfTheDragonActive ? Math.Max(0, Gauge.LifeOfTheDragonRemainingMs) : 0;
    public long RaidBuffLeft => Policy.ReadRaidBuffRemainingCached(Frame, Target.ObjectId);
    public bool InOwnBurst => LanceChargeLeft > 0 || BattleLitanyLeft > 0 || LifeLeft > 0;
    public bool InHighBuff => InOwnBurst || RaidBuffLeft > 0;

    public long LanceChargeCd => DragoonPolicy.Cooldown(Frame, LanceCharge);
    public long BattleLitanyCd => DragoonPolicy.Cooldown(Frame, BattleLitany);
    public long GeirskogulCd => DragoonPolicy.Cooldown(Frame, Geirskogul);
    public bool HasPartyLitany => DragoonPolicy.HasStatus(Frame, BattleLitanyStatus);
    public long LifeSurgeLeft => DragoonPolicy.Remaining(Frame, LifeSurgeStatus);
    public long StarcrossLeft => DragoonPolicy.Remaining(Frame, StarcrossReadyStatus);
    public long NastrondLeft => DragoonPolicy.Remaining(Frame, NastrondReadyStatus);
    public long DragonsFlightLeft => DragoonPolicy.Remaining(Frame, DragonsFlightStatus);
    public long DiveReadyLeft => DragoonPolicy.Remaining(Frame, DiveReadyStatus);

    public bool Moving => Frame.Player.IsMoving == true;

    public bool HoldJumpMoving =>
        Moving && SettingQuery.ReadBoolOrDefault(Context, DragoonSettings.HoldJumpWhileMoving, true);

    public bool StardiverSingleWeaveBusy
    {
        get
        {
            if (Frame.ExecutionWindow.ConfirmedWeaveCount <= 0
                && Frame.ExecutionWindow.SubmittedWeaveReservations <= 0)
            {
                return false;
            }

            var stardiverCd = DragoonPolicy.Cooldown(Frame, Stardiver);
            var elapsedInCurrentGcdMs = Math.Max(0, DragoonPolicy.GcdDuration(Frame) - (Frame.ExecutionWindow.GcdRemainingMs ?? 0));
            return (stardiverCd < long.MaxValue && (StardiverRecastMs - stardiverCd) <= elapsedInCurrentGcdMs)
                || (Frame.ExecutionWindow.SubmittedWeaveReservations > 0
                    && PendingEffectQuery.IsActionOnDebounce(Frame, Stardiver.Key,
                        Math.Max(DragoonPolicy.StardiverExpectedLockMs, elapsedInCurrentGcdMs)));
        }
    }

    /// <summary>是否启用坠星冲严格单插选项；默认关闭以保持上游行为。</summary>
    public bool StrictStardiverSingleWeave =>
        SettingQuery.ReadBoolOrDefault(Context, DragoonSettings.StardiverStrictSingleWeave, false);

    /// <summary>仅严格单插模式下，本 GCD 已用坠星冲时阻断常规规则补插。</summary>
    public bool StardiverWeaveBlocked => StrictStardiverSingleWeave && StardiverSingleWeaveBusy;

    public bool AutoDamageDashEnabled =>
        SettingQuery.ReadBoolOrDefault(Context, DragoonSettings.AutoDamageDash, true);

    public bool DashSafe =>
        Frame.WorldHints.IsDashSafe != false
        && Frame.WorldHints.ImminentSpecialMode != WorldSpecialMode.NoMovement;

    public bool PositionUnsafe =>
        Frame.WorldHints.IsAvailable && Frame.WorldHints.IsPositionSafe == false;

    public bool TargetCastingOutOfMelee =>
        !WithinMelee
        && Target.IsCasting == true
        && Frame.WorldHints.IsDashSafe != true;

    public bool CanGapCloseDive =>
        AutoDamageDashEnabled
        && DashSafe
        && (!PositionUnsafe || FightEnding)
        && !TargetCastingOutOfMelee
        && DamageDashRangeGuard.Allows(Frame, Distance);

    public bool WaitForLitany =>
        Level >= BattleLitanyLevel
        && !Frame.BurstDisabled
        && !HoldLongTrashBurst
        && !LitanyBurstHold
        && !HasPartyLitany
        && FightRemainingMs > 8_000
        && BattleLitanyLeft == 0
        && BattleLitanyCd is > 0 and <= 6_000;

    public bool WaitForLanceCharge =>
        Level >= LanceChargeLevel
        && !Frame.BurstDisabled
        && LanceChargeLeft == 0
        && (LanceChargeCd <= 5_000 || ShortBurstHold);

    public long BattleLitanyWaitUntilReadyMs =>
        OpenerEarlyForLitany
            ? Math.Max(BattleLitanyCd, DragoonPolicy.OpenerLitanyMinElapsedMs - NowMs)
            : BattleLitanyCd;

    public bool LanceChargeImminent =>
        Level >= LanceChargeLevel
        && !Frame.BurstDisabled
        && !HoldShortTrashBurst
        && !DowntimeBurstHold
        && !ShortBurstHold
        && !WaitForLitany
        && FightRemainingMs > 6_000
        && LanceChargeLeft == 0
        && LanceChargeCd <= DragoonPolicy.CoreBuffWaitMs;

    public bool BattleLitanyImminent =>
        Level >= BattleLitanyLevel
        && !Frame.BurstDisabled
        && !HoldLongTrashBurst
        && !DowntimeBurstHold
        && !LitanyBurstHold
        && !HasPartyLitany
        && FightRemainingMs > 8_000
        && BattleLitanyLeft == 0
        && BattleLitanyWaitUntilReadyMs <= DragoonPolicy.CoreBuffWaitMs;

    public bool GeirskogulImminent =>
        Level >= GeirskogulLevel
        && !Frame.BurstDisabled
        && !HoldShortTrashBurst
        && !DowntimeBurstHold
        && !WaitForLanceCharge
        && FightRemainingMs > 6_000
        && LifeLeft == 0
        && GeirskogulCd <= DragoonPolicy.CoreBuffWaitMs;

    public bool WaitForCoreBuffs =>
        !FightEnding
        && !DowntimeImminent
        && (LanceChargeImminent || BattleLitanyImminent || GeirskogulImminent);
}
