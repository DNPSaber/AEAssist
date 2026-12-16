namespace AEAssist4.Jobs.Dragoon;

/// <summary>国服 7.58 龙骑士 PvE 状态、等级特性、射程、威力与机制常数。</summary>
public static class DragoonJobFacts
{
    /// <summary>
    /// 这份龙骑士事实与动作表的稳定哈希：等于 <see cref="ComputeFactsHash"/> 的输出，以编译期常量提交。
    /// </summary>
    public const string FactsHash = "6e0f660de4a33233a003d9ce780fdc22587135b6670c4239cb0ce06fdcdb75be";

    public const byte MinLevel = 1;
    public const byte MaxLevel = 100;
    public const byte VorpalThrustLevel = 4;
    public const byte LifeSurgeLevel = 6;
    public const byte SecondWindLevel = 8;
    public const byte LegSweepLevel = 10;
    public const byte BloodbathLevel = 12;
    public const byte PiercingTalonLevel = 15;
    public const byte DisembowelLevel = 18;
    public const byte FeintLevel = 22;
    public const byte FullThrustLevel = 26;
    public const byte LanceChargeLevel = 30;
    public const byte JumpLevel = 30;
    public const byte ArmsLengthLevel = 32;
    public const byte ElusiveJumpLevel = 35;
    public const byte DoomSpikeLevel = 40;
    public const byte WingedGlideLevel = 45;
    public const byte ChaosThrustLevel = 50;
    public const byte DragonfireDiveLevel = 50;
    public const byte TrueNorthLevel = 50;
    public const byte BattleLitanyLevel = 52;
    public const byte FangAndClawLevel = 56;
    public const byte WheelingThrustLevel = 58;
    public const byte GeirskogulLevel = 60;
    public const byte SonicThrustLevel = 62;
    public const byte DrakesbaneLevel = 64;
    public const byte MirageDiveLevel = 68;
    public const byte NastrondLevel = 70;
    public const byte CoerthanTormentLevel = 72;
    public const byte HighJumpLevel = 74;
    public const byte RaidenThrustLevel = 76;
    public const byte StardiverLevel = 80;
    public const byte DraconianFuryLevel = 82;
    public const byte EnhancedWingedGlideLevel = 84;
    public const byte HeavensThrustLevel = 86;
    public const byte ChaoticSpringLevel = 86;
    public const byte EnhancedLifeSurgeLevel = 88;
    public const byte WyrmwindThrustLevel = 90;
    public const byte RiseOfTheDragonLevel = 92;
    public const byte MeleeMasteryLevel = 94;
    public const byte LanceBarrageLevel = 96;
    public const byte SpiralBlowLevel = 96;
    public const byte EnhancedFeintLevel = 98;
    public const byte StarcrossLevel = 100;

    public const byte EyeCountCap = 2;
    public const byte FirstmindsFocusCap = 2;
    public const byte WyrmwindFocusCost = 2;

    public const uint TrueThrustId = 75;
    public const uint VorpalThrustId = 78;
    public const uint LifeSurgeId = 83;
    public const uint FullThrustId = 84;
    public const uint LanceChargeId = 85;
    public const uint DoomSpikeId = 86;
    public const uint DisembowelId = 87;
    public const uint ChaosThrustId = 88;
    public const uint PiercingTalonId = 90;
    public const uint JumpId = 92;
    public const uint ElusiveJumpId = 94;
    public const uint DragonfireDiveId = 96;
    public const uint FangAndClawId = 3554;
    public const uint GeirskogulId = 3555;
    public const uint WheelingThrustId = 3556;
    public const uint BattleLitanyId = 3557;
    public const uint SonicThrustId = 7397;
    public const uint MirageDiveId = 7399;
    public const uint NastrondId = 7400;
    public const uint CoerthanTormentId = 16477;
    public const uint HighJumpId = 16478;
    public const uint RaidenThrustId = 16479;
    public const uint StardiverId = 16480;
    public const uint DraconianFuryId = 25770;
    public const uint HeavensThrustId = 25771;
    public const uint ChaoticSpringId = 25772;
    public const uint WyrmwindThrustId = 25773;
    public const uint WingedGlideId = 36951;
    public const uint DrakesbaneId = 36952;
    public const uint RiseOfTheDragonId = 36953;
    public const uint LanceBarrageId = 36954;
    public const uint SpiralBlowId = 36955;
    public const uint StarcrossId = 36956;

    public const uint SecondWindId = 7541;
    public const uint BloodbathId = 7542;
    public const uint TrueNorthId = 7546;
    public const uint ArmsLengthId = 7548;
    public const uint FeintId = 7549;
    public const uint LegSweepId = 7863;

    public const uint LifeSurgeStatus = 116;
    public const uint BloodbathStatus = 84;
    public const uint ChaosThrustStatus = 118;
    public const uint BattleLitanyStatus = 786;
    public const uint FeintStatus = 1195;
    public const uint ArmsLengthStatus = 1209;
    public const uint DiveReadyStatus = 1243;
    public const uint TrueNorthStatus = 1250;
    public const uint DraconianFireStatus = 1863;
    public const uint LanceChargeStatus = 1864;
    public const uint EnhancedPiercingTalonStatus = 1870;
    public const uint ChaoticSpringStatus = 2719;
    public const uint PowerSurgeStatus = 2720;
    public const uint LifeOfTheDragonStatus = 3177;
    public const uint NastrondReadyStatus = 3844;
    public const uint DragonsFlightStatus = 3845;
    public const uint StarcrossReadyStatus = 3846;

    public const float MeleeRange = 3f;
    public const float RangedReach = 20f;
    public const float DiveRange = 20f;
    public const float FeintRange = 10f;
    public const float DoomSpikeLineLength = 10f;
    public const float DragonLineLength = 15f;
    public const float LineHalfWidth = 2f;
    public const float DiveSplashRadius = 5f;
    public const float BattleLitanyRadius = 30f;

    public const float LineFalloffMultiplier = 0.50f;
    public const float DragonfireFalloffMultiplier = 0.50f;
    public const float StardiverFalloffMultiplier = 0.60f;
    public const float StarcrossFalloffMultiplier = 0.60f;

    public const long BaseGcdMs = 2_500;
    public const long ComboDurationMs = 30_000;
    public const long PowerSurgeDurationMs = 30_000;
    public const long LifeSurgeDurationMs = 5_000;
    public const long LanceChargeDurationMs = 20_000;
    public const long BattleLitanyDurationMs = 20_000;
    public const long LifeDurationMs = 20_000;
    public const int MaxLifeDurationMs = 30_000;
    public const long DiveReadyDurationMs = 15_000;
    public const long NastrondReadyDurationMs = 20_000;
    public const long DraconianFireDurationMs = 30_000;
    public const long DragonsFlightDurationMs = 30_000;
    public const long StarcrossReadyDurationMs = 20_000;
    public const long EnhancedPiercingTalonDurationMs = 15_000;
    public const long ChaosDotDurationMs = 24_000;
    public const long TrueNorthDurationMs = 10_000;
    public const long FeintDurationMs = 10_000;
    public const long EnhancedFeintDurationMs = 15_000;
    public const long ArmsLengthDurationMs = 6_000;
    public const long BloodbathDurationMs = 20_000;

    public const int LifeSurgeRecastMs = 40_000;
    public const int LanceChargeRecastMs = 60_000;
    public const int BattleLitanyRecastMs = 120_000;
    public const int GeirskogulRecastMs = 60_000;
    public const int JumpRecastMs = 30_000;
    public const int ElusiveJumpRecastMs = 30_000;
    public const int DragonfireDiveRecastMs = 120_000;
    public const int MirageDiveRecastMs = 1_000;
    public const int NastrondRecastMs = 2_000;
    public const int StardiverRecastMs = 30_000;
    public const int WyrmwindThrustRecastMs = 10_000;
    public const int WingedGlideRecastMs = 60_000;
    public const int RiseOfTheDragonRecastMs = 1_000;
    public const int StarcrossRecastMs = 1_000;
    public const int FeintRecastMs = 90_000;
    public const int TrueNorthRecastMs = 45_000;
    public const int SecondWindRecastMs = 120_000;
    public const int BloodbathRecastMs = 90_000;
    public const int ArmsLengthRecastMs = 120_000;
    public const int LegSweepRecastMs = 40_000;

    public const float PowerSurgeDamageMultiplier = 1.10f;
    public const float LanceChargeDamageMultiplier = 1.10f;
    public const float LifeOfTheDragonDamageMultiplier = 1.15f;
    public const double BattleLitanyCritBonus = 0.10;

    /// <summary>
    /// 离线确定性计算龙骑士公开常量、动作目录、增伤修正与 1..100 级动作表的 SHA-256 指纹（小写十六进制）。
    /// 不在运行期启动路径调用，专供离线对账与更新 <see cref="FactsHash"/> 常量。
    /// </summary>
    public static string ComputeFactsHash() =>
        JobFactsHasher.ComputeHash(
            typeof(DragoonJobFacts),
            catalog: DragoonActions.Catalog,
            damageModifiers: DragoonJobWorld.Damage,
            actionsForLevel: DragoonActionTable.ForLevel);
}
