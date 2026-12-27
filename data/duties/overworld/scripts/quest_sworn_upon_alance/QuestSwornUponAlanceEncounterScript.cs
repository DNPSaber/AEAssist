using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestSwornUponAlance;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 67228 for duty 'quest_sworn_upon_alance' (Territory 0).
/// </summary>
public sealed class QuestSwornUponAlanceEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_sworn_upon_alance";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestSwornUponAlanceEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Quest/Job/Dragoon/SwornUponALance.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x10FEu, 10, isBoss: true);
        b.SimpleAoe(4272u, HazardShape.Rect, 20.4f, 5.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(738u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x10FCu, 0x10FDu], priority: 10));
    }
}
