using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon772;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 542 for duty 'deepdungeon_772' (Territory 772).
/// </summary>
public sealed class Deepdungeon772EncounterScript : EcsEncounterModule
{
    public const string Key = "deepdungeon_772";
    public const uint MapTerritoryId = 772u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Deepdungeon772EncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/DeepDungeon/DD30Hiruko.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x2251u, 10, isBoss: true);
        b.SimpleAoe(11294u, HazardShape.Donut, 8f, 1f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(11292u, HazardShape.Rect, 55.25f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(11291u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(11293u, HazardShape.Rect, 55.25f, 50f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
