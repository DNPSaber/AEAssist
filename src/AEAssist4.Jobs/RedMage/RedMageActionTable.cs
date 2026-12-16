using System.Threading;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.RedMage.RedMageActions;
using static AEAssist4.Jobs.RedMage.RedMageJobFacts;

namespace AEAssist4.Jobs.RedMage;

/// <summary>支撑模拟的 7.58 国服赤魔法师 PvE 威力、复唱、充能、连击与咏唱表。</summary>
public static class RedMageActionTable
{
    private const float FinishersFalloff = 0.45f; // 攻击复数敌人时对目标之外威力降低 55%。
    private const ushort CorpsACorpsGroup = 11;
    private const ushort EngagementDisplacementGroup = 10;
    private const ushort AccelerationGroup = 20;
    private const ushort AddleGroup = 47;
    private const ushort SwiftcastGroup = 44;
    private const ushort LucidDreamingGroup = 45;
    private const ushort SurecastGroup = 49;

    private static readonly IReadOnlyList<SimulatedActionSpec>?[] ByLevel = new IReadOnlyList<SimulatedActionSpec>?[MaxLevel + 1];

    public static IReadOnlyList<SimulatedActionSpec> ForLevel(byte level)
    {
        level = Math.Min(level, MaxLevel);
        if (Volatile.Read(ref ByLevel[level]) is { } cached)
            return cached;

        var built = Create(level);
        return Interlocked.CompareExchange(ref ByLevel[level], built, null) ?? built;
    }

    private static IReadOnlyList<SimulatedActionSpec> Create(byte level)
    {
        var jolt1Potency = level >= 62 ? 280 : 170;
        var jolt2Potency = level >= 84 ? 360 : 280;
        var verthunderPotency = level >= 82 ? 440 : 360;
        var verthunderIIIPotency = level >= EnchantedBladeMasteryLevel ? 440 : 380;
        var verfireStonePotency = level >= EnchantedBladeMasteryLevel ? 380 : level >= JoltIIILevel ? 340 : level >= 74 ? 330 : 300;
        var verthunderIIPotency = level >= JoltIIILevel ? 140 : level >= RedMagicMasteryLevel ? 120 : 100;
        var impactPotency = level >= JoltIIILevel ? 210 : 180;
        var enchantedRipostePotency = level >= EnchantedBladeMasteryLevel ? 340 : level >= JoltIIILevel ? 280 : 220;
        var enchantedZwerchhauBase = level >= EnchantedBladeMasteryLevel ? 190 : level >= JoltIIILevel ? 150 : 120;
        var enchantedZwerchhauCombo = level >= EnchantedBladeMasteryLevel ? 380 : level >= JoltIIILevel ? 330 : 290;
        var enchantedRedoublementBase = level >= EnchantedBladeMasteryLevel ? 190 : 130;
        var enchantedRedoublementCombo = level >= EnchantedBladeMasteryLevel ? 560 : level >= JoltIIILevel ? 500 : 470;
        var enchantedReprisePotency = level >= EnchantedBladeMasteryLevel ? 420 : level >= JoltIIILevel ? 340 : 300;
        var flechePotency = level >= EnchantedBladeMasteryLevel ? 480 : 460;
        var contreSixtePotency = level >= EnchantedBladeMasteryLevel ? 420 : 360;
        var contreSixteRecast = level >= RedMagicMasteryLevel ? ContreSixteMasteryRecastMs : ContreSixteBaseRecastMs;
        var verflareHolyPotency = level >= EnchantedBladeMasteryLevel ? 650 : 600;
        var scorchPotency = level >= EnchantedBladeMasteryLevel ? 750 : 700;
        var resolutionPotency = level >= EnchantedBladeMasteryLevel ? 850 : 750;
        var accelCharges = (byte)(level >= EnhancedAccelerationLevel ? 2 : 1);
        var swiftRecast = level >= EnchantedBladeMasteryLevel ? 40_000 : 60_000;
        var addleDuration = level >= EnhancedAddleLevel ? 15_000 : 10_000;

        SimulatedActionSpec[] actions =
        [
            Spell(Jolt, JoltLevel, jolt1Potency, mp: 200, castMs: JoltCastMs) with
            {
                BreaksCombo = true,
                ReplacementInto = JoltII.CanonicalId,
                ReplacementMinLevel = JoltIILevel
            },
            Spell(JoltII, JoltIILevel, jolt2Potency, mp: 200, castMs: JoltCastMs) with
            {
                BreaksCombo = true,
                ReplacementInto = JoltIII.CanonicalId,
                ReplacementMinLevel = JoltIIILevel
            },
            Spell(JoltIII, JoltIIILevel, 360, mp: 200, castMs: JoltCastMs) with { BreaksCombo = true },

            Spell(Verthunder, VerthunderLevel, verthunderPotency, mp: 300, castMs: LongSpellCastMs) with
            {
                BreaksCombo = true,
                AppliedStatuses = [ProcStatus(VerfireReadyStatus, 500)],
                ReplacementInto = VerthunderIII.CanonicalId,
                ReplacementMinLevel = VerthunderIIILevel
            },
            Spell(VerthunderIII, VerthunderIIILevel, verthunderIIIPotency, mp: 300, castMs: LongSpellCastMs) with
            {
                BreaksCombo = true,
                AppliedStatuses = [ProcStatus(VerfireReadyStatus, 500)]
            },
            Spell(Veraero, VeraeroLevel, verthunderPotency, mp: 300, castMs: LongSpellCastMs) with
            {
                BreaksCombo = true,
                AppliedStatuses = [ProcStatus(VerstoneReadyStatus, 500)],
                ReplacementInto = VeraeroIII.CanonicalId,
                ReplacementMinLevel = VeraeroIIILevel
            },
            Spell(VeraeroIII, VeraeroIIILevel, verthunderIIIPotency, mp: 300, castMs: LongSpellCastMs) with
            {
                BreaksCombo = true,
                AppliedStatuses = [ProcStatus(VerstoneReadyStatus, 500)]
            },

            Spell(Verfire, VerfireLevel, verfireStonePotency, mp: 200, castMs: VerfireCastMs) with
            {
                BreaksCombo = true,
                Preconditions = [SimulatedActionCondition.OwnsStatus(VerfireReadyStatus)],
                ConsumedStatuses = [VerfireReadyStatus]
            },
            Spell(Verstone, VerstoneLevel, verfireStonePotency, mp: 200, castMs: VerfireCastMs) with
            {
                BreaksCombo = true,
                Preconditions = [SimulatedActionCondition.OwnsStatus(VerstoneReadyStatus)],
                ConsumedStatuses = [VerstoneReadyStatus]
            },

            Spell(Scatter, ScatterLevel, 120, mp: 400, castMs: LongSpellCastMs) with
            {
                BreaksCombo = true,
                AoeRadiusYalms = SplashRadius,
                ReplacementInto = Impact.CanonicalId,
                ReplacementMinLevel = ImpactLevel
            },
            Spell(Impact, ImpactLevel, impactPotency, mp: 400, castMs: LongSpellCastMs) with
            {
                BreaksCombo = true,
                AoeRadiusYalms = SplashRadius
            },
            Spell(VerthunderII, VerthunderIILevel, verthunderIIPotency, mp: 400, castMs: JoltCastMs) with
            {
                BreaksCombo = true,
                AoeRadiusYalms = SplashRadius
            },
            Spell(VeraeroII, VeraeroIILevel, verthunderIIPotency, mp: 400, castMs: JoltCastMs) with
            {
                BreaksCombo = true,
                AoeRadiusYalms = SplashRadius
            },
            Spell(GrandImpact, GrandImpactLevel, 600, mp: 400, castMs: 0) with
            {
                BreaksCombo = true,
                AoeRadiusYalms = SplashRadius,
                AoeSecondaryPotencyMultiplier = FinishersFalloff,
                Preconditions = [SimulatedActionCondition.OwnsStatus(GrandImpactReadyStatus)],
                ConsumedStatuses = [GrandImpactReadyStatus]
            },

            Melee(Riposte, 1, 130, StandardRecastMs, MeleeRange) with { ComboDurationMs = ComboDurationMs },
            Melee(EnchantedRiposte, 1, enchantedRipostePotency, EnchantedMeleeShortRecastMs, MeleeRange) with
            {
                ComboDurationMs = ComboDurationMs
            },
            Melee(RangedRiposte, 1, enchantedRipostePotency, EnchantedMeleeShortRecastMs, SpellRange) with
            {
                ComboDurationMs = ComboDurationMs
            },
            Melee(Zwerchhau, ZwerchhauLevel, 100, StandardRecastMs, MeleeRange) with
            {
                ComboFromActionId = Riposte.CanonicalId,
                ComboPotency = 150,
                ComboDurationMs = ComboDurationMs
            },
            Melee(EnchantedZwerchhau, ZwerchhauLevel, enchantedZwerchhauBase, EnchantedMeleeShortRecastMs, MeleeRange) with
            {
                ComboFromActionId = EnchantedRiposte.CanonicalId,
                ComboPotency = enchantedZwerchhauCombo,
                ComboDurationMs = ComboDurationMs
            },
            Melee(RangedZwerchhau, ZwerchhauLevel, enchantedZwerchhauBase, EnchantedMeleeShortRecastMs, SpellRange) with
            {
                ComboFromActionId = RangedRiposte.CanonicalId,
                ComboPotency = enchantedZwerchhauCombo,
                ComboDurationMs = ComboDurationMs
            },
            Melee(Redoublement, RedoublementLevel, 100, StandardRecastMs, MeleeRange) with
            {
                ComboFromActionId = Zwerchhau.CanonicalId,
                ComboPotency = 230
            },
            Melee(EnchantedRedoublement, RedoublementLevel, enchantedRedoublementBase, EnchantedRedoublementRecastMs, MeleeRange) with
            {
                ComboFromActionId = EnchantedZwerchhau.CanonicalId,
                ComboPotency = enchantedRedoublementCombo
            },
            Melee(RangedRedoublement, RedoublementLevel, enchantedRedoublementBase, EnchantedRedoublementRecastMs, SpellRange) with
            {
                ComboFromActionId = RangedZwerchhau.CanonicalId,
                ComboPotency = enchantedRedoublementCombo
            },
            Melee(Moulinet, MoulinetLevel, 60, StandardRecastMs, MoulinetRange) with
            {
                AoeRadiusYalms = MoulinetRange,
                AoeConeHalfAngleRadians = MoulinetConeHalfAngleRadians
            },
            Melee(EnchantedMoulinet, MoulinetLevel, 130, EnchantedMeleeShortRecastMs, MoulinetRange) with
            {
                AoeRadiusYalms = MoulinetRange,
                AoeConeHalfAngleRadians = MoulinetConeHalfAngleRadians,
                ComboDurationMs = ComboDurationMs
            },
            Melee(EnchantedMoulinetDeux, MoulinetLevel, 140, EnchantedMeleeShortRecastMs, MoulinetRange) with
            {
                ComboFromActionId = EnchantedMoulinet.CanonicalId,
                ComboPotency = 140,
                ComboDurationMs = ComboDurationMs,
                AoeRadiusYalms = MoulinetRange,
                AoeConeHalfAngleRadians = MoulinetConeHalfAngleRadians
            },
            Melee(EnchantedMoulinetTrois, MoulinetLevel, 150, EnchantedMeleeShortRecastMs, MoulinetRange) with
            {
                ComboFromActionId = EnchantedMoulinetDeux.CanonicalId,
                ComboPotency = 150,
                AoeRadiusYalms = MoulinetRange,
                AoeConeHalfAngleRadians = MoulinetConeHalfAngleRadians
            },
            Melee(Reprise, RepriseLevel, 100, StandardRecastMs, MeleeRange),
            Melee(EnchantedReprise, RepriseLevel, enchantedReprisePotency, StandardRecastMs, SpellRange),

            Spell(Verflare, VerflareLevel, verflareHolyPotency, mp: 400, castMs: 0) with
            {
                ComboDurationMs = ComboDurationMs,
                AoeRadiusYalms = SplashRadius,
                AoeSecondaryPotencyMultiplier = FinishersFalloff,
                AppliedStatuses = [ProcStatus(VerfireReadyStatus, 200)]
            },
            Spell(Verholy, VerholyLevel, verflareHolyPotency, mp: 400, castMs: 0) with
            {
                ComboDurationMs = ComboDurationMs,
                AoeRadiusYalms = SplashRadius,
                AoeSecondaryPotencyMultiplier = FinishersFalloff,
                AppliedStatuses = [ProcStatus(VerstoneReadyStatus, 200)]
            },
            Spell(Scorch, ScorchLevel, scorchPotency, mp: 400, castMs: 0) with
            {
                ComboDurationMs = ComboDurationMs,
                AoeRadiusYalms = SplashRadius,
                AoeSecondaryPotencyMultiplier = FinishersFalloff
            },
            Spell(Resolution, ResolutionLevel, resolutionPotency, mp: 400, castMs: 0) with
            {
                BreaksCombo = true,
                ComboFromActionId = Scorch.CanonicalId,
                ComboPotency = resolutionPotency,
                AoeRadiusYalms = ResolutionLength,
                AoeLineHalfWidthYalms = ResolutionLineHalfWidth,
                AoeSecondaryPotencyMultiplier = FinishersFalloff
            },

            SimulatedActionSpec.Gcd(Vercure.CanonicalId, recastMs: StandardRecastMs, rangeYalms: HealRange, castMs: VercureCastMs) with
            {
                Level = VercureLevel,
                ResourceCost = 500,
                UsesSpellSpeed = true,
                BreaksCombo = true
            },
            SimulatedActionSpec.Gcd(Verraise.CanonicalId, recastMs: StandardRecastMs, rangeYalms: HealRange, castMs: VerraiseCastMs) with
            {
                Level = VerraiseLevel,
                ResourceCost = 2400,
                UsesSpellSpeed = true,
                RequiresDeadPartyMember = true,
                BreaksCombo = true,
                AppliedStatuses = [new(RaisePendingStatus, 60_000)]
            },

            Ability(CorpsACorps, CorpsACorpsLevel, CorpsACorpsRecastMs, potency: 130, charges: 2, group: CorpsACorpsGroup) with
            {
                AnimationLockMs = 800f
            },
            Ability(Engagement, EngagementLevel, EngagementRecastMs, potency: 180, charges: 2, group: EngagementDisplacementGroup, range: MeleeRange),
            Ability(Displacement, DisplacementLevel, EngagementRecastMs, potency: 180, charges: 2, group: EngagementDisplacementGroup, range: DisplacementRange) with
            {
                AnimationLockMs = 800f
            },
            Ability(Fleche, FlecheLevel, FlecheRecastMs, potency: flechePotency),
            Ability(ContreSixte, ContreSixteLevel, contreSixteRecast, potency: contreSixtePotency, aoeRadius: ContreSixteRadius),
            Ability(Acceleration, AccelerationLevel, AccelerationRecastMs, charges: accelCharges, group: AccelerationGroup) with
            {
                AppliedStatuses = level >= GrandImpactLevel
                    ? [SelfStatus(AccelerationStatus, AccelerationDurationMs), SelfStatus(GrandImpactReadyStatus, ProcDurationMs)]
                    : [SelfStatus(AccelerationStatus, AccelerationDurationMs)]
            },
            Ability(Embolden, EmboldenLevel, EmboldenRecastMs) with
            {
                AppliedStatuses = level >= ViceOfThornsLevel
                    ? [SelfStatus(EmboldenSelfStatus, EmboldenDurationMs), SelfStatus(EmboldenPartyStatus, EmboldenDurationMs), SelfStatus(ThornedFlourishStatus, ProcDurationMs)]
                    : [SelfStatus(EmboldenSelfStatus, EmboldenDurationMs), SelfStatus(EmboldenPartyStatus, EmboldenDurationMs)]
            },
            Ability(Manafication, ManaficationLevel, ManaficationRecastMs) with
            {
                BreaksCombo = true,
                Preconditions = [SimulatedActionCondition.InCombat()],
                AppliedStatuses = level >= PrefulgenceLevel
                    ? [SelfStatus(ManaficationStatus, ManaficationDurationMs), SelfStatus(MagickedSwordplayStatus, ManaficationDurationMs, 3), SelfStatus(PrefulgenceReadyStatus, ProcDurationMs)]
                    : [SelfStatus(ManaficationStatus, ManaficationDurationMs), SelfStatus(MagickedSwordplayStatus, ManaficationDurationMs, 3)]
            },
            Ability(MagickBarrier, MagickBarrierLevel, MagickBarrierRecastMs) with
            {
                AppliedStatuses = [SelfStatus(MagickBarrierStatus, MagickBarrierDurationMs)]
            },
            Ability(ViceOfThorns, ViceOfThornsLevel, 1_000, potency: 950, aoeRadius: SplashRadius, falloff: FinishersFalloff) with
            {
                Preconditions = [SimulatedActionCondition.OwnsStatus(ThornedFlourishStatus)],
                ConsumedStatuses = [ThornedFlourishStatus]
            },
            Ability(Prefulgence, PrefulgenceLevel, 1_000, potency: 1200, aoeRadius: SplashRadius, falloff: FinishersFalloff) with
            {
                Preconditions = [SimulatedActionCondition.OwnsStatus(PrefulgenceReadyStatus)],
                ConsumedStatuses = [PrefulgenceReadyStatus]
            },

            Ability(Addle, AddleLevel, AddleRecastMs, group: AddleGroup) with
            {
                AppliedStatuses = [new(AddleStatus, addleDuration)]
            },
            Ability(Swiftcast, SwiftcastLevel, swiftRecast, group: SwiftcastGroup) with
            {
                AppliedStatuses = [SelfStatus(SwiftcastStatus, SwiftcastDurationMs)]
            },
            Ability(LucidDreaming, LucidDreamingLevel, LucidDreamingRecastMs, group: LucidDreamingGroup) with
            {
                AppliedStatuses = [SelfStatus(LucidDreamingStatus, LucidDreamingDurationMs) with { MpPerTick = 550 }]
            },
            Ability(Surecast, SurecastLevel, SurecastRecastMs, group: SurecastGroup) with
            {
                AppliedStatuses = [SelfStatus(SurecastStatus, SurecastDurationMs)]
            }
        ];

        var count = 0;
        for (var i = 0; i < actions.Length; i++)
        {
            if (actions[i].Level <= level)
                count++;
        }

        var filtered = new SimulatedActionSpec[count];
        var cursor = 0;
        for (var i = 0; i < actions.Length; i++)
        {
            if (actions[i].Level <= level)
                filtered[cursor++] = actions[i];
        }

        return Array.AsReadOnly(filtered);
    }

    private static SimulatedActionSpec Spell(ActionCatalogEntry action, byte level, float potency, uint mp, long castMs) =>
        SimulatedActionSpec.Gcd(action.CanonicalId, recastMs: StandardRecastMs, rangeYalms: SpellRange, castMs: castMs) with
        {
            Level = level,
            Potency = potency,
            ResourceCost = mp,
            UsesSpellSpeed = true
        };

    private static SimulatedActionSpec Melee(ActionCatalogEntry action, byte level, float potency, int recastMs, float range) =>
        SimulatedActionSpec.Gcd(action.CanonicalId, recastMs: recastMs, rangeYalms: range, castMs: 0) with
        {
            Level = level,
            Potency = potency
        };

    private static SimulatedActionSpec Ability(
        ActionCatalogEntry action,
        byte level,
        int recastMs,
        float potency = 0,
        byte charges = 1,
        ushort? group = null,
        float range = SpellRange,
        float aoeRadius = 0,
        float falloff = 1f) =>
        SimulatedActionSpec.Ogcd(
            action.CanonicalId,
            recastMs: recastMs,
            rangeYalms: action.TargetCompatibility == ActionTargetCompatibility.Self ? 0 : range) with
        {
            Level = level,
            Charges = charges,
            RecastGroup = group,
            Potency = potency,
            AoeRadiusYalms = aoeRadius,
            AoeSecondaryPotencyMultiplier = falloff
        };

    private static SimulatedAppliedStatus SelfStatus(uint statusId, long durationMs, byte stacks = 1) =>
        new(statusId, durationMs, Stacks: stacks, Side: SimulatedStatusSide.Self);

    private static SimulatedAppliedStatus ProcStatus(uint statusId, ushort permille) =>
        new(statusId, ProcDurationMs, Side: SimulatedStatusSide.Self, ProcPermille: permille);
}
