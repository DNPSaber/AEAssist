using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntFanAil;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_fan_ail' (Territory 0).
/// </summary>
public sealed class HuntFanAilEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_fan_ail";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntFanAilEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Hunt/RankA/FanAil.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x35C1u, 10, isBoss: true);
        b.SimpleAoe(27378u, HazardShape.Cone, 8f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27376u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 27380u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 27379u, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }
}
