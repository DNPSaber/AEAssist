using System.Threading;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Monk.MonkActions;
using static AEAssist4.Jobs.Monk.MonkJobFacts;
using static AEAssist4.Jobs.SimulatedActionCondition;

namespace AEAssist4.Jobs.Monk;

/// <summary>国服 7.58 武僧 1–100 级等级同步动作表、复唱、射程、威力与状态效果。</summary>
public static class MonkActionTable
{
    private const ushort ChakraSingleRecastGroup = 1;
    private const ushort ChakraAoeRecastGroup = 3;
    private static readonly IReadOnlyList<SimulatedActionSpec>?[] ByLevelCache = new IReadOnlyList<SimulatedActionSpec>?[MaxLevel + 1];

    public static IReadOnlyList<SimulatedActionSpec> ForLevel(byte level)
    {
        level = Math.Min(level, MaxLevel);
        if (Volatile.Read(ref ByLevelCache[level]) is { } cached)
            return cached;

        var built = Create(level);
        return Interlocked.CompareExchange(ref ByLevelCache[level], built, null) ?? built;
    }

    private static IReadOnlyList<SimulatedActionSpec> Create(byte level)
    {
        var mastery1 = level >= MeleeMasteryLevel;
        var mastery2 = level >= MeleeMasteryIILevel;
        var beastMastery = level >= BeastChakraMasteryLevel;

        var bootshinePotency = beastMastery ? 260 : mastery1 ? 220 : 180;
        var trueStrikePotency = beastMastery ? 340 : mastery1 ? 300 : 260;
        var snapPunchPotency = beastMastery ? 370 : mastery1 ? 330 : 290;
        var dragonKickPotency = mastery2 ? 320 : mastery1 ? 280 : 240;
        var twinSnakesPotency = mastery2 ? 420 : mastery1 ? 380 : 340;
        var demolishPotency = mastery2 ? 420 : mastery1 ? 380 : 340;
        var sixSidedStarPotency = mastery2 ? 780 : 710;
        var armPotency = level >= ShadowOfTheDestroyerLevel ? 120 : 110;
        var steelPeakPotency = level >= ForbiddenChakraLevel ? (mastery1 ? 400 : 310) : 180;
        var howlingFistPotency = level >= EnlightenmentLevel ? 160 : 100;
        var elixirPotency = beastMastery ? 900 : 800;
        var flintPotency = level >= RisingPhoenixLevel ? 900 : 800;
        var phantomPotency = mastery2 ? 1500 : level >= PhantomRushLevel ? 1400 : 1200;
        var feintDuration = level >= EnhancedFeintLevel ? EnhancedFeintDurationMs : FeintDurationMs;

        SimulatedActionSpec[] actions =
        [
            // 单体战技（92 级起基础三连替换升级为猿舞连击/龙颚正拳/豹袭崩拳）
            Weapon(Bootshine, MinLevel, bootshinePotency, upgrade: beastMastery ? LeapingOpoId : 0),
            Weapon(TrueStrike, TrueStrikeLevel, trueStrikePotency, upgrade: beastMastery ? RisingRaptorId : 0),
            Weapon(SnapPunch, SnapPunchLevel, snapPunchPotency, upgrade: beastMastery ? PouncingCoeurlId : 0),
            Weapon(DragonKick, DragonKickLevel, dragonKickPotency),
            Weapon(TwinSnakes, TwinSnakesLevel, twinSnakesPotency),
            Weapon(Demolish, DemolishLevel, demolishPotency),
            Weapon(SixSidedStar, SixSidedStarLevel, sixSidedStarPotency, recastMs: SixSidedStarRecastMs) with
            {
                AppliedStatuses = [SelfStatus(SixSidedStarStatus, SixSidedStarRecastMs)]
            },

            // 范围战技（82 级起破坏神冲升级为破坏神脚）
            SelfAoeWeapon(ArmOfTheDestroyer, ArmOfTheDestroyerLevel, armPotency,
                upgrade: level >= ShadowOfTheDestroyerLevel ? ShadowOfTheDestroyerId : 0),
            SelfAoeWeapon(FourPointFury, FourPointFuryLevel, 140),
            SelfAoeWeapon(Rockbreaker, RockbreakerLevel, 150),

            // 演武与斗气积蓄（单体/范围两套独立坐禅升级链）
            SelfWeapon(FormShift, FormShiftLevel, 0),
            SelfWeapon(SteeledMeditation, SteelPeakLevel, 0,
                upgrade: level >= ForbiddenChakraLevel ? ForbiddenMeditationId : 0u,
                recastMs: MeditationRecastMs),
            SelfWeapon(InspiritedMeditation, HowlingFistLevel, 0,
                upgrade: level >= EnlightenmentLevel ? EnlightenedMeditationId : 0u,
                recastMs: MeditationRecastMs),

            // 必杀技衍生（由 MonkSimulationHooks 校验兽形查克拉与命轮）
            SelfAoeWeapon(ElixirField, MasterfulBlitzLevel, elixirPotency,
                upgrade: beastMastery ? ElixirBurstId : 0, secondaryMultiplier: BlitzFalloffMultiplier),
            SelfAoeWeapon(FlintStrike, MasterfulBlitzLevel, flintPotency,
                upgrade: level >= RisingPhoenixLevel ? RisingPhoenixId : 0, secondaryMultiplier: BlitzFalloffMultiplier),
            Weapon(CelestialRevolution, MasterfulBlitzLevel, 600),
            Weapon(TornadoKick, MasterfulBlitzLevel, phantomPotency,
                upgrade: level >= PhantomRushLevel ? PhantomRushId : 0) with
            {
                AoeRadiusYalms = CircleRadius,
                AoeSecondaryPotencyMultiplier = BlitzFalloffMultiplier
            },

            // 100 级爆发回应战技
            Weapon(WindsReply, WindsReplyLevel, 1040, EnlightenmentLineLength) with
            {
                AoeRadiusYalms = EnlightenmentLineLength,
                AoeLineHalfWidthYalms = EnlightenmentLineHalfWidth,
                AoeSecondaryPotencyMultiplier = BlitzFalloffMultiplier,
                Preconditions = [OwnsStatus(WindsRuminationStatus)],
                ConsumedStatuses = [WindsRuminationStatus]
            },
            Weapon(FiresReply, FiresReplyLevel, 1400, FiresReplyRange) with
            {
                AoeRadiusYalms = CircleRadius,
                AoeSecondaryPotencyMultiplier = BlitzFalloffMultiplier,
                Preconditions = [OwnsStatus(FiresRuminationStatus)],
                ConsumedStatuses = [FiresRuminationStatus]
            },

            // 斗气能力技
            Ability(SteelPeak, SteelPeakLevel, ChakraRecastMs, MeleeRange,
                upgrade: level >= ForbiddenChakraLevel ? ForbiddenChakraId : 0) with
            {
                Potency = steelPeakPotency,
                RecastGroup = ChakraSingleRecastGroup
            },
            Ability(HowlingFist, HowlingFistLevel, ChakraRecastMs, EnlightenmentLineLength,
                upgrade: level >= EnlightenmentLevel ? EnlightenmentId : 0) with
            {
                Potency = howlingFistPotency,
                RecastGroup = ChakraAoeRecastGroup,
                AoeRadiusYalms = EnlightenmentLineLength,
                AoeLineHalfWidthYalms = EnlightenmentLineHalfWidth
            },

            // 爆发与核心能力技
            Ability(PerfectBalance, PerfectBalanceLevel, PerfectBalanceRecastMs) with
            {
                Charges = 2,
                AppliedStatuses = [SelfStatus(PerfectBalanceStatus, PerfectBalanceDurationMs, PerfectBalanceStacks)]
            },
            Ability(RiddleOfFire, RiddleOfFireLevel, RiddleOfFireRecastMs) with
            {
                AppliedStatuses = level >= FiresReplyLevel
                    ? [SelfStatus(RiddleOfFireStatus, RiddleOfFireDurationMs), SelfStatus(FiresRuminationStatus, RiddleOfFireDurationMs)]
                    : [SelfStatus(RiddleOfFireStatus, RiddleOfFireDurationMs)]
            },
            Ability(Brotherhood, BrotherhoodLevel, BrotherhoodRecastMs) with
            {
                AppliedStatuses =
                [
                    SelfStatus(BrotherhoodStatus, BrotherhoodDurationMs),
                    SelfStatus(MeditativeBrotherhoodStatus, BrotherhoodDurationMs)
                ]
            },
            Ability(RiddleOfWind, RiddleOfWindLevel, RiddleOfWindRecastMs) with
            {
                AppliedStatuses = level >= WindsReplyLevel
                    ? [SelfStatus(RiddleOfWindStatus, RiddleOfWindDurationMs), SelfStatus(WindsRuminationStatus, RiddleOfWindDurationMs)]
                    : [SelfStatus(RiddleOfWindStatus, RiddleOfWindDurationMs)]
            },
            Ability(Thunderclap, ThunderclapLevel, 30_000, ThunderclapRange) with
            {
                AnimationLockMs = 800f,
                Charges = (byte)(mastery1 ? 3 : 2)
            },

            // 防御与职能技能
            Ability(RiddleOfEarth, RiddleOfEarthLevel, RiddleOfEarthRecastMs) with
            {
                AppliedStatuses =
                [
                    SelfStatus(RiddleOfEarthStatus, RiddleOfEarthDurationMs),
                    SelfStatus(EarthsRuminationStatus, EarthsRuminationDurationMs)
                ]
            },
            Ability(EarthsReply, RiddleOfEarthLevel, 1_000) with
            {
                Preconditions = [OwnsStatus(EarthsRuminationStatus)],
                ConsumedStatuses = [EarthsRuminationStatus]
            },
            Ability(Mantra, MantraLevel, MantraRecastMs) with
            {
                AppliedStatuses = [SelfStatus(MantraStatus, MantraDurationMs)]
            },
            Ability(SecondWind, SecondWindLevel, 120_000),
            Ability(Bloodbath, BloodbathLevel, 90_000) with
            {
                AppliedStatuses = [SelfStatus(BloodbathStatus, 20_000)]
            },
            Ability(TrueNorth, TrueNorthLevel, TrueNorthRecastMs) with
            {
                Charges = 2,
                AppliedStatuses = [SelfStatus(TrueNorthStatus, TrueNorthDurationMs)]
            },
            Ability(ArmsLength, ArmsLengthLevel, ArmsLengthRecastMs) with
            {
                AppliedStatuses = [SelfStatus(ArmsLengthStatus, ArmsLengthDurationMs)]
            },
            Ability(Feint, FeintLevel, FeintRecastMs, FeintRange) with
            {
                AppliedStatuses = [new(FeintStatus, feintDuration)]
            },
            Ability(LegSweep, LegSweepLevel, 40_000, MeleeRange)
        ];

        return Array.AsReadOnly(actions.Where(a => a.Level <= level).ToArray());
    }

    private static SimulatedActionSpec Weapon(
        ActionCatalogEntry action,
        byte level,
        int potency,
        float range = MeleeRange,
        uint upgrade = 0,
        int recastMs = BaseGcdMs) =>
        SimulatedActionSpec.Gcd(upgrade == 0 ? action.CanonicalId : upgrade,
            canonicalId: upgrade == 0 ? 0 : action.CanonicalId,
            recastMs: recastMs,
            rangeYalms: range) with
        {
            Level = level,
            Potency = potency
        };

    private static SimulatedActionSpec SelfWeapon(
        ActionCatalogEntry action,
        byte level,
        int potency,
        uint upgrade = 0,
        int recastMs = BaseGcdMs) =>
        SimulatedActionSpec.Gcd(upgrade == 0 ? action.CanonicalId : upgrade,
            canonicalId: upgrade == 0 ? 0 : action.CanonicalId,
            recastMs: recastMs,
            rangeYalms: 0) with
        {
            Level = level,
            Potency = potency
        };

    private static SimulatedActionSpec SelfAoeWeapon(
        ActionCatalogEntry action,
        byte level,
        int potency,
        uint upgrade = 0,
        float secondaryMultiplier = 1f) =>
        SimulatedActionSpec.Gcd(upgrade == 0 ? action.CanonicalId : upgrade,
            canonicalId: upgrade == 0 ? 0 : action.CanonicalId,
            recastMs: BaseGcdMs,
            rangeYalms: 0) with
        {
            Level = level,
            Potency = potency,
            AoeRadiusYalms = CircleRadius,
            AoeSecondaryPotencyMultiplier = secondaryMultiplier,
            AoeFromSelf = true
        };

    private static SimulatedActionSpec Ability(
        ActionCatalogEntry action,
        byte level,
        int recastMs,
        float range = 0,
        uint upgrade = 0) =>
        SimulatedActionSpec.Ogcd(upgrade == 0 ? action.CanonicalId : upgrade,
            canonicalId: upgrade == 0 ? 0 : action.CanonicalId,
            recastMs: recastMs,
            rangeYalms: range) with
        {
            Level = level,
            AoeFromSelf = action.TargetCompatibility == ActionTargetCompatibility.Self
        };

    private static SimulatedAppliedStatus SelfStatus(uint id, long durationMs, byte stacks = 1) =>
        new(id, durationMs, Stacks: stacks, Side: SimulatedStatusSide.Self);
}
