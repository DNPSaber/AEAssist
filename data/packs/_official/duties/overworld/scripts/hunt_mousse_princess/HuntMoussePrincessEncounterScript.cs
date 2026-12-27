using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntMoussePrincess;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_mousse_princess' (Territory 0).
/// </summary>
public sealed class HuntMoussePrincessEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_mousse_princess";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntMoussePrincessEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Hunt/RankA/MoussePrincess.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x360Bu, 10, isBoss: true);
        b.SimpleAoe(27322u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27321u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 27323u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Mitigation, actionId: 27320u, statusId: 0u, severity: 3, hintCode: "mitigation");
    }
}
