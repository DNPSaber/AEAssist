namespace AEAssist4.Jobs.Astrologian;

/// <summary>国服 7.58 占星术士 PvE 状态、等级特性、射程与机制常数。</summary>
public static class AstrologianJobFacts
{
    /// <summary>
    /// 这份占星术士事实与动作表的稳定哈希：等于 <see cref="ComputeFactsHash"/> 的输出，以编译期常量提交。
    /// </summary>
    public const string FactsHash = "641c551dc2219940ae05f25416e920941f3f36c3a01c3ac1fab569e7992c69cd";

    public const byte MinLevel = 1;
    public const byte MaxLevel = 100;
    public const byte DrawLevel = 30;
    public const byte HyperLightspeedLevel = 68;
    public const byte MinorArcanaLevel = 70;
    public const byte EssentialDignityTwoChargesLevel = 78;
    public const byte EssentialDignityThreeChargesLevel = 98;
    public const byte CelestialIntersectionTwoChargesLevel = 88;
    public const byte OracleLevel = 92;
    public const byte MagickMasteryLevel = 94;
    public const byte HeliosConjunctionLevel = 96;
    public const byte SunSignLevel = 100;

    public const byte CardSlotCap = 8;
    public const byte ActiveDrawCap = 1;

    public const float AttackRange = 25f;
    public const float HealRange = 30f;
    public const float GravityRadius = 8f;
    public const float OracleRadius = 5f;
    public const float GroupHealRadius = 20f;
    public const float EarthlyStarRadius = 20f;
    public const float DivinationRadius = 30f;
    public const float CollectiveUnconsciousRadius = 30f;
    public const float SunSignRadius = 30f;
    public const float HoroscopeRadius = 30f;
    public const float MinorArcanaRadius = 20f;
    public const float MacrocosmosRadius = 20f;

    public const long GcdRecastMs = 2500;
    public const long SpellCastMs = 1500;
    public const long RaiseCastMs = 8000;
    public const long LightspeedCastReductionMs = 2500;
    public const long DotDurationMs = 30_000;
    public const long LightspeedDurationMs = 15_000;
    public const long DivinationDurationMs = 20_000;
    public const long DiviningDurationMs = 30_000;
    public const long CardDurationMs = 15_000;
    public const long SpireDurationMs = 30_000;
    public const long EarthlyDominanceDurationMs = 10_000;
    public const long GiantDominanceDurationMs = 10_000;
    public const long EarthlyStarTotalDurationMs = 20_000;
    public const long AspectedHotDurationMs = 15_000;
    public const long CelestialOppositionDurationMs = 15_000;
    public const long CelestialIntersectionDurationMs = 30_000;
    public const long HoroscopeDurationMs = 10_000;
    public const long HoroscopeHeliosDurationMs = 30_000;
    public const long CollectiveUnconsciousDurationMs = 18_000;
    public const long CollectiveUnconsciousMitDurationMs = 10_000;
    public const long WheelOfFortuneDurationMs = 15_000;
    public const long NeutralSectDurationMs = 20_000;
    public const long SuntouchedDurationMs = 30_000;
    public const long SunSignDurationMs = 15_000;
    public const long ExaltationDurationMs = 8_000;
    public const long MacrocosmosDurationMs = 15_000;
    public const long SynastryDurationMs = 20_000;

    public const uint CombustStatus = 838;
    public const uint CombustIIStatus = 843;
    public const uint CombustIIIStatus = 1881;
    public const uint LightspeedStatus = 841;
    public const uint DivinationStatus = 1878;
    public const uint DiviningStatus = 3893;
    public const uint BalanceStatus = 3887;
    public const uint ArrowStatus = 3888;
    public const uint SpearStatus = 3889;
    public const uint BoleStatus = 3890;
    public const uint EwerStatus = 3891;
    public const uint SpireStatus = 3892;
    public const uint AspectedBeneficStatus = 835;
    public const uint AspectedHeliosStatus = 836;
    public const uint HeliosConjunctionStatus = 3894;
    public const uint SynastryStatus = 845;
    public const uint SynastryTargetStatus = 846;
    public const uint CollectiveUnconsciousStatus = 848;
    public const uint CollectiveUnconsciousMitStatus = 849;
    public const uint WheelOfFortuneStatus = 956;
    public const uint EarthlyDominanceStatus = 1224;
    public const uint GiantDominanceStatus = 1248;
    public const uint CelestialOppositionStatus = 1879;
    public const uint CelestialIntersectionStatus = 1889;
    public const uint HoroscopeStatus = 1890;
    public const uint HoroscopeHeliosStatus = 1891;
    public const uint NeutralSectStatus = 1892;
    public const uint NeutralSectBarrierStatus = 1921;
    public const uint ExaltationStatus = 2717;
    public const uint MacrocosmosStatus = 2718;
    public const uint SuntouchedStatus = 3895;
    public const uint SunSignStatus = 3896;
    public const uint SwiftcastStatus = 167;
    public const uint LucidDreamingStatus = 1204;
    public const uint SurecastStatus = 160;
    public const uint RaisePendingStatus = 148;

    /// <summary>
    /// 离线确定性计算占星术士公开常量、动作目录、增伤修正与 1..100 级动作表的 SHA-256 指纹（小写十六进制）。
    /// 不在运行期启动路径调用，专供离线对账与更新 <see cref="FactsHash"/> 常量。
    /// </summary>
    public static string ComputeFactsHash() =>
        JobFactsHasher.ComputeHash(
            typeof(AstrologianJobFacts),
            catalog: AstrologianActions.Catalog,
            damageModifiers: AstrologianJobWorld.PartyAndSelfModifiers,
            spellTiming: AstrologianJobWorld.SpellTiming,
            actionsForLevel: AstrologianActionTable.ForLevel);
}
