using AEAssist4.Mechanics;

namespace AEAssist4.TargetSelector;

/// <summary>
/// 机制优先目标、禁打目标与定向格挡提示的零分配只读访问接口（供选敌器消费多槽机制目标表）。
/// </summary>
public interface IMechanicPriorityTargetSource
{
    /// <summary>Use loaded metadata for older duties whose client flag may have changed.</summary>
    bool IsHighEndDuty(uint territoryId, uint? contentId) => false;

    /// <summary>Only the active encounter stage can supply target rules.</summary>
    DutyEcsBlueprint? GetTargetBlueprint(uint territoryId) => null;

    /// <summary>当前帧激活的优先目标数量（0..16）。</summary>
    int PriorityTargetCount { get; }

    /// <summary>按优先级降序排列的只读优先目标切片（零堆分配）。</summary>
    ReadOnlySpan<PriorityTargetSpec> PriorityTargets { get; }

    /// <summary>读取指定下标的优先目标规约。</summary>
    PriorityTargetSpec GetPriorityTarget(int index);

    /// <summary>优先目标表内容指纹（空表为 0；同内容跨帧保持不变，新增/移除/改权即变化）。</summary>
    ulong PriorityTargetsFingerprint { get; }

    /// <summary>优先目标表结构变更代次（单调递增）。</summary>
    ulong PriorityTargetsGeneration { get; }

    /// <summary>当前帧是否禁止攻击所有敌对目标。</summary>
    bool ForbidAllTargets => false;

    /// <summary>当前帧禁止攻击目标切片（零堆分配）。</summary>
    ReadOnlySpan<PriorityTargetSpec> ForbiddenTargets => default;

    /// <summary>当前帧是否禁止一切行动（如热病/停手期），为 true 时阻断自动切目标。</summary>
    bool SuppressActions => false;

    /// <summary>当前帧是否存在面向/凝视禁区限制。</summary>
    bool ForbiddenDirectionsActive => false;

    /// <summary>当前帧生效的定向格挡/反击护盾提示切片（零堆分配）。</summary>
    ReadOnlySpan<CombatHintSpec> DirectionalParries => default;
}
