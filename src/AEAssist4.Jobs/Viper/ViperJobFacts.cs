namespace AEAssist4.Jobs.Viper;

/// <summary>蝰蛇剑士（7.58 国服）PvE 量谱、解锁等级、状态常数与技能几何。</summary>
public static class ViperJobFacts
{
    /// <summary>
    /// 这份蝰蛇剑士事实与动作表的稳定哈希：等于 <see cref="ComputeFactsHash"/> 的输出，以编译期常量提交。
    /// </summary>
    public const string FactsHash = "6c3b829319c5065937570cbb39cda44d8de6712d83e52840c6ea950330a0fad1";

    public const byte MinLevel = 1;
    public const byte MaxLevel = 100;
    public const byte RattlingCoilCap = 3;
    public const byte BaseRattlingCoilCap = 2;
    public const byte SerpentOfferingCap = 100;
    public const byte ReawakenCost = 50;
    public const byte AnguineTributeCap = 5;
    public const byte BaseAnguineTributeCap = 4;

    public const byte HuntersStingLevel = 5;
    public const byte SecondWindLevel = 8;
    public const byte ReavingFangsLevel = 10;
    public const byte LegSweepLevel = 10;
    public const byte BloodbathLevel = 12;
    public const byte WrithingSnapLevel = 15;
    public const byte SwiftskinsStingLevel = 20;
    public const byte FeintLevel = 22;
    public const byte SteelMawLevel = 25;
    public const byte FinisherLevel = 30;
    public const byte ArmsLengthLevel = 32;
    public const byte ReavingMawLevel = 35;
    public const byte HuntersBiteLevel = 40;
    public const byte SlitherLevel = 40;
    public const byte SwiftskinsBiteLevel = 45;
    public const byte TrueNorthLevel = 50;
    public const byte AoeFinisherLevel = 50;
    public const byte DeathRattleLevel = 55;
    public const byte LastLashLevel = 60;
    public const byte VicewinderLevel = 65;
    public const byte VicepitLevel = 70;
    public const byte MeleeMasteryLevel = 74;
    public const byte TwinfangLevel = 75;
    public const byte TwinfangThreshLevel = 80;
    public const byte UncoiledFuryLevel = 82;
    public const byte MeleeMasteryIILevel = 84;
    public const byte SerpentsIreLevel = 86;
    public const byte EnhancedRattleLevel = 88;
    public const byte ReawakenLevel = 90;
    public const byte UncoiledTwinLevel = 92;
    public const byte OuroborosLevel = 96;
    public const byte EnhancedFeintLevel = 98;
    public const byte LegacyLevel = 100;

    public const long ComboDurationMs = 30_000;
    public const long HonedDurationMs = 60_000;
    public const long BuffDurationMs = 40_000;
    public const long TwinVenomDurationMs = 30_000;
    public const long PoisedDurationMs = 60_000;
    public const long ReawakenedDurationMs = 30_000;
    public const long ReadyToReawakenDurationMs = 30_000;
    public const long FeintDurationMs = 10_000;
    public const long EnhancedFeintDurationMs = 15_000;
    public const long TrueNorthDurationMs = 10_000;
    public const long ArmsLengthDurationMs = 6_000;
    public const long BloodbathDurationMs = 20_000;

    public const int NormalRecastMs = 2500;
    public const int CoilRecastMs = 3000;
    public const int UncoiledRecastMs = 3500;
    public const int ReawakenRecastMs = 2200;
    public const int GenerationRecastMs = 2000;
    public const int OuroborosRecastMs = 3000;
    public const int ViceRecastMs = 40_000;
    public const int SerpentsIreRecastMs = 120_000;

    public const float SwiftscaledHaste = 0.85f;
    public const float HuntersInstinctMultiplier = 1.10f;
    public const float MeleeRange = 3f;
    public const float FollowupRange = 5f;
    public const float FeintRange = 10f;
    public const float RangedReach = 20f;
    public const float CircleRadius = 5f;
    public const float SplashSecondaryMultiplier = 0.25f;

    public const uint FlankstungVenomStatus = 3645;
    public const uint FlanksbaneVenomStatus = 3646;
    public const uint HindstungVenomStatus = 3647;
    public const uint HindsbaneVenomStatus = 3648;
    public const uint GrimhuntersVenomStatus = 3649;
    public const uint GrimskinsVenomStatus = 3650;
    public const uint HuntersVenomStatus = 3657;
    public const uint SwiftskinsVenomStatus = 3658;
    public const uint FellhuntersVenomStatus = 3659;
    public const uint FellskinsVenomStatus = 3660;
    public const uint PoisedForTwinfangStatus = 3665;
    public const uint PoisedForTwinbloodStatus = 3666;
    public const uint HuntersInstinctStatus = 3668;
    public const uint SwiftscaledStatus = 3669;
    public const uint ReawakenedStatus = 3670;
    public const uint ReadyToReawakenStatus = 3671;
    public const uint HonedSteelStatus = 3672;
    public const uint HonedReaversStatus = 3772;
    public const uint FeintStatus = 1195;
    public const uint ArmsLengthStatus = 1209;
    public const uint TrueNorthStatus = 1250;
    public const uint BloodbathStatus = 84;

    /// <summary>
    /// 离线确定性计算蝰蛇剑士公开常量、动作目录、增伤修正、加速时序与 1..100 级动作表的 SHA-256 指纹（小写十六进制）。
    /// </summary>
    public static string ComputeFactsHash() =>
        JobFactsHasher.ComputeHash(
            typeof(ViperJobFacts),
            catalog: ViperActions.Catalog,
            damageModifiers: ViperJobWorld.Damage,
            spellTiming: ViperJobWorld.SharedTiming,
            actionsForLevel: ViperActionTable.ForLevel);
}
