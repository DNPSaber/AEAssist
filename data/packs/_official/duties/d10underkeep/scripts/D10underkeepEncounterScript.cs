using System.Numerics;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D10underkeep;

/// <summary>
/// Encounter script for Underkeep (Territory 1266, CFC 1027).
/// Verified against BossModReborn Dawntrail/Dungeon/D10Underkeep/*.cs.
/// </summary>
public sealed class D10underkeepEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d10underkeep";
    public const uint MapTerritoryId = 1266u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D10underkeepEncounterScript()
    {
        RegisterBoss(new D103ValiaPiraModule(), [0x478Eu]);
        RegisterBoss(new D101GargantModule(), [0x4791u]);
        RegisterBoss(new D102SoldierS0Module(), [0x47ADu]);
    }

    private sealed class D103ValiaPiraModule : EncounterModule
    {
        public D103ValiaPiraModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, -331f), 17.5f, 17.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D10Underkeep/D103ValiaPira.cs
            ActivatePersistentComponent(new EnforcementRayComponent(this));
            ActivatePersistentComponent(new LineStackComponent(this, iconId: 525u, resolveActionId: 42540u, lengthYalms: 40f, halfWidthYalms: 4f, durationSec: 5.3f, castActionId: 0u));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 42524u, 5f, suppressHeadmarkerId: 376u, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42738u, HazardShape.Cone, 30f, MathF.PI * 0.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 26f, 25f * (MathF.PI / 180f), actionId: 43261u, iconId: 586u, tetherId: 0u, isTankBuster: false, defaultDurationSec: 7.4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42521u, HazardShape.Cone, 26f, 25f * (MathF.PI / 180f), 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43130u, HazardShape.Rect, 40f, 4.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 42525u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class EnforcementRayComponent : EncounterComponent
        {
            private const uint OidCoordinateBit2 = 0x47B5u;
            private const uint TetherOrbTeleport = 282u;
            private const uint AidEnforcementRay = 42737u;

            private struct RayEntry
            {
                public uint HazardId;
                public Vector2 OriginXZ;
                public float StartSec;
                public float EndSec;
            }

            private struct PendingTeleport
            {
                public Vector2 DestPosXZ;
                public ulong TargetEntityId;
                public float ObservedAtSec;
            }

            private readonly RayEntry[] _aoes = new RayEntry[3];
            private int _count;
            private readonly Vector2[] _startPositions = new Vector2[2];
            private int _startPosCount;
            private Vector2 _center;
            private bool _hasCenter;
            private bool _teleported;
            private int _numCasts;
            private uint _seq = 1u;

            private readonly PendingTeleport[] _pendingTeleports = new PendingTeleport[4];
            private int _pendingCount;

            public EnforcementRayComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_aoes, 0, _count);
                _count = 0;
                _startPosCount = 0;
                _center = default;
                _hasCenter = false;
                _teleported = false;
                _numCasts = 0;
                _pendingCount = 0;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidEnforcementRay);
                sink.RegisterOwnedTetherId(TetherOrbTeleport);
            }

            public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
            {
                if (timelineId == 0x11DA && !_teleported)
                {
                    if (_count < _aoes.Length)
                    {
                        _aoes[_count++] = new RayEntry
                        {
                            HazardId = AidEnforcementRay ^ (_seq++ * 2654435761u),
                            OriginXZ = actor.PosXZ,
                            StartSec = nowSec,
                            EndSec = 0f
                        };
                        if (_hasCenter)
                            UpdateAoeTimings(nowSec);
                    }
                }
                else if (timelineId == 0x11D5)
                {
                    if (_startPosCount < 2)
                        _startPositions[_startPosCount++] = actor.PosXZ;
                    if (_startPosCount == 2)
                    {
                        _center = (_startPositions[0] + _startPositions[1]) * 0.5f;
                        _hasCenter = true;
                        UpdateAoeTimings(nowSec);
                    }
                }
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (source.DataId == OidCoordinateBit2 && tether.TetherId == TetherOrbTeleport && _pendingCount < _pendingTeleports.Length)
                {
                    _teleported = true;
                    _pendingTeleports[_pendingCount++] = new PendingTeleport
                    {
                        DestPosXZ = source.PosXZ,
                        TargetEntityId = tether.TargetEntityId,
                        ObservedAtSec = nowSec
                    };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidEnforcementRay)
                    return;

                var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                for (var i = 0; i < _count; i++)
                {
                    if (Vector2.DistanceSquared(_aoes[i].OriginXZ, loc) <= 1f)
                    {
                        RemoveAt(i);
                        if (_count == 0)
                        {
                            _teleported = false;
                            _hasCenter = false;
                            _center = default;
                            _startPosCount = 0;
                            _pendingCount = 0;
                            _numCasts++;
                        }
                        return;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_pendingCount > 0)
                {
                    for (var p = 0; p < _pendingCount; p++)
                    {
                        ref readonly var tp = ref _pendingTeleports[p];
                        if (!world.TryFindActor(tp.TargetEntityId, out var target))
                            continue;

                        for (var i = 0; i < _count; i++)
                        {
                            if (Vector2.DistanceSquared(_aoes[i].OriginXZ, target.PosXZ) <= 1f)
                            {
                                _aoes[i].OriginXZ = tp.DestPosXZ;
                                break;
                            }
                        }

                        SortAoes();
                        var t0 = _numCasts == 1 ? 2.8f : 0.6f;
                        var t1 = 7.9f;
                        var t2 = 14.4f;
                        if (_count > 0) _aoes[0].EndSec = tp.ObservedAtSec + t0;
                        if (_count > 1) _aoes[1].EndSec = tp.ObservedAtSec + t1;
                        if (_count > 2 && _numCasts != 1) _aoes[2].EndSec = tp.ObservedAtSec + t2;
                    }
                    _pendingCount = 0;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0 || _aoes[0].EndSec <= 0f)
                    return;
                ref readonly var first = ref _aoes[0];
                sink.SubmitHazard(HazardSpec.Cross(first.OriginXZ, 0f, 36f, 4.5f, first.StartSec, first.EndSec, id: first.HazardId, actionId: AidEnforcementRay));
            }

            private void UpdateAoeTimings(float nowSec)
            {
                if (_count <= 1)
                    return;
                SortAoes();
                var activation = _numCasts switch
                {
                    0 => 8.3f,
                    1 => 11.4f,
                    _ => 7.3f
                };
                _aoes[0].EndSec = nowSec + activation;
                if (_numCasts == 0)
                    _aoes[1].EndSec = nowSec + 11.4f;
            }

            private void SortAoes()
            {
                if (_count < 2)
                    return;
                if (Vector2.DistanceSquared(_aoes[0].OriginXZ, _center) > Vector2.DistanceSquared(_aoes[1].OriginXZ, _center))
                {
                    var tmp = _aoes[0];
                    _aoes[0] = _aoes[1];
                    _aoes[1] = tmp;
                }
                if (_count == 3)
                {
                    if (Vector2.DistanceSquared(_aoes[0].OriginXZ, _center) > Vector2.DistanceSquared(_aoes[2].OriginXZ, _center))
                    {
                        var tmp = _aoes[0];
                        _aoes[0] = _aoes[2];
                        _aoes[2] = tmp;
                    }
                    if (Vector2.DistanceSquared(_aoes[1].OriginXZ, _center) > Vector2.DistanceSquared(_aoes[2].OriginXZ, _center))
                    {
                        var tmp = _aoes[1];
                        _aoes[1] = _aoes[2];
                        _aoes[2] = tmp;
                    }
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_aoes, index + 1, _aoes, index, remaining);
                _aoes[--_count] = default;
            }
        }
    }

    private sealed class D101GargantModule : EncounterModule
    {
        public D101GargantModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-248f, 122f), 14.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D10Underkeep/D101Gargant.cs
            // Static circular arena radius 14.5f centered at (-248, 122).
            ActivatePersistentComponent(new SphereShatterComponent(this));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 43160u, 5f, suppressHeadmarkerId: 558u, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43161u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42546u, HazardShape.Rect, 30f, 15f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42543u, HazardShape.Rect, 30f, 7.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 42548u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 42544u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 42547u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class SphereShatterComponent : EncounterComponent
        {
            private const uint OidSandSphere = 0x4792u;
            private const uint AidShatter1 = 42545u;
            private const uint AidShatter2 = 43135u;

            private struct SphereEntry
            {
                public uint HazardId;
                public Vector2 OriginXZ;
                public float StartSec;
                public float EndSec;
            }

            private readonly SphereEntry[] _entries = new SphereEntry[16];
            private int _count;
            private uint _seq = 1u;

            public SphereShatterComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidShatter1);
                sink.RegisterOwnedActionId(AidShatter2);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidSandSphere || _count >= _entries.Length)
                    return;
                _entries[_count++] = new SphereEntry
                {
                    HazardId = AidShatter1 ^ (_seq++ * 2654435761u),
                    OriginXZ = actor.PosXZ,
                    StartSec = nowSec,
                    EndSec = nowSec + 7.9f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count != 0 && (cast.ActionId == AidShatter1 || cast.ActionId == AidShatter2))
                    RemoveAt(0);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 1f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;
                var minEndSec = float.MaxValue;
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].EndSec >= world.NowSec - 0.1f && _entries[i].EndSec < minEndSec)
                        minEndSec = _entries[i].EndSec;
                }
                if (minEndSec == float.MaxValue)
                    return;
                var deadline = minEndSec + 1f;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    if (e.EndSec < world.NowSec - 0.1f || e.EndSec >= deadline)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(e.OriginXZ, 6f, e.StartSec, e.EndSec, id: e.HazardId, actionId: AidShatter1));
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

    private sealed class D102SoldierS0Module : EncounterModule
    {
        public D102SoldierS0Module()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, -182f), 15.5f, 15.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D10Underkeep/D102SoldierS0.cs
            ActivatePersistentComponent(new SectorBisectorComponent(this));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60f, 15f * (MathF.PI / 180f), actionId: 42575u, iconId: 591u, tetherId: 0u, isTankBuster: false, defaultDurationSec: 5.1f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 43139u, 6f, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42573u, HazardShape.Rect, 55f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 43136u, HeadmarkerId = 218u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 42579u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class SectorBisectorComponent : EncounterComponent
        {
            private const uint OidClone = 0x47AEu;
            private const uint TetherInitial = 313u;
            private const uint TetherEnd = 327u;
            private const uint AidCloneVisual2 = 43163u;
            private const uint AidCloneVisual5 = 43164u;
            private const uint AidResolve1 = 42566u;
            private const uint AidResolve2 = 42567u;

            private struct TetherPair
            {
                public ulong SourceId;
                public ulong TargetId;
            }

            private readonly TetherPair[] _tethers = new TetherPair[8];
            private int _tetherCount;
            private int _cloneCount;
            private bool _directionRight; // false = left (+90), true = right (-90)
            private bool _active;
            private ulong _firstCloneId;

            private bool _hasAoe;
            private Vector2 _aoeOrigin;
            private float _aoeFacing;
            private float _aoeStartSec;
            private float _aoeEndSec;

            public SectorBisectorComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_tethers, 0, _tetherCount);
                _tetherCount = 0;
                _cloneCount = 0;
                _directionRight = false;
                _active = false;
                _firstCloneId = 0UL;
                _hasAoe = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidResolve1);
                sink.RegisterOwnedActionId(AidResolve2);
                sink.RegisterOwnedTetherId(TetherInitial);
                sink.RegisterOwnedTetherId(TetherEnd);
            }

            public override void OnActorModelStateChanged(in EncounterActor actor, ushort oldState, ushort newState, float nowSec)
            {
                if (actor.DataId != OidClone)
                    return;
                if (newState == 5)
                    _directionRight = false;
                else if (newState == 6)
                    _directionRight = true;
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId == TetherInitial)
                {
                    _cloneCount++;
                }
                else if (tether.TetherId == TetherEnd && _tetherCount < _tethers.Length)
                {
                    _tethers[_tetherCount++] = new TetherPair
                    {
                        SourceId = source.EntityId,
                        TargetId = tether.TargetEntityId
                    };
                }
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (!_active || (tether.TetherId != 0u && tether.TetherId != TetherEnd))
                    return;
                for (var i = 0; i < _tetherCount; i++)
                {
                    if (_tethers[i].SourceId == source.EntityId)
                    {
                        RemoveTetherAt(i);
                        return;
                    }
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_firstCloneId == 0UL && (cast.ActionId == AidCloneVisual2 || cast.ActionId == AidCloneVisual5))
                {
                    _active = true;
                    _firstCloneId = caster.EntityId;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidResolve1 || cast.ActionId == AidResolve2)
                {
                    Reset();
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && _firstCloneId != 0UL && !_hasAoe && _tetherCount < _cloneCount)
                {
                    for (var i = 0; i < _tetherCount; i++)
                    {
                        if (_tethers[i].SourceId != _firstCloneId)
                            continue;
                        if (world.TryFindActor(_tethers[i].TargetId, out var target))
                        {
                            _active = false;
                            _hasAoe = true;
                            _aoeOrigin = target.PosXZ;
                            _aoeFacing = MechanicsMath.NormalizeSignedAngle(
                                target.FacingRad + ((_directionRight ? -1f : 1f) * (MathF.PI * 0.5f)));
                            _aoeStartSec = world.NowSec;
                            _aoeEndSec = world.NowSec + (_cloneCount == 6 ? 4.2f : 5.9f);
                        }
                        return;
                    }
                }

                if (_hasAoe && world.NowSec > _aoeEndSec + 1f)
                {
                    _hasAoe = false;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_hasAoe)
                    return;
                sink.SubmitHazard(HazardSpec.Cone(_aoeOrigin, _aoeFacing, 45f, MathF.PI * 0.5f, _aoeStartSec, _aoeEndSec, id: AidResolve1, actionId: AidResolve1, dangerWeight: 2f));
            }

            private void RemoveTetherAt(int index)
            {
                var remaining = _tetherCount - index - 1;
                if (remaining > 0)
                    Array.Copy(_tethers, index + 1, _tethers, index, remaining);
                _tethers[--_tetherCount] = default;
            }
        }
    }
}
