using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Jobs.BlackMage;

/// <summary>国服 7.58 黑魔法师 PvE 解锁等级、量谱上限、状态与数值常量。</summary>
public static class BlackMageJobFacts
{
    /// <summary>职业事实哈希；须与 <see cref="ComputeFactsHash"/> 保持一致。</summary>
    public const string FactsHash = "8e1f87fcd9ee097385f57df2b2f8284b04f593a17691def093a297bedeaaadf0";

    public const byte MinLevel = 1;
    public const byte MaxLevel = 100;

    public const byte PolyglotCap = 3;
    public const byte ElementStackCap = 3;
    public const byte UmbralHeartCap = 3;
    public const byte AstralSoulCap = 6;

    public const byte BlizzardLevel = 1;
    public const byte FireLevel = 2;
    public const byte TransposeLevel = 4;
    public const byte ThunderLevel = 6;
    public const byte AddleLevel = 8;
    public const byte BlizzardIILevel = 12;
    public const byte LucidDreamingLevel = 14;
    public const byte ScatheLevel = 15;
    public const byte FireIILevel = 18;
    public const byte SwiftcastLevel = 18;
    public const byte ThunderIILevel = 26;
    public const byte ManawardLevel = 30;
    public const byte ManafontLevel = 30;
    public const byte FireIIILevel = 35;
    public const byte BlizzardIIILevel = 35;
    public const byte UmbralSoulLevel = 35;
    public const byte FreezeLevel = 40;
    public const byte SurecastLevel = 44;
    public const byte ThunderIIILevel = 45;
    public const byte AetherialManipulationLevel = 50;
    public const byte FlareLevel = 50;
    public const byte LeyLinesLevel = 52;
    public const byte EnochianTraitLevel = 56;
    public const byte BlizzardIVLevel = 58;
    public const byte FireIVLevel = 60;
    public const byte BetweenTheLinesLevel = 62;
    public const byte ThunderIVLevel = 64;
    public const byte TriplecastLevel = 66;
    public const byte FoulLevel = 70;
    public const byte DespairLevel = 72;
    public const byte EnhancedEnochianIILevel = 78;
    public const byte XenoglossyLevel = 80;
    public const byte HighFireIILevel = 82;
    public const byte HighBlizzardIILevel = 82;
    public const byte EnhancedManafontLevel = 84;
    public const byte AmplifierLevel = 86;
    public const byte ParadoxLevel = 90;
    public const byte HighThunderLevel = 92;
    public const byte HighThunderIILevel = 92;
    public const byte SwiftcastUpgradeLevel = 94;
    public const byte RetraceLevel = 96;
    public const byte EnhancedPolyglotIILevel = 98;
    public const byte EnhancedAddleLevel = 98;
    public const byte FlareStarLevel = 100;

    public const float AttackRange = 25f;
    public const float SplashRadius = 5f;
    public const float FlareSecondaryMultiplier = 0.70f;
    public const float FoulSecondaryMultiplier = 0.75f;
    public const float FlareStarSecondaryMultiplier = 0.35f;

    public const int NormalRecastMs = 2500;
    public const long EnochianTimerMs = 30_000;
    public const long LeyLinesDurationMs = 20_000;
    public const float LeyLinesHasteMultiplier = 0.85f;
    public const long TriplecastDurationMs = 15_000;
    public const long SwiftcastDurationMs = 10_000;
    public const long ManawardDurationMs = 20_000;
    public const long SurecastDurationMs = 6_000;
    public const long LucidDurationMs = 21_000;
    public const int StatusDurationForeverMs = int.MaxValue;

    public const long ThunderDurationMs = 24_000;
    public const long ThunderIIDurationMs = 18_000;
    public const long ThunderIIIDurationMs = 27_000;
    public const long ThunderIVDurationMs = 21_000;
    public const long HighThunderDurationMs = 30_000;
    public const long HighThunderIIDurationMs = 24_000;

    public const uint ThunderStatus = 161;
    public const uint ThunderIIStatus = 162;
    public const uint ThunderIIIStatus = 163;
    public const uint ThunderIVStatus = 1210;
    public const uint HighThunderStatus = 3871;
    public const uint HighThunderIIStatus = 3872;
    public const uint FirestarterStatus = 165;
    public const uint ThunderheadStatus = 3870;
    public const uint LeyLinesStatus = 737;
    public const uint CircleOfPowerStatus = 738;
    public const uint TriplecastStatus = 1211;
    public const uint ManawardStatus = 168;
    public const uint SurecastStatus = 160;
    public const uint SwiftcastStatus = 167;
    public const uint AddleStatus = 1203;
    public const uint LucidDreamingStatus = 1204;

    public const uint MaxMp = 10_000;
    public const uint FireMpCost = 800;
    public const uint FireIIMpCost = 1500;
    public const uint FireIIIMpCost = 2000;
    public const uint FireIVMpCost = 800;
    public const uint ParadoxAfMpCost = 1600;
    public const uint DespairMinMp = 800;
    public const uint FlareMinMp = 800;
    public const uint ScatheMpCost = 800;
    public const uint BlizzardMpCost = 400;
    public const uint BlizzardIIMpCost = 800;
    public const uint BlizzardIIIMpCost = 800;

    /// <summary>返回指定等级下通晓层数上限。</summary>
    public static byte MaxPolyglotForLevel(byte level) => level switch
    {
        >= EnhancedPolyglotIILevel => 3,
        >= XenoglossyLevel => 2,
        >= FoulLevel => 1,
        _ => 0
    };

    /// <summary>返回指定等级下天语魔法增伤倍率。</summary>
    public static float EnochianMultiplierForLevel(byte level) => level switch
    {
        >= RetraceLevel => 1.27f,
        >= AmplifierLevel => 1.22f,
        >= EnhancedEnochianIILevel => 1.15f,
        >= FoulLevel => 1.10f,
        >= EnochianTraitLevel => 1.05f,
        _ => 1.00f
    };

    /// <summary>按灵极冰档数返回恢复魔力量。</summary>
    public static long MpForUmbralIce(int uiStacks) => uiStacks switch
    {
        1 => 2500,
        2 => 5000,
        >= 3 => 10_000,
        _ => 0
    };

    /// <summary>计算与动作目录、增伤修正、咏唱时序及 1–100 级动作表绑定的确定性 SHA-256 指纹。</summary>
    public static string ComputeFactsHash() =>
        JobFactsHasher.ComputeHash(
            typeof(BlackMageJobFacts),
            catalog: BlackMageActions.Catalog,
            damageModifiers: BlackMageJobWorld.Damage,
            spellTiming: BlackMageJobWorld.SpellTiming,
            actionsForLevel: BlackMageActionTable.ForLevel);
}
