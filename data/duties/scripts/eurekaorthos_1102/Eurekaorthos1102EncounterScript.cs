using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Eurekaorthos1102;

/// <summary>
/// Generated from BossModReborn CFC 900 for duty 'eurekaorthos_1102' (Territory 1102).
/// </summary>
public sealed class Eurekaorthos1102EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "eurekaorthos_1102";
    public const uint MapTerritoryId = 1102u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Eurekaorthos1102EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-600f, -300f), 20f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Endwalker/DeepDungeon/EurekaOrthos/DD40TwintaniasClone.cs
        ActivatePersistentComponent(new TwisterComponent(this, 31468u, radiusYalms: 1.5f));
        ActivatePersistentComponent(new TwisterComponent(this, 31471u, radiusYalms: 1.5f));
        ActivatePersistentComponent(new TwistersHintComponent(this));
        ActivatePersistentComponent(new TwistingDiveComponent(this));
        ActivatePersistentComponent(new TurbineKnockbackComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 31466u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 15646u, dropActionId: 31463u));
    }

    private sealed class TwistersHintComponent : EncounterComponent
    {
        private const uint AidTwisterVisual = 31468u;
        private const uint AidTwistingDive = 31471u;

        private bool _active;
        private uint _actionId;
        private ulong _sourceId;
        private float _endSec;

        public TwistersHintComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _actionId = 0u;
            _sourceId = 0UL;
            _endSec = 0f;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidTwisterVisual or AidTwistingDive)
            {
                _active = true;
                _actionId = cast.ActionId;
                _sourceId = caster.EntityId;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_active && cast.ActionId == _actionId)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.25f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Mitigation,
                SourceEntityId = _sourceId,
                ActionOrStatusId = _actionId,
                TriggerAtSec = _endSec,
                Severity = 3,
                HintCode = "twisters_move"
            });
        }
    }

    private sealed class TwistingDiveComponent : EncounterComponent
    {
        private const uint OidBoss = 0x3D1Du;
        private const uint AidTwistingDive = 31471u;
        private const ushort TimelinePrepare = 0x1E3A;
        private const ushort TimelineStart = 0x1E43;
        private const float RectLength = 50f;
        private const float RectHalfWidth = 7.5f;

        private bool _preparing;
        private bool _active;
        private Vector2 _originXZ;
        private float _facingRad;
        private float _startSec;
        private float _endSec;

        public TwistingDiveComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _preparing = false;
            _active = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidTwistingDive);
        }

        public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
        {
            if (actor.DataId != OidBoss)
                return;

            if (timelineId == TimelinePrepare)
            {
                _preparing = true;
            }
            else if (_preparing && timelineId == TimelineStart)
            {
                _active = true;
                _originXZ = actor.PosXZ;
                _facingRad = actor.FacingRad;
                _startSec = nowSec;
                _endSec = nowSec + 6.9f;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidTwistingDive)
            {
                _active = false;
                _preparing = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.5f)
            {
                _active = false;
                _preparing = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            sink.SubmitHazard(HazardSpec.Rect(_originXZ, _facingRad, RectLength, RectHalfWidth, _startSec, _endSec, id: AidTwistingDive, actionId: AidTwistingDive));
        }
    }

    private sealed class TurbineKnockbackComponent : EncounterComponent
    {
        private const uint AidTurbine = 31467u;
        private const uint OidBitingWind = 0x3D1Eu;
        private const float KnockbackDistance = 15f;
        private const float ConeHalfAngleRad = 20f * MathF.PI / 180f;
        private static readonly Vector2 ArenaCenter = new(-600f, -300f);

        private bool _active;
        private Vector2 _originXZ;
        private float _startSec;
        private float _endSec;

        public TurbineKnockbackComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidTurbine);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidTurbine)
                return;

            _active = true;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _startSec = nowSec;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidTurbine)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.1f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = _originXZ,
                DistanceYalms = KnockbackDistance,
                StartSec = _startSec,
                EndSec = _endSec,
                IsRadial = true,
                ImmuneCanNegate = true,
                TargetPartyMask = PartyBitMask.All8
            });

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = ArenaCenter,
                RadiusYalms = 5f,
                Weight = 6f,
                StartSec = _startSec,
                EndSec = _endSec,
                DeadbandYalms = 1f,
                IsMandatory = false
            });

            // Steer away from lanes leading into active BitingWind voidzones.
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.DataId != OidBitingWind || actor.EventState == 7)
                    continue;

                var facing = MechanicsMath.FacingBetween(ArenaCenter, actor.PosXZ);
                var hazardId = AidTurbine ^ unchecked((uint)actor.EntityId);
                sink.SubmitHazard(HazardSpec.Cone(ArenaCenter, facing, 20f, ConeHalfAngleRad, _startSec, _endSec, id: hazardId, dangerWeight: 2f, actionId: AidTurbine));
            }
        }
    }
}
