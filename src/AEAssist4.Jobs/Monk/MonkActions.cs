using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.CombatRoutine.Contracts.ActionTargetCompatibility;
using static AEAssist4.Jobs.Monk.MonkJobFacts;

namespace AEAssist4.Jobs.Monk;

/// <summary>国服 7.58 武僧 PvE 动作目录及稳定键映射。</summary>
public static class MonkActions
{
    public static readonly ActionCatalogEntry Bootshine = Gcd("bootshine", BootshineId, Hostile, replace: true);
    public static readonly ActionCatalogEntry TrueStrike = Gcd("true-strike", TrueStrikeId, Hostile, replace: true);
    public static readonly ActionCatalogEntry SnapPunch = Gcd("snap-punch", SnapPunchId, Hostile, replace: true);
    public static readonly ActionCatalogEntry DragonKick = Gcd("dragon-kick", DragonKickId, Hostile);
    public static readonly ActionCatalogEntry TwinSnakes = Gcd("twin-snakes", TwinSnakesId, Hostile);
    public static readonly ActionCatalogEntry Demolish = Gcd("demolish", DemolishId, Hostile);
    public static readonly ActionCatalogEntry SixSidedStar = Gcd("six-sided-star", SixSidedStarId, Hostile);

    public static readonly ActionCatalogEntry ArmOfTheDestroyer = Gcd("arm-of-the-destroyer", ArmOfTheDestroyerId, Self, replace: true, area: true);
    public static readonly ActionCatalogEntry FourPointFury = Gcd("four-point-fury", FourPointFuryId, Self, area: true);
    public static readonly ActionCatalogEntry Rockbreaker = Gcd("rockbreaker", RockbreakerId, Self, area: true);

    public static readonly ActionCatalogEntry FormShift = Gcd("form-shift", FormShiftId, Self);
    public static readonly ActionCatalogEntry SteeledMeditation = Gcd("steeled-meditation", SteeledMeditationId, Self, replace: true);
    public static readonly ActionCatalogEntry InspiritedMeditation = Gcd("inspirited-meditation", InspiritedMeditationId, Self, replace: true);
    public static readonly ActionCatalogEntry MasterfulBlitz = Gcd("masterful-blitz", MasterfulBlitzId, Any, replace: true, splash: true);
    public static readonly ActionCatalogEntry ElixirField = Gcd("elixir-field", ElixirFieldId, Self, splash: true);
    public static readonly ActionCatalogEntry ElixirBurst = Gcd("elixir-burst", ElixirBurstId, Self, splash: true);
    public static readonly ActionCatalogEntry FlintStrike = Gcd("flint-strike", FlintStrikeId, Self, splash: true);
    public static readonly ActionCatalogEntry RisingPhoenix = Gcd("rising-phoenix", RisingPhoenixId, Self, splash: true);
    public static readonly ActionCatalogEntry CelestialRevolution = Gcd("celestial-revolution", CelestialRevolutionId, Hostile);
    public static readonly ActionCatalogEntry TornadoKick = Gcd("tornado-kick", TornadoKickId, Hostile, splash: true);
    public static readonly ActionCatalogEntry PhantomRush = Gcd("phantom-rush", PhantomRushId, Hostile, splash: true);
    public static readonly ActionCatalogEntry WindsReply = Gcd("winds-reply", WindsReplyId, Hostile, splash: true);
    public static readonly ActionCatalogEntry FiresReply = Gcd("fires-reply", FiresReplyId, Hostile, splash: true);

    public static readonly ActionCatalogEntry SteelPeak = Ogcd("steel-peak", SteelPeakId, Hostile, replace: true);
    public static readonly ActionCatalogEntry HowlingFist = Ogcd("howling-fist", HowlingFistId, Hostile, replace: true, area: true);
    public static readonly ActionCatalogEntry PerfectBalance = Ogcd("perfect-balance", PerfectBalanceId, Self);
    public static readonly ActionCatalogEntry RiddleOfFire = Ogcd("riddle-of-fire", RiddleOfFireId, Self)
        with { StartsBurst = true };
    public static readonly ActionCatalogEntry Brotherhood = Ogcd("brotherhood", BrotherhoodId, Self)
        with { StartsBurst = true };
    public static readonly ActionCatalogEntry RiddleOfWind = Ogcd("riddle-of-wind", RiddleOfWindId, Self);
    public static readonly ActionCatalogEntry Thunderclap = Ogcd("thunderclap", ThunderclapId, Hostile);
    public static readonly ActionCatalogEntry RiddleOfEarth = Ogcd("riddle-of-earth", RiddleOfEarthId, Self);
    public static readonly ActionCatalogEntry EarthsReply = Ogcd("earths-reply", EarthsReplyId, Self);
    public static readonly ActionCatalogEntry Mantra = Ogcd("mantra", MantraId, Self);

    public static readonly ActionCatalogEntry SecondWind = Ogcd("second-wind", SecondWindId, Self);
    public static readonly ActionCatalogEntry Bloodbath = Ogcd("bloodbath", BloodbathId, Self);
    public static readonly ActionCatalogEntry TrueNorth = Ogcd("true-north", TrueNorthId, Self);
    public static readonly ActionCatalogEntry ArmsLength = Ogcd("arms-length", ArmsLengthId, Self);
    public static readonly ActionCatalogEntry Feint = Ogcd("feint", FeintId, Hostile);
    public static readonly ActionCatalogEntry LegSweep = Ogcd("leg-sweep", LegSweepId, Hostile);
    public static readonly ActionCatalogEntry Potion = new(new("potion"), ActionKind.Potion, 0, Self, false);

    public static readonly ActionCatalog Catalog = new([
        Bootshine, TrueStrike, SnapPunch, DragonKick, TwinSnakes, Demolish, SixSidedStar,
        ArmOfTheDestroyer, FourPointFury, Rockbreaker,
        FormShift, SteeledMeditation, InspiritedMeditation, MasterfulBlitz,
        ElixirField, ElixirBurst, FlintStrike, RisingPhoenix, CelestialRevolution, TornadoKick, PhantomRush,
        WindsReply, FiresReply,
        SteelPeak, HowlingFist, PerfectBalance, RiddleOfFire, Brotherhood, RiddleOfWind,
        Thunderclap, RiddleOfEarth, EarthsReply, Mantra,
        SecondWind, Bloodbath, TrueNorth, ArmsLength, Feint, LegSweep, Potion
    ]);

    /// <summary>校验解析后的技能 ID 是否属于指定目录条目的合法等级或状态替换目标。</summary>
    public static bool Accepts(in ActionCatalogEntry entry, uint id) =>
        id == entry.CanonicalId
        || (entry.CanonicalId, id) switch
        {
            (BootshineId, LeapingOpoId) => true,
            (TrueStrikeId, RisingRaptorId) => true,
            (SnapPunchId, PouncingCoeurlId) => true,
            (ArmOfTheDestroyerId, ShadowOfTheDestroyerId) => true,
            (SteelPeakId, ForbiddenChakraId) => true,
            (HowlingFistId, EnlightenmentId) => true,
            (SteeledMeditationId, ForbiddenMeditationId) => true,
            (InspiritedMeditationId, EnlightenedMeditationId) => true,
            (MasterfulBlitzId, ElixirFieldId or ElixirBurstId or FlintStrikeId or RisingPhoenixId
                or CelestialRevolutionId or TornadoKickId or PhantomRushId) => true,
            _ => false
        };

    private static ActionCatalogEntry Gcd(string key, uint id, ActionTargetCompatibility target,
        bool replace = false, bool area = false, bool splash = false) =>
        new(new(key), ActionKind.Gcd, id, target, replace) { IsOffensiveAoe = area, DealsAreaDamage = splash };

    private static ActionCatalogEntry Ogcd(string key, uint id, ActionTargetCompatibility target,
        bool replace = false, bool area = false, bool splash = false) =>
        new(new(key), ActionKind.Ogcd, id, target, replace) { IsOffensiveAoe = area, DealsAreaDamage = splash };
}
