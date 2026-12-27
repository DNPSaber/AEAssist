using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntIhnuxokiy;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 2 for duty 'hunt_ihnuxokiy' (Territory 0).
/// </summary>
public sealed class HuntIhnuxokiyEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_ihnuxokiy";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntIhnuxokiyEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Hunt/RankS/Ihnuxokiy.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x4582u, 10, isBoss: true);
        b.SimpleAoe(39774u, HazardShape.Rect, 50f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 39776u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 39777u, statusId: 0u, severity: 4, hintCode: "tankbuster");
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
