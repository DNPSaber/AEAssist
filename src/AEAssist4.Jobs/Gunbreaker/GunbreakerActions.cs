using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.CombatRoutine.Contracts.ActionTargetCompatibility;

namespace AEAssist4.Jobs.Gunbreaker;

/// <summary>绝枪战士稳定动作键与国服 7.58 PvE 动作 ID。</summary>
public static class GunbreakerActions
{
    public const uint BlastingZoneId = 16165;
    public const uint HeartOfCorundumId = 25758;
    public const uint GreatNebulaId = 36935;
    public const uint ContinuationId = 16155;

    // ── 单体 / 范围基础连击与远程 ──
    public static readonly ActionCatalogEntry KeenEdge = Gcd("keen-edge", 16137);
    public static readonly ActionCatalogEntry BrutalShell = Gcd("brutal-shell", 16139);
    public static readonly ActionCatalogEntry SolidBarrel = Gcd("solid-barrel", 16145);
    public static readonly ActionCatalogEntry LightningShot = Gcd("lightning-shot", 16143);
    public static readonly ActionCatalogEntry DemonSlice = Gcd("demon-slice", 16141, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry DemonSlaughter = Gcd("demon-slaughter", 16149, Self) with { IsOffensiveAoe = true };

    // ── 晶壤战技、无情后续与狮心连 ──
    public static readonly ActionCatalogEntry BurstStrike = Gcd("burst-strike", 16162);
    public static readonly ActionCatalogEntry FatedCircle = Gcd("fated-circle", 16163, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry SonicBreak = Gcd("sonic-break", 16153);
    public static readonly ActionCatalogEntry DoubleDown = Gcd("double-down", 25760, Self) with { DealsAreaDamage = true };

    public static readonly ActionCatalogEntry GnashingFang = Gcd("gnashing-fang", 16146);
    public static readonly ActionCatalogEntry SavageClaw = Gcd("savage-claw", 16147);
    public static readonly ActionCatalogEntry WickedTalon = Gcd("wicked-talon", 16150);

    public static readonly ActionCatalogEntry ReignOfBeasts = Gcd("reign-of-beasts", 36937) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry NobleBlood = Gcd("noble-blood", 36938) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry LionHeart = Gcd("lion-heart", 36939) with { DealsAreaDamage = true };

    // ── 爆发、能力技与续剑 ──
    public static readonly ActionCatalogEntry NoMercy = Ogcd("no-mercy", 16138) with { StartsBurst = true };
    public static readonly ActionCatalogEntry Bloodfest = Ogcd("bloodfest", 16164, Hostile);
    public static readonly ActionCatalogEntry BowShock = Ogcd("bow-shock", 16159) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry DangerZone = Ogcd("danger-zone", 16144, Hostile, replace: true);
    public static readonly ActionCatalogEntry Trajectory = Ogcd("trajectory", 36934, Hostile);

    public static readonly ActionCatalogEntry JugularRip = Ogcd("jugular-rip", 16156, Hostile);
    public static readonly ActionCatalogEntry AbdomenTear = Ogcd("abdomen-tear", 16157, Hostile);
    public static readonly ActionCatalogEntry EyeGouge = Ogcd("eye-gouge", 16158, Hostile);
    public static readonly ActionCatalogEntry Hypervelocity = Ogcd("hypervelocity", 25759, Hostile);
    public static readonly ActionCatalogEntry FatedBrand = Ogcd("fated-brand", 36936) with { IsOffensiveAoe = true };

    // 供职业定义提供王室亲卫事实；自动施放由宿主共通技能决定。
    internal static readonly ActionCatalogEntry RoyalGuard = Ogcd("royal-guard", 16142);

    // ── 个人减伤、团减与坦克职能技能 ──
    public static readonly ActionCatalogEntry Camouflage = Ogcd("camouflage", 16140);
    public static readonly ActionCatalogEntry Nebula = Ogcd("nebula", 16148, replace: true);
    public static readonly ActionCatalogEntry Aurora = Ogcd("aurora", 16151, Friendly);
    public static readonly ActionCatalogEntry Superbolide = Ogcd("superbolide", 16152);
    public static readonly ActionCatalogEntry HeartOfLight = Ogcd("heart-of-light", 16160);
    public static readonly ActionCatalogEntry HeartOfStone = Ogcd("heart-of-stone", 16161, Friendly, replace: true);

    public static readonly ActionCatalogEntry Rampart = Ogcd("rampart", 7531);
    public static readonly ActionCatalogEntry LowBlow = Ogcd("low-blow", 7540, Hostile);
    public static readonly ActionCatalogEntry Provoke = Ogcd("provoke", 7533, Hostile);
    public static readonly ActionCatalogEntry Interject = Ogcd("interject", 7538, Hostile);
    public static readonly ActionCatalogEntry Reprisal = Ogcd("reprisal", 7535);
    public static readonly ActionCatalogEntry ArmsLength = Ogcd("arms-length", 7548);
    public static readonly ActionCatalogEntry Shirk = Ogcd("shirk", 7537, Friendly);
    public static readonly ActionCatalogEntry Potion = new(new("potion"), ActionKind.Potion, 0, Self, false);

    public static readonly ActionCatalog Catalog = new([
        KeenEdge, BrutalShell, SolidBarrel, LightningShot, DemonSlice, DemonSlaughter,
        BurstStrike, FatedCircle, SonicBreak, DoubleDown,
        GnashingFang, SavageClaw, WickedTalon,
        ReignOfBeasts, NobleBlood, LionHeart,
        NoMercy, Bloodfest, BowShock, DangerZone, Trajectory,
        JugularRip, AbdomenTear, EyeGouge, Hypervelocity, FatedBrand,
        Camouflage, Nebula, Aurora, Superbolide, HeartOfLight, HeartOfStone,
        Rampart, LowBlow, Provoke, Interject, Reprisal, ArmsLength, Shirk, Potion
    ]);

    /// <summary>校验解析后的动作 ID 是否属于指定条目的升级或状态替换链。</summary>
    public static bool Accepts(in ActionCatalogEntry entry, uint id) =>
        id == entry.CanonicalId
        || (entry.CanonicalId, id) is
            (16144, BlastingZoneId)
            or (16161, HeartOfCorundumId)
            or (16148, GreatNebulaId)
            or (ContinuationId, 16156 or 16157 or 16158 or 25759 or 36936)
            or (16146, 16147 or 16150)
            or (36937, 36938 or 36939);

    private static ActionCatalogEntry Gcd(string key, uint id, ActionTargetCompatibility target = Hostile, bool replace = false) =>
        new(new(key), ActionKind.Gcd, id, target, replace);

    private static ActionCatalogEntry Ogcd(string key, uint id, ActionTargetCompatibility target = Self, bool replace = false) =>
        new(new(key), ActionKind.Ogcd, id, target, replace);
}
