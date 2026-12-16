using System.Threading;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Dragoon.DragoonActions;
using static AEAssist4.Jobs.Dragoon.DragoonJobFacts;
using static AEAssist4.Jobs.SimulatedActionCondition;

namespace AEAssist4.Jobs.Dragoon;

/// <summary>国服 7.58 龙骑士 1–100 级等级同步动作表、复唱、射程、威力与状态效果。</summary>
public static class DragoonActionTable
{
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
        var trueThrustPotency = level >= MeleeMasteryLevel ? 230 : 210;
        var vorpalComboPotency = level >= MeleeMasteryLevel ? 280 : 250;
        var fullThrustComboPotency = level >= HeavensThrustLevel ? (level >= MeleeMasteryLevel ? 460 : 440) : 380;
        var chaosComboPotency = level >= ChaoticSpringLevel ? (level >= MeleeMasteryLevel ? 340 : 300) : 260;
        var fangWheelPotency = level >= MeleeMasteryLevel ? 340 : 300;
        var drakesbanePotency = level >= MeleeMasteryLevel ? 460 : 440;
        var piercingTalonPotency = level >= MeleeMasteryLevel ? 200 : 150;
        var geirskogulPotency = level >= WyrmwindThrustLevel ? 280 : 260;
        var nastrondPotency = level >= WyrmwindThrustLevel ? 720 : 600;
        var stardiverPotency = level >= MeleeMasteryLevel ? 840 : 620;
        var wyrmwindPotency = level >= MeleeMasteryLevel ? 440 : 420;
        var fullThrustId = level >= HeavensThrustLevel ? HeavensThrustId : FullThrustId;
        var chaosThrustId = level >= ChaoticSpringLevel ? ChaoticSpringId : ChaosThrustId;
        var disembowelId = level >= SpiralBlowLevel ? SpiralBlowId : DisembowelId;

        SimulatedActionSpec[] actions =
        [
            // 单体基础与 5 段连击
            Weapon(TrueThrust, 1, trueThrustPotency) with { ComboDurationMs = ComboDurationMs },
            Weapon(RaidenThrust, RaidenThrustLevel, 320) with
            {
                ComboDurationMs = ComboDurationMs,
                Preconditions = [OwnsStatus(DraconianFireStatus)],
                ConsumedStatuses = [DraconianFireStatus]
            },
            Weapon(VorpalThrust, VorpalThrustLevel, 130,
                upgrade: level >= LanceBarrageLevel ? LanceBarrageId : 0) with
            {
                ComboDurationMs = ComboDurationMs
            },
            Weapon(Disembowel, DisembowelLevel, 140,
                upgrade: level >= SpiralBlowLevel ? SpiralBlowId : 0) with
            {
                ComboDurationMs = ComboDurationMs,
                AppliedStatuses =
                [
                    SelfStatus(PowerSurgeStatus, PowerSurgeDurationMs) with { Condition = ComboAfter(TrueThrustId) },
                    SelfStatus(PowerSurgeStatus, PowerSurgeDurationMs) with { Condition = ComboAfter(RaidenThrustId) }
                ]
            },
            Weapon(FullThrust, FullThrustLevel, 100,
                upgrade: level >= HeavensThrustLevel ? HeavensThrustId : 0) with
            {
                ComboFromActionId = level >= LanceBarrageLevel ? LanceBarrageId : VorpalThrustId,
                ComboPotency = fullThrustComboPotency,
                ComboDurationMs = level >= FangAndClawLevel ? ComboDurationMs : 0,
                BreaksCombo = level < FangAndClawLevel
            },
            Weapon(ChaosThrust, ChaosThrustLevel, 140,
                upgrade: level >= ChaoticSpringLevel ? ChaoticSpringId : 0) with
            {
                ComboFromActionId = disembowelId,
                ComboPotency = chaosComboPotency,
                ComboDurationMs = level >= WheelingThrustLevel ? ComboDurationMs : 0,
                BreaksCombo = level < WheelingThrustLevel,
                AppliedStatuses =
                [
                    new(
                        level >= ChaoticSpringLevel ? ChaoticSpringStatus : ChaosThrustStatus,
                        ChaosDotDurationMs,
                        Potency: level >= ChaoticSpringLevel ? 45 : 40,
                        TickIntervalMs: 3_000,
                        Side: SimulatedStatusSide.Target,
                        Condition: ComboAfter(disembowelId))
                ]
            },
            Weapon(FangAndClaw, FangAndClawLevel, 180) with
            {
                ComboFromActionId = fullThrustId,
                ComboPotency = fangWheelPotency,
                ComboDurationMs = level >= DrakesbaneLevel ? ComboDurationMs : 0,
                BreaksCombo = level < DrakesbaneLevel
            },
            Weapon(WheelingThrust, WheelingThrustLevel, 180) with
            {
                ComboFromActionId = chaosThrustId,
                ComboPotency = fangWheelPotency,
                ComboDurationMs = level >= DrakesbaneLevel ? ComboDurationMs : 0,
                BreaksCombo = level < DrakesbaneLevel
            },
            Weapon(Drakesbane, DrakesbaneLevel, drakesbanePotency) with
            {
                BreaksCombo = true,
                AppliedStatuses = level >= RaidenThrustLevel
                    ? [SelfStatus(DraconianFireStatus, DraconianFireDurationMs)]
                    : null
            },
            Weapon(PiercingTalon, PiercingTalonLevel, piercingTalonPotency, RangedReach) with
            {
                ConsumedStatuses = [EnhancedPiercingTalonStatus]
            },

            // 直线群体 3 段连击（10×4 雅尔姆）
            Line(Weapon(DoomSpike, DoomSpikeLevel, 110, DoomSpikeLineLength), DoomSpikeLineLength) with
            {
                ComboDurationMs = ComboDurationMs
            },
            Line(Weapon(DraconianFury, DraconianFuryLevel, 130, DoomSpikeLineLength), DoomSpikeLineLength) with
            {
                ComboDurationMs = ComboDurationMs,
                Preconditions = [OwnsStatus(DraconianFireStatus)],
                ConsumedStatuses = [DraconianFireStatus]
            },
            Line(Weapon(SonicThrust, SonicThrustLevel, 100, DoomSpikeLineLength), DoomSpikeLineLength) with
            {
                ComboDurationMs = ComboDurationMs,
                AppliedStatuses =
                [
                    SelfStatus(PowerSurgeStatus, PowerSurgeDurationMs) with { Condition = ComboAfter(DoomSpikeId) },
                    SelfStatus(PowerSurgeStatus, PowerSurgeDurationMs) with { Condition = ComboAfter(DraconianFuryId) }
                ]
            },
            Line(Weapon(CoerthanTorment, CoerthanTormentLevel, 100, DoomSpikeLineLength), DoomSpikeLineLength) with
            {
                ComboFromActionId = SonicThrustId,
                ComboPotency = 150,
                BreaksCombo = true,
                AppliedStatuses = level >= DraconianFuryLevel
                    ? [SelfStatus(DraconianFireStatus, DraconianFireDurationMs) with { Condition = ComboAfter(SonicThrustId) }]
                    : null
            },

            // 自身增益、团辅与能力技
            Ability(LifeSurge, LifeSurgeLevel, LifeSurgeRecastMs, group: 15) with
            {
                Charges = level >= EnhancedLifeSurgeLevel ? (byte)2 : (byte)1,
                AppliedStatuses = [SelfStatus(LifeSurgeStatus, LifeSurgeDurationMs)]
            },
            Ability(LanceCharge, LanceChargeLevel, LanceChargeRecastMs, group: 10) with
            {
                AppliedStatuses = [SelfStatus(LanceChargeStatus, LanceChargeDurationMs)]
            },
            Ability(BattleLitany, BattleLitanyLevel, BattleLitanyRecastMs, group: 22) with
            {
                AppliedStatuses = [SelfStatus(BattleLitanyStatus, BattleLitanyDurationMs)]
            },
            Ability(Jump, JumpLevel, JumpRecastMs, DiveRange,
                potency: level >= HighJumpLevel ? 400 : 320,
                group: 8,
                upgrade: level >= HighJumpLevel ? HighJumpId : 0) with
            {
                AnimationLockMs = 800f,
                AppliedStatuses = level >= MirageDiveLevel
                    ? [SelfStatus(DiveReadyStatus, DiveReadyDurationMs)]
                    : null
            },
            Ability(MirageDive, MirageDiveLevel, MirageDiveRecastMs, DiveRange, potency: 380, group: 1) with
            {
                Preconditions = [OwnsStatus(DiveReadyStatus)],
                ConsumedStatuses = [DiveReadyStatus]
            },
            Ability(ElusiveJump, ElusiveJumpLevel, ElusiveJumpRecastMs, group: 6) with
            {
                AnimationLockMs = 800f,
                AppliedStatuses = [SelfStatus(EnhancedPiercingTalonStatus, EnhancedPiercingTalonDurationMs)]
            },
            Ability(WingedGlide, WingedGlideLevel, WingedGlideRecastMs, DiveRange, group: 20) with
            {
                AnimationLockMs = 800f,
                Charges = level >= EnhancedWingedGlideLevel ? (byte)2 : (byte)1
            },
            Splash(Ability(DragonfireDive, DragonfireDiveLevel, DragonfireDiveRecastMs, DiveRange,
                potency: 500, group: 21), DiveSplashRadius, DragonfireFalloffMultiplier) with
            {
                AnimationLockMs = 800f,
                AppliedStatuses = level >= RiseOfTheDragonLevel
                    ? [SelfStatus(DragonsFlightStatus, DragonsFlightDurationMs)]
                    : null
            },
            Splash(Ability(RiseOfTheDragon, RiseOfTheDragonLevel, RiseOfTheDragonRecastMs, DiveRange,
                potency: 550, group: 2), DiveSplashRadius, DragonfireFalloffMultiplier) with
            {
                Preconditions = [OwnsStatus(DragonsFlightStatus)],
                ConsumedStatuses = [DragonsFlightStatus]
            },
            Line(Ability(Geirskogul, GeirskogulLevel, GeirskogulRecastMs, DragonLineLength,
                potency: geirskogulPotency, group: 11), DragonLineLength, LineFalloffMultiplier) with
            {
                AppliedStatuses = level >= NastrondLevel
                    ? [SelfStatus(NastrondReadyStatus, NastrondReadyDurationMs), SelfStatus(LifeOfTheDragonStatus, LifeDurationMs)]
                    : null
            },
            Line(Ability(Nastrond, NastrondLevel, NastrondRecastMs, DragonLineLength,
                potency: nastrondPotency, group: 4), DragonLineLength, LineFalloffMultiplier) with
            {
                Preconditions = [OwnsStatus(NastrondReadyStatus)],
                ConsumedStatuses = [NastrondReadyStatus]
            },
            Splash(Ability(Stardiver, StardiverLevel, StardiverRecastMs, DiveRange,
                potency: stardiverPotency, group: 7), DiveSplashRadius, StardiverFalloffMultiplier) with
            {
                AnimationLockMs = 800f,
                AppliedStatuses = level >= StarcrossLevel
                    ? [SelfStatus(StarcrossReadyStatus, StarcrossReadyDurationMs)]
                    : null
            },
            Splash(Ability(Starcross, StarcrossLevel, StarcrossRecastMs, DiveRange,
                potency: 1000, group: 3), DiveSplashRadius, StarcrossFalloffMultiplier) with
            {
                Preconditions = [OwnsStatus(StarcrossReadyStatus)],
                ConsumedStatuses = [StarcrossReadyStatus]
            },
            Line(Ability(WyrmwindThrust, WyrmwindThrustLevel, WyrmwindThrustRecastMs, DragonLineLength,
                potency: wyrmwindPotency, group: 5), DragonLineLength, LineFalloffMultiplier),

            // 近战职能技能
            Ability(SecondWind, SecondWindLevel, SecondWindRecastMs, group: 50),
            Ability(LegSweep, LegSweepLevel, LegSweepRecastMs, MeleeRange, group: 44),
            Ability(Bloodbath, BloodbathLevel, BloodbathRecastMs, group: 47) with
            {
                AppliedStatuses = [SelfStatus(BloodbathStatus, BloodbathDurationMs)]
            },
            Ability(Feint, FeintLevel, FeintRecastMs, FeintRange, group: 48) with
            {
                AppliedStatuses = [new(FeintStatus, level >= EnhancedFeintLevel ? EnhancedFeintDurationMs : FeintDurationMs)]
            },
            Ability(ArmsLength, ArmsLengthLevel, ArmsLengthRecastMs, group: 49) with
            {
                AppliedStatuses = [SelfStatus(ArmsLengthStatus, ArmsLengthDurationMs)]
            },
            Ability(TrueNorth, TrueNorthLevel, TrueNorthRecastMs, group: 46) with
            {
                Charges = 2,
                AppliedStatuses = [SelfStatus(TrueNorthStatus, TrueNorthDurationMs)]
            }
        ];

        return Array.AsReadOnly(actions
            .Where(a => a.Level <= level)
            .Select(a => a.Kind == SimulatedActionKind.Gcd
                ? a with
                {
                    GuaranteedCriticalHitStatus = LifeSurgeStatus,
                    ConsumedStatusStack = LifeSurgeStatus
                }
                : a)
            .ToArray());
    }

    public static int VorpalComboPotency(byte level) => level >= MeleeMasteryLevel ? 280 : 250;
    public static int LanceBarrageComboPotency() => 340;
    public static int DisembowelComboPotency() => 250;
    public static int SpiralBlowComboPotency() => 300;
    public static int SonicThrustComboPotency() => 120;

    private static SimulatedActionSpec Weapon(ActionCatalogEntry action, byte level, int potency,
        float range = MeleeRange, uint upgrade = 0) =>
        SimulatedActionSpec.Gcd(upgrade == 0 ? action.CanonicalId : upgrade,
            canonicalId: upgrade == 0 ? 0 : action.CanonicalId,
            rangeYalms: range) with
        {
            Level = level,
            Potency = potency
        };

    private static SimulatedActionSpec Ability(ActionCatalogEntry action, byte level, int recastMs,
        float range = 0, int potency = 0, ushort? group = null, uint upgrade = 0) =>
        SimulatedActionSpec.Ogcd(upgrade == 0 ? action.CanonicalId : upgrade,
            canonicalId: upgrade == 0 ? 0 : action.CanonicalId,
            recastMs: recastMs,
            rangeYalms: range) with
        {
            Level = level,
            Potency = potency,
            RecastGroup = group
        };

    private static SimulatedActionSpec Line(in SimulatedActionSpec action, float length, float secondaryMultiplier = 1f) =>
        action with
        {
            AoeRadiusYalms = length,
            AoeLineHalfWidthYalms = LineHalfWidth,
            AoeSecondaryPotencyMultiplier = secondaryMultiplier
        };

    private static SimulatedActionSpec Splash(in SimulatedActionSpec action, float radius, float secondaryMultiplier) =>
        action with
        {
            AoeRadiusYalms = radius,
            AoeSecondaryPotencyMultiplier = secondaryMultiplier
        };

    private static SimulatedAppliedStatus SelfStatus(uint id, long duration) =>
        new(id, duration, Side: SimulatedStatusSide.Self);
}
