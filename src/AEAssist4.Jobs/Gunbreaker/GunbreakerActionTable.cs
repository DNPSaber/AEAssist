using System.Threading;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Gunbreaker.GunbreakerActions;
using static AEAssist4.Jobs.Gunbreaker.GunbreakerJobFacts;
using static AEAssist4.Jobs.SimulatedActionCondition;

namespace AEAssist4.Jobs.Gunbreaker;

/// <summary>绝枪战士国服 7.58 PvE 动作、有效等级与模拟结算规格表。</summary>
public static class GunbreakerActionTable
{
    private const ushort GnashingFangRecastGroup = 8;
    private const ushort DoubleDownRecastGroup = 13;
    private const ushort DangerZoneRecastGroup = 7;
    private const ushort ShortMitigationRecastGroup = 6;
    private const ushort NebulaRecastGroup = 22;

    // 按需懒加载各等级动作表缓存：避免启动主线程一次性构建 101 份全量表。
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
        var keenEdge = level >= MeleeMasteryIILevel ? 300 : level >= MeleeMasteryLevel ? 200 : 150;
        var brutalShell = level >= MeleeMasteryIILevel ? 240 : level >= MeleeMasteryLevel ? 160 : 100;
        var solidBarrel = level >= MeleeMasteryIILevel ? 240 : level >= MeleeMasteryLevel ? 140 : 100;
        var solidBarrelCombo = level >= MeleeMasteryIILevel ? 460 : level >= MeleeMasteryLevel ? 400 : 320;
        var burstStrike = level >= MeleeMasteryIILevel ? 420 : 380;
        var gnashingFang = level >= MeleeMasteryIILevel ? 440 : 330;
        var savageClaw = level >= MeleeMasteryIILevel ? 500 : 410;
        var wickedTalon = level >= MeleeMasteryIILevel ? 560 : 490;
        var jugularRip = level >= MeleeMasteryIILevel ? 220 : 180;
        var abdomenTear = level >= MeleeMasteryIILevel ? 260 : 220;
        var eyeGouge = level >= MeleeMasteryIILevel ? 300 : 260;
        var hypervelocity = level >= MeleeMasteryIILevel ? 180 : 140;
        var blastingZone = level >= MeleeMasteryIILevel ? 800 : level >= BlastingZoneLevel ? 720 : 250;

        SimulatedActionSpec[] actions =
        [
            Weapon(KeenEdge, 1, keenEdge) with { ComboDurationMs = ComboDurationMs },
            Weapon(BrutalShell, BrutalShellLevel, brutalShell) with
            {
                ComboFromActionId = KeenEdge.CanonicalId,
                ComboPotency = brutalShell + 140,
                ComboDurationMs = ComboDurationMs,
                AppliedStatuses = level >= BrutalShellBarrierLevel
                    ? [SelfStatus(BrutalShellStatus, ComboDurationMs) with { Condition = ComboAfter(KeenEdge.CanonicalId) }]
                    : null
            },
            Weapon(SolidBarrel, SolidBarrelLevel, solidBarrel) with
            {
                ComboFromActionId = BrutalShell.CanonicalId,
                ComboPotency = solidBarrelCombo,
                // 仅保留 1ms 以便 ApplyAfterAction 确认连击命中，同时在下一帧自动失效。
                ComboDurationMs = 1
            },
            Weapon(LightningShot, LightningShotLevel, 150, RangedReach),
            Weapon(DemonSlice, DemonSliceLevel, 100) with
            {
                AoeRadiusYalms = CircleRadius,
                ComboDurationMs = ComboDurationMs
            },
            Weapon(DemonSlaughter, DemonSlaughterLevel, 100) with
            {
                ComboFromActionId = DemonSlice.CanonicalId,
                ComboPotency = 160,
                AoeRadiusYalms = CircleRadius,
                ComboDurationMs = 1
            },
            Weapon(BurstStrike, BurstStrikeLevel, burstStrike) with
            {
                AppliedStatuses = level >= EnhancedContinuationLevel
                    ? [SelfStatus(ReadyToBlastStatus, ContinuationReadyDurationMs)]
                    : null
            },
            Weapon(FatedCircle, FatedCircleLevel, 300) with
            {
                AoeRadiusYalms = CircleRadius,
                AppliedStatuses = level >= FatedBrandLevel
                    ? [SelfStatus(ReadyToRazeStatus, ContinuationReadyDurationMs)]
                    : null
            },
            Weapon(SonicBreak, SonicBreakLevel, 340) with
            {
                Preconditions = [OwnsStatus(ReadyToBreakStatus)],
                ConsumedStatuses = [ReadyToBreakStatus],
                AppliedStatuses = [new(SonicBreakDotStatus, SonicBreakDotDurationMs, Potency: 120)]
            },
            Weapon(DoubleDown, DoubleDownLevel, 1000) with
            {
                RecastMs = 60_000,
                RecastGroup = DoubleDownRecastGroup,
                UsesAdditionalGlobalCooldown = true,
                AoeRadiusYalms = CircleRadius,
                AoeSecondaryPotencyMultiplier = 0.85f
            },
            Weapon(GnashingFang, GnashingFangLevel, gnashingFang) with
            {
                RecastMs = 30_000,
                Charges = 2,
                RecastGroup = GnashingFangRecastGroup,
                UsesAdditionalGlobalCooldown = true,
                AppliedStatuses = level >= ContinuationLevel
                    ? [SelfStatus(ReadyToRipStatus, ContinuationReadyDurationMs)]
                    : null
            },
            Weapon(SavageClaw, GnashingFangLevel, savageClaw) with
            {
                AppliedStatuses = level >= ContinuationLevel
                    ? [SelfStatus(ReadyToTearStatus, ContinuationReadyDurationMs)]
                    : null
            },
            Weapon(WickedTalon, GnashingFangLevel, wickedTalon) with
            {
                AppliedStatuses = level >= ContinuationLevel
                    ? [SelfStatus(ReadyToGougeStatus, ContinuationReadyDurationMs)]
                    : null
            },
            Weapon(ReignOfBeasts, ReignOfBeastsLevel, 800) with
            {
                AoeRadiusYalms = CircleRadius,
                AoeSecondaryPotencyMultiplier = 0.40f,
                Preconditions = [OwnsStatus(ReadyToReignStatus)]
            },
            Weapon(NobleBlood, ReignOfBeastsLevel, 900) with
            {
                AoeRadiusYalms = CircleRadius,
                AoeSecondaryPotencyMultiplier = 0.40f
            },
            Weapon(LionHeart, ReignOfBeastsLevel, 1000) with
            {
                AoeRadiusYalms = CircleRadius,
                AoeSecondaryPotencyMultiplier = 0.40f
            },
            Ability(NoMercy, NoMercyLevel, 60) with
            {
                AppliedStatuses = level >= SonicBreakLevel
                    ? [SelfStatus(NoMercyStatus, NoMercyDurationMs), SelfStatus(ReadyToBreakStatus, ReadyToBreakDurationMs)]
                    : [SelfStatus(NoMercyStatus, NoMercyDurationMs)]
            },
            Ability(Bloodfest, BloodfestLevel, 60, BloodfestRange) with
            {
                Preconditions = [InCombat()],
                AppliedStatuses = level >= ReignOfBeastsLevel
                    ? [SelfStatus(ReadyToReignStatus, ReadyToReignDurationMs)]
                    : null
            },
            Ability(BowShock, BowShockLevel, 60) with
            {
                Potency = 150,
                AoeRadiusYalms = CircleRadius,
                AoeAppliesTargetStatuses = true,
                AppliedStatuses = [new(BowShockDotStatus, BowShockDotDurationMs, Potency: 60)]
            },
            Ability(DangerZone, DangerZoneLevel, 30, MeleeRange,
                upgrade: level >= BlastingZoneLevel ? BlastingZoneId : 0) with
            {
                Potency = blastingZone,
                RecastGroup = DangerZoneRecastGroup
            },
            Ability(Trajectory, TrajectoryLevel, 30, RangedReach) with
            {
                Charges = 2,
                AnimationLockMs = 800f
            },
            Ability(JugularRip, ContinuationLevel, 1, MeleeRange) with
            {
                Potency = jugularRip,
                Preconditions = [OwnsStatus(ReadyToRipStatus)],
                ConsumedStatuses = [ReadyToRipStatus]
            },
            Ability(AbdomenTear, ContinuationLevel, 1, MeleeRange) with
            {
                Potency = abdomenTear,
                Preconditions = [OwnsStatus(ReadyToTearStatus)],
                ConsumedStatuses = [ReadyToTearStatus]
            },
            Ability(EyeGouge, ContinuationLevel, 1, MeleeRange) with
            {
                Potency = eyeGouge,
                Preconditions = [OwnsStatus(ReadyToGougeStatus)],
                ConsumedStatuses = [ReadyToGougeStatus]
            },
            Ability(Hypervelocity, EnhancedContinuationLevel, 1, MeleeRange) with
            {
                Potency = hypervelocity,
                Preconditions = [OwnsStatus(ReadyToBlastStatus)],
                ConsumedStatuses = [ReadyToBlastStatus]
            },
            Ability(FatedBrand, FatedBrandLevel, 1) with
            {
                Potency = 120,
                AoeRadiusYalms = CircleRadius,
                Preconditions = [OwnsStatus(ReadyToRazeStatus)],
                ConsumedStatuses = [ReadyToRazeStatus]
            },
            Ability(RoyalGuard, RoyalGuardLevel, 2) with
            {
                Preconditions = [LacksStatus(RoyalGuardStatus)],
                AppliedStatuses = [SelfStatus(RoyalGuardStatus, int.MaxValue)]
            },
            Ability(Camouflage, CamouflageLevel, 90) with
            {
                AppliedStatuses = [SelfStatus(CamouflageStatus, 20_000)]
            },
            Ability(Nebula, NebulaLevel, 120, upgrade: level >= GreatNebulaLevel ? GreatNebulaId : 0) with
            {
                RecastGroup = NebulaRecastGroup,
                AppliedStatuses = [SelfStatus(level >= GreatNebulaLevel ? GreatNebulaStatus : NebulaStatus, 15_000)]
            },
            Ability(Aurora, AuroraLevel, 60, FriendlyRange) with
            {
                Charges = level >= EnhancedAuroraLevel ? (byte)2 : (byte)1,
                AppliedStatuses = [new(AuroraStatus, 18_000)]
            },
            Ability(Superbolide, SuperbolideLevel, 360) with
            {
                AppliedStatuses = [SelfStatus(SuperbolideStatus, 10_000)]
            },
            Ability(HeartOfLight, HeartOfLightLevel, 90) with
            {
                AoeRadiusYalms = HeartOfLightRadius,
                AppliedStatuses = [SelfStatus(HeartOfLightStatus, 15_000)]
            },
            Ability(HeartOfStone, HeartOfStoneLevel, 25, FriendlyRange,
                upgrade: level >= HeartOfCorundumLevel ? HeartOfCorundumId : 0) with
            {
                RecastGroup = ShortMitigationRecastGroup,
                AppliedStatuses = level >= HeartOfCorundumLevel
                    ? [new(HeartOfCorundumStatus, 8_000), new(ClarityOfCorundumStatus, 4_000), new(CatharsisOfCorundumStatus, 20_000)]
                    : [new(HeartOfStoneStatus, 7_000)]
            },
            Ability(Rampart, RampartLevel, 90) with
            {
                AppliedStatuses = [SelfStatus(RampartStatus, 20_000)]
            },
            Ability(LowBlow, LowBlowLevel, 25, MeleeRange),
            Ability(Provoke, ProvokeLevel, 30, ProvokeRange),
            Ability(Interject, InterjectLevel, 30, MeleeRange),
            Ability(Reprisal, ReprisalLevel, 60) with
            {
                AoeRadiusYalms = CircleRadius,
                AoeAppliesTargetStatuses = true,
                AppliedStatuses = [new(ReprisalStatus, level >= EnhancedReprisalLevel ? 15_000 : 10_000)]
            },
            Ability(ArmsLength, ArmsLengthLevel, 120) with
            {
                AppliedStatuses = [SelfStatus(ArmsLengthStatus, 6_000)]
            },
            Ability(Shirk, ShirkLevel, 120, ShirkRange)
        ];

        return Array.AsReadOnly(actions.Where(a => a.Level <= level).ToArray());
    }

    private static SimulatedActionSpec Weapon(ActionCatalogEntry action, byte level, int potency,
        float range = MeleeRange, uint upgrade = 0) =>
        SimulatedActionSpec.Gcd(upgrade == 0 ? action.CanonicalId : upgrade, canonicalId: upgrade == 0 ? 0 : action.CanonicalId,
            rangeYalms: action.TargetCompatibility == ActionTargetCompatibility.Self ? 0 : range) with
        {
            Level = level,
            Potency = potency,
            AoeFromSelf = action.TargetCompatibility == ActionTargetCompatibility.Self
        };

    private static SimulatedActionSpec Ability(ActionCatalogEntry action, byte level, int seconds, float range = 0, uint upgrade = 0) =>
        SimulatedActionSpec.Ogcd(upgrade == 0 ? action.CanonicalId : upgrade, canonicalId: upgrade == 0 ? 0 : action.CanonicalId,
            recastMs: seconds * 1000, rangeYalms: range) with
        {
            Level = level,
            AoeFromSelf = action.TargetCompatibility == ActionTargetCompatibility.Self
        };

    private static SimulatedAppliedStatus SelfStatus(uint id, long duration) =>
        new(id, duration, Side: SimulatedStatusSide.Self);
}
