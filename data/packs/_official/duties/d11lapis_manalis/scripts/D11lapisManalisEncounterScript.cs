using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D11lapisManalis;

/// <summary>
/// Generated from BossModReborn CFC 896 for duty 'd11lapis_manalis' (Territory 1097).
/// </summary>
public sealed class D11lapisManalisEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d11lapis_manalis";
    public const uint MapTerritoryId = 1097u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D11lapisManalisEncounterScript()
    {
        RegisterBoss(new D110AlbusGriffinModule(), [0x3D56u]);
        RegisterBoss(new D111AlbionModule(), [0x3CFEu]);
        RegisterBoss(new D112GalateaMagnaModule(), [0x3971u]);
        RegisterBoss(new D113CagnazzoModule(), [0x3AE2u]);
    }

    private sealed class D110AlbusGriffinModule : EncounterModule
    {
        public D110AlbusGriffinModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(47f, -570.5f), 8.5f, 11.5f, 0f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D11LapisManalis/D110AlbusGriffin.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 32535u, HazardShape.Cone, 9f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 32787u, HazardShape.Cone, 8f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 32786u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 32785u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 32785u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class D111AlbionModule : EncounterModule
    {
        public D111AlbionModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(24f, -744f), 19.5f, 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D11LapisManalis/D111Albion.cs
            ActivatePersistentComponent(new WildlifeCrossingComponent(this));
            ActivatePersistentComponent(new LineOfSightAoeComponent(this, 31364u, 60f, [0x3D04u], mode: LineOfSightMode.Radial));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 31363u, 6f, suppressHeadmarkerId: 139u, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 32783u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 32697u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 31359u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 31361u, HazardShape.Circle, 17f, 0f, 0f, AoeOriginSource.TargetActor, isChargeRect: false, defaultDurationSec: 5f, followSourceActor: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 32813u, HazardShape.Rect, 80f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 32814u, HazardShape.Rect, 80f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 31365u, StatusId = 0u, HeadmarkerId = 218u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        private sealed class WildlifeCrossingComponent : EncounterComponent
        {
            private const uint AidWildlifeCrossing = 31357u;
            private const uint OidWildBeasts1 = 0x3CFFu;
            private const uint OidWildBeasts2 = 0x3D00u;
            private const uint OidWildBeasts3 = 0x3D02u;
            private const uint OidWildBeasts4 = 0x3D01u;
            private const int MaxStampedes = 2;
            private const int MaxBeastsPerLane = 32;
            private const float SafetyTimeoutSec = 25f;

            private struct StampedeLane
            {
                public bool Active;
                public Vector2 OriginXZ;
                public float FacingRad;
                public int CastCount;
                public float ActivatedAtSec;
                public float ResetAtSec;
                public int BeastCount;
                public ulong FirstBeastId;
                public ulong LastBeastId;
                public Vector2 FirstBeastPosXZ;
                public Vector2 LastBeastPosXZ;
                public bool HasBeastPositions;
            }

            private readonly StampedeLane[] _lanes = new StampedeLane[MaxStampedes];
            private readonly ulong[,] _laneBeastIds = new ulong[MaxStampedes, MaxBeastsPerLane];
            private int _activeCount;

            public WildlifeCrossingComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                for (var i = 0; i < MaxStampedes; i++)
                {
                    _lanes[i] = default;
                    for (var j = 0; j < MaxBeastsPerLane; j++)
                        _laneBeastIds[i, j] = 0UL;
                }
                _activeCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidWildlifeCrossing);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.State != 0x00020001u)
                    return;

                Vector2 pos = mapEffect.Index switch
                {
                    0x21 => new(4f, -759f),
                    0x25 => new(44f, -759f),
                    0x22 => new(4f, -749f),
                    0x26 => new(44f, -749f),
                    0x23 => new(4f, -739f),
                    0x27 => new(44f, -739f),
                    0x24 => new(4f, -729f),
                    0x28 => new(44f, -729f),
                    _ => Vector2.Zero
                };
                if (pos == Vector2.Zero)
                    return;

                // X=4 runs West->East (+PI/2); X=44 runs East->West (-PI/2).
                var facing = MathF.Abs(pos.X - 4f) < 1f ? MathF.PI * 0.5f : -MathF.PI * 0.5f;
                for (var i = 0; i < MaxStampedes; i++)
                {
                    if (_lanes[i].Active)
                        continue;

                    _lanes[i] = new StampedeLane
                    {
                        Active = true,
                        OriginXZ = pos,
                        FacingRad = facing,
                        ActivatedAtSec = mapEffect.ObservedAtSec,
                        ResetAtSec = 0f
                    };
                    for (var j = 0; j < MaxBeastsPerLane; j++)
                        _laneBeastIds[i, j] = 0UL;
                    _activeCount++;
                    return;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidWildlifeCrossing || _activeCount == 0)
                    return;

                var posZ = caster.PosXZ.Y;
                for (var i = 0; i < MaxStampedes; i++)
                {
                    ref var lane = ref _lanes[i];
                    if (!lane.Active)
                        continue;

                    if (MathF.Abs(posZ - lane.OriginXZ.Y) < 1f)
                    {
                        lane.CastCount++;
                        if (lane.CastCount >= 30 && lane.ResetAtSec <= 0f)
                            lane.ResetAtSec = nowSec + 0.5f;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_activeCount == 0)
                    return;

                var now = world.NowSec;
                for (var i = 0; i < MaxStampedes; i++)
                {
                    ref var lane = ref _lanes[i];
                    if (!lane.Active)
                        continue;

                    if ((lane.ResetAtSec > 0f && now > lane.ResetAtSec) ||
                        (lane.ActivatedAtSec > 0f && now - lane.ActivatedAtSec > SafetyTimeoutSec))
                    {
                        lane = default;
                        for (var j = 0; j < MaxBeastsPerLane; j++)
                            _laneBeastIds[i, j] = 0UL;
                        _activeCount--;
                        continue;
                    }

                    if (lane.ActivatedAtSec <= 0f)
                        lane.ActivatedAtSec = now;

                    var dir = MechanicsMath.DirectionFromFacing(lane.FacingRad);
                    var side = new Vector2(-dir.Y, dir.X);

                    // Track newly entering beasts behind lane origin (front=0, back=10, halfWidth=5).
                    for (var a = 0; a < world.Actors.Length; a++)
                    {
                        ref readonly var actor = ref world.Actors[a];
                        if (!IsWildBeast(actor.DataId) || actor.IsDead)
                            continue;

                        var rel = actor.PosXZ - lane.OriginXZ;
                        var forward = Vector2.Dot(rel, dir);
                        var lateral = MathF.Abs(Vector2.Dot(rel, side));
                        if (forward >= -10f && forward <= 0f && lateral <= 5f)
                        {
                            if (!LaneContainsBeast(i, lane.BeastCount, actor.EntityId) && lane.BeastCount < MaxBeastsPerLane)
                            {
                                _laneBeastIds[i, lane.BeastCount++] = actor.EntityId;
                                if (lane.FirstBeastId == 0UL)
                                    lane.FirstBeastId = actor.EntityId;
                                lane.LastBeastId = actor.EntityId;
                            }
                        }
                    }

                    if (lane.BeastCount > 0)
                    {
                        var foundFirst = world.TryFindActor(lane.FirstBeastId, out var firstActor);
                        var foundLast = world.TryFindActor(lane.LastBeastId, out var lastActor);
                        if (foundFirst)
                            lane.FirstBeastPosXZ = firstActor.PosXZ;
                        if (foundLast)
                            lane.LastBeastPosXZ = lastActor.PosXZ;
                        lane.HasBeastPositions = foundFirst || foundLast || lane.HasBeastPositions;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_activeCount == 0)
                    return;

                var now = world.NowSec;
                for (var i = 0; i < MaxStampedes; i++)
                {
                    ref readonly var lane = ref _lanes[i];
                    if (!lane.Active)
                        continue;

                    var id = AidWildlifeCrossing + (uint)i * 100u;
                    if (!lane.HasBeastPositions)
                    {
                        // Pre-beast telegraph covers the entire 40y arena width so AI clears the lane immediately.
                        sink.SubmitHazard(HazardSpec.Rect(
                            lane.OriginXZ, lane.FacingRad, 40f, 5f, now, now + 2f,
                            backLengthYalms: 10f, id: id, dangerWeight: 4f, actionId: AidWildlifeCrossing));
                    }
                    else
                    {
                        var span = Vector2.Distance(lane.FirstBeastPosXZ, lane.LastBeastPosXZ);
                        var origin = new Vector2(lane.LastBeastPosXZ.X, lane.OriginXZ.Y);
                        sink.SubmitHazard(HazardSpec.Rect(
                            origin, lane.FacingRad, span + 30f, 5f, now, now + 1.5f,
                            backLengthYalms: 0f, id: id, dangerWeight: 5f, actionId: AidWildlifeCrossing));
                    }
                }
            }

            private bool LaneContainsBeast(int laneIdx, int count, ulong entityId)
            {
                for (var j = 0; j < count; j++)
                {
                    if (_laneBeastIds[laneIdx, j] == entityId)
                        return true;
                }
                return false;
            }

            private static bool IsWildBeast(uint dataId) =>
                dataId is OidWildBeasts1 or OidWildBeasts2 or OidWildBeasts3 or OidWildBeasts4;
        }
    }

    private sealed class D112GalateaMagnaModule : EncounterModule
    {
        public D112GalateaMagnaModule()
            : base(ArenaBoundsSpec.CustomMultiDiff(
                new Vector2(350f, -394f),
                19.5f,
                0f,
                [
                    ArenaCutout.Rect(new Vector2(350f, -373f), 20f, 2.25f),
                    ArenaCutout.Rect(new Vector2(350f, -414f), 20f, 1.25f)
                ]))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D11LapisManalis/D112GalateaMagna.cs
            ActivatePersistentComponent(new ScarecrowChaseComponent(this));
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [31377u, 31379u], [0f, 10f], [10f, 40f], intervalSec: 2.7f));
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [32622u, 32624u], [10f, 0f], [40f, 10f], intervalSec: 2.0f));
            ActivatePersistentComponent(new GlassyEyedComponent(this));
            ActivatePersistentComponent(new TenebrismTowersComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 31386u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Cleanse, ActionId = 0u, StatusId = 3364u, Severity = 4, HintCode = "cleanse" },
            ]));
        }

        private sealed class ScarecrowChaseComponent : EncounterComponent
        {
            private const uint AidScarecrowChase = 32703u;
            private const uint IconFirst = 336u;
            private const uint IconLast = 339u;
            private const int MaxEntries = 4;

            private struct CrossEntry
            {
                public Vector2 PosXZ;
                public float ActivateAtSec;
            }

            private readonly CrossEntry[] _entries = new CrossEntry[MaxEntries];
            private int _count;
            private bool _first = true;

            public ScarecrowChaseComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _count = 0;
                _first = true;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidScarecrowChase);
                for (var icon = IconFirst; icon <= IconLast; icon++)
                    sink.RegisterOwnedHeadmarkerId(icon);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId is < IconFirst or > IconLast || _count >= MaxEntries)
                    return;

                var activateAt = nowSec + 9.9f + (iconId - IconFirst) * 3f;
                _entries[_count++] = new CrossEntry { PosXZ = actor.PosXZ, ActivateAtSec = activateAt };
                if (_count == MaxEntries || (_count == 2 && _first))
                {
                    _first = false;
                    SortEntries();
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count > 0 && cast.ActionId == AidScarecrowChase)
                {
                    for (var i = 1; i < _count; i++)
                        _entries[i - 1] = _entries[i];
                    _entries[--_count] = default;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                while (_count > 0 && world.NowSec > _entries[0].ActivateAtSec + 0.5f)
                {
                    for (var i = 1; i < _count; i++)
                        _entries[i - 1] = _entries[i];
                    _entries[--_count] = default;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var emitCount = _count > 2 ? 2 : _count;
                for (var i = 0; i < emitCount; i++)
                {
                    ref readonly var e = ref _entries[i];
                    var start = MathF.Max(world.NowSec, e.ActivateAtSec - 2.0f);
                    sink.SubmitHazard(HazardSpec.Cross(
                        e.PosXZ, MathF.PI * 0.25f, 40f, 5f, start, e.ActivateAtSec,
                        id: AidScarecrowChase + (uint)i, dangerWeight: i == 0 ? 4f : 1.5f, actionId: AidScarecrowChase));
                }
            }

            private void SortEntries()
            {
                for (var i = 1; i < _count; i++)
                {
                    var key = _entries[i];
                    var j = i - 1;
                    while (j >= 0 && _entries[j].ActivateAtSec > key.ActivateAtSec)
                    {
                        _entries[j + 1] = _entries[j];
                        j--;
                    }
                    _entries[j + 1] = key;
                }
            }
        }

        private sealed class GlassyEyedComponent : EncounterComponent
        {
            private const uint SidGlassyEyed = 3511u;
            private const int MaxAffected = 8;

            private readonly ulong[] _entityIds = new ulong[MaxAffected];
            private readonly float[] _expireSecs = new float[MaxAffected];
            private int _count;

            public GlassyEyedComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId != SidGlassyEyed)
                    return;

                var expireAt = nowSec + MathF.Max(0.5f, status.RemainingSec);
                for (var i = 0; i < _count; i++)
                {
                    if (_entityIds[i] == actor.EntityId)
                    {
                        _expireSecs[i] = expireAt;
                        return;
                    }
                }
                if (_count < MaxAffected)
                {
                    _entityIds[_count] = actor.EntityId;
                    _expireSecs[_count] = expireAt;
                    _count++;
                }
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId != SidGlassyEyed)
                    return;

                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_entityIds[i] != actor.EntityId)
                        continue;
                    for (var j = i + 1; j < _count; j++)
                    {
                        _entityIds[j - 1] = _entityIds[j];
                        _expireSecs[j - 1] = _expireSecs[j];
                    }
                    _count--;
                    return;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _expireSecs[i] + 0.25f)
                    {
                        for (var j = i + 1; j < _count; j++)
                        {
                            _entityIds[j - 1] = _entityIds[j];
                            _expireSecs[j - 1] = _expireSecs[j];
                        }
                        _count--;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
                for (var i = 0; i < _count; i++)
                {
                    if (_entityIds[i] == world.Player.EntityId)
                        continue;

                    var expireAt = _expireSecs[i];
                    if (world.NowSec < expireAt - 10f)
                        continue;

                    if (!world.TryFindActor(_entityIds[i], out var target))
                        continue;

                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Gaze,
                        OriginXZ = target.PosXZ,
                        StartSec = MathF.Max(world.NowSec, expireAt - 2f),
                        EndSec = expireAt,
                        TargetPartyMask = selfMask
                    });
                }
            }
        }

        private sealed class TenebrismTowersComponent : EncounterComponent
        {
            private const uint AidBurst = 31383u;
            private readonly Towers _towers;

            public TenebrismTowersComponent(EncounterModule module) : base(module)
            {
                _towers = new Towers(module, 0u, defaultRadiusYalms: 5f, defaultMinSoakers: 1, defaultMaxSoakers: 1);
            }

            public override void Reset() => _towers.Reset();

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidBurst);
                _towers.RegisterOwnedIds(sink);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.State != 0x00010008u)
                    return;

                Vector2 pos = mapEffect.Index switch
                {
                    0x07 => new(350f, -404f),
                    0x08 => new(360f, -394f),
                    0x09 => new(350f, -384f),
                    0x0A => new(340f, -394f),
                    _ => Vector2.Zero
                };
                if (pos == Vector2.Zero)
                    return;

                _towers.AddTower(new TowerSpec
                {
                    SourceEntityId = 0UL,
                    PosXZ = pos,
                    RadiusYalms = 5f,
                    MinSoakers = 1,
                    MaxSoakers = 1,
                    ResolveAtSec = mapEffect.ObservedAtSec + 6f
                });
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidBurst)
                    _towers.RemoveTower(0UL, caster.PosXZ);
            }

            public override void Update(in EncounterWorldView world) => _towers.Update(in world);

            public override void Emit(in EncounterWorldView world, IMechanicSink sink) => _towers.Emit(in world, sink);
        }
    }

    private sealed class D113CagnazzoModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(-250f, 130f);
        private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.Rect(ArenaCenter, 29.5f, 29.5f);
        private static readonly ArenaBoundsSpec SmallerArena = ArenaBoundsSpec.Rect(ArenaCenter, 20f, 20f);

        public D113CagnazzoModule()
            : base(DefaultArena)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D11LapisManalis/D113Cagnazzo.cs
            ActivatePersistentComponent(new StygianDelugeArenaChangeComponent(this));
            ActivatePersistentComponent(new TsunamiComponent(this));
            ActivatePersistentComponent(new SpringTideHydroFallComponent(this));
            ActivatePersistentComponent(new HydraulicRamComponent(this));
            ActivatePersistentComponent(new HydrobombComponent(this));
            ActivatePersistentComponent(new AntediluvianAndBodySlamComponent(this));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 4f, actionId: 31118u, iconId: 230u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 31136u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 139u, 6f, durationSec: 5f, clearActionId: 31134u));
            ActivatePersistentComponent(new KnockbackComponent(this, 31122u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 31123u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7.5f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 50f, 0.262f, actionId: 0u, iconId: 0u, tetherId: 1u, isTankBuster: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 32691u, HazardShape.Cone, 50f, 0.262f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 31113u, HazardShape.Cone, 50f, 0.262f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 31139u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 31110u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class StygianDelugeArenaChangeComponent : EncounterComponent
        {
            private const uint AidStygianDeluge = 31139u;
            private bool _warningActive;
            private float _warningEndSec;
            private bool _shrunk;

            public StygianDelugeArenaChangeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _warningActive = false;
                _shrunk = false;
                Module.ClearArenaModifier(10);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidStygianDeluge && !_shrunk)
                {
                    _warningActive = true;
                    _warningEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.7f;
                }
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x00 && mapEffect.State == 0x00020001u)
                {
                    _shrunk = true;
                    _warningActive = false;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, SmallerArena);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_warningActive && world.NowSec > _warningEndSec + 0.2f)
                    _warningActive = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                sink.SetArenaBounds(_shrunk ? SmallerArena : DefaultArena);
                if (!_warningActive)
                    return;

                var now = world.NowSec;
                // Outer ring between square half-extent 20 and 29.5.
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(ArenaCenter.X, ArenaCenter.Y - 24.75f), 0f, 4.75f, 29.5f, now, _warningEndSec, backLengthYalms: 4.75f, id: AidStygianDeluge + 1u, actionId: AidStygianDeluge));
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(ArenaCenter.X, ArenaCenter.Y + 24.75f), 0f, 4.75f, 29.5f, now, _warningEndSec, backLengthYalms: 4.75f, id: AidStygianDeluge + 2u, actionId: AidStygianDeluge));
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(ArenaCenter.X - 24.75f, ArenaCenter.Y), 0f, 20f, 4.75f, now, _warningEndSec, backLengthYalms: 20f, id: AidStygianDeluge + 3u, actionId: AidStygianDeluge));
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(ArenaCenter.X + 24.75f, ArenaCenter.Y), 0f, 20f, 4.75f, now, _warningEndSec, backLengthYalms: 20f, id: AidStygianDeluge + 4u, actionId: AidStygianDeluge));
            }
        }

        private sealed class TsunamiComponent : EncounterComponent
        {
            private const ushort YellLimitBreakStart = 15175;
            private const uint AidTsunami = 31137u;
            private bool _active;
            private float _endSec;

            public TsunamiComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void OnActorNpcYell(in EncounterActor actor, ushort yellId, float nowSec)
            {
                if (yellId == YellLimitBreakStart)
                {
                    _active = true;
                    _endSec = nowSec + 5.5f;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidTsunami)
                    _active = false;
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
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidTsunami,
                    TriggerAtSec = _endSec,
                    Severity = 4,
                    HintCode = "tsunami"
                });
            }
        }

        private sealed class SpringTideHydroFallComponent : EncounterComponent
        {
            private const uint IconStack = 161u;
            private const uint AidSpringTide = 31135u;
            private const uint AidHydrofall2 = 31376u;
            private bool _active;
            private ulong _targetEntityId;
            private float _endSec;

            public SpringTideHydroFallComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _targetEntityId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconStack);
                sink.RegisterOwnedActionId(AidSpringTide);
                sink.RegisterOwnedActionId(AidHydrofall2);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != IconStack)
                    return;
                _active = true;
                _targetEntityId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
                _endSec = nowSec + 5.0f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidSpringTide or AidHydrofall2)
                {
                    _active = false;
                    _targetEntityId = 0UL;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.5f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || !world.TryFindActor(_targetEntityId, out var target))
                    return;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StackOnAlly,
                    TargetXZ = target.PosXZ,
                    RadiusYalms = 6f,
                    TargetEntityId = target.EntityId,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 5f,
                    StartSec = world.NowSec,
                    EndSec = _endSec,
                    IsMandatory = true
                });
            }
        }

        private sealed class AntediluvianAndBodySlamComponent : EncounterComponent
        {
            private const uint AidAntediluvian = 31120u;
            private const uint AidBodySlamKB = 31122u;
            private const int MaxCasts = 8;

            private struct CastCircle
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float StartSec;
                public float EndSec;
            }

            private readonly CastCircle[] _circles = new CastCircle[MaxCasts];
            private int _count;
            private int _numCasts;
            private bool _kbActive;
            private Vector2 _kbOriginXZ;
            private float _kbEndSec;

            public AntediluvianAndBodySlamComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _count = 0;
                _numCasts = 0;
                _kbActive = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidAntediluvian);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidAntediluvian && _count < MaxCasts)
                {
                    _circles[_count++] = new CastCircle
                    {
                        CasterId = caster.EntityId,
                        OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        StartSec = nowSec,
                        EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.5f
                    };
                }
                else if (cast.ActionId == AidBodySlamKB)
                {
                    _kbActive = true;
                    _kbOriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _kbEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.5f;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidAntediluvian)
                {
                    for (var i = _count - 1; i >= 0; i--)
                    {
                        if (_circles[i].CasterId != caster.EntityId)
                            continue;
                        for (var j = i + 1; j < _count; j++)
                            _circles[j - 1] = _circles[j];
                        _count--;
                        break;
                    }
                    _numCasts++;
                    if (_numCasts >= 6)
                        _numCasts = 0;
                }
                else if (cast.ActionId == AidBodySlamKB)
                {
                    _kbActive = false;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_kbActive && world.NowSec > _kbEndSec + 0.15f)
                    _kbActive = false;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _circles[i].EndSec + 0.15f)
                    {
                        for (var j = i + 1; j < _count; j++)
                            _circles[j - 1] = _circles[j];
                        _count--;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var c = ref _circles[i];
                    sink.SubmitHazard(HazardSpec.Circle(c.OriginXZ, 15f, c.StartSec, c.EndSec, id: AidAntediluvian + (uint)i, actionId: AidAntediluvian));
                }

                // Stay inside 10y of BodySlamKB origin once the final wave of Antediluvian puddles resolves.
                if (_kbActive && _numCasts >= 4)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = _kbOriginXZ,
                        RadiusYalms = 10f,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 6f,
                        StartSec = world.NowSec,
                        EndSec = _kbEndSec,
                        DeadbandYalms = 8f,
                        IsMandatory = false,
                        RequiresExactOccupancy = false
                    });
                }
            }
        }

        private sealed class HydraulicRamComponent : EncounterComponent
        {
            private const uint AidTelegraph = 32693u;
            private const uint AidResolve = 32694u;
            private const int MaxEntries = 6;

            private struct RamEntry
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float LengthYalms;
                public float EndSec;
            }

            private readonly RamEntry[] _entries = new RamEntry[MaxEntries];
            private int _count;

            public HydraulicRamComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidTelegraph);
                sink.RegisterOwnedActionId(AidResolve);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidTelegraph || _count >= MaxEntries)
                    return;

                var target = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var dir = target - caster.PosXZ;
                var len = dir.Length();
                if (len < 0.5f)
                    return;

                _entries[_count++] = new RamEntry
                {
                    OriginXZ = caster.PosXZ,
                    FacingRad = MechanicsMath.FacingFromDirection(dir),
                    LengthYalms = len,
                    EndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 2f) + 5.7f
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count > 0 && cast.ActionId == AidResolve)
                {
                    for (var i = 1; i < _count; i++)
                        _entries[i - 1] = _entries[i];
                    _entries[--_count] = default;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                while (_count > 0 && world.NowSec > _entries[0].EndSec + 1.0f)
                {
                    for (var i = 1; i < _count; i++)
                        _entries[i - 1] = _entries[i];
                    _entries[--_count] = default;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    sink.SubmitHazard(HazardSpec.Rect(
                        e.OriginXZ, e.FacingRad, e.LengthYalms, 4f, world.NowSec, e.EndSec,
                        id: AidResolve + (uint)i, dangerWeight: i == 0 && _count > 1 ? 3f : 1.5f, actionId: AidResolve));
                }
            }
        }

        private sealed class HydrobombComponent : EncounterComponent
        {
            private const uint AidTelegraph = 32695u;
            private const uint AidResolve = 32696u;
            private const int MaxEntries = 12;

            private struct BombEntry
            {
                public Vector2 PosXZ;
                public float EndSec;
            }

            private readonly BombEntry[] _entries = new BombEntry[MaxEntries];
            private int _count;

            public HydrobombComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidTelegraph);
                sink.RegisterOwnedActionId(AidResolve);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidTelegraph || _count >= MaxEntries)
                    return;

                _entries[_count++] = new BombEntry
                {
                    PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    EndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 2f) + 6.1f
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count > 0 && cast.ActionId == AidResolve)
                {
                    for (var i = 1; i < _count; i++)
                        _entries[i - 1] = _entries[i];
                    _entries[--_count] = default;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                while (_count > 0 && world.NowSec > _entries[0].EndSec + 1.0f)
                {
                    for (var i = 1; i < _count; i++)
                        _entries[i - 1] = _entries[i];
                    _entries[--_count] = default;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    sink.SubmitHazard(HazardSpec.Circle(
                        e.PosXZ, 4f, world.NowSec, e.EndSec,
                        id: AidResolve + (uint)i, dangerWeight: i < 2 && _count > 2 ? 3f : 1.5f, actionId: AidResolve));
                }
            }
        }
    }
}
