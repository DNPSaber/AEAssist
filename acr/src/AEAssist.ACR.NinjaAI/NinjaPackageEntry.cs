using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Ninja;

[assembly: CombatRoutinePackage("AEAssist.ACR.NinjaAI", ContractVersion = CombatRoutineContractVersion.Current)]

namespace AEAssist.ACR.NinjaAI;

/// <summary>注册覆盖 1–100 级国服 PvE 的忍者循环包。</summary>
public sealed class NinjaPackageEntry : IRoutinePackage, ICombatRoutinePackageHost
{
    private static readonly RotationId RotationId = new("ai.nin");
    private readonly AcrTimelineView _timeline = new();
    private ICombatRoutineHostAbilities? _host;
    private ICombatTimeline? _timelineSource;
    private IOwnStatusControl? _statusControl;

    public PackageId PackageId => new("AEAssist.ACR.NinjaAI");

    public IReadOnlyList<RotationInfo> GetRotations() =>
        [new(RotationId, "Ninja", "AEAssist4", [JobId.Ninja], MinLevel: NinjaJobFacts.MinLevel, MaxLevel: NinjaJobFacts.MaxLevel)];

    public void Start(ICombatRoutineHostAbilities host)
    {
        _host = host;
        _timelineSource = host.Services.Get<ICombatTimeline>();
        _statusControl = host.Services.Get<IOwnStatusControl>();
        _timeline.Refresh(_timelineSource);
    }

    public void Stop()
    {
        _host = null;
        _timelineSource = null;
        _statusControl = null;
        _timeline.Reset();
    }

    public Rotation CreateRotation(RotationId rotationId)
    {
        if (rotationId != RotationId)
            throw new ArgumentOutOfRangeException(nameof(rotationId));

        _timelineSource ??= _host?.Services.Get<ICombatTimeline>();
        _statusControl ??= _host?.Services.Get<IOwnStatusControl>();
        _timeline.Refresh(_timelineSource);
        var policy = new NinjaPolicy(_statusControl);
        var commands = new NinjaCommands();
        policy.AttachCommands(commands);
        var debugMonitor = new AcrDebugMonitor<NinjaDebugMetrics>();
        var debugPanel = new NinjaDebugPanel(debugMonitor);
        var motion = new MotionStateTracker();
        var motionObserved = false;
        var targeting = new NinjaTargeting(policy, _timeline, () => motionObserved ? motion : null);
        var positionalPublisher = new MeleePositionalPlanPublisher(() => _host);

        return Rotation.Create()
            .ActionCatalog(NinjaActions.Catalog)
            .Ui(NinjaSettings.Ui)
            .StandalonePanels(debugPanel)
            .AoeTargeting(targeting.Select)
            .ManagesAutoTrueNorth()
            .Facts(new RotationFactDeclaration("melee.desired_positional", RotationFactKind.Int64))
            .Command(NinjaCommands.CommandFeint, commands.MitPartyFeint, NinjaCommands.SpecFeint)
            .Command(NinjaCommands.CommandShadeShift, commands.MitSelfShadeShift, NinjaCommands.SpecShadeShift)
            .Command(NinjaCommands.CommandTrueNorth, commands.UtilTrueNorth, NinjaCommands.SpecTrueNorth)
            .Command(NinjaCommands.CommandAntiKb, commands.UtilAntiKb, NinjaCommands.SpecAntiKb)
            .Mitigation(NinjaMitigation.Select)
            .OnEnter(_ =>
            {
                _timeline.Refresh(_timelineSource);
                policy.Reset();
                commands.Reset();
                debugMonitor.Reset();
                motion.Reset();
                motionObserved = false;
                positionalPublisher.Clear();
            })
            .OnExit(_ => positionalPublisher.Clear())
            .OnUpdate((frame, context) =>
            {
                _timeline.Refresh(_timelineSource);
                policy.Observe(frame, _timeline, context);
                policy.PublishMobilityLease(frame, context, _timeline);
                debugMonitor.Observe(frame, NinjaDebugPanel.Sample);
                motion.Observe(frame, TargetQuery.TryAttackTarget(frame, out _, out _));
                motionObserved = true;
                var plan = policy.EvaluatePositionalPlan(frame, context, _timeline, motion);
                positionalPublisher.Publish(in plan);
                var desiredPositional = plan.TrueNorthBuffActive
                    ? JobActionPositional.None
                    : plan.Primary.RequiredSide;
                context.TrySetFact(
                    "melee.desired_positional",
                    SettingValue.FromInt64(desiredPositional));
            })
            .Resolver(ResolverLane.Pull, "ninja-pull", (frame, context) =>
            {
                var result = policy.Pull(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Pull, ruleId ?? "nin-pull", in result);
                return result;
            })
            .Resolver(ResolverLane.Gcd, "ninja-gcd", (frame, context) =>
            {
                var result = policy.Gcd(frame, context, _timeline, out var ruleId, motionObserved ? motion : null);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Gcd, ruleId ?? "nin-gcd", in result);
                return result;
            })
            .Resolver(ResolverLane.Ogcd, "ninja-ogcd", (frame, context) =>
            {
                var result = policy.Ogcd(frame, context, _timeline, out var ruleId, motionObserved ? motion : null);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Ogcd, ruleId ?? "nin-ogcd", in result);
                return result;
            });
    }
}
