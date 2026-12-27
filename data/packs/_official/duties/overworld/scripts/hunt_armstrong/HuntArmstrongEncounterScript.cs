using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntArmstrong;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 2 for duty 'hunt_armstrong' (Territory 0).
/// </summary>
public sealed class HuntArmstrongEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_armstrong";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntArmstrongEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Hunt/RankS/Armstrong.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x35BEu, 10, isBoss: true);
        b.SimpleAoe(27478u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27475u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 27477u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 27476u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }
}
