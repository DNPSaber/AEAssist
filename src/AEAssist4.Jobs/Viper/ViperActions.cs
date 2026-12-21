using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.CombatRoutine.Contracts.ActionTargetCompatibility;

namespace AEAssist4.Jobs.Viper;

/// <summary>蝰蛇剑士（7.58 国服）PvE 稳定动作键与动作 ID 目录。</summary>
public static class ViperActions
{
    // 单体基础 1-2-3 连击
    public static readonly ActionCatalogEntry SteelFangs = Gcd("steel-fangs", 34606);
    public static readonly ActionCatalogEntry ReavingFangs = Gcd("reaving-fangs", 34607);
    public static readonly ActionCatalogEntry HuntersSting = Gcd("hunters-sting", 34608);
    public static readonly ActionCatalogEntry SwiftskinsSting = Gcd("swiftskins-sting", 34609);
    public static readonly ActionCatalogEntry FlankstingStrike = Gcd("flanksting-strike", 34610);
    public static readonly ActionCatalogEntry FlanksbaneFang = Gcd("flanksbane-fang", 34611);
    public static readonly ActionCatalogEntry HindstingStrike = Gcd("hindsting-strike", 34612);
    public static readonly ActionCatalogEntry HindsbaneFang = Gcd("hindsbane-fang", 34613);

    // 范围基础 1-2-3 连击
    public static readonly ActionCatalogEntry SteelMaw = Gcd("steel-maw", 34614, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry ReavingMaw = Gcd("reaving-maw", 34615, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry HuntersBite = Gcd("hunters-bite", 34616, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry SwiftskinsBite = Gcd("swiftskins-bite", 34617, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry JaggedMaw = Gcd("jagged-maw", 34618, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry BloodiedMaw = Gcd("bloodied-maw", 34619, Self) with { IsOffensiveAoe = true };

    // 双刃充能连击（强碎灵蛇 / 强碎灵蝰 + 盘蛇 / 盘蝰）
    public static readonly ActionCatalogEntry Vicewinder = Gcd("vicewinder", 34620);
    public static readonly ActionCatalogEntry HuntersCoil = Gcd("hunters-coil", 34621);
    public static readonly ActionCatalogEntry SwiftskinsCoil = Gcd("swiftskins-coil", 34622);
    public static readonly ActionCatalogEntry Vicepit = Gcd("vicepit", 34623, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry HuntersDen = Gcd("hunters-den", 34624, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry SwiftskinsDen = Gcd("swiftskins-den", 34625, Self) with { IsOffensiveAoe = true };

    // 祖灵降临与灵牙/大蛇牙连段
    public static readonly ActionCatalogEntry Reawaken = Gcd("reawaken", 34626, Self) with { StartsBurst = true, DealsAreaDamage = true };
    public static readonly ActionCatalogEntry FirstGeneration = Gcd("first-generation", 34627) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry SecondGeneration = Gcd("second-generation", 34628) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry ThirdGeneration = Gcd("third-generation", 34629) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry FourthGeneration = Gcd("fourth-generation", 34630) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry Ouroboros = Gcd("ouroboros", 34631) with { DealsAreaDamage = true };

    // 远程飞蛇战技
    public static readonly ActionCatalogEntry WrithingSnap = Gcd("writhing-snap", 34632);
    public static readonly ActionCatalogEntry UncoiledFury = Gcd("uncoiled-fury", 34633) with { DealsAreaDamage = true };

    // 蛇尾术 / 双牙连术 / 双牙乱术 / 祖灵传承能力技
    public static readonly ActionCatalogEntry DeathRattle = Ogcd("death-rattle", 34634, Hostile);
    public static readonly ActionCatalogEntry LastLash = Ogcd("last-lash", 34635, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry TwinfangBite = Ogcd("twinfang-bite", 34636, Hostile);
    public static readonly ActionCatalogEntry TwinbloodBite = Ogcd("twinblood-bite", 34637, Hostile);
    public static readonly ActionCatalogEntry TwinfangThresh = Ogcd("twinfang-thresh", 34638, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry TwinbloodThresh = Ogcd("twinblood-thresh", 34639, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry FirstLegacy = Ogcd("first-legacy", 34640, Hostile) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry SecondLegacy = Ogcd("second-legacy", 34641, Hostile) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry ThirdLegacy = Ogcd("third-legacy", 34642, Hostile) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry FourthLegacy = Ogcd("fourth-legacy", 34643, Hostile) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry UncoiledTwinfang = Ogcd("uncoiled-twinfang", 34644, Hostile) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry UncoiledTwinblood = Ogcd("uncoiled-twinblood", 34645, Hostile) with { DealsAreaDamage = true };

    // 突进与爆发增益
    public static readonly ActionCatalogEntry Slither = Ogcd("slither", 34646, Hostile);
    public static readonly ActionCatalogEntry SerpentsIre = Ogcd("serpents-ire", 34647, Self) with { StartsBurst = true };

    // 近战职能技能与爆发药
    public static readonly ActionCatalogEntry SecondWind = Ogcd("second-wind", 7541, Self);
    public static readonly ActionCatalogEntry LegSweep = Ogcd("leg-sweep", 7863, Hostile);
    public static readonly ActionCatalogEntry Bloodbath = Ogcd("bloodbath", 7542, Self);
    public static readonly ActionCatalogEntry ArmsLength = Ogcd("arms-length", 7548, Self);
    public static readonly ActionCatalogEntry TrueNorth = Ogcd("true-north", 7546, Self);
    public static readonly ActionCatalogEntry Feint = Ogcd("feint", 7549, Hostile);
    public static readonly ActionCatalogEntry Potion = new(new("potion"), ActionKind.Potion, 0, Self, false);

    public static readonly ActionCatalog Catalog = new([
        SteelFangs, ReavingFangs, HuntersSting, SwiftskinsSting, FlankstingStrike, FlanksbaneFang, HindstingStrike, HindsbaneFang,
        SteelMaw, ReavingMaw, HuntersBite, SwiftskinsBite, JaggedMaw, BloodiedMaw,
        Vicewinder, HuntersCoil, SwiftskinsCoil, Vicepit, HuntersDen, SwiftskinsDen,
        Reawaken, FirstGeneration, SecondGeneration, ThirdGeneration, FourthGeneration, Ouroboros,
        WrithingSnap, UncoiledFury,
        DeathRattle, LastLash, TwinfangBite, TwinbloodBite, TwinfangThresh, TwinbloodThresh,
        FirstLegacy, SecondLegacy, ThirdLegacy, FourthLegacy, UncoiledTwinfang, UncoiledTwinblood,
        Slither, SerpentsIre,
        SecondWind, LegSweep, Bloodbath, ArmsLength, TrueNorth, Feint, Potion
    ]);

    public static bool Accepts(in ActionCatalogEntry entry, uint id) => id == entry.CanonicalId;

    private static ActionCatalogEntry Gcd(string key, uint id, ActionTargetCompatibility target = Hostile) =>
        new(new(key), ActionKind.Gcd, id, target, RequiresReplacementResolution: false);

    private static ActionCatalogEntry Ogcd(string key, uint id, ActionTargetCompatibility target) =>
        new(new(key), ActionKind.Ogcd, id, target, RequiresReplacementResolution: false);
}
