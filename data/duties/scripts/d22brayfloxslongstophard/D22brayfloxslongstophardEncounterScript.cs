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
            : base(ArenaBoundsSpec.Circle(new Vector2(-28.2f, -238.2f), 19.2f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D22BrayfloxsLongstopHard/D223GobmachineG6.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-28.2f, -238.2f), 19.2f));
            b.Oid(0xAECu, 10, isBoss: true);
            b.SimpleAoe(1931u, HazardShape.Cone, 12f, 1.047f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(1930u, HazardShape.Rect, 10f, 2.5f, 0f, AoeOriginSource.SourceActor, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xAB4u, 0xAEDu], priority: 10));
        }
    }

    private sealed class D221IlluminatiCommanderModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D221IlluminatiCommanderModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(114f, -26.25f), 16f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D22BrayfloxsLongstopHard/D221IlluminatiCommander.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(114f, -26.25f), 16f));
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
            : base(ArenaBoundsSpec.Circle(new Vector2(-10f, -163.15f), 22.8f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D22BrayfloxsLongstopHard/D222MagitekVangobG3.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-10f, -163.15f), 22.8f));
            b.Oid(0xAE9u, 10, isBoss: true);
            b.SimpleAoe(1921u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1939u, HazardShape.Rect, 9.5f, 2.5f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(1940u, HazardShape.Rect, 33.5f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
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
        }
    }
}
