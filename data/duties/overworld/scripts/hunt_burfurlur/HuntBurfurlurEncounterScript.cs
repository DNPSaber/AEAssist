using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntBurfurlur;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 2 for duty 'hunt_burfurlur' (Territory 0).
/// </summary>
public sealed class HuntBurfurlurEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_burfurlur";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntBurfurlurEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Hunt/RankS/Burfurlur.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x360Au, 10, isBoss: true);
        b.SimpleAoe(27313u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27314u, HazardShape.Cone, 15f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
