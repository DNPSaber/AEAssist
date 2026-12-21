using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.CombatRoutine.Contracts.ActionTargetCompatibility;

namespace AEAssist4.Jobs.Scholar;

/// <summary>学者动作目录及其稳定键。</summary>
public static class ScholarActions
{
    public static readonly ActionCatalogEntry Filler = Gcd("ruin", 17869, Hostile, replace: true);
    public static readonly ActionCatalogEntry Dot = Gcd("bio", 17864, Hostile, replace: true);
    public static readonly ActionCatalogEntry RuinII = Gcd("ruin-ii", 17870, Hostile);
    public static readonly ActionCatalogEntry ArtOfWar = Gcd("art-of-war", 16539, Self, replace: true) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry Physick = Gcd("physick", 190, Friendly);
    public static readonly ActionCatalogEntry Adloquium = Gcd("adloquium", 185, Friendly, replace: true);
    public static readonly ActionCatalogEntry Succor = Gcd("succor", 186, Self, replace: true);
    public static readonly ActionCatalogEntry SummonEos = Gcd("summon-eos", 17215, Self);
    public static readonly ActionCatalogEntry Esuna = Gcd("esuna", 7568, Friendly);

    public static readonly ActionCatalogEntry Aetherflow = Ogcd("aetherflow", 166, Self);
    public static readonly ActionCatalogEntry EnergyDrain = Ogcd("energy-drain", 167, Hostile);
    public static readonly ActionCatalogEntry Lustrate = Ogcd("lustrate", 189, Friendly);
    public static readonly ActionCatalogEntry SacredSoil = Ogcd("sacred-soil", 188, Ground);
    public static readonly ActionCatalogEntry Indomitability = Ogcd("indomitability", 3583, Self);
    public static readonly ActionCatalogEntry DeploymentTactics = Ogcd("deployment-tactics", 3585, Friendly);
    public static readonly ActionCatalogEntry EmergencyTactics = Ogcd("emergency-tactics", 3586, Self, replace: true);
    public static readonly ActionCatalogEntry Dissipation = Ogcd("dissipation", 3587, Self);
    public static readonly ActionCatalogEntry Excogitation = Ogcd("excogitation", 7434, Friendly);
    public static readonly ActionCatalogEntry ChainStratagem = Ogcd("chain-stratagem", 7436, Hostile) with { StartsBurst = true };
    public static readonly ActionCatalogEntry Aetherpact = Ogcd("aetherpact", 7437, Friendly);
    public static readonly ActionCatalogEntry DissolveUnion = Ogcd("dissolve-union", ScholarJobFacts.DissolveUnionId, Self);
    public static readonly ActionCatalogEntry WhisperingDawn = Ogcd("whispering-dawn", 16537, Self, replace: true);
    public static readonly ActionCatalogEntry FeyIllumination = Ogcd("fey-illumination", 16538, Self, replace: true);
    public static readonly ActionCatalogEntry Recitation = Ogcd("recitation", 16542, Self);
    public static readonly ActionCatalogEntry FeyBlessing = Ogcd("fey-blessing", 16543, Self);
    public static readonly ActionCatalogEntry SummonSeraph = Ogcd("summon-seraph", 16545, Self);
    public static readonly ActionCatalogEntry Consolation = Ogcd("consolation", 16546, Self);
    public static readonly ActionCatalogEntry Protraction = Ogcd("protraction", 25867, Friendly);
    public static readonly ActionCatalogEntry Expedient = Ogcd("expedient", 25868, Self);
    public static readonly ActionCatalogEntry BanefulImpaction = Ogcd("baneful-impaction", 37012, Hostile) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry Seraphism = Ogcd("seraphism", 37014, Self);
    public static readonly ActionCatalogEntry Surecast = Ogcd("surecast", 7559, Self);
    public static readonly ActionCatalogEntry Rescue = Ogcd("rescue", 7571, Friendly);
    public static readonly ActionCatalogEntry Potion = new(new("potion"), ActionKind.Potion, 0, Self, false);

    public static readonly ActionCatalog Catalog = new([
        Filler, Dot, RuinII, ArtOfWar, Physick, Adloquium, Succor, SummonEos, Esuna,
        Aetherflow, EnergyDrain, Lustrate, SacredSoil, Indomitability, DeploymentTactics, EmergencyTactics,
        Dissipation, Excogitation, ChainStratagem, Aetherpact, DissolveUnion, WhisperingDawn, FeyIllumination, Recitation,
        FeyBlessing, SummonSeraph, Consolation, Protraction, Expedient, BanefulImpaction, Seraphism,
        Surecast, Rescue, Potion
    ]);

    private static ActionCatalogEntry Gcd(string key, uint id, ActionTargetCompatibility target, bool replace = false) =>
        new(new(key), ActionKind.Gcd, id, target, replace);

    private static ActionCatalogEntry Ogcd(string key, uint id, ActionTargetCompatibility target, bool replace = false) =>
        new(new(key), ActionKind.Ogcd, id, target, replace);
}
