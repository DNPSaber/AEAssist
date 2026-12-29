using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D22brayfloxslongstophard;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 20 for duty 'd22brayfloxslongstophard' (Territory 362).
/// </summary>
public sealed class D22brayfloxslongstophardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d22brayfloxslongstophard";
    public const uint MapTerritoryId = 362u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D22brayfloxslongstophardEncounterScript()
    {
        RegisterBoss(new D223GobmachineG6Module(), [0xAECu]);
        RegisterBoss(new D221IlluminatiCommanderModule(), [0xAE7u]);
        RegisterBoss(new D222MagitekVangobG3Module(), [0xAE9u]);
    }

    private sealed class D223GobmachineG6Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D223GobmachineG6Module()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-28f, -218.8f), new Vector2(-20.8f, -221.5f), new Vector2(-16f, -225f), new Vector2(-9.8f, -232.1f), new Vector2(-9f, -235.3f), new Vector2(-9.9f, -241.9f), new Vector2(-12.7f, -249.8f), new Vector2(-18f, -254.4f), new Vector2(-28f, -257.6f), new Vector2(-35.1f, -256.6f), new Vector2(-40.1f, -254.3f), new Vector2(-46.4f, -245.6f), new Vector2(-47.4f, -242.2f), new Vector2(-46.2f, -230.4f), new Vector2(-39.8f, -222.9f), new Vector2(-37.2f, -221.1f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D22BrayfloxsLongstopHard/D223GobmachineG6.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-28f, -218.8f), new Vector2(-20.8f, -221.5f), new Vector2(-16f, -225f), new Vector2(-9.8f, -232.1f), new Vector2(-9f, -235.3f), new Vector2(-9.9f, -241.9f), new Vector2(-12.7f, -249.8f), new Vector2(-18f, -254.4f), new Vector2(-28f, -257.6f), new Vector2(-35.1f, -256.6f), new Vector2(-40.1f, -254.3f), new Vector2(-46.4f, -245.6f), new Vector2(-47.4f, -242.2f), new Vector2(-46.2f, -230.4f), new Vector2(-39.8f, -222.9f), new Vector2(-37.2f, -221.1f) }])));
            b.Oid(0xAECu, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xAB4u, 0xAEDu], priority: 10));
            ActivatePersistentComponent(new CleaveComponent(this, 1931u, HazardShape.Cone, 12f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
            ActivatePersistentComponent(new CleaveComponent(this, 1930u, HazardShape.Rect, 10f, 2.5f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }

    private sealed class D221IlluminatiCommanderModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D221IlluminatiCommanderModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(105f, -45f), new Vector2(118.5f, -45f), new Vector2(127.5f, -37f), new Vector2(130f, -26.5f), new Vector2(130f, -17f), new Vector2(122f, -8f), new Vector2(107.5f, -7.5f), new Vector2(100.5f, -15.5f), new Vector2(98f, -23.5f), new Vector2(99f, -35.5f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D22BrayfloxsLongstopHard/D221IlluminatiCommander.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(105f, -45f), new Vector2(118.5f, -45f), new Vector2(127.5f, -37f), new Vector2(130f, -26.5f), new Vector2(130f, -17f), new Vector2(122f, -8f), new Vector2(107.5f, -7.5f), new Vector2(100.5f, -15.5f), new Vector2(98f, -23.5f), new Vector2(99f, -35.5f) }])));
            b.Oid(0xAE7u, 10, isBoss: true);
            b.SimpleAoe(2182u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1923u, HazardShape.Rect, 50.5f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xAE8u], priority: 10));
        }
    }

    private sealed class D222MagitekVangobG3Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D222MagitekVangobG3Module()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-14f, -139.3f), new Vector2(-9.4f, -138.9f), new Vector2(-2.7f, -140.7f), new Vector2(3.4f, -144.2f), new Vector2(8.1f, -149.5f), new Vector2(12.5f, -160.3f), new Vector2(12.8f, -167.3f), new Vector2(10.1f, -171.5f), new Vector2(7.5f, -175f), new Vector2(5.3f, -178.5f), new Vector2(2.1f, -184.1f), new Vector2(-5.6f, -183f), new Vector2(-10f, -187.4f), new Vector2(-17.6f, -185.7f), new Vector2(-21.3f, -185.1f), new Vector2(-32.8f, -163.4f), new Vector2(-28.8f, -161f), new Vector2(-25.4f, -153.6f), new Vector2(-21.1f, -145.4f), new Vector2(-18.1f, -142f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D22BrayfloxsLongstopHard/D222MagitekVangobG3.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-14f, -139.3f), new Vector2(-9.4f, -138.9f), new Vector2(-2.7f, -140.7f), new Vector2(3.4f, -144.2f), new Vector2(8.1f, -149.5f), new Vector2(12.5f, -160.3f), new Vector2(12.8f, -167.3f), new Vector2(10.1f, -171.5f), new Vector2(7.5f, -175f), new Vector2(5.3f, -178.5f), new Vector2(2.1f, -184.1f), new Vector2(-5.6f, -183f), new Vector2(-10f, -187.4f), new Vector2(-17.6f, -185.7f), new Vector2(-21.3f, -185.1f), new Vector2(-32.8f, -163.4f), new Vector2(-28.8f, -161f), new Vector2(-25.4f, -153.6f), new Vector2(-21.1f, -145.4f), new Vector2(-18.1f, -142f) }])));
            b.Oid(0xAE9u, 10, isBoss: true);
            b.SimpleAoe(1921u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1940u, HazardShape.Rect, 33.5f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 1924u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xAEAu], priority: 10));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 3f, actionId: 1918u, iconId: 1u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new CleaveComponent(this, 1939u, HazardShape.Rect, 9.5f, 2.5f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }
}
