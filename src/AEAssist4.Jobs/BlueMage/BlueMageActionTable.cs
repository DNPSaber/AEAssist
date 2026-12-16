using System.Threading;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.BlueMage.BlueMageActions;
using static AEAssist4.Jobs.BlueMage.BlueMageJobFacts;

namespace AEAssist4.Jobs.BlueMage;

/// <summary>支撑模拟的 7.58 国服青魔法师（Lv 1–80）威力、复唱、充能、状态与咏唱数据。</summary>
public static class BlueMageActionTable
{
    private const float HalfSplash = 0.50f;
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
        SimulatedActionSpec[] actions =
        [
            // ── 基础与填充 GCD ───────────────────────────────────────────
            Spell(WaterCannon, 2000, 100, AttackRange, potency: 200),
            Spell(SonicBoom, 1000, 200, AttackRange, potency: 210),
            Spell(SharpenedKnife, 1000, 200, MeleeRange, potency: 220),
            Spell(GoblinPunch, 0, 200, MeleeRange, potency: 120),
            LineSpell(ConvictionMarcato, 2000, 200, AttackRange, potency: 220),
            LineSpell(WingedReprobation, 1000, 200, AttackRange, potency: 300, recastMs: WingedReprobationRecastMs, group: 13),
            SpecialGcd(RoseOfDestruction, 2000, 300, AttackRange, RoseRecastMs, group: 4, potency: 400),
            SpecialGcd(MatraMagic, 2000, 400, AttackRange, MatraMagicRecastMs, group: 16, potency: 50),
            SpecialGcd(TripleTrident, 2000, 300, MeleeRange, TripleTridentRecastMs, group: 11, potency: 150),
            SpecialGcd(ColdFog, 2000, 300, 0, ColdFogRecastMs, group: 12) with
            {
                AppliedStatuses = [new(ColdFogStatus, ColdFogDurationMs, Side: SimulatedStatusSide.Self)]
            },
            SpecialGcd(MagicHammer, 1000, 400, AttackRange, MagicHammerRecastMs, group: 10, potency: 250) with
            {
                AoeRadiusYalms = MagicHammerRadius,
                AoeSecondaryPotencyMultiplier = HalfSplash,
                RestoreMpPercent = 10,
                AppliedStatuses = [new(MagicHammerStatus, MagicHammerDebuffDurationMs, Side: SimulatedStatusSide.Target)]
            },
            SpecialGcd(CandyCane, 1000, 400, AttackRange, MagicHammerRecastMs, group: 10, potency: 250) with
            {
                AoeRadiusYalms = CandyCaneRadius,
                AoeSecondaryPotencyMultiplier = HalfSplash,
                RestoreMpPercent = 10,
                AppliedStatuses = [new(CandyCaneStatus, MagicHammerDebuffDurationMs, Side: SimulatedStatusSide.Target)]
            },
            Spell(FinalSting, 2000, 0, MeleeRange, potency: 2000) with
            {
                Preconditions = [SimulatedActionCondition.LacksStatus(BrushWithDeathStatus)],
                AppliedStatuses = [new(BrushWithDeathStatus, BrushWithDeathDurationMs, Side: SimulatedStatusSide.Self)]
            },

            // ── 增益、易伤与持续伤害 GCD ─────────────────────────────────
            Spell(Bristle, 1000, 200, 0) with
            {
                AppliedStatuses = [new(BristleStatus, BristleDurationMs, Side: SimulatedStatusSide.Self)]
            },
            Spell(Whistle, 1000, 200, 0) with
            {
                AppliedStatuses = [new(HarmonizeStatus, HarmonizeDurationMs, Side: SimulatedStatusSide.Self)]
            },
            Spell(Tingle, 2000, 200, TingleRange, potency: 100) with
            {
                AoeRadiusYalms = TingleRadius,
                AoeSecondaryPotencyMultiplier = HalfSplash,
                AppliedStatuses = [new(TingleStatus, TingleDurationMs, Side: SimulatedStatusSide.Self)]
            },
            Spell(SongOfTorment, 2000, 400, AttackRange, potency: 50) with
            {
                AppliedStatuses =
                [
                    new(BleedingStatus, BleedingDurationMs, Potency: 75f, Condition: SimulatedActionCondition.OwnsStatus(BristleStatus)),
                    new(BleedingStatus, BleedingDurationMs, Potency: 50f, Condition: SimulatedActionCondition.LacksStatus(BristleStatus))
                ]
            },
            Spell(BreathOfMagic, 2000, 300, 0) with
            {
                AoeFromSelf = true,
                AoeRadiusYalms = BreathOfMagicRadius,
                AoeAppliesTargetStatuses = true,
                AppliedStatuses =
                [
                    new(BreathOfMagicStatus, BreathOfMagicDurationMs, Potency: 180f, Condition: SimulatedActionCondition.OwnsStatus(BristleStatus)),
                    new(BreathOfMagicStatus, BreathOfMagicDurationMs, Potency: 120f, Condition: SimulatedActionCondition.LacksStatus(BristleStatus))
                ]
            },
            Spell(MortalFlame, 2000, 500, AttackRange) with
            {
                AppliedStatuses =
                [
                    new(MortalFlameStatus, MortalFlameDurationMs, Potency: 60f, Condition: SimulatedActionCondition.OwnsStatus(BristleStatus)),
                    new(MortalFlameStatus, MortalFlameDurationMs, Potency: 40f, Condition: SimulatedActionCondition.LacksStatus(BristleStatus))
                ]
            },
            SpecialGcd(OffGuard, 1000, 100, AttackRange, OffGuardRecastMs, group: 5) with
            {
                AppliedStatuses = [new(OffGuardStatus, OffGuardDurationMs, Side: SimulatedStatusSide.Target)]
            },
            SpecialGcd(PeculiarLight, 1000, 500, 0, OffGuardRecastMs, group: 5) with
            {
                AoeFromSelf = true,
                AoeRadiusYalms = PeculiarLightRadius,
                AoeAppliesTargetStatuses = true,
                AppliedStatuses = [new(PeculiarLightStatus, PeculiarLightDurationMs, Side: SimulatedStatusSide.Target)]
            },
            Spell(MoonFlute, 2000, 500, 0) with
            {
                Preconditions =
                [
                    SimulatedActionCondition.LacksStatus(WaxingNocturneStatus),
                    SimulatedActionCondition.LacksStatus(WaningNocturneStatus)
                ],
                AppliedStatuses = [new(WaxingNocturneStatus, WaxingNocturneDurationMs, Side: SimulatedStatusSide.Self)]
            },

            // ── 蛮神能力技（oGCD）────────────────────────────────────────
            Ability(Eruption, EruptionRecastMs, 300, AttackRange, potency: 300, group: 2) with
            {
                AoeRadiusYalms = EruptionRadius
            },
            Ability(FeatherRain, EruptionRecastMs, 300, FeatherRainRange, potency: 220, group: 2) with
            {
                AoeRadiusYalms = EruptionRadius,
                AoeAppliesTargetStatuses = true,
                AppliedStatuses = [new(FeatherRainDotStatus, FeatherRainDotDurationMs, Potency: 40f)]
            },
            Ability(ShockStrike, ShockStrikeRecastMs, 400, AttackRange, potency: 400, group: 6) with
            {
                AoeRadiusYalms = ShockStrikeRadius,
                AoeSecondaryPotencyMultiplier = HalfSplash
            },
            Ability(GlassDance, GlassDanceRecastMs, 500, 0, potency: 350, group: 9) with
            {
                AoeFromSelf = true,
                AoeRadiusYalms = GlassDanceRadius,
                AoeSecondaryPotencyMultiplier = HalfSplash
            },
            Ability(Quasar, QuasarRecastMs, 300, 0, potency: 300, group: 7) with
            {
                AoeFromSelf = true,
                AoeRadiusYalms = QuasarRadius,
                AoeSecondaryPotencyMultiplier = HalfSplash
            },
            Ability(JKick, QuasarRecastMs, 300, AttackRange, potency: 300, group: 7) with
            {
                AnimationLockMs = 800f,
                AoeRadiusYalms = JKickRadius,
                AoeSecondaryPotencyMultiplier = HalfSplash
            },
            Ability(Surpanakha, SurpanakhaRecastMs, 200, 0, potency: 200, charges: 4, group: 14) with
            {
                AoeFromSelf = true,
                AoeRadiusYalms = SurpanakhaRadius,
                AoeSecondaryPotencyMultiplier = HalfSplash
            },
            Ability(PhantomFlurry, PhantomFlurryRecastMs, 300, 0, potency: 1000, group: 18) with
            {
                AoeFromSelf = true,
                AoeRadiusYalms = PhantomFlurryRadius,
                AoeSecondaryPotencyMultiplier = HalfSplash
            },
            Ability(Nightbloom, NightbloomRecastMs, 300, 0, potency: 400, group: 19) with
            {
                AoeFromSelf = true,
                AoeRadiusYalms = NightbloomRadius,
                AoeSecondaryPotencyMultiplier = HalfSplash,
                AoeAppliesTargetStatuses = true,
                AppliedStatuses = [new(BleedingStatus, NightbloomDotDurationMs, Potency: 75f)]
            },
            Ability(BothEnds, NightbloomRecastMs, 300, 0, potency: 600, group: 19) with
            {
                AoeFromSelf = true,
                AoeRadiusYalms = BothEndsRadius
            },
            Ability(SeaShanty, SeaShantyRecastMs, 300, 0, potency: 500, group: 20) with
            {
                AoeFromSelf = true,
                AoeRadiusYalms = SeaShantyRadius
            },
            Ability(BeingMortal, BeingMortalRecastMs, 300, 0, potency: 800, group: 21) with
            {
                AoeFromSelf = true,
                AoeRadiusYalms = BeingMortalRadius,
                AoeSecondaryPotencyMultiplier = HalfSplash
            },

            // ── 群攻与控制 GCD ───────────────────────────────────────────
            Spell(RamsVoice, 2000, 200, 0, potency: 220) with
            {
                AoeFromSelf = true,
                AoeRadiusYalms = RamsVoiceRadius,
                AoeSecondaryPotencyMultiplier = HalfSplash,
                AoeAppliesTargetStatuses = true,
                AppliedStatuses = [new(DeepFreezeStatus, DeepFreezeDurationMs)]
            },
            Spell(HydroPull, 2000, 300, 0, potency: 220) with
            {
                AoeFromSelf = true,
                AoeRadiusYalms = HydroPullRadius,
                AoeSecondaryPotencyMultiplier = HalfSplash
            },
            SpecialGcd(Ultravibration, 2000, 500, 0, UltravibrationRecastMs, group: 17) with
            {
                AoeFromSelf = true,
                AoeRadiusYalms = UltravibrationRadius
            },
            Spell(Blaze, 2000, 200, AttackRange, potency: 220) with
            {
                AoeRadiusYalms = BlazeRadius,
                AoeSecondaryPotencyMultiplier = HalfSplash
            },

            // ── 治疗、减伤与职能模仿 GCD ─────────────────────────────────
            Spell(WhiteWind, 2000, 1500, 0),
            Spell(PomCure, 1500, 200, HealRange),
            Spell(Exuviation, 2000, 200, 0) with { DispelsTargetStatus = true },
            Spell(Gobskin, 2000, 200, 0) with
            {
                AppliedStatuses = [new(GobskinStatus, GobskinDurationMs, Side: SimulatedStatusSide.Self)]
            },
            SpecialGcd(AngelsSnack, 2000, 400, 0, MatraMagicRecastMs, group: 16) with
            {
                AppliedStatuses = [new(AngelsSnackStatus, AngelsSnackDurationMs, Side: SimulatedStatusSide.Self)]
            },
            SpecialGcd(AngelWhisper, 10_000, 1000, AngelWhisperRange, AngelWhisperRecastMs, group: 25) with
            {
                RequiresDeadPlayer = true,
                AppliedStatuses = [new(RaisePendingStatus, 60_000, Side: SimulatedStatusSide.Target)]
            },
            Spell(Diamondback, 2000, 3000, 0) with
            {
                ConsumedStatuses = [WaxingNocturneStatus],
                AppliedStatuses = [new(DiamondbackStatus, DiamondbackDurationMs, Side: SimulatedStatusSide.Self)]
            },
            Spell(MightyGuard, 2000, 700, 0) with
            {
                AppliedStatuses = [new(MightyGuardStatus, int.MaxValue, Side: SimulatedStatusSide.Self)]
            },
            Spell(FrogLegs, 1000, 200, 0),
            Spell(AethericMimicry, 1000, 300, AttackRange) with
            {
                AppliedStatuses = [new(MimicryDpsStatus, MimicryDurationMs, Side: SimulatedStatusSide.Self)]
            },
            SpecialGcd(DragonForce, 2000, 300, 0, MatraMagicRecastMs, group: 16) with
            {
                AppliedStatuses = [new(DragonForceStatus, 15_000, Side: SimulatedStatusSide.Self)]
            },

            // ── 远程魔法进攻职能技能 ─────────────────────────────────────
            RoleAbility(Addle, AddleLevel, AddleRecastMs, AttackRange, group: 47) with
            {
                AppliedStatuses = [new(AddleStatus, AddleDurationMs, Side: SimulatedStatusSide.Target)]
            },
            RoleAbility(LucidDreaming, LucidLevel, LucidRecastMs, 0, group: 45) with
            {
                AppliedStatuses = [new(LucidStatus, LucidDurationMs, Side: SimulatedStatusSide.Self)]
            },
            RoleAbility(Swiftcast, SwiftcastLevel, SwiftcastRecastMs, 0, group: 44) with
            {
                AppliedStatuses = [new(SwiftcastStatus, SwiftcastDurationMs, Side: SimulatedStatusSide.Self)]
            },
            RoleAbility(Surecast, SurecastLevel, SurecastRecastMs, 0, group: 49) with
            {
                AppliedStatuses = [new(SurecastStatus, SurecastDurationMs, Side: SimulatedStatusSide.Self)]
            }
        ];

        return Array.AsReadOnly(actions.Where(action => action.Level <= level).ToArray());
    }

    private static SimulatedActionSpec Spell(ActionCatalogEntry action, long castMs, uint mpCost, float range, float potency = 0) =>
        SimulatedActionSpec.Gcd(action.CanonicalId, recastMs: NormalRecastMs, rangeYalms: range, castMs: castMs) with
        {
            Level = 1,
            ResourceCost = mpCost,
            Potency = potency,
            InstantCastStatus = castMs > 0 ? SwiftcastStatus : 0u,
            UsesSpellSpeed = true
        };

    private static SimulatedActionSpec LineSpell(ActionCatalogEntry action, long castMs, uint mpCost, float range,
        float potency = 0, int recastMs = NormalRecastMs, ushort? group = null) =>
        (group is { } g
            ? SpecialGcd(action, castMs, mpCost, range, recastMs, g, potency)
            : Spell(action, castMs, mpCost, range, potency)) with
        {
            AoeRadiusYalms = AttackRange,
            AoeLineHalfWidthYalms = LineHalfWidth,
            AoeSecondaryPotencyMultiplier = HalfSplash
        };

    private static SimulatedActionSpec SpecialGcd(ActionCatalogEntry action, long castMs, uint mpCost, float range,
        int recastMs, ushort group, float potency = 0) =>
        SimulatedActionSpec.Gcd(action.CanonicalId, recastMs: recastMs, rangeYalms: range, recastGroup: group, castMs: castMs) with
        {
            Level = 1,
            ResourceCost = mpCost,
            Potency = potency,
            UsesAdditionalGlobalCooldown = true,
            InstantCastStatus = castMs > 0 ? SwiftcastStatus : 0u,
            UsesSpellSpeed = true
        };

    private static SimulatedActionSpec Ability(ActionCatalogEntry action, int recastMs, uint mpCost, float range,
        float potency = 0, byte charges = 1, ushort? group = null) =>
        SimulatedActionSpec.Ogcd(action.CanonicalId, recastMs: recastMs, rangeYalms: range) with
        {
            Level = 1,
            ResourceCost = mpCost,
            Potency = potency,
            Charges = charges,
            RecastGroup = group
        };

    private static SimulatedActionSpec RoleAbility(ActionCatalogEntry action, byte level, int recastMs, float range, ushort group) =>
        SimulatedActionSpec.Ogcd(action.CanonicalId, recastMs: recastMs, rangeYalms: range) with
        {
            Level = level,
            RecastGroup = group
        };
}
