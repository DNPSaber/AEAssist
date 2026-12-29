using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestEverlivingBibliotaph;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68121 for duty 'quest_everliving_bibliotaph' (Territory 0).
/// </summary>
public sealed class QuestEverlivingBibliotaphEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_everliving_bibliotaph";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestEverlivingBibliotaphEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(377.4f, -59.7f), 25f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Quest/Job/RedMage/Nightkin.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(377.4f, -59.7f), 25f));
        b.Oid(0x1B99u, 10, isBoss: true);
        b.SimpleAoe(8218u, HazardShape.Donut, 25f, 11.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8219u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 7075u, dropActionId: 0u));
    }
}
