using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Beastmaster.BeastmasterActions;
using static AEAssist4.Jobs.Beastmaster.BeastmasterJobFacts;
using static AEAssist4.Jobs.SimulatedActionCondition;

namespace AEAssist4.Jobs.Beastmaster;

/// <summary>驯兽师（Lv 1–50）模拟动作表：包含 24 个职业动作（含 50 级升级斧）的复唱、咏唱、射程与前提效果。</summary>
public static class BeastmasterActionTable
{
    private static readonly SimulatedActionTable LevelCache = new(MaxLevel, Create);

    public static IReadOnlyList<SimulatedActionSpec> ForLevel(byte level) => LevelCache.ForLevel(level);

    private static IReadOnlyList<SimulatedActionSpec> Create(byte level)
    {
        SimulatedActionSpec[] actions =
        [
            Gcd(Smash, MinLevel, SmashPotency, MeleeRange) with { ComboDurationMs = ComboDurationMs },
            Gcd(Bite, BiteLevel, BiteBasePotency, MeleeRange) with
            {
                ComboFromActionId = Smash.CanonicalId,
                ComboPotency = BiteComboPotency,
                ComboDurationMs = ComboDurationMs
            },
            Gcd(ShieldSplitter, ShieldSplitterLevel, ShieldSplitterBasePotency, MeleeRange) with
            {
                ComboFromActionId = Bite.CanonicalId,
                ComboPotency = ShieldSplitterComboPotency,
                BreaksCombo = true
            },
            InstinctualAxe(MountainBuster, MountainBusterLevel),
            InstinctualAxe(ColdWind, ColdWindLevel),
            InstinctualAxe(SpinningAxe, SpinningAxeLevel),
            InstinctualAxe(GaleAxe, GaleAxeLevel),
            UpgradedInstinctualAxe(MountainBuster),
            UpgradedInstinctualAxe(ColdWind),
            UpgradedInstinctualAxe(SpinningAxe),
            UpgradedInstinctualAxe(GaleAxe),
            Battlehorn(Battlehorn1, MinLevel),
            Battlehorn(Battlehorn2, Battlehorn2Level),
            Battlehorn(Battlehorn3, Battlehorn3Level),
            Ogcd(SignatureMove, SignatureMoveLevel, SignatureMoveRecastMs, SignatureMoveRange, SignatureMoveBasePotency),
            Ogcd(Release, ReleaseLevel, ReleaseRecastMs, 0f, ReleasePotency) with
            {
                Preconditions = [InCombat(), OwnsStatus(KinshipStatus)],
                ConsumedStatuses = [KinshipStatus]
            },
            Ogcd(Borrow, BorrowLevel, BorrowRecastMs, 0f) with
            {
                Preconditions = [OwnsStatus(KinshipStatus)],
                ConsumedStatuses = [KinshipStatus]
            },
            Gcd(BeastTech, BeastTechLevel, BeastTechPotency, 0f),
            Ogcd(FinalSting, FinalStingLevel, FinalStingRecastMs, FinalStingRange, FinalStingPotency) with
            {
                Preconditions = [InCombat()],
                AoeRadiusYalms = FinalStingRadius
            },
            Ogcd(ShieldBash, ShieldBashLevel, ShieldBashRecastMs, ShieldBashRange, ShieldBashPotency) with
            {
                AnimationLockMs = 1100f,
                AoeRadiusYalms = ShieldBashRadius
            },
            Ogcd(Encouragement, EncouragementLevel, EncouragementRecastMs, 0f) with
            {
                Preconditions = [InCombat()]
            },
            Ogcd(Cheering, CheeringLevel, CheeringRecastMs, 0f) with
            {
                Preconditions = [InCombat()]
            },
            Gcd(Capture, MinLevel, CapturePotency, CaptureRange) with
            {
                AppliedStatuses = [new(CapturableDebuffStatus, CapturableDurationMs)]
            },
            Ogcd(Inspect, MinLevel, InspectRecastMs, InspectRange)
        ];

        return SimulatedActionTable.FilterForLevel(actions, level);
    }

    private static SimulatedActionSpec Gcd(ActionCatalogEntry action, byte unlockLevel, int potency, float range) =>
        SimulatedActionSpec.Gcd(action.CanonicalId, rangeYalms: range) with
        {
            Level = unlockLevel,
            Potency = potency,
            AoeFromSelf = action.TargetCompatibility == ActionTargetCompatibility.Self
        };

    private static SimulatedActionSpec InstinctualAxe(ActionCatalogEntry action, byte unlockLevel) =>
        SimulatedActionSpec.Gcd(action.CanonicalId, recastMs: InstinctualRecastMs, rangeYalms: MeleeRange,
            recastGroup: InstinctualRecastGroup) with
        {
            Level = unlockLevel,
            Potency = InstinctualFullTpPotency,
            UsesAdditionalGlobalCooldown = true
        };

    private static SimulatedActionSpec UpgradedInstinctualAxe(ActionCatalogEntry action) =>
        InstinctualAxe(action, MaxLevel) with
        {
            ActionId = action.AoeReplacementId,
            CanonicalId = action.CanonicalId,
            ReplacementMinLevel = MaxLevel,
            Potency = UpgradedInstinctualPotency,
            RangeYalms = AxeRange(action.AoeReplacementId),
            AoeRadiusYalms = action == GaleAxe ? UpgradedGaleAxeRange : UpgradedInstinctualRadius,
            AoeLineHalfWidthYalms = action == GaleAxe ? UpgradedGaleAxeHalfWidth : 0f,
            AnimationLockMs = 900f
        };

    private static SimulatedActionSpec Battlehorn(ActionCatalogEntry action, byte unlockLevel) =>
        SimulatedActionSpec.Ogcd(action.CanonicalId, recastMs: BattlehornRecastMs, rangeYalms: 0f, castMs: BattlehornCastMs) with
        {
            Level = unlockLevel,
            AppliedStatuses = [new(KinshipStatus, KinshipDurationMs, Side: SimulatedStatusSide.Self)]
        };

    private static SimulatedActionSpec Ogcd(ActionCatalogEntry action, byte unlockLevel, int recastMs, float range, int potency = 0) =>
        SimulatedActionSpec.Ogcd(action.CanonicalId, recastMs: recastMs, rangeYalms: range) with
        {
            Level = unlockLevel,
            Potency = potency,
            AoeFromSelf = action.TargetCompatibility == ActionTargetCompatibility.Self
        };
}
