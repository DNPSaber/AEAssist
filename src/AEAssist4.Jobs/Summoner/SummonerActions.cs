using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.CombatRoutine.Contracts.ActionTargetCompatibility;

namespace AEAssist4.Jobs.Summoner;

/// <summary>国服 7.58 召唤师 PvE 动作目录及其稳定键。</summary>
public static class SummonerActions
{
    public static readonly ActionCatalogEntry Ruin = Gcd("ruin", 163, Hostile, replace: true);
    public static readonly ActionCatalogEntry Outburst = Gcd("outburst", 16511, Hostile, replace: true, area: true);
    public static readonly ActionCatalogEntry RuinIV = Gcd("ruin-iv", 7426, Hostile, splash: true);
    public static readonly ActionCatalogEntry SummonCarbuncle = Gcd("summon-carbuncle", 25798, Self);
    public static readonly ActionCatalogEntry Physick = Gcd("physick", 16230, Friendly);
    public static readonly ActionCatalogEntry Resurrection = Gcd("resurrection", 173, DeadPartyMember);

    public static readonly ActionCatalogEntry Aethercharge = Gcd("aethercharge", 25800, Self);
    public static readonly ActionCatalogEntry DreadwyrmTrance = Gcd("dreadwyrm-trance", 3581, Self);
    public static readonly ActionCatalogEntry SummonBahamut = Gcd("summon-bahamut", 7427, Hostile);
    public static readonly ActionCatalogEntry SummonPhoenix = Gcd("summon-phoenix", 25831, Hostile);
    public static readonly ActionCatalogEntry SummonSolarBahamut = Gcd("summon-solar-bahamut", 36992, Hostile);

    public static readonly ActionCatalogEntry AstralImpulse = Gcd("astral-impulse", 25820, Hostile);
    public static readonly ActionCatalogEntry AstralFlare = Gcd("astral-flare", 25821, Hostile, area: true);
    public static readonly ActionCatalogEntry FountainOfFire = Gcd("fountain-of-fire", 16514, Hostile);
    public static readonly ActionCatalogEntry BrandOfPurgatory = Gcd("brand-of-purgatory", 16515, Hostile, area: true);
    public static readonly ActionCatalogEntry UmbralImpulse = Gcd("umbral-impulse", 36994, Hostile);
    public static readonly ActionCatalogEntry UmbralFlare = Gcd("umbral-flare", 36995, Hostile, area: true);

    public static readonly ActionCatalogEntry SummonRuby = Gcd("summon-ruby", 25802, Hostile, replace: true) with
    {
        AreaDamageReplacementId = 25838
    };
    public static readonly ActionCatalogEntry SummonTopaz = Gcd("summon-topaz", 25803, Hostile, replace: true) with
    {
        AreaDamageReplacementId = 25839
    };
    public static readonly ActionCatalogEntry SummonEmerald = Gcd("summon-emerald", 25804, Hostile, replace: true) with
    {
        AreaDamageReplacementId = 25840
    };

    public static readonly ActionCatalogEntry RubyRuin = Gcd("ruby-ruin", 25808, Hostile);
    public static readonly ActionCatalogEntry RubyRuinII = Gcd("ruby-ruin-ii", 25811, Hostile);
    public static readonly ActionCatalogEntry RubyRuinIII = Gcd("ruby-ruin-iii", 25817, Hostile);
    public static readonly ActionCatalogEntry RubyRite = Gcd("ruby-rite", 25823, Hostile);

    public static readonly ActionCatalogEntry TopazRuin = Gcd("topaz-ruin", 25809, Hostile);
    public static readonly ActionCatalogEntry TopazRuinII = Gcd("topaz-ruin-ii", 25812, Hostile);
    public static readonly ActionCatalogEntry TopazRuinIII = Gcd("topaz-ruin-iii", 25818, Hostile);
    public static readonly ActionCatalogEntry TopazRite = Gcd("topaz-rite", 25824, Hostile);

    public static readonly ActionCatalogEntry EmeraldRuin = Gcd("emerald-ruin", 25810, Hostile);
    public static readonly ActionCatalogEntry EmeraldRuinII = Gcd("emerald-ruin-ii", 25813, Hostile);
    public static readonly ActionCatalogEntry EmeraldRuinIII = Gcd("emerald-ruin-iii", 25819, Hostile);
    public static readonly ActionCatalogEntry EmeraldRite = Gcd("emerald-rite", 25825, Hostile);

    public static readonly ActionCatalogEntry RubyOutburst = Gcd("ruby-outburst", 25814, Hostile, area: true);
    public static readonly ActionCatalogEntry RubyDisaster = Gcd("ruby-disaster", 25827, Hostile, area: true);
    public static readonly ActionCatalogEntry RubyCatastrophe = Gcd("ruby-catastrophe", 25832, Hostile, area: true);

    public static readonly ActionCatalogEntry TopazOutburst = Gcd("topaz-outburst", 25815, Hostile, area: true);
    public static readonly ActionCatalogEntry TopazDisaster = Gcd("topaz-disaster", 25828, Hostile, area: true);
    public static readonly ActionCatalogEntry TopazCatastrophe = Gcd("topaz-catastrophe", 25833, Hostile, area: true);

    public static readonly ActionCatalogEntry EmeraldOutburst = Gcd("emerald-outburst", 25816, Hostile, area: true);
    public static readonly ActionCatalogEntry EmeraldDisaster = Gcd("emerald-disaster", 25829, Hostile, area: true);
    public static readonly ActionCatalogEntry EmeraldCatastrophe = Gcd("emerald-catastrophe", 25834, Hostile, area: true);

    public static readonly ActionCatalogEntry CrimsonCyclone = Gcd("crimson-cyclone", 25835, Hostile, splash: true);
    public static readonly ActionCatalogEntry CrimsonStrike = Gcd("crimson-strike", 25885, Hostile, splash: true);
    public static readonly ActionCatalogEntry Slipstream = Gcd("slipstream", 25837, Hostile, splash: true);

    public static readonly ActionCatalogEntry MountainBuster = Ogcd("mountain-buster", 25836, Hostile, splash: true);
    public static readonly ActionCatalogEntry Deathflare = Ogcd("deathflare", 3582, Hostile, splash: true);
    public static readonly ActionCatalogEntry Rekindle = Ogcd("rekindle", 25830, Friendly);
    public static readonly ActionCatalogEntry Sunflare = Ogcd("sunflare", 36996, Hostile, splash: true);
    public static readonly ActionCatalogEntry EnkindleBahamut = Ogcd("enkindle-bahamut", 7429, Hostile, splash: true);
    public static readonly ActionCatalogEntry EnkindlePhoenix = Ogcd("enkindle-phoenix", 16516, Hostile, splash: true);
    public static readonly ActionCatalogEntry EnkindleSolarBahamut = Ogcd("enkindle-solar-bahamut", 36998, Hostile, splash: true);

    public static readonly ActionCatalogEntry EnergyDrain = Ogcd("energy-drain", 16508, Hostile);
    public static readonly ActionCatalogEntry EnergySiphon = Ogcd("energy-siphon", 16510, Hostile, area: true);
    public static readonly ActionCatalogEntry Fester = Ogcd("fester", 181, Hostile, replace: true);
    public static readonly ActionCatalogEntry Painflare = Ogcd("painflare", 3578, Hostile, area: true);

    public static readonly ActionCatalogEntry SearingLight = Ogcd("searing-light", 25801, Self) with { StartsBurst = true };
    public static readonly ActionCatalogEntry SearingFlash = Ogcd("searing-flash", 36991, Hostile, splash: true);
    public static readonly ActionCatalogEntry RadiantAegis = Ogcd("radiant-aegis", 25799, Self);
    public static readonly ActionCatalogEntry LuxSolaris = Ogcd("lux-solaris", 36997, Self);

    public static readonly ActionCatalogEntry Addle = Ogcd("addle", 7560, Hostile);
    public static readonly ActionCatalogEntry Swiftcast = Ogcd("swiftcast", 7561, Self);
    public static readonly ActionCatalogEntry LucidDreaming = Ogcd("lucid-dreaming", 7562, Self);
    public static readonly ActionCatalogEntry Surecast = Ogcd("surecast", 7559, Self);
    public static readonly ActionCatalogEntry Potion = new(new("potion"), ActionKind.Potion, 0, Self, false);

    public static readonly ActionCatalog Catalog = new([
        Ruin, Outburst, RuinIV, SummonCarbuncle, Physick, Resurrection,
        Aethercharge, DreadwyrmTrance, SummonBahamut, SummonPhoenix, SummonSolarBahamut,
        AstralImpulse, AstralFlare, FountainOfFire, BrandOfPurgatory, UmbralImpulse, UmbralFlare,
        SummonRuby, SummonTopaz, SummonEmerald,
        RubyRuin, RubyRuinII, RubyRuinIII, RubyRite,
        TopazRuin, TopazRuinII, TopazRuinIII, TopazRite,
        EmeraldRuin, EmeraldRuinII, EmeraldRuinIII, EmeraldRite,
        RubyOutburst, RubyDisaster, RubyCatastrophe,
        TopazOutburst, TopazDisaster, TopazCatastrophe,
        EmeraldOutburst, EmeraldDisaster, EmeraldCatastrophe,
        CrimsonCyclone, CrimsonStrike, Slipstream,
        MountainBuster, Deathflare, Rekindle, Sunflare,
        EnkindleBahamut, EnkindlePhoenix, EnkindleSolarBahamut,
        EnergyDrain, EnergySiphon, Fester, Painflare,
        SearingLight, SearingFlash, RadiantAegis, LuxSolaris,
        Addle, Swiftcast, LucidDreaming, Surecast, Potion
    ]);

    private static ActionCatalogEntry Gcd(string key, uint id, ActionTargetCompatibility target,
        bool replace = false, bool area = false, bool splash = false) =>
        new(new(key), ActionKind.Gcd, id, target, replace) { IsOffensiveAoe = area, DealsAreaDamage = splash };

    private static ActionCatalogEntry Ogcd(string key, uint id, ActionTargetCompatibility target,
        bool replace = false, bool area = false, bool splash = false) =>
        new(new(key), ActionKind.Ogcd, id, target, replace) { IsOffensiveAoe = area, DealsAreaDamage = splash };
}
