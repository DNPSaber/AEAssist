using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntHulder;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_hulder' (Territory 0).
/// </summary>
public sealed class HuntHulderEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_hulder";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntHulderEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Hunt/RankA/Hulder.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x35DDu, 10, isBoss: true);
        b.SimpleAoe(27076u, HazardShape.Donut, 50f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27075u, HazardShape.Rect, 20f, 4f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.SimpleAoe(27073u, HazardShape.Cone, 30f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 27078u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 27077u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }
}
