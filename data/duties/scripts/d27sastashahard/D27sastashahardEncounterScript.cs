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
            : base(ArenaBoundsSpec.Circle(new Vector2(-321.75f, 311.5f), 30.75f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D27SastashaHard/D273Kraken.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-321.75f, 311.5f), 30.75f));
            b.Oid(0xCC0u, 10, isBoss: true);
            b.SimpleAoe(3076u, HazardShape.Rect, 27.2f, 4f, 0f, AoeOriginSource.SourceActor, isCharge: false);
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
            b.SimpleAoe(3064u, HazardShape.Cone, 14f, 1.047f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(3062u, HazardShape.Cone, 7f, 0.785f, 0f, AoeOriginSource.SourceActor, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xCBCu, 0xCBDu, 0xCBEu, 0xCBFu], priority: 10));
        }
    }
}
