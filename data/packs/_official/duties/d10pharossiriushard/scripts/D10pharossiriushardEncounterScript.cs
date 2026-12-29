using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D10pharossiriushard;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 40 for duty 'd10pharossiriushard' (Territory 510).
/// </summary>
public sealed class D10pharossiriushardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d10pharossiriushard";
    public const uint MapTerritoryId = 510u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D10pharossiriushardEncounterScript()
    {
        RegisterBoss(new D101GhrahLuminaryModule(), [0x143Cu]);
        RegisterBoss(new D102BeGuModule(), [0x1441u]);
        RegisterBoss(new D103ProgenitrixModule(), [0x1447u]);
    }

    private sealed class D101GhrahLuminaryModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D101GhrahLuminaryModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 21.32f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D10PharosSiriusHard/D101GhrahLuminary.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 21.32f));
            b.Oid(0x143Cu, 10, isBoss: true);
            b.SimpleAoe(5310u, HazardShape.Rect, 7f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5309u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5312u, HazardShape.Cone, 7f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 3f, entityDataId: 2006551u, dropActionId: 0u));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x143Du, 0x143Eu], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x143Bu], priority: 10));
            ActivatePersistentComponent(new CleaveComponent(this, 5307u, HazardShape.Cone, 8.3f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }

    private sealed class D102BeGuModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D102BeGuModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(42f, -35.9f), new Vector2(48.9f, -37.1f), new Vector2(52.1f, -38.6f), new Vector2(55f, -40.6f), new Vector2(57.4f, -43f), new Vector2(59.5f, -45.9f), new Vector2(61f, -49.1f), new Vector2(61.8f, -52.5f), new Vector2(61.5f, -61.2f), new Vector2(59.5f, -66.1f), new Vector2(57.5f, -69f), new Vector2(55f, -71.5f), new Vector2(50.5f, -74.3f), new Vector2(47.2f, -75.5f), new Vector2(42f, -76.2f), new Vector2(38.5f, -75.9f), new Vector2(33.5f, -74.3f), new Vector2(29f, -71.4f), new Vector2(26.6f, -69f), new Vector2(24.6f, -66.1f), new Vector2(22.4f, -61.3f), new Vector2(22.3f, -52.5f), new Vector2(22.4f, -50.7f), new Vector2(24.6f, -46f), new Vector2(26.6f, -43.1f), new Vector2(29.1f, -40.6f), new Vector2(35.1f, -37.1f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D10PharosSiriusHard/D102BeGu.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(42f, -35.9f), new Vector2(48.9f, -37.1f), new Vector2(52.1f, -38.6f), new Vector2(55f, -40.6f), new Vector2(57.4f, -43f), new Vector2(59.5f, -45.9f), new Vector2(61f, -49.1f), new Vector2(61.8f, -52.5f), new Vector2(61.5f, -61.2f), new Vector2(59.5f, -66.1f), new Vector2(57.5f, -69f), new Vector2(55f, -71.5f), new Vector2(50.5f, -74.3f), new Vector2(47.2f, -75.5f), new Vector2(42f, -76.2f), new Vector2(38.5f, -75.9f), new Vector2(33.5f, -74.3f), new Vector2(29f, -71.4f), new Vector2(26.6f, -69f), new Vector2(24.6f, -66.1f), new Vector2(22.4f, -61.3f), new Vector2(22.3f, -52.5f), new Vector2(22.4f, -50.7f), new Vector2(24.6f, -46f), new Vector2(26.6f, -43.1f), new Vector2(29.1f, -40.6f), new Vector2(35.1f, -37.1f) }])));
            b.Oid(0x1441u, 10, isBoss: true);
            b.SimpleAoe(5314u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5320u, HazardShape.Circle, 7.5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5317u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 5318u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1443u], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1444u], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1445u], priority: 10));
            ActivatePersistentComponent(new CleaveComponent(this, 5319u, HazardShape.Rect, 6.5f, 2f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }

    private sealed class D103ProgenitrixModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D103ProgenitrixModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-95.4f, -272.3f), new Vector2(-89.8f, -272.2f), new Vector2(-88f, -272.7f), new Vector2(-84.7f, -274.4f), new Vector2(-81.7f, -276.7f), new Vector2(-79.3f, -279.5f), new Vector2(-77.4f, -282.6f), new Vector2(-76.1f, -286f), new Vector2(-75.4f, -291.3f), new Vector2(-76.7f, -298f), new Vector2(-78f, -301.1f), new Vector2(-81f, -305.1f), new Vector2(-83.4f, -307.2f), new Vector2(-87.6f, -309.7f), new Vector2(-90.7f, -310.7f), new Vector2(-95.4f, -311.3f), new Vector2(-100.1f, -310.7f), new Vector2(-103.2f, -309.7f), new Vector2(-107.4f, -307.3f), new Vector2(-109.8f, -305.1f), new Vector2(-112.8f, -301.1f), new Vector2(-114.2f, -298f), new Vector2(-115.4f, -291.2f), new Vector2(-114.7f, -286f), new Vector2(-113.4f, -282.6f), new Vector2(-111.5f, -279.5f), new Vector2(-109.1f, -276.7f), new Vector2(-106.1f, -274.4f), new Vector2(-102.8f, -272.7f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D10PharosSiriusHard/D103Progenitrix.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-95.4f, -272.3f), new Vector2(-89.8f, -272.2f), new Vector2(-88f, -272.7f), new Vector2(-84.7f, -274.4f), new Vector2(-81.7f, -276.7f), new Vector2(-79.3f, -279.5f), new Vector2(-77.4f, -282.6f), new Vector2(-76.1f, -286f), new Vector2(-75.4f, -291.3f), new Vector2(-76.7f, -298f), new Vector2(-78f, -301.1f), new Vector2(-81f, -305.1f), new Vector2(-83.4f, -307.2f), new Vector2(-87.6f, -309.7f), new Vector2(-90.7f, -310.7f), new Vector2(-95.4f, -311.3f), new Vector2(-100.1f, -310.7f), new Vector2(-103.2f, -309.7f), new Vector2(-107.4f, -307.3f), new Vector2(-109.8f, -305.1f), new Vector2(-112.8f, -301.1f), new Vector2(-114.2f, -298f), new Vector2(-115.4f, -291.2f), new Vector2(-114.7f, -286f), new Vector2(-113.4f, -282.6f), new Vector2(-111.5f, -279.5f), new Vector2(-109.1f, -276.7f), new Vector2(-106.1f, -274.4f), new Vector2(-102.8f, -272.7f) }])));
            b.Oid(0x1447u, 10, isBoss: true);
            b.SimpleAoe(5327u, HazardShape.Circle, 6.9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5323u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 5329u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 5326u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 5331u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x144Au, 0x14C9u], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x144Bu], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x144Cu], priority: 10));
            ActivatePersistentComponent(new CleaveComponent(this, 5322u, HazardShape.Cone, 11.75f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x1447u, 0x1448u], originAtTarget: false));
        }
    }
}
