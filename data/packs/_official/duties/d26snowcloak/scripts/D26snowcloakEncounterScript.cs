using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D26snowcloak;

/// <summary>
/// Generated from BossModReborn CFC 27 for duty 'd26snowcloak' (Territory 1062).
/// </summary>
public sealed class D26snowcloakEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d26snowcloak";
    public const uint MapTerritoryId = 1062u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D26snowcloakEncounterScript()
    {
        RegisterBoss(new D261WandilModule(), [0xD07u]);
        RegisterBoss(new D260NorthernBateleurModule(), [0xD1Eu]);
        RegisterBoss(new D262YetiModule(), [0x3977u]);
        RegisterBoss(new D263FenrirModule(), [0x3979u]);
    }

    private sealed class D261WandilModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(56.41631f, -88.51856f);

        public D261WandilModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenter, 17.8f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D26Snowcloak/D261Wandil.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xD09u], priority: 20, reasonCode: "frost_bomb"));
            ActivatePersistentComponent(new TundraArenaChangeComponent(this, ArenaCenter));
            ActivatePersistentComponent(new SnowDriftMoveComponent(this));
            ActivatePersistentComponent(new CleaveComponent(this, 3084u, HazardShape.Cone, 11.23f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0xD07u]));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3111u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 3085u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 3080u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Shrinks arena to radius 12y after Tundra voidzone EAnim and warns during cast.</summary>
        private sealed class TundraArenaChangeComponent(EncounterModule module, Vector2 center) : EncounterComponent(module)
        {
            private const uint TundraActionId = 3082u;
            private const uint VoidzoneDataId = 0x1E9661u;
            private bool _warningActive;
            private bool _shrunk;
            private float _warningEndSec;

            public override void Reset()
            {
                _warningActive = false;
                _shrunk = false;
                Module.ClearArenaModifier(10);
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(TundraActionId);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != TundraActionId)
                    return;
                _warningActive = true;
                _warningEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f) + 2f;
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                var state = ((uint)param1 << 16) | param2;
                if (state == 0x00040008u && actor.DataId == VoidzoneDataId)
                {
                    _shrunk = true;
                    _warningActive = false;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(center, 12f));
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_warningActive && world.NowSec > _warningEndSec + 0.5f)
                    _warningActive = false;
                if (_shrunk && (!world.Player.InCombat || (world.HasPrimaryBoss && world.PrimaryBoss.IsDead)))
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_shrunk)
                    sink.SetArenaBounds(ArenaBoundsSpec.Circle(center, 12f));
                var endSec = _warningEndSec;
                if (_warningActive && endSec > world.NowSec)
                    sink.SubmitHazard(HazardSpec.Donut(center, 12f, 20f, MathF.Max(world.NowSec, endSec - 0.35f), endSec, id: TundraActionId, actionId: TundraActionId));
            }
        }

        /// <summary>Requires moving during Snow Drift until its raidwide hits.</summary>
        private sealed class SnowDriftMoveComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint SnowDriftVisualActionId = 3080u;
            private const uint SnowDriftActionId = 3079u;
            private bool _active;
            private float _startSec;
            private float _endSec;

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(SnowDriftVisualActionId);
                sink.RegisterOwnedActionId(SnowDriftActionId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != SnowDriftVisualActionId)
                    return;
                _active = true;
                _startSec = nowSec;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 2f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == SnowDriftActionId)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.5f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Freezing,
                    OriginXZ = world.Player.PosXZ,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                });
            }
        }
    }

    private sealed class D260NorthernBateleurModule : EncounterModule
    {
        public D260NorthernBateleurModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-13f, -145f), 40f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D26Snowcloak/D260NorthernBateleur.cs
            ActivatePersistentComponent(new WallRemovalComponent(this));
            ActivatePersistentComponent(new FrostbiteWindComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 31264u, HazardShape.Cone, 7.9f, 0.785f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3259u, HazardShape.Cone, 7.69f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 331u, HazardShape.Cone, 6.9f, 0.524f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
        }

        /// <summary>Expands arena bounds when the ice wall opens.</summary>
        private sealed class WallRemovalComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint WallController1DataId = 0x1E94F1u;
            private bool _opened;

            public override void Reset()
            {
                _opened = false;
                Module.ClearArenaModifier(11);
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                var state = ((uint)param1 << 16) | param2;
                if (state == 0x00040008u && actor.DataId == WallController1DataId)
                {
                    _opened = true;
                    Module.SetArenaModifier(11, 21, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(new Vector2(-48f, -125f), 34f));
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_opened)
                    sink.SetArenaBounds(ArenaBoundsSpec.Circle(new Vector2(-48f, -125f), 34f));
            }
        }

        /// <summary>Tracks rectangular wind hazard zones controlled by EAnim state.</summary>
        private sealed class FrostbiteWindComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint Wind1 = 0x1E96D4u;
            private const uint Wind2 = 0x1E94F0u;
            private const uint Wind3 = 0x1E94F2u;
            private const float DegToRad = MathF.PI / 180f;

            private struct WindZone
            {
                public bool Active;
                public bool Risky;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly WindZone[] _zones = new WindZone[3];

            public override void Reset() => Array.Clear(_zones, 0, _zones.Length);

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                var idx = actor.DataId switch
                {
                    Wind1 => 0,
                    Wind2 => 1,
                    Wind3 => 2,
                    _ => -1
                };
                if (idx < 0)
                    return;

                var (origin, angleDeg) = idx switch
                {
                    0 => (new Vector2(1.5f, -140.75f), -135f),
                    1 => (new Vector2(-31.462f, -167.332f), -36f),
                    _ => (new Vector2(-51.839f, -132.241f), -13f)
                };

                var state = ((uint)param1 << 16) | param2;
                if (state == 0x00040008u)
                {
                    _zones[idx] = new WindZone
                    {
                        Active = true,
                        Risky = true,
                        OriginXZ = origin,
                        FacingRad = angleDeg * DegToRad,
                        EndSec = nowSec + 5f
                    };
                }
                else if (state == 0x00010002u && _zones[idx].Active)
                {
                    _zones[idx].Risky = false;
                    _zones[idx].EndSec = nowSec + 5f;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _zones.Length; i++)
                {
                    ref readonly var z = ref _zones[i];
                    if (!z.Active)
                        continue;
                    var endSec = z.Risky ? world.NowSec + 1.5f : z.EndSec;
                    if (!z.Risky && world.NowSec > endSec)
                        continue;
                    var weight = z.Risky ? 2.0f : 0.7f;
                    sink.SubmitHazard(HazardSpec.Rect(z.OriginXZ, z.FacingRad, 17f, 17f, world.NowSec, endSec, 0f, HazardCertainty.DeterministicStatic, 0UL, 30000u + (uint)i, weight));
                }
            }
        }
    }

    private sealed class D262YetiModule : EncounterModule
    {
        public D262YetiModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-98.24f, -115.6f), 19.6f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D26Snowcloak/D262Yeti.cs
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [29586u, 29591u], [0f, 10f], [11f, 40f], intervalSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29585u, HazardShape.Cone, 12f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29590u, HazardShape.Circle, 2f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29589u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 6.5f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 29592u, 5f, defaultDurationSec: 5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 29582u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class D263FenrirModule : EncounterModule
    {
        public D263FenrirModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(1.12f, 65.1f), 25.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D26Snowcloak/D263Fenrir.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29593u, HazardShape.Cone, 50f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29648u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29600u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new LineOfSightAoeComponent(this, 29599u, 80f, [0x397Au], mode: LineOfSightMode.Radial, excludeAnimState1: 1));
            ActivatePersistentComponent(new PillarShatter2Component(this));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 29595u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 29596u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        /// <summary>Predicts PillarShatter2 (8y circle) on surviving icicles after Lunar Cry finishes.</summary>
        private sealed class PillarShatter2Component(EncounterModule module) : EncounterComponent(module)
        {
            private const uint LunarCryActionId = 29599u;
            private const uint PillarShatter2ActionId = 29601u;
            private const uint IcicleDataId = 0x397Au;
            private const int MaxIcicles = 16;

            private readonly Vector2[] _positions = new Vector2[MaxIcicles];
            private int _count;
            private float _endSec;
            private bool _capturePending;

            public override void Reset()
            {
                _count = 0;
                _capturePending = false;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(LunarCryActionId);
                sink.RegisterOwnedActionId(PillarShatter2ActionId);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == LunarCryActionId)
                {
                    _capturePending = true;
                    _endSec = nowSec + 4.5f;
                }
                else if (cast.ActionId == PillarShatter2ActionId)
                {
                    _count = 0;
                    _capturePending = false;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_capturePending)
                {
                    _count = 0;
                    for (var i = 0; i < world.Actors.Length && _count < MaxIcicles; i++)
                    {
                        ref readonly var actor = ref world.Actors[i];
                        if (actor.DataId == IcicleDataId && !actor.IsDead && actor.AnimState1 != 1)
                            _positions[_count++] = actor.PosXZ;
                    }
                    _capturePending = false;
                }

                if (_count > 0 && world.NowSec > _endSec + 0.25f)
                    _count = 0;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;
                var startSec = MathF.Max(world.NowSec, _endSec - 0.35f);
                for (var i = 0; i < _count; i++)
                    sink.SubmitHazard(HazardSpec.Circle(_positions[i], 8f, startSec, _endSec, id: PillarShatter2ActionId + (uint)i, actionId: PillarShatter2ActionId));
            }
        }
    }
}
