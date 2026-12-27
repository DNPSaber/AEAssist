using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestMax;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68694 for duty 'quest_max' (Territory 0).
/// </summary>
public sealed class QuestMaxEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_max";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestMaxEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(295f, -22f), 25f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Global/Quest/FF15Collab/MA-x.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(295f, -22f), 25f));
        b.Oid(0x252Bu, 10, isBoss: true);
        b.SimpleAoe(14599u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(14600u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(14601u, HazardShape.Cone, 10f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
