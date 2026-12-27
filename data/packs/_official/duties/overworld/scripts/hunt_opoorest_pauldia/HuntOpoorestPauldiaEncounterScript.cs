using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntOpoorestPauldia;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_opoorest_pauldia' (Territory 0).
/// </summary>
public sealed class HuntOpoorestPauldiaEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_opoorest_pauldia";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntOpoorestPauldiaEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Hunt/RankA/OPoorestPauldia.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x2820u, 10, isBoss: true);
        b.SimpleAoe(16832u, HazardShape.Rect, 49.025f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16831u, HazardShape.Cone, 34.025f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16830u, HazardShape.Cone, 12.025f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 16833u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }
}
