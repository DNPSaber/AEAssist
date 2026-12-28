namespace AEAssist4.Jobs;

/// <summary>
/// 职业定义可选的模拟扩展钩子：在通用动作表无法表达的职业机制处介入可用性判定、动作后效果、威力与复唱计算。
/// 未提供钩子的职业不会触发任何额外调用。
/// </summary>
public interface IJobSimulationHooks
{
    /// <summary>检查达到等级要求的动作是否满足职业替换条件。</summary>
    bool AllowActionReplacement(uint actionId, ISimulatedWorldView world) => true;

    /// <summary>
    /// 自定义动作可用性条件判定。
    /// 返回 <c>null</c> 表示不干预、交由通用前提判定；返回 <c>true</c>/<c>false</c> 表示覆写条件结果。
    /// </summary>
    bool? EvaluateCondition(uint actionId, ISimulatedWorldView world) => null;

    /// <summary>动作成功施放并完成通用效果结算后触发，通过 <paramref name="mutator"/> 写入职业专属效果。</summary>
    void ApplyAfterAction(uint actionId, ISimulatedWorldView world, ISimulatedWorldMutator mutator)
    {
    }

    /// <summary>动态调整动作威力；返回 <c>null</c> 表示沿用 <paramref name="basePotency"/>。</summary>
    int? AdjustPotency(uint actionId, int basePotency, ISimulatedWorldView world) => null;

    /// <summary>动态调整动作单次复唱时长（毫秒）；返回 <c>null</c> 表示沿用 <paramref name="baseRecastMs"/>。</summary>
    int? AdjustRecastMs(uint actionId, int baseRecastMs, ISimulatedWorldView world) => null;

    /// <summary>调整已算好通用速度修正的咏唱时间；返回 <c>null</c> 表示沿用原值。</summary>
    long? AdjustCastMs(uint actionId, long castMs, ISimulatedWorldView world) => null;

    /// <summary>是否允许当前时刻触发自然回蓝跳（默认 true；黑魔法师处于星极火/灵极冰等状态时返回 false）。</summary>
    bool AllowPassiveMpRegen(ISimulatedWorldView world) => true;

    /// <summary>判断本次动作命中是否必然暴击（用于需要组合条件或多重状态的职业规则）。</summary>
    bool IsGuaranteedCriticalHit(uint actionId, ISimulatedWorldView world) => false;
}
