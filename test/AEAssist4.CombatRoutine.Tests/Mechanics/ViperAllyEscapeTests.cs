using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Jobs.Monk;
using AEAssist4.Jobs.Viper;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>Slither and Thunderclap targeting, charge protection and final movement checks.</summary>
public sealed class ViperAllyEscapeTests
{
    private const ulong Boss = 100;
    private const uint Slither = 34646;
    private static readonly WalkableDomain Domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 30f));
    private static readonly CombatValueField Melee = CombatValueField.CreateMelee(new(16f, 0f), 2f);
    private static readonly HazardPrimitive[] Threat = [HazardPrimitive.CreateCircle(Vector2.Zero, 6f, 13f, 14f)];

    [Fact]
    public void LastPartySlotCanBeTheOnlyMeleeLanding()
    {
        var frame = Frame(2, [Member(2, 7f), Member(3, 8f), Member(4, 8f), Member(5, 9f),
            Member(6, 9f), Member(7, 10f), Member(8, 15f)]);
        var options = Build(frame);
        Assert.Equal(8, options.Count);
        Assert.Equal(Boss, options[0].TargetEntityId);
        for (var i = 1; i < 7; i++)
            Assert.True(options[i].IsSurvivalOnly);
        Assert.Equal(8UL, options[7].TargetEntityId);
        Assert.False(options[7].IsSurvivalOnly);
        Assert.True(options[7].TryGetTargetLanding(Vector2.Zero, out var landing));
        Assert.Equal(new Vector2(14.5f, 0f), landing);
    }

    [Fact]
    public void MarkedOrUnsafeAllyCannotHideAnotherSafeTarget()
    {
        var frame = Frame(2, [Member(2, 15f), Member(3, 15f, 4f)]);
        var buster = new EncounterMechanicSink();
        buster.SubmitCombatHint(new CombatHintSpec { Kind = CombatHintKind.TankBuster, TargetEntityId = 2, TriggerAtSec = 13f });
        OnlySecond(Build(frame, sink: buster));
        var spread = new EncounterMechanicSink();
        spread.SubmitHazard(HazardSpec.Circle(new(15f, 0f), 2f, 13f, 14f, ownerEntityId: 2, actionId: 11));
        OnlySecond(Build(frame, sink: spread));
        var future = new EncounterMechanicSink();
        future.SubmitFutureHazard(HazardSpec.Circle(new(15f, 0f), 2f, 15f, 16f));
        OnlySecond(Build(frame, sink: future));
        OnlySecond(Build(frame, raw: [HazardPrimitive.CreateCircle(new(14.5f, 0f), 0.15f, 13f, 14f)]));
        OnlySecond(Build(frame, active: [.. Threat, HazardPrimitive.CreateCircle(new(7f, 0f), 0.8f, 10f, 11f)]));
        var tracker = new AllyKinematicsTracker();
        tracker.Update([new() { EntityId = 2, Position = new(15f, 1f) }], new(16f, 0f), 9.8f);
        tracker.Update([new() { EntityId = 2, Position = new(15f, 0f) }], new(16f, 0f), 10f);
        OnlySecond(Build(frame, tracker: tracker, active: [.. Threat, HazardPrimitive.CreateCircle(new(15f, -4f), 1.5f, 13f, 14f)]));

        static void OnlySecond(MobilityOptionBuffer options)
        {
            Assert.Equal(2, options.Count);
            Assert.Equal(3UL, options[1].TargetEntityId);
            Assert.False(options[1].IsSurvivalOnly);
        }
    }

    [Fact]
    public void LastChargeStillAllowsRescueExplicitLeaseAndEnemyReturn()
    {
        var frame = Frame(1, [Member(2, 15f)]);
        var state = MobilitySessionState.CreateDefault();
        Tick(ref state, frame);
        Assert.Null(state.LastRequest);
        Tick(ref state, frame, survival: true);
        Assert.True(state.LastRequest?.AllowLastCharge);
        Assert.False(state.LastRequest?.RequiresFreeWeave);
        Tick(ref state, frame, lease: MobilityLease.Grant(Slither, MobilityUsageFlags.Evade, 1000, 10_000, allowLastCharge: true));
        Assert.True(state.LastRequest?.HasActiveLease);
        Assert.True(state.LastRequest?.AllowLastCharge);
        Assert.False(state.LastRequest?.RequiresFreeWeave);
        Tick(ref state, frame, target: Boss);
        Assert.Equal(Boss, state.LastRequest?.TargetObjectId);
        Assert.False(state.LastRequest?.RequiresFreeWeave);
        Assert.Equal((byte)0, state.LastRequest?.MinChargesToReserve);
    }

    [Fact]
    public void EmergencyDashCanLeaveAnOccupiedAreaAndLoseMeleeReach()
    {
        var frame = Frame(1, [Member(2, 9f)]);
        var state = MobilitySessionState.CreateDefault();
        Tick(ref state, frame, survival: true, active: [HazardPrimitive.CreateCircle(new(-1f, 0f), 5f, 10f, 11f)]);
        Assert.Equal(2UL, state.LastRequest?.TargetObjectId);
        Assert.True(state.LastRequest?.IsSurvivalMandatory);
        Assert.True(state.LastRequest?.AllowLastCharge);
        Tick(ref state, frame, survival: true, active: [], mandatory: true);
        Assert.Equal(2UL, state.LastRequest?.TargetObjectId);
    }

    [Fact]
    public void StackPersonalDamageDoesNotDisableEmergencyAllySnap()
    {
        var frame = Frame(1, [Member(2, 15f)]);
        var stackSink = new EncounterMechanicSink();
        stackSink.SubmitCombatHint(new CombatHintSpec
        {
            Kind = CombatHintKind.PersonalDamage,
            HintCode = "stack_soak",
            TargetEntityId = 2UL,
            TargetPartyMask = PartyBitMask.All8,
            TriggerAtSec = 13f
        });
        var options = Build(frame, sink: stackSink, required: true);
        Assert.Equal(2, options.Count);
        Assert.Equal(2UL, options[1].TargetEntityId);
        Assert.True(options[1].IsSurvivalOnly);
    }

    [Fact]
    public void MonkThunderclapSharesMeleeUptimeAllyEscapeAndChargeReserve()
    {
        const uint thunderclap = 25762u;
        var frame = Frame(2, [Member(2, 15f)]) with
        {
            Player = new PlayerSnapshot(1, JobId.Monk, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000, InCombat: true),
            ActionStates = new ActionStateSnapshot[]
            {
                new(AEAssist4.Jobs.Monk.MonkActions.Thunderclap.Key, Availability.Available, thunderclap, thunderclap, true, true,
                    30_000, 0, 2, 3, 0, 0, 800, null, 20f, ActionTargetCompatibility.Hostile, true, true)
            }
        };
        var options = Build(frame);
        Assert.Equal(2, options.Count);
        Assert.Equal(thunderclap, options[1].ActionId);
        Assert.Equal(2UL, options[1].TargetEntityId);
        Assert.True(options[1].PreferMeleeUptime);
        Assert.False(options[1].IsSurvivalOnly);
        Assert.True(options[1].TryGetTargetLanding(Vector2.Zero, out var landing));
        Assert.Equal(new Vector2(14.5f, 0f), landing);
    }

    [Fact]
    public void AQueuedDashIsCancelledWhenTheAllyOrAssignmentChanges()
    {
        var frame = Frame(2, [Member(2, 15f)]);
        var spread = new EncounterMechanicSink();
        spread.SubmitCombatHint(new CombatHintSpec
            { Kind = CombatHintKind.PersonalDamage, HintCode = "spread_self", TargetEntityId = 1, TriggerAtSec = 13f });
        Cancel(Frame(2, []));
        Cancel(Frame(2, [Member(2, 15f) with { IsDead = true }]));
        Cancel(Frame(2, [Member(2, 15f) with { IsTargetable = false }]));
        Cancel(Frame(2, [Member(2, 20.1f)]));
        Cancel(Frame(2, [Member(2, 10f)]));
        Cancel(Frame(1, [Member(2, 15f)]));
        Cancel(frame, sink: spread);
        Cancel(frame, knockback: true);
        Cancel(frame, mandatory: true);
        Cancel(frame, active: []);
        Cancel(frame, active: [.. Threat, HazardPrimitive.CreateCircle(new(14.5f, 0f), 1f, 13f, 14f)]);

        void Cancel(CombatFrame changed, EncounterMechanicSink? sink = null, bool knockback = false,
            bool mandatory = false, HazardPrimitive[]? active = null)
        {
            var state = MobilitySessionState.CreateDefault();
            Tick(ref state, frame);
            Assert.True(state.HasActiveMobilitySchedule);
            Assert.True(state.LastRequest?.RequiresFreeWeave);
            Assert.Equal((byte)1, state.LastRequest?.MinChargesToReserve);
            Tick(ref state, changed, active: active, sink: sink, knockback: knockback, mandatory: mandatory);
            Assert.False(state.HasActiveMobilitySchedule);
            Assert.Null(state.LastRequest);
        }
    }

    [Theory]
    [InlineData(JobId.Monk)]
    [InlineData(JobId.Viper)]
    public void DistantPartyStackUsesOneFreeWeaveWithoutGroundHazards(JobId job)
    {
        var frame = Frame(2, [Member(3, 7f), Member(4, 8f), Member(5, 9f), Member(6, 10f),
            Member(7, 11f), Member(8, 12f), Member(2, 19f)], job);
        var objective = StackObjective(frame, PartyStack());
        var options = objective.MobilityOptions;
        Assert.Equal(8, options.Count);
        for (var i = 1; i < 7; i++)
            Assert.True(options[i].IsSurvivalOnly);
        Assert.Equal(2UL, options[7].StackTargetId);
        Assert.False(options[7].PreferMeleeUptime);
        Assert.False(options[7].IsSurvivalOnly);

        var result = SolveStack(objective);
        Assert.Equal(2UL, result.PlannedMobility.StackTargetId);
        Assert.Equal(new Vector2(18.5f, 0f), result.PlannedMobility.LandingPosXZ);
        Assert.False(result.PlannedMobility.IsSurvivalMandatory);
        var state = MobilitySessionState.CreateDefault();
        TickStack(ref state, frame, objective, result);
        Assert.Equal(job == JobId.Viper ? Slither : MonkActions.Thunderclap.CanonicalId, state.LastRequest?.ActionId);
        Assert.Equal(2UL, state.LastRequest?.TargetObjectId);
        Assert.True(state.LastRequest?.RequiresFreeWeave);
        Assert.False(state.LastRequest?.AllowLastCharge);
        Assert.Equal((byte)1, state.LastRequest?.MinChargesToReserve);
    }

    [Theory]
    [InlineData(JobId.Monk)]
    [InlineData(JobId.Viper)]
    public void PartyStackCanUseAnAllyInsideTheCircleWhenTheMarkerIsOutOfRange(JobId job)
    {
        var frame = Frame(2, [Member(2, 20.5f), Member(3, 19.5f)], job) with { CurrentTarget = default };
        var objective = StackObjective(frame, PartyStack(x: 20.5f));
        var result = SolveStack(objective);
        Assert.Equal(2UL, result.PlannedMobility.StackTargetId);
        var state = MobilitySessionState.CreateDefault();
        TickStack(ref state, frame, objective, result);
        Assert.Equal(3UL, state.LastRequest?.TargetObjectId);
        Assert.True(state.LastRequest?.RequiresFreeWeave);
    }

    [Theory]
    [InlineData(JobId.Monk)]
    [InlineData(JobId.Viper)]
    public void PartyStackCannotOverrideAChargeReserveLeaseOrMovementRestriction(JobId job)
    {
        var frame = Frame(2, [Member(2, 19f)], job);
        var action = frame.ActionStates.Span[0].CanonicalId;
        var sink = PartyStack();
        Reject(StackObjective(Frame(1, [Member(2, 19f)], job), sink));
        Reject(StackObjective(frame, sink, MobilityLease.Revoke(action, 1000, 10_000)));
        Reject(StackObjective(frame, sink, MobilityLease.Grant(action, MobilityUsageFlags.ReEngage, 1000, 10_000)));
        Reject(StackObjective(frame, sink, MobilityLease.Grant(action, MobilityUsageFlags.Evade, 1000, 10_000, allowEmergencyOnly: true)));
        Reject(StackObjective(frame, sink, suppressed: true));
        Reject(StackObjective(frame, PartyStack(marked: false)));
        Reject(StackObjective(frame, PartyStack(owner: 1)));
        Reject(StackObjective(frame, sink, active: [HazardPrimitive.CreateCircle(new(9f, 0f), 1f, 10f, 11f)]));
        sink.SubmitCombatHint(new CombatHintSpec
            { Kind = CombatHintKind.PersonalDamage, HintCode = "spread_self", TargetEntityId = 1, TriggerAtSec = 13f });
        Reject(StackObjective(frame, sink));

        static void Reject(CombatObjectiveFrameOutput objective)
        {
            for (var i = 0; i < objective.MobilityOptions.Count; i++)
                Assert.Equal(0UL, objective.MobilityOptions[i].StackTargetId);
            Assert.Equal(0UL, SolveStack(objective).PlannedMobility.StackTargetId);
        }
    }

    [Theory]
    [InlineData(JobId.Monk)]
    [InlineData(JobId.Viper)]
    public void PendingStackCannotUseGenericAllyOptionsWithoutAnEnemyTarget(JobId job)
    {
        var frame = Frame(2, [Member(2, 19f)], job) with { CurrentTarget = default };
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(10f);
        sink.SubmitGoal(new GoalHintSpec
        {
            Kind = GoalHintKind.StackOnAlly, IsMandatory = true, IsPartyStack = true,
            TargetEntityId = 2, TargetPartyMask = PartyBitMask.All8, TargetXZ = new(19f, 0f),
            RadiusYalms = 4.8f, StartSec = 10f, EndSec = 15f
        });

        var lease = MobilityLease.Grant(frame.ActionStates.Span[0].CanonicalId, MobilityUsageFlags.AllySnap, 1000, 10_000);
        foreach (var objective in new[] { StackObjective(frame, sink), StackObjective(frame, sink, lease) })
        {
            Assert.False(SolveStack(objective).PlannedMobility.HasAction);
            for (var i = 0; i < objective.MobilityOptions.Count; i++)
                if (objective.MobilityOptions[i].TargetMode == MobilityEdgeTargetMode.TargetAlly)
                    Assert.True(objective.MobilityOptions[i].IsSurvivalOnly);
        }
    }

    [Theory]
    [InlineData(JobId.Monk)]
    [InlineData(JobId.Viper)]
    public void PendingPartyStackRechecksOwnerLandingAndDeadline(JobId job)
    {
        var frame = Frame(2, [Member(2, 19f)], job);
        var sink = PartyStack();
        var objective = StackObjective(frame, sink);
        var result = SolveStack(objective);
        var expiring = MobilitySessionState.CreateDefault();
        TickStack(ref expiring, frame, objective with { GoalDeadlineSec = 11.25f }, result);
        var request = Assert.IsType<MobilityScheduleRequest>(expiring.LastRequest);
        Assert.InRange(request.DeadlineMs, 10_449L, 10_450L);
        Assert.InRange(request.PonrMs, request.EarliestMs, request.DeadlineMs);
        var switched = Frame(2, [Member(2, 19f), Member(3, 20.5f)], job);
        Cancel(switched, StackObjective(switched, PartyStack(owner: 3, x: 20.5f)));
        var lastCharge = Frame(1, [Member(2, 19f)], job);
        Cancel(lastCharge, StackObjective(lastCharge, sink));
        Cancel(Frame(2, [Member(2, 13f)], job), objective);
        Cancel(Frame(2, [Member(2, 19f) with { IsDead = true }], job), objective);
        Cancel(frame, objective with { GoalDeadlineSec = 10.7f });
        Cancel(frame, objective with { HasActiveUnexemptLocalKnockback = true });
        Cancel(frame, objective with { ChoreographyBranchMask = 1 });
        Cancel(frame, objective with { FacingPreLockActive = true });
        Cancel(frame, objective with { HasRecentMobilityAction = true });
        Cancel(frame, objective, player: new(17f, 0f));
        Cancel(frame, objective, active: [HazardPrimitive.CreateCircle(new(9f, 0f), 1f, 10f, 11f)]);
        Cancel(frame, objective, gate: new GuardGateOutput { ManualOverrideActive = true });

        void Cancel(CombatFrame updated, CombatObjectiveFrameOutput latest, Vector2 player = default,
            HazardPrimitive[]? active = null, GuardGateOutput gate = default)
        {
            var state = MobilitySessionState.CreateDefault();
            TickStack(ref state, frame, objective, result);
            Assert.True(state.HasActiveMobilitySchedule);
            TickStack(ref state, updated, latest, result, player, active, gate);
            Assert.False(state.HasActiveMobilitySchedule);
            Assert.Null(state.LastRequest);
        }
    }

    private static EncounterMechanicSink PartyStack(ulong owner = 2, float x = 19f, bool marked = true)
    {
        var sink = new EncounterMechanicSink();
        var stack = new GoalHintSpec
        {
            Kind = GoalHintKind.StackOnAlly, IsMandatory = true, IsPartyStack = marked,
            TargetEntityId = owner, TargetPartyMask = PartyBitMask.All8, TargetXZ = new(x, 0f),
            RadiusYalms = 4.8f, StartSec = 9.5f, EndSec = 15f
        };
        sink.BeginFrame(stack.StartSec);
        sink.SubmitGoal(in stack);
        sink.BeginFrame(10f);
        sink.SubmitGoal(in stack);
        return sink;
    }

    private static CombatObjectiveFrameOutput StackObjective(CombatFrame frame, EncounterMechanicSink sink,
        MobilityLease lease = default, bool suppressed = false, HazardPrimitive[]? active = null)
    {
        var combat = frame.CurrentTarget.ObjectId == Boss ? Melee : CombatValueField.None;
        var goal = sink.Goal;
        var constraints = HardConstraintBuffer.FromGoal(in goal, HardConstraintPriority.Critical, 1u);
        return new CombatObjectiveFrameOutput
        {
            EffectiveGoal = goal, HardConstraints = constraints, EffectiveCombatValue = combat,
            GoalIsMandatory = sink.GoalIsMandatory, GoalDeadlineSec = sink.GoalDeadlineSec,
            HasActiveMobilityLease = lease.IsActive, ActiveMobilityLease = lease,
            MobilityOptions = CombatObjectiveBuilder.BuildMobilityOptions(in frame, Vector2.Zero, in Domain, active ?? [],
                10f, 0.1f, MobilityExecutionPolicy.Conservative, true, in lease, null, sink: sink, combatValue: combat,
                snapshotCushionSec: 0.45f, hasRequiredPosition: true, effectiveGoal: goal, goalIsMandatory: sink.GoalIsMandatory,
                hardConstraints: constraints, suppressPartyStack: suppressed)
        };
    }

    private static SolverResult SolveStack(CombatObjectiveFrameOutput objective) =>
        new HybridAvoidanceSolver().Solve(new SolverWorkspace(), in Domain, [], objective.HardConstraints,
            objective.EffectiveCombatValue, SolverPlayerState.Standing(Vector2.Zero), 10f, SolverConfig.Default, [], objective.MobilityOptions);

    private static void TickStack(ref MobilitySessionState state, CombatFrame frame, CombatObjectiveFrameOutput objective,
        SolverResult result, Vector2 player = default, HazardPrimitive[]? active = null, GuardGateOutput gate = default)
    {
        var perception = new PerceptionFrameSnapshot { NowMs = 10_000L, NowSec = 10f, PlayerXZ = player };
        float? facing = null;
        MobilityFsmSystem.Process(ref state, in frame, in perception, in objective, in result, in Domain, active ?? [], [], [],
            LatencyBudgetModel.Default, in gate, new MechanicsSettings { MobilityPolicy = MobilityExecutionPolicy.Conservative },
            controlMove: true, isCombatStopped: false, sinkSuppressActions: false, actuationCoordinator: null, combatScheduler: null,
            ref facing, out _, out _);
    }

    private static MobilityOptionBuffer Build(CombatFrame frame, HazardPrimitive[]? active = null, EncounterMechanicSink? sink = null,
        MobilityLease lease = default, HazardPrimitive[]? raw = null, AllyKinematicsTracker? tracker = null, bool required = false) =>
        CombatObjectiveBuilder.BuildMobilityOptions(in frame, Vector2.Zero, in Domain, active ?? Threat, 10f, 0.1f,
            MobilityExecutionPolicy.Conservative, true, in lease, null, tracker, sink, in Melee, raw, 0.45f, required);

    private static void Tick(ref MobilitySessionState state, CombatFrame frame, ulong target = 2, bool survival = false,
        MobilityLease lease = default, HazardPrimitive[]? active = null, EncounterMechanicSink? sink = null,
        bool knockback = false, bool mandatory = false)
    {
        var perception = new PerceptionFrameSnapshot { NowMs = 10_000L, NowSec = 10f, PlayerXZ = Vector2.Zero };
        var objective = new CombatObjectiveFrameOutput
        {
            EffectiveCombatValue = Melee, HasValidTarget = true,
            GoalIsMandatory = mandatory, HasActiveUnexemptLocalKnockback = knockback,
            HasActiveMobilityLease = lease.IsActive, ActiveMobilityLease = lease,
            MobilityOptions = Build(frame, active, sink, lease, required: mandatory || knockback)
        };
        var planned = new PlannedMobilityAction
        {
            HasAction = true, ActionId = Slither, TargetEntityId = target, IsSurvivalMandatory = survival,
            EdgeKind = target == Boss ? PlannedMobilityEdgeKind.ReEngage : PlannedMobilityEdgeKind.Evade,
            LandingPosXZ = new(14.5f, 0f), ExecuteAtSec = 10f
        };
        var result = new SolverResult { PlanNeedsMove = true, PlannedMobility = planned };
        float? facing = null;
        MobilityFsmSystem.Process(ref state, in frame, in perception, in objective, in result, in Domain, active ?? Threat, [], [],
            LatencyBudgetModel.Default, default, new MechanicsSettings { MobilityPolicy = MobilityExecutionPolicy.Conservative },
            controlMove: true, isCombatStopped: false, sinkSuppressActions: false, actuationCoordinator: null, combatScheduler: null,
            ref facing, out _, out _);
    }

    private static PartyMemberSnapshot Member(byte id, float x, float z = 0f) =>
        new(id, id, JobId.Sage, 100, 10_000, 10_000, 10_000, 10_000, false)
            { IsTargetable = true, PositionYalms = new(x, 0f, z) };

    private static CombatFrame Frame(byte charges, PartyMemberSnapshot[] party, JobId job = JobId.Viper) => new()
    {
        Header = new CombatFrameHeader(10_000L, 100u, 1UL),
        Player = new PlayerSnapshot(1, job, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000, InCombat: true),
        Party = party,
        CurrentTarget = new CurrentTargetSnapshot(Boss),
        Entities = new EntitySnapshot[]
        {
            new(Boss, 1001, CombatEntityCategory.Hostile, new Vector3(16f, 0f, 0f), 2f, 0f,
                false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, 1)
        },
        ActionStates = new ActionStateSnapshot[] { Dash(job == JobId.Monk ? MonkActions.Thunderclap : ViperActions.Slither, charges) }
    };

    private static ActionStateSnapshot Dash(ActionCatalogEntry action, byte charges) =>
        new(action.Key, Availability.Available, action.CanonicalId, action.CanonicalId, true, true,
            30_000, 0, charges, 3, 0, 0, 800, null, 20f, action.TargetCompatibility, true, true);
}
