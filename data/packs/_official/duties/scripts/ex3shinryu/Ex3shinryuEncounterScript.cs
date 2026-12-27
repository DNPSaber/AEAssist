using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex3shinryu;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 278 for duty 'ex3shinryu' (Territory 730).
/// </summary>
public sealed class Ex3shinryuEncounterScript : EcsEncounterModule
{
    public const string Key = "ex3shinryu";
    public const uint MapTerritoryId = 730u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex3shinryuEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 30f, 30f, 0.3f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Extreme/Ex3Shinryu/Ex3Shinryu.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 30f, 30f, 0.3f));
        b.Oid(0x1F5Au, 10, isBoss: true);
        b.SimpleAoe(9802u, HazardShape.Cone, 50f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9800u, HazardShape.Donut, 50f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9752u, HazardShape.Rect, 100f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9737u, HazardShape.Rect, 15f, 5.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9739u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9748u, HazardShape.Circle, 14f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9743u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9701u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9698u, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9741u, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9731u, HazardShape.Rect, 100f, 30f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9745u, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(10021u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9742u, HazardShape.Rect, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 9803u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 9738u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 9736u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Mitigation, actionId: 7635u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Mitigation, actionId: 9704u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 9806u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 10008u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 10009u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 9750u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 9700u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 9703u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 9713u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 10018u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 9693u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 9692u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 9691u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 9694u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithIconComponent(this, 93u, 9805u, 6f, durationSec: 5.7f));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1F89u, 0x1F90u], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1F88u, 0x1F91u], priority: 10));
        ActivatePersistentComponent(new ThinIceComponent(this, 911u, slideDistanceYalms: 30f));
        ActivatePersistentComponent(new TetherComponent(this, 9u, TetherMechanicKind.StretchTether, distanceYalms: 15f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 80f, 0.524f, actionId: 9709u, iconId: 40u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 4f, actionId: 9715u, iconId: 0u));
        ActivatePersistentComponent(new KnockbackComponent(this, 9712u, 10f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 9712u, HazardShape.Rect, 64.5f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 3));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1F8Bu], priority: 10));
        ActivatePersistentComponent(new KnockbackComponent(this, 9740u, 5f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 9695u, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 9690u, 35f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
    }
}
