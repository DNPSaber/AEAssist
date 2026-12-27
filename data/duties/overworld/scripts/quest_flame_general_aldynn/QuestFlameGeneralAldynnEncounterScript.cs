using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestFlameGeneralAldynn;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 67775 for duty 'quest_flame_general_aldynn' (Territory 0).
/// </summary>
public sealed class QuestFlameGeneralAldynnEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_flame_general_aldynn";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestFlameGeneralAldynnEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-35.75f, -205.5f), 15f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Quest/MSQ/ASpectacleForTheAges.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-35.75f, -205.5f), 15f));
        b.Oid(0x154Eu, 10, isBoss: true);
        b.SimpleAoe(5765u, HazardShape.DonutSector, 7f, 2f, 1.571f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(5763u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1552u], priority: 10));
        ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 0u, dropActionId: 0u));
    }
}
