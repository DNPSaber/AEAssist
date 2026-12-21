using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.CombatRoutine.Contracts.ActionTargetCompatibility;
using static AEAssist4.Jobs.Dragoon.DragoonJobFacts;

namespace AEAssist4.Jobs.Dragoon;

/// <summary>国服 7.58 龙骑士 PvE 动作目录与稳定键映射。</summary>
public static class DragoonActions
{
    public static readonly ActionCatalogEntry TrueThrust = Gcd("true-thrust", TrueThrustId);
    public static readonly ActionCatalogEntry RaidenThrust = Gcd("raiden-thrust", RaidenThrustId);
    public static readonly ActionCatalogEntry VorpalThrust = Gcd("vorpal-thrust", VorpalThrustId, replace: true);
    public static readonly ActionCatalogEntry Disembowel = Gcd("disembowel", DisembowelId, replace: true);
    public static readonly ActionCatalogEntry FullThrust = Gcd("full-thrust", FullThrustId, replace: true);
    public static readonly ActionCatalogEntry ChaosThrust = Gcd("chaos-thrust", ChaosThrustId, replace: true);
    public static readonly ActionCatalogEntry FangAndClaw = Gcd("fang-and-claw", FangAndClawId);
    public static readonly ActionCatalogEntry WheelingThrust = Gcd("wheeling-thrust", WheelingThrustId);
    public static readonly ActionCatalogEntry Drakesbane = Gcd("drakesbane", DrakesbaneId);
    public static readonly ActionCatalogEntry PiercingTalon = Gcd("piercing-talon", PiercingTalonId);

    public static readonly ActionCatalogEntry DoomSpike = Gcd("doom-spike", DoomSpikeId, area: true);
    public static readonly ActionCatalogEntry DraconianFury = Gcd("draconian-fury", DraconianFuryId, area: true);
    public static readonly ActionCatalogEntry SonicThrust = Gcd("sonic-thrust", SonicThrustId, area: true);
    public static readonly ActionCatalogEntry CoerthanTorment = Gcd("coerthan-torment", CoerthanTormentId, area: true);

    public static readonly ActionCatalogEntry LifeSurge = Ogcd("life-surge", LifeSurgeId, Self);
    public static readonly ActionCatalogEntry LanceCharge = Ogcd("lance-charge", LanceChargeId, Self)
        with { StartsBurst = true };
    public static readonly ActionCatalogEntry BattleLitany = Ogcd("battle-litany", BattleLitanyId, Self)
        with { StartsBurst = true };
    public static readonly ActionCatalogEntry Jump = Ogcd("jump", JumpId, Hostile, replace: true);
    public static readonly ActionCatalogEntry MirageDive = Ogcd("mirage-dive", MirageDiveId, Hostile);
    public static readonly ActionCatalogEntry ElusiveJump = Ogcd("elusive-jump", ElusiveJumpId, Self);
    public static readonly ActionCatalogEntry WingedGlide = Ogcd("winged-glide", WingedGlideId, Hostile);
    public static readonly ActionCatalogEntry DragonfireDive = Ogcd("dragonfire-dive", DragonfireDiveId, Hostile, splash: true);
    public static readonly ActionCatalogEntry RiseOfTheDragon = Ogcd("rise-of-the-dragon", RiseOfTheDragonId, Hostile, splash: true);
    public static readonly ActionCatalogEntry Geirskogul = Ogcd("geirskogul", GeirskogulId, Hostile, splash: true)
        with { StartsBurst = true };
    public static readonly ActionCatalogEntry Nastrond = Ogcd("nastrond", NastrondId, Hostile, splash: true);
    public static readonly ActionCatalogEntry Stardiver = Ogcd("stardiver", StardiverId, Hostile, splash: true);
    public static readonly ActionCatalogEntry Starcross = Ogcd("starcross", StarcrossId, Hostile, splash: true);
    public static readonly ActionCatalogEntry WyrmwindThrust = Ogcd("wyrmwind-thrust", WyrmwindThrustId, Hostile, splash: true);

    public static readonly ActionCatalogEntry SecondWind = Ogcd("second-wind", SecondWindId, Self);
    public static readonly ActionCatalogEntry Bloodbath = Ogcd("bloodbath", BloodbathId, Self);
    public static readonly ActionCatalogEntry TrueNorth = Ogcd("true-north", TrueNorthId, Self);
    public static readonly ActionCatalogEntry ArmsLength = Ogcd("arms-length", ArmsLengthId, Self);
    public static readonly ActionCatalogEntry Feint = Ogcd("feint", FeintId, Hostile);
    public static readonly ActionCatalogEntry LegSweep = Ogcd("leg-sweep", LegSweepId, Hostile);
    public static readonly ActionCatalogEntry Potion = new(new("potion"), ActionKind.Potion, 0, Self, false);

    public static readonly ActionCatalog Catalog = new([
        TrueThrust, RaidenThrust, VorpalThrust, Disembowel, FullThrust, ChaosThrust,
        FangAndClaw, WheelingThrust, Drakesbane, PiercingTalon,
        DoomSpike, DraconianFury, SonicThrust, CoerthanTorment,
        LifeSurge, LanceCharge, BattleLitany, Jump, MirageDive, ElusiveJump, WingedGlide,
        DragonfireDive, RiseOfTheDragon, Geirskogul, Nastrond, Stardiver, Starcross, WyrmwindThrust,
        SecondWind, Bloodbath, TrueNorth, ArmsLength, Feint, LegSweep, Potion
    ]);

    /// <summary>无条件等级升级允许替换；条件替换各自保有独立动作键。</summary>
    public static bool Accepts(in ActionCatalogEntry entry, uint id) =>
        id == entry.CanonicalId
        || (entry.CanonicalId, id) is (VorpalThrustId, LanceBarrageId)
            or (DisembowelId, SpiralBlowId)
            or (FullThrustId, HeavensThrustId)
            or (ChaosThrustId, ChaoticSpringId)
            or (JumpId, HighJumpId);

    private static ActionCatalogEntry Gcd(string key, uint id, bool replace = false, bool area = false, bool splash = false) =>
        new(new(key), ActionKind.Gcd, id, Hostile, replace) { IsOffensiveAoe = area, DealsAreaDamage = splash };

    private static ActionCatalogEntry Ogcd(string key, uint id, ActionTargetCompatibility target,
        bool replace = false, bool area = false, bool splash = false) =>
        new(new(key), ActionKind.Ogcd, id, target, replace) { IsOffensiveAoe = area, DealsAreaDamage = splash };
}
