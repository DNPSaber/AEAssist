using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Monk;

[assembly: CombatRoutinePackage("AEAssist.ACR.MonkAI", ContractVersion = CombatRoutineContractVersion.Current)]

namespace AEAssist.ACR.MonkAI;

/// <summary>注册覆盖 PvE 等级同步的武僧纯优先级循环。</summary>
public sealed class MonkPackageEntry : IRoutinePackage, ICombatRoutinePackageHost
{
    private static readonly RotationId RotationId = new("ai.mnk");
    private ICombatRoutineHostAbilities? _host;

    public PackageId PackageId => new("AEAssist.ACR.MonkAI");

    public IReadOnlyList<RotationInfo> GetRotations() =>
    [
        new(RotationId, "Monk", "AEAssist4", [JobId.Monk],
            MinLevel: MonkJobFacts.MinLevel, MaxLevel: MonkJobFacts.MaxLevel)
    ];

    public void Start(ICombatRoutineHostAbilities host) => _host = host;

    public void Stop() => _host = null;

    public Rotation CreateRotation(RotationId rotationId)
    {
        if (rotationId != RotationId)
            throw new ArgumentOutOfRangeException(nameof(rotationId));

        var policy = new MonkPolicy(_host?.Services.Get<ICombatTimeline>());
        var targeting = new MonkTargeting(policy);
        var debugMonitor = new AcrDebugMonitor<MonkDebugMetrics>();
        var debugPanel = new MonkDebugPanel(debugMonitor);
        var positionalPublisher = new MeleePositionalPlanPublisher(() => _host);

        return Rotation.Create()
            .ActionCatalog(MonkActions.Catalog)
            .Ui(MonkSettings.Ui)
            .StandalonePanels(debugPanel)
            .AoeTargeting(targeting.Select)
            .ManagesAutoTrueNorth()
            .Facts(new RotationFactDeclaration("melee.desired_positional", RotationFactKind.Int64))
            .Command("mit.party.feint", MonkCommands.MitPartyFeint, MonkCommands.SpecFeint)
            .Command("mit.party.mantra", MonkCommands.MitPartyMantra, MonkCommands.SpecMantra)
            .Command("mit.self.riddle_of_earth", MonkCommands.MitSelfRiddleOfEarth, MonkCommands.SpecRiddleOfEarth)
            .Command("util.true_north", MonkCommands.UtilTrueNorth, MonkCommands.SpecTrueNorth)
            .Command("util.anti_kb", MonkCommands.UtilAntiKb, MonkCommands.SpecArmsLength)
            .Mitigation(MonkMitigation.Select)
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
                debugMonitor.Observe(frame, MonkDebugPanel.Sample);
                var plan = policy.EvaluatePositionalPlan(frame, context);
                positionalPublisher.Publish(in plan);
                var desiredPositional = plan.TrueNorthBuffActive
                    ? JobActionPositional.None
                    : plan.Primary.RequiredSide;
                context.TrySetFact("melee.desired_positional", SettingValue.FromInt64(desiredPositional));
            })
            .Events((ev, frame, _) => policy.OnExecutionEvent(ev, frame))
            .Resolver(ResolverLane.Pull, "monk-pull", (frame, context) => policy.Pull(frame, context))
            .Resolver(ResolverLane.Always, "monk-idle-ogcd", (frame, context) =>
            {
                if (frame.ExecutionWindow is not { CanSubmitOgcd: false, CanSubmitIdleOgcd: true })
                    return ResolverResult.NoDecision;
                var result = policy.IdleOgcd(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Always, ruleId ?? "mnk-idle-ogcd", in result);
                return result;
            })
            .Resolver(ResolverLane.Gcd, "monk-gcd", (frame, context) =>
            {
                var result = policy.Gcd(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Gcd, ruleId ?? "mnk-gcd", in result);
                return result;
            })
            .Resolver(ResolverLane.Ogcd, "monk-ogcd", (frame, context) =>
            {
                var result = policy.Ogcd(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Ogcd, ruleId ?? "mnk-ogcd", in result);
                return result;
            });
    }
}
