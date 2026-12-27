using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntNeyoozoteel;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 2 for duty 'hunt_neyoozoteel' (Territory 0).
/// </summary>
public sealed class HuntNeyoozoteelEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_neyoozoteel";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntNeyoozoteelEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Hunt/RankS/Neyoozoteel.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x4233u, 10, isBoss: true);
        b.SimpleAoe(37308u, HazardShape.Cone, 40f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 38331u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithCastComponent(this, 37307u, 5f, isDonutStack: false, donutInnerRadiusYalms: 0f));
    }
}
