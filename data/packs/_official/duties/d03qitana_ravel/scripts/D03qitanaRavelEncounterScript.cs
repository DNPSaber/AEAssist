using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D03qitanaRavel;

/// <summary>
/// Generated from BossModReborn CFC 651 for duty 'd03qitana_ravel' (Territory 823).
/// </summary>
public sealed class D03qitanaRavelEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d03qitana_ravel";
    public const uint MapTerritoryId = 823u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D03qitanaRavelEncounterScript()
    {
        RegisterBoss(new D031LozatlModule(), [0x27AFu]);
        RegisterBoss(new D032BatsquatchModule(), [0x27B0u]);
        RegisterBoss(new D033ErosModule(), [0x27B1u]);
        RegisterBoss(new D030RonkanDreamerModule(), [0x2A40u]);
    }

    private sealed class D031LozatlModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(0f, 315f);
        private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
            ArenaCenter,
            19.45f,
            0f,
            [
                ArenaCutout.Rect(new Vector2(0f, 335.1f), 20f, 2f),
                ArenaCutout.Rect(new Vector2(0f, 294.5f), 20f, 2f),
            ]);

        public D031LozatlModule()
            : base(DefaultArena)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D03QitanaRavel/D031Lozatl.cs
            ActivatePersistentComponent(new RonkanLightComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15498u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15504u, HazardShape.Rect, 60f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15503u, HazardShape.Rect, 60f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 15499u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 15497u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        private sealed class RonkanLightComponent(EncounterModule module) : EncounterComponent(module)
        {
            private bool _active;
            private float _facingRad;
            private uint _actionId = 15500u;
            private float _endSec;

            public override void Reset()
            {
                _active = false;
                _facingRad = 0f;
                _actionId = 15500u;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(15500u);
                sink.RegisterOwnedActionId(15725u);
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                var state = ((uint)param1 << 16) | param2;
                if (state != 0x00040008u)
                    return;
                var dx = actor.PosXZ.X - ArenaCenter.X;
                var dz = actor.PosXZ.Y - ArenaCenter.Y;
                if (MathF.Abs(dx) < 5f || MathF.Abs(dx) > 25f || MathF.Abs(dz) > 25f)
                    return;
                _active = true;
                _facingRad = dx > 0f ? MathF.PI * 0.5f : -MathF.PI * 0.5f;
                _actionId = dx > 0f ? 15500u : 15725u;
                _endSec = nowSec + 8f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is 15500u or 15725u)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                var endSec = _endSec;
                if (endSec <= world.NowSec)
                {
                    _active = false;
                    return;
                }
                var spec = HazardSpec.Rect(ArenaCenter, _facingRad, 60f, 20f, MathF.Max(world.NowSec, endSec - 0.35f), endSec, id: _actionId, actionId: _actionId);
                sink.SubmitHazard(in spec);
            }
        }
    }

    private sealed class D032BatsquatchModule : EncounterModule
    {
        private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
            new Vector2(62f, -35f),
            14.4f,
            0f,
            [
                ArenaCutout.Rect(new Vector2(61.9f, -20f), 20f, 2f),
                ArenaCutout.Rect(new Vector2(61.9f, -50f), 20f, 2f),
            ]);

        public D032BatsquatchModule()
            : base(DefaultArena)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D03QitanaRavel/D032Batsquatch.cs
            ActivatePersistentComponent(new TowerfallComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15509u, HazardShape.Circle, 2f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15510u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15511u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 15505u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 15507u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 15506u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
            ActivatePersistentComponent(new SubsonicsRaidwideComponent(this));
        }

        private sealed class SubsonicsRaidwideComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint AidSubsonicsCast = 15507u;
            private const uint AidSubsonicsTick = 15508u;
            private bool _active;
            private ulong _sourceId;
            private float _castEndSec;
            private float _endSec;

            public override void Reset()
            {
                _active = false;
                _sourceId = 0UL;
                _castEndSec = 0f;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) =>
                sink.RegisterOwnedActionId(AidSubsonicsTick);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidSubsonicsCast)
                    return;
                var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
                _active = true;
                _sourceId = caster.EntityId;
                _castEndSec = castEnd;
                _endSec = MathF.Max(_endSec, castEnd + 9f);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSubsonicsCast)
                {
                    _active = true;
                    _sourceId = caster.EntityId;
                    _castEndSec = nowSec;
                    _endSec = MathF.Max(_endSec, nowSec + 9f);
                }
                else if (cast.ActionId == AidSubsonicsTick)
                {
                    _active = true;
                    _sourceId = caster.EntityId;
                    if (_castEndSec <= 0f || _castEndSec > nowSec)
                        _castEndSec = nowSec - 0.1f;
                    _endSec = MathF.Max(_endSec, nowSec + 2.5f);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var triggerAtSec = world.NowSec >= _castEndSec ? world.NowSec - 0.1f : _castEndSec;
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    SourceEntityId = _sourceId,
                    ActionOrStatusId = AidSubsonicsTick,
                    TriggerAtSec = triggerAtSec,
                    Severity = 3,
                    HintCode = "raidwide"
                });
            }
        }

        private sealed class TowerfallComponent(EncounterModule module) : EncounterComponent(module)
        {
            private struct ConeAoe
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly ConeAoe[] _aoes = new ConeAoe[8];
            private int _count;

            public override void Reset() => _count = 0;
            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(15512u);

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == 0x1EAACDu && _count < _aoes.Length)
                    _aoes[_count++] = new ConeAoe { OriginXZ = actor.PosXZ, FacingRad = actor.FacingRad, EndSec = nowSec + 12f };
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != 15512u)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (Vector2.DistanceSquared(_aoes[i].OriginXZ, caster.PosXZ) < 0.25f)
                    {
                        var rem = _count - i - 1;
                        if (rem > 0) Array.Copy(_aoes, i + 1, _aoes, i, rem);
                        _count--;
                        break;
                    }
                }
                if (_count < _aoes.Length)
                {
                    _aoes[_count++] = new ConeAoe
                    {
                        OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        FacingRad = cast.RotationRad,
                        EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f
                    };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 15512u)
                    _count = 0;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                const float halfAngle = 15f * (MathF.PI / 180f);
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var spec = HazardSpec.Cone(a.OriginXZ, a.FacingRad, 15f, halfAngle, MathF.Max(world.NowSec, a.EndSec - 0.35f), a.EndSec, id: 15512u + (uint)i, actionId: 15512u);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }

    private sealed class D033ErosModule : EncounterModule
    {
        public D033ErosModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(17f, -538f), 14.5f, 19.5f, 0f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D03QitanaRavel/D033Eros.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15522u, HazardShape.Cone, 60f, MathF.PI / 6f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15526u, HazardShape.Cone, 60f, MathF.PI / 6f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15527u, HazardShape.Cone, 60f, MathF.PI / 6f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15518u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.7f));
            ActivatePersistentComponent(new ErosPoisonKinematicsComponent(this));
            ActivatePersistentComponent(new StackWithCastComponent(this, 15525u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 15523u, 5f));
            ActivatePersistentComponent(new TetherComponent(this, 1u, TetherMechanicKind.StretchTether, distanceYalms: 20f, durationSec: 6f, actionId: 17080u, badTetherId: 57u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2004780u, dropActionId: 15518u));
            ActivatePersistentComponent(new ViperPoisonBaitComponent(this));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 15515u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 15513u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        private sealed class ErosPoisonKinematicsComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint AidInhale = 17168u;
            private const uint AidHeavingBreath = 15520u;
            private const uint AidHeavingBreathVisual = 16923u;
            private const uint AidViperPoisonDrop = 15518u;
            private const uint OidPoisonPool = 2004780u;
            private const ushort DespawnEventState = 0x0004;
            private const float PoolRadiusYalms = 6.0f;
            private const float InhaleDistanceYalms = 50.0f;
            private const float BreathDistanceYalms = 35.0f;
            private const float DropFallbackDurationSec = 30.0f;
            private const float DropSupersedeDistSq = 9.0f;
            private const int MaxPools = 16;

            private struct DropPool
            {
                public Vector2 OriginXZ;
                public float ExpireSec;
            }

            private readonly DropPool[] _dropPools = new DropPool[MaxPools];
            private readonly Vector2[] _activePools = new Vector2[MaxPools];
            private int _dropPoolCount;
            private ulong _casterId;
            private uint _activeActionId;
            private Vector2 _originXZ;
            private float _directionRad;
            private float _startSec;
            private float _endSec;

            public override void Reset()
            {
                Array.Clear(_dropPools, 0, _dropPoolCount);
                _dropPoolCount = 0;
                ClearActiveCast();
            }

            private void ClearActiveCast()
            {
                _casterId = 0UL;
                _activeActionId = 0u;
                _originXZ = Vector2.Zero;
                _directionRad = 0f;
                _startSec = 0f;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidInhale);
                sink.RegisterOwnedActionId(AidHeavingBreath);
                sink.RegisterOwnedActionId(AidHeavingBreathVisual);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AidInhale or AidHeavingBreath))
                    return;

                _casterId = caster.EntityId;
                _activeActionId = cast.ActionId;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _directionRad = cast.RotationRad;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec
                    ? cast.EndSec
                    : nowSec + (cast.ActionId == AidInhale ? 3.7f : 3.2f);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == _activeActionId && (_casterId == 0UL || caster.EntityId == _casterId))
                    ClearActiveCast();
            }

            public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == _activeActionId && (_casterId == 0UL || caster.EntityId == _casterId))
                    ClearActiveCast();
            }

            public override void OnActorDeath(in EncounterActor actor, float nowSec)
            {
                if (actor.EntityId == _casterId)
                    ClearActiveCast();
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.EntityId == _casterId)
                    ClearActiveCast();
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidViperPoisonDrop)
                    return;

                var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var expire = nowSec + DropFallbackDurationSec;
                for (var i = 0; i < _dropPoolCount; i++)
                {
                    if (Vector2.DistanceSquared(_dropPools[i].OriginXZ, origin) <= 0.25f)
                    {
                        _dropPools[i].ExpireSec = MathF.Max(_dropPools[i].ExpireSec, expire);
                        return;
                    }
                }

                if (_dropPoolCount < MaxPools)
                    _dropPools[_dropPoolCount++] = new DropPool { OriginXZ = origin, ExpireSec = expire };
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _dropPoolCount - 1; i >= 0; i--)
                {
                    if (world.NowSec >= _dropPools[i].ExpireSec)
                        RemoveDropPoolAt(i);
                }

                if (_dropPoolCount > 0)
                {
                    var actors = world.Actors;
                    for (var a = 0; a < actors.Length; a++)
                    {
                        ref readonly var actor = ref actors[a];
                        if (actor.DataId != OidPoisonPool || actor.EventState == DespawnEventState)
                            continue;
                        for (var i = _dropPoolCount - 1; i >= 0; i--)
                        {
                            if (Vector2.DistanceSquared(_dropPools[i].OriginXZ, actor.PosXZ) <= DropSupersedeDistSq)
                                RemoveDropPoolAt(i);
                        }
                    }
                }

                if (_activeActionId == 0u)
                    return;

                if (_casterId != 0UL
                    && world.TryFindActor(_casterId, out var caster)
                    && caster.IsCasting
                    && caster.CastActionId == _activeActionId)
                {
                    if (caster.HasCastLocation)
                        _originXZ = caster.CastLocationXZ;
                    if (float.IsFinite(caster.CastRotationRad))
                        _directionRad = caster.CastRotationRad;
                    if (caster.CastRemainingSec > 0.05f)
                        _endSec = MathF.Max(_endSec, world.NowSec + caster.CastRemainingSec);
                }

                if (world.NowSec > _endSec + 0.1f)
                    ClearActiveCast();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_activeActionId == 0u)
                    return;

                var isInhale = _activeActionId == AidInhale;
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    ActionId = _activeActionId,
                    SourceEntityId = _casterId,
                    OriginXZ = _originXZ,
                    DirectionRad = _directionRad,
                    DistanceYalms = isInhale ? -InhaleDistanceYalms : BreathDistanceYalms,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsRadial = isInhale,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8,
                    StopAtWall = true
                });

                var poolCount = CollectActivePools(in world);
                if (poolCount == 0)
                    return;

                var hzStart = MathF.Max(world.NowSec, _endSec - 0.35f);
                if (isInhale)
                {
                    for (var i = 0; i < poolCount; i++)
                    {
                        var delta = _activePools[i] - _originXZ;
                        var dist = delta.Length();
                        if (dist <= PoolRadiusYalms + 0.1f)
                            continue;

                        var facing = MechanicsMath.FacingFromDirection(delta);
                        var halfAngle = MathF.Asin(Math.Clamp(PoolRadiusYalms / dist, 0f, 1f));
                        var innerRadius = MathF.Sqrt(MathF.Max(0f, (dist * dist) - (PoolRadiusYalms * PoolRadiusYalms)));
                        var spec = new HazardSpec
                        {
                            Id = AidInhale ^ (0x100u + (uint)i),
                            ActionId = AidInhale,
                            Shape = HazardShape.DonutSector,
                            Certainty = HazardCertainty.DeterministicStatic,
                            OriginXZ = _originXZ,
                            FacingRad = facing,
                            Param1 = 60f,
                            Param2 = innerRadius,
                            Param3 = halfAngle,
                            OwnerEntityId = _casterId,
                            TargetPartyMask = PartyBitMask.All8,
                            StartSec = hzStart,
                            EndSec = _endSec,
                            DangerWeight = 4.0f,
                            KnockbackDependent = true
                        };
                        sink.SubmitHazard(in spec);
                    }
                }
                else
                {
                    var pushDir = MechanicsMath.DirectionFromFacing(_directionRad);
                    var backOffset = pushDir * BreathDistanceYalms;
                    for (var i = 0; i < poolCount; i++)
                    {
                        var pool = _activePools[i];
                        var spec = new HazardSpec
                        {
                            Id = AidHeavingBreath ^ (0x200u + (uint)i),
                            ActionId = AidHeavingBreath,
                            Shape = HazardShape.Capsule,
                            Certainty = HazardCertainty.DeterministicStatic,
                            OriginXZ = pool,
                            SecondaryXZ = pool - backOffset,
                            Param1 = PoolRadiusYalms,
                            OwnerEntityId = _casterId,
                            TargetPartyMask = PartyBitMask.All8,
                            StartSec = hzStart,
                            EndSec = _endSec,
                            DangerWeight = 4.0f,
                            KnockbackDependent = true
                        };
                        sink.SubmitHazard(in spec);
                    }
                }
            }

            private int CollectActivePools(in EncounterWorldView world)
            {
                var count = 0;
                var actors = world.Actors;
                for (var i = 0; i < actors.Length && count < MaxPools; i++)
                {
                    ref readonly var actor = ref actors[i];
                    if (actor.DataId == OidPoisonPool && actor.EventState != DespawnEventState)
                        _activePools[count++] = actor.PosXZ;
                }

                for (var i = 0; i < _dropPoolCount && count < MaxPools; i++)
                {
                    var p = _dropPools[i].OriginXZ;
                    var dup = false;
                    for (var j = 0; j < count; j++)
                    {
                        if (Vector2.DistanceSquared(_activePools[j], p) <= DropSupersedeDistSq)
                        {
                            dup = true;
                            break;
                        }
                    }
                    if (!dup)
                        _activePools[count++] = p;
                }

                return count;
            }

            private void RemoveDropPoolAt(int index)
            {
                var rem = _dropPoolCount - index - 1;
                if (rem > 0)
                    Array.Copy(_dropPools, index + 1, _dropPools, index, rem);
                _dropPools[--_dropPoolCount] = default;
            }
        }

        private sealed class ViperPoisonBaitComponent(EncounterModule module) : EncounterComponent(module)
        {
            private readonly BaitAwayComponent _inner = new(module, HazardShape.Circle, 6f, 0f, actionId: 15517u, iconId: 0u, tetherId: 0u, isTankBuster: false);
            private ulong _targetId;
            private float _endSec;

            public override void Reset()
            {
                _inner.Reset();
                _targetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => _inner.RegisterOwnedIds(sink);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                _inner.OnCastStarted(in caster, in cast, nowSec);
                if (cast.ActionId == 15517u)
                {
                    _targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
                    _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                _inner.OnCastFinished(in caster, in cast, nowSec);
                if (cast.ActionId == 15517u)
                    _targetId = 0UL;
            }

            public override void Update(in EncounterWorldView world) => _inner.Update(in world);

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                _inner.Emit(in world, sink);
                if (_targetId == world.Player.EntityId && world.Player.EntityId != 0UL)
                {
                    var spec = HazardSpec.Rect(
                        new Vector2(17f, -538f),
                        0f,
                        20f,
                        13f,
                        world.NowSec,
                        _endSec,
                        backLengthYalms: 20f,
                        id: 15517u,
                        targetPartyMask: world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        actionId: 15517u);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }

    private sealed class D030RonkanDreamerModule : EncounterModule
    {
        private const ushort CourtyardModifierId = 0x0823;
        private const uint OidRonkanDreamer = 0x2A40u;

        // Verified against planmap.lgb LVD_Gimmick_01 EventRanges (7927166 north, 7927168 south)
        // enclosing all 8 Wrath of the Ronka statues (+/-17, 627/642 and +/-17, 421/436) and flow.json pull_1/pull_4.
        private static readonly ArenaBoundsSpec NorthCourtyardBounds =
            ArenaBoundsSpec.Rect(new Vector2(0.01f, 638.98f), 18.45f, 22.5f, 0f);
        private static readonly ArenaBoundsSpec SouthCourtyardBounds =
            ArenaBoundsSpec.Rect(new Vector2(0.01f, 432.78f), 18.45f, 22.5f, 0f);

        private static readonly ArenaBoundsSpec[] Courtyards =
        [
            NorthCourtyardBounds,
            SouthCourtyardBounds
        ];

        private static readonly ArenaBounds[] CachedCourtyards =
        [
            NorthCourtyardBounds.ToArenaBounds(),
            SouthCourtyardBounds.ToArenaBounds()
        ];

        private int _activeCourtyardIndex;

        public D030RonkanDreamerModule()
            : base(NorthCourtyardBounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        public override void ResetRun()
        {
            _activeCourtyardIndex = 0;
            base.ResetRun();
        }

        public override void ResetTransientCombatState()
        {
            _activeCourtyardIndex = 0;
            base.ResetTransientCombatState();
        }

        public override void Update(in EncounterWorldView world)
        {
            var refPos = world.Player.PosXZ;
            var hasRef = world.Player.EntityId != 0UL;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.DataId == OidRonkanDreamer && actor.IsHostile && !actor.IsDead)
                {
                    refPos = actor.PosXZ;
                    hasRef = true;
                    break;
                }
            }

            if (hasRef)
            {
                var northDist = CachedCourtyards[0].SignedDistanceInside(refPos, applyPlayerInset: false);
                var southDist = CachedCourtyards[1].SignedDistanceInside(refPos, applyPlayerInset: false);
                var bestIdx = southDist > northDist ? 1 : 0;
                if (bestIdx != _activeCourtyardIndex)
                {
                    _activeCourtyardIndex = bestIdx;
                    SetArenaModifier(CourtyardModifierId, priority: 10, ArenaModifierOp.ReplaceOuter, Courtyards[bestIdx]);
                }
            }

            base.Update(in world);
        }

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D03QitanaRavel/D030RonkanDreamer.cs
            ActivatePersistentComponent(new WrathOfTheRonkaComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15923u, HazardShape.Rect, 15f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 17387u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 17433u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        private sealed class WrathOfTheRonkaComponent(EncounterModule module) : EncounterComponent(module)
        {
            private struct StatueAoe
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float Length;
                public float EndSec;
            }

            private static readonly (Vector2 Pos, float Len)[] Map =
            [
                (new(-17f, 627f), 22f), (new(17f, 642f), 22f),
                (new(-17f, 436f), 22f), (new(17f, 421f), 22f),
                (new(-17f, 642f), 12f), (new(17f, 627f), 12f),
                (new(17f, 436f), 12f), (new(-17f, 421f), 12f),
            ];

            private readonly StatueAoe[] _aoes = new StatueAoe[8];
            private int _count;

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(15916u);
                sink.RegisterOwnedActionId(15917u);
                sink.RegisterOwnedActionId(15918u);
                sink.RegisterOwnedTetherId(37u);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != 37u || _count >= _aoes.Length)
                    return;

                var len = 35f;
                for (var i = 0; i < Map.Length; i++)
                {
                    if (Vector2.DistanceSquared(source.PosXZ, Map[i].Pos) <= 1f)
                    {
                        len = Map[i].Len;
                        break;
                    }
                }
                _aoes[_count++] = new StatueAoe
                {
                    OriginXZ = source.PosXZ,
                    FacingRad = source.FacingRad,
                    Length = len,
                    EndSec = nowSec + 6f
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is 15916u or 15917u or 15918u)
                    _count = 0;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var spec = HazardSpec.Rect(a.OriginXZ, a.FacingRad, a.Length, 4f, MathF.Max(world.NowSec, a.EndSec - 0.35f), a.EndSec, id: 15918u + (uint)i, actionId: 15918u);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }
}
