using System.Threading;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Samurai.SamuraiActions;
using static AEAssist4.Jobs.Samurai.SamuraiJobFacts;
using static AEAssist4.Jobs.SimulatedActionCondition;

namespace AEAssist4.Jobs.Samurai;

/// <summary>国服 7.58 武士 1–100 级 PvE 动作表、威力、复唱、充能与状态效果。</summary>
public static class SamuraiActionTable
{
    private const ushort SharedSeneiGurenRecast = 22;
    private static readonly IReadOnlyList<SimulatedActionSpec>?[] ByLevelCache = new IReadOnlyList<SimulatedActionSpec>?[MaxLevel + 1];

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
        var starterId = level >= GyofuLevel ? GyofuId : Hakaze.CanonicalId;
        var aoeStarterId = level >= FukoLevel ? Fuko.CanonicalId : Fuga.CanonicalId;
        var iaijutsuCastMs = level >= EnhancedIaijutsuLevel ? 1300L : 1800L;
        var hissatsuRecastMs = level >= EnhancedHissatsuLevel ? 60_000 : 120_000;

        var hakazePotency = level >= WayOfTheSamuraiLevel ? 200 : 180;
        var jinpuBase = JinpuShifuBasePotency(level);
        var jinpuCombo = JinpuShifuComboPotency(level);
        var finisherBase = FinisherBasePotency(level);
        var gekkoCombo = GekkoKashaComboPotency(level);
        var yukikazeCombo = YukikazeComboPotency(level);
        var midarePotency = MidarePotency(level);
        var higanDotPotency = level >= WayOfTheSamuraiIIILevel ? 50 : level >= WayOfTheSamuraiIILevel ? 45 : 40;
        var ogiPotency = level >= WayOfTheSamuraiIIILevel ? 1000 : 900;
        var shohaPotency = level >= WayOfTheSamuraiIIILevel ? 640 : 560;
        var feintDuration = level >= EnhancedFeintLevel ? EnhancedFeintDurationMs : FeintDurationMs;

        var specs = new List<SimulatedActionSpec>(40)
        {
            level >= GyofuLevel
                ? Gcd(GyofuId, GyofuLevel, 240, MeleeRange, canonicalId: Hakaze.CanonicalId) with
                {
                    ComboDurationMs = ComboDurationMs
                }
                : Gcd(Hakaze.CanonicalId, 1, hakazePotency, MeleeRange) with
                {
                    ComboDurationMs = ComboDurationMs
                },
            Gcd(Jinpu.CanonicalId, JinpuLevel, jinpuBase, MeleeRange) with
            {
                ComboFromActionId = starterId,
                ComboPotency = jinpuCombo,
                ComboDurationMs = ComboDurationMs
            },
            Gcd(Shifu.CanonicalId, ShifuLevel, jinpuBase, MeleeRange) with
            {
                ComboFromActionId = starterId,
                ComboPotency = jinpuCombo,
                ComboDurationMs = ComboDurationMs
            },
            Gcd(Yukikaze.CanonicalId, YukikazeLevel, finisherBase, MeleeRange) with
            {
                ComboFromActionId = starterId,
                ComboPotency = yukikazeCombo,
                // 保留 1ms 以便 ApplyAfterAction 确认连击命中，同时在下一帧自动失效。
                ComboDurationMs = 1
            },
            Gcd(Gekko.CanonicalId, GekkoLevel, finisherBase, MeleeRange) with
            {
                ComboFromActionId = Jinpu.CanonicalId,
                ComboPotency = gekkoCombo,
                ComboDurationMs = 1
            },
            Gcd(Kasha.CanonicalId, KashaLevel, finisherBase, MeleeRange) with
            {
                ComboFromActionId = Shifu.CanonicalId,
                ComboPotency = gekkoCombo,
                ComboDurationMs = 1
            },
            Gcd(Enpi.CanonicalId, EnpiLevel, 100, EnpiRange),
            level >= FukoLevel
                ? Gcd(Fuko.CanonicalId, FukoLevel, 100, 0) with
                {
                    AoeRadiusYalms = CircleRadius,
                    AoeFromSelf = true,
                    ComboDurationMs = ComboDurationMs
                }
                : Gcd(Fuga.CanonicalId, FugaLevel, 90, ConeRadius) with
                {
                    AoeRadiusYalms = ConeRadius,
                    AoeConeHalfAngleRadians = ConeHalfAngleRadians,
                    ComboDurationMs = ComboDurationMs
                },
            Gcd(Mangetsu.CanonicalId, MangetsuLevel, 100, 0) with
            {
                ComboFromActionId = aoeStarterId,
                ComboPotency = 120,
                AoeRadiusYalms = CircleRadius,
                AoeFromSelf = true,
                ComboDurationMs = 1
            },
            Gcd(Oka.CanonicalId, OkaLevel, 100, 0) with
            {
                ComboFromActionId = aoeStarterId,
                ComboPotency = 120,
                AoeRadiusYalms = CircleRadius,
                AoeFromSelf = true,
                ComboDurationMs = 1
            },
            Gcd(Higanbana.CanonicalId, HiganbanaLevel, 200, IaijutsuRange, castMs: iaijutsuCastMs) with
            {
                AppliedStatuses = [new(HiganbanaStatus, HiganbanaDurationMs, Potency: higanDotPotency)]
            },
            Gcd(TenkaGoken.CanonicalId, TenkaGokenLevel, 300, 0, castMs: iaijutsuCastMs) with
            {
                AoeRadiusYalms = GokenRadius,
                AoeFromSelf = true
            },
            Gcd(MidareSetsugekka.CanonicalId, MidareSetsugekkaLevel, midarePotency, IaijutsuRange, castMs: iaijutsuCastMs) with
            {
                GuaranteedCriticalDirectHit = true
            },
            Gcd(TendoGoken.CanonicalId, TendoLevel, 410, 0, castMs: iaijutsuCastMs) with
            {
                AoeRadiusYalms = GokenRadius,
                AoeFromSelf = true
            },
            Gcd(TendoSetsugekka.CanonicalId, TendoLevel, 1100, IaijutsuRange, castMs: iaijutsuCastMs) with
            {
                GuaranteedCriticalDirectHit = true
            },
            Gcd(KaeshiGoken.CanonicalId, TsubameGaeshiLevel, 300, 0) with
            {
                AoeRadiusYalms = GokenRadius,
                AoeFromSelf = true
            },
            Gcd(KaeshiSetsugekka.CanonicalId, TsubameGaeshiLevel, midarePotency, IaijutsuRange) with
            {
                GuaranteedCriticalDirectHit = true
            },
            Gcd(TendoKaeshiGoken.CanonicalId, TendoLevel, 410, 0) with
            {
                AoeRadiusYalms = GokenRadius,
                AoeFromSelf = true
            },
            Gcd(TendoKaeshiSetsugekka.CanonicalId, TendoLevel, 1100, IaijutsuRange) with
            {
                GuaranteedCriticalDirectHit = true
            },
            Gcd(OgiNamikiri.CanonicalId, OgiNamikiriLevel, ogiPotency, ConeRadius, castMs: 1300) with
            {
                AoeRadiusYalms = ConeRadius,
                AoeConeHalfAngleRadians = ConeHalfAngleRadians,
                AoeSecondaryPotencyMultiplier = SecondaryFalloff60,
                GuaranteedCriticalDirectHit = true
            },
            Gcd(KaeshiNamikiri.CanonicalId, OgiNamikiriLevel, ogiPotency, ConeRadius) with
            {
                AoeRadiusYalms = ConeRadius,
                AoeConeHalfAngleRadians = ConeHalfAngleRadians,
                AoeSecondaryPotencyMultiplier = SecondaryFalloff60,
                GuaranteedCriticalDirectHit = true
            },
            Ogcd(Shinten.CanonicalId, ShintenLevel, 1000, 250, MeleeRange),
            Ogcd(Kyuten.CanonicalId, KyutenLevel, 1000, 100, 0) with
            {
                AoeRadiusYalms = CircleRadius,
                AoeFromSelf = true
            },
            Ogcd(Gyoten.CanonicalId, GyotenLevel, 5000, 100, GyotenRange) with { AnimationLockMs = 800f },
            Ogcd(Yaten.CanonicalId, YatenLevel, 10_000, 100, YatenRange) with
            {
                AnimationLockMs = 800f,
                AppliedStatuses = [SelfStatus(EnhancedEnpiStatus, EnhancedEnpiDurationMs)]
            },
            Ogcd(Hagakure.CanonicalId, HagakureLevel, 5000, 0, 0),
            Ogcd(Guren.CanonicalId, GurenLevel, hissatsuRecastMs, 400, LineLength, recastGroup: SharedSeneiGurenRecast) with
            {
                AoeRadiusYalms = LineLength,
                AoeLineHalfWidthYalms = LineHalfWidth
            },
            Ogcd(Senei.CanonicalId, SeneiLevel, hissatsuRecastMs, 800, MeleeRange, recastGroup: SharedSeneiGurenRecast),
            Ogcd(Meditate.CanonicalId, MeditateLevel, 60_000, 0, 0) with
            {
                AppliedStatuses = [SelfStatus(MeditateStatus, 15_000)]
            },
            Ogcd(MeikyoShisui.CanonicalId, MeikyoShisuiLevel, 55_000, 0, 0,
                charges: (byte)(level >= EnhancedMeikyoShisuiLevel ? 2 : 1)),
            Ogcd(Ikishoten.CanonicalId, IkishotenLevel, 120_000, 0, 0) with
            {
                Preconditions = [InCombat()]
            },
            Ogcd(Shoha.CanonicalId, ShohaLevel, 15_000, shohaPotency, LineLength) with
            {
                AoeRadiusYalms = LineLength,
                AoeLineHalfWidthYalms = LineHalfWidth,
                AoeSecondaryPotencyMultiplier = SecondaryFalloff60
            },
            Ogcd(Zanshin.CanonicalId, ZanshinLevel, 1000, 940, ConeRadius) with
            {
                AoeRadiusYalms = ConeRadius,
                AoeConeHalfAngleRadians = ConeHalfAngleRadians,
                AoeSecondaryPotencyMultiplier = SecondaryFalloff60
            },
            level >= TengentsuLevel
                ? Ogcd(TengentsuId, TengentsuLevel, 15_000, 0, 0, canonicalId: ThirdEye.CanonicalId) with
                {
                    AppliedStatuses = [SelfStatus(TengentsuStatus, ThirdEyeDurationMs)]
                }
                : Ogcd(ThirdEye.CanonicalId, ThirdEyeLevel, 15_000, 0, 0) with
                {
                    AppliedStatuses = [SelfStatus(ThirdEyeStatus, ThirdEyeDurationMs)]
                },
            Ogcd(SecondWind.CanonicalId, SecondWindLevel, 120_000, 0, 0),
            Ogcd(LegSweep.CanonicalId, LegSweepLevel, 40_000, 0, MeleeRange),
            Ogcd(Bloodbath.CanonicalId, BloodbathLevel, 90_000, 0, 0) with
            {
                AppliedStatuses = [SelfStatus(BloodbathStatus, BloodbathDurationMs)]
            },
            Ogcd(Feint.CanonicalId, FeintLevel, 90_000, 0, FeintRange) with
            {
                AppliedStatuses = [new(FeintStatus, feintDuration)]
            },
            Ogcd(ArmsLength.CanonicalId, ArmsLengthLevel, 120_000, 0, 0) with
            {
                AppliedStatuses = [SelfStatus(ArmsLengthStatus, ArmsLengthDurationMs)]
            },
            Ogcd(TrueNorth.CanonicalId, TrueNorthLevel, 45_000, 0, 0, charges: 2) with
            {
                AppliedStatuses = [SelfStatus(TrueNorthStatus, TrueNorthDurationMs)]
            }
        };

        return Array.AsReadOnly(specs.Where(spec => spec.Level <= level).ToArray());
    }

    public static int JinpuShifuBasePotency(byte level) =>
        level >= WayOfTheSamuraiIIILevel ? 140 : level >= WayOfTheSamuraiLevel ? 120 : 100;

    public static int JinpuShifuComboPotency(byte level) =>
        level >= WayOfTheSamuraiIIILevel ? 300 : level >= WayOfTheSamuraiLevel ? 280 : 240;

    public static int FinisherBasePotency(byte level) =>
        level >= WayOfTheSamuraiIIILevel ? 160 : level >= WayOfTheSamuraiIILevel ? 110 : 100;

    public static int GekkoKashaComboPotency(byte level) =>
        level >= WayOfTheSamuraiIIILevel ? 420 : level >= WayOfTheSamuraiIILevel ? 390 : 360;

    public static int YukikazeComboPotency(byte level) =>
        level >= WayOfTheSamuraiIIILevel ? 340 : level >= WayOfTheSamuraiIILevel ? 300 : 280;

    public static int EnhancedEnpiPotency(byte level) =>
        level >= WayOfTheSamuraiIIILevel ? 270 : level >= WayOfTheSamuraiIILevel ? 260 : 250;

    public static int MidarePotency(byte level) =>
        level >= WayOfTheSamuraiIIILevel ? 680 : level >= WayOfTheSamuraiIILevel ? 620 : 600;

    private static SimulatedActionSpec Gcd(
        uint actionId,
        byte level,
        float potency,
        float rangeYalms,
        uint canonicalId = 0,
        long castMs = 0) =>
        SimulatedActionSpec.Gcd(actionId, canonicalId: canonicalId, rangeYalms: rangeYalms, castMs: castMs) with
        {
            Level = level,
            Potency = potency,
            AoeFromSelf = rangeYalms == 0
        };

    private static SimulatedActionSpec Ogcd(
        uint actionId,
        byte level,
        int recastMs,
        float potency,
        float rangeYalms,
        byte charges = 1,
        ushort? recastGroup = null,
        uint canonicalId = 0) =>
        SimulatedActionSpec.Ogcd(actionId, canonicalId: canonicalId, recastMs: recastMs, rangeYalms: rangeYalms) with
        {
            Level = level,
            Potency = potency,
            Charges = charges,
            RecastGroup = recastGroup,
            AoeFromSelf = rangeYalms == 0
        };

    private static SimulatedAppliedStatus SelfStatus(uint id, long durationMs) =>
        new(id, durationMs, Side: SimulatedStatusSide.Self);
}
