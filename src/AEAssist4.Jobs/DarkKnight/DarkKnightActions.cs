using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.CombatRoutine.Contracts.ActionTargetCompatibility;

namespace AEAssist4.Jobs.DarkKnight;

/// <summary>稳定动作键与国服 7.58 PvE 暗黑骑士动作 ID。</summary>
public static class DarkKnightActions
{
    public const uint FloodOfShadowId = 16469;
    public const uint EdgeOfShadowId = 16470;
    public const uint DeliriumId = 7390;
    public const uint ShadowedVigilId = 36927;

    public static readonly ActionCatalogEntry HardSlash = Gcd("hard-slash", 3617);
    public static readonly ActionCatalogEntry SyphonStrike = Gcd("syphon-strike", 3623);
    public static readonly ActionCatalogEntry Souleater = Gcd("souleater", 3632);
    public static readonly ActionCatalogEntry Unmend = Gcd("unmend", 3624);
    public static readonly ActionCatalogEntry Unleash = Gcd("unleash", 3621, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry StalwartSoul = Gcd("stalwart-soul", 16468, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry Bloodspiller = Gcd("bloodspiller", 7392);
    public static readonly ActionCatalogEntry Quietus = Gcd("quietus", 7391, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry ScarletDelirium = Gcd("scarlet-delirium", 36928);
    public static readonly ActionCatalogEntry Comeuppance = Gcd("comeuppance", 36929);
    public static readonly ActionCatalogEntry Torcleaver = Gcd("torcleaver", 36930);
    public static readonly ActionCatalogEntry Impalement = Gcd("impalement", 36931, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry Disesteem = Gcd("disesteem", 36932) with { DealsAreaDamage = true };

    public static readonly ActionCatalogEntry FloodOfDarkness = Ogcd("flood-of-darkness", 16466, Hostile, replace: true)
        with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry EdgeOfDarkness = Ogcd("edge-of-darkness", 16467, Hostile, replace: true);
    public static readonly ActionCatalogEntry BloodWeapon = Ogcd("blood-weapon", 3625, Self, replace: true)
        with { StartsBurst = true };
    public static readonly ActionCatalogEntry SaltedEarth = Ogcd("salted-earth", 3639, Self) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry SaltAndDarkness = Ogcd("salt-and-darkness", 25755, Self) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry AbyssalDrain = Ogcd("abyssal-drain", 3641, Hostile) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry CarveAndSpit = Ogcd("carve-and-spit", 3643, Hostile);
    public static readonly ActionCatalogEntry LivingShadow = Ogcd("living-shadow", 16472, Self) with { StartsBurst = true };
    public static readonly ActionCatalogEntry Shadowbringer = Ogcd("shadowbringer", 25757, Hostile) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry Shadowstride = Ogcd("shadowstride", 36926, Hostile);

    // 供职业定义提供深恶痛绝事实；自动施放由宿主共通技能决定。
    internal static readonly ActionCatalogEntry Grit = Ogcd("grit", 3629);
    public static readonly ActionCatalogEntry Provoke = Ogcd("provoke", 7533, Hostile);
    public static readonly ActionCatalogEntry LowBlow = Ogcd("low-blow", 7540, Hostile);
    public static readonly ActionCatalogEntry Interject = Ogcd("interject", 7538, Hostile);
    public static readonly ActionCatalogEntry TheBlackestNight = Ogcd("the-blackest-night", 7393, Friendly);
    public static readonly ActionCatalogEntry Oblation = Ogcd("oblation", 25754, Friendly);
    public static readonly ActionCatalogEntry DarkMind = Ogcd("dark-mind", 3634);
    public static readonly ActionCatalogEntry Rampart = Ogcd("rampart", 7531);
    public static readonly ActionCatalogEntry ShadowWall = Ogcd("shadow-wall", 3636, replace: true);
    public static readonly ActionCatalogEntry LivingDead = Ogcd("living-dead", 3638);
    public static readonly ActionCatalogEntry DarkMissionary = Ogcd("dark-missionary", 16471);
    public static readonly ActionCatalogEntry Reprisal = Ogcd("reprisal", 7535);
    public static readonly ActionCatalogEntry Shirk = Ogcd("shirk", 7537, Friendly);
    public static readonly ActionCatalogEntry ArmsLength = Ogcd("arms-length", 7548);
    public static readonly ActionCatalogEntry Potion = new(new("potion"), ActionKind.Potion, 0, Self, false);

    public static readonly ActionCatalog Catalog = new([
        HardSlash, SyphonStrike, Souleater, Unmend, Unleash, StalwartSoul,
        Bloodspiller, Quietus, ScarletDelirium, Comeuppance, Torcleaver, Impalement, Disesteem,
        FloodOfDarkness, EdgeOfDarkness, BloodWeapon, SaltedEarth, SaltAndDarkness,
        AbyssalDrain, CarveAndSpit, LivingShadow, Shadowbringer, Shadowstride,
        Provoke, LowBlow, Interject, TheBlackestNight, Oblation, DarkMind, Rampart,
        ShadowWall, LivingDead, DarkMissionary, Reprisal, Shirk, ArmsLength, Potion
    ]);

    /// <summary>校验解析后的实际动作 ID 是否匹配条目或职业等级替换形态。</summary>
    public static bool Accepts(in ActionCatalogEntry entry, uint id) =>
        id == entry.CanonicalId
        || (entry.CanonicalId, id) is (16466, FloodOfShadowId) or (16467, EdgeOfShadowId)
            or (3625, DeliriumId) or (3636, ShadowedVigilId);

    private static ActionCatalogEntry Gcd(string key, uint id, ActionTargetCompatibility target = Hostile, bool replace = false) =>
        new(new(key), ActionKind.Gcd, id, target, replace);

    private static ActionCatalogEntry Ogcd(string key, uint id, ActionTargetCompatibility target = Self, bool replace = false) =>
        new(new(key), ActionKind.Ogcd, id, target, replace);
}
