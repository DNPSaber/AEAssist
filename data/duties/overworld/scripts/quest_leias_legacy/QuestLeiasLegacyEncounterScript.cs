using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestLeiasLegacy;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 65697 for duty 'quest_leias_legacy' (Territory 0).
/// </summary>
public sealed class QuestLeiasLegacyEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_leias_legacy";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestLeiasLegacyEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Quest/Job/Archer/LeiasLegacy.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x98u, 10, isBoss: true);
        b.CombatHint(CombatHintKind.Interrupt, actionId: 120u, statusId: 0u, severity: 4, hintCode: "interrupt");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x99u], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x9Au], priority: 10));
    }
}
