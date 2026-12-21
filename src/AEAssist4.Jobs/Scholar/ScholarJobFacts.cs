namespace AEAssist4.Jobs.Scholar;

/// <summary>国服 PvE 学者状态、等级特性与量谱机制常数。</summary>
public static class ScholarJobFacts
{
    /// <summary>
    /// 这份学者事实与动作表的稳定哈希：等于 <see cref="ComputeFactsHash"/> 的输出，以编译期常量提交。
    /// </summary>
    public const string FactsHash = "1838a9dd6db229c5318736b99dda7d0e40c89add33e4c0b038675a702bb59fe0";

    public const byte MinLevel = 1;
    public const byte MaxLevel = 100;
    public const byte AetherflowCap = 3;
    public const byte FairyGaugeCap = 100;
    public const byte FairyGaugeGain = 10;
    public const long SeraphMaxDurationMs = 22_000;
    public const byte SummonEosLevel = 4;
    public const byte AetherflowLevel = 45;
    public const byte ArtOfWarLevel = 46;
    public const byte FairyGaugeLevel = 70;
    public const byte BiolysisLevel = 72;
    public const byte SeraphLevel = 80;
    public const byte ArtOfWarIILevel = 82;
    public const byte BanefulImpactionLevel = 92;
    public const byte EnhancedBiolysisLevel = 94;
    public const byte ConcitationLevel = 96;
    public const byte SeraphismLevel = 100;

    public const uint BioStatus = 179;
    public const uint BioIIStatus = 189;
    public const uint BiolysisStatus = 1895;
    public const uint ChainStratagemStatus = 1221;
    public const uint ChainStratagemAuraStatus = 1406;
    public const uint ImpactImminentStatus = 3882;
    public const uint BanefulImpactionStatus = 3883;

    public const uint GalvanizeStatus = 297;
    public const uint CatalyzeStatus = 1918;
    public const uint SacredSoilAuraStatus = 298;
    public const uint SacredSoilStatus = 299;
    public const uint SacredSoilCasterStatus = 1944;
    public const uint WhisperingDawnStatus = 315;
    public const uint FeyIlluminationStatus = 317;
    public const uint SeraphicIlluminationStatus = 1875;
    public const uint DissipationStatus = 791;
    public const uint EmergencyTacticsStatus = 792;
    public const uint ExcogitationStatus = 1220;
    public const uint FeyUnionCasterStatus = 1222;
    public const uint FeyUnionTargetStatus = 1223;
    public const uint RecitationStatus = 1896;
    public const uint SeraphicVeilStatus = 1917;
    public const uint ProtractionStatus = 2710;
    public const uint DesperateMeasuresStatus = 2711;
    public const uint ExpedienceStatus = 2712;
    public const uint SeraphismStatus = 3884;

    public const uint SwiftcastStatus = 167;
    public const uint LucidDreamingStatus = 1204;
    public const uint SurecastStatus = 160;
    public const uint RaisePendingStatus = 148;

    public const uint BroilId = 3584;
    public const uint BroilIIId = 7435;
    public const uint BroilIIIId = 16541;
    public const uint BroilIVId = 25865;
    public const uint BioIIId = 17865;
    public const uint BiolysisId = 16540;
    public const uint ArtOfWarIIId = 25866;
    public const uint ConcitationId = 37013;
    public const uint ManifestationId = 37015;
    public const uint AccessionId = 37016;
    public const uint SeraphismEmergencyTacticsId = 37037;
    public const uint DissolveUnionId = 7869;
    public const uint ResurrectionId = 173;
    public const uint SwiftcastId = 7561;
    public const uint LucidDreamingId = 7562;

    public const float AttackRange = 25;
    public const float HealRange = 30;
    public const float GroupHealRadius = 20;
    public const float SacredSoilRadius = 15;
    public const float ArtOfWarRadius = 5;
    public const float BanefulImpactionRadius = 5;
    public const float FairyBuffRadius = 30;
    public const float FairyHealRadius = 20;

    /// <summary>
    /// 离线确定性计算学者公开常量、动作目录、时序与 1..100 级动作表的 SHA-256 指纹（小写十六进制）。
    /// 不在运行期启动路径调用，专供对账与更新 <see cref="FactsHash"/> 常量。
    /// </summary>
    public static string ComputeFactsHash() =>
        JobFactsHasher.ComputeHash(
            typeof(ScholarJobFacts),
            catalog: ScholarActions.Catalog,
            damageModifiers: ScholarJobWorld.Damage,
            spellTiming: ScholarJobWorld.SpellTiming,
            actionsForLevel: ScholarActionTable.ForLevel);
}
