using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntSupay;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_supay' (Territory 0).
/// </summary>
public sealed class HuntSupayEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_supay";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntSupayEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Hunt/RankA/Supay.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x2839u, 10, isBoss: true);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 8f, 0f, actionId: 17858u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new Gaze(this, 17856u, invertLookAt: false));
    }
}
