using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex2innocence;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 667 for duty 'ex2innocence' (Territory 848).
/// </summary>
public sealed class Ex2innocenceEncounterScript : EcsEncounterModule
{
    public const string Key = "ex2innocence";
    public const uint MapTerritoryId = 848u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex2innocenceEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Extreme/Ex2Innocence/Ex2Innocence.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x2903u, 10, isBoss: true);
        b.SimpleAoe(16110u, HazardShape.Rect, 45f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16113u, HazardShape.Rect, 45f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16104u, HazardShape.DonutSector, 20f, 10f, 0.873f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16103u, HazardShape.DonutSector, 10f, 5f, 0.873f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16102u, HazardShape.Cone, 5f, 0.873f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16091u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 16111u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 16077u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 16073u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 16072u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 16106u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 40f, 2.5f, actionId: 16082u, iconId: 0u, tetherId: 17u, isTankBuster: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 10f, 0f, actionId: 16108u, iconId: 138u, tetherId: 0u, isTankBuster: false, centerAtTarget: true));
        ActivatePersistentComponent(new LineStackComponent(this, 0u, 16109u, lengthYalms: 40f, halfWidthYalms: 3f, durationSec: 4.7f, castActionId: 14588u));
    }
}
