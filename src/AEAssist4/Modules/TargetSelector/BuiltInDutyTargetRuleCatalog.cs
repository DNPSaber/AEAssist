using AEAssist4.Framework.Di;
using AEAssist4.Mechanics;

namespace AEAssist4.TargetSelector;

/// <summary>
/// 内置副本选敌规则与显示元数据目录。
/// </summary>
[Service]
internal sealed class BuiltInDutyTargetRuleCatalog
{
    private readonly IDutyTargetRule[] _rules = CreateAll();

    /// <summary>内置选敌规则只读列表。</summary>
    public IReadOnlyList<IDutyTargetRule> Rules => _rules;

    /// <summary>创建全部内置副本选敌规则实例。</summary>
    public static IDutyTargetRule[] CreateAll() =>
    [
        CreateWindurstAlexander(),
        CreateMesoTerminal(),
        CreateHalatali(),
        CreatePilgrimsTraverse(),
        CreateMandragoraCrew(),
        CreateTitanHard(),
        CreateEnuoExtreme(),
    ];

    /// <summary>温达斯第三巡行（亚历山大与戈耳狄系统绝对防御）。</summary>
    public static IDutyTargetRule CreateWindurstAlexander() => new DeclarativeDutyTargetRule(new DutyTargetRuleSpec
    {
        Scopes = [new DutyTargetScope(1368u, 1117u)],
        Metadata = new DutyTargetRuleMetadata(
            "windurst_alexander",
            "target_selector.duty_rules.windurst_alexander.name", // 温达斯第三巡行
            "target_selector.duty_category.alliance_raid", // 24人团队任务
            "target_selector.duty_rules.windurst_alexander.scope", // 亚历山大与戈耳狄系统
            "target_selector.duty_rules.windurst_alexander.desc", // 排除带「绝对防御」的目标，优先击破无防护的戈耳狄系统
            DisplayOrder: 10),
        DataIdRules =
        [
            new DataIdTargetRule
            {
                DataId = 19805u, // 戈耳狄系统
                Priority = 1,
                ExcludeIfTargetHasStatusId = 5377u,
            },
            new DataIdTargetRule
            {
                DataId = 19804u, // 亚历山大
                Priority = 0,
                ExcludeIfTargetHasStatusId = 5376u,
                ReplacementAddDataIds = [19805u],
            },
        ],
    });

    /// <summary>永久幽界中央终端老二（罪犯被捕匹配处刑人及牢狱旁焦热刑具）。</summary>
    public static IDutyTargetRule CreateMesoTerminal() => new DeclarativeDutyTargetRule(new DutyTargetRuleSpec
    {
        Scopes = [new DutyTargetScope(1292u, 1028u)],
        Metadata = new DutyTargetRuleMetadata(
            "meso_terminal",
            "target_selector.duty_rules.meso_terminal.name", // 永久幽界中央终端
            "target_selector.duty_category.dungeon", // 4人迷宫
            "target_selector.duty_rules.meso_terminal.scope", // 老二 · 处刑人
            "target_selector.duty_rules.meso_terminal.desc", // 按「罪犯被捕」状态只打对应处刑人，优先击破牢狱旁焦热刑具
            "target_selector.duty_rules.meso_terminal.detail_desc", // 开场未分配状态时跳过已带「捉拿罪犯」的处刑人
            DisplayOrder: 20),
        StatusToDataIdCellRules =
        [
            new StatusToDataIdCellRule
            {
                PlayerStatusStart = 4542u, // 罪犯被捕 α..δ (4542..4545)
                PairedDataIds = [18576u, 18577u, 18578u, 18579u], // 绯红α、黄褐β、苍蓝γ、翠绿δ
                EnemyCaptorStatusIds = [4546u, 4547u, 4548u, 4549u], // 捉拿罪犯 α..δ
                BypassAllPlayerStatusId = 4550u, // 破狱
                ProximityAddDataId = 18642u, // 焦热刑具
                ProximityRangeYalms = 12f,
                ProximityAddPriority = 1,
                AllowProximityAddWhileTargetLocked = true,
                BypassStatusDamageGateForMatched = true,
            },
        ],
    });

    /// <summary>Halatali: switch from Tangata to flames during Burning Ward.</summary>
    public static IDutyTargetRule CreateHalatali() => new DeclarativeDutyTargetRule(new DutyTargetRuleSpec
    {
        Scopes = [new DutyTargetScope(1245u, 7u)],
        Metadata = new DutyTargetRuleMetadata(
            "halatali",
            "target_selector.duty_rules.halatali.name",
            "target_selector.duty_category.dungeon",
            "target_selector.duty_rules.halatali.scope",
            "target_selector.duty_rules.halatali.desc",
            DisplayOrder: 25),
        DataIdRules =
        [
            new DataIdTargetRule
            {
                DataId = 17989u,
                ExcludeIfTargetHasStatusId = 4175u,
                ReplacementAddDataIds = [17990u, 17991u],
            },
        ],
    });

    /// <summary>朝圣交错路第 91～100 层与卓异的悲寂歼灭战/深想战（光/暗之回音）。</summary>
    public static IDutyTargetRule CreatePilgrimsTraverse() => new DeclarativeDutyTargetRule(new DutyTargetRuleSpec
    {
        Scopes =
        [
            new DutyTargetScope(1290u, 1041u), // 朝圣交错路第 91～100 层
            new DutyTargetScope(1333u, 1065u), // 卓异的悲寂歼灭战
            new DutyTargetScope(1311u, 1063u), // 卓异的悲寂深想战
        ],
        Metadata = new DutyTargetRuleMetadata(
            "pilgrims_traverse",
            "target_selector.duty_rules.pilgrims_traverse.name", // 朝圣交错路与卓异的悲寂
            "target_selector.duty_category.deep_dungeon_trial", // 深层迷宫 / 讨伐战
            "target_selector.duty_rules.pilgrims_traverse.scope", // 91–100 层 / 歼灭战 / 深想战
            "target_selector.duty_rules.pilgrims_traverse.desc", // 带「光之回音」打卓异的悲寂，带「暗之回音」打被侵蚀的食罪灵
            DisplayOrder: 30),
        DataIdRules =
        [
            new DataIdTargetRule { DataId = 18666u, Priority = 0, RequirePlayerStatusId = 4560u, ExcludeAtOneHp = true }, // 光之回音 → 卓异的悲寂
            new DataIdTargetRule { DataId = 18670u, Priority = 0, RequirePlayerStatusId = 4560u, ExcludeAtOneHp = true },
            new DataIdTargetRule { DataId = 18667u, Priority = 0, RequirePlayerStatusId = 4559u, ExcludeAtOneHp = true }, // 暗之回音 → 被侵蚀的食罪灵
            new DataIdTargetRule { DataId = 18671u, Priority = 0, RequirePlayerStatusId = 4559u, ExcludeAtOneHp = true },
        ],
    });

    /// <summary>10 个挖宝副本的蔓德拉战队（洋葱→茄子→蒜头→番茄→王后顺位独占锁定）。</summary>
    public static IDutyTargetRule CreateMandragoraCrew() => new DeclarativeDutyTargetRule(new DutyTargetRuleSpec
    {
        Scopes =
        [
            new DutyTargetScope(558u),  // 水城宝物库
            new DutyTargetScope(712u),  // 运河宝物库
            new DutyTargetScope(725u),  // 运河宝物库深层
            new DutyTargetScope(794u),  // 运河宝物库神殿
            new DutyTargetScope(879u),  // 梦羽宝境
            new DutyTargetScope(924u),  // 梦羽宝殿
            new DutyTargetScope(1000u), // 惊奇百宝城
            new DutyTargetScope(1123u), // 厄尔庇斯育体宝殿
            new DutyTargetScope(1209u), // 加加财富天坑
            new DutyTargetScope(1279u), // 巡梦金库
        ],
        Metadata = new DutyTargetRuleMetadata(
            "mandragora_crew",
            "target_selector.duty_rules.mandragora_crew.name", // 挖宝副本 · 蔓德拉战队
            "target_selector.duty_category.treasure_dungeon", // 寻宝迷宫
            "target_selector.duty_rules.mandragora_crew.scope", // 10 个宝物库
            "target_selector.duty_rules.mandragora_crew.desc", // 按洋葱 → 茄子 → 蒜头 → 番茄 → 王后顺序独占锁定
            "target_selector.duty_rules.mandragora_crew.detail_desc", // 覆盖 10 个寻宝迷宫清单
            DisplayOrder: 40),
        NameOrderRules =
        [
            new BattleNpcNameOrderRule
            {
                CrewSize = 5u,
                IsMechanicTarget = true,
                TerritoryFirstNameIds =
                [
                    (558u, 5090u),   // 水城宝物库
                    (712u, 6847u),   // 运河宝物库
                    (725u, 6847u),   // 运河宝物库深层
                    (794u, 7604u),   // 运河宝物库神殿
                    (879u, 8684u),   // 梦羽宝境
                    (924u, 9801u),   // 梦羽宝殿
                    (1000u, 10835u), // 惊奇百宝城
                    (1123u, 12036u), // 厄尔庇斯育体宝殿
                    (1209u, 13242u), // 加加财富天坑
                    (1279u, 14016u), // 巡梦金库
                ],
            },
        ],
    });

    /// <summary>泰坦歼灭战（花岗石牢优先击破）。</summary>
    public static IDutyTargetRule CreateTitanHard() => new DeclarativeDutyTargetRule(new DutyTargetRuleSpec
    {
        Scopes = [new DutyTargetScope(293u, 60u)],
        Metadata = new DutyTargetRuleMetadata(
            "titan_hard",
            "target_selector.duty_rules.titan_hard.name", // 泰坦歼灭战
            "target_selector.duty_category.trial", // 讨伐歼灭战
            "target_selector.duty_rules.titan_hard.scope", // 花岗石牢
            "target_selector.duty_rules.titan_hard.desc", // 花岗石牢进入可选状态后优先击破
            DisplayOrder: 50),
        DataIdRules =
        [
            new DataIdTargetRule
            {
                DataId = 1505u, // 花岗石牢
                Priority = 1,
                IsMechanicTarget = true,
            },
        ],
    });

    /// <summary>恩欧歼殛战（P2 踩塔强制死斗 5357..5364 ↔ 死斗 5365..5372 一对一独占）。</summary>
    public static IDutyTargetRule CreateEnuoExtreme() => new DeclarativeDutyTargetRule(new DutyTargetRuleSpec
    {
        Scopes = [new DutyTargetScope(1362u, 1116u)],
        Metadata = new DutyTargetRuleMetadata(
            "enuo_extreme",
            "target_selector.duty_rules.enuo_extreme.name", // 恩欧歼殛战
            "target_selector.duty_category.trial", // 讨伐歼灭战
            "target_selector.duty_rules.enuo_extreme.scope", // P2 · 强制死斗
            "target_selector.duty_rules.enuo_extreme.desc", // 一对一独占锁定死斗小怪，排除其余目标
            "target_selector.duty_rules.enuo_extreme.detail_desc", // 未携带「强制死斗」时自动排除其他队友的「死斗」小怪，避免无效攻击与误计入 AoE 范围
            DisplayOrder: 60),
        StatusPairs =
        [
            new StatusPairTargetRule
            {
                PlayerStatusStart = 5357u,
                EnemyStatusStart = 5365u,
                RangeLen = 8u,
                MatchedDirective = TargetDirectiveKind.Exclusive,
                UnmatchedWhenActive = TargetDirectiveKind.Forbidden,
                ExcludeWhenInactive = true,
                ExcludeAtOneHp = true,
                Priority = 100,
                ReasonTag = 200,
            },
        ],
    });
}
