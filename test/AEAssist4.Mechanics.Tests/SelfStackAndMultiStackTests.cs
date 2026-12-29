using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// 自身为分摊点名目标时的剧情辅助 NPC / 离队真人聚集行为，以及并发多分摊防叠炸与槽位分配回归测试
/// （覆盖 Issue #323 T1048 实测坐标与 Issue #307 Ex75 50046 并发双分摊场景）。
/// </summary>
public sealed class SelfStackAndMultiStackTests
{
    private const ulong SelfId = 269173517UL;
    private const ulong Npc1Id = 1073831793UL;
    private const ulong Npc2Id = 1073831792UL;
    private const ulong Npc3Id = 1073831791UL;
    private const ulong BossId = 1073832925UL;

    private static EncounterActor MakePlayer(Vector2 posXZ, int slot = 0) => new()
    {
        EntityId = SelfId,
        PositionYalms = new Vector3(posXZ.X, 0f, posXZ.Y),
        IsPlayer = true,
        IsLocalPlayer = true,
        Role = JobRole.MeleeDps,
        PartySlot = slot
    };

    private static EncounterActor MakeAlly(ulong id, Vector2 posXZ, int slot, bool isNpcBuddy, JobRole role = JobRole.Healer, bool isDead = false) => new()
    {
        EntityId = id,
        PositionYalms = new Vector3(posXZ.X, 0f, posXZ.Y),
        IsPlayer = !isNpcBuddy,
        IsNpcBuddy = isNpcBuddy,
        Role = role,
        PartySlot = slot,
        IsDead = isDead
    };

    private static EncounterActor MakeBoss(Vector2 posXZ) => new()
    {
        EntityId = BossId,
        PositionYalms = new Vector3(posXZ.X, 0f, posXZ.Y),
        IsHostile = true,
        IsTargetable = true
    };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyAnUnrestrictedSinglePartyMarkerAuthorizesAnAllyDash(bool useIcon)
    {
        var module = new TestEncounterModule();
        var boss = MakeBoss(new(16f, 2f));
        var self = MakePlayer(Vector2.Zero);
        var carrier = MakeAlly(Npc1Id, new(15f, 0f), 1, isNpcBuddy: false);
        var other = MakeAlly(Npc2Id, new(-8f, 0f), 2, isNpcBuddy: false);
        var world = new EncounterWorldView
        {
            NowSec = 11f, Player = self, PlayerSlot = 0, PrimaryBoss = boss, HasPrimaryBoss = true,
            Party = [self, carrier, other], Arena = module.CurrentBounds, RunState = module.RunState
        };
        var sink = new RecordingMechanicSink();
        EncounterComponent Create(int repeats = 1, bool donut = false, int min = 0, int max = int.MaxValue, PartyBitMask forbidden = default) =>
            useIcon
                ? new StackWithIconComponent(module, 62u, 123u, 5f, repeatCount: repeats, isDonutStack: donut,
                    minSize: min, maxSize: max, forbiddenPlayers: forbidden)
                : new StackWithCastComponent(module, 123u, 5f, repeatCount: repeats, isDonutStack: donut,
                    minSize: min, maxSize: max, forbiddenPlayers: forbidden);

        void Mark(EncounterComponent component, EncounterActor target)
        {
            if (useIcon)
                component.OnEventIcon(target, 62u, target.EntityId, 10f);
            else
                component.OnCastStarted(boss, new ActorCastInfo { ActionId = 123u, TargetEntityId = target.EntityId, EndSec = 15f }, 10f);
        }

        var single = Create();
        Mark(single, carrier);
        single.Emit(in world, sink);
        var goal = Assert.Single(sink.Goals);
        Assert.True(goal.IsPartyStack);
        Assert.Equal(carrier.EntityId, goal.TargetEntityId);
        Assert.Equal(4f, goal.RadiusYalms);
        Assert.Equal(15f, goal.EndSec);

        foreach (var restricted in new[] { Create(repeats: 2), Create(donut: true), Create(min: 2), Create(max: 4),
                     Create(forbidden: PartyBitMask.FromSlot(2)) })
        {
            sink.Clear();
            Mark(restricted, carrier);
            restricted.Emit(in world, sink);
            Assert.False(Assert.Single(sink.Goals).IsPartyStack);
        }

        sink.Clear();
        Mark(single, other);
        single.OnEventCast(boss, new ActorCastInfo { ActionId = 123u, TargetEntityId = other.EntityId }, 11f);
        single.Emit(in world, sink);
        Assert.False(Assert.Single(sink.Goals).IsPartyStack);

        sink.Clear();
        single.Reset();
        Mark(single, boss);
        single.Emit(in world, sink);
        Assert.False(Assert.Single(sink.Goals).IsPartyStack);
    }

    [Fact]
    public void StackWithCast_SelfTargetWithDutySupportNpcs_Fight3Coords_EmitsMandatoryGatherGoalToNpcCentroid()
    {
        // T1048 Fight #3 t=144.80s: self at (-713.8, 465.2), 3 NPCs stationary at arena center (~16-19y away).
        var module = new TestEncounterModule(ArenaBoundsSpec.Circle(new Vector2(-704f, 480f), 19.5f));
        var self = MakePlayer(new Vector2(-713.8f, 465.2f));
        var npc1 = MakeAlly(Npc1Id, new Vector2(-705.5f, 479.0f), slot: 1, isNpcBuddy: true, role: JobRole.Tank);
        var npc2 = MakeAlly(Npc2Id, new Vector2(-703.4f, 481.5f), slot: 2, isNpcBuddy: true, role: JobRole.Healer);
        var npc3 = MakeAlly(Npc3Id, new Vector2(-704.5f, 478.5f), slot: 3, isNpcBuddy: true, role: JobRole.RangedDps);
        var boss = MakeBoss(new Vector2(-704f, 460f));

        var world = new EncounterWorldView
        {
            NowSec = 145.0f,
            Player = self,
            PlayerSlot = 0,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = [self, npc1, npc2, npc3],
            Actors = [self, npc1, npc2, npc3, boss],
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };

        var comp = new StackWithCastComponent(module, actionId: 29014u, radiusYalms: 6f, suppressHeadmarkerId: 62u);
        var sink = new RecordingMechanicSink();
        comp.OnCastStarted(in boss, new ActorCastInfo { ActionId = 29014u, TargetEntityId = SelfId, EndSec = 149.85f }, nowSec: 144.80f);
        comp.Emit(in world, sink);

        var hint = Assert.Single(sink.CombatHints);
        Assert.Equal(CombatHintKind.PersonalDamage, hint.Kind);
        Assert.Equal(SelfId, hint.TargetEntityId);
        Assert.Equal(PartyBitMask.All8, hint.TargetPartyMask);

        var goal = Assert.Single(sink.Goals);
        Assert.Equal(GoalHintKind.StackOnAlly, goal.Kind);
        Assert.True(goal.IsMandatory);
        Assert.False(goal.IsPartyStack);
        Assert.Equal(0UL, goal.TargetEntityId);

        var expectedCentroid = (npc1.PosXZ + npc2.PosXZ + npc3.PosXZ) / 3f;
        Assert.True(Vector2.Distance(expectedCentroid, goal.TargetXZ) < 0.05f,
            $"Expected NPC centroid {expectedCentroid}, got {goal.TargetXZ}");
        Assert.InRange(goal.RadiusYalms, 1.0f, 3.9f);
    }

    [Fact]
    public void StackWithCast_SelfTargetWithPartialRangeDutySupportNpcs_Fight5Coords_StillPullsIntoAllThreeNpcs()
    {
        // T1048 Fight #5 t=144.75s: self at (-709.6, 483.3); 1 NPC at 5.9y, 2 NPCs at 6.8-7.0y -> previously 2-way HP=93!
        var module = new TestEncounterModule(ArenaBoundsSpec.Circle(new Vector2(-704f, 480f), 19.5f));
        var self = MakePlayer(new Vector2(-709.6f, 483.3f));
        var npc1 = MakeAlly(Npc1Id, new Vector2(-705.5f, 479.0f), slot: 1, isNpcBuddy: true, role: JobRole.Tank);
        var npc2 = MakeAlly(Npc2Id, new Vector2(-703.0f, 481.5f), slot: 2, isNpcBuddy: true, role: JobRole.Healer);
        var npc3 = MakeAlly(Npc3Id, new Vector2(-704.5f, 478.5f), slot: 3, isNpcBuddy: true, role: JobRole.RangedDps);
        var boss = MakeBoss(new Vector2(-704f, 460f));

        var world = new EncounterWorldView
        {
            NowSec = 145.0f,
            Player = self,
            PlayerSlot = 0,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = [self, npc1, npc2, npc3],
            Actors = [self, npc1, npc2, npc3, boss],
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };

        var comp = new StackWithCastComponent(module, actionId: 29014u, radiusYalms: 6f);
        var sink = new RecordingMechanicSink();
        comp.OnCastStarted(in boss, new ActorCastInfo { ActionId = 29014u, TargetEntityId = SelfId, EndSec = 149.73f }, nowSec: 144.75f);
        comp.Emit(in world, sink);

        var goal = Assert.Single(sink.Goals);
        Assert.Equal(GoalHintKind.StackOnAlly, goal.Kind);
        Assert.True(goal.IsMandatory);
        var distToGoal = Vector2.Distance(self.PosXZ, goal.TargetXZ);
        Assert.True(distToGoal > goal.RadiusYalms,
            $"Expected player ({distToGoal:F2}y) outside gather radius ({goal.RadiusYalms:F2}y) so solver pulls into all 3 NPCs.");

        // Standing anywhere within gatherRadius of TargetXZ must keep every NPC inside 6y stack radius.
        var maxNpcDistFromCentroid = MathF.Max(
            Vector2.Distance(goal.TargetXZ, npc1.PosXZ),
            MathF.Max(Vector2.Distance(goal.TargetXZ, npc2.PosXZ), Vector2.Distance(goal.TargetXZ, npc3.PosXZ)));
        Assert.True(goal.RadiusYalms + maxNpcDistFromCentroid <= 5.5f,
            $"Gather radius ({goal.RadiusYalms:F2}) + spread ({maxNpcDistFromCentroid:F2}) must guarantee < 6y soak for all NPCs.");
    }

    [Fact]
    public void StackWithCast_HumanOnlyParty_NearbyEmitsNoGoal_StrandedEmitsGatherGoal()
    {
        var module = new TestEncounterModule(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        var boss = MakeBoss(new Vector2(100f, 90f));
        var self = MakePlayer(new Vector2(100f, 100f));

        // 1. Human ally within radius * 0.8 (4.0y <= 4.8y): no goal emitted (avoid mutual-chase jitter).
        var nearAlly = MakeAlly(Npc1Id, new Vector2(104f, 100f), slot: 1, isNpcBuddy: false);
        var farAlly = MakeAlly(Npc2Id, new Vector2(114f, 100f), slot: 2, isNpcBuddy: false);
        var worldNear = new EncounterWorldView
        {
            NowSec = 11f,
            Player = self,
            PlayerSlot = 0,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = [self, nearAlly, farAlly],
            Actors = [self, nearAlly, farAlly, boss],
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };

        var comp = new StackWithCastComponent(module, actionId: 27737u, radiusYalms: 6f);
        var sink = new RecordingMechanicSink();
        comp.OnCastStarted(in boss, new ActorCastInfo { ActionId = 27737u, TargetEntityId = SelfId, EndSec = 15f }, nowSec: 10f);
        comp.Emit(in worldNear, sink);
        Assert.Empty(sink.Goals);

        // 2. All human allies stranded 15y away: emits gather goal toward ally cluster.
        var stranded1 = MakeAlly(Npc1Id, new Vector2(114f, 100f), slot: 1, isNpcBuddy: false);
        var stranded2 = MakeAlly(Npc2Id, new Vector2(116f, 101f), slot: 2, isNpcBuddy: false);
        var worldStranded = new EncounterWorldView
        {
            NowSec = 11f,
            Player = self,
            PlayerSlot = 0,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = [self, stranded1, stranded2],
            Actors = [self, stranded1, stranded2, boss],
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };
        sink.Clear();
        comp.Emit(in worldStranded, sink);
        var goal = Assert.Single(sink.Goals);
        Assert.Equal(GoalHintKind.StackOnAlly, goal.Kind);
        Assert.Equal(0UL, goal.TargetEntityId);
        Assert.True(Vector2.Distance(new Vector2(115f, 100.5f), goal.TargetXZ) < 0.05f);
    }

    [Fact]
    public void StackWithCast_ConcurrentTwoStacks_SelfCarrierAvoidsOtherStackAndNeverStacksOntoIt()
    {
        // Issue #307 BUG-2 (Ex75 50046): H2 (self) & H1 (otherCarrier) both targeted by concurrent r=6 stacks.
        var module = new TestEncounterModule(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        var boss = MakeBoss(new Vector2(100f, 92f));
        var self = MakePlayer(new Vector2(106.6f, 101.3f), slot: 0);
        var otherCarrier = MakeAlly(Npc1Id, new Vector2(94.1f, 100.9f), slot: 1, isNpcBuddy: false, role: JobRole.Healer);
        var h1GroupAlly = MakeAlly(Npc2Id, new Vector2(93.5f, 100.5f), slot: 2, isNpcBuddy: false, role: JobRole.Tank);
        var h2GroupAlly = MakeAlly(Npc3Id, new Vector2(114.0f, 101.0f), slot: 3, isNpcBuddy: false, role: JobRole.RangedDps);

        var world = new EncounterWorldView
        {
            NowSec = 327.0f,
            Player = self,
            PlayerSlot = 0,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = [self, otherCarrier, h1GroupAlly, h2GroupAlly],
            Actors = [self, otherCarrier, h1GroupAlly, h2GroupAlly, boss],
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };

        var comp = new StackWithCastComponent(module, actionId: 50046u, radiusYalms: 6f, suppressHeadmarkerId: 318u);
        var sink = new RecordingMechanicSink();
        comp.OnCastStarted(in boss, new ActorCastInfo { ActionId = 50046u, TargetEntityId = SelfId, EndSec = 331.4f }, nowSec: 326.4f);
        comp.OnCastStarted(in boss, new ActorCastInfo { ActionId = 50046u, TargetEntityId = Npc1Id, EndSec = 331.4f }, nowSec: 326.4f);
        comp.Emit(in world, sink);

        // Must emit avoidance Circle hazard on otherCarrier (H1).
        var hz = Assert.Single(sink.Hazards);
        Assert.Equal(HazardShape.Circle, hz.Shape);
        Assert.Equal(6f, hz.Param1);
        Assert.Equal(otherCarrier.PosXZ, hz.OriginXZ);
        Assert.Equal(Npc1Id, hz.OwnerEntityId);

        // Must NOT emit StackOnAlly targeting otherCarrier (94.1, 100.9); gather target must be free ally h2GroupAlly (114, 101).
        var goal = Assert.Single(sink.Goals);
        Assert.Equal(GoalHintKind.StackOnAlly, goal.Kind);
        Assert.Equal(0UL, goal.TargetEntityId);
        Assert.True(Vector2.Distance(goal.TargetXZ, h2GroupAlly.PosXZ) < 0.05f,
            $"Self carrier must gather with free ally {h2GroupAlly.PosXZ}, not {goal.TargetXZ}");
        Assert.True(Vector2.Distance(goal.TargetXZ, otherCarrier.PosXZ) > 10f);

        // Self PersonalDamage hint emitted first so ActiveStackGoalTargetId stays SelfId.
        Assert.Equal(2, sink.CombatHints.Count);
        Assert.Equal(SelfId, sink.CombatHints[0].TargetEntityId);
    }

    [Fact]
    public void StackWithCast_ConcurrentTwoStacks_NonCarrierEmitsSlotAssignmentInsteadOfOverwritingGoals()
    {
        var module = new TestEncounterModule(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        var boss = MakeBoss(new Vector2(100f, 92f));
        var self = MakePlayer(new Vector2(102f, 102f), slot: 0);
        var carrierA = MakeAlly(Npc1Id, new Vector2(94f, 100f), slot: 1, isNpcBuddy: false, role: JobRole.Healer);
        var carrierB = MakeAlly(Npc2Id, new Vector2(106f, 100f), slot: 2, isNpcBuddy: false, role: JobRole.Healer);
        var otherDps = MakeAlly(Npc3Id, new Vector2(98f, 102f), slot: 3, isNpcBuddy: false, role: JobRole.MeleeDps);

        var world = new EncounterWorldView
        {
            NowSec = 11f,
            Player = self,
            PlayerSlot = 0,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = [self, carrierA, carrierB, otherDps],
            Actors = [self, carrierA, carrierB, otherDps, boss],
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };

        var comp = new StackWithCastComponent(module, actionId: 50046u, radiusYalms: 6f);
        var sink = new RecordingMechanicSink();
        comp.OnCastStarted(in boss, new ActorCastInfo { ActionId = 50046u, TargetEntityId = Npc1Id, EndSec = 15f }, nowSec: 10f);
        comp.OnCastStarted(in boss, new ActorCastInfo { ActionId = 50046u, TargetEntityId = Npc2Id, EndSec = 15f }, nowSec: 10f);
        comp.Emit(in world, sink);

        Assert.Empty(sink.Goals);
        var slotSpec = Assert.Single(sink.SlotAssignments);
        Assert.Equal(50046u, slotSpec.RuleId);
        Assert.Equal(2, slotSpec.SlotCount);
        Assert.Equal(SlotAssignmentMode.RoleBalancedPairStack, slotSpec.Mode);
        Assert.True(slotSpec.Slots[0].IsVitalSlot);
        Assert.True(slotSpec.Slots[1].IsVitalSlot);
        Assert.Equal(carrierA.PosXZ, slotSpec.Slots[0].AnchorXZ);
        Assert.Equal(carrierB.PosXZ, slotSpec.Slots[1].AnchorXZ);
        Assert.True(slotSpec.AllowedPartyMask.Has(0));
        Assert.False(slotSpec.AllowedPartyMask.Has(1));
        Assert.False(slotSpec.AllowedPartyMask.Has(2));
        Assert.True(slotSpec.AllowedPartyMask.Has(3));
    }

    [Fact]
    public void StackWithIcon_SelfWithNpcsAndConcurrentTwoStacks_BehavesConsistentlyWithStackWithCast()
    {
        var module = new TestEncounterModule(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        var boss = MakeBoss(new Vector2(100f, 90f));
        var self = MakePlayer(new Vector2(86f, 100f), slot: 0);
        var npc1 = MakeAlly(Npc1Id, new Vector2(100f, 100f), slot: 1, isNpcBuddy: true);
        var npc2 = MakeAlly(Npc2Id, new Vector2(102f, 100f), slot: 2, isNpcBuddy: true);
        var npc3 = MakeAlly(Npc3Id, new Vector2(101f, 102f), slot: 3, isNpcBuddy: true);

        var world = new EncounterWorldView
        {
            NowSec = 11f,
            Player = self,
            PlayerSlot = 0,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = [self, npc1, npc2, npc3],
            Actors = [self, npc1, npc2, npc3, boss],
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };

        // 1. Single icon stack on self with Duty Support NPCs -> gathers to NPC centroid.
        var comp = new StackWithIconComponent(module, iconId: 161u, resolveActionId: 27737u, radiusYalms: 6f, durationSec: 5f);
        var sink = new RecordingMechanicSink();
        comp.OnEventIcon(in self, 161u, SelfId, nowSec: 10f);
        comp.Emit(in world, sink);

        var goal = Assert.Single(sink.Goals);
        Assert.Equal(GoalHintKind.StackOnAlly, goal.Kind);
        Assert.Equal(0UL, goal.TargetEntityId);
        Assert.False(goal.IsPartyStack);
        Assert.True(Vector2.Distance((npc1.PosXZ + npc2.PosXZ + npc3.PosXZ) / 3f, goal.TargetXZ) < 0.05f);

        // 2. Concurrent 2-stack (self + npc1): emits Circle hazard on npc1 and avoids npc1/npc2/npc3 inside npc1's 6y circle.
        comp.OnEventIcon(in npc1, 161u, Npc1Id, nowSec: 10f);
        sink.Clear();
        comp.Emit(in world, sink);
        var hz = Assert.Single(sink.Hazards);
        Assert.Equal(HazardShape.Circle, hz.Shape);
        Assert.Equal(npc1.PosXZ, hz.OriginXZ);
        Assert.Empty(sink.Goals);

        // 3. Non-carrier concurrent 2-stack (npc1 + npc3): emits SlotAssignmentSpec.
        comp.Reset();
        comp.OnEventIcon(in npc1, 161u, Npc1Id, nowSec: 10f);
        comp.OnEventIcon(in npc3, 161u, Npc3Id, nowSec: 10f);
        sink.Clear();
        comp.Emit(in world, sink);
        Assert.Empty(sink.Goals);
        var slotSpec = Assert.Single(sink.SlotAssignments);
        Assert.Equal(2, slotSpec.SlotCount);
        Assert.Equal(27737u, slotSpec.RuleId);
    }

    [Fact]
    public void LineStackComponent_SelfTargetWithDutySupportNpcs_EmitsLineStackGoalAndPreservesObstacleProtection()
    {
        const uint RockDataId = 0x5555u;
        var module = new TestEncounterModule(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        var boss = MakeBoss(new Vector2(100f, 92f));
        var self = MakePlayer(new Vector2(114f, 100f), slot: 0);
        var npc1 = MakeAlly(Npc1Id, new Vector2(100f, 106f), slot: 1, isNpcBuddy: true);
        var npc2 = MakeAlly(Npc2Id, new Vector2(101f, 107f), slot: 2, isNpcBuddy: true);
        var rock = new EncounterActor
        {
            EntityId = 90001UL,
            DataId = RockDataId,
            PositionYalms = new Vector3(95f, 0f, 100f),
            HitboxRadius = 1.5f
        };

        var world = new EncounterWorldView
        {
            NowSec = 11f,
            Player = self,
            PlayerSlot = 0,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = [self, npc1, npc2],
            Actors = [self, npc1, npc2, boss, rock],
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };

        var comp = new LineStackComponent(
            module,
            iconId: 719u,
            resolveActionId: 37750u,
            lengthYalms: 40f,
            halfWidthYalms: 3.0f,
            protectObstacleDataIds: [RockDataId]);
        var sink = new RecordingMechanicSink();
        comp.OnEventIcon(in boss, 719u, SelfId, nowSec: 10f);
        comp.Emit(in world, sink);

        // Obstacle protection cone preserved.
        Assert.Contains(sink.Hazards, h => h.Shape == HazardShape.Cone);

        // LineStack goal aligns Boss -> NPC centroid so the beam hits the NPCs.
        var goal = Assert.Single(sink.Goals);
        Assert.Equal(GoalHintKind.LineStack, goal.Kind);
        Assert.True(goal.IsMandatory);
        Assert.Equal(0UL, goal.TargetEntityId);
        Assert.Equal(boss.PosXZ, goal.OriginXZ);
        Assert.True(Vector2.Distance((npc1.PosXZ + npc2.PosXZ) / 2f, goal.TargetXZ) < 0.05f);
        Assert.True(goal.MinAlongYalms >= 10f,
            $"Expected MinAlongYalms near NPC cluster distance (~14.5y), got {goal.MinAlongYalms:F2}");
    }
}
