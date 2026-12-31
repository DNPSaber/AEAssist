using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Pictomancer;

[assembly: CombatRoutinePackage("AEAssist.ACR.PictomancerAI", ContractVersion = CombatRoutineContractVersion.Current)]

namespace AEAssist.ACR.PictomancerAI;

/// <summary>绘灵法师 PvE 轮转与倒计时起手入口。</summary>
public sealed class PictomancerPackageEntry : IRoutinePackage, ICombatRoutinePackageHost
{
    private ICombatRoutineHostAbilities? _host;

    public PackageId PackageId => new("AEAssist.ACR.PictomancerAI");

    public IReadOnlyList<RotationInfo> GetRotations() =>
    [
        new(new("ai.pct"), "Pictomancer", "AEAssist4", [JobId.Pictomancer],
            MinLevel: PictomancerJobFacts.MinLevel, MaxLevel: PictomancerJobFacts.MaxLevel)
    ];

    public Rotation CreateRotation(RotationId rotationId)
    {
        if (rotationId.Value != "ai.pct")
            throw new ArgumentOutOfRangeException(nameof(rotationId));

        var policy = new PictomancerPolicy(_host?.Services.Get<ICombatTimeline>());
        var targeting = new PictomancerTargeting(policy);
        var debugMonitor = new AcrDebugMonitor<PictomancerDebugMetrics>();
        var debugPanel = new PictomancerDebugPanel(debugMonitor);
        var motion = new MotionStateTracker();
        var motionObserved = false;
        const string windowKey = "pictomancer-gcd-window";
        var window = new CasterWindow(policy.Gcd, debugMonitor.Record);
        return Rotation.Create()
            .ActionCatalog(PictomancerActions.Catalog)
            .Ui(PictomancerSettings.Ui)
            .StandalonePanels(debugPanel)
            .Command(PictomancerCommands.CommandMitPartyAddle, PictomancerCommands.MitPartyAddle, PictomancerCommands.SpecAddle)
            .Command(PictomancerCommands.CommandMitPartyTemperaGrassa, PictomancerCommands.MitPartyTemperaGrassa, PictomancerCommands.SpecTemperaGrassa)
            .Command(PictomancerCommands.CommandMitSelfTemperaCoat, PictomancerCommands.MitSelfTemperaCoat, PictomancerCommands.SpecTemperaCoat)
            .Command(PictomancerCommands.CommandUtilAntiKb, PictomancerCommands.UtilAntiKb, PictomancerCommands.SpecAntiKb)
            .Plans([PictomancerOpener.Build()])
            .AoeTargeting(targeting.Select)
            .Mitigation(PictomancerMitigation.Select)
            .OnEnter(_ =>
            {
                policy.Reset();
                debugMonitor.Reset();
                motion.Reset();
                motionObserved = false;
            })
            .OnUpdate((frame, _) =>
            {
                policy.Observe(frame);
                debugMonitor.Observe(frame, PictomancerDebugPanel.SampleMetrics);
                motion.Observe(frame, PictomancerPolicy.HasAttackTarget(frame));
                motionObserved = true;
            })
            .Resolver(ResolverLane.Pull, "pictomancer-pull", (frame, context) =>
            {
                var result = policy.PickGcd(frame, out var ruleId, context: context);
                // Pull 只负责自身准备，攻击由常规 GCD 规则按当前量谱选择。
                if (result.Outcome == ResolverOutcome.Execute && result.Intent.Target.Kind != ActionTargetKind.Self)
                    return ResolverResult.NoDecision;
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Pull, ruleId ?? "pct-pull", in result);
                return result;
            })
            .Resolver(ResolverLane.Always, "pictomancer-idle-ogcd", (frame, context) =>
            {
                if (frame.ExecutionWindow is not { CanSubmitOgcd: false, CanSubmitIdleOgcd: true })
                    return ResolverResult.NoDecision;
                var result = policy.IdleOgcd(frame, context, motionObserved ? motion : null, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Always, ruleId ?? "pct-idle-ogcd", in result);
                return result;
            })
            .Resolver(ResolverLane.Gcd, windowKey, static (_, _) => ResolverResult.NoDecision)
            .WithCandidates(ResolverLane.Gcd, windowKey, window.BuildCandidates, window.OnAccepted)
            .WithOutlook(window.BuildOutlook)
            .Resolver(ResolverLane.Gcd, "pictomancer-gcd", (frame, context) =>
            {
                var result = policy.Gcd(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Gcd, ruleId ?? "pct-gcd", in result);
                return result;
            })
            .Resolver(ResolverLane.Ogcd, "pictomancer-ogcd", (frame, context) =>
            {
                var result = policy.Ogcd(frame, context, motionObserved ? motion : null, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Ogcd, ruleId ?? "pct-ogcd", in result);
                return result;
            });
    }

    public void Start(ICombatRoutineHostAbilities host) => _host = host;

    public void Stop() => _host = null;
}
