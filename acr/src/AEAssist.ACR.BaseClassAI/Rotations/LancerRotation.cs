using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Dragoon;
using static AEAssist4.Jobs.Dragoon.DragoonActions;
using static AEAssist4.Jobs.Dragoon.DragoonJobFacts;

namespace AEAssist.ACR.BaseClassAI;

/// <summary>枪术师（1–30 级）独立循环。</summary>
internal static class LancerRotation
{
    public const string RotationId = "ai.lnc";
    private const long PowerSurgeRefreshMs = 7_500;

    private static readonly ActionCatalog Catalog = new([
        TrueThrust, VorpalThrust, LifeSurge, SecondWind, LegSweep, Bloodbath,
        PiercingTalon, Disembowel, Feint, FullThrust, LanceCharge, Potion,
    ]);

    private static readonly RotationUi Ui = BaseClassUi.BuildMelee(
        RotationId,
        Feint.CanonicalId,
        SecondWind.CanonicalId,
        Bloodbath.CanonicalId);

    public static Rotation Create() => Rotation.Create()
        .ActionCatalog(Catalog)
        .Ui(Ui)
        .AoeTargeting(BaseClassSupport.NoOpAoeTargeting)
        .Mitigation(static (frame, _, request) =>
            MeleeMitigationQuery.TrySelectFeint(frame, in request, in Feint, FeintRange, FeintStatus, out var action)
                ? action
                : null)
        .Command(BaseClassUi.CmdMitFeint, static (frame, _) =>
            BaseClassSupport.ExecuteHostileCommand(frame, JobId.Lancer, Feint, FeintRange),
            AcrCommonCommands.MitigationSpec("Apply Feint to the current target.", BaseClassUi.CmdMitFeint))
        .Command(BaseClassUi.CmdMitSecondWind, static (frame, _) =>
            BaseClassSupport.ExecuteSelfCommand(frame, JobId.Lancer, SecondWind),
            AcrCommonCommands.MitigationSpec("Trigger Second Wind self-heal.", BaseClassUi.CmdMitSecondWind))
        .Command(BaseClassUi.CmdMitBloodbath, static (frame, _) =>
            BaseClassSupport.ExecuteSelfCommand(frame, JobId.Lancer, Bloodbath),
            AcrCommonCommands.MitigationSpec("Trigger Bloodbath self-heal.", BaseClassUi.CmdMitBloodbath))
        .Resolver(ResolverLane.Gcd, "lnc-gcd", ResolveGcd)
        .Resolver(ResolverLane.Ogcd, "lnc-ogcd", ResolveOgcd);

    private static ResolverResult ResolveGcd(ICombatFrame frame, ICallbackContext context)
    {
        _ = context;
        if (!frame.ExecutionWindow.CanSubmitGcd
            || !BaseClassSupport.TryActiveLevel(frame, JobId.Lancer, out var level)
            || !BaseClassSupport.CanAttack(frame)
            || !TargetQuery.TryAttackTarget(frame, out var target, out var native))
        {
            return ResolverResult.NoDecision;
        }

        if (TargetQuery.CanReach(frame, TrueThrust.Key, target, MeleeRange))
        {
            var comboActionId = BaseClassSupport.ActiveCombo(frame);
            if (comboActionId == VorpalThrustId
                && level >= FullThrustLevel
                && BaseClassSupport.ReadyHostile(frame, FullThrust, target, MeleeRange, native))
            {
                return IntentBuild.Gcd(FullThrust.Key);
            }

            if (comboActionId == TrueThrustId)
            {
                var powerSurgeRemaining = StatusQuery.RemainingMs(frame, frame.Player.ObjectId, PowerSurgeStatus);
                if (level >= DisembowelLevel
                    && powerSurgeRemaining <= PowerSurgeRefreshMs
                    && BaseClassSupport.ReadyHostile(frame, Disembowel, target, MeleeRange, native))
                {
                    return IntentBuild.Gcd(Disembowel.Key);
                }

                if (level >= VorpalThrustLevel && BaseClassSupport.ReadyHostile(frame, VorpalThrust, target, MeleeRange, native))
                    return IntentBuild.Gcd(VorpalThrust.Key);
            }

            if (BaseClassSupport.ReadyHostile(frame, TrueThrust, target, MeleeRange, native))
                return IntentBuild.Gcd(TrueThrust.Key);
        }

        if (level >= PiercingTalonLevel && BaseClassSupport.ReadyHostile(frame, PiercingTalon, target, RangedReach, native))
            return IntentBuild.Gcd(PiercingTalon.Key);

        return ResolverResult.NoDecision;
    }

    private static ResolverResult ResolveOgcd(ICombatFrame frame, ICallbackContext context)
    {
        _ = context;
        if (!frame.ExecutionWindow.CanSubmitOgcd
            || !BaseClassSupport.TryActiveLevel(frame, JobId.Lancer, out var level)
            || frame.Encounter.InCombat != true
            || !TargetQuery.TryAttackTarget(frame, out var target, out _)
            || !TargetQuery.CanReach(frame, TrueThrust.Key, target, MeleeRange))
        {
            return ResolverResult.NoDecision;
        }

        if (!frame.BurstDisabled && level >= LanceChargeLevel && BaseClassSupport.ReadySelf(frame, LanceCharge))
            return IntentBuild.Ogcd(LanceCharge.Key, WeaveTiming.SecondHalf, ActionTarget.Self);

        if (level >= LifeSurgeLevel
            && !StatusQuery.HasActiveStatus(frame, frame.Player.ObjectId, LifeSurgeStatus)
            && BaseClassSupport.ReadySelf(frame, LifeSurge))
        {
            var comboActionId = BaseClassSupport.ActiveCombo(frame);
            var useNow = (level >= FullThrustLevel && comboActionId == VorpalThrustId)
                || (level is < FullThrustLevel and >= VorpalThrustLevel && comboActionId == TrueThrustId)
                || level < VorpalThrustLevel;
            if (useNow)
                return IntentBuild.Ogcd(LifeSurge.Key, WeaveTiming.Asap, ActionTarget.Self);
        }

        return ResolverResult.NoDecision;
    }
}
