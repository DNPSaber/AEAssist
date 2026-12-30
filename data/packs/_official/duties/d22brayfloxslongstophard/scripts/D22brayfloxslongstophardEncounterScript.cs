using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D22brayfloxslongstophard;

/// <summary>
/// Encounter script for Brayflox's Longstop (Hard) (Territory 362, CFC 20).
/// All 3 boss arenas verified against T362 planmap.lgb LVD_maprange_01;
/// SimpleAoe durations/origins verified against CN Lumina; cleaves scoped to boss OIDs.
/// Excludes all normal Brayflox's Longstop (d_s1d2_1041) IDs.
/// </summary>
public sealed class D22brayfloxslongstophardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d22brayfloxslongstophard";
    public const uint MapTerritoryId = 362u;

    private static readonly ArenaBoundsSpec Boss1Bounds = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([
        new Vector2[]
        {
            new(105f, -45f), new(118.5f, -45f), new(127.5f, -37f), new(130f, -26.5f),
            new(130f, -17f), new(122f, -8f), new(107.5f, -7.5f), new(100.5f, -15.5f),
            new(98f, -23.5f), new(99f, -35.5f)
        }
    ]));

    private static readonly ArenaBoundsSpec Boss2Bounds = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([
        new Vector2[]
        {
            new(-14f, -139.3f), new(-9.4f, -138.9f), new(-2.7f, -140.7f), new(3.4f, -144.2f),
            new(8.1f, -149.5f), new(12.5f, -160.3f), new(12.8f, -167.3f), new(10.1f, -171.5f),
            new(7.5f, -175f), new(5.3f, -178.5f), new(2.1f, -184.1f), new(-5.6f, -183f),
            new(-10f, -187.4f), new(-17.6f, -185.7f), new(-21.3f, -185.1f), new(-32.8f, -163.4f),
            new(-28.8f, -161f), new(-25.4f, -153.6f), new(-21.1f, -145.4f), new(-18.1f, -142f)
        }
    ]));

    private static readonly ArenaBoundsSpec Boss3Bounds = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([
        new Vector2[]
        {
            new(-28f, -218.8f), new(-20.8f, -221.5f), new(-16f, -225f), new(-9.8f, -232.1f),
            new(-9f, -235.3f), new(-9.9f, -241.9f), new(-12.7f, -249.8f), new(-18f, -254.4f),
            new(-28f, -257.6f), new(-35.1f, -256.6f), new(-40.1f, -254.3f), new(-46.4f, -245.6f),
            new(-47.4f, -242.2f), new(-46.2f, -230.4f), new(-39.8f, -222.9f), new(-37.2f, -221.1f)
        }
    ]));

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
            : base(Boss3Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D22BrayfloxsLongstopHard/D223GobmachineG6.cs
            b.BaseArena(Boss3Bounds);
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
            ActivatePersistentComponent(new CleaveComponent(this, 1931u, HazardShape.Cone, 12f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0xAECu], originAtTarget: false));
            ActivatePersistentComponent(new CleaveComponent(this, 1930u, HazardShape.Rect, 10f, 2.5f, activeOnlyDuringCast: false, enemyOids: [0xAECu], originAtTarget: false));
        }
    }

    private sealed class D221IlluminatiCommanderModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D221IlluminatiCommanderModule()
            : base(Boss1Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D22BrayfloxsLongstopHard/D221IlluminatiCommander.cs
            b.BaseArena(Boss1Bounds);
            b.Oid(0xAE7u, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 2182u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1923u, HazardShape.Rect, 50.5f, 1.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xAE8u], priority: 10));
        }
    }

    private sealed class D222MagitekVangobG3Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D222MagitekVangobG3Module()
            : base(Boss2Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D22BrayfloxsLongstopHard/D222MagitekVangobG3.cs
            b.BaseArena(Boss2Bounds);
            b.Oid(0xAE9u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 1924u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1921u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1940u, HazardShape.Rect, 33.5f, 2.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2f));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xAEAu], priority: 10));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 3f, actionId: 1918u, iconId: 1u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new CleaveComponent(this, 1939u, HazardShape.Rect, 9.5f, 2.5f, activeOnlyDuringCast: false, enemyOids: [0xAE9u], originAtTarget: false));
        }
    }
}
