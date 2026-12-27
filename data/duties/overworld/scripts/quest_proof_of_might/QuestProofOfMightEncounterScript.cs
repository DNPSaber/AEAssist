using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestProofOfMight;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 65975 for duty 'quest_proof_of_might' (Territory 0).
/// </summary>
public sealed class QuestProofOfMightEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_proof_of_might";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestProofOfMightEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Quest/Job/Lancer/ProofOfMight.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x223u, 10, isBoss: true);
        b.SimpleAoe(1316u, HazardShape.Circle, 6.5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(866u, HazardShape.Rect, 3.5f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Interrupt, actionId: 147u, statusId: 0u, severity: 4, hintCode: "interrupt");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x5FBu, 0x5FCu], priority: 10));
    }
}
