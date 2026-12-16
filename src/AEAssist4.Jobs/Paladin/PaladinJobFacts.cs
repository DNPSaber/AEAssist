namespace AEAssist4.Jobs.Paladin;

/// <summary>骑士国服 7.58 PvE 状态、等级特性与技能几何。</summary>
public static class PaladinJobFacts
{
    /// <summary>
    /// 这份骑士事实与动作表的稳定哈希：等于 <see cref="ComputeFactsHash"/> 的输出，以编译期常量提交。
    /// Fidelity 的 <c>EveryJobDefinitionExposesAFactsHashMatchingItsOwnFacts</c> 负责离线对账。
    /// </summary>
    public const string FactsHash = "735c55c79f516a58a98fb87507215364f4669cad8db0f822f0bba64785968746";

    public const byte OathCap = 100;
    public const byte OathCost = 50;
    public const byte OathPerAutoAttack = 5;
    public const long AutoAttackIntervalMs = 2_240;

    public const byte FightOrFlightLevel = 2;
    public const byte RiotBladeLevel = 4;
    public const byte TotalEclipseLevel = 6;
    public const byte RampartLevel = 8;
    public const byte IronWillLevel = 10;
    public const byte ShieldBashLevel = 10;
    public const byte LowBlowLevel = 12;
    public const byte ShieldLobLevel = 15;
    public const byte ProvokeLevel = 15;
    public const byte InterjectLevel = 18;
    public const byte ReprisalLevel = 22;
    public const byte RageOfHaloneLevel = 26;
    public const byte SpiritsWithinLevel = 30;
    public const byte ArmsLengthLevel = 32;
    public const byte SheltronLevel = 35;
    public const byte SentinelLevel = 38;
    public const byte ProminenceLevel = 40;
    public const byte CoverLevel = 45;
    public const byte ShirkLevel = 48;
    public const byte CircleOfScornLevel = 50;
    public const byte HallowedGroundLevel = 50;
    public const byte BulwarkLevel = 52;
    public const byte GoringBladeLevel = 54;
    public const byte DivineVeilLevel = 56;
    public const byte ClemencyLevel = 58;
    public const byte ChivalryMpLevel = 58;
    public const byte RoyalAuthorityLevel = 60;
    public const byte InterventionLevel = 62;
    public const byte HolySpiritLevel = 64;
    public const byte DivineMagicMasteryLevel = 64;
    public const byte InterveneLevel = 66;
    public const byte RequiescatLevel = 68;
    public const byte PassageOfArmsLevel = 70;
    public const byte HolyCircleLevel = 72;
    public const byte EnhancedSheltronLevel = 74;
    public const byte AtonementLevel = 76;
    public const byte ConfiteorLevel = 80;
    public const byte HolySheltronLevel = 82;
    public const byte DivineMagicMasteryIILevel = 84;
    public const byte ExpiacionLevel = 86;
    public const byte BladeComboLevel = 90;
    public const byte GuardianLevel = 92;
    public const byte ImperatorLevel = 96;
    public const byte EnhancedReprisalLevel = 98;
    public const byte BladeOfHonorLevel = 100;

    public const byte RequiescatStacks = 4;
    public const long FightOrFlightDurationMs = 20_000;
    public const long RequiescatDurationMs = 30_000;
    public const long ReadyProcDurationMs = 30_000;
    public const long CircleOfScornDotDurationMs = 15_000;

    public const uint IronWillStatus = 79;
    public const uint FightOrFlightStatus = 76;
    public const uint GoringBladeReadyStatus = 3847;
    public const uint RequiescatStatus = 1368;
    public const uint DivineMightStatus = 2673;
    public const uint AtonementReadyStatus = 1902;
    public const uint SupplicationReadyStatus = 3827;
    public const uint SepulchreReadyStatus = 3828;
    public const uint ConfiteorReadyStatus = 3019;
    public const uint BladeOfHonorReadyStatus = 3831;
    public const uint CircleOfScornDotStatus = 248;
    public const uint SheltronStatus = 1856;
    public const uint HolySheltronStatus = 2674;
    public const uint KnightsResolveStatus = 2675;
    public const uint KnightsBenedictionStatus = 2676;
    public const uint SentinelStatus = 74;
    public const uint GuardianStatus = 3829;
    public const uint GuardianBarrierStatus = 3830;
    public const uint HallowedGroundStatus = 82;
    public const uint BulwarkStatus = 77;
    public const uint DivineVeilStatus = 1362;
    public const uint PassageOfArmsStatus = 1175;
    public const uint InterventionStatus = 1174;
    public const uint CoverStatus = 80;
    public const uint CoveredStatus = 81;
    public const uint RampartStatus = 1191;
    public const uint ReprisalStatus = 1193;
    public const uint ArmsLengthStatus = 1209;

    public const uint SpellMpCost = 1000;
    public const float MeleeRange = 3;
    public const float CircleRadius = 5;
    public const float RangedReach = 20;
    public const float SpellRange = 25;
    public const float ProvokeRange = 25;
    public const float ShirkRange = 25;
    public const float CoverRange = 20;
    public const float InterventionRange = 30;
    public const float ClemencyRange = 30;
    public const float DivineVeilRadius = 30;
    public const float PassageOfArmsRadius = 8;

    /// <summary>
    /// 离线确定性计算骑士公开常量、动作目录、增伤修正与 1..100 级动作表的 SHA-256 指纹（小写十六进制）。
    /// 不在运行期启动路径调用，专供 Fidelity 对账与更新 <see cref="FactsHash"/> 常量。
    /// </summary>
    public static string ComputeFactsHash() =>
        JobFactsHasher.ComputeHash(
            typeof(PaladinJobFacts),
            catalog: PaladinActions.Catalog,
            damageModifiers: PaladinJobWorld.Damage,
            actionsForLevel: PaladinActionTable.ForLevel);
}
