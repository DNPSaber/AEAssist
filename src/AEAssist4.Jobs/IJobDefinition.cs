using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Jobs;

/// <summary>一个职业的身份、事实指纹与模拟和真机读取接口。</summary>
public interface IJobDefinition
{
    /// <summary>稳定的职业标识。</summary>
    string Id { get; }

    /// <summary>游戏职业。</summary>
    JobId Job { get; }

    /// <summary>对应的量谱类型。</summary>
    JobGaugeKind GaugeKind { get; }

    /// <summary>职业事实的哈希。</summary>
    string FactsHash { get; }

    /// <summary>模拟世界里这个职业的动作/规则表（纯数据）。</summary>
    IJobWorld World { get; }

    /// <summary>真机侧的量谱读数与调试面。</summary>
    IJobClient Client { get; }

    /// <summary>宿主护栏与接敌距离等职业级静态规则。</summary>
    JobCombatGuardrails Guardrails => JobCombatGuardrails.Default;
}
