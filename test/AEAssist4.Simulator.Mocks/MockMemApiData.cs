using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.Simulator.Mocks;

// IMemApiData 的富数据 Mock（内置字典查名）。
public sealed class MockMemApiData : IMemApiData
{
    // 模拟器里没有真实物品表，给四个属性各摆一瓶假药，让设置界面能有东西可选。
    // 敏捷那瓶的 id 单独暴露出来：模拟环境里没有"用户配置了哪瓶药"这回事，Bard 场景要拿它当
    // "用户选中的那一瓶"声明给世界（`BardScenarioController`），两处引用同一个常量才不会漂。
    public const uint DexterityPotionItemId = 49235;
    public const uint DefaultFoodItemId = 49248;

    private static readonly FoodItemInfo[] Foods =
    [
        new(DefaultFoodItemId, "Clam Chowder (mock)", 770),
    ];

    private static readonly List<PotionItemInfo> Potions =
    [
        new(DexterityPotionItemId, "Gemdraught of Dexterity (mock)", PotionStat.Dexterity, 710),
        new(49236, "Gemdraught of Strength (mock)", PotionStat.Strength, 710),
        new(49237, "Gemdraught of Intelligence (mock)", PotionStat.Intelligence, 710),
        new(49238, "Gemdraught of Mind (mock)", PotionStat.Mind, 710),
        new(44163, "Grade 2 Gemdraught of Dexterity (mock)", PotionStat.Dexterity, 640),
    ];

    // 模拟器没有 Lumina 动作表：为界面实际会渲染的宿主动作、位移技能与新月岛辅助动作补齐中文名。
    private static readonly Dictionary<uint, string> Actions = new()
    {
        { 1, "攻击" },
        { 112, "退避射击" },
        { 3617, "直线射击" },
        { 7528, "完美咏唱" },
        { 29729, "多变治疗" },
        { 29731, "多变复活" },
        { 29732, "多变精神镖" },
        { 29733, "多变铁壁" },
        { 41588, "防护" },
        { 41589, "祈祷" },
        { 41590, "魔疗愈" },
        { 41591, "起誓" },
        { 41594, "一击" },
        { 41595, "踢击" },
        { 41596, "魔反击" },
        { 41597, "架招" },
        { 41598, "魔脉轮" },
        { 41599, "狙击" },
        { 41602, "魔独角兽" },
        { 41603, "刀背打" },
        { 41604, "空手接白刃" },
        { 41605, "居合斩" },
        { 41606, "扔钱" },
        { 41607, "体力之歌" },
        { 41608, "攻击之歌" },
        { 41609, "爱之歌" },
        { 41610, "英雄之歌" },
        { 41611, "战斗之铃" },
        { 41612, "天气" },
        { 41613, "日光浴" },
        { 41614, "晚风凉" },
        { 41615, "恩惠雨" },
        { 41616, "空蜃景" },
        { 41617, "水蜃景" },
        { 41618, "以太浴" },
        { 41619, "休憩之铃" },
        { 41620, "浮空" },
        { 41623, "魔彗星" },
        { 41624, "魔封魔" },
        { 41625, "魔神速" },
        { 41626, "炮击" },
        { 41627, "神圣炮" },
        { 41628, "暗黑炮" },
        { 41629, "冲击炮" },
        { 41630, "老化炮" },
        { 41631, "魔恢复药" },
        { 41633, "魔以太药" },
        { 41634, "苏生" },
        { 41635, "魔圣灵药" },
        { 41636, "预言" },
        { 41637, "神圣审判" },
        { 41638, "天崩地裂" },
        { 41639, "天之恩典" },
        { 41640, "陨石" },
        { 41641, "痊愈宣告" },
        { 41642, "死亡宣告" },
        { 41643, "治愈宣告" },
        { 41644, "不死宣告" },
        { 41645, "偷盗" },
        { 41646, "魔冲刺" },
        { 41647, "警戒" },
        { 41649, "偷盗武器" },
        { 41650, "魔急救" },
        { 46590, "魔法屏障" },
        { 46591, "魔法剑·石化" },
        { 46592, "魔法剑·神圣" },
        { 46593, "魔法剑·核爆" },
        { 46594, "必杀" },
        { 46595, "防御" },
        { 46596, "后列斩" },
        { 46597, "全斩" },
        { 46598, "跳舞" },
        { 46599, "剑舞" },
        { 46600, "魅惑探戈" },
        { 46601, "双人吉特巴" },
        { 46602, "神秘华尔兹" },
        { 46603, "快步" },
        { 46604, "停顿舞姿" },
        { 46605, "魅惑" },
        { 46942, "多变锐眼追击" },
        { 49062, "风魔手里剑" },
        { 49063, "烟雾弹" },
        { 49064, "雷遁之术" },
        { 49065, "火遁之术" },
        { 49066, "分身" },
        { 49067, "魔救疗" },
        { 49068, "魔愈疗" },
        { 49069, "魔闪躲" },
        { 49070, "魔复活" },
        { 49071, "魔神圣" },
        { 49072, "魔爆炎" },
        { 49073, "魔冰封" },
        { 49074, "魔暴雷" },
        { 49076, "魔核爆" },
        { 49077, "魔跳跃" },
        { 49079, "龙剑" },
        { 49080, "地狱之火炎" },
        { 49081, "制裁之雷" },
        { 49082, "大地之壁" },
        { 49083, "雷暴" },
        { 49084, "百万核爆" },
        { 49085, "魔疾风" },
        { 49086, "魔导弹" },
        { 49087, "魔水流吐息" },
        { 49088, "魔强力守护" },
        { 49089, "魔烈风" },
        { 49090, "魔白风" },
        { 49091, "魔暴风" },
        { 49092, "魔烈炎" },
        { 49093, "魔救疗" },
        { 49094, "魔侦测" },
        { 49095, "魔冰冻" },
        { 49096, "魔震雷" },
        { 49097, "吸血触" },
        { 49098, "深度冻结" },
        { 49099, "地狱之风" },
        { 49100, "混沌疾雷" },
        { 49101, "惩戒之光" },
    };

    private static readonly Dictionary<uint, string> Items = new()
    {
        { 3, "高级恢复药" },
        { 25, "红莲祭的热带榴莲" },
        { 21072, "探险币" },
        { 21800, "幻象棱晶" },
        { 4632, "军用工程学指南" },
        { 4633, "军用生存学指南" },
        { 4634, "军用工程学指南第二卷" },
        { 14945, "军用征兵指南" },
    };

    private static readonly GearItemInfo[] Gear =
    [
        new(34815, "亚伊太利斯御敌项环", 548),
        new(34818, "亚伊太利斯治愈项环", 548),
        new(34820, "亚伊太利斯御敌手环", 548),
        new(34821, "亚伊太利斯强攻手环", 548),
        new(34822, "亚伊太利斯精准手环", 548),
        new(34823, "亚伊太利斯治愈手环", 548),
        new(34824, "亚伊太利斯咏咒手环", 548),
        new(34825, "亚伊太利斯御敌指环", 548),
    ];

    private static readonly DesynthItemInfo[] DesynthItems =
    [
        ..Gear.Select(static gear => new DesynthItemInfo(gear.ItemId, gear.Name, gear.ItemLevel, false)),
        new(4305, "红铜冲锋项环", 8, true),
    ];

    private static readonly RestockItemInfo[] RestockItems =
    [
        new(4650, "水煮蛋", true),
        new(4728, "葡萄干", true),
        new(21800, "幻象棱晶", false),
    ];

    public string? GetActionName(uint actionId) =>
        Actions.TryGetValue(actionId, out var name) ? name : null;

    public JobId? GetBaseJob(JobId job) => job switch
    {
        JobId.Paladin => JobId.Gladiator,
        JobId.Warrior => JobId.Marauder,
        JobId.WhiteMage => JobId.Conjurer,
        JobId.BlackMage => JobId.Thaumaturge,
        JobId.Monk => JobId.Pugilist,
        JobId.Dragoon => JobId.Lancer,
        JobId.Bard => JobId.Archer,
        JobId.Ninja => JobId.Rogue,
        JobId.Summoner => JobId.Arcanist,
        JobId.Scholar => JobId.Arcanist,
        _ => job
    };

    // 模拟器没有 Lumina 表：说明文本读不到，返回 false 而不是编一段。
    public bool TryGetActionText(uint actionId, out string name, out string description, out string macro)
    {
        name = string.Empty;
        description = string.Empty;
        macro = string.Empty;
        return false;
    }

    public string? GetItemName(uint itemId)
    {
        if (Items.TryGetValue(itemId, out var name))
            return name;
        foreach (var gear in DesynthItems)
            if (gear.ItemId == itemId)
                return gear.Name;
        foreach (var item in RestockItems)
            if (item.ItemId == itemId)
                return item.Name;
        for (var i = 0; i < Foods.Length; i++)
        {
            if (Foods[i].ItemId == itemId)
                return Foods[i].Name;
        }
        for (var i = 0; i < Potions.Count; i++)
        {
            if (Potions[i].ItemId == itemId)
                return Potions[i].Name;
        }
        return null;
    }

    private readonly Dictionary<uint, ActionGeometryInfo> _actionGeometries = new();
    private readonly Dictionary<uint, byte> _territoryExVersions = new();
    private readonly Dictionary<byte, string> _exVersionNames = new();

    /// <summary>在模拟环境中注册指定动作的几何元数据，供机制求解器与测试查询。</summary>
    public void SetActionGeometry(uint actionId, ActionGeometryInfo info) =>
        _actionGeometries[actionId] = info;

    public bool TryGetActionGeometry(uint actionId, out ActionGeometryInfo info) =>
        _actionGeometries.TryGetValue(actionId, out info);

    /// <summary>在模拟环境中注册指定区域的资料片版本编号。</summary>
    public void SetTerritoryExVersion(uint territoryId, byte exVersion) =>
        _territoryExVersions[territoryId] = exVersion;

    /// <summary>在模拟环境中注册指定资料片版本的显示名称。</summary>
    public void SetExVersionName(byte exVersion, string name) =>
        _exVersionNames[exVersion] = name;

    public byte? GetTerritoryExVersion(uint territoryId) =>
        _territoryExVersions.TryGetValue(territoryId, out var exVersion) ? exVersion : null;

    public string? GetExVersionName(byte exVersion) =>
        _exVersionNames.TryGetValue(exVersion, out var name) ? name : null;

    public IReadOnlyList<GearItemInfo> GetGearItems() => Gear;

    public IReadOnlyList<DesynthItemInfo> GetDesynthItems() => DesynthItems;

    public IReadOnlyList<RestockItemInfo> GetRestockItems() => RestockItems;

    public IReadOnlyList<PotionItemInfo> GetPotionItems() => Potions;

    public IReadOnlyList<FoodItemInfo> GetFoodItems() => Foods;
}
