using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T03shinryu;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 239 for duty 't03shinryu' (Territory 679).
/// </summary>
public sealed class T03shinryuEncounterScript : EcsEncounterModule
{
    public const string Key = "t03shinryu";
    public const uint MapTerritoryId = 679u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T03shinryuEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 20f, 20f, 0.3f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Trial/T03Shinryu/T03Shinryu.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 20f, 20f, 0.3f));
        b.Oid(0x1983u, 10, isBoss: true);
        b.SimpleAoe(9146u, HazardShape.Rect, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9456u, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8083u, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9130u, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8180u, HazardShape.Rect, 100f, 30f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8730u, HazardShape.Rect, 15f, 5.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8732u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9291u, HazardShape.Circle, 14f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8094u, HazardShape.Cone, 60f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 8098u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 8085u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 8088u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 8077u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 8079u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 8076u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 8078u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 8086u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 8090u, 7f, durationSec: 6f));
        ActivatePersistentComponent(new KnockbackComponent(this, 8080u, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 8984u, 5f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new ThinIceComponent(this, 911u, slideDistanceYalms: 30f));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1B14u, 0x1C83u], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1B13u, 0x1C86u], priority: 10));
        ActivatePersistentComponent(new TetherComponent(this, 9u, TetherMechanicKind.StretchTether, distanceYalms: 30f));
        ActivatePersistentComponent(new KnockbackComponent(this, 8097u, 10f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 8097u, HazardShape.Rect, 64.5f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 3));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1B16u], priority: 10));
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 5f, actionId: 8100u, iconId: 0u));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60f, 0.524f, actionId: 8093u, iconId: 23u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 24u, 5f, durationSec: 6f, clearActionId: 8092u));
        ActivatePersistentComponent(new KnockbackComponent(this, 8075u, 35f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
    }
}
