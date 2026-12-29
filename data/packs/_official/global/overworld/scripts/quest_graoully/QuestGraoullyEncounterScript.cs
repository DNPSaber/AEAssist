using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestGraoully;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 67231 for duty 'quest_graoully' (Territory 0).
/// </summary>
public sealed class QuestGraoullyEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_graoully";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestGraoullyEncounterScript()
        : base(ArenaBoundsSpec.ConvexPolygon([new Vector2(-483.91f, -299.22f), new Vector2(-519.7f, -272.85f), new Vector2(-546.66f, -309.5f), new Vector2(-510.38f, -336.53f)]))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Quest/Job/Dragoon/DragoonsFate.cs
        b.BaseArena(ArenaBoundsSpec.ConvexPolygon([new Vector2(-483.91f, -299.22f), new Vector2(-519.7f, -272.85f), new Vector2(-546.66f, -309.5f), new Vector2(-510.38f, -336.53f)]));
        b.Oid(0x10B9u, 10, isBoss: true);
        b.SimpleAoe(4261u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(4260u, HazardShape.Rect, 55f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(4259u, HazardShape.Rect, 82.5f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(3095u, HazardShape.Circle, 6.5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
