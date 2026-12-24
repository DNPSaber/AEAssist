using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Monk;
using static AEAssist4.Jobs.Monk.MonkActions;
using static AEAssist4.Jobs.Monk.MonkJobFacts;

namespace AEAssist.ACR.BaseClassAI;

/// <summary>格斗家（1–30 级）独立循环。</summary>
internal static class PugilistRotation
{
    public const string RotationId = "ai.pgl";

    private static readonly ActionCatalog Catalog = new([
        Bootshine, TrueStrike, SnapPunch, SecondWind, LegSweep, Bloodbath,
        SteeledMeditation, SteelPeak, TwinSnakes, Feint, ArmOfTheDestroyer, Demolish, Potion,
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
            BaseClassSupport.ExecuteHostileCommand(frame, JobId.Pugilist, Feint, FeintRange),
            AcrCommonCommands.MitigationSpec("Apply Feint to the current target.", BaseClassUi.CmdMitFeint))
        .Command(BaseClassUi.CmdMitSecondWind, static (frame, _) =>
            BaseClassSupport.ExecuteSelfCommand(frame, JobId.Pugilist, SecondWind),
            AcrCommonCommands.MitigationSpec("Trigger Second Wind self-heal.", BaseClassUi.CmdMitSecondWind))
        .Command(BaseClassUi.CmdMitBloodbath, static (frame, _) =>
            BaseClassSupport.ExecuteSelfCommand(frame, JobId.Pugilist, Bloodbath),
            AcrCommonCommands.MitigationSpec("Trigger Bloodbath self-heal.", BaseClassUi.CmdMitBloodbath))
        .Resolver(ResolverLane.Gcd, "pgl-gcd", ResolveGcd)
        .Resolver(ResolverLane.Ogcd, "pgl-ogcd", ResolveOgcd);

    private static ResolverResult ResolveGcd(ICombatFrame frame, ICallbackContext context)
    {
        _ = context;
        if (!frame.ExecutionWindow.CanSubmitGcd
            || !BaseClassSupport.TryActiveLevel(frame, JobId.Pugilist, out var level))
        {
            return ResolverResult.NoDecision;
        }

        // 脱战时若真实量谱未满 5 层斗气，主动打坐禅蓄气。
        if (frame.Encounter.InCombat != true && !frame.IsProactiveAttack)
        {
            if (level >= SteelPeakLevel
                && frame.JobGauge?.Monk is { Chakra: < ChakraCap }
                && BaseClassSupport.ReadySelf(frame, SteeledMeditation))
            {
                return IntentBuild.Gcd(SteeledMeditation.Key, ActionTarget.Self);
            }

            return ResolverResult.NoDecision;
        }

        if (!TargetQuery.TryAttackTarget(frame, out var target, out var native)
            || !TargetQuery.CanReach(frame, Bootshine.Key, target, MeleeRange))
        {
            return ResolverResult.NoDecision;
        }

        if (!frame.AoeDisabled
            && level >= ArmOfTheDestroyerLevel
            && TargetQuery.CountHostileInCircle(frame.Entities.Span, frame.Player.PositionYalms, CircleRadius) >= 3
            && BaseClassSupport.ReadySelf(frame, ArmOfTheDestroyer))
        {
            return IntentBuild.Gcd(ArmOfTheDestroyer.Key, ActionTarget.Self);
        }

        var playerId = frame.Player.ObjectId;
        var hasGauge = frame.JobGauge?.Monk is not null;
        var gauge = frame.JobGauge?.Monk ?? default;

        if (StatusQuery.HasActiveStatus(frame, playerId, CoeurlFormStatus))
        {
            if (level >= DemolishLevel
                && (!hasGauge || gauge.CoeurlFury == 0)
                && BaseClassSupport.ReadyHostile(frame, Demolish, target, MeleeRange, native))
            {
                return IntentBuild.Gcd(Demolish.Key);
            }

            if (level >= SnapPunchLevel && BaseClassSupport.ReadyHostile(frame, SnapPunch, target, MeleeRange, native))
                return IntentBuild.Gcd(SnapPunch.Key);
        }

        if (StatusQuery.HasActiveStatus(frame, playerId, RaptorFormStatus))
        {
            if (level >= TwinSnakesLevel
                && (!hasGauge || gauge.RaptorFury == 0)
                && BaseClassSupport.ReadyHostile(frame, TwinSnakes, target, MeleeRange, native))
            {
                return IntentBuild.Gcd(TwinSnakes.Key);
            }

            if (level >= TrueStrikeLevel && BaseClassSupport.ReadyHostile(frame, TrueStrike, target, MeleeRange, native))
                return IntentBuild.Gcd(TrueStrike.Key);
        }

        return BaseClassSupport.ReadyHostile(frame, Bootshine, target, MeleeRange, native)
            ? IntentBuild.Gcd(Bootshine.Key)
            : ResolverResult.NoDecision;
    }

    private static ResolverResult ResolveOgcd(ICombatFrame frame, ICallbackContext context)
    {
        _ = context;
        if (!frame.ExecutionWindow.CanSubmitOgcd
            || !BaseClassSupport.TryActiveLevel(frame, JobId.Pugilist, out var level)
            || frame.Encounter.InCombat != true
            || level < SteelPeakLevel
            || frame.JobGauge?.Monk is not { Chakra: >= ChakraCost }
            || !TargetQuery.TryAttackTarget(frame, out var target, out var native)
            || !BaseClassSupport.ReadyHostile(frame, SteelPeak, target, MeleeRange, native))
        {
            return ResolverResult.NoDecision;
        }

        return IntentBuild.Ogcd(SteelPeak.Key);
    }
}
