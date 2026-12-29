using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Jobs.BlackMage;
using AEAssist4.Jobs.Monk;
using AEAssist4.Jobs.Viper;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>Ordinary stack admission and actual landing safety shared by the three jobs.</summary>
public sealed class PartyStackLandingTests
{
    private sealed class StackModule() : EncounterModule(ArenaBoundsSpec.Circle(Vector2.Zero, 35f)) { }
    private sealed class ZeroClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    [Theory]
    [InlineData(JobId.Monk, true, false, true)]
    [InlineData(JobId.Viper, true, false, true)]
    [InlineData(JobId.BlackMage, true, false, true)]
    [InlineData(JobId.Monk, true, false, false)]
    [InlineData(JobId.Viper, true, false, false)]
    [InlineData(JobId.BlackMage, true, false, false)]
    [InlineData(JobId.Monk, false, false, true)]
    [InlineData(JobId.Viper, false, false, true)]
    [InlineData(JobId.BlackMage, false, false, true)]
    [InlineData(JobId.Monk, true, true, true)]
    [InlineData(JobId.Viper, true, true, true)]
    public void UltimaStackKeepsWalkingUntilLandingAndRespectsMobilityPolicy(JobId job, bool enabled, bool tight, bool asyncSolver)
    {
        var config = new Configuration();
        config.Mechanics.Enabled = config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = asyncSolver;
        config.Mechanics.AutoSprintEnabled = true;
        config.Mechanics.MobilityPolicy = enabled ? MobilityExecutionPolicy.Conservative : MobilityExecutionPolicy.Disabled;
        config.Mechanics.CustomDutiesDirectory = Path.Combine(RepoPaths.FindRepoRoot(), "data", "packs", "_official");
        var clock = new ZeroClock();
        var hints = new MechanicsWorldHintsChannel();
        using var host = new EncounterHost(config, computeClock: clock);
        Assert.True(host.PrewarmTerritoryForReplay(1048u, TimeSpan.FromSeconds(30)));
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        var world = new SimulatedCombatWorld();
        var movement = new MockMemApiMovement(world);
        var arbiter = new MovementArbiter(movement, new MockMemApiNavigation(world));
        using var coordinator = new MechanicsCoordinator(
            config, host, new AutoHazardSensor(new MockMemApiData()), dispatcher, hints, new MechanicsUnplannedHitTracker(),
            movementArbiter: arbiter);
        var skill = job switch
        {
            JobId.BlackMage => BlackMageActions.AetherialManipulation,
            JobId.Monk => MonkActions.Thunderclap,
            _ => ViperActions.Slither
        };
        var caster = job == JobId.BlackMage;
        var role = caster ? JobRole.MagicDps : JobRole.MeleeDps;
        var charges = caster ? (byte)1 : (byte)2;
        var start = new Vector3(-713.5f, 0f, 480f);
        var marked = new Vector3(-694.5f, 0f, 480f);
        var landing = marked - new Vector3(0.5f, 0f, 0f);
        var boss = new EntitySnapshot(100, 0x3900, CombatEntityCategory.Hostile, new Vector3(-697.5f, 0f, 480f), 2f, 0f,
            false, true, 29014u, tight ? 2900L : 4900L, true, true, false, true, 100_000, 100_000, 0, 0, 2) { IsBoss = true };
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_100L, 1048u, 1UL),
            Encounter = new EncounterSnapshot { InCombat = true, TerritoryId = 1048u, DutyState = DutyState.InProgress },
            Player = new PlayerSnapshot(1, job, 50, start, 0f, 50_000u, 50_000u, 10_000u, 10_000u, InCombat: true) { Role = role },
            Party = new[] { Member(1, 0f) with { PositionYalms = start, Level = 50, JobId = job, Role = role },
                Member(2, 0f) with { PositionYalms = marked, Level = 50, Role = JobRole.Healer } },
            CurrentTarget = new CurrentTargetSnapshot(100),
            Entities = new[] { boss },
            ActionStates = new ActionStateSnapshot[]
            {
                new(skill.Key, Availability.Available, skill.CanonicalId, skill.CanonicalId, true, true,
                    caster ? 10_000 : 30_000, 0, charges, charges, 0, 0, 800, null, caster ? 25f : 20f, skill.TargetCompatibility, true, true)
            },
            Events = new CombatEventBatch(10_084L, 10_100L, new EventLoss(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.CastStarted, 100, 29014u, 10_100L, 1, 1, TargetObjectId: 2) })
        };
        coordinator.OnCombatFrame(in frame, false, false);
        Assert.Equal(2UL, coordinator.LastEffectiveGoal.TargetEntityId);
        Assert.True(coordinator.LatestMicroRequest.IsActive);
        Assert.True(coordinator.LatestMicroRequest.TargetPoint3D.X > start.X);
        Assert.Null(coordinator.LastMobilityRequest);
        Assert.False(hints.LatestOutput.WorldHints.CasterMobility.IsTeleportLandingSafe);

        world.SetPlayer(world.Player with { PositionYalms = start });
        var drive = arbiter.Update(start, coordinator.LatestMicroRequest, default, nowSec: 10.1f);
        Assert.True(drive.LocalMovementActive);
        frame = frame with
        {
            Header = new CombatFrameHeader(10_350L, 1048u, 1UL),
            Player = frame.Player with { IsMoving = true },
            Entities = new[] { boss with { CastRemainingMs = boss.CastRemainingMs - 250 } },
            Events = new CombatEventBatch(10_100L, 10_350L, new EventLoss(EventLossKind.Complete, null), ReadOnlyMemory<CombatEvent>.Empty)
        };
        coordinator.OnCombatFrame(in frame, false, false);
        Assert.True(coordinator.LastEffectiveGoal.IsPartyStack);
        Assert.True(coordinator.LatestMicroRequest.IsActive);
        Assert.True(coordinator.LatestMicroRequest.TargetPoint3D.X > start.X);
        Assert.True(hints.IsDashSafe(in frame, start, landing, isBlink: false));
        var walkingToStack = (hints.LatestOutput.WorldHints.MovementPlan.IntentFlags & MovementIntentFlags.IsAutoStackApproach) != 0;
        Assert.Equal(caster && enabled, walkingToStack);
        if (!enabled)
        {
            Assert.Null(coordinator.LastMobilityRequest);
            Assert.False(hints.LatestOutput.WorldHints.CasterMobility.IsTeleportLandingSafe);
            return;
        }
        if (caster)
        {
            Assert.Null(coordinator.LastMobilityRequest);
            var proposal = hints.LatestOutput.WorldHints.CasterMobility;
            Assert.True(proposal.IsTeleportLandingSafe);
            Assert.Equal(2UL, proposal.RecommendedTeleportAllyObjectId);
            Assert.True(proposal.TeleportGainYalms >= 8f);

            // Input can precede the next movement arbitration and the player's moving flag.
            movement.SimulatedUserManualOverride = true;
            var manual = frame with
            {
                Header = new CombatFrameHeader(10_367L, 1048u, 1UL),
                Player = frame.Player with { IsMoving = false },
                Events = new CombatEventBatch(10_350L, 10_367L, new EventLoss(EventLossKind.Complete, null), ReadOnlyMemory<CombatEvent>.Empty)
            };
            coordinator.OnCombatFrame(in manual, false, false);
            Assert.False(hints.LatestOutput.WorldHints.CasterMobility.IsTeleportLandingSafe);
            Assert.Equal(MovementIntentFlags.None, hints.LatestOutput.WorldHints.MovementPlan.IntentFlags & MovementIntentFlags.IsAutoStackApproach);
            movement.SimulatedUserManualOverride = false;
        }
        else
        {
            Assert.Equal(skill.CanonicalId, coordinator.LastMobilityRequest?.ActionId);
            Assert.Equal(2UL, coordinator.LastMobilityRequest?.TargetObjectId);
            Assert.True(coordinator.LastMobilityRequest?.RequiresFreeWeave);
            if (tight)
                Assert.Equal(SprintSchedulePriority.MandatoryHard, coordinator.LastSprintRequest?.Priority);
        }

        var landed = frame with
        {
            Header = new CombatFrameHeader(10_900L, 1048u, 1UL),
            Player = frame.Player with { PositionYalms = landing, IsMoving = false },
            Party = new[] { frame.Party.Span[0] with { PositionYalms = landing }, frame.Party.Span[1] },
            Entities = new[] { boss with { CastRemainingMs = boss.CastRemainingMs - 800 } },
            Events = new CombatEventBatch(10_884L, 10_900L, new EventLoss(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.ActionEffect, 1, skill.CanonicalId, 10_900L, 1, 2, TargetObjectId: 2) })
        };
        coordinator.OnCombatFrame(in landed, false, false);
        Assert.True(coordinator.LastEffectiveGoal.IsPartyStack);
        Assert.False(coordinator.LatestMicroRequest.IsActive);
        Assert.Null(coordinator.LastMobilityRequest);
        Assert.Equal(0UL, hints.LatestOutput.WorldHints.CasterMobility.RecommendedTeleportAllyObjectId);
    }

    [Theory]
    [InlineData(false, 0f)]
    [InlineData(true, 0f)]
    [InlineData(false, 0.3f)]
    [InlineData(true, 0.3f)]
    public void DelayedSecondMarkerCannotSendAnAllyDashToTheFirstGroup(bool icon, float lateBy)
    {
        var module = new StackModule();
        var sink = new EncounterMechanicSink();
        var self = new EncounterActor { EntityId = 1, IsPlayer = true, IsLocalPlayer = true, PartySlot = 0 };
        var first = new EncounterActor { EntityId = 2, IsPlayer = true, PartySlot = 1, PositionYalms = new(16f, 0f, 0f) };
        var second = new EncounterActor { EntityId = 3, IsPlayer = true, PartySlot = 2, PositionYalms = new(-16f, 0f, 0f) };
        var boss = new EncounterActor { EntityId = 100, IsHostile = true, IsTargetable = true };
        EncounterComponent stack = icon
            ? new StackWithIconComponent(module, 318u, 29014u, 6f, durationSec: 5f)
            : new StackWithCastComponent(module, 29014u, 6f);
        void Mark(EncounterActor actor, float at)
        {
            if (icon)
                stack.OnEventIcon(actor, 318u, actor.EntityId, at);
            else
                stack.OnCastStarted(boss, new ActorCastInfo { ActionId = 29014u, TargetEntityId = actor.EntityId, EndSec = 15f }, at);
        }
        void Tick(float now)
        {
            var world = new EncounterWorldView
            {
                NowSec = now, Player = self, PlayerSlot = 0, PrimaryBoss = boss, HasPrimaryBoss = true,
                Party = [self, first, second], Actors = [self, first, second, boss], Arena = module.CurrentBounds, RunState = module.RunState
            };
            sink.BeginFrame(now);
            stack.Emit(in world, sink);
            Assert.Equal(0UL, Select(sink, [Member(2, 16f), Member(3, -16f)], now: now));
        }

        Mark(first, 10f - lateBy);
        Tick(10f);
        Assert.True(sink.GoalIsMandatory);
        Assert.Equal(2UL, sink.Goal.TargetEntityId);
        Tick(10.033f);
        Mark(second, 10.05f);
        Tick(10.05f);
        Tick(10.25f);
        Assert.False(sink.SlotAssignments.IsEmpty);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SingleStackPrefersTheMarkedPlayerAndExpiresWithTheFrame(bool icon)
    {
        var sink = Stack(16f, icon);
        PartyMemberSnapshot[] party = [Member(3, 15f), Member(2, 16f)];
        Assert.Equal(2UL, Select(sink, party));
        var oldGoal = sink.Goal;
        sink.BeginFrame(10.1f);
        Assert.Equal(0UL, Select(sink, party, goal: oldGoal));
        Emit(sink, 16f, icon);
        Assert.Equal(2UL, Select(sink, party));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ConcurrentAssignmentsAndMarkersBlockOptionalDashesRegardlessOfOrder(bool before)
    {
        foreach (var conflict in new Action<EncounterMechanicSink>[]
        {
            sink => sink.SubmitSlotAssignment(new SlotAssignmentSpec { ResolveAtSec = 15f }),
            sink => sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.PersonalDamage, TargetEntityId = 3,
                TargetPartyMask = PartyBitMask.All8, TriggerAtSec = 15f
            }),
            sink => sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.StackOnAlly, TargetEntityId = 3, TargetXZ = new(15f, 0f),
                IsMandatory = true, RadiusYalms = 4.8f, EndSec = 15f
            })
        })
        {
            var sink = Stack(16f);
            sink.BeginFrame(10.1f);
            if (before)
                conflict(sink);
            Emit(sink, 16f, false);
            if (!before)
                conflict(sink);
            Assert.Equal(0UL, Select(sink, [Member(2, 16f), Member(3, 15f)]));
            Assert.True(sink.GoalIsMandatory);
        }
    }

    [Fact]
    public void SubstituteMustLandInsideEvenAfterHitboxOffsetAndMotion()
    {
        var sink = Stack(22f);
        var carrier = Member(2, 22f);
        var edge = Member(3, 17.4f);
        var safe = Member(4, 19.5f);
        Assert.Equal(0UL, Select(sink, [carrier, edge]));
        Assert.Equal(4UL, Select(sink, [carrier, edge, Member(5, 18f), safe]));
        var tracker = new AllyKinematicsTracker();
        tracker.Update([new() { EntityId = 4, Position = new(20.5f, 0f) }], Vector2.Zero, 9.8f);
        tracker.Update([new() { EntityId = 4, Position = new(19.5f, 0f) }], Vector2.Zero, 10f);
        Assert.Equal(0UL, Select(sink, [carrier, safe], tracker: tracker));
        Assert.Equal(0UL, Select(sink, [carrier with { CurrentHp = 0 }, safe]));
        Assert.Equal(0UL, Select(sink, [carrier with { IsTargetable = false }, safe]));
        Assert.Equal(0UL, Select(sink, [safe]));
        sink.SubmitCombatHint(new CombatHintSpec { Kind = CombatHintKind.TankBuster, TargetEntityId = 2, TriggerAtSec = 14f });
        Assert.Equal(0UL, Select(sink, [carrier, safe]));
    }

    [Fact]
    public void UnsafeOrLateLandingKeepsTheWalkEvenWithAnotherNearbyAlly()
    {
        var sink = Stack(16f);
        PartyMemberSnapshot[] party = [Member(2, 16f), Member(3, 13f)];
        Assert.Equal(0UL, Select(sink, party, raw: [HazardPrimitive.CreateCircle(new(8f, 0f), 1f, 10f, 11f)]));
        Assert.Equal(0UL, Select(sink, party, future: [HazardPrimitive.CreateCircle(new(15.5f, 0f), 1f, 14f, 15f)]));
        var constraints = HardConstraintBuffer.Empty;
        constraints.TryAddGoal(GoalSpec.CreateStayOutside(new(15.5f, 0f), 1.5f));
        Assert.Equal(0UL, Select(sink, party, constraints: constraints));
        Assert.Equal(0UL, Select(sink, party, now: 14.3f));
        Assert.Equal(0UL, Select(sink, party, player: new(12f, 0f)));
        Assert.Equal(0UL, Select(sink, party, goal: sink.Goal with { IsPartyStack = false }));
        Assert.Equal(2UL, Select(sink, party));
    }

    private static ulong Select(EncounterMechanicSink sink, PartyMemberSnapshot[] party,
        GoalSpec? goal = null, AllyKinematicsTracker? tracker = null, Vector2 player = default,
        HardConstraintBuffer constraints = default, float now = 10f,
        ReadOnlySpan<HazardPrimitive> raw = default, ReadOnlySpan<HazardPrimitive> future = default)
    {
        var frame = new CombatFrame
        {
            Player = new PlayerSnapshot(1, JobId.Monk, 100, new(player.X, 0f, player.Y), 0f,
                50_000u, 50_000u, 10_000u, 10_000u, InCombat: true),
            Party = party
        };
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateRect(Vector2.Zero, 35f, 35f));
        return PartyStackLanding.TrySelect(in frame, in domain, goal ?? sink.Goal, sink.GoalIsMandatory, in constraints,
            sink, tracker, [], raw, future, player, 20f, now, now + 6f, 0.25f, 0.45f, out var selected)
            ? selected.AllyId : 0UL;
    }

    private static PartyMemberSnapshot Member(byte id, float x) =>
        new(id, id, JobId.Scholar, 100, 50_000u, 50_000u, 10_000u, 10_000u, false)
        { PositionYalms = new Vector3(x, 0f, 0f), HitboxRadiusYalms = 0.5f, IsTargetable = true };

    private static EncounterMechanicSink Stack(float x, bool icon = false)
    {
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(9.5f);
        Emit(sink, x, icon);
        sink.BeginFrame(10f);
        Emit(sink, x, icon);
        return sink;
    }

    private static void Emit(EncounterMechanicSink sink, float x, bool icon)
    {
        var module = new StackModule();
        var self = new EncounterActor { EntityId = 1, IsPlayer = true, IsLocalPlayer = true, PartySlot = 0 };
        var ally = new EncounterActor { EntityId = 2, IsPlayer = true, PartySlot = 1, PositionYalms = new(x, 0f, 0f) };
        var boss = new EncounterActor { EntityId = 100, IsHostile = true, IsTargetable = true };
        var world = new EncounterWorldView
        {
            NowSec = 10.1f, Player = self, PlayerSlot = 0, PrimaryBoss = boss, HasPrimaryBoss = true,
            Party = [self, ally], Actors = [self, ally, boss], Arena = module.CurrentBounds, RunState = module.RunState
        };
        if (icon)
        {
            var marker = new StackWithIconComponent(module, iconId: 318u, resolveActionId: 29014u, radiusYalms: 6f, durationSec: 5f);
            marker.OnEventIcon(in ally, 318u, 2, 9.5f);
            marker.Emit(in world, sink);
        }
        else
        {
            var cast = new StackWithCastComponent(module, actionId: 29014u, radiusYalms: 6f);
            cast.OnCastStarted(in boss, new ActorCastInfo { ActionId = 29014u, TargetEntityId = 2, EndSec = 15f }, 9.5f);
            cast.Emit(in world, sink);
        }
    }
}
