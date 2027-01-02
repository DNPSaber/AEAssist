namespace AEAssist4.DutyFlow;

/// <summary>当前角色在一个副本中的单件收藏记录，职业组取自物品的 ClassJobCategory。</summary>
public sealed record DutyCollectionItem(uint Id, string Name, uint Group, string GroupName, bool Collected);

/// <summary>限定到一个副本的收藏目标。职业组为零时必须明确勾选至少一件装备。</summary>
public sealed record DutyCollectionGoal
{
    public uint ConditionId { get; init; }
    public uint GroupId { get; init; }
    public uint[] ItemIds { get; init; } = [];

    public bool IsValidFor(uint conditionId) =>
        conditionId != 0 && ConditionId == conditionId && ItemIds != null && (GroupId == 0) == (ItemIds.Length > 0);

    public bool Includes(DutyCollectionItem item) =>
        GroupId != 0 ? item.Group == GroupId : ItemIds?.Contains(item.Id) == true;

    // 目录缩减、目标尚未选择或切换了副本时不可将剩余的子集当作已全部收齐。
    public bool TryProgress(uint conditionId, DutyCollectionItem[] entries, out int collected, out int total)
    {
        collected = total = 0;
        if (!IsValidFor(conditionId) || ItemIds.Length > entries.Length)
            return false;
        foreach (var item in entries)
        {
            if (!Includes(item)) continue;
            total++;
            if (item.Collected) collected++;
        }
        return total > 0 && (GroupId != 0 || total == ItemIds.Length);
    }
}
