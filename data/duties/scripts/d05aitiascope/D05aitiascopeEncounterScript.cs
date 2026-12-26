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
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 9f, 1.047f, actionId: 25673u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25676u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new StackWithCastComponent(this, 25677u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25674u, HazardShape.Cone, 40f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25668u, HazardShape.Cone, 20f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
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
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly AoeEntry[] _active = new AoeEntry[MaxEntries];
            private int _activeCount;
            private readonly ulong[] _pendingCasterIds = new ulong[MaxEntries];
            private int _pendingCount;
            private float _pendingActivationSec;

            public override void Reset()
            {
                _activeCount = 0;
                _pendingCount = 0;
                _pendingActivationSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(25670u);
                sink.RegisterOwnedActionId(25671u);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (25670u or 25671u))
                    return;

                if (_activeCount < MaxEntries)
                {
                    _active[_activeCount++] = new AoeEntry
                    {
                        CasterId = caster.EntityId,
                        OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        FacingRad = cast.RotationRad,
                        EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + (cast.ActionId == 25670u ? 3f : 1f)
                    };
                }
                _pendingCount = 0;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (25670u or 25671u) || _activeCount == 0)
                    return;

                Array.Copy(_active, 1, _active, 0, --_activeCount);
                _active[_activeCount] = default;

                if (cast.ActionId == 25670u && _pendingCount < MaxEntries)
                {
                    _pendingActivationSec = nowSec + 10f;
                    _pendingCasterIds[_pendingCount++] = caster.EntityId;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_activeCount > 0)
                {
                    for (var i = 0; i < _activeCount; i++)
                    {
                        ref readonly var e = ref _active[i];
                        var start = MathF.Max(world.NowSec, e.EndSec - 0.35f);
                        var spec = HazardSpec.Rect(e.OriginXZ, e.FacingRad, 20f, 3f, start, e.EndSec, ownerEntityId: e.CasterId, id: 25670u, actionId: 25670u);
                        sink.SubmitHazard(in spec);
                    }
                    return;
                }

                if (_pendingCount > 0 && _pendingActivationSec - world.NowSec < 5f && _pendingActivationSec >= world.NowSec - 0.2f)
                {
                    var start = MathF.Max(world.NowSec, _pendingActivationSec - 0.35f);
                    for (var i = 0; i < _pendingCount; i++)
                    {
                        if (world.TryFindActor(_pendingCasterIds[i], out var c))
                        {
                            var spec = HazardSpec.Rect(c.PosXZ, c.FacingRad, 20f, 3f, start, _pendingActivationSec, ownerEntityId: c.EntityId, id: 25671u, actionId: 25671u);
                            sink.SubmitHazard(in spec);
                        }
                    }
                }
            }
        }
    }

    private sealed class D052RhitahtynModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(11f, 144f);
        private static readonly ArenaBoundsSpec DefaultBounds = ArenaBoundsSpec.Rect(ArenaCenter, 19.5f, 19.5f);
        private static readonly Vector2[] SafeSquareCenters =
        [
            new(19.5f, 152f),
            new(2.5f, 152f),
            new(2.5f, 136f),
            new(19.5f, 136f),
        ];

        public D052RhitahtynModule()
            : base(DefaultBounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D05Aitiascope/D052Rhitahtyn.cs
            var arenaChanges = new ArenaChangesComponent(this);
            ActivatePersistentComponent(arenaChanges);
            ActivatePersistentComponent(new ShieldSkewerComponent(this, arenaChanges));
            ActivatePersistentComponent(new ShrapnelComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25687u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25679u, HazardShape.Rect, 14f, 20f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 25685u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 25686u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        private sealed class ArenaChangesComponent(EncounterModule module) : EncounterComponent(module)
        {
            private bool _narrowed;
            private bool _safespotsActive;
            private int _safePairIndex;
            private float _safespotEndSec;

            public bool SafespotsActive => _safespotsActive;

            public override void Reset()
            {
                _narrowed = false;
                _safespotsActive = false;
                Module.ClearArenaModifier(10);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.State == 0x00020001u && mapEffect.Index == 0x00)
                {
                    _narrowed = true;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Rect(ArenaCenter, 6.5f, 19.5f));
                }
                else if (mapEffect.State == 0x00200010u && mapEffect.Index is 0x01 or 0x02)
                {
                    _safePairIndex = mapEffect.Index == 0x01 ? 0 : 1;
                    _safespotsActive = true;
                    _safespotEndSec = mapEffect.ObservedAtSec + 7.3f;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Rect(ArenaCenter, 19.5f, 19.5f));
                }
                else if (mapEffect.State == 0x00080004u)
                {
                    if (mapEffect.Index == 0x00)
                    {
                        _narrowed = false;
                        _safespotsActive = false;
                        Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, DefaultBounds);
                    }
                    else if (mapEffect.Index is 0x01 or 0x02)
                    {
                        _safespotsActive = false;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_safespotsActive || world.NowSec > _safespotEndSec + 0.2f)
                    return;

                var a = _safePairIndex == 0 ? SafeSquareCenters[0] : SafeSquareCenters[1];
                var b = _safePairIndex == 0 ? SafeSquareCenters[2] : SafeSquareCenters[3];
                var best = Vector2.DistanceSquared(world.Player.PosXZ, a) <= Vector2.DistanceSquared(world.Player.PosXZ, b) ? a : b;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = best,
                    RadiusYalms = 4.5f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 5f,
                    StartSec = world.NowSec,
                    EndSec = _safespotEndSec,
                    IsMandatory = true
                });

                if (_narrowed)
                {
                    var spec = HazardSpec.Rect(ArenaCenter, 0f, 19.5f, 6.5f, MathF.Max(world.NowSec, _safespotEndSec - 0.35f), _safespotEndSec, backLengthYalms: 19.5f, id: 25680u, dangerWeight: 2f, actionId: 25680u);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class ShieldSkewerComponent(EncounterModule module, ArenaChangesComponent arenaChanges) : EncounterComponent(module)
        {
            private readonly SimpleAoeComponent _inner = new(module, 25680u, HazardShape.Rect, 40f, 7f, 0f, AoeOriginSource.SourceActor, isChargeRect: false);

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

            private readonly Vector2[] _positions = new Vector2[18];
            private int _count;
            private float _endSec;

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(25684u);

            public override void Update(in EncounterWorldView world)
            {
                if (_count > 0)
                {
                    if (world.NowSec > _endSec + 1.5f)
                        _count = 0;
                    return;
                }

                const float epsRad = 0.1f * (MathF.PI / 180f);
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var m = ref world.Actors[i];
                    if (m.DataId == 0x346Cu && m.PosXZ.Y < 144f)
                    {
                        if (m.FacingRad >= epsRad)
                            Load(Swne, world.NowSec + 8f);
                        else if (m.FacingRad <= -epsRad)
                            Load(Nwse, world.NowSec + 8f);
                        return;
                    }
                    if (m.DataId == 0x346Du)
                    {
                        if (m.PosXZ.X < 11f)
                            Load(West, world.NowSec + 8f);
                        else if (m.PosXZ.X > 11f)
                            Load(East, world.NowSec + 8f);
                        return;
                    }
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count == 0 || cast.ActionId != 25684u)
                    return;

                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                for (var i = 0; i < _count; i++)
                {
                    if (Vector2.DistanceSquared(_positions[i], pos) <= 1f)
                    {
                        var rem = _count - i - 1;
                        if (rem > 0) Array.Copy(_positions, i + 1, _positions, i, rem);
                        _count--;
                        return;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var start = MathF.Max(world.NowSec, _endSec - 0.35f);
                for (var i = 0; i < _count; i++)
                {
                    var spec = HazardSpec.Circle(_positions[i], 6f, start, _endSec, id: 25684u + (uint)i, actionId: 25684u);
                    sink.SubmitHazard(in spec);
                }
            }

            private void Load(Vector2[] src, float endSec)
            {
                Array.Copy(src, _positions, src.Length);
                _count = src.Length;
                _endSec = endSec;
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
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25691u, HazardShape.Cone, 20f, 0.393f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25692u, HazardShape.Cone, 20f, 0.393f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25690u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25697u, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25696u, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25704u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25695u, HazardShape.Rect, 70f, 6f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 27756u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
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
                defaultDurationSec: 32f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 25701u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 25700u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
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
