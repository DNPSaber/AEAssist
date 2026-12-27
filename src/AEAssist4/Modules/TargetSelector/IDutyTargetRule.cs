using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.TargetSelector;

// 通过 [Service(typeof(IDutyTargetRule))] 注册的地图规则。
internal interface IDutyTargetRule
{
    IReadOnlyCollection<uint> TerritoryIds { get; }

    /// <summary>界面展示用的副本规则元数据；内置副本规则均须提供，测试桩可省略。</summary>
    DutyTargetRuleInfo? Info => null;

    /// <summary>识别允许脱离敌对标志与敌对列表参与筛选的副本机制目标。</summary>
    bool IsMechanicTarget(in CombatFrame frame, in EntitySnapshot candidate) => false;

    /// <summary>Restrict a locked target switch to this mechanic DataId. Zero keeps the lock.</summary>
    uint GetLockedTargetReplacementDataId(in CombatFrame frame) => 0u;

    /// <summary>返回当前机制要求唯一考虑的目标 ID。该目标暂时不可选时继续等待；null 表示常规选敌。</summary>
    ulong? GetExclusiveTarget(in CombatFrame frame) => null;

    /// <summary>返回 null 排除、0 无偏好、正数优先、负数降序。只读当前帧，不能持有帧缓冲。</summary>
    int? GetPriority(in CombatFrame frame, in EntitySnapshot candidate);

    /// <summary>是否仅对该特定候选实体放行通用 StatusDamageGate（替代整图禁用）。</summary>
    bool BypassStatusDamageGate(in CombatFrame frame, in EntitySnapshot candidate) => false;
}
