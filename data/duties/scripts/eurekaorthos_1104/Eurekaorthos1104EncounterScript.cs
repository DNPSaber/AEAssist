using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Eurekaorthos1104;

/// <summary>
/// Generated from BossModReborn CFC 902 for duty 'eurekaorthos_1104' (Territory 1104).
/// </summary>
public sealed class Eurekaorthos1104EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "eurekaorthos_1104";
    public const uint MapTerritoryId = 1104u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Eurekaorthos1104EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-600f, -300f), 20f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Endwalker/DeepDungeon/EurekaOrthos/DD60ServomechanicalMinotaur16.cs
        ActivatePersistentComponent(new OctupleSwipeComponent(this));
        ActivatePersistentComponent(new DisorientingGroanComponent(this));
        ActivatePersistentComponent(new ShockComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 31875u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 32795u, HazardShape.Cone, 40f, MathF.PI * 0.25f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
    }

    private sealed class OctupleSwipeComponent : EncounterComponent
    {
        private const uint AidTelegraph = 31867u;
        private const uint AidSwipe1 = 31868u;
        private const uint AidSwipe2 = 31869u;
        private const uint AidSwipe3 = 31870u;
        private const uint AidSwipe4 = 31871u;
        private const uint AidOctupleSwipe = 31872u;
        private const float ConeRadius = 40f;
        private const float ConeHalfAngleRad = MathF.PI * 0.25f;
        private const int MaxEntries = 12;

        private struct SwipeEntry
        {
            public uint HazardId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly SwipeEntry[] _entries = new SwipeEntry[MaxEntries];
        private int _count;
        private uint _nextSeq = 1u;

        public OctupleSwipeComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidTelegraph);
            sink.RegisterOwnedActionId(AidSwipe1);
            sink.RegisterOwnedActionId(AidSwipe2);
            sink.RegisterOwnedActionId(AidSwipe3);
            sink.RegisterOwnedActionId(AidSwipe4);
            sink.RegisterOwnedActionId(AidOctupleSwipe);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidTelegraph || _count >= MaxEntries)
                return;

            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1f;
            var endSec = _count == 0 ? castEnd + 8.7f : _entries[0].EndSec + (_count * 2f);
            _entries[_count++] = new SwipeEntry
            {
                HazardId = AidOctupleSwipe ^ (_nextSeq++ * 2654435761u),
                OriginXZ = origin,
                FacingRad = cast.RotationRad,
                StartSec = nowSec,
                EndSec = endSec
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_count == 0)
                return;

            switch (cast.ActionId)
            {
                case AidSwipe1:
                case AidSwipe2:
                case AidSwipe3:
                case AidSwipe4:
                case AidOctupleSwipe:
                    RemoveAt(0);
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 1.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var max = _count > 2 ? 2 : _count;
            for (var i = 0; i < max; i++)
            {
                ref readonly var e = ref _entries[i];
                var weight = i == 0 && _count > 1 ? 2.5f : 1f;
                sink.SubmitHazard(HazardSpec.Cone(e.OriginXZ, e.FacingRad, ConeRadius, ConeHalfAngleRad, e.StartSec, e.EndSec, id: e.HazardId, actionId: AidOctupleSwipe, dangerWeight: weight));
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_entries, index + 1, _entries, index, remaining);
            _entries[--_count] = default;
        }
    }

    private sealed class DisorientingGroanComponent : EncounterComponent
    {
        private const uint AidDisorientingGroan = 31876u;
        private const float KnockbackDistance = 15f;

        private bool _active;
        private Vector2 _originXZ;
        private float _startSec;
        private float _endSec;

        public DisorientingGroanComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidDisorientingGroan);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidDisorientingGroan)
                return;

            _active = true;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _startSec = nowSec;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidDisorientingGroan)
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
                TargetXZ = _originXZ,
                RadiusYalms = 5f,
                Weight = 6f,
                StartSec = _startSec,
                EndSec = _endSec,
                DeadbandYalms = 1f,
                IsMandatory = false
            });
        }
    }

    private sealed class ShockComponent : EncounterComponent
    {
        private const uint OidBallOfLevin = 0x3DA2u;
        private const uint AidShock = 31874u;
        private const float Radius = 5f;
        private const int MaxEntries = 24;

        private struct OrbEntry
        {
            public uint HazardId;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly OrbEntry[] _entries = new OrbEntry[MaxEntries];
        private int _count;

        public ShockComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidShock);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != OidBallOfLevin || _count >= MaxEntries)
                return;

            var pos = new Vector2(MathF.Round(actor.PosXZ.X * 2f) * 0.5f, MathF.Round(actor.PosXZ.Y * 2f) * 0.5f);
            _entries[_count++] = new OrbEntry
            {
                HazardId = AidShock ^ unchecked((uint)actor.EntityId),
                OriginXZ = pos,
                StartSec = nowSec,
                EndSec = nowSec + 13f
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidShock)
                Reset();
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 0.5f)
                {
                    var remaining = _count - i - 1;
                    if (remaining > 0)
                        Array.Copy(_entries, i + 1, _entries, i, remaining);
                    _entries[--_count] = default;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                sink.SubmitHazard(HazardSpec.Circle(e.OriginXZ, Radius, e.StartSec, e.EndSec, id: e.HazardId, actionId: AidShock));
            }
        }
    }
}
