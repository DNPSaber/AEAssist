using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D23hullbreakerisle;

/// <summary>
/// Encounter script for Hullbreaker Isle (Territory 361, CFC 23).
/// All 3 boss arenas verified against T361 planmap.lgb LVD_MapRange_01;
/// SimpleAoe durations and origins verified against CN Lumina.
/// Excludes all Hullbreaker Isle (Hard) (d14hullbreakerislehard) IDs.
/// </summary>
public sealed class D23hullbreakerisleEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d23hullbreakerisle";
    public const uint MapTerritoryId = 361u;

    private static readonly ArenaBoundsSpec Boss1Bounds = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([
        new Vector2[]
        {
            new(212.5f, -33.5f), new(230f, -33.5f), new(232f, -31f), new(236.5f, -29f),
            new(239.5f, -23.5f), new(241f, -17.5f), new(241f, -6.5f), new(239.5f, -0.5f),
            new(234.5f, 3f), new(229.5f, 11f), new(228f, 11.5f), new(215f, 11.5f),
            new(213.5f, 9.5f), new(208.5f, 7.5f), new(200.5f, 0f), new(198.5f, -8f),
            new(199.5f, -12f), new(198.5f, -16f), new(200.5f, -23.5f), new(206.5f, -27.5f),
            new(208f, -32.5f)
        }
    ]));

    private static readonly ArenaBoundsSpec Boss2Bounds = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([
        new Vector2[]
        {
            new(-79f, -104.4f), new(-73.8f, -105.2f), new(-66.7f, -109.8f), new(-61.9f, -116.5f),
            new(-61.3f, -121.4f), new(-61.5f, -129.2f), new(-64.4f, -133f), new(-67f, -138.7f),
            new(-71.1f, -141.4f), new(-75.7f, -143f), new(-84.1f, -143.6f), new(-87.1f, -141.8f),
            new(-90.3f, -140.6f), new(-94f, -137.1f), new(-97.2f, -133f), new(-99.3f, -128.1f),
            new(-99.4f, -119f), new(-98.6f, -115.3f), new(-93.6f, -109.9f), new(-87.7f, -105.9f)
        }
    ]));

    private static readonly ArenaBoundsSpec Boss3Bounds = ArenaBoundsSpec.Rect(new Vector2(-353f, 33f), 38f, 38f);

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
            : base(Boss1Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D23HullbreakerIsle/D231Sasquatch.cs
            b.BaseArena(Boss1Bounds);
            b.Oid(0xB98u, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 2206u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 50f, 3f, actionId: 2208u, iconId: 1u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xB99u], priority: 10));
        }
    }

    private sealed class D232SjoormModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D232SjoormModule()
            : base(Boss2Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D23HullbreakerIsle/D232Sjoorm.cs
            b.BaseArena(Boss2Bounds);
            b.Oid(0xBB2u, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 2230u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 2228u, HazardShape.Rect, 43f, 2f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2f));
        }
    }

    private sealed class D233KrakenModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D233KrakenModule()
            : base(Boss3Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D23HullbreakerIsle/D233Kraken.cs
            b.BaseArena(Boss3Bounds);
            b.Oid(0xB9Au, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 2218u, HazardShape.Cone, 20.5f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 2210u, HazardShape.Cone, 20.5f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 2212u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 24f, 0f, actionId: 0u, iconId: 7u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xB9Bu, 0xB9Cu], priority: 10));
            ActivatePersistentComponent(new CleaveComponent(this, 2209u, HazardShape.Rect, 33.2f, 4f, activeOnlyDuringCast: false, enemyOids: [0xB9Cu], originAtTarget: false));
        }
    }
}
