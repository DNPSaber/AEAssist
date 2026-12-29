using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntSphatika;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 2 for duty 'hunt_sphatika' (Territory 0).
/// </summary>
public sealed class HuntSphatikaEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_sphatika";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntSphatikaEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Hunt/RankS/Sphatika.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x3670u, 10, isBoss: true);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 27619u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 27617u, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }
}
