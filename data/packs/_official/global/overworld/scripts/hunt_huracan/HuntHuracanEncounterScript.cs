using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntHuracan;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_huracan' (Territory 0).
/// </summary>
public sealed class HuntHuracanEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_huracan";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntHuracanEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Hunt/RankA/Huracan.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x28B5u, 10, isBoss: true);
        b.SimpleAoe(17496u, HazardShape.Rect, 80f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 17499u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }
}
