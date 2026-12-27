using System.Collections.Frozen;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.Framework.Automation;

// MKDSupportJob / Action 表中的辅助技能及变招 ID。GCD 以主或副复唱组 58 为准。
internal static class OccultCrescentCatalog
{
    public static ReadOnlySpan<PhantomJob> Jobs => JobEntries;

    public static readonly System.Collections.Immutable.ImmutableArray<uint> RaiseActionIds = [41634, 49070];

    /// <summary>4 个高价值辅助功能技能（默认需显式开启，不主动抢占输出循环）。</summary>
    public static readonly FrozenSet<uint> UtilityActionIds = new uint[]
    {
        41621u, // OccultSlowga
        41622u, // OccultDispel
        41648u, // TrapDetection
        41651u, // OccultTreasuresight
    }.ToFrozenSet();

    /// <summary>6 个高风险或需手动控制的辅助技能（默认禁用且标记为风险动作）。</summary>
    public static readonly FrozenSet<uint> RiskyActionIds = new uint[]
    {
        41592u, // Rage（自晕眩）
        41600u, // OccultFeatherfoot
        41601u, // OccultFalcon
        46606u, // InquiringMind
        49075u, // OccultToad
        49078u, // StepForth（位移）
    }.ToFrozenSet();

    private static readonly PhantomJob[] JobEntries =
    [
        new(0, [ // 辅助自由人
            new(41650, true, PhantomTrigger.SelfHeal, 65), // 魔急救
            new(41651, false, PhantomTrigger.PreEngage, OptInOnly: true), // 探索宝箱（功能）
            new(46606, false, PhantomTrigger.PreEngage, OptInOnly: true, IsRisky: true), // 探究之心（仅显式启用）
        ]),
        new(1, [ // 辅助骑士
            new(41588, false, PhantomTrigger.SelfDefense, 4231, Mitigation: PhantomMitigation.Self), // 防护
            new(41589, true, PhantomTrigger.SelfRegen, 4232), // 祈祷
            new(41590, false, PhantomTrigger.Heal, 55), // 魔疗愈
            new(41591, false, PhantomTrigger.EmergencyGuard, 4234, Mitigation: PhantomMitigation.Ally), // 起誓
        ]),
        new(2, [ // 辅助狂战士
            new(41592, false, PhantomTrigger.SelfMaintenance, 4235, OptInOnly: true, IsRisky: true), // 暴走（自晕眩与防击退，高风险）
            new(41594, true, PhantomTrigger.Attack), // 一击
        ]),
        new(3, [ // 辅助武僧
            new(41595, false, PhantomTrigger.Attack), // 踢击
            new(41596, false, PhantomTrigger.Attack), // 魔反击
            new(41597, true, PhantomTrigger.SelfMaintenance, 4238), // 架招
            new(41598, false, PhantomTrigger.Chakra, 65), // 魔脉轮
        ]),
        new(4, [ // 辅助猎人
            new(41599, false, PhantomTrigger.CombatBuff, 4240), // 狙击
            new(41600, false, PhantomTrigger.SelfMaintenance, OptInOnly: true, IsRisky: true), // 轻羽步（仅显式启用）
            new(41601, false, PhantomTrigger.PreEngage, OptInOnly: true, IsRisky: true), // 魔猎鹰（仅显式启用）
            new(41602, false, PhantomTrigger.PartyDefense, 4243, Mitigation: PhantomMitigation.Party, MitigationRadius: 15), // 魔独角兽
        ]),
        new(5, [ // 辅助武士
            new(41603, true, PhantomTrigger.EnemyControl, 2), // 刀背打
            new(41604, false, PhantomTrigger.SelfDefense, 4245, Mitigation: PhantomMitigation.Self, DamageType: ActionDamageType.Physical), // 空手接白刃
            new(41605, true, PhantomTrigger.Attack), // 居合斩
            new(41606, true, PhantomTrigger.Attack), // 扔钱
        ]),
        new(6, [ // 辅助吟游诗人
            new(41608, false, PhantomTrigger.CombatBuff, 4247), // 攻击之歌
            new(41609, false, PhantomTrigger.PointBlankControl, 30), // 爱之歌
            new(41607, false, PhantomTrigger.PartyHeal, 30), // 体力之歌
            new(41610, false, PhantomTrigger.CombatBuff, 4249), // 英雄之歌
        ]),
        new(7, [ // 辅助风水师
            new(41611, false, PhantomTrigger.ThreatenedAlly, 4251), // 战斗之铃
            new(41612, true, PhantomTrigger.Weather), // 天气
            new(41619, false, PhantomTrigger.ThreatenedAlly, 4257), // 休憩之铃
            new(41620, true, PhantomTrigger.Float, 4258), // 浮空
            new(41613, true, PhantomTrigger.PartyHeal, 15), // 日光浴
            new(41614, true, PhantomTrigger.PartyHeal, 15), // 晚风凉
            new(41615, true, PhantomTrigger.PartyDefense, 4253, Mitigation: PhantomMitigation.Party, MitigationRadius: 15), // 恩惠雨
            new(41616, true, PhantomTrigger.PartyDefense, 4254), // 空蜃景
            new(41617, true, PhantomTrigger.Travel, 4255), // 水蜃景
            new(41618, true, PhantomTrigger.CombatBuff, 4256), // 以太浴
        ]),
        new(8, [ // 辅助时魔法师
            new(41621, true, PhantomTrigger.EnemyDebuff, 3493, OptInOnly: true), // 魔缓慢（功能）
            new(41622, true, PhantomTrigger.EnemyDebuff, OptInOnly: true), // 魔驱散（功能）
            new(41623, true, PhantomTrigger.Attack), // 魔彗星
            new(41624, false, PhantomTrigger.EnemyDebuff, 4259), // 魔封魔
            new(41625, true, PhantomTrigger.CombatBuff, 4260), // 魔神速
        ]),
        new(9, [ // 辅助炮击士
            new(41626, true, PhantomTrigger.Attack), // 炮击
            new(41627, true, PhantomTrigger.Attack), // 神圣炮
            new(41628, true, PhantomTrigger.EnemyDebuff, 15), // 暗黑炮
            new(41629, true, PhantomTrigger.EnemyDebuff, 17), // 冲击炮
            new(41630, true, PhantomTrigger.EnemyDebuff, 4264), // 老化炮
        ]),
        new(10, [ // 辅助药剂师
            new(41631, true, PhantomTrigger.Heal, 45), // 魔恢复药
            new(41633, true, PhantomTrigger.ManaHeal, 25), // 魔以太药
            new(41634, true, PhantomTrigger.Raise), // 苏生
            new(41635, true, PhantomTrigger.PartyElixir, 30), // 魔圣灵药
        ]),
        new(11, [ // 辅助预言师
            new(41636, true, PhantomTrigger.Predict), // 预言
            new(41641, false, PhantomTrigger.Cleanse, 4271), // 痊愈宣告
            new(41642, false, PhantomTrigger.EnemyDebuff, 4273), // 死亡宣告
            new(41643, false, PhantomTrigger.DelayedHeal, 4274), // 治愈宣告
            new(41644, false, PhantomTrigger.EmergencyGuard, 4275, Mitigation: PhantomMitigation.Ally), // 不死宣告
            new(41637, false, PhantomTrigger.PointBlankDamage, 20), // 神圣审判
            new(41638, false, PhantomTrigger.PointBlankDamage, 20), // 天崩地裂
            new(41639, false, PhantomTrigger.PartyHeal, 20), // 天之恩典
            new(41640, false, PhantomTrigger.Starfall, 20), // 陨石
        ]),
        new(12, [ // 辅助盗贼
            new(41646, false, PhantomTrigger.Travel, 4276, MinimumIntervalMs: 10000), // 魔冲刺
            new(41645, false, PhantomTrigger.Attack), // 偷盗
            new(41647, false, PhantomTrigger.PreEngage, 4277), // 警戒
            new(41648, false, PhantomTrigger.PreEngage, OptInOnly: true), // 陷阱感知（功能）
            new(41649, false, PhantomTrigger.EnemyDebuff, 4279), // 偷盗武器
        ]),
        new(13, [ // 辅助魔法剑士
            new(46591, true, PhantomTrigger.Attack), // 魔法剑·石化
            new(46590, false, PhantomTrigger.ThreatenedAlly, 4788, Mitigation: PhantomMitigation.Ally), // 魔法屏障
            new(46592, true, PhantomTrigger.Attack), // 魔法剑·神圣
            new(46593, true, PhantomTrigger.EnemyDebuff, 4791), // 魔法剑·核爆
        ]),
        new(14, [ // 辅助剑斗士
            new(46594, true, PhantomTrigger.Attack), // 必杀
            new(46595, false, PhantomTrigger.SelfDefense, 4792, Mitigation: PhantomMitigation.Self), // 防御
            new(46596, true, PhantomTrigger.Attack), // 后列斩
            new(46597, true, PhantomTrigger.PointBlankDamage, 8), // 全斩
        ]),
        new(15, [ // 辅助舞者
            new(46598, false, PhantomTrigger.Dance), // 跳舞
            new(46603, false, PhantomTrigger.SelfMaintenance, 4798), // 快步
            new(46604, false, PhantomTrigger.ThreatenedAlly, 4800, Mitigation: PhantomMitigation.Ally), // 停顿舞姿
            new(46605, false, PhantomTrigger.EnemyDebuff, 4802), // 魅惑
            new(46599, true, PhantomTrigger.Attack), // 剑舞
            new(46600, true, PhantomTrigger.Attack), // 魅惑探戈
            new(46601, true, PhantomTrigger.Attack), // 双人吉特巴
            new(46602, true, PhantomTrigger.Attack), // 神秘华尔兹
        ]),
        new(16, [ // 辅助忍者
            new(49062, false, PhantomTrigger.Attack), // 风魔手里剑
            new(49063, false, PhantomTrigger.SelfMaintenance, 5327), // 烟雾弹
            new(49064, false, PhantomTrigger.Attack, Weakness: PhantomWeakness.Lightning, WeaknessPotency: 195), // 雷遁之术
            new(49065, false, PhantomTrigger.Attack, Weakness: PhantomWeakness.Fire, WeaknessPotency: 195), // 火遁之术
            new(49066, false, PhantomTrigger.CombatBuff, 4873, Mitigation: PhantomMitigation.Self, DamageType: ActionDamageType.Physical), // 分身
        ]),
        new(17, [ // 辅助白魔法师
            new(49067, true, PhantomTrigger.Heal, 65), // 魔救疗
            new(49068, true, PhantomTrigger.AreaHealTarget, 15), // 魔愈疗
            new(49069, false, PhantomTrigger.ThreatenedAlly, 5316, Mitigation: PhantomMitigation.Ally, DamageType: ActionDamageType.Magical), // 魔闪躲
            new(49070, true, PhantomTrigger.Raise), // 魔复活
            new(49071, true, PhantomTrigger.Attack), // 魔神圣
        ]),
        new(18, [ // 辅助黑魔法师
            new(49072, true, PhantomTrigger.Attack, Weakness: PhantomWeakness.Fire, WeaknessPotency: 520), // 魔爆炎
            new(49073, true, PhantomTrigger.Attack, Weakness: PhantomWeakness.Ice, WeaknessPotency: 520), // 魔冰封
            new(49074, true, PhantomTrigger.Attack, Weakness: PhantomWeakness.Lightning, WeaknessPotency: 520), // 魔暴雷
            new(49075, true, PhantomTrigger.EnemyDebuff, OptInOnly: true, IsRisky: true), // 魔蛙变（仅显式启用）
            new(49076, true, PhantomTrigger.Attack), // 魔核爆
        ]),
        new(19, [ // 辅助龙骑士
            new(49077, true, PhantomTrigger.Attack, Mitigation: PhantomMitigation.Counterattack), // 魔跳跃
            new(49078, false, PhantomTrigger.Travel, OptInOnly: true, IsRisky: true), // 突进（位移，高风险）
            new(49079, false, PhantomTrigger.Attack), // 龙剑
        ]),
        new(20, [ // 辅助召唤师
            new(49080, true, PhantomTrigger.Attack, Weakness: PhantomWeakness.Fire, WeaknessPotency: 780), // 地狱之火炎
            new(49081, true, PhantomTrigger.Attack, Weakness: PhantomWeakness.Lightning, WeaknessPotency: 780), // 制裁之雷
            new(49082, true, PhantomTrigger.PartyDefense, 5320, Mitigation: PhantomMitigation.Party, MitigationRadius: 20), // 大地之壁
            new(49083, true, PhantomTrigger.Attack, Weakness: PhantomWeakness.Wind, WeaknessPotency: 780), // 雷暴
            new(49084, true, PhantomTrigger.Attack), // 百万核爆
        ]),
        new(21, [ // 辅助青魔法师
            new(49085, true, PhantomTrigger.Attack, Weakness: PhantomWeakness.Wind, WeaknessPotency: 195), // 魔疾风
            new(49086, true, PhantomTrigger.Missile), // 魔导弹
            new(49087, true, PhantomTrigger.Attack), // 魔水流吐息
            new(49088, true, PhantomTrigger.PartyDefense, 5321, Mitigation: PhantomMitigation.Party, MitigationRadius: 20), // 魔强力守护
            new(49090, true, PhantomTrigger.WhiteWind, 15), // 魔白风
            new(49089, true, PhantomTrigger.Attack, Weakness: PhantomWeakness.Wind, WeaknessPotency: 260), // 魔烈风
            new(49091, true, PhantomTrigger.Attack, Weakness: PhantomWeakness.Wind, WeaknessPotency: 325), // 魔暴风
        ]),
        new(22, [ // 辅助赤魔法师
            new(49092, true, PhantomTrigger.Attack, Weakness: PhantomWeakness.Fire, WeaknessPotency: 390), // 魔烈炎
            new(49093, true, PhantomTrigger.Heal, 65), // 魔救疗
            new(49094, false, PhantomTrigger.ExposeWeakness), // 魔侦测
            new(49095, true, PhantomTrigger.Attack, Weakness: PhantomWeakness.Ice, WeaknessPotency: 390), // 魔冰冻
            new(49096, true, PhantomTrigger.Attack, Weakness: PhantomWeakness.Lightning, WeaknessPotency: 390), // 魔震雷
        ]),
        new(23, [ // 辅助亡灵法师
            new(49097, false, PhantomTrigger.Vampire, 5326), // 吸血触
            new(49098, true, PhantomTrigger.HpCostAttack, Weakness: PhantomWeakness.Ice, WeaknessPotency: 390), // 深度冻结
            new(49099, true, PhantomTrigger.HpCostAttack, Weakness: PhantomWeakness.Wind, WeaknessPotency: 390), // 地狱之风
            new(49100, true, PhantomTrigger.HpCostAttack, Weakness: PhantomWeakness.Lightning, WeaknessPotency: 390), // 混沌疾雷
            new(49101, true, PhantomTrigger.HpCostAttack), // 惩戒之光
        ]),
    ];

    public static readonly FrozenDictionary<uint, PhantomAction> Actions = JobEntries
        .SelectMany(job => job.Actions).ToFrozenDictionary(action => action.Id);
}
