using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntTheForecaster;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 2 for duty 'hunt_the_forecaster' (Territory 0).
/// </summary>
public sealed class HuntTheForecasterEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_the_forecaster";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntTheForecasterEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Hunt/RankS/TheForecaster.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x4397u, 10, isBoss: true);
        b.SimpleAoe(38534u, HazardShape.Rect, 40f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(38536u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(38533u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(38535u, HazardShape.Cross, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(38532u, HazardShape.Donut, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
