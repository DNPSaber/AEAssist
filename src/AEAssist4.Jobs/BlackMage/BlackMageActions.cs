using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Jobs.BlackMage;

/// <summary>国服 7.58 黑魔法师 PvE 动作目录：保留各等级实际技能条目。</summary>
public static class BlackMageActions
{
    public static readonly ActionCatalogEntry Blizzard = Spell("blizzard", 142);
    public static readonly ActionCatalogEntry Fire = Spell("fire", 141);
    public static readonly ActionCatalogEntry Transpose = Ability("transpose", 149, self: true) with { RequiresExactActionId = true };
    public static readonly ActionCatalogEntry Thunder = Spell("thunder", 144);
    public static readonly ActionCatalogEntry Addle = Ability("addle", 7560);
    public static readonly ActionCatalogEntry BlizzardII = Spell("blizzard-ii", 25793, area: true);
    public static readonly ActionCatalogEntry LucidDreaming = Ability("lucid-dreaming", 7562, self: true);
    public static readonly ActionCatalogEntry Scathe = Spell("scathe", 156) with { RequiresExactActionId = true };
    public static readonly ActionCatalogEntry FireII = Spell("fire-ii", 147, area: true);
    public static readonly ActionCatalogEntry Swiftcast = Ability("swiftcast", 7561, self: true);
    public static readonly ActionCatalogEntry ThunderII = Spell("thunder-ii", 7447, area: true);
    public static readonly ActionCatalogEntry Manaward = Ability("manaward", 157, self: true);
    public static readonly ActionCatalogEntry Manafont = Ability("manafont", 158, self: true);
    public static readonly ActionCatalogEntry FireIII = Spell("fire-iii", 152);
    public static readonly ActionCatalogEntry BlizzardIII = Spell("blizzard-iii", 154);
    public static readonly ActionCatalogEntry UmbralSoul = Spell("umbral-soul", 16506, self: true);
    public static readonly ActionCatalogEntry Freeze = Spell("freeze", 159, area: true);
    public static readonly ActionCatalogEntry Surecast = Ability("surecast", 7559, self: true);
    public static readonly ActionCatalogEntry ThunderIII = Spell("thunder-iii", 153);
    public static readonly ActionCatalogEntry AetherialManipulation = FriendlyAbility("aetherial-manipulation", 155);
    public static readonly ActionCatalogEntry Flare = Spell("flare", 162, area: true);
    public static readonly ActionCatalogEntry LeyLines = Ability("ley-lines", 3573, self: true) with { StartsBurst = true };
    public static readonly ActionCatalogEntry BlizzardIV = Spell("blizzard-iv", 3576);
    public static readonly ActionCatalogEntry FireIV = Spell("fire-iv", 3577);
    public static readonly ActionCatalogEntry BetweenTheLines = Ability("between-the-lines", 7419, self: true);
    public static readonly ActionCatalogEntry ThunderIV = Spell("thunder-iv", 7420, area: true);
    public static readonly ActionCatalogEntry Triplecast = Ability("triplecast", 7421, self: true);
    public static readonly ActionCatalogEntry Foul = Spell("foul", 7422, area: true) with { RequiresExactActionId = true };
    public static readonly ActionCatalogEntry Despair = Spell("despair", 16505);
    public static readonly ActionCatalogEntry Xenoglossy = Spell("xenoglossy", 16507) with { RequiresExactActionId = true };
    public static readonly ActionCatalogEntry HighFireII = Spell("high-fire-ii", 25794, area: true);
    public static readonly ActionCatalogEntry HighBlizzardII = Spell("high-blizzard-ii", 25795, area: true);
    public static readonly ActionCatalogEntry Amplifier = Ability("amplifier", 25796, self: true);
    public static readonly ActionCatalogEntry Paradox = Spell("paradox", 25797);
    public static readonly ActionCatalogEntry HighThunder = Spell("high-thunder", 36986);
    public static readonly ActionCatalogEntry HighThunderII = Spell("high-thunder-ii", 36987, area: true);
    public static readonly ActionCatalogEntry Retrace = Ability("retrace", 36988, self: true);
    public static readonly ActionCatalogEntry FlareStar = Spell("flare-star", 36989, splash: true);
    public static readonly ActionCatalogEntry Potion = new(new("potion"), ActionKind.Potion, 0, ActionTargetCompatibility.Self, false);

    public static readonly ActionCatalog Catalog = new([
        Blizzard, Fire, Transpose, Thunder, Addle, BlizzardII, LucidDreaming, Scathe, FireII, Swiftcast,
        ThunderII, Manaward, Manafont, FireIII, BlizzardIII, UmbralSoul, Freeze, Surecast, ThunderIII,
        AetherialManipulation, Flare, LeyLines, BlizzardIV, FireIV, BetweenTheLines, ThunderIV, Triplecast,
        Foul, Despair, Xenoglossy, HighFireII, HighBlizzardII, Amplifier, Paradox, HighThunder, HighThunderII,
        Retrace, FlareStar, Potion
    ]);

    private static ActionCatalogEntry Spell(string key, uint id, bool self = false, bool area = false, bool splash = false) =>
        new(new(key), ActionKind.Gcd, id, self ? ActionTargetCompatibility.Self : ActionTargetCompatibility.Hostile, false)
        { IsOffensiveAoe = area, DealsAreaDamage = splash };

    private static ActionCatalogEntry Ability(string key, uint id, bool self = false) =>
        new(new(key), ActionKind.Ogcd, id, self ? ActionTargetCompatibility.Self : ActionTargetCompatibility.Hostile, false);

    private static ActionCatalogEntry FriendlyAbility(string key, uint id) =>
        new(new(key), ActionKind.Ogcd, id, ActionTargetCompatibility.Friendly, false);
}
