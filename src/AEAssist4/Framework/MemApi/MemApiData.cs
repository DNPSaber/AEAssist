using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Mechanics;
using Dalamud.Plugin.Services;
using Lumina.Excel;
using Lumina.Excel.Exceptions;
using Lumina.Excel.Sheets;

namespace AEAssist4.Framework.MemApi;

// 游戏数据（技能/物品名）MemApi 适配器。
[Service(typeof(IMemApiData))]
internal sealed class MemApiData : IMemApiData
{
    // 爆发药判定用的字面量，含义来自游戏物品表结构本身：
    //   ItemAction.Data[0] == 49 表示"这是进食/吃药类动作"
    //   ItemAction.Data[1] 指向 ItemFood 行
    //   ItemAction.Data[2] ∈ {15, 30} 是用药场景
    private const uint ConsumableActionType = 49;
    private const int FoodRowIndex = 1;
    // 矿泉水、低地葡萄等能提供经验加成的物品归在“食材”下。
    private const uint FoodStatusId = 48;
    private const uint IngredientUiCategoryId = 45;
    private const uint MealUiCategoryId = 46;

    private readonly IDataManager _dataManager;
    private readonly Dictionary<uint, bool> _omnidirectionalByBaseId = new(64);
    private readonly Dictionary<JobId, IReadOnlyList<JobActionInfo>> _jobActionsByJob = new();
    private readonly Dictionary<uint, ActionTargetInfo?> _actionTargetInfoCache = new();
    private readonly Dictionary<uint, ActionGeometryInfo?> _actionGeometryCache = new();
    private readonly Dictionary<ushort, OmenGeometryInfo> _omenGeometryCache = new();
    private readonly Dictionary<uint, string?> _cfcNameCache = new();
    private readonly Dictionary<uint, string?> _territoryDutyNameCache = new();
    private readonly Dictionary<uint, byte?> _territoryExVersionCache = new();
    private readonly Dictionary<byte, string?> _exVersionNameCache = new();
    private readonly Dictionary<uint, string?> _actionNameCache = new();
    private readonly Dictionary<uint, string?> _statusNameCache = new();
    private readonly Dictionary<uint, string?> _itemNameCache = new();
    private readonly Dictionary<uint, PotionItemInfo?> _potionItemByIdCache = new();
    private readonly Dictionary<uint, FoodItemInfo?> _foodItemByIdCache = new();
    private IReadOnlyList<PotionItemInfo>? _potionItems;
    private IReadOnlyList<FoodItemInfo>? _foodItems;
    private IReadOnlyList<GearItemInfo>? _gearItems;
    private IReadOnlyList<DesynthItemInfo>? _desynthItems;
    private IReadOnlyList<RestockItemInfo>? _restockItems;
    private readonly Dictionary<uint, DesynthItemInfo?> _desynthById = new();
    private readonly Dictionary<uint, RestockItemInfo?> _restockById = new();
    private IReadOnlyList<StatusTextInfo>? _statusTexts;
    private IReadOnlyList<DawnDutyInfo>? _dawnSupportedDuties;
    private HashSet<(uint BaseId, uint NameId)>? _huntMarks;
    private bool _huntMarksLoaded;

    public MemApiData(IDataManager dataManager)
    {
        _dataManager = dataManager;
    }

    public string? GetActionName(uint actionId)
    {
        if (_actionNameCache.TryGetValue(actionId, out var cached))
            return cached;
        if (_dataManager.GetExcelSheet<global::Lumina.Excel.Sheets.Action>() is not { } sheet)
            return null;
        var name = sheet.TryGetRow(actionId, out var row) ? row.Name.ToString() : null;
        _actionNameCache[actionId] = name;
        return name;
    }

    public JobId? GetBaseJob(JobId job)
    {
        if (_dataManager.GetExcelSheet<ClassJob>() is not { } sheet
            || !sheet.TryGetRow((uint)job, out var row))
            return null;

        var parent = row.ClassJobParent.RowId;
        if (parent == 0)
            return job;
        return Enum.IsDefined((JobId)parent) ? (JobId)parent : job;
    }

    public ActionDamageType? GetActionDamageType(uint actionId)
    {
        if (_dataManager.GetExcelSheet<global::Lumina.Excel.Sheets.Action>() is not { } sheet
            || !sheet.TryGetRow(actionId, out var row))
            return null;
        // AttackType 表中斩、突、打、射为物理，魔法单列。吐息、音波及无分类动作不推断。
        return row.AttackType.RowId switch
        {
            >= 1 and <= 4 => ActionDamageType.Physical,
            5 => ActionDamageType.Magical,
            _ => null
        };
    }

    public string? GetStatusName(uint statusId)
    {
        if (_statusNameCache.TryGetValue(statusId, out var cached))
            return cached;
        if (_dataManager.GetExcelSheet<Status>() is not { } sheet)
            return null;
        var name = sheet.TryGetRow(statusId, out var row) ? row.Name.ToString() : null;
        _statusNameCache[statusId] = name;
        return name;
    }

    public byte? GetStatusCategory(uint statusId) =>
        _dataManager.GetExcelSheet<Status>() is { } sheet && sheet.TryGetRow(statusId, out var row)
            ? row.StatusCategory : null;

    public bool? GetStatusCanDispel(uint statusId) =>
        _dataManager.GetExcelSheet<Status>() is { } sheet && sheet.TryGetRow(statusId, out var row)
            ? row.CanDispel : null;

    // 状态说明只在这里读一次：目标选择器据此推断「未持有某状态则免伤」之类的通用限制。
    public IReadOnlyList<StatusTextInfo> GetStatusTexts()
    {
        if (_statusTexts is not null)
            return _statusTexts;
        if (_dataManager.GameData?.GetExcelSheet<Status>() is not { } sheet)
            return [];

        var list = new List<StatusTextInfo>(sheet.Count);
        foreach (var row in sheet)
        {
            var name = row.Name.ToString();
            if (name.Length == 0)
                continue;
            list.Add(new StatusTextInfo(row.RowId, name, row.Description.ToString(), row.Icon));
        }
        _statusTexts = list;
        return list;
    }

    public bool? IsHuntMark(uint baseId, uint nameId)
    {
        if (!_huntMarksLoaded)
        {
            // 直接走 Lumina 的可空入口，表缺失或列版本不匹配时仍能发布战斗帧（不固化失败结果）。
            if (_dataManager.GameData?.GetExcelSheet<NotoriousMonster>() is { } sheet)
            {
                var marks = new HashSet<(uint, uint)>();
                // 同时匹配两列，避免同名怪或复用同一个 BaseId 的普通怪触发狩猎。
                foreach (var row in sheet)
                    if (row is { Rank: >= 1 and <= 3, BNpcBase.RowId: > 0, BNpcName.RowId: > 0 })
                        marks.Add((row.BNpcBase.RowId, row.BNpcName.RowId));
                _huntMarks = marks;
                _huntMarksLoaded = true;
            }
        }
        return _huntMarks?.Contains((baseId, nameId));
    }

    public bool? IsOmnidirectional(uint baseId)
    {
        if (baseId == 0)
            return null;
        if (_omnidirectionalByBaseId.TryGetValue(baseId, out var cached))
            return cached;
        if (_dataManager.GameData?.GetExcelSheet<BNpcBase>() is not { } sheet)
            return null;
        var value = sheet.TryGetRow(baseId, out var row) && row.IsOmnidirectional;
        _omnidirectionalByBaseId[baseId] = value;
        return value;
    }

    public string? GetBnpcName(uint bnpcNameId)
    {
        if (bnpcNameId == 0 || _dataManager.GameData?.GetExcelSheet<BNpcName>() is not { } sheet)
            return null;
        return sheet.TryGetRow(bnpcNameId, out var row) ? row.Singular.ToString() : null;
    }

    public bool TryGetActionText(uint actionId, out string name, out string description, out string macro)
    {
        name = string.Empty;
        description = string.Empty;
        macro = string.Empty;
        if (_dataManager.GetExcelSheet<global::Lumina.Excel.Sheets.Action>() is not { } sheet
            || !sheet.TryGetRow(actionId, out var row))
            return false;

        name = row.Name.ToString();
        // 说明在 ActionTransient 里；查不到说明不是"没有这个技能"，名字仍然返回。
        if (_dataManager.GetExcelSheet<ActionTransient>() is { } transient && transient.TryGetRow(actionId, out var text))
        {
            description = text.Description.ToString();
            macro = text.Description.ToMacroString();
        }
        return true;
    }

    public string? GetItemName(uint itemId)
    {
        if (_itemNameCache.TryGetValue(itemId, out var cached))
            return cached;
        if (_dataManager.GetExcelSheet<Item>() is not { } sheet)
            return null;
        var name = sheet.TryGetRow(itemId, out var row) ? row.Name.ToString() : null;
        _itemNameCache[itemId] = name;
        return name;
    }

    public IReadOnlyList<GearItemInfo> GetGearItems()
    {
        if (_gearItems is not null)
            return _gearItems;
        if (_dataManager.GetExcelSheet<Item>() is not { } sheet)
            return [];

        // 仅首次搜索时读表，允许提前保护尚未放入背包的装备。
        var items = new List<GearItemInfo>();
        foreach (var item in sheet)
        {
            if (item.RowId is 0 or > 999999 || item.EquipSlotCategory.RowId == 0 || item.Name.IsEmpty)
                continue;
            var name = item.Name.ToString();
            if (!string.IsNullOrWhiteSpace(name))
                items.Add(new GearItemInfo(item.RowId, name, item.LevelItem.RowId));
        }
        items.Sort(static (a, b) => a.ItemLevel == b.ItemLevel
            ? a.ItemId.CompareTo(b.ItemId)
            : b.ItemLevel.CompareTo(a.ItemLevel));
        _gearItems = items;
        return items;
    }

    public IReadOnlyList<DesynthItemInfo> GetDesynthItems()
    {
        if (_desynthItems is not null) return _desynthItems;
        if (_dataManager.GetExcelSheet<Item>() is not { } sheet) return [];
        var items = new List<DesynthItemInfo>();
        foreach (var item in sheet)
            if (ResolveDesynthItem(item) is { } entry)
                items.Add(entry);
        items.Sort(static (a, b) => a.ItemLevel == b.ItemLevel
            ? a.ItemId.CompareTo(b.ItemId)
            : b.ItemLevel.CompareTo(a.ItemLevel));
        return _desynthItems = items;
    }

    public DesynthItemInfo? GetDesynthItem(uint itemId)
    {
        if (_desynthById.TryGetValue(itemId, out var cached)) return cached;
        if (_dataManager.GetExcelSheet<Item>() is not { } sheet) return null;
        return _desynthById[itemId] = sheet.TryGetRow(itemId, out var item) ? ResolveDesynthItem(item) : null;
    }

    private static DesynthItemInfo? ResolveDesynthItem(Item item)
    {
        // 对齐 CrossSort 的装备筛选。绿蓝装须同时带有副本分配、独占和不可交易标记。
        if (item.RowId is 0 or > 999999 || item.EquipSlotCategory.RowId == 0 || item.Desynth == 0 ||
            item.LevelItem.RowId <= 1 || item.StackSize != 1 || item.IsCollectable || item.AlwaysCollectable ||
            item.IsIndisposable || item.Name.IsEmpty) return null;
        var allowed = item.Rarity switch
        {
            1 => !item.IsUnique && !item.IsUntradable,
            2 or 3 => item.Lot && item.IsUnique && item.IsUntradable,
            _ => false
        };
        if (!allowed) return null;
        var name = item.Name.ToString();
        return string.IsNullOrWhiteSpace(name) ? null : new(item.RowId, name, item.LevelItem.RowId, item.Rarity == 1);
    }

    public IReadOnlyList<RestockItemInfo> GetRestockItems()
    {
        if (_restockItems is not null) return _restockItems;
        if (_dataManager.GetExcelSheet<Item>() is not { } sheet) return [];
        var items = new List<RestockItemInfo>();
        foreach (var item in sheet)
            if (ResolveRestockItem(item) is { } entry)
                items.Add(entry);
        // 短名优先，避免搜“幻象棱晶”时先出现数十种带职业前缀的旧物品。
        items.Sort(static (a, b) => a.Name.Length == b.Name.Length
            ? b.ItemId.CompareTo(a.ItemId)
            : a.Name.Length.CompareTo(b.Name.Length));
        return _restockItems = items;
    }

    public RestockItemInfo? GetRestockItem(uint itemId)
    {
        if (_restockById.TryGetValue(itemId, out var cached)) return cached;
        if (_dataManager.GetExcelSheet<Item>() is not { } sheet) return null;
        return _restockById[itemId] = sheet.TryGetRow(itemId, out var item) ? ResolveRestockItem(item) : null;
    }

    private static RestockItemInfo? ResolveRestockItem(Item item)
    {
        // 排除专用仓库物品、停止流通道具、水晶、灵魂水晶和货币。军票虽归“其他”，排序类别仍是货币。
        if (item.RowId is <= 19 or > 999999 || item.Icon == 0 || item.StackSize == 0 || item.AlwaysCollectable ||
            item.ItemSortCategory.RowId is 0 or 3 || item.ItemUICategory.RowId is 0 or 39 or 59 or 62 or 100 ||
            item.Name.IsEmpty) return null;
        var name = item.Name.ToString();
        return string.IsNullOrWhiteSpace(name) ? null : new(item.RowId, name, item.CanBeHq);
    }

    public PotionItemInfo? TryGetPotionItem(uint itemId)
    {
        if (itemId == 0)
            return null;
        if (_potionItemByIdCache.TryGetValue(itemId, out var cached))
            return cached;
        if (_dataManager.GetExcelSheet<ItemFood>() is not { } foodSheet
            || _dataManager.GetExcelSheet<Item>() is not { } itemSheet)
            return null;

        PotionItemInfo? resolved = null;
        if (itemSheet.TryGetRow(itemId, out var item)
            && item.FilterGroup is 5 or 6
            && item.ItemAction.TryGetValue(out var itemAction))
        {
            var action = itemAction.Data;
            if (action[0] == ConsumableActionType
                && action[FoodRowIndex] != 0
                && action[2] is 15 or 30
                && foodSheet.TryGetRow(action[FoodRowIndex], out var food)
                && food.Params[1].BaseParam.RowId == 0)
            {
                var statId = (byte)food.Params[0].BaseParam.RowId;
                if (Enum.IsDefined((PotionStat)statId))
                    resolved = new PotionItemInfo(item.RowId, item.Name.ToString(), (PotionStat)statId, item.LevelItem.RowId);
            }
        }

        _potionItemByIdCache[itemId] = resolved;
        return resolved;
    }

    // 遍历整张物品表筛出爆发药。只在设置界面用到，所以结果缓存一次——
    // 物品表在游戏运行期内不变，没必要每帧重扫几万行。
    public IReadOnlyList<PotionItemInfo> GetPotionItems()
    {
        if (_potionItems is not null)
            return _potionItems;
        var items = CollectPotionItems();
        if (items is null)
            return [];
        _potionItems = items;
        return items;
    }

    private List<PotionItemInfo>? CollectPotionItems()
    {
        var items = new List<PotionItemInfo>();
        if (_dataManager.GetExcelSheet<ItemFood>() is not { } foodSheet
            || _dataManager.GetExcelSheet<Item>() is not { } itemSheet)
        {
            return null;
        }
        foreach (var item in itemSheet)
        {
            // FilterGroup 5/6 是消耗品分类，先用它挡掉绝大部分物品，避免逐条读 ItemAction。
            if (item.FilterGroup is not (5 or 6))
                continue;
            if (!item.ItemAction.TryGetValue(out var itemAction))
                continue;
            var action = itemAction.Data;
            if (action[0] != ConsumableActionType || action[FoodRowIndex] == 0 || action[2] is not (15 or 30))
                continue;
            if (!foodSheet.TryGetRow(action[FoodRowIndex], out var food))
                continue;
            // 第二段效果必须为空：爆发药只强化一项属性，带第二项的是食物一类。
            if (food.Params[1].BaseParam.RowId != 0)
                continue;
            var statId = (byte)food.Params[0].BaseParam.RowId;
            if (!Enum.IsDefined((PotionStat)statId))
                continue;
            items.Add(new PotionItemInfo(item.RowId, item.Name.ToString(), (PotionStat)statId, item.LevelItem.RowId));
        }
        // 品级降序：当前版本的药排在最前，过气版本沉底，用户一眼就能选到该用的那瓶。
        items.Sort((left, right) => right.ItemLevel.CompareTo(left.ItemLevel));
        return items;
    }

    public IReadOnlyList<FoodItemInfo> GetFoodItems()
    {
        if (_foodItems is not null)
            return _foodItems;
        if (_dataManager.GetExcelSheet<Item>() is not { } itemSheet)
            return [];

        var foodSheet = TryGetFoodSheet();
        var items = CollectFoodItems(itemSheet, foodSheet);
        // 缺少经验数据时只返回普通食品，等下次打开列表再尝试补全。
        if (foodSheet is not null)
            _foodItems = items;
        return items;
    }

    public FoodItemInfo? TryGetFoodItem(uint itemId)
    {
        if (itemId == 0)
            return null;
        if (_foodItemByIdCache.TryGetValue(itemId, out var cached))
            return cached;
        if (_dataManager.GetExcelSheet<Item>() is not { } itemSheet)
            return null;
        if (!itemSheet.TryGetRow(itemId, out var item) || GetFoodRowId(item) is not { } foodId)
        {
            _foodItemByIdCache[itemId] = null;
            return null;
        }

        var foodSheet = TryGetFoodSheet();
        var resolved = ResolveFoodItem(item, foodId, foodSheet);
        if (foodSheet is not null)
            _foodItemByIdCache[itemId] = resolved;
        return resolved;
    }

    private ExcelSheet<ItemFood>? TryGetFoodSheet()
    {
        try
        {
            return _dataManager.GetExcelSheet<ItemFood>();
        }
        catch (Exception ex) when (ex is SheetNotFoundException or MismatchedColumnHashException or UnsupportedLanguageException)
        {
            BoundaryDiagnostics.Record(ex);
            // 经验表缺失或与客户端版本不匹配时，仍可通过物品分类和进食动作识别食品。
            return null;
        }
    }

    private static uint? GetFoodRowId(Item item)
    {
        // 部分坐骑和卡片的动作首字段也是 48，先按物品分类排除。
        if (item.ItemUICategory.RowId is not (MealUiCategoryId or IngredientUiCategoryId)
            || !item.ItemAction.TryGetValue(out var action)
            || action.Data[0] != FoodStatusId)
            return null;

        return action.Data[FoodRowIndex];
    }

    private static FoodItemInfo? ResolveFoodItem(Item item, uint foodId, ExcelSheet<ItemFood>? foodSheet)
    {
        // 空引用不能当作 ItemFood 第 0 行读取，该行也可能有经验加成。
        var bonus = foodId != 0 && foodSheet is not null && foodSheet.TryGetRow(foodId, out var food)
            ? food.EXPBonusPercent
            : (byte)0;
        if (!IsSelectableFood(item.ItemUICategory.RowId, bonus))
            return null;

        var name = item.Name.ToString();
        return name.Length == 0
            ? null
            : new FoodItemInfo(item.RowId, name, item.LevelItem.RowId) { ExpBonusPercent = bonus };
    }

    // 保留原有食品，食材仅在确有经验加成时开放选择。
    internal static bool IsSelectableFood(uint categoryId, byte expBonusPercent) =>
        categoryId == MealUiCategoryId || (categoryId == IngredientUiCategoryId && expBonusPercent > 0);

    private static List<FoodItemInfo> CollectFoodItems(ExcelSheet<Item> itemSheet, ExcelSheet<ItemFood>? foodSheet)
    {
        var items = new List<FoodItemInfo>();
        foreach (var item in itemSheet)
        {
            if (GetFoodRowId(item) is { } foodId && ResolveFoodItem(item, foodId, foodSheet) is { } food)
                items.Add(food);
        }

        items.Sort((left, right) =>
        {
            var cmp = right.ItemLevel.CompareTo(left.ItemLevel);
            return cmp != 0 ? cmp : right.ItemId.CompareTo(left.ItemId);
        });
        return items;
    }

    public IReadOnlyList<JobActionInfo> GetJobActions(JobId job)
    {
        if (_jobActionsByJob.TryGetValue(job, out var cached))
            return cached;

        if (_dataManager.GetExcelSheet<global::Lumina.Excel.Sheets.Action>() is not { } sheet)
            return [];

        var list = new List<JobActionInfo>();
        foreach (var row in sheet)
        {
            if (row.RowId == 0 || !row.IsPlayerAction || row.IsPvP || row.ActionCategory.RowId is not (2 or 3 or 4))
                continue;

            var name = row.Name.ToString();
            if (string.IsNullOrWhiteSpace(name))
                continue;

            var matchesJob = row.ClassJob.RowId == (uint)job
                || (row.ClassJobCategory.TryGetValue(out var cat) && MatchesJobCategory(cat, job));
            if (!matchesJob)
                continue;

            if (row.ClassJobLevel == 0 && !row.IsRoleAction && row.ClassJob.RowId != (uint)job)
                continue;

            var targetInfo = CreateTargetInfo(in row);
            _actionTargetInfoCache.TryAdd(row.RowId, targetInfo);
            list.Add(new JobActionInfo(
                row.RowId,
                name,
                row.Icon,
                row.ClassJobLevel,
                row.IsRoleAction,
                targetInfo.IsGcd,
                targetInfo.TargetArea,
                targetInfo.CanTargetSelf,
                targetInfo.CanTargetHostile,
                targetInfo.CanTargetParty,
                targetInfo.CanTargetAlly,
                targetInfo.CanTargetDead));
        }

        list.Sort(static (left, right) =>
        {
            var roleOrder = left.IsRoleAction.CompareTo(right.IsRoleAction);
            if (roleOrder != 0)
                return roleOrder;
            var levelOrder = left.ClassJobLevel.CompareTo(right.ClassJobLevel);
            return levelOrder != 0 ? levelOrder : left.ActionId.CompareTo(right.ActionId);
        });

        IReadOnlyList<JobActionInfo> result = list.ToArray();
        _jobActionsByJob[job] = result;
        return result;
    }

    public ActionTargetInfo? GetActionTargetInfo(uint actionId)
    {
        if (actionId == 0)
            return null;
        if (_actionTargetInfoCache.TryGetValue(actionId, out var cached))
            return cached;
        if (_dataManager.GetExcelSheet<global::Lumina.Excel.Sheets.Action>() is not { } sheet)
            return null;

        ActionTargetInfo? info = sheet.TryGetRow(actionId, out var row)
            ? CreateTargetInfo(in row)
            : null;
        _actionTargetInfoCache[actionId] = info;
        return info;
    }

    public string? GetContentFinderConditionName(uint contentFinderConditionId)
    {
        if (contentFinderConditionId == 0)
            return null;
        if (_cfcNameCache.TryGetValue(contentFinderConditionId, out var cached))
            return cached;
        if (_dataManager.GameData?.GetExcelSheet<ContentFinderCondition>() is not { } sheet)
            return null;

        string? resolved = null;
        if (sheet.TryGetRow(contentFinderConditionId, out var row))
        {
            var text = row.Name.ToString();
            if (!string.IsNullOrWhiteSpace(text))
                resolved = text;
        }

        _cfcNameCache[contentFinderConditionId] = resolved;
        return resolved;
    }

    public string? GetTerritoryDutyName(uint territoryId)
    {
        if (territoryId == 0)
            return null;
        if (_territoryDutyNameCache.TryGetValue(territoryId, out var cached))
            return cached;
        if (_dataManager.GameData?.GetExcelSheet<TerritoryType>() is not { } sheet)
            return null;

        string? resolved = null;
        if (sheet.TryGetRow(territoryId, out var row)
            && row.ContentFinderCondition.RowId != 0)
        {
            // 若 ContentFinderCondition 表暂不可用，不缓存 null，留待后续重试。
            if (_dataManager.GameData?.GetExcelSheet<ContentFinderCondition>() is null)
                return null;
            resolved = GetContentFinderConditionName(row.ContentFinderCondition.RowId);
        }

        _territoryDutyNameCache[territoryId] = resolved;
        return resolved;
    }

    public byte? GetTerritoryExVersion(uint territoryId)
    {
        if (territoryId == 0)
            return null;
        if (_territoryExVersionCache.TryGetValue(territoryId, out var cached))
            return cached;
        if (_dataManager.GameData?.GetExcelSheet<TerritoryType>() is not { } sheet)
            return null;

        byte? resolved = null;
        if (sheet.TryGetRow(territoryId, out var row) && row.ExVersion.RowId <= byte.MaxValue)
            resolved = (byte)row.ExVersion.RowId;

        _territoryExVersionCache[territoryId] = resolved;
        return resolved;
    }

    public string? GetExVersionName(byte exVersion)
    {
        if (_exVersionNameCache.TryGetValue(exVersion, out var cached))
            return cached;
        if (_dataManager.GameData?.GetExcelSheet<ExVersion>() is not { } sheet)
            return null;

        string? resolved = null;
        if (sheet.TryGetRow(exVersion, out var row))
        {
            var text = row.Name.ToString();
            if (!string.IsNullOrWhiteSpace(text))
                resolved = text;
        }

        _exVersionNameCache[exVersion] = resolved;
        return resolved;
    }

    public IReadOnlyList<DawnDutyInfo> GetDawnSupportedDuties()
    {
        if (_dawnSupportedDuties is not null)
            return _dawnSupportedDuties;
        var list = CollectDawnSupportedDuties();
        if (list is null)
            return [];
        _dawnSupportedDuties = list;
        return list;
    }

    private List<DawnDutyInfo>? CollectDawnSupportedDuties()
    {
        var list = new List<DawnDutyInfo>();
        if (_dataManager.GameData?.GetExcelSheet<DawnContent>() is not { } dawnSheet
            || _dataManager.GameData?.GetExcelSheet<ContentFinderCondition>() is not { } cfcSheet)
        {
            return null;
        }

        var seenCfc = new HashSet<uint>();
        foreach (var row in dawnSheet)
        {
            var cfcId = row.Content.RowId;
            if (cfcId == 0 || !seenCfc.Add(cfcId))
                continue;
            if (!cfcSheet.TryGetRow(cfcId, out var cfc))
                continue;

            var name = cfc.Name.ToString();
            if (string.IsNullOrWhiteSpace(name))
                continue;

            var territoryId = cfc.TerritoryType.RowId;
            if (territoryId == 0)
                continue;

            list.Add(new DawnDutyInfo(cfcId, territoryId, name, cfc.ClassJobLevelRequired));
        }

        list.Sort(static (left, right) =>
        {
            var lvl = left.MinLevel.CompareTo(right.MinLevel);
            return lvl != 0 ? lvl : left.ContentFinderConditionId.CompareTo(right.ContentFinderConditionId);
        });
        return list;
    }

    public bool TryGetActionGeometry(uint actionId, out ActionGeometryInfo info)
    {
        if (actionId == 0)
        {
            info = default;
            return false;
        }

        if (_actionGeometryCache.TryGetValue(actionId, out var cached))
        {
            info = cached ?? default;
            return cached.HasValue;
        }

        if (_dataManager.GetExcelSheet<global::Lumina.Excel.Sheets.Action>() is not { } sheet)
        {
            info = default;
            return false;
        }

        ActionGeometryInfo? resolved = null;
        if (sheet.TryGetRow(actionId, out var row))
        {
            var omenId = (ushort)row.Omen.RowId;
            var vfxId = row.VFX.RowId;
            var isAutoGaze = vfxId == 25u && actionId is not (27503u or 33626u);
            OmenGeometryInfo omenGeom = default;
            if (omenId != 0 && !TryResolveOmenGeometry(omenId, out omenGeom))
            {
                // Omen 表暂不可用时返回无 Omen 兜底但不固化缓存，待表格就绪后重新解析。
                info = new ActionGeometryInfo(
                    CastType: row.CastType,
                    EffectRange: row.EffectRange,
                    XAxisModifier: row.XAxisModifier,
                    Range: row.Range,
                    TargetArea: row.TargetArea,
                    OmenId: omenId,
                    VfxId: vfxId,
                    IsAutoGaze: isAutoGaze);
                return true;
            }
            resolved = new ActionGeometryInfo(
                CastType: row.CastType,
                EffectRange: row.EffectRange,
                XAxisModifier: row.XAxisModifier,
                Range: row.Range,
                TargetArea: row.TargetArea,
                OmenId: omenId,
                ConeHalfAngleRad: omenGeom.ConeHalfAngleRad,
                DonutInnerRatio: omenGeom.DonutInnerRatio,
                IsBidirectionalRect: omenGeom.IsBidirectionalRect,
                HasOmenPath: omenGeom.HasOmenPath,
                VfxId: vfxId,
                IsAutoGaze: isAutoGaze);
        }
        _actionGeometryCache[actionId] = resolved;
        info = resolved ?? default;
        return resolved.HasValue;
    }

    private bool TryResolveOmenGeometry(ushort omenId, out OmenGeometryInfo parsed)
    {
        if (_omenGeometryCache.TryGetValue(omenId, out parsed))
            return true;

        if (_dataManager.GetExcelSheet<Omen>() is not { } omenSheet)
        {
            parsed = default;
            return false;
        }

        parsed = omenSheet.TryGetRow(omenId, out var omenRow)
            ? OmenGeometryParser.Parse(omenRow.Path.ToString())
            : default;

        _omenGeometryCache[omenId] = parsed;
        return true;
    }

    private static ActionTargetInfo CreateTargetInfo(in global::Lumina.Excel.Sheets.Action row) => new(
        IsGcd: row.CooldownGroup == MemApiAction.GcdCooldownGroup || row.AdditionalCooldownGroup == MemApiAction.GcdCooldownGroup,
        TargetArea: row.TargetArea,
        CanTargetSelf: row.CanTargetSelf,
        CanTargetHostile: row.CanTargetHostile,
        CanTargetParty: row.CanTargetParty,
        CanTargetAlly: row.CanTargetAlly || row.CanTargetAlliance,
        CanTargetDead: row.DeadTargetBehaviour > 0);

    internal static bool MatchesJobCategory(ClassJobCategory category, JobId job) => job switch
    {
        JobId.Gladiator => category.GLA,
        JobId.Pugilist => category.PGL,
        JobId.Marauder => category.MRD,
        JobId.Lancer => category.LNC,
        JobId.Archer => category.ARC,
        JobId.Conjurer => category.CNJ,
        JobId.Thaumaturge => category.THM,
        JobId.Arcanist => category.ACN,
        JobId.Rogue => category.ROG,
        JobId.Paladin => category.PLD,
        JobId.Monk => category.MNK,
        JobId.Warrior => category.WAR,
        JobId.Dragoon => category.DRG,
        JobId.Bard => category.BRD,
        JobId.WhiteMage => category.WHM,
        JobId.BlackMage => category.BLM,
        JobId.Summoner => category.SMN,
        JobId.Scholar => category.SCH,
        JobId.Ninja => category.NIN,
        JobId.Machinist => category.MCH,
        JobId.DarkKnight => category.DRK,
        JobId.Astrologian => category.AST,
        JobId.Samurai => category.SAM,
        JobId.RedMage => category.RDM,
        JobId.BlueMage => category.BLU,
        JobId.Gunbreaker => category.GNB,
        JobId.Dancer => category.DNC,
        JobId.Reaper => category.RPR,
        JobId.Sage => category.SGE,
        JobId.Viper => category.VPR,
        JobId.Pictomancer => category.PCT,
        _ => false,
    };
}
