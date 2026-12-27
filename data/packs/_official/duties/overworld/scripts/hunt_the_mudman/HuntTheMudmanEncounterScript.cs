using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntTheMudman;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_the_mudman' (Territory 0).
/// </summary>
public sealed class HuntTheMudmanEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_the_mudman";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntTheMudmanEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Hunt/RankA/TheMudman.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x281Fu, 10, isBoss: true);
        b.SimpleAoe(16826u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16828u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16827u, HazardShape.Donut, 20f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Interrupt, actionId: 16829u, statusId: 0u, severity: 4, hintCode: "interrupt");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 16829u, iconId: 0u, tetherId: 0u, isTankBuster: false));
    }
}
