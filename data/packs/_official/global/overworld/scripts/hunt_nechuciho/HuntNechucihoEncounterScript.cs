using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntNechuciho;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_nechuciho' (Territory 0).
/// </summary>
public sealed class HuntNechucihoEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_nechuciho";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntNechucihoEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Hunt/RankA/Nechuciho.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x452Cu, 10, isBoss: true);
        b.SimpleAoe(39872u, HazardShape.Cone, 30f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 39491u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Interrupt, actionId: 39492u, statusId: 0u, severity: 4, hintCode: "interrupt");
    }
}
