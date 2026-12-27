using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestQuzalHuatotl;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 65983 for duty 'quest_quzal_huatotl' (Territory 0).
/// </summary>
public sealed class QuestQuzalHuatotlEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_quzal_huatotl";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestQuzalHuatotlEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Quest/Job/Archer/ToGuardAGuardian.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x39Cu, 10, isBoss: true);
        b.SimpleAoe(740u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Interrupt, actionId: 120u, statusId: 0u, severity: 4, hintCode: "interrupt");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x39Du, 0x39Eu], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3A0u], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x39Fu], priority: 10));
    }
}
