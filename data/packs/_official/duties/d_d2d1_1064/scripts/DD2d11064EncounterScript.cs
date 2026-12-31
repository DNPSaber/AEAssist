using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.DD2d11064;

/// <summary>
/// Generated from BossModReborn CFC 37 for duty 'd_d2d1_1064' (Territory 1064).
/// </summary>
public sealed class DD2d11064EncounterScript : MultiBossEncounterScript
{
    public const string Key = "d_d2d1_1064";
    public const uint MapTerritoryId = 1064u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public DD2d11064EncounterScript()
    {
        RegisterBoss(new D021RaskovnikModule(), [0xE8Fu]);
        RegisterBoss(new D022MyathModule(), [0xE91u]);
        RegisterBoss(new D023TiomanModule(), [0xE96u]);
    }

    private sealed class D021RaskovnikModule : EncounterModule
    {
        public D021RaskovnikModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-126.73f, 169.6f), 24.47f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D02SohmAl/D021Raskovnik.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x13C2u], priority: 20, reasonCode: "dravanian_hornet"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5010u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 48.68f, 0.393f, actionId: 5009u, iconId: 46u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3799u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new CleaveComponent(this, 3793u, HazardShape.Cone, 11.68f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0xE8Fu]));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3797u, HazardShape.Rect, 48.68f, 6f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 3798u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class D022MyathModule : EncounterModule
    {
        public D022MyathModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(158.44f, -94.26f), 32.06f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D02SohmAl/D022Myath.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xE92u], priority: 20, reasonCode: "chyme_of_the_mountain"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3804u, HazardShape.Cone, 64.9f, 0.524f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            var stack = new StackWithCastComponent(this, 3809u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 5f);
            ActivatePersistentComponent(new ThirdLegForwardCleaveComponent(this, stack));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 3808u, 6f, defaultDurationSec: 5f));
            ActivatePersistentComponent(stack);
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 3810u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 4995u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Suppresses Third Leg Forward cleave emission while Mad Dash stack is active.</summary>
        private sealed class ThirdLegForwardCleaveComponent(EncounterModule module, StackWithCastComponent stack) : EncounterComponent(module)
        {
            private readonly CleaveComponent _inner = new(module, 4994u, HazardShape.Cone, 10.9f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0xE91u]);
            public override void Reset() => _inner.Reset();
            public override void RegisterOwnedIds(IMechanicSink sink) => _inner.RegisterOwnedIds(sink);
            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastStarted(in caster, in cast, nowSec);
            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastFinished(in caster, in cast, nowSec);
            public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastCancelled(in caster, in cast, nowSec);
            public override void OnActorDeath(in EncounterActor actor, float nowSec) => _inner.OnActorDeath(in actor, nowSec);
            public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => _inner.OnActorDestroyed(in actor, nowSec);
            public override void Update(in EncounterWorldView world) => _inner.Update(in world);
            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!stack.IsStackActive)
                    _inner.Emit(in world, sink);
            }
        }
    }

    private sealed class D023TiomanModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(-104f, -395f);

        public D023TiomanModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenter, 27.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D02SohmAl/D023Tioman.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x10B4u, 0x10B5u], priority: 20, reasonCode: "tioman_wing"));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 3817u, iconId: 10u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new BaitToEdgeComponent(this, ArenaCenter, 10u, 3817u, 0u, 27f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3818u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3816u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3819u, HazardShape.Rect, 50.5f, 2f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3813u, HazardShape.Circle, 2f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2f));
            ActivatePersistentComponent(new CleaveComponent(this, 3811u, HazardShape.Cone, 31.84f, 0.785f, activeOnlyDuringCast: false, enemyOids: [0xE96u]));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 20f, 0f, actionId: 4999u, iconId: 7u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new BaitToEdgeComponent(this, ArenaCenter, 7u, 0u, 4999u, 27f));
            ActivatePersistentComponent(new MeteorImpactComponent(this));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 3812u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Encourages icon-targeted player to bait marker outside inner 27y circle.</summary>
        private sealed class BaitToEdgeComponent(EncounterModule module, Vector2 center, uint iconId, uint clearEventCastId, uint clearCastStartId, float innerRadius) : EncounterComponent(module)
        {
            private ulong _targetId;
            private float _endSec;

            public override void Reset() => _targetId = 0UL;
            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedHeadmarkerId(iconId);

            public override void OnEventIcon(in EncounterActor actor, uint evIconId, ulong targetEntityId, float nowSec)
            {
                if (evIconId == iconId && targetEntityId != 0UL)
                {
                    _targetId = targetEntityId;
                    _endSec = nowSec + 8.1f;
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (clearCastStartId != 0u && cast.ActionId == clearCastStartId)
                    _targetId = 0UL;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (clearEventCastId != 0u && cast.ActionId == clearEventCastId)
                    _targetId = 0UL;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_targetId != 0UL && world.NowSec > _endSec + 0.5f)
                    _targetId = 0UL;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_targetId == 0UL || _targetId != world.Player.EntityId)
                    return;
                sink.SubmitHazard(HazardSpec.Circle(center, innerRadius, world.NowSec, _endSec, id: 50000u + iconId, dangerWeight: 2f));
            }
        }

        /// <summary>Tracks MeteorImpact (20y circle) from visual cast 4999 until impact event 4997.</summary>
        private sealed class MeteorImpactComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint VisualActionId = 4999u;
            private const uint ImpactActionId = 4997u;
            private readonly Vector2[] _positions = new Vector2[4];
            private readonly float[] _ends = new float[4];
            private int _count;

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(VisualActionId);
                sink.RegisterOwnedActionId(ImpactActionId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != VisualActionId || _count >= _positions.Length)
                    return;
                _positions[_count] = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _ends[_count] = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3.5f) + 1.5f;
                _count++;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == ImpactActionId)
                    _count = 0;
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _ends[i] + 0.5f)
                    {
                        _count--;
                        _positions[i] = _positions[_count];
                        _ends[i] = _ends[_count];
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    var endSec = _ends[i];
                    if (endSec <= world.NowSec)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(_positions[i], 20f, MathF.Max(world.NowSec, endSec - 0.35f), endSec, id: ImpactActionId + (uint)i, actionId: ImpactActionId));
                }
            }
        }
    }
}
