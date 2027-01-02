namespace AEAssist4.DutyFlow;

/// <summary>两个来源同时可用时的偏好。旧方案保留 GlamourLog 的收藏口径。</summary>
public enum DutyCollectionProvider : byte { GlamourLog, CrossSort }

/// <summary>主背包物品目标。物品和数量都有效时才参加判定。</summary>
public sealed record DutyStopItem
{
    public uint ItemId { get; set; }
    public int Quantity { get; set; } = 1;
}

public sealed partial class DutyLoopOptions
{
    public bool StopEnabled { get; set; } = true;
    public int StopLevel { get; set; }
    public int StopItemLevel { get; set; }
    /// <summary>剩余空格小于等于此值时正常结束。-1 关闭，0 表示背包已满。</summary>
    public int StopFreeSlots { get; set; } = -1;
    public bool StopNoRestedXp { get; set; }
    public bool StopCollectionComplete { get; set; }
    public DutyCollectionProvider CollectionProvider { get; set; }
    /// <summary>未设置时沿用整本收齐的旧规则。</summary>
    public DutyCollectionGoal? CollectionGoal { get; set; }
    public uint[] StopBlueSpells { get; set; } = [];
    public bool StopBlueSpellsAll { get; set; }
    public List<DutyStopItem> StopItems { get; set; } = [];
    public bool StopItemsAll { get; set; }

    // 旧版单物品配置。首次迁移后只写列表，避免用户清空列表时旧目标再次生效。
    public uint StopItemId { get; set; }
    public int StopItemQuantity { get; set; }

    private void MigrateStopItem()
    {
        StopItems ??= [];
        if (StopItems.Count == 0 && (StopItemId != 0 || StopItemQuantity != 0))
            StopItems.Add(new DutyStopItem { ItemId = StopItemId, Quantity = StopItemQuantity });
        StopItemId = 0;
        StopItemQuantity = 0;
    }

    private void NormalizeStops()
    {
        StopLevel = Math.Clamp(StopLevel, 0, 100);
        StopItemLevel = Math.Clamp(StopItemLevel, 0, 9999);
        StopFreeSlots = Math.Clamp(StopFreeSlots, -1, 139);
        if (!Enum.IsDefined(CollectionProvider)) CollectionProvider = DutyCollectionProvider.GlamourLog;
        MigrateStopItem();
        StopItems.RemoveAll(item => item == null);
        foreach (var item in StopItems) item.Quantity = Math.Clamp(item.Quantity, 0, 999999);
        StopBlueSpells = StopBlueSpells?.Where(id => id is > 0 and <= 255).Distinct().ToArray() ?? [];
    }

    /// <summary>各条件之间取任一。未知值不能覆盖已满足的条件，也不能被当作未满足直接排本。</summary>
    internal bool? ReachedGoal(in DutyCycleContext ctx, IDutyLoopPort? port, uint conditionId)
    {
        if (!StopEnabled) return false;
        if (StopLevel > 0 && ctx.PlayerLevel >= StopLevel || StopItemLevel > 0 && ctx.PlayerItemLevel >= StopItemLevel)
            return true;
        var unknown = StopLevel > 0 && ctx.PlayerLevel == 0 || StopItemLevel > 0 && ctx.PlayerItemLevel <= 0;
        if (StopFreeSlots >= 0)
        {
            if (port == null || !port.TryRead(out var snapshot) || snapshot.FreeSlots is < 0 or > 140) unknown = true;
            else if (snapshot.FreeSlots <= StopFreeSlots) return true;
        }
        if (StopNoRestedXp)
        {
            if (port == null || !port.TryReadRested(out var rested)) unknown = true;
            else if (!rested) return true;
        }
        var items = ItemsReached(port);
        if (items == true) return true;
        var spells = SpellsReached(port);
        if (spells == true) return true;
        if (StopCollectionComplete && conditionId != 0)
        {
            if (CollectionGoal is { } goal)
            {
                if (!goal.IsValidFor(conditionId) || port == null || !port.TryCollectionItems(conditionId, out var entries)
                    || !goal.TryProgress(conditionId, entries, out var collected, out var total)) unknown = true;
                else if (collected == total) return true;
            }
            else if (port == null || !port.TryCollectionComplete(conditionId, CollectionProvider, out var complete)) unknown = true;
            else if (complete) return true;
        }
        return unknown || items == null || spells == null ? null : false;
    }

    private bool? ItemsReached(IDutyLoopPort? port)
    {
        // 未经设置页和 Normalize 的旧运行方案仍保留原单项判定。
        if (StopItems is not { Count: > 0 })
        {
            if (StopItemId == 0 || StopItemQuantity <= 0) return false;
            return port != null && port.TryCount(StopItemId, out var count) ? count >= StopItemQuantity : null;
        }
        var any = false;
        var unknown = false;
        foreach (var item in StopItems)
        {
            if (item is not { ItemId: > 0, Quantity: > 0 }) continue;
            any = true;
            if (port == null || !port.TryCount(item.ItemId, out var count) || count < 0) unknown = true;
            else if ((count >= item.Quantity) != StopItemsAll) return !StopItemsAll;
        }
        return unknown ? null : any && StopItemsAll;
    }

    private bool? SpellsReached(IDutyLoopPort? port)
    {
        if (StopBlueSpells is not { Length: > 0 }) return false;
        var any = false;
        var unknown = false;
        foreach (var number in StopBlueSpells)
        {
            if (number is 0 or > 255) continue;
            any = true;
            if (port == null || !port.TryBlueSpell((int)number, out var learned)) unknown = true;
            else if (learned != StopBlueSpellsAll) return !StopBlueSpellsAll;
        }
        return unknown ? null : any && StopBlueSpellsAll;
    }
}
