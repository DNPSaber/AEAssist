using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Summoner;

[assembly: CombatRoutinePackage("AEAssist.ACR.SummonerAI", ContractVersion = CombatRoutineContractVersion.Current)]

namespace AEAssist.ACR.SummonerAI;

/// <summary>召唤师 PvE 轮转、倒计时起手、减伤与统一控制命令入口。</summary>
public sealed class SummonerPackageEntry : IRoutinePackage, ICombatRoutinePackageHost
{
    private static readonly RotationId RotationId = new("ai.smn");
    private ICombatRoutineHostAbilities? _host;

    public PackageId PackageId => new("AEAssist.ACR.SummonerAI");

    public IReadOnlyList<RotationInfo> GetRotations() =>
    [
        new(RotationId, "Summoner", "AEAssist4", [JobId.Summoner],
            MinLevel: SummonerJobFacts.MinLevel, MaxLevel: SummonerJobFacts.MaxLevel)
    ];

    public Rotation CreateRotation(RotationId rotationId)
    {
        if (rotationId != RotationId)
            throw new ArgumentOutOfRangeException(nameof(rotationId));

        var policy = new SummonerPolicy(_host?.Services.Get<ICombatTimeline>());
        var targeting = new SummonerTargeting(policy);
        var debugMonitor = new AcrDebugMonitor<SummonerDebugMetrics>();
        var debugPanel = new SummonerDebugPanel(debugMonitor);
        const string windowKey = "summoner-gcd-window";
        var window = new CasterWindow(policy.Gcd, debugMonitor.Record);
        return Rotation.Create()
            .ActionCatalog(SummonerActions.Catalog)
            .Ui(SummonerSettings.Ui)
            .StandalonePanels(debugPanel)
            .Command("mit.party.addle", SummonerCommands.MitPartyAddle, SummonerCommands.SpecAddle)
            .Command("mit.self.radiant_aegis", SummonerCommands.MitSelfRadiantAegis, SummonerCommands.SpecRadiantAegis)
            .Command("util.anti_kb", SummonerCommands.UtilAntiKb, SummonerCommands.SpecSurecast)
            .Plans([SummonerOpener.Build()])
            .AoeTargeting(targeting.Select)
            .Mitigation(SummonerMitigation.Select)
            .OnEnter(_ =>
            {
                policy.Reset();
                debugMonitor.Reset();
            })
            .OnUpdate((frame, context) =>
            {
                policy.Observe(frame);
                policy.PublishMobilityLease(frame, context);
                debugMonitor.Observe(frame, SummonerDebugPanel.SampleMetrics);
            })
            .Resolver(ResolverLane.Pull, "summoner-pull", (frame, context) =>
            {
                var result = policy.PickGcd(frame, out var ruleId, context: context);
                // Pull 只负责自身准备，攻击由常规 GCD 规则按当前量谱选择。
                if (result.Outcome == ResolverOutcome.Execute && result.Intent.Target.Kind != ActionTargetKind.Self)
                    return ResolverResult.NoDecision;
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Pull, ruleId ?? "smn-pull", in result);
                return result;
            })
            .Resolver(ResolverLane.Always, "summoner-idle-ogcd", (frame, context) =>
            {
                if (frame.ExecutionWindow is not { CanSubmitOgcd: false, CanSubmitIdleOgcd: true })
                    return ResolverResult.NoDecision;
                var result = policy.IdleOgcd(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Always, ruleId ?? "smn-idle-ogcd", in result);
                return result;
            })
            .Resolver(ResolverLane.Gcd, windowKey, static (_, _) => ResolverResult.NoDecision)
            .WithCandidates(ResolverLane.Gcd, windowKey, window.BuildCandidates, window.OnAccepted)
            .WithOutlook(window.BuildOutlook)
            .Resolver(ResolverLane.Gcd, "summoner-gcd", (frame, context) =>
            {
                var result = policy.Gcd(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Gcd, ruleId ?? "smn-gcd", in result);
                return result;
            })
            .Resolver(ResolverLane.Ogcd, "summoner-ogcd", (frame, context) =>
            {
                var result = policy.Ogcd(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Ogcd, ruleId ?? "smn-ogcd", in result);
                return result;
            });
    }

    public void Start(ICombatRoutineHostAbilities host) => _host = host;

    public void Stop() => _host = null;
}
