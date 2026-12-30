using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.DY6d11167;

/// <summary>
/// Full BMR-parity encounter script for duty 'd_y6d1_1167' (CFC 826, Territory 1167).
/// </summary>
public sealed class DY6d11167EncounterScript : MultiBossEncounterScript
{
    public const string Key = "d_y6d1_1167";
    public const uint MapTerritoryId = 1167u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public DY6d11167EncounterScript()
    {
        RegisterBoss(new D013ApollyonModule(), [0x4165u]);
        RegisterBoss(new D012DrowsieModule(), [0x4195u]);
        RegisterBoss(new D011PrimePunutiyModule(), [0x4190u]);
    }

    private sealed class D013ApollyonModule : EncounterModule
    {
        private static readonly ArenaBoundsSpec DefaultArenaBounds = ArenaBoundsSpec.CustomMultiDiff(
            new Vector2(-107f, 265f),
            19.5f,
            0f,
            [ArenaCutout.Rect(new Vector2(-107f, 285.75f), 20f, 2f, 0f)]);

        public D013ApollyonModule()
            : base(DefaultArenaBounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D01Ihuykatumu/D013Apollyon.cs
            ActivatePersistentComponent(new CuttingWindComponent(this));
            ActivatePersistentComponent(new VoidzoneComponent(this, 4.5f, entityDataId: 16748u, dropActionId: 0u));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36355u, HazardShape.Rect, 40f, 20f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36358u, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 36357u, iconId: 0u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 36353u, 6f, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36351u, HazardShape.Cone, 40f, 0.393f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 2013729u, dropActionId: 36349u));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36350u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36340u, HazardShape.Rect, 50f, 6f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36346u, HazardShape.Rect, 50f, 6f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 36341u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 36347u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        private sealed class CuttingWindComponent : EncounterComponent
        {
            private const uint OidWhirlwind = 0x416Cu;
            private const uint AidCuttingWind = 36360u;
            private const float DegToRad = MathF.PI / 180f;
            private const int MaxAoes = 24;

            private static readonly float[] Delays = [8.6f, 16.7f, 24.7f];
            // BMR: [AnglesCardinals[3]=90, AnglesIntercardinals[1]=45, AnglesIntercardinals[2]=135, AnglesIntercardinals[1]=45]
            private static readonly float[] AnglesRad = [89.999f * DegToRad, 44.998f * DegToRad, 134.999f * DegToRad, 44.998f * DegToRad];
            private static readonly Vector2[] SwPositions = [new(-102.935f, 274.357f), new(-108.935f, 262.224f), new(-105.733f, 252.340f)];
            private static readonly Vector2[] NwPositions = [new(-111.688f, 253.942f), new(-102.276f, 264.313f), new(-108.922f, 276.528f)];

            private struct WindAoe
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
                public uint Id;
            }

            private readonly WindAoe[] _aoes = new WindAoe[MaxAoes];
            private int _count;
            private uint _nextSeq = 1u;

            public CuttingWindComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _count = 0;
                _nextSeq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidCuttingWind);

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidWhirlwind)
                    return;

                var swRef = new Vector2(-121f, 279f);
                var positions = (actor.PosXZ - swRef).LengthSquared() <= 1f ? SwPositions : NwPositions;
                for (var i = 0; i < 3; i++)
                {
                    var endSec = nowSec + Delays[i];
                    var pos = positions[i];
                    for (var j = 0; j < 4; j++)
                    {
                        if (_count >= MaxAoes)
                            return;
                        _aoes[_count++] = new WindAoe
                        {
                            OriginXZ = pos,
                            FacingRad = AnglesRad[j],
                            EndSec = endSec,
                            Id = AidCuttingWind ^ (_nextSeq++ * 2654435761u)
                        };
                    }
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidCuttingWind || _count == 0)
                    return;

                var rem = _count - 1;
                if (rem > 0)
                    Array.Copy(_aoes, 1, _aoes, 0, rem);
                _count--;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var max = _count > 4 ? 4 : _count;
                for (var i = 0; i < max; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var startSec = MathF.Max(world.NowSec, a.EndSec - 0.35f);
                    var spec = HazardSpec.Rect(a.OriginXZ, a.FacingRad, 36f, 4f, startSec, a.EndSec, backLengthYalms: 36f, id: a.Id, actionId: AidCuttingWind);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }

    private sealed class D012DrowsieModule : EncounterModule
    {
        private const float DegToRad = MathF.PI / 180f;

        private static readonly ArenaBoundsSpec DefaultArenaBounds = ArenaBoundsSpec.CustomMultiDiff(
            new Vector2(80f, 53f),
            19.5f,
            0f,
            [
                ArenaCutout.Rect(new Vector2(65.5f, 38f), 20f, 1.8f, -130f * DegToRad),
                ArenaCutout.Rect(new Vector2(80f, 74f), 20f, 2.15f, 0f)
            ]);

        public D012DrowsieModule()
            : base(DefaultArenaBounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D01Ihuykatumu/D012Drowsie.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36485u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 36522u, 6f, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36475u, HazardShape.Cone, 60f, 1.309f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36482u, HazardShape.Rect, 40f, 8f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36479u, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36478u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 39132u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }
    }

    private sealed class D011PrimePunutiyModule : EncounterModule
    {
        public D011PrimePunutiyModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(35f, -95f), 19.5f, 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D01Ihuykatumu/D011PrimePunutiy.cs
            ActivatePersistentComponent(new ConcentricAoeComponent(
                this,
                [36515u, 36516u, 36517u],
                [0f, 10f, 20f],
                [10f, 20f, 30f],
                intervalSec: 2f));
            ActivatePersistentComponent(new BuryDecayComponent(this));
            ActivatePersistentComponent(new HydrowaveBaitEdgeComponent(this));
            ActivatePersistentComponent(new InhaleComponent(this));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 36513u, 6f, defaultDurationSec: 8f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 36508u, 14f, defaultDurationSec: 8f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60f, 0.262f, actionId: 36512u, iconId: 0u, tetherId: 17u, isTankBuster: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36493u, HazardShape.Cone, 60f, 0.262f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36494u, HazardShape.Cone, 100f, 0.5236f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 36492u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class BuryDecayComponent : EncounterComponent
        {
            private const int MaxAoes = 16;

            private struct BuryAoe
            {
                public uint ActionId;
                public HazardShape Shape;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float Param1;
                public float Param2;
                public float EndSec;
                public uint Id;
            }

            private readonly BuryAoe[] _aoes = new BuryAoe[MaxAoes];
            private int _count;
            private uint _nextSeq = 1u;

            public BuryDecayComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _count = 0;
                _nextSeq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                for (uint id = 36497u; id <= 36505u; id++)
                    sink.RegisterOwnedActionId(id);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count >= MaxAoes)
                    return;

                HazardShape shape;
                float p1;
                float p2 = 0f;
                switch (cast.ActionId)
                {
                    case 36497u: shape = HazardShape.Circle; p1 = 12f; break;
                    case 36500u:
                    case 36504u: shape = HazardShape.Rect; p1 = 35f; p2 = 5f; break;
                    case 36498u: shape = HazardShape.Circle; p1 = 8f; break;
                    case 36501u: shape = HazardShape.Circle; p1 = 4f; break;
                    case 36499u:
                    case 36503u: shape = HazardShape.Rect; p1 = 25f; p2 = 3f; break;
                    case 36502u: shape = HazardShape.Circle; p1 = 6f; break;
                    case 36505u: shape = HazardShape.Donut; p1 = 40f; p2 = 6f; break;
                    default: return;
                }

                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
                _aoes[_count++] = new BuryAoe
                {
                    ActionId = cast.ActionId,
                    Shape = shape,
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    Param1 = p1,
                    Param2 = p2,
                    EndSec = endSec,
                    Id = cast.ActionId ^ (_nextSeq++ * 2654435761u)
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count == 0)
                    return;

                if (cast.ActionId >= 36497u && cast.ActionId <= 36505u)
                {
                    var rem = _count - 1;
                    if (rem > 0)
                        Array.Copy(_aoes, 1, _aoes, 0, rem);
                    _count--;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var startSec = MathF.Max(world.NowSec, a.EndSec - 0.35f);
                    var weight = (_count > 2 && i < 2) ? 1.5f : 1f;
                    HazardSpec spec = a.Shape switch
                    {
                        HazardShape.Rect => HazardSpec.Rect(a.OriginXZ, a.FacingRad, a.Param1, a.Param2, startSec, a.EndSec, id: a.Id, dangerWeight: weight, actionId: a.ActionId),
                        HazardShape.Donut => HazardSpec.Donut(a.OriginXZ, a.Param2, a.Param1, startSec, a.EndSec, id: a.Id, dangerWeight: weight, actionId: a.ActionId),
                        _ => HazardSpec.Circle(a.OriginXZ, a.Param1, startSec, a.EndSec, id: a.Id, dangerWeight: weight, actionId: a.ActionId)
                    };
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class HydrowaveBaitEdgeComponent : EncounterComponent
        {
            private const uint OidPunutiy = 0x4192u;
            private const uint TetherBaitAway = 17u;
            private const uint AidHydrowaveBait = 36512u;

            private ulong _targetEntityId;
            private float _endSec;

            public HydrowaveBaitEdgeComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _targetEntityId = 0UL;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedTetherId(TetherBaitAway);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId == TetherBaitAway && source.DataId == OidPunutiy)
                {
                    _targetEntityId = tether.TargetEntityId;
                    _endSec = nowSec + 8.6f;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidHydrowaveBait)
                    _targetEntityId = 0UL;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_targetEntityId == 0UL || world.Player.EntityId != _targetEntityId)
                    return;

                if (world.NowSec > _endSec + 1f)
                {
                    _targetEntityId = 0UL;
                    return;
                }

                // Encourage the bait target to move toward the arena outer edge (matches BMR SDRect forbidden center).
                var spec = HazardSpec.Rect(new Vector2(35f, -95f), 0f, 18f, 18f, world.NowSec, _endSec, backLengthYalms: 18f, id: 3651299u, dangerWeight: 0.75f, actionId: AidHydrowaveBait);
                sink.SubmitHazard(in spec);
            }
        }

        private sealed class InhaleComponent : EncounterComponent
        {
            private const uint AidResurface = 36494u;
            private const uint AidInhale = 36496u;
            private const float HalfAngleRad = 30f * (MathF.PI / 180f);
            private const float PulseWindowAfterCastSec = 5.8f;
            private const float LeadBeforeCastEndSec = 1.5f;
            private const float PulseDedupeSec = 0.4f;

            private bool _active;
            private float _facingRad;
            private float _castEndSec;
            private float _endSec;
            private float _timeoutSec;
            private float _lastInhaleCastSec = -10f;
            private int _numCasts;

            public InhaleComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _active = false;
                _castEndSec = 0f;
                _endSec = 0f;
                _timeoutSec = 0f;
                _lastInhaleCastSec = -10f;
                _numCasts = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidInhale);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidResurface)
                {
                    var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.7f;
                    _active = true;
                    _facingRad = cast.RotationRad;
                    _castEndSec = castEnd;
                    _endSec = castEnd + PulseWindowAfterCastSec;
                    _timeoutSec = _endSec + 1.0f;
                    _lastInhaleCastSec = -10f;
                    _numCasts = 0;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidInhale && _active)
                {
                    if (nowSec - _lastInhaleCastSec < PulseDedupeSec)
                        return;

                    _lastInhaleCastSec = nowSec;
                    if (++_numCasts >= 6)
                    {
                        _active = false;
                        _numCasts = 0;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _timeoutSec)
                {
                    _active = false;
                    _numCasts = 0;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || world.NowSec < _castEndSec - LeadBeforeCastEndSec)
                    return;

                var endSec = MathF.Max(_endSec, world.NowSec + 0.25f);
                var startSec = MathF.Max(world.NowSec, _castEndSec - 0.35f);
                var spec = HazardSpec.Cone(new Vector2(15f, -95f), _facingRad, 100f, HalfAngleRad, startSec, endSec, id: AidInhale, actionId: AidInhale);
                sink.SubmitHazard(in spec);
            }
        }
    }
}
