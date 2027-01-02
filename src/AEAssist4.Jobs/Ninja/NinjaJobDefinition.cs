using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Jobs.Ninja;

/// <summary>忍者职业定义注册与按等级模拟事实的指纹。</summary>
public sealed class NinjaJobDefinition : IJobDefinition
{
    private static readonly uint[] s_disruptiveStatusIds = [NinjaJobFacts.MudraStatus];
    private static readonly JobCombatGuardrails s_guardrails = new()
    {
        DisruptiveStatusIds = s_disruptiveStatusIds
    };

    public string Id => "ninja";
    public JobId Job => JobId.Ninja;
    public JobGaugeKind GaugeKind => JobGaugeKind.Ninja;
    /// <summary>职业事实哈希；以编译期常量提交，由 <see cref="NinjaJobFacts.ComputeFactsHash"/> 离线对账。</summary>
    public string FactsHash => NinjaJobFacts.FactsHash;
    public IJobWorld World { get; } = new NinjaJobWorld();
    public IJobClient Client { get; } = new NinjaJobClient();
    public JobCombatGuardrails Guardrails => s_guardrails;
}
