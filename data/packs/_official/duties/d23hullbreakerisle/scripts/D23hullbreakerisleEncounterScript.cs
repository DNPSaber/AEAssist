using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D23hullbreakerisle;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 23 for duty 'd23hullbreakerisle' (Territory 361).
/// </summary>
public sealed class D23hullbreakerisleEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d23hullbreakerisle";
    public const uint MapTerritoryId = 361u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D23hullbreakerisleEncounterScript()
    {
        RegisterBoss(new D231SasquatchModule(), [0xB98u]);
        RegisterBoss(new D232SjoormModule(), [0xBB2u]);
        RegisterBoss(new D233KrakenModule(), [0xB9Au]);
    }

    private sealed class D231SasquatchModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D231SasquatchModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(212.5f, -33.5f), new Vector2(230f, -33.5f), new Vector2(232f, -31f), new Vector2(236.5f, -29f), new Vector2(239.5f, -23.5f), new Vector2(241f, -17.5f), new Vector2(241f, -6.5f), new Vector2(239.5f, -0.5f), new Vector2(234.5f, 3f), new Vector2(229.5f, 11f), new Vector2(228f, 11.5f), new Vector2(215f, 11.5f), new Vector2(213.5f, 9.5f), new Vector2(208.5f, 7.5f), new Vector2(200.5f, 0f), new Vector2(198.5f, -8f), new Vector2(199.5f, -12f), new Vector2(198.5f, -16f), new Vector2(200.5f, -23.5f), new Vector2(206.5f, -27.5f), new Vector2(208f, -32.5f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D23HullbreakerIsle/D231Sasquatch.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(212.5f, -33.5f), new Vector2(230f, -33.5f), new Vector2(232f, -31f), new Vector2(236.5f, -29f), new Vector2(239.5f, -23.5f), new Vector2(241f, -17.5f), new Vector2(241f, -6.5f), new Vector2(239.5f, -0.5f), new Vector2(234.5f, 3f), new Vector2(229.5f, 11f), new Vector2(228f, 11.5f), new Vector2(215f, 11.5f), new Vector2(213.5f, 9.5f), new Vector2(208.5f, 7.5f), new Vector2(200.5f, 0f), new Vector2(198.5f, -8f), new Vector2(199.5f, -12f), new Vector2(198.5f, -16f), new Vector2(200.5f, -23.5f), new Vector2(206.5f, -27.5f), new Vector2(208f, -32.5f) }])));
            b.Oid(0xB98u, 10, isBoss: true);
            b.SimpleAoe(2206u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 50f, 3f, actionId: 2208u, iconId: 1u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xB99u], priority: 10));
        }
    }

    private sealed class D232SjoormModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D232SjoormModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-79f, -104.4f), new Vector2(-73.8f, -105.2f), new Vector2(-66.7f, -109.8f), new Vector2(-61.9f, -116.5f), new Vector2(-61.3f, -121.4f), new Vector2(-61.5f, -129.2f), new Vector2(-64.4f, -133f), new Vector2(-67f, -138.7f), new Vector2(-71.1f, -141.4f), new Vector2(-75.7f, -143f), new Vector2(-84.1f, -143.6f), new Vector2(-87.1f, -141.8f), new Vector2(-90.3f, -140.6f), new Vector2(-94f, -137.1f), new Vector2(-97.2f, -133f), new Vector2(-99.3f, -128.1f), new Vector2(-99.4f, -119f), new Vector2(-98.6f, -115.3f), new Vector2(-93.6f, -109.9f), new Vector2(-87.7f, -105.9f) }])))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D23HullbreakerIsle/D232Sjoorm.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-79f, -104.4f), new Vector2(-73.8f, -105.2f), new Vector2(-66.7f, -109.8f), new Vector2(-61.9f, -116.5f), new Vector2(-61.3f, -121.4f), new Vector2(-61.5f, -129.2f), new Vector2(-64.4f, -133f), new Vector2(-67f, -138.7f), new Vector2(-71.1f, -141.4f), new Vector2(-75.7f, -143f), new Vector2(-84.1f, -143.6f), new Vector2(-87.1f, -141.8f), new Vector2(-90.3f, -140.6f), new Vector2(-94f, -137.1f), new Vector2(-97.2f, -133f), new Vector2(-99.3f, -128.1f), new Vector2(-99.4f, -119f), new Vector2(-98.6f, -115.3f), new Vector2(-93.6f, -109.9f), new Vector2(-87.7f, -105.9f) }])));
            b.Oid(0xBB2u, 10, isBoss: true);
            b.SimpleAoe(2230u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2228u, HazardShape.Rect, 43f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class D233KrakenModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D233KrakenModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-353f, 33f), 38f, 38f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D23HullbreakerIsle/D233Kraken.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-353f, 33f), 38f, 38f));
            b.Oid(0xB9Au, 10, isBoss: true);
            b.SimpleAoe(2218u, HazardShape.Cone, 20.5f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2210u, HazardShape.Cone, 20.5f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2212u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 24f, 0f, actionId: 0u, iconId: 7u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xB9Bu, 0xB9Cu], priority: 10));
            ActivatePersistentComponent(new CleaveComponent(this, 2209u, HazardShape.Rect, 33.2f, 4f, activeOnlyDuringCast: false, enemyOids: [0xB9Cu], originAtTarget: false));
        }
    }
}
