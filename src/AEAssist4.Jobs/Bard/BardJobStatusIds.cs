namespace AEAssist4.Jobs.Bard;

/// <summary>诗人及远敏通用状态 ID 唯一事实源（DoT、增伤/发动率、proc 与团减互斥状态）。</summary>
public static class BardJobStatusIds
{
    /// <summary>强化药（爆发药状态，30 秒）。</summary>
    public const uint Potion = 49;

    /// <summary>毒咬箭 DoT（低级形态）。</summary>
    public const uint VenomousBite = 124;

    /// <summary>猛者强击（自身伤害 +15%）。</summary>
    public const uint RagingStrikes = 125;

    /// <summary>纷乱箭（单体会打 3 段，影噬箭/广域齐射提档）。</summary>
    public const uint Barrage = 128;

    /// <summary>风蚀箭 DoT（低级形态）。</summary>
    public const uint Windbite = 129;

    /// <summary>战斗之声（直击发动率 +20%）。</summary>
    public const uint BattleVoice = 141;

    /// <summary>烈毒咬箭 DoT。</summary>
    public const uint CausticBite = 1_200;

    /// <summary>狂风蚀箭 DoT。</summary>
    public const uint Stormbite = 1_201;

    /// <summary>大地神的抒情恋歌（自身受疗效果提高）。</summary>
    public const uint NaturesMinne = 1_202;

    /// <summary>亲疏自行（防击退与减速反制）。</summary>
    public const uint ArmsLength = 1_209;

    /// <summary>防守之桑巴（舞者远敏团减，与行吟/策动互斥）。</summary>
    public const uint ShieldSamba = 1_826;

    /// <summary>行吟（诗人远敏团减，与策动/防守之桑巴互斥）。</summary>
    public const uint Troubadour = 1_934;

    /// <summary>策动（机工远敏团减，与行吟/防守之桑巴互斥）。</summary>
    public const uint Tactician = 1_951;

    /// <summary>放浪神的小步舞曲团辅状态（暴击率 +2%）。</summary>
    public const uint WanderersMinuet = 2_216;

    /// <summary>贤者的叙事谣团辅状态（伤害 +1%）。</summary>
    public const uint MagesBallad = 2_217;

    /// <summary>军神的赞美歌团辅状态（直击率 +3%）。</summary>
    public const uint ArmysPaeon = 2_218;

    /// <summary>爆裂箭预备。</summary>
    public const uint BlastArrowReady = 2_692;

    /// <summary>光明神的最终乐章自身标记状态。</summary>
    public const uint RadiantFinaleSelf = 2_722;

    /// <summary>光明神的最终乐章增伤（按尾声层数 2%/层）。</summary>
    public const uint RadiantFinale = 2_964;

    /// <summary>鹰眼（直击 proc）。</summary>
    public const uint HawksEye = 3_861;

    /// <summary>共鸣箭预备。</summary>
    public const uint ResonantArrowReady = 3_862;

    /// <summary>返场余音预备（层数即尾声种类数）。</summary>
    public const uint RadiantEncoreReady = 3_863;
}
