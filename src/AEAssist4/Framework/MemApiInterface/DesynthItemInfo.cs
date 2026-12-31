namespace AEAssist4.Framework.MemApi;

/// <summary>通过物品表分解条件的装备。普通品质指白装，执行前另行核实背包实物和保护状态。</summary>
public readonly record struct DesynthItemInfo(uint ItemId, string Name, uint ItemLevel, bool Common);
