using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.CombatRoutine.Contracts.ActionTargetCompatibility;

namespace AEAssist4.Jobs.Paladin;

/// <summary>稳定动作键与国服 7.58 PvE 骑士动作 ID。</summary>
public static class PaladinActions
{
    public const uint RoyalAuthorityId = 3539;
    public const uint ExpiacionId = 25747;
    public const uint ImperatorId = 36921;
    public const uint HolySheltronId = 25746;
    public const uint GuardianId = 36920;

    public static readonly ActionCatalogEntry FastBlade = Gcd("fast-blade", 9);
    public static readonly ActionCatalogEntry RiotBlade = Gcd("riot-blade", 15);
    public static readonly ActionCatalogEntry RageOfHalone = Gcd("rage-of-halone", 21, replace: true);
    public static readonly ActionCatalogEntry ShieldLob = Gcd("shield-lob", 24);
    public static readonly ActionCatalogEntry ShieldBash = Gcd("shield-bash", 16);
    public static readonly ActionCatalogEntry TotalEclipse = Gcd("total-eclipse", 7381, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry Prominence = Gcd("prominence", 16457, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry GoringBlade = Gcd("goring-blade", 3538);
    public static readonly ActionCatalogEntry Atonement = Gcd("atonement", 16460);
    public static readonly ActionCatalogEntry Supplication = Gcd("supplication", 36918);
    public static readonly ActionCatalogEntry Sepulchre = Gcd("sepulchre", 36919);
    public static readonly ActionCatalogEntry HolySpirit = Gcd("holy-spirit", 7384);
    public static readonly ActionCatalogEntry HolyCircle = Gcd("holy-circle", 16458, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry Confiteor = Gcd("confiteor", 16459) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry BladeOfFaith = Gcd("blade-of-faith", 25748) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry BladeOfTruth = Gcd("blade-of-truth", 25749) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry BladeOfValor = Gcd("blade-of-valor", 25750) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry Clemency = Gcd("clemency", 3541, Friendly);

    public static readonly ActionCatalogEntry FightOrFlight = Ogcd("fight-or-flight", 20) with { StartsBurst = true };
    public static readonly ActionCatalogEntry Requiescat = Ogcd("requiescat", 7383, Hostile, replace: true)
        with { StartsBurst = true, AreaDamageReplacementId = ImperatorId };
    public static readonly ActionCatalogEntry BladeOfHonor = Ogcd("blade-of-honor", 36922, Hostile) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry CircleOfScorn = Ogcd("circle-of-scorn", 23) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry SpiritsWithin = Ogcd("spirits-within", 29, Hostile, replace: true)
        with { AreaDamageReplacementId = ExpiacionId };
    public static readonly ActionCatalogEntry Intervene = Ogcd("intervene", 16461, Hostile);

    // 供职业定义提供钢铁信念事实；自动施放由宿主共通技能决定。
    internal static readonly ActionCatalogEntry IronWill = Ogcd("iron-will", 28);
    public static readonly ActionCatalogEntry Sheltron = Ogcd("sheltron", 3542, replace: true);
    public static readonly ActionCatalogEntry Sentinel = Ogcd("sentinel", 17, replace: true);
    public static readonly ActionCatalogEntry HallowedGround = Ogcd("hallowed-ground", 30);
    public static readonly ActionCatalogEntry Bulwark = Ogcd("bulwark", 22);
    public static readonly ActionCatalogEntry DivineVeil = Ogcd("divine-veil", 3540);
    public static readonly ActionCatalogEntry PassageOfArms = Ogcd("passage-of-arms", 7385);
    public static readonly ActionCatalogEntry Intervention = Ogcd("intervention", 7382, Friendly);
    public static readonly ActionCatalogEntry Cover = Ogcd("cover", 27, Friendly);

    public static readonly ActionCatalogEntry Rampart = Ogcd("rampart", 7531);
    public static readonly ActionCatalogEntry Provoke = Ogcd("provoke", 7533, Hostile);
    public static readonly ActionCatalogEntry Reprisal = Ogcd("reprisal", 7535);
    public static readonly ActionCatalogEntry Shirk = Ogcd("shirk", 7537, Friendly);
    public static readonly ActionCatalogEntry Interject = Ogcd("interject", 7538, Hostile);
    public static readonly ActionCatalogEntry LowBlow = Ogcd("low-blow", 7540, Hostile);
    public static readonly ActionCatalogEntry ArmsLength = Ogcd("arms-length", 7548);
    public static readonly ActionCatalogEntry Potion = new(new("potion"), ActionKind.Potion, 0, Self, false);

    public static readonly ActionCatalog Catalog = new([
        FastBlade, RiotBlade, RageOfHalone, ShieldLob, ShieldBash, TotalEclipse, Prominence,
        GoringBlade, Atonement, Supplication, Sepulchre, HolySpirit, HolyCircle,
        Confiteor, BladeOfFaith, BladeOfTruth, BladeOfValor, Clemency,
        FightOrFlight, Requiescat, BladeOfHonor, CircleOfScorn, SpiritsWithin, Intervene,
        Sheltron, Sentinel, HallowedGround, Bulwark, DivineVeil, PassageOfArms, Intervention, Cover,
        Rampart, Provoke, Reprisal, Shirk, Interject, LowBlow, ArmsLength, Potion
    ]);

    // 无条件等级升级允许替换；条件/连击替换各自保有独立动作键，不混认其它形态。
    public static bool Accepts(in ActionCatalogEntry entry, uint id) =>
        id == entry.CanonicalId
        || (entry.CanonicalId, id) is (21, RoyalAuthorityId) or (29, ExpiacionId)
            or (7383, ImperatorId) or (3542, HolySheltronId) or (17, GuardianId);

    private static ActionCatalogEntry Gcd(string key, uint id, ActionTargetCompatibility target = Hostile, bool replace = false) =>
        new(new(key), ActionKind.Gcd, id, target, replace);

    private static ActionCatalogEntry Ogcd(string key, uint id, ActionTargetCompatibility target = Self, bool replace = false) =>
        new(new(key), ActionKind.Ogcd, id, target, replace);
}
