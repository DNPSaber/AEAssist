namespace AEAssist4.Jobs;

/// <summary>模拟世界的只读视图：供职业模拟钩子在条件、威力、复唱与后处理阶段查询当前战斗态。</summary>
public interface ISimulatedWorldView
{
    /// <summary>当前模拟时钟读数（毫秒）。</summary>
    long NowMs { get; }

    /// <summary>玩家当前有效等级（等级同步时为同步等级）。</summary>
    byte PlayerLevel { get; }

    /// <summary>玩家当前魔力值（MP）。</summary>
    uint PlayerMp => 10_000;

    /// <summary>当前是否处于战斗中。</summary>
    bool InCombat { get; }

    /// <summary>当前在场存活且可选中的敌对目标数量。</summary>
    int TargetCount { get; }

    /// <summary>判断玩家身上是否存在由自身施加的指定状态。</summary>
    bool HasPlayerStatus(uint statusId);

    /// <summary>读取玩家身上由自身施加的指定状态层数；不存在返回 0。</summary>
    int PlayerStatusStacks(uint statusId);

    /// <summary>读取玩家身上由自身施加的指定状态剩余毫秒；不存在返回 0。</summary>
    long PlayerStatusRemainingMs(uint statusId);

    /// <summary>判断当前目标身上是否存在由玩家施加的指定状态。</summary>
    bool HasTargetStatus(uint statusId);

    /// <summary>读取当前目标身上由玩家施加的指定状态剩余毫秒；不存在返回 0。</summary>
    long TargetStatusRemainingMs(uint statusId);

    /// <summary>当前未过期的上一段连击动作 id；无连击或已过期返回 0。</summary>
    uint LastComboActionId { get; }

    /// <summary>按内置枚举读取当前量谱字段值。</summary>
    bool TryReadGaugeField(SimulatedGaugeFieldId field, out int value);

    /// <summary>按自定义槽位读取职业定义自管量谱字段值。</summary>
    bool TryReadCustomGaugeField(byte slot, out int value);

    /// <summary>最近一次已结算动作是否至少产生了一次暴击命中。</summary>
    bool LastActionDealtCriticalHit => false;

    /// <summary>最近一次已结算动作在结算前是否命中了连击（供 <c>BreaksCombo</c> 终结技在后处理中读取）。</summary>
    bool LastActionMatchedCombo => false;
}
