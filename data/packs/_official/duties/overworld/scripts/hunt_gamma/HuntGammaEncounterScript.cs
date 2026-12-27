using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntGamma;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 2 for duty 'hunt_gamma' (Territory 0).
/// </summary>
public sealed class HuntGammaEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_gamma";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntGammaEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Hunt/RankS/Gamma.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x1AB2u, 10, isBoss: true);
        b.SimpleAoe(7914u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 7915u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 7913u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }
}
