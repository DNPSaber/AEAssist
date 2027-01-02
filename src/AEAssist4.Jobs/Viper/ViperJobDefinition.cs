using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Jobs.Viper;

/// <summary>注册蝰蛇剑士（7.58 国服）的模拟事实、客户端量谱与日志探针。</summary>
public sealed class ViperJobDefinition : IJobDefinition
{
    private static readonly JobCombatGuardrails s_guardrails = new()
    {
        ShouldDeferNonUrgentUtilityFromGauge = HasPendingLegacyFollowup,
        HasMandatoryFollowupOgcdGuard = true
    };

    public string Id => "viper";
    public JobId Job => JobId.Viper;
    public JobGaugeKind GaugeKind => JobGaugeKind.Viper;
    /// <summary>职业事实哈希；以编译期常量提交，由 <see cref="ViperJobFacts.ComputeFactsHash"/> 离线对账。</summary>
    public string FactsHash => ViperJobFacts.FactsHash;
    public IJobWorld World { get; } = new ViperJobWorld();
    public IJobClient Client { get; } = new ViperJobClient();
    public JobCombatGuardrails Guardrails => s_guardrails;

    private static bool HasPendingLegacyFollowup(in CombatFrame frame) =>
        frame.JobGauge?.Viper?.SerpentCombo is ViperSerpentCombo.FirstLegacy
            or ViperSerpentCombo.SecondLegacy
            or ViperSerpentCombo.ThirdLegacy
            or ViperSerpentCombo.FourthLegacy;
}
