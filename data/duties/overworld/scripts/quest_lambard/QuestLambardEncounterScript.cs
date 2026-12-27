using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestLambard;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68118 for duty 'quest_lambard' (Territory 0).
/// </summary>
public sealed class QuestLambardEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_lambard";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestLambardEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(392f, -353f), 25f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Quest/Job/RedMage/StainedInScarlet.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(392f, -353f), 25f));
        b.Oid(0x1AF5u, 10, isBoss: true);
        b.SimpleAoe(8019u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8015u, HazardShape.Cone, 6f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8017u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1305u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
