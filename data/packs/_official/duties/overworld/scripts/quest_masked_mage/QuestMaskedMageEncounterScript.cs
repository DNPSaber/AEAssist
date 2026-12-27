using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestMaskedMage;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 65983 for duty 'quest_masked_mage' (Territory 0).
/// </summary>
public sealed class QuestMaskedMageEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_masked_mage";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestMaskedMageEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Quest/Job/Archer/ToGuardAGuardian.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x3A2u, 10, isBoss: true);
        b.SimpleAoe(147u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(146u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Interrupt, actionId: 147u, statusId: 0u, severity: 4, hintCode: "interrupt");
        b.CombatHint(CombatHintKind.Interrupt, actionId: 146u, statusId: 0u, severity: 4, hintCode: "interrupt");
        b.CombatHint(CombatHintKind.Interrupt, actionId: 142u, statusId: 0u, severity: 4, hintCode: "interrupt");
        b.CombatHint(CombatHintKind.Interrupt, actionId: 141u, statusId: 0u, severity: 4, hintCode: "interrupt");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3A1u], priority: 10));
    }
}
