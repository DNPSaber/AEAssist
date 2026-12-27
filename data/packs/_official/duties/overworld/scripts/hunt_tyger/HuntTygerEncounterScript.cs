using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntTyger;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 2 for duty 'hunt_tyger' (Territory 0).
/// </summary>
public sealed class HuntTygerEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_tyger";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntTygerEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Hunt/RankS/Tyger.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x288Eu, 10, isBoss: true);
        b.SimpleAoe(16962u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16960u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16963u, HazardShape.Donut, 30f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16959u, HazardShape.Cone, 30f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16958u, HazardShape.Cone, 30f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16957u, HazardShape.Cone, 30f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Interrupt, actionId: 16962u, statusId: 0u, severity: 4, hintCode: "interrupt");
        b.CombatHint(CombatHintKind.Interrupt, actionId: 16963u, statusId: 0u, severity: 4, hintCode: "interrupt");
    }
}
