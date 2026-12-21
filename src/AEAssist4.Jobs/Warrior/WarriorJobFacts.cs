namespace AEAssist4.Jobs.Warrior;

/// <summary>战士 PvE 状态、等级特性与技能几何。</summary>
public static class WarriorJobFacts
{
    /// <summary>
    /// 这份战士事实与动作表的稳定哈希：等于 <see cref="ComputeFactsHash"/> 的输出，以编译期常量提交。
    /// Fidelity 的 <c>EveryJobDefinitionExposesAFactsHashMatchingItsOwnFacts</c> 负责离线对账。
    /// </summary>
    public const string FactsHash = "6a4dc0655e46f46d8f74328a41d1509f628acba6091f542dc21572fcf94fcf32";

    public const byte BeastCap = 100;
    public const byte BeastCost = 50;
    public const byte OverpowerLevel = 10;
    public const byte TomahawkLevel = 15;
    public const byte InterjectLevel = 18;
    public const byte BeastLevel = 35;
    public const byte TempestAoeLevel = 40;
    public const byte TempestSingleLevel = 50;
    public const byte InfuriateMasteryLevel = 66;
    public const byte ReleaseLevel = 70;
    public const byte ChaosLevel = 72;
    public const byte NascentFlashLevel = 76;
    public const byte InnerChaosLevel = 80;
    public const byte BloodwhettingLevel = 82;
    public const byte RendLevel = 90;
    public const byte WrathLevel = 96;
    public const byte RuinationLevel = 100;
    public const byte ReleaseStacks = 3;
    public const long ReleaseDurationMs = 15_000;
    public const long InfuriateReductionMs = 5000;
    public const uint DefianceStatus = 91;
    public const uint BerserkStatus = 86;
    public const uint ReleaseStatus = 1177;
    public const uint InnerStrengthStatus = 2663;
    public const uint TempestStatus = 2677;
    public const uint NascentChaosStatus = 1897;
    public const uint RendReadyStatus = 2624;
    public const uint RuinationReadyStatus = 3834;
    public const uint BurgeoningFuryStatus = 3833;
    public const uint WrathReadyStatus = 3901;
    public const uint RawIntuitionStatus = 735;
    public const uint BloodwhettingStatus = 2678;
    public const uint NascentFlashStatus = 1857;
    public const uint NascentGlintStatus = 1858;
    public const uint StemTheFlowStatus = 2679;
    public const uint StemTheTideStatus = 2680;
    public const uint EquilibriumStatus = 2681;
    public const uint ThrillStatus = 87;
    public const uint RampartStatus = 1191;
    public const uint VengeanceStatus = 89;
    public const uint DamnationStatus = 3832;
    public const uint ReprisalStatus = 1193;
    public const uint ShakeStatus = 1457;
    public const uint ShakeOverTimeStatus = 2108;
    public const uint HolmgangStatus = 409;
    public const uint ArmsLengthStatus = 1209;
    public const float MeleeRange = 3;
    public const float CircleRadius = 5;
    public const float RangedReach = 20;
    public const float ProvokeRange = 25;
    public const float ShirkRange = 25;
    public const float NascentFlashRange = 30;

    /// <summary>
    /// 离线确定性计算战士公开常量、动作目录、增伤修正与 1..100 级动作表的 SHA-256 指纹（小写十六进制）。
    /// 不在运行期启动路径调用，专供 Fidelity 对账与更新 <see cref="FactsHash"/> 常量。
    /// </summary>
    public static string ComputeFactsHash() =>
        JobFactsHasher.ComputeHash(
            typeof(WarriorJobFacts),
            catalog: WarriorActions.Catalog,
            damageModifiers: WarriorJobWorld.Damage,
            actionsForLevel: WarriorActionTable.ForLevel);
}
