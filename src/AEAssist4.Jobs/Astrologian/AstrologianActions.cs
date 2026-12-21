using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.CombatRoutine.Contracts.ActionTargetCompatibility;

namespace AEAssist4.Jobs.Astrologian;

/// <summary>占星术士 PvE 动作目录及其稳定键与替换/升级 ID。</summary>
public static class AstrologianActions
{
    public const uint MaleficIIId = 3598;
    public const uint MaleficIIIId = 7442;
    public const uint MaleficIVId = 16555;
    public const uint FallMaleficId = 25871;
    public const uint CombustIIId = 3608;
    public const uint CombustIIIId = 16554;
    public const uint GravityIIId = 25872;
    public const uint HeliosConjunctionId = 37030;
    public const uint UmbralDrawId = 37018;
    public const uint TheBalanceId = 37023;
    public const uint TheArrowId = 37024;
    public const uint TheSpireId = 37025;
    public const uint TheSpearId = 37026;
    public const uint TheBoleId = 37027;
    public const uint TheEwerId = 37028;
    public const uint LordOfCrownsId = 7444;
    public const uint LadyOfCrownsId = 7445;
    public const uint StellarDetonationId = 8324;
    public const uint HoroscopeDetonateId = 16558;
    public const uint AscendId = 3603;
    public const uint SwiftcastId = 7561;
    public const uint LucidDreamingId = 7562;

    public static readonly ActionCatalogEntry Filler = Gcd("malefic", 3596, Hostile, replace: true);
    public static readonly ActionCatalogEntry Dot = Gcd("combust", 3599, Hostile, replace: true);
    public static readonly ActionCatalogEntry Gravity = Gcd("gravity", 3615, Hostile, replace: true) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry Benefic = Gcd("benefic", 3594, Friendly);
    public static readonly ActionCatalogEntry BeneficII = Gcd("benefic-ii", 3610, Friendly);
    public static readonly ActionCatalogEntry AspectedBenefic = Gcd("aspected-benefic", 3595, Friendly);
    public static readonly ActionCatalogEntry Helios = Gcd("helios", 3600, Self);
    public static readonly ActionCatalogEntry AspectedHelios = Gcd("aspected-helios", 3601, Self, replace: true);
    public static readonly ActionCatalogEntry Macrocosmos = Gcd("macrocosmos", 25874, Self) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry Esuna = Gcd("esuna", 7568, Friendly);

    public static readonly ActionCatalogEntry Lightspeed = Ogcd("lightspeed", 3606, Self);
    public static readonly ActionCatalogEntry EssentialDignity = Ogcd("essential-dignity", 3614, Friendly);
    public static readonly ActionCatalogEntry Synastry = Ogcd("synastry", 3612, Friendly);
    public static readonly ActionCatalogEntry Divination = Ogcd("divination", 16552, Self) with { StartsBurst = true };
    public static readonly ActionCatalogEntry Oracle = Ogcd("oracle", 37029, Hostile) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry AstralDraw = Ogcd("astral-draw", 37017, Self, replace: true);
    public static readonly ActionCatalogEntry PlayI = Ogcd("play-i", 37019, Friendly, replace: true);
    public static readonly ActionCatalogEntry PlayII = Ogcd("play-ii", 37020, Friendly, replace: true);
    public static readonly ActionCatalogEntry PlayIII = Ogcd("play-iii", 37021, Friendly, replace: true);
    public static readonly ActionCatalogEntry MinorArcana = Ogcd("minor-arcana", 37022, Self, replace: true)
        with { AreaDamageReplacementId = LordOfCrownsId };
    public static readonly ActionCatalogEntry CollectiveUnconscious = Ogcd("collective-unconscious", 3613, Self);
    public static readonly ActionCatalogEntry CelestialOpposition = Ogcd("celestial-opposition", 16553, Self);
    public static readonly ActionCatalogEntry EarthlyStar = Ogcd("earthly-star", 7439, Ground, replace: true)
        with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry StellarDetonation = Ogcd("stellar-detonation", StellarDetonationId, Self)
        with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry CelestialIntersection = Ogcd("celestial-intersection", 16556, Friendly);
    public static readonly ActionCatalogEntry Horoscope = Ogcd("horoscope", 16557, Self, replace: true);
    public static readonly ActionCatalogEntry NeutralSect = Ogcd("neutral-sect", 16559, Self);
    public static readonly ActionCatalogEntry SunSign = Ogcd("sun-sign", 37031, Self);
    public static readonly ActionCatalogEntry Exaltation = Ogcd("exaltation", 25873, Friendly);
    public static readonly ActionCatalogEntry Microcosmos = Ogcd("microcosmos", 25875, Self);
    public static readonly ActionCatalogEntry Surecast = Ogcd("surecast", 7559, Self);
    public static readonly ActionCatalogEntry Potion = new(new("potion"), ActionKind.Potion, 0, Self, false);

    public static readonly ActionCatalog Catalog = new([
        Filler, Dot, Gravity, Benefic, BeneficII, AspectedBenefic, Helios, AspectedHelios, Macrocosmos, Esuna,
        Lightspeed, EssentialDignity, Synastry, Divination, Oracle, AstralDraw, PlayI, PlayII, PlayIII, MinorArcana,
        CollectiveUnconscious, CelestialOpposition, EarthlyStar, StellarDetonation, CelestialIntersection,
        Horoscope, NeutralSect, SunSign, Exaltation, Microcosmos, Surecast, Potion
    ]);

    private static ActionCatalogEntry Gcd(string key, uint id, ActionTargetCompatibility target, bool replace = false) =>
        new(new(key), ActionKind.Gcd, id, target, replace);

    private static ActionCatalogEntry Ogcd(string key, uint id, ActionTargetCompatibility target, bool replace = false) =>
        new(new(key), ActionKind.Ogcd, id, target, replace);
}
