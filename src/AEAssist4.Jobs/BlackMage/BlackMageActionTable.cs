using System.Threading;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.BlackMage.BlackMageActions;
using static AEAssist4.Jobs.BlackMage.BlackMageJobFacts;

namespace AEAssist4.Jobs.BlackMage;

/// <summary>国服 7.58 黑魔法师 1–100 级动作规格表：涵盖威力、复唱、咏唱、充能与状态施加。</summary>
public static class BlackMageActionTable
{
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
        var manafontRecast = level >= EnhancedManafontLevel ? 100_000 : 120_000;
        var swiftRecast = level >= SwiftcastUpgradeLevel ? 40_000 : 60_000;
        var addleDuration = level >= EnhancedAddleLevel ? 15_000 : 10_000;
        var foulCast = level >= XenoglossyLevel ? 0 : 2000;
        var despairCast = level >= FlareStarLevel ? 0 : 2000;

        SimulatedActionSpec[] actions =
        [
            Spell(Blizzard, BlizzardLevel, 180, castMs: 2000),
            Spell(Fire, FireLevel, 180, castMs: 2000),
            Ability(Transpose, TransposeLevel, 5000, group: 2),
            DotSpell(Thunder, ThunderLevel, 100, ThunderStatus, 45, ThunderDurationMs),
            Ability(Addle, AddleLevel, 90_000, group: 47) with { AppliedStatuses = [new(AddleStatus, addleDuration)] },
            AreaSpell(BlizzardII, BlizzardIILevel, 80, castMs: 3000),
            Ability(LucidDreaming, LucidDreamingLevel, 60_000, group: 45) with
            {
                AppliedStatuses = [SelfStatus(LucidDreamingStatus, LucidDurationMs) with { MpPerTick = level < BlizzardIIILevel ? 550u : 0u }]
            },
            Spell(Scathe, ScatheLevel, 100, castMs: 0, mp: ScatheMpCost),
            AreaSpell(FireII, FireIILevel, 80, castMs: 3000),
            Ability(Swiftcast, SwiftcastLevel, swiftRecast, group: 44) with
            {
                AppliedStatuses = [SelfStatus(SwiftcastStatus, SwiftcastDurationMs)]
            },
            AreaDotSpell(ThunderII, ThunderIILevel, 60, ThunderIIStatus, 30, ThunderIIDurationMs),
            Ability(Manaward, ManawardLevel, 120_000, group: 22) with
            {
                AppliedStatuses = [SelfStatus(ManawardStatus, ManawardDurationMs)]
            },
            Ability(Manafont, ManafontLevel, manafontRecast, group: 24),
            Spell(FireIII, FireIIILevel, 290, castMs: 3500),
            Spell(BlizzardIII, BlizzardIIILevel, 290, castMs: 3500),
            Spell(UmbralSoul, UmbralSoulLevel, 0, castMs: 0, rangeYalms: 0),
            AreaSpell(Freeze, FreezeLevel, 120, castMs: 2000),
            Ability(Surecast, SurecastLevel, 120_000, group: 49) with
            {
                AppliedStatuses = [SelfStatus(SurecastStatus, SurecastDurationMs)]
            },
            DotSpell(ThunderIII, ThunderIIILevel, 120, ThunderIIIStatus, 50, ThunderIIIDurationMs),
            Ability(AetherialManipulation, AetherialManipulationLevel, 10_000, group: 3) with { AnimationLockMs = 800f },
            AreaSpell(Flare, FlareLevel, 240, castMs: 2000, mp: FlareMinMp, secondary: FlareSecondaryMultiplier),
            Ability(LeyLines, LeyLinesLevel, 120_000, charges: 2, group: 20) with
            {
                AppliedStatuses =
                [
                    SelfStatus(LeyLinesStatus, LeyLinesDurationMs),
                    SelfStatus(CircleOfPowerStatus, LeyLinesDurationMs)
                ]
            },
            Spell(BlizzardIV, BlizzardIVLevel, 300, castMs: 2000),
            Spell(FireIV, FireIVLevel, 300, castMs: 2000),
            Ability(BetweenTheLines, BetweenTheLinesLevel, 3000, group: 1) with { AnimationLockMs = 800f },
            AreaDotSpell(ThunderIV, ThunderIVLevel, 80, ThunderIVStatus, 35, ThunderIVDurationMs),
            Ability(Triplecast, TriplecastLevel, 60_000, charges: 2, group: 19) with
            {
                AppliedStatuses = [SelfStatus(TriplecastStatus, TriplecastDurationMs, stacks: 3)]
            },
            AreaSpell(Foul, FoulLevel, 600, castMs: foulCast, secondary: FoulSecondaryMultiplier),
            Spell(Despair, DespairLevel, 350, castMs: despairCast, mp: DespairMinMp),
            Spell(Xenoglossy, XenoglossyLevel, 890, castMs: 0),
            AreaSpell(HighFireII, HighFireIILevel, 100, castMs: 3000),
            AreaSpell(HighBlizzardII, HighBlizzardIILevel, 100, castMs: 3000),
            Ability(Amplifier, AmplifierLevel, 120_000, group: 21),
            Spell(Paradox, ParadoxLevel, 540, castMs: 0),
            DotSpell(HighThunder, HighThunderLevel, 150, HighThunderStatus, 60, HighThunderDurationMs),
            AreaDotSpell(HighThunderII, HighThunderIILevel, 100, HighThunderIIStatus, 40, HighThunderIIDurationMs),
            Ability(Retrace, RetraceLevel, 40_000, group: 9),
            AreaSpell(FlareStar, FlareStarLevel, 500, castMs: 2000, secondary: FlareStarSecondaryMultiplier)
        ];

        return Array.AsReadOnly(actions.Where(action => action.Level <= level).ToArray());
    }

    private static SimulatedActionSpec Spell(ActionCatalogEntry entry, byte level, float potency, long castMs,
        uint mp = 0, float rangeYalms = AttackRange) =>
        SimulatedActionSpec.Gcd(entry.CanonicalId, recastMs: NormalRecastMs,
            rangeYalms: entry.TargetCompatibility == ActionTargetCompatibility.Self ? 0 : rangeYalms,
            castMs: castMs) with
        {
            Level = level,
            Potency = potency,
            ResourceCost = mp,
            UsesSpellSpeed = true
        };

    private static SimulatedActionSpec AreaSpell(ActionCatalogEntry entry, byte level, float potency, long castMs,
        uint mp = 0, float secondary = 1f) =>
        Spell(entry, level, potency, castMs, mp) with
        {
            AoeRadiusYalms = SplashRadius,
            AoeSecondaryPotencyMultiplier = secondary
        };

    private static SimulatedActionSpec DotSpell(ActionCatalogEntry entry, byte level, float potency,
        uint dotStatusId, float dotPotency, long dotDurationMs) =>
        Spell(entry, level, potency, castMs: 0) with
        {
            Preconditions = [SimulatedActionCondition.OwnsStatus(ThunderheadStatus)],
            ConsumedStatuses = [ThunderheadStatus],
            AppliedStatuses = [new(dotStatusId, dotDurationMs, Potency: dotPotency)]
        };

    private static SimulatedActionSpec AreaDotSpell(ActionCatalogEntry entry, byte level, float potency,
        uint dotStatusId, float dotPotency, long dotDurationMs) =>
        AreaSpell(entry, level, potency, castMs: 0) with
        {
            AoeAppliesTargetStatuses = true,
            Preconditions = [SimulatedActionCondition.OwnsStatus(ThunderheadStatus)],
            ConsumedStatuses = [ThunderheadStatus],
            AppliedStatuses = [new(dotStatusId, dotDurationMs, Potency: dotPotency)]
        };

    private static SimulatedActionSpec Ability(ActionCatalogEntry entry, byte level, int recastMs,
        byte charges = 1, ushort? group = null) =>
        SimulatedActionSpec.Ogcd(entry.CanonicalId, recastMs: recastMs,
            rangeYalms: entry.TargetCompatibility == ActionTargetCompatibility.Self ? 0 : AttackRange) with
        {
            Level = level,
            Charges = charges,
            RecastGroup = group
        };

    private static SimulatedAppliedStatus SelfStatus(uint id, long durationMs, byte stacks = 1) =>
        new(id, durationMs, Stacks: stacks, Side: SimulatedStatusSide.Self);
}
