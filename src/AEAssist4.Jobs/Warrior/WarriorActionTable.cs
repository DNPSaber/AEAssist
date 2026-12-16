using System.Threading;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.SimulatedActionCondition;
using static AEAssist4.Jobs.Warrior.WarriorActions;
using static AEAssist4.Jobs.Warrior.WarriorGaugeModel;
using static AEAssist4.Jobs.Warrior.WarriorJobFacts;

namespace AEAssist4.Jobs.Warrior;

/// <summary>国服 PvE 动作、有效等级和模拟结算效果。</summary>
public static class WarriorActionTable
{
    private const long ComboMs = 30_000;
    private const ushort SharedDamageRecast = 9;
    private const ushort SharedShortMitigationRecast = 7;
    // 按需懒加载各等级动作表缓存：避免真机启动主线程一次性构建 101 份全量表，同时无锁保证并发读取安全。
    private static readonly IReadOnlyList<SimulatedActionSpec>?[] ByLevelCache = new IReadOnlyList<SimulatedActionSpec>?[101];

    public static IReadOnlyList<SimulatedActionSpec> ForLevel(byte level)
    {
        var clamped = Math.Min((int)level, 100);
        if (Volatile.Read(ref ByLevelCache[clamped]) is { } cached)
            return cached;

        var built = Create((byte)clamped);
        return Interlocked.CompareExchange(ref ByLevelCache[clamped], built, null) ?? built;
    }

    private static IReadOnlyList<SimulatedActionSpec> Create(byte level)
    {
        var swing = level >= 94 ? 240 : level >= 84 ? 200 : 150;
        var maim = level >= 94 ? 190 : level >= 84 ? 150 : 100;
        var finisher = level >= 94 ? 220 : level >= 84 ? 160 : 100;
        SimulatedActionSpec[] actions =
        [
            Weapon(HeavySwing, 1, swing) with { ComboDurationMs = ComboMs },
            Combo(Maim, HeavySwing, 4, maim, maim + 150, ComboBeastGain(Maim, level)) with { ComboDurationMs = ComboMs },
            Combo(StormsPath, Maim, 26, finisher, finisher + 280, ComboBeastGain(StormsPath, level)),
            Combo(StormsEye, Maim, TempestSingleLevel, finisher, finisher + 280, ComboBeastGain(StormsEye, level)) with
            {
                AppliedStatuses = [ExtendTempest(30_000) with { Condition = ComboAfter(Maim.CanonicalId) }]
            },
            Weapon(Tomahawk, TomahawkLevel, 150, RangedReach),
            Weapon(Overpower, OverpowerLevel, 110) with { AoeRadiusYalms = CircleRadius, ComboDurationMs = ComboMs },
            Combo(Tempest, Overpower, TempestAoeLevel, 100, 140, ComboBeastGain(Tempest, level)) with
            {
                AoeRadiusYalms = CircleRadius,
                AppliedStatuses = [ExtendTempest(30_000) with { Condition = ComboAfter(Overpower.CanonicalId) }]
            },
            Spender(SingleSpender, BeastLevel, level, level >= 54 ? FellCleaveId : 0, SingleSpenderPotency(level)),
            Spender(AreaSpender, 45, level, level >= 60 ? DecimateId : 0, AreaSpenderPotency(level)) with
            {
                AoeRadiusYalms = CircleRadius
            },
            Chaos(InnerChaos, InnerChaosLevel, InnerChaosPotency),
            Chaos(ChaoticCyclone, ChaosLevel, ChaoticCyclonePotency) with { AoeRadiusYalms = CircleRadius },
            Weapon(Rend, RendLevel, 720, RangedReach) with
            {
                AnimationLockMs = 1150,
                AoeRadiusYalms = CircleRadius, AoeSecondaryPotencyMultiplier = 0.5f,
                GuaranteedCriticalDirectHit = true, Preconditions = [OwnsStatus(RendReadyStatus)],
                ConsumedStatuses = [RendReadyStatus],
                AppliedStatuses = level >= RuinationLevel ? [SelfStatus(RuinationReadyStatus, 20_000)] : null
            },
            Weapon(Ruination, RuinationLevel, 800) with
            {
                AoeRadiusYalms = CircleRadius, AoeSecondaryPotencyMultiplier = 0.5f,
                GuaranteedCriticalDirectHit = true, Preconditions = [OwnsStatus(RuinationReadyStatus)],
                ConsumedStatuses = [RuinationReadyStatus]
            },
            BurstAction(level),
            Ability(Infuriate, 50, 60) with
            {
                Charges = 2, Preconditions = [InCombat()], GaugeEffects = [SimulatedGaugeEffect.Add(BeastField, BeastCost)],
                AppliedStatuses = level >= ChaosLevel ? [SelfStatus(NascentChaosStatus, 30_000)] : null
            },
            Ability(Wrath, WrathLevel, 1) with
            {
                Potency = 700, AoeRadiusYalms = CircleRadius, AoeSecondaryPotencyMultiplier = 0.5f,
                Preconditions = [OwnsStatus(WrathReadyStatus)], ConsumedStatuses = [WrathReadyStatus]
            },
            Ability(Upheaval, 64, 30, MeleeRange) with { Potency = UpheavalPotency(level), RecastGroup = SharedDamageRecast },
            Ability(Orogeny, 86, 30) with { Potency = OrogenyPotency, AoeRadiusYalms = CircleRadius, RecastGroup = SharedDamageRecast },
            Ability(Onslaught, 62, 30, RangedReach) with { Potency = 150, Charges = level >= 88 ? (byte)3 : (byte)2, AnimationLockMs = 800f },
            Ability(Defiance, 10, 2) with
            {
                // 模拟状态使用毫秒倒计时，永久姿态在单场模拟内留存。
                Preconditions = [LacksStatus(DefianceStatus)],
                AppliedStatuses = [SelfStatus(DefianceStatus, int.MaxValue)]
            },
            Ability(Provoke, 15, 30, ProvokeRange),
            Ability(Intuition, 56, 25, upgrade: level >= BloodwhettingLevel ? BloodwhettingId : 0) with
            {
                RecastGroup = SharedShortMitigationRecast,
                AppliedStatuses = level >= BloodwhettingLevel
                    ? [SelfStatus(BloodwhettingStatus, 8000), SelfStatus(StemTheFlowStatus, 4000), SelfStatus(StemTheTideStatus, 20_000)]
                    : [SelfStatus(RawIntuitionStatus, 6000)]
            },
            NascentFlashAction(level),
            Ability(Equilibrium, 58, 60) with { AppliedStatuses = [SelfStatus(EquilibriumStatus, 15_000)] },
            Ability(Thrill, 30, 90) with { AppliedStatuses = [SelfStatus(ThrillStatus, 10_000)] },
            Ability(Rampart, 8, 90) with { AppliedStatuses = [SelfStatus(RampartStatus, 20_000)] },
            Ability(Vengeance, 38, 120, upgrade: level >= 92 ? DamnationId : 0) with
            {
                AppliedStatuses = [SelfStatus(level >= 92 ? DamnationStatus : VengeanceStatus, 15_000)]
            },
            Ability(Holmgang, 42, 240, 6) with { AppliedStatuses = [SelfStatus(HolmgangStatus, 10_000)] },
            Ability(Shake, 68, 90) with
            {
                AppliedStatuses = [SelfStatus(ShakeStatus, 30_000), SelfStatus(ShakeOverTimeStatus, 15_000)],
                ConsumedStatuses = [ThrillStatus, VengeanceStatus, DamnationStatus, RawIntuitionStatus, BloodwhettingStatus]
            },
            Ability(Reprisal, 22, 60) with
            {
                AoeRadiusYalms = CircleRadius, AoeAppliesTargetStatuses = true,
                AppliedStatuses = [new(ReprisalStatus, level >= 98 ? 15_000 : 10_000)]
            },
            Ability(Shirk, 48, 120, ShirkRange),
            Ability(Interject, InterjectLevel, 30, MeleeRange),
            Ability(ArmsLength, 32, 120) with { AppliedStatuses = [SelfStatus(ArmsLengthStatus, 6_000)] }
        ];
        return Array.AsReadOnly(actions.Where(a => a.Level <= level).Select(a =>
            level < ReleaseLevel && a.Kind == SimulatedActionKind.Gcd
                ? a with { GuaranteedCriticalDirectHit = true, GuaranteedCriticalDirectHitStatus = BerserkStatus,
                    ConsumedStatusStack = BerserkStatus }
                : a).ToArray());
    }

    public static int SingleSpenderPotency(byte level) => level >= 94 ? 580 : level >= 54 ? 520 : 330;
    public static int AreaSpenderPotency(byte level) => level >= 60 ? 180 : 160;
    public static int UpheavalPotency(byte level) => level >= 94 ? 420 : 400;
    public const int OrogenyPotency = 150;
    public const int InnerChaosPotency = 700;
    public const int ChaoticCyclonePotency = 200;

    public static int ComboBeastGain(ActionCatalogEntry action, byte level)
    {
        if (level < BeastLevel)
            return 0;
        if (action == Maim || action == StormsEye)
            return 10;
        return action == StormsPath || action == Tempest && level >= 74 ? 20 : 0;
    }

    private static SimulatedActionSpec Combo(ActionCatalogEntry action, ActionCatalogEntry previous,
        byte level, int potency, int comboPotency, int beast)
    {
        return Weapon(action, level, potency) with
        {
            ComboFromActionId = previous.CanonicalId,
            ComboPotency = comboPotency,
            BreaksCombo = action != Maim,
            GaugeEffects = beast == 0 ? null : [SimulatedGaugeEffect.Add(BeastField, beast) with
                { Condition = ComboAfter(previous.CanonicalId) }]
        };
    }

    private static SimulatedActionSpec Spender(ActionCatalogEntry action, byte unlock, byte level, uint upgrade, int potency)
    {
        var release = level >= ReleaseLevel;
        return Weapon(action, unlock, potency, upgrade: upgrade) with
        {
            Preconditions = release ? [OwnsStatusOrGaugeAtLeast(ReleaseStatus, BeastField, BeastCost)] : [GaugeAtLeast(BeastField, BeastCost)],
            GaugeEffects = [SimulatedGaugeEffect.Add(BeastField, -BeastCost) with { Condition = LacksStatus(ReleaseStatus) }],
            ConsumedStatusStack = release ? ReleaseStatus : 0,
            ConsumedStatuses = level >= WrathLevel ? [BurgeoningFuryStatus] : null,
            GuaranteedCriticalDirectHit = release, GuaranteedCriticalDirectHitStatus = ReleaseStatus,
            AppliedStatuses = level >= WrathLevel
                ? [
                    SelfStatus(BurgeoningFuryStatus, 30_000) with { Stacks = 1, Condition = OwnsStatusWithExactStacks(ReleaseStatus, 3) },
                    SelfStatus(BurgeoningFuryStatus, 30_000) with { Stacks = 2, Condition = OwnsStatusWithExactStacks(ReleaseStatus, 2) },
                    SelfStatus(WrathReadyStatus, 30_000) with { Condition = OwnsStatusWithExactStacks(ReleaseStatus, 1) }
                  ]
                : null,
            ReducedRecastActionId = level >= InfuriateMasteryLevel ? Infuriate.CanonicalId : 0,
            RecastReductionMs = InfuriateReductionMs
        };
    }

    private static SimulatedActionSpec Chaos(ActionCatalogEntry action, byte level, int potency) =>
        Weapon(action, level, potency) with
        {
            Preconditions = [OwnsStatus(NascentChaosStatus), GaugeAtLeast(BeastField, BeastCost)],
            GaugeEffects = [SimulatedGaugeEffect.Add(BeastField, -BeastCost)],
            ConsumedStatuses = [NascentChaosStatus],
            GuaranteedCriticalDirectHit = true,
            ReducedRecastActionId = Infuriate.CanonicalId, RecastReductionMs = InfuriateReductionMs
        };

    private static SimulatedActionSpec BurstAction(byte level)
    {
        var release = level >= ReleaseLevel;
        var buff = SelfStatus(release ? ReleaseStatus : BerserkStatus, ReleaseDurationMs) with { Stacks = ReleaseStacks };
        var extend = ExtendTempest(10_000) with { RefreshOnly = true };
        SimulatedAppliedStatus[] statuses = level >= RendLevel
            ? [buff, SelfStatus(InnerStrengthStatus, ReleaseDurationMs), extend, SelfStatus(RendReadyStatus, 30_000)]
            : release
                ? [buff, SelfStatus(InnerStrengthStatus, ReleaseDurationMs), extend]
                : level >= TempestAoeLevel
                    ? [buff, extend]
                    : [buff];
        return Ability(Burst, 6, 60, upgrade: release ? InnerReleaseId : 0) with
        {
            Preconditions = [LacksStatus(WrathReadyStatus)],
            AppliedStatuses = statuses
        };
    }

    private static SimulatedActionSpec NascentFlashAction(byte level) => Ability(NascentFlash, NascentFlashLevel, 25, NascentFlashRange) with
    {
        RecastGroup = SharedShortMitigationRecast,
        AppliedStatuses = level >= BloodwhettingLevel
            ? [SelfStatus(NascentFlashStatus, 8000), new(NascentGlintStatus, 8000), new(StemTheFlowStatus, 4000), new(StemTheTideStatus, 20_000)]
            : [SelfStatus(NascentFlashStatus, 6000), new(NascentGlintStatus, 6000)]
    };

    private static SimulatedActionSpec Weapon(ActionCatalogEntry action, byte level, int potency,
        float range = MeleeRange, uint upgrade = 0) =>
        SimulatedActionSpec.Gcd(upgrade == 0 ? action.CanonicalId : upgrade, canonicalId: upgrade == 0 ? 0 : action.CanonicalId,
            rangeYalms: action.TargetCompatibility == ActionTargetCompatibility.Self ? 0 : range) with
        {
            Level = level, Potency = potency, AoeFromSelf = action.TargetCompatibility == ActionTargetCompatibility.Self
        };

    private static SimulatedActionSpec Ability(ActionCatalogEntry action, byte level, int seconds, float range = 0, uint upgrade = 0) =>
        SimulatedActionSpec.Ogcd(upgrade == 0 ? action.CanonicalId : upgrade, canonicalId: upgrade == 0 ? 0 : action.CanonicalId,
            recastMs: seconds * 1000, rangeYalms: range) with
        {
            Level = level, AoeFromSelf = action.TargetCompatibility == ActionTargetCompatibility.Self
        };

    private static SimulatedAppliedStatus SelfStatus(uint id, long duration) => new(id, duration, Side: SimulatedStatusSide.Self);

    private static SimulatedAppliedStatus ExtendTempest(long duration) =>
        SelfStatus(TempestStatus, duration) with { MaximumExtendedDurationMs = 60_000 };
}
