using System.Threading;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Reaper.ReaperActions;
using static AEAssist4.Jobs.Reaper.ReaperJobFacts;

namespace AEAssist4.Jobs.Reaper;

/// <summary>国服 7.58 钐镰客 1–100 级等级同步动作表、复唱、射程、威力与状态效果。</summary>
public static class ReaperActionTable
{
    private static readonly IReadOnlyList<SimulatedActionSpec>?[] ByLevelCache = new IReadOnlyList<SimulatedActionSpec>?[MaxLevel + 1];

    public static IReadOnlyList<SimulatedActionSpec> ForLevel(byte level)
    {
        level = Math.Min(level, MaxLevel);
        if (Volatile.Read(ref ByLevelCache[level]) is { } cached)
            return cached;

        var built = Build(level);
        return Interlocked.CompareExchange(ref ByLevelCache[level], built, null) ?? built;
    }

    private static IReadOnlyList<SimulatedActionSpec> Build(byte level)
    {
        var slicePotency = level switch { >= PotencyMastery3Level => 420, >= PotencyMastery2Level => 320, >= PotencyMastery1Level => 300, _ => 260 };
        var waxingBase = level switch { >= PotencyMastery3Level => 260, >= PotencyMastery2Level => 160, >= PotencyMastery1Level => 140, _ => 100 };
        var waxingCombo = level switch { >= PotencyMastery3Level => 500, >= PotencyMastery2Level => 400, >= PotencyMastery1Level => 380, _ => 340 };
        var infernalBase = level switch { >= PotencyMastery3Level => 280, >= PotencyMastery2Level => 180, >= PotencyMastery1Level => 140, _ => 100 };
        var infernalCombo = level switch { >= PotencyMastery3Level => 600, >= PotencyMastery2Level => 500, >= PotencyMastery1Level => 460, _ => 420 };
        var spinningPotency = level >= PotencyMastery1Level ? 140 : 120;
        var nightmareBase = level >= PotencyMastery1Level ? 120 : 100;
        var nightmareCombo = level >= PotencyMastery1Level ? 180 : 160;
        var shadowPotency = level >= PotencyMastery1Level ? 300 : 240;
        var whorlPotency = level >= PotencyMastery1Level ? 100 : 80;
        var soulSlicePotency = level >= PotencyMastery3Level ? 520 : 460;
        var soulCharges = (byte)(level >= SoulMasteryLevel ? 2 : 1);
        var reaverPositionalPotency = level >= PotencyMastery3Level ? 560 : 460;
        var unveiledPotency = level >= PotencyMastery3Level ? 440 : 400;
        var reapingPotency = level >= PotencyMastery3Level ? 580 : 460;
        var lemureSlicePotency = level >= PotencyMastery3Level ? 280 : 240;
        var harpePotency = level >= PotencyMastery1Level ? 300 : 200;
        var harvestMoonPotency = level >= PotencyMastery3Level ? 800 : 600;
        var feintDuration = level >= EnhancedFeintLevel ? EnhancedFeintDurationMs : FeintDurationMs;

        SimulatedActionSpec[] rows =
        [
            // 单体与范围基础连击
            MeleeGcd(Slice, 1, slicePotency) with { ComboDurationMs = ComboDurationMs },
            MeleeGcd(WaxingSlice, WaxingSliceLevel, waxingBase) with
            {
                ComboFromActionId = SliceId,
                ComboPotency = waxingCombo,
                ComboDurationMs = ComboDurationMs
            },
            MeleeGcd(InfernalSlice, InfernalSliceLevel, infernalBase) with
            {
                ComboFromActionId = WaxingSliceId,
                ComboPotency = infernalCombo,
                ComboDurationMs = 1
            },
            SelfAoeGcd(SpinningScythe, SpinningScytheLevel, spinningPotency) with { ComboDurationMs = ComboDurationMs },
            SelfAoeGcd(NightmareScythe, NightmareScytheLevel, nightmareBase) with
            {
                ComboFromActionId = SpinningScytheId,
                ComboPotency = nightmareCombo,
                ComboDurationMs = 1
            },

            // 死亡烙印维护
            MeleeGcd(ShadowOfDeath, ShadowOfDeathLevel, shadowPotency) with
            {
                AppliedStatuses = [new(DeathsDesignStatus, DeathsDesignDurationMs) { MaximumExtendedDurationMs = DeathsDesignMaxDurationMs }]
            },
            SelfAoeGcd(WhorlOfDeath, WhorlOfDeathLevel, whorlPotency) with
            {
                AoeAppliesTargetStatuses = true,
                AppliedStatuses = [new(DeathsDesignStatus, DeathsDesignDurationMs) { MaximumExtendedDurationMs = DeathsDesignMaxDurationMs }]
            },

            // 灵魂技（独立 30s 复唱且触发 GCD）
            SimulatedActionSpec.Gcd(SoulSliceId, recastMs: SoulActionRecastMs, rangeYalms: MeleeRange, recastGroup: SoulSkillRecastGroup) with
            {
                Level = SoulSliceLevel,
                Potency = soulSlicePotency,
                Charges = soulCharges,
                UsesAdditionalGlobalCooldown = true
            },
            SimulatedActionSpec.Gcd(SoulScytheId, recastMs: SoulActionRecastMs, rangeYalms: 0, recastGroup: SoulSkillRecastGroup) with
            {
                Level = SoulScytheLevel,
                Potency = 180,
                Charges = soulCharges,
                UsesAdditionalGlobalCooldown = true,
                AoeFromSelf = true,
                AoeRadiusYalms = CircleRadius
            },

            // 妖异之镰与处刑人消费战技
            MeleeGcd(Gibbet, SoulReaverLevel, reaverPositionalPotency) with
            {
                ConsumedStatuses = [EnhancedGibbetStatus],
                ConsumedStatusStack = SoulReaverStatus
            },
            MeleeGcd(Gallows, SoulReaverLevel, reaverPositionalPotency) with
            {
                ConsumedStatuses = [EnhancedGallowsStatus],
                ConsumedStatusStack = SoulReaverStatus
            },
            ConeGcd(Guillotine, SoulReaverLevel, 200) with
            {
                ConsumedStatusStack = SoulReaverStatus
            },
            MeleeGcd(ExecutionersGibbet, ExecutionerLevel, 760) with
            {
                ConsumedStatuses = [EnhancedGibbetStatus],
                ConsumedStatusStack = ExecutionerStatus
            },
            MeleeGcd(ExecutionersGallows, ExecutionerLevel, 760) with
            {
                ConsumedStatuses = [EnhancedGallowsStatus],
                ConsumedStatusStack = ExecutionerStatus
            },
            ConeGcd(ExecutionersGuillotine, ExecutionerLevel, 260) with
            {
                ConsumedStatusStack = ExecutionerStatus
            },

            // 夜游魂化身爆发战技与魔法
            SimulatedActionSpec.Gcd(VoidReapingId, recastMs: ReapingGcdMs, rangeYalms: MeleeRange) with
            {
                Level = EnshroudLevel,
                Potency = reapingPotency,
                ConsumedStatuses = [EnhancedVoidReapingStatus]
            },
            SimulatedActionSpec.Gcd(CrossReapingId, recastMs: ReapingGcdMs, rangeYalms: MeleeRange) with
            {
                Level = EnshroudLevel,
                Potency = reapingPotency,
                ConsumedStatuses = [EnhancedCrossReapingStatus]
            },
            SimulatedActionSpec.Gcd(GrimReapingId, recastMs: ReapingGcdMs, rangeYalms: ConeRange) with
            {
                Level = EnshroudLevel,
                Potency = 220,
                AoeRadiusYalms = ConeRange,
                AoeConeHalfAngleRadians = ConeHalfAngleRadians
            },
            SimulatedActionSpec.Gcd(CommunioId, recastMs: BaseGcdMs, rangeYalms: RangedRange, castMs: 1300) with
            {
                Level = CommunioLevel,
                Potency = 1100,
                UsesSpellSpeed = true,
                AoeRadiusYalms = CircleRadius,
                AoeSecondaryPotencyMultiplier = CommunioFalloffMultiplier
            },
            SimulatedActionSpec.Gcd(PerfectioId, recastMs: BaseGcdMs, rangeYalms: RangedRange) with
            {
                Level = PerfectioLevel,
                Potency = 1300,
                AoeRadiusYalms = CircleRadius,
                AoeSecondaryPotencyMultiplier = PerfectioFalloffMultiplier,
                ConsumedStatuses = [PerfectioParataStatus]
            },

            // 大丰收与远程/播魂种
            SimulatedActionSpec.Gcd(PlentifulHarvestId, recastMs: BaseGcdMs, rangeYalms: PlentifulLineRange) with
            {
                Level = PlentifulHarvestLevel,
                Potency = 720,
                AoeRadiusYalms = PlentifulLineRange,
                AoeLineHalfWidthYalms = PlentifulLineHalfWidth,
                AoeSecondaryPotencyMultiplier = PlentifulHarvestFalloffMultiplier,
                ConsumedStatuses = [ImmortalSacrificeStatus]
            },
            SimulatedActionSpec.Gcd(HarpeId, recastMs: BaseGcdMs, rangeYalms: RangedRange, castMs: 1300) with
            {
                Level = HarpeLevel,
                Potency = harpePotency,
                UsesSpellSpeed = true
            },
            SimulatedActionSpec.Gcd(SoulsowId, recastMs: BaseGcdMs, rangeYalms: 0, castMs: 5000) with
            {
                Level = SoulsowLevel
            },
            SimulatedActionSpec.Gcd(HarvestMoonId, recastMs: BaseGcdMs, rangeYalms: RangedRange) with
            {
                Level = SoulsowLevel,
                Potency = harvestMoonPotency,
                AoeRadiusYalms = CircleRadius,
                AoeSecondaryPotencyMultiplier = HarvestMoonFalloffMultiplier,
                ConsumedStatuses = [SoulsowStatus]
            },

            // 化身能力技与夜游魂衣
            Ability(BloodStalkId, BloodStalkLevel, AvatarRecastMs, MeleeRange, 340, AvatarRecastGroup),
            Ability(UnveiledGibbetId, SoulReaverLevel, AvatarRecastMs, MeleeRange, unveiledPotency, AvatarRecastGroup),
            Ability(UnveiledGallowsId, SoulReaverLevel, AvatarRecastMs, MeleeRange, unveiledPotency, AvatarRecastGroup),
            Ability(GrimSwatheId, GrimSwatheLevel, AvatarRecastMs, ConeRange, 140, AvatarRecastGroup) with
            {
                AoeRadiusYalms = ConeRange,
                AoeConeHalfAngleRadians = ConeHalfAngleRadians
            },
            Ability(GluttonyId, GluttonyLevel, GluttonyRecastMs, RangedRange, 560, GluttonyRecastGroup) with
            {
                AoeRadiusYalms = CircleRadius,
                AoeSecondaryPotencyMultiplier = GluttonyFalloffMultiplier
            },
            Ability(EnshroudId, EnshroudLevel, EnshroudRecastMs, 0, 0, EnshroudRecastGroup),
            Ability(LemuresSliceId, LemuresLevel, AvatarRecastMs, MeleeRange, lemureSlicePotency, AvatarRecastGroup),
            Ability(LemuresScytheId, LemuresLevel, AvatarRecastMs, ConeRange, 100, AvatarRecastGroup) with
            {
                AoeRadiusYalms = ConeRange,
                AoeConeHalfAngleRadians = ConeHalfAngleRadians
            },
            Ability(SacrificiumId, SacrificiumLevel, SacrificiumRecastMs, RangedRange, 700, SacrificiumRecastGroup) with
            {
                AoeRadiusYalms = CircleRadius,
                AoeSecondaryPotencyMultiplier = SacrificiumFalloffMultiplier,
                ConsumedStatuses = [OblatioStatus]
            },

            // 团辅、自保与位移
            Ability(ArcaneCircleId, ArcaneCircleLevel, ArcaneCircleRecastMs, 0, 0, ArcaneCircleRecastGroup),
            Ability(ArcaneCrestId, ArcaneCrestLevel, ArcaneCrestRecastMs, 0, 0, ArcaneCrestRecastGroup) with
            {
                AppliedStatuses = [new(CrestOfTimeBorrowedStatus, ArcaneCrestDurationMs, Side: SimulatedStatusSide.Self)]
            },
            Ability(HellsIngressId, HellsIngressLevel, HellsGateRecastMs, 0, 0, HellsGateRecastGroup) with
            {
                AnimationLockMs = 800f
            },
            Ability(HellsEgressId, HellsIngressLevel, HellsGateRecastMs, 0, 0, HellsGateRecastGroup) with
            {
                AnimationLockMs = 800f
            },
            Ability(RegressId, RegressLevel, RegressRecastMs, 30f, 0, RegressRecastGroup) with
            {
                AnimationLockMs = 800f,
                ConsumedStatuses = [ThresholdStatus]
            },

            // 近战职能技能
            Ability(SecondWindId, SecondWindLevel, SecondWindRecastMs, 0),
            Ability(BloodbathId, BloodbathLevel, BloodbathRecastMs, 0) with
            {
                AppliedStatuses = [new(BloodbathStatus, BloodbathDurationMs, Side: SimulatedStatusSide.Self)]
            },
            Ability(FeintId, FeintLevel, FeintRecastMs, FeintRange) with
            {
                AppliedStatuses = [new(FeintStatus, feintDuration)]
            },
            Ability(ArmsLengthId, ArmsLengthLevel, ArmsLengthRecastMs, 0) with
            {
                AppliedStatuses = [new(ArmsLengthStatus, ArmsLengthDurationMs, Side: SimulatedStatusSide.Self)]
            },
            Ability(TrueNorthId, TrueNorthLevel, TrueNorthRecastMs, 0) with
            {
                Charges = 2,
                AppliedStatuses = [new(TrueNorthStatus, TrueNorthDurationMs, Side: SimulatedStatusSide.Self)]
            },
            Ability(LegSweepId, LegSweepLevel, LegSweepRecastMs, MeleeRange)
        ];

        return Array.AsReadOnly(rows.Where(row => row.Level <= level).ToArray());
    }

    private static SimulatedActionSpec MeleeGcd(ActionCatalogEntry entry, byte level, int potency) =>
        SimulatedActionSpec.Gcd(entry.CanonicalId, rangeYalms: MeleeRange) with
        {
            Level = level,
            Potency = potency
        };

    private static SimulatedActionSpec SelfAoeGcd(ActionCatalogEntry entry, byte level, int potency) =>
        SimulatedActionSpec.Gcd(entry.CanonicalId, rangeYalms: 0) with
        {
            Level = level,
            Potency = potency,
            AoeFromSelf = true,
            AoeRadiusYalms = CircleRadius
        };

    private static SimulatedActionSpec ConeGcd(ActionCatalogEntry entry, byte level, int potency) =>
        SimulatedActionSpec.Gcd(entry.CanonicalId, rangeYalms: ConeRange) with
        {
            Level = level,
            Potency = potency,
            AoeRadiusYalms = ConeRange,
            AoeConeHalfAngleRadians = ConeHalfAngleRadians
        };

    private static SimulatedActionSpec Ability(uint id, byte level, long recastMs, float range, float potency = 0, ushort? group = null) =>
        SimulatedActionSpec.Ogcd(id, recastMs: recastMs, rangeYalms: range) with
        {
            Level = level,
            Potency = potency,
            RecastGroup = group
        };
}
