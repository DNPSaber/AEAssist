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

    // Shared bgPath ex4/03_kld_k5/fld/k5fa/level/k5fa (Map 677) with t_k5fa_995 (Circle(100, 100, 20)).
    private static readonly ArenaBoundsSpec HydaelynArena = ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex2hydaelynEncounterScript()
        : base(HydaelynArena)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Extreme/Ex2Hydaelyn/Ex2Hydaelyn.cs
        b.BaseArena(HydaelynArena);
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
