using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests.Ecs;

/// <summary>
/// EcsEncounterModule / MechPipeline 与旧版 EncounterModule / SimpleAoeComponent / StayMoveComponent 的运行期语义一致性回归测试。
/// </summary>
public sealed class EcsRuntimeParityTests
{
    private static readonly Vector2 Center = new(100f, 100f);

    [Theory]
    [InlineData(HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, false)]
    [InlineData(HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, false)]
    [InlineData(HazardShape.Donut, 20f, 6f, 0f, AoeOriginSource.SourceActor, false)]
    [InlineData(HazardShape.Cone, 30f, 1.0472f, 0f, AoeOriginSource.SourceActor, false)]
    [InlineData(HazardShape.DonutSector, 20f, 8f, 1.5708f, AoeOriginSource.CastLocation, false)]
    [InlineData(HazardShape.Rect, 40f, 4f, 5f, AoeOriginSource.SourceActor, false)]
    [InlineData(HazardShape.Cross, 25f, 3f, 0f, AoeOriginSource.CastLocation, false)]
    [InlineData(HazardShape.Capsule, 5f, 0f, 0f, AoeOriginSource.SourceActor, false)]
    [InlineData(HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.SourceActor, true)]
    [InlineData(HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.TargetActor, false)]
    public void SimpleAoe_AllShapesAndOrigins_MatchesLegacySimpleAoeComponent(
        HazardShape shape,
        float param1,
        float param2,
        float param3,
        AoeOriginSource origin,
        bool isCharge)
    {
        const uint aid = 42001u;
        var legacy = new LegacySimpleAoeModule(aid, shape, param1, param2, param3, origin, isCharge);
        var ecs = new EcsSimpleAoeModule(aid, shape, param1, param2, param3, origin, isCharge);

        var caster = new EncounterActor
        {
            EntityId = 100UL,
            DataId = 0x1001u,
            PositionYalms = new Vector3(92f, 0f, 104f),
            FacingRad = 0.75f,
            CurrentHp = 1000u,
            MaxHp = 1000u,
            IsHostile = true,
            IsTargetable = true
        };
        var target = new EncounterActor
        {
            EntityId = 200UL,
            DataId = 0u,
            PositionYalms = new Vector3(111f, 0f, 97f),
            CurrentHp = 1000u,
            MaxHp = 1000u,
            IsTargetable = true
        };
        var cast = new ActorCastInfo
        {
            ActionId = aid,
            TargetEntityId = target.EntityId,
            LocationXZ = new Vector2(106f, 118f),
            HasLocation = true,
            RotationRad = 0.75f,
            EndSec = 6.0f
        };

        var worldActors = new[] { caster, target };
        var legacyView = new EncounterWorldView
        {
            NowSec = 1.0f,
            Player = target,
            PlayerSlot = 0,
            Actors = worldActors,
            RunState = legacy.RunState
        };
        var ecsView = new EncounterWorldView
        {
            NowSec = 1.0f,
            Player = target,
            PlayerSlot = 0,
            Actors = worldActors,
            RunState = ecs.RunState
        };

        legacy.DispatchCastStarted(in caster, in cast, 1.0f);
        ecs.DispatchCastStarted(in caster, in cast, 1.0f);
        legacy.Update(in legacyView);
        ecs.Update(in ecsView);

        var legacySink = new RecordingSink();
        var ecsSink = new RecordingSink();
        legacy.Emit(in legacyView, legacySink);
        ecs.Emit(in ecsView, ecsSink);

        var lh = Assert.Single(legacySink.Hazards);
        var eh = Assert.Single(ecsSink.Hazards);

        Assert.Equal(lh.ActionId, eh.ActionId);
        Assert.Equal(lh.Shape, eh.Shape);
        if (eh.Shape is HazardShape.Cone or HazardShape.DonutSector or HazardShape.Rect or HazardShape.Cross)
            Assert.Equal(lh.FacingRad, eh.FacingRad, precision: 3);
        Assert.Equal(lh.Param1, eh.Param1, precision: 3);
        Assert.Equal(lh.Param2, eh.Param2, precision: 3);
        Assert.Equal(lh.Param3, eh.Param3, precision: 3);
        Assert.Equal(lh.StartSec, eh.StartSec, precision: 3);
        Assert.Equal(lh.EndSec, eh.EndSec, precision: 3);
        Assert.Equal(lh.DangerWeight, eh.DangerWeight, precision: 3);
        Assert.Equal(lh.OwnerEntityId, eh.OwnerEntityId);
        Assert.Equal(PartyBitMask.All8, eh.TargetPartyMask);
        if (origin == AoeOriginSource.TargetActor)
        {
            // TargetActor resolves directly from the target actor's live position in ECS.
            Assert.Equal(target.PosXZ, eh.OriginXZ);
        }
        else
        {
            Assert.Equal(lh.OriginXZ, eh.OriginXZ);
        }
        if (isCharge)
            Assert.Equal(cast.LocationXZ, eh.SecondaryXZ);
    }

    [Fact]
    public void SimpleAoe_SourceActorMissingFromWorldActors_UsesCasterPosNotOriginZero()
    {
        const uint aid = 42002u;
        var ecs = new EcsSimpleAoeModule(aid, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, false);
        var casterPos = new Vector3(105f, 0f, 93f);
        var caster = new EncounterActor
        {
            EntityId = 999UL,
            DataId = 0x2002u,
            PositionYalms = casterPos,
            FacingRad = 1.2f,
            CurrentHp = 100u,
            MaxHp = 100u,
            IsHostile = true
        };

        // Case 1: HasLocation = false, caster not present in world.Actors.
        ecs.DispatchCastStarted(in caster, new ActorCastInfo
        {
            ActionId = aid,
            HasLocation = false,
            RotationRad = 1.2f,
            EndSec = 5.0f
        }, 1.0f);

        var view = new EncounterWorldView
        {
            NowSec = 1.0f,
            Player = new EncounterActor { EntityId = 1UL, PositionYalms = new Vector3(Center.X, 0f, Center.Y) },
            Actors = [],
            RunState = ecs.RunState
        };
        ecs.Update(in view);
        var sink1 = new RecordingSink();
        ecs.Emit(in view, sink1);
        var h1 = Assert.Single(sink1.Hazards);
        Assert.Equal(new Vector2(105f, 93f), h1.OriginXZ);

        // Case 2: HasLocation = true at a different location, caster still missing from world.Actors.
        ecs.ResetRun();
        ecs.DispatchCastStarted(in caster, new ActorCastInfo
        {
            ActionId = aid,
            LocationXZ = new Vector2(140f, 140f),
            HasLocation = true,
            RotationRad = 1.2f,
            EndSec = 5.0f
        }, 1.0f);
        ecs.Update(in view);
        var sink2 = new RecordingSink();
        ecs.Emit(in view, sink2);
        var h2 = Assert.Single(sink2.Hazards);
        Assert.Equal(new Vector2(105f, 93f), h2.OriginXZ);
    }

    [Fact]
    public void SimpleAoe_BoundToCast_ExtendsWhileStillCastingAndHonorsGraceWindow()
    {
        const uint aid = 42003u;
        var ecs = new EcsSimpleAoeModule(aid, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, false, defaultDurationSec: 4.0f);
        var caster = new EncounterActor
        {
            EntityId = 500UL,
            DataId = 0x3003u,
            PositionYalms = new Vector3(Center.X, 0f, Center.Y),
            CurrentHp = 1000u,
            MaxHp = 1000u,
            IsHostile = true,
            IsCasting = true,
            CastActionId = aid,
            CastRemainingSec = 4.0f
        };

        // EndSec == 0 uses defaultDurationSec (4.0f).
        ecs.DispatchCastStarted(in caster, new ActorCastInfo { ActionId = aid, HasLocation = false, EndSec = 0f }, 1.0f);
        StepAndEmit(ecs, 1.0f, [caster], out var s1);
        Assert.Single(s1.Hazards);
        Assert.Equal(5.0f, s1.Hazards[0].EndSec, precision: 3);

        // Within 0.15s grace window after EndSec with caster no longer casting -> still present.
        var stoppedCaster = caster with { IsCasting = false, CastActionId = 0u, CastRemainingSec = 0f };
        StepAndEmit(ecs, 5.05f, [stoppedCaster], out var s2);
        Assert.Single(s2.Hazards);

        // Live casting extends EndSec past defaultDurationSec.
        var extendedCaster = caster with { IsCasting = true, CastActionId = aid, CastRemainingSec = 3.0f };
        StepAndEmit(ecs, 5.10f, [extendedCaster], out var s3);
        Assert.Single(s3.Hazards);
        Assert.Equal(8.10f, s3.Hazards[0].EndSec, precision: 3);
        Assert.Equal(7.75f, s3.Hazards[0].StartSec, precision: 3);

        // Once casting stops and grace window passes, hazard is cleanly garbage-collected.
        StepAndEmit(ecs, 8.30f, [stoppedCaster], out var s4);
        Assert.Empty(s4.Hazards);
    }

    [Theory]
    [InlineData(9101u, StatusFactPolarity.Pyretic, KinematicsKind.Pyretic)]
    [InlineData(9102u, StatusFactPolarity.NoMovement, KinematicsKind.Acceleration)]
    [InlineData(9103u, StatusFactPolarity.Freezing, KinematicsKind.Freezing)]
    public void StayMoveStatus_PreservesRealRemainingSecAndAutoExpires(uint statusId, StatusFactPolarity polarity, KinematicsKind expectedKind)
    {
        var ecs = new EcsStayMoveModule(statusId, polarity);
        var player = new EncounterActor
        {
            EntityId = 10UL,
            PositionYalms = new Vector3(Center.X, 0f, Center.Y),
            CurrentHp = 1000u,
            MaxHp = 1000u
        };

        // Finite duration status preserves real RemainingSec and auto-expires without StatusLose.
        ecs.DispatchStatusGain(in player, new ActorStatusEvent { StatusId = statusId, RemainingSec = 6.0f }, 2.0f);
        StepAndEmit(ecs, 2.0f, [player], out var s1);
        var k1 = Assert.Single(s1.Kinematics);
        Assert.Equal(expectedKind, k1.Kind);
        Assert.Equal(2.0f, k1.StartSec, precision: 3);
        Assert.Equal(8.0f, k1.EndSec, precision: 3);

        // Still active at EndSec + 0.05s (within 0.1s grace window) and keeps original EndSec.
        StepAndEmit(ecs, 8.05f, [player], out var s2);
        Assert.Single(s2.Kinematics);
        Assert.Equal(8.0f, s2.Kinematics[0].EndSec, precision: 3);

        // Auto-expired after EndSec + 0.15s.
        StepAndEmit(ecs, 8.20f, [player], out var s3);
        Assert.Empty(s3.Kinematics);

        // Permanent status (RemainingSec == 0f) stays active until StatusLose.
        ecs.DispatchStatusGain(in player, new ActorStatusEvent { StatusId = statusId, RemainingSec = 0f }, 10.0f);
        StepAndEmit(ecs, 10.0f, [player], out var s4);
        Assert.Single(s4.Kinematics);

        StepAndEmit(ecs, 100.0f, [player], out var s5);
        Assert.Single(s5.Kinematics);

        ecs.DispatchStatusLose(in player, new ActorStatusEvent { StatusId = statusId }, 101.0f);
        StepAndEmit(ecs, 101.0f, [player], out var s6);
        Assert.Empty(s6.Kinematics);
    }

    [Fact]
    public void EcsEncounterModule_EventBurstOver64_DoesNotDropCastOrMapEffect()
    {
        var ecs = new EcsBurstModule();
        var dummy = new EncounterActor { EntityId = 1UL, DataId = 1u };
        for (var i = 0; i < 100; i++)
            ecs.DispatchActorCreated(dummy with { EntityId = (ulong)(1000 + i) }, 1.0f);

        var boss = new EncounterActor
        {
            EntityId = 50UL,
            DataId = 0x5000u,
            PositionYalms = new Vector3(Center.X, 0f, Center.Y),
            CurrentHp = 1000u,
            MaxHp = 1000u,
            IsHostile = true
        };
        ecs.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 42099u, LocationXZ = Center, HasLocation = true, EndSec = 6.0f }, 1.0f);
        ecs.DispatchMapEffect(new MapEffectEvent { Index = 0x18, State = 0x00020001u, ObservedAtSec = 1.0f });

        StepAndEmit(ecs, 1.0f, [boss], out var sink);
        Assert.Contains(sink.Hazards, h => h.ActionId == 42099u);
        Assert.Equal(ArenaShape.Circle, ecs.CurrentBounds.Shape);
        Assert.Equal(9f, ecs.CurrentBounds.HalfWidthOrRadius);
    }

    private static void StepAndEmit(EncounterModule module, float nowSec, EncounterActor[] actors, out RecordingSink sink)
    {
        var player = actors.Length > 0 ? actors[0] : new EncounterActor { EntityId = 10UL, PositionYalms = new Vector3(Center.X, 0f, Center.Y) };
        var view = new EncounterWorldView
        {
            NowSec = nowSec,
            Player = player,
            PlayerSlot = 0,
            Actors = actors,
            RunState = module.RunState
        };
        module.Update(in view);
        sink = new RecordingSink();
        module.Emit(in view, sink);
    }

    private sealed class LegacySimpleAoeModule : EncounterModule
    {
        public LegacySimpleAoeModule(uint aid, HazardShape shape, float p1, float p2, float p3, AoeOriginSource origin, bool isCharge)
            : base(ArenaBoundsSpec.Circle(Center, 40f))
        {
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, aid, shape, p1, p2, p3, originSource: origin, isChargeRect: isCharge, defaultDurationSec: 4.0f));
        }
    }

    private sealed class EcsSimpleAoeModule : EcsEncounterModule
    {
        private readonly uint _aid;
        private readonly HazardShape _shape;
        private readonly float _p1;
        private readonly float _p2;
        private readonly float _p3;
        private readonly AoeOriginSource _origin;
        private readonly bool _isCharge;
        private readonly float _defaultDurationSec;

        public EcsSimpleAoeModule(
            uint aid,
            HazardShape shape,
            float p1,
            float p2,
            float p3,
            AoeOriginSource origin,
            bool isCharge,
            float defaultDurationSec = 4.0f)
            : base(ArenaBoundsSpec.Circle(Center, 40f))
        {
            _aid = aid;
            _shape = shape;
            _p1 = p1;
            _p2 = p2;
            _p3 = p3;
            _origin = origin;
            _isCharge = isCharge;
            _defaultDurationSec = defaultDurationSec;
            Rebuild();
        }

        public override string DutyKey => "ecs_parity_aoe";
        public override uint TerritoryId => 9991u;

        // Note: constructor runs BuildBlueprint before readonly fields are assigned; keep an inner helper pattern.
        protected override void BuildBlueprint(DutyEcsBuilder builder) { }

        private void Rebuild()
        {
            // Re-run via subclass constructor trick is avoided by replacing with a clean factory; see EcsSimpleAoeBridge below.
            var field = typeof(EcsEncounterModule).GetField("_blueprint", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            var pipeField = typeof(EcsEncounterModule).GetField("_ecsPipeline", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            var bp = DutyEcsBuilder.Create("ecs_parity_aoe", 9991u)
                .BaseArena(ArenaBoundsSpec.Circle(Center, 40f))
                .SimpleAoe(_aid, _shape, _p1, _p2, _p3, _origin, _isCharge, _defaultDurationSec)
                .Build();
            field.SetValue(this, bp);
            pipeField.SetValue(this, new MechPipeline(bp));
            ResetRun();
        }
    }

    private sealed class EcsStayMoveModule : EcsEncounterModule
    {
        public EcsStayMoveModule(uint statusId, StatusFactPolarity polarity)
            : base(ArenaBoundsSpec.Circle(Center, 20f))
        {
            var bp = DutyEcsBuilder.Create("ecs_parity_staymove", 9992u)
                .BaseArena(ArenaBoundsSpec.Circle(Center, 20f))
                .StayMoveStatus(statusId, polarity)
                .Build();
            typeof(EcsEncounterModule).GetField("_blueprint", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(this, bp);
            typeof(EcsEncounterModule).GetField("_ecsPipeline", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(this, new MechPipeline(bp));
            ResetRun();
        }

        public override string DutyKey => "ecs_parity_staymove";
        public override uint TerritoryId => 9992u;
        protected override void BuildBlueprint(DutyEcsBuilder builder) { }
    }

    private sealed class EcsBurstModule : EcsEncounterModule
    {
        public EcsBurstModule() : base(ArenaBoundsSpec.Rect(Center, 20f, 20f)) { }
        public override string DutyKey => "ecs_parity_burst";
        public override uint TerritoryId => 9993u;

        protected override void BuildBlueprint(DutyEcsBuilder builder)
        {
            builder
                .SimpleAoe(42099u, HazardShape.Circle, 6f, origin: AoeOriginSource.CastLocation, defaultDurationSec: 5f)
                .MapEffect(0x18, 0x00020001u, 10)
                .On(MechEventKind.MapEffect, 10).SetArenaModifier(1, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(Center, 9f));
        }
    }

    private sealed class RecordingSink : IMechanicSink
    {
        public List<HazardSpec> Hazards { get; } = [];
        public List<KinematicsSpec> Kinematics { get; } = [];
        public ArenaBoundsSpec Bounds { get; private set; }

        public void SubmitHazard(in HazardSpec hazard) => Hazards.Add(hazard);
        public void SetArenaBounds(in ArenaBoundsSpec bounds) => Bounds = bounds;
        public void SubmitGoal(in GoalHintSpec goal) { }
        public void SubmitSlotAssignment(in SlotAssignmentSpec assignment) { }
        public void SubmitCoupledBand(in CoupledBandSpec band) { }
        public void SubmitTemporalAnchor(in TemporalAnchorSpec anchor) { }
        public void SubmitCloneProjection(in CloneProjectionSpec clone) { }
        public void SubmitDebuffWave(in DebuffWaveSpec wave) { }
        public void SubmitTrailingWave(in TrailingWaveSpec wave) { }
        public void SubmitKinematicsOverride(in KinematicsSpec kinematics) => Kinematics.Add(kinematics);
        public void SubmitSprintWindow(in SprintWindowSpec sprintWindow) { }
        public void SubmitPriorityTarget(in PriorityTargetSpec priorityTarget) { }
        public void SubmitRadarMarker(in RadarMarkerSpec marker) { }
        public void SubmitCombatHint(in CombatHintSpec hint) { }
        public void SetBranchState(byte activeBranchMask, bool hasResolvedBranch, byte resolvedBranchId) { }
    }
}
