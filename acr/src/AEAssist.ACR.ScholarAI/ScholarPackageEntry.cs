using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Scholar;

[assembly: CombatRoutinePackage("AEAssist.ACR.ScholarAI", ContractVersion = CombatRoutineContractVersion.Current)]

namespace AEAssist.ACR.ScholarAI;

/// <summary>注册适用于 1–100 级等级同步的学者 PvE 循环。</summary>
public sealed class ScholarPackageEntry : IRoutinePackage, ICombatRoutinePackageHost
{
    private static readonly RotationId RotationId = new("ai.sch");
    private ICombatRoutineHostAbilities? _host;

    public PackageId PackageId => new("AEAssist.ACR.ScholarAI");

    public IReadOnlyList<RotationInfo> GetRotations() =>
        [new(RotationId, "Scholar", "AEAssist4", [JobId.Scholar], MinLevel: 1, MaxLevel: 100)];

    public Rotation CreateRotation(RotationId rotationId)
    {
        if (rotationId != RotationId)
            throw new ArgumentOutOfRangeException(nameof(rotationId));

        var policy = new ScholarPolicy(_host?.Services.Get<ICombatTimeline>());
        var targeting = new ScholarTargeting(policy);
        var monitor = new AcrDebugMonitor<ScholarDebugMetrics>(traceCapacity: 24);
        var debugPanel = new ScholarDebugPanel(monitor);
        var sampleMetrics = new Func<ICombatFrame, ScholarDebugMetrics>(policy.SampleDebugMetrics);
        const string windowKey = "scholar-gcd-window";
        var window = new CasterWindow(policy.ProbeGcd, monitor.Record,
            ScholarGcdRules.IsSupportRule);
        return Rotation.Create()
            .ActionCatalog(ScholarActions.Catalog)
            .Ui(ScholarSettings.Ui)
            .StandalonePanels(debugPanel)
            .AoeTargeting(targeting.Select)
            .Command("mit.party.sacred_soil", ScholarCommands.MitPartySacredSoil, ScholarCommands.SpecSacredSoil)
            .Command("mit.party.expedient", ScholarCommands.MitPartyExpedient, ScholarCommands.SpecExpedient)
            .Command("mit.party.fey_illumination", ScholarCommands.MitPartyFeyIllumination, ScholarCommands.SpecFeyIllumination)
            .Command("mit.party.seraph", ScholarCommands.MitPartySeraph, ScholarCommands.SpecSeraph)
            .Command("mit.party.seraphism", ScholarCommands.MitPartySeraphism, ScholarCommands.SpecSeraphism)
            .Command("mit.ally.excogitation", ScholarCommands.MitAllyExcogitation, ScholarCommands.SpecExcogitation)
            .Command("mit.ally.protraction", ScholarCommands.MitAllyProtraction, ScholarCommands.SpecProtraction)
            .Command("util.anti_kb", ScholarCommands.UtilAntiKb, ScholarCommands.SpecSurecast)
            .Mitigation(ScholarHealing.Mitigation)
            .OnEnter(_ =>
            {
                policy.Reset();
                monitor.Reset();
            })
            .OnUpdate((frame, lifecycle) =>
            {
                policy.ObserveUpdate(frame, lifecycle);
                monitor.Observe(frame, sampleMetrics);
            })
            .Resolver(ResolverLane.Pull, "scholar-pull", (frame, context) =>
            {
                var result = policy.Pull(frame, context, out var ruleId);
                monitor.Record(frame.Header.SampledAtMs, ResolverLane.Pull, ruleId ?? "sch-pull", in result);
                return result;
            })
            .Resolver(ResolverLane.Gcd, windowKey, static (_, _) => ResolverResult.NoDecision)
            .WithCandidates(ResolverLane.Gcd, windowKey, window.BuildCandidates, window.OnAccepted)
            .WithOutlook(window.BuildOutlook)
            .Resolver(ResolverLane.Gcd, "scholar-gcd", (frame, context) =>
            {
                var result = policy.Gcd(frame, context, out var ruleId);
                monitor.Record(frame.Header.SampledAtMs, ResolverLane.Gcd, ruleId ?? "sch-gcd", in result);
                return result;
            })
            .Resolver(ResolverLane.Ogcd, "scholar-ogcd", (frame, context) =>
            {
                var result = policy.Ogcd(frame, context, out var ruleId);
                monitor.Record(frame.Header.SampledAtMs, ResolverLane.Ogcd, ruleId ?? "sch-ogcd", in result);
                return result;
            });
    }

    public void Start(ICombatRoutineHostAbilities host) => _host = host;

    public void Stop() => _host = null;
}
