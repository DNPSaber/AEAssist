using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Pictomancer;
using static AEAssist.ACR.PictomancerAI.PictomancerPolicy;
using static AEAssist4.Jobs.Pictomancer.PictomancerActions;
using static AEAssist4.Jobs.Pictomancer.PictomancerJobFacts;

namespace AEAssist.ACR.PictomancerAI;

/// <summary>
/// 绘灵法师单帧栈上求值上下文（<c>readonly ref struct</c>）：仅承载轻量帧核、目标与基础时间轴时刻，
/// 其余画布量谱与爆发条件按需通过 <c>readonly</c> 属性零堆分配计算。
/// </summary>
internal readonly ref struct PictomancerContext
{
    private const long PendingGraceMs = 1_500;
    private static readonly uint[] PaletteFollowUpIds =
    [
        Cyan.CanonicalId,
        Yellow.CanonicalId,
        Magenta.CanonicalId,
        AreaCyan.CanonicalId,
        AreaYellow.CanonicalId,
        AreaMagenta.CanonicalId,
    ];
    private static readonly uint[] HammerFollowUpIds =
    [
        Stamp.CanonicalId,
        Brush.CanonicalId,
        Polish.CanonicalId,
    ];

    private readonly bool _isOgcd;

    private PictomancerContext(
        ICombatFrame frame,
        ICallbackContext? resolverContext,
        PictomancerPolicy policy,
        MotionStateTracker? motion,
        byte level,
        PictomancerGauge gauge,
        GcdEvalMode evalMode,
        EntitySnapshot? aimedAt,
        int? presetHits,
        bool isPrecombat,
        bool isCountdown,
        bool precombatHasTarget,
        bool hasTarget,
        EntitySnapshot target,
        ulong? nativeTarget,
        long nowMs,
        long fightRemainingMs,
        long nextDowntimeInMs,
        bool isOgcd)
    {
        Frame = frame;
        ResolverContext = resolverContext;
        Policy = policy;
        Motion = motion;
        HasState = true;
        Level = level;
        Gauge = gauge;
        EvalMode = evalMode;
        AimedAt = aimedAt;
        PresetHits = presetHits;
        IsPrecombat = isPrecombat;
        IsCountdown = isCountdown;
        PrecombatHasTarget = precombatHasTarget;
        HasTarget = hasTarget;
        Target = target;
        NativeTarget = nativeTarget;
        NowMs = nowMs;
        FightRemainingMs = fightRemainingMs;
        NextDowntimeInMs = nextDowntimeInMs;
        _isOgcd = isOgcd;
    }

    public ICombatFrame Frame { get; }
    public ICallbackContext? ResolverContext { get; }
    public PictomancerPolicy Policy { get; }
    public MotionStateTracker? Motion { get; }
    public bool HasState { get; }
    public byte Level { get; }
    public PictomancerGauge Gauge { get; }
    public GcdEvalMode EvalMode { get; }
    public EntitySnapshot? AimedAt { get; }
    public int? PresetHits { get; }
    public bool IsPrecombat { get; }
    public bool IsCountdown { get; }
    public bool PrecombatHasTarget { get; }
    public bool HasTarget { get; }
    public EntitySnapshot Target { get; }
    public ulong? NativeTarget { get; }
    public long NowMs { get; }
    public long FightRemainingMs { get; }
    public long NextDowntimeInMs { get; }

    public bool Forecast => EvalMode != GcdEvalMode.Execute;
    public bool PrecombatTargetInCombat => PrecombatHasTarget && Target.InCombat == true;

    public bool FightEnding => FightRemainingMs <= (long)Math.Round(PictomancerTuning.Active.FightEndPaintCutoffMs);
    public bool DowntimeImminent => NextDowntimeInMs is > 0 && NextDowntimeInMs <= (long)Math.Round(PictomancerTuning.Active.DowntimeDumpMs);
    public bool TimelineBurstHold => Policy.IsTimelineBurstHeld(NowMs, FightRemainingMs);
    public bool DowntimeBurstHold => NextDowntimeInMs is > 0 and <= 10_000;
    public bool HoldPaintBeforeDowntime
    {
        get
        {
            if (NextDowntimeInMs is <= 0 or > 10_000)
                return false;
            var missingMotifs = (LandscapeMissing && !Frame.BurstDisabled && StarryLeft == 0 ? 1 : 0)
                + (CreatureMotif is not null ? 1 : 0)
                + (WeaponMissing && HammerLeft == 0 ? 1 : 0);
            if (missingMotifs <= 0)
                return false;
            return Policy.NextDowntimeDurationMs(NowMs) >= missingMotifs * MotifRecastMs + 4_000L;
        }
    }
    public long ActiveWindowRemainingMs => Math.Min(FightRemainingMs, NextDowntimeInMs > 0 ? NextDowntimeInMs : long.MaxValue);
    public long GcdDurationMs => Math.Clamp(Frame.ExecutionWindow.GcdDurationMs ?? NormalRecastMs, 1_500L, 3_000L);
    public long EffectiveWindowRemainingMs
    {
        get
        {
            var active = ActiveWindowRemainingMs;
            if (active >= long.MaxValue / 2)
                return active;
            var gcdRem = Forecast || _isOgcd ? Math.Max(0L, Frame.ExecutionWindow.GcdRemainingMs ?? 0L) : 0L;
            return Math.Max(0L, active - gcdRem);
        }
    }

    public ActionCatalogEntry? CreatureMotif => PictomancerPolicy.CreatureMotif(Gauge, Level);
    public bool WeaponMissing => (Gauge.CanvasFlags & PictomancerCanvasFlags.Weapon) == 0;
    public bool LandscapeMissing => (Gauge.CanvasFlags & PictomancerCanvasFlags.Landscape) == 0;
    public long StarryLeft => Remaining(Frame, Starry);
    public long HammerLeft => Remaining(Frame, PictomancerJobFacts.Hammer);

    public bool Moving => Frame.Player.IsMoving == true;
    public bool CannotHardcast => EvalMode switch
    {
        GcdEvalMode.ForecastUnconstrained => false,
        GcdEvalMode.ForecastLosslessInstant => true,
        _ => FrameQuery.CannotHardcast(Frame),
    };
    public bool HasSwift => Remaining(Frame, Swift) > 0;
    public bool CanPaint => !CannotHardcast || HasSwift;

    public long RawStarryCd => StarryCooldown(Frame);
    public long StarryCd => Policy.EffectiveStarryCooldown(RawStarryCd, NowMs, FightRemainingMs);
    public bool StarryReady => !Frame.BurstDisabled && Ready(Frame, StarryMuse);
    public bool WaitForAllyStarry =>
        !Frame.BurstDisabled
        && PartyBuffOverlapQuery.HasOtherPartyMemberBuff(Frame, Starry, _isOgcd ? (StarryReady ? 0 : RawStarryCd) : StarryCd);

    public bool PrepareLandscape =>
        (!Frame.BurstDisabled || TimelineBurstHold)
        && LandscapeMissing
        && StarryLeft == 0
        && !FightEnding
        && FightRemainingMs >= 14_000
        && RawStarryCd + MotifRecastMs <= FightRemainingMs
        && StarryCd <= (long)Math.Round(PictomancerTuning.Active.WeaponReserveMs)
        && Ready(Frame, StarrySkyMotif, forecast: Forecast);

    public int Hits => HasTarget ? CircleHits(Frame, Target, PresetHits) : 0;
    public bool Aoe => Hits >= 3;
    public bool Cleave2 => Hits >= 2;
    public bool SaveBurst => SettingQuery.ReadBoolOrDefault(ResolverContext, PictomancerSettings.DungeonSaveBurst, true);
    public DungeonPackMetrics Pack => HasTarget ? Policy.MeasurePack(Frame, Target) : default;
    public bool HoldDungeonBurst => Pack.IsDungeonTrash && SaveBurst && !Pack.HasHealthyPack();

    public bool HasSubtracting => HasStatus(Frame, Subtractive);
    public bool StarryPending =>
        StarryLeft == 0 && PendingEffectQuery.IsTransitionPending(Frame, StarryMuse.Key, PendingGraceMs);
    public bool PalettePending =>
        !HasSubtracting && PendingEffectQuery.IsTransitionPending(Frame, Palette.Key, PendingGraceMs, PaletteFollowUpIds);
    public bool HammerPending =>
        HammerLeft == 0 && PendingEffectQuery.IsTransitionPending(Frame, HammerMuse.Key, PendingGraceMs, HammerFollowUpIds);
    public ActionCatalogEntry Filler => HasTarget ? Color(Frame, Level, Aoe, HasSubtracting) : Red;
    public bool IsRainbowReady => HasTarget && Remaining(Frame, RainbowReady) > 0 && Ready(Frame, Rainbow, NativeTarget, Forecast);
    public bool IsPrismReady => HasTarget && Remaining(Frame, PrismReady) > 0 && Ready(Frame, Prism, NativeTarget, Forecast);
    public bool HasInverted => HasStatus(Frame, Monochrome);
    public bool IsCometReady => HasTarget && Gauge.Paint > 0 && HasInverted && Ready(Frame, Comet, NativeTarget, Forecast);
    public bool IsHolyReady => HasTarget && Gauge.Paint > 0 && !HasInverted && Ready(Frame, Holy, NativeTarget, Forecast);
    public ActionCatalogEntry? Hammer => HasTarget ? HammerSpell(Frame, Level, HammerLeft, NativeTarget, Forecast) : null;
    public bool ReadyFiller => HasTarget && Ready(Frame, Filler, NativeTarget, Forecast) && (!CannotHardcast || HasSwift);

    public long RaidBuffLeft => HasTarget ? Policy.GetRaidBuffRemainingMs(Frame, Target.ObjectId) : 0;
    public long MedicatedLeft => Remaining(Frame, BurstPotionGuard.MedicatedStatusId);
    public bool InHighBuff => RaidBuffLeft > 0;
    public bool IsPotionAvailableForBurst =>
        !HoldDungeonBurst
        && !TimelineBurstHold
        && !DowntimeBurstHold
        && MedicatedLeft <= 0
        && !FrameQuery.RecentlyUsedAction(Frame, Potion.Key, BurstPotionGuard.HoldMs)
        && SettingQuery.ReadBoolOrDefault(ResolverContext, PictomancerSettings.Potion, false)
        && (BurstWindow.OwnBurstCount == 0 || BurstWindow.IsWithinBurstWindow(22_000, preStartMs: (long)Math.Round(PictomancerTuning.Active.PotionPreStartMs)))
        && FrameQuery.ActionReady(Frame, Potion.Key)
        && FightRemainingMs > BurstPotionGuard.DefaultMinRemainingMs
        && NextDowntimeInMs > BurstPotionGuard.DefaultMinRemainingMs;

    public bool WantsPotionWeaveWindow =>
        StarryLeft > 0
        && IsPotionAvailableForBurst;

    public bool NeedsHammerForPotionWeave =>
        WantsPotionWeaveWindow
        && !Aoe
        && !HasSubtracting
        && !IsCometReady
        && HammerLeft == 0
        && !HammerPending
        && (Gauge.CanvasFlags & PictomancerCanvasFlags.Weapon) != 0
        && Ready(Frame, HammerMuse);

    public bool NeedsInstantWeaveForHighSpeed
    {
        get
        {
            if (HasSubtracting || Gauge.Paint == 0)
                return false;
            var fillerCastMs = FrameQuery.Action(Frame, Filler.Key)?.CastTimeMs ?? 0;
            if (fillerCastMs <= 0)
                return false;
            var lockMs = Math.Max(600L, Frame.ExecutionWindow.WeaveLockBudgetMs ?? 600L)
                + (Frame.ExecutionWindow.EstimatedLatencyMs ?? 0L)
                + (Frame.ExecutionWindow.SafetyMarginMs ?? 0L);
            if (GcdDurationMs - fillerCastMs - 100L >= lockMs)
                return false;
            return StarryReady
                || (OpeningNeedsWing && CanMuse)
                || (!HoldDungeonBurst && (CanPortrait || SpendMuse))
                || (!ReservePalette && Gauge.Palette >= PaletteCost)
                || Gauge.Palette >= PaletteCap;
        }
    }
    public bool MedicatedEnding => MedicatedLeft is > 0 and <= 4_000;
    public bool IsFinalGcdForSwiftRainbow
    {
        get
        {
            if (Level < RainbowLevel || IsPrismReady || IsRainbowReady)
                return false;
            var rem = EffectiveWindowRemainingMs;
            if (rem <= 0 || rem > GcdDurationMs + 150)
                return false;
            return FightRemainingMs <= NextDowntimeInMs || Policy.NextDowntimeDurationMs(NowMs) >= 4_000;
        }
    }

    public bool CanFinishCreaturePortraitInFightEnd
    {
        get
        {
            if (!FightEnding || FightRemainingMs < 5_500 || HoldPaintBeforeDowntime || HasPortrait)
                return false;
            if (CreatureMotif is not { } motif || (motif != WingMotif && motif != MawMotif))
                return false;
            var muse = NextCreatureMuse(Gauge, Level);
            return FrameQuery.Action(Frame, muse.Key) is { CurrentCharges: >= 1 }
                || FrameQuery.Action(Frame, muse.Key) is { NextChargeRemainingMs: >= 0 and <= MotifRecastMs };
        }
    }
    public BurstWindowSnapshot BurstWindow
    {
        get
        {
            var ownBurst = StarryLeft > 0;
            return Policy.ReadBurstWindow(
                Frame,
                HasTarget ? Target : null,
                NowMs,
                RaidBuffLeft,
                ownBurst,
                RawStarryCd);
        }
    }

    public bool IsOpening =>
        (Policy.BurstCadence.OwnBurstCount == 0 && NowMs < OpeningWindowMs)
        || (Policy.BurstCadence.OwnBurstCount == 1
            && Policy.BurstCadence.SinceLastOwnBurstMs(Frame) is >= 0 and < OpeningWindowMs);
    public bool IsAccelerated => StarryLeft > 0 && HasStatus(Frame, Inspiration) && HasStatus(Frame, Hyperphantasia);
    // 未满 100 级时星空内没有天星棱光这类瞬发终结技；加速读条后的剩余窗口插不进能力技，
    // 必须先用已预备的重锤/白圣，或在 GCD 转好前让空闲的减色混合先插进去，
    // 否则五层幻景会被普通三色填充整段吃掉。
    public bool NeedsStarryPaletteWeave =>
        Level < PrismLevel && IsAccelerated && !HasSubtracting && !HasInverted && CanCastStarryPalette;
    // 星空内此刻确实能打出的减色混合（白拿的那份或量谱足够）：规则前置条件与 SubtractivePalette 规则保持一致。
    public bool CanCastStarryPalette =>
        !StarryPending && !PalettePending && !HasSubtracting && !HasInverted
        && !NeedsHammerForPotionWeave && (HasStatus(Frame, FreePalette) || Gauge.Palette >= PaletteCost)
        && (!FightEnding || FightRemainingMs >= 5_000 || Gauge.Paint > 0)
        && Ready(Frame, Palette);
    public bool IsFinishingSubtractive => Filler == Magenta || Filler == AreaMagenta;
    public bool ReservePalette => !Frame.BurstDisabled && !FightEnding
        && StarryCd <= (Cleave2 ? 12_000 : (long)Math.Round(PictomancerTuning.Active.PaletteReserveMs));
    public bool ReserveComet => !Frame.BurstDisabled && !FightEnding
        && StarryCd <= (Cleave2 ? 12_000 : Policy.HasBurstAlignment(Frame) ? (long)Math.Round(PictomancerTuning.Active.CometReserveMs) : (long)Math.Round(PictomancerTuning.Active.PaletteReserveMs));
    // 关闭爆发时不再预留重锤；但时间轴临近允许窗、处于暂缓期时照常预留，让重锤三连落进允许窗。
    public bool ReserveWeapon => (!Frame.BurstDisabled || TimelineBurstHold) && !FightEnding
        && StarryCd <= (long)Math.Round(PictomancerTuning.Active.WeaponReserveMs);
    public bool HammerUrgent => HammerLeft <= (Level >= HammerComboLevel ? 3 : 1) * NormalRecastMs + 600;
    public bool RaidBuffEnding => RaidBuffLeft is > 0 and <= 2_800;
    public bool PaletteCapping => !HasSubtracting && HasInverted && Gauge.Palette >= PaletteCap - PaletteGain;
    public bool FillerHammer
    {
        get
        {
            ref readonly var tune = ref PictomancerTuning.Active;
            if (Level < HammerComboLevel || GcdDurationMs < 2_250L || StarryCd <= (long)Math.Round(tune.HammerFillMinStarryCdMs))
                return false;
            var guard = Math.Min(StarryCd, (long)Math.Round(tune.HammerCapGuardMs));
            return WillCap(Frame, HammerMuse, guard);
        }
    }

    // 避让期间照常打能独立使用的爆发动作，自身星空状态仍单独判定。
    public bool SpendBurst => StarryLeft > 0 || WaitForAllyStarry || FightEnding;
    public ActionCatalogEntry? CreatureMuse => PictomancerPolicy.CreatureMuse(Gauge.CanvasFlags);
    public ActionCatalogEntry Portrait => (Gauge.CreatureFlags & PictomancerCreatureFlags.MadeenPortrait) != 0 ? Madeen : Moogle;
    public bool HasPortrait => (Gauge.CreatureFlags & PortraitMask) != 0;
    public bool CanPortrait => HasTarget && HasPortrait && Ready(Frame, Portrait, NativeTarget);
    public bool CanMuse =>
        HasTarget
        && CreatureMuse is { } muse
        && Ready(Frame, muse, NativeTarget)
        && !PendingEffectQuery.IsActionOnDebounce(Frame, muse.Key, PendingGraceMs);

    public bool SpendMuse
    {
        get
        {
            if (!CanMuse || HoldDungeonBurst || CreatureMuse is not { } prepared)
                return false;

            var isDungeonTrash = Pack.IsDungeonTrash && SaveBurst;
            var creatureCharges = FrameQuery.Action(Frame, prepared.Key);
            var dungeonCreatureReady = !isDungeonTrash
                || StarryLeft > 0
                || (creatureCharges?.MaximumCharges ?? 1) < 2
                || WillCap(Frame, prepared, 12_000);
            if (!dungeonCreatureReady)
                return false;

            var state = PictomancerMicroRollout.FromContext(in this, creatureCharges);
            return PictomancerMicroRollout.ShouldSpendCreatureMuse(in state, prepared == PomMuse);
        }
    }

    public bool OverwritesPortrait => HasPortrait && (CreatureMuse == WingMuse || CreatureMuse == MawMuse);
    public bool OpeningNeedsWing =>
        IsOpening
        && Level >= RainbowLevel
        && RawStarryCd == 0
        && (CreatureMuse == PomMuse || PictomancerPolicy.CreatureMotif(Gauge, Level) == WingMotif);

    /// <summary>构建用于 GCD 优先级评估的单帧上下文。</summary>
    public static PictomancerContext ForGcd(
        ICombatFrame frame,
        PictomancerPolicy policy,
        byte level,
        PictomancerGauge gauge,
        EntitySnapshot? aimedAt,
        int? circleHits,
        GcdEvalMode evalMode,
        ICallbackContext? context)
    {
        var isPrecombat = frame.Encounter.InCombat != true && !frame.IsProactiveAttack;
        if (isPrecombat)
        {
            var isCountdown = TargetSelection.PhaseOf(frame) == TargetSelectionPhase.Countdown;
            EntitySnapshot preTarget = default;
            ulong? preNative = null;
            var preHasTarget = !isCountdown && TryAttackTarget(frame, null, out preTarget, out preNative);
            return new PictomancerContext(
                frame, context, policy, motion: null, level, gauge, evalMode, aimedAt, circleHits,
                isPrecombat: true, isCountdown, precombatHasTarget: preHasTarget,
                hasTarget: false, preTarget, preNative,
                nowMs: 0, fightRemainingMs: long.MaxValue, nextDowntimeInMs: long.MaxValue,
                isOgcd: false);
        }

        policy.RefreshTimeline();
        var nowMs = policy.TimelineNowMs(frame);
        var hasTarget = TryAttackTarget(frame, aimedAt, out var target, out var native);
        return new PictomancerContext(
            frame, context, policy, motion: null, level, gauge, evalMode, aimedAt, circleHits,
            isPrecombat: false, isCountdown: false, precombatHasTarget: false,
            hasTarget, target, native,
            nowMs,
            policy.Timeline.FightRemainingMs(nowMs),
            policy.Timeline.NextDowntimeInMs(nowMs),
            isOgcd: false);
    }

    /// <summary>构建用于 oGCD 优先级评估的单帧上下文。</summary>
    public static PictomancerContext ForOgcd(
        ICombatFrame frame,
        PictomancerPolicy policy,
        MotionStateTracker? motion,
        byte level,
        PictomancerGauge gauge,
        EntitySnapshot target,
        ulong? native,
        int? circleHits,
        ICallbackContext? context)
    {
        policy.RefreshTimeline();
        var nowMs = policy.TimelineNowMs(frame);
        return new PictomancerContext(
            frame, context, policy, motion, level, gauge, GcdEvalMode.Execute, aimedAt: target, circleHits,
            isPrecombat: false, isCountdown: false, precombatHasTarget: false,
            hasTarget: true, target, native,
            nowMs,
            policy.Timeline.FightRemainingMs(nowMs),
            policy.Timeline.NextDowntimeInMs(nowMs),
            isOgcd: true);
    }

    private static PictomancerCreatureFlags PortraitMask => PictomancerJobFacts.Portrait;
}
