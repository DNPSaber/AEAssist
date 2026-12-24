using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Warrior;
using static AEAssist4.Jobs.Warrior.WarriorActions;
using static AEAssist4.Jobs.Warrior.WarriorJobFacts;

namespace AEAssist.ACR.BaseClassAI;

/// <summary>斧术师（1–30 级）独立循环。</summary>
internal static class MarauderRotation
{
    public const string RotationId = "ai.mrd";
    private const string AutoPullKey = "mrd.auto-pull";
    private const byte MaimLevel = 4;
    private const byte BerserkLevel = 6;
    private const byte StormsPathLevel = 26;

    private static readonly ActionCatalog Catalog = new([
        HeavySwing, Maim, Burst, Rampart, Overpower, Tomahawk,
        Provoke, Interject, Reprisal, StormsPath, Thrill, Potion,
    ]);

    private static readonly TankEnmitySpec EnmitySpec = new(
        JobId.Marauder,
        1,
        100,
        AutoPullKey,
        HeavySwing,
        Tomahawk,
        TomahawkLevel,
        Overpower,
        Overpower,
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
        Interject.CanonicalId,
        Thrill.CanonicalId);

    public static Rotation Create() => Rotation.Create()
        .ActionCatalog(Catalog)
        .Ui(Ui)
        .AoeTargeting(BaseClassSupport.NoOpAoeTargeting)
        .Mitigation(static (frame, _, request) => BaseClassSupport.SelectTankRaidwideMitigation(
            frame, request, Reprisal, Rampart, ReprisalStatus, RampartStatus))
        .TankBusterMitigation(
            static (frame, _, request) => BaseClassSupport.SelectTankBusterMitigation(
                frame, request, Rampart, Thrill, RampartStatus, ThrillStatus),
            includePartyTargets: true)
        .Command(BaseClassUi.CmdMitRampart, static (frame, _) =>
            BaseClassSupport.ExecuteSelfCommand(frame, JobId.Marauder, Rampart),
            AcrCommonCommands.MitigationSpec("Trigger Rampart self-mitigation.", BaseClassUi.CmdMitRampart))
        .Command(BaseClassUi.CmdMitReprisal, static (frame, _) =>
            BaseClassSupport.ExecuteSelfCommand(frame, JobId.Marauder, Reprisal),
            AcrCommonCommands.MitigationSpec("Trigger Reprisal raidwide mitigation.", BaseClassUi.CmdMitReprisal))
        .Command(BaseClassUi.CmdMitThrill, static (frame, _) =>
            BaseClassSupport.ExecuteSelfCommand(frame, JobId.Marauder, Thrill),
            AcrCommonCommands.MitigationSpec("Trigger Thrill of Battle self-mitigation.", BaseClassUi.CmdMitThrill))
        .Command(BaseClassUi.CmdUtilInterrupt, static (frame, _) =>
            AcrCommonCommands.ExecuteInterrupt(frame, Interject, MeleeRange, JobId.Marauder, minLevel: 1, maxLevel: 100),
            AcrCommonCommands.UtilitySpec("Interrupt an interruptible enemy cast with Interject.", BaseClassUi.CmdUtilInterrupt))
        .Resolver(ResolverLane.Pull, "mrd-pull", static (frame, context) =>
            TankDungeonEnmity.Pull(frame, context, in EnmitySpec))
        .Resolver(ResolverLane.Always, "mrd-idle-enmity-ogcd", static (frame, context) =>
            TankDungeonEnmity.IdleOgcd(frame, context, in EnmitySpec))
        .Resolver(ResolverLane.Gcd, "mrd-enmity-gcd", static (frame, context) =>
            TankDungeonEnmity.Gcd(frame, context, in EnmitySpec))
        .Resolver(ResolverLane.Gcd, "mrd-gcd", ResolveGcd)
        .Resolver(ResolverLane.Ogcd, "mrd-ogcd", ResolveOgcd);

    private static bool Accepts(ActionCatalogEntry entry, uint resolvedId) =>
        resolvedId == entry.CanonicalId;

    private static ResolverResult ResolveGcd(ICombatFrame frame, ICallbackContext context)
    {
        _ = context;
        if (!frame.ExecutionWindow.CanSubmitGcd
            || !BaseClassSupport.TryActiveLevel(frame, JobId.Marauder, out var level)
            || !BaseClassSupport.CanAttack(frame)
            || !TargetQuery.TryAttackTarget(frame, out var target, out var native))
        {
            return ResolverResult.NoDecision;
        }

        if (TargetQuery.CanReach(frame, HeavySwing.Key, target, MeleeRange))
        {
            if (!frame.AoeDisabled
                && level >= OverpowerLevel
                && TargetQuery.CountHostileInCircle(frame.Entities.Span, frame.Player.PositionYalms, CircleRadius) >= 2
                && BaseClassSupport.ReadySelf(frame, Overpower))
            {
                return IntentBuild.Gcd(Overpower.Key, ActionTarget.Self);
            }

            var comboActionId = BaseClassSupport.ActiveCombo(frame);
            if (comboActionId == Maim.CanonicalId
                && level >= StormsPathLevel
                && BaseClassSupport.ReadyHostile(frame, StormsPath, target, MeleeRange, native))
            {
                return IntentBuild.Gcd(StormsPath.Key);
            }

            if (comboActionId == HeavySwing.CanonicalId
                && level >= MaimLevel
                && BaseClassSupport.ReadyHostile(frame, Maim, target, MeleeRange, native))
            {
                return IntentBuild.Gcd(Maim.Key);
            }

            if (BaseClassSupport.ReadyHostile(frame, HeavySwing, target, MeleeRange, native))
                return IntentBuild.Gcd(HeavySwing.Key);
        }

        if (level >= TomahawkLevel && BaseClassSupport.ReadyHostile(frame, Tomahawk, target, RangedReach, native))
            return IntentBuild.Gcd(Tomahawk.Key);

        return ResolverResult.NoDecision;
    }

    private static ResolverResult ResolveOgcd(ICombatFrame frame, ICallbackContext context)
    {
        if (!frame.ExecutionWindow.CanSubmitOgcd
            || !BaseClassSupport.TryActiveLevel(frame, JobId.Marauder, out var level))
        {
            return ResolverResult.NoDecision;
        }

        if (TankDungeonEnmity.Ogcd(frame, context, in EnmitySpec) is { Outcome: ResolverOutcome.Execute } provoke)
            return provoke;

        if (!frame.BurstDisabled
            && frame.Encounter.InCombat == true
            && level >= BerserkLevel
            && TargetQuery.TryAttackTarget(frame, out var target, out _)
            && TargetQuery.CanReach(frame, HeavySwing.Key, target, MeleeRange)
            && BaseClassSupport.ReadySelf(frame, Burst))
        {
            return IntentBuild.Ogcd(Burst.Key, WeaveTiming.SecondHalf, ActionTarget.Self);
        }

        return ResolverResult.NoDecision;
    }
}
