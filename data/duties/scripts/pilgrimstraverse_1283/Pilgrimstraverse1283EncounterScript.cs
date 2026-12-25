using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Pilgrimstraverse1283;

/// <summary>
/// Generated from BossModReborn CFC 1034 for duty 'pilgrimstraverse_1283' (Territory 1283).
/// </summary>
public sealed class Pilgrimstraverse1283EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "pilgrimstraverse_1283";
    public const uint MapTerritoryId = 1283u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Pilgrimstraverse1283EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-300f, -300f), 20f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Dawntrail/DeepDungeon/PilgrimsTraverse/DD30ForgivenTreachery.cs
        // Outer arena bounds cover the donut ring plus N/S/E/W lobes around (-300, -300).
        ActivatePersistentComponent(new BrutalHaloComponent(this));
        ActivatePersistentComponent(new BoundsOfIndulgenceComponent(this));
        ActivatePersistentComponent(new GripOfSalvationsReachComponent(this));
        ActivatePersistentComponent(new ChasingAoeComponent(this, firstActionId: 44918u, repeatActionId: 44919u, radiusYalms: 4f, intervalSec: 0.6f, numHits: 8, iconId: 197u));
    }

    private sealed class BrutalHaloComponent : EncounterComponent
    {
        private const uint AidHalo1 = 39642u;
        private const uint AidHalo2 = 39643u;
        private const uint AidHalo3 = 39674u;
        private const uint AidHalo4 = 39743u;
        private const int MaxEntries = 8;

        private struct Entry
        {
            public uint HazardId;
            public Vector2 OriginXZ;
            public float InnerRadius;
            public float OuterRadius;
            public float StartSec;
            public float EndSec;
        }

        private readonly Entry[] _entries = new Entry[MaxEntries];
        private int _count;
        private uint _nextSeq = 1u;

        public BrutalHaloComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidHalo1);
            sink.RegisterOwnedActionId(AidHalo2);
            sink.RegisterOwnedActionId(AidHalo3);
            sink.RegisterOwnedActionId(AidHalo4);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var inner = cast.ActionId switch
            {
                AidHalo1 => 9f,
                AidHalo2 => 14f,
                AidHalo3 => 19f,
                AidHalo4 => 24f,
                _ => 0f
            };
            if (inner <= 0f || _count >= MaxEntries)
                return;

            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _entries[_count++] = new Entry
            {
                HazardId = cast.ActionId ^ (_nextSeq++ * 2654435761u),
                OriginXZ = pos,
                InnerRadius = inner,
                OuterRadius = inner + 5f,
                StartSec = nowSec,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 12f
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_count > 0 && cast.ActionId is AidHalo1 or AidHalo2 or AidHalo3 or AidHalo4)
            {
                var remaining = _count - 1;
                if (remaining > 0)
                    Array.Copy(_entries, 1, _entries, 0, remaining);
                _entries[--_count] = default;
            }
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
            if (_count == 0)
                return;

            ref readonly var e = ref _entries[0];
            sink.SubmitHazard(HazardSpec.Donut(e.OriginXZ, e.InnerRadius, e.OuterRadius, e.StartSec, e.EndSec, id: e.HazardId));
        }
    }

    private sealed class BoundsOfIndulgenceComponent : EncounterComponent
    {
        private const uint OidVoidzone = 0x460Au;
        private const ushort TimelineStart = 0x1E46;
        private const ushort TimelineEnd = 0x1E3C;
        private const float Radius = 4f;
        private const float StationaryObstacleRadius = 5f;
        private const float DegToRad = MathF.PI / 180f;
        private const int MaxZones = 12;
        private static readonly Vector2 ArenaCenter = new(-300f, -300f);

        private struct Zone
        {
            public ulong EntityId;
            public Vector2 LastPosXZ;
            public bool HasLastPos;
            public bool IsMoving;
        }

        private readonly Zone[] _zones = new Zone[MaxZones];
        private int _count;

        public BoundsOfIndulgenceComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_zones, 0, _count);
            _count = 0;
        }

        public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
        {
            if (actor.DataId != OidVoidzone)
                return;

            if (timelineId == TimelineStart)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (_zones[i].EntityId == actor.EntityId)
                        return;
                }
                if (_count < MaxZones)
                {
                    _zones[_count++] = new Zone
                    {
                        EntityId = actor.EntityId,
                        LastPosXZ = actor.PosXZ,
                        HasLastPos = true
                    };
                }
            }
            else if (timelineId == TimelineEnd)
            {
                RemoveEntity(actor.EntityId);
            }
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidVoidzone)
                RemoveEntity(actor.EntityId);
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (!world.TryFindActor(_zones[i].EntityId, out var vz) || vz.IsDead)
                    continue;

                if (_zones[i].HasLastPos)
                    _zones[i].IsMoving = Vector2.DistanceSquared(vz.PosXZ, _zones[i].LastPosXZ) > 1e-4f;
                _zones[i].LastPosXZ = vz.PosXZ;
                _zones[i].HasLastPos = true;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                if (!world.TryFindActor(_zones[i].EntityId, out var vz) || vz.IsDead)
                    continue;

                var pos = vz.PosXZ;
                var baseId = OidVoidzone ^ unchecked((uint)vz.EntityId);
                if (!_zones[i].IsMoving)
                {
                    sink.SubmitHazard(HazardSpec.Circle(pos, StationaryObstacleRadius, world.NowSec, world.NowSec + 1.5f, id: baseId, dangerWeight: 2.5f));
                    continue;
                }

                // Approximate the sweeping circular arc with a short capsule ahead of the orb.
                var rel = pos - ArenaCenter;
                var r = rel.Length();
                var baseAngle = MathF.Atan2(rel.Y, rel.X);
                var fwd = MechanicsMath.DirectionFromFacing(vz.FacingRad);
                var orthoR = new Vector2(-fwd.Y, fwd.X);
                var ccw = Vector2.Dot(orthoR, rel) < 0f;
                var sign = ccw ? -1f : 1f;

                sink.SubmitHazard(HazardSpec.Circle(pos, Radius, world.NowSec, world.NowSec + 1.1f, id: baseId, dangerWeight: 2.5f));
                EmitArcStep(sink, baseId ^ 1u, r, baseAngle + (sign * 15f * DegToRad), world.NowSec, world.NowSec + 1.1f, 2f);
                EmitArcStep(sink, baseId ^ 2u, r, baseAngle + (sign * 25f * DegToRad), world.NowSec, world.NowSec + 3f, 1.5f);
                EmitArcStep(sink, baseId ^ 3u, r, baseAngle + (sign * 30f * DegToRad), world.NowSec, world.NowSec + 4.5f, 1f);
            }
        }

        private static void EmitArcStep(IMechanicSink sink, uint id, float radius, float angle, float startSec, float endSec, float weight)
        {
            var (sin, cos) = MathF.SinCos(angle);
            var p = ArenaCenter + new Vector2(cos * radius, sin * radius);
            sink.SubmitHazard(HazardSpec.Circle(p, Radius, startSec, endSec, id: id, dangerWeight: weight));
        }

        private void RemoveEntity(ulong entityId)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_zones[i].EntityId != entityId)
                    continue;
                var remaining = _count - i - 1;
                if (remaining > 0)
                    Array.Copy(_zones, i + 1, _zones, i, remaining);
                _zones[--_count] = default;
                return;
            }
        }
    }

    private sealed class GripOfSalvationsReachComponent : EncounterComponent
    {
        private const uint AidGrip1 = 40551u; // right
        private const uint AidGrip2 = 44927u; // left
        private const uint AidReach1 = 40552u;
        private const uint AidReach2 = 40553u;
        private const float DegToRad = MathF.PI / 180f;
        private const int MaxEntries = 4;

        private enum EntryShape : byte { Rect15 = 0, Rect30 = 1, Cone110 = 2 }

        private struct Entry
        {
            public uint HazardId;
            public EntryShape Shape;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly Entry[] _entries = new Entry[MaxEntries];
        private int _count;
        private uint _nextSeq = 1u;

        public GripOfSalvationsReachComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidGrip1);
            sink.RegisterOwnedActionId(AidGrip2);
            sink.RegisterOwnedActionId(AidReach1);
            sink.RegisterOwnedActionId(AidReach2);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidGrip1 or AidGrip2) || _count + 2 > MaxEntries)
                return;

            var rot = cast.RotationRad;
            var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.7f;
            var sign = cast.ActionId == AidGrip1 ? 1f : -1f;
            var rotAdj = rot + (sign * 80f * DegToRad);
            var bossPos = caster.PosXZ;
            var fakePos = bossPos + (9f * MechanicsMath.DirectionFromFacing(rotAdj));

            _entries[_count++] = new Entry
            {
                HazardId = cast.ActionId ^ (_nextSeq++ * 2654435761u),
                Shape = EntryShape.Rect15,
                OriginXZ = loc,
                FacingRad = rot,
                StartSec = nowSec,
                EndSec = endSec
            };
            _entries[_count++] = new Entry
            {
                HazardId = AidReach1 ^ (_nextSeq++ * 2654435761u),
                Shape = EntryShape.Rect30,
                OriginXZ = fakePos,
                FacingRad = rotAdj,
                StartSec = endSec,
                EndSec = endSec + 7.5f
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_count == 0 || cast.ActionId is not (AidGrip1 or AidGrip2 or AidReach1 or AidReach2))
                return;

            var remaining = _count - 1;
            if (remaining > 0)
                Array.Copy(_entries, 1, _entries, 0, remaining);
            _entries[--_count] = default;

            if (_count > 0 && cast.ActionId is AidGrip1 or AidGrip2)
            {
                var sign = cast.ActionId == AidGrip1 ? 1f : -1f;
                _entries[0].Shape = EntryShape.Cone110;
                _entries[0].FacingRad = cast.RotationRad + (sign * 70f * DegToRad);
                _entries[0].OriginXZ = caster.PosXZ;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_count > 0 && _entries[0].Shape == EntryShape.Cone110 && world.HasPrimaryBoss)
                _entries[0].OriginXZ = world.PrimaryBoss.PosXZ;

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
                var spec = e.Shape switch
                {
                    EntryShape.Rect15 => HazardSpec.Rect(e.OriginXZ, e.FacingRad, 60f, 15f, e.StartSec, e.EndSec, id: e.HazardId, dangerWeight: 2f),
                    EntryShape.Rect30 => HazardSpec.Rect(e.OriginXZ, e.FacingRad, 60f, 30f, e.StartSec, e.EndSec, id: e.HazardId, dangerWeight: 1f),
                    _ => HazardSpec.Cone(e.OriginXZ, e.FacingRad, 30f, 110f * DegToRad, e.StartSec, e.EndSec, id: e.HazardId, dangerWeight: 2f)
                };
                sink.SubmitHazard(in spec);
            }
        }
    }
}
