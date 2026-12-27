using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntTheRaintriller;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_the_raintriller' (Territory 0).
/// </summary>
public sealed class HuntTheRaintrillerEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_the_raintriller";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntTheRaintrillerEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Hunt/RankA/TheRaintriller.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x457Fu, 10, isBoss: true);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithCastComponent(this, 39754u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
    }
}
