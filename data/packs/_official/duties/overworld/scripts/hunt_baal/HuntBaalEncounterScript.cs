using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntBaal;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_baal' (Territory 0).
/// </summary>
public sealed class HuntBaalEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_baal";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntBaalEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Hunt/RankA/Baal.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x2854u, 10, isBoss: true);
        b.SimpleAoe(17957u, HazardShape.Cone, 12f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17956u, HazardShape.Cone, 12f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
