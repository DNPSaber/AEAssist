using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Jobs.Bard;

/// <summary>
/// 诗人量谱的数值事实，唯一声明处：量谱模型与事实导出器都读这一份。
/// 出处见各成员注释（官方 Job Guide 7.5、xivanalysis 状态表、真机日志与本仓知识文档）；
/// 改数必须同时改出处，否则审计无从判断谁对。
/// </summary>
public static class BardGaugeFacts
{
    /// <summary>灵魂之声上限。出处：官方职业技能表 Apex Arrow 的灵魂之声条（0..100）。</summary>
    public const int MaxSoulVoice = 100;

    /// <summary>诗心上限按当前战歌分：军神 4、放浪神 3、贤者 0（不显示层数）。出处：客户端"最大档数"说明。</summary>
    public static int MaxRepertoireFor(BardSong song) => song switch
    {
        BardSong.ArmysPaeon => 4,
        BardSong.WanderersMinuet => 3,
        _ => 0
    };

    /// <summary>Army's Muse 的速度曲线：1/2/3/4 层分别加速 1% / 2% / 4% / 12%（不是每层 3%）。返回 0 表示无加速。</summary>
    public static float MuseSpeedFor(int stacks) => MuseSpeedPercentFor(stacks) / 100f;

    /// <summary>同一条曲线的百分数形态 {1, 2, 4, 12}，下标 0 = 1 层。</summary>
    /// <remarks>发布整数而非比例：<c>0.01f</c> 写成 JSON 是 <c>0.009999999776482582</c>，百分数逐位可比、好审计。</remarks>
    public static ReadOnlySpan<int> MuseSpeedPercentByStack => [1, 2, 4, 12];

    /// <summary>按层数取那条曲线的百分数；超出 1..4 返回 0。</summary>
    public static int MuseSpeedPercentFor(int stacks) =>
        stacks >= 1 && stacks <= MuseSpeedPercentByStack.Length
            ? MuseSpeedPercentByStack[stacks - 1]
            : 0;

    /// <summary>Army's Muse 的持仓时长（10 秒，官方词条）。</summary>
    public const long MuseDurationMs = 10_000;

    /// <summary>Army's Muse 的层数上限（4 层）。</summary>
    public const int MuseMaxStacks = 4;

    /// <summary>Army's Ethos 的持仓时长（30 秒，官方词条）。只存层数、不给速度，不进速度乘子。</summary>
    public const long EthosDurationMs = 30_000;

    /// <summary>Soul Voice 特性（80 级，官方 7.5 原文）：每次获得诗心 +5 灵魂之声。</summary>
    public const int SoulVoicePerRepertoire = 5;

    /// <summary>Soul Voice 特性解锁等级。</summary>
    public const byte SoulVoiceLevel = 80;

    /// <summary>九天连箭触发诗心的特性解锁等级。</summary>
    public const byte EnhancedEmpyrealArrowLevel = 68;

    /// <summary>战歌自身的判定节拍：3 秒一次。出处：真机实测（起唱/换歌时相位归零）。</summary>
    public const long SongProcIntervalMs = 3_000;

    /// <summary>诗心判定的成功率千分比（800 = 80 %）。取真机实测值，是裁决的唯一真相。</summary>
    /// <remarks>
    /// 裁决走 <see cref="SimulatedProcSampler"/> 的独立伯努利，均值/方差/连击长度都由它决定；
    /// <see cref="ProcCycleLength"/> / <see cref="ProcSuccessesPerCycle"/> 只为导出保留，不参与裁决。
    /// </remarks>
    public const int ProcPermille = 800;

    /// <summary>诗心判定的确定性节拍：每 5 次判定中前 4 次给诗心。</summary>
    /// <remarks>仅供 <c>facts.json</c> 导出；去掉会让导出链断掉。这是长期频率近似，不是概率，消费方不许当 0.8 去乘。</remarks>
    public const int ProcCycleLength = 5;

    /// <summary>上面那个网格里给诗心的次数（4/5）。不参与裁决，理由见 <see cref="ProcCycleLength"/>。</summary>
    public const int ProcSuccessesPerCycle = 4;

    /// <summary>贤者的叙事谣给的诗心不加层数，效果是即时把碎心箭那一组（复唱组 9）的复唱提前。</summary>
    public const int HeartbreakRecastGroup = 9;

    /// <summary>上面那条复唱提前的量：7 500 ms。</summary>
    public const long BalladRecastReductionMs = 7_500;

    // 下面四个是职业时间事实的手写源（与 `BardJobFacts` 保持同步，对账由测试钉住）。

    /// <summary>战歌持续时长（45 秒）。出处：官方三首战歌 Duration 45 s。</summary>
    public const long SongDurationMs = 45_000;

    /// <summary>三首战歌的复唱周期（120 秒）。出处：三首歌 recast 各 120 s。</summary>
    public const long SongCycleMs = 120_000;

    /// <summary>DoT 一跳的间隔（3 秒）。出处：官方 DoT 每 3 s 结算。</summary>
    public const long DotTickMs = 3_000;

    /// <summary>一条 DoT 的完整时长（45 秒，15 跳）。出处：Caustic Bite / Stormbite 45 s。</summary>
    public const long DotDurationMs = 45_000;
}
