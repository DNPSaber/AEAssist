using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntNariphon;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_nariphon' (Territory 0).
/// </summary>
public sealed class HuntNariphonEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_nariphon";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntNariphonEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Hunt/RankA/Nariphon.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x2890u, 10, isBoss: true);
        b.SimpleAoe(16970u, HazardShape.Cone, 12f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 16972u, iconId: 0u, tetherId: 0u, isTankBuster: false));
    }
}
