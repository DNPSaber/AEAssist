using System.Threading;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Sage.SageActions;
using static AEAssist4.Jobs.Sage.SageJobFacts;
using static AEAssist4.Jobs.SimulatedActionSpec;

namespace AEAssist4.Jobs.Sage;

/// <summary>贤者 1–100 级动作表、等级同步替换链、复唱、威力与状态。</summary>
public static class SageActionTable
{
    internal const uint DosisIIId = 24306;
    internal const uint DosisIIIId = 24312;
    internal const uint EukrasianDosisIIId = 24308;
    internal const uint EukrasianDosisIIIId = 24314;
    internal const uint DyskrasiaIIId = 24315;
    internal const uint PhlegmaIIId = 24307;
    internal const uint PhlegmaIIIId = 24313;
    internal const uint ToxikonIIId = 24316;
    internal const uint EukrasianPrognosisIIId = 37034;
    internal const uint PhysisIIId = 24302;

    private static readonly IReadOnlyList<SimulatedActionSpec>?[] ByLevelCache = new IReadOnlyList<SimulatedActionSpec>?[MaxLevel + 1];

    public static IReadOnlyList<SimulatedActionSpec> ForLevel(byte level)
    {
        var clamped = Math.Min((int)level, MaxLevel);
        if (Volatile.Read(ref ByLevelCache[clamped]) is { } cached)
            return cached;

        var built = BuildForLevel(clamped);
        return Interlocked.CompareExchange(ref ByLevelCache[clamped], built, null) ?? built;
    }

    private static IReadOnlyList<SimulatedActionSpec> BuildForLevel(int level)
    {
        var dosis1Potency = level >= 64 ? 300f : level >= 54 ? 250f : 180f;
        var eDosis1Potency = level >= 64 ? 40f : level >= 54 ? 35f : 30f;
        var phlegma1Potency = level >= 64 ? 400f : level >= 54 ? 330f : 230f;
        var toxikon1Potency = level >= 72 ? 300f : 240f;
        var dosis3Potency = level >= 94 ? 380f : 330f;
        var eDosis3Potency = level >= 94 ? 90f : 80f;
        var phlegma3Potency = level >= 94 ? 690f : 600f;
        var toxikon2Potency = level >= 94 ? 380f : 330f;
        var pneumaPotency = level >= 94 ? 380f : 330f;
        var psychePotency = level >= 94 ? 690f : 600f;

        SimulatedActionSpec[] rows =
        [
            Spell(Dosis, 1, 300, 1500) with
            {
                Potency = dosis1Potency,
                UsesSpellSpeed = true,
                ReplacementInto = DosisIIId,
                ReplacementMinLevel = DosisIILevel
            },
            Spell(Dosis, DosisIILevel, 400, 1500, DosisIIId) with
            {
                Potency = 320f,
                UsesSpellSpeed = true,
                ReplacementInto = DosisIIIId,
                ReplacementMinLevel = DosisIIILevel
            },
            Spell(Dosis, DosisIIILevel, 400, 1500, DosisIIIId) with
            {
                Potency = dosis3Potency,
                UsesSpellSpeed = true
            },

            EukrasianSpell(EukrasianDosis, EukrasiaLevel, 400, AttackRange) with
            {
                AppliedStatuses = DoT(EukrasianDosisStatus, eDosis1Potency),
                ReplacementInto = EukrasianDosisIIId,
                ReplacementMinLevel = DosisIILevel
            },
            EukrasianSpell(EukrasianDosis, DosisIILevel, 400, AttackRange, EukrasianDosisIIId) with
            {
                AppliedStatuses = DoT(EukrasianDosisIIStatus, 60f),
                ReplacementInto = EukrasianDosisIIIId,
                ReplacementMinLevel = DosisIIILevel
            },
            EukrasianSpell(EukrasianDosis, DosisIIILevel, 400, AttackRange, EukrasianDosisIIIId) with
            {
                AppliedStatuses = DoT(EukrasianDosisIIIStatus, eDosis3Potency)
            },

            Spell(Dyskrasia, DyskrasiaLevel, 400, 0) with
            {
                Potency = 160f,
                AoeRadiusYalms = DyskrasiaRadius,
                AoeFromSelf = true,
                UsesSpellSpeed = true,
                ReplacementInto = DyskrasiaIIId,
                ReplacementMinLevel = DyskrasiaIILevel
            },
            Spell(Dyskrasia, DyskrasiaIILevel, 400, 0, DyskrasiaIIId) with
            {
                Potency = 170f,
                AoeRadiusYalms = DyskrasiaRadius,
                AoeFromSelf = true,
                UsesSpellSpeed = true
            },
            EukrasianSpell(EukrasianDyskrasia, EukrasianDyskrasiaLevel, 400, 0) with
            {
                AoeRadiusYalms = DyskrasiaRadius,
                AoeFromSelf = true,
                AoeAppliesTargetStatuses = true,
                AppliedStatuses = DoT(EukrasianDyskrasiaStatus, 40f)
            },

            Gcd(Phlegma.CanonicalId, recastMs: 40_000, rangeYalms: PhlegmaRange) with
            {
                Level = PhlegmaLevel,
                Charges = 2,
                RecastGroup = 14,
                UsesAdditionalGlobalCooldown = true,
                ResourceCost = 400,
                Potency = phlegma1Potency,
                AoeRadiusYalms = PhlegmaRadius,
                AoeSecondaryPotencyMultiplier = 0.7f,
                ReplacementInto = PhlegmaIIId,
                ReplacementMinLevel = PhlegmaIILevel
            },
            Gcd(PhlegmaIIId, canonicalId: 0, recastMs: 40_000, rangeYalms: PhlegmaRange) with
            {
                Level = PhlegmaIILevel,
                Charges = 2,
                RecastGroup = 14,
                UsesAdditionalGlobalCooldown = true,
                ResourceCost = 400,
                Potency = 490f,
                AoeRadiusYalms = PhlegmaRadius,
                AoeSecondaryPotencyMultiplier = 0.5f,
                ReplacementInto = PhlegmaIIIId,
                ReplacementMinLevel = PhlegmaIIILevel
            },
            Gcd(PhlegmaIIIId, canonicalId: 0, recastMs: 40_000, rangeYalms: PhlegmaRange) with
            {
                Level = PhlegmaIIILevel,
                Charges = 2,
                RecastGroup = 14,
                UsesAdditionalGlobalCooldown = true,
                ResourceCost = 400,
                Potency = phlegma3Potency,
                AoeRadiusYalms = PhlegmaRadius,
                AoeSecondaryPotencyMultiplier = 0.5f
            },

            Spell(Toxikon, AdderstingLevel, 0, 0) with
            {
                Potency = toxikon1Potency,
                AoeRadiusYalms = ToxikonRadius,
                AoeSecondaryPotencyMultiplier = 0.5f,
                UsesSpellSpeed = true,
                ReplacementInto = ToxikonIIId,
                ReplacementMinLevel = ToxikonIILevel
            },
            Spell(Toxikon, ToxikonIILevel, 0, 0, ToxikonIIId) with
            {
                Potency = toxikon2Potency,
                AoeRadiusYalms = ToxikonRadius,
                AoeSecondaryPotencyMultiplier = 0.5f,
                UsesSpellSpeed = true
            },

            Gcd(Pneuma.CanonicalId, recastMs: 120_000, rangeYalms: PneumaRange, castMs: 1500) with
            {
                Level = PneumaLevel,
                RecastGroup = 23,
                UsesAdditionalGlobalCooldown = true,
                ResourceCost = 700,
                Potency = pneumaPotency,
                AoeRadiusYalms = PneumaRange,
                AoeLineHalfWidthYalms = PneumaLineHalfWidth,
                AoeSecondaryPotencyMultiplier = 0.6f,
                InstantCastStatus = SwiftcastStatus
            },
            Ability(Psyche, PsycheLevel, 60_000) with
            {
                Potency = psychePotency,
                AoeRadiusYalms = PsycheRadius,
                AoeSecondaryPotencyMultiplier = 0.5f
            },

            Gcd(Eukrasia.CanonicalId, recastMs: EukrasiaRecastMs, rangeYalms: 0) with
            {
                Level = EukrasiaLevel,
                AppliedStatuses = [SelfStatus(EukrasiaStatus, int.MaxValue)]
            },
            Spell(Diagnosis, 2, 400, 1500),
            EukrasianSpell(EukrasianDiagnosis, EukrasiaLevel, 900, HealRange) with
            {
                AppliedStatuses = [new(EukrasianDiagnosisStatus, 30_000)]
            },
            Spell(Prognosis, 10, 700, 2000),
            EukrasianSpell(EukrasianPrognosis, EukrasiaLevel, 900, 0) with
            {
                AppliedStatuses = [SelfStatus(EukrasianPrognosisStatus, 30_000)],
                ReplacementInto = EukrasianPrognosisIIId,
                ReplacementMinLevel = EukrasianPrognosisIILevel
            },
            EukrasianSpell(EukrasianPrognosis, EukrasianPrognosisIILevel, 900, 0, EukrasianPrognosisIIId) with
            {
                AppliedStatuses = [SelfStatus(EukrasianPrognosisStatus, 30_000)]
            },
            Gcd(Egeiro.CanonicalId, rangeYalms: HealRange, castMs: 8000) with
            {
                Level = 12,
                ResourceCost = 2400,
                UsesSpellSpeed = true,
                InstantCastStatus = SwiftcastStatus,
                RequiresDeadPlayer = true,
                AppliedStatuses = [new(RaisePendingStatus, 60_000)]
            },
            Spell(Esuna, 10, 400) with { DispelsTargetStatus = true },

            Ability(Kardia, 4, 5_000) with
            {
                AppliedStatuses = [SelfStatus(KardiaStatus, int.MaxValue), new(KardionStatus, int.MaxValue)]
            },
            Ability(Physis, 20, 60_000) with
            {
                AppliedStatuses = [SelfStatus(PhysisStatus, 15_000)],
                ReplacementInto = PhysisIIId,
                ReplacementMinLevel = 60
            },
            Ability(Physis, 60, 60_000, PhysisIIId) with
            {
                AppliedStatuses =
                [
                    SelfStatus(PhysisIIStatus, 15_000),
                    SelfStatus(AutophysisStatus, level >= EnhancedPhysisIILevel ? 15_000 : 10_000)
                ]
            },
            Ability(Soteria, 35, level >= EnhancedSoteriaLevel ? 60_000 : 90_000) with
            {
                AppliedStatuses = [SelfStatus(SoteriaStatus, 15_000, 4)]
            },
            Ability(Druochole, AddersgallLevel, 1_000) with { RestoreMpPercent = 7 },
            Ability(Kerachole, 50, 30_000) with
            {
                RestoreMpPercent = 7,
                AppliedStatuses = level >= 78
                    ? [SelfStatus(KeracholeStatus, 15_000), SelfStatus(KerakeiaStatus, 15_000)]
                    : [SelfStatus(KeracholeStatus, 15_000)]
            },
            Ability(Ixochole, 52, 30_000) with { RestoreMpPercent = 7 },
            Ability(Zoe, 56, level >= 88 ? 90_000 : 120_000) with
            {
                AppliedStatuses = [SelfStatus(ZoeStatus, 30_000)]
            },
            Ability(Pepsis, 58, 30_000),
            Ability(Taurochole, 62, 45_000) with
            {
                RestoreMpPercent = 7,
                AppliedStatuses = [new(TaurocholeStatus, 15_000)]
            },
            Ability(Haima, 70, 120_000) with
            {
                AppliedStatuses = [new(HaimaStatus, 15_000), new(HaimatinonStatus, 15_000, 5)]
            },
            Ability(Rhizomata, RhizomataLevel, 90_000),
            Ability(Holos, 76, 120_000) with
            {
                AppliedStatuses = [SelfStatus(HolosStatus, 20_000), SelfStatus(HolosakosStatus, 30_000)]
            },
            Ability(Panhaima, 80, 120_000) with
            {
                AppliedStatuses = [SelfStatus(PanhaimaStatus, 15_000), SelfStatus(PanhaimatinonStatus, 15_000, 5)]
            },
            Ability(Krasis, 86, 60_000) with
            {
                AppliedStatuses = [new(KrasisStatus, 10_000)]
            },
            Ability(Philosophia, PhilosophiaLevel, 180_000) with
            {
                AppliedStatuses = [SelfStatus(PhilosophiaStatus, 20_000), SelfStatus(EudaimoniaStatus, 20_000)]
            },
            Ability(Icarus, 45, 45_000) with { RangeYalms = AttackRange },

            Ability(Surecast, 44, 120_000) with { AppliedStatuses = [SelfStatus(SurecastStatus, 6_000)] },
            Ability(Swiftcast, 18, level >= 94 ? 40_000 : 60_000) with { AppliedStatuses = [SelfStatus(SwiftcastStatus, 10_000)] },
            Ability(LucidDreaming, 14, 60_000) with
            {
                AppliedStatuses = [SelfStatus(LucidDreamingStatus, 21_000) with { MpPerTick = 550 }]
            }
        ];

        var count = 0;
        for (var i = 0; i < rows.Length; i++)
        {
            if (rows[i].Level <= level)
                count++;
        }

        var result = new SimulatedActionSpec[count];
        var cursor = 0;
        for (var i = 0; i < rows.Length; i++)
        {
            if (rows[i].Level <= level)
                result[cursor++] = rows[i];
        }

        return Array.AsReadOnly(result);
    }

    public static SimulatedActionSpec? Resolve(ActionCatalogEntry action, byte level)
    {
        var id = action.CanonicalId;
        var rows = ForLevel(level);
        for (var i = 0; i < rows.Count; i++)
        {
            var spec = rows[i];
            if (spec.ActionId != id)
                continue;
            if (spec.ReplacementInto == 0 || level < spec.ReplacementMinLevel)
                return spec;
            id = spec.ReplacementInto;
        }
        return null;
    }

    private static SimulatedActionSpec Spell(ActionCatalogEntry entry, byte level, uint mp = 0, long castMs = 0, uint id = 0) =>
        Gcd(id == 0 ? entry.CanonicalId : id, rangeYalms: Range(entry), castMs: castMs) with
        {
            Level = level,
            ResourceCost = mp,
            UsesSpellSpeed = true,
            InstantCastStatus = castMs > 0 ? SwiftcastStatus : 0
        };

    private static SimulatedActionSpec EukrasianSpell(ActionCatalogEntry entry, byte level, uint mp, float range, uint id = 0) =>
        Gcd(id == 0 ? entry.CanonicalId : id, recastMs: EukrasianSpellRecastMs, rangeYalms: range) with
        {
            Level = level,
            ResourceCost = mp
        };

    private static SimulatedActionSpec Ability(ActionCatalogEntry entry, byte level, float recastMs, uint id = 0) =>
        Ogcd(id == 0 ? entry.CanonicalId : id, recastMs: recastMs, rangeYalms: Range(entry)) with { Level = level };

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
