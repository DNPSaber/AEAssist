using System.Numerics;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Beastmaster;
using AEAssist4.Jobs.RedMage;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>验证从 BossModReborn 移植的静态目录、动画锁、ParamGrow GCD、驯兽师试炼、契约扩展及治疗查询行为。</summary>
public sealed class BmrCatalogAndHealerTests
{
    private const ulong PlayerId = 1;
    private const ulong CoHealerId = 2;
    private const ulong TankId = 3;
    private const ulong DpsId = 4;
    private const ulong OutsiderId = 99;

    [Fact]
    public void ApplicationDelayCatalogMatchesBmrValuesAndRejectsUnknown()
    {
        Assert.Equal(622, ActionApplicationDelayCatalog.Count);

        Assert.True(ActionApplicationDelayCatalog.TryGetApplicationDelaySec(25751u, out var bloodwhetting)); // WAR.Bloodwhetting
        Assert.Equal(0.40f, bloodwhetting, 3);
        Assert.Equal(400, ActionApplicationDelayCatalog.GetApplicationDelayMs(25751u));

        Assert.Equal(1790, ActionApplicationDelayCatalog.GetApplicationDelayMs(36939u)); // GNB.LionHeart
        Assert.Equal(620, ActionApplicationDelayCatalog.GetApplicationDelayMs(140u));    // WHM.Benediction
        Assert.Equal(2130, ActionApplicationDelayCatalog.GetApplicationDelayMs(25860u)); // WHM.HolyIII
        Assert.Equal(750, ActionApplicationDelayCatalog.GetApplicationDelayMs(25874u));  // AST.Macrocosmos
        Assert.Equal(45, ActionApplicationDelayCatalog.GetApplicationDelayMs(25875u));   // AST.MicrocosmosEnd
        Assert.Equal(4500, ActionApplicationDelayCatalog.GetApplicationDelayMs(7862u));  // RDM.VermilionScourge
        Assert.Equal(130, ActionApplicationDelayCatalog.GetApplicationDelayMs(3u));      // Sprint
        Assert.Equal(1140, ActionApplicationDelayCatalog.GetApplicationDelayMs(7568u));  // Esuna
        Assert.Equal(1110, ActionApplicationDelayCatalog.GetApplicationDelayMs(173u));   // Resurrection (SMN wins in BMR)

        Assert.False(ActionApplicationDelayCatalog.TryGetApplicationDelaySec(0u, out var zeroDelay));
        Assert.Equal(0f, zeroDelay);
        Assert.Equal(0, ActionApplicationDelayCatalog.GetApplicationDelayMs(999999u));
    }

    [Fact]
    public void PositionLockCatalogContainsAllLb3sJumpsAndOccultJump()
    {
        Assert.Equal(24, ActionPositionLockCatalog.Count);

        // DRG Jump / HighJump = 0.33s, Phantom OccultJump = 2.5s
        Assert.True(ActionPositionLockCatalog.TryGetPositionLockSec(92u, out var jump));
        Assert.Equal(0.33f, jump, 3);
        Assert.True(ActionPositionLockCatalog.TryGetPositionLockSec(16478u, out var highJump));
        Assert.Equal(0.33f, highJump, 3);
        Assert.True(ActionPositionLockCatalog.TryGetPositionLockSec(49077u, out var occultJump));
        Assert.Equal(2.5f, occultJump, 3);

        // LB3 groups: melee 3.67s, tank 3.77s, ranged 4.5s, caster 6.87s, healer 8.0s
        Assert.Equal(3670, ActionPositionLockCatalog.GetPositionLockMs(202u));   // FinalHeaven
        Assert.Equal(3670, ActionPositionLockCatalog.GetPositionLockMs(34866u)); // WorldSwallower
        Assert.Equal(3770, ActionPositionLockCatalog.GetPositionLockMs(199u));   // LastBastion
        Assert.Equal(3770, ActionPositionLockCatalog.GetPositionLockMs(17105u)); // GunmetalSoul
        Assert.Equal(4500, ActionPositionLockCatalog.GetPositionLockMs(4244u));  // SagittariusArrow
        Assert.Equal(6870, ActionPositionLockCatalog.GetPositionLockMs(205u));   // Meteor
        Assert.Equal(6870, ActionPositionLockCatalog.GetPositionLockMs(34867u)); // ChromaticFantasy
        Assert.Equal(8000, ActionPositionLockCatalog.GetPositionLockMs(208u));   // PulseOfLife
        Assert.Equal(8000, ActionPositionLockCatalog.GetPositionLockMs(24859u)); // TechneMakre

        Assert.False(ActionPositionLockCatalog.TryGetPositionLockSec(0u, out _));
        Assert.False(ActionPositionLockCatalog.TryGetPositionLockSec(999999u, out _));
    }

    [Theory]
    [InlineData(16480u, 1500f)] // DRG Stardiver
    [InlineData(2259u, 350f)]   // NIN Ten
    [InlineData(2261u, 350f)]   // NIN Chi
    [InlineData(2263u, 350f)]   // NIN Jin
    [InlineData(16146u, 700f)]  // GNB GnashingFang
    [InlineData(16147u, 500f)]  // GNB SavageClaw
    [InlineData(16150u, 770f)]  // GNB WickedTalon
    [InlineData(18325u, 900f)]  // BLU JKick
    [InlineData(24295u, 700f)]  // SGE Icarus
    [InlineData(25835u, 750f)]  // SMN CrimsonCyclone
    [InlineData(197u, 1930f)]   // Tank LB1 ShieldWall
    [InlineData(198u, 3860f)]   // Tank LB2 Stronghold
    [InlineData(202u, 3700f)]   // Melee LB3 FinalHeaven
    [InlineData(206u, 2100f)]   // Healer LB1 HealingWind
    [InlineData(207u, 5130f)]   // Healer LB2 BreathOfTheEarth
    [InlineData(208u, 8100f)]   // Healer LB3 PulseOfLife
    [InlineData(203u, 3100f)]   // Caster LB1 Skyshard
    [InlineData(204u, 5100f)]   // Caster LB2 Starstorm
    [InlineData(205u, 8100f)]   // Caster LB3 Meteor
    [InlineData(44893u, 1100f)] // BST ShieldBash (ShieldCharge)
    [InlineData(44930u, 900f)]  // BST BrutalRage
    [InlineData(44931u, 900f)]  // BST HawkishTalons
    [InlineData(44932u, 900f)]  // BST RisenFall
    [InlineData(44933u, 900f)]  // BST Calamity
    [InlineData(44898u, 800f)]  // BST CloudSkim1
    public void JobCatalogReturnsReconciledAnimationLocks(uint actionId, float expectedMs)
    {
        Assert.True(JobCatalog.TryGetAnimationLockMs(actionId, out var lockMs));
        Assert.Equal(expectedMs, lockMs, 2);
    }

    [Fact]
    public void RedMageManaficationExtendsMeleeComboRangeTo25Yalms()
    {
        Assert.Equal(RedMageJobFacts.MeleeRange, RedMageJobFacts.GetAdjustedMeleeRange(hasManafication: false));
        Assert.Equal(25f, RedMageJobFacts.GetAdjustedMeleeRange(hasManafication: true));
    }

    [Fact]
    public void SimulatedActionTimingComputesMultiLevelParamGrowGcdWithFloorAnd10MsTruncation()
    {
        Assert.Equal((56, 56), SimulatedActionTiming.GetParamGrow(1));
        Assert.Equal((341, 341), SimulatedActionTiming.GetParamGrow(50));
        Assert.Equal((354, 600), SimulatedActionTiming.GetParamGrow(60));
        Assert.Equal((364, 900), SimulatedActionTiming.GetParamGrow(70));
        Assert.Equal((380, 1300), SimulatedActionTiming.GetParamGrow(80));
        Assert.Equal((400, 1900), SimulatedActionTiming.GetParamGrow(90));
        Assert.Equal((420, 2780), SimulatedActionTiming.GetParamGrow(100));

        // Base speed gives exactly 2500ms at any level
        Assert.Equal(2500, SimulatedActionTiming.GcdRawMs(341, 100, 50));
        Assert.Equal(2500, SimulatedActionTiming.GcdRawMs(420, 100, 100));
        Assert.Equal(2.50f, SimulatedActionTiming.GcdRoundedSec(420, 100, 100), 3);

        // Lv100 SkS 1162 -> speedMod = 1000 - 130*(1162-420)/2780 = 1000 - 34 = 966 -> 2500*966/1000 = 2415 -> truncated 2.41s
        Assert.Equal(966, SimulatedActionTiming.SpeedStatToModifier(1162, 100));
        Assert.Equal(2415, SimulatedActionTiming.GcdRawMs(1162, 100, 100));
        Assert.Equal(2410, SimulatedActionTiming.RoundRecastTo10Ms(2415));
        Assert.Equal(2.41f, SimulatedActionTiming.GcdRoundedSec(1162, 100, 100), 3);

        // 1500ms floor
        Assert.Equal(1500, SimulatedActionTiming.GcdRawMs(4000, 50, 100));
        Assert.Equal(1.50f, SimulatedActionTiming.GcdRoundedSec(4000, 50, 100), 3);

        // Existing Lv100 API remains backward-compatible
        Assert.Equal(2415f, SimulatedActionTiming.GcdMsForSkillSpeed(1162u));
    }

    [Fact]
    public void BeastmasterCrucibleCatalogContainsItemsOffsetsKinshipsAndTrickAffinities()
    {
        Assert.Equal(68, BeastmasterCrucibleCatalog.HardcodedItemCount);
        Assert.Equal(47, BeastmasterCrucibleCatalog.PreferredKinshipCount);
        Assert.Equal(47, BeastmasterCrucibleCatalog.PreferredKinships.Length);
        Assert.Equal(50, BeastmasterCrucibleCatalog.TrickAffinityCount);
        Assert.Equal(51, BeastmasterCrucibleCatalog.TrickAffinities.Length);

        Assert.Equal(46959u, BeastmasterCrucibleCatalog.GetSpellId(CrucibleItemId.G1BeastPotion));
        Assert.Equal(48382u, BeastmasterCrucibleCatalog.GetSpellId(CrucibleItemId.SteelstingTome));
        Assert.Equal(0u, BeastmasterCrucibleCatalog.GetSpellId(CrucibleItemId.None));

        Assert.Equal(76u, BeastmasterCrucibleCatalog.GetXbmRow(CrucibleItemId.G1BeastPotion));
        Assert.Equal(CrucibleItemId.G1BeastPotion, BeastmasterCrucibleCatalog.GetFromXbmRow(76u));
        Assert.Equal(CrucibleItemId.None, BeastmasterCrucibleCatalog.GetFromXbmRow(75u));
        Assert.Equal(CrucibleItemId.None, BeastmasterCrucibleCatalog.GetFromXbmRow(999u));

        Assert.True(BeastmasterCrucibleCatalog.TryGetTrickAffinity(1, out var pet1));
        Assert.Equal(BeastmasterTrickAffinity.Red, pet1);
        Assert.True(BeastmasterCrucibleCatalog.TryGetTrickAffinity(50, out var pet50));
        Assert.Equal(BeastmasterTrickAffinity.Yellow, pet50);
        Assert.False(BeastmasterCrucibleCatalog.TryGetTrickAffinity(51, out _));
    }

    [Fact]
    public void ContractsExposeNewEventKindsPayloadsMarkersPartyCooldownsAndHints()
    {
        var ev = new CombatEvent(CombatEventKind.SystemLogMessage, PlayerId, 0u, 1000, 1, 10)
        {
            Param2 = 22u,
            Param3 = 33u,
            Param4 = 44u
        };
        Assert.Equal(22u, ev.Param2);
        Assert.Equal(33u, ev.Param3);
        Assert.Equal(44u, ev.Param4);
        Assert.True(Enum.IsDefined(CombatEventKind.TargetVfx));
        Assert.True(Enum.IsDefined(CombatEventKind.ActionRejected));
        Assert.True(Enum.IsDefined(CombatEventKind.EffectResult));
        Assert.True(Enum.IsDefined(CombatEventKind.FateInfo));
        Assert.True(Enum.IsDefined(CombatEventKind.RsvData));

        var waymarks = default(FieldWaymarkSnapshot)
            .With(FieldWaymarkSlot.A, new Vector3(1, 0, 2))
            .With(FieldWaymarkSlot.Four, new Vector3(3, 0, 4));
        Assert.Equal(2, waymarks.Count);
        Assert.True(waymarks.TryGet(FieldWaymarkSlot.A, out var posA));
        Assert.Equal(new Vector3(1, 0, 2), posA);
        Assert.False(waymarks.TryGet(FieldWaymarkSlot.B, out _));
        Assert.Equal(1, waymarks.Clear(FieldWaymarkSlot.A).Count);

        var signs = default(TargetSignSnapshot)
            .With(TargetSignSlot.Attack1, TankId)
            .With(TargetSignSlot.Attack8, DpsId);
        Assert.Equal(2, signs.Count);
        Assert.True(signs.TryGetTarget(TargetSignSlot.Attack8, out var atk8));
        Assert.Equal(DpsId, atk8);
        Assert.True(signs.TryFindSign(TankId, out var foundSlot));
        Assert.Equal(TargetSignSlot.Attack1, foundSlot);
        Assert.Equal(1, signs.With(TargetSignSlot.Attack1, 0).Count);

        var frame = MakeBaseFrame() with
        {
            FieldWaymarks = waymarks,
            TargetSigns = signs,
            NextPartyRaidBuffInMs = 12_500,
            AnyPartyInterruptReady = true,
            WorldHints = new WorldHints
            {
                IsAvailable = true,
                CleansePartyMask = 0b1010UL,
                TankBusterPlayersMask = 0b0011UL,
                NextInterruptInMs = 2_000,
                NextDispelInMs = 3_500,
                NextTankSwapInMs = 4_200
            }
        };

        Assert.Equal(12_500, RaidBuffQuery.NextPartyRaidBuffInMs(frame));
        Assert.True(InterruptQuery.AnyPartyInterruptReady(frame));
        Assert.Equal(2_000, InterruptQuery.NextInterruptInMs(frame));
        Assert.Equal(0b1010UL, EncounterCombatHintsQuery.CleansePartyMask(frame));
        Assert.Equal(0b0011UL, EncounterCombatHintsQuery.TankBusterPlayersMask(frame));
        Assert.True(EncounterCombatHintsQuery.NeedsCleanse(frame, 1));
        Assert.False(EncounterCombatHintsQuery.NeedsCleanse(frame, 0));
        Assert.True(EncounterCombatHintsQuery.IsTankBusterTarget(frame, 0));
        Assert.Equal(3_500, EncounterCombatHintsQuery.NextDispelInMs(frame));
        Assert.Equal(4_200, EncounterCombatHintsQuery.NextTankSwapInMs(frame));
    }

    [Fact]
    public void MitigationTimingUsesActionApplicationDelayCatalogWithFallback()
    {
        var window = MakeWindow(gcdRemainingMs: 1_000, remainingWeaveCapacity: 1);

        Assert.Equal(400, MitigationTiming.GetApplicationDelayMs(25751u));  // WAR.Bloodwhetting
        Assert.Equal(2130, MitigationTiming.GetApplicationDelayMs(25860u)); // WHM.HolyIII
        Assert.Equal(650, MitigationTiming.GetApplicationDelayMs(999999u)); // fallback

        // earliest = 1000ms: Bloodwhetting needs max(1600, 1400)=1600; HolyIII needs max(1600, 3130)=3130
        Assert.True(MitigationTiming.CanFollowUp(in window, remainingMs: 1_600, actionId: 25751u));
        Assert.False(MitigationTiming.CanFollowUp(in window, remainingMs: 2_500, actionId: 25860u));
        Assert.True(MitigationTiming.CanFollowUp(in window, remainingMs: 3_130, actionId: 25860u));
        Assert.True(MitigationTiming.CanFollowUp(in window, remainingMs: 1_650));
    }

    [Fact]
    public void HealerStatusQueryCoversAll14NoHealStatusesEsunaDedupAndDoom()
    {
        uint[] noHealIds = [82, 409, 810, 811, 1220, 1836, 2685, 2678, 3902, 2852, 2977, 2978, 3967, 1604];
        Assert.Equal(HealerStatusQuery.NoHealStatusCount, noHealIds.Length);
        foreach (var id in noHealIds)
            Assert.True(HealerStatusQuery.IsNoHealStatus(id));
        Assert.False(HealerStatusQuery.IsNoHealStatus(297u)); // Galvanize is a shield, not NoHealStatus

        var party = new[]
        {
            new PartyMemberSnapshot(1, CoHealerId, JobId.Scholar, 100, 1000, 1000, 10000, 10000, false)
            {
                Role = JobRole.Healer, PositionYalms = new Vector3(1, 0, 0), IsTargetable = true
            },
            new PartyMemberSnapshot(2, TankId, JobId.Warrior, 100, 400, 1000, 10000, 10000, false)
            {
                Role = JobRole.Tank, PositionYalms = new Vector3(2, 0, 0), IsTargetable = true
            },
            new PartyMemberSnapshot(3, DpsId, JobId.Dragoon, 100, 700, 1000, 10000, 10000, false)
            {
                Role = JobRole.MeleeDps, PositionYalms = new Vector3(3, 0, 0), IsTargetable = true
            }
        };

        var entities = new[]
        {
            new EntitySnapshot(CoHealerId, 0, CombatEntityCategory.PartyMember, new Vector3(1, 0, 0), 0.5f, 0f, false, true, HealerStatusQuery.EsunaActionId, 600, true, false, false, true, 1000, 1000, 10000, 10000, TankId)
            {
                CastTargetObjectId = TankId
            },
            new EntitySnapshot(OutsiderId, 0, CombatEntityCategory.Friendly, new Vector3(5, 0, 0), 0.5f, 0f, false, true, HealerStatusQuery.EsunaActionId, 600, true, false, false, true, 1000, 1000, 10000, 10000, DpsId)
            {
                CastTargetObjectId = DpsId
            }
        };

        var statuses = new[]
        {
            // Tank has dispellable debuff (covered by co-healer Esuna) + Bloodwhetting NoHeal (5s) + Doom (4s)
            new StatusSnapshot(TankId, 18u, null, 5000, 1) { CanDispel = true },
            new StatusSnapshot(TankId, 2678u, TankId, 5000, 1),
            new StatusSnapshot(TankId, 1769u, null, 4000, 1),
            // DPS has dispellable debuff (outsider casting Esuna does NOT dedup)
            new StatusSnapshot(DpsId, 18u, null, 5000, 1) { CanDispel = true }
        };

        var frame = MakeBaseFrame() with
        {
            Party = party,
            Entities = entities,
            Statuses = statuses,
            HasAnyDispellableStatus = true
        };

        Assert.True(HealerStatusQuery.IsCoHealerCastingEsunaOn(frame, TankId));
        Assert.False(HealerStatusQuery.NeedsEsunaWithDedup(frame, TankId));
        Assert.False(HealerStatusQuery.IsCoHealerCastingEsunaOn(frame, DpsId));
        Assert.True(HealerStatusQuery.NeedsEsunaWithDedup(frame, DpsId));

        var snapshot = new HealerPartySnapshot();
        snapshot.Refresh(frame);
        Assert.Equal(TankId, snapshot.DoomHealToFull?.Id);
        // Doom overrides NoHealStatus skip so Tank remains eligible as lowest HP!
        Assert.Equal(TankId, snapshot.LowestExcludingNoHeal?.Id);

        // Remove Doom from Tank -> Tank's Bloodwhetting (>1.5s) skips it, picking DPS (70%) instead!
        var frameNoDoom = frame with
        {
            Statuses = new[]
            {
                new StatusSnapshot(TankId, 2678u, TankId, 5000, 1),
                new StatusSnapshot(DpsId, 18u, null, 5000, 1) { CanDispel = true }
            }
        };
        snapshot.Refresh(frameNoDoom);
        Assert.Null(snapshot.DoomHealToFull);
        Assert.Equal(DpsId, snapshot.LowestExcludingNoHeal?.Id);
    }

    private static CombatFrame MakeBaseFrame() => new(
        new CombatFrameHeader(1000, 1, 1, 1),
        new PlayerSnapshot(PlayerId, JobId.WhiteMage, 100, Vector3.Zero, 0f, 1000, 1000, 10000, 10000, false, false, null, null, false, true, null)
        {
            Role = JobRole.Healer,
            HitboxRadiusYalms = 0.5f
        },
        new CurrentTargetSnapshot(null),
        ReadOnlyMemory<PartyMemberSnapshot>.Empty,
        ReadOnlyMemory<EntitySnapshot>.Empty,
        ReadOnlyMemory<StatusSnapshot>.Empty,
        null,
        ReadOnlyMemory<ActionStateSnapshot>.Empty,
        new EncounterSnapshot(true, 5000, null, 1, 0, DutyState.InProgress, 0, false, false, false, null),
        MakeWindow(gcdRemainingMs: 0, remainingWeaveCapacity: 2),
        new CombatEventBatch(0, 1000, new EventLoss(EventLossKind.Complete, null), ReadOnlyMemory<CombatEvent>.Empty),
        new ExecutionHistory(ReadOnlyMemory<ExecutionHistoryEntry>.Empty),
        new PriorityRequestHistory(ReadOnlyMemory<PriorityRequestHistoryEntry>.Empty),
        new TargetMemorySnapshot(null, null, null));

    private static ExecutionWindow MakeWindow(long gcdRemainingMs, int remainingWeaveCapacity) => new(
        GcdCycle: 1,
        GcdDurationMs: 2_500,
        GcdRemainingMs: gcdRemainingMs,
        GcdQueueOpenMs: 500,
        AnimationLockRemainingMs: 0,
        EstimatedLatencyMs: 0,
        SafetyMarginMs: 0,
        WeaveLockBudgetMs: 600,
        WeavesThatFit: 2,
        AllowedWeaves: 2,
        ConfirmedWeaveCount: 0,
        SubmittedWeaveReservations: 0,
        SubmittedReservations: 0,
        RemainingWeaveCapacity: remainingWeaveCapacity,
        CanSubmitGcd: gcdRemainingMs == 0,
        OgcdQueueOpen: true,
        CanSubmitOgcd: remainingWeaveCapacity > 0,
        SecondHalfOpen: false,
        ClosedForCycle: false);
}
