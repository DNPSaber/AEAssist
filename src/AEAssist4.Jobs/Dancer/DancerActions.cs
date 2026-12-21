using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.CombatRoutine.Contracts.ActionTargetCompatibility;
using static AEAssist4.Jobs.Dancer.DancerJobFacts;

namespace AEAssist4.Jobs.Dancer;

/// <summary>国服 7.58 舞者 PvE 动作目录及稳定键映射。</summary>
public static class DancerActions
{
    public static readonly ActionCatalogEntry Cascade = Gcd("cascade", CascadeId, Hostile);
    public static readonly ActionCatalogEntry Fountain = Gcd("fountain", FountainId, Hostile);
    public static readonly ActionCatalogEntry ReverseCascade = Gcd("reverse-cascade", ReverseCascadeId, Hostile);
    public static readonly ActionCatalogEntry Fountainfall = Gcd("fountainfall", FountainfallId, Hostile);

    public static readonly ActionCatalogEntry Windmill = Gcd("windmill", WindmillId, Self, area: true);
    public static readonly ActionCatalogEntry Bladeshower = Gcd("bladeshower", BladeshowerId, Self, area: true);
    public static readonly ActionCatalogEntry RisingWindmill = Gcd("rising-windmill", RisingWindmillId, Self, area: true);
    public static readonly ActionCatalogEntry Bloodshower = Gcd("bloodshower", BloodshowerId, Self, area: true);

    public static readonly ActionCatalogEntry StandardStep = Gcd("standard-step", StandardStepId, Self, replace: true);
    public static readonly ActionCatalogEntry TechnicalStep = Gcd("technical-step", TechnicalStepId, Self, replace: true)
        with { StartsBurst = true };

    public static readonly ActionCatalogEntry Emboite = Gcd("emboite", EmboiteId, Self);
    public static readonly ActionCatalogEntry Entrechat = Gcd("entrechat", EntrechatId, Self);
    public static readonly ActionCatalogEntry Jete = Gcd("jete", JeteId, Self);
    public static readonly ActionCatalogEntry Pirouette = Gcd("pirouette", PirouetteId, Self);

    public static readonly ActionCatalogEntry StandardFinish = Gcd("standard-finish", StandardFinishId, Self, splash: true);
    public static readonly ActionCatalogEntry SingleStandardFinish = Gcd("single-standard-finish", SingleStandardFinishId, Self, splash: true);
    public static readonly ActionCatalogEntry DoubleStandardFinish = Gcd("double-standard-finish", DoubleStandardFinishId, Self, splash: true);

    public static readonly ActionCatalogEntry TechnicalFinish = Gcd("technical-finish", TechnicalFinishId, Self, splash: true)
        with { StartsBurst = true };
    public static readonly ActionCatalogEntry SingleTechnicalFinish = Gcd("single-technical-finish", SingleTechnicalFinishId, Self, splash: true)
        with { StartsBurst = true };
    public static readonly ActionCatalogEntry DoubleTechnicalFinish = Gcd("double-technical-finish", DoubleTechnicalFinishId, Self, splash: true)
        with { StartsBurst = true };
    public static readonly ActionCatalogEntry TripleTechnicalFinish = Gcd("triple-technical-finish", TripleTechnicalFinishId, Self, splash: true)
        with { StartsBurst = true };
    public static readonly ActionCatalogEntry QuadrupleTechnicalFinish = Gcd("quadruple-technical-finish", QuadrupleTechnicalFinishId, Self, splash: true)
        with { StartsBurst = true };

    public static readonly ActionCatalogEntry Tillana = Gcd("tillana", TillanaId, Self, splash: true);
    public static readonly ActionCatalogEntry FinishingMove = Gcd("finishing-move", FinishingMoveId, Self, splash: true);
    public static readonly ActionCatalogEntry SaberDance = Gcd("saber-dance", SaberDanceId, Hostile, replace: true, splash: true);
    public static readonly ActionCatalogEntry DanceOfTheDawn = Gcd("dance-of-the-dawn", DanceOfTheDawnId, Hostile, splash: true);
    public static readonly ActionCatalogEntry StarfallDance = Gcd("starfall-dance", StarfallDanceId, Hostile, splash: true);
    public static readonly ActionCatalogEntry LastDance = Gcd("last-dance", LastDanceId, Hostile, splash: true);

    public static readonly ActionCatalogEntry ClosedPosition = Ogcd("closed-position", ClosedPositionId, Friendly);
    public static readonly ActionCatalogEntry FanDance = Ogcd("fan-dance", FanDanceId, Hostile);
    public static readonly ActionCatalogEntry FanDanceII = Ogcd("fan-dance-ii", FanDanceIIId, Self, area: true);
    public static readonly ActionCatalogEntry FanDanceIII = Ogcd("fan-dance-iii", FanDanceIIIId, Hostile, splash: true);
    public static readonly ActionCatalogEntry FanDanceIV = Ogcd("fan-dance-iv", FanDanceIVId, Hostile, splash: true);
    public static readonly ActionCatalogEntry EnAvant = Ogcd("en-avant", EnAvantId, Self);
    public static readonly ActionCatalogEntry Devilment = Ogcd("devilment", DevilmentId, Self)
        with { StartsBurst = true };
    public static readonly ActionCatalogEntry ShieldSamba = Ogcd("shield-samba", ShieldSambaId, Self);
    public static readonly ActionCatalogEntry Flourish = Ogcd("flourish", FlourishId, Self)
        with { StartsBurst = true };
    public static readonly ActionCatalogEntry Improvisation = Ogcd("improvisation", ImprovisationId, Self, replace: true);
    public static readonly ActionCatalogEntry ImprovisedFinish = Ogcd("improvised-finish", ImprovisedFinishId, Self);
    public static readonly ActionCatalogEntry CuringWaltz = Ogcd("curing-waltz", CuringWaltzId, Self);

    public static readonly ActionCatalogEntry SecondWind = Ogcd("second-wind", SecondWindId, Self);
    public static readonly ActionCatalogEntry ArmsLength = Ogcd("arms-length", ArmsLengthId, Self);
    public static readonly ActionCatalogEntry HeadGraze = Ogcd("head-graze", HeadGrazeId, Hostile);
    public static readonly ActionCatalogEntry FootGraze = Ogcd("foot-graze", FootGrazeId, Hostile);
    public static readonly ActionCatalogEntry LegGraze = Ogcd("leg-graze", LegGrazeId, Hostile);
    public static readonly ActionCatalogEntry Peloton = Ogcd("peloton", PelotonId, Self);
    public static readonly ActionCatalogEntry Potion = new(new("potion"), ActionKind.Potion, 0, Self, false);

    public static readonly ActionCatalog Catalog = new([
        Cascade, Fountain, ReverseCascade, Fountainfall,
        Windmill, Bladeshower, RisingWindmill, Bloodshower,
        StandardStep, TechnicalStep,
        Emboite, Entrechat, Jete, Pirouette,
        StandardFinish, SingleStandardFinish, DoubleStandardFinish,
        TechnicalFinish, SingleTechnicalFinish, DoubleTechnicalFinish, TripleTechnicalFinish, QuadrupleTechnicalFinish,
        Tillana, FinishingMove, SaberDance, DanceOfTheDawn, StarfallDance, LastDance,
        ClosedPosition, FanDance, FanDanceII, FanDanceIII, FanDanceIV, EnAvant, Devilment,
        ShieldSamba, Flourish, Improvisation, ImprovisedFinish, CuringWaltz,
        SecondWind, ArmsLength, HeadGraze, FootGraze, LegGraze, Peloton, Potion
    ]);

    private static ActionCatalogEntry Gcd(string key, uint id, ActionTargetCompatibility target,
        bool replace = false, bool area = false, bool splash = false) =>
        new(new(key), ActionKind.Gcd, id, target, replace) { IsOffensiveAoe = area, DealsAreaDamage = splash };

    private static ActionCatalogEntry Ogcd(string key, uint id, ActionTargetCompatibility target,
        bool replace = false, bool area = false, bool splash = false) =>
        new(new(key), ActionKind.Ogcd, id, target, replace) { IsOffensiveAoe = area, DealsAreaDamage = splash };
}
