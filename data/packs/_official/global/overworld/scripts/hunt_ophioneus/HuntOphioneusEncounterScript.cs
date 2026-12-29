using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntOphioneus;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 2 for duty 'hunt_ophioneus' (Territory 0).
/// </summary>
public sealed class HuntOphioneusEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_ophioneus";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntOphioneusEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Hunt/RankS/Ophioneus.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x35DCu, 10, isBoss: true);
        b.SimpleAoe(27350u, HazardShape.Cone, 30f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27351u, HazardShape.Cone, 30f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 27348u, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }
}
