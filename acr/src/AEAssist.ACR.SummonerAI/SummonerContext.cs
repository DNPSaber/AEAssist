using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Summoner;
using static AEAssist.ACR.SummonerAI.SummonerPolicy;
using static AEAssist4.Jobs.Summoner.SummonerActions;
using static AEAssist4.Jobs.Summoner.SummonerJobFacts;

namespace AEAssist.ACR.SummonerAI;

/// <summary>
/// 召唤师单帧栈上求值上下文（<c>readonly ref struct</c>）：仅承载轻量帧核、目标与基础时间轴时刻，
/// 其余状态与爆发条件按需通过 <c>readonly</c> 属性零堆分配计算。
/// </summary>
internal readonly ref struct SummonerContext
{
    private SummonerContext(
        ICombatFrame frame,
        ICallbackContext? callbackContext,
        SummonerPolicy policy,
        byte level,
        SummonerGauge gauge,
        GcdEvalMode evalMode,
        EntitySnapshot? aimedAt,
        int? presetHits5,
        int? presetHits8,
        bool isPrecombat,
        bool isCountdown,
        bool hasTarget,
        EntitySnapshot target,
        ulong? nativeTarget,
        long nowMs,
        long fightRemainingMs,
        long nextDowntimeInMs)
    {
        Frame = frame;
        CallbackContext = callbackContext;
        Policy = policy;
        HasState = true;
        Level = level;
        Gauge = gauge;
        EvalMode = evalMode;
        AimedAt = aimedAt;
        PresetHits5 = presetHits5;
        PresetHits8 = presetHits8;
        IsPrecombat = isPrecombat;
        IsCountdown = isCountdown;
        HasTarget = hasTarget;
        Target = target;
        NativeTarget = nativeTarget;
        NowMs = nowMs;
        FightRemainingMs = fightRemainingMs;
        NextDowntimeInMs = nextDowntimeInMs;
    }

    public ICombatFrame Frame { get; }
    public ICallbackContext? CallbackContext { get; }
    public SummonerPolicy Policy { get; }
    public bool HasState { get; }
    public byte Level { get; }
    public SummonerGauge Gauge { get; }
    public GcdEvalMode EvalMode { get; }
    public EntitySnapshot? AimedAt { get; }
    public int? PresetHits5 { get; }
    public int? PresetHits8 { get; }
    public bool IsPrecombat { get; }
    public bool IsCountdown { get; }
    public bool HasTarget { get; }
    public EntitySnapshot Target { get; }
    public ulong? NativeTarget { get; }
    public long NowMs { get; }
    public long FightRemainingMs { get; }
    public long NextDowntimeInMs { get; }

    public bool Forecast => EvalMode != GcdEvalMode.Execute;
    public bool IsForecastLosslessInstant => EvalMode == GcdEvalMode.ForecastLosslessInstant;
    public bool IsForecastUnconstrained => EvalMode == GcdEvalMode.ForecastUnconstrained;

    public int Hits5 => HasTarget ? CircleHits(Frame, Target, SplashRadius, PresetHits5) : 0;
    public int Hits8 => HasTarget ? CircleHits(Frame, Target, UmbralFlareRadius, PresetHits8) : 0;

    public bool Moving => Frame.Player.IsMoving == true;
    public long GcdDurationMs => Math.Clamp(Frame.ExecutionWindow.GcdDurationMs ?? NormalRecastMs, 1_500L, 3_000L);
    public long MedicatedRemainingMs => Remaining(Frame, BurstPotionGuard.MedicatedStatusId);
    public bool CanUseIfritDashSafely =>
        HasTarget
        && Frame.WorldHints.IsDashSafe != false
        && Frame.WorldHints.ImminentSpecialMode != WorldSpecialMode.NoMovement
        && SettingQuery.ReadBoolOrDefault(CallbackContext, SummonerSettings.AutoCrimsonCyclone, true)
        && DamageDashRangeGuard.Allows(Frame, FrameQuery.HitboxDistanceYalms(Frame.Player, Target))
        && CanReachMelee(Frame, Target);

    public bool PreferIfritFirst
    {
        get
        {
            if (Level < EnhancedPotencyLevel || CannotHardcast || Moving || !CanUseIfritDashSafely)
                return false;
            var inBuff = Remaining(Frame, SearingLightStatus) > 0
                || Policy.GetRaidBuffRemainingMs(Frame, Target.ObjectId) > 0;
            var shortWindow = (NextDowntimeInMs is > 0 and <= 20_000) || FightRemainingMs <= 20_000;
            return Hits5 >= 2 || shortWindow || MedicatedRemainingMs > 0 || (Policy.Timeline.HasFacts && inBuff);
        }
    }
    public bool CannotHardcast => EvalMode switch
    {
        GcdEvalMode.ForecastUnconstrained => false,
        GcdEvalMode.ForecastLosslessInstant => true,
        _ => FrameQuery.CannotHardcast(Frame),
    };
    public bool Swift => Remaining(Frame, SwiftcastStatus) > 0;
    public bool CanCast => !CannotHardcast || Swift;

    public bool FightEnding => FightRemainingMs <= (long)Math.Round(SummonerTuning.Active.FightEndDumpMs);
    public bool DowntimeImminent => NextDowntimeInMs is > 0 && NextDowntimeInMs <= (long)Math.Round(SummonerTuning.Active.DowntimeDumpMs);
    public bool DowntimeBurstHold => NextDowntimeInMs is > 0 and <= 10_000;
    public long EffectiveNowMs => NowMs + Math.Max(0, Frame.ExecutionWindow.GcdRemainingMs ?? 0);
    public bool TimelineBurstHold => Policy.IsTimelineBurstHeld(NowMs, FightRemainingMs);
    public bool EffectiveTimelineBurstHold => Policy.IsTimelineBurstHeld(EffectiveNowMs, FightRemainingMs);
    public long NextAllowedBurstInMs => Policy.Timeline.NextAllowedBurstInMs(NowMs);
    public long EffectiveNextAllowedBurstInMs => Policy.Timeline.NextAllowedBurstInMs(EffectiveNowMs);

    public bool SaveBurst => !Frame.DungeonSaveBurstDisabled;
    public DungeonPackMetrics Pack => HasTarget ? Policy.MeasurePack(Frame, Target) : default;
    public bool HoldDungeonBurst => Pack.IsDungeonTrash && SaveBurst && !Pack.HasHealthyPack();
    public bool HoldDyingBossBurst => HasTarget && IsDyingDungeonBoss(Frame, Target, Pack, FightRemainingMs, SaveBurst);
    public bool HoldLongBurst => HoldDungeonBurst || HoldDyingBossBurst;

    public bool SlipstreamWindowValid
    {
        get
        {
            var minWin = (long)Math.Round(SummonerTuning.Active.SlipstreamMinWindowMs);
            return !HoldDungeonBurst
                && (FightRemainingMs >= minWin || FightRemainingMs == long.MaxValue)
                && (NextDowntimeInMs == long.MaxValue || NextDowntimeInMs >= minWin);
        }
    }

    public bool SlipstreamSafe => Swift || (!CannotHardcast && SlipstreamWindowValid);

    public bool HoldForSlipstream
    {
        get
        {
            if (!HasTarget || !SlipstreamWindowValid)
                return false;

            var nextGcdMs = Math.Max(0, Forecast ? Frame.ExecutionWindow.GcdRemainingMs ?? 0 : 0);
            var hasGarudaFavor = HasStatus(Frame, GarudasFavorStatus);
            var garudaFavorLeft = Remaining(Frame, GarudasFavorStatus);
            var effectiveFavorLeft = hasGarudaFavor && garudaFavorLeft == 0
                ? (Gauge.AttunementType == SummonerAttunement.Garuda && Gauge.AttunementRemainingMs > 0
                    ? Gauge.AttunementRemainingMs
                    : long.MaxValue)
                : garudaFavorLeft;
            return effectiveFavorLeft > nextGcdMs + 2_500
                && (hasGarudaFavor || Ready(Frame, Slipstream, NativeTarget, Forecast));
        }
    }

    public bool CanSpendCrimsonStrikeNow =>
        HasTarget && Ready(Frame, CrimsonStrike, NativeTarget, Forecast) && CanReachMelee(Frame, Target);

    public bool HoldForCrimsonStrike
    {
        get
        {
            if (!HasTarget)
                return false;
            if (CanSpendCrimsonStrikeNow)
                return true;

            var nextGcdMs = Math.Max(0, Forecast ? Frame.ExecutionWindow.GcdRemainingMs ?? 0 : 0);
            var crimsonStrikeLeft = Remaining(Frame, CrimsonStrikeReadyStatus);
            return crimsonStrikeLeft > nextGcdMs + 2_500 && crimsonStrikeLeft <= 30_000;
        }
    }

    public long RawSearingCd => SearingLightCooldown(Frame);
    public long SearingCd => Policy.EffectiveSearingLightCooldown(RawSearingCd, NowMs, FightRemainingMs);
    public BurstWindowSnapshot BurstWindow
    {
        get
        {
            var searingActive = Remaining(Frame, SearingLightStatus) > 0;
            var activeRaidRemainingMs = HasTarget ? Policy.GetRaidBuffRemainingMs(Frame, Target.ObjectId) : 0L;
            return Policy.ReadBurstWindow(
                Frame,
                HasTarget ? Target : null,
                NowMs,
                activeRaidRemainingMs,
                searingActive,
                RawSearingCd);
        }
    }
    public bool SearingReady => !Frame.BurstDisabled && Level >= SearingLightLevel && Ready(Frame, SearingLight);
    public bool SearingPending =>
        Remaining(Frame, SearingLightStatus) == 0
        && PendingEffectQuery.IsActionOnDebounce(Frame, SearingLight.Key, 1_500);
    public bool AetherflowSpendPending => Policy.IsAetherflowSpendPending(Frame, Gauge.AetherflowStacks);

    /// <summary>构建用于 GCD 优先级评估的单帧上下文。</summary>
    public static SummonerContext ForGcd(
        ICombatFrame frame,
        SummonerPolicy policy,
        byte level,
        SummonerGauge gauge,
        EntitySnapshot? aimedAt,
        int? circleHits5,
        int? circleHits8,
        GcdEvalMode evalMode,
        ICallbackContext? context)
    {
        var isPrecombat = frame.Encounter.InCombat != true && !frame.IsProactiveAttack;
        if (isPrecombat)
        {
            var isCountdown = OpenerAndManualRecoveryPolicy.WaitingForPull(frame);
            return new SummonerContext(
                frame, context, policy, level, gauge, evalMode, aimedAt, circleHits5, circleHits8,
                isPrecombat: true, isCountdown, hasTarget: false, default, null,
                nowMs: 0, fightRemainingMs: long.MaxValue, nextDowntimeInMs: long.MaxValue);
        }

        var hasTarget = TryAttackTarget(frame, aimedAt, out var target, out var native);
        if (!hasTarget)
        {
            return new SummonerContext(
                frame, context, policy, level, gauge, evalMode, aimedAt, circleHits5, circleHits8,
                isPrecombat: false, isCountdown: false, hasTarget: false, default, null,
                nowMs: 0, fightRemainingMs: long.MaxValue, nextDowntimeInMs: long.MaxValue);
        }

        policy.RefreshTimeline();
        var nowMs = policy.TimelineNowMs(frame);
        return new SummonerContext(
            frame, context, policy, level, gauge, evalMode, aimedAt, circleHits5, circleHits8,
            isPrecombat: false, isCountdown: false, hasTarget: true, target, native,
            nowMs,
            policy.Timeline.FightRemainingMs(frame, nowMs),
            policy.Timeline.EffectiveDowntimeInMs(frame, nowMs, hasAttackableTarget: true));
    }

    /// <summary>构建用于 oGCD 优先级评估的单帧上下文。</summary>
    public static SummonerContext ForOgcd(
        ICombatFrame frame,
        SummonerPolicy policy,
        byte level,
        SummonerGauge gauge,
        EntitySnapshot target,
        ulong? native,
        int? circleHits5,
        int? circleHits8,
        ICallbackContext? context)
    {
        policy.RefreshTimeline();
        var nowMs = policy.TimelineNowMs(frame);
        return new SummonerContext(
            frame, context, policy, level, gauge, GcdEvalMode.Execute, aimedAt: target, circleHits5, circleHits8,
            isPrecombat: false, isCountdown: false, hasTarget: true, target, native,
            nowMs,
            policy.Timeline.FightRemainingMs(frame, nowMs),
            policy.Timeline.EffectiveDowntimeInMs(frame, nowMs, hasAttackableTarget: true));
    }
}
