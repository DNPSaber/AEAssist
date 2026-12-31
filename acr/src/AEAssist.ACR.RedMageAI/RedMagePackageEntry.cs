using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.RedMage;

[assembly: CombatRoutinePackage("AEAssist.ACR.RedMageAI", ContractVersion = CombatRoutineContractVersion.Current)]

namespace AEAssist.ACR.RedMageAI;

/// <summary>赤魔法师 7.58 PvE 轮转、减伤控制与倒计时起手入口。</summary>
public sealed class RedMagePackageEntry : IRoutinePackage, ICombatRoutinePackageHost
{
    private static readonly RotationId RotationId = new("ai.rdm");
    private ICombatRoutineHostAbilities? _host;

    public PackageId PackageId => new("AEAssist.ACR.RedMageAI");

    public IReadOnlyList<RotationInfo> GetRotations() =>
    [
        new(RotationId, "Red Mage", "AEAssist4", [JobId.RedMage],
            MinLevel: RedMageJobFacts.MinLevel, MaxLevel: RedMageJobFacts.MaxLevel)
    ];

    public Rotation CreateRotation(RotationId rotationId)
    {
        if (rotationId != RotationId)
            throw new ArgumentOutOfRangeException(nameof(rotationId));

        var policy = new RedMagePolicy(_host?.Services.Get<ICombatTimeline>());
        var targeting = new RedMageTargeting(policy);
        var debugMonitor = new AcrDebugMonitor<RedMageDebugMetrics>();
        var debugPanel = new RedMageDebugPanel(debugMonitor);
        const string windowKey = "redmage-gcd-window";
        var window = new CasterWindow(policy.Gcd, debugMonitor.Record,
            RedMageGcdRules.IsSupportRule);
        return Rotation.Create()
            .ActionCatalog(RedMageActions.Catalog)
            .Ui(RedMageSettings.Ui)
            .StandalonePanels(debugPanel)
            .Command("mit.party.addle", RedMageCommands.MitPartyAddle, RedMageCommands.SpecAddle)
            .Command("mit.party.magick_barrier", RedMageCommands.MitPartyMagickBarrier, RedMageCommands.SpecMagickBarrier)
            .Command("util.anti_kb", RedMageCommands.UtilAntiKb, RedMageCommands.SpecAntiKb)
            .Plans([RedMageOpener.Build()])
            .AoeTargeting(targeting.Select)
            .Mitigation(RedMageMitigation.Select)
            .OnEnter(_ =>
            {
                policy.Reset();
                debugMonitor.Reset();
            })
            .OnUpdate((frame, context) =>
            {
                policy.Observe(frame, context);
                policy.PublishMobilityLease(frame, context);
                debugMonitor.Observe(frame, RedMageDebugPanel.SampleMetrics);
            })
            .Resolver(ResolverLane.Pull, "redmage-pull-raise", (frame, context) =>
            {
                var result = policy.PullRaise(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Pull, ruleId ?? "rdm-pull-raise", in result);
                return result;
            })
            .Resolver(ResolverLane.Always, "redmage-idle-ogcd", (frame, context) =>
            {
                if (frame.ExecutionWindow is not { CanSubmitOgcd: false, CanSubmitIdleOgcd: true })
                    return ResolverResult.NoDecision;
                var result = policy.IdleOgcd(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Always, ruleId ?? "rdm-idle-ogcd", in result);
                return result;
            })
            .Resolver(ResolverLane.Gcd, windowKey, static (_, _) => ResolverResult.NoDecision)
            .WithCandidates(ResolverLane.Gcd, windowKey, window.BuildCandidates, window.OnAccepted)
            .WithOutlook(window.BuildOutlook)
            .Resolver(ResolverLane.Gcd, "redmage-gcd", (frame, context) =>
            {
                var result = policy.Gcd(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Gcd, ruleId ?? "rdm-gcd", in result);
                return result;
            })
            .Resolver(ResolverLane.Ogcd, "redmage-ogcd", (frame, context) =>
            {
                var result = policy.Ogcd(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Ogcd, ruleId ?? "rdm-ogcd", in result);
                return result;
            });
    }

    public void Start(ICombatRoutineHostAbilities host) => _host = host;

    public void Stop() => _host = null;
}
