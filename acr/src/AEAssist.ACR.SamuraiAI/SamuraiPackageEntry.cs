using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Samurai;

[assembly: CombatRoutinePackage("AEAssist.ACR.SamuraiAI", ContractVersion = CombatRoutineContractVersion.Current)]

namespace AEAssist.ACR.SamuraiAI;

/// <summary>注册覆盖 PvE 等级同步的武士循环。</summary>
public sealed class SamuraiPackageEntry : IRoutinePackage, ICombatRoutinePackageHost
{
    private static readonly RotationId RotationId = new("ai.sam");
    private ICombatRoutineHostAbilities? _host;
    private ICombatTimeline? _timelineSource;

    public PackageId PackageId => new("AEAssist.ACR.SamuraiAI");

    public IReadOnlyList<RotationInfo> GetRotations() =>
        [new(RotationId, "Samurai", "AEAssist4", [JobId.Samurai], MinLevel: SamuraiJobFacts.MinLevel, MaxLevel: SamuraiJobFacts.MaxLevel)];

    public void Start(ICombatRoutineHostAbilities host)
    {
        _host = host;
        _timelineSource = host.Services.Get<ICombatTimeline>();
    }

    public void Stop()
    {
        _host = null;
        _timelineSource = null;
    }

    public Rotation CreateRotation(RotationId rotationId)
    {
        if (rotationId != RotationId)
            throw new ArgumentOutOfRangeException(nameof(rotationId));

        _timelineSource ??= _host?.Services.Get<ICombatTimeline>();
        var debugMonitor = new AcrDebugMonitor<SamuraiDebugMetrics>();
        var debugPanel = new SamuraiDebugPanel(debugMonitor);
        var policy = new SamuraiPolicy(_timelineSource);
        var targeting = new SamuraiTargeting(policy);
        var positionalPublisher = new MeleePositionalPlanPublisher(() => _host);

        return Rotation.Create()
            .ActionCatalog(SamuraiActions.Catalog)
            .Ui(SamuraiSettings.Ui)
            .StandalonePanels(debugPanel)
            .AoeTargeting(targeting.Select)
            .ManagesAutoTrueNorth()
            .Facts(new RotationFactDeclaration("melee.desired_positional", RotationFactKind.Int64))
            .Command(SamuraiCommands.CommandFeint, SamuraiCommands.MitPartyFeint, SamuraiCommands.SpecFeint)
            .Command(SamuraiCommands.CommandTengentsu, SamuraiCommands.MitSelfTengentsu, SamuraiCommands.SpecTengentsu)
            .Command(SamuraiCommands.CommandTrueNorth, SamuraiCommands.UtilTrueNorth, SamuraiCommands.SpecTrueNorth)
            .Command(SamuraiCommands.CommandAntiKb, SamuraiCommands.UtilAntiKb, SamuraiCommands.SpecAntiKb)
            .Mitigation(SamuraiMitigation.Select)
            .OnEnter(_ =>
            {
                debugMonitor.Reset();
                policy.Reset();
                positionalPublisher.Clear();
            })
            .OnExit(_ => positionalPublisher.Clear())
            .OnUpdate((frame, context) =>
            {
                policy.Observe(frame);
                policy.PublishMobilityLease(frame, context);
                debugMonitor.Observe(frame, SamuraiDebugPanel.Sample);
                var plan = policy.EvaluatePositionalPlan(frame, context);
                positionalPublisher.Publish(in plan);
                var desiredPositional = plan.TrueNorthBuffActive
                    ? JobActionPositional.None
                    : plan.Primary.RequiredSide;
                context.TrySetFact(
                    "melee.desired_positional",
                    SettingValue.FromInt64(desiredPositional));
            })
            .Resolver(ResolverLane.Gcd, "samurai-gcd", (frame, context) =>
            {
                var result = policy.Gcd(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Gcd, ruleId ?? "sam-gcd", in result);
                return result;
            })
            .Resolver(ResolverLane.Ogcd, "samurai-ogcd", (frame, context) =>
            {
                var result = policy.Ogcd(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Ogcd, ruleId ?? "sam-ogcd", in result);
                return result;
            });
    }
}
