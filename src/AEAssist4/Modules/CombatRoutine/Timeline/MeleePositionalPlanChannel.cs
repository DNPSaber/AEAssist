using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 近战职业 ACR 向宿主发布 4 步前瞻身位计划的零分配单线程叶节点通道（无构造依赖，避免宿主 DI 循环依赖）。
/// </summary>
[Service(typeof(IMeleePositionalPlanChannel))]
public sealed class MeleePositionalPlanChannel : IMeleePositionalPlanChannel
{
    private MeleePositionalPlan _current;

    /// <inheritdoc />
    public MeleePositionalPlan Current => _current;

    /// <inheritdoc />
    public void Publish(in MeleePositionalPlan plan) => _current = plan;

    /// <inheritdoc />
    public void Clear() => _current = MeleePositionalPlan.None;
}
