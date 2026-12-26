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
            : base(ArenaBoundsSpec.Circle(new Vector2(219.75f, -11f), 21.25f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D23HullbreakerIsle/D231Sasquatch.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(219.75f, -11f), 21.25f));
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
            : base(ArenaBoundsSpec.Circle(new Vector2(-80.35f, -124f), 19.05f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D23HullbreakerIsle/D232Sjoorm.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-80.35f, -124f), 19.05f));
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
            b.SimpleAoe(2209u, HazardShape.Rect, 33.2f, 4f, 0f, AoeOriginSource.SourceActor, isCharge: false);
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
        }
    }
}
