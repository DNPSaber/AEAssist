using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A10trash1;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 92 for duty 'a10trash1' (Territory 174).
/// </summary>
public sealed class A10trash1EncounterScript : MultiBossEncounterScript
{
    public const string Key = "a10trash1";
    public const uint MapTerritoryId = 174u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A10trash1EncounterScript()
    {
        RegisterBoss(new A11BoneDragonModule(), [0x92Bu]);
        RegisterBoss(new A12ThanatosModule(), [0x92Eu]);
        RegisterBoss(new A13KingBehemothModule(), [0x932u]);
        RegisterBoss(new A14PhlegethonModule(), [0x938u]);
        RegisterBoss(new A12AtomosModule(), [0x963u]);
        RegisterBoss(new A14AllaganBombModule(), [0x967u]);
        RegisterBoss(new A10Trash1Module(), [0x95Eu]);
        RegisterBoss(new A10Trash2Module(), [0x960u]);
        RegisterBoss(new A10Trash3Module(), [0x962u]);
    }

    private sealed class A11BoneDragonModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A11BoneDragonModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-451.2f, 23.93f), 49.4f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Alliance/A11BoneDragon/A11BoneDragon.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-451.2f, 23.93f), 49.4f));
            b.Oid(0x92Bu, 10, isBoss: true);
            b.SimpleAoe(1828u, HazardShape.Cone, 7.8f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(750u, HazardShape.Cone, 105f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(749u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 970u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x92Du], priority: 10));
            ActivatePersistentComponent(new CleaveComponent(this, 735u, HazardShape.Cone, 13f, 1.0471976f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }

    private sealed class A12ThanatosModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A12ThanatosModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(470f, 280f), new Vector2(467.716f, 291.48f), new Vector2(461.213f, 301.213f), new Vector2(451.48f, 307.716f), new Vector2(440f, 310f), new Vector2(428.52f, 307.716f), new Vector2(418.787f, 301.213f), new Vector2(412.284f, 291.48f), new Vector2(410f, 280f), new Vector2(412.284f, 268.52f), new Vector2(418.787f, 258.787f), new Vector2(428.52f, 252.284f), new Vector2(440f, 250f), new Vector2(451.48f, 252.284f), new Vector2(461.213f, 258.787f), new Vector2(467.716f, 268.52f) }, new Vector2[] { new Vector2(455f, 273.5f), new Vector2(455f, 286.5f), new Vector2(485f, 286.5f), new Vector2(485f, 273.5f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Alliance/A12Thanatos/A12Thanatos.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(470f, 280f), new Vector2(467.716f, 291.48f), new Vector2(461.213f, 301.213f), new Vector2(451.48f, 307.716f), new Vector2(440f, 310f), new Vector2(428.52f, 307.716f), new Vector2(418.787f, 301.213f), new Vector2(412.284f, 291.48f), new Vector2(410f, 280f), new Vector2(412.284f, 268.52f), new Vector2(418.787f, 258.787f), new Vector2(428.52f, 252.284f), new Vector2(440f, 250f), new Vector2(451.48f, 252.284f), new Vector2(461.213f, 258.787f), new Vector2(467.716f, 268.52f) }, new Vector2[] { new Vector2(455f, 273.5f), new Vector2(455f, 286.5f), new Vector2(485f, 286.5f), new Vector2(485f, 273.5f) }])));
            b.Oid(0x92Eu, 10, isBoss: true);
            b.SimpleAoe(1833u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(762u, HazardShape.Cone, 11f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1759u, HazardShape.Circle, 6.8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1829u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(760u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 762u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x930u, 0x983u], priority: 10));
            ActivatePersistentComponent(new CleaveComponent(this, 489u, HazardShape.Cone, 8f, 1.0471976f, activeOnlyDuringCast: false, enemyOids: [0x930u], originAtTarget: false));
        }
    }

    private sealed class A13KingBehemothModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A13KingBehemothModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-110f, -380f), 35f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Alliance/A13KingBehemoth/A13KingBehemoth.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-110f, -380f), 35f));
            b.Oid(0x932u, 10, isBoss: true);
            b.SimpleAoe(1755u, HazardShape.Cone, 108.7f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1789u, HazardShape.Circle, 8.4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 1785u, HazardShape.Cone, 15f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x935u], originAtTarget: false));
            ActivatePersistentComponent(new CleaveComponent(this, 1753u, HazardShape.Cone, 18.7f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2444u, dropActionId: 1752u));
            ActivatePersistentComponent(new LineOfSightAoeComponent(this, 1756u, 60f, [0x936u], mode: LineOfSightMode.Radial));
        }
    }

    private sealed class A14PhlegethonModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A14PhlegethonModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-110f, 181.6f), 32.45f, 32.45f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Alliance/A14Phlegethon/A14Phlegethon.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-110f, 181.6f), 32.45f, 32.45f, 0f));
            b.Oid(0x938u, 10, isBoss: true);
            b.SimpleAoe(1738u, HazardShape.DonutSector, 12.5f, 7.5f, 1.571f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1739u, HazardShape.DonutSector, 17.5f, 12.5f, 1.571f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1737u, HazardShape.DonutSector, 7.5f, 2.2f, 1.571f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1736u, HazardShape.Cone, 80f, 0.454f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1780u, HazardShape.Cone, 15f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1744u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1743u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1742u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1741u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x984u, 0x93Au], priority: 10));
            ActivatePersistentComponent(new CleaveComponent(this, 1725u, HazardShape.Rect, 15f, 4f, activeOnlyDuringCast: false, originAtTarget: false));
            ActivatePersistentComponent(new CleaveComponent(this, 1785u, HazardShape.Cone, 15f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x984u], originAtTarget: false));
        }
    }

    private sealed class A12AtomosModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A12AtomosModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Alliance/A12Atomos/A12Atomos.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x963u, 10, isBoss: true);
            b.SimpleAoe(1844u, HazardShape.Cone, 13f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1790u, HazardShape.Cone, 11f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1833u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1829u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 1770u, HazardShape.Cone, 8f, 0.785f, activeOnlyDuringCast: false, enemyOids: [0x965u], originAtTarget: false));
            ActivatePersistentComponent(new CleaveComponent(this, 1791u, HazardShape.Cone, 11f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x964u], originAtTarget: false));
            ActivatePersistentComponent(new CleaveComponent(this, 1831u, HazardShape.Cone, 8f, 0.785f, activeOnlyDuringCast: false, enemyOids: [0x966u], originAtTarget: false));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x966u, 0x964u, 0x965u], priority: 10));
        }
    }

    private sealed class A14AllaganBombModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A14AllaganBombModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-110f, -165.6f), 33.2f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Alliance/A14AllaganBomb/A14AllaganBomb.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-110f, -165.6f), 33.2f));
            b.Oid(0x967u, 10, isBoss: true);
            b.SimpleAoe(1758u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1774u, HazardShape.Rect, 59.6f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 1775u, HazardShape.Cone, 12.6f, 1.0471976f, activeOnlyDuringCast: false, enemyOids: [0x96Au], originAtTarget: false));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x96Au, 0x968u, 0x969u], priority: 10));
        }
    }

    private sealed class A10Trash1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A10Trash1Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(-395f, 285f), 45f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Alliance/A10Trash/A10Trash1.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-395f, 285f), 45f));
            b.Oid(0x95Eu, 10, isBoss: true);
            b.SimpleAoe(1792u, HazardShape.Cone, 35f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1790u, HazardShape.Cone, 11f, 1.0471976f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 1791u, HazardShape.Cone, 11f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x95Eu], originAtTarget: false));
        }
    }

    private sealed class A10Trash2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A10Trash2Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(-450f, 285f), 40f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Alliance/A10Trash/A10Trash2.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-450f, 285f), 40f));
            b.Oid(0x960u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 1830u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 1770u, HazardShape.Cone, 8f, 0.785f, activeOnlyDuringCast: false, enemyOids: [0x960u], originAtTarget: false));
        }
    }

    private sealed class A10Trash3Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A10Trash3Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(-455f, 195f), 40f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Alliance/A10Trash/A10Trash3.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-455f, 195f), 40f));
            b.Oid(0x962u, 10, isBoss: true);
            b.SimpleAoe(1833u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1829u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1828u, HazardShape.Cone, 7.8f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 489u, HazardShape.Cone, 8f, 1.0471976f, activeOnlyDuringCast: false, enemyOids: [0x961u], originAtTarget: false));
        }
    }
}
