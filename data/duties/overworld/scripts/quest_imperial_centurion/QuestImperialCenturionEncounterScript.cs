using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestImperialCenturion;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68560 for duty 'quest_imperial_centurion' (Territory 0).
/// </summary>
public sealed class QuestImperialCenturionEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_imperial_centurion";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestImperialCenturionEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Quest/MSQ/HopeOnTheWaves.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x21B1u, 10, isBoss: true);
        b.SimpleAoe(10823u, HazardShape.Rect, 75f, 1f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(10930u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9425u, HazardShape.Rect, 42f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(10893u, HazardShape.Circle, 11.75f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(10929u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9428u, HazardShape.Circle, 10.24f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 10928u, statusId: 0u, severity: 3, hintCode: "mitigation");
    }
}
