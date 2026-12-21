using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.CombatRoutine.Contracts.ActionTargetCompatibility;

namespace AEAssist4.Jobs.Sage;

/// <summary>贤者 PvE 动作目录及其稳定动作键。</summary>
public static class SageActions
{
    public static readonly ActionCatalogEntry Dosis = Gcd("dosis", 24283, Hostile, replace: true);
    public static readonly ActionCatalogEntry EukrasianDosis = Gcd("eukrasian-dosis", 24293, Hostile, replace: true);
    public static readonly ActionCatalogEntry Dyskrasia = Gcd("dyskrasia", 24297, Self, replace: true) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry EukrasianDyskrasia = Gcd("eukrasian-dyskrasia", 37032, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry Phlegma = Gcd("phlegma", 24289, Hostile, replace: true) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry Toxikon = Gcd("toxikon", 24304, Hostile, replace: true) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry Pneuma = Gcd("pneuma", 24318, Hostile) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry Psyche = Ogcd("psyche", 37033, Hostile) with { DealsAreaDamage = true };

    public static readonly ActionCatalogEntry Eukrasia = Gcd("eukrasia", 24290, Self);
    public static readonly ActionCatalogEntry Diagnosis = Gcd("diagnosis", 24284, Friendly, replace: true);
    public static readonly ActionCatalogEntry EukrasianDiagnosis = Gcd("eukrasian-diagnosis", 24291, Friendly);
    public static readonly ActionCatalogEntry Prognosis = Gcd("prognosis", 24286, Self, replace: true);
    public static readonly ActionCatalogEntry EukrasianPrognosis = Gcd("eukrasian-prognosis", 24292, Self, replace: true);
    public static readonly ActionCatalogEntry Egeiro = Gcd("egeiro", 24287, DeadPartyMember);
    public static readonly ActionCatalogEntry Esuna = Gcd("esuna", 7568, Friendly);

    public static readonly ActionCatalogEntry Kardia = Ogcd("kardia", 24285, Friendly);
    public static readonly ActionCatalogEntry Physis = Ogcd("physis", 24288, Self, replace: true);
    public static readonly ActionCatalogEntry Soteria = Ogcd("soteria", 24294, Self);
    public static readonly ActionCatalogEntry Druochole = Ogcd("druochole", 24296, Friendly);
    public static readonly ActionCatalogEntry Kerachole = Ogcd("kerachole", 24298, Self);
    public static readonly ActionCatalogEntry Ixochole = Ogcd("ixochole", 24299, Self);
    public static readonly ActionCatalogEntry Zoe = Ogcd("zoe", 24300, Self);
    public static readonly ActionCatalogEntry Pepsis = Ogcd("pepsis", 24301, Self);
    public static readonly ActionCatalogEntry Taurochole = Ogcd("taurochole", 24303, Friendly);
    public static readonly ActionCatalogEntry Haima = Ogcd("haima", 24305, Friendly);
    public static readonly ActionCatalogEntry Rhizomata = Ogcd("rhizomata", 24309, Self);
    public static readonly ActionCatalogEntry Holos = Ogcd("holos", 24310, Self);
    public static readonly ActionCatalogEntry Panhaima = Ogcd("panhaima", 24311, Self);
    public static readonly ActionCatalogEntry Krasis = Ogcd("krasis", 24317, Friendly);
    public static readonly ActionCatalogEntry Philosophia = Ogcd("philosophia", 37035, Self);
    public static readonly ActionCatalogEntry Icarus = Ogcd("icarus", 24295, Any);

    public static readonly ActionCatalogEntry Surecast = Ogcd("surecast", 7559, Self);
    public static readonly ActionCatalogEntry Swiftcast = Ogcd("swiftcast", 7561, Self);
    public static readonly ActionCatalogEntry LucidDreaming = Ogcd("lucid-dreaming", 7562, Self);
    public static readonly ActionCatalogEntry Potion = new(new("potion"), ActionKind.Potion, 0, Self, false);

    public static readonly ActionCatalog Catalog = new([
        Dosis, EukrasianDosis, Dyskrasia, EukrasianDyskrasia, Phlegma, Toxikon, Pneuma, Psyche,
        Eukrasia, Diagnosis, EukrasianDiagnosis, Prognosis, EukrasianPrognosis, Egeiro, Esuna,
        Kardia, Physis, Soteria, Druochole, Kerachole, Ixochole, Zoe, Pepsis, Taurochole,
        Haima, Rhizomata, Holos, Panhaima, Krasis, Philosophia, Icarus,
        Surecast, Swiftcast, LucidDreaming, Potion
    ]);

    private static ActionCatalogEntry Gcd(string key, uint id, ActionTargetCompatibility target, bool replace = false) =>
        new(new(key), ActionKind.Gcd, id, target, replace);

    private static ActionCatalogEntry Ogcd(string key, uint id, ActionTargetCompatibility target, bool replace = false) =>
        new(new(key), ActionKind.Ogcd, id, target, replace);
}
