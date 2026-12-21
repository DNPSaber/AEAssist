namespace AEAssist4.Jobs.WhiteMage;

/// <summary>国服 PvE 状态、等级特性与百合机制。</summary>
public static class WhiteMageJobFacts
{
    /// <summary>
    /// 这份白魔法师事实与动作表的稳定哈希：等于 <see cref="ComputeFactsHash"/> 的输出，以编译期常量提交。
    /// Fidelity 的 <c>EveryJobDefinitionExposesAFactsHashMatchingItsOwnFacts</c> 负责离线对账。
    /// </summary>
    public const string FactsHash = "d061ac098af12729931b4f08ba03d2a52a1b7d4b97890ed2e3fc12d06f5a19f7";

    public const byte LilyLevel = 52;
    public const byte BloodLilyLevel = 74;
    public const byte SacredSightLevel = 92;
    public const byte LilyCap = 3;
    public const long LilyIntervalMs = 20_000;
    public const uint AeroStatus = 143;
    public const uint AeroIIStatus = 144;
    public const uint DiaStatus = 1871;
    public const uint PresenceStatus = 157;
    public const uint SacredSightStatus = 3879;
    public const uint RegenStatus = 158;
    public const uint MedicaIIStatus = 150;
    public const uint MedicaIIIStatus = 3880;
    public const uint ThinAirStatus = 1217;
    public const uint SurecastStatus = 160;
    public const uint SwiftcastStatus = 167;
    public const uint RaisePendingStatus = 148;
    public const uint BenisonStatus = 1218;
    public const uint AquaveilStatus = 2708;
    public const uint AsylumStatus = 1911;
    public const uint BellStatus = 2709;
    public const uint ConfessionStatus = 1219;
    public const uint TemperanceStatus = 1872;
    public const uint TemperancePartyStatus = 1873;
    public const uint DivineGraceStatus = 3881;
    public const uint DivineCaressStatus = 3903;
    public const float AttackRange = 25;
    public const float HealRange = 30;
    public const float GroupHealRadius = 20;
    public const float CureIIIRadius = 10;
    public const float AsylumRadius = 15;
    public const float BellRadius = 20;
    public const float AssizeRadius = 20;

    /// <summary>
    /// 离线确定性计算白魔法师公开常量、动作目录、时序与 1..100 级动作表的 SHA-256 指纹（小写十六进制）。
    /// 不在运行期启动路径调用，专供 Fidelity 对账与更新 <see cref="FactsHash"/> 常量。
    /// </summary>
    public static string ComputeFactsHash() =>
        JobFactsHasher.ComputeHash(
            typeof(WhiteMageJobFacts),
            catalog: WhiteMageActions.Catalog,
            damageModifiers: WhiteMageJobWorld.Damage,
            spellTiming: WhiteMageJobWorld.SpellTiming,
            actionsForLevel: WhiteMageActionTable.ForLevel);
}
