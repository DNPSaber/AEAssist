using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestVengeanceOfTheViper;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 70389 for duty 'quest_vengeance_of_the_viper' (Territory 0).
/// </summary>
public sealed class QuestVengeanceOfTheViperEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_vengeance_of_the_viper";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestVengeanceOfTheViperEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-402f, 738f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Quest/Job/Viper/VengeanceOfTheViper.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-402f, 738f), 19.5f));
        b.Oid(0x42A7u, 10, isBoss: true);
        b.SimpleAoe(38715u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(38717u, HazardShape.Donut, 60f, 12f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(38732u, HazardShape.Cone, 60f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(38714u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(38735u, HazardShape.Circle, 25f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(38745u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(38721u, HazardShape.Cone, 40f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39552u, HazardShape.Cone, 40f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 38733u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithCastComponent(this, 38736u, 7f, isDonutStack: false, donutInnerRadiusYalms: 0f));
    }
}
