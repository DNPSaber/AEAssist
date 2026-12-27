using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntAngada;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_angada' (Territory 0).
/// </summary>
public sealed class HuntAngadaEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_angada";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntAngadaEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Hunt/RankA/Angada.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x1AC0u, 10, isBoss: true);
        b.SimpleAoe(8193u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8191u, HazardShape.Cone, 11.4f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8190u, HazardShape.Circle, 9.4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
