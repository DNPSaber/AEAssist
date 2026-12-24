using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Jobs.Summoner;

/// <summary>国服 7.58 召唤师 PvE 量谱、解锁等级、动作 ID 与状态常数。</summary>
public static class SummonerJobFacts
{
    /// <summary>
    /// 这份召唤师事实与动作表的稳定哈希：等于 <see cref="ComputeFactsHash"/> 的输出，以编译期常量提交。
    /// </summary>
    public const string FactsHash = "6a80fd24b67a8d6206ea4e33eac047e3b2e45d049adafe9034d72e9ab9bb5538";

    public const byte MinLevel = 1;
    public const byte MaxLevel = 100;
    public const byte AetherflowCap = 2;
    public const byte IfritAttunementCap = 2;
    public const byte TitanAttunementCap = 4;
    public const byte GarudaAttunementCap = 4;
    public const byte MaxAttunementCap = 4;

    public const byte SummonCarbuncleLevel = 2;
    public const byte RadiantAegisLevel = 2;
    public const byte PhysickLevel = 4;
    public const byte AetherchargeLevel = 6;
    public const byte SummonRubyLevel = 6;
    public const byte AddleLevel = 8;
    public const byte EnergyDrainLevel = 10;
    public const byte FesterLevel = 10;
    public const byte ResurrectionLevel = 12;
    public const byte LucidLevel = 14;
    public const byte SummonTopazLevel = 15;
    public const byte SwiftcastLevel = 18;
    public const byte SummonEmeraldLevel = 22;
    public const byte OutburstLevel = 26;
    public const byte RuinIILevel = 30;
    public const byte SummonIfritLevel = 30;
    public const byte SummonTitanLevel = 35;
    public const byte PainflareLevel = 40;
    public const byte SurecastLevel = 44;
    public const byte SummonGarudaLevel = 45;
    public const byte EnkindleGemLevel = 50;
    public const byte EnergySiphonLevel = 52;
    public const byte RuinIIILevel = 54;
    public const byte DreadwyrmTranceLevel = 58;
    public const byte DeathflareLevel = 60;
    public const byte RuinIVLevel = 62;
    public const byte SearingLightLevel = 66;
    public const byte SummonBahamutLevel = 70;
    public const byte RiteLevel = 72;
    public const byte TriDisasterLevel = 74;
    public const byte SummonPhoenixLevel = 80;
    public const byte CatastropheLevel = 82;
    public const byte EnhancedGemLevel = 84;
    public const byte ElementalMasteryLevel = 86;
    public const byte EnhancedRadiantAegisLevel = 88;
    public const byte SummonIILevel = 90;
    public const byte NecrotizeLevel = 92;
    public const byte EnhancedSwiftcastLevel = 94;
    public const byte EnhancedPotencyLevel = 94;
    public const byte SearingFlashLevel = 96;
    public const byte EnhancedAddleLevel = 98;
    public const byte SolarBahamutLevel = 100;
    public const byte LuxSolarisLevel = 100;

    public const uint RuinIIId = 172;
    public const uint RuinIIIId = 3579;
    public const uint TriDisasterId = 25826;
    public const uint NecrotizeId = 36990;
    public const uint SummonIfritId = 25805;
    public const uint SummonIfritIIId = 25838;
    public const uint SummonTitanId = 25806;
    public const uint SummonTitanIIId = 25839;
    public const uint SummonGarudaId = 25807;
    public const uint SummonGarudaIIId = 25840;

    public const float AttackRange = 25f;
    public const float MeleeRange = 3f;
    public const float SupportRange = 30f;
    public const float SplashRadius = 5f;
    public const float UmbralFlareRadius = 8f;
    public const float SearingLightRadius = 30f;
    public const float LuxSolarisRadius = 15f;

    public const int NormalRecastMs = 2500;
    public const int NormalCastMs = 1500;
    public const int RubyCastMs = 2800;
    public const int RubyRecastMs = 3000;
    public const int EmeraldRecastMs = 1500;
    public const int SlipstreamCastMs = 3000;
    public const int SlipstreamRecastMs = 3500;
    public const int DemiRecastMs = 60_000;
    public const int DemiDurationMs = 15_500;
    public const int MaxSummonRemainingMs = 20_000;
    public const int AttunementDurationMs = 30_000;
    public const int SearingLightDurationMs = 20_000;
    public const int SearingLightRecastMs = 120_000;
    public const int SearingFlashDurationMs = 30_000;
    public const int LuxSolarisDurationMs = 30_000;
    public const int RadiantAegisDurationMs = 30_000;
    public const int RadiantAegisRecastMs = 60_000;
    public const int EnergyDrainRecastMs = 60_000;
    public const int FurtherRuinDurationMs = 60_000;
    public const int AddleDurationMs = 10_000;
    public const int EnhancedAddleDurationMs = 15_000;
    public const int AddleRecastMs = 90_000;
    public const int SwiftcastDurationMs = 10_000;
    public const int LucidDurationMs = 21_000;
    public const int SurecastDurationMs = 6_000;
    public const int SlipstreamDotDurationMs = 15_000;
    public const int RekindleDurationMs = 30_000;

    public const uint FurtherRuinStatus = 2701;
    public const uint RadiantAegisStatus = 2702;
    public const uint SearingLightStatus = 2703;
    public const uint RekindleStatus = 2704;
    public const uint SlipstreamGroundStatus = 2706;
    public const uint IfritsFavorStatus = 2724;
    public const uint GarudasFavorStatus = 2725;
    public const uint TitansFavorStatus = 2853;
    public const uint SearingFlashReadyStatus = 3873;
    public const uint LuxSolarisReadyStatus = 3874;
    public const uint CrimsonStrikeReadyStatus = 4403;
    public const uint SurecastStatus = 160;
    public const uint SwiftcastStatus = 167;
    public const uint AddleStatus = 1203;
    public const uint LucidStatus = 1204;
    public const uint RaisePendingStatus = 148;

    /// <summary>
    /// 离线确定性计算召唤师公开常量、动作目录、团辅增伤与 1..100 级动作表的 SHA-256 指纹（小写十六进制）。
    /// </summary>
    public static string ComputeFactsHash() =>
        JobFactsHasher.ComputeHash(
            typeof(SummonerJobFacts),
            catalog: SummonerActions.Catalog,
            damageModifiers: SummonerJobWorld.SearingLightModifiers,
            actionsForLevel: SummonerActionTable.ForLevel);
}
