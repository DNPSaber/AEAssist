using System.Threading;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Astrologian.AstrologianActions;
using static AEAssist4.Jobs.Astrologian.AstrologianJobFacts;
using static AEAssist4.Jobs.SimulatedActionCondition;
using static AEAssist4.Jobs.SimulatedActionSpec;

namespace AEAssist4.Jobs.Astrologian;

/// <summary>国服 7.58 占星术士等级同步动作表、复唱、直伤、DoT 与状态效果。</summary>
public static class AstrologianActionTable
{
    private static readonly IReadOnlyList<SimulatedActionSpec>?[] ByLevelCache = new IReadOnlyList<SimulatedActionSpec>?[101];

    private static readonly SimulatedActionSpec[] Rows =
    [
        // 凶星 -> 灾星 -> 祸星 -> 煞星 -> 落陷凶星
        Spell(Filler, 1, 400, SpellCastMs) with { Potency = 150, ReplacementInto = MaleficIIId, ReplacementMinLevel = 54 },
        Spell(Filler, 54, 400, SpellCastMs, MaleficIIId) with { Potency = 160, ReplacementInto = MaleficIIIId, ReplacementMinLevel = 64 },
        Spell(Filler, 64, 400, SpellCastMs, MaleficIIIId) with { Potency = 190, ReplacementInto = MaleficIVId, ReplacementMinLevel = 72 },
        Spell(Filler, 72, 400, SpellCastMs, MaleficIVId) with { Potency = 230, ReplacementInto = FallMaleficId, ReplacementMinLevel = 82 },
        Spell(Filler, 82, 400, SpellCastMs, FallMaleficId) with { Potency = 250 },

        // 烧灼 -> 炽灼 -> 焚灼
        Spell(Dot, 4, 400) with { Potency = 0, AppliedStatuses = DoT(CombustStatus, 50), ReplacementInto = CombustIIId, ReplacementMinLevel = 46 },
        Spell(Dot, 46, 400, id: CombustIIId) with { Potency = 0, AppliedStatuses = DoT(CombustIIStatus, 60), ReplacementInto = CombustIIIId, ReplacementMinLevel = 72 },
        Spell(Dot, 72, 400, id: CombustIIIId) with { Potency = 0, AppliedStatuses = DoT(CombustIIIStatus, 55) },

        // 重力 -> 中重力
        Spell(Gravity, 45, 400, SpellCastMs) with { Potency = 120, AoeRadiusYalms = GravityRadius, ReplacementInto = GravityIIId, ReplacementMinLevel = 82 },
        Spell(Gravity, 82, 400, SpellCastMs, GravityIIId) with { Potency = 130, AoeRadiusYalms = GravityRadius },

        // 治疗与复活 GCD
        Spell(Benefic, 2, 400, SpellCastMs),
        Spell(BeneficII, 26, 700, SpellCastMs),
        Spell(AspectedBenefic, 34, 400) with { AppliedStatuses = [new(AspectedBeneficStatus, AspectedHotDurationMs)] },
        Spell(Helios, 10, 700, SpellCastMs),
        Spell(AspectedHelios, 40, 800, SpellCastMs) with
        {
            AppliedStatuses = [SelfStatus(AspectedHeliosStatus, AspectedHotDurationMs)],
            ReplacementInto = HeliosConjunctionId,
            ReplacementMinLevel = HeliosConjunctionLevel
        },
        Spell(AspectedHelios, HeliosConjunctionLevel, 800, SpellCastMs, HeliosConjunctionId) with
        {
            AppliedStatuses = [SelfStatus(HeliosConjunctionStatus, AspectedHotDurationMs)]
        },
        Spell(Macrocosmos, 90, 600) with
        {
            RecastMs = 180_000,
            RecastGroup = 23,
            UsesAdditionalGlobalCooldown = true,
            UsesSpellSpeed = false,
            Potency = 250,
            AoeRadiusYalms = MacrocosmosRadius,
            AoeSecondaryPotencyMultiplier = 0.6f,
            AoeFromSelf = true,
            AppliedStatuses = [SelfStatus(MacrocosmosStatus, MacrocosmosDurationMs)]
        },
        Gcd(AscendId, rangeYalms: HealRange, castMs: RaiseCastMs) with
        {
            Level = 12,
            ResourceCost = 2400,
            UsesSpellSpeed = true,
            InstantCastStatus = SwiftcastStatus,
            RequiresDeadPlayer = true,
            AppliedStatuses = [new(RaisePendingStatus, 60_000)]
        },
        Spell(Esuna, 10, 400) with { DispelsTargetStatus = true },

        // 占卜 / 神谕 / 光速 / 抽卡 / 出卡 / 小奥秘卡
        Ability(Lightspeed, 6, 90_000) with
        {
            Charges = 2,
            AppliedStatuses = [SelfStatus(LightspeedStatus, LightspeedDurationMs)]
        },
        Ability(Divination, 50, 120_000) with
        {
            AppliedStatuses = [SelfStatus(DivinationStatus, DivinationDurationMs)]
        },
        Ability(Oracle, OracleLevel, 1000) with
        {
            Potency = 860,
            AoeRadiusYalms = OracleRadius,
            AoeSecondaryPotencyMultiplier = 0.5f,
            Preconditions = [OwnsStatus(DiviningStatus)],
            ConsumedStatuses = [DiviningStatus]
        },
        Ability(AstralDraw, DrawLevel, 55_000) with
        {
            RecastGroup = 17,
            RestoreMpPercent = 20
        },
        Ogcd(UmbralDrawId, recastMs: 55_000, rangeYalms: 0) with
        {
            Level = DrawLevel,
            RecastGroup = 17,
            RestoreMpPercent = 20
        },
        Ability(PlayI, DrawLevel, 1000) with { RecastGroup = 2 },
        Ogcd(TheBalanceId, recastMs: 1000, rangeYalms: HealRange) with
        {
            Level = DrawLevel,
            RecastGroup = 2,
            AppliedStatuses = [new(BalanceStatus, CardDurationMs)]
        },
        Ogcd(TheSpearId, recastMs: 1000, rangeYalms: HealRange) with
        {
            Level = DrawLevel,
            RecastGroup = 2,
            AppliedStatuses = [new(SpearStatus, CardDurationMs)]
        },
        Ability(PlayII, DrawLevel, 1000) with { RecastGroup = 3 },
        Ogcd(TheArrowId, recastMs: 1000, rangeYalms: HealRange) with
        {
            Level = DrawLevel,
            RecastGroup = 3,
            AppliedStatuses = [new(ArrowStatus, CardDurationMs)]
        },
        Ogcd(TheBoleId, recastMs: 1000, rangeYalms: HealRange) with
        {
            Level = DrawLevel,
            RecastGroup = 3,
            AppliedStatuses = [new(BoleStatus, CardDurationMs)]
        },
        Ability(PlayIII, DrawLevel, 1000) with { RecastGroup = 4 },
        Ogcd(TheSpireId, recastMs: 1000, rangeYalms: HealRange) with
        {
            Level = DrawLevel,
            RecastGroup = 4,
            AppliedStatuses = [new(SpireStatus, SpireDurationMs)]
        },
        Ogcd(TheEwerId, recastMs: 1000, rangeYalms: HealRange) with
        {
            Level = DrawLevel,
            RecastGroup = 4,
            AppliedStatuses = [new(EwerStatus, CardDurationMs)]
        },
        Ability(MinorArcana, MinorArcanaLevel, 1000) with
        {
            RecastGroup = 7,
            Potency = 400,
            AoeRadiusYalms = MinorArcanaRadius,
            AoeFromSelf = true
        },
        Ogcd(LordOfCrownsId, recastMs: 1000, rangeYalms: 0) with
        {
            Level = MinorArcanaLevel,
            RecastGroup = 7,
            Potency = 400,
            AoeRadiusYalms = MinorArcanaRadius,
            AoeFromSelf = true
        },
        Ogcd(LadyOfCrownsId, recastMs: 1000, rangeYalms: 0) with
        {
            Level = MinorArcanaLevel,
            RecastGroup = 7
        },

        // 治疗与减伤能力技
        Ability(EssentialDignity, 15, 40_000),
        Ability(Synastry, 50, 120_000) with
        {
            AppliedStatuses = [SelfStatus(SynastryStatus, SynastryDurationMs), new(SynastryTargetStatus, SynastryDurationMs)]
        },
        Ability(CollectiveUnconscious, 58, 60_000) with
        {
            AppliedStatuses =
            [
                SelfStatus(CollectiveUnconsciousStatus, CollectiveUnconsciousDurationMs),
                SelfStatus(CollectiveUnconsciousMitStatus, CollectiveUnconsciousMitDurationMs),
                SelfStatus(WheelOfFortuneStatus, WheelOfFortuneDurationMs)
            ]
        },
        Ability(CelestialOpposition, 60, 60_000) with
        {
            AppliedStatuses = [SelfStatus(CelestialOppositionStatus, CelestialOppositionDurationMs)]
        },
        Ability(EarthlyStar, 62, 60_000) with
        {
            AppliedStatuses = [SelfStatus(EarthlyDominanceStatus, EarthlyStarTotalDurationMs)]
        },
        Ability(StellarDetonation, 62, 1000) with
        {
            Potency = 205,
            AoeRadiusYalms = EarthlyStarRadius,
            AoeFromSelf = true,
            Preconditions = [OwnsAnyStatus(EarthlyDominanceStatus, GiantDominanceStatus)],
            ConsumedStatuses = [EarthlyDominanceStatus, GiantDominanceStatus]
        },
        Ability(CelestialIntersection, 74, 30_000) with
        {
            AppliedStatuses = [new(CelestialIntersectionStatus, CelestialIntersectionDurationMs)]
        },
        Ability(Horoscope, 76, 60_000) with
        {
            AppliedStatuses = [SelfStatus(HoroscopeStatus, HoroscopeDurationMs)]
        },
        Ogcd(HoroscopeDetonateId, recastMs: 1000, rangeYalms: 0) with
        {
            Level = 76,
            Preconditions = [OwnsAnyStatus(HoroscopeStatus, HoroscopeHeliosStatus)],
            ConsumedStatuses = [HoroscopeStatus, HoroscopeHeliosStatus]
        },
        Ability(NeutralSect, 80, 120_000) with
        {
            AppliedStatuses = [SelfStatus(NeutralSectStatus, NeutralSectDurationMs)]
        },
        Ability(Exaltation, 86, 60_000) with
        {
            AppliedStatuses = [new(ExaltationStatus, ExaltationDurationMs)]
        },
        Ability(Microcosmos, 90, 1000) with
        {
            Preconditions = [OwnsStatus(MacrocosmosStatus)],
            ConsumedStatuses = [MacrocosmosStatus]
        },
        Ability(SunSign, SunSignLevel, 1000) with
        {
            Preconditions = [OwnsStatus(SuntouchedStatus)],
            ConsumedStatuses = [SuntouchedStatus],
            AppliedStatuses = [SelfStatus(SunSignStatus, SunSignDurationMs)]
        },

        // 职能技能
        Ability(Surecast, 44, 120_000) with { AppliedStatuses = [SelfStatus(SurecastStatus, 6000)] },
        Ogcd(SwiftcastId, recastMs: 60_000, rangeYalms: 0) with
        {
            Level = 18,
            AppliedStatuses = [SelfStatus(SwiftcastStatus, 10_000)]
        },
        Ogcd(LucidDreamingId, recastMs: 60_000, rangeYalms: 0) with
        {
            Level = 14,
            AppliedStatuses = [SelfStatus(LucidDreamingStatus, 21_000) with { MpPerTick = 550 }]
        }
    ];

    public static IReadOnlyList<SimulatedActionSpec> ForLevel(byte level)
    {
        var clamped = Math.Min((int)level, 100);
        if (Volatile.Read(ref ByLevelCache[clamped]) is { } cached)
            return cached;

        var built = BuildForLevel(clamped);
        return Interlocked.CompareExchange(ref ByLevelCache[clamped], built, null) ?? built;
    }

    public static SimulatedActionSpec? Resolve(ActionCatalogEntry action, byte level)
    {
        var id = action.CanonicalId;
        var rows = ForLevel(level);
        for (var index = 0; index < rows.Count; index++)
        {
            var spec = rows[index];
            if (spec.ActionId != id)
                continue;
            if (spec.ReplacementInto == 0 || level < spec.ReplacementMinLevel)
                return spec;
            id = spec.ReplacementInto;
        }

        return null;
    }

    private static IReadOnlyList<SimulatedActionSpec> BuildForLevel(int level)
    {
        var count = 0;
        for (var index = 0; index < Rows.Length; index++)
        {
            if (Rows[index].Level <= level)
                count++;
        }

        var result = new SimulatedActionSpec[count];
        var cursor = 0;
        for (var index = 0; index < Rows.Length; index++)
        {
            if (Rows[index].Level <= level)
                result[cursor++] = ApplyTraits(Rows[index], level);
        }

        return Array.AsReadOnly(result);
    }

    private static SimulatedActionSpec ApplyTraits(SimulatedActionSpec row, int level)
    {
        if (row.ActionId == Lightspeed.CanonicalId && level >= HyperLightspeedLevel)
            return row with { RecastMs = 60_000 };
        if (row.ActionId == Divination.CanonicalId && level >= OracleLevel)
            return row with { AppliedStatuses = [SelfStatus(DivinationStatus, DivinationDurationMs), SelfStatus(DiviningStatus, DiviningDurationMs)] };
        if (row.ActionId == NeutralSect.CanonicalId && level >= SunSignLevel)
            return row with { AppliedStatuses = [SelfStatus(NeutralSectStatus, NeutralSectDurationMs), SelfStatus(SuntouchedStatus, SuntouchedDurationMs)] };
        if (row.ActionId == EssentialDignity.CanonicalId)
        {
            var charges = level >= EssentialDignityThreeChargesLevel ? (byte)3
                : level >= EssentialDignityTwoChargesLevel ? (byte)2 : (byte)1;
            if (charges > 1)
                return row with { Charges = charges };
        }
        if (row.ActionId == CelestialIntersection.CanonicalId && level >= CelestialIntersectionTwoChargesLevel)
            return row with { Charges = 2 };

        if (level >= MagickMasteryLevel)
        {
            if (row.ActionId == FallMaleficId)
                return row with { Potency = 270 };
            if (row.ActionId == CombustIIIId)
                return row with { AppliedStatuses = DoT(CombustIIIStatus, 70) };
            if (row.ActionId == GravityIIId)
                return row with { Potency = 140 };
            if (row.ActionId == Macrocosmos.CanonicalId)
                return row with { Potency = 270 };
            if (row.ActionId == SwiftcastId)
                return row with { RecastMs = 40_000 };
        }

        return row;
    }

    private static SimulatedActionSpec Spell(ActionCatalogEntry entry, byte level, uint mp = 0, long castMs = 0, uint id = 0) =>
        Gcd(id == 0 ? entry.CanonicalId : id, rangeYalms: Range(entry), castMs: castMs) with
        {
            Level = level,
            ResourceCost = mp,
            UsesSpellSpeed = true,
            InstantCastStatus = castMs > 0 ? SwiftcastStatus : 0
        };

    private static SimulatedActionSpec Ability(ActionCatalogEntry entry, byte level, float recastMs) =>
        Ogcd(entry.CanonicalId, recastMs: recastMs, rangeYalms: Range(entry)) with { Level = level };

    private static float Range(ActionCatalogEntry entry) => entry.TargetCompatibility switch
    {
        ActionTargetCompatibility.Self => 0f,
        ActionTargetCompatibility.Hostile => AttackRange,
        _ => HealRange
    };

    private static IReadOnlyList<SimulatedAppliedStatus> DoT(uint status, float potency) =>
        [new(status, DotDurationMs, Potency: potency)];

    private static SimulatedAppliedStatus SelfStatus(uint id, long duration, byte stacks = 1) =>
        new(id, duration, Stacks: stacks, Side: SimulatedStatusSide.Self);
}
