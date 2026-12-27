using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestFoolMeTwice;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 66540 for duty 'quest_fool_me_twice' (Territory 0).
/// </summary>
public sealed class QuestFoolMeTwiceEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_fool_me_twice";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestFoolMeTwiceEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Quest/MSQ/FoolMeTwice.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x7C4u, 10, isBoss: true);
        b.SimpleAoe(866u, HazardShape.Rect, 3.5f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1204u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x7C8u, 0x7C5u, 0x7C6u, 0x7C7u], priority: 10));
    }
}
