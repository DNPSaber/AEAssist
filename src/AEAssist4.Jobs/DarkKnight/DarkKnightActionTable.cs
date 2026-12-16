using System.Threading;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.DarkKnight.DarkKnightActions;
using static AEAssist4.Jobs.DarkKnight.DarkKnightGaugeModel;
using static AEAssist4.Jobs.DarkKnight.DarkKnightJobFacts;
using static AEAssist4.Jobs.SimulatedActionCondition;

namespace AEAssist4.Jobs.DarkKnight;

/// <summary>国服 7.58 PvE 暗黑骑士动作、有效等级和模拟结算效果。</summary>
public static class DarkKnightActionTable
{
    private const long ComboMs = 30_000;
    private const ushort SharedDarksideRecast = 1;
    private const ushort SharedCarveRecast = 10;

    // 按需懒加载各等级动作表缓存：避免真机启动主线程一次性构建 101 份全量表，同时无锁保证并发读取安全。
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
        var hardSlashPotency = level >= MeleeMastery2Level ? 300 : level >= EnhancedUnmendLevel ? 260 : 210;
        var syphonBase = level >= MeleeMastery2Level ? 240 : level >= EnhancedUnmendLevel ? 200 : 120;
        var syphonCombo = level >= MeleeMastery2Level ? 380 : level >= EnhancedUnmendLevel ? 340 : 260;
        var souleaterBase = level >= MeleeMastery2Level ? 200 : level >= EnhancedUnmendLevel ? 180 : 120;
        var souleaterCombo = level >= MeleeMastery2Level ? 480 : level >= EnhancedUnmendLevel ? 440 : 340;
        var bloodspillerPotency = level >= MeleeMastery2Level ? 600 : 580;

        SimulatedActionSpec[] actions =
        [
            Weapon(HardSlash, 1, hardSlashPotency) with { ComboDurationMs = ComboMs },
            Weapon(SyphonStrike, SyphonStrikeLevel, syphonBase) with
            {
                ComboFromActionId = HardSlash.CanonicalId,
                ComboPotency = syphonCombo,
                ComboDurationMs = ComboMs
            },
            Weapon(Souleater, SouleaterLevel, souleaterBase) with
            {
                ComboFromActionId = SyphonStrike.CanonicalId,
                ComboPotency = souleaterCombo,
                BreaksCombo = true,
                GaugeEffects = level >= BloodspillerLevel
                    ? [SimulatedGaugeEffect.Add(BloodComboEffectField, BloodComboGain) with { Condition = ComboAfter(SyphonStrike.CanonicalId) }]
                    : null
            },
            Weapon(Unmend, UnmendLevel, 150, RangedReach) with
            {
                ReducedRecastActionId = level >= EnhancedUnmendLevel ? Shadowstride.CanonicalId : 0,
                RecastReductionMs = level >= EnhancedUnmendLevel ? UnmendShadowstrideReductionMs : 0
            },
            Weapon(Unleash, UnleashLevel, 120) with { AoeRadiusYalms = CircleRadius, ComboDurationMs = ComboMs },
            Weapon(StalwartSoul, StalwartSoulLevel, 120) with
            {
                ComboFromActionId = Unleash.CanonicalId,
                ComboPotency = 160,
                // 仅保留 1ms 以便 ApplyAfterAction 确认连击命中，同时在下一帧自动失效。
                ComboDurationMs = 1,
                AoeRadiusYalms = CircleRadius,
                GaugeEffects = level >= BloodspillerLevel
                    ? [SimulatedGaugeEffect.Add(BloodComboEffectField, BloodComboGain) with { Condition = ComboAfter(Unleash.CanonicalId) }]
                    : null
            },
            Weapon(Bloodspiller, BloodspillerLevel, bloodspillerPotency),
            Weapon(Quietus, QuietusLevel, 240) with { AoeRadiusYalms = CircleRadius },
            Weapon(ScarletDelirium, DeliriumComboLevel, 620),
            Weapon(Comeuppance, DeliriumComboLevel, 720),
            Weapon(Torcleaver, DeliriumComboLevel, 820),
            Weapon(Impalement, DeliriumComboLevel, 300) with { AoeRadiusYalms = CircleRadius },
            Weapon(Disesteem, DisesteemLevel, 1000, LineLength) with
            {
                AoeRadiusYalms = LineLength,
                AoeLineHalfWidthYalms = LineHalfWidth,
                AoeSecondaryPotencyMultiplier = 0.75f
            },

            Ability(FloodOfDarkness, FloodOfDarknessLevel, 1, LineLength,
                upgrade: level >= DarksideMasteryLevel ? FloodOfShadowId : 0) with
            {
                Potency = level >= DarksideMasteryLevel ? 160 : 100,
                RecastGroup = SharedDarksideRecast,
                AoeRadiusYalms = LineLength,
                AoeLineHalfWidthYalms = LineHalfWidth
            },
            Ability(EdgeOfDarkness, EdgeOfDarknessLevel, 1, MeleeRange,
                upgrade: level >= DarksideMasteryLevel ? EdgeOfShadowId : 0) with
            {
                Potency = level >= DarksideMasteryLevel ? 460 : 300,
                RecastGroup = SharedDarksideRecast
            },
            BurstAction(level),
            Ability(SaltedEarth, SaltedEarthLevel, 90) with
            {
                AoeRadiusYalms = CircleRadius,
                AppliedStatuses = [SelfStatus(SaltedEarthStatus, SaltedEarthDurationMs) with { Potency = 50, TickIntervalMs = 3000 }]
            },
            Ability(SaltAndDarkness, SaltAndDarknessLevel, 20) with
            {
                Potency = 500,
                AoeRadiusYalms = CircleRadius,
                AoeSecondaryPotencyMultiplier = 0.75f
            },
            Ability(AbyssalDrain, AbyssalDrainLevel, 60, RangedReach) with
            {
                Potency = 240,
                RecastGroup = SharedCarveRecast,
                AoeRadiusYalms = CircleRadius
            },
            Ability(CarveAndSpit, CarveAndSpitLevel, 60, MeleeRange) with
            {
                Potency = 540,
                RecastGroup = SharedCarveRecast
            },
            Ability(LivingShadow, LivingShadowLevel, 120) with
            {
                Potency = 2400
            },
            Ability(Shadowbringer, ShadowbringerLevel, 60, LineLength) with
            {
                Potency = 600,
                Charges = 2,
                AoeRadiusYalms = LineLength,
                AoeLineHalfWidthYalms = LineHalfWidth,
                AoeSecondaryPotencyMultiplier = 0.75f
            },
            Ability(Shadowstride, ShadowstrideLevel, 30, RangedReach) with
            {
                Charges = 2,
                AnimationLockMs = 800f
            },
            Ability(Grit, GritLevel, 2) with
            {
                Preconditions = [LacksStatus(GritStatus)],
                AppliedStatuses = [SelfStatus(GritStatus, int.MaxValue)]
            },
            Ability(Provoke, ProvokeLevel, 30, ProvokeRange),
            Ability(LowBlow, LowBlowLevel, 25, MeleeRange),
            Ability(Interject, InterjectLevel, 30, MeleeRange),
            Ability(TheBlackestNight, TheBlackestNightLevel, 15, SupportRange) with
            {
                ResourceCost = DarkArtsMpCost,
                AppliedStatuses = [new(TheBlackestNightStatus, 7_000)]
            },
            Ability(Oblation, OblationLevel, 60, SupportRange) with
            {
                Charges = 2,
                AppliedStatuses = [new(OblationStatus, 10_000)]
            },
            Ability(DarkMind, DarkMindLevel, 60) with
            {
                AppliedStatuses = [SelfStatus(DarkMindStatus, 10_000)]
            },
            Ability(Rampart, RampartLevel, 90) with
            {
                AppliedStatuses = [SelfStatus(RampartStatus, 20_000)]
            },
            Ability(ShadowWall, ShadowWallLevel, 120, upgrade: level >= ShadowedVigilLevel ? ShadowedVigilId : 0) with
            {
                AppliedStatuses = level >= ShadowedVigilLevel
                    ? [SelfStatus(ShadowedVigilStatus, 15_000), SelfStatus(VigilantStatus, 20_000)]
                    : [SelfStatus(ShadowWallStatus, 15_000)]
            },
            Ability(LivingDead, LivingDeadLevel, 300) with
            {
                AppliedStatuses = [SelfStatus(LivingDeadStatus, 10_000)]
            },
            Ability(DarkMissionary, DarkMissionaryLevel, 90) with
            {
                AppliedStatuses = [SelfStatus(DarkMissionaryStatus, 15_000)]
            },
            Ability(Reprisal, ReprisalLevel, 60) with
            {
                AoeRadiusYalms = CircleRadius,
                AoeAppliesTargetStatuses = true,
                AppliedStatuses = [new(ReprisalStatus, level >= EnhancedReprisalLevel ? 15_000 : 10_000)]
            },
            Ability(Shirk, ShirkLevel, 120, ShirkRange),
            Ability(ArmsLength, ArmsLengthLevel, 120) with
            {
                AppliedStatuses = [SelfStatus(ArmsLengthStatus, 6_000)]
            }
        ];

        return Array.AsReadOnly(actions.Where(a => a.Level <= level).ToArray());
    }

    public static int ComboBloodGain(ActionCatalogEntry action, byte level) =>
        level >= BloodspillerLevel && (action == Souleater || action == StalwartSoul)
            ? BloodComboGain
            : 0;

    public static int CarvePotency => 540;
    public static int AbyssalDrainPotency => 240;
    public static int BloodspillerPotency(byte level) => level >= MeleeMastery2Level ? 600 : 580;
    public static int QuietusPotency => 240;
    public static int EdgePotency(byte level) => level >= DarksideMasteryLevel ? 460 : 300;
    public static int FloodPotency(byte level) => level >= DarksideMasteryLevel ? 160 : 100;

    private static SimulatedActionSpec BurstAction(byte level)
    {
        var weaponBuff = SelfStatus(BloodWeaponStatus, BloodWeaponDurationMs) with { Stacks = BloodWeaponStacks };
        SimulatedAppliedStatus[] statuses = level switch
        {
            >= DeliriumComboLevel => [weaponBuff, SelfStatus(Delirium3836Status, DeliriumDurationMs) with { Stacks = DeliriumStacks }],
            >= DeliriumLevel => [weaponBuff, SelfStatus(Delirium1972Status, DeliriumDurationMs) with { Stacks = DeliriumStacks }],
            _ => [weaponBuff]
        };

        return Ability(BloodWeapon, BloodWeaponLevel, 60, upgrade: level >= DeliriumLevel ? DeliriumId : 0) with
        {
            AppliedStatuses = statuses
        };
    }

    private static SimulatedActionSpec Weapon(ActionCatalogEntry action, byte level, int potency,
        float range = MeleeRange, uint upgrade = 0) =>
        SimulatedActionSpec.Gcd(upgrade == 0 ? action.CanonicalId : upgrade,
            canonicalId: upgrade == 0 ? 0 : action.CanonicalId,
            rangeYalms: action.TargetCompatibility == ActionTargetCompatibility.Self ? 0 : range) with
        {
            Level = level,
            Potency = potency,
            AoeFromSelf = action.TargetCompatibility == ActionTargetCompatibility.Self
        };

    private static SimulatedActionSpec Ability(ActionCatalogEntry action, byte level, int seconds, float range = 0, uint upgrade = 0) =>
        SimulatedActionSpec.Ogcd(upgrade == 0 ? action.CanonicalId : upgrade,
            canonicalId: upgrade == 0 ? 0 : action.CanonicalId,
            recastMs: seconds * 1000,
            rangeYalms: range) with
        {
            Level = level,
            AoeFromSelf = action.TargetCompatibility == ActionTargetCompatibility.Self
        };

    private static SimulatedAppliedStatus SelfStatus(uint id, long duration) => new(id, duration, Side: SimulatedStatusSide.Self);
}
