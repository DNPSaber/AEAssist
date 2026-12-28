namespace AEAssist4.Jobs.Beastmaster;

/// <summary>驯兽师（1–50 级限定职业）国服 7.56/7.58 PvE 量谱、解锁等级、状态与几何常数。</summary>
public static class BeastmasterJobFacts
{
    /// <summary>
    /// 驯兽师职业事实与动作表的稳定哈希：等于 <see cref="ComputeFactsHash"/> 的输出。
    /// </summary>
    public const string FactsHash = "9fc05814ed666493747440f0393555574a28dcdd864a52e24f64037511c0d1e5";

    public const byte MinLevel = 1;
    public const byte MaxLevel = 50;

    // ── 量谱上界与阈值 ─────────────────────────────────────────────────
    public const byte TpCap = 250;
    public const byte PetTpCap = 250;
    public const byte TpCost = 100;
    public const byte PetTpCost = 100;
    public const byte BattlehornCap = 3;
    public const byte AffinityCap = 6;
    public const byte ChainCountCap = 10;
    public const byte InstinctStackCap = 3;

    // ── 连击与技力恢复常数 ─────────────────────────────────────────────
    public const byte SmashTpGain = 25;
    public const byte SmashPetTpGain = 25;
    public const byte BiteComboTpGain = 35;
    public const byte BiteComboPetTpGain = 35;
    public const byte BiteOffComboTpGain = 10;
    public const byte BiteOffComboPetTpGain = 10;
    public const byte ShieldSplitterComboTpGain = 40;
    public const byte ShieldSplitterComboPetTpGain = 40;
    public const byte ShieldSplitterOffComboTpGain = 10;
    public const byte ShieldSplitterOffComboPetTpGain = 10;
    public const byte EncouragementBaseTp = 40;
    public const byte EncouragementPerStackTp = 70;
    public const byte CheeringBasePetTp = 30;
    public const byte CheeringPerStackPetTp = 70;

    // ── 解锁等级 ───────────────────────────────────────────────────────
    public const byte BiteLevel = 2;
    public const byte MountainBusterLevel = 4;
    public const byte FinalStingLevel = 6;
    public const byte ColdWindLevel = 8;
    public const byte SignatureMoveLevel = 8;
    public const byte Battlehorn2Level = 10;
    public const byte ShieldSplitterLevel = 12;
    public const byte SpinningAxeLevel = 14;
    public const byte GaleAxeLevel = 16;
    public const byte ReleaseLevel = 18;
    public const byte Battlehorn3Level = 20;
    public const byte BorrowLevel = 22;
    public const byte BeastTechLevel = 22;
    public const byte ShieldBashLevel = 24;
    public const byte EncouragementLevel = 28;
    public const byte CheeringLevel = 40;

    // ── 动作威力、射程与复唱 ───────────────────────────────────────────
    public const int SmashPotency = 400;
    public const int BiteBasePotency = 260;
    public const int BiteComboPotency = 500;
    public const int ShieldSplitterBasePotency = 280;
    public const int ShieldSplitterComboPotency = 600;
    public const int InstinctualBasePotency = 400;
    public const int InstinctualFullTpPotency = 1000;
    /// <summary>强化斧对首个目标的基础威力。</summary>
    public const int UpgradedInstinctualPotency = 1200;
    public const int CollaborationTier1BonusPotency = 350;
    public const int CollaborationTier2BonusPotency = 600;
    public const int SignatureMoveBasePotency = 700;
    public const int ReleasePotency = 350;
    public const int BeastTechPotency = 320;
    public const int FinalStingPotency = 1000;
    public const int ShieldBashPotency = 150;
    public const int CapturePotency = 100;

    public const float MeleeRange = 3f;
    /// <summary>强化斧圆形攻击的选敌距离上限。</summary>
    public const float UpgradedInstinctualRange = 25f;
    /// <summary>强化斧圆形攻击的伤害半径。</summary>
    public const float UpgradedInstinctualRadius = 6f;
    /// <summary>灾祸天翔的直线攻击距离。</summary>
    public const float UpgradedGaleAxeRange = 10f;
    /// <summary>灾祸天翔直线攻击区域的半宽。</summary>
    public const float UpgradedGaleAxeHalfWidth = 1.5f;
    public const float CaptureRange = 10f;
    public const float ShieldBashRange = 20f;
    public const float ShieldBashRadius = 6f;
    public const float FinalStingRange = 25f;
    public const float FinalStingRadius = 8f;
    public const float SignatureMoveRange = 30f;
    public const float InspectRange = 30f;

    public const int NormalRecastMs = 2_500;
    public const int BattlehornCastMs = 1_000;
    public const int BattlehornRecastMs = 2_000;
    public const int InspectRecastMs = 3_000;
    public const int SignatureMoveRecastMs = 3_000;
    public const int InstinctualRecastMs = 5_000;
    public const int FinalStingRecastMs = 10_000;
    public const int ReleaseRecastMs = 30_000;
    public const int BorrowRecastMs = 30_000;
    public const int ShieldBashRecastMs = 60_000;
    public const int EncouragementRecastMs = 120_000;
    public const int CheeringRecastMs = 120_000;
    public const ushort InstinctualRecastGroup = 15;

    public const long ComboDurationMs = 30_000;
    public const long AffinityDurationMs = 7_000;
    public const long KinshipDurationMs = 30_000;
    public const long BorrowedInstinctDurationMs = 90_000;
    public const long BeastSkinDurationMs = 15_000;
    public const long CapturableDurationMs = 120_000;

    // ── 状态 ID（7.58 statuses.json）───────────────────────────────────
    public const uint AffinityVolantStatus = 4595;       // 兽心技一式·翔
    public const uint AffinityRampantStatus = 4596;      // 兽心技一式·猛
    public const uint AffinityDurantStatus = 4597;       // 兽心技一式·坚
    public const uint AffinityEldritchStatus = 4598;     // 兽心技一式·魔
    public const uint CollaborationLifeStatus = 4599;    // 兽心技二式·生息
    public const uint CollaborationRuinStatus = 4600;    // 兽心技二式·死灭
    public const uint KinshipStatus = 4601;              // 人兽同调

    public const uint InstinctBeastStatus = 4602;        // 百兽本能
    public const uint InstinctBugStatus = 4603;          // 百虫本能
    public const uint InstinctWingStatus = 4604;         // 有翼本能
    public const uint InstinctPlantStatus = 4605;        // 草木本能
    public const uint InstinctAquaticStatus = 4606;      // 水栖本能
    public const uint InstinctScaleStatus = 4607;        // 甲鳞本能
    public const uint InstinctCursedStatus = 4608;       // 咒具本能
    public const uint InstinctUndeadStatus = 4609;       // 死尸本能

    public const uint BugSkinStatus = 4620;              // 百虫肤
    public const uint BeastSkinStatus = 4621;            // 百兽肤
    public const uint PlantSeedStatus = 4622;            // 草木播种
    public const uint ScaleSkinStatus = 4623;            // 甲鳞肤
    public const uint CapturePrepStatus = 4624;          // 捕获
    public const uint CapturableDebuffStatus = 4626;     // 待捕获

    /// <summary>
    /// 离线确定性计算驯兽师公开常量、动作目录与 1..100 级动作表的 SHA-256 指纹（小写十六进制）。
    /// </summary>
    public static string ComputeFactsHash() =>
        JobFactsHasher.ComputeHash(
            typeof(BeastmasterJobFacts),
            catalog: BeastmasterActions.Catalog,
            damageModifiers: BeastmasterJobWorld.Damage,
            actionsForLevel: BeastmasterActionTable.ForLevel);
}
