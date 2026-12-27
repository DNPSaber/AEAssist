using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntMinerva;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_minerva' (Territory 0).
/// </summary>
public sealed class HuntMinervaEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_minerva";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntMinervaEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Hunt/RankA/Minerva.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x3609u, 10, isBoss: true);
        b.SimpleAoe(27301u, HazardShape.Cone, 60f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 27304u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 27302u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }
}
