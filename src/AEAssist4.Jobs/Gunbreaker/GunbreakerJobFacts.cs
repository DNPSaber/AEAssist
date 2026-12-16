namespace AEAssist4.Jobs.Gunbreaker;

/// <summary>绝枪战士 PvE 状态、等级特性与技能几何（国服 7.58 口径）。</summary>
public static class GunbreakerJobFacts
{
    /// <summary>
    /// 绝枪战士事实与动作表的稳定哈希：等于 <see cref="ComputeFactsHash"/> 的输出，以编译期常量提交。
    /// </summary>
    public const string FactsHash = "feef595ad6f727b68a4c3e2eb0b1330ba28279daff4a1053a0415d1dbd21ed07";

    public const byte MinLevel = 1;
    public const byte MaxLevel = 100;
    public const byte AmmoCap = 3;
    public const byte AmmoCapLowLevel = 2;
    public const byte AmmoComboStepCap = 5;

    public const byte NoMercyLevel = 2;
    public const byte BrutalShellLevel = 4;
    public const byte CamouflageLevel = 6;
    public const byte RampartLevel = 8;
    public const byte DemonSliceLevel = 10;
    public const byte RoyalGuardLevel = 10;
    public const byte LowBlowLevel = 12;
    public const byte LightningShotLevel = 15;
    public const byte ProvokeLevel = 15;
    public const byte DangerZoneLevel = 18;
    public const byte InterjectLevel = 18;
    public const byte ReprisalLevel = 22;
    public const byte SolidBarrelLevel = 26;
    public const byte BurstStrikeLevel = 30;
    public const byte CartridgeChargeLevel = 30;
    public const byte ArmsLengthLevel = 32;
    public const byte NebulaLevel = 38;
    public const byte DemonSlaughterLevel = 40;
    public const byte AuroraLevel = 45;
    public const byte ShirkLevel = 48;
    public const byte SuperbolideLevel = 50;
    public const byte BrutalShellBarrierLevel = 52;
    public const byte SonicBreakLevel = 54;
    public const byte TrajectoryLevel = 56;
    public const byte GnashingFangLevel = 60;
    public const byte BowShockLevel = 62;
    public const byte HeartOfLightLevel = 64;
    public const byte HeartOfStoneLevel = 68;
    public const byte ContinuationLevel = 70;
    public const byte FatedCircleLevel = 72;
    public const byte BloodfestLevel = 76;
    public const byte BlastingZoneLevel = 80;
    public const byte HeartOfCorundumLevel = 82;
    public const byte EnhancedAuroraLevel = 84;
    public const byte MeleeMasteryLevel = 84;
    public const byte EnhancedContinuationLevel = 86;
    public const byte CartridgeChargeIILevel = 88;
    public const byte DoubleDownLevel = 90;
    public const byte GreatNebulaLevel = 92;
    public const byte MeleeMasteryIILevel = 94;
    public const byte FatedBrandLevel = 96;
    public const byte EnhancedReprisalLevel = 98;
    public const byte ReignOfBeastsLevel = 100;

    public const long ComboDurationMs = 30_000;
    public const long NoMercyDurationMs = 20_000;
    public const long ReadyToBreakDurationMs = 30_000;
    public const long ReadyToReignDurationMs = 30_000;
    public const long ContinuationReadyDurationMs = 10_000;
    public const long SonicBreakDotDurationMs = 15_000;
    public const long BowShockDotDurationMs = 15_000;

    public const uint NoMercyStatus = 1831;
    public const uint CamouflageStatus = 1832;
    public const uint RoyalGuardStatus = 1833;
    public const uint NebulaStatus = 1834;
    public const uint AuroraStatus = 1835;
    public const uint SuperbolideStatus = 1836;
    public const uint SonicBreakDotStatus = 1837;
    public const uint BowShockDotStatus = 1838;
    public const uint HeartOfLightStatus = 1839;
    public const uint HeartOfStoneStatus = 1840;
    public const uint ReadyToRipStatus = 1842;
    public const uint ReadyToTearStatus = 1843;
    public const uint ReadyToGougeStatus = 1844;
    public const uint BrutalShellStatus = 1898;
    public const uint HeartOfCorundumStatus = 2683;
    public const uint ClarityOfCorundumStatus = 2684;
    public const uint CatharsisOfCorundumStatus = 2685;
    public const uint ReadyToBlastStatus = 2686;
    public const uint GreatNebulaStatus = 3838;
    public const uint ReadyToRazeStatus = 3839;
    public const uint ReadyToReignStatus = 3840;
    public const uint ReadyToBreakStatus = 3886;
    public const uint BloodfestCapStatus = 5051;
    public const uint RampartStatus = 1191;
    public const uint ReprisalStatus = 1193;
    public const uint ArmsLengthStatus = 1209;

    public const float MeleeRange = 3;
    public const float CircleRadius = 5;
    public const float RangedReach = 20;
    public const float BloodfestRange = 25;
    public const float ProvokeRange = 25;
    public const float ShirkRange = 25;
    public const float FriendlyRange = 30;
    public const float HeartOfLightRadius = 30;

    public static byte MaxAmmo(byte level) =>
        level >= CartridgeChargeIILevel ? AmmoCap : level >= CartridgeChargeLevel ? AmmoCapLowLevel : (byte)0;

    /// <summary>
    /// 离线确定性计算绝枪战士公开常量、动作目录、增伤修正与 1..100 级动作表的 SHA-256 指纹（小写十六进制）。
    /// </summary>
    public static string ComputeFactsHash() =>
        JobFactsHasher.ComputeHash(
            typeof(GunbreakerJobFacts),
            catalog: GunbreakerActions.Catalog,
            damageModifiers: GunbreakerJobWorld.Damage,
            actionsForLevel: GunbreakerActionTable.ForLevel);
}
