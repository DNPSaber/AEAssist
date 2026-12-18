using System.Threading;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Dancer.DancerJobFacts;
using static AEAssist4.Jobs.SimulatedActionCondition;
using static AEAssist4.Jobs.SimulatedActionSpec;

namespace AEAssist4.Jobs.Dancer;

/// <summary>国服 7.58 舞者 1–100 级等级同步动作表、复唱、射程、威力与状态效果。</summary>
public static class DancerActionTable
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
        var dynamic = level >= DynamicDancerLevel;
        var cascadePotency = dynamic ? 220 : 200;
        var fountainPotency = dynamic ? 120 : 100;
        var fountainComboPotency = dynamic ? 280 : 260;
        var reverseCascadePotency = dynamic ? 280 : 260;
        var fountainfallPotency = dynamic ? 340 : 320;
        var saberPotency = dynamic ? 540 : 480;
        var fanDancePotency = dynamic ? 180 : 150;
        var fanDanceIIIPotency = dynamic ? 220 : 200;
        var fanDanceIVPotency = dynamic ? 460 : 300;
        var doubleStandardPotency = dynamic ? 850 : 720;
        var quadTechnicalPotency = dynamic ? 1300 : 1200;
        var shieldSambaRecast = level >= EnhancedShieldSambaLevel ? EnhancedShieldSambaRecastMs : ShieldSambaRecastMs;
        var enAvantCharges = (byte)(level >= EnAvantThreeChargesLevel ? 3 : 2);

        var standardFinishStatuses = BuildStandardFinishStatuses(level);
        var technicalFinishStatuses = BuildTechnicalFinishStatuses(level);
        var standardConsumed = new[] { StandardStepStatus };
        var technicalConsumed = new[] { TechnicalStepStatus };

        SimulatedActionSpec[] rows =
        [
            // 单体基础连击与触发
            Weapon(CascadeId, 1, cascadePotency, comboDurationMs: ComboDurationMs) with
            {
                AppliedStatuses =
                [
                    new(SilkenSymmetryStatus, ProcDurationMs, ProcPermille: 500, Side: SimulatedStatusSide.Self)
                ]
            },
            Weapon(FountainId, FountainLevel, fountainPotency, comboFrom: CascadeId, comboPotency: fountainComboPotency) with
            {
                BreaksCombo = true,
                AppliedStatuses =
                [
                    new(SilkenFlowStatus, ProcDurationMs, Condition: ComboAfter(CascadeId), ProcPermille: 500, Side: SimulatedStatusSide.Self)
                ]
            },
            Weapon(ReverseCascadeId, ReverseCascadeLevel, reverseCascadePotency) with
            {
                Preconditions = [OwnsAnyStatus(SilkenSymmetryStatus, FlourishingSymmetryStatus)],
                ConsumedStatuses = [SilkenSymmetryStatus, FlourishingSymmetryStatus],
                ConsumeOnlyFirstAvailableStatus = true
            },
            Weapon(FountainfallId, FountainfallLevel, fountainfallPotency) with
            {
                Preconditions = [OwnsAnyStatus(SilkenFlowStatus, FlourishingFlowStatus)],
                ConsumedStatuses = [SilkenFlowStatus, FlourishingFlowStatus],
                ConsumeOnlyFirstAvailableStatus = true
            },

            // 群体基础连击与触发（以自身为圆心 5 米）
            SelfAoeWeapon(WindmillId, WindmillLevel, 120, comboDurationMs: ComboDurationMs) with
            {
                AppliedStatuses =
                [
                    new(SilkenSymmetryStatus, ProcDurationMs, ProcPermille: 500, Side: SimulatedStatusSide.Self)
                ]
            },
            SelfAoeWeapon(BladeshowerId, BladeshowerLevel, 100, comboFrom: WindmillId, comboPotency: 160) with
            {
                BreaksCombo = true,
                AppliedStatuses =
                [
                    new(SilkenFlowStatus, ProcDurationMs, Condition: ComboAfter(WindmillId), ProcPermille: 500, Side: SimulatedStatusSide.Self)
                ]
            },
            SelfAoeWeapon(RisingWindmillId, RisingWindmillLevel, 160) with
            {
                Preconditions = [OwnsAnyStatus(SilkenSymmetryStatus, FlourishingSymmetryStatus)],
                ConsumedStatuses = [SilkenSymmetryStatus, FlourishingSymmetryStatus],
                ConsumeOnlyFirstAvailableStatus = true
            },
            SelfAoeWeapon(BloodshowerId, BloodshowerLevel, 200) with
            {
                Preconditions = [OwnsAnyStatus(SilkenFlowStatus, FlourishingFlowStatus)],
                ConsumedStatuses = [SilkenFlowStatus, FlourishingFlowStatus],
                ConsumeOnlyFirstAvailableStatus = true
            },

            // 起舞与舞步
            Gcd(StandardStepId, recastMs: StandardStepRecastMs, rangeYalms: 0, recastGroup: StandardStepCooldownGroup) with
            {
                Level = StandardStepLevel,
                UsesAdditionalGlobalCooldown = true,
                FixedAdditionalGcdMs = DanceStartGcdMs,
                AppliedStatuses = [new(StandardStepStatus, DanceStepWindowMs, Side: SimulatedStatusSide.Self)]
            },
            Gcd(TechnicalStepId, recastMs: TechnicalStepRecastMs, rangeYalms: 0, recastGroup: TechnicalStepCooldownGroup) with
            {
                Level = TechnicalStepLevel,
                UsesAdditionalGlobalCooldown = true,
                FixedAdditionalGcdMs = DanceStartGcdMs,
                AppliedStatuses = [new(TechnicalStepStatus, DanceStepWindowMs, Side: SimulatedStatusSide.Self)]
            },
            Step(EmboiteId),
            Step(EntrechatId),
            Step(JeteId),
            Step(PirouetteId),

            // 舞步结束与衍生技
            Finish(StandardFinishId, StandardStepLevel, 360) with
            {
                ConsumedStatuses = standardConsumed,
                AppliedStatuses = standardFinishStatuses
            },
            Finish(SingleStandardFinishId, StandardStepLevel, 540) with
            {
                ConsumedStatuses = standardConsumed,
                AppliedStatuses = standardFinishStatuses
            },
            Finish(DoubleStandardFinishId, StandardStepLevel, doubleStandardPotency) with
            {
                ConsumedStatuses = standardConsumed,
                AppliedStatuses = standardFinishStatuses
            },
            Finish(TechnicalFinishId, TechnicalStepLevel, 350) with
            {
                ConsumedStatuses = technicalConsumed,
                AppliedStatuses = technicalFinishStatuses
            },
            Finish(SingleTechnicalFinishId, TechnicalStepLevel, 540) with
            {
                ConsumedStatuses = technicalConsumed,
                AppliedStatuses = technicalFinishStatuses
            },
            Finish(DoubleTechnicalFinishId, TechnicalStepLevel, 720) with
            {
                ConsumedStatuses = technicalConsumed,
                AppliedStatuses = technicalFinishStatuses
            },
            Finish(TripleTechnicalFinishId, TechnicalStepLevel, 900) with
            {
                ConsumedStatuses = technicalConsumed,
                AppliedStatuses = technicalFinishStatuses
            },
            Finish(QuadrupleTechnicalFinishId, TechnicalStepLevel, quadTechnicalPotency) with
            {
                ConsumedStatuses = technicalConsumed,
                AppliedStatuses = technicalFinishStatuses
            },
            Finish(TillanaId, TillanaLevel, 600, recastMs: BaseGcdMs) with
            {
                Preconditions = [OwnsStatus(FlourishingFinishStatus)],
                ConsumedStatuses = [FlourishingFinishStatus]
            },
            Gcd(FinishingMoveId, recastMs: StandardStepRecastMs, rangeYalms: 0, recastGroup: StandardStepCooldownGroup) with
            {
                Level = FinishingMoveLevel,
                UsesAdditionalGlobalCooldown = true,
                Potency = 850,
                AoeRadiusYalms = FinishRadius,
                AoeSecondaryPotencyMultiplier = FinishFalloffMultiplier,
                AoeFromSelf = true,
                Preconditions = [OwnsStatus(FinishingMoveReadyStatus)],
                ConsumedStatuses = [FinishingMoveReadyStatus],
                AppliedStatuses = standardFinishStatuses
            },

            // 灵光与预备高威战技
            Gcd(SaberDanceId, rangeYalms: AttackRange) with
            {
                Level = SaberDanceLevel,
                Potency = saberPotency,
                AoeRadiusYalms = SaberSplashRadius,
                AoeSecondaryPotencyMultiplier = FinishFalloffMultiplier
            },
            Gcd(DanceOfTheDawnId, rangeYalms: AttackRange) with
            {
                Level = DanceOfTheDawnLevel,
                Potency = 1000,
                AoeRadiusYalms = SaberSplashRadius,
                AoeSecondaryPotencyMultiplier = FinishFalloffMultiplier,
                ConsumedStatuses = [DanceOfTheDawnReadyStatus]
            },
            Gcd(StarfallDanceId, rangeYalms: StarfallLineLength) with
            {
                Level = StarfallDanceLevel,
                Potency = 600,
                AoeRadiusYalms = StarfallLineLength,
                AoeLineHalfWidthYalms = StarfallLineHalfWidth,
                AoeSecondaryPotencyMultiplier = StarfallFalloffMultiplier,
                GuaranteedCriticalDirectHit = true,
                Preconditions = [OwnsStatus(FlourishingStarfallStatus)],
                ConsumedStatuses = [FlourishingStarfallStatus]
            },
            Gcd(LastDanceId, rangeYalms: AttackRange) with
            {
                Level = LastDanceLevel,
                Potency = 540,
                AoeRadiusYalms = SaberSplashRadius,
                AoeSecondaryPotencyMultiplier = FinishFalloffMultiplier,
                Preconditions = [OwnsStatus(LastDanceReadyStatus)],
                ConsumedStatuses = [LastDanceReadyStatus]
            },

            // 舞者能力技
            Ogcd(ClosedPositionId, recastMs: ClosedPositionRecastMs, rangeYalms: ClosedPositionRange) with
            {
                Level = ClosedPositionLevel,
                AppliedStatuses =
                [
                    new(ClosedPositionStatus, int.MaxValue, Side: SimulatedStatusSide.Self),
                    new(EspritStatus, int.MaxValue, Side: SimulatedStatusSide.Self),
                    new(DancePartnerStatus, int.MaxValue, Side: SimulatedStatusSide.Target)
                ]
            },
            Ogcd(FanDanceId, recastMs: FanDanceRecastMs, rangeYalms: AttackRange) with
            {
                Level = FanDanceLevel,
                Potency = fanDancePotency,
                AppliedStatuses = level >= FanDanceIIILevel
                    ? [new(ThreefoldFanDanceStatus, ProcDurationMs, ProcPermille: 500, Side: SimulatedStatusSide.Self)]
                    : null
            },
            Ogcd(FanDanceIIId, recastMs: FanDanceRecastMs, rangeYalms: 0) with
            {
                Level = FanDanceIILevel,
                Potency = 100,
                AoeRadiusYalms = AoeSelfRadius,
                AoeFromSelf = true,
                AppliedStatuses = level >= FanDanceIIILevel
                    ? [new(ThreefoldFanDanceStatus, ProcDurationMs, ProcPermille: 500, Side: SimulatedStatusSide.Self)]
                    : null
            },
            Ogcd(FanDanceIIIId, recastMs: FanDanceRecastMs, rangeYalms: AttackRange) with
            {
                Level = FanDanceIIILevel,
                Potency = fanDanceIIIPotency,
                AoeRadiusYalms = SaberSplashRadius,
                AoeSecondaryPotencyMultiplier = FinishFalloffMultiplier,
                Preconditions = [OwnsStatus(ThreefoldFanDanceStatus)],
                ConsumedStatuses = [ThreefoldFanDanceStatus]
            },
            Ogcd(FanDanceIVId, recastMs: FanDanceRecastMs, rangeYalms: FanDanceIVRange) with
            {
                Level = FanDanceIVLevel,
                Potency = fanDanceIVPotency,
                AoeRadiusYalms = FanDanceIVRange,
                AoeConeHalfAngleRadians = FanDanceIVHalfAngleRadians,
                AoeSecondaryPotencyMultiplier = FinishFalloffMultiplier,
                Preconditions = [OwnsStatus(FourfoldFanDanceStatus)],
                ConsumedStatuses = [FourfoldFanDanceStatus]
            },
            Ogcd(EnAvantId, recastMs: EnAvantRecastMs, rangeYalms: 0) with
            {
                Level = EnAvantLevel,
                Charges = enAvantCharges,
                AnimationLockMs = 800f
            },
            Ogcd(DevilmentId, recastMs: DevilmentRecastMs, rangeYalms: 0) with
            {
                Level = DevilmentLevel,
                AppliedStatuses = level >= StarfallDanceLevel
                    ?
                    [
                        new(DevilmentStatus, DevilmentDurationMs, Side: SimulatedStatusSide.Self),
                        new(FlourishingStarfallStatus, StarfallDurationMs, Side: SimulatedStatusSide.Self)
                    ]
                    : [new(DevilmentStatus, DevilmentDurationMs, Side: SimulatedStatusSide.Self)]
            },
            Ogcd(ShieldSambaId, recastMs: shieldSambaRecast, rangeYalms: 0) with
            {
                Level = ShieldSambaLevel,
                AppliedStatuses = [new(ShieldSambaStatus, ShieldSambaDurationMs, Side: SimulatedStatusSide.Self)]
            },
            Ogcd(FlourishId, recastMs: FlourishRecastMs, rangeYalms: 0) with
            {
                Level = FlourishLevel,
                Preconditions = [InCombat()],
                AppliedStatuses = BuildFlourishStatuses(level)
            },
            Ogcd(ImprovisationId, recastMs: ImprovisationRecastMs, rangeYalms: 0) with
            {
                Level = ImprovisationLevel,
                AppliedStatuses = [new(ImprovisationStatus, ImprovisationDurationMs, Side: SimulatedStatusSide.Self)]
            },
            Ogcd(ImprovisedFinishId, recastMs: FanDanceRecastMs, rangeYalms: 0) with
            {
                Level = ImprovisationLevel,
                Preconditions = [OwnsStatus(ImprovisationStatus)],
                ConsumedStatuses = [ImprovisationStatus],
                AppliedStatuses = [new(ImprovisedFinishStatus, ImprovisedFinishDurationMs, Side: SimulatedStatusSide.Self)]
            },
            Ogcd(CuringWaltzId, recastMs: CuringWaltzRecastMs, rangeYalms: 0) with
            {
                Level = CuringWaltzLevel
            },

            // 远敏职能技能
            Ogcd(SecondWindId, recastMs: SecondWindRecastMs, rangeYalms: 0) with { Level = SecondWindLevel },
            Ogcd(ArmsLengthId, recastMs: ArmsLengthRecastMs, rangeYalms: 0) with
            {
                Level = ArmsLengthLevel,
                AppliedStatuses = [new(ArmsLengthStatus, ArmsLengthDurationMs, Side: SimulatedStatusSide.Self)]
            },
            Ogcd(HeadGrazeId, recastMs: GrazeRecastMs, rangeYalms: AttackRange) with { Level = HeadGrazeLevel },
            Ogcd(FootGrazeId, recastMs: GrazeRecastMs, rangeYalms: AttackRange) with { Level = FootGrazeLevel },
            Ogcd(LegGrazeId, recastMs: GrazeRecastMs, rangeYalms: AttackRange) with { Level = LegGrazeLevel },
            Ogcd(PelotonId, recastMs: PelotonRecastMs, rangeYalms: 0) with { Level = PelotonLevel }
        ];

        return Array.AsReadOnly(rows.Where(row => row.Level <= level).ToArray());
    }

    private static SimulatedAppliedStatus[] BuildFlourishStatuses(byte level)
    {
        if (level >= FinishingMoveLevel)
        {
            return
            [
                new(FlourishingSymmetryStatus, ProcDurationMs, Side: SimulatedStatusSide.Self),
                new(FlourishingFlowStatus, ProcDurationMs, Side: SimulatedStatusSide.Self),
                new(ThreefoldFanDanceStatus, ProcDurationMs, Side: SimulatedStatusSide.Self),
                new(FourfoldFanDanceStatus, ProcDurationMs, Side: SimulatedStatusSide.Self),
                new(FinishingMoveReadyStatus, ProcDurationMs, Side: SimulatedStatusSide.Self)
            ];
        }

        if (level >= FanDanceIVLevel)
        {
            return
            [
                new(FlourishingSymmetryStatus, ProcDurationMs, Side: SimulatedStatusSide.Self),
                new(FlourishingFlowStatus, ProcDurationMs, Side: SimulatedStatusSide.Self),
                new(ThreefoldFanDanceStatus, ProcDurationMs, Side: SimulatedStatusSide.Self),
                new(FourfoldFanDanceStatus, ProcDurationMs, Side: SimulatedStatusSide.Self)
            ];
        }

        return
        [
            new(FlourishingSymmetryStatus, ProcDurationMs, Side: SimulatedStatusSide.Self),
            new(FlourishingFlowStatus, ProcDurationMs, Side: SimulatedStatusSide.Self),
            new(ThreefoldFanDanceStatus, ProcDurationMs, Side: SimulatedStatusSide.Self)
        ];
    }

    private static SimulatedAppliedStatus[] BuildStandardFinishStatuses(byte level)
    {
        if (level >= LastDanceLevel)
        {
            return
            [
                new(StandardFinishStatus, StandardFinishDurationMs, Side: SimulatedStatusSide.Self),
                new(EspritStatus, StandardFinishDurationMs, Side: SimulatedStatusSide.Self),
                new(LastDanceReadyStatus, ProcDurationMs, Side: SimulatedStatusSide.Self)
            ];
        }

        if (level >= SaberDanceLevel)
        {
            return
            [
                new(StandardFinishStatus, StandardFinishDurationMs, Side: SimulatedStatusSide.Self),
                new(EspritStatus, StandardFinishDurationMs, Side: SimulatedStatusSide.Self)
            ];
        }

        return [new(StandardFinishStatus, StandardFinishDurationMs, Side: SimulatedStatusSide.Self)];
    }

    private static SimulatedAppliedStatus[] BuildTechnicalFinishStatuses(byte level)
    {
        if (level >= DanceOfTheDawnLevel)
        {
            return
            [
                new(TechnicalFinishStatus, TechnicalFinishDurationMs, Side: SimulatedStatusSide.Self),
                new(TechnicalEspritStatus, TechnicalFinishDurationMs, Side: SimulatedStatusSide.Self),
                new(FlourishingFinishStatus, ProcDurationMs, Side: SimulatedStatusSide.Self),
                new(DanceOfTheDawnReadyStatus, ProcDurationMs, Side: SimulatedStatusSide.Self)
            ];
        }

        if (level >= TillanaLevel)
        {
            return
            [
                new(TechnicalFinishStatus, TechnicalFinishDurationMs, Side: SimulatedStatusSide.Self),
                new(TechnicalEspritStatus, TechnicalFinishDurationMs, Side: SimulatedStatusSide.Self),
                new(FlourishingFinishStatus, ProcDurationMs, Side: SimulatedStatusSide.Self)
            ];
        }

        if (level >= SaberDanceLevel)
        {
            return
            [
                new(TechnicalFinishStatus, TechnicalFinishDurationMs, Side: SimulatedStatusSide.Self),
                new(TechnicalEspritStatus, TechnicalFinishDurationMs, Side: SimulatedStatusSide.Self)
            ];
        }

        return [new(TechnicalFinishStatus, TechnicalFinishDurationMs, Side: SimulatedStatusSide.Self)];
    }

    private static SimulatedActionSpec Weapon(uint id, byte level, float potency,
        long comboDurationMs = 0, uint comboFrom = 0, float comboPotency = 0) =>
        Gcd(id, rangeYalms: AttackRange) with
        {
            Level = level,
            Potency = potency,
            ComboDurationMs = comboDurationMs,
            ComboFromActionId = comboFrom,
            ComboPotency = comboPotency
        };

    private static SimulatedActionSpec SelfAoeWeapon(uint id, byte level, float potency,
        long comboDurationMs = 0, uint comboFrom = 0, float comboPotency = 0) =>
        Gcd(id, rangeYalms: 0) with
        {
            Level = level,
            Potency = potency,
            AoeRadiusYalms = AoeSelfRadius,
            AoeFromSelf = true,
            ComboDurationMs = comboDurationMs,
            ComboFromActionId = comboFrom,
            ComboPotency = comboPotency
        };

    private static SimulatedActionSpec Step(uint id) =>
        Gcd(id, recastMs: StepGcdMs, rangeYalms: 0) with { Level = StandardStepLevel };

    private static SimulatedActionSpec Finish(uint id, byte level, float potency, long recastMs = FinishGcdMs) =>
        Gcd(id, recastMs: recastMs, rangeYalms: 0) with
        {
            Level = level,
            Potency = potency,
            AoeRadiusYalms = FinishRadius,
            AoeSecondaryPotencyMultiplier = FinishFalloffMultiplier,
            AoeFromSelf = true
        };
}
