using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntRuminator;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 2 for duty 'hunt_ruminator' (Territory 0).
/// </summary>
public sealed class HuntRuminatorEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_ruminator";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntRuminatorEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Hunt/RankS/Ruminator.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x35BDu, 10, isBoss: true);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26882u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }
}
