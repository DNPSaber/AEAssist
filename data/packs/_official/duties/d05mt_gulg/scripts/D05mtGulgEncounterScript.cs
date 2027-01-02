using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D05mtGulg;

/// <summary>
/// Generated from BossModReborn CFC 659 for duty 'd05mt_gulg' (Territory 822).
/// </summary>
public sealed class D05mtGulgEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d05mt_gulg";
    public const uint MapTerritoryId = 822u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    private static readonly ArenaBoundsSpec Section1Bounds = ArenaBoundsSpec.Rect(new Vector2(290.5f, -24f), 82.5f, 173f);
    private static readonly ArenaBoundsSpec Section2Bounds = ArenaBoundsSpec.Rect(new Vector2(-64f, -163f), 232f, 98f);
    private static readonly ArenaBoundsSpec Section3Bounds = ArenaBoundsSpec.Rect(new Vector2(-235f, 91f), 61f, 125f);

    public D05mtGulgEncounterScript()
    {
        RegisterBoss(new D051ForgivenCrueltyModule(), [0x27CAu]);
        RegisterBoss(new D053ForgivenWhimsyModule(), [0x27CCu]);
        RegisterBoss(new D055ForgivenObscenityModule(), [0x27CEu]);
        RegisterBoss(new D052ForgivenApathyModule(), [0x28F0u]);
        RegisterBoss(new D050ForgivenPrejudiceModule(), [0x28F2u, 0x28EEu, 0x28EFu, 0x28F1u, 0x28F0u]);
        RegisterBoss(new D054ForgivenRevelryModule(), [0x28F3u]);
    }

    private sealed class D051ForgivenCrueltyModule : EncounterModule
    {
        private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
            new Vector2(188f, -170f),
            19.5f,
            0f,
            [
                ArenaCutout.Rect(new Vector2(168f, -170f), 1.25f, 20f, 0.02f * (MathF.PI / 180f)),
                ArenaCutout.Rect(new Vector2(208f, -170f), 1.25f, 20f, 0.02f * (MathF.PI / 180f)),
            ]);

        public D051ForgivenCrueltyModule()
            : base(DefaultArena)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D05MtGulg/D051ForgivenCruelty.cs
            // Durations and origins verified against CN Lumina (T822).
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15616u, HazardShape.Cone, 25f, MathF.PI / 6f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 17153u, HazardShape.Cone, 25f, MathF.PI / 6f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 16818u, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.7f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15619u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 15613u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 15611u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }
    }

    private sealed class D053ForgivenWhimsyModule : EncounterModule
    {
        public D053ForgivenWhimsyModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-240f, -50f), 14.5f, 14.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D05MtGulg/D053ForgivenWhimsy.cs
            ActivatePersistentComponent(new ExegesisComponent(this));
            ActivatePersistentComponent(new JudgmentDayComponent(this));
            ActivatePersistentComponent(new PerfectContritionComponent(this));
            ActivatePersistentComponent(new DelayedCombatHintComponent(this, 15627u, 15628u, 0.5f, CombatHintKind.Raidwide, 3, "sacrament_of_penance"));
            ActivatePersistentComponent(new DelayedCombatHintComponent(this, 15625u, 15626u, 0.5f, CombatHintKind.TankBuster, 4, "catechism"));
        }

        private sealed class PerfectContritionComponent(EncounterModule module) : EncounterComponent(module)
        {
            private readonly Vector2[] _centers = new Vector2[8];
            private int _count;
            private float _endSec;

            public override void Reset() => _count = 0;
            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(15630u);

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == 0x27CDu && _count < _centers.Length)
                {
                    _centers[_count++] = actor.PosXZ;
                    _endSec = nowSec + 10.6f;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 15630u)
                    _count = 0;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var start = MathF.Max(world.NowSec, _endSec - 0.35f);
                for (var i = 0; i < _count; i++)
                {
                    var spec = HazardSpec.Donut(_centers[i], 5f, 15f, start, _endSec, id: 15630u + (uint)i, actionId: 15630u);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class JudgmentDayComponent(EncounterModule module) : EncounterComponent(module)
        {
            private readonly TowerComponent _towers = new(module, 15633u, defaultRadiusYalms: 5f, defaultMinSoakers: 1, defaultMaxSoakers: 1);

            public override void Reset() => _towers.Reset();
            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                _towers.RegisterOwnedIds(sink);
                sink.RegisterOwnedActionId(15632u);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == 0x1EAACFu)
                {
                    _towers.AddTower(new TowerSpec
                    {
                        SourceEntityId = actor.EntityId,
                        PosXZ = actor.PosXZ,
                        RadiusYalms = 5f,
                        MinSoakers = 1,
                        MaxSoakers = 1,
                        ResolveAtSec = nowSec + 7.6f
                    });
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is 15633u or 15632u)
                    _towers.ClearTowers();
            }

            public override void Update(in EncounterWorldView world) => _towers.Update(in world);
            public override void Emit(in EncounterWorldView world, IMechanicSink sink) => _towers.Emit(in world, sink);
        }

        private sealed class ExegesisComponent(EncounterModule module) : EncounterComponent(module)
        {
            private static readonly Vector2[] Diagonals =
            [
                new(-240f, -50f), new(-250f, -40f), new(-230f, -40f), new(-250f, -60f), new(-230f, -60f)
            ];

            private uint _pattern;
            private float _endSec;

            public override void Reset() => _pattern = 0u;
            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(15623u);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is 16989u or 16987u or 15622u or 16988u)
                {
                    _pattern = cast.ActionId;
                    _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.4f;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 15623u)
                    _pattern = 0u;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_pattern == 0u)
                    return;
                var start = MathF.Max(world.NowSec, _endSec - 0.35f);
                switch (_pattern)
                {
                    case 16989u:
                        for (var i = 0; i < Diagonals.Length; i++)
                        {
                            var r = HazardSpec.Rect(Diagonals[i], 0f, 5f, 5f, start, _endSec, backLengthYalms: 5f, id: 15623u + (uint)i, actionId: 15623u);
                            sink.SubmitHazard(in r);
                        }
                        break;
                    case 16987u:
                    {
                        var r1 = HazardSpec.Rect(new Vector2(-250f, -50f), 0f, 5f, 5f, start, _endSec, backLengthYalms: 5f, id: 15623u, actionId: 15623u);
                        var r2 = HazardSpec.Rect(new Vector2(-230f, -50f), 0f, 5f, 5f, start, _endSec, backLengthYalms: 5f, id: 15624u, actionId: 15624u);
                        sink.SubmitHazard(in r1);
                        sink.SubmitHazard(in r2);
                        break;
                    }
                    case 15622u:
                    {
                        var r1 = HazardSpec.Rect(new Vector2(-240f, -60f), 0f, 5f, 5f, start, _endSec, backLengthYalms: 5f, id: 15623u, actionId: 15623u);
                        var r2 = HazardSpec.Rect(new Vector2(-240f, -40f), 0f, 5f, 5f, start, _endSec, backLengthYalms: 5f, id: 15624u, actionId: 15624u);
                        sink.SubmitHazard(in r1);
                        sink.SubmitHazard(in r2);
                        break;
                    }
                    case 16988u:
                    {
                        var x = HazardSpec.Cross(new Vector2(-240f, -50f), 0f, 15f, 5f, start, _endSec, id: 15623u, actionId: 15623u);
                        sink.SubmitHazard(in x);
                        break;
                    }
                }
            }
        }
    }

    private sealed class D055ForgivenObscenityModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(-240f, 237f);
        private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.Rect(ArenaCenter, 14.5f, 19.5f, 0f);
        private static readonly ArenaBoundsSpec ShiftedArena = ArenaBoundsSpec.CustomMultiDiff(
            ArenaCenter,
            15f,
            0f,
            [
                ArenaCutout.Rect(ArenaCenter + new Vector2(15f, 0f), 0.5f, 20f),
                ArenaCutout.Rect(ArenaCenter + new Vector2(-15f, 0f), 0.5f, 20f),
            ]);

        public D055ForgivenObscenityModule()
            : base(DefaultArena)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D05MtGulg/D055ForgivenObscenity.cs
            ActivatePersistentComponent(new PenancePianissimoComponent(this));
            ActivatePersistentComponent(new GoldChaserComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15642u, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15643u, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15648u, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 18025u, HazardShape.Donut, 32f, 18f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15641u, HazardShape.Donut, 16f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15638u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15640u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 15649u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new DelayedCombatHintComponent(this, 15636u, 15637u, 0.8f, CombatHintKind.Raidwide, 3, "orison_fortissimo"));
            ActivatePersistentComponent(new DelayedCombatHintComponent(this, 15634u, 15635u, 0.8f, CombatHintKind.TankBuster, 4, "sacrament_sforzando"));
        }

        private sealed class PenancePianissimoComponent(EncounterModule module) : EncounterComponent(module)
        {
            private bool _donutActive;
            private bool _shifted;
            private float _endSec;

            public override void Reset()
            {
                _donutActive = false;
                _shifted = false;
                Module.ClearArenaModifier(10);
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(15644u);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 15644u)
                {
                    _donutActive = true;
                    _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f) + 0.7f;
                }
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                var state = ((uint)param1 << 16) | param2;
                if (state == 0x00040008u)
                {
                    _shifted = false;
                    Module.ClearArenaModifier(10);
                }
                else if (state == 0x00010002u)
                {
                    _donutActive = false;
                    _shifted = true;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ShiftedArena);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_donutActive && world.NowSec <= _endSec + 0.1f)
                {
                    var end = MathF.Max(_endSec, world.NowSec + 0.05f);
                    var start = MathF.Max(world.NowSec, end - 0.35f);
                    var spec = HazardSpec.Donut(ArenaCenter, 14.5f, 30f, start, end, id: 15644u, dangerWeight: 2.5f, actionId: 15644u);
                    sink.SubmitHazard(in spec);
                }
                if (_shifted)
                {
                    sink.SubmitSprintWindow(new SprintWindowSpec
                    {
                        WindowId = 15644u,
                        Priority = SprintPriority.ContingencySafety,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 2f,
                        MinDistanceYalms = 10f,
                        ReasonCode = "penance_sprint"
                    });
                }
            }
        }

        private sealed class GoldChaserComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint OidChaserOrb = 0x27D0u;
            private const uint AidSanctifiedStaccato = 15654u;
            private const ushort DespawnEventState = 0x0004;
            private const float LaneBackLengthYalms = 20f;
            private const float OrbRadiusYalms = 3f;
            private const float OrbMoveHintLengthYalms = 3.5f;
            private const float OrbStartEdgeZ = 255.0f;

            private struct RingSpawn
            {
                public Vector2 OriginXZ;
                public float FacingRad;
            }

            private struct ChaserRect
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
                public uint Id;
            }

            private readonly RingSpawn[] _ringSpawns = new RingSpawn[6];
            private int _ringCount;
            private readonly ChaserRect[] _aoes = new ChaserRect[6];
            private int _aoeCount;
            private readonly ulong[] _resolvedOrbs = new ulong[8];
            private int _resolvedOrbCount;
            private bool _pendingOrbClear;
            private float _activationSec;
            private uint _nextId;

            public override void Reset()
            {
                _ringCount = 0;
                _aoeCount = 0;
                _resolvedOrbCount = 0;
                _pendingOrbClear = false;
                Array.Clear(_resolvedOrbs);
                _activationSec = 0f;
                _nextId = 0u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(15652u);
                sink.RegisterOwnedActionId(15653u);
                sink.RegisterOwnedActionId(AidSanctifiedStaccato);
                sink.RegisterOwnedActionId(15655u);
                sink.RegisterOwnedActionId(17066u);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 15652u)
                {
                    _ringCount = 0;
                    _aoeCount = 0;
                    _resolvedOrbCount = 0;
                    _pendingOrbClear = false;
                    Array.Clear(_resolvedOrbs);
                    _activationSec = nowSec;
                }
                else if (cast.ActionId == 15655u)
                {
                    MarkOrbResolved(caster.EntityId);
                    if (_aoeCount > 0)
                    {
                        var removeIndex = FindMatchingAoeIndex(caster.PosXZ);
                        RemoveAoeAt(removeIndex);
                    }
                    if (_aoeCount == 0)
                    {
                        _ringCount = 0;
                        _pendingOrbClear = true;
                        _activationSec = 0f;
                    }
                }
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != 0x1EAB62u || _ringCount >= _ringSpawns.Length)
                    return;

                _ringSpawns[_ringCount++] = new RingSpawn
                {
                    OriginXZ = actor.PosXZ,
                    FacingRad = actor.FacingRad
                };
                if (_ringCount < 2)
                    return;

                var baseTime = _activationSec > 0f ? _activationSec : nowSec;
                switch (_ringCount)
                {
                    case 2:
                        AddPair(_ringSpawns[0], _ringSpawns[1], baseTime + 7.20f, baseTime + 7.75f);
                        break;
                    case 4:
                        AddPair(_ringSpawns[2], _ringSpawns[3], baseTime + 8.25f, baseTime + 8.75f);
                        break;
                    case 6:
                        AddPair(_ringSpawns[4], _ringSpawns[5], baseTime + 9.25f, baseTime + 11.25f);
                        break;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _aoeCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _aoes[i].EndSec + 3.0f)
                        RemoveAoeAt(i);
                }

                if (_aoeCount == 0 && _pendingOrbClear)
                {
                    var anyAlive = false;
                    var actors = world.Actors;
                    for (var i = 0; i < actors.Length; i++)
                    {
                        ref readonly var actor = ref actors[i];
                        if (actor.DataId == OidChaserOrb && actor.EventState != DespawnEventState && IsOrbResolved(actor.EntityId))
                        {
                            anyAlive = true;
                            break;
                        }
                    }
                    if (!anyAlive)
                    {
                        _resolvedOrbCount = 0;
                        Array.Clear(_resolvedOrbs);
                        _pendingOrbClear = false;
                    }
                }

                if (_aoeCount == 0 && _ringCount > 0 && _activationSec > 0f && world.NowSec > _activationSec + 18.0f)
                {
                    _ringCount = 0;
                    _resolvedOrbCount = 0;
                    _pendingOrbClear = false;
                    Array.Clear(_resolvedOrbs);
                    _activationSec = 0f;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var limit = Math.Min(_aoeCount, 4);
                for (var i = 0; i < _aoeCount; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var end = MathF.Max(a.EndSec, world.NowSec + 0.35f);
                    var start = MathF.Max(world.NowSec, end - 0.35f);
                    var spec = HazardSpec.Rect(
                        a.OriginXZ,
                        a.FacingRad,
                        40f,
                        2.5f,
                        start,
                        end,
                        backLengthYalms: LaneBackLengthYalms,
                        id: a.Id,
                        dangerWeight: i < 2 ? 2.5f : 1.5f,
                        actionId: 15655u);
                    if (i < limit)
                        sink.SubmitHazard(in spec);
                    else
                        sink.SubmitFutureHazard(in spec);
                }

                var actors = world.Actors;
                for (var i = 0; i < actors.Length; i++)
                {
                    ref readonly var actor = ref actors[i];
                    if (actor.DataId != OidChaserOrb || actor.EventState == DespawnEventState || IsOrbResolved(actor.EntityId))
                        continue;

                    var orbId = (uint)(actor.EntityId & 0xFFFF_FFFFUL) ^ unchecked(AidSanctifiedStaccato * 16777619u);
                    var movingOrImminent = actor.PosXZ.Y < OrbStartEdgeZ || IsLaneImminent(actor.PosXZ.X, world.NowSec);
                    if (movingOrImminent)
                    {
                        var spec = new HazardSpec
                        {
                            Id = orbId,
                            ActionId = AidSanctifiedStaccato,
                            Shape = HazardShape.Capsule,
                            Certainty = HazardCertainty.DeterministicStatic,
                            OriginXZ = actor.PosXZ,
                            SecondaryXZ = actor.PosXZ + (MechanicsMath.DirectionFromFacing(actor.FacingRad) * OrbMoveHintLengthYalms),
                            Param1 = OrbRadiusYalms,
                            OwnerEntityId = actor.EntityId,
                            TargetPartyMask = PartyBitMask.All8,
                            StartSec = world.NowSec,
                            EndSec = world.NowSec + 1.5f,
                            DangerWeight = 4.0f,
                            BlocksKnockbackTransit = true
                        };
                        sink.SubmitHazard(in spec);
                    }
                    else
                    {
                        var spec = HazardSpec.Circle(
                            actor.PosXZ,
                            OrbRadiusYalms,
                            world.NowSec,
                            world.NowSec + 1.5f,
                            HazardCertainty.DeterministicStatic,
                            actor.EntityId,
                            orbId,
                            dangerWeight: 3.0f,
                            actionId: AidSanctifiedStaccato) with
                        {
                            BlocksKnockbackTransit = true
                        };
                        sink.SubmitHazard(in spec);
                    }
                }
            }

            private bool IsLaneImminent(float orbX, float nowSec)
            {
                for (var k = 0; k < _aoeCount; k++)
                {
                    if (MathF.Abs(_aoes[k].OriginXZ.X - orbX) <= 2.5f && _aoes[k].EndSec - nowSec <= 3.0f)
                        return true;
                }

                return false;
            }

            private bool IsOrbResolved(ulong entityId)
            {
                for (var i = 0; i < _resolvedOrbCount; i++)
                {
                    if (_resolvedOrbs[i] == entityId)
                        return true;
                }

                return false;
            }

            private void MarkOrbResolved(ulong entityId)
            {
                if (entityId == 0UL || IsOrbResolved(entityId) || _resolvedOrbCount >= _resolvedOrbs.Length)
                    return;
                _resolvedOrbs[_resolvedOrbCount++] = entityId;
            }

            private void AddPair(RingSpawn first, RingSpawn second, float firstEndSec, float secondEndSec)
            {
                // Orbs fly along forward (-Z when facing +/-PI); the ring closer to the starting edge fires first.
                var (sin, cos) = MathF.SinCos(first.FacingRad);
                var projFirst = (first.OriginXZ.X * sin) + (first.OriginXZ.Y * cos);
                var projSecond = (second.OriginXZ.X * sin) + (second.OriginXZ.Y * cos);
                if (projSecond < projFirst)
                    (first, second) = (second, first);

                AddAoe(first, firstEndSec);
                AddAoe(second, secondEndSec);
            }

            private void AddAoe(RingSpawn ring, float endSec)
            {
                if (_aoeCount < _aoes.Length)
                {
                    _aoes[_aoeCount++] = new ChaserRect
                    {
                        OriginXZ = ring.OriginXZ,
                        FacingRad = ring.FacingRad,
                        EndSec = endSec,
                        Id = 15655u + _nextId++
                    };
                }
            }

            private int FindMatchingAoeIndex(Vector2 casterPosXZ)
            {
                var bestIndex = 0;
                var bestDeltaX = float.MaxValue;
                for (var i = 0; i < _aoeCount; i++)
                {
                    var dx = MathF.Abs(_aoes[i].OriginXZ.X - casterPosXZ.X);
                    if (dx < bestDeltaX)
                    {
                        bestDeltaX = dx;
                        bestIndex = i;
                    }
                }

                return bestDeltaX <= 2.5f ? bestIndex : 0;
            }

            private void RemoveAoeAt(int index)
            {
                if (index < 0 || index >= _aoeCount)
                    return;
                var remaining = _aoeCount - index - 1;
                if (remaining > 0)
                    Array.Copy(_aoes, index + 1, _aoes, index, remaining);
                _aoes[--_aoeCount] = default;
            }
        }
    }

    private sealed class D052ForgivenApathyModule : EncounterModule
    {
        public D052ForgivenApathyModule()
            : base(Section2Bounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D05MtGulg/D052ForgivenApathy.cs
            ActivatePersistentComponent(new CorridorArenaComponent(this, 2));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 16245u, HazardShape.Cone, 60f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 16814u, HazardShape.Cone, 12f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 16815u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
            ]));
        }
    }

    private sealed class D050ForgivenPrejudiceModule : EncounterModule
    {
        public D050ForgivenPrejudiceModule()
            : base(Section1Bounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D05MtGulg/D050ForgivenPrejudice.cs
            ActivatePersistentComponent(new CorridorArenaComponent(this, 1));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x28F2u, 0x28F1u, 0x28EFu, 0x28EEu], priority: 10, reasonCode: "focus_prejudice_pack"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 16813u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 16814u, HazardShape.Cone, 12f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 16815u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
            ]));
        }
    }

    /// <summary>
    /// Switches bounded planmap.lgb / flow.json corridor bounds for trash packs across the 3 dungeon sections.
    /// Section 1: pull_1..wp_8 (X=[208,373], Z=[-197,149], east of Boss 1).
    /// Section 2: pull_9..wp_16 (X=[-296,168], Z=[-261,-65], between Boss 1 and Boss 2).
    /// Section 3: lgb_wp_23..wp_21 (X=[-296,-174], Z=[-34,216], between Boss 2 and Boss 3).
    /// </summary>
    private sealed class CorridorArenaComponent(EncounterModule module, byte defaultSection) : EncounterComponent(module)
    {
        private const ushort ModifierId = 0x0500;
        private byte _activeSection = defaultSection;

        public override void Reset()
        {
            _activeSection = defaultSection;
            Module.ClearArenaModifier(ModifierId);
        }

        public override void Update(in EncounterWorldView world)
        {
            var pos = world.Player.PosXZ;
            var desired = pos.X >= 200f
                ? (byte)1
                : pos.Y >= -40f
                    ? (byte)3
                    : (byte)2;
            if (desired == _activeSection)
                return;

            _activeSection = desired;
            var bounds = desired switch
            {
                1 => Section1Bounds,
                3 => Section3Bounds,
                _ => Section2Bounds
            };
            Module.SetArenaModifier(ModifierId, 10, ArenaModifierOp.ReplaceOuter, in bounds);
        }
    }

    private sealed class DelayedCombatHintComponent(
        EncounterModule module,
        uint castActionId,
        uint hitActionId,
        float delayAfterCastSec,
        CombatHintKind kind,
        byte severity,
        string hintCode) : EncounterComponent(module)
    {
        private float _hitAtSec;
        private ulong _sourceEntityId;
        private ulong _targetEntityId;

        public override void Reset()
        {
            _hitAtSec = 0f;
            _sourceEntityId = 0UL;
            _targetEntityId = 0UL;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(castActionId);
            sink.RegisterOwnedActionId(hitActionId);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != castActionId)
                return;
            _sourceEntityId = caster.EntityId;
            _targetEntityId = cast.TargetEntityId;
            _hitAtSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f) + delayAfterCastSec;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == hitActionId)
                Reset();
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_hitAtSec > 0f && world.NowSec > _hitAtSec + 1.5f)
                Reset();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_hitAtSec <= 0f)
                return;
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = kind,
                SourceEntityId = _sourceEntityId,
                TargetEntityId = _targetEntityId,
                TargetPartyMask = PartyBitMask.All8,
                ActionOrStatusId = hitActionId,
                TriggerAtSec = _hitAtSec,
                Severity = severity,
                HintCode = hintCode
            });
        }
    }

    private sealed class D054ForgivenRevelryModule : EncounterModule
    {
        public D054ForgivenRevelryModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-240f, 176.3f), 14.65f, 14.4f, 0f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D05MtGulg/D054ForgivenRevelry.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 16248u, HazardShape.Rect, 30f, 7.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 16250u, HazardShape.Rect, 30f, 7.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 16251u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
        }
    }
}
