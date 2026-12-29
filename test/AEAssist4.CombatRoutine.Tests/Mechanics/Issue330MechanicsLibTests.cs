using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Issue #330 纯机制库共性修复行为测试（覆盖 S1 轻锐双奶分摊与全员槽位、单人塔策略门控、
/// S3-lib 短距不可避位移拦截与硬约束落点校验、S5 步进追踪 AoE 预测/疾跑/外圈风筝、S6-lib 阶段编排未来危险校验）。
/// </summary>
public sealed class Issue330MechanicsLibTests
{
    private const ulong SelfId = 268566687UL;
    private const ulong WhmH1Id = 268542412UL;
    private const ulong SgeH2Id = 268537069UL;
    private const ulong MtId = 268608617UL;
    private const ulong StId = 268718573UL;
    private const ulong SamD1Id = 268539130UL;
    private const ulong RprD2Id = 268546740UL;
    private const ulong MchD3Id = 268546004UL;
    private const ulong BossId = 1073772853UL;

    private sealed class StubEncounterModule : EncounterModule
    {
        public StubEncounterModule(ArenaBoundsSpec bounds, DutyStrategyCatalog? catalog = null)
            : base(bounds)
        {
            _catalog = catalog;
        }

        private readonly DutyStrategyCatalog? _catalog;

        protected override DutyStrategyCatalog? BuildStrategyCatalog() => _catalog;
    }

    private sealed class RecordingSink : IMechanicSink
    {
        public List<HazardSpec> Hazards { get; } = [];
        public List<HazardSpec> FutureHazards { get; } = [];
        public List<GoalHintSpec> Goals { get; } = [];
        public List<SlotAssignmentSpec> SlotAssignments { get; } = [];
        public List<SprintWindowSpec> SprintWindows { get; } = [];

        public void Clear()
        {
            Hazards.Clear();
            FutureHazards.Clear();
            Goals.Clear();
            SlotAssignments.Clear();
            SprintWindows.Clear();
        }

        public void SubmitHazard(in HazardSpec hazard) => Hazards.Add(hazard);
        public void SubmitFutureHazard(in HazardSpec hazard) => FutureHazards.Add(hazard);
        public void SetArenaBounds(in ArenaBoundsSpec bounds) { }
        public void SubmitGoal(in GoalHintSpec goal) => Goals.Add(goal);
        public void SubmitSlotAssignment(in SlotAssignmentSpec assignment) => SlotAssignments.Add(assignment);
        public void SubmitCoupledBand(in CoupledBandSpec band) { }
        public void SubmitTemporalAnchor(in TemporalAnchorSpec anchor) { }
        public void SubmitCloneProjection(in CloneProjectionSpec clone) { }
        public void SubmitDebuffWave(in DebuffWaveSpec wave) { }
        public void SubmitTrailingWave(in TrailingWaveSpec wave) { }
        public void SubmitKinematicsOverride(in KinematicsSpec kinematics) { }
        public void SubmitSprintWindow(in SprintWindowSpec sprintWindow) => SprintWindows.Add(sprintWindow);
        public void SubmitPriorityTarget(in PriorityTargetSpec priorityTarget) { }
        public void SubmitRadarMarker(in RadarMarkerSpec marker) { }
        public void SubmitCombatHint(in CombatHintSpec hint) { }
        public void SetBranchState(byte activeBranchMask, bool hasResolvedBranch, byte resolvedBranchId) { }
        public void SubmitPlatformIsland(in PlatformIslandSpec spec) { }
        public void SubmitAffordance(in AffordanceSpec spec) { }
        public void RegisterStateBinding(TraversalStateMask state, uint statusId) { }
        public void RegisterOwnedActionId(uint actionId) { }
        public void RegisterOwnedHeadmarkerId(uint headmarkerId) { }
        public void RegisterOwnedTetherId(uint tetherId) { }
        public void SubmitLineOfSightShelter(in LineOfSightShelterSpec spec) { }
        public void SubmitForbiddenFacingArc(in ForbiddenFacingArc arc) { }
    }

    private static EncounterActor MakeActor(
        ulong id,
        Vector2 posXZ,
        int slot,
        PartyPosition partyPos,
        JobRole role,
        bool isSelf = false) => new()
        {
            EntityId = id,
            PositionYalms = new Vector3(posXZ.X, 0f, posXZ.Y),
            IsPlayer = true,
            IsLocalPlayer = isSelf,
            PartySlot = slot,
            PartyPosition = partyPos,
            Role = role
        };

    [Fact]
    public void DualHealerStack_D4AssignedToH2_EvenWhenH1OrLeyLinesCloser()
    {
        // D4 (BLM) stands right next to H1 (West, 93.9, 100.3) with active Ley Lines on H1's side,
        // while H2 (SGE) is far East (108.2, 100.0). Both StackWithCast and StackWithIcon must bind
        // H1 -> Group1Mask, H2 -> Group2Mask, assign D4 to H2, and emit H1's stack circle as a hazard.
        var module = new StubEncounterModule(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        var h1Pos = new Vector2(93.9f, 100.3f);
        var h2Pos = new Vector2(108.2f, 100.0f);
        var selfPos = new Vector2(95.0f, 100.0f);

        var self = MakeActor(SelfId, selfPos, slot: 0, PartyPosition.D4, JobRole.MagicDps, isSelf: true);
        var mt = MakeActor(MtId, new Vector2(94.2f, 99.9f), slot: 1, PartyPosition.MT, JobRole.Tank);
        var st = MakeActor(StId, new Vector2(104.7f, 99.7f), slot: 2, PartyPosition.ST, JobRole.Tank);
        var h1 = MakeActor(WhmH1Id, h1Pos, slot: 3, PartyPosition.H1, JobRole.Healer);
        var h2 = MakeActor(SgeH2Id, h2Pos, slot: 4, PartyPosition.H2, JobRole.Healer);
        var d1 = MakeActor(SamD1Id, new Vector2(94.7f, 100.5f), slot: 5, PartyPosition.D1, JobRole.MeleeDps);
        var d2 = MakeActor(RprD2Id, new Vector2(106.9f, 101.5f), slot: 6, PartyPosition.D2, JobRole.MeleeDps);
        var d3 = MakeActor(MchD3Id, new Vector2(94.5f, 100.5f), slot: 7, PartyPosition.D3, JobRole.RangedDps);
        var boss = new EncounterActor { EntityId = BossId, PositionYalms = new Vector3(100f, 0f, 100f), IsHostile = true, IsTargetable = true };

        EncounterActor[] party = [self, mt, st, h1, h2, d1, d2, d3];
        var world = new EncounterWorldView
        {
            NowSec = 11.0f,
            Player = self,
            PlayerSlot = 0,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = party,
            Actors = [self, mt, st, h1, h2, d1, d2, d3, boss],
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };

        // 1. StackWithCastComponent (ex75 50046 dual-healer stack)
        var castComp = new StackWithCastComponent(module, actionId: 50046u, radiusYalms: 6f);
        castComp.OnCastStarted(in boss, new ActorCastInfo { ActionId = 50046u, TargetEntityId = WhmH1Id, EndSec = 16.0f }, nowSec: 10.0f);
        castComp.OnCastStarted(in boss, new ActorCastInfo { ActionId = 50046u, TargetEntityId = SgeH2Id, EndSec = 16.0f }, nowSec: 10.0f);
        var castSink = new RecordingSink();
        castComp.Emit(in world, castSink);

        var castRule = Assert.Single(castSink.SlotAssignments);
        Assert.Equal(SlotAssignmentMode.RoleBalancedPairStack, castRule.Mode);
        Assert.Equal(ChoreographyParsing.Group1Mask, castRule.Slots[0].AllowedPositions);
        Assert.Equal(ChoreographyParsing.Group2Mask, castRule.Slots[1].AllowedPositions);

        // Opposite-healer (H1) stack circle must be emitted as an avoidance hazard for D4.
        var oppCastHaz = Assert.Single(castSink.Hazards);
        Assert.Equal(HazardShape.Circle, oppCastHaz.Shape);
        Assert.Equal(WhmH1Id, oppCastHaz.OwnerEntityId);
        Assert.Equal(h1Pos, oppCastHaz.OriginXZ);

        // Solve with CombinatorialSlotSolver: even with active Ley Lines right at H1 (StationLeavePenalty = 12f), D4 MUST go to H2 (slot 1)!
        SlotMemberState[] members =
        [
            new()
            {
                EntityId = SelfId, PartySlotIndex = 0, PartyPosition = PartyPosition.D4, Role = JobRole.MagicDps,
                PositionXZ = selfPos, IsAlive = true, IsSelf = true,
                HasActiveStationAnchor = true, ActiveStationCenterXZ = h1Pos, ActiveStationRadiusYalms = 2.85f, StationLeavePenalty = 12f
            },
            new() { EntityId = MtId, PartySlotIndex = 1, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, PositionXZ = mt.PosXZ, IsAlive = true },
            new() { EntityId = StId, PartySlotIndex = 2, PartyPosition = PartyPosition.ST, Role = JobRole.Tank, PositionXZ = st.PosXZ, IsAlive = true },
            new() { EntityId = WhmH1Id, PartySlotIndex = 3, PartyPosition = PartyPosition.H1, Role = JobRole.Healer, PositionXZ = h1Pos, IsAlive = true },
            new() { EntityId = SgeH2Id, PartySlotIndex = 4, PartyPosition = PartyPosition.H2, Role = JobRole.Healer, PositionXZ = h2Pos, IsAlive = true },
            new() { EntityId = SamD1Id, PartySlotIndex = 5, PartyPosition = PartyPosition.D1, Role = JobRole.MeleeDps, PositionXZ = d1.PosXZ, IsAlive = true },
            new() { EntityId = RprD2Id, PartySlotIndex = 6, PartyPosition = PartyPosition.D2, Role = JobRole.MeleeDps, PositionXZ = d2.PosXZ, IsAlive = true },
            new() { EntityId = MchD3Id, PartySlotIndex = 7, PartyPosition = PartyPosition.D3, Role = JobRole.RangedDps, PositionXZ = d3.PosXZ, IsAlive = true }
        ];

        var solver = new CombinatorialSlotSolver();
        var solved = solver.Solve(in castRule, DutyStrategyRuntime.Default, members, nowSec: 11.0f);
        Assert.Equal(1, solved.SelfSlotIndex);
        Assert.Equal(h2Pos, solved.SelfAnchorXZ);

        // 2. StackWithIconComponent (HM 318 dual-healer stack) must behave identically.
        var iconComp = new StackWithIconComponent(module, iconId: 318u, resolveActionId: 50046u, radiusYalms: 6f, durationSec: 6f);
        iconComp.OnEventIcon(in h1, iconId: 318u, targetEntityId: WhmH1Id, nowSec: 10.0f);
        iconComp.OnEventIcon(in h2, iconId: 318u, targetEntityId: SgeH2Id, nowSec: 10.0f);
        var iconSink = new RecordingSink();
        iconComp.Emit(in world, iconSink);

        var iconRule = Assert.Single(iconSink.SlotAssignments);
        Assert.Equal(ChoreographyParsing.Group1Mask, iconRule.Slots[0].AllowedPositions);
        Assert.Equal(ChoreographyParsing.Group2Mask, iconRule.Slots[1].AllowedPositions);
        var oppIconHaz = Assert.Single(iconSink.Hazards);
        Assert.Equal(WhmH1Id, oppIconHaz.OwnerEntityId);
        Assert.Equal(h1Pos, oppIconHaz.OriginXZ);
    }

    [Fact]
    public void RoleBalancedPairStack_EightMembersTwoSlots_DoesNotTruncateParty()
    {
        var slots = default(SlotCandidateBuffer8);
        slots[0] = new SlotCandidateSpec
        {
            SlotIndex = 0,
            AnchorXZ = new Vector2(92f, 100f),
            CoreRadiusYalms = 4.8f,
            AllowedPositions = ChoreographyParsing.Group1Mask,
            IsVitalSlot = true
        };
        slots[1] = new SlotCandidateSpec
        {
            SlotIndex = 1,
            AnchorXZ = new Vector2(108f, 100f),
            CoreRadiusYalms = 4.8f,
            AllowedPositions = ChoreographyParsing.Group2Mask,
            IsVitalSlot = true
        };

        var rule = new SlotAssignmentSpec
        {
            RuleId = 50046u,
            StageIndex = 0,
            Mode = SlotAssignmentMode.RoleBalancedPairStack,
            SlotCount = 2,
            Slots = slots,
            ResolveAtSec = 20f,
            AllowedPartyMask = PartyBitMask.All8.Without(3).Without(4) // Exclude H1 (slot 3) & H2 (slot 4)
        };

        SlotMemberState[] members =
        [
            new() { EntityId = SelfId, PartySlotIndex = 0, PartyPosition = PartyPosition.D4, PositionXZ = new Vector2(92f, 100f), IsAlive = true, IsSelf = true },
            new() { EntityId = MtId, PartySlotIndex = 1, PartyPosition = PartyPosition.MT, PositionXZ = new Vector2(108f, 100f), IsAlive = true },
            new() { EntityId = StId, PartySlotIndex = 2, PartyPosition = PartyPosition.ST, PositionXZ = new Vector2(92f, 100f), IsAlive = true },
            new() { EntityId = WhmH1Id, PartySlotIndex = 3, PartyPosition = PartyPosition.H1, PositionXZ = new Vector2(92f, 100f), IsAlive = true },
            new() { EntityId = SgeH2Id, PartySlotIndex = 4, PartyPosition = PartyPosition.H2, PositionXZ = new Vector2(108f, 100f), IsAlive = true },
            new() { EntityId = SamD1Id, PartySlotIndex = 5, PartyPosition = PartyPosition.D1, PositionXZ = new Vector2(108f, 100f), IsAlive = true },
            new() { EntityId = RprD2Id, PartySlotIndex = 6, PartyPosition = PartyPosition.D2, PositionXZ = new Vector2(92f, 100f), IsAlive = true },
            new() { EntityId = MchD3Id, PartySlotIndex = 7, PartyPosition = PartyPosition.D3, PositionXZ = new Vector2(108f, 100f), IsAlive = true }
        ];

        var solver = new CombinatorialSlotSolver();
        var res = solver.Solve(in rule, DutyStrategyRuntime.Default, members, nowSec: 12f);

        // All 6 eligible non-carriers must be assigned (never truncated to 2!).
        Assert.Equal(6, res.AssignmentCount);
        Assert.Equal(1, res.SelfSlotIndex);

        var lp1Count = 0;
        var lp2Count = 0;
        for (var i = 0; i < res.AssignmentCount; i++)
        {
            var e = res.GetAssignment(i);
            if (e.EntityId is MtId or SamD1Id or MchD3Id)
            {
                Assert.Equal(0, e.SlotIndex);
                lp1Count++;
            }
            else
            {
                Assert.Equal(1, e.SlotIndex);
                lp2Count++;
            }
        }
        Assert.Equal(3, lp1Count);
        Assert.Equal(3, lp2Count);

        // Unmapped positions fallback must also assign all 6 balanced 3 vs 3.
        var unmappedSlots = slots;
        unmappedSlots[0] = unmappedSlots[0] with { AllowedPositions = PartyPositionMask.All };
        unmappedSlots[1] = unmappedSlots[1] with { AllowedPositions = PartyPositionMask.All };
        var unmappedRule = rule with { RuleId = 50047u, Slots = unmappedSlots };
        SlotMemberState[] unmappedMembers = new SlotMemberState[members.Length];
        for (var i = 0; i < members.Length; i++)
            unmappedMembers[i] = members[i] with { PartyPosition = PartyPosition.None };

        var balanced = solver.Solve(in unmappedRule, DutyStrategyRuntime.Default, unmappedMembers, nowSec: 12f);
        Assert.Equal(6, balanced.AssignmentCount);
        var s0 = 0;
        var s1 = 0;
        for (var i = 0; i < balanced.AssignmentCount; i++)
        {
            if (balanced.GetAssignment(i).SlotIndex == 0) s0++;
            else if (balanced.GetAssignment(i).SlotIndex == 1) s1++;
        }
        Assert.Equal(3, s0);
        Assert.Equal(3, s1);
    }

    [Fact]
    public void SingleSoakerTowers_WithCustomDutyStrategyRuntime_StillUsesSingleSoakerSolver()
    {
        // High-end duties with strategies.json create a non-singleton DutyStrategyRuntime via CreateRuntime().
        // Public SlotAssignmentSpec.IsSingleSoakerTowerSet = true with unauthored AllowedPositions = All
        // MUST still route into SolveSingleSoakerTowers (live occupancy), NOT the truncated non-single-soaker path.
        var catalog = new DutyStrategyCatalog([new DutyStrategyProfile { DutyKey = "ex75", StrategyId = "default", DisplayName = "Default" }]);
        var customRuntime = catalog.CreateRuntime(new DutyStrategySelection { StrategyId = "default" });
        Assert.False(ReferenceEquals(customRuntime, DutyStrategyRuntime.Default));

        var slots = default(SlotCandidateBuffer8);
        slots[0] = new SlotCandidateSpec { SlotIndex = 0, AnchorXZ = new Vector2(85f, 90f), CoreRadiusYalms = 3f, AllowedPositions = PartyPositionMask.All, IsVitalSlot = true };
        slots[1] = new SlotCandidateSpec { SlotIndex = 1, AnchorXZ = new Vector2(115f, 110f), CoreRadiusYalms = 3f, AllowedPositions = PartyPositionMask.All, IsVitalSlot = true };

        var rule = new SlotAssignmentSpec
        {
            RuleId = 50013u,
            StageIndex = 0,
            Mode = SlotAssignmentMode.PriorityQueue,
            SlotCount = 2,
            Slots = slots,
            ResolveAtSec = 10f,
            AllowedPartyMask = PartyBitMask.All8,
            IsSingleSoakerTowerSet = true
        };

        // Late-roster members (index 4 and 5) are standing right inside both towers; self is far away at center.
        SlotMemberState[] party =
        [
            new() { EntityId = 1UL, PartySlotIndex = 0, PositionXZ = new Vector2(100f, 100f), IsAlive = true, IsSelf = true },
            new() { EntityId = 2UL, PartySlotIndex = 1, PositionXZ = new Vector2(101f, 100f), IsAlive = true },
            new() { EntityId = 3UL, PartySlotIndex = 2, PositionXZ = new Vector2(99f, 100f), IsAlive = true },
            new() { EntityId = 4UL, PartySlotIndex = 3, PositionXZ = new Vector2(100f, 101f), IsAlive = true },
            new() { EntityId = 5UL, PartySlotIndex = 4, PositionXZ = new Vector2(85f, 90f), IsAlive = true },
            new() { EntityId = 6UL, PartySlotIndex = 5, PositionXZ = new Vector2(115f, 110f), IsAlive = true }
        ];

        var solver = new CombinatorialSlotSolver();
        var res = solver.Solve(in rule, customRuntime, party, nowSec: 4f);

        // Both towers are covered by late-roster teammates 5 & 6 -> self is released (-1)!
        Assert.Equal(-1, res.SelfSlotIndex);
        Assert.Equal(2, res.AssignmentCount);
        Assert.Contains(Enumerable.Range(0, res.AssignmentCount).Select(i => res.GetAssignment(i).EntityId), id => id == 5UL);
        Assert.Contains(Enumerable.Range(0, res.AssignmentCount).Select(i => res.GetAssignment(i).EntityId), id => id == 6UL);
    }

    [Fact]
    public void PriorityQueue_ThreeOrbsSixNonTanks_TracksAllSixTeammates()
    {
        // 3 orbs (slotCount = 3), 6 eligible non-tanks (slots 0,3,4,5,6,7; tanks at slots 1,2 excluded).
        var slots = default(SlotCandidateBuffer8);
        slots[0] = new SlotCandidateSpec { SlotIndex = 0, AnchorXZ = new Vector2(100f, 84f), CoreRadiusYalms = 2f, AllowedPositions = PartyPositionMask.All, IsVitalSlot = true };
        slots[1] = new SlotCandidateSpec { SlotIndex = 1, AnchorXZ = new Vector2(116f, 100f), CoreRadiusYalms = 2f, AllowedPositions = PartyPositionMask.All, IsVitalSlot = true };
        slots[2] = new SlotCandidateSpec { SlotIndex = 2, AnchorXZ = new Vector2(84f, 100f), CoreRadiusYalms = 2f, AllowedPositions = PartyPositionMask.All, IsVitalSlot = true };

        var nonTankMask = PartyBitMask.All8.Without(1).Without(2);
        var rule = new SlotAssignmentSpec
        {
            RuleId = 50006u,
            StageIndex = 0,
            Mode = SlotAssignmentMode.PriorityQueue,
            SlotCount = 3,
            Slots = slots,
            ResolveAtSec = 20f,
            AllowedPartyMask = nonTankMask
        };

        // Late-roster non-tanks (indices 5, 6, 7) are standing directly on the 3 orbs, while self & healers are at center.
        SlotMemberState[] members =
        [
            new() { EntityId = SelfId, PartySlotIndex = 0, PartyPosition = PartyPosition.D4, PositionXZ = new Vector2(100f, 100f), IsAlive = true, IsSelf = true },
            new() { EntityId = MtId, PartySlotIndex = 1, PartyPosition = PartyPosition.MT, PositionXZ = new Vector2(100f, 84f), IsAlive = true },
            new() { EntityId = StId, PartySlotIndex = 2, PartyPosition = PartyPosition.ST, PositionXZ = new Vector2(116f, 100f), IsAlive = true },
            new() { EntityId = WhmH1Id, PartySlotIndex = 3, PartyPosition = PartyPosition.H1, PositionXZ = new Vector2(101f, 100f), IsAlive = true },
            new() { EntityId = SgeH2Id, PartySlotIndex = 4, PartyPosition = PartyPosition.H2, PositionXZ = new Vector2(99f, 100f), IsAlive = true },
            new() { EntityId = SamD1Id, PartySlotIndex = 5, PartyPosition = PartyPosition.D1, PositionXZ = new Vector2(100f, 84.5f), IsAlive = true },
            new() { EntityId = RprD2Id, PartySlotIndex = 6, PartyPosition = PartyPosition.D2, PositionXZ = new Vector2(115.5f, 100f), IsAlive = true },
            new() { EntityId = MchD3Id, PartySlotIndex = 7, PartyPosition = PartyPosition.D3, PositionXZ = new Vector2(84.5f, 100f), IsAlive = true }
        ];

        var solver = new CombinatorialSlotSolver();
        var res = solver.Solve(in rule, DutyStrategyRuntime.Default, members, nowSec: 10f);

        // All 6 non-tanks compete: late-roster D1/D2/D3 win the 3 orbs, so self is NOT falsely assigned to collide!
        Assert.Equal(-1, res.SelfSlotIndex);
        Assert.Equal(3, res.AssignmentCount);
        var assignedIds = Enumerable.Range(0, res.AssignmentCount).Select(i => res.GetAssignment(i).EntityId).ToArray();
        Assert.Contains(SamD1Id, assignedIds);
        Assert.Contains(RprD2Id, assignedIds);
        Assert.Contains(MchD3Id, assignedIds);

        // Now verify UpdateAllyDwell tracks late-roster teammates (index 5 of 6):
        // Self initially wins slot 0, then late-roster D3 (index 5 in eligible list) parks inside slot 0 -> self rebinds!
        var solver2 = new CombinatorialSlotSolver();
        members[0] = members[0] with { PositionXZ = new Vector2(100f, 86f) };
        members[5] = members[5] with { PositionXZ = new Vector2(100f, 105f) };
        members[7] = members[7] with { PositionXZ = new Vector2(84.5f, 100f) };
        var init = solver2.Solve(in rule, DutyStrategyRuntime.Default, members, nowSec: 10f);
        Assert.Equal(0, init.SelfSlotIndex);

        // Advance past startup protection (1.2s): D1 (index 5 of 6 eligible) parks inside slot 0.
        // First tick at 11.3s (dt=0.3s < reqDwell ~0.492s): RejectedInsufficientDwell;
        // Second tick at 11.6s (cum dwell=0.6s >= reqDwell): confirms late-roster occupancy and rebinds self!
        members[0] = members[0] with { PositionXZ = new Vector2(100f, 88f) };
        members[5] = members[5] with { PositionXZ = new Vector2(100f, 84.2f) };
        solver2.Solve(in rule, DutyStrategyRuntime.Default, members, nowSec: 11.0f);
        var tooEarly = solver2.Solve(in rule, DutyStrategyRuntime.Default, members, nowSec: 11.3f);
        Assert.False(tooEarly.DidRebindSelf);
        var rebind = solver2.Solve(in rule, DutyStrategyRuntime.Default, members, nowSec: 11.6f);
        Assert.True(rebind.DidRebindSelf);
        Assert.Equal(SlotRebindReason.AllyConfirmedOccupancyFill, rebind.RebindReason);
        Assert.NotEqual(0, rebind.SelfSlotIndex);
    }

    [Fact]
    public void UnavoidableShortStep_0_4y_DoesNotTriggerSurvivalAllySnap()
    {
        // Reproduces Issue #330 F2 #1975->#1977: player is 0.42y inside the edge of an imminent AoE
        // (UrgencyTier == Unavoidable due to tight snapshot cushion), with an 8y-away safe ally (PLD)
        // offering IsSurvivalOnly Aetherial Manipulation (155). A 0.42y edge step MUST NOT unlock HardMobility!
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f));
        var cfg = SolverConfig.Default;
        var playerPos = new Vector2(100f, 105.83f); // 0.17y inside r=6 circle + 0.25y margin => ~0.42y exit
        var hazard = HazardPrimitive.CreateCircle(new Vector2(100f, 100f), radiusYalms: 6.0f, startSec: 0.05f, endSec: 0.40f, id: 50006u);

        var options = MobilityOptionBuffer.Empty;
        options.TryAdd(new MobilityEdgeOption
        {
            ActionId = 155u,
            TargetMode = MobilityEdgeTargetMode.TargetAlly,
            TargetEntityId = StId,
            FixedTargetPosXZ = new Vector2(92f, 105.83f),
            TargetHitboxRadiusYalms = 0.5f,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            MaxRangeYalms = 25f,
            AnimationLockSec = 0.6f,
            UsageCostPenaltyYalms = 6.0f,
            IsSurvivalOnly = true,
            UsageFlags = MobilityEdgeUsageFlags.Evade | MobilityEdgeUsageFlags.AllySnap
        });

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var res = solver.Solve(ws, in domain, [hazard], HardConstraintBuffer.Empty, CombatValueField.None,
            SolverPlayerState.Standing(playerPos, 6.0f), nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in options);

        Assert.True(res.RequiredMoveDistanceYalms < 1.5f,
            $"Expected short exit step (<1.5y), got {res.RequiredMoveDistanceYalms:F2}y.");
        Assert.False(res.PlannedMobility.HasAction,
            "Short 0.42y edge step must NOT unlock IsSurvivalOnly ally teleport.");
    }

    [Fact]
    public void MobilityEdgePlanner_RejectsHardConstraintViolatingLandingEvenWhenWalkViolates()
    {
        // Player is at (100, 100) with a mandatory H2 stack goal at (110, 100) (radius 3y, deadline 0.5s —
        // walking 7y in 0.5s fails so walkViolatesHard == true).
        // Ally A is at (90, 100) (wrong direction — H1 stack, WORSE violation distance: 20y > 10y).
        // Ally B is at (108, 100) (inside H2 stack — satisfies hard constraint!).
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f));
        var cfg = SolverConfig.Default;
        var playerPos = new Vector2(100f, 100f);
        var h2Goal = GoalSpec.CreateStackDisk(new Vector2(110f, 100f), stayRadiusYalms: 3.0f) with { DeadlineSec = 0.5f };
        var hard = HardConstraintBuffer.FromGoal(in h2Goal, HardConstraintPriority.Critical, id: 1u);

        // 1. Only wrong-side ally (90, 100) + wrong-side Ley Lines anchor (92, 100): MUST BOTH BE REJECTED!
        var badOptions = MobilityOptionBuffer.Empty;
        badOptions.TryAdd(new MobilityEdgeOption
        {
            ActionId = 155u,
            TargetMode = MobilityEdgeTargetMode.TargetAlly,
            TargetEntityId = SamD1Id,
            FixedTargetPosXZ = new Vector2(90f, 100f),
            TargetHitboxRadiusYalms = 0.5f,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            MaxRangeYalms = 25f,
            AnimationLockSec = 0.6f,
            UsageCostPenaltyYalms = 2.0f,
            IsSurvivalOnly = false,
            UsageFlags = MobilityEdgeUsageFlags.Evade | MobilityEdgeUsageFlags.AllySnap
        });
        badOptions.TryAdd(new MobilityEdgeOption
        {
            ActionId = 7419u,
            TargetMode = MobilityEdgeTargetMode.AnchorReturn,
            FixedTargetPosXZ = new Vector2(92f, 100f),
            KinematicsKind = MobilityEdgeKinematics.Blink,
            MaxRangeYalms = 25f,
            AnimationLockSec = 0.6f,
            UsageCostPenaltyYalms = 1.0f,
            IsSurvivalOnly = false,
            UsageFlags = MobilityEdgeUsageFlags.AnchorReturn
        });

        var solver = new HybridAvoidanceSolver();
        var resBad = solver.Solve(new SolverWorkspace(), in domain, [], in hard, CombatValueField.None,
            SolverPlayerState.Standing(playerPos, 6.0f), nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in badOptions);

        Assert.False(resBad.PlannedMobility.HasAction,
            "TargetAlly/AnchorReturn landing that worsens hard-constraint violation must be rejected even when walking also violates.");

        // 2. Control: safe ally at (108, 100) inside H2 stack IS accepted!
        var goodOptions = MobilityOptionBuffer.Empty;
        goodOptions.TryAdd(new MobilityEdgeOption
        {
            ActionId = 155u,
            TargetMode = MobilityEdgeTargetMode.TargetAlly,
            TargetEntityId = SgeH2Id,
            FixedTargetPosXZ = new Vector2(108.5f, 100f),
            TargetHitboxRadiusYalms = 0.5f,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            MaxRangeYalms = 25f,
            AnimationLockSec = 0.6f,
            UsageCostPenaltyYalms = 2.0f,
            IsSurvivalOnly = true,
            UsageFlags = MobilityEdgeUsageFlags.Evade | MobilityEdgeUsageFlags.AllySnap
        });

        var resGood = solver.Solve(new SolverWorkspace(), in domain, [], in hard, CombatValueField.None,
            SolverPlayerState.Standing(playerPos, 6.0f), nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in goodOptions);

        Assert.True(resGood.PlannedMobility.HasAction);
        Assert.Equal(SgeH2Id, resGood.PlannedMobility.TargetEntityId);
        Assert.True(h2Goal.IsSatisfiedAt(resGood.PlannedMobility.LandingPosXZ, inActiveStationAnchor: false));
    }

    [Fact]
    public void ChasingAoe_PredictsAheadFromChaserOrigin_EmitsSprintAndAllowsPerimeterKite()
    {
        var arenaSpec = ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f);
        var cwCatalog = new DutyStrategyCatalog([new DutyStrategyProfile { DutyKey = "ex75", StrategyId = "default", PreferClockwise = true }]);
        var module = new StubEncounterModule(arenaSpec, cwCatalog);
        module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "default" });

        // Fast 12-hit stepping chaser: r=6y, step=3.0y every 0.7s (4.29 y/s >= 3.5 y/s).
        var chasing = new ChasingAoeComponent(
            module,
            firstActionId: 48475u,
            repeatActionId: 49993u,
            radiusYalms: 6f,
            intervalSec: 0.7f,
            numHits: 12,
            iconId: 172u,
            tetherId: 404u,
            initialDelaySec: 6.0f,
            moveDistanceYalms: 3.0f);

        var orb = new EncounterActor { EntityId = 9001UL, PositionYalms = new Vector3(100f, 0f, 83f), IsHostile = true };
        var self = MakeActor(SelfId, new Vector2(100f, 95f), slot: 0, PartyPosition.D4, JobRole.MagicDps, isSelf: true);

        chasing.OnTethered(in orb, new ActorTetherEvent { TetherId = 404u, TargetEntityId = SelfId }, nowSec: 10.0f);
        var world0 = new EncounterWorldView { NowSec = 10.1f, DeltaSec = 0.1f, Player = self, PlayerSlot = 0, Actors = [self, orb], Arena = arenaSpec, RunState = module.RunState };
        chasing.Update(in world0);

        // Pulse 1 explodes at (100, 83) at t=16.0s; player is now running South at (100, 96).
        var selfMoved = MakeActor(SelfId, new Vector2(100f, 96f), slot: 0, PartyPosition.D4, JobRole.MagicDps, isSelf: true);
        chasing.OnEventCast(in orb, new ActorCastInfo { ActionId = 48475u, LocationXZ = new Vector2(100f, 83f), HasLocation = true }, nowSec: 16.0f);
        var world1 = new EncounterWorldView { NowSec = 16.1f, DeltaSec = 0.1f, Player = selfMoved, PlayerSlot = 0, Actors = [selfMoved, orb], Arena = arenaSpec, RunState = module.RunState };
        chasing.Update(in world1);

        var sink = new RecordingSink();
        chasing.Emit(in world1, sink);

        // Must NOT overwrite chaser origin with player position (100, 96)!
        // Immediate step (+1 from exploded 100,83 toward 100,96 by 3.0y) = (100, 86);
        // Active +1 step = (100, 89); Future +2 step = (100, 92).
        Assert.Equal(2, sink.Hazards.Count);
        Assert.True(Vector2.Distance(new Vector2(100f, 86f), sink.Hazards[0].OriginXZ) < 0.05f,
            $"Expected immediate step at (100,86), got {sink.Hazards[0].OriginXZ}");
        Assert.True(Vector2.Distance(new Vector2(100f, 89f), sink.Hazards[1].OriginXZ) < 0.05f,
            $"Expected active +1 step at (100,89), got {sink.Hazards[1].OriginXZ}");
        Assert.True(sink.Hazards[0].IsTrailingWave);
        Assert.True(sink.Hazards[1].IsTrailingWave);

        Assert.Equal(2, sink.FutureHazards.Count);
        Assert.True(Vector2.Distance(new Vector2(100f, 89f), sink.FutureHazards[0].OriginXZ) < 0.05f);
        Assert.True(Vector2.Distance(new Vector2(100f, 92f), sink.FutureHazards[1].OriginXZ) < 0.05f);

        // Must emit MandatoryHard SprintWindowSpec + outer-rim tangential kiting goal.
        var sprint = Assert.Single(sink.SprintWindows);
        Assert.Equal(SprintPriority.MandatoryHard, sprint.Priority);
        var kiteGoalHint = Assert.Single(sink.Goals);
        Assert.Equal(GoalHintKind.PointAnchor, kiteGoalHint.Kind);
        var arena = arenaSpec.ToArenaBounds();
        Assert.True(arena.SignedDistanceInside(kiteGoalHint.TargetXZ, applyPlayerInset: true) < 5.5f,
            $"Expected perimeter kite target near outer rim, got {kiteGoalHint.TargetXZ}");

        // Verify through public HybridAvoidanceSolver.Solve: with the outer-rim perimeter kite goal active,
        // turret mode does NOT push the player inward away from the outer rim into the chaser.
        var domain = WalkableDomain.FromArena(arena);
        var kiteGoal = GoalSpec.CreatePointAnchor(kiteGoalHint.TargetXZ, deadbandYalms: 2.0f, anchorWeight: 4.0f);
        var turretCfg = SolverConfig.Default with { TurretModeEnabled = true };
        var playerAtRim = SolverPlayerState.Standing(new Vector2(117.0f, 100.0f), 6.0f);
        var chaserHazard = sink.Hazards[0].ToPrimitive();
        var nextChaserHazard = sink.Hazards[1].ToPrimitive();
        var solver = new HybridAvoidanceSolver();
        var solvedKite = solver.Solve(
            new SolverWorkspace(),
            in domain,
            [chaserHazard, nextChaserHazard],
            HardConstraintBuffer.FromGoal(in kiteGoal, HardConstraintPriority.Normal, id: 1u),
            CombatValueField.None,
            in playerAtRim,
            nowSec: 16.1f,
            in turretCfg,
            [sink.FutureHazards[0].ToPrimitive(), sink.FutureHazards[1].ToPrimitive()]);

        Assert.NotEqual(SolveTier.Unavoidable, solvedKite.Tier);
        Assert.True(arena.SignedDistanceInside(solvedKite.TargetPoint, applyPlayerInset: true) < 5.5f,
            $"Solver should allow perimeter kiting along the outer rim, got {solvedKite.TargetPoint} (edgeDist={arena.SignedDistanceInside(solvedKite.TargetPoint, applyPlayerInset: true):F2}y).");
        Assert.True(chaserHazard.SignedDistance(solvedKite.TargetPoint) >= turretCfg.SafetyMarginYalms - 0.01f);
        Assert.True(nextChaserHazard.SignedDistance(solvedKite.TargetPoint) >= turretCfg.SafetyMarginYalms - 0.01f);
    }

    [Fact]
    public void PhaseChoreographyPlanner_RejectsAnchorWhenFutureHazardOverlaps()
    {
        var anchorPos = new Vector2(100f, 100f);
        var cue = new StrategyChoreographyCueDto
        {
            Id = "ex75_center_stack",
            ResolveOffsetMs = 12_000,
            PreMoveLeadMs = 6_000,
            HardCommitLeadMs = 1_500,
            Assignments =
            [
                new ChoreographyRoleAssignmentDto
                {
                    Roles = ["D4"],
                    Anchor = new ChoreographyAnchorDto { Frame = "ArenaCenter", X = 0f, Z = 0f, ToleranceYalms = 2.0f }
                }
            ]
        };

        var catalog = new DutyStrategyCatalog([new DutyStrategyProfile { DutyKey = "ex75", StrategyId = "default", Choreography = [cue] }]);
        var runtime = catalog.CreateRuntime(new DutyStrategySelection { StrategyId = "default" });
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(anchorPos, 20f));
        var input = new PhaseChoreographyInput
        {
            NowSec = 8.0f,
            CombatElapsedMs = 8_000,
            LocalPartyPosition = PartyPosition.D4,
            PlayerXZ = new Vector2(108f, 92f),
            ArenaCenterXZ = anchorPos,
            MoveSpeedYalmsPerSec = 6.0f,
            SafetyMarginYalms = 0.25f,
            SnapshotCushionSec = 0.35f
        };

        // 1. Without overlapping future hazards -> emits SoftDrift to center.
        var evalSafe = PhaseChoreographyPlanner.Evaluate(runtime, in input, in domain, ReadOnlySpan<HazardPrimitive>.Empty);
        Assert.Equal(ChoreographyStage.SoftDrift, evalSafe.Stage);
        Assert.Equal(anchorPos, evalSafe.ResolvedAnchorXZ);

        // 2. With an upcoming FutureHazard overlapping center at t=11.0s..12.0s (within 6s lookahead, activeHazards empty) -> yields!
        var futureHaz = HazardPrimitive.CreateCircle(anchorPos, radiusYalms: 5.0f, startSec: 11.0f, endSec: 12.0f, id: 50041u);
        var evalBlocked = PhaseChoreographyPlanner.Evaluate(
            runtime, in input, in domain, ReadOnlySpan<HazardPrimitive>.Empty, ReadOnlySpan<uint>.Empty, [futureHaz]);
        Assert.Equal(ChoreographyStage.YieldedToRuntimeSensor, evalBlocked.Stage);

        // 3. Control: FutureHazard far outside anchor at (85, 85) -> still emits SoftDrift!
        var distantFuture = HazardPrimitive.CreateCircle(new Vector2(85f, 85f), radiusYalms: 4.0f, startSec: 11.0f, endSec: 12.0f, id: 50042u);
        var evalDistant = PhaseChoreographyPlanner.Evaluate(
            runtime, in input, in domain, ReadOnlySpan<HazardPrimitive>.Empty, ReadOnlySpan<uint>.Empty, [distantFuture]);
        Assert.Equal(ChoreographyStage.SoftDrift, evalDistant.Stage);
    }
}
