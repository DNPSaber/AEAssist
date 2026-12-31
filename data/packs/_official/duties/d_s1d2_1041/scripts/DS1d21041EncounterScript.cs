using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.DS1d21041;

/// <summary>
/// Encounter script for reworked Brayflox's Longstop ('d_s1d2_1041', Territory 1041 / CFC 8, Duty Support).
/// Verified against CN Lumina, T1041 planmap.lgb, and read-only flow.json;
/// strictly isolated from d22brayfloxslongstophard (Territory 362 / CFC 20).
/// </summary>
public sealed class DS1d21041EncounterScript : MultiBossEncounterScript
{
    public const string Key = "d_s1d2_1041";
    public const uint MapTerritoryId = 1041u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public DS1d21041EncounterScript()
    {
        RegisterBoss(new D074AiatarModule(), [0x38C5u]);
        RegisterBoss(new D071GreatYellowPelicanModule(), [0x1A7u]);
        RegisterBoss(new D072InfernoDrakeModule(), [0x3DEu]);
        RegisterBoss(new D120HellbenderModule(), [0x1ABu]);
    }

    private sealed class D074AiatarModule : EncounterModule
    {
        // Verified against flow.json boss_4 (primaryBossDataId=14533 / 0x38C5u, c=(-25.73, -236.45), r=18.5) and planmap.lgb MR 4126394.
        public D074AiatarModule()
            : base(ArenaBoundsSpec.CustomMultiDiff(
                new Vector2(-26f, -236f),
                19.5f,
                0f,
                [ArenaCutout.Rect(new Vector2(-46.75f, -236f), 2f, 20f)]))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D07Brayflox/D074Aiatar.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28660u, HazardShape.Rect, 30f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            // 28658u: Lumina cast=9.0s, ta=false (fixes default 4.0s truncation).
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28658u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 9.0f));
            // 28657u: Lumina cast=5.0s, ta=false (fixes default 4.0s truncation).
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28657u, HazardShape.Circle, 2f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 28659u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }
    }

    private sealed class D071GreatYellowPelicanModule : EncounterModule
    {
        // Verified against flow.json boss_1 (primaryBossDataId=423 / 0x1A7u, c=(113.18, -13.86), r=17) and planmap.lgb MR 4121909.
        public D071GreatYellowPelicanModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(113.89f, -14.455f), 17.44f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D07Brayflox/D071GreatYellowPelican.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1A9u], priority: 30, reasonCode: "violet_back"));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1AAu], priority: 20, reasonCode: "sable_back"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 505u, HazardShape.Cone, 7.2f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 508u, HazardShape.Cone, 7.2f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 506u, HazardShape.Cone, 9.2f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
        }
    }

    private sealed class D072InfernoDrakeModule : EncounterModule
    {
        // Verified against flow.json boss_2 (primaryBossDataId=990 / 0x3DEu, c=(-5.27, -83.25), r=19) and planmap.lgb MR 4125941.
        public D072InfernoDrakeModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-7.15f, -86.065f), 20.82f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D07Brayflox/D072InfernoDrake.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3DFu], priority: 20, reasonCode: "templest_biast"));
            // 985u: Lumina cast=0.5s, ta=false (fixes 8x default 4.0s inflation).
            ActivatePersistentComponent(new SimpleAoeComponent(this, 985u, HazardShape.Cone, 8.2f, 0.785f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 0.5f));
            // Restrict 984u cleave to Inferno Drake (0x3DEu) so Tempest Biast (0x3DFu) never emits an 8.6y cone.
            ActivatePersistentComponent(new CleaveComponent(this, 984u, HazardShape.Cone, 8.6f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x3DEu], originAtTarget: false));
        }
    }

    private sealed class D120HellbenderModule : EncounterModule
    {
        // Verified against flow.json boss_3 (primaryBossDataId=427 / 0x1ABu, c=(-111.82, -31.36), r=18.8) and planmap.lgb MR 4126016.
        public D120HellbenderModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-111.88f, -33.945f), 22.37f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D07Brayflox/D073Hellbender.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x428u], priority: 20, reasonCode: "queer_bubble"));
            ActivatePersistentComponent(new PlayerBoundHintComponent(this));
            ActivatePersistentComponent(new AiatarTouchdownComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29618u, HazardShape.Rect, 30f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 448u, HazardShape.Cone, 8f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 982u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.5f));
            // Restrict 980u (Bogball, CT=2, range=25, er=6) target-centered cleave to Hellbender (0x1ABu) so Queer Bubble (0x428u) never emits a 6y circle.
            ActivatePersistentComponent(new CleaveComponent(this, 980u, HazardShape.Circle, 6f, 0f, activeOnlyDuringCast: false, enemyOids: [0x1ABu], originAtTarget: true));
        }

        /// <summary>Emits a hint when a player is bound (status 280) and needs Queer Bubble destroyed.</summary>
        private sealed class PlayerBoundHintComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint BindStatusId = 280u;
            private ulong _boundTargetId;

            public override void Reset() => _boundTargetId = 0UL;

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId == BindStatusId && actor.IsPlayer)
                    _boundTargetId = actor.EntityId;
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId == BindStatusId && actor.EntityId == _boundTargetId)
                    _boundTargetId = 0UL;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_boundTargetId == 0UL)
                    return;
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Cleanse,
                    TargetEntityId = _boundTargetId,
                    ActionOrStatusId = BindStatusId,
                    TriggerAtSec = world.NowSec + 1f,
                    Severity = 3,
                    HintCode = "free_bound_player"
                });
            }
        }

        /// <summary>Tracks Aiatar's instant Touchdown (10y circle) shortly after spawn.</summary>
        private sealed class AiatarTouchdownComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint AiatarDataId = 0x1ADu;
            private const uint TouchdownActionId = 564u;
            private bool _active;
            private Vector2 _posXZ;
            private float _endSec;

            public override void Reset() => _active = false;
            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(TouchdownActionId);

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != AiatarDataId)
                    return;
                _active = true;
                _posXZ = actor.PosXZ;
                _endSec = nowSec + 0.9f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == TouchdownActionId)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.25f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var endSec = _endSec;
                if (_active && endSec > world.NowSec)
                    sink.SubmitHazard(HazardSpec.Circle(_posXZ, 10f, MathF.Max(world.NowSec, endSec - 0.35f), endSec, id: TouchdownActionId, actionId: TouchdownActionId));
            }
        }
    }
}
