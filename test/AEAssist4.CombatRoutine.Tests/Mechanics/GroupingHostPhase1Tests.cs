using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>Phase 1 分组处理宿主接线与机制槽语义回归测试。</summary>
public sealed class GroupingHostPhase1Tests
{
    private const ulong SelfId = 0x1001UL;
    private const ulong AllyG1Id = 0x1002UL;
    private const ulong AllyG2Id = 0x1003UL;
    private const ulong BossId = 0x2001UL;

    private sealed class EmptyGeometryData : IMemApiData
    {
        public string? GetActionName(uint id) => null;
        public bool TryGetActionText(uint id, out string name, out string description, out string macro)
        {
            name = string.Empty;
            description = string.Empty;
            macro = string.Empty;
            return false;
        }
        public string? GetItemName(uint id) => null;
        public IReadOnlyList<PotionItemInfo> GetPotionItems() => [];
        public bool TryGetActionGeometry(uint id, out ActionGeometryInfo info)
        {
            info = default;
            return false;
        }
    }

    private static CombatFrame MakeFrame(
        ulong selfId,
        JobId selfJob,
        JobRole selfRole,
        Vector3 selfPos,
        PartyMemberSnapshot[] party,
        CombatEvent[]? events = null,
        ActionStateSnapshot[]? actionStates = null) => new()
    {
        Header = new CombatFrameHeader(10_000L, 799u, 1UL),
        Player = new PlayerSnapshot
        {
            ObjectId = selfId,
            JobId = selfJob,
            Role = selfRole,
            Level = 100,
            InCombat = true,
            IsDead = false,
            PositionYalms = selfPos,
            PartyPosition = PartyPosition.None
        },
        Entities = ReadOnlyMemory<EntitySnapshot>.Empty,
        Party = party,
        ActionStates = actionStates ?? [],
        Events = new CombatEventBatch(9_984L, 10_000L, new EventLoss(EventLossKind.Complete, null), events ?? [])
    };

    private static PartyMemberSnapshot MakeMember(
        int slot,
        ulong id,
        JobId job,
        JobRole role,
        Vector3 pos,
        PartyPosition resolved = PartyPosition.None) => new(
            Slot: (byte)(slot + 1),
            ObjectId: id,
            JobId: job,
            Level: 100,
            CurrentHp: 100_000u,
            MaxHp: 100_000u,
            CurrentMp: 10_000u,
            MaxMp: 10_000u,
            IsDead: false)
    {
        Role = role,
        PositionYalms = pos,
        IsTargetable = true,
        ResolvedPartyPosition = resolved
    };

    [Fact]
    public void EncounterMechanicSink_TargetPartyMask_FiltersWhenFrameBound()
    {
        var party = new[]
        {
            MakeMember(0, SelfId, JobId.Pictomancer, JobRole.MagicDps, new Vector3(100f, 0f, 100f)),
            MakeMember(1, AllyG1Id, JobId.Warrior, JobRole.Tank, new Vector3(105f, 0f, 100f))
        };
        var frame = MakeFrame(SelfId, JobId.Pictomancer, JobRole.MagicDps, new Vector3(100f, 0f, 100f), party);
        var sink = new EncounterMechanicSink();

        sink.BeginFrame(10f, in frame);
        sink.SubmitHazard(HazardSpec.Circle(new Vector2(100f, 100f), 5f, 10f, 15f, targetPartyMask: PartyBitMask.FromSlot(1)));
        sink.SubmitFutureHazard(HazardSpec.Circle(new Vector2(100f, 100f), 5f, 12f, 16f, targetPartyMask: PartyBitMask.FromSlot(1)));
        sink.SubmitGoal(new GoalHintSpec { Kind = GoalHintKind.SoakDisk, TargetXZ = new Vector2(105f, 100f), RadiusYalms = 3f, TargetPartyMask = PartyBitMask.FromSlot(1), IsMandatory = true });
        Assert.Equal(0, sink.Hazards.Length);
        Assert.Equal(0, sink.FutureHazards.Length);
        Assert.False(sink.HasGoal);

        // Matching local player slot 0 is accepted
        sink.SubmitHazard(HazardSpec.Circle(new Vector2(100f, 100f), 5f, 10f, 15f, targetPartyMask: PartyBitMask.FromSlot(0)));
        Assert.Equal(1, sink.Hazards.Length);
    }

    [Fact]
    public void EncounterMechanicSink_SubmitCoupledBand_ResolvesZeroAnchorFromFramePartner()
    {
        var partnerPos = new Vector3(112f, 0f, 104f);
        var party = new[]
        {
            MakeMember(0, SelfId, JobId.Pictomancer, JobRole.MagicDps, new Vector3(100f, 0f, 100f)),
            MakeMember(1, AllyG1Id, JobId.Warrior, JobRole.Tank, partnerPos)
        };
        var frame = MakeFrame(SelfId, JobId.Pictomancer, JobRole.MagicDps, new Vector3(100f, 0f, 100f), party);
        var sink = new EncounterMechanicSink();

        sink.BeginFrame(10f, in frame);
        sink.SubmitCoupledBand(new CoupledBandSpec
        {
            RuleId = 700u,
            Kind = CoupledBandKind.PairDistanceBand,
            PartnerEntityId = AllyG1Id,
            AnchorXZ = Vector2.Zero,
            MinDistanceYalms = 10f,
            StartSec = 10f,
            EndSec = 15f,
            IsContinuous = true
        });

        Assert.Equal(1, sink.CoupledBands.Length);
        Assert.Equal(new Vector2(partnerPos.X, partnerPos.Z), sink.CoupledBands[0].AnchorXZ);
    }

    [Fact]
    public void EncounterMechanicSink_SetGoalCore_NonMandatoryDoesNotOverwriteMandatory()
    {
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(10f);
        sink.SubmitGoal(new GoalHintSpec
        {
            Kind = GoalHintKind.SoakDisk,
            TargetXZ = new Vector2(108f, 100f),
            RadiusYalms = 3f,
            IsMandatory = true,
            StartSec = 10f,
            EndSec = 15f
        });
        sink.SubmitGoal(new GoalHintSpec
        {
            Kind = GoalHintKind.FollowNpc,
            TargetXZ = new Vector2(92f, 100f),
            RadiusYalms = 3f,
            IsMandatory = false,
            StartSec = 10f,
            EndSec = 15f
        });

        Assert.True(sink.HasGoal);
        Assert.True(sink.GoalIsMandatory);
        Assert.Equal(GoalHintKind.SoakDisk, sink.LastGoalHintKind);
    }

    [Fact]
    public void EncounterMechanicSink_SubmitDebuffWave_MetadataOnlySkipsAutoHazardAndGoal()
    {
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(10f);
        sink.SubmitDebuffWave(new DebuffWaveSpec
        {
            WaveId = 801u,
            StatusId = 1234u,
            AffectedPartyMask = PartyBitMask.FromSlot(2),
            TargetXZ = new Vector2(100f, 100f),
            RadiusYalms = 5f,
            ResolveAtSec = 15f,
            RequiresSpread = true,
            RequiresStack = true,
            CleanseRequired = true,
            IsMetadataOnly = true
        });

        Assert.Equal(1, sink.DebuffWaves.Length);
        Assert.True((sink.ShouldCleanseMask & (1 << 2)) != 0);
        Assert.Equal(0, sink.Hazards.Length);
        Assert.False(sink.HasGoal);
    }

    [Fact]
    public void EncounterMechanicSink_SubmitDebuffWave_SpreadCarrierDoesNotDodgeOwnSpread()
    {
        var party = new[]
        {
            MakeMember(0, SelfId, JobId.Pictomancer, JobRole.MagicDps, new Vector3(100f, 0f, 100f)),
            MakeMember(1, AllyG1Id, JobId.Warrior, JobRole.Tank, new Vector3(106f, 0f, 100f))
        };
        var frame = MakeFrame(SelfId, JobId.Pictomancer, JobRole.MagicDps, new Vector3(100f, 0f, 100f), party);
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(10f, in frame);
        sink.SubmitDebuffWave(new DebuffWaveSpec
        {
            WaveId = 802u,
            StatusId = 2345u,
            AffectedPartyMask = PartyBitMask.FromSlot(0),
            TargetXZ = new Vector2(100f, 100f),
            RadiusYalms = 5f,
            ResolveAtSec = 15f,
            RequiresSpread = true
        });

        Assert.Equal(0, sink.Hazards.Length);
    }

    [Fact]
    public void AutoHazardSensor_TryBuildAutoStackGoal_PicksSameLightPartyAndEmitsOppositeHazard()
    {
        var sensor = new AutoHazardSensor(new EmptyGeometryData());
        var party = new[]
        {
            MakeMember(0, SelfId, JobId.WhiteMage, JobRole.Healer, new Vector3(100f, 0f, 100f)),   // H1 (G1)
            MakeMember(1, AllyG1Id, JobId.Warrior, JobRole.Tank, new Vector3(92f, 0f, 100f)),     // MT (G1)
            MakeMember(2, AllyG2Id, JobId.Paladin, JobRole.Tank, new Vector3(108f, 0f, 100f))     // ST (G2)
        };
        var frame = MakeFrame(
            SelfId,
            JobId.WhiteMage,
            JobRole.Healer,
            new Vector3(100f, 0f, 100f),
            party,
            events:
            [
                // G2 carrier fires slightly earlier than G1 carrier — without LP filtering it would win!
                new CombatEvent(CombatEventKind.Headmarker, BossId, 62u, 9_990L, 1, 1, TargetObjectId: AllyG2Id),
                new CombatEvent(CombatEventKind.Headmarker, BossId, 62u, 10_000L, 1, 2, TargetObjectId: AllyG1Id)
            ]);

        var hazards = new HazardPrimitive[8];
        var meta = new HazardMetadata[8];
        sensor.SenseHazards(in frame, hazards, meta, nowSec: 10f);

        var roster = PartyPositionResolver.ResolveDeterministic(in frame);
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(10f, in frame);

        Assert.True(sensor.TryBuildAutoStackGoal(in frame, 10f, out var goal, in roster, sink));
        Assert.Equal(AllyG1Id, goal.TargetEntityId);
        Assert.Equal(1, sink.Hazards.Length);
        Assert.Equal(AllyG2Id, sink.Hazards[0].OwnerEntityId);
    }

    [Fact]
    public void PartyPositionOverrideTable_SwapsHealersAndUpdatesLightParty()
    {
        var party = new[]
        {
            MakeMember(0, SelfId, JobId.WhiteMage, JobRole.Healer, new Vector3(100f, 0f, 100f)),
            MakeMember(1, AllyG1Id, JobId.Astrologian, JobRole.Healer, new Vector3(106f, 0f, 100f))
        };
        var frame = MakeFrame(SelfId, JobId.WhiteMage, JobRole.Healer, new Vector3(100f, 0f, 100f), party);

        var defaultRoster = PartyPositionResolver.ResolveDeterministic(in frame);
        Assert.Equal(PartyPosition.H1, defaultRoster.GetPosition(SelfId));
        Assert.Equal(PartyPosition.H2, defaultRoster.GetPosition(AllyG1Id));

        var overrides = new PartyPositionOverrideTable();
        overrides.ExplicitRosterByEntityId[SelfId] = PartyPosition.H2;
        overrides.ExplicitRosterByEntityId[AllyG1Id] = PartyPosition.H1;
        var swapped = PartyPositionResolver.ResolveDeterministic(in frame, overrides);
        Assert.Equal(PartyPosition.H2, swapped.GetPosition(SelfId));
        Assert.Equal(PartyPosition.H1, swapped.GetPosition(AllyG1Id));
        Assert.True(PartyGroupHelper.AreOppositeLightParties(swapped.GetPosition(SelfId), swapped.GetPosition(AllyG1Id)));
    }

    [Fact]
    public void CombatObjectiveBuilder_BuildMobilityOptions_ExcludesOppositeLightPartyUsingPartyRosterWhenMemberResolvedIsNone()
    {
        const uint BlmAetherialManipId = 155u;
        var playerXZ = new Vector2(100f, 100f);
        var g1AllyPos = new Vector2(92f, 100f);
        var g2AllyPos = new Vector2(108f, 100f);
        var arena = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f);
        var domain = WalkableDomain.FromArena(arena);

        // All PartyMemberSnapshot.ResolvedPartyPosition intentionally left PartyPosition.None (E-06)
        var party = new[]
        {
            MakeMember(0, SelfId, JobId.BlackMage, JobRole.MagicDps, new Vector3(playerXZ.X, 0f, playerXZ.Y)),
            MakeMember(1, AllyG1Id, JobId.WhiteMage, JobRole.Healer, new Vector3(g1AllyPos.X, 0f, g1AllyPos.Y)),
            MakeMember(2, AllyG2Id, JobId.Sage, JobRole.Healer, new Vector3(g2AllyPos.X, 0f, g2AllyPos.Y))
        };
        var actions = new[]
        {
            new ActionStateSnapshot(
                ActionKey: new ActionCatalogKey("aetherial-manipulation"),
                Availability: Availability.Available,
                CanonicalId: BlmAetherialManipId,
                ResolvedId: BlmAetherialManipId,
                IsUnlocked: true,
                IsUsable: true,
                CooldownDurationMs: 10_000L,
                CooldownRemainingMs: 0L,
                CurrentCharges: 1,
                MaximumCharges: 1,
                NextChargeRemainingMs: 0L,
                CastTimeMs: 0L,
                AnimationLockMs: 800L,
                RecastGroup: 0,
                RangeYalms: 25f,
                TargetCompatibility: ActionTargetCompatibility.Friendly,
                IsOffCooldown: true,
                IsResourceSufficient: true)
        };
        var frame = MakeFrame(SelfId, JobId.BlackMage, JobRole.MagicDps, new Vector3(playerXZ.X, 0f, playerXZ.Y), party, actionStates: actions);
        var roster = PartyPositionResolver.ResolveDeterministic(in frame);
        Assert.Equal(PartyPosition.D4, roster.GetPosition(SelfId));
        Assert.Equal(PartyPosition.H1, roster.GetPosition(AllyG1Id));
        Assert.Equal(PartyPosition.H2, roster.GetPosition(AllyG2Id));

        var sink = new EncounterMechanicSink();
        sink.BeginFrame(10f, in frame);
        sink.SubmitGoal(new GoalHintSpec
        {
            Kind = GoalHintKind.StackOnAlly,
            TargetXZ = g2AllyPos,
            RadiusYalms = 4.8f,
            TargetEntityId = AllyG2Id,
            IsMandatory = true,
            StartSec = 10f,
            EndSec = 15f
        });
        var g2Goal = GoalSpec.CreateStackDisk(g2AllyPos, 4.8f, soakWeight: 8f, targetEntityId: AllyG2Id);

        // With partyRoster supplied, opposite light-party ally (H1) MUST be excluded even though ResolvedPartyPosition == None.
        var withRoster = CombatObjectiveBuilder.BuildMobilityOptions(
            in frame,
            playerXZ,
            in domain,
            ReadOnlySpan<HazardPrimitive>.Empty,
            nowSec: 10f,
            safetyMargin: 0.25f,
            MobilityExecutionPolicy.Aggressive,
            hasAvoidanceContext: true,
            lease: default,
            actions: null,
            sink: sink,
            effectiveGoal: g2Goal,
            goalIsMandatory: true,
            selfPartyPosition: roster.SelfPosition,
            partyRoster: in roster);

        var hasG1WithRoster = false;
        var hasG2WithRoster = false;
        for (var i = 0; i < withRoster.Count; i++)
        {
            if (withRoster[i].TargetMode != MobilityEdgeTargetMode.TargetAlly)
                continue;
            if (withRoster[i].TargetEntityId == AllyG1Id)
                hasG1WithRoster = true;
            if (withRoster[i].TargetEntityId == AllyG2Id)
                hasG2WithRoster = true;
        }
        Assert.False(hasG1WithRoster, "Opposite light-party ally (H1) must be excluded via partyRoster.");
        Assert.True(hasG2WithRoster, "Same light-party ally (H2) must remain available.");

        // Control: without partyRoster and with ResolvedPartyPosition == None, opposite LP cannot be identified so G1 leaks through.
        var withoutRoster = CombatObjectiveBuilder.BuildMobilityOptions(
            in frame,
            playerXZ,
            in domain,
            ReadOnlySpan<HazardPrimitive>.Empty,
            nowSec: 10f,
            safetyMargin: 0.25f,
            MobilityExecutionPolicy.Aggressive,
            hasAvoidanceContext: true,
            lease: default,
            actions: null,
            sink: sink,
            effectiveGoal: g2Goal,
            goalIsMandatory: true,
            selfPartyPosition: roster.SelfPosition,
            partyRoster: default);

        var hasG1WithoutRoster = false;
        for (var i = 0; i < withoutRoster.Count; i++)
        {
            if (withoutRoster[i].TargetMode == MobilityEdgeTargetMode.TargetAlly && withoutRoster[i].TargetEntityId == AllyG1Id)
                hasG1WithoutRoster = true;
        }
        Assert.True(hasG1WithoutRoster, "Control check: without partyRoster, unresolved opposite LP ally is not filtered.");
    }

    [Fact]
    public void CombatObjectiveBuilder_EvaluateSlotsForSpecs_SameFrameStageZeroCollisionDoesNotThrashAcrossFrames()
    {
        var config = new Configuration();
        var host = new EncounterHost(config);
        var builder = new CombatObjectiveBuilder(config, host);
        var allyKinematics = new AllyKinematicsTracker();

        var playerXZ = new Vector2(100f, 100f);
        var party = new[]
        {
            MakeMember(0, SelfId, JobId.Pictomancer, JobRole.MagicDps, new Vector3(playerXZ.X, 0f, playerXZ.Y)),
            MakeMember(1, AllyG1Id, JobId.Warrior, JobRole.Tank, new Vector3(95f, 0f, 100f))
        };
        var frame = MakeFrame(SelfId, JobId.Pictomancer, JobRole.MagicDps, new Vector3(playerXZ.X, 0f, playerXZ.Y), party);
        var roster = PartyPositionResolver.ResolveDeterministic(in frame);

        var ruleASlots = default(SlotCandidateBuffer8);
        ruleASlots[0] = new SlotCandidateSpec
        {
            SlotIndex = 0,
            AnchorXZ = new Vector2(96f, 100f),
            CoreRadiusYalms = 2f,
            PreferredPosition = PartyPosition.D4,
            AllowedPositions = PartyPositionMask.All,
            IsVitalSlot = true
        };
        var ruleBSlots = default(SlotCandidateBuffer8);
        ruleBSlots[0] = new SlotCandidateSpec
        {
            SlotIndex = 0,
            AnchorXZ = new Vector2(104f, 100f),
            CoreRadiusYalms = 2f,
            PreferredPosition = PartyPosition.D4,
            AllowedPositions = PartyPositionMask.All,
            IsVitalSlot = true
        };

        // Both specs intentionally declare StageIndex = 0 with different RuleIds (E-04).
        ReadOnlySpan<SlotAssignmentSpec> specs =
        [
            new SlotAssignmentSpec { RuleId = 9001u, StageIndex = 0, SlotCount = 1, ResolveAtSec = 15f, AllowedPartyMask = PartyBitMask.All8, Slots = ruleASlots },
            new SlotAssignmentSpec { RuleId = 9002u, StageIndex = 0, SlotCount = 1, ResolveAtSec = 20f, AllowedPartyMask = PartyBitMask.All8, Slots = ruleBSlots }
        ];

        Span<Vector2> nextAnchors = stackalloc Vector2[4];
        Span<float> nextDeadlines = stackalloc float[4];

        // Frame 1: initial assignment — distinct RuleIds keep StageIndex=0 and stay isolated in CombinatorialSlotSolver.
        Assert.True(builder.EvaluateSlotsForSpecs(
            specs, in frame, in roster, allyKinematics, playerXZ, nowSec: 10.0f,
            selfIsCasting: false, selfHasActiveStationAnchor: false, Vector2.Zero, 0f,
            out var goal1, out _, out var deadline1, nextAnchors, nextDeadlines, out var nextCount1));

        Assert.Equal(new Vector2(96f, 100f), goal1.TargetPosition);
        Assert.Equal(15f, deadline1);
        Assert.Equal(1, nextCount1);
        Assert.Equal(new Vector2(104f, 100f), nextAnchors[0]);
        Assert.Equal(2, builder.SlotDebugEntries.Length);
        Assert.Equal(0, builder.SlotDebugEntries[0].StageIndex);
        Assert.Equal(9001u, builder.SlotDebugEntries[0].RuleId);
        Assert.Equal(SlotRebindReason.InitialAssignment, builder.SlotDebugEntries[0].RebindReason);
        Assert.Equal(0, builder.SlotDebugEntries[1].StageIndex);
        Assert.Equal(9002u, builder.SlotDebugEntries[1].RuleId);
        Assert.Equal(SlotRebindReason.InitialAssignment, builder.SlotDebugEntries[1].RebindReason);

        // Frames 2 & 3: StageState must stay isolated with zero thrashing (no repeated InitialAssignment / rebinds).
        for (var f = 1; f <= 2; f++)
        {
            Assert.True(builder.EvaluateSlotsForSpecs(
                specs, in frame, in roster, allyKinematics, playerXZ, nowSec: 10.0f + (0.1f * f),
                selfIsCasting: false, selfHasActiveStationAnchor: false, Vector2.Zero, 0f,
                out var goalN, out _, out var deadlineN, nextAnchors, nextDeadlines, out var nextCountN));

            Assert.Equal(new Vector2(96f, 100f), goalN.TargetPosition);
            Assert.Equal(15f, deadlineN);
            Assert.Equal(1, nextCountN);
            Assert.Equal(2, builder.SlotDebugEntries.Length);
            Assert.Equal(0, builder.SlotDebugEntries[0].StageIndex);
            Assert.Equal(9001u, builder.SlotDebugEntries[0].RuleId);
            Assert.Equal(SlotRebindReason.None, builder.SlotDebugEntries[0].RebindReason);
            Assert.Equal(0, builder.SlotDebugEntries[0].TotalSelfRebinds);
            Assert.Equal(0, builder.SlotDebugEntries[1].StageIndex);
            Assert.Equal(9002u, builder.SlotDebugEntries[1].RuleId);
            Assert.Equal(SlotRebindReason.None, builder.SlotDebugEntries[1].RebindReason);
            Assert.Equal(0, builder.SlotDebugEntries[1].TotalSelfRebinds);
        }

        // Frame 4: when rule 9001 ends, rule 9002 remains on StageIndex=0 and preserves its state without resetting.
        ReadOnlySpan<SlotAssignmentSpec> remainingSpecs = [specs[1]];
        Assert.True(builder.EvaluateSlotsForSpecs(
            remainingSpecs, in frame, in roster, allyKinematics, playerXZ, nowSec: 10.3f,
            selfIsCasting: false, selfHasActiveStationAnchor: false, Vector2.Zero, 0f,
            out var goalAfter, out _, out var deadlineAfter, nextAnchors, nextDeadlines, out var nextCountAfter));

        Assert.Equal(new Vector2(104f, 100f), goalAfter.TargetPosition);
        Assert.Equal(20f, deadlineAfter);
        Assert.Equal(0, nextCountAfter);
        Assert.Equal(1, builder.SlotDebugEntries.Length);
        Assert.Equal(0, builder.SlotDebugEntries[0].StageIndex);
        Assert.Equal(9002u, builder.SlotDebugEntries[0].RuleId);
        Assert.Equal(SlotRebindReason.None, builder.SlotDebugEntries[0].RebindReason);
        Assert.Equal(0, builder.SlotDebugEntries[0].TotalSelfRebinds);
    }
}
