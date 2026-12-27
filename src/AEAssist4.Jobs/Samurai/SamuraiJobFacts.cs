using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Jobs.Samurai;

/// <summary>国服 7.58 武士 PvE 量谱上限、解锁等级、状态 ID 与技能几何常量。</summary>
public static class SamuraiJobFacts
{
    /// <summary>
    /// 稳定事实指纹：等于 <see cref="ComputeFactsHash"/> 的输出，以编译期常量提交。
    /// </summary>
    public const string FactsHash = "fc95d4017144e2c5fdd984cb60319568ddd74e84314d28b3f06f257e58e9fd89";

    public const byte MinLevel = 1;
    public const byte MaxLevel = 100;

    public const byte KenkiCap = 100;
    public const byte MeditationCap = 3;
    public const byte ShintenCost = 25;
    public const byte KyutenCost = 25;
    public const byte GyotenCost = 10;
    public const byte YatenCost = 10;
    public const byte SeneiGurenCost = 25;
    public const byte ZanshinCost = 50;
    public const byte IkishotenKenkiGain = 50;
    public const byte HagakureKenkiPerSen = 10;

    // ── 默想（7497 / 状态 1231）每跳事实：15s 内每 3s 一跳，每跳 +10 剑气、+1 剑压（剑压最多 3，剑气最多 5 跳 50） ──
    public const long MeditateTickIntervalMs = 3_000L;
    public const int MeditateMaxTicks = 5;
    public const byte MeditateKenkiPerTick = 10;
    public const byte MeditateMeditationPerTick = 1;

    // ── 解锁与特性等级 ──
    public const byte JinpuLevel = 4;
    public const byte ThirdEyeLevel = 6;
    public const byte SecondWindLevel = 8;
    public const byte LegSweepLevel = 10;
    public const byte BloodbathLevel = 12;
    public const byte EnpiLevel = 15;
    public const byte ShifuLevel = 18;
    public const byte FeintLevel = 22;
    public const byte FugaLevel = 26;
    public const byte GekkoLevel = 30;
    public const byte HiganbanaLevel = 30;
    public const byte MidareSetsugekkaLevel = 30;
    public const byte ArmsLengthLevel = 32;
    public const byte MangetsuLevel = 35;
    public const byte KashaLevel = 40;
    public const byte TenkaGokenLevel = 40;
    public const byte OkaLevel = 45;
    public const byte YukikazeLevel = 50;
    public const byte MeikyoShisuiLevel = 50;
    public const byte TrueNorthLevel = 50;
    public const byte ShintenLevel = 52;
    public const byte KenkiMasteryLevel = 52;
    public const byte GyotenLevel = 54;
    public const byte YatenLevel = 56;
    public const byte MeditateLevel = 60;
    public const byte KyutenLevel = 62;
    public const byte WayOfTheSamuraiLevel = 66;
    public const byte HagakureLevel = 68;
    public const byte IkishotenLevel = 68;
    public const byte GurenLevel = 70;
    public const byte SeneiLevel = 72;
    public const byte EnhancedHissatsuLevel = 94;
    public const byte EnhancedIaijutsuLevel = 74;
    public const byte TsubameGaeshiLevel = 74;
    public const byte EnhancedMeikyoShisuiLevel = 76;
    public const byte EnhancedFugetsuAndFukaLevel = 78;
    public const byte ShohaLevel = 80;
    public const byte TengentsuLevel = 82;
    public const byte WayOfTheSamuraiIILevel = 84;
    public const byte FukoLevel = 86;
    public const byte OgiNamikiriLevel = 90;
    public const byte GyofuLevel = 92;
    public const byte WayOfTheSamuraiIIILevel = 94;
    public const byte ZanshinLevel = 96;
    public const byte EnhancedFeintLevel = 98;
    public const byte TendoLevel = 100;

    // ── 状态 ID（7.58 国服实机） ──
    public const uint FugetsuStatus = 1298;
    public const uint FukaStatus = 1299;
    public const uint HiganbanaStatus = 1228;
    public const uint MeikyoShisuiStatus = 1233;
    public const uint EnhancedEnpiStatus = 1236;
    public const uint MeditateStatus = 1231;
    public const uint ThirdEyeStatus = 1232;
    public const uint TengentsuStatus = 3853;
    public const uint TengentsusForesightStatus = 3854;
    public const uint OgiNamikiriReadyStatus = 2959;
    // 7.x 燕回返按四招拆分独立预备状态：回返五剑 3852 / 回返雪月花 4216 / 天道回返五剑 4217 / 天道回返雪月花 4218。
    public const uint KaeshiGokenReadyStatus = 3852;
    public const uint TsubameGaeshiReadyStatus = 4216;
    public const uint TendoKaeshiGokenReadyStatus = 4217;
    public const uint TendoKaeshiSetsugekkaReadyStatus = 4218;
    public const uint ZanshinReadyStatus = 3855;
    public const uint TendoStatus = 3856;
    public const uint FeintStatus = 1195;
    public const uint ArmsLengthStatus = 1209;
    public const uint TrueNorthStatus = 1250;
    public const uint BloodbathStatus = 84;

    // ── 时长与倍率 ──
    public const long ComboDurationMs = 30_000;
    public const long BuffDurationMs = 40_000;
    public const long HiganbanaDurationMs = 60_000;
    public const long MeikyoDurationMs = 20_000;
    public const long EnhancedEnpiDurationMs = 15_000;
    public const long ReadyStatusDurationMs = 30_000;
    public const long ThirdEyeDurationMs = 4_000;
    public const long ForesightDurationMs = 9_000;
    public const long TrueNorthDurationMs = 10_000;
    public const long ArmsLengthDurationMs = 6_000;
    public const long BloodbathDurationMs = 20_000;
    public const long FeintDurationMs = 10_000;
    public const long EnhancedFeintDurationMs = 15_000;
    public const float FugetsuDamageMultiplier = 1.13f;
    public const float FukaHasteMultiplier = 0.87f;

    // ── 射程与 AoE 几何 ──
    public const float MeleeRange = 3f;
    public const float YatenRange = 5f;
    public const float IaijutsuRange = 6f;
    public const float FeintRange = 10f;
    public const float EnpiRange = 20f;
    public const float GyotenRange = 20f;
    public const float CircleRadius = 5f;
    public const float GokenRadius = 8f;
    public const float ConeRadius = 8f;
    public const float ConeHalfAngleRadians = MathF.PI / 4f;
    public const float LineLength = 10f;
    public const float LineHalfWidth = 2f;
    public const float SecondaryFalloff60 = 0.6f;

    /// <summary>
    /// 离线确定性计算武士公开常量、动作目录、增伤修正、风花加速与 1..100 级动作表的 SHA-256 指纹。
    /// </summary>
    public static string ComputeFactsHash() =>
        JobFactsHasher.ComputeHash(
            typeof(SamuraiJobFacts),
            catalog: SamuraiActions.Catalog,
            damageModifiers: SamuraiJobWorld.Damage,
            spellTiming: SamuraiJobWorld.SamuraiTiming,
            actionsForLevel: SamuraiActionTable.ForLevel);
}
