using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>Phase 1 分组处理共享引擎与组件纯库单元测试。</summary>
public sealed class GroupingEnginePhase1Tests
{
    private static EncounterActor MakeActor(
        ulong id,
        int slot,
        PartyPosition pos,
        JobRole role,
        Vector2 xz,
        bool isSelf = false,
        bool isHostile = false) => new()
    {
        EntityId = id,
        PartySlot = slot,
        PartyPosition = pos,
        Role = role,
        PositionYalms = new Vector3(xz.X, 0f, xz.Y),
        IsPlayer = isSelf,
        IsLocalPlayer = isSelf,
        IsHostile = isHostile
    };

    private static EncounterWorldView MakeWorld(
        EncounterActor[] party,
        int selfSlot,
        float nowSec = 10f,
        EncounterStatus[]? statuses = null,
        EncounterActor? primaryBoss = null) => new()
    {
        NowSec = nowSec,
        DeltaSec = 0.016f,
        PhaseId = "P1",
        Player = party[selfSlot],
        PlayerSlot = selfSlot,
        PrimaryBoss = primaryBoss ?? default,
        HasPrimaryBoss = primaryBoss.HasValue,
        Party = party,
        Actors = party,
        Statuses = statuses ?? [],
        Arena = ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f),
        RunState = new EncounterRunState()
    };

    private static EncounterActor[] BuildStandardParty(int selfSlot = 0) =>
    [
        MakeActor(1, 0, PartyPosition.MT, JobRole.Tank, new Vector2(100f, 92f), isSelf: selfSlot == 0),
        MakeActor(2, 1, PartyPosition.ST, JobRole.Tank, new Vector2(100f, 108f), isSelf: selfSlot == 1),
        MakeActor(3, 2, PartyPosition.H1, JobRole.Healer, new Vector2(92f, 100f), isSelf: selfSlot == 2),
        MakeActor(4, 3, PartyPosition.H2, JobRole.Healer, new Vector2(108f, 100f), isSelf: selfSlot == 3),
        MakeActor(5, 4, PartyPosition.D1, JobRole.MeleeDps, new Vector2(94f, 106f), isSelf: selfSlot == 4),
        MakeActor(6, 5, PartyPosition.D2, JobRole.MeleeDps, new Vector2(106f, 106f), isSelf: selfSlot == 5),
        MakeActor(7, 6, PartyPosition.D3, JobRole.RangedDps, new Vector2(94f, 94f), isSelf: selfSlot == 6),
        MakeActor(8, 7, PartyPosition.D4, JobRole.MagicDps, new Vector2(106f, 94f), isSelf: selfSlot == 7)
    ];

    private static SlotMemberState[] BuildSlotMembers(EncounterActor[] party, int selfSlot)
    {
        var members = new SlotMemberState[party.Length];
        for (var i = 0; i < party.Length; i++)
        {
            members[i] = new SlotMemberState
            {
                EntityId = party[i].EntityId,
                PartySlotIndex = i,
                PartyPosition = party[i].PartyPosition,
                Role = party[i].Role,
                PositionXZ = party[i].PosXZ,
                MoveSpeedYalmsPerSec = 6f,
                IsAlive = true,
                IsSelf = i == selfSlot
            };
        }
        return members;
    }

    [Fact]
    public void PartyGroupHelper_LightParty_RoleSplit_PartnerPairs_And_ClockSpots()
    {
        Assert.True(PartyGroupHelper.AreSameLightParty(PartyPosition.MT, PartyPosition.D3));
        Assert.True(PartyGroupHelper.AreOppositeLightParties(PartyPosition.H1, PartyPosition.H2));
        Assert.False(PartyGroupHelper.AreOppositeLightParties(PartyPosition.MT, PartyPosition.None));

        Assert.Equal(PartyGroupHelper.SupportsMask, PartyGroupHelper.ResolveRoleSplitMask(PartyPosition.ST));
        Assert.Equal(PartyGroupHelper.DpsMask, PartyGroupHelper.ResolveRoleSplitMask(PartyPosition.D4));

        Assert.Equal(
            PartyPositionMask.MT | PartyPositionMask.D1,
            PartyGroupHelper.ResolvePartnerPairMask(PartyPosition.D1, PartnerPairPreset.SupportMelee));
        Assert.Equal(
            PartyPositionMask.MT | PartyPositionMask.D3,
            PartyGroupHelper.ResolvePartnerPairMask(PartyPosition.MT, PartnerPairPreset.ClockAdjacent));

        Assert.Equal(new Vector2(0f, -1f), PartyGroupHelper.GetStandardClockDirectionXZ(PartyPosition.MT));
        Assert.Equal(new Vector2(1f, 0f), PartyGroupHelper.GetStandardClockDirectionXZ(PartyPosition.H2));
        Assert.Equal(new Vector2(0f, 1f), PartyGroupHelper.GetStandardClockDirectionXZ(PartyPosition.ST));
        Assert.Equal(new Vector2(-1f, 0f), PartyGroupHelper.GetStandardClockDirectionXZ(PartyPosition.H1));

        // Auto mode distinguishes 2x4 LP, 2x4 RoleSplit, and 4x2 PartnerPairs
        ReadOnlySpan<PartyPosition> lpCarriers = [PartyPosition.H1, PartyPosition.H2];
        Assert.True(PartyGroupHelper.TryResolveCarrierGroupMask(PartyGroupingMode.Auto, lpCarriers, 0, out var g1));
        Assert.Equal(ChoreographyParsing.Group1Mask, g1);

        ReadOnlySpan<PartyPosition> roleCarriers = [PartyPosition.MT, PartyPosition.D3];
        Assert.True(PartyGroupHelper.TryResolveCarrierGroupMask(PartyGroupingMode.Auto, roleCarriers, 1, out var dpsMask));
        Assert.Equal(PartyGroupHelper.DpsMask, dpsMask);

        ReadOnlySpan<PartyPosition> partnerCarriers = [PartyPosition.MT, PartyPosition.ST, PartyPosition.H1, PartyPosition.H2];
        Assert.True(PartyGroupHelper.TryResolveCarrierGroupMask(PartyGroupingMode.Auto, partnerCarriers, 2, out var h1Pair));
        Assert.Equal(PartyPositionMask.H1 | PartyPositionMask.D3, h1Pair);
    }

    [Fact]
    public void EncounterWorldView_TryResolveIconTargetSlot_UsesTargetWhenActorIsBoss()
    {
        var party = BuildStandardParty(selfSlot: 4);
        var boss = MakeActor(999, -1, PartyPosition.None, JobRole.None, new Vector2(100f, 100f), isHostile: true);
        var world = MakeWorld(party, selfSlot: 4, primaryBoss: boss);

        Assert.True(world.TryResolveIconTargetSlot(in boss, targetEntityId: 5UL, out var slot, out var resolvedId));
        Assert.Equal(4, slot);
        Assert.Equal(5UL, resolvedId);

        // targetEntityId == 0 falls back to actor
        Assert.True(world.TryResolveIconTargetSlot(in party[2], targetEntityId: 0UL, out var fallbackSlot, out var fallbackId));
        Assert.Equal(2, fallbackSlot);
        Assert.Equal(3UL, fallbackId);
    }

    [Fact]
    public void CombinatorialSlotSolver_PriorityQueue_NeverAssignsForbiddenSlot()
    {
        var party = BuildStandardParty(selfSlot: 0);
        var members = BuildSlotMembers(party, selfSlot: 0);
        var slots = default(SlotCandidateBuffer8);
        slots[0] = new SlotCandidateSpec
        {
            SlotIndex = 0,
            AnchorXZ = new Vector2(100f, 92f),
            CoreRadiusYalms = 2f,
            ForbiddenPartyMask = PartyBitMask.FromSlot(0),
            IsVitalSlot = true
        };
        var rule = new SlotAssignmentSpec
        {
            RuleId = 9001u,
            StageIndex = 0,
            Mode = SlotAssignmentMode.PriorityQueue,
            SlotCount = 1,
            Slots = slots,
            ResolveAtSec = 18f,
            AllowedPartyMask = PartyBitMask.FromSlot(0)
        };

        var solver = new CombinatorialSlotSolver();
        var result = solver.Solve(in rule, DutyStrategyRuntime.Default, members, nowSec: 10f);
        Assert.Equal(-1, result.SelfSlotIndex);
        Assert.Equal(0, result.AssignmentCount);
    }

    [Theory]
    [InlineData(2, 4, 4, 0)]
    [InlineData(4, 2, 2, 2)]
    [InlineData(3, 3, 2, 3)]
    [InlineData(1, 8, 8, 8)]
    public void CombinatorialSlotSolver_MultiSoakerCapacity_AssignsAll8Players(int towerCount, int cap0, int cap1, int cap2)
    {
        var party = BuildStandardParty(selfSlot: 0);
        var members = BuildSlotMembers(party, selfSlot: 0);
        var slots = default(SlotCandidateBuffer8);
        var expectedCaps = new[] { cap0, cap1, cap2, 2 };
        for (var i = 0; i < towerCount; i++)
        {
            slots[i] = new SlotCandidateSpec
            {
                SlotIndex = (byte)i,
                AnchorXZ = new Vector2(90f + (i * 6f), 100f),
                CoreRadiusYalms = 3f,
                MinSoakers = (byte)expectedCaps[i],
                MaxSoakers = (byte)expectedCaps[i],
                IsVitalSlot = true
            };
        }

        var rule = new SlotAssignmentSpec
        {
            RuleId = (uint)(9100 + towerCount),
            StageIndex = 0,
            Mode = SlotAssignmentMode.PriorityQueue,
            SlotCount = (byte)towerCount,
            Slots = slots,
            ResolveAtSec = 18f,
            AllowedPartyMask = PartyBitMask.All8
        };

        var solver = new CombinatorialSlotSolver();
        var result = solver.Solve(in rule, DutyStrategyRuntime.Default, members, nowSec: 10f);
        Assert.Equal(8, result.AssignmentCount);
        Assert.InRange(result.SelfSlotIndex, 0, towerCount - 1);

        var counts = new int[towerCount];
        for (var i = 0; i < result.AssignmentCount; i++)
            counts[result.GetAssignment(i).SlotIndex]++;
        for (var s = 0; s < towerCount; s++)
            Assert.Equal(expectedCaps[s], counts[s]);
    }

    [Fact]
    public void Towers_MultiSoaker_EmitsCapacitiesAndAssignsAll8()
    {
        var module = new TestEncounterModule();
        var towers = new Towers(module, actionId: 50001u, defaultRadiusYalms: 3f, defaultMinSoakers: 2, defaultMaxSoakers: 2);
        for (var i = 0; i < 4; i++)
        {
            towers.AddTower(new TowerSpec
            {
                SourceEntityId = (ulong)(100 + i),
                PosXZ = new Vector2(92f + (i * 5f), 100f),
                RadiusYalms = 3f,
                MinSoakers = 2,
                MaxSoakers = 2,
                ResolveAtSec = 18f
            });
        }

        var party = BuildStandardParty(selfSlot: 4);
        var world = MakeWorld(party, selfSlot: 4, nowSec: 10f);
        var sink = new RecordingMechanicSink();
        towers.Emit(in world, sink);

        Assert.Single(sink.SlotAssignments);
        var spec = sink.SlotAssignments[0];
        Assert.False(spec.IsSingleSoakerTowerSet);
        Assert.Equal(2, spec.Slots[0].MinSoakers);
        Assert.Equal(2, spec.Slots[0].MaxSoakers);

        var solver = new CombinatorialSlotSolver();
        var res = solver.Solve(in spec, DutyStrategyRuntime.Default, BuildSlotMembers(party, 4), nowSec: 10f);
        Assert.Equal(8, res.AssignmentCount);
    }

    [Fact]
    public void StackWithCast_4x2PartnerStacks_AssignsPartnerAndAvoidsOther3()
    {
        var module = new TestEncounterModule();
        var comp = new StackWithCastComponent(module, actionId: 40001u, radiusYalms: 4f, minSize: 2, maxSize: 2, groupingMode: PartyGroupingMode.PartnerPairs);
        var party = BuildStandardParty(selfSlot: 4); // D1 pairs with MT (slot 0)
        var boss = MakeActor(999, -1, PartyPosition.None, JobRole.None, new Vector2(100f, 100f), isHostile: true);

        // 4 Supports carry partner stacks
        for (var s = 0; s < 4; s++)
            comp.OnCastStarted(in boss, new ActorCastInfo { ActionId = 40001u, TargetEntityId = party[s].EntityId, EndSec = 15f }, nowSec: 10f);

        var world = MakeWorld(party, selfSlot: 4, nowSec: 10f, primaryBoss: boss);
        var sink = new RecordingMechanicSink();
        comp.Emit(in world, sink);

        Assert.Single(sink.SlotAssignments);
        Assert.Equal(4, sink.SlotAssignments[0].SlotCount);
        Assert.Equal(PartyPositionMask.MT | PartyPositionMask.D1, sink.SlotAssignments[0].Slots[0].AllowedPositions);
        // Excluded carriers decrement per-slot non-carrier capacity (2 -> 1)
        Assert.Equal(1, sink.SlotAssignments[0].Slots[0].MinSoakers);
        Assert.Equal(1, sink.SlotAssignments[0].Slots[0].MaxSoakers);
        // Local player (D1) must avoid the other 3 stacks (ST, H1, H2)
        Assert.Equal(3, sink.Hazards.Count);
    }

    [Fact]
    public void StackWithCast_DynamicForbiddenAndStatus_ExcludesLocalPlayer()
    {
        const uint vulnStatus = 7777u;
        var module = new TestEncounterModule();
        var comp = new StackWithCastComponent(module, actionId: 40002u, radiusYalms: 5f, forbiddenStatusId: vulnStatus);
        var party = BuildStandardParty(selfSlot: 4);
        var boss = MakeActor(999, -1, PartyPosition.None, JobRole.None, new Vector2(100f, 100f), isHostile: true);
        comp.OnCastStarted(in boss, new ActorCastInfo { ActionId = 40002u, TargetEntityId = party[2].EntityId, EndSec = 15f }, nowSec: 10f);

        var world = MakeWorld(party, selfSlot: 4, nowSec: 10f, statuses: [new EncounterStatus { TargetEntityId = party[4].EntityId, StatusId = vulnStatus }], primaryBoss: boss);
        var sink = new RecordingMechanicSink();
        comp.Emit(in world, sink);

        Assert.Empty(sink.Goals);
        Assert.Single(sink.Hazards);

        // Dynamic SetForbiddenPlayers also works after reset of status
        comp.SetForbiddenPlayers(PartyBitMask.FromSlot(4));
        var cleanWorld = MakeWorld(party, selfSlot: 4, nowSec: 10f, primaryBoss: boss);
        sink.Clear();
        comp.Emit(in cleanWorld, sink);
        Assert.Empty(sink.Goals);
        Assert.Single(sink.Hazards);
    }

    [Fact]
    public void LineStackComponent_TwoConcurrentLightPartyStacks_DoNotOverwrite()
    {
        var module = new TestEncounterModule();
        var comp = new LineStackComponent(module, iconId: 0x100u, resolveActionId: 41001u, lengthYalms: 40f, halfWidthYalms: 2.5f);
        var party = BuildStandardParty(selfSlot: 4); // D1 is G1 -> should join H1 (slot 2), avoid H2 (slot 3)
        var boss = MakeActor(999, -1, PartyPosition.None, JobRole.None, new Vector2(100f, 100f), isHostile: true);

        comp.OnEventIcon(in boss, 0x100u, party[2].EntityId, nowSec: 10f);
        comp.OnEventIcon(in boss, 0x100u, party[3].EntityId, nowSec: 10f);
        Assert.Equal(2, comp.ActiveCount);

        var world = MakeWorld(party, selfSlot: 4, nowSec: 10f, primaryBoss: boss);
        var sink = new RecordingMechanicSink();
        comp.Emit(in world, sink);

        Assert.Single(sink.Goals);
        Assert.Equal(party[2].EntityId, sink.Goals[0].TargetEntityId);
        Assert.Single(sink.Hazards);
        Assert.Equal(party[3].EntityId, sink.Hazards[0].OwnerEntityId);

        // Resolving H1's stack removes H1 and keeps H2 active (even though both share boss as SourceId)
        comp.OnEventCast(in boss, new ActorCastInfo { ActionId = 41001u, TargetEntityId = party[2].EntityId }, nowSec: 12f);
        Assert.Equal(1, comp.ActiveCount);
        sink.Clear();
        comp.Emit(in world, sink);
        Assert.Single(sink.Goals);
        Assert.Equal(party[3].EntityId, sink.Goals[0].TargetEntityId);
    }

    [Fact]
    public void WildChargeComponent_TwoConcurrentCharges_EmitsOneGoalAndOneAvoidHazard()
    {
        var module = new TestEncounterModule();
        var comp = new WildChargeComponent(module, actionId: 42001u, halfWidthYalms: 3f, lengthYalms: 30f);
        var party = BuildStandardParty(selfSlot: 4); // D1 (G1) matches H1 (slot 2)
        var boss = MakeActor(999, -1, PartyPosition.None, JobRole.None, new Vector2(100f, 100f), isHostile: true);

        comp.OnCastStarted(in boss, new ActorCastInfo { ActionId = 42001u, TargetEntityId = party[2].EntityId, EndSec = 15f }, nowSec: 10f);
        comp.OnCastStarted(in boss, new ActorCastInfo { ActionId = 42001u, TargetEntityId = party[3].EntityId, EndSec = 15f }, nowSec: 10f);

        var world = MakeWorld(party, selfSlot: 4, nowSec: 10f, primaryBoss: boss);
        var sink = new RecordingMechanicSink();
        comp.Emit(in world, sink);

        Assert.Single(sink.Goals);
        Assert.Single(sink.Hazards);
        Assert.Equal(party[3].EntityId, sink.Hazards[0].OwnerEntityId);
    }

    [Fact]
    public void TetherComponent_TankAlreadyHoldingTether_DoesNotInterceptSecondTether()
    {
        var module = new TestEncounterModule();
        var comp = new TetherComponent(module, tetherId: 84u, kind: TetherMechanicKind.InterceptTether, tanksOnlyIntercept: true);
        var party = BuildStandardParty(selfSlot: 0); // MT holds tether #1
        var boss = MakeActor(999, -1, PartyPosition.None, JobRole.None, new Vector2(100f, 100f), isHostile: true);

        comp.OnTethered(in boss, new ActorTetherEvent { TargetEntityId = party[0].EntityId, TetherId = 84u }, nowSec: 10f);
        comp.OnTethered(in boss, new ActorTetherEvent { TargetEntityId = party[4].EntityId, TetherId = 84u }, nowSec: 10f);

        var mtWorld = MakeWorld(party, selfSlot: 0, nowSec: 10f, primaryBoss: boss);
        var sink = new RecordingMechanicSink();
        comp.Emit(in mtWorld, sink);
        Assert.Empty(sink.Goals);

        // Free tank (ST, slot 1) gets exactly 1 intercept goal targeting the non-tank tether
        var stWorld = MakeWorld(party, selfSlot: 1, nowSec: 10f, primaryBoss: boss);
        sink.Clear();
        comp.Emit(in stWorld, sink);
        Assert.Single(sink.Goals);
    }

    [Fact]
    public void CooperativeHazardResolver_SkipsSelfOwnedAllyDynamicHazard()
    {
        var resolver = new CooperativeHazardResolver();
        var tracker = new AllyKinematicsTracker();
        tracker.Update(
        [
            new AllySnapshot { EntityId = 2UL, Position = new Vector2(108f, 100f), Role = JobRole.Tank }
        ], new Vector2(100f, 100f), nowSec: 10f);

        ReadOnlySpan<HazardPrimitive> raw =
        [
            HazardSpec.Circle(new Vector2(100f, 100f), 5f, 10f, 15f, HazardCertainty.AllyOwnedDynamic, ownerEntityId: 1UL, id: 1u).ToPrimitive()
        ];
        var resolved = new HazardPrimitive[4];
        Span<CooperativeHazardVisual> visuals = stackalloc CooperativeHazardVisual[4];

        var output = resolver.Resolve(raw, tracker, SrdResolverOptions.Default, new Vector2(100f, 100f), 6f, 10f, 0.5f, resolved, visuals, selfEntityId: 1UL);
        Assert.Equal(0, output.ResolvedHazardCount);
    }

    [Fact]
    public void EncounterModule_AttachExternalStrategyCatalog_AppliesOptionOverridesAndHotReloads()
    {
        var module = new TestEncounterModule();
        var catalog = new DutyStrategyCatalog(
        [
            new DutyStrategyProfile
            {
                StrategyId = "default",
                DisplayName = "Default",
                Options = new Dictionary<string, string> { ["p1.split"] = "lp" }
            }
        ]);

        module.AttachExternalStrategyCatalog(catalog);
        module.ApplyStrategySelection(new DutyStrategySelection
        {
            StrategyId = "default",
            OptionOverrides = new Dictionary<string, string> { ["p1.split"] = "role" }
        });

        Assert.Equal("role", module.ActiveStrategy.GetOption("p1.split", "lp"));

        // Hot-reloading an external strategy catalog refreshes StrategyCatalog / ActiveStrategy
        var reloadedCatalog = new DutyStrategyCatalog(
        [
            new DutyStrategyProfile
            {
                StrategyId = "reloaded",
                DisplayName = "Reloaded",
                Options = new Dictionary<string, string> { ["p1.split"] = "clock" }
            }
        ]);
        module.AttachExternalStrategyCatalog(reloadedCatalog);
        Assert.Equal("clock", module.ActiveStrategy.GetOption("p1.split", "lp"));
    }

    [Fact]
    public void CombinatorialSlotSolver_SingleSoakerTowerWithPreferredPosition_YieldsToUnoccupiedTowerAndResetsAcrossWaves()
    {
        // Reproduces m9s 45963 (2 single-soaker tank towers with PreferredPosition MT/ST):
        // MT initially takes preferred slot 0, then ST settles inside slot 0 while slot 1 is unoccupied.
        var party = BuildStandardParty(selfSlot: 0);
        party[0] = party[0] with { PositionYalms = new Vector3(100f, 0f, 95f) };
        party[1] = party[1] with { PositionYalms = new Vector3(100f, 0f, 96f) };
        var members = BuildSlotMembers(party, selfSlot: 0);
        var tankMask = PartyBitMask.FromSlot(0).With(1);
        var nonTankMask = PartyBitMask.All8 & ~tankMask;

        var slots = default(SlotCandidateBuffer8);
        slots[0] = new SlotCandidateSpec
        {
            SlotIndex = 0,
            AnchorXZ = new Vector2(104f, 86f),
            CoreRadiusYalms = 3f,
            PreferredPosition = PartyPosition.MT,
            AllowedPositions = PartyPositionMask.MT | PartyPositionMask.ST,
            ForbiddenPartyMask = nonTankMask,
            IsVitalSlot = true,
            MinSoakers = 1,
            MaxSoakers = 1
        };
        slots[1] = new SlotCandidateSpec
        {
            SlotIndex = 1,
            AnchorXZ = new Vector2(103f, 104f),
            CoreRadiusYalms = 3f,
            PreferredPosition = PartyPosition.ST,
            AllowedPositions = PartyPositionMask.MT | PartyPositionMask.ST,
            ForbiddenPartyMask = nonTankMask,
            IsVitalSlot = true,
            MinSoakers = 1,
            MaxSoakers = 1
        };

        var wave1 = new SlotAssignmentSpec
        {
            RuleId = 45963u,
            StageIndex = 0,
            Mode = SlotAssignmentMode.PriorityQueue,
            SlotCount = 2,
            Slots = slots,
            ResolveAtSec = 17f,
            AllowedPartyMask = tankMask,
            IsSingleSoakerTowerSet = true
        };

        var solver = new CombinatorialSlotSolver();
        var init = solver.Solve(in wave1, DutyStrategyRuntime.Default, members, nowSec: 10f);
        Assert.Equal(0, init.SelfSlotIndex);
        Assert.Equal(SlotRebindReason.InitialAssignment, init.RebindReason);

        // An ineligible non-tank standing inside slot 0 must NOT cause MT to yield.
        members[4] = members[4] with { PositionXZ = new Vector2(104f, 86f), VelocityXZ = Vector2.Zero };
        solver.Solve(in wave1, DutyStrategyRuntime.Default, members, nowSec: 10.5f);
        solver.Solve(in wave1, DutyStrategyRuntime.Default, members, nowSec: 11.0f);
        var afterNonTank = solver.Solve(in wave1, DutyStrategyRuntime.Default, members, nowSec: 11.5f);
        Assert.Equal(0, afterNonTank.SelfSlotIndex);

        // ST (eligible ally) walks into slot 0 and settles while MT is right on slot 0 center; slot 1 is empty.
        members[0] = members[0] with { PositionXZ = new Vector2(104f, 86f) };
        members[1] = members[1] with { PositionXZ = new Vector2(104.8f, 86.4f), VelocityXZ = Vector2.Zero };
        solver.Solve(in wave1, DutyStrategyRuntime.Default, members, nowSec: 11.9f);
        var yielded = solver.Solve(in wave1, DutyStrategyRuntime.Default, members, nowSec: 12.4f);
        Assert.True(yielded.DidRebindSelf);
        Assert.Equal(SlotRebindReason.AllyConfirmedOccupancyFill, yielded.RebindReason);
        Assert.Equal(1, yielded.SelfSlotIndex);

        // Advance into CommitLocked on Wave 1, then start Wave 2 with the same RuleId and new ResolveAtSec:
        // state must reset cleanly (no stale Wave 1 SelfLocked / CommittedSelfSlot).
        var locked = solver.Solve(in wave1, DutyStrategyRuntime.Default, members, nowSec: 16.5f);
        Assert.True(locked.IsSelfLocked);
        Assert.Equal(1, locked.SelfSlotIndex);

        members[0] = members[0] with { PositionXZ = new Vector2(100f, 95f) };
        members[1] = members[1] with { PositionXZ = new Vector2(103f, 104f), VelocityXZ = Vector2.Zero };
        var wave2 = wave1 with { ResolveAtSec = 35f };
        var wave2Init = solver.Solve(in wave2, DutyStrategyRuntime.Default, members, nowSec: 28f);
        Assert.False(wave2Init.IsSelfLocked);
        Assert.Equal(SlotRebindReason.InitialAssignment, wave2Init.RebindReason);
        Assert.Equal(0, wave2Init.SelfSlotIndex);
    }

    [Fact]
    public void CombinatorialSlotSolver_SingleSoakerFourTowers_CasterWithLeyLinesYieldsOccupiedTowerToEmptySlot()
    {
        // Reproduces ex75 50013 (4 single-soaker towers, CoreRadiusYalms=5.5f, PreferredPosition D4/D2/D1/D3):
        // BLM D4 with active Ley Lines and casting inertia yields slot 0 to unoccupied slot 1 when D2 settles in slot 0.
        var party = BuildStandardParty(selfSlot: 7);
        var members = BuildSlotMembers(party, selfSlot: 7);
        var dpsMask = PartyBitMask.FromSlot(4).With(5).With(6).With(7);
        var supportMask = PartyBitMask.All8 & ~dpsMask;

        var slots = default(SlotCandidateBuffer8);
        slots[0] = new SlotCandidateSpec { SlotIndex = 0, AnchorXZ = new Vector2(123.1f, 109.6f), CoreRadiusYalms = 5.5f, PreferredPosition = PartyPosition.D4, AllowedPositions = PartyPositionMask.All, ForbiddenPartyMask = supportMask, IsVitalSlot = true };
        slots[1] = new SlotCandidateSpec { SlotIndex = 1, AnchorXZ = new Vector2(109.6f, 123.1f), CoreRadiusYalms = 5.5f, PreferredPosition = PartyPosition.D2, AllowedPositions = PartyPositionMask.All, ForbiddenPartyMask = supportMask, IsVitalSlot = true };
        slots[2] = new SlotCandidateSpec { SlotIndex = 2, AnchorXZ = new Vector2(76.9f, 109.6f), CoreRadiusYalms = 5.5f, PreferredPosition = PartyPosition.D1, AllowedPositions = PartyPositionMask.All, ForbiddenPartyMask = supportMask, IsVitalSlot = true };
        slots[3] = new SlotCandidateSpec { SlotIndex = 3, AnchorXZ = new Vector2(76.9f, 90.4f), CoreRadiusYalms = 5.5f, PreferredPosition = PartyPosition.D3, AllowedPositions = PartyPositionMask.All, ForbiddenPartyMask = supportMask, IsVitalSlot = true };

        var rule = new SlotAssignmentSpec
        {
            RuleId = 50013u,
            StageIndex = 0,
            Mode = SlotAssignmentMode.PriorityQueue,
            SlotCount = 4,
            Slots = slots,
            ResolveAtSec = 184f,
            AllowedPartyMask = dpsMask,
            IsSingleSoakerTowerSet = true
        };

        // Start near center: BLM D4 receives preferred slot 0.
        members[7] = members[7] with
        {
            PositionXZ = new Vector2(110f, 106f),
            IsCasting = true,
            HasActiveStationAnchor = true,
            ActiveStationCenterXZ = new Vector2(123.1f, 109.6f),
            ActiveStationRadiusYalms = 2.85f
        };
        var solver = new CombinatorialSlotSolver();
        var init = solver.Solve(in rule, DutyStrategyRuntime.Default, members, nowSec: 177f);
        Assert.Equal(0, init.SelfSlotIndex);

        // D2 settles inside slot 0, D1 settles in slot 2, D3 settles in slot 3, leaving slot 1 unoccupied.
        // Even with another ally running through slot 0 at 6 y/s (must not mask D2's confirmed dwell), D4 yields to slot 1.
        members[7] = members[7] with { PositionXZ = new Vector2(120.8f, 110.0f) };
        members[5] = members[5] with { PositionXZ = new Vector2(122.0f, 109.0f), VelocityXZ = Vector2.Zero };
        members[4] = members[4] with { PositionXZ = new Vector2(76.9f, 109.6f), VelocityXZ = Vector2.Zero };
        members[6] = members[6] with { PositionXZ = new Vector2(76.9f, 90.4f), VelocityXZ = Vector2.Zero };
        members[0] = members[0] with { PositionXZ = new Vector2(123.0f, 109.5f), VelocityXZ = new Vector2(6f, 0f) };

        solver.Solve(in rule, DutyStrategyRuntime.Default, members, nowSec: 177.5f);
        solver.Solve(in rule, DutyStrategyRuntime.Default, members, nowSec: 178.0f);
        var yielded = solver.Solve(in rule, DutyStrategyRuntime.Default, members, nowSec: 178.5f);
        Assert.True(yielded.DidRebindSelf);
        Assert.Equal(SlotRebindReason.AllyConfirmedOccupancyFill, yielded.RebindReason);
        Assert.Equal(1, yielded.SelfSlotIndex);
    }

    [Fact]
    public void CombinatorialSlotSolver_SingleSoakerMaxSoakersOne_InitialOccupancyAndShortCastYieldCleanly()
    {
        // Reproduces dsw2 26385 (IsSingleSoakerTowerSet=false, MaxSoakers=1, PreferredPosition authored, short 2.5s cast):
        var party = BuildStandardParty(selfSlot: 1); // ST
        var members = BuildSlotMembers(party, selfSlot: 1);

        var slots = default(SlotCandidateBuffer8);
        slots[0] = new SlotCandidateSpec { SlotIndex = 0, AnchorXZ = new Vector2(94f, 96.5f), CoreRadiusYalms = 4.5f, PreferredPosition = PartyPosition.ST, AllowedPositions = PartyPositionMask.All, IsVitalSlot = true, MinSoakers = 1, MaxSoakers = 1 };
        slots[1] = new SlotCandidateSpec { SlotIndex = 1, AnchorXZ = new Vector2(106f, 96.5f), CoreRadiusYalms = 4.5f, PreferredPosition = PartyPosition.MT, AllowedPositions = PartyPositionMask.All, IsVitalSlot = true, MinSoakers = 1, MaxSoakers = 1 };

        var wave1 = new SlotAssignmentSpec
        {
            RuleId = 26385u,
            StageIndex = 0,
            Mode = SlotAssignmentMode.PriorityQueue,
            SlotCount = 2,
            Slots = slots,
            ResolveAtSec = 216.65f,
            AllowedPartyMask = PartyBitMask.FromSlot(0).With(1)
        };

        // Wave 1 Frame 0: MT is already stationary inside ST's preferred slot 0 -> ST immediately picks empty slot 1.
        members[0] = members[0] with { PositionXZ = new Vector2(94.5f, 96.5f), VelocityXZ = Vector2.Zero };
        members[1] = members[1] with { PositionXZ = new Vector2(98f, 96.5f), VelocityXZ = Vector2.Zero };
        var solver = new CombinatorialSlotSolver();
        var wave1Init = solver.Solve(in wave1, DutyStrategyRuntime.Default, members, nowSec: 214.15f);
        Assert.Equal(SlotRebindReason.InitialAssignment, wave1Init.RebindReason);
        Assert.Equal(1, wave1Init.SelfSlotIndex);

        // Wave 2 (new ResolveAtSec, short 2.5s cast): both start outside towers, ST gets preferred slot 0,
        // then MT approaches inward into slot 0 at 2.4 y/s -> ST yields to unoccupied slot 1 within the 2.5s window.
        members[0] = members[0] with { PositionXZ = new Vector2(100f, 102f), VelocityXZ = Vector2.Zero };
        members[1] = members[1] with { PositionXZ = new Vector2(95f, 96.5f), VelocityXZ = Vector2.Zero };
        var wave2 = wave1 with { ResolveAtSec = 226.68f };
        var wave2Init = solver.Solve(in wave2, DutyStrategyRuntime.Default, members, nowSec: 224.18f);
        Assert.Equal(0, wave2Init.SelfSlotIndex);

        members[0] = members[0] with { PositionXZ = new Vector2(96.5f, 96.5f), VelocityXZ = new Vector2(-2.4f, 0f) };
        solver.Solve(in wave2, DutyStrategyRuntime.Default, members, nowSec: 224.48f);
        var wave2Yield = solver.Solve(in wave2, DutyStrategyRuntime.Default, members, nowSec: 224.78f);
        Assert.True(wave2Yield.DidRebindSelf);
        Assert.Equal(SlotRebindReason.AllyConfirmedOccupancyFill, wave2Yield.RebindReason);
        Assert.Equal(1, wave2Yield.SelfSlotIndex);
    }

    [Fact]
    public void CombinatorialSlotSolver_SingleSoakerCommitLocked_BreaksLockOnlyWhenOccupiedAndUnoccupiedTowerIsSafelyReachable()
    {
        // Two single-soaker towers 6.5y apart (CoreRadiusYalms=4.5f -> safeSoak=3.95f):
        // Self (MT) is already SelfLocked in slot 0 inside CommitLocked, then ST settles in slot 0 late.
        var party = BuildStandardParty(selfSlot: 0);
        var members = BuildSlotMembers(party, selfSlot: 0);
        var tankMask = PartyBitMask.FromSlot(0).With(1);

        var slots = default(SlotCandidateBuffer8);
        slots[0] = new SlotCandidateSpec { SlotIndex = 0, AnchorXZ = new Vector2(96f, 100f), CoreRadiusYalms = 4.5f, PreferredPosition = PartyPosition.MT, AllowedPositions = PartyPositionMask.MT | PartyPositionMask.ST, IsVitalSlot = true, MinSoakers = 1, MaxSoakers = 1 };
        slots[1] = new SlotCandidateSpec { SlotIndex = 1, AnchorXZ = new Vector2(102.5f, 100f), CoreRadiusYalms = 4.5f, PreferredPosition = PartyPosition.ST, AllowedPositions = PartyPositionMask.MT | PartyPositionMask.ST, IsVitalSlot = true, MinSoakers = 1, MaxSoakers = 1 };

        var rule = new SlotAssignmentSpec
        {
            RuleId = 45963u,
            StageIndex = 0,
            Mode = SlotAssignmentMode.PriorityQueue,
            SlotCount = 2,
            Slots = slots,
            ResolveAtSec = 17f,
            AllowedPartyMask = tankMask,
            IsSingleSoakerTowerSet = true
        };

        // Case A: remainingSec (0.94s) > travelTime ((6.5 - 3.95) / 6 = 0.425s) + 0.5f (= 0.925s) -> breaks SelfLocked and yields to slot 1!
        members[0] = members[0] with { PositionXZ = new Vector2(96f, 100f), VelocityXZ = Vector2.Zero };
        members[1] = members[1] with { PositionXZ = new Vector2(100f, 108f), VelocityXZ = Vector2.Zero };
        var solverLate = new CombinatorialSlotSolver();
        Assert.Equal(0, solverLate.Solve(in rule, DutyStrategyRuntime.Default, members, nowSec: 10f).SelfSlotIndex);
        Assert.Equal(0, solverLate.Solve(in rule, DutyStrategyRuntime.Default, members, nowSec: 15.70f).SelfSlotIndex);

        // Late-arrival ST enters slot 0 just before CommitLocked; at t=16.01s dwell=0.31s (< MT halved reqDwell 0.3535s) so SelfLocked activates on slot 0.
        members[1] = members[1] with { PositionXZ = new Vector2(96.5f, 100f), VelocityXZ = Vector2.Zero };
        solverLate.Solve(in rule, DutyStrategyRuntime.Default, members, nowSec: 15.85f);
        var lockedBeforeSettled = solverLate.Solve(in rule, DutyStrategyRuntime.Default, members, nowSec: 16.01f);
        Assert.True(lockedBeforeSettled.IsSelfLocked);
        Assert.Equal(0, lockedBeforeSettled.SelfSlotIndex);

        // At t=16.06s (remaining=0.94s > 0.925s), ST's dwell reaches 0.36s (>= 0.3535s) while SelfLocked is true -> breaks lock to slot 1!
        var brokeLock = solverLate.Solve(in rule, DutyStrategyRuntime.Default, members, nowSec: 16.06f);
        Assert.True(brokeLock.DidRebindSelf);
        Assert.Equal(SlotRebindReason.AllyConfirmedOccupancyFill, brokeLock.RebindReason);
        Assert.Equal(1, brokeLock.SelfSlotIndex);
        Assert.False(brokeLock.IsSelfLocked);

        // Case B: remainingSec (0.70s) <= travelTime (0.425s) + 0.5f (= 0.925s) -> stays SelfLocked on slot 0!
        members[1] = members[1] with { PositionXZ = new Vector2(100f, 108f), VelocityXZ = Vector2.Zero };
        var solverUnreachable = new CombinatorialSlotSolver();
        Assert.Equal(0, solverUnreachable.Solve(in rule, DutyStrategyRuntime.Default, members, nowSec: 10f).SelfSlotIndex);
        Assert.Equal(0, solverUnreachable.Solve(in rule, DutyStrategyRuntime.Default, members, nowSec: 15.90f).SelfSlotIndex);
        members[1] = members[1] with { PositionXZ = new Vector2(96.5f, 100f), VelocityXZ = Vector2.Zero };
        var lockedBeforeSettleB = solverUnreachable.Solve(in rule, DutyStrategyRuntime.Default, members, nowSec: 16.10f);
        Assert.True(lockedBeforeSettleB.IsSelfLocked);
        Assert.Equal(0, lockedBeforeSettleB.SelfSlotIndex);
        var lockedStill = solverUnreachable.Solve(in rule, DutyStrategyRuntime.Default, members, nowSec: 16.30f);
        Assert.True(lockedStill.IsSelfLocked);
        Assert.False(lockedStill.DidRebindSelf);
        Assert.Equal(SlotRebindReason.BlockedByCommitLock, lockedStill.RebindReason);
        Assert.Equal(0, lockedStill.SelfSlotIndex);
    }

    [Fact]
    public void CombinatorialSlotSolver_SingleSoakerTowerWithPreferredPosition_RebindsWhenCommittedSlotBecomesUnreachable()
    {
        // Reproduces ex_mh SAM_0001 t0=163004 +8064ms:
        // 2 tank towers (PreferredPosition MT/ST) + 4 party towers (NonTanksMask) route through the
        // isSingleSoakerTowerRule Hungarian path. When self's committed tower becomes kinematically
        // unreachable (21.1y away with 2.6s left -> max reach 15.6y) while an eligible open tower is
        // 0.9y away, the solver must break commitment and rebind to the reachable tower.
        var party = BuildStandardParty(selfSlot: 4); // D1
        var tankMask = PartyBitMask.FromSlot(0).With(1);
        var nonTankMask = PartyBitMask.All8 & ~tankMask;
        const PartyPositionMask TanksMask = PartyPositionMask.MT | PartyPositionMask.ST;
        const PartyPositionMask NonTanksMask =
            PartyPositionMask.H1 | PartyPositionMask.H2 |
            PartyPositionMask.D1 | PartyPositionMask.D2 |
            PartyPositionMask.D3 | PartyPositionMask.D4;

        var slots = default(SlotCandidateBuffer8);
        slots[0] = new SlotCandidateSpec { SlotIndex = 0, AnchorXZ = new Vector2(101.98f, 89.98f), CoreRadiusYalms = 4f, PreferredPosition = PartyPosition.MT, AllowedPositions = TanksMask, ForbiddenPartyMask = nonTankMask, IsVitalSlot = true, MinSoakers = 1, MaxSoakers = 1 };
        slots[1] = new SlotCandidateSpec { SlotIndex = 1, AnchorXZ = new Vector2(96.00f, 112.00f), CoreRadiusYalms = 4f, PreferredPosition = PartyPosition.ST, AllowedPositions = TanksMask, ForbiddenPartyMask = nonTankMask, IsVitalSlot = true, MinSoakers = 1, MaxSoakers = 1 };
        slots[2] = new SlotCandidateSpec { SlotIndex = 2, AnchorXZ = new Vector2(89.98f, 92.00f), CoreRadiusYalms = 2f, AllowedPositions = NonTanksMask, ForbiddenPartyMask = tankMask, IsVitalSlot = true, MinSoakers = 1, MaxSoakers = 1 };
        slots[3] = new SlotCandidateSpec { SlotIndex = 3, AnchorXZ = new Vector2(107.99f, 107.99f), CoreRadiusYalms = 2f, AllowedPositions = NonTanksMask, ForbiddenPartyMask = tankMask, IsVitalSlot = true, MinSoakers = 1, MaxSoakers = 1 };
        slots[4] = new SlotCandidateSpec { SlotIndex = 4, AnchorXZ = new Vector2(109.97f, 97.98f), CoreRadiusYalms = 2f, AllowedPositions = NonTanksMask, ForbiddenPartyMask = tankMask, IsVitalSlot = true, MinSoakers = 1, MaxSoakers = 1 };
        slots[5] = new SlotCandidateSpec { SlotIndex = 5, AnchorXZ = new Vector2(88.00f, 103.99f), CoreRadiusYalms = 2f, AllowedPositions = NonTanksMask, ForbiddenPartyMask = tankMask, IsVitalSlot = true, MinSoakers = 1, MaxSoakers = 1 };

        var rule = new SlotAssignmentSpec
        {
            RuleId = 43921u,
            StageIndex = 0,
            Mode = SlotAssignmentMode.PriorityQueue,
            SlotCount = 6,
            Slots = slots,
            ResolveAtSec = 173.7f,
            AllowedPartyMask = PartyBitMask.All8,
            IsSingleSoakerTowerSet = true
        };

        // Initial positions: D1 (slot 4) near east tower (109.97, 97.98) -> commits to slot 4.
        var members = BuildSlotMembers(party, selfSlot: 4);
        members[0] = members[0] with { PositionXZ = new Vector2(102f, 91f) };
        members[1] = members[1] with { PositionXZ = new Vector2(96f, 111f) };
        members[2] = members[2] with { PositionXZ = new Vector2(90f, 93f) };
        members[3] = members[3] with { PositionXZ = new Vector2(108f, 107f) };
        members[4] = members[4] with { PositionXZ = new Vector2(107.24f, 102.29f) }; // self D1
        members[5] = members[5] with { PositionXZ = new Vector2(100f, 100f) };
        members[6] = members[6] with { PositionXZ = new Vector2(100f, 102f) };
        members[7] = members[7] with { PositionXZ = new Vector2(99f, 99f) };

        var solver = new CombinatorialSlotSolver();
        var init = solver.Solve(in rule, DutyStrategyRuntime.Default, members, nowSec: 163.0f);
        Assert.Equal(4, init.SelfSlotIndex);
        Assert.Equal(SlotRebindReason.InitialAssignment, init.RebindReason);

        // Negative case: D1 moves 6y away from slot 4 while still well within reach (remaining=5.7s -> maxReach=34.2y) -> keeps slot 4.
        members[4] = members[4] with { PositionXZ = new Vector2(104.0f, 98.0f) };
        var stillReachable = solver.Solve(in rule, DutyStrategyRuntime.Default, members, nowSec: 168.0f);
        Assert.Equal(4, stillReachable.SelfSlotIndex);
        Assert.False(stillReachable.DidRebindSelf);

        // Positive case: D1 is displaced to west side (87.875, 103.224), 21.1y from slot 4 with remaining=2.6s (unreachable!),
        // while slot 5 (88.00, 103.99) is 0.78y away and open -> rebinds to slot 5.
        members[4] = members[4] with { PositionXZ = new Vector2(87.875f, 103.224f) };
        members[5] = members[5] with { PositionXZ = new Vector2(109.5f, 98.2f) }; // ally covers east tower
        var rebound = solver.Solve(in rule, DutyStrategyRuntime.Default, members, nowSec: 171.1f);
        Assert.True(rebound.DidRebindSelf);
        Assert.Equal(SlotRebindReason.TowerOccupancyChanged, rebound.RebindReason);
        Assert.Equal(5, rebound.SelfSlotIndex);
        Assert.True(Vector2.Distance(rebound.SelfAnchorXZ, new Vector2(88.00f, 103.99f)) < 0.05f);
    }
}
