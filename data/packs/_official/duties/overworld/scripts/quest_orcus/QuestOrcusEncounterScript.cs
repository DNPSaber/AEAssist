using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestOrcus;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 69614 for duty 'quest_orcus' (Territory 0).
/// </summary>
public sealed class QuestOrcusEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_orcus";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestOrcusEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-69.569f, -388f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Quest/Job/Reaper/TheKillingArt.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-69.569f, -388f), 19.5f));
        b.Oid(0x3664u, 10, isBoss: true);
        b.SimpleAoe(27605u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27599u, HazardShape.Cross, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27591u, HazardShape.Rect, 50f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2004541u, dropActionId: 27593u));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3666u, 0x3667u], priority: 10));
        ActivatePersistentComponent(new CleaveComponent(this, 27597u, HazardShape.Circle, 5f, 0f, originAtTarget: false));
        ActivatePersistentComponent(new CleaveComponent(this, 27595u, HazardShape.Circle, 5f, 0f, originAtTarget: false));
    }
}
