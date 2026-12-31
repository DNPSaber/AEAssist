using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D06amaurot;

/// <summary>
/// Encounter script for Amaurot (CFC 652, Territory 838).
/// Matched against BossModReborn Shadowbringers/Dungeon/D06Amaurot/*.cs.
/// </summary>
public sealed class D06amaurotEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d06amaurot";
    public const uint MapTerritoryId = 838u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D06amaurotEncounterScript()
    {
        RegisterBoss(new D061FirstBeastModule(), [0x27B6u]);
        RegisterBoss(new D062BellwetherModule(), [0x27B8u]);
        RegisterBoss(new D063TherionModule(), [0x27C1u]);
    }

    private sealed class D061FirstBeastModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(-80f, 82f);

        public D061FirstBeastModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenter, 19.5f, 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D06Amaurot/D061TheFirstBeast.cs
            ActivatePersistentComponent(new MeteorsComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15566u, HazardShape.Cone, 9f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15564u, HazardShape.Rect, 35f, 20f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15562u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 17108u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15565u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15558u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 13642u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 15560u, 6f, suppressHeadmarkerId: 139u, defaultDurationSec: 5.2f));
            ActivatePersistentComponent(new LineOfSightAoeComponent(this, 15563u, 70f, [0x29DCu], mode: LineOfSightMode.Radial, defaultDurationSec: 12f));
        }

        /// <summary>Meteor placement (icon 57 -> FallenStar 0x29DC): bait targets to [14, 16] edge band; others keep 10y away.</summary>
        private sealed class MeteorsComponent : EncounterComponent
        {
            private const uint IconMeteor = 57u;
            private const uint FallenStarDataId = 0x29DCu;
            private const float MeteorRadius = 10f;
            private const int MaxBaits = 8;

            private struct Bait
            {
                public ulong TargetId;
                public float StartSec;
                public float EndSec;
            }

            private readonly Bait[] _baits = new Bait[MaxBaits];
            private int _count;

            public MeteorsComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_baits, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedHeadmarkerId(IconMeteor);

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != IconMeteor || targetEntityId == 0UL || _count >= MaxBaits)
                    return;
                _baits[_count++] = new Bait { TargetId = targetEntityId, StartSec = nowSec, EndSec = nowSec + 8.1f };
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == FallenStarDataId)
                    Reset();
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _baits[i].EndSec + 0.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var selfId = world.Player.EntityId;
                var selfTargeted = false;
                var selfStart = 0f;
                var selfEnd = 0f;

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var b = ref _baits[i];
                    if (b.TargetId == selfId)
                    {
                        selfTargeted = true;
                        selfStart = b.StartSec;
                        selfEnd = b.EndSec;
                        continue;
                    }
                    if (!world.TryFindActor(b.TargetId, out var target) || target.IsDead)
                        continue;
                    var circle = HazardSpec.Circle(target.PosXZ, MeteorRadius, b.StartSec, b.EndSec,
                        HazardCertainty.AllyOwnedDynamic, b.TargetId, IconMeteor ^ unchecked((uint)b.TargetId), dangerWeight: 2f);
                    sink.SubmitHazard(in circle);
                }

                if (selfTargeted)
                {
                    // Inner 14y square is forbidden (place meteor outside center); outer >16y margin is forbidden (keep off walls).
                    var inner = HazardSpec.Rect(ArenaCenter, 0f, 14f, 14f, selfStart, selfEnd, backLengthYalms: 14f, id: 0x57000001u, dangerWeight: 2f);
                    var north = HazardSpec.Rect(new Vector2(ArenaCenter.X, ArenaCenter.Y - 19f), 0f, 3f, 20f, selfStart, selfEnd, backLengthYalms: 3f, id: 0x57000002u, dangerWeight: 2f);
                    var south = HazardSpec.Rect(new Vector2(ArenaCenter.X, ArenaCenter.Y + 19f), 0f, 3f, 20f, selfStart, selfEnd, backLengthYalms: 3f, id: 0x57000003u, dangerWeight: 2f);
                    var west = HazardSpec.Rect(new Vector2(ArenaCenter.X - 19f, ArenaCenter.Y), 0f, 20f, 3f, selfStart, selfEnd, backLengthYalms: 20f, id: 0x57000004u, dangerWeight: 2f);
                    var east = HazardSpec.Rect(new Vector2(ArenaCenter.X + 19f, ArenaCenter.Y), 0f, 20f, 3f, selfStart, selfEnd, backLengthYalms: 20f, id: 0x57000005u, dangerWeight: 2f);
                    sink.SubmitHazard(in inner);
                    sink.SubmitHazard(in north);
                    sink.SubmitHazard(in south);
                    sink.SubmitHazard(in west);
                    sink.SubmitHazard(in east);
                }
            }

            private void RemoveAt(int index)
            {
                var rem = _count - index - 1;
                if (rem > 0)
                    Array.Copy(_baits, index + 1, _baits, index, rem);
                _baits[--_count] = default;
            }
        }
    }

    private sealed class D062BellwetherModule : EncounterModule
    {
        private static ArenaBoundsSpec BuildArena() =>
            ArenaBoundsSpec.CustomMultiDiff(
                new Vector2(60f, -361f),
                19.5f,
                0f,
                [ArenaCutout.Rect(new Vector2(60.024f, -340.815f), 20f, 1.25f)]);

        public D062BellwetherModule()
            : base(BuildArena())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D06Amaurot/D062Bellwether.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 16765u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15572u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15571u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 15567u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 15568u, StatusId = 0u, Severity = 5, HintCode = "enrage" },
            ]));
        }
    }

    private sealed class D063TherionModule : EncounterModule
    {
        public D063TherionModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, -45f), 10f, 30f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D06Amaurot/D063Therion.cs
            ActivatePersistentComponent(new BorderAndApokalypsisComponent(this));
            ActivatePersistentComponent(new DeathlyRayThereionComponent(this));
            ActivatePersistentComponent(new DeathlyRayFacesComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15586u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15578u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 15587u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Tracks breaking side alcoves, shrinking main bridge bounds, and Apokalypsis (15575/15577).</summary>
        private sealed class BorderAndApokalypsisComponent : EncounterComponent
        {
            private const uint AidApokalypsisFirst = 15575u;
            private const uint AidApokalypsisRest = 15577u;
            private const float MaxMatchSq = 25f;

            private static readonly Vector2[] AlcovePositions =
            [
                new(-12f, -71f), new(12f, -71f),
                new(-12f, -51f), new(12f, -51f),
                new(-12f, -31f), new(12f, -31f),
                new(-12f, -17f), new(12f, -17f),
            ];

            private readonly bool[] _broken = new bool[8];
            private readonly bool[] _breaking = new bool[8];
            private int _brokenCount;
            private bool _apoActive;
            private Vector2 _apoOriginXZ;
            private float _apoFacingRad;
            private float _apoEndSec;
            private int _apoCasts;

            public BorderAndApokalypsisComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_broken, 0, _broken.Length);
                Array.Clear(_breaking, 0, _breaking.Length);
                _brokenCount = 0;
                _apoActive = false;
                _apoCasts = 0;
                Module.ClearArenaModifier(10);
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidApokalypsisFirst);
                sink.RegisterOwnedActionId(AidApokalypsisRest);
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                var stateA = ((uint)param1 << 16) | param2;
                var stateB = ((uint)param2 << 16) | param1;
                var isBroken = stateA == 0x00040008u || stateB == 0x00040008u;
                var isBreaking = stateA == 0x00100020u || stateB == 0x00100020u;
                if (!isBroken && !isBreaking)
                    return;

                for (var i = 0; i < AlcovePositions.Length; i++)
                {
                    if (Vector2.DistanceSquared(actor.PosXZ, AlcovePositions[i]) > MaxMatchSq)
                        continue;

                    if (isBroken)
                    {
                        _breaking[i] = false;
                        if (!_broken[i])
                        {
                            _broken[i] = true;
                            _brokenCount++;
                            UpdateArenaBounds();
                        }
                    }
                    else
                    {
                        _breaking[i] = true;
                    }
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidApokalypsisFirst)
                    return;
                var breakingCount = 0;
                for (var i = 0; i < 8; i++)
                {
                    if (_breaking[i] && !_broken[i])
                        breakingCount++;
                }
                if ((8 - _brokenCount) - breakingCount >= 1)
                {
                    _apoActive = true;
                    _apoOriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _apoFacingRad = cast.RotationRad;
                    _apoEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
                    _apoCasts = 0;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidApokalypsisRest && ++_apoCasts >= 4)
                {
                    _apoActive = false;
                    _apoCasts = 0;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_apoCasts == 0)
                {
                    for (var i = 0; i < 8; i++)
                    {
                        if (!_breaking[i] || _broken[i])
                            continue;
                        var plat = HazardSpec.Rect(AlcovePositions[i], 0f, 2f, 2f, world.NowSec, world.NowSec + 6f, backLengthYalms: 2f, id: 0x63000000u ^ (uint)i, dangerWeight: 5f);
                        sink.SubmitHazard(in plat);
                    }
                }

                var apoEndSec = _apoEndSec;
                if (_apoActive && apoEndSec > world.NowSec)
                {
                    var spec = HazardSpec.Rect(_apoOriginXZ, _apoFacingRad, 76f, 10f, MathF.Max(world.NowSec, apoEndSec - 0.8f), apoEndSec, id: AidApokalypsisFirst, actionId: AidApokalypsisFirst, dangerWeight: 2f);
                    sink.SubmitHazard(in spec);
                }
            }

            private void UpdateArenaBounds()
            {
                // Shrinks northward bridge sections after 1st and 3rd alcoves break.
                if (_brokenCount >= 3)
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Rect(new Vector2(0f, -25f), 10f, 10f));
                else if (_brokenCount >= 1)
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Rect(new Vector2(0f, -35f), 10f, 20f));
            }
        }

        /// <summary>DeathlyRayThereion (17107 -> 4x 15585): persistent center laser beam.</summary>
        private sealed class DeathlyRayThereionComponent : EncounterComponent
        {
            private const uint AidVisual = 17107u;
            private const uint AidRest = 15585u;

            private bool _active;
            private Vector2 _originXZ;
            private float _facingRad;
            private float _endSec;
            private int _numCasts;

            public DeathlyRayThereionComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _numCasts = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidVisual);
                sink.RegisterOwnedActionId(AidRest);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidVisual)
                    return;
                _active = true;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _facingRad = cast.RotationRad;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                _numCasts = 0;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidRest && ++_numCasts >= 4)
                {
                    _active = false;
                    _numCasts = 0;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var endSec = _endSec;
                if (endSec <= world.NowSec || !_active)
                    return;
                var spec = HazardSpec.Rect(_originXZ, _facingRad, 60f, 3f, MathF.Max(world.NowSec, endSec - 0.8f), endSec, id: AidVisual, actionId: AidVisual, dangerWeight: 2f);
                sink.SubmitHazard(in spec);
            }
        }

        /// <summary>DeathlyRayFaces (15580/15581): alternating face laser sets tracked up to 5 ticks each.</summary>
        private sealed class DeathlyRayFacesComponent : EncounterComponent
        {
            private const uint FaceDataId = 0x27C3u;
            private const uint AidFirst = 15580u;
            private const uint AidRest = 15581u;
            private const int MaxFaces = 12;

            private struct FaceBeam
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
                public int Hits;
                public bool Risky;
            }

            private readonly FaceBeam[] _beams = new FaceBeam[MaxFaces];
            private int _count;
            private bool _pendingScan;
            private float _pendingFacing;
            private float _pendingNow;

            public DeathlyRayFacesComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_beams, 0, _count);
                _count = 0;
                _pendingScan = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidFirst);
                sink.RegisterOwnedActionId(AidRest);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidFirst && cast.ActionId != AidRest)
                    return;

                if (_count == 0 && !_pendingScan)
                {
                    _pendingScan = true;
                    _pendingFacing = caster.FacingRad;
                    _pendingNow = nowSec;
                }

                for (var i = 0; i < _count; i++)
                {
                    if (Vector2.DistanceSquared(_beams[i].OriginXZ, caster.PosXZ) > 0.04f)
                        continue;
                    if (++_beams[i].Hits >= 5)
                        RemoveAt(i);
                    return;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_pendingScan)
                {
                    _pendingScan = false;
                    for (var i = 0; i < world.Actors.Length && _count < MaxFaces; i++)
                    {
                        ref readonly var f = ref world.Actors[i];
                        if (f.DataId != FaceDataId)
                            continue;
                        var isFirstSet = MathF.Abs(MechanicsMath.AngleDelta(f.FacingRad, _pendingFacing)) < 0.05f;
                        _beams[_count++] = new FaceBeam
                        {
                            OriginXZ = f.PosXZ,
                            FacingRad = f.FacingRad,
                            EndSec = isFirstSet ? _pendingNow + 1.0f : _pendingNow + 8.5f,
                            Hits = 0,
                            Risky = isFirstSet
                        };
                    }
                }

                for (var i = 0; i < _count; i++)
                {
                    if (!_beams[i].Risky && world.NowSec >= _beams[i].EndSec - 1.0f)
                        _beams[i].Risky = true;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var b = ref _beams[i];
                    if (!b.Risky)
                        continue;
                    var spec = HazardSpec.Rect(b.OriginXZ, b.FacingRad, 60f, 3f, world.NowSec, b.EndSec, id: AidFirst ^ (uint)i, dangerWeight: 2f, actionId: AidFirst);
                    sink.SubmitHazard(in spec);
                }
            }

            private void RemoveAt(int index)
            {
                var rem = _count - index - 1;
                if (rem > 0)
                    Array.Copy(_beams, index + 1, _beams, index, rem);
                _beams[--_count] = default;
            }
        }
    }
}
