using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Eurekaorthos1105;

/// <summary>
/// Generated from BossModReborn CFC 903 for duty 'eurekaorthos_1105' (Territory 1105).
/// </summary>
public sealed class Eurekaorthos1105EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "eurekaorthos_1105";
    public const uint MapTerritoryId = 1105u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Eurekaorthos1105EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-300f, -300f), 20f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Endwalker/DeepDungeon/EurekaOrthos/DD70Aeturna.cs
        ActivatePersistentComponent(new ShatterComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 31438u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 31441u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 31437u, HazardShape.Donut, 30f, 6f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 31436u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new TetherComponent(this, 57u, TetherMechanicKind.StretchTether, distanceYalms: 5.7f));
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 31435u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 31445u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
        ]));
    }

    private sealed class ShatterComponent : EncounterComponent
    {
        private const uint OidAllaganCrystal = 0x3D1Cu;
        private const uint AidFerocity = 31442u;
        private const uint AidPreternaturalTurnCircle = 31436u;
        private const uint AidPreternaturalTurnDonut = 31437u;
        private const uint AidShatterCircle = 31439u;
        private const uint AidShatterCone = 31440u;
        private const float ConeRadius = 23.95f;
        private const float ConeHalfAngleRad = 75f * MathF.PI / 180f;
        private const float CircleRadius = 8f;
        private const int MaxEntries = 8;

        private struct CrystalAoe
        {
            public ulong CasterId;
            public uint HazardId;
            public bool IsCone;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
            public float TimeoutSec;
        }

        private readonly CrystalAoe[] _entries = new CrystalAoe[MaxEntries];
        private int _count;
        private bool _ferocityCasted;
        private bool _pendingSnapshot;
        private bool _pendingIsCone;
        private float _pendingStartSec;
        private float _pendingEndSec;

        public ShatterComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
            _ferocityCasted = false;
            _pendingSnapshot = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidShatterCircle);
            sink.RegisterOwnedActionId(AidShatterCone);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidFerocity:
                    _ferocityCasted = true;
                    break;
                case AidPreternaturalTurnCircle when !_ferocityCasted:
                    _pendingSnapshot = true;
                    _pendingIsCone = true;
                    _pendingStartSec = nowSec;
                    _pendingEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f) + 0.5f;
                    break;
                case AidPreternaturalTurnDonut when !_ferocityCasted:
                    _pendingSnapshot = true;
                    _pendingIsCone = false;
                    _pendingStartSec = nowSec;
                    _pendingEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f) + 0.5f;
                    break;
                case AidShatterCircle:
                case AidShatterCone:
                {
                    var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1.0f;
                    for (var i = 0; i < _count; i++)
                    {
                        if (_entries[i].CasterId == caster.EntityId)
                        {
                            _entries[i].EndSec = endSec;
                            _entries[i].TimeoutSec = endSec + 1.5f;
                            break;
                        }
                    }
                    break;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidShatterCircle or AidShatterCone)
            {
                var removed = false;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_entries[i].CasterId == caster.EntityId)
                    {
                        RemoveAt(i);
                        removed = true;
                    }
                }
                if (!removed && caster.EntityId == 0UL)
                {
                    Array.Clear(_entries, 0, _count);
                    _count = 0;
                }
                if (_count == 0)
                    _pendingSnapshot = false;
            }
            else if (cast.ActionId is AidPreternaturalTurnCircle or AidPreternaturalTurnDonut)
            {
                _ferocityCasted = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_pendingSnapshot)
            {
                _pendingSnapshot = false;
                for (var i = 0; i < world.Actors.Length && _count < MaxEntries; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (actor.DataId != OidAllaganCrystal)
                        continue;

                    _entries[_count++] = new CrystalAoe
                    {
                        CasterId = actor.EntityId,
                        HazardId = (_pendingIsCone ? AidShatterCone : AidShatterCircle) ^ unchecked((uint)actor.EntityId),
                        IsCone = _pendingIsCone,
                        OriginXZ = actor.PosXZ,
                        FacingRad = actor.FacingRad,
                        StartSec = _pendingStartSec,
                        EndSec = _pendingEndSec,
                        TimeoutSec = _pendingEndSec + 1.5f
                    };
                }
            }

            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].TimeoutSec)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                var endSec = MathF.Max(e.EndSec, world.NowSec + 0.25f);
                var startSec = MathF.Max(world.NowSec, endSec - 0.35f);
                var spec = e.IsCone
                    ? HazardSpec.Cone(e.OriginXZ, e.FacingRad, ConeRadius, ConeHalfAngleRad, startSec, endSec, ownerEntityId: e.CasterId, id: e.HazardId, actionId: AidShatterCone)
                    : HazardSpec.Circle(e.OriginXZ, CircleRadius, startSec, endSec, ownerEntityId: e.CasterId, id: e.HazardId, actionId: AidShatterCircle);
                sink.SubmitHazard(in spec);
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
}
