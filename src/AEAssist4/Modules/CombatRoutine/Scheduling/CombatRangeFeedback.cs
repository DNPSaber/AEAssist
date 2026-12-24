namespace AEAssist4.CombatRoutine;

/// <summary>动作提交阶段观测到的超距或视线阻挡只读反馈（供战斗内走位与诊断消费，零堆分配）。</summary>
public readonly record struct CombatRangeFeedback(
    ulong TargetObjectId,
    bool IsOutOfRange,
    bool IsLineOfSightBlocked,
    long AtMs)
{
    /// <summary>无射程或视线阻挡的空反馈。</summary>
    public static CombatRangeFeedback None => default;

    /// <summary>当前是否存在有效的超距或视线阻挡反馈。</summary>
    public bool IsBlocked => TargetObjectId != 0 && (IsOutOfRange || IsLineOfSightBlocked);
}
