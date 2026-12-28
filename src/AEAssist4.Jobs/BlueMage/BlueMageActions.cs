using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.CombatRoutine.Contracts.ActionTargetCompatibility;

namespace AEAssist4.Jobs.BlueMage;

/// <summary>国服 7.58 PvE 青魔法师（Lv 1–80）核心动作目录与职能技能。</summary>
public static class BlueMageActions
{
    // 单体/填充与物理爆发魔法。
    public static readonly ActionCatalogEntry WaterCannon = Gcd("water-cannon", 11385, Hostile);
    /// <summary>狂乱，突进至目标并造成范围物理伤害。</summary>
    public static readonly ActionCatalogEntry FlyingFrenzy = Gcd("flying-frenzy", 11389, Hostile) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry SonicBoom = Gcd("sonic-boom", 18308, Hostile);
    public static readonly ActionCatalogEntry SharpenedKnife = Gcd("sharpened-knife", 11400, Hostile);
    /// <summary>若隐若现，瞬移至指定地面位置。</summary>
    public static readonly ActionCatalogEntry Loom = Gcd("loom", 11401, Ground);
    public static readonly ActionCatalogEntry GoblinPunch = Gcd("goblin-punch", 34563, Hostile);
    public static readonly ActionCatalogEntry RoseOfDestruction = Gcd("rose-of-destruction", 23275, Hostile);
    public static readonly ActionCatalogEntry MatraMagic = Gcd("matra-magic", 23285, Hostile);
    public static readonly ActionCatalogEntry TripleTrident = Gcd("triple-trident", 23264, Hostile);
    public static readonly ActionCatalogEntry ColdFog = Gcd("cold-fog", 23267, Self, replace: true);
    public static readonly ActionCatalogEntry WingedReprobation = Gcd("winged-reprobation", 34576, Hostile) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry ConvictionMarcato = Gcd("conviction-marcato", 34574, Hostile) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry MagicHammer = Gcd("magic-hammer", 18305, Hostile) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry CandyCane = Gcd("candy-cane", 34578, Hostile) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry FinalSting = Gcd("final-sting", 11407, Hostile);

    // 增益、易伤与持续伤害魔法。
    public static readonly ActionCatalogEntry Bristle = Gcd("bristle", 11393, Self);
    public static readonly ActionCatalogEntry Whistle = Gcd("whistle", 18309, Self);
    public static readonly ActionCatalogEntry Tingle = Gcd("tingle", 23265, Hostile) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry SongOfTorment = Gcd("song-of-torment", 11386, Hostile);
    public static readonly ActionCatalogEntry BreathOfMagic = Gcd("breath-of-magic", 34567, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry MortalFlame = Gcd("mortal-flame", 34579, Hostile);
    public static readonly ActionCatalogEntry OffGuard = Gcd("off-guard", 11411, Hostile);
    public static readonly ActionCatalogEntry PeculiarLight = Gcd("peculiar-light", 11421, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry MoonFlute = Gcd("moon-flute", 11415, Self) with { StartsBurst = true };

    // 蛮神能力技（oGCD）。
    public static readonly ActionCatalogEntry Eruption = Ogcd("eruption", 11427, Ground) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry FeatherRain = Ogcd("feather-rain", 11426, Ground) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry ShockStrike = Ogcd("shock-strike", 11429, Hostile) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry GlassDance = Ogcd("glass-dance", 11430, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry Quasar = Ogcd("quasar", 18324, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry JKick = Ogcd("j-kick", 18325, Hostile) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry Surpanakha = Ogcd("surpanakha", 18323, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry PhantomFlurry = Ogcd("phantom-flurry", 23288, Self, replace: true) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry Nightbloom = Ogcd("nightbloom", 23290, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry BothEnds = Ogcd("both-ends", 23287, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry SeaShanty = Ogcd("sea-shanty", 34580, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry BeingMortal = Ogcd("being-mortal", 34582, Self) with { IsOffensiveAoe = true };

    // 群攻、控制与即死连携魔法。
    public static readonly ActionCatalogEntry RamsVoice = Gcd("rams-voice", 11419, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry HydroPull = Gcd("hydro-pull", 23282, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry Ultravibration = Gcd("ultravibration", 23277, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry Blaze = Gcd("blaze", 23278, Hostile) with { IsOffensiveAoe = true };

    // 治疗、减伤、仇恨与职能模仿。
    public static readonly ActionCatalogEntry WhiteWind = Gcd("white-wind", 11406, Self);
    public static readonly ActionCatalogEntry PomCure = Gcd("pom-cure", 18303, Friendly);
    public static readonly ActionCatalogEntry Exuviation = Gcd("exuviation", 18318, Self);
    public static readonly ActionCatalogEntry Gobskin = Gcd("gobskin", 18304, Self);
    public static readonly ActionCatalogEntry AngelsSnack = Gcd("angels-snack", 23272, Self);
    public static readonly ActionCatalogEntry AngelWhisper = Gcd("angel-whisper", 18317, DeadPartyMember);
    public static readonly ActionCatalogEntry Diamondback = Gcd("diamondback", 11424, Self);
    public static readonly ActionCatalogEntry MightyGuard = Gcd("mighty-guard", 11417, Self);
    public static readonly ActionCatalogEntry FrogLegs = Gcd("frog-legs", 18307, Self);
    public static readonly ActionCatalogEntry AethericMimicry = Gcd("aetheric-mimicry", 18322, Friendly);
    public static readonly ActionCatalogEntry DragonForce = Gcd("dragon-force", 23280, Self);

    // 远程魔法进攻职业职能技能。
    public static readonly ActionCatalogEntry Addle = Ogcd("addle", 7560, Hostile);
    public static readonly ActionCatalogEntry Swiftcast = Ogcd("swiftcast", 7561, Self);
    public static readonly ActionCatalogEntry LucidDreaming = Ogcd("lucid-dreaming", 7562, Self);
    public static readonly ActionCatalogEntry Surecast = Ogcd("surecast", 7559, Self);
    public static readonly ActionCatalogEntry Potion = new(new("potion"), ActionKind.Potion, 0, Self, false);

    public static readonly ActionCatalog Catalog = new([
        WaterCannon, FlyingFrenzy, SonicBoom, SharpenedKnife, Loom, GoblinPunch, RoseOfDestruction, MatraMagic,
        TripleTrident, ColdFog, WingedReprobation, ConvictionMarcato, MagicHammer, CandyCane, FinalSting,
        Bristle, Whistle, Tingle, SongOfTorment, BreathOfMagic, MortalFlame, OffGuard, PeculiarLight, MoonFlute,
        Eruption, FeatherRain, ShockStrike, GlassDance, Quasar, JKick, Surpanakha, PhantomFlurry,
        Nightbloom, BothEnds, SeaShanty, BeingMortal,
        RamsVoice, HydroPull, Ultravibration, Blaze,
        WhiteWind, PomCure, Exuviation, Gobskin, AngelsSnack, AngelWhisper,
        Diamondback, MightyGuard, FrogLegs, AethericMimicry, DragonForce,
        Addle, Swiftcast, LucidDreaming, Surecast, Potion
    ]);

    private static ActionCatalogEntry Gcd(string key, uint id, ActionTargetCompatibility target, bool replace = false) =>
        new(new(key), ActionKind.Gcd, id, target, replace);

    private static ActionCatalogEntry Ogcd(string key, uint id, ActionTargetCompatibility target, bool replace = false) =>
        new(new(key), ActionKind.Ogcd, id, target, replace);
}
