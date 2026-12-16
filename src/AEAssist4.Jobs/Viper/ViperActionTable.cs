using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.SimulatedActionCondition;
using static AEAssist4.Jobs.Viper.ViperActions;
using static AEAssist4.Jobs.Viper.ViperJobFacts;

namespace AEAssist4.Jobs.Viper;

/// <summary>蝰蛇剑士（7.58 国服）PvE 动作表：1–100 级威力、复唱、充能、射程与近战职能技能。</summary>
public static class ViperActionTable
{
    private const ushort SharedViceRecastGroup = 15;
    private static readonly IReadOnlyList<SimulatedActionSpec>?[] ByLevelCache = new IReadOnlyList<SimulatedActionSpec>?[MaxLevel + 1];

    public static IReadOnlyList<SimulatedActionSpec> ForLevel(byte level)
    {
        var clamped = Math.Min((int)level, MaxLevel);
        if (Volatile.Read(ref ByLevelCache[clamped]) is { } cached)
            return cached;

        var built = Create((byte)clamped);
        return Interlocked.CompareExchange(ref ByLevelCache[clamped], built, null) ?? built;
    }

    private static IReadOnlyList<SimulatedActionSpec> Create(byte level)
    {
        var fang = level >= MeleeMasteryLevel ? 200 : 150;
        var sting = level >= MeleeMasteryLevel ? 300 : 250;
        var finisher = level >= MeleeMasteryIILevel ? 400 : 360;

        SimulatedActionSpec[] actions =
        [
            // 单体基础 1-2-3 连击
            Weapon(SteelFangs, MinLevel, fang) with { ComboDurationMs = ComboDurationMs },
            Weapon(ReavingFangs, ReavingFangsLevel, fang) with { ComboDurationMs = ComboDurationMs },
            Weapon(HuntersSting, HuntersStingLevel, sting) with { ComboDurationMs = ComboDurationMs },
            Weapon(SwiftskinsSting, SwiftskinsStingLevel, sting) with { ComboDurationMs = ComboDurationMs },
            ComboFinisher(FlankstingStrike, HuntersSting, FinisherLevel, finisher),
            ComboFinisher(FlanksbaneFang, HuntersSting, FinisherLevel, finisher),
            ComboFinisher(HindstingStrike, SwiftskinsSting, FinisherLevel, finisher),
            ComboFinisher(HindsbaneFang, SwiftskinsSting, FinisherLevel, finisher),

            // 范围基础 1-2-3 连击
            AoeWeapon(SteelMaw, SteelMawLevel, 120) with { ComboDurationMs = ComboDurationMs },
            AoeWeapon(ReavingMaw, ReavingMawLevel, 120) with { ComboDurationMs = ComboDurationMs },
            AoeWeapon(HuntersBite, HuntersBiteLevel, 180) with { ComboDurationMs = ComboDurationMs },
            AoeWeapon(SwiftskinsBite, SwiftskinsBiteLevel, 180) with { ComboDurationMs = ComboDurationMs },
            AoeWeapon(JaggedMaw, AoeFinisherLevel, 180) with { BreaksCombo = true },
            AoeWeapon(BloodiedMaw, AoeFinisherLevel, 180) with { BreaksCombo = true },

            // 双刃充能连击（强碎灵蛇 / 强碎灵蝰共享 40s 充能组，且附带 GCD）
            Weapon(Vicewinder, VicewinderLevel, 540, recastMs: ViceRecastMs) with
            {
                Charges = 2,
                RecastGroup = SharedViceRecastGroup,
                UsesAdditionalGlobalCooldown = true
            },
            Weapon(HuntersCoil, VicewinderLevel, 680, recastMs: CoilRecastMs),
            Weapon(SwiftskinsCoil, VicewinderLevel, 680, recastMs: CoilRecastMs),
            AoeWeapon(Vicepit, VicepitLevel, 250, recastMs: ViceRecastMs) with
            {
                Charges = 2,
                RecastGroup = SharedViceRecastGroup,
                UsesAdditionalGlobalCooldown = true
            },
            AoeWeapon(HuntersDen, VicepitLevel, 300, recastMs: CoilRecastMs),
            AoeWeapon(SwiftskinsDen, VicepitLevel, 300, recastMs: CoilRecastMs),

            // 祖灵降临与灵牙/大蛇牙连段
            SplashSelfGcd(Reawaken, ReawakenLevel, 750, ReawakenRecastMs),
            SplashHostileGcd(FirstGeneration, ReawakenLevel, 680, GenerationRecastMs, MeleeRange),
            SplashHostileGcd(SecondGeneration, ReawakenLevel, 680, GenerationRecastMs, MeleeRange),
            SplashHostileGcd(ThirdGeneration, ReawakenLevel, 680, GenerationRecastMs, MeleeRange),
            SplashHostileGcd(FourthGeneration, ReawakenLevel, 680, GenerationRecastMs, MeleeRange),
            SplashHostileGcd(Ouroboros, OuroborosLevel, 1150, OuroborosRecastMs, MeleeRange),

            // 远程飞蛇战技
            Weapon(WrithingSnap, WrithingSnapLevel, 200, RangedReach),
            SplashHostileGcd(UncoiledFury, UncoiledFuryLevel, 680, UncoiledRecastMs, RangedReach),

            // 蛇尾术 / 双牙 / 祖灵传承能力技
            Ability(DeathRattle, DeathRattleLevel, 1000, FollowupRange, 280),
            AoeAbility(LastLash, LastLashLevel, 1000, 120),
            Ability(TwinfangBite, TwinfangLevel, 1000, FollowupRange, 120),
            Ability(TwinbloodBite, TwinfangLevel, 1000, FollowupRange, 120),
            AoeAbility(TwinfangThresh, TwinfangThreshLevel, 1000, 50),
            AoeAbility(TwinbloodThresh, TwinfangThreshLevel, 1000, 50),
            SplashAbility(FirstLegacy, LegacyLevel, 1000, FollowupRange, 320),
            SplashAbility(SecondLegacy, LegacyLevel, 1000, FollowupRange, 320),
            SplashAbility(ThirdLegacy, LegacyLevel, 1000, FollowupRange, 320),
            SplashAbility(FourthLegacy, LegacyLevel, 1000, FollowupRange, 320),
            SplashAbility(UncoiledTwinfang, UncoiledTwinLevel, 1000, RangedReach, 120),
            SplashAbility(UncoiledTwinblood, UncoiledTwinLevel, 1000, RangedReach, 120),

            // 突进与蛇灵气
            Ability(Slither, SlitherLevel, 30_000, RangedReach) with
            {
                AnimationLockMs = 800f,
                Charges = (byte)(level >= MeleeMasteryIILevel ? 3 : 2)
            },
            Ability(SerpentsIre, SerpentsIreLevel, SerpentsIreRecastMs, 0) with { Preconditions = [InCombat()] },

            // 近战职能技能
            Ability(SecondWind, SecondWindLevel, 120_000, 0),
            Ability(LegSweep, LegSweepLevel, 40_000, MeleeRange),
            Ability(Bloodbath, BloodbathLevel, 90_000, 0) with
            {
                AppliedStatuses = [new(BloodbathStatus, BloodbathDurationMs, Side: SimulatedStatusSide.Self)]
            },
            Ability(ArmsLength, ArmsLengthLevel, 120_000, 0) with
            {
                AppliedStatuses = [new(ArmsLengthStatus, ArmsLengthDurationMs, Side: SimulatedStatusSide.Self)]
            },
            Ability(TrueNorth, TrueNorthLevel, 45_000, 0) with
            {
                Charges = 2,
                AppliedStatuses = [new(TrueNorthStatus, TrueNorthDurationMs, Side: SimulatedStatusSide.Self)]
            },
            Ability(Feint, FeintLevel, 90_000, FeintRange) with
            {
                AppliedStatuses = [new(FeintStatus, level >= EnhancedFeintLevel ? EnhancedFeintDurationMs : FeintDurationMs)]
            }
        ];

        return Array.AsReadOnly(actions.Where(action => action.Level <= level).ToArray());
    }

    private static SimulatedActionSpec Weapon(ActionCatalogEntry action, byte level, float potency,
        float range = MeleeRange, int recastMs = NormalRecastMs) =>
        SimulatedActionSpec.Gcd(action.CanonicalId, recastMs: recastMs, rangeYalms: range) with
        {
            Level = level,
            Potency = potency
        };

    private static SimulatedActionSpec ComboFinisher(ActionCatalogEntry action, ActionCatalogEntry previous,
        byte level, float potency) =>
        Weapon(action, level, potency) with
        {
            Preconditions = [ComboAfter(previous.CanonicalId)],
            ComboFromActionId = previous.CanonicalId,
            ComboPotency = potency,
            BreaksCombo = true
        };

    private static SimulatedActionSpec AoeWeapon(ActionCatalogEntry action, byte level, float potency,
        int recastMs = NormalRecastMs) =>
        SimulatedActionSpec.Gcd(action.CanonicalId, recastMs: recastMs, rangeYalms: 0) with
        {
            Level = level,
            Potency = potency,
            AoeRadiusYalms = CircleRadius,
            AoeFromSelf = true
        };

    private static SimulatedActionSpec SplashSelfGcd(ActionCatalogEntry action, byte level, float potency, int recastMs) =>
        SimulatedActionSpec.Gcd(action.CanonicalId, recastMs: recastMs, rangeYalms: 0) with
        {
            Level = level,
            Potency = potency,
            AoeRadiusYalms = CircleRadius,
            AoeSecondaryPotencyMultiplier = SplashSecondaryMultiplier,
            AoeFromSelf = true
        };

    private static SimulatedActionSpec SplashHostileGcd(ActionCatalogEntry action, byte level, float potency,
        int recastMs, float range) =>
        SimulatedActionSpec.Gcd(action.CanonicalId, recastMs: recastMs, rangeYalms: range) with
        {
            Level = level,
            Potency = potency,
            AoeRadiusYalms = CircleRadius,
            AoeSecondaryPotencyMultiplier = SplashSecondaryMultiplier
        };

    private static SimulatedActionSpec Ability(ActionCatalogEntry action, byte level, int recastMs,
        float range, float potency = 0) =>
        SimulatedActionSpec.Ogcd(action.CanonicalId, recastMs: recastMs, rangeYalms: range) with
        {
            Level = level,
            Potency = potency
        };

    private static SimulatedActionSpec AoeAbility(ActionCatalogEntry action, byte level, int recastMs, float potency) =>
        SimulatedActionSpec.Ogcd(action.CanonicalId, recastMs: recastMs, rangeYalms: 0) with
        {
            Level = level,
            Potency = potency,
            AoeRadiusYalms = CircleRadius,
            AoeFromSelf = true
        };

    private static SimulatedActionSpec SplashAbility(ActionCatalogEntry action, byte level, int recastMs,
        float range, float potency) =>
        SimulatedActionSpec.Ogcd(action.CanonicalId, recastMs: recastMs, rangeYalms: range) with
        {
            Level = level,
            Potency = potency,
            AoeRadiusYalms = CircleRadius,
            AoeSecondaryPotencyMultiplier = SplashSecondaryMultiplier
        };
}
