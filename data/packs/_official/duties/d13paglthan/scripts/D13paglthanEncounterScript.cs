using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D13paglthan;

/// <summary>
/// Hand-refined encounter script from BossModReborn CFC 777 for duty 'd13paglthan' (Territory 938).
/// </summary>
public sealed class D13paglthanEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d13paglthan";
    public const uint MapTerritoryId = 938u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D13paglthanEncounterScript()
    {
        RegisterBoss(new D132MagitekFortressModule(), [0x32FEu, 0x31AFu, 0x31ACu, 0x31AEu, 0x31B0u, 0x31ADu]);
        RegisterBoss(new D131AmhulukModule(), [0x3169u]);
        RegisterBoss(new D133LunarBahamutModule(), [0x316Au]);
    }

    private sealed class D132MagitekFortressModule : EncounterModule
    {
        private static readonly ArenaBoundsSpec BottomBounds = ArenaBoundsSpec.Rect(new Vector2(-175f, 43f), 14.5f, 14.5f);
        private static readonly ArenaBoundsSpec TopBounds = ArenaBoundsSpec.Rect(new Vector2(-175f, 8.5f), 7f, 7f);
        private static readonly uint[] TrashDataIds = [0x31AFu, 0x31ADu, 0x31B0u, 0x31AEu, 0x31ACu];
        private const float LayerSplitY = -21.5f;

        public D132MagitekFortressModule()
            : base(BottomBounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D13Paglthan/D132MagitekFortress.cs
            ActivatePersistentComponent(new PlatformBoundsComponent(this));
            ActivatePersistentComponent(new CorePlatformComponent(this));
            ActivatePersistentComponent(new StableCannonComponent(this));
            ActivatePersistentComponent(new MagitekMissileComponent(this));
            ActivatePersistentComponent(new AddsPriorityComponent(this, TrashDataIds, priority: 1, reasonCode: "magitek_fortress_add"));
            ActivatePersistentComponent(new KnockbackComponent(this, 23703u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23701u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23705u, HazardShape.Rect, 40f, 3.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23708u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 23710u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Submits both fortress elevation platforms and keeps CurrentBounds synced to the player's layer.</summary>
        private sealed class PlatformBoundsComponent(EncounterModule module) : EncounterComponent(module)
        {
            private bool _onTop;

            public override void Reset()
            {
                _onTop = false;
                Module.ClearArenaModifier(10);
            }

            public override void Update(in EncounterWorldView world)
            {
                var onTop = world.Player.PositionYalms.Y > LayerSplitY;
                if (onTop != _onTop)
                {
                    _onTop = onTop;
                    if (onTop)
                        Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, TopBounds);
                    else
                        Module.ClearArenaModifier(10);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                sink.SubmitPlatformIsland(new PlatformIslandSpec
                {
                    IslandId = 0,
                    Bounds = BottomBounds,
                    ElevationY = -25f,
                    ElevationToleranceY = 3.5f,
                    IsWalkableNow = true
                });
                sink.SubmitPlatformIsland(new PlatformIslandSpec
                {
                    IslandId = 1,
                    Bounds = TopBounds,
                    ElevationY = -18f,
                    ElevationToleranceY = 3.5f,
                    IsWalkableNow = true
                });
            }
        }

        /// <summary>Tracks glowing teleporter pad to the upper core platform on MapEffect 0x0D.</summary>
        private sealed class CorePlatformComponent(EncounterModule module) : EncounterComponent(module)
        {
            private static readonly Vector2 PadPosXZ = new(-175f, 30f);
            private const float PadRadiusYalms = 2f;

            private bool _active;

            public override void Reset() => _active = false;

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index != 0x0D)
                    return;

                if (mapEffect.State == 0x00020001u)
                    _active = true;
                else if (mapEffect.State == 0x00080004u)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || world.Player.PositionYalms.Y > LayerSplitY)
                    return;

                sink.SubmitAffordance(new AffordanceSpec
                {
                    Id = 0x132C00u,
                    TriggerKind = AffordanceTriggerKind.WalkInZone,
                    LaunchMode = AffordanceLaunchMode.FixedLanding,
                    FromIslandId = 0,
                    ToIslandId = 1,
                    TriggerXZ = PadPosXZ,
                    TriggerRadiusYalms = PadRadiusYalms,
                    LandingXZ = new Vector2(-175f, 8.5f),
                    IsPortal = true
                });
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = 0x132C00u,
                    Kind = RadarMarkerKind.CircleRing,
                    PosXZ = PadPosXZ,
                    RadiusYalms = PadRadiusYalms,
                    Label = "WARP"
                });
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = PadPosXZ,
                    RadiusYalms = PadRadiusYalms,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 7f,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + 2f,
                    IsMandatory = true
                });
            }
        }

        /// <summary>Tracks Stable Cannon 60x10 line hazards triggered by MapEffect 0x08..0x0A.</summary>
        private sealed class StableCannonComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint AidStableCannon = 23700u;
            private const int MaxCannons = 3;

            private struct CannonEntry
            {
                public Vector2 OriginXZ;
                public float EndSec;
                public uint HazardId;
            }

            private readonly CannonEntry[] _aoes = new CannonEntry[MaxCannons];
            private int _count;

            public override void Reset()
            {
                Array.Clear(_aoes, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidStableCannon);

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.State == 0x00200010u && mapEffect.Index is >= (byte)0x08 and <= (byte)0x0A && _count < MaxCannons)
                {
                    _aoes[_count] = new CannonEntry
                    {
                        OriginXZ = new Vector2(-185f + (10f * (mapEffect.Index - 0x08)), 28.3f),
                        EndSec = mapEffect.ObservedAtSec + 12.1f,
                        HazardId = 0x132A00u + mapEffect.Index
                    };
                    _count++;
                }
                else if (mapEffect.Index == 0x0D && mapEffect.State == 0x00020001u)
                {
                    Array.Clear(_aoes, 0, _count);
                    _count = 0;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidStableCannon)
                {
                    Array.Clear(_aoes, 0, _count);
                    _count = 0;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _aoes[i].EndSec + 1.5f)
                    {
                        var remaining = _count - i - 1;
                        if (remaining > 0)
                            Array.Copy(_aoes, i + 1, _aoes, i, remaining);
                        _aoes[--_count] = default;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var aoe = ref _aoes[i];
                    var spec = HazardSpec.Rect(aoe.OriginXZ, 0f, 60f, 5f, world.NowSec, aoe.EndSec, id: aoe.HazardId, dangerWeight: 2.5f, actionId: AidStableCannon);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        /// <summary>Tracks moving Magitek Missiles (0x31B2) as forward 10y radius-1 capsules plus immediate circle cores.</summary>
        private sealed class MagitekMissileComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint OidMagitekMissile = 0x31B2u;
            private const uint AidExplosiveForce = 23704u;
            private const float CapsuleRadiusYalms = 1f;
            private const float CapsuleLengthYalms = 10f;
            private const int MaxMissiles = 24;

            private readonly ulong[] _explodedIds = new ulong[MaxMissiles];
            private int _explodedCount;

            public override void Reset()
            {
                Array.Clear(_explodedIds, 0, _explodedCount);
                _explodedCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidExplosiveForce);

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidExplosiveForce)
                    return;
                for (var i = 0; i < _explodedCount; i++)
                {
                    if (_explodedIds[i] == caster.EntityId)
                        return;
                }
                if (_explodedCount < MaxMissiles)
                    _explodedIds[_explodedCount++] = caster.EntityId;
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidMagitekMissile)
                    return;
                for (var i = _explodedCount - 1; i >= 0; i--)
                {
                    if (_explodedIds[i] == actor.EntityId)
                    {
                        var remaining = _explodedCount - i - 1;
                        if (remaining > 0)
                            Array.Copy(_explodedIds, i + 1, _explodedIds, i, remaining);
                        _explodedIds[--_explodedCount] = 0UL;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var m = ref world.Actors[i];
                    if (m.DataId != OidMagitekMissile || m.IsDead || IsExploded(m.EntityId))
                        continue;

                    var dir = MechanicsMath.DirectionFromFacing(m.FacingRad);
                    var idBase = 0x132B0000u ^ unchecked((uint)m.EntityId);
                    sink.SubmitHazard(new HazardSpec
                    {
                        Id = idBase,
                        ActionId = AidExplosiveForce,
                        Shape = HazardShape.Capsule,
                        Certainty = HazardCertainty.DeterministicStatic,
                        OriginXZ = m.PosXZ,
                        SecondaryXZ = m.PosXZ + (dir * CapsuleLengthYalms),
                        Param1 = CapsuleRadiusYalms,
                        OwnerEntityId = m.EntityId,
                        TargetPartyMask = PartyBitMask.All8,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 1.1f,
                        DangerWeight = 2f
                    });
                    sink.SubmitHazard(HazardSpec.Circle(m.PosXZ, CapsuleRadiusYalms, world.NowSec, world.NowSec + 0.35f, ownerEntityId: m.EntityId, id: idBase ^ 1u, dangerWeight: 3f, actionId: AidExplosiveForce));
                }
            }

            private bool IsExploded(ulong entityId)
            {
                for (var i = 0; i < _explodedCount; i++)
                {
                    if (_explodedIds[i] == entityId)
                        return true;
                }
                return false;
            }
        }
    }

    private sealed class D131AmhulukModule : EncounterModule
    {
        private const float DegToRad = MathF.PI / 180f;
        private static readonly Vector2 ArenaCenterXZ = new(-520f, 145f);
        private static readonly Vector2 FirstRodXZ = new(-538.53015f, 137.31409f);

        private static ArenaBoundsSpec BuildArena()
        {
            var cutouts = new ArenaCutout[10];
            cutouts[0] = ArenaCutout.Circle(FirstRodXZ, 1.5f);
            for (var i = 1; i < 8; i++)
                cutouts[i] = ArenaCutout.Circle(RotateAroundOrigin(i * 45f, ArenaCenterXZ, FirstRodXZ), 1.5f);

            cutouts[8] = ArenaCutout.Rect(new Vector2(-540f, 145.0004f), 8.75f, 1.25f, 89.98f * DegToRad);
            cutouts[9] = ArenaCutout.Rect(new Vector2(-500f, 145f), 1.25f, 20f, 0f);
            return ArenaBoundsSpec.CustomMultiDiff(ArenaCenterXZ, 19.5f, 0f, cutouts);
        }

        private static Vector2 RotateAroundOrigin(float degrees, Vector2 origin, Vector2 point)
        {
            var (sin, cos) = MathF.SinCos(degrees * DegToRad);
            var dx = point.X - origin.X;
            var dz = point.Y - origin.Y;
            return new Vector2(origin.X + ((cos * dx) - (sin * dz)), origin.Y + ((sin * dx) + (cos * dz)));
        }

        public D131AmhulukModule()
            : base(BuildArena())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D13Paglthan/D131Amhuluk.cs
            ActivatePersistentComponent(new WideBlasterSpikeFlailComponent(this));
            ActivatePersistentComponent(new ShockComponent(this));
            ActivatePersistentComponent(new LightningBoltComponent(this));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 23630u, StatusId = 0u, HeadmarkerId = 218u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 23629u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Tracks Wide Blaster (24773) front 120-deg cone followed 2.6s later by rear Spike Flail (23631) 60-deg cone.</summary>
        private sealed class WideBlasterSpikeFlailComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint AidWideBlaster = 24773u;
            private const uint AidSpikeFlail = 23631u;
            private const int MaxAoes = 4;

            private struct ConeEntry
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float RangeYalms;
                public float HalfAngleRad;
                public float EndSec;
                public uint HazardId;
            }

            private readonly ConeEntry[] _aoes = new ConeEntry[MaxAoes];
            private int _count;

            public override void Reset()
            {
                Array.Clear(_aoes, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidWideBlaster);
                sink.RegisterOwnedActionId(AidSpikeFlail);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidWideBlaster || _count > MaxAoes - 2)
                    return;

                var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
                _aoes[_count++] = new ConeEntry
                {
                    OriginXZ = caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    RangeYalms = 26f,
                    HalfAngleRad = 60f * DegToRad,
                    EndSec = castEnd,
                    HazardId = AidWideBlaster
                };
                _aoes[_count++] = new ConeEntry
                {
                    OriginXZ = caster.PosXZ,
                    FacingRad = MechanicsMath.NormalizeSignedAngle(cast.RotationRad + MathF.PI),
                    RangeYalms = 25f,
                    HalfAngleRad = 30f * DegToRad,
                    EndSec = castEnd + 2.6f,
                    HazardId = AidSpikeFlail
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count > 0 && cast.ActionId is AidWideBlaster or AidSpikeFlail)
                {
                    _count--;
                    if (_count > 0)
                        Array.Copy(_aoes, 1, _aoes, 0, _count);
                    _aoes[_count] = default;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                while (_count > 0 && world.NowSec > _aoes[0].EndSec + 1.5f)
                {
                    _count--;
                    if (_count > 0)
                        Array.Copy(_aoes, 1, _aoes, 0, _count);
                    _aoes[_count] = default;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var aoe = ref _aoes[i];
                    var weight = i == 0 && _count > 1 ? 2.5f : (i == 0 ? 2f : 1f);
                    var spec = HazardSpec.Cone(aoe.OriginXZ, aoe.FacingRad, aoe.RangeYalms, aoe.HalfAngleRad, MathF.Max(world.NowSec, aoe.EndSec - 0.5f), aoe.EndSec, id: aoe.HazardId, dangerWeight: weight, actionId: aoe.HazardId);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        /// <summary>Tracks Ball of Levin (0x31A2, R5) and Supercharged Levin (0x31A3, R10) orb explosions.</summary>
        private sealed class ShockComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint OidSmallOrb = 0x31A2u;
            private const uint OidLargeOrb = 0x31A3u;
            private const uint AidShockSmall = 23634u;
            private const uint AidShockLarge = 23635u;
            private const int MaxOrbs = 16;

            private struct OrbEntry
            {
                public ulong EntityId;
                public uint ActionId;
                public Vector2 OriginXZ;
                public float RadiusYalms;
                public float EndSec;
            }

            private readonly OrbEntry[] _aoes = new OrbEntry[MaxOrbs];
            private int _count;
            private int _numCasts;
            private bool _firstWave = true;

            public override void Reset()
            {
                Array.Clear(_aoes, 0, _count);
                _count = 0;
                _numCasts = 0;
                _firstWave = true;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidShockSmall);
                sink.RegisterOwnedActionId(AidShockLarge);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                float radius;
                uint actionId;
                if (actor.DataId == OidSmallOrb)
                {
                    radius = 5f;
                    actionId = AidShockSmall;
                }
                else if (actor.DataId == OidLargeOrb)
                {
                    radius = 10f;
                    actionId = AidShockLarge;
                }
                else
                    return;

                if (_count >= MaxOrbs)
                    return;

                _aoes[_count++] = new OrbEntry
                {
                    EntityId = actor.EntityId,
                    ActionId = actionId,
                    OriginXZ = actor.PosXZ,
                    RadiusYalms = radius,
                    EndSec = nowSec + 3.7f
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AidShockSmall or AidShockLarge))
                    return;

                var targetCasts = _firstWave ? 72 : 30;
                if (++_numCasts >= targetCasts)
                {
                    Array.Clear(_aoes, 0, _count);
                    _count = 0;
                    _numCasts = 0;
                    _firstWave = false;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _aoes[i].EndSec + 10f)
                    {
                        var remaining = _count - i - 1;
                        if (remaining > 0)
                            Array.Copy(_aoes, i + 1, _aoes, i, remaining);
                        _aoes[--_count] = default;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var aoe = ref _aoes[i];
                    var endSec = MathF.Max(world.NowSec + 0.5f, aoe.EndSec);
                    var spec = HazardSpec.Circle(aoe.OriginXZ, aoe.RadiusYalms, MathF.Max(world.NowSec, endSec - 0.5f), endSec, ownerEntityId: aoe.EntityId, id: 0x131E0000u ^ unchecked((uint)aoe.EntityId), dangerWeight: 2f, actionId: aoe.ActionId);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        /// <summary>Tracks Lightning Rod status (2574) baits (R10) and guides baited players to the nearest free rod (R4).</summary>
        private sealed class LightningBoltComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint OidLightningRod = 0x31B6u;
            private const uint SidLightningRod = 2574u;
            private const uint AidLightningBolt = 23628u;
            private const float BoltRadiusYalms = 10f;
            private const float RodPassRadiusYalms = 4f;
            private const int MaxBaits = 12;

            private readonly ulong[] _baitIds = new ulong[MaxBaits];
            private int _baitCount;
            private float _endSec;

            public override void Reset()
            {
                Array.Clear(_baitIds, 0, _baitCount);
                _baitCount = 0;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidLightningBolt);

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId != SidLightningRod)
                    return;

                if (_endSec <= 0f)
                    _endSec = nowSec + 10.8f;

                for (var i = 0; i < _baitCount; i++)
                {
                    if (_baitIds[i] == actor.EntityId)
                        return;
                }
                if (_baitCount < MaxBaits)
                    _baitIds[_baitCount++] = actor.EntityId;
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId != SidLightningRod)
                    return;

                for (var i = _baitCount - 1; i >= 0; i--)
                {
                    if (_baitIds[i] == actor.EntityId)
                    {
                        var remaining = _baitCount - i - 1;
                        if (remaining > 0)
                            Array.Copy(_baitIds, i + 1, _baitIds, i, remaining);
                        _baitIds[--_baitCount] = 0UL;
                    }
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidLightningBolt)
                {
                    Array.Clear(_baitIds, 0, _baitCount);
                    _baitCount = 0;
                    _endSec = 0f;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_endSec > 0f && world.NowSec > _endSec + 2f)
                {
                    Array.Clear(_baitIds, 0, _baitCount);
                    _baitCount = 0;
                    _endSec = 0f;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_baitCount == 0 || _endSec <= 0f)
                    return;

                var selfId = world.Player.EntityId;
                var selfIsBait = false;

                for (var i = 0; i < _baitCount; i++)
                {
                    var id = _baitIds[i];
                    if (id == selfId)
                    {
                        selfIsBait = true;
                        continue;
                    }
                    if (!world.TryFindActor(id, out var target) || target.IsDead)
                        continue;

                    sink.SubmitHazard(HazardSpec.Circle(target.PosXZ, BoltRadiusYalms, world.NowSec, _endSec, HazardCertainty.AllyOwnedDynamic, id, AidLightningBolt ^ unchecked((uint)id), dangerWeight: 2f, actionId: AidLightningBolt));
                }

                if (!selfIsBait)
                    return;

                var playerPos = world.Player.PosXZ;
                var bestFound = false;
                var bestPos = Vector2.Zero;
                var bestDistSq = float.PositiveInfinity;

                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId != OidLightningRod || a.IsDead || IsBaitTarget(a.EntityId))
                        continue;

                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0x131F0000u ^ unchecked((uint)a.EntityId),
                        Kind = RadarMarkerKind.CircleRing,
                        PosXZ = a.PosXZ,
                        RadiusYalms = RodPassRadiusYalms,
                        Label = "ROD"
                    });

                    var distSq = Vector2.DistanceSquared(playerPos, a.PosXZ);
                    if (distSq < bestDistSq)
                    {
                        bestDistSq = distSq;
                        bestPos = a.PosXZ;
                        bestFound = true;
                    }
                }

                if (bestFound)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = bestPos,
                        RadiusYalms = RodPassRadiusYalms,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 8f,
                        StartSec = world.NowSec,
                        EndSec = _endSec,
                        IsMandatory = true
                    });
                }
            }

            private bool IsBaitTarget(ulong entityId)
            {
                for (var i = 0; i < _baitCount; i++)
                {
                    if (_baitIds[i] == entityId)
                        return true;
                }
                return false;
            }
        }
    }

    private sealed class D133LunarBahamutModule : EncounterModule
    {
        private const float DegToRad = MathF.PI / 180f;
        private const float ArenaRadius = 19.5f * 1.0030922f;

        private static readonly ArenaCutout[] WestDoorCutout =
        [
            ArenaCutout.Rect(new Vector2(775.84613f, -97.50571f), 9.5f, 1.775f, -89.5f * DegToRad)
        ];

        public D133LunarBahamutModule()
            : base(ArenaBoundsSpec.CustomMultiDiff(new Vector2(796.65f, -97.55f), ArenaRadius, 0f, WestDoorCutout))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D13Paglthan/D133LunarBahamut.cs
            ActivatePersistentComponent(new StackWithCastComponent(this, 23381u, 4f, repeatActionId: 23382u, repeatCount: 4, suppressHeadmarkerId: 305u, defaultDurationSec: 5f));
            ActivatePersistentComponent(new KanRhaiBaitComponent(this));
            ActivatePersistentComponent(new KanRhaiAoeComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23371u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 10f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23370u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 10f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23378u, HazardShape.Rect, 41f, 6f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 23373u, 5f, suppressHeadmarkerId: 23u, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23374u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23385u, HazardShape.Cone, 30f, 45f * DegToRad, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23368u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24667u, HazardShape.Circle, 2f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 23384u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 23367u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 23383u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Tracks Kan Rhai baitaway crosses (Icon 260, 15x3 cross) until KanRhaiVisual2 (23377).</summary>
        private sealed class KanRhaiBaitComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint IconKanRhai = 260u;
            private const uint AidKanRhaiVisual2 = 23377u;
            private const float CrossHalfLen = 15f;
            private const float CrossHalfWidth = 3f;
            private const float DurationSec = 5.6f;
            private const int MaxBaits = 4;

            private struct BaitEntry
            {
                public ulong TargetId;
                public float StartSec;
                public float EndSec;
            }

            private readonly BaitEntry[] _baits = new BaitEntry[MaxBaits];
            private int _count;

            public override void Reset()
            {
                Array.Clear(_baits, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconKanRhai);
                sink.RegisterOwnedActionId(AidKanRhaiVisual2);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != IconKanRhai || targetEntityId == 0UL || _count >= MaxBaits)
                    return;

                _baits[_count++] = new BaitEntry
                {
                    TargetId = targetEntityId,
                    StartSec = nowSec,
                    EndSec = nowSec + DurationSec
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidKanRhaiVisual2)
                {
                    Array.Clear(_baits, 0, _count);
                    _count = 0;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _baits[i].EndSec + 1f)
                    {
                        var remaining = _count - i - 1;
                        if (remaining > 0)
                            Array.Copy(_baits, i + 1, _baits, i, remaining);
                        _baits[--_count] = default;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var selfId = world.Player.EntityId;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var b = ref _baits[i];
                    if (b.TargetId == selfId)
                        continue;
                    if (!world.TryFindActor(b.TargetId, out var target) || target.IsDead)
                        continue;

                    sink.SubmitHazard(HazardSpec.Cross(target.PosXZ, 0f, CrossHalfLen, CrossHalfWidth, b.StartSec, b.EndSec, HazardCertainty.AllyOwnedDynamic, b.TargetId, IconKanRhai ^ unchecked((uint)b.TargetId), dangerWeight: 2f, actionId: AidKanRhaiVisual2));
                }
            }
        }

        /// <summary>Tracks lingering Kan Rhai cross beams (pairs of 30x6 rects) spawned on KanRhaiVisual2 (23377).</summary>
        private sealed class KanRhaiAoeComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint AidKanRhai = 23376u;
            private const uint AidKanRhaiVisual2 = 23377u;
            private const float RectLengthYalms = 30f;
            private const float RectHalfWidthYalms = 3f;
            private const int MaxAoes = 8;

            private struct BeamEntry
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float SpawnSec;
                public uint HazardId;
            }

            private readonly BeamEntry[] _aoes = new BeamEntry[MaxAoes];
            private int _count;
            private int _numCasts;

            public override void Reset()
            {
                Array.Clear(_aoes, 0, _count);
                _count = 0;
                _numCasts = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidKanRhai);
                sink.RegisterOwnedActionId(AidKanRhaiVisual2);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidKanRhai)
                {
                    if (_count > 0 && ++_numCasts >= _count * 10)
                    {
                        Array.Clear(_aoes, 0, _count);
                        _count = 0;
                        _numCasts = 0;
                    }
                }
                else if (cast.ActionId == AidKanRhaiVisual2 && _count <= MaxAoes - 2)
                {
                    var pos = caster.PosXZ;
                    // Angle 0 points South (0, +1) -> origin shifted North by 15y; Angle +90 points East (+1, 0) -> shifted West by 15y.
                    var angle1 = -0.003f * DegToRad;
                    var pos1 = pos - (MechanicsMath.DirectionFromFacing(angle1) * 15f);
                    var angle2 = 89.999f * DegToRad;
                    var pos2 = pos - (MechanicsMath.DirectionFromFacing(angle2) * 15f);

                    _aoes[_count] = new BeamEntry { OriginXZ = pos1, FacingRad = angle1, SpawnSec = nowSec, HazardId = 0x133A00u + (uint)_count };
                    _count++;
                    _aoes[_count] = new BeamEntry { OriginXZ = pos2, FacingRad = angle2, SpawnSec = nowSec, HazardId = 0x133A00u + (uint)_count };
                    _count++;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _aoes[i].SpawnSec + 10f)
                    {
                        var remaining = _count - i - 1;
                        if (remaining > 0)
                            Array.Copy(_aoes, i + 1, _aoes, i, remaining);
                        _aoes[--_count] = default;
                    }
                }
                if (_count == 0)
                    _numCasts = 0;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var aoe = ref _aoes[i];
                    var spec = HazardSpec.Rect(aoe.OriginXZ, aoe.FacingRad, RectLengthYalms, RectHalfWidthYalms, world.NowSec, world.NowSec + 1f, id: aoe.HazardId, dangerWeight: 2.5f, actionId: AidKanRhai);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }
}
