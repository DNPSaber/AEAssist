using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestFordolaRemLupis2;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68086 for duty 'quest_fordola_rem_lupis_2' (Territory 0).
/// </summary>
public sealed class QuestFordolaRemLupis2EncounterScript : EcsEncounterModule
{
    public const string Key = "quest_fordola_rem_lupis_2";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestFordolaRemLupis2EncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 19.5f, 19.5f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Quest/MSQ/TheResonant.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 19.5f, 19.5f));
        b.Oid(0x1B7Du, 10, isBoss: true);
        b.SimpleAoe(9112u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9110u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9104u, HazardShape.Rect, 45.6f, 1f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
