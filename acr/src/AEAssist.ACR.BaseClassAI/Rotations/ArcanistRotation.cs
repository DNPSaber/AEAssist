using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Summoner;
using static AEAssist4.Jobs.Summoner.SummonerActions;
using static AEAssist4.Jobs.Summoner.SummonerJobFacts;

namespace AEAssist.ACR.BaseClassAI;

/// <summary>秘术师（1–30 级）独立循环。</summary>
internal static class ArcanistRotation
{
    public const string RotationId = "ai.acn";
    private const uint LucidMpThreshold = 7_500;
    private const double AoePotencyEstimate = 100.0;

    private static readonly ActionCatalog Catalog = new([
        Ruin, SummonCarbuncle, RadiantAegis, Physick, Aethercharge, SummonRuby, RubyRuin,
        Addle, EnergyDrain, Fester, Resurrection, LucidDreaming, SummonTopaz, TopazRuin,
        Swiftcast, SummonEmerald, EmeraldRuin, Outburst, RubyOutburst, TopazOutburst,
        EmeraldOutburst, Potion,
    ]);

    private static readonly RotationUi Ui = BaseClassUi.BuildCaster(
        RotationId,
        Addle.CanonicalId,
        Swiftcast.CanonicalId,
        BaseClassUi.CmdMitRadiantAegis,
        "ai.bc.hk.radiant_aegis",
        RadiantAegis.CanonicalId);

    public static Rotation Create() => Rotation.Create()
        .ActionCatalog(Catalog)
        .Ui(Ui)
        .AoeTargeting(static (frame, _, targets) =>
            BaseClassSupport.SelectTargetCircleAoe(frame, targets, Outburst.Key, AttackRange, SplashRadius, AoePotencyEstimate))
        .Mitigation(static (frame, _, request) =>
            CasterMitigationQuery.TrySelectAddle(frame, in request, in Addle, AddleStatus, AttackRange, out var action)
                ? action
                : BaseClassSupport.SelectSelfDefenseMitigation(frame, in request, in RadiantAegis, RadiantAegisStatus))
        .Command(BaseClassUi.CmdMitAddle, static (frame, _) =>
            BaseClassSupport.ExecuteHostileCommand(frame, JobId.Arcanist, Addle, AttackRange),
            AcrCommonCommands.MitigationSpec("Apply Addle to the current target.", BaseClassUi.CmdMitAddle))
        .Command(BaseClassUi.CmdMitRadiantAegis, static (frame, _) =>
            BaseClassSupport.ExecuteSelfCommand(frame, JobId.Arcanist, RadiantAegis),
            AcrCommonCommands.MitigationSpec("Trigger Radiant Aegis self-shield.", BaseClassUi.CmdMitRadiantAegis))
        .Command(BaseClassUi.CmdUtilSwiftcast, static (frame, _) =>
            BaseClassSupport.ExecuteSelfCommand(frame, JobId.Arcanist, Swiftcast),
            AcrCommonCommands.UtilitySpec("Trigger Swiftcast.", BaseClassUi.CmdUtilSwiftcast))
        .Resolver(ResolverLane.Gcd, "acn-gcd", ResolveGcd)
        .Resolver(ResolverLane.Ogcd, "acn-ogcd", ResolveOgcd);

    private static ResolverResult ResolveGcd(ICombatFrame frame, ICallbackContext context)
    {
        _ = context;
        if (!frame.ExecutionWindow.CanSubmitGcd
            || !BaseClassSupport.TryActiveLevel(frame, JobId.Arcanist, out var level))
        {
            return ResolverResult.NoDecision;
        }

        var hasLiveGauge = frame.JobGauge?.Summoner is not null;
        var gauge = frame.JobGauge?.Summoner ?? default;

        // 仅在拥有真实召唤量谱且明确缺失宝石兽时补召，无量谱兜底环境绝不重复召唤。
        if (hasLiveGauge
            && !gauge.HasCarbuncle
            && gauge.SummonRemainingMs <= 0
            && gauge.Attunement == 0
            && level >= SummonCarbuncleLevel
            && BaseClassSupport.CanCast(frame)
            && BaseClassSupport.ReadySelf(frame, SummonCarbuncle))
        {
            return IntentBuild.Gcd(SummonCarbuncle.Key, ActionTarget.Self);
        }

        if (!BaseClassSupport.CanAttack(frame)
            || !TargetQuery.TryAttackTarget(frame, out var target, out var native)
            || !TargetQuery.CanReach(frame, Ruin.Key, target, AttackRange))
        {
            return ResolverResult.NoDecision;
        }

        var aoe = !frame.AoeDisabled
            && level >= OutburstLevel
            && TargetQuery.CountHostileInCircle(frame.Entities.Span, target.PositionYalms, SplashRadius) >= 3;

        if (level >= AetherchargeLevel
            && !frame.BurstDisabled
            && gauge.SummonRemainingMs <= 0
            && gauge.Attunement == 0
            && BaseClassSupport.ReadySelf(frame, Aethercharge))
        {
            return IntentBuild.Gcd(Aethercharge.Key, ActionTarget.Self);
        }

        if (gauge.Attunement > 0)
        {
            if (gauge.AttunementType == SummonerAttunement.Ifrit && BaseClassSupport.CanCast(frame))
            {
                var action = aoe ? RubyOutburst : RubyRuin;
                if (BaseClassSupport.ReadyHostile(frame, action, target, AttackRange, native))
                    return IntentBuild.Gcd(action.Key);
            }
            else if (gauge.AttunementType == SummonerAttunement.Titan)
            {
                var action = aoe ? TopazOutburst : TopazRuin;
                if (BaseClassSupport.ReadyHostile(frame, action, target, AttackRange, native))
                    return IntentBuild.Gcd(action.Key);
            }
            else if (gauge.AttunementType == SummonerAttunement.Garuda)
            {
                var action = aoe ? EmeraldOutburst : EmeraldRuin;
                if (BaseClassSupport.ReadyHostile(frame, action, target, AttackRange, native))
                    return IntentBuild.Gcd(action.Key);
            }
        }

        if (gauge.SummonRemainingMs <= 0 && gauge.Attunement == 0)
        {
            if (gauge.IsTitanReady
                && level >= SummonTopazLevel
                && BaseClassSupport.ReadyHostile(frame, SummonTopaz, target, AttackRange, native))
            {
                return IntentBuild.Gcd(SummonTopaz.Key);
            }

            if (gauge.IsGarudaReady
                && level >= SummonEmeraldLevel
                && BaseClassSupport.ReadyHostile(frame, SummonEmerald, target, AttackRange, native))
            {
                return IntentBuild.Gcd(SummonEmerald.Key);
            }

            if (gauge.IsIfritReady
                && level >= SummonRubyLevel
                && BaseClassSupport.ReadyHostile(frame, SummonRuby, target, AttackRange, native))
            {
                return IntentBuild.Gcd(SummonRuby.Key);
            }
        }

        if (BaseClassSupport.CanCast(frame))
        {
            if (aoe && BaseClassSupport.ReadyHostile(frame, Outburst, target, AttackRange, native))
                return IntentBuild.Gcd(Outburst.Key);
            if (BaseClassSupport.ReadyHostile(frame, Ruin, target, AttackRange, native))
                return IntentBuild.Gcd(Ruin.Key);
        }

        return ResolverResult.NoDecision;
    }

    private static ResolverResult ResolveOgcd(ICombatFrame frame, ICallbackContext context)
    {
        _ = context;
        if (!frame.ExecutionWindow.CanSubmitOgcd
            || !BaseClassSupport.TryActiveLevel(frame, JobId.Arcanist, out var level)
            || frame.Encounter.InCombat != true)
        {
            return ResolverResult.NoDecision;
        }

        var hasLiveGauge = frame.JobGauge?.Summoner is not null;
        var gauge = frame.JobGauge?.Summoner ?? default;

        if (level >= EnergyDrainLevel
            && TargetQuery.TryAttackTarget(frame, out var target, out var native))
        {
            if ((!hasLiveGauge || gauge.AetherflowStacks == 0)
                && BaseClassSupport.ReadyHostile(frame, EnergyDrain, target, AttackRange, native))
            {
                return IntentBuild.Ogcd(EnergyDrain.Key);
            }

            if ((!hasLiveGauge || gauge.AetherflowStacks > 0)
                && BaseClassSupport.ReadyHostile(frame, Fester, target, AttackRange, native))
            {
                return IntentBuild.Ogcd(Fester.Key);
            }
        }

        if (level >= LucidLevel
            && frame.Player.CurrentMp is { } mp
            && mp <= LucidMpThreshold
            && BaseClassSupport.ReadySelf(frame, LucidDreaming))
        {
            return IntentBuild.Ogcd(LucidDreaming.Key, WeaveTiming.Asap, ActionTarget.Self);
        }

        return ResolverResult.NoDecision;
    }
}
