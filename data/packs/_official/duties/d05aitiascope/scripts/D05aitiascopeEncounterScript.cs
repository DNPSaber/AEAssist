using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D05aitiascope;

/// <summary>
/// Generated from BossModReborn CFC 786 for duty 'd05aitiascope' (Territory 978).
/// </summary>
public sealed class D05aitiascopeEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d05aitiascope";
    public const uint MapTerritoryId = 978u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D05aitiascopeEncounterScript()
    {
        RegisterBoss(new D051LiviaModule(), [0x3469u]);
        RegisterBoss(new D052RhitahtynModule(), [0x346Bu]);
        RegisterBoss(new D053AmonModule(), [0x346Eu]);
    }

    private sealed class D051LiviaModule : EncounterModule
    {
        private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
            new Vector2(-6f, 471f),
            19.425f,
            0f,
            [ArenaCutout.Rect(new Vector2(-6f, 491.025f), 20f, 1.25f)]);

        public D051LiviaModule()
            : base(DefaultArena)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D05Aitiascope/D051Livia.cs
            ActivatePersistentComponent(new AglaeaShotComponent(this));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 9f, 1.047f, actionId: 25673u, iconId: 0u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25676u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 25677u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25674u, HazardShape.Cone, 40f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25668u, HazardShape.Cone, 20f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 25672u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class AglaeaShotComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const int MaxEntries = 32;
            private struct AoeEntry
            {
                public ulong CasterId;
                public uint ActionId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
                public bool Pending;
            }

            private readonly AoeEntry[] _active = new AoeEntry[MaxEntries];
            private int _activeCount;

            public override void Reset() => _activeCount = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(25670u);
                sink.RegisterOwnedActionId(25671u);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (25670u or 25671u))
                    return;

                var slot = 0;
                while (slot < _activeCount && _active[slot].CasterId != caster.EntityId)
                    slot++;
                if (slot == MaxEntries)
                    return;
                if (slot == _activeCount)
                    _activeCount++;
                _active[slot] = new AoeEntry
                {
                    CasterId = caster.EntityId,
                    ActionId = cast.ActionId,
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + (cast.ActionId == 25670u ? 3f : 1f)
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                for (var i = 0; i < _activeCount; i++)
                {
                    ref var entry = ref _active[i];
                    if (entry.CasterId != caster.EntityId || entry.ActionId != cast.ActionId)
                        continue;
                    if (cast.ActionId == 25670u)
                    {
                        // Predict this caster's return shot until its actual cast replaces it.
                        entry.ActionId = 25671u;
                        entry.EndSec = nowSec + 10f;
                        entry.Pending = true;
                    }
                    else
                        _active[i] = _active[--_activeCount];
                    return;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _activeCount - 1; i >= 0; i--)
                    if (world.NowSec > _active[i].EndSec + 0.2f)
                        _active[i] = _active[--_activeCount];
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _activeCount; i++)
                {
                    ref readonly var e = ref _active[i];
                    var end = e.EndSec;
                    if (end <= world.NowSec)
                        continue;
                    var origin = e.OriginXZ;
                    var facing = e.FacingRad;
                    if (e.Pending)
                    {
                        if (end - world.NowSec >= 5f || !world.TryFindActor(e.CasterId, out var actor))
                            continue;
                        origin = actor.PosXZ;
                        facing = actor.FacingRad;
                    }
                    var start = MathF.Max(world.NowSec, end - 0.35f);
                    var spec = HazardSpec.Rect(origin, facing, 20f, 3f, start, end, ownerEntityId: e.CasterId,
                        id: HazardSpec.InstanceId(e.ActionId, e.CasterId), actionId: e.ActionId);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }

    private sealed class D052RhitahtynModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(11f, 144f);
        private static readonly ArenaBoundsSpec DefaultBounds = ArenaBoundsSpec.Rect(ArenaCenter, 19.5f, 19.5f);
        private static readonly ArenaBoundsSpec NarrowBounds = ArenaBoundsSpec.Rect(ArenaCenter, 6.5f, 19.5f);
        private static readonly ArenaBoundsSpec NorthwestSoutheast = OpenShelters(136f, 152f);
        private static readonly ArenaBoundsSpec SouthwestNortheast = OpenShelters(152f, 136f);

        private static ArenaBoundsSpec OpenShelters(float westZ, float eastZ) =>
            ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.FromPolygon(
            [
                new(4.5f, 124.5f), new(17.5f, 124.5f),
                new(17.5f, eastZ - 4f), new(22f, eastZ - 4f), new(22f, eastZ + 4f), new(17.5f, eastZ + 4f),
                new(17.5f, 163.5f), new(4.5f, 163.5f),
                new(4.5f, westZ + 4f), new(0f, westZ + 4f), new(0f, westZ - 4f), new(4.5f, westZ - 4f)
            ]));

        public D052RhitahtynModule()
            : base(DefaultBounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D05Aitiascope/D052Rhitahtyn.cs
            var shrapnel = new ShrapnelComponent(this);
            var arenaChanges = new ArenaChangesComponent(this, shrapnel);
            ActivatePersistentComponent(arenaChanges);
            ActivatePersistentComponent(new ShieldSkewerComponent(this, arenaChanges));
            ActivatePersistentComponent(shrapnel);
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25687u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25679u, HazardShape.Rect, 14f, 20f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 25685u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 25686u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        private sealed class ArenaChangesComponent(EncounterModule module, ShrapnelComponent shrapnel) : EncounterComponent(module)
        {
            private bool _northwest;
            private bool _open;
            private bool? _preferEast;
            private float _skewerEndSec;

            public bool SafespotsActive { get; private set; }

            public override void Reset()
            {
                SafespotsActive = false;
                _northwest = false;
                _open = false;
                _preferEast = null;
                _skewerEndSec = 0f;
                Module.ClearArenaModifier(10);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 25680u)
                    _skewerEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 11f;
                else if (cast.ActionId == 25684u && SafespotsActive && cast.HasLocation)
                    _preferEast = cast.LocationXZ.X < ArenaCenter.X;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 25680u)
                    SafespotsActive = false;
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.State == 0x00020001u && mapEffect.Index == 0x00)
                {
                    Reset();
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, NarrowBounds);
                }
                else if (mapEffect.State == 0x00200010u && mapEffect.Index is >= 1 and <= 4)
                {
                    // 1+4 = NW/SE, 2+3 = SW/NE; walls stay closed until ~7.3s later.
                    _northwest = mapEffect.Index is 1 or 4;
                    SafespotsActive = true;
                    if (_skewerEndSec <= mapEffect.ObservedAtSec)
                        _skewerEndSec = mapEffect.ObservedAtSec + 10.9f;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, NarrowBounds);
                }
                else if (mapEffect.State == 0x00080004u)
                {
                    if (mapEffect.Index == 0x00)
                        Reset();
                    else if (SafespotsActive && mapEffect.Index is >= 1 and <= 4 && (mapEffect.Index is 1 or 4) == _northwest)
                    {
                        _open = true;
                        Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, _northwest ? NorthwestSoutheast : SouthwestNortheast);
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_skewerEndSec > 0f && world.NowSec > _skewerEndSec + 1.5f)
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!SafespotsActive)
                    return;

                // Resolution may lag past cast estimate; extend output only while keeping Update timeout intact.
                var end = MathF.Max(world.NowSec + 0.01f, _skewerEndSec);
                var west = new Vector2(_open ? 2f : 7f, _northwest ? 136f : 152f);
                var east = new Vector2(_open ? 20f : 15f, _northwest ? 152f : 136f);
                var useEast = _preferEast ?? shrapnel.WestBlocked ??
                    (Vector2.DistanceSquared(world.Player.PosXZ, east) <= Vector2.DistanceSquared(world.Player.PosXZ, west));
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = useEast ? east : west,
                    RadiusYalms = 1f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 5f,
                    StartSec = world.NowSec,
                    EndSec = end,
                    IsMandatory = true
                });

                // Before opening, the whole hallway is in Skewer range; align with the opening to avoid dead-end calls.
                if (_open)
                {
                    var spec = HazardSpec.Rect(ArenaCenter, 0f, 19.5f, 7f, MathF.Max(world.NowSec, end - 0.35f), end, backLengthYalms: 19.5f, id: 25680u, dangerWeight: 2f, actionId: 25680u);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class ShieldSkewerComponent(EncounterModule module, ArenaChangesComponent arenaChanges) : EncounterComponent(module)
        {
            private readonly SimpleAoeComponent _inner = new(module, 25680u, HazardShape.Rect, 40f, 7f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 11f);

            public override void Reset() => _inner.Reset();
            public override void RegisterOwnedIds(IMechanicSink sink) => _inner.RegisterOwnedIds(sink);
            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastStarted(in caster, in cast, nowSec);
            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastFinished(in caster, in cast, nowSec);
            public override void Update(in EncounterWorldView world) => _inner.Update(in world);

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!arenaChanges.SafespotsActive)
                    _inner.Emit(in world, sink);
            }
        }

        private sealed class ShrapnelComponent(EncounterModule module) : EncounterComponent(module)
        {
            private static readonly Vector2[] Swne =
            [
                new(-6.027f, 153.979f), new(7.98f, 160.998f), new(20.981f, 126.97f), new(7.98f, 146.99f), new(27.97f, 140.978f),
                new(20.981f, 140.978f), new(27.97f, 133.99f), new(13.992f, 140.978f), new(20.981f, 133.99f), new(0.992f, 146.99f),
                new(0.992f, 153.979f), new(-6.027f, 160.998f), new(13.992f, 126.97f), new(13.992f, 133.99f), new(0.992f, 160.998f),
                new(-6.027f, 146.99f), new(7.98f, 153.979f), new(27.97f, 126.97f)
            ];
            private static readonly Vector2[] Nwse =
            [
                new(20.981f, 160.998f), new(13.992f, 153.979f), new(-6.027f, 140.978f), new(13.992f, 160.998f), new(-6.027f, 126.97f),
                new(7.98f, 126.97f), new(0.992f, 133.99f), new(7.98f, 133.99f), new(-6.027f, 133.99f), new(27.97f, 153.979f),
                new(13.992f, 146.99f), new(20.981f, 146.99f), new(0.992f, 126.97f), new(0.992f, 140.978f), new(27.97f, 160.998f),
                new(27.97f, 146.99f), new(20.981f, 153.979f), new(7.98f, 140.978f)
            ];
            private static readonly Vector2[] West =
            [
                new(-6.027f, 160.998f), new(0.992f, 153.979f), new(7.98f, 133.99f), new(-6.027f, 146.99f), new(-6.027f, 140.978f),
                new(0.992f, 133.99f), new(-6.027f, 133.99f), new(7.98f, 126.97f), new(0.992f, 140.978f), new(7.98f, 153.979f),
                new(-6.027f, 153.979f), new(0.992f, 146.99f), new(0.992f, 126.97f), new(-6.027f, 126.97f), new(0.992f, 160.998f),
                new(7.98f, 160.998f), new(7.98f, 146.99f), new(7.98f, 140.978f)
            ];
            private static readonly Vector2[] East =
            [
                new(13.992f, 160.998f), new(20.981f, 146.99f), new(20.981f, 140.978f), new(27.97f, 146.99f), new(27.97f, 140.978f),
                new(20.981f, 133.99f), new(13.992f, 126.97f), new(27.97f, 126.97f), new(27.97f, 133.99f), new(13.992f, 146.99f),
                new(27.97f, 153.979f), new(20.981f, 153.979f), new(20.981f, 126.97f), new(13.992f, 133.99f), new(13.992f, 153.979f),
                new(27.97f, 160.998f), new(20.981f, 160.998f), new(13.992f, 140.978f)
            ];

            private struct Blast
            {
                public Vector2 Position;
                public float EndSec;
                public uint Id;
                public ulong CasterId;
            }

            private readonly Blast[] _blasts = new Blast[18];
            private int _count;
            private uint _nextId = 25684u;
            private bool _markerLoaded;

            public bool? WestBlocked { get; private set; }

            public override void Reset()
            {
                _count = 0;
                _nextId = 25684u;
                _markerLoaded = false;
                WestBlocked = null;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(25684u);

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                    if (world.NowSec > _blasts[i].EndSec + 1.5f)
                        Remove(i);

                // Markers from the same batch may linger after impact; do not reload the whole prediction batch.
                const float epsRad = 0.1f * (MathF.PI / 180f);
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var m = ref world.Actors[i];
                    if (m.DataId is not (0x346Cu or 0x346Du))
                        continue;
                    if (_markerLoaded)
                        return;
                    if (m.DataId == 0x346Cu && m.PosXZ.Y < ArenaCenter.Y && MathF.Abs(m.FacingRad) >= epsRad)
                    {
                        Load(m.FacingRad > 0f ? Swne : Nwse, world.NowSec + 8f);
                        return;
                    }
                    if (m.DataId == 0x346Du && m.PosXZ.X != ArenaCenter.X)
                    {
                        WestBlocked = m.PosXZ.X < ArenaCenter.X;
                        Load(WestBlocked.Value ? West : East, world.NowSec + 9.5f);
                        return;
                    }
                }
                if (_count == 0)
                    _markerLoaded = false;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != 25684u || !cast.HasLocation)
                    return;

                // Three impact waves are ~0.5s apart; calibrate each from live casts and record even without markers.
                var i = 0;
                while (i < _count && Vector2.DistanceSquared(_blasts[i].Position, cast.LocationXZ) > 1f)
                    i++;
                if (i == _blasts.Length)
                    return;
                if (i == _count)
                {
                    _blasts[i].Id = _nextId++;
                    _count++;
                }
                _markerLoaded = true;
                _blasts[i].Position = cast.LocationXZ;
                _blasts[i].EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3.5f;
                _blasts[i].CasterId = caster.EntityId;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != 25684u)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    if ((_blasts[i].CasterId != 0 && _blasts[i].CasterId == caster.EntityId) ||
                        (cast.HasLocation && Vector2.DistanceSquared(_blasts[i].Position, cast.LocationXZ) <= 1f))
                    {
                        Remove(i);
                        return;
                    }
                }
            }

            private void Remove(int i)
            {
                _blasts[i] = _blasts[--_count];
                if (_count == 0)
                {
                    _nextId = 25684u;
                    WestBlocked = null;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var blast = ref _blasts[i];
                    var end = MathF.Max(world.NowSec + 0.01f, blast.EndSec);
                    var spec = HazardSpec.Circle(blast.Position, 6f, MathF.Max(world.NowSec, end - 0.35f), end, id: blast.Id, actionId: 25684u);
                    sink.SubmitHazard(in spec);
                }
            }

            private void Load(Vector2[] src, float endSec)
            {
                _markerLoaded = true;
                _count = src.Length;
                for (var i = 0; i < _count; i++)
                    _blasts[i] = new Blast { Id = _nextId++, Position = src[i], EndSec = endSec };
            }
        }
    }

    private sealed class D053AmonModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(11f, -490f);
        private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
            ArenaCenter,
            19.5f,
            0f,
            [ArenaCutout.Rect(new Vector2(11f, -469.521f), 20f, 1.25f)]);
        private static readonly ArenaBoundsSpec CurtainCallArena = ArenaBoundsSpec.CustomMultiDiff(
            ArenaCenter,
            19.5f,
            0f,
            [
                ArenaCutout.Rect(new Vector2(11f, -469.521f), 20f, 1.25f),
                ArenaCutout.Circle(ArenaCenter, 6.5f),
            ]);

        public D053AmonModule()
            : base(DefaultArena)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D05Aitiascope/D053Amon.cs
            ActivatePersistentComponent(new CurtainCallArenaChangeComponent(this));
            ActivatePersistentComponent(new CurtainCallPrePositionComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25691u, HazardShape.Cone, 20f, 0.393f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25692u, HazardShape.Cone, 20f, 0.393f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 11f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25690u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25697u, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25696u, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25704u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25695u, HazardShape.Rect, 70f, 6f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 27756u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 14.7f));
            ActivatePersistentComponent(new LineOfSightAoeComponent(
                this,
                25702u,
                60f,
                [0x3470u],
                mode: LineOfSightMode.Radial,
                safeInsideHitbox: false,
                blockersImpassable: true,
                gateMapEffectIndex: 0x05,
                gateMapEffectState: 0x00020001u,
                defaultDurationSec: 32f,
                blockerShadowRadiusScale: 0.55f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 25701u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 25700u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        private sealed class CurtainCallPrePositionComponent(EncounterModule module) : EncounterComponent(module)
        {
            private static readonly Vector2 DefaultCurtainOriginXZ = new(11f, -510f);
            private static readonly Vector2 DefaultIcePosXZ = new(11f, -490f);

            private bool _curtainActive;
            private bool _iceCasting;
            private bool _iceLanded;
            private Vector2 _curtainOriginXZ = DefaultCurtainOriginXZ;
            private Vector2 _icePosXZ = DefaultIcePosXZ;
            private float _iceEndSec;

            public override void Reset()
            {
                _curtainActive = false;
                _iceCasting = false;
                _iceLanded = false;
                _curtainOriginXZ = DefaultCurtainOriginXZ;
                _icePosXZ = DefaultIcePosXZ;
                _iceEndSec = 0f;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 25702u)
                {
                    _curtainActive = true;
                    _curtainOriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                }
                else if (cast.ActionId == 27756u)
                {
                    _iceCasting = true;
                    _iceLanded = false;
                    _icePosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _iceEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 14.7f;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 25702u)
                    _curtainActive = false;
                else if (cast.ActionId == 27756u)
                    _iceCasting = false;
            }

            public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 25702u)
                    _curtainActive = false;
                else if (cast.ActionId == 27756u)
                    _iceCasting = false;
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index != 0x05)
                    return;

                if (mapEffect.State == 0x00020001u)
                {
                    _iceLanded = true;
                }
                else if (mapEffect.State == 0x00080004u)
                {
                    _curtainActive = false;
                    _iceCasting = false;
                    _iceLanded = false;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_curtainActive || !_iceCasting || _iceLanded)
                    return;
                if (world.NowSec < _iceEndSec - 5.0f || world.NowSec > _iceEndSec + 0.5f)
                    return;

                var toIce = _icePosXZ - _curtainOriginXZ;
                var len = toIce.Length();
                var dir = len > 0.1f ? toIce / len : new Vector2(0f, 1f);
                var prePos = _icePosXZ + (dir * 8.0f);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = prePos,
                    RadiusYalms = 2.0f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 4.0f,
                    StartSec = world.NowSec,
                    EndSec = MathF.Max(world.NowSec + 0.1f, _iceEndSec),
                    IsMandatory = false
                });
            }
        }

        private sealed class CurtainCallArenaChangeComponent(EncounterModule module) : EncounterComponent(module)
        {
            public override void Reset() => Module.ClearArenaModifier(11);

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index != 0x05)
                    return;

                if (mapEffect.State == 0x00020001u)
                    Module.SetArenaModifier(11, 21, ArenaModifierOp.ReplaceOuter, CurtainCallArena);
                else if (mapEffect.State == 0x00080004u)
                    Module.SetArenaModifier(11, 21, ArenaModifierOp.ReplaceOuter, DefaultArena);
            }
        }
    }
}
