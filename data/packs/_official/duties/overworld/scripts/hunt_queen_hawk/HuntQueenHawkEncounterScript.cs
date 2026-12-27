using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntQueenHawk;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_queen_hawk' (Territory 0).
/// </summary>
public sealed class HuntQueenHawkEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_queen_hawk";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntQueenHawkEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Hunt/RankA/QueenHawk.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x452Bu, 10, isBoss: true);
        b.SimpleAoe(39490u, HazardShape.Rect, 50f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 39489u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 39486u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new ForcedMarchComponent(this, 2161u, backwardStatusId: 2162u, leftStatusId: 2163u, rightStatusId: 2164u, marchDistanceYalms: 18f));
    }
}
