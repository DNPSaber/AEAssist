using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Dancer;

[assembly: CombatRoutinePackage("AEAssist.ACR.DancerAI", ContractVersion = CombatRoutineContractVersion.Current)]

namespace AEAssist.ACR.DancerAI;

/// <summary>舞者 PvE 轮转与倒计时起手入口。</summary>
public sealed class DancerPackageEntry : IRoutinePackage, ICombatRoutinePackageHost
{
    private static readonly RotationId RotationId = new("ai.dnc");
    private ICombatRoutineHostAbilities? _host;

    public PackageId PackageId => new("AEAssist.ACR.DancerAI");

    public IReadOnlyList<RotationInfo> GetRotations() =>
    [
        new(RotationId, "Dancer", "AEAssist4", [JobId.Dancer],
            MinLevel: DancerJobFacts.MinLevel, MaxLevel: DancerJobFacts.MaxLevel)
    ];

    public Rotation CreateRotation(RotationId rotationId)
    {
        if (rotationId != RotationId)
            throw new ArgumentOutOfRangeException(nameof(rotationId));

        var policy = new DancerPolicy(_host?.Services.Get<ICombatTimeline>());
        var targeting = new DancerTargeting(policy);
        var debugMonitor = new AcrDebugMonitor<DancerDebugMetrics>();
        var debugPanel = new DancerDebugPanel(debugMonitor);
        return Rotation.Create()
            .ActionCatalog(DancerActions.Catalog)
            .Ui(DancerSettings.Ui)
            .StandalonePanels(debugPanel)
            .Command(DancerCommands.SetSaberDanceThreshold, policy.SaberDanceThreshold.Set, DancerCommands.SpecSaberDanceThreshold)
            .Command("mit.party.shield_samba", DancerCommands.MitPartyShieldSamba, DancerCommands.SpecShieldSamba)
            .Command("mit.party.improvisation", DancerCommands.MitPartyImprovisation, DancerCommands.SpecImprovisation)
            .Command("mit.party.curing_waltz", DancerCommands.MitPartyCuringWaltz, DancerCommands.SpecCuringWaltz)
            .Command("util.anti_kb", DancerCommands.UtilAntiKb, DancerCommands.SpecArmsLength)
            .Command("util.interrupt", DancerCommands.UtilInterrupt, DancerCommands.SpecInterrupt)
            .Plans([DancerOpener.Build()])
            .AoeTargeting(targeting.Select)
            .Mitigation(DancerMitigation.Select)
            .OnEnter(_ =>
            {
                policy.Reset();
                debugMonitor.Reset();
            })
            .OnUpdate((frame, context) =>
            {
                policy.Observe(frame, context.ExecutionEpoch);
                debugMonitor.Observe(frame, DancerDebugPanel.SampleMetrics);
            })
            .Resolver(ResolverLane.Pull, "dancer-pull", (frame, context) =>
            {
                var result = policy.Pull(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Pull, ruleId ?? "dnc-pull", in result);
                return result;
            })
            .Resolver(ResolverLane.Always, "dancer-idle-ogcd", (frame, context) =>
            {
                if (frame.ExecutionWindow is not { CanSubmitOgcd: false, CanSubmitIdleOgcd: true })
                    return ResolverResult.NoDecision;
                var result = policy.IdleOgcd(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Always, ruleId ?? "dnc-idle-ogcd", in result);
                return result;
            })
            .Resolver(ResolverLane.Gcd, "dancer-gcd", (frame, context) =>
            {
                var result = policy.Gcd(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Gcd, ruleId ?? "dnc-gcd", in result);
                return result;
            })
            .Resolver(ResolverLane.Ogcd, "dancer-ogcd", (frame, context) =>
            {
                var result = policy.Ogcd(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Ogcd, ruleId ?? "dnc-ogcd", in result);
                return result;
            });
    }

    public void Start(ICombatRoutineHostAbilities host) => _host = host;

    public void Stop() => _host = null;
}
