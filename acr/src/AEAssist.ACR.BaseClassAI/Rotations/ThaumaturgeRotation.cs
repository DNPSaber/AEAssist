using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.BlackMage;
using static AEAssist4.Jobs.BlackMage.BlackMageActions;
using static AEAssist4.Jobs.BlackMage.BlackMageJobFacts;

namespace AEAssist.ACR.BaseClassAI;

/// <summary>咒术师（1–30 级）独立循环。</summary>
internal static class ThaumaturgeRotation
{
    public const string RotationId = "ai.thm";
    private const long DotRefreshMs = 3_000;
    private const long TransposeDebounceMs = 650;
    private const uint IceExitMp = 9_000;
    private const uint LucidMpThreshold = 7_500;
    private const double AoePotencyEstimate = 80.0;

    private static readonly ActionCatalog Catalog = new([
        Blizzard, Fire, Transpose, Thunder, Addle, BlizzardII, LucidDreaming,
        Scathe, FireII, Swiftcast, ThunderII, Manaward, Potion,
    ]);

    private static readonly RotationUi Ui = BaseClassUi.BuildCaster(
        RotationId,
        Addle.CanonicalId,
        Swiftcast.CanonicalId,
        BaseClassUi.CmdMitManaward,
        "ai.bc.hk.manaward",
        Manaward.CanonicalId);

    public static Rotation Create() => Rotation.Create()
        .ActionCatalog(Catalog)
        .Ui(Ui)
        .AoeTargeting(static (frame, _, targets) =>
            BaseClassSupport.SelectTargetCircleAoe(frame, targets, BlizzardII.Key, AttackRange, SplashRadius, AoePotencyEstimate))
        .Mitigation(static (frame, _, request) =>
            CasterMitigationQuery.TrySelectAddle(frame, in request, in Addle, AddleStatus, AttackRange, out var action)
                ? action
                : BaseClassSupport.SelectSelfDefenseMitigation(frame, in request, in Manaward, ManawardStatus))
        .Command(BaseClassUi.CmdMitAddle, static (frame, _) =>
            BaseClassSupport.ExecuteHostileCommand(frame, JobId.Thaumaturge, Addle, AttackRange),
            AcrCommonCommands.MitigationSpec("Apply Addle to the current target.", BaseClassUi.CmdMitAddle))
        .Command(BaseClassUi.CmdMitManaward, static (frame, _) =>
            BaseClassSupport.ExecuteSelfCommand(frame, JobId.Thaumaturge, Manaward),
            AcrCommonCommands.MitigationSpec("Trigger Manaward self-shield.", BaseClassUi.CmdMitManaward))
        .Command(BaseClassUi.CmdUtilSwiftcast, static (frame, _) =>
            BaseClassSupport.ExecuteSelfCommand(frame, JobId.Thaumaturge, Swiftcast),
            AcrCommonCommands.UtilitySpec("Trigger Swiftcast.", BaseClassUi.CmdUtilSwiftcast))
        .Resolver(ResolverLane.Always, "thm-idle-transpose", ResolveIdleTranspose)
        .Resolver(ResolverLane.Gcd, "thm-gcd", ResolveGcd)
        .Resolver(ResolverLane.Ogcd, "thm-ogcd", ResolveOgcd);

    private static ResolverResult ResolveIdleTranspose(ICombatFrame frame, ICallbackContext context)
    {
        _ = context;
        if (!frame.ExecutionWindow.CanSubmitIdleOgcd
            || frame.ExecutionWindow.CanSubmitOgcd
            || !ShouldTranspose(frame))
        {
            return ResolverResult.NoDecision;
        }

        return ResolverResult.Execute(
            IntentBuild.Ogcd(Transpose.Key, target: ActionTarget.Self).Intent with { AllowIdleOgcd = true });
    }

    private static ResolverResult ResolveGcd(ICombatFrame frame, ICallbackContext context)
    {
        _ = context;
        if (!frame.ExecutionWindow.CanSubmitGcd
            || !BaseClassSupport.TryActiveLevel(frame, JobId.Thaumaturge, out var level)
            || !BaseClassSupport.CanAttack(frame)
            || !TargetQuery.TryAttackTarget(frame, out var target, out var native)
            || !TargetQuery.CanReach(frame, Blizzard.Key, target, AttackRange))
        {
            return ResolverResult.NoDecision;
        }

        var playerId = frame.Player.ObjectId;
        var mp = frame.Player.CurrentMp ?? MaxMp;
        var gauge = frame.JobGauge?.BlackMage ?? default;
        var aoe = !frame.AoeDisabled
            && level >= BlizzardIILevel
            && TargetQuery.CountHostileInCircle(frame.Entities.Span, target.PositionYalms, SplashRadius) >= 3;

        if (StatusQuery.HasActiveStatus(frame, playerId, ThunderheadStatus))
        {
            if (aoe
                && level >= ThunderIILevel
                && BaseClassSupport.OwnStatusRemainingMs(frame, target.ObjectId, ThunderIIStatus) <= DotRefreshMs
                && BaseClassSupport.ReadyHostile(frame, ThunderII, target, AttackRange, native))
            {
                return IntentBuild.Gcd(ThunderII.Key);
            }

            if (level >= ThunderLevel
                && BaseClassSupport.OwnStatusRemainingMs(frame, target.ObjectId, ThunderStatus) <= DotRefreshMs
                && BaseClassSupport.ReadyHostile(frame, Thunder, target, AttackRange, native))
            {
                return IntentBuild.Gcd(Thunder.Key);
            }
        }

        if (!BaseClassSupport.CanCast(frame))
        {
            return level >= ScatheLevel && mp >= ScatheMpCost && BaseClassSupport.ReadyHostile(frame, Scathe, target, AttackRange, native)
                ? IntentBuild.Gcd(Scathe.Key)
                : ResolverResult.NoDecision;
        }

        var canTranspose = level >= TransposeLevel && BaseClassSupport.ReadySelf(frame, Transpose);
        if (gauge.InAstralFire)
        {
            if (aoe && level >= FireIILevel)
            {
                if (mp >= FireIIMpCost * 2 && BaseClassSupport.ReadyHostile(frame, FireII, target, AttackRange, native))
                    return IntentBuild.Gcd(FireII.Key);
                if (canTranspose)
                    return ResolverResult.NoDecision;
                return BaseClassSupport.ReadyHostile(frame, BlizzardII, target, AttackRange, native)
                    ? IntentBuild.Gcd(BlizzardII.Key)
                    : ResolverResult.NoDecision;
            }

            if (mp >= FireMpCost * 2 && BaseClassSupport.ReadyHostile(frame, Fire, target, AttackRange, native))
                return IntentBuild.Gcd(Fire.Key);
            if (canTranspose)
                return ResolverResult.NoDecision;
            return BaseClassSupport.ReadyHostile(frame, Blizzard, target, AttackRange, native)
                ? IntentBuild.Gcd(Blizzard.Key)
                : ResolverResult.NoDecision;
        }

        if (gauge.InUmbralIce)
        {
            if (mp >= IceExitMp)
            {
                if (level >= FireLevel && canTranspose)
                    return ResolverResult.NoDecision;
                if (aoe && level >= FireIILevel && BaseClassSupport.ReadyHostile(frame, FireII, target, AttackRange, native))
                    return IntentBuild.Gcd(FireII.Key);
                if (level >= FireLevel && BaseClassSupport.ReadyHostile(frame, Fire, target, AttackRange, native))
                    return IntentBuild.Gcd(Fire.Key);
            }

            if (aoe && level >= BlizzardIILevel && BaseClassSupport.ReadyHostile(frame, BlizzardII, target, AttackRange, native))
                return IntentBuild.Gcd(BlizzardII.Key);
            return BaseClassSupport.ReadyHostile(frame, Blizzard, target, AttackRange, native)
                ? IntentBuild.Gcd(Blizzard.Key)
                : ResolverResult.NoDecision;
        }

        if (aoe)
        {
            if (level >= FireIILevel && mp >= FireIIMpCost * 2 && BaseClassSupport.ReadyHostile(frame, FireII, target, AttackRange, native))
                return IntentBuild.Gcd(FireII.Key);
            if (level >= BlizzardIILevel && BaseClassSupport.ReadyHostile(frame, BlizzardII, target, AttackRange, native))
                return IntentBuild.Gcd(BlizzardII.Key);
        }

        if (level >= FireLevel && mp >= FireMpCost * 2 && BaseClassSupport.ReadyHostile(frame, Fire, target, AttackRange, native))
            return IntentBuild.Gcd(Fire.Key);

        return BaseClassSupport.ReadyHostile(frame, Blizzard, target, AttackRange, native)
            ? IntentBuild.Gcd(Blizzard.Key)
            : ResolverResult.NoDecision;
    }

    private static ResolverResult ResolveOgcd(ICombatFrame frame, ICallbackContext context)
    {
        _ = context;
        if (!frame.ExecutionWindow.CanSubmitOgcd
            || !BaseClassSupport.TryActiveLevel(frame, JobId.Thaumaturge, out var level)
            || frame.Encounter.InCombat != true)
        {
            return ResolverResult.NoDecision;
        }

        if (ShouldTranspose(frame))
            return IntentBuild.Ogcd(Transpose.Key, WeaveTiming.Asap, ActionTarget.Self);

        var gauge = frame.JobGauge?.BlackMage ?? default;
        if (level >= LucidDreamingLevel
            && !gauge.InAstralFire
            && frame.Player.CurrentMp is { } mp
            && mp <= LucidMpThreshold
            && BaseClassSupport.ReadySelf(frame, LucidDreaming))
        {
            return IntentBuild.Ogcd(LucidDreaming.Key, WeaveTiming.Asap, ActionTarget.Self);
        }

        return ResolverResult.NoDecision;
    }

    private static bool ShouldTranspose(ICombatFrame frame)
    {
        if (!BaseClassSupport.TryActiveLevel(frame, JobId.Thaumaturge, out var level)
            || level < TransposeLevel
            || !BaseClassSupport.CanAttack(frame)
            || PendingEffectQuery.IsActionOnDebounce(frame, Transpose.Key, TransposeDebounceMs)
            || !BaseClassSupport.ReadySelf(frame, Transpose)
            || !TargetQuery.TryAttackTarget(frame, out var target, out _))
        {
            return false;
        }

        var mp = frame.Player.CurrentMp ?? MaxMp;
        var gauge = frame.JobGauge?.BlackMage ?? default;
        var aoe = !frame.AoeDisabled
            && level >= BlizzardIILevel
            && TargetQuery.CountHostileInCircle(frame.Entities.Span, target.PositionYalms, SplashRadius) >= 3;

        if (gauge.InAstralFire)
        {
            var fireMinMp = aoe && level >= FireIILevel ? FireIIMpCost * 2 : FireMpCost * 2;
            return mp < fireMinMp;
        }

        return gauge.InUmbralIce && level >= FireLevel && mp >= IceExitMp;
    }
}
