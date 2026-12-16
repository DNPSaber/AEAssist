using System.Threading;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Pictomancer.PictomancerActions;
using static AEAssist4.Jobs.Pictomancer.PictomancerJobFacts;

namespace AEAssist4.Jobs.Pictomancer;

/// <summary>支撑模拟的 PvE 威力、复唱、充能与咏唱数据。</summary>
public static class PictomancerActionTable
{
    private const float SmallSplash = 0.30f;
    private static readonly IReadOnlyList<SimulatedActionSpec>?[] ByLevel = new IReadOnlyList<SimulatedActionSpec>?[MaxLevel + 1];

    public static IReadOnlyList<SimulatedActionSpec> ForLevel(byte level)
    {
        level = Math.Min(level, MaxLevel);
        if (Volatile.Read(ref ByLevel[level]) is { } cached)
            return cached;
        var actions = Create(level);
        return Interlocked.CompareExchange(ref ByLevel[level], actions, null) ?? actions;
    }

    private static IReadOnlyList<SimulatedActionSpec> Create(byte level)
    {
        var red = level switch { >= 94 => 490, >= 84 => 420, >= 74 => 380, >= 54 => 310, _ => 250 };
        var green = level switch { >= 94 => 530, >= 84 => 460, >= 74 => 420, >= 54 => 350, _ => 280 };
        var blue = level switch { >= 94 => 570, >= 84 => 500, >= 74 => 460, >= 54 => 390, _ => 320 };
        var cyan = level switch { >= 94 => 860, >= 84 => 750, >= 74 => 680, _ => 560 };
        var aoeRed = level >= 94 ? 180 : level >= 74 ? 150 : 120;
        var aoeBlue = level >= 94 ? 220 : level >= 74 ? 190 : 170;
        var aoeCyan = level >= 94 ? 360 : level >= 74 ? 330 : 270;
        var muse = level >= 84 ? 800 : level >= 54 ? 700 : 400;
        var moogle = level >= 84 ? 1000 : level >= 54 ? 800 : 500;
        var stamp = level switch { >= 94 => 560, >= 84 => 540, >= 74 => 500, >= 54 => 420, _ => 300 };
        var hammerCharges = (byte)(level >= HammerComboLevel ? 2 : 1);
        var creatureCharges = (byte)(level >= MadeenLevel ? 3 : 2);

        SimulatedActionSpec[] actions =
        [
            Color(Red, 1, red),
            Color(Green, 5, green),
            Color(Blue, 15, blue),
            Color(Cyan, 60, cyan, dark: true),
            Color(Yellow, 60, cyan + 40, dark: true),
            Color(Magenta, 60, cyan + 80, dark: true),
            Color(AreaRed, AreaRedLevel, aoeRed, area: true),
            Color(AreaGreen, AreaGreenLevel, aoeRed + 20, area: true),
            Color(AreaBlue, AreaBlueLevel, aoeBlue, area: true),
            Color(AreaCyan, 60, aoeCyan, dark: true, area: true),
            Color(AreaYellow, 60, aoeCyan + 20, dark: true, area: true),
            Color(AreaMagenta, 60, aoeCyan + 40, dark: true, area: true),
            Splash(Holy, HolyLevel, level >= 94 ? 570 : level >= 84 ? 500 : 460, 0.35f) with { ResourceCost = 300 },
            Splash(Comet, CometLevel, level >= 94 ? 940 : 830, 0.35f, SubtractiveRecastMs) with { ResourceCost = 400 },
            Motif(PomMotif, 30),
            Motif(WingMotif, 30),
            Motif(ClawMotif, MadeenLevel),
            Motif(MawMotif, MadeenLevel),
            Motif(HammerMotif, 50),
            Motif(StarrySkyMotif, 70),
            Ability(PomMuse, 30, 40_000, muse, creatureCharges, 19, SmallSplash),
            Ability(WingMuse, 30, 40_000, muse, creatureCharges, 19, SmallSplash),
            Ability(ClawMuse, MadeenLevel, 40_000, 800, creatureCharges, 19, SmallSplash),
            Ability(MawMuse, MadeenLevel, 40_000, 800, creatureCharges, 19, SmallSplash),
            Ability(HammerMuse, 50, 60_000, charges: hammerCharges, group: 20) with
            {
                AppliedStatuses = [new(Hammer, StatusDurationMs, Stacks: 3, Side: SimulatedStatusSide.Self)]
            },
            Ability(StarryMuse, 70, StarryRecastMs, group: 21) with
            {
                AppliedStatuses = StarryMuseStatuses(level)
            },
            Line(Ability(Moogle, 30, 30_000, moogle, group: 7, falloffMultiplier: SmallSplash)),
            Line(Ability(Madeen, MadeenLevel, 30_000, 1100, group: 7, falloffMultiplier: SmallSplash)),
            Splash(Stamp, 50, stamp, SmallSplash) with { GuaranteedCriticalDirectHit = true },
            Splash(Brush, HammerComboLevel, level >= 94 ? 580 : 560, SmallSplash) with { GuaranteedCriticalDirectHit = true },
            Splash(Polish, HammerComboLevel, level >= 94 ? 600 : 580, SmallSplash) with { GuaranteedCriticalDirectHit = true },
            Splash(Prism, PrismLevel, 1100, SmallSplash),
            Ability(Palette, 60, 1000, group: 1) with
            {
                AppliedStatuses = level >= CometLevel
                    ?
                    [
                        new(Subtractive, int.MaxValue, Stacks: 3, Side: SimulatedStatusSide.Self),
                        new(Monochrome, int.MaxValue, Side: SimulatedStatusSide.Self)
                    ]
                    : [new(Subtractive, int.MaxValue, Stacks: 3, Side: SimulatedStatusSide.Self)]
            },
            Ability(Smudge, SmudgeLevel, SmudgeRecastMs) with
            {
                AppliedStatuses = [new(SmudgeStatus, SmudgeDurationMs, Side: SimulatedStatusSide.Self)]
            },
            Ability(TemperaCoat, TemperaCoatLevel, 120_000, group: 22) with
            {
                AppliedStatuses = [new(TemperaCoatStatus, TemperaDurationMs, Side: SimulatedStatusSide.Self)]
            },
            Ability(TemperaGrassa, TemperaGrassaLevel, 1000, group: 2) with
            {
                Preconditions = [SimulatedActionCondition.OwnsStatus(TemperaCoatStatus)],
                ConsumedStatuses = [TemperaCoatStatus],
                AppliedStatuses = [new(TemperaGrassaStatus, TemperaDurationMs, Side: SimulatedStatusSide.Self)]
            },
            Line(Splash(Rainbow, RainbowLevel, 1000, 0.15f, RainbowRecastMs, 4000)),
            Ability(Addle, AddleLevel, 90_000, group: 47) with { AppliedStatuses = [new(AddleStatus, level >= 98 ? 15_000 : 10_000)] },
            Ability(Swiftcast, 18, level >= 94 ? 40_000 : 60_000, group: 44) with
            {
                AppliedStatuses = [new(Swift, 10_000, Side: SimulatedStatusSide.Self)]
            },
            Ability(Lucid, 14, 60_000, group: 45) with
            {
                AppliedStatuses = [new SimulatedAppliedStatus(LucidStatus, 21_000, Side: SimulatedStatusSide.Self) with { MpPerTick = 550 }]
            },
            Ability(Surecast, SurecastLevel, 120_000, group: 49) with
            {
                AppliedStatuses = [new(SurecastStatus, SurecastDurationMs, Side: SimulatedStatusSide.Self)]
            }
        ];
        return Array.AsReadOnly(actions.Where(action => action.Level <= level).ToArray());
    }

    private static IReadOnlyList<SimulatedAppliedStatus> StarryMuseStatuses(byte level)
    {
        if (level >= PrismLevel)
        {
            return
            [
                new(Starry, StarryDurationMs, Side: SimulatedStatusSide.Self),
                new(FreePalette, StatusDurationMs, Side: SimulatedStatusSide.Self),
                new(Hyperphantasia, StatusDurationMs, Stacks: 5, Side: SimulatedStatusSide.Self),
                new(Inspiration, StatusDurationMs, Side: SimulatedStatusSide.Self),
                new(PrismReady, StarryDurationMs, Side: SimulatedStatusSide.Self)
            ];
        }

        if (level >= 82)
        {
            return
            [
                new(Starry, StarryDurationMs, Side: SimulatedStatusSide.Self),
                new(FreePalette, StatusDurationMs, Side: SimulatedStatusSide.Self),
                new(Hyperphantasia, StatusDurationMs, Stacks: 5, Side: SimulatedStatusSide.Self),
                new(Inspiration, StatusDurationMs, Side: SimulatedStatusSide.Self)
            ];
        }

        return
        [
            new(Starry, StarryDurationMs, Side: SimulatedStatusSide.Self),
            new(FreePalette, StatusDurationMs, Side: SimulatedStatusSide.Self)
        ];
    }

    private static SimulatedActionSpec Line(in SimulatedActionSpec action) =>
        action with { AoeRadiusYalms = LineLength, AoeLineHalfWidthYalms = LineHalfWidth };

    private static SimulatedActionSpec Color(ActionCatalogEntry action, byte level, float potency, bool dark = false, bool area = false) =>
        SimulatedActionSpec.Gcd(action.CanonicalId, recastMs: dark ? SubtractiveRecastMs : NormalRecastMs,
            castMs: dark ? 2300 : 1500) with
        {
            Level = level, Potency = potency, ResourceCost = dark ? 400u : 300u, InstantCastStatus = Swift,
            UsesSpellSpeed = true,
            AoeRadiusYalms = area ? SplashRadius : 0
        };

    private static SimulatedActionSpec Splash(ActionCatalogEntry action, byte level, float potency, float secondary,
        int recastMs = NormalRecastMs, int castMs = 0) =>
        SimulatedActionSpec.Gcd(action.CanonicalId, recastMs: recastMs, castMs: castMs) with
        {
            Level = level, Potency = potency, AoeRadiusYalms = SplashRadius, AoeSecondaryPotencyMultiplier = secondary,
            UsesSpellSpeed = true
        };

    private static SimulatedActionSpec Motif(ActionCatalogEntry action, byte level) =>
        SimulatedActionSpec.Gcd(action.CanonicalId, recastMs: MotifRecastMs, rangeYalms: 0, castMs: 3000) with
        { Level = level, InstantCastStatus = Swift };

    private static SimulatedActionSpec Ability(ActionCatalogEntry action, byte level, int recastMs, float potency = 0,
        byte charges = 1, ushort? group = null, float falloffMultiplier = 0) =>
        SimulatedActionSpec.Ogcd(action.CanonicalId, recastMs: recastMs,
            rangeYalms: action.TargetCompatibility == ActionTargetCompatibility.Self ? 0 : AttackRange) with
        {
            Level = level, Charges = charges, RecastGroup = group, Potency = potency,
            AoeRadiusYalms = falloffMultiplier > 0 ? SplashRadius : 0,
            AoeSecondaryPotencyMultiplier = falloffMultiplier
        };
}
