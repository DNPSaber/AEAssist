using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntForgivenGossip;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 3 for duty 'hunt_forgiven_gossip' (Territory 0).
/// </summary>
public sealed class HuntForgivenGossipEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_forgiven_gossip";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntForgivenGossipEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Hunt/RankS/ForgivenGossip.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x2A03u, 10, isBoss: true);
        b.SimpleAoe(17043u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new Gaze(this, 18041u, invertLookAt: false));
    }
}
