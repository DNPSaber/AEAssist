using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.WhiteMage;
using static AEAssist4.CombatRoutine.Contracts.ActionTargetCompatibility;
using static AEAssist4.Jobs.WhiteMage.WhiteMageActions;
using static AEAssist4.Jobs.WhiteMage.WhiteMageJobFacts;

namespace AEAssist.ACR.BaseClassAI;

/// <summary>幻术师（1–30 级）独立循环。</summary>
internal static class ConjurerRotation
{
    public const string RotationId = "ai.cnj";
    private const string AutoHealKey = "cnj.auto-heal";
    private const float MedicaRadius = 15f;
    private const long DotRefreshMs = 3_000;
    private const uint LucidMpThreshold = 7_500;

    private static readonly ActionCatalogEntry Swiftcast = new(new("swiftcast"), ActionKind.Ogcd, 7561, Self, false);
    private static readonly ActionCatalogEntry LucidDreaming = new(new("lucid-dreaming"), ActionKind.Ogcd, 7562, Self, false);

    private static readonly ActionCatalog Catalog = new([
        Filler, Cure, Dot, Medica, Esuna, LucidDreaming, Swiftcast, CureII, Potion,
    ]);

    private static readonly RotationUi Ui = BaseClassUi.BuildConjurer(
        RotationId,
        AutoHealKey,
        Swiftcast.CanonicalId,
        LucidDreaming.CanonicalId);

    public static Rotation Create()
    {
        var party = new HealerPartySnapshot(HealRange);
        return Rotation.Create()
            .ActionCatalog(Catalog)
            .Ui(Ui)
            .AoeTargeting(BaseClassSupport.NoOpAoeTargeting)
            .Mitigation(BaseClassSupport.NoOpMitigation)
            .OnEnter(_ => party.Invalidate())
            .Command(BaseClassUi.CmdUtilSwiftcast, static (frame, _) =>
                BaseClassSupport.ExecuteSelfCommand(frame, JobId.Conjurer, Swiftcast),
                AcrCommonCommands.UtilitySpec("Trigger Swiftcast.", BaseClassUi.CmdUtilSwiftcast))
            .Command(BaseClassUi.CmdUtilLucid, static (frame, _) =>
                BaseClassSupport.ExecuteSelfCommand(frame, JobId.Conjurer, LucidDreaming),
                AcrCommonCommands.UtilitySpec("Trigger Lucid Dreaming.", BaseClassUi.CmdUtilLucid))
            .Resolver(ResolverLane.Gcd, "cnj-gcd", (frame, context) => ResolveGcd(frame, context, party))
            .Resolver(ResolverLane.Ogcd, "cnj-ogcd", ResolveOgcd);
    }

    private static ResolverResult ResolveGcd(ICombatFrame frame, ICallbackContext context, HealerPartySnapshot party)
    {
        if (!frame.ExecutionWindow.CanSubmitGcd
            || !BaseClassSupport.TryActiveLevel(frame, JobId.Conjurer, out var level))
        {
            return ResolverResult.NoDecision;
        }

        if (SettingQuery.ReadBoolOrDefault(context, AutoHealKey, true) && BaseClassSupport.CanCast(frame))
        {
            party.Refresh(frame);
            if (level >= 10
                && party.HurtAround(frame.Player.PositionYalms, MedicaRadius, 70, frame.Player.ObjectId) >= 2
                && BaseClassSupport.ReadySelf(frame, Medica))
            {
                return IntentBuild.Gcd(Medica.Key, ActionTarget.Self);
            }

            if (party.LowestExcludingOnlyLivingDead is { } ally)
            {
                var threshold = ally.Role == JobRole.Tank ? 75 : 65;
                if (ally.Hp <= threshold)
                {
                    if (level >= 30 && ally.Hp <= 60 && BaseClassSupport.Ready(frame, CureII))
                        return IntentBuild.Gcd(CureII.Key, ally.Target(frame));
                    if (level >= 2 && BaseClassSupport.Ready(frame, Cure))
                        return IntentBuild.Gcd(Cure.Key, ally.Target(frame));
                }
            }
        }

        if (!BaseClassSupport.CanAttack(frame)
            || !TargetQuery.TryAttackTarget(frame, out var target, out var native))
        {
            return ResolverResult.NoDecision;
        }

        if (level >= 4
            && BaseClassSupport.OwnStatusRemainingMs(frame, target.ObjectId, AeroStatus) <= DotRefreshMs
            && BaseClassSupport.ReadyHostile(frame, Dot, target, AttackRange, native))
        {
            return IntentBuild.Gcd(Dot.Key);
        }

        if (BaseClassSupport.CanCast(frame)
            && BaseClassSupport.ReadyHostile(frame, Filler, target, AttackRange, native))
        {
            return IntentBuild.Gcd(Filler.Key);
        }

        return ResolverResult.NoDecision;
    }

    private static ResolverResult ResolveOgcd(ICombatFrame frame, ICallbackContext context)
    {
        _ = context;
        if (!frame.ExecutionWindow.CanSubmitOgcd
            || !BaseClassSupport.TryActiveLevel(frame, JobId.Conjurer, out var level)
            || frame.Encounter.InCombat != true
            || level < 14
            || frame.Player.CurrentMp is not { } mp
            || mp > LucidMpThreshold
            || !BaseClassSupport.ReadySelf(frame, LucidDreaming))
        {
            return ResolverResult.NoDecision;
        }

        return IntentBuild.Ogcd(LucidDreaming.Key, WeaveTiming.Asap, ActionTarget.Self);
    }
}
