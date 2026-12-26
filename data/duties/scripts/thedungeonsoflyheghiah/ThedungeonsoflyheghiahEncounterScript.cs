using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Thedungeonsoflyheghiah;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 688 for duty 'thedungeonsoflyheghiah' (Territory 879).
/// </summary>
public sealed class ThedungeonsoflyheghiahEncounterScript : MultiBossEncounterScript
{
    public const string Key = "thedungeonsoflyheghiah";
    public const uint MapTerritoryId = 879u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public ThedungeonsoflyheghiahEncounterScript()
    {
        RegisterBoss(new AlichinoModule(), [0x2BA7u]);
        RegisterBoss(new GoliathModule(), [0x2BA5u]);
    }

    private sealed class AlichinoModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public AlichinoModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, -390f), 19.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/TreasureHunt/TheDungeonsOfLyheGhiah/Alichino.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, -390f), 19.5f));
            b.Oid(0x2BA7u, 10, isBoss: true);
            b.SimpleAoe(6449u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6448u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6451u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6450u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6452u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(17853u, HazardShape.Cone, 15f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(17852u, HazardShape.Rect, 15.23f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(17854u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(17886u, HazardShape.Cone, 19.9f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(17881u, HazardShape.Cone, 43.3f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(17883u, HazardShape.Donut, 10f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(17887u, HazardShape.Donut, 10f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(17885u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 17880u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 17882u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }
    }

    private sealed class GoliathModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public GoliathModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, -390f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/TreasureHunt/TheDungeonsOfLyheGhiah/Goliath.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, -390f), 19.5f));
            b.Oid(0x2BA5u, 10, isBoss: true);
            b.SimpleAoe(6449u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6448u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6451u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6450u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6452u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(17853u, HazardShape.Cone, 15f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(17852u, HazardShape.Rect, 15.23f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(17854u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(17878u, HazardShape.Rect, 102.1f, 3.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(17879u, HazardShape.Cross, 100f, 3.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(17874u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 17873u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 17876u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new StackWithCastComponent(this, 17877u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 2005400u, dropActionId: 0u));
        }
    }
}
