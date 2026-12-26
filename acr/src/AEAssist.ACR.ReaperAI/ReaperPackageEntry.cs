using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Reaper;

[assembly: CombatRoutinePackage("AEAssist.ACR.ReaperAI", ContractVersion = CombatRoutineContractVersion.Current)]

namespace AEAssist.ACR.ReaperAI;

/// <summary>钐镰客 PvE 轮转、减伤与时间轴对齐入口。</summary>
public sealed class ReaperPackageEntry : IRoutinePackage, ICombatRoutinePackageHost
{
    private static readonly RotationId RotationId = new("ai.rpr");
    private ICombatRoutineHostAbilities? _host;

    public PackageId PackageId => new("AEAssist.ACR.ReaperAI");

    public IReadOnlyList<RotationInfo> GetRotations() =>
    [
        new(RotationId, "Reaper", "AEAssist4", [JobId.Reaper],
            MinLevel: ReaperJobFacts.MinLevel, MaxLevel: ReaperJobFacts.MaxLevel)
    ];

    public Rotation CreateRotation(RotationId rotationId)
    {
        if (rotationId != RotationId)
            throw new ArgumentOutOfRangeException(nameof(rotationId));

        var policy = new ReaperPolicy(_host?.Services.Get<ICombatTimeline>());
        var targeting = new ReaperTargeting(policy);
        var debugMonitor = new AcrDebugMonitor<ReaperDebugMetrics>();
        var debugPanel = new ReaperDebugPanel(debugMonitor);
        var positionalPublisher = new MeleePositionalPlanPublisher(() => _host);

        return Rotation.Create()
            .ActionCatalog(ReaperActions.Catalog)
            .Ui(ReaperSettings.Ui)
            .StandalonePanels(debugPanel)
            .ManagesAutoTrueNorth()
            .Facts(new RotationFactDeclaration("melee.desired_positional", RotationFactKind.Int64))
            .Command(ReaperCommands.CommandMitPartyFeint, ReaperCommands.MitPartyFeint, ReaperCommands.SpecMitPartyFeint)
            .Command(ReaperCommands.CommandMitSelfArcaneCrest, ReaperCommands.MitSelfArcaneCrest, ReaperCommands.SpecMitSelfArcaneCrest)
            .Command(ReaperCommands.CommandUtilTrueNorth, ReaperCommands.UtilTrueNorth, ReaperCommands.SpecUtilTrueNorth)
            .Command(ReaperCommands.CommandUtilAntiKb, ReaperCommands.UtilAntiKb, ReaperCommands.SpecUtilAntiKb)
            .Command(ReaperCommands.CommandUtilHellsIngress, ReaperCommands.UtilHellsIngress, ReaperCommands.SpecUtilHellsIngress)
            .Command(ReaperCommands.CommandUtilHellsEgress, ReaperCommands.UtilHellsEgress, ReaperCommands.SpecUtilHellsEgress)
            .Command(ReaperCommands.CommandUtilRegress, ReaperCommands.UtilRegress, ReaperCommands.SpecUtilRegress)
            .AoeTargeting(targeting.Select)
            .Mitigation(ReaperMitigation.Select)
            .OnEnter(_ =>
            {
                policy.Reset();
                debugMonitor.Reset();
                positionalPublisher.Clear();
            })
            .OnExit(_ => positionalPublisher.Clear())
            .OnUpdate((frame, context) =>
            {
                policy.Observe(frame);
                debugMonitor.Observe(frame, ReaperDebugPanel.Sample);
                var plan = policy.EvaluatePositionalPlan(frame, context);
                positionalPublisher.Publish(in plan);
                var desiredPositional = plan.TrueNorthBuffActive
                    ? JobActionPositional.None
                    : plan.Primary.RequiredSide;
                context.TrySetFact("melee.desired_positional", SettingValue.FromInt64(desiredPositional));
            })
            .Resolver(ResolverLane.Pull, "reaper-pull", (frame, context) =>
            {
                var result = policy.Pull(frame, context);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Pull, "rpr-pull", in result);
                return result;
            })
            .Resolver(ResolverLane.Gcd, "reaper-gcd", (frame, context) =>
            {
                var result = policy.Gcd(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Gcd, ruleId ?? "rpr-gcd", in result);
                return result;
            })
            .Resolver(ResolverLane.Ogcd, "reaper-ogcd", (frame, context) =>
            {
                var result = policy.Ogcd(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Ogcd, ruleId ?? "rpr-ogcd", in result);
                return result;
            });
    }

    public void Start(ICombatRoutineHostAbilities host) => _host = host;

    public void Stop() => _host = null;
}
