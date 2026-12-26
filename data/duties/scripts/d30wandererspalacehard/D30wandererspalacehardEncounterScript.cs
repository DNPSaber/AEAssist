using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D30wandererspalacehard;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 30 for duty 'd30wandererspalacehard' (Territory 188).
/// </summary>
public sealed class D30wandererspalacehardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d30wandererspalacehard";
    public const uint MapTerritoryId = 188u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D30wandererspalacehardEncounterScript()
    {
        RegisterBoss(new D301FrumiousKoheelJaModule(), [0xDCAu]);
        RegisterBoss(new D302SlithyZoloolJaModule(), [0xDCCu]);
        RegisterBoss(new D303ManxomeMolaaJaJaModule(), [0xDCEu]);
    }

    private sealed class D301FrumiousKoheelJaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D301FrumiousKoheelJaModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(125f, 107.75f), 19f, 19f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D30WanderersPalaceHard/D301FrumiousKoheelJa.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(125f, 107.75f), 19f, 19f));
            b.Oid(0xDCAu, 10, isBoss: true);
            b.SimpleAoe(3214u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(3211u, HazardShape.Cone, 8.6f, 0.785f, 0f, AoeOriginSource.SourceActor, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xDCBu], priority: 10));
        }
    }

    private sealed class D302SlithyZoloolJaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D302SlithyZoloolJaModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(43f, -232f), 19f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D30WanderersPalaceHard/D302SlithyZoloolJa.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(43f, -232f), 19f));
            b.Oid(0xDCCu, 10, isBoss: true);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 3217u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }
    }

    private sealed class D303ManxomeMolaaJaJaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D303ManxomeMolaaJaJaModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(72.75f, -438.5f), 31.25f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D30WanderersPalaceHard/D303ManxomeMolaaJaJa.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(72.75f, -438.5f), 31.25f));
            b.Oid(0xDCEu, 10, isBoss: true);
            b.SimpleAoe(3229u, HazardShape.Cone, 42.2f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(3228u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xDD0u, 0xDCFu, 0xDD1u], priority: 10));
            ActivatePersistentComponent(new Gaze(this, 3230u, invertLookAt: false));
        }
    }
}
