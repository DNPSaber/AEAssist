using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.BlueMage;

[assembly: CombatRoutinePackage("AEAssist.ACR.BlueMageAI", ContractVersion = CombatRoutineContractVersion.Current)]

namespace AEAssist.ACR.BlueMageAI;

/// <summary>青魔法师（Lv 1–80 设限职业）PvE 循环入口。</summary>
public sealed class BlueMagePackageEntry : IRoutinePackage, ICombatRoutinePackageHost
{
    private static readonly RotationId RotationId = new("ai.blu");
    private ICombatRoutineHostAbilities? _host;

    public PackageId PackageId => new("AEAssist.ACR.BlueMageAI");

    public IReadOnlyList<RotationInfo> GetRotations() =>
    [
        new(RotationId, "Blue Mage", "AEAssist4", [JobId.BlueMage],
            MinLevel: BlueMageJobFacts.MinLevel, MaxLevel: BlueMageJobFacts.MaxLevel)
    ];

    public Rotation CreateRotation(RotationId rotationId)
    {
        if (rotationId != RotationId)
            throw new ArgumentOutOfRangeException(nameof(rotationId));

        var policy = new BlueMagePolicy(_host?.Services.Get<ICombatTimeline>());
        var targeting = new BlueMageTargeting(policy);
        var debugMonitor = new AcrDebugMonitor<BlueMageDebugMetrics>();
        var debugPanel = new BlueMageDebugPanel(debugMonitor);
        const string windowKey = "blue-mage-gcd-window";
        var window = new CasterWindow(policy.Gcd, debugMonitor.Record,
            BlueMageGcdRules.IsSupportRule);
        return Rotation.Create()
            .ActionCatalog(BlueMageActions.Catalog)
            .Ui(BlueMageSettings.Ui)
            .StandalonePanels(debugPanel)
            .Command(BlueMageCommands.CommandAddle, BlueMageCommands.MitPartyAddle, BlueMageCommands.SpecAddle)
            .Command(BlueMageCommands.CommandGobskin, BlueMageCommands.MitPartyGobskin, BlueMageCommands.SpecGobskin)
            .Command(BlueMageCommands.CommandDiamondback, BlueMageCommands.MitSelfDiamondback, BlueMageCommands.SpecDiamondback)
            .Command(BlueMageCommands.CommandExuviation, BlueMageCommands.UtilCleanseExuviation, BlueMageCommands.SpecExuviation)
            .Command(BlueMageCommands.CommandSurecast, BlueMageCommands.UtilAntiKb, BlueMageCommands.SpecSurecast)
            .AoeTargeting(targeting.Select)
            .Mitigation(policy.Mitigation.Select)
            .OnEnter(_ =>
            {
                policy.Reset();
                debugMonitor.Reset();
            })
            .OnUpdate((frame, context) =>
            {
                policy.Observe(frame);
                policy.PublishMobilityLease(frame, context);
                debugMonitor.Observe(frame, BlueMageDebugPanel.SampleMetrics);
            })
            .Resolver(ResolverLane.Pull, "blue-mage-pull", (frame, context) =>
            {
                var result = policy.Pull(frame, context);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Pull, "blu-pull", in result);
                return result;
            })
            .Resolver(ResolverLane.Always, "blue-mage-idle-ogcd", (frame, context) =>
            {
                if (frame.ExecutionWindow is not { CanSubmitOgcd: false, CanSubmitIdleOgcd: true })
                    return ResolverResult.NoDecision;
                var result = policy.IdleOgcd(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Always, ruleId ?? "blu-idle-ogcd", in result);
                return result;
            })
            .Resolver(ResolverLane.Gcd, windowKey, static (_, _) => ResolverResult.NoDecision)
            .WithCandidates(ResolverLane.Gcd, windowKey, window.BuildCandidates, window.OnAccepted)
            .WithOutlook(window.BuildOutlook)
            .Resolver(ResolverLane.Gcd, "blue-mage-gcd", (frame, context) =>
            {
                var result = policy.Gcd(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Gcd, ruleId ?? "blu-gcd", in result);
                return result;
            })
            .Resolver(ResolverLane.Ogcd, "blue-mage-ogcd", (frame, context) =>
            {
                var result = policy.Ogcd(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Ogcd, ruleId ?? "blu-ogcd", in result);
                return result;
            });
    }

    public void Start(ICombatRoutineHostAbilities host) => _host = host;

    public void Stop() => _host = null;
}
