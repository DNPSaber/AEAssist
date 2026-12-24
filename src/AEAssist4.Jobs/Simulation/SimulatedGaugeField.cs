namespace AEAssist4.Jobs;

/// <summary>
/// 量谱字段的身份与诊断显示名；字段的槽位读写由各职业的 <see cref="JobGaugeModel"/> 实现。
/// </summary>
public readonly record struct SimulatedGaugeField(SimulatedGaugeFieldId Id, string Name)
{
    // Name 用于模拟器诊断输出（豁免 AEAS0001）。
    #pragma warning disable AEAS0001
    /// <summary>不引用任何量谱字段（`OwnsStatus` 那类条件用）。默认值就是它。</summary>
    public static SimulatedGaugeField None => new(SimulatedGaugeFieldId.None, string.Empty);

    /// <summary>诗人：当前活动歌（`BardSong` 的数值，0 = 没在唱）。</summary>
    public static SimulatedGaugeField ActiveSong => new(SimulatedGaugeFieldId.ActiveSong, "活动歌");

    /// <summary>诗人：灵魂之声。</summary>
    public static SimulatedGaugeField SoulVoice => new(SimulatedGaugeFieldId.SoulVoice, "灵魂之声");

    /// <summary>诗人：诗心层数。</summary>
    public static SimulatedGaugeField Repertoire => new(SimulatedGaugeFieldId.Repertoire, "诗心");

    /// <summary>诗人：当前歌的剩余毫秒。</summary>
    public static SimulatedGaugeField SongRemainingMs => new(SimulatedGaugeFieldId.SongRemainingMs, "歌剩余");

    /// <summary>诗人：已持有的尾声种类数（0..3）。派生字段——从三个 Coda 槽位数出来，不是载荷里的独立字段。</summary>
    public static SimulatedGaugeField CodaCount => new(SimulatedGaugeFieldId.CodaCount, "尾声种类数");

    // Muse/Ethos 的层数与剩余毫秒拆分为独立字段，以便分别用于速度乘子与换歌继承判定。

    /// <summary>诗人：Army's Muse 的层数（0..4）。</summary>
    public static SimulatedGaugeField MuseStacks => new(SimulatedGaugeFieldId.MuseStacks, "军神的加护层数");

    /// <summary>诗人：Army's Muse 的剩余毫秒（0 = 没有）。</summary>
    public static SimulatedGaugeField MuseRemainingMs => new(SimulatedGaugeFieldId.MuseRemainingMs, "军神的加护剩余");

    /// <summary>诗人：Army's Ethos 存下来的层数（0..4）。</summary>
    public static SimulatedGaugeField EthosStacks => new(SimulatedGaugeFieldId.EthosStacks, "军神的意志层数");

    /// <summary>诗人：Army's Ethos 的剩余毫秒（0 = 没有）。</summary>
    public static SimulatedGaugeField EthosRemainingMs => new(SimulatedGaugeFieldId.EthosRemainingMs, "军神的意志剩余");

    /// <summary>机工士枪管热度。</summary>
    public static SimulatedGaugeField Heat => new(SimulatedGaugeFieldId.Heat, "枪管热度");

    /// <summary>机工士电能。</summary>
    public static SimulatedGaugeField Battery => new(SimulatedGaugeFieldId.Battery, "电能");

    /// <summary>机工士过热标志；写入时给出层数，读取时返回是否仍在过热。</summary>
    public static SimulatedGaugeField Overheat => new(SimulatedGaugeFieldId.Overheat, "过热");

    /// <summary>机工士人偶是否在场。</summary>
    public static SimulatedGaugeField RobotActive => new(SimulatedGaugeFieldId.RobotActive, "人偶在场");

    /// <summary>暗黑骑士暗黑剩余毫秒。</summary>
    public static SimulatedGaugeField DarksideRemainingMs => new(SimulatedGaugeFieldId.DarksideRemainingMs, "暗黑剩余");
    #pragma warning restore AEAS0001
}

/// <summary>
/// 量谱字段封闭枚举；新字段统一追加在末尾以保持既有数值与调试日志兼容。
/// </summary>
public enum SimulatedGaugeFieldId : byte
{
    /// <summary>不引用任何字段。</summary>
    None,
    /// <summary>活动歌。</summary>
    ActiveSong,
    /// <summary>灵魂之声。</summary>
    SoulVoice,
    /// <summary>诗心。</summary>
    Repertoire,
    /// <summary>歌剩余毫秒。</summary>
    SongRemainingMs,
    /// <summary>尾声种类数（由三个 Coda 槽位派生）。</summary>
    CodaCount,
    /// <summary>Army's Muse 层数（世界侧私有状态，不在 `BardGauge` 载荷里）。</summary>
    MuseStacks,
    /// <summary>Army's Muse 剩余毫秒。</summary>
    MuseRemainingMs,
    /// <summary>Army's Ethos 存储层数。</summary>
    EthosStacks,
    /// <summary>Army's Ethos 剩余毫秒。</summary>
    EthosRemainingMs,
    /// <summary>枪管热度。</summary>
    Heat,
    /// <summary>电能。</summary>
    Battery,
    /// <summary>过热。</summary>
    Overheat,
    /// <summary>人偶在场。</summary>
    RobotActive,
    /// <summary>白魔法师治疗百合。</summary>
    HealingLily,
    /// <summary>白魔法师血百合。</summary>
    BloodLily,
    /// <summary>白魔法师百合充能剩余毫秒。</summary>
    LilyRemainingMs,
    /// <summary>战士兽魂。</summary>
    Beast,
    /// <summary>诗人当前战歌生效以来的资源判定次数（模拟侧探针读数）。</summary>
    SongProcCount,
    /// <summary>贤者蛇胆。</summary>
    Addersgall,
    /// <summary>贤者蛇刺。</summary>
    Addersting,
    /// <summary>贤者均衡激活标志。</summary>
    Eukrasia,
    /// <summary>贤者蛇胆充能剩余毫秒。</summary>
    AddersgallRemainingMs,
    /// <summary>武士剑气。</summary>
    Kenki,
    /// <summary>武士剑压层数。</summary>
    Meditation,
    /// <summary>武士雪月花闪位掩码。</summary>
    Sen,
    /// <summary>武士燕回返状态。</summary>
    Kaeshi,
    /// <summary>武僧命轮位掩码。</summary>
    MonkNadi,
    /// <summary>暗黑骑士暗黑剩余毫秒。</summary>
    DarksideRemainingMs,
    /// <summary>召唤师当前宝石兽存在标志（模拟内部）。</summary>
    SummonerReturnSummon,
    /// <summary>召唤师亚灵神触发动作（模拟内部）。</summary>
    SummonerDemiTrigger,
    /// <summary>召唤师亚灵神能力消耗（模拟内部）。</summary>
    SummonerDemiAbilityConsume,
    /// <summary>召唤师亚灵神循环步进（模拟内部）。</summary>
    SummonerDemiCycleStep,
    /// <summary>召唤师当前激活亚灵神形态（模拟内部）。</summary>
    SummonerActiveDemi,
    /// <summary>召唤师亚灵神能力技可用掩码（模拟内部）。</summary>
    SummonerDemiAbilityMask
}
