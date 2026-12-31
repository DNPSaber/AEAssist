using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex5varis;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 725 for duty 'ex5varis' (Territory 913).
/// </summary>
public sealed class Ex5varisEncounterScript : EcsEncounterModule
{
    public const string Key = "ex5varis";
    public const uint MapTerritoryId = 913u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex5varisEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(35f, -683f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Extreme/Ex5Varis/Ex5Varis.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(35f, -683f), 20f, 20f));
        b.Oid(0x2D45u, 10, isBoss: true);
        b.SimpleAoe(19691u, HazardShape.Rect, 75f, 1f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(19656u, HazardShape.Donut, 40f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(19653u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 20047u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 19692u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Mitigation, actionId: 19661u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Mitigation, actionId: 19681u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 19658u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new DirectionalParryComponent(this, 680u));
        ActivatePersistentComponent(new TetherComponent(this, 84u, TetherMechanicKind.TankbusterTether,
            actionId: 19693u, aoeShape: HazardShape.Circle, aoeParam1: 3f, untetherGraceSec: 0.35f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 19666u, HazardShape.Cone, 50f, 1.833f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 2));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 19667u, HazardShape.Cone, 50f, 1.833f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 2));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 19668u, HazardShape.Cone, 50f, 1.833f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 2));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 19669u, HazardShape.Cone, 50f, 1.833f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 2));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 19670u, HazardShape.Cone, 50f, 1.833f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 2));
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 5f, actionId: 19696u, iconId: 0u));
    }
}
