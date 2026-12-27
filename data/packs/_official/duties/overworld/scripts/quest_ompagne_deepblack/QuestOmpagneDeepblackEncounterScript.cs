using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestOmpagneDeepblack;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68453 for duty 'quest_ompagne_deepblack' (Territory 0).
/// </summary>
public sealed class QuestOmpagneDeepblackEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_ompagne_deepblack";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestOmpagneDeepblackEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-166.8f, 290f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Quest/Job/DarkKnight/TheOrphansAndTheBrokenBlade.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-166.8f, 290f), 20f));
        b.Oid(0x1C5Eu, 10, isBoss: true);
        b.SimpleAoe(8453u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8459u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1C60u], priority: 10));
    }
}
