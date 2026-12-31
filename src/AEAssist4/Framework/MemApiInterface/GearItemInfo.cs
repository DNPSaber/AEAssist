namespace AEAssist4.Framework.MemApi;

/// <summary>装备搜索条目。名称取自当前客户端语言，名单按物品编号存储。</summary>
public readonly record struct GearItemInfo(uint ItemId, string Name, uint ItemLevel);
