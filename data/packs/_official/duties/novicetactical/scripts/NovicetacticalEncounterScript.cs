using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Novicetactical;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1012 for duty 'novicetactical' (Territory 1127).
/// </summary>
public sealed class NovicetacticalEncounterScript : EcsEncounterModule
{
    public const string Key = "novicetactical";
    public const uint MapTerritoryId = 1127u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public NovicetacticalEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Global/HallOfTheNovice/NoviceTactical.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(0x463Bu, 10, isBoss: true);
        b.SimpleAoe(40763u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(40752u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(40753u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(40747u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(40732u, HazardShape.Cone, 20f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(40733u, HazardShape.Cone, 20f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(40725u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(40723u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(40730u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(40713u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(40710u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(40705u, HazardShape.Donut, 25f, 18f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(40721u, HazardShape.Donut, 25f, 18f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(40708u, HazardShape.Donut, 25f, 18f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(40724u, HazardShape.Donut, 25f, 18f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(40700u, HazardShape.Donut, 25f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(40697u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 40761u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new Gaze(this, 40757u, invertLookAt: false));
        ActivatePersistentComponent(new Gaze(this, 40743u, invertLookAt: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 19f, 0f, actionId: 0u, iconId: 0u, tetherId: 57u, isTankBuster: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 40726u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new TowerComponent(this, 40727u, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        ActivatePersistentComponent(new TowerComponent(this, 40716u, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        ActivatePersistentComponent(new KnockbackComponent(this, 40709u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 40722u, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 40706u, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new ChasingAoeComponent(this, 40702u, 40703u, 4f, intervalSec: 2.5f, numHits: 5, iconId: 197u, tetherId: 0u, initialDelaySec: 4f, moveDistanceYalms: 5f, shape: HazardShape.Circle, param2: 0f));
        ActivatePersistentComponent(new ChasingAoeComponent(this, 40689u, 40690u, 4f, intervalSec: 2.5f, numHits: 5, iconId: 197u, tetherId: 0u, initialDelaySec: 4f, moveDistanceYalms: 5f, shape: HazardShape.Circle, param2: 0f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 44f, 5f, actionId: 40685u, iconId: 412u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new StackWithIconComponent(this, 317u, 40695u, 6f, durationSec: 5f));
        ActivatePersistentComponent(new StackWithIconComponent(this, 318u, 40682u, 6f, durationSec: 5f));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 375u, 6f, durationSec: 5f, clearActionId: 40692u));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 139u, 6f, durationSec: 5f, clearActionId: 40680u));
    }
}
