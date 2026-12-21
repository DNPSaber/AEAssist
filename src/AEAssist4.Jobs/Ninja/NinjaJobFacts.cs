namespace AEAssist4.Jobs.Ninja;

/// <summary>忍者 7.58 国服 PvE 状态、等级特性与技能几何。</summary>
public static class NinjaJobFacts
{
    /// <summary>
    /// 这份忍者事实与动作表的稳定哈希：等于 <see cref="ComputeFactsHash"/> 的输出，以编译期常量提交。
    /// </summary>
    public const string FactsHash = "f142d6cd37165c6a5c9074039f31a65aebd993ce6616af63bf9987709e43f0c2";

    public const byte MinLevel = 1;
    public const byte MaxLevel = 100;
    public const byte NinkiCap = 100;
    public const byte NinkiCost = 50;
    public const byte KazematoiCap = 5;

    public const byte ShadeShiftLevel = 2;
    public const byte GustSlashLevel = 4;
    public const byte SecondWindLevel = 8;
    public const byte HideLevel = 10;
    public const byte BloodbathLevel = 12;
    public const byte ThrowingDaggerLevel = 15;
    public const byte MugLevel = 15;
    public const byte TrickAttackLevel = 18;
    public const byte FeintLevel = 22;
    public const byte AeolianEdgeLevel = 26;
    public const byte TenLevel = 30;
    public const byte NinjutsuLevel = 30;
    public const byte ArmsLengthLevel = 32;
    public const byte ChiLevel = 35;
    public const byte DeathBlossomLevel = 38;
    public const byte AssassinateLevel = 40;
    public const byte ShukuchiLevel = 40;
    public const byte JinLevel = 45;
    public const byte HutonHasteLevel = 45;
    public const byte KassatsuLevel = 50;
    public const byte TrueNorthLevel = 50;
    public const byte HakkeMujinsatsuLevel = 52;
    public const byte ArmorCrushLevel = 54;
    public const byte DreamWithinADreamLevel = 56;
    public const byte HellfrogMediumLevel = 62;
    public const byte NinkiMasteryLevel = 62;
    public const byte DokumoriLevel = 66;
    public const byte BhavacakraLevel = 68;
    public const byte TenChiJinLevel = 70;
    public const byte MeisuiLevel = 72;
    public const byte EnhancedShukuchiLevel = 74;
    public const byte EnhancedKassatsuLevel = 76;
    public const byte BunshinLevel = 80;
    public const byte PhantomKamaitachiLevel = 82;
    public const byte HollowNozuchiLevel = 86;
    public const byte RaijuLevel = 90;
    public const byte KunaisBaneLevel = 92;
    public const byte HigiLevel = 96;
    public const byte TenriJindoLevel = 100;

    public const float BaseGcdRecastMs = 2500f;
    public const float HastedGcdRecastMs = 2120f;
    public const float NinjutsuRecastMs = 1500f;
    public const float TcjGcdRecastMs = 1000f;
    public const int MudraRecastMs = 20_000;
    public const ushort MudraRecastGroup = 4;
    public const ushort ChiStepRecastGroup = 5;
    public const ushort JinStepRecastGroup = 6;
    public const ushort NinkiSpenderRecastGroup = 1;

    public const float MeleeRange = 3f;
    public const float AoeCircleRadius = 5f;
    public const float DokumoriRange = 8f;
    public const float HellfrogRadius = 6f;
    public const float FeintRange = 10f;
    public const float RangedReach = 20f;
    public const float NinjutsuLongReach = 25f;

    public const uint BloodbathStatus = 84;
    public const uint ShadeShiftStatus = 488;
    public const uint MudraStatus = 496;
    public const uint KassatsuStatus = 497;
    public const uint DotonStatus = 501;
    public const uint HideStatus = 614;
    public const uint MugDebuffStatus = 638;
    public const uint TenChiJinStatus = 1186;
    public const uint FeintStatus = 1195;
    public const uint ArmsLengthStatus = 1209;
    public const uint TrueNorthStatus = 1250;
    public const uint BunshinStatus = 1954;
    public const uint MeisuiStatus = 2689;
    public const uint RaijuReadyStatus = 2690;
    public const uint PhantomKamaitachiReadyStatus = 2723;
    public const uint TrickAttackDebuffStatus = 3254;
    public const uint ShadowWalkerStatus = 3848;
    public const uint DokumoriDebuffStatus = 3849;
    public const uint HigiStatus = 3850;
    public const uint TenriJindoReadyStatus = 3851;
    public const uint KunaisBaneDebuffStatus = 3906;

    /// <summary>
    /// 离线确定性计算忍者公开常量、动作目录、增伤修正与 1..100 级动作表的 SHA-256 指纹（小写十六进制）。
    /// </summary>
    public static string ComputeFactsHash() =>
        JobFactsHasher.ComputeHash(
            typeof(NinjaJobFacts),
            catalog: NinjaActions.Catalog,
            damageModifiers: NinjaJobWorld.Damage,
            spellTiming: NinjaJobWorld.SpellTiming,
            actionsForLevel: NinjaActionTable.ForLevel);
}
