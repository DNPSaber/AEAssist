using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntSallyTheSweeper;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_sally_the_sweeper' (Territory 0).
/// </summary>
public sealed class HuntSallyTheSweeperEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_sally_the_sweeper";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntSallyTheSweeperEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Hunt/RankA/SallyTheSweeper.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x4395u, 10, isBoss: true);
        b.SimpleAoe(38466u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
