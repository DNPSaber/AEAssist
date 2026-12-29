using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Eurekaorthos1106;

/// <summary>
/// Generated from BossModReborn CFC 904 for duty 'eurekaorthos_1106' (Territory 1106).
/// </summary>
public sealed class Eurekaorthos1106EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "eurekaorthos_1106";
    public const uint MapTerritoryId = 1106u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Eurekaorthos1106EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-600f, -300f), 20f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Endwalker/DeepDungeon/EurekaOrthos/DD80ProtoKaliya.cs
        var barofield = ActivatePersistentComponent(new BarofieldComponent(this));
        var ringAndCannons = ActivatePersistentComponent(new NerveGasRingAndAutoCannonsComponent(this));
        ActivatePersistentComponent(new MagnetismComponent(this, ringAndCannons));
        ActivatePersistentComponent(new AutoAttackCleaveComponent(this, barofield));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 32933u, HazardShape.Cone, 25.5f, 1.0471976f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 32934u, HazardShape.Cone, 25.5f, MathF.PI * 0.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 32935u, HazardShape.Cone, 25.5f, MathF.PI * 0.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 12f, MathF.PI * 0.25f, actionId: 31422u, iconId: 0u, tetherId: 0u, isTankBuster: true));
    }

    private sealed class BarofieldComponent : EncounterComponent
    {
        private const uint AidBarofield = 31427u;
        private const uint AidNanosporeJet = 31429u;
        private const uint SidBarofield = 3420u;
        private static readonly Vector2 ArenaCenter = new(-600f, -300f);

        private bool _warningActive;
        private bool _fieldActive;
        private Vector2 _originXZ;
        private float _startSec;
        private float _endSec;

        public bool IsActive => _warningActive || _fieldActive;

        public BarofieldComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _warningActive = false;
            _fieldActive = false;
            Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(ArenaCenter, 20f));
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBarofield);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!_warningActive && !_fieldActive && cast.ActionId is AidBarofield or AidNanosporeJet)
            {
                _warningActive = true;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _startSec = nowSec;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f) + 0.7f;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidBarofield)
            {
                _warningActive = false;
                _fieldActive = true;
                Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.CustomDiff(ArenaCenter, 20f, 0f, ArenaCenter, 5f));
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidBarofield)
            {
                _fieldActive = false;
                _warningActive = false;
                Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(ArenaCenter, 20f));
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_warningActive)
                return;

            sink.SubmitHazard(HazardSpec.Circle(_originXZ, 5f, _startSec, _endSec, id: AidBarofield, actionId: AidBarofield));
        }
    }

    private sealed class AutoAttackCleaveComponent : EncounterComponent
    {
        private const uint AidAutoAttack = 31421u;
        private readonly BarofieldComponent _barofield;

        public AutoAttackCleaveComponent(EncounterModule module, BarofieldComponent barofield) : base(module)
        {
            _barofield = barofield;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_barofield.IsActive || !world.HasPrimaryBoss)
                return;

            var boss = world.PrimaryBoss;
            if (boss.IsDead || boss.TargetId == 0UL || boss.TargetId == world.Player.EntityId)
                return;

            if (!world.TryFindActor(boss.TargetId, out var target))
                return;

            var facing = MechanicsMath.FacingBetween(boss.PosXZ, target.PosXZ);
            sink.SubmitHazard(HazardSpec.Cone(boss.PosXZ, facing, 11f, MathF.PI * 0.25f, world.NowSec, world.NowSec + 0.5f, id: AidAutoAttack, actionId: AidAutoAttack, dangerWeight: 1f));
        }
    }

    private sealed class NerveGasRingAndAutoCannonsComponent : EncounterComponent
    {
        private const uint AidNerveGasRing = 32930u;
        private const uint AidAutoCannons = 31432u;
        private const int MaxEntries = 12;

        private enum EntryKind : byte { Donut = 0, Cross = 1, Rect = 2 }

        private struct Entry
        {
            public ulong CasterId;
            public uint HazardId;
            public EntryKind Kind;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly Entry[] _entries = new Entry[MaxEntries];
        private int _count;
        private uint _nextSeq = 1u;

        public bool HasDonut
        {
            get
            {
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].Kind == EntryKind.Donut)
                        return true;
                }
                return false;
            }
        }

        public NerveGasRingAndAutoCannonsComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidNerveGasRing);
            sink.RegisterOwnedActionId(AidAutoCannons);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;

            if (cast.ActionId == AidNerveGasRing)
            {
                AddEntry(caster.EntityId, EntryKind.Donut, origin, 0f, nowSec, endSec);
                AddEntry(caster.EntityId, EntryKind.Cross, origin, 0f, nowSec, endSec);
            }
            else if (cast.ActionId == AidAutoCannons)
            {
                AddEntry(caster.EntityId, EntryKind.Rect, origin, cast.RotationRad, nowSec, endSec);
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].Kind == EntryKind.Cross)
                    {
                        RemoveAt(i);
                        return;
                    }
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidNerveGasRing or AidAutoCannons)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].CasterId == caster.EntityId)
                    {
                        RemoveAt(i);
                        return;
                    }
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 0.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                var spec = e.Kind switch
                {
                    EntryKind.Donut => HazardSpec.Donut(e.OriginXZ, 8f, 30f, e.StartSec, e.EndSec, id: e.HazardId, actionId: AidNerveGasRing),
                    EntryKind.Cross => HazardSpec.Cross(e.OriginXZ, 0f, 20f, 2.5f, e.StartSec, e.EndSec, id: e.HazardId, actionId: AidNerveGasRing),
                    _ => HazardSpec.Rect(e.OriginXZ, e.FacingRad, 43f, 2.5f, e.StartSec, e.EndSec, id: e.HazardId, actionId: AidAutoCannons)
                };
                sink.SubmitHazard(in spec);
            }
        }

        private void AddEntry(ulong casterId, EntryKind kind, Vector2 origin, float facing, float startSec, float endSec)
        {
            if (_count >= MaxEntries)
                return;
            _entries[_count++] = new Entry
            {
                CasterId = casterId,
                HazardId = AidNerveGasRing ^ (_nextSeq++ * 2654435761u),
                Kind = kind,
                OriginXZ = origin,
                FacingRad = facing,
                StartSec = startSec,
                EndSec = endSec
            };
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_entries, index + 1, _entries, index, remaining);
            _entries[--_count] = default;
        }
    }

    private sealed class MagnetismComponent : EncounterComponent
    {
        private const uint TetherMagnetism = 38u;
        private const uint SidPosPlayer = 3418u;
        private const uint SidNegPlayer = 3419u;
        private const uint SidPosDrone = 3416u;
        private const uint SidNegDrone = 3417u;
        private const float Distance = 10f;
        private const int MaxTethers = 8;

        private struct TetherState
        {
            public ulong DroneId;
            public ulong TargetId;
            public Vector2 DronePosXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly TetherState[] _tethers = new TetherState[MaxTethers];
        private readonly NerveGasRingAndAutoCannonsComponent _aoe;
        private int _count;

        public MagnetismComponent(EncounterModule module, NerveGasRingAndAutoCannonsComponent aoe) : base(module)
        {
            _aoe = aoe;
        }

        public override void Reset()
        {
            Array.Clear(_tethers, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedTetherId(TetherMagnetism);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherMagnetism)
                return;

            for (var i = 0; i < _count; i++)
            {
                if (_tethers[i].TargetId == tether.TargetEntityId)
                {
                    _tethers[i].DroneId = source.EntityId;
                    _tethers[i].DronePosXZ = source.PosXZ;
                    _tethers[i].StartSec = nowSec;
                    _tethers[i].EndSec = nowSec + 10f;
                    return;
                }
            }
            if (_count < MaxTethers)
            {
                _tethers[_count++] = new TetherState
                {
                    DroneId = source.EntityId,
                    TargetId = tether.TargetEntityId,
                    DronePosXZ = source.PosXZ,
                    StartSec = nowSec,
                    EndSec = nowSec + 10f
                };
            }
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 0u && tether.TetherId != TetherMagnetism)
                return;

            for (var i = _count - 1; i >= 0; i--)
            {
                if (_tethers[i].TargetId == tether.TargetEntityId || _tethers[i].DroneId == source.EntityId)
                {
                    var remaining = _count - i - 1;
                    if (remaining > 0)
                        Array.Copy(_tethers, i + 1, _tethers, i, remaining);
                    _tethers[--_count] = default;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_aoe.HasDonut || _count == 0)
                return;

            var selfId = world.Player.EntityId;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var t = ref _tethers[i];
                if (t.TargetId != selfId)
                    continue;

                var dronePos = t.DronePosXZ;
                if (world.TryFindActor(t.DroneId, out var drone))
                    dronePos = drone.PosXZ;

                var playerPos = world.HasStatus(selfId, SidPosPlayer);
                var playerNeg = world.HasStatus(selfId, SidNegPlayer);
                var dronePosChg = world.HasStatus(t.DroneId, SidPosDrone);
                var droneNegChg = world.HasStatus(t.DroneId, SidNegDrone);

                var isPull = (droneNegChg && playerPos) || (dronePosChg && playerNeg);
                var isKb = (droneNegChg && playerNeg) || (dronePosChg && playerPos);
                if (!isPull && !isKb)
                    continue;

                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = dronePos,
                    DistanceYalms = isPull ? -Distance : Distance,
                    StartSec = t.StartSec,
                    EndSec = t.EndSec,
                    IsRadial = true,
                    ImmuneCanNegate = false,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                });
                return;
            }
        }
    }
}
