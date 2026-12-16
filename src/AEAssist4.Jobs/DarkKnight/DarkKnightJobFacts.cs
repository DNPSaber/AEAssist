namespace AEAssist4.Jobs.DarkKnight;

/// <summary>暗黑骑士 PvE 状态、等级特性与技能几何。</summary>
public static class DarkKnightJobFacts
{
    /// <summary>
    /// 这份暗黑骑士事实与动作表的稳定哈希：等于 <see cref="ComputeFactsHash"/> 的输出，以编译期常量提交。
    /// Fidelity 的 <c>EveryJobDefinitionExposesAFactsHashMatchingItsOwnFacts</c> 负责离线对账。
    /// </summary>
    public const string FactsHash = "fb68deb73cb0da83c796ec8d962d43bf2e677c7c4ae48949fd116096bcc28769";

    public const byte MinLevel = 1;
    public const byte MaxLevel = 100;
    public const byte BloodCap = 100;
    public const byte BloodCost = 50;
    public const byte BloodComboGain = 20;
    public const byte BloodWeaponBloodGain = 10;
    public const int MpCap = 10_000;
    public const uint DarkArtsMpCost = 3_000;
    public const int ComboMpGain = 600;
    public const int BloodWeaponMpGain = 600;
    public const int CarveAndSpitMpGain = 600;
    public const int DeliriumSingleMpGain = 200;
    public const int DeliriumAoeMpGain = 500;
    public const long DarksideAddMs = 30_000;
    public const long DarksideMaxMs = 60_000;
    public const long ShadowDurationMs = 22_000;
    public const long ShadowMaxMs = 24_000;
    public const byte BloodWeaponStacks = 3;
    public const long BloodWeaponDurationMs = 15_000;
    public const byte DeliriumStacks = 3;
    public const long DeliriumDurationMs = 15_000;
    public const long ScornDurationMs = 30_000;
    public const long SaltedEarthDurationMs = 15_000;
    public const long UnmendShadowstrideReductionMs = 5_000;

    public const byte SyphonStrikeLevel = 2;
    public const byte UnleashLevel = 6;
    public const byte RampartLevel = 8;
    public const byte GritLevel = 10;
    public const byte LowBlowLevel = 12;
    public const byte ProvokeLevel = 15;
    public const byte UnmendLevel = 15;
    public const byte InterjectLevel = 18;
    public const byte ReprisalLevel = 22;
    public const byte SouleaterLevel = 26;
    public const byte FloodOfDarknessLevel = 30;
    public const byte ArmsLengthLevel = 32;
    public const byte BloodWeaponLevel = 35;
    public const byte ShadowWallLevel = 38;
    public const byte EdgeOfDarknessLevel = 40;
    public const byte StalwartSoulLevel = 40;
    public const byte DarkMindLevel = 45;
    public const byte ShirkLevel = 48;
    public const byte LivingDeadLevel = 50;
    public const byte SaltedEarthLevel = 52;
    public const byte ShadowstrideLevel = 54;
    public const byte AbyssalDrainLevel = 56;
    public const byte CarveAndSpitLevel = 60;
    public const byte BloodspillerLevel = 62;
    public const byte QuietusLevel = 64;
    public const byte DarkMissionaryLevel = 66;
    public const byte DeliriumLevel = 68;
    public const byte TheBlackestNightLevel = 70;
    public const byte DarksideMasteryLevel = 74;
    public const byte LivingShadowLevel = 80;
    public const byte OblationLevel = 82;
    public const byte EnhancedUnmendLevel = 84;
    public const byte SaltAndDarknessLevel = 86;
    public const byte ShadowbringerLevel = 90;
    public const byte ShadowedVigilLevel = 92;
    public const byte MeleeMastery2Level = 94;
    public const byte DeliriumComboLevel = 96;
    public const byte EnhancedReprisalLevel = 98;
    public const byte DisesteemLevel = 100;

    public const uint GritStatus = 743;
    public const uint BloodWeaponStatus = 742;
    public const uint Delirium1972Status = 1972;
    public const uint Delirium3836Status = 3836;
    public const uint DarkArtsStatus = 752;
    public const uint ShadowWallStatus = 747;
    public const uint ShadowedVigilStatus = 3835;
    public const uint VigilantStatus = 3902;
    public const uint DarkMindStatus = 746;
    public const uint LivingDeadStatus = 810;
    public const uint WalkingDeadStatus = 811;
    public const uint UndeadRebirthStatus = 3255;
    public const uint SaltedEarthStatus = 749;
    public const uint DarkMissionaryStatus = 1894;
    public const uint TheBlackestNightStatus = 1178;
    public const uint OblationStatus = 2682;
    public const uint ScornStatus = 3837;
    public const uint RampartStatus = 1191;
    public const uint ReprisalStatus = 1193;
    public const uint ArmsLengthStatus = 1209;

    public const float MeleeRange = 3;
    public const float CircleRadius = 5;
    public const float LineLength = 10;
    public const float LineHalfWidth = 2;
    public const float RangedReach = 20;
    public const float ProvokeRange = 25;
    public const float ShirkRange = 25;
    public const float SupportRange = 30;
    public const float MissionaryRadius = 30;

    /// <summary>
    /// 离线确定性计算暗黑骑士公开常量、动作目录与 1..100 级动作表的 SHA-256 指纹（小写十六进制）。
    /// 不在运行期启动路径调用，专供 Fidelity 对账与更新 <see cref="FactsHash"/> 常量。
    /// </summary>
    public static string ComputeFactsHash() =>
        JobFactsHasher.ComputeHash(
            typeof(DarkKnightJobFacts),
            catalog: DarkKnightActions.Catalog,
            damageModifiers: DarkKnightJobWorld.Damage,
            actionsForLevel: DarkKnightActionTable.ForLevel);
}
