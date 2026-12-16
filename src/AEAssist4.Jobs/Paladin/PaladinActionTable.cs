using System.Threading;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Paladin.PaladinActions;
using static AEAssist4.Jobs.Paladin.PaladinJobFacts;
using static AEAssist4.Jobs.SimulatedActionCondition;

namespace AEAssist4.Jobs.Paladin;

/// <summary>国服 7.58 骑士 PvE 动作、有效等级和模拟结算效果。</summary>
public static class PaladinActionTable
{
    private const long ComboMs = 30_000;
    private const float SplashFalloffMultiplier = 0.4f;
    private const ushort SwordRecastGroup = 8;
    private const ushort SharedRequiescatGroup = 12;
    private const ushort SharedSheltronGroup = 3;
    private const ushort SharedSentinelGroup = 20;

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
        var fastBladePotency = level >= 94 ? 220 : level >= 84 ? 200 : 150;
        var riotBasePotency = level >= 94 ? 170 : level >= 84 ? 140 : 100;
        var riotComboPotency = level >= 94 ? 330 : level >= 84 ? 300 : 260;
        var finisherBase = level >= 94 ? 200 : level >= 84 ? 140 : 100;
        var finisherCombo = level >= 94 ? 460 : level >= 84 ? 400 : level >= RoyalAuthorityLevel ? 360 : 330;

        SimulatedActionSpec[] actions =
        [
            Weapon(FastBlade, 1, fastBladePotency) with { ComboDurationMs = ComboMs },
            Weapon(RiotBlade, RiotBladeLevel, riotBasePotency) with
            {
                ComboFromActionId = FastBlade.CanonicalId,
                ComboPotency = riotComboPotency,
                ComboDurationMs = ComboMs
            },
            RoyalOrHalone(level, finisherBase, finisherCombo),
            Weapon(ShieldLob, ShieldLobLevel, 100, RangedReach),
            Weapon(ShieldBash, ShieldBashLevel, 100),
            Weapon(TotalEclipse, TotalEclipseLevel, 120) with
            {
                AoeRadiusYalms = CircleRadius,
                ComboDurationMs = ComboMs
            },
            ProminenceAction(level),
            Weapon(GoringBlade, GoringBladeLevel, 700) with
            {
                Preconditions = [OwnsStatus(GoringBladeReadyStatus)],
                ConsumedStatuses = [GoringBladeReadyStatus]
            },
            Weapon(Atonement, AtonementLevel, AtonementPotency(level)) with
            {
                Preconditions = [OwnsStatus(AtonementReadyStatus)],
                ConsumedStatuses = [AtonementReadyStatus],
                AppliedStatuses = [SelfStatus(SupplicationReadyStatus, ReadyProcDurationMs)]
            },
            Weapon(Supplication, AtonementLevel, SupplicationPotency(level)) with
            {
                Preconditions = [OwnsStatus(SupplicationReadyStatus)],
                ConsumedStatuses = [SupplicationReadyStatus],
                AppliedStatuses = [SelfStatus(SepulchreReadyStatus, ReadyProcDurationMs)]
            },
            Weapon(Sepulchre, AtonementLevel, SepulchrePotency(level)) with
            {
                Preconditions = [OwnsStatus(SepulchreReadyStatus)],
                ConsumedStatuses = [SepulchreReadyStatus]
            },
            Spell(HolySpirit, HolySpiritLevel, HolySpiritBasePotency(level), SpellRange, castMs: 1500),
            Spell(HolyCircle, HolyCircleLevel, HolyCircleBasePotency, 0, castMs: 1500) with
            {
                AoeRadiusYalms = CircleRadius
            },
            Spell(Confiteor, ConfiteorLevel, ConfiteorBasePotency(level), SpellRange) with
            {
                AoeRadiusYalms = CircleRadius,
                AoeSecondaryPotencyMultiplier = SplashFalloffMultiplier,
                Preconditions = [OwnsStatus(ConfiteorReadyStatus)],
                ConsumedStatuses = [ConfiteorReadyStatus],
                ComboDurationMs = level >= BladeComboLevel ? ComboMs : 0
            },
            Spell(BladeOfFaith, BladeComboLevel, BladeOfFaithBasePotency(level), SpellRange) with
            {
                AoeRadiusYalms = CircleRadius,
                AoeSecondaryPotencyMultiplier = SplashFalloffMultiplier,
                Preconditions = [ComboAfter(Confiteor.CanonicalId)],
                ComboDurationMs = ComboMs
            },
            Spell(BladeOfTruth, BladeComboLevel, BladeOfTruthBasePotency(level), SpellRange) with
            {
                AoeRadiusYalms = CircleRadius,
                AoeSecondaryPotencyMultiplier = SplashFalloffMultiplier,
                Preconditions = [ComboAfter(BladeOfFaith.CanonicalId)],
                ComboDurationMs = ComboMs
            },
            Spell(BladeOfValor, BladeComboLevel, BladeOfValorBasePotency(level), SpellRange) with
            {
                AoeRadiusYalms = CircleRadius,
                AoeSecondaryPotencyMultiplier = SplashFalloffMultiplier,
                Preconditions = [ComboAfter(BladeOfTruth.CanonicalId)],
                BreaksCombo = true,
                AppliedStatuses = level >= BladeOfHonorLevel ? [SelfStatus(BladeOfHonorReadyStatus, ReadyProcDurationMs)] : null
            },
            SimulatedActionSpec.Gcd(Clemency.CanonicalId, rangeYalms: ClemencyRange, castMs: 1500) with
            {
                Level = ClemencyLevel,
                ResourceCost = level >= DivineMagicMasteryLevel ? 2000u : 4000u
            },
            Ability(FightOrFlight, FightOrFlightLevel, 60) with
            {
                AppliedStatuses = level >= GoringBladeLevel
                    ? [SelfStatus(FightOrFlightStatus, FightOrFlightDurationMs), SelfStatus(GoringBladeReadyStatus, ReadyProcDurationMs)]
                    : [SelfStatus(FightOrFlightStatus, FightOrFlightDurationMs)]
            },
            RequiescatOrImperator(level),
            Ability(BladeOfHonor, BladeOfHonorLevel, 1, SpellRange) with
            {
                Potency = BladeOfHonorPotency,
                AoeRadiusYalms = CircleRadius,
                AoeSecondaryPotencyMultiplier = SplashFalloffMultiplier,
                Preconditions = [OwnsStatus(BladeOfHonorReadyStatus)],
                ConsumedStatuses = [BladeOfHonorReadyStatus]
            },
            Ability(CircleOfScorn, CircleOfScornLevel, 30) with
            {
                Potency = CircleOfScornPotency,
                AoeRadiusYalms = CircleRadius,
                AoeAppliesTargetStatuses = true,
                AppliedStatuses = [new(CircleOfScornDotStatus, CircleOfScornDotDurationMs, Potency: CircleOfScornDotPotency)]
            },
            SpiritsOrExpiacion(level),
            Ability(Intervene, InterveneLevel, 30, RangedReach) with
            {
                Potency = IntervenePotency,
                Charges = 2,
                AnimationLockMs = 800f
            },
            Ability(IronWill, IronWillLevel, 2) with
            {
                // 模拟状态使用毫秒倒计时，永久姿态在单场模拟内留存。
                Preconditions = [LacksStatus(IronWillStatus)],
                AppliedStatuses = [SelfStatus(IronWillStatus, int.MaxValue)]
            },
            SheltronAction(level),
            SentinelAction(level),
            Ability(HallowedGround, HallowedGroundLevel, 420) with
            {
                AppliedStatuses = [SelfStatus(HallowedGroundStatus, 10_000)]
            },
            Ability(Bulwark, BulwarkLevel, 90) with
            {
                AppliedStatuses = [SelfStatus(BulwarkStatus, 10_000)]
            },
            Ability(DivineVeil, DivineVeilLevel, 90) with
            {
                AoeRadiusYalms = DivineVeilRadius,
                AppliedStatuses = [SelfStatus(DivineVeilStatus, 30_000)]
            },
            Ability(PassageOfArms, PassageOfArmsLevel, 120) with
            {
                AppliedStatuses = [SelfStatus(PassageOfArmsStatus, 18_000)]
            },
            InterventionAction(level),
            Ability(Cover, CoverLevel, 120, CoverRange) with
            {
                AppliedStatuses = [SelfStatus(CoverStatus, 12_000), new(CoveredStatus, 12_000)]
            },
            Ability(Rampart, RampartLevel, 90) with
            {
                AppliedStatuses = [SelfStatus(RampartStatus, 20_000)]
            },
            Ability(Provoke, ProvokeLevel, 30, ProvokeRange),
            Ability(Reprisal, ReprisalLevel, 60) with
            {
                AoeRadiusYalms = CircleRadius,
                AoeAppliesTargetStatuses = true,
                AppliedStatuses = [new(ReprisalStatus, level >= EnhancedReprisalLevel ? 15_000 : 10_000)]
            },
            Ability(Shirk, ShirkLevel, 120, ShirkRange),
            Ability(Interject, InterjectLevel, 30, MeleeRange),
            Ability(LowBlow, LowBlowLevel, 25, MeleeRange),
            Ability(ArmsLength, ArmsLengthLevel, 120) with
            {
                AppliedStatuses = [SelfStatus(ArmsLengthStatus, 6_000)]
            }
        ];

        return Array.AsReadOnly(actions.Where(a => a.Level <= level).ToArray());
    }

    public static int AtonementPotency(byte level) => level >= 94 ? 460 : level >= 84 ? 400 : 360;
    public static int SupplicationPotency(byte level) => level >= 94 ? 500 : level >= 84 ? 420 : 380;
    public static int SepulchrePotency(byte level) => level >= 94 ? 540 : level >= 84 ? 440 : 400;
    public static int HolySpiritBasePotency(byte level) => level >= 94 ? 400 : level >= 84 ? 350 : 300;
    public static int HolySpiritDivineMightPotency(byte level) => level >= 94 ? 500 : level >= 84 ? 450 : 400;
    public static int HolySpiritRequiescatPotency(byte level) => level >= 94 ? 700 : level >= 84 ? 650 : 600;
    public const int HolyCircleBasePotency = 100;
    public const int HolyCircleDivineMightPotency = 250;
    public const int HolyCircleRequiescatPotency = 350;
    public static int ConfiteorBasePotency(byte level) => level >= 94 ? 500 : 420;
    public static int ConfiteorRequiescatPotency(byte level) => level >= 94 ? 1000 : 920;
    public static int BladeOfFaithBasePotency(byte level) => level >= 94 ? 260 : 220;
    public static int BladeOfFaithRequiescatPotency(byte level) => level >= 94 ? 760 : 720;
    public static int BladeOfTruthBasePotency(byte level) => level >= 94 ? 380 : 320;
    public static int BladeOfTruthRequiescatPotency(byte level) => level >= 94 ? 880 : 820;
    public static int BladeOfValorBasePotency(byte level) => level >= 94 ? 500 : 420;
    public static int BladeOfValorRequiescatPotency(byte level) => level >= 94 ? 1000 : 920;
    public const int BladeOfHonorPotency = 1000;
    public const int CircleOfScornPotency = 140;
    public const int CircleOfScornDotPotency = 30;
    public static int SpiritsOrExpiacionPotency(byte level) => level >= ExpiacionLevel ? 450 : 270;
    public const int IntervenePotency = 150;

    private static SimulatedActionSpec RoyalOrHalone(byte level, int basePotency, int comboPotency)
    {
        var royal = level >= RoyalAuthorityLevel;
        SimulatedAppliedStatus[]? statuses = level >= AtonementLevel
            ?
            [
                SelfStatus(DivineMightStatus, ReadyProcDurationMs) with { Condition = ComboAfter(RiotBlade.CanonicalId) },
                SelfStatus(AtonementReadyStatus, ReadyProcDurationMs) with { Condition = ComboAfter(RiotBlade.CanonicalId) }
            ]
            : level >= DivineMagicMasteryLevel
                ? [SelfStatus(DivineMightStatus, ReadyProcDurationMs) with { Condition = ComboAfter(RiotBlade.CanonicalId) }]
                : null;

        return Weapon(RageOfHalone, royal ? RoyalAuthorityLevel : RageOfHaloneLevel, basePotency,
            upgrade: royal ? RoyalAuthorityId : 0) with
        {
            ComboFromActionId = RiotBlade.CanonicalId,
            ComboPotency = comboPotency,
            BreaksCombo = true,
            AppliedStatuses = statuses
        };
    }

    private static SimulatedActionSpec ProminenceAction(byte level) =>
        Weapon(Prominence, ProminenceLevel, 100) with
        {
            ComboFromActionId = TotalEclipse.CanonicalId,
            ComboPotency = 220,
            // 仅保留 1ms 以便 ApplyAfterAction 确认连击命中，同时在下一帧自动失效。
            ComboDurationMs = 1,
            AoeRadiusYalms = CircleRadius,
            AppliedStatuses = level >= HolyCircleLevel
                ? [SelfStatus(DivineMightStatus, ReadyProcDurationMs) with { Condition = ComboAfter(TotalEclipse.CanonicalId) }]
                : null
        };

    private static SimulatedActionSpec RequiescatOrImperator(byte level)
    {
        var imperator = level >= ImperatorLevel;
        var reqBuff = SelfStatus(RequiescatStatus, RequiescatDurationMs) with { Stacks = RequiescatStacks };
        SimulatedAppliedStatus[] statuses = level >= ConfiteorLevel
            ? [reqBuff, SelfStatus(ConfiteorReadyStatus, ReadyProcDurationMs)]
            : [reqBuff];

        return Ability(Requiescat, imperator ? ImperatorLevel : RequiescatLevel, 60,
            imperator ? SpellRange : MeleeRange, upgrade: imperator ? ImperatorId : 0) with
        {
            RecastGroup = SharedRequiescatGroup,
            Potency = imperator ? 580 : 320,
            AoeRadiusYalms = imperator ? CircleRadius : 0,
            AoeSecondaryPotencyMultiplier = imperator ? SplashFalloffMultiplier : 1f,
            AppliedStatuses = statuses
        };
    }

    private static SimulatedActionSpec SpiritsOrExpiacion(byte level)
    {
        var expiacion = level >= ExpiacionLevel;
        return Ability(SpiritsWithin, expiacion ? ExpiacionLevel : SpiritsWithinLevel, 30, MeleeRange,
            upgrade: expiacion ? ExpiacionId : 0) with
        {
            RecastGroup = SwordRecastGroup,
            Potency = expiacion ? 450 : 270,
            AoeRadiusYalms = expiacion ? CircleRadius : 0,
            AoeSecondaryPotencyMultiplier = expiacion ? SplashFalloffMultiplier : 1f
        };
    }

    private static SimulatedActionSpec SheltronAction(byte level)
    {
        var holy = level >= HolySheltronLevel;
        SimulatedAppliedStatus[] statuses = holy
            ? [SelfStatus(HolySheltronStatus, 8000), SelfStatus(KnightsResolveStatus, 4000), SelfStatus(KnightsBenedictionStatus, 12_000)]
            : [SelfStatus(SheltronStatus, level >= EnhancedSheltronLevel ? 6000 : 4000)];

        return Ability(Sheltron, holy ? HolySheltronLevel : SheltronLevel, 5,
            upgrade: holy ? HolySheltronId : 0) with
        {
            RecastGroup = SharedSheltronGroup,
            AppliedStatuses = statuses
        };
    }

    private static SimulatedActionSpec SentinelAction(byte level)
    {
        var guardian = level >= GuardianLevel;
        SimulatedAppliedStatus[] statuses = guardian
            ? [SelfStatus(GuardianStatus, 15_000), SelfStatus(GuardianBarrierStatus, 15_000)]
            : [SelfStatus(SentinelStatus, 15_000)];

        return Ability(Sentinel, guardian ? GuardianLevel : SentinelLevel, 120,
            upgrade: guardian ? GuardianId : 0) with
        {
            RecastGroup = SharedSentinelGroup,
            AppliedStatuses = statuses
        };
    }

    private static SimulatedActionSpec InterventionAction(byte level) =>
        Ability(Intervention, InterventionLevel, 10, InterventionRange) with
        {
            AppliedStatuses = level >= HolySheltronLevel
                ? [new(InterventionStatus, 8000), new(KnightsResolveStatus, 4000), new(KnightsBenedictionStatus, 12_000)]
                : [new(InterventionStatus, 6000)]
        };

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

    private static SimulatedActionSpec Spell(ActionCatalogEntry action, byte level, int potency, float range,
        long castMs = 0) =>
        SimulatedActionSpec.Gcd(action.CanonicalId,
            rangeYalms: action.TargetCompatibility == ActionTargetCompatibility.Self ? 0 : range,
            castMs: castMs) with
        {
            Level = level,
            Potency = potency,
            ResourceCost = SpellMpCost,
            AoeFromSelf = action.TargetCompatibility == ActionTargetCompatibility.Self
        };

    private static SimulatedActionSpec Ability(ActionCatalogEntry action, byte level, int seconds,
        float range = 0, uint upgrade = 0) =>
        SimulatedActionSpec.Ogcd(upgrade == 0 ? action.CanonicalId : upgrade,
            canonicalId: upgrade == 0 ? 0 : action.CanonicalId,
            recastMs: seconds * 1000,
            rangeYalms: range) with
        {
            Level = level,
            AoeFromSelf = action.TargetCompatibility == ActionTargetCompatibility.Self
        };

    private static SimulatedAppliedStatus SelfStatus(uint id, long duration) =>
        new(id, duration, Side: SimulatedStatusSide.Self);
}
