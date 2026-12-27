using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T02innocence;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 666 for duty 't02innocence' (Territory 846).
/// </summary>
public sealed class T02innocenceEncounterScript : EcsEncounterModule
{
    public const string Key = "t02innocence";
    public const uint MapTerritoryId = 846u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T02innocenceEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Trial/T02Innocence/T02Innocence.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x28FBu, 10, isBoss: true);
        b.SimpleAoe(16071u, HazardShape.Rect, 45f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16064u, HazardShape.DonutSector, 20f, 10f, 0.873f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16063u, HazardShape.DonutSector, 10f, 5f, 0.873f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16062u, HazardShape.Cone, 5f, 0.873f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(18064u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16075u, HazardShape.Rect, 42f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16056u, HazardShape.Rect, 21f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16051u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16029u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 16031u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Mitigation, actionId: 18065u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 16106u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 16030u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 16026u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 10f, 0f, actionId: 16069u, iconId: 138u, tetherId: 0u, isTankBuster: false, centerAtTarget: true));
        ActivatePersistentComponent(new LineStackComponent(this, 0u, 16070u, lengthYalms: 40f, halfWidthYalms: 3f, durationSec: 4.7f, castActionId: 14588u));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 16049u, HazardShape.DonutSector, 20f, 15f, 0.349f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 8));
        ActivatePersistentComponent(new Gaze(this, 16025u, invertLookAt: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 3f, 0f, actionId: 16035u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x28FCu, 0x28FDu, 0x2900u, 0x2BEEu, 0x2BEFu, 0x2902u], priority: 10));
    }
}
