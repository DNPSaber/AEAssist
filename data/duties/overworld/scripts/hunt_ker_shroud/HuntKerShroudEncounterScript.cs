using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntKerShroud;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 3 for duty 'hunt_ker_shroud' (Territory 0).
/// </summary>
public sealed class HuntKerShroudEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_ker_shroud";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntKerShroudEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Hunt/RankS/KerShroud.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x3672u, 10, isBoss: true);
        b.SimpleAoe(27724u, HazardShape.Rect, 60f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27725u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
