using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D14hullbreakerislehard;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 172 for duty 'd14hullbreakerislehard' (Territory 557).
/// </summary>
public sealed class D14hullbreakerislehardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d14hullbreakerislehard";
    public const uint MapTerritoryId = 557u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D14hullbreakerislehardEncounterScript()
    {
        RegisterBoss(new D141SanguineSirensModule(), [0x1638u]);
        RegisterBoss(new D142YmirModule(), [0x1643u]);
        RegisterBoss(new D143SlafyrsynModule(), [0x1646u]);
    }

    private sealed class D141SanguineSirensModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D141SanguineSirensModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(220f, 10.8f), new Vector2(230.2f, 10.8f), new Vector2(232.4f, 6.7f), new Vector2(236.6f, 3f), new Vector2(240.4f, -1.5f), new Vector2(242f, -9.1f), new Vector2(241.8f, -16.8f), new Vector2(239.6f, -24.7f), new Vector2(237.5f, -28.5f), new Vector2(232.1f, -31.9f), new Vector2(229.2f, -36.1f), new Vector2(224.9f, -39.1f), new Vector2(220f, -38.6f), new Vector2(217.6f, -38.3f), new Vector2(215.1f, -38.6f), new Vector2(212.8f, -37.7f), new Vector2(210.7f, -36.5f), new Vector2(207.3f, -32.9f), new Vector2(206.9f, -29.7f), new Vector2(205.7f, -28f), new Vector2(200.7f, -24.5f), new Vector2(199.7f, -22.7f), new Vector2(198.4f, -16.8f), new Vector2(197.4f, -15f), new Vector2(197.4f, -9f), new Vector2(198.4f, -7.2f), new Vector2(200.3f, 0.3f), new Vector2(207.2f, 7.2f), new Vector2(214.2f, 10.8f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D14HullbreakerIsleHard/D141SanguineSirens.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(220f, 10.8f), new Vector2(230.2f, 10.8f), new Vector2(232.4f, 6.7f), new Vector2(236.6f, 3f), new Vector2(240.4f, -1.5f), new Vector2(242f, -9.1f), new Vector2(241.8f, -16.8f), new Vector2(239.6f, -24.7f), new Vector2(237.5f, -28.5f), new Vector2(232.1f, -31.9f), new Vector2(229.2f, -36.1f), new Vector2(224.9f, -39.1f), new Vector2(220f, -38.6f), new Vector2(217.6f, -38.3f), new Vector2(215.1f, -38.6f), new Vector2(212.8f, -37.7f), new Vector2(210.7f, -36.5f), new Vector2(207.3f, -32.9f), new Vector2(206.9f, -29.7f), new Vector2(205.7f, -28f), new Vector2(200.7f, -24.5f), new Vector2(199.7f, -22.7f), new Vector2(198.4f, -16.8f), new Vector2(197.4f, -15f), new Vector2(197.4f, -9f), new Vector2(198.4f, -7.2f), new Vector2(200.3f, 0.3f), new Vector2(207.2f, 7.2f), new Vector2(214.2f, 10.8f) }])));
            b.Oid(0x1638u, 10, isBoss: true);
            b.SimpleAoe(1003u, HazardShape.Circle, 5.55f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6109u, HazardShape.Cone, 6.55f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6112u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6110u, HazardShape.Rect, 40.55f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1641u], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1639u, 0x163Bu, 0x163Eu], priority: 10));
        }
    }

    private sealed class D142YmirModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D142YmirModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-80f, -104.1f), new Vector2(-76.4f, -103.7f), new Vector2(-72.8f, -104.3f), new Vector2(-71.2f, -105.1f), new Vector2(-67.2f, -108.7f), new Vector2(-66.2f, -110.2f), new Vector2(-65.8f, -112.1f), new Vector2(-63.4f, -114.4f), new Vector2(-61.6f, -117.3f), new Vector2(-62.1f, -119.2f), new Vector2(-61.4f, -120.7f), new Vector2(-61.4f, -129f), new Vector2(-61.6f, -130.7f), new Vector2(-64f, -133.2f), new Vector2(-66f, -138f), new Vector2(-69.9f, -141.5f), new Vector2(-76.5f, -143.6f), new Vector2(-80f, -143.3f), new Vector2(-83.2f, -142.3f), new Vector2(-90f, -141.3f), new Vector2(-93f, -139.5f), new Vector2(-94.1f, -138.1f), new Vector2(-97.1f, -135.9f), new Vector2(-99.7f, -133.2f), new Vector2(-98.8f, -130.8f), new Vector2(-99.5f, -114.9f), new Vector2(-98.2f, -113.5f), new Vector2(-96.1f, -112.7f), new Vector2(-94.2f, -109.8f), new Vector2(-88.7f, -105.3f), new Vector2(-87f, -104.8f), new Vector2(-85.1f, -104.9f), new Vector2(-81.8f, -103.9f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D14HullbreakerIsleHard/D142Ymir.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-80f, -104.1f), new Vector2(-76.4f, -103.7f), new Vector2(-72.8f, -104.3f), new Vector2(-71.2f, -105.1f), new Vector2(-67.2f, -108.7f), new Vector2(-66.2f, -110.2f), new Vector2(-65.8f, -112.1f), new Vector2(-63.4f, -114.4f), new Vector2(-61.6f, -117.3f), new Vector2(-62.1f, -119.2f), new Vector2(-61.4f, -120.7f), new Vector2(-61.4f, -129f), new Vector2(-61.6f, -130.7f), new Vector2(-64f, -133.2f), new Vector2(-66f, -138f), new Vector2(-69.9f, -141.5f), new Vector2(-76.5f, -143.6f), new Vector2(-80f, -143.3f), new Vector2(-83.2f, -142.3f), new Vector2(-90f, -141.3f), new Vector2(-93f, -139.5f), new Vector2(-94.1f, -138.1f), new Vector2(-97.1f, -135.9f), new Vector2(-99.7f, -133.2f), new Vector2(-98.8f, -130.8f), new Vector2(-99.5f, -114.9f), new Vector2(-98.2f, -113.5f), new Vector2(-96.1f, -112.7f), new Vector2(-94.2f, -109.8f), new Vector2(-88.7f, -105.3f), new Vector2(-87f, -104.8f), new Vector2(-85.1f, -104.9f), new Vector2(-81.8f, -103.9f) }])));
            b.Oid(0x1643u, 10, isBoss: true);
            b.SimpleAoe(6116u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 6119u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 6124u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new ThinIceComponent(this, 911u, slideDistanceYalms: 10f, stopAtWall: true, createForbiddenZones: true));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 67u, 6f, durationSec: 5.4f, clearActionId: 6121u));
            ActivatePersistentComponent(new TetherComponent(this, 50u, TetherMechanicKind.Chains, distanceYalms: 20f));
            ActivatePersistentComponent(new CleaveComponent(this, 6123u, HazardShape.Cone, 9f, 0.785f, activeOnlyDuringCast: false, enemyOids: [0x1643u, 0x1644u], originAtTarget: false));
        }
    }

    private sealed class D143SlafyrsynModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D143SlafyrsynModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-354f, 76.5f), new Vector2(-350.4f, 76.2f), new Vector2(-346.9f, 75.4f), new Vector2(-343.7f, 73.9f), new Vector2(-340.7f, 71.8f), new Vector2(-338.2f, 69.2f), new Vector2(-335.4f, 64.7f), new Vector2(-334.2f, 61.3f), new Vector2(-333.6f, 57.8f), new Vector2(-333.7f, 54.2f), new Vector2(-334.5f, 50.8f), new Vector2(-336.6f, 46f), new Vector2(-338.7f, 43.2f), new Vector2(-340f, 42f), new Vector2(-348.9f, 37.1f), new Vector2(-354f, 36.6f), new Vector2(-360.6f, 37.9f), new Vector2(-363.7f, 39.3f), new Vector2(-367.6f, 42.4f), new Vector2(-371.6f, 47.8f), new Vector2(-372.7f, 51f), new Vector2(-373.5f, 56f), new Vector2(-373.3f, 59.4f), new Vector2(-372.5f, 61f), new Vector2(-365.6f, 72.5f), new Vector2(-362.6f, 74.4f), new Vector2(-359.3f, 75.6f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D14HullbreakerIsleHard/D143Slafyrsyn.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-354f, 76.5f), new Vector2(-350.4f, 76.2f), new Vector2(-346.9f, 75.4f), new Vector2(-343.7f, 73.9f), new Vector2(-340.7f, 71.8f), new Vector2(-338.2f, 69.2f), new Vector2(-335.4f, 64.7f), new Vector2(-334.2f, 61.3f), new Vector2(-333.6f, 57.8f), new Vector2(-333.7f, 54.2f), new Vector2(-334.5f, 50.8f), new Vector2(-336.6f, 46f), new Vector2(-338.7f, 43.2f), new Vector2(-340f, 42f), new Vector2(-348.9f, 37.1f), new Vector2(-354f, 36.6f), new Vector2(-360.6f, 37.9f), new Vector2(-363.7f, 39.3f), new Vector2(-367.6f, 42.4f), new Vector2(-371.6f, 47.8f), new Vector2(-372.7f, 51f), new Vector2(-373.5f, 56f), new Vector2(-373.3f, 59.4f), new Vector2(-372.5f, 61f), new Vector2(-365.6f, 72.5f), new Vector2(-362.6f, 74.4f), new Vector2(-359.3f, 75.6f) }])));
            b.Oid(0x1646u, 10, isBoss: true);
            b.SimpleAoe(6135u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6132u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Cleanse, actionId: 0u, statusId: 1107u, severity: 4, hintCode: "cleanse");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 6137u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 6135u, iconId: 1u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new CleaveComponent(this, 6133u, HazardShape.Cone, 8.6f, 0.785f, activeOnlyDuringCast: false, enemyOids: [0x1647u], originAtTarget: false));
            ActivatePersistentComponent(new CleaveComponent(this, 6129u, HazardShape.Cone, 20.6f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }
}
