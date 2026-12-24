using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Bard;
using static AEAssist4.CombatRoutine.Contracts.ActionTargetCompatibility;

namespace AEAssist.ACR.BaseClassAI;

/// <summary>弓箭手（1–30 级）独立循环。</summary>
internal static class ArcherRotation
{
    public const string RotationId = "ai.arc";
    private const float AttackRange = 25f;
    private const float QuickNockRange = 12f;
    private const long DotRefreshMs = 3_000;

    private static readonly ActionCatalogEntry HeavyShot = new(new("heavy-shot"), ActionKind.Gcd, BardActionIds.HeavyShot, Hostile, false);
    private static readonly ActionCatalogEntry StraightShot = new(new("straight-shot"), ActionKind.Gcd, BardActionIds.StraightShot, Hostile, false);
    private static readonly ActionCatalogEntry RagingStrikes = new ActionCatalogEntry(new("raging-strikes"), ActionKind.Ogcd, BardActionIds.RagingStrikes, Self, false) with { StartsBurst = true };
    private static readonly ActionCatalogEntry VenomousBite = new(new("venomous-bite"), ActionKind.Gcd, BardActionIds.VenomousBite, Hostile, false);
    private static readonly ActionCatalogEntry SecondWind = new(new("second-wind"), ActionKind.Ogcd, BardActionIds.SecondWind, Self, false);
    private static readonly ActionCatalogEntry Bloodletter = new(new("bloodletter"), ActionKind.Ogcd, BardActionIds.Bloodletter, Hostile, false);
    private static readonly ActionCatalogEntry RepellingShot = new(new("repelling-shot"), ActionKind.Ogcd, BardActionIds.RepellingShot, Hostile, false);
    private static readonly ActionCatalogEntry QuickNock = new ActionCatalogEntry(new("quick-nock"), ActionKind.Gcd, BardActionIds.QuickNock, Hostile, false) with { IsOffensiveAoe = true };
    private static readonly ActionCatalogEntry HeadGraze = new(new("head-graze"), ActionKind.Ogcd, BardActionIds.HeadGraze, Hostile, false);
    private static readonly ActionCatalogEntry Windbite = new(new("windbite"), ActionKind.Gcd, BardActionIds.Windbite, Hostile, false);
    private static readonly ActionCatalogEntry Potion = new(new("potion"), ActionKind.Potion, 0, Self, false);

    private static readonly ActionCatalog Catalog = new([
        HeavyShot, StraightShot, RagingStrikes, VenomousBite, SecondWind,
        Bloodletter, RepellingShot, QuickNock, HeadGraze, Windbite, Potion,
    ]);

    private static readonly RotationUi Ui = BaseClassUi.BuildArcher(
        RotationId,
        HeadGraze.CanonicalId,
        SecondWind.CanonicalId);

    public static Rotation Create() => Rotation.Create()
        .ActionCatalog(Catalog)
        .Ui(Ui)
        .AoeTargeting(BaseClassSupport.NoOpAoeTargeting)
        .Mitigation(BaseClassSupport.NoOpMitigation)
        .Command(BaseClassUi.CmdUtilInterrupt, static (frame, _) =>
            AcrCommonCommands.ExecuteInterrupt(frame, HeadGraze, AttackRange, JobId.Archer, minLevel: 1, maxLevel: 100),
            AcrCommonCommands.UtilitySpec("Interrupt an interruptible enemy cast with Head Graze.", BaseClassUi.CmdUtilInterrupt))
        .Command(BaseClassUi.CmdMitSecondWind, static (frame, _) =>
            BaseClassSupport.ExecuteSelfCommand(frame, JobId.Archer, SecondWind),
            AcrCommonCommands.MitigationSpec("Trigger Second Wind self-heal.", BaseClassUi.CmdMitSecondWind))
        .Resolver(ResolverLane.Gcd, "arc-gcd", ResolveGcd)
        .Resolver(ResolverLane.Ogcd, "arc-ogcd", ResolveOgcd);

    private static ResolverResult ResolveGcd(ICombatFrame frame, ICallbackContext context)
    {
        _ = context;
        if (!frame.ExecutionWindow.CanSubmitGcd
            || !BaseClassSupport.TryActiveLevel(frame, JobId.Archer, out var level)
            || !BaseClassSupport.CanAttack(frame)
            || !TargetQuery.TryAttackTarget(frame, out var target, out var native))
        {
            return ResolverResult.NoDecision;
        }

        if (!frame.AoeDisabled
            && level >= 18
            && TargetQuery.CountHostileInCircle(frame.Entities.Span, frame.Player.PositionYalms, QuickNockRange) >= 3
            && BaseClassSupport.ReadyHostile(frame, QuickNock, target, QuickNockRange, native))
        {
            return IntentBuild.Gcd(QuickNock.Key);
        }

        var playerId = frame.Player.ObjectId;
        if (level >= 2
            && (StatusQuery.HasActiveStatus(frame, playerId, BardJobStatusIds.HawksEye)
                || StatusQuery.HasActiveStatus(frame, playerId, BardJobStatusIds.Barrage))
            && BaseClassSupport.ReadyHostile(frame, StraightShot, target, AttackRange, native))
        {
            return IntentBuild.Gcd(StraightShot.Key);
        }

        if (level >= 30
            && BaseClassSupport.OwnStatusRemainingMs(frame, target.ObjectId, BardJobStatusIds.Windbite) <= DotRefreshMs
            && BaseClassSupport.ReadyHostile(frame, Windbite, target, AttackRange, native))
        {
            return IntentBuild.Gcd(Windbite.Key);
        }

        if (level >= 6
            && BaseClassSupport.OwnStatusRemainingMs(frame, target.ObjectId, BardJobStatusIds.VenomousBite) <= DotRefreshMs
            && BaseClassSupport.ReadyHostile(frame, VenomousBite, target, AttackRange, native))
        {
            return IntentBuild.Gcd(VenomousBite.Key);
        }

        return BaseClassSupport.ReadyHostile(frame, HeavyShot, target, AttackRange, native)
            ? IntentBuild.Gcd(HeavyShot.Key)
            : ResolverResult.NoDecision;
    }

    private static ResolverResult ResolveOgcd(ICombatFrame frame, ICallbackContext context)
    {
        _ = context;
        if (!frame.ExecutionWindow.CanSubmitOgcd
            || !BaseClassSupport.TryActiveLevel(frame, JobId.Archer, out var level)
            || frame.Encounter.InCombat != true)
        {
            return ResolverResult.NoDecision;
        }

        if (!frame.BurstDisabled && level >= 4 && BaseClassSupport.ReadySelf(frame, RagingStrikes))
            return IntentBuild.Ogcd(RagingStrikes.Key, WeaveTiming.SecondHalf, ActionTarget.Self);

        if (level >= 12
            && TargetQuery.TryAttackTarget(frame, out var target, out var native)
            && BaseClassSupport.ReadyHostile(frame, Bloodletter, target, AttackRange, native))
        {
            return IntentBuild.Ogcd(Bloodletter.Key);
        }

        return ResolverResult.NoDecision;
    }
}
