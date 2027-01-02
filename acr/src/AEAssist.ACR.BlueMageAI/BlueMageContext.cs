using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.BlueMageAI.BlueMagePolicy;
using static AEAssist4.Jobs.BlueMage.BlueMageActions;
using static AEAssist4.Jobs.BlueMage.BlueMageJobFacts;

namespace AEAssist.ACR.BlueMageAI;

/// <summary>青魔法师 GCD 优先级链只读帧上下文（栈上值类型，按需计算条件，零堆分配）。</summary>
internal readonly ref struct BlueMageGcdContext
{
    public readonly BlueMagePolicy Policy;
    public readonly ICombatFrame Frame;
    public readonly ICallbackContext? CallbackContext;
    public readonly GcdEvalMode EvalMode;
    public readonly bool HasTarget;
    public readonly EntitySnapshot Target;
    public readonly ulong? Native;
    public readonly int CircleHits;
    public readonly long NowMs;
    public readonly long WaxingLeft;
    public readonly long FightRemainingMs;
    public readonly long NextDowntimeInMs;

    public BlueMageGcdContext(
        BlueMagePolicy policy,
        ICombatFrame frame,
        ICallbackContext? callbackContext,
        GcdEvalMode evalMode,
        bool hasTarget,
        in EntitySnapshot target,
        ulong? native,
        int circleHits,
        long nowMs)
    {
        Policy = policy;
        Frame = frame;
        CallbackContext = callbackContext;
        EvalMode = evalMode;
        HasTarget = hasTarget;
        Target = target;
        Native = native;
        CircleHits = circleHits;
        NowMs = nowMs;
        WaxingLeft = Math.Max(0, Remaining(frame, WaxingNocturneStatus));
        FightRemainingMs = hasTarget ? policy.FightRemainingMs(frame, nowMs) : 0L;
        NextDowntimeInMs = hasTarget ? policy.NextDowntimeInMs(frame, nowMs, hasAttackableTarget: true) : 0L;
    }

    public bool Forecast => EvalMode != GcdEvalMode.Execute;

    public bool HealEnabled => ReadBoolSetting(CallbackContext, BlueMageSettings.Heal);

    public bool CleanseEnabled => ReadBoolSetting(CallbackContext, BlueMageSettings.Cleanse);

    public bool MoonFluteEnabled => ReadBoolSetting(CallbackContext, BlueMageSettings.MoonFlute) && !Frame.BurstDisabled;

    public bool FinalStingEnabled => ReadBoolSetting(CallbackContext, BlueMageSettings.FinalSting, fallback: false);

    public bool ShouldUseGobskin => EvalMode == GcdEvalMode.Execute && Policy.Mitigation.ShouldUseGobskin(Frame);

    public bool FightEnding => HasTarget && FightRemainingMs <= FightEndDumpMs;

    public bool DowntimeImminent => HasTarget && NextDowntimeInMs is > 0 and <= DowntimeDumpMs;

    public bool TimelineBurstHold => HasTarget && Policy.IsTimelineBurstHeld(NowMs, FightRemainingMs);

    public bool DowntimeBurstHold => HasTarget && NextDowntimeInMs is > 0 and <= DowntimeHoldBurstMs;

    public long GcdLeadMs => Forecast ? 0L : QueueLeadMs(Frame, ActionKind.Gcd);

    public long TargetAvailableMs => HasTarget ? Policy.TargetAvailableRemainingMs(in Target, NowMs, NextDowntimeInMs) : 0L;

    public bool SwiftcastActive => HasStatus(Frame, SwiftcastStatus);
    public bool SwiftcastPending =>
        !SwiftcastActive && PendingEffectQuery.IsActionOnDebounce(Frame, Swiftcast.Key, 1_500);

    public bool CannotHardcastWithoutSwiftcast =>
        EvalMode != GcdEvalMode.ForecastUnconstrained
        && (FrameQuery.CannotHardcast(Frame) || EvalMode == GcdEvalMode.ForecastLosslessInstant)
        && !SwiftcastActive;

    public bool Aoe => HasTarget && CircleHits >= 3;

    public bool Cleave2 => HasTarget && CircleHits >= 2;

    public bool HoldBurst => HasTarget && Policy.ShouldHoldBurst(Frame, in Target, CallbackContext, FightRemainingMs);

    public bool DotBlacklisted => HasTarget && Policy.IsDotBlacklisted(Target.DataId);

    public bool BristleActive => HasStatus(Frame, BristleStatus);

    public bool BristlePending => FrameQuery.RecentlyUsedAction(Frame, Bristle.Key, StatusLandGuardMs);

    public bool HarmonizeActive => HasStatus(Frame, HarmonizeStatus);

    public bool HarmonizePending => FrameQuery.RecentlyUsedAction(Frame, Whistle.Key, StatusLandGuardMs);

    public bool TingleActive => HasStatus(Frame, TingleStatus);

    public bool TinglePending => FrameQuery.RecentlyUsedAction(Frame, Tingle.Key, StatusLandGuardMs);

    public bool CanOpenMoonFlute =>
        HasTarget
        && MoonFluteEnabled
        && WaxingLeft == 0
        && !HoldBurst
        && !FrameQuery.RecentlyUsedAction(Frame, MoonFlute.Key, 5_000)
        && !TimelineBurstHold
        && !DowntimeBurstHold
        && FightRemainingMs > 18_000
        && HasMajorBurstReady(Frame, in Target, DotBlacklisted)
        && CanCast(MoonFlute);

    private bool CanApplyLongDot =>
        HasTarget
        && !DotBlacklisted
        && !HoldBurst
        && FightRemainingMs >= 18_000
        && NextDowntimeInMs > 12_000;

    public bool NeedsBreath
    {
        get
        {
            if (!CanApplyLongDot
                || !IsTargetInSelfAoe(Frame, in Target, BreathOfMagicRadius)
                || !IsSpellAvailable(Frame, BreathOfMagic)
                || FrameQuery.RecentlyUsedAction(Frame, BreathOfMagic.Key, StatusLandGuardMs))
            {
                return false;
            }

            var breathRemainingMs = TargetStatusRemaining(Frame, Target.ObjectId, BreathOfMagicStatus);
            var lead = GcdLeadMs;
            return breathRemainingMs <= BreathRefreshMs + lead
                || (breathRemainingMs <= WaxingNocturneDurationMs + WaningNocturneDurationMs + lead && CanOpenMoonFlute);
        }
    }

    public bool NeedsMortalFlame =>
        CanApplyLongDot
        && FightRemainingMs >= 24_000
        && IsSpellAvailable(Frame, MortalFlame)
        && !FrameQuery.RecentlyUsedAction(Frame, MortalFlame.Key, StatusLandGuardMs)
        && TargetStatusRemaining(Frame, Target.ObjectId, MortalFlameStatus) <= 0;

    public bool NeedsSongOfTorment
    {
        get
        {
            if (!HasTarget
                || DotBlacklisted
                || HoldBurst
                || Aoe
                || FightRemainingMs < 15_000
                || NextDowntimeInMs <= 10_000
                || !IsSpellAvailable(Frame, SongOfTorment)
                || FrameQuery.RecentlyUsedAction(Frame, SongOfTorment.Key, StatusLandGuardMs))
            {
                return false;
            }

            var nightbloomImminent = IsSpellAvailable(Frame, Nightbloom)
                && IsTargetInSelfAoe(Frame, in Target, NightbloomRadius)
                && CooldownRemaining(Frame, Nightbloom) <= 6_000
                && !TimelineBurstHold
                && !DowntimeBurstHold;
            return !nightbloomImminent
                && TargetStatusRemaining(Frame, Target.ObjectId, BleedingStatus) <= SongOfTormentRefreshMs + GcdLeadMs;
        }
    }

    public bool TripleReadySoon =>
        HasTarget
        && IsSpellAvailable(Frame, TripleTrident)
        && CooldownRemaining(Frame, TripleTrident) <= 5_000
        && IsTargetReachable(Frame, TripleTrident, in Target, MeleeRange, !Forecast && GcdLeadMs > 0);

    public bool MoonFluteSoon =>
        HasTarget
        && MoonFluteEnabled
        && !HoldBurst
        && !TimelineBurstHold
        && !DowntimeBurstHold
        && FightRemainingMs > 18_000
        && IsSpellAvailable(Frame, MoonFlute)
        && HasMajorBurstReadySoon(Frame, in Target, DotBlacklisted, 8_000);

    public bool ReserveMpForRestore =>
        Frame.Player.CurrentMp < 800
        && ((IsSpellAvailable(Frame, MagicHammer) && CooldownRemaining(Frame, MagicHammer) <= 6_000)
            || (IsSpellAvailable(Frame, CandyCane) && CooldownRemaining(Frame, CandyCane) <= 6_000));

    public bool CanCast(in ActionCatalogEntry action, ulong? nativeTarget = null)
    {
        if (!Ready(Frame, in action, nativeTarget, Forecast) || !CanCastWithMovement(Frame, in action, EvalMode))
            return false;
        if (Forecast)
            return true;

        var castMs = SwiftcastActive ? 0L : Math.Max(0L, FrameQuery.Action(Frame, action.Key)?.CastTimeMs ?? 0L);
        var commitMs = GcdLeadMs + castMs;
        if (WaxingLeft > 0 && WaxingLeft <= commitMs + WaxingExitSafetyMs)
            return false;

        return TargetAvailableMs > commitMs + TargetExitSafetyMs;
    }

    public bool CanReachTarget(in ActionCatalogEntry action, float maxRange) =>
        IsTargetReachable(Frame, in action, in Target, maxRange, !Forecast && GcdLeadMs > 0);
}

/// <summary>青魔法师 oGCD 优先级链只读帧上下文（栈上值类型，按需计算条件，零堆分配）。</summary>
internal readonly ref struct BlueMageOgcdContext
{
    public readonly BlueMagePolicy Policy;
    public readonly ICombatFrame Frame;
    public readonly ICallbackContext? CallbackContext;
    public readonly byte Level;
    public readonly int? CircleHits;
    public readonly bool HasTarget;
    public readonly EntitySnapshot Target;
    public readonly ulong? Native;
    public readonly long NowMs;
    public readonly long WaxingLeft;
    public readonly bool CanRunSurpanakhaChain;
    public readonly long FightRemainingMs;
    public readonly long NextDowntimeInMs;
    public readonly bool CanRunCombatOgcd;

    public BlueMageOgcdContext(
        BlueMagePolicy policy,
        ICombatFrame frame,
        ICallbackContext? callbackContext,
        byte level,
        int? circleHits,
        bool hasTarget,
        in EntitySnapshot target,
        ulong? native,
        long nowMs)
    {
        Policy = policy;
        Frame = frame;
        CallbackContext = callbackContext;
        Level = level;
        CircleHits = circleHits;
        HasTarget = hasTarget;
        Target = target;
        Native = native;
        NowMs = nowMs;
        WaxingLeft = Math.Max(0, Remaining(frame, WaxingNocturneStatus));
        CanRunSurpanakhaChain = hasTarget && !(WaxingLeft == 0 && FrameQuery.RecentlyUsedAction(frame, MoonFlute.Key, 3_000));
        FightRemainingMs = hasTarget ? policy.FightRemainingMs(frame, nowMs) : 0L;
        NextDowntimeInMs = hasTarget ? policy.NextDowntimeInMs(frame, nowMs, hasAttackableTarget: true) : 0L;
        CanRunCombatOgcd = CanRunSurpanakhaChain
            && policy.TargetAvailableRemainingMs(in target, nowMs, NextDowntimeInMs) > QueueLeadMs(frame, ActionKind.Ogcd) + TargetExitSafetyMs;
    }

    public bool HealEnabled => ReadBoolSetting(CallbackContext, BlueMageSettings.Heal);

    public bool AoeEnabled => !Frame.AoeDisabled;

    public bool FightEnding => CanRunCombatOgcd && FightRemainingMs <= FightEndDumpMs;

    public bool DowntimeImminent => CanRunCombatOgcd && NextDowntimeInMs is > 0 and <= DowntimeDumpMs;

    public bool TimelineBurstHold => CanRunCombatOgcd && Policy.IsTimelineBurstHeld(NowMs, FightRemainingMs);

    public bool DowntimeBurstHold => CanRunCombatOgcd && NextDowntimeInMs is > 0 and <= DowntimeHoldBurstMs;

    public bool HoldBurst => CanRunCombatOgcd && Policy.ShouldHoldBurst(Frame, in Target, CallbackContext, FightRemainingMs);

    public bool DotBlacklisted => CanRunCombatOgcd && Policy.IsDotBlacklisted(Target.DataId);

    public bool MoonFluteAvailable =>
        CanRunCombatOgcd
        && ReadBoolSetting(CallbackContext, BlueMageSettings.MoonFlute)
        && !Frame.BurstDisabled
        && IsSpellAvailable(Frame, MoonFlute);

    public bool HoldForMoonFlute =>
        MoonFluteAvailable
        && WaxingLeft == 0
        && !HoldBurst
        && !FightEnding
        && !DowntimeImminent
        && !TimelineBurstHold
        && !DowntimeBurstHold
        && FightRemainingMs > 18_000
        && HasMajorBurstReadySoon(Frame, in Target, DotBlacklisted, 6_000);

    public bool SpendMajorBurst =>
        CanRunCombatOgcd
        && (WaxingLeft > 0
            || !MoonFluteAvailable
            || FightEnding
            || (Policy.GetRaidBuffRemainingMs(Frame, Target.ObjectId) > 0 && !HoldForMoonFlute));
}
