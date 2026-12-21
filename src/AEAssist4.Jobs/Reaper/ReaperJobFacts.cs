namespace AEAssist4.Jobs.Reaper;

/// <summary>国服 7.58 钐镰客 PvE 状态、等级特性、射程、威力与机制常数。</summary>
public static class ReaperJobFacts
{
    /// <summary>
    /// 这份钐镰客事实与动作表的稳定哈希：等于 <see cref="ComputeFactsHash"/> 的输出，以编译期常量提交。
    /// </summary>
    public const string FactsHash = "cc1582db135e651fa36ed5831371a9d84589cf98844cffc011c5e1309e7a6612";

    public const byte MinLevel = 1;
    public const byte MaxLevel = 100;

    public const byte WaxingSliceLevel = 5;
    public const byte SecondWindLevel = 8;
    public const byte ShadowOfDeathLevel = 10;
    public const byte LegSweepLevel = 10;
    public const byte BloodbathLevel = 12;
    public const byte HarpeLevel = 15;
    public const byte HellsIngressLevel = 20;
    public const byte FeintLevel = 22;
    public const byte SpinningScytheLevel = 25;
    public const byte InfernalSliceLevel = 30;
    public const byte ArmsLengthLevel = 32;
    public const byte WhorlOfDeathLevel = 35;
    public const byte ArcaneCrestLevel = 40;
    public const byte NightmareScytheLevel = 45;
    public const byte SoulGaugeLevel = 50;
    public const byte BloodStalkLevel = 50;
    public const byte TrueNorthLevel = 50;
    public const byte GrimSwatheLevel = 55;
    public const byte SoulSliceLevel = 60;
    public const byte PotencyMastery1Level = 60;
    public const byte SoulScytheLevel = 65;
    public const byte SoulReaverLevel = 70;
    public const byte ArcaneCircleLevel = 72;
    public const byte RegressLevel = 74;
    public const byte GluttonyLevel = 76;
    public const byte SoulMasteryLevel = 78;
    public const byte EnshroudLevel = 80;
    public const byte SoulsowLevel = 82;
    public const byte PotencyMastery2Level = 84;
    public const byte CrestMasteryLevel = 84;
    public const byte LemuresLevel = 86;
    public const byte PlentifulHarvestLevel = 88;
    public const byte CommunioLevel = 90;
    public const byte SacrificiumLevel = 92;
    public const byte PotencyMastery3Level = 94;
    public const byte ExecutionerLevel = 96;
    public const byte EnhancedFeintLevel = 98;
    public const byte PerfectioLevel = 100;

    public const byte SoulCap = 100;
    public const byte ShroudCap = 100;
    public const byte VoidShroudCap = 5;
    public const byte LemureShroudCap = 5;
    public const byte SoulCost = 50;
    public const byte ShroudCost = 50;
    public const byte VoidShroudCost = 2;
    public const byte ComboSoulGain = 10;
    public const byte SoulActionGain = 50;
    public const byte ShroudGain = 10;
    public const byte SoulReaverStacks = 1;
    public const byte GluttonyStacks = 2;
    public const byte ImmortalSacrificeCap = 8;

    public const uint SliceId = 24373;
    public const uint WaxingSliceId = 24374;
    public const uint InfernalSliceId = 24375;
    public const uint SpinningScytheId = 24376;
    public const uint NightmareScytheId = 24377;
    public const uint ShadowOfDeathId = 24378;
    public const uint WhorlOfDeathId = 24379;
    public const uint SoulSliceId = 24380;
    public const uint SoulScytheId = 24381;
    public const uint GibbetId = 24382;
    public const uint GallowsId = 24383;
    public const uint GuillotineId = 24384;
    public const uint PlentifulHarvestId = 24385;
    public const uint HarpeId = 24386;
    public const uint SoulsowId = 24387;
    public const uint HarvestMoonId = 24388;
    public const uint BloodStalkId = 24389;
    public const uint UnveiledGibbetId = 24390;
    public const uint UnveiledGallowsId = 24391;
    public const uint GrimSwatheId = 24392;
    public const uint GluttonyId = 24393;
    public const uint EnshroudId = 24394;
    public const uint VoidReapingId = 24395;
    public const uint CrossReapingId = 24396;
    public const uint GrimReapingId = 24397;
    public const uint CommunioId = 24398;
    public const uint LemuresSliceId = 24399;
    public const uint LemuresScytheId = 24400;
    public const uint HellsIngressId = 24401;
    public const uint HellsEgressId = 24402;
    public const uint RegressId = 24403;
    public const uint ArcaneCrestId = 24404;
    public const uint ArcaneCircleId = 24405;
    public const uint SacrificiumId = 36969;
    public const uint ExecutionersGibbetId = 36970;
    public const uint ExecutionersGallowsId = 36971;
    public const uint ExecutionersGuillotineId = 36972;
    public const uint PerfectioId = 36973;

    public const uint SecondWindId = 7541;
    public const uint BloodbathId = 7542;
    public const uint TrueNorthId = 7546;
    public const uint ArmsLengthId = 7548;
    public const uint FeintId = 7549;
    public const uint LegSweepId = 7863;

    public const uint DeathsDesignStatus = 2586;
    public const uint SoulReaverStatus = 2587;
    public const uint EnhancedGibbetStatus = 2588;
    public const uint EnhancedGallowsStatus = 2589;
    public const uint EnhancedVoidReapingStatus = 2590;
    public const uint EnhancedCrossReapingStatus = 2591;
    public const uint ImmortalSacrificeStatus = 2592;
    public const uint EnshroudedStatus = 2593;
    public const uint SoulsowStatus = 2594;
    public const uint ThresholdStatus = 2595;
    public const uint CrestOfTimeBorrowedAltStatus = 2596;
    public const uint CrestOfTimeBorrowedStatus = 2597;
    public const uint CrestOfTimeReturnedStatus = 2598;
    public const uint ArcaneCircleStatus = 2599;
    public const uint CircleOfSacrificeStatus = 2600;
    public const uint EnhancedHarpeStatus = 2845;
    public const uint BloodsownCircleStatus = 2972;
    public const uint OblatioStatus = 3857;
    public const uint ExecutionerStatus = 3858;
    public const uint PerfectioOccultaStatus = 3859;
    public const uint PerfectioParataStatus = 3860;
    public const uint IdealHostStatus = 3905;

    public const uint BloodbathStatus = 84;
    public const uint FeintStatus = 1195;
    public const uint ArmsLengthStatus = 1209;
    public const uint TrueNorthStatus = 1250;

    public const ushort AvatarRecastGroup = 1;
    public const ushort RegressRecastGroup = 2;
    public const ushort SacrificiumRecastGroup = 3;
    public const ushort EnshroudRecastGroup = 4;
    public const ushort HellsGateRecastGroup = 5;
    public const ushort ArcaneCrestRecastGroup = 7;
    public const ushort SoulSkillRecastGroup = 9;
    public const ushort GluttonyRecastGroup = 13;
    public const ushort ArcaneCircleRecastGroup = 22;

    public const float MeleeRange = 3f;
    public const float CircleRadius = 5f;
    public const float ConeRange = 8f;
    public const float ConeHalfAngleRadians = MathF.PI / 4;
    public const float PlentifulLineRange = 15f;
    public const float PlentifulLineHalfWidth = 2f;
    public const float RangedRange = 25f;
    public const float FeintRange = 10f;
    public const float ArcaneCircleRadius = 30f;

    public const float CommunioFalloffMultiplier = 0.80f;
    public const float PlentifulHarvestFalloffMultiplier = 0.80f;
    public const float PerfectioFalloffMultiplier = 0.80f;
    public const float SacrificiumFalloffMultiplier = 0.80f;
    public const float GluttonyFalloffMultiplier = 0.75f;
    public const float HarvestMoonFalloffMultiplier = 0.60f;

    public const long BaseGcdMs = 2_500;
    public const long ReapingGcdMs = 1_500;
    public const long ComboDurationMs = 30_000;
    public const long DeathsDesignDurationMs = 30_000;
    public const long DeathsDesignMaxDurationMs = 60_000;
    public const long SoulReaverDurationMs = 30_000;
    public const long EnhancedReaverDurationMs = 60_000;
    public const long EnshroudedDurationMs = 30_000;
    public const long ArcaneCircleDurationMs = 20_000;
    public const long CircleOfSacrificeDurationMs = 5_000;
    public const long BloodsownCircleDurationMs = 6_000;
    public const long ProcDurationMs = 30_000;
    public const long EnhancedHarpeDurationMs = 10_000;
    public const long ThresholdDurationMs = 10_000;
    public const long ArcaneCrestDurationMs = 5_000;
    public const long CrestReturnedDurationMs = 15_000;
    public const long FeintDurationMs = 10_000;
    public const long EnhancedFeintDurationMs = 15_000;
    public const long TrueNorthDurationMs = 10_000;
    public const long BloodbathDurationMs = 20_000;
    public const long ArmsLengthDurationMs = 6_000;

    public const long SoulActionRecastMs = 30_000;
    public const long GluttonyRecastMs = 60_000;
    public const long ArcaneCircleRecastMs = 120_000;
    public const long EnshroudRecastMs = 5_000;
    public const long AvatarRecastMs = 1_000;
    public const long SacrificiumRecastMs = 1_000;
    public const long HellsGateRecastMs = 20_000;
    public const long HellsGateReductionMs = 5_000;
    public const long RegressRecastMs = 1_000;
    public const long ArcaneCrestRecastMs = 30_000;
    public const long FeintRecastMs = 90_000;
    public const long TrueNorthRecastMs = 45_000;
    public const long ArmsLengthRecastMs = 120_000;
    public const long SecondWindRecastMs = 120_000;
    public const long BloodbathRecastMs = 90_000;
    public const long LegSweepRecastMs = 40_000;

    public const float DeathsDesignDamageMultiplier = 1.10f;
    public const float ArcaneCircleDamageMultiplier = 1.03f;

    /// <summary>
    /// 离线确定性计算钐镰客公开常量、动作目录、增伤修正与 1..100 级动作表的 SHA-256 指纹（小写十六进制）。
    /// 不在运行期启动路径调用，专供离线对账与更新 <see cref="FactsHash"/> 常量。
    /// </summary>
    public static string ComputeFactsHash() =>
        JobFactsHasher.ComputeHash(
            typeof(ReaperJobFacts),
            catalog: ReaperActions.Catalog,
            damageModifiers: ReaperJobWorld.Damage,
            actionsForLevel: ReaperActionTable.ForLevel);
}
