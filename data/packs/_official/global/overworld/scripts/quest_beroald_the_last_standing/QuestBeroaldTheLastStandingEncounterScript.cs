using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestBeroaldTheLastStanding;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68096 for duty 'quest_beroald_the_last_standing' (Territory 0).
/// </summary>
public sealed class QuestBeroaldTheLastStandingEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_beroald_the_last_standing";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestBeroaldTheLastStandingEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(-88f, 0.75f), 16f, 9.5f, 0f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Quest/Job/Samurai/MasterMusosai.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-88f, 0.75f), 16f, 9.5f, 0f));
        b.Oid(0x1EACu, 10, isBoss: true);
        b.SimpleAoe(720u, HazardShape.Cone, 6.5f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9507u, HazardShape.Cone, 40.5f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9501u, HazardShape.Circle, 5.5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
