using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntStorsie;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_storsie' (Territory 0).
/// </summary>
public sealed class HuntStorsieEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_storsie";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntStorsieEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Hunt/RankA/Storsie.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x35DEu, 10, isBoss: true);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 27361u, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }
}
