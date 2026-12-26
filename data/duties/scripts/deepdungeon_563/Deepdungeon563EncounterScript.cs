using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon563;

/// <summary>
/// Generated from BossModReborn CFC 176 for duty 'deepdungeon_563' (Territory 563).
/// </summary>
public sealed class Deepdungeon563EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "deepdungeon_563";
    public const uint MapTerritoryId = 563u;

    private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
        new Vector2(-300f, -236.8f),
        24.05f,
        0f,
        [ArenaCutout.Rect(new Vector2(-299.312f, -261.765f), 20f, 1.325f)]);

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Deepdungeon563EncounterScript()
        : base(DefaultArena)
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Heavensward/DeepDungeon/DD30Ningishzida.cs
        ActivatePersistentComponent(new VoidzoneAtCastTargetComponent(this, 6427u, 0x1E8D9Bu, 6f, 2.1f));
        ActivatePersistentComponent(new VoidzoneAtCastTargetComponent(this, 6428u, 0x1E8D9Cu, 6f, 2.1f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 6429u, HazardShape.Donut, 50f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new CleaveComponent(this, 6426u, HazardShape.Cone, 10.8f, 0.7853982f, activeOnlyDuringCast: false));
        ActivatePersistentComponent(new HintsComponent(this));
    }

    private sealed class VoidzoneAtCastTargetComponent(
        EncounterModule module,
        uint dropActionId,
        uint entityDataId,
        float radiusYalms,
        float spawnDelaySec) : EncounterComponent(module)
    {
        private const int MaxPending = 16;
        private const float PendingMatchDistSq = 4f;
        private const byte DespawnState = 7;

        private struct PendingDrop
        {
            public uint HazardId;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly PendingDrop[] _pending = new PendingDrop[MaxPending];
        private int _pendingCount;
        private uint _nextSeq = 1u;

        public override void Reset()
        {
            Array.Clear(_pending, 0, _pendingCount);
            _pendingCount = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(dropActionId);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != dropActionId || _pendingCount >= MaxPending)
                return;
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _pending[_pendingCount++] = new PendingDrop
            {
                HazardId = dropActionId ^ (_nextSeq++ * 2654435761u),
                OriginXZ = origin,
                StartSec = nowSec,
                EndSec = nowSec + spawnDelaySec + 1.5f
            };
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != entityDataId)
                return;
            RemoveMatchingPending(actor.PosXZ);
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _pendingCount - 1; i >= 0; i--)
            {
                if (world.NowSec >= _pending[i].EndSec)
                    RemovePendingAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _pendingCount; i++)
            {
                ref readonly var p = ref _pending[i];
                sink.SubmitHazard(HazardSpec.Circle(p.OriginXZ, radiusYalms, p.StartSec, p.EndSec, id: p.HazardId, dangerWeight: 1.5f, actionId: dropActionId));
            }

            var actors = world.Actors;
            for (var i = 0; i < actors.Length; i++)
            {
                ref readonly var actor = ref actors[i];
                if (actor.DataId != entityDataId || actor.EventState == DespawnState)
                    continue;
                RemoveMatchingPending(actor.PosXZ);
                var qx = unchecked((uint)(int)MathF.Round(actor.PosXZ.X * 100f));
                var qz = unchecked((uint)(int)MathF.Round(actor.PosXZ.Y * 100f));
                var id = entityDataId ^ (qx * 2654435761u) ^ (qz * 2246822519u);
                sink.SubmitHazard(HazardSpec.Circle(actor.PosXZ, radiusYalms, world.NowSec, world.NowSec + 1.5f, ownerEntityId: actor.EntityId, id: id != 0u ? id : 1u, dangerWeight: 1.5f, actionId: dropActionId));
            }
        }

        private void RemoveMatchingPending(Vector2 posXZ)
        {
            for (var i = _pendingCount - 1; i >= 0; i--)
            {
                if (Vector2.DistanceSquared(_pending[i].OriginXZ, posXZ) <= PendingMatchDistSq)
                    RemovePendingAt(i);
            }
        }

        private void RemovePendingAt(int index)
        {
            var remaining = _pendingCount - index - 1;
            if (remaining > 0)
                Array.Copy(_pending, index + 1, _pending, index, remaining);
            _pending[--_pendingCount] = default;
        }
    }

    private sealed class HintsComponent(EncounterModule module) : EncounterComponent(module)
    {
        private static readonly Vector2 FearCastSource = new(-300f, -236f);
        private int _numCasts;

        public override void Reset() => _numCasts = 0;

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is 6427u or 6428u or 6429u)
            {
                _numCasts++;
                if (_numCasts >= 5)
                    _numCasts = 0;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_numCasts < 4)
            {
                sink.SubmitHazard(HazardSpec.Circle(
                    FearCastSource, 11f, world.NowSec, world.NowSec + 10f,
                    id: 6429001u, dangerWeight: 0.5f));
            }
            else
            {
                sink.SubmitHazard(HazardSpec.Donut(
                    FearCastSource, 5f, 60f, world.NowSec, world.NowSec + 10f,
                    id: 6429002u, dangerWeight: 0.5f));
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = FearCastSource,
                    RadiusYalms = 5f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 0.8f,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + 10f
                });
            }
        }
    }
}
