using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Gunbreaker;

[assembly: CombatRoutinePackage("AEAssist.ACR.GunbreakerAI", ContractVersion = CombatRoutineContractVersion.Current)]

namespace AEAssist.ACR.GunbreakerAI;

/// <summary>注册覆盖 1–100 级 PvE 等级同步的绝枪战士循环。</summary>
public sealed class GunbreakerPackageEntry : IRoutinePackage, ICombatRoutinePackageHost
{
    private static readonly RotationId RotationId = new("ai.gnb");
    private readonly AcrTimelineView _timeline = new();
    private ICombatRoutineHostAbilities? _host;
    private ICombatTimeline? _timelineSource;

    public PackageId PackageId => new("AEAssist.ACR.GunbreakerAI");

    public IReadOnlyList<RotationInfo> GetRotations() =>
        [new(RotationId, "Gunbreaker", "AEAssist4", [JobId.Gunbreaker], MinLevel: 1, MaxLevel: 100)];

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
        var monitor = new AcrDebugMonitor<GunbreakerDebugMetrics>();
        var debugPanel = new GunbreakerDebugPanel(monitor);
        var policy = new GunbreakerPolicy();
        var targeting = new GunbreakerTargeting(policy, _timeline);
        var motion = new MotionStateTracker();
        var motionObserved = false;

        return Rotation.Create()
            .ActionCatalog(GunbreakerActions.Catalog)
            .Ui(GunbreakerSettings.Ui)
            .StandalonePanels(debugPanel)
            .AoeTargeting(targeting.Select)
            .Command(GunbreakerCommands.ShirkOtherTank, GunbreakerCommands.SpecShirkOtherTank)
            .Command("mit.party.reprisal", GunbreakerCommands.MitPartyReprisal, GunbreakerCommands.SpecMitPartyReprisal)
            .Command("mit.party.heart_of_light", GunbreakerCommands.MitPartyHeartOfLight, GunbreakerCommands.SpecMitPartyHeartOfLight)
            .Command("mit.self.rampart", GunbreakerCommands.MitSelfRampart, GunbreakerCommands.SpecMitSelfRampart)
            .Command("mit.self.nebula", GunbreakerCommands.MitSelfNebula, GunbreakerCommands.SpecMitSelfNebula)
            .Command("mit.self.camouflage", GunbreakerCommands.MitSelfCamouflage, GunbreakerCommands.SpecMitSelfCamouflage)
            .Command("mit.self.heart_of_corundum", GunbreakerCommands.MitSelfHeartOfCorundum, GunbreakerCommands.SpecMitSelfHeartOfCorundum)
            .Command("mit.self.aurora", GunbreakerCommands.MitSelfAurora, GunbreakerCommands.SpecMitSelfAurora)
            .Command("mit.self.superbolide", GunbreakerCommands.MitSelfSuperbolide, GunbreakerCommands.SpecMitSelfSuperbolide)
            .Command("mit.ally.heart_of_corundum", GunbreakerCommands.MitAllyHeartOfCorundum, GunbreakerCommands.SpecMitAllyHeartOfCorundum)
            .Command("mit.ally.aurora", GunbreakerCommands.MitAllyAurora, GunbreakerCommands.SpecMitAllyAurora)
            .Command("util.anti_kb", GunbreakerCommands.UtilAntiKb, GunbreakerCommands.SpecUtilAntiKb)
            .Command("util.interrupt", GunbreakerCommands.UtilInterrupt, GunbreakerCommands.SpecUtilInterrupt)
            .Command("util.provoke", GunbreakerCommands.UtilProvoke, GunbreakerCommands.SpecUtilProvoke)
            .Mitigation(GunbreakerDefense.Mitigation)
            .TankBusterMitigation(
                (frame, context, request) => GunbreakerDefense.TankBusterMitigation(frame, context, request, _timeline),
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
                monitor.Observe(frame, GunbreakerDebugPanel.Sampler);
                motion.Observe(frame, TargetQuery.TryAttackTarget(frame, out _, out _));
                motionObserved = true;
            })
            .Resolver(ResolverLane.Pull, "gunbreaker-pull", (frame, context) =>
            {
                var result = TankDungeonEnmity.Pull(frame, context, in GunbreakerPolicy.EnmitySpec);
                monitor.Record(frame.Header.SampledAtMs, ResolverLane.Pull, "gnb-pull", in result);
                return result;
            })
            .Resolver(ResolverLane.Always, "gunbreaker-idle-enmity-ogcd", (frame, context) =>
            {
                var result = TankDungeonEnmity.IdleOgcd(frame, context, in GunbreakerPolicy.EnmitySpec);
                monitor.Record(frame.Header.SampledAtMs, ResolverLane.Always, "gnb-idle-enmity", in result);
                return result;
            })
            .Resolver(ResolverLane.Gcd, "gunbreaker-enmity-gcd", (frame, context) =>
            {
                var result = TankDungeonEnmity.Gcd(frame, context, in GunbreakerPolicy.EnmitySpec);
                monitor.Record(frame.Header.SampledAtMs, ResolverLane.Gcd, "gnb-enmity-gcd", in result);
                return result;
            })
            .Resolver(ResolverLane.Gcd, "gunbreaker-gcd", (frame, context) =>
            {
                var result = policy.Gcd(frame, context, _timeline, out var ruleId, motionObserved ? motion : null);
                monitor.Record(frame.Header.SampledAtMs, ResolverLane.Gcd, ruleId ?? "gnb-gcd", in result);
                return result;
            })
            .Resolver(ResolverLane.Ogcd, "gunbreaker-ogcd", (frame, context) =>
            {
                var result = policy.Ogcd(frame, context, _timeline, out var ruleId, motionObserved ? motion : null);
                monitor.Record(frame.Header.SampledAtMs, ResolverLane.Ogcd, ruleId ?? "gnb-ogcd", in result);
                return result;
            });
    }
}
