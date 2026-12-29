using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntCrystalIncarnation;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 3 for duty 'hunt_crystal_incarnation' (Territory 0).
/// </summary>
public sealed class HuntCrystalIncarnationEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_crystal_incarnation";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntCrystalIncarnationEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Hunt/RankS/CrystalIncarnation.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x4571u, 10, isBoss: true);
        b.SimpleAoe(39624u, HazardShape.Cone, 40f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39623u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
