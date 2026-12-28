namespace AEAssist4.Jobs.Dancer;

/// <summary>国服 7.58 舞者 PvE 状态、等级特性、射程、威力与机制常数。</summary>
public static class DancerJobFacts
{
    /// <summary>
    /// 这份舞者事实与动作表的稳定哈希：等于 <see cref="ComputeFactsHash"/> 的输出，以编译期常量提交。
    /// </summary>
    public const string FactsHash = "4ac97151557fe222c2a490f2410d0b7c43a501043a8a7cef26c2833a6589a564";

    public const byte MinLevel = 1;
    public const byte MaxLevel = 100;
    public const byte FountainLevel = 2;
    public const byte LegGrazeLevel = 6;
    public const byte SecondWindLevel = 8;
    public const byte FootGrazeLevel = 10;
    public const byte StandardStepLevel = 15;
    public const byte WindmillLevel = 15;
    public const byte PelotonLevel = 20;
    public const byte ReverseCascadeLevel = 20;
    public const byte HeadGrazeLevel = 24;
    public const byte BladeshowerLevel = 25;
    public const byte FanDanceLevel = 30;
    public const byte ArmsLengthLevel = 32;
    public const byte RisingWindmillLevel = 35;
    public const byte FountainfallLevel = 40;
    public const byte BloodshowerLevel = 45;
    public const byte EnAvantLevel = 50;
    public const byte FanDanceIILevel = 50;
    public const byte CuringWaltzLevel = 52;
    public const byte ShieldSambaLevel = 56;
    public const byte ClosedPositionLevel = 60;
    public const byte DevilmentLevel = 62;
    public const byte FanDanceIIILevel = 66;
    /// <summary>前冲步增加到两层充能的等级。</summary>
    public const byte EnAvantTwoChargesLevel = 68;
    public const byte TechnicalStepLevel = 70;
    public const byte FlourishLevel = 72;
    public const byte SaberDanceLevel = 76;
    public const byte EnAvantThreeChargesLevel = 78;
    public const byte ImprovisationLevel = 80;
    public const byte TillanaLevel = 82;
    public const byte FanDanceIVLevel = 86;
    public const byte EnhancedShieldSambaLevel = 88;
    public const byte StarfallDanceLevel = 90;
    public const byte LastDanceLevel = 92;
    public const byte DynamicDancerLevel = 94;
    public const byte FinishingMoveLevel = 96;
    public const byte DanceOfTheDawnLevel = 100;

    public const byte EspritCap = 100;
    public const byte EspritCost = 50;
    public const byte TillanaEspritGain = 50;
    public const byte FeatherCap = 4;
    public const byte StandardStepsRequired = 2;
    public const byte TechnicalStepsRequired = 4;
    public const uint MaxStepActionId = 100_000;

    public const uint CascadeId = 15989;
    public const uint FountainId = 15990;
    public const uint ReverseCascadeId = 15991;
    public const uint FountainfallId = 15992;
    public const uint WindmillId = 15993;
    public const uint BladeshowerId = 15994;
    public const uint RisingWindmillId = 15995;
    public const uint BloodshowerId = 15996;
    public const uint StandardStepId = 15997;
    public const uint TechnicalStepId = 15998;
    public const uint EmboiteId = 15999;
    public const uint EntrechatId = 16000;
    public const uint JeteId = 16001;
    public const uint PirouetteId = 16002;
    public const uint StandardFinishId = 16003;
    public const uint SingleStandardFinishId = 16191;
    public const uint DoubleStandardFinishId = 16192;
    public const uint TechnicalFinishId = 16004;
    public const uint SingleTechnicalFinishId = 16193;
    public const uint DoubleTechnicalFinishId = 16194;
    public const uint TripleTechnicalFinishId = 16195;
    public const uint QuadrupleTechnicalFinishId = 16196;
    public const uint SaberDanceId = 16005;
    public const uint ClosedPositionId = 16006;
    public const uint FanDanceId = 16007;
    public const uint FanDanceIIId = 16008;
    public const uint FanDanceIIIId = 16009;
    public const uint EnAvantId = 16010;
    public const uint DevilmentId = 16011;
    public const uint ShieldSambaId = 16012;
    public const uint FlourishId = 16013;
    public const uint ImprovisationId = 16014;
    public const uint ImprovisedFinishId = 25789;
    public const uint CuringWaltzId = 16015;
    public const uint TillanaId = 25790;
    public const uint FanDanceIVId = 25791;
    public const uint StarfallDanceId = 25792;
    public const uint LastDanceId = 36983;
    public const uint FinishingMoveId = 36984;
    public const uint DanceOfTheDawnId = 36985;
    public const uint SecondWindId = 7541;
    public const uint ArmsLengthId = 7548;
    public const uint HeadGrazeId = 7551;
    public const uint FootGrazeId = 7553;
    public const uint LegGrazeId = 7554;
    public const uint PelotonId = 7557;

    public const uint SilkenSymmetryStatus = 2693;
    public const uint SilkenFlowStatus = 2694;
    public const uint FlourishingSymmetryStatus = 3017;
    public const uint FlourishingFlowStatus = 3018;
    public const uint StandardStepStatus = 1818;
    public const uint TechnicalStepStatus = 1819;
    public const uint ThreefoldFanDanceStatus = 1820;
    public const uint StandardFinishStatus = 1821;
    public const uint TechnicalFinishStatus = 1822;
    public const uint ClosedPositionStatus = 1823;
    public const uint DancePartnerStatus = 1824;
    public const uint DevilmentStatus = 1825;
    public const uint ShieldSambaStatus = 1826;
    public const uint ImprovisationStatus = 1827;
    public const uint ImprovisedFinishStatus = 2697;
    public const uint RisingRhythmStatus = 2696;
    public const uint EspritStatus = 1847;
    public const uint TechnicalEspritStatus = 1848;
    public const uint FlourishingFinishStatus = 2698;
    public const uint FourfoldFanDanceStatus = 2699;
    public const uint FlourishingStarfallStatus = 2700;
    public const uint LastDanceReadyStatus = 3867;
    public const uint FinishingMoveReadyStatus = 3868;
    public const uint DanceOfTheDawnReadyStatus = 3869;
    public const uint ArmsLengthStatus = 1209;
    public const uint TroubadourStatus = 1934;
    public const uint TacticianStatus = 1951;

    public const ushort StandardStepCooldownGroup = 7;
    public const ushort TechnicalStepCooldownGroup = 20;

    public const float AttackRange = 25f;
    public const float AoeSelfRadius = 5f;
    public const float FinishRadius = 15f;
    public const float SaberSplashRadius = 5f;
    public const float FanDanceIVRange = 15f;
    public const float FanDanceIVHalfAngleRadians = MathF.PI / 4;
    public const float StarfallLineLength = 25f;
    public const float StarfallLineHalfWidth = 2f;
    public const float ClosedPositionRange = 30f;
    public const float ShieldSambaRadius = 30f;
    public const float ImprovisationRadius = 8f;
    public const float CuringWaltzRadius = 5f;
    public const float FinishFalloffMultiplier = 0.40f;
    public const float StarfallFalloffMultiplier = 0.25f;

    public const long BaseGcdMs = 2_500;
    public const long DanceStartGcdMs = 1_500;
    public const long StepGcdMs = 1_000;
    public const long FinishGcdMs = 1_500;
    public const long ComboDurationMs = 30_000;
    public const long DanceStepWindowMs = 15_000;
    public const long StandardFinishDurationMs = 60_000;
    public const long TechnicalFinishDurationMs = 20_000;
    public const long DevilmentDurationMs = 20_000;
    public const long ProcDurationMs = 30_000;
    public const long StarfallDurationMs = 20_000;
    public const long ShieldSambaDurationMs = 15_000;
    public const long ImprovisationDurationMs = 15_000;
    public const long ImprovisedFinishDurationMs = 30_000;
    public const long ArmsLengthDurationMs = 6_000;

    public const long StandardStepRecastMs = 30_000;
    public const long TechnicalStepRecastMs = 120_000;
    public const long FlourishRecastMs = 60_000;
    public const long DevilmentRecastMs = 120_000;
    public const long ShieldSambaRecastMs = 120_000;
    public const long EnhancedShieldSambaRecastMs = 90_000;
    public const long CuringWaltzRecastMs = 60_000;
    public const long ImprovisationRecastMs = 120_000;
    public const long ClosedPositionRecastMs = 30_000;
    public const long EnAvantRecastMs = 30_000;
    public const long FanDanceRecastMs = 1_000;
    public const long SecondWindRecastMs = 120_000;
    public const long ArmsLengthRecastMs = 120_000;
    public const long GrazeRecastMs = 30_000;
    public const long PelotonRecastMs = 5_000;

    public const float StandardFinishDamageMultiplier = 1.05f;
    public const float TechnicalFinishDamageMultiplier = 1.05f;
    public const double DevilmentCritBonus = 0.20;
    public const double DevilmentDirectHitBonus = 0.20;

    /// <summary>
    /// 离线确定性计算舞者公开常量、动作目录、增伤修正与 1..100 级动作表的 SHA-256 指纹（小写十六进制）。
    /// 不在运行期启动路径调用，专供离线对账与更新 <see cref="FactsHash"/> 常量。
    /// </summary>
    public static string ComputeFactsHash() =>
        JobFactsHasher.ComputeHash(
            typeof(DancerJobFacts),
            catalog: DancerActions.Catalog,
            damageModifiers: DancerJobWorld.Damage,
            actionsForLevel: DancerActionTable.ForLevel);
}
