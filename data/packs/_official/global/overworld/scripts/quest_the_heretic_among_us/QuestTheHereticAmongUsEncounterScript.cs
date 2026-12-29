using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestTheHereticAmongUs;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 66477 for duty 'quest_the_heretic_among_us' (Territory 0).
/// </summary>
public sealed class QuestTheHereticAmongUsEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_the_heretic_among_us";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestTheHereticAmongUsEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Quest/MSQ/TheHereticAmongUs.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x6D2u, 10, isBoss: true);
        b.SimpleAoe(499u, HazardShape.Cone, 8.2f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(497u, HazardShape.Circle, 5.2f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(738u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x6D3u, 0x6D4u, 0x6D5u], priority: 10));
    }
}
