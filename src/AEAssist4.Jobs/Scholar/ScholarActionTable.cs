using System.Threading;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Scholar.ScholarActions;
using static AEAssist4.Jobs.Scholar.ScholarJobFacts;
using static AEAssist4.Jobs.SimulatedActionCondition;
using static AEAssist4.Jobs.SimulatedActionSpec;

namespace AEAssist4.Jobs.Scholar;

/// <summary>学者等级同步后的动作表、威力、DoT、暴击团辅与状态效果。</summary>
public static class ScholarActionTable
{
    internal const int DissipationDurationMs = 30_000;
    private const long DotDurationMs = 30_000;
    private const long BanefulDotDurationMs = 15_000;

    /// <summary>连环计（1221/1406）提供全队 +10% 暴击率。</summary>
    public static IReadOnlyList<SimulatedRateModifier> ScholarRateModifiers { get; } =
    [
        new(OwnsStatus(ChainStratagemAuraStatus), CriticalHitRateBonus: 0.10, PartyWide: true)
    ];

    private static readonly SimulatedActionSpec[] Rows =
    [
        // ── 单体输出填充链：毁灭 -> 气炎法 -> 魔炎法 -> 死炎法 -> 极炎法 ──
        Spell(Filler, 1, 300, 1500) with { Potency = 150, ReplacementInto = BroilId, ReplacementMinLevel = 54 },
        Spell(Filler, 54, 400, 1500, BroilId) with { Potency = 220, ReplacementInto = BroilIIId, ReplacementMinLevel = 64 },
        Spell(Filler, 64, 400, 1500, BroilIIId) with { Potency = 240, ReplacementInto = BroilIIIId, ReplacementMinLevel = 72 },
        Spell(Filler, 72, 400, 1500, BroilIIIId) with { Potency = 255, ReplacementInto = BroilIVId, ReplacementMinLevel = 82 },
        Spell(Filler, 82, 400, 1500, BroilIVId) with { Potency = 295 },

        // ── DoT 链：毒菌 -> 猛毒菌 -> 蛊毒法 ──
        Spell(Dot, 2, 300) with { AppliedStatuses = DoT(BioStatus, 20), ReplacementInto = BioIIId, ReplacementMinLevel = 26 },
        Spell(Dot, 26, 300, id: BioIIId) with { AppliedStatuses = DoT(BioIIStatus, 40), ReplacementInto = BiolysisId, ReplacementMinLevel = 72 },
        Spell(Dot, 72, 400, id: BiolysisId) with { AppliedStatuses = DoT(BiolysisStatus, 70) },

        // ── 瞬发移动填充：毁坏 ──
        Spell(RuinII, 38, 400) with { Potency = 160 },

        // ── AoE 填充链：破阵法 -> 裂阵法 ──
        Spell(ArtOfWar, 46, 400) with
        {
            Potency = 165, AoeRadiusYalms = ArtOfWarRadius, AoeFromSelf = true,
            ReplacementInto = ArtOfWarIIId, ReplacementMinLevel = ArtOfWarIILevel
        },
        Spell(ArtOfWar, 82, 400, id: ArtOfWarIIId) with
        {
            Potency = 180, AoeRadiusYalms = ArtOfWarRadius, AoeFromSelf = true
        },

        // ── 治疗 / 召唤 / 驱散 / 复活 GCD ──
        Spell(Physick, 4, 400, 1500),
        Spell(Adloquium, 30, 900, 2000) with { FreeResourceStatus = RecitationStatus, AppliedStatuses = [new(GalvanizeStatus, 30_000)] },
        Spell(Succor, 35, 900, 2000) with
        {
            FreeResourceStatus = RecitationStatus, AppliedStatuses = [SelfStatus(GalvanizeStatus, 30_000)],
            ReplacementInto = ConcitationId, ReplacementMinLevel = ConcitationLevel
        },
        Spell(Succor, ConcitationLevel, 900, 2000, ConcitationId) with
        {
            FreeResourceStatus = RecitationStatus, AppliedStatuses = [SelfStatus(GalvanizeStatus, 30_000)]
        },
        Gcd(ManifestationId, rangeYalms: HealRange, castMs: 0) with
        {
            Level = SeraphismLevel,
            ResourceCost = 900,
            UsesSpellSpeed = true,
            Preconditions = [OwnsStatus(SeraphismStatus)],
            FreeResourceStatus = RecitationStatus,
            AppliedStatuses = [new(GalvanizeStatus, 30_000)]
        },
        Gcd(AccessionId, rangeYalms: 0, castMs: 0) with
        {
            Level = SeraphismLevel,
            ResourceCost = 900,
            UsesSpellSpeed = true,
            Preconditions = [OwnsStatus(SeraphismStatus)],
            FreeResourceStatus = RecitationStatus,
            AppliedStatuses = [SelfStatus(GalvanizeStatus, 30_000)]
        },
        Spell(SummonEos, 4, 200, 1500),
        Gcd(ResurrectionId, rangeYalms: HealRange, castMs: 8000) with
        {
            Level = 12, ResourceCost = 2400, UsesSpellSpeed = true, InstantCastStatus = SwiftcastStatus,
            RequiresDeadPlayer = true, AppliedStatuses = [new(RaisePendingStatus, 60_000)]
        },
        Spell(Esuna, 10, 400) with { DispelsTargetStatus = true },

        // ── 学者专属能力技（以太超流 / 妖精 / 团减 / 爆发）──
        Ability(Aetherflow, 45, 60_000) with
        {
            Preconditions = [InCombat()],
            RestoreMpPercent = 20
        },
        Ability(EnergyDrain, 45, 1_000) with { Potency = 100 },
        Ability(Lustrate, 45, 1_000),
        Ability(SacredSoil, 50, 30_000) with { AppliedStatuses = [SelfStatus(SacredSoilCasterStatus, 15_000)] },
        Ability(Indomitability, 52, 30_000),
        Ability(DeploymentTactics, 56, 120_000),
        Ability(EmergencyTactics, 58, 15_000) with { AppliedStatuses = [SelfStatus(EmergencyTacticsStatus, 15_000)] },
        Ability(Dissipation, 60, 180_000) with
        {
            Preconditions = [InCombat()],
            AppliedStatuses = [SelfStatus(DissipationStatus, DissipationDurationMs)]
        },
        Ability(Excogitation, 62, 45_000) with { AppliedStatuses = [new(ExcogitationStatus, 45_000)] },
        Ability(ChainStratagem, 66, 120_000) with
        {
            AppliedStatuses =
            [
                new(ChainStratagemStatus, 20_000),
                SelfStatus(ChainStratagemAuraStatus, 20_000)
            ]
        },
        Ability(BanefulImpaction, 92, 1_000) with
        {
            Preconditions = [OwnsStatus(ImpactImminentStatus)],
            ConsumedStatuses = [ImpactImminentStatus],
            AoeRadiusYalms = BanefulImpactionRadius,
            AoeAppliesTargetStatuses = true,
            AppliedStatuses = [new(BanefulImpactionStatus, BanefulDotDurationMs, Potency: 140)]
        },
        Ability(Aetherpact, 70, 3_000) with
        {
            AppliedStatuses = [new(FeyUnionTargetStatus, 12_000), SelfStatus(FeyUnionCasterStatus, 12_000)]
        },
        Ogcd(DissolveUnionId, recastMs: 1_000, rangeYalms: 0) with
        {
            Level = FairyGaugeLevel,
            Preconditions = [OwnsStatus(FeyUnionCasterStatus)],
            ConsumedStatuses = [FeyUnionCasterStatus]
        },
        Ability(WhisperingDawn, 20, 60_000) with { AppliedStatuses = [SelfStatus(WhisperingDawnStatus, 21_000)] },
        Ability(FeyIllumination, 40, 120_000) with { AppliedStatuses = [SelfStatus(FeyIlluminationStatus, 20_000)] },
        Ability(Recitation, 74, 90_000) with { AppliedStatuses = [SelfStatus(RecitationStatus, 15_000)] },
        Ability(FeyBlessing, 76, 60_000),
        Ability(SummonSeraph, 80, 120_000),
        Ability(Consolation, 80, 30_000) with
        {
            Charges = 2,
            AppliedStatuses = [SelfStatus(SeraphicVeilStatus, 30_000)]
        },
        Ability(Protraction, 86, 60_000) with { AppliedStatuses = [new(ProtractionStatus, 10_000)] },
        Ability(Expedient, 90, 120_000) with
        {
            AppliedStatuses = [SelfStatus(DesperateMeasuresStatus, 20_000), SelfStatus(ExpedienceStatus, 10_000)]
        },
        Ability(Seraphism, 100, 180_000) with
        {
            Preconditions = [InCombat()],
            AppliedStatuses = [SelfStatus(SeraphismStatus, 20_000)]
        },

        // ── 治疗职能能力技 ──
        Ability(Surecast, 44, 120_000) with { AppliedStatuses = [SelfStatus(SurecastStatus, 6_000)] },
        Ability(Rescue, 48, 120_000),
        Ogcd(SwiftcastId, recastMs: 60_000, rangeYalms: 0) with { Level = 18, AppliedStatuses = [SelfStatus(SwiftcastStatus, 10_000)] },
        Ogcd(LucidDreamingId, recastMs: 60_000, rangeYalms: 0) with
        {
            Level = 14, AppliedStatuses = [SelfStatus(LucidDreamingStatus, 21_000) with { MpPerTick = 550 }]
        }
    ];

    private static readonly IReadOnlyList<SimulatedActionSpec>?[] ByLevelCache = new IReadOnlyList<SimulatedActionSpec>?[MaxLevel + 1];

    public static IReadOnlyList<SimulatedActionSpec> ForLevel(byte level)
    {
        var clamped = Math.Min((int)level, MaxLevel);
        if (Volatile.Read(ref ByLevelCache[clamped]) is { } cached)
            return cached;

        var built = BuildForLevel(clamped);
        return Interlocked.CompareExchange(ref ByLevelCache[clamped], built, null) ?? built;
    }

    /// <summary>沿等级替换链解析规范动作目录条目对应的模拟规格。</summary>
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
        if (row.ActionId == RuinII.CanonicalId)
        {
            var ruin2Potency = level switch
            {
                >= 82 => 220f,
                >= 72 => 210f,
                >= 64 => 200f,
                >= 54 => 180f,
                _ => 160f
            };
            return row with { Potency = ruin2Potency };
        }

        if (row.ActionId == DeploymentTactics.CanonicalId && level >= 88)
            return row with { RecastMs = 90_000 };

        if (row.ActionId == ChainStratagem.CanonicalId && level >= BanefulImpactionLevel)
        {
            return row with
            {
                AppliedStatuses =
                [
                    new(ChainStratagemStatus, 20_000),
                    SelfStatus(ChainStratagemAuraStatus, 20_000),
                    SelfStatus(ImpactImminentStatus, 30_000)
                ]
            };
        }

        if (level >= EnhancedBiolysisLevel)
        {
            if (row.ActionId == BroilIVId)
                return row with { Potency = 320 };
            if (row.ActionId == BiolysisId)
                return row with { AppliedStatuses = DoT(BiolysisStatus, 85) };
            if (row.ActionId == SwiftcastId)
                return row with { RecastMs = 40_000 };
        }

        if (row.ActionId == Recitation.CanonicalId && level >= 98)
            return row with { RecastMs = 60_000 };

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
        ActionTargetCompatibility.Self => 0,
        ActionTargetCompatibility.Hostile => AttackRange,
        _ => HealRange
    };

    private static IReadOnlyList<SimulatedAppliedStatus> DoT(uint status, float potency) =>
        [new(status, DotDurationMs, Potency: potency)];

    private static SimulatedAppliedStatus SelfStatus(uint id, long duration, byte stacks = 1) =>
        new(id, duration, Stacks: stacks, Side: SimulatedStatusSide.Self);
}
