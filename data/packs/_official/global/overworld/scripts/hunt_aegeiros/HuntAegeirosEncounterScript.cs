using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntAegeiros;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_aegeiros' (Territory 0).
/// </summary>
public sealed class HuntAegeirosEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_aegeiros";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntAegeirosEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Hunt/RankA/Aegeiros.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x3671u, 10, isBoss: true);
        b.SimpleAoe(27712u, HazardShape.Cone, 12f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27710u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new CleaveComponent(this, 27711u, HazardShape.Cone, 12f, 1.047f, originAtTarget: false));
    }
}
