using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D08strayboroughdeadwalk;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 981 for duty 'd08strayboroughdeadwalk' (Territory 1204).
/// </summary>
public sealed class D08strayboroughdeadwalkEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d08strayboroughdeadwalk";
    public const uint MapTerritoryId = 1204u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D08strayboroughdeadwalkEncounterScript()
    {
        RegisterBoss(new D082JackInThePotModule(), [0x41CAu]);
        RegisterBoss(new D083TrUmereiModule(), [0x421Fu]);
        RegisterBoss(new D081HisRoyalHeadnessLeonoggIModule(), [0x4183u]);
    }

    private sealed class D082JackInThePotModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D082JackInThePotModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(17f, -170f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Dungeon/D08StrayboroughDeadwalk/D082JackInThePot.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(17f, -170f), 19.5f));
            b.Oid(0x41CAu, 10, isBoss: true);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 36726u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 36725u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new PipedPourPuddlesComponent(this));
            ActivatePersistentComponent(new TeaAwhirlTeacupsComponent(this));
        }

        /// <summary>
        /// Tracks Troubling Teacups (36716) possessed via Tether 276 / Cast 36721.
        /// Once Tea Awhirl (36717) finishes, servers immediately teleport possessed 16850 teacups
        /// to their final explosion spots 9-12s before the 2.7s Tricky Treat (36720, r=19y) cast starts.
        /// </summary>
        private sealed class TeaAwhirlTeacupsComponent : EncounterComponent
        {
            private const uint AidTroublingTeacups = 36716u;
            private const uint AidTeaAwhirl = 36717u;
            private const uint AidTrickyTreat = 36720u;
            private const uint AidPossessTeacup = 36721u;
            private const uint TidPossessTeacup = 276u;
            private const float CupRadiusYalms = 19.0f;
            private const float ForecastDelayAfterSpinSec = 1.0f;
            private const int MaxTeacups = 4;

            private struct TeacupEntry
            {
                public ulong EntityId;
                public Vector2 EntryPosXZ;
                public bool HasEntryPos;
                public Vector2 OriginXZ;
                public float EndSec;
                public bool IsDestinationReady;
                public bool HasRealCast;
            }

            private readonly TeacupEntry[] _cups = new TeacupEntry[MaxTeacups];
            private int _count;
            private bool _spinActive;
            private float _spinFinishedSec;

            public TeaAwhirlTeacupsComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_cups, 0, _count);
                _count = 0;
                _spinActive = false;
                _spinFinishedSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidTroublingTeacups);
                sink.RegisterOwnedActionId(AidTeaAwhirl);
                sink.RegisterOwnedActionId(AidTrickyTreat);
                sink.RegisterOwnedActionId(AidPossessTeacup);
                sink.RegisterOwnedTetherId(TidPossessTeacup);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != TidPossessTeacup || tether.TargetEntityId == 0UL)
                    return;
                RegisterPossessed(tether.TargetEntityId, Vector2.Zero, hasEntryPos: false);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidPossessTeacup)
                {
                    var entryPos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    RegisterPossessed(caster.EntityId, entryPos, hasEntryPos: true);
                }
                else if (cast.ActionId == AidTrickyTreat)
                {
                    var origin = caster.PosXZ;
                    var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3.0f;
                    var idx = FindByEntityId(caster.EntityId);
                    if (idx < 0)
                    {
                        if (_count >= MaxTeacups)
                            return;
                        idx = _count++;
                        _cups[idx] = new TeacupEntry { EntityId = caster.EntityId, EntryPosXZ = origin, HasEntryPos = true };
                    }
                    _cups[idx].OriginXZ = origin;
                    _cups[idx].EndSec = endSec;
                    _cups[idx].IsDestinationReady = true;
                    _cups[idx].HasRealCast = true;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidTeaAwhirl)
                {
                    _spinActive = true;
                    _spinFinishedSec = nowSec;
                    var forecastEnd = nowSec + (_count >= 2 ? 15.2f : 12.2f);
                    for (var i = 0; i < _count; i++)
                    {
                        if (!_cups[i].HasRealCast)
                            _cups[i].EndSec = forecastEnd;
                    }
                }
                else if (cast.ActionId == AidTrickyTreat)
                {
                    RemoveByEntityId(caster.EntityId);
                }
            }

            public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidTrickyTreat)
                    RemoveByEntityId(caster.EntityId);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    ref var e = ref _cups[i];
                    if (e.EndSec > 0f && world.NowSec > e.EndSec + 1.5f)
                    {
                        RemoveAt(i);
                        continue;
                    }

                    if (!_spinActive)
                    {
                        if (!e.HasEntryPos && world.TryFindActor(e.EntityId, out var entryCup))
                        {
                            e.EntryPosXZ = entryCup.PosXZ;
                            e.OriginXZ = entryCup.PosXZ;
                            e.HasEntryPos = true;
                        }
                        continue;
                    }

                    if (e.HasRealCast)
                        continue;

                    if (world.TryFindActor(e.EntityId, out var cup))
                    {
                        if (!e.HasEntryPos)
                        {
                            e.EntryPosXZ = cup.PosXZ;
                            e.OriginXZ = cup.PosXZ;
                            e.HasEntryPos = true;
                        }
                        var teleported = Vector2.DistanceSquared(cup.PosXZ, e.EntryPosXZ) > 1.0f;
                        if (teleported || world.NowSec >= _spinFinishedSec + ForecastDelayAfterSpinSec)
                        {
                            e.OriginXZ = cup.PosXZ;
                            e.IsDestinationReady = true;
                        }
                    }
                }

                if (_count == 0)
                    _spinActive = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _cups[i];
                    if (!e.IsDestinationReady || e.EndSec <= world.NowSec)
                        continue;

                    var startSec = MathF.Max(world.NowSec, e.EndSec - 0.35f);
                    sink.SubmitHazard(HazardSpec.Circle(
                        e.OriginXZ,
                        CupRadiusYalms,
                        startSec,
                        e.EndSec,
                        id: HazardSpec.InstanceId(AidTrickyTreat, e.EntityId),
                        dangerWeight: 2.5f,
                        actionId: AidTrickyTreat));
                }
            }

            private void RegisterPossessed(ulong entityId, Vector2 entryPosXZ, bool hasEntryPos)
            {
                if (entityId == 0UL)
                    return;
                var idx = FindByEntityId(entityId);
                if (idx >= 0)
                {
                    if (hasEntryPos)
                    {
                        _cups[idx].EntryPosXZ = entryPosXZ;
                        _cups[idx].HasEntryPos = true;
                    }
                    return;
                }
                if (_count >= MaxTeacups)
                    return;
                _cups[_count++] = new TeacupEntry
                {
                    EntityId = entityId,
                    EntryPosXZ = entryPosXZ,
                    HasEntryPos = hasEntryPos,
                    OriginXZ = entryPosXZ
                };
            }

            private int FindByEntityId(ulong entityId)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (_cups[i].EntityId == entityId)
                        return i;
                }
                return -1;
            }

            private void RemoveByEntityId(ulong entityId)
            {
                var idx = FindByEntityId(entityId);
                if (idx >= 0)
                    RemoveAt(idx);
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_cups, index + 1, _cups, index, remaining);
                _cups[--_count] = default;
            }
        }

        /// <summary>
        /// Tracks Piped Pour / Tea Awaiting (36723 -> 36724) expanding bleeding puddles across 3 waves.
        /// Each teapot casts 36723 (Pour, 1.7s), then ~6.3s later its helper begins pulsing 36724 (8 ticks over ~7.5s)
        /// while AreaOfInfluenceUp (1909) grows from 1 to 4 stacks (max radius 8y) until PAT 4573 clears the wave.
        /// Non-overlapping later waves are emitted via SubmitFutureHazard so active overlapping waves always leave safe space.
        /// </summary>
        private sealed class PipedPourPuddlesComponent : EncounterComponent
        {
            private const uint AidTroublingTeacups = 36716u;
            private const uint AidTeaAwhirl = 36717u;
            private const uint AidPossessTeacup = 36721u;
            private const uint AidPipedPour = 36722u;
            private const uint AidPour = 36723u;
            private const uint AidTeaAwaiting = 36724u;
            private const uint TidPossessTeacup = 276u;
            private const uint SidAreaOfInfluenceUp = 1909u;
            private const ushort TimelinePuddleEnd = 4573;

            private static readonly Vector2 ArenaCenterXZ = new(17f, -170f);
            private const float ArenaMaxDistSq = 25f * 25f;
            private const float MatchToleranceSq = 1.5f * 1.5f;
            private const float MaxPuddleRadiusYalms = 8.0f;
            private const float DefaultPourCastSec = 1.7f;
            private const float PourEndToActiveSec = 5.8f;
            private const float PourEndToExpireSec = 14.3f;
            private const float ActiveWindowFromStack1Sec = 8.0f;
            private const byte MaxPuddleTicks = 8;
            private const int MaxEntries = 16;

            private struct PuddleEntry
            {
                public ulong TeapotEntityId;
                public ulong HelperEntityId;
                public Vector2 OriginXZ;
                public float StartSec;
                public float EndSec;
                public float LastTickSec;
                public byte TickCount;
                public byte Stacks;
                public bool IsActive;
            }

            private readonly PuddleEntry[] _entries = new PuddleEntry[MaxEntries];
            private int _count;

            public PipedPourPuddlesComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidPipedPour);
                sink.RegisterOwnedActionId(AidPour);
                sink.RegisterOwnedActionId(AidTeaAwaiting);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidPour)
                    return;

                var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                if (!IsInsideArenaVicinity(origin))
                    return;

                var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + DefaultPourCastSec;
                var startSec = castEnd + PourEndToActiveSec;
                var endSec = castEnd + PourEndToExpireSec;

                var idx = FindByTeapotOrPos(caster.EntityId, origin);
                if (idx >= 0)
                {
                    ref var e = ref _entries[idx];
                    e.TeapotEntityId = caster.EntityId;
                    e.OriginXZ = origin;
                    e.StartSec = startSec;
                    e.EndSec = endSec;
                    e.LastTickSec = float.NegativeInfinity;
                    e.TickCount = 0;
                    e.Stacks = 0;
                    e.IsActive = false;
                    return;
                }

                if (_count < MaxEntries)
                {
                    _entries[_count++] = new PuddleEntry
                    {
                        TeapotEntityId = caster.EntityId,
                        OriginXZ = origin,
                        StartSec = startSec,
                        EndSec = endSec,
                        LastTickSec = float.NegativeInfinity
                    };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidPour)
                    return;

                var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var idx = FindByTeapotOrPos(caster.EntityId, origin);
                if (idx >= 0 && !_entries[idx].IsActive)
                {
                    _entries[idx].StartSec = nowSec + PourEndToActiveSec;
                    _entries[idx].EndSec = nowSec + PourEndToExpireSec;
                }
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId != SidAreaOfInfluenceUp || actor.IsLocalPlayer || actor.PartySlot >= 0)
                    return;

                var idx = FindByHelperOrPos(actor.EntityId, actor.PosXZ);
                if (idx < 0)
                {
                    if (!IsInsideArenaVicinity(actor.PosXZ) || _count >= MaxEntries)
                        return;

                    idx = _count++;
                    _entries[idx] = new PuddleEntry
                    {
                        HelperEntityId = actor.EntityId,
                        OriginXZ = actor.PosXZ,
                        StartSec = nowSec,
                        EndSec = nowSec + ActiveWindowFromStack1Sec,
                        LastTickSec = float.NegativeInfinity
                    };
                }

                ref var e = ref _entries[idx];
                e.HelperEntityId = actor.EntityId;
                e.IsActive = true;
                if (nowSec < e.StartSec)
                    e.StartSec = nowSec;

                var stacks = status.ExtraParam > 0 ? status.ExtraParam : (ushort)status.Stacks;
                if (e.Stacks == 0 && stacks <= 1)
                    e.EndSec = nowSec + ActiveWindowFromStack1Sec;
                if (stacks > e.Stacks)
                    e.Stacks = (byte)Math.Min(stacks, (ushort)4);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidTeaAwaiting)
                    return;

                var idx = FindByHelperOrPos(caster.EntityId, caster.PosXZ);
                if (idx < 0)
                {
                    if (!IsInsideArenaVicinity(caster.PosXZ) || _count >= MaxEntries)
                        return;

                    idx = _count++;
                    _entries[idx] = new PuddleEntry
                    {
                        HelperEntityId = caster.EntityId,
                        OriginXZ = caster.PosXZ,
                        StartSec = nowSec,
                        EndSec = nowSec + ActiveWindowFromStack1Sec,
                        LastTickSec = float.NegativeInfinity
                    };
                }

                ref var e = ref _entries[idx];
                e.HelperEntityId = caster.EntityId;
                e.IsActive = true;
                if (nowSec < e.StartSec)
                    e.StartSec = nowSec;

                if (e.TickCount == 0 || nowSec - e.LastTickSec > 0.5f)
                {
                    e.TickCount++;
                    e.LastTickSec = nowSec;
                }

                if (e.TickCount >= MaxPuddleTicks)
                    RemoveAt(idx);
            }

            public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
            {
                if (timelineId != TimelinePuddleEnd)
                    return;

                var idx = FindByTeapotOrPos(actor.EntityId, actor.PosXZ);
                if (idx >= 0)
                    RemoveAt(idx);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var earliestExpireSec = float.PositiveInfinity;
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].EndSec < earliestExpireSec)
                        earliestExpireSec = _entries[i].EndSec;
                }

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    var startSec = e.IsActive ? world.NowSec : MathF.Max(world.NowSec, e.StartSec);
                    var endSec = MathF.Max(e.EndSec, world.NowSec + 0.5f);
                    var qx = unchecked((uint)(int)MathF.Round(e.OriginXZ.X * 10f));
                    var qz = unchecked((uint)(int)MathF.Round(e.OriginXZ.Y * 10f));
                    var id = AidTeaAwaiting ^ (qx * 73856093u) ^ (qz * 19349663u);

                    var hazard = HazardSpec.Circle(
                        e.OriginXZ,
                        MaxPuddleRadiusYalms,
                        startSec,
                        endSec,
                        id: id,
                        dangerWeight: e.IsActive ? 2.5f : 2.0f,
                        actionId: AidTeaAwaiting);

                    // Emit currently active waves and any overlapping upcoming wave as active hazards;
                    // defer non-overlapping later waves (e.g., wave 3 while wave 1 is still up) to SubmitFutureHazard
                    // so the 13 teapots never simultaneously fill 100% of the circular arena.
                    if (e.IsActive || e.StartSec < earliestExpireSec - 0.5f)
                        sink.SubmitHazard(in hazard);
                    else
                        sink.SubmitFutureHazard(in hazard);
                }
            }

            private static bool IsInsideArenaVicinity(Vector2 pos) =>
                Vector2.DistanceSquared(pos, ArenaCenterXZ) <= ArenaMaxDistSq;

            private int FindByTeapotOrPos(ulong teapotId, Vector2 pos)
            {
                if (teapotId != 0UL)
                {
                    for (var i = 0; i < _count; i++)
                    {
                        if (_entries[i].TeapotEntityId == teapotId)
                            return i;
                    }
                }

                if (IsInsideArenaVicinity(pos))
                {
                    for (var i = 0; i < _count; i++)
                    {
                        if (Vector2.DistanceSquared(_entries[i].OriginXZ, pos) <= MatchToleranceSq)
                            return i;
                    }
                }

                return -1;
            }

            private int FindByHelperOrPos(ulong helperId, Vector2 pos)
            {
                if (helperId != 0UL)
                {
                    for (var i = 0; i < _count; i++)
                    {
                        if (_entries[i].HelperEntityId == helperId)
                            return i;
                    }
                }

                if (IsInsideArenaVicinity(pos))
                {
                    for (var i = 0; i < _count; i++)
                    {
                        if (Vector2.DistanceSquared(_entries[i].OriginXZ, pos) <= MatchToleranceSq)
                            return i;
                    }
                }

                return -1;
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

    private sealed class D083TrUmereiModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D083TrUmereiModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(148f, -433f), 19.5f, 19.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Dungeon/D08StrayboroughDeadwalk/D083Trumerei.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(148f, -433f), 19.5f, 19.5f));
            b.Oid(0x421Fu, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 37168u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 37147u, HazardShape.Rect, 50f, 6f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.7f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 37139u, HazardShape.Rect, 50f, 8f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 37133u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 37340u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6f, maxCasts: 5));
            ActivatePersistentComponent(new LineStackComponent(this, 0u, 37143u, lengthYalms: 80f, halfWidthYalms: 2.5f, durationSec: 5f, castActionId: 37144u));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 37146u, 8f, suppressHeadmarkerId: 196u));
            ActivatePersistentComponent(new GhostlyGuiseAndTetherComponent(this));
        }

        /// <summary>
        /// Handles Ghostly Guise (3949) form-toggling panels (MapEffect 12..15 at center +-9),
        /// Fleshbuster (37148, requires Ghostly Guise), Ghostduster (37145/37146, forbids Ghostly Guise),
        /// Poltergeist cross-wall (MapEffect 11, requires Ghostly Guise to cross quadrants),
        /// and ghost stretch tethers (bad 57 -> good 1, 20y, casts 39607/37138).
        /// </summary>
        private sealed class GhostlyGuiseAndTetherComponent : EncounterComponent
        {
            private const uint SidGhostlyGuise = 3949u;
            private const uint AidPoltergeist = 37132u;
            private const uint AidMemorialMarch1 = 37136u;
            private const uint AidMemorialMarch2 = 37065u;
            private const uint AidBitterRegretVisual = 37140u;
            private const uint AidMaliciousMistTether1 = 39607u;
            private const uint AidMaliciousMistTether2 = 37138u;
            private const uint AidGhostdusterBoss = 37145u;
            private const uint AidGhostdusterSpread = 37146u;
            private const uint AidFleshbuster = 37148u;
            private const uint TidGhostGood = 1u;
            private const uint TidGhostBad = 57u;
            private const uint TidMemorialDoll = 277u;
            private const uint HmResolved = 136u;
            private const uint HmGhostdusterSpread = 196u;

            private const byte MapIdxPoltergeistWall = 11;
            private const byte MapIdxPanelFirst = 12;
            private const byte MapIdxPanelLast = 15;
            private const uint MapStateAppear = 0x00020001u;
            private const uint MapStateWall1Up = 0x00200010u;
            private const uint MapStateWall2Up = 0x00800040u;
            private const uint MapStateWallDown = 0x00080004u;

            private static readonly Vector2 ArenaCenterXZ = new(148f, -433f);
            private static readonly Vector2[] GhostPanels =
            [
                new(138f, -443f), // NW: center + (-10, -10)
                new(158f, -443f), // NE: center + (+10, -10)
                new(138f, -423f), // SW: center + (-10, +10)
                new(158f, -423f), // SE: center + (+10, +10)
            ];

            private const float PanelSoakRadiusYalms = 0.9f;
            private const float PanelAvoidRadiusYalms = 3.2f;
            private const float SpreadClearanceYalms = 8.5f;
            private const float TetherStretchDistanceYalms = 20f;
            private const float TetherMaxDurationSec = 12f;
            private const float WallMaxDurationSec = 25f;
            private const int MaxTethers = 8;

            private enum GhostRequirement : byte
            {
                None = 0,
                RequireGhost = 1,
                RequireLiving = 2
            }

            private struct GhostTetherEntry
            {
                public ulong SourceId;
                public ulong TargetId;
                public float StartSec;
                public float EndSec;
                public bool IsGood;
            }

            private readonly GhostTetherEntry[] _tethers = new GhostTetherEntry[MaxTethers];
            private int _tetherCount;
            private bool _panelsActive;
            private bool _wallActive;
            private float _wallExpireSec;
            private GhostRequirement _castRequirement;
            private float _castReqEndSec;
            private uint _castReqActionId;
            private bool _playerHasGhost;
            private float _lastLocalGainSec;
            private bool _seenLiveStatusSnapshot;

            public GhostlyGuiseAndTetherComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_tethers, 0, _tetherCount);
                _tetherCount = 0;
                _panelsActive = false;
                _wallActive = false;
                _wallExpireSec = 0f;
                _castRequirement = GhostRequirement.None;
                _castReqEndSec = 0f;
                _castReqActionId = 0u;
                _playerHasGhost = false;
                _lastLocalGainSec = float.NegativeInfinity;
                _seenLiveStatusSnapshot = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidPoltergeist);
                sink.RegisterOwnedActionId(AidMemorialMarch1);
                sink.RegisterOwnedActionId(AidMemorialMarch2);
                sink.RegisterOwnedActionId(AidBitterRegretVisual);
                sink.RegisterOwnedActionId(AidMaliciousMistTether1);
                sink.RegisterOwnedActionId(AidMaliciousMistTether2);
                sink.RegisterOwnedActionId(AidGhostdusterBoss);
                sink.RegisterOwnedActionId(AidFleshbuster);
                sink.RegisterOwnedTetherId(TidGhostGood);
                sink.RegisterOwnedTetherId(TidGhostBad);
                sink.RegisterOwnedTetherId(TidMemorialDoll);
                sink.RegisterOwnedHeadmarkerId(HmResolved);
                sink.RegisterOwnedHeadmarkerId(HmGhostdusterSpread);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index is >= MapIdxPanelFirst and <= MapIdxPanelLast && mapEffect.State == MapStateAppear)
                {
                    _panelsActive = true;
                    return;
                }

                if (mapEffect.Index != MapIdxPoltergeistWall)
                    return;

                if (mapEffect.State is MapStateWall1Up or MapStateWall2Up)
                {
                    _wallActive = true;
                    _wallExpireSec = mapEffect.ObservedAtSec + WallMaxDurationSec;
                }
                else if (mapEffect.State == MapStateWallDown)
                {
                    _wallActive = false;
                    _wallExpireSec = 0f;
                }
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId != SidGhostlyGuise)
                    return;

                _panelsActive = true;
                if (actor.IsLocalPlayer)
                {
                    _playerHasGhost = true;
                    _lastLocalGainSec = nowSec;
                }
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId != SidGhostlyGuise)
                    return;

                if (actor.IsLocalPlayer)
                    _playerHasGhost = false;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidFleshbuster)
                {
                    _panelsActive = true;
                    _castRequirement = GhostRequirement.RequireGhost;
                    _castReqActionId = AidFleshbuster;
                    _castReqEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.7f;
                }
                else if (cast.ActionId is AidGhostdusterBoss or AidGhostdusterSpread)
                {
                    _panelsActive = true;
                    _wallActive = false;
                    _castRequirement = GhostRequirement.RequireLiving;
                    _castReqActionId = AidGhostdusterBoss;
                    var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.7f;
                    if (endSec > _castReqEndSec)
                        _castReqEndSec = endSec;
                }
                else if (cast.ActionId is AidMaliciousMistTether1 or AidMaliciousMistTether2)
                {
                    var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 9.7f;
                    for (var i = 0; i < _tetherCount; i++)
                    {
                        if (_tethers[i].SourceId == caster.EntityId)
                        {
                            _tethers[i].EndSec = endSec;
                            break;
                        }
                    }
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if ((cast.ActionId == AidFleshbuster && _castRequirement == GhostRequirement.RequireGhost)
                    || (cast.ActionId == AidGhostdusterBoss && _castRequirement == GhostRequirement.RequireLiving))
                {
                    _castRequirement = GhostRequirement.None;
                    _castReqEndSec = 0f;
                    _castReqActionId = 0u;
                }
                else if (cast.ActionId is AidMaliciousMistTether1 or AidMaliciousMistTether2)
                {
                    RemoveTetherBySource(caster.EntityId);
                }
            }

            public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                OnCastFinished(in caster, in cast, nowSec);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if ((cast.ActionId == AidFleshbuster && _castRequirement == GhostRequirement.RequireGhost)
                    || (cast.ActionId == AidGhostdusterBoss && _castRequirement == GhostRequirement.RequireLiving))
                {
                    _castRequirement = GhostRequirement.None;
                    _castReqEndSec = 0f;
                    _castReqActionId = 0u;
                }
                else if (cast.ActionId is AidMaliciousMistTether1 or AidMaliciousMistTether2)
                {
                    RemoveTetherBySource(caster.EntityId);
                }
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId is not (TidGhostBad or TidGhostGood))
                    return;

                var isGood = tether.TetherId == TidGhostGood;
                for (var i = 0; i < _tetherCount; i++)
                {
                    if (_tethers[i].SourceId == source.EntityId && _tethers[i].TargetId == tether.TargetEntityId)
                    {
                        _tethers[i].IsGood = isGood;
                        if (_tethers[i].EndSec <= nowSec)
                            _tethers[i].EndSec = nowSec + 9.7f;
                        return;
                    }
                }

                if (_tetherCount < MaxTethers)
                {
                    _tethers[_tetherCount++] = new GhostTetherEntry
                    {
                        SourceId = source.EntityId,
                        TargetId = tether.TargetEntityId,
                        StartSec = nowSec,
                        EndSec = nowSec + 9.7f,
                        IsGood = isGood
                    };
                }
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != 0u && tether.TetherId is not (TidGhostBad or TidGhostGood))
                    return;

                RemoveTetherBySource(source.EntityId);
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_castRequirement != GhostRequirement.None && world.NowSec > _castReqEndSec + 0.5f)
                {
                    _castRequirement = GhostRequirement.None;
                    _castReqEndSec = 0f;
                    _castReqActionId = 0u;
                }

                if (_wallActive && world.NowSec > _wallExpireSec)
                {
                    _wallActive = false;
                    _wallExpireSec = 0f;
                }

                for (var i = _tetherCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _tethers[i].StartSec + TetherMaxDurationSec)
                        RemoveTetherAt(i);
                }

                if (world.HasStatus(world.Player.EntityId, SidGhostlyGuise))
                {
                    _panelsActive = true;
                    _playerHasGhost = true;
                    _seenLiveStatusSnapshot = true;
                }
                else if (_seenLiveStatusSnapshot && world.NowSec - _lastLocalGainSec > 0.35f)
                {
                    _playerHasGhost = false;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var selfId = world.Player.EntityId;
                var hasGhost = world.HasStatus(selfId, SidGhostlyGuise) || _playerHasGhost;
                var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;

                // 1. Determine active Ghostly Guise requirement (Fleshbuster/Ghostduster takes priority over Poltergeist wall).
                var requirement = _castRequirement;
                var reqEndSec = _castReqEndSec;
                var reqActionId = _castReqActionId;
                if (requirement == GhostRequirement.None && _wallActive && _panelsActive)
                {
                    requirement = GhostRequirement.RequireGhost;
                    reqEndSec = MathF.Min(_wallExpireSec, world.NowSec + 4.0f);
                    reqActionId = AidPoltergeist;
                }

                var restrictToCurrentQuadrant = _wallActive && !hasGhost;

                var needsPanelToggle = false;
                if (requirement != GhostRequirement.None && _panelsActive)
                {
                    var wantGhost = requirement == GhostRequirement.RequireGhost;
                    if (hasGhost != wantGhost)
                    {
                        needsPanelToggle = true;
                        var panel = SelectTargetPanel(in world, restrictToCurrentQuadrant, preferSpreadFromAllies: requirement == GhostRequirement.RequireLiving);
                        var goalEndSec = MathF.Min(MathF.Max(reqEndSec, world.NowSec + 1.0f), world.NowSec + 4.0f);

                        sink.SubmitRadarMarker(new RadarMarkerSpec
                        {
                            Id = SidGhostlyGuise,
                            Kind = RadarMarkerKind.CircleRing,
                            PosXZ = panel,
                            RadiusYalms = PanelSoakRadiusYalms,
                            Label = wantGhost ? "GHOST_ON" : "GHOST_OFF"
                        });

                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.SoakDisk,
                            TargetXZ = panel,
                            RadiusYalms = PanelSoakRadiusYalms,
                            DeadbandYalms = 0.4f,
                            TargetPartyMask = selfMask,
                            Weight = 16f,
                            StartSec = world.NowSec,
                            EndSec = goalEndSec,
                            IsMandatory = true
                        });
                    }
                    else
                    {
                        // Already in the required state: forbid stepping onto any of the 4 toggle panels
                        // so dodging/spreading cannot accidentally flip Ghostly Guise back to the wrong form.
                        // If the player is currently standing on a panel (e.g. immediately after toggling),
                        // give a 3.5s exit lead (bounded by avoidEndSec) so the solver walks off cleanly in L0
                        // even when simultaneously stretching a 20y tether, instead of tripping Unavoidable.
                        var avoidEndSec = MathF.Max(reqEndSec, world.NowSec + 1.0f);
                        var playerPos = world.Player.PosXZ;
                        for (var i = 0; i < GhostPanels.Length; i++)
                        {
                            var insidePanel = Vector2.DistanceSquared(playerPos, GhostPanels[i]) <= (PanelAvoidRadiusYalms + 0.5f) * (PanelAvoidRadiusYalms + 0.5f);
                            var panelStartSec = insidePanel ? MathF.Min(world.NowSec + 3.5f, avoidEndSec - 0.1f) : world.NowSec;
                            sink.SubmitHazard(HazardSpec.Circle(
                                GhostPanels[i],
                                PanelAvoidRadiusYalms,
                                panelStartSec,
                                avoidEndSec,
                                id: SidGhostlyGuise ^ (uint)(i + 1),
                                dangerWeight: 2.5f,
                                actionId: reqActionId != 0u ? reqActionId : SidGhostlyGuise));
                        }
                    }
                }

                // 2. Ghost stretch tethers (bad 57 -> good 1): only emit StayOutside once we do not need
                //    to step onto our quadrant's ghost panel first (avoids mutually contradictory hard goals).
                for (var i = 0; i < _tetherCount; i++)
                {
                    ref readonly var t = ref _tethers[i];
                    if (!world.TryFindActor(t.SourceId, out var src) || src.IsDead
                        || !world.TryFindActor(t.TargetId, out var dst) || dst.IsDead)
                        continue;

                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = (uint)(8600 + i),
                        Kind = RadarMarkerKind.LineLink,
                        PosXZ = src.PosXZ,
                        SecondaryXZ = dst.PosXZ,
                        Label = t.IsGood ? "TETHER_OK" : "STRETCH"
                    });

                    if (needsPanelToggle || (_wallActive && !hasGhost))
                        continue;
                    if (selfId != t.SourceId && selfId != t.TargetId)
                        continue;

                    var partner = selfId == t.SourceId ? dst : src;
                    var arenaSpec = world.Arena;
                    var requiredDist = ClampDistanceToRectArena(TetherStretchDistanceYalms, partner.PosXZ, in arenaSpec);
                    var endSec = MathF.Max(t.EndSec > 0f ? t.EndSec : t.StartSec + 9.7f, world.NowSec + 1.0f);
                    var snapStartSec = MathF.Max(world.NowSec, endSec - 0.35f);

                    if (t.IsGood)
                    {
                        // Keep a soft-barrier circle slightly inside the 20y threshold so gap-closers
                        // cannot yank the player back into bad tether range without forcing movement.
                        sink.SubmitHazard(HazardSpec.Circle(
                            partner.PosXZ,
                            MathF.Max(1f, requiredDist - 0.5f),
                            snapStartSec,
                            endSec,
                            ownerEntityId: partner.EntityId,
                            id: HazardSpec.InstanceId(8600u ^ TidGhostGood, partner.EntityId),
                            dangerWeight: 1.5f,
                            actionId: AidMaliciousMistTether2));
                        continue;
                    }

                    sink.SubmitHazard(HazardSpec.Circle(
                        partner.PosXZ,
                        requiredDist,
                        snapStartSec,
                        endSec,
                        ownerEntityId: partner.EntityId,
                        id: HazardSpec.InstanceId(8600u ^ TidGhostBad, partner.EntityId),
                        dangerWeight: 2.0f,
                        actionId: AidMaliciousMistTether2));

                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StayOutside,
                        TargetXZ = partner.PosXZ,
                        RadiusYalms = requiredDist,
                        TargetEntityId = partner.EntityId,
                        TargetPartyMask = selfMask,
                        Weight = 8f,
                        StartSec = world.NowSec,
                        EndSec = endSec,
                        IsMandatory = true
                    });
                }
            }

            private static Vector2 SelectTargetPanel(in EncounterWorldView world, bool restrictToCurrentQuadrant, bool preferSpreadFromAllies)
            {
                var playerPos = world.Player.PosXZ;
                if (restrictToCurrentQuadrant)
                {
                    var east = playerPos.X >= ArenaCenterXZ.X;
                    var south = playerPos.Y >= ArenaCenterXZ.Y;
                    return (east, south) switch
                    {
                        (false, false) => GhostPanels[0],
                        (true, false) => GhostPanels[1],
                        (false, true) => GhostPanels[2],
                        _ => GhostPanels[3]
                    };
                }

                var bestIndex = 0;
                var bestScore = float.PositiveInfinity;
                for (var i = 0; i < GhostPanels.Length; i++)
                {
                    var panel = GhostPanels[i];
                    var score = Vector2.Distance(playerPos, panel);
                    if (preferSpreadFromAllies)
                    {
                        var minAllyDist = ComputeMinOtherPartyDist(in world, panel);
                        if (minAllyDist < SpreadClearanceYalms)
                            score += 100f + (SpreadClearanceYalms - minAllyDist) * 10f;
                    }

                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestIndex = i;
                    }
                }

                return GhostPanels[bestIndex];
            }

            private static float ComputeMinOtherPartyDist(in EncounterWorldView world, Vector2 point)
            {
                var selfId = world.Player.EntityId;
                var minDist = float.PositiveInfinity;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var member = ref world.Party[i];
                    if (member.EntityId == 0UL || member.EntityId == selfId || member.IsDead)
                        continue;
                    var d = Vector2.Distance(member.PosXZ, point);
                    if (d < minDist)
                        minDist = d;
                }
                return minDist;
            }

            private static float ClampDistanceToRectArena(float requiredDist, Vector2 originXZ, in ArenaBoundsSpec arena)
            {
                if (arena.Shape != ArenaShape.Rect || arena.HalfWidthOrRadius <= 0f || arena.HalfLength <= 0f)
                    return requiredDist;

                var inset = MathF.Max(0f, arena.PlayerEdgeInsetYalms);
                var effW = MathF.Max(0f, arena.HalfWidthOrRadius - inset);
                var effL = MathF.Max(0f, arena.HalfLength - inset);
                var c = arena.CenterXZ;
                var d0 = Vector2.DistanceSquared(originXZ, c + new Vector2(effW, effL));
                var d1 = Vector2.DistanceSquared(originXZ, c + new Vector2(effW, -effL));
                var d2 = Vector2.DistanceSquared(originXZ, c + new Vector2(-effW, effL));
                var d3 = Vector2.DistanceSquared(originXZ, c + new Vector2(-effW, -effL));
                var maxDist = MathF.Sqrt(MathF.Max(MathF.Max(d0, d1), MathF.Max(d2, d3)));
                return maxDist > 0.1f ? MathF.Min(requiredDist, maxDist) : requiredDist;
            }

            private void RemoveTetherBySource(ulong sourceId)
            {
                for (var i = _tetherCount - 1; i >= 0; i--)
                {
                    if (_tethers[i].SourceId == sourceId)
                        RemoveTetherAt(i);
                }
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

    private sealed class D081HisRoyalHeadnessLeonoggIModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D081HisRoyalHeadnessLeonoggIModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, 150f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Dungeon/D08StrayboroughDeadwalk/D081HisRoyalHeadnessLeonoggI.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 150f), 19.5f));
            b.Oid(0x4183u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 36529u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new MarchingDollsChargeComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36531u, HazardShape.Cone, 20f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f, maxCasts: 4));
            ActivatePersistentComponent(new ChasingAoeComponent(this, 39686u, 39687u, 4f, intervalSec: 1.6f, numHits: 5, iconId: 197u, tetherId: 0u, initialDelaySec: 0f, moveDistanceYalms: 3f, shape: HazardShape.Circle, param2: 0f));
        }

        /// <summary>
        /// Tracks straight-line marching doll helpers firing instant EventCast 36534 (~175ms interval, ~3.6y/s)
        /// after Team Spirit (36527) / Rush (36598). Uses velocity heading calibration and continuous avoidance
        /// so players sidestep incoming dolls before getting rooted and capped with Good Head (3948).
        /// </summary>
        private sealed class MarchingDollsChargeComponent : EncounterComponent
        {
            private const uint AidTeamSpirit = 36527u;
            private const uint AidRushCommand = 36598u;
            private const uint AidDollReady = 36533u;
            private const uint AidDollCharge = 36534u;
            private const uint AidTightHug = 36535u;
            private const float DollSpeedYps = 3.6f;
            private const float StaleTimeoutSec = 0.65f;
            private const float ExtrapolateCapSec = 0.45f;
            private const float RectForwardLenYalms = 5.5f;
            private const float RectBackLenYalms = 1.2f;
            private const float RectHalfWidthYalms = 1.6f;
            private const int MaxEntries = 16;

            private struct DollEntry
            {
                public ulong EntityId;
                public Vector2 LastPosXZ;
                public float FacingRad;
                public float LastTickSec;
                public bool HasVelocity;
            }

            private readonly DollEntry[] _dolls = new DollEntry[MaxEntries];
            private int _count;

            public MarchingDollsChargeComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_dolls, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidTeamSpirit);
                sink.RegisterOwnedActionId(AidRushCommand);
                sink.RegisterOwnedActionId(AidDollReady);
                sink.RegisterOwnedActionId(AidDollCharge);
                sink.RegisterOwnedActionId(AidTightHug);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidDollCharge)
                {
                    if (cast.TargetEntityId != 0UL)
                    {
                        RemoveByEntityId(caster.EntityId);
                        return;
                    }

                    var curPos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    var idx = FindByEntityId(caster.EntityId);
                    if (idx >= 0)
                    {
                        ref var e = ref _dolls[idx];
                        var delta = curPos - e.LastPosXZ;
                        if (delta.LengthSquared() > 0.0025f)
                        {
                            e.FacingRad = MathF.Atan2(delta.X, delta.Y);
                            e.HasVelocity = true;
                        }
                        else if (!e.HasVelocity)
                        {
                            e.FacingRad = caster.FacingRad;
                        }
                        e.LastPosXZ = curPos;
                        e.LastTickSec = nowSec;
                    }
                    else if (_count < MaxEntries)
                    {
                        _dolls[_count++] = new DollEntry
                        {
                            EntityId = caster.EntityId,
                            LastPosXZ = curPos,
                            FacingRad = caster.FacingRad,
                            LastTickSec = nowSec,
                            HasVelocity = false
                        };
                    }
                }
                else if (cast.ActionId == AidTightHug)
                {
                    var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    RemoveNearest(pos, 16.0f);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec - _dolls[i].LastTickSec > StaleTimeoutSec)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _dolls[i];
                    var dir = new Vector2(MathF.Sin(e.FacingRad), MathF.Cos(e.FacingRad));
                    var dt = Math.Clamp(world.NowSec - e.LastTickSec, 0f, ExtrapolateCapSec);
                    var pos = e.LastPosXZ + (dir * (DollSpeedYps * dt));
                    var spec = HazardSpec.Rect(
                        pos,
                        e.FacingRad,
                        RectForwardLenYalms,
                        RectHalfWidthYalms,
                        world.NowSec,
                        world.NowSec + 1.5f,
                        backLengthYalms: RectBackLenYalms,
                        id: HazardSpec.InstanceId(AidDollCharge, e.EntityId),
                        dangerWeight: 2.5f,
                        actionId: AidDollCharge) with
                    {
                        IsContinuousAvoidance = true,
                        IsMovingOrRotating = true
                    };
                    sink.SubmitHazard(in spec);
                }
            }

            private int FindByEntityId(ulong entityId)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (_dolls[i].EntityId == entityId)
                        return i;
                }
                return -1;
            }

            private void RemoveByEntityId(ulong entityId)
            {
                var idx = FindByEntityId(entityId);
                if (idx >= 0)
                    RemoveAt(idx);
            }

            private void RemoveNearest(Vector2 posXZ, float maxDistSq)
            {
                var bestIdx = -1;
                var bestDistSq = maxDistSq;
                for (var i = 0; i < _count; i++)
                {
                    var dSq = Vector2.DistanceSquared(_dolls[i].LastPosXZ, posXZ);
                    if (dSq <= bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestIdx = i;
                    }
                }
                if (bestIdx >= 0)
                    RemoveAt(bestIdx);
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_dolls, index + 1, _dolls, index, remaining);
                _dolls[--_count] = default;
            }
        }
    }
}
