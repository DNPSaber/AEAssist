using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestUgetsuSlayerOfAthousandSouls;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68106 for duty 'quest_ugetsu_slayer_of_athousand_souls' (Territory 0).
/// </summary>
public sealed class QuestUgetsuSlayerOfAthousandSoulsEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_ugetsu_slayer_of_athousand_souls";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestUgetsuSlayerOfAthousandSoulsEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(808.8f, 69.5f), 14f, 14f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Quest/Job/Samurai/TheBattleOnBekko.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(808.8f, 69.5f), 14f, 14f));
        b.Oid(0x1BF8u, 10, isBoss: true);
        b.SimpleAoe(8448u, HazardShape.DonutSector, 8.5f, 4.5f, 0.785f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8435u, HazardShape.Rect, 80.5f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8437u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9145u, HazardShape.Cone, 8.5f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8433u, HazardShape.Circle, 5.5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 8447u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SimpleAoeComponent(this, 8446u, HazardShape.Rect, 44f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 8));
        ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 2002601u, dropActionId: 0u));
    }
}
