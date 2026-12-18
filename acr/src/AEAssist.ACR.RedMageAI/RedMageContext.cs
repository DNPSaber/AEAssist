using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.RedMage.RedMageActions;
using static AEAssist4.Jobs.RedMage.RedMageJobFacts;

namespace AEAssist.ACR.RedMageAI;

/// <summary>
/// 赤魔法师单帧栈上求值上下文（<c>readonly ref struct</c>）：仅持有轻量帧核与追踪器快照，
/// 魔元、读条约束、时间轴、群体命中与爆发窗等派生状态均以按需 <c>readonly</c> 属性或方法零堆分配求值。
/// </summary>
internal readonly ref struct RedMageContext
{
    private const long PendingGraceMs = 1_500;

    private static readonly ActionCatalogKey[] InstantTriggerKeys =
    [
        Acceleration.Key,
        Swiftcast.Key,
    ];

    private static readonly uint[] InstantFollowUpIds =
    [
        VerthunderIII.CanonicalId,
        VeraeroIII.CanonicalId,
        Verthunder.CanonicalId,
        Veraero.CanonicalId,
        Impact.CanonicalId,
        Scatter.CanonicalId,
        Verfire.CanonicalId,
        Verstone.CanonicalId,
        JoltIII.CanonicalId,
        JoltII.CanonicalId,
        Jolt.CanonicalId,
        VerthunderII.CanonicalId,
        VeraeroII.CanonicalId,
        Vercure.CanonicalId,
        Verraise.CanonicalId,
    ];

    private static readonly uint[] ManaficationFollowUpIds =
    [
        EnchantedRiposte.CanonicalId,
        RangedRiposte.CanonicalId,
        EnchantedMoulinet.CanonicalId,
    ];

    /// <summary>构造轻量赤魔法师单帧求值上下文。</summary>
    public RedMageContext(
        ICombatFrame frame,
        ICallbackContext? callbackContext,
        RedMagePolicy policy,
        byte level,
        in RedMageGauge gauge,
        bool hasAttackTarget,
        in EntitySnapshot target,
        ulong? nativeTarget,
        GcdEvalMode evalMode,
        bool isOgcd,
        EntitySnapshot? aimedAt,
        int? circleHitsInput,
        int? coneHitsInput,
        in RedMageTrackerSnapshot trackerSnapshot)
    {
        Frame = frame;
        CallbackContext = callbackContext;
        Policy = policy;
        Level = level;
        Gauge = gauge;
        HasAttackTarget = hasAttackTarget;
        Target = target;
        NativeTarget = nativeTarget;
        EvalMode = evalMode;
        IsOgcd = isOgcd;
        AimedAt = aimedAt;
        CircleHitsInput = circleHitsInput;
        ConeHitsInput = coneHitsInput;
        TrackerSnapshot = trackerSnapshot;
    }

    public ICombatFrame Frame { get; }
    public ICallbackContext? CallbackContext { get; }
    public RedMagePolicy Policy { get; }
    public byte Level { get; }
    public RedMageGauge Gauge { get; }
    public bool HasAttackTarget { get; }
    public EntitySnapshot Target { get; }
    public ulong? NativeTarget { get; }
    public GcdEvalMode EvalMode { get; }
    public bool IsOgcd { get; }
    public EntitySnapshot? AimedAt { get; }
    public int? CircleHitsInput { get; }
    public int? ConeHitsInput { get; }
    public RedMageTrackerSnapshot TrackerSnapshot { get; }

    public bool Forecast => EvalMode != GcdEvalMode.Execute;
    public bool InCombat => Frame.Encounter.InCombat == true;
    public bool IsProactiveAttack => Frame.IsProactiveAttack;
    public bool IsPrecombatGcd => !IsOgcd && !InCombat && !IsProactiveAttack;
    public bool PullWindowFallback => Frame.ExecutionWindow.PullWindowOpen
        && Frame.ExecutionWindow.PrePullOpenMs is not > 0;

    public uint Mp => Frame.Player.CurrentMp ?? 0u;
    public bool Moving => Frame.Player.IsMoving == true;
    public bool CannotHardcast => EvalMode != GcdEvalMode.ForecastUnconstrained && FrameQuery.CannotHardcast(Frame);

    public byte WhiteMana => Gauge.WhiteMana;
    public byte BlackMana => Gauge.BlackMana;
    public byte ManaStacks => Gauge.ManaStacks;
    public uint Combo => RedMagePolicy.NormalizedCombo(Frame);
    public bool InCombo
    {
        get
        {
            var gauge = Gauge;
            return RedMagePolicy.IsInCombo(in gauge, Combo);
        }
    }

    public int CircleHits => RedMagePolicy.CircleHits(Frame, Target, CircleHitsInput);
    public int ConeHits => RedMagePolicy.ConeHits(Frame, Target, ConeHitsInput);
    public bool AoeSpell => CircleHits >= 3;
    public bool AoeCleave2 => CircleHits >= 2;
    public bool AoeMelee => ConeHits >= 3 && Level >= MoulinetLevel;

    private long StatusLeadMs => IsOgcd
        ? Math.Max(0L, Frame.ExecutionWindow.GcdRemainingMs ?? 0L)
        : EvalMode switch
        {
            GcdEvalMode.Execute => Frame.ExecutionWindow.GcdRemainingMs is > 0 and var rem ? rem + 50L : 0L,
            GcdEvalMode.ForecastConstrained => 0L,
            _ => Math.Max(0L, Frame.ExecutionWindow.GcdRemainingMs ?? 0L),
        };

    public long DualcastRemainingMs => RedMagePolicy.Remaining(Frame, DualcastStatus);
    public long SwiftcastRemainingMs => RedMagePolicy.Remaining(Frame, SwiftcastStatus);
    public long AccelerationRemainingMs => RedMagePolicy.Remaining(Frame, AccelerationStatus);

    public long GrandImpactLeftMs => IsPrecombatGcd
        ? RedMagePolicy.Remaining(Frame, GrandImpactReadyStatus)
        : Math.Max(0L, RedMagePolicy.Remaining(Frame, GrandImpactReadyStatus) - StatusLeadMs);

    public long VerfireLeftMs => IsPrecombatGcd
        ? RedMagePolicy.Remaining(Frame, VerfireReadyStatus)
        : Math.Max(0L, RedMagePolicy.Remaining(Frame, VerfireReadyStatus) - StatusLeadMs);

    public long VerstoneLeftMs => IsPrecombatGcd
        ? RedMagePolicy.Remaining(Frame, VerstoneReadyStatus)
        : Math.Max(0L, RedMagePolicy.Remaining(Frame, VerstoneReadyStatus) - StatusLeadMs);

    public long SwordplayLeftMs => IsPrecombatGcd
        ? 0L
        : Math.Max(0L, RedMagePolicy.Remaining(Frame, MagickedSwordplayStatus) - StatusLeadMs);

    public int Swordplay => IsPrecombatGcd
        ? 0
        : (IsOgcd
            ? RedMagePolicy.Stacks(Frame, MagickedSwordplayStatus)
            : (SwordplayLeftMs > 0 ? RedMagePolicy.Stacks(Frame, MagickedSwordplayStatus) : 0));

    public bool Dualcast => IsOgcd || IsPrecombatGcd ? DualcastRemainingMs > 0 : DualcastRemainingMs > StatusLeadMs;
    public bool Swift => IsOgcd || IsPrecombatGcd ? SwiftcastRemainingMs > 0 : SwiftcastRemainingMs > StatusLeadMs;
    public bool Accel => IsOgcd || IsPrecombatGcd ? AccelerationRemainingMs > 0 : AccelerationRemainingMs > StatusLeadMs;
    public bool ManaficationRange => !IsPrecombatGcd && RedMagePolicy.Remaining(Frame, ManaficationStatus) > StatusLeadMs;

    public long NowMs
    {
        get
        {
            if (IsPrecombatGcd)
                return 0L;

            var tracker = TrackerSnapshot;
            return Policy.TimelineNowMs(Frame, in tracker);
        }
    }
    public long FightRemainingMs => IsPrecombatGcd ? long.MaxValue : Policy.RefreshTimeline().FightRemainingMs(NowMs);
    public long NextDowntimeInMs => IsPrecombatGcd ? long.MaxValue : Policy.RefreshTimeline().NextDowntimeInMs(NowMs);
    public bool FightEnding => !IsPrecombatGcd && FightRemainingMs <= (long)Math.Round(RedMageTuning.Active.FightEndDumpMs);
    public bool DowntimeImminent => !IsPrecombatGcd && NextDowntimeInMs > 0 && NextDowntimeInMs <= (long)Math.Round(RedMageTuning.Active.DowntimeDumpMs);
    public bool TimelineBurstHold => !IsPrecombatGcd && Policy.IsTimelineBurstHeld(NowMs, FightRemainingMs);
    public bool DowntimeBurstHold => !IsPrecombatGcd && NextDowntimeInMs is > 0 and <= 10_000;

    public bool SaveBurst => SettingQuery.ReadBoolOrDefault(CallbackContext, RedMageSettings.DungeonSaveBurst, true);

    public bool HoldDungeonBurst
    {
        get
        {
            if (IsPrecombatGcd || !SaveBurst)
                return false;

            var target = Target;
            var pack = Policy.MeasurePack(Frame, in target);
            return pack.IsDungeonTrash && !pack.HasHealthyPack();
        }
    }

    public bool DyingDungeonTrash
    {
        get
        {
            if (IsPrecombatGcd || !SaveBurst)
                return false;

            var target = Target;
            var pack = Policy.MeasurePack(Frame, in target);
            return pack.IsDungeonTrash && pack.IsDyingPack();
        }
    }

    public long EmboldenLeftMs => IsPrecombatGcd ? 0L : RedMagePolicy.Remaining(Frame, EmboldenSelfStatus);
    public long EmboldenCdMs => IsPrecombatGcd ? EmboldenRecastMs : RedMagePolicy.EmboldenCooldown(Frame);
    public long RaidBuffLeftMs => IsPrecombatGcd ? 0L : Policy.GetRaidBuffRemainingMs(Frame, Target.ObjectId);
    public bool InBurst => !IsPrecombatGcd && (EmboldenLeftMs > 0 || RaidBuffLeftMs > 0 || (IsOgcd && FightEnding));

    public bool DualcastPending =>
        !Dualcast
        && !Swift
        && !Accel
        && GrandImpactLeftMs == 0
        && ManaStacks == 0
        && Combo == 0
        && Swordplay == 0
        && TrackerSnapshot.IsDualcastPending(Frame.Header.SampledAtMs);

    public bool HoldForDualcastPending =>
        EvalMode == GcdEvalMode.Execute
        && !IsOgcd
        && DualcastPending;

    public bool InstantBuffPending =>
        !Dualcast
        && !Swift
        && !Accel
        && PendingEffectQuery.IsTransitionPending(
            Frame,
            InstantTriggerKeys,
            PendingGraceMs,
            InstantFollowUpIds);

    public bool ManaficationPending =>
        !ManaficationRange
        && Swordplay == 0
        && PendingEffectQuery.IsTransitionPending(
            Frame,
            Manafication.Key,
            PendingGraceMs,
            ManaficationFollowUpIds);

    public bool HoldFinisherForMp =>
        !IsOgcd
        && Mp < 400
        && ((Combo == Scorch.CanonicalId && Level >= ResolutionLevel)
            || ((Combo == Verflare.CanonicalId || Combo == Verholy.CanonicalId) && Level >= ScorchLevel)
            || (ManaStacks >= ManaStacksCap && Level >= VerflareLevel));

    public BurstRelativeClock BurstClock
    {
        get
        {
            if (IsPrecombatGcd)
                return default;

            var ownBurst = EmboldenLeftMs > 0 || (IsOgcd && FightEnding);
            var rawRaid = Policy.ReadPartyBurst(Frame, Target, NowMs, ownBurst);
            var emboldenCd = Level >= EmboldenLevel ? EmboldenCdMs : (long?)null;
            long? ownCycleCd = emboldenCd is > 0 and < long.MaxValue ? emboldenCd : null;
            return TrackerSnapshot.ReadBurstClock(
                Frame,
                Policy.RefreshTimeline(),
                NowMs,
                rawRaid.RemainingMs,
                rawRaid.ExpectedInMs,
                EmboldenLeftMs > 0,
                ownCycleCd);
        }
    }

    public PartyBurstWindow Raid
    {
        get
        {
            if (IsPrecombatGcd)
                return default;

            var ownBurst = EmboldenLeftMs > 0 || (IsOgcd && FightEnding);
            return Policy.ReadPartyBurst(Frame, Target, NowMs, ownBurst, BurstClock);
        }
    }

    public bool IsRepeatBurstWindow =>
        !IsPrecombatGcd
        && TrackerSnapshot.IsRepeatBurst(Level, BurstClock)
        && !FightEnding
        && !DowntimeImminent;

    public bool GcdDoubleWindow => IsRepeatBurstWindow && !Frame.BurstDisabled && EmboldenLeftMs == 0;
    public bool ShouldEnterMelee => !IsPrecombatGcd && RedMagePolicy.ShouldEnterMelee(in this);

    public bool EmboldenReady => !IsPrecombatGcd && !Frame.BurstDisabled && Level >= EmboldenLevel && RedMagePolicy.Ready(Frame, Embolden);

    public bool WaitForAllyEmbolden =>
        !IsPrecombatGcd
        && !Frame.BurstDisabled
        && PartyBuffOverlapQuery.HasOtherPartyMemberBuff(Frame, EmboldenPartyStatus, EmboldenReady ? 0 : EmboldenCdMs);

    public bool Sustained => !IsPrecombatGcd && TrackerSnapshot.IsSustained(BurstClock);
    public bool ThirdBlade => ManaStacks >= ManaStacksCap;
    public bool SecondBlade => ManaStacks == 2 && (Combo == Zwerchhau.CanonicalId || Combo == EnchantedZwerchhau.CanonicalId);

    public bool SecondBladeEmboldenHold =>
        IsOgcd
        && IsRepeatBurstWindow
        && SecondBlade
        && EmboldenReady
        && !HoldDungeonBurst
        && !WaitForAllyEmbolden
        && !TimelineBurstHold
        && !DowntimeBurstHold
        && FightRemainingMs > 8_000;

    public bool PairedWindow
    {
        get
        {
            if (IsPrecombatGcd || !IsRepeatBurstWindow || !ThirdBlade)
                return false;

            var justEmboldened = FrameQuery.Action(Frame, Embolden.Key) is
                { IsUnlocked: true, CooldownRemainingMs: > EmboldenRecastMs - 2_200 and <= EmboldenRecastMs };
            return EmboldenLeftMs > 0 || justEmboldened;
        }
    }

    public bool CanAttemptManafication
    {
        get
        {
            if (!IsOgcd || Frame.BurstDisabled || Level < ManaficationLevel || Swordplay != 0
                || RedMagePolicy.HasStatus(Frame, MagickedSwordplayStatus)
                || HoldDungeonBurst || TimelineBurstHold || DowntimeBurstHold || FightRemainingMs <= 8_000)
            {
                return false;
            }

            var manaHigh = Math.Min(WhiteMana, BlackMana) >= 50
                && Math.Max(WhiteMana, BlackMana) >= (int)Math.Round(RedMageTuning.Active.ManaficationHighManaMax);
            var recoverAfterFinisher = IsRepeatBurstWindow && !InCombo && EmboldenLeftMs > 0;
            var paired = PairedWindow;
            return ((!IsRepeatBurstWindow && !InCombo && !manaHigh) || paired || recoverAfterFinisher)
                && (!WaitForAllyEmbolden || paired || recoverAfterFinisher);
        }
    }

    public bool HoldForPairedManafication =>
        CanAttemptManafication
        && !RedMagePolicy.Ready(Frame, Manafication)
        && PairedWindow
        && FrameQuery.Action(Frame, Manafication.Key) is { IsUnlocked: true, CooldownRemainingMs: >= 0 and <= 300 };

    public bool HoldForImminentShortCd
    {
        get
        {
            if (!IsOgcd || !Sustained || Moving)
                return false;

            var bladeWindow = Frame.ExecutionWindow;
            if (bladeWindow.GcdRemainingMs is not { } left)
                return false;

            var weaveMs = Math.Max(600L, bladeWindow.WeaveLockBudgetMs ?? 600)
                + (bladeWindow.EstimatedLatencyMs ?? 0)
                + (bladeWindow.SafetyMarginMs ?? 0);
            return left > weaveMs && RedMagePolicy.ShortCooldownSoon(Frame, Math.Min(weaveMs, left - weaveMs));
        }
    }

    public bool AutoCorps => SettingQuery.ReadBoolOrDefault(CallbackContext, RedMageSettings.Corps, true);
    public bool AutoEngage => SettingQuery.ReadBoolOrDefault(CallbackContext, RedMageSettings.Engage, true);
    public bool AutoDisplace => SettingQuery.ReadBoolOrDefault(CallbackContext, RedMageSettings.Displace, false);
    public bool ReserveCorps => SettingQuery.ReadBoolOrDefault(CallbackContext, RedMageSettings.ReserveCorps, false);
    public bool ReserveDisplace => SettingQuery.ReadBoolOrDefault(CallbackContext, RedMageSettings.ReserveDisplace, false);
    public bool HoldDisplacementWhileMoving => SettingQuery.ReadBoolOrDefault(CallbackContext, RedMageSettings.HoldDisplacementWhileMoving, true);
    public bool AutoHeal => SettingQuery.ReadBoolOrDefault(CallbackContext, RedMageSettings.Heal, false);
    public int HealHpThreshold => RedMagePolicy.ReadHealThresholdPercent(CallbackContext);

    /// <summary>判断对敌技能在当前帧（或前瞻窗）与原生目标准入下是否就绪（含 AoE 禁用校验）。</summary>
    public bool CanUse(ActionCatalogEntry action) =>
        RedMagePolicy.Ready(Frame, action, NativeTarget, Forecast);

    /// <summary>判断技能在当前帧与原生目标准入下是否就绪（不考虑前瞻窗）。</summary>
    public bool ReadyOnTarget(ActionCatalogEntry action, bool forecast = false) =>
        RedMagePolicy.Ready(Frame, action, NativeTarget, forecast);

    /// <summary>判断自释放技能是否就绪。</summary>
    public bool ReadySelf(ActionCatalogEntry action) =>
        RedMagePolicy.Ready(Frame, action);

    /// <summary>判断目标是否在指定技能射程内。</summary>
    public bool CanReach(ActionCatalogEntry action, float fallbackRange)
    {
        var target = Target;
        return RedMagePolicy.CanReach(Frame, action, in target, fallbackRange);
    }
}
