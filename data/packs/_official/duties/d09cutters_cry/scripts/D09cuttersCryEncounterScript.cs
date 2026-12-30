using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D09cuttersCry;

/// <summary>
/// Generated from BossModReborn CFC 12 for duty 'd09cutters_cry' (Territory 1303).
/// </summary>
public sealed class D09cuttersCryEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d09cutters_cry";
    public const uint MapTerritoryId = 1303u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D09cuttersCryEncounterScript()
    {
        RegisterBoss(new D091MyrmidonPrincessModule(), [0x48FBu]);
        RegisterBoss(new D092GiantTunnelWormModule(), [0x48FFu]);
        RegisterBoss(new D093ChimeraModule(), [0x4900u]);
    }

    private sealed class D091MyrmidonPrincessModule : EncounterModule
    {
        public D091MyrmidonPrincessModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-27.2f, 201.5f), 23f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D09CuttersCry/D091MyrmidonPrincess.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x48FCu], priority: 2, reasonCode: "myrmidon_marshal"));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x48FBu], priority: 1, reasonCode: "myrmidon_princess"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 44229u, HazardShape.Cone, 9f, 0.785f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 44227u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 44228u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
            ]));
        }
    }

    private sealed class D092GiantTunnelWormModule : EncounterModule
    {
        public D092GiantTunnelWormModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-143.5f, 155.0f), 27f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D09CuttersCry/D092GiantTunnelWorm.cs
            ActivatePersistentComponent(new SandPillarEarthbreakComponent(this));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Cleanse, ActionId = 0u, StatusId = 270u, Severity = 4, HintCode = "cleanse" },
            ]));
        }

        private sealed class SandPillarEarthbreakComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint SandPillarId = 44232u;
            private const uint EarthbreakId = 44233u;
            private const uint BottomlessDesertId = 44234u;
            private const float DegToRad = MathF.PI / 180f;
            private const int MaxAoes = 8;

            private readonly struct TrackStart(Vector2 posXZ, float rotRad)
            {
                public readonly Vector2 PosXZ = posXZ;
                public readonly float RotRad = rotRad;
            }

            private static readonly TrackStart[] Starts =
            [
                new(new(-135.623f, 147.871f), -45f * DegToRad),
                new(new(-142.695f, 144.942f), 0f),
                new(new(-149.766f, 162.013f), 135f * DegToRad),
                new(new(-142.695f, 164.942f), 180f * DegToRad),
                new(new(-152.695f, 154.942f), 90f * DegToRad),
                new(new(-135.623f, 162.013f), -135f * DegToRad),
                new(new(-149.766f, 147.871f), 45f * DegToRad),
                new(new(-132.694f, 154.942f), -90f * DegToRad),
            ];

            private struct AoeEntry
            {
                public Vector2 OriginXZ;
                public float RadiusYalms;
                public float EndSec;
            }

            private readonly AoeEntry[] _aoes = new AoeEntry[MaxAoes];
            private int _count;

            public override void Reset()
            {
                Array.Clear(_aoes, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(SandPillarId);
                sink.RegisterOwnedActionId(EarthbreakId);
                sink.RegisterOwnedActionId(BottomlessDesertId);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case SandPillarId:
                        if (_count == 0)
                        {
                            var cPos = caster.PosXZ;
                            for (var i = 0; i < Starts.Length; i++)
                            {
                                var initial = Starts[i].PosXZ;
                                if (Vector2.DistanceSquared(initial, cPos) <= 1f)
                                {
                                    var step = MechanicsMath.DirectionFromFacing(Starts[i].RotRad) * 4f;
                                    for (var j = 1; j < 8 && _count < MaxAoes; j++)
                                    {
                                        _aoes[_count++] = new AoeEntry
                                        {
                                            OriginXZ = initial + step * j,
                                            RadiusYalms = j != 7 ? 4f : 10f,
                                            EndSec = nowSec + 0.9f * j
                                        };
                                    }
                                    return;
                                }
                            }
                        }
                        else
                        {
                            for (var i = 1; i < _count; i++)
                                _aoes[i - 1] = _aoes[i];
                            _aoes[--_count] = default;
                        }
                        break;

                    case EarthbreakId:
                        Reset();
                        break;

                    case BottomlessDesertId:
                        if (_count < MaxAoes)
                        {
                            _aoes[_count++] = new AoeEntry
                            {
                                OriginXZ = caster.PosXZ,
                                RadiusYalms = 10f,
                                EndSec = nowSec + 3.1f
                            };
                        }
                        break;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                var write = 0;
                for (var i = 0; i < _count; i++)
                {
                    if (world.NowSec <= _aoes[i].EndSec + 1.5f)
                        _aoes[write++] = _aoes[i];
                }
                if (write < _count)
                {
                    Array.Clear(_aoes, write, _count - write);
                    _count = write;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var aoe = ref _aoes[i];
                    var endSec = MathF.Max(aoe.EndSec, world.NowSec + 0.2f);
                    var weight = i == 0 ? 1.5f : 1f;
                    var hazard = HazardSpec.Circle(aoe.OriginXZ, aoe.RadiusYalms, world.NowSec, endSec, id: SandPillarId + (uint)i, dangerWeight: weight, actionId: SandPillarId);
                    sink.SubmitHazard(in hazard);
                }
            }
        }
    }

    private sealed class D093ChimeraModule : EncounterModule
    {
        public D093ChimeraModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-179.5f, -208.1f), 26f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D09CuttersCry/D093Chimera.cs
            ActivatePersistentComponent(new CacophonyComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 44245u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 44238u, HazardShape.Donut, 30f, 8f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 44237u, HazardShape.Circle, 9.7f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 44242u, HazardShape.Cone, 9.7f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 44243u, HazardShape.Cone, 9.7f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2f));
            ActivatePersistentComponent(new CleaveComponent(this, 44241u, HazardShape.Cone, 9.7f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x4900u]));
        }

        private sealed class CacophonyComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint OrbDataId = 0x4901u;
            private const uint ResolveActionId = 44240u;
            private const uint IconId = 23u;

            private bool _active;
            private ulong _orbEntityId;
            private ulong _targetEntityId;
            private Vector2 _orbPosXZ;
            private float _endSec;

            public override void Reset()
            {
                _active = false;
                _orbEntityId = 0UL;
                _targetEntityId = 0UL;
                _orbPosXZ = default;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(ResolveActionId);
                sink.RegisterOwnedHeadmarkerId(IconId);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId == IconId)
                    _targetEntityId = targetEntityId;
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OrbDataId)
                    return;
                _active = true;
                _orbEntityId = actor.EntityId;
                _orbPosXZ = actor.PosXZ;
                _endSec = nowSec + 10.5f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == ResolveActionId)
                    Reset();
            }

            public override void Update(in EncounterWorldView world)
            {
                if (!_active)
                    return;
                if (world.TryFindActor(_orbEntityId, out var orb))
                    _orbPosXZ = orb.PosXZ;
                if (world.NowSec > _endSec + 2f)
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var endSec = MathF.Max(_endSec, world.NowSec + 0.5f);
                var orbHazard = HazardSpec.Circle(_orbPosXZ, 6f, world.NowSec, endSec, id: ResolveActionId, actionId: ResolveActionId);
                sink.SubmitHazard(in orbHazard);

                if (_targetEntityId != 0UL && world.Player.EntityId == _targetEntityId)
                {
                    // Match BMR SDCircle(s.Position, 10f) kite buffer for the targeted player.
                    var kiteHazard = HazardSpec.Circle(_orbPosXZ, 10f, world.NowSec, endSec, id: ResolveActionId + 1u, actionId: ResolveActionId);
                    sink.SubmitHazard(in kiteHazard);
                }
            }
        }
    }
}
