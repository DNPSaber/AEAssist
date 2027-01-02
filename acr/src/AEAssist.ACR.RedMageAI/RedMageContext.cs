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
    public long FightRemainingMs => IsPrecombatGcd ? long.MaxValue : Policy.RefreshTimeline().FightRemainingMs(Frame, NowMs);
    public long NextDowntimeInMs => IsPrecombatGcd
        ? long.MaxValue
        : Policy.RefreshTimeline().EffectiveDowntimeInMs(Frame, NowMs, HasAttackTarget);
    public bool FightEnding => !IsPrecombatGcd && FightRemainingMs <= (long)Math.Round(RedMageTuning.Active.FightEndDumpMs);
    public bool DowntimeImminent => !IsPrecombatGcd && NextDowntimeInMs > 0 && NextDowntimeInMs <= (long)Math.Round(RedMageTuning.Active.DowntimeDumpMs);
    public bool TimelineBurstHold => !IsPrecombatGcd && Policy.IsTimelineBurstHeld(NowMs, FightRemainingMs);
    public bool DowntimeBurstHold => !IsPrecombatGcd && NextDowntimeInMs is > 0 and <= 10_000;

    public bool SaveBurst => !Frame.DungeonSaveBurstDisabled;

    public bool HoldDungeonBurst
    {
        get
        {
            if (IsPrecombatGcd || !SaveBurst)
                return false;

            var target = Target;
            var pack = Policy.MeasurePack(Frame, in target);
            return (pack.IsDungeonTrash && !pack.HasHealthyPack())
                || DungeonTrashQuery.IsDyingDungeonBoss(Frame, in target, FightRemainingMs);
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
            return DungeonTrashQuery.IsDyingDungeonPackOrBoss(Frame, in target, in pack, FightRemainingMs);
        }
    }

    public long EmboldenLeftMs => IsPrecombatGcd ? 0L : RedMagePolicy.Remaining(Frame, EmboldenSelfStatus);
    public long EmboldenCdMs => IsPrecombatGcd ? EmboldenRecastMs : RedMagePolicy.EmboldenCooldown(Frame);
    public long RaidBuffLeftMs => IsPrecombatGcd ? 0L : Policy.GetRaidBuffRemainingMs(Frame, Target.ObjectId);
    public long MedicatedLeftMs => IsPrecombatGcd ? 0L : RedMagePolicy.Remaining(Frame, BurstPotionGuard.MedicatedStatusId);
    public bool InBurst => !IsPrecombatGcd && (EmboldenLeftMs > 0 || RaidBuffLeftMs > 0 || MedicatedLeftMs is > 0 and <= 4_000 || (IsOgcd && FightEnding));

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

    public BurstWindowSnapshot BurstWindow
    {
        get
        {
            if (IsPrecombatGcd)
                return default;

            var ownBurst = EmboldenLeftMs > 0;
            long? emboldenCd = Level >= EmboldenLevel ? EmboldenCdMs : null;
            return Policy.ReadBurstWindow(
                Frame,
                HasAttackTarget ? Target : null,
                NowMs,
                TrackerSnapshot.BurstCadence,
                ownBurst,
                emboldenCd);
        }
    }

    public bool IsRepeatBurstWindow =>
        !IsPrecombatGcd
        && TrackerSnapshot.IsRepeatBurst(Frame, Level)
        && !FightEnding
        && !DowntimeImminent;

    public bool GcdDoubleWindow => IsRepeatBurstWindow && !Frame.BurstDisabled && EmboldenLeftMs == 0;
    public bool ShouldEnterMelee => !IsPrecombatGcd && RedMagePolicy.ShouldEnterMelee(in this);

    public bool EmboldenReady => !IsPrecombatGcd && !Frame.BurstDisabled && Level >= EmboldenLevel && RedMagePolicy.Ready(Frame, Embolden);

    public bool Sustained => !IsPrecombatGcd && TrackerSnapshot.IsSustained(Frame);
    public bool ThirdBlade => ManaStacks >= ManaStacksCap;
    public bool SecondBlade => ManaStacks == 2 && (Combo == Zwerchhau.CanonicalId || Combo == EnchantedZwerchhau.CanonicalId);

    public bool SecondBladeEmboldenHold =>
        IsOgcd
        && IsRepeatBurstWindow
        && SecondBlade
        && EmboldenReady
        && !HoldDungeonBurst
        && !TimelineBurstHold
        && !DowntimeBurstHold
        && FightRemainingMs > 8_000;

    private bool JustEmboldened => FrameQuery.Action(Frame, Embolden.Key) is
        { IsUnlocked: true, CooldownRemainingMs: > EmboldenRecastMs - 2_200 and <= EmboldenRecastMs };

    public bool PairedWindow =>
        !IsPrecombatGcd
        && IsRepeatBurstWindow
        && ThirdBlade
        && (EmboldenLeftMs > 0 || JustEmboldened);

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
            // 魔元化会打断进行中的连击，但不消耗已攒魔元层数；仅当存在未完连击步（含待释放核爆/神圣）时暂缓。
            var hasComboToProtect = ManaStacks >= ManaStacksCap
                || Combo == Riposte.CanonicalId || Combo == EnchantedRiposte.CanonicalId
                || Combo == Zwerchhau.CanonicalId || Combo == EnchantedZwerchhau.CanonicalId
                || Combo == EnchantedMoulinet.CanonicalId || Combo == EnchantedMoulinetDeux.CanonicalId
                || Combo == Verflare.CanonicalId || Combo == Verholy.CanonicalId || Combo == Scorch.CanonicalId;
            var recoverAfterFinisher = IsRepeatBurstWindow && !hasComboToProtect && (EmboldenLeftMs > 0 || JustEmboldened);
            var emboldenActiveOrJustUsed = EmboldenLeftMs > 0 || JustEmboldened;
            var holdForEmboldenAlign = Level >= EmboldenLevel
                && !emboldenActiveOrJustUsed
                && EmboldenCdMs > 0
                && !FightEnding
                && (FightRemainingMs == long.MaxValue || FightRemainingMs > EmboldenCdMs + 12_000);
            if (holdForEmboldenAlign)
                return false;
            var paired = PairedWindow;
            return (!IsRepeatBurstWindow && !hasComboToProtect && !manaHigh) || paired || recoverAfterFinisher;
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
    public bool AutoEngage => true;
    public bool AutoDisplace => SettingQuery.ReadBoolOrDefault(CallbackContext, RedMageSettings.Displace, false);
    public bool ReserveCorps => SettingQuery.ReadBoolOrDefault(CallbackContext, RedMageSettings.ReserveCorps, false);
    public bool ReserveDisplace => SettingQuery.ReadBoolOrDefault(CallbackContext, RedMageSettings.ReserveDisplace, false);
    public bool HoldDisplacementWhileMoving => SettingQuery.ReadBoolOrDefault(CallbackContext, RedMageSettings.HoldDisplacementWhileMoving, true);
    public bool AutoReprise => SettingQuery.ReadBoolOrDefault(CallbackContext, RedMageSettings.AutoReprise, true);

    /// <summary>
    /// 开启“魔三连打不到时等待”且附魔连击下一步仅因距离够不到、魔元或魔法剑术足以继续时返回 true，
    /// 供 GCD 阶段暂停读条与其他技能空转等待；普通连击、连击过期、资源不足或动作本身不可用时返回 false。
    /// </summary>
    public bool HoldMeleeComboForRange
    {
        get
        {
            if (!EnchantedMeleeComboInProgress)
                return false;
            // 连击会在下一发 GCD 前过期时无需等待：届时连击已断，按常规决策处理。
            if (Frame.ExecutionWindow.GcdRemainingMs is > 0 and var gcdRemaining
                && Frame.Player.Combo is { RemainingMs: var comboRemaining }
                && comboRemaining <= gcdRemaining)
                return false;
            if (!SettingQuery.ReadBoolOrDefault(CallbackContext, RedMageSettings.HoldComboOutOfRange, false))
                return false;
            if (!RedMagePolicy.TryPendingMeleeComboStep(in this, out var next, out var range, out var manaCost))
                return false;
            if (Swordplay <= 0 && (WhiteMana < manaCost || BlackMana < manaCost))
                return false;
            if (!ComboStepReady(next))
                return false;
            return !CanReach(next, range);
        }
    }

    // 当前连击步是否为附魔魔法剑/魔划圆斩连击（远程动作已归一为附魔 ID；
    // 游戏原生 Combo.Action 对魔回刺/魔交击斩记录基础 ID 7504/7512，68 级及以上以魔元层数区分普通连击）。
    private bool EnchantedMeleeComboInProgress
    {
        get
        {
            var combo = Combo;
            if (combo == EnchantedRiposte.CanonicalId || combo == EnchantedZwerchhau.CanonicalId
                || combo == EnchantedMoulinet.CanonicalId || combo == EnchantedMoulinetDeux.CanonicalId)
                return true;

            return (combo == Riposte.CanonicalId || combo == Zwerchhau.CanonicalId)
                && (ManaStacks > 0 || Level < VerflareLevel);
        }
    }

    // 下一步动作除射程外应已可用（解锁、解析、AoE 禁用、原生目标与前瞻冷却均通过），避免被禁用或联动别的技能时白等。
    private bool ComboStepReady(ActionCatalogEntry next)
    {
        if (CanUse(next))
            return true;

        if (FrameQuery.Action(Frame, next.Key) is not { } state
            || state.Availability != Availability.Available
            || state.IsUnlocked != true
            || (!next.RequiresReplacementResolution && state.ResolvedId != next.CanonicalId)
            || (Frame.AoeDisabled && next.HasOffensiveAoe(state.ResolvedId))
            || !ActionReadyQuery.AcceptsNativeTarget(state, NativeTarget))
            return false;

        // 前瞻模态已由 CanUse 按下一发 GCD 窗口校验冷却；实际提交模态再兼容目标超距导致 IsUsable 为 false 的情况。
        if (Forecast)
            return false;

        if (state.IsUsable == true
            || (state.IsOffCooldown == true && state.IsResourceSufficient != false))
            return true;

        // oGCD 插槽或 GCD 冷却中的评估按下一发 GCD 窗口判断冷却与资源，与前瞻路径保持一致。
        return ActionReadyQuery.TryReadyByResolved(
                state,
                next,
                Math.Max(0L, Frame.ExecutionWindow.GcdRemainingMs ?? 0L),
                Frame.AoeDisabled,
                out var resolved,
                nativeTargetObjectId: NativeTarget)
            && (next.RequiresReplacementResolution || resolved == next.CanonicalId);
    }

    public bool AutoHeal => SettingQuery.ReadBoolOrDefault(CallbackContext, RedMageSettings.Heal, false);
    public int HealHpThreshold => RedMagePolicy.ReadHealThresholdPercent(CallbackContext);
    public bool AutoRaise => SettingQuery.ReadBoolOrDefault(CallbackContext, RedMageSettings.AutoRaise, true);
    public long RaiseDelayMs => RedMagePolicy.ReadRaiseDelayMs(CallbackContext);
    public bool RaiseSkipMeleeCombo => SettingQuery.ReadBoolOrDefault(CallbackContext, RedMageSettings.RaiseSkipMeleeCombo, true);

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
