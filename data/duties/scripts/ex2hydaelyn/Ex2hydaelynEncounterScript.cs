using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex2hydaelyn;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 791 for duty 'ex2hydaelyn' (Territory 996).
/// </summary>
public sealed class Ex2hydaelynEncounterScript : EcsEncounterModule
{
    public const string Key = "ex2hydaelyn";
    public const uint MapTerritoryId = 996u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex2hydaelynEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Extreme/Ex2Hydaelyn/Ex2Hydaelyn.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x34EDu, 10, isBoss: true);
        b.SimpleAoe(26256u, HazardShape.Cone, 40f, 1.309f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(28436u, HazardShape.Cone, 40f, 1.309f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27794u, HazardShape.Cone, 40f, 1.309f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(28434u, HazardShape.Cone, 40f, 1.309f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 4f, actionId: 26048u, iconId: 0u));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 40f, 0.785f, actionId: 26047u, iconId: 0u, tetherId: 0u, isTankBuster: false));
    }
}
