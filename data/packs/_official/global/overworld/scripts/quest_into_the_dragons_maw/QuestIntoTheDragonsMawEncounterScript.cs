using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestIntoTheDragonsMaw;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 66608 for duty 'quest_into_the_dragons_maw' (Territory 0).
/// </summary>
public sealed class QuestIntoTheDragonsMawEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_into_the_dragons_maw";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestIntoTheDragonsMawEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Quest/Job/Dragoon/IntoTheDragonsMaw.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x637u, 10, isBoss: true);
        b.SimpleAoe(1318u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1064u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(866u, HazardShape.Rect, 3.55f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x638u], priority: 10));
    }
}
