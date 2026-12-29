using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D27sastashahard;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 28 for duty 'd27sastashahard' (Territory 387).
/// </summary>
public sealed class D27sastashahardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d27sastashahard";
    public const uint MapTerritoryId = 387u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D27sastashahardEncounterScript()
    {
        RegisterBoss(new D273KrakenModule(), [0xCC0u]);
        RegisterBoss(new D271KarlabosModule(), [0xCBAu]);
        RegisterBoss(new D272CaptainMadisonModule(), [0xCBBu]);
    }

    private sealed class D273KrakenModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D273KrakenModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-325.5f, 279f), new Vector2(-321f, 279f), new Vector2(-318.5f, 280f), new Vector2(-317f, 279f), new Vector2(-314f, 279f), new Vector2(-312f, 280.5f), new Vector2(-305.5f, 280.5f), new Vector2(-303.5f, 279f), new Vector2(-297f, 279f), new Vector2(-291.5f, 285f), new Vector2(-291.5f, 307f), new Vector2(-294.5f, 308f), new Vector2(-298f, 312f), new Vector2(-298f, 317f), new Vector2(-295.5f, 320.5f), new Vector2(-293f, 322f), new Vector2(-291f, 322f), new Vector2(-291f, 344f), new Vector2(-299f, 344f), new Vector2(-303f, 341.5f), new Vector2(-306.5f, 342f), new Vector2(-309.5f, 344f), new Vector2(-327.5f, 343.5f), new Vector2(-328f, 341f), new Vector2(-333f, 337f), new Vector2(-338.5f, 338f), new Vector2(-340f, 335.5f), new Vector2(-345f, 336f), new Vector2(-346f, 337f), new Vector2(-350.5f, 335.5f), new Vector2(-350.5f, 334f), new Vector2(-348f, 334f), new Vector2(-345f, 332.5f), new Vector2(-336f, 332.5f), new Vector2(-331.5f, 330f), new Vector2(-328.5f, 327f), new Vector2(-327f, 320f), new Vector2(-328.5f, 310.5f), new Vector2(-330.5f, 307.5f), new Vector2(-336f, 304f), new Vector2(-347f, 303.5f), new Vector2(-349.5f, 304f), new Vector2(-352f, 304f), new Vector2(-352.5f, 302f), new Vector2(-351.5f, 299.5f), new Vector2(-346.5f, 299.8f), new Vector2(-342f, 299.6f), new Vector2(-332.5f, 299.5f), new Vector2(-330.5f, 299f), new Vector2(-327.5f, 294.5f), new Vector2(-329f, 286.5f), new Vector2(-328f, 285.5f), new Vector2(-328.5f, 283.5f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D27SastashaHard/D273Kraken.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-325.5f, 279f), new Vector2(-321f, 279f), new Vector2(-318.5f, 280f), new Vector2(-317f, 279f), new Vector2(-314f, 279f), new Vector2(-312f, 280.5f), new Vector2(-305.5f, 280.5f), new Vector2(-303.5f, 279f), new Vector2(-297f, 279f), new Vector2(-291.5f, 285f), new Vector2(-291.5f, 307f), new Vector2(-294.5f, 308f), new Vector2(-298f, 312f), new Vector2(-298f, 317f), new Vector2(-295.5f, 320.5f), new Vector2(-293f, 322f), new Vector2(-291f, 322f), new Vector2(-291f, 344f), new Vector2(-299f, 344f), new Vector2(-303f, 341.5f), new Vector2(-306.5f, 342f), new Vector2(-309.5f, 344f), new Vector2(-327.5f, 343.5f), new Vector2(-328f, 341f), new Vector2(-333f, 337f), new Vector2(-338.5f, 338f), new Vector2(-340f, 335.5f), new Vector2(-345f, 336f), new Vector2(-346f, 337f), new Vector2(-350.5f, 335.5f), new Vector2(-350.5f, 334f), new Vector2(-348f, 334f), new Vector2(-345f, 332.5f), new Vector2(-336f, 332.5f), new Vector2(-331.5f, 330f), new Vector2(-328.5f, 327f), new Vector2(-327f, 320f), new Vector2(-328.5f, 310.5f), new Vector2(-330.5f, 307.5f), new Vector2(-336f, 304f), new Vector2(-347f, 303.5f), new Vector2(-349.5f, 304f), new Vector2(-352f, 304f), new Vector2(-352.5f, 302f), new Vector2(-351.5f, 299.5f), new Vector2(-346.5f, 299.8f), new Vector2(-342f, 299.6f), new Vector2(-332.5f, 299.5f), new Vector2(-330.5f, 299f), new Vector2(-327.5f, 294.5f), new Vector2(-329f, 286.5f), new Vector2(-328f, 285.5f), new Vector2(-328.5f, 283.5f) }])));
            b.Oid(0xCC0u, 10, isBoss: true);
            b.SimpleAoe(3070u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(3069u, HazardShape.Cone, 34f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xCC1u, 0xCC2u], priority: 10));
            ActivatePersistentComponent(new CleaveComponent(this, 3076u, HazardShape.Rect, 27.2f, 4f, activeOnlyDuringCast: false, enemyOids: [0xCC2u], originAtTarget: false));
        }
    }

    private sealed class D271KarlabosModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D271KarlabosModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(166f, -85f), 21f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D27SastashaHard/D271Karlabos.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(166f, -85f), 21f));
            b.Oid(0xCBAu, 10, isBoss: true);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 3055u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 3060u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Cleanse, actionId: 0u, statusId: 569u, severity: 4, hintCode: "cleanse");
        }
    }

    private sealed class D272CaptainMadisonModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D272CaptainMadisonModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-103f, 136f), 18f, 20f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D27SastashaHard/D272CaptainMadison.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-103f, 136f), 18f, 20f, 0f));
            b.Oid(0xCBBu, 10, isBoss: true);
            b.SimpleAoe(1099u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1299u, HazardShape.Rect, 30.5f, 1f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 971u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 3064u, HazardShape.Cone, 14f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
            ActivatePersistentComponent(new CleaveComponent(this, 3062u, HazardShape.Cone, 7f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xCBCu, 0xCBDu, 0xCBEu, 0xCBFu], priority: 10));
        }
    }
}
