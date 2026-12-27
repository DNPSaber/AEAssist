using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntPetalodus;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_petalodus' (Territory 0).
/// </summary>
public sealed class HuntPetalodusEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_petalodus";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntPetalodusEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Hunt/RankA/Petalodus.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x35FBu, 10, isBoss: true);
        b.SimpleAoe(27069u, HazardShape.Cone, 40f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27068u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Interrupt, actionId: 27063u, statusId: 0u, severity: 4, hintCode: "interrupt");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 27067u, 6f));
    }
}
