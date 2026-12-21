using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Jobs.RedMage;

/// <summary>国服 7.58 PvE 赤魔法师动作目录。条件替换与等级升级保留各实际动作条目。</summary>
public static class RedMageActions
{
    public static readonly ActionCatalogEntry Jolt = Spell("jolt", 7503);
    public static readonly ActionCatalogEntry JoltII = Spell("jolt-ii", 7524);
    public static readonly ActionCatalogEntry JoltIII = Spell("jolt-iii", 37004);
    public static readonly ActionCatalogEntry Verthunder = Spell("verthunder", 7505);
    public static readonly ActionCatalogEntry VerthunderIII = Spell("verthunder-iii", 25855);
    public static readonly ActionCatalogEntry Veraero = Spell("veraero", 7507);
    public static readonly ActionCatalogEntry VeraeroIII = Spell("veraero-iii", 25856);
    public static readonly ActionCatalogEntry Verfire = Spell("verfire", 7510);
    public static readonly ActionCatalogEntry Verstone = Spell("verstone", 7511);

    public static readonly ActionCatalogEntry Scatter = Spell("scatter", 7509, area: true);
    public static readonly ActionCatalogEntry Impact = Spell("impact", 16526, area: true);
    public static readonly ActionCatalogEntry VerthunderII = Spell("verthunder-ii", 16524, area: true);
    public static readonly ActionCatalogEntry VeraeroII = Spell("veraero-ii", 16525, area: true);
    public static readonly ActionCatalogEntry GrandImpact = Spell("grand-impact", 37006, splash: true);

    public static readonly ActionCatalogEntry Riposte = Spell("riposte", 7504);
    public static readonly ActionCatalogEntry EnchantedRiposte = Spell("enchanted-riposte", 7527);
    public static readonly ActionCatalogEntry Zwerchhau = Spell("zwerchhau", 7512);
    public static readonly ActionCatalogEntry EnchantedZwerchhau = Spell("enchanted-zwerchhau", 7528);
    public static readonly ActionCatalogEntry Redoublement = Spell("redoublement", 7516);
    public static readonly ActionCatalogEntry EnchantedRedoublement = Spell("enchanted-redoublement", 7529);
    public static readonly ActionCatalogEntry RangedRiposte = Spell("ranged-riposte", 45960);
    public static readonly ActionCatalogEntry RangedZwerchhau = Spell("ranged-zwerchhau", 45961);
    public static readonly ActionCatalogEntry RangedRedoublement = Spell("ranged-redoublement", 45962);

    public static uint NormalizeBlade(uint id) => id switch
    {
        45960 => EnchantedRiposte.CanonicalId,
        45961 => EnchantedZwerchhau.CanonicalId,
        45962 => EnchantedRedoublement.CanonicalId,
        _ => id
    };
    public static readonly ActionCatalogEntry Moulinet = Spell("moulinet", 7513, area: true);
    public static readonly ActionCatalogEntry EnchantedMoulinet = Spell("enchanted-moulinet", 7530, area: true);
    public static readonly ActionCatalogEntry EnchantedMoulinetDeux = Spell("enchanted-moulinet-deux", 37002, area: true);
    public static readonly ActionCatalogEntry EnchantedMoulinetTrois = Spell("enchanted-moulinet-trois", 37003, area: true);
    public static readonly ActionCatalogEntry Reprise = Spell("reprise", 16529);
    public static readonly ActionCatalogEntry EnchantedReprise = Spell("enchanted-reprise", 16528);

    public static readonly ActionCatalogEntry Verflare = Spell("verflare", 7525, splash: true);
    public static readonly ActionCatalogEntry Verholy = Spell("verholy", 7526, splash: true);
    public static readonly ActionCatalogEntry Scorch = Spell("scorch", 16530, splash: true);
    public static readonly ActionCatalogEntry Resolution = Spell("resolution", 25858, splash: true);

    public static readonly ActionCatalogEntry Vercure = new(new("vercure"), ActionKind.Gcd, 7514, ActionTargetCompatibility.Friendly, false);
    public static readonly ActionCatalogEntry Verraise = new(new("verraise"), ActionKind.Gcd, 7523, ActionTargetCompatibility.DeadPartyMember, false);

    public static readonly ActionCatalogEntry CorpsACorps = Ability("corps-a-corps", 7506);
    public static readonly ActionCatalogEntry Engagement = Ability("engagement", 16527);
    public static readonly ActionCatalogEntry Displacement = Ability("displacement", 7515);
    public static readonly ActionCatalogEntry Fleche = Ability("fleche", 7517);
    public static readonly ActionCatalogEntry ContreSixte = Ability("contre-sixte", 7519, splash: true);
    public static readonly ActionCatalogEntry Acceleration = Ability("acceleration", 7518, self: true);
    public static readonly ActionCatalogEntry Embolden = Ability("embolden", 7520, self: true) with { StartsBurst = true };
    public static readonly ActionCatalogEntry Manafication = Ability("manafication", 7521, self: true);
    public static readonly ActionCatalogEntry MagickBarrier = Ability("magick-barrier", 25857, self: true);
    public static readonly ActionCatalogEntry ViceOfThorns = Ability("vice-of-thorns", 37005, splash: true);
    public static readonly ActionCatalogEntry Prefulgence = Ability("prefulgence", 37007, splash: true);

    public static readonly ActionCatalogEntry Addle = Ability("addle", 7560);
    public static readonly ActionCatalogEntry Swiftcast = Ability("swiftcast", 7561, self: true);
    public static readonly ActionCatalogEntry LucidDreaming = Ability("lucid-dreaming", 7562, self: true);
    public static readonly ActionCatalogEntry Surecast = Ability("surecast", 7559, self: true);
    public static readonly ActionCatalogEntry Potion = new(new("potion"), ActionKind.Potion, 0, ActionTargetCompatibility.Self, false);

    public static readonly ActionCatalog Catalog = new([
        Jolt, JoltII, JoltIII, Verthunder, VerthunderIII, Veraero, VeraeroIII, Verfire, Verstone,
        Scatter, Impact, VerthunderII, VeraeroII, GrandImpact,
        Riposte, EnchantedRiposte, Zwerchhau, EnchantedZwerchhau, Redoublement, EnchantedRedoublement,
        RangedRiposte, RangedZwerchhau, RangedRedoublement,
        Moulinet, EnchantedMoulinet, EnchantedMoulinetDeux, EnchantedMoulinetTrois, Reprise, EnchantedReprise,
        Verflare, Verholy, Scorch, Resolution,
        Vercure, Verraise,
        CorpsACorps, Engagement, Displacement, Fleche, ContreSixte, Acceleration, Embolden, Manafication,
        MagickBarrier, ViceOfThorns, Prefulgence,
        Addle, Swiftcast, LucidDreaming, Surecast, Potion
    ]);

    private static ActionCatalogEntry Spell(string key, uint id, bool self = false, bool area = false, bool splash = false) =>
        new(new(key), ActionKind.Gcd, id, self ? ActionTargetCompatibility.Self : ActionTargetCompatibility.Hostile, false)
        { IsOffensiveAoe = area, DealsAreaDamage = splash };

    private static ActionCatalogEntry Ability(string key, uint id, bool self = false, bool area = false, bool splash = false) =>
        new(new(key), ActionKind.Ogcd, id, self ? ActionTargetCompatibility.Self : ActionTargetCompatibility.Hostile, false)
        { IsOffensiveAoe = area, DealsAreaDamage = splash };
}
