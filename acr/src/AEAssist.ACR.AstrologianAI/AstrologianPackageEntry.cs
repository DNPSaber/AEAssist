using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Astrologian;

[assembly: CombatRoutinePackage("AEAssist.ACR.AstrologianAI", ContractVersion = CombatRoutineContractVersion.Current)]

namespace AEAssist.ACR.AstrologianAI;

/// <summary>注册 1–100 级等级同步占星术士 PvE 循环包。</summary>
public sealed class AstrologianPackageEntry : IRoutinePackage, ICombatRoutinePackageHost
{
    private static readonly RotationId RotationId = new("ai.ast");
    private static readonly Func<ICombatFrame, AstrologianDebugMetrics> SampleMetrics = AstrologianDebugPanel.Sample;
    private ICombatRoutineHostAbilities? _host;

    public PackageId PackageId => new("AEAssist.ACR.AstrologianAI");

    public IReadOnlyList<RotationInfo> GetRotations() =>
        [new(RotationId, "Astrologian", "AEAssist4", [JobId.Astrologian], MinLevel: 1, MaxLevel: 100)];

    public Rotation CreateRotation(RotationId rotationId)
    {
        if (rotationId != RotationId)
            throw new ArgumentOutOfRangeException(nameof(rotationId));

        var policy = new AstrologianPolicy(_host?.Services.Get<ICombatTimeline>());
        var monitor = new AcrDebugMonitor<AstrologianDebugMetrics>(traceCapacity: 24);
        var debugPanel = new AstrologianDebugPanel(monitor);
        var motion = new MotionStateTracker();
        var motionObserved = false;
        var targeting = new AstrologianTargeting(policy, () => motionObserved ? motion : null);
        const string windowKey = "astrologian-gcd-window";
        var window = new CasterWindow((ICombatFrame frame, ICallbackContext context, out string? ruleId) =>
            policy.ProbeGcd(frame, context, motionObserved ? motion : null, out ruleId), monitor.Record,
            AstrologianGcdRules.IsSupportRule);
        return Rotation.Create()
            .ActionCatalog(AstrologianActions.Catalog)
            .Ui(AstrologianSettings.Ui)
            .StandalonePanels(debugPanel)
            .AoeTargeting(targeting.Select)
            .Command("mit.party.collective_unconscious", AstrologianCommands.MitPartyCollectiveUnconscious, AstrologianCommands.SpecCollectiveUnconscious)
            .Command("mit.party.neutral_sect", AstrologianCommands.MitPartyNeutralSect, AstrologianCommands.SpecNeutralSect)
            .Command("mit.party.macrocosmos", AstrologianCommands.MitPartyMacrocosmos, AstrologianCommands.SpecMacrocosmos)
            .Command("mit.party.earthly_star", policy.PlaceOrDetonateStar, AstrologianCommands.SpecEarthlyStar)
            .Command(AstrologianSettings.HotkeyDetonateStar, AstrologianCommands.DetonateStar, AstrologianCommands.SpecDetonateStar)
            .Command("mit.ally.exaltation", AstrologianCommands.MitAllyExaltation, AstrologianCommands.SpecExaltation)
            .Command("mit.ally.celestial_intersection", AstrologianCommands.MitAllyCelestialIntersection, AstrologianCommands.SpecCelestialIntersection)
            .Command("util.anti_kb", AstrologianCommands.UtilAntiKb, AstrologianCommands.SpecSurecast)
            .Mitigation(AstrologianHealing.Mitigation)
            .OnEnter(_ =>
            {
                policy.Reset();
                monitor.Reset();
                motion.Reset();
                motionObserved = false;
            })
            .OnUpdate((frame, lifecycle) =>
            {
                _ = lifecycle;
                policy.ObserveFrame(frame);
                monitor.Observe(frame, SampleMetrics);
                motion.Observe(frame, TargetQuery.TryAttackTarget(frame, out _, out _));
                motionObserved = true;
            })
            .Resolver(ResolverLane.Pull, "astrologian-pull", (frame, context) =>
            {
                var result = policy.Pull(frame, context, out var ruleId);
                monitor.Record(frame.Header.SampledAtMs, ResolverLane.Pull, ruleId ?? "ast-pull", in result);
                return result;
            })
            .Resolver(ResolverLane.Always, "astrologian-countdown", policy.Countdown)
            .Resolver(ResolverLane.Gcd, windowKey, static (_, _) => ResolverResult.NoDecision)
            .WithCandidates(ResolverLane.Gcd, windowKey, window.BuildCandidates, window.OnAccepted)
            .WithOutlook(window.BuildOutlook)
            .Resolver(ResolverLane.Gcd, "astrologian-gcd", (frame, context) =>
            {
                var result = policy.Gcd(frame, context, motionObserved ? motion : null, out var ruleId);
                monitor.Record(frame.Header.SampledAtMs, ResolverLane.Gcd, ruleId ?? "ast-gcd", in result);
                return result;
            })
            .Resolver(ResolverLane.Ogcd, "astrologian-ogcd", (frame, context) =>
            {
                var result = policy.Ogcd(frame, context, motionObserved ? motion : null, out var ruleId);
                monitor.Record(frame.Header.SampledAtMs, ResolverLane.Ogcd, ruleId ?? "ast-ogcd", in result);
                return result;
            });
    }

    public void Start(ICombatRoutineHostAbilities host) => _host = host;

    public void Stop() => _host = null;
}
