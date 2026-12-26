using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Viper;

[assembly: CombatRoutinePackage("AEAssist.ACR.ViperAI", ContractVersion = CombatRoutineContractVersion.Current)]

namespace AEAssist.ACR.ViperAI;

/// <summary>注册覆盖 1–100 级 PvE 的蝰蛇剑士（7.58 国服）循环包。</summary>
public sealed class ViperPackageEntry : IRoutinePackage, ICombatRoutinePackageHost
{
    private static readonly RotationId RotationId = new("ai.vpr");
    private ICombatRoutineHostAbilities? _host;
    private ICombatTimeline? _timelineSource;

    public PackageId PackageId => new("AEAssist.ACR.ViperAI");

    public IReadOnlyList<RotationInfo> GetRotations() =>
        [new(RotationId, "Viper", "AEAssist4", [JobId.Viper], MinLevel: ViperJobFacts.MinLevel, MaxLevel: ViperJobFacts.MaxLevel)];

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
        var debugMonitor = new AcrDebugMonitor<ViperDebugMetrics>();
        var debugPanel = new ViperDebugPanel(debugMonitor);
        var policy = new ViperPolicy(_timelineSource);
        var targeting = new ViperTargeting(policy);
        var positionalPublisher = new MeleePositionalPlanPublisher(() => _host);

        return Rotation.Create()
            .ActionCatalog(ViperActions.Catalog)
            .Ui(ViperSettings.Ui)
            .StandalonePanels(debugPanel)
            .AoeTargeting(targeting.Select)
            .ManagesAutoTrueNorth()
            .Facts(new RotationFactDeclaration("melee.desired_positional", RotationFactKind.Int64))
            .Command(ViperCommands.CommandMitPartyFeint, ViperCommands.MitPartyFeint, ViperCommands.SpecMitPartyFeint)
            .Command(ViperCommands.CommandUtilTrueNorth, ViperCommands.UtilTrueNorth, ViperCommands.SpecUtilTrueNorth)
            .Command(ViperCommands.CommandUtilAntiKb, ViperCommands.UtilAntiKb, ViperCommands.SpecUtilAntiKb)
            .Mitigation(ViperMitigation.Select)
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
                debugMonitor.Observe(frame, ViperDebugPanel.Sample);
                var plan = policy.EvaluatePositionalPlan(frame, context);
                positionalPublisher.Publish(in plan);
                var desiredPositional = plan.TrueNorthBuffActive
                    ? JobActionPositional.None
                    : plan.Primary.RequiredSide;
                context.TrySetFact(
                    "melee.desired_positional",
                    SettingValue.FromInt64(desiredPositional));
            })
            .Resolver(ResolverLane.Gcd, "viper-gcd", (frame, context) =>
            {
                var result = policy.Gcd(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Gcd, ruleId ?? "vpr-gcd", in result);
                return result;
            })
            .Resolver(ResolverLane.Ogcd, "viper-ogcd", (frame, context) =>
            {
                var result = policy.Ogcd(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Ogcd, ruleId ?? "vpr-ogcd", in result);
                return result;
            });
    }
}
