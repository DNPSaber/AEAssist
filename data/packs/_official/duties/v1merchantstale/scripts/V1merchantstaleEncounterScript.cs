using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.V1merchantstale;

/// <summary>
/// Encounter script for duty 'v1merchantstale' (CFC 1066, Territory 1315).
/// Ported from BossModReborn Dawntrail/Variant/V1MerchantsTale modules (8 bosses).
/// </summary>
public sealed class V1merchantstaleEncounterScript : MultiBossEncounterScript
{
    public const string Key = "v1merchantstale";
    public const uint MapTerritoryId = 1315u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public V1merchantstaleEncounterScript()
    {
        RegisterBoss(new V10RukhkhModule(), [0x4AD5u]);
        RegisterBoss(new V11GenieModule(), [0x4867u]);
        RegisterBoss(new V12PariOfPlentyModule(), [0x4A68u]);
        RegisterBoss(new V13DaryaTheSeamaidModule(), [0x4A8Fu]);
        RegisterBoss(new V14LoneSwordmasterModule(), [0x4B12u]);
        RegisterBoss(new V15DeadlyDandanModule(), [0x4ACFu]);
        RegisterBoss(new V07StonePuppetModule(), [0x4ABCu]);
        RegisterBoss(new V08YawningMawModule(), [0x4AB2u]);
    }

    // --- Shared Helpers ---

    private static float RayCircleExitDistance(Vector2 rayOrigin, Vector2 dirUnit, Vector2 circleCenter, float radius)
    {
        var offset = rayOrigin - circleCenter;
        var halfB = Vector2.Dot(offset, dirUnit);
        var halfDSq = (halfB * halfB) - offset.LengthSquared() + (radius * radius);
        if (halfDSq < 0f)
            return -1f;
        var t = -halfB + MathF.Sqrt(halfDSq);
        return t >= 0f ? t : -1f;
    }

    private static bool PointInForwardRect(Vector2 point, Vector2 origin, float facingRad, float lengthFront, float halfWidth)
    {
        var dir = MechanicsMath.DirectionFromFacing(facingRad);
        var right = new Vector2(-dir.Y, dir.X);
        var rel = point - origin;
        var forward = Vector2.Dot(rel, dir);
        var side = Vector2.Dot(rel, right);
        return forward >= 0f && forward <= lengthFront && MathF.Abs(side) <= halfWidth;
    }

    private static bool TryFindLiveActor(in EncounterWorldView world, ulong entityId, out EncounterActor actor)
    {
        if (world.TryFindActor(entityId, out actor) && !actor.IsDead)
            return true;
        actor = default;
        return false;
    }

    // --- Boss 1: V10Rukhkh ---

    private sealed class V10RukhkhModule : EcsEncounterModule
    {
        private static readonly Vector2 ArenaCenter1 = new(-635f, -415f);
        private static readonly Vector2 ArenaCenter2 = new(5f, -530f);
        private const ushort ModIdAltArena = 10;
        private const short ModPrioAltArena = 20;

        public V10RukhkhModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenter1, 17.5f))
        {
            RegisterComponents();
        }

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Circle(ArenaCenter1, 17.5f));
            b.SimpleAoe(45765u, HazardShape.Circle, 11f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(45763u, HazardShape.Cone, 40f, 0.7853982f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(46957u, HazardShape.Cone, 20f, 0.2617994f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(46958u, HazardShape.Cone, 20f, 0.2617994f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(45752u, HazardShape.Cone, 20f, 0.3926991f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(46836u, HazardShape.Cone, 20f, 0.3926991f, origin: AoeOriginSource.CastLocation);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 45764u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 45748u, severity: 3, hintCode: "raidwide");
        }

        internal void SetArenaModifierSynced(ushort modifierId, short priority, ArenaModifierOp op, in ArenaBoundsSpec bounds, float requiredPlayerYBelow = float.NaN)
        {
            SetArenaModifier(modifierId, priority, op, in bounds, requiredPlayerYBelow);
            TriggerRuleSystem.UpsertArenaModifier(MechWorld, modifierId, priority, op, in bounds, requiredPlayerYBelow);
            MechWorld.FlushDestroyQueue();
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        internal void ClearArenaModifierSynced(ushort modifierId)
        {
            ClearArenaModifier(modifierId);
            var idx = MechWorld.ArenaModifiers.FindByModifierId(modifierId);
            if (idx >= 0)
            {
                MechWorld.MarkDestroyBySlot(MechWorld.ArenaModifiers.DenseToSlot[idx]);
                MechWorld.FlushDestroyQueue();
            }
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: Dawntrail/Variant/V1MerchantsTale/V10Rukhkh/V10Rukhkh.cs
            ActivatePersistentComponent(new RukhkhBoundsComponent(this, ArenaCenter1, ArenaCenter2, 17.5f));
            ActivatePersistentComponent(new FallingRockComponent(this));
            ActivatePersistentComponent(new BigBurstComponent(this));
            ActivatePersistentComponent(new WindborneSeedsComponent(this));
            ActivatePersistentComponent(new DryTyphoonHintComponent(this));
            ActivatePersistentComponent(new SonicHowlComponent(this));
            ActivatePersistentComponent(new SandBurstComponent(this));
        }

        private sealed class RukhkhBoundsComponent : EncounterComponent
        {
            private readonly ArenaBoundsSpec _bounds2;
            private bool _usingAlt;

            public RukhkhBoundsComponent(EncounterModule module, Vector2 center1, Vector2 center2, float radius)
                : base(module)
            {
                _ = center1;
                _bounds2 = ArenaBoundsSpec.Circle(center2, radius);
            }

            public override void Reset()
            {
                _usingAlt = false;
                if (Module is V10RukhkhModule ecs)
                    ecs.ClearArenaModifierSynced(ModIdAltArena);
            }

            public override void Update(in EncounterWorldView world)
            {
                if (!world.HasPrimaryBoss || Module is not V10RukhkhModule ecs)
                    return;
                var useAlt = world.PrimaryBoss.PositionYalms.X >= -500f;
                if (useAlt == _usingAlt)
                    return;
                _usingAlt = useAlt;
                if (useAlt)
                    ecs.SetArenaModifierSynced(ModIdAltArena, ModPrioAltArena, ArenaModifierOp.ReplaceOuter, in _bounds2);
                else
                    ecs.ClearArenaModifierSynced(ModIdAltArena);
            }
        }

        private sealed class FallingRockComponent : EncounterComponent
        {
            private const uint AidFallingRock = 45759u;
            private const float InitialZ = -545f;
            private const float WestFacingRad = -MathF.PI * 0.5f;

            private readonly float[] _rowStartSec = new float[6];
            private readonly bool[] _rowActive = new bool[6];
            private int _activeCount;
            private int _hitCounter;

            public FallingRockComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_rowActive, 0, _rowActive.Length);
                Array.Clear(_rowStartSec, 0, _rowStartSec.Length);
                _activeCount = 0;
                _hitCounter = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidFallingRock);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index <= 5 && mapEffect.State == 0x00020001u)
                {
                    if (!_rowActive[mapEffect.Index])
                    {
                        _rowActive[mapEffect.Index] = true;
                        _rowStartSec[mapEffect.Index] = mapEffect.ObservedAtSec;
                        _activeCount++;
                    }
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidFallingRock)
                    return;
                _hitCounter++;
                if (_hitCounter >= 12)
                    Reset();
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_activeCount == 0)
                    return;
                for (var i = 0; i < 6; i++)
                {
                    if (_rowActive[i] && world.NowSec > _rowStartSec[i] + 15f)
                    {
                        _rowActive[i] = false;
                        _rowStartSec[i] = 0f;
                        _activeCount--;
                    }
                }
                if (_activeCount == 0)
                    _hitCounter = 0;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_activeCount == 0)
                    return;
                for (var i = 0; i < 6; i++)
                {
                    if (!_rowActive[i])
                        continue;
                    var origin = new Vector2(25f, InitialZ + (i * 6f));
                    var spec = HazardSpec.Rect(origin, WestFacingRad, 60f, 3f, world.NowSec, world.NowSec + 4f, id: AidFallingRock ^ (uint)(i + 1), actionId: AidFallingRock);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class BigBurstComponent : EncounterComponent
        {
            private const uint OidLargeExplosive = 0x4AD9u;
            private const uint AidBigBurst = 45758u;
            private const int MaxItems = 12;

            private readonly Vector2[] _positions = new Vector2[MaxItems];
            private readonly ulong[] _entityIds = new ulong[MaxItems];
            private int _count;

            public BigBurstComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_positions, 0, _count);
                Array.Clear(_entityIds, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidBigBurst);
            }

            public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
            {
                if (actor.DataId != OidLargeExplosive || timelineId != 0x1E46 || _count >= MaxItems)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_entityIds[i] == actor.EntityId)
                    {
                        _positions[i] = actor.PosXZ;
                        return;
                    }
                }
                _entityIds[_count] = actor.EntityId;
                _positions[_count] = actor.PosXZ;
                _count++;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidBigBurst)
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    var spec = HazardSpec.Circle(_positions[i], 13f, world.NowSec, world.NowSec + 4f, ownerEntityId: _entityIds[i], id: AidBigBurst ^ (uint)(i + 1), actionId: AidBigBurst);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class WindborneSeedsComponent : EncounterComponent
        {
            private const uint OidGrowball = 0x4ADAu;
            private const uint AidSeedsprout = 47234u;
            private const uint AidSyrupSpout = 45762u;
            private const int MaxSeeds = 16;

            private readonly Vector2[] _positions = new Vector2[MaxSeeds];
            private readonly ulong[] _entityIds = new ulong[MaxSeeds];
            private int _count;
            private bool _active;

            public WindborneSeedsComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_positions, 0, _count);
                Array.Clear(_entityIds, 0, _count);
                _count = 0;
                _active = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSyrupSpout);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidGrowball || _count >= MaxSeeds)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_entityIds[i] == actor.EntityId)
                    {
                        _positions[i] = actor.PosXZ;
                        return;
                    }
                }
                _entityIds[_count] = actor.EntityId;
                _positions[_count] = actor.PosXZ;
                _count++;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSeedsprout)
                    _active = true;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSyrupSpout)
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    var spec = HazardSpec.Circle(_positions[i], 9f, world.NowSec, world.NowSec + 4f, ownerEntityId: _entityIds[i], id: AidSyrupSpout ^ (uint)(i + 1), actionId: AidSyrupSpout);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class DryTyphoonHintComponent : EncounterComponent
        {
            private const uint AidFirst = 46957u;
            private const uint AidRest = 46958u;
            private const int MaxCasts = 24;

            private readonly ulong[] _casters = new ulong[MaxCasts];
            private readonly float[] _endSec = new float[MaxCasts];
            private int _count;

            public DryTyphoonHintComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_casters, 0, _count);
                Array.Clear(_endSec, 0, _count);
                _count = 0;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if ((cast.ActionId != AidFirst && cast.ActionId != AidRest) || _count >= MaxCasts)
                    return;
                _casters[_count] = caster.EntityId;
                _endSec[_count] = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                _count++;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidFirst && cast.ActionId != AidRest)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_casters[i] == caster.EntityId)
                    {
                        RemoveAt(i);
                        return;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _endSec[i] + 0.15f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count <= 4)
                    return;
                var spec = HazardSpec.Donut(Module.CurrentBounds.CenterXZ, 5f, 20f, world.NowSec, world.NowSec + 1.5f, id: AidFirst ^ 0xD0000001u, actionId: AidFirst);
                sink.SubmitHazard(in spec);
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                {
                    Array.Copy(_casters, index + 1, _casters, index, remaining);
                    Array.Copy(_endSec, index + 1, _endSec, index, remaining);
                }
                _count--;
            }
        }

        private sealed class SonicHowlComponent : EncounterComponent
        {
            private const uint AidBanishingFootstep = 45755u;
            private const uint AidSonicHowl = 45761u;

            private bool _hasInitial;
            private bool _hasEstimated;
            private Vector2 _estimatedXZ;
            private float _endSec;

            public SonicHowlComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _hasInitial = false;
                _hasEstimated = false;
                _estimatedXZ = Vector2.Zero;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSonicHowl);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!_hasInitial && cast.ActionId == AidBanishingFootstep)
                {
                    _hasInitial = true;
                    var center = Module.CurrentBounds.CenterXZ;
                    var dir = caster.PosXZ - center;
                    _estimatedXZ = center - dir;
                    _hasEstimated = true;
                    _endSec = nowSec + 8f;
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSonicHowl)
                {
                    _estimatedXZ = caster.PosXZ;
                    _hasEstimated = true;
                    _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSonicHowl)
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_hasEstimated)
                    return;
                var spec = HazardSpec.Circle(_estimatedXZ, 24f, world.NowSec, MathF.Max(world.NowSec + 0.5f, _endSec), id: AidSonicHowl, actionId: AidSonicHowl);
                sink.SubmitHazard(in spec);
            }
        }

        private sealed class SandBurstComponent : EncounterComponent
        {
            private const uint OidSandPearl = 0x4AD6u;
            private const uint AidSandPearlGrow = 45959u;
            private const uint AidSphereShatterSmall = 45749u;
            private const uint AidSphereShatterLarge = 45750u;
            private const int MaxPearls = 8;

            private struct PearlEntry
            {
                public ulong EntityId;
                public Vector2 PosXZ;
                public float Radius;
            }

            private readonly PearlEntry[] _pearls = new PearlEntry[MaxPearls];
            private int _count;

            public SandBurstComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_pearls, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSphereShatterSmall);
                sink.RegisterOwnedActionId(AidSphereShatterLarge);
            }

            public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
            {
                if (actor.DataId != OidSandPearl || timelineId != 0x11D1 || _count >= MaxPearls)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_pearls[i].EntityId == actor.EntityId)
                    {
                        _pearls[i].PosXZ = actor.PosXZ;
                        return;
                    }
                }
                _pearls[_count++] = new PearlEntry { EntityId = actor.EntityId, PosXZ = actor.PosXZ, Radius = 5f };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidSandPearlGrow)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_pearls[i].EntityId == cast.TargetEntityId)
                        _pearls[i].Radius = 17f;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSphereShatterSmall || cast.ActionId == AidSphereShatterLarge)
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var p = ref _pearls[i];
                    var spec = HazardSpec.Circle(p.PosXZ, p.Radius, world.NowSec, world.NowSec + 4f, ownerEntityId: p.EntityId, id: AidSphereShatterSmall ^ (uint)(i + 1), actionId: AidSphereShatterSmall);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }

    // --- Boss 2: V11Genie ---

    private sealed class V11GenieModule : EcsEncounterModule
    {
        private static readonly Vector2 ArenaCenter1 = new(-750f, -415f);
        private static readonly Vector2 ArenaCenter2 = new(160f, 787f);
        private const ushort ModIdAltArena = 10;
        private const short ModPrioAltArena = 20;

        public V11GenieModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenter1, 17.5f, 17.5f))
        {
            RegisterComponents();
        }

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenter1, 17.5f, 17.5f));
            b.SimpleAoe(44252u, HazardShape.Circle, 8f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(44344u, HazardShape.Rect, 36f, 2f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(44771u, HazardShape.Circle, 15f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(44821u, HazardShape.Circle, 15f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(44254u, HazardShape.Cone, 30f, 0.3926991f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(44255u, HazardShape.Cone, 30f, 0.3926991f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(45586u, HazardShape.Rect, 60f, 4f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(43349u, HazardShape.Rect, 36f, 3f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(43354u, HazardShape.Cone, 30f, 0.7853982f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(43353u, HazardShape.Cone, 30f, 1.5707964f, origin: AoeOriginSource.CastLocation);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 43344u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 43343u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 43346u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 43345u, severity: 3, hintCode: "raidwide");
        }

        internal void SetArenaModifierSynced(ushort modifierId, short priority, ArenaModifierOp op, in ArenaBoundsSpec bounds, float requiredPlayerYBelow = float.NaN)
        {
            SetArenaModifier(modifierId, priority, op, in bounds, requiredPlayerYBelow);
            TriggerRuleSystem.UpsertArenaModifier(MechWorld, modifierId, priority, op, in bounds, requiredPlayerYBelow);
            MechWorld.FlushDestroyQueue();
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        internal void ClearArenaModifierSynced(ushort modifierId)
        {
            ClearArenaModifier(modifierId);
            var idx = MechWorld.ArenaModifiers.FindByModifierId(modifierId);
            if (idx >= 0)
            {
                MechWorld.MarkDestroyBySlot(MechWorld.ArenaModifiers.DenseToSlot[idx]);
                MechWorld.FlushDestroyQueue();
            }
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: Dawntrail/Variant/V1MerchantsTale/V11Genie/V11Genie.cs
            ActivatePersistentComponent(new GenieBoundsComponent(this, ArenaCenter1, ArenaCenter2, 17.5f));
            ActivatePersistentComponent(new ExaflareComponent(this, 44261u, 44265u, radiusYalms: 6f, stepDistanceYalms: 8f, intervalSec: 2.3f, totalExplosions: 5));
            ActivatePersistentComponent(new VoyageComponent(this));
        }

        private sealed class GenieBoundsComponent : EncounterComponent
        {
            private readonly ArenaBoundsSpec _bounds2;
            private bool _usingAlt;

            public GenieBoundsComponent(EncounterModule module, Vector2 center1, Vector2 center2, float halfSize)
                : base(module)
            {
                _ = center1;
                _bounds2 = ArenaBoundsSpec.Rect(center2, halfSize, halfSize);
            }

            public override void Reset()
            {
                _usingAlt = false;
                if (Module is V11GenieModule ecs)
                    ecs.ClearArenaModifierSynced(ModIdAltArena);
            }

            public override void Update(in EncounterWorldView world)
            {
                if (!world.HasPrimaryBoss || Module is not V11GenieModule ecs)
                    return;
                var useAlt = world.PrimaryBoss.PositionYalms.X >= -700f;
                if (useAlt == _usingAlt)
                    return;
                _usingAlt = useAlt;
                if (useAlt)
                    ecs.SetArenaModifierSynced(ModIdAltArena, ModPrioAltArena, ArenaModifierOp.ReplaceOuter, in _bounds2);
                else
                    ecs.ClearArenaModifierSynced(ModIdAltArena);
            }
        }

        private sealed class VoyageComponent : EncounterComponent
        {
            private const uint OidTracks = 0x1EBF6Cu;
            private const uint OidAirship = 0x4869u;
            private const uint AidVoyage = 47042u;
            private const uint SidAirshipState = 2056u;
            private const uint TetherChartCourse = 86u;
            private const float CrossOffsetShort = 3.78f;
            private const float CrossOffsetMiddle = 17.743f;
            private const int MaxRects = 12;

            private struct TrackRect
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float Length;
                public ulong ActorId;
                public float EndSec;
            }

            private readonly TrackRect[] _rects = new TrackRect[MaxRects];
            private int _count;
            private bool _isNorthShort;
            private bool _isNorth;

            public VoyageComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_rects, 0, _count);
                _count = 0;
                _isNorthShort = false;
                _isNorth = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidVoyage);
                sink.RegisterOwnedTetherId(TetherChartCourse);
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (actor.DataId == OidAirship && status.StatusId == SidAirshipState)
                {
                    Array.Clear(_rects, 0, _count);
                    _count = 0;
                }
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                if (actor.DataId != OidTracks)
                    return;
                var state = ((uint)param1 << 16) | param2;
                if (state == 0x00010002u)
                    _isNorthShort = true;
                else if (state == 0x00400020u)
                    _isNorthShort = false;
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId == TetherChartCourse)
                    _isNorth = source.PositionYalms.Z < Module.CurrentBounds.CenterXZ.Y;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidVoyage)
                    return;

                var centerZ = Module.CurrentBounds.CenterXZ.Y;
                var pos = caster.PosXZ;
                var rot = cast.RotationRad;
                var endSec = cast.EndSec > nowSec ? cast.EndSec + 10f : nowSec + 18.3f;

                if (MathF.Abs(pos.Y - centerZ) < 0.5f)
                {
                    AddRect(pos, rot, 40f, caster.EntityId, endSec);
                }
                else if (pos.Y < centerZ)
                {
                    if (_isNorth)
                    {
                        AddRect(pos, rot, 40f, caster.EntityId, endSec);
                    }
                    else
                    {
                        AddRect(pos, rot, _isNorthShort ? 8f : 20f, caster.EntityId, endSec);
                        var crossPos = pos + new Vector2(_isNorthShort ? CrossOffsetShort : CrossOffsetMiddle, -1.757f);
                        AddRect(crossPos, rot - (MathF.PI * 0.25f), 22f, caster.EntityId, endSec);
                    }
                }
                else
                {
                    if (_isNorth)
                    {
                        AddRect(pos, rot, _isNorthShort ? 20f : 8f, caster.EntityId, endSec);
                        var crossPos = pos + new Vector2(_isNorthShort ? CrossOffsetMiddle : CrossOffsetShort, 1.757f);
                        AddRect(crossPos, rot + (MathF.PI * 0.25f), 22f, caster.EntityId, endSec);
                    }
                    else
                    {
                        AddRect(pos, rot, 40f, caster.EntityId, endSec);
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _rects[i].EndSec)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var r = ref _rects[i];
                    var spec = HazardSpec.Rect(r.OriginXZ, r.FacingRad, r.Length, 6f, world.NowSec, r.EndSec, ownerEntityId: r.ActorId, id: AidVoyage ^ (uint)(i + 1), actionId: AidVoyage);
                    sink.SubmitHazard(in spec);
                }
            }

            private void AddRect(Vector2 origin, float facing, float length, ulong actorId, float endSec)
            {
                if (_count >= MaxRects)
                    return;
                _rects[_count++] = new TrackRect { OriginXZ = origin, FacingRad = facing, Length = length, ActorId = actorId, EndSec = endSec };
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_rects, index + 1, _rects, index, remaining);
                _count--;
            }
        }
    }

    // --- Boss 3: V12PariOfPlenty ---

    private sealed class V12PariOfPlentyModule : EcsEncounterModule
    {
        public V12PariOfPlentyModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-760f, -805f), 20f, 20f))
        {
            RegisterComponents();
        }

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-760f, -805f), 20f, 20f));
            b.SimpleAoe(45486u, HazardShape.Circle, 8f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(45512u, HazardShape.Circle, 12f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(45510u, HazardShape.Circle, 12f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(45498u, HazardShape.Cross, 40f, 5f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(46809u, HazardShape.Cross, 40f, 5f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(45919u, HazardShape.Rect, 40f, 2f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(45460u, HazardShape.Rect, 40f, 2f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(45918u, HazardShape.Rect, 40f, 2f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(45459u, HazardShape.Rect, 40f, 2f, origin: AoeOriginSource.CastLocation);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 45489u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 45480u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 45515u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: Dawntrail/Variant/V1MerchantsTale/V12PariOfPlenty/V12PariOfPlenty.cs
            ActivatePersistentComponent(new ThievesWeavesComponent(this));
            ActivatePersistentComponent(new StrongWindComponent(this));
            ActivatePersistentComponent(new GaleForceComponent(this));
            ActivatePersistentComponent(new WheelOfFireflightComponent(this));
            ActivatePersistentComponent(new CarpetRideComponent(this));
        }

        private sealed class CarpetRideComponent : EncounterComponent
        {
            private const uint OidHelper4A75 = 0x4A75u;
            private const uint TetherFireflight = 355u;
            private const uint AidCarpetRide = 45424u;
            private const uint AidSunCirclet = 45446u;
            private const int MaxEntries = 8;

            private struct RideEntry
            {
                public bool IsDonut;
                public bool PendingResolve;
                public ulong PendingTargetId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float Length;
                public float ActivateAtSec;
            }

            private readonly RideEntry[] _entries = new RideEntry[MaxEntries];
            private int _count;
            private int _rectsAdded;
            private int _tethersSeen;
            private Vector2 _nextLandingXZ;
            private float _firstActivationSec;

            public CarpetRideComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
                _rectsAdded = 0;
                _tethersSeen = 0;
                _nextLandingXZ = Vector2.Zero;
                _firstActivationSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidCarpetRide);
                sink.RegisterOwnedActionId(AidSunCirclet);
                sink.RegisterOwnedTetherId(TetherFireflight);
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if ((tether.TetherId != 0u && tether.TetherId != TetherFireflight) || _count >= MaxEntries || source.DataId != OidHelper4A75)
                    return;

                if (_firstActivationSec <= 0f)
                    _firstActivationSec = nowSec + 11.25f;

                var activation = _firstActivationSec + (2f * _tethersSeen++);
                _entries[_count++] = new RideEntry
                {
                    PendingResolve = true,
                    PendingTargetId = tether.TargetEntityId,
                    ActivateAtSec = activation
                };
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (!_entries[i].PendingResolve)
                        continue;

                    if (!world.TryFindActor(_entries[i].PendingTargetId, out var target))
                    {
                        RemoveAt(i--);
                        continue;
                    }

                    var initial = _rectsAdded == 0 ? Module.CurrentBounds.CenterXZ : _nextLandingXZ;
                    var landing = target.PosXZ;
                    _nextLandingXZ = landing;
                    _rectsAdded++;
                    var delta = landing - initial;
                    _entries[i].PendingResolve = false;
                    _entries[i].OriginXZ = initial;
                    _entries[i].Length = delta.Length();
                    _entries[i].FacingRad = MechanicsMath.FacingFromDirection(delta);

                    if (_rectsAdded == 3 && _count < MaxEntries)
                    {
                        _entries[_count++] = new RideEntry
                        {
                            IsDonut = true,
                            OriginXZ = landing,
                            ActivateAtSec = _entries[i].ActivateAtSec + 2.75f
                        };
                    }
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidCarpetRide)
                {
                    if (_count > 0)
                        RemoveAt(0);
                }
                else if (cast.ActionId == AidSunCirclet)
                {
                    Reset();
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    if (e.PendingResolve)
                        continue;
                    var id = (e.IsDonut ? AidSunCirclet : AidCarpetRide) ^ (uint)(i + 1);
                    var endSec = MathF.Max(world.NowSec + 0.5f, e.ActivateAtSec);
                    var spec = e.IsDonut
                        ? HazardSpec.Donut(e.OriginXZ, 7.7f, 60f, world.NowSec, endSec, id: id, actionId: AidSunCirclet)
                        : HazardSpec.Rect(e.OriginXZ, e.FacingRad, e.Length, 5f, world.NowSec, endSec, id: id, actionId: AidCarpetRide);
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

        private sealed class WheelOfFireflightComponent : EncounterComponent
        {
            private const uint AidLeftTwo = 45919u;
            private const uint AidLeftThree = 45460u;
            private const uint AidRightTwo = 45918u;
            private const uint AidRightThree = 45459u;
            private const uint IconTurnRight = 624u;
            private const uint IconTurnLeft = 625u;
            private const uint IconTurnRRight = 644u;
            private const uint IconTurnRLeft = 645u;
            private const uint AidWheel1 = 45455u;
            private const uint AidWheel2 = 45456u;
            private const uint AidWheel3 = 45457u;
            private const uint AidWheel4 = 45458u;
            private const int MaxCones = 8;

            private readonly float[] _rotations = new float[MaxCones];
            private int _count;
            private bool _startLeft;
            private float _currentRotRad;
            private uint _prevIcon;

            public WheelOfFireflightComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_rotations, 0, _count);
                _count = 0;
                _startLeft = false;
                _currentRotRad = 0f;
                _prevIcon = 0u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidWheel1);
                sink.RegisterOwnedActionId(AidWheel2);
                sink.RegisterOwnedActionId(AidWheel3);
                sink.RegisterOwnedActionId(AidWheel4);
                sink.RegisterOwnedHeadmarkerId(IconTurnRight);
                sink.RegisterOwnedHeadmarkerId(IconTurnLeft);
                sink.RegisterOwnedHeadmarkerId(IconTurnRRight);
                sink.RegisterOwnedHeadmarkerId(IconTurnRLeft);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidLeftTwo || cast.ActionId == AidLeftThree)
                    _startLeft = true;
                else if (cast.ActionId == AidRightTwo || cast.ActionId == AidRightThree)
                    _startLeft = false;
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != IconTurnRight && iconId != IconTurnLeft && iconId != IconTurnRRight && iconId != IconTurnRLeft)
                    return;

                var isRight = iconId == IconTurnRight || iconId == IconTurnRRight;
                if (_prevIcon == 0u)
                    _currentRotRad = _startLeft ? (isRight ? MathF.PI : 0f) : (isRight ? 0f : MathF.PI);
                else if (_prevIcon == iconId)
                    _currentRotRad = MechanicsMath.NormalizeSignedAngle(_currentRotRad + MathF.PI);

                if (_count < MaxCones)
                    _rotations[_count++] = _currentRotRad;
                _prevIcon = iconId;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidWheel1 && cast.ActionId != AidWheel2 && cast.ActionId != AidWheel3 && cast.ActionId != AidWheel4)
                    return;
                if (_count <= 0)
                    return;

                var remaining = _count - 1;
                if (remaining > 0)
                    Array.Copy(_rotations, 1, _rotations, 0, remaining);
                _count--;
                if (_count == 0)
                {
                    _currentRotRad = 0f;
                    _prevIcon = 0u;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;
                var center = Module.CurrentBounds.CenterXZ;
                sink.SubmitHazard(HazardSpec.Cone(center, _rotations[0], 40f, MathF.PI * 0.5f, world.NowSec, world.NowSec + 2f, id: AidWheel1, actionId: AidWheel1));
                sink.SubmitHazard(HazardSpec.Donut(center, 3f, 60f, world.NowSec, world.NowSec + 2f, id: AidWheel1 ^ 0xD0000002u, actionId: AidWheel1));
            }
        }

        private sealed class GaleForceComponent : EncounterComponent
        {
            private const uint AidGaleForce = 45513u;
            private const uint AidGaleCannon = 45514u;
            private const uint OidLegendaryBird1 = 0x4A88u;
            private const int MaxSprites = 16;

            private readonly Vector2[] _positions = new Vector2[MaxSprites];
            private readonly ulong[] _entityIds = new ulong[MaxSprites];
            private int _count;
            private bool _active;
            private bool _tracking;
            private ulong _birdEntityId;
            private float _cannonStartSec;
            private bool _hasPrevSample;
            private Vector2 _prevBirdPos;
            private float _prevBirdFacing;
            private int _stableFrames;

            public GaleForceComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_positions, 0, _count);
                Array.Clear(_entityIds, 0, _count);
                _count = 0;
                _active = false;
                _tracking = false;
                _birdEntityId = 0UL;
                _cannonStartSec = 0f;
                _hasPrevSample = false;
                _stableFrames = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidGaleForce);
                sink.RegisterOwnedActionId(AidGaleCannon);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidGaleForce && _count < MaxSprites)
                {
                    _active = false;
                    _entityIds[_count] = caster.EntityId;
                    _positions[_count] = caster.PosXZ;
                    _count++;
                }
                else if (cast.ActionId == AidGaleCannon)
                {
                    _tracking = true;
                    _birdEntityId = caster.EntityId;
                    _cannonStartSec = nowSec;
                    _hasPrevSample = false;
                    _stableFrames = 0;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (!_tracking || _birdEntityId == 0UL)
                    return;
                if (!world.TryFindActor(_birdEntityId, out var bird))
                    return;

                var pos = bird.PosXZ;
                var facing = bird.FacingRad;
                if (!_hasPrevSample)
                {
                    _prevBirdPos = pos;
                    _prevBirdFacing = facing;
                    _hasPrevSample = true;
                    _stableFrames = 0;
                    return;
                }

                var moved = Vector2.DistanceSquared(_prevBirdPos, pos) > 0.0001f
                    || MathF.Abs(MechanicsMath.AngleDelta(_prevBirdFacing, facing)) > 0.001f;
                _prevBirdPos = pos;
                _prevBirdFacing = facing;
                _stableFrames = moved ? 0 : _stableFrames + 1;

                if (_stableFrames < 2 && world.NowSec <= _cannonStartSec + 1.5f)
                    return;

                var write = 0;
                for (var i = 0; i < _count; i++)
                {
                    if (!PointInForwardRect(_positions[i], pos, facing, 35f, 5f))
                    {
                        _positions[write] = _positions[i];
                        _entityIds[write] = _entityIds[i];
                        write++;
                    }
                }
                _count = write;
                _tracking = false;
                _active = true;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidGaleForce)
                    Reset();
            }

            public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
            {
                if (actor.DataId == OidLegendaryBird1 && timelineId == 0x1E39)
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    sink.SubmitHazard(HazardSpec.Circle(_positions[i], 15f, world.NowSec, world.NowSec + 4f, ownerEntityId: _entityIds[i], id: AidGaleForce ^ (uint)(i + 1), actionId: AidGaleForce));
                }
            }
        }

        private sealed class StrongWindComponent : EncounterComponent
        {
            private const uint AidDirection = 46755u;
            private const uint AidFirst = 45508u;
            private const uint AidRest = 45509u;
            private const float StepDist = 6.4f;
            private const float CapsuleRadius = 22f;
            private const float CapsuleLength = 26f;
            private const int MaxSteps = 4;

            private readonly Vector2[] _starts = new Vector2[MaxSteps];
            private readonly Vector2[] _ends = new Vector2[MaxSteps];
            private int _count;

            public StrongWindComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_starts, 0, _count);
                Array.Clear(_ends, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidDirection);
                sink.RegisterOwnedActionId(AidFirst);
                sink.RegisterOwnedActionId(AidRest);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidDirection)
                    return;
                var dir = MechanicsMath.DirectionFromFacing(cast.RotationRad);
                _count = MaxSteps;
                for (var i = 0; i < MaxSteps; i++)
                {
                    var start = caster.PosXZ + (dir * (i * StepDist));
                    _starts[i] = start;
                    _ends[i] = start + (dir * CapsuleLength);
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidRest || _count <= 0)
                    return;
                var remaining = _count - 1;
                if (remaining > 0)
                {
                    Array.Copy(_starts, 1, _starts, 0, remaining);
                    Array.Copy(_ends, 1, _ends, 0, remaining);
                }
                _count--;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    sink.SubmitHazard(new HazardSpec
                    {
                        Id = AidDirection ^ (uint)(i + 1),
                        ActionId = AidDirection,
                        Shape = HazardShape.Capsule,
                        Certainty = HazardCertainty.DeterministicStatic,
                        OriginXZ = _starts[i],
                        SecondaryXZ = _ends[i],
                        Param1 = CapsuleRadius,
                        TargetPartyMask = PartyBitMask.All8,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 4f,
                        DangerWeight = 1f
                    });
                }
            }
        }

        private sealed class ThievesWeavesComponent : EncounterComponent
        {
            private const uint OidFieryBauble = 0x4A69u;
            private const uint AidStart = 45502u;
            private const uint AidCarpetCover = 45504u;
            private const uint AidUnravel = 45506u;
            private const uint AidBurningGleamShort = 45547u;
            private const int MaxItems = 12;

            private readonly Vector2[] _gems = new Vector2[MaxItems];
            private readonly Vector2[] _carpets = new Vector2[MaxItems];
            private int _gemCount;
            private int _carpetCount;
            private bool _start;
            private bool _active;
            private bool _hasSafeCarpet;
            private Vector2 _safeCarpetPos;

            public ThievesWeavesComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_gems, 0, _gemCount);
                Array.Clear(_carpets, 0, _carpetCount);
                _gemCount = 0;
                _carpetCount = 0;
                _start = false;
                _active = false;
                _hasSafeCarpet = false;
                _safeCarpetPos = Vector2.Zero;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidBurningGleamShort);
            }

            public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
            {
                if (!_start || actor.DataId != OidFieryBauble || timelineId != 0x11D3 || _gemCount >= MaxItems)
                    return;
                _gems[_gemCount++] = actor.PosXZ;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidStart)
                {
                    _start = true;
                }
                else if (cast.ActionId == AidCarpetCover)
                {
                    _start = false;
                    var pos = caster.PosXZ;
                    if (_carpetCount < MaxItems)
                        _carpets[_carpetCount++] = pos;
                    for (var i = 0; i < _gemCount; i++)
                    {
                        if (Vector2.DistanceSquared(pos, _gems[i]) <= 1f)
                            return;
                    }
                    _safeCarpetPos = pos;
                    _hasSafeCarpet = true;
                }
                else if (cast.ActionId == AidUnravel)
                {
                    _active = true;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidBurningGleamShort)
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || !_hasSafeCarpet)
                    return;
                for (var i = 0; i < _carpetCount; i++)
                {
                    if (Vector2.DistanceSquared(_carpets[i], _safeCarpetPos) <= 1f)
                        continue;
                    var snapped = new Vector2(MathF.Round(_carpets[i].X), MathF.Round(_carpets[i].Y));
                    sink.SubmitHazard(HazardSpec.Cross(snapped, 0f, 40f, 5f, world.NowSec, world.NowSec + 4f, id: AidBurningGleamShort ^ (uint)(i + 1), actionId: AidBurningGleamShort));
                }
            }
        }
    }

    // --- Boss 4: V13DaryaTheSeamaid ---

    private sealed class V13DaryaTheSeamaidModule : EcsEncounterModule
    {
        public V13DaryaTheSeamaidModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(375f, 530f), 20f, 20f))
        {
            RegisterComponents();
        }

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(375f, 530f), 20f, 20f));
            b.SimpleAoe(45800u, HazardShape.Circle, 5f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(47052u, HazardShape.Cone, 60f, 1.5707964f, origin: AoeOriginSource.CastLocation);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 45803u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: Dawntrail/Variant/V1MerchantsTale/V13DaryaTheSeamaid/V13DaryaTheSeamaid.cs
            ActivatePersistentComponent(new SirenSphereVoidzoneComponent(this));
            ActivatePersistentComponent(new BigWaveComponent(this));
            ActivatePersistentComponent(new ForcedMarchComponent(this, forwardStatusId: 2161u, marchDistanceYalms: 18f));
            ActivatePersistentComponent(new CeaselessCurrentComponent(this));
            ActivatePersistentComponent(new AquaSpearComponent(this));
            ActivatePersistentComponent(new HydrofallComponent(this));
            ActivatePersistentComponent(new EchoedSerenadeComponent(this));
            ActivatePersistentComponent(new SunkenTreasureComponent(this));
            ActivatePersistentComponent(new NearFarTideComponent(this));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 70f, 3f, actionId: 45802u, iconId: 471u, tetherId: 0u, isTankBuster: false));
        }

        private sealed class SirenSphereVoidzoneComponent : EncounterComponent
        {
            private const uint OidSirenSphere = 0x4A93u;

            public SirenSphereVoidzoneComponent(EncounterModule module) : base(module) { }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var actors = world.Actors;
                for (var i = 0; i < actors.Length; i++)
                {
                    ref readonly var a = ref actors[i];
                    if (a.DataId != OidSirenSphere || a.IsDead || a.RenderFlags != 0u || a.EventState == 7)
                        continue;
                    var id = OidSirenSphere ^ unchecked((uint)a.EntityId);
                    sink.SubmitHazard(HazardSpec.Circle(a.PosXZ, 2f, world.NowSec, world.NowSec + 1f, ownerEntityId: a.EntityId, id: id, dangerWeight: 5f));
                }
            }
        }

        private sealed class BigWaveComponent : EncounterComponent
        {
            private const uint AidBigWave = 45786u;
            private const uint AidAquaBall1 = 45787u;
            private const int MaxBalls = 16;

            private bool _kbActive;
            private Vector2 _kbOriginXZ;
            private float _kbFacingRad;
            private float _kbStartSec;
            private float _kbEndSec;

            private readonly Vector2[] _balls = new Vector2[MaxBalls];
            private readonly float[] _ballEndSec = new float[MaxBalls];
            private int _ballCount;

            public BigWaveComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _kbActive = false;
                Array.Clear(_balls, 0, _ballCount);
                Array.Clear(_ballEndSec, 0, _ballCount);
                _ballCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidBigWave);
                sink.RegisterOwnedActionId(AidAquaBall1);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidBigWave)
                {
                    _kbActive = true;
                    _kbOriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _kbFacingRad = cast.RotationRad;
                    _kbStartSec = nowSec;
                    _kbEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.5f;
                }
                else if (cast.ActionId == AidAquaBall1 && _ballCount < MaxBalls)
                {
                    _balls[_ballCount] = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _ballEndSec[_ballCount] = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.5f;
                    _ballCount++;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidBigWave)
                {
                    _kbActive = false;
                }
                else if (cast.ActionId == AidAquaBall1)
                {
                    Array.Clear(_balls, 0, _ballCount);
                    Array.Clear(_ballEndSec, 0, _ballCount);
                    _ballCount = 0;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_kbActive && world.NowSec > _kbEndSec + 0.15f)
                    _kbActive = false;
                for (var i = _ballCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _ballEndSec[i] + 0.15f)
                    {
                        var remaining = _ballCount - i - 1;
                        if (remaining > 0)
                        {
                            Array.Copy(_balls, i + 1, _balls, i, remaining);
                            Array.Copy(_ballEndSec, i + 1, _ballEndSec, i, remaining);
                        }
                        _ballCount--;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_kbActive)
                {
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Knockback,
                        OriginXZ = _kbOriginXZ,
                        DirectionRad = _kbFacingRad,
                        DistanceYalms = 36f,
                        StartSec = _kbStartSec,
                        EndSec = _kbEndSec,
                        IsRadial = false,
                        ImmuneCanNegate = true,
                        TargetPartyMask = PartyBitMask.All8
                    });
                }

                for (var i = 0; i < _ballCount; i++)
                {
                    sink.SubmitHazard(HazardSpec.Circle(_balls[i], 5f, world.NowSec, _ballEndSec[i], id: AidAquaBall1 ^ (uint)(i + 1), actionId: AidAquaBall1));
                }
            }
        }

        private sealed class CeaselessCurrentComponent : EncounterComponent
        {
            private const uint AidFirst = 45789u;
            private const uint AidRest = 45790u;
            private const int MaxLines = 12;

            private struct LineState
            {
                public Vector2 NextPosXZ;
                public Vector2 StepXZ;
                public float FacingRad;
                public float NextHitSec;
                public int ExplosionsLeft;
            }

            private readonly LineState[] _lines = new LineState[MaxLines];
            private int _count;

            public CeaselessCurrentComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_lines, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidFirst);
                sink.RegisterOwnedActionId(AidRest);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidFirst || _count >= MaxLines)
                    return;
                var roundedRot = MathF.Round(cast.RotationRad);
                var step = MechanicsMath.DirectionFromFacing(roundedRot) * 8f;
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                _lines[_count++] = new LineState
                {
                    NextPosXZ = caster.PosXZ,
                    StepXZ = step,
                    FacingRad = cast.RotationRad,
                    NextHitSec = endSec,
                    ExplosionsLeft = 5
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidFirst && cast.ActionId != AidRest)
                    return;
                var pos = caster.PosXZ;
                for (var i = 0; i < _count; i++)
                {
                    if (Vector2.DistanceSquared(_lines[i].NextPosXZ, pos) > 1f)
                        continue;
                    _lines[i].ExplosionsLeft--;
                    if (_lines[i].ExplosionsLeft <= 0)
                        RemoveAt(i);
                    else
                    {
                        _lines[i].NextPosXZ += _lines[i].StepXZ;
                        _lines[i].NextHitSec = nowSec + 2.1f;
                    }
                    return;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _lines[i].NextHitSec + 4.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var l = ref _lines[i];
                    var spec = HazardSpec.Rect(l.NextPosXZ, l.FacingRad, 4f, 20f, world.NowSec, MathF.Max(world.NowSec + 0.5f, l.NextHitSec), backLengthYalms: 4f, id: AidFirst ^ (uint)(i + 1), actionId: AidFirst);
                    sink.SubmitHazard(in spec);
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_lines, index + 1, _lines, index, remaining);
                _count--;
            }
        }

        private sealed class AquaSpearComponent : EncounterComponent
        {
            private const uint AidAquaSpear = 45784u;
            private const uint OidVoidzone = 0x1EBF1Eu;
            private const int MaxSpears = 16;

            private readonly Vector2[] _positions = new Vector2[MaxSpears];
            private int _count;

            public AquaSpearComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_positions, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidAquaSpear);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidAquaSpear && _count < MaxSpears)
                    _positions[_count++] = caster.PosXZ;
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidVoidzone)
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    sink.SubmitHazard(HazardSpec.Rect(_positions[i], 0f, 4f, 4f, world.NowSec, world.NowSec + 4f, backLengthYalms: 4f, id: AidAquaSpear ^ (uint)(i + 1), actionId: AidAquaSpear));
                }
            }
        }

        private sealed class HydrofallComponent : EncounterComponent
        {
            private const uint OidHydrofallOrb = 0x1EBF1Bu;
            private const uint AidHydrofall = 45777u;
            private const int MaxOrbs = 12;

            private readonly Vector2[] _positions = new Vector2[MaxOrbs];
            private int _count;

            public HydrofallComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_positions, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidHydrofall);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidHydrofallOrb && _count < MaxOrbs)
                    _positions[_count++] = actor.PosXZ;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidHydrofall)
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    sink.SubmitHazard(HazardSpec.Circle(_positions[i], 12f, world.NowSec, world.NowSec + 4f, id: AidHydrofall ^ (uint)(i + 1), actionId: AidHydrofall));
                }
            }
        }

        private sealed class EchoedSerenadeComponent : EncounterComponent
        {
            private const uint OidBoss = 0x4A8Fu;
            private const uint OidSteed = 0x4A90u;
            private const uint OidStalwart = 0x4A91u;
            private const uint AidSerenade = 45772u;
            private const uint AidSerenade1 = 45773u;
            private const uint AidWatersong = 45774u;
            private const uint AidWatersong1 = 45775u;
            private const uint VfxSteed = 2741u;
            private const uint VfxStalwart = 2742u;
            private const int MaxActors = 8;
            private const int MaxAoes = 16;

            private struct FamiliarState
            {
                public ulong EntityId;
                public Vector2 PosXZ;
                public float FacingRad;
            }

            private struct WaveRect
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float ActivateAtSec;
            }

            private readonly FamiliarState[] _steeds = new FamiliarState[MaxActors];
            private int _steedCount;
            private readonly FamiliarState[] _stalwarts = new FamiliarState[MaxActors];
            private int _stalwartCount;
            private readonly WaveRect[] _aoes = new WaveRect[MaxAoes];
            private int _aoeCount;
            private float _castFinishedSec;

            public EchoedSerenadeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_steeds, 0, _steedCount);
                _steedCount = 0;
                Array.Clear(_stalwarts, 0, _stalwartCount);
                _stalwartCount = 0;
                Array.Clear(_aoes, 0, _aoeCount);
                _aoeCount = 0;
                _castFinishedSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidWatersong);
                sink.RegisterOwnedActionId(AidWatersong1);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidSteed && _steedCount < MaxActors)
                    _steeds[_steedCount++] = new FamiliarState { EntityId = actor.EntityId, PosXZ = actor.PosXZ, FacingRad = actor.FacingRad };
                else if (actor.DataId == OidStalwart && _stalwartCount < MaxActors)
                    _stalwarts[_stalwartCount++] = new FamiliarState { EntityId = actor.EntityId, PosXZ = actor.PosXZ, FacingRad = actor.FacingRad };
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidSteed)
                    _steedCount = 0;
                else if (actor.DataId == OidStalwart)
                    _stalwartCount = 0;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSerenade || cast.ActionId == AidSerenade1)
                    _castFinishedSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f;
            }

            public override void OnEventVfx(in EncounterActor actor, uint vfxId, ulong targetEntityId, float nowSec)
            {
                if (actor.DataId != OidBoss || (vfxId != VfxSteed && vfxId != VfxStalwart))
                    return;

                var activation = _castFinishedSec + 3.8f + (_aoeCount * 2f);
                var count = vfxId == VfxSteed ? _steedCount : _stalwartCount;
                var list = vfxId == VfxSteed ? _steeds : _stalwarts;
                for (var i = 0; i < count && _aoeCount < MaxAoes; i++)
                {
                    _aoes[_aoeCount++] = new WaveRect
                    {
                        OriginXZ = list[i].PosXZ,
                        FacingRad = list[i].FacingRad,
                        ActivateAtSec = activation
                    };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if ((cast.ActionId == AidWatersong || cast.ActionId == AidWatersong1) && _aoeCount > 0)
                {
                    var remaining = _aoeCount - 1;
                    if (remaining > 0)
                        Array.Copy(_aoes, 1, _aoes, 0, remaining);
                    _aoeCount--;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = 0; i < _steedCount; i++)
                {
                    if (world.TryFindActor(_steeds[i].EntityId, out var a))
                    {
                        _steeds[i].PosXZ = a.PosXZ;
                        _steeds[i].FacingRad = a.FacingRad;
                    }
                }
                for (var i = 0; i < _stalwartCount; i++)
                {
                    if (world.TryFindActor(_stalwarts[i].EntityId, out var a))
                    {
                        _stalwarts[i].PosXZ = a.PosXZ;
                        _stalwarts[i].FacingRad = a.FacingRad;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_aoeCount == 0)
                    return;
                var firstAct = _aoes[0].ActivateAtSec;
                for (var i = 0; i < _aoeCount; i++)
                {
                    if (MathF.Abs(_aoes[i].ActivateAtSec - firstAct) > 0.15f)
                        continue;
                    sink.SubmitHazard(HazardSpec.Rect(_aoes[i].OriginXZ, _aoes[i].FacingRad, 40f, 4f, world.NowSec, MathF.Max(world.NowSec + 0.5f, _aoes[i].ActivateAtSec), id: AidWatersong ^ (uint)(i + 1), actionId: AidWatersong));
                }
            }
        }

        private sealed class SunkenTreasureComponent : EncounterComponent
        {
            private const uint OidOrb = 0x1EBF1Cu;
            private const uint AidSphereShatter = 45779u;
            private const int MaxOrbs = 8;

            private readonly Vector2[] _positions = new Vector2[MaxOrbs];
            private readonly float[] _activateAt = new float[MaxOrbs];
            private int _count;

            public SunkenTreasureComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_positions, 0, _count);
                Array.Clear(_activateAt, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSphereShatter);
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                if (actor.DataId != OidOrb || _count >= MaxOrbs)
                    return;
                var state = ((uint)param1 << 16) | param2;
                if (state != 0x00100020u)
                    return;
                _positions[_count] = actor.PosXZ;
                _activateAt[_count] = nowSec + 7.7f;
                _count++;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidSphereShatter || _count <= 0)
                    return;
                var remaining = _count - 1;
                if (remaining > 0)
                {
                    Array.Copy(_positions, 1, _positions, 0, remaining);
                    Array.Copy(_activateAt, 1, _activateAt, 0, remaining);
                }
                _count--;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;
                var firstAct = _activateAt[0];
                for (var i = 0; i < _count; i++)
                {
                    if (MathF.Abs(_activateAt[i] - firstAct) > 0.15f)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(_positions[i], 18f, world.NowSec, MathF.Max(world.NowSec + 0.5f, _activateAt[i]), id: AidSphereShatter ^ (uint)(i + 1), actionId: AidSphereShatter));
                }
            }
        }

        private sealed class NearFarTideComponent : EncounterComponent
        {
            private const uint AidNearTide = 45794u;
            private const uint AidNearTide1 = 45795u;
            private const uint AidFarTide = 45797u;
            private const uint AidFarTide1 = 45798u;
            private const int MaxEntries = 4;

            private struct TideStep
            {
                public bool IsInner;
                public Vector2 OriginXZ;
                public float ActivateAtSec;
            }

            private readonly TideStep[] _steps = new TideStep[MaxEntries];
            private int _count;

            public NearFarTideComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_steps, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidNearTide);
                sink.RegisterOwnedActionId(AidNearTide1);
                sink.RegisterOwnedActionId(AidFarTide);
                sink.RegisterOwnedActionId(AidFarTide1);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if ((cast.ActionId != AidNearTide && cast.ActionId != AidFarTide) || _count + 2 > MaxEntries)
                    return;
                var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var activation = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
                var firstInner = cast.ActionId == AidNearTide;
                _steps[_count++] = new TideStep { IsInner = firstInner, OriginXZ = origin, ActivateAtSec = activation };
                _steps[_count++] = new TideStep { IsInner = !firstInner, OriginXZ = origin, ActivateAtSec = activation + 3f };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidNearTide && cast.ActionId != AidNearTide1 && cast.ActionId != AidFarTide && cast.ActionId != AidFarTide1)
                    return;
                if (_count <= 0)
                    return;
                var remaining = _count - 1;
                if (remaining > 0)
                    Array.Copy(_steps, 1, _steps, 0, remaining);
                _count--;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;
                ref readonly var s = ref _steps[0];
                var endSec = MathF.Max(world.NowSec + 0.5f, s.ActivateAtSec);
                var spec = s.IsInner
                    ? HazardSpec.Circle(s.OriginXZ, 10f, world.NowSec, endSec, id: AidNearTide, actionId: AidNearTide)
                    : HazardSpec.Donut(s.OriginXZ, 10f, 40f, world.NowSec, endSec, id: AidFarTide, actionId: AidFarTide);
                sink.SubmitHazard(in spec);
            }
        }
    }

    // --- Boss 5: V14LoneSwordmaster ---

    private sealed class V14LoneSwordmasterModule : EcsEncounterModule
    {
        public V14LoneSwordmasterModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(170f, -815f), 20f, 20f))
        {
            RegisterComponents();
        }

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(170f, -815f), 20f, 20f));
            b.SimpleAoe(46641u, HazardShape.Circle, 25f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(46640u, HazardShape.Circle, 10f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(46639u, HazardShape.Circle, 5f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(46633u, HazardShape.Circle, 3f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(46643u, HazardShape.Rect, 80f, 40f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(46622u, HazardShape.Circle, 10f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(46620u, HazardShape.Cross, 40f, 4f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(46619u, HazardShape.Circle, 8f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(46614u, HazardShape.Cone, 40f, 0.7853982f, origin: AoeOriginSource.CastLocation);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 46645u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 46644u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 46638u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 46632u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: Dawntrail/Variant/V1MerchantsTale/V14LoneSwordmaster/V14LoneSwordmaster.cs
            var debuffs = ActivatePersistentComponent(new DebuffTrackerComponent(this));
            ActivatePersistentComponent(new WillOfTheUnderworldComponent(this, debuffs));
            ActivatePersistentComponent(new WillOfTheUnderworldRocksComponent(this));
            ActivatePersistentComponent(new CrusherOfLionsComponent(this, debuffs));
            ActivatePersistentComponent(new ConcentrativityRocksComponent(this));
            ActivatePersistentComponent(new ConcentravityMagnetFloorComponent(this, debuffs));
            ActivatePersistentComponent(new ConcentrativityKnockbackComponent(this, debuffs));
            ActivatePersistentComponent(new UnyieldingWillComponent(this, debuffs));
            ActivatePersistentComponent(new HeavensConfluenceIconComponent(this));
            ActivatePersistentComponent(new HeavensConfluenceComponent(this));
        }

        private sealed class DebuffTrackerComponent : EncounterComponent
        {
            public const uint SidPositiveCharge = 4821u;
            public const uint SidNegativeCharge = 4822u;
            public const uint SidMagneticLevitation = 4837u;
            public const uint SidMaleficFirst = 4773u;
            public const uint SidMaleficLast = 4786u;

            private const byte BitW = 1;
            private const byte BitS = 2;
            private const byte BitN = 4;
            private const byte BitE = 8;

            private const float AngleW = -MathF.PI * 0.5f;
            private const float AngleS = 0f;
            private const float AngleN = MathF.PI;
            private const float AngleE = MathF.PI * 0.5f;

            private readonly uint[] _malefic = new uint[8];
            private readonly uint[] _magnet = new uint[8];
            private byte _floatingMask;

            public DebuffTrackerComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_malefic, 0, _malefic.Length);
                Array.Clear(_magnet, 0, _magnet.Length);
                _floatingMask = 0;
            }

            public uint GetMalefic(int slot) => (uint)slot < 8u ? _malefic[slot] : 0u;
            public uint GetMagnet(int slot) => (uint)slot < 8u ? _magnet[slot] : 0u;
            public bool IsFloating(int slot) => (uint)slot < 8u && (_floatingMask & (1 << slot)) != 0;

            public byte GetSafeCardinalMask(int slot)
            {
                if ((uint)slot >= 8u)
                    return 0;
                return _malefic[slot] switch
                {
                    4773u => BitE,
                    4774u => BitW,
                    4775u => BitE | BitW,
                    4776u => BitS,
                    4777u => BitS | BitE,
                    4778u => BitS | BitW,
                    4779u => BitS | BitE | BitW,
                    4780u => BitN,
                    4781u => BitN | BitE,
                    4782u => BitN | BitW,
                    4783u => BitN | BitE | BitW,
                    4784u => BitN | BitS,
                    4785u => BitN | BitS | BitE,
                    4786u => BitN | BitS | BitW,
                    _ => 0
                };
            }

            public byte GetUnsafeCardinalMask(int slot)
            {
                var safe = GetSafeCardinalMask(slot);
                byte unsafeMask = 0;
                if ((safe & BitW) != 0) unsafeMask |= BitE;
                if ((safe & BitE) != 0) unsafeMask |= BitW;
                if ((safe & BitS) != 0) unsafeMask |= BitN;
                if ((safe & BitN) != 0) unsafeMask |= BitS;
                return unsafeMask;
            }

            public static bool AngleMatchesMask(float facingRad, byte cardinalMask, float toleranceRad)
            {
                if ((cardinalMask & BitW) != 0 && MathF.Abs(MechanicsMath.AngleDelta(facingRad, AngleW)) <= toleranceRad) return true;
                if ((cardinalMask & BitS) != 0 && MathF.Abs(MechanicsMath.AngleDelta(facingRad, AngleS)) <= toleranceRad) return true;
                if ((cardinalMask & BitN) != 0 && MathF.Abs(MechanicsMath.AngleDelta(facingRad, AngleN)) <= toleranceRad) return true;
                if ((cardinalMask & BitE) != 0 && MathF.Abs(MechanicsMath.AngleDelta(facingRad, AngleE)) <= toleranceRad) return true;
                return false;
            }

            public bool TryGetUnyieldingAngle(int slot, bool sourceNorthSouth, out float angleRad)
            {
                angleRad = 0f;
                if ((uint)slot >= 8u)
                    return false;
                switch (_malefic[slot])
                {
                    case 4777u: // SE
                        angleRad = sourceNorthSouth ? AngleW : AngleN;
                        return true;
                    case 4781u: // NE
                        angleRad = sourceNorthSouth ? AngleW : AngleS;
                        return true;
                    case 4778u: // SW
                        angleRad = sourceNorthSouth ? AngleE : AngleN;
                        return true;
                    case 4782u: // NW
                        angleRad = sourceNorthSouth ? AngleE : AngleS;
                        return true;
                    default:
                        return false;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                Array.Clear(_malefic, 0, _malefic.Length);
                Array.Clear(_magnet, 0, _magnet.Length);
                _floatingMask = 0;

                var statuses = world.Statuses;
                for (var i = 0; i < statuses.Length; i++)
                {
                    ref readonly var s = ref statuses[i];
                    var slot = -1;
                    if (s.TargetEntityId == world.Player.EntityId && (uint)world.PlayerSlot < 8u)
                        slot = world.PlayerSlot;
                    else if (!world.TryFindPartySlot(s.TargetEntityId, out slot) || (uint)slot >= 8u)
                        continue;

                    if (s.StatusId >= SidMaleficFirst && s.StatusId <= SidMaleficLast)
                        _malefic[slot] = s.StatusId;
                    else if (s.StatusId == SidPositiveCharge || s.StatusId == SidNegativeCharge)
                        _magnet[slot] = s.StatusId;
                    else if (s.StatusId == SidMagneticLevitation)
                        _floatingMask |= (byte)(1 << slot);
                }
            }
        }

        private sealed class WillOfTheUnderworldComponent : EncounterComponent
        {
            private const uint AidWill = 47571u;
            private const int MaxCasts = 8;

            private struct CastEntry
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly DebuffTrackerComponent _debuffs;
            private readonly CastEntry[] _casts = new CastEntry[MaxCasts];
            private int _count;

            public WillOfTheUnderworldComponent(EncounterModule module, DebuffTrackerComponent debuffs) : base(module)
            {
                _debuffs = debuffs;
            }

            public override void Reset()
            {
                Array.Clear(_casts, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidWill);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidWill || _count >= MaxCasts)
                    return;
                _casts[_count++] = new CastEntry
                {
                    CasterId = caster.EntityId,
                    OriginXZ = caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidWill)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_casts[i].CasterId == caster.EntityId)
                    {
                        var remaining = _count - i - 1;
                        if (remaining > 0)
                            Array.Copy(_casts, i + 1, _casts, i, remaining);
                        _count--;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _casts[i].EndSec + 0.15f)
                    {
                        var remaining = _count - i - 1;
                        if (remaining > 0)
                            Array.Copy(_casts, i + 1, _casts, i, remaining);
                        _count--;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;
                var unsafeMask = _debuffs.GetUnsafeCardinalMask(world.PlayerSlot);
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var c = ref _casts[i];
                    if (unsafeMask != 0 && !DebuffTrackerComponent.AngleMatchesMask(c.FacingRad, unsafeMask, 0.02f))
                        continue;
                    sink.SubmitHazard(HazardSpec.Rect(c.OriginXZ, c.FacingRad, 40f, 10f, world.NowSec, c.EndSec, ownerEntityId: c.CasterId, id: AidWill ^ (uint)(i + 1), actionId: AidWill));
                }
            }
        }

        private sealed class CrusherOfLionsComponent : EncounterComponent
        {
            private const uint AidCrusher = 47994u;
            private const int MaxCasts = 8;

            private struct CastEntry
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly DebuffTrackerComponent _debuffs;
            private readonly CastEntry[] _casts = new CastEntry[MaxCasts];
            private int _count;

            public CrusherOfLionsComponent(EncounterModule module, DebuffTrackerComponent debuffs) : base(module)
            {
                _debuffs = debuffs;
            }

            public override void Reset()
            {
                Array.Clear(_casts, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidCrusher);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidCrusher || _count >= MaxCasts)
                    return;
                _casts[_count++] = new CastEntry
                {
                    CasterId = caster.EntityId,
                    OriginXZ = caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidCrusher)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_casts[i].CasterId == caster.EntityId)
                    {
                        var remaining = _count - i - 1;
                        if (remaining > 0)
                            Array.Copy(_casts, i + 1, _casts, i, remaining);
                        _count--;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _casts[i].EndSec + 0.15f)
                    {
                        var remaining = _count - i - 1;
                        if (remaining > 0)
                            Array.Copy(_casts, i + 1, _casts, i, remaining);
                        _count--;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;
                var unsafeMask = _debuffs.GetUnsafeCardinalMask(world.PlayerSlot);
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var c = ref _casts[i];
                    if (unsafeMask != 0 && !DebuffTrackerComponent.AngleMatchesMask(c.FacingRad, unsafeMask, 0.02f))
                        continue;
                    sink.SubmitHazard(HazardSpec.Cone(c.OriginXZ, c.FacingRad, 40f, 0.7853982f, world.NowSec, c.EndSec, ownerEntityId: c.CasterId, id: AidCrusher ^ (uint)(i + 1), actionId: AidCrusher));
                }
            }
        }

        private sealed class WillOfTheUnderworldRocksComponent : EncounterComponent
        {
            private const uint AidWillRock = 46615u;
            private const uint OidFallenRock = 0x4B15u;
            private const uint SidRockMaleficE = 4966u;
            private const uint SidRockMaleficW = 4967u;
            private const int MaxRocks = 8;
            private const int MaxRects = 12;

            private struct RockEntry
            {
                public ulong EntityId;
                public Vector2 PosXZ;
                public bool IsEast;
            }

            private struct RectEntry
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float Length;
                public float EndSec;
            }

            private readonly RockEntry[] _rocks = new RockEntry[MaxRocks];
            private int _rockCount;
            private readonly RectEntry[] _rects = new RectEntry[MaxRects];
            private int _rectCount;

            public WillOfTheUnderworldRocksComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_rocks, 0, _rockCount);
                _rockCount = 0;
                Array.Clear(_rects, 0, _rectCount);
                _rectCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidWillRock);
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (actor.DataId != OidFallenRock || (status.StatusId != SidRockMaleficE && status.StatusId != SidRockMaleficW))
                    return;
                var isEast = status.StatusId == SidRockMaleficE;
                for (var i = 0; i < _rockCount; i++)
                {
                    if (_rocks[i].EntityId == actor.EntityId)
                    {
                        _rocks[i].PosXZ = actor.PosXZ;
                        _rocks[i].IsEast = isEast;
                        return;
                    }
                }
                if (_rockCount < MaxRocks)
                    _rocks[_rockCount++] = new RockEntry { EntityId = actor.EntityId, PosXZ = actor.PosXZ, IsEast = isEast };
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidWillRock || _rectCount >= MaxRects)
                    return;

                var pos = caster.PosXZ;
                var rot = cast.RotationRad;
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f;

                if (_rockCount == 0)
                {
                    _rects[_rectCount++] = new RectEntry { OriginXZ = pos, FacingRad = rot, Length = 40f, EndSec = endSec };
                    return;
                }

                var matchedAny = false;
                for (var i = 0; i < _rockCount && _rectCount < MaxRects; i++)
                {
                    if (MathF.Abs(pos.Y - _rocks[i].PosXZ.Y) >= 1f)
                        continue;
                    matchedAny = true;
                    var debuffAngle = _rocks[i].IsEast ? MathF.PI * 0.5f : -MathF.PI * 0.5f;
                    var len = MathF.Abs(MechanicsMath.AngleDelta(rot, debuffAngle)) <= 0.02f
                        ? Vector2.Distance(pos, _rocks[i].PosXZ)
                        : 40f;
                    _rects[_rectCount++] = new RectEntry { OriginXZ = pos, FacingRad = rot, Length = len, EndSec = endSec };
                }

                if (!matchedAny && _rectCount < MaxRects)
                    _rects[_rectCount++] = new RectEntry { OriginXZ = pos, FacingRad = rot, Length = 40f, EndSec = endSec };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidWillRock)
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _rectCount; i++)
                {
                    ref readonly var r = ref _rects[i];
                    sink.SubmitHazard(HazardSpec.Rect(r.OriginXZ, r.FacingRad, r.Length, 5f, world.NowSec, r.EndSec, id: AidWillRock ^ (uint)(i + 1), actionId: AidWillRock));
                }
            }
        }

        private sealed class ConcentrativityRocksComponent : EncounterComponent
        {
            private const uint AidRepel = 46635u;
            private const uint AidAttract = 46636u;
            private const uint AidConcentrativityRocks = 47233u;
            private const int MaxCasts = 8;

            private struct CastEntry
            {
                public ulong TargetEntityId;
                public Vector2 OriginXZ;
                public bool IsRepel;
                public float StartSec;
                public float EndSec;
            }

            private readonly CastEntry[] _casts = new CastEntry[MaxCasts];
            private int _count;

            public ConcentrativityRocksComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_casts, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidRepel);
                sink.RegisterOwnedActionId(AidAttract);
                sink.RegisterOwnedActionId(AidConcentrativityRocks);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if ((cast.ActionId != AidRepel && cast.ActionId != AidAttract) || _count >= MaxCasts)
                    return;
                var targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
                _casts[_count++] = new CastEntry
                {
                    TargetEntityId = targetId,
                    OriginXZ = caster.PosXZ,
                    IsRepel = cast.ActionId == AidRepel,
                    StartSec = nowSec,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidRepel || cast.ActionId == AidAttract)
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var selfId = world.Player.EntityId;
                var center = Module.CurrentBounds.CenterXZ;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var c = ref _casts[i];
                    if (c.TargetEntityId != selfId)
                        continue;

                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Knockback,
                        OriginXZ = c.OriginXZ,
                        DistanceYalms = c.IsRepel ? 20f : -20f,
                        StartSec = c.StartSec,
                        EndSec = c.EndSec,
                        IsRadial = true,
                        ImmuneCanNegate = true,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                    });

                    var toCenter = center - c.OriginXZ;
                    var dist = toCenter.Length();
                    var dir = dist > 1e-4f ? toCenter / dist : Vector2.UnitY;
                    var idealDist = c.IsRepel ? MathF.Max(0f, dist - 20f) : (dist + 20f);
                    var idealPos = Module.CurrentBounds.ToArenaBounds().ClampInside(c.OriginXZ + (dir * idealDist), applyPlayerInset: true);

                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = idealPos,
                        RadiusYalms = 2.5f,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 2.5f,
                        StartSec = c.StartSec,
                        EndSec = c.EndSec,
                        IsMandatory = false
                    });
                    break;
                }
            }
        }

        private sealed class ConcentravityMagnetFloorComponent : EncounterComponent
        {
            private const uint AidConcentrativity = 46644u;
            private readonly DebuffTrackerComponent _debuffs;
            private bool _active;
            private float _endSec;

            public ConcentravityMagnetFloorComponent(EncounterModule module, DebuffTrackerComponent debuffs) : base(module)
            {
                _debuffs = debuffs;
            }

            public override void Reset()
            {
                _active = false;
                _endSec = 0f;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidConcentrativity)
                    return;
                _active = true;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidConcentrativity)
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                var center = Module.CurrentBounds.CenterXZ;
                var isNegative = _debuffs.GetMagnet(world.PlayerSlot) == DebuffTrackerComponent.SidNegativeCharge;
                var sq1 = center + new Vector2(-10f, isNegative ? 10f : -10f);
                var sq2 = center + new Vector2(10f, isNegative ? -10f : 10f);
                sink.SubmitHazard(HazardSpec.Rect(sq1, 0f, 10f, 10f, world.NowSec, _endSec, backLengthYalms: 10f, id: AidConcentrativity ^ 0xA01u, actionId: AidConcentrativity));
                sink.SubmitHazard(HazardSpec.Rect(sq2, 0f, 10f, 10f, world.NowSec, _endSec, backLengthYalms: 10f, id: AidConcentrativity ^ 0xA02u, actionId: AidConcentrativity));
                // Keep leeway inside 16x16 around center for knockback resolution.
                sink.SubmitHazard(HazardSpec.Rect(center + new Vector2(0f, -18f), 0f, 2f, 20f, world.NowSec, _endSec, backLengthYalms: 2f, id: AidConcentrativity ^ 0xA03u, actionId: AidConcentrativity));
                sink.SubmitHazard(HazardSpec.Rect(center + new Vector2(0f, 18f), 0f, 2f, 20f, world.NowSec, _endSec, backLengthYalms: 2f, id: AidConcentrativity ^ 0xA04u, actionId: AidConcentrativity));
                sink.SubmitHazard(HazardSpec.Rect(center + new Vector2(-18f, 0f), MathF.PI * 0.5f, 2f, 20f, world.NowSec, _endSec, backLengthYalms: 2f, id: AidConcentrativity ^ 0xA05u, actionId: AidConcentrativity));
                sink.SubmitHazard(HazardSpec.Rect(center + new Vector2(18f, 0f), MathF.PI * 0.5f, 2f, 20f, world.NowSec, _endSec, backLengthYalms: 2f, id: AidConcentrativity ^ 0xA06u, actionId: AidConcentrativity));
            }
        }

        private sealed class ConcentrativityKnockbackComponent : EncounterComponent
        {
            private const uint AidConcentrativity = 46644u;
            private readonly DebuffTrackerComponent _debuffs;
            private bool _active;
            private Vector2 _originXZ;
            private float _startSec;
            private float _endSec;

            public ConcentrativityKnockbackComponent(EncounterModule module, DebuffTrackerComponent debuffs) : base(module)
            {
                _debuffs = debuffs;
            }

            public override void Reset()
            {
                _active = false;
                _originXZ = Vector2.Zero;
                _startSec = 0f;
                _endSec = 0f;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidConcentrativity)
                    return;
                _active = true;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidConcentrativity)
                    Reset();
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.15f)
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                var dist = _debuffs.IsFloating(world.PlayerSlot) ? 36f : 5f;
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _originXZ,
                    DistanceYalms = dist,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                });
            }
        }

        private sealed class UnyieldingWillComponent : EncounterComponent
        {
            private const uint TetherUnyieldingWill = 371u;
            private const uint AidUnyieldingWill1 = 46630u;
            private const uint AidUnyieldingWill2 = 46631u;
            private const uint AidUnyieldingWillVisual = 48651u;
            private const int MaxTethers = 16;

            private struct TetherEntry
            {
                public ulong SourceId;
                public ulong TargetId;
                public Vector2 SourcePos;
                public Vector2 TargetPos;
                public float SourceFacing;
            }

            private readonly DebuffTrackerComponent _debuffs;
            private readonly TetherEntry[] _tethers = new TetherEntry[MaxTethers];
            private int _tetherCount;

            public UnyieldingWillComponent(EncounterModule module, DebuffTrackerComponent debuffs) : base(module)
            {
                _debuffs = debuffs;
            }

            public override void Reset()
            {
                Array.Clear(_tethers, 0, _tetherCount);
                _tetherCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidUnyieldingWill1);
                sink.RegisterOwnedActionId(AidUnyieldingWill2);
                sink.RegisterOwnedActionId(AidUnyieldingWillVisual);
                sink.RegisterOwnedTetherId(TetherUnyieldingWill);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != TetherUnyieldingWill || _tetherCount >= MaxTethers)
                    return;
                _tethers[_tetherCount++] = new TetherEntry
                {
                    SourceId = source.EntityId,
                    TargetId = tether.TargetEntityId,
                    SourcePos = source.PosXZ,
                    SourceFacing = source.FacingRad
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidUnyieldingWill1)
                    Reset();
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = 0; i < _tetherCount; i++)
                {
                    if (world.TryFindActor(_tethers[i].SourceId, out var src))
                    {
                        _tethers[i].SourcePos = src.PosXZ;
                        _tethers[i].SourceFacing = src.FacingRad;
                    }
                    if (world.TryFindActor(_tethers[i].TargetId, out var tgt))
                        _tethers[i].TargetPos = tgt.PosXZ;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_tetherCount == 0)
                    return;

                var selfId = world.Player.EntityId;
                var slot = world.PlayerSlot;
                ulong selfSourceId = 0UL;
                ulong selfInterId = 0UL;
                var hasSelfChain = false;
                var selfSourcePos = Vector2.Zero;
                var selfSourceFacing = 0f;
                var selfInterPos = Vector2.Zero;

                for (var i = 0; i < _tetherCount; i++)
                {
                    if (_tethers[i].TargetId != selfId)
                        continue;
                    var interId = _tethers[i].SourceId;
                    for (var j = 0; j < _tetherCount; j++)
                    {
                        if (_tethers[j].TargetId == interId)
                        {
                            selfSourceId = _tethers[j].SourceId;
                            selfInterId = interId;
                            selfSourcePos = _tethers[j].SourcePos;
                            selfSourceFacing = _tethers[j].SourceFacing;
                            selfInterPos = _tethers[i].SourcePos;
                            hasSelfChain = true;
                            break;
                        }
                    }
                    break;
                }

                // Emit other players' baited line rects.
                for (var i = 0; i < _tetherCount; i++)
                {
                    ref readonly var t = ref _tethers[i];
                    if (t.TargetId == selfId || (hasSelfChain && (t.SourceId == selfSourceId || t.SourceId == selfInterId)))
                        continue;
                    var delta = t.TargetPos - t.SourcePos;
                    var len = delta.Length();
                    if (len < 0.25f)
                        continue;
                    var facing = MechanicsMath.FacingFromDirection(delta);
                    sink.SubmitHazard(HazardSpec.Rect(t.SourcePos, facing, len, 2f, world.NowSec, world.NowSec + 4f, certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: t.SourceId, id: AidUnyieldingWill1 ^ (uint)(i + 1), actionId: AidUnyieldingWill1));
                }

                if (!hasSelfChain)
                    return;
                var safeMask = _debuffs.GetSafeCardinalMask(slot);
                var unsafeMask = _debuffs.GetUnsafeCardinalMask(slot);
                if (safeMask == 0)
                    return;

                var sourceSafe = !DebuffTrackerComponent.AngleMatchesMask(selfSourceFacing, unsafeMask, 0.02f);
                if (sourceSafe)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = selfSourcePos,
                        RadiusYalms = 2f,
                        TargetPartyMask = slot >= 0 ? PartyBitMask.FromSlot(slot) : PartyBitMask.All8,
                        Weight = 3f,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 4f,
                        IsMandatory = true
                    });
                    return;
                }

                sink.SubmitHazard(HazardSpec.Rect(selfSourcePos, selfSourceFacing, 40f, 2f, world.NowSec, world.NowSec + 4f, ownerEntityId: selfSourceId, id: AidUnyieldingWill1 ^ 0xB001u, actionId: AidUnyieldingWill1));
                var isNorthSouth = MathF.Abs(selfSourcePos.Y + 795f) < 1f || MathF.Abs(selfSourcePos.Y + 835f) < 1f;
                if (_debuffs.TryGetUnyieldingAngle(slot, isNorthSouth, out var interAngle))
                {
                    sink.SubmitHazard(HazardSpec.Rect(selfInterPos, interAngle, 40f, 2f, world.NowSec, world.NowSec + 4f, ownerEntityId: selfInterId, id: AidUnyieldingWill1 ^ 0xB002u, actionId: AidUnyieldingWill1));
                }
            }
        }

        private sealed class HeavensConfluenceIconComponent : EncounterComponent
        {
            private const uint IconConfluence = 376u;
            private const uint AidTarget1 = 46623u;
            private const uint AidTarget2 = 46624u;
            private const int MaxBaits = 8;

            private readonly ulong[] _targets = new ulong[MaxBaits];
            private readonly float[] _endSec = new float[MaxBaits];
            private int _count;

            public HeavensConfluenceIconComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_targets, 0, _count);
                Array.Clear(_endSec, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconConfluence);
                sink.RegisterOwnedActionId(AidTarget1);
                sink.RegisterOwnedActionId(AidTarget2);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != IconConfluence || _count >= MaxBaits)
                    return;
                var target = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
                if (target == 0UL)
                    return;
                _targets[_count] = target;
                _endSec[_count] = nowSec + 5f;
                _count++;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if ((cast.ActionId != AidTarget1 && cast.ActionId != AidTarget2) || _count <= 0)
                    return;
                var remaining = _count - 1;
                if (remaining > 0)
                {
                    Array.Copy(_targets, 1, _targets, 0, remaining);
                    Array.Copy(_endSec, 1, _endSec, 0, remaining);
                }
                _count--;
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _endSec[i] + 0.25f)
                    {
                        var remaining = _count - i - 1;
                        if (remaining > 0)
                        {
                            Array.Copy(_targets, i + 1, _targets, i, remaining);
                            Array.Copy(_endSec, i + 1, _endSec, i, remaining);
                        }
                        _count--;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var selfId = world.Player.EntityId;
                for (var i = 0; i < _count; i++)
                {
                    if (_targets[i] == selfId)
                        continue;
                    if (!TryFindLiveActor(in world, _targets[i], out var target))
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(target.PosXZ, 5f, world.NowSec, _endSec[i], HazardCertainty.AllyOwnedDynamic, _targets[i], IconConfluence ^ (uint)(i + 1), dangerWeight: 2f));
                }
            }
        }

        private sealed class HeavensConfluenceComponent : EncounterComponent
        {
            private const uint AidIn1 = 46625u;
            private const uint AidOut1 = 46626u;
            private const uint AidIn2 = 46627u;
            private const uint AidOut2 = 46628u;
            private const int MaxEntries = 4;

            private struct Step
            {
                public bool IsInner;
                public Vector2 OriginXZ;
                public float ActivateAtSec;
            }

            private readonly Step[] _steps = new Step[MaxEntries];
            private int _count;

            public HeavensConfluenceComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_steps, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidIn1);
                sink.RegisterOwnedActionId(AidOut1);
                sink.RegisterOwnedActionId(AidIn2);
                sink.RegisterOwnedActionId(AidOut2);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if ((cast.ActionId != AidIn1 && cast.ActionId != AidOut1) || _count + 2 > MaxEntries)
                    return;
                var origin = caster.PosXZ;
                var activation = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                var firstInner = cast.ActionId == AidIn1;
                _steps[_count++] = new Step { IsInner = firstInner, OriginXZ = origin, ActivateAtSec = activation };
                _steps[_count++] = new Step { IsInner = !firstInner, OriginXZ = origin, ActivateAtSec = activation + 2f };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidIn1 && cast.ActionId != AidIn2 && cast.ActionId != AidOut1 && cast.ActionId != AidOut2)
                    return;
                if (_count <= 0)
                    return;
                var remaining = _count - 1;
                if (remaining > 0)
                    Array.Copy(_steps, 1, _steps, 0, remaining);
                _count--;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;
                ref readonly var s = ref _steps[0];
                var endSec = MathF.Max(world.NowSec + 0.5f, s.ActivateAtSec);
                var spec = s.IsInner
                    ? HazardSpec.Circle(s.OriginXZ, 8f, world.NowSec, endSec, id: AidIn1, actionId: AidIn1)
                    : HazardSpec.Donut(s.OriginXZ, 8f, 60f, world.NowSec, endSec, id: AidOut1, actionId: AidOut1);
                sink.SubmitHazard(in spec);
            }
        }
    }

    // --- Boss 6: V15DeadlyDandan ---

    private sealed class V15DeadlyDandanModule : EcsEncounterModule
    {
        public V15DeadlyDandanModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(805f, 670f), 20f))
        {
            RegisterComponents();
        }

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(805f, 670f), 20f));
            b.SimpleAoe(45616u, HazardShape.Cone, 50f, 1.0471976f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(45605u, HazardShape.Circle, 20f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(45610u, HazardShape.Circle, 8f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(45602u, HazardShape.Cone, 50f, 1.0471976f, origin: AoeOriginSource.CastLocation);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 45615u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: Dawntrail/Variant/V1MerchantsTale/V15DeadlyDandan/V15DeadlyDandan.cs
            ActivatePersistentComponent(new AiryBubblesVoidzoneComponent(this));
            ActivatePersistentComponent(new StingingTentacleComponent(this));
            ActivatePersistentComponent(new UnfathomableHorrorComponent(this));
            ActivatePersistentComponent(new DevourComponent(this));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 47398u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        }

        private sealed class AiryBubblesVoidzoneComponent : EncounterComponent
        {
            private const uint OidAiryBubble = 0x4AD1u;

            public AiryBubblesVoidzoneComponent(EncounterModule module) : base(module) { }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var actors = world.Actors;
                for (var i = 0; i < actors.Length; i++)
                {
                    ref readonly var a = ref actors[i];
                    if (a.DataId != OidAiryBubble || a.IsDead || a.RenderFlags != 0u || a.EventState == 7)
                        continue;
                    var id = OidAiryBubble ^ unchecked((uint)a.EntityId);
                    sink.SubmitHazard(HazardSpec.Circle(a.PosXZ, 5f, world.NowSec, world.NowSec + 1f, ownerEntityId: a.EntityId, id: id, dangerWeight: 5f));
                }
            }
        }

        private sealed class StingingTentacleComponent : EncounterComponent
        {
            private const uint OidTentacle = 0x4B96u;
            private const uint IconCountdown = 599u;
            private const uint AidCast = 45607u;
            private const uint AidResolve = 45608u;
            private const int MaxTentacles = 4;

            private readonly ulong[] _entityIds = new ulong[MaxTentacles];
            private readonly Vector2[] _positions = new Vector2[MaxTentacles];
            private readonly float[] _facings = new float[MaxTentacles];
            private int _count;
            private bool _active;
            private bool _pendingScan;
            private float _endSec;

            public StingingTentacleComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_entityIds, 0, _count);
                Array.Clear(_positions, 0, _count);
                Array.Clear(_facings, 0, _count);
                _count = 0;
                _active = false;
                _pendingScan = false;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidCast);
                sink.RegisterOwnedActionId(AidResolve);
                sink.RegisterOwnedHeadmarkerId(IconCountdown);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId == IconCountdown && !_active)
                {
                    _active = true;
                    _pendingScan = true;
                    _endSec = nowSec + 8f;
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidCast)
                    _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.5f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidResolve)
                    Reset();
            }

            public override void Update(in EncounterWorldView world)
            {
                if (!_active)
                    return;

                if (_pendingScan)
                {
                    _count = 0;
                    var actors = world.Actors;
                    for (var i = 0; i < actors.Length && _count < MaxTentacles; i++)
                    {
                        ref readonly var a = ref actors[i];
                        if (a.DataId != OidTentacle || a.IsDead)
                            continue;
                        _entityIds[_count] = a.EntityId;
                        _positions[_count] = a.PosXZ;
                        _facings[_count] = a.FacingRad;
                        _count++;
                    }
                    _pendingScan = _count == 0;
                    return;
                }

                for (var i = 0; i < _count; i++)
                {
                    if (world.TryFindActor(_entityIds[i], out var t))
                    {
                        _positions[i] = t.PosXZ;
                        _facings[i] = t.FacingRad;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _count == 0)
                    return;
                var endSec = MathF.Max(world.NowSec + 0.5f, _endSec);
                for (var i = 0; i < _count; i++)
                {
                    sink.SubmitHazard(HazardSpec.Rect(_positions[i], _facings[i], 50f, 7f, world.NowSec, endSec, ownerEntityId: _entityIds[i], id: AidResolve ^ (uint)(i + 1), actionId: AidResolve));
                }
            }
        }

        private sealed class UnfathomableHorrorComponent : EncounterComponent
        {
            private const uint Aid1 = 48044u;
            private const uint Aid2 = 48045u;
            private const uint Aid3 = 48046u;
            private const uint Aid4 = 48047u;

            private static readonly float[] InnerRadii = [0f, 8f, 16f, 24f];
            private static readonly float[] OuterRadii = [8f, 16f, 24f, 36f];
            private const int MaxSequences = 4;

            private struct SequenceState
            {
                public Vector2 CenterXZ;
                public int Step;
                public float NextHitSec;
            }

            private readonly SequenceState[] _sequences = new SequenceState[MaxSequences];
            private int _count;

            public UnfathomableHorrorComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_sequences, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(Aid1);
                sink.RegisterOwnedActionId(Aid2);
                sink.RegisterOwnedActionId(Aid3);
                sink.RegisterOwnedActionId(Aid4);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != Aid1 || _count >= MaxSequences)
                    return;
                _sequences[_count++] = new SequenceState
                {
                    CenterXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    Step = 0,
                    NextHitSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var order = cast.ActionId switch
                {
                    Aid1 => 0,
                    Aid2 => 1,
                    Aid3 => 2,
                    Aid4 => 3,
                    _ => -1
                };
                if (order < 0 || _count == 0)
                    return;

                var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                for (var i = 0; i < _count; i++)
                {
                    if (_sequences[i].Step != order || Vector2.DistanceSquared(_sequences[i].CenterXZ, loc) > 4f)
                        continue;
                    _sequences[i].Step++;
                    if (_sequences[i].Step >= InnerRadii.Length)
                    {
                        var remaining = _count - i - 1;
                        if (remaining > 0)
                            Array.Copy(_sequences, i + 1, _sequences, i, remaining);
                        _count--;
                    }
                    else
                    {
                        _sequences[i].NextHitSec = nowSec + 2f;
                    }
                    return;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var s = ref _sequences[i];
                    var inner = InnerRadii[s.Step];
                    var outer = OuterRadii[s.Step];
                    var endSec = MathF.Max(world.NowSec + 0.5f, s.NextHitSec);
                    var id = (Aid1 + (uint)s.Step) ^ (uint)(i + 1);
                    var spec = inner > 0.05f
                        ? HazardSpec.Donut(s.CenterXZ, inner, outer, world.NowSec, endSec, id: id, actionId: Aid1 + (uint)s.Step)
                        : HazardSpec.Circle(s.CenterXZ, outer, world.NowSec, endSec, id: id, actionId: Aid1 + (uint)s.Step);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class DevourComponent : EncounterComponent
        {
            private const uint OidBoss = 0x4ACFu;
            private const uint SidDevourDirection = 2195u;
            private const uint AidDevourCast = 45589u;
            private const uint AidDevour5 = 45600u;
            private const float BackwardsAngleRad = 67.5f * (MathF.PI / 180f);
            private const float ForwardAngleRad = 112.5f * (MathF.PI / 180f);
            private const float SecondAngleRad = 157.5f * (MathF.PI / 180f);
            private const int MaxRects = 4;

            private struct DashRect
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float Length;
            }

            private readonly DashRect[] _rects = new DashRect[MaxRects];
            private int _count;
            private bool _isBackwards;

            public DevourComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_rects, 0, _count);
                _count = 0;
                _isBackwards = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidDevourCast);
                sink.RegisterOwnedActionId(AidDevour5);
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (actor.DataId == OidBoss && status.StatusId == SidDevourDirection)
                    _isBackwards = status.ExtraParam == 0x3F8;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidDevourCast)
                    return;

                var center = Module.CurrentBounds.CenterXZ;
                var startPos = caster.PosXZ;
                var startAngle = cast.RotationRad - (_isBackwards ? BackwardsAngleRad : ForwardAngleRad);
                var dir1 = MechanicsMath.DirectionFromFacing(startAngle);
                var midDist = RayCircleExitDistance(startPos, dir1, center, 30f);
                if (midDist <= 0.1f || midDist > 200f)
                    return;

                var midPos = startPos + (dir1 * midDist);
                var endAngle = startAngle + (_isBackwards ? -SecondAngleRad : SecondAngleRad);
                var dir2 = MechanicsMath.DirectionFromFacing(endAngle);
                var endDist = RayCircleExitDistance(midPos, dir2, center, 30f);

                _count = 0;
                _rects[_count++] = new DashRect { OriginXZ = startPos, FacingRad = startAngle, Length = midDist };
                if (endDist > 0.1f && endDist <= 200f && _count < MaxRects)
                    _rects[_count++] = new DashRect { OriginXZ = midPos, FacingRad = endAngle, Length = endDist };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidDevour5 || _count <= 0)
                    return;
                var remaining = _count - 1;
                if (remaining > 0)
                    Array.Copy(_rects, 1, _rects, 0, remaining);
                _count--;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var r = ref _rects[i];
                    sink.SubmitHazard(HazardSpec.Rect(r.OriginXZ, r.FacingRad, r.Length, 10f, world.NowSec, world.NowSec + 4f, id: AidDevourCast ^ (uint)(i + 1), actionId: AidDevourCast));
                }
            }
        }
    }

    // --- Boss 7: V07StonePuppet ---

    private sealed class V07StonePuppetModule : EcsEncounterModule
    {
        // Strictly convex 6-vertex hull of the BMR polygon (omits concave alcove vertices
        // (129.59, -639.89) and (134.96, -625.99) so half-space clamping keeps all 3 rocks inside).
        private static readonly Vector2[] ArenaHullVertices =
        [
            new(171.5f, -656.5f),
            new(181f, -650.64f),
            new(181f, -644.64f),
            new(152.34f, -619.77f),
            new(126.16f, -615.1f),
            new(120.31f, -649.2f)
        ];

        public V07StonePuppetModule()
            : base(ArenaBoundsSpec.ConvexPolygon(ArenaHullVertices))
        {
            RegisterComponents();
        }

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.ConvexPolygon(ArenaHullVertices));
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: Dawntrail/Variant/V1MerchantsTale/V16StonePuppet.cs
            ActivatePersistentComponent(new ForbiddenGolemTrackerComponent(this));
            ActivatePersistentComponent(new RockHintsComponent(this));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 45721u, iconId: 315u, tetherId: 0u, isTankBuster: false));
        }

        private sealed class ForbiddenGolemTrackerComponent : EncounterComponent
        {
            private bool _rocksCharged;

            public ForbiddenGolemTrackerComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _rocksCharged = false;

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x29 && mapEffect.State == 0x00020001u)
                    _rocksCharged = true;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_rocksCharged)
                    return;

                sink.SubmitPriorityTarget(new PriorityTargetSpec
                {
                    EntityId = 0UL,
                    DataId = 0x4ABCu,
                    Kind = PriorityTargetKind.Forbidden,
                    Priority = 100,
                    ReasonCode = "stone_puppet_invincible"
                });
            }

            public bool RocksCharged => _rocksCharged;
        }

        private sealed class RockHintsComponent : EncounterComponent
        {
            private const uint OidRock = 0x4ACDu;
            private const uint AidMagneticRock = 45721u;
            private const uint IconMagneticMarker = 315u;
            private const int MaxRocks = 8;

            private static readonly Vector2 RockPos26 = new(129f, -638f);
            private static readonly Vector2 RockPos27 = new(150f, -632f);
            private static readonly Vector2 RockPos28 = new(179f, -649f);

            private readonly ulong[] _removedIds = new ulong[MaxRocks];
            private int _removedCount;
            private readonly Vector2[] _removedCoords = new Vector2[3];
            private int _removedCoordCount;
            private ulong _magneticTargetId;

            public RockHintsComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_removedIds, 0, _removedCount);
                _removedCount = 0;
                Array.Clear(_removedCoords, 0, _removedCoordCount);
                _removedCoordCount = 0;
                _magneticTargetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconMagneticMarker);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId == IconMagneticMarker)
                    _magneticTargetId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidMagneticRock)
                    _magneticTargetId = 0UL;
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.State != 0x00020001u)
                    return;
                var removed = mapEffect.Index switch
                {
                    0x26 => RockPos26,
                    0x27 => RockPos27,
                    0x28 => RockPos28,
                    _ => Vector2.Zero
                };
                if (removed == Vector2.Zero || _removedCoordCount >= _removedCoords.Length)
                    return;
                for (var i = 0; i < _removedCoordCount; i++)
                {
                    if (Vector2.DistanceSquared(_removedCoords[i], removed) <= 0.01f)
                        return;
                }
                _removedCoords[_removedCoordCount++] = removed;
            }

            private bool IsRemoved(in EncounterActor actor)
            {
                for (var i = 0; i < _removedCount; i++)
                {
                    if (_removedIds[i] == actor.EntityId)
                        return true;
                }
                for (var i = 0; i < _removedCoordCount; i++)
                {
                    if (Vector2.DistanceSquared(actor.PosXZ, _removedCoords[i]) <= 4f)
                    {
                        if (_removedCount < MaxRocks)
                            _removedIds[_removedCount++] = actor.EntityId;
                        return true;
                    }
                }
                return false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var actors = world.Actors;
                var selfPos = world.Player.PosXZ;
                var selfRadius = world.Player.HitboxRadius;
                var aliveCount = 0;
                var closestPos = Vector2.Zero;
                var closestDist = float.MaxValue;

                for (var i = 0; i < actors.Length; i++)
                {
                    ref readonly var a = ref actors[i];
                    if (a.DataId != OidRock || a.IsDead || IsRemoved(in a))
                        continue;

                    aliveCount++;
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = OidRock ^ unchecked((uint)a.EntityId),
                        Kind = RadarMarkerKind.CircleRing,
                        PosXZ = a.PosXZ,
                        RadiusYalms = 4f,
                        Label = "rock"
                    });

                    var dist = Vector2.Distance(selfPos, a.PosXZ) - selfRadius - a.HitboxRadius;
                    if (dist < closestDist)
                    {
                        closestDist = dist;
                        closestPos = a.PosXZ;
                    }
                }

                if (aliveCount == 0)
                    return;

                if (world.Player.EntityId == _magneticTargetId && closestDist < float.MaxValue)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = closestPos,
                        RadiusYalms = 4f,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 4f,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 1.5f,
                        IsMandatory = true
                    });
                }

                var center = Module.CurrentBounds.CenterXZ;
                switch (aliveCount)
                {
                    case 1:
                        sink.SubmitHazard(HazardSpec.Rect(center, -MathF.PI * 0.5f, 40f, 40f, world.NowSec, world.NowSec + 1f, backLengthYalms: 20f, id: OidRock ^ 0x101u));
                        break;
                    case 2:
                        sink.SubmitHazard(HazardSpec.Rect(center, MathF.PI * 0.5f, 40f, 40f, world.NowSec, world.NowSec + 1f, backLengthYalms: 0f, id: OidRock ^ 0x102u));
                        break;
                    case 3:
                        sink.SubmitHazard(HazardSpec.Rect(center, -50f * (MathF.PI / 180f), 40f, 12f, world.NowSec, world.NowSec + 1f, backLengthYalms: 40f, id: OidRock ^ 0x103u));
                        break;
                }
            }
        }
    }

    // --- Boss 8: V08YawningMaw ---

    private sealed class V08YawningMawModule : EcsEncounterModule
    {
        public V08YawningMawModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(299.77f, 681.98f), 15f))
        {
            RegisterComponents();
        }

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(299.77f, 681.98f), 15f));
            b.SimpleAoe(45719u, HazardShape.Cone, 23f, 1.0471976f, origin: AoeOriginSource.CastLocation);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: Dawntrail/Variant/V1MerchantsTale/V17YawningMaw.cs
            // Note: Arena bounds are a static circle (299.77, 681.98), radius 15.
            ActivatePersistentComponent(new GemHintsComponent(this));
        }

        private sealed class GemHintsComponent : EncounterComponent
        {
            private const uint OidGems = 0x4ACDu;
            private const uint AidInhale = 45719u;
            private const int MaxGems = 8;

            private static readonly Vector2 GemPos36 = new(295f, 692f);
            private static readonly Vector2 GemPos37 = new(287f, 684f);
            private static readonly Vector2 GemPos38 = new(297f, 670f);
            private static readonly Vector2 GemPos39 = new(313f, 679f);

            private readonly ulong[] _removedIds = new ulong[MaxGems];
            private int _removedCount;
            private readonly Vector2[] _removedCoords = new Vector2[4];
            private int _removedCoordCount;
            private bool _succ;

            public GemHintsComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_removedIds, 0, _removedCount);
                _removedCount = 0;
                Array.Clear(_removedCoords, 0, _removedCoordCount);
                _removedCoordCount = 0;
                _succ = false;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidInhale)
                    _succ = true;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidInhale)
                    _succ = false;
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.State != 0x00020001u)
                    return;
                var removed = mapEffect.Index switch
                {
                    0x36 => GemPos36,
                    0x37 => GemPos37,
                    0x38 => GemPos38,
                    0x39 => GemPos39,
                    _ => Vector2.Zero
                };
                if (removed == Vector2.Zero || _removedCoordCount >= _removedCoords.Length)
                    return;
                for (var i = 0; i < _removedCoordCount; i++)
                {
                    if (Vector2.DistanceSquared(_removedCoords[i], removed) <= 0.01f)
                        return;
                }
                _removedCoords[_removedCoordCount++] = removed;
            }

            private bool IsRemoved(in EncounterActor actor)
            {
                for (var i = 0; i < _removedCount; i++)
                {
                    if (_removedIds[i] == actor.EntityId)
                        return true;
                }
                for (var i = 0; i < _removedCoordCount; i++)
                {
                    if (Vector2.DistanceSquared(actor.PosXZ, _removedCoords[i]) <= 4f)
                    {
                        if (_removedCount < MaxGems)
                            _removedIds[_removedCount++] = actor.EntityId;
                        return true;
                    }
                }
                return false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var actors = world.Actors;
                var selfPos = world.Player.PosXZ;
                var selfRadius = world.Player.HitboxRadius;
                var aliveCount = 0;
                var closestPos = Vector2.Zero;
                var closestDist = float.MaxValue;

                for (var i = 0; i < actors.Length; i++)
                {
                    ref readonly var a = ref actors[i];
                    if (a.DataId != OidGems || a.IsDead || IsRemoved(in a))
                        continue;

                    aliveCount++;
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = OidGems ^ unchecked((uint)a.EntityId),
                        Kind = RadarMarkerKind.CircleRing,
                        PosXZ = a.PosXZ,
                        RadiusYalms = 4f,
                        Label = "gem"
                    });

                    var dist = Vector2.Distance(selfPos, a.PosXZ) - selfRadius - a.HitboxRadius;
                    if (dist < closestDist)
                    {
                        closestDist = dist;
                        closestPos = a.PosXZ;
                    }
                }

                if (aliveCount > 0)
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = 0UL,
                        DataId = 0x4AB2u,
                        Kind = PriorityTargetKind.Forbidden,
                        Priority = 100,
                        ReasonCode = "yawning_maw_invincible"
                    });
                }

                if (aliveCount > 0 && !_succ && closestDist < float.MaxValue)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = closestPos,
                        RadiusYalms = 4f,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 4f,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 1.5f,
                        IsMandatory = true
                    });
                }
            }
        }
    }
}
