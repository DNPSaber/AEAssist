using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex6warrioroflight;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 739 for duty 'ex6warrioroflight' (Territory 923).
/// Backfilled with AbsoluteStone/Fire/Blizzard, ImbuedSaber, SwordOfLight, LimitBreak (Braver/Desperado/Meteor),
/// Twincast, and Bleeding arena-shrink trigger.
/// </summary>
public sealed class Ex6warrioroflightEncounterScript : EcsEncounterModule
{
    public const string Key = "ex6warrioroflight";
    public const uint MapTerritoryId = 923u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex6warrioroflightEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 25f, 25f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Extreme/Ex6WarriorOfLight/Ex6WarriorOfLight.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 25f, 25f));
        b.Oid(0x2DCDu, 10, isBoss: true);
        b.StayMoveStatus(960u, StatusFactPolarity.Pyretic);
        b.Status(2088u, 100); // Bleeding (arena shrink trigger)

        // Existing verified SimpleAOEs and hints
        b.SimpleAoe(20223u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(20298u, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(20297u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(20210u, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(20209u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(20231u, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(20236u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 20234u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 20826u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 20235u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 20233u, statusId: 0u, severity: 3, hintCode: "raidwide");

        // SwordOfLight ShiningWave (50y 53-deg cone -> halfAngle 26.5 deg = 0.4625 rad)
        b.SimpleAoe(20232u, HazardShape.Cone, 50f, 0.463f, 0f, AoeOriginSource.SourceActor, isCharge: false);

        // Radiant Braver cones (LB1) & Radiant Desperado line stacks (LB2: 60x8 -> halfWidth 4)
        b.SimpleAoe(20215u, HazardShape.Cone, 60f, 0.524f, 0f, AoeOriginSource.SourceActor, isCharge: false);
        b.SimpleAoe(20216u, HazardShape.Cone, 60f, 0.524f, 0f, AoeOriginSource.SourceActor, isCharge: false);
        b.SimpleAoe(20217u, HazardShape.Rect, 60f, 4f, 0f, AoeOriginSource.SourceActor, isCharge: false);
        b.SimpleAoe(20218u, HazardShape.Rect, 60f, 4f, 0f, AoeOriginSource.SourceActor, isCharge: false);

        // Visual / telegraph action tells
        b.Action(20291u, 101); // SolemnConfiteorVisual
        b.Action(20268u, 102); // AbsoluteStoneIIIVisual
        b.Action(20269u, 103); // AbsoluteBlizzardIIIVisual
        b.Action(20270u, 104); // AbsoluteFireIIIVisual
        b.Action(20211u, 105); // ImbuedSaberFire
        b.Action(20212u, 106); // ImbuedSaberBlizzard
        b.Action(20213u, 107); // ImbuedSaberHoly
        b.Action(20214u, 108); // ImbuedSaberStone
        b.Action(20276u, 109); // ToTheLimit1
        b.Action(20277u, 110); // ToTheLimit2
        b.Action(20278u, 111); // ToTheLimit3
        b.Action(21451u, 112); // LimitBreak2
        b.Action(20219u, 113); // LimitBreak3
        b.Action(20284u, 114); // TwincastWhite
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Existing verified components
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60f, 0.785f, actionId: 20230u, iconId: 0u, tetherId: 17u, isTankBuster: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 20221u, 30f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 20226u, 20f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 20222u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new StackWithIconComponent(this, 161u, 20202u, 6f, durationSec: 5.1f));

        // AbsoluteStoneIII protean (60y 30-deg cone -> halfAngle 15 deg = 0.262 rad)
        ActivatePersistentComponent(new Protean(this, 20203u, 60f, 0.262f));

        // LB3 RadiantMeteor spread (20y circle)
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 20220u, 20f));
    }
}
