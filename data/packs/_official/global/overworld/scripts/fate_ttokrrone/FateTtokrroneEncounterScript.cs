using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.FateTtokrrone;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1871 for duty 'fate_ttokrrone' (Territory 0).
/// </summary>
public sealed class FateTtokrroneEncounterScript : EcsEncounterModule
{
    public const string Key = "fate_ttokrrone";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public FateTtokrroneEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(53f, -820f), 29.5f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/FATE/TheSerpentlordSeethes/Ttokrrone.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(53f, -820f), 29.5f));
        b.Oid(0x41DFu, 10, isBoss: true);
        b.SimpleAoe(37327u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 37339u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }
}
