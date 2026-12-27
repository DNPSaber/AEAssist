using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntOrghana;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 2 for duty 'hunt_orghana' (Territory 0).
/// </summary>
public sealed class HuntOrghanaEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_orghana";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntOrghanaEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Hunt/RankS/Orghana.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x1AB3u, 10, isBoss: true);
        b.SimpleAoe(7997u, HazardShape.Rect, 55.04f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 8002u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 8000u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }
}
