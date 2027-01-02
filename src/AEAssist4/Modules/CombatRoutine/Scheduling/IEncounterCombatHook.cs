using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 副本专属战斗钩子：将特定副本的防击退/机制覆写逻辑从通用 <see cref="CombatRoutineService"/> 解耦，
/// 避免宿主调度核心直接硬编码首领、地图或技能 ID。
/// </summary>
internal interface IEncounterCombatHook
{
    /// <summary>该钩子适用的副本区域 ID（<see cref="CombatFrameHeader.TerritoryId"/>）。</summary>
    uint TerritoryId { get; }

    /// <summary>在匹配副本内评估是否需要覆写本帧预测击退时刻；返回 <c>true</c> 时应采用 <paramref name="knockbackAtMs"/>。</summary>
    bool TryEvaluateKnockbackOverride(in CombatFrame frame, out long? knockbackAtMs);

    /// <summary>切本、脱战或重置会话时清空钩子内部状态。</summary>
    void Reset();
}
