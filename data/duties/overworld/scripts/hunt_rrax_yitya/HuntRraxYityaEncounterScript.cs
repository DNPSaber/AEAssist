using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntRraxYitya;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_rrax_yitya' (Territory 0).
/// </summary>
public sealed class HuntRraxYityaEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_rrax_yitya";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntRraxYityaEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Hunt/RankA/RraxYitya.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x4232u, 10, isBoss: true);
        b.SimpleAoe(37372u, HazardShape.Rect, 15f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
