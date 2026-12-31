using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Sage;

[assembly: CombatRoutinePackage("AEAssist.ACR.SageAI", ContractVersion = CombatRoutineContractVersion.Current)]

namespace AEAssist.ACR.SageAI;

/// <summary>注册适用于 1–100 级 PvE 等级同步的贤者战斗循环。</summary>
public sealed class SagePackageEntry : IRoutinePackage, ICombatRoutinePackageHost
{
    private static readonly RotationId RotationId = new("ai.sge");
    private static readonly Func<ICombatFrame, SageDebugMetrics> SampleMetrics = SageDebugPanel.Sample;
    private ICombatRoutineHostAbilities? _host;

    public PackageId PackageId => new("AEAssist.ACR.SageAI");

    public IReadOnlyList<RotationInfo> GetRotations() =>
        [new(RotationId, "Sage", "AEAssist4", [JobId.Sage], MinLevel: 1, MaxLevel: 100)];

    public Rotation CreateRotation(RotationId rotationId)
    {
        if (rotationId != RotationId)
            throw new ArgumentOutOfRangeException(nameof(rotationId));

        var policy = new SagePolicy(_host?.Services.Get<ICombatTimeline>());
        var targeting = new SageTargeting(policy);
        var monitor = new AcrDebugMonitor<SageDebugMetrics>(traceCapacity: 24);
        var debugPanel = new SageDebugPanel(monitor);
        const string windowKey = "sage-gcd-window";
        var window = new CasterWindow(policy.ProbeGcd, monitor.Record,
            SageGcdRules.IsSupportRule);
        return Rotation.Create()
            .ActionCatalog(SageActions.Catalog)
            .Ui(SageSettings.Ui)
            .StandalonePanels(debugPanel)
            .AoeTargeting(targeting.Select)
            .Command("mit.party.kerachole", SageCommands.MitPartyKerachole, SageCommands.SpecKerachole)
            .Command("mit.party.holos", SageCommands.MitPartyHolos, SageCommands.SpecHolos)
            .Command("mit.party.panhaima", SageCommands.MitPartyPanhaima, SageCommands.SpecPanhaima)
            .Command("mit.party.philosophia", SageCommands.MitPartyPhilosophia, SageCommands.SpecPhilosophia)
            .Command("mit.ally.taurochole", SageCommands.MitAllyTaurochole, SageCommands.SpecTaurochole)
            .Command("mit.ally.haima", SageCommands.MitAllyHaima, SageCommands.SpecHaima)
            .Command("mit.ally.krasis", SageCommands.MitAllyKrasis, SageCommands.SpecKrasis)
            .Command("util.anti_kb", SageCommands.UtilAntiKb, SageCommands.SpecAntiKb)
            .Mitigation(SageHealing.Mitigation)
            .OnEnter(_ =>
            {
                policy.Reset();
                monitor.Reset();
            })
            .OnUpdate((frame, _) =>
            {
                policy.ObserveFrame(frame);
                monitor.Observe(frame, SampleMetrics);
            })
            .Resolver(ResolverLane.Gcd, windowKey, static (_, _) => ResolverResult.NoDecision)
            .WithCandidates(ResolverLane.Gcd, windowKey, window.BuildCandidates, window.OnAccepted)
            .WithOutlook(window.BuildOutlook)
            .Resolver(ResolverLane.Gcd, "sage-gcd", (frame, context) =>
            {
                var result = policy.Gcd(frame, context, out var ruleId);
                monitor.Record(frame.Header.SampledAtMs, ResolverLane.Gcd, ruleId ?? "sge-gcd", in result);
                return result;
            })
            .Resolver(ResolverLane.Ogcd, "sage-ogcd", (frame, context) =>
            {
                var result = policy.Ogcd(frame, context, out var ruleId);
                monitor.Record(frame.Header.SampledAtMs, ResolverLane.Ogcd, ruleId ?? "sge-ogcd", in result);
                return result;
            });
    }

    public void Start(ICombatRoutineHostAbilities host) => _host = host;

    public void Stop() => _host = null;
}
