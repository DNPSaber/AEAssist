using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestParleyInTheSagolii;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 66595 for duty 'quest_parley_in_the_sagolii' (Territory 0).
/// </summary>
public sealed class QuestParleyInTheSagoliiEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_parley_in_the_sagolii";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestParleyInTheSagoliiEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Quest/Job/Paladin/ParleyInTheSagolii.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x67Fu, 10, isBoss: true);
        b.SimpleAoe(1099u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1098u, HazardShape.Rect, 3.5f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Interrupt, actionId: 1056u, statusId: 0u, severity: 4, hintCode: "interrupt");
    }
}
