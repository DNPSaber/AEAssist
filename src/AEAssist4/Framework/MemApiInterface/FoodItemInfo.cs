namespace AEAssist4.Framework.MemApi;

/// <summary>一种食物的可展示信息，供设置界面列出可选项。</summary>
/// <param name="ItemId">物品编号（Item 表 RowId）。</param>
/// <param name="Name">当前客户端语言的物品名。</param>
/// <param name="ItemLevel">物品品级，越高越新。</param>
public readonly record struct FoodItemInfo(uint ItemId, string Name, uint ItemLevel)
{
    /// <summary>进食获得的经验加成百分比。没有加成或读不到时为 0。</summary>
    public byte ExpBonusPercent { get; init; }
}
