using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.CombatRoutine.Contracts.ActionTargetCompatibility;
using static AEAssist4.Jobs.Reaper.ReaperJobFacts;

namespace AEAssist4.Jobs.Reaper;

/// <summary>国服 7.58 钐镰客 PvE 动作目录及稳定键映射。</summary>
public static class ReaperActions
{
    public static readonly ActionCatalogEntry Slice = Gcd("slice", SliceId, Hostile);
    public static readonly ActionCatalogEntry WaxingSlice = Gcd("waxing-slice", WaxingSliceId, Hostile);
    public static readonly ActionCatalogEntry InfernalSlice = Gcd("infernal-slice", InfernalSliceId, Hostile);

    public static readonly ActionCatalogEntry SpinningScythe = Gcd("spinning-scythe", SpinningScytheId, Self, area: true);
    public static readonly ActionCatalogEntry NightmareScythe = Gcd("nightmare-scythe", NightmareScytheId, Self, area: true);

    public static readonly ActionCatalogEntry ShadowOfDeath = Gcd("shadow-of-death", ShadowOfDeathId, Hostile);
    public static readonly ActionCatalogEntry WhorlOfDeath = Gcd("whorl-of-death", WhorlOfDeathId, Self, area: true);

    public static readonly ActionCatalogEntry SoulSlice = Gcd("soul-slice", SoulSliceId, Hostile);
    public static readonly ActionCatalogEntry SoulScythe = Gcd("soul-scythe", SoulScytheId, Self, area: true);

    public static readonly ActionCatalogEntry Gibbet = Gcd("gibbet", GibbetId, Hostile, replace: true);
    public static readonly ActionCatalogEntry Gallows = Gcd("gallows", GallowsId, Hostile, replace: true);
    public static readonly ActionCatalogEntry Guillotine = Gcd("guillotine", GuillotineId, Hostile, replace: true, area: true);

    public static readonly ActionCatalogEntry ExecutionersGibbet = Gcd("executioners-gibbet", ExecutionersGibbetId, Hostile);
    public static readonly ActionCatalogEntry ExecutionersGallows = Gcd("executioners-gallows", ExecutionersGallowsId, Hostile);
    public static readonly ActionCatalogEntry ExecutionersGuillotine = Gcd("executioners-guillotine", ExecutionersGuillotineId, Hostile, area: true);

    public static readonly ActionCatalogEntry VoidReaping = Gcd("void-reaping", VoidReapingId, Hostile);
    public static readonly ActionCatalogEntry CrossReaping = Gcd("cross-reaping", CrossReapingId, Hostile);
    public static readonly ActionCatalogEntry GrimReaping = Gcd("grim-reaping", GrimReapingId, Hostile, area: true);
    public static readonly ActionCatalogEntry Communio = Gcd("communio", CommunioId, Hostile, replace: true, splash: true);
    public static readonly ActionCatalogEntry Perfectio = Gcd("perfectio", PerfectioId, Hostile, splash: true);

    public static readonly ActionCatalogEntry PlentifulHarvest = Gcd("plentiful-harvest", PlentifulHarvestId, Hostile, splash: true);
    public static readonly ActionCatalogEntry Harpe = Gcd("harpe", HarpeId, Hostile);
    public static readonly ActionCatalogEntry Soulsow = Gcd("soulsow", SoulsowId, Self, replace: true)
        with { AreaDamageReplacementId = HarvestMoonId };
    public static readonly ActionCatalogEntry HarvestMoon = Gcd("harvest-moon", HarvestMoonId, Hostile, splash: true);

    public static readonly ActionCatalogEntry BloodStalk = Ogcd("blood-stalk", BloodStalkId, Hostile, replace: true);
    public static readonly ActionCatalogEntry UnveiledGibbet = Ogcd("unveiled-gibbet", UnveiledGibbetId, Hostile);
    public static readonly ActionCatalogEntry UnveiledGallows = Ogcd("unveiled-gallows", UnveiledGallowsId, Hostile);
    public static readonly ActionCatalogEntry GrimSwathe = Ogcd("grim-swathe", GrimSwatheId, Hostile, replace: true, area: true);
    public static readonly ActionCatalogEntry Gluttony = Ogcd("gluttony", GluttonyId, Hostile, replace: true, splash: true);

    public static readonly ActionCatalogEntry Enshroud = Ogcd("enshroud", EnshroudId, Self);
    public static readonly ActionCatalogEntry LemuresSlice = Ogcd("lemures-slice", LemuresSliceId, Hostile);
    public static readonly ActionCatalogEntry LemuresScythe = Ogcd("lemures-scythe", LemuresScytheId, Hostile, area: true);
    public static readonly ActionCatalogEntry Sacrificium = Ogcd("sacrificium", SacrificiumId, Hostile, splash: true);

    public static readonly ActionCatalogEntry ArcaneCircle = Ogcd("arcane-circle", ArcaneCircleId, Self)
        with { StartsBurst = true };
    public static readonly ActionCatalogEntry ArcaneCrest = Ogcd("arcane-crest", ArcaneCrestId, Self);
    public static readonly ActionCatalogEntry HellsIngress = Ogcd("hells-ingress", HellsIngressId, Self, replace: true);
    public static readonly ActionCatalogEntry HellsEgress = Ogcd("hells-egress", HellsEgressId, Self, replace: true);
    public static readonly ActionCatalogEntry Regress = Ogcd("regress", RegressId, Self);

    public static readonly ActionCatalogEntry SecondWind = Ogcd("second-wind", SecondWindId, Self);
    public static readonly ActionCatalogEntry Bloodbath = Ogcd("bloodbath", BloodbathId, Self);
    public static readonly ActionCatalogEntry TrueNorth = Ogcd("true-north", TrueNorthId, Self);
    public static readonly ActionCatalogEntry ArmsLength = Ogcd("arms-length", ArmsLengthId, Self);
    public static readonly ActionCatalogEntry Feint = Ogcd("feint", FeintId, Hostile);
    public static readonly ActionCatalogEntry LegSweep = Ogcd("leg-sweep", LegSweepId, Hostile);
    public static readonly ActionCatalogEntry Potion = new(new("potion"), ActionKind.Potion, 0, Self, false);

    public static readonly ActionCatalog Catalog = new([
        Slice, WaxingSlice, InfernalSlice,
        SpinningScythe, NightmareScythe,
        ShadowOfDeath, WhorlOfDeath,
        SoulSlice, SoulScythe,
        Gibbet, Gallows, Guillotine,
        ExecutionersGibbet, ExecutionersGallows, ExecutionersGuillotine,
        VoidReaping, CrossReaping, GrimReaping, Communio, Perfectio,
        PlentifulHarvest, Harpe, Soulsow, HarvestMoon,
        BloodStalk, UnveiledGibbet, UnveiledGallows, GrimSwathe, Gluttony,
        Enshroud, LemuresSlice, LemuresScythe, Sacrificium,
        ArcaneCircle, ArcaneCrest, HellsIngress, HellsEgress, Regress,
        SecondWind, Bloodbath, TrueNorth, ArmsLength, Feint, LegSweep, Potion
    ]);

    private static ActionCatalogEntry Gcd(string key, uint id, ActionTargetCompatibility target,
        bool replace = false, bool area = false, bool splash = false) =>
        new(new(key), ActionKind.Gcd, id, target, replace) { IsOffensiveAoe = area, DealsAreaDamage = splash };

    private static ActionCatalogEntry Ogcd(string key, uint id, ActionTargetCompatibility target,
        bool replace = false, bool area = false, bool splash = false) =>
        new(new(key), ActionKind.Ogcd, id, target, replace) { IsOffensiveAoe = area, DealsAreaDamage = splash };
}
