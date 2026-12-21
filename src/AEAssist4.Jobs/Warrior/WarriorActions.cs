using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.CombatRoutine.Contracts.ActionTargetCompatibility;

namespace AEAssist4.Jobs.Warrior;

/// <summary>稳定动作键与国服 PvE 动作 ID。</summary>
public static class WarriorActions
{
    public const uint FellCleaveId = 3549;
    public const uint DecimateId = 3550;
    public const uint InnerReleaseId = 7389;
    private const uint PrimalWrathId = 36924;
    public const uint BloodwhettingId = 25751;
    public const uint DamnationId = 36923;

    public static readonly ActionCatalogEntry HeavySwing = Gcd("heavy-swing", 31);
    public static readonly ActionCatalogEntry Maim = Gcd("maim", 37);
    public static readonly ActionCatalogEntry StormsPath = Gcd("storms-path", 42);
    public static readonly ActionCatalogEntry StormsEye = Gcd("storms-eye", 45);
    public static readonly ActionCatalogEntry Tomahawk = Gcd("tomahawk", 46);
    public static readonly ActionCatalogEntry Overpower = Gcd("overpower", 41, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry Tempest = Gcd("mythril-tempest", 16462, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry SingleSpender = Gcd("inner-beast", 49, replace: true);
    public static readonly ActionCatalogEntry AreaSpender = Gcd("steel-cyclone", 51, Self, replace: true) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry InnerChaos = Gcd("inner-chaos", 16465);
    public static readonly ActionCatalogEntry ChaoticCyclone = Gcd("chaotic-cyclone", 16463, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry Rend = Gcd("primal-rend", 25753) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry Ruination = Gcd("primal-ruination", 36925) with { DealsAreaDamage = true };

    public static readonly ActionCatalogEntry Burst = Ogcd("berserk", 38, replace: true)
        with { StartsBurst = true, AreaDamageReplacementId = PrimalWrathId };
    public static readonly ActionCatalogEntry Infuriate = Ogcd("infuriate", 52);
    public static readonly ActionCatalogEntry Wrath = Ogcd("primal-wrath", PrimalWrathId) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry Upheaval = Ogcd("upheaval", 7387, Hostile);
    public static readonly ActionCatalogEntry Orogeny = Ogcd("orogeny", 25752) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry Onslaught = Ogcd("onslaught", 7386, Hostile);
    // 供职业定义提供守护事实；自动施放由宿主共通技能决定。
    internal static readonly ActionCatalogEntry Defiance = Ogcd("defiance", 48);
    public static readonly ActionCatalogEntry Provoke = Ogcd("provoke", 7533, Hostile);
    public static readonly ActionCatalogEntry Interject = Ogcd("interject", 7538, Hostile);
    public static readonly ActionCatalogEntry Intuition = Ogcd("raw-intuition", 3551, replace: true);
    public static readonly ActionCatalogEntry NascentFlash = Ogcd("nascent-flash", 16464, Friendly);
    public static readonly ActionCatalogEntry Equilibrium = Ogcd("equilibrium", 3552);
    public static readonly ActionCatalogEntry Thrill = Ogcd("thrill-of-battle", 40);
    public static readonly ActionCatalogEntry Rampart = Ogcd("rampart", 7531);
    public static readonly ActionCatalogEntry Vengeance = Ogcd("vengeance", 44, replace: true);
    public static readonly ActionCatalogEntry Holmgang = Ogcd("holmgang", 43);
    public static readonly ActionCatalogEntry Shake = Ogcd("shake-it-off", 7388);
    public static readonly ActionCatalogEntry Reprisal = Ogcd("reprisal", 7535);
    public static readonly ActionCatalogEntry Shirk = Ogcd("shirk", 7537, Friendly);
    public static readonly ActionCatalogEntry ArmsLength = Ogcd("arms-length", 7548);
    public static readonly ActionCatalogEntry Potion = new(new("potion"), ActionKind.Potion, 0, Self, false);

    public static readonly ActionCatalog Catalog = new([
        HeavySwing, Maim, StormsPath, StormsEye, Tomahawk, Overpower, Tempest, SingleSpender, AreaSpender,
        InnerChaos, ChaoticCyclone, Rend, Ruination, Burst, Infuriate, Wrath, Upheaval, Orogeny, Onslaught,
        Provoke, Interject, Intuition, NascentFlash, Equilibrium, Thrill, Rampart, Vengeance, Holmgang, Shake, Reprisal, Shirk, ArmsLength, Potion
    ]);

    // 职业升级允许替换；原初的混沌和原初的怒震各有自己的动作键。
    public static bool Accepts(in ActionCatalogEntry entry, uint id) =>
        id == entry.CanonicalId
        || (entry.CanonicalId, id) is (49, FellCleaveId) or (51, DecimateId)
            or (38, InnerReleaseId) or (3551, BloodwhettingId) or (44, DamnationId);

    private static ActionCatalogEntry Gcd(string key, uint id, ActionTargetCompatibility target = Hostile, bool replace = false) =>
        new(new(key), ActionKind.Gcd, id, target, replace);

    private static ActionCatalogEntry Ogcd(string key, uint id, ActionTargetCompatibility target = Self, bool replace = false) =>
        new(new(key), ActionKind.Ogcd, id, target, replace);
}
