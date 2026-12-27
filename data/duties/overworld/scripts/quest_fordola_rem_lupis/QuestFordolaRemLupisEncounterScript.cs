using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestFordolaRemLupis;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68064 for duty 'quest_fordola_rem_lupis' (Territory 0).
/// </summary>
public sealed class QuestFordolaRemLupisEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_fordola_rem_lupis";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestFordolaRemLupisEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-195.25f, 147.5f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Quest/MSQ/RhalgrsBeacon.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-195.25f, 147.5f), 20f));
        b.Oid(0x1A88u, 10, isBoss: true);
        b.SimpleAoe(8340u, HazardShape.Cone, 18.6f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2008281u, dropActionId: 8346u));
    }
}
