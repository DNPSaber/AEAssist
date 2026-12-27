using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestSerGrinnaux;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 67133 for duty 'quest_ser_grinnaux' (Territory 0).
/// </summary>
public sealed class QuestSerGrinnauxEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_ser_grinnaux";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestSerGrinnauxEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Quest/MSQ/DivineIntervention.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x1010u, 10, isBoss: true);
        b.SimpleAoe(866u, HazardShape.Rect, 3.5f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1135u, HazardShape.Rect, 30.5f, 1f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1316u, HazardShape.Circle, 6.5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(720u, HazardShape.Cone, 6.5f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1003u, HazardShape.Circle, 5.5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(3993u, HazardShape.Rect, 20f, 2f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 3992u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }
}
