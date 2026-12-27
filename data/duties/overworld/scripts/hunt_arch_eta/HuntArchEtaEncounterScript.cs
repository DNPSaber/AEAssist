using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntArchEta;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_arch_eta' (Territory 0).
/// </summary>
public sealed class HuntArchEtaEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_arch_eta";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntArchEtaEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Hunt/RankA/ArchEta.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x35C0u, 10, isBoss: true);
        b.SimpleAoe(27271u, HazardShape.Circle, 17f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27270u, HazardShape.Cone, 25f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27269u, HazardShape.Rect, 40f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 27273u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 27272u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }
}
