using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntGajasura;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_gajasura' (Territory 0).
/// </summary>
public sealed class HuntGajasuraEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_gajasura";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntGajasuraEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Hunt/RankA/Gajasura.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x1ABFu, 10, isBoss: true);
        b.SimpleAoe(8187u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8188u, HazardShape.Cone, 8.23f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 8189u, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }
}
