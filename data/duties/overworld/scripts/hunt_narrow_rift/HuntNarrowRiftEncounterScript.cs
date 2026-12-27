using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntNarrowRift;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 2 for duty 'hunt_narrow_rift' (Territory 0).
/// </summary>
public sealed class HuntNarrowRiftEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_narrow_rift";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntNarrowRiftEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Hunt/RankS/NarrowRift.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x35DBu, 10, isBoss: true);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new ForcedMarchComponent(this, 1958u, backwardStatusId: 1959u, leftStatusId: 1960u, rightStatusId: 1961u, marchDistanceYalms: 12f));
    }
}
