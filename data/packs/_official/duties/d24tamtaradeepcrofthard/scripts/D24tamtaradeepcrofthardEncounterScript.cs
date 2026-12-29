using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D24tamtaradeepcrofthard;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 24 for duty 'd24tamtaradeepcrofthard' (Territory 373).
/// </summary>
public sealed class D24tamtaradeepcrofthardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d24tamtaradeepcrofthard";
    public const uint MapTerritoryId = 373u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D24tamtaradeepcrofthardEncounterScript()
    {
        RegisterBoss(new D241LiavinneModule(), [0xBEAu]);
        RegisterBoss(new D242SpareBodyModule(), [0xBEDu]);
        RegisterBoss(new D243AvereBravearmModule(), [0xBF3u]);
    }

    private sealed class D241LiavinneModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D241LiavinneModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(30.4f, 117.9f), new Vector2(60.6f, 93.26f), new Vector2(36.02f, 63.06f), new Vector2(26.79f, 70.54f), new Vector2(27.51f, 71.43f), new Vector2(15.51f, 81.24f), new Vector2(14.78f, 80.35f), new Vector2(5.77f, 87.67f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D24TamTaraDeepcroftHard/D241Liavinne.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(30.4f, 117.9f), new Vector2(60.6f, 93.26f), new Vector2(36.02f, 63.06f), new Vector2(26.79f, 70.54f), new Vector2(27.51f, 71.43f), new Vector2(15.51f, 81.24f), new Vector2(14.78f, 80.35f), new Vector2(5.77f, 87.67f) }])));
            b.Oid(0xBEAu, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 2393u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 2389u, HazardShape.Cone, 8.5f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }

    private sealed class D242SpareBodyModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D242SpareBodyModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(88.1f, -41.2f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D24TamTaraDeepcroftHard/D242SpareBody.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(88.1f, -41.2f), 19.5f));
            b.Oid(0xBEDu, 10, isBoss: true);
            b.SimpleAoe(2397u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 2398u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 2004541u, dropActionId: 0u));
            ActivatePersistentComponent(new CleaveComponent(this, 2396u, HazardShape.Cone, 9.5f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }

    private sealed class D243AvereBravearmModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D243AvereBravearmModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-50.95f, -12.13f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D24TamTaraDeepcroftHard/D243AvereBravearm.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-50.95f, -12.13f), 19.5f));
            b.Oid(0xBF3u, 10, isBoss: true);
            b.SimpleAoe(2407u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2406u, HazardShape.Rect, 57.3f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 2402u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xBF0u], priority: 10));
            ActivatePersistentComponent(new VoidzoneComponent(this, 5.5f, entityDataId: 2004542u, dropActionId: 0u));
            ActivatePersistentComponent(new CleaveComponent(this, 2403u, HazardShape.Cone, 7.8f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }
}
