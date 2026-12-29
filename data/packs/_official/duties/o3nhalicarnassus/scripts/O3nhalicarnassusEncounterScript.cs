using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.O3nhalicarnassus;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 254 for duty 'o3nhalicarnassus' (Territory 693).
/// </summary>
public sealed class O3nhalicarnassusEncounterScript : EcsEncounterModule
{
    public const string Key = "o3nhalicarnassus";
    public const uint MapTerritoryId = 693u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public O3nhalicarnassusEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 20f, 20f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Raid/O3NHalicarnassus/O3NHalicarnassus.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 20f, 20f));
        b.Oid(0x1E14u, 10, isBoss: true);
        b.SimpleAoe(9327u, HazardShape.Cone, 34f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9323u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9312u, HazardShape.Donut, 15f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9313u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9314u, HazardShape.Rect, 60f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9318u, HazardShape.Cone, 19.5f, 1.309f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
