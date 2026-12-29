using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntPkuucha;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_pkuucha' (Territory 0).
/// </summary>
public sealed class HuntPkuuchaEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_pkuucha";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntPkuuchaEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Hunt/RankA/Pkuucha.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x4580u, 10, isBoss: true);
        b.SimpleAoe(39757u, HazardShape.Rect, 18f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 39760u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }
}
