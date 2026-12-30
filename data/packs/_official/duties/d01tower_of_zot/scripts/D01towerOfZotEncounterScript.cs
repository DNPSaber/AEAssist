using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D01towerOfZot;

/// <summary>
/// Generated from BossModReborn CFC 783 for duty 'd01tower_of_zot' (Territory 952).
/// </summary>
public sealed class D01towerOfZotEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d01tower_of_zot";
    public const uint MapTerritoryId = 952u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D01towerOfZotEncounterScript()
    {
        RegisterBoss(new D011MinduruvaModule(), [0x33EEu]);
        RegisterBoss(new D012SanduruvaModule(), [0x33EFu]);
        RegisterBoss(new D013MagusSistersModule(), [0x33F1u]);
    }

    private sealed class D011MinduruvaModule : EncounterModule
    {
        private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
            new Vector2(68f, -124f),
            19.5f,
            0f,
            [
                ArenaCutout.Rect(new Vector2(68f, -104f), 8f, 1.25f),
                ArenaCutout.Rect(new Vector2(68f, -143.5f), 8f, 1.25f),
            ]);

        public D011MinduruvaModule()
            : base(DefaultArena)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D01TowerOfZot/D011Minduruva.cs
            ActivatePersistentComponent(new DhrupadComponent(this, 25244u, 25245u, 25246u, 25247u));
            // Explicit Lumina durations and SourceActor origins (all ta=false, r=0).
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25238u, HazardShape.Cone, 40.5f, 0.175f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25240u, HazardShape.Cone, 40.5f, 1.571f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25237u, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25239u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new MisdirectionComponent(this, 2652u));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Cleanse, ActionId = 0u, StatusId = 18u, Severity = 4, HintCode = "cleanse" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 25248u, StatusId = 0u, HeadmarkerId = 198u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }
    }

    private sealed class D012SanduruvaModule : EncounterModule
    {
        private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
            new Vector2(-258f, -25.95682f),
            19.5f,
            0f,
            [
                ArenaCutout.Rect(new Vector2(-258f, -46f), 8f, 1.25f),
                ArenaCutout.Rect(new Vector2(-258f, -6f), 8f, 1.25f),
            ]);

        public D012SanduruvaModule()
            : base(DefaultArena)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D01TowerOfZot/D012Sanduruva.cs
            ActivatePersistentComponent(new SphereShatterComponent(this, 25252u, 10.8f, 20f, 7f));
            // Explicit Lumina durations and SourceActor origins (ta=false, r=0).
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25256u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25251u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new MisdirectionComponent(this, 2652u));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 25257u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 25255u, StatusId = 0u, Severity = 3, HintCode = "manusya_stop" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 25253u, StatusId = 0u, Severity = 3, HintCode = "manusya_confuse" },
            ]));
        }
    }

    private sealed class D013MagusSistersModule : EncounterModule
    {
        private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
            new Vector2(-27.5f, -49.5f),
            19.59436f,
            0f,
            [ArenaCutout.Rect(new Vector2(-41.64214f, -35.35786f), 8f, 1.25f, -45f * (MathF.PI / 180f))]);

        public D013MagusSistersModule()
            : base(DefaultArena)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D01TowerOfZot/D013MagusSisters.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x33F1u], priority: 20, reasonCode: "focus_cinduruva"));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x33F3u], priority: 10, reasonCode: "focus_minduruva"));
            ActivatePersistentComponent(new DhrupadComponent(this, 25281u, 25282u, 25283u, 25284u));
            ActivatePersistentComponent(new SphereShatterComponent(this, 25279u, 7.3f, 7.3f, 0f));
            // Explicit Lumina durations and origins (ta=true -> CastLocation, ta=false/r=0 -> SourceActor).
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25268u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25267u, HazardShape.Rect, 44f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25266u, HazardShape.Cone, 40.5f, 0.175f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 25272u, 5f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25271u, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25270u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25269u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 25265u, 6f, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25264u, HazardShape.Rect, 44f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25263u, HazardShape.Donut, 40f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25275u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25278u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25286u, HazardShape.Cone, 40.5f, 0.175f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new MisdirectionComponent(this, 2652u));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 25259u, StatusId = 0u, Severity = 2, HintCode = "delta_attack_visual" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 25273u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Cleanse, ActionId = 0u, StatusId = 18u, Severity = 4, HintCode = "cleanse" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 25290u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 25280u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }
    }

    private sealed class DhrupadComponent(EncounterModule module, uint castId, uint hit1, uint hit2, uint hit3) : EncounterComponent(module)
    {
        private bool _active;
        private int _numCasts;
        private float _endSec;

        public override void Reset()
        {
            _active = false;
            _numCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(castId);
            if (hit1 != 0u) sink.RegisterOwnedActionId(hit1);
            if (hit2 != 0u) sink.RegisterOwnedActionId(hit2);
            if (hit3 != 0u) sink.RegisterOwnedActionId(hit3);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == castId)
            {
                _active = true;
                _numCasts = 0;
                _endSec = cast.EndSec > nowSec ? cast.EndSec + 4f : nowSec + 8f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_active && (cast.ActionId == hit1 || cast.ActionId == hit2 || cast.ActionId == hit3))
            {
                if (++_numCasts >= 3)
                {
                    _active = false;
                    _numCasts = 0;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.HealCheck,
                ActionOrStatusId = castId,
                TriggerAtSec = _endSec,
                Severity = 3,
                HintCode = "dhrupad_dots"
            });
        }
    }

    private sealed class SphereShatterComponent(EncounterModule module, uint actionId, float firstDelaySec, float repeatDelaySec, float riskyLeadSec) : EncounterComponent(module)
    {
        private struct SphereEntry
        {
            public Vector2 OriginXZ;
            public float EndSec;
        }

        private readonly SphereEntry[] _spheres = new SphereEntry[16];
        private int _count;
        private int _numCasts;

        public override void Reset()
        {
            _count = 0;
            _numCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(actionId);

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == 0x33F0u && _count < _spheres.Length)
            {
                _spheres[_count++] = new SphereEntry
                {
                    OriginXZ = actor.PosXZ,
                    EndSec = nowSec + (_numCasts == 0 ? firstDelaySec : repeatDelaySec)
                };
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == actionId)
            {
                _count = 0;
                _numCasts++;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var s = ref _spheres[i];
                if (riskyLeadSec > 0f && s.EndSec - riskyLeadSec >= world.NowSec)
                    continue;
                var start = MathF.Max(world.NowSec, s.EndSec - 0.35f);
                var spec = HazardSpec.Circle(s.OriginXZ, 15f, start, s.EndSec, id: actionId + (uint)i, actionId: actionId);
                sink.SubmitHazard(in spec);
            }
        }
    }
}
