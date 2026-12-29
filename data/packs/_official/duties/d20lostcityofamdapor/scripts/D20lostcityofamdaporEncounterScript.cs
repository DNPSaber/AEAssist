using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D20lostcityofamdapor;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 22 for duty 'd20lostcityofamdapor' (Territory 363).
/// </summary>
public sealed class D20lostcityofamdaporEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d20lostcityofamdapor";
    public const uint MapTerritoryId = 363u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D20lostcityofamdaporEncounterScript()
    {
        RegisterBoss(new D201DecayingGourmandModule(), [0xA80u]);
        RegisterBoss(new D202AriochModule(), [0xA8Du]);
        RegisterBoss(new D203DiabolosModule(), [0xA7Cu]);
    }

    private sealed class D201DecayingGourmandModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D201DecayingGourmandModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, -18f), 24f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D20LostCityOfAmdapor/D201DecayingGourmand.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, -18f), 24f));
            b.Oid(0xA80u, 10, isBoss: true);
            b.SimpleAoe(1848u, HazardShape.Rect, 5.85f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(941u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Cleanse, actionId: 0u, statusId: 275u, severity: 4, hintCode: "cleanse");
            b.CombatHint(CombatHintKind.Cleanse, actionId: 0u, statusId: 19u, severity: 4, hintCode: "cleanse");
        }
    }

    private sealed class D202AriochModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D202AriochModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-18f, 72f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D20LostCityOfAmdapor/D202Arioch.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-18f, 72f), 20f));
            b.Oid(0xA8Du, 10, isBoss: true);
            b.SimpleAoe(1904u, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1903u, HazardShape.Cone, 16f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1898u, HazardShape.Cone, 11f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 1902u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 1900u, HazardShape.Cone, 16f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }

    private sealed class D203DiabolosModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D203DiabolosModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 22.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D20LostCityOfAmdapor/D203Diabolos.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 22.5f));
            b.Oid(0xA7Cu, 10, isBoss: true);
            b.SimpleAoe(1895u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1894u, HazardShape.Donut, 20f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 1893u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 1884u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 1884u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 1883u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 2699u, dropActionId: 0u));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 8f, 0f, actionId: 1890u, iconId: 1u, tetherId: 0u, isTankBuster: false, centerAtTarget: true));
            ActivatePersistentComponent(new CleaveComponent(this, 1882u, HazardShape.Cone, 10.5f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }
}
