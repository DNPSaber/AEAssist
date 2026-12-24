using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Ninja;
using static AEAssist4.Jobs.Ninja.NinjaActions;
using static AEAssist4.Jobs.Ninja.NinjaJobFacts;

namespace AEAssist.ACR.BaseClassAI;

/// <summary>双剑士（1–30 级）独立循环。</summary>
internal static class RogueRotation
{
    public const string RotationId = "ai.rog";

    private static readonly ActionCatalog Catalog = new([
        SpinningEdge, ShadeShift, GustSlash, SecondWind, Hide, Bloodbath,
        ThrowingDagger, Mug, TrickAttack, Feint, AeolianEdge, Potion,
    ]);

    private static readonly RotationUi Ui = BaseClassUi.BuildMelee(
        RotationId,
        Feint.CanonicalId,
        SecondWind.CanonicalId,
        Bloodbath.CanonicalId,
        ShadeShift.CanonicalId);

    public static Rotation Create() => Rotation.Create()
        .ActionCatalog(Catalog)
        .Ui(Ui)
        .AoeTargeting(BaseClassSupport.NoOpAoeTargeting)
        .Mitigation(static (frame, _, request) =>
            MeleeMitigationQuery.TrySelectFeint(frame, in request, in Feint, FeintRange, FeintStatus, out var action)
                ? action
                : BaseClassSupport.SelectSelfDefenseMitigation(frame, in request, in ShadeShift, ShadeShiftStatus))
        .Command(BaseClassUi.CmdMitFeint, static (frame, _) =>
            BaseClassSupport.ExecuteHostileCommand(frame, JobId.Rogue, Feint, FeintRange),
            AcrCommonCommands.MitigationSpec("Apply Feint to the current target.", BaseClassUi.CmdMitFeint))
        .Command(BaseClassUi.CmdMitShadeShift, static (frame, _) =>
            BaseClassSupport.ExecuteSelfCommand(frame, JobId.Rogue, ShadeShift),
            AcrCommonCommands.MitigationSpec("Trigger Shade Shift self-shield.", BaseClassUi.CmdMitShadeShift))
        .Command(BaseClassUi.CmdMitSecondWind, static (frame, _) =>
            BaseClassSupport.ExecuteSelfCommand(frame, JobId.Rogue, SecondWind),
            AcrCommonCommands.MitigationSpec("Trigger Second Wind self-heal.", BaseClassUi.CmdMitSecondWind))
        .Command(BaseClassUi.CmdMitBloodbath, static (frame, _) =>
            BaseClassSupport.ExecuteSelfCommand(frame, JobId.Rogue, Bloodbath),
            AcrCommonCommands.MitigationSpec("Trigger Bloodbath self-heal.", BaseClassUi.CmdMitBloodbath))
        .Resolver(ResolverLane.Gcd, "rog-gcd", ResolveGcd)
        .Resolver(ResolverLane.Ogcd, "rog-ogcd", ResolveOgcd);

    private static ResolverResult ResolveGcd(ICombatFrame frame, ICallbackContext context)
    {
        _ = context;
        if (!frame.ExecutionWindow.CanSubmitGcd
            || !BaseClassSupport.TryActiveLevel(frame, JobId.Rogue, out var level)
            || !BaseClassSupport.CanAttack(frame)
            || !TargetQuery.TryAttackTarget(frame, out var target, out var native))
        {
            return ResolverResult.NoDecision;
        }

        if (TargetQuery.CanReach(frame, SpinningEdge.Key, target, MeleeRange))
        {
            var comboActionId = BaseClassSupport.ActiveCombo(frame);
            if (comboActionId == GustSlash.CanonicalId
                && level >= AeolianEdgeLevel
                && BaseClassSupport.ReadyHostile(frame, AeolianEdge, target, MeleeRange, native))
            {
                return IntentBuild.Gcd(AeolianEdge.Key);
            }

            if (comboActionId == SpinningEdge.CanonicalId
                && level >= GustSlashLevel
                && BaseClassSupport.ReadyHostile(frame, GustSlash, target, MeleeRange, native))
            {
                return IntentBuild.Gcd(GustSlash.Key);
            }

            if (BaseClassSupport.ReadyHostile(frame, SpinningEdge, target, MeleeRange, native))
                return IntentBuild.Gcd(SpinningEdge.Key);
        }

        if (level >= ThrowingDaggerLevel && BaseClassSupport.ReadyHostile(frame, ThrowingDagger, target, RangedReach, native))
            return IntentBuild.Gcd(ThrowingDagger.Key);

        return ResolverResult.NoDecision;
    }

    private static ResolverResult ResolveOgcd(ICombatFrame frame, ICallbackContext context)
    {
        _ = context;
        if (!frame.ExecutionWindow.CanSubmitOgcd
            || !BaseClassSupport.TryActiveLevel(frame, JobId.Rogue, out var level)
            || frame.Encounter.InCombat != true
            || frame.BurstDisabled
            || !TargetQuery.TryAttackTarget(frame, out var target, out var native)
            || !TargetQuery.CanReach(frame, SpinningEdge.Key, target, MeleeRange))
        {
            return ResolverResult.NoDecision;
        }

        if (level >= MugLevel && BaseClassSupport.ReadyHostile(frame, Mug, target, MeleeRange, native))
            return IntentBuild.Ogcd(Mug.Key, WeaveTiming.SecondHalf);

        if (level >= TrickAttackLevel && BaseClassSupport.ReadyHostile(frame, TrickAttack, target, MeleeRange, native))
            return IntentBuild.Ogcd(TrickAttack.Key, WeaveTiming.SecondHalf);

        return ResolverResult.NoDecision;
    }
}
