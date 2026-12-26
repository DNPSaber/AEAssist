using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Warrior;

[assembly: CombatRoutinePackage("AEAssist.ACR.WarriorAI", ContractVersion = CombatRoutineContractVersion.Current)]

namespace AEAssist.ACR.WarriorAI;

/// <summary>注册覆盖 PvE 等级同步的战士循环。</summary>
public sealed class WarriorPackageEntry : IRoutinePackage, ICombatRoutinePackageHost
{
    private static readonly RotationId RotationId = new("ai.war");
    private readonly AcrTimelineView _timeline = new();
    private ICombatRoutineHostAbilities? _host;
    private ICombatTimeline? _timelineSource;

    public PackageId PackageId => new("AEAssist.ACR.WarriorAI");

    public IReadOnlyList<RotationInfo> GetRotations() =>
        [new(RotationId, "Warrior", "AEAssist4", [JobId.Warrior], MinLevel: 1, MaxLevel: 100)];

    public void Start(ICombatRoutineHostAbilities host)
    {
        _host = host;
        _timelineSource = host.Services.Get<ICombatTimeline>();
        _timeline.Refresh(_timelineSource);
    }

    public void Stop()
    {
        _host = null;
        _timelineSource = null;
        _timeline.Reset();
    }

    public Rotation CreateRotation(RotationId rotationId)
    {
        if (rotationId != RotationId)
            throw new ArgumentOutOfRangeException(nameof(rotationId));

        _timelineSource ??= _host?.Services.Get<ICombatTimeline>();
        _timeline.Refresh(_timelineSource);
        var monitor = new AcrDebugMonitor<WarriorDebugMetrics>();
        var debugPanel = new WarriorDebugPanel(monitor);
        var policy = new WarriorPolicy();
        var targeting = new WarriorTargeting(policy, _timeline);
        var motion = new MotionStateTracker();
        var motionObserved = false;

        return Rotation.Create()
            .ActionCatalog(WarriorActions.Catalog)
            .Ui(WarriorSettings.Ui)
            .StandalonePanels(debugPanel)
            .AoeTargeting(targeting.Select)
            .Command(WarriorCommands.ShirkOtherTank, WarriorCommands.SpecShirkOtherTank)
            .Command("mit.party.reprisal", WarriorCommands.MitPartyReprisal, WarriorCommands.SpecMitPartyReprisal)
            .Command("mit.party.shake_it_off", WarriorCommands.MitPartyShakeItOff, WarriorCommands.SpecMitPartyShakeItOff)
            .Command("mit.self.rampart", WarriorCommands.MitSelfRampart, WarriorCommands.SpecMitSelfRampart)
            .Command("mit.self.vengeance", WarriorCommands.MitSelfVengeance, WarriorCommands.SpecMitSelfVengeance)
            .Command("mit.self.bloodwhetting", WarriorCommands.MitSelfBloodwhetting, WarriorCommands.SpecMitSelfBloodwhetting)
            .Command("mit.self.thrill", WarriorCommands.MitSelfThrill, WarriorCommands.SpecMitSelfThrill)
            .Command("mit.self.holmgang", WarriorCommands.MitSelfHolmgang, WarriorCommands.SpecMitSelfHolmgang)
            .Command("mit.ally.nascent_flash", WarriorCommands.MitAllyNascentFlash, WarriorCommands.SpecMitAllyNascentFlash)
            .Command("util.anti_kb", WarriorCommands.UtilAntiKb, WarriorCommands.SpecUtilAntiKb)
            .Command("util.interrupt", WarriorCommands.UtilInterrupt, WarriorCommands.SpecUtilInterrupt)
            .Command("util.provoke", WarriorCommands.UtilProvoke, WarriorCommands.SpecUtilProvoke)
            .Mitigation(WarriorDefense.Mitigation)
            .TankBusterMitigation(
                (frame, context, request) => WarriorDefense.TankBusterMitigation(frame, context, request, _timeline),
                includePartyTargets: true)
            .OnEnter(_ =>
            {
                _timeline.Refresh(_timelineSource);
                monitor.Reset();
                policy.Reset();
                motion.Reset();
                motionObserved = false;
            })
            .OnUpdate((frame, lifecycle) =>
            {
                _timeline.Refresh(_timelineSource);
                policy.Observe(frame, _timeline);
                policy.PublishMobilityLease(frame, lifecycle, _timeline);
                monitor.Observe(frame, WarriorDebugPanel.Sampler);
                motion.Observe(frame, TargetQuery.TryAttackTarget(frame, out _, out _));
                motionObserved = true;
            })
            .Resolver(ResolverLane.Pull, "warrior-pull", (frame, context) =>
            {
                var result = TankDungeonEnmity.Pull(frame, context, in WarriorPolicy.EnmitySpec);
                monitor.Record(frame.Header.SampledAtMs, ResolverLane.Pull, "war-pull", in result);
                return result;
            })
            .Resolver(ResolverLane.Always, "warrior-idle-enmity-ogcd", (frame, context) =>
            {
                var result = TankDungeonEnmity.IdleOgcd(frame, context, in WarriorPolicy.EnmitySpec);
                monitor.Record(frame.Header.SampledAtMs, ResolverLane.Always, "war-idle-enmity", in result);
                return result;
            })
            .Resolver(ResolverLane.Gcd, "warrior-enmity-gcd", (frame, context) =>
            {
                var result = TankDungeonEnmity.Gcd(frame, context, in WarriorPolicy.EnmitySpec);
                monitor.Record(frame.Header.SampledAtMs, ResolverLane.Gcd, "war-enmity-gcd", in result);
                return result;
            })
            .Resolver(ResolverLane.Gcd, "warrior-gcd", (frame, context) =>
            {
                var result = policy.Gcd(frame, context, _timeline, out var ruleId, motionObserved ? motion : null);
                monitor.Record(frame.Header.SampledAtMs, ResolverLane.Gcd, ruleId ?? "war-gcd", in result);
                return result;
            })
            .Resolver(ResolverLane.Ogcd, "warrior-ogcd", (frame, context) =>
            {
                var result = policy.Ogcd(frame, context, _timeline, out var ruleId, motionObserved ? motion : null);
                monitor.Record(frame.Header.SampledAtMs, ResolverLane.Ogcd, ruleId ?? "war-ogcd", in result);
                return result;
            });
    }
}
