using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntGrassman;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_grassman' (Territory 0).
/// </summary>
public sealed class HuntGrassmanEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_grassman";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntGrassmanEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Hunt/RankA/Grassman.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x283Au, 10, isBoss: true);
        b.SimpleAoe(17861u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17862u, HazardShape.Rect, 20f, 3f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 17860u, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }
}
