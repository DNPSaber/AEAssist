using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Jobs.Pictomancer;

/// <summary>注册绘灵法师的模拟事实、客户端量谱与日志探针。</summary>
public sealed class PictomancerJobDefinition : IJobDefinition
{
    public string Id => "pictomancer";
    public JobId Job => JobId.Pictomancer;
    public JobGaugeKind GaugeKind => JobGaugeKind.Pictomancer;
    public string FactsHash { get; } = JobFactsHasher.ComputeHash(
        typeof(PictomancerJobFacts),
        catalog: PictomancerActions.Catalog,
        damageModifiers: PictomancerJobWorld.Modifiers,
        actionsForLevel: PictomancerActionTable.ForLevel);
    public IJobWorld World { get; } = new PictomancerJobWorld();
    public IJobClient Client { get; } = new PictomancerJobClient();
}
