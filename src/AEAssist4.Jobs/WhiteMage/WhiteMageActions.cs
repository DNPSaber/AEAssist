using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.CombatRoutine.Contracts.ActionTargetCompatibility;

namespace AEAssist4.Jobs.WhiteMage;

/// <summary>白魔法师动作目录及其稳定键。</summary>
public static class WhiteMageActions
{
    public static readonly ActionCatalogEntry Filler = Gcd("stone", 119, Hostile, replace: true);
    public static readonly ActionCatalogEntry Dot = Gcd("aero", 121, Hostile, replace: true);
    public static readonly ActionCatalogEntry Holy = Gcd("holy", 139, Self, replace: true) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry GlareIV = Gcd("glare-iv", 37009, Hostile) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry Misery = Gcd("afflatus-misery", 16535, Hostile) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry Cure = Gcd("cure", 120, Friendly);
    public static readonly ActionCatalogEntry CureII = Gcd("cure-ii", 135, Friendly);
    public static readonly ActionCatalogEntry CureIII = Gcd("cure-iii", 131, Friendly);
    public static readonly ActionCatalogEntry Regen = Gcd("regen", 137, Friendly);
    public static readonly ActionCatalogEntry Medica = Gcd("medica", 124, Self);
    public static readonly ActionCatalogEntry MedicaII = Gcd("medica-ii", 133, Self, replace: true);
    public static readonly ActionCatalogEntry Solace = Gcd("afflatus-solace", 16531, Friendly);
    public static readonly ActionCatalogEntry Rapture = Gcd("afflatus-rapture", 16534, Self);
    public static readonly ActionCatalogEntry Esuna = Gcd("esuna", 7568, Friendly);
    public static readonly ActionCatalogEntry Presence = Ogcd("presence-of-mind", 136, Self) with { StartsBurst = true };
    public static readonly ActionCatalogEntry Assize = Ogcd("assize", 3571, Self) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry Benediction = Ogcd("benediction", 140, Friendly);
    public static readonly ActionCatalogEntry Tetra = Ogcd("tetragrammaton", 3570, Friendly);
    public static readonly ActionCatalogEntry Benison = Ogcd("divine-benison", 7432, Friendly);
    public static readonly ActionCatalogEntry Aquaveil = Ogcd("aquaveil", 25861, Friendly);
    public static readonly ActionCatalogEntry Asylum = Ogcd("asylum", 3569, Ground);
    public static readonly ActionCatalogEntry Bell = Ogcd("liturgy-of-the-bell", 25862, Ground, replace: true);
    public static readonly ActionCatalogEntry Plenary = Ogcd("plenary-indulgence", 7433, Self);
    public static readonly ActionCatalogEntry Temperance = Ogcd("temperance", 16536, Self);
    public static readonly ActionCatalogEntry Caress = Ogcd("divine-caress", 37011, Self);
    public static readonly ActionCatalogEntry AetherialShift = Ogcd("aetherial-shift", 37008, Self);
    public static readonly ActionCatalogEntry Surecast = Ogcd("surecast", 7559, Self);
    public static readonly ActionCatalogEntry Potion = new(new("potion"), ActionKind.Potion, 0, Self, false);

    public static readonly ActionCatalog Catalog = new([
        Filler, Dot, Holy, GlareIV, Misery, Cure, CureII, CureIII, Regen, Medica, MedicaII, Solace, Rapture,
        Esuna, Presence, Assize, Benediction, Tetra, Benison, Aquaveil, Asylum, Bell, Plenary, Temperance, Caress,
        AetherialShift, Surecast, Potion
    ]);

    private static ActionCatalogEntry Gcd(string key, uint id, ActionTargetCompatibility target, bool replace = false) =>
        new(new(key), ActionKind.Gcd, id, target, replace);

    private static ActionCatalogEntry Ogcd(string key, uint id, ActionTargetCompatibility target, bool replace = false) =>
        new(new(key), ActionKind.Ogcd, id, target, replace);
}
