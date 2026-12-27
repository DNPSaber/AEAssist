using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestMagnaiTheOlder;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68683 for duty 'quest_magnai_the_older' (Territory 0).
/// </summary>
public sealed class QuestMagnaiTheOlderEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_magnai_the_older";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestMagnaiTheOlderEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-186.572f, 550.737f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Quest/MSQ/TheWillOfTheMoon.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-186.572f, 550.737f), 19.5f));
        b.Oid(0x24A1u, 10, isBoss: true);
        b.SimpleAoe(13518u, HazardShape.Cone, 34f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(13236u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(13244u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x2532u, 0x249Fu], priority: 10));
    }
}
