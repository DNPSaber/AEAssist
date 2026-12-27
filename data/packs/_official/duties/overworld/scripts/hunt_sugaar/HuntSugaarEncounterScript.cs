using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntSugaar;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_sugaar' (Territory 0).
/// </summary>
public sealed class HuntSugaarEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_sugaar";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntSugaarEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Hunt/RankA/Sugaar.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x2875u, 10, isBoss: true);
        b.SimpleAoe(18016u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(18015u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(18018u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
