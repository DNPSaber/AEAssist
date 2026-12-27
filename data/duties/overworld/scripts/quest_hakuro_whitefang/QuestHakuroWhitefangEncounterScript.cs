using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestHakuroWhitefang;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68088 for duty 'quest_hakuro_whitefang' (Territory 0).
/// </summary>
public sealed class QuestHakuroWhitefangEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_hakuro_whitefang";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestHakuroWhitefangEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(504f, -133f), 20f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Quest/MSQ/TheMeasureOfHisReach.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(504f, -133f), 20f));
        b.Oid(0x1C48u, 10, isBoss: true);
        b.SimpleAoe(8399u, HazardShape.DonutSector, 8f, 4f, 0.785f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8450u, HazardShape.Circle, 7.5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8398u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8397u, HazardShape.Rect, 44f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
