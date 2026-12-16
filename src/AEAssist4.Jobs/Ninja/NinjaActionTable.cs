using System.Threading;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Ninja.NinjaActions;
using static AEAssist4.Jobs.Ninja.NinjaJobFacts;
using static AEAssist4.Jobs.SimulatedActionCondition;

namespace AEAssist4.Jobs.Ninja;

/// <summary>国服 7.58 忍者 PvE 动作表、等级升级替换与模拟结算规格。</summary>
public static class NinjaActionTable
{
    private const long ComboMs = 30_000;
    private const ushort TrickAttackRecastGroup = 9;
    private const ushort AssassinateRecastGroup = 10;
    private const ushort KassatsuRecastGroup = 11;
    private const ushort BunshinRecastGroup = 15;
    private const ushort MeisuiRecastGroup = 19;
    private const ushort TenChiJinRecastGroup = 20;
    private const ushort ShadeShiftRecastGroup = 21;
    private const ushort MugRecastGroup = 22;

    private static readonly IReadOnlyList<SimulatedActionSpec>?[] ByLevelCache =
        new IReadOnlyList<SimulatedActionSpec>?[MaxLevel + 1];

    public static IReadOnlyList<SimulatedActionSpec> ForLevel(byte level)
    {
        var clamped = Math.Min((int)level, MaxLevel);
        if (Volatile.Read(ref ByLevelCache[clamped]) is { } cached)
            return cached;

        var built = Create((byte)clamped);
        return Interlocked.CompareExchange(ref ByLevelCache[clamped], built, null) ?? built;
    }

    private static IReadOnlyList<SimulatedActionSpec> Create(byte level)
    {
        var spinning = level switch { >= 94 => 300, >= 84 => 220, >= 74 => 180, _ => 150 };
        var gustBase = level switch { >= 94 => 240, >= 84 => 160, _ => 100 };
        var gustCombo = level switch { >= 94 => 400, >= 84 => 360, _ => 280 };
        var aeolianBase = level switch { >= 94 => 220, >= 84 => 160, _ => 100 };
        var aeolianCombo = level switch { >= 94 => 460, >= 84 => 420, _ => 340 };
        var armorBase = level switch { >= 94 => 240, >= 84 => 180, _ => 140 };
        var armorCombo = level switch { >= 94 => 500, >= 84 => 440, _ => 380 };
        var dagger = level >= 84 ? 200 : 120;
        var gcdMs = level >= HutonHasteLevel ? HastedGcdRecastMs : BaseGcdRecastMs;

        SimulatedActionSpec[] all =
        [
            Gcd(SpinningEdge, 1, spinning, gcdMs) with { ComboDurationMs = ComboMs },
            Gcd(GustSlash, GustSlashLevel, gustBase, gcdMs) with
            {
                ComboFromActionId = SpinningEdge.CanonicalId,
                ComboPotency = gustCombo,
                ComboDurationMs = ComboMs
            },
            Gcd(AeolianEdge, AeolianEdgeLevel, aeolianBase, gcdMs) with
            {
                ComboFromActionId = GustSlash.CanonicalId,
                ComboPotency = aeolianCombo,
                ComboDurationMs = 1
            },
            Gcd(ArmorCrush, ArmorCrushLevel, armorBase, gcdMs) with
            {
                ComboFromActionId = GustSlash.CanonicalId,
                ComboPotency = armorCombo,
                ComboDurationMs = 1
            },
            Gcd(ThrowingDagger, ThrowingDaggerLevel, dagger, gcdMs, RangedReach),
            Gcd(DeathBlossom, DeathBlossomLevel, 100, gcdMs, 0f) with
            {
                AoeRadiusYalms = AoeCircleRadius,
                AoeFromSelf = true,
                ComboDurationMs = ComboMs
            },
            Gcd(HakkeMujinsatsu, HakkeMujinsatsuLevel, 100, gcdMs, 0f) with
            {
                AoeRadiusYalms = AoeCircleRadius,
                AoeFromSelf = true,
                ComboFromActionId = DeathBlossom.CanonicalId,
                ComboPotency = 120,
                ComboDurationMs = 1
            },

            MudraStart(Ten, TenLevel),
            MudraStep(Chi, ChiLevel, ChiStepRecastGroup),
            MudraStep(Jin, JinLevel, JinStepRecastGroup),
            SimulatedActionSpec.Gcd(Ninjutsu.CanonicalId, recastMs: NinjutsuRecastMs, rangeYalms: NinjutsuLongReach) with
            {
                Level = NinjutsuLevel,
                Potency = 500,
                Preconditions = [OwnsStatus(MudraStatus)]
            },

            SimulatedActionSpec.Gcd(TcjFuma.CanonicalId, recastMs: TcjGcdRecastMs, rangeYalms: NinjutsuLongReach) with
            {
                Level = TenChiJinLevel,
                Potency = 500
            },
            SimulatedActionSpec.Gcd(TcjFumaChi.CanonicalId, recastMs: TcjGcdRecastMs, rangeYalms: NinjutsuLongReach) with
            {
                Level = TenChiJinLevel,
                Potency = 500
            },
            SimulatedActionSpec.Gcd(TcjFumaJin.CanonicalId, recastMs: TcjGcdRecastMs, rangeYalms: NinjutsuLongReach) with
            {
                Level = TenChiJinLevel,
                Potency = 500
            },
            SimulatedActionSpec.Gcd(TcjKaton.CanonicalId, recastMs: TcjGcdRecastMs, rangeYalms: RangedReach) with
            {
                Level = TenChiJinLevel,
                Potency = 350,
                AoeRadiusYalms = AoeCircleRadius
            },
            SimulatedActionSpec.Gcd(TcjRaiton.CanonicalId, recastMs: TcjGcdRecastMs, rangeYalms: RangedReach) with
            {
                Level = TenChiJinLevel,
                Potency = 740
            },
            SimulatedActionSpec.Gcd(TcjHyoton.CanonicalId, recastMs: TcjGcdRecastMs, rangeYalms: RangedReach) with
            {
                Level = TenChiJinLevel,
                Potency = 350
            },
            SimulatedActionSpec.Gcd(TcjHuton.CanonicalId, recastMs: TcjGcdRecastMs, rangeYalms: RangedReach) with
            {
                Level = TenChiJinLevel,
                Potency = 240,
                AoeRadiusYalms = AoeCircleRadius
            },
            SimulatedActionSpec.Gcd(TcjDoton.CanonicalId, recastMs: TcjGcdRecastMs, rangeYalms: 0f) with
            {
                Level = TenChiJinLevel,
                Potency = 480,
                AoeRadiusYalms = AoeCircleRadius,
                AoeFromSelf = true
            },
            SimulatedActionSpec.Gcd(TcjSuiton.CanonicalId, recastMs: TcjGcdRecastMs, rangeYalms: RangedReach) with
            {
                Level = TenChiJinLevel,
                Potency = 580
            },

            Gcd(ForkedRaiju, RaijuLevel, 700, gcdMs, RangedReach) with
            {
                AnimationLockMs = 800f,
                Preconditions = [OwnsStatus(RaijuReadyStatus)],
                ConsumedStatusStack = RaijuReadyStatus
            },
            Gcd(FleetingRaiju, RaijuLevel, 700, gcdMs, MeleeRange) with
            {
                Preconditions = [OwnsStatus(RaijuReadyStatus)],
                ConsumedStatusStack = RaijuReadyStatus
            },
            Gcd(PhantomKamaitachi, PhantomKamaitachiLevel, 700, gcdMs, RangedReach) with
            {
                AoeRadiusYalms = AoeCircleRadius,
                AoeSecondaryPotencyMultiplier = 1f,
                Preconditions = [OwnsStatus(PhantomKamaitachiReadyStatus)],
                ConsumedStatuses = [PhantomKamaitachiReadyStatus]
            },

            level >= KunaisBaneLevel
                ? SimulatedActionSpec.Ogcd(KunaisBaneId, canonicalId: TrickAttack.CanonicalId, recastMs: 60_000, rangeYalms: MeleeRange) with
                {
                    Level = KunaisBaneLevel,
                    ReplacementMinLevel = KunaisBaneLevel,
                    RecastGroup = TrickAttackRecastGroup,
                    Potency = 700,
                    AoeRadiusYalms = AoeCircleRadius,
                    AoeSecondaryPotencyMultiplier = 1f,
                    AoeAppliesTargetStatuses = true,
                    Preconditions = [OwnsAnyStatus(HideStatus, ShadowWalkerStatus)],
                    ConsumedStatuses = [ShadowWalkerStatus, HideStatus],
                    ConsumeOnlyFirstAvailableStatus = true,
                    AppliedStatuses = [new(KunaisBaneDebuffStatus, 15_000)]
                }
                : SimulatedActionSpec.Ogcd(TrickAttack.CanonicalId, recastMs: 60_000, rangeYalms: MeleeRange) with
                {
                    Level = TrickAttackLevel,
                    RecastGroup = TrickAttackRecastGroup,
                    Potency = 400,
                    Preconditions = [OwnsAnyStatus(HideStatus, ShadowWalkerStatus)],
                    ConsumedStatuses = [ShadowWalkerStatus, HideStatus],
                    ConsumeOnlyFirstAvailableStatus = true,
                    AppliedStatuses = [new(TrickAttackDebuffStatus, 15_000)]
                },

            level >= DokumoriLevel
                ? SimulatedActionSpec.Ogcd(DokumoriId, canonicalId: Mug.CanonicalId, recastMs: 120_000, rangeYalms: DokumoriRange) with
                {
                    Level = DokumoriLevel,
                    ReplacementMinLevel = DokumoriLevel,
                    RecastGroup = MugRecastGroup,
                    Potency = 400,
                    AoeRadiusYalms = DokumoriRange,
                    AoeConeHalfAngleRadians = MathF.PI / 2f,
                    AoeSecondaryPotencyMultiplier = 1f,
                    AoeAppliesTargetStatuses = true,
                    AppliedStatuses = level >= HigiLevel
                        ? [new(DokumoriDebuffStatus, 20_000), SelfStatus(HigiStatus, 30_000)]
                        : [new(DokumoriDebuffStatus, 20_000)]
                }
                : SimulatedActionSpec.Ogcd(Mug.CanonicalId, recastMs: 120_000, rangeYalms: MeleeRange) with
                {
                    Level = MugLevel,
                    RecastGroup = MugRecastGroup,
                    Potency = 150,
                    AppliedStatuses = [new(MugDebuffStatus, 20_000)]
                },

            level >= DreamWithinADreamLevel
                ? SimulatedActionSpec.Ogcd(DreamWithinADreamId, canonicalId: Assassinate.CanonicalId, recastMs: 60_000, rangeYalms: MeleeRange) with
                {
                    Level = DreamWithinADreamLevel,
                    ReplacementMinLevel = DreamWithinADreamLevel,
                    RecastGroup = AssassinateRecastGroup,
                    Potency = 180
                }
                : SimulatedActionSpec.Ogcd(Assassinate.CanonicalId, recastMs: 60_000, rangeYalms: MeleeRange) with
                {
                    Level = AssassinateLevel,
                    RecastGroup = AssassinateRecastGroup,
                    Potency = 200
                },

            SimulatedActionSpec.Ogcd(Kassatsu.CanonicalId, recastMs: 60_000, rangeYalms: 0f) with
            {
                Level = KassatsuLevel,
                RecastGroup = KassatsuRecastGroup,
                Preconditions = [LacksStatus(TenChiJinStatus), LacksStatus(MudraStatus)],
                AppliedStatuses = [SelfStatus(KassatsuStatus, 15_000)]
            },

            SimulatedActionSpec.Ogcd(HellfrogMedium.CanonicalId, recastMs: 1000, rangeYalms: NinjutsuLongReach) with
            {
                Level = HellfrogMediumLevel,
                RecastGroup = NinkiSpenderRecastGroup,
                Potency = 250,
                AoeRadiusYalms = HellfrogRadius
            },
            SimulatedActionSpec.Ogcd(DeathfrogMedium.CanonicalId, recastMs: 1000, rangeYalms: NinjutsuLongReach) with
            {
                Level = HigiLevel,
                RecastGroup = NinkiSpenderRecastGroup,
                Potency = 400,
                AoeRadiusYalms = HellfrogRadius,
                Preconditions = [OwnsStatus(HigiStatus)],
                ConsumedStatuses = [HigiStatus]
            },
            SimulatedActionSpec.Ogcd(Bhavacakra.CanonicalId, recastMs: 1000, rangeYalms: MeleeRange) with
            {
                Level = BhavacakraLevel,
                RecastGroup = NinkiSpenderRecastGroup,
                Potency = 400,
                ConsumedStatuses = [MeisuiStatus]
            },
            SimulatedActionSpec.Ogcd(ZeshoMeppo.CanonicalId, recastMs: 1000, rangeYalms: MeleeRange) with
            {
                Level = HigiLevel,
                RecastGroup = NinkiSpenderRecastGroup,
                Potency = 700,
                Preconditions = [OwnsStatus(HigiStatus)],
                ConsumedStatuses = [HigiStatus, MeisuiStatus]
            },

            SimulatedActionSpec.Ogcd(TenChiJin.CanonicalId, recastMs: 120_000, rangeYalms: 0f) with
            {
                Level = TenChiJinLevel,
                RecastGroup = TenChiJinRecastGroup,
                Preconditions = [LacksStatus(KassatsuStatus), LacksStatus(MudraStatus), LacksStatus(TenChiJinStatus)],
                AppliedStatuses = level >= TenriJindoLevel
                    ? [SelfStatus(TenChiJinStatus, 6_000, 0), SelfStatus(TenriJindoReadyStatus, 30_000)]
                    : [SelfStatus(TenChiJinStatus, 6_000, 0)]
            },
            SimulatedActionSpec.Ogcd(TenriJindo.CanonicalId, recastMs: 1000, rangeYalms: RangedReach) with
            {
                Level = TenriJindoLevel,
                Potency = 1100,
                AoeRadiusYalms = AoeCircleRadius,
                Preconditions = [OwnsStatus(TenriJindoReadyStatus)],
                ConsumedStatuses = [TenriJindoReadyStatus]
            },
            SimulatedActionSpec.Ogcd(Meisui.CanonicalId, recastMs: 120_000, rangeYalms: 0f) with
            {
                Level = MeisuiLevel,
                RecastGroup = MeisuiRecastGroup,
                Preconditions = [InCombat(), OwnsStatus(ShadowWalkerStatus)],
                ConsumedStatuses = [ShadowWalkerStatus],
                AppliedStatuses = [SelfStatus(MeisuiStatus, 30_000)]
            },
            SimulatedActionSpec.Ogcd(Bunshin.CanonicalId, recastMs: 90_000, rangeYalms: 0f) with
            {
                Level = BunshinLevel,
                RecastGroup = BunshinRecastGroup,
                AppliedStatuses = level >= PhantomKamaitachiLevel
                    ? [SelfStatus(BunshinStatus, 30_000, 5), SelfStatus(PhantomKamaitachiReadyStatus, 45_000)]
                    : [SelfStatus(BunshinStatus, 30_000, 5)]
            },

            SimulatedActionSpec.Ogcd(Hide.CanonicalId, recastMs: 20_000, rangeYalms: 0f) with
            {
                Level = HideLevel,
                AppliedStatuses = [SelfStatus(HideStatus, int.MaxValue)]
            },
            SimulatedActionSpec.Ogcd(Shukuchi.CanonicalId, recastMs: 60_000, rangeYalms: RangedReach) with
            {
                Level = ShukuchiLevel,
                Charges = level >= EnhancedShukuchiLevel ? (byte)2 : (byte)1
            },
            SimulatedActionSpec.Ogcd(ShadeShift.CanonicalId, recastMs: 120_000, rangeYalms: 0f) with
            {
                Level = ShadeShiftLevel,
                RecastGroup = ShadeShiftRecastGroup,
                AppliedStatuses = [SelfStatus(ShadeShiftStatus, 20_000)]
            },
            SimulatedActionSpec.Ogcd(Feint.CanonicalId, recastMs: 90_000, rangeYalms: FeintRange) with
            {
                Level = FeintLevel,
                AppliedStatuses = [new(FeintStatus, level >= 98 ? 15_000 : 10_000)]
            },
            SimulatedActionSpec.Ogcd(TrueNorth.CanonicalId, recastMs: 45_000, rangeYalms: 0f) with
            {
                Level = TrueNorthLevel,
                Charges = 2,
                AppliedStatuses = [SelfStatus(TrueNorthStatus, 10_000)]
            },
            SimulatedActionSpec.Ogcd(ArmsLength.CanonicalId, recastMs: 120_000, rangeYalms: 0f) with
            {
                Level = ArmsLengthLevel,
                AppliedStatuses = [SelfStatus(ArmsLengthStatus, 6_000)]
            },
            SimulatedActionSpec.Ogcd(SecondWind.CanonicalId, recastMs: 120_000, rangeYalms: 0f) with
            {
                Level = SecondWindLevel
            },
            SimulatedActionSpec.Ogcd(Bloodbath.CanonicalId, recastMs: 90_000, rangeYalms: 0f) with
            {
                Level = BloodbathLevel,
                AppliedStatuses = [SelfStatus(BloodbathStatus, 20_000)]
            }
        ];

        return Array.AsReadOnly(all.Where(spec => spec.Level <= level).ToArray());
    }

    private static SimulatedActionSpec Gcd(ActionCatalogEntry action, byte level, float potency, float recastMs,
        float range = MeleeRange) =>
        SimulatedActionSpec.Gcd(action.CanonicalId, recastMs: recastMs, rangeYalms: range) with
        {
            Level = level,
            Potency = potency
        };

    private static SimulatedActionSpec MudraStart(ActionCatalogEntry action, byte level) =>
        SimulatedActionSpec.Gcd(action.CanonicalId, recastMs: MudraRecastMs, rangeYalms: 0f,
            recastGroup: MudraRecastGroup, animationLockMs: 450f) with
        {
            Level = level,
            Charges = 2,
            UsesAdditionalGlobalCooldown = true,
            Preconditions = [LacksStatus(TenChiJinStatus)]
        };

    private static SimulatedActionSpec MudraStep(ActionCatalogEntry action, byte level, ushort recastGroup) =>
        SimulatedActionSpec.Gcd(action.CanonicalId, recastMs: 500f, rangeYalms: 0f,
            recastGroup: recastGroup, animationLockMs: 450f) with
        {
            Level = level,
            Charges = 1,
            UsesAdditionalGlobalCooldown = true,
            Preconditions = [LacksStatus(TenChiJinStatus)]
        };

    private static SimulatedAppliedStatus SelfStatus(uint id, long durationMs, byte stacks = 1) =>
        new(id, durationMs, Stacks: stacks, Side: SimulatedStatusSide.Self);
}
