using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Paladin;
using static AEAssist4.Jobs.Paladin.PaladinActions;
using static AEAssist4.Jobs.Paladin.PaladinJobFacts;

namespace AEAssist.ACR.BaseClassAI;

/// <summary>剑术师（1–30 级）独立循环。</summary>
internal static class GladiatorRotation
{
    public const string RotationId = "ai.gla";
    private const string AutoPullKey = "gla.auto-pull";

    private static readonly ActionCatalog Catalog = new([
        FastBlade, FightOrFlight, RiotBlade, TotalEclipse, Rampart, ShieldBash,
        LowBlow, ShieldLob, Provoke, Interject, Reprisal, RageOfHalone, Potion,
    ]);

    private static readonly TankEnmitySpec EnmitySpec = new(
        JobId.Gladiator,
        1,
        100,
        AutoPullKey,
        FastBlade,
        ShieldLob,
        ShieldLobLevel,
        TotalEclipse,
        TotalEclipse,
        Provoke,
        MeleeRange,
        RangedReach,
        ProvokeRange,
        CircleRadius,
        Accepts);

    private static readonly RotationUi Ui = BaseClassUi.BuildTank(
        RotationId,
        AutoPullKey,
        Rampart.CanonicalId,
        Reprisal.CanonicalId,
        Interject.CanonicalId);

    public static Rotation Create() => Rotation.Create()
        .ActionCatalog(Catalog)
        .Ui(Ui)
        .AoeTargeting(BaseClassSupport.NoOpAoeTargeting)
        .Mitigation(static (frame, _, request) => BaseClassSupport.SelectTankRaidwideMitigation(
            frame, request, Reprisal, Rampart, ReprisalStatus, RampartStatus))
        .TankBusterMitigation(
            static (frame, _, request) => BaseClassSupport.SelectTankBusterMitigation(
                frame, request, Rampart, extraSelf: null, RampartStatus, extraStatus: 0),
            includePartyTargets: true)
        .Command(BaseClassUi.CmdMitRampart, static (frame, _) =>
            BaseClassSupport.ExecuteSelfCommand(frame, JobId.Gladiator, Rampart),
            AcrCommonCommands.MitigationSpec("Trigger Rampart self-mitigation.", BaseClassUi.CmdMitRampart))
        .Command(BaseClassUi.CmdMitReprisal, static (frame, _) =>
            BaseClassSupport.ExecuteSelfCommand(frame, JobId.Gladiator, Reprisal),
            AcrCommonCommands.MitigationSpec("Trigger Reprisal raidwide mitigation.", BaseClassUi.CmdMitReprisal))
        .Command(BaseClassUi.CmdUtilInterrupt, static (frame, _) =>
            AcrCommonCommands.ExecuteInterrupt(frame, Interject, MeleeRange, JobId.Gladiator, minLevel: 1, maxLevel: 100),
            AcrCommonCommands.UtilitySpec("Interrupt an interruptible enemy cast with Interject.", BaseClassUi.CmdUtilInterrupt))
        .Resolver(ResolverLane.Pull, "gla-pull", static (frame, context) =>
            TankDungeonEnmity.Pull(frame, context, in EnmitySpec))
        .Resolver(ResolverLane.Always, "gla-idle-enmity-ogcd", static (frame, context) =>
            TankDungeonEnmity.IdleOgcd(frame, context, in EnmitySpec))
        .Resolver(ResolverLane.Gcd, "gla-enmity-gcd", static (frame, context) =>
            TankDungeonEnmity.Gcd(frame, context, in EnmitySpec))
        .Resolver(ResolverLane.Gcd, "gla-gcd", ResolveGcd)
        .Resolver(ResolverLane.Ogcd, "gla-ogcd", ResolveOgcd);

    private static bool Accepts(ActionCatalogEntry entry, uint resolvedId) =>
        resolvedId == entry.CanonicalId;

    private static ResolverResult ResolveGcd(ICombatFrame frame, ICallbackContext context)
    {
        _ = context;
        if (!frame.ExecutionWindow.CanSubmitGcd
            || !BaseClassSupport.TryActiveLevel(frame, JobId.Gladiator, out var level)
            || !BaseClassSupport.CanAttack(frame)
            || !TargetQuery.TryAttackTarget(frame, out var target, out var native))
        {
            return ResolverResult.NoDecision;
        }

        if (TargetQuery.CanReach(frame, FastBlade.Key, target, MeleeRange))
        {
            if (!frame.AoeDisabled
                && level >= TotalEclipseLevel
                && TargetQuery.CountHostileInCircle(frame.Entities.Span, frame.Player.PositionYalms, CircleRadius) >= 2
                && BaseClassSupport.ReadySelf(frame, TotalEclipse))
            {
                return IntentBuild.Gcd(TotalEclipse.Key, ActionTarget.Self);
            }

            var comboActionId = BaseClassSupport.ActiveCombo(frame);
            if (comboActionId == RiotBlade.CanonicalId
                && level >= RageOfHaloneLevel
                && BaseClassSupport.ReadyHostile(frame, RageOfHalone, target, MeleeRange, native))
            {
                return IntentBuild.Gcd(RageOfHalone.Key);
            }

            if (comboActionId == FastBlade.CanonicalId
                && level >= RiotBladeLevel
                && BaseClassSupport.ReadyHostile(frame, RiotBlade, target, MeleeRange, native))
            {
                return IntentBuild.Gcd(RiotBlade.Key);
            }

            if (BaseClassSupport.ReadyHostile(frame, FastBlade, target, MeleeRange, native))
                return IntentBuild.Gcd(FastBlade.Key);
        }

        if (level >= ShieldLobLevel && BaseClassSupport.ReadyHostile(frame, ShieldLob, target, RangedReach, native))
            return IntentBuild.Gcd(ShieldLob.Key);

        return ResolverResult.NoDecision;
    }

    private static ResolverResult ResolveOgcd(ICombatFrame frame, ICallbackContext context)
    {
        if (!frame.ExecutionWindow.CanSubmitOgcd
            || !BaseClassSupport.TryActiveLevel(frame, JobId.Gladiator, out var level))
        {
            return ResolverResult.NoDecision;
        }

        if (TankDungeonEnmity.Ogcd(frame, context, in EnmitySpec) is { Outcome: ResolverOutcome.Execute } provoke)
            return provoke;

        if (!frame.BurstDisabled
            && frame.Encounter.InCombat == true
            && level >= FightOrFlightLevel
            && TargetQuery.TryAttackTarget(frame, out var target, out _)
            && TargetQuery.CanReach(frame, FastBlade.Key, target, MeleeRange)
            && BaseClassSupport.ReadySelf(frame, FightOrFlight))
        {
            return IntentBuild.Ogcd(FightOrFlight.Key, WeaveTiming.SecondHalf, ActionTarget.Self);
        }

        return ResolverResult.NoDecision;
    }
}
