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
}
