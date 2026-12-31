using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Framework.MemApi;
// 游戏数据（技能/物品名）MemApi 接口。

public interface IMemApiData
{
    /// <summary>获取技能名称 (来自 Lumina 数据表)</summary>
    string? GetActionName(uint actionId);

    /// <summary>获取职业的基础职业；没有转职前形态时为职业本身，读不到时为 null。</summary>
    JobId? GetBaseJob(JobId job) => null;

    /// <summary>查询动作明确标注的物理或魔法类型。其它类型与未知值返回 null。</summary>
    ActionDamageType? GetActionDamageType(uint actionId) => null;

    /// <summary>获取状态类别（1 为强化、2 为弱化），读不到时返回 null。</summary>
    byte? GetStatusCategory(uint statusId) => null;

    /// <summary>获取游戏状态名称，来源未提供时返回 null。</summary>
    string? GetStatusName(uint statusId) => null;

    /// <summary>读取状态是否可驱散，来源未提供时返回 null。</summary>
    bool? GetStatusCanDispel(uint statusId) => null;

    /// <summary>列出状态表里带名称的全部状态（客户端当前语言），供按说明文本推断机制规则；来源未提供时返回空表。</summary>
    IReadOnlyList<StatusTextInfo> GetStatusTexts() => [];

    /// <summary>按战斗 NPC 的 BaseId 和 NameId 查询精英狩猎表，来源未提供时返回 null。</summary>
    bool? IsHuntMark(uint baseId, uint nameId) => null;

    /// <summary>按战斗 NPC 的 BaseId 查询是否为无身位全向单位（BNpcBase.IsOmnidirectional），来源未提供时返回 null。</summary>
    bool? IsOmnidirectional(uint baseId) => null;

    /// <summary>按战斗 NPC 的 BNpcName 行 ID 查询名称，来源未提供时返回 null。</summary>
    string? GetBnpcName(uint bnpcNameId) => null;

    /// <summary>读取技能名、客户端 tooltip 的说明原文，以及说明的宏表示。
    /// 威力只写在说明里（`Action` 表没有威力列），所以这是取威力的唯一数据源；
    /// 中文说明里的数字常常是 SeString 参数，`ToString()` 会留下空位，`ToMacroString()` 保留占位结构。
    /// 技能表里没有这一行时返回 <c>false</c>，三个输出参数为空串。</summary>
    bool TryGetActionText(uint actionId, out string name, out string description, out string macro);

    /// <summary>获取物品名称 (来自 Lumina 数据表)</summary>
    string? GetItemName(uint itemId);

    /// <summary>按品级降序列出有名称的装备，供设置界面搜索。物品表不可读时返回空列表。</summary>
    IReadOnlyList<GearItemInfo> GetGearItems() => [];

    /// <summary>按品级降序列出符合分解条件的装备，不要求当前持有。</summary>
    IReadOnlyList<DesynthItemInfo> GetDesynthItems() => [];

    /// <summary>核实已选装备是否仍符合物品表分解条件。</summary>
    DesynthItemInfo? GetDesynthItem(uint itemId)
    {
        var items = GetDesynthItems();
        for (var i = 0; i < items.Count; i++)
            if (items[i].ItemId == itemId)
                return items[i];
        return null;
    }

    /// <summary>列出主背包补货候选，过滤货币等非背包物品。</summary>
    IReadOnlyList<RestockItemInfo> GetRestockItems() => [];

    /// <summary>按物品编号查询补货条目及可用品质。</summary>
    RestockItemInfo? GetRestockItem(uint itemId)
    {
        var items = GetRestockItems();
        for (var i = 0; i < items.Count; i++)
            if (items[i].ItemId == itemId)
                return items[i];
        return null;
    }

    /// <summary>列出全部爆发药，按物品品级降序（新的在前）。供宿主设置界面按属性展示可选药水。
    /// 判定依据是物品表自己的字段（FilterGroup / ItemAction / ItemFood），不是硬编码 id 清单。</summary>
    IReadOnlyList<PotionItemInfo> GetPotionItems();

    /// <summary>按物品 ID 查询单个爆发药条目（单行索引查询，避免整表扫描）；非爆发药或物品表不可用时返回 <c>null</c>。</summary>
    PotionItemInfo? TryGetPotionItem(uint itemId)
    {
        if (itemId == 0)
            return null;
        var potions = GetPotionItems();
        for (var i = 0; i < potions.Count; i++)
        {
            if (potions[i].ItemId == itemId)
                return potions[i];
        }
        return null;
    }

    /// <summary>列出全部食物，按物品品级降序；来源未提供时返回空表。</summary>
    IReadOnlyList<FoodItemInfo> GetFoodItems() => [];

    /// <summary>按物品 ID 查询单个食物条目（单行索引查询，避免整表扫描）；非食物或物品表不可用时返回 <c>null</c>。</summary>
    FoodItemInfo? TryGetFoodItem(uint itemId)
    {
        if (itemId == 0)
            return null;
        var foods = GetFoodItems();
        for (var i = 0; i < foods.Count; i++)
        {
            if (foods[i].ItemId == itemId)
                return foods[i];
        }
        return null;
    }

    /// <summary>列出指定职业在 PvE 中可用的玩家技能（含职业技能与对应职能技能）。</summary>
    IReadOnlyList<JobActionInfo> GetJobActions(JobId job) => [];

    /// <summary>读取指定动作的目标兼容性与冷却组类型信息，未找到时返回 null。</summary>
    ActionTargetInfo? GetActionTargetInfo(uint actionId) => null;

    /// <summary>按 <c>ContentFinderConditionId</c> 读取本地化副本名称，来源未提供时返回 null。</summary>
    string? GetContentFinderConditionName(uint contentFinderConditionId) => null;

    /// <summary>按 <c>TerritoryId</c> 读取本地化副本名称，来源未提供时返回 null。</summary>
    string? GetTerritoryDutyName(uint territoryId) => null;

    /// <summary>按 <c>TerritoryId</c> 查询资料片版本编号（<c>TerritoryType.ExVersion.RowId</c>），来源未提供时返回 null。</summary>
    byte? GetTerritoryExVersion(uint territoryId) => null;

    /// <summary>按资料片版本编号查询本地化资料片名称（<c>ExVersion.Name</c>），来源未提供时返回 null。</summary>
    string? GetExVersionName(byte exVersion) => null;

    /// <summary>列出 Lumina <c>DawnContent</c> 收录的支持副本摘要；来源未提供时返回空表。</summary>
    IReadOnlyList<DawnDutyInfo> GetDawnSupportedDuties() => [];

    /// <summary>读取动作的几何形状与范围参数（Lumina <c>Action</c> 的 <c>CastType</c>/<c>EffectRange</c>/<c>XAxisModifier</c>）；未找到时返回 false。</summary>
    bool TryGetActionGeometry(uint actionId, out ActionGeometryInfo info)
    {
        info = default;
        return false;
    }
}

/// <summary>职业可用技能摘要（供自定义热键技能选择器使用）。</summary>
public readonly record struct JobActionInfo(
    uint ActionId,
    string Name,
    uint IconId,
    byte ClassJobLevel,
    bool IsRoleAction,
    bool IsGcd,
    bool TargetArea,
    bool CanTargetSelf,
    bool CanTargetHostile,
    bool CanTargetParty,
    bool CanTargetAlly,
    bool CanTargetDead);

/// <summary>状态表的一行文本摘要：状态 id、名称、说明原文与图标 id。</summary>
public readonly record struct StatusTextInfo(uint StatusId, string Name, string Description, uint Icon);

/// <summary>动作的目标兼容性与 GCD 判定摘要。</summary>
public readonly record struct ActionTargetInfo(
    bool IsGcd,
    bool TargetArea,
    bool CanTargetSelf,
    bool CanTargetHostile,
    bool CanTargetParty,
    bool CanTargetAlly,
    bool CanTargetDead);

/// <summary>Lumina <c>DawnContent</c> 收录的副本基础摘要（具体入口支持位以流程文档为准）。</summary>
public readonly record struct DawnDutyInfo(
    uint ContentFinderConditionId,
    uint TerritoryId,
    string Name,
    byte MinLevel);

/// <summary>动作的几何形状与范围参数（来自 Lumina <c>Action</c> 与 <c>Omen</c> 表）。</summary>
public readonly record struct ActionGeometryInfo(
    byte CastType,
    byte EffectRange,
    byte XAxisModifier,
    sbyte Range = 0,
    bool TargetArea = false,
    ushort OmenId = 0,
    float ConeHalfAngleRad = 0f,
    float DonutInnerRatio = 0f,
    bool IsBidirectionalRect = false,
    bool HasOmenPath = false,
    uint VfxId = 0,
    bool IsAutoGaze = false);

// 用于判断仅能抵御某种伤害的技能能否生效。
public enum ActionDamageType : byte
{
    Physical,
    Magical
}
