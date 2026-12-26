using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.DarkKnight;

[assembly: CombatRoutinePackage("AEAssist.ACR.DarkKnightAI", ContractVersion = CombatRoutineContractVersion.Current)]

namespace AEAssist.ACR.DarkKnightAI;

/// <summary>注册覆盖 PvE 等级同步的暗黑骑士循环。</summary>
public sealed class DarkKnightPackageEntry : IRoutinePackage, ICombatRoutinePackageHost
{
    private static readonly RotationId RotationId = new("ai.drk");
    private readonly AcrTimelineView _timeline = new();
    private ICombatRoutineHostAbilities? _host;
    private ICombatTimeline? _timelineSource;

    public PackageId PackageId => new("AEAssist.ACR.DarkKnightAI");

    public IReadOnlyList<RotationInfo> GetRotations() =>
        [new(RotationId, "Dark Knight", "AEAssist4", [JobId.DarkKnight], MinLevel: 1, MaxLevel: 100)];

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
        var monitor = new AcrDebugMonitor<DarkKnightDebugMetrics>();
        var debugPanel = new DarkKnightDebugPanel(monitor);
        var policy = new DarkKnightPolicy();
        var motion = new MotionStateTracker();
        var motionObserved = false;
        var targeting = new DarkKnightTargeting(policy, _timeline, () => motionObserved ? motion : null);

        return Rotation.Create()
            .ActionCatalog(DarkKnightActions.Catalog)
            .Ui(DarkKnightSettings.Ui)
            .StandalonePanels(debugPanel)
            .AoeTargeting(targeting.Select)
            .Command(DarkKnightCommands.ShirkOtherTank, DarkKnightCommands.SpecShirkOtherTank)
            .Command("mit.party.reprisal", DarkKnightCommands.MitPartyReprisal, DarkKnightCommands.SpecMitPartyReprisal)
            .Command("mit.party.dark_missionary", DarkKnightCommands.MitPartyDarkMissionary, DarkKnightCommands.SpecMitPartyDarkMissionary)
            .Command("mit.self.rampart", DarkKnightCommands.MitSelfRampart, DarkKnightCommands.SpecMitSelfRampart)
            .Command("mit.self.shadow_wall", DarkKnightCommands.MitSelfShadowWall, DarkKnightCommands.SpecMitSelfShadowWall)
            .Command("mit.self.dark_mind", DarkKnightCommands.MitSelfDarkMind, DarkKnightCommands.SpecMitSelfDarkMind)
            .Command("mit.self.oblation", DarkKnightCommands.MitSelfOblation, DarkKnightCommands.SpecMitSelfOblation)
            .Command("mit.self.blackest_night", DarkKnightCommands.MitSelfBlackestNight, DarkKnightCommands.SpecMitSelfBlackestNight)
            .Command("mit.self.living_dead", DarkKnightCommands.MitSelfLivingDead, DarkKnightCommands.SpecMitSelfLivingDead)
            .Command("mit.ally.blackest_night", DarkKnightCommands.MitAllyBlackestNight, DarkKnightCommands.SpecMitAllyBlackestNight)
            .Command("mit.ally.oblation", DarkKnightCommands.MitAllyOblation, DarkKnightCommands.SpecMitAllyOblation)
            .Command("util.anti_kb", DarkKnightCommands.UtilAntiKb, DarkKnightCommands.SpecUtilAntiKb)
            .Command("util.interrupt", DarkKnightCommands.UtilInterrupt, DarkKnightCommands.SpecUtilInterrupt)
            .Command("util.provoke", DarkKnightCommands.UtilProvoke, DarkKnightCommands.SpecUtilProvoke)
            .Mitigation(DarkKnightDefense.Mitigation)
            .TankBusterMitigation(
                (frame, context, request) => DarkKnightDefense.TankBusterMitigation(frame, context, request, _timeline),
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
                monitor.Observe(frame, DarkKnightDebugPanel.Sampler);
                motion.Observe(frame, TargetQuery.TryAttackTarget(frame, out _, out _));
                motionObserved = true;
            })
            .Resolver(ResolverLane.Pull, "darkknight-pull", (frame, context) =>
            {
                var result = TankDungeonEnmity.Pull(frame, context, in DarkKnightPolicy.EnmitySpec);
                monitor.Record(frame.Header.SampledAtMs, ResolverLane.Pull, "drk-pull", in result);
                return result;
            })
            .Resolver(ResolverLane.Always, "darkknight-idle-enmity-ogcd", (frame, context) =>
            {
                var result = TankDungeonEnmity.IdleOgcd(frame, context, in DarkKnightPolicy.EnmitySpec);
                monitor.Record(frame.Header.SampledAtMs, ResolverLane.Always, "drk-idle-enmity", in result);
                return result;
            })
            .Resolver(ResolverLane.Gcd, "darkknight-enmity-gcd", (frame, context) =>
            {
                var result = TankDungeonEnmity.Gcd(frame, context, in DarkKnightPolicy.EnmitySpec);
                monitor.Record(frame.Header.SampledAtMs, ResolverLane.Gcd, "drk-enmity-gcd", in result);
                return result;
            })
            .Resolver(ResolverLane.Gcd, "darkknight-gcd", (frame, context) =>
            {
                var result = policy.Gcd(frame, context, _timeline, out var ruleId, motionObserved ? motion : null);
                monitor.Record(frame.Header.SampledAtMs, ResolverLane.Gcd, ruleId ?? "drk-gcd", in result);
                return result;
            })
            .Resolver(ResolverLane.Ogcd, "darkknight-ogcd", (frame, context) =>
            {
                var result = policy.Ogcd(frame, context, _timeline, out var ruleId, motionObserved ? motion : null);
                monitor.Record(frame.Header.SampledAtMs, ResolverLane.Ogcd, ruleId ?? "drk-ogcd", in result);
                return result;
            });
    }
}
