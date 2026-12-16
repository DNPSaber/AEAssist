using System.Threading;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Summoner.SummonerActions;
using static AEAssist4.Jobs.Summoner.SummonerJobFacts;

namespace AEAssist4.Jobs.Summoner;

/// <summary>支撑模拟的国服 7.58 召唤师 PvE 威力、复唱、充能与咏唱动作表。</summary>
public static class SummonerActionTable
{
    private const float HalfSplash = 0.50f;
    private const float SixtyFalloff = 0.40f;
    private const ushort DemiRecastGroup = 10;
    private const ushort EnergyDrainRecastGroup = 12;

    private static readonly SimulatedGaugeField ReturnSummonField = new((SimulatedGaugeFieldId)200, "returnSummon");
    private static readonly SimulatedGaugeField DemiTriggerField = new((SimulatedGaugeFieldId)201, "demiAction");
    private static readonly SimulatedGaugeField DemiAbilityConsumeField = new((SimulatedGaugeFieldId)202, "consumeDemiAbility");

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
        var ruin3Potency = level >= EnhancedPotencyLevel ? 400 : level >= EnhancedGemLevel ? 310 : 300;
        var ruin4Potency = level >= EnhancedPotencyLevel ? 520 : 430;
        var astralImpulsePotency = level >= EnhancedPotencyLevel ? 500 : 440;
        var fountainPotency = level >= EnhancedPotencyLevel ? 580 : 540;
        var rubyRitePotency = level >= EnhancedPotencyLevel ? 620 : level >= EnhancedGemLevel ? 510 : 480;
        var topazRitePotency = level >= EnhancedPotencyLevel ? 340 : level >= EnhancedGemLevel ? 330 : 320;
        var emeraldRitePotency = level >= EnhancedPotencyLevel ? 280 : level >= EnhancedGemLevel ? 230 : 220;
        var crimsonPotency = level >= EnhancedPotencyLevel ? 560 : 430;
        var mountainPotency = level >= EnhancedPotencyLevel ? 160 : 150;
        var slipstreamPotency = level >= EnhancedPotencyLevel ? 520 : 430;
        var primalIIPotency = level >= EnhancedPotencyLevel ? 800 : 750;
        var ifritLowPotency = level >= EnkindleGemLevel ? 600 : 500;
        var titanLowPotency = level >= EnkindleGemLevel ? 600 : 500;
        var garudaLowPotency = level >= EnkindleGemLevel ? 600 : 100;
        var aegisCharges = (byte)(level >= EnhancedRadiantAegisLevel ? 2 : 1);
        var swiftRecast = level >= EnhancedSwiftcastLevel ? 40_000 : 60_000;
        var addleDuration = level >= EnhancedAddleLevel ? EnhancedAddleDurationMs : AddleDurationMs;

        SimulatedActionSpec[] actions =
        [
            // ── 基础 GCD 填充与替换链 ──
            Spell(Ruin.CanonicalId, 1, 240, castMs: NormalCastMs, mp: 300, replacementInto: RuinIIId, replacementMinLevel: RuinIILevel),
            Spell(RuinIIId, RuinIILevel, 270, castMs: NormalCastMs, mp: 300, replacementInto: RuinIIIId, replacementMinLevel: RuinIIILevel),
            Spell(RuinIIIId, RuinIIILevel, ruin3Potency, castMs: NormalCastMs, mp: 300),

            Spell(Outburst.CanonicalId, OutburstLevel, 100, castMs: NormalCastMs, mp: 300, aoeRadius: SplashRadius,
                replacementInto: TriDisasterId, replacementMinLevel: TriDisasterLevel),
            Spell(TriDisasterId, TriDisasterLevel, 120, castMs: NormalCastMs, mp: 300, aoeRadius: SplashRadius),

            Spell(RuinIV.CanonicalId, RuinIVLevel, ruin4Potency, mp: 400, aoeRadius: SplashRadius, falloff: SixtyFalloff) with
            {
                Preconditions = [SimulatedActionCondition.OwnsStatus(FurtherRuinStatus)],
                ConsumedStatuses = [FurtherRuinStatus]
            },

            // ── 宝石兽召唤、医术、复生 ──
            SimulatedActionSpec.Gcd(SummonCarbuncle.CanonicalId, rangeYalms: 0, castMs: NormalCastMs) with
            {
                Level = SummonCarbuncleLevel,
                ResourceCost = 400,
                UsesSpellSpeed = true,
                InstantCastStatus = SwiftcastStatus,
                GaugeEffects = [SimulatedGaugeEffect.Set(ReturnSummonField, (int)SummonerPet.Carbuncle)]
            },
            SimulatedActionSpec.Gcd(Physick.CanonicalId, rangeYalms: SupportRange, castMs: NormalCastMs) with
            {
                Level = PhysickLevel,
                ResourceCost = 400,
                UsesSpellSpeed = true,
                InstantCastStatus = SwiftcastStatus
            },
            SimulatedActionSpec.Gcd(Resurrection.CanonicalId, rangeYalms: SupportRange, castMs: 8000) with
            {
                Level = ResurrectionLevel,
                ResourceCost = 2400,
                UsesSpellSpeed = true,
                InstantCastStatus = SwiftcastStatus,
                RequiresDeadPlayer = true,
                AppliedStatuses = [new(RaisePendingStatus, 60_000)]
            },

            // ── 60 秒亚灵神周期（独立复唱组 10 + 附加公共 GCD）──
            Demi(Aethercharge.CanonicalId, AetherchargeLevel, rangeYalms: 0),
            Demi(DreadwyrmTrance.CanonicalId, DreadwyrmTranceLevel, rangeYalms: 0),
            Demi(SummonBahamut.CanonicalId, SummonBahamutLevel, rangeYalms: AttackRange),
            Demi(SummonPhoenix.CanonicalId, SummonPhoenixLevel, rangeYalms: AttackRange),
            Demi(SummonSolarBahamut.CanonicalId, SolarBahamutLevel, rangeYalms: AttackRange) with
            {
                AppliedStatuses = [new(LuxSolarisReadyStatus, LuxSolarisDurationMs, Side: SimulatedStatusSide.Self)]
            },

            // ── 亚灵神期间 GCD ──
            Spell(AstralImpulse.CanonicalId, DreadwyrmTranceLevel, astralImpulsePotency, mp: 300),
            Spell(AstralFlare.CanonicalId, DreadwyrmTranceLevel, 180, mp: 300, aoeRadius: SplashRadius),
            Spell(FountainOfFire.CanonicalId, SummonPhoenixLevel, fountainPotency, mp: 300),
            Spell(BrandOfPurgatory.CanonicalId, SummonPhoenixLevel, 240, mp: 300, aoeRadius: UmbralFlareRadius),
            Spell(UmbralImpulse.CanonicalId, SolarBahamutLevel, 640, mp: 300),
            Spell(UmbralFlare.CanonicalId, SolarBahamutLevel, 300, mp: 300, aoeRadius: UmbralFlareRadius),

            // ── 三蛮神召唤（按等级沿替换链解析）──
            Spell(SummonRuby.CanonicalId, SummonRubyLevel, 400, replacementInto: SummonIfritId, replacementMinLevel: SummonIfritLevel),
            Spell(SummonIfritId, SummonIfritLevel, ifritLowPotency,
                aoeRadius: level >= EnkindleGemLevel ? SplashRadius : 0,
                falloff: level >= EnkindleGemLevel ? HalfSplash : 1f,
                replacementInto: SummonIfritIIId, replacementMinLevel: SummonIILevel),
            Spell(SummonIfritIIId, SummonIILevel, primalIIPotency, aoeRadius: SplashRadius, falloff: HalfSplash),

            Spell(SummonTopaz.CanonicalId, SummonTopazLevel, 400, replacementInto: SummonTitanId, replacementMinLevel: SummonTitanLevel),
            Spell(SummonTitanId, SummonTitanLevel, titanLowPotency,
                aoeRadius: level >= EnkindleGemLevel ? SplashRadius : 0,
                falloff: level >= EnkindleGemLevel ? HalfSplash : 1f,
                replacementInto: SummonTitanIIId, replacementMinLevel: SummonIILevel),
            Spell(SummonTitanIIId, SummonIILevel, primalIIPotency, aoeRadius: SplashRadius, falloff: HalfSplash),

            Spell(SummonEmerald.CanonicalId, SummonEmeraldLevel, 400, replacementInto: SummonGarudaId, replacementMinLevel: SummonGarudaLevel),
            Spell(SummonGarudaId, SummonGarudaLevel, garudaLowPotency,
                aoeRadius: SplashRadius,
                falloff: level >= EnkindleGemLevel ? HalfSplash : 1f,
                replacementInto: SummonGarudaIIId, replacementMinLevel: SummonIILevel),
            Spell(SummonGarudaIIId, SummonIILevel, primalIIPotency, aoeRadius: SplashRadius, falloff: HalfSplash),

            // ── 宝石耀（单体）──
            Spell(RubyRuin.CanonicalId, SummonRubyLevel, 340, castMs: RubyCastMs, recastMs: RubyRecastMs, mp: 300),
            Spell(RubyRuinII.CanonicalId, RuinIILevel, 380, castMs: RubyCastMs, recastMs: RubyRecastMs, mp: 300),
            Spell(RubyRuinIII.CanonicalId, RuinIIILevel, 410, castMs: RubyCastMs, recastMs: RubyRecastMs, mp: 300),
            Spell(RubyRite.CanonicalId, RiteLevel, rubyRitePotency, castMs: RubyCastMs, recastMs: RubyRecastMs, mp: 300),

            Spell(TopazRuin.CanonicalId, SummonTopazLevel, 240, mp: 300),
            Spell(TopazRuinII.CanonicalId, RuinIILevel, 270, mp: 300),
            Spell(TopazRuinIII.CanonicalId, RuinIIILevel, 300, mp: 300),
            Spell(TopazRite.CanonicalId, RiteLevel, topazRitePotency, mp: 300),

            Spell(EmeraldRuin.CanonicalId, SummonEmeraldLevel, 160, recastMs: EmeraldRecastMs, mp: 300, usesSpellSpeed: false),
            Spell(EmeraldRuinII.CanonicalId, RuinIILevel, 170, recastMs: EmeraldRecastMs, mp: 300, usesSpellSpeed: false),
            Spell(EmeraldRuinIII.CanonicalId, RuinIIILevel, 180, recastMs: EmeraldRecastMs, mp: 300, usesSpellSpeed: false),
            Spell(EmeraldRite.CanonicalId, RiteLevel, emeraldRitePotency, recastMs: EmeraldRecastMs, mp: 300, usesSpellSpeed: false),

            // ── 宝石辉（范围）──
            Spell(RubyOutburst.CanonicalId, OutburstLevel, 160, castMs: RubyCastMs, recastMs: RubyRecastMs, mp: 300, aoeRadius: SplashRadius),
            Spell(RubyDisaster.CanonicalId, TriDisasterLevel, 190, castMs: RubyCastMs, recastMs: RubyRecastMs, mp: 300, aoeRadius: SplashRadius),
            Spell(RubyCatastrophe.CanonicalId, CatastropheLevel, 210, castMs: RubyCastMs, recastMs: RubyRecastMs, mp: 300, aoeRadius: SplashRadius),

            Spell(TopazOutburst.CanonicalId, OutburstLevel, 110, mp: 300, aoeRadius: SplashRadius),
            Spell(TopazDisaster.CanonicalId, TriDisasterLevel, 130, mp: 300, aoeRadius: SplashRadius),
            Spell(TopazCatastrophe.CanonicalId, CatastropheLevel, 140, mp: 300, aoeRadius: SplashRadius),

            Spell(EmeraldOutburst.CanonicalId, OutburstLevel, 70, recastMs: EmeraldRecastMs, mp: 300, aoeRadius: SplashRadius, usesSpellSpeed: false),
            Spell(EmeraldDisaster.CanonicalId, TriDisasterLevel, 90, recastMs: EmeraldRecastMs, mp: 300, aoeRadius: SplashRadius, usesSpellSpeed: false),
            Spell(EmeraldCatastrophe.CanonicalId, CatastropheLevel, 100, recastMs: EmeraldRecastMs, mp: 300, aoeRadius: SplashRadius, usesSpellSpeed: false),

            // ── 星极超流（蛮神奥义 GCD）──
            Spell(CrimsonCyclone.CanonicalId, ElementalMasteryLevel, crimsonPotency, aoeRadius: SplashRadius, falloff: SixtyFalloff) with
            {
                AnimationLockMs = 800f,
                Preconditions = [SimulatedActionCondition.OwnsStatus(IfritsFavorStatus)],
                ConsumedStatuses = [IfritsFavorStatus],
                AppliedStatuses = [new(CrimsonStrikeReadyStatus, int.MaxValue, Side: SimulatedStatusSide.Self)]
            },
            Spell(CrimsonStrike.CanonicalId, ElementalMasteryLevel, crimsonPotency, rangeYalms: MeleeRange, aoeRadius: SplashRadius, falloff: SixtyFalloff) with
            {
                Preconditions = [SimulatedActionCondition.OwnsStatus(CrimsonStrikeReadyStatus)],
                ConsumedStatuses = [CrimsonStrikeReadyStatus]
            },
            Spell(Slipstream.CanonicalId, ElementalMasteryLevel, slipstreamPotency, castMs: SlipstreamCastMs, recastMs: SlipstreamRecastMs,
                aoeRadius: SplashRadius, falloff: SixtyFalloff) with
            {
                Preconditions = [SimulatedActionCondition.OwnsStatus(GarudasFavorStatus)],
                ConsumedStatuses = [GarudasFavorStatus],
                AppliedStatuses = [new(SlipstreamGroundStatus, SlipstreamDotDurationMs, Potency: 30, TickIntervalMs: 3000)]
            },

            // ── 能力技：山崩、亚灵神迸发 / 核爆 / 苏生 ──
            Ability(MountainBuster, ElementalMasteryLevel, 1000, mountainPotency, group: 3, falloff: SixtyFalloff) with
            {
                Preconditions = [SimulatedActionCondition.OwnsStatus(TitansFavorStatus)],
                ConsumedStatuses = [TitansFavorStatus]
            },
            DemiAbility(Deathflare, DeathflareLevel, 20_000, 500, group: 5, falloff: HalfSplash),
            DemiAbility(Rekindle, SummonPhoenixLevel, 20_000, 0, group: 5) with
            {
                AppliedStatuses = [new(RekindleStatus, RekindleDurationMs)]
            },
            DemiAbility(Sunflare, SolarBahamutLevel, 20_000, 1000, group: 5, falloff: HalfSplash),
            DemiAbility(EnkindleBahamut, SummonBahamutLevel, 20_000, 1300, group: 6, falloff: HalfSplash),
            DemiAbility(EnkindlePhoenix, SummonPhoenixLevel, 20_000, 1300, group: 6, falloff: HalfSplash),
            DemiAbility(EnkindleSolarBahamut, SolarBahamutLevel, 20_000, 1500, group: 6, falloff: HalfSplash),

            // ── 能量吸收/抽取与以太超流 ──
            Ability(EnergyDrain, EnergyDrainLevel, EnergyDrainRecastMs, 200, group: EnergyDrainRecastGroup) with
            {
                AppliedStatuses = level >= RuinIVLevel
                    ? [new(FurtherRuinStatus, FurtherRuinDurationMs, Side: SimulatedStatusSide.Self)]
                    : null
            },
            Ability(EnergySiphon, EnergySiphonLevel, EnergyDrainRecastMs, 100, group: EnergyDrainRecastGroup, falloff: 1f) with
            {
                AppliedStatuses = level >= RuinIVLevel
                    ? [new(FurtherRuinStatus, FurtherRuinDurationMs, Side: SimulatedStatusSide.Self)]
                    : null
            },
            Ability(Fester, FesterLevel, 1000, 340, group: 1, replacementInto: NecrotizeId, replacementMinLevel: NecrotizeLevel),
            SimulatedActionSpec.Ogcd(NecrotizeId, recastMs: 1000, rangeYalms: AttackRange) with
            {
                Level = NecrotizeLevel,
                RecastGroup = 1,
                Potency = 500
            },
            Ability(Painflare, PainflareLevel, 1000, 220, group: 2, falloff: 1f),

            // ── 团辅与功能能力技 ──
            Ability(SearingLight, SearingLightLevel, SearingLightRecastMs, group: 20) with
            {
                AppliedStatuses = level >= SearingFlashLevel
                    ? [
                        new(SearingLightStatus, SearingLightDurationMs, Side: SimulatedStatusSide.Self),
                        new(SearingFlashReadyStatus, SearingFlashDurationMs, Side: SimulatedStatusSide.Self)
                      ]
                    : [new(SearingLightStatus, SearingLightDurationMs, Side: SimulatedStatusSide.Self)]
            },
            Ability(SearingFlash, SearingFlashLevel, 1000, 700, group: 4, falloff: 1f) with
            {
                Preconditions = [SimulatedActionCondition.OwnsStatus(SearingFlashReadyStatus)],
                ConsumedStatuses = [SearingFlashReadyStatus]
            },
            Ability(RadiantAegis, RadiantAegisLevel, RadiantAegisRecastMs, charges: aegisCharges, group: 21) with
            {
                AppliedStatuses = [new(RadiantAegisStatus, RadiantAegisDurationMs, Side: SimulatedStatusSide.Self)]
            },
            Ability(LuxSolaris, LuxSolarisLevel, 60_000, group: 13) with
            {
                Preconditions = [SimulatedActionCondition.OwnsStatus(LuxSolarisReadyStatus)],
                ConsumedStatuses = [LuxSolarisReadyStatus]
            },
            Ability(Addle, AddleLevel, AddleRecastMs, group: 47) with
            {
                AppliedStatuses = [new(AddleStatus, addleDuration)]
            },
            Ability(Swiftcast, SwiftcastLevel, swiftRecast, group: 44) with
            {
                AppliedStatuses = [new(SwiftcastStatus, SwiftcastDurationMs, Side: SimulatedStatusSide.Self)]
            },
            Ability(LucidDreaming, LucidLevel, 60_000, group: 45) with
            {
                AppliedStatuses = [new(LucidStatus, LucidDurationMs, Side: SimulatedStatusSide.Self)]
            },
            Ability(Surecast, SurecastLevel, 120_000, group: 49) with
            {
                AppliedStatuses = [new(SurecastStatus, SurecastDurationMs, Side: SimulatedStatusSide.Self)]
            }
        ];

        return Array.AsReadOnly(actions.Where(action => action.Level <= level).ToArray());
    }

    private static SimulatedActionSpec Spell(
        uint actionId,
        byte level,
        float potency,
        int castMs = 0,
        int recastMs = NormalRecastMs,
        uint mp = 0,
        float rangeYalms = AttackRange,
        float aoeRadius = 0,
        float falloff = 1f,
        uint replacementInto = 0,
        byte replacementMinLevel = 0,
        bool usesSpellSpeed = true) =>
        SimulatedActionSpec.Gcd(actionId, recastMs: recastMs, rangeYalms: rangeYalms,
            replacementInto: replacementInto, castMs: castMs) with
        {
            Level = level,
            Potency = potency,
            ResourceCost = mp,
            ReplacementMinLevel = replacementMinLevel,
            InstantCastStatus = castMs > 0 ? SwiftcastStatus : 0u,
            UsesSpellSpeed = usesSpellSpeed,
            AoeRadiusYalms = aoeRadius,
            AoeSecondaryPotencyMultiplier = aoeRadius > 0 ? falloff : 1f
        };

    private static SimulatedActionSpec Demi(uint actionId, byte level, float rangeYalms) =>
        SimulatedActionSpec.Gcd(actionId, recastMs: DemiRecastMs, rangeYalms: rangeYalms,
            recastGroup: DemiRecastGroup, castMs: 0) with
        {
            Level = level,
            UsesAdditionalGlobalCooldown = true,
            UsesSpellSpeed = true,
            GaugeEffects = [SimulatedGaugeEffect.Set(DemiTriggerField, (int)actionId)]
        };

    private static SimulatedActionSpec Ability(
        ActionCatalogEntry action,
        byte level,
        int recastMs,
        float potency = 0,
        byte charges = 1,
        ushort? group = null,
        float falloff = 0f,
        uint replacementInto = 0,
        byte replacementMinLevel = 0) =>
        SimulatedActionSpec.Ogcd(action.CanonicalId, recastMs: recastMs,
            rangeYalms: action.TargetCompatibility switch
            {
                ActionTargetCompatibility.Self => 0f,
                ActionTargetCompatibility.Friendly => SupportRange,
                _ => AttackRange
            },
            replacementInto: replacementInto) with
        {
            Level = level,
            Charges = charges,
            RecastGroup = group,
            Potency = potency,
            ReplacementMinLevel = replacementMinLevel,
            AoeRadiusYalms = falloff > 0 ? SplashRadius : 0f,
            AoeSecondaryPotencyMultiplier = falloff > 0 ? falloff : 1f
        };

    private static SimulatedActionSpec DemiAbility(
        ActionCatalogEntry action,
        byte level,
        int recastMs,
        float potency,
        ushort group,
        float falloff = 0f) =>
        Ability(action, level, recastMs, potency, group: group, falloff: falloff) with
        {
            GaugeEffects = [SimulatedGaugeEffect.Set(DemiAbilityConsumeField, (int)action.CanonicalId)]
        };
}
