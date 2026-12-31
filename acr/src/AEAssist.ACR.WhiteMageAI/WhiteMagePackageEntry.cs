using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.WhiteMage;

[assembly: CombatRoutinePackage("AEAssist.ACR.WhiteMageAI", ContractVersion = CombatRoutineContractVersion.Current)]

namespace AEAssist.ACR.WhiteMageAI;

/// <summary>注册同一个适用于等级同步的白魔法师 PvE 循环。</summary>
public sealed class WhiteMagePackageEntry : IRoutinePackage, ICombatRoutinePackageHost
{
    private static readonly RotationId RotationId = new("ai.whm");
    private static readonly Func<ICombatFrame, WhiteMageDebugMetrics> SampleMetrics = WhiteMageDebugPanel.Sample;
    private ICombatRoutineHostAbilities? _host;

    public PackageId PackageId => new("AEAssist.ACR.WhiteMageAI");

    public IReadOnlyList<RotationInfo> GetRotations() =>
        [new(RotationId, "White Mage", "AEAssist4", [JobId.WhiteMage], MinLevel: 1, MaxLevel: 100)];

    public Rotation CreateRotation(RotationId rotationId)
    {
        if (rotationId != RotationId)
            throw new ArgumentOutOfRangeException(nameof(rotationId));

        var policy = new WhiteMagePolicy(_host?.Services.Get<ICombatTimeline>());
        var targeting = new WhiteMageTargeting(policy);
        var monitor = new AcrDebugMonitor<WhiteMageDebugMetrics>(traceCapacity: 24);
        var debugPanel = new WhiteMageDebugPanel(monitor);
        const string windowKey = "white-mage-gcd-window";
        var window = new CasterWindow(policy.ProbeGcd, monitor.Record,
            WhiteMageGcdRules.IsSupportRule);
        return Rotation.Create()
            .ActionCatalog(WhiteMageActions.Catalog)
            .Ui(WhiteMageSettings.Ui)
            .StandalonePanels(debugPanel)
            .AoeTargeting(targeting.Select)
            .Command("mit.party.temperance", WhiteMageCommands.MitPartyTemperance, WhiteMageCommands.SpecTemperance)
            .Command("mit.party.liturgy", WhiteMageCommands.MitPartyLiturgy, WhiteMageCommands.SpecLiturgy)
            .Command("mit.party.plenary", WhiteMageCommands.MitPartyPlenary, WhiteMageCommands.SpecPlenary)
            .Command("mit.ally.benison", WhiteMageCommands.MitAllyBenison, WhiteMageCommands.SpecBenison)
            .Command("mit.ally.aquaveil", WhiteMageCommands.MitAllyAquaveil, WhiteMageCommands.SpecAquaveil)
            .Command("util.anti_kb", WhiteMageCommands.UtilAntiKb, WhiteMageCommands.SpecAntiKb)
            .Mitigation(policy.Healing.Mitigation)
            .OnEnter(_ =>
            {
                policy.Reset();
                monitor.Reset();
            })
            .OnUpdate((frame, _) =>
            {
                policy.ObserveFrame(frame);
                monitor.Observe(frame, SampleMetrics);
            })
            .Resolver(ResolverLane.Always, "white-mage-caress", WhiteMageHealing.FollowTemperance)
            .Resolver(ResolverLane.Gcd, windowKey, static (_, _) => ResolverResult.NoDecision)
            .WithCandidates(ResolverLane.Gcd, windowKey, window.BuildCandidates, window.OnAccepted)
            .WithOutlook(window.BuildOutlook)
            .Resolver(ResolverLane.Gcd, "white-mage-gcd", (frame, context) =>
            {
                var result = policy.Gcd(frame, context, out var ruleId);
                monitor.Record(frame.Header.SampledAtMs, ResolverLane.Gcd, ruleId ?? "whm-gcd", in result);
                return result;
            })
            .Resolver(ResolverLane.Ogcd, "white-mage-ogcd", (frame, context) =>
            {
                var result = policy.Ogcd(frame, context, out var ruleId);
                monitor.Record(frame.Header.SampledAtMs, ResolverLane.Ogcd, ruleId ?? "whm-ogcd", in result);
                return result;
            });
    }

    public void Start(ICombatRoutineHostAbilities host) => _host = host;

    public void Stop() => _host = null;
}
