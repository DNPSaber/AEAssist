using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Dragoon;

[assembly: CombatRoutinePackage("AEAssist.ACR.DragoonAI", ContractVersion = CombatRoutineContractVersion.Current)]

namespace AEAssist.ACR.DragoonAI;

/// <summary>国服 7.58 龙骑士 PvE 轮转、时间轴命令与开怪入口。</summary>
public sealed class DragoonPackageEntry : IRoutinePackage, ICombatRoutinePackageHost
{
    private static readonly RotationId RotationId = new("ai.drg");
    private ICombatRoutineHostAbilities? _host;

    public PackageId PackageId => new("AEAssist.ACR.DragoonAI");

    public IReadOnlyList<RotationInfo> GetRotations() =>
    [
        new(RotationId, "Dragoon", "AEAssist4", [JobId.Dragoon],
            MinLevel: DragoonJobFacts.MinLevel, MaxLevel: DragoonJobFacts.MaxLevel)
    ];

    public Rotation CreateRotation(RotationId rotationId)
    {
        if (rotationId != RotationId)
            throw new ArgumentOutOfRangeException(nameof(rotationId));

        var policy = new DragoonPolicy(_host?.Services.Get<ICombatTimeline>());
        var targeting = new DragoonTargeting(policy);
        var debugMonitor = new AcrDebugMonitor<DragoonDebugMetrics>();
        var debugPanel = new DragoonDebugPanel(debugMonitor);
        return Rotation.Create()
            .ActionCatalog(DragoonActions.Catalog)
            .Ui(DragoonSettings.Ui)
            .StandalonePanels(debugPanel)
            .Facts(new RotationFactDeclaration("melee.desired_positional", RotationFactKind.Int64))
            .Command(DragoonCommands.CommandMitPartyFeint, DragoonCommands.MitPartyFeint, DragoonCommands.SpecFeint)
            .Command(DragoonCommands.CommandUtilTrueNorth, DragoonCommands.UtilTrueNorth, DragoonCommands.SpecTrueNorth)
            .Command(DragoonCommands.CommandUtilAntiKb, DragoonCommands.UtilAntiKb, DragoonCommands.SpecArmsLength)
            .AoeTargeting(targeting.Select)
            .Mitigation(DragoonMitigation.Select)
            .OnEnter(_ =>
            {
                policy.Reset();
                debugMonitor.Reset();
            })
            .OnUpdate((frame, context) =>
            {
                policy.Observe(frame);
                policy.PublishMobilityLease(frame, context);
                debugMonitor.Observe(frame, DragoonDebugPanel.Sample);
                context.TrySetFact("melee.desired_positional", SettingValue.FromInt64(policy.EvaluateDesiredPositional(frame, context)));
            })
            .Resolver(ResolverLane.Gcd, "dragoon-gcd", (frame, context) =>
            {
                var result = policy.Gcd(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Gcd, ruleId ?? "drg-gcd", in result);
                return result;
            })
            .Resolver(ResolverLane.Ogcd, "dragoon-ogcd", (frame, context) =>
            {
                var result = policy.Ogcd(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Ogcd, ruleId ?? "drg-ogcd", in result);
                return result;
            });
    }

    public void Start(ICombatRoutineHostAbilities host) => _host = host;

    public void Stop() => _host = null;
}
