using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D25stonevigilhard;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 25 for duty 'd25stonevigilhard' (Territory 365).
/// </summary>
public sealed class D25stonevigilhardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d25stonevigilhard";
    public const uint MapTerritoryId = 365u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D25stonevigilhardEncounterScript()
    {
        RegisterBoss(new D253GiruveganausModule(), [0xBBFu]);
        RegisterBoss(new D252CucaFeraModule(), [0xBB8u]);
        RegisterBoss(new D251GorynichModule(), [0xBB6u]);
    }

    private sealed class D253GiruveganausModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D253GiruveganausModule()
            : base(ArenaBoundsSpec.ConvexPolygon([new Vector2(-144f, -79f), new Vector2(-112f, -79f), new Vector2(-105f, -72f), new Vector2(-105f, -39.5f), new Vector2(-112f, -32.5f), new Vector2(-144f, -32.5f), new Vector2(-151f, -40f), new Vector2(-151f, -72f)]))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D25StoneVigilHard/D253Giruveganaus.cs
            b.BaseArena(ArenaBoundsSpec.ConvexPolygon([new Vector2(-144f, -79f), new Vector2(-112f, -79f), new Vector2(-105f, -72f), new Vector2(-105f, -39.5f), new Vector2(-112f, -32.5f), new Vector2(-144f, -32.5f), new Vector2(-151f, -40f), new Vector2(-151f, -72f)]));
            b.Oid(0xBBFu, 10, isBoss: true);
            b.SimpleAoe(2314u, HazardShape.Rect, 20f, 4f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(2313u, HazardShape.Cone, 15.4f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2311u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2310u, HazardShape.Cone, 8.4f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 2315u, statusId: 0u, severity: 3, hintCode: "mitigation");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 2312u, HazardShape.Cone, 11.4f, 0.785f, activeOnlyDuringCast: false, enemyOids: [0xBBFu, 0xBC0u], originAtTarget: false));
        }
    }

    private sealed class D252CucaFeraModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D252CucaFeraModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0.15f, -248.25f), 22.5f, 22.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D25StoneVigilHard/D252CucaFera.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0.15f, -248.25f), 22.5f, 22.5f));
            b.Oid(0xBB8u, 10, isBoss: true);
            b.SimpleAoe(2306u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2305u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 2300u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 2299u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xBB9u, 0xBBAu], priority: 10));
        }
    }

    private sealed class D251GorynichModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D251GorynichModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-86.5f, -11.5f), new Vector2(-44.5f, -11.5f), new Vector2(-44.5f, 14.5f), new Vector2(-37.5f, 16.5f), new Vector2(-37.5f, 29f), new Vector2(-41.5f, 34f), new Vector2(-80f, 34.5f), new Vector2(-83f, 33.5f), new Vector2(-86.5f, 28.5f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D25StoneVigilHard/D251Gorynich.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-86.5f, -11.5f), new Vector2(-44.5f, -11.5f), new Vector2(-44.5f, 14.5f), new Vector2(-37.5f, 16.5f), new Vector2(-37.5f, 29f), new Vector2(-41.5f, 34f), new Vector2(-80f, 34.5f), new Vector2(-83f, 33.5f), new Vector2(-86.5f, 28.5f) }])));
            b.Oid(0xBB6u, 10, isBoss: true);
            b.SimpleAoe(2297u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2295u, HazardShape.Cone, 45.3f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2294u, HazardShape.Cone, 11.3f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 2293u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xBB7u], priority: 10));
        }
    }
}
