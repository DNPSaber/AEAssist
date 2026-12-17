namespace AEAssist4.Jobs.Monk;

/// <summary>国服 7.58 武僧 PvE 状态、等级特性、射程、威力与机制常数。</summary>
public static class MonkJobFacts
{
    /// <summary>
    /// 这份武僧事实与动作表的稳定哈希：等于 <see cref="ComputeFactsHash"/> 的输出，以编译期常量提交。
    /// </summary>
    public const string FactsHash = "fb902071a3af3e75554aebc0c8afb010a942837ccf3dd6faab4a34a81c6e1ebe";

    public const byte MinLevel = 1;
    public const byte MaxLevel = 100;

    public const byte ChakraCap = 5;
    public const byte BrotherhoodChakraCap = 10;
    public const byte ChakraCost = 5;
    public const byte BeastChakraCount = 3;
    public const byte OpoOpoFuryCap = 1;
    public const byte RaptorFuryCap = 1;
    public const byte CoeurlFuryCap = 2;
    public const byte PerfectBalanceStacks = 3;

    public const byte TrueStrikeLevel = 4;
    public const byte SnapPunchLevel = 6;
    public const byte SecondWindLevel = 8;
    public const byte LegSweepLevel = 10;
    public const byte BloodbathLevel = 12;
    public const byte SteelPeakLevel = 15;
    public const byte TwinSnakesLevel = 18;
    public const byte FeintLevel = 22;
    public const byte ArmOfTheDestroyerLevel = 26;
    public const byte DemolishLevel = 30;
    public const byte RockbreakerLevel = 30;
    public const byte ArmsLengthLevel = 32;
    public const byte ThunderclapLevel = 35;
    public const byte HowlingFistLevel = 40;
    public const byte MantraLevel = 42;
    public const byte FourPointFuryLevel = 45;
    public const byte DragonKickLevel = 50;
    public const byte PerfectBalanceLevel = 50;
    public const byte TrueNorthLevel = 50;
    public const byte FormShiftLevel = 52;
    public const byte ForbiddenChakraLevel = 54;
    public const byte MasterfulBlitzLevel = 60;
    public const byte RiddleOfEarthLevel = 64;
    internal const byte DeepMeditationLevel = 38;
    public const byte RiddleOfFireLevel = 68;
    public const byte BrotherhoodLevel = 70;
    public const byte RiddleOfWindLevel = 72;
    public const byte EnlightenmentLevel = 74;
    public const byte DeepMeditationIILevel = 74;
    internal const byte EnhancedBrotherhoodLevel = 88;
    public const byte SixSidedStarLevel = 80;
    public const byte ShadowOfTheDestroyerLevel = 82;
    public const byte MeleeMasteryLevel = 84;
    public const byte RisingPhoenixLevel = 86;
    public const byte PhantomRushLevel = 90;
    public const byte BeastChakraMasteryLevel = 92;
    public const byte MeleeMasteryIILevel = 94;
    public const byte WindsReplyLevel = 96;
    public const byte EnhancedFeintLevel = 98;
    public const byte FiresReplyLevel = 100;

    public const uint BootshineId = 53;
    public const uint TrueStrikeId = 54;
    public const uint SnapPunchId = 56;
    public const uint TwinSnakesId = 61;
    public const uint ArmOfTheDestroyerId = 62;
    public const uint MantraId = 65;
    public const uint DemolishId = 66;
    public const uint PerfectBalanceId = 69;
    public const uint RockbreakerId = 70;
    public const uint DragonKickId = 74;
    public const uint TornadoKickId = 3543;
    public const uint ElixirFieldId = 3545;
    public const uint ForbiddenChakraId = 3547;
    public const uint FormShiftId = 4262;
    public const uint RiddleOfEarthId = 7394;
    public const uint RiddleOfFireId = 7395;
    public const uint BrotherhoodId = 7396;
    public const uint FourPointFuryId = 16473;
    public const uint EnlightenmentId = 16474;
    public const uint SixSidedStarId = 16476;
    public const uint SteelPeakId = 25761;
    public const uint ThunderclapId = 25762;
    public const uint HowlingFistId = 25763;
    public const uint MasterfulBlitzId = 25764;
    public const uint CelestialRevolutionId = 25765;
    public const uint RiddleOfWindId = 25766;
    public const uint ShadowOfTheDestroyerId = 25767;
    public const uint RisingPhoenixId = 25768;
    public const uint PhantomRushId = 25769;
    public const uint FlintStrikeId = 25882;
    public const uint SteeledMeditationId = 36940;
    public const uint InspiritedMeditationId = 36941;
    public const uint ForbiddenMeditationId = 36942;
    public const uint EnlightenedMeditationId = 36943;
    public const uint EarthsReplyId = 36944;
    public const uint LeapingOpoId = 36945;
    public const uint RisingRaptorId = 36946;
    public const uint PouncingCoeurlId = 36947;
    public const uint ElixirBurstId = 36948;
    public const uint WindsReplyId = 36949;
    public const uint FiresReplyId = 36950;
    public const uint SecondWindId = 7541;
    public const uint BloodbathId = 7542;
    public const uint TrueNorthId = 7546;
    public const uint ArmsLengthId = 7548;
    public const uint FeintId = 7549;
    public const uint LegSweepId = 7863;

    public const uint BloodbathStatus = 84;
    public const uint MantraStatus = 102;
    public const uint OpoOpoFormStatus = 107;
    public const uint RaptorFormStatus = 108;
    public const uint CoeurlFormStatus = 109;
    public const uint PerfectBalanceStatus = 110;
    public const uint RiddleOfEarthStatus = 1179;
    public const uint EarthsResolveStatus = 1180;
    public const uint RiddleOfFireStatus = 1181;
    public const uint MeditativeBrotherhoodStatus = 1182;
    public const uint BrotherhoodStatus = 1185;
    public const uint FeintStatus = 1195;
    public const uint ArmsLengthStatus = 1209;
    public const uint TrueNorthStatus = 1250;
    public const uint FormlessFistStatus = 2513;
    public const uint SixSidedStarStatus = 2514;
    public const uint RiddleOfWindStatus = 2687;
    public const uint EarthsRuminationStatus = 3841;
    public const uint WindsRuminationStatus = 3842;
    public const uint FiresRuminationStatus = 3843;

    // 仅在离线模拟世界内部标记"双命轮同时开启"（因公开契约 MonkNadi 仅定义 None/Lunar/Solar 三值）。
    internal const uint SimulatedBothNadiStatus = 900_001;

    public const float MeleeRange = 3f;
    public const float CircleRadius = 5f;
    public const float EnlightenmentLineLength = 10f;
    public const float EnlightenmentLineHalfWidth = 2f;
    public const float FeintRange = 10f;
    public const float ThunderclapRange = 20f;
    public const float FiresReplyRange = 20f;
    public const float MantraRadius = 30f;
    public const float BrotherhoodRadius = 30f;
    public const float BlitzFalloffMultiplier = 0.65f;

    public const int BaseGcdMs = 2_500;
    public const int SixSidedStarRecastMs = 5_000;
    public const int MeditationRecastMs = 1_000;
    public const int ChakraRecastMs = 1_000;
    public const int FormDurationMs = 30_000;
    public const int BlitzDurationMs = 20_000;
    public const int PerfectBalanceDurationMs = 20_000;
    public const int PerfectBalanceRecastMs = 40_000;
    public const int RiddleOfFireDurationMs = 20_000;
    public const int RiddleOfFireRecastMs = 60_000;
    public const int BrotherhoodDurationMs = 20_000;
    public const int BrotherhoodRecastMs = 120_000;
    public const int RiddleOfWindDurationMs = 15_000;
    public const int RiddleOfWindRecastMs = 90_000;
    public const int RiddleOfEarthDurationMs = 10_000;
    public const int RiddleOfEarthRecastMs = 120_000;
    public const int EarthsRuminationDurationMs = 30_000;
    public const int MantraDurationMs = 15_000;
    public const int MantraRecastMs = 90_000;
    public const int TrueNorthDurationMs = 10_000;
    public const int TrueNorthRecastMs = 45_000;
    public const int FeintDurationMs = 10_000;
    public const int EnhancedFeintDurationMs = 15_000;
    public const int FeintRecastMs = 90_000;
    public const int ArmsLengthDurationMs = 6_000;
    public const int ArmsLengthRecastMs = 120_000;

    public const int FuryOpoRaptorBonusPotency = 200;
    public const int FuryCoeurlBonusPotency = 150;
    public const int SixSidedStarBonusPerChakra = 80;
    public const float RiddleOfFireDamageMultiplier = 1.15f;
    public const float BrotherhoodDamageMultiplier = 1.05f;

    /// <summary>
    /// 离线确定性计算武僧公开常量、动作目录、增伤修正与 1..100 级动作表的 SHA-256 指纹（小写十六进制）。
    /// 不在运行期启动路径调用，专供离线对账与更新 <see cref="FactsHash"/> 常量。
    /// </summary>
    public static string ComputeFactsHash() =>
        JobFactsHasher.ComputeHash(
            typeof(MonkJobFacts),
            catalog: MonkActions.Catalog,
            damageModifiers: MonkJobWorld.Damage,
            actionsForLevel: MonkActionTable.ForLevel);
}
