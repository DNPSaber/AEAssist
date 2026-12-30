using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D06alaMhigo;

/// <summary>
/// Generated from BossModReborn CFC 247 for duty 'd06ala_mhigo' (Territory 1146), with custom-logic parity.
/// </summary>
public sealed class D06alaMhigoEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d06ala_mhigo";
    public const uint MapTerritoryId = 1146u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D06alaMhigoEncounterScript()
    {
        RegisterBoss(new D061MagitekScorpionModule(), [0x1BA4u]);
        RegisterBoss(new D062AulusMalAsinaModule(), [0x1BA6u]);
        RegisterBoss(new D063ZenosYaeGalvusModule(), [0x1BAAu]);
    }

    private sealed class D061MagitekScorpionModule : EncounterModule
    {
        private const float DegToRad = MathF.PI / 180f;
        private const uint OidTarget = 0x1BA5u;
        private const uint AidTargetSearch = 8262u;
        private const uint AidTailLaserFrontFirst = 8265u;
        private const uint AidTailLaserBackFirst = 8266u;
        private const uint AidTailLaserFrontRest = 8267u;
        private const uint AidTailLaserBackRest = 8268u;

        public D061MagitekScorpionModule()
            : base(ArenaBoundsSpec.CustomMultiDiff(
                new Vector2(-191f, 72f),
                19.75f,
                0f,
                [
                    ArenaCutout.Rect(new Vector2(-210.21941f, 72f), 20f, 1.25f, 89.98f * DegToRad),
                    ArenaCutout.Rect(new Vector2(-172f, 72f), 20f, 1.25f, 89.98f * DegToRad),
                ]))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D06AlaMhigo/D061MagitekScorpion.cs
            ActivatePersistentComponent(new TargetSearchComponent(this));
            ActivatePersistentComponent(new TailLaserComponent(this));
            ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2008685u, dropActionId: 8263u, dropDurationSec: 15f, despawnEventState: 7));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 8269u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class TargetSearchComponent : EncounterComponent
        {
            public TargetSearchComponent(EncounterModule module) : base(module) { }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidTargetSearch);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (actor.DataId != OidTarget || actor.EventState != 0)
                        continue;

                    sink.SubmitHazard(HazardSpec.Circle(actor.PosXZ, 5f, world.NowSec, world.NowSec + 1.5f, ownerEntityId: actor.EntityId, id: 0x1BA50000u ^ unchecked((uint)actor.EntityId), actionId: AidTargetSearch));
                }
            }
        }

        private sealed class TailLaserComponent : EncounterComponent
        {
            private const int MaxLasers = 4;

            private struct LaserEntry
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float StartSec;
                public float EndSec;
            }

            private readonly LaserEntry[] _lasers = new LaserEntry[MaxLasers];
            private int _count;
            private int _numCasts;

            public TailLaserComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_lasers, 0, _count);
                _count = 0;
                _numCasts = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidTailLaserFrontFirst);
                sink.RegisterOwnedActionId(AidTailLaserBackFirst);
                sink.RegisterOwnedActionId(AidTailLaserFrontRest);
                sink.RegisterOwnedActionId(AidTailLaserBackRest);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if ((cast.ActionId != AidTailLaserFrontFirst && cast.ActionId != AidTailLaserBackFirst) || _count >= MaxLasers)
                    return;

                var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f;
                _lasers[_count++] = new LaserEntry
                {
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    StartSec = nowSec,
                    EndSec = castEnd + 1f
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidTailLaserFrontRest && cast.ActionId != AidTailLaserBackRest)
                    return;

                if (++_numCasts >= 12)
                {
                    _numCasts = 0;
                    Array.Clear(_lasers, 0, _count);
                    _count = 0;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_count == 0)
                    return;

                var latestEnd = 0f;
                for (var i = 0; i < _count; i++)
                {
                    if (_lasers[i].EndSec > latestEnd)
                        latestEnd = _lasers[i].EndSec;
                }

                if (world.NowSec > latestEnd + 8f)
                {
                    _numCasts = 0;
                    Array.Clear(_lasers, 0, _count);
                    _count = 0;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var l = ref _lasers[i];
                    var endSec = l.EndSec > world.NowSec ? l.EndSec : world.NowSec + 0.5f;
                    sink.SubmitHazard(HazardSpec.Rect(l.OriginXZ, l.FacingRad, 20.5f, 5f, l.StartSec, endSec, id: AidTailLaserFrontFirst + (uint)i, actionId: AidTailLaserFrontFirst));
                }
            }
        }
    }

    private sealed class D062AulusMalAsinaModule : EncounterModule
    {
        private const uint TetherMindJack = 45u;

        public D062AulusMalAsinaModule()
            : base(ArenaBoundsSpec.CustomMultiDiff(
                new Vector2(250f, -70f),
                19.75f,
                0f,
                [
                    ArenaCutout.Rect(new Vector2(250f, -50f), 20f, 1.25f),
                    ArenaCutout.Rect(new Vector2(250f, -90f), 20f, 1.25f),
                ]))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D06AlaMhigo/D062AulusMalAsina.cs
            // Verified ActionIds (BMR CFC 247 + CN Lumina, T1146/C247 Ala Mhigo).
            ActivatePersistentComponent(new MindJackComponent(this));
            // 8286 (Sub-magic / Demi-magicks): Lumina cast=5.0s, ct=2, r=40, er=5, ta=false -> SpreadFromCast.
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 8286u, 5f, defaultDurationSec: 5f));
            // 8276 (Magitek Laser): Lumina cast=3.0s, ct=4, r=0, er=45, xa=2, ta=false -> SourceActor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 8276u, HazardShape.Rect, 45.6f, 1f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            // 8283 (Integrated Aetheromodulator): Lumina cast=3.0s, ct=5, r=0, er=15, ta=false -> SourceActor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 8283u, HazardShape.Donut, 15.6f, 11.4f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            // 8282 (Magitek Ray / Bomb): Lumina cast=3.5s, ct=2, r=50, er=8, ta=true -> CastLocation.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 8282u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 8271u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class MindJackComponent : EncounterComponent
        {
            private const int MaxTethers = 8;
            private const uint SidOutOfBody = 779u;
            private const uint SidRestraint = 1055u;
            private const float UnconfirmedTetherLifetimeSec = 20f;

            private struct TetherEntry
            {
                public ulong SourceId;
                public ulong TargetId;
                public Vector2 SourcePosXZ;
                public float StartSec;
                public bool SawOutOfBody;
                public bool Returning;
            }

            private readonly TetherEntry[] _tethers = new TetherEntry[MaxTethers];
            private int _count;
            private bool _holdReturn;

            public MindJackComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_tethers, 0, _count);
                _count = 0;
                _holdReturn = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedTetherId(TetherMindJack);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != TetherMindJack || tether.TargetEntityId == 0UL || source.EntityId == 0UL)
                    return;

                var index = 0;
                while (index < _count && _tethers[index].TargetId != tether.TargetEntityId)
                    index++;
                if (index == MaxTethers)
                    return;
                if (index == _count)
                    _count++;
                _tethers[index] = new TetherEntry
                {
                    SourceId = source.EntityId,
                    TargetId = tether.TargetEntityId,
                    SourcePosXZ = source.PosXZ,
                    StartSec = nowSec
                };
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if ((tether.TetherId != 0u && tether.TetherId != TetherMindJack)
                    || (source.EntityId == 0UL && tether.TargetEntityId == 0UL))
                    return;

                for (var i = 0; i < _count; i++)
                {
                    ref var entry = ref _tethers[i];
                    if ((source.EntityId == 0UL || entry.SourceId == source.EntityId)
                        && (tether.TargetEntityId == 0UL || entry.TargetId == tether.TargetEntityId))
                        entry.Returning = true;
                }
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId != SidOutOfBody)
                    return;

                for (var i = 0; i < _count; i++)
                    if (_tethers[i].TargetId == actor.EntityId)
                        _tethers[i].Returning = true;
            }

            public override void Update(in EncounterWorldView world)
            {
                var selfId = world.Player.EntityId;
                var outOfBody = world.HasStatus(selfId, SidOutOfBody);
                var restrained = world.HasStatus(selfId, SidRestraint);
                _holdReturn = restrained;
                for (var i = _count - 1; i >= 0; i--)
                {
                    ref var entry = ref _tethers[i];
                    if (entry.TargetId != selfId || world.Player.IsDead)
                    {
                        RemoveAt(i);
                        continue;
                    }

                    if (restrained || entry.Returning || (entry.SawOutOfBody && !outOfBody))
                    {
                        // Keep the stop across all updates between the break and the status change.
                        _holdReturn = true;
                        if (restrained || !outOfBody)
                            RemoveAt(i);
                        continue;
                    }

                    if (!outOfBody && world.NowSec - entry.StartSec >= UnconfirmedTetherLifetimeSec)
                    {
                        RemoveAt(i);
                        continue;
                    }

                    entry.SawOutOfBody |= outOfBody;
                    if (world.TryFindActor(entry.SourceId, out var src))
                        entry.SourcePosXZ = src.PosXZ;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_holdReturn)
                {
                    // Restraint has no reported duration. Renew only while observed.
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Acceleration,
                        OriginXZ = world.Player.PosXZ,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 0.5f,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                    });
                    return;
                }

                var selfId = world.Player.EntityId;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var t = ref _tethers[i];
                    if (t.TargetId != selfId)
                        continue;

                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = t.SourcePosXZ,
                        RadiusYalms = 2f,
                        DeadbandYalms = 1f,
                        Weight = 10f,
                        StartSec = t.StartSec,
                        EndSec = t.SawOutOfBody ? float.PositiveInfinity : t.StartSec + UnconfirmedTetherLifetimeSec,
                        IsMandatory = true
                    });
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0x1BA60001u,
                        Kind = RadarMarkerKind.LineLink,
                        PosXZ = world.Player.PosXZ,
                        SecondaryXZ = t.SourcePosXZ,
                        Label = "BODY"
                    });
                    return;
                }
            }

            private void RemoveAt(int index)
            {
                var rem = _count - index - 1;
                if (rem > 0)
                    Array.Copy(_tethers, index + 1, _tethers, index, rem);
                _tethers[--_count] = default;
            }
        }
    }

    private sealed class D063ZenosYaeGalvusModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(250f, -353f);
        private const uint OidArenaVoidzone = 0x1EA1A1u;
        private const uint AidUnmovingTroikaFirst = 8288u;
        private const uint AidUnmovingTroikaSecond = 8289u;
        private const uint AidUnmovingTroikaLast = 8290u;
        private const uint AidArtOfTheSwell1 = 8293u;
        private const uint AidArtOfTheSwell2 = 9606u;
        private const uint AidArtOfTheStorm1 = 8294u;
        private const uint AidArtOfTheStorm2 = 9607u;
        private const uint AidArtOfTheSwordVisual1 = 8296u;
        private const uint AidArtOfTheSwordVisual2 = 9608u;
        private const uint AidArtOfTheSword1 = 8297u;
        private const uint AidArtOfTheSword2 = 9609u;
        private const uint AidVeinSplitter1 = 9398u;
        private const uint AidVeinSplitter2 = 8300u;
        private const uint AidLightlessSpark = 8299u;
        private const ushort NpcYellKill = 5372;
        private const uint TetherBaitAway = 41u;

        public D063ZenosYaeGalvusModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenter, 22.5f, 22.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D06AlaMhigo/D063ZenosYaeGalvus.cs
            // Verified ActionIds (BMR CFC 247 + CN Lumina, T1146/C247 Ala Mhigo).
            var swell = new ArtOfTheSwellComponent(this);
            ActivatePersistentComponent(new ZenosArenaChangeComponent(this));
            ActivatePersistentComponent(swell);
            ActivatePersistentComponent(new LightlessSparkBaitawayComponent(this, swell));
            ActivatePersistentComponent(new UnmovingTroikaFirstComponent(this));
            ActivatePersistentComponent(new ArtOfTheSwordComponent(this));
            // 8289 (1.7s) / 8290 (2.1s) (Unmoving Troika): Lumina ct=3, r=0, er=9, ta=false -> SourceActor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidUnmovingTroikaSecond, HazardShape.Cone, 9.96f, 1.0471976f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 1.7f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidUnmovingTroikaLast, HazardShape.Cone, 9.96f, 1.0471976f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.1f));
            // 8294 (6.0s) / 9607 (8.0s) (Art of the Storm): Lumina ct=2, r=0, er=8, ta=false -> SourceActor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidArtOfTheStorm1, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidArtOfTheStorm2, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 8f));
            // 9398 (3.5s) / 8300 (3.0s) (Vein Splitter): Lumina ct=2, r=0, er=10, ta=false -> SourceActor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidVeinSplitter1, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidVeinSplitter2, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            // 8299 (Lightless Spark): Lumina cast=3.0s, ct=3, r=0, er=40, ta=false -> SourceActor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidLightlessSpark, HazardShape.Cone, 40.96f, 0.7853982f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 8301u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 8304u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class ZenosArenaChangeComponent : EncounterComponent
        {
            private bool _shrunk;

            public ZenosArenaChangeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _shrunk = false;
                Module.ClearArenaModifier(10);
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_shrunk && (!world.Player.InCombat || (world.HasPrimaryBoss && world.PrimaryBoss.IsDead)))
                    Reset();
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                if (!_shrunk && actor.DataId == OidArenaVoidzone && param1 == 0x0004u && param2 == 0x0008u)
                {
                    _shrunk = true;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(ArenaCenter, 20f));
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_shrunk)
                    return;

                sink.SubmitHazard(HazardSpec.Donut(ArenaCenter, 20f, 35f, world.NowSec, world.NowSec + 10f, id: 0x1BAA0001u));
            }
        }

        private sealed class ArtOfTheSwellComponent : EncounterComponent
        {
            private const int MaxCasters = 4;

            private struct SwellCast
            {
                public ulong CasterId;
                public uint ActionId;
                public Vector2 OriginXZ;
                public float StartSec;
                public float EndSec;
            }

            private readonly SwellCast[] _casts = new SwellCast[MaxCasters];
            private int _count;

            public ArtOfTheSwellComponent(EncounterModule module) : base(module) { }

            public bool IsActive => _count > 0;

            public override void Reset()
            {
                Array.Clear(_casts, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidArtOfTheSwell1);
                sink.RegisterOwnedActionId(AidArtOfTheSwell2);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if ((cast.ActionId != AidArtOfTheSwell1 && cast.ActionId != AidArtOfTheSwell2) || _count >= MaxCasters)
                    return;

                _casts[_count++] = new SwellCast
                {
                    CasterId = caster.EntityId,
                    ActionId = cast.ActionId,
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    StartSec = nowSec,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidArtOfTheSwell1 && cast.ActionId != AidArtOfTheSwell2)
                    return;

                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_casts[i].CasterId == caster.EntityId && _casts[i].ActionId == cast.ActionId)
                        RemoveAt(i);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _casts[i].EndSec + 0.15f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                ref readonly var first = ref _casts[0];
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = first.OriginXZ,
                    DistanceYalms = 15f,
                    StartSec = first.StartSec,
                    EndSec = first.EndSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = ArenaCenter,
                    RadiusYalms = 5f,
                    DeadbandYalms = 1.5f,
                    Weight = 9f,
                    StartSec = first.StartSec,
                    EndSec = first.EndSec,
                    IsMandatory = true
                });
            }

            private void RemoveAt(int index)
            {
                var rem = _count - index - 1;
                if (rem > 0)
                    Array.Copy(_casts, index + 1, _casts, index, rem);
                _casts[--_count] = default;
            }
        }

        private sealed class UnmovingTroikaFirstComponent : EncounterComponent
        {
            private bool _imminent;
            private float _startSec;
            private float _endSec;

            public UnmovingTroikaFirstComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _imminent = false;
                _startSec = 0f;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidUnmovingTroikaFirst);
            }

            public override void OnActorNpcYell(in EncounterActor actor, ushort yellId, float nowSec)
            {
                if (yellId != NpcYellKill)
                    return;

                _imminent = true;
                _startSec = nowSec;
                _endSec = nowSec + 5f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidUnmovingTroikaFirst)
                    _imminent = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_imminent && world.NowSec > _endSec + 2f)
                    _imminent = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_imminent || !world.HasPrimaryBoss || world.PrimaryBoss.IsDead)
                    return;

                var boss = world.PrimaryBoss;
                var facing = boss.FacingRad;
                if (boss.TargetId != 0UL && world.TryFindActor(boss.TargetId, out var tgt))
                    facing = MechanicsMath.FacingBetween(boss.PosXZ, tgt.PosXZ);

                sink.SubmitHazard(HazardSpec.Cone(boss.PosXZ, facing, 9.96f, 1.0471976f, _startSec, _endSec, ownerEntityId: boss.EntityId, id: AidUnmovingTroikaFirst, actionId: AidUnmovingTroikaFirst));
            }
        }

        private sealed class ArtOfTheSwordComponent : EncounterComponent
        {
            private const int MaxCasters = 4;

            private struct CasterEntry
            {
                public ulong CasterId;
                public float StartSec;
                public float EndSec;
            }

            private readonly CasterEntry[] _casters = new CasterEntry[MaxCasters];
            private int _count;

            public ArtOfTheSwordComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_casters, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidArtOfTheSwordVisual1);
                sink.RegisterOwnedActionId(AidArtOfTheSwordVisual2);
                sink.RegisterOwnedActionId(AidArtOfTheSword1);
                sink.RegisterOwnedActionId(AidArtOfTheSword2);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if ((cast.ActionId != AidArtOfTheSwordVisual1 && cast.ActionId != AidArtOfTheSwordVisual2) || _count >= MaxCasters)
                    return;

                _casters[_count++] = new CasterEntry
                {
                    CasterId = caster.EntityId,
                    StartSec = nowSec,
                    EndSec = nowSec + 6.3f
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidArtOfTheSword1 || cast.ActionId == AidArtOfTheSword2)
                {
                    Array.Clear(_casters, 0, _count);
                    _count = 0;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _casters[i].EndSec + 0.25f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var selfId = world.Player.EntityId;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var c = ref _casters[i];
                    if (!world.TryFindActor(c.CasterId, out var src) || src.IsDead)
                        continue;

                    for (var p = 0; p < world.Party.Length; p++)
                    {
                        ref readonly var member = ref world.Party[p];
                        if (member.IsDead || !member.IsTargetable || member.EntityId == selfId)
                            continue;

                        var facing = MechanicsMath.FacingBetween(src.PosXZ, member.PosXZ);
                        sink.SubmitHazard(HazardSpec.Rect(src.PosXZ, facing, 40.5f, 3f, c.StartSec, c.EndSec, certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: src.EntityId, id: AidArtOfTheSwordVisual1 ^ unchecked((uint)member.EntityId) ^ unchecked((uint)(i * 17)), actionId: AidArtOfTheSwordVisual1));
                    }
                }
            }

            private void RemoveAt(int index)
            {
                var rem = _count - index - 1;
                if (rem > 0)
                    Array.Copy(_casters, index + 1, _casters, index, rem);
                _casters[--_count] = default;
            }
        }

        private sealed class LightlessSparkBaitawayComponent : EncounterComponent
        {
            private const int MaxBaits = 8;
            private const float ConeHalfAngle = 0.7853982f;
            private const float ActivationDelaySec = 8f;

            private struct BaitEntry
            {
                public ulong SourceId;
                public ulong TargetId;
                public float StartSec;
                public float EndSec;
            }

            private readonly ArtOfTheSwellComponent _swell;
            private readonly BaitEntry[] _baits = new BaitEntry[MaxBaits];
            private int _count;

            public LightlessSparkBaitawayComponent(EncounterModule module, ArtOfTheSwellComponent swell) : base(module)
            {
                _swell = swell;
            }

            public override void Reset()
            {
                Array.Clear(_baits, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidLightlessSpark);
                sink.RegisterOwnedTetherId(TetherBaitAway);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != TetherBaitAway || tether.TargetEntityId == 0UL || _count >= MaxBaits)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    if (_baits[i].SourceId == source.EntityId && _baits[i].TargetId == tether.TargetEntityId)
                    {
                        _baits[i].StartSec = nowSec;
                        _baits[i].EndSec = nowSec + ActivationDelaySec;
                        return;
                    }
                }

                _baits[_count++] = new BaitEntry
                {
                    SourceId = source.EntityId,
                    TargetId = tether.TargetEntityId,
                    StartSec = nowSec,
                    EndSec = nowSec + ActivationDelaySec
                };
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != 0u && tether.TetherId != TetherBaitAway)
                    return;

                var graceEnd = nowSec + 0.5f;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if ((_baits[i].SourceId == source.EntityId && (tether.TargetEntityId == 0UL || _baits[i].TargetId == tether.TargetEntityId))
                        || (_baits[i].TargetId == source.EntityId && tether.TargetEntityId == 0UL))
                        _baits[i].EndSec = MathF.Min(_baits[i].EndSec, graceEnd);
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidLightlessSpark)
                    return;

                Array.Clear(_baits, 0, _count);
                _count = 0;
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
                // Resolve Art of the Swell knockback before positioning for Lightless Spark baits.
                if (_count == 0 || _swell.IsActive)
                    return;

                var selfId = world.Player.EntityId;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var b = ref _baits[i];
                    if (!world.TryFindActor(b.SourceId, out var src) || src.IsDead)
                        continue;

                    if (b.TargetId == selfId)
                    {
                        var outward = src.PosXZ - ArenaCenter;
                        var dir = outward.LengthSquared() > 1e-4f
                            ? Vector2.Normalize(outward)
                            : MechanicsMath.DirectionFromFacing(world.Player.FacingRad);
                        var anchor = src.PosXZ + (dir * 7f);
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = anchor,
                            RadiusYalms = 3f,
                            DeadbandYalms = 1.5f,
                            Weight = 7f,
                            StartSec = b.StartSec,
                            EndSec = b.EndSec,
                            IsMandatory = true
                        });
                        sink.SubmitRadarMarker(new RadarMarkerSpec
                        {
                            Id = 0x1BAA0002u,
                            Kind = RadarMarkerKind.TextHint,
                            PosXZ = anchor,
                            RadiusYalms = 2f,
                            Label = "BAIT OUT"
                        });
                        continue;
                    }

                    if (!world.TryFindActor(b.TargetId, out var tgt) || tgt.IsDead)
                        continue;

                    var facing = MechanicsMath.FacingBetween(src.PosXZ, tgt.PosXZ);
                    sink.SubmitHazard(HazardSpec.Cone(src.PosXZ, facing, 40.96f, ConeHalfAngle, b.StartSec, b.EndSec, certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: src.EntityId, id: AidLightlessSpark ^ unchecked((uint)b.TargetId), actionId: AidLightlessSpark));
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
}
