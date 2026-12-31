namespace AEAssist4.Framework.MemApi;

/// <summary>主背包补货候选。只有物品表允许优质版本时，才可指定优质数量。</summary>
public readonly record struct RestockItemInfo(uint ItemId, string Name, bool CanBeHq);
