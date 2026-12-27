using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntHeshuala;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_heshuala' (Territory 0).
/// </summary>
public sealed class HuntHeshualaEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_heshuala";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntHeshualaEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Hunt/RankA/Heshuala.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x416Eu, 10, isBoss: true);
        b.SimpleAoe(39104u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 39105u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }
}
