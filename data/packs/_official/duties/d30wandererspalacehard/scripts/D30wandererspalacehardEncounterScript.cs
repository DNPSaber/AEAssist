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
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xDCBu], priority: 10));
            ActivatePersistentComponent(new CleaveComponent(this, 3211u, HazardShape.Cone, 8.6f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }

    private sealed class D302SlithyZoloolJaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D302SlithyZoloolJaModule()
            : base(ArenaBoundsSpec.ConvexPolygon([new Vector2(29.5f, -252f), new Vector2(56.5f, -252f), new Vector2(62f, -247f), new Vector2(62f, -216.5f), new Vector2(57.5f, -212f), new Vector2(28f, -212f), new Vector2(24f, -216.5f), new Vector2(24f, -247.5f)]))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D30WanderersPalaceHard/D302SlithyZoloolJa.cs
            b.BaseArena(ArenaBoundsSpec.ConvexPolygon([new Vector2(29.5f, -252f), new Vector2(56.5f, -252f), new Vector2(62f, -247f), new Vector2(62f, -216.5f), new Vector2(57.5f, -212f), new Vector2(28f, -212f), new Vector2(24f, -216.5f), new Vector2(24f, -247.5f)]));
            b.Oid(0xDCCu, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 3219u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 3217u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }
    }

    private sealed class D303ManxomeMolaaJaJaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D303ManxomeMolaaJaJaModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(64f, -465f), new Vector2(82f, -465f), new Vector2(92f, -460f), new Vector2(98.5f, -453.5f), new Vector2(104f, -439f), new Vector2(103.5f, -427.5f), new Vector2(98.5f, -417f), new Vector2(93f, -412f), new Vector2(53f, -412f), new Vector2(47.5f, -417f), new Vector2(41.5f, -435f), new Vector2(47.5f, -453.5f), new Vector2(54f, -460f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D30WanderersPalaceHard/D303ManxomeMolaaJaJa.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(64f, -465f), new Vector2(82f, -465f), new Vector2(92f, -460f), new Vector2(98.5f, -453.5f), new Vector2(104f, -439f), new Vector2(103.5f, -427.5f), new Vector2(98.5f, -417f), new Vector2(93f, -412f), new Vector2(53f, -412f), new Vector2(47.5f, -417f), new Vector2(41.5f, -435f), new Vector2(47.5f, -453.5f), new Vector2(54f, -460f) }])));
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
