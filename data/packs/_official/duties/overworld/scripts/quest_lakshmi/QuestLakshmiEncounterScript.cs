using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestLakshmi;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68508 for duty 'quest_lakshmi' (Territory 0).
/// </summary>
public sealed class QuestLakshmiEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_lakshmi";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestLakshmiEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(250f, -353f), 23f, 23f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Quest/MSQ/ReturnOfTheBull.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(250f, -353f), 23f, 23f));
        b.Oid(0x1FD2u, 10, isBoss: true);
        b.SimpleAoe(9875u, HazardShape.Cone, 43.5f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9872u, HazardShape.Cross, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 7f, 0f, actionId: 9874u, iconId: 109u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new StackWithCastComponent(this, 9877u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
    }
}
