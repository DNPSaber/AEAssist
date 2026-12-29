using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntGurangatch;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_gurangatch' (Territory 0).
/// </summary>
public sealed class HuntGurangatchEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_gurangatch";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntGurangatchEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Hunt/RankA/Gurangatch.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x361Bu, 10, isBoss: true);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 27512u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }
}
