using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex6warrioroflight;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 739 for duty 'ex6warrioroflight' (Territory 923).
/// </summary>
public sealed class Ex6warrioroflightEncounterScript : EcsEncounterModule
{
    public const string Key = "ex6warrioroflight";
    public const uint MapTerritoryId = 923u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex6warrioroflightEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Extreme/Ex6WarriorOfLight/Ex6WarriorOfLight.cs
        // 40x40 square platform (halfWidth=20, halfLength=20); 25f previously included the 5y death-wall drop-off.
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x2DCDu, 10, isBoss: true);
        b.StayMoveStatus(960u, StatusFactPolarity.Pyretic);
        b.SimpleAoe(20223u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(20298u, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(20297u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(20210u, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(20209u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(20231u, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(20236u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 20284u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 20234u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 20826u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 20235u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 20233u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60f, 0.785f, actionId: 20230u, iconId: 0u, tetherId: 17u, isTankBuster: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 20221u, 30f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 20226u, 20f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 20222u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new StackWithIconComponent(this, 161u, 20202u, 6f, durationSec: 5.1f));
    }
}
