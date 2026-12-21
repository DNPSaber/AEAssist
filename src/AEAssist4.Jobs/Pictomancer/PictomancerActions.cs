using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Jobs.Pictomancer;

/// <summary>国服 PvE 动作目录。条件替换由画布、量谱和状态决定，目录保留每个实际动作。</summary>
public static class PictomancerActions
{
    public static readonly ActionCatalogEntry Red = Spell("fire-in-red", 34650);
    public static readonly ActionCatalogEntry Green = Spell("aero-in-green", 34651);
    public static readonly ActionCatalogEntry Blue = Spell("water-in-blue", 34652);
    public static readonly ActionCatalogEntry Cyan = Spell("blizzard-in-cyan", 34653);
    public static readonly ActionCatalogEntry Yellow = Spell("stone-in-yellow", 34654);
    public static readonly ActionCatalogEntry Magenta = Spell("thunder-in-magenta", 34655);
    public static readonly ActionCatalogEntry AreaRed = Spell("fire-ii-in-red", 34656, area: true);
    public static readonly ActionCatalogEntry AreaGreen = Spell("aero-ii-in-green", 34657, area: true);
    public static readonly ActionCatalogEntry AreaBlue = Spell("water-ii-in-blue", 34658, area: true);
    public static readonly ActionCatalogEntry AreaCyan = Spell("blizzard-ii-in-cyan", 34659, area: true);
    public static readonly ActionCatalogEntry AreaYellow = Spell("stone-ii-in-yellow", 34660, area: true);
    public static readonly ActionCatalogEntry AreaMagenta = Spell("thunder-ii-in-magenta", 34661, area: true);
    public static readonly ActionCatalogEntry Holy = Spell("holy-in-white", 34662, splash: true);
    public static readonly ActionCatalogEntry Comet = Spell("comet-in-black", 34663, splash: true);
    public static readonly ActionCatalogEntry PomMotif = Spell("pom-motif", 34664, self: true);
    public static readonly ActionCatalogEntry WingMotif = Spell("wing-motif", 34665, self: true);
    public static readonly ActionCatalogEntry ClawMotif = Spell("claw-motif", 34666, self: true);
    public static readonly ActionCatalogEntry MawMotif = Spell("maw-motif", 34667, self: true);
    public static readonly ActionCatalogEntry HammerMotif = Spell("hammer-motif", 34668, self: true);
    public static readonly ActionCatalogEntry StarrySkyMotif = Spell("starry-sky-motif", 34669, self: true);
    public static readonly ActionCatalogEntry PomMuse = Ability("pom-muse", 34670, splash: true);
    public static readonly ActionCatalogEntry WingMuse = Ability("winged-muse", 34671, splash: true);
    public static readonly ActionCatalogEntry ClawMuse = Ability("clawed-muse", 34672, splash: true);
    public static readonly ActionCatalogEntry MawMuse = Ability("fanged-muse", 34673, splash: true);
    public static readonly ActionCatalogEntry HammerMuse = Ability("striking-muse", 34674, self: true);
    public static readonly ActionCatalogEntry StarryMuse = Ability("starry-muse", 34675, self: true) with { StartsBurst = true };
    public static readonly ActionCatalogEntry Moogle = Ability("mog-of-the-ages", 34676, splash: true);
    public static readonly ActionCatalogEntry Madeen = Ability("retribution-of-the-madeen", 34677, splash: true);
    public static readonly ActionCatalogEntry Stamp = Spell("hammer-stamp", 34678, splash: true);
    public static readonly ActionCatalogEntry Brush = Spell("hammer-brush", 34679, splash: true);
    public static readonly ActionCatalogEntry Polish = Spell("polishing-hammer", 34680, splash: true);
    public static readonly ActionCatalogEntry Prism = Spell("star-prism", 34681, splash: true);
    public static readonly ActionCatalogEntry Palette = Ability("subtractive-palette", 34683, self: true);
    public static readonly ActionCatalogEntry Smudge = Ability("smudge", 34684, self: true);
    public static readonly ActionCatalogEntry TemperaCoat = Ability("tempera-coat", 34685, self: true);
    public static readonly ActionCatalogEntry TemperaGrassa = Ability("tempera-grassa", 34686, self: true);
    public static readonly ActionCatalogEntry Rainbow = Spell("rainbow-drip", 34688, splash: true);
    public static readonly ActionCatalogEntry Addle = Ability("addle", 7560);
    public static readonly ActionCatalogEntry Swiftcast = Ability("swiftcast", 7561, self: true);
    public static readonly ActionCatalogEntry Lucid = Ability("lucid-dreaming", 7562, self: true);
    public static readonly ActionCatalogEntry Surecast = Ability("surecast", 7559, self: true);
    public static readonly ActionCatalogEntry Potion = new(new("potion"), ActionKind.Potion, 0, ActionTargetCompatibility.Self, false);

    public static readonly ActionCatalog Catalog = new([
        Red, Green, Blue, Cyan, Yellow, Magenta, AreaRed, AreaGreen, AreaBlue, AreaCyan, AreaYellow, AreaMagenta,
        Holy, Comet, PomMotif, WingMotif, ClawMotif, MawMotif, HammerMotif, StarrySkyMotif,
        PomMuse, WingMuse, ClawMuse, MawMuse, HammerMuse, StarryMuse, Moogle, Madeen, Stamp, Brush, Polish,
        Prism, Palette, Smudge, Rainbow, Swiftcast, Lucid, Addle, Surecast, TemperaCoat, TemperaGrassa, Potion
    ]);

    private static ActionCatalogEntry Spell(string key, uint id, bool self = false, bool area = false, bool splash = false) =>
        new(new(key), ActionKind.Gcd, id, self ? ActionTargetCompatibility.Self : ActionTargetCompatibility.Hostile, false)
        { IsOffensiveAoe = area, DealsAreaDamage = splash };

    private static ActionCatalogEntry Ability(string key, uint id, bool self = false, bool area = false, bool splash = false) =>
        new(new(key), ActionKind.Ogcd, id, self ? ActionTargetCompatibility.Self : ActionTargetCompatibility.Hostile, false)
        { IsOffensiveAoe = area, DealsAreaDamage = splash };
}
