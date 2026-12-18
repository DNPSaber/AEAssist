using System.Threading;
using AEAssist4.Jobs;
using static AEAssist4.Jobs.Machinist.MachinistJobFacts;

namespace AEAssist4.Jobs.Machinist;

/// <summary>各同步等级的单体与AoE动作规格；野火和机械召唤只模拟状态、资源与时间。</summary>
public static class MachinistActionSpecs
{
    private static readonly uint[] ConsumeReassemble = [Reassembled];
    private static readonly IReadOnlyList<SimulatedGaugeEffect> HeatGain = [SimulatedGaugeEffect.Add(SimulatedGaugeField.Heat, ComboHeat)];
    private static readonly IReadOnlyList<SimulatedGaugeEffect> BatteryGain = [SimulatedGaugeEffect.Add(SimulatedGaugeField.Battery, ToolBattery)];

    private static readonly IReadOnlyList<SimulatedActionSpec>?[] ByLevelCache = new IReadOnlyList<SimulatedActionSpec>?[101];

    public static IReadOnlyList<SimulatedActionSpec> ForLevel(byte level)
    {
        var clamped = Math.Min((int)level, 100);
        if (Volatile.Read(ref ByLevelCache[clamped]) is { } cached)
            return cached;

        var built = BuildForLevel((byte)clamped);
        return Interlocked.CompareExchange(ref ByLevelCache[clamped], built, null) ?? built;
    }

    private static IReadOnlyList<SimulatedActionSpec> BuildForLevel(byte level)
    {
        var heatGain = level >= HyperchargeLevel ? HeatGain : null;
        var batteryGain = level >= RookAutoturretLevel ? BatteryGain : null;
        var finisherGain = level >= RookAutoturretLevel
            ? new[] { HeatGain[0], SimulatedGaugeEffect.Add(SimulatedGaugeField.Battery, ComboBattery) }
            : heatGain;
        var shotCharges = level >= EnhancedChargeShotLevel ? (byte)3 : (byte)2;
        SimulatedActionSpec[] all =
        [
            Weapon(SplitShot, MinLevel, BasicSplitPotency) with { GaugeEffects = heatGain, ComboDurationMs = ComboDurationMs },
            Weapon(SlugShot, SlugShotLevel, BasicSlugComboPotency) with { GaugeEffects = heatGain, ComboDurationMs = ComboDurationMs },
            Weapon(CleanShot, CleanShotLevel, BasicCleanComboPotency) with { GaugeEffects = finisherGain, BreaksCombo = true },
            Upgrade(Weapon(HeatedSplitShot, HeatedSplitShotLevel, SplitPotency) with
            {
                GaugeEffects = heatGain, ComboDurationMs = ComboDurationMs
            }, SplitShot),
            Upgrade(Weapon(HeatedSlugShot, HeatedSlugShotLevel, SlugComboPotency) with
            {
                GaugeEffects = heatGain, ComboDurationMs = ComboDurationMs
            }, SlugShot),
            Upgrade(Weapon(HeatedCleanShot, HeatedCleanShotLevel, CleanComboPotency) with
            {
                GaugeEffects = finisherGain, BreaksCombo = true
            }, CleanShot),
            Tool(Drill, DrillLevel, ToolPotency, DrillRecastMs, 4, level >= EnhancedDrillLevel ? (byte)2 : (byte)1),
            Tool(HotShot, HotShotLevel, HotShotPotency, AirAnchorRecastMs, 8) with { GaugeEffects = batteryGain },
            Upgrade(Tool(AirAnchor, AirAnchorLevel, ToolPotency, AirAnchorRecastMs, 8) with { GaugeEffects = batteryGain }, HotShot),
            Tool(ChainSaw, ChainSawLevel, ToolPotency, ChainSawRecastMs, 11) with
            {
                AoeRadiusYalms = WeaponRangeYalms,
                AoeLineHalfWidthYalms = ChainSawHalfWidthYalms,
                AoeSecondaryPotencyMultiplier = ToolSplashMultiplier,
                GaugeEffects = batteryGain,
                AppliedStatuses = level >= ExcavatorLevel ? [Self(ExcavatorReady, ReadyDurationMs)] : null
            },
            Weapon(Excavator, ExcavatorLevel, ToolPotency) with
            {
                AoeRadiusYalms = AbilityAoeRadiusYalms,
                AoeSecondaryPotencyMultiplier = ToolSplashMultiplier,
                Preconditions = [SimulatedActionCondition.OwnsStatus(ExcavatorReady)],
                ConsumedStatuses = [Reassembled, ExcavatorReady],
                GaugeEffects = batteryGain
            },
            Weapon(FullMetalField, FullMetalFieldLevel, FullMetalPotency) with
            {
                AoeRadiusYalms = AbilityAoeRadiusYalms,
                AoeSecondaryPotencyMultiplier = ToolSplashMultiplier,
                GuaranteedCriticalDirectHit = true,
                GuaranteedCriticalDirectHitStatus = 0,
                Preconditions = [SimulatedActionCondition.OwnsStatus(FullMetalMachinist)],
                ConsumedStatuses = [FullMetalMachinist]
            },
            HeatWeapon(HeatBlast, HeatBlastLevel, HeatBlastPotency),
            Upgrade(HeatWeapon(BlazingShot, BlazingShotLevel,
                level >= EnhancedDrillLevel ? BlazingPotency : BasicBlazingPotency), HeatBlast),
            Cone(Weapon(SpreadShot, SpreadShotLevel, SpreadPotency)) with { GaugeEffects = heatGain, BreaksCombo = true },
            Upgrade(Cone(Weapon(Scattergun, ScattergunLevel, ScattergunPotency)) with
            {
                GaugeEffects = [SimulatedGaugeEffect.Add(SimulatedGaugeField.Heat, ScattergunHeat)],
                BreaksCombo = true
            }, SpreadShot),
            Cone(HeatWeapon(AutoCrossbow, AutoCrossbowLevel,
                level >= EnhancedDrillLevel ? AutoCrossbowPotency : BasicAutoCrossbowPotency)) with
            {
                // 自动弩既不享受单体过热加威力，也不缩短双将／将死的复唱。
                Potency = level >= EnhancedDrillLevel ? AutoCrossbowPotency : BasicAutoCrossbowPotency,
                GaugeEffects = [SimulatedGaugeEffect.Add(SimulatedGaugeField.Overheat, -1) with { SuppressRecastAdvance = true }]
            },
            Cone(Tool(Bioblaster, BioblasterLevel, BioblasterPotency, DrillRecastMs, 4,
                level >= EnhancedDrillLevel ? (byte)2 : (byte)1)) with
            {
                AppliedStatuses = [new(BioblasterStatus, BioblasterDurationMs, Potency: BioblasterDotPotency)],
                AoeAppliesTargetStatuses = true
            },
            Ability(Reassemble, ReassembleLevel, ReassembleRecastMs, 17,
                charges: level >= EnhancedReassembleLevel ? (byte)2 : (byte)1, self: true) with
            {
                AppliedStatuses = [Self(Reassembled, ReassembleDurationMs)]
            },
            Ability(Wildfire, WildfireLevel, BurstRecastMs, 19) with
            {
                AppliedStatuses = [new(WildfireStatus, WildfireDurationMs), Self(WildfireSelfStatus, WildfireDurationMs)]
            },
            Ability(Detonator, WildfireLevel, DetonatorRecastMs, 27),
            Ability(SecondWind, SecondWindLevel, SecondWindRecastMs, 22, self: true),
            Ability(ArmsLength, ArmsLengthLevel, ArmsLengthRecastMs, 23, self: true) with
            {
                AppliedStatuses = [Self(ArmsLengthStatus, ArmsLengthDurationMs)]
            },
            Ability(HeadGraze, HeadGrazeLevel, HeadGrazeRecastMs, 24),
            Ability(Flamethrower, FlamethrowerLevel, FlamethrowerRecastMs, 25, self: true) with
            {
                AoeFromSelf = true,
                AoeRadiusYalms = AoeRangeYalms,
                AoeConeHalfAngleRadians = AoeHalfAngleRadians,
                AppliedStatuses = [Self(FlamethrowerStatus, FlamethrowerDurationMs)]
            },
            Ability(Tactician, TacticianLevel, level >= EnhancedTacticianLevel ? 90_000 : 120_000, 21, self: true) with
            {
                AppliedStatuses = [Self(TacticianStatus, TacticianDurationMs)]
            },
            Ability(Dismantle, DismantleLevel, 120_000, 18) with
            {
                AppliedStatuses = [new(DismantledStatus, DismantleDurationMs)]
            },
            Ability(BarrelStabilizer, BarrelStabilizerLevel, BurstRecastMs, 20, self: true) with
            {
                AppliedStatuses = level >= FullMetalFieldLevel
                    ? [Self(Hypercharged, ReadyDurationMs), Self(FullMetalMachinist, ReadyDurationMs)]
                    : [Self(Hypercharged, ReadyDurationMs)]
            },
            Ability(Hypercharge, HyperchargeLevel, HyperchargeRecastMs, 1, self: true) with
            {
                Preconditions =
                [
                    SimulatedActionCondition.GaugeEquals(SimulatedGaugeField.Overheat, 0),
                    SimulatedActionCondition.OwnsStatusOrGaugeAtLeast(Hypercharged, SimulatedGaugeField.Heat, HeatCost)
                ],
                GaugeEffects =
                [
                    SimulatedGaugeEffect.Add(SimulatedGaugeField.Heat, -HeatCost) with
                    {
                        Condition = SimulatedActionCondition.LacksStatus(Hypercharged)
                    },
                    SimulatedGaugeEffect.Set(SimulatedGaugeField.Overheat, OverheatStacks, OverheatDurationMs)
                ],
                AppliedStatuses = [new(OverheatedStatus, OverheatDurationMs, Stacks: OverheatStacks, Side: SimulatedStatusSide.Self)],
                ConsumedStatuses = [Hypercharged]
            },
            Robot(RookAutoturret, RookAutoturretLevel, RookDurationMs),
            Upgrade(Robot(AutomatonQueen, AutomatonQueenLevel, QueenDurationMs), RookAutoturret),
            Ability(RookOverdrive, RookAutoturretLevel, OverdriveRecastMs, 26) with
            {
                RangeYalms = OverdriveRangeYalms,
                Preconditions = [SimulatedActionCondition.GaugeAtLeast(SimulatedGaugeField.RobotActive, 1)]
            },
            Upgrade(Ability(QueenOverdrive, AutomatonQueenLevel, OverdriveRecastMs, 26) with
            {
                RangeYalms = OverdriveRangeYalms,
                Preconditions = [SimulatedActionCondition.GaugeAtLeast(SimulatedGaugeField.RobotActive, 1)]
            }, RookOverdrive),
            Ability(GaussRound, GaussRoundLevel, ChargeShotRecastMs, DoubleCheckGroup, shotCharges) with { Potency = BasicChargeShotPotency },
            Ability(Ricochet, RicochetLevel, ChargeShotRecastMs, CheckmateGroup, shotCharges) with
            {
                Potency = BasicChargeShotPotency,
                AoeRadiusYalms = 5f,
                AoeSecondaryPotencyMultiplier = RicochetSplashMultiplier
            },
            Upgrade(Ability(DoubleCheck, ChargeShotMasteryLevel, ChargeShotRecastMs, DoubleCheckGroup, shotCharges) with
            {
                Potency = ChargeShotPotency,
                AoeRadiusYalms = 5f,
                AoeSecondaryPotencyMultiplier = RicochetSplashMultiplier
            }, GaussRound),
            Upgrade(Ability(Checkmate, ChargeShotMasteryLevel, ChargeShotRecastMs, CheckmateGroup, shotCharges) with
            {
                Potency = ChargeShotPotency,
                AoeRadiusYalms = 5f,
                AoeSecondaryPotencyMultiplier = RicochetSplashMultiplier
            }, Ricochet)
        ];

        var count = 0;
        for (var index = 0; index < all.Length; index++)
        {
            if (all[index].Level <= level)
                count++;
        }

        var filtered = new SimulatedActionSpec[count];
        var cursor = 0;
        for (var index = 0; index < all.Length; index++)
        {
            if (all[index].Level <= level)
                filtered[cursor++] = all[index];
        }

        return Array.AsReadOnly(filtered);
    }

    private static SimulatedActionSpec Upgrade(SimulatedActionSpec spec, uint baseId)
        => spec with { CanonicalId = baseId, ReplacementMinLevel = spec.Level };

    private static SimulatedActionSpec Cone(SimulatedActionSpec spec)
        => spec with { RangeYalms = AoeRangeYalms, AoeRadiusYalms = AoeRangeYalms, AoeConeHalfAngleRadians = AoeHalfAngleRadians };

    private static SimulatedActionSpec Weapon(uint id, byte level, float potency, long recastMs = BaseGcdMs)
        => SimulatedActionSpec.Gcd(id, recastMs: recastMs, rangeYalms: WeaponRangeYalms) with
        {
            Level = level,
            Potency = potency,
            GuaranteedCriticalDirectHit = true,
            GuaranteedCriticalDirectHitStatus = Reassembled,
            ConsumedStatuses = ConsumeReassemble
        };

    private static SimulatedActionSpec Tool(uint id, byte level, float potency, long cooldownMs, ushort group, byte charges = 1)
        => Weapon(id, level, potency, cooldownMs) with { RecastGroup = group, Charges = charges, UsesAdditionalGlobalCooldown = true };

    private static SimulatedActionSpec HeatWeapon(uint id, byte level, float potency)
        => Weapon(id, level, potency + OverheatedPotencyBonus, BlazingGcdMs) with
        {
            Preconditions = [SimulatedActionCondition.GaugeAtLeast(SimulatedGaugeField.Overheat, 1)],
            GaugeEffects = [SimulatedGaugeEffect.Add(SimulatedGaugeField.Overheat, -1)],
            ConsumedStatusStack = OverheatedStatus
        };

    private static SimulatedActionSpec Robot(uint id, byte level, long durationMs)
        => Ability(id, level, QueenRecastMs, 2, self: true) with
        {
            Preconditions =
            [
                SimulatedActionCondition.GaugeAtLeast(SimulatedGaugeField.Battery, RobotMinimumBattery),
                SimulatedActionCondition.GaugeEquals(SimulatedGaugeField.RobotActive, 0)
            ],
            GaugeEffects = [SimulatedGaugeEffect.Set(SimulatedGaugeField.RobotActive, 1, durationMs)]
        };

    private static SimulatedActionSpec Ability(uint id, byte level, long cooldownMs, ushort group, byte charges = 1, bool self = false)
        => SimulatedActionSpec.Ogcd(id, recastMs: cooldownMs, rangeYalms: self ? 0 : WeaponRangeYalms)
            with { Level = level, RecastGroup = group, Charges = charges };

    private static SimulatedAppliedStatus Self(uint id, long lifetime)
        => new(id, lifetime, Side: SimulatedStatusSide.Self);
}
